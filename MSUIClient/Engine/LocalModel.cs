using System.Net.Http.Headers;
using System.Text.Json;
using SkiaSharp;

namespace MSUIClient.Engine;

// Shared OpenAI-compatible chat transport. Credentials are resolved per request,
// never serialized into settings, spell sessions, prompts or diagnostics.
public sealed record LocalModel
{
    // HomeAI serves this exact unauthenticated LAN route. Keep all other HTTP
    // endpoints loopback-only, and never let a saved key follow this preset.
    public const string HomeAiEndpoint = "http://192.168.0.201:5300/v1";
    public static LocalModel HomeAiVision() => new()
    {
        Endpoint = HomeAiEndpoint, Model = "qwen4-35b-a3b-vision",
        Vision = true, DisableThinking = true, TimeoutSeconds = 600
    };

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
        bool homeAi = Endpoint?.TrimEnd('/') == HomeAiEndpoint;
        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(u.UserInfo + u.Query + u.Fragment) || !u.IsLoopback && u.Scheme != "https" && !homeAi)
            throw new ArgumentException("Use HomeAI, HTTP loopback or HTTPS without credentials or query.");
        if (homeAi && (KeyFile != "" || KeyVariable != ""))
            throw new ArgumentException("HomeAI uses plain HTTP. Clear both key fields.");
        if (string.IsNullOrWhiteSpace(Model) || KeyFile == null || KeyVariable == null ||
            KeyVariable.Length > 0 && KeyFile.Length > 0)
            throw new ArgumentException("Specify a model and at most one key source.");
        if (TimeoutSeconds is < 10 or > 900 || !float.IsFinite(Temperature) || Temperature is < 0 or > 2 || Takes is < 1 or > 4)
            throw new ArgumentException("Check timeout, temperature and takes.");
    }

    public async Task<string> TestConnection(CancellationToken token)
    {
        if (!Vision)
        {
            await Chat("Reply with OK only.", "Connection test", null, token);
            return "Connected. The model answered.";
        }

        // Same blind five-square check as the external Studio runner. A text
        // reply alone cannot establish that a backend processed the pixels.
        (string Name, SKColor Color)[] palette = [
            ("red", new(236,21,21)), ("blue", new(20,56,255)), ("green", new(0,172,52)),
            ("yellow", new(255,230,0)), ("black", new(16,16,16)), ("purple", new(134,34,207))
        ];
        Random.Shared.Shuffle(palette);
        using var bitmap = new SKBitmap(850, 200);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint();
        canvas.Clear(SKColors.White);
        for (int i = 0; i < 5; i++)
        {
            paint.Color = palette[i].Color;
            canvas.DrawRect(170*i + 15, 30, 140, 140, paint);
        }
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        string reply = await Chat("Return only the five English color words separated by spaces.",
            "Name the colors of the five squares in order from left to right.", jpeg.ToArray(), token);
        string[] colors = reply.Split([' ', ',', '.', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (!colors.SequenceEqual(palette.Take(5).Select(c => c.Name), StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Connected, but the image check failed. Check the vision model and retry.");
        return "Connected. Vision verified with five colors.";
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
