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
            Padding = new Padding(0, 4, 0, 4),
        };
        return m;
    }
}

/// Main window: one glass card with the QR code, a status line and two buttons. Drawn by hand (Work OS style).
internal sealed class MainForm : Form
{
    private enum Hit { None, Hide, Copy, More, Url, Devices, ModalOk, ModalOutside }

    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip moreMenu;
    private readonly ToolTip tip = new();
    private Bitmap? noise;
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
    private RectangleF rTitle, rStatus, rCard, rTile, rCaption, rUrl, rDevices, rHint, rHide, rCopy, rMore, rModal, rModalOk;
    private bool modal;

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
        DoLayout();

        moreMenu = Theme.MakeMenu();
        moreMenu.Items.Add("Відкрити журнал", null, (_, _) => OpenLog());
        var remove = new ToolStripMenuItem("Видалити з ПК…", null, (_, _) => UninstallRequested?.Invoke()) { Tag = "danger" };
        moreMenu.Items.Add(remove);
        moreMenu.Items.Add(new ToolStripSeparator());
        moreMenu.Items.Add("Вийти", null, (_, _) => Close());

        var menu = Theme.MakeMenu();
        menu.Items.Add("Показати PhoneSpeaker", null, (_, _) => ShowFromTray());
        menu.Items.Add("Скопіювати посилання", null, (_, _) => CopyLink());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Вийти", null, (_, _) => Close());
        tray = new NotifyIcon { Icon = AppIcon.Get(), Text = "PhoneSpeaker", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => ShowFromTray();

        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) =>
        {
            int v = Viewers?.Invoke() ?? 0;
            bool copyBack = copiedAt != DateTime.MinValue && DateTime.Now - copiedAt > TimeSpan.FromSeconds(2);
            if (copyBack) copiedAt = DateTime.MinValue;
            if (v != lastViewers || copyBack) { lastViewers = v; Invalidate(); }
        };
        timer.Start();

        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) HideToTray(); };
        FormClosing += (_, _) =>
        {
            timer.Stop();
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
        noise?.Dispose();
        noise = null;
        DoLayout();
        Invalidate();
    }

    // ---------- fonts & text ----------
    private Font F(float px, FontStyle style = FontStyle.Regular) => new(Theme.FontFamily, px * S, style, GraphicsUnit.Pixel);

    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;

    private float Measure(string text, float px, float width, FontStyle style = FontStyle.Regular)
    {
        using var f = F(px, style);
        return TextRenderer.MeasureText(text, f, new Size((int)width, int.MaxValue), Wrap).Height;
    }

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

    private static readonly string IconFont =
        System.Drawing.FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    private const string GlyphPhone = "\uE8EA", GlyphTablet = "\uE70A", GlyphTv = "\uE7F4", GlyphLaptop = "\uE7F8", GlyphChevron = "\uE76C";
    private Font Glyphs(float px) => new(IconFont, px * S, FontStyle.Regular, GraphicsUnit.Pixel);

    private static readonly string[] ModalText =
    {
        "Підходить будь-який пристрій із браузером: Android, iPad, телевізор, інший комп'ютер.",
        "Немає камери? Натисни «Скопіювати посилання» і відкрий його в браузері на тому пристрої.",
        "Пристрій має бути в тій самій Wi‑Fi мережі, що й цей ноутбук.",
    };

    private const string Hint = "Перетягни вікно за правий край екрана — воно з'явиться на телефоні разом зі звуком.";

    private void DoLayout()
    {
        S = DeviceDpi / 96f;
        float pad = 24 * S, w = W * S, inner = w - 2 * pad;
        float y = 22 * S;
        rTitle = new RectangleF(pad, y, inner - 40 * S, 28 * S);
        rMore = new RectangleF(w - pad - 32 * S, y - 2 * S, 32 * S, 32 * S);
        y += 34 * S;

        float statusH = Math.Max(18 * S, Measure(Status().text, 13.5f, inner - 18 * S));
        rStatus = new RectangleF(pad, y, inner, statusH);
        y += statusH + 18 * S;

        float tile = 232 * S, cardPad = 22 * S;
        float cardTop = y;
        rTile = new RectangleF((w - tile) / 2, cardTop + cardPad, tile, tile);
        float cy = rTile.Bottom + 18 * S;
        rCaption = new RectangleF(pad + cardPad, cy, inner - 2 * cardPad, 20 * S);
        cy += 24 * S;
        rUrl = new RectangleF(pad + cardPad, cy, inner - 2 * cardPad, 16 * S);
        cy += 16 * S + cardPad;
        rCard = new RectangleF(pad, cardTop, inner, cy - cardTop);
        y = rCard.Bottom + 10 * S;

        rDevices = new RectangleF(pad, y, inner, 58 * S);
        y = rDevices.Bottom + 16 * S;

        float hintH = Measure(Hint, 12.5f, inner);
        rHint = new RectangleF(pad, y, inner, hintH);
        y += hintH + 20 * S;

        float gap = 10 * S, bw = (inner - gap) / 2, bh = 42 * S;
        rHide = new RectangleF(pad, y, bw, bh);
        rCopy = new RectangleF(pad + bw + gap, y, bw, bh);
        y += bh + 24 * S;

        var size = new Size((int)Math.Ceiling(w), (int)Math.Ceiling(y));
        if (ClientSize != size) ClientSize = size;
    }

    // ---------- painting ----------
    private Bitmap Noise()
    {
        if (noise != null) return noise;
        var rnd = new Random(7);
        noise = new Bitmap(160, 160);
        for (int x = 0; x < 160; x++)
            for (int y = 0; y < 160; y++)
            {
                int v = rnd.Next(256);
                noise.SetPixel(x, y, v > 128 ? Color.FromArgb(rnd.Next(4, 13), 255, 255, 255) : Color.FromArgb(rnd.Next(4, 16), 0, 0, 0));
            }
        return noise;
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
        bool hot = hover == id, down = pressed == id && hot;
        if (down) r.Inflate(-1.5f * S, -1.5f * S);
        using var path = Theme.Round(r, r.Height / 2);
        if (primary)
        {
            using var b = new SolidBrush(hot ? Color.White : Theme.Action);
            g.FillPath(b, path);
        }
        else
        {
            using var b = new SolidBrush(hot ? Color.FromArgb(28, 255, 255, 255) : Theme.Raised);
            g.FillPath(b, path);
            using var pen = new Pen(hot ? Theme.LineStrong : Theme.Line, 1);
            g.DrawPath(pen, path);
        }
        using var f = F(13.5f, FontStyle.Bold);
        TextRenderer.DrawText(g, text, f, Rectangle.Round(r), primary ? Theme.ActionInk : Theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Field);
        float w = ClientSize.Width, h = ClientSize.Height;

        // «Аврора»: синє світло в темряві + зерно
        Glow(g, new RectangleF(-0.55f * w, -0.45f * h, 1.7f * w, 1.0f * h), Color.FromArgb(105, 38, 78, 255));
        Glow(g, new RectangleF(0.35f * w, 0.55f * h, 1.1f * w, 0.8f * h), Color.FromArgb(38, 70, 120, 255));
        using (var tb = new TextureBrush(Noise())) g.FillRectangle(tb, 0, 0, w, h);

        // title + ⋯
        using (var f = F(20, FontStyle.Bold))
            TextRenderer.DrawText(g, "PhoneSpeaker", f, Point.Round(rTitle.Location), Theme.Text, TextFormatFlags.NoPadding);
        using (var f = F(20, FontStyle.Bold))
        {
            var tw = TextRenderer.MeasureText(g, "PhoneSpeaker", f, Size.Empty, TextFormatFlags.NoPadding).Width;
            using var fv = F(12);
            TextRenderer.DrawText(g, Updater.CurrentVersion, fv, new Point((int)(rTitle.X + tw + 8 * S), (int)(rTitle.Y + 8 * S)), Theme.Dim, TextFormatFlags.NoPadding);
        }
        using (var path = Theme.Round(rMore, rMore.Height / 2))
        {
            using var b = new SolidBrush(hover == Hit.More ? Color.FromArgb(28, 255, 255, 255) : Theme.Raised);
            g.FillPath(b, path);
            using var pen = new Pen(hover == Hit.More ? Theme.LineStrong : Theme.Line);
            g.DrawPath(pen, path);
            using var dot = new SolidBrush(Theme.Text);
            float cx = rMore.X + rMore.Width / 2, cyy = rMore.Y + rMore.Height / 2, rr = 1.6f * S;
            for (int i = -1; i <= 1; i++) g.FillEllipse(dot, cx + i * 5 * S - rr, cyy - rr, 2 * rr, 2 * rr);
        }

        // status: coloured dot + text
        var (stText, dotColor) = Status();
        using (var b = new SolidBrush(dotColor))
            g.FillEllipse(b, rStatus.X, rStatus.Y + 6 * S, 8 * S, 8 * S);
        using (var f = F(13.5f))
            TextRenderer.DrawText(g, stText, f, Rectangle.Round(new RectangleF(rStatus.X + 18 * S, rStatus.Y, rStatus.Width - 18 * S, rStatus.Height + 4 * S)),
                error ? Color.FromArgb(255, 160, 140) : Theme.Ink2, Wrap);

        // glass card
        using (var path = Theme.Round(rCard, 24 * S))
        {
            using var b = new SolidBrush(Theme.Glass);
            g.FillPath(b, path);
            using var pen = new Pen(Theme.Line);
            g.DrawPath(pen, path);
        }
        using (var pen = new Pen(Color.FromArgb(14, 255, 255, 255)))
            g.DrawLine(pen, rCard.X + 24 * S, rCard.Y + 1, rCard.Right - 24 * S, rCard.Y + 1);   // top highlight

        // QR tile
        using (var path = Theme.Round(rTile, 16 * S))
        {
            if (qrImage != null)
            {
                using var b = new SolidBrush(Color.White);
                g.FillPath(b, path);
                var st = g.Save();
                g.SetClip(path);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(qrImage, rTile);
                g.Restore(st);
            }
            else
            {
                using var b = new SolidBrush(Color.FromArgb(9, 255, 255, 255));
                g.FillPath(b, path);
                using var pen = new Pen(Theme.Line) { DashStyle = DashStyle.Dash };
                g.DrawPath(pen, path);
                using var f = F(13);
                TextRenderer.DrawText(g, error ? "QR-коду немає" : "Готую QR-код…", f, Rectangle.Round(rTile), Theme.Dim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        using (var f = F(15, FontStyle.Bold))
            TextRenderer.DrawText(g, "Відскануй камерою телефона", f, Rectangle.Round(rCaption), Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        string urlText = copiedAt != DateTime.MinValue ? "Посилання скопійовано ✓" : url.Length > 0 ? url : "";
        using (var f = F(12))
            TextRenderer.DrawText(g, urlText, f, Rectangle.Round(rUrl),
                copiedAt != DateTime.MinValue ? Theme.Ok : hover == Hit.Url ? Theme.Ink2 : Theme.Dim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // «Підключити інший пристрій» — row that opens the help
        using (var path = Theme.Round(rDevices, 16 * S))
        {
            bool hot = hover == Hit.Devices && !modal;
            using var b = new SolidBrush(hot ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(15, 255, 255, 255));
            g.FillPath(b, path);
            using var pen = new Pen(hot ? Theme.LineStrong : Color.FromArgb(30, 255, 255, 255));
            g.DrawPath(pen, path);
            var circle = new RectangleF(rDevices.X + 14 * S, rDevices.Y + (rDevices.Height - 32 * S) / 2, 32 * S, 32 * S);
            using var cb = new SolidBrush(Color.FromArgb(20, 255, 255, 255));
            g.FillEllipse(cb, circle);
            using (var fi = Glyphs(16))
                TextRenderer.DrawText(g, GlyphTv, fi, Rectangle.Round(circle), Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            float tx = circle.Right + 12 * S, tw2 = rDevices.Right - 36 * S - tx;
            using (var f1 = F(13.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, "Підключити інший пристрій", f1, Rectangle.Round(new RectangleF(tx, rDevices.Y + 11 * S, tw2, 20 * S)), Theme.Text,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            using (var f2 = F(11.5f))
                TextRenderer.DrawText(g, "Телевізор, ноутбук, планшет", f2, Rectangle.Round(new RectangleF(tx, rDevices.Y + 31 * S, tw2, 18 * S)), Theme.Dim,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            using (var fc = Glyphs(12))
                TextRenderer.DrawText(g, GlyphChevron, fc, Rectangle.Round(new RectangleF(rDevices.Right - 34 * S, rDevices.Y, 22 * S, rDevices.Height)),
                    hot ? Theme.Text : Theme.Ink2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        using (var f = F(12.5f))
            TextRenderer.DrawText(g, Hint, f, Rectangle.Round(new RectangleF(rHint.X, rHint.Y, rHint.Width, rHint.Height + 4 * S)), Theme.Dim, Wrap);

        Pill(g, rHide, "Сховати в трей", true, Hit.Hide);
        Pill(g, rCopy, copiedAt != DateTime.MinValue ? "Скопійовано ✓" : "Скопіювати посилання", false, Hit.Copy);

        if (modal) PaintModal(g);
    }

    private void PaintModal(Graphics g)
    {
        using (var scrim = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
            g.FillRectangle(scrim, ClientRectangle);

        float pad = 22 * S, w = ClientSize.Width - 2 * 24 * S, inner = w - 2 * pad;
        float h = pad + 24 * S + 14 * S + 30 * S + 12 * S;
        foreach (var t in ModalText) h += Measure(t, 13, inner) + 10 * S;
        h += 8 * S + 42 * S + pad;
        rModal = new RectangleF(24 * S, (ClientSize.Height - h) / 2, w, h);

        using (var path = Theme.Round(rModal, 24 * S))
        {
            using var b = new SolidBrush(Color.FromArgb(246, 20, 21, 25));
            g.FillPath(b, path);
            using var pen = new Pen(Theme.LineStrong);
            g.DrawPath(pen, path);
        }
        float x = rModal.X + pad, y = rModal.Y + pad;
        using (var ft = F(17, FontStyle.Bold))
            TextRenderer.DrawText(g, "Інші пристрої", ft, new Point((int)x, (int)y), Theme.Text, TextFormatFlags.NoPadding);
        y += 24 * S + 14 * S;
        using (var fi = Glyphs(22))
        {
            float ix = x;
            foreach (var glyph in new[] { GlyphPhone, GlyphTablet, GlyphTv, GlyphLaptop })
            {
                TextRenderer.DrawText(g, glyph, fi, new Point((int)ix, (int)y), Color.FromArgb(214, 214, 211), TextFormatFlags.NoPadding);
                ix += 36 * S;
            }
        }
        y += 30 * S + 12 * S;
        using (var fb = F(13))
        {
            foreach (var t in ModalText)
            {
                float th = Measure(t, 13, inner);
                TextRenderer.DrawText(g, t, fb, Rectangle.Round(new RectangleF(x, y, inner, th + 4 * S)), Theme.Ink2, Wrap);
                y += th + 10 * S;
            }
        }
        y += 8 * S;
        rModalOk = new RectangleF(x, y, inner, 42 * S);
        Pill(g, rModalOk, "Зрозуміло", true, Hit.ModalOk);
    }

    // ---------- mouse ----------
    private Hit HitTest(Point p)
    {
        if (modal) return rModalOk.Contains(p) ? Hit.ModalOk : rModal.Contains(p) ? Hit.None : Hit.ModalOutside;
        if (rDevices.Contains(p)) return Hit.Devices;
        if (rHide.Contains(p)) return Hit.Hide;
        if (rCopy.Contains(p) && url.Length > 0) return Hit.Copy;
        if (rMore.Contains(p)) return Hit.More;
        if (rUrl.Contains(p) && url.Length > 0) return Hit.Url;
        return Hit.None;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = HitTest(e.Location);
        if (h == hover) return;
        hover = h;
        Cursor = h == Hit.None || h == Hit.ModalOutside ? Cursors.Default : Cursors.Hand;
        tip.SetToolTip(this, h switch
        {
            Hit.Url => "Натисни, щоб скопіювати. Посилання містить секретний ключ — не пересилай його стороннім.",
            Hit.More => "Журнал, видалення, вихід",
            _ => "",
        });
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover == Hit.None) return;
        hover = Hit.None;
        Cursor = Cursors.Default;
        Invalidate();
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
            case Hit.Devices: modal = true; hover = Hit.None; Invalidate(); break;
            case Hit.ModalOk:
            case Hit.ModalOutside: CloseModal(); break;
            case Hit.Copy:
            case Hit.Url: CopyLink(); break;
            case Hit.More:
                moreMenu.Show(this, new Point((int)rMore.Right, (int)(rMore.Bottom + 6 * S)), ToolStripDropDownDirection.BelowLeft);
                break;
        }
    }

    private void CloseModal()
    {
        modal = false;
        hover = HitTest(PointToClient(MousePosition));
        Cursor = hover == Hit.None ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (modal && (keyData == Keys.Escape || keyData == Keys.Enter)) { CloseModal(); return true; }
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

    /// The full log lives in a file now (⋯ → «Відкрити журнал»).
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
