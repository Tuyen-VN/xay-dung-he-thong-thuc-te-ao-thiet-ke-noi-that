using System;
using System.Collections;
using UnityEngine;

// ============================================================
// CORE 4 -> 5: Điều phối luồng AI Design.
// Câu mô tả -> AI trả JSON -> AIJsonParser kiểm tra -> RoomBuilder dựng phòng.
// Chỉ dọn phòng cũ khi đã có JSON hợp lệ, nên AI lỗi thì phòng hiện tại còn nguyên.
// ============================================================
[RequireComponent(typeof(RoomBuilder))]
public class AiDesignController : MonoBehaviour
{
    // Tệp Assets/Project/Resources/gemini_key.txt. KHÔNG đưa tệp này lên GitHub.
    private const string KeyResource = "gemini_key";

    [Tooltip("Tên mẫu Gemini. Google đổi tên mẫu khá thường xuyên, xem ai.google.dev/gemini-api/docs/models")]
    public string model = "gemini-3.5-flash-lite";
    [Tooltip("Bật để thử bằng câu trả lời mẫu, không cần mạng và API key.")]
    public bool useSampleReply = false;

    public bool IsBusy { get; private set; }

    private RoomBuilder _builder;
    private IDesignAi _ai;
    private int _ticket; // số thứ tự, để bỏ qua câu trả lời của yêu cầu đã hủy

    private void Awake() { _builder = GetComponent<RoomBuilder>(); }

    public void Submit(string userText, Action<string> say)
    {
        if (IsBusy) { say("AI đang xử lý yêu cầu trước."); return; }
        if (string.IsNullOrWhiteSpace(userText)) { say("Chưa nhập mô tả."); return; }
        if (_builder.catalog == null) { say("Chưa gán InteriorCatalog."); return; }

        if (useSampleReply) _ai = new SampleDesignAi();
        else
        {
            string key = LoadKey();
            if (key == null) { say("Chưa có API key: thiếu tệp Resources/" + KeyResource + ".txt."); return; }
            _ai = new GeminiDesignAi(model.Trim(), key);
        }

        IsBusy = true;
        say("AI đang xử lý... (Esc: hủy)");
        StartCoroutine(Run(userText.Trim(), ++_ticket, say));
    }

    public void Cancel()
    {
        if (!IsBusy) return;
        _ticket++;
        IsBusy = false;
        _ai.Cancel();
    }

    private IEnumerator Run(string userText, int ticket, Action<string> say)
    {
        AiReply reply = null;
        yield return _ai.Send(userText, _builder.catalog, r => reply = r);

        if (ticket != _ticket) yield break; // đã hủy
        IsBusy = false;
        say(Apply(reply));
    }

    private string Apply(AiReply reply)
    {
        if (reply == null) return "AI không trả lời.";
        if (reply.error != null) return reply.error;

        Debug.Log("[AI] JSON nhận được:\n" + reply.json);
        DesignRequest design;
        string error;
        if (!AIJsonParser.TryParse(reply.json, out design, out error)) return error;

        var report = _builder.Build(design);
        Debug.Log("[AI]\n" + report.Summary());
        if (report.HasError) return report.error;

        string text = "AI đã dựng phòng: " + report.OkCount() + "/" + report.entries.Count + " món.";
        return report.FailCount() > 0 || report.warnings.Count > 0 ? text + " Xem Console để biết chi tiết." : text;
    }

    private static string LoadKey()
    {
        var file = Resources.Load<TextAsset>(KeyResource);
        if (file == null) return null;
        string key = file.text.Trim().Trim('\uFEFF', '"').Trim();
        return key.Length > 0 ? key : null;
    }
}
