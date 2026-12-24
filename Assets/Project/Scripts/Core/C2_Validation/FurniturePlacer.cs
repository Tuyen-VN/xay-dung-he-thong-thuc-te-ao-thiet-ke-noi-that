using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 2: Đặt nội thất vào phòng. Nơi DUY NHẤT được chiếm hoặc nhả Slot.
// AI, bàn phím và (sau này) tay cầm VR đều gọi vào đây, không tự đặt đồ riêng.
// ============================================================
public class FurniturePlacer
{
    private const float MaxShift = 0.5f; // mét
    private const float SmallShift = 0.25f; // mét, phần xê dịch tự do khi thay món, không cần hỏi người dùng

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
    // maxShift > 0: cho xê dịch tối đa bấy nhiêu mét để vừa chỗ. Món bị dời thì rời Slot.
    public ValidationResult Replace(PlacedFurniture old, FurnitureData data, out PlacedFurniture replaced,
                                    float maxShift = 0f)
    {
        replaced = null;
        int index = _room.Placed.IndexOf(old);
        if (index < 0 || data == null) return ValidationResult.Fail("Không có món để thay.");

        // Tạm tắt món cũ để nó không cản món mới khi kiểm tra
        old.gameObject.SetActive(false);
        var pf = FurnitureSpawner.Spawn(data, old.FloorPosition, old.box.rotation,
                                        old.transform.parent, MatchTier.Full);
        // Món đang tựa lưng vào tường thì món mới cũng tựa lưng vào đó, dù to hay nhỏ hơn
        var v = StandsAgainstWall(old)
            ? Preview(pf, old.FloorPosition + old.box.rotation * new Vector3(0f, 0f, pf.box.halfExtents.z - old.box.halfExtents.z), old.box.rotation)
            : CheckFree(pf);
        if (!v.ok) v = Preview(pf, old.FloorPosition, old.box.rotation);
        bool shifted = !v.ok && maxShift > 0f && Nudge(pf, maxShift);
        if (shifted) v = ValidationResult.Ok;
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
        if (shifted) LeaveSlot(pf);
        replaced = pf;
        return v;
    }

    // Mép sau của món cách mép sàn chưa tới WallReach mét
    private bool StandsAgainstWall(PlacedFurniture pf)
    {
        const float WallReach = 0.25f;
        if (_room.Floor == null) return false;
        var behind = pf.FloorPosition - pf.box.rotation * new Vector3(0f, 0f, pf.box.halfExtents.z + WallReach);
        var p = _room.Room.transform.InverseTransformPoint(behind);
        var area = _room.FloorArea();
        return p.x < area.xMin || p.x > area.xMax || p.z < area.yMin || p.z > area.yMax;
    }

    // ================= Theo yêu cầu chỉnh sửa của AI =================

    // Thay 'old' bằng món cùng loại (hoặc loại khác nếu yêu cầu) khớp đủ phong cách, màu, chất liệu.
    // Ở đây không nới điều kiện: người dùng xin giường cổ điển mà đưa giường hiện đại thì thà giữ món cũ.
    // Ưu tiên món vừa đúng chỗ cũ. Không có thì cho xê dịch trong giới hạn của ShiftLimit.
    public bool ReplaceMatching(PlacedFurniture old, FurnitureRequest req, out PlacedFurniture replaced, out string reason)
    {
        replaced = null;
        var options = ReplacementsFor(old, req);

        reason = NoOption(req.size);
        foreach (bool shift in new[] { false, true })
            foreach (var data in options)
            {
                var v = Replace(old, data, out replaced, shift ? ShiftLimit(old, data) : 0f);
                if (v.ok) return true;
                reason = "'" + data.furnitureName + "' không vừa chỗ. " + v.reason;
            }
        return false;
    }

    // Các món có thể thay cho 'old', theo thứ tự ưu tiên
    public List<FurnitureData> ReplacementsFor(PlacedFurniture old, FurnitureRequest req)
    {
        // Không nêu tiêu chí ("đổi giường khác đi") thì đi lần lượt như phím R
        bool anyWish = req.styles.Count + req.colors.Count + req.materials.Count > 0;
        var options = !anyWish && req.category == old.data.category
            ? AlternativesOf(old)
            : FurnitureSelector.Rank(_catalog.furniture, req, d => d != old.data)
                .Where(m => m.tier == MatchTier.Full).Select(m => m.data).ToList();

        // To hơn hoặc nhỏ hơn: món có cỡ gần món cũ nhất được thử trước
        float size = SizeOf(old.data);
        if (req.size == SizeWish.Bigger)
            return options.Where(d => SizeOf(d) > size * 1.02f).OrderBy(d => SizeOf(d)).ToList();
        if (req.size == SizeWish.Smaller)
            return options.Where(d => SizeOf(d) < size * 0.98f).OrderByDescending(d => SizeOf(d)).ToList();
        return options;
    }

    public static string NoOption(SizeWish size)
    {
        return size == SizeWish.Bigger ? "Đây đã là mẫu lớn nhất trong loại này."
             : size == SizeWish.Smaller ? "Đây đã là mẫu nhỏ nhất trong loại này."
             : "Catalog không có món khác đúng yêu cầu.";
    }

    // So cỡ theo diện tích chiếm sàn. Tủ thì tính cả chiều cao.
    private static float SizeOf(FurnitureData d)
    {
        bool tall = d.category == FurnitureCategory.Wardrobe || d.category == FurnitureCategory.Cabinet;
        return d.width * d.depth * (tall ? d.height : 1f);
    }

    // Món mới to hơn món cũ thì tâm phải lùi khỏi tường thêm đúng phần to hơn đó
    public float ShiftLimit(PlacedFurniture old, FurnitureData data)
    {
        return SmallShift + Mathf.Max(0f, data.width * 0.5f - old.box.halfExtents.x)
                        + Mathf.Max(0f, data.depth * 0.5f - old.box.halfExtents.z);
    }

    // Thêm món: ưu tiên Slot trống, hết Slot thì tìm chỗ trống trong phòng.
    public bool AddAnywhere(FurnitureRequest req, out PlacedFurniture added, out string note)
    {
        var report = new RoomBuildReport();
        added = PlaceRequest(req, report);
        note = report.entries[0].note;
        if (added != null) return true;

        var matches = FurnitureSelector.Rank(_catalog.furniture, req);
        note = matches.Count == 0 ? "Catalog không có món loại này." : "Không còn chỗ trống đủ rộng.";
        foreach (var m in matches)
        {
            added = BeginNew(m.data, _room.Room.transform.position, _room.Room.transform.rotation);
            if (MoveToFreeSpot(added)) { note = m.Note; return true; }
            Remove(added);
        }
        added = null;
        return false;
    }

    // Thêm món cạnh một món đang có. Không đủ chỗ thì báo lý do, không tự đặt sang nơi khác.
    public bool AddNear(FurnitureRequest req, PlacedFurniture target, PlaceSide side, Quaternion viewRotation,
                        out PlacedFurniture added, out string note)
    {
        var matches = FurnitureSelector.Rank(_catalog.furniture, req);
        note = matches.Count == 0 ? "Catalog không có món loại này."
                                  : "Cạnh '" + target.data.furnitureName + "' không đủ chỗ trống.";
        foreach (var m in matches)
        {
            added = BeginNew(m.data, target.FloorPosition, target.box.rotation);
            foreach (var pose in NearbyPlacement.Poses(target, added, side, viewRotation))
                if (Preview(added, pose.position, pose.rotation).ok) { note = m.Note; return true; }
            Remove(added);
        }
        added = null;
        return false;
    }

    // Thêm món vào điểm người dùng đánh dấu. Không vừa thì xê dịch tối đa MaxShift mét, vẫn không được thì báo lý do.
    public bool AddAt(FurnitureRequest req, Vector3 point, Quaternion viewRotation,
                      out PlacedFurniture added, out string note)
    {
        var matches = FurnitureSelector.Rank(_catalog.furniture, req);
        note = "Catalog không có món loại này.";
        string firstReason = null;
        foreach (var m in matches)
        {
            added = BeginNew(m.data, point, _room.Room.transform.rotation);
            var rotation = PointPlacement.PreferredRotation(_room, added, point,
                                                            PointPlacement.TowardViewer(_room, viewRotation));

            // Thử hướng hợp lý nhất trước, rồi tới hướng xoay ngang
            for (int turn = 0; turn < 2; turn++)
            {
                var r = Quaternion.Euler(0f, turn * 90f, 0f) * rotation;
                var v = Preview(added, point, r);
                if (firstReason == null) firstReason = v.reason;
                if (v.ok || Nudge(added, MaxShift))
                {
                    float shift = (added.FloorPosition - point).magnitude;
                    note = (m.Note + (shift > 0.01f ? " Lệch " + shift.ToString("0.00") + " m để vừa chỗ." : "")).Trim();
                    return true;
                }
            }
            Remove(added);
        }
        if (firstReason != null) note = "Chỗ đó không đủ rộng. " + firstReason;
        added = null;
        return false;
    }

    // Cách chọn chỗ cho món mới. Trả về false kèm lý do nếu không đặt được.
    public delegate bool PlaceAction(PlacedFurniture pf, out string note);

    // Thêm món rồi để 'place' đưa nó tới chỗ cần đặt, ví dụ góc phòng
    public bool AddUsing(FurnitureRequest req, PlaceAction place, out PlacedFurniture added, out string note)
    {
        note = "Catalog không có món loại này.";
        foreach (var m in FurnitureSelector.Rank(_catalog.furniture, req))
        {
            added = BeginNew(m.data, _room.Room.transform.position, _room.Room.transform.rotation);
            if (place(added, out note))
            {
                note = (m.Note + " " + note).Trim();
                return true;
            }
            Remove(added);
        }
        added = null;
        return false;
    }

    // Tìm chỗ trống: lưng dựa tường, xa các món khác nhất. Không có thì tìm ở giữa phòng.
    public bool MoveToFreeSpot(PlacedFurniture pf)
    {
        const float Step = 0.25f;
        const float WallGap = 0.13f; // tường lấn vào trong mép sàn tới 12 cm
        if (_room.Floor == null) return CheckFree(pf).ok;

        var area = _room.FloorArea();
        float minX = area.xMin, maxX = area.xMax, minZ = area.yMin, maxZ = area.yMax;
        float halfW = pf.box.halfExtents.x, back = pf.box.halfExtents.z + WallGap;

        bool found = false;
        float bestDistance = 0f;
        Vector3 bestPosition = Vector3.zero;
        float bestYaw = 0f;

        for (int wall = 0; wall < 4; wall++)
        {
            bool alongX = wall < 2; // 0: tường -Z, 1: tường +Z, 2: tường -X, 3: tường +X
            float yaw = wall == 0 ? 0f : wall == 1 ? 180f : wall == 2 ? 90f : 270f;
            float from = (alongX ? minX : minZ) + halfW + WallGap;
            float to = (alongX ? maxX : maxZ) - halfW - WallGap;
            for (float t = from; t <= to; t += Step)
            {
                var p = wall == 0 ? new Vector3(t, 0f, minZ + back)
                      : wall == 1 ? new Vector3(t, 0f, maxZ - back)
                      : wall == 2 ? new Vector3(minX + back, 0f, t)
                                  : new Vector3(maxX - back, 0f, t);
                if (!TryPose(pf, p, yaw)) continue;

                float d = DistanceToOthers(pf);
                if (found && d <= bestDistance) continue;
                found = true;
                bestDistance = d;
                bestPosition = p;
                bestYaw = yaw;
            }
        }
        if (found) return TryPose(pf, bestPosition, bestYaw);

        for (float x = minX + Step; x < maxX; x += Step)
            for (float z = minZ + Step; z < maxZ; z += Step)
                if (TryPose(pf, new Vector3(x, 0f, z), 0f) || TryPose(pf, new Vector3(x, 0f, z), 90f)) return true;
        return false;
    }

    // Xê dịch món tới chỗ trống gần nhất quanh vị trí hiện tại, giữ nguyên hướng
    private bool Nudge(PlacedFurniture pf, float maxShift)
    {
        var start = pf.FloorPosition;
        var rotation = pf.box.rotation;
        foreach (var offset in NearbyPlacement.Ring(maxShift))
            if (Preview(pf, start + offset, rotation).ok) return true;
        return false;
    }

    private bool TryPose(PlacedFurniture pf, Vector3 localPosition, float yaw)
    {
        var root = _room.Room.transform;
        return Preview(pf, root.TransformPoint(localPosition), root.rotation * Quaternion.Euler(0f, yaw, 0f)).ok;
    }

    private float DistanceToOthers(PlacedFurniture pf)
    {
        float min = float.MaxValue;
        foreach (var other in _room.Placed)
            if (other != pf) min = Mathf.Min(min, (other.FloorPosition - pf.FloorPosition).magnitude);
        return min;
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
        if (!string.IsNullOrEmpty(item.colors)) FurniturePainter.Apply(pf, item.colors);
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
