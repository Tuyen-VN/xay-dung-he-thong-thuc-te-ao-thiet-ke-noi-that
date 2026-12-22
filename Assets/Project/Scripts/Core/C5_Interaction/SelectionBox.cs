using UnityEngine;

// ============================================================
// CORE 5: Khung viền quanh món đang chọn.
// Vẽ bằng LineRenderer nên không đụng tới vật liệu của nội thất.
// DesktopInteraction tự tạo, không cần gắn tay. VR sau này dùng lại được.
// ============================================================
public class SelectionBox : MonoBehaviour
{
    private const float Padding = 0.01f;

    // Thứ tự đi qua 8 góc để vẽ đủ 12 cạnh bằng một nét
    private static readonly int[] Path = { 0, 1, 2, 3, 0, 4, 5, 1, 5, 6, 2, 6, 7, 3, 7, 4 };

    private LineRenderer _line;

    public static SelectionBox Create()
    {
        var box = new GameObject("SelectionBox").AddComponent<SelectionBox>();
        box._line = box.gameObject.AddComponent<LineRenderer>();
        box._line.material = new Material(Shader.Find("Sprites/Default"));
        box._line.widthMultiplier = 0.012f;
        box._line.positionCount = Path.Length;
        box._line.useWorldSpace = true;
        box._line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        box.Hide();
        return box;
    }

    public void Show(OrientedBox b, Color color)
    {
        var h = b.halfExtents + new Vector3(Padding, Padding, Padding);
        var corners = new[]
        {
            new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
            new Vector3(h.x, -h.y, h.z),   new Vector3(-h.x, -h.y, h.z),
            new Vector3(-h.x, h.y, -h.z),  new Vector3(h.x, h.y, -h.z),
            new Vector3(h.x, h.y, h.z),    new Vector3(-h.x, h.y, h.z)
        };
        for (int i = 0; i < Path.Length; i++)
            _line.SetPosition(i, b.center + b.rotation * corners[Path[i]]);

        _line.startColor = color;
        _line.endColor = color;
        _line.enabled = true;
    }

    public void Hide() { _line.enabled = false; }
}
