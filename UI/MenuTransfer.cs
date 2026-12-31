using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Newtonsoft.Json;

namespace QoLBar;

public sealed class MenuBundle
{
    public int Format = 1;
    public List<BarCfg> Bars = new();
    public Dictionary<int, CndSetCfg> Conditions = new();
}

public sealed class MenuTemplate
{
    public string Name = string.Empty;
    public BarCfg Bar;
}

internal static class MenuTransfer
{
    private static BarCfg root;
    private static MenuBundle preview;
    private static string status = string.Empty;
    private static string templateName = string.Empty;
    private static bool keepLocalTargets;
    private static readonly Dictionary<Guid, Guid> targetOverrides = new();
    private static bool includeConditions;
    private static bool includeHotkeys;
    private static FileInfo restoreFile;
    private static List<BarCfg> restoreBars = new();

    internal static void CreateBackup()
    {
        var config = QoLBar.Config;
        var directory = config.GetPluginBackupPath();
        if (string.IsNullOrEmpty(directory)) throw new IOException("Backup directory is unavailable.");
        var file = Path.Combine(directory, $"Before edit {DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.json");
        if (Configuration.ConfigFile.Exists)
            Configuration.ConfigFile.CopyTo(file, false);
        else
            File.WriteAllText(file, JsonConvert.SerializeObject(config));
    }

    private static MenuBundle Collect(BarCfg first)
    {
        var config = QoLBar.Config;
        var bundle = new MenuBundle();
        var seen = new HashSet<BarCfg>();
        var pending = new Queue<BarCfg>();
        pending.Enqueue(first);
        while (pending.TryDequeue(out var bar))
        {
            if (!seen.Add(bar)) continue;
            var copy = MenuLibrary.Clone(bar);
            bundle.Bars.Add(copy);
            var items = MenuLibrary.Walk(copy, copy.ShortcutList, "").ToArray();
            if (Importing.allowExportingSensitiveConditionSets)
            {
                AddCondition(copy.ConditionSet);
                foreach (var item in items) AddCondition(item.Item.ConditionSet);
            }
            else
            {
                copy.ConditionSet = -1;
                foreach (var item in items) item.Item.ConditionSet = -1;
            }
            foreach (var item in items)
                if (item.Item.PieLinkId is Guid id && config.BarCfgs.Find(candidate => candidate.PieId == id) is { } target)
                    pending.Enqueue(target);
        }
        return bundle;

        void AddCondition(int index)
        {
            if (index < 0 || index >= config.CndSetCfgs.Count || bundle.Conditions.ContainsKey(index)) return;
            var set = config.CndSetCfgs[index];
            bundle.Conditions[index] = set;
            foreach (var condition in set.Conditions)
                if (condition.ID == Conditions.ConditionSetCondition.constID && int.TryParse($"{condition.Arg}", out var nested))
                    AddCondition(nested);
        }
    }

    internal static void Draw()
    {
        var config = QoLBar.Config;
        if (root == null || !config.BarCfgs.Contains(root)) root = config.BarCfgs.FirstOrDefault();
        MenuTheme.Section("Linked menu bundles");
        if (ImGui.BeginCombo("Root bar", root == null ? "Choose a bar" : MenuLibrary.Label(root)))
        {
            foreach (var bar in config.BarCfgs)
            {
                ImGui.PushID(bar.PieId.ToString());
                if (ImGui.Selectable(MenuLibrary.Label(bar), root == bar)) root = bar;
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        ImGui.BeginDisabled(root == null);
        if (ImGui.Button("Copy linked menu bundle"))
        {
            var bundle = Collect(root);
            ImGui.SetClipboardText(JsonConvert.SerializeObject(bundle, Formatting.Indented));
            status = $"Copied {bundle.Bars.Count} bars.";
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("Preview clipboard import"))
        {
            Guard(() =>
            {
                preview = null;
                var text = ImGuiEx.TryGetClipboardText();
                if (string.IsNullOrWhiteSpace(text) || text.Length > 2_000_000) throw new FormatException("Invalid bundle size.");
                var result = JsonConvert.DeserializeObject<MenuBundle>(text, new JsonSerializerSettings { MaxDepth = 48 });
                if (result?.Format != 1 || result.Bars is not { Count: > 0 and <= 256 }
                    || result.Bars.Any(bar => bar == null) || result.Conditions == null)
                    throw new FormatException("Unsupported or empty menu bundle.");
                Validate(result.Bars);
                MenuLibrary.EnsureIds(result.Bars);
                targetOverrides.Clear();
                preview = result;
                status = string.Empty;
            });
        }
        if (preview != null)
        {
            foreach (var bar in preview.Bars)
            {
                var links = MenuLibrary.Walk(bar, bar.ShortcutList, "").Count(item => item.Item.PieLinkId.HasValue);
                ImGui.BulletText($"{MenuLibrary.Label(bar)} — {links} links, key {Keybind.GetKeyName(bar.Hotkey)}");
                foreach (var entry in MenuLibrary.Walk(bar, bar.ShortcutList, "").Where(item => item.Item.PieLinkId.HasValue))
                {
                    ImGui.PushID(entry.Item.Id.ToString());
                    ImGui.TextUnformatted(entry.Path);
                    var current = targetOverrides.TryGetValue(entry.Item.Id, out var overrideId)
                        ? config.BarCfgs.Find(candidate => candidate.PieId == overrideId) : null;
                    var automatic = DescribeTarget(entry.Item.PieLinkId.Value, preview.Bars);
                    if (ImGui.BeginCombo("Destination", current == null ? $"Automatic · {automatic}" : MenuLibrary.Label(current)))
                    {
                        if (ImGui.Selectable("Automatic", current == null)) targetOverrides.Remove(entry.Item.Id);
                        foreach (var target in config.BarCfgs)
                        {
                            ImGui.PushID(target.PieId.ToString());
                            if (ImGui.Selectable($"Existing · {MenuLibrary.Label(target)}", target == current))
                                targetOverrides[entry.Item.Id] = target.PieId.Value;
                            ImGui.PopID();
                        }
                        ImGui.EndCombo();
                    }
                    ImGui.PopID();
                }
            }
            ImGui.Checkbox("Keep local targets when IDs match", ref keepLocalTargets);
            ImGui.Checkbox("Include hotkeys", ref includeHotkeys);
            ImGui.Checkbox("Include condition sets", ref includeConditions);
            if (ImGui.Button("Import reviewed bundle"))
            {
                var import = preview;
                var preserve = keepLocalTargets;
                var hotkeys = includeHotkeys;
                var conditions = includeConditions;
                Guard(() =>
                {
                    CreateBackup();
                    Import(import, preserve, hotkeys, conditions);
                    preview = null;
                    status = $"Imported {import.Bars.Count} bars.";
                });
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel import")) preview = null;
        }

        MenuTheme.Section("Repair Pie Links");
        var existing = config.BarCfgs.Where(bar => bar.PieId.HasValue).ToDictionary(bar => bar.PieId.Value);
        var broken = MenuLibrary.Entries(config.BarCfgs)
            .Where(item => item.Item.PieLinkId is Guid id && !existing.ContainsKey(id)).ToArray();
        if (broken.Length == 0) ImGui.TextDisabled("No missing targets.");
        foreach (var item in broken)
        {
            ImGui.PushID(item.Item.Id.ToString());
            ImGui.TextUnformatted(item.Path);
            if (ImGui.BeginCombo("New target", "Missing target"))
            {
                foreach (var bar in config.BarCfgs)
                {
                    ImGui.PushID(bar.PieId.ToString());
                    if (ImGui.Selectable(MenuLibrary.Label(bar))) QoLBar.Plugin.ui.Editor.Change(() => item.Item.PieLinkId = bar.PieId);
                    ImGui.PopID();
                }
                if (ImGui.Selectable("Remove link")) QoLBar.Plugin.ui.Editor.Change(() => item.Item.PieLinkId = null);
                ImGui.EndCombo();
            }
            ImGui.PopID();
        }

        MenuTheme.Section("Bar templates");
        ImGui.InputTextWithHint("##Template", "Template name", ref templateName, 48);
        ImGui.BeginDisabled(root == null || string.IsNullOrWhiteSpace(templateName));
        if (ImGui.Button("Save selected bar as template"))
        {
            var name = templateName.Trim();
            config.BarTemplates.RemoveAll(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            config.BarTemplates.Add(new MenuTemplate { Name = name, Bar = MenuLibrary.Clone(root) });
            config.Save();
        }
        ImGui.EndDisabled();
        MenuTemplate remove = null;
        foreach (var template in config.BarTemplates)
        {
            ImGui.PushID(template.Name);
            ImGui.TextUnformatted(template.Name);
            ImGui.SameLine();
            if (ImGui.SmallButton("Create bar")) QoLBar.Plugin.ui.Editor.Change(() =>
            {
                var bar = MenuLibrary.Clone(template.Bar);
                MenuLibrary.ResetIds(bar);
                bar.Name = template.Name;
                bar.Hotkey = 0;
                foreach (var item in MenuLibrary.Walk(bar, bar.ShortcutList, "")) item.Item.Hotkey = 0;
                config.BarCfgs.Add(bar);
            });
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove template")) remove = template;
            ImGui.PopID();
        }
        if (remove != null)
        {
            config.BarTemplates.Remove(remove);
            config.Save();
        }

        MenuTheme.Section("Restore one bar");
        var dir = config.GetPluginBackupPath();
        if (Directory.Exists(dir) && ImGui.BeginCombo("Backup file", restoreFile?.Name ?? "Choose a backup"))
        {
            foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*.json").OrderByDescending(item => item.LastWriteTime).Take(40))
                if (ImGui.Selectable(file.Name))
                    Guard(() =>
                    {
                        var backup = JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(file.FullName),
                            new JsonSerializerSettings { MaxDepth = 48 });
                        var bars = backup?.BarCfgs ?? new();
                        Validate(bars);
                        restoreFile = file;
                        restoreBars = bars;
                    });
            ImGui.EndCombo();
        }
        foreach (var bar in restoreBars)
        {
            ImGui.TextUnformatted(MenuLibrary.Label(bar));
            ImGui.SameLine();
            var index = restoreBars.IndexOf(bar);
            ImGui.PushID(index);
            if (ImGui.SmallButton("Restore copy"))
            {
                Guard(() =>
                {
                    CreateBackup();
                    var copy = MenuLibrary.Clone(bar);
                    MenuLibrary.ResetIds(copy);
                    copy.Name += " (restored)";
                    copy.ConditionSet = -1;
                    foreach (var item in MenuLibrary.Walk(copy, copy.ShortcutList, "")) item.Item.ConditionSet = -1;
                    QoLBar.Plugin.ui.Editor.Change(() => config.BarCfgs.Add(copy));
                });
            }
            ImGui.PopID();
        }

        if (status.Length > 0) ImGui.TextWrapped(status);
    }

    private static string DescribeTarget(Guid id, List<BarCfg> bundle)
    {
        var imported = bundle.Find(bar => bar.PieId == id);
        var local = QoLBar.Config.BarCfgs.Find(bar => bar.PieId == id);
        if (imported != null && local != null) return $"collision with {MenuLibrary.Label(local)}";
        if (imported != null) return $"included · {MenuLibrary.Label(imported)}";
        return local != null ? $"existing · {MenuLibrary.Label(local)}" : "missing";
    }

    private static void Validate(IEnumerable<BarCfg> bars)
    {
        var count = 0;
        foreach (var bar in bars)
        {
            if (bar == null || bar.ShortcutList == null || bar.ShortcutList.Contains(null) || bar.Position is not { Length: >= 2 } || bar.Spacing is not { Length: >= 2 }
                || !float.IsFinite(bar.Scale) || bar.Scale <= 0)
                throw new FormatException("Invalid bar layout.");
            foreach (var entry in MenuLibrary.Walk(bar, bar.ShortcutList, ""))
            {
                if (++count > 3000 || entry.Item.IconOffset is not { Length: >= 2 } || entry.Item.CategorySpacing is not { Length: >= 2 }
                    || entry.Item.SubList?.Contains(null) == true)
                    throw new FormatException("Invalid or oversized shortcut list.");
                entry.Item.Name ??= "";
                entry.Item.Command ??= "";
            }
        }
    }

    private static void Import(MenuBundle bundle, bool keepExisting, bool hotkeys, bool conditions)
    {
        var config = QoLBar.Config;
        var imported = MenuLibrary.Clone(bundle.Bars);
        var existing = config.BarCfgs.Where(bar => bar.PieId.HasValue).Select(bar => bar.PieId.Value).ToHashSet();
        var map = new Dictionary<Guid, Guid>();
        foreach (var bar in imported)
        {
            var previous = bar.PieId;
            bar.PieId = Guid.NewGuid();
            if (previous is Guid id) map.TryAdd(id, bar.PieId.Value);
        }

        var conditionMap = new Dictionary<int, int>();
        var addedConditions = new List<CndSetCfg>();
        if (conditions)
            foreach (var (index, set) in bundle.Conditions.OrderBy(pair => pair.Key))
            {
                if (index < 0 || set?.Conditions == null || set.Conditions.Contains(null)) continue;
                conditionMap[index] = config.CndSetCfgs.Count + addedConditions.Count;
                addedConditions.Add(MenuLibrary.Clone(set));
            }
        foreach (var set in addedConditions)
            foreach (var condition in set.Conditions)
                if (condition.ID == Conditions.ConditionSetCondition.constID)
                    condition.Arg = int.TryParse($"{condition.Arg}", out var old) && conditionMap.TryGetValue(old, out var updated) ? updated : -1;

        foreach (var bar in imported)
        {
            if (!hotkeys) bar.Hotkey = 0;
            bar.ConditionSet = conditionMap.GetValueOrDefault(bar.ConditionSet, -1);
            foreach (var entry in MenuLibrary.Walk(bar, bar.ShortcutList, ""))
            {
                var item = entry.Item;
                var sourceId = item.Id;
                item.Id = Guid.NewGuid();
                item.ConditionSet = conditionMap.GetValueOrDefault(item.ConditionSet, -1);
                if (!hotkeys) item.Hotkey = 0;
                if (targetOverrides.TryGetValue(sourceId, out var target) && existing.Contains(target))
                    item.PieLinkId = target;
                else if (item.PieLinkId is Guid link && map.TryGetValue(link, out var replacement) && !(keepExisting && existing.Contains(link)))
                    item.PieLinkId = replacement;
            }
        }

        QoLBar.Plugin.ui.Editor.Change(() =>
        {
            config.CndSetCfgs.AddRange(addedConditions);
            config.BarCfgs.AddRange(imported);
        });
    }

    private static void Guard(Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            status = e.Message;
            DalamudApi.LogError("QoL Menu transfer failed", e);
        }
    }
}
