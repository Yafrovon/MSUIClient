using System.Net.Http.Headers;
using System.Text.Json;

namespace MSUIClient.Engine;

// Shared OpenAI-compatible chat transport. Credentials are resolved per request,
// never serialized into settings, spell sessions, prompts or diagnostics.
public sealed record LocalModel
{
    public string Endpoint { get; set; } = "http://127.0.0.1:8080/v1";
    public string Model { get; set; } = "local-model";
    public string KeyVariable { get; set; } = "";
    public string KeyFile { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 240;
    public float Temperature { get; set; } = .45f;
    public bool DisableThinking { get; set; }
    public bool Vision { get; set; }
    public bool Sculpt { get; set; }
    public bool HandStreams { get; set; }
    public int Takes { get; set; } = 2;

    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false
    }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };

    public void Validate()
    {
        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(u.UserInfo + u.Query + u.Fragment) || !u.IsLoopback && u.Scheme != "https")
            throw new ArgumentException("Use an HTTP loopback or HTTPS API base URL without credentials or query.");
        if (string.IsNullOrWhiteSpace(Model) || KeyFile == null || KeyVariable == null ||
            KeyVariable.Length > 0 && KeyFile.Length > 0)
            throw new ArgumentException("Specify a model and at most one key source.");
        if (TimeoutSeconds is < 10 or > 900 || !float.IsFinite(Temperature) || Temperature is < 0 or > 2 || Takes is < 1 or > 4)
            throw new ArgumentException("Check timeout, temperature and takes.");
    }

    public async Task<string> Chat(string instructions, string prompt, byte[]? jpeg, CancellationToken token)
    {
        Validate();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
        var ct = deadline.Token;
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint.TrimEnd('/') + "/chat/completions");
        if (KeyFile.Length > 0 || KeyVariable.Length > 0)
        {
            string? key = KeyFile.Length > 0 ? (await File.ReadAllTextAsync(KeyFile, ct)).Trim()
                : Environment.GetEnvironmentVariable(KeyVariable)?.Trim();
            if (string.IsNullOrEmpty(key) || key.Length > 4096 || key.Any(char.IsWhiteSpace))
                throw new InvalidOperationException("Missing or invalid model key. Check your key source.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }
        object content = prompt;
        if (jpeg != null)
        {
            if (!Vision) throw new InvalidOperationException("Enable vision before sending a preview.");
            content = new object[] {
                new { type = "image_url", image_url = new { url = "data:image/jpeg;base64," + Convert.ToBase64String(jpeg) } },
                new { type = "text", text = prompt }
            };
        }
        var body = new Dictionary<string,object>
        {
            ["model"] = Model, ["temperature"] = Temperature, ["max_tokens"] = 1400, ["stream"] = false,
            ["messages"] = new object[] { new { role = "system", content = instructions }, new { role = "user", content } }
        };
        if (DisableThinking)
        {
            body["reasoning_effort"] = "none";
            body["chat_template_kwargs"] = new { enable_thinking = false };
        }
        request.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        using var response = await Client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Model HTTP {(int)response.StatusCode}. Check URL, key, model and capabilities.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        string? text = json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("Empty model answer. Check thinking mode.");
        return text.Trim();
    }
}
