using UnityEngine;

// ============================================================
// CORE 5: Điểm người dùng đánh dấu trên sàn, để nói với AI "đặt ở đây".
// DesktopInteraction tự tạo. Trong VR, tia trỏ của tay cầm sẽ gọi Show().
// ============================================================
public class FloorMarker : MonoBehaviour
{
    private const int Segments = 32;
    private const float Radius = 0.15f;
    private const float Lift = 0.02f; // nâng khỏi mặt sàn để không bị nhấp nháy

    private LineRenderer _line;

    public bool HasPoint { get; private set; }
    public Vector3 Point { get; private set; }

    public static FloorMarker Create()
    {
        var marker = new GameObject("FloorMarker").AddComponent<FloorMarker>();
        marker._line = marker.gameObject.AddComponent<LineRenderer>();
        marker._line.material = new Material(Shader.Find("Sprites/Default"));
        marker._line.widthMultiplier = 0.02f;
        marker._line.positionCount = Segments + 3;
        marker._line.useWorldSpace = true;
        marker._line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        marker._line.startColor = marker._line.endColor = new Color(1f, 0.8f, 0.1f);
        marker.Hide();
        return marker;
    }

    public void Show(Vector3 point)
    {
        Point = point;
        HasPoint = true;

        // Vòng tròn, rồi vào tâm và một nét thẳng đứng để dễ thấy từ xa
        var center = point + Vector3.up * Lift;
        for (int i = 0; i <= Segments; i++)
            _line.SetPosition(i, center + Quaternion.Euler(0f, i * 360f / Segments, 0f) * new Vector3(Radius, 0f, 0f));
        _line.SetPosition(Segments + 1, center);
        _line.SetPosition(Segments + 2, center + Vector3.up * 0.4f);
        _line.enabled = true;
    }

    public void Hide()
    {
        HasPoint = false;
        _line.enabled = false;
    }
}
