using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;


public static class FurnitureMeasureTool
{
    private const string MenuPath = "Tools/Virtual Furniture/Do kich thuoc FurnitureData dang chon";
    private const float Tolerance = 0.011f; // cho phép lệch 1 cm do làm tròn

    [MenuItem(MenuPath, true)]
    private static bool CanMeasure()
    {
        return Selection.GetFiltered<FurnitureData>(SelectionMode.Assets).Length > 0;
    }

    [MenuItem(MenuPath)]
    private static void MeasureSelected()
    {
        foreach (var data in Selection.GetFiltered<FurnitureData>(SelectionMode.Assets))
            Measure(data);
    }

    private static void Measure(FurnitureData data)
    {
        if (data.furniturePrefab == null)
        {
            Debug.LogError("[Đo] " + data.name + ": chưa gán furniturePrefab.", data);
            return;
        }

        string path = AssetDatabase.GetAssetPath(data.furniturePrefab);
        if (!path.EndsWith(".prefab"))
        {
            Debug.LogError("[Đo] " + data.name + ": furniturePrefab không phải tệp .prefab (" + path + ").", data);
            return;
        }

        var sb = new StringBuilder();
        bool ok = true;
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            sb.AppendLine("Prefab: " + path);
            sb.AppendLine("Root ban đầu: position " + V(root.transform.localPosition)
                          + " | rotation " + V(root.transform.localEulerAngles)
                          + " | scale " + V(root.transform.localScale));

            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            Bounds model;
            var parts = new List<string>();
            if (!RendererBounds(root, parts, out model))
            {
                Debug.LogError("[Đo] " + data.name + ": Prefab không có Renderer nào đang bật.", data);
                return;
            }

            // ---- Kích thước ----
            sb.AppendLine();
            sb.AppendLine("KÍCH THƯỚC (rộng X, sâu Z, cao Y), mét");
            ok &= Compare(sb, "  width ", model.size.x, data.width);
            ok &= Compare(sb, "  depth ", model.size.z, data.depth);
            ok &= Compare(sb, "  height", model.size.y, data.height);

            // ---- Điểm gốc ----
            var pivot = new Vector3(model.center.x, model.min.y, model.center.z);
            sb.AppendLine();
            sb.AppendLine("PIVOT: tâm đáy của model nằm tại " + V(pivot) + " so với root (lý tưởng là 0, 0, 0)");

            // ---- Collider ----
            sb.AppendLine();
            Bounds col;
            int count, unsupported;
            bool hasCollider = ColliderBounds(root, out col, out count, out unsupported);
            sb.AppendLine("COLLIDER: " + count + " cái" + (unsupported > 0 ? ", " + unsupported + " cái không đo được" : ""));
            if (hasCollider)
            {
                sb.AppendLine("  hộp bao collider: size " + V(col.size) + " | center " + V(col.center));
                bool same = Near(col.min, model.min) && Near(col.max, model.max);
                sb.AppendLine("  so với model: " + (same ? "KHỚP" : "LỆCH"));
                ok &= same;
            }
            else
            {
                ok = false;
            }
            sb.AppendLine("  BoxCollider bao trọn model: Size " + V(model.size) + " | Center " + V(model.center));

            // ---- Từng phần ----
            sb.AppendLine();
            sb.AppendLine("TỪNG PHẦN CỦA MODEL");
            foreach (var p in parts) sb.AppendLine("  " + p);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        string title = "[Đo] " + data.name + " (id: " + data.furnitureId + "): " + (ok ? "ĐẠT" : "CHƯA ĐẠT") + "\n";
        if (ok) Debug.Log(title + sb, data);
        else Debug.LogWarning(title + sb, data);
    }

    private static bool RendererBounds(GameObject root, List<string> parts, out Bounds total)
    {
        total = new Bounds();
        bool has = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            var b = r.bounds;
            parts.Add(r.name + ": size " + V(b.size) + " | min " + V(b.min) + " | max " + V(b.max));
            if (!has) { total = b; has = true; }
            else total.Encapsulate(b);
        }
        return has;
    }

    // Tự tính từ thông số collider, vì Collider.bounds không đáng tin khi Prefab chưa nằm trong Scene.
    private static bool ColliderBounds(GameObject root, out Bounds total, out int count, out int unsupported)
    {
        total = new Bounds();
        count = 0;
        unsupported = 0;
        bool has = false;
        foreach (var c in root.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            count++;

            Bounds local;
            var box = c as BoxCollider;
            var mesh = c as MeshCollider;
            if (box != null) local = new Bounds(box.center, box.size);
            else if (mesh != null && mesh.sharedMesh != null) local = mesh.sharedMesh.bounds;
            else { unsupported++; continue; }

            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents, new Vector3(
                    (i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = c.transform.TransformPoint(corner);
                if (!has) { total = new Bounds(p, Vector3.zero); has = true; }
                else total.Encapsulate(p);
            }
        }
        return has;
    }

    private static bool Compare(StringBuilder sb, string label, float real, float declared)
    {
        bool same = Mathf.Abs(real - declared) <= Tolerance;
        sb.AppendLine(label + ": thật " + F(real) + " | khai báo " + F(declared) + " | " + (same ? "KHỚP" : "LỆCH"));
        return same;
    }

    private static bool Near(Vector3 a, Vector3 b)
    {
        return Mathf.Abs(a.x - b.x) <= Tolerance
            && Mathf.Abs(a.y - b.y) <= Tolerance
            && Mathf.Abs(a.z - b.z) <= Tolerance;
    }

    // Luôn dùng dấu chấm thập phân, kể cả khi Windows đặt tiếng Việt
    private static string F(float v) { return v.ToString("0.000", CultureInfo.InvariantCulture); }
    private static string V(Vector3 v) { return "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")"; }
}