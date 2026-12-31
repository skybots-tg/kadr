using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Kadr.Core
{
    /// <summary>
    /// Over-the-air updates from GitHub Releases: find the latest release, download its Kadr.exe,
    /// verify size and SHA-256, then swap the running exe (a running file can be renamed) and restart.
    /// </summary>
    public static class Updater
    {
        public const string Repo = "skybots-tg/kadr";
        const string AssetName = "Kadr.exe", ManifestName = "update.json";

        public sealed record Release(Version Version, string Tag, string DownloadUrl, long Size, string Sha256, string Notes, string PageUrl);

        static readonly HttpClient Http = CreateClient();

        static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd($"Kadr/{Current}");
            return c;
        }

        public static Version Current
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        static string OldExe => Path.Combine(Installer.InstallDir, "Kadr.old.exe");
        static string DownloadDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kadr", "update");

        /// <summary>
        /// The latest version by where github.com redirects "releases/latest". Unlike the API it has no hourly limit
        /// per address, which a shared or VPN address uses up quickly. Null when it can't be told.
        /// </summary>
        internal static async Task<Version> PeekLatestAsync(CancellationToken ct = default)
        {
            using var h = new HttpClientHandler { AllowAutoRedirect = false };
            using var c = new HttpClient(h) { Timeout = TimeSpan.FromSeconds(30) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd($"Kadr/{Current}");
            using var req = new HttpRequestMessage(HttpMethod.Head, $"https://github.com/{Repo}/releases/latest");
            using var resp = await c.SendAsync(req, ct);
            return VersionFromUrl(resp.Headers.Location?.ToString());
        }

        /// <summary>".../releases/tag/v1.2.3" → 1.2.3</summary>
        public static Version VersionFromUrl(string url)
        {
            int i = url?.LastIndexOf("/tag/", StringComparison.Ordinal) ?? -1;
            return i >= 0 && Version.TryParse(url.Substring(i + 5).TrimStart('v', 'V'), out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
        }

        /// <summary>The release to update to, or null when this version is the latest.</summary>
        public static async Task<Release> FindNewerAsync(CancellationToken ct = default)
        {
            var peek = await PeekLatestAsync(ct);
            if (peek != null && peek <= Current) return null;
            var r = await FetchManifestAsync(peek, ct) ?? await FetchLatestAsync(ct);
            return IsNewer(r) ? r : null;
        }

        /// <summary>
        /// The description release.py puts next to Kadr.exe. It comes from github.com like any file, so the API's hourly
        /// limit doesn't touch it. Asked for by version: the "latest/download" address goes on pointing at the previous
        /// release for minutes. Null when there is none: then the API is asked.
        /// </summary>
        internal static async Task<Release> FetchManifestAsync(Version version, CancellationToken ct = default)
        {
            if (version == null) return null;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using var resp = await Http.GetAsync($"https://github.com/{Repo}/releases/download/v{version}/{ManifestName}", limit.Token);
                return resp.IsSuccessStatusCode ? ParseManifest(await resp.Content.ReadAsStringAsync(limit.Token)) : null;
            }
            catch (HttpRequestException) { return null; }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        }

        /// <summary>Null unless everything needed to check the download is there. The address is ours, never the file's.</summary>
        public static Release ParseManifest(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (!Version.TryParse(root.GetProperty("version").GetString(), out var v)) return null;
                var ver = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
                long size = root.GetProperty("size").GetInt64();
                string sha = root.GetProperty("sha256").GetString();
                if (size <= 0 || sha is not { Length: 64 } || !sha.All(char.IsAsciiHexDigit)) return null;
                string tag = "v" + ver, notes = root.TryGetProperty("notes", out var n) ? n.GetString() ?? "" : "";
                return new Release(ver, tag, $"https://github.com/{Repo}/releases/download/{tag}/{AssetName}", size, sha, notes, $"https://github.com/{Repo}/releases/tag/{tag}");
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
        }

        static async Task<Release> FetchLatestAsync(CancellationToken ct = default)
        {
            // this header only here: github.com itself answers 404 to it
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req, ct);
            if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                throw new HttpRequestException(L.T("GitHub временно ограничил запросы с вашего адреса, такое бывает с VPN. Попробуйте через час.", "GitHub is limiting requests from your address for now, which happens with a VPN. Try again in an hour."), null, resp.StatusCode);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            string tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var ver)) return null;
            foreach (var a in root.GetProperty("assets").EnumerateArray())
            {
                if (!string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) continue;
                string sha = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String && d.GetString()!.StartsWith("sha256:")
                    ? d.GetString()!.Substring(7) : null;
                return new Release(new Version(ver.Major, ver.Minor, Math.Max(0, ver.Build)), tag,
                    a.GetProperty("browser_download_url").GetString(), a.GetProperty("size").GetInt64(), sha,
                    root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
                    root.TryGetProperty("html_url", out var h) ? h.GetString() : $"https://github.com/{Repo}/releases/latest");
            }
            return null;
        }

        public static bool IsNewer(Release r) => r != null && r.Version > Current;

        /// <summary>Downloads the release exe and returns its path once size and checksum match.</summary>
        public static async Task<string> DownloadAsync(Release r, IProgress<double> progress = null, CancellationToken ct = default)
        {
            var uri = new Uri(r.DownloadUrl);
            if (uri.Scheme != "https" || !uri.Host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(L.T("Неожиданный адрес загрузки", "Unexpected download address"));

            Directory.CreateDirectory(DownloadDir);
            string path = Path.Combine(DownloadDir, $"Kadr-{r.Version}.exe");
            if (File.Exists(path) && Verify(path, r)) return path;

            string part = path + ".part";
            using (var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(part);
                var buf = new byte[1 << 16];
                long total = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    total += n;
                    progress?.Report(r.Size > 0 ? (double)total / r.Size : 0);
                }
            }
            File.Move(part, path, true);
            if (!Verify(path, r))
            {
                TryDelete(path);
                throw new InvalidDataException(L.T("Файл обновления повреждён — контрольная сумма не совпала", "The update file is corrupted — checksum mismatch"));
            }
            return path;
        }

        static bool Verify(string path, Release r)
        {
            var fi = new FileInfo(path);
            if (fi.Length != r.Size) return false;
            if (r.Sha256 == null) return true;
            using var fs = File.OpenRead(path);
            string hash = Convert.ToHexString(SHA256.HashData(fs));
            return string.Equals(hash, r.Sha256, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Swap the installed exe for the downloaded one. The running file is renamed, not deleted.</summary>
        public static void Apply(string newExe)
        {
            string exe = Installer.InstalledExe;
            TryDelete(OldExe);
            File.Move(exe, OldExe);
            try { File.Copy(newExe, exe, true); }
            catch
            {
                File.Move(OldExe, exe, true); // roll back
                throw;
            }
            TryDelete(newExe);
        }

        /// <summary>Remove leftovers of a previous update (the old exe can only go once it has exited).</summary>
        public static void Cleanup()
        {
            TryDelete(OldExe);
            try
            {
                if (Directory.Exists(DownloadDir))
                    foreach (var f in Directory.GetFiles(DownloadDir)) TryDelete(f);
            }
            catch { }
        }

        /// <summary>First lines of the release notes as plain text, for the "updated" card.</summary>
        /// Bilingual notes: the English part follows a heading that contains "English"; a release without it
        /// shows no lines to English users rather than Russian ones.
        public static string Summary(string notes, int maxLines = 3)
        {
            var all = (notes ?? "").Replace("\r", "").Split('\n');
            int en = Array.FindIndex(all, l => l.TrimStart().StartsWith("#") && l.Contains("English", StringComparison.OrdinalIgnoreCase));
            var part = L.En ? (en < 0 ? Array.Empty<string>() : all.Skip(en + 1)) : (en < 0 ? all : all.Take(en));
            var lines = part
                .Select(l => l.Trim())
                .Where(l => l.StartsWith("- ") || l.StartsWith("* "))
                .Select(l => l.Substring(2).Replace("**", "").Replace("`", ""))
                .Take(maxLines);
            return string.Join("\n", lines);
        }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }
    }
}
