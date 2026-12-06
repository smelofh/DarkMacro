using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class AlarmPanel : Panel
    {
        readonly Label feedback;
        readonly Label[] punches = new Label[8];
        readonly Label[] milestones = new Label[8];
        readonly Label clock, caption;
        readonly Label currentTime, currentDate, clockWarning;
        readonly Button clear;
        NtpClock networkClock;
        readonly System.Diagnostics.Stopwatch syncTimer = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan nextSync;
        DateTime UtcReference { get { return networkClock == null ? DateTime.UtcNow : networkClock.UtcTime; } }
        internal DateTime AlarmNow { get { return NtpClock.BrasiliaTime(UtcReference); } }
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 500 };
        AlarmSchedule schedule;
        bool updatingInput;
        Form alert;
        readonly Queue<AlarmSchedule.AlarmEvent> pending = new Queue<AlarmSchedule.AlarmEvent>();
        readonly Stream sound = typeof(AlarmPanel).Assembly.GetManifestResourceStream("AlarmClock.wav");
        readonly SoundPlayer player;
        readonly TextBox input;
        float ringProgress;
        public event Action AlarmRaised;
        public event Action<string> CountdownChanged;
        public bool RequiresSync { get; private set; }
        const string Guide = "Cole os horários da folha de ponto; o DarkMacro limpa e deixa só as 8 batidas.";

        public AlarmPanel()
        {
            player = new SoundPlayer(sound);
            DoubleBuffered = true;
            BackColor = Theme.Canvas;
            var form = Theme.Add(this, new Card(), 0, 0, 752, 118);
            feedback = Theme.Label(form, Guide, 20, 9, 475, 29, Theme.Muted);
            input = Theme.Edit(form, "Horários do Workspace", 20, 47, 611, 40, false, true);
            clear = Theme.Button(form, "Limpar", 642, 49, 90, 36, input.Clear);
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
            timeline.Paint += delegate(object sender, PaintEventArgs e) {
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
            ring.Paint += delegate(object sender, PaintEventArgs e) {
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

            input.TextChanged += delegate { if (!updatingInput) LoadSchedule(); };

            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        void LoadSchedule()
        {
                pending.Clear();
                schedule = null;
                feedback.Text = Guide;
                feedback.ForeColor = Theme.Muted;
                if (!string.IsNullOrWhiteSpace(input.Text))
                {
                    try {
                        schedule = AlarmSchedule.Parse(input.Text, AlarmNow);
                        updatingInput = true;
                        input.Text = string.Join(" ", schedule.Punches.Select(p => p.ToString("HH:mm", CultureInfo.InvariantCulture)));
                        updatingInput = false;
                        feedback.Text = "Alarmes ativos enquanto o DarkMacro estiver aberto.";
                        feedback.ForeColor = Theme.Accent;
                    }
                    catch (FormatException error) { feedback.Text = error.Message; feedback.ForeColor = Theme.Error; }
                }
                Tick();
        }

        void Tick()
        {
            if (syncTimer.Elapsed >= nextSync) SyncClock();
            DateTime now = AlarmNow;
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
            bool outOfSync = NtpClock.WindowsClockDiffers(UtcReference);
            RequiresSync = outOfSync;
            clockWarning.Visible = outOfSync;
            feedback.Visible = !outOfSync;
            if (!outOfSync && schedule != null)
                foreach (var alarm in schedule.TakeDue(now)) pending.Enqueue(alarm);
            if (!outOfSync && alert == null)
            {
                while (pending.Count > 0)
                {
                    var alarm = pending.Dequeue();
                    if (schedule != null && now < schedule.Punches[alarm.Index]) { ShowAlarm(alarm); break; }
                }
            }
            AlarmSchedule.AlarmEvent? next = schedule == null ? (AlarmSchedule.AlarmEvent?)null : schedule.NextEvent();
            float progress = alert == null ? 0f : 1f;
            if (!outOfSync && alert == null && next.HasValue)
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
            if (progress != ringProgress)
            {
                ringProgress = progress;
                clock.Parent.Invalidate();
            }
            clock.Text = outOfSync || !next.HasValue ? "--:--:--" :
                TimeSpan.FromSeconds(Math.Ceiling((next.Value.Time - now).TotalSeconds)).ToString(@"hh\:mm\:ss");
            caption.Text = schedule == null ? "Próximo aviso" : !next.HasValue ? "Avisos concluídos" :
                "Próximo aviso às " + next.Value.Time.ToString(next.Value.Reminder ? "HH:mm:ss" : "HH:mm");
            if (outOfSync) caption.Text = "Sincronização obrigatória";
            if (alert != null) { clock.Text = "00:00:00"; caption.Text = "Alarme tocando"; }
            if (CountdownChanged != null)
                CountdownChanged(alert != null || outOfSync ? caption.Text :
                    "Próximo alarme · " + (!next.HasValue ? "—" : clock.Text));
        }

        async void SyncClock()
        {
            nextSync = TimeSpan.MaxValue;
            NtpClock clock = null;
            try { clock = await Task.Run(() => NtpClock.Query()); }
            catch { }
            networkClock = clock;
            nextSync = syncTimer.Elapsed.Add(TimeSpan.FromMinutes(clock == null ? 2 : 30));
        }

        public async void SyncWindows(Button syncWindows)
        {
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

        void ShowAlarm(AlarmSchedule.AlarmEvent alarm)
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
            Theme.Label(alert, "Batida às " + schedule.Punches[index].ToString("HH:mm") +
                (alarm.Reminder ? " · faltam 15s" : ""), 20, 53, 320, 30, Theme.Accent, 12);
            var window = alert;
            Theme.Button(window, "Dei standby", 200, 98, 140, 34, window.Close, true);
            window.FormClosed += delegate {
                player.Stop();
                alert = null;
                input.ReadOnly = false;
                clear.Enabled = true;
            };
            DarkChrome.Attach(window, close: false);
            window.Show(FindForm());
            window.Activate();
            player.PlayLooping();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                timer.Dispose();
                if (alert != null) alert.Close();
                player.Dispose();
                sound.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
