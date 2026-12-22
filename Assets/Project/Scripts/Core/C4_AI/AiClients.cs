using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class AiReply
{
    public string json;  // JSON thiết kế, khi thành công
    public string error; // câu báo cho người dùng, khi thất bại
}

// ============================================================
// CORE 4: Dịch vụ AI. Đổi sang dịch vụ khác hoặc máy chủ trung gian thì chỉ cần viết lớp mới.
// ============================================================
public interface IDesignAi
{
    IEnumerator Send(string userText, InteriorCatalog catalog, Action<AiReply> done);
    void Cancel();
}

// Trả lời mẫu, không cần mạng và API key. Dùng để thử luồng AI.
public class SampleDesignAi : IDesignAi
{
    public IEnumerator Send(string userText, InteriorCatalog catalog, Action<AiReply> done)
    {
        yield return new WaitForSeconds(1f);
        done(new AiReply
        {
            json = "{\"room\":{\"tags\":[\"bedroom\"]},\"furniture\":["
                 + "{\"category\":\"Bed\",\"styles\":[\"Classic\"],\"count\":1},"
                 + "{\"category\":\"Wardrobe\",\"count\":1},{\"category\":\"Desk\",\"count\":1},"
                 + "{\"category\":\"Chair\",\"count\":1}],\"unsupported\":[\"đèn ngủ\"]}"
        });
    }

    public void Cancel() { }
}

public class GeminiDesignAi : IDesignAi
{
    private const string Url = "https://generativelanguage.googleapis.com/v1beta/models/";
    private const int TimeoutSeconds = 40;

    private readonly string _model;
    private readonly string _apiKey;
    private UnityWebRequest _request;

    public GeminiDesignAi(string model, string apiKey)
    {
        _model = model;
        _apiKey = apiKey;
    }

    public void Cancel() { if (_request != null) _request.Abort(); }

    public IEnumerator Send(string userText, InteriorCatalog catalog, Action<AiReply> done)
    {
        byte[] body = Encoding.UTF8.GetBytes(AiPrompt.BuildRequestJson(userText, catalog));

        // Máy chủ quá tải (5xx) thường hết sau vài giây nên thử lại một lần
        for (int attempt = 0; ; attempt++)
        {
            using (_request = new UnityWebRequest(Url + _model + ":generateContent", "POST"))
            {
                _request.uploadHandler = new UploadHandlerRaw(body);
                _request.downloadHandler = new DownloadHandlerBuffer();
                _request.SetRequestHeader("Content-Type", "application/json");
                _request.SetRequestHeader("x-goog-api-key", _apiKey);
                _request.timeout = TimeoutSeconds;

                yield return _request.SendWebRequest();

                bool retry = attempt == 0 && _request.responseCode >= 500;
                if (!retry)
                {
                    var reply = Read(_request.responseCode, _request.downloadHandler.text, _request.error);
                    _request = null;
                    done(reply);
                    yield break;
                }
            }
            _request = null;
            yield return new WaitForSeconds(2f);
        }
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
            return Fail("Máy chủ AI đang bận (" + code + "). Thử lại sau.");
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
