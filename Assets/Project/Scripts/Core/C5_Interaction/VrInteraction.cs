using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// ============================================================
// CORE 5 (VR): chọn, cầm, dời, xoay nội thất bằng tay cầm và bảng nút trong phòng.
//   Giữ nút cầm (grip) khi chỉ vào món : cầm và dời, thả ra để đặt
//   Cò (trigger) khi đang cầm          : bấm để xoay một nấc, giữ để xoay từ từ
//   Cò khi chỉ vào nút / món / sàn     : bấm nút / chọn món / đánh dấu chỗ đặt
//   Cò khi chỉ vào chỗ khác, hoặc nút A : hiện hoặc ẩn bảng nút
//   Món mới lấy từ bảng đi theo tia chỉ : cò để đặt, nút cầm để xoay, nút A để hủy
// Dùng chung FurniturePlacer, DesignSession, AiDesignController với bản máy tính, không có luật riêng.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class VrInteraction : MonoBehaviour
{
    private enum Page { Main, Ai, Type, Rooms, Furniture, Saved, Settings, Help }

    [Tooltip("Để trống sẽ dùng camera có tag MainCamera.")]
    public Camera viewCamera;
    public float maxDistance = 12f;
    public float panelDistance = 1.5f;

    private const int PageSize = 6;
    private const float TipSeconds = 8f;
    private const float StartDelay = 0.5f; // giây
    private const float HoldDelay = 0.25f; // giây, giữ lâu hơn thì xoay từ từ
    private const float MinTurn = 0.25f;   // độ
    private const float WallMargin = 0.3f; // mét, giữ đầu người dùng cách mép sàn
    private const float BarDistance = 1.6f, BarLift = 0.62f; // mét

    private static readonly Color SelectedColor = new Color(0.2f, 0.9f, 1f);
    private static readonly Color ValidColor = new Color(0.3f, 1f, 0.4f);
    private static readonly Color InvalidColor = new Color(1f, 0.25f, 0.2f);

    // Phím tắt của bản máy tính không dùng được trong VR
    private static readonly string[] KeyHints =
    {
        " (Esc: hủy)", " (U: hoàn tác)", " (Bấm G để trả lời)", " Bấm G để nhờ AI thêm đồ, hoặc Tab để tự chọn."
    };

    private RoomBuilder _builder;
    private DesignSession _session;
    private AiDesignController _ai;
    private SelectionBox _box;
    private FloorMarker _marker;
    private VrPanel _panel;
    private VrPanel _bar; // thanh menu nhanh phía trên tầm mắt
    private DesktopPromptPanel _prompt; // ô chữ dùng chung với bản máy tính
    private TextMesh _tip;
    private float _tipUntil;
    private List<VrHand> _hands;

    private Page _page = Page.Main;
    private int _first; // dòng đầu tiên của danh sách đang xem
    private string _message = "";
    private bool _wasBusy;
    private bool _started;

    private PlacedFurniture _selected;
    private VrHand _holder; // tay đang cầm món đã chọn, null nếu không cầm
    private Vector3 _startPosition, _grabOffset;
    private Quaternion _startRotation, _rotation;
    private ValidationResult _state;
    private SavedDesign _before;
    private bool _carrying;    // món đang cầm là món mới, chưa đặt lần nào
    private VrHand _lastHand;  // tay vừa bấm nút trên bảng
    private bool _menuDown;
    private float _spinTime, _spinAngle; // đang giữ nút xoay

    // Đang gõ câu cho AI
    private bool _typing, _typeNewRoom;
    private int _typeDelay;
    private string _typed = "", _lastText = "";

    private Camera Cam { get { return viewCamera != null ? viewCamera : Camera.main; } }
    private FurniturePlacer Placer { get { return _builder.Placer; } }
    private bool HasRoom { get { return _builder.Current != null; } }

    public string Message { get { return _message; } }
    public VrPanel Panel { get { return _panel; } }
    public PlacedFurniture Selected { get { return _selected; } }
    public bool IsHolding { get { return _holder != null; } }

    private void Awake()
    {
        _builder = GetComponent<RoomBuilder>();
        _session = GetOrAdd<DesignSession>();
        _ai = GetOrAdd<AiDesignController>();
        _box = SelectionBox.Create();
        _marker = FloorMarker.Create();
        _panel = VrPanel.Create();
        _bar = VrPanel.Create(1500f);
        _prompt = GetOrAdd<DesktopPromptPanel>();
        _tip = VrPanel.CreateLabel(null, 0.045f, DesktopUi.AccentColor, TextAnchor.MiddleCenter);
        _builder.RoomBuilt += OnRoomBuilt;
    }

    private void OnDestroy() { if (_builder != null) _builder.RoomBuilt -= OnRoomBuilt; }

    private void Start()
    {
        if (_hands == null)
            UseHands(FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Select(i => new VrHand(i)).ToList());
        VrHand.ApplySettings(ControlSettings.Vr);
        BuildBar();
        if (_hands.Count == 0) Debug.LogError("[VR] Không thấy NearFarInteractor. Cần có XR Origin (XR Rig) trong Scene.");
    }

    public void UseHands(List<VrHand> hands) { _hands = hands; }

    private T GetOrAdd<T>() where T : Component
    {
        var c = GetComponent<T>();
        return c != null ? c : gameObject.AddComponent<T>();
    }

    private void OnRoomBuilt(RoomContext room)
    {
        _marker.Hide();
        Deselect();
        _panel.Close(); // để thấy căn phòng vừa dựng
    }

    // ------------------------------------------------------------ Mỗi khung hình
    private void Update()
    {
        if (Cam == null || _hands == null) return;
        if (_selected == null || !_selected.gameObject.activeInHierarchy) Deselect();

        // Chờ kính báo vị trí đầu rồi mới đặt bảng trước mặt
        if (!_started && Time.timeSinceLevelLoad > StartDelay) { _started = true; if (!HasRoom) OpenPanel(Page.Main); }

        // Việc của AI chạy nền: vừa bắt đầu hoặc vừa xong thì vẽ lại bảng
        if (_ai.IsBusy != _wasBusy) { _wasBusy = _ai.IsBusy; Refresh(); }
        if (_session.Proposal != null && !_panel.IsOpen) OpenPanel(Page.Main);

        var look = LookPoint();
        if (_typing)
        {
            UpdateTyping(look);
            // Bộ giả lập đang tắt để nhường bàn phím, hoặc còn chờ thả cò
            if (!_typing || !_prompt.IsOpen || VrHand.IsSimulated)
            {
                foreach (var hand in _hands) hand.Hide();
                return;
            }
        }

        bool menu = MenuPressed();
        if (menu && _holder == null) TogglePanel();
        else if (menu && _carrying) CancelCarry();

        UpdateBar();
        int hover = -1, barHover = -1;
        foreach (var hand in _hands)
        {
            hand.Read(look);
            if (!hand.IsActive && hand != _holder) { hand.Draw(0f, Color.white); continue; }
            if (hand == _holder && _carrying) UpdateCarrying(hand);
            else if (hand == _holder) UpdateHolding(hand);
            else UpdatePointing(hand, ref hover, ref barHover);
        }
        _panel.Hover(hover);
        _bar.Hover(barHover);
        DrawBox();
        DrawTip();
    }

    // Đi sát tường thì đẩy cả người dùng trở vào, đi chéo thì trượt dọc tường
    private void LateUpdate()
    {
        if (Cam == null || !HasRoom) return;
        var head = Cam.transform;
        var push = _builder.Current.KeepInside(head.position, WallMargin) - head.position;
        if (push.magnitude > 0.0001f) head.root.position += push;
    }

    private void UpdatePointing(VrHand hand, ref int hover, ref int barHover)
    {
        float distance;
        int button;
        if (_panel.Hit(hand.Origin, hand.Direction, out distance, out button))
        {
            hand.Draw(distance, DesktopUi.AccentColor);
            if (button >= 0) hover = button;
            if (hand.TriggerPressed) { _lastHand = hand; _panel.Press(button); }
            return;
        }
        if (_bar.Hit(hand.Origin, hand.Direction, out distance, out button))
        {
            hand.Draw(distance, DesktopUi.AccentColor);
            if (button >= 0) barHover = button;
            if (hand.TriggerPressed) { _lastHand = hand; _bar.Press(button); }
            return;
        }

        RaycastHit hit;
        bool found = Physics.Raycast(hand.Origin, hand.Direction, out hit, maxDistance);
        var target = found ? hit.collider.GetComponentInParent<PlacedFurniture>() : null;
        hand.Draw(found ? hit.distance : 0f, target != null ? SelectedColor : Color.white);

        // Đang chờ AI hoặc chờ trả lời đề xuất thì chưa cho sửa phòng
        bool canEdit = HasRoom && !_ai.IsBusy && _session.Proposal == null && _holder == null;
        if (hand.GripPressed && canEdit && target != null) { Grab(hand, target); return; }
        if (!hand.TriggerPressed || _holder != null) return;

        if (canEdit && target != null) Select(target);
        else if (!(canEdit && found && MarkFloor(hit))) TogglePanel();
    }

    // Điểm đang nhìn: trên bảng, trên vật, hoặc một điểm phía trước
    private Vector3 LookPoint()
    {
        var head = Cam.transform;
        float distance;
        int button;
        if (_holder == null && (_panel.Hit(head.position, head.forward, out distance, out button)
                                || _bar.Hit(head.position, head.forward, out distance, out button)))
            return head.position + head.forward * distance;
        RaycastHit hit;
        return head.position + head.forward * (Physics.Raycast(head.position, head.forward, out hit, maxDistance) ? hit.distance : 5f);
    }

    // ------------------------------------------------------------ Cầm, dời, xoay
    private void Grab(VrHand hand, PlacedFurniture target)
    {
        _selected = target;
        _holder = hand;
        _before = _session.Snapshot();
        _startPosition = target.FloorPosition;
        _startRotation = _rotation = target.box.rotation;
        _state = ValidationResult.Ok;
        _panel.Close();

        // Giữ khoảng lệch để món không nhảy tâm về đúng điểm chỉ
        Vector3 p;
        _grabOffset = FloorPoint(hand, out p) ? _startPosition - p : Vector3.zero;
        Say("Đang cầm: " + Label(target));
    }

    private void UpdateHolding(VrHand hand)
    {
        if (hand.GripReleased) { Release(); return; }
        Spin(hand.TriggerHeld);

        Follow(hand);
    }

    // Bấm nhanh: xoay một nấc lúc thả ra. Giữ: xoay từ từ.
    private void Spin(bool held)
    {
        float angle = 0f;
        if (held)
        {
            _spinTime += Time.deltaTime;
            if (_spinTime > HoldDelay) _spinAngle += ControlSettings.Vr.turnSpeed * Time.deltaTime;
            if (_spinAngle < MinTurn) return;
            angle = _spinAngle;
            _spinAngle = 0f;
        }
        else
        {
            if (_spinTime > 0f && _spinTime <= HoldDelay) angle = ControlSettings.Vr.turnStep;
            _spinTime = _spinAngle = 0f;
        }
        if (angle != 0f) _rotation = Quaternion.Euler(0f, angle, 0f) * _rotation;
    }

    private void Follow(VrHand hand)
    {
        Vector3 p;
        var target = _selected.FloorPosition;
        if (FloorPoint(hand, out p)) target = IsInRoom(p) ? p + _grabOffset : KeepInRoom(p + _grabOffset);
        _state = Placer.Preview(_selected, target, _rotation);
        hand.Draw((_selected.box.center - hand.Origin).magnitude, _state.ok ? ValidColor : InvalidColor);
    }

    // ------------------------------------------------------------ Món mới lấy từ bảng
    private void BeginCarry(FurnitureData data, Vector3 position, Quaternion rotation)
    {
        _before = _session.Snapshot();
        _selected = Placer.BeginNew(data, position, rotation);
        _state = Placer.Preview(_selected, position, rotation);
        _rotation = rotation;
        _grabOffset = Vector3.zero;
        _holder = _lastHand;
        _carrying = true;
        _panel.Close();
        Say("Đang cầm: " + data.furnitureName);
    }

    private void UpdateCarrying(VrHand hand)
    {
        if (!hand.IsActive) { CancelCarry(); return; }
        Spin(hand.GripHeld);
        Follow(hand);
        if (!hand.TriggerPressed) return;

        if (!_state.ok) { Say("Chưa đặt được: " + _state.reason); return; } // vẫn cầm để chọn chỗ khác
        _carrying = false;
        _holder = null;
        _session.Remember(_before);
        Say("Đã đặt: " + Label(_selected));
    }

    private void CancelCarry()
    {
        string label = Label(_selected);
        Placer.Remove(_selected);
        Deselect();
        Say("Đã hủy: " + label);
    }

    private void Release()
    {
        _holder = null;
        _spinTime = _spinAngle = 0f;
        bool moved = (_selected.FloorPosition - _startPosition).sqrMagnitude > 0.0001f
                     || Quaternion.Angle(_rotation, _startRotation) > 0.1f;
        var v = Placer.Confirm(_selected, _startPosition, _startRotation);
        if (v.ok && moved) _session.Remember(_before);
        Say(!v.ok ? "Trả về chỗ cũ: " + v.reason : moved ? "Đã đặt: " + Label(_selected) : "Đang chọn: " + Label(_selected));
    }

    // Điểm tia chỉ cắt mặt sàn. Tính bằng mặt phẳng nên không bị đồ đạc che.
    private bool FloorPoint(VrHand hand, out Vector3 point)
    {
        point = Vector3.zero;
        if (hand.Direction.y > -0.02f) return false; // chỉ ngang hoặc lên trên
        float distance = (_builder.Current.Room.transform.position.y - hand.Origin.y) / hand.Direction.y;
        if (distance <= 0f) return false;
        point = hand.Origin + hand.Direction * distance;
        return true;
    }

    private bool IsInRoom(Vector3 point)
    {
        if (_builder.Current.Floor == null) return true;
        var p = _builder.Current.Room.transform.InverseTransformPoint(point);
        var area = _builder.Current.FloorArea();
        return p.x > area.xMin && p.x < area.xMax && p.z > area.yMin && p.z < area.yMax;
    }

    // Tia chỉ vào tường thì mặt sàn dưới tia nằm ngoài phòng: giữ món sát tường thay vì để nó biến mất sau tường
    private Vector3 KeepInRoom(Vector3 point)
    {
        const float WallGap = 0.13f; // tường lấn vào trong mép sàn tới 12 cm
        var root = _builder.Current.Room.transform;
        var p = root.InverseTransformPoint(point);
        var area = _builder.Current.FloorArea();

        // Nửa kích thước của món theo hai trục của phòng, tính cả góc xoay
        float yaw = (Quaternion.Inverse(root.rotation) * _rotation).eulerAngles.y / Mathf.Rad2Deg;
        float cos = Mathf.Abs(Mathf.Cos(yaw)), sin = Mathf.Abs(Mathf.Sin(yaw));
        var half = _selected.box.halfExtents;
        float x = half.x * cos + half.z * sin + WallGap, z = half.x * sin + half.z * cos + WallGap;
        if (area.xMin + x < area.xMax - x) p.x = Mathf.Clamp(p.x, area.xMin + x, area.xMax - x);
        if (area.yMin + z < area.yMax - z) p.z = Mathf.Clamp(p.z, area.yMin + z, area.yMax - z);
        return root.TransformPoint(p);
    }

    private bool MarkFloor(RaycastHit hit)
    {
        var floor = _builder.Current.Floor;
        if (floor == null || !hit.collider.transform.IsChildOf(floor.transform)) return false;
        var spot = new OrientedBox { center = hit.point, rotation = Quaternion.identity };
        if (!PlacementValidator.CheckInsideFloor(spot, floor).ok) return false;

        _marker.Show(new Vector3(hit.point.x, _builder.Current.Room.transform.position.y, hit.point.z));
        Say("Đã đánh dấu chỗ này. Mở bảng để đặt đồ hoặc nhờ AI.");
        return true;
    }

    private void Select(PlacedFurniture target)
    {
        _selected = target;
        Say("Đang chọn: " + Label(target));
    }

    private void Deselect()
    {
        _selected = null;
        _holder = null;
        _carrying = false;
        _spinTime = _spinAngle = 0f;
        _box.Hide();
    }

    // ------------------------------------------------------------ Bảng nút
    private void TogglePanel()
    {
        if (_typing) _prompt.Close();
        else if (_panel.IsOpen && _session.Proposal == null) _panel.Close();
        else OpenPanel(Page.Main);
    }

    private void OpenPanel(Page page)
    {
        _page = page;
        _first = 0;
        _bar.Close();
        if (!_panel.IsOpen) _panel.PlaceInFront(Cam.transform, panelDistance);
        _panel.Open();
        Refresh();
    }

    private void Refresh()
    {
        if (!_panel.IsOpen) return;
        var items = new List<VrPanel.Item>();

        if (_session.Proposal != null)
        {
            items.Add(new VrPanel.Item("Chấp nhận", () => Decide(true), DesktopUi.AccentColor));
            items.Add(new VrPanel.Item("Từ chối", () => Decide(false), DesktopUi.DangerColor));
            _panel.Show("Cần dời đồ xung quanh để đổi món", string.Join("\n", _session.Proposal.lines), items, 2);
            return;
        }
        if (_ai.IsBusy)
        {
            items.Add(new VrPanel.Item("Hủy", () => { _ai.Cancel(); Say("Đã hủy yêu cầu AI."); }, DesktopUi.DangerColor));
            _panel.Show("AI đang xử lý...", _message, items, 1);
            return;
        }

        switch (_page)
        {
            case Page.Main: ShowMain(items); break;
            case Page.Ai: ShowAi(items); break;
            case Page.Type: ShowTyping(); break;
            case Page.Settings: ShowSettings(); break;
            case Page.Help: ShowHelp(); break;
            case Page.Rooms:
                ShowList("Chọn loại phòng", _builder.catalog.rooms.Where(r => r != null && r.roomPrefab != null)
                    .Select(r => new VrPanel.Item(r.roomName, () => BuildEmpty(r))).ToList());
                break;
            case Page.Furniture:
                ShowList("Chọn nội thất để thêm", _builder.catalog.furniture.Where(f => f != null && f.furniturePrefab != null)
                    .Select(f => new VrPanel.Item(f.furnitureName, () => Add(f))).ToList());
                break;
            case Page.Saved:
                ShowList("Thiết kế đã lưu", DesignStorage.List().Where(r => r.design != null)
                    .Select(r => new VrPanel.Item(r.design.designName + "  (" + r.design.furniture.Count + " món)", () => Load(r.id))).ToList());
                break;
        }
    }

    private void ShowMain(List<VrPanel.Item> items)
    {
        if (_selected != null)
        {
            items.Add(new VrPanel.Item("Xoay trái", () => RotateSelected(-ControlSettings.Vr.turnStep)));
            items.Add(new VrPanel.Item("Xoay phải", () => RotateSelected(ControlSettings.Vr.turnStep)));
            items.Add(new VrPanel.Item("Đổi mẫu", ReplaceSelected));
            items.Add(new VrPanel.Item("Xóa", RemoveSelected, DesktopUi.DangerColor));
            items.Add(new VrPanel.Item("Nhờ AI sửa", () => OpenPanel(Page.Ai), DesktopUi.AccentColor));
            items.Add(new VrPanel.Item("Bỏ chọn", () => { Deselect(); Refresh(); }));
            _panel.Show("Đang chọn: " + Label(_selected), _message, items, 2);
            return;
        }

        if (HasRoom) items.Add(new VrPanel.Item("Nhờ AI sửa phòng", () => OpenPanel(Page.Ai), DesktopUi.AccentColor));
        else items.Add(new VrPanel.Item("Nhờ AI thiết kế", () => OpenPanel(Page.Ai), DesktopUi.AccentColor));
        if (HasRoom) items.Add(new VrPanel.Item("Thêm đồ", () => OpenPanel(Page.Furniture)));
        items.Add(new VrPanel.Item("Tự thiết kế phòng mới", () => OpenPanel(Page.Rooms)));
        items.Add(new VrPanel.Item("Thiết kế đã lưu", () => OpenPanel(Page.Saved)));
        if (HasRoom) items.Add(new VrPanel.Item(_session.OpenName != null ? "Lưu vào " + _session.OpenName : "Lưu", () => Say(_session.Save())));
        if (HasRoom && _session.OpenName != null) items.Add(new VrPanel.Item("Lưu bản mới", () => Say(_session.SaveNew())));
        if (_session.CanUndo) items.Add(new VrPanel.Item("Hoàn tác", () => { Deselect(); Say(_session.Undo()); }));
        items.Add(new VrPanel.Item("Cài đặt", () => OpenPanel(Page.Settings)));
        items.Add(new VrPanel.Item("Hướng dẫn", () => OpenPanel(Page.Help)));
        if (HasRoom) items.Add(new VrPanel.Item("Ẩn bảng", _panel.Close));
        _panel.Show("Virtual Furniture", _message, items, 2);
    }

    // Câu có sẵn theo thứ người dùng đang chỉ vào, hoặc tự gõ
    private void ShowAi(List<VrPanel.Item> items)
    {
        string[] texts;
        if (!HasRoom)
            texts = new[] { "Phòng ngủ có giường, tủ, bàn và ghế", "Phòng ngủ chỉ cần giường và tủ", "Phòng ngủ kiểu cổ điển", "Tạo một căn phòng trống" };
        else if (_selected != null)
            texts = _marker.HasPoint
                ? new[] { "Dời cái này ra đây", "Đổi cái này sang mẫu khác", "Đặt cái ghế cạnh cái này" }
                : new[] { "Dời cái này ra góc phòng", "Đổi cái này sang mẫu khác", "Đặt cái ghế cạnh cái này" };
        else
            texts = _marker.HasPoint
                ? new[] { "Đặt cái ghế ở đây", "Đặt cái tủ ở đây", "Thêm một bộ bàn ghế ở đây" }
                : new[] { "Thêm một bộ bàn ghế ở góc phòng", "Đổi giường sang kiểu cổ điển", "Xóa hết ghế" };

        items.Add(new VrPanel.Item(HasRoom ? "Tự gõ câu sửa phòng" : "Tự gõ mô tả căn phòng", () => StartTyping(!HasRoom), DesktopUi.AccentColor));
        foreach (var text in texts) items.Add(new VrPanel.Item(text, () => Ask(text)));
        if (HasRoom) items.Add(new VrPanel.Item("Tự gõ mô tả để dựng phòng mới", () => StartTyping(true)));
        items.Add(new VrPanel.Item("Quay lại", () => OpenPanel(Page.Main)));
        _panel.Show("Chọn yêu cầu gửi cho AI", _message, items, 1);
    }

    // ------------------------------------------------------------ Gõ câu cho AI
    private void StartTyping(bool newRoom)
    {
        _typeNewRoom = newRoom;
        _typing = true;
        _typeDelay = 0;
        _typed = "";
        OpenPanel(Page.Type);
    }

    private void UpdateTyping(Vector3 look)
    {
        if (!_prompt.IsOpen)
        {
            // Chờ thả cò rồi mới nhận chữ, để phím T vừa bấm không lọt vào câu và nút không bị kẹt
            foreach (var hand in _hands) hand.Read(look);
            _typeDelay = _hands.Any(h => h.TriggerHeld) ? 0 : _typeDelay + 1;
            if (_typeDelay < 3) return;
            VrHand.EnableSimulator(false);
            _prompt.Open(_typeNewRoom ? "vr-new" : "vr-edit", _ai.LastFailed ? _lastText : "");
            _typed = _prompt.Text;
            Refresh();
            return;
        }

        string text = _prompt.HandleKeys();
        if (!_prompt.IsOpen)
        {
            _typing = false;
            VrHand.EnableSimulator(true);
            if (string.IsNullOrWhiteSpace(text)) { OpenPanel(Page.Ai); return; }
            _lastText = text;
            if (_typeNewRoom) AskNewRoom(text);
            else Ask(text);
            return;
        }
        if (_prompt.Text == _typed) return;
        _typed = _prompt.Text;
        Refresh();
    }

    private void ShowTyping()
    {
        string title = _typeNewRoom ? "Bạn muốn căn phòng như thế nào?"
                     : !string.IsNullOrEmpty(_ai.PendingQuestion) ? "AI hỏi: " + _ai.PendingQuestion
                     : _selected != null ? "Bạn muốn sửa gì? (đang chọn: " + Label(_selected) + ")" : "Bạn muốn sửa gì trong phòng này?";
        var rows = new List<VrPanel.Item[]>();
        if (VrHand.IsSimulated)
        {
            rows.Add(new[] { VrPanel.Item.Label("Gõ bằng bàn phím.   Enter: gửi   |   Esc: đóng   |   Ctrl + V: dán") });
        }
        else
        {
            // Đeo kính thì bấm từng chữ bằng tia chỉ. AI hiểu được tiếng Việt không dấu.
            foreach (var line in new[] { "1234567890", "qwertyuiop", "asdfghjkl,", "zxcvbnm." })
                rows.Add(line.Select(c => new VrPanel.Item(c.ToString(), () => _prompt.Type(c.ToString()))).ToArray());
            rows.Add(new[]
            {
                new VrPanel.Item("Đóng", _prompt.Close),
                new VrPanel.Item("Dấu cách", () => _prompt.Type(" ")) { weight = 2f },
                new VrPanel.Item("Xóa chữ", _prompt.Backspace),
                new VrPanel.Item("Gửi", _prompt.Submit, DesktopUi.AccentColor)
            });
        }
        _panel.ShowRows(title, _typed + "|", rows, 80f);
    }

    // ------------------------------------------------------------ Cài đặt, hướng dẫn
    private void ShowSettings()
    {
        var settings = ControlSettings.Vr;
        var rows = new List<VrPanel.Item[]>
        {
            new[]
            {
                VrPanel.Item.Label("Điều khiển bằng", 2f),
                new VrPanel.Item("Tay cầm VR", () => { }, DesktopUi.AccentColor) { weight = 1.5f },
                new VrPanel.Item("Bàn phím, chuột", SwitchToDesktop) { weight = 1.5f }
            }
        };
        foreach (var row in settings.Rows())
        {
            var r = row;
            rows.Add(new[]
            {
                VrPanel.Item.Label(r.label, 2.8f),
                new VrPanel.Item("-", () => ChangeSetting(r, -1)) { weight = 0.5f },
                VrPanel.Item.Label(r.Text, 1.2f),
                new VrPanel.Item("+", () => ChangeSetting(r, 1)) { weight = 0.5f }
            });
        }
        rows.Add(new[]
        {
            VrPanel.Item.Label("Thanh menu phía trên", 3f),
            new VrPanel.Item(settings.showBar ? "Đang bật" : "Đang tắt", () =>
            {
                settings.showBar = !settings.showBar;
                settings.Save();
                Refresh();
            }, settings.showBar ? DesktopUi.AccentColor : DesktopUi.ButtonColor) { weight = 2f }
        });
        rows.Add(new[]
        {
            new VrPanel.Item("Về mặc định", () => { settings.Reset(); VrHand.ApplySettings(settings); Refresh(); }),
            new VrPanel.Item("Hướng dẫn", () => OpenPanel(Page.Help)),
            new VrPanel.Item("Quay lại", () => OpenPanel(Page.Main))
        });
        _panel.ShowRows("Cài đặt điều khiển", "", rows, 74f);
    }

    private void ChangeSetting(ControlSettings.Row row, int direction)
    {
        ControlSettings.Vr.Change(row, direction);
        VrHand.ApplySettings(ControlSettings.Vr);
        Refresh();
    }

    private void SwitchToDesktop()
    {
        string error = AppMode.Switch(false, _session);
        if (error != null) { _panel.Close(); Say(error); }
    }

    private void ShowHelp()
    {
        var help = HelpContent.Vr;
        var rows = new List<VrPanel.Item[]> { HelpRow("Việc cần làm", "Trên tay cầm", "Phím trên máy tính") };
        for (int i = 0; i < help.GetLength(0); i++) rows.Add(HelpRow(help[i, 0], help[i, 1], help[i, 2]));
        rows.Add(new[] { new VrPanel.Item("Quay lại", () => OpenPanel(Page.Main)) });
        _panel.ShowRows("Hướng dẫn", "", rows, 60f);
    }

    private static VrPanel.Item[] HelpRow(string task, string button, string key)
    {
        return new[] { VrPanel.Item.Label(task), VrPanel.Item.Label(button), VrPanel.Item.Label(key) };
    }

    // ------------------------------------------------------------ Thanh menu nhanh
    private void BuildBar()
    {
        _bar.Open();
        _bar.ShowRows(null, "", new List<VrPanel.Item[]>
        {
            new[]
            {
                new VrPanel.Item("Bảng", () => OpenPanel(Page.Main)),
                new VrPanel.Item("Thêm đồ", () => OpenPanel(Page.Furniture)),
                new VrPanel.Item("Nhờ AI", () => OpenPanel(Page.Ai), DesktopUi.AccentColor),
                new VrPanel.Item("Lưu", () => Say(_session.Save())),
                new VrPanel.Item("Hoàn tác", () => { Deselect(); Say(_session.Undo()); }),
                new VrPanel.Item("Cài đặt", () => OpenPanel(Page.Settings)),
                new VrPanel.Item("Hướng dẫn", () => OpenPanel(Page.Help))
            }
        }, 100f);
        _bar.Close();
    }

    // Thanh đứng yên để dễ bấm, chỉ dời theo khi người dùng quay đi hoặc đi xa
    private void UpdateBar()
    {
        bool show = ControlSettings.Vr.showBar && HasRoom && !_panel.IsOpen && !IsHolding && !_ai.IsBusy && _session.Proposal == null;
        if (!show) { _bar.Close(); return; }

        var head = Cam.transform;
        var toBar = _bar.transform.position - head.position;
        var forward = head.forward;
        toBar.y = forward.y = 0f;
        bool lost = !_bar.IsOpen || toBar.magnitude < BarDistance * 0.5f || toBar.magnitude > BarDistance * 1.5f
                    || Vector3.Dot(toBar.normalized, forward.normalized) < 0.75f; // lệch quá khoảng 40 độ
        if (lost) _bar.PlaceInFront(head, BarDistance, BarLift);
        _bar.Open();
    }

    private void ShowList(string title, List<VrPanel.Item> all)
    {
        var items = all.Skip(_first).Take(PageSize).ToList();
        if (_first > 0) items.Add(new VrPanel.Item("Trang trước", () => { _first -= PageSize; Refresh(); }));
        if (_first + PageSize < all.Count) items.Add(new VrPanel.Item("Trang sau", () => { _first += PageSize; Refresh(); }));
        items.Add(new VrPanel.Item("Quay lại", () => OpenPanel(Page.Main)));
        _panel.Show(title, all.Count == 0 ? "Chưa có mục nào." : "", items, 2);
    }

    // ------------------------------------------------------------ Lệnh của các nút
    private void Ask(string text)
    {
        if (!HasRoom) { AskNewRoom(text); return; }
        var context = new EditContext
        {
            selected = _selected,
            viewer = Cam.transform,
            mark = _marker.HasPoint ? _marker.Point : (Vector3?)null,
            markUsed = _marker.Hide
        };
        _panel.Close();
        _ai.SubmitEdit(text, context, Say);
    }

    private void AskNewRoom(string text)
    {
        _panel.Close();
        _ai.Submit(text, Say);
    }

    private void BuildEmpty(RoomTemplateData room)
    {
        _panel.Close();
        var before = _session.Snapshot();
        var report = _builder.BuildEmpty(room);
        if (!report.HasError) _session.Remember(before);
        Say(report.HasError ? report.error : "Phòng trống đã sẵn sàng. Mở bảng rồi chọn Thêm đồ.");
    }

    private void Load(string id)
    {
        _panel.Close();
        Say(_session.Load(id));
    }

    // Đặt luôn vào điểm đánh dấu nếu vừa. Không thì món đi theo tia chỉ để người dùng tự đặt.
    private void Add(FurnitureData data)
    {
        Deselect();
        float yaw = Mathf.Round((Cam.transform.eulerAngles.y + 180f) / 90f) * 90f;
        var rotation = Quaternion.Euler(0f, yaw, 0f);
        BeginCarry(data, _marker.HasPoint ? _marker.Point : _builder.Current.Room.transform.position, rotation);
        if (!_marker.HasPoint) return;

        if (!_state.ok) { Say("Chỗ đánh dấu không vừa, hãy chỉ tới chỗ khác. " + _state.reason); return; }
        _marker.Hide();
        _carrying = false;
        _holder = null;
        _session.Remember(_before);
        Say("Đã đặt: " + Label(_selected));
    }

    private void RotateSelected(float angle)
    {
        var before = _session.Snapshot();
        var v = Placer.TryMove(_selected, _selected.FloorPosition, Quaternion.Euler(0f, angle, 0f) * _selected.box.rotation);
        if (v.ok) _session.Remember(before);
        Say(v.ok ? "Đã xoay: " + Label(_selected) : "Không xoay được: " + v.reason);
    }

    private void RemoveSelected()
    {
        string label = Label(_selected);
        var before = _session.Snapshot();
        if (!Placer.Remove(_selected)) return;
        _session.Remember(before);
        Deselect();
        Say("Đã xóa: " + label);
    }

    // Thử lần lượt các món cùng loại. Không món nào vừa thì đề xuất dời đồ xung quanh.
    private void ReplaceSelected()
    {
        var options = Placer.AlternativesOf(_selected);
        if (options.Count == 0) { Say("Catalog không có món khác cùng loại."); return; }

        var before = _session.Snapshot();
        foreach (var data in options)
        {
            string old = Label(_selected);
            PlacedFurniture replaced;
            if (!Placer.Replace(_selected, data, out replaced).ok) continue;
            _session.Remember(before);
            _selected = replaced;
            Say("Đã thay: " + old + " -> " + data.furnitureName);
            return;
        }

        string reason;
        var proposal = new ChangeProposal();
        if (proposal.TryReplace(_selected, options, _builder.Current, Placer, out reason))
        {
            _session.Propose(proposal, before, before, false);
            Say("Cần dời đồ xung quanh để đổi món.");
        }
        else Say("Không thay được, giữ món cũ. " + reason);
    }

    private void Decide(bool accepted)
    {
        string result = _session.Decide(accepted);
        _panel.Close();
        Say(result);
    }

    // ------------------------------------------------------------ Hiển thị
    private void DrawBox()
    {
        if (_selected == null) { _box.Hide(); return; }
        _box.Show(_selected.box, !IsHolding ? SelectedColor : _state.ok ? ValidColor : InvalidColor);
    }

    // Dòng chữ trước mặt khi bảng đang ẩn: thông báo mới nhất và lời nhắc nút bấm
    private void DrawTip()
    {
        _tip.gameObject.SetActive(!_panel.IsOpen);
        if (_panel.IsOpen) return;

        bool fresh = IsHolding || _ai.IsBusy || Time.time < _tipUntil;
        string text = IsHolding && !_state.ok ? _state.reason : fresh ? _message : "";
        text += "\n" + Hint();

        var head = Cam.transform;
        _tip.text = string.Join("\n", VrPanel.Wrap(text, 0.045f, 1.3f));
        _tip.transform.position = head.position + head.forward * 1.5f - head.up * 0.5f;
        _tip.transform.rotation = head.rotation;
    }

    private string Hint()
    {
        string trigger = VrHand.IsSimulated ? "T" : "Cò", grip = VrHand.IsSimulated ? "G" : "Nút cầm",
               menu = VrHand.IsSimulated ? "Phím 1" : "Nút A";
        if (_carrying) return trigger + ": đặt   |   " + grip + ": xoay   |   " + menu + ": hủy";
        if (IsHolding) return "Thả " + grip + ": đặt   |   " + trigger + ": xoay";
        return menu + ": mở bảng   |   " + trigger + ": chọn   |   Giữ " + grip + ": cầm và dời";
    }

    // Nút A hoặc X trên tay cầm. Tự so với khung hình trước vì bộ giả lập ghi trạng thái nút theo cách riêng.
    private bool MenuPressed()
    {
        bool down = VrHand.IsMenuDown();
        bool pressed = down && !_menuDown;
        _menuDown = down;
        return pressed;
    }

    private void Say(string text)
    {
        foreach (var hint in KeyHints) text = text.Replace(hint, "");
        _message = text;
        _tipUntil = Time.time + TipSeconds;
        Debug.Log("[VR] " + text);
        Refresh();
    }

    private static string Label(PlacedFurniture pf) { return pf.data.furnitureName; }
}
