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
    private int _openedFrame;
    private readonly Event _event = new Event();

    // draft: câu điền sẵn, dùng khi lần gửi trước bị lỗi để người dùng không phải gõ lại
    public void Open(string title, string draft = "")
    {
        if (title != _title) _text = ""; // đổi loại yêu cầu thì bỏ câu đang gõ dở
        if (draft != "") _text = draft;
        _title = title;
        IsOpen = true;
        _openedFrame = Time.frameCount;
    }

    // Trả về câu đã gõ khi bấm Enter, ngược lại trả về null
    public string HandleKeys()
    {
        // Bỏ các phím còn sót lại, để chữ T hoặc G dùng mở ô này không lọt vào câu
        bool ignore = Time.frameCount <= _openedFrame + 1;
        while (Event.PopEvent(_event))
        {
            if (ignore || _event.rawType != EventType.KeyDown) continue;

            if (_event.keyCode == KeyCode.Escape) { IsOpen = false; return null; }
            if (_event.keyCode == KeyCode.Return || _event.keyCode == KeyCode.KeypadEnter)
            {
                IsOpen = false;
                string result = _text;
                _text = "";
                return result;
            }
            if (_event.keyCode == KeyCode.Backspace)
            {
                if (_event.control) _text = "";
                else if (_text.Length > 0) _text = _text.Substring(0, _text.Length - 1);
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

    private void Append(string s)
    {
        _text += s;
        if (_text.Length > MaxLength) _text = _text.Substring(0, MaxLength);
    }

    private void OnGUI()
    {
        if (!IsOpen) return;
        var style = new GUIStyle(GUI.skin.label) { wordWrap = true };
        GUI.Box(new Rect(10, 130, 480, 170), "");
        GUI.Label(new Rect(20, 135, 465, 160),
            _title + "\nEnter: gửi   Esc: đóng   Ctrl+Backspace: xóa hết\n\n> "
            + _text + (Time.unscaledTime % 1f < 0.5f ? "|" : ""), style);
    }
}
