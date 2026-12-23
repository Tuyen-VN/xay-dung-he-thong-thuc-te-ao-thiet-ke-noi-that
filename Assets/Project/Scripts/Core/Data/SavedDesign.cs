using System;
using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 1: Một bản ghi thiết kế: phòng nào, có món gì, đặt ở đâu.
// Đọc ngược bản ghi là dựng lại được phòng. Chỉ chứa ID và tọa độ, không chứa tham chiếu Prefab hay object trong Scene.
// Đổi tên hoặc bớt trường thì phải tăng CurrentVersion.
// ============================================================
[Serializable]
public class SavedDesign
{
    public const int CurrentVersion = 1;

    public int schemaVersion;
    public string designName;
    public string savedAt;
    public string roomId;
    public List<SavedFurniture> furniture = new List<SavedFurniture>();

    // Bản ghi đang mở lúc chụp lại phòng để hoàn tác. Không ghi ra tệp.
    [NonSerialized] public string openId;
    [NonSerialized] public string savedState;
}

[Serializable]
public class SavedFurniture
{
    public string furnitureId;    // dùng để tìm lại món trong Catalog
    public string category;       // loại đồ và tên: ghi cho người đọc
    public string furnitureName;
    public string slotId;         // rỗng = đặt tự do
    public Vector3 localPosition; // tâm đáy của món, tính theo gốc phòng (m)
    public float rotationY;       // độ, tính theo hướng phòng
    public string colors;         // màu đã đổi, rỗng = màu gốc (bản lưu cũ không có trường này)
}
