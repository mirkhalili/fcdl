using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace JacquardStudio;

/// <summary>
/// Calls an OpenAI-compatible Chat Completions endpoint for human-reviewed textile-design advice.
/// The default endpoint is the local FCC API; this client is an independent implementation and
/// does not include or redistribute code from FCC.
/// </summary>
public static class AiDesignAdvisor
{
    public const string DefaultBaseUrl = "http://127.0.0.1:8082/v1";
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
            throw new ArgumentException("نشانی پایهٔ API معتبر نیست؛ از HTTPS یا نشانی محلی FCC استفاده کنید.");

        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
            throw new ArgumentException("برای ارسال بدون TLS فقط نشانی loopback محلی مجاز است؛ سرویس راه‌دور باید HTTPS باشد.");

        return new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/'), UriKind.Absolute);
    }

    public static async Task<IReadOnlyList<string>> ListModelsAsync(
        string baseUrl,
        string? apiKey = null,
        HttpClient? client = null,
        CancellationToken cancellationToken = default)
    {
        Uri root = ValidateBaseUrl(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, root.AbsolutePath.TrimEnd('/') + "/models?view=messages"));
        AddBearer(request, apiKey);
        using var response = await SendAsync(request, client, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response);
        using var document = JsonDocument.Parse(await ReadBoundedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false));
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("فهرست مدل‌های سرویس قالب شناخته‌شده‌ای ندارد.");

        var models = new List<string>();
        foreach (var item in data.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
                continue;
            var value = id.GetString();
            if (!string.IsNullOrWhiteSpace(value) && value.Length <= 200 && !models.Contains(value, StringComparer.Ordinal))
                models.Add(value);
            if (models.Count == 200) break;
        }
        return models;
    }

    public static async Task<string> SuggestAsync(
        BitmapSource design,
        string model,
        string baseUrl = DefaultBaseUrl,
        string? apiKey = null,
        HttpClient? client = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (string.IsNullOrWhiteSpace(model) || model.Length > 200)
            throw new ArgumentException("یک شناسهٔ مدل معتبر وارد کنید.");
        if ((long)design.PixelWidth * design.PixelHeight > DesignProcessor.MaxPixels)
            throw new ArgumentException("تصویر طرح باید حداکثر چهار میلیون پیکسل باشد.");

        Uri root = ValidateBaseUrl(baseUrl);
        var endpoint = new Uri(root, root.AbsolutePath.TrimEnd('/') + "/chat/completions");
        byte[] png = EncodePng(design);
        if (png.Length > MaxImageBytes) throw new ArgumentException("تصویر ارسالی بیش از ۲۵ مگابایت است.");
        string dataUrl = "data:image/png;base64," + Convert.ToBase64String(png);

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
                    content = "You are a careful textile and Jacquard design advisor. Analyze the supplied artwork and return a concise, practical design brief in Persian. Describe motif, palette, repeat/rapport, contrast, and useful warp/weft considerations. Distinguish observations from suggestions. Never claim that an image is a machine-ready loom file, and do not invent dimensions or machine compatibility."
                },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = $"برای این طرح با ابعاد {design.PixelWidth} × {design.PixelHeight} پیکسل، پیشنهاد حرفه‌ای برای آماده‌سازی نقش ژاکارد بنویس. خروجی را کوتاه، فارسی، کاربردی و قابل بازبینی نگه دار." },
                        new { type = "image_url", image_url = new { url = dataUrl, detail = "high" } }
                    }
                }
            }
        }), Encoding.UTF8, "application/json");

        using var response = await SendAsync(request, client, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response);
        using var document = JsonDocument.Parse(await ReadBoundedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false));
        if (!document.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0 ||
            !choices[0].TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content))
            throw new InvalidDataException("پاسخ مدل شامل پیشنهاد متنی نیست.");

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

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"سرویس پیشنهاد هوش مصنوعی پاسخ HTTP {(int)response.StatusCode} داد؛ نشانی، مدل و تنظیمات FCC را بررسی کنید.");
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
