using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 5: Một lượt đổi màu, dùng chung cho vòng màu trên máy tính và trong VR.
// Đổi tới đâu thấy ngay tới đó. Kết thúc thì giữ lại, hoặc trả về như lúc mở.
// ============================================================
public class ColorPicker
{
    public readonly PlacedFurniture target;
    public readonly List<string> parts;
    public readonly SavedDesign before; // phòng lúc mở vòng màu, để hoàn tác

    private readonly string _original;

    public int Part { get; private set; }

    // Ô 0 là màu gốc, các ô sau theo thứ tự FurniturePainter.Colors
    public int Index { get; private set; }
    public static int Count { get { return FurniturePainter.Colors.Count + 1; } }

    public bool CanPaint { get { return parts.Count > 0; } }
    public bool Changed { get { return target.colors != _original; } }

    public ColorPicker(PlacedFurniture target, SavedDesign before)
    {
        this.target = target;
        this.before = before;
        _original = target.colors;
        parts = FurniturePainter.PartNames(target);
        SetPart(FurniturePainter.WholeItem);
    }

    public static string NameOf(int index) { return index == 0 ? "Màu gốc" : FurniturePainter.Colors[index - 1].name; }

    public static Color ColorOf(int index)
    {
        return index == 0 ? DesktopUi.ButtonColor : FurniturePainter.Colors[index - 1].color;
    }

    public void SetPart(int part)
    {
        Part = part;
        Index = FurniturePainter.Colors.FindIndex(c => c.id == FurniturePainter.ColorOf(target, part)) + 1;
    }

    // Lăn chuột hoặc gạt cần
    public void Step(int direction) { Choose((Index + direction + Count) % Count); }

    public void Choose(int index)
    {
        Index = index;
        FurniturePainter.Paint(target, Part, index == 0 ? "" : FurniturePainter.Colors[index - 1].id);
    }

    public void Revert() { FurniturePainter.Apply(target, _original); }
}
