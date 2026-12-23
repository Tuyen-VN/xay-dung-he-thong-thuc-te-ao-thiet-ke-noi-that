using UnityEngine;

// Thẻ dữ liệu gắn lên từng món đồ đã đặt, để Core 4 (xuất JSON) và Core 5 (tương tác) quản lý.
public class PlacedFurniture : MonoBehaviour
{
    public FurnitureData data;
    public FurnitureSlot slot;
    public MatchTier tier;
    public OrientedBox box; // hộp bao hiện tại (thế giới)
    public string colors = ""; // màu người dùng đã đổi, rỗng = màu gốc. Chỉ FurniturePainter ghi vào đây.

    // Tâm đáy của món đồ, tức điểm chạm sàn
    public Vector3 FloorPosition { get { return box.center - Vector3.up * box.halfExtents.y; } }
}

// ============================================================
// CORE 3 (phần 1): Sinh prefab nội thất, căn TÂM ĐÁY lên điểm đặt.
// Mặt trước của model phải quay về +Z. Không phụ thuộc vị trí pivot của prefab.
// ============================================================
public static class FurnitureSpawner
{
    public static PlacedFurniture Spawn(FurnitureData data, Vector3 position, Quaternion rotation,
                                        Transform parent, MatchTier tier)
    {
        var go = Object.Instantiate(data.furniturePrefab);

        // Đo bounds khi đặt tại gốc, không xoay -> thu được hộp bao cục bộ chính xác
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Bounds local;
        bool hasBounds = TryGetBounds(go, out local);

        Vector3 bottomCenter = hasBounds ? new Vector3(local.center.x, local.min.y, local.center.z) : Vector3.zero;
        Vector3 worldPos = position - rotation * bottomCenter;
        go.transform.SetPositionAndRotation(worldPos, rotation);
        if (parent != null) go.transform.SetParent(parent, true);

        PlacedFurniture pf;
        if (!go.TryGetComponent(out pf)) pf = go.AddComponent<PlacedFurniture>();
        pf.data = data;
        pf.tier = tier;
        pf.box = new OrientedBox
        {
            center = worldPos + rotation * (hasBounds ? local.center : Vector3.zero),
            halfExtents = hasBounds ? local.extents : new Vector3(0.1f, 0.1f, 0.1f),
            rotation = rotation
        };
        return pf;
    }

    // Dời món đã sinh ra: đưa tâm đáy tới 'position' và cập nhật hộp bao. Không kiểm tra gì.
    public static void MoveTo(PlacedFurniture pf, Vector3 position, Quaternion rotation)
    {
        var t = pf.transform;
        // Khoảng lệch giữa pivot của prefab và tâm hộp bao, tính theo hướng của món đồ
        Vector3 pivotOffset = Quaternion.Inverse(pf.box.rotation) * (t.position - pf.box.center);

        pf.box.rotation = rotation;
        pf.box.center = position + Vector3.up * pf.box.halfExtents.y;
        t.SetPositionAndRotation(pf.box.center + rotation * pivotOffset, rotation);
    }

    // Huỷ ngay món bị loại. Tắt trước khi Destroy vì Destroy chỉ có hiệu lực cuối frame,
    // nếu không collider của món bị loại sẽ cản ứng viên kế tiếp trong cùng frame.
    public static void Discard(PlacedFurniture pf)
    {
        if (pf == null) return;
        pf.gameObject.SetActive(false);
        Object.Destroy(pf.gameObject);
    }

    private static bool TryGetBounds(GameObject go, out Bounds bounds)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        bounds = new Bounds();
        if (renderers.Length == 0) return false;
        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return true;
    }
}
