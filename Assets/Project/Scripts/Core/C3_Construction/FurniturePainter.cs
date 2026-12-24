using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Một màu trong bảng màu
public class PaintColor
{
    public readonly string id;   // ghi vào bản lưu, không được đổi
    public readonly string name;
    public readonly Color color;

    public PaintColor(string id, string name, int rgb)
    {
        this.id = id;
        this.name = name;
        color = new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1f);
    }
}

// ============================================================
// CORE 3: Đổi màu một món đã đặt, cả món hoặc từng phần (mỗi vật liệu của model là một phần).
// Dùng MaterialPropertyBlock nên không sửa vật liệu gốc, các món khác cùng mẫu không bị đổi theo.
// Vân gỗ, vải được giữ lại: màu mới được chia cho màu trung bình của ảnh vân.
// ============================================================
public static class FurniturePainter
{
    public const int WholeItem = -1;
    private const float MaxGain = 6f; // ảnh vân quá tối thì không khuếch đại hơn mức này

    public static readonly List<PaintColor> Colors = new List<PaintColor>
    {
        new PaintColor("white", "Trắng", 0xF2F0EB), new PaintColor("cream", "Kem", 0xE3D5B8),
        new PaintColor("lightgray", "Xám nhạt", 0xB9BCBE), new PaintColor("darkgray", "Xám đậm", 0x55595E),
        new PaintColor("black", "Đen", 0x232426), new PaintColor("oak", "Gỗ sáng", 0xC79A63),
        new PaintColor("brown", "Gỗ nâu", 0x8A5A34), new PaintColor("walnut", "Gỗ óc chó", 0x4E3222),
        new PaintColor("red", "Đỏ đô", 0x7B2C2F), new PaintColor("navy", "Xanh navy", 0x26374F),
        new PaintColor("green", "Xanh lá", 0x5F7A61), new PaintColor("yellow", "Vàng", 0xD9A441)
    };

    private static readonly Dictionary<Texture, Vector3> Averages = new Dictionary<Texture, Vector3>();

    // ------------------------------------------------------------ Các phần của món
    public static List<Material> PartsOf(PlacedFurniture pf)
    {
        return pf.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                 .Where(m => m != null && ColorProperty(m) != null).Distinct().ToList();
    }

    public static List<string> PartNames(PlacedFurniture pf)
    {
        var names = new List<string>();
        foreach (var m in PartsOf(pf))
        {
            string name = Translate(m.name), unique = name == "Phần" ? "Phần 1" : name;
            for (int i = 2; names.Contains(unique); i++) unique = name + " " + i;
            names.Add(unique);
        }
        return names;
    }

    // Tên vật liệu do người làm model đặt bằng tiếng Anh
    private static string Translate(string name)
    {
        name = (name ?? "").ToLowerInvariant();
        if (name.Contains("woodoak")) return "Gỗ sồi";
        if (name.Contains("woodwalnut")) return "Gỗ óc chó";
        if (name.Contains("woodwhite")) return "Gỗ trắng";
        if (name.Contains("fabric")) return "Vải";
        if (name.Contains("leather")) return "Da";
        if (name.Contains("blanket") || name.Contains("duvet")) return "Chăn";
        if (name.Contains("pillow")) return "Gối";
        if (name.Contains("matress") || name.Contains("mattress")) return "Nệm";
        if (name.Contains("feet") || name.Contains("leg")) return "Chân";
        if (name.Contains("wood")) return "Gỗ";
        if (name.Contains("metal") || name.Contains("steel") || name.Contains("brass")) return "Kim loại";
        if (name.Contains("glass")) return "Kính";
        return "Phần";
    }

    // ------------------------------------------------------------ Đổi màu
    // part = WholeItem: cả món. colorId = "": trở về màu gốc. Trả về false nếu món không đổi màu được.
    public static bool Paint(PlacedFurniture pf, int part, string colorId)
    {
        int count = PartsOf(pf).Count;
        if (count == 0) return false;
        var colors = Decode(pf.colors);
        for (int i = 0; i < count; i++)
        {
            if (part != WholeItem && part != i) continue;
            if (string.IsNullOrEmpty(colorId)) colors.Remove(i);
            else colors[i] = colorId;
        }
        Apply(pf, Encode(colors));
        return true;
    }

    // Mã màu của một phần, hoặc của cả món nếu mọi phần cùng màu. Rỗng nếu là màu gốc hoặc nhiều màu khác nhau.
    public static string ColorOf(PlacedFurniture pf, int part)
    {
        var colors = Decode(pf.colors);
        string id;
        if (part != WholeItem) return colors.TryGetValue(part, out id) ? id : "";
        return colors.Count > 0 && colors.Count == PartsOf(pf).Count && colors.Values.Distinct().Count() == 1 ? colors.Values.First() : "";
    }

    // Áp dụng chuỗi màu trong bản lưu, ví dụ "0=white;2=oak"
    public static void Apply(PlacedFurniture pf, string colors)
    {
        pf.colors = colors ?? "";
        var chosen = Decode(pf.colors);
        var parts = PartsOf(pf);
        foreach (var renderer in pf.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                string id;
                int part = materials[i] != null ? parts.IndexOf(materials[i]) : -1;
                var paint = part >= 0 && chosen.TryGetValue(part, out id) ? Colors.FirstOrDefault(c => c.id == id) : null;
                renderer.SetPropertyBlock(paint != null ? Block(materials[i], paint.color) : null, i);
            }
        }
    }

    private static MaterialPropertyBlock Block(Material m, Color color)
    {
        // Tính trong không gian tuyến tính, đúng với cách URP nhân màu
        var c = color.linear;
        string mapName = m.HasProperty("_BaseMap") ? "_BaseMap" : m.HasProperty("_MainTex") ? "_MainTex" : null;
        var map = mapName != null ? m.GetTexture(mapName) : null;
        var average = map != null ? AverageOf(map) : new Vector3(1f, 1f, 1f);

        var block = new MaterialPropertyBlock();
        block.SetVector(ColorProperty(m), new Vector4(Gain(c.r, average.x), Gain(c.g, average.y), Gain(c.b, average.z),
                                                      m.GetColor(ColorProperty(m)).a));
        return block;
    }

    private static float Gain(float target, float average) { return Mathf.Min(target / Mathf.Max(average, 0.01f), MaxGain); }

    private static string ColorProperty(Material m)
    {
        return m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
    }

    // Màu trung bình của ảnh vân. Vẽ thu nhỏ qua card đồ họa nên không cần bật Read/Write cho ảnh.
    private static Vector3 AverageOf(Texture map)
    {
        Vector3 average;
        if (Averages.TryGetValue(map, out average)) return average;

        const int Size = 32;
        var small = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var old = RenderTexture.active;
        Graphics.Blit(map, small);
        RenderTexture.active = small;
        var copy = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
        copy.ReadPixels(new Rect(0f, 0f, Size, Size), 0, 0);
        copy.Apply();
        RenderTexture.active = old;
        RenderTexture.ReleaseTemporary(small);

        average = Vector3.zero;
        foreach (var p in copy.GetPixels()) average += new Vector3(p.r, p.g, p.b);
        average = average * (1f / (Size * Size));
        Object.Destroy(copy);
        Averages[map] = average;
        return average;
    }

    // ------------------------------------------------------------ Chuỗi màu
    private static Dictionary<int, string> Decode(string text)
    {
        var result = new Dictionary<int, string>();
        foreach (var piece in (text ?? "").Split(';'))
        {
            var pair = piece.Split('=');
            int part;
            if (pair.Length == 2 && int.TryParse(pair[0], out part)) result[part] = pair[1];
        }
        return result;
    }

    private static string Encode(Dictionary<int, string> colors)
    {
        return string.Join(";", colors.OrderBy(c => c.Key).Select(c => c.Key + "=" + c.Value));
    }
}
