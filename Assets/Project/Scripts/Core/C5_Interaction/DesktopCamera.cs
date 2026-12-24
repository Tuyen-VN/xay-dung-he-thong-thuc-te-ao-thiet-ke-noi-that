using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): đi lại và nhìn quanh phòng.
// WASD: đi | Shift: đi nhanh | giữ chuột phải: nhìn quanh
// Gắn vào Main Camera. Trong VR, phần này được thay bằng XR Origin.
// ============================================================
[RequireComponent(typeof(Camera))]
public class DesktopCamera : MonoBehaviour
{
    [Tooltip("Tốc độ đi và độ nhạy nhìn quanh chỉnh trong bảng Cài đặt (ControlSettings).")]
    public float runFactor = 2f;
    public float lookSensitivity = 0.12f;
    [Tooltip("Độ cao mắt so với mặt sàn (m).")]
    public float eyeHeight = 1.6f;

    // Mét, tính từ mép sàn. Tường lấn vào trong mép sàn tới 12 cm, cộng khoảng cách để mắt không lọt vào tường.
    private const float WallMargin = 0.3f;
    private const float BodyRadius = 0.2f;   // mét, khoảng cách tới đồ đạc
    private const float SmoothTime = 0.08f;  // giây, để lúc bắt đầu và lúc dừng không bị giật
    private const float MaxFrame = 0.05f;    // giây, khung hình nào bị khựng thì không nhảy một đoạn dài

    private float _yaw;
    private float _pitch;
    private float _floorY;
    private Vector3 _velocity;
    private RoomBuilder _builder;
    private DesktopInteraction _interaction;

    private void OnEnable()
    {
        _builder = FindFirstObjectByType<RoomBuilder>();
        if (_builder != null) _builder.RoomBuilt += MoveToSpawn;
    }

    private void Start()
    {
        var e = transform.eulerAngles;
        _yaw = e.y;
        _pitch = e.x > 180f ? e.x - 360f : e.x;
        QualitySettings.vSyncCount = 1; // khung hình đều hơn, đi lại đỡ giật
        GetComponent<Camera>().nearClipPlane = 0.05f; // đứng sát đồ không bị cắt hình
    }

    private void Update()
    {
        Look();
        Walk();
    }

    private void OnDisable()
    {
        if (_builder != null) _builder.RoomBuilt -= MoveToSpawn;
        Cursor.lockState = CursorLockMode.None;
    }

    // Dựng phòng xong thì đứng vào PlayerSpawn của phòng đó
    private void MoveToSpawn(RoomContext room)
    {
        if (room.SpawnPoint == null) return;
        _floorY = room.SpawnPoint.position.y;
        _yaw = room.SpawnPoint.eulerAngles.y;
        _pitch = 0f;
        transform.SetPositionAndRotation(room.SpawnPoint.position + Vector3.up * eyeHeight, Quaternion.Euler(0f, _yaw, 0f));
    }

    private void Look()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        // Khóa con trỏ khi đang nhìn quanh để chuột không chạy ra ngoài cửa sổ
        if (mouse.rightButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
        if (mouse.rightButton.wasReleasedThisFrame) Cursor.lockState = CursorLockMode.None;
        if (!mouse.rightButton.isPressed) return;

        Vector2 d = mouse.delta.ReadValue() * (lookSensitivity * ControlSettings.Desktop.lookPercent * 0.01f);
        _yaw += d.x;
        _pitch = Mathf.Clamp(_pitch - d.y, -80f, 80f);
        transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
    }

    private void Walk()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        // Đang gõ chữ thì W A S D là chữ, không phải lệnh đi
        if (_interaction == null && _builder != null) _interaction = _builder.GetComponent<DesktopInteraction>();
        if (_interaction != null && _interaction.IsTyping) { _velocity = Vector3.zero; return; }

        var dir = Vector3.zero;
        if (kb.wKey.isPressed) dir.z += 1f;
        if (kb.sKey.isPressed) dir.z -= 1f;
        if (kb.dKey.isPressed) dir.x += 1f;
        if (kb.aKey.isPressed) dir.x -= 1f;

        float speed = ControlSettings.Desktop.walkSpeed * (kb.leftShiftKey.isPressed ? runFactor : 1f);
        float time = Mathf.Min(Time.deltaTime, MaxFrame);
        var wanted = Quaternion.Euler(0f, _yaw, 0f) * dir.normalized * speed;
        _velocity += (wanted - _velocity) * (1f - Mathf.Exp(-time / SmoothTime));
        if (dir.sqrMagnitude < 0.01f && _velocity.magnitude < 0.01f) _velocity = Vector3.zero;

        var from = transform.position;
        var pos = from + _velocity * time;
        pos.y = _floorY + eyeHeight;
        // Đi sát tường hoặc đồ đạc thì trượt dọc theo, không xuyên qua
        if (_builder != null && _builder.Current != null)
            pos = _builder.Current.Step(from, pos, WallMargin, BodyRadius, _interaction != null ? _interaction.HeldItem : null, float.MinValue);
        transform.position = pos;
    }
}
