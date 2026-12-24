using System;
using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 5 (VR): bảng nút lơ lửng trong phòng, bấm bằng tia chỉ của tay cầm.
// Chỉ vẽ và cho biết tia trúng nút nào, không chứa nghiệp vụ.
// Đơn vị bố cục: 1000 đơn vị = 1 mét.
// ============================================================
public class VrPanel : MonoBehaviour
{
    public class Item
    {
        public string text;
        public Action action;
        public Color color;
        public float weight = 1f; // độ rộng so với các ô cùng hàng

        // Ô chỉ có chữ, không bấm được
        public static Item Label(string text, float weight = 1f)
        {
            return new Item(text, null, Color.clear) { weight = weight };
        }

        public Item(string text, Action action) : this(text, action, DesktopUi.ButtonColor) { }

        public Item(string text, Action action, Color color)
        {
            this.text = text;
            this.action = action;
            this.color = color;
        }
    }

    private class Button
    {
        public Rect rect;
        public Item item;
        public Mesh mesh;
    }

    // Thứ tự vẽ: nền, nút, chữ, tia chỉ
    public const int TopOrder = 103;
    private const float UnitsPerMeter = 1000f;
    private const float Margin = 40f, Gap = 14f;
    private const float DefaultRowHeight = 88f, TitleHeight = 70f, LineHeight = 48f;
    private const int FontPixels = 64;

    private static Material _flat;
    private static Font _font;

    private readonly List<Button> _buttons = new List<Button>();
    private Transform _content;
    private float _height;
    private float _width = 1240f;
    private int _hover = -1;

    public bool IsOpen { get { return gameObject.activeSelf; } }
    public float Height { get { return _height / UnitsPerMeter; } } // mét

    public static VrPanel Create(float width = 1240f)
    {
        var panel = new GameObject("VrPanel").AddComponent<VrPanel>();
        panel._width = width;
        panel.transform.localScale = Vector3.one * (1f / UnitsPerMeter);
        panel.Close();
        return panel;
    }

    public void Open() { gameObject.SetActive(true); }
    public void Close() { gameObject.SetActive(false); }

    // Đặt bảng thẳng đứng trước mặt người dùng
    // turn: lệch sang phải bấy nhiêu độ, để không che thứ đang nhìn
    public void PlaceInFront(Transform head, float distance, float lift = -0.1f, float turn = 0f)
    {
        var forward = head.forward;
        forward.y = 0f;
        // Đang nhìn thẳng xuống hoặc lên thì lấy hướng ngang của đỉnh đầu
        if (forward.magnitude < 0.05f) { forward = head.up; forward.y = 0f; }
        forward = Quaternion.Euler(0f, turn, 0f) * forward.normalized;
        PlaceAt(head.position + forward * distance + Vector3.up * lift, forward);
    }

    // Đặt bảng thẳng đứng tại một điểm, lưng bảng theo hướng 'forward'
    public void PlaceAt(Vector3 position, Vector3 forward)
    {
        transform.position = position;
        transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 0f);
    }

    public void SetHeight(float y)
    {
        var p = transform.position;
        transform.position = new Vector3(p.x, y, p.z);
    }

    // Điểm tia cắt mặt phẳng chứa bảng, kể cả khi đã ra ngoài mép bảng. Dùng khi đang kéo bảng lên xuống.
    public bool PlanePoint(Vector3 origin, Vector3 direction, out Vector3 point)
    {
        var back = transform.rotation * new Vector3(0f, 0f, 1f);
        float along = Vector3.Dot(direction, back);
        point = origin;
        if (along < 0.05f) return false;
        point = origin + direction * (Vector3.Dot(transform.position - origin, back) / along);
        return true;
    }

    // Các nút bằng nhau, xếp thành nhiều cột
    public void Show(string title, string note, List<Item> items, int columns)
    {
        var rows = new List<Item[]>();
        for (int i = 0; i < items.Count; i += columns)
        {
            var row = new Item[columns];
            for (int c = 0; c < columns; c++) row[c] = i + c < items.Count ? items[i + c] : Item.Label("");
            rows.Add(row);
        }
        ShowRows(title, note, rows, DefaultRowHeight);
    }

    // Vòng tròn chọn: nút 'center' ở giữa, các ô xếp quanh, ô 'current' to hơn và luôn nằm bên trái.
    // side: cột nút phía trái bảng.
    public void ShowRing(string title, string caption, List<Item> side, List<Item> ring, int current, Item center)
    {
        const float sideWidth = 300f, radius = 270f, small = 104f, big = 150f, middleSize = 150f;
        Clear();
        _height = Margin * 2f + TitleHeight + LineHeight + radius * 2f + big + 20f;
        AddQuad(new Rect(0f, 0f, _width, _height), DesktopUi.PanelColor, 100);
        AddText(title, new Rect(Margin, Margin, _width - Margin * 2f, TitleHeight - 12f), 46f, DesktopUi.TextColor, false);
        AddText(caption, new Rect(Margin, Margin + TitleHeight, _width - Margin * 2f, LineHeight), 36f, DesktopUi.AccentColor, false);

        float top = Margin + TitleHeight + LineHeight + 20f;
        for (int i = 0; i < side.Count; i++)
        {
            var rect = new Rect(Margin, top + i * 78f, sideWidth, 68f);
            _buttons.Add(new Button { rect = rect, item = side[i], mesh = AddQuad(rect, side[i].color, 101) });
            AddText(side[i].text, new Rect(rect.x + 12f, rect.y, rect.width - 24f, rect.height), 34f, DesktopUi.TextColor, true);
        }

        var c = new Vector2((Margin + sideWidth + _width) * 0.5f, top + radius + big * 0.5f);
        for (int i = 0; i < ring.Count; i++)
        {
            float size = i == current ? big : small;
            float angle = (180f + (i - current) * 360f / ring.Count) / Mathf.Rad2Deg;
            var rect = new Rect(c.x + Mathf.Cos(angle) * radius - size * 0.5f, c.y + Mathf.Sin(angle) * radius - size * 0.5f, size, size);
            if (i == current) AddDisc(new Rect(rect.x - 8f, rect.y - 8f, size + 16f, size + 16f), DesktopUi.AccentColor, 100);
            else AddDisc(new Rect(rect.x - 3f, rect.y - 3f, size + 6f, size + 6f), DesktopUi.SoftTextColor, 100); // viền để thấy ô màu đen
            _buttons.Add(new Button { rect = rect, item = ring[i], mesh = AddDisc(rect, ring[i].color, 101) });
            if (ring[i].text != "") AddText(ring[i].text, rect, 34f, DesktopUi.TextColor, true);
        }
        var middle = new Rect(c.x - middleSize * 0.5f, c.y - middleSize * 0.5f, middleSize, middleSize);
        _buttons.Add(new Button { rect = middle, item = center, mesh = AddDisc(middle, center.color, 101) });
        AddText(center.text, middle, 64f, DesktopUi.TextColor, true);
    }

    private void Clear()
    {
        if (_content != null)
        {
            _content.gameObject.SetActive(false); // Destroy chỉ có hiệu lực cuối khung hình
            Destroy(_content.gameObject);
        }
        _content = new GameObject("Content").transform;
        _content.SetParent(transform, false);
        _buttons.Clear();
        _hover = -1;
    }

    // Mỗi hàng tự chia độ rộng theo weight. title = null: không có dòng tiêu đề.
    public void ShowRows(string title, string note, List<Item[]> rows, float rowHeight)
    {
        Clear();
        float inner = _width - Margin * 2f, gap = rowHeight < 70f ? 6f : Gap;
        var lines = Wrap(Lang.Show(note), 34f, inner);
        _height = Margin * 2f + (title != null ? TitleHeight : 0f) + lines.Count * LineHeight + (lines.Count > 0 ? Gap : 0f)
                  + rows.Count * rowHeight + Mathf.Max(0, rows.Count - 1) * gap;

        AddQuad(new Rect(0f, 0f, _width, _height), DesktopUi.PanelColor, 100);
        float y = Margin;
        if (title != null)
        {
            AddText(title, new Rect(Margin, y, inner, TitleHeight - 12f), 46f, DesktopUi.TextColor, false);
            y += TitleHeight;
        }
        foreach (var line in lines)
        {
            AddText(line, new Rect(Margin, y, inner, LineHeight), 34f, DesktopUi.SoftTextColor, false);
            y += LineHeight;
        }
        if (lines.Count > 0) y += Gap;

        float textSize = Mathf.Min(38f, rowHeight * 0.55f);
        foreach (var row in rows)
        {
            float total = 0f, x = Margin;
            foreach (var item in row) total += item.weight;
            foreach (var item in row)
            {
                var rect = new Rect(x, y, (inner - gap * (row.Length - 1)) * item.weight / total, rowHeight);
                x += rect.width + gap;
                if (item.action != null)
                    _buttons.Add(new Button { rect = rect, item = item, mesh = AddQuad(rect, item.color, 101) });
                if (item.text != "")
                    AddText(item.text, new Rect(rect.x + 12f, rect.y, rect.width - 24f, rect.height), textSize,
                            IsBright(item.color) ? new Color(0.1f, 0.1f, 0.12f, 1f) : DesktopUi.TextColor, item.action != null);
            }
            y += rowHeight + gap;
        }
    }

    // Nền sáng thì chữ phải tối
    private static bool IsBright(Color c) { return c.a > 0f && c.r * 0.3f + c.g * 0.59f + c.b * 0.11f > 0.6f; }

    // Tia có trúng bảng không. button = -1 nếu trúng nền.
    public bool Hit(Vector3 origin, Vector3 direction, out float distance, out int button)
    {
        distance = 0f;
        button = -1;
        if (!IsOpen) return false;

        // Đưa tia về hệ trục của bảng: trục Z là hướng xuyên qua mặt bảng
        var toLocal = Quaternion.Inverse(transform.rotation);
        var o = toLocal * (origin - transform.position);
        var d = toLocal * direction;
        if (d.z < 0.001f) return false; // nhìn từ phía sau hoặc song song

        distance = -o.z / d.z;
        if (distance <= 0f) return false;

        var hit = o + d * distance;
        var p = new Vector2(hit.x * UnitsPerMeter + _width * 0.5f, _height * 0.5f - hit.y * UnitsPerMeter);
        if (p.x < 0f || p.y < 0f || p.x > _width || p.y > _height) return false;

        for (int i = 0; i < _buttons.Count; i++)
            if (_buttons[i].rect.Contains(p)) button = i;
        return true;
    }

    public void Hover(int button)
    {
        if (button == _hover) return;
        Paint(_hover, false);
        _hover = button;
        Paint(_hover, true);
    }

    public void Press(int button)
    {
        if (button >= 0 && button < _buttons.Count && _buttons[button].item.action != null) _buttons[button].item.action();
    }

    private void Paint(int button, bool bright)
    {
        if (button < 0 || button >= _buttons.Count) return;
        var c = _buttons[button].item.color;
        SetColor(_buttons[button].mesh, bright ? Color.Lerp(c, Color.white, 0.25f) : c);
    }

    // ------------------------------------------------------------ Vẽ
    private Mesh AddDisc(Rect r, Color color, int order)
    {
        const int Segments = 40;
        var points = new Vector3[Segments + 1];
        var triangles = new int[Segments * 3];
        points[0] = new Vector3(r.x + r.width * 0.5f - _width * 0.5f, _height * 0.5f - r.y - r.height * 0.5f, 0f);
        for (int i = 0; i < Segments; i++)
        {
            float angle = i * 360f / Segments / Mathf.Rad2Deg;
            points[i + 1] = points[0] + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (r.width * 0.5f);
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = (i + 1) % Segments + 1;
        }
        return AddMesh(points, new Vector2[Segments + 1], triangles, color, order);
    }

    private Mesh AddQuad(Rect r, Color color, int order)
    {
        float x0 = r.x - _width * 0.5f, x1 = x0 + r.width, y1 = _height * 0.5f - r.y, y0 = y1 - r.height;
        return AddMesh(new[] { new Vector3(x0, y0, 0f), new Vector3(x0, y1, 0f), new Vector3(x1, y1, 0f), new Vector3(x1, y0, 0f) },
                       new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) },
                       new[] { 0, 1, 2, 0, 2, 3 }, color, order);
    }

    private Mesh AddMesh(Vector3[] points, Vector2[] uv, int[] triangles, Color color, int order)
    {
        var go = new GameObject("Shape");
        go.transform.SetParent(_content, false);
        var mesh = new Mesh { vertices = points, uv = uv, triangles = triangles };
        SetColor(mesh, color);
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Flat();
        renderer.sortingOrder = order;
        return mesh;
    }

    // Dự án dùng không gian màu Linear. Unity không tự đổi màu ghi vào lưới và chữ 3D,
    // nên không đổi ở đây thì mọi màu bị nhạt so với bản máy tính.
    private static Color Shown(Color c) { return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c; }

    private static void SetColor(Mesh mesh, Color c)
    {
        var colors = new Color[mesh.vertices.Length];
        c = Shown(c);
        for (int i = 0; i < colors.Length; i++) colors[i] = c;
        mesh.colors = colors;
    }

    private void AddText(string text, Rect r, float size, Color color, bool centered)
    {
        text = Lang.Show(text);
        // Chữ dài hơn chỗ chứa thì thu nhỏ cho vừa
        float width = Measure(text, size);
        if (width > r.width) size *= r.width / width;

        var label = CreateLabel(_content, size, color, centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
        label.text = text;
        label.transform.localPosition = new Vector3(r.x - _width * 0.5f + (centered ? r.width * 0.5f : 0f),
                                                    _height * 0.5f - r.y - r.height * 0.5f, 0f);
    }

    // size: chiều cao chữ theo đơn vị của object cha
    public static TextMesh CreateLabel(Transform parent, float size, Color color, TextAnchor anchor)
    {
        var go = new GameObject("Label");
        go.transform.SetParent(parent, false);
        var renderer = go.AddComponent<MeshRenderer>();
        var label = go.AddComponent<TextMesh>();
        label.font = DefaultFont();
        label.fontSize = FontPixels;
        label.characterSize = size * 10f / FontPixels; // quy ước của TextMesh: 10 pixel chữ = 1 đơn vị
        label.anchor = anchor;
        label.alignment = anchor == TextAnchor.MiddleCenter ? TextAlignment.Center : TextAlignment.Left;
        label.color = Shown(color);
        renderer.sharedMaterial = label.font.material;
        renderer.sortingOrder = 102;
        return label;
    }

    public static float Measure(string text, float size)
    {
        var font = DefaultFont();
        font.RequestCharactersInTexture(text, FontPixels);
        float width = 0f;
        foreach (char c in text)
        {
            CharacterInfo info;
            if (font.GetCharacterInfo(c, out info, FontPixels)) width += info.advance;
        }
        return width * size / FontPixels;
    }

    // Ngắt dòng theo từ
    public static List<string> Wrap(string text, float size, float maxWidth)
    {
        var lines = new List<string>();
        foreach (var paragraph in (text ?? "").Split('\n'))
        {
            string line = "";
            foreach (var word in paragraph.Split(' '))
            {
                if (word == "") continue;
                string longer = line == "" ? word : line + " " + word;
                if (line != "" && Measure(longer, size) > maxWidth) { lines.Add(line); line = word; }
                else line = longer;
            }
            if (line != "") lines.Add(line);
        }
        return lines;
    }

    private static Font DefaultFont()
    {
        if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return _font;
    }

    // Shader của phông chữ vẽ đè lên mọi vật nên bảng không bị tường hay tủ che
    private static Material Flat()
    {
        if (_flat == null) _flat = new Material(DefaultFont().material.shader) { mainTexture = Texture2D.whiteTexture };
        return _flat;
    }
}
