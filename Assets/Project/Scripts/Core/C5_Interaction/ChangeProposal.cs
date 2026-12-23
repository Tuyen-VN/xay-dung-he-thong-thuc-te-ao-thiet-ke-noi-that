using System.Collections.Generic;
using System.Linq;

// ============================================================
// CORE 5: Thay đổi đang cho xem trước, chờ người dùng chấp nhận hoặc từ chối.
// AI và phím R đều dùng. VR sau này chỉ cần vẽ bảng hỏi khác.
// ============================================================
public class ChangeProposal
{
    public readonly List<string> lines = new List<string>();
    public readonly List<PlacedFurniture> newItems = new List<PlacedFurniture>();
    public readonly List<PlacedFurniture> movedItems = new List<PlacedFurniture>();

    // DesignSession điền
    public SavedDesign before;
    public SavedDesign fallback;
    public bool othersDone;

    // Thử lần lượt các món thay thế, dừng ở món đầu tiên làm được
    public bool TryReplace(PlacedFurniture old, List<FurnitureData> options, RoomContext room, FurniturePlacer placer,
                           out string reason)
    {
        string oldName = old.data.furnitureName;
        reason = "Catalog không có món khác đúng yêu cầu.";
        foreach (var data in options)
        {
            PlacedFurniture replaced;
            List<FurnitureShift> shifts;
            if (!new SpaceMaker(room, placer).TryReplace(old, data, out replaced, out shifts, out reason)) continue;

            newItems.Remove(old);
            movedItems.Remove(old);
            newItems.Add(replaced);
            lines.Add("Đổi " + oldName + " thành " + data.furnitureName);
            foreach (var s in shifts)
            {
                lines.Add("Dời " + s.item.data.furnitureName + " " + s.distance.ToString("0.00") + " m");
                if (!movedItems.Contains(s.item) && !newItems.Contains(s.item)) movedItems.Add(s.item);
            }
            return true;
        }
        return false;
    }
}
