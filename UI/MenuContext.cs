using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;

namespace QoLBar;

public sealed class BarWorkspace
{
    public Guid Id = Guid.NewGuid();
    public string Name = "New workspace";
    public List<Guid> Bars = new();
    public int Condition = -1;
    public int Priority;
    public bool AutoApply;
    public ulong Character;
}

internal static class MenuContext
{
    private static Guid? manualWorkspace;
    private static BarWorkspace selected;
    private static int frame = -1;
    private static BarWorkspace active;

    internal static bool Meets(int index) => index < 0 || ConditionManager.CheckConditionSet(index);

    internal static BarWorkspace Active()
    {
        if (frame == ImGui.GetFrameCount())
            return active;
        frame = ImGui.GetFrameCount();
        var config = QoLBar.Config;
        var character = DalamudApi.PlayerState.ContentId;
        active = config.Workspaces.Find(item => item.Id == manualWorkspace && (item.Character == 0 || item.Character == character))
            ?? config.Workspaces.Where(item => item.AutoApply && (item.Character == 0 || item.Character == character) && Meets(item.Condition))
                .OrderByDescending(item => item.Priority).FirstOrDefault();
        return active;
    }

    internal static bool Allows(BarCfg bar)
    {
        var workspace = Active();
        return workspace == null || bar.SharedAcrossWorkspaces || (bar.PieId is Guid id && workspace.Bars.Contains(id));
    }

    internal static bool DrawConditionSelector(string label, ref int index)
    {
        var changed = false;
        var sets = QoLBar.Config.CndSetCfgs;
        var preview = index < 0 ? "None" : index < sets.Count ? sets[index].Name : "Missing condition set";
        if (!ImGui.BeginCombo(label, preview))
            return false;
        if (ImGui.Selectable("None", index < 0))
        {
            index = -1;
            changed = true;
        }
        for (var i = 0; i < sets.Count; i++)
        {
            ImGui.PushID(i);
            if (ImGui.Selectable(sets[i].Name, index == i))
            {
                index = i;
                changed = true;
            }
            ImGui.PopID();
        }
        ImGui.EndCombo();
        return changed;
    }

    internal static void DrawConditionResult(int index)
    {
        if (index < 0 || index >= QoLBar.Config.CndSetCfgs.Count)
            return;

        var set = QoLBar.Config.CndSetCfgs[index];
        ImGui.TextUnformatted(Meets(index) ? "Condition set currently passes." : "Condition set currently fails.");
        if (!ImGui.TreeNode("Condition details"))
            return;
        foreach (var condition in set.Conditions)
        {
            if (ConditionManager.GetCondition(condition.ID) is { } definition)
            {
                var passes = ConditionManager.CheckCondition(condition.ID, (object)condition.Arg, condition.Negate);
                ImGui.TextUnformatted($"{definition.ConditionName}  [{condition.Operator}]  {(passes ? "Pass" : "Fail")}");
            }
            else ImGui.TextDisabled($"Unknown condition {condition.ID}");
        }
        ImGui.TreePop();
    }

    internal static void DrawShortcutOptions(MenuLibrary.Entry entry)
    {
        if (DrawConditionSelector("Visible when", ref entry.Item.ConditionSet))
            QoLBar.Config.Save();
        if (ImGui.Checkbox("Dim unavailable shortcut", ref entry.Item.DimUnavailable))
            QoLBar.Config.Save();
        DrawConditionResult(entry.Item.ConditionSet);
    }

    internal static void Draw()
    {
        var config = QoLBar.Config;
        ImGui.TextUnformatted($"Active workspace: {Active()?.Name ?? "All bars"}");
        if (ImGui.Button("Add workspace"))
        {
            selected = new BarWorkspace();
            config.Workspaces.Add(selected);
            Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Resume automatic"))
        {
            manualWorkspace = null;
            frame = -1;
        }

        foreach (var workspace in config.Workspaces)
        {
            ImGui.PushID(workspace.Id.ToString());
            if (ImGui.Selectable(workspace.Name, selected == workspace)) selected = workspace;
            ImGui.PopID();
        }
        if (selected == null || !config.Workspaces.Contains(selected))
            return;

        MenuTheme.Section("Workspace settings");
        if (ImGui.InputText("Name", ref selected.Name, 60)) Save();
        if (ImGui.Checkbox("Select automatically", ref selected.AutoApply)) Save();
        if (DrawConditionSelector("Activate when", ref selected.Condition)) Save();
        if (ImGui.InputInt("Priority", ref selected.Priority)) Save();
        ImGuiEx.SetItemTooltip("When several workspaces match, the highest priority takes precedence.");
        if (ImGui.Button("Use until automatic resumes"))
        {
            manualWorkspace = selected.Id;
            frame = -1;
        }
        ImGui.SameLine();
        if (ImGui.Button("Only on this character") && DalamudApi.PlayerState.ContentId != 0)
        {
            selected.Character = DalamudApi.PlayerState.ContentId;
            Save();
        }
        if (selected.Character != 0 && ImGui.Button("Allow all characters"))
        {
            selected.Character = 0;
            Save();
        }
        DrawConditionResult(selected.Condition);

        MenuTheme.Section("Bars in this workspace");
        foreach (var bar in config.BarCfgs)
        {
            if (bar.PieId is not Guid id)
                continue;
            ImGui.PushID(id.ToString());
            var included = selected.Bars.Contains(id);
            if (ImGui.Checkbox(MenuLibrary.Label(bar), ref included))
            {
                if (included) selected.Bars.Add(id);
                else selected.Bars.Remove(id);
                Save();
            }
            ImGui.SameLine();
            if (ImGui.Checkbox("Shared", ref bar.SharedAcrossWorkspaces)) Save();
            ImGuiEx.SetItemTooltip("Make this bar available in every workspace.");
            ImGui.PopID();
        }

        if (ImGui.Button("Delete workspace")) ImGui.OpenPopup("Delete workspace?");
        if (ImGui.BeginPopup("Delete workspace?"))
        {
            if (ImGui.Button("Delete"))
            {
                config.Workspaces.Remove(selected);
                if (manualWorkspace == selected.Id) manualWorkspace = null;
                selected = null;
                Save();
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
    }

    private static void Save()
    {
        frame = -1;
        QoLBar.Config.Save();
    }
}
