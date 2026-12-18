using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Net.Http;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
[assembly:System.Reflection.AssemblyVersion("0.7.1.0")]
[assembly:System.Reflection.AssemblyProduct("Shend")]
[assembly:System.Reflection.AssemblyTitle("Shend")]
[assembly:System.Reflection.AssemblyDescription("Shend by Shadrowsily")]
[assembly:System.Reflection.AssemblyCompany("Shadrowsily")]

class ShendButton : Button
{
    public Color Fill, Ink, Line;
    public ShendButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Height = 40;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint,
                 true);
    }
    public string Glyph;
    static readonly Font iconFont = new Font("Segoe MDL2 Assets", 17, GraphicsUnit.Pixel);
    bool hover, down;
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover = true;
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = down = false;
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        down = true;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        down = false;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? BackColor : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Rounded(new Rectangle(1, 1, Width - 3, Height - 3), 8))
        {
            using (var brush = new SolidBrush(Fill)) g.FillPath(brush, p);
            if (Enabled && hover)
                using (var brush = new SolidBrush(Color.FromArgb(down ? 42 : 22, Ink))) g.FillPath(brush, p);
            if (Glyph == null || Focused && ShowFocusCues)
                using (var pen = new Pen(Focused && ShowFocusCues ? Color.CornflowerBlue : Line)) g.DrawPath(pen, p);
        }
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        if (Glyph != null)
            TextRenderer.DrawText(g, Glyph, iconFont, new Rectangle(15, 0, 25, Height), Ink,
                                  flags | TextFormatFlags.HorizontalCenter);
        var r = Glyph == null ? new Rectangle(6, 0, Width - 12, Height) : new Rectangle(51, 0, Width - 58, Height);
        TextRenderer.DrawText(g, Text, Font, r, Enabled ? Ink : SystemColors.GrayText,
                              flags | (Glyph == null ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
    }
    static GraphicsPath Rounded(Rectangle r, int n)
    {
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, n * 2, n * 2, 180, 90);
        p.AddArc(r.Right - n * 2, r.Y, n * 2, n * 2, 270, 90);
        p.AddArc(r.Right - n * 2, r.Bottom - n * 2, n * 2, n * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - n * 2, n * 2, n * 2, 90, 90);
        p.CloseFigure();
        return p;
    }
}
class ShendSwitch : CheckBox
{
    public ShendSwitch()
    {
        Width = 44;
        Height = 26;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color c = Checked ? Color.FromArgb(74, 120, 175) : Color.FromArgb(100, 113, 133);
        if (!Enabled)
            c = Color.FromArgb(63, 72, 88);
        using (var b = new SolidBrush(c))
        {
            e.Graphics.FillEllipse(b, 0, 2, 22, 22);
            e.Graphics.FillRectangle(b, 11, 2, 20, 22);
            e.Graphics.FillEllipse(b, 20, 2, 22, 22);
        }
        using (var b = new SolidBrush(Enabled ? Color.White : Color.Gray))
            e.Graphics.FillEllipse(b, Checked ? 22 : 3, 5, 16, 16);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
    }
}
partial class ShendWindow : Form
{
    readonly HttpClient api =
        new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromMinutes(30) };
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly Timer poll = new Timer();
    readonly HashSet<string> notices = new HashSet<string>();
    Process backend;
    NotifyIcon tray;
    Dictionary<string, object> state;
    string nav = "send", renderKey = "", origin = "", stateTag = "", stateRoute = "";
    bool loading, quitting, initial = true, dialogOpen;
    readonly bool smoke;
    Panel rail, main;
    FlowLayoutPanel body;
    Label identity, status;
    Dictionary<string, ShendButton> navigation = new Dictionary<string, ShendButton>();
    bool dark = true, english;
    Color paper, surface, ink, muted, line;
    Font bodyFont, headingFont;

    static readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
    static Font UiFont(int size, FontStyle style = FontStyle.Regular)
    {
        int key = size * 10 + (int)style;
        if (!fonts.ContainsKey(key))
            fonts[key] = new Font("Segoe UI", size * 1.55f, style, GraphicsUnit.Pixel);
        return fonts[key];
    }
    static System.Threading.Mutex instance;
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [STAThread]
    static void Main(string[] args)
    {
        SetCurrentProcessExplicitAppUserModelID("Shadrowsily.Shend");
        bool first;
        instance = new System.Threading.Mutex(true, "Local\\NearDropDesktop", out first);
        bool testing = Array.IndexOf(args, "--smoke-test") >= 0;
        if (!first && !testing)
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                   "NearDrop", "inbox");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, Guid.NewGuid().ToString("N") + ".json"),
                              new JavaScriptSerializer().Serialize(args));
            return;
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new ShendWindow(testing));
    }
    string T(string vi, string en)
    {
        return english ? en : vi;
    }
    bool HasArg(string value)
    {
        return Array.IndexOf(Environment.GetCommandLineArgs(), value) >= 0;
    }
    public ShendWindow(bool testing)
    {
        smoke = testing;
        Text = "Shend";
        Size = new Size(1160, 800);
        MinimumSize = new Size(840, 620);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = UiFont(10);
        bodyFont = Font;
        headingFont = UiFont(25, FontStyle.Bold);
        if (smoke || HasArg("--hidden"))
        {
            Opacity = 0;
            ShowInTaskbar = false;
        }
        Colors();
        LayoutShell();
        tray = new NotifyIcon { Icon = Icon, Text = "Shend", Visible = !smoke };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mở Shend", null, (s, e) => Restore());
        menu.Items.Add("Thoát", null,
                       (s, e) =>
                       {
                           quitting = true;
                           Close();
                       });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (s, e) => Restore();
        tray.BalloonTipClicked += (s, e) => Restore();
        poll.Interval = 1200;
        poll.Tick += async (s, e) => await RefreshState();
        VisibleChanged += (s, e) => poll.Interval = Visible ? 1200 : 4000;
        Resize += (s, e) => poll.Interval = WindowState == FormWindowState.Minimized ? 4000 : 1200;
        FormClosing += (s, e) =>
        {
            if (!quitting && !smoke && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            poll.Stop();
            tray.Dispose();
            try
            {
                if (backend != null && !backend.HasExited)
                    backend.Kill();
            }
            catch
            {
            }
            api.Dispose();
        };
        Shown += async (s, e) => await Start();
        HookDrop(this);
    }
    void Colors()
    {
        paper = dark ? Color.FromArgb(24, 31, 43) : Color.FromArgb(246, 248, 252);
        surface = dark ? Color.FromArgb(32, 43, 59) : Color.White;
        ink = dark ? Color.FromArgb(235, 240, 248) : Color.FromArgb(29, 43, 65);
        muted = dark ? Color.FromArgb(164, 180, 202) : Color.FromArgb(90, 106, 129);
        line = dark ? Color.FromArgb(53, 69, 91) : Color.FromArgb(220, 228, 239);
        BackColor = paper;
        ForeColor = ink;
    }
    void LayoutShell()
    {
        if (rail != null)
        {
            Controls.Remove(rail);
            rail.Dispose();
            Controls.Remove(main);
            main.Dispose();
        }
        navigation.Clear();
        rail = new Panel { Dock = DockStyle.Left, Width = 218, BackColor = surface };
        main = new Panel { Dock = DockStyle.Fill, BackColor = paper, Padding = new Padding(30, 27, 22, 20) };
        Controls.Add(main);
        Controls.Add(rail);
        var logo = new PictureBox { Bounds = new Rectangle(22, 25, 43, 43), SizeMode = PictureBoxSizeMode.Zoom };
        string path = Path.Combine(Application.StartupPath, "public", "shend.png");
        if (File.Exists(path))
            using (var f = Image.FromFile(path)) logo.Image = new Bitmap(f, 64, 64);
        logo.Disposed += (s, e) =>
        {
            if (logo.Image != null)
                logo.Image.Dispose();
        };
        rail.Controls.Add(logo);
        rail.Controls.Add(L("Shend", 70, 18, 142, 46, UiFont(21, FontStyle.Bold), ink));
        rail.Controls.Add(L("by Shadrowsily", 73, 62, 130, 18, UiFont(8), muted));
        rail.Controls.Add(L(T("Thiết bị của bạn", "Your device"), 22, 133, 175, 22, bodyFont, muted));
        identity = L("…", 22, 160, 170, 32, UiFont(11, FontStyle.Bold), ink);
        identity.Cursor = Cursors.Hand;
        identity.Click += async (s, e) => await Rename();
        rail.Controls.Add(identity);
        status = L(T("Đang khởi động", "Starting"), 22, 193, 175, 23, UiFont(9), muted);
        rail.Controls.Add(status);
        string[] ids = { "send", "chat", "activity", "settings" };
        for (int i = 0; i < ids.Length; i++)
        {
            string id = ids[i];
            var b = B(id == "send"       ? T("Gửi file", "Send files")
                      : id == "chat"     ? "Chat"
                      : id == "activity" ? T("Hoạt động", "Activity")
                      : nav == "chat"    ? "Chat"
                                         : T("Cài đặt", "Settings"),
                      () =>
                      {
                          body.AutoScrollPosition = Point.Empty;
                          nav = id;
                          historyPage = 0;
                          renderKey = "";
                          RenderPage();
                          if (id == "activity")
                              RefreshActivity();
                      },
                      174);
            b.Bounds = new Rectangle(22, 272 + i * 57, 174, 44);
            b.Glyph = new[] { "\uE724", "\uE8F2", "\uE81C", "\uE713" }[i];
            navigation[id] = b;
            rail.Controls.Add(b);
        }
        body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
                                     WrapContents = false,  BackColor = paper, Padding = new Padding(0, 0, 8, 14) };
        main.Controls.Add(body);
        body.SizeChanged += (s, e) => SizeRows();
        HookDrop(rail);
        HookDrop(main);
    }
    Label L(string text, int x, int y, int w, int h, Font font, Color color)
    {
        return new Label { UseMnemonic = false,
                           Text = text,
                           Left = x,
                           Top = y,
                           Width = w,
                           Height = h,
                           Font = font,
                           ForeColor = color,
                           BackColor = Color.Transparent,
                           AutoEllipsis = true,
                           TextAlign = ContentAlignment.MiddleLeft };
    }
    ShendButton B(string text, Action click, int width)
    {
        var b = new ShendButton { Font = bodyFont, Text = text, Width = width, Fill = surface, Ink = ink, Line = line };
        b.Click += (s, e) => click();
        return b;
    }
    async Task Start()
    {
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Application.StartupPath, "runtime", "node.exe"),
                                             "\"" + Path.Combine(Application.StartupPath, "server.cjs") +
                                                 "\"") { WorkingDirectory = Application.StartupPath,
                                                           UseShellExecute = false,
                                                           CreateNoWindow = true,
                                                           RedirectStandardOutput = true,
                                                           RedirectStandardError = true,
                                                           StandardOutputEncoding = Encoding.UTF8 };
            if (smoke)
                start.Arguments += " --data \"" +
                                   Path.Combine(Path.GetTempPath(), "Shend-test-" + Guid.NewGuid().ToString("N")) +
                                   "\"";
            backend = Process.Start(start);
            backend.ErrorDataReceived += (s, e) =>
            {};
            backend.BeginErrorReadLine();
            var task = backend.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(task, Task.Delay(15000)) != task)
                throw new Exception("Không khởi động được bộ truyền file");
            var boot = D(json.DeserializeObject(await task));
            origin = "http://127.0.0.1:" + S(boot, "port");
            api.BaseAddress = new Uri(origin);
            api.DefaultRequestHeaders.Add("X-NearDrop-Key", S(boot, "key"));
            await RefreshState();
            if (!smoke && Environment.GetCommandLineArgs().Length > 1)
                await AddPaths(new List<string>(Environment.GetCommandLineArgs())
                                   .GetRange(1, Environment.GetCommandLineArgs().Length - 1)
                                   .ToArray());
            if (!smoke)
            {
                if (StartupEnabled())
                    SaveStartup(true);
                if (ContextEnabled())
                    SetContext(true);
                poll.Start();
                if (HasArg("--hidden"))
                {
                    Hide();
                    Opacity = 1;
                }
                else
                    ShowInTaskbar = true;
            }
            if (smoke)
            {
                await Smoke();
                quitting = true;
                Close();
            }
        }
        catch (Exception e)
        {
            if (smoke)
            {
                File.WriteAllText(Path.Combine(Application.StartupPath, "smoke-result.txt"), e.ToString());
                Environment.ExitCode = 1;
            }
            else
                MessageBox.Show(this, e.Message, "Shend", MessageBoxButtons.OK, MessageBoxIcon.Error);
            quitting = true;
            Close();
        }
    }
    async Task<Dictionary<string, object>> Call(string route, object data)
    {
        using (var response = await api.PostAsync(
                   "/api/" + route, new StringContent(json.Serialize(data), Encoding.UTF8, "application/json")))
        {
            var result = D(json.DeserializeObject(await response.Content.ReadAsStringAsync()));
            if (!response.IsSuccessStatusCode)
                throw new Exception(S(result, "error"));
            return result;
        }
    }
    async Task Run(Func<Task> action)
    {
        try
        {
            await action();
            renderKey = "";
            await RefreshState();
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, "Shend", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
    async Task RefreshState()
    {
        if (loading || String.IsNullOrEmpty(origin))
            return;
        loading = true;
        try
        {
            string route = nav == "activity" ? "/api/state" : "/api/state?compact=1";
            bool changed = false;
            using (var request = new HttpRequestMessage(HttpMethod.Get, route))
            {
                if (stateRoute == route && stateTag != "")
                    request.Headers.TryAddWithoutValidation("If-None-Match", stateTag);
                using (var response = await api.SendAsync(request))
                {
                    if (response.StatusCode != System.Net.HttpStatusCode.NotModified)
                    {
                        changed = true;
                        response.EnsureSuccessStatusCode();
                        state = D(json.DeserializeObject(await response.Content.ReadAsStringAsync()));
                        stateTag = response.Headers.ETag == null ? "" : response.Headers.ETag.ToString();
                        stateRoute = route;
                    }
                }
            }
            if (changed)
            {
                var self = D(state["self"]);
                var display = D(G(self, "display"));
                bool en = S(display, "language") == "en";
                string theme = S(display, "theme");
                bool newDark = theme == "dark" || (theme != "light" && SystemDark());
                if (en != english || newDark != dark)
                {
                    english = en;
                    dark = newDark;
                    Colors();
                    LayoutShell();
                    renderKey = "";
                }
                identity.Text = S(self, "name");
                status.Text = T("Sẵn sàng kết nối", "Ready to connect");
                status.ForeColor = Color.FromArgb(37, 160, 127);
                RenderPage();
                foreach (var t in Items(state, "transfers"))
                {
                    string id = S(t, "id"), kind = S(t, "status");
                    if (initial && kind != "waiting")
                    {
                        notices.Add(id + kind);
                        continue;
                    }
                    if (S(t, "direction") == "in" && notices.Add(id + kind))
                    {
                        if (kind == "completed")
                        {
                            tray.BalloonTipTitle = T("Đã nhận file", "Files received");
                            tray.BalloonTipText = S(t, "deviceName");
                            tray.ShowBalloonTip(3500);
                        }
                        if (kind == "waiting" && !dialogOpen && !smoke)
                        {
                            if ((!initial || !HasArg("--hidden")) && Visible &&
                                WindowState != FormWindowState.Minimized)
                            {
                                dialogOpen = true;
                                BeginInvoke((Action)(() => Incoming(t)));
                            }
                            else
                            {
                                tray.BalloonTipTitle = T("Yêu cầu nhận file", "Incoming files");
                                tray.BalloonTipText = S(t, "deviceName");
                                tray.ShowBalloonTip(5000);
                            }
                        }
                    }
                }
                initial = false;
            }
            bool active = false;
            foreach (var item in Items(state, "transfers"))
                if (Active(S(item, "status")))
                    active = true;
            poll.Interval = active ? 800 : Visible && WindowState != FormWindowState.Minimized ? 3000 : 5000;
            string inbox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                        "NearDrop", "inbox");
            if (!smoke && Directory.Exists(inbox))
                foreach (string request in Directory.GetFiles(inbox, "*.json"))
                {
                    var args = json.Deserialize<string[]>(File.ReadAllText(request));
                    File.Delete(request);
                    Restore();
                    await AddPaths(args);
                }
        }
        catch
        {
            if (smoke)
                throw;
            if (status != null)
            {
                status.Text = T("Mất kết nối", "Disconnected");
                status.ForeColor = muted;
            }
        }
        finally
        {
            loading = false;
        }
    }
    bool SystemDark()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(
                   @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k != null &&
            Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
    }
    void Restore()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        poll.Interval = 1200;
        renderKey = "";
        RenderPage();
        if (state != null)
            foreach (var t in Items(state, "transfers"))
                if (S(t, "direction") == "in" && S(t, "status") == "waiting" && !dialogOpen)
                {
                    dialogOpen = true;
                    Incoming(t);
                    break;
                }
    }
    string PageKey()
    {
        if (state == null)
            return "";
        if (nav == "activity")
            return json.Serialize(state["transfers"]);
        if (nav == "chat")
            return json.Serialize(G(state, "chats")) +
                   json.Serialize(Items(state, "peers").ConvertAll(p => S(p, "id") + S(p, "name"))) + chatPeer;
        if (nav == "settings")
            return json.Serialize(state["self"]) + json.Serialize(state["favorites"]);
        var peers = new List<object>();
        foreach (var p in Items(state, "peers"))
            peers.Add(new { id = S(p, "id"), name = S(p, "name"), host = S(p, "host"), trusted = Flag(p, "trusted") });
        return json.Serialize(peers) + json.Serialize(state["selected"]) + ActiveOut();
    }
    bool ActiveOut()
    {
        if (state != null)
            foreach (var t in Items(state, "transfers"))
                if (S(t, "direction") == "out" && Active(S(t, "status")))
                    return true;
        return false;
    }
    void RenderPage()
    {
        if (state == null || body == null)
            return;

        if (nav == "chat")
        {
            body.Visible = false;
            foreach (var n in navigation)
            {
                n.Value.Fill = n.Key == nav ? Color.FromArgb(51, 81, 119) : surface;
                n.Value.Ink = n.Key == nav ? Color.White : ink;
                n.Value.Invalidate();
            }
            RenderMessenger();
            return;
        }
        if (messenger != null)
        {
            messenger.Dispose();
            messenger = null;
            chatMessages = null;
            chatEditor = null;
        }
        body.Visible = true;
        string next = nav + PageKey();
        if (next == renderKey)
            return;
        renderKey = next;
        var scroll = -body.AutoScrollPosition.Y;
        body.SuspendLayout();
        while (body.Controls.Count > 0)
        {
            var c = body.Controls[0];
            body.Controls.RemoveAt(0);
            c.Dispose();
        }
        foreach (var n in navigation)
        {
            n.Value.Fill = n.Key == nav ? Color.FromArgb(51, 81, 119) : surface;
            n.Value.Ink = n.Key == nav ? Color.White : ink;
            n.Value.Invalidate();
        }
        var header = new Panel { Height = 78, Margin = new Padding(0, 0, 0, 18) };
        header.Controls.Add(L(nav == "send"       ? T("Gửi file", "Send files")
                              : nav == "activity" ? T("Lịch sử truyền", "Transfer history")
                              : nav == "chat"     ? "Chat"
                                                  : T("Cài đặt", "Settings"),
                              0, 0, 560, 55, headingFont, ink));
        body.Controls.Add(header);
        if (nav == "send")
            SendPage();
        else if (nav == "activity")
            ActivityPage();

        else
            SettingsPage();
        SizeRows();
        HookDrop(body);
        body.ResumeLayout(true);
        body.AutoScrollPosition = new Point(0, scroll);
    }
    void SizeRows()
    {
        if (body == null)
            return;
        int w = Math.Max(400, body.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 12);
        foreach (Control c in body.Controls)
            c.Width = w;
    }
    Panel Card(int height)
    {
        var p = new Panel { Height = height, BackColor = surface, Margin = new Padding(0, 0, 0, 14) };
        body.Controls.Add(p);
        return p;
    }
    void Section(string title)
    {
        var p = new Panel { Height = 35, Margin = new Padding(0, 8, 0, 6) };
        p.Controls.Add(L(title, 0, 0, 550, 32, UiFont(12, FontStyle.Bold), ink));
        body.Controls.Add(p);
    }
    void PlaceRight(Control parent, Control child, int margin, int y)
    {
        parent.Controls.Add(child);
        child.Top = y;
        child.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        parent.Resize += (s, e) => child.Left = parent.ClientSize.Width - child.Width - margin;
        child.Left = parent.ClientSize.Width - child.Width - margin;
    }
    void SendPage()
    {
        var top = new Panel { Height = 44, Margin = new Padding(0, 0, 0, 10) };
        top.Controls.Add(L(T("Thiết bị gần đây", "Nearby devices"), 0, 0, 350, 36, UiFont(12, FontStyle.Bold), ink));
        PlaceRight(top, B(T("Kết nối bằng IP", "Connect by IP"), async () => await Run(Connect), 170), 0, 0);
        body.Controls.Add(top);
        var peers = Items(state, "peers");
        if (peers.Count == 0)
        {
            var p = Card(148);
            var empty = L(T("Đang tìm thiết bị…", "Looking for devices…"), 0, 78, 400, 36, UiFont(11), muted);
            empty.TextAlign = ContentAlignment.MiddleCenter;
            p.Controls.Add(empty);
            p.Resize += (s, e) => empty.Width = p.ClientSize.Width;
            p.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int x = p.ClientSize.Width / 2;
                using (var pen = new Pen(Color.FromArgb(92, 153, 219), 2))
                {
                    for (int r = 12; r <= 32; r += 10)
                        g.DrawArc(pen, x - r, 67 - r, r * 2, r * 2, 225, 90);
                    g.DrawEllipse(pen, x - 2, 65, 4, 4);
                }
            };
            p.Resize += (s, e) => p.Invalidate();
        }
        else
            foreach (var peer in peers)
            {
                var p = Card(106);
                p.Controls.Add(L(S(peer, "name"), 19, 15, 390, 30, UiFont(13, FontStyle.Bold), ink));
                p.Controls.Add(L(S(peer, "platform") + "  ·  " + S(peer, "host"), 20, 50, 390, 25, UiFont(9), muted));
                var send = B(T("Gửi file", "Send files"), async () => await Run(() => SendTo(peer)), 120);
                send.Enabled = !ActiveOut();
                PlaceRight(p, send, 18, 32);
            }
        Section(T("File muốn gửi", "Files to send"));
        var actions = new FlowLayoutPanel { Height = 48, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        var pick = B(T("+  Chọn file", "+  Choose files"), async () => await Run(PickFiles), 138);
        pick.Fill = pick.Line = Color.FromArgb(44, 101, 175);
        pick.Ink = Color.White;
        actions.Controls.Add(pick);
        actions.Controls.Add(B(T("Thư mục ZIP", "Folder ZIP"), async () => await Run(PickFolder), 146));
        actions.Controls.Add(B(T("Chữ / link", "Text / link"), async () => await Run(Compose), 120));
        body.Controls.Add(actions);
        var files = Items(state, "selected");
        if (files.Count == 0)
        {
            var p = Card(80);
            p.Controls.Add(L(T("Chưa chọn file", "No files selected"), 18, 20, 450, 30, bodyFont, muted));
        }
        else
        {
            foreach (var file in files)
            {
                var p = Card(66);
                var text = L(S(file, "name"), 17, 8, 400, 25, bodyFont, ink);
                p.Controls.Add(text);
                p.Resize += (s, e) => text.Width = p.Width - 110;
                p.Controls.Add(L(SizeText(N(file, "size")), 18, 34, 180, 20, UiFont(8), muted));
                PlaceRight(p,
                           B("×",
                             async () => await Run(async () =>
                                                   { await Call("remove", new { id = S(file, "id") }); }),
                             38),
                           15, 12);
            }
            body.Controls.Add(B(T("Bỏ chọn tất cả", "Clear selection"),
                                async () => await Run(async () =>
                                                      { await Call("clear", new {}); }),
                                160));
        }
    }
    async Task PickFiles()
    {
        using (var d = new OpenFileDialog { Title = T("Chọn file để gửi", "Choose files"), Multiselect = true,
                                            CheckFileExists = true }) if (d.ShowDialog(this) == DialogResult.OK)
            await AddPaths(d.FileNames);
    }
    async Task AddPaths(string[] paths)
    {
        var files = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
                await Call("folder", new { path = path });
            else if (File.Exists(path))
                files.Add(path);
        }
        if (files.Count > 0)
            await Call("select", new { paths = files });
        renderKey = "";
    }
    async Task PickFolder()
    {
        using (var d = new FolderBrowserDialog {
            Description = T("Chọn thư mục gửi dưới dạng ZIP", "Choose folder to send as ZIP")
        }) if (d.ShowDialog(this) == DialogResult.OK) await Call("folder", new { path = d.SelectedPath });
    }
    async Task Compose()
    {
        string text = Prompt(T("Gửi chữ hoặc đường link", "Send text or link"), "", true);
        if (!String.IsNullOrWhiteSpace(text))
            await Call("text", new { text = text });
    }
    async Task Connect()
    {
        string address = Prompt(T("Kết nối bằng IP", "Connect by IP"), "");
        if (!String.IsNullOrWhiteSpace(address))
            await Call("connect", new { address = address });
    }
    async Task Rename()
    {
        if (state == null)
            return;
        string name = Prompt(T("Tên thiết bị", "Device name"), S(D(state["self"]), "name"));
        if (!String.IsNullOrWhiteSpace(name))
            await Run(async () =>
                      { await Call("settings", new { name = name }); });
    }
    async Task SendTo(Dictionary<string, object> peer)
    {
        if (Items(state, "selected").Count == 0)
        {
            await PickFiles();
            return;
        }
        string code = "";
        if (!Flag(peer, "trusted"))
        {
            code = Prompt(T("Mã trên thiết bị nhận", "Code shown on recipient"), "");
            if (code == null)
                return;
        }
        await Call("send", new { peerId = S(peer, "id"), recipientCode = code });
        nav = "activity";
    }
    int historyPage;
    async void RefreshActivity()
    {
        await RefreshState();
    }
    void ActivityPage()
    {
        var list = Items(state, "transfers");
        if (list.Count == 0)
        {
            var p = Card(100);
            p.Controls.Add(L(T("Chưa có lượt truyền", "No transfers yet"), 18, 28, 500, 35, bodyFont, muted));
            return;
        }
        const int count = 10;
        historyPage = Math.Min(historyPage, (list.Count - 1) / count);
        if (list.Count > count)
        {
            var pages = Card(52);
            pages.Controls.Add(
                L((historyPage + 1) + " / " + ((list.Count + count - 1) / count), 18, 10, 125, 30, bodyFont, ink));
            var back = B(T("Trước", "Previous"),
                         () =>
                         {
                             historyPage--;
                             renderKey = "";
                             RenderPage();
                         },
                         105);
            var next = B(T("Sau", "Next"),
                         () =>
                         {
                             historyPage++;
                             renderKey = "";
                             RenderPage();
                         },
                         105);
            back.Enabled = historyPage > 0;
            next.Enabled = (historyPage + 1) * count < list.Count;
            PlaceRight(pages, back, 135, 6);
            PlaceRight(pages, next, 18, 6);
        }
        foreach (var t in list.GetRange(historyPage * count, Math.Min(count, list.Count - historyPage * count)))
        {
            string kind = S(t, "status");
            var p = Card(Active(kind) ? 152 : 158);
            var files = Items(t, "files");
            p.Controls.Add(
                L((S(t, "direction") == "in" ? T("Nhận từ ", "From ") : T("Gửi đến ", "To ")) + S(t, "deviceName"), 18,
                  12, 420, 27, UiFont(11, FontStyle.Bold), ink));
            var detail = L((files.Count == 1 ? S(files[0], "name") : files.Count + T(" file", " files")) + "  ·  " +
                               SizeText(N(t, "total")),
                           18, 44, 500, 25, UiFont(9), muted);
            p.Controls.Add(detail);
            p.Resize += (s, e) => detail.Width = p.Width - 40;
            PlaceRight(p, L(StatusText(kind), 0, 13, 125, 25, UiFont(9), kind == "failed" ? Color.IndianRed : muted),
                       17, 13);
            if (Active(kind))
            {
                var bar = new ProgressBar {
                    Left = 18,
                    Top = 83,
                    Width = 400,
                    Height = 8,
                    Maximum = 1000,
                    Value = (int)Math.Max(
                        0, Math.Min(1000, N(t, "total") > 0 ? N(t, "transferred") / N(t, "total") * 1000 : 0))
                };
                p.Controls.Add(bar);
                p.Resize += (s, e) => bar.Width = p.Width - 160;
                PlaceRight(p,
                           B(T("Hủy", "Cancel"),
                             async () => await Run(async () =>
                                                   { await Call("cancel", new { id = S(t, "id") }); }),
                             90),
                           18, 83);
                if (kind == "waiting" && S(t, "direction") == "in")
                {
                    var review = B(T("Xem yêu cầu", "Review"),
                                   () =>
                                   {
                                       dialogOpen = true;
                                       Incoming(t);
                                   },
                                   140);
                    review.Location = new Point(18, 103);
                    p.Controls.Add(review);
                }
            }
            else if (kind == "completed" && S(t, "direction") == "in")
            {
                var open =
                    B(T("Mở file", "Open file"), async () => await Run(() => OpenHistory(S(t, "id"), false)), 100);
                open.Location = new Point(18, 97);
                p.Controls.Add(open);
                var folder = B(T("Thư mục chứa", "Show in folder"),
                               async () => await Run(() => OpenHistory(S(t, "id"), true)), 145);
                folder.Location = new Point(128, 97);
                p.Controls.Add(folder);
            }
            else
            {
                var message = L(S(t, "message"), 18, 82, 500, 55, UiFont(9), muted);
                p.Controls.Add(message);
                p.Resize += (s, e) => message.Width = p.Width - 40;
            }
        }
    }
    async Task OpenHistory(string id, bool folder)
    {
        var result = await Call("history-file", new { id = id });
        string path = S(result, "path");
        if (folder)
            Process.Start("explorer.exe", "/select,\"" + path + "\"");
        else
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
    void SettingsPage()
    {
        var self = D(state["self"]);
        Section(T("Giao diện", "Appearance"));
        var p = Card(84);
        p.Controls.Add(L(T("Màu sắc", "Theme"), 18, 25, 180, 30, bodyFont, ink));
        var themes = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 146 };
        themes.Items.AddRange(new object[] { T("Theo hệ thống", "System"), T("Sáng", "Light"), T("Tối", "Dark") });
        string theme = S(D(G(self, "display")), "theme");
        themes.SelectedIndex = theme == "light" ? 1 : theme == "dark" ? 2 : 0;
        PlaceRight(p, themes, 180, 28);
        var languages = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
        languages.Items.AddRange(new object[] { "Tiếng Việt", "English" });
        languages.SelectedIndex = english ? 1 : 0;
        PlaceRight(p, languages, 18, 28);
        themes.SelectedIndexChanged += async (s, e) =>
            await Run(() => Display(new[] { "system", "light", "dark" }[themes.SelectedIndex], english ? "en" : "vi"));
        languages.SelectedIndexChanged += async (s, e) =>
            await Run(() => Display(theme, languages.SelectedIndex == 1 ? "en" : "vi"));
        Section("Windows");
        var options = Card(160);
        var startup =
            SwitchRow(options, T("Khởi động cùng Windows", "Start with Windows"), 18, StartupEnabled(), SaveStartup);
        var hidden = SwitchRow(options, T("Mở thu nhỏ xuống khay", "Start minimized to tray"), 64, StartHidden(),
                               value =>
                               {
                                   using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Shadrowsily\Shend"))
                                       k.SetValue("StartHidden", value ? 1 : 0, RegistryValueKind.DWord);
                                   if (StartupEnabled())
                                       SaveStartup(true);
                               });
        hidden.Enabled = startup.Checked;
        startup.CheckedChanged += (s, e) => hidden.Enabled = startup.Checked;
        SwitchRow(options, T("Gửi từ menu chuột phải", "Send from context menu"), 110, ContextEnabled(), SetContext);
        Section(T("Thiết bị", "Device"));
        var rename = Card(78);
        rename.Controls.Add(L(S(self, "name"), 18, 20, 350, 30, UiFont(11, FontStyle.Bold), ink));
        PlaceRight(rename, B(T("Đổi tên", "Rename"), async () => await Rename(), 105), 18, 19);
        var dest = Card(112);
        dest.Controls.Add(L(T("Nơi lưu file nhận", "Save received files to"), 18, 10, 400, 28, bodyFont, ink));
        var path = L(S(self, "downloadDir"), 18, 40, 430, 52, UiFont(9), muted);
        dest.Controls.Add(path);
        dest.Resize += (s, e) => path.Width = dest.Width - 175;
        PlaceRight(dest, B(T("Đổi nơi lưu", "Change folder"), async () => await Run(Destination), 135), 18, 16);
        PlaceRight(dest,
                   B(T("Mở thư mục", "Open folder"),
                     () => Process.Start("explorer.exe", "\"" + S(self, "downloadDir") + "\""), 135),
                   18, 62);
        Section(T("Yêu thích", "Favourites"));
        var code = Card(75);
        code.Controls.Add(L(T("Mã thiết bị", "Device code"), 18, 8, 280, 25, bodyFont, muted));
        var codeBox = new TextBox { Text = S(self, "pairingCode"),
                                    ReadOnly = true,
                                    BorderStyle = BorderStyle.None,
                                    BackColor = surface,
                                    ForeColor = ink,
                                    Font = UiFont(13, FontStyle.Bold),
                                    Left = 18,
                                    Top = 39,
                                    Width = 270 };
        code.Controls.Add(codeBox);
        var favs = Items(state, "favorites");
        foreach (var f in favs)
        {
            var row = Card(66);
            row.Controls.Add(L(S(f, "name"), 18, 17, 350, 29, bodyFont, ink));
            PlaceRight(row,
                       B(T("Bỏ yêu thích", "Remove"),
                         async () => await Run(async () =>
                                               { await Call("unfavorite", new { id = S(f, "id") }); }),
                         140),
                       18, 13);
        }
        if (favs.Count == 0)
        {
            var empty = Card(58);
            empty.Controls.Add(
                L(T("Chưa có thiết bị yêu thích", "No favourites yet"), 18, 12, 450, 30, bodyFont, muted));
        }
        Section(T("Kết nối", "Connection"));
        var network = Card(104);
        var addresses = G(self, "addresses") as object[];
        network.Controls.Add(
            L(addresses == null
                  ? ""
                  : String.Join("   ", Array.ConvertAll(addresses, a => Convert.ToString(a) + ":" + S(self, "port"))),
              18, 8, 590, 35, UiFont(9), muted));
        var port = B(T("Đổi cổng", "Change port"), async () => await Run(Port), 110);
        port.Location = new Point(18, 53);
        network.Controls.Add(port);
        var diagnosis = B(T("Kiểm tra kết nối", "Check connection"), async () => await Run(Diagnose), 175);
        diagnosis.Location = new Point(140, 53);
        network.Controls.Add(diagnosis);
    }
    ShendSwitch SwitchRow(Panel p, string text, int y, bool value, Action<bool> changed)
    {
        var label = L(text, 18, y, 400, 30, bodyFont, ink);
        p.Controls.Add(label);
        var toggle = new ShendSwitch { Checked = value, AccessibleName = text };
        PlaceRight(p, toggle, 22, y + 2);
        label.Cursor = Cursors.Hand;
        label.Click += (s, e) =>
        {
            if (toggle.Enabled)
                toggle.Checked = !toggle.Checked;
        };
        toggle.CheckedChanged += (s, e) =>
        {
            try
            {
                changed(toggle.Checked);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "Shend");
                renderKey = "";
                RenderPage();
            }
        };
        return toggle;
    }
    async Task Display(string theme, string language)
    {
        await Call("settings", new { display = new { theme = theme, language = language } });
    }
    async Task Destination()
    {
        using (var d = new FolderBrowserDialog {
            Description = T("Chọn nơi lưu file nhận", "Choose receive folder")
        }) if (d.ShowDialog(this) == DialogResult.OK) await Call("settings", new { downloadDir = d.SelectedPath });
    }
    async Task Port()
    {
        string value = Prompt(T("Cổng nhận file", "Receive port"), S(D(state["self"]), "port"));
        if (value == null)
            return;
        int port;
        if (!Int32.TryParse(value, out port) || port < 1024 || port > 65535)
            throw new Exception(T("Cổng từ 1024 đến 65535", "Use a port from 1024 to 65535"));
        await Call("settings", new { port = port });
    }
    async Task Diagnose()
    {
        var result = await Call("diagnose", new {});
        var text = new StringBuilder();
        foreach (var check in Items(result, "checks"))
            text.AppendLine(S(check, "name") + "  " + S(check, "address") + Environment.NewLine +
                            (Flag(check, "ok") ? T("Kết nối được", "Connected") : S(check, "error")) +
                            Environment.NewLine);
        MessageBox.Show(this, text.Length == 0 ? T("Chưa thấy thiết bị", "No devices found") : text.ToString(),
                        T("Kiểm tra kết nối", "Connection check"));
    }
    async void Incoming(Dictionary<string, object> t)
    {
        try
        {
            using (var d = Dialog(T("Nhận từ ", "From ") + S(t, "deviceName"), 330))
            {
                var list = new ListBox { Bounds = new Rectangle(18, 18, 420, 160), BackColor = surface, ForeColor = ink,
                                         HorizontalScrollbar = true };
                foreach (var f in Items(t, "files"))
                    list.Items.Add(S(f, "name") + "   " + SizeText(N(f, "size")));
                var fav = new CheckBox { Text = T("Yêu thích · tự nhận đến 1 GB", "Favourite · auto-accept up to 1 GB"),
                                         Bounds = new Rectangle(18, 188, 415, 30), Enabled = Flag(t, "canFavorite") };
                var code = new TextBox { Bounds = new Rectangle(228, 224, 200, 30), Enabled = false };
                fav.CheckedChanged += (s, e) => code.Enabled = fav.Checked;
                d.Controls.AddRange(
                    new Control[] { list, fav, code,
                                    L(T("Mã thiết bị gửi", "Sender code"), 18, 220, 200, 28, bodyFont, ink) });
                var yes = B(T("Nhận", "Accept"), () => d.DialogResult = DialogResult.Yes, 110);
                var no = B(T("Từ chối", "Reject"), () => d.DialogResult = DialogResult.No, 110);
                PlaceRight(d, yes, 18, 270);
                PlaceRight(d, no, 140, 270);
                var answer = d.ShowDialog(this);
                if (answer == DialogResult.Yes || answer == DialogResult.No)
                    await Run(async () =>
                              {
                                  await Call(answer == DialogResult.Yes ? "accept" : "reject",
                                             new { id = S(t, "id"), favorite = fav.Checked, pairingCode = code.Text });
                              });
            }
        }
        finally
        {
            dialogOpen = false;
        }
    }
    Form Dialog(string title, int height)
    {
        return new Form { Text = title,
                          ClientSize = new Size(456, height),
                          StartPosition = FormStartPosition.CenterParent,
                          BackColor = paper,
                          ForeColor = ink,
                          Font = bodyFont,
                          ShowInTaskbar = false,
                          MinimizeBox = false,
                          MaximizeBox = false,
                          FormBorderStyle = FormBorderStyle.FixedDialog };
    }
    string Prompt(string title, string value, bool multi = false)
    {
        int h = multi ? 290 : 130;
        using (var d = Dialog(title, h))
        {
            var box = new TextBox { Text = value,          Multiline = multi,
                                    AcceptsReturn = multi, Bounds = new Rectangle(18, 20, 420, h - 90),
                                    BackColor = surface,   ForeColor = ink };
            d.Controls.Add(box);
            var ok = B("OK", () => d.DialogResult = DialogResult.OK, 90);
            var cancel = B(T("Hủy", "Cancel"), () => d.DialogResult = DialogResult.Cancel, 90);
            PlaceRight(d, ok, 18, h - 55);
            PlaceRight(d, cancel, 120, h - 55);
            d.CancelButton = cancel;
            if (!multi)
                d.AcceptButton = ok;
            return d.ShowDialog(this) == DialogResult.OK ? (multi ? box.Text : box.Text.Trim()) : null;
        }
    }
    void HookDrop(Control c)
    {
        if (!c.AllowDrop)
        {
            c.AllowDrop = true;
            c.DragEnter += (s, e) => e.Effect =
                e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            c.DragDrop += async (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null)
                {
                    nav = "send";
                    await Run(() => AddPaths(files));
                }
            };
        }
        foreach (Control child in c.Controls)
            HookDrop(child);
    }
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run",
                 ContextPath = @"Software\Classes\*\shell\NearDrop";
    bool StartupEnabled()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunPath))
        {
            if (k == null)
                return false;
            string name = k.GetValue("Shend") != null ? "Shend" : "NearDrop";
            if (k.GetValue(name) == null)
                return false;
            using (var a = Registry.CurrentUser.OpenSubKey(
                       @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"))
            {
                var v = a == null ? null : a.GetValue(name) as byte[];
                return v == null || v.Length == 0 || (v[0] & 1) == 0;
            }
        }
    }
    bool StartHidden()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Shadrowsily\Shend")) return Convert.ToInt32(
            k == null ? 1 : k.GetValue("StartHidden", 1)) != 0;
    }
    void SaveStartup(bool enabled)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RunPath))
        {
            if (enabled)
                k.SetValue("Shend", "\"" + Application.ExecutablePath + "\"" + (StartHidden() ? " --hidden" : ""));
            else
                k.DeleteValue("Shend", false);
            k.DeleteValue("NearDrop", false);
        }
        if (enabled && !StartupEnabled())
            throw new Exception(T("Bật Shend trong Startup apps của Windows", "Enable Shend in Windows Startup apps"));
    }
    bool ContextEnabled()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(ContextPath)) return k != null;
    }
    void SetContext(bool enabled)
    {
        if (enabled)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(ContextPath))
            {
                k.SetValue("", T("Gửi bằng Shend", "Send with Shend"));
                k.SetValue("Icon", Application.ExecutablePath + ",0");
                using (var cmd = k.CreateSubKey("command"))
                    cmd.SetValue("", "\"" + Application.ExecutablePath + "\" \"%1\"");
            }
        }
        else
            Registry.CurrentUser.DeleteSubKeyTree(ContextPath, false);
    }
    async Task Smoke()
    {
        await AddPaths(new[] { Path.Combine(Application.StartupPath, "server.cjs"),
                               Path.Combine(Application.StartupPath, "public") });
        await Call("text", new { text = "Shend" });
        await RefreshState();
        if (Items(state, "selected").Count != 3)
            throw new Exception("Selection");
        foreach (string page in navigation.Keys)
        {
            nav = page;
            RenderPage();
            if (body.Controls.Count < 2)
                throw new Exception(page);
        }
        await Call("clear", new {});
        if (HasArg("--memory-test"))
        {
            var samples = new List<object>();
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < 60; i++)
                {
                    nav = new[] { "send", "activity", "settings" }[i % 3];
                    renderKey = "";
                    RenderPage();
                    await Task.Delay(10);
                }
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                using (var proc = Process.GetCurrentProcess())
                    samples.Add(new { pass = pass, managed = GC.GetTotalMemory(false),
                                      privateBytes = proc.PrivateMemorySize64, handles = proc.HandleCount });
            }
            File.WriteAllText(Path.Combine(Application.StartupPath, "memory-result.json"), json.Serialize(samples));
        }
        Hide();
        Restore();
        await RefreshState();
        if (backend.HasExited || Items(state, "selected").Count != 0)
            throw new Exception("Restore");
    }
    static Dictionary<string, object> D(object x)
    {
        return x as Dictionary<string, object> ?? new Dictionary<string, object>();
    }
    static object G(Dictionary<string, object> d, string k)
    {
        object v;
        return d.TryGetValue(k, out v) ? v : null;
    }
    static string S(Dictionary<string, object> d, string k)
    {
        return Convert.ToString(G(d, k));
    }
    static double N(Dictionary<string, object> d, string k)
    {
        return Convert.ToDouble(G(d, k));
    }
    static bool Flag(Dictionary<string, object> d, string k)
    {
        return Convert.ToBoolean(G(d, k));
    }
    static List<Dictionary<string, object>> Items(Dictionary<string, object> d, string k)
    {
        var list = new List<Dictionary<string, object>>();
        var a = G(d, k) as object[];
        if (a != null)
            foreach (var x in a)
                list.Add(D(x));
        return list;
    }
    static bool Active(string k)
    {
        return k == "waiting" || k == "receiving" || k == "sending" || k == "verifying";
    }
    string StatusText(string k)
    {
        switch (k)
        {
        case "waiting":
            return T("Chờ xác nhận", "Pending");
        case "sending":
            return T("Đang gửi", "Sending");
        case "receiving":
            return T("Đang nhận", "Receiving");
        case "completed":
            return T("Hoàn tất", "Completed");
        case "failed":
            return T("Thất bại", "Failed");
        case "cancelled":
            return T("Đã hủy", "Cancelled");
        case "rejected":
            return T("Đã từ chối", "Rejected");
        case "expired":
            return T("Hết hạn", "Expired");
        case "verifying":
            return T("Đang kiểm tra", "Verifying");
        default:
            return k;
        }
    }
    static string SizeText(double n)
    {
        int i = 0;
        while (n >= 1024 && i < 4)
        {
            n /= 1024;
            i++;
        }
        return n.ToString("0.#") + " " + new[] { "B", "KB", "MB", "GB", "TB" }[i];
    }
}
