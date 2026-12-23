using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): danh sách thiết kế đã lưu, điều khiển bằng phím.
// Lên / Xuống: chọn | Enter: tải | X hai lần: xóa | Esc hoặc F9: đóng
// DesktopInteraction tự thêm. VR sau này có bảng riêng, cùng gọi DesignSession.
// ============================================================
public class DesktopDesignMenu : MonoBehaviour
{
    public bool IsOpen { get; private set; }

    private DesignSession _session;
    private System.Action<string> _onLoad;
    private List<DesignRecord> _records = new List<DesignRecord>();
    private int _index;
    private bool _confirmDelete;
    private string _message; // kết quả của nút vừa bấm, trả về ở lần HandleKeys kế tiếp

    // onLoad: DesktopInteraction hỏi lưu phòng hiện tại trước rồi mới tải
    public void Open(DesignSession session, System.Action<string> onLoad)
    {
        _onLoad = onLoad;
        _session = session;
        _index = 0;
        Refresh();
        IsOpen = true;
    }

    // Trả về câu thông báo nếu vừa làm gì đó, ngược lại trả về null
    public string HandleKeys(Keyboard kb)
    {
        if (_message != null)
        {
            string done = _message;
            _message = null;
            return done;
        }
        if (kb.escapeKey.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame) { IsOpen = false; return null; }
        if (_records.Count == 0) return null;

        if (kb.downArrowKey.wasPressedThisFrame) Select(_index + 1);
        if (kb.upArrowKey.wasPressedThisFrame) Select(_index - 1);

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            return LoadSelected();

        if (kb.xKey.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame)
        {
            // Xóa là mất hẳn nên phải bấm hai lần
            if (!_confirmDelete) { _confirmDelete = true; return null; }
            return DeleteSelected();
        }
        return null;
    }

    // Có kết quả của nút bấm đang chờ báo. Bảng có thể đã đóng nhưng vẫn cần gọi HandleKeys một lần nữa.
    public bool HasMessage { get { return _message != null; } }

    private string LoadSelected()
    {
        IsOpen = false;
        _onLoad(_records[_index].id);
        return null;
    }

    private string DeleteSelected()
    {
        string message = _session.Delete(_records[_index]);
        Refresh();
        return message;
    }

    private void Refresh()
    {
        _records = DesignStorage.List();
        Select(_index);
    }

    private void Select(int index)
    {
        _index = Mathf.Clamp(index, 0, Mathf.Max(0, _records.Count - 1));
        _confirmDelete = false;
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;
        ui.Dim(0.55f);

        int visible = DesktopListMenu.VisibleRows(ui);
        float w = Mathf.Min(760f, ui.Width - 32f), h = 126f + visible * 44f;
        var r = new Rect((ui.Width - w) * 0.5f, (ui.Height - h) * 0.5f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 24f, r.y + 12f, w - 48f, 40f), "Thiết kế đã lưu (" + _records.Count + ")", 19,
                 DesktopUi.TextColor, TextAnchor.MiddleLeft, true);
        if (_records.Count == 0)
            ui.Label(new Rect(r.x + 24f, r.y + 64f, w - 48f, 30f), "Chưa có bản nào. Vào phòng rồi bấm Lưu.", 16, DesktopUi.SoftTextColor);

        int first = Mathf.Clamp(_index - visible / 2, 0, Mathf.Max(0, _records.Count - visible));
        for (int i = first; i < _records.Count && i < first + visible; i++)
        {
            int index = i;
            var d = _records[i].design;
            string text = d != null
                ? d.designName + "     " + d.furniture.Count + " món     " + (d.savedAt ?? "").Replace('T', ' ')
                : _records[i].id + "     (bị hỏng)";
            float y = r.y + 58f + (i - first) * 44f;
            ui.Button(new Rect(r.x + 24f, y, w - 178f, 38f), text, () => { Select(index); _message = LoadSelected(); },
                      i == _index ? new Color(0.29f, 0.38f, 0.48f, 1f) : (Color?)null, 15);

            // Xóa là mất hẳn nên phải bấm hai lần
            bool asking = _confirmDelete && i == _index;
            ui.Button(new Rect(r.x + w - 146f, y, 122f, 38f), asking ? "Xóa hẳn?" : "Xóa", () =>
            {
                if (_confirmDelete && _index == index) { _message = DeleteSelected(); return; }
                Select(index);
                _confirmDelete = true;
            }, asking ? DesktopUi.DangerColor : (Color?)null, 15);
        }

        float bottom = r.y + h - 54f;
        if (_records.Count > visible)
        {
            ui.Button(new Rect(r.x + 24f, bottom, 90f, 40f), "Lên", _index > 0 ? () => Select(_index - visible) : (System.Action)null);
            ui.Button(new Rect(r.x + 122f, bottom, 90f, 40f), "Xuống",
                      _index < _records.Count - 1 ? () => Select(_index + visible) : (System.Action)null);
        }
        ui.Button(new Rect(r.x + w - 154f, bottom, 130f, 40f), "Đóng (Esc)", () => IsOpen = false);
    }
}
