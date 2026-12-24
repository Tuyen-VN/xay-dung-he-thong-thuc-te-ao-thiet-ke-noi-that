using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): bảng cài đặt điều khiển. Đổi xong là lưu ngay.
// ============================================================
public class DesktopSettingsPanel : MonoBehaviour
{
    public bool IsOpen { get; private set; }

    private System.Action _switchToVr;

    public void Open(System.Action switchToVr)
    {
        _switchToVr = switchToVr;
        IsOpen = true;
    }

    public void HandleKeys(Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame || kb.f2Key.wasPressedThisFrame) IsOpen = false;
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;
        ui.Dim(0.55f);

        var settings = ControlSettings.Desktop;
        var rows = settings.Rows();
        float w = 680f, h = 230f + rows.Count * 52f;
        var r = new Rect((ui.Width - w) * 0.5f, (ui.Height - h) * 0.5f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 24f, r.y + 12f, w - 48f, 40f), "Cài đặt điều khiển", 19, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);

        ui.Label(new Rect(r.x + 24f, r.y + 58f, 200f, 42f), "Điều khiển bằng", 16, DesktopUi.TextColor, TextAnchor.MiddleLeft);
        ui.Button(new Rect(r.x + 236f, r.y + 58f, 204f, 42f), "Bàn phím và chuột", () => { }, DesktopUi.AccentColor);
        ui.Button(new Rect(r.x + 448f, r.y + 58f, 204f, 42f), "Tay cầm VR", () => { IsOpen = false; _switchToVr(); });

        ui.Label(new Rect(r.x + 24f, r.y + 110f, 200f, 42f), "Ngôn ngữ", 16, DesktopUi.TextColor, TextAnchor.MiddleLeft);
        ui.Button(new Rect(r.x + 236f, r.y + 110f, 204f, 42f), "Tiếng Việt", () => Lang.Set(false), Lang.IsEnglish ? (Color?)null : DesktopUi.AccentColor);
        ui.Button(new Rect(r.x + 448f, r.y + 110f, 204f, 42f), "English", () => Lang.Set(true), Lang.IsEnglish ? DesktopUi.AccentColor : (Color?)null);

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            float y = r.y + 162f + i * 52f;
            ui.Label(new Rect(r.x + 24f, y, 340f, 42f), row.label, 16, DesktopUi.TextColor, TextAnchor.MiddleLeft);
            ui.Button(new Rect(r.x + 376f, y, 48f, 42f), "-", row.get() > row.min ? () => settings.Change(row, -1) : (System.Action)null, null, 20);
            ui.Label(new Rect(r.x + 428f, y, 172f, 42f), row.Text, 16, DesktopUi.TextColor, TextAnchor.MiddleCenter, true);
            ui.Button(new Rect(r.x + 604f, y, 48f, 42f), "+", row.get() < row.max ? () => settings.Change(row, 1) : (System.Action)null, null, 20);
        }

        float bottom = r.y + h - 54f;
        ui.Button(new Rect(r.x + 24f, bottom, 170f, 40f), "Về mặc định", settings.Reset);
        ui.Button(new Rect(r.x + w - 154f, bottom, 130f, 40f), "Đóng (Esc)", () => IsOpen = false, DesktopUi.AccentColor);
    }
}
