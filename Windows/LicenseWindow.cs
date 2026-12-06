using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class LicenseWindow : Form
    {
        public License ActiveLicense { get; private set; }

        public LicenseWindow(DeviceLicense device, string message, Action<string> save)
        {
            Text = "DarkMacro · Ativação";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize = new Size(464, 423);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = Theme.Font(9);
            BackColor = Theme.Canvas;
            ForeColor = Theme.Text;
            Theme.Label(this, "Ative o DarkMacro", 24, 18, 416, 38, size: 20, bold: true);
            Theme.Label(this, "Envie a solicitação ao emissor e cole a licença recebida.", 24, 62, 416, 24, Theme.Muted);
            var request = Theme.Edit(this, "Solicitação deste computador", 24, 98, 416, 43);
            request.Text = device.Request;
            request.ReadOnly = true;
            Theme.Button(this, "Copiar solicitação", 24, 150, 171, 32, () => Clipboard.SetText(device.Request));
            var card = Theme.Add(this, new Card(), 24, 198, 416, 194);
            Theme.Label(card, "Código de licença", 16, 10, 384, 24, bold: true);
            var code = Theme.Edit(card, "Código de licença", 16, 37, 384, 56, true);
            code.MaxLength = 4096;
            var feedback = Theme.Label(card, message, 16, 99, 384, 41, Theme.Error);
            AcceptButton = Theme.Button(card, "Ativar licença", 16, 143, 384, 36, () => {
                try
                {
                    string token = code.Text.Trim();
                    var license = device.Activate(token, DateTime.UtcNow);
                    save(token);
                    ActiveLicense = license;
                    DialogResult = DialogResult.OK;
                }
                catch (FormatException error) { feedback.Text = error.Message; }
                catch (IOException) { feedback.Text = "Não foi possível salvar a licença neste perfil do Windows."; }
                catch (UnauthorizedAccessException) { feedback.Text = "O Windows bloqueou a gravação da licença."; }
            }, true);
            Shown += delegate { Native.DarkTitle(Handle); code.Focus(); };
        }
    }
}
