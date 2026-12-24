using System;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 3: Chọn mẫu phòng, dựng khung phòng, thu Slot, dọn phòng.
// Việc đặt nội thất do FurniturePlacer (Core 2) đảm nhiệm.
// ============================================================
public class RoomBuilder : MonoBehaviour
{
    [Header("Dữ liệu")]
    public InteriorCatalog catalog;

    [Header("Kiểm tra")]
    public PlacementValidator validator = new PlacementValidator();
    public bool validateCollision = true;

    // null khi chưa dựng phòng
    public RoomContext Current { get; private set; }
    public FurniturePlacer Placer { get; private set; }

    // Báo khi dựng phòng xong (camera, VR, giao diện lắng nghe; RoomBuilder không cần biết họ là ai)
    public event Action<RoomContext> RoomBuilt;

    // ------------------------------------------------------------------
    public RoomBuildReport Build(DesignRequest design)
    {
        Clear();
        var report = new RoomBuildReport();
        report.warnings.AddRange(design.warnings);

        if (catalog == null) { report.error = "Chưa gán InteriorCatalog."; return report; }

        int score;
        var room = FurnitureSelector.SelectRoom(catalog.rooms, design.roomTags, design.furniture, out score);
        if (room == null) { report.error = "Không tìm thấy mẫu phòng (kiểm tra roomPrefab trong catalog)."; return report; }

        report.roomId = room.roomId;
        report.roomName = room.roomName;
        if (design.roomTags.Count > 0 && score < design.roomTags.Count)
            report.warnings.Add("Mẫu phòng chỉ khớp " + score + "/" + design.roomTags.Count + " tag yêu cầu.");

        CreateRoom(room, report);

        foreach (var req in design.furniture)
            Placer.PlaceRequest(req, report);
        PlaceOutsideSlots(design, report);

        if (RoomBuilt != null) RoomBuilt(Current);
        return report;
    }

    // Món không còn Slot phù hợp thì tìm chỗ trống khác trong phòng, sau khi mọi Slot đã dùng xong
    private void PlaceOutsideSlots(DesignRequest design, RoomBuildReport report)
    {
        for (int i = 0; i < design.furniture.Count; i++)
        {
            var entry = report.entries[i];
            if (entry.success) continue;

            PlacedFurniture added;
            string note;
            if (!Placer.AddAnywhere(design.furniture[i], out added, out note)) { entry.note = note; continue; }
            entry.success = true;
            entry.furnitureId = added.data.furnitureId;
            entry.furnitureName = added.data.furnitureName;
            entry.slotPath = "chỗ trống trong phòng";
            entry.note = note;
        }
    }

    // Manual: dựng phòng trống để người dùng tự bày. Slot vẫn có nhưng không bắt buộc dùng.
    public RoomBuildReport BuildEmpty(RoomTemplateData room)
    {
        var report = new RoomBuildReport();
        if (room == null || room.roomPrefab == null) { report.error = "Mẫu phòng chưa gán roomPrefab."; return report; }

        StartRoom(room, report);
        if (RoomBuilt != null) RoomBuilt(Current);
        return report;
    }

    // Dựng lại phòng từ thiết kế đã lưu. Có lỗi thì trả về TRƯỚC khi dọn, nên phòng hiện tại không mất.
    public RoomBuildReport BuildFromSave(SavedDesign design, bool moveViewer = true)
    {
        var report = new RoomBuildReport();
        if (catalog == null) { report.error = "Chưa gán InteriorCatalog."; return report; }

        var room = catalog.FindRoom(design.roomId);
        if (room == null) { report.error = "Catalog không còn mẫu phòng '" + design.roomId + "'."; return report; }

        StartRoom(room, report);

        foreach (var item in design.furniture)
            Placer.Restore(item, report);

        // Hoàn tác thì giữ nguyên chỗ đứng của người dùng
        if (moveViewer && RoomBuilt != null) RoomBuilt(Current);
        return report;
    }

    public void Clear()
    {
        if (Current == null) return;

        // Destroy chỉ có hiệu lực cuối frame. Phải tắt trước,
        // nếu không collider của phòng cũ sẽ cản đồ mới khi dựng lại ngay.
        foreach (var pf in Current.Placed) FurnitureSpawner.Discard(pf);
        Current.Placed.Clear();

        if (Current.Room != null)
        {
            Current.Room.SetActive(false);
            Destroy(Current.Room);
        }
        Current = null;
        Placer = null;
    }

    // ------------------------------------------------------------------
    private void StartRoom(RoomTemplateData room, RoomBuildReport report)
    {
        Clear();
        report.roomId = room.roomId;
        report.roomName = room.roomName;
        CreateRoom(room, report);
    }

    // Dựng khung phòng và chuẩn bị chỗ đặt đồ. Dùng chung cho AI, Manual và Load.
    private void CreateRoom(RoomTemplateData room, RoomBuildReport report)
    {
        var instance = Instantiate(room.roomPrefab, transform.position, transform.rotation, transform);
        instance.name = "Room_" + room.roomId;

        Current = new RoomContext(instance, room);
        if (Current.Floor == null)
            report.warnings.Add("Phòng không có object 'Floor' nên không kiểm tra được đồ nằm ngoài phòng.");
        if (Current.SpawnPoint == null)
            report.warnings.Add("Phòng chưa có object 'PlayerSpawn', camera giữ nguyên vị trí.");

        CollectSlots(Current, report);
        Placer = new FurniturePlacer(Current, catalog, validator, validateCollision);
    }

    private static void CollectSlots(RoomContext ctx, RoomBuildReport report)
    {
        var root = ctx.Room.transform;
        var all = ctx.Room.GetComponentsInChildren<FurnitureSlot>().ToList();

        if (all.Any(s => s.transform == root))
            report.warnings.Add("Root của prefab phòng đang có FurnitureSlot. Hãy xoá (slot chỉ nên nằm trên object con).");
        foreach (var g in all.GroupBy(s => s.gameObject).Where(g => g.Count() > 1))
            report.warnings.Add("'" + ctx.PathOf(g.Key.transform) + "' có " + g.Count()
                                + " component FurnitureSlot. Hãy chỉ giữ 1.");

        // Khi chạy: bỏ slot ở root, gộp slot bị trùng trên cùng object
        ctx.Slots.AddRange(all.Where(s => s.transform != root)
                              .GroupBy(s => s.gameObject).Select(g => g.First()));
        foreach (var s in ctx.Slots) s.Release(); // trạng thái chỉ dùng lúc chạy
    }
}
