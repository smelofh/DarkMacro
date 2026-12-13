using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class Theme
    {
        public static readonly Color Canvas = Color.FromArgb(15, 17, 23), Sidebar = Color.FromArgb(10, 12, 17),
            Card = Color.FromArgb(23, 26, 35), Field = Color.FromArgb(16, 19, 26),
            Border = Color.FromArgb(39, 44, 57), Text = Color.FromArgb(237, 239, 245),
            Muted = Color.FromArgb(169, 181, 199), Ink = Color.FromArgb(16, 38, 30),
            Selected = Color.FromArgb(39, 34, 70), Badge = Color.FromArgb(34, 39, 54),
            Accent = Color.FromArgb(145, 132, 255), Error = Color.FromArgb(255, 173, 181);
        public static readonly Color TextSelection = Color.FromArgb(52, 56, 111);

        public static class Radius
        {
            public const int Control = 8;
            public const int Card = 8;
            public const int Pill = 999;
        }

        public static class Space
        {
            public const int XS = 4;
            public const int S = 8;
            public const int M = 12;
            public const int L = 16;
            public const int XL = 24;
        }

        // grade Ãºnica de conteÃºdo: TODAS as telas usam estas medidas â€”
        // primeiro pixel do tÃ­tulo/subtÃ­tulo/cartÃµes/rodapÃ© no mesmo X
        // e mesma borda direita (ContentLeft + ContentWidth)
        public const int SidebarWidth = 200;
        public const int ContentLeft = 224;
        public const int ContentTop = 88;
        public const int ContentWidth = 752;
        public const int ContentHeight = 512;
        // amarelo dos atalhos informativos (rodapÃ© do Registro Sales)
        public static readonly Color Shortcut = Color.FromArgb(255, 205, 80);

        static readonly Dictionary<(string Family, float Size, bool Bold), Font> Fonts = new();
        static Font CachedFont(string family, float size, bool bold)
        {
            var key = (family, size, bold);
            if (!Fonts.TryGetValue(key, out var font))
                Fonts[key] = font = new Font(family, size, bold ? FontStyle.Bold : FontStyle.Regular);
            return font;
        }
        public static Font Font(float size, bool bold = false) => CachedFont("Segoe UI", size, bold);
        public static Font EmojiFont(float size, bool bold = false) => CachedFont("Segoe UI Emoji", size, bold);
        public static bool ContainsEmoji(string text)
        {
            if (text == null) return false;
            foreach (char c in text) if (c >= 0xD800 && c <= 0xDBFF) return true;
            return false;
        }
        public static T Add<T>(Control parent, T control, int x, int y, int w, int h) where T : Control
        {
            control.Bounds = new Rectangle(x, y, w, h);
            parent.Controls.Add(control);
            return control;
        }
        /// <summary>Label sem o recuo interno do WinForms (~3px): o primeiro
        /// pixel do texto fica exatamente no X do Bounds (TextFormatFlags.
        /// NoPadding), para alinhar com cartÃµes/botÃµes na grade de 8px.</summary>
        public static Label Label(Control parent, string text, int x, int y, int w, int h, Color? color = null, float size = 9, bool bold = false)
        {
            return Add(parent, new FlatLabel { Text = text, ForeColor = color ?? Text, BackColor = Color.Transparent,
                Font = Font(size, bold), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false }, x, y, w, h);
        }
        public static Button Button(Control parent, string text, int x, int y, int w, int h, Action action, bool primary = false)
        {
            var button = Add(parent, new ThemeButton(primary) { Text = text }, x, y, w, h);
            button.Click += delegate { action(); };
            return button;
        }
        public static ColorMessageEditor Edit(Control parent, string label, int x, int y, int w, int h, int maxLength = 0)
        {
            var frame = Add(parent, new EditFrame(), x, y, w, h);
            var text = ColorMessageEditor.Create(label, singleLine: true, maxLength);
            text.Enter += delegate { frame.Invalidate(); };
            text.Leave += delegate { frame.Invalidate(); };
            frame.Controls.Add(text);
            text.Dock = DockStyle.Fill;
            frame.Padding = new Padding(11, Math.Max(4, (h - Font(9).Height) / 2), 8, 3);
            return text;
        }
        public static void Rounded(Graphics g, Rectangle r, int radius, Color fill, Color border)
        {
            if (r.Width < 2 || r.Height < 2) return;
            int d = Math.Min(radius * 2, Math.Min(r.Width - 1, r.Height - 1));
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right-d-1, r.Y, d, d, 270, 90);
                path.AddArc(r.Right-d-1, r.Bottom-d-1, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom-d-1, d, d, 90, 90);
                path.CloseFigure();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (fill != border) using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>Label que desenha o texto com TextFormatFlags.NoPadding â€”
    /// compensa o recuo interno do WinForms para o 1Âº pixel do texto bater
    /// com o X do controle. O fundo continua sendo pintado pelo pipeline
    /// normal ( transparente mostra a superfÃ­cie do pai ).</summary>
    internal class FlatLabel : Label
    {
        public FlatLabel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var f = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            f |= TextAlign switch
            {
                ContentAlignment.TopLeft => TextFormatFlags.Top | TextFormatFlags.Left,
                ContentAlignment.TopCenter => TextFormatFlags.Top | TextFormatFlags.HorizontalCenter,
                ContentAlignment.TopRight => TextFormatFlags.Top | TextFormatFlags.Right,
                ContentAlignment.MiddleLeft => TextFormatFlags.VerticalCenter | TextFormatFlags.Left,
                ContentAlignment.MiddleCenter => TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
                ContentAlignment.MiddleRight => TextFormatFlags.VerticalCenter | TextFormatFlags.Right,
                ContentAlignment.BottomLeft => TextFormatFlags.Bottom | TextFormatFlags.Left,
                ContentAlignment.BottomCenter => TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter,
                _ => TextFormatFlags.Bottom | TextFormatFlags.Right,
            };
            if (AutoEllipsis) f |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, f);
        }
    }

    /// <summary>LinkLabel que Ã© sÃ³ texto clicÃ¡vel: nunca recebe foco nem
    /// fica selecionÃ¡vel, entÃ£o nÃ£o mostra o retÃ¢ngulo pontilhado de foco.
    /// O clique continua disparando LinkClicked normalmente.</summary>
    internal sealed class FlatLinkLabel : LinkLabel
    {
        public FlatLinkLabel()
        {
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }
    }

    /// <summary>Marca "DarkMacro" do menu lateral: "Dark" branco + "Macro"
    /// roxo em Segoe UI Semibold 18pt como uma palavra só, com a versão em
    /// 8pt cinza 2px abaixo, tudo no X da borda dos botões. A versão fica
    /// ancorada na base do controle para manter 24px até o primeiro botão.</summary>
    internal sealed class BrandMark : Control
    {
        readonly string version;
        static Font? nameFont;
        // Segoe UI Semibold de verdade; cai para Bold se a família não existir
        static Font NameFont => nameFont ??= CreateNameFont();
        static Font CreateNameFont()
        {
            try { return new Font(new FontFamily("Segoe UI Semibold"), 18f, FontStyle.Regular); }
            catch { return new Font("Segoe UI", 18f, FontStyle.Bold); }
        }

        public BrandMark(string version)
        {
            this.version = version;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Sidebar);
            // "DarkMacro" como UMA palavra, sem espaço: "Dark" branco colado
            // em "Macro" roxo — ambos com métricas NoPadding no X dos botões
            const TextFormatFlags tight = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            var nameFont = NameFont;
            var verFont = Theme.Font(8);
            var darkSz = TextRenderer.MeasureText(g, "Dark", nameFont, Size.Empty, tight);
            var verSz = TextRenderer.MeasureText(g, version, verFont, Size.Empty, tight);
            // versão ancorada na base: 2px abaixo do nome e 24px até o 1º botão
            int verY = Height - verSz.Height;
            int nameY = verY - 2 - darkSz.Height;
            TextRenderer.DrawText(g, "Dark", nameFont, new Point(0, nameY), Theme.Text, tight);
            TextRenderer.DrawText(g, "Macro", nameFont,
                new Point(darkSz.Width, nameY), Theme.Accent, tight);
            TextRenderer.DrawText(g, version, verFont, new Point(0, verY), Theme.Muted, tight);
        }
    }

    internal sealed class EditFrame : Panel
    {
        readonly bool highlightFocus;
        public EditFrame(bool highlightFocus = true)
        {
            this.highlightFocus = highlightFocus;
            BackColor = Theme.Field;
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(EffectiveBackColor());
            Theme.Rounded(e.Graphics, ClientRectangle, 8, Theme.Field,
                highlightFocus && ContainsFocus ? Theme.Accent : Theme.Border);
            base.OnPaint(e);
        }

        /// <summary>Primeira cor de fundo opaca subindo a Ã¡rvore â€” painÃ©is com
        /// BackColor=Transparent (ex.: grid do editor) faziam Clear(Transparent)
        /// pintar cantos pretos em volta do retÃ¢ngulo arredondado.</summary>
        Color EffectiveBackColor()
        {
            for (Control? c = Parent; c != null; c = c.Parent)
                if (c.BackColor.A == 255) return c.BackColor;
            return Theme.Canvas;
        }
    }

    internal class ThemeButton : Button
    {
        protected readonly bool primary;
        protected bool hovered, selected;
        public void MarkSelected(bool value)
        {
            selected = value;
            AccessibleDescription = value ? "SeÃ§Ã£o atual" : "";
            Invalidate();
        }
        public ThemeButton(bool primary)
        {
            this.primary = primary;
            ForeColor = Theme.Text;
            FlatStyle = FlatStyle.Flat;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }
        // anel de foco sÃ³ para navegaÃ§Ã£o por TECLADO: clique de mouse tambÃ©m
        // dÃ¡ foco ao botÃ£o no WinForms e a borda roxa ficava "grudada"
        protected bool keyboardFocus;
        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            keyboardFocus = Control.MouseButtons == MouseButtons.None;
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            keyboardFocus = false;
            Invalidate();
        }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); keyboardFocus = false; Invalidate(); }
        /// <summary>Apaga o anel de foco sem tirar o foco do controle â€” usado
        /// quando a tela troca programaticamente e o foco "fica preso".</summary>
        public void ClearFocusRing() { keyboardFocus = false; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var back = Parent?.BackColor ?? Theme.Canvas;
            var fill = !Enabled ? back : primary && hovered ? Color.FromArgb(180, 168, 255) :
                primary || selected && back != Theme.Sidebar ? Theme.Accent :
                hovered || selected ? Theme.Selected : back == Theme.Sidebar ? Theme.Card : back;
            e.Graphics.Clear(back);
            Theme.Rounded(e.Graphics, ClientRectangle, 8, fill,
                !Enabled ? Theme.Border : Focused && keyboardFocus ? Theme.Accent : primary ? fill : Theme.Border);
            if (selected && back == Theme.Sidebar)
                Theme.Rounded(e.Graphics, new Rectangle(3, Height / 4, 3, Height / 2), 1, Theme.Accent, Theme.Accent);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(2, 0, Width - 4, Height),
                Enabled ? primary || selected && back != Theme.Sidebar ? Theme.Ink : ForeColor == Color.Empty ? Theme.Text : ForeColor : Theme.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed class RingFace : Panel
    {
        static readonly Pen TrackPen = new Pen(Theme.Badge, 8);
        static readonly Pen ProgressPen = new Pen(Theme.Accent, 8)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        float progress;

        public RingFace()
        {
            BackColor = Theme.Card;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public float Progress
        {
            get => progress;
            set
            {
                float next = Math.Clamp(value, 0f, 1f);
                if (next == progress) return;
                progress = next;
                Invalidate(ClientRectangle, false);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                var track = Rectangle.Inflate(ClientRectangle, -10, -10);
                if (track.Width < 12 || track.Height < 12) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawEllipse(TrackPen, track);
                float sweep = progress * 360f;
                if (progress > 0f && !float.IsNaN(sweep) && !float.IsInfinity(sweep) && sweep < 360f)
                    e.Graphics.DrawArc(ProgressPen, track, -90f, sweep);
                else if (progress >= 1f)
                    e.Graphics.DrawEllipse(ProgressPen, track);
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "darkmacro-ring.log"), $"{DateTime.Now:O} {ex}{Environment.NewLine}"); } catch { }
            }
        }
    }

    /// <summary>BotÃ£o de navegaÃ§Ã£o lateral: mesma pintura do ThemeButton,
    /// com um Ã­cone vetorial simples Ã  esquerda e o texto recuado.
    /// icon: 0=Macros 1=Alarmes 2=Notas 3=Registro 4=Config.</summary>
    internal class NavButton : ThemeButton
    {
        readonly int icon;

        public NavButton(int icon) : base(false) { this.icon = icon; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var back = Parent?.BackColor ?? Theme.Canvas;
            var fill = !Enabled ? back : primary && hovered ? Color.FromArgb(180, 168, 255) :
                primary || selected && back != Theme.Sidebar ? Theme.Accent :
                hovered || selected ? Theme.Selected : back == Theme.Sidebar ? Theme.Card : back;
            e.Graphics.Clear(back);
            Theme.Rounded(e.Graphics, ClientRectangle, 8, fill,
                !Enabled ? Theme.Border : Focused && keyboardFocus ? Theme.Accent : primary ? fill : Theme.Border);
            if (selected && back == Theme.Sidebar)
                Theme.Rounded(e.Graphics, new Rectangle(3, Height / 4, 3, Height / 2), 1, Theme.Accent, Theme.Accent);
            // Ã­cone na zona de 20px Ã  esquerda
            int d = LogicalToDeviceUnits(20);
            var zona = new Rectangle(LogicalToDeviceUnits(10), (Height - d) / 2, d, d);
            DrawIcon(e.Graphics, zona, selected || hovered ? Theme.Accent : Theme.Muted);
            var textBounds = new Rectangle(zona.Right + LogicalToDeviceUnits(10), 0,
                Width - zona.Right - LogicalToDeviceUnits(12), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds,
                Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }

        // desenha num grid de 20Ã—20 unidades e escala para a zona
        void DrawIcon(Graphics g, Rectangle zona, Color cor)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float s = zona.Width / 20f;
            int ox = zona.X, oy = zona.Y;
            PointF P(float x, float y) => new(ox + x * s, oy + y * s);
            RectangleF R(float x, float y, float w, float h) =>
                new(ox + x * s, oy + y * s, w * s, h * s);
            float esp = 1.6f / s; // espessura em unidades do grid
            using var pen = new Pen(cor, esp)
            { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            switch (icon)
            {
                case 0: // Macros â€” trÃªs linhas (lista)
                    for (int i = 0; i < 3; i++) g.DrawLine(pen, P(4, 5 + i * 5), P(16, 5 + i * 5));
                    break;
                case 1: // Alarmes â€” relÃ³gio com ponteiros
                    g.DrawEllipse(pen, R(4, 4, 12, 12));
                    g.DrawLine(pen, P(10, 10), P(10, 6.5f));
                    g.DrawLine(pen, P(10, 10), P(13, 11.5f));
                    break;
                case 2: // Notas â€” pÃ¡gina com linhas
                    g.DrawRectangle(pen, R(5, 3.5f, 10, 13));
                    g.DrawLine(pen, P(7.5f, 8), P(12.5f, 8));
                    g.DrawLine(pen, P(7.5f, 11), P(12.5f, 11));
                    break;
                case 3: // Registro â€” prancheta com traÃ§o
                    g.DrawRectangle(pen, R(5, 3.5f, 10, 13));
                    g.DrawLine(pen, P(7.5f, 8), P(12.5f, 8));
                    g.DrawLine(pen, P(7.5f, 12), P(12.5f, 12));
                    break;
                default: // Config â€” trÃªs controles deslizantes
                    for (int i = 0; i < 3; i++)
                    {
                        float y = 6 + i * 4;
                        g.DrawLine(pen, P(4, y), P(16, y));
                        g.FillEllipse(new SolidBrush(cor), R(8 + i * 3, y - 1.4f, 2.8f, 2.8f));
                    }
                    break;
            }
        }
    }

    internal class Card : Panel
    {
        public Card() { BackColor = Theme.Card; DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Theme.Canvas);
            Theme.Rounded(e.Graphics, ClientRectangle, Theme.Radius.Card, Theme.Card, Theme.Border);
            base.OnPaint(e);
        }
    }

    internal sealed class ShortcutList : ListBox
    {
        public ShortcutList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 52; BackColor = Theme.Card;
            BorderStyle = BorderStyle.None; IntegralHeight = false; AccessibleName = "Minhas macros";
            FormattingEnabled = true;
            Format += (_, args) => { if (args.ListItem is Shortcut item) args.Value = item.Name + " â€” " + item.Caption; };
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowTheme(Handle, "DarkMode_Explorer", null);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            using (var brush = new SolidBrush(Theme.Card)) e.Graphics.FillRectangle(brush, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var item = (Shortcut)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var row = Rectangle.Inflate(e.Bounds, -2, -3);
            if (selected) Theme.Rounded(e.Graphics, row, 8, Theme.Selected, Theme.Accent);
            var badge = item.Caption.Replace(" + ", "+");
            int width = Math.Max(35, TextRenderer.MeasureText(badge, Font).Width + 9);
            var key = new Rectangle(row.X + 10, row.Y + (row.Height - 24) / 2, width, 24);
            Theme.Rounded(e.Graphics, key, 6, selected ? Theme.Accent : Theme.Field, Theme.Border);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics, badge, Font, key, selected ? Theme.Ink : Theme.Muted, flags | TextFormatFlags.HorizontalCenter);
            int textLeft = key.Right + 9;
            int textWidth = Math.Max(1, row.Right - textLeft - 7);
            int half = row.Height / 2;
            flags |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, item.Name, Theme.Font(9, true),
                new Rectangle(textLeft, row.Y + 2, textWidth, half), Theme.Text, flags);
            string summary = item.IsDestination ? "SeleÃ§Ã£o â†’ " + item.Title :
                (item.Body ?? "").Replace("\r", "").Replace('\n', ' ');
            var summaryFont = Theme.ContainsEmoji(summary) ? Theme.EmojiFont(8) : Theme.Font(8);
            TextRenderer.DrawText(e.Graphics, summary, summaryFont,
                new Rectangle(textLeft, row.Y + half, textWidth, half - 2), Theme.Muted, flags);
        }
    }
}
