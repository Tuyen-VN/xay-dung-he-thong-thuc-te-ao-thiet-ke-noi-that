using System.Collections.Generic;
using UnityEngine;

// Hướng dời theo mắt người dùng
public enum MoveDirection { Left, Right, Away, Closer }

// ============================================================
// CORE 2: Dời và xoay món đang có theo yêu cầu (AI, sau này là VR).
// Nhận một nhóm món: món đầu là món chính, các món sau giữ nguyên vị trí so với nó (bàn kèm ghế).
// Không hợp lệ thì cả nhóm trở về chỗ cũ. Việc nhả Slot vẫn do FurniturePlacer làm.
// ============================================================
public class FurnitureMover
{
    private const float MaxShift = 0.5f;    // mét, xê dịch tối đa để vừa chỗ
    private const float WallSearch = 0.24f; // mét, dò từ mép sàn vào để tìm mặt trong của tường
    private const string NoFloor = "Phòng chưa có object 'Floor'.";

    private struct Pose
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    private readonly RoomContext _room;
    private readonly FurniturePlacer _placer;
    private readonly List<PlacedFurniture> _group;
    private readonly List<Pose> _start = new List<Pose>();

    private PlacedFurniture Main { get { return _group[0]; } }

    public FurnitureMover(RoomContext room, FurniturePlacer placer, List<PlacedFurniture> group)
    {
        _room = room;
        _placer = placer;
        _group = group;
        foreach (var pf in group) _start.Add(new Pose { position = pf.FloorPosition, rotation = pf.box.rotation });
    }

    // Các hàm dưới trả về true nếu dời được. note là lý do khi thất bại, hoặc ghi chú khi thành công.

    public bool MoveBy(MoveDirection direction, float distance, Quaternion viewRotation, out string note)
    {
        var dir = WorldDirection(direction, viewRotation);
        var v = Try(_start[0].position + dir * distance, _start[0].rotation);
        if (v.ok) return Commit("", out note);

        // Cho người dùng biết còn dời được bao xa về phía đó
        float free = 0f;
        for (float d = 0.05f; d < distance; d += 0.05f)
        {
            if (!Try(_start[0].position + dir * d, _start[0].rotation).ok) break;
            free = d;
        }
        return Cancel(v.reason + (free > 0f ? " Phía đó chỉ còn trống khoảng " + Meters(free) + "."
                                            : " Phía đó không còn chỗ trống."), out note);
    }

    // direction = null: bức tường gần nhất. Giữ nguyên hướng quay của món.
    public bool MoveToWall(MoveDirection? direction, Quaternion viewRotation, out string note)
    {
        if (_room.Floor == null) return Cancel(NoFloor, out note);

        Vector3 dir = Vector3.zero;
        float room = float.MaxValue; // khoảng cách từ mép món tới mép sàn
        if (direction.HasValue)
        {
            dir = WorldDirection(direction.Value, viewRotation);
            room = ToEdge(dir) - NearbyPlacement.Reach(Main.box, dir);
        }
        else
            foreach (var d in Walls())
            {
                float distance = ToEdge(d) - NearbyPlacement.Reach(Main.box, d);
                if (distance < room) { room = distance; dir = d; }
            }

        // Đi từ tường ngược về chỗ cũ, dừng ở vị trí hợp lệ đầu tiên
        for (float t = Mathf.Max(0f, room); t > 0f; t -= 0.01f)
            if (Try(_start[0].position + dir * t, _start[0].rotation).ok)
                return Commit(room - t > 0.25f ? "Vướng đồ nên còn cách tường " + Meters(room - t) + "." : "", out note);
        return Cancel(room < 0.25f ? "Món này đã sát tường." : "Có đồ khác chắn phía đó.", out note);
    }

    // Đặt món mới dựa lưng vào bức tường ở phía 'direction', trượt dọc tường tới khi có chỗ trống
    public bool BackToWall(MoveDirection direction, Quaternion viewRotation, out string note)
    {
        if (_room.Floor == null) return Cancel(NoFloor, out note);

        var dir = WorldDirection(direction, viewRotation);
        var rotation = BackTo(dir);
        var along = rotation * new Vector3(1f, 0f, 0f);
        float room = ToEdge(dir) - Main.box.halfExtents.z;
        for (float s = 0f; s <= 4f; s += 0.2f)
            foreach (float side in new[] { s, -s })
                for (float gap = 0f; gap <= WallSearch; gap += 0.02f)
                    if (Try(_start[0].position + along * side + dir * (room - gap), rotation).ok) return Commit("", out note);
        return Cancel("Bức tường đó không còn chỗ trống.", out note);
    }

    // direction = null: góc gần nhất còn trống. Món luôn dựa lưng vào một trong hai bức tường.
    public bool MoveToCorner(MoveDirection? direction, Quaternion viewRotation, out string note)
    {
        if (_room.Floor == null) return Cancel(NoFloor, out note);

        var walls = Walls();
        var corners = new List<Vector3[]>();
        for (int i = 0; i < 4; i++) corners.Add(new[] { walls[i], walls[(i + 1) % 4] });
        if (direction.HasValue)
        {
            var wanted = WorldDirection(direction.Value, viewRotation);
            corners.RemoveAll(c => Vector3.Dot(c[0], wanted) < 0.5f && Vector3.Dot(c[1], wanted) < 0.5f);
        }
        corners.Sort((a, b) => (ToEdge(a[0]) + ToEdge(a[1])).CompareTo(ToEdge(b[0]) + ToEdge(b[1])));

        foreach (var c in corners)
        {
            // Đang dựa lưng vào tường nào trong hai tường thì giữ nguyên hướng đó
            var rotations = new List<Quaternion> { BackTo(c[0]), BackTo(c[1]) };
            if (Quaternion.Angle(rotations[1], _start[0].rotation) < 1f) rotations.Reverse();
            foreach (var r in rotations)
                if (TryCorner(c[0], c[1], r)) return Commit("", out note);
        }
        return Cancel(direction.HasValue ? "Các góc phía đó không đủ chỗ trống." : "Các góc phòng đều không đủ chỗ trống.", out note);
    }

    // Tường dày vào trong mép sàn vài cm, nên nhích dần ra tới khi không còn chạm
    private bool TryCorner(Vector3 a, Vector3 b, Quaternion rotation)
    {
        var box = Main.box;
        box.rotation = rotation;
        var corner = _start[0].position + a * (ToEdge(a) - NearbyPlacement.Reach(box, a))
                                        + b * (ToEdge(b) - NearbyPlacement.Reach(box, b));
        const float Step = 0.02f;
        int steps = (int)(WallSearch / Step);
        for (int sum = 0; sum <= 2 * steps; sum++)
            for (int i = Mathf.Max(0, sum - steps); i <= Mathf.Min(sum, steps); i++)
                if (Try(corner - a * (i * Step) - b * ((sum - i) * Step), rotation).ok) return true;
        return false;
    }

    public bool MoveNear(PlacedFurniture target, PlaceSide side, Quaternion viewRotation, out string note)
    {
        if (_group.Contains(target)) return Cancel("Không thể đặt món cạnh chính nó.", out note);
        foreach (var pose in NearbyPlacement.Poses(target, Main, side, viewRotation))
            if (Try(pose.position, pose.rotation).ok) return Commit("", out note);
        return Cancel("Cạnh '" + target.data.furnitureName + "' không đủ chỗ trống.", out note);
    }

    public bool MoveToPoint(Vector3 point, out string note)
    {
        var rotation = _start[0].rotation;
        // Tới gần bàn hoặc tường thì xoay cho hợp, ở giữa phòng thì giữ hướng cũ
        var preferred = PointPlacement.PreferredRotation(_room, Main, point, rotation);
        string reason = null;
        foreach (var r in new[] { preferred, rotation })
        {
            var v = Try(point, r);
            if (reason == null) reason = v.reason;
            if (v.ok) return Commit("", out note);
            if (Nudge(point, r)) return Commit(ShiftNote(point), out note);
        }
        return Cancel("Chỗ đánh dấu không đủ rộng. " + reason, out note);
    }

    // Góc dương: theo chiều kim đồng hồ khi nhìn từ trên xuống
    public bool Rotate(float degrees, out string note)
    {
        return RotateTo(_start[0].rotation * Quaternion.Euler(0f, degrees, 0f), out note);
    }

    // Quay mặt trước về phía một món khác, vuông góc với món đó
    public bool RotateToFace(PlacedFurniture target, out string note)
    {
        if (_group.Contains(target)) return Cancel("Không thể quay về chính nó.", out note);
        return RotateTo(PointPlacement.Facing(target, _start[0].position), out note);
    }

    private bool RotateTo(Quaternion rotation, out string note)
    {
        var position = _start[0].position;
        var v = Try(position, rotation);
        if (v.ok) return Commit("", out note);
        return Nudge(position, rotation) ? Commit(ShiftNote(position), out note) : Cancel(v.reason, out note);
    }

    // ------------------------------------------------------------ Dùng chung
    // Đưa món chính tới vị trí mới, cả nhóm đi theo, rồi kiểm tra từng món
    private ValidationResult Try(Vector3 position, Quaternion rotation)
    {
        var turn = rotation * Quaternion.Inverse(_start[0].rotation);
        var poses = new Pose[_group.Count];
        for (int i = 0; i < _group.Count; i++)
        {
            poses[i].position = position + turn * (_start[i].position - _start[0].position);
            poses[i].rotation = turn * _start[i].rotation;
            FurnitureSpawner.MoveTo(_group[i], poses[i].position, poses[i].rotation);
        }
        // Dời hết rồi mới kiểm tra, để các món trong nhóm không cản nhau ở vị trí cũ
        for (int i = 0; i < _group.Count; i++)
        {
            var v = _placer.Preview(_group[i], poses[i].position, poses[i].rotation);
            if (!v.ok) return v;
        }
        return ValidationResult.Ok;
    }

    private bool Nudge(Vector3 position, Quaternion rotation)
    {
        foreach (var offset in NearbyPlacement.Ring(MaxShift))
            if (Try(position + offset, rotation).ok) return true;
        return false;
    }

    private bool Commit(string text, out string note)
    {
        for (int i = 0; i < _group.Count; i++) _placer.Confirm(_group[i], _start[i].position, _start[i].rotation);
        note = text;
        return true;
    }

    private bool Cancel(string reason, out string note)
    {
        for (int i = 0; i < _group.Count; i++)
            FurnitureSpawner.MoveTo(_group[i], _start[i].position, _start[i].rotation);
        note = reason;
        return false;
    }

    // Làm tròn theo trục của phòng, để "sang trái" luôn song song với tường
    private Vector3 WorldDirection(MoveDirection direction, Quaternion viewRotation)
    {
        float yaw = direction == MoveDirection.Right ? 90f : direction == MoveDirection.Closer ? 180f
                  : direction == MoveDirection.Left ? 270f : 0f;
        var root = _room.Room.transform;
        float view = Mathf.Round((viewRotation.eulerAngles.y - root.eulerAngles.y) / 90f) * 90f;
        return root.rotation * Quaternion.Euler(0f, view + yaw, 0f) * new Vector3(0f, 0f, 1f);
    }

    // Bốn hướng tới bốn bức tường, xếp theo vòng để hai hướng liền nhau là một góc phòng
    private Vector3[] Walls()
    {
        var walls = new Vector3[4];
        for (int i = 0; i < 4; i++)
            walls[i] = _room.Room.transform.rotation * Quaternion.Euler(0f, i * 90f, 0f) * new Vector3(0f, 0f, 1f);
        return walls;
    }

    // Hướng quay để lưng món dựa vào bức tường ở phía dir
    private Quaternion BackTo(Vector3 dir)
    {
        var root = _room.Room.transform.rotation;
        var d = Quaternion.Inverse(root) * dir;
        float yaw = d.z > 0.5f ? 180f : d.z < -0.5f ? 0f : d.x > 0.5f ? 270f : 90f;
        return root * Quaternion.Euler(0f, yaw, 0f);
    }

    // Khoảng cách từ tâm món (lúc chưa dời) tới mép sàn ở phía dir
    private float ToEdge(Vector3 dir)
    {
        var root = _room.Room.transform;
        var area = _room.FloorArea();
        var p = root.InverseTransformPoint(_start[0].position);
        var d = Quaternion.Inverse(root.rotation) * dir;
        return d.x > 0.5f ? area.xMax - p.x : d.x < -0.5f ? p.x - area.xMin
             : d.z > 0.5f ? area.yMax - p.z : p.z - area.yMin;
    }

    private string ShiftNote(Vector3 wanted)
    {
        return "Lệch " + Meters((Main.FloorPosition - wanted).magnitude) + " để vừa chỗ.";
    }

    private static string Meters(float value) { return value.ToString("0.00") + " m"; }
}
