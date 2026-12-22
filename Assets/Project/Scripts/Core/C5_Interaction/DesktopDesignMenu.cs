using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): danh sách thiết kế đã lưu, điều khiển bằng phím.
// Lên / Xuống: chọn | Enter: tải | X hai lần: xóa | Esc hoặc F9: đóng
// DesktopInteraction tự thêm. VR sau này có bảng riêng, cùng gọi DesignSession.
// ============================================================
public class DesktopDesignMenu : MonoBehaviour
{
    private const int VisibleRows = 8;

    public bool IsOpen { get; private set; }

    private DesignSession _session;
    private List<DesignRecord> _records = new List<DesignRecord>();
    private int _index;
    private bool _confirmDelete;

    public void Open(DesignSession session)
    {
        _session = session;
        _index = 0;
        Refresh();
        IsOpen = true;
    }

    // Trả về câu thông báo nếu vừa làm gì đó, ngược lại trả về null
    public string HandleKeys(Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame) { IsOpen = false; return null; }
        if (_records.Count == 0) return null;

        if (kb.downArrowKey.wasPressedThisFrame) Select(_index + 1);
        if (kb.upArrowKey.wasPressedThisFrame) Select(_index - 1);

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            IsOpen = false;
            return _session.Load(_records[_index].id);
        }

        if (kb.xKey.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame)
        {
            // Xóa là mất hẳn nên phải bấm hai lần
            if (!_confirmDelete) { _confirmDelete = true; return null; }
            string message = _session.Delete(_records[_index]);
            Refresh();
            return message;
        }
        return null;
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

    private void OnGUI()
    {
        if (!IsOpen) return;

        var sb = new StringBuilder("THIẾT KẾ ĐÃ LƯU (" + _records.Count + ")\n");
        sb.AppendLine("Lên / Xuống: chọn   Enter: tải   X: xóa   Esc: đóng\n");
        if (_records.Count == 0) sb.AppendLine("Chưa có bản ghi nào. Bấm F5 để lưu phòng hiện tại.");

        int first = Mathf.Clamp(_index - VisibleRows / 2, 0, Mathf.Max(0, _records.Count - VisibleRows));
        for (int i = first; i < _records.Count && i < first + VisibleRows; i++)
        {
            var d = _records[i].design;
            sb.Append(i == _index ? ">  " : "    ");
            sb.AppendLine(d != null
                ? d.designName + "   " + d.furniture.Count + " món   " + (d.savedAt ?? "").Replace('T', ' ')
                : _records[i].id + "   (bị hỏng)");
        }
        if (_confirmDelete) sb.AppendLine("\nBấm X lần nữa để xóa hẳn bản ghi này.");

        GUI.Box(new Rect(10, 130, 480, 230), "");
        GUI.Label(new Rect(20, 135, 465, 220), sb.ToString());
    }
}