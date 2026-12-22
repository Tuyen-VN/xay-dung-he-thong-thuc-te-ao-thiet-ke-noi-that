using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 3 (phần 2): Bộ dựng phòng độc lập.
// Luồng: chọn phòng (Core 1) -> dựng khung phòng -> thu slot ->
//   với từng yêu cầu: lọc ứng viên (Core 1) -> kiểm tra slot (Core 2) -> sinh đồ (Core 3)
//   -> kiểm tra va chạm 3D (Core 2) -> đạt thì khoá slot, không đạt thì thử món/slot khác.
// ============================================================
public class RoomBuilder : MonoBehaviour
{
    [Header("Dữ liệu")]
    public InteriorCatalog catalog;

    [Header("Kiểm tra")]
    public PlacementValidator validator = new PlacementValidator();
    public bool validateCollision = true;

    public GameObject RoomInstance { get; private set; }
    public IReadOnlyList<PlacedFurniture> Placed { get { return _placed; } }

    private readonly List<PlacedFurniture> _placed = new List<PlacedFurniture>();

    // ------------------------------------------------------------------
    public RoomBuildReport Build(DesignRequest design)
    {
        Clear();
        var report = new RoomBuildReport();
        report.warnings.AddRange(design.warnings);

        if (catalog == null) { report.error = "Chưa gán InteriorCatalog."; return report; }

        int score;
        var room = FurnitureSelector.SelectRoom(catalog.rooms, design.roomTags, out score);
        if (room == null) { report.error = "Không tìm thấy mẫu phòng (kiểm tra roomPrefab trong catalog)."; return report; }

        report.roomId = room.roomId;
        report.roomName = room.roomName;
        if (design.roomTags.Count > 0 && score < design.roomTags.Count)
            report.warnings.Add("Mẫu phòng chỉ khớp " + score + "/" + design.roomTags.Count + " tag yêu cầu.");

        RoomInstance = Instantiate(room.roomPrefab, transform.position, transform.rotation, transform);
        RoomInstance.name = "Room_" + room.roomId;

        var slots = CollectSlots(RoomInstance, report);

        foreach (var req in design.furniture)
            PlaceRequest(req, slots, report);

        return report;
    }

    public void Clear()
    {
        foreach (var pf in _placed) FurnitureSpawner.Discard(pf);
        _placed.Clear();

        if (RoomInstance != null)
        {
            RoomInstance.SetActive(false);
            Destroy(RoomInstance);
        }
        RoomInstance = null;
    }
    
    // ------------------------------------------------------------------
    private List<FurnitureSlot> CollectSlots(GameObject room, RoomBuildReport report)
    {
        var all = room.GetComponentsInChildren<FurnitureSlot>().ToList();

        if (all.Any(s => s.transform == room.transform))
            report.warnings.Add("Root của prefab phòng đang có FurnitureSlot. Hãy xoá (slot chỉ nên nằm trên object con).");
        foreach (var g in all.GroupBy(s => s.gameObject).Where(g => g.Count() > 1))
            report.warnings.Add("'" + PathOf(g.Key.transform, room.transform) + "' có " + g.Count()
                                + " component FurnitureSlot. Hãy chỉ giữ 1.");

        // Khi chạy: bỏ slot ở root, gộp slot bị trùng trên cùng object
        var slots = all.Where(s => s.transform != room.transform)
                       .GroupBy(s => s.gameObject).Select(g => g.First()).ToList();
        foreach (var s in slots) s.isOccupied = false; // trạng thái chỉ dùng lúc chạy
        return slots;
    }

    private void PlaceRequest(FurnitureRequest req, List<FurnitureSlot> slots, RoomBuildReport report)
    {
        var candidates = slots.Where(s =>
            !s.isOccupied &&
            s.allowedCategory == req.category &&
            (string.IsNullOrEmpty(req.slotId) || s.slotId == req.slotId)).ToList();

        string cat = req.category.ToString();
        if (candidates.Count == 0)
        {
            report.AddFail(cat, "Không còn slot phù hợp.");
            return;
        }

        string lastReason = "";
        foreach (var slot in candidates)
        {
            // Core 1 lọc + Core 2 (CheckSlot) loại món không vừa slot
            var matches = FurnitureSelector.Rank(catalog.furniture, req,
                d => PlacementValidator.CheckSlot(slot, d).ok);

            if (matches.Count == 0)
            {
                lastReason = FurnitureSelector.Diagnose(catalog.furniture, req, slot);
                continue;
            }

            foreach (var m in matches)
            {
                var pf = FurnitureSpawner.Spawn(m.data, slot.transform.position, slot.transform.rotation,
                                                slot.transform, m.tier);

                if (validateCollision)
                {
                    var v = validator.CheckCollision(pf.box, pf.gameObject);
                    if (!v.ok)
                    {
                        lastReason = "'" + m.data.furnitureName + "' bị loại: " + v.reason;
                        FurnitureSpawner.Discard(pf); // báo lại Core 1: thử phương án thay thế
                        continue;
                    }
                }

                slot.isOccupied = true;
                pf.slot = slot;
                _placed.Add(pf);
                report.AddOk(cat, m.data, PathOf(slot.transform, RoomInstance.transform), m.Note);
                return;
            }
        }

        report.AddFail(cat, string.IsNullOrEmpty(lastReason) ? "Không đặt được." : lastReason);
    }

    private static string PathOf(Transform t, Transform root)
    {
        var path = t.name;
        while (t != root && t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }
}