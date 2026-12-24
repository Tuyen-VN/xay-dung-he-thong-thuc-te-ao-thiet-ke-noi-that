using System;
using System.Collections.Generic;

// Muốn đổi sang món to hơn hay nhỏ hơn món đang có
public enum SizeWish { Any, Bigger, Smaller }

// Yêu cầu tìm một món nội thất (kết quả sau khi AIJsonParser giải mã JSON của AI).
// Danh sách rỗng = không đòi hỏi thuộc tính đó.
// Mỗi danh sách khớp nếu nội thất có ÍT NHẤT MỘT giá trị trùng.
[Serializable]
public class FurnitureRequest
{
    public FurnitureCategory category;
    public List<FurnitureStyle> styles = new List<FurnitureStyle>();
    public List<FurnitureMaterial> materials = new List<FurnitureMaterial>();
    public List<FurnitureColor> colors = new List<FurnitureColor>();
    public SizeWish size; // chỉ dùng khi đổi món
    public string slotId; // để trống = bất kỳ slot nào đúng loại
}