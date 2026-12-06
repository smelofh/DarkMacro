using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PainelAtalhos
{
    internal sealed class AlarmSchedule
    {
        public readonly DateTime[] Punches;
        readonly bool[] handled = new bool[8];

        AlarmSchedule(DateTime[] punches, DateTime now)
        {
            Punches = punches;
            for (int i = 0; i < punches.Length; i++) handled[i] = now >= punches[i];
        }

        public static AlarmSchedule Parse(string text, DateTime now)
        {
            var matches = Regex.Matches(text, @"(?<![\d:])(\d{1,2})[:hH](\d{2})(?![\d:])");
            if (matches.Count != 8)
                throw new FormatException("Cole os 8 horários da folha de ponto em ordem, no formato HH:mm.");
            var times = new List<DateTime>();
            DateTime day = now.Date;
            foreach (Match match in matches)
            {
                int h = int.Parse(match.Groups[1].Value), m = int.Parse(match.Groups[2].Value);
                if (h > 23 || m > 59) throw new FormatException("Há um horário inválido na escala.");
                DateTime stamp = day.AddHours(h).AddMinutes(m);
                if (times.Count > 0 && stamp < times[times.Count - 1])
                {
                    day = day.AddDays(1);
                    stamp = stamp.AddDays(1);
                }
                if (times.Count > 0 && (stamp <= times[times.Count - 1] || stamp >= times[0].AddDays(1)))
                    throw new FormatException("Confira a ordem das batidas da jornada.");
                times.Add(stamp);
            }
            int dayOffset = 0;
            if (times[7].Date > now.Date && now < times[7].AddDays(-1))
                dayOffset = -1;
            else if (now >= times[7] && times[0].AddDays(1) - now < TimeSpan.FromHours(12))
                dayOffset = 1;
            if (dayOffset != 0)
                for (int i = 0; i < times.Count; i++) times[i] = times[i].AddDays(dayOffset);
            return new AlarmSchedule(times.ToArray(), now);
        }

        public DateTime AlertTime(int index)
        {
            return Punches[index].AddMinutes(index > 0 && index % 2 == 0 ? -3 : -5);
        }

        public int NextAlarm()
        {
            int next = -1;
            for (int i = 0; i < 8; i++)
                if (!handled[i] && (next < 0 || AlertTime(i) < AlertTime(next))) next = i;
            return next;
        }

        public IEnumerable<int> TakeDue(DateTime now)
        {
            for (int i = 0; i < 8; i++)
            {
                if (handled[i] || now < AlertTime(i)) continue;
                handled[i] = true;
                if (now < Punches[i]) yield return i;
            }
        }

        public static void Verify()
        {
            DateTime day = new DateTime(2026, 12, 5);
            const string midnight = "00:00 01:10 01:20 02:00 02:20 03:00 03:10 06:00";
            var overnightStart = Parse(midnight, day.AddHours(23).AddMinutes(29));
            if (overnightStart.Punches[0] != day.AddDays(1) || overnightStart.NextAlarm() != 0 ||
                overnightStart.AlertTime(0) != day.AddHours(23).AddMinutes(55) ||
                Parse(midnight, day.AddHours(12)).NextAlarm() != -1 ||
                Parse(midnight, day.AddHours(12).AddMinutes(1)).NextAlarm() != 0 ||
                Parse(midnight, day.AddHours(3)).Punches[0] != day)
                throw new Exception("Falha ao escolher o dia da jornada na janela de 12 horas.");
            var longShift = Parse("08:00 10:00 10:10 12:00 13:00 14:00 14:10 16:20", day);
            var customShift = Parse("08:00 10:00 10:10 12:00 13:15 14:00 14:10 16:20", day);
            if (longShift.Punches[4] != day.AddHours(13) || customShift.AlertTime(4) != day.AddHours(13).AddMinutes(12))
                throw new Exception("Falha nos horários da jornada com lanche estendido.");
            var full = Parse("08:00 10:00\n10:10 12:00\n12:20 14:00\n14:10 16:00", day);
            for (int i = 0; i < 8; i++)
            {
                DateTime due = full.Punches[i].AddMinutes(i > 0 && i % 2 == 0 ? -3 : -5);
                if (new List<int>(full.TakeDue(due.AddSeconds(-1))).Count != 0)
                    throw new Exception("Alarme antecipado.");
                var events = new List<int>(full.TakeDue(due));
                if (events.Count != 1 || events[0] != i ||
                    new List<int>(full.TakeDue(due)).Count != 0) throw new Exception("Falha no disparo do alarme.");
            }
            var example = Parse("18:00 18:45 18:55 19:20 19:40 20:00 20:10 00:12", day.AddHours(18));
            int[] minutes = {1120, 1132, 1155, 1177, 1195, 1207, 1447};
            for (int i = 0; i < minutes.Length; i++)
            {
                DateTime expected = day.AddMinutes(minutes[i]);
                if (example.NextAlarm() != i + 1 || example.AlertTime(i + 1) != expected ||
                    new List<int>(example.TakeDue(expected.AddSeconds(-1))).Count != 0 ||
                    !new List<int>(example.TakeDue(expected)).Contains(i + 1))
                    throw new Exception("Falha no horário do aviso da escala.");
            }
            if (example.NextAlarm() != -1 ||
                Parse("21:00 23:55 00:05 01:00 01:20 03:00 03:10 05:00", day.AddHours(2)).Punches[2] != day.AddMinutes(5))
                throw new Exception("Falha na contagem das pausas.");
        }
    }
}
