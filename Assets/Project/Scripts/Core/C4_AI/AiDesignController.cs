using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ============================================================
// CORE 4 -> 5: Điều phối luồng AI Design.
// Phòng mới: câu mô tả -> AI trả JSON -> AIJsonParser kiểm tra -> RoomBuilder dựng phòng.
// Sửa phòng: câu yêu cầu + danh sách món -> AI trả lệnh -> AiEditExecutor -> FurniturePlacer.
// Chỉ dọn phòng cũ khi đã có JSON hợp lệ, nên AI lỗi thì phòng hiện tại còn nguyên.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class AiDesignController : MonoBehaviour
{
    // Tệp Assets/Project/Resources/gemini_key.txt. KHÔNG đưa tệp này lên GitHub.
    private const string KeyResource = "gemini_key";

    [Tooltip("Tên mẫu Gemini. Google đổi tên mẫu khá thường xuyên, xem ai.google.dev/gemini-api/docs/models")]
    public string model = "gemini-3.5-flash-lite";
    [Tooltip("Dùng khi mẫu chính quá tải hoặc hết lượt. Cách nhau bằng dấu phẩy, để trống nếu không cần.")]
    public string fallbackModels = "gemini-3.8-flash, gemini-4-hydrogen";
    [Tooltip("Bật để thử bằng câu trả lời mẫu, không cần mạng và API key.")]
    public bool useSampleReply = false;

    public bool IsBusy { get; private set; }

    // Lần gửi gần nhất bị hủy hoặc hỏng vì mạng, máy chủ: câu của người dùng chưa được xử lý
    public bool LastFailed { get; private set; }

    // Câu AI đang chờ người dùng trả lời, rỗng nếu không có
    public string PendingQuestion { get; private set; }

    private string _pendingText = "";
    private string _askedText = "";
    private RoomBuilder _builder;
    private IDesignAi _ai;
    private int _ticket; // số thứ tự, để bỏ qua câu trả lời của yêu cầu đã hủy

    private void Awake()
    {
        _builder = GetComponent<RoomBuilder>();
        PendingQuestion = "";
    }

    // Dựng phòng mới từ câu mô tả
    public void Submit(string userText, Action<string> say)
    {
        if (_builder.catalog == null) { say("Chưa gán InteriorCatalog."); return; }
        const string Sample = "{\"room\":{\"tags\":[\"bedroom\"]},\"furniture\":["
            + "{\"category\":\"Bed\",\"styles\":[\"Classic\"],\"count\":1},{\"category\":\"Wardrobe\",\"count\":1},"
            + "{\"category\":\"Desk\",\"count\":1},{\"category\":\"Chair\",\"count\":1}],\"unsupported\":[\"đèn ngủ\"]}";
        Begin(userText, t => AiPrompt.ForNewRoom(t, _builder.catalog), Sample, ApplyNewRoom, say);
    }

    // Sửa phòng đang có. 'context' cho biết người dùng đang chọn món nào, đứng đâu, đánh dấu chỗ nào.
    public void SubmitEdit(string userText, EditContext context, Action<string> say)
    {
        if (_builder.Current == null) { say("Chưa có phòng để sửa."); return; }
        var index = new RoomIndex(_builder.Current, context);

        // AI vừa hỏi lại thì gửi kèm câu trước, để người dùng chỉ cần trả lời ngắn
        string full = PendingQuestion == "" ? userText
            : "Câu trước: " + _pendingText + "\nBạn đã hỏi: " + PendingQuestion + "\nCâu mới: " + userText;
        _askedText = string.IsNullOrWhiteSpace(userText) ? "" : full;
        Begin(userText, t => AiPrompt.ForEdit(full, index.Description, _builder.catalog), index.SampleCommands(), json => ApplyEdit(json, userText, index, context), say);
    }

    private void Begin(string userText, Func<string, string> buildRequest, string sample,
                       Func<string, string> apply, Action<string> say)
    {
        if (IsBusy) { say("AI đang xử lý yêu cầu trước."); return; }
        if (string.IsNullOrWhiteSpace(userText)) { say("Chưa nhập yêu cầu."); return; }

        if (useSampleReply) _ai = new SampleDesignAi(sample);
        else
        {
            string key = LoadKey();
            if (key == null) { say("Chưa có API key: thiếu tệp Resources/" + KeyResource + ".txt."); return; }
            _ai = new GeminiDesignAi(Models(), key, say);
        }

        Debug.Log("[AI] Yêu cầu: " + userText.Trim());
        IsBusy = true;
        LastFailed = false;
        say((useSampleReply ? "[CÂU TRẢ LỜI MẪU] " : "") + "AI đang xử lý... (Esc: hủy)");
        StartCoroutine(Run(buildRequest(userText.Trim()), ++_ticket, apply, say));
    }

    public void Cancel()
    {
        if (!IsBusy) return;
        _ticket++;
        IsBusy = false;
        LastFailed = true;
        _ai.Cancel();
    }

    private IEnumerator Run(string requestJson, int ticket, Func<string, string> apply, Action<string> say)
    {
        AiReply reply = null;
        yield return _ai.Send(requestJson, r => reply = r);

        if (ticket != _ticket) yield break; // đã hủy
        IsBusy = false;
        LastFailed = reply == null || reply.error != null;
        if (reply == null) say("AI không trả lời.");
        else if (reply.error != null) say(reply.error);
        else
        {
            Debug.Log((useSampleReply ? "[AI] JSON MẪU (chưa gọi Gemini):\n" : "[AI] JSON nhận được từ " + reply.model + ":\n") + reply.json);
            say(apply(reply.json));
        }
    }

    private string ApplyNewRoom(string json)
    {
        DesignRequest design;
        string error;
        if (!AIJsonParser.TryParse(json, out design, out error)) return error;
        PendingQuestion = "";
        foreach (var r in design.furniture) AddNote(design.warnings, r);

        var session = GetComponent<DesignSession>();
        var before = session != null ? session.Snapshot() : null;
        var report = _builder.Build(design);
        if (session != null) session.Remember(before);

        Debug.Log("[AI]\n" + report.Summary());
        if (report.HasError) return report.error;

        if (design.emptyRoom) return "AI đã tạo phòng trống. Bấm G để nhờ AI thêm đồ, hoặc Tab để tự chọn.";

        string text = "AI đã dựng phòng: " + report.OkCount() + "/" + report.entries.Count + " món.";
        // Nêu luôn lý do đầu tiên, vì bản đóng gói không có Console để xem
        foreach (var e in report.entries)
            if (!e.success) return text + " " + e.category + ": " + e.note;
        return design.warnings.Count > 0 ? text + " " + design.warnings[0] : text;
    }

    private void AddNote(List<string> notes, FurnitureRequest request)
    {
        string note = FurnitureSelector.UseAvailableCategory(_builder.catalog.furniture, request);
        if (note != null && !notes.Contains(note)) notes.Add(note);
    }

    private string ApplyEdit(string json, string userText, RoomIndex index, EditContext context)
    {
        EditPlan plan;
        string error;
        AiEditParser.TryParse(json, out plan, out error);
        AiEditParser.ApplySizeWish(userText, plan, index.IdOf(index.Selected));
        bool ok = plan.commands.Count > 0;
        PendingQuestion = ok ? "" : plan.question;
        _pendingText = _askedText;
        if (!ok) return error + (PendingQuestion != "" ? " (Bấm G để trả lời)" : "");
        foreach (var c in plan.commands)
            if (!c.sameCategory && c.action <= EditAction.Add) AddNote(plan.notes, c.request);

        var session = GetComponent<DesignSession>();
        var before = session != null ? session.Snapshot() : null;
        var result = AiEditExecutor.Run(plan, index, _builder.Current, _builder.Placer);

        // Lệnh thay món thiếu chỗ: dời thử đồ xung quanh cho người dùng xem rồi mới hỏi
        ChangeProposal proposal = null;
        if (result.pending.Count > 0 && session != null)
        {
            var fallback = session.Snapshot();
            proposal = AiEditExecutor.Propose(result, _builder.Current, _builder.Placer);
            if (proposal != null) session.Propose(proposal, before, fallback, result.done > 0);
        }
        if (proposal == null && result.done > 0 && session != null) session.Remember(before);
        if (result.markUsed && context.markUsed != null) context.markUsed();

        Debug.Log("[AI] Đã làm " + result.done + "/" + plan.commands.Count + " lệnh.\n  " + string.Join("\n  ", result.lines)
                  + (plan.notes.Count > 0 ? "\n  [GHI CHÚ] " + string.Join(" ", plan.notes) : ""));

        string text = "AI đã sửa " + result.done + "/" + plan.commands.Count + " việc.";
        if (proposal != null) return text + " Còn việc đổi món cần dời đồ xung quanh, hãy chọn Chấp nhận hoặc Từ chối.";
        if (result.done > 0) text += " (U: hoàn tác)";
        if (result.firstFailure != null) text += " " + result.firstFailure;
        else if (plan.notes.Count > 0) text += " " + plan.notes[0];
        return text;
    }

    private List<string> Models()
    {
        var models = new List<string> { model.Trim() };
        foreach (var name in (fallbackModels ?? "").Split(','))
            if (name.Trim() != "" && !models.Contains(name.Trim())) models.Add(name.Trim());
        return models;
    }

    private static string LoadKey()
    {
        var file = Resources.Load<TextAsset>(KeyResource);
        if (file == null) return null;
        string key = file.text.Trim().Trim('\uFEFF', '"').Trim();
        return key.Length > 0 ? key : null;
    }
}
