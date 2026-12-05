using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PainelAtalhos
{
    internal sealed class AlarmSchedule
    {
        static readonly int[] Breaks = { 10, 20, 10 };
        public readonly DateTime[] Punches;
        readonly bool[] handled = new bool[8];

        AlarmSchedule(DateTime[] punches, DateTime now)
        {
            Punches = punches;
            for (int i = 1; i < punches.Length; i++) handled[i] = now >= punches[i];
        }

        public static AlarmSchedule Parse(string text, DateTime now)
        {
            var matches = Regex.Matches(text, @"(?<![\d:])(\d{1,2})[:hH](\d{2})(?![\d:])");
            if (matches.Count != 5 && matches.Count != 8)
                throw new FormatException("Cole as oito batidas ou a entrada seguida das quatro saídas, em HH:mm.");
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
                if (matches.Count == 5 && (times.Count == 2 || times.Count == 4 || times.Count == 6))
                    times.Add(stamp.AddMinutes(Breaks[times.Count / 2 - 1]));
            }
            for (int i = 0; i < 3; i++)
                if (times[2*i+2] - times[2*i+1] != TimeSpan.FromMinutes(Breaks[i]))
                    throw new FormatException("Confira as pausas. As durações esperadas são 10, 20 e 10 minutos.");
            if (times[7].Date > now.Date && now <= times[7].AddDays(-1))
                for (int i = 0; i < 8; i++) times[i] = times[i].AddDays(-1);
            return new AlarmSchedule(times.ToArray(), now);
        }

        public DateTime AlertTime(int index)
        {
            return Punches[index].AddMinutes(index % 2 == 0 ? -3 : -5);
        }

        public int NextAlarm()
        {
            int next = -1;
            for (int i = 1; i < 8; i++)
                if (!handled[i] && (next < 0 || AlertTime(i) < AlertTime(next))) next = i;
            return next;
        }

        public IEnumerable<int> TakeDue(DateTime now)
        {
            for (int i = 1; i < 8; i++)
            {
                if (handled[i] || now < AlertTime(i)) continue;
                handled[i] = true;
                if (now < Punches[i]) yield return i;
            }
        }

        public static void Verify()
        {
            DateTime day = new DateTime(2026, 12, 5);
            var shortInput = Parse("08:00 10:00 12:00 14:00 16:00", day);
            var full = Parse("08:00 10:00\n10:10 12:00\n12:20 14:00\n14:10 16:00", day);
            for (int i = 0; i < 8; i++)
            {
                if (shortInput.Punches[i] != full.Punches[i]) throw new Exception("Falha ao calcular os retornos.");
                DateTime due = full.Punches[i].AddMinutes(i % 2 == 0 ? -3 : -5);
                if (new List<int>(full.TakeDue(due.AddSeconds(-1))).Count != 0)
                    throw new Exception("Alarme antecipado.");
                var events = new List<int>(full.TakeDue(due));
                if ((i == 0 ? events.Count != 0 : events.Count != 1 || events[0] != i) ||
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
                Parse("21:00 23:55 01:00 03:00 05:00", day.AddHours(2)).Punches[2] != day.AddMinutes(5))
                throw new Exception("Falha na contagem das pausas.");
        }
    }
}
