using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class NtpClock
    {
        readonly DateTime utc;
        readonly Stopwatch elapsed;

        NtpClock(DateTime utc)
        {
            this.utc = utc;
            elapsed = Stopwatch.StartNew();
        }

        public DateTime UtcTime { get { return utc.Add(elapsed.Elapsed); } }
        const string WindowsZoneId = "E. South America Standard Time";
        static readonly bool HasWindowsZone = TimeZoneInfo.TryFindSystemTimeZoneById(WindowsZoneId, out _);
        static readonly TimeZoneInfo Brasilia =
            TimeZoneInfo.TryFindSystemTimeZoneById(WindowsZoneId, out var windows) ? windows :
            TimeZoneInfo.TryFindSystemTimeZoneById("America/Sao_Paulo", out var iana) ? iana :
            TimeZoneInfo.CreateCustomTimeZone("Brasília", TimeSpan.FromHours(-3), "Brasília", "Brasília");

        internal static bool WillChangeWindowsZone => HasWindowsZone && TimeZoneInfo.Local.Id != WindowsZoneId;

        public static DateTime BrasiliaTime(DateTime utcTime)
        {
            return TimeZoneInfo.ConvertTimeFromUtc(utcTime, Brasilia);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SystemTime
        {
            public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetSystemTime(ref SystemTime time);

        [DllImport("kernel32.dll")]
        static extern void GetLocalTime(out SystemTime time);

        /// <summary>Deriva do relógio do Windows em UTC — independe do fuso
        /// horário configurado. Só isso deve bloquear os alarmes.</summary>
        internal static bool ClockDrift(DateTime utcReference)
        {
            return Math.Abs((utcReference - DateTime.UtcNow).TotalSeconds) >= 2;
        }

        /// <summary>Fuso do Windows diferente do de Brasília — o horário
        /// mostrado pode estar "errado" para o usuário, mas o NTP continua
        /// correto e os alarmes podem disparar normalmente.</summary>
        internal static bool ZoneDiffers(DateTime utcReference)
        {
            SystemTime local;
            GetLocalTime(out local);
            var windowsTime = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute,
                local.Second, local.Milliseconds);
            return HasWindowsZone && Math.Abs((BrasiliaTime(utcReference) - windowsTime).TotalSeconds) >= 2;
        }

        public static bool WindowsClockDiffers(DateTime utcReference)
        {
            return ClockDrift(utcReference) || ZoneDiffers(utcReference);
        }

        public static int SyncWindows()
        {
            var clock = Query();
            if (clock == null) return 2;
            var now = clock.UtcTime;
            var time = new SystemTime {
                Year = (ushort)now.Year, Month = (ushort)now.Month, Day = (ushort)now.Day,
                DayOfWeek = (ushort)now.DayOfWeek, Hour = (ushort)now.Hour, Minute = (ushort)now.Minute,
                Second = (ushort)now.Second, Milliseconds = (ushort)now.Millisecond
            };
            if (!SetSystemTime(ref time)) return 1;
            if (!WillChangeWindowsZone) return 0;
            using (var zone = Process.Start(new ProcessStartInfo(
                System.IO.Path.Combine(Environment.SystemDirectory, "tzutil.exe"),
                "/s \"E. South America Standard Time\"") { UseShellExecute = false, CreateNoWindow = true }))
            {
                if (zone == null) return 1;
                zone.WaitForExit();
                return zone.ExitCode == 0 ? 0 : 1;
            }
        }

        public static int SyncWindowsAsAdministrator()
        {
            using (var process = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--sincronizar-hora") {
                UseShellExecute = true, Verb = "runas"
            }))
            {
                if (process == null) return 1;
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        static readonly string[] NtpServers = { "pool.ntp.br", "time.google.com", "pool.ntp.org" };

        public static NtpClock? Query()
        {
            foreach (var server in NtpServers)
            {
                var clock = Query(server);
                if (clock != null) return clock;
            }
            return null;
        }

        static NtpClock? Query(string server)
        {
            try
            {
                using (var client = new UdpClient())
                {
                    client.Client.ReceiveTimeout = 2500;
                    client.Connect(server, 123);
                    var packet = new byte[48];
                    packet[0] = 0x23;
                    var nonce = Guid.NewGuid().ToByteArray();
                    Array.Copy(nonce, 0, packet, 40, 8);
                    var trip = Stopwatch.StartNew();
                    client.Send(packet, packet.Length);
                    System.Net.IPEndPoint? source = null;
                    var reply = client.Receive(ref source);
                    if (reply.Length < 48 || (reply[0] & 7) != 4 || (reply[0] >> 6) == 3 ||
                        reply[1] == 0 || reply[1] > 15) return null;
                    for (int i = 0; i < 8; i++) if (reply[24 + i] != nonce[i]) return null;
                    double seconds = ReadWord(reply, 40) + ReadWord(reply, 44) / 4294967296.0;
                    var epoch = new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    var localSeconds = (DateTime.UtcNow - epoch).TotalSeconds;
                    seconds += Math.Round((localSeconds - seconds) / 4294967296.0) * 4294967296.0;
                    return new NtpClock(epoch.AddSeconds(seconds + trip.Elapsed.TotalSeconds / 2));
                }
            }
            catch (SocketException) { return null; }
        }

        static uint ReadWord(byte[] data, int offset)
        {
            return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) |
                ((uint)data[offset + 2] << 8) | data[offset + 3];
        }
    }
}
