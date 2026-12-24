using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================
// Thêm 22 mẫu nội thất và phòng khách vào dự án bằng một lần bấm:
// menu Tools > Virtual Furniture > Them noi that va phong khach
// Đọc lưới 3D trong Content/Source, tạo vật liệu, Prefab, FurnitureData, mẫu phòng rồi ghi vào InteriorCatalog.
// Chạy lại nhiều lần không sinh trùng. Không sửa các món và phòng đã có.
// ============================================================
public static class ContentTool
{
    private const string Root = "Assets/Project/Content/";
    private const string Source = Root + "Source/";

    private class Item
    {
        public string id, name;
        public FurnitureCategory category;
        public FurnitureStyle[] styles;
        public FurnitureMaterial[] materials;
        public FurnitureColor[] colors;
    }

    private static readonly Item[] Items =
    {
        New("wardrobe_02", "Tủ cánh lùa trắng", FurnitureCategory.Wardrobe, S(FurnitureStyle.Modern, FurnitureStyle.Minimalist), M(FurnitureMaterial.Wood), C(FurnitureColor.White)),
        New("wardrobe_03", "Tủ hai cánh gỗ sồi", FurnitureCategory.Wardrobe, S(FurnitureStyle.Scandinavian), M(FurnitureMaterial.Wood), C(FurnitureColor.Beige, FurnitureColor.White)),
        New("wardrobe_04", "Tủ mở khung thép", FurnitureCategory.Wardrobe, S(FurnitureStyle.Industrial), M(FurnitureMaterial.Metal, FurnitureMaterial.Wood), C(FurnitureColor.Black, FurnitureColor.Brown)),

        New("desk_02", "Bàn trắng chân gỗ", FurnitureCategory.Desk, S(FurnitureStyle.Minimalist, FurnitureStyle.Scandinavian), M(FurnitureMaterial.Wood), C(FurnitureColor.White)),
        New("desk_03", "Bàn khung thép", FurnitureCategory.Desk, S(FurnitureStyle.Industrial, FurnitureStyle.Modern), M(FurnitureMaterial.Wood, FurnitureMaterial.Metal), C(FurnitureColor.Brown, FurnitureColor.Black)),
        New("desk_04", "Bàn cổ điển nhiều ngăn", FurnitureCategory.Desk, S(FurnitureStyle.Classic), M(FurnitureMaterial.Wood), C(FurnitureColor.Brown)),

        New("chair_02", "Ghế gỗ sồi", FurnitureCategory.Chair, S(FurnitureStyle.Scandinavian, FurnitureStyle.Classic), M(FurnitureMaterial.Wood), C(FurnitureColor.Beige)),
        New("chair_03", "Ghế bọc nệm xám", FurnitureCategory.Chair, S(FurnitureStyle.Modern), M(FurnitureMaterial.Fabric, FurnitureMaterial.Wood), C(FurnitureColor.Gray)),
        New("chair_04", "Ghế khung thép", FurnitureCategory.Chair, S(FurnitureStyle.Industrial), M(FurnitureMaterial.Metal, FurnitureMaterial.Wood), C(FurnitureColor.Black, FurnitureColor.Brown)),

        New("sofa_01", "Sofa ba chỗ vải xám", FurnitureCategory.Sofa, S(FurnitureStyle.Modern, FurnitureStyle.Scandinavian), M(FurnitureMaterial.Fabric), C(FurnitureColor.Gray)),
        New("sofa_02", "Sofa hai chỗ màu be", FurnitureCategory.Sofa, S(FurnitureStyle.Scandinavian, FurnitureStyle.Minimalist), M(FurnitureMaterial.Fabric), C(FurnitureColor.Beige)),
        New("sofa_03", "Sofa ba chỗ da nâu", FurnitureCategory.Sofa, S(FurnitureStyle.Classic, FurnitureStyle.Industrial), M(FurnitureMaterial.Leather), C(FurnitureColor.Brown)),
        New("sofa_04", "Sofa đơn xanh", FurnitureCategory.Sofa, S(FurnitureStyle.Modern, FurnitureStyle.Scandinavian), M(FurnitureMaterial.Fabric), C(FurnitureColor.Blue)),
        New("sofa_05", "Sofa góc chữ L xanh lá", FurnitureCategory.Sofa, S(FurnitureStyle.Modern), M(FurnitureMaterial.Fabric), C(FurnitureColor.Green)),

        New("table_01", "Bàn trà gỗ sồi", FurnitureCategory.Table, S(FurnitureStyle.Scandinavian, FurnitureStyle.Modern), M(FurnitureMaterial.Wood), C(FurnitureColor.Beige)),
        New("table_02", "Bàn trà tròn óc chó", FurnitureCategory.Table, S(FurnitureStyle.Classic, FurnitureStyle.Scandinavian), M(FurnitureMaterial.Wood), C(FurnitureColor.Brown)),
        New("table_03", "Bàn trà mặt kính", FurnitureCategory.Table, S(FurnitureStyle.Industrial, FurnitureStyle.Modern), M(FurnitureMaterial.Glass, FurnitureMaterial.Metal), C(FurnitureColor.Black)),
        New("table_04", "Bàn trà vuông trắng", FurnitureCategory.Table, S(FurnitureStyle.Minimalist, FurnitureStyle.Modern), M(FurnitureMaterial.Wood), C(FurnitureColor.White)),

        New("cabinet_01", "Kệ tivi gỗ sồi", FurnitureCategory.Cabinet, S(FurnitureStyle.Scandinavian, FurnitureStyle.Modern), M(FurnitureMaterial.Wood), C(FurnitureColor.Beige, FurnitureColor.White)),
        New("cabinet_02", "Kệ tivi thấp trắng", FurnitureCategory.Cabinet, S(FurnitureStyle.Minimalist, FurnitureStyle.Modern), M(FurnitureMaterial.Wood), C(FurnitureColor.White)),
        New("cabinet_03", "Kệ sách óc chó", FurnitureCategory.Cabinet, S(FurnitureStyle.Classic), M(FurnitureMaterial.Wood), C(FurnitureColor.Brown)),
        New("cabinet_04", "Tủ thấp chân thép", FurnitureCategory.Cabinet, S(FurnitureStyle.Industrial), M(FurnitureMaterial.Wood, FurnitureMaterial.Metal), C(FurnitureColor.Brown, FurnitureColor.Black))
    };

    private static Item New(string id, string name, FurnitureCategory category, FurnitureStyle[] styles,
                            FurnitureMaterial[] materials, FurnitureColor[] colors)
    {
        return new Item { id = id, name = name, category = category, styles = styles, materials = materials, colors = colors };
    }

    private static FurnitureStyle[] S(params FurnitureStyle[] v) { return v; }
    private static FurnitureMaterial[] M(params FurnitureMaterial[] v) { return v; }
    private static FurnitureColor[] C(params FurnitureColor[] v) { return v; }

    [MenuItem("Tools/Virtual Furniture/Them noi that va phong khach")]
    private static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Nội dung] Hãy dừng Play trước."); return; }
        if (Shader.Find("Universal Render Pipeline/Lit") == null) { Debug.LogError("[Nội dung] Không thấy shader URP Lit."); return; }

        var missing = Items.Where(i => !File.Exists(Source + i.id + ".bytes")).Select(i => i.id).ToList();
        if (missing.Count > 0) { Debug.LogError("[Nội dung] Thiếu tệp trong " + Source + ": " + string.Join(", ", missing)); return; }

        var catalogs = AssetDatabase.FindAssets("t:InteriorCatalog")
            .Select(g => AssetDatabase.LoadAssetAtPath<InteriorCatalog>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(c => c != null && c.furniture.Any(f => f != null) && c.rooms.Any(r => r != null)).ToList();
        if (catalogs.Count == 0) { Debug.LogError("[Nội dung] Không thấy InteriorCatalog nào đang có dữ liệu."); return; }

        foreach (var folder in new[] { "Meshes", "Materials", "Prefabs", "Data", "Rooms" }) Directory.CreateDirectory(Root + folder);
        AssetDatabase.Refresh();

        var log = new StringBuilder();
        var furniture = Items.Select(i => MakeFurniture(i, log)).ToList();
        var room = MakeLivingRoom();

        foreach (var catalog in catalogs)
        {
            foreach (var f in furniture) if (!catalog.furniture.Contains(f)) catalog.furniture.Add(f);
            if (!catalog.rooms.Contains(room)) catalog.rooms.Add(room);
            EditorUtility.SetDirty(catalog);
            log.AppendLine("Danh mục " + catalog.name + ": " + catalog.furniture.Count(f => f != null) + " nội thất, "
                           + catalog.rooms.Count(r => r != null) + " phòng");
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Nội dung] Xong. Thêm " + furniture.Count + " mẫu nội thất và phòng khách.\n" + log);
    }

    // ------------------------------------------------------------ Một món nội thất
    private static FurnitureData MakeFurniture(Item item, StringBuilder log)
    {
        List<string> materialNames;
        var mesh = MakeMesh(item.id, out materialNames);

        var go = new GameObject(item.id);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materialNames.Select(MakeMaterial).ToArray();
        var box = go.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = mesh.bounds.size;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, Root + "Prefabs/" + item.id + ".prefab");
        Object.DestroyImmediate(go);

        var data = LoadOrCreate<FurnitureData>(Root + "Data/" + item.id + ".asset");
        data.furnitureId = item.id;
        data.furnitureName = item.name;
        data.category = item.category;
        data.styles = item.styles;
        data.materials = item.materials;
        data.colors = item.colors;
        // Kích thước đo từ chính lưới 3D
        data.width = Round(mesh.bounds.size.x);
        data.depth = Round(mesh.bounds.size.z);
        data.height = Round(mesh.bounds.size.y);
        data.furniturePrefab = prefab;
        EditorUtility.SetDirty(data);
        log.AppendLine("  " + item.name + ": " + data.width + " x " + data.depth + " x " + data.height + " m");
        return data;
    }

    private static float Round(float v) { return Mathf.Round(v * 100f) / 100f; }

    // Tệp nguồn: đỉnh (vị trí, pháp tuyến, uv), rồi từng phần gồm tên vật liệu và danh sách tam giác.
    // Đơn vị mét, tâm đáy ở gốc, mặt trước quay về +Z.
    private static Mesh MakeMesh(string id, out List<string> materialNames)
    {
        string path = Root + "Meshes/" + id + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = id;
        materialNames = new List<string>();

        using (var reader = new BinaryReader(File.OpenRead(Source + id + ".bytes")))
        {
            reader.ReadBytes(4); // "VFM1"
            int count = reader.ReadInt32();
            var points = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                points[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()).normalized;
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }
            mesh.indexFormat = count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.uv = uv;

            mesh.subMeshCount = reader.ReadInt32();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                materialNames.Add(Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())));
                var triangles = new int[reader.ReadInt32()];
                for (int i = 0; i < triangles.Length; i++) triangles[i] = reader.ReadInt32();
                mesh.SetTriangles(triangles, s);
            }
        }
        mesh.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        return mesh;
    }

    // ------------------------------------------------------------ Vật liệu
    private static Material MakeMaterial(string name)
    {
        string path = Root + "Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m; // giữ nguyên nếu người dùng đã chỉnh

        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + name + ".png");
        if (texture != null) m.SetTexture("_BaseMap", texture);

        if (name.Contains("Fabric")) Look(m, Color.white, 0f, 0.05f);
        else if (name.Contains("Wood") || name.Contains("Floor")) Look(m, Color.white, 0f, 0.35f);
        else if (name.Contains("MetalBlack")) Look(m, new Color(0.16f, 0.16f, 0.17f), 0.5f, 0.5f);
        else if (name.Contains("Chrome")) Look(m, new Color(0.78f, 0.78f, 0.8f), 0.9f, 0.75f);
        else if (name.Contains("Brass")) Look(m, new Color(0.8f, 0.66f, 0.36f), 0.9f, 0.65f);
        else if (name.Contains("Leather")) Look(m, new Color(0.48f, 0.3f, 0.2f), 0f, 0.5f);
        else if (name.Contains("Wall")) Look(m, new Color(0.87f, 0.85f, 0.81f), 0f, 0.1f);
        else if (name.Contains("Glass"))
        {
            Look(m, new Color(0.75f, 0.84f, 0.86f, 0.35f), 0f, 0.92f);
            m.SetFloat("_Surface", 1f); // trong suốt
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static void Look(Material m, Color color, float metallic, float smoothness)
    {
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
    }

    // ------------------------------------------------------------ Phòng khách 6 x 6 m
    private const float RoomSize = 6f, WallHeight = 3f, WallThickness = 0.1f;

    private static RoomTemplateData MakeLivingRoom()
    {
        const string id = "room_02";
        var root = new GameObject("LivingRoom_01");

        var shell = Child(root.transform, "Enviroment", Vector3.zero, 0f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); // 10 x 10 m
        Attach(floor, shell, "Floor", Vector3.zero, new Vector3(RoomSize / 10f, 0.1f, RoomSize / 10f), FloorMaterial());
        float half = RoomSize * 0.5f, y = WallHeight * 0.5f - 0.02f;
        var wall = MakeMaterial("VF_Wall");
        Wall(shell, "wall_back", new Vector3(0f, y, -half), new Vector3(RoomSize, WallHeight, WallThickness), wall);
        Wall(shell, "wall_front", new Vector3(0f, y, half), new Vector3(RoomSize, WallHeight, WallThickness), wall);
        Wall(shell, "wall_left", new Vector3(half, y, 0f), new Vector3(WallThickness, WallHeight, RoomSize), wall);
        Wall(shell, "wall_right", new Vector3(-half, y, 0f), new Vector3(WallThickness, WallHeight, RoomSize), wall);

        // Chỗ đứng khi vừa vào phòng, nhìn về phía sofa
        Child(root.transform, "PlayerSpawn", new Vector3(2.3f, 0f, 2.0f), 215f);

        var slots = Child(root.transform, "SlotMaker", Vector3.zero, 0f);
        Slot(slots, "Sofa_01", FurnitureCategory.Sofa, new Vector3(0f, 0f, -2.42f), 0f, 2.4f, 1.0f);
        Slot(slots, "Sofa_02", FurnitureCategory.Sofa, new Vector3(-1.85f, 0f, -0.95f), 90f, 1.0f, 1.0f);
        Slot(slots, "Sofa_03", FurnitureCategory.Sofa, new Vector3(1.85f, 0f, -0.95f), -90f, 1.0f, 1.0f);
        Slot(slots, "Table_01", FurnitureCategory.Table, new Vector3(0f, 0f, -0.95f), 0f, 1.3f, 0.85f);
        Slot(slots, "Cabinet_01", FurnitureCategory.Cabinet, new Vector3(0f, 0f, 2.7f), 180f, 2.0f, 0.45f);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "Rooms/LivingRoom_01.prefab");
        Object.DestroyImmediate(root);

        var tag = LoadOrCreate<RoomTagData>(Root + "Rooms/LivingRoom_Tag.asset");
        tag.tagId = "TYPE_LIVINGROOM";
        tag.tagName = "Living Room";
        tag.tagGroup = "RoomType";
        tag.description = "Phòng khách, nơi tiếp khách và sinh hoạt chung.";
        EditorUtility.SetDirty(tag);

        var room = LoadOrCreate<RoomTemplateData>(Root + "Rooms/room_02.asset");
        room.roomId = id;
        room.roomName = "Phòng khách";
        room.roomPrefab = prefab;
        room.roomTags = new List<RoomTagData> { tag };
        room.roomTags.AddRange(AssetDatabase.FindAssets("t:RoomTagData")
            .Select(g => AssetDatabase.LoadAssetAtPath<RoomTagData>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(t => t != null && (t.tagName == "Modern" || t.tagName == "Large")));
        EditorUtility.SetDirty(room);
        return room;
    }

    private static Material FloorMaterial()
    {
        var m = MakeMaterial("VF_Floor");
        m.SetTextureScale("_BaseMap", new Vector2(4f, 4f)); // mỗi ô ảnh rộng 1.5 m
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Transform Child(Transform parent, string name, Vector3 position, float yaw)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = position;
        t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return t;
    }

    private static void Wall(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        Attach(GameObject.CreatePrimitive(PrimitiveType.Cube), parent, name, position, size, material);
    }

    private static void Attach(GameObject go, Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = material;
    }

    private static void Slot(Transform parent, string id, FurnitureCategory category, Vector3 position, float yaw, float width, float depth)
    {
        var slot = Child(parent, id, position, yaw).gameObject.AddComponent<FurnitureSlot>();
        slot.slotId = id;
        slot.allowedCategory = category;
        slot.maxWidth = width;
        slot.maxDepth = depth;
    }

    private static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }
}
