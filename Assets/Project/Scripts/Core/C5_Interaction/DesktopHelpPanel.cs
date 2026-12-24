using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): bảng hướng dẫn, gồm trang Máy tính và trang Thực tế ảo.
// Lần đầu mở ứng dụng thì tự hiện một lần.
// ============================================================
public class DesktopHelpPanel : MonoBehaviour
{
    private const string SeenKey = "VirtualFurniture.HelpSeen";
    private const float FullRow = 27f;
    private static float _row = FullRow; // cửa sổ thấp thì các dòng sát lại cho vừa

    public bool IsOpen { get; private set; }

    private bool _vr;

    public void Open()
    {
        _vr = false;
        IsOpen = true;
    }

    public void OpenFirstTime()
    {
        if (PlayerPrefs.GetInt(SeenKey, 0) != 0) return;
        PlayerPrefs.SetInt(SeenKey, 1);
        PlayerPrefs.Save();
        Open();
    }

    public void HandleKeys(Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame) IsOpen = false;
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;
        ui.Dim(0.55f);

        int lines = Mathf.Max((HelpContent.Desktop.GetLength(0) + 1) / 2, HelpContent.Vr.GetLength(0) + 1);
        _row = Mathf.Min(FullRow, (ui.Height - 132f) / lines);
        float w = 960f, h = 116f + lines * _row;
        var r = new Rect((ui.Width - w) * 0.5f, (ui.Height - h) * 0.5f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 24f, r.y + 10f, 260f, 40f), "Hướng dẫn sử dụng", 19, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);
        ui.Button(new Rect(r.x + w - 324f, r.y + 12f, 140f, 36f), "Máy tính", () => _vr = false, _vr ? (Color?)null : DesktopUi.AccentColor, 15);
        ui.Button(new Rect(r.x + w - 176f, r.y + 12f, 152f, 36f), "Thực tế ảo", () => _vr = true, _vr ? DesktopUi.AccentColor : (Color?)null, 15);

        if (_vr) DrawVr(ui, r);
        else DrawDesktop(ui, r);
        ui.Button(new Rect(r.x + w - 154f, r.y + h - 48f, 130f, 38f), "Đóng (Esc)", () => IsOpen = false, null, 15);
    }

    private static void DrawDesktop(DesktopUi ui, Rect r)
    {
        var rows = HelpContent.Desktop;
        int half = (rows.GetLength(0) + 1) / 2;
        for (int i = 0; i < rows.GetLength(0); i++)
        {
            float x = r.x + 24f + (i < half ? 0f : 468f), y = r.y + 66f + i % half * _row;
            Cell(ui, x, y, 206f, rows[i, 0], false);
            Cell(ui, x + 210f, y, 234f, rows[i, 1], true);
        }
    }

    private static void DrawVr(DesktopUi ui, Rect r)
    {
        var rows = HelpContent.Vr;
        Cell(ui, r.x + 24f, r.y + 58f, 300f, "Việc cần làm", false);
        Cell(ui, r.x + 340f, r.y + 58f, 280f, "Nút trên tay cầm", false);
        Cell(ui, r.x + 640f, r.y + 58f, 296f, "Phím thay thế trên máy tính", false);
        for (int i = 0; i < rows.GetLength(0); i++)
        {
            float y = r.y + 58f + (i + 1) * _row;
            Cell(ui, r.x + 24f, y, 300f, rows[i, 0], false);
            Cell(ui, r.x + 340f, y, 280f, rows[i, 1], true);
            Cell(ui, r.x + 640f, y, 296f, rows[i, 2], true);
        }
        ui.Label(new Rect(r.x + 24f, r.y + r.height - 48f, r.width - 200f, 38f), HelpContent.VrNote, 14,
                 DesktopUi.SoftTextColor, TextAnchor.MiddleLeft);
    }

    private static void Cell(DesktopUi ui, float x, float y, float width, string text, bool strong)
    {
        ui.Label(new Rect(x, y, width, _row), text, 15, strong ? DesktopUi.TextColor : DesktopUi.SoftTextColor,
                 TextAnchor.MiddleLeft, strong);
    }
}
