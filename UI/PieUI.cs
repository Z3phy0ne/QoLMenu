using System;
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using static QoLBar.ShCfg;

namespace QoLBar;

public static class PieUI
{
    private const int MaxLevels = 3;
    private const int MaxItems = 12;
    private static readonly List<Page> pages = new();
    private static Vector2 center;
    private static Vector2 originalMouse;
    private static Vector2 hoverStart;
    private static bool movedMouse;

    private sealed class Ring(List<ShortcutUI> shortcuts, ShortcutUI opener = null, float anchor = 0)
    {
        public readonly List<ShortcutUI> Shortcuts = shortcuts;
        public readonly ShortcutUI Opener = opener;
        public readonly float Anchor = anchor;
        public bool Visited;
        private int rotationSteps;
        private float rotationOffset;
        private float wheelRemainder;

        public float UpdateRotation(float wheel, int divisions, out bool moving)
        {
            wheelRemainder += wheel;
            var steps = (int)wheelRemainder;
            wheelRemainder -= steps;
            rotationSteps = (rotationSteps + steps) % divisions;
            rotationOffset = (rotationOffset - steps) * MathF.Exp(-30f * ImGui.GetIO().DeltaTime);
            if (MathF.Abs(rotationOffset) < 0.005f)
                rotationOffset = 0;
            moving = rotationOffset != 0;
            return (rotationSteps + rotationOffset) * MathF.Tau / divisions;
        }
    }

    private sealed class Page
    {
        public readonly BarUI Bar;
        public readonly List<Ring> Rings;
        public MenuEntrance Entrance;
        public bool BackPressed;

        public Page(BarUI bar)
        {
            Bar = bar;
            Rings = new() { new Ring(bar.children) };
            Entrance.Start(bar.Config.PieAnimation);
        }
    }

    public static bool enabled;

    public static void Draw()
    {
        enabled = true;
        var bars = QoLBar.Plugin.ui.bars;
        if (pages.Count == 0)
        {
            var root = bars.Find(bar => bar.openPie && bar.Config.Hotkey > 0 && bar.CheckConditionSet());
            if (root == null)
                return;

            var config = QoLBar.Config;
            originalMouse = ImGui.GetMousePos();
            center = config.PiesAlwaysCenter ? ImGuiHelpers.MainViewport.GetCenter() : originalMouse;
            hoverStart = center;
            if (config.PiesAlwaysCenter && config.PiesMoveMouse)
                CenterMouse();
            pages.Add(new Page(root));
        }

        var rootBar = pages[0].Bar;
        if (!bars.Contains(rootBar) || !rootBar.CheckConditionSet() || rootBar.Config.Hotkey == 0 || !Game.IsGameFocused)
        {
            Close();
            return;
        }

        while (pages.Count > 1 && (!bars.Contains(pages[^1].Bar) || !pages[^1].Bar.CheckConditionSet()))
        {
            pages.RemoveAt(pages.Count - 1);
            CloseRings(pages[^1], 1);
            pages[^1].Entrance.Start(pages[^1].Bar.Config.PieAnimation);
            CenterMouse();
        }

        var viewport = ImGuiHelpers.MainViewport;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoNav
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;
        if (ImGui.Begin("##QoLBarPie", flags))
            DrawPage(rootBar.openPie);
        ImGui.End();

        if (!rootBar.openPie)
            Close();
    }

    private static void DrawPage(bool held)
    {
        var config = QoLBar.Config;
        var page = pages[^1];
        var mouse = ImGui.GetMousePos();
        var entrance = page.Entrance.Current();
        var menuMouse = entrance.ToMenuPosition(mouse, center);
        var mouseOffset = menuMouse - center;
        var mouseRadius = mouseOffset.Length();
        var mouseAngle = MathF.Atan2(mouseOffset.Y, mouseOffset.X);
        var thickness = MathF.Max(1f, 50f * ImGuiHelpers.GlobalScale * page.Bar.Config.Scale);
        var ringPosition = (mouseRadius - ImGuiPie.InnerRadius) / thickness;
        if (ringPosition < 0)
            CloseRings(page, 1);

        var hoveredLevel = ringPosition < 0 ? -1 : Math.Min((int)ringPosition, page.Rings.Count - 1);
        // Scrolling only affects a ring under the pointer, even when gesture selection extends beyond it.
        var wheelLevel = ringPosition < 0 || ringPosition >= page.Rings.Count ? -1 : (int)ringPosition;
        var wheel = held && wheelLevel >= 0 ? ImGui.GetIO().MouseWheel : 0;
        var opacity = Math.Clamp(config.PieOpacity, 0, 255);
        var hoverOpacity = Math.Min(opacity * 17 / 10, 255);

        ShortcutUI hoveredShortcut = null;
        var hoveredAngle = 0f;
        var mouseOverVisibleRing = wheelLevel == hoveredLevel && hoveredLevel >= 0;
        var selectedRingMoving = false;
        ShortcutUI secondRingFallback = null;
        var secondRingFallbackAngle = 0f;
        var secondRingMoving = false;
        var drawList = ImGui.GetWindowDrawList();
        drawList.PushClipRectFullScreen();
        for (var level = 0; level < page.Rings.Count; level++)
        {
            var ring = page.Rings[level];
            if (wheelLevel >= level)
                ring.Visited = true;
            var entries = ring.Shortcuts.Where(shortcut => shortcut.Config.Type != ShortcutType.Spacer).Take(MaxItems).ToArray();
            var openCategoryIndex = -1;
            if (level + 1 < page.Rings.Count)
            {
                openCategoryIndex = Array.IndexOf(entries, page.Rings[level + 1].Opener);
                if (openCategoryIndex < 0)
                    CloseRings(page, level + 1);
            }

            var divisions = Math.Max(3 * (level + 1), entries.Length);
            var slice = MathF.Tau / divisions;
            var angle = level == 0 ? -MathF.PI / 2 : ring.Anchor;
            if (level == 0 && entries.Length > 0 && !config.PieAlternateAngle)
                angle += MathF.PI - MathF.PI / entries.Length;
            angle += ring.UpdateRotation(level == wheelLevel ? wheel : 0, divisions, out var moving);
            var startAngle = angle - slice * (entries.Length - 1) / 2;
            var inner = ImGuiPie.InnerRadius + level * thickness;
            var canOpenCategory = level < MaxLevels - 1;
            var menuColor = ring.Opener?.CategoryMenuColor ?? page.Bar.Config.MenuColor;
            var color = page.Bar.Config.NoBackground ? 0 : MenuTheme.PieFill(opacity, false, menuColor);
            var hoverColor = page.Bar.Config.NoBackground ? 0 : MenuTheme.PieFill(hoverOpacity, true, menuColor);
            var hovered = ImGuiPie.DrawRing(center, inner, inner + thickness, startAngle, slice, entries.Length,
                mouseAngle, level == hoveredLevel, mouseOverVisibleRing, openCategoryIndex, color, hoverColor,
                index => IsLink(entries[index]) || (canOpenCategory && IsCategory(entries[index])),
                (index, position, selected, emphasis) => DrawShortcut(entries[index], emphasis)(position, selected),
                out var angularIndex);
            if (level == 1 && angularIndex >= 0 && IsCategory(entries[angularIndex]))
            {
                secondRingMoving = moving;
                secondRingFallback = entries[angularIndex];
                secondRingFallbackAngle = startAngle + slice * angularIndex;
            }
            if (level == hoveredLevel)
                selectedRingMoving = moving;
            if (hovered >= 0)
            {
                hoveredShortcut = entries[hovered];
                hoveredAngle = startAngle + slice * hovered;
            }
        }

        var backHovered = pages.Count > 1 && DrawBackButton(menuMouse);
        drawList.PopClipRect();
        entrance.Apply(drawList, center);

        if (!held)
        {
            if (hoveredShortcut != null && !IsLink(hoveredShortcut) && !Keybind.PieInputBlocked)
                hoveredShortcut.OnClick(false, true, false, outsideDraw: true);
            return;
        }

        // Back requires a fresh press on the button.
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            page.BackPressed = backHovered;
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            var goBack = page.BackPressed && backHovered;
            page.BackPressed = false;

            if (goBack)
            {
                pages.RemoveAt(pages.Count - 1);
                CloseRings(pages[^1], 1);
                pages[^1].Entrance.Start(pages[^1].Bar.Config.PieAnimation);
                CenterMouse();
                return;
            }
        }

        // Keep sibling categories reachable across the second ring's outer edge and
        // through gaps in the open third ring.
        var besideSecondRing = ringPosition >= 2 && (wheelLevel == 2 || ringPosition < 2.35f);
        if (held && hoveredShortcut == null && besideSecondRing && secondRingFallback != null
            && (page.Rings.Count < MaxLevels || page.Rings[2].Opener != secondRingFallback))
        {
            hoveredLevel = 1;
            hoveredShortcut = secondRingFallback;
            hoveredAngle = secondRingFallbackAngle;
            selectedRingMoving |= secondRingMoving;
        }

        // Keep the pointer position at the wheel step so movement during easing still counts.
        if (wheel != 0 || hoveredLevel < 0)
        {
            hoverStart = mouse;
            return;
        }
        if (selectedRingMoving || mouse == hoverStart || hoveredShortcut == null)
            return;
        hoverStart = mouse;

        if (IsLink(hoveredShortcut))
        {
            var target = QoLBar.Plugin.ui.bars.Find(bar => bar.Config.PieId == hoveredShortcut.Config.PieLinkId);
            if (target != null && target.CheckConditionSet() && !pages.Exists(previous => previous.Bar == target))
            {
                pages.Add(new Page(target));
                CenterMouse();
            }
            return;
        }

        var next = hoveredLevel + 1;
        if (next < page.Rings.Count && page.Rings[next].Opener == hoveredShortcut)
        {
            if (page.Rings[next].Visited)
                CloseRings(page, next);
            return;
        }

        CloseRings(page, next);
        if (next < MaxLevels && IsCategory(hoveredShortcut))
            page.Rings.Add(new Ring(hoveredShortcut.children, hoveredShortcut, hoveredAngle));
    }

    private static void CloseRings(Page page, int keep)
    {
        if (page.Rings.Count > keep)
            page.Rings.RemoveRange(keep, page.Rings.Count - keep);
    }

    private static bool IsLink(ShortcutUI shortcut) =>
        shortcut.Config.Type == ShortcutType.Command && shortcut.Config.PieLinkId.HasValue;

    private static bool IsCategory(ShortcutUI shortcut) =>
        shortcut.Config.Type == ShortcutType.Category && shortcut.Config.Mode == ShortcutMode.Default;

    private static bool DrawBackButton(Vector2 mouse)
    {
        var hovered = Vector2.DistanceSquared(mouse, center) < ImGuiPie.InnerRadius * ImGuiPie.InnerRadius;
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddCircleFilled(center, ImGuiPie.InnerRadius - 2,
            ImGui.GetColorU32(hovered ? ImGuiCol.ButtonHovered : ImGuiCol.Button));
        const string label = "Back";
        drawList.AddText(center - ImGui.CalcTextSize(label) / 2, ImGui.GetColorU32(ImGuiCol.Text), label);
        return hovered;
    }

    private static void CenterMouse()
    {
        var io = ImGui.GetIO();
        io.WantSetMousePos = true;
        io.MousePos = center;
        hoverStart = center;
        movedMouse = true;
    }

    internal static void Close()
    {
        if (movedMouse && QoLBar.Config.PiesReturnMouse && Game.IsGameFocused)
        {
            var io = ImGui.GetIO();
            var offset = QoLBar.Config.PiesReadjustMouse ? io.MousePos - center : Vector2.Zero;
            io.WantSetMousePos = true;
            io.MousePos = originalMouse + offset;
        }
        pages.Clear();
        movedMouse = false;
    }

    private static Action<Vector2, bool> DrawShortcut(ShortcutUI ui, float emphasis)
    {
        var sh = ui.DisplayedUI.Config;
        var bar = ui.parentBar.Config;
        return (center, hovered) =>
        {
            var name = sh.Name;
            var useIcon = ShortcutUI.ParseName(ref name, out _, out var tooltip, out var icon, out var args);

            var c = ImGui.ColorConvertU32ToFloat4(sh.Color);
            c.W += sh.ColorAnimation / 255f; // Temporary
            if (c.W > 1)
                c = ShortcutUI.AnimateColor(c);
            c.W *= emphasis;
            var color = ImGui.ColorConvertFloat4ToU32(c);

            var drawList = ImGui.GetWindowDrawList();
            if (useIcon)
            {
                ImGui.SetWindowFontScale(bar.Scale);

                var hasArgs = !string.IsNullOrEmpty(args);

                TextureDictionary texd = null;
                if (hasArgs)
                {
                    if (args.Contains("l"))
                        texd = QoLBar.textureDictionaryLR;
                    else if (args.Contains("h"))
                        texd = QoLBar.textureDictionaryHR;
                }

                texd ??= QoLBar.TextureDictionary;

                if (hasArgs && args.Contains("g"))
                    texd = (texd == QoLBar.textureDictionaryLR) ? QoLBar.textureDictionaryGSLR : QoLBar.textureDictionaryGSHR;

                var tex = texd[icon];
                if (tex != null)
                {
                    var size = new Vector2(ImGui.GetFontSize() + ImGui.GetStyle().FramePadding.Y * 2);
                    var pos = center - size / 2;

                    var frameArg = QoLBar.Config.UseIconFrame;
                    if (hasArgs)
                    {
                        if (args.Contains("f"))
                            frameArg = true;
                        else if (args.Contains("n"))
                            frameArg = false;
                    }

                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, 0);
                    drawList.AddIcon(tex, pos, new ImGuiEx.IconSettings
                    {
                        size = size,
                        zoom = sh.IconZoom,
                        offset = new Vector2(sh.IconOffset[0], sh.IconOffset[1]),
                        rotation = sh.IconRotation,
                        flipped = hasArgs && args.Contains("r"),
                        color = color,
                        hovered = hovered,
                        activeTime = 0,
                        frame = frameArg,
                    });
                    ImGui.PopStyleColor();
                }
            }
            else
            {
                ImGui.SetWindowFontScale(bar.Scale * bar.FontScale);

                var textSize = ImGui.CalcTextSize(name);
                drawList.AddText(center - (textSize / 2), color, name);
            }

            ImGui.SetWindowFontScale(1);

            if (hovered && tooltip != string.Empty)
                ImGui.SetTooltip(tooltip);
        };
    }
}