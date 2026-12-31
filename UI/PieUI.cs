using System;
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.GamePad;
using Dalamud.Interface.Utility;
using static QoLBar.ShCfg;

namespace QoLBar;

public enum PieLabelMode { Always, SelectedOnly, Outside }

public static class PieUI
{
    private const int MaxLevels = 3;
    private const int MaxItems = 12;
    private static readonly List<Page> pages = new();
    private static Vector2 center;
    private static Vector2 originalMouse;
    private static Vector2 hoverStart;
    private static bool movedMouse;
    private static bool latched;
    private static BarUI suppressedRoot;
    private static readonly Dictionary<(Guid Bar, Guid Ring), int> rememberedRotation = new();

    private sealed class Ring(List<ShortcutUI> shortcuts, ShortcutUI opener = null, float anchor = 0)
    {
        public readonly List<ShortcutUI> Shortcuts = shortcuts;
        public readonly ShortcutUI Opener = opener;
        public readonly float Anchor = anchor;
        public bool Visited;
        private int rotationSteps;
        private float rotationOffset;
        private float wheelRemainder;
        internal int RotationSteps { get => rotationSteps; set => rotationSteps = value; }

        public float UpdateRotation(float wheel, int divisions, out bool moving)
        {
            wheelRemainder += wheel;
            var steps = (int)wheelRemainder;
            wheelRemainder -= steps;
            rotationSteps = (rotationSteps + steps) % divisions;
            rotationOffset = (rotationOffset - steps) * MathF.Exp(-30f * ImGui.GetIO().DeltaTime);
            if (MathF.Abs(rotationOffset) < 0.005f)
                rotationOffset = 0;
            if (QoLBar.Config.ReducedMotion)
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
        public Guid PressedShortcut;
        public int KeyboardIndex = -1;
        public Vector2 PreviousMouse;
        public bool UsingKeyboard;
        public float? StickAngle;
        public readonly ShortcutUI RootCategory;

        public Page(BarUI bar, ShortcutUI rootCategory = null)
        {
            Bar = bar;
            RootCategory = rootCategory;
            Rings = new() { CreateRing(bar, rootCategory?.children ?? bar.children, rootCategory) };
            Entrance.Start(bar.Config.PieAnimation, bar.Config.PieAnimationDuration);
        }
    }

    public static bool enabled;

    private static Ring CreateRing(BarUI bar, List<ShortcutUI> shortcuts, ShortcutUI opener = null, float anchor = 0)
    {
        var ring = new Ring(shortcuts, opener, anchor);
        if (bar.Config.RememberPieRotation && bar.Config.PieId is Guid id)
            ring.RotationSteps = rememberedRotation.GetValueOrDefault((id, opener?.Config.Id ?? Guid.Empty));
        return ring;
    }

    internal static void OpenFromPalette(BarUI bar, ShortcutUI category = null)
    {
        Close();
        originalMouse = ImGui.GetMousePos();
        center = ImGuiHelpers.MainViewport.GetCenter();
        hoverStart = center;
        latched = true;
        pages.Add(new Page(bar, category));
        CenterMouse();
    }

    private static void Back()
    {
        var page = pages[^1];
        if (page.Rings.Count > 1)
        {
            CloseRings(page, page.Rings.Count - 1);
            page.KeyboardIndex = -1;
        }
        else if (pages.Count > 1)
        {
            pages.RemoveAt(pages.Count - 1);
            var previous = pages[^1];
            CloseRings(previous, 1);
            previous.Entrance.Start(previous.Bar.Config.PieAnimation, previous.Bar.Config.PieAnimationDuration);
            previous.KeyboardIndex = -1;
        }
        else if (page.RootCategory != null)
            pages[^1] = new Page(page.Bar);
        else
        {
            Cancel();
            return;
        }
        CenterMouse();
        pages[^1].PreviousMouse = center;
        pages[^1].StickAngle = null;
        pages[^1].UsingKeyboard = pages[^1].Rings.Count > 1;
    }

    private static void Cancel()
    {
        suppressedRoot = pages[0].Bar;
        Close();
    }

    public static void Draw()
    {
        enabled = true;
        var bars = QoLBar.Plugin.ui.bars;
        if (pages.Count == 0 && !Keybind.PieInputBlocked && QoLBar.Config.PieController
            && QoLBar.Config.PieControllerBar is Guid controllerBar
            && DalamudApi.GamepadState is { } controller
            && ((controller.Pressed(GamepadButtons.L3) > 0 && controller.Raw(GamepadButtons.R3) > 0)
                || (controller.Pressed(GamepadButtons.R3) > 0 && controller.Raw(GamepadButtons.L3) > 0))
            && bars.Find(bar => bar.Config.PieId == controllerBar && bar.CheckConditionSet()) is { } controllerRoot)
            OpenFromPalette(controllerRoot);

        if (suppressedRoot != null && !suppressedRoot.openPie)
            suppressedRoot = null;
        if (pages.Count == 0)
        {
            var root = bars.Find(bar => bar != suppressedRoot && bar.openPie && bar.Config.Hotkey > 0 && bar.CheckConditionSet());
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
        if (!bars.Contains(rootBar) || !rootBar.CheckConditionSet() || (!latched && rootBar.Config.Hotkey == 0) || !Game.IsGameFocused)
        {
            Close();
            return;
        }

        while (pages.Count > 1 && (!bars.Contains(pages[^1].Bar) || !pages[^1].Bar.CheckConditionSet()))
        {
            pages.RemoveAt(pages.Count - 1);
            CloseRings(pages[^1], 1);
            pages[^1].Entrance.Start(pages[^1].Bar.Config.PieAnimation, pages[^1].Bar.Config.PieAnimationDuration);
            CenterMouse();
        }

        var gamepad = QoLBar.Config.PieController ? DalamudApi.GamepadState : null;
        if (ImGui.IsKeyPressed(ImGuiKey.Backspace, false) || gamepad?.Pressed(GamepadButtons.North) > 0)
        {
            Cancel();
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false) || gamepad?.Pressed(GamepadButtons.East) > 0)
        {
            Back();
            return;
        }

        var viewport = ImGuiHelpers.MainViewport;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoNav
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;
        if (ImGui.Begin("##QoLBarPie", flags))
            DrawPage(latched || rootBar.openPie);
        ImGui.End();

        if (!latched && !rootBar.openPie)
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
        var barConfig = page.Bar.Config;
        var targetScale = config.LargerPieTargets ? 1.25f : 1f;
        var deadZone = Math.Clamp(float.IsFinite(barConfig.PieDeadZone) ? barConfig.PieDeadZone : 30, 14, 100) * targetScale;
        var width = Math.Clamp(float.IsFinite(barConfig.PieRingWidth) ? barConfig.PieRingWidth : 50, 20, 100);
        var thickness = MathF.Max(1f, width * ImGuiHelpers.GlobalScale * barConfig.Scale * targetScale);
        var stick = config.PieController && held ? DalamudApi.GamepadState.LeftStick : Vector2.Zero;
        var stickActive = stick.LengthSquared() >= 0.18f;
        var previous = ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false) || ImGui.IsKeyPressed(ImGuiKey.UpArrow, false);
        var nextKey = ImGui.IsKeyPressed(ImGuiKey.RightArrow, false) || ImGui.IsKeyPressed(ImGuiKey.DownArrow, false);
        var controllerConfirm = config.PieController && DalamudApi.GamepadState.Pressed(GamepadButtons.South) > 0;
        var confirm = held && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || controllerConfirm);

        if (mouse != page.PreviousMouse && !stickActive)
        {
            page.UsingKeyboard = false;
            page.StickAngle = null;
        }
        page.PreviousMouse = mouse;
        if (held && (previous || nextKey))
        {
            page.UsingKeyboard = true;
            page.StickAngle = null;
        }
        if (stickActive) page.StickAngle = MathF.Atan2(-stick.Y, stick.X);

        var usingDirectionInput = page.StickAngle.HasValue || page.UsingKeyboard;
        var mouseRadius = usingDirectionInput ? deadZone + (page.Rings.Count - 0.5f) * thickness : mouseOffset.Length();
        var mouseAngle = page.StickAngle ?? MathF.Atan2(mouseOffset.Y, mouseOffset.X);
        var ringPosition = (mouseRadius - deadZone) / thickness;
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
            var entries = ring.Shortcuts.Where(shortcut => shortcut.Config.Type != ShortcutType.Spacer && (shortcut.IsAvailable || shortcut.Config.DimUnavailable)).Take(MaxItems).ToArray();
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
            angle += ring.UpdateRotation(level == wheelLevel && !usingDirectionInput ? wheel : 0, divisions, out var moving);
            if (barConfig.RememberPieRotation && barConfig.PieId is Guid id && wheel != 0 && level == wheelLevel)
                rememberedRotation[(id, ring.Opener?.Config.Id ?? Guid.Empty)] = ring.RotationSteps;
            var startAngle = angle - slice * (entries.Length - 1) / 2;
            var inner = deadZone + level * thickness;
            var canOpenCategory = level < MaxLevels - 1;
            var menuColor = ring.Opener?.CategoryMenuColor ?? page.Bar.Config.MenuColor;
            var color = page.Bar.Config.NoBackground ? 0 : MenuTheme.PieFill(opacity, false, menuColor);
            var hoverColor = page.Bar.Config.NoBackground ? 0 : MenuTheme.PieFill(hoverOpacity, true, menuColor);
            var selectionAngle = mouseAngle;
            if (level == hoveredLevel && page.UsingKeyboard && !page.StickAngle.HasValue && entries.Length > 0)
            {
                if (previous || nextKey)
                {
                    var direction = previous ? -1 : 1;
                    if (page.KeyboardIndex < 0)
                        page.KeyboardIndex = previous ? 0 : -1;
                    for (var attempt = 0; attempt < entries.Length; attempt++)
                    {
                        page.KeyboardIndex = (page.KeyboardIndex + direction + entries.Length) % entries.Length;
                        if (entries[page.KeyboardIndex].IsAvailable) break;
                    }
                }
                page.KeyboardIndex = Math.Clamp(page.KeyboardIndex, 0, entries.Length - 1);
                selectionAngle = startAngle + slice * page.KeyboardIndex;
            }
            var hovered = ImGuiPie.DrawRing(center, inner, inner + thickness, startAngle, slice, entries.Length,
                selectionAngle, level == hoveredLevel, mouseOverVisibleRing, openCategoryIndex, color, hoverColor,
                index => IsLink(entries[index]) || (canOpenCategory && IsCategory(entries[index])),
                (index, position, selected, emphasis) =>
                {
                    var labelPosition = barConfig.PieLabels == PieLabelMode.Outside
                        ? center + Vector2.Normalize(position - center) * (inner + thickness + 12 * ImGuiHelpers.GlobalScale)
                        : position;
                    DrawShortcut(entries[index], entries[index].IsAvailable ? emphasis : emphasis * 0.4f,
                        selected ? hoverColor : color, barConfig.PieLabels != PieLabelMode.SelectedOnly || selected, labelPosition,
                        barConfig.PieLabels != PieLabelMode.Always)(position, selected);
                },
                out var angularIndex, Math.Clamp(config.PieOutlineWidth, 1, 7), config.HighContrastPie ? 0xFFFFFFFFu : MenuTheme.PieOutline, config.PieSelectionMarker);
            if (level == 1 && angularIndex >= 0 && entries[angularIndex].IsAvailable && IsCategory(entries[angularIndex]))
            {
                secondRingMoving = moving;
                secondRingFallback = entries[angularIndex];
                secondRingFallbackAngle = startAngle + slice * angularIndex;
            }
            if (level == hoveredLevel)
                selectedRingMoving = moving;
            if (hovered >= 0 && entries[hovered].IsAvailable)
            {
                hoveredShortcut = entries[hovered];
                hoveredAngle = startAngle + slice * hovered;
            }
        }

        var backHovered = (pages.Count > 1 || latched) && DrawBackButton(menuMouse, deadZone);
        drawList.PopClipRect();
        entrance.Apply(drawList, center);

        if (!held)
        {
            if (!page.Bar.Config.PieClickToRun && !usingDirectionInput && hoveredShortcut != null && !IsLink(hoveredShortcut) && !Keybind.PieInputBlocked)
                hoveredShortcut.OnClick(false, true, false, outsideDraw: true);
            return;
        }

        // Back requires a fresh press on the button.
        var clickToRun = latched || page.Bar.Config.PieClickToRun;
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            page.BackPressed = backHovered;
            page.PressedShortcut = backHovered ? Guid.Empty : hoveredShortcut?.Config.Id ?? Guid.Empty;
        }
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            var goBack = page.BackPressed && backHovered;
            page.BackPressed = false;
            confirm |= clickToRun && page.PressedShortcut != Guid.Empty && page.PressedShortcut == hoveredShortcut?.Config.Id;
            page.PressedShortcut = Guid.Empty;
            if (goBack)
            {
                Back();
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
        if (!confirm && (wheel != 0 || hoveredLevel < 0))
        {
            hoverStart = mouse;
            return;
        }
        if (hoveredShortcut == null || (!confirm && (usingDirectionInput || selectedRingMoving || mouse == hoverStart)))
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

        if (confirm && !IsCategory(hoveredShortcut))
        {
            hoveredShortcut.OnClick(false, true, false, outsideDraw: true);
            Cancel();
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
        {
            page.Rings.Add(CreateRing(page.Bar, hoveredShortcut.children, hoveredShortcut, hoveredAngle));
            page.KeyboardIndex = -1;
        }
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

    private static bool DrawBackButton(Vector2 mouse, float radius)
    {
        var hovered = Vector2.DistanceSquared(mouse, center) < radius * radius;
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddCircleFilled(center, radius - 2,
            ImGui.GetColorU32(hovered ? ImGuiCol.ButtonHovered : ImGuiCol.Button));
        var label = pages.Count == 1 && pages[0].RootCategory == null ? "Close" : "Back";
        drawList.AddText(center - ImGui.CalcTextSize(label) / 2, ImGui.GetColorU32(ImGuiCol.Text), label);
        if (pages.Count > 1 || pages[^1].RootCategory != null)
        {
            var previous = MenuLibrary.Label(pages[Math.Max(0, pages.Count - 2)].Bar.Config);
            var path = string.Join(" / ", pages.Select(page => page.RootCategory is { } opener
                ? MenuLibrary.Label(opener.Config) : MenuLibrary.Label(page.Bar.Config)));
            var breadcrumb = path.Length > 75 ? $"…{path[^74..]}" : path;
            var size = ImGui.CalcTextSize(breadcrumb);
            var position = center + new Vector2(-size.X / 2, -radius - size.Y - 5);
            drawList.AddRectFilled(position - new Vector2(5, 2), position + size + new Vector2(5, 2),
                ImGui.GetColorU32(ImGuiCol.PopupBg), 4);
            drawList.AddText(position, ImGui.GetColorU32(ImGuiCol.Text), breadcrumb);
            if (hovered) ImGui.SetTooltip($"Back to {previous}");
        }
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
        latched = false;
        movedMouse = false;
    }

    internal static Action<Vector2, bool> DrawShortcut(ShortcutUI ui, float emphasis, uint fill = 0, bool showLabel = true, Vector2? labelPosition = null, bool showIconLabel = false)
    {
        var sh = ui.DisplayedUI.Config;
        var bar = ui.parentBar.Config;
        return (center, hovered) =>
        {
            var name = sh.Name;
            var useIcon = ShortcutUI.ParseName(ref name, out var subName, out var tooltip, out var icon, out var args);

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
            if (showLabel && (!useIcon || showIconLabel))
            {
                if (useIcon)
                    name = string.IsNullOrEmpty(subName) ? tooltip : subName;
                ImGui.SetWindowFontScale(bar.Scale * bar.FontScale);

                var textSize = ImGui.CalcTextSize(name);
                var label = sh.Color == 0xFFFFFFFF ? ImGui.ColorConvertFloat4ToU32(MenuTheme.ReadableText(fill, c)) : color;
                var position = labelPosition ?? center;
                if (useIcon && position == center) position.Y += ImGui.GetFontSize();
                drawList.AddText(position - textSize / 2, label, name);
            }

            ImGui.SetWindowFontScale(1);

            if (hovered && tooltip != string.Empty)
                ImGui.SetTooltip(tooltip);
        };
    }
}