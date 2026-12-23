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
