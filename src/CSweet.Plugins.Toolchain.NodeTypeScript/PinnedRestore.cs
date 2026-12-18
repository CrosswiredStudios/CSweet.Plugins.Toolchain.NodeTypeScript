using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CSweet.Plugins.Toolchain.NodeTypeScript.Tests")]
namespace CSweet.Plugins.Toolchain.NodeTypeScript;

internal sealed class PackageReviewRequired() : Exception(
    "Review the locked npm packages in Project Delivery. Approval resumes the affected builds.");

internal sealed class BuildAuthorizationInterrupted() : Exception(
    "Build authorization was interrupted during package restore. Check the pipeline and Office assignment before retrying.");

internal static class PinnedRestore
{
    internal static HttpClient Connect()
    {
        var socket = Environment.GetEnvironmentVariable("CSweet__Agent__McpUnixSocketPath") ?? "/run/csweet/broker.sock";
        return new(new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false,
            ConnectCallback = async (_, ct) =>
            {
                var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try { await client.ConnectAsync(new UnixDomainSocketEndPoint(socket), ct); return new NetworkStream(client, true); }
                catch { client.Dispose(); throw; }
            }
        }) { BaseAddress = new Uri("http://localhost"), Timeout = TimeSpan.FromSeconds(90) };
    }

    internal static async Task FillAsync(Guid build, string root, HttpClient broker,
        Func<string, IReadOnlyList<string>, string, CancellationToken, Task<string>> run, CancellationToken ct)
    {
        var path = Path.Combine(root, "package-lock.json");
        if (new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidDataException("The lockfile exceeds 4 MiB.");
        var bytes = await File.ReadAllBytesAsync(path, ct);
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        using var document = JsonDocument.Parse(bytes);
        var seen = new HashSet<string>();
        var scratch = Directory.CreateTempSubdirectory("csweet-restore-");
        try
        {
            var files = new List<string>();
            long total = 0;
            foreach (var entry in document.RootElement.GetProperty("packages").EnumerateObject())
            {
                if (entry.Name == "" || !Applies(entry.Value, "os", "linux") ||
                    !Applies(entry.Value, "cpu", System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()))
                    continue;
                var url = entry.Value.GetProperty("resolved").GetString();
                var sri = entry.Value.GetProperty("integrity").GetString();
                if (url == null || sri is not { Length: 95 } || !sri.StartsWith("sha512-", StringComparison.Ordinal))
                    throw new InvalidDataException("Only SHA-512 pinned npm packages can be restored.");
                var pin = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url + "\n" + sri)));
                if (!seen.Add(pin)) continue;
                if (seen.Count > 256) throw new InvalidDataException("Too many locked dependencies.");
                var hash = Convert.FromBase64String(sri[7..]);
                var hex = Convert.ToHexStringLower(hash);
                var cache = Environment.GetEnvironmentVariable("npm_config_cache");
                if (cache != null && File.Exists(Path.Combine(cache, "_cacache", "content-v2", "sha512", hex[..2], hex[2..4], hex[4..])))
                    continue;
                var destination = Path.Combine(scratch.FullName, pin + ".tgz");
                await using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
                using var check = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
                while (true)
                {
                    const int size = 512 * 1024;
                    using var request = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new
                        { url = $"csweet-npm://build/{build:N}/{digest}/{pin}", offset = file.Position, maximumBytes = size }));
                    using var response = await broker.PostAsync("/build/fetch", request, ct);
                    if (response.StatusCode == HttpStatusCode.Forbidden &&
                        response.Headers.TryGetValues("X-CSweet-Package-Approval", out var approval) &&
                        approval.SequenceEqual(["required"])) throw new PackageReviewRequired();
                    if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
                        throw new BuildAuthorizationInterrupted();
                    response.EnsureSuccessStatusCode();
                    var chunk = await response.Content.ReadAsByteArrayAsync(ct);
                    total += chunk.Length;
                    if (chunk.Length is 0 or > size || file.Position + chunk.Length > 32L * 1024 * 1024 || total > 192L * 1024 * 1024)
                        throw new InvalidDataException("Approved npm transfer exceeded its limits.");
                    await file.WriteAsync(chunk, ct);
                    check.AppendData(chunk);
                    if (response.Headers.GetValues("X-CSweet-Complete").Single() == "true") break;
                }
                if (!CryptographicOperations.FixedTimeEquals(check.GetHashAndReset(), hash))
                    throw new InvalidDataException("The package differs from its locked SHA-512 digest.");
                files.Add(destination);
            }
            if (files.Count == 0) throw new InvalidDataException("No missing supported package was identified in the lockfile.");
            foreach (var batch in files.Chunk(32))
                await run("npm", ["cache", "add", "--offline", "--ignore-scripts", "--no-audit", "--fund=false", .. batch], scratch.FullName, ct);
        }
        finally { scratch.Delete(true); }
    }

    private static bool Applies(JsonElement item, string key, string value)
    {
        if (!item.TryGetProperty(key, out var list)) return true;
        var values = list.EnumerateArray().Select(x => x.GetString()!).ToArray();
        return !values.Contains("!" + value) && (values.Contains(value) || values.All(x => x.StartsWith('!')));
    }
}
