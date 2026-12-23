using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace FloatRead.App;

// State is owned by the WPF dispatcher. Network responses never replace newer local edits.
public sealed class CloudShelf : IDisposable
{
    private readonly string _root, _pair;
    private CloudClient? _client;
    private readonly Dictionary<string, CloudBook> _rows = [];
    private sealed record Pending(string Path, bool Edited);
    private sealed record Snapshot(CloudBook[] Books, Dictionary<string, Pending> Pending);
    private readonly Dictionary<string, Pending> _pending = [];
    private string State => Path.Combine(_root, _client!.ServerId + ".json");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(12) };
    private readonly DispatcherTimer _send = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _dirty, _busy, _disposed;
    public string Address => _client?.Address ?? "";
    public string Status { get; private set; } = "未连接";
    public CloudBook[] Rows => _rows.Values.OrderByDescending(b => b.Updated).ToArray();
    public event Action? Changed;
    public event Action? Paired;
    public event Action<CloudBook>? Received;

    public CloudShelf(string directory)
    {
        _root = Path.Combine(directory, "Cloud");
        _pair = Path.Combine(_root, "server.bin");
        _timer.Tick += async (_, _) => await Refresh();
        _send.Tick += async (_, _) => { _send.Stop(); await Refresh(); };
        if (!File.Exists(_pair)) return;
        try
        {
            string code = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(_pair), null, DataProtectionScope.CurrentUser));
            Connect(new CloudClient(code));
        }
        catch (Exception) { Status = "无法加载配对信息，请重新配对"; }
    }

    private void Connect(CloudClient client)
    {
        var path = Path.Combine(_root, client.ServerId + ".json");
        var state = File.Exists(path) ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(path)) : null;
        _client?.Dispose();
        _client = client;
        _rows.Clear();
        _pending.Clear();
        if (state != null)
        {
            foreach (var row in state.Books) _rows[row.Id] = row;
            foreach (var pair in state.Pending) _pending[pair.Key] = pair.Value;
        }
        _timer.Start();
        Status = "已配对";
    }

    public CloudBook? Lookup(string id) => _rows.GetValueOrDefault(id);

    public void Track(Book book, string id, Position position, double fraction, long updated)
    {
        if (_client == null || _disposed || id == "" || book.Text.Length > 24 * 1024 * 1024 || _rows.ContainsKey(id)) return;
        var title = new string(book.Title.Where(c => !char.IsControl(c)).Take(256).ToArray());
        var row = new CloudBook(id, string.IsNullOrWhiteSpace(title) ? "未命名" : title,
            Path.GetExtension(book.Path)[1..].ToLowerInvariant(), book.Text.Length, position.Offset, updated, fraction >= 1);
        if (!row.IsValid(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())) return;
        _rows[id] = row;
        _pending[id] = new(book.Path, false);
        _dirty = true;
        _send.Start();
    }

    public void Record(string id, Position position, int length, bool finished)
    {
        if (!_rows.TryGetValue(id, out var row)) return;
        if (_pending.TryGetValue(id, out var pending)) _pending[id] = pending with { Edited = true };
        _rows[id] = row with { Length = length, Offset = position.Offset, Finished = finished,
            Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        _dirty = true;
        _send.Stop();
        _send.Start();
    }

    public void Flush()
    {
        if (!_dirty || _client == null) return;
        AtomicWrite(State, JsonSerializer.SerializeToUtf8Bytes(new Snapshot(Rows, _pending)));
        _dirty = false;
    }

    private static void AtomicWrite(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, true);
    }

    public void Disconnect()
    {
        if (_busy) throw new InvalidOperationException("请等待当前同步结束。");
        Flush();
        File.Delete(_pair);
        _timer.Stop();
        _send.Stop();
        _client?.Dispose();
        _client = null;
        _rows.Clear();
        _pending.Clear();
        Status = "已断开，已下载的书仍在本机";
        Changed?.Invoke();
    }

    public async Task Refresh(string? pair = null)
    {
        if (_disposed || (pair == null && _client == null)) return;
        if (_busy)
        {
            if (pair != null) { Status = "正在同步，请稍后重试"; Changed?.Invoke(); }
            else _send.Start();
            return;
        }
        _busy = true;
        CloudClient? candidate = null;
        try
        {
            Status = "正在同步…";
            Changed?.Invoke();
            Flush();
            if (pair != null)
            {
                candidate = new CloudClient(pair);
                await candidate.Exchange([]);
                if (_disposed) return;
                Flush();
                Connect(candidate);
                candidate = null;
                AtomicWrite(_pair, ProtectedData.Protect(Encoding.UTF8.GetBytes(pair), null, DataProtectionScope.CurrentUser));
                Paired?.Invoke();
            }
            var client = _client!;
            Merge(await client.Exchange(Confirmed()));
            if (_disposed) return;
            int uploaded = 0;
            foreach (var (id, pending) in _pending.ToArray())
            {
                if (!File.Exists(pending.Path)) continue;
                try { await client.Upload(pending.Path, id); }
                catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest) { continue; }
                if (_disposed) return;
                _pending.Remove(id);
                uploaded++;
                _dirty = true;
                if (uploaded == 5) break;
            }
            if (uploaded > 0)
            {
                Flush();
                Merge(await client.Exchange(Confirmed()));
                if (_pending.Count > 0) _send.Start();
            }
            if (_disposed) return;
            Flush();
            Status = _pending.Count == 0 ? $"已同步  {DateTime.Now:HH:mm:ss}" : $"还有 {_pending.Count} 本等待上传";
        }
        catch (Exception ex)
        {
            Status = ex is FormatException or InvalidDataException ? ex.Message : "同步失败，已保留本地记录。请检查配对码、网络和时间。";
        }
        finally
        {
            candidate?.Dispose();
            _busy = false;
            if (!_disposed) Changed?.Invoke();
        }
    }

    private CloudBook[] Confirmed() => _rows.Values.Where(item => !_pending.ContainsKey(item.Id)).ToArray();

    private void Merge(CloudBook[] incoming)
    {
        if (_disposed) return;
        foreach (var row in incoming)
        {
            // Opening an existing book while offline must not supersede a phone edit.
            bool pending = _pending.Remove(row.Id, out var local);
            if (pending) { _dirty = true; _send.Start(); }
            if ((!pending || local!.Edited) && _rows.TryGetValue(row.Id, out var prior)
                && prior.Updated >= row.Updated) continue;
            _rows[row.Id] = row;
            _dirty = true;
            Received?.Invoke(row);
        }
    }

    public Task<string> Download(CloudBook item) =>
        _pending.TryGetValue(item.Id, out var pending) ? Task.FromResult(pending.Path)
            : _client!.Download(item, Path.Combine(_root, "Books"));

    public async Task SendBeforeExit()
    {
        // Do not hold up exit when offline. Flush() already persisted unsent edits.
        var deadline = Task.Delay(TimeSpan.FromSeconds(2));
        while (_busy && !deadline.IsCompleted) await Task.Delay(50);
        if (!deadline.IsCompleted) await Task.WhenAny(Refresh(), deadline);
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _send.Stop();
        _client?.Dispose();
    }
}
