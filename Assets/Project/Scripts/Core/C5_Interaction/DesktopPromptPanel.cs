using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 5 (máy tính): ô gõ mô tả phòng cho AI. DesktopInteraction tự thêm.
// Enter: gửi | Esc: đóng | Ctrl+V: dán | Ctrl+Backspace: xóa hết
// Đọc phím từ hàng đợi sự kiện của Unity (giống InputField) để gõ được tiếng Việt có dấu.
// ============================================================
public class DesktopPromptPanel : MonoBehaviour
{
    private const int MaxLength = 400;

    public bool IsOpen { get; private set; }

    private string _title = "";
    private string _text = "";
    private List<string> _examples = new List<string>();
    private bool _submit; // vừa bấm nút Gửi
    private int _openedFrame;
    private readonly Event _event = new Event();

    // Bảng trong VR tự vẽ chữ và có bàn phím riêng, nhưng dùng chung ô chữ này
    public string Text { get { return _text; } }
    public void Type(string s) { Append(s); }
    public void Backspace() { if (_text.Length > 0) _text = _text.Substring(0, _text.Length - 1); }
    public void Submit() { _submit = true; }
    public void Close() { IsOpen = false; }

    // draft: câu điền sẵn, dùng khi lần gửi trước bị lỗi để người dùng không phải gõ lại
    // examples: câu gợi ý, bấm vào thì điền vào ô
    public void Open(string title, string draft = "", List<string> examples = null)
    {
        _examples = examples ?? new List<string>();
        _submit = false;
        if (title != _title) _text = ""; // đổi loại yêu cầu thì bỏ câu đang gõ dở
        if (draft != "") _text = draft;
        _title = title;
        IsOpen = true;
        _openedFrame = Time.frameCount;
    }

    // Trả về câu đã gõ khi bấm Enter, ngược lại trả về null
    // useKeyboard = false: bỏ qua bàn phím thật, dùng khi bàn phím đang điều khiển bộ giả lập VR
    public string HandleKeys(bool useKeyboard = true)
    {
        // Bỏ các phím còn sót lại, để chữ T hoặc G dùng mở ô này không lọt vào câu
        bool ignore = !useKeyboard || Time.frameCount <= _openedFrame + 1;
        if (_submit) return TakeText();
        while (Event.PopEvent(_event))
        {
            if (ignore || _event.rawType != EventType.KeyDown) continue;

            if (_event.keyCode == KeyCode.Escape) { IsOpen = false; return null; }
            if (_event.keyCode == KeyCode.Return || _event.keyCode == KeyCode.KeypadEnter)
                return TakeText();
            if (_event.keyCode == KeyCode.Backspace)
            {
                if (_event.control) _text = "";
                else Backspace();
                continue;
            }
            if (_event.control && _event.keyCode == KeyCode.V)
            {
                Append((GUIUtility.systemCopyBuffer ?? "").Replace('\r', ' ').Replace('\n', ' '));
                continue;
            }
            char c = _event.character;
            if (c >= ' ' && c != 127) Append(c.ToString());
        }
        return null;
    }

    private string TakeText()
    {
        _submit = false;
        IsOpen = false;
        string result = _text;
        _text = "";
        return result;
    }

    private void Append(string s)
    {
        _text += s;
        if (_text.Length > MaxLength) _text = _text.Substring(0, MaxLength);
    }

    public void Draw(DesktopUi ui)
    {
        if (!IsOpen) return;
        ui.Dim(0.55f);

        float w = Mathf.Min(760f, ui.Width - 32f), h = 330f;
        var r = new Rect((ui.Width - w) * 0.5f, Mathf.Max(8f, (ui.Height - h) * 0.4f), w, h);
        ui.Panel(r);
        ui.Label(new Rect(r.x + 24f, r.y + 14f, w - 48f, 46f), _title, 19, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);

        var box = new Rect(r.x + 24f, r.y + 66f, w - 48f, 84f);
        ui.Fill(box, new Color(0.04f, 0.06f, 0.08f, 1f), true);
        string caret = Time.unscaledTime % 1f < 0.5f ? "|" : "";
        bool empty = _text.Length == 0;
        ui.Label(new Rect(box.x + 14f, box.y + 10f, box.width - 28f, box.height - 16f),
                 empty ? caret + " Gõ yêu cầu của bạn..." : Lang.Raw(_text + caret), 17, empty ? DesktopUi.SoftTextColor : DesktopUi.TextColor);

        ui.Label(new Rect(r.x + 24f, r.y + 158f, 300f, 22f), "Gợi ý, bấm để điền:", 14, DesktopUi.SoftTextColor);
        float half = (w - 56f) * 0.5f;
        for (int i = 0; i < _examples.Count && i < 4; i++)
        {
            string example = _examples[i];
            ui.Button(new Rect(r.x + 24f + (i % 2) * (half + 8f), r.y + 182f + (i / 2) * 42f, half, 36f), example,
                      () => _text = example, null, 14);
        }

        ui.Button(new Rect(r.x + 24f, r.y + h - 54f, 110f, 40f), "Xóa chữ", empty ? (System.Action)null : () => _text = "");
        ui.Button(new Rect(r.x + w - 314f, r.y + h - 54f, 130f, 40f), "Đóng (Esc)", () => IsOpen = false);
        ui.Button(new Rect(r.x + w - 176f, r.y + h - 54f, 152f, 40f), "Gửi (Enter)", empty ? (System.Action)null : () => _submit = true,
                  DesktopUi.AccentColor);
    }
}
