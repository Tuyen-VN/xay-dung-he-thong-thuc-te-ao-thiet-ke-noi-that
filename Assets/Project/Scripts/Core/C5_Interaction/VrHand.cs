using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

// ============================================================
// CORE 5 (VR): một tay cầm. Đọc nút và tia chỉ từ XR Interaction Toolkit, vẽ tia chỉ.
// Kính thật hay bộ giả lập đều đi qua NearFarInteractor nên phần còn lại không cần phân biệt.
// ============================================================
public class VrHand
{
    private const float IdleLength = 3f;
    private const float SimulatorLook = 0.2f; // độ nhạy gốc của bộ giả lập

    private readonly NearFarInteractor _interactor;
    private readonly LineRenderer _line;

    public Vector3 Origin { get; set; }
    public Vector3 Direction { get; set; }
    public bool IsActive { get; set; }
    public bool GripPressed { get; set; }     // vừa bấm nút cầm
    public bool GripReleased { get; set; }    // vừa thả nút cầm
    public bool GripHeld { get; set; }
    public bool TriggerPressed { get; set; }  // vừa bấm cò
    public bool TriggerHeld { get; set; }

    public VrHand(NearFarInteractor interactor)
    {
        _interactor = interactor;

        // Tia có sẵn của bộ mẫu chỉ hiện khi chạm vật tương tác của XRI, nên thay bằng tia riêng
        if (interactor != null)
            foreach (var line in interactor.GetComponentsInChildren<LineRenderer>(true)) line.gameObject.SetActive(false);

        _line = new GameObject("VrRay").AddComponent<LineRenderer>();
        _line.material = new Material(Shader.Find("Sprites/Default"));
        _line.widthMultiplier = 0.006f;
        _line.positionCount = 2;
        _line.useWorldSpace = true;
        _line.sortingOrder = VrPanel.TopOrder;
        _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _line.enabled = false;
    }

    // Gọi đầu mỗi khung hình. lookPoint: điểm người dùng đang nhìn vào.
    public void Read(Vector3 lookPoint)
    {
        if (_interactor == null) return;

        IsActive = _interactor.isActiveAndEnabled;
        GripPressed = IsActive && _interactor.selectInput.ReadWasPerformedThisFrame();
        TriggerPressed = IsActive && _interactor.activateInput.ReadWasPerformedThisFrame();
        TriggerHeld = IsActive && _interactor.activateInput.ReadIsPerformed();
        GripHeld = IsActive && _interactor.selectInput.ReadIsPerformed();
        // Tay cầm mất kết nối giữa chừng cũng coi như thả tay
        GripReleased = !GripHeld;

        Origin = _interactor.transform.position;
        Direction = AimWithHead() ? (lookPoint - Origin).normalized : _interactor.transform.forward;
    }

    // Ở chế độ đi lại, bộ giả lập chỉ quay tay cầm sang trái phải chứ không ngẩng lên cúi xuống,
    // nên cho tia chỉ theo hướng nhìn. Trên kính thật không có bộ giả lập, tia luôn theo tay cầm.
    private static bool AimWithHead()
    {
        var simulator = XRInteractionSimulator.instance;
        return simulator != null && simulator.manipulatingFPS;
    }

    // Lúc gõ chữ thì tắt bộ giả lập, nếu không W A S D vừa ra chữ vừa làm người dùng đi
    public static void EnableSimulator(bool on)
    {
        if (XRInteractionSimulator.instance != null) XRInteractionSimulator.instance.enabled = on;
    }

    public static void ApplySettings(ControlSettings settings)
    {
        foreach (var move in Object.FindObjectsByType<ContinuousMoveProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            move.moveSpeed = settings.walkSpeed;

        var simulator = XRInteractionSimulator.instance;
        if (simulator == null) return;
        simulator.bodyTranslateMultiplier = settings.walkSpeed / simulator.translateXSpeed;
        simulator.rotateXSensitivity = simulator.rotateYSensitivity = SimulatorLook * settings.lookPercent * 0.01f;
    }

    // Cần gạt tay phải, trái âm phải dương. Bộ giả lập: phím J, L.
    public static float StickX()
    {
        var controller = UnityEngine.InputSystem.XR.XRController.rightHand;
        if (controller == null) return 0f;
        var stick = controller.TryGetChildControl<Vector2Control>("thumbstick") ?? controller.TryGetChildControl<Vector2Control>("primary2DAxis");
        return stick != null ? stick.ReadValue().x : 0f;
    }

    // Cần gạt phải bình thường dùng để xoay người. Lúc chọn màu thì tắt để không bị quay đi.
    public static void EnableTurning(bool on)
    {
        foreach (var turn in Object.FindObjectsByType<SnapTurnProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) turn.enabled = on;
        foreach (var turn in Object.FindObjectsByType<ContinuousTurnProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) turn.enabled = on;
    }

    public static bool IsSimulated { get { return XRInteractionSimulator.instance != null; } }

    // Nút A (tay phải) hoặc X (tay trái)
    public static bool IsMenuDown()
    {
        return IsPrimaryDown(UnityEngine.InputSystem.XR.XRController.rightHand)
            || IsPrimaryDown(UnityEngine.InputSystem.XR.XRController.leftHand);
    }

    private static bool IsPrimaryDown(UnityEngine.InputSystem.XR.XRController controller)
    {
        var button = controller != null ? controller.TryGetChildControl<ButtonControl>("primaryButton") : null;
        return button != null && button.isPressed;
    }

    public void Hide() { _line.enabled = false; }

    public void Draw(float length, Color color)
    {
        _line.enabled = IsActive;
        if (!IsActive) return;
        _line.SetPosition(0, Origin);
        _line.SetPosition(1, Origin + Direction * (length > 0f ? length : IdleLength));
        _line.startColor = new Color(color.r, color.g, color.b, 0.15f);
        _line.endColor = color;
    }
}
