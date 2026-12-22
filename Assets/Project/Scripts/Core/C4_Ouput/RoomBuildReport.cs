using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

[Serializable]
public class PlacementEntry
{
    public string category;
    public bool success;
    public string furnitureId;
    public string furnitureName;
    public string slotPath;
    public string note; // ghi chú nới lỏng điều kiện, hoặc lý do thất bại
}

// ============================================================
// Báo cáo kết quả dựng phòng (nền cho Core 4: hiển thị UI + xuất JSON).
// ============================================================
[Serializable]
public class RoomBuildReport
{
    public string roomId;
    public string roomName;
    public string error; // lỗi nghiêm trọng khiến không dựng được phòng
    public List<PlacementEntry> entries = new List<PlacementEntry>();
    public List<string> warnings = new List<string>();

    public bool HasError { get { return !string.IsNullOrEmpty(error); } }
    public int OkCount() { return entries.Count(e => e.success); }
    public int FailCount() { return entries.Count(e => !e.success); }

    public void AddOk(string category, FurnitureData d, string slotPath, string note)
    {
        entries.Add(new PlacementEntry
        {
            category = category,
            success = true,
            furnitureId = d.furnitureId,
            furnitureName = d.furnitureName,
            slotPath = slotPath,
            note = note
        });
    }

    public void AddFail(string category, string reason)
    {
        entries.Add(new PlacementEntry { category = category, success = false, note = reason });
    }

    public string ToJson(bool pretty = true) { return JsonUtility.ToJson(this, pretty); }

    public string Summary()
    {
        var sb = new StringBuilder();
        if (HasError) return "LỖI: " + error;
        sb.AppendLine("Phòng: " + roomName + " (" + roomId + ")");
        sb.AppendLine("Đã đặt " + OkCount() + "/" + entries.Count + " món.");
        foreach (var e in entries)
        {
            if (e.success)
                sb.AppendLine("  [OK]  " + e.category + ": " + e.furnitureName + " -> " + e.slotPath
                              + (string.IsNullOrEmpty(e.note) ? "" : " | " + e.note));
            else
                sb.AppendLine("  [LỖI] " + e.category + ": " + e.note);
        }
        foreach (var w in warnings) sb.AppendLine("  [CẢNH BÁO] " + w);
        return sb.ToString();
    }
}