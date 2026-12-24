using System.Collections.Generic;
using System.Linq;

// ============================================================
// CORE 5: Câu gợi ý cho AI, dùng chung cho ô nhập trên máy tính và bảng trong VR.
// Chỉ gợi ý những món đang có trong phòng hoặc trong Catalog.
// ============================================================
public static class AiSuggestions
{
    // Đang dùng tiếng Anh thì câu gợi ý cũng là tiếng Anh, AI hiểu cả hai
    private static List<string> Translated(List<string> texts) { return texts.Select(Lang.Show).ToList(); }

    public static List<string> ForNewRoom(InteriorCatalog catalog)
    {
        var list = new List<string> { "Phòng ngủ có giường, tủ, bàn và ghế", "Phòng ngủ kiểu cổ điển" };
        if (FurnitureSelector.HasCategory(catalog.furniture, FurnitureCategory.Sofa))
            list.AddRange(new[] { "Phòng khách có sofa, bàn trà và kệ tivi", "Phòng khách phong cách Scandinavian" });
        else list.AddRange(new[] { "Phòng ngủ chỉ cần giường và tủ", "Tạo một căn phòng trống" });
        return Translated(list);
    }

    public static List<string> ForEdit(RoomContext room, PlacedFurniture selected, bool hasMark) { return Translated(EditTexts(room, selected, hasMark)); }

    private static List<string> EditTexts(RoomContext room, PlacedFurniture selected, bool hasMark)
    {
        bool living = room.Slots.Any(s => s.allowedCategory == FurnitureCategory.Sofa);
        if (selected != null)
            return new List<string>
            {
                hasMark ? "Dời cái này ra đây" : "Dời cái này ra góc phòng",
                "Đổi cái này sang mẫu lớn hơn", "Xoay cái này 45 độ",
                living ? "Đặt một sofa đơn cạnh cái này" : "Đặt cái ghế cạnh cái này"
            };
        if (hasMark)
            return living ? new List<string> { "Đặt sofa ở đây", "Đặt bàn trà ở đây", "Đặt kệ sách ở đây" }
                          : new List<string> { "Đặt cái ghế ở đây", "Đặt cái tủ ở đây", "Thêm một bộ bàn ghế ở đây" };
        return living ? new List<string> { "Thêm kệ sách ở góc phòng", "Đổi sofa sang màu nâu", "Dời bàn trà lại gần sofa", "Xóa kệ tivi" }
                      : new List<string> { "Thêm một bộ bàn ghế ở góc phòng", "Đổi giường sang kiểu cổ điển", "Xoay tủ 90 độ", "Xóa hết ghế" };
    }
}
