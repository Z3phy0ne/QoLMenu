using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using static QoLBar.ShCfg;

namespace QoLBar;

internal static class MenuPalette
{
    private sealed record Result(ShortcutUI Shortcut, string Path);
    private static bool open;
    private static bool focusSearch;
    private static string query = string.Empty;
    private static int selected;

    internal static void Open(string text = "")
    {
        query = text?.Trim() ?? string.Empty;
        selected = 0;
        focusSearch = true;
        open = true;
    }

    internal static void Record(ShCfg item)
    {
        if (item.Id == Guid.Empty || item.Type != ShortcutType.Command)
            return;
        var ids = QoLBar.Config.RecentShortcuts;
        if (ids.Count > 0 && ids[0] == item.Id)
            return;
        ids.Remove(item.Id);
        ids.Insert(0, item.Id);
        if (ids.Count > 20) ids.RemoveRange(20, ids.Count - 20);
        QoLBar.Config.Save();
    }

    private static IEnumerable<Result> Entries(IEnumerable<ShortcutUI> items, string prefix)
    {
        foreach (var item in items)
        {
            var path = $"{prefix} / {MenuLibrary.Label(item.Config)}";
            if (item.Config.Type != ShortcutType.Spacer)
                yield return new Result(item, path);
            foreach (var nested in Entries(item.children, path))
                yield return nested;
        }
    }

    internal static void Draw()
    {
        if (!open)
            return;

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            open = false;
            return;
        }

        var viewport = ImGuiHelpers.MainViewport;
        var scale = ImGuiHelpers.GlobalScale;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f));
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(530, 360) * scale, viewport.Size), ImGuiCond.FirstUseEver);
        Result execute = null;
        if (ImGui.Begin("Find a shortcut##QoLPalette", ref open, ImGuiWindowFlags.NoSavedSettings))
        {
            if (focusSearch)
            {
                ImGui.SetKeyboardFocusHere();
                focusSearch = false;
            }
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##Query", "Search names, paths and tags", ref query, 256))
                selected = 0;

            var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var results = QoLBar.Plugin.ui.bars.Where(bar => bar.CheckConditionSet())
                .SelectMany(bar => Entries(bar.children, MenuLibrary.Label(bar.Config)))
                .Where(item => item.Shortcut.IsAvailable && tokens.All(token =>
                    ($"{item.Path} {item.Shortcut.Config.SearchTags}").Contains(token, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(item => item.Shortcut.Config.Favorite)
                .ThenBy(item => RecentRank(item.Shortcut.Config.Id))
                .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
                .Take(100).ToArray();

            if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) selected++;
            if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) selected--;
            selected = Math.Clamp(selected, 0, Math.Max(0, results.Length - 1));
            if (ImGui.BeginChild("##Matches"))
            {
                for (var index = 0; index < results.Length; index++)
                {
                    var item = results[index];
                    ImGui.PushID(item.Shortcut.Config.Id.ToString());
                    var config = item.Shortcut.Config;
                    var marker = config.Favorite ? "★  " : RecentRank(config.Id) != int.MaxValue ? "Recent  " : "";
                    if (ImGui.Selectable(marker + item.Path, index == selected))
                        execute = item;
                    if (index == selected && (ImGui.IsKeyPressed(ImGuiKey.UpArrow) || ImGui.IsKeyPressed(ImGuiKey.DownArrow)))
                        ImGui.SetScrollHereY();
                    ImGui.PopID();
                }

                if (results.Length == 0) ImGui.TextDisabled("No matching shortcuts.");
            }
            ImGui.EndChild();

            if (results.Length > 0 && ImGui.IsKeyPressed(ImGuiKey.Enter, false))
                execute = results[selected];
        }
        ImGui.End();

        if (execute == null) return;
        open = false;
        var shortcut = execute.Shortcut;
        if (shortcut.Config.Type == ShortcutType.Command && shortcut.Config.PieLinkId is Guid target)
        {
            if (QoLBar.Plugin.ui.bars.Find(bar => bar.Config.PieId == target && bar.CheckConditionSet()) is { } linked)
                PieUI.OpenFromPalette(linked);
            else
                QoLBar.PrintError("This Pie Link target is missing or unavailable.");
        }
        else if (shortcut.Config.Type == ShortcutType.Category && shortcut.Config.Mode == ShortcutMode.Default)
            PieUI.OpenFromPalette(shortcut.parentBar, shortcut);
        else
            shortcut.OnClick(false, true, false, outsideDraw: true);
    }

    private static int RecentRank(Guid key)
    {
        var index = QoLBar.Config.RecentShortcuts.IndexOf(key);
        return index < 0 ? int.MaxValue : index;
    }

    internal static void DrawSettings()
    {
        if (Keybind.InputHotkey("Search shortcuts", ref QoLBar.Config.PaletteHotkey))
            QoLBar.Config.Save();
        if (ImGui.Button("Open shortcut search")) Open();
        ImGui.SameLine();
        if (ImGui.Button("Clear recent shortcuts"))
        {
            QoLBar.Config.RecentShortcuts.Clear();
            QoLBar.Config.Save();
        }

        if (!ImGui.TreeNode("Conflicting hotkeys"))
            return;

        var config = QoLBar.Config;
        var bindings = config.BarCfgs.Select(bar => (Key: bar.Hotkey, Name: $"Pie · {MenuLibrary.Label(bar)}"))
            .Concat(MenuLibrary.Entries(config.BarCfgs).Select(item => (Key: item.Item.Hotkey, Name: item.Path)))
            .Append((Key: config.PaletteHotkey, Name: "Search shortcuts"));
        var conflicts = bindings.Where(item => item.Key != 0).GroupBy(item => item.Key).Where(group => group.Count() > 1).ToArray();
        foreach (var group in conflicts)
            ImGui.TextWrapped($"{Keybind.GetKeyName(group.Key)} — {string.Join(", ", group.Select(item => item.Name))}");
        if (conflicts.Length == 0) ImGui.TextDisabled("No duplicate bindings.");
        ImGui.TreePop();
    }
}
