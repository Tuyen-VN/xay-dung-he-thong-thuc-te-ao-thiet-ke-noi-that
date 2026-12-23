using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): hỏi người dùng có chấp nhận thay đổi đang xem trước hay không.
// ============================================================
public class DesktopConfirmPanel : MonoBehaviour
{
    private static readonly Color NewColor = new Color(0.3f, 1f, 0.4f);
    private static readonly Color MovedColor = new Color(1f, 0.8f, 0.1f);

    private readonly List<SelectionBox> _boxes = new List<SelectionBox>();
    private ChangeProposal _shown;
    private bool? _answer; // nút vừa bấm

    // Trả về true: chấp nhận, false: từ chối, null: chưa chọn
    public bool? HandleInput(ChangeProposal proposal, Keyboard kb)
    {
        if (_shown != proposal) Show(proposal);

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) return Close(true);
        if (kb.escapeKey.wasPressedThisFrame) return Close(false);
        return _answer.HasValue ? Close(_answer.Value) : (bool?)null;
    }

    private bool Close(bool accepted)
    {
        _shown = null;
        _answer = null;
        foreach (var box in _boxes) box.Hide();
        return accepted;
    }

    private void Show(ChangeProposal proposal)
    {
        _shown = proposal;
        _answer = null;
        int i = 0;
        foreach (var pf in proposal.newItems) BoxAt(i++).Show(pf.box, NewColor);
        foreach (var pf in proposal.movedItems) BoxAt(i++).Show(pf.box, MovedColor);
        for (; i < _boxes.Count; i++) _boxes[i].Hide();
    }

    private SelectionBox BoxAt(int i)
    {
        while (_boxes.Count <= i) _boxes.Add(SelectionBox.Create());
        return _boxes[i];
    }

    // Nằm bên phải, không phủ tối, để người dùng còn nhìn thấy phòng đang xem trước
    public void Draw(DesktopUi ui)
    {
        if (_shown == null) return;

        const float w = 400f;
        float h = Mathf.Min(360f, ui.Height - 140f);
        var r = new Rect(ui.Width - w - 8f, 72f, w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 20f, r.y + 12f, w - 40f, 30f), "Cần dời đồ để đổi món", 19, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);
        ui.Label(new Rect(r.x + 20f, r.y + 42f, w - 40f, 22f), "Khung xanh: món mới.  Khung vàng: món bị dời.", 14, DesktopUi.SoftTextColor);

        // Nhiều dòng quá thì cắt bớt, danh sách đủ nằm trong Console
        int room = Mathf.Max(1, (int)((h - 134f) / 22f));
        var lines = _shown.lines;
        string text = lines.Count <= room ? string.Join("\n", lines)
            : string.Join("\n", lines.GetRange(0, room - 1)) + "\n... và " + (lines.Count - room + 1) + " thay đổi khác";
        ui.Label(new Rect(r.x + 20f, r.y + 72f, w - 40f, h - 130f), text, 16, DesktopUi.TextColor);

        ui.Button(new Rect(r.x + 20f, r.y + h - 54f, 176f, 40f), "Chấp nhận (Enter)", () => _answer = true, DesktopUi.AccentColor);
        ui.Button(new Rect(r.x + 204f, r.y + h - 54f, 176f, 40f), "Từ chối (Esc)", () => _answer = false);
    }
}
