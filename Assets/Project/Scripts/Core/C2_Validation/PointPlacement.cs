using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 2: Chọn hướng quay cho món đặt vào một điểm trên sàn.
// Chỉ tính hình học. Kiểm tra tường và va chạm là việc của FurniturePlacer.
// ============================================================
public static class PointPlacement
{
    private const float DeskReach = 0.8f; // ghế cách bàn dưới mức này thì quay vào bàn
    private const float WallReach = 0.6f; // món cách tường dưới mức này thì dựa lưng vào tường

    // Thứ tự ưu tiên: ghế quay vào bàn, lưng dựa tường. Không gần bàn hay tường thì dùng 'otherwise'.
    public static Quaternion PreferredRotation(RoomContext room, PlacedFurniture item,
                                               Vector3 point, Quaternion otherwise)
    {
        var root = room.Room.transform;
        if (item.data.category == FurnitureCategory.Chair)
        {
            var desk = NearestDesk(room.Placed, item, point);
            if (desk != null) return Facing(desk, point);
        }

        if (room.Floor == null) return otherwise;
        var floor = room.FloorArea();
        var p = root.InverseTransformPoint(point);
        float yaw = 0f, nearest = p.z - floor.yMin; // tường -Z
        if (floor.yMax - p.z < nearest) { nearest = floor.yMax - p.z; yaw = 180f; }
        if (p.x - floor.xMin < nearest) { nearest = p.x - floor.xMin; yaw = 90f; }
        if (floor.xMax - p.x < nearest) { nearest = floor.xMax - p.x; yaw = 270f; }
        if (nearest <= item.box.halfExtents.z + WallReach) return root.rotation * Quaternion.Euler(0f, yaw, 0f);
        return otherwise;
    }

    // Mặt trước quay về phía người dùng, làm tròn theo trục của phòng
    public static Quaternion TowardViewer(RoomContext room, Quaternion viewRotation)
    {
        var root = room.Room.transform;
        float toViewer = Mathf.Round((viewRotation.eulerAngles.y - root.eulerAngles.y + 180f) / 90f) * 90f;
        return root.rotation * Quaternion.Euler(0f, toViewer, 0f);
    }

    private static PlacedFurniture NearestDesk(List<PlacedFurniture> placed, PlacedFurniture item, Vector3 point)
    {
        PlacedFurniture best = null;
        float bestDistance = DeskReach;
        foreach (var pf in placed)
        {
            if (pf == item) continue;
            if (pf.data.category != FurnitureCategory.Desk && pf.data.category != FurnitureCategory.Table) continue;

            var p = Quaternion.Inverse(pf.box.rotation) * (point - pf.FloorPosition);
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - pf.box.halfExtents.x);
            float dz = Mathf.Max(0f, Mathf.Abs(p.z) - pf.box.halfExtents.z);
            float distance = new Vector3(dx, 0f, dz).magnitude;
            if (distance > bestDistance) continue;
            bestDistance = distance;
            best = pf;
        }
        return best;
    }

    // Hướng để đứng ở 'point' mà nhìn về một món. Với bàn thì vuông góc với cạnh bàn, với món khác thì nhìn thẳng vào nó.
    public static Quaternion Toward(PlacedFurniture target, Vector3 point)
    {
        if (target.data.category == FurnitureCategory.Desk || target.data.category == FurnitureCategory.Table)
            return Facing(target, point);

        var d = target.FloorPosition - point;
        return Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
    }

    // Hướng quay mặt vào cạnh gần nhất của một món, luôn vuông góc với món đó
    public static Quaternion Facing(PlacedFurniture desk, Vector3 point)
    {
        var p = Quaternion.Inverse(desk.box.rotation) * (point - desk.FloorPosition);
        float outX = Mathf.Abs(p.x) - desk.box.halfExtents.x, outZ = Mathf.Abs(p.z) - desk.box.halfExtents.z;
        float yaw = outZ >= outX ? (p.z > 0f ? 180f : 0f) : (p.x > 0f ? 270f : 90f);
        return desk.box.rotation * Quaternion.Euler(0f, yaw, 0f);
    }
}
