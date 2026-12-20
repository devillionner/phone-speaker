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
    private static readonly string FilePath =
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
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var body = RoundRect(new Rectangle(8, 1, 16, 30), 4);
            g.FillPath(new SolidBrush(Color.FromArgb(40, 40, 40)), body);
            g.FillRectangle(new SolidBrush(Color.FromArgb(46, 125, 50)), 10, 4, 12, 22);
            g.FillPolygon(Brushes.White, new[] { new Point(14, 10), new Point(14, 20), new Point(20, 15) });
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

internal static class Theme
{
    public static readonly Color Back = Color.FromArgb(24, 24, 24);
    public static readonly Color Panel = Color.FromArgb(36, 36, 36);
    public static readonly Color Text = Color.FromArgb(230, 230, 230);
    public static readonly Color Dim = Color.FromArgb(160, 160, 160);
    public static readonly Color Green = Color.FromArgb(46, 125, 50);

    public static Button MakeButton(string text, bool primary = false) => new()
    {
        Text = text,
        AutoSize = true,
        FlatStyle = FlatStyle.Flat,
        BackColor = primary ? Green : Panel,
        ForeColor = Color.White,
        Padding = new Padding(10, 4, 10, 4),
        Margin = new Padding(0, 0, 8, 0),
        Cursor = Cursors.Hand,
    };
}

/// Main window: QR code, link, status and log; lives in the tray when minimized.
internal sealed class MainForm : Form
{
    private readonly PictureBox qr;
    private readonly LinkLabel link;
    private readonly Label state;
    private readonly TextBox log;
    private readonly NotifyIcon tray;
    private bool trayHintShown;
    private string url = "";

    public event Action? UninstallRequested;

    public MainForm()
    {
        Text = "PhoneSpeaker";
        Icon = AppIcon.Get();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Font = new Font("Segoe UI", 10F);
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(460, 700);
        MinimumSize = new Size(420, 560);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(16),
            BackColor = Theme.Back,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // title
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // state
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 290));  // qr
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // link
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // hint
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // log
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // buttons

        var title = new Label
        {
            Text = "📺 Екран і звук на айфон",
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6),
        };
        state = new Label
        {
            Text = "Запускаю…",
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            ForeColor = Theme.Text,
            Margin = new Padding(0, 0, 0, 8),
        };
        qr = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Theme.Back,
        };
        link = new LinkLabel
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            LinkColor = Color.SkyBlue,
            ActiveLinkColor = Color.White,
            Margin = new Padding(0, 6, 0, 0),
        };
        link.LinkClicked += (_, _) =>
        {
            if (url.Length == 0) return;
            try { Clipboard.SetText(url); Log.Write("Посилання скопійовано."); } catch { /* ignore */ }
        };
        var hint = new Label
        {
            Text = "Наведи камеру айфона на QR-код (айфон і ноутбук — в одній Wi‑Fi мережі).\n" +
                   "Перетягни вікно мишкою за правий край екрана — і воно з'явиться на айфоні.",
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            ForeColor = Theme.Dim,
            Margin = new Padding(0, 8, 0, 8),
        };
        log = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BackColor = Theme.Panel,
            ForeColor = Theme.Dim,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9F),
        };

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        var hide = Theme.MakeButton("Сховати в трей", primary: true);
        hide.Click += (_, _) => HideToTray();
        var remove = Theme.MakeButton("Видалити з ПК…");
        remove.Click += (_, _) => UninstallRequested?.Invoke();
        var quit = Theme.MakeButton("Вийти");
        quit.Click += (_, _) => Close();
        buttons.Controls.AddRange(new Control[] { hide, remove, quit });

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(state, 0, 1);
        layout.Controls.Add(qr, 0, 2);
        layout.Controls.Add(link, 0, 3);
        layout.Controls.Add(hint, 0, 4);
        layout.Controls.Add(log, 0, 5);
        layout.Controls.Add(buttons, 0, 6);
        Controls.Add(layout);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Показати PhoneSpeaker", null, (_, _) => ShowFromTray());
        menu.Items.Add("Вийти", null, (_, _) => Close());
        tray = new NotifyIcon { Icon = AppIcon.Get(), Text = "PhoneSpeaker", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => ShowFromTray();

        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) HideToTray(); };
        FormClosing += (_, _) =>
        {
            tray.Visible = false;
            ExitHooks.RunAll();
        };

        Log.Asker = q => (bool)Invoke(() =>
            MessageBox.Show(this, q, "PhoneSpeaker", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
    }

    private void HideToTray()
    {
        Hide();
        if (!trayHintShown)
        {
            trayHintShown = true;
            tray.ShowBalloonTip(3000, "PhoneSpeaker працює", "Значок біля годинника — подвійний клік, щоб відкрити.", ToolTipIcon.Info);
        }
    }

    private void ShowFromTray()
    {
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

    public void SetState(string text) => Ui(() => state.Text = text);

    public void CloseFromAnyThread() => Ui(Close);

    public void SetQr(string address, Image image) => Ui(() =>
    {
        url = address;
        qr.Image = image;
        link.Text = address + "   (клік — скопіювати)";
        tray.Text = "PhoneSpeaker — працює";
    });

    public void AppendLog(string line) => Ui(() =>
    {
        log.AppendText(line + Environment.NewLine);
        if (log.Lines.Length > 400) log.Lines = log.Lines.Skip(200).ToArray();
    });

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
        Font = new Font("Segoe UI", 10F);
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(520, 340);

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
