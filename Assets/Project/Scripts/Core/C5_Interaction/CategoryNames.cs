using System.Collections.Generic;
using System.Linq;

// ============================================================
// CORE 5: Tên tiếng Việt của loại nội thất và cách chia nhóm khi chọn đồ.
// ============================================================
public static class CategoryNames
{
    public static string Of(FurnitureCategory category)
    {
        switch (category)
        {
            case FurnitureCategory.Bed: return "Giường";
            case FurnitureCategory.Wardrobe:
            case FurnitureCategory.Cabinet: return "Tủ";
            case FurnitureCategory.Desk:
            case FurnitureCategory.Table: return "Bàn";
            case FurnitureCategory.Chair: return "Ghế";
            case FurnitureCategory.Sofa: return "Sofa";
            default: return category.ToString();
        }
    }

    public class Group
    {
        public string name;
        public List<FurnitureData> items;
    }

    // Nhóm đầu là tất cả, sau đó mỗi loại đang có trong Catalog một nhóm
    public static List<Group> GroupsOf(InteriorCatalog catalog)
    {
        var all = catalog.furniture.Where(f => f != null && f.furniturePrefab != null).ToList();
        var groups = new List<Group> { new Group { name = "Tất cả", items = all } };
        groups.AddRange(all.GroupBy(f => Of(f.category)).Select(g => new Group { name = g.Key, items = g.ToList() }));
        return groups;
    }
}
