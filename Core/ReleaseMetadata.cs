using System.Text.Json;
using System.Text.RegularExpressions;

namespace PainelAtalhos
{
    internal static partial class ReleaseMetadata
    {
        internal sealed record Release(Version Version, Uri DownloadUrl, string Sha256, long Size);
        internal const string ReleasesUrl = "https://github.com/smelofh/DarkMacro/releases/";

        [GeneratedRegex(@"^sha256:[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
        private static partial Regex Sha256Digest();

        internal static Release? ReadRelease(JsonElement root, Version installed)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("tag_name", out var tagElement) || tagElement.ValueKind != JsonValueKind.String ||
                !TryParseVersion(tagElement.GetString() ?? "", out var version) || version <= installed)
                return null;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("A versão publicada precisa incluir DarkMacro.exe com SHA-256.");

            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("name", out var name) ||
                    name.ValueKind != JsonValueKind.String || name.GetString() != "DarkMacro.exe" ||
                    !asset.TryGetProperty("browser_download_url", out var urlElement) || urlElement.ValueKind != JsonValueKind.String ||
                    !Uri.TryCreate(urlElement.GetString(), UriKind.Absolute, out var url) ||
                    url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com" ||
                    !url.AbsolutePath.StartsWith("/smelofh/DarkMacro/releases/download/", StringComparison.Ordinal))
                    continue;

                if (!asset.TryGetProperty("digest", out var digestElement) || digestElement.ValueKind != JsonValueKind.String ||
                    !asset.TryGetProperty("size", out var sizeElement) || sizeElement.ValueKind != JsonValueKind.Number)
                    throw new InvalidDataException("A versão publicada precisa incluir DarkMacro.exe com SHA-256.");
                var digest = digestElement.GetString() ?? "";
                if (!sizeElement.TryGetInt64(out var size) || !Sha256Digest().IsMatch(digest) ||
                    size <= 0 || size > 128 * 1024 * 1024)
                    throw new InvalidDataException("A versão publicada precisa incluir DarkMacro.exe com SHA-256.");
                return new Release(version, url, digest[7..], size);
            }
            throw new InvalidDataException("A versão publicada precisa incluir DarkMacro.exe com SHA-256.");
        }

        [GeneratedRegex(@"^[vV]?\d+\.\d+\.\d+(\.\d+)?$", RegexOptions.CultureInvariant)]
        private static partial Regex ReleaseTag();

        internal static string? ExtractTag(string location)
        {
            const string prefix = ReleasesUrl + "tag/";
            if (!location.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var tag = location[prefix.Length..].Split('?', '#')[0];
            return ReleaseTag().IsMatch(tag) ? tag : null;
        }

        internal static bool TryParseVersion(string tag, out Version version)
        {
            version = new Version(0, 0);
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var parsed) || parsed.Build < 0)
                return false;
            version = Normalize(parsed);
            return true;
        }

        internal static Version Normalize(Version value)
        {
            return new Version(value.Major, value.Minor, value.Build, Math.Max(0, value.Revision));
        }

        internal static Version? NewerVersion(string json, Version installed)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String)
                    return null;
                return TryParseVersion(tag.GetString() ?? "", out var latest) && latest > installed ? latest : null;
            }
            catch (JsonException) { return null; }
        }

    }
}
