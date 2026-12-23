using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Một món phải dời để nhường chỗ
public class FurnitureShift
{
    public PlacedFurniture item;
    public float distance;
}

// ============================================================
// CORE 2: Thay một món bằng món to hơn, dời các món xung quanh để nhường chỗ.
// Lớp này dời thật trong phòng. Người gọi phải hỏi ý người dùng, và khôi phục phòng nếu họ từ chối.
// Không tìm được cách thì mọi món trở về đúng chỗ cũ.
// ============================================================
public class SpaceMaker
{
    private const int MaxPlans = 12;       // số phương án khác nhau được thử
    private const float MaxDistance = 3f;  // mét, một món được dời xa nhất
    private const float ExtraShift = 0.4f; // mét, món mới được lệch thêm bấy nhiêu nếu gần chỗ cũ không được
    private const float Step = 0.1f;
    private const float Overlap = 0.02f;   // khớp với 'skin' của PlacementValidator

    private class Pose
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    private class Candidate
    {
        public Vector3 position;
        public List<PlacedFurniture> blockers;
        public float distance;
    }

    private readonly RoomContext _room;
    private readonly FurniturePlacer _placer;

    public SpaceMaker(RoomContext room, FurniturePlacer placer)
    {
        _room = room;
        _placer = placer;
    }

    public bool TryReplace(PlacedFurniture old, FurnitureData data, out PlacedFurniture replaced,
                           out List<FurnitureShift> shifts, out string reason)
    {
        shifts = new List<FurnitureShift>();
        var others = _room.Placed.Where(p => p != old).ToList();
        var start = others.ToDictionary(p => p, p => new Pose { position = p.FloorPosition, rotation = p.box.rotation });
        var origin = old.FloorPosition;
        var rotation = old.box.rotation;

        old.gameObject.SetActive(false);
        replaced = _placer.BeginNew(data, origin, rotation);

        foreach (var c in Candidates(replaced, others, origin, rotation, _placer.ShiftLimit(old, data)))
        {
            FurnitureSpawner.MoveTo(replaced, c.position, rotation);
            if (Clear(c.blockers, others))
            {
                _placer.Remove(old);
                foreach (var p in others)
                {
                    float distance = (p.FloorPosition - start[p].position).magnitude;
                    if (distance < 0.001f && Quaternion.Angle(p.box.rotation, start[p].rotation) < 0.1f) continue;
                    _placer.Confirm(p, start[p].position, start[p].rotation); // để món rời Slot đúng cách
                    shifts.Add(new FurnitureShift { item = p, distance = distance });
                }
                reason = "";
                return true;
            }
            foreach (var p in others) FurnitureSpawner.MoveTo(p, start[p].position, start[p].rotation);
        }

        _placer.Remove(replaced);
        old.gameObject.SetActive(true);
        replaced = null;
        reason = "'" + data.furnitureName + "' (" + data.width.ToString("0.00") + " x " + data.depth.ToString("0.00")
               + " m) không vừa, kể cả khi dời các món xung quanh.";
        return false;
    }

    // Các chỗ món mới đứng được nếu chỉ tính tường. Ưu tiên giữ món mới gần chỗ cũ (thường là sát tường),
    // rồi tới vướng ít món nhất. Không đẩy cái giường ra giữa phòng chỉ để khỏi dời cái bàn.
    private List<Candidate> Candidates(PlacedFurniture item, List<PlacedFurniture> others, Vector3 origin,
                                       Quaternion rotation, float limit)
    {
        foreach (var p in others) p.gameObject.SetActive(false);

        var found = new Dictionary<string, Candidate>();
        foreach (var offset in new[] { Vector3.zero }.Concat(NearbyPlacement.Ring(limit + ExtraShift)))
        {
            if (!_placer.Preview(item, origin + offset, rotation).ok) continue;

            var blockers = others.Where(p => NearbyPlacement.Gap(p.box, item.box) < -Overlap).ToList();
            // Cùng vướng những món đó thì chỉ giữ chỗ gần nhất
            string key = string.Join(",", blockers.Select(p => others.IndexOf(p).ToString()));
            if (!found.ContainsKey(key))
                found[key] = new Candidate { position = origin + offset, blockers = blockers, distance = offset.magnitude };
        }

        foreach (var p in others) p.gameObject.SetActive(true);
        return found.Values.OrderBy(c => c.distance <= limit ? 0 : 1).ThenBy(c => c.blockers.Count).ThenBy(c => c.distance).Take(MaxPlans).ToList();
    }

    // Dời từng món vướng tới chỗ trống gần nhất. Ghế sát bàn thì đi theo bàn.
    private bool Clear(List<PlacedFurniture> blockers, List<PlacedFurniture> others)
    {
        var groups = new List<List<PlacedFurniture>>();
        foreach (var b in blockers.OrderByDescending(p => p.box.halfExtents.x * p.box.halfExtents.z))
        {
            if (groups.Any(g => g.Contains(b))) continue;
            var group = new List<PlacedFurniture> { b };
            group.AddRange(FurnitureArranger.ChairsOf(b, others, group).Where(c => !groups.Any(g => g.Contains(c))));
            groups.Add(group);
        }

        // Món chưa tới lượt thì tạm tắt, để không cản món đang tìm chỗ
        var waiting = groups.SelectMany(g => g).ToList();
        foreach (var p in waiting) p.gameObject.SetActive(false);
        bool ok = true;
        foreach (var g in groups)
        {
            foreach (var p in g) p.gameObject.SetActive(true);
            if (!Relocate(g)) { ok = false; break; }
        }
        foreach (var p in waiting) p.gameObject.SetActive(true);
        return ok;
    }

    private bool Relocate(List<PlacedFurniture> group)
    {
        const int Directions = 16;
        var start = group.Select(p => p.FloorPosition).ToList();
        for (float r = Step; r <= MaxDistance; r += Step)
            for (int i = 0; i < Directions; i++)
            {
                var offset = Quaternion.Euler(0f, i * 360f / Directions, 0f) * new Vector3(r, 0f, 0f);
                for (int k = 0; k < group.Count; k++)
                    FurnitureSpawner.MoveTo(group[k], start[k] + offset, group[k].box.rotation);

                bool ok = true;
                for (int k = 0; k < group.Count && ok; k++)
                    ok = _placer.Preview(group[k], start[k] + offset, group[k].box.rotation).ok;
                if (ok) return true;
            }

        // Giữ nguyên hướng thì không còn chỗ: thử xoay lưng vào tường, chỉ với món đứng một mình
        return group.Count == 1 && _placer.MoveToFreeSpot(group[0]);
    }
}
