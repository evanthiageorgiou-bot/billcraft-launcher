using System.Text;

namespace BillCraft;

/// Fetching from the internet.
static class Web
{
    static readonly HttpClient client = Make();

    static HttpClient Make()
    {
        var c = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 16, ConnectTimeout = TimeSpan.FromSeconds(20) }) { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BillCraft-Launcher");
        return c;
    }

    public static async Task<string> Text(string address) =>
        address.StartsWith("file:") ? await File.ReadAllTextAsync(new Uri(address).LocalPath) : await client.GetStringAsync(address);

    public static Task<byte[]> Bytes(string address) => client.GetByteArrayAsync(address);

    public static async Task<string> Post(string address, string json)
    {
        using var reply = await client.PostAsync(address, new StringContent(json, Encoding.UTF8, "application/json"));
        reply.EnsureSuccessStatusCode();
        return await reply.Content.ReadAsStringAsync();
    }

    public static async Task Download(string address, string file, Action<int> progress = null)
    {
        if (address.StartsWith("file:")) { File.Copy(new Uri(address).LocalPath, file, true); return; }
        using var reply = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
        reply.EnsureSuccessStatusCode();
        var size = reply.Content.Headers.ContentLength ?? 0;
        await using var from = await reply.Content.ReadAsStreamAsync();
        await using var to = File.Create(file);
        var part = new byte[1 << 17];
        long done = 0;
        var shown = -1;
        int n;
        while ((n = await from.ReadAsync(part)) > 0)
        {
            await to.WriteAsync(part.AsMemory(0, n));
            done += n;
            var percent = size == 0 ? 0 : (int)(done * 100 / size);
            if (percent != shown) progress?.Invoke(shown = percent);
        }
    }
}
