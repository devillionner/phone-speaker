using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PhoneSpeaker;

/// Status messages: shown in the window and written to %LOCALAPPDATA%\PhoneSpeaker\log.txt.
internal static class Log
{
    private static readonly object gate = new();
    private static readonly List<string> history = new();
    private static Action<string>? sink;
    private static string last = "";
    public static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneSpeaker", "log.txt");

    /// Asks the user a yes/no question (set by the window that is showing).
    public static Func<string, bool>? Asker;

    public static void Attach(Action<string> target)
    {
        lock (gate)
        {
            sink = target;
            foreach (var h in history) target(h);
        }
    }

    public static void Write(string text = "")
    {
        text = text.Trim('\n');
        if (text.Length == 0) return;
        var line = $"[{DateTime.Now:HH:mm:ss}] {text}";
        lock (gate)
        {
            history.Add(line);
            if (history.Count > 300) history.RemoveAt(0);
            try { sink?.Invoke(line); } catch { /* window closing */ }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 1_000_000) File.Delete(FilePath);
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch { /* ignore */ }
        }
    }

    /// Like Write, but skips a message identical to the previous one.
    public static void Status(string text)
    {
        lock (gate)
        {
            if (text == last) return;
            last = text;
        }
        Write(text);
    }

    public static bool Ask(string question) => Asker?.Invoke(question) ?? false;
}

internal static class AppIcon
{
    private static Icon? icon;

    public static Icon Get()
    {
        if (icon != null) return icon;
        // same picture as the phone's home-screen icon
        using var src = new Bitmap(new MemoryStream(HomeScreen.Icon));
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, new Rectangle(0, 0, 32, 32));
        }
        return icon = Icon.FromHandle(bmp.GetHicon());
    }

    private static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// Work OS look: near-black field with blue light, glass cards, white pill for the main action.
internal static class Theme
{
    public static readonly Color Field = Color.FromArgb(2, 3, 10);
    public static readonly Color Back = Color.FromArgb(7, 8, 10);
    public static readonly Color Panel = Color.FromArgb(19, 20, 24);
    public static readonly Color Glass = Color.FromArgb(143, 16, 17, 20);
    public static readonly Color Raised = Color.FromArgb(18, 255, 255, 255);
    public static readonly Color Line = Color.FromArgb(22, 255, 255, 255);
    public static readonly Color LineStrong = Color.FromArgb(42, 255, 255, 255);
    public static readonly Color Text = Color.FromArgb(243, 243, 240);
    public static readonly Color Ink2 = Color.FromArgb(168, 168, 165);   // ink at 66% on the field
    public static readonly Color Dim = Color.FromArgb(124, 124, 122);    // ink at 46%
    public static readonly Color Action = Color.FromArgb(243, 243, 240);
    public static readonly Color ActionInk = Color.FromArgb(10, 10, 11);
    public static readonly Color Hot = Color.FromArgb(255, 74, 28);
    public static readonly Color Ok = Color.FromArgb(34, 212, 122);
    public static readonly Color Warn = Color.FromArgb(242, 226, 58);

    public static string FontFamily { get; } =
        System.Drawing.FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";

    public static Button MakeButton(string text, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Action : Panel,
            ForeColor = primary ? ActionInk : Text,
            Padding = new Padding(14, 6, 14, 6),
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = primary ? Action : Color.FromArgb(40, 41, 45);
        return b;
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// Dark title bar in the same colour as the window.
    public static void DarkTitleBar(IntPtr hwnd, Color caption)
    {
        try
        {
            int on = 1;
            DwmSetWindowAttribute(hwnd, 20, ref on, 4);                        // immersive dark mode
            int c = caption.R | (caption.G << 8) | (caption.B << 16);
            DwmSetWindowAttribute(hwnd, 35, ref c, 4);                         // caption colour (Windows 11)
            int t = Text.R | (Text.G << 8) | (Text.B << 16);
            DwmSetWindowAttribute(hwnd, 36, ref t, 4);                         // caption text
            int border = 0x001F1B1A;
            DwmSetWindowAttribute(hwnd, 34, ref border, 4);                    // border
        }
        catch { /* older Windows */ }
    }

    /// Dark menus for the tray and the "⋯" button.
    public sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Panel);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Color.FromArgb(44, 45, 50));
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var b = new SolidBrush(Color.FromArgb(32, 33, 38));
            using var path = Round(new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2), 6);
            e.Graphics.FillPath(b, path);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Tag as string == "danger" ? Color.FromArgb(255, 138, 110) : Text;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(Color.FromArgb(38, 39, 44));
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }
    }

    public static ContextMenuStrip MakeMenu()
    {
        var m = new ContextMenuStrip
        {
            Renderer = new MenuRenderer(),
            ShowImageMargin = false,
            Font = new Font(FontFamily, 10F),
            Padding = new Padding(0, 6, 0, 6),
        };
        m.Opening += (_, _) =>
        {
            int round = 2; // DWMWCP_ROUND
            try { DwmSetWindowAttribute(m.Handle, 33, ref round, 4); } catch { /* older Windows */ }
        };
        return m;
    }
}

/// Main window: one glass card with the QR code, a status line and two buttons. Drawn by hand in the Work OS style,
/// with short expo-out animations (hover 140 ms, panels ≤ 300 ms) on opacity and position only.
internal sealed class MainForm : Form
{
    private enum Hit { None, Hide, Copy, More, Url, Devices, ModalOk, ModalOutside, MenuLog, MenuRemove, MenuQuit, MenuOutside }

    private readonly NotifyIcon tray;
    private readonly ToolTip tip = new();
    private Image? qrImage;
    private string url = "";
    private string stateText = "Запускаю…";
    private bool error;
    private bool trayHintShown;
    private DateTime copiedAt = DateTime.MinValue;
    private int lastViewers = -1;
    private Hit hover = Hit.None, pressed = Hit.None;

    // layout (pixels, already scaled)
    private float S = 1;
    private RectangleF rTitle, rStatus, rCard, rTile, rCaption, rUrl, rDevices, rHint, rHide, rCopy, rMore;
    private RectangleF rModal, rModalOk, rMenu, rMenuLog, rMenuRemove, rMenuQuit;

    // animation state: every value eases towards its target (exponential = expo-out feel)
    private readonly Dictionary<Hit, float> hoverAmt = new();
    private float appearT, appearTarget = 1, modalT, modalTarget, menuT, menuTarget;
    private readonly System.Windows.Forms.Timer animTimer = new() { Interval = 15 };
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private double lastTick;
    private float la = 1; // opacity of the layer being painted

    private readonly Dictionary<(float, bool), Font> fonts = new();
    private Bitmap? background;
    private readonly Graphics measure = Graphics.FromImage(new Bitmap(1, 1));

    public event Action? UninstallRequested;

    /// Number of connected devices; polled every second.
    public Func<int>? Viewers;

    private const int W = 392;

    public MainForm()
    {
        Text = "PhoneSpeaker";
        Icon = AppIcon.Get();
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Field;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        measure.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        DoLayout();

        var menu = Theme.MakeMenu();
        menu.Items.Add("Показати PhoneSpeaker", null, (_, _) => ShowFromTray());
        menu.Items.Add("Скопіювати посилання", null, (_, _) => CopyLink());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Вийти", null, (_, _) => Close());
        tray = new NotifyIcon { Icon = AppIcon.Get(), Text = "PhoneSpeaker", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => ShowFromTray();

        animTimer.Tick += (_, _) => StepAnimations();

        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) =>
        {
            int v = Viewers?.Invoke() ?? 0;
            bool copyBack = copiedAt != DateTime.MinValue && DateTime.Now - copiedAt > TimeSpan.FromSeconds(2);
            if (copyBack) copiedAt = DateTime.MinValue;
            if (v != lastViewers || copyBack) { lastViewers = v; Invalidate(); }
        };
        timer.Start();

        Shown += (_, _) => Appear();
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) HideToTray(); };
        FormClosing += (_, _) =>
        {
            timer.Stop();
            animTimer.Stop();
            tray.Visible = false;
            ExitHooks.RunAll();
        };

        Log.Asker = q => Invoke(() =>
            MessageBox.Show(this, q, "PhoneSpeaker", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(Handle, Theme.Field);
        DoLayout();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        foreach (var f in fonts.Values) f.Dispose();
        fonts.Clear();
        DoLayout();
        Invalidate();
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        background?.Dispose();
        background = null;
    }

    // ---------- animation ----------
    private void Appear()
    {
        appearT = 0;
        appearTarget = 1;
        StartAnim();
    }

    private void StartAnim()
    {
        lastTick = clock.Elapsed.TotalMilliseconds;
        if (!animTimer.Enabled) animTimer.Start();
    }

    private static bool Ease(ref float v, float target, double dt, double tau)
    {
        if (Math.Abs(target - v) < 0.004f) { bool changed = v != target; v = target; return changed; }
        v += (float)((target - v) * (1 - Math.Exp(-dt / tau)));
        return true;
    }

    private void StepAnimations()
    {
        double now = clock.Elapsed.TotalMilliseconds, dt = Math.Min(50, now - lastTick);
        lastTick = now;
        bool busy = false;
        foreach (var key in hoverAmt.Keys.ToList())
        {
            float v = hoverAmt[key];
            float target = hover == key ? 1 : 0;
            if (Ease(ref v, target, dt, 40)) busy = true;
            hoverAmt[key] = v;
        }
        busy |= Ease(ref appearT, appearTarget, dt, 85);
        busy |= Ease(ref modalT, modalTarget, dt, modalTarget > 0 ? 65 : 40);
        busy |= Ease(ref menuT, menuTarget, dt, menuTarget > 0 ? 50 : 35);
        Invalidate();
        if (!busy) animTimer.Stop();
    }

    private float Hov(Hit id) => hoverAmt.TryGetValue(id, out var v) ? v : 0;

    private static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private Color A(Color c) => Color.FromArgb(Math.Clamp((int)(c.A * la), 0, 255), c.R, c.G, c.B);

    // ---------- fonts & text (GDI+ grayscale antialiasing, so text can fade) ----------
    private static readonly string SemiFamily = PickSemi();
    private static string PickSemi()
    {
        var names = System.Drawing.FontFamily.Families.Select(f => f.Name).ToHashSet();
        foreach (var n in new[] { "Segoe UI Variable Display Semib", "Segoe UI Variable Display Semibold", "Segoe UI Semibold" })
            if (names.Contains(n)) return n;
        return "";
    }

    private Font F(float px, bool semi = false)
    {
        if (fonts.TryGetValue((px, semi), out var f)) return f;
        f = semi && SemiFamily.Length > 0
            ? new Font(SemiFamily, px * S, FontStyle.Regular, GraphicsUnit.Pixel)
            : new Font(Theme.FontFamily, px * S, semi ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        return fonts[(px, semi)] = f;
    }

    private static readonly string IconFont =
        System.Drawing.FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    private const string GlyphPhone = "\uE8EA", GlyphTablet = "\uE70A", GlyphTv = "\uE7F4", GlyphLaptop = "\uE7F8", GlyphChevron = "\uE76C";
    private Font Glyphs(float px)
    {
        if (fonts.TryGetValue((-px, false), out var f)) return f;
        return fonts[(-px, false)] = new Font(IconFont, px * S, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private static StringFormat Fmt(StringAlignment h, StringAlignment v, bool wrap, bool ellipsis)
    {
        var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = h, LineAlignment = v };
        sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        if (!wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
        sf.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
        return sf;
    }

    private void Txt(Graphics g, string s, Font f, RectangleF r, Color c,
        StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Near, bool wrap = false, bool ellipsis = false)
    {
        using var sf = Fmt(h, v, wrap, ellipsis);
        using var b = new SolidBrush(A(c));
        g.DrawString(s, f, b, r, sf);
    }

    private float MeasureH(string text, Font f, float width)
    {
        using var sf = Fmt(StringAlignment.Near, StringAlignment.Near, true, false);
        return measure.MeasureString(text, f, (int)width, sf).Height;
    }

    private float MeasureW(string text, Font f)
    {
        using var sf = Fmt(StringAlignment.Near, StringAlignment.Near, false, false);
        return measure.MeasureString(text, f, int.MaxValue, sf).Width;
    }

    private void Fill(Graphics g, GraphicsPath p, Color c) { using var b = new SolidBrush(A(c)); g.FillPath(b, p); }
    private void Stroke(Graphics g, GraphicsPath p, Color c) { using var pen = new Pen(A(c), Math.Max(1, S * 0.75f)); g.DrawPath(pen, p); }

    private void Shadow(Graphics g, RectangleF r, float radius, float strength)
    {
        for (int i = 1; i <= 6; i++)
        {
            var sr = r;
            sr.Inflate(i * 2.5f * S, i * 2.5f * S);
            sr.Offset(0, (6 + i) * S);
            using var p = Theme.Round(sr, radius + i * 2.5f * S);
            using var b = new SolidBrush(Color.FromArgb((int)(16 * strength), 0, 0, 0));
            g.FillPath(b, p);
        }
    }

    // ---------- texts ----------
    private (string text, Color dot) Status()
    {
        if (error) return (stateText.TrimStart('❌', '✅', ' '), Theme.Hot);
        if (qrImage == null) return (stateText.TrimStart('❌', '✅', ' '), Theme.Warn);
        int n = Viewers?.Invoke() ?? 0;
        return n switch
        {
            0 => ("Готово — чекаю на пристрій", Theme.Dim),
            1 => ("Підключено 1 пристрій", Theme.Ok),
            _ => ($"Підключено пристроїв: {n}", Theme.Ok),
        };
    }

    private const string Hint = "Перетягни вікно за правий край екрана — воно з'явиться на телефоні разом зі звуком.";
    private static readonly string[] ModalText =
    {
        "Підходить будь-який пристрій із браузером: Android, iPad, телевізор, інший комп'ютер.",
        "Немає камери? Натисни «Скопіювати посилання» і відкрий його в браузері на тому пристрої.",
        "Пристрій має бути в тій самій Wi‑Fi мережі, що й цей ноутбук.",
    };

    // ---------- layout ----------
    private void DoLayout()
    {
        S = DeviceDpi / 96f;
        float pad = 24 * S, w = W * S, inner = w - 2 * pad;
        float y = 22 * S;
        rTitle = new RectangleF(pad, y, inner - 44 * S, 28 * S);
        rMore = new RectangleF(w - pad - 32 * S, y - 1 * S, 32 * S, 32 * S);
        y += 36 * S;

        float statusH = Math.Max(18 * S, MeasureH(Status().text, F(13.5f), inner - 18 * S));
        rStatus = new RectangleF(pad, y, inner, statusH);
        y += statusH + 18 * S;

        float tile = 232 * S, cardPad = 22 * S, cardTop = y;
        rTile = new RectangleF((w - tile) / 2, cardTop + cardPad, tile, tile);
        float cy = rTile.Bottom + 18 * S;
        rCaption = new RectangleF(pad + cardPad, cy, inner - 2 * cardPad, 20 * S);
        cy += 25 * S;
        rUrl = new RectangleF(pad + cardPad, cy, inner - 2 * cardPad, 16 * S);
        cy += 16 * S + cardPad;
        rCard = new RectangleF(pad, cardTop, inner, cy - cardTop);
        y = rCard.Bottom + 10 * S;

        rDevices = new RectangleF(pad, y, inner, 58 * S);
        y = rDevices.Bottom + 16 * S;

        float hintH = MeasureH(Hint, F(12.5f), inner);
        rHint = new RectangleF(pad, y, inner, hintH);
        y += hintH + 20 * S;

        // pill widths follow their labels, so the longer one never touches its edges
        float gap = 10 * S, bh = 42 * S;
        float hideW = MeasureW("Сховати в трей", F(13.5f, true)) + 44 * S;
        float copyMin = MeasureW("Скопіювати посилання", F(13.5f, true)) + 44 * S;
        if (inner - gap - hideW < copyMin) hideW = Math.Max(inner - gap - copyMin, (inner - gap) / 2.6f);
        rHide = new RectangleF(pad, y, hideW, bh);
        rCopy = new RectangleF(pad + hideW + gap, y, inner - hideW - gap, bh);
        y += bh + 24 * S;

        // ⋯ menu, under the button, right-aligned
        float mw = 224 * S, ih = 38 * S, mp = 6 * S, sep = 11 * S;
        rMenu = new RectangleF(rMore.Right - mw, rMore.Bottom + 8 * S, mw, mp * 2 + ih * 3 + sep);
        rMenuLog = new RectangleF(rMenu.X + mp, rMenu.Y + mp, mw - 2 * mp, ih);
        rMenuRemove = new RectangleF(rMenuLog.X, rMenuLog.Bottom, rMenuLog.Width, ih);
        rMenuQuit = new RectangleF(rMenuLog.X, rMenuRemove.Bottom + sep, rMenuLog.Width, ih);

        var size = new Size((int)Math.Ceiling(w), (int)Math.Ceiling(y));
        if (ClientSize != size) ClientSize = size;

        // help dialog
        float mpad = 22 * S, mwid = ClientSize.Width - 2 * 24 * S, minner = mwid - 2 * mpad;
        float h = mpad + 26 * S + 14 * S + 28 * S + 14 * S;
        foreach (var t in ModalText) h += MeasureH(t, F(13), minner) + 10 * S;
        h += 8 * S + 42 * S + mpad;
        rModal = new RectangleF(24 * S, (ClientSize.Height - h) / 2, mwid, h);
        rModalOk = new RectangleF(rModal.X + mpad, rModal.Bottom - mpad - 42 * S, minner, 42 * S);
    }

    // ---------- painting ----------
    private Bitmap Background()
    {
        if (background != null && background.Size == ClientSize) return background;
        background?.Dispose();
        int w = Math.Max(1, ClientSize.Width), h = Math.Max(1, ClientSize.Height);
        background = new Bitmap(w, h);
        using var g = Graphics.FromImage(background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Field);
        // «Аврора»: синє світло в темряві
        Glow(g, new RectangleF(-0.55f * w, -0.45f * h, 1.7f * w, 1.0f * h), Color.FromArgb(105, 38, 78, 255));
        Glow(g, new RectangleF(0.35f * w, 0.55f * h, 1.1f * w, 0.8f * h), Color.FromArgb(38, 70, 120, 255));
        // зерно
        var rnd = new Random(7);
        using var noise = new Bitmap(160, 160);
        for (int x = 0; x < 160; x++)
            for (int y = 0; y < 160; y++)
                noise.SetPixel(x, y, rnd.Next(2) == 0 ? Color.FromArgb(rnd.Next(4, 13), 255, 255, 255) : Color.FromArgb(rnd.Next(4, 16), 0, 0, 0));
        using var tb = new TextureBrush(noise);
        g.FillRectangle(tb, 0, 0, w, h);
        return background;
    }

    private static void Glow(Graphics g, RectangleF r, Color c)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(r);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = c,
            SurroundColors = new[] { Color.FromArgb(0, c) },
            FocusScales = new PointF(0.1f, 0.1f),
        };
        g.FillPath(brush, path);
    }

    private void Pill(Graphics g, RectangleF r, string text, bool primary, Hit id)
    {
        float h = Hov(id);
        if (pressed == id && hover == id) r.Inflate(-r.Width * 0.0075f, -r.Height * 0.0075f - 0.5f * S); // scale ≈ 0.985
        using var path = Theme.Round(r, r.Height / 2);
        if (primary)
        {
            Fill(g, path, Mix(Theme.Action, Color.White, h));
        }
        else
        {
            Fill(g, path, Mix(Color.FromArgb(16, 255, 255, 255), Color.FromArgb(30, 255, 255, 255), h));
            Stroke(g, path, Mix(Theme.Line, Theme.LineStrong, h));
        }
        Txt(g, text, F(13.5f, true), r, primary ? Theme.ActionInk : Theme.Text, StringAlignment.Center, StringAlignment.Center, false, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImageUnscaled(Background(), 0, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        la = appearT;
        g.TranslateTransform(0, (1 - appearT) * 10 * S);
        PaintBase(g);
        g.ResetTransform();

        if (modalT > 0.002f) PaintModal(g);
        if (menuT > 0.002f) PaintMenu(g);
        la = 1;
    }

    private void PaintBase(Graphics g)
    {
        // title, version, ⋯
        var fTitle = F(20, true);
        Txt(g, "PhoneSpeaker", fTitle, rTitle, Theme.Text);
        float tw = MeasureW("PhoneSpeaker", fTitle);
        Txt(g, Updater.CurrentVersion, F(12), new RectangleF(rTitle.X + tw + 8 * S, rTitle.Y + 8 * S, 80 * S, 16 * S), Theme.Dim);

        float hm = Math.Max(Hov(Hit.More), menuT);
        using (var path = Theme.Round(rMore, rMore.Height / 2))
        {
            Fill(g, path, Mix(Color.FromArgb(16, 255, 255, 255), Color.FromArgb(32, 255, 255, 255), hm));
            Stroke(g, path, Mix(Theme.Line, Theme.LineStrong, hm));
        }
        using (var dot = new SolidBrush(A(Theme.Text)))
        {
            float cx = rMore.X + rMore.Width / 2, cyy = rMore.Y + rMore.Height / 2, rr = 1.6f * S;
            for (int i = -1; i <= 1; i++) g.FillEllipse(dot, cx + i * 5 * S - rr, cyy - rr, 2 * rr, 2 * rr);
        }

        // status
        var (stText, dotColor) = Status();
        using (var b = new SolidBrush(A(dotColor)))
            g.FillEllipse(b, rStatus.X, rStatus.Y + 5.5f * S, 8 * S, 8 * S);
        Txt(g, stText, F(13.5f), new RectangleF(rStatus.X + 18 * S, rStatus.Y, rStatus.Width - 18 * S, rStatus.Height + 4 * S),
            error ? Color.FromArgb(255, 160, 140) : Theme.Ink2, wrap: true);

        // glass card
        using (var path = Theme.Round(rCard, 24 * S))
        {
            Fill(g, path, Theme.Glass);
            Stroke(g, path, Theme.Line);
        }
        using (var pen = new Pen(A(Color.FromArgb(14, 255, 255, 255))))
            g.DrawLine(pen, rCard.X + 24 * S, rCard.Y + 1, rCard.Right - 24 * S, rCard.Y + 1);

        // QR tile
        using (var path = Theme.Round(rTile, 16 * S))
        {
            if (qrImage != null)
            {
                Fill(g, path, Color.White);
                var st = g.Save();
                g.SetClip(path);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (la >= 0.999f) g.DrawImage(qrImage, rTile);
                else
                {
                    using var ia = new System.Drawing.Imaging.ImageAttributes();
                    ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = la });
                    g.DrawImage(qrImage, Rectangle.Round(rTile), 0, 0, qrImage.Width, qrImage.Height, GraphicsUnit.Pixel, ia);
                }
                g.Restore(st);
            }
            else
            {
                Fill(g, path, Color.FromArgb(9, 255, 255, 255));
                using var pen = new Pen(A(Theme.Line)) { DashStyle = DashStyle.Dash };
                g.DrawPath(pen, path);
                Txt(g, error ? "QR-коду немає" : "Готую QR-код…", F(13), rTile, Theme.Dim, StringAlignment.Center, StringAlignment.Center);
            }
        }

        Txt(g, "Відскануй камерою телефона", F(15, true), rCaption, Theme.Text, StringAlignment.Center);
        bool copied = copiedAt != DateTime.MinValue;
        Txt(g, copied ? "Посилання скопійовано" : url, F(12), rUrl,
            copied ? Theme.Ok : Mix(Theme.Dim, Theme.Ink2, Hov(Hit.Url)), StringAlignment.Center, ellipsis: true);

        // «Підключити інший пристрій»
        float hd = Hov(Hit.Devices);
        using (var path = Theme.Round(rDevices, 16 * S))
        {
            Fill(g, path, Mix(Color.FromArgb(14, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), hd));
            Stroke(g, path, Mix(Color.FromArgb(28, 255, 255, 255), Theme.LineStrong, hd));
        }
        var circle = new RectangleF(rDevices.X + 14 * S, rDevices.Y + (rDevices.Height - 32 * S) / 2, 32 * S, 32 * S);
        using (var cb = new SolidBrush(A(Color.FromArgb(20, 255, 255, 255)))) g.FillEllipse(cb, circle);
        Txt(g, GlyphTv, Glyphs(16), circle, Theme.Text, StringAlignment.Center, StringAlignment.Center);
        float tx = circle.Right + 12 * S, twd = rDevices.Right - 40 * S - tx;
        Txt(g, "Підключити інший пристрій", F(13.5f, true), new RectangleF(tx, rDevices.Y + 11 * S, twd, 20 * S), Theme.Text, ellipsis: true);
        Txt(g, "Телевізор, ноутбук, планшет", F(11.5f), new RectangleF(tx, rDevices.Y + 31 * S, twd, 18 * S), Theme.Dim, ellipsis: true);
        Txt(g, GlyphChevron, Glyphs(12), new RectangleF(rDevices.Right - 34 * S + hd * 2 * S, rDevices.Y, 22 * S, rDevices.Height),
            Mix(Theme.Ink2, Theme.Text, hd), StringAlignment.Center, StringAlignment.Center);

        Txt(g, Hint, F(12.5f), new RectangleF(rHint.X, rHint.Y, rHint.Width, rHint.Height + 4 * S), Theme.Dim, wrap: true);

        Pill(g, rHide, "Сховати в трей", true, Hit.Hide);
        Pill(g, rCopy, copied ? "Скопійовано" : "Скопіювати посилання", false, Hit.Copy);
    }

    private void PaintModal(Graphics g)
    {
        float t = modalT;
        la = 1;
        using (var scrim = new SolidBrush(Color.FromArgb((int)(165 * t), 0, 0, 0)))
            g.FillRectangle(scrim, ClientRectangle);

        la = t;
        float scale = 0.96f + 0.04f * t;
        var c = new PointF(rModal.X + rModal.Width / 2, rModal.Y + rModal.Height / 2);
        g.TranslateTransform(c.X, c.Y + (1 - t) * 14 * S);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-c.X, -c.Y);

        Shadow(g, rModal, 24 * S, t);
        using (var path = Theme.Round(rModal, 24 * S))
        {
            Fill(g, path, Color.FromArgb(255, 20, 21, 25));
            Stroke(g, path, Theme.LineStrong);
        }
        float mpad = 22 * S, x = rModal.X + mpad, y = rModal.Y + mpad, inner = rModal.Width - 2 * mpad;
        Txt(g, "Інші пристрої", F(17, true), new RectangleF(x, y, inner, 26 * S), Theme.Text);
        y += 26 * S + 14 * S;
        float ix = x;
        foreach (var glyph in new[] { GlyphPhone, GlyphTablet, GlyphTv, GlyphLaptop })
        {
            Txt(g, glyph, Glyphs(22), new RectangleF(ix, y, 30 * S, 28 * S), Color.FromArgb(214, 214, 211), StringAlignment.Near, StringAlignment.Center);
            ix += 38 * S;
        }
        y += 28 * S + 14 * S;
        foreach (var text in ModalText)
        {
            float th = MeasureH(text, F(13), inner);
            Txt(g, text, F(13), new RectangleF(x, y, inner, th + 4 * S), Theme.Ink2, wrap: true);
            y += th + 10 * S;
        }
        Pill(g, rModalOk, "Зрозуміло", true, Hit.ModalOk);
        g.ResetTransform();
    }

    private void PaintMenu(Graphics g)
    {
        float t = menuT;
        la = t;
        g.TranslateTransform(0, -(1 - t) * 8 * S);
        Shadow(g, rMenu, 16 * S, t * 0.8f);
        using (var path = Theme.Round(rMenu, 16 * S))
        {
            Fill(g, path, Color.FromArgb(255, 20, 21, 25));
            Stroke(g, path, Theme.LineStrong);
        }
        MenuItem(g, rMenuLog, "Відкрити журнал", Hit.MenuLog, Theme.Text);
        MenuItem(g, rMenuRemove, "Видалити з ПК…", Hit.MenuRemove, Color.FromArgb(255, 138, 110));
        using (var pen = new Pen(A(Theme.Line)))
        {
            float sy = (rMenuRemove.Bottom + rMenuQuit.Top) / 2;
            g.DrawLine(pen, rMenu.X + 14 * S, sy, rMenu.Right - 14 * S, sy);
        }
        MenuItem(g, rMenuQuit, "Вийти", Hit.MenuQuit, Theme.Text);
        g.ResetTransform();
    }

    private void MenuItem(Graphics g, RectangleF r, string text, Hit id, Color color)
    {
        float h = Hov(id);
        if (h > 0.01f)
        {
            using var path = Theme.Round(r, 10 * S);
            Fill(g, path, Color.FromArgb((int)(20 * h), 255, 255, 255));
        }
        Txt(g, text, F(13.5f), new RectangleF(r.X + 12 * S, r.Y, r.Width - 24 * S, r.Height), color, StringAlignment.Near, StringAlignment.Center);
    }

    // ---------- mouse & keys ----------
    private Hit HitTest(Point p)
    {
        if (menuTarget > 0)
        {
            if (rMenuLog.Contains(p)) return Hit.MenuLog;
            if (rMenuRemove.Contains(p)) return Hit.MenuRemove;
            if (rMenuQuit.Contains(p)) return Hit.MenuQuit;
            if (rMore.Contains(p)) return Hit.More;
            return rMenu.Contains(p) ? Hit.None : Hit.MenuOutside;
        }
        if (modalTarget > 0) return rModalOk.Contains(p) ? Hit.ModalOk : rModal.Contains(p) ? Hit.None : Hit.ModalOutside;
        if (rDevices.Contains(p)) return Hit.Devices;
        if (rHide.Contains(p)) return Hit.Hide;
        if (rCopy.Contains(p) && url.Length > 0) return Hit.Copy;
        if (rMore.Contains(p)) return Hit.More;
        if (rUrl.Contains(p) && url.Length > 0) return Hit.Url;
        return Hit.None;
    }

    private void SetHover(Hit h)
    {
        if (h == hover) return;
        hover = h;
        if (h != Hit.None && !hoverAmt.ContainsKey(h)) hoverAmt[h] = 0;
        Cursor = h is Hit.None or Hit.ModalOutside or Hit.MenuOutside ? Cursors.Default : Cursors.Hand;
        tip.SetToolTip(this, h switch
        {
            Hit.Url => "Натисни, щоб скопіювати. Посилання містить секретний ключ — не пересилай його стороннім.",
            _ => "",
        });
        StartAnim();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(HitTest(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(Hit.None);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        pressed = HitTest(e.Location);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var was = pressed;
        pressed = Hit.None;
        Invalidate();
        if (e.Button != MouseButtons.Left || was == Hit.None || HitTest(e.Location) != was) return;
        switch (was)
        {
            case Hit.Hide: HideToTray(); break;
            case Hit.Copy:
            case Hit.Url: CopyLink(); break;
            case Hit.Devices: SetLayer(modal: true); break;
            case Hit.ModalOk:
            case Hit.ModalOutside: SetLayer(modal: false); break;
            case Hit.More: SetLayer(menu: menuTarget == 0); break;
            case Hit.MenuOutside: SetLayer(menu: false); break;
            case Hit.MenuLog: SetLayer(menu: false); OpenLog(); break;
            case Hit.MenuRemove: SetLayer(menu: false); UninstallRequested?.Invoke(); break;
            case Hit.MenuQuit: SetLayer(menu: false); Close(); break;
        }
    }

    private void SetLayer(bool? modal = null, bool? menu = null)
    {
        if (modal.HasValue) modalTarget = modal.Value ? 1 : 0;
        if (menu.HasValue) menuTarget = menu.Value ? 1 : 0;
        SetHover(HitTest(PointToClient(MousePosition)));
        StartAnim();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (menuTarget > 0 && keyData == Keys.Escape) { SetLayer(menu: false); return true; }
        if (modalTarget > 0 && (keyData == Keys.Escape || keyData == Keys.Enter)) { SetLayer(modal: false); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CopyLink()
    {
        if (url.Length == 0) return;
        try { Clipboard.SetText(url); copiedAt = DateTime.Now; Invalidate(); } catch { /* clipboard busy */ }
    }

    private static void OpenLog()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Log.FilePath) { UseShellExecute = true }); }
        catch { /* ignore */ }
    }

    // ---------- public API ----------
    public void HideToTray()
    {
        IsHiddenInTray = true;
        modalTarget = modalT = menuTarget = menuT = 0;
        Hide();
        if (!trayHintShown)
        {
            trayHintShown = true;
            tray.ShowBalloonTip(3000, "PhoneSpeaker працює", "Значок біля годинника — подвійний клік, щоб відкрити.", ToolTipIcon.Info);
        }
    }

    private void ShowFromTray()
    {
        IsHiddenInTray = false;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        Appear();
    }

    private void Ui(Action a)
    {
        if (IsDisposed) return;
        if (InvokeRequired) BeginInvoke(a);
        else a();
    }

    public void SetState(string text) => Ui(() =>
    {
        stateText = text;
        error = text.StartsWith("❌");
        DoLayout();
        Invalidate();
    });

    public void CloseFromAnyThread() => Ui(Close);

    public bool IsHiddenInTray { get; private set; }

    public void SetQr(string link, Image image) => Ui(() =>
    {
        url = link;
        qrImage = image;
        tray.Text = "PhoneSpeaker — працює";
        DoLayout();
        Invalidate();
    });

    /// The full log lives in a file (⋯ → «Відкрити журнал»).
    public void AppendLog(string line) { }

    public void Notify(string title, string text) => Ui(() => tray.ShowBalloonTip(3000, title, text, ToolTipIcon.Info));
}

/// Small window for the elevated setup / uninstall steps.
internal sealed class TaskForm : Form
{
    private readonly TextBox log;
    private readonly Button close;

    private TaskForm(string title)
    {
        Text = title;
        Icon = AppIcon.Get();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Font = new Font(Theme.FontFamily, 10F);
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(520, 340);
        HandleCreated += (_, _) => Theme.DarkTitleBar(Handle, Theme.Back);

        log = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BackColor = Theme.Panel,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None,
        };
        close = Theme.MakeButton("Закрити", primary: true);
        close.Enabled = false;
        close.Click += (_, _) => Close();
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(12), FlowDirection = FlowDirection.RightToLeft };
        bottom.Controls.Add(close);
        var pad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 0) };
        pad.Controls.Add(log);
        Controls.Add(pad);
        Controls.Add(bottom);
    }

    /// Shows the window, runs work on a background thread and returns its exit code.
    public static int Run(string title, Func<int> work)
    {
        var form = new TaskForm(title);
        int code = 1;
        Log.Attach(line => form.Ui(() => form.log.AppendText(line + Environment.NewLine)));
        Log.Asker = q => (bool)form.Invoke(() =>
            MessageBox.Show(form, q, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
        form.Shown += (_, _) =>
        {
            var t = new Thread(() =>
            {
                try { code = work(); }
                catch (Exception ex) { Log.Write("Помилка: " + ex.Message); code = 1; }
                form.Ui(() =>
                {
                    form.close.Enabled = true;
                    if (code == 0)
                    {
                        var timer = new System.Windows.Forms.Timer { Interval = 2500 };
                        timer.Tick += (_, _) => { timer.Stop(); form.Close(); };
                        timer.Start();
                    }
                });
            });
            t.SetApartmentState(ApartmentState.MTA);
            t.IsBackground = true;
            t.Start();
        };
        Application.Run(form);
        return code;
    }

    private void Ui(Action a)
    {
        if (IsDisposed) return;
        if (InvokeRequired) BeginInvoke(a);
        else a();
    }
}
