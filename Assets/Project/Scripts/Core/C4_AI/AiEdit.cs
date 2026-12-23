using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 4: Lệnh chỉnh sửa phòng do AI đề xuất.
// AI chỉ nói "làm gì với món nào" (m1, m2...). Tìm món trong Catalog, chọn chỗ và kiểm tra va chạm
// vẫn do FurniturePlacer (Core 2) quyết định.
// ============================================================
public enum EditAction { Remove, Replace, Add, Move, Rotate }

// Cách người dùng nói nơi đặt hoặc nơi dời tới
public enum PlaceKind { None, Beside, Mark, Wall, Corner, Direction }

public class EditCommand
{
    public EditAction action;
    public string target;            // mã món trong phòng, dùng cho mọi lệnh trừ Add
    public FurnitureRequest request; // món cần có, dùng cho Replace và Add
    public PlaceKind place;
    public string near;              // Beside: mã món cần đặt cạnh, "last" = món vừa thêm. Rotate: món cần quay mặt về
    public PlaceSide side;
    public List<string> together;    // Move, Rotate: các món đi theo, ví dụ ghế của cái bàn
    public MoveDirection? direction; // Move: hướng theo mắt người dùng
    public float meters;
    public float degrees;            // Rotate: dương là theo chiều kim đồng hồ
    public bool sameCategory;        // Replace mà AI không ghi loại: giữ nguyên loại của món cũ
}

public class EditPlan
{
    public List<EditCommand> commands = new List<EditCommand>();
    public List<string> notes = new List<string>(); // điều AI chưa hiểu hoặc chưa làm được
}

[Serializable] public class AiEditDto { public List<AiCommandDto> commands; public string question; public List<string> unsupported; }
[Serializable]
public class AiCommandDto
{
    public string action;
    public string target;
    public string category;
    public string place;
    public string near;
    public string side;
    public List<string> together;
    public string direction;
    public float meters;
    public float degrees;
    public List<string> styles;
    public List<string> materials;
    public List<string> colors;
    public int count;
}

public static class AiEditParser
{
    private const int MaxAdd = 10;

    public static bool TryParse(string raw, out EditPlan plan, out string error)
    {
        plan = new EditPlan();
        AiEditDto dto;
        if (!AIJsonParser.TryRead(raw, out dto, out error)) return false;

        if (dto.unsupported != null && dto.unsupported.Count > 0)
            plan.notes.Add("Chưa hỗ trợ: " + string.Join(", ", dto.unsupported) + ".");

        foreach (var c in dto.commands ?? new List<AiCommandDto>())
        {
            EditAction action;
            if (c == null || !AIJsonParser.TryEnum(c.action, out action)) continue;

            var req = new FurnitureRequest();
            FurnitureCategory cat;
            bool hasCategory = AIJsonParser.TryEnum(c.category, out cat);
            if (hasCategory) req.category = cat;
            else if (action == EditAction.Add) { plan.notes.Add("Không rõ cần thêm món gì."); continue; }

            AIJsonParser.Fill(c.styles, req.styles, "style", plan.notes, true);
            AIJsonParser.Fill(c.materials, req.materials, "material", plan.notes, true);
            AIJsonParser.Fill(c.colors, req.colors, "color", plan.notes, true);

            PlaceSide side;
            if (!AIJsonParser.TryEnum(c.side, out side)) side = PlaceSide.Any;

            MoveDirection direction;
            bool hasDirection = AIJsonParser.TryEnum(c.direction, out direction);

            string target = Id(c.target), near = Id(c.near);
            if (near == target) near = "";

            PlaceKind place;
            AIJsonParser.TryEnum(c.place, out place);
            if (near == "mark") place = PlaceKind.Mark;
            else if (place == PlaceKind.None && action != EditAction.Rotate)
                place = near != "" ? PlaceKind.Beside : hasDirection ? PlaceKind.Direction : PlaceKind.None;

            int n = action == EditAction.Add ? Mathf.Clamp(c.count, 1, MaxAdd) : 1;
            for (int i = 0; i < n; i++)
                plan.commands.Add(new EditCommand
                {
                    action = action,
                    target = target,
                    request = req,
                    place = place,
                    near = near,
                    side = side,
                    together = c.together ?? new List<string>(),
                    direction = hasDirection ? direction : (MoveDirection?)null,
                    meters = c.meters,
                    degrees = c.degrees,
                    sameCategory = !hasCategory
                });
        }

        if (plan.commands.Count > 0) return true;
        if (!string.IsNullOrWhiteSpace(dto.question)) plan.notes.Insert(0, dto.question.Trim());
        error = plan.notes.Count > 0 ? string.Join(" ", plan.notes) : "AI không thấy có gì cần sửa trong câu này.";
        return false;
    }

    // AI đôi khi ghi "none" hoặc "null" thay cho để trống
    private static string Id(string raw)
    {
        string id = (raw ?? "").Trim().ToLowerInvariant();
        return id == "none" || id == "null" ? "" : id;
    }
}

// Những gì người dùng đang chỉ vào lúc gửi câu
public class EditContext
{
    public PlacedFurniture selected; // món đang chọn, có thể null
    public Transform viewer;         // camera, hoặc đầu người dùng trong VR
    public Vector3? mark;            // điểm đánh dấu trên sàn
    public Action markUsed;          // gọi khi đã đặt món vào điểm đánh dấu
}

// Mã ngắn cho từng món trong phòng, để AI chỉ đúng món. Lập lại mỗi lần gửi yêu cầu.
public class RoomIndex
{
    private const float BesideDistance = 0.3f; // mét, khoảng hở để coi là "ở cạnh nhau"

    private readonly Dictionary<string, PlacedFurniture> _items = new Dictionary<string, PlacedFurniture>();

    public string Description { get; private set; }
    public Quaternion ViewRotation { get; private set; } // hướng nhìn lúc gửi câu, chỉ lấy góc xoay ngang

    public Vector3? Mark { get; private set; }

    public RoomIndex(RoomContext room, EditContext context)
    {
        var selected = context.selected;
        var viewer = context.viewer;
        Mark = context.mark;
        ViewRotation = viewer != null ? Quaternion.Euler(0f, viewer.eulerAngles.y, 0f) : Quaternion.identity;
        foreach (var pf in room.Placed) _items["m" + (_items.Count + 1)] = pf;

        var lines = new List<string>();
        foreach (var item in _items)
        {
            string id = item.Key;
            var pf = item.Value;
            var d = pf.data;
            lines.Add("- " + id + ": " + d.category + ", tên \"" + d.furnitureName + "\", phong cách " + Join(d.styles)
                      + ", chất liệu " + Join(d.materials) + ", màu " + Join(d.colors)
                      + (viewer != null ? ", " + WhereFrom(viewer, pf) : "") + ", " + Beside(pf)
                      + (pf == selected ? " (NGƯỜI DÙNG ĐANG CHỌN MÓN NÀY)" : ""));
        }
        Description = lines.Count > 0 ? string.Join("\n", lines) : "(phòng trống)";
        Description += "\nĐiểm đánh dấu trên sàn: " + (Mark.HasValue ? "đã có." : "chưa có.");
    }

    public PlacedFurniture Find(string id)
    {
        PlacedFurniture pf;
        return id != null && _items.TryGetValue(id.ToLowerInvariant(), out pf) ? pf : null;
    }

    // Món cũ đã được thay thì mã của nó trỏ sang món mới, để lệnh sau còn đặt cạnh được
    public void Update(string id, PlacedFurniture replaced) { _items[id.ToLowerInvariant()] = replaced; }

    // Giúp AI hiểu "cái bàn bên trái", "cái ghế gần nhất"
    private string WhereFrom(Transform viewer, PlacedFurniture pf)
    {
        var p = Quaternion.Inverse(ViewRotation) * (pf.FloorPosition - viewer.position);
        p.y = 0f;
        string side = p.z < 0f ? "phía sau người dùng" : p.x < -0.35f * p.z ? "bên trái người dùng"
                    : p.x > 0.35f * p.z ? "bên phải người dùng" : "trước mặt người dùng";
        return side + ", cách " + p.magnitude.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m";
    }

    // Giúp AI hiểu "cái bàn trống", "cái bàn chưa có ghế"
    private string Beside(PlacedFurniture pf)
    {
        var near = _items.Where(p => p.Value != pf && NearbyPlacement.Gap(p.Value.box, pf.box) <= BesideDistance)
                         .Select(p => p.Key + " " + p.Value.data.category).ToList();
        return near.Count > 0 ? "sát bên có " + string.Join(" và ", near) : "sát bên không có món nào";
    }

    // Lệnh mẫu để thử không cần mạng: đổi giường, bỏ bàn, thêm một ghế
    public string SampleCommands()
    {
        var parts = new List<string>();
        foreach (var p in _items)
        {
            var category = p.Value.data.category;
            if (category == FurnitureCategory.Bed) parts.Add("{\"action\":\"Replace\",\"target\":\"" + p.Key + "\"}");
            if (category == FurnitureCategory.Desk) parts.Add("{\"action\":\"Remove\",\"target\":\"" + p.Key + "\"}");
        }
        parts.Add("{\"action\":\"Add\",\"category\":\"Chair\",\"count\":1}");
        return "{\"commands\":[" + string.Join(",", parts) + "]}";
    }

    private static string Join<T>(T[] values)
    {
        return values == null || values.Length == 0 ? "không rõ" : string.Join("/", values.Select(v => v.ToString()));
    }
}

public class EditResult
{
    public int done;
    public bool markUsed;
    public List<string> lines = new List<string>();
    public string firstFailure;

    public void Ok(string text) { done++; lines.Add("[OK]  " + text); }
    public void Fail(string text) { lines.Add("[LỖI] " + text); if (firstFailure == null) firstFailure = text; }
}

public static class AiEditExecutor
{
    private const float DefaultMeters = 0.5f;
    private const string NoMark = "chưa có điểm đánh dấu. Hãy bấm chuột trái vào một chỗ trống trên sàn trước.";

    // Bỏ trước, thay sau, để chỗ vừa trống được dùng lại ngay. Thêm, dời, xoay thì theo thứ tự trong câu.
    public static EditResult Run(EditPlan plan, RoomIndex index, RoomContext room, FurniturePlacer placer)
    {
        var result = new EditResult();
        PlacedFurniture last = null, anchor = null, atMark = null;
        FurnitureRequest previous = null;
        bool markUsed = false;
        foreach (var c in plan.commands.OrderBy(c => Mathf.Min((int)c.action, (int)EditAction.Add)))
        {
            if (c.action == EditAction.Add)
            {
                // "Hai cái ghế cạnh cái bàn vừa thêm": cả hai cùng dựa vào cái bàn, không dựa vào nhau
                if (c.request != previous) anchor = c.near == "last" ? last : index.Find(c.near);
                previous = c.request;
                bool useMark = c.place == PlaceKind.Mark;
                // Món đầu tiên vào điểm đánh dấu, các món sau đứng cạnh nó
                if (useMark) anchor = atMark;
                var added = Add(c, anchor, useMark && atMark == null, index, room, placer, result);
                if (useMark && atMark == null) atMark = added;
                last = added ?? last;
                continue;
            }

            var pf = index.Find(c.target);
            if (pf == null || !pf.gameObject.activeInHierarchy)
            {
                result.Fail("Không tìm thấy món '" + c.target + "' trong phòng.");
                continue;
            }
            if (c.action == EditAction.Remove) Remove(pf, placer, result);
            else if (c.action == EditAction.Replace) Replace(pf, c, index, placer, result);
            else
            {
                var group = new List<PlacedFurniture> { pf };
                foreach (var id in c.together)
                {
                    var other = index.Find(id);
                    if (other != null && other.gameObject.activeInHierarchy && !group.Contains(other)) group.Add(other);
                }
                var mover = new FurnitureMover(room, placer, group);
                string name = pf.data.furnitureName + (group.Count > 1 ? " (kèm " + (group.Count - 1) + " món)" : "");
                var near = c.near == "last" ? last : index.Find(c.near);
                if (near != null && !near.gameObject.activeInHierarchy) near = null;

                if (c.action == EditAction.Rotate) Rotate(mover, name, c, near, result);
                else if (Move(mover, name, c, near, index, result) && c.place == PlaceKind.Mark) markUsed = true;
            }
        }
        result.markUsed = markUsed || atMark != null;
        return result;
    }

    private static void Remove(PlacedFurniture pf, FurniturePlacer placer, EditResult result)
    {
        string name = pf.data.furnitureName;
        if (placer.Remove(pf)) result.Ok("Bỏ " + name);
        else result.Fail("Không bỏ được " + name);
    }

    private static void Replace(PlacedFurniture pf, EditCommand c, RoomIndex index, FurniturePlacer placer, EditResult result)
    {
        if (c.sameCategory) c.request.category = pf.data.category;
        string oldName = pf.data.furnitureName;
        PlacedFurniture replaced;
        string reason;
        if (placer.ReplaceMatching(pf, c.request, out replaced, out reason))
        {
            index.Update(c.target, replaced);
            result.Ok("Thay " + oldName + " bằng " + replaced.data.furnitureName);
        }
        else result.Fail("Giữ nguyên " + oldName + ": " + reason);
    }

    private static PlacedFurniture Add(EditCommand c, PlacedFurniture anchor, bool atMark,
                                       RoomIndex index, RoomContext room, FurniturePlacer placer, EditResult result)
    {
        PlacedFurniture added = null;
        string note, where = "";
        bool ok;
        if (c.place == PlaceKind.Corner)
        {
            where = " vào góc phòng";
            ok = placer.AddUsing(c.request, (PlacedFurniture pf, out string n) =>
                new FurnitureMover(room, placer, new List<PlacedFurniture> { pf })
                    .MoveToCorner(c.direction, index.ViewRotation, out n), out added, out note);
        }
        else if (c.place == PlaceKind.Wall && c.direction.HasValue)
        {
            where = " sát tường " + DirectionName(c.direction.Value);
            ok = placer.AddUsing(c.request, (PlacedFurniture pf, out string n) =>
                new FurnitureMover(room, placer, new List<PlacedFurniture> { pf })
                    .BackToWall(c.direction.Value, index.ViewRotation, out n), out added, out note);
        }
        // Không nói chỗ, hoặc chỉ nói "sát tường": Slot trống trước, rồi tới chỗ trống sát tường
        else if (c.place != PlaceKind.Beside && c.place != PlaceKind.Mark)
            ok = placer.AddAnywhere(c.request, out added, out note);
        else if (atMark && !index.Mark.HasValue)
        {
            ok = false;
            note = NoMark;
        }
        else if (atMark)
        {
            ok = placer.AddAt(c.request, index.Mark.Value, index.ViewRotation, out added, out note);
            where = " vào điểm đánh dấu";
        }
        else if (anchor == null || !anchor.gameObject.activeInHierarchy)
        {
            ok = false;
            note = c.near == "last" ? "món định đặt cạnh chưa thêm được."
                                                       : "không tìm thấy món cần đặt cạnh ('" + c.near + "').";
        }
        else
        {
            ok = placer.AddNear(c.request, anchor, c.side, index.ViewRotation, out added, out note);
            where = " " + SideName(c.side) + " " + anchor.data.furnitureName;
        }

        if (ok) result.Ok("Thêm " + added.data.furnitureName + where + (string.IsNullOrEmpty(note) ? "" : " (" + note + ")"));
        else result.Fail("Không thêm được " + c.request.category + ": " + note);
        return added;
    }

    private static bool Move(FurnitureMover mover, string name, EditCommand c, PlacedFurniture near,
                             RoomIndex index, EditResult result)
    {
        bool ok = false;
        string note = "chưa rõ dời đi đâu. Hãy nói rõ hướng, góc phòng, cạnh món nào hoặc đánh dấu một chỗ trên sàn.";
        string where = "";
        switch (c.place)
        {
            case PlaceKind.Mark:
                where = " tới điểm đánh dấu";
                if (index.Mark.HasValue) ok = mover.MoveToPoint(index.Mark.Value, out note);
                else note = NoMark;
                break;
            case PlaceKind.Beside:
                if (near == null) { note = "không tìm thấy món cần đặt cạnh ('" + c.near + "')."; break; }
                where = " tới " + SideName(c.side) + " " + near.data.furnitureName;
                ok = mover.MoveNear(near, c.side, index.ViewRotation, out note);
                break;
            case PlaceKind.Wall:
                where = " sát tường" + (c.direction.HasValue ? " " + DirectionName(c.direction.Value) : "");
                ok = mover.MoveToWall(c.direction, index.ViewRotation, out note);
                break;
            case PlaceKind.Corner:
                where = " vào góc phòng" + (c.direction.HasValue ? " " + DirectionName(c.direction.Value) : "");
                ok = mover.MoveToCorner(c.direction, index.ViewRotation, out note);
                break;
            case PlaceKind.Direction:
                if (!c.direction.HasValue) break;
                float meters = c.meters > 0f ? c.meters : DefaultMeters;
                where = " " + DirectionName(c.direction.Value) + " " + meters.ToString("0.00") + " m";
                ok = mover.MoveBy(c.direction.Value, meters, index.ViewRotation, out note);
                break;
        }

        if (ok) result.Ok("Dời " + name + where + (note == "" ? "" : " (" + note + ")"));
        else result.Fail("Không dời được " + name + where + ": " + note);
        return ok;
    }

    private static void Rotate(FurnitureMover mover, string name, EditCommand c, PlacedFurniture near, EditResult result)
    {
        bool ok = false;
        string note, how = "";
        if (c.near != "")
        {
            if (near != null)
            {
                how = " quay về phía " + near.data.furnitureName;
                ok = mover.RotateToFace(near, out note);
            }
            else note = "không tìm thấy món cần quay về ('" + c.near + "').";
        }
        else
        {
            how = " " + c.degrees.ToString("0.#") + " độ";
            if (Mathf.Abs(c.degrees) < 0.01f) { how = ""; note = "chưa rõ xoay bao nhiêu độ."; }
            else ok = mover.Rotate(c.degrees, out note);
        }

        if (ok) result.Ok("Xoay " + name + how + (note == "" ? "" : " (" + note + ")"));
        else result.Fail("Không xoay được " + name + how + ": " + note);
    }

    private static string DirectionName(MoveDirection direction)
    {
        switch (direction)
        {
            case MoveDirection.Left: return "bên trái";
            case MoveDirection.Right: return "bên phải";
            case MoveDirection.Away: return "phía trước mặt bạn";
            default: return "phía gần bạn";
        }
    }

    private static string SideName(PlaceSide side)
    {
        switch (side)
        {
            case PlaceSide.Front: return "phía trước";
            case PlaceSide.Behind: return "phía sau";
            case PlaceSide.Left: return "bên trái";
            case PlaceSide.Right: return "bên phải";
            default: return "cạnh";
        }
    }
}
