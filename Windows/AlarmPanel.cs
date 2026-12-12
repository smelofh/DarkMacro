using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PainelAtalhos
{
    internal sealed class AlarmPanel : Panel
    {
        readonly Label feedback;
        readonly Label[] punches = new Label[8];
        readonly Label shiftSummary;
        readonly Button changeShift;
        readonly Control inputRow;
        readonly Label clockWarning;
        readonly Label clock, caption, nextPunch, currentTime, currentDate, clockSource;
        readonly Button clear, firstColumn, secondColumn;
        readonly Card timeline;
        readonly RingFace ring;
        AlarmSound? alarmSound;
        bool shuttingDown;
        Form? hostForm;
        NtpClock? networkClock;
        bool syncingClock, syncAgain;
        bool correctingClock, clockNoticePending;
        DateTime lastCorrectionAttempt = DateTime.MinValue;
        public event Action? ClockCorrected;
        readonly System.Diagnostics.Stopwatch syncTimer = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan nextSync;
        DateTime UtcReference { get { return networkClock == null ? DateTime.UtcNow : networkClock.UtcTime; } }
        internal DateTime AlarmNow { get { return NtpClock.BrasiliaTime(UtcReference); } }
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1 };
        readonly System.Windows.Forms.Timer alarmTimer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly System.Windows.Forms.Timer ringTimer = new System.Windows.Forms.Timer { Interval = 33 };
        AlarmSchedule? schedule;
        readonly string[] punchLabels = new string[8];
        readonly int[] milestoneStates = new int[8];
        int punchMask = -1;
        Form? alert;
        readonly Queue<AlarmSchedule.AlarmEvent> pending = new Queue<AlarmSchedule.AlarmEvent>();
        readonly ColorMessageEditor input;
        string? lastCountdown;
        string? lastTimeText, lastDateText, lastClockText, lastCaptionText, lastNextPunchText;
        int lastClockHour = -1;
        public event Action? AlarmRaised;
        public event Action<string, string>? AlarmNotification;
        public event Action<string>? CountdownChanged;
        public event Action? ClockHourChanged;
        internal bool RememberShift { get; private set; }

        internal void SetRememberShift(bool enabled)
        {
            DesktopPreferences.SavedShift = enabled ? schedule?.FormattedPunches() ?? "" : null;
            RememberShift = enabled;
        }

        internal void RestoreSavedShift()
        {
            var saved = DesktopPreferences.SavedShift;
            RememberShift = saved != null;
            if (string.IsNullOrEmpty(saved)) return;
            try { ActivateSchedule(AlarmSchedule.Parse(saved, AlarmNow)); }
            catch (FormatException) { SetFeedback("Escala salva inválida. Cole os horários novamente.", true); }
        }

        public bool RequiresSync { get; private set; }
        const string ActiveScheduleMessage = "Alarmes ativos nesta sessão, inclusive na bandeja.";
        const string Guide = "Cole os horários da folha de ponto para ativar os alarmes.";
        const int AlarmAlertInterval = 250, AlarmMinInterval = 50, AlarmMaxInterval = 30000;
        static readonly string[] PunchNames = { "Entrada", "Início da Pausa 1", "Retorno da Pausa 1", "Início do Lanche",
            "Retorno do Lanche", "Início da Pausa 2", "Retorno da Pausa 2", "Saída final" };

        public AlarmPanel()
        {
            Array.Fill(milestoneStates, -1);
            Array.Fill(punchLabels, "—");
            DoubleBuffered = true;
            BackColor = Theme.Canvas;
            var form = Theme.Add(this, new Card(), 0, 0, 752, 118);
            feedback = Theme.Label(form, Guide, 20, 9, 475, 29, Theme.Muted);
            var pasteInput = Theme.Edit(form, "Horários do Workspace", 20, 47, 611, 40);
            inputRow = pasteInput.Parent!;
            shiftSummary = Theme.Label(form, "", 20, 47, 466, 40, Theme.Text, 12, true);
            shiftSummary.AutoEllipsis = true;
            changeShift = Theme.Button(form, "Trocar escala", 503, 49, 128, 36, () => {
                SetEntryMode(true);
                pasteInput.Focus();
                pasteInput.SelectAll();
            });
            shiftSummary.Visible = changeShift.Visible = false;
            input = pasteInput;
            pasteInput.TextPasted += () => LoadSchedule();
            input.KeyDown += (_, e) => {
                if (e.KeyCode != Keys.Enter || input.ReadOnly) return;
                e.SuppressKeyPress = true;
                LoadSchedule();
            };
            firstColumn = Theme.Button(form, "1ª coluna", 520, 9, 100, 30, () => LoadSchedule(false));
            secondColumn = Theme.Button(form, "2ª coluna", 632, 9, 100, 30, () => LoadSchedule(true));
            firstColumn.Visible = secondColumn.Visible = false;
            input.TextChanged += (_, _) => firstColumn.Visible = secondColumn.Visible = false;
            clear = Theme.Button(form, "Limpar", 649, 49, 83, 36, () => {
                ShowScheduleText("");
                pending.Clear();
                alarmTimer.Stop();
                ringTimer.Stop();
                SetSchedule(null);
                SetFeedback(Guide, false, Theme.Muted);
                Tick();
            });

            var countdown = Theme.Add(this, new Card(), 0, 134, 368, 380);
            currentTime = Theme.Label(countdown, "", 19, 248, 330, 37, Theme.Text, 17, true);
            currentDate = Theme.Label(countdown, "", 19, 287, 330, 29, Theme.Accent, 13, true);
            clockSource = Theme.Label(countdown, "", 19, 317, 330, 21, Theme.Muted, 8.5f);
            nextPunch = Theme.Label(countdown, "", 19, 342, 330, 28, Theme.Muted, 9);
            nextPunch.AutoEllipsis = true;
            currentTime.TextAlign = currentDate.TextAlign = clockSource.TextAlign = nextPunch.TextAlign = ContentAlignment.MiddleCenter;
            clockWarning = Theme.Label(form, "Horário incorreto. Tentando corrigir automaticamente…",
                20, 9, 552, 29, Theme.Error);
            clockWarning.Visible = false;
            timeline = Theme.Add(this, new Card(), 384, 134, 368, 380);
            timeline.Paint += TimelinePaint;
            for (int i = 0; i < PunchNames.Length; i++)
            {
                int y = 15 + i * 44;
                Theme.Label(timeline, PunchNames[i], 49, y, 234, 44);
                punches[i] = Theme.Label(timeline, "—", 280, y, 67, 44, size: 11, bold: true);
                punches[i].TextAlign = ContentAlignment.MiddleRight;
            }

            ring = Theme.Add(countdown, new RingFace(), 66, 14, 236, 236);
            clock = Theme.Label(ring, "--:--:--", 32, 88, 172, 46, size: 24, bold: true);
            caption = Theme.Label(ring, "Próxima pausa", 30, 135, 176, 26, Theme.Muted);
            clock.TextAlign = caption.TextAlign = ContentAlignment.MiddleCenter;
            clock.BackColor = caption.BackColor = Theme.Card;
            currentTime.BackColor = currentDate.BackColor = nextPunch.BackColor = Theme.Card;

            alarmTimer.Tick += delegate { CheckAlarms(); };
            ringTimer.Tick += delegate { SmoothRingTick(); };
            timer.Tick += delegate {
                Tick();
                timer.Interval = Math.Max(15, 1000 - AlarmNow.Millisecond);
            };
            timer.Start();
            SystemEvents.PowerModeChanged += ResumeClock;
            SystemEvents.TimeChanged += TimeChanged;
        }

        internal void FinishShiftEditOutside(Control? clicked)
        {
            if (!inputRow.Visible || input.ReadOnly || clicked == inputRow || inputRow.Contains(clicked) ||
                clicked == firstColumn || clicked == secondColumn || clicked == clear ||
                (clicked != null && clicked == input.ContextMenuStrip)) return;

            string text = input.Text.Trim();
            string? activeHours = schedule?.FormattedPunches();
            if (text.Length > 0 && text != activeHours)
            {
                LoadSchedule();
                return;
            }
            if (activeHours == null) return;

            ShowScheduleText(activeHours);
            firstColumn.Visible = secondColumn.Visible = false;
            SetEntryMode(false);
            SetFeedback(ActiveScheduleMessage, false, Theme.Accent);
        }

        void SetEntryMode(bool editing)
        {
            inputRow.Visible = editing;
            shiftSummary.Visible = changeShift.Visible = !editing;
        }

        static string WorkloadText(TimeSpan value)
        {
            return $"{(int)value.TotalHours}h{value.Minutes:00}";
        }

        void SetSchedule(AlarmSchedule? next)
        {
            if (RememberShift) DesktopPreferences.SavedShift = next?.FormattedPunches() ?? "";
            schedule = next;
            shiftSummary.Text = next == null ? "" :
                $"Jornada das {next.Punches[0]:HH:mm} às {next.Punches[^1]:HH:mm} · Carga horária: {WorkloadText(next.Workload)}";
            SetEntryMode(next == null);
            if (next == null) Array.Fill(punchLabels, "—");
            else for (int i = 0; i < punchLabels.Length; i++)
                punchLabels[i] = next.Punches[i].ToString("HH:mm", CultureInfo.InvariantCulture);
            for (int i = 0; i < punches.Length; i++) punches[i].Text = punchLabels[i];
            punchMask = -1;
            Array.Fill(milestoneStates, -1);
            ring.Progress = 0f;
            ringTimer.Stop();
            lastClockText = lastCaptionText = lastNextPunchText = lastCountdown = null;
            timeline.Invalidate();
        }

        void ActivateSchedule(AlarmSchedule next)
        {
            ShowScheduleText(next.FormattedPunches());
            pending.Clear();
            alarmTimer.Stop();
            ringTimer.Stop();
            SetSchedule(next);
            SetFeedback(ActiveScheduleMessage, false, Theme.Accent);
            Tick();
            CheckAlarms();
        }

        void ShowScheduleText(string text)
        {
            input.Text = text;
            input.GotoPosition(0);
            input.XOffset = 0;
            input.Invalidate();
        }

        void LoadSchedule(bool? useSecondColumn = null)
        {
            if (alert != null) return;
            firstColumn.Visible = secondColumn.Visible = false;
            if (string.IsNullOrWhiteSpace(input.Text))
            {
                SetFeedback(Guide, false, Theme.Muted);
                return;
            }
            try
            {
                var candidate = AlarmSchedule.Parse(input.Text, AlarmNow, useSecondColumn);
                ActivateSchedule(candidate);
            }
            catch (AlarmSchedule.AmbiguousScheduleException)
            {
                SetFeedback("Escolha a coluna com os horários previstos.", false);
                firstColumn.Visible = secondColumn.Visible = true;
            }
            catch (FormatException error) { SetFeedback(error.Message, true); }
        }

        void SetFeedback(string message, bool error, Color? color = null)
        {
            feedback.Text = message;
            feedback.ForeColor = color ?? (error ? Theme.Error : Theme.Muted);
        }

        void CheckAlarms()
        {
            if (IsDisposed || shuttingDown) return;
            var current = schedule;
            var now = AlarmNow;
            if (current == null || RequiresSync)
            {
                ScheduleAlarmTimer(now);
                return;
            }
            foreach (var alarm in current.TakeDue(now, reportExpired: true)) pending.Enqueue(alarm);
            if (alert != null)
            {
                ScheduleAlarmTimer(now);
                return;
            }
            int missed = 0;
            while (pending.TryDequeue(out var alarm))
            {
                if (now < current.Punches[alarm.Index]) { ShowAlarm(alarm, current); break; }
                missed++;
            }
            if (missed > 0)
                SetFeedback(missed == 1 ? "Um aviso venceu enquanto o app estava indisponível." :
                    missed + " avisos venceram enquanto o app estava indisponível.", true);
            ScheduleAlarmTimer(now);
        }

        void ScheduleAlarmTimer(DateTime now)
        {
            if (IsDisposed) return;
            if (schedule == null || RequiresSync)
            {
                StopAlarmTimer();
                return;
            }
            if (alert != null)
            {
                SetAlarmInterval(AlarmAlertInterval);
                return;
            }
            if (pending.Count > 0)
            {
                SetAlarmInterval(AlarmMinInterval);
                return;
            }
            var next = schedule.NextEvent();
            if (!next.HasValue)
            {
                StopAlarmTimer();
                return;
            }
            SetAlarmInterval((int)Math.Ceiling((next.Value.Time - now).TotalMilliseconds));
        }

        void SetAlarmInterval(int interval)
        {
            alarmTimer.Interval = Math.Max(AlarmMinInterval, Math.Min(AlarmMaxInterval, interval));
            if (!alarmTimer.Enabled) alarmTimer.Start();
        }

        void StopAlarmTimer()
        {
            if (alarmTimer.Enabled) alarmTimer.Stop();
        }

        Form? HostForm()
        {
            if (hostForm == null || hostForm.IsDisposed) hostForm = FindForm();
            return hostForm;
        }

        bool ShouldRender()
        {
            return Visible && HostForm()?.WindowState != FormWindowState.Minimized;
        }

        void Tick()
        {
            if (syncTimer.Elapsed >= nextSync) SyncClock();
            DateTime now = AlarmNow;
            bool outOfSync = NtpClock.WindowsClockDiffers(UtcReference);
            if (lastClockHour != now.Hour)
            {
                lastClockHour = now.Hour;
                ClockHourChanged?.Invoke();
            }
            RequiresSync = outOfSync;
            if (!outOfSync && clockNoticePending)
            {
                clockNoticePending = false;
                ClockCorrected?.Invoke();
            }
            bool render = ShouldRender();
            var next = schedule?.NextEvent();
            if (outOfSync)
            {
                StopAlarmTimer();
                MaybeCorrectClock(now);
            }
            else if (!alarmTimer.Enabled) ScheduleAlarmTimer(now);
            if (render)
            {
                UpdateTimeline(now);
                UpdateClockFace(now, outOfSync);
            }
            UpdateCountdown(now, outOfSync, next);
            UpdateRing(now, render, outOfSync, next);
            UpdateRingTimer(render, outOfSync, next);
        }

        void UpdateTimeline(DateTime now)
        {
            int mask = 0;
            bool highlightNext = true;
            for (int i = 0; i < punches.Length; i++)
            {
                bool elapsed = schedule != null && now >= schedule.Punches[i];
                if (elapsed) mask |= 1 << i;
                bool upcoming = schedule != null && !elapsed && highlightNext;
                if (upcoming) highlightNext = false;
                int state = (elapsed ? 1 : 0) | (upcoming ? 2 : 0);
                milestoneStates[i] = state;
            }
            if (mask != punchMask)
            {
                punchMask = mask;
                for (int i = 0; i < punches.Length; i++)
                    punches[i].ForeColor = (mask & (1 << i)) != 0 ? Theme.Accent : Theme.Text;
            }
            if (schedule != null) timeline.Invalidate();
        }

        void TimelinePaint(object? sender, PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float x = timeline.LogicalToDeviceUnits(28);
            float top = NodeY(0), bottom = NodeY(7);
            float width = timeline.LogicalToDeviceUnits(6);
            using var track = new Pen(Theme.Border, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawLine(track, x, top, x, bottom);
            if (schedule == null) return;

            float y = (float)TimelineY(AlarmNow);
            bool moving = y > top && y < bottom;
            using var dot = new SolidBrush(Theme.Text);
            float radius = width / 2;
            for (int i = 0; i < punches.Length; i++)
            {
                float center = NodeY(i);
                if (milestoneStates[i] == 2 && (!moving || Math.Abs(center - y) > width * 1.5f))
                    graphics.FillEllipse(dot, x - radius, center - radius, width, width);
            }
            if (!moving) return;
            using var progress = new Pen(Theme.Accent, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawLine(progress, x, top, x, y);
            float diameter = timeline.LogicalToDeviceUnits(8);
            var marker = new RectangleF(x - diameter / 2, y - diameter / 2, diameter, diameter);
            using var fill = new SolidBrush(Theme.Accent);
            using var outline = new Pen(Theme.Text, timeline.LogicalToDeviceUnits(2));
            graphics.FillEllipse(fill, marker);
            graphics.DrawEllipse(outline, marker);
        }

        int NodeY(int index) => punches[index].Top + punches[index].Height / 2;

        double TimelineY(DateTime now)
        {
            if (schedule == null) return NodeY(0);
            if (now <= schedule.Punches[0]) return NodeY(0);
            if (now >= schedule.Punches[7]) return NodeY(7);
            for (int i = 0; i < 7; i++)
            {
                if (now < schedule.Punches[i + 1])
                {
                    double span = (schedule.Punches[i + 1] - schedule.Punches[i]).TotalSeconds;
                    double fraction = span <= 0 ? 0 : (now - schedule.Punches[i]).TotalSeconds / span;
                    return NodeY(i) + fraction * (NodeY(i + 1) - NodeY(i));
                }
            }
            return NodeY(7);
        }

        void UpdateClockFace(DateTime now, bool outOfSync)
        {
            string timeText = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (timeText != lastTimeText)
            {
                lastTimeText = timeText;
                currentTime.Text = timeText;
            }
            string source = networkClock == null ? "Horário de Brasília · relógio do PC" : "Horário de Brasília · NTP";
            if (clockSource.Text != source) clockSource.Text = source;
            string dateText = now.ToString("dddd, dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
            dateText = char.ToUpperInvariant(dateText[0]) + dateText[1..];
            if (dateText != lastDateText)
            {
                lastDateText = dateText;
                currentDate.Text = dateText;
            }
            SetVisibility(clockWarning, outOfSync);
            SetVisibility(feedback, !outOfSync);
        }

        static void SetVisibility(Control control, bool visible)
        {
            if (control.Visible != visible) control.Visible = visible;
        }

        void UpdateCountdown(DateTime now, bool outOfSync, AlarmSchedule.AlarmEvent? next)
        {
            string remaining = outOfSync || !next.HasValue ? "--:--:--" : FormatRemaining(TimeSpan.FromSeconds(
                Math.Max(0, Math.Ceiling((next.Value.Time - now).TotalSeconds))));
            string captionText = alert != null ? "Alarme tocando" : outOfSync ? "Ajustando o horário…" :
                schedule == null ? "Próximo aviso" : !next.HasValue ? "Avisos concluídos" :
                "Próximo aviso às " + next.Value.Time.ToString(next.Value.Reminder ? "HH:mm:ss" : "HH:mm",
                    CultureInfo.InvariantCulture);
            string clockText = alert == null ? remaining : "00:00:00";
            if (clockText != lastClockText)
            {
                lastClockText = clockText;
                clock.Text = clockText;
            }
            if (captionText != lastCaptionText)
            {
                lastCaptionText = captionText;
                caption.Text = captionText;
            }
            string nextText = alert != null ? "Alarme em reprodução" : outOfSync ?
                "Corrigindo o horário automaticamente" : schedule == null ? "Próxima batida · —" :
                !next.HasValue ? "Todos os avisos concluídos" :
                (next.Value.Reminder ? "Lembrete · " : "Aviso · ") + PunchNames[next.Value.Index] + " · " +
                next.Value.Time.ToString(next.Value.Reminder ? "HH:mm:ss" : "HH:mm", CultureInfo.InvariantCulture);
            if (nextText != lastNextPunchText)
            {
                lastNextPunchText = nextText;
                nextPunch.Text = nextText;
            }
            string countdown = alert != null || outOfSync ? captionText :
                "Próximo alarme · " + (!next.HasValue ? "—" : remaining);
            if (countdown != lastCountdown)
            {
                lastCountdown = countdown;
                CountdownChanged?.Invoke(countdown);
            }
        }

        static string FormatRemaining(TimeSpan value)
        {
            return value.Days > 0 ? value.Days + "d " + value.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) :
                value.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        }

        void UpdateRing(DateTime now, bool render, bool outOfSync, AlarmSchedule.AlarmEvent? next)
        {
            float progress = alert != null ? 1f : 0f;
            if (render && !outOfSync && alert == null && next.HasValue && schedule != null)
            {
                DateTime end = next.Value.Time;
                DateTime start = next.Value.Index == 0 ? end.AddMinutes(-5) : schedule.Punches[0];
                for (int i = 1; i < schedule.Punches.Length; i++)
                {
                    DateTime previous = schedule.AlertTime(i);
                    if (previous < end && previous > start) start = previous;
                }
                progress = (float)Math.Max(0, Math.Min(1, (now - start).TotalSeconds /
                    Math.Max(1, (end - start).TotalSeconds)));
            }
            if (render && progress != ring.Progress) ring.Progress = progress;
        }

        void UpdateRingTimer(bool render, bool outOfSync, AlarmSchedule.AlarmEvent? next)
        {
            bool animate = render && !outOfSync && alert == null && schedule != null && next.HasValue &&
                ring.Progress > 0.0001f && ring.Progress < 0.9999f;
            if (animate)
            {
                if (!ringTimer.Enabled) ringTimer.Start();
            }
            else if (ringTimer.Enabled) ringTimer.Stop();
        }

        void SmoothRingTick()
        {
            if (IsDisposed) return;
            DateTime now = AlarmNow;
            bool render = ShouldRender();
            var next = schedule?.NextEvent();
            UpdateRing(now, render, RequiresSync, next);
            UpdateRingTimer(render, RequiresSync, next);
        }

        async void SyncClock()
        {
            if (syncingClock) return;
            syncingClock = true;
            nextSync = TimeSpan.MaxValue;
            NtpClock? clock = null;
            try { clock = await Task.Run(() => NtpClock.Query()); }
            catch { }
            syncingClock = false;
            if (IsDisposed) return;
            if (clock != null) networkClock = clock;
            nextSync = syncTimer.Elapsed.Add(TimeSpan.FromMinutes(clock == null ? 2 : 30));
            if (clock != null) Tick();
            if (syncAgain)
            {
                syncAgain = false;
                SyncClock();
            }
        }

        void ResumeClock(object? sender, PowerModeChangedEventArgs args)
        {
            if (args.Mode == PowerModes.Resume) RequestClockSync();
        }

        void TimeChanged(object? sender, EventArgs args)
        {
            TimeZoneInfo.ClearCachedData();
            RequestClockSync();
        }

        void RequestClockSync()
        {
            var host = HostForm();
            if (IsDisposed || host?.IsHandleCreated != true) return;
            try
            {
                host.BeginInvoke(() => {
                    if (IsDisposed) return;
                    if (syncingClock) syncAgain = true;
                    else SyncClock();
                });
            }
            catch (InvalidOperationException) { } // A janela foi fechada.
        }

        void MaybeCorrectClock(DateTime now)
        {
            if (correctingClock || networkClock == null ||
                now - lastCorrectionAttempt < TimeSpan.FromMinutes(30)) return;
            lastCorrectionAttempt = now;
            CorrectWindowsClock();
        }

        async void CorrectWindowsClock()
        {
            correctingClock = true;
            try
            {
                int result = await Task.Run(() => NtpClock.SyncWindowsAsAdministrator());
                if (IsDisposed) return;
                if (result == 0) clockNoticePending = true;
                Tick();
            }
            catch (Exception)
            {
                if (!IsDisposed)
                    clockWarning.Text = "Não foi possível corrigir o horário automaticamente.";
            }
            finally { correctingClock = false; }
        }

        static bool IsReturn(int index) => index is 2 or 4 or 6;

        void ShowAlarm(AlarmSchedule.AlarmEvent alarm, AlarmSchedule current)
        {
            if (AlarmRaised != null) AlarmRaised();
            int index = alarm.Index;
            input.ReadOnly = true;
            changeShift.Enabled = clear.Enabled = false;
            bool returning = IsReturn(index);
            string action = returning ? PunchNames[index] : "BATER PONTO NO WORKSPACE";
            string detail = (returning ? "Batida" : PunchNames[index]) + " às " +
                current.Punches[index].ToString("HH:mm") + (alarm.Reminder ? " · faltam 15s" : "");
            var window = new PopupWindow("DarkMacro · Alarme", new Size(416, 194)) {
                TopMost = true, ControlBox = false, StartPosition = FormStartPosition.CenterScreen
            };
            alert = window;
            window.Header("\uE7E7", action, returning ? 15 : 13);
            Theme.Label(window, detail, 24, 73, 368, 40, Theme.Accent, 12, true);
            var footer = window.Footer(132);
            window.KeyPreview = true;
            window.KeyDown += delegate(object? sender, KeyEventArgs e) {
                if (e.KeyCode != Keys.Escape) return;
                e.SuppressKeyPress = true;
                window.Close();
            };
            window.AcceptButton = Theme.Button(footer, alarm.Reminder || returning || index == 0 ? "Okay" : "Dei standby",
                254, 13, 140, 36, window.Close, true);
            window.FormClosed += delegate {
                StopSound();
                alert = null;
                input.ReadOnly = false;
                changeShift.Enabled = clear.Enabled = true;
                if (!IsDisposed && !shuttingDown) CheckAlarms();
            };

            var owner = HostForm();
            if (owner != null) window.Show(owner); else window.Show();
            window.Activate();
            Native.Flash(owner?.Handle ?? window.Handle);
            AlarmNotification?.Invoke(action, detail);
            StopSound();
            PlaySound();
        }

        void PlaySound()
        {
            alarmSound = AlarmSound.Play();
            if (alarmSound != null) return;
            System.Media.SystemSounds.Exclamation.Play();
            SetFeedback("Falha ao iniciar o áudio. Confira a saída de som do Windows.", true);
        }

        void StopSound()
        {
            alarmSound?.Dispose();
            alarmSound = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                shuttingDown = true;
                SystemEvents.PowerModeChanged -= ResumeClock;
                SystemEvents.TimeChanged -= TimeChanged;
                timer.Dispose();
                alarmTimer.Dispose();
                ringTimer.Dispose();
                if (alert != null) alert.Close();
                StopSound();
            }
            base.Dispose(disposing);
        }
    }
}
