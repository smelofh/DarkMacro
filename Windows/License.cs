using System;
using System.Globalization;
using System.Text;

namespace PainelAtalhos
{
    internal sealed class License
    {
        public readonly string Holder;
        public readonly DateTime ExpiresUtc;

        License(string holder, DateTime expiresUtc) { Holder = holder; ExpiresUtc = expiresUtc; }

        internal static License ReadPayload(byte[] payload, DateTime now)
        {
            const string invalid = "A licença é inválida. Confira o código recebido.";
            string[] data = Encoding.UTF8.GetString(payload).Split(new[] { '\n' }, 3);
            long ticks;
            if (data.Length != 3 || data[0] != "DarkMacro-v1" || String.IsNullOrWhiteSpace(data[2]) ||
                data[2].Length > 80 || data[2].IndexOfAny(new[] { '\r', '\n' }) >= 0 ||
                !Int64.TryParse(data[1], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
                ticks > DateTime.MaxValue.Ticks)
                throw new FormatException(invalid);
            var expires = new DateTime(ticks, DateTimeKind.Utc);
            if (expires <= now) throw new FormatException("Esta licença venceu. Cole uma licença válida para continuar.");
            return new License(data[2], expires);
        }

        public string Remaining(DateTime now)
        {
            var remaining = ExpiresUtc - now;
            if (remaining <= TimeSpan.Zero) return "Licença vencida";
            if (remaining >= TimeSpan.FromDays(1))
                return String.Format("{0} d {1:00} h restantes", (int)remaining.TotalDays, remaining.Hours);
            return String.Format("{0:00}:{1:00}:{2:00} restantes", remaining.Hours, remaining.Minutes, remaining.Seconds);
        }
    }
}
