using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text.Json;
using FloatRead.Models;

namespace FloatRead.Infrastructure;

public sealed class CloudClient : IDisposable
{
    private readonly HttpClient _http;
    public string ServerId { get; }
    public string Address => _http.BaseAddress!.Authority;

    public CloudClient(string code)
    {
        var fields = code.Trim().Split('|');
        if (fields.Length != 4 || fields[0] != "FR1" || !IPEndPoint.TryParse(fields[1], out var endpoint) ||
            endpoint.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || endpoint.Port < 1024 ||
            !CloudBook.ValidId(fields[2].ToLowerInvariant()) || !CloudBook.ValidId(fields[3]))
            throw new FormatException("请粘贴服务器生成的完整配对码。");
        ServerId = fields[2].ToLowerInvariant();
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, cert, _, errors) => cert != null &&
                (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0 &&
                cert.NotBefore <= DateTime.Now && cert.NotAfter >= DateTime.Now &&
                cert.GetCertHashString(HashAlgorithmName.SHA256).Equals(ServerId, StringComparison.OrdinalIgnoreCase)
        };
        _http = new(handler) { BaseAddress = new Uri($"https://{endpoint}/v1/"), Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fields[3]);
    }

    public static string Identify(string path)
    {
        using var stream = File.OpenRead(path);
        return stream.Length <= CloudBook.MaxBytes ? Convert.ToHexStringLower(SHA256.HashData(stream)) : "";
    }

    public async Task<CloudBook[]> Exchange(CloudBook[] records)
    {
        using var json = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(records, JsonSerializerOptions.Web));
        json.Headers.ContentType = new("application/json");
        using var result = await _http.PostAsync("sync", json);
        result.EnsureSuccessStatusCode();
        var rows = await result.Content.ReadFromJsonAsync<CloudBook[]>();
        if (rows == null || rows.Length > 1000 || rows.Any(r => r == null || !r.IsValid(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())))
            throw new InvalidDataException("云端记录异常，请检查两端系统时间。");
        return rows;
    }

    public async Task Upload(string path, string id)
    {
        if (!CloudBook.ValidId(id)) throw new InvalidDataException("云同步支持不超过 64 MB 的书籍。");
        using var data = new StreamContent(File.OpenRead(path));
        using var result = await _http.PutAsync("books/" + id, data);
        result.EnsureSuccessStatusCode();
    }

    public async Task<string> Download(CloudBook item, string root)
    {
        if (!item.IsValid(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())) throw new InvalidDataException("无效书籍。");
        string dir = Path.Combine(root, item.Id);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "book." + item.Ext);
        if (File.Exists(path) && await Task.Run(() => Identify(path)) == item.Id) return path;
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var response = await _http.GetAsync("books/" + item.Id, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is not (> 0 and <= CloudBook.MaxBytes))
                throw new InvalidDataException("文件大小异常。");
            await using (var output = File.Create(tmp)) await response.Content.CopyToAsync(output, timeout.Token);
            if (await Task.Run(() => Identify(tmp)) != item.Id) throw new InvalidDataException("下载校验失败，原书已保留。");
            File.Move(tmp, path, true);
            return path;
        }
        finally { File.Delete(tmp); }
    }

    public void Dispose() => _http.Dispose();
}
