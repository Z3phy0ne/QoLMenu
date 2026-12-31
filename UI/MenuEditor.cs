using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Newtonsoft.Json;
using static QoLBar.ShCfg;

namespace QoLBar;

internal static class MenuLibrary
{
    internal sealed record Entry(BarCfg Bar, List<ShCfg> Container, ShCfg Item, string Path);

    internal static void EnsureIds(IEnumerable<BarCfg> bars)
    {
        var barIds = new HashSet<Guid>();
        var itemIds = new HashSet<Guid>();
        foreach (var bar in bars)
        {
            if (bar.PieId is not Guid id || id == Guid.Empty || !barIds.Add(id))
            {
                bar.PieId = Guid.NewGuid();
                barIds.Add(bar.PieId.Value);
            }
            bar.ShortcutList ??= new();
            foreach (var entry in Walk(bar, bar.ShortcutList, Label(bar)))
            {
                if (entry.Item.Id == Guid.Empty || !itemIds.Add(entry.Item.Id))
                {
                    entry.Item.Id = Guid.NewGuid();
                    itemIds.Add(entry.Item.Id);
                }
            }
        }
    }

    internal static string Label(BarCfg bar) => string.IsNullOrWhiteSpace(bar.Name) ? "Unnamed bar" : bar.Name;
    internal static string Label(ShCfg item)
    {
        var name = item.Name ?? string.Empty;
        ShortcutUI.ParseName(ref name, out var subName, out var tooltip, out var icon, out _);
        if (!string.IsNullOrWhiteSpace(subName)) return subName;
        if (!string.IsNullOrWhiteSpace(name)) return name;
        if (!string.IsNullOrWhiteSpace(tooltip)) return tooltip;
        return icon > 0 ? $"Icon {icon}" : item.Type.ToString();
    }

    internal static IEnumerable<Entry> Entries(IEnumerable<BarCfg> bars) =>
        bars.SelectMany(bar => Walk(bar, bar.ShortcutList, Label(bar)));

    internal static IEnumerable<Entry> Walk(BarCfg bar, List<ShCfg> list, string path)
    {
        if (list == null)
            yield break;
        foreach (var item in list)
        {
            if (item == null)
                continue;
            var itemPath = $"{path} / {Label(item)}";
            yield return new Entry(bar, list, item, itemPath);
            foreach (var child in Walk(bar, item.SubList, itemPath))
                yield return child;
        }
    }

    internal static T Clone<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));

    internal static void ResetIds(BarCfg bar)
    {
        var previous = bar.PieId;
        bar.PieId = Guid.NewGuid();
        foreach (var entry in Walk(bar, bar.ShortcutList, string.Empty))
        {
            entry.Item.Id = Guid.NewGuid();
            if (previous.HasValue && entry.Item.PieLinkId == previous)
                entry.Item.PieLinkId = bar.PieId;
        }
    }
}

internal sealed class MenuEditor
{
    private readonly HashSet<Guid> selected = new();
    private sealed record Snapshot(List<BarCfg> Bars, List<CndSetCfg> Conditions);
    private readonly List<Snapshot> undo = new();
    private readonly List<Snapshot> redo = new();
    private BarCfg selectedBar;
    private MenuLibrary.Entry dragged;
    private Action pending;
    private string prefix = string.Empty;
    private Vector3 bulkColor = Vector3.One;

    internal void Draw()
    {
        var bars = QoLBar.Config.BarCfgs;
        if (bars.Any(bar => !bar.PieId.HasValue) || MenuLibrary.Entries(bars).Any(entry => entry.Item.Id == Guid.Empty))
        {
            MenuLibrary.EnsureIds(bars);
            QoLBar.Config.Save();
        }

        if (ImGui.Button("Add bar"))
            Change(() => bars.Add(new BarCfg { Name = "New bar", Editing = true }));
        ImGui.SameLine();
        ImGui.BeginDisabled(undo.Count == 0);
        if (ImGui.Button("Undo")) pending = () => Restore(undo, redo);
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(redo.Count == 0);
        if (ImGui.Button("Redo")) pending = () => Restore(redo, undo);
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("Clear selection")) selected.Clear();
        ImGui.Separator();

        foreach (var bar in bars)
        {
            ImGui.PushID(bar.PieId.ToString());
            var open = ImGui.TreeNodeEx("##bar", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.OpenOnArrow,
                MenuLibrary.Label(bar) + (bar.LockedForEditing ? " [locked]" : ""));
            if (ImGui.IsItemClicked()) selectedBar = bar;
            DropInto(bar, bar.ShortcutList);
            ImGui.SameLine();
            ImGui.BeginDisabled(bar.LockedForEditing);
            if (ImGui.SmallButton("Duplicate"))
                Change(() =>
                {
                    var copy = MenuLibrary.Clone(bar);
                    MenuLibrary.ResetIds(copy);
                    copy.Name += " (copy)";
                    bars.Insert(bars.IndexOf(bar) + 1, copy);
                    selectedBar = copy;
                });
            ImGui.EndDisabled();
            ImGui.SameLine();
            var locked = bar.LockedForEditing;
            if (ImGui.Checkbox("Locked", ref locked)) Change(() => bar.LockedForEditing = locked);
            if (open)
            {
                DrawItems(bar, bar.ShortcutList);
                ImGui.BeginDisabled(bar.LockedForEditing);
                if (ImGui.SmallButton("Add shortcut"))
                    Change(() => bar.ShortcutList.Add(new ShCfg { Name = "New shortcut" }));
                ImGui.SameLine();
                if (ImGui.SmallButton("Add category"))
                    Change(() => bar.ShortcutList.Add(new ShCfg { Name = "New category", Type = ShortcutType.Category, SubList = new() }));
                ImGui.EndDisabled();
                ImGui.TreePop();
            }
            ImGui.PopID();
        }

        if (bars.Contains(selectedBar)) MenuIntegration.DrawImport(selectedBar);
        var marked = MenuLibrary.Entries(bars).Where(entry => selected.Contains(entry.Item.Id) && !entry.Bar.LockedForEditing).ToArray();
        if (marked.Length == 1) DrawItemEditor(marked[0]);
        if (marked.Length > 0)
        {
            MenuTheme.Section($"Selected ({marked.Length})");
            ImGui.InputTextWithHint("##Prefix", "Name prefix", ref prefix, 40);
            ImGui.SameLine();
            if (ImGui.Button("Apply prefix") && prefix.Length > 0)
                Change(() => { foreach (var entry in marked) entry.Item.Name = prefix + entry.Item.Name; }, true);
            ImGui.ColorEdit3("Shortcut color", ref bulkColor);
            ImGui.SameLine();
            if (ImGui.Button("Apply color"))
                Change(() =>
                {
                    var value = ImGui.ColorConvertFloat4ToU32(new Vector4(bulkColor, 1));
                    foreach (var entry in marked) entry.Item.Color = value;
                }, true);
        }
    }

    private void DrawItems(BarCfg bar, List<ShCfg> list)
    {
        foreach (var item in list)
        {
            var entry = new MenuLibrary.Entry(bar, list, item, string.Empty);
            ImGui.PushID(item.Id.ToString());
            var flags = ImGuiTreeNodeFlags.OpenOnArrow | (selected.Contains(item.Id) ? ImGuiTreeNodeFlags.Selected : 0);
            if (item.Type != ShortcutType.Category) flags |= ImGuiTreeNodeFlags.Leaf;
            var open = ImGui.TreeNodeEx("##node", flags, MenuLibrary.Label(item));
            if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            {
                if (!ImGui.GetIO().KeyCtrl) selected.Clear();
                if (!selected.Add(item.Id)) selected.Remove(item.Id);
                selectedBar = bar;
            }

            if (!bar.LockedForEditing && ImGui.BeginDragDropSource())
            {
                dragged = entry;
                ImGui.SetDragDropPayload("QOL_MENU_ITEM", new byte[] { 1 }, ImGuiCond.Once);
                ImGui.TextUnformatted(MenuLibrary.Label(item));
                ImGui.EndDragDropSource();
            }
            DropInto(bar, list, item);
            if (open)
            {
                if (item.Type == ShortcutType.Category)
                {
                    if (item.SubList != null) DrawItems(bar, item.SubList);
                    ImGui.SmallButton("Drop into category");
                    DropInto(bar, item.SubList, folder: item);
                    ImGui.SameLine();
                    ImGui.BeginDisabled(bar.LockedForEditing);
                    if (ImGui.SmallButton("Add child"))
                        Change(() => (item.SubList ??= new()).Add(new ShCfg { Name = "New shortcut" }));
                    ImGui.EndDisabled();
                }
                ImGui.TreePop();
            }
            ImGui.PopID();
        }
    }

    private unsafe void DropInto(BarCfg bar, List<ShCfg> target, ShCfg before = null, ShCfg folder = null)
    {
        if (bar.LockedForEditing || !ImGui.BeginDragDropTarget())
            return;
        var payload = ImGui.AcceptDragDropPayload("QOL_MENU_ITEM");
        if (payload.Handle != null && dragged is { } source && !source.Bar.LockedForEditing && source.Item != before && source.Item != folder
            && !MenuLibrary.Walk(source.Bar, source.Item.SubList, string.Empty)
                .Any(child => child.Item == before || child.Item == folder))
        {
            Change(() =>
            {
                if (!source.Container.Remove(source.Item))
                    return;
                var list = folder == null ? target : folder.SubList ??= new();
                var index = before == null ? list.Count : list.IndexOf(before);
                list.Insert(index < 0 ? list.Count : index, source.Item);
            });
        }
        ImGui.EndDragDropTarget();
    }

    private void DrawItemEditor(MenuLibrary.Entry entry)
    {
        var item = entry.Item;
        MenuTheme.Section("Shortcut");
        var name = item.Name;
        if (ImGui.InputText("Name", ref name, 256, ImGuiInputTextFlags.EnterReturnsTrue))
            Change(() => item.Name = name);
        var command = item.Command;
        if (ImGui.InputText("Command", ref command, 2048, ImGuiInputTextFlags.EnterReturnsTrue))
            Change(() => item.Command = command);
        var tags = item.SearchTags;
        if (ImGui.InputText("Search tags and aliases", ref tags, 200, ImGuiInputTextFlags.EnterReturnsTrue))
            Change(() => item.SearchTags = tags);
        var favorite = item.Favorite;
        if (ImGui.Checkbox("Favorite", ref favorite))
            Change(() => item.Favorite = favorite);

        if (ImGui.Button("Duplicate shortcut"))
            Change(() =>
            {
                var copy = MenuLibrary.Clone(item);
                copy.Id = Guid.NewGuid();
                foreach (var child in MenuLibrary.Walk(entry.Bar, copy.SubList, string.Empty))
                    child.Item.Id = Guid.NewGuid();
                copy.Name += " (copy)";
                entry.Container.Insert(entry.Container.IndexOf(item) + 1, copy);
            });
        ImGui.SameLine();
        if (ImGui.Button("Delete shortcut"))
            ImGui.OpenPopup("Delete shortcut?");
        if (ImGui.BeginPopup("Delete shortcut?"))
        {
            if (ImGui.Button("Delete"))
            {
                Change(() => entry.Container.Remove(item));
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        MenuContext.DrawShortcutOptions(entry);
        MenuIntegration.DrawShortcutOptions(item);
    }

    internal void Change(Action change, bool backup = false) => pending = () =>
    {
        var config = QoLBar.Config;
        if (backup) MenuTransfer.CreateBackup();
        Push(undo, Capture());
        redo.Clear();
        change();
        Reload();
    };

    internal void Commit()
    {
        var action = pending;
        pending = null;
        if (action == null) return;
        try { action(); }
        catch (Exception error)
        {
            QoLBar.PrintError(error.Message);
            DalamudApi.LogError("QoL Menu edit failed", error);
        }
    }

    private void Restore(List<Snapshot> from, List<Snapshot> to)
    {
        var config = QoLBar.Config;
        Push(to, Capture());
        config.BarCfgs = from[^1].Bars;
        config.CndSetCfgs = from[^1].Conditions;
        from.RemoveAt(from.Count - 1);
        selectedBar = null;
        Reload();
    }

    private static Snapshot Capture() => new(MenuLibrary.Clone(QoLBar.Config.BarCfgs), MenuLibrary.Clone(QoLBar.Config.CndSetCfgs));

    private static void Push(List<Snapshot> stack, Snapshot state)
    {
        stack.Add(state);
        if (stack.Count > 30) stack.RemoveAt(0);
    }

    private static void Reload()
    {
        MenuLibrary.EnsureIds(QoLBar.Config.BarCfgs);
        PieUI.Close();
        QoLBar.Config.Save();
        QoLBar.Plugin.ui.Reload();
    }
}
