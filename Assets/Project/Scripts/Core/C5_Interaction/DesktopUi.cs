using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): bộ vẽ nút, khung, chữ dùng chung cho mọi bảng.
// Dự án chỉ bật Input System mới nên GUI.Button của Unity không nhận chuột.
// Vì vậy mỗi nút được vẽ trong OnGUI và ghi lại vị trí, rồi Update dùng vị trí đó để biết bấm trúng nút nào.
// Mọi số đo là đơn vị ảo, tự co giãn theo cửa sổ.
// ============================================================
public class DesktopUi : MonoBehaviour
{
    public static readonly Color PanelColor = new Color(0.09f, 0.12f, 0.16f, 0.97f);
    public static readonly Color ButtonColor = new Color(0.19f, 0.25f, 0.32f, 1f);
    public static readonly Color AccentColor = new Color(0.91f, 0.64f, 0.24f, 1f); // cùng tông với vòng đánh dấu trên sàn
    public static readonly Color DangerColor = new Color(0.72f, 0.27f, 0.24f, 1f);
    public static readonly Color TextColor = new Color(0.95f, 0.96f, 0.97f, 1f);
    public static readonly Color SoftTextColor = new Color(0.68f, 0.73f, 0.79f, 1f);

    private const float ReferenceWidth = 1280f, ReferenceHeight = 720f;
    private const int Corner = 10;

    private struct Hit
    {
        public Rect rect;
        public Action action; // null: chỉ chặn chuột, không làm gì
    }

    // Vị trí các nút ở lần vẽ gần nhất
    private readonly List<Hit> _hits = new List<Hit>();
    private int _drawnFrame = -1;

    private Texture2D _rounded, _circle;
    private GUIStyle _box, _label;
    private Vector2 _pointer;

    public float Scale { get; private set; }
    public float Width { get { return Screen.width / Scale; } }
    public float Height { get { return Screen.height / Scale; } }

    // ------------------------------------------------------------ Dùng trong Update
    public bool IsOver(Vector2 screenPoint)
    {
        var p = ToUi(screenPoint);
        foreach (var h in _hits) if (h.rect.Contains(p)) return true;
        return false;
    }

    // Trả về true nếu bấm trúng giao diện. Nút vẽ sau nằm trên nút vẽ trước.
    public bool Click(Vector2 screenPoint)
    {
        var p = ToUi(screenPoint);
        for (int i = _hits.Count - 1; i >= 0; i--)
        {
            if (!_hits[i].rect.Contains(p)) continue;
            if (_hits[i].action != null) _hits[i].action();
            return true;
        }
        return false;
    }

    private Vector2 ToUi(Vector2 screenPoint)
    {
        // Chuột tính từ góc dưới, giao diện tính từ góc trên
        float s = Scale > 0f ? Scale : 1f;
        return new Vector2(screenPoint.x / s, (Screen.height - screenPoint.y) / s);
    }

    // ------------------------------------------------------------ Dùng trong OnGUI
    // Trả về false khi không phải lượt vẽ, lúc đó không cần làm gì
    public bool Begin()
    {
        if (Event.current == null || Event.current.type != EventType.Repaint) return false;

        Scale = Mathf.Clamp(Mathf.Min(Screen.width / ReferenceWidth, Screen.height / ReferenceHeight), 0.7f, 3f);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Scale, Scale, 1f));
        if (_drawnFrame != Time.frameCount) _hits.Clear();
        _drawnFrame = Time.frameCount;
        _pointer = Mouse.current != null ? ToUi(Mouse.current.position.ReadValue()) : new Vector2(-1f, -1f);
        CreateStyles();
        return true;
    }

    // Phủ tối màn hình và chặn mọi nút bên dưới
    public void Dim(float alpha)
    {
        var full = new Rect(0f, 0f, Width, Height);
        Fill(full, new Color(0.03f, 0.05f, 0.07f, alpha), false);
        _hits.Add(new Hit { rect = full });
    }

    public void Panel(Rect rect)
    {
        Fill(rect, PanelColor, true);
        _hits.Add(new Hit { rect = rect });
    }

    // action = null: nút mờ, không bấm được
    public void Button(Rect rect, string text, Action action, Color? color = null, int size = 16)
    {
        ButtonBox(rect, action, color ?? ButtonColor);
        bool dark = color.HasValue && color.Value == AccentColor;
        var textColor = action == null ? new Color(0.55f, 0.6f, 0.66f, 1f) : dark ? new Color(0.1f, 0.08f, 0.03f, 1f) : TextColor;
        Label(rect, text, size, textColor, TextAnchor.MiddleCenter, true);
    }

    // Khung của nút, để tự viết nhiều dòng chữ lên trên
    public void ButtonBox(Rect rect, Action action, Color color)
    {
        if (action == null) color.a *= 0.45f;
        else if (rect.Contains(_pointer)) color = Color.Lerp(color, Color.white, 0.14f);
        Fill(rect, color, true);
        _hits.Add(new Hit { rect = rect, action = action });
    }

    // action = null: chỉ vẽ, không chặn chuột
    public void Circle(Rect rect, Color color, Action action)
    {
        if (action != null)
        {
            if (rect.Contains(_pointer)) color = Color.Lerp(color, Color.white, 0.2f);
            _hits.Add(new Hit { rect = rect, action = action });
        }
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, _circle);
        GUI.color = old;
    }

    public void Label(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
    {
        _label.fontSize = size;
        _label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        _label.alignment = anchor;
        _label.normal.textColor = color;
        GUI.Label(rect, Lang.Show(text), _label);
    }

    public void Fill(Rect rect, Color color, bool rounded)
    {
        var old = GUI.color;
        GUI.color = color;
        if (rounded) GUI.Box(rect, "", _box);
        else GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    private void CreateStyles()
    {
        if (_rounded != null) return;

        // Ô vuông trắng bo góc, tô màu bằng GUI.color
        const int size = Corner * 2 + 4;
        _rounded = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(Corner - x - 0.5f, x + 0.5f - (size - Corner)));
                float dy = Mathf.Max(0f, Mathf.Max(Corner - y - 0.5f, y + 0.5f - (size - Corner)));
                float alpha = Mathf.Clamp(Corner - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f, 0f, 1f);
                _rounded.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        _rounded.Apply();

        const int big = 96;
        _circle = new Texture2D(big, big, TextureFormat.RGBA32, false) { name = "circle" };
        for (int y = 0; y < big; y++)
            for (int x = 0; x < big; x++)
            {
                float dx = x + 0.5f - big * 0.5f, dy = y + 0.5f - big * 0.5f;
                float alpha = Mathf.Clamp(big * 0.5f - Mathf.Sqrt(dx * dx + dy * dy), 0f, 1f);
                _circle.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        _circle.Apply();

        _box = new GUIStyle { border = new RectOffset(Corner, Corner, Corner, Corner) };
        _box.normal.background = _rounded;
        _label = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
    }

    private void OnDestroy()
    {
        if (_rounded != null) Destroy(_rounded);
        if (_circle != null) Destroy(_circle);
    }
}
