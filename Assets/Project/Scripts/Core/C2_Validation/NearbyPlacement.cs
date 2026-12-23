using System.Collections.Generic;
using UnityEngine;

// Phía muốn đặt so với một món đang có. Any: "cạnh", "gần", để hệ thống tự chọn phía hợp lý.
// Left, Right tính theo hướng người dùng đang nhìn. Front, Behind tính theo mặt trước của món đó.
public enum PlaceSide { Any, Front, Behind, Left, Right }

public struct PlacePose
{
    public Vector3 position; // tâm đáy
    public Quaternion rotation;
}

// ============================================================
// CORE 2: Tính các vị trí "cạnh món X", vị trí hợp lý nhất đứng trước.
// Chỉ tính hình học. Kiểm tra tường và va chạm là việc của FurniturePlacer.
// ============================================================
public static class NearbyPlacement
{
    public const float BesideDistance = 0.3f; // mét, khoảng hở để coi là "ở sát bên nhau"
    private const float SeatGap = 0.15f; // ghế với bàn, giống bộ bàn ghế trong mẫu phòng
    private const float SideGap = 0.06f; // hai món đặt sát nhau
    private const float Step = 0.1f;

    private static readonly Vector3 Forward = new Vector3(0f, 0f, 1f);
    private static readonly Vector3 Back = new Vector3(0f, 0f, -1f);
    private static readonly Vector3 PlusX = new Vector3(1f, 0f, 0f);
    private static readonly Vector3 MinusX = new Vector3(-1f, 0f, 0f);

    public static IEnumerable<PlacePose> Poses(PlacedFurniture target, PlacedFurniture item,
                                               PlaceSide side, Quaternion viewRotation)
    {
        // Ghế đặt cạnh bàn thì quay mặt vào bàn và ưu tiên phía trước. Món khác thì cùng hướng với món kia.
        bool seat = item.data.category == FurnitureCategory.Chair
                    && (target.data.category == FurnitureCategory.Desk || target.data.category == FurnitureCategory.Table);
        float gap = seat ? SeatGap : SideGap;
        var sides = Sides(target, side, seat, viewRotation);

        // Lượt 1: sát bên. Lượt 2: nới ra tối đa khoảng 0.5 m.
        for (int pass = 0; pass < 2; pass++)
            foreach (var dir in sides)
                for (int g = pass == 0 ? 0 : 2; g <= (pass == 0 ? 1 : 5); g++)
                    foreach (var pose in Along(target, item, dir, gap + g * Step, seat, pass == 0 ? 0f : 0.25f))
                        yield return pose;
    }

    // Các vị trí chính giữa khoảng trống của hai món, thẳng lưng với chúng nếu chúng cùng hướng.
    // space là bề rộng khoảng trống, need là bề rộng món cần đặt vào.
    public static List<PlacePose> Between(PlacedFurniture a, PlacedFurniture b, PlacedFurniture item,
                                          out float space, out float need)
    {
        // Tính trong hệ tọa độ của món a: khoảng trống nằm theo trục nào rộng hơn thì đặt theo trục đó
        var inverse = Quaternion.Inverse(a.box.rotation);
        var toB = inverse * (b.FloorPosition - a.FloorPosition);
        float gapX = Mathf.Abs(toB.x) - a.box.halfExtents.x - Reach(b.box, a.box.rotation * PlusX);
        float gapZ = Mathf.Abs(toB.z) - a.box.halfExtents.z - Reach(b.box, a.box.rotation * Forward);
        bool onX = gapX >= gapZ;
        space = onX ? gapX : gapZ;

        bool sameWay = Quaternion.Angle(a.box.rotation, b.box.rotation) < 1f;
        var rotation = sameWay ? a.box.rotation : item.box.rotation;
        var turned = item.box;
        turned.rotation = rotation;
        need = 2f * Reach(turned, a.box.rotation * (onX ? PlusX : Forward));

        float sign = (onX ? toB.x : toB.z) < 0f ? -1f : 1f;
        float middle = sign * ((onX ? a.box.halfExtents.x : a.box.halfExtents.z) + space * 0.5f);
        // Ngang hàng: hai món cùng hướng thì thẳng lưng, còn lại thì chính giữa
        float across = onX && sameWay ? Mathf.Max(-a.box.halfExtents.z, toB.z - b.box.halfExtents.z) + item.box.halfExtents.z
                                      : (onX ? toB.z : toB.x) * 0.5f;

        var poses = new List<PlacePose>();
        for (float s = 0f; s <= 0.501f; s += 0.05f)
            foreach (float side in new[] { s, -s })
            {
                var offset = onX ? new Vector3(middle, 0f, across + side) : new Vector3(across + side, 0f, middle);
                poses.Add(new PlacePose { position = a.FloorPosition + a.box.rotation * offset, rotation = rotation });
            }
        return poses;
    }

    // Các vị trí nằm về phía 'dir' của món đích, trượt dọc theo cạnh đó
    private static IEnumerable<PlacePose> Along(PlacedFurniture target, PlacedFurniture item, Vector3 dir,
                                                float gap, bool faceTarget, float extraSlide)
    {
        bool onX = Mathf.Abs(dir.x) > 0.5f;
        float yaw = !faceTarget ? 0f : dir.z > 0.5f ? 180f : dir.z < -0.5f ? 0f : dir.x > 0.5f ? 270f : 90f;
        bool quarter = faceTarget && onX; // xoay 90 độ thì bề rộng và bề sâu đổi chỗ

        Vector3 t = target.box.halfExtents, h = item.box.halfExtents;
        float itemX = quarter ? h.z : h.x, itemZ = quarter ? h.x : h.z;
        float distance = (onX ? t.x + itemX : t.z + itemZ) + gap;
        float limit = Mathf.Abs(onX ? t.z - itemZ : t.x - itemX);

        // Hai món đứng cạnh nhau thì thẳng hàng phần lưng, các trường hợp khác thì giữa cạnh
        float preferred = onX && !faceTarget ? itemZ - t.z : 0f;

        var slides = new List<float> { preferred };
        for (float s = -limit - extraSlide; s <= limit + extraSlide + 0.001f; s += Step) slides.Add(s);
        slides.Sort((a, b) => Mathf.Abs(a - preferred).CompareTo(Mathf.Abs(b - preferred)));

        foreach (float s in slides)
        {
            var offset = dir * distance + (onX ? new Vector3(0f, 0f, s) : new Vector3(s, 0f, 0f));
            yield return new PlacePose
            {
                position = target.FloorPosition + target.box.rotation * offset,
                rotation = target.box.rotation * Quaternion.Euler(0f, yaw, 0f)
            };
        }
    }

    private static List<Vector3> Sides(PlacedFurniture target, PlaceSide side, bool seat, Quaternion viewRotation)
    {
        if (side == PlaceSide.Front) return new List<Vector3> { Forward };
        if (side == PlaceSide.Behind) return new List<Vector3> { Back };
        if (side == PlaceSide.Any)
            return seat ? new List<Vector3> { Forward, PlusX, MinusX, Back }
                        : new List<Vector3> { PlusX, MinusX, Forward, Back };

        // Trái, phải: các cạnh của món đích hướng về phía đó, sát hướng nhất đứng trước.
        // Nhìn chéo thì có thể có hai cạnh, cạnh đầu vướng tường thì thử cạnh sau.
        var wanted = SideDirection(target, side, viewRotation);
        var sides = new List<Vector3> { PlusX, MinusX, Forward, Back };
        sides.RemoveAll(d => Vector3.Dot(target.box.rotation * d, wanted) < 0.5f);
        sides.Sort((a, b) => Vector3.Dot(target.box.rotation * b, wanted)
                             .CompareTo(Vector3.Dot(target.box.rotation * a, wanted)));
        return sides;
    }

    // Hướng trong phòng ứng với một phía của món đích. Không gọi với Any.
    public static Vector3 SideDirection(PlacedFurniture target, PlaceSide side, Quaternion viewRotation)
    {
        switch (side)
        {
            case PlaceSide.Front: return target.box.rotation * Forward;
            case PlaceSide.Behind: return target.box.rotation * Back;
            case PlaceSide.Left: return viewRotation * MinusX;
            default: return viewRotation * PlusX;
        }
    }

    // Các độ lệch quanh một điểm, từ gần ra xa, dùng để tìm chỗ trống gần nhất
    public static IEnumerable<Vector3> Ring(float maxShift)
    {
        const float RingStep = 0.05f;
        const int Directions = 16;
        for (float r = RingStep; r <= maxShift + 0.001f; r += RingStep)
            for (int i = 0; i < Directions; i++)
                yield return Quaternion.Euler(0f, i * 360f / Directions, 0f) * new Vector3(r, 0f, 0f);
    }

    // Khoảng hở trên mặt sàn giữa hai món, xấp xỉ. Số âm: đang chồng lên nhau.
    public static float Gap(OrientedBox a, OrientedBox b)
    {
        float gap = float.MinValue;
        var between = b.center - a.center;
        foreach (var axis in new[] { a.rotation * PlusX, a.rotation * Forward, b.rotation * PlusX, b.rotation * Forward })
            gap = Mathf.Max(gap, Mathf.Abs(Vector3.Dot(between, axis)) - Reach(a, axis) - Reach(b, axis));
        return gap;
    }

    // Bề rộng một nửa của hộp theo hướng axis
    public static float Reach(OrientedBox box, Vector3 axis)
    {
        return box.halfExtents.x * Mathf.Abs(Vector3.Dot(box.rotation * PlusX, axis))
             + box.halfExtents.z * Mathf.Abs(Vector3.Dot(box.rotation * Forward, axis));
    }
}
