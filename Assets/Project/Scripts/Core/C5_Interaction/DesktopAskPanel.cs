using System;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): hỏi trước khi làm mất thay đổi. Enter: nút đầu | Esc: ở lại.
// ============================================================
public class DesktopAskPanel : MonoBehaviour
{
    public bool IsOpen { get; private set; }

    private string _title, _text, _yes, _no;
    private Action _onYes, _onNo;

    // yes: việc an toàn (lưu, giữ). no: bỏ thay đổi. Nút thứ ba luôn là ở lại, không làm gì.
    public void Open(string title, string text, string yes, Action onYes, string no, Action onNo)
    {
        _title = title;
        _text = text;
        _yes = yes;
        _no = no;
        _onYes = onYes;
        _onNo = onNo;
        IsOpen = true;
    }

    public void HandleKeys(Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame) IsOpen = false;
        else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Close(_onYes);
    }

    private void Close(Action action)
    {
        IsOpen = false; // đóng trước, vì việc tiếp theo có thể mở bảng khác
        action();
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;
        ui.Dim(0.55f);

        const float w = 640f, h = 190f;
        var r = new Rect((ui.Width - w) * 0.5f, (ui.Height - h) * 0.5f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 24f, r.y + 14f, w - 48f, 40f), _title, 20, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);
        ui.Label(new Rect(r.x + 24f, r.y + 58f, w - 48f, 60f), _text, 16, DesktopUi.SoftTextColor);

        float y = r.y + h - 58f;
        ui.Button(new Rect(r.x + 24f, y, 230f, 42f), _yes + " (Enter)", () => Close(_onYes), DesktopUi.AccentColor, 15);
        ui.Button(new Rect(r.x + 264f, y, 180f, 42f), _no, () => Close(_onNo), DesktopUi.DangerColor, 15);
        ui.Button(new Rect(r.x + 454f, y, 162f, 42f), "Ở lại (Esc)", () => IsOpen = false, null, 15);
    }
}
