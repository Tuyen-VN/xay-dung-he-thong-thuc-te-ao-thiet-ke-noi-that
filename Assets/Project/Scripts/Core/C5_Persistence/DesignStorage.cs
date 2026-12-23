using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Một dòng trong danh sách thiết kế đã lưu
public class DesignRecord
{
    public string id;
    public SavedDesign design; // null nếu bản ghi bị hỏng
    public string error;
}

// ============================================================
// CORE 5: Sổ ghi các thiết kế. Mỗi thiết kế là MỘT bản ghi riêng (một tệp JSON nhỏ).
// Lưu mới = thêm bản ghi, lưu tiếp = ghi lại đúng bản đang mở, xóa = bỏ hẳn bản ghi đó, các bản khác không bị ảnh hưởng.
// ============================================================
public static class DesignStorage
{
    private static string _folder;

    // Nơi DUY NHẤT quyết định chỗ lưu. Muốn đổi thư mục thì chỉ sửa ở ChooseFolder().
    public static string Folder
    {
        get
        {
            if (_folder == null) _folder = ChooseFolder();
            return _folder;
        }
    }

    private static string ChooseFolder()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        // 1) Thư mục "Designs" nằm cạnh ứng dụng, cùng ổ đĩa với nơi người dùng đặt app.
        //    Bản đóng gói: cạnh tệp .exe. Trong Unity: thư mục gốc dự án, cạnh Assets.
        string beside = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Designs");
        if (CanWrite(beside)) return beside;

        // 2) Dự phòng khi Windows không cho ghi (ví dụ app nằm trong Program Files)
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(documents, "VR Furniture", "Designs");
#else
        // Kính Meta Quest: chỉ được ghi vào thư mục riêng của ứng dụng
        return Path.Combine(Application.persistentDataPath, "Designs");
#endif
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string test = Path.Combine(folder, "write_test.tmp");
            File.WriteAllText(test, "");
            File.Delete(test);
            return true;
        }
        catch (Exception) { return false; }
    }

    // Bản mới nhất đứng đầu
    public static List<DesignRecord> List()
    {
        var list = new List<DesignRecord>();
        if (!Directory.Exists(Folder)) return list;

        foreach (var path in Directory.GetFiles(Folder, "*.json"))
        {
            var r = new DesignRecord { id = Path.GetFileNameWithoutExtension(path) };
            TryLoad(r.id, out r.design, out r.error);
            list.Add(r);
        }
        return list.OrderByDescending(r => r.design != null ? r.design.savedAt : "")
                   .ThenByDescending(r => r.id, StringComparer.Ordinal).ToList();
    }

    public static bool TryAdd(SavedDesign design, out string id, out string error)
    {
        id = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        error = null;
        try
        {
            Directory.CreateDirectory(Folder);
            while (File.Exists(PathOf(id))) id += "x"; // không bao giờ ghi đè bản ghi khác
            File.WriteAllText(PathOf(id), JsonUtility.ToJson(design, true));
            return true;
        }
        catch (Exception e)
        {
            error = "Không ghi được: " + e.Message;
            return false;
        }
    }

    public static bool Exists(string id) { return !string.IsNullOrEmpty(id) && File.Exists(PathOf(id)); }

    // Ghi lại bản đã có. Viết ra tệp tạm trước, để lỡ hỏng giữa chừng thì bản cũ vẫn còn.
    public static bool TryUpdate(string id, SavedDesign design, out string error)
    {
        error = null;
        string temp = PathOf(id) + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonUtility.ToJson(design, true));
            File.Copy(temp, PathOf(id), true);
            File.Delete(temp);
            return true;
        }
        catch (Exception e)
        {
            error = "Không ghi được: " + e.Message;
            return false;
        }
    }

    public static bool TryLoad(string id, out SavedDesign design, out string error)
    {
        design = null;
        error = null;
        if (!File.Exists(PathOf(id))) { error = "Bản ghi không còn."; return false; }

        try { design = JsonUtility.FromJson<SavedDesign>(File.ReadAllText(PathOf(id))); }
        catch (Exception e) { error = "Bản ghi bị hỏng: " + e.Message; return false; }

        // JsonUtility không báo lỗi khi thiếu trường nên phải tự kiểm tra
        if (design == null || string.IsNullOrEmpty(design.roomId) || design.furniture == null)
            error = "Bản ghi thiếu dữ liệu phòng.";
        else if (design.schemaVersion > SavedDesign.CurrentVersion)
            error = "Bản ghi thuộc phiên bản mới hơn (" + design.schemaVersion + ").";

        if (error == null) return true;
        design = null;
        return false;
    }

    public static bool TryDelete(string id, out string error)
    {
        error = null;
        try { File.Delete(PathOf(id)); return true; }
        catch (Exception e) { error = "Không xóa được: " + e.Message; return false; }
    }

    private static string PathOf(string id) { return Path.Combine(Folder, id + ".json"); }
}
