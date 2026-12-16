using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace PainelAtalhos;

internal static class Harness
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--watch-app") return WatchApp();
        if (args.Length > 0 && args[0] == "--alarm-alert") return AlarmAlert();
        if (args.Length == 2 && args[0] == "--testar-nome") return TestAttendantName(args[1]);
        if (args.Length == 2 && args[0] == "--testar-arraste") return TestNoteDrag(args[1]);
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "harness-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var store = new SettingsStore(dir, dir);
            store.SaveNote(new SavedNote(Guid.NewGuid().ToString("N"), "Primeira linha do título\nCorpo da nota aqui", DateTime.Now));

            var notes = new NotesPanel(store);
            var form = new Form { ClientSize = new Size(800, 600), StartPosition = FormStartPosition.Manual, Location = new Point(60, 60), TopMost = true };
            notes.Dock = DockStyle.Fill;
            form.Controls.Add(notes);
            form.Show();
            Application.DoEvents();
            bool loaded = notes.LoadNotes();
            Console.WriteLine($"LoadNotes={loaded}");

            var listField = typeof(NotesPanel).GetField("list", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var list = (ListBox)listField.GetValue(notes)!;
            Console.WriteLine($"Items={list.Items.Count} ItemHeight={list.ItemHeight} Client={list.ClientSize}");
            if (list.Items.Count == 0) return Fail("lista vazia");

            var note = list.Items[0]!;
            var row = list.GetItemRectangle(0);
            Console.WriteLine($"row={row}");

            var pencilBounds = typeof(NotesPanel).GetMethod("PencilBounds", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var pencil = (Rectangle)pencilBounds.Invoke(notes, [note, row])!;
            var inflated = Rectangle.Inflate(pencil, list.LogicalToDeviceUnits(4), list.LogicalToDeviceUnits(4));
            Console.WriteLine($"pencil={pencil} inflated={inflated}");
            if (!row.Contains(pencil.Location) && pencil.Right > row.Right) return Fail("lápis fora do item");

            // simula o clique: centro do lápis
            var click = new Point(pencil.X + pencil.Width / 2, pencil.Y + pencil.Height / 2);
            Console.WriteLine($"click em {click} -> IndexFromPoint={list.IndexFromPoint(click)}");
            if (list.IndexFromPoint(click) != 0) return Fail("IndexFromPoint não achou o item no lápis");

            var titleM = typeof(NotesPanel).GetMethod("TitleBounds", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var titleRect = (Rectangle)titleM.Invoke(notes, [note, row])!;
            var scan = new Rectangle(titleRect.Left + 4, titleRect.Top, Math.Min(160, titleRect.Width - 8), titleRect.Height);

            // captura o cartão ANTES de abrir a edição
            list.Invalidate();
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
            var capOrigin = list.PointToScreen(new Point(0, 0));
            var before = new System.Drawing.Bitmap(list.ClientSize.Width, Math.Min(list.ClientSize.Height, row.Bottom + 10));
            using (var g = System.Drawing.Graphics.FromImage(before))
                g.CopyFromScreen(capOrigin, Point.Empty, before.Size);
            before.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\before.png");
            int TextCenter(System.Drawing.Bitmap bmp, Rectangle area)
            {
                long sum = 0, count = 0;
                for (int y = area.Top; y < area.Bottom; y++)
                for (int x = area.Left; x < area.Right; x++)
                {
                    var p = bmp.GetPixel(x, y);
                    if (p.R > 140 && p.G > 140 && p.B > 140) { sum += y; count++; }
                }
                return count == 0 ? -1 : (int)(sum / count);
            }
            Console.WriteLine($"titulo rect={titleRect} scan={scan} centroTextoCartao={TextCenter(before, scan)}");

            // clique real via user32 no centro do lápis (com retry)
            var screen = list.PointToScreen(click);
            Console.WriteLine($"clique real em {screen}");
            for (int attempt = 0; attempt < 5; attempt++)
            {
                SetForegroundWindow(form.Handle);
                SetCursorPos(screen.X, screen.Y);
                Thread.Sleep(60);
                mouse_event(0x0002, 0, 0, 0, 0); // LEFTDOWN
                mouse_event(0x0004, 0, 0, 0, 0); // LEFTUP
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
                var f = (Control?)typeof(NotesPanel).GetField("titleEditFrame", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes);
                if (f is { Visible: true }) break;
                Console.WriteLine($"tentativa {attempt + 1} não abriu, tentando de novo");
            }

            var frameField0 = typeof(NotesPanel).GetField("titleEditFrame", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var frame0 = (Control?)frameField0.GetValue(notes);
            var noteField = typeof(NotesPanel).GetField("titleEditNote", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Console.WriteLine($"apos clique real: frameVisible={frame0?.Visible} editing={noteField.GetValue(notes) != null}");
            if (frame0 == null || !frame0.Visible) return Fail("clique real não abriu a edição");

            // captura a região do cartão com a edição aberta
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
            var cap = new System.Drawing.Bitmap(list.ClientSize.Width, Math.Min(list.ClientSize.Height, row.Bottom + 10));
            using (var g = System.Drawing.Graphics.FromImage(cap))
                g.CopyFromScreen(capOrigin, Point.Empty, cap.Size);
            cap.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\shot.png");
            Console.WriteLine($"shot salvo em {capOrigin} size={cap.Size}");
            Console.WriteLine($"centroTextoEdicao={TextCenter(cap, scan)}");

            var begin = typeof(NotesPanel).GetMethod("BeginTitleEdit", BindingFlags.NonPublic | BindingFlags.Instance)!;
            begin.Invoke(notes, [note]);
            Application.DoEvents();

            var frameField = typeof(NotesPanel).GetField("titleEditFrame", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var frame = (Control?)frameField.GetValue(notes);
            Console.WriteLine($"frame null={frame == null} visible={frame?.Visible} bounds={frame?.Bounds}");
            if (frame == null || !frame.Visible) return Fail("moldura de edição não apareceu");

            var boxField = typeof(NotesPanel).GetField("titleEditBox", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var box = (Control)boxField.GetValue(notes)!;
            Console.WriteLine($"box type={box.GetType().Name} text='{box.Text}' focused={box.Focused}");

            // Enter deve confirmar e fechar o editor
            SendKeys.SendWait("{ENTER}");
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
            var frameAfterEnter = (Control?)frameField.GetValue(notes);
            Console.WriteLine($"apos Enter: frameVisible={frameAfterEnter?.Visible}");
            if (frameAfterEnter is { Visible: true }) return Fail("Enter não confirmou a edição");

            // reabre para testar a persistência
            begin.Invoke(notes, [note]);
            Application.DoEvents();
            box = (Control)boxField.GetValue(notes)!;
            ((ColorMessageEditor)box).Text = "Título renomeado";
            var commit = typeof(NotesPanel).GetMethod("CommitTitleEdit", BindingFlags.NonPublic | BindingFlags.Instance)!;
            commit.Invoke(notes, null);
            Application.DoEvents();

            var saved = store.LoadNotes();
            Console.WriteLine($"saved title='{saved[0].Title}' text='{saved[0].Text.Split('\n')[0]}'");
            if (saved[0].Title != "Título renomeado") return Fail("título não foi persistido");
            if (saved[0].Text != "Primeira linha do título\nCorpo da nota aqui") return Fail("texto foi alterado");

            // ---- teste de flash branco: popup não pode abrir com fundo branco ----
            var popup = new PopupWindow("FlashTest", new Size(320, 200)) {
                StartPosition = FormStartPosition.Manual, Location = new Point(500, 350), TopMost = true
            };
            popup.Show();
            Application.DoEvents();
            var flashOrigin = popup.PointToScreen(Point.Empty);
            int whiteFrames = 0, samples = 0;
            var flashWatch = System.Diagnostics.Stopwatch.StartNew();
            while (flashWatch.ElapsedMilliseconds < 400)
            {
                Application.DoEvents();
                using var bmp = new System.Drawing.Bitmap(popup.Width, popup.Height);
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                    g.CopyFromScreen(flashOrigin, Point.Empty, bmp.Size);
                int white = 0, total = 0;
                for (int y = 4; y < bmp.Height - 4; y += 6)
                for (int x = 4; x < bmp.Width - 4; x += 6)
                {
                    var p = bmp.GetPixel(x, y); total++;
                    if (p.R > 200 && p.G > 200 && p.B > 200) white++;
                }
                samples++;
                if (white * 2 > total) whiteFrames++;
                Thread.Sleep(8);
            }
            popup.Close();
            Application.DoEvents();
            Console.WriteLine($"flashTest: whiteFrames={whiteFrames}/{samples}");
            if (whiteFrames > 0) return Fail("janela popup pisca em branco");

            // ---- teste visual: painel de alarmes não pode ter area branca/X vermelho no relogio ----
            var alarmForm = new Form { ClientSize = new Size(760, 540), StartPosition = FormStartPosition.Manual, Location = new Point(80, 80), TopMost = true };
            var alarmPanel = new AlarmPanel { Dock = DockStyle.Fill };
            alarmForm.Controls.Add(alarmPanel);
            alarmForm.Show();
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
            alarmPanel.RestoreSavedShift();
            for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(50); }
            var ringOrigin = alarmPanel.PointToScreen(new Point(66, 148));
            using (var shot = new System.Drawing.Bitmap(236, 236))
            {
                using (var g = System.Drawing.Graphics.FromImage(shot))
                    g.CopyFromScreen(ringOrigin, Point.Empty, shot.Size);
                shot.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\ring.png");
                int white = 0, red = 0, total = 0;
                int rMinX = 999, rMinY = 999, rMaxX = -1, rMaxY = -1;
                for (int y = 0; y < shot.Height; y += 2)
                for (int x = 0; x < shot.Width; x += 2)
                {
                    var p = shot.GetPixel(x, y); total++;
                    bool w = p.R > 200 && p.G > 200 && p.B > 200;
                    bool r = p.R > 150 && p.G < 110 && p.B < 110;
                    if (w) { white++; if (x < rMinX) rMinX = x; if (x > rMaxX) rMaxX = x; if (y < rMinY) rMinY = y; if (y > rMaxY) rMaxY = y; }
                    if (r) red++;
                }
                Console.WriteLine($"ringTest: white={white}/{total} red={red} whiteBBox=({rMinX},{rMinY})-({rMaxX},{rMaxY})");
            }
            // varredura do painel inteiro: areas brancas grandes e pixels avermelhados
            var panelOrigin = alarmPanel.PointToScreen(Point.Empty);
            using (var full = new System.Drawing.Bitmap(alarmPanel.Width, alarmPanel.Height))
            {
                using (var g = System.Drawing.Graphics.FromImage(full))
                    g.CopyFromScreen(panelOrigin, Point.Empty, full.Size);
                full.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\alarms.png");
                int fWhite = 0, fRed = 0, fPink = 0;
                var whiteCells = new bool[full.Width / 20 + 1, full.Height / 20 + 1];
                for (int y = 0; y < full.Height; y += 3)
                for (int x = 0; x < full.Width; x += 3)
                {
                    var p = full.GetPixel(x, y);
                    if (p.R > 200 && p.G > 200 && p.B > 200) { fWhite++; whiteCells[x / 20, y / 20] = true; }
                    if (p.R > 150 && p.G < 110 && p.B < 110) fRed++;
                    if (p.R > 200 && p.G > 120 && p.G < 200 && p.B > 120 && p.B < 210) fPink++;
                }
                int cells = 0;
                for (int cx = 0; cx < whiteCells.GetLength(0); cx++)
                for (int cy = 0; cy < whiteCells.GetLength(1); cy++)
                    if (whiteCells[cx, cy]) cells++;
                Console.WriteLine($"panelTest: whitePx={fWhite} whiteCells20px={cells} redPx={fRed} pinkPx={fPink} size={full.Width}x{full.Height}");
            }
            alarmForm.Close();
            Application.DoEvents();

            Console.WriteLine("HARNESS OK");
            form.Close();
            Application.DoEvents();

            // ---- teste de scroll com roda do mouse ----
            var dir2 = Path.Combine(Path.GetTempPath(), "harness2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir2);
            var store2 = new SettingsStore(dir2, dir2);
            for (int i = 0; i < 12; i++)
                store2.SaveNote(new SavedNote(Guid.NewGuid().ToString("N"), $"Nota {i}\ncorpo {i}", DateTime.Now.AddMinutes(-i)));
            var notes2 = new NotesPanel(store2);
            var form2 = new Form { ClientSize = new Size(800, 600), StartPosition = FormStartPosition.Manual, Location = new Point(100, 100), TopMost = true };
            notes2.Dock = DockStyle.Fill;
            form2.Controls.Add(notes2);
            form2.Show();
            Application.DoEvents();
            notes2.LoadNotes();
            var list2 = (ListBox)typeof(NotesPanel).GetField("list", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes2)!;
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
            Console.WriteLine($"SCROLL items={list2.Items.Count} topIndex={list2.TopIndex}");

            // diagnostico: posicao do thumb da scrollbar durante a rolagem
            var scrollBar = (Control)typeof(NotesPanel).GetField("listScroll", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes2)!;
            var sbOrigin = scrollBar.PointToScreen(Point.Empty);
            list2.TopIndex = 0;
            Application.DoEvents();
            int ThumbY()
            {
                using var b = new System.Drawing.Bitmap(scrollBar.Width, scrollBar.Height);
                using (var g = System.Drawing.Graphics.FromImage(b))
                    g.CopyFromScreen(sbOrigin, Point.Empty, b.Size);
                long sum = 0, count = 0;
                for (int y = 0; y < b.Height; y++)
                for (int x = 2; x < b.Width - 2; x++)
                {
                    var p = b.GetPixel(x, y);
                    if (p.R > 140 && p.G > 140 && p.B > 140) { sum += y; count++; }
                }
                return count == 0 ? -1 : (int)(sum / count);
            }
            Console.WriteLine($"scrollbar bounds={scrollBar.Bounds} topIndex={list2.TopIndex} thumbY={ThumbY()}");
            var over = list2.PointToScreen(new Point(300, 200));
            SetCursorPos(over.X, over.Y);
            Thread.Sleep(100);
            // rolagem continua como um usuario real girando a roda
            var listOrigin = list2.PointToScreen(Point.Empty);
            var region = new System.Drawing.Bitmap(200, 300);
            long FrameHash()
            {
                using (var g = System.Drawing.Graphics.FromImage(region))
                    g.CopyFromScreen(listOrigin, Point.Empty, region.Size);
                long h = 0;
                for (int y = 0; y < region.Height; y += 7)
                for (int x = 0; x < region.Width; x += 7)
                {
                    var p = region.GetPixel(x, y);
                    h = h * 31 + p.R + p.G + p.B;
                }
                return h;
            }
            // duas capturas consecutivas: mede ruido do CopyFromScreen
            var r1 = new System.Drawing.Bitmap(region.Width, region.Height);
            var r2 = new System.Drawing.Bitmap(region.Width, region.Height);
            using (var g = System.Drawing.Graphics.FromImage(r1)) g.CopyFromScreen(listOrigin, Point.Empty, r1.Size);
            Thread.Sleep(5);
            using (var g = System.Drawing.Graphics.FromImage(r2)) g.CopyFromScreen(listOrigin, Point.Empty, r2.Size);
            int diff = 0;
            for (int y = 0; y < region.Height; y += 3)
            for (int x = 0; x < region.Width; x += 3)
                if (r1.GetPixel(x, y) != r2.GetPixel(x, y)) diff++;
            Console.WriteLine($"pixels diferentes entre capturas consecutivas={diff}");

            int paintCount = 0;
            list2.Paint += (_, _) => paintCount++;
            var timerF = (System.Windows.Forms.Timer)typeof(NotesPanel).GetField("hoverTimer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes2)!;
            var animF = typeof(NotesPanel).GetField("animating", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes2)!;
            int drawItems = 0;
            list2.DrawItem += (_, _) => drawItems++;
            // amostras em repouso, sem eventos
            var idleHashes = new List<long>();
            for (int k = 0; k < 10; k++)
            {
                Application.DoEvents(); Thread.Sleep(30); idleHashes.Add(FrameHash());
                var c = animF!.GetType().GetProperty("Count")!.GetValue(animF);
                object? stuck = null;
                foreach (var n in (System.Collections.IEnumerable)animF) stuck = n;
                var hovF = typeof(NotesPanel).GetField("hovered", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes2);
                float? sh = stuck == null ? null : (float)stuck.GetType().GetField("Hover")!.GetValue(stuck)!;
                Console.WriteLine($"  idle{k}: timer={timerF.Enabled} animating={c} drawItems={drawItems} paints={paintCount} stuckHover={sh} stuck==hovered={ReferenceEquals(stuck, hovF)}");
            }
            Console.WriteLine($"idle hashes=[{string.Join(",", idleHashes)}] paints={paintCount}");
            // onde estao as diferencas entre duas capturas idle?
            var i1 = new System.Drawing.Bitmap(region.Width, region.Height);
            var i2 = new System.Drawing.Bitmap(region.Width, region.Height);
            using (var g = System.Drawing.Graphics.FromImage(i1)) g.CopyFromScreen(listOrigin, Point.Empty, i1.Size);
            Thread.Sleep(30); Application.DoEvents();
            using (var g = System.Drawing.Graphics.FromImage(i2)) g.CopyFromScreen(listOrigin, Point.Empty, i2.Size);
            int minX = 9999, minY = 9999, maxX = -1, maxY = -1, diffs = 0;
            for (int y = 0; y < region.Height; y++)
            for (int x = 0; x < region.Width; x++)
                if (i1.GetPixel(x, y) != i2.GetPixel(x, y))
                {
                    diffs++;
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
            Console.WriteLine($"idle diff pixels={diffs} bbox=({minX},{minY})-({maxX},{maxY})");
            i1.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\idle1.png");
            i2.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\idle2.png");

            // frames apos CADA notch, como usuario real (~30ms entre rolagens)
            list2.TopIndex = 0;
            Application.DoEvents();
            Thread.Sleep(300);
            var burst = new List<long>();
            for (int k = 0; k < 10; k++)
            {
                mouse_event(0x0800, 0, 0, unchecked((uint)(-120)), UIntPtr.Zero);
                for (int j = 0; j < 3; j++) { Application.DoEvents(); Thread.Sleep(10); }
                burst.Add(FrameHash());
                for (int j = 0; j < 2; j++) { Application.DoEvents(); Thread.Sleep(10); }
                burst.Add(FrameHash());
            }
            Console.WriteLine($"topIndex apos rajada={list2.TopIndex} burstDistintos={burst.Distinct().Count()}");
            Console.WriteLine($"burst=[{string.Join(",", burst)}]");

            // detecta a barra de rolagem NATIVA do ListBox: faixa de 16px na borda direita da lista
            var strip = new System.Drawing.Bitmap(16, list2.ClientSize.Height);
            var stripOrigin = new Point(listOrigin.X + list2.ClientSize.Width - 16, listOrigin.Y);
            int NativeBarPixels()
            {
                using (var g = System.Drawing.Graphics.FromImage(strip))
                    g.CopyFromScreen(stripOrigin, Point.Empty, strip.Size);
                int n = 0;
                for (int y = 0; y < strip.Height; y += 2)
                for (int x = 0; x < strip.Width; x += 2)
                {
                    var p = strip.GetPixel(x, y);
                    if (p.R > 150 && p.G > 150 && p.B > 150) n++;
                }
                return n;
            }
            Console.WriteLine($"nativeBar em repouso={NativeBarPixels()}");

            var hashes = new List<long>();
            int maxNative = 0;
            var nativeSamples = new List<int>();
            for (int k = 0; k < 24; k++)
            {
                mouse_event(0x0800, 0, 0, unchecked((uint)(-120)), UIntPtr.Zero);
                Application.DoEvents();
                Thread.Sleep(30);
                hashes.Add(FrameHash());
                Application.DoEvents();
                int nb = NativeBarPixels();
                nativeSamples.Add(nb);
                if (nb > maxNative) maxNative = nb;
            }
            Console.WriteLine($"topIndex final={list2.TopIndex}");
            Console.WriteLine($"nativeBar max={maxNative} amostras=[{string.Join(",", nativeSamples)}]");
            Console.WriteLine($"hashes=[{string.Join(",", hashes)}]");
            // detecta oscilacao: hashes alternando entre dois valores
            int alternations = 0;
            for (int i = 2; i < hashes.Count; i++)
                if (hashes[i] == hashes[i - 2] && hashes[i] != hashes[i - 1]) alternations++;
            Console.WriteLine($"alternancias detectadas={alternations}");
            var animField = typeof(NotesPanel).GetField("animating", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(notes2);
            var timerField = typeof(NotesPanel).GetField("hoverTimer", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var timer = (System.Windows.Forms.Timer)timerField.GetValue(notes2)!;
            var countProp = animField!.GetType().GetProperty("Count")!.GetValue(animField);
            Console.WriteLine($"animating={countProp} timerEnabled={timer.Enabled} interval={timer.Interval}");
            // estado de hover das notas
            foreach (var it in list2.Items)
            {
                var h = it!.GetType().GetField("Hover", BindingFlags.Public | BindingFlags.Instance)!.GetValue(it);
                Console.WriteLine($"  item hover={h}");
            }
            return list2.TopIndex > 0 ? 0 : Fail("roda do mouse não rolou a lista");
        }
        catch (Exception error)
        {
            Console.WriteLine("EXCEPTION: " + error);
            return 2;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetCursorPos(int x, int y);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    static int WatchApp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "harness-app-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var store = new SettingsStore(dir, dir);
        var win = new PanelWindow(store, Settings.Defaults(), "", false) { TopMost = true };
        win.Show();
        for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(50); }
        IntPtr main = win.Handle;
        if (main == IntPtr.Zero || !IsWindowVisible(main)) { Console.WriteLine("FAIL: janela principal não encontrada"); return 1; }
        GetClientRect(main, out var cr);
        var origin = new POINT();
        ClientToScreen(main, ref origin);
        double sx = cr.Right / 1000.0, sy = cr.Bottom / 660.0;
        Console.WriteLine($"janela client={cr.Right}x{cr.Bottom} origem=({origin.X},{origin.Y}) escala=({sx:F2},{sy:F2})");
        Button? configBtn = null;
        void FindBtn(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Button b && b.Text == "Config") configBtn = b;
                FindBtn(c);
            }
        }
        FindBtn(win);
        if (configBtn == null) { Console.WriteLine("FAIL: botao Config nao achado"); win.Close(); return 1; }
        var btnScreen = configBtn.PointToScreen(new Point(configBtn.Width / 2, configBtn.Height / 2));
        Console.WriteLine($"clicando Config em ({btnScreen.X},{btnScreen.Y}) bounds={configBtn.Bounds}");
        win.Activate();
        SetForegroundWindow(main);
        Thread.Sleep(300);
        SetCursorPos(btnScreen.X, btnScreen.Y); Thread.Sleep(300);
        IntPtr hit = WindowFromPoint(new POINT { X = btnScreen.X, Y = btnScreen.Y });
        var cls = new System.Text.StringBuilder(64);
        GetClassName(hit, cls, cls.Capacity);
        Console.WriteLine($"cursor={Cursor.Position} hit=0x{hit.ToInt64():x} cls={cls} eOurWin={hit == main}");
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(80);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(1500);
        foreach (Control c in win.Controls)
            if (c.Bounds == new Rectangle(224, 88, 752, 514))
                Console.WriteLine($"apos clique mouse: {c.GetType().Name} visible={c.Visible}");
        configBtn.PerformClick();
        Thread.Sleep(1500);
        Console.WriteLine($"apos PerformClick: forms={Application.OpenForms.Count}");
        foreach (Control c in win.Controls)
            if (c.Bounds == new Rectangle(224, 88, 752, 514))
                Console.WriteLine($"aba visivel: {c.GetType().Name} visible={c.Visible}");
        // lista os filhos do cartao de config visivel
        foreach (Control c in win.Controls)
            if (c is Card && c.Visible && c.Bounds == new Rectangle(224, 88, 752, 514))
            {
                void Dump(Control parent, string indent)
                {
                    foreach (Control ch in parent.Controls)
                    {
                        Console.WriteLine($"{indent}{ch.GetType().Name} '{ch.Text}' bounds={ch.Bounds} visible={ch.Visible}");
                        Dump(ch, indent + "  ");
                    }
                }
                Dump(c, "  ");
            }
        int rx = origin.X + (int)(290 * sx), ry = origin.Y + (int)(236 * sy);
        int rw = Math.Max(50, (int)(236 * sx)), rh = Math.Max(50, (int)(236 * sy));
        // renderiza o cartao de config diretamente (sem depender da tela)
        foreach (Control c in win.Controls)
            if (c is Card && c.Visible && c.Bounds == new Rectangle(224, 88, 752, 514))
            {
                using var cfg = new System.Drawing.Bitmap(c.Width, c.Height);
                c.DrawToBitmap(cfg, new Rectangle(0, 0, c.Width, c.Height));
                cfg.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\config.png");
                var bands = new System.Text.StringBuilder();
                for (int band = 0; band < cfg.Height; band += 40)
                {
                    int lit = 0;
                    for (int y = band; y < Math.Min(band + 40, cfg.Height); y += 2)
                    for (int x = 20; x < cfg.Width - 20; x += 4)
                    {
                        var p = cfg.GetPixel(x, y);
                        if (p.R > 60 || p.G > 60 || p.B > 70) lit++;
                    }
                    bands.Append($"{band}:{lit} ");
                }
                Console.WriteLine($"configBands(drawtobitmap): {bands}");
            }
        using (var bmp = new System.Drawing.Bitmap(rw, rh))
        {
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(rx, ry, 0, 0, bmp.Size);
            bmp.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\app-ring.png");
            int white = 0, red = 0, pink = 0, total = 0;
            var cells = new bool[rw / 16 + 1, rh / 16 + 1];
            for (int y = 0; y < rh; y += 2)
            for (int x = 0; x < rw; x += 2)
            {
                var p = bmp.GetPixel(x, y); total++;
                if (p.R > 200 && p.G > 200 && p.B > 200) { white++; cells[x / 16, y / 16] = true; }
                if (p.R > 150 && p.G < 110 && p.B < 110) red++;
                if (p.R > 200 && p.G > 120 && p.G < 200 && p.B > 120 && p.B < 210) pink++;
            }
            int whiteCells = 0;
            for (int cy = 0; cy < cells.GetLength(1); cy++)
            for (int cx = 0; cx < cells.GetLength(0); cx++)
                if (cells[cx, cy]) whiteCells++;
            Console.WriteLine($"ringApp: whitePx={white}/{total} redPx={red} pinkPx={pink} whiteCells16px={whiteCells}");
        }
        using (var full = new System.Drawing.Bitmap(cr.Right, cr.Bottom))
        {
            using (var g = System.Drawing.Graphics.FromImage(full)) g.CopyFromScreen(origin.X, origin.Y, 0, 0, full.Size);
            full.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\app-client.png");
            int white = 0, red = 0;
            for (int y = 0; y < full.Height; y += 4)
            for (int x = 0; x < full.Width; x += 4)
            {
                var p = full.GetPixel(x, y);
                if (p.R > 200 && p.G > 200 && p.B > 200) white++;
                if (p.R > 150 && p.G < 110 && p.B < 110) red++;
            }
            Console.WriteLine($"clientApp: whitePx={white} redPx={red}");
        }
        win.Close();
        Application.DoEvents();
        return 0;
    }

    static int AlarmAlert()
    {
        var dir = Path.Combine(Path.GetTempPath(), "harness-alert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var store = new SettingsStore(dir, dir);
        var form = new Form { ClientSize = new Size(800, 600), StartPosition = FormStartPosition.Manual, Location = new Point(60, 60), TopMost = true };
        var panel = new AlarmPanel { Dock = DockStyle.Fill };
        form.Controls.Add(panel);
        form.Show();
        for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
        var now = DateTime.Now;
        var times = new[] { "08:00", "12:00", "13:00", "17:00", "18:00", "19:00", "20:00", "21:00" };
        var schedule = AlarmSchedule.Parse(string.Join(" ", times), now);
        var t = typeof(AlarmPanel);
        t.GetMethod("ActivateSchedule", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, new object[] { schedule });
        for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
        var evt = new AlarmSchedule.AlarmEvent(0, false, schedule.Punches[0]);
        t.GetMethod("ShowAlarm", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, new object[] { evt, schedule });
        for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(50); }
        // acha a janela de alerta
        Form? alert = null;
        foreach (Form f in Application.OpenForms)
            if (f != form && f.Text.Contains("Alarme")) alert = f;
        if (alert == null) { Console.WriteLine("FAIL: janela de alarme não apareceu"); return 1; }
        var origin = alert.PointToScreen(Point.Empty);
        using var bmp = new System.Drawing.Bitmap(alert.Width, alert.Height);
        using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(origin, Point.Empty, bmp.Size);
        bmp.Save(@"C:\Users\Administrator\Desktop\Teste\TesteHarness\alert.png");
        int white = 0, red = 0, pink = 0, total = 0;
        int wMinX = 9999, wMinY = 9999, wMaxX = -1, wMaxY = -1;
        for (int y = 0; y < bmp.Height; y += 2)
        for (int x = 0; x < bmp.Width; x += 2)
        {
            var p = bmp.GetPixel(x, y); total++;
            if (p.R > 200 && p.G > 200 && p.B > 200)
            {
                white++;
                if (x < wMinX) wMinX = x; if (x > wMaxX) wMaxX = x;
                if (y < wMinY) wMinY = y; if (y > wMaxY) wMaxY = y;
            }
            if (p.R > 150 && p.G < 110 && p.B < 110) red++;
            if (p.R > 200 && p.G > 120 && p.G < 200 && p.B > 120 && p.B < 210) pink++;
        }
        Console.WriteLine($"alertTest: size={bmp.Width}x{bmp.Height} whitePx={white}/{total} whiteBBox=({wMinX},{wMinY})-({wMaxX},{wMaxY}) redPx={red} pinkPx={pink}");
        form.Close();
        Application.DoEvents();
        return 0;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder text, int count);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>Teste de ponta a ponta do nome do atendente: abre a janela
        /// real, clica em Config, digita no campo "Seu nome" de verdade e
        /// confere a saudação do menu, o arquivo .dmacro e o {seu_nome}.</summary>
        static int TestAttendantName(string report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "DarkMacro-nome-" + Guid.NewGuid().ToString("N"));
            string result;
            try
            {
                var store = new SettingsStore(folder, folder);
                var settings = new Settings(Settings.Defaults().Entries, false, "Sergio");
                store.Save(settings);
                using var window = new PanelWindow(store, settings, "", false);
                window.Show();

                // abre a aba Config pelo botão real do menu lateral
                ThemeButton? configTab = null;
                for (int i = 0; i < 40 && configTab == null; i++)
                {
                    Application.DoEvents();
                    configTab = AllControls(window).OfType<ThemeButton>()
                        .FirstOrDefault(b => b.Text == "Config");
                    if (configTab == null) Thread.Sleep(25);
                }
                if (configTab == null) throw new InvalidOperationException("Botão Config não encontrado.");
                configTab.PerformClick();

                // campo real "Seu nome" do cartão Perfil
                ColorMessageEditor? editor = null;
                for (int i = 0; i < 60 && editor == null; i++)
                {
                    Application.DoEvents();
                    editor = AllControls(window).OfType<ColorMessageEditor>()
                        .FirstOrDefault(c => c.AccessibleName == "Seu nome");
                    if (editor == null) Thread.Sleep(25);
                }
                if (editor == null) throw new InvalidOperationException("Campo \"Seu nome\" não encontrado.");

                // digita no controle real: foco, seleciona tudo e envia teclas
                window.Activate();
                editor.Focus();
                editor.SelectAll();
                SendKeys.SendWait("Melo");
                bool typed = editor.Text.Trim() == "Melo";
                if (!typed)
                {
                    // fallback: modificação real do Scintilla — dispara
                    // InsertCheck + SCN_MODIFIED → TextChanged como digitação
                    editor.ReplaceSelection("Melo");
                }

                // espera o debounce (~500ms) + gravação assíncrono + saudação
                var deadline = Environment.TickCount64 + 8000;
                LinkLabel? greeting = null;
                while (Environment.TickCount64 < deadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(30);
                    // ", Melo" distingue a saudação do link "Sergio Melo" do autor
                    greeting = AllControls(window).OfType<LinkLabel>()
                        .FirstOrDefault(l => l.Text.Contains(", Melo"));
                    if (greeting != null) break;
                }
                if (greeting == null)
                    throw new InvalidOperationException("A saudação não acompanhou o nome digitado.");

                // fecha pelo caminho real — ExitFromTray salva o nome de novo
                window.Close();
                var closeDeadline = Environment.TickCount64 + 8000;
                while (!window.IsDisposed && Environment.TickCount64 < closeDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(30);
                }

                var loaded = store.Load(out var loadNotice);
                if (loadNotice.Length != 0) throw new InvalidOperationException("Load: " + loadNotice);
                if (loaded.Attendant != "Melo")
                    throw new InvalidOperationException("Arquivo gravou attendant='" + loaded.Attendant + "'.");
                var expanded = loaded.Entries[0].Expand("Maria Silva", 9, loaded.Attendant);
                if (!expanded.Contains("Melo"))
                    throw new InvalidOperationException("{seu_nome} não usou o nome novo: " + expanded);
                result = "OK" + (typed ? " (digitação real via SendKeys)" : " (ReplaceSelection — SendKeys não chegou ao campo)");
            }
            catch (Exception error) { result = "FALHOU: " + error.Message; }
            finally
            {
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            }
            File.WriteAllText(report, result + Environment.NewLine, Encoding.UTF8);
            return result.StartsWith("OK") ? 0 : 1;
        }

        /// <summary>Teste de ponta a ponta do arrastar de notas: abre a janela
        /// real, clica na aba Notas e simula pressionar/mover/soltar com mouse
        /// de verdade — cobre reordenação, persistência, perda de captura no
        /// meio do arrasto e o caso de uma única nota (sem arrasto).</summary>
        static int TestNoteDrag(string report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "DarkMacro-arraste-" + Guid.NewGuid().ToString("N"));
            string result;
            var cursorHome = Cursor.Position;
            try
            {
                var store = new SettingsStore(folder, folder);
                var now = DateTime.Now;
                // ids precisam ser GUIDs "N" — o loader descarta os demais
                string id0 = Guid.NewGuid().ToString("N"), id1 = Guid.NewGuid().ToString("N"), id2 = Guid.NewGuid().ToString("N");
                store.SaveNote(new SavedNote(id0, "Nota zero\ncorpo zero", now.AddMinutes(-2), Title: "Nota zero"));
                store.SaveNote(new SavedNote(id1, "Nota um\ncorpo um", now.AddMinutes(-1), Title: "Nota um"));
                store.SaveNote(new SavedNote(id2, "Nota dois\ncorpo dois", now, Title: "Nota dois"));
                var settings = store.Load(out var notice);
                using (var window = new PanelWindow(store, settings, notice, false))
                {
                    window.Show();
                    window.Activate();

                    ThemeButton? notesTab = null;
                    for (int i = 0; i < 60 && notesTab == null; i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        notesTab = AllControls(window).OfType<ThemeButton>()
                            .FirstOrDefault(b => b.Text == "Notas");
                    }
                    if (notesTab == null)
                    {
                        var tabs = string.Join("|", AllControls(window).OfType<ThemeButton>().Select(b => b.Text));
                        throw new InvalidOperationException("Aba Notas não encontrada. Abas: " + tabs);
                    }
                    notesTab.PerformClick();
                    Application.DoEvents();

                    NotesPanel? panel = null;
                    ListBox? list = null;
                    for (int i = 0; i < 120 && (panel == null || list == null || list.Items.Count != 3); i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        panel = AllControls(window).OfType<NotesPanel>().FirstOrDefault();
                        list = panel == null ? null : typeof(NotesPanel)
                            .GetField("list", BindingFlags.NonPublic | BindingFlags.Instance)
                            ?.GetValue(panel) as ListBox;
                    }
                    if (list == null || list.Items.Count != 3)
                        throw new InvalidOperationException(
                            $"A lista de notas não carregou as 3 notas. painel={(panel != null)} itens={(list?.Items.Count ?? -1)} salvas={store.LoadNotes().Length}");

                    string[] Order() => list!.Items.Cast<object>().Select(NoteId).ToArray();
                    string Join(string[] ids) => string.Join(",", ids);
                    string[] before = Order();
                    // mais recente primeiro: id2, id1, id0
                    if (Join(before) != Join(new[] { id2, id1, id0 }))
                        throw new InvalidOperationException("Ordem inicial inesperada: " + Join(before));

                    // ---- cenário 1: arrastar a nota do topo para baixo do meio ----
                    var (from, to) = DragPoints(list, 0, 1);
                    DragMouse(from, to, release: true);
                    WaitFor(() => Join(Order()) == Join(new[] { id1, id2, id0 }), 4000);
                    var after = Order();
                    if (Join(after) != Join(new[] { id1, id2, id0 }))
                        throw new InvalidOperationException("Ordem na tela errada após o drop: " + Join(after));

                    var saved = store.LoadNotes();
                    // a posição persistida é o campo Order (0,1,2...), não a
                    // ordem do array — o painel é quem ordena na exibição
                    int Ord(string id) => saved.First(n => n.Id == id).Order;
                    if (!(Ord(id1) == 0 && Ord(id2) == 1 && Ord(id0) == 2))
                        throw new InvalidOperationException(
                            $"Ordem não persistida no .dmacro. Orders: {id1}={Ord(id1)} {id2}={Ord(id2)} {id0}={Ord(id0)}");

                    // ---- cenário 2: perder a captura no meio do arrasto ----
                    // arrasta o item 0 (id1) para baixo do item 1 (id2)
                    (from, to) = DragPoints(list, 0, 1);
                    Native.SetCursorPos(from.X, from.Y);
                    Thread.Sleep(120); Application.DoEvents();
                    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // botão desce
                    // move em etapas até passar da mediana do vizinho
                    for (int i = 1; i <= 8; i++)
                    {
                        Native.SetCursorPos(from.X + (to.X - from.X) * i / 8,
                            from.Y + (to.Y - from.Y) * i / 8);
                        Thread.Sleep(25); Application.DoEvents();
                    }
                    Thread.Sleep(120); Application.DoEvents();
                    // captura perdida no meio do gesto — MouseCaptureChanged
                    // deve encerrar o arrasto como drop
                    list.Capture = false;
                    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // solta o botão real
                    Thread.Sleep(250); Application.DoEvents();
                    bool stillDragging = (bool)(typeof(NotesPanel)
                        .GetField("dragging", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(panel)!);
                    var ghost = typeof(NotesPanel)
                        .GetField("dragGhost", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(panel) as Form;
                    if (stillDragging) throw new InvalidOperationException("Arrasto continuou após perder a captura.");
                    if (ghost != null && ghost.Visible) throw new InvalidOperationException("Ghost continuou visível após perder a captura.");
                    WaitFor(() => Join(Order()) == Join(new[] { id2, id1, id0 }), 4000);
                    if (Join(Order()) != Join(new[] { id2, id1, id0 }))
                        throw new InvalidOperationException("Ordem errada após perda de captura: " + Join(Order()));

                    // ---- cenário 3: uma única nota não tem arrasto ----
                    window.Close();
                    var closeDeadline = Environment.TickCount64 + 8000;
                    while (!window.IsDisposed && Environment.TickCount64 < closeDeadline)
                    {
                        Application.DoEvents(); Thread.Sleep(30);
                    }
                }

                // pasta nova com 1 nota só
                var folder1 = Path.Combine(Path.GetTempPath(), "DarkMacro-arraste1-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var store1 = new SettingsStore(folder1, folder1);
                    store1.SaveNote(new SavedNote(Guid.NewGuid().ToString("N"), "Nota única\ncorpo", DateTime.Now, Title: "Nota única"));
                    var settings1 = store1.Load(out var notice1);
                    using var window1 = new PanelWindow(store1, settings1, notice1, false);
                    window1.Show();
                    window1.Activate();
                    ThemeButton? tab1 = null;
                    for (int i = 0; i < 60 && tab1 == null; i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        tab1 = AllControls(window1).OfType<ThemeButton>().FirstOrDefault(b => b.Text == "Notas");
                    }
                    tab1?.PerformClick();
                    NotesPanel? panel1 = null; ListBox? list1 = null;
                    for (int i = 0; i < 120 && (panel1 == null || list1 == null || list1.Items.Count != 1); i++)
                    {
                        Application.DoEvents(); Thread.Sleep(25);
                        panel1 = AllControls(window1).OfType<NotesPanel>().FirstOrDefault();
                        list1 = panel1 == null ? null : typeof(NotesPanel)
                            .GetField("list", BindingFlags.NonPublic | BindingFlags.Instance)
                            ?.GetValue(panel1) as ListBox;
                    }
                    if (list1 == null || list1.Items.Count != 1)
                        throw new InvalidOperationException("Lista de 1 nota não carregou.");
                    var row = list1.GetItemRectangle(0);
                    int D1(int v) => (int)Math.Round(v * list1.DeviceDpi / 96f);
                    var grip1 = list1.PointToScreen(new Point(row.Left + D1(31), row.Top + row.Height / 2));
                    var below = list1.PointToScreen(new Point(row.Left + 10, row.Top + row.Height + D1(30)));
                    DragMouse(grip1, below, release: true);
                    Thread.Sleep(300); Application.DoEvents();
                    bool dragStarted = (bool)(typeof(NotesPanel)
                        .GetField("dragging", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(panel1)!)
                        || typeof(NotesPanel).GetField("dragNote", BindingFlags.NonPublic | BindingFlags.Instance)!
                            .GetValue(panel1) != null;
                    if (dragStarted) throw new InvalidOperationException("Arrasto iniciou com uma única nota.");
                    window1.Close();
                }
                finally { try { if (Directory.Exists(folder1)) Directory.Delete(folder1, true); } catch { } }

                result = "OK (3 notas: reordenação + persistência; perda de captura encerra; 1 nota sem arrasto)";
            }
            catch (Exception error) { result = "FALHOU: " + error.Message; }
            finally
            {
                try { Cursor.Position = cursorHome; } catch { }
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            }
            File.WriteAllText(report, result + Environment.NewLine, Encoding.UTF8);
            return result.StartsWith("OK") ? 0 : 1;
        }

        /// <summary>Ponto de tela da alça da nota <paramref name="index"/> e um
        /// alvo abaixo do ponto médio da nota seguinte — gesto de troca.</summary>
        static (Point From, Point To) DragPoints(ListBox list, int index, int below)
        {
            int D(int v) => (int)Math.Round(v * list.DeviceDpi / 96f);
            var row = list.GetItemRectangle(index);
            var target = list.GetItemRectangle(below);
            return (
                list.PointToScreen(new Point(row.Left + D(31), row.Top + row.Height / 2)),
                list.PointToScreen(new Point(target.Left + D(10), target.Top + target.Height / 2 + D(12))));
        }

        /// <summary>Move o mouse real com botão pressionado e solta.</summary>
        static void DragMouse(Point from, Point to, bool release)
        {
            Native.SetCursorPos(from.X, from.Y);
            Thread.Sleep(120); Application.DoEvents();
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // LEFTDOWN
            for (int i = 1; i <= 8; i++)
            {
                Native.SetCursorPos(from.X + (to.X - from.X) * i / 8,
                    from.Y + (to.Y - from.Y) * i / 8);
                Thread.Sleep(25); Application.DoEvents();
            }
            Thread.Sleep(80); Application.DoEvents();
            if (release) { mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(200); }
            Application.DoEvents();
        }

        static void WaitFor(Func<bool> condition, int timeoutMs)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (!condition() && Environment.TickCount64 < deadline)
            {
                Application.DoEvents(); Thread.Sleep(30);
            }
            if (!condition()) throw new InvalidOperationException("Tempo esgotado esperando a condição.");
        }

        /// <summary>Id da nota dentro do item do ListBox (a classe Note é
        /// privada — lido por reflexão).</summary>
        static string NoteId(object item)
        {
            var type = item.GetType();
            object? data = type.GetField("Data")?.GetValue(item) ?? type.GetProperty("Data")?.GetValue(item);
            return (string?)data?.GetType().GetProperty("Id")?.GetValue(data) ?? "?";
        }

        static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (var inner in AllControls(child)) yield return inner;
            }
        }

    static int Fail(string why) { Console.WriteLine("FAIL: " + why); return 1; }
}
