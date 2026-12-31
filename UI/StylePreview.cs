using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using static QoLBar.ShCfg;

namespace QoLBar;

public sealed class BarAppearance
{
    public string Name = string.Empty;
    public uint? Color;
    public bool NoBackground;
    public MenuAnimation BarAnimation;
    public MenuAnimation PieAnimation;
    public float BarDuration;
    public float PieDuration;
    public float Scale;
    public float FontScale;
    public int ButtonWidth;
    public int Columns;
    public int[] Spacing;
    public float PieDeadZone = 30;
    public float PieRingWidth = 50;
    public PieLabelMode PieLabels;

    internal static BarAppearance Capture(BarCfg bar, string name = "") => new()
    {
        Name = name, Color = bar.MenuColor, NoBackground = bar.NoBackground,
        BarAnimation = bar.BarAnimation, PieAnimation = bar.PieAnimation,
        BarDuration = bar.BarAnimationDuration, PieDuration = bar.PieAnimationDuration,
        Scale = bar.Scale, FontScale = bar.FontScale, ButtonWidth = bar.ButtonWidth,
        Columns = bar.Columns, Spacing = (int[])bar.Spacing.Clone(),
        PieDeadZone = bar.PieDeadZone, PieRingWidth = bar.PieRingWidth, PieLabels = bar.PieLabels,
    };

    internal void Apply(BarCfg bar)
    {
        bar.MenuColor = Color;
        bar.NoBackground = NoBackground;
        bar.BarAnimation = BarAnimation;
        bar.PieAnimation = PieAnimation;
        bar.BarAnimationDuration = BarDuration;
        bar.PieAnimationDuration = PieDuration;
        bar.Scale = Scale;
        bar.FontScale = FontScale;
        bar.ButtonWidth = ButtonWidth;
        bar.Columns = Columns;
        bar.Spacing = (int[])Spacing.Clone();
        bar.PieDeadZone = PieDeadZone;
        bar.PieRingWidth = PieRingWidth;
        bar.PieLabels = PieLabels;
    }
}

internal sealed class StylePreview
{
    private MenuEntrance barEntrance;
    private MenuEntrance pieEntrance;
    private static BarAppearance copiedStyle;
    private string presetName = string.Empty;

    internal void Draw(BarUI bar)
    {
        var config = bar.Config;
        MenuTheme.Section("Preview");
        if (ImGui.Button("Replay bar"))
            barEntrance.Start(config.BarAnimation, config.BarAnimationDuration);
        ImGui.SameLine();
        if (ImGui.Button("Replay Pie"))
            pieEntrance.Start(config.PieAnimation, config.PieAnimationDuration);

        var scale = ImGuiHelpers.GlobalScale;
        var width = ImGui.GetContentRegionAvail().X;
        if (ImGui.BeginChild("##StylePreview", new Vector2(width, 256 * scale), true))
        {
            var entries = bar.children.Where(item => item.Config.Type != ShortcutType.Spacer).Take(12).ToArray();
            if (entries.Length == 0)
                ImGui.TextDisabled("Add a shortcut to preview this bar.");
            else
                DrawMenus(bar, entries, scale);
        }
        ImGui.EndChild();

        MenuTheme.Section("Styles");
        if (ImGui.Button("Copy style"))
            copiedStyle = BarAppearance.Capture(config);
        ImGui.SameLine();
        ImGui.BeginDisabled(copiedStyle == null);
        if (ImGui.Button("Paste style"))
        {
            copiedStyle.Apply(config);
            QoLBar.Config.Save();
        }
        ImGui.EndDisabled();

        ImGui.SetNextItemWidth(MathF.Min(width * 0.6f, 230 * scale));
        ImGui.InputTextWithHint("##StyleName", "Preset name", ref presetName, 48);
        ImGui.SameLine();
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(presetName));
        if (ImGui.Button("Save style"))
        {
            var name = presetName.Trim();
            var presets = QoLBar.Config.AppearancePresets;
            presets.RemoveAll(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            presets.Add(BarAppearance.Capture(config, name));
            QoLBar.Config.Save();
        }
        ImGui.EndDisabled();

        if (ImGui.BeginCombo("Apply style", "Choose a preset"))
        {
            foreach (var preset in QoLBar.Config.AppearancePresets)
            {
                if (ImGui.Selectable(preset.Name))
                {
                    preset.Apply(config);
                    QoLBar.Config.Save();
                }
            }
            ImGui.EndCombo();
        }
    }

    private void DrawMenus(BarUI bar, ShortcutUI[] entries, float scale)
    {
        var config = bar.Config;
        var list = ImGui.GetWindowDrawList();
        var area = ImGui.GetCursorScreenPos();
        var available = ImGui.GetContentRegionAvail().X;
        var barCenter = area + new Vector2(available / 2, 42 * scale);
        var firstVertex = list.VtxBuffer.Size;
        var barEntries = Math.Min(entries.Length, 5);
        var columns = config.Columns > 0 ? Math.Min(config.Columns, barEntries) : barEntries;
        var rows = (barEntries + columns - 1) / columns;
        var gap = new Vector2(Math.Max(0, config.Spacing[0]), Math.Max(0, config.Spacing[1])) * scale;
        var cell = MathF.Min(available / columns, Math.Max(30, config.ButtonWidth) * config.Scale * scale + gap.X);
        var height = MathF.Min(32 * config.Scale * scale + gap.Y, 68 * scale / rows);
        var barStart = barCenter - new Vector2(cell * columns / 2, height * rows / 2);
        var barFill = config.MenuColor is uint color
            ? MenuTheme.CustomBackground(color, 0.95f)
            : MenuTheme.BarBackground;
        for (var index = 0; index < barEntries; index++)
        {
            var start = barStart + new Vector2(index % columns * cell, index / columns * height);
            var buttonSize = new Vector2(Math.Max(1, cell - gap.X), Math.Max(1, height - gap.Y));
            if (!config.NoBackground)
                list.AddRectFilled(start, start + buttonSize,
                    ImGui.ColorConvertFloat4ToU32(barFill), 5 * scale);
            var position = start + buttonSize / 2;
            PieUI.DrawShortcut(entries[index], 1, config.NoBackground ? 0u : ImGui.ColorConvertFloat4ToU32(barFill))(position, false);
        }
        barEntrance.Current().Apply(list, barCenter, firstVertex: firstVertex);

        var pieCenter = area + new Vector2(available / 2, 160 * scale);
        var deadZone = Math.Clamp(config.PieDeadZone, 14, 100);
        var thickness = Math.Clamp(config.PieRingWidth, 20, 100) * config.Scale * scale;
        var fit = MathF.Min(1, MathF.Min(78 * scale, available * 0.4f) / (deadZone + thickness));
        var inner = deadZone * fit;
        var outer = (deadZone + thickness) * fit;
        var slice = MathF.Tau / Math.Max(3, entries.Length);
        var firstAngle = -MathF.PI / 2 - slice * (entries.Length - 1) / 2;
        if (!QoLBar.Config.PieAlternateAngle)
            firstAngle += MathF.PI - MathF.PI / entries.Length;
        var opacity = Math.Clamp(QoLBar.Config.PieOpacity, 0, 255);
        var fill = config.NoBackground ? 0 : MenuTheme.PieFill(opacity, false, config.MenuColor);
        var hover = config.NoBackground ? 0 : MenuTheme.PieFill(Math.Min(opacity * 17 / 10, 255), true, config.MenuColor);
        firstVertex = list.VtxBuffer.Size;
        ImGuiPie.DrawRing(pieCenter, inner, outer, firstAngle, slice, entries.Length, firstAngle,
            true, true, -1, fill, hover, index => entries[index].Config.Type == ShortcutType.Category || entries[index].Config.PieLinkId.HasValue,
            (index, position, selected, emphasis) =>
            {
                var outside = config.PieLabels == PieLabelMode.Outside;
                var label = outside ? pieCenter + Vector2.Normalize(position - pieCenter) * (outer + 12 * scale) : position;
                PieUI.DrawShortcut(entries[index], emphasis, selected ? hover : fill,
                    config.PieLabels != PieLabelMode.SelectedOnly || selected, label, config.PieLabels != PieLabelMode.Always)(position, selected);
            }, out _);
        pieEntrance.Current().Apply(list, pieCenter, firstVertex: firstVertex);
    }
}
