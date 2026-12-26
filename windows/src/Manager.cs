using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("DualWeChat Manager")]
[assembly: AssemblyDescription("微信 副号管理器")]
[assembly: AssemblyVersion("3.0.0.0")]

internal sealed partial class Manager : Form
{
    private const string Product = "DualWeChat";
    private static readonly Color Ink = Color.FromArgb(26, 39, 49);
    private static readonly Color Muted = Color.FromArgb(87, 103, 117);
    private static readonly Color Border = Color.FromArgb(221, 228, 233);
    private static readonly Color Accent = Color.FromArgb(0, 109, 147);
    private static readonly Color Pale = Color.FromArgb(228, 246, 253);
    private static readonly Color Surface = Color.FromArgb(245, 248, 250);

    private static readonly Color Rust = Color.FromArgb(172, 54, 45);
    private static readonly Color Light = Color.FromArgb(238, 242, 244);
    private static string Local(string dir) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), dir); }
    private readonly string portable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Product + ".exe");
    private readonly string archives = Local(@"DualLaunchers\DualWeChat\Backups");
    private readonly Installation package = new Installation(Local(@"Programs\DualWeChat"),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs));
    private ProfileBackups backups;
    private enum Page { Install, Icons, Storage }
    private Page page;
    private readonly Panel[] views = new Panel[3];
    private readonly Choice[] tabs = new Choice[3], cards = new Choice[10];
    private readonly Timer clock = new Timer { Interval = 3000 };
    private readonly ToolTip tips = new ToolTip { AutoPopDelay = 12000 };
    private readonly float scale;
    private Control host;
    private PictureBox badge, preview;
    private Label subtitle, running, notice, previewName, themeInfo;
    private Choice open, color, save, undo;
    private ProgressBar progress;
    private Bitmap original, tinted;
    private string key, savedKey;
    private bool dirty, busy, refreshing, started;
    private bool? alive;
    private DateTime lastCheck;
    private WeChatClient client;
    private string mode, activePath;

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

    [STAThread]
    private static void Main()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { using (var form = new Manager()) Application.Run(form); }
        catch (Exception error) { MessageBox.Show(error.Message, Product + " Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private int Px(int value) { return (int)Math.Round(scale * value); }
    private sealed class Sheet : Panel { public Sheet() { DoubleBuffered = true; } }
    private Manager()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Text = Product + " Manager";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.White;
        DoubleBuffered = true;
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size frame = SizeFromClientSize(Size.Empty);
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            scale = Math.Min(g.DpiX / 96f, Math.Min((area.Width - frame.Width - 24) / 760f,
                                                   (area.Height - frame.Height - 24) / 620f));
        ClientSize = new Size(Px(760), Px(620));
        SuspendLayout();
        host = this;
        badge = Art(28, 20, 62);
        Caption(Product, 104, 18, 188, 34, 24, true);
        running = Caption("正在检测", 302, 23, 118, 26, 13, true);
        running.TextAlign = ContentAlignment.MiddleCenter;
        subtitle = Caption("正在读取本机版本…", 105, 54, 485, 25, 14, false);
        open = ButtonAt("打开副号", 602, 29, 130, 44, Style.Primary, OpenApp);
        string[] names = { "安装与更新", "图标主题", "数据与卸载" };
        for (int i = 0; i < tabs.Length; i++)
        {
            int n = i;
            tabs[i] = ButtonAt(names[i], 30 + 233 * i, 103, 233, 41, Style.Tab, () => ShowPage((Page)n));
            tabs[i].BackColor = Light;
            views[i] = new Sheet { BackColor = Color.White, Visible = false };
            Place(views[i], 0, 155, 760, 402);
        }
        notice = Caption("", 28, 567, 704, 43, 14, false);
        notice.TextAlign = ContentAlignment.MiddleLeft;
        progress = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25, Visible = false };
        Place(progress, 28, 558, 704, 4);
        host = views[0]; BuildOverview();
        host = views[1]; BuildThemes();
        host = views[2]; BuildStorage();
        host = this;
        LoadThemes();
        ShowPage(Page.Install);
        ResumeLayout(false);
        Shown += delegate { started = true; RefreshStatus(true); clock.Start(); };
        Activated += delegate { if (started && !busy) RefreshStatus(true); };
        clock.Tick += delegate { RefreshStatus((DateTime.UtcNow - lastCheck).TotalSeconds >= 30); };
    }

    private PictureBox Art(int x, int y, int size)
    {
        var box = new PictureBox { AccessibleName = "图标预览" };
        Place(box, x, y, size, size);
        box.Paint += delegate(object sender, PaintEventArgs e)
        {
            if (original != null) DrawIconImage(e.Graphics, tinted ?? original, box.ClientRectangle);
        };
        return box;
    }

    private void ShowPage(Page next)
    {
        if (busy) return;
        page = next;
        for (int i = 0; i < views.Length; i++)
        {
            tabs[i].Mark((int)next == i);
            views[i].Visible = (int)next == i;
        }
        if (next == Page.Storage) LoadBackups();
        Hint();
    }

    private void Hint()
    {
        if (busy) return;
        if (page == Page.Icons)
            Tell(dirty ? "正在预览，点击「保存并应用」才会改变副号图标。" :
                "运行中的副号会实时换色。官方应用与已固定的快捷方式保持不变。");
        else if (alive == null && started)
            Tell("正在检查副号运行状态。若一直无法识别，请使用与微信相同的 Windows 用户和权限运行。");
        else if (page == Page.Storage)
            Tell("备份和恢复前请从托盘完全退出所有微信实例。卸载入口会保留本地数据。");
        else if (alive == true && package.Installed) Tell("更新或重新安装启动器前，请先完全退出副号。仅调整图标时无需退出。");
        else Tell("自动检查本机版本，每 30 秒刷新一次。官方微信通过自己的更新入口维护。");
    }

    private void Tell(string text, bool error = false)
    {
        notice.Text = text;
        notice.ForeColor = error ? Rust : Muted;
        tips.SetToolTip(notice, text);
    }

    private async void RefreshStatus(bool full)
    {
        if (busy || refreshing || IsDisposed) return;
        refreshing = true;
        try
        {
            bool? previous = alive;
            Tuple<bool, bool> activity;
            try { activity = await Task.Run(() => Tuple.Create(WeChatClient.Running(), WeChatClient.AnyRunning())); }
            catch { activity = null; }
            if (IsDisposed || busy) return;
            alive = activity == null ? (bool?)null : activity.Item1;
            anyWeChat = activity == null ? (bool?)null : activity.Item2;
            if (full || lastCheck == DateTime.MinValue)
            {
                RefreshPackage();
                if (page == Page.Storage) LoadBackups();
                if (!dirty && savedRevision != Theme.Revision(Product)) LoadSaved();
                lastCheck = DateTime.UtcNow;
            }
            UpdateActivity();
            if (previous != alive || alive == null) Hint();
        }
        catch (Exception error) { Tell(error.Message, true); }
        finally { refreshing = false; }
    }

    private void UpdateActivity()
    {
        running.Text = alive == null ? "状态未知" : alive.Value ? "●  副号运行中" : "副号已退出";
        running.ForeColor = alive == true ? Accent : Muted;
        running.BackColor = alive == true ? Pale : Surface;
        open.Text = alive == true ? "显示副号" : "打开副号";
        open.Enabled = client != null && activePath != null;
        UpdateInstallAction();
        UpdateDataActions();
    }

    private void RunBusy(bool value)
    {
        busy = value;
        open.Enabled = !value && client != null && activePath != null;
        foreach (Choice tab in tabs) tab.Enabled = !value;
        foreach (Panel view in views) view.Enabled = !value;
        progress.Visible = value;
        UseWaitCursor = value;
    }

    private async void Work(string description, Func<string> task, Action done = null, Action failed = null)
    {
        if (busy) return;
        RunBusy(true);
        Tell(description);
        try
        {
            string result = await Task.Run(task);
            if (done != null) done();
            if (page == Page.Storage) LoadBackups();
            RefreshPackage();
            Tell(result);
        }
        catch (Exception error)
        {
            if (failed != null) failed();
            Warn(error);
        }
        finally { RunBusy(false); UpdateActivity(); RefreshStatus(false); }
    }

    private bool Confirm(string message, string action)
    {
        return MessageBox.Show(this, message, action, MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void Place(Control control, int x, int y, int width, int height)
    {
        control.SetBounds(Px(x), Px(y), Px(width), Px(height));
        control.TabIndex = host.Controls.Count;
        host.Controls.Add(control);
    }

    private Font UiFont(int size, bool bold)
    {
        return new Font("Microsoft YaHei UI", size * scale,
            bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private Label Caption(string text, int x, int y, int width, int height, int size, bool bold)
    {
        var label = new Label {
            Text = text, Font = UiFont(size, bold), ForeColor = bold ? Ink : Muted,
            AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoEllipsis = true
        };
        Place(label, x, y, width, height);
        return label;
    }

    private Choice ButtonAt(string text, int x, int y, int width, int height, Style style, Action action)
    {
        var button = new Choice(style, scale) {
            Text = text, Font = UiFont(14, style == Style.Primary || style == Style.Tab)
        };
        button.Click += delegate
        {
            try { action(); }
            catch (Exception error) { Warn(error); }
        };
        Place(button, x, y, width, height);
        return button;
    }

    private void Warn(Exception error)
    {
        Tell(error.Message, true);
        MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        RoundBox(e.Graphics, new Rectangle(Px(28), Px(101), Px(704), Px(45)), Px(11), Light, null);
        using (var pen = new Pen(Border)) e.Graphics.DrawLine(pen, Px(28), Px(558), Px(732), Px(558));
    }

    private void OpenApp()
    {
        if (busy || !ConfirmChanges(true)) return;
        RefreshPackage();
        if (activePath == null || !File.Exists(activePath))
            throw new FileNotFoundException("请先在「安装与更新」安装副号入口，或将便携启动器放回本目录。");
        if (alive != true && WeChatClient.TryClientCount() < 1)
            throw new InvalidOperationException("请先打开官方微信、登录主号并保持在线，再打开副号。");
        using (var p = Process.Start(new ProcessStartInfo(activePath) {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(activePath)
        })) if (p == null) throw new InvalidOperationException("未能启动副号。");
        Tell("正在打开副号…");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || e.CloseReason != CloseReason.UserClosing) return;
        if (busy) { e.Cancel = true; return; }
        try { e.Cancel = !ConfirmChanges(false); }
        catch (Exception error) { e.Cancel = true; Warn(error); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            clock.Dispose(); tips.Dispose();
            if (original != null) original.Dispose();
            if (tinted != null) tinted.Dispose();
        }
        base.Dispose(disposing);
    }

    private static void DrawIconImage(Graphics g, Bitmap bitmap, Rectangle bounds)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(bitmap, bounds, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
    }

    private static void RoundBox(Graphics g, Rectangle rect, int radius, Color fill, Pen outline)
    {
        int d = radius * 2;
        using (var shape = new GraphicsPath())
        using (var brush = new SolidBrush(fill))
        {
            shape.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            shape.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            shape.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            shape.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            shape.CloseFigure();
            g.FillPath(brush, shape);
            if (outline != null) g.DrawPath(outline, shape);
        }
    }

    private enum Style { Tab, Tile, Link, Normal, Primary, Danger }

    // Keep native keyboard navigation, access keys and button semantics while
    // drawing each tile and its selected mark together on a single surface.
    private sealed class Choice : Button
    {
        private readonly Style style;
        private readonly float scale;
        private bool selected, hover;
        private Bitmap art;
        internal string Key { get; private set; }
        internal bool Current { get; set; }
        internal Color Swatch { get; set; }

        internal Choice(Style style, float scale)
        {
            this.style = style;
            this.scale = scale;
            DoubleBuffered = true;
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
        }

        private int Px(int value) { return (int)Math.Round(value * scale); }

        internal void SetTheme(Theme item, Bitmap image)
        {
            if (art != null) art.Dispose();
            art = image;
            Text = item.Label;
            Key = item.Key;
        }

        internal void Mark(bool active)
        {
            selected = active;
            AccessibleName = Text + (Current ? "，当前" : "") + (active ? "，已选中" : "");
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool solid = style == Style.Primary;
            Color fill = solid ? (hover ? Color.FromArgb(0, 88, 119) : Accent)
                : selected ? Pale : hover ? Surface : Color.White;
            Color text = solid ? Color.White : selected || style == Style.Link ? Accent : Ink;
            if (style == Style.Tab) { fill = selected ? Color.White : Light; text = selected ? Accent : Muted; }
            if (style == Style.Danger) text = Rust;
            if (!Enabled) { text = Color.FromArgb(146, 157, 165); fill = Surface; }
            Rectangle box = Rectangle.Inflate(ClientRectangle, -Px(2), -Px(2));
            using (var edge = new Pen(selected || hover ? Accent : Border, selected ? 2 * scale : scale))
            {
                if (style != Style.Link || hover)
                    RoundBox(g, box, Px(style == Style.Tile ? 11 : 8), fill,
                        solid || style == Style.Link || style == Style.Tab ? null : edge);
            }
            Rectangle caption = ClientRectangle;
            if (art != null)
            {
                g.DrawImageUnscaled(art, (Width - art.Width) / 2, Px(11));
                caption = new Rectangle(0, Px(77), Width, Px(25));
                if (selected)
                {
                    int x = Width - Px(10), y = Px(10);
                    g.FillEllipse(Brushes.White, x - Px(10), y - Px(10), Px(20), Px(20));
                    using (var disk = new SolidBrush(Accent))
                        g.FillEllipse(disk, x - Px(8), y - Px(8), Px(16), Px(16));
                    using (var check = new Pen(Color.White, 1.7f * scale))
                        g.DrawLines(check, new[] { new Point(x - Px(4), y), new Point(x - Px(1), y + Px(3)),
                                                  new Point(x + Px(4), y - Px(3)) });
                }
            }
            else if (!Swatch.IsEmpty)
            {
                var dot = new Rectangle(Px(38), Height / 2 - Px(7), Px(14), Px(14));
                using (var brush = new SolidBrush(Swatch)) g.FillEllipse(brush, dot);
                using (var edge = new Pen(Border)) g.DrawEllipse(edge, dot);
                caption.Offset(Px(10), 0);
            }
            if (Current && !selected) text = Accent;
            string displayed = Current && art != null ? Text + " · 当前" : Text;
            using (var smaller = new Font(Font.FontFamily, 12 * scale, Font.Style, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, displayed, Current && art != null ? smaller : Font, caption, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(box, -Px(4), -Px(4)), text, fill);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && art != null) art.Dispose();
            base.Dispose(disposing);
        }
    }
}
