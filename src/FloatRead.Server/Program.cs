using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FloatRead.Models;

var root = Path.Combine(AppContext.BaseDirectory, "PrivateData");
var config = Path.Combine(root, "pair.txt");
var key = Path.Combine(root, "server.pfx");
if (args is ["init", var host, var portText] && IPAddress.TryParse(host, out var ip) &&
    ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
    int.TryParse(portText, out int port) && port is >= 1024 and <= 65535)
{
    Directory.CreateDirectory(root);
    if (File.Exists(key) || File.Exists(config)) throw new IOException("服务已初始化，请保留原有配对信息。");
    using var rsa = RSA.Create(3072);
    var request = new CertificateRequest("CN=FloatRead", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var san = new SubjectAlternativeNameBuilder();
    san.AddIpAddress(ip);
    request.CertificateExtensions.Add(san.Build());
    request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
        new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
    using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(3));
    var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    File.WriteAllBytes(key, cert.Export(X509ContentType.Pfx, token));
    File.WriteAllText(config, $"FR1|{ip}:{port}|{cert.GetCertHashString(HashAlgorithmName.SHA256)}|{token}");
    Console.WriteLine("已生成 PrivateData/pair.txt，里面是私人配对码，请勿公开。");
    return;
}
if (args is not ["serve"] || !File.Exists(config))
{
    Environment.ExitCode = 2;
    Console.WriteLine("首次运行：FloatRead.Server.exe init 公网IPv4 18443\n启动服务：FloatRead.Server.exe serve");
    return;
}

var fields = File.ReadAllText(config).Trim().Split('|');
var endpoint = IPEndPoint.Parse(fields[1]);
var secret = Encoding.ASCII.GetBytes("Bearer " + fields[3]);
// Windows Schannel requires an OS-backed key for the server handshake.
using var certificate = X509CertificateLoader.LoadPkcs12FromFile(key, fields[3], X509KeyStorageFlags.UserKeySet);
if (fields[2] != certificate.GetCertHashString(HashAlgorithmName.SHA256)) throw new InvalidDataException("证书不匹配");
var builder = WebApplication.CreateSlimBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(server =>
{
    server.AddServerHeader = false;
    server.Limits.MaxRequestBodySize = CloudBook.MaxBytes;
    server.Limits.MaxConcurrentConnections = 24;
    server.Listen(IPAddress.IsLoopback(endpoint.Address) ? IPAddress.Loopback : IPAddress.Any,
        endpoint.Port, listen => listen.UseHttps(certificate));
});
var app = builder.Build();
var shelf = new Shelf(root);
app.Use(async (ctx, next) =>
{
    if (!ctx.Request.IsHttps || !CryptographicOperations.FixedTimeEquals(secret,
        Encoding.UTF8.GetBytes(ctx.Request.Headers.Authorization.ToString())))
    {
        ctx.Response.StatusCode = 401;
        return;
    }
    ctx.Response.Headers.CacheControl = "no-store";
    await next(ctx);
});
app.MapGet("/v1/books/{id}", (string id) =>
    CloudBook.ValidId(id) && shelf.Contains(id) ? Results.File(shelf.PathFor(id)) : Results.NotFound());

app.MapPut("/v1/books/{id}", async (string id, HttpRequest req, CancellationToken ct) =>
{
    if (!CloudBook.ValidId(id) || req.ContentLength is not (> 0 and <= CloudBook.MaxBytes)) return Results.BadRequest();
    string file = shelf.PathFor(id);
    string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            await req.Body.CopyToAsync(stream, ct);
            stream.Position = 0;
            if (Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) != id) return Results.BadRequest();
        }
        File.Move(temp, file, true);
        return Results.NoContent();
    }
    finally { File.Delete(temp); }
});
app.MapPost("/v1/sync", async (HttpRequest req, CancellationToken ct) =>
{
    if (req.ContentLength is not (> 0 and <= 4_194_304)) return Results.BadRequest();
    CloudBook[]? rows;
    try { rows = await req.ReadFromJsonAsync<CloudBook[]>(ct); }
    catch (JsonException) { return Results.BadRequest(); }
    if (rows == null || rows.Length > 1000 || rows.Any(b => b == null ||
        !b.IsValid(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))) return Results.BadRequest();
    return shelf.Merge(rows);
});
Console.WriteLine($"浮阅同步服务已启动，HTTPS 端口 {endpoint.Port}");
await app.RunAsync();

sealed class Shelf(string root)
{
    private readonly object _lock = new();
    private readonly string _path = Path.Combine(root, "index.json");
    private Dictionary<string, CloudBook> _books = Load(root);
    private static Dictionary<string, CloudBook> Load(string root)
    {
        string path = Path.Combine(root, "index.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, CloudBook>>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("书架索引损坏") : [];
    }
    public string PathFor(string id) => Path.Combine(root, id + ".book");
    public bool Contains(string id) { lock (_lock) return _books.ContainsKey(id) && File.Exists(PathFor(id)); }
    public IResult Merge(CloudBook[] rows)
    {
        lock (_lock)
        {
            var next = new Dictionary<string, CloudBook>(_books);
            foreach (var row in rows)
            {
                if (!File.Exists(PathFor(row.Id))) return Results.Conflict();
                if (!next.TryGetValue(row.Id, out var previous) || row.Updated > previous.Updated)
                    next[row.Id] = row;
            }
            if (next.Count > 1000) return Results.BadRequest();
            if (next.Any(pair => !_books.TryGetValue(pair.Key, out var old) || old != pair.Value))
            {
                File.WriteAllBytes(_path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(next));
                File.Move(_path + ".tmp", _path, true);
                _books = next;
            }
            return Results.Ok(_books.Values.OrderByDescending(b => b.Updated).ToArray());
        }
    }
}
