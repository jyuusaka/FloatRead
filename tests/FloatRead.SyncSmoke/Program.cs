using System.IO;
using System.Net.Http;
using System.Windows.Threading;
using FloatRead.App;
using FloatRead.Infrastructure;
using FloatRead.Models;

var root = args[1];
var code = File.ReadAllText(Path.Combine(root, "PrivateData", "pair.txt"));
using var client = new CloudClient(code);
var path = Path.Combine(root, "sample.txt");
if (args[0] == "auto")
{
    // Run the production view model and timers without constructing any windows.
    var dispatcher = Dispatcher.CurrentDispatcher;
    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
    var frame = new DispatcherFrame();
    var test = AutomaticSync(root, code, client);
    _ = test.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false));
    Dispatcher.PushFrame(frame);
    test.GetAwaiter().GetResult();
    return;
}
if (args[0] == "send")
{
    await File.WriteAllTextAsync(path, "第一章 晨曦\r\n中文和🌸\r\n第二章 出发\r\n远处的山。");
    var book = BookLoader.Load(path);
    var id = CloudClient.Identify(path);
    await client.Upload(path, id);
    var rows = await client.Exchange([new(id, "云端样书", "txt", book.Text.Length, 12,
        DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeMilliseconds(), false)]);
    if (rows.Length != 1 || rows[0].AtLength(book.Text.Length) != 12) throw new Exception("Upload failed");
    using var invalid = new CloudClient(code[..^1] + (code.EndsWith('a') ? "b" : "a"));
    try { await invalid.Exchange([]); throw new Exception("Invalid token accepted"); }
    catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized) { }
    Console.WriteLine("PASS Windows upload, character offset, invalid token rejection");
}
else
{
    var items = await client.Exchange([]);
    if (items.Length != 2) throw new Exception("Missing records");
    var txt = items.Single(r => r.Ext == "txt");
    if (txt.Offset != 3 || txt.Id != CloudClient.Identify(path)) throw new Exception("Mobile progress missing");
    var merged = await client.Exchange([txt with { Updated = txt.Updated - 1, Offset = 17 }]);
    if (merged.Single(b => b.Ext == "txt").Offset != 3) throw new Exception("Stale record won");
    var epub = items.Single(r => r.Ext == "epub");
    var local = await client.Download(epub, root);
    var file = BookLoader.Load(local);
    if (file.Chapters.Count != 2 || file.Text.Length != epub.Length || file.Chapters[1].Offset != epub.Offset)
        throw new Exception("EPUB anchor mismatch");
    Console.WriteLine("PASS Windows download, EPUB chapters, reverse progress, stale edit rejection");
}


static async Task AutomaticSync(string root, string code, CloudClient peer)
{
    var dir = Path.Combine(root, "fresh-device");
    var file = Path.Combine(root, "offline.txt");
    await File.WriteAllTextAsync(file, "第一章\n" + new string('字', 500));
    var id = CloudClient.Identify(file);
    using (var vm = new ReaderViewModel(new LocalStore(dir)))
    {
        await vm.OpenAsync(file);
        vm.Progress(new(48, 0), 0.1, true);
        vm.Flush();
        await vm.Cloud.Refresh(code);
        if ((await peer.Exchange([])).Single(r => r.Id == id).Offset != 48)
            throw new Exception("Pairing did not send local progress");
        vm.Progress(new(239, 0), 0.5, true);
        await Task.Delay(3200);
        if ((await peer.Exchange([])).Single(r => r.Id == id).Offset != 239)
            throw new Exception("Automatic send failed");
    }
    using var restored = new ReaderViewModel(new LocalStore(dir));
    if (restored.Cloud.Lookup(id)?.Offset != 239) throw new Exception("Offline resume failed");
    await peer.Exchange([restored.Cloud.Lookup(id)! with { Offset = 72, Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }]);
    await Task.Delay(13500);
    if (restored.Cloud.Lookup(id)?.Offset != 72) throw new Exception("Automatic receive failed");
    await restored.OpenAsync(file);
    restored.Progress(new(83, 0), 0.16, true);
    restored.Flush();
    await restored.Cloud.SendBeforeExit();
    if ((await peer.Exchange([])).Single(r => r.Id == id).Offset != 83)
        throw new Exception("Last edit was not sent at exit");
    Console.WriteLine("PASS automatic pairing upload, idle send, DPAPI restart, periodic receive, send on exit");
}
