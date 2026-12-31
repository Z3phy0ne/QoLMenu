using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static QoLBar.ShCfg;

namespace QoLBar;

public sealed class OfferedMenuAction
{
    public string Name = string.Empty;
    public string Command = string.Empty;
}

internal static class MenuIntegration
{
    private const string Gcc = "GlamourCharacterSwitcher";
    private sealed record GccProfile(int Id, string Name, string Folder);
    private static readonly ConcurrentDictionary<string, OfferedMenuAction[]> offers = new(StringComparer.Ordinal);
    private static ShCfg pendingAction;
    private static string chosenValue = "";
    private static string provider = "";
    private static string gccFolder = "";
    private static string message = "";
    private static GccProfile[] profiles = [];

    internal static bool IsAvailable(ShCfg item) =>
        string.IsNullOrWhiteSpace(item.RequiresPlugin) || QoLBar.HasPlugin(item.RequiresPlugin);

    internal static void Publish(string plugin, string json)
    {
        if (string.IsNullOrWhiteSpace(plugin) || string.IsNullOrWhiteSpace(json) || json.Length > 100_000)
            return;
        try
        {
            var actions = JsonConvert.DeserializeObject<OfferedMenuAction[]>(json, new JsonSerializerSettings { MaxDepth = 8 });
            offers[plugin] = (actions ?? []).Where(item => !string.IsNullOrWhiteSpace(item?.Name)
                && item.Command?.StartsWith("/", StringComparison.Ordinal) == true).Take(100).ToArray();
        }
        catch (JsonException error)
        {
            DalamudApi.LogError($"Invalid QoL Menu action catalog from {plugin}", error);
        }
    }

    internal static void Withdraw(string plugin)
    {
        if (!string.IsNullOrEmpty(plugin)) offers.TryRemove(plugin, out _);
    }

    internal static bool Activate(ShCfg item)
    {
        if (item.Type != ShortcutType.Command || item.Command?.Contains("{value}", StringComparison.Ordinal) != true)
            return false;
        pendingAction = item;
        chosenValue = "";
        return true;
    }

    internal static void Draw()
    {
        var item = pendingAction;
        if (item == null) return;
        var open = true;
        ImGui.SetNextWindowSize(new Vector2(360, 135), ImGuiCond.Appearing);
        if (ImGui.Begin("Shortcut value##QoLParameter", ref open, ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.TextUnformatted(MenuLibrary.Label(item));
            var choices = (item.ParameterChoices ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (choices.Length == 0) ImGui.InputText("Value", ref chosenValue, 128);
            else if (ImGui.BeginCombo("Value", chosenValue))
            {
                foreach (var choice in choices.Distinct())
                    if (ImGui.Selectable(choice, choice == chosenValue)) chosenValue = choice;
                ImGui.EndCombo();
            }
            ImGui.BeginDisabled(!IsAvailable(item) || string.IsNullOrWhiteSpace(chosenValue) || chosenValue.Contains('\n') || chosenValue.Contains('\r'));
            if (ImGui.Button("Run"))
            {
                Game.QueueCommand(item.Command.Replace("{value}", chosenValue, StringComparison.Ordinal));
                open = false;
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGui.Button("Cancel") || ImGui.IsKeyPressed(ImGuiKey.Escape, false)) open = false;
        }
        ImGui.End();
        if (!open) pendingAction = null;
    }

    internal static void DrawShortcutOptions(ShCfg item)
    {
        if (ImGui.InputText("Plugin internal name", ref item.RequiresPlugin, 80))
            QoLBar.Config.Save();
        if (!string.IsNullOrWhiteSpace(item.RequiresPlugin))
            ImGui.TextUnformatted(IsAvailable(item) ? "Target plugin is loaded." : "Target plugin is unavailable.");
        if (ImGui.InputTextWithHint("Values separated by |", "Optional choices for {value}", ref item.ParameterChoices, 400))
            QoLBar.Config.Save();
        ImGuiEx.SetItemTooltip("Add {value} to a command to prompt for a value before running it.");
        if (ImGui.TreeNode("Shortcut diagnostics"))
        {
            ImGui.TextWrapped($"Command: {item.Command}");
            ImGui.TextUnformatted(MenuContext.Meets(item.ConditionSet) ? "Shortcut conditions pass." : "Shortcut conditions fail.");
            if (item.PieLinkId is Guid id)
                ImGui.TextUnformatted(QoLBar.Config.BarCfgs.Find(bar => bar.PieId == id) is { } target
                    ? $"Pie target: {MenuLibrary.Label(target)}" : "Pie target is missing.");
            ImGui.TreePop();
        }
    }

    internal static void DrawImport(BarCfg bar)
    {
        if (bar == null || bar.LockedForEditing)
            return;
        if (ImGui.Button("Read GCC profiles")) ReadGcc();
        ImGuiEx.SetItemTooltip("Read the local GCC configuration and create shortcuts that call /gcc by profile ID.");
        var folders = profiles.Select(item => item.Folder).Distinct().Order().ToArray();
        if (folders.Length > 0)
        {
            if (ImGui.BeginCombo("GCC folder", gccFolder))
            {
                foreach (var folder in folders)
                    if (ImGui.Selectable(folder, folder == gccFolder)) gccFolder = folder;
                ImGui.EndCombo();
            }
            if (ImGui.Button("Add GCC profile category") && folders.Contains(gccFolder))
            {
                var shortcuts = profiles.Where(item => item.Folder == gccFolder).Select(item => new ShCfg
                {
                    Name = item.Name, Command = $"/gcc {item.Id}", RequiresPlugin = Gcc, DimUnavailable = true,
                }).ToList();
                QoLBar.Plugin.ui.Editor.Change(() => bar.ShortcutList.Add(new ShCfg
                {
                    Name = $"GCC · {gccFolder}", Type = ShortcutType.Category, SubList = shortcuts,
                }));
            }
        }

        if (offers.Count > 0)
        {
            if (ImGui.BeginCombo("Plugin actions", provider))
            {
                foreach (var source in offers.Keys.Order())
                    if (ImGui.Selectable(source, source == provider)) provider = source;
                ImGui.EndCombo();
            }
            if (offers.TryGetValue(provider, out var actions))
                foreach (var action in actions)
                    if (ImGui.SmallButton($"Add {action.Name}"))
                    {
                        var source = provider;
                        QoLBar.Plugin.ui.Editor.Change(() => bar.ShortcutList.Add(new ShCfg
                        {
                            Name = action.Name, Command = action.Command, RequiresPlugin = source, DimUnavailable = true,
                        }));
                    }
        }
        if (message.Length > 0) ImGui.TextWrapped(message);
    }

    private static void ReadGcc()
    {
        try
        {
            var folder = Configuration.ConfigFile.DirectoryName ?? throw new IOException("Cannot locate Dalamud configurations.");
            var file = new FileInfo(Path.Combine(folder, $"{Gcc}.json"));
            if (!file.Exists || file.Length > 4_000_000) throw new IOException("GCC configuration was not found or is too large.");
            var data = JObject.Parse(File.ReadAllText(file.FullName));
            var values = data["Profiles"];
            var array = values as JArray ?? values?["$values"] as JArray;
            if (array == null) throw new FormatException("GCC profiles are unavailable.");
            profiles = array.OfType<JObject>()
                .Where(profile => profile.Value<int?>("Id") is > 0 && profile.Value<bool?>("Disabled") != true)
                .Select(profile => new GccProfile(profile.Value<int>("Id"),
                    profile.Value<string>("Name") ?? "Unnamed profile", profile.Value<string>("Folder") ?? "Default"))
                .DistinctBy(profile => profile.Id).OrderBy(profile => profile.Name).ToArray();
            gccFolder = profiles.FirstOrDefault()?.Folder ?? "";
            message = $"Read {profiles.Length} GCC profiles.";
        }
        catch (Exception error)
        {
            profiles = [];
            message = error.Message;
        }
    }
}
