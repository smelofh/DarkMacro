using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class AlarmPanel : Card
    {
        readonly Label feedback;
        readonly Label[] punches = new Label[8];
        readonly Label clock, caption;
        readonly Label currentTime, currentDate, clockWarning;
        readonly Button syncWindows;
        NtpClock networkClock;
        readonly System.Diagnostics.Stopwatch syncTimer = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan nextSync;
        DateTime UtcReference { get { return networkClock == null ? DateTime.UtcNow : networkClock.UtcTime; } }
        DateTime AlarmNow { get { return NtpClock.BrasiliaTime(UtcReference); } }
        readonly Timer timer = new Timer { Interval = 500 };
        AlarmSchedule schedule;
        Form alert;
        readonly Queue<int> pending = new Queue<int>();
        readonly Stream sound = typeof(AlarmPanel).Assembly.GetManifestResourceStream("AlarmClock.wav");
        readonly SoundPlayer player;
        readonly TextBox input;
        public event Action AlarmRaised;
        const string Guide = "Cole as 8 batidas em ordem ou a entrada e as 4 saídas. Use horários como 08:30.";

        public AlarmPanel()
        {
            player = new SoundPlayer(sound);
            Theme.Label(this, "Alarme", 24, 14, 200, 36, size: 17, bold: true);
            currentTime = Theme.Label(this, "", 731, 13, 135, 31, Theme.Mint, 17, true);
            currentDate = Theme.Label(this, "", 731, 45, 135, 22, Theme.Muted);
            currentTime.TextAlign = currentDate.TextAlign = ContentAlignment.MiddleRight;
            syncWindows = Theme.Button(this, "Sincronizar hora", 570, 16, 131, 28, SyncWindows);
            clockWarning = Theme.Label(this, "Hora do computador com o servidor dessincronizada",
                390, 48, 313, 21, Theme.Error, 8);
            clockWarning.TextAlign = ContentAlignment.MiddleRight;
            syncWindows.Visible = clockWarning.Visible = false;
            Theme.Label(this, "Horários do Workspace", 24, 55, 350, 23, bold: true);
            input = Theme.Edit(this, "Horários do Workspace", 24, 83, 842, 75, true);
            feedback = Theme.Label(this, Guide, 24, 160, 842, 30, Theme.Muted);
            Theme.Label(this, "Entrada / retorno", 154, 207, 140, 26, Theme.Muted);
            Theme.Label(this, "Saída", 339, 207, 100, 26, Theme.Muted);
            for (int row = 0; row < 4; row++)
            {
                int y = 240 + row * 40;
                Theme.Label(this, "Período " + (row + 1), 24, y, 115, 32, Theme.Muted);
                punches[2*row] = Theme.Label(this, "—", 154, y, 100, 32, size: 14, bold: true);
                Theme.Label(this, "—", 275, y, 40, 32, Theme.Muted);
                punches[2*row+1] = Theme.Label(this, "—", 339, y, 100, 32, size: 14, bold: true);
            }
            Theme.Label(this, "Saídas com aviso de 5 min · Retornos com aviso de 3 min", 24, 409, 500, 24, Theme.Muted);
            var ring = Theme.Add(this, new Panel { BackColor = Theme.Card }, 575, 193, 230, 230);
            ring.Paint += delegate(object sender, PaintEventArgs e) {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Theme.Mint, 2))
                    e.Graphics.DrawEllipse(pen, 4, 4, ring.Width - 9, ring.Height - 9);
            };
            clock = Theme.Label(ring, "--:--:--", 12, 88, 206, 46, size: 24, bold: true);
            caption = Theme.Label(ring, "Próxima pausa", 22, 135, 186, 26, Theme.Muted);
            clock.TextAlign = caption.TextAlign = ContentAlignment.MiddleCenter;

            input.TextChanged += delegate {
                pending.Clear();
                schedule = null;
                feedback.Text = Guide;
                feedback.ForeColor = Theme.Muted;
                if (!string.IsNullOrWhiteSpace(input.Text))
                {
                    try {
                        schedule = AlarmSchedule.Parse(input.Text, AlarmNow);
                        feedback.Text = "Alarmes ativos enquanto o DarkMacro estiver aberto.";
                        feedback.ForeColor = Theme.Mint;
                    }
                    catch (FormatException error) { feedback.Text = error.Message; feedback.ForeColor = Theme.Error; }
                }
                for (int i = 0; i < 8; i++)
                    punches[i].Text = schedule == null ? "—" : schedule.Punches[i].ToString("HH:mm");
                Tick();
            };
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        void Tick()
        {
            if ((Visible || schedule != null) && syncTimer.Elapsed >= nextSync) SyncClock();
            DateTime now = AlarmNow;
            currentTime.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            currentDate.Text = now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            bool outOfSync = NtpClock.WindowsClockDiffers(UtcReference);
            syncWindows.Visible = clockWarning.Visible = outOfSync;
            if (schedule != null)
                foreach (int index in schedule.TakeDue(now)) pending.Enqueue(index);
            if (alert == null && pending.Count > 0) ShowAlarm(pending.Dequeue());
            int next = schedule == null ? -1 : schedule.NextAlarm();
            clock.Text = next < 0 ? "--:--:--" :
                TimeSpan.FromSeconds(Math.Ceiling((schedule.AlertTime(next) - now).TotalSeconds)).ToString(@"hh\:mm\:ss");
            caption.Text = schedule == null ? "Próximo aviso" : next < 0 ? "Avisos concluídos" :
                "Próximo aviso às " + schedule.AlertTime(next).ToString("HH:mm");
            if (alert != null) { clock.Text = "00:00:00"; caption.Text = "Alarme tocando"; }
        }

        async void SyncClock()
        {
            nextSync = TimeSpan.MaxValue;
            networkClock = await Task.Run(() => NtpClock.Query());
            nextSync = syncTimer.Elapsed.Add(TimeSpan.FromMinutes(networkClock == null ? 2 : 30));
        }

        async void SyncWindows()
        {
            syncWindows.Enabled = false;
            try
            {
                int result = await Task.Run(() => NtpClock.SyncWindowsAsAdministrator());
                if (IsDisposed) return;
                if (result != 0)
                    MessageBox.Show(FindForm(), result == 2 ? "O servidor de horário não respondeu." :
                        "O Windows não conseguiu ajustar o relógio.", "Sincronizar hora");
                Tick();
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                if (!IsDisposed && error.NativeErrorCode != 1223)
                    MessageBox.Show(FindForm(), error.Message, "Sincronizar hora");
            }
            finally { if (!IsDisposed) syncWindows.Enabled = true; }
        }

        public void ReleaseScheduleFocus()
        {
            if (input.Focused) FindForm().ActiveControl = null;
        }

        public bool IsScheduleInput(Control control) { return control == input || control == input.Parent; }

        void ShowAlarm(int index)
        {
            if (AlarmRaised != null) AlarmRaised();
            input.ReadOnly = true;
            string action = index == 7 ? "Saída final" : index % 2 == 0 ?
                "Retorno da pausa " + index / 2 : "Saída para a pausa " + (index + 1) / 2;
            alert = new Form { Text = "DarkMacro · Alarme", ClientSize = new Size(360, 150),
                FormBorderStyle = FormBorderStyle.FixedToolWindow, StartPosition = FormStartPosition.CenterScreen,
                BackColor = Theme.Canvas, TopMost = true, ControlBox = false, Font = Font };
            Theme.Label(alert, action, 20, 12, 320, 40, size: 15, bold: true);
            Theme.Label(alert, "Batida às " + schedule.Punches[index].ToString("HH:mm"), 20, 53, 320, 30, Theme.Mint, 12);
            var window = alert;
            Theme.Button(window, "Dei standby", 200, 98, 140, 34, window.Close, true);
            window.FormClosed += delegate {
                player.Stop();
                alert = null;
                input.ReadOnly = false;
            };
            window.Show(FindForm());
            window.Activate();
            Native.DarkTitle(window.Handle);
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
