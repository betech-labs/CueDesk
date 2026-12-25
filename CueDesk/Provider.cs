using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace CueDesk;

public static class Provider
{
    public const string DefaultUrl = "https://bestapi.fugue.pro/v1";

    public static string Normalize(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var u) ||
            u.Scheme != Uri.UriSchemeHttps || u.UserInfo.Length > 0 ||
            u.Query.Length > 0 || u.Fragment.Length > 0 || string.IsNullOrEmpty(u.Host))
            throw new InvalidDataException("Use an HTTPS base URL without credentials, query or fragment.");
        return u.AbsoluteUri.TrimEnd('/');
    }

    static readonly HttpClient Api = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 1_048_576 };

    public static async Task<string> Request(string endpoint, string key, string? model,
        string? prompt, CancellationToken ct, HttpClient? client = null)
    {
        ct.ThrowIfCancellationRequested();
        var url = Normalize(endpoint);
        if (string.IsNullOrWhiteSpace(key) || key.Any(char.IsWhiteSpace))
            throw new InvalidDataException("Enter your provider key in Settings.");
        var list = prompt is null;
        if (!list && (string.IsNullOrWhiteSpace(model) || model.Length > 160))
            throw new InvalidDataException("Choose a model in Settings.");
        using var req = new HttpRequestMessage(list ? HttpMethod.Get : HttpMethod.Post,
            url + (list ? "/models" : "/chat/completions"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (!list)
            req.Content = JsonContent.Create(new { model, messages = new[] {
                new { role = "system", content = Plan.Instructions },
                new { role = "user", content = prompt! }
            }, stream = false, max_tokens = 1800 });
        using var reply = await (client ?? Api).SendAsync(req, ct);
        ct.ThrowIfCancellationRequested();
        if (!reply.IsSuccessStatusCode)
            throw new InvalidDataException((int)reply.StatusCode switch
            {
                401 or 403 => "Key rejected. Check credentials and model access.",
                429 => "Provider quota or rate limit reached. Try again later.",
                _ => $"Provider returned HTTP {(int)reply.StatusCode}. Check the endpoint and model."
            });
        using var doc = JsonDocument.Parse(await reply.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (list)
            return string.Join("\n", root.GetProperty("data").EnumerateArray()
                .Select(e => e.GetProperty("id").GetString())
                .OfType<string>().Where(id => id.Length is > 0 and <= 160 && !id.Any(char.IsControl))
                .Distinct().Order().Take(2000));
        return root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()
            ?? throw new InvalidDataException("No text response.");
    }
}

public sealed record Profile(string Url, string Model, string Encrypted)
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CueDesk");
    static string FileName => Path.Combine(Folder, "provider.json");
    public static Profile Load() => File.Exists(FileName)
        ? JsonSerializer.Deserialize<Profile>(File.ReadAllText(FileName)) ?? throw new InvalidDataException()
        : new(Provider.DefaultUrl, "", "");

    public static Profile Create(string url, string model, string key, bool remember)
    {
        var target = Provider.Normalize(url);
        var encrypted = !remember || key.Length == 0 ? "" : Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(target),
                DataProtectionScope.CurrentUser));
        return new(target, model.Trim(), encrypted);
    }

    public string Unlock() => Encrypted.Length == 0 ? "" : Encoding.UTF8.GetString(
        ProtectedData.Unprotect(Convert.FromBase64String(Encrypted), Encoding.UTF8.GetBytes(Provider.Normalize(Url)),
            DataProtectionScope.CurrentUser));

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var temp = Path.Combine(Folder, Path.GetRandomFileName());
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, FileName, true);
    }
}
