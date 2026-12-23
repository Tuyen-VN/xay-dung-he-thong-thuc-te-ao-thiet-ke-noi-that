using System;
using System.Collections.Generic;
using UnityEngine;

// CORE 1 (phần 1): Giải mã JSON do AI trả về thành yêu cầu chuẩn.

public class DesignRequest
{
    public bool emptyRoom; // người dùng chỉ muốn phòng trống
    public List<string> roomTags = new List<string>();
    public List<FurnitureRequest> furniture = new List<FurnitureRequest>();
    public List<string> warnings = new List<string>();
}

// ---- DTO thô khớp với JSON (JsonUtility không đọc được enum dạng chữ nên dùng string) ----
[Serializable] public class AiDesignDto { public bool emptyRoom; public AiRoomDto room; public List<AiFurnitureDto> furniture; public List<string> unsupported; }
[Serializable] public class AiRoomDto { public List<string> tags; }
[Serializable]
public class AiFurnitureDto
{
    public string category;
    public List<string> styles;
    public List<string> materials;
    public List<string> colors;
    public string slotId;
    public int count; // 0 hoặc thiếu = 1
}

public static class AIJsonParser
{
    private const int MaxCountPerItem = 20;

    public static bool TryParse(string raw, out DesignRequest result, out string error)
    {
        result = new DesignRequest();
        AiDesignDto dto;
        if (!TryRead(raw, out dto, out error)) return false;

        if (dto.room != null && dto.room.tags != null)
            foreach (var t in dto.room.tags)
                if (!string.IsNullOrWhiteSpace(t)) result.roomTags.Add(t.Trim().ToLowerInvariant());

        string unsupported = dto.unsupported != null && dto.unsupported.Count > 0
            ? "Chưa hỗ trợ: " + string.Join(", ", dto.unsupported) + "." : "";
        if (unsupported != "") result.warnings.Add(unsupported);

        if (dto.furniture == null || dto.furniture.Count == 0)
        {
            if (dto.emptyRoom) { result.emptyRoom = true; return true; }
            error = ("Không nhận ra món nội thất nào trong yêu cầu. " + unsupported).Trim();
            return false;
        }

        foreach (var item in dto.furniture)
        {
            if (item == null) continue;

            FurnitureCategory cat;
            if (!TryEnum(item.category, out cat))
            {
                result.warnings.Add("Bỏ qua mục có category không hợp lệ: '" + item.category + "'");
                continue;
            }

            int n = Mathf.Clamp(item.count <= 0 ? 1 : item.count, 1, MaxCountPerItem);
            for (int i = 0; i < n; i++)
            {
                var req = new FurnitureRequest { category = cat, slotId = item.slotId ?? "" };
                Fill(item.styles, req.styles, "style", result.warnings, i == 0);
                Fill(item.materials, req.materials, "material", result.warnings, i == 0);
                Fill(item.colors, req.colors, "color", result.warnings, i == 0);
                result.furniture.Add(req);
            }
        }

        if (result.furniture.Count == 0)
        {
            error = "Không có mục nội thất hợp lệ nào.";
            return false;
        }
        return true;
    }

    // Đọc JSON thô, dùng chung cho dựng phòng và chỉnh sửa phòng
    internal static bool TryRead<T>(string raw, out T dto, out string error) where T : class
    {
        dto = null;
        error = null;
        if (string.IsNullOrWhiteSpace(raw)) { error = "Chuỗi JSON rỗng."; return false; }

        // AI hay bọc JSON trong ```json ... ``` hoặc kèm lời dẫn -> cắt lấy phần { ... }
        int a = raw.IndexOf('{');
        int b = raw.LastIndexOf('}');
        if (a < 0 || b <= a) { error = "Không tìm thấy đối tượng JSON."; return false; }

        try { dto = JsonUtility.FromJson<T>(raw.Substring(a, b - a + 1)); }
        catch (Exception e) { error = "JSON sai cú pháp: " + e.Message; return false; }

        if (dto == null) error = "Không đọc được JSON.";
        return dto != null;
    }

    internal static void Fill<T>(List<string> src, List<T> dst, string label, List<string> warnings, bool warn)
        where T : struct
    {
        if (src == null) return;
        foreach (var s in src)
        {
            T v;
            if (TryEnum(s, out v)) dst.Add(v);
            else if (warn) warnings.Add("Bỏ qua " + label + " không hợp lệ: '" + s + "'");
        }
    }

    internal static bool TryEnum<T>(string s, out T value) where T : struct
    {
        value = default(T);
        if (string.IsNullOrWhiteSpace(s)) return false;
        // IsDefined chặn trường hợp chuỗi số như "99" vẫn parse thành công
        return Enum.TryParse(s.Trim(), true, out value) && Enum.IsDefined(typeof(T), value);
    }
}
