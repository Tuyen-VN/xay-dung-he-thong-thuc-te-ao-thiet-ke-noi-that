using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 2: Chia đều khoảng cách giữa nhiều món đang xếp thành hàng.
// Giữ nguyên hai món ngoài cùng, chỉ dời các món ở giữa. Ghế sát bàn thì đi theo bàn của nó.
// Không hợp lệ thì tất cả trở về chỗ cũ.
// ============================================================
public static class FurnitureArranger
{
    private const float RowTolerance = 0.3f; // mét, lệch ngang quá mức này thì không còn là một hàng thẳng

    private class Member
    {
        public PlacedFurniture item;
        public Vector3 start;
        public Vector3 shift;
    }

    public static bool Distribute(RoomContext room, FurniturePlacer placer, List<PlacedFurniture> anchors, out string note)
    {
        if (anchors.Count < 3)
        {
            note = "cần ít nhất 3 món để chia đều.";
            return false;
        }

        // Trục của hàng: trục phòng mà các món trải dài nhất
        var rotation = room.Room.transform.rotation;
        Vector3 x = rotation * new Vector3(1f, 0f, 0f), z = rotation * new Vector3(0f, 0f, 1f);
        bool alongX = Spread(anchors, x) >= Spread(anchors, z);
        Vector3 axis = alongX ? x : z, across = alongX ? z : x;

        var row = anchors.OrderBy(a => At(a, axis)).ToList();
        PlacedFurniture first = row[0], last = row[row.Count - 1];

        // Khoảng hở giữa hai mép kề nhau, không phải giữa hai tâm, nên món to nhỏ khác nhau vẫn đều
        float free = At(last, axis) - Half(last, axis) - At(first, axis) - Half(first, axis);
        for (int i = 1; i < row.Count - 1; i++) free -= 2f * Half(row[i], axis);
        float gap = free / (row.Count - 1);
        if (gap < 0f)
        {
            note = "hai món ngoài cùng quá gần nhau, thiếu " + Meters(-free) + ". Hãy dời chúng ra xa hơn.";
            return false;
        }

        var members = new List<Member>();
        float edge = At(first, axis) + Half(first, axis);
        for (int i = 1; i < row.Count - 1; i++)
        {
            float target = edge + gap + Half(row[i], axis);
            edge = target + Half(row[i], axis);
            var shift = axis * (target - At(row[i], axis));
            members.Add(new Member { item = row[i], start = row[i].FloorPosition, shift = shift });
            foreach (var chair in ChairsOf(row[i], room.Placed, anchors))
                members.Add(new Member { item = chair, start = chair.FloorPosition, shift = shift });
        }

        // Dời hết rồi mới kiểm tra, để các món không cản nhau ở vị trí cũ
        foreach (var m in members) FurnitureSpawner.MoveTo(m.item, m.start + m.shift, m.item.box.rotation);
        foreach (var m in members)
        {
            var v = placer.Preview(m.item, m.start + m.shift, m.item.box.rotation);
            if (v.ok) continue;
            foreach (var other in members) FurnitureSpawner.MoveTo(other.item, other.start, other.item.box.rotation);
            note = "'" + m.item.data.furnitureName + "' ở giữa bị vướng. " + v.reason;
            return false;
        }
        foreach (var m in members) placer.Confirm(m.item, m.start, m.item.box.rotation);

        note = "mỗi khoảng " + Meters(gap);
        if (Spread(row, across) > RowTolerance) note += ", nhưng các món chưa thẳng hàng";
        return true;
    }

    // Ghế thuộc về cái bàn gần nó nhất, và chỉ khi đang ở sát bàn
    public static IEnumerable<PlacedFurniture> ChairsOf(PlacedFurniture desk, List<PlacedFurniture> placed,
                                                         List<PlacedFurniture> anchors)
    {
        if (!IsDesk(desk)) return Enumerable.Empty<PlacedFurniture>();
        return placed.Where(c => c.data.category == FurnitureCategory.Chair && !anchors.Contains(c)
            && NearbyPlacement.Gap(c.box, desk.box) <= NearbyPlacement.BesideDistance
            && placed.Where(IsDesk).OrderBy(d => (d.FloorPosition - c.FloorPosition).magnitude).First() == desk).ToList();
    }

    public static bool IsDesk(PlacedFurniture pf)
    {
        return pf.data.category == FurnitureCategory.Desk || pf.data.category == FurnitureCategory.Table;
    }

    private static float At(PlacedFurniture pf, Vector3 axis) { return Vector3.Dot(pf.FloorPosition, axis); }
    private static float Half(PlacedFurniture pf, Vector3 axis) { return NearbyPlacement.Reach(pf.box, axis); }

    private static float Spread(List<PlacedFurniture> items, Vector3 axis)
    {
        return items.Max(a => At(a, axis)) - items.Min(a => At(a, axis));
    }

    private static string Meters(float value) { return value.ToString("0.00") + " m"; }
}
