using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PainelAtalhos
{
    internal sealed partial class AlarmSchedule
    {
        public readonly DateTime[] Punches;
        readonly bool[] handled = new bool[8];
        readonly bool[] reminded = new bool[8];

        internal string FormattedPunches() => string.Join(" ", Array.ConvertAll(Punches,
            punch => punch.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)));

        public struct AlarmEvent
        {
            public readonly int Index;
            public readonly bool Reminder;
            public readonly DateTime Time;

            public AlarmEvent(int index, bool reminder, DateTime time)
            {
                Index = index;
                Reminder = reminder;
                Time = time;
            }
        }

        private struct ScheduleCell
        {
            public bool HasTime;
            public bool Empty;
            public int Hour;
            public int Minute;
        }

        private const int DuplicateWindowMinutes = 10;
        [GeneratedRegex(@"(?<![\d:])(\d{1,2})[:hH](\d{2})(?![\d:])|(?<![\d:])[-–—_]{1,}\s*[:：]\s*[-–—_]{1,}(?![\d:])",
            RegexOptions.CultureInvariant)]
        private static partial Regex CellPattern();

        [GeneratedRegex(@"\b(previst[oa]s?|realizad[oa]s?)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ColumnLabel();

        AlarmSchedule(DateTime[] punches, DateTime now)
        {
            Punches = punches;
            for (int i = 0; i < punches.Length; i++)
            {
                handled[i] = now >= punches[i];
                reminded[i] = now >= punches[i];
            }
        }

        public static AlarmSchedule Parse(string text, DateTime now, bool? useSecondColumn = null)
        {
            var cells = ReadCells(text);
            while (cells.Count > 16 && cells[^1].Empty)
                cells.RemoveAt(cells.Count - 1);
            if (cells.Count > 16)
                throw new FormatException("Há horários demais na colagem. Copie somente uma jornada.");
            if (cells.Count == 16 && cells.TrueForAll(cell => cell.HasTime))
            {
                useSecondColumn ??= ReadColumnOrder(text);
                if (useSecondColumn == null)
                    throw new AmbiguousScheduleException();
                var column = new List<ScheduleCell>(8);
                for (int i = useSecondColumn.Value ? 1 : 0; i < cells.Count; i += 2)
                    column.Add(cells[i]);
                return new AlarmSchedule(ToPunches(column, now), now);
            }
            List<ScheduleCell>? planned;
            if (!TryReadPairs(cells, out planned))
            {
                var timed = new List<ScheduleCell>();
                foreach (var cell in cells) if (cell.HasTime) timed.Add(cell);
                if (timed.Count < 8)
                    throw new FormatException("Não encontrei 8 horários válidos. Apague os textos sem horário e cole novamente.");
                if (timed.Count > 8) timed = ReduceToEight(timed);
                planned = timed;
            }
            return new AlarmSchedule(ToPunches(planned, now), now);
        }

        internal sealed class AmbiguousScheduleException : FormatException
        {
            public AmbiguousScheduleException() : base("Escolha a coluna dos horários previstos.") { }
        }

        static bool? ReadColumnOrder(string text)
        {
            var firstTime = CellPattern().Match(text);
            var labels = ColumnLabel().Matches(text[..firstTime.Index]);
            if (labels.Count != 2) return null;
            bool firstIsPlanned = labels[0].Value.StartsWith("previst", StringComparison.OrdinalIgnoreCase);
            bool secondIsPlanned = labels[1].Value.StartsWith("previst", StringComparison.OrdinalIgnoreCase);
            return firstIsPlanned == secondIsPlanned ? null : secondIsPlanned;
        }

        private static List<ScheduleCell> ReadCells(string text)
        {
            var cells = new List<ScheduleCell>();
            foreach (Match match in CellPattern().Matches(text))
            {
                var cell = new ScheduleCell();
                if (match.Groups[1].Success)
                {
                    cell.HasTime = true;
                    cell.Hour = int.Parse(match.Groups[1].Value);
                    cell.Minute = int.Parse(match.Groups[2].Value);
                }
                else cell.Empty = true;
                cells.Add(cell);
            }
            return cells;
        }

        private static bool TryReadPairs(List<ScheduleCell> cells,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out List<ScheduleCell>? planned)
        {
            planned = null;
            if (cells.Count < 16) return false;
            int bestScore = -1;
            List<ScheduleCell>? best = null;
            for (int offset = 0; offset < 2 && offset + 16 <= cells.Count; offset++)
            {
                for (int orientation = 0; orientation < 2; orientation++)
                {
                    var candidate = new List<ScheduleCell>(8);
                    int empty = 0;
                    bool valid = true;
                    for (int i = 0; i < 8; i++)
                    {
                        int pair = offset + i * 2;
                        int plannedIndex = pair + orientation;
                        var cell = cells[plannedIndex];
                        if (!cell.HasTime) { valid = false; break; }
                        candidate.Add(cell);
                        if (cells[pair + 1 - orientation].Empty) empty++;
                    }
                    if (!valid) continue;
                    int score = empty * 16 - offset * 2 - orientation;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }
            }
            if (best == null) return false;
            planned = best;
            return true;
        }

        private static List<ScheduleCell> ReduceToEight(List<ScheduleCell> cells)
        {
            const int Inf = int.MaxValue / 4;
            int count = cells.Count;
            var cost = new int[count + 1, 9];
            var paired = new bool[count + 1, 9];
            for (int i = 0; i <= count; i++) cost[i, 8] = i == count ? 0 : Inf;
            for (int slot = 7; slot >= 0; slot--)
            {
                for (int index = 0; index <= count; index++)
                {
                    int left = count - index, slotsLeft = 8 - slot;
                    if (left < slotsLeft || left > slotsLeft * 2) { cost[index, slot] = Inf; continue; }
                    int best = cost[index + 1, slot + 1];
                    bool usePair = false;
                    int delta = index + 1 < count ? DuplicateCost(cells[index], cells[index + 1]) : -1;
                    if (delta >= 0)
                    {
                        int candidate = delta + cost[index + 2, slot + 1];
                        if (candidate < best) { best = candidate; usePair = true; }
                    }
                    cost[index, slot] = best;
                    paired[index, slot] = usePair;
                }
            }
            if (cost[0, 0] >= Inf) throw new FormatException("Não consegui separar os 8 horários da folha de ponto.");
            var result = new List<ScheduleCell>(8);
            int position = 0;
            for (int slot = 0; slot < 8; slot++)
            {
                result.Add(cells[position]);
                position += paired[position, slot] ? 2 : 1;
            }
            return result;
        }

        private static int DuplicateCost(ScheduleCell planned, ScheduleCell actual)
        {
            int diff = Math.Abs(planned.Hour * 60 + planned.Minute - actual.Hour * 60 - actual.Minute) % 1440;
            diff = Math.Min(diff, 1440 - diff);
            return diff < DuplicateWindowMinutes ? diff : -1;
        }

        private static DateTime[] ToPunches(List<ScheduleCell> cells, DateTime now)
        {
            if (cells.Count != 8) throw new FormatException("Não encontrei 8 horários válidos.");
            var times = new List<DateTime>();
            DateTime day = now.Date;
            foreach (var cell in cells)
            {
                if (cell.Hour > 23 || cell.Minute > 59) throw new FormatException("Há um horário inválido na escala.");
                DateTime stamp = day.AddHours(cell.Hour).AddMinutes(cell.Minute);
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
            return times.ToArray();
        }

        public TimeSpan Workload
        {
            get
            {
                var total = TimeSpan.Zero;
                for (int i = 0; i < Punches.Length; i += 2)
                    total += Punches[i + 1] - Punches[i];
                return total;
            }
        }

        public DateTime AlertTime(int index)
        {
            return Punches[index].Add(index > 0 && index % 2 == 0 ? TimeSpan.FromSeconds(-75) : TimeSpan.FromMinutes(-5));
        }

        public DateTime ReminderTime(int index)
        {
            return Punches[index].AddSeconds(-15);
        }

        static bool HasReminder(int index)
        {
            return index % 2 == 1;
        }

        public AlarmEvent? NextEvent()
        {
            AlarmEvent? next = null;
            for (int i = 0; i < 8; i++)
            {
                if (!handled[i]) next = Earlier(next, new AlarmEvent(i, false, AlertTime(i)));
                if (HasReminder(i) && !reminded[i]) next = Earlier(next, new AlarmEvent(i, true, ReminderTime(i)));
            }
            return next;
        }

        static AlarmEvent? Earlier(AlarmEvent? current, AlarmEvent candidate)
        {
            return current == null || candidate.Time < current.Value.Time ? candidate : current.Value;
        }

        public IEnumerable<AlarmEvent> TakeDue(DateTime now, bool reportExpired = false)
        {
            for (int i = 0; i < 8; i++)
            {
                if (!handled[i] && now >= AlertTime(i))
                {
                    handled[i] = true;
                    if (reportExpired || now < Punches[i]) yield return new AlarmEvent(i, false, AlertTime(i));
                }
                if (HasReminder(i) && !reminded[i] && now >= ReminderTime(i))
                {
                    reminded[i] = true;
                    if (reportExpired || now < Punches[i]) yield return new AlarmEvent(i, true, ReminderTime(i));
                }
            }
        }

        public static void Verify()
        {
            DateTime day = new DateTime(2026, 12, 5);
            const string workspaceTable = """
                | 12:00 | 12:06 | 13:35 | --:-- | 13:45 | --:-- | 14:30 | --:-- | 14:50 | --:-- | 17:00 | --:-- | 17:10 | --:-- | 18:20 | --:-- | --:-- |
                | :---: | ----- | :---: | ----- | :---: | ----- | :---: | ----- | :---: | ----- | :---: | ----- | :---: | ----- | :---: | ----- | :---: |
                """;
            const string planned = "12:00 13:35 13:45 14:30 14:50 17:00 17:10 18:20";
            if (Parse(workspaceTable, day).FormattedPunches() != planned ||
                Parse(workspaceTable.ReplaceLineEndings(" "), day).FormattedPunches() != planned)
                throw new InvalidOperationException("A tabela do Workspace não preservou os oito horários previstos.");
            var pasted = Parse("teste 00:30 01:00 01:10 02:00 02:20 03:00 03:10 06:00 § sadfasfsa", day);
            if (pasted.FormattedPunches() != "00:30 01:00 01:10 02:00 02:20 03:00 03:10 06:00")
                throw new InvalidOperationException("O campo da escala deve exibir apenas os oito horários.");
            const string bothColumns = "08:01 08:00 10:01 10:00 10:11 10:10 12:01 12:00 12:21 12:20 14:01 14:00 14:11 14:10 16:01 16:00";
            try
            {
                Parse(bothColumns, day);
                throw new InvalidOperationException("A escala ambígua foi aceita sem confirmação.");
            }
            catch (AmbiguousScheduleException) { }
            if (Parse("Realizado Previsto " + bothColumns, day).Punches[0] != day.AddHours(8) ||
                Parse(bothColumns, day, true).Punches[7] != day.AddHours(16) ||
                Parse(bothColumns, day, false).Punches[0] != day.AddHours(8).AddMinutes(1))
                throw new InvalidOperationException("A coluna de horários previstos foi interpretada incorretamente.");
            try
            {
                Parse("07:00 " + bothColumns, day);
                throw new InvalidOperationException("A colagem com horários excedentes foi aceita.");
            }
            catch (FormatException) { }
            var resumed = Parse("08:00 10:00 10:10 12:00 12:20 14:00 14:10 16:00", day.AddHours(9));
            var expired = new List<AlarmEvent>(resumed.TakeDue(day.AddHours(10).AddSeconds(1), reportExpired: true));
            if (expired.Count != 2 || expired[0].Index != 1 || expired[0].Reminder || !expired[1].Reminder ||
                new List<AlarmEvent>(resumed.TakeDue(day.AddHours(10).AddSeconds(2), reportExpired: true)).Count != 0)
                throw new InvalidOperationException("Avisos vencidos da escala foram perdidos ou repetidos.");
            const string midnight = "00:00 01:10 01:20 02:00 02:20 03:00 03:10 06:00";
            var overnightStart = Parse(midnight, day.AddHours(23).AddMinutes(29));
            var overnightFirst = overnightStart.NextEvent();
            var overnightRestart = Parse(midnight, day.AddHours(12).AddMinutes(1)).NextEvent();
            if (overnightFirst == null || overnightFirst.Value.Index != 0 || overnightFirst.Value.Time != overnightStart.AlertTime(0) ||
                overnightStart.AlertTime(0) != day.AddHours(23).AddMinutes(55) ||
                Parse(midnight, day.AddHours(12)).NextEvent() != null ||
                overnightRestart == null || overnightRestart.Value.Index != 0 ||
                Parse(midnight, day.AddHours(3)).Punches[0] != day)
                throw new Exception("Falha ao escolher o dia da jornada na janela de 12 horas.");
            var workloadCheck = Parse("08:00 10:00 10:10 12:00 12:20 14:00 14:10 16:00", day);
            if (workloadCheck.Workload != TimeSpan.FromHours(7) + TimeSpan.FromMinutes(20))
                throw new Exception("Falha no cálculo da carga horária da jornada.");
            var longShift = Parse("08:00 10:00 10:10 12:00 13:00 14:00 14:10 16:20", day);
            var customShift = Parse("08:00 10:00 10:10 12:00 13:15 14:00 14:10 16:20", day);
            if (longShift.Punches[4] != day.AddHours(13) || customShift.AlertTime(4) != day.AddHours(13).AddMinutes(13).AddSeconds(45))
                throw new Exception("Falha nos horários da jornada com lanche estendido.");
            var copied = Parse("11:00 11:00 12:30 --:-- 12:40 --:-- 13:45 --:-- 14:05 --:-- 15:00 --:-- 15:10 --:-- 17:20 --:--",
                day.AddHours(10));
            string[] expectedCopied = { "11:00", "12:30", "12:40", "13:45", "14:05", "15:00", "15:10", "17:20" };
            for (int i = 0; i < 8; i++)
                if (copied.Punches[i].ToString("HH:mm") != expectedCopied[i])
                    throw new Exception("Falha ao limpar os horários copiados do Workspace.");
            var copiedLate = Parse("11:00 11:05 12:30 --:-- 12:40 --:-- 13:45 --:-- 14:05 --:-- 15:00 --:-- 15:10 --:-- 17:20 --:--",
                day.AddHours(10));
            var stripped = Parse("11:00 11:05 12:30 12:40 13:45 14:05 15:00 15:10 17:20", day.AddHours(10));
            var copiedReverse = Parse("11:00 11:00 --:-- 12:30 --:-- 12:40 --:-- 13:45 --:-- 14:05 --:-- 15:00 --:-- 15:10 --:-- 17:20",
                day.AddHours(10));
            if (copiedLate.Punches[0] != day.AddHours(11) || copiedReverse.Punches[1] != day.AddHours(12).AddMinutes(30) ||
                stripped.Punches[7] != day.AddHours(17).AddMinutes(20) || stripped.Punches[1] != day.AddHours(12).AddMinutes(30))
                throw new Exception("Falha ao separar batida prevista da realizada.");
            var full = Parse("08:00 10:00\n10:10 12:00\n12:20 14:00\n14:10 16:00", day);
            for (int i = 0; i < 8; i++)
            {
                DateTime due = full.AlertTime(i);
                if (new List<AlarmEvent>(full.TakeDue(due.AddSeconds(-1))).Count != 0)
                    throw new Exception("Alarme antecipado.");
                var events = new List<AlarmEvent>(full.TakeDue(due));
                if (events.Count != 1 || events[0].Index != i || events[0].Reminder ||
                    new List<AlarmEvent>(full.TakeDue(due)).Count != 0) throw new Exception("Falha no disparo do alarme.");
                if (i % 2 == 1)
                {
                    DateTime reminder = full.ReminderTime(i);
                    if (new List<AlarmEvent>(full.TakeDue(reminder.AddSeconds(-1))).Count != 0)
                        throw new Exception("Lembrete antecipado.");
                    var reminders = new List<AlarmEvent>(full.TakeDue(reminder));
                    if (reminders.Count != 1 || !reminders[0].Reminder || reminders[0].Index != i ||
                        new List<AlarmEvent>(full.TakeDue(reminder)).Count != 0)
                        throw new Exception("Falha no lembrete de 15 segundos.");
                }
            }
            if (full.NextEvent() != null) throw new Exception("Eventos de alarme restantes.");
            var example = Parse("18:00 18:45 18:55 19:20 19:40 20:00 20:10 00:12", day.AddHours(18));
            var expectedEvents = new[] {
                new AlarmEvent(1, false, day.AddHours(18).AddMinutes(40)),
                new AlarmEvent(1, true, day.AddHours(18).AddMinutes(44).AddSeconds(45)),
                new AlarmEvent(2, false, day.AddHours(18).AddMinutes(53).AddSeconds(45)),
                new AlarmEvent(3, false, day.AddHours(19).AddMinutes(15)),
                new AlarmEvent(3, true, day.AddHours(19).AddMinutes(19).AddSeconds(45)),
                new AlarmEvent(4, false, day.AddHours(19).AddMinutes(38).AddSeconds(45)),
                new AlarmEvent(5, false, day.AddHours(19).AddMinutes(55)),
                new AlarmEvent(5, true, day.AddHours(19).AddMinutes(59).AddSeconds(45)),
                new AlarmEvent(6, false, day.AddHours(20).AddMinutes(8).AddSeconds(45)),
                new AlarmEvent(7, false, day.AddDays(1).AddMinutes(7)),
                new AlarmEvent(7, true, day.AddDays(1).AddMinutes(11).AddSeconds(45))
            };
            foreach (var expected in expectedEvents)
            {
                var next = example.NextEvent();
                if (next == null || next.Value.Index != expected.Index || next.Value.Reminder != expected.Reminder ||
                    next.Value.Time != expected.Time)
                    throw new Exception("Falha no horário do aviso da escala.");
                if (new List<AlarmEvent>(example.TakeDue(expected.Time.AddSeconds(-1))).Count != 0)
                    throw new Exception("Aviso da escala antecipado.");
                var dueEvents = new List<AlarmEvent>(example.TakeDue(expected.Time));
                if (dueEvents.Count != 1 || dueEvents[0].Index != expected.Index || dueEvents[0].Reminder != expected.Reminder ||
                    dueEvents[0].Time != expected.Time)
                    throw new Exception("Falha no disparo da escala.");
            }
            if (example.NextEvent() != null ||
                Parse("21:00 23:55 00:05 01:00 01:20 03:00 03:10 05:00", day.AddHours(2)).Punches[2] != day.AddMinutes(5))
                throw new Exception("Falha na contagem das pausas.");
        }
    }
}
