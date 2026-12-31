using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace QoLBar;

public enum MenuAnimation
{
    None,
    Fade,
    Rise,
    Slide,
    Zoom,
    Pop,
}

internal struct MenuEntrance
{
    private MenuAnimation animation;
    private double startedAt;
    private double duration;

    internal void Start(MenuAnimation style, float seconds)
    {
        animation = style;
        duration = float.IsFinite(seconds) && seconds > 0 ? Math.Clamp(seconds, 0.08f, 0.8f) : style == MenuAnimation.Pop ? 0.30 : 0.22;
        startedAt = ImGui.GetTime();
    }

    internal readonly EntranceFrame Current()
    {
        if (animation == MenuAnimation.None || QoLBar.Config.ReducedMotion)
            return EntranceFrame.Rest;

        var progress = (float)Math.Clamp((ImGui.GetTime() - startedAt) / duration, 0, 1);
        return Sample(animation, progress, ImGuiHelpers.GlobalScale);
    }

    internal static EntranceFrame Sample(MenuAnimation style, float progress, float uiScale)
    {
        if (style == MenuAnimation.None || progress >= 1)
            return EntranceFrame.Rest;

        var remaining = 1 - progress;
        var ease = 1 - remaining * remaining * remaining;
        var opacity = Math.Clamp(0.15f + 0.85f * ease, 0, 1);
        var distance = 20 * uiScale * (1 - ease);
        return style switch
        {
            MenuAnimation.Fade => new EntranceFrame(opacity, 1, Vector2.Zero),
            MenuAnimation.Rise => new EntranceFrame(opacity, 1, new Vector2(0, distance)),
            MenuAnimation.Slide => new EntranceFrame(opacity, 1, new Vector2(-distance, 0)),
            MenuAnimation.Zoom => new EntranceFrame(opacity, 0.76f + 0.24f * ease, Vector2.Zero),
            MenuAnimation.Pop => new EntranceFrame(opacity,
                1 + 0.32f * (3.4f * (progress - 1) + 2.4f) * remaining * remaining, Vector2.Zero),
            _ => EntranceFrame.Rest,
        };
    }
}

internal readonly record struct EntranceFrame(float Opacity, float Scale, Vector2 Offset)
{
    internal static readonly EntranceFrame Rest = new(1, 1, Vector2.Zero);

    internal Vector2 ToMenuPosition(Vector2 position, Vector2 origin) =>
        origin + (position - origin - Offset) / Scale;

    private Vector2 ToScreenPosition(Vector2 position, Vector2 origin) =>
        origin + (position - origin) * Scale + Offset;

    internal void ApplyWindow()
    {
        if (this == Rest)
            return;

        var viewport = ImGui.GetWindowViewport();
        var origin = ImGui.GetWindowPos() + ImGui.GetWindowSize() / 2;
        Apply(ImGui.GetWindowDrawList(), origin, true, viewport.Pos, viewport.Pos + viewport.Size);
    }

    internal void Apply(ImDrawListPtr drawList, Vector2 origin, bool moveClipRects = false,
        Vector2 viewportMin = default, Vector2 viewportMax = default, int firstVertex = 0)
    {
        if (this == Rest)
            return;

        foreach (ref var vertex in drawList.VtxBuffer.AsSpan()[firstVertex..])
        {
            vertex.Pos = ToScreenPosition(vertex.Pos, origin);
            var alpha = (uint)((vertex.Col >> 24) * Opacity);
            vertex.Col = (vertex.Col & 0x00FFFFFFu) | (alpha << 24);
        }

        if (!moveClipRects || (Scale == 1 && Offset == Vector2.Zero))
            return;

        foreach (ref var command in drawList.CmdBuffer.AsSpan())
        {
            if (command.ElemCount == 0)
                continue;

            var clip = command.ClipRect;
            var min = Vector2.Clamp(ToScreenPosition(new Vector2(clip.X, clip.Y), origin), viewportMin, viewportMax);
            var max = Vector2.Clamp(ToScreenPosition(new Vector2(clip.Z, clip.W), origin), viewportMin, viewportMax);
            command.ClipRect = new Vector4(min.X, min.Y, max.X, max.Y);
        }
    }
}
