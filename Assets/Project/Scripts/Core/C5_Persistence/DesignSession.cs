using System;
using UnityEngine;

// ============================================================
// CORE 5: Điều phối lưu, tải, xóa bản ghi thiết kế.
// Bàn phím, giao diện và VR đều gọi vào đây. DesktopInteraction tự thêm nếu chưa có.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class DesignSession : MonoBehaviour
{
    private const string NamePrefix = "Thiết kế ";

    private RoomBuilder _builder;

    private void Awake() { _builder = GetComponent<RoomBuilder>(); }

    // Các hàm dưới đây trả về câu thông báo cho người dùng.

    // Luôn tạo bản ghi mới, không đụng tới các bản đã lưu
    public string SaveNew()
    {
        if (_builder.Current == null) return "Chưa có phòng để lưu.";

        var design = Capture(_builder.Current, NextName());
        string id, error;
        if (!DesignStorage.TryAdd(design, out id, out error)) return error;
        return "Đã lưu '" + design.designName + "' (" + design.furniture.Count + " món).";
    }

    // Bản ghi lỗi hoặc thiếu mẫu phòng thì phòng hiện tại được giữ nguyên
    public string Load(string id)
    {
        SavedDesign design;
        string error;
        if (!DesignStorage.TryLoad(id, out design, out error)) return error;

        var report = _builder.BuildFromSave(design);
        if (report.HasError) return "Không tải được: " + report.error;

        Debug.Log("[Design]\n" + report.Summary());
        string text = "Đã tải '" + design.designName + "' (" + report.OkCount() + "/" + report.entries.Count + " món).";
        return report.FailCount() > 0 ? text + " Xem Console để biết món bị thiếu." : text;
    }

    public string Delete(DesignRecord record)
    {
        string error;
        if (!DesignStorage.TryDelete(record.id, out error)) return error;
        return "Đã xóa bản ghi '" + (record.design != null ? record.design.designName : record.id) + "'.";
    }

    // "Thiết kế N", N lớn hơn mọi số đang có
    private static string NextName()
    {
        int max = 0;
        foreach (var r in DesignStorage.List())
        {
            int n;
            if (r.design != null && r.design.designName != null && r.design.designName.StartsWith(NamePrefix)
                && int.TryParse(r.design.designName.Substring(NamePrefix.Length), out n) && n > max) max = n;
        }
        return NamePrefix + (max + 1);
    }

    private static SavedDesign Capture(RoomContext room, string name)
    {
        var root = room.Room.transform;
        var design = new SavedDesign
        {
            schemaVersion = SavedDesign.CurrentVersion,
            designName = name,
            savedAt = DateTime.Now.ToString("s"),
            roomId = room.Template.roomId
        };
        foreach (var pf in room.Placed)
        {
            design.furniture.Add(new SavedFurniture
            {
                furnitureId = pf.data.furnitureId,
                category = pf.data.category.ToString(),
                furnitureName = pf.data.furnitureName,
                slotId = pf.slot != null ? pf.slot.slotId : "",
                localPosition = root.InverseTransformPoint(pf.FloorPosition),
                rotationY = (Quaternion.Inverse(root.rotation) * pf.box.rotation).eulerAngles.y
            });
        }
        return design;
    }
}
