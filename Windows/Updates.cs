using System;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;

namespace PainelAtalhos
{
    internal static class Updates
    {
        public const string Page = "https://github.com/smelofh/DarkMacro/releases/latest";
        const string Api = "https://api.github.com/repos/smelofh/DarkMacro/releases/latest";

        public static Version Check(Version installed)
        {
            var request = (HttpWebRequest)WebRequest.Create(Api);
            request.UserAgent = "DarkMacro/" + installed.ToString(3);
            request.Accept = "application/vnd.github+json";
            request.Timeout = 5000;
            request.ReadWriteTimeout = 5000;
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
                return NewerVersion(reader.ReadToEnd(), installed);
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
