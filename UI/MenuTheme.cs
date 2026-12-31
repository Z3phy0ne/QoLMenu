using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace QoLBar;

internal static class MenuTheme
{
    internal static readonly Vector4 AccentText = Color(0xD5C5FF);
    internal static readonly Vector4 MutedText = Color(0xAEADC5);
    internal static readonly Vector4 Panel = Color(0x17192B);
    internal static readonly Vector4 BarBackground = Color(0x111321, 0.97f);
    internal static readonly Vector4 CategoryBackground = Color(0x1B1D30, 0.99f);
    internal static readonly Vector4 AccentButton = Color(0x513E83);
    internal static readonly Vector4 AccentHover = Color(0x6952A5);
    internal static readonly Vector4 AccentActive = Color(0x795EBD);
    internal const uint PieOutline = 0xFFFFE6D7;

    private static readonly (ImGuiCol Slot, Vector4 Value)[] Colors =
    [
        (ImGuiCol.Text, Color(0xF1EFFA)),
        (ImGuiCol.TextDisabled, MutedText),
        (ImGuiCol.WindowBg, BarBackground),
        (ImGuiCol.ChildBg, Vector4.Zero),
        (ImGuiCol.PopupBg, CategoryBackground),
        (ImGuiCol.Border, Color(0x393650)),
        (ImGuiCol.BorderShadow, Vector4.Zero),
        (ImGuiCol.TitleBg, Color(0x111321)),
        (ImGuiCol.TitleBgActive, Color(0x1C1B30)),
        (ImGuiCol.TitleBgCollapsed, Color(0x111321, 0.85f)),
        (ImGuiCol.FrameBg, Color(0x262940)),
        (ImGuiCol.FrameBgHovered, Color(0x333450)),
        (ImGuiCol.FrameBgActive, Color(0x41385D)),
        (ImGuiCol.Button, Color(0x282B42)),
        (ImGuiCol.ButtonHovered, Color(0x3D3559)),
        (ImGuiCol.ButtonActive, AccentButton),
        (ImGuiCol.Header, Color(0x383052)),
        (ImGuiCol.HeaderHovered, Color(0x473965)),
        (ImGuiCol.HeaderActive, AccentButton),
        (ImGuiCol.Tab, Color(0x212338)),
        (ImGuiCol.TabHovered, AccentHover),
        (ImGuiCol.TabActive, AccentButton),
        (ImGuiCol.CheckMark, AccentText),
        (ImGuiCol.SliderGrab, Color(0xA991F0)),
        (ImGuiCol.SliderGrabActive, AccentText),
        (ImGuiCol.ScrollbarBg, Color(0x141627, 0.65f)),
        (ImGuiCol.ScrollbarGrab, Color(0x44415E)),
        (ImGuiCol.ScrollbarGrabHovered, Color(0x645A87)),
        (ImGuiCol.ScrollbarGrabActive, AccentButton),
        (ImGuiCol.Separator, Color(0x37354D)),
        (ImGuiCol.SeparatorHovered, AccentHover),
        (ImGuiCol.SeparatorActive, AccentActive),
        (ImGuiCol.TableHeaderBg, Color(0x26273D)),
        (ImGuiCol.TableBorderStrong, Color(0x393650)),
        (ImGuiCol.TableBorderLight, Color(0x2B2C43)),
        (ImGuiCol.TableRowBg, Color(0x1A1C2E)),
        (ImGuiCol.TableRowBgAlt, Color(0x202237)),
        (ImGuiCol.ResizeGrip, Color(0x625382, 0.45f)),
        (ImGuiCol.ResizeGripHovered, AccentHover),
        (ImGuiCol.ResizeGripActive, AccentActive),
        (ImGuiCol.TextSelectedBg, Color(0x795EBD, 0.45f)),
    ];

    internal static Scope Push()
    {
        foreach (var (slot, value) in Colors)
            ImGui.PushStyleColor(slot, value);

        var scale = ImGuiHelpers.GlobalScale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 8 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 6 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, 5 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 6 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, scale);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, scale);
        return new Scope();
    }

    internal static void Section(string title)
    {
        ImGui.TextColored(AccentText, title);
        ImGui.Separator();
        ImGui.Spacing();
    }

    internal static void PushAccentButton()
    {
        ImGui.PushStyleColor(ImGuiCol.Button, AccentButton);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, AccentHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, AccentActive);
    }

    internal static Vector4 CustomBackground(uint color, float alpha, float highlight = 0)
    {
        var tint = ImGui.ColorConvertU32ToFloat4(color);
        tint = Vector4.Lerp(tint, Vector4.One, highlight);
        tint.W = alpha;
        return tint;
    }

    internal static uint PieFill(int alpha, bool selected, uint? menuColor)
    {
        var opacity = alpha / 255f;
        var fill = menuColor is uint color
            ? CustomBackground(color, opacity, selected ? 0.22f : 0)
            : Color(selected ? 0x5C498Du : 0x1F2239u, opacity);
        return ImGui.ColorConvertFloat4ToU32(fill);
    }

    internal static Vector4 ReadableText(uint fill, Vector4 fallback)
    {
        var bg = ImGui.ColorConvertU32ToFloat4(fill);
        var brightness = bg.X * 0.2126f + bg.Y * 0.7152f + bg.Z * 0.0722f;
        return bg.W >= 0.56f && brightness >= 0.64f ? Color(0x171323, fallback.W) : fallback;
    }

    private static Vector4 Color(uint rgb, float alpha = 1) =>
        new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

    internal readonly struct Scope : IDisposable
    {
        public void Dispose()
        {
            ImGui.PopStyleVar(9);
            ImGui.PopStyleColor(Colors.Length);
        }
    }
}
