using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

// ============================================================
// Tạo cảnh VR từ cảnh Prototype_Bedroom: thay camera máy tính bằng XR Origin,
// thay DesktopInteraction bằng VrInteraction, thêm bộ giả lập kính của Unity.
// Cảnh máy tính không bị sửa. Chạy lại thì cảnh VR được tạo mới.
// ============================================================
public static class VrSceneTool
{
    private const string MenuPath = "Tools/Virtual Furniture/Tao canh VR gia lap";
    private const string SourcePath = "Assets/Project/Test/Prototype_Bedroom.unity";
    private const string TargetPath = "Assets/Project/Test/Prototype_Bedroom_VR.unity";
    private const string Package = "com.unity.xr.interaction.toolkit";
    private const string SimulatorSample = "XR Interaction Simulator";
    private const string RigName = "XR Origin (XR Rig)";
    private const string PendingKey = "VirtualFurniture.CreateVrScene";

    [MenuItem(MenuPath)]
    private static void Create()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Cảnh VR] Hãy dừng Play trước."); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var simulator = FindPrefab(SimulatorSample);
        if (simulator == null)
        {
            // Nhập bộ giả lập xong Unity sẽ biên dịch lại, sau đó Resume() chạy tiếp
            var sample = Sample.FindByPackage(Package, "").FirstOrDefault(s => s.displayName == SimulatorSample);
            if (string.IsNullOrEmpty(sample.displayName))
            {
                Debug.LogError("[Cảnh VR] Không thấy mẫu '" + SimulatorSample + "' trong gói XR Interaction Toolkit.");
                return;
            }
            Debug.Log("[Cảnh VR] Đang nhập bộ giả lập, chờ Unity biên dịch xong...");
            SessionState.SetBool(PendingKey, true);
            if (!sample.Import(Sample.ImportOptions.OverridePreviousImports))
            {
                SessionState.EraseBool(PendingKey);
                Debug.LogError("[Cảnh VR] Không nhập được bộ giả lập.");
            }
            return;
        }
        Build(simulator);
    }

    [InitializeOnLoadMethod]
    private static void Resume()
    {
        if (!SessionState.GetBool(PendingKey, false)) return;
        SessionState.EraseBool(PendingKey);
        EditorApplication.delayCall += Create;
    }

    private static void Build(GameObject simulator)
    {
        var rigPrefab = FindPrefab(RigName);
        if (rigPrefab == null) { Debug.LogError("[Cảnh VR] Không thấy prefab '" + RigName + "' trong Starter Assets."); return; }

        var scene = EditorSceneManager.OpenScene(SourcePath, OpenSceneMode.Single);
        if (!EditorSceneManager.SaveScene(scene, TargetPath, true)) { Debug.LogError("[Cảnh VR] Không ghi được " + TargetPath); return; }
        AssetDatabase.Refresh();
        scene = EditorSceneManager.OpenScene(TargetPath, OpenSceneMode.Single);

        foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(camera.gameObject);

        var builder = Object.FindFirstObjectByType<RoomBuilder>();
        if (builder == null) { Debug.LogError("[Cảnh VR] Cảnh gốc không có RoomBuilder."); return; }
        var desktop = builder.GetComponent<DesktopInteraction>();
        if (desktop != null) Object.DestroyImmediate(desktop);
        if (builder.GetComponent<VrInteraction>() == null) builder.gameObject.AddComponent<VrInteraction>();

        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
        // Tách khỏi prefab gốc để các chỉnh sửa dưới đây được lưu chắc chắn vào cảnh
        PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
        PrepareRig(rig);

        if (Object.FindFirstObjectByType<XRInteractionManager>() == null)
            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
        PrefabUtility.InstantiatePrefab(simulator, scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Cảnh VR] Xong: " + TargetPath + ". Bấm Play để thử.");
    }

    private static void PrepareRig(GameObject rig)
    {
        // Lúc mở ứng dụng chưa có sàn, để trọng lực thì người dùng sẽ rơi
        foreach (var t in rig.GetComponentsInChildren<Transform>(true))
            if (t.name == "Gravity" || t.name == "Jump") t.gameObject.SetActive(false);

        // Khối va chạm của người dùng bị tính là vật cản khi kiểm tra chỗ đặt đồ
        foreach (var body in rig.GetComponentsInChildren<CharacterController>(true)) Object.DestroyImmediate(body);
        foreach (var transformer in rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.XRBodyTransformer>(true))
            transformer.useCharacterControllerIfExists = false;

        var origin = rig.GetComponent<XROrigin>();
        if (origin != null && origin.Camera != null) origin.Camera.nearClipPlane = 0.05f; // đứng sát đồ không bị cắt hình
    }

    private static GameObject FindPrefab(string name)
    {
        return AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Samples" }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => System.IO.Path.GetFileNameWithoutExtension(p) == name)
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>).FirstOrDefault(p => p != null);
    }
}
