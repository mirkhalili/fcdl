using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace JacquardStudio;

/// <summary>Calls the local FCC API for human-reviewed textile-design advice.</summary>
public static class AiDesignAdvisor
{
    public const string DefaultBaseUrl = "http://127.0.0.1:8082/v1";
    public const string DefaultPrompt = "برای آماده‌سازی این طرح ژاکارد، پیشنهاد کوتاه و کاربردی دربارهٔ نقش، رنگ‌ها، کنتراست، راپورت و نکات تار و پود بنویس.";
    private const int MaxImageBytes = 25 * 1024 * 1024;
    private const int MaxResponseBytes = 1024 * 1024;
    private static readonly HttpClient SharedClient = new() { Timeout = TimeSpan.FromMinutes(2) };

    public static Uri ValidateBaseUrl(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || baseUrl.Length > 2048 ||
            !Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.AbsolutePath) && uri.AbsolutePath.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException("نشانی پایهٔ FCC معتبر نیست؛ نشانی محلی با مسیر پایه مانند /v1 را وارد کنید.");

        if (!uri.IsLoopback)
            throw new ArgumentException("برای حفظ اتصال FCC-only، نشانی API باید روی همین رایانه باشد (localhost یا 127.0.0.1).");

        string basePath = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        foreach (string endpointSuffix in new[] { "/chat/completions", "/models" })
            if (basePath.EndsWith(endpointSuffix, StringComparison.OrdinalIgnoreCase))
            {
                basePath = basePath[..^endpointSuffix.Length];
                break;
            }
        return new Uri(basePath, UriKind.Absolute);
    }

    public static string PromptFingerprint(string prompt) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prompt)));

    public static async Task<IReadOnlyList<string>> ListModelsAsync(
        string baseUrl,
        string? apiKey = null,
        HttpClient? client = null,
        CancellationToken cancellationToken = default)
    {
        Uri root = ValidateBaseUrl(baseUrl);
        string modelPath = root.AbsolutePath.TrimEnd('/') + "/models";
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, modelPath));
        AddBearer(request, apiKey);
        using var response = await SendAsync(request, client, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await ReadBoundedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false));

        JsonElement data;
        if (document.RootElement.ValueKind == JsonValueKind.Array) data = document.RootElement;
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("data", out data) && data.ValueKind == JsonValueKind.Array) { }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("models", out data) && data.ValueKind == JsonValueKind.Array) { }
        else throw new InvalidDataException("پاسخ FCC فهرست مدل‌ها را ندارد؛ انتظار آرایهٔ data یا models می‌رفت.");

        var models = new List<string>();
        foreach (var item in data.EnumerateArray())
        {
            string? value = null;
            if (item.ValueKind == JsonValueKind.String) value = item.GetString();
            else if (item.ValueKind == JsonValueKind.Object)
            {
                if (item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String) value = id.GetString();
                else if (item.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String) value = name.GetString();
            }
            if (!string.IsNullOrWhiteSpace(value) && value.Length <= 200 && !models.Contains(value, StringComparer.Ordinal))
                models.Add(value);
            if (models.Count == 200) break;
        }
        return models;
    }

    /// <summary>Compatibility overload; new requests should pass an explicit prompt.</summary>
    public static Task<string> SuggestAsync(
        BitmapSource design,
        string model,
        string baseUrl = DefaultBaseUrl,
        string? apiKey = null,
        HttpClient? client = null,
        CancellationToken cancellationToken = default) =>
        SuggestAsync(design, DefaultPrompt, model, baseUrl, apiKey, client, cancellationToken);

    public static async Task<string> SuggestAsync(
        BitmapSource? design,
        string prompt,
        string model,
        string baseUrl = DefaultBaseUrl,
        string? apiKey = null,
        HttpClient? client = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 4000)
            throw new ArgumentException("پرامپت باید بین ۱ تا ۴۰۰۰ نویسه باشد.");
        if (string.IsNullOrWhiteSpace(model) || model.Length > 200)
            throw new ArgumentException("یک شناسهٔ مدل معتبر وارد کنید.");
        if (design is not null && (long)design.PixelWidth * design.PixelHeight > DesignProcessor.MaxPixels)
            throw new ArgumentException("تصویر طرح باید حداکثر چهار میلیون پیکسل باشد.");

        Uri root = ValidateBaseUrl(baseUrl);
        var endpoint = new Uri(root, root.AbsolutePath.TrimEnd('/') + "/chat/completions");
        object userContent = prompt.Trim();
        if (design is not null)
        {
            byte[] png = EncodePng(design);
            if (png.Length > MaxImageBytes) throw new ArgumentException("تصویر ارسالی بیش از ۲۵ مگابایت است.");
            string dataUrl = "data:image/png;base64," + Convert.ToBase64String(png);
            string imagePrompt = $"{prompt.Trim()}\n\nابعاد تصویر پیوست: {design.PixelWidth} × {design.PixelHeight} پیکسل.";
            userContent = new object[]
            {
                new { type = "text", text = imagePrompt },
                new { type = "image_url", image_url = new { url = dataUrl, detail = "high" } }
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        AddBearer(request, apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            model = model.Trim(),
            stream = false,
            max_tokens = 1200,
            temperature = 0.35,
            messages = new object[]
            {
                new
                {
                    role = "system",
                    content = "You are a careful textile and Jacquard design advisor. Answer the user's prompt in Persian, clearly distinguishing observations from suggestions. If artwork is attached, analyze its motif, palette, contrast, and repeat/rapport. If no artwork is attached, answer from the text alone and do not pretend to have seen an image. Never claim that a suggestion is a machine-ready loom file, and do not invent dimensions or machine compatibility."
                },
                new { role = "user", content = userContent }
            }
        }), Encoding.UTF8, "application/json");

        using var response = await SendAsync(request, client, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await ReadBoundedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false));
        JsonElement content = default;
        bool hasContent = false;
        if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("choices", out var choices) &&
            choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0 && choices[0].ValueKind == JsonValueKind.Object &&
            choices[0].TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object && message.TryGetProperty("content", out content))
            hasContent = true;
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("content", out content))
            hasContent = true;
        if (!hasContent) throw new InvalidDataException("پاسخ FCC شامل متن پیشنهاد نیست.");

        string text = ReadText(content).Trim();
        if (text.Length is < 1 or > 12000) throw new InvalidDataException("پاسخ مدل خالی یا بیش از حد طولانی است.");
        return text;
    }

    private static string ReadText(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String) return content.GetString() ?? string.Empty;
        if (content.ValueKind != JsonValueKind.Array) return string.Empty;
        var result = new StringBuilder();
        foreach (var part in content.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.String) result.AppendLine(part.GetString());
            else if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                result.AppendLine(text.GetString());
        }
        return result.ToString();
    }

    private static byte[] EncodePng(BitmapSource input)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(input));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void AddBearer(HttpRequestMessage request, string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) return;
        if (apiKey.Length > 4096 || apiKey.Any(char.IsControl)) throw new ArgumentException("کلید API معتبر نیست.");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
    }

    private static Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, HttpClient? client, CancellationToken cancellationToken) =>
        (client ?? SharedClient).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        string detail = string.Empty;
        try { detail = Encoding.UTF8.GetString(await ReadBoundedAsync(response, 4096, cancellationToken).ConfigureAwait(false)); }
        catch (IOException) { }
        detail = string.Join(' ', detail.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (detail.Length > 500) detail = detail[..500] + "…";
        string suffix = string.IsNullOrWhiteSpace(detail) ? string.Empty : " · " + detail;
        throw new InvalidOperationException($"FCC پاسخ HTTP {(int)response.StatusCode} ({response.ReasonPhrase}) داد{suffix}");
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, int maximum, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is long length && length > maximum)
            throw new InvalidDataException("پاسخ سرویس هوش مصنوعی از حد مجاز بزرگ‌تر است.");
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var chunk = new byte[8192];
        int count;
        while ((count = await input.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (output.Length + count > maximum) throw new InvalidDataException("پاسخ سرویس هوش مصنوعی از حد مجاز بزرگ‌تر است.");
            output.Write(chunk, 0, count);
        }
        return output.ToArray();
    }
}
