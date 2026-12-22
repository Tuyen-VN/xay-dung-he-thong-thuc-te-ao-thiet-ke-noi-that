using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): bảng chọn đơn giản, dùng chung cho chọn phòng và chọn nội thất.
// Lên / Xuống: chọn | Enter: đồng ý | Esc: đóng. DesktopInteraction tự thêm.
// ============================================================
public class DesktopListMenu : MonoBehaviour
{
    private const int VisibleRows = 9;

    public bool IsOpen { get; private set; }

    private string _title;
    private List<string> _rows = new List<string>();
    private Action<int> _onChoose;
    private int _index;

    public void Open(string title, List<string> rows, Action<int> onChoose)
    {
        _title = title;
        _rows = rows;
        _onChoose = onChoose;
        _index = 0;
        IsOpen = true;
    }

    public void HandleKeys(Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame) { IsOpen = false; return; }
        if (_rows.Count == 0) return;

        if (kb.downArrowKey.wasPressedThisFrame) _index = Mathf.Min(_index + 1, _rows.Count - 1);
        if (kb.upArrowKey.wasPressedThisFrame) _index = Mathf.Max(_index - 1, 0);

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            IsOpen = false; // đóng trước, vì hành động có thể mở bảng khác
            _onChoose(_index);
        }
    }

    private void OnGUI()
    {
        if (!IsOpen) return;

        var sb = new StringBuilder(_title + "\n");
        sb.AppendLine("Lên / Xuống: chọn   Enter: đồng ý   Esc: đóng\n");
        if (_rows.Count == 0) sb.AppendLine("Danh sách trống.");

        int first = Mathf.Clamp(_index - VisibleRows / 2, 0, Mathf.Max(0, _rows.Count - VisibleRows));
        for (int i = first; i < _rows.Count && i < first + VisibleRows; i++)
            sb.AppendLine((i == _index ? ">  " : "    ") + _rows[i]);

        GUI.Box(new Rect(10, 130, 480, 230), "");
        GUI.Label(new Rect(20, 135, 465, 220), sb.ToString());
    }
}
