using System;
using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 5: Cài đặt điều khiển, lưu trên máy người dùng.
// Máy tính và VR có hai bộ riêng nên chuyển qua lại không phải chỉnh lại từ đầu.
// ============================================================
[Serializable]
public class ControlSettings
{
    // Một dòng trong bảng cài đặt
    public class Row
    {
        public string label;
        public string unit;
        public float min, max, step;
        public Func<float> get;
        public Action<float> set;

        public string Text { get { return get().ToString(step < 0.1f ? "0.00" : step < 1f ? "0.0" : "0") + " " + unit; } }
    }

    public float turnSpeed = 30f;    // độ mỗi giây, khi giữ nút xoay
    public float turnStep = 15f;     // độ, khi bấm nhanh
    public float walkSpeed = 2f;     // mét mỗi giây
    public float lookPercent = 100f; // độ nhạy khi nhìn quanh
    public bool showBar = true;      // thanh công cụ, chỉ dùng trong VR
    // Độ cao so với mắt, mét. Người dùng kéo thanh hoặc bảng tới đâu thì nhớ tới đó. Chỉ dùng trong VR.
    public float barLift = DefaultBarLift;
    public float panelLift = DefaultPanelLift;

    public const float MinLift = -0.8f, MaxLift = 1.2f;
    private const float DefaultBarLift = 0.45f, DefaultPanelLift = -0.1f;

    private const string DesktopKey = "VirtualFurniture.Desktop", VrKey = "VirtualFurniture.Vr";
    private static ControlSettings _desktop, _vr;
    private string _key;

    public static ControlSettings Desktop { get { return _desktop ?? (_desktop = Load(DesktopKey)); } }
    public static ControlSettings Vr { get { return _vr ?? (_vr = Load(VrKey)); } }

    private static ControlSettings Load(string key)
    {
        ControlSettings s = null;
        string json = PlayerPrefs.GetString(key, "");
        try { if (json != "") s = JsonUtility.FromJson<ControlSettings>(json); }
        catch (Exception) { s = null; } // hỏng thì dùng mặc định
        if (s == null) s = new ControlSettings();
        s._key = key;
        s.panelLift = Mathf.Clamp(s.panelLift, MinLift, MaxLift);
        foreach (var row in s.Rows()) row.set(Mathf.Clamp(row.get(), row.min, row.max));
        return s;
    }

    public void Save()
    {
        PlayerPrefs.SetString(_key, JsonUtility.ToJson(this, false));
        PlayerPrefs.Save();
    }

    public void Change(Row row, int direction)
    {
        row.set(Mathf.Clamp(row.get() + row.step * direction, row.min, row.max));
        Save();
    }

    public void Reset()
    {
        var d = new ControlSettings();
        turnSpeed = d.turnSpeed;
        turnStep = d.turnStep;
        walkSpeed = d.walkSpeed;
        lookPercent = d.lookPercent;
        showBar = d.showBar;
        barLift = d.barLift;
        panelLift = d.panelLift;
        Save();
    }

    public List<Row> Rows()
    {
        var rows = new List<Row>
        {
            new Row { label = "Tốc độ xoay đồ khi giữ nút", unit = "độ/giây", min = 5f, max = 120f, step = 5f, get = () => turnSpeed, set = v => turnSpeed = v },
            new Row { label = "Góc xoay khi bấm một lần", unit = "độ", min = 5f, max = 90f, step = 5f, get = () => turnStep, set = v => turnStep = v },
            new Row { label = "Tốc độ đi", unit = "m/giây", min = 0.5f, max = 5f, step = 0.5f, get = () => walkSpeed, set = v => walkSpeed = v },
            new Row { label = "Độ nhạy khi nhìn quanh", unit = "%", min = 20f, max = 300f, step = 20f, get = () => lookPercent, set = v => lookPercent = v }
        };
        if (_key == VrKey)
            rows.Add(new Row { label = "Độ cao thanh công cụ so với mắt", unit = "m", min = MinLift, max = MaxLift, step = 0.05f, get = () => barLift, set = v => barLift = v });
        return rows;
    }
}
