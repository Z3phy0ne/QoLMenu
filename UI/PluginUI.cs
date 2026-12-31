using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Collections.Generic;
using Newtonsoft.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace QoLBar;

public class PluginUI : IDisposable
{
    public bool IsVisible => true;

    public readonly List<BarUI> bars;

    public bool configOpen = false;
    public void ToggleConfig() => configOpen = !configOpen;

    private bool lastConfigPopupOpen = false;
    private bool configPopupOpen = false;
    public bool IsConfigPopupOpen() => configPopupOpen || lastConfigPopupOpen;
    public void SetConfigPopupOpen() => configPopupOpen = true;

    public static readonly Vector2 defaultSpacing = new(8, 4);

    private bool _displayOutsideMain = true;

    public static Vector2 mousePos = ImGui.GetMousePos();

    public PluginUI()
    {
        bars = new List<BarUI>();
        for (int i = 0; i < QoLBar.Config.BarCfgs.Count; i++)
            bars.Add(new BarUI(i));

        if (!QoLBar.Config.FirstStart) return;

        AddBar(new BarCfg { Editing = true });
        AddDemoBar();
    }

    public void Reload()
    {
        Dispose();

        bars.Clear();
        for (int i = 0; i < QoLBar.Config.BarCfgs.Count; i++)
            bars.Add(new BarUI(i));
    }

    public void Draw()
    {
        if (!IsVisible) return;

        using var theme = MenuTheme.Push();
        mousePos = ImGui.GetMousePos();

        IconBrowserUI.Draw();

        if (QoLBar.Config.AlwaysDisplayBars || QoLBar.IsLoggedIn())
        {
            foreach (var bar in bars)
                bar.Draw();
        }
        lastConfigPopupOpen = configPopupOpen;
        configPopupOpen = false;

        if (configOpen)
            DrawPluginConfig();

        PieUI.Draw();
        MenuPalette.Draw();
        MenuIntegration.Draw();
        ImGuiEx.DoSlider();
        menuEditor.Commit();
    }

    private enum ConfigPage { Bars, Editor, Conditions, Workspaces, Transfer, Backups, Settings, Debug }
    private readonly MenuEditor menuEditor = new();
    internal MenuEditor Editor => menuEditor;

    private static readonly string[] PageNames = ["Bars", "Editor", "Conditions", "Workspaces", "Transfer", "Backups", "Settings", "Debug"];
    private ConfigPage configPage;

    private void DrawPluginConfig()
    {
        if (!ImGuiEx.SetBoolOnGameFocus(ref _displayOutsideMain))
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var viewportSize = ImGuiHelpers.MainViewport.Size;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(840, 620) * scale, viewportSize), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(new Vector2(765, 410) * scale, viewportSize), viewportSize);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(9, 5) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(10, 7) * scale);

        if (ImGui.Begin("QoL Menu Configuration", ref configOpen))
        {
            ImGuiEx.ShouldDrawInViewport(out _displayOutsideMain);
            if (ImGui.GetContentRegionAvail().X >= 720 * scale)
            {
                ImGui.PushStyleColor(ImGuiCol.ChildBg, MenuTheme.Panel);
                if (ImGui.BeginChild("##Navigation", new Vector2(142 * scale, 0), true))
                {
                    for (var index = 0; index < PageNames.Length; index++)
                    {
                        var selected = (int)configPage == index;
                        if (selected)
                            MenuTheme.PushAccentButton();
                        else
                            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);

                        if (ImGui.Button(PageNames[index], new Vector2(-1, 32 * scale)))
                            configPage = (ConfigPage)index;

                        ImGui.PopStyleColor(selected ? 3 : 1);
                    }
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
                ImGui.SameLine();
            }
            else
            {
                ImGui.SetNextItemWidth(-1);
                if (ImGui.BeginCombo("##Navigation", PageNames[(int)configPage]))
                {
                    for (var index = 0; index < PageNames.Length; index++)
                        if (ImGui.Selectable(PageNames[index], (int)configPage == index))
                            configPage = (ConfigPage)index;
                    ImGui.EndCombo();
                }
            }

            if (ImGui.BeginChild("##SettingsPage", Vector2.Zero, true))
            {
                switch (configPage)
                {
                    case ConfigPage.Bars: DrawBarManager(); break;
                    case ConfigPage.Editor: menuEditor.Draw(); break;
                    case ConfigPage.Conditions: ConditionSetUI.Draw(); break;
                    case ConfigPage.Workspaces: MenuContext.Draw(); break;
                    case ConfigPage.Transfer: MenuTransfer.Draw(); break;
                    case ConfigPage.Backups: DrawBackupManager(); break;
                    case ConfigPage.Settings: DrawSettingsMenu(); break;
                    case ConfigPage.Debug: DrawDebugMenu(); break;
                }
            }
            ImGui.EndChild();
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    private void DrawBarManager()
    {
        var scale = ImGuiHelpers.GlobalScale;
        MenuTheme.PushAccentButton();
        var add = ImGui.Button("+ Add bar");
        ImGui.PopStyleColor();
        if (add)
            AddBar(new BarCfg { Editing = true });

        ImGui.SameLine();
        if (ImGui.Button("Import"))
            ImportBar(ImGuiEx.TryGetClipboardText());
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Import a bar or shortcut from the clipboard.\nRight click to add the demo bar.");
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
                AddDemoBar();
        }

        ImGui.Spacing();
        if (bars.Count == 0)
        {
            ImGui.TextDisabled("No bars yet.");
            return;
        }

        var style = ImGui.GetStyle();
        var actionsWidth = ImGui.CalcTextSize("EditShow↑↓ExportDelete").X
            + style.FramePadding.X * 12 + style.ItemSpacing.X * 5 + 2 * scale;
        var tableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(8, 6) * scale);
        if (!ImGui.BeginTable("QoLBarsList", 3, tableFlags))
        {
            ImGui.PopStyleVar();
            return;
        }

        ImGui.TableSetupColumn("Bar name", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Condition set", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, actionsWidth);
        ImGui.TableHeadersRow();

        var removeIndex = -1;
        var moveIndex = -1;
        var moveDown = false;
        for (var index = 0; index < bars.Count; index++)
        {
            ImGui.PushID(index);
            var bar = bars[index];
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.BeginDisabled(bar.Config.LockedForEditing);
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##Name", $"Bar {index + 1}", ref bar.Config.Name, 32))
                QoLBar.Config.Save();

            ImGui.TableSetColumnIndex(1);
            DrawBarCondition(bar.Config);
            ImGui.EndDisabled();

            ImGui.TableSetColumnIndex(2);
            ImGui.BeginDisabled(bar.Config.LockedForEditing);
            if (ImGui.Button("Edit"))
                ImGui.OpenPopup($"BarConfig##{index}");
            ImGui.EndDisabled();
            bar.DrawConfig();
            ImGui.SameLine();
            if (ImGui.Button(bar.IsHidden ? "Show" : "Hide"))
                bar.IsHidden = !bar.IsHidden;
            ImGui.SameLine();

            ImGui.BeginDisabled(index == 0);
            if (ImGui.Button("↑"))
                moveIndex = index;
            ImGui.EndDisabled();
            ImGuiEx.SetItemTooltip("Move up");
            ImGui.SameLine();

            ImGui.BeginDisabled(index == bars.Count - 1);
            if (ImGui.Button("↓"))
            {
                moveIndex = index;
                moveDown = true;
            }
            ImGui.EndDisabled();
            ImGuiEx.SetItemTooltip("Move down");
            ImGui.SameLine();

            var export = ImGui.Button("Export");
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Copy a compact export. Right click to include every setting.");
                if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
                    ImGui.SetClipboardText(ExportBar(index, true));
            }
            if (export)
                ImGui.SetClipboardText(ExportBar(index, false));

            if (bars.Count > 1)
            {
                ImGui.SameLine();
                if (ImGui.Button(QoLBar.Config.ExportOnDelete ? "Cut" : "Delete"))
                    ConfigEditorUI.DisplayRightClickDeleteMessage();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(QoLBar.Config.ExportOnDelete
                        ? "Right click to copy and remove this bar."
                        : "Right click to remove this bar.");
                    if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
                        removeIndex = index;
                }
            }

            ImGui.PopID();
        }
        ImGui.EndTable();
        ImGui.PopStyleVar();

        if (removeIndex >= 0)
        {
            ImGui.ClearWindowFocus();
            RemoveBar(removeIndex);
        }
        else if (moveIndex >= 0)
            ShiftBar(moveIndex, moveDown);
    }

    private static void DrawBarCondition(BarCfg bar)
    {
        var conditions = QoLBar.Config.CndSetCfgs;
        var preview = bar.ConditionSet >= 0 && bar.ConditionSet < conditions.Count
            ? $"[{bar.ConditionSet + 1}] {conditions[bar.ConditionSet].Name}"
            : "None";

        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##Condition", preview))
        {
            if (ImGui.Selectable("None", bar.ConditionSet == -1))
            {
                bar.ConditionSet = -1;
                QoLBar.Config.Save();
            }
            for (var index = 0; index < conditions.Count; index++)
            {
                if (ImGui.Selectable($"[{index + 1}] {conditions[index].Name}", index == bar.ConditionSet))
                {
                    bar.ConditionSet = index;
                    QoLBar.Config.Save();
                }
            }
            ImGui.EndCombo();
        }
        ImGuiEx.SetItemTooltip("Show this bar only when its condition set is met.");
    }

    private void DrawSettingsMenu()
    {
        var halfWidth = ImGui.GetWindowWidth() / 2;
        var thirdWidth = ImGui.GetWindowWidth() / 3;
        var quarterWidth = ImGui.GetWindowWidth() / 4;
        MenuTheme.Section("General");
        MenuPalette.DrawSettings();
        if (ImGui.Checkbox("Reduced motion", ref QoLBar.Config.ReducedMotion))
            QoLBar.Config.Save();
        if (ImGui.Checkbox("Enable controller selection for Pie", ref QoLBar.Config.PieController))
            QoLBar.Config.Save();
        if (QoLBar.Config.PieController)
        {
            var selected = bars.Find(bar => bar.Config.PieId == QoLBar.Config.PieControllerBar);
            if (ImGui.BeginCombo("Controller opener (L3 + R3)", selected == null ? "None" : MenuLibrary.Label(selected.Config)))
            {
                if (ImGui.Selectable("None", selected == null))
                {
                    QoLBar.Config.PieControllerBar = null;
                    QoLBar.Config.Save();
                }
                foreach (var bar in bars)
                {
                    ImGui.PushID(bar.Config.PieId.ToString());
                    if (ImGui.Selectable(MenuLibrary.Label(bar.Config), selected == bar))
                    {
                        QoLBar.Config.PieControllerBar = bar.Config.PieId;
                        QoLBar.Config.Save();
                    }
                    ImGui.PopID();
                }
                ImGui.EndCombo();
            }
        }
        if (ImGui.Checkbox("Larger Pie targets", ref QoLBar.Config.LargerPieTargets))
            QoLBar.Config.Save();
        if (ImGui.Checkbox("Show Pie selection marker", ref QoLBar.Config.PieSelectionMarker))
            QoLBar.Config.Save();
        if (ImGui.Checkbox("High-contrast Pie outline", ref QoLBar.Config.HighContrastPie))
            QoLBar.Config.Save();
        if (ImGui.SliderFloat("Pie outline width", ref QoLBar.Config.PieOutlineWidth, 1, 7, "%.1f"))
            QoLBar.Config.Save();
        if (ImGui.Checkbox("Export on Delete", ref QoLBar.Config.ExportOnDelete))
            QoLBar.Config.Save();
        ImGui.SameLine(halfWidth);
        if (ImGui.Checkbox("Always Display Bars", ref QoLBar.Config.AlwaysDisplayBars))
            QoLBar.Config.Save();
        ImGuiEx.SetItemTooltip("Bars will remain visible even when logged out.");

        if (ImGui.Checkbox("Use Hotbar Frames on Icons", ref QoLBar.Config.UseIconFrame))
            QoLBar.Config.Save();
        ImGui.SameLine(halfWidth);
        var _ = QoLBar.Config.UseHRIcons;
        if (ImGui.Checkbox("Use HR Icons", ref _))
        {
            QoLBar.Config.UseHRIcons = _;
            QoLBar.Config.Save();
        }
        ImGuiEx.SetItemTooltip("Loads the high resolution icons instead. Be aware that the Icon Browser will use\n" +
                               "up to 5GB of memory until closed if you open the \"Spoilers\" tabs!");

        if (ImGui.Checkbox("Disable Condition Caching", ref QoLBar.Config.NoConditionCache))
            QoLBar.Config.Save();
        ImGuiEx.SetItemTooltip("Disables the 100ms delay between checking conditions, increasing CPU load.");
        ImGui.SameLine(halfWidth);
        ImGui.SetNextItemWidth(quarterWidth);
        if (ImGui.InputFloat("Bar Font Size", ref QoLBar.Config.FontSize, 1, 8, "%.f", ImGuiInputTextFlags.EnterReturnsTrue))
        {
            QoLBar.Config.FontSize = Math.Min(Math.Max(QoLBar.Config.FontSize, 1), QoLBar.MaxFontSize);
            QoLBar.Config.Save();
            QoLBar.SetupFont();
        }
        ImGuiEx.SetItemTooltip($"Default: {QoLBar.DefaultFontSize}");

        ImGui.SetNextItemWidth(quarterWidth);
        if (ImGui.InputInt("Backup Timer", ref QoLBar.Config.BackupTimer))
            QoLBar.Config.Save();
        ImGuiEx.SetItemTooltip("Number of minutes since the last save to perform a backup. Set to 0 to disable.");

        ImGui.Spacing();
        MenuTheme.Section("Pie menu");
        ImGui.SetNextItemWidth(quarterWidth);
        if (ImGui.DragInt("Opacity", ref QoLBar.Config.PieOpacity, 0.2f, 0, 255))
            QoLBar.Config.Save();
        ImGui.SameLine(halfWidth);
        if (ImGui.Checkbox("Alternate Angle", ref QoLBar.Config.PieAlternateAngle))
            QoLBar.Config.Save();
        /*ImGui.SetNextItemWidth(quarterWidth);
        var offset = (float)(QoLBar.Config.PieAngleOffset / Math.PI * 180);
        if (ImGui.DragFloat("Pie Angle Offset", ref offset, 0.1f, -10, 370, "%.1f"))
        {
            offset = (offset % 360 + 360) % 360;
            QoLBar.Config.PieAngleOffset = (float)(offset / 180f * Math.PI);
            QoLBar.Config.Save();
        }*/

        if (ImGui.Checkbox("Appear in Center", ref QoLBar.Config.PiesAlwaysCenter))
        {
            if (!QoLBar.Config.PiesAlwaysCenter)
            {
                QoLBar.Config.PiesMoveMouse = false;
                QoLBar.Config.PiesReturnMouse = false;
                QoLBar.Config.PiesReadjustMouse = false;
            }
            QoLBar.Config.Save();
        }
        ImGui.SameLine(halfWidth);
        if (QoLBar.Config.PiesAlwaysCenter && ImGui.Checkbox("Center Mouse on Open", ref QoLBar.Config.PiesMoveMouse))
        {
            if (!QoLBar.Config.PiesMoveMouse)
            {
                QoLBar.Config.PiesReturnMouse = false;
                QoLBar.Config.PiesReadjustMouse = false;
            }
            QoLBar.Config.Save();
        }

        if (QoLBar.Config.PiesMoveMouse && ImGui.Checkbox("Return Mouse on Close", ref QoLBar.Config.PiesReturnMouse))
        {
            if (!QoLBar.Config.PiesReturnMouse)
                QoLBar.Config.PiesReadjustMouse = false;
            QoLBar.Config.Save();
        }
        ImGui.SameLine(halfWidth);
        if (QoLBar.Config.PiesReturnMouse && ImGui.Checkbox("Recorrect Old Mouse Position", ref QoLBar.Config.PiesReadjustMouse))
            QoLBar.Config.Save();
        ImGui.Spacing();
        MenuTheme.Section("Keep bars visible when Dalamud hides its UI");
        if (ImGui.Checkbox("Game UI Toggled", ref QoLBar.Config.OptOutGameUIOffHide))
        {
            QoLBar.Config.Save();
            QoLBar.Plugin.CheckHideOptOuts();
        }
        ImGui.SameLine(thirdWidth);
        if (ImGui.Checkbox("In Cutscene", ref QoLBar.Config.OptOutCutsceneHide))
        {
            QoLBar.Config.Save();
            QoLBar.Plugin.CheckHideOptOuts();
        }
        ImGui.SameLine(thirdWidth * 2);
        if (ImGui.Checkbox("In /gpose", ref QoLBar.Config.OptOutGPoseHide))
        {
            QoLBar.Config.Save();
            QoLBar.Plugin.CheckHideOptOuts();
        }

        ImGui.Spacing();
        MenuTheme.Section("Import and export");
        ImGui.Checkbox("Allow importing conditions", ref Importing.allowImportConditions);
        ImGui.SameLine(halfWidth);
        ImGui.Checkbox("Allow importing hotkeys", ref Importing.allowImportHotkeys);
        ImGui.Checkbox("Allow exporting sensitive condition sets", ref Importing.allowExportingSensitiveConditionSets);
        ImGuiEx.SetItemTooltip("Allows exporting condition sets that contain personal information, such as your character ID.");
    }

    private void DrawBackupManager()
    {
        var path = QoLBar.Config.GetPluginBackupPath();
        var configFile = Configuration.ConfigFile;
        var hasDirectory = Directory.Exists(path);
        MenuTheme.PushAccentButton();
        var create = ImGui.Button("Create backup");
        ImGui.PopStyleColor();
        if (create)
            BackupFile(configFile);

        ImGui.SameLine();
        ImGui.BeginDisabled(!hasDirectory);
        if (ImGui.Button("Open folder"))
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        ImGui.EndDisabled();

        ImGui.Spacing();
        var files = hasDirectory ? new DirectoryInfo(path).GetFiles("*.json") : Array.Empty<FileInfo>();
        if (files.Length == 0)
        {
            ImGui.TextDisabled("No backups yet.");
            return;
        }

        Array.Sort(files, (left, right) => right.LastWriteTime.CompareTo(left.LastWriteTime));
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(8, 6) * ImGuiHelpers.GlobalScale);
        if (ImGui.BeginTable("QoLBarBackups", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            ImGui.TableSetupColumn("Backup", ImGuiTableColumnFlags.WidthStretch, 1.3f);
            ImGui.TableSetupColumn("Modified", ImGuiTableColumnFlags.WidthStretch, 1);
            var style = ImGui.GetStyle();
            var actionsWidth = ImGui.CalcTextSize("LoadDelete").X + style.FramePadding.X * 4 + style.ItemSpacing.X;
            ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, actionsWidth);
            ImGui.TableHeadersRow();

            foreach (var file in files)
            {
                ImGui.PushID(file.Name);
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(file.Name);
                ImGui.TableSetColumnIndex(1);
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(file.LastWriteTime.ToString("g"));
                ImGui.TableSetColumnIndex(2);
                ImGui.Button("Load");
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip($"Double click to replace the current configuration with {file.Name}.");
                    if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                        QoLBar.Config.LoadConfig(file);
                }
                ImGui.SameLine();
                if (ImGui.Button("Delete"))
                    ConfigEditorUI.DisplayRightClickDeleteMessage("Double right click to delete!");
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip($"Double right click to delete {file.Name}.");
                    if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Right))
                        DeleteFile(file);
                }
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private string debug_SerializedImport = string.Empty;
    private string debug_DeserializedImport = string.Empty;
    private unsafe void DrawDebugMenu()
    {
        ImGui.TextUnformatted("Game Data Pointers");
        ImGui.Indent();
        ImGui.Columns(3, "DebugPointers", false);

        ImGui.TextUnformatted("UI Module (Text Input Active)");
        ImGui.NextColumn();
        ImGuiEx.TextCopyable($"{(nint)Game.uiModule:X}");
        ImGui.NextColumn();
        ImGui.TextUnformatted($"{Game.IsGameTextInputActive}");
        ImGui.NextColumn();

        ImGui.TextUnformatted("Rapture Shell Module");
        ImGui.NextColumn();
        ImGuiEx.TextCopyable($"{(nint)Game.raptureShellModule:X}");
        ImGui.NextColumn();
        ImGui.NextColumn();

        ImGui.TextUnformatted("Rapture Macro Module");
        ImGui.NextColumn();
        ImGuiEx.TextCopyable($"{(nint)Game.raptureMacroModule:X}");
        ImGui.NextColumn();
        ImGui.TextUnformatted($"{Game.IsMacroRunning}");
        ImGui.NextColumn();

        ImGui.TextUnformatted("Addon Config (HUD Layout #)");
        ImGui.NextColumn();
        ImGuiEx.TextCopyable($"{(nint)Game.addonConfig:X}");
        ImGui.NextColumn();
        ImGui.TextUnformatted($"{Game.CurrentHUDLayout}");
        ImGui.NextColumn();

        ImGui.TextUnformatted("Item Context Menu Agent");
        ImGui.NextColumn();
        ImGuiEx.TextCopyable($"{(nint)Game.agentInventoryContext:X}");
        ImGui.NextColumn();
        ImGui.NextColumn();

        ImGui.Columns(1);
        ImGui.Unindent();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.TreeNodeEx("Export Editor", ImGuiTreeNodeFlags.FramePadding | ImGuiTreeNodeFlags.NoTreePushOnOpen))
        {
            var available = ImGui.GetContentRegionAvail();
            ImGui.TextUnformatted("Serialized String");
            ImGui.SetNextItemWidth(available.X);
            if (ImGui.InputText("##Serialized", ref debug_SerializedImport, 1000000, ImGuiInputTextFlags.AutoSelectAll | ImGuiInputTextFlags.NoHorizontalScroll))
            {
                var import = Importing.TryImport(debug_SerializedImport);
                if (import.bar != null)
                    debug_DeserializedImport = JsonConvert.SerializeObject(import.bar, Formatting.Indented, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Objects });
                else if (import.shortcut != null)
                    debug_DeserializedImport = JsonConvert.SerializeObject(import.shortcut, Formatting.Indented, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Objects });
            }

            ImGui.TextUnformatted("Deserialized String");
            if (ImGui.InputTextMultiline("##Deserialized", ref debug_DeserializedImport, 1000000, new Vector2(available.X, available.Y / 2)))
            {
                try
                {
                    debug_SerializedImport = Importing.ExportBar(Importing.ImportObject<BarCfg>(Importing.CompressString(debug_DeserializedImport)), true);
                }
                catch
                {
                    try
                    {
                        debug_SerializedImport = Importing.ExportShortcut(Importing.ImportObject<ShCfg>(Importing.CompressString(debug_DeserializedImport)), true);
                    }
                    catch { }
                }
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        Keybind.DrawDebug();
    }

    private void AddBar(BarCfg bar)
    {
        if (bar.PieId.HasValue && QoLBar.Config.BarCfgs.Exists(existing => existing.PieId == bar.PieId))
            bar.PieId = Guid.NewGuid();
        QoLBar.Config.BarCfgs.Add(bar);
        MenuLibrary.EnsureIds(QoLBar.Config.BarCfgs);
        bars.Add(new BarUI(bars.Count));
        QoLBar.Config.Save();
    }

    private void RemoveBar(int i)
    {
        if (bars[i].Config.LockedForEditing) return;
        if (QoLBar.Config.ExportOnDelete)
            ImGui.SetClipboardText(Importing.ExportBar(QoLBar.Config.BarCfgs[i], false));

        bars[i].Dispose();
        bars.RemoveAt(i);
        QoLBar.Config.BarCfgs.RemoveAt(i);
        QoLBar.Config.Save();
        RefreshBarIndexes();
    }

    private void ShiftBar(int i, bool increment)
    {
        if (bars[i].Config.LockedForEditing) return;
        if (!increment ? i > 0 : i < (bars.Count - 1))
        {
            var j = (increment ? i + 1 : i - 1);
            var b = bars[i];
            bars.RemoveAt(i);
            bars.Insert(j, b);

            var b2 = QoLBar.Config.BarCfgs[i];
            QoLBar.Config.BarCfgs.RemoveAt(i);
            QoLBar.Config.BarCfgs.Insert(j, b2);
            QoLBar.Config.Save();
            RefreshBarIndexes();
        }
    }

    public string ExportBar(int i, bool saveAllValues) => Importing.ExportBar(QoLBar.Config.BarCfgs[i], saveAllValues);

    public void ImportBar(string import)
    {
        var imports = Importing.TryImport(import, true);
        if (imports.bar != null)
            AddBar(imports.bar);
        else if (imports.shortcut != null)
        {
            var bar = new BarCfg { Editing = true };
            bar.ShortcutList.Add(imports.shortcut);
            AddBar(bar);
        }
    }

    public void AddDemoBar()
    {
        var prev = Importing.allowImportHotkeys;
        Importing.allowImportHotkeys = true;
        ImportBar("H4sIAAAAAAAEALVa/W7byBF/lTVVIFecLJOURH2gKJAoyTlFAwd2DodrnT9W5Ercmtxld5dWdIcDDu0D9QX6THmGzuySlGgrsS26QCKL5HK+d+Y3s/rV+4PZFsybe8zre8vQm//a3IGrvifgy+nrN+8vTuFC/9Wb/323QNcL8Dl59fIS" +
                  "Lo03D/tenL305kHf4xfwgj/w+/D/E1xeenO88uKrAh5M+6NPv/UP0HtHaE4oMeyzITE1bC3V1tEOvi7EQmZSscS+1et9dO8KsmQkrp78o9SGZPyGEbjPYyn25PXmo3A2mgXDyex4uT8opjXJGVlJRfIyM7zIGGFxKjWsiGHFGV6Qc5Zl8lq4C5" +
                  "MyxU687kyNtKxI0CdhnwwJF0SqhKkW66BmG9ZfhvA87+KtltaUKCoSmVtRWpx/liXZcHFS88XrTGo2GAycBOHREvR6VcQsMypuyLI0xjq3W/jpclkHX693Lm+Z4mJNZMEEatsnW1AAI4xmWpLCGmFhVEa+J1fgC9kE7A18DoNgPP567M7nke9P" +
                  "gzvxOJmG4/Ew8o9W5AcpIerl8qQh/AhCn76x6if4An8W7k/zDnw/9+ZGleygGG8+s7g0DAIy4bc8KWlGchorSXp+HSFn5GPKNcRHlhH29eUQO2e5f7xna0l0SjEhPEaKO0utBIH/DDLEkI1gn1jCdwSAf7T13HKFD3uRyfgGvm8oN7vtbFMK+R" +
                  "PeHAR/bucW8uXfv9cU7O1XW1JqDOZrD+96oLFJZWmAqyjzJVO74NYFi/lqSzYpj1NSUGU0kSskDGk1z2Gv26UbWWaJy62QhlQJuwJ1cFbjQhtGk0fmuAfiL/Tt8gsXb4/cyy7dk912/tGqjzd1LZ5VC6sGWJ9RvT0hf8F6oZmx2grqUuw1bNYA" +
                  "TAa5Tku4JdHGldkerFHz+SqY9noXkEMs0ZXiTKDdtKlDwN2q7hwZYsAmGvlB0Ou9piJmNekEL0guDe+SHVEHVOK9LIUhChzPjGl40Bgs5B5dVo+uvW6aBMMRaPKCrMgLQtW6zBkQ/26lwCF/bFWYl5Wbm0VryTQAALNhYG90HPgNI9b603oMPZ" +
                  "rLBCM8lRv7wJKAGEi4LjK6ZUkX6QVKH6L0oiW9kKRR4GjiGRIfIvGsRTwDTaAcyaxET3dikSKLCbJIWyxSvk6fi8caeYyQx7rFY63oVsc062YkhdTHSF21qCsGBV0zckZWGS86sTiF8Kzz9gYzbp27bSj1gio70qJgVBG+shmTJgmUFSlYK4QX" +
                  "KYtvdmG4VHKjmXqhIXoXliZEsKFLDNsMiAkXtRKp4Vt5FzUiwCABQqkKNlOxddDZZXgqbI7aIZMoGHfndgFbEBCjhsqCbgHcdFJxCf2h74+GwbATF3+MO+Tnqpr9ItErwlaiv3nz8eB4bDWfz/wwGO9o65SvjE0vShooNM6LOV3vg/twCmzCsO" +
                  "EzmY6Hs2n4GE2m0KDsuJXaMsBPuWa2BkEYVPqh6zZNW9FS9BR0m/Xxc9oIMRoPQY4IZHtYjGAchpiO30tXGw3UUV1HTCLLJTQ8EDExAuE44/ENdmSQY6kAHJdtQbgCcMYtzUqmK+Gme14IRla26ImOGEXg5CvZoJYEoQ/XTbxCZ+cHE0TStjOd" +
                  "OMb+YLyzymiKnMfBE4tTNAxGLoprfkA/cvRPg07x5T8FtR8mMYkg+yHaARxb0BgSnk0WGV8j/rCuw54NkofFMjZa61a7C9/OoluEtJ8Cd5Fv2y3pEBQkXAdkca+B8AIKOV6uM6oR2FU4VQnYHgDvdCqVAfANt8SKr5um/J8ys1Cw9t/0OYBqEE" +
                  "RtoApd07AmEPr9AN+Ir2AhhmH8Fl+NooPWWFS4lbxiKb3lUuleb5FSsW5UlwlDBWkDcV0TkznwmpN4G2eYMACuQeGGWxwKkTBMCeiuarPoB/FrywcxSgBloquva5FfIFZz+tV1oBPddyJWDIs9zeZdaRmmTa+Hnw/aKDi+BoctLPDRpvfGOc7o" +
                  "dVvqXFi1YLrD+Gj46K6s05Do0k6FOvnhodbKwsjOrca4E4QCAtFTDNp9JNNOMA2SgIWHhXwpIMsbqMp2Xqr38qp74CAfbMWt2+B1inFIkGZFSrGGYAOAmAOWEMCCD7onHEdQobEzuaRcLOXmuWbF4Rjak4M0j9/t4Rj627cUEM5BwsMOhGeVFd" +
                  "7ShLWpjo6nGvko7l2Cx+PmMAoq/e9TjTpQhUb4EiLvPtFJB6II73H4dcimjyvkh+kCrPtB4eDgPtlZB7LQMSy29BDV4HiwGEawu14Bpj5EtsPeimBvfSgVnmIcINxhg0WwwX5KublHF9H6dOqPZ9D91Xw67Ldohnah0FMfkP/4HWfn9ZPAJc8c" +
                  "x4R3GhzXmrk2B1Ppoc7oQGb9qiEeVyQezE44Px19HZV+Y2YNTTp5J1aSfPnXfx5M9gspEo5zIXLFDJSYN4Ki9tgbJ1zb70uKNYZqOwMBQykuS000Ns66Xw9dc1IWNYq/vkO1GoRI97TISqhUFa7vCvbOpblhW5S7Alt01znUk/LGg9z09w8WSS" +
                  "oN6DYg7xCNL3Heo2ulkz6s1rgCyROqGE7JN5C8Bl1FfvO5AAFBHigveGDh7IsG3+FHrOj7cXddvQWWdCdmOLwShKGR3ZK8MwTPG7HcV9tn2s7TiiML265BOmSf3WOj3A07zhI7ga8rWnhYYR8oRq2Yzsg4ja8U7SrzK8gWZaFxpMeqgLIHMqWR" +
                  "gI94bHf5ktrJBoSnlWYvBLElLRJEWLtDlExSN54jKyXzyvgVn/9jHL9my3JN3jNRYruIg8Wm5eOwlRWqA3z3ZLJvfEMi2JllnNqzndjwW1bHcldJP3BIk2eAthIOwqHEuj3qcl62Z0oFh34XVmAA0SRxMeDkwFyBO6yeSz2DWOSSYUzGaCmQyQ" +
                  "pqW+vqeABDAOBwELpQtbltt+UKgMgY0H0b0W7p0N7R5LuwbtaRZsKYHUJ3kndRncjZs0HMBLUcYEYhjbWkO5Jzx3o8bjrIxrHXnn372uuD6xkkaHea1z7Ks2mwPj3sKvUVygJuh3ZDQVjhkOrL7//d+V9Bq1ElXAxKexB31pw+2nprx1ogG8MU" +
                  "co/cUwT8Vqu13199e3K1sLulVLQ6aqunTBDEx7eX5zxhbublyNREb7nmFlysVsT9VKc+5/1RpPvvHKgAl7DZBR56GlndqSh4Lq0eyAH4I45EbvqYczGgrttCiFqGR576we3EQhBqf1SwBIgyhc6lcOPyWTQZjcbw+nA4DWajCYIcad2gq8HZ6s" +
                  "oNzuCOHaz1Q7Ced4vgbxAMgJv32/8AKNeQw+UkAAA=");
        Importing.allowImportHotkeys = prev;
    }

    private void RefreshBarIndexes()
    {
        for (int i = 0; i < bars.Count; i++)
            bars[i].ID = i;
    }

    public void SetBarHidden(int i, bool toggle, bool b = false)
    {
        if (i < 0 || i >= bars.Count)
            QoLBar.PrintError($"Bar #{i + 1} does not exist.");
        else
        {
            if (toggle)
                bars[i].IsHidden = !bars[i].IsHidden;
            else
                bars[i].IsHidden = b;
        }
    }

    public void SetBarHidden(string name, bool toggle, bool b = false)
    {
        var found = false;
        for (int i = 0; i < bars.Count; ++i)
        {
            if ((QoLBar.Config.BarCfgs[i]).Name == name)
            {
                found = true;
                SetBarHidden(i, toggle, b);
            }
        }
        if (!found)
            QoLBar.PrintError($"Bar \"{name}\" does not exist.");
    }

    private void BackupFile(FileInfo file, string name = "", bool overwrite = false)
    {
        try
        {
            if (file.Extension != ".json")
                throw new InvalidOperationException("File must be json!");

            if (string.IsNullOrEmpty(name))
                name = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss");

            var path = QoLBar.Config.GetPluginBackupPath() + $"\\{name}.json";
            file.CopyTo(path, overwrite);
            DalamudApi.LogInfo($"Saved file to {path}");
        }
        catch (Exception e)
        {
            QoLBar.PrintError($"Failed to save: {e.Message}");
        }
    }

    private void DeleteFile(FileInfo file)
    {
        try
        {
            if (file.Extension != ".json")
                throw new InvalidOperationException("File must be json!");

            file.Delete();
            DalamudApi.LogInfo($"Deleted file {file.FullName}");
        }
        catch (Exception e)
        {
            QoLBar.PrintError($"Failed to delete: {e.Message}");
        }
    }

    public void Dispose()
    {
        foreach (var bar in bars)
            bar.Dispose();
    }

    // Helper function
    public static void DrawExternalWindow(Action draw, bool noViewport)
    {
        if (noViewport)
            ImGuiHelpers.ForceNextWindowMainViewport();
        QoLBar.Font.Pop();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, defaultSpacing);
        ImGuiEx.PushFontSize(QoLBar.DefaultFontSize);
        draw();
        ImGuiEx.PopFontSize();
        ImGui.PopStyleVar();
        QoLBar.Font.Push();
    }
}