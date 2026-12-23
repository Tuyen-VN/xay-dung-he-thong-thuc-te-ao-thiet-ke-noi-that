using System;
using UnityEngine;

// Hộp bao có hướng (Oriented Bounding Box) của một món đồ trong không gian thế giới
public struct OrientedBox
{
    public Vector3 center;
    public Vector3 halfExtents;
    public Quaternion rotation;
}

public struct ValidationResult
{
    public bool ok;
    public string reason;

    public static ValidationResult Ok { get { return new ValidationResult { ok = true, reason = "" }; } }
    public static ValidationResult Fail(string reason) { return new ValidationResult { ok = false, reason = reason }; }
}

// ============================================================
// CORE 2: Kiểm tra điều kiện.
//   1) CheckSlot      : đúng loại slot, slot còn trống, vừa kích thước 2D (rộng x sâu)
//   2) CheckCollision : va chạm 3D thật với tường, cửa, đồ xung quanh (Physics.OverlapBox)
// Core 5 (tương tác VR) sau này cũng gọi lại class này để báo hợp lệ theo thời gian thực.
// ============================================================
[Serializable]
public class PlacementValidator
{
    [Tooltip("Layer của vật cản: tường, cửa, nội thất đã đặt. Sàn nên nằm layer KHÁC hoặc để mặc định (đã có lift tránh sàn).")]
    public LayerMask obstacleMask = ~0;

    [Tooltip("Thu nhỏ hộp kiểm tra (m) để đồ đặt sát tường không bị tính là va chạm.")]
    public float skin = 0.02f;

    [Tooltip("Nâng đáy hộp kiểm tra lên (m) để không chạm collider sàn.")]
    public float floorLift = 0.03f;

    private static readonly Collider[] Buffer = new Collider[64];

    // ---- 1) Slot ----
    public static ValidationResult CheckSlot(FurnitureSlot slot, FurnitureData d)
    {
        if (slot == null || d == null) return ValidationResult.Fail("Thiếu slot hoặc dữ liệu nội thất.");
        if (slot.isOccupied) return ValidationResult.Fail("Slot đã có đồ.");
        if (slot.allowedCategory != d.category)
            return ValidationResult.Fail("Slot chỉ nhận loại " + slot.allowedCategory + ".");

        // maxWidth/maxDepth <= 0 nghĩa là không giới hạn
        bool okW = slot.maxWidth <= 0f || d.width <= slot.maxWidth + 0.001f;
        bool okD = slot.maxDepth <= 0f || d.depth <= slot.maxDepth + 0.001f;
        if (!okW || !okD)
            return ValidationResult.Fail("Kích thước " + d.width + "x" + d.depth + " vượt slot "
                                         + slot.maxWidth + "x" + slot.maxDepth + ".");
        return ValidationResult.Ok;
    }

    // ---- 1b) Nằm trọn trong sàn phòng (dùng cho đặt tự do) ----
    // Cần thiết vì phía ngoài tường không có vật cản, chỉ kiểm tra va chạm thì đồ vẫn lọt ra ngoài.
    public static ValidationResult CheckInsideFloor(OrientedBox box, Renderer floor)
    {
        if (floor == null) return ValidationResult.Ok;

        var area = floor.localBounds;
        for (int i = 0; i < 4; i++)
        {
            var corner = box.center + box.rotation * new Vector3(
                (i & 1) == 0 ? -box.halfExtents.x : box.halfExtents.x, 0f,
                (i & 2) == 0 ? -box.halfExtents.z : box.halfExtents.z);
            var p = floor.transform.InverseTransformPoint(corner);
            if (p.x < area.min.x || p.x > area.max.x || p.z < area.min.z || p.z > area.max.z)
                return ValidationResult.Fail("Nằm ngoài phòng.");
        }
        return ValidationResult.Ok;
    }

    // ---- 2) Va chạm 3D ----
    // 'self' là đối tượng đang kiểm tra: collider thuộc self bị bỏ qua.
    public ValidationResult CheckCollision(OrientedBox box, GameObject self)
    {
        // Collider mới Instantiate/di chuyển chưa chắc đã được đồng bộ vào physics -> ép đồng bộ
        Physics.SyncTransforms();

        float bottom = box.center.y - box.halfExtents.y + floorLift;
        float top = box.center.y + box.halfExtents.y - skin;
        if (top <= bottom) top = bottom + 0.01f;

        var center = new Vector3(box.center.x, (top + bottom) * 0.5f, box.center.z);
        var half = new Vector3(
            Mathf.Max(0.01f, box.halfExtents.x - skin),
            (top - bottom) * 0.5f,
            Mathf.Max(0.01f, box.halfExtents.z - skin));

        int n = Physics.OverlapBoxNonAlloc(center, half, Buffer, box.rotation,
                                           obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Buffer[i];
            if (c == null) continue;
            if (self != null && c.transform.IsChildOf(self.transform)) continue;

            // Báo tên món cho dễ hiểu thay vì tên object như 'Desk_01(Clone)'
            var other = c.GetComponentInParent<PlacedFurniture>();
            return ValidationResult.Fail("Va chạm với '" + (other != null ? other.data.furnitureName : c.name) + "'.");
        }
        return ValidationResult.Ok;
    }
}
