using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// ============================================================
// CORE 5 (máy tính): chọn, thêm, kéo, xoay, thay, xóa nội thất bằng chuột và bàn phím.
// Lớp này chỉ nhận phím rồi gọi FurniturePlacer (Core 2), không chứa luật đặt đồ.
// Gắn vào cùng object với RoomBuilder.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class DesktopInteraction : MonoBehaviour
{
    private enum Mode
    {
        Idle,     // không cầm gì
        Dragging, // giữ chuột trái kéo món có sẵn
        Carrying  // món mới đi theo chuột, bấm chuột trái để đặt
    }

    [Tooltip("Để trống sẽ dùng camera có tag MainCamera.")]
    public Camera viewCamera;
    public float maxDistance = 20f;
    public Color selectedColor = new Color(0.2f, 0.9f, 1f);
    public Color validColor = new Color(0.3f, 1f, 0.4f);
    public Color invalidColor = new Color(1f, 0.25f, 0.2f);

    private const float HoldDelay = 0.25f;  // giây: giữ lâu hơn mức này thì xoay từ từ thay vì xoay một nấc
    private const float MinTurn = 0.25f;    // độ: gom góc nhỏ lại, để mỗi lần dời đều được tính là có thay đổi
    private const float DragThreshold = 5f; // pixel: bấm chọn mà tay hơi rung thì chưa tính là kéo

    private const string NewRoomTitle = "Bạn muốn căn phòng như thế nào?";
    private const string EditTitle = "Bạn muốn sửa gì trong phòng này?";

    private static readonly List<string> NewRoomExamples = new List<string>
    {
        "Phòng ngủ có giường, tủ, bàn và ghế", "Phòng ngủ chỉ cần giường và tủ",
        "Phòng ngủ kiểu cổ điển", "Tạo một căn phòng trống"
    };

    private RoomBuilder _builder;
    private DesignSession _session;
    private DesktopDesignMenu _menu;
    private DesktopListMenu _list;
    private DesktopPromptPanel _prompt;
    private DesktopConfirmPanel _confirm;
    private DesktopSettingsPanel _settings;
    private DesktopHelpPanel _help;
    private DesktopColorPanel _colors;
    private DesktopAskPanel _ask;
    private AiDesignController _ai;
    private DesktopUi _ui;
    private DesktopHud _hud;
    private SelectionBox _box;
    private FloorMarker _marker;
    private PlacedFurniture _selected;
    private Mode _mode = Mode.Idle;
    private string _message = "";

    // Đang giữ nút xoay (phím Q, E hoặc nút trên màn hình)
    private int _turnDirection;
    private bool _turnByMouse;
    private float _turnHeld, _turnAngle;
    private SavedDesign _turnBefore; // phòng trước lượt xoay này
    private bool _turnSaved;

    // Trạng thái khi đang cầm một món
    private Vector3 _startPosition;
    private Quaternion _startRotation;
    private Quaternion _rotation;
    private Vector3 _grabOffset;
    private Vector2 _pressPoint;
    private bool _dragStarted;
    private ValidationResult _state;
    private SavedDesign _before; // phòng trước khi cầm món, để hoàn tác
    private string _lastText = ""; // câu gửi gần nhất, để điền lại nếu máy chủ lỗi
    private bool _lastEditing;
    private bool _editing;       // ô nhập đang mở để sửa phòng (G), không phải dựng mới (T)

    // Đang gõ chữ: camera và các phím tắt phải đứng yên
    public bool IsTyping { get { return (_prompt != null && _prompt.IsOpen) || (_hud != null && _hud.HomeOpen)
                                             || (_settings != null && _settings.IsOpen) || (_help != null && _help.IsOpen) || (_ask != null && _ask.IsOpen); } }

    // ------------------------------------------------------------ DesktopHud đọc và gọi
    public bool HasRoom { get { return _builder.Current != null; } }
    public bool IsBusy { get { return _ai.IsBusy; } }
    public bool IsDeciding { get { return _session.Proposal != null; } }
    public bool IsPainting { get { return _colors.IsOpen; } }
    public bool IsHolding { get { return _mode == Mode.Carrying; } }
    public bool HasMark { get { return _marker.HasPoint; } }
    public bool CanUndo { get { return _session.CanUndo; } }
    public string OpenName { get { return _session.OpenName; } }
    public string Message { get { return _message; } }
    public string SelectedName { get { return _selected != null ? Label(_selected) : null; } }
    public string Problem { get { return _selected != null && _mode != Mode.Idle && !_state.ok ? _state.reason : ""; } }

    public void OpenAiNew() { LeaveRoom("dựng phòng mới", () => { Deselect(); OpenPrompt(false); }); }
    public void OpenAiEdit() { OpenPrompt(true); } // giữ món đang chọn để nói "cái này"
    public void OpenSaved() { Deselect(); _menu.Open(_session, id => LeaveRoom("mở bản khác", () => Say(_session.Load(id)))); }

    // Việc sắp làm sẽ thay phòng đang mở: có thay đổi chưa lưu thì hỏi trước
    private void LeaveRoom(string what, System.Action next)
    {
        if (!_session.HasUnsaved) { next(); return; }

        string where = _session.OpenName != null ? "'" + _session.OpenName + "'" : "Phòng này";
        _ask.Open("Lưu trước khi " + what + "?", where + " có thay đổi chưa lưu.",
            "Lưu rồi tiếp tục", () =>
            {
                string result = _session.Save();
                Say(result);
                if (!_session.HasUnsaved) next(); // lưu lỗi thì ở lại
            },
            "Bỏ, không lưu", next);
    }

    public void OpenSettings() { _settings.Open(SwitchToVr); }

    private void SwitchToVr()
    {
        string error = AppMode.Switch(true, _session);
        if (error != null) Say(error);
    }

    public void OpenHelp() { _help.Open(); }
    public void Save() { Say(_session.Save()); }
    public void SaveAsNew() { Say(_session.SaveNew()); }
    public void Undo() { Deselect(); Say(_session.Undo()); }
    public void Rotate(int direction) { StartTurn(direction, true); }
    public void DeleteSelected() { RemoveSelected("Đã xóa: "); }
    public void CancelHolding() { RemoveSelected("Đã hủy: "); }
    public void ClearSelection() { Deselect(); }
    public void ClearMark() { _marker.Hide(); Say("Đã bỏ điểm đánh dấu."); }
    public void CancelAi() { _ai.Cancel(); Say("Đã hủy yêu cầu AI."); }

    public void Quit()
    {
        if (Application.isEditor) Say("Nút Thoát chỉ có tác dụng trong bản đã đóng gói. Trong Unity hãy bấm lại nút Play.");
        else LeaveRoom("thoát", Application.Quit);
    }

    public void DrawDialogs(DesktopUi ui)
    {
        _confirm.Draw(ui);
        _colors.Draw(ui);
        _menu.Draw(ui);
        _list.Draw(ui);
        _prompt.Draw(ui);
        _settings.Draw(ui);
        _help.Draw(ui);
        _ask.Draw(ui);
    }

    private Camera Cam { get { return viewCamera != null ? viewCamera : Camera.main; } }
    private FurniturePlacer Placer { get { return _builder.Placer; } }

    private void Awake()
    {
        _builder = GetComponent<RoomBuilder>();
        _session = GetOrAdd<DesignSession>();
        _menu = GetOrAdd<DesktopDesignMenu>();
        _list = GetOrAdd<DesktopListMenu>();
        _prompt = GetOrAdd<DesktopPromptPanel>();
        _confirm = GetOrAdd<DesktopConfirmPanel>();
        _settings = GetOrAdd<DesktopSettingsPanel>();
        _help = GetOrAdd<DesktopHelpPanel>();
        _colors = GetOrAdd<DesktopColorPanel>();
        _ask = GetOrAdd<DesktopAskPanel>();
        _ai = GetOrAdd<AiDesignController>();
        _ui = GetOrAdd<DesktopUi>();
        _hud = GetOrAdd<DesktopHud>();
        _hud.Setup(this, _ui);
        _box = SelectionBox.Create();
        _marker = FloorMarker.Create();
        _builder.RoomBuilt += OnRoomBuilt;
        _help.OpenFirstTime();
    }

    private void OnDestroy() { if (_builder != null) _builder.RoomBuilt -= OnRoomBuilt; }

    // Sang phòng khác thì điểm đánh dấu cũ không còn ý nghĩa
    private void OnRoomBuilt(RoomContext room)
    {
        _marker.Hide();
        _hud.CloseHome();
    }

    private T GetOrAdd<T>() where T : Component
    {
        var c = GetComponent<T>();
        return c != null ? c : gameObject.AddComponent<T>();
    }

    private void Update()
    {
        // Dựng lại phòng làm món đang chọn biến mất -> bỏ chọn
        if (_selected == null || !_selected.gameObject.activeInHierarchy) Deselect();

        var mouse = Mouse.current;
        var kb = Keyboard.current;
        if (mouse == null || kb == null) return;

        // Bấm trúng giao diện thì không tính là bấm vào phòng
        var pointer = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame && _mode != Mode.Dragging && _ui.Click(pointer)) return;

        if (_ask.IsOpen) { _ask.HandleKeys(kb); return; }
        if (_help.IsOpen) { _help.HandleKeys(kb); return; }
        if (_settings.IsOpen) { _settings.HandleKeys(kb); return; }

        if (_colors.IsOpen) { _colors.HandleInput(mouse, kb); return; }

        // Đang chờ người dùng chấp nhận hay từ chối: chỉ cho đi lại và trả lời
        if (_session.Proposal != null)
        {
            Deselect();
            bool? accepted = _confirm.HandleInput(_session.Proposal, kb);
            if (accepted.HasValue) Say(_session.Decide(accepted.Value));
            return;
        }

        // Đang mở danh sách thì các phím thuộc về danh sách
        if (_menu.IsOpen || _menu.HasMessage)
        {
            string message = _menu.HandleKeys(kb);
            if (message != null) Say(message);
            return;
        }
        if (_list.IsOpen) { _list.HandleKeys(kb); return; }
        if (_prompt.IsOpen)
        {
            string text = _prompt.HandleKeys();
            if (text != null) { _lastText = text; _lastEditing = _editing; }
            if (text != null && _editing) _ai.SubmitEdit(text, CurrentContext(), Say);
            else if (text != null) _ai.Submit(text, Say);
            return;
        }
        // Chờ AI thì vẫn đi lại được nhưng không sửa phòng, để lệnh của AI khớp với phòng lúc gửi
        if (_ai.IsBusy)
        {
            if (kb.escapeKey.wasPressedThisFrame) CancelAi();
            return;
        }

        // Các phím này dùng được cả khi chưa có phòng nào
        if (_mode == Mode.Idle)
        {
            if (kb.tKey.wasPressedThisFrame)
            {
                if (HasRoom && !_hud.HomeOpen) Say("Đang ở trong phòng: bấm G để nhờ AI sửa. Muốn dựng phòng mới thì về Trang chủ.");
                else OpenAiNew();
                return;
            }
            if (kb.nKey.wasPressedThisFrame) { OpenRoomList(); return; }
            if (kb.f9Key.wasPressedThisFrame) { OpenSaved(); return; }
            if (kb.f1Key.wasPressedThisFrame) { OpenHelp(); return; }
            if (kb.f2Key.wasPressedThisFrame) { OpenSettings(); return; }
        }
        if (_hud.HomeOpen)
        {
            if (HasRoom && kb.escapeKey.wasPressedThisFrame) _hud.CloseHome();
            return;
        }
        if (Placer == null || Cam == null) return;

        switch (_mode)
        {
            case Mode.Idle: UpdateIdle(mouse, kb); break;
            case Mode.Dragging: UpdateDragging(mouse, kb); break;
            case Mode.Carrying: UpdateCarrying(mouse, kb); break;
        }
        DrawBox();
    }

    // ------------------------------------------------------------ Không cầm gì
    private void UpdateIdle(Mouse mouse, Keyboard kb)
    {
        if (mouse.leftButton.wasPressedThisFrame)
        {
            var point = mouse.position.ReadValue();
            var picked = Pick(point);
            if (picked != null)
            {
                _selected = picked;
                BeginDrag(point);
            }
            // Đánh dấu sàn thì vẫn giữ món đang chọn, để nói được "dời cái này ra đây"
            else if (!MarkFloor(point)) Deselect();
            return;
        }

        if (kb.digit1Key.wasPressedThisFrame) { BeginCarry(FurnitureCategory.Bed); return; }
        if (kb.digit2Key.wasPressedThisFrame) { BeginCarry(FurnitureCategory.Wardrobe); return; }
        if (kb.digit3Key.wasPressedThisFrame) { BeginCarry(FurnitureCategory.Desk); return; }
        if (kb.digit4Key.wasPressedThisFrame) { BeginCarry(FurnitureCategory.Chair); return; }

        if (kb.gKey.wasPressedThisFrame) { OpenAiEdit(); return; }
        if (kb.uKey.wasPressedThisFrame) { Undo(); return; }

        // Chỉ lưu, tải khi không cầm món nào, để không lưu nhầm vị trí đang kéo dở
        if (kb.f5Key.wasPressedThisFrame)
        {
            if (kb.leftShiftKey.isPressed) SaveAsNew();
            else Save();
            return;
        }
        if (kb.tabKey.wasPressedThisFrame) { OpenFurnitureList(); return; }

        if (_selected == null)
        {
            if (_marker.HasPoint && kb.escapeKey.wasPressedThisFrame) ClearMark();
            return;
        }

        if (kb.escapeKey.wasPressedThisFrame) { Deselect(); return; }
        if (RemovePressed(kb)) { DeleteSelected(); return; }
        if (kb.rKey.wasPressedThisFrame) { ReplaceSelected(); return; }
        if (kb.cKey.wasPressedThisFrame) { OpenColors(); return; }

        TurnSelected(Turn(mouse, kb));
    }

    // Cả lượt giữ nút chỉ tính là một bước hoàn tác
    private void TurnSelected(float turn)
    {
        if (turn != 0f)
        {
            if (_turnBefore == null) _turnBefore = _session.Snapshot();
            var v = Placer.TryMove(_selected, _selected.FloorPosition,
                                   Quaternion.Euler(0f, turn, 0f) * _selected.box.rotation);
            if (v.ok && !_turnSaved) { _session.Remember(_turnBefore); _turnSaved = true; }
            _message = v.ok ? "Đang xoay: " + Label(_selected) + " (" + Mathf.Round(_selected.box.rotation.eulerAngles.y) + " độ)"
                            : "Không xoay được: " + v.reason;
        }
        if (_turnDirection != 0 || _turnBefore == null) return;

        // Vừa thả nút
        _turnBefore = null;
        if (_turnSaved) Say("Đã xoay: " + Label(_selected) + " (" + Mathf.Round(_selected.box.rotation.eulerAngles.y) + " độ)");
        else Say(_message);
        _turnSaved = false;
    }

    // ------------------------------------------------------------ Kéo món có sẵn
    private void BeginDrag(Vector2 screenPoint)
    {
        _before = _session.Snapshot();
        _mode = Mode.Dragging;
        _dragStarted = false;
        _pressPoint = screenPoint;
        _startPosition = _selected.FloorPosition;
        _startRotation = _rotation = _selected.box.rotation;
        _state = ValidationResult.Ok;

        // Giữ khoảng lệch để món không nhảy tâm về đúng con trỏ
        Vector3 p;
        _grabOffset = FloorPoint(screenPoint, out p) ? _startPosition - p : Vector3.zero;
    }

    private void UpdateDragging(Mouse mouse, Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame)
        {
            Placer.Preview(_selected, _startPosition, _startRotation);
            _mode = Mode.Idle;
            Say("Đã hủy, trả về chỗ cũ.");
            return;
        }

        float turn = Turn(mouse, kb);
        Vector2 point = mouse.position.ReadValue();
        if (turn != 0f || (point - _pressPoint).magnitude > DragThreshold) _dragStarted = true;
        if (_dragStarted) Follow(mouse, turn);

        if (!mouse.leftButton.wasReleasedThisFrame) return;

        _mode = Mode.Idle;
        if (!_dragStarted) return; // chỉ bấm để chọn

        var v = Placer.Confirm(_selected, _startPosition, _startRotation);
        if (v.ok) _session.Remember(_before);
        Say(v.ok ? "Đã dời: " + Label(_selected) : "Trả về chỗ cũ: " + v.reason);
    }

    // ------------------------------------------------------------ Cầm món mới
    private void BeginCarry(FurnitureCategory category)
    {
        var data = Placer.FirstOf(category);
        if (data == null) Say("Catalog không có món loại " + category + ".");
        else BeginCarry(data);
    }

    private void BeginCarry(FurnitureData data)
    {
        // Mặt trước (+Z) của món quay về phía người dùng, làm tròn theo góc 90 độ
        float yaw = Mathf.Round((Cam.transform.eulerAngles.y + 180f) / 90f) * 90f;
        _rotation = Quaternion.Euler(0f, yaw, 0f);
        _grabOffset = Vector3.zero;

        Vector3 p;
        if (!FloorPoint(Mouse.current.position.ReadValue(), out p)) p = _builder.Current.Room.transform.position;

        _before = _session.Snapshot();
        _selected = Placer.BeginNew(data, p, _rotation);
        _state = Placer.Preview(_selected, p, _rotation);
        _mode = Mode.Carrying;
        Say("Đang cầm: " + data.furnitureName + ". Bấm chuột trái để đặt.");
    }

    private void UpdateCarrying(Mouse mouse, Keyboard kb)
    {
        if (kb.escapeKey.wasPressedThisFrame || RemovePressed(kb))
        {
            CancelHolding();
            return;
        }

        Follow(mouse, Turn(mouse, kb));
        if (!mouse.leftButton.wasPressedThisFrame) return;

        if (!_state.ok) { Say("Chưa đặt được: " + _state.reason); return; } // vẫn cầm để chọn chỗ khác
        _mode = Mode.Idle;
        _session.Remember(_before);
        Say("Đã đặt: " + Label(_selected));
    }

    private EditContext CurrentContext()
    {
        return new EditContext
        {
            selected = _selected,
            viewer = Cam != null ? Cam.transform : null,
            mark = _marker.HasPoint ? _marker.Point : (Vector3?)null,
            markUsed = _marker.Hide
        };
    }

    // Bấm vào tường hay ra ngoài phòng thì không đánh dấu
    private bool MarkFloor(Vector2 screenPoint)
    {
        Vector3 point;
        if (!FloorPoint(screenPoint, out point)) return false;

        RaycastHit hit;
        var ray = Cam.ScreenPointToRay(screenPoint);
        float distance = (point - ray.origin).magnitude;
        var floor = _builder.Current.Floor;
        if (Physics.Raycast(ray, out hit, maxDistance) && hit.distance < distance - 0.05f
            && (floor == null || !hit.collider.transform.IsChildOf(floor.transform))) return false;

        var spot = new OrientedBox { center = point, rotation = Quaternion.identity };
        if (!PlacementValidator.CheckInsideFloor(spot, floor).ok) return false;

        _marker.Show(point);
        Say(_selected == null ? "Đã đánh dấu chỗ này. Bấm AI sửa phòng (G) rồi nói, ví dụ: đặt cái ghế ở đây."
                              : "Đã đánh dấu chỗ này. Bấm AI sửa phòng (G) rồi nói, ví dụ: dời cái này ra đây.");
        return true;
    }

    private void OpenPrompt(bool editing)
    {
        _editing = editing;
        bool answering = editing && !string.IsNullOrEmpty(_ai.PendingQuestion);
        _prompt.Open(answering ? "AI hỏi: " + _ai.PendingQuestion : editing ? EditTitle : NewRoomTitle,
                     _ai.LastFailed && _lastEditing == editing ? _lastText : "", editing ? EditExamples() : NewRoomExamples);
    }

    // Gợi ý theo những gì người dùng đang chỉ vào
    private List<string> EditExamples()
    {
        if (_selected != null)
            return _marker.HasPoint
                ? new List<string> { "Dời cái này ra đây", "Xoay cái này 45 độ", "Đổi cái này sang mẫu khác", "Đặt cái ghế ở đây" }
                : new List<string> { "Dời cái này ra góc phòng", "Xoay cái này 45 độ", "Đổi cái này sang mẫu khác", "Đặt cái ghế cạnh cái này" };
        return _marker.HasPoint
            ? new List<string> { "Đặt cái ghế ở đây", "Đặt cái tủ ở đây", "Thêm một bộ bàn ghế ở đây", "Đặt cái giường ở đây" }
            : new List<string> { "Thêm một bộ bàn ghế ở góc phòng", "Đổi giường sang kiểu cổ điển", "Xoay tủ 90 độ", "Xóa hết ghế" };
    }

    // ------------------------------------------------------------ Bảng chọn (luồng Manual)
    public void OpenRoomList() { LeaveRoom("sang phòng mới", ShowRoomList); }

    private void ShowRoomList()
    {
        Deselect();
        var rooms = _builder.catalog.rooms.Where(r => r != null && r.roomPrefab != null).ToList();
        _list.Open("Chọn loại phòng",
            rooms.Select(r => r.roomName).ToList(),
            i =>
            {
                var before = _session.Snapshot();
                var report = _builder.BuildEmpty(rooms[i]);
                if (!report.HasError) _session.Remember(before);
                Say(report.HasError ? report.error : "Phòng trống đã sẵn sàng. Bấm Thêm đồ (Tab) hoặc AI sửa phòng (G).");
            });
    }

    public void OpenFurnitureList()
    {
        Deselect();
        _list.Open("Chọn nội thất (rộng x sâu x cao, mét)", CategoryNames.GroupsOf(_builder.catalog).Select(g => new DesktopListMenu.Tab
        {
            name = g.name,
            rows = g.items.Select(f => f.furnitureName + "   " + f.width.ToString("0.00") + " x " + f.depth.ToString("0.00")
                                       + " x " + f.height.ToString("0.00")).ToList(),
            onChoose = i => BeginCarry(g.items[i])
        }).ToList());
    }

    // ------------------------------------------------------------ Dùng chung
    private void Follow(Mouse mouse, float turn)
    {
        if (turn != 0f) _rotation = Quaternion.Euler(0f, turn, 0f) * _rotation;

        Vector3 p;
        // Đang giữ chuột phải để nhìn quanh thì con trỏ bị khóa, món đứng yên
        // Chuột đang ở trên nút thì món cũng đứng yên
        bool hasPoint = FloorPoint(mouse.position.ReadValue(), out p) && !mouse.rightButton.isPressed
                        && (_mode != Mode.Carrying || !_ui.IsOver(mouse.position.ReadValue()));
        var target = hasPoint ? p + _grabOffset : _selected.FloorPosition;
        _state = Placer.Preview(_selected, target, _rotation);
    }

    private PlacedFurniture Pick(Vector2 screenPoint)
    {
        RaycastHit hit;
        if (!Physics.Raycast(Cam.ScreenPointToRay(screenPoint), out hit, maxDistance)) return null;
        // Collider có thể nằm ở object con, còn PlacedFurniture luôn ở root của món
        return hit.collider.GetComponentInParent<PlacedFurniture>();
    }

    // Điểm trên mặt sàn nằm dưới con trỏ. Tính bằng mặt phẳng nên không bị đồ đạc che.
    private bool FloorPoint(Vector2 screenPoint, out Vector3 point)
    {
        point = Vector3.zero;
        var ray = Cam.ScreenPointToRay(screenPoint);
        var floor = new Plane(Vector3.up, _builder.Current.Room.transform.position);
        float distance;
        if (!floor.Raycast(ray, out distance) || distance > maxDistance) return false;
        point = ray.GetPoint(distance);
        return true;
    }

    private void StartTurn(int direction, bool byMouse)
    {
        _turnDirection = direction;
        _turnByMouse = byMouse;
        _turnHeld = 0f;
        _turnAngle = 0f;
    }

    // Góc cần xoay ở khung hình này. Bấm nhanh: xoay một nấc lúc thả ra. Giữ: xoay từ từ.
    private float Turn(Mouse mouse, Keyboard kb)
    {
        bool mouseHeld = _turnByMouse && _turnDirection != 0 && mouse.leftButton.isPressed;
        int key = kb.qKey.isPressed ? -1 : kb.eKey.isPressed ? 1 : 0;
        if (!mouseHeld && key != 0 && (key != _turnDirection || _turnByMouse)) StartTurn(key, false);

        if (_turnDirection == 0) return 0f;
        if (mouseHeld || key != 0)
        {
            _turnHeld += Time.deltaTime;
            if (_turnHeld <= HoldDelay) return 0f;
            _turnAngle += _turnDirection * ControlSettings.Desktop.turnSpeed * Time.deltaTime;
            if (Mathf.Abs(_turnAngle) < MinTurn) return 0f;
            float angle = _turnAngle;
            _turnAngle = 0f;
            return angle;
        }

        float tap = _turnHeld <= HoldDelay ? _turnDirection * ControlSettings.Desktop.turnStep : 0f;
        StartTurn(0, false);
        return tap;
    }

    private static bool RemovePressed(Keyboard kb)
    {
        return kb.deleteKey.wasPressedThisFrame || kb.xKey.wasPressedThisFrame;
    }

    private void RemoveSelected(string prefix)
    {
        string label = Label(_selected);
        bool wasPlaced = _mode == Mode.Idle; // món đang cầm dở chưa tính là thay đổi
        var before = _session.Snapshot();
        if (Placer.Remove(_selected))
        {
            if (wasPlaced) _session.Remember(before);
            Say(prefix + label);
        }
        Deselect();
    }

    public void OpenColors()
    {
        if (_selected == null) return;
        var picker = new ColorPicker(_selected, _session.Snapshot());
        if (!picker.CanPaint) { Say("Mẫu này không đổi màu được."); return; }
        _box.Hide(); // khung viền làm khó nhìn màu
        _colors.Open(picker, ExitColors);
    }

    // Chưa đổi gì thì thoát luôn, đã đổi thì hỏi
    private void ExitColors()
    {
        var picker = _colors.Picker;
        if (!picker.Changed) { _colors.Close(); return; }
        _ask.Open("Giữ màu mới?", "Màu của " + Label(picker.target) + " đã thay đổi.",
            "Giữ màu mới", () =>
            {
                _colors.Close();
                _session.Remember(picker.before);
                Say("Đã đổi màu " + Label(picker.target) + ".");
            },
            "Bỏ, trả màu cũ", () =>
            {
                picker.Revert();
                _colors.Close();
                Say("Màu của " + Label(picker.target) + " giữ như cũ.");
            });
    }

    // Thử lần lượt các món cùng loại, dừng ở món đầu tiên vừa chỗ
    public void ReplaceSelected()
    {
        var options = Placer.AlternativesOf(_selected);
        if (options.Count == 0) { Say("Catalog không có món khác cùng loại."); return; }

        string reason = "";
        var before = _session.Snapshot();
        foreach (var data in options)
        {
            PlacedFurniture replaced;
            var v = Placer.Replace(_selected, data, out replaced);
            if (v.ok)
            {
                _session.Remember(before);
                Say("Đã thay: " + Label(_selected) + " -> " + data.furnitureName);
                _selected = replaced;
                return;
            }
            reason = "'" + data.furnitureName + "': " + v.reason;
        }

        // Không món nào vừa sẵn: thử dời đồ xung quanh rồi hỏi người dùng
        var proposal = new ChangeProposal();
        if (proposal.TryReplace(_selected, options, _builder.Current, Placer, out reason))
        {
            _session.Propose(proposal, before, before, false);
            Say("Cần dời đồ xung quanh để đổi món, hãy chọn Chấp nhận hoặc Từ chối.");
            return;
        }
        Say("Không thay được, giữ món cũ. " + reason);
    }

    private void Deselect()
    {
        _selected = null;
        _mode = Mode.Idle;
        _colors.Close();
        StartTurn(0, false);
        _turnBefore = null;
        _turnSaved = false;
        _box.Hide();
    }

    private void DrawBox()
    {
        if (_selected == null) { _box.Hide(); return; }
        bool holding = _mode == Mode.Carrying || (_mode == Mode.Dragging && _dragStarted);
        _box.Show(_selected.box, !holding ? selectedColor : _state.ok ? validColor : invalidColor);
    }

    private static string Label(PlacedFurniture pf) { return pf.data.furnitureName; }

    private void Say(string text)
    {
        _message = text;
        Debug.Log("[Desktop] " + text);
    }
}
