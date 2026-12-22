using System.Linq;

// ============================================================
// CORE 2: Đặt nội thất vào phòng. Nơi DUY NHẤT được chiếm hoặc nhả Slot.
// AI, bàn phím và (sau này) tay cầm VR đều gọi vào đây, không tự đặt đồ riêng.
// ============================================================
public class FurniturePlacer
{
    private readonly RoomContext _room;
    private readonly InteriorCatalog _catalog;
    private readonly PlacementValidator _validator;
    private readonly bool _validateCollision;

    public FurniturePlacer(RoomContext room, InteriorCatalog catalog,
                           PlacementValidator validator, bool validateCollision)
    {
        _room = room;
        _catalog = catalog;
        _validator = validator;
        _validateCollision = validateCollision;
    }

    // Đặt một món theo yêu cầu của AI: thử lần lượt từng Slot, trong mỗi Slot thử từng món phù hợp.
    public PlacedFurniture PlaceRequest(FurnitureRequest req, RoomBuildReport report)
    {
        var candidates = _room.Slots.Where(s =>
            !s.isOccupied &&
            s.allowedCategory == req.category &&
            (string.IsNullOrEmpty(req.slotId) || s.slotId == req.slotId)).ToList();

        string cat = req.category.ToString();
        if (candidates.Count == 0)
        {
            report.AddFail(cat, "Không còn slot phù hợp.");
            return null;
        }

        string lastReason = "";
        foreach (var slot in candidates)
        {
            // Lọc theo yêu cầu + loại món không vừa slot
            var matches = FurnitureSelector.Rank(_catalog.furniture, req,
                d => PlacementValidator.CheckSlot(slot, d).ok);

            if (matches.Count == 0)
            {
                lastReason = FurnitureSelector.Diagnose(_catalog.furniture, req, slot);
                continue;
            }

            foreach (var m in matches)
            {
                var pf = FurnitureSpawner.Spawn(m.data, slot.transform.position, slot.transform.rotation,
                                                slot.transform, m.tier);

                if (_validateCollision)
                {
                    var v = _validator.CheckCollision(pf.box, pf.gameObject);
                    if (!v.ok)
                    {
                        lastReason = "'" + m.data.furnitureName + "' bị loại: " + v.reason;
                        FurnitureSpawner.Discard(pf); // thử phương án thay thế
                        continue;
                    }
                }

                slot.Occupy();
                pf.slot = slot;
                _room.Placed.Add(pf);
                report.AddOk(cat, m.data, _room.PathOf(slot.transform), m.Note);
                return pf;
            }
        }

        report.AddFail(cat, string.IsNullOrEmpty(lastReason) ? "Không đặt được." : lastReason);
        return null;
    }

    // Xóa một món khỏi phòng. Nếu món đang nằm trong Slot thì Slot được nhả để dùng lại.
    public bool Remove(PlacedFurniture pf)
    {
        if (pf == null || !_room.Placed.Remove(pf)) return false;

        if (pf.slot != null) pf.slot.Release();
        FurnitureSpawner.Discard(pf);
        return true;
    }
}
