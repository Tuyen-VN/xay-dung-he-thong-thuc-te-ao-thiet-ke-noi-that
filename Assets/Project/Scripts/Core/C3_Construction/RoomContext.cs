using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 3: Trạng thái của căn phòng hiện tại.
// RoomBuilder tạo ra khi dựng phòng; FurniturePlacer (Core 2) đọc và cập nhật.
// Nhờ vậy danh sách Slot không bị mất sau khi dựng xong.
// ============================================================
public class RoomContext
{
    public readonly GameObject Room;
    public readonly RoomTemplateData Template;
    public readonly List<FurnitureSlot> Slots = new List<FurnitureSlot>();
    public readonly List<PlacedFurniture> Placed = new List<PlacedFurniture>();

    // Lấy theo tên object trong prefab phòng. Có thể null nếu prefab chưa có.
    public readonly Renderer Floor;      // object "Floor": giới hạn vùng được đặt đồ
    public readonly Transform SpawnPoint; // object "PlayerSpawn": chỗ đứng ban đầu, +Z là hướng nhìn

    public RoomContext(GameObject room, RoomTemplateData template)
    {
        Room = room;
        Template = template;

        var children = room.GetComponentsInChildren<Transform>();
        var floor = children.FirstOrDefault(t => t.name == "Floor");
        if (floor != null) Floor = floor.GetComponent<Renderer>();
        SpawnPoint = children.FirstOrDefault(t => t.name == "PlayerSpawn");
    }

    // Hình chữ nhật sàn trong tọa độ của phòng: x là trục X, y là trục Z. Chỉ gọi khi Floor khác null.
    public Rect FloorArea()
    {
        var root = Room.transform;
        var a = root.InverseTransformPoint(Floor.transform.TransformPoint(Floor.localBounds.min));
        var b = root.InverseTransformPoint(Floor.transform.TransformPoint(Floor.localBounds.max));
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
    }

    // Kéo một điểm vào trong phòng, cách mép sàn ít nhất 'margin' mét. Giữ nguyên độ cao.
    public Vector3 KeepInside(Vector3 point, float margin)
    {
        if (Floor == null) return point;
        var root = Room.transform;
        var p = root.InverseTransformPoint(point);
        var area = FloorArea();
        if (area.width > margin * 2f) p.x = Mathf.Clamp(p.x, area.xMin + margin, area.xMax - margin);
        if (area.height > margin * 2f) p.z = Mathf.Clamp(p.z, area.yMin + margin, area.yMax - margin);
        return root.TransformPoint(p);
    }

    // Một bước đi từ 'from' tới 'to': không xuyên tường, không xuyên đồ, đi chéo thì trượt dọc theo mép.
    // Món nào đang bao quanh chỗ đứng sẵn (vừa đặt lên người dùng) thì bỏ qua, để không bị kẹt.
    // ignore: món đang cầm. minTop: chỉ chặn các món có đỉnh cao hơn mức này.
    public Vector3 Step(Vector3 from, Vector3 to, float wallMargin, float radius, PlacedFurniture ignore, float minTop)
    {
        to = KeepInside(to, wallMargin);
        var solid = Placed.Where(p => p != null && p != ignore && p.gameObject.activeInHierarchy
            && p.box.center.y + p.box.halfExtents.y > minTop && !Covers(p.box, from, radius)).ToList();

        var p1 = to;
        for (int i = 0; i < 3; i++)
            foreach (var item in solid) p1 = PushOut(item.box, p1, radius);
        p1 = KeepInside(p1, wallMargin);
        if (!solid.Any(s => Covers(s.box, p1, radius))) return p1;

        // Kẹt ở góc giữa hai món hoặc giữa món và tường: thử đi theo từng trục, không được thì đứng yên
        foreach (var p2 in new[] { new Vector3(to.x, to.y, from.z), new Vector3(from.x, to.y, to.z) })
            if (!solid.Any(s => Covers(s.box, p2, radius))) return p2;
        return new Vector3(from.x, to.y, from.z);
    }

    // Người dùng (hình tròn bán kính 'radius') có chạm vào món này không, nhìn từ trên xuống
    private static bool Covers(OrientedBox box, Vector3 point, float radius)
    {
        const float Skin = 0.001f;
        var p = Quaternion.Inverse(box.rotation) * (point - box.center);
        return Mathf.Abs(p.x) < box.halfExtents.x + radius - Skin && Mathf.Abs(p.z) < box.halfExtents.z + radius - Skin;
    }

    // Đẩy điểm ra khỏi món theo cạnh gần nhất
    private static Vector3 PushOut(OrientedBox box, Vector3 point, float radius)
    {
        if (!Covers(box, point, radius)) return point;
        var p = Quaternion.Inverse(box.rotation) * (point - box.center);
        float x = box.halfExtents.x + radius, z = box.halfExtents.z + radius;
        if (x - Mathf.Abs(p.x) < z - Mathf.Abs(p.z)) p.x = p.x < 0f ? -x : x;
        else p.z = p.z < 0f ? -z : z;
        var result = box.center + box.rotation * p;
        result.y = point.y;
        return result;
    }

    // Tâm mặt sàn, dùng cho yêu cầu "giữa phòng"
    public Vector3 FloorCenter()
    {
        if (Floor == null) return Room.transform.position;
        var area = FloorArea();
        return Room.transform.TransformPoint(new Vector3((area.xMin + area.xMax) * 0.5f, 0f, (area.yMin + area.yMax) * 0.5f));
    }

    // Đường dẫn trong Hierarchy tính từ phòng, dùng cho báo cáo. Ví dụ: Room_room_01/SlotMaker/Bed_01
    public string PathOf(Transform t)
    {
        var root = Room.transform;
        var path = t.name;
        while (t != root && t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }
}
