using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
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
        readonly Label[] milestones = new Label[8];
        readonly Label clock, caption;
        readonly Label currentTime, currentDate, clockWarning;
        readonly Button clear, firstColumn, secondColumn;
        NtpClock? networkClock;
        readonly string schedulePath;
        bool syncingClock, syncAgain;
        bool savingSchedule, scheduleEdited;
        readonly System.Diagnostics.Stopwatch syncTimer = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan nextSync;
        DateTime UtcReference { get { return networkClock == null ? DateTime.UtcNow : networkClock.UtcTime; } }
        internal DateTime AlarmNow { get { return NtpClock.BrasiliaTime(UtcReference); } }
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly System.Windows.Forms.Timer alarmTimer = new System.Windows.Forms.Timer { Interval = 250 };
        AlarmSchedule? schedule;
        Form? alert;
        readonly Queue<AlarmSchedule.AlarmEvent> pending = new Queue<AlarmSchedule.AlarmEvent>();
        readonly Stream? sound = typeof(AlarmPanel).Assembly.GetManifestResourceStream("AlarmClock.wav");
        readonly SoundPlayer player;
        readonly TextBox input;
        float ringProgress;
        string? lastCountdown;
        public event Action? AlarmRaised;
        public event Action<string, string>? AlarmNotification;
        public event Action<string>? CountdownChanged;
        public bool RequiresSync { get; private set; }
        const string Guide = "Cole os horários da folha de ponto para ativar os alarmes.";

        public AlarmPanel(string localFolder)
        {
            schedulePath = Path.Combine(localFolder, "DarkMacro", "jornada.txt");
            player = new SoundPlayer(sound);
            DoubleBuffered = true;
            BackColor = Theme.Canvas;
            var form = Theme.Add(this, new Card(), 0, 0, 752, 118);
            feedback = Theme.Label(form, Guide, 20, 9, 475, 29, Theme.Muted);
            var inputRow = Theme.Add(form, new TableLayoutPanel {
                ColumnCount = 2, RowCount = 1, BackColor = Theme.Card
            }, 20, 47, 712, 40);
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
            var pasteInput = (FlattenPasteTextBox)Theme.Edit(inputRow, "Horários do Workspace", 0, 0, 611, 40, false, true);
            pasteInput.Parent!.Margin = new Padding(0, 0, 6, 0);
            pasteInput.Parent.Dock = DockStyle.Fill;
            input = pasteInput;
            pasteInput.TextPasted += async () => await LoadSchedule();
            input.KeyDown += async (_, e) => {
                if (e.KeyCode != Keys.Enter || input.ReadOnly) return;
                e.SuppressKeyPress = true;
                await LoadSchedule();
            };
            firstColumn = Theme.Button(form, "1ª coluna", 520, 9, 100, 30, async () => await LoadSchedule(false));
            secondColumn = Theme.Button(form, "2ª coluna", 632, 9, 100, 30, async () => await LoadSchedule(true));
            firstColumn.Visible = secondColumn.Visible = false;
            input.TextChanged += (_, _) => firstColumn.Visible = secondColumn.Visible = false;
            clear = Theme.Button(inputRow, "Limpar", 0, 0, 83, 36, async () => {
                if (!await SaveSchedule(null)) return;
                input.Clear();
                schedule = null;
                pending.Clear();
                alarmTimer.Stop();
                SetFeedback(Guide, false, Theme.Muted);
                Tick();
            });
            clear.Margin = new Padding(12, 2, 0, 2);
            clear.Dock = DockStyle.Fill;
            var countdown = Theme.Add(this, new Card(), 0, 134, 368, 380);
            currentTime = Theme.Label(countdown, "", 19, 281, 330, 37, Theme.Text, 17, true);
            currentDate = Theme.Label(countdown, "", 19, 316, 330, 22, Theme.Muted, 8.5f);
            currentTime.TextAlign = currentDate.TextAlign = ContentAlignment.MiddleCenter;
            clockWarning = Theme.Label(form, "Hora dessincronizada. Sincronize para receber os alarmes.",
                20, 9, 552, 29, Theme.Error);
            clockWarning.Visible = false;
            string[] names = { "Entrada", "Início da Pausa 1", "Retorno da Pausa 1", "Início do Lanche",
                "Retorno do Lanche", "Início da Pausa 2", "Retorno da Pausa 2", "Saída final" };
            var timeline = Theme.Add(this, new Card(), 384, 134, 368, 380);
            timeline.Paint += delegate(object? sender, PaintEventArgs e) {
                var first = milestones[0].Bounds;
                var last = milestones[7].Bounds;
                using (var pen = new Pen(Theme.Border, 2))
                    e.Graphics.DrawLine(pen, first.Left + first.Width / 2, first.Top + first.Height / 2,
                        last.Left + last.Width / 2, last.Top + last.Height / 2);
            };
            for (int i = 0; i < names.Length; i++)
            {
                int y = 15 + i * 44;
                milestones[i] = Theme.Label(timeline, "●", 18, y, 20, 44, Theme.Border, 8);
                milestones[i].TextAlign = ContentAlignment.MiddleCenter;
                Theme.Label(timeline, names[i], 49, y, 234, 44);
                punches[i] = Theme.Label(timeline, "—", 280, y, 67, 44, size: 11, bold: true);
                punches[i].TextAlign = ContentAlignment.MiddleRight;
            }

            var ring = Theme.Add(countdown, new BufferedPanel { BackColor = Theme.Card }, 66, 14, 236, 236);
            ring.Paint += delegate(object? sender, PaintEventArgs e) {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var track = Rectangle.Inflate(ring.ClientRectangle, -10, -10);
                using (var pen = new Pen(Theme.Badge, 8)) e.Graphics.DrawEllipse(pen, track);
                if (ringProgress > 0)
                {
                    using (var pen = new Pen(Theme.Accent, 8))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        e.Graphics.DrawArc(pen, track, -90, ringProgress * 360);
                    }
                }
            };
            clock = Theme.Label(ring, "--:--:--", 32, 88, 172, 46, size: 24, bold: true);
            caption = Theme.Label(ring, "Próxima pausa", 30, 135, 176, 26, Theme.Muted);
            clock.TextAlign = caption.TextAlign = ContentAlignment.MiddleCenter;
            clock.BackColor = caption.BackColor = Theme.Card;
            currentTime.BackColor = currentDate.BackColor = Theme.Card;

            alarmTimer.Tick += delegate { CheckAlarms(); };
            timer.Tick += delegate {
                Tick();
                timer.Interval = Math.Max(15, 1000 - AlarmNow.Millisecond);
            };
            timer.Start();
            SystemEvents.PowerModeChanged += ResumeClock;
            SystemEvents.TimeChanged += TimeChanged;
        }

        internal async Task RestoreSchedule()
        {
            try
            {
                var punches = await Task.Run(() => File.Exists(schedulePath)
                    ? Array.ConvertAll(File.ReadAllLines(schedulePath),
                        line => DateTime.ParseExact(line, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind))
                    : Array.Empty<DateTime>());
                if (IsDisposed || scheduleEdited || schedule != null || input.TextLength != 0) return;
                var restored = AlarmSchedule.Restore(punches, AlarmNow);
                if (restored != null) ActivateSchedule(restored);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                if (!IsDisposed) SetFeedback("Não foi possível restaurar a jornada. Cole os horários novamente.", true);
            }
        }

        async Task<bool> SaveSchedule(AlarmSchedule? next)
        {
            if (savingSchedule || alert != null) return false;
            scheduleEdited = true;
            savingSchedule = true;
            input.ReadOnly = true;
            try
            {
                await Task.Run(() => WriteSchedule(next));
                return !IsDisposed;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!IsDisposed) SetFeedback("Não foi possível salvar a jornada: " + error.Message, true);
                return false;
            }
            finally
            {
                savingSchedule = false;
                if (!IsDisposed) input.ReadOnly = alert != null;
            }
        }

        void WriteSchedule(AlarmSchedule? next)
        {
            if (next == null) { if (File.Exists(schedulePath)) File.Delete(schedulePath); return; }
            var temporary = schedulePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(schedulePath)!);
                File.WriteAllLines(temporary, Array.ConvertAll(next.Punches, date => date.ToString("O", CultureInfo.InvariantCulture)));
                File.Move(temporary, schedulePath, overwrite: true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        void ActivateSchedule(AlarmSchedule next)
        {
            input.Text = next.FormattedPunches();
            pending.Clear();
            schedule = next;
            SetFeedback("Jornada salva. Os alarmes ficam ativos na bandeja.", false, Theme.Accent);
            alarmTimer.Start();
            Tick();
            CheckAlarms();
        }

        async Task LoadSchedule(bool? useSecondColumn = null)
        {
            if (alert != null || savingSchedule) return;
            firstColumn.Visible = secondColumn.Visible = false;
            if (string.IsNullOrWhiteSpace(input.Text))
            {
                SetFeedback(Guide, false, Theme.Muted);
                return;
            }
            try
            {
                var candidate = AlarmSchedule.Parse(input.Text, AlarmNow, useSecondColumn);
                if (await SaveSchedule(candidate)) ActivateSchedule(candidate);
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
            var current = schedule;
            if (current == null || RequiresSync || savingSchedule) return;
            var now = AlarmNow;
            foreach (var alarm in current.TakeDue(now, reportExpired: true)) pending.Enqueue(alarm);
            if (alert != null) return;
            int missed = 0;
            while (pending.TryDequeue(out var alarm))
            {
                if (now < current.Punches[alarm.Index]) { ShowAlarm(alarm, current); break; }
                missed++;
            }
            if (missed > 0)
                SetFeedback(missed == 1 ? "Um aviso venceu enquanto o app estava indisponível." :
                    missed + " avisos venceram enquanto o app estava indisponível.", true);
            if (current.NextEvent() == null && pending.Count == 0) alarmTimer.Stop();
        }

        void Tick()
        {
            if (syncTimer.Elapsed >= nextSync) SyncClock();
            DateTime now = AlarmNow;
            bool outOfSync = NtpClock.WindowsClockDiffers(UtcReference);
            RequiresSync = outOfSync;
            if (!outOfSync && schedule != null && !alarmTimer.Enabled && schedule.NextEvent() != null)
                alarmTimer.Start();
            bool render = Visible && FindForm()?.WindowState != FormWindowState.Minimized;
            if (render)
            {
                bool highlightNext = true;
                for (int i = 0; i < punches.Length; i++)
                {
                    bool elapsed = schedule != null && now >= schedule.Punches[i];
                    punches[i].Text = schedule == null ? "—" : schedule.Punches[i].ToString("HH:mm");
                    punches[i].ForeColor = elapsed ? Theme.Accent : Theme.Text;
                    bool upcoming = schedule != null && !elapsed && highlightNext;
                    milestones[i].Text = elapsed ? "◆" : "●";
                    milestones[i].ForeColor = elapsed ? Theme.Accent : upcoming ? Theme.Text : Theme.Border;
                    if (upcoming) highlightNext = false;
                }
                currentTime.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                currentDate.Text = "Horário de Brasília (" + (networkClock == null ? "relógio do PC" : "NTP") + ") · " +
                    now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                clockWarning.Visible = outOfSync;
                feedback.Visible = !outOfSync;
            }
            AlarmSchedule.AlarmEvent? next = schedule == null ? (AlarmSchedule.AlarmEvent?)null : schedule.NextEvent();
            float progress = alert == null ? 0f : 1f;
            if (render && !outOfSync && alert == null && next.HasValue && schedule != null)
            {
                DateTime end = next.Value.Time;
                DateTime start = next.Value.Index == 0 ? end.AddMinutes(-5) : schedule.Punches[0];
                for (int i = 1; i < punches.Length; i++)
                {
                    DateTime previous = schedule.AlertTime(i);
                    if (previous < end && previous > start) start = previous;
                }
                progress = (float)Math.Max(0, Math.Min(1, (now - start).TotalSeconds /
                    Math.Max(1, (end - start).TotalSeconds)));
            }
            if (render && progress != ringProgress)
            {
                ringProgress = progress;
                clock.Parent?.Invalidate();
            }
            string remaining = outOfSync || !next.HasValue ? "--:--:--" :
                TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((next.Value.Time - now).TotalSeconds))).ToString(@"hh\:mm\:ss");
            string captionText = alert != null ? "Alarme tocando" : outOfSync ? "Sincronização obrigatória" :
                schedule == null ? "Próximo aviso" : !next.HasValue ? "Avisos concluídos" :
                "Próximo aviso às " + next.Value.Time.ToString(next.Value.Reminder ? "HH:mm:ss" : "HH:mm");
            if (render)
            {
                clock.Text = alert == null ? remaining : "00:00:00";
                caption.Text = captionText;
            }
            string countdown = alert != null || outOfSync ? captionText :
                "Próximo alarme · " + (!next.HasValue ? "—" : remaining);
            if (countdown != lastCountdown)
            {
                lastCountdown = countdown;
                CountdownChanged?.Invoke(countdown);
            }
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
            var host = FindForm();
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

        public async void SyncWindows(Button syncWindows)
        {
            if (NtpClock.WillChangeWindowsZone && !Dialogs.Notice(FindForm(), "Alterar o fuso do Windows",
                "A sincronização também ajustará o fuso do Windows para o horário de Brasília.", "Sincronizar"))
                return;
            syncWindows.Enabled = false;
            try
            {
                int result = await Task.Run(() => NtpClock.SyncWindowsAsAdministrator());
                if (IsDisposed) return;
                if (result != 0)
                    Dialogs.Notice(FindForm(), "Sincronizar hora", result == 2 ? "O servidor de horário não respondeu." :
                        "O Windows não conseguiu ajustar o relógio.");
                Tick();
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                if (!IsDisposed && error.NativeErrorCode != 1223)
                    Dialogs.Notice(FindForm(), "Sincronizar hora", error.Message);
            }
            catch (Exception error)
            {
                if (!IsDisposed) Dialogs.Notice(FindForm(), "Sincronizar hora", error.Message);
            }
            finally { if (!IsDisposed) syncWindows.Enabled = true; }
        }

        static readonly string[] BreakNames = { "Pausa 1", "Lanche", "Pausa 2" };

        static string AlarmTitle(int index, bool reminder)
        {
            if (reminder) return "BATER O PONTO NO WORKSPACE";
            if (index == 0) return "Bater o ponto 5 minutos antes";
            if (index == 7) return "Saída final";
            return BreakNames[(index - 1) / 2] + (index % 2 == 0 ? " · Fim / retorno" : " · Início");
        }

        void ShowAlarm(AlarmSchedule.AlarmEvent alarm, AlarmSchedule current)
        {
            if (AlarmRaised != null) AlarmRaised();
            int index = alarm.Index;
            input.ReadOnly = true;
            clear.Enabled = false;
            string action = AlarmTitle(index, alarm.Reminder);
            alert = new Form { Text = "DarkMacro · Alarme", ClientSize = new Size(360, 150),
                FormBorderStyle = FormBorderStyle.FixedToolWindow, StartPosition = FormStartPosition.CenterScreen,
                BackColor = Theme.Canvas, TopMost = true, ControlBox = false, Font = Font };
            Theme.Label(alert, action, 20, 12, 320, 40, size: alarm.Reminder ? 13 : 15, bold: true);
            Theme.Label(alert, "Batida às " + current.Punches[index].ToString("HH:mm") +
                (alarm.Reminder ? " · faltam 15s" : ""), 20, 53, 320, 30, Theme.Accent, 12);
            var window = alert;
            window.AcceptButton = Theme.Button(window, alarm.Reminder ? "Okay" : "Dei standby",
                200, 98, 140, 34, window.Close, true);
            window.FormClosed += delegate {
                if (sound != null) player.Stop();
                alert = null;
                input.ReadOnly = false;
                clear.Enabled = true;
            };
            Native.StyleTitleBar(window);
            window.Show(FindForm());
            window.Activate();
            Native.Flash(FindForm()?.Handle ?? window.Handle);
            AlarmNotification?.Invoke(action, "Batida às " + current.Punches[index].ToString("HH:mm"));
            if (sound != null) player.PlayLooping();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                SystemEvents.PowerModeChanged -= ResumeClock;
                SystemEvents.TimeChanged -= TimeChanged;
                timer.Dispose();
                alarmTimer.Dispose();
                if (alert != null) alert.Close();
                player.Dispose();
                sound?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
