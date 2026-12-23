using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// ============================================================
// Đóng gói bản chạy trên Windows bằng một lần bấm:
// menu Tools > Virtual Furniture > Dong goi ban Windows
// Kết quả nằm trong thư mục Build/VirtualFurniture cạnh Assets.
// ============================================================
public static class BuildTool
{
    private const string ScenePath = "Assets/Project/Test/Prototype_Bedroom.unity";
    private const string VrScenePath = "Assets/Project/Test/Prototype_Bedroom_VR.unity";

    [MenuItem("Tools/Virtual Furniture/Dong goi ban Windows")]
    private static void BuildWindows()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[Đóng gói] Hãy dừng Play trước.");
            return;
        }
        if (!File.Exists(ScenePath))
        {
            Debug.LogError("[Đóng gói] Không thấy Scene: " + ScenePath);
            return;
        }
        if (Resources.Load<TextAsset>("gemini_key") == null)
            Debug.LogWarning("[Đóng gói] Không thấy gemini_key.txt, bản đóng gói sẽ không dùng được AI.");

        // Hỏi lưu Scene đang sửa dở, người dùng bấm Cancel thì dừng
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // Mẫu dự án VR để sẵn IL2CPP, cần cài thêm mô-đun và công cụ C++. Mono có sẵn trong Unity trên Windows.
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

        PlayerSettings.productName = "Virtual Furniture";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;

        string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Build", "VirtualFurniture");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "VirtualFurniture.exe");

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = File.Exists(VrScenePath) ? new[] { ScenePath, VrScenePath } : new[] { ScenePath }, // cảnh đầu là cảnh mở lên trước
            locationPathName = exe,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });

        if (report.summary.result == BuildResult.Succeeded)
        {
            Debug.Log("[Đóng gói] Xong: " + exe + " (" + (report.summary.totalSize / 1048576) + " MB)");
            EditorUtility.RevealInFinder(exe);
        }
        else Debug.LogError("[Đóng gói] Thất bại, " + report.summary.totalErrors + " lỗi. Xem các dòng đỏ phía trên.");
    }
}
