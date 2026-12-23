using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

// ============================================================
// CORE 5: Chuyển giữa bàn phím + chuột và tay cầm VR. Mỗi chế độ là một cảnh riêng,
// căn phòng đang làm được mang theo sang cảnh kia.
// ============================================================
public static class AppMode
{
    private const string DesktopScene = "Prototype_Bedroom";
    private const string VrScene = "Prototype_Bedroom_VR";
    private const string Folder = "Assets/Project/Test/";

    // Trả về null nếu đang chuyển, ngược lại là lý do không chuyển được
    public static string Switch(bool toVr, DesignSession session)
    {
        string scene = toVr ? VrScene : DesktopScene;
#if UNITY_EDITOR
        // Trong Unity mở thẳng tệp cảnh, không cần khai báo trong Build Settings
        string path = Folder + scene + ".unity";
        if (!System.IO.File.Exists(path)) return Missing(toVr);
        session.CarryToNextScene();
        EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        if (!Application.CanStreamedLevelBeLoaded(scene)) return Missing(toVr);
        session.CarryToNextScene();
        SceneManager.LoadScene(scene);
#endif
        return null;
    }

    private static string Missing(bool toVr)
    {
        return toVr ? "Chưa có cảnh VR. Trong Unity hãy chạy Tools > Virtual Furniture > Tao canh VR gia lap."
                    : "Không thấy cảnh máy tính.";
    }
}
