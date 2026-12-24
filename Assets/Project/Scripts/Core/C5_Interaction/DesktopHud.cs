using UnityEngine;

// ============================================================
// CORE 5 (máy tính): màn hình chính, thanh công cụ, ô của món đang chọn và dòng thông báo.
// Chỉ vẽ và gọi DesktopInteraction. Nút và phím tắt cùng đi vào một hàm nên luôn làm giống nhau.
// ============================================================
public class DesktopHud : MonoBehaviour
{
    public bool HomeOpen { get; private set; }

    private DesktopInteraction _app;
    private DesktopUi _ui;

    public void Setup(DesktopInteraction app, DesktopUi ui)
    {
        _app = app;
        _ui = ui;
        HomeOpen = true;
    }

    public void OpenHome() { HomeOpen = true; }
    public void CloseHome() { HomeOpen = false; }

    private void OnGUI()
    {
        if (_app == null || !_ui.Begin()) return;

        if (HomeOpen) DrawHome();
        else
        {
            DrawToolbar();
            DrawSelection();
        }
        DrawMessage();
        _app.DrawDialogs(_ui); // vẽ sau cùng để nằm trên
    }

    // ------------------------------------------------------------ Màn hình chính
    private void DrawHome()
    {
        _ui.Dim(0.97f);
        float w = _ui.Width, h = _ui.Height;
        float cardW = Mathf.Min(330f, (w - 80f) / 3f), cardH = Mathf.Min(170f, h * 0.36f);
        float left = (w - cardW * 3f - 40f) * 0.5f, top = h * 0.5f - cardH * 0.42f;

        _ui.Label(new Rect(left, top - 104f, w - left, 48f), "Virtual Furniture", 38, DesktopUi.TextColor, TextAnchor.MiddleLeft, true);
        _ui.Label(new Rect(left, top - 56f, cardW * 3f + 40f, 28f), "Thiết kế và bố trí nội thất theo yêu cầu của bạn", 18,
                  DesktopUi.SoftTextColor, TextAnchor.MiddleLeft);

        bool free = !_app.IsBusy;
        Card(new Rect(left, top, cardW, cardH), "Nhờ AI thiết kế", "Mô tả căn phòng bằng một câu, AI chọn và bố trí nội thất.",
             free ? _app.OpenAiNew : (System.Action)null, true);
        Card(new Rect(left + cardW + 20f, top, cardW, cardH), "Tự thiết kế", "Bắt đầu từ phòng trống, tự chọn và đặt từng món.",
             free ? _app.OpenRoomList : (System.Action)null, false);
        Card(new Rect(left + (cardW + 20f) * 2f, top, cardW, cardH), "Thiết kế đã lưu", "Mở lại, xem hoặc xóa các bản bạn đã lưu.",
             free ? _app.OpenSaved : (System.Action)null, false);

        float y = top + cardH + 18f;
        if (_app.HasRoom) _ui.Button(new Rect(left, y, 190f, 40f), "Quay lại phòng", CloseHome);
        float right = left + cardW * 3f + 40f;
        _ui.Button(new Rect(right - 494f, y, 120f, 40f), Lang.IsEnglish ? "Tiếng Việt" : "English", () => Lang.Set(!Lang.IsEnglish));
        _ui.Button(new Rect(right - 366f, y, 130f, 40f), "Hướng dẫn", _app.OpenHelp);
        _ui.Button(new Rect(right - 228f, y, 110f, 40f), "Cài đặt", _app.OpenSettings);
        _ui.Button(new Rect(right - 110f, y, 110f, 40f), "Thoát", _app.Quit);
    }

    private void Card(Rect r, string title, string text, System.Action action, bool primary)
    {
        _ui.ButtonBox(r, action, primary ? DesktopUi.AccentColor : DesktopUi.ButtonColor);
        var titleColor = primary ? new Color(0.1f, 0.08f, 0.03f, 1f) : DesktopUi.TextColor;
        var textColor = primary ? new Color(0.2f, 0.15f, 0.05f, 1f) : DesktopUi.SoftTextColor;
        _ui.Label(new Rect(r.x + 20f, r.y + 18f, r.width - 40f, 32f), title, 22, titleColor, TextAnchor.MiddleLeft, true);
        _ui.Label(new Rect(r.x + 20f, r.y + 58f, r.width - 40f, r.height - 66f), text, 16, textColor);
    }

    // ------------------------------------------------------------ Trong phòng
    private void DrawToolbar()
    {
        bool free = !_app.IsBusy && !_app.IsHolding && !_app.IsDeciding && !_app.IsPainting;
        float x = 16f;
        _ui.Panel(new Rect(8f, 8f, 990f, 56f));
        Tool(ref x, 100f, "Trang chủ", free, OpenHome);
        Tool(ref x, 124f, "AI sửa phòng", free, _app.OpenAiEdit, true);
        Tool(ref x, 92f, "Thêm đồ", free, _app.OpenFurnitureList);
        Tool(ref x, 60f, "Lưu", free, _app.Save);
        Tool(ref x, 122f, "Lưu bản mới", free, _app.SaveAsNew);
        Tool(ref x, 112f, "Bản đã lưu", free, _app.OpenSaved);
        Tool(ref x, 96f, "Hoàn tác", free && _app.CanUndo, _app.Undo);
        Tool(ref x, 82f, "Cài đặt", free, _app.OpenSettings);
        Tool(ref x, 114f, "Hướng dẫn", free, _app.OpenHelp);

        // Tên bản đang mở, để biết nút Lưu sẽ ghi vào đâu
        float width = Mathf.Min(260f, _ui.Width - 1014f);
        var r = new Rect(1006f, 8f, width, 56f);
        _ui.Panel(r);
        _ui.Label(new Rect(r.x + 12f, r.y, width - 24f, 56f), _app.OpenName ?? "Phòng chưa lưu", 15,
                  _app.OpenName != null ? DesktopUi.TextColor : DesktopUi.SoftTextColor, TextAnchor.MiddleCenter, true);
    }

    private void Tool(ref float x, float width, string text, bool enabled, System.Action action, bool primary = false)
    {
        _ui.Button(new Rect(x, 16f, width, 40f), text, enabled ? action : null,
                   primary ? DesktopUi.AccentColor : (Color?)null, 15);
        x += width + 8f;
    }

    private void DrawSelection()
    {
        if (_app.SelectedName == null || _app.IsDeciding || _app.IsPainting) return;

        bool holding = _app.IsHolding;
        float width = holding ? 640f : 1052f;
        var r = new Rect((_ui.Width - width) * 0.5f, _ui.Height - 118f, width, 60f);
        _ui.Panel(r);

        string problem = _app.Problem;
        _ui.Label(new Rect(r.x + 18f, r.y + 6f, width - (holding ? 380f : 824f), 48f),
                  (holding ? "Đang cầm: " : "") + _app.SelectedName + (problem != "" ? "\n" + problem : holding ? "\nBấm vào sàn để đặt" : ""),
                  15, problem != "" ? new Color(1f, 0.6f, 0.5f, 1f) : DesktopUi.TextColor, TextAnchor.MiddleLeft, true);

        bool free = !_app.IsBusy;
        float x = r.x + width - (holding ? 354f : 806f);
        Small(ref x, r.y, 104f, "Xoay trái", free, () => _app.Rotate(-1));
        Small(ref x, r.y, 110f, "Xoay phải", free, () => _app.Rotate(1));
        if (holding) { Small(ref x, r.y, 100f, "Hủy", true, _app.CancelHolding, DesktopUi.DangerColor); return; }
        Small(ref x, r.y, 94f, "Đổi mẫu", free, _app.ReplaceSelected);
        Small(ref x, r.y, 86f, "Lớn hơn", free, () => _app.ReplaceSelected(SizeWish.Bigger));
        Small(ref x, r.y, 90f, "Nhỏ hơn", free, () => _app.ReplaceSelected(SizeWish.Smaller));
        Small(ref x, r.y, 86f, "Đổi màu", free, _app.OpenColors);
        Small(ref x, r.y, 60f, "Xóa", free, _app.DeleteSelected, DesktopUi.DangerColor);
        Small(ref x, r.y, 84f, "Bỏ chọn", true, _app.ClearSelection);
    }

    private void Small(ref float x, float y, float width, string text, bool enabled, System.Action action, Color? color = null)
    {
        _ui.Button(new Rect(x, y + 11f, width, 38f), text, enabled ? action : null, color, 15);
        x += width + 8f;
    }

    // ------------------------------------------------------------ Dòng thông báo
    private void DrawMessage()
    {
        string text = _app.Message;
        if (_app.HasMark && !HomeOpen) text = (text == "" ? "" : text + "   ") + "[Đang có một chỗ đánh dấu trên sàn]";
        if (text == "") return;

        float buttons = _app.IsBusy ? 100f : _app.HasMark && !HomeOpen ? 110f : 0f;
        var r = new Rect(8f, _ui.Height - 50f, _ui.Width - 16f, 42f);
        _ui.Panel(r);
        _ui.Label(new Rect(r.x + 16f, r.y, r.width - 32f - buttons, r.height), text, 15, DesktopUi.TextColor, TextAnchor.MiddleLeft);
        if (_app.IsBusy) _ui.Button(new Rect(r.x + r.width - 96f, r.y + 5f, 90f, 32f), "Hủy", _app.CancelAi, DesktopUi.DangerColor, 15);
        else if (buttons > 0f) _ui.Button(new Rect(r.x + r.width - 106f, r.y + 5f, 100f, 32f), "Bỏ dấu", _app.ClearMark, null, 15);
    }
}
