using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// ============================================================
// CORE 5: Điều phối lưu, tải, xóa bản ghi thiết kế.
// Bàn phím, giao diện và VR đều gọi vào đây. DesktopInteraction tự thêm nếu chưa có.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class DesignSession : MonoBehaviour
{
    private const string NamePrefix = "Thiết kế ";

    private const int MaxUndo = 30;

    private RoomBuilder _builder;
    private readonly List<SavedDesign> _undo = new List<SavedDesign>();

    // Bản ghi đang mở, null nếu phòng này chưa lưu lần nào
    private string _openId;
    private string _savedState; // nội dung phòng ở lần lưu hoặc mở gần nhất
    public string OpenName { get; private set; }

    private void Awake()
    {
        _builder = GetComponent<RoomBuilder>();
        _builder.RoomBuilt += OnRoomBuilt;
    }

    // ------------------------------------------------------------ Mang phòng sang cảnh khác
    private static SavedDesign _carried;

    public void CarryToNextScene() { _carried = Snapshot(); }

    private void Start()
    {
        if (_carried == null) return;
        var design = _carried;
        _carried = null;
        var report = _builder.BuildFromSave(design);
        if (report.HasError) Debug.LogError("[Design] Không mang phòng sang được: " + report.error);
        else SetOpen(design.openId, design.designName, design.savedState);
    }

    private void OnDestroy() { if (_builder != null) _builder.RoomBuilt -= OnRoomBuilt; }

    // Phòng mới thì chưa thuộc bản ghi nào. Load() sẽ gán lại sau khi dựng xong.
    private void OnRoomBuilt(RoomContext room) { SetOpen(null, null, null); }

    // Phòng có thay đổi chưa lưu. Phòng trống vừa tạo thì không có gì để mất.
    public bool HasUnsaved
    {
        get
        {
            if (_builder.Current == null || (_openId == null && _builder.Current.Placed.Count == 0)) return false;
            return State() != _savedState;
        }
    }

    // Làm tròn để sai số nhỏ sau khi dựng lại phòng không bị coi là thay đổi
    private string State()
    {
        var design = Capture(_builder.Current, "");
        return design.roomId + ";" + string.Join(";", design.furniture.Select(f =>
            f.furnitureId + "/" + f.localPosition.x.ToString("0.00") + "/" + f.localPosition.z.ToString("0.00") + "/"
            + Mathf.Round(f.rotationY) % 360f + "/" + f.colors));
    }

    private void SetOpen(string id, string name, string savedState)
    {
        _openId = id;
        _savedState = savedState;
        OpenName = id != null ? name : null;
    }

    // ------------------------------------------------------------ Hoàn tác
    // Cách dùng: chụp lại phòng TRƯỚC khi sửa, sửa thành công thì gọi Remember().
    // Mỗi bản chụp chỉ là danh sách món và tọa độ, giống bản ghi đã lưu.
    public SavedDesign Snapshot()
    {
        if (_builder.Current == null) return null;
        var design = Capture(_builder.Current, OpenName);
        design.openId = _openId;
        design.savedState = _savedState;
        return design;
    }

    public void Remember(SavedDesign before)
    {
        if (before == null) return;
        _undo.Add(before);
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
    }

    public bool CanUndo { get { return _undo.Count > 0; } }

    public string Undo()
    {
        if (_undo.Count == 0) return "Không còn gì để hoàn tác.";
        var before = _undo[_undo.Count - 1];
        _undo.RemoveAt(_undo.Count - 1);

        var report = _builder.BuildFromSave(before, false);
        if (!report.HasError) SetOpen(before.openId, before.designName, before.savedState);
        return report.HasError ? "Không hoàn tác được: " + report.error
                               : "Đã hoàn tác. Còn " + _undo.Count + " bước.";
    }

    // ------------------------------------------------------------ Đổi mẫu
    // Nút Đổi mẫu, Lớn hơn, Nhỏ hơn trên máy tính và trong VR đều đi qua đây.
    // Trả về món mới, hoặc chính món cũ nếu không đổi được.
    public PlacedFurniture Swap(PlacedFurniture old, SizeWish size, out string message)
    {
        var placer = _builder.Placer;
        var request = new FurnitureRequest { category = old.data.category, size = size };
        var options = placer.ReplacementsFor(old, request);
        if (options.Count == 0)
        {
            message = size == SizeWish.Any ? "Catalog không có món khác cùng loại." : FurniturePlacer.NoOption(size);
            return old;
        }

        string oldName = old.data.furnitureName, reason = "";
        var before = Snapshot();
        PlacedFurniture replaced = null;
        if (size != SizeWish.Any) placer.ReplaceMatching(old, request, out replaced, out reason);
        else foreach (var data in options)
            if (placer.Replace(old, data, out replaced, placer.ShiftLimit(old, data)).ok) break;

        if (replaced != null)
        {
            Remember(before);
            message = "Đã thay: " + oldName + " -> " + replaced.data.furnitureName;
            return replaced;
        }

        // Không món nào vừa sẵn: thử dời đồ xung quanh rồi hỏi người dùng
        var proposal = new ChangeProposal();
        if (proposal.TryReplace(old, options, _builder.Current, placer, out reason))
        {
            Propose(proposal, before, before, false);
            message = "Cần dời đồ xung quanh để đổi món, hãy chọn Chấp nhận hoặc Từ chối.";
        }
        else message = "Không thay được, giữ món cũ. " + reason;
        return old;
    }

    // ------------------------------------------------------------ Đề xuất chờ người dùng quyết định
    // Khác null: phòng đang ở trạng thái xem trước, chưa được sửa gì khác.
    public ChangeProposal Proposal { get; private set; }

    // before: phòng trước cả câu lệnh, để hoàn tác. fallback: phòng cần trở về nếu từ chối.
    // othersDone: trong cùng câu đã có việc khác làm xong, từ chối thì vẫn giữ các việc đó.
    public void Propose(ChangeProposal proposal, SavedDesign before, SavedDesign fallback, bool othersDone)
    {
        proposal.before = before;
        proposal.fallback = fallback;
        proposal.othersDone = othersDone;
        Proposal = proposal;
        Debug.Log("[Đề xuất]\n  " + string.Join("\n  ", proposal.lines));
    }

    public string Decide(bool accepted)
    {
        var p = Proposal;
        Proposal = null;
        if (accepted)
        {
            Remember(p.before);
            return "Đã chấp nhận, đổi món và dời đồ xong. (U: hoàn tác)";
        }

        var report = _builder.BuildFromSave(p.fallback, false);
        if (p.othersDone) Remember(p.before);
        if (report.HasError) return "Không trở về được phòng cũ: " + report.error;
        return p.othersDone ? "Đã từ chối đổi món. Các việc khác trong câu vẫn giữ. (U: hoàn tác)"
                            : "Đã từ chối, phòng giữ nguyên như cũ.";
    }

    // ------------------------------------------------------------ Bản ghi
    // Các hàm dưới đây trả về câu thông báo cho người dùng.

    // Ghi vào bản đang mở. Phòng chưa lưu lần nào, hoặc bản đó đã bị xóa, thì tạo bản mới.
    public string Save()
    {
        if (_builder.Current == null) return "Chưa có phòng để lưu.";
        if (!DesignStorage.Exists(_openId)) return SaveNew();

        var design = Capture(_builder.Current, OpenName);
        string error;
        if (!DesignStorage.TryUpdate(_openId, design, out error)) return error;
        _savedState = State();
        return "Đã lưu vào '" + OpenName + "' (" + design.furniture.Count + " món).";
    }

    // Luôn tạo bản ghi mới, không đụng tới các bản đã lưu
    public string SaveNew()
    {
        if (_builder.Current == null) return "Chưa có phòng để lưu.";

        var design = Capture(_builder.Current, NextName());
        string id, error;
        if (!DesignStorage.TryAdd(design, out id, out error)) return error;
        SetOpen(id, design.designName, State());
        return "Đã lưu bản mới '" + design.designName + "' (" + design.furniture.Count + " món).";
    }

    // Bản ghi lỗi hoặc thiếu mẫu phòng thì phòng hiện tại được giữ nguyên
    public string Load(string id)
    {
        SavedDesign design;
        string error;
        if (!DesignStorage.TryLoad(id, out design, out error)) return error;

        var before = Snapshot();
        var report = _builder.BuildFromSave(design);
        if (report.HasError) return "Không tải được: " + report.error;
        SetOpen(id, design.designName, State());
        Remember(before);

        Debug.Log("[Design]\n" + report.Summary());
        string text = "Đã tải '" + design.designName + "' (" + report.OkCount() + "/" + report.entries.Count + " món).";
        return report.FailCount() > 0 ? text + " Xem Console để biết món bị thiếu." : text;
    }

    public string Delete(DesignRecord record)
    {
        string error;
        if (!DesignStorage.TryDelete(record.id, out error)) return error;
        if (record.id == _openId) SetOpen(null, null, null);
        return "Đã xóa bản ghi '" + (record.design != null ? record.design.designName : record.id) + "'.";
    }

    // "Thiết kế N", N lớn hơn mọi số đang có
    private static string NextName()
    {
        int max = 0;
        foreach (var r in DesignStorage.List())
        {
            int n;
            if (r.design != null && r.design.designName != null && r.design.designName.StartsWith(NamePrefix)
                && int.TryParse(r.design.designName.Substring(NamePrefix.Length), out n) && n > max) max = n;
        }
        return NamePrefix + (max + 1);
    }

    private static SavedDesign Capture(RoomContext room, string name)
    {
        var root = room.Room.transform;
        var design = new SavedDesign
        {
            schemaVersion = SavedDesign.CurrentVersion,
            designName = name,
            savedAt = DateTime.Now.ToString("s"),
            roomId = room.Template.roomId
        };
        foreach (var pf in room.Placed)
        {
            design.furniture.Add(new SavedFurniture
            {
                furnitureId = pf.data.furnitureId,
                category = pf.data.category.ToString(),
                furnitureName = pf.data.furnitureName,
                slotId = pf.slot != null ? pf.slot.slotId : "",
                localPosition = root.InverseTransformPoint(pf.FloorPosition),
                rotationY = (Quaternion.Inverse(root.rotation) * pf.box.rotation).eulerAngles.y,
                colors = pf.colors
            });
        }
        return design;
    }
}
