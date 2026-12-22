using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): chọn, xóa và thêm lại nội thất bằng chuột, bàn phím.
// Lớp này chỉ nhận phím rồi gọi FurniturePlacer (Core 2), không chứa luật đặt đồ.
// Gắn vào cùng object với RoomBuilder.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class DesktopInteraction : MonoBehaviour
{
    [Tooltip("Để trống sẽ dùng camera có tag MainCamera.")]
    public Camera viewCamera;
    public float maxDistance = 20f;
    public Color selectedColor = new Color(0.2f, 0.9f, 1f);

    private const string Help =
        "WASD: đi   Shift: đi nhanh   Giữ chuột phải: nhìn quanh\n" +
        "Chuột trái: chọn   Delete hoặc X: xóa   Esc: bỏ chọn\n" +
        "1: giường   2: tủ   3: bàn   4: ghế";

    private RoomBuilder _builder;
    private PlacedFurniture _selected;
    private SelectionBox _box;
    private string _message = "";

    private void Awake()
    {
        _builder = GetComponent<RoomBuilder>();
        _box = SelectionBox.Create();
    }

    private void Update()
    {
        // Dựng lại phòng làm món đang chọn biến mất -> bỏ chọn
        if (_selected == null || !_selected.gameObject.activeInHierarchy) Select(null);
        if (_builder.Placer == null) return;

        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) PickUnderCursor(mouse.position.ReadValue());

        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame) Select(null);
        if (kb.deleteKey.wasPressedThisFrame || kb.xKey.wasPressedThisFrame) RemoveSelected();

        if (kb.digit1Key.wasPressedThisFrame) Add(FurnitureCategory.Bed);
        if (kb.digit2Key.wasPressedThisFrame) Add(FurnitureCategory.Wardrobe);
        if (kb.digit3Key.wasPressedThisFrame) Add(FurnitureCategory.Desk);
        if (kb.digit4Key.wasPressedThisFrame) Add(FurnitureCategory.Chair);
    }

    private void PickUnderCursor(Vector2 screenPos)
    {
        var cam = viewCamera != null ? viewCamera : Camera.main;
        if (cam == null) return;

        RaycastHit hit;
        bool ok = Physics.Raycast(cam.ScreenPointToRay(screenPos), out hit, maxDistance);
        // Collider có thể nằm ở object con, còn PlacedFurniture luôn ở root của món
        Select(ok ? hit.collider.GetComponentInParent<PlacedFurniture>() : null);
    }

    private void Select(PlacedFurniture pf)
    {
        _selected = pf;
        if (pf == null) _box.Hide();
        else _box.Show(pf.box, selectedColor);
    }

    private void RemoveSelected()
    {
        if (_selected == null) { Say("Chưa chọn món nào."); return; }

        string label = _selected.data.furnitureName;
        if (_builder.Placer.Remove(_selected)) Say("Đã xóa: " + label);
        Select(null);
    }

    // Bước 8B: thêm món vào Slot trống đúng loại. Đặt tự do sẽ có ở bước 8C.
    private void Add(FurnitureCategory category)
    {
        var report = new RoomBuildReport();
        var pf = _builder.Placer.PlaceRequest(new FurnitureRequest { category = category }, report);

        if (pf != null) { Select(pf); Say("Đã thêm: " + pf.data.furnitureName); }
        else Say("Không thêm được " + category + ": " + report.entries[0].note);
    }

    private void Say(string text)
    {
        _message = text;
        Debug.Log("[Desktop] " + text);
    }

    private void OnGUI()
    {
        string current = _selected != null ? "Đang chọn: " + _selected.data.furnitureName : "Chưa chọn món nào";
        GUI.Box(new Rect(10, 10, 430, 110), "");
        GUI.Label(new Rect(20, 15, 415, 100), Help + "\n\n" + current + "\n" + _message);
    }
}
