using System;
using System.Numerics;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Lumina.Excel;

namespace QoLBar;

// I can't believe C# wont let me just add this to the fucking class
public static class ImGuiEx
{
    public static void SetItemTooltip(string s, ImGuiHoveredFlags flags = ImGuiHoveredFlags.None)
    {
        if (ImGui.IsItemHovered(flags))
            ImGui.SetTooltip(s);
    }

    // Why is this not a basic feature of ImGui...
    private static readonly Stack<float> fontScaleStack = new();
    private static float curScale = 1;
    public static void PushFontScale(float scale)
    {
        fontScaleStack.Push(curScale);
        curScale = scale;
        ImGui.SetWindowFontScale(curScale);
    }

    public static void PopFontScale()
    {
        curScale = fontScaleStack.Pop();
        ImGui.SetWindowFontScale(curScale);
    }

    public static void PushFontSize(float size) => PushFontScale(size / ImGui.GetFont().FontSize);

    public static void PopFontSize() => PopFontScale();

    public static float GetFontScale() => curScale;

    public static void ClampWindowPosToViewport()
    {
        var viewport = ImGui.GetWindowViewport();
        if (ImGui.IsWindowAppearing() || viewport.ID != ImGuiHelpers.MainViewport.ID) return;

        var pos = viewport.Pos;
        ClampWindowPos(pos, pos + viewport.Size);
    }

    public static void ClampWindowPos(Vector2 max) => ClampWindowPos(Vector2.Zero, max);

    public static void ClampWindowPos(Vector2 min, Vector2 max)
    {
        var pos = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var x = Math.Min(Math.Max(pos.X, min.X), max.X - size.X);
        var y = Math.Min(Math.Max(pos.Y, min.Y), max.Y - size.Y);
        ImGui.SetWindowPos(new Vector2(x, y));
    }

    public static bool IsWindowInMainViewport() => ImGui.GetWindowViewport().ID == ImGuiHelpers.MainViewport.ID;

    public static bool ShouldDrawInViewport() => IsWindowInMainViewport() || Game.IsGameFocused;

    public static void ShouldDrawInViewport(out bool b) => b = ShouldDrawInViewport();

    // Helper function for displaying / hiding windows outside of the main viewport when the game isn't focused, returns the bool to allow using it in if statements to reduce code
    public static bool SetBoolOnGameFocus(ref bool b)
    {
        if (!b)
            b = Game.IsGameFocused;
        return b;
    }

    public static string TryGetClipboardText()
    {
        try { return ImGui.GetClipboardText(); }
        catch { return string.Empty; }
    }

    private static bool sliderEnabled = false;
    private static bool sliderVertical = false;
    private static float sliderInterval = 0;
    private static int lastHitInterval = 0;
    private static Action<bool, bool, bool> sliderAction;
    public static void SetupSlider(bool vertical, float interval, Action<bool, bool, bool> action)
    {
        sliderEnabled = true;
        sliderVertical = vertical;
        sliderInterval = interval;
        lastHitInterval = 0;
        sliderAction = action;
    }

    public static void DoSlider()
    {
        if (!sliderEnabled) return;

        // You can blame ImGui for this
        var popupOpen = !ImGui.IsPopupOpen("_SLIDER") && ImGui.IsPopupOpen(default, ImGuiPopupFlags.AnyPopup);
        if (!popupOpen)
        {
            ImGuiHelpers.ForceNextWindowMainViewport();
            ImGui.SetNextWindowPos(new Vector2(-100));
            ImGui.OpenPopup("_SLIDER", ImGuiPopupFlags.NoOpenOverItems);
            if (!ImGui.BeginPopup("_SLIDER")) return;
        }

        var drag = sliderVertical ? ImGui.GetMouseDragDelta().Y : ImGui.GetMouseDragDelta().X;
        var dragInterval = (int)(drag / sliderInterval);
        var hit = false;
        var increment = false;
        if (dragInterval > lastHitInterval)
        {
            hit = true;
            increment = true;
        }
        else if (dragInterval < lastHitInterval)
            hit = true;

        var closing = !ImGui.IsMouseDown(ImGuiMouseButton.Left);

        if (lastHitInterval != dragInterval)
        {
            while (lastHitInterval != dragInterval)
            {
                lastHitInterval += increment ? 1 : -1;
                sliderAction(hit, increment, closing && lastHitInterval == dragInterval);
            }
        }
        else
            sliderAction(false, false, closing);

        if (closing)
            sliderEnabled = false;

        if (!popupOpen)
            ImGui.EndPopup();
    }

    // ?????????
    public static void PushClipRectFullScreen() => ImGui.GetWindowDrawList().PushClipRectFullScreen();

    public static void TextCopyable(string text)
    {
        ImGui.TextUnformatted(text);

        if (!ImGui.IsItemHovered()) return;
        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (ImGui.IsItemClicked())
            ImGui.SetClipboardText(text);
    }

    public static Vector2 RotateVector(Vector2 v, float a)
    {
        var aCos = (float)Math.Cos(a);
        var aSin = (float)Math.Sin(a);
        return RotateVector(v, aCos, aSin);
    }

    public static Vector2 RotateVector(Vector2 v, float aCos, float aSin) => new(v.X * aCos - v.Y * aSin, v.X * aSin + v.Y * aCos);

    public class IconSettings
    {
        [Flags]
        public enum CooldownStyle
        {
            None = 0,
            Number = 1,
            Disable = 2,
            Cooldown = 4,
            GCDCooldown = 8,
            ChargeCooldown = 16
        }

        public Vector2 size = Vector2.One;
        public float zoom = 1;
        public Vector2 offset = Vector2.Zero;
        public double rotation = 0;
        public bool flipped = false;
        public uint color = 0xFFFFFFFF;
        public bool hovered = false;
        public float activeTime = -1;
        public bool frame = false;
        public float cooldownCurrent = -1;
        public float cooldownMax = -1;
        public uint cooldownAction = 0;
        public CooldownStyle cooldownStyle = CooldownStyle.None;
    }

    public static void AddIcon(this ImDrawListPtr drawList, IDalamudTextureWrap tex, Vector2 pos, IconSettings settings)
    {
        if (tex == null) return;

        var z = 0.5f / settings.zoom;
        var uv1 = new Vector2(0.5f - z + settings.offset.X, 0.5f - z + settings.offset.Y);
        var uv3 = new Vector2(0.5f + z + settings.offset.X, 0.5f + z + settings.offset.Y);

        var p1 = pos;
        var p2 = pos + new Vector2(settings.size.X, 0);
        var p3 = pos + settings.size;
        var p4 = pos + new Vector2(0, settings.size.Y);

        var rCos = (float)Math.Cos(settings.rotation);
        var rSin = (float)-Math.Sin(settings.rotation);
        var uvHalfSize = (uv3 - uv1) / 2;
        var uvCenter = uv1 + uvHalfSize;
        uv1 = uvCenter + RotateVector(-uvHalfSize, rCos, rSin);
        var uv2 = uvCenter + RotateVector(new Vector2(uvHalfSize.X, -uvHalfSize.Y), rCos, rSin);
        uv3 = uvCenter + RotateVector(uvHalfSize, rCos, rSin);
        var uv4 = uvCenter + RotateVector(new Vector2(-uvHalfSize.X, uvHalfSize.Y), rCos, rSin);

        if (settings.hovered && !settings.frame)
            drawList.AddRectFilled(p1, p3, (settings.activeTime != 0) ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : ImGui.GetColorU32(ImGuiCol.ButtonHovered));

        if (!settings.flipped)
            drawList.AddImageQuad(tex.Handle, p1, p2, p3, p4, uv1, uv2, uv3, uv4, settings.color);
        else
            drawList.AddImageQuad(tex.Handle, p2, p1, p4, p3, uv1, uv2, uv3, uv4, settings.color);

        if (settings.cooldownAction > 0)
        {
            settings.cooldownCurrent = Game.GetRecastTimeElapsed(1, settings.cooldownAction);
            settings.cooldownMax = Game.GetRecastTime(1, settings.cooldownAction);
        }

        drawList.AddIconFrame(p1, settings.size, settings.frame, settings.hovered, settings.activeTime, settings.cooldownCurrent, settings.cooldownMax, settings.cooldownStyle);
    }

    private static readonly Vector2 iconFrameUV0 = new(1f / 426f, 141f / 426f);
    private static readonly Vector2 iconFrameUV1 = new(47f / 426f, 187f / 426f);
    private static readonly Vector2 iconHoverUV0 = new(49f / 426f, 238f / 426f);
    private static readonly Vector2 iconHoverUV1 = new(95f / 426f, 284f / 426f);
    private static readonly Vector2 iconHoverFrameUV0 = new(242f / 426f, 143f / 426f);
    private static readonly Vector2 iconHoverFrameUV1 = new(310f / 426f, 211f / 426f);
    private static readonly Vector2 iconClickUV0 = new(241f / 426f, 214f / 426f);
    private static readonly Vector2 iconClickUV1 = new(303f / 426f, 276f / 426f);

    public static void AddIconFrame(this ImDrawListPtr drawList, Vector2 pos, Vector2 size, bool frame, bool hovered, float activeTime, float cooldownCurrent, float cooldownMax, IconSettings.CooldownStyle cooldownStyle)
    {
        var frameSheet = QoLBar.TextureDictionary[TextureDictionary.FrameIconID];
        if (frameSheet == null || frameSheet.Handle == nint.Zero) return;

        var halfSize = size / 2;
        var center = pos + halfSize;
        var frameSize = size * 0.075f;
        var fMin = pos - frameSize;
        var fMax = pos + size + frameSize;

        if (frame && (cooldownMax < 0 || (cooldownStyle & (IconSettings.CooldownStyle.Cooldown | IconSettings.CooldownStyle.Disable)) == 0))
            drawList.AddImage(frameSheet.Handle, fMin, fMax, iconFrameUV0, iconFrameUV1); // Frame

        // Cooldown Spin
        if (cooldownMax > 0)
        {
            var progress = cooldownCurrent / cooldownMax;
            if ((cooldownStyle & IconSettings.CooldownStyle.Disable) != 0)
                drawList.AddIconCooldown(fMin, fMax, 0, 0);
            if ((cooldownStyle & IconSettings.CooldownStyle.GCDCooldown) != 0)
                drawList.AddIconCooldown(fMin, fMax, progress, 1);
            if ((cooldownStyle & IconSettings.CooldownStyle.ChargeCooldown) != 0)
                drawList.AddIconCooldown(fMin, fMax, progress, 2);
            if ((cooldownStyle & IconSettings.CooldownStyle.Cooldown) != 0)
                drawList.AddIconCooldown(fMin, fMax, progress, 0);

            if ((cooldownStyle & IconSettings.CooldownStyle.Number) != 0)
            {
                QoLBar.Font.Push();

                var wantedSize = size.X * 0.75f;
                var str = $"{Math.Ceiling(cooldownMax - cooldownCurrent)}";

                PushFontSize(wantedSize);

                var textSizeHalf = ImGui.CalcTextSize(str) / (2 * ImGuiHelpers.GlobalScale); // I don't know but it works

                // Outline
                using (var font = QoLBar.Font.Lock())
                {
                    var textOutlinePos = center - textSizeHalf + new Vector2(0, wantedSize * 0.05f);
                    drawList.AddText(font.ImFont, wantedSize, textOutlinePos, 0xFF000000, str);

                    var textPos = center - textSizeHalf - Vector2.UnitY;
                    drawList.AddText(font.ImFont, wantedSize, textPos, 0xFFFFFFFF, str);
                }

                PopFontSize();

                QoLBar.Font.Pop();
            }
        }

        if (!frame || !hovered) return;

        drawList.AddImage(frameSheet.Handle, fMin, fMax, iconHoverUV0, iconHoverUV1, 0x85FFFFFF); // Frame Center Glow
        fMax.Y += frameSize.Y * 0.70f; // I love rectangles
        drawList.AddImage(frameSheet.Handle, fMin - (frameSize * 3.5f), fMax + (frameSize * 3.5f), iconHoverFrameUV0, iconHoverFrameUV1); // Edge glow (its a fucking rectangle why)
        if (activeTime == 0) return;

        var animScale = ((activeTime >= 0) ? activeTime : ImGui.GetIO().MouseDownDuration[0]) / 0.2f;
        if (animScale >= 1.5) return;

        var animSize = new Vector2(1.5f) + halfSize * animScale;
        ImGui.GetForegroundDrawList().AddImage(frameSheet.Handle, center - animSize, center + animSize, iconClickUV0, iconClickUV1, ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, 1 - 0.65f * animScale))); // Click
    }

    private const byte maxCooldownPhase = 80;
    private static readonly Vector2 iconCooldownSize = new(44);
    private static readonly Vector2 iconCooldownSection = new(44, 48);
    private static readonly Vector2 iconCooldownSheetSize1 = new(432, 432);
    private static readonly Vector2 iconCooldownSheetSize2 = new(792, 792);
    private static readonly Vector2 iconCooldownUV0Mult1 = iconCooldownSection / iconCooldownSheetSize1;
    private static readonly Vector2 iconCooldownUV0Mult2 = iconCooldownSection / iconCooldownSheetSize2;
    private static readonly Vector2 iconCooldownUV1Add1 = iconCooldownSize / iconCooldownSheetSize1;
    private static readonly Vector2 iconCooldownUV1Add2 = iconCooldownSize / iconCooldownSheetSize2;
    private static readonly Vector2 iconCooldownSheetUVOffset1 = new Vector2(18, -1) / iconCooldownSheetSize1; // Due to squaring
    private static readonly Vector2 iconCooldownSheetUVOffset2 = new Vector2(0, 179) / iconCooldownSheetSize2;

    public static void AddIconCooldown(this ImDrawListPtr drawList, Vector2 min, Vector2 max, float progress, byte style)
    {
        var cooldownSheet = style switch
        {
            0 => QoLBar.TextureDictionary[TextureDictionary.GetSafeIconID(1)],
            1 => QoLBar.TextureDictionary[TextureDictionary.GetSafeIconID(2)],
            2 => QoLBar.TextureDictionary[TextureDictionary.GetSafeIconID(2)],
            _ => null
        };

        if (cooldownSheet == null || cooldownSheet.Handle == nint.Zero) return;

        var phase = (byte)Math.Min(Math.Max(Math.Ceiling(maxCooldownPhase * progress), 0), maxCooldownPhase);
        var row = Math.DivRem(phase, 9, out var column);
        var uv0 = new Vector2(column, row);
        Vector2 uv1;
        switch (style)
        {
            case 0:
                min += Vector2.One;
                max -= Vector2.One;
                uv0 = uv0 * iconCooldownUV0Mult1 + iconCooldownSheetUVOffset1;
                uv1 = uv0 + iconCooldownUV1Add1;
                break;
            case 1:
                uv0 = uv0 * iconCooldownUV0Mult2 + iconCooldownSheetUVOffset2;
                uv1 = uv0 + iconCooldownUV1Add2;
                break;
            default:
                uv0 = uv0 * iconCooldownUV0Mult2 + iconCooldownSheetUVOffset2 + new Vector2(0.5f, 0);
                uv1 = uv0 + iconCooldownUV1Add2;
                break;
        }

        drawList.AddImage(cooldownSheet.Handle, min, max, uv0, uv1);
    }

    private static void DrawIcon(IDalamudTextureWrap icon, IconSettings settings) => ImGui.GetWindowDrawList().AddIcon(icon, ImGui.GetItemRectMin(), settings);

    public static void Icon(IDalamudTextureWrap icon, IconSettings settings)
    {
        ImGui.Dummy(settings.size);
        DrawIcon(icon, settings);
    }

    public static bool IconButton(string id, IDalamudTextureWrap icon, IconSettings settings)
    {
        var ret = ImGui.InvisibleButton(id, settings.size);
        settings.activeTime = (settings.activeTime >= 0) ? settings.activeTime : (ImGui.IsItemActive() ? -1 : 0);
        settings.hovered = settings.activeTime > 0 || ImGui.IsItemHovered(ImGuiHoveredFlags.RectOnly);
        DrawIcon(icon, settings);
        return ret;
    }

    // 😔
    public static bool AddHeaderIconButton(string id, int icon, float zoom, Vector2 offset, float rotation, uint color, string args)
    {
        if (ImGui.IsWindowCollapsed()) return false;

        var scale = ImGuiHelpers.GlobalScale;
        var prevCursorPos = ImGui.GetCursorPos();
        var buttonSize = new Vector2(20 * scale);
        var buttonPos = new Vector2(ImGui.GetWindowWidth() - buttonSize.X - 34 * scale - ImGui.GetStyle().FramePadding.X * 2, 2);
        ImGui.SetCursorPos(buttonPos);
        PushClipRectFullScreen();

        var pressed = false;
        ImGui.InvisibleButton(id, buttonSize);
        var itemMin = ImGui.GetItemRectMin();
        var itemMax = ImGui.GetItemRectMax();
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(itemMin, itemMax, false))
        {
            var halfSize = ImGui.GetItemRectSize() / 2;
            var center = itemMin + halfSize;
            ImGui.GetWindowDrawList().AddCircleFilled(center, halfSize.X, ImGui.GetColorU32(ImGui.IsMouseDown(ImGuiMouseButton.Left) ? ImGuiCol.ButtonActive : ImGuiCol.ButtonHovered));
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
                pressed = true;
        }

        ImGui.SetCursorPos(buttonPos);
        ShortcutUI.DrawIcon(icon, new IconSettings
        {
            size = buttonSize,
            zoom = zoom,
            offset = offset,
            rotation = rotation,
            color = color
        }, args, false, true);

        ImGui.PopClipRect();
        ImGui.SetCursorPos(prevCursorPos);

        return pressed;
    }

    private static string search = string.Empty;
    private static HashSet<uint> filtered;
    public static bool ExcelSheetCombo<T>(string id, [NotNullWhen(true)] out T? selected, Func<ExcelSheet<T>, string> getPreview, ImGuiComboFlags flags, Func<T, string, bool> searchPredicate, Func<T, bool> selectableDrawing) where T : struct, IExcelRow<T>
    {
        var sheet = DalamudApi.DataManager.GetExcelSheet<T>();
        return ExcelSheetCombo(id, out selected, getPreview(sheet), flags, sheet, searchPredicate, selectableDrawing);
    }

    public static bool ExcelSheetCombo<T>(string id, [NotNullWhen(true)] out T? selected, string preview, ImGuiComboFlags flags, ExcelSheet<T> sheet, Func<T, string, bool> searchPredicate, Func<T, bool> drawRow) where T : struct, IExcelRow<T>
    {
        selected = null;
        if (!ImGui.BeginCombo(id, preview, flags)) return false;

        if (ImGui.IsWindowAppearing() && ImGui.IsWindowFocused() && !ImGui.IsAnyItemActive())
        {
            search = string.Empty;
            filtered = null;
            ImGui.SetKeyboardFocusHere(0);
        }

        if (ImGui.InputText("##ExcelSheetComboSearch", ref search, 128))
            filtered = null;

        filtered ??= sheet.Where(s => searchPredicate(s, search)).Select(s => s.RowId).ToHashSet();

        var i = 0;
        foreach (var rowID in filtered)
        {
            if (sheet.GetRowOrDefault(rowID) is not { } row) continue;

            ImGui.PushID(i++);
            if (drawRow(row))
                selected = row;
            ImGui.PopID();

            if (selected == null) continue;
            ImGui.EndCombo();
            return true;
        }

        ImGui.EndCombo();
        return false;
    }
}

// Modified version of https://gist.github.com/thennequin/64b4b996ec990c6ddc13a48c6a0ba68c
public static class ImGuiPie
{
    public const float InnerRadius = 30f;

    public static int DrawRing(Vector2 center, float innerRadius, float outerRadius, float startAngle,
        float slice, int count, float mouseAngle, bool hitTest, bool insideRing, int openCategoryIndex,
        uint color, uint hoverColor, Func<int, bool> isNavigation, Action<int, Vector2, bool, float> drawItem,
        out int angularIndex, float outlineWidth = 2.5f, uint outlineColor = MenuTheme.PieOutline, bool marker = false)
    {
        angularIndex = -1;
        if (count == 0)
            return -1;

        var drawList = ImGui.GetWindowDrawList();
        var padding = ImGui.GetStyle().ItemInnerSpacing.X;
        var innerGap = slice * padding / (2 * innerRadius);
        var outerGap = slice * padding / (2 * outerRadius);
        var segments = (int)(64 * slice / MathF.Tau) + 1;
        var hoveredIndex = -1;
        var uv = ImGui.GetFontTexUvWhitePixel();

        for (var index = 0; index < count; index++)
        {
            var angle = startAngle + slice * index;
            var delta = MathF.IEEERemainder(mouseAngle - angle, MathF.Tau);
            var navigation = isNavigation(index);
            var inDirection = delta >= -slice / 2 && delta < slice / 2;
            if (inDirection)
                angularIndex = index;
            var hovered = hitTest && (!navigation || insideRing) && inDirection;
            if (hovered)
                hoveredIndex = index;

            var isOpenCategory = index == openCategoryIndex;
            var emphasis = openCategoryIndex >= 0 && !isOpenCategory && !hovered ? 0.6f : 1f;
            var tint = hovered || isOpenCategory ? hoverColor : color;
            tint = (tint & 0x00FFFFFFu) | ((uint)((tint >> 24) * emphasis) << 24);
            drawList.PrimReserve(segments * 6, (segments + 1) * 2);
            for (var segment = 0; segment <= segments; segment++)
            {
                if (segment < segments)
                {
                    var vertex = drawList.VtxCurrentIdx;
                    drawList.PrimWriteIdx((ushort)vertex);
                    drawList.PrimWriteIdx((ushort)(vertex + 2));
                    drawList.PrimWriteIdx((ushort)(vertex + 1));
                    drawList.PrimWriteIdx((ushort)(vertex + 3));
                    drawList.PrimWriteIdx((ushort)(vertex + 2));
                    drawList.PrimWriteIdx((ushort)(vertex + 1));
                }

                var progress = (float)segment / segments;
                var innerAngle = angle + (progress - 0.5f) * (slice - 2 * innerGap);
                var outerAngle = angle + (progress - 0.5f) * (slice - 2 * outerGap);
                drawList.PrimWriteVtx(center + Polar(innerAngle, innerRadius + padding), uv, tint);
                drawList.PrimWriteVtx(center + Polar(outerAngle, outerRadius - padding), uv, tint);
            }

            if (hovered)
            {
                var minAngle = angle - slice / 2;
                var maxAngle = angle + slice / 2;
                drawList.PathArcTo(center, outerRadius - padding, minAngle + outerGap, maxAngle - outerGap, segments);
                drawList.PathArcTo(center, innerRadius + padding, maxAngle - innerGap, minAngle + innerGap, segments);
                drawList.PathStroke(outlineColor, ImDrawFlags.Closed, outlineWidth);
                if (marker)
                    drawList.AddCircleFilled(center + Polar(angle, innerRadius + padding + 6), 3f, outlineColor);
            }

            if (navigation)
            {
                drawList.AddTriangleFilled(center + Polar(angle, outerRadius - 5f),
                    center + Polar(angle - 5f / outerRadius, outerRadius - 10f),
                    center + Polar(angle + 5f / outerRadius, outerRadius - 10f),
                    ImGui.GetColorU32(ImGuiCol.Text, emphasis));
            }

            drawItem(index, center + Polar(angle, (innerRadius + outerRadius) / 2), hovered, emphasis);
        }

        return hoveredIndex;
    }

    private static Vector2 Polar(float angle, float radius) =>
        new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
}
