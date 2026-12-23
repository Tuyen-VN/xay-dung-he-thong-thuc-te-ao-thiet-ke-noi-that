using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class AiReply
{
    public string json;  // JSON thiết kế, khi thành công
    public string model; // mẫu đã trả lời
    public string error; // câu báo cho người dùng, khi thất bại
}

// ============================================================
// CORE 4: Dịch vụ AI. Đổi sang dịch vụ khác hoặc máy chủ trung gian thì chỉ cần viết lớp mới.
// ============================================================
public interface IDesignAi
{
    IEnumerator Send(string requestJson, Action<AiReply> done);
    void Cancel();
}

// Trả lời mẫu, không cần mạng và API key. Dùng để thử luồng AI.
public class SampleDesignAi : IDesignAi
{
    private readonly string _json;

    public SampleDesignAi(string json) { _json = json; }

    public IEnumerator Send(string requestJson, Action<AiReply> done)
    {
        yield return new WaitForSeconds(1f);
        done(new AiReply { json = _json });
    }

    public void Cancel() { }
}

public class GeminiDesignAi : IDesignAi
{
    private const string Url = "https://generativelanguage.googleapis.com/v1beta/models/";
    private const int TimeoutSeconds = 40;

    private readonly List<string> _models; // mẫu chính đứng đầu, sau đó là các mẫu dự phòng
    private readonly string _apiKey;
    private readonly Action<string> _progress;
    private UnityWebRequest _request;
    private bool _cancelled;

    public GeminiDesignAi(List<string> models, string apiKey, Action<string> progress)
    {
        _models = models;
        _apiKey = apiKey;
        _progress = progress;
    }

    public void Cancel()
    {
        _cancelled = true;
        if (_request != null) _request.Abort();
    }

    public IEnumerator Send(string requestJson, Action<AiReply> done)
    {
        byte[] body = Encoding.UTF8.GetBytes(requestJson);

        // Quá tải thường chỉ kéo dài vài giây và chỉ ở một mẫu: thử lại mẫu chính, rồi lần lượt các mẫu dự phòng,
        // cuối cùng quay lại mẫu chính một lần nữa.
        var plan = new List<string> { _models[0] };
        plan.AddRange(_models);
        if (_models.Count > 1) plan.Add(_models[0]);

        AiReply first = null;
        for (int i = 0; i < plan.Count; i++)
        {
            if (i > 0)
            {
                _progress("Máy chủ AI đang bận, thử lại với " + plan[i] + "... (Esc: hủy)");
                yield return new WaitForSeconds(plan[i] == plan[i - 1] ? 2f : 1f);
            }
            if (_cancelled) yield break;

            long code;
            AiReply reply;
            using (_request = new UnityWebRequest(Url + plan[i] + ":generateContent", "POST"))
            {
                _request.uploadHandler = new UploadHandlerRaw(body);
                _request.downloadHandler = new DownloadHandlerBuffer();
                _request.SetRequestHeader("Content-Type", "application/json");
                _request.SetRequestHeader("x-goog-api-key", _apiKey);
                _request.timeout = TimeoutSeconds;

                yield return _request.SendWebRequest();

                code = _request.responseCode;
                reply = Read(code, _request.downloadHandler.text, _request.error);
                reply.model = plan[i];
            }
            _request = null;
            if (_cancelled) yield break;

            if (first == null) first = reply;
            // 5xx: quá tải. 429: hết lượt của riêng mẫu này. Mẫu dự phòng lỗi kiểu gì cũng bỏ qua để thử mẫu kế.
            bool tryNext = code >= 500 || code == 429 || (code >= 400 && plan[i] != _models[0]);
            if (!tryNext) { done(reply); yield break; }
        }
        done(first); // báo lỗi của mẫu chính, vì đó là lỗi người dùng cần biết
    }

    // Tách riêng để kiểm thử được mà không cần mạng
    public static AiReply Read(long code, string text, string networkError)
    {
        if (code == 0) return Fail("Không kết nối được tới AI. Kiểm tra mạng. (" + networkError + ")");

        GeminiResponse r = null;
        try { r = JsonUtility.FromJson<GeminiResponse>(text); }
        catch (Exception) { /* xử lý bên dưới */ }

        if (code != 200)
        {
            if (r != null && r.error != null && !string.IsNullOrEmpty(r.error.message))
                Debug.LogWarning("[AI] Gemini báo lỗi " + code + ": " + r.error.message);
            if (code == 400 || code == 401 || code == 403) return Fail("API key không hợp lệ hoặc yêu cầu bị từ chối. Xem Console.");
            if (code == 404) return Fail("Không tìm thấy mẫu AI này. Đổi ô Model trong AiDesignController.");
            if (code == 429) return Fail("Đã hết lượt miễn phí lúc này. Chờ một lát rồi thử lại.");
            return Fail("Máy chủ AI đang bận (" + code + "). Chờ một phút rồi bấm lại phím vừa dùng, câu của bạn vẫn còn đó.");
        }

        var sb = new StringBuilder();
        if (r != null && r.candidates != null && r.candidates.Count > 0
            && r.candidates[0].content != null && r.candidates[0].content.parts != null)
            foreach (var p in r.candidates[0].content.parts)
                if (!p.thought) sb.Append(p.text);

        return sb.Length > 0 ? new AiReply { json = sb.ToString() } : Fail("AI không trả lời được yêu cầu này. Hãy diễn đạt lại.");
    }

    private static AiReply Fail(string error) { return new AiReply { error = error }; }

    [Serializable] public class GeminiResponse { public List<Candidate> candidates; public ApiError error; }
    [Serializable] public class Candidate { public Content content; }
    [Serializable] public class Content { public List<Part> parts; }
    [Serializable] public class Part { public string text; public bool thought; }
    [Serializable] public class ApiError { public int code; public string message; }
}
