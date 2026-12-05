using System;
using System.IO;
using System.Net;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace PainelAtalhos
{
    internal static class Updates
    {
        internal sealed class Release
        {
            public Version Version;
            public string Url, Digest;
            public long Size;
        }
        const string Api = "https://api.github.com/repos/smelofh/DarkMacro/releases/latest";

        public static Release Check(Version installed)
        {
            // O compilador legado usa SSL 3.0 e TLS 1.0 por padrão. O GitHub exige TLS moderno.
            var protocols = ServicePointManager.SecurityProtocol;
            if (protocols != SecurityProtocolType.SystemDefault &&
                (protocols & (SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13)) == 0)
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            const string releases = "https://github.com/smelofh/DarkMacro/releases/";
            var lookup = (HttpWebRequest)WebRequest.Create(releases + "latest");
            lookup.Method = "HEAD";
            lookup.AllowAutoRedirect = false;
            lookup.UserAgent = "DarkMacro/" + installed.ToString(3);
            lookup.Timeout = 5000;
            using (var page = (HttpWebResponse)lookup.GetResponse())
            {
                string location = page.Headers["Location"] ?? "";
                string prefix = releases + "tag/";
                if (location.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string tag = location.Substring(prefix.Length);
                    if (Regex.IsMatch(tag, @"^[vV]?\d+\.\d+\.\d+(\.\d+)?$"))
                    {
                        Version published;
                        if (Version.TryParse(tag.TrimStart('v', 'V'), out published) &&
                            new Version(published.Major, published.Minor, published.Build,
                                Math.Max(0, published.Revision)) <= installed) return null;
                    }
                }
            }
            var request = (HttpWebRequest)WebRequest.Create(Api);
            request.UserAgent = "DarkMacro/" + installed.ToString(3);
            request.Accept = "application/vnd.github+json";
            request.Timeout = 5000;
            request.ReadWriteTimeout = 5000;
            try
            {
                using (var response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                    return ReadRelease(reader.ReadToEnd(), installed);
            }
            catch (WebException error)
            {
                using (var response = error.Response as HttpWebResponse)
                {
                    if (response != null && (response.Headers["X-RateLimit-Remaining"] == "0" ||
                        (int)response.StatusCode == 429 || response.Headers["Retry-After"] != null))
                        throw new IOException("O GitHub atingiu o limite temporário de consultas nesta rede. Tente novamente mais tarde.", error);
                }
                throw;
            }
        }

        internal static Release ReadRelease(string json, Version installed)
        {
            var version = NewerVersion(json, installed);
            if (version == null) return null;
            var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            string url = "https://github.com/smelofh/DarkMacro/releases/download/" + data["tag_name"] + "/DarkMacro.exe";
            foreach (var entry in (System.Collections.IEnumerable)data["assets"])
            {
                var asset = (Dictionary<string, object>)entry;
                if (!Equals(asset["name"], "DarkMacro.exe") || !Equals(asset["browser_download_url"], url)) continue;
                string digest = Convert.ToString(asset["digest"]);
                long size = Convert.ToInt64(asset["size"]);
                if (!Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$") || size <= 0 || size > 128*1024*1024) break;
                return new Release { Version = version, Url = url, Digest = digest.Substring(7), Size = size };
            }
            throw new InvalidDataException("A versão publicada precisa incluir DarkMacro.exe com SHA-256.");
        }

        internal static string Hash(string path)
        {
            using (var input = File.OpenRead(path))
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        }

        internal static void Validate(string path, Release release)
        {
            if (new FileInfo(path).Length != release.Size ||
                !string.Equals(Hash(path), release.Digest, StringComparison.OrdinalIgnoreCase) ||
                AssemblyName.GetAssemblyName(path).Version != release.Version ||
                FileVersionInfo.GetVersionInfo(path).ProductName != "DarkMacro")
                throw new InvalidDataException("O executável recebido não corresponde à versão publicada.");
        }

        internal static void Download(Release release, string path, IProgress<int> progress)
        {
            var request = (HttpWebRequest)WebRequest.Create(release.Url);
            request.UserAgent = "DarkMacro";
            request.Timeout = request.ReadWriteTimeout = 30000;
            using (var response = request.GetResponse())
            using (var input = response.GetResponseStream())
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                long total = 0;
                int count, previous = -1;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += count;
                    if (total > release.Size) throw new InvalidDataException("Download maior que o esperado.");
                    output.Write(buffer, 0, count);
                    int percent = (int)(100 * total / release.Size);
                    if (percent != previous) progress.Report(percent);
                    previous = percent;
                }
            }
            Validate(path, release);
        }

        internal static string Stage(string target, Guid id)
        {
            return Path.Combine(Path.GetDirectoryName(target), ".darkmacro-" + id.ToString("N") + ".tmp");
        }

        internal static void StartInstaller(string target, Guid id, Release release)
        {
            string hash = Hash(target);
            string folder = Path.Combine(Path.GetTempPath(), "DarkMacro", hash);
            Directory.CreateDirectory(folder);
            string helper = Path.Combine(folder, "Atualizador.exe");
            try { File.Copy(target, helper, false); } catch (IOException) { if (!File.Exists(helper)) throw; }
            if (Hash(helper) != hash) throw new IOException("Não foi possível preparar o atualizador.");
            using (var parent = Process.GetCurrentProcess())
            using (Process.Start(new ProcessStartInfo(helper, "--instalar " + parent.Id + " \"" + target +
                "\" " + id.ToString("N") + " " + release.Version + " " + release.Digest + " " + release.Size)
                { UseShellExecute = false })) { }
        }

        internal static int Install(string[] args)
        {
            try
            {
                string target = Path.GetFullPath(args[2]);
                string staged = Stage(target, Guid.ParseExact(args[3], "N"));
                var release = new Release { Version = Version.Parse(args[4]), Digest = args[5], Size = long.Parse(args[6]) };
                if (Hash(target) != Hash(Application.ExecutablePath) ||
                    release.Version <= AssemblyName.GetAssemblyName(target).Version)
                    throw new IOException("A instalação do DarkMacro mudou. Verifique as atualizações novamente.");
                try
                {
                    Process parent = null;
                    try { parent = Process.GetProcessById(int.Parse(args[1])); } catch (ArgumentException) { }
                    using (parent)
                        if (parent != null && !parent.WaitForExit(30000)) throw new IOException("O DarkMacro continua em uso.");
                    Validate(staged, release);
                    string backup = staged + ".bak";
                    File.Replace(staged, target, backup);
                    try { using (Process.Start(new ProcessStartInfo(target) { UseShellExecute = false })) { } }
                    catch { File.Replace(backup, target, null); throw; }
                    try { File.Delete(backup); } catch (IOException) { }
                }
                finally { if (File.Exists(staged)) File.Delete(staged); }
                return 0;
            }
            catch (Exception error)
            {
                MessageBox.Show("Não foi possível concluir a atualização. " + error.Message, "DarkMacro");
                return 1;
            }
        }

        internal static Version NewerVersion(string json, Version installed)
        {
            var data = new JavaScriptSerializer().DeserializeObject(json) as System.Collections.Generic.Dictionary<string, object>;
            object tag;
            Version latest;
            if (data == null || !data.TryGetValue("tag_name", out tag) || !(tag is string) ||
                !Version.TryParse(((string)tag).TrimStart('v', 'V'), out latest) || latest.Build < 0)
                return null;
            var current = new Version(installed.Major, installed.Minor, installed.Build, Math.Max(0, installed.Revision));
            latest = new Version(latest.Major, latest.Minor, latest.Build, Math.Max(0, latest.Revision));
            return latest > current ? latest : null;
        }
    }
}
