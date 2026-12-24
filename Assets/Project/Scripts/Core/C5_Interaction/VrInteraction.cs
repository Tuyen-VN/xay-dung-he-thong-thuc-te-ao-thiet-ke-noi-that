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
//   Giữ nút cầm khi chỉ vào thanh, bảng : kéo lên xuống, độ cao được nhớ lại
//   Đang chọn món                       : bảng nút của món hiện ngay trên hoặc trước món đó
//   Món mới lấy từ bảng đi theo tia chỉ : cò để đặt, nút cầm để xoay, nút A để hủy
// Dùng chung FurniturePlacer, DesignSession, AiDesignController với bản máy tính, không có luật riêng.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class VrInteraction : MonoBehaviour
{
    private enum Page { Home, Main, Ai, Type, Rooms, Furniture, Saved, Color, Ask, Settings, Help }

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
    private const float BodyRadius = 0.15f; // mét, khoảng cách từ đầu tới đồ đạc
    private const float BarDistance = 1.6f; // mét
    private const float ColorTurn = 28f;    // độ, vòng màu lệch sang phải để vẫn thấy món đang tô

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
    private VrPanel _bar;     // thanh công cụ, cùng các nút với bản máy tính
    private VrPanel _itemBar; // các nút của món đang chọn, nằm cạnh món đó
    private string _barState;
    private PlacedFurniture _barItem;     // món mà _itemBar đang đứng cạnh
    private Vector3 _barItemAt, _barHead; // chỗ của món và của người dùng lúc đặt _itemBar

    private VrPanel _dragged; // thanh hoặc bảng đang được kéo lên xuống
    private VrHand _dragHand;
    private float _dragOffset;
    private DesktopPromptPanel _prompt; // ô chữ dùng chung với bản máy tính
    private TextMesh _tip;
    private float _tipUntil;
    private List<VrHand> _hands;

    private Page _page = Page.Main;
    private int _group;           // nhóm nội thất đang xem: tất cả, giường, bàn...
    private ColorPicker _picker;  // khác null khi đang mở vòng màu
    private float _stickWait, _scroll;
    private bool _virtualKeys;    // bộ giả lập: true là bấm bàn phím ảo, false là gõ bàn phím thật

    // Câu hỏi trước khi làm mất thay đổi
    private class Question
    {
        public string title, text, yes, no;
        public Action onYes, onNo, onStay;
    }
    private Question _ask;
    private bool _aiNew;           // trang AI đang mở để dựng phòng mới, không phải sửa phòng
    private string _confirmDelete; // bản lưu đang chờ bấm Xóa lần hai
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
    private Vector3? _lastHead; // chỗ đứng ở khung hình trước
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
        _bar = VrPanel.Create(1320f);
        _itemBar = VrPanel.Create(900f);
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
        if (!_started && Time.timeSinceLevelLoad > StartDelay) { _started = true; if (!HasRoom) OpenPanel(Page.Home); }

        // Việc của AI chạy nền: vừa bắt đầu hoặc vừa xong thì vẽ lại bảng
        if (_ai.IsBusy != _wasBusy) { _wasBusy = _ai.IsBusy; Refresh(); }
        if (_session.Proposal != null && !_panel.IsOpen) OpenPanel(Page.Main);

        var look = LookPoint();
        if (_typing)
        {
            UpdateTyping(look);
            // Bàn phím thật đang gõ chữ nên bộ giả lập phải tắt, hoặc còn chờ thả cò
            if (!_typing || !_prompt.IsOpen || (VrHand.IsSimulated && !_virtualKeys))
            {
                foreach (var hand in _hands) hand.Hide();
                return;
            }
        }

        bool menu = MenuPressed();
        if (menu && _holder == null) TogglePanel();
        else if (menu && _carrying) CancelCarry();

        UpdateColors();
        UpdateBar();
        UpdateItemBar();
        int hover = -1, barHover = -1, itemHover = -1;
        foreach (var hand in _hands)
        {
            hand.Read(look);
            if (!hand.IsActive && hand != _holder)
            {
                hand.Draw(0f, Color.white);
                if (hand == _dragHand) _dragged = null; // tay cầm mất kết nối giữa chừng
                continue;
            }
            if (_dragged != null)
            {
                if (hand == _dragHand) UpdateDrag(hand);
                else hand.Draw(0f, Color.white);
            }
            else if (hand == _holder && _carrying) UpdateCarrying(hand);
            else if (hand == _holder) UpdateHolding(hand);
            else UpdatePointing(hand, ref hover, ref barHover, ref itemHover);
        }
        _panel.Hover(hover);
        _bar.Hover(barHover);
        _itemBar.Hover(itemHover);
        DrawBox();
        DrawTip();
    }

    // Đi vào tường hoặc đồ đạc thì đẩy cả người dùng trở ra, đi chéo thì trượt dọc theo mép.
    // Đeo kính thật thì chỉ chặn món cao ngang đầu, để vẫn cúi người nhìn được mặt bàn, mặt giường.
    private void LateUpdate()
    {
        if (Cam == null || !HasRoom) { _lastHead = null; return; }
        var head = Cam.transform;
        float minTop = VrHand.IsSimulated ? float.MinValue : head.position.y - 0.2f;
        // Vừa được đưa sang chỗ khác (dựng phòng mới) thì tính lại từ chỗ mới
        if (_lastHead.HasValue && (head.position - _lastHead.Value).magnitude > 0.5f) _lastHead = null;
        var next = _builder.Current.Step(_lastHead ?? head.position, head.position, WallMargin, BodyRadius, IsHolding ? _selected : null, minTop);
        var push = next - head.position;
        push.y = 0f;
        if (push.magnitude > 0.0001f) head.root.position += push;
        _lastHead = head.position;
    }

    private void UpdatePointing(VrHand hand, ref int hover, ref int barHover, ref int itemHover)
    {
        float distance;
        int button;
        if (_panel.Hit(hand.Origin, hand.Direction, out distance, out button))
        {
            hand.Draw(distance, DesktopUi.AccentColor);
            if (button >= 0) hover = button;
            if (hand.GripPressed) StartDrag(hand, _panel, distance);
            else if (hand.TriggerPressed) { _lastHand = hand; _panel.Press(button); }
            return;
        }
        if (_itemBar.Hit(hand.Origin, hand.Direction, out distance, out button))
        {
            hand.Draw(distance, DesktopUi.AccentColor);
            if (button >= 0) itemHover = button;
            if (hand.TriggerPressed) { _lastHand = hand; _itemBar.Press(button); }
            return;
        }
        if (_bar.Hit(hand.Origin, hand.Direction, out distance, out button))
        {
            hand.Draw(distance, DesktopUi.AccentColor);
            if (button >= 0) barHover = button;
            if (hand.GripPressed) StartDrag(hand, _bar, distance);
            else if (hand.TriggerPressed) { _lastHand = hand; _bar.Press(button); }
            return;
        }

        RaycastHit hit;
        bool found = Physics.Raycast(hand.Origin, hand.Direction, out hit, maxDistance);
        var target = found ? hit.collider.GetComponentInParent<PlacedFurniture>() : null;
        hand.Draw(found ? hit.distance : 0f, target != null ? SelectedColor : Color.white);

        // Đang chờ AI hoặc chờ trả lời đề xuất thì chưa cho sửa phòng
        bool canEdit = HasRoom && !_ai.IsBusy && _session.Proposal == null && _holder == null && _picker == null && _ask == null;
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
        Vector3 onPlane;
        if (_dragged != null && _dragged.PlanePoint(head.position, head.forward, out onPlane)) return onPlane;
        if (_holder == null && (_itemBar.Hit(head.position, head.forward, out distance, out button)
                                || _panel.Hit(head.position, head.forward, out distance, out button)
                                || _bar.Hit(head.position, head.forward, out distance, out button)))
            return head.position + head.forward * distance;
        RaycastHit hit;
        return head.position + head.forward * (Physics.Raycast(head.position, head.forward, out hit, maxDistance) ? hit.distance : 5f);
    }

    // ------------------------------------------------------------ Kéo thanh công cụ và bảng lên xuống
    private void StartDrag(VrHand hand, VrPanel panel, float distance)
    {
        _dragged = panel;
        _dragHand = hand;
        _dragOffset = panel.transform.position.y - (hand.Origin + hand.Direction * distance).y;
    }

    private void UpdateDrag(VrHand hand)
    {
        float eye = Cam.transform.position.y;
        Vector3 p;
        if (_dragged.PlanePoint(hand.Origin, hand.Direction, out p))
            _dragged.SetHeight(eye + Mathf.Clamp(p.y + _dragOffset - eye, ControlSettings.MinLift, ControlSettings.MaxLift));
        hand.Draw((p - hand.Origin).magnitude, ValidColor);
        if (!hand.GripReleased) return;

        float lift = _dragged.transform.position.y - eye;
        if (_dragged == _bar) ControlSettings.Vr.barLift = lift;
        else ControlSettings.Vr.panelLift = lift;
        ControlSettings.Vr.Save();
        _dragged = null;
        Say("Đã giữ độ cao này. Muốn đổi thì kéo lại.");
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
        ClosePicker();
        _box.Hide();
    }

    // ------------------------------------------------------------ Bảng nút
    private void TogglePanel()
    {
        if (_typing) _prompt.Close();
        else if (_ask != null) Answer(_ask.onStay);
        else if (_picker != null) ExitColors();
        else if (_panel.IsOpen && _session.Proposal == null) _panel.Close();
        else OpenPanel(HasRoom ? Page.Main : Page.Home);
    }

    private void OpenAi(bool newRoom)
    {
        _aiNew = newRoom || !HasRoom;
        OpenPanel(Page.Ai);
    }

    private void OpenPanel(Page page)
    {
        if (page == Page.Main && !HasRoom) page = Page.Home;
        _page = page;
        _first = 0;
        _confirmDelete = null;
        _bar.Close();
        _itemBar.Close();
        if (!_panel.IsOpen) _panel.PlaceInFront(Cam.transform, panelDistance, ControlSettings.Vr.panelLift, page == Page.Color ? ColorTurn : 0f);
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
            case Page.Home: ShowHome(); break;
            case Page.Main: ShowMain(); break;
            case Page.Ai: ShowAi(items); break;
            case Page.Type: ShowTyping(); break;
            case Page.Color: ShowColors(); break;
            case Page.Settings: ShowSettings(); break;
            case Page.Help: ShowHelp(); break;
            case Page.Rooms:
                ShowList("Chọn loại phòng", _builder.catalog.rooms.Where(r => r != null && r.roomPrefab != null)
                    .Select(r => new VrPanel.Item(r.roomName, () => LeaveRoom("sang phòng mới", () => BuildEmpty(r)))).ToList());
                break;
            case Page.Furniture: ShowFurniture(); break;
            case Page.Ask: ShowQuestion(); break;
            case Page.Saved: ShowSaved(); break;
        }
    }

    private static readonly Action Nothing = () => { };

    // Nút chưa dùng được: mờ đi và không làm gì, giống bản máy tính
    private static VrPanel.Item Button(string text, bool enabled, Action action, Color? color = null)
    {
        var c = color ?? DesktopUi.ButtonColor;
        return enabled ? new VrPanel.Item(text, action, c)
                       : new VrPanel.Item(text, Nothing, Color.Lerp(c, DesktopUi.PanelColor, 0.65f));
    }

    // Cùng ba lựa chọn với trang chủ của bản máy tính
    private void ShowHome()
    {
        var rows = new List<VrPanel.Item[]>
        {
            new[] { Button("Nhờ AI thiết kế", true, () => OpenAi(true), DesktopUi.AccentColor) },
            new[] { Button("Tự thiết kế", true, () => OpenPanel(Page.Rooms)), Button("Thiết kế đã lưu", true, () => OpenPanel(Page.Saved)) },
            new[] { Button(OtherLanguage, true, SwitchLanguage), Button("Hướng dẫn", true, () => OpenPanel(Page.Help)), Button("Cài đặt", true, () => OpenPanel(Page.Settings)), Button("Thoát", true, Quit) }
        };
        if (HasRoom) rows.Add(new[] { Button("Quay lại phòng", true, _panel.Close) });
        _panel.ShowRows("Virtual Furniture", _message != "" ? _message : "Thiết kế và bố trí nội thất theo yêu cầu của bạn", rows, 96f);
    }

    private static string OtherLanguage { get { return Lang.IsEnglish ? "Tiếng Việt" : "English"; } }

    private void SwitchLanguage()
    {
        Lang.Set(!Lang.IsEnglish);
        _barState = null; // vẽ lại thanh công cụ
        Refresh();
    }

    private void Quit()
    {
        if (Application.isEditor) Say("Nút Thoát chỉ có tác dụng trong bản đã đóng gói. Trong Unity hãy bấm lại nút Play.");
        else LeaveRoom("thoát", Application.Quit);
    }

    // Các nút của thanh công cụ, cùng tên và cùng thứ tự với bản máy tính
    private List<VrPanel.Item> Tools()
    {
        return new List<VrPanel.Item>
        {
            Button("Trang chủ", true, () => OpenPanel(Page.Home)),
            Button("AI sửa phòng", true, () => OpenAi(false), DesktopUi.AccentColor),
            Button("Thêm đồ", true, () => OpenPanel(Page.Furniture)),
            Button("Lưu", true, () => Say(_session.Save())),
            Button("Lưu bản mới", true, () => Say(_session.SaveNew())),
            Button("Bản đã lưu", true, () => OpenPanel(Page.Saved)),
            Button("Hoàn tác", _session.CanUndo, () => { Deselect(); Say(_session.Undo()); }),
            Button("Cài đặt", true, () => OpenPanel(Page.Settings)),
            Button("Hướng dẫn", true, () => OpenPanel(Page.Help))
        };
    }

    private string RoomName { get { return _session.OpenName ?? "Phòng chưa lưu"; } }

    private void ShowMain()
    {
        var items = Tools();
        items.Add(Button("Ẩn bảng", true, _panel.Close));
        _panel.Show(RoomName, _message, items, 3);
    }

    // Các nút của món đang chọn, giống ô ở cạnh dưới của bản máy tính
    private void ShowItemBar()
    {
        _itemBar.ShowRows(Label(_selected), "", new List<VrPanel.Item[]>
        {
            new[] { Button("Xoay trái", true, () => RotateSelected(-ControlSettings.Vr.turnStep)), Button("Xoay phải", true, () => RotateSelected(ControlSettings.Vr.turnStep)),
                    Button("Đổi mẫu", true, () => ReplaceSelected(SizeWish.Any)) },
            new[] { Button("Lớn hơn", true, () => ReplaceSelected(SizeWish.Bigger)), Button("Nhỏ hơn", true, () => ReplaceSelected(SizeWish.Smaller)),
                    Button("Đổi màu", true, OpenColors) },
            new[] { Button("AI sửa", true, () => OpenAi(false), DesktopUi.AccentColor), Button("Xóa", true, RemoveSelected, DesktopUi.DangerColor),
                    Button("Bỏ chọn", true, Deselect) }
        }, 84f);
    }

    // Món thấp như giường, bàn: bảng nằm ngay trên món. Món cao như tủ: bảng nằm trước món, ngang tầm mắt.
    // Bảng luôn ở gần người dùng, trên đường nhìn tới món, nên món ở xa vẫn đọc được chữ.
    private void UpdateItemBar()
    {
        bool show = _selected != null && !_panel.IsOpen && !IsHolding && !_ai.IsBusy && _session.Proposal == null && !_typing;
        if (!show) { _itemBar.Close(); _barItem = null; return; }

        var head = Cam.transform.position;
        var at = _selected.box.center;
        if (_itemBar.IsOpen && _barItem == _selected && (at - _barItemAt).magnitude < 0.01f && (head - _barHead).magnitude < 0.7f) return;

        ShowItemBar();
        _barItem = _selected;
        _barItemAt = at;
        _barHead = head;

        const float Near = 0.8f, Far = 1.8f, LowGap = 0.05f, Space = 0.05f; // mét
        float half = _itemBar.Height * 0.5f, top = at.y + _selected.box.halfExtents.y;
        bool low = top < head.y - LowGap;

        var line = new Vector3(at.x, low ? top : head.y - 0.1f, at.z) - head;
        float distance = line.magnitude;
        if (!low) distance -= Mathf.Max(_selected.box.halfExtents.x, _selected.box.halfExtents.z) + 0.1f;
        var position = head + line.normalized * Mathf.Clamp(distance, Near, Far);
        if (low) position.y += half + Space;
        position.y = Mathf.Clamp(position.y, head.y - 0.7f, head.y + 0.3f);

        line.y = 0f;
        _itemBar.PlaceAt(position, line.magnitude > 0.05f ? line : Cam.transform.forward);
        _itemBar.Open();
    }

    // Câu có sẵn theo thứ người dùng đang chỉ vào, hoặc tự gõ
    private void ShowAi(List<VrPanel.Item> items)
    {
        var texts = _aiNew ? AiSuggestions.ForNewRoom(_builder.catalog)
                           : AiSuggestions.ForEdit(_builder.Current, _selected, _marker.HasPoint);

        items.Add(new VrPanel.Item(_aiNew ? "Tự gõ mô tả căn phòng" : "Tự gõ câu sửa phòng", () => { if (_aiNew) LeaveRoom("dựng phòng mới", () => StartTyping(true)); else StartTyping(false); }, DesktopUi.AccentColor));
        foreach (var text in texts) items.Add(new VrPanel.Item(text, () => Ask(text)));
        items.Add(new VrPanel.Item("Quay lại", () => OpenPanel(_aiNew ? Page.Home : Page.Main)));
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
            VrHand.EnableSimulator(_virtualKeys);
            _prompt.Open(_typeNewRoom ? "vr-new" : "vr-edit", _ai.LastFailed ? _lastText : "");
            _typed = _prompt.Text;
            Refresh();
            return;
        }

        // F2: đổi qua lại giữa bàn phím ảo và bàn phím thật
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (VrHand.IsSimulated && kb != null && kb.f2Key.wasPressedThisFrame) UseVirtualKeys(!_virtualKeys);

        // Đeo kính thật: vừa bấm bàn phím ảo, vừa nhờ người khác gõ bàn phím thật đều được
        string text = _prompt.HandleKeys(!(VrHand.IsSimulated && _virtualKeys));
        if (!_prompt.IsOpen)
        {
            _typing = false;
            VrHand.EnableSimulator(true);
            if (string.IsNullOrWhiteSpace(text)) { OpenAi(_typeNewRoom); return; }
            _lastText = text;
            Send(text, _typeNewRoom);
            return;
        }
        if (_prompt.Text == _typed) return;
        _typed = _prompt.Text;
        Refresh();
    }

    private void UseVirtualKeys(bool on)
    {
        _virtualKeys = on;
        VrHand.EnableSimulator(on);
        Refresh();
    }

    private void ShowTyping()
    {
        string title = _typeNewRoom ? "Bạn muốn căn phòng như thế nào?"
                     : !string.IsNullOrEmpty(_ai.PendingQuestion) ? "AI hỏi: " + _ai.PendingQuestion
                     : _selected != null ? "Bạn muốn sửa gì? (đang chọn: " + Label(_selected) + ")" : "Bạn muốn sửa gì trong phòng này?";
        var rows = new List<VrPanel.Item[]>();
        if (VrHand.IsSimulated && !_virtualKeys)
        {
            rows.Add(new[] { VrPanel.Item.Label("Đang gõ bằng bàn phím thật.   Enter: gửi   |   Esc: đóng") });
            rows.Add(new[] { VrPanel.Item.Label("F2: chuyển sang bàn phím ảo, bấm từng chữ bằng tia chỉ") });
        }
        else
        {
            // Bấm từng chữ bằng tia chỉ. AI hiểu được tiếng Việt không dấu.
            foreach (var line in new[] { "1234567890", "qwertyuiop", "asdfghjkl,", "zxcvbnm." })
                rows.Add(line.Select(c => new VrPanel.Item(c.ToString(), () => _prompt.Type(c.ToString()))).ToArray());
            rows.Add(new[]
            {
                new VrPanel.Item("Đóng", _prompt.Close),
                new VrPanel.Item("Dấu cách", () => _prompt.Type(" ")) { weight = 2f },
                new VrPanel.Item("Xóa chữ", _prompt.Backspace),
                new VrPanel.Item("Gửi", _prompt.Submit, DesktopUi.AccentColor)
            });
            if (VrHand.IsSimulated) rows.Add(new[] { new VrPanel.Item("Dùng bàn phím thật (F2)", () => UseVirtualKeys(false)) });
            else rows.Add(new[] { VrPanel.Item.Label("Người khác có thể gõ hộ bằng bàn phím thật, Enter để gửi.") });
        }
        _panel.ShowRows(title, Lang.Raw(_typed + "|"), rows, 80f);
    }

    // ------------------------------------------------------------ Vòng màu
    private void OpenColors()
    {
        var picker = new ColorPicker(_selected, _session.Snapshot());
        if (!picker.CanPaint) { _panel.Close(); Say("Mẫu này không đổi màu được."); return; }
        _picker = picker;
        VrHand.EnableTurning(false);
        OpenPanel(Page.Color);
    }

    private void ClosePicker()
    {
        if (_picker == null) return;
        _picker = null;
        VrHand.EnableTurning(true);
    }

    // Gạt cần phải, hoặc lăn chuột khi dùng bộ giả lập. Giữ cần thì đổi liên tục.
    private void UpdateColors()
    {
        if (_picker == null || _page != Page.Color) return;

        int step = 0;
        float x = VrHand.StickX();
        _stickWait -= Time.deltaTime;
        if (Mathf.Abs(x) < 0.5f) _stickWait = 0f;
        else if (_stickWait <= 0f) { step = x > 0f ? 1 : -1; _stickWait = 0.3f; }

        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (VrHand.IsSimulated && mouse != null)
        {
            _scroll += Mathf.Clamp(mouse.scroll.ReadValue().y, -1f, 1f);
            if (Mathf.Abs(_scroll) >= 1f) { step = _scroll > 0f ? -1 : 1; _scroll = 0f; }
        }
        if (step == 0) return;
        _picker.Step(step);
        Refresh();
    }

    private void ShowColors()
    {
        if (_picker == null) { OpenPanel(Page.Main); return; }

        var side = new List<VrPanel.Item>();
        if (_picker.parts.Count > 1)
            for (int i = FurniturePainter.WholeItem; i < _picker.parts.Count && i < 7; i++)
            {
                int part = i;
                side.Add(new VrPanel.Item(i < 0 ? "Cả món" : _picker.parts[i], () => { _picker.SetPart(part); Refresh(); },
                                          _picker.Part == i ? DesktopUi.AccentColor : DesktopUi.ButtonColor));
            }

        var ring = new List<VrPanel.Item>();
        for (int i = 0; i < ColorPicker.Count; i++)
        {
            int index = i;
            ring.Add(new VrPanel.Item(i == 0 ? "Gốc" : "", () => { _picker.Choose(index); Refresh(); }, ColorPicker.ColorOf(i)));
        }
        string how = VrHand.IsSimulated ? "lăn chuột hoặc J, L để đổi" : "gạt cần phải để đổi";
        _panel.ShowRing("Màu của " + Label(_picker.target), ColorPicker.NameOf(_picker.Index) + "   (" + how + ")", side, ring, _picker.Index,
                        new VrPanel.Item("X", ExitColors, DesktopUi.DangerColor));
    }

    // Chưa đổi gì thì thoát luôn, đã đổi thì hỏi
    private void ExitColors()
    {
        var picker = _picker;
        if (!picker.Changed) { ClosePicker(); _panel.Close(); return; }
        Ask(new Question
        {
            title = "Giữ màu mới?",
            text = "Màu của " + Label(picker.target) + " đã thay đổi.",
            yes = "Giữ màu mới",
            onYes = () =>
            {
                ClosePicker();
                _session.Remember(picker.before);
                _panel.Close();
                Say("Đã đổi màu " + Label(picker.target) + ".");
            },
            no = "Bỏ, trả màu cũ",
            onNo = () =>
            {
                picker.Revert();
                ClosePicker();
                _panel.Close();
                Say("Màu của " + Label(picker.target) + " giữ như cũ.");
            },
            onStay = () => OpenPanel(Page.Color)
        });
    }

    // ------------------------------------------------------------ Hỏi trước khi mất thay đổi
    private void LeaveRoom(string what, Action next)
    {
        if (!_session.HasUnsaved) { next(); return; }
        var back = _page;
        Ask(new Question
        {
            title = "Lưu trước khi " + what + "?",
            text = (_session.OpenName != null ? "'" + _session.OpenName + "'" : "Phòng này") + " có thay đổi chưa lưu.",
            yes = "Lưu rồi tiếp tục",
            onYes = () =>
            {
                Say(_session.Save());
                if (!_session.HasUnsaved) next(); // lưu lỗi thì ở lại
                else OpenPanel(Page.Main);
            },
            no = "Bỏ, không lưu",
            onNo = next,
            onStay = () => OpenPanel(back)
        });
    }

    private void Ask(Question question)
    {
        _ask = question;
        OpenPanel(Page.Ask);
    }

    private void Answer(Action action)
    {
        _ask = null;
        action();
    }

    private void ShowQuestion()
    {
        if (_ask == null) { OpenPanel(Page.Main); return; }
        var q = _ask;
        _panel.ShowRows(q.title, q.text, new List<VrPanel.Item[]>
        {
            new[]
            {
                new VrPanel.Item(q.yes, () => Answer(q.onYes), DesktopUi.AccentColor),
                new VrPanel.Item(q.no, () => Answer(q.onNo), DesktopUi.DangerColor),
                new VrPanel.Item("Ở lại", () => Answer(q.onStay))
            }
        }, 96f);
    }

    // Hàng đầu là loại đồ, bên dưới là các mẫu thuộc loại đó
    private void ShowFurniture()
    {
        var groups = CategoryNames.GroupsOf(_builder.catalog);
        _group = Mathf.Clamp(_group, 0, groups.Count - 1);
        var rows = new List<VrPanel.Item[]>
        {
            groups.Select((g, i) => new VrPanel.Item(g.name, () => { _group = i; _first = 0; Refresh(); },
                                                     i == _group ? DesktopUi.AccentColor : DesktopUi.ButtonColor)).ToArray()
        };
        var items = groups[_group].items;
        var page = items.Skip(_first).Take(PageSize).ToList();
        for (int i = 0; i < page.Count; i += 2)
            rows.Add(page.Skip(i).Take(2).Select(f => new VrPanel.Item(f.furnitureName + "   " + f.width.ToString("0.00") + " x " + f.depth.ToString("0.00") + " x " + f.height.ToString("0.00"), () => Add(f))).ToArray());

        rows.Add(PageButtons(items.Count));
        _panel.ShowRows("Chọn nội thất (rộng x sâu x cao, mét)", "", rows, 88f);
    }

    private void ShowSaved()
    {
        var records = DesignStorage.List().Where(r => r.design != null).ToList();
        _first = Mathf.Clamp(_first, 0, Mathf.Max(0, records.Count - 1));
        var rows = new List<VrPanel.Item[]>();
        foreach (var record in records.Skip(_first).Take(PageSize))
        {
            var r = record;
            bool asking = _confirmDelete == r.id; // xóa là mất hẳn nên phải bấm hai lần
            rows.Add(new[]
            {
                new VrPanel.Item(r.design.designName + "     " + r.design.furniture.Count + " món     " + (r.design.savedAt ?? "").Replace('T', ' '),
                                 () => LeaveRoom("mở bản khác", () => Load(r.id))) { weight = 5f },
                new VrPanel.Item(asking ? "Xóa hẳn?" : "Xóa", () =>
                {
                    if (!asking) { _confirmDelete = r.id; Refresh(); return; }
                    _confirmDelete = null;
                    Say(_session.Delete(r));
                }, asking ? DesktopUi.DangerColor : DesktopUi.ButtonColor)
            });
        }
        rows.Add(PageButtons(records.Count));
        _panel.ShowRows("Thiết kế đã lưu (" + records.Count + ")", records.Count == 0 ? "Chưa có bản nào. Vào phòng rồi bấm Lưu." : "", rows, 84f);
    }

    private VrPanel.Item[] PageButtons(int count)
    {
        var nav = new List<VrPanel.Item>();
        if (_first > 0) nav.Add(new VrPanel.Item("Trang trước", () => { _first -= PageSize; Refresh(); }));
        if (_first + PageSize < count) nav.Add(new VrPanel.Item("Trang sau", () => { _first += PageSize; Refresh(); }));
        nav.Add(new VrPanel.Item("Quay lại", () => OpenPanel(Page.Main)));
        return nav.ToArray();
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
        rows.Add(new[]
        {
            VrPanel.Item.Label("Ngôn ngữ", 2f),
            new VrPanel.Item("Tiếng Việt", () => { if (Lang.IsEnglish) SwitchLanguage(); }, Lang.IsEnglish ? DesktopUi.ButtonColor : DesktopUi.AccentColor) { weight = 1.5f },
            new VrPanel.Item("English", () => { if (!Lang.IsEnglish) SwitchLanguage(); }, Lang.IsEnglish ? DesktopUi.AccentColor : DesktopUi.ButtonColor) { weight = 1.5f }
        });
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
            VrPanel.Item.Label("Thanh công cụ", 3f),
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
        _panel.ShowRows("Hướng dẫn", "", rows, 54f);
    }

    private static VrPanel.Item[] HelpRow(string task, string button, string key)
    {
        return new[] { VrPanel.Item.Label(task), VrPanel.Item.Label(button), VrPanel.Item.Label(key) };
    }

    // ------------------------------------------------------------ Thanh công cụ
    private void BuildBar()
    {
        string state = RoomName + _session.CanUndo;
        if (_barState == state) return;
        _barState = state;
        var items = Tools();
        items.Add(VrPanel.Item.Label(RoomName));
        _bar.ShowRows(null, "", new List<VrPanel.Item[]> { items.Take(5).ToArray(), items.Skip(5).ToArray() }, 88f);
    }

    // Thanh đứng yên để dễ bấm, chỉ dời theo khi người dùng quay đi hoặc đi xa
    private void UpdateBar()
    {
        bool show = ControlSettings.Vr.showBar && HasRoom && !_panel.IsOpen && !IsHolding && !_ai.IsBusy && _session.Proposal == null;
        if (!show) { _bar.Close(); return; }
        BuildBar();
        if (_dragged == _bar) return;

        var head = Cam.transform;
        var toBar = _bar.transform.position - head.position;
        var forward = head.forward;
        toBar.y = forward.y = 0f;
        bool lost = !_bar.IsOpen || toBar.magnitude < BarDistance * 0.5f || toBar.magnitude > BarDistance * 1.5f
                    || Vector3.Dot(toBar.normalized, forward.normalized) < 0.75f; // lệch quá khoảng 40 độ
        if (lost) _bar.PlaceInFront(head, BarDistance, ControlSettings.Vr.barLift);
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
        if (_aiNew) LeaveRoom("dựng phòng mới", () => Send(text, true));
        else Send(text, false);
    }

    private void Send(string text, bool newRoom)
    {
        _panel.Close();
        if (newRoom || !HasRoom) { _ai.Submit(text, Say); return; }
        _ai.SubmitEdit(text, new EditContext
        {
            selected = _selected,
            viewer = Cam.transform,
            mark = _marker.HasPoint ? _marker.Point : (Vector3?)null,
            markUsed = _marker.Hide
        }, Say);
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

    private void ReplaceSelected(SizeWish size)
    {
        string message;
        _selected = _session.Swap(_selected, size, out message);
        Say(message);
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
        if (_selected == null || _picker != null) { _box.Hide(); return; } // khung viền làm khó nhìn màu
        _box.Show(_selected.box, !IsHolding ? SelectedColor : _state.ok ? ValidColor : InvalidColor);
    }

    // Dòng chữ trước mặt khi bảng đang ẩn: thông báo mới nhất và lời nhắc nút bấm
    private void DrawTip()
    {
        _tip.gameObject.SetActive(!_panel.IsOpen);
        if (_panel.IsOpen) return;

        bool fresh = IsHolding || _ai.IsBusy || Time.time < _tipUntil;
        // Đang cầm thì chỉ báo tình trạng hiện tại, không để lại lời báo của chỗ vừa thử trước đó
        string text = !IsHolding ? (fresh ? _message : "") : _state.ok ? "Đang cầm: " + Label(_selected) : _state.reason;
        text += "\n" + Hint();

        var head = Cam.transform;
        _tip.text = string.Join("\n", VrPanel.Wrap(Lang.Show(text), 0.045f, 1.3f));
        _tip.transform.position = head.position + head.forward * 1.5f - head.up * 0.5f;
        _tip.transform.rotation = head.rotation;
    }

    private string Hint()
    {
        string trigger = VrHand.IsSimulated ? "T" : "Cò", grip = VrHand.IsSimulated ? "G" : "Nút cầm",
               menu = VrHand.IsSimulated ? "Phím 1" : "Nút A";
        if (_carrying) return trigger + ": đặt   |   " + grip + ": xoay   |   " + menu + ": hủy";
        if (IsHolding) return "Thả " + grip + ": đặt   |   " + trigger + ": xoay";
        if (_dragged != null) return "Thả " + grip + ": giữ độ cao này";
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
