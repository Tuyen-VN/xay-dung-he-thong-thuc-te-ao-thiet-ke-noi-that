using System;
using System.Collections.Generic;
using UnityEngine;

// Danh mục dữ liệu: toàn bộ FurnitureData và RoomTemplateData mà hệ thống được phép chọn.
[CreateAssetMenu(fileName = "InteriorCatalog", menuName = "InteriorVR/Interior Catalog")]
public class InteriorCatalog : ScriptableObject
{
    public List<FurnitureData> furniture = new List<FurnitureData>();
    public List<RoomTemplateData> rooms = new List<RoomTemplateData>();

    // Tra theo ID, dùng khi tải thiết kế đã lưu. Không phân biệt chữ hoa, chữ thường.
    public FurnitureData FindFurniture(string id)
    {
        return furniture.Find(f => f != null && f.furniturePrefab != null
                                   && string.Equals(f.furnitureId, id, StringComparison.OrdinalIgnoreCase));
    }

    public RoomTemplateData FindRoom(string id)
    {
        return rooms.Find(r => r != null && r.roomPrefab != null
                               && string.Equals(r.roomId, id, StringComparison.OrdinalIgnoreCase));
    }

#if UNITY_EDITOR
    [ContextMenu("Tải tất cả dữ liệu trong dự án")]
    private void LoadAll()
    {
        furniture = FindAll<FurnitureData>();
        rooms = FindAll<RoomTemplateData>();
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("Đã tải " + furniture.Count + " nội thất, " + rooms.Count + " mẫu phòng.");
    }

    private static List<T> FindAll<T>() where T : UnityEngine.Object
    {
        var list = new List<T>();
        foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:" + typeof(T).Name))
        {
            var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) list.Add(asset);
        }
        return list;
    }
#endif
}