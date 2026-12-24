using System;
using System.Collections.Generic;
using System.Linq;

// ============================================================
// CORE 1 (phần 2): Lọc & lựa chọn.
// Khác bản cũ: Rank() trả về DANH SÁCH ứng viên đã xếp hạng (không chỉ 1 món),
// để Core 3 thử lần lượt khi món đầu bị Core 2 từ chối (kích thước / va chạm).
// ============================================================

public enum MatchTier
{
    Full = 0,         // khớp phong cách + màu + chất liệu
    NoStyle = 1,      // bỏ phong cách
    NoStyleColor = 2, // bỏ phong cách và màu
    CategoryOnly = 3  // chỉ khớp loại đồ
}

public class FurnitureMatch
{
    public FurnitureData data;
    public MatchTier tier;

    public string Note
    {
        get
        {
            switch (tier)
            {
                case MatchTier.NoStyle: return "Bỏ qua phong cách.";
                case MatchTier.NoStyleColor: return "Bỏ qua phong cách và màu.";
                case MatchTier.CategoryOnly: return "Chỉ khớp theo loại đồ.";
                default: return "";
            }
        }
    }
}

public static class FurnitureSelector
{
    // ------------------------------------------------------------ Nội thất
    // Trả về các món hợp lệ, món khớp nhất đứng trước. extraFilter dùng để lọc thêm (vd: vừa slot).
    public static List<FurnitureMatch> Rank(IEnumerable<FurnitureData> items, FurnitureRequest r,
                                            Predicate<FurnitureData> extraFilter = null)
    {
        var result = new List<FurnitureMatch>();
        foreach (var i in items)
        {
            if (i == null || i.furniturePrefab == null || i.category != r.category) continue;
            if (extraFilter != null && !extraFilter(i)) continue;

            for (int t = 0; t <= (int)MatchTier.CategoryOnly; t++)
            {
                if (Matches(i, r, (MatchTier)t))
                {
                    result.Add(new FurnitureMatch { data = i, tier = (MatchTier)t });
                    break;
                }
            }
        }
        // OrderBy là sắp xếp ổn định: cùng hạng giữ nguyên thứ tự trong catalog
        return result.OrderBy(m => (int)m.tier).ToList();
    }

    // Catalog không có món nào thuộc loại yêu cầu thì đổi sang loại gần nghĩa nhất.
    // Trả về câu ghi chú nếu có đổi, ngược lại trả về null.
    public static string UseAvailableCategory(List<FurnitureData> items, FurnitureRequest r)
    {
        if (HasCategory(items, r.category)) return null;

        FurnitureCategory other;
        switch (r.category)
        {
            case FurnitureCategory.Table: other = FurnitureCategory.Desk; break;
            case FurnitureCategory.Desk: other = FurnitureCategory.Table; break;
            case FurnitureCategory.Cabinet: other = FurnitureCategory.Wardrobe; break;
            case FurnitureCategory.Wardrobe: other = FurnitureCategory.Cabinet; break;
            default: return null;
        }
        if (!HasCategory(items, other)) return null;

        string note = "Catalog không có " + r.category + ", dùng " + other + " thay thế.";
        r.category = other;
        return note;
    }

    public static bool HasCategory(List<FurnitureData> items, FurnitureCategory category)
    {
        return items.Any(i => i != null && i.furniturePrefab != null && i.category == category);
    }

    private static bool Matches(FurnitureData i, FurnitureRequest r, MatchTier tier)
    {
        bool style = tier == MatchTier.Full;
        bool color = tier <= MatchTier.NoStyle;
        bool material = tier <= MatchTier.NoStyleColor;
        return (!style || AnyOf(i.styles, r.styles))
            && (!color || AnyOf(i.colors, r.colors))
            && (!material || AnyOf(i.materials, r.materials));
    }

    // Danh sách yêu cầu rỗng = không đòi hỏi. Ngược lại nội thất phải có ÍT NHẤT MỘT giá trị trùng.
    private static bool AnyOf<T>(T[] itemValues, List<T> wanted)
    {
        if (wanted == null || wanted.Count == 0) return true;
        if (itemValues == null) return false;
        return itemValues.Any(v => wanted.Contains(v));
    }

    // Giải thích vì sao không có món nào dùng được (đưa vào báo cáo / log)
    public static string Diagnose(IEnumerable<FurnitureData> items, FurnitureRequest r, FurnitureSlot slot)
    {
        var all = items.Where(i => i != null && i.category == r.category).ToList();
        if (all.Count == 0)
            return "Catalog không có FurnitureData loại " + r.category + ".";

        var withPrefab = all.Where(i => i.furniturePrefab != null).ToList();
        if (withPrefab.Count == 0)
            return "Có " + all.Count + " FurnitureData loại " + r.category + " nhưng chưa gán furniturePrefab.";

        if (slot != null && !withPrefab.Any(i => PlacementValidator.CheckSlot(slot, i).ok))
        {
            var d = withPrefab[0];
            return "Không món nào vừa slot (tối đa " + slot.maxWidth + " x " + slot.maxDepth + " m); "
                 + "'" + d.furnitureName + "' là " + d.width + " x " + d.depth + " m (đơn vị phải là MÉT).";
        }
        return "Không rõ lý do.";
    }

    // ------------------------------------------------------------ Phòng
    // Chọn mẫu phòng trùng nhiều tag nhất. Bằng nhau thì lấy mẫu có nhiều Slot hợp với các món được yêu cầu,
    // vẫn bằng nhau thì lấy mẫu đầu tiên.
    public static RoomTemplateData SelectRoom(IEnumerable<RoomTemplateData> rooms, List<string> tagIds,
                                              List<FurnitureRequest> wanted, out int score)
    {
        score = 0;
        var valid = rooms.Where(r => r != null && r.roomPrefab != null).ToList();
        if (valid.Count == 0) return null;

        RoomTemplateData best = null;
        int bestFit = 0;
        foreach (var r in valid)
        {
            int s = tagIds != null ? TagScore(r, tagIds) : 0, fit = SlotFit(r, wanted);
            if (best != null && (s < score || (s == score && fit <= bestFit))) continue;
            best = r;
            score = s;
            bestFit = fit;
        }
        return best;
    }

    // Số món được yêu cầu có Slot đúng loại trong mẫu phòng
    private static int SlotFit(RoomTemplateData room, List<FurnitureRequest> wanted)
    {
        if (wanted == null) return 0;
        var slots = room.roomPrefab.GetComponentsInChildren<FurnitureSlot>(true).Select(s => s.allowedCategory).ToList();
        return wanted.Count(w => slots.Remove(w.category));
    }

        private static int TagScore(RoomTemplateData room, List<string> tagIds)
    {
        if (room.roomTags == null) return 0;
        return tagIds.Count(id => room.roomTags.Any(t => t != null && MatchesTag(t, id)));
    }

    // AI gửi tên ngắn ("bedroom"), dữ liệu dùng tagId ("TYPE_BEDROOM") -> chấp nhận cả hai.
    private static bool MatchesTag(RoomTagData t, string id)
    {
        return string.Equals(t.tagId, id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.tagName, id, StringComparison.OrdinalIgnoreCase);
    }
}
