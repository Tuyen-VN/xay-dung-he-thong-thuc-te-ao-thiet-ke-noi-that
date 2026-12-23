using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): hỏi người dùng có chấp nhận thay đổi đang xem trước hay không.
// Dự án chỉ dùng Input System mới nên GUI.Button không nhận chuột, nút được tự kiểm tra vị trí bấm.
// ============================================================
public class DesktopConfirmPanel : MonoBehaviour
{
    private const float Top = 130f;
    private const float LineHeight = 15f;

    // Co theo chiều cao màn hình, để hai nút luôn nằm trong cửa sổ Game nhỏ
    private static float Height { get { return Mathf.Clamp(Screen.height - Top - 10f, 130f, 230f); } }
    private static Rect AcceptButton { get { return new Rect(25, Top + Height - 40f, 215, 32); } }
    private static Rect RejectButton { get { return new Rect(255, Top + Height - 40f, 215, 32); } }

    private static readonly Color NewColor = new Color(0.3f, 1f, 0.4f);
    private static readonly Color MovedColor = new Color(1f, 0.8f, 0.1f);

    private readonly List<SelectionBox> _boxes = new List<SelectionBox>();
    private ChangeProposal _shown;

    // Trả về true: chấp nhận, false: từ chối, null: chưa chọn
    public bool? HandleInput(ChangeProposal proposal, Mouse mouse, Keyboard kb)
    {
        if (_shown != proposal) Show(proposal);

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) return Close(true);
        if (kb.escapeKey.wasPressedThisFrame) return Close(false);
        if (!mouse.leftButton.wasPressedThisFrame) return null;

        // Chuột tính từ góc dưới, giao diện tính từ góc trên
        var p = mouse.position.ReadValue();
        p.y = Screen.height - p.y;
        if (AcceptButton.Contains(p)) return Close(true);
        if (RejectButton.Contains(p)) return Close(false);
        return null;
    }

    private bool Close(bool accepted)
    {
        _shown = null;
        foreach (var box in _boxes) box.Hide();
        return accepted;
    }

    private void Show(ChangeProposal proposal)
    {
        _shown = proposal;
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

    private void OnGUI()
    {
        if (_shown == null) return;
        GUI.Box(new Rect(10, Top, 480, Height), "");

        // Nhiều dòng quá thì cắt bớt, danh sách đủ nằm trong Console
        int room = Mathf.Max(1, (int)((Height - 50f) / LineHeight) - 2);
        var lines = _shown.lines;
        string text = lines.Count <= room ? string.Join("\n", lines)
            : string.Join("\n", lines.GetRange(0, room - 1)) + "\n... và " + (lines.Count - room + 1) + " thay đổi khác";
        GUI.Label(new Rect(20, Top + 4f, 465, Height - 46f),
            "XEM TRƯỚC: CẦN DỜI ĐỒ ĐỂ ĐỔI MÓN\nKhung xanh: món mới   Khung vàng: món bị dời\n" + text);
        GUI.Box(AcceptButton, "Chấp nhận (Enter)");
        GUI.Box(RejectButton, "Từ chối (Esc)");
    }
}
