using System.Collections.Generic;
using System.Linq;
using UnityEngine;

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

    // ================= Đặt tự do (Manual, bàn phím, VR) =================

    // Món đầu tiên trong Catalog thuộc loại này. Sau này giao diện danh mục sẽ chọn món cụ thể.
    public FurnitureData FirstOf(FurnitureCategory category)
    {
        var matches = FurnitureSelector.Rank(_catalog.furniture, new FurnitureRequest { category = category });
        return matches.Count > 0 ? matches[0].data : null;
    }

    // Sinh một món mới để người dùng cầm và chọn chỗ. Hủy thì gọi Remove().
    public PlacedFurniture BeginNew(FurnitureData data, Vector3 position, Quaternion rotation)
    {
        var pf = FurnitureSpawner.Spawn(data, position, rotation, _room.Room.transform, MatchTier.Full);
        _room.Placed.Add(pf);
        return pf;
    }

    // Dời thử, gọi liên tục khi đang kéo. Món vẫn di chuyển dù vị trí sai, để người dùng thấy.
    public ValidationResult Preview(PlacedFurniture pf, Vector3 position, Quaternion rotation)
    {
        FurnitureSpawner.MoveTo(pf, position, rotation);
        return CheckFree(pf);
    }

    // Chốt vị trí hiện tại. Sai thì trả món về chỗ cũ. Đúng và có di chuyển thì món rời Slot.
    public ValidationResult Confirm(PlacedFurniture pf, Vector3 oldPosition, Quaternion oldRotation)
    {
        var v = CheckFree(pf);
        if (!v.ok)
        {
            FurnitureSpawner.MoveTo(pf, oldPosition, oldRotation);
            return v;
        }

        bool moved = (pf.FloorPosition - oldPosition).sqrMagnitude > 0.000001f
                     || Quaternion.Angle(pf.box.rotation, oldRotation) > 0.1f;
        if (moved) LeaveSlot(pf);
        return v;
    }

    // Dời một lần rồi chốt ngay (ví dụ: bấm phím xoay)
    public ValidationResult TryMove(PlacedFurniture pf, Vector3 position, Quaternion rotation)
    {
        var oldPosition = pf.FloorPosition;
        var oldRotation = pf.box.rotation;
        FurnitureSpawner.MoveTo(pf, position, rotation);
        return Confirm(pf, oldPosition, oldRotation);
    }

    // Các món khác cùng loại trong Catalog, bắt đầu từ món đứng ngay sau món hiện tại.
    // Bấm "thay" nhiều lần sẽ đi hết một vòng rồi quay lại món đầu.
    public List<FurnitureData> AlternativesOf(PlacedFurniture pf)
    {
        var same = _catalog.furniture
            .Where(d => d != null && d.furniturePrefab != null && d.category == pf.data.category).ToList();
        int i = same.IndexOf(pf.data);
        return same.Skip(i + 1).Concat(same.Take(Mathf.Max(0, i))).ToList();
    }

    // Thay 'old' bằng món khác tại đúng vị trí và hướng cũ.
    // Không vừa thì 'old' được giữ nguyên và replaced = null.
    public ValidationResult Replace(PlacedFurniture old, FurnitureData data, out PlacedFurniture replaced)
    {
        replaced = null;
        int index = _room.Placed.IndexOf(old);
        if (index < 0 || data == null) return ValidationResult.Fail("Không có món để thay.");

        // Tạm tắt món cũ để nó không cản món mới khi kiểm tra
        old.gameObject.SetActive(false);
        var pf = FurnitureSpawner.Spawn(data, old.FloorPosition, old.box.rotation,
                                        old.transform.parent, MatchTier.Full);
        var v = CheckFree(pf);
        if (!v.ok)
        {
            FurnitureSpawner.Discard(pf);
            old.gameObject.SetActive(true);
            return v;
        }

        // Món mới đứng thay chỗ cũ, kể cả Slot nếu có
        pf.slot = old.slot;
        _room.Placed[index] = pf;
        FurnitureSpawner.Discard(old);
        replaced = pf;
        return v;
    }

    // Đặt lại một món từ thiết kế đã lưu, đúng vị trí và góc xoay cũ.
    // Vị trí này từng hợp lệ nên vẫn đặt dù kiểm tra báo chạm, chỉ ghi cảnh báo, để không làm mất đồ.
    public PlacedFurniture Restore(SavedFurniture item, RoomBuildReport report)
    {
        var data = _catalog.FindFurniture(item.furnitureId);
        if (data == null)
        {
            report.AddFail(item.furnitureId, "Không còn trong Catalog.");
            return null;
        }

        FurnitureSlot slot = null;
        if (!string.IsNullOrEmpty(item.slotId))
            slot = _room.Slots.FirstOrDefault(s => !s.isOccupied && s.slotId == item.slotId);

        var root = _room.Room.transform;
        var pf = FurnitureSpawner.Spawn(data, root.TransformPoint(item.localPosition),
                                        root.rotation * Quaternion.Euler(0f, item.rotationY, 0f),
                                        slot != null ? slot.transform : root, MatchTier.Full);
        if (slot != null)
        {
            slot.Occupy();
            pf.slot = slot;
        }
        _room.Placed.Add(pf);

        var v = CheckFree(pf);
        if (!v.ok) report.warnings.Add("'" + data.furnitureName + "' đã đặt lại nhưng: " + v.reason);
        report.AddOk(data.category.ToString(), data, slot != null ? _room.PathOf(slot.transform) : "đặt tự do", "");
        return pf;
    }

    private ValidationResult CheckFree(PlacedFurniture pf)
    {
        var v = PlacementValidator.CheckInsideFloor(pf.box, _room.Floor);
        if (!v.ok || !_validateCollision) return v;
        return _validator.CheckCollision(pf.box, pf.gameObject);
    }

    private void LeaveSlot(PlacedFurniture pf)
    {
        if (pf.slot == null) return;
        pf.slot.Release();
        pf.slot = null;
        pf.transform.SetParent(_room.Room.transform, true);
    }
}
