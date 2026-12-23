using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): bảng chọn đơn giản, dùng chung cho chọn phòng và chọn nội thất.
// Trái / Phải: đổi nhóm | Lên / Xuống: chọn | Enter: đồng ý | Esc: đóng. DesktopInteraction tự thêm.
// ============================================================
public class DesktopListMenu : MonoBehaviour
{
    public bool IsOpen { get; private set; }

    // Một nhóm trên hàng nút đầu bảng, ví dụ Giường, Bàn, Ghế, Tủ
    public class Tab
    {
        public string name;
        public List<string> rows;
        public Action<int> onChoose;
    }

    private List<Tab> _tabs;
    private int _tab;
    private string _title;
    private List<string> _rows = new List<string>();
    private Action<int> _onChoose;
    private int _index;

    public void Open(string title, List<Tab> tabs)
    {
        Open(title, tabs[0].rows, tabs[0].onChoose);
        _tabs = tabs;
    }

    private void SelectTab(int tab)
    {
        _tab = tab;
        _rows = _tabs[tab].rows;
        _onChoose = _tabs[tab].onChoose;
        _index = 0;
    }

    public void Open(string title, List<string> rows, Action<int> onChoose)
    {
        _tabs = null;
        _tab = 0;
        _title = title;
        _rows = rows;
        _onChoose = onChoose;
        _index = 0;
        IsOpen = true;
    }

    // Tính theo cửa sổ: mỗi dòng cao 44, chừa chỗ cho tiêu đề và hàng nút
    public static int VisibleRows(DesktopUi ui) { return Mathf.Max(2, (int)((Mathf.Min(ui.Height - 40f, 600f) - 126f) / 44f)); }

    public void HandleKeys(Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame) { IsOpen = false; return; }
        if (_tabs != null && kb.rightArrowKey.wasPressedThisFrame) SelectTab((_tab + 1) % _tabs.Count);
        if (_tabs != null && kb.leftArrowKey.wasPressedThisFrame) SelectTab((_tab + _tabs.Count - 1) % _tabs.Count);
        if (_rows.Count == 0) return;

        if (kb.downArrowKey.wasPressedThisFrame) _index = Mathf.Min(_index + 1, _rows.Count - 1);
        if (kb.upArrowKey.wasPressedThisFrame) _index = Mathf.Max(_index - 1, 0);

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            Choose(_index);
    }

    private void Choose(int index)
    {
        IsOpen = false; // đóng trước, vì hành động có thể mở bảng khác
        _onChoose(index);
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;
        ui.Dim(0.55f);

        float top = _tabs != null ? 106f : 58f; // hàng nhóm chiếm thêm chỗ
        int visible = VisibleRows(ui) - (_tabs != null ? 1 : 0);
        float w = Mathf.Min(680f, ui.Width - 32f), h = top + 68f + visible * 44f;
        var r = new Rect((ui.Width - w) * 0.5f, (ui.Height - h) * 0.5f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 24f, r.y + 12f, w - 48f, 40f), _title, 19, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);
        if (_tabs != null)
        {
            float tw = Mathf.Min(150f, (w - 48f + 8f) / _tabs.Count - 8f);
            for (int i = 0; i < _tabs.Count; i++)
            {
                int tab = i;
                ui.Button(new Rect(r.x + 24f + i * (tw + 8f), r.y + 56f, tw, 40f), _tabs[i].name, () => SelectTab(tab),
                          i == _tab ? DesktopUi.AccentColor : (Color?)null, 15);
            }
        }
        if (_rows.Count == 0) ui.Label(new Rect(r.x + 24f, r.y + top + 6f, w - 48f, 30f), "Danh sách trống.", 16, DesktopUi.SoftTextColor);

        int first = Mathf.Clamp(_index - visible / 2, 0, Mathf.Max(0, _rows.Count - visible));
        for (int i = first; i < _rows.Count && i < first + visible; i++)
        {
            int index = i;
            ui.Button(new Rect(r.x + 24f, r.y + top + (i - first) * 44f, w - 48f, 38f), _rows[i], () => Choose(index),
                      i == _index ? new Color(0.29f, 0.38f, 0.48f, 1f) : (Color?)null, 15);
        }

        float y = r.y + h - 54f;
        if (_rows.Count > visible)
        {
            ui.Button(new Rect(r.x + 24f, y, 90f, 40f), "Lên", _index > 0 ? () => _index = Mathf.Max(0, _index - visible) : (Action)null);
            ui.Button(new Rect(r.x + 122f, y, 90f, 40f), "Xuống",
                      _index < _rows.Count - 1 ? () => _index = Mathf.Min(_rows.Count - 1, _index + visible) : (Action)null);
        }
        ui.Button(new Rect(r.x + w - 154f, y, 130f, 40f), "Đóng (Esc)", () => IsOpen = false);
    }
}
