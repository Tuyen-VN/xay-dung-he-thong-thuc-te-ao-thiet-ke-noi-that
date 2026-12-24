using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 4: Lệnh chỉnh sửa phòng do AI đề xuất.
// AI chỉ nói "làm gì với món nào" (m1, m2...). Tìm món trong Catalog, chọn chỗ và kiểm tra va chạm
// vẫn do FurniturePlacer (Core 2) quyết định.
// ============================================================
public enum EditAction { Remove, Replace, Add, Move, Rotate, Distribute }

// Cách người dùng nói nơi đặt hoặc nơi dời tới
public enum PlaceKind { None, Beside, Between, Mark, Wall, Corner, Center, Direction }

public class EditCommand
{
    public EditAction action;
    public string target;            // mã món trong phòng, dùng cho mọi lệnh trừ Add
    public FurnitureRequest request; // món cần có, dùng cho Replace và Add
    public PlaceKind place;
    public string near;              // Beside: mã món cần đặt cạnh, "last" = món vừa thêm. Rotate: món cần quay mặt về
    public string near2;             // Between: món thứ hai
    public PlaceSide side;
    // Move, Rotate: các món đi theo, ví dụ ghế của cái bàn. Distribute: các món còn lại.
    // Add: đặt cạnh từng món trong danh sách này (AiEditParser đã tách thành từng lệnh riêng).
    public List<string> together;
    public MoveDirection? direction; // Move: hướng theo mắt người dùng
    public float meters;
    public float degrees;            // Rotate: dương là theo chiều kim đồng hồ
    public bool sameCategory;        // Replace mà AI không ghi loại: giữ nguyên loại của món cũ
}

public class EditPlan
{
    public List<EditCommand> commands = new List<EditCommand>();
    public List<string> notes = new List<string>(); // điều AI chưa hiểu hoặc chưa làm được
    public string question = "";                    // câu AI hỏi lại, chỉ có khi không có lệnh nào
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
    public string near2;
    public string side;
    public string size;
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

            AIJsonParser.TryEnum(c.size, out req.size);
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

            // "3 cái ghế trước 3 cái bàn": chia đều số ghế cho từng bàn
            var nears = new List<string> { near };
            if (action == EditAction.Add && c.together != null && c.together.Count > 0)
            {
                nears = c.together.Select(Id).Concat(new[] { near }).Where(id => id != "").Distinct().ToList();
                if (nears.Count == 0) nears.Add("");
                else place = PlaceKind.Beside;
                n = Mathf.Max(nears.Count, n);
            }
            for (int i = 0; i < n; i++)
                plan.commands.Add(new EditCommand
                {
                    action = action,
                    target = target,
                    request = req,
                    place = place,
                    near = nears[i % nears.Count],
                    near2 = Id(c.near2),
                    side = side,
                    together = c.together ?? new List<string>(),
                    direction = hasDirection ? direction : (MoveDirection?)null,
                    meters = c.meters,
                    degrees = c.degrees,
                    sameCategory = !hasCategory
                });
        }

        if (plan.commands.Count > 0) return true;
        if (!string.IsNullOrWhiteSpace(dto.question))
        {
            plan.question = dto.question.Trim();
            plan.notes.Insert(0, plan.question);
        }
        error = plan.notes.Count > 0 ? string.Join(" ", plan.notes) : "AI không thấy có gì cần sửa trong câu này.";
        return false;
    }

    // "To hơn", "nhỏ hơn" trong câu của người dùng. Dùng khi AI quên ghi ô size hoặc trả lời là chưa hỗ trợ.
    private static readonly string[] BiggerWords = { "lớn hơn", "to hơn", "rộng hơn", "lon hon", "to hon", "rong hon", "bigger", "larger" };
    private static readonly string[] SmallerWords = { "nhỏ hơn", "bé hơn", "gọn hơn", "nho hon", "be hon", "gon hon", "smaller" };
    private static readonly string[] SwapWords = { "đổi", "thay", "doi", "change", "replace", "swap" };

    public static void ApplySizeWish(string userText, EditPlan plan, string selectedId)
    {
        string text = (userText ?? "").ToLowerInvariant();
        bool bigger = BiggerWords.Any(text.Contains), smaller = SmallerWords.Any(text.Contains);
        if (bigger == smaller) return; // không nói, hoặc nói cả hai

        var size = bigger ? SizeWish.Bigger : SizeWish.Smaller;
        var swaps = plan.commands.Where(c => c.action == EditAction.Replace).ToList();
        if (swaps.Count == 1 && swaps[0].request.size == SizeWish.Any) swaps[0].request.size = size;
        if (plan.commands.Count > 0 || selectedId == null || !SwapWords.Any(text.Contains)) return;

        plan.question = "";
        plan.notes.Clear();
        plan.commands.Add(new EditCommand
        {
            action = EditAction.Replace,
            target = selectedId,
            request = new FurnitureRequest { size = size },
            near = "",
            near2 = "",
            together = new List<string>(),
            sameCategory = true
        });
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
    // Mét. Tủ sát tường đối diện vẫn được coi là "ở chân giường"
    private const float BedFootDistance = 4f;
    private const float FrontDistance = 1.5f;

    private readonly Dictionary<string, PlacedFurniture> _items = new Dictionary<string, PlacedFurniture>();

    public string Description { get; private set; }
    public Quaternion ViewRotation { get; private set; } // hướng nhìn lúc gửi câu, chỉ lấy góc xoay ngang

    public Vector3? Mark { get; private set; }
    public PlacedFurniture Selected { get; private set; }
    public Vector3 Center { get; private set; }

    public RoomIndex(RoomContext room, EditContext context)
    {
        var selected = context.selected;
        var viewer = context.viewer;
        Mark = context.mark;
        Selected = context.selected;
        Center = room.FloorCenter();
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
                      + (viewer != null ? ", " + WhereFrom(viewer, pf) : "") + ", " + Beside(pf) + InFront(pf)
                      + (pf == selected ? " (NGƯỜI DÙNG ĐANG CHỌN MÓN NÀY)" : ""));
        }
        Description = "Loại phòng: " + room.Template.roomName + ".\n" + (lines.Count > 0 ? string.Join("\n", lines) : "(phòng trống)");
        Description += "\nĐiểm đánh dấu trên sàn: " + (Mark.HasValue ? "đã có." : "chưa có.");
    }

    public IEnumerable<PlacedFurniture> All { get { return _items.Values.Where(p => p != null && p.gameObject.activeInHierarchy); } }

    public PlacedFurniture Find(string id)
    {
        PlacedFurniture pf;
        return id != null && _items.TryGetValue(id.ToLowerInvariant(), out pf) ? pf : null;
    }

    public string IdOf(PlacedFurniture pf) { return _items.Where(p => p.Value == pf).Select(p => p.Key).FirstOrDefault(); }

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
        var near = _items.Where(p => p.Value != pf && NearbyPlacement.Gap(p.Value.box, pf.box) <= NearbyPlacement.BesideDistance)
                         .Select(p => p.Key + " " + p.Value.data.category).ToList();
        return near.Count > 0 ? "sát bên có " + string.Join(" và ", near) : "sát bên không có món nào";
    }

    // Giúp AI hiểu "cái tủ ở chân giường", "món trước cái bàn"
    private string InFront(PlacedFurniture pf)
    {
        bool bed = pf.data.category == FurnitureCategory.Bed;
        float limit = bed ? BedFootDistance : FrontDistance;
        var found = new List<KeyValuePair<float, string>>();
        foreach (var item in _items)
        {
            if (item.Value == pf) continue;
            var p = Quaternion.Inverse(pf.box.rotation) * (item.Value.FloorPosition - pf.FloorPosition);
            float reach = NearbyPlacement.Reach(item.Value.box, pf.box.rotation * new Vector3(1f, 0f, 0f));
            float gap = NearbyPlacement.Gap(item.Value.box, pf.box);
            if (p.z < pf.box.halfExtents.z || Mathf.Abs(p.x) > pf.box.halfExtents.x + reach * 0.5f || gap > limit) continue;
            found.Add(new KeyValuePair<float, string>(gap, item.Key + " " + item.Value.data.category + " cách "
                + Mathf.Max(0f, gap).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m"));
        }
        if (found.Count == 0) return "";
        return (bed ? ", phía chân giường có " : ", phía trước có ")
             + string.Join(" và ", found.OrderBy(f => f.Key).Take(2).Select(f => f.Value));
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

public class PendingReplace
{
    public PlacedFurniture old;
    public FurnitureRequest request;
    public string reason;
}

public class EditResult
{
    public int done;
    public bool markUsed;
    public List<string> lines = new List<string>();
    public string firstFailure;

    // Lệnh thay món không đủ chỗ, chỉ làm được nếu dời đồ xung quanh nên phải hỏi người dùng
    public List<PendingReplace> pending = new List<PendingReplace>();

    public void Ok(string text) { done++; lines.Add("[OK]  " + text); }
    public void Fail(string text) { lines.Add("[LỖI] " + text); if (firstFailure == null) firstFailure = text; }
}

public static class AiEditExecutor
{
    private const float DefaultMeters = 0.5f;
    private const string NoPair = "chưa rõ đặt vào giữa hai món nào.";
    private const string NoMark = "chưa có điểm đánh dấu. Hãy bấm chuột trái vào một chỗ trống trên sàn trước.";

    // Bỏ trước, thay sau, để chỗ vừa trống được dùng lại ngay. Thêm, dời, xoay thì theo thứ tự trong câu.
    public static EditResult Run(EditPlan plan, RoomIndex index, RoomContext room, FurniturePlacer placer)
    {
        var result = new EditResult();
        PlacedFurniture last = null, anchor = null, atMark = null;
        FurnitureRequest previous = null;
        string previousNear = "";
        var newDesks = new List<PlacedFurniture>(); // bàn vừa thêm mà chưa có ghế
        bool markUsed = false;
        foreach (var c in plan.commands.OrderBy(c => Mathf.Min((int)c.action, (int)EditAction.Add)))
        {
            if (c.action == EditAction.Add)
            {
                // Ghế thêm cùng câu với bàn thì mỗi bàn mới một ghế
                var desk = c.request.category == FurnitureCategory.Chair && (c.near == "last" || c.near == "")
                    && c.place != PlaceKind.Wall ? newDesks.FirstOrDefault() : null;
                if (desk != null)
                {
                    newDesks.Remove(desk);
                    last = AddBeside(c, desk, index, placer, result) ?? last;
                    continue;
                }

                // "Hai cái ghế cạnh cái bàn vừa thêm": cả hai cùng dựa vào cái bàn, không dựa vào nhau
                bool repeat = c.request == previous && c.near == previousNear;
                if (!repeat) anchor = Reference(c, last, index);
                previous = c.request;
                previousNear = c.near;

                // Nhiều món cùng vào một góc hoặc giữa phòng: các món sau đứng cạnh món trước nếu còn chỗ
                if (repeat && last != null && (c.place == PlaceKind.Corner || c.place == PlaceKind.Center))
                {
                    PlacedFurniture next;
                    string nextNote;
                    if (placer.AddNear(c.request, last, PlaceSide.Any, index.ViewRotation, out next, out nextNote))
                    {
                        result.Ok("Thêm " + next.data.furnitureName + " cạnh " + last.data.furnitureName);
                        if (FurnitureArranger.IsDesk(next)) newDesks.Add(next);
                        last = next;
                        continue;
                    }
                }

                bool useMark = c.place == PlaceKind.Mark;
                // Món đầu tiên vào điểm đánh dấu, các món sau đứng cạnh nó
                if (useMark) anchor = atMark;
                var added = Add(c, anchor, Active(c.near2, last, index), useMark && atMark == null, index, room, placer, result);
                if (useMark && atMark == null) atMark = added;
                if (added != null && FurnitureArranger.IsDesk(added)) newDesks.Add(added);
                last = added ?? last;
                continue;
            }

            if (c.action == EditAction.Distribute) { Distribute(c, index, room, placer, result); continue; }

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
                var near = Reference(c, last, index);
                if (near == pf) near = null;

                if (c.action == EditAction.Rotate) Rotate(mover, name, c, near, result);
                else if (Move(mover, name, c, near, Active(c.near2, last, index), index, result) && c.place == PlaceKind.Mark) markUsed = true;
            }
        }
        result.markUsed = markUsed || atMark != null;
        return result;
    }

    private static PlacedFurniture Active(string id, PlacedFurniture last, RoomIndex index)
    {
        var pf = id == "last" ? last : index.Find(id);
        return pf != null && pf.gameObject.activeInHierarchy ? pf : null;
    }

    private static void Distribute(EditCommand c, RoomIndex index, RoomContext room, FurniturePlacer placer, EditResult result)
    {
        var items = new[] { c.target }.Concat(c.together).Select(id => Active(id, null, index))
            .Where(p => p != null).Distinct().ToList();
        // Nói "bộ bàn ghế" thì chia theo bàn, ghế tự đi theo
        if (items.Any(FurnitureArranger.IsDesk)) items = items.Where(FurnitureArranger.IsDesk).ToList();
        // AI ghi thiếu món thì lấy mọi món cùng loại trong phòng
        if (items.Count > 0 && items.Count < 3)
        {
            var category = items[0].data.category;
            items = index.All.Where(p => p.data.category == category).ToList();
        }

        string note;
        string name = items.Count + " " + (items.Count > 0 ? items[0].data.furnitureName : "món");
        if (FurnitureArranger.Distribute(room, placer, items, out note)) result.Ok("Chia đều " + name + " (" + note + ")");
        else result.Fail("Không chia đều được " + name + ": " + note);
    }

    // Món dùng làm mốc. AI nói phía mà quên ghi mã món thì hiểu là món đang được chọn.
    private static PlacedFurniture Reference(EditCommand c, PlacedFurniture last, RoomIndex index)
    {
        var pf = Active(c.near, last, index);
        if (c.near == "" && (c.side != PlaceSide.Any || c.place == PlaceKind.Beside)
            && (c.place == PlaceKind.Beside || c.place == PlaceKind.Corner)) pf = index.Selected;
        return pf != null && pf.gameObject.activeInHierarchy ? pf : null;
    }

    private static bool ToCorner(FurnitureMover mover, EditCommand c, PlacedFurniture reference,
                                 RoomIndex index, out string note)
    {
        var side = SideOf(c);
        if (side != PlaceSide.Any && (reference != null || side == PlaceSide.Left || side == PlaceSide.Right))
            return mover.MoveToCorner(NearbyPlacement.SideDirection(reference, side, index.ViewRotation),
                                      reference, index.ViewRotation, out note);

        Vector3? wanted = null;
        if (c.direction.HasValue)
            wanted = index.ViewRotation * new Vector3(0f, 0f, c.direction.Value == MoveDirection.Closer ? -1f : 1f);
        return mover.MoveToCorner(wanted, reference, index.ViewRotation, out note);
    }

    // AI có thể ghi trái, phải vào side hoặc direction, hai cách đều hiểu như nhau
    private static PlaceSide SideOf(EditCommand c)
    {
        if (c.side != PlaceSide.Any || !c.direction.HasValue) return c.side;
        return c.direction.Value == MoveDirection.Left ? PlaceSide.Left
             : c.direction.Value == MoveDirection.Right ? PlaceSide.Right : PlaceSide.Any;
    }

    private static string BetweenName(PlacedFurniture a, PlacedFurniture b)
    {
        return a == null || b == null ? "" : " vào giữa " + a.data.furnitureName + " và " + b.data.furnitureName;
    }

    private static string CornerName(EditCommand c, PlacedFurniture reference)
    {
        var side = SideOf(c);
        string name = " vào góc phòng";
        if (side != PlaceSide.Any) name += " " + SideName(side);
        else if (c.direction.HasValue) name += " " + DirectionName(c.direction.Value);
        else if (reference != null) name += " gần";
        return reference != null ? name + " " + reference.data.furnitureName : name;
    }

    // Thử thay các món còn thiếu chỗ bằng cách dời đồ xung quanh. Phòng bị đổi thật để người dùng xem trước.
    // Trả về null nếu không món nào làm được.
    public static ChangeProposal Propose(EditResult result, RoomContext room, FurniturePlacer placer)
    {
        var proposal = new ChangeProposal();
        foreach (var p in result.pending)
        {
            string reason = p.reason;
            bool ok = p.old != null && p.old.gameObject.activeInHierarchy;
            if (ok) ok = proposal.TryReplace(p.old, placer.ReplacementsFor(p.old, p.request), room, placer, out reason);
            if (!ok) result.Fail("Giữ nguyên món cũ: " + reason);
        }
        return proposal.newItems.Count > 0 ? proposal : null;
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
        else if (placer.ReplacementsFor(pf, c.request).Count > 0)
            result.pending.Add(new PendingReplace { old = pf, request = c.request, reason = reason });
        else result.Fail("Giữ nguyên " + oldName + ": " + reason);
    }

    private static PlacedFurniture AddBeside(EditCommand c, PlacedFurniture anchor, RoomIndex index,
                                             FurniturePlacer placer, EditResult result)
    {
        PlacedFurniture added;
        string note;
        if (placer.AddNear(c.request, anchor, c.side, index.ViewRotation, out added, out note))
            result.Ok("Thêm " + added.data.furnitureName + " " + SideName(c.side) + " " + anchor.data.furnitureName
                      + (string.IsNullOrEmpty(note) ? "" : " (" + note + ")"));
        else result.Fail("Không thêm được " + c.request.category + ": " + note);
        return added;
    }

    private static PlacedFurniture Add(EditCommand c, PlacedFurniture anchor, PlacedFurniture second, bool atMark,
                                       RoomIndex index, RoomContext room, FurniturePlacer placer, EditResult result)
    {
        PlacedFurniture added = null;
        string note, where = "";
        bool ok;
        if (c.place == PlaceKind.Corner)
        {
            where = CornerName(c, anchor);
            ok = placer.AddUsing(c.request, (PlacedFurniture pf, out string n) =>
                ToCorner(new FurnitureMover(room, placer, new List<PlacedFurniture> { pf }), c, anchor, index, out n),
                out added, out note);
        }
        else if (c.place == PlaceKind.Wall && c.direction.HasValue)
        {
            where = " sát tường " + DirectionName(c.direction.Value);
            ok = placer.AddUsing(c.request, (PlacedFurniture pf, out string n) =>
                new FurnitureMover(room, placer, new List<PlacedFurniture> { pf })
                    .BackToWall(c.direction.Value, index.ViewRotation, out n), out added, out note);
        }
        else if (c.place == PlaceKind.Center)
        {
            where = " vào giữa phòng";
            ok = placer.AddAt(c.request, room.FloorCenter(), index.ViewRotation, out added, out note);
        }
        else if (c.place == PlaceKind.Between)
        {
            where = BetweenName(anchor, second);
            if (anchor == null || second == null) { ok = false; note = NoPair; }
            else ok = placer.AddUsing(c.request, (PlacedFurniture pf, out string n) =>
                new FurnitureMover(room, placer, new List<PlacedFurniture> { pf }).MoveBetween(anchor, second, out n),
                out added, out note);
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
                             PlacedFurniture second, RoomIndex index, EditResult result)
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
            case PlaceKind.Center:
                where = " ra giữa phòng";
                ok = mover.MoveToPoint(index.Center, out note);
                break;
            case PlaceKind.Between:
                if (near == null || second == null) { note = NoPair; break; }
                where = BetweenName(near, second);
                ok = mover.MoveBetween(near, second, out note);
                break;
            case PlaceKind.Wall:
                where = " sát tường" + (c.direction.HasValue ? " " + DirectionName(c.direction.Value) : "");
                ok = mover.MoveToWall(c.direction, index.ViewRotation, out note);
                break;
            case PlaceKind.Corner:
                where = CornerName(c, near);
                ok = ToCorner(mover, c, near, index, out note);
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
                ok = mover.RotateToward(near, c.degrees, out note);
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
