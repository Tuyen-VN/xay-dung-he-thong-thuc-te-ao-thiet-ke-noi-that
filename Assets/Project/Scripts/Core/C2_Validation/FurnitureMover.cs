using System;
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
    private const float SquareSnap = 15f;   // độ
    private const float WallSearch = 0.24f; // mét, dò từ mép sàn vào để tìm mặt trong của tường
    private const float OwnCorner = 1.8f;   // mét, món cách góc dưới mức này thì coi như đang đứng ở góc đó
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
        if (room >= 0.25f) return Cancel("Có đồ khác chắn phía đó.", out note);

        Cancel("", out note); // trả về đúng chỗ cũ
        note = "vốn đã sát tường";
        return true;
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

    // Đưa vào một góc phòng, lưng dựa vào một trong hai bức tường.
    // wanted: phía người dùng muốn, null là góc nào cũng được.
    // reference: món dùng làm mốc ("góc bên trái cái giường này"), null thì tính từ giữa phòng.
    public bool MoveToCorner(Vector3? wanted, PlacedFurniture reference, Quaternion viewRotation, out string note)
    {
        if (_room.Floor == null) return Cancel(NoFloor, out note);

        var walls = Walls();
        var corners = new List<Vector3[]>();
        for (int i = 0; i < 4; i++) corners.Add(new[] { walls[i], walls[(i + 1) % 4] });

        var center = Vector3.zero;
        foreach (var c in corners) center += CornerPoint(c) * 0.25f;

        // Góc mà món làm mốc đang đứng thì không tính
        if (reference != null)
        {
            corners.Sort((a, b) => Distance(CornerPoint(a), reference.FloorPosition)
                                   .CompareTo(Distance(CornerPoint(b), reference.FloorPosition)));
            if (Distance(CornerPoint(corners[0]), reference.FloorPosition) < OwnCorner) corners.RemoveAt(0);
        }

        var origin = reference != null ? reference.FloorPosition : center;
        if (wanted.HasValue)
            corners.RemoveAll(c => Vector3.Dot((CornerPoint(c) - origin).normalized, wanted.Value) < 0.25f);
        if (corners.Count == 0) return Cancel("Không có góc phòng nào ở phía đó.", out note);

        // Có phía và có mốc: góc nằm đúng phía đó nhất. Còn lại: góc gần nhất, bằng nhau thì chọn góc trước mắt.
        var from = reference != null ? origin : _start[0].position;
        var ahead = viewRotation * new Vector3(0f, 0f, 1f);
        Func<Vector3[], float> score = c => wanted.HasValue && reference != null
            ? -Vector3.Dot((CornerPoint(c) - origin).normalized, wanted.Value)
            : Distance(CornerPoint(c), from) - 0.1f * Vector3.Dot((CornerPoint(c) - center).normalized, ahead);
        corners.Sort((a, b) => score(a).CompareTo(score(b)));

        string reason = null;
        foreach (var c in corners)
        {
            // Đang dựa lưng vào tường nào trong hai tường thì giữ nguyên hướng đó
            var rotations = new List<Quaternion> { BackTo(c[0]), BackTo(c[1]) };
            if (Quaternion.Angle(rotations[1], _start[0].rotation) < 1f) rotations.Reverse();
            foreach (var r in rotations)
                if (TryCorner(c[0], c[1], r, ref reason)) return Commit("", out note);
        }
        return Cancel((wanted.HasValue ? "Góc phòng phía đó không đủ chỗ trống." : "Các góc phòng đều không đủ chỗ trống.")
                      + " " + reason, out note);
    }

    private Vector3 CornerPoint(Vector3[] walls)
    {
        return _start[0].position + walls[0] * ToEdge(walls[0]) + walls[1] * ToEdge(walls[1]);
    }

    private static float Distance(Vector3 a, Vector3 b) { return (a - b).magnitude; }

    // Tường dày vào trong mép sàn vài cm, nên nhích dần ra tới khi không còn chạm
    private bool TryCorner(Vector3 a, Vector3 b, Quaternion rotation, ref string reason)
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

        // Lý do lấy ở vị trí đã lùi khỏi tường, để báo món đang chắn chứ không báo bức tường
        if (reason == null) reason = Try(corner - (a + b) * (WallSearch * 0.6f), rotation).reason;
        return false;
    }

    public bool MoveNear(PlacedFurniture target, PlaceSide side, Quaternion viewRotation, out string note)
    {
        if (_group.Contains(target)) return Cancel("Không thể đặt món cạnh chính nó.", out note);
        foreach (var pose in NearbyPlacement.Poses(target, Main, side, viewRotation))
            if (Try(pose.position, pose.rotation).ok) return Commit("", out note);
        return Cancel("Cạnh '" + target.data.furnitureName + "' không đủ chỗ trống.", out note);
    }

    // Vào chính giữa hai món, không tự lệch sang bên nào
    public bool MoveBetween(PlacedFurniture a, PlacedFurniture b, out string note)
    {
        if (a == b || _group.Contains(a) || _group.Contains(b)) return Cancel("Cần hai món khác nhau để đặt vào giữa.", out note);

        float space, need;
        string reason = null;
        foreach (var pose in NearbyPlacement.Between(a, b, Main, out space, out need))
        {
            var v = Try(pose.position, pose.rotation);
            if (v.ok) return Commit("", out note);
            if (reason == null) reason = v.reason;
        }
        return Cancel(space < need ? "Khoảng trống ở giữa rộng " + Meters(Mathf.Max(0f, space)) + ", món này cần " + Meters(need) + "."
                                   : reason, out note);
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
        return Cancel("Chỗ đó không đủ rộng. " + reason, out note);
    }

    // Góc dương: theo chiều kim đồng hồ khi nhìn từ trên xuống
    public bool Rotate(float degrees, out string note)
    {
        return RotateTo(_start[0].rotation * Quaternion.Euler(0f, degrees, 0f), out note);
    }

    // Quay mặt trước về phía một món khác.
    // degrees = 0: quay tới khi nhìn vào món đó. Khác 0: chỉ quay đúng số độ đó, về phía món đó.
    public bool RotateToward(PlacedFurniture target, float degrees, out string note)
    {
        if (_group.Contains(target)) return Cancel("Không thể quay về chính nó.", out note);

        float from = _start[0].rotation.eulerAngles.y;
        float to = PointPlacement.Toward(target, _start[0].position).eulerAngles.y;

        // Hai món gần như thẳng hàng thì quay vuông góc với tường, không để lệch vài độ
        if (degrees == 0f)
        {
            float root = _room.Room.transform.eulerAngles.y;
            float square = root + Mathf.Round((to - root) / 90f) * 90f;
            if (Mathf.Abs(Mathf.DeltaAngle(to, square)) < SquareSnap) to = square;
        }
        float turn = Mathf.DeltaAngle(from, to);
        if (Mathf.Abs(turn) < 0.5f)
        {
            Cancel("", out note);
            note = "vốn đã hướng về phía đó";
            return true;
        }

        // Còn ít hơn số độ yêu cầu thì dừng lại khi đã nhìn thẳng vào món đó, không quay lố
        bool reached = degrees == 0f || Mathf.Abs(degrees) >= Mathf.Abs(turn);
        if (!reached) turn = Mathf.Sign(turn) * Mathf.Abs(degrees);

        if (!RotateTo(Quaternion.Euler(0f, from + turn, 0f), out note)) return false;
        note = (Mathf.Abs(turn).ToString("0.#") + " độ " + (turn > 0f ? "theo" : "ngược") + " chiều kim đồng hồ"
                + (reached && degrees != 0f ? ", đã hướng thẳng vào món đó" : "") + (note == "" ? "" : ". " + note));
        return true;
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
