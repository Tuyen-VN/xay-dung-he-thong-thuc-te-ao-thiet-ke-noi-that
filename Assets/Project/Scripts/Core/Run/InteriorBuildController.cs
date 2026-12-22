using UnityEngine;

public class InteriorBuildController : MonoBehaviour
{
    public RoomBuilder builder;
    public bool buildOnStart = true;

    [TextArea(8, 24)]
    public string aiJson =
@"{
  ""room"": { ""tags"": [""bedroom"", ""modern""] },
  ""furniture"": [
    { ""category"": ""Table"" },
    { ""category"": ""Chair"", ""count"": 2 }
  ]
}";

    public RoomBuildReport LastReport { get; private set; }

    private void Start()
    {
        if (buildOnStart) Build();
    }

    [ContextMenu("Build")]
    public void Build()
    {
        if (builder == null) { Debug.LogError("[InteriorBuild] Chưa gán RoomBuilder."); return; }

        DesignRequest design;
        string error;
        if (!AIJsonParser.TryParse(aiJson, out design, out error))
        {
            Debug.LogError("[InteriorBuild] " + error);
            return;
        }

        LastReport = builder.Build(design);
        Debug.Log("[InteriorBuild]\n" + LastReport.Summary());
    }

    [ContextMenu("Clear")]
    public void Clear()
    {
        if (builder != null) builder.Clear();
    }
}