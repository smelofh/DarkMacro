using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using static PainelAtalhos.ReleaseMetadata;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class Updates
    {


        const string ApiUrl = "https://api.github.com/repos/smelofh/DarkMacro/releases/latest";

        static readonly HttpClient Api = CreateClient(TimeSpan.FromSeconds(10));
        static readonly HttpClient Redirectless = CreateClient(TimeSpan.FromSeconds(10), allowRedirects: false);
        static readonly HttpClient Download = CreateClient(Timeout.InfiniteTimeSpan);

        static HttpClient CreateClient(TimeSpan timeout, bool allowRedirects = true)
        {
            var handler = new SocketsHttpHandler { AllowAutoRedirect = allowRedirects };
            var client = new HttpClient(handler, disposeHandler: true) { Timeout = timeout };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("DarkMacro");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        public static async Task<Release?> CheckAsync(Version installed, CancellationToken cancellationToken)
        {
            using (var response = await Redirectless.GetAsync(ReleasesUrl + "latest", HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                var location = response.Headers.Location;
                if (location != null)
                {
                    var absolute = location.IsAbsoluteUri ? location : new Uri(new Uri(ReleasesUrl + "latest"), location);
                    var tag = ExtractTag(absolute.AbsoluteUri);
                    if (tag != null && TryParseVersion(tag, out var published) && published <= installed)
                        return null;
                }
            }

            using (var response = await Api.GetAsync(ApiUrl, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using (var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
                using (var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false))
                    return ReadRelease(document.RootElement, installed);
            }
        }

        internal static string Hash(string path)
        {
            using var input = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(input));
        }

        internal static void Validate(string path, Release release, string? computedHash = null)
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            if (new FileInfo(path).Length != release.Size ||
                !string.Equals(computedHash ?? Hash(path), release.Sha256, StringComparison.OrdinalIgnoreCase) ||
                !Version.TryParse(info.FileVersion, out var installed) || Normalize(installed) != release.Version ||
                info.ProductName != "DarkMacro")
                throw new InvalidDataException("O executável recebido não corresponde à versão publicada.");
        }

        internal static async Task DownloadAsync(Release release, string path, IProgress<int> progress, CancellationToken cancellationToken)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            idle.CancelAfter(TimeSpan.FromSeconds(20));
            try { await DownloadCore(release, path, progress, idle).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("O download ficou 20 segundos sem resposta.");
            }
        }

        static async Task DownloadCore(Release release, string path, IProgress<int> progress, CancellationTokenSource idle)
        {
            var token = idle.Token;
            using var response = await Download.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("A atualização exige uma conexão HTTPS.");
            idle.CancelAfter(TimeSpan.FromSeconds(20));
            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[65536];
            long total = 0;
            int count, previous = -1;
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    idle.CancelAfter(TimeSpan.FromSeconds(20));
                    total += count;
                    if (total > release.Size) throw new InvalidDataException("Download maior que o esperado.");
                    digest.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    int percent = (int)(100 * total / release.Size);
                    if (percent != previous) progress.Report(percent);
                    previous = percent;
                }
            }
            token.ThrowIfCancellationRequested();
            Validate(path, release, Convert.ToHexString(digest.GetHashAndReset()));
        }

        internal static string Stage(string target, Guid id)
        {
            return Path.Combine(Path.GetDirectoryName(target)!, ".darkmacro-" + id.ToString("N") + ".tmp");
        }

        internal static string PrepareInstaller(string target)
        {
            string hash = Hash(target);
            string folder = Path.Combine(Path.GetTempPath(), "DarkMacro", hash);
            Directory.CreateDirectory(folder);
            string helper = Path.Combine(folder, "Atualizador.exe");
            try { File.Copy(target, helper, false); }
            catch (IOException) { if (!File.Exists(helper)) throw; }
            if (Hash(helper) != hash) throw new IOException("Não foi possível preparar o atualizador.");
            return helper;
        }

        internal static void StartInstaller(string helper, string target, Guid id, Release release)
        {
            using var parent = Process.GetCurrentProcess();
            var start = new ProcessStartInfo(helper) { UseShellExecute = false };
            start.ArgumentList.Add("--instalar");
            start.ArgumentList.Add(parent.Id.ToString());
            start.ArgumentList.Add(target);
            start.ArgumentList.Add(id.ToString("N"));
            start.ArgumentList.Add(release.Version.ToString());
            start.ArgumentList.Add(release.Sha256);
            start.ArgumentList.Add(release.Size.ToString());
            using (Process.Start(start)) { }
        }

        internal static int Install(string[] args)
        {
            try
            {
                string target = Path.GetFullPath(args[2]);
                string staged = Stage(target, Guid.ParseExact(args[3], "N"));
                var release = new Release(Version.Parse(args[4]), new Uri("about:blank"), args[5], long.Parse(args[6]));
                var info = FileVersionInfo.GetVersionInfo(target);
                if (Hash(target) != Hash(Application.ExecutablePath) ||
                    !Version.TryParse(info.FileVersion, out var installed) || release.Version <= Normalize(installed))
                    throw new IOException("A instalação do DarkMacro mudou. Verifique as atualizações novamente.");
                try
                {
                    using var parent = TryGetProcess(int.Parse(args[1]));
                    if (parent != null && !parent.WaitForExit(30000))
                        throw new IOException("O DarkMacro continua em uso.");
                    Validate(staged, release);
                    UpdateSignature.RequireSamePublisher(target, staged);
                    string backup = staged + ".bak";
                    ReplaceWithRetry(staged, target, backup);
                    try
                    {
                        using (Process.Start(new ProcessStartInfo(target) { UseShellExecute = false })) { }
                    }
                    catch
                    {
                        ReplaceWithRetry(backup, target, null);
                        throw;
                    }
                    DeleteWithRetry(backup);
                }
                finally { DeleteWithRetry(staged); }
                return 0;
            }
            catch (Exception error)
            {
                Dialogs.Notice(null, "Não foi possível atualizar", error.Message);
                return 1;
            }
        }

        static void ReplaceWithRetry(string source, string target, string? backup)
        {
            for (int i = 0; i < 100; i++)
            {
                try { File.Replace(source, target, backup); return; }
                catch (IOException) { if (i == 99) throw; }
                catch (UnauthorizedAccessException) { if (i == 99) throw; }
                System.Threading.Thread.Sleep(50);
            }
        }

        static void DeleteWithRetry(string path)
        {
            for (int i = 0; i < 20; i++)
            {
                try { if (File.Exists(path)) File.Delete(path); return; }
                catch (IOException) { if (i == 19) return; }
                catch (UnauthorizedAccessException) { if (i == 19) return; }
                System.Threading.Thread.Sleep(50);
            }
        }

        static Process? TryGetProcess(int id)
        {
            try { return Process.GetProcessById(id); }
            catch (ArgumentException) { return null; }
        }
    }
}
