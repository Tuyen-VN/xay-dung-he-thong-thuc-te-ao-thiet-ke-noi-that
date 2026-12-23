using System;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): vòng màu của món đang chọn. Dấu X ở giữa, các ô màu xếp quanh.
// Lăn chuột: đổi màu, ô đang chọn luôn nằm bên trái | bấm vào ô: chọn thẳng ô đó
// X hoặc Esc: thoát, nếu đã đổi thì DesktopInteraction hỏi giữ hay bỏ.
// ============================================================
public class DesktopColorPanel : MonoBehaviour
{
    private const float Radius = 112f, Small = 38f, Big = 54f;

    public bool IsOpen { get { return Picker != null; } }
    public ColorPicker Picker { get; private set; }

    private Action _exit;
    private float _scroll;

    public void Open(ColorPicker picker, Action exit)
    {
        Picker = picker;
        _exit = exit;
        _scroll = 0f;
    }

    public void Close() { Picker = null; }

    public void HandleInput(Mouse mouse, Keyboard kb)
    {
        // Chuột thường báo 1 hoặc 120 cho mỗi nấc, bàn di báo nhiều số nhỏ nên phải cộng dồn
        _scroll += Mathf.Clamp(mouse.scroll.ReadValue().y, -1f, 1f);
        if (Mathf.Abs(_scroll) >= 1f)
        {
            Picker.Step(_scroll > 0f ? -1 : 1);
            _scroll = 0f;
        }
        if (kb.escapeKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) _exit();
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;

        bool choose = Picker.parts.Count > 1;
        int shown = Mathf.Min(Picker.parts.Count, 7);
        float ring = Radius * 2f + Big + 24f, side = choose ? 150f : 0f;
        float w = ring + side + 24f, h = ring + 70f;
        // Nằm bên phải để không che món ở giữa phòng
        var r = new Rect(ui.Width - w - 12f, Mathf.Max(70f, (ui.Height - h) * 0.5f), w, h);
        if (r.yMax > ui.Height - 4f) r = new Rect(r.x, ui.Height - h - 4f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 16f, r.y + 6f, w - 32f, 26f), "Màu của " + Picker.target.data.furnitureName, 15, DesktopUi.TextColor,
                 TextAnchor.MiddleLeft, true);
        ui.Label(new Rect(r.x + 16f, r.y + 30f, w - 32f, 24f), ColorPicker.NameOf(Picker.Index) + "   (lăn chuột để đổi)", 14,
                 DesktopUi.AccentColor, TextAnchor.MiddleLeft, true);

        if (choose)
            for (int i = FurniturePainter.WholeItem; i < shown; i++)
            {
                int part = i;
                ui.Button(new Rect(r.x + 16f, r.y + 66f + (i + 1) * 36f, side - 8f, 32f), i < 0 ? "Cả món" : Picker.parts[i],
                          () => Picker.SetPart(part), Picker.Part == i ? DesktopUi.AccentColor : (Color?)null, 14);
            }

        var center = new Vector2(r.xMax - ring * 0.5f - 10f, r.y + 58f + ring * 0.5f);
        for (int i = 0; i < ColorPicker.Count; i++)
        {
            int index = i;
            bool current = i == Picker.Index;
            float size = current ? Big : Small;
            // Ô đang chọn ở hướng 9 giờ, các ô sau xếp tiếp theo chiều kim đồng hồ
            float angle = (180f + (i - Picker.Index) * 360f / ColorPicker.Count) / Mathf.Rad2Deg;
            var box = new Rect(center.x + Mathf.Cos(angle) * Radius - size * 0.5f, center.y + Mathf.Sin(angle) * Radius - size * 0.5f, size, size);
            if (current) ui.Circle(new Rect(box.x - 4f, box.y - 4f, size + 8f, size + 8f), DesktopUi.AccentColor, null);
            else ui.Circle(new Rect(box.x - 2f, box.y - 2f, size + 4f, size + 4f), DesktopUi.SoftTextColor, null); // viền để thấy ô màu đen
            ui.Circle(box, ColorPicker.ColorOf(i), () => Picker.Choose(index));
            if (i == 0) ui.Label(box, "Gốc", 12, DesktopUi.TextColor, TextAnchor.MiddleCenter, true);
        }

        var middle = new Rect(center.x - 32f, center.y - 32f, 64f, 64f);
        ui.Circle(middle, DesktopUi.DangerColor, _exit);
        ui.Label(middle, "X", 26, DesktopUi.TextColor, TextAnchor.MiddleCenter, true);
    }
}
