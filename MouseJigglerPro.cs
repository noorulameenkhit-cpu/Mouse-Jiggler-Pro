// Mouse Jiggler Pro - inspired by arkane-systems/mousejiggler. Build with build.bat.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
}

class MainForm : Form
{
    const string StopName = "MouseJigglerPro.Stop";
    static readonly string[] Modes = { "Normal", "Zen", "Circle", "Linear" };
    static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MouseJigglerPro.ini");

    CheckBox jiggle = new CheckBox(), showSettings = new CheckBox(), random = new CheckBox(), lockPause = new CheckBox();
    ComboBox mode = new ComboBox();
    NumericUpDown seconds = new NumericUpDown(), distance = new NumericUpDown();
    TableLayoutPanel settings = new TableLayoutPanel();
    Label status = new Label();
    NotifyIcon tray = new NotifyIcon();
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Random rng = new Random();
    Native.POINT lastPos;
    DateTime quietSince = DateTime.Now;
    int wait = 60, direction = 1;
    bool locked, startMinimized;
    EventWaitHandle stopSignal;

    public MainForm(string[] args, EventWaitHandle stop)
    {
        stopSignal = stop;
        Text = "Mouse Jiggler Pro";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10);
        Icon = SystemIcons.Application;

        var page = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(12) };
        jiggle.Text = "Jiggling?";
        showSettings.Text = "Settings...";
        random.Text = "Random interval";
        lockPause.Text = "Pause when Windows is locked";
        foreach (var box in new[] { jiggle, showSettings, random, lockPause }) box.AutoSize = true;

        mode.DropDownStyle = ComboBoxStyle.DropDownList;
        mode.Items.AddRange(Modes);
        mode.SelectedIndex = 0;
        seconds.Minimum = 1; seconds.Maximum = 10800; seconds.Value = 60;
        distance.Minimum = 1; distance.Maximum = 120; distance.Value = 1;

        settings.AutoSize = true;
        settings.ColumnCount = 2;
        AddRow("Mode", mode);
        AddRow("Interval (seconds)", seconds);
        AddRow("Distance", distance);
        settings.Controls.Add(random); settings.SetColumnSpan(random, 2);
        settings.Controls.Add(lockPause); settings.SetColumnSpan(lockPause, 2);
        settings.Visible = false;

        var minimize = new Button { Text = "Minimize to tray", AutoSize = true };
        minimize.Click += delegate { HideToTray(); };
        status.AutoSize = true;
        status.MinimumSize = new Size(260, 0);
        page.Controls.AddRange(new Control[] { jiggle, showSettings, settings, status, minimize });
        Controls.Add(page);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, delegate { ShowWindow(); });
        menu.Items.Add("Start / stop jiggling", null, delegate { jiggle.Checked = !jiggle.Checked; });
        menu.Items.Add("Exit", null, delegate { Close(); });
        tray.Icon = SystemIcons.Application;
        tray.Text = Text;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowWindow(); };

        LoadSettings();
        ApplyArguments(args);

        showSettings.CheckedChanged += delegate { settings.Visible = showSettings.Checked; };
        settings.Visible = showSettings.Checked;
        jiggle.CheckedChanged += delegate { Restart(); };
        seconds.ValueChanged += delegate { Restart(); };
        random.CheckedChanged += delegate { Restart(); };
        SystemEvents.SessionSwitch += OnSession;
        Restart();
        timer.Interval = 200;
        timer.Tick += delegate { Tick(); };
        timer.Start();
    }

    void AddRow(string text, Control control)
    {
        settings.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left });
        settings.Controls.Add(control);
    }

    void Restart()
    {
        quietSince = DateTime.Now;
        Native.GetCursorPos(out lastPos);
        NextWait();
    }

    void NextWait()
    {
        wait = random.Checked ? rng.Next(1, (int)seconds.Value + 1) : (int)seconds.Value;
    }

    void Tick()
    {
        if (stopSignal.WaitOne(0)) jiggle.Checked = false;

        // Real mouse movement restarts the countdown, so the app never fights the user.
        Native.POINT now;
        Native.GetCursorPos(out now);
        if (now.X != lastPos.X || now.Y != lastPos.Y) { quietSince = DateTime.Now; lastPos = now; }

        if (!jiggle.Checked) { status.Text = "Stopped  (Ctrl+Shift+J)"; return; }
        if (locked && lockPause.Checked) { status.Text = "Paused: Windows is locked"; quietSince = DateTime.Now; return; }

        double left = wait - (DateTime.Now - quietSince).TotalSeconds;
        if (left <= 0)
        {
            Jiggle(now);
            Native.GetCursorPos(out lastPos);
            quietSince = DateTime.Now;
            NextWait();
            left = wait;
        }
        status.Text = "Next jiggle in " + Math.Ceiling(left) + " s";
    }

    void Nudge(int dx, int dy)
    {
        Native.mouse_event(1, dx, dy, 0, UIntPtr.Zero);
    }

    void Jiggle(Native.POINT start)
    {
        int size = (int)distance.Value * 3;
        switch ((string)mode.SelectedItem)
        {
            case "Zen":
                Nudge(0, 0);
                return;
            case "Normal":
                Nudge(size * direction, size * direction);
                direction = -direction;
                return;
            case "Linear":
                Nudge(size * direction, 0);
                direction = -direction;
                return;
            default:
                for (int i = 0; i <= 36; i++)
                {
                    double a = i * Math.PI / 18;
                    Native.SetCursorPos(start.X + (int)(size * (Math.Cos(a) - 1)), start.Y + (int)(size * Math.Sin(a)));
                    Thread.Sleep(8);
                }
                Native.SetCursorPos(start.X, start.Y);
                Nudge(0, 0);
                return;
        }
    }

    void OnSession(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
        if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
    }

    void LoadSettings()
    {
        try
        {
            foreach (var line in File.ReadAllLines(SettingsFile))
            {
                var parts = line.Split('=');
                if (parts.Length == 2) Set(parts[0], parts[1]);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Set(string key, string value)
    {
        int n;
        bool number = int.TryParse(value, out n);
        if (key == "mode")
        {
            for (int i = 0; i < Modes.Length; i++)
                if (string.Equals(Modes[i], value, StringComparison.OrdinalIgnoreCase)) mode.SelectedIndex = i;
        }
        else if (key == "seconds" && number) seconds.Value = Math.Max(seconds.Minimum, Math.Min(seconds.Maximum, n));
        else if (key == "distance" && number) distance.Value = Math.Max(distance.Minimum, Math.Min(distance.Maximum, n));
        else if (key == "random") random.Checked = value == "True";
        else if (key == "lock") lockPause.Checked = value == "True";
    }

    void ApplyArguments(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i], next = i + 1 < args.Length ? args[i + 1] : "";
            if (a == "-j" || a == "--jiggle") jiggle.Checked = true;
            else if (a == "-m" || a == "--minimized") startMinimized = true;
            else if (a == "-g" || a == "--settings") showSettings.Checked = true;
            else if (a == "-r" || a == "--random") random.Checked = true;
            else if (a == "-l" || a == "--respect-locked-state") lockPause.Checked = true;
            else if (a == "-o" || a == "--mode") Set("mode", next);
            else if (a == "-s" || a == "--seconds") Set("seconds", next);
            else if (a == "-d" || a == "--distance") Set("distance", next);
        }
    }

    void SaveSettings()
    {
        try
        {
            File.WriteAllLines(SettingsFile, new[] {
                "mode=" + mode.SelectedItem, "seconds=" + seconds.Value, "distance=" + distance.Value,
                "random=" + random.Checked, "lock=" + lockPause.Checked });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void HideToTray() { tray.Visible = true; Hide(); }

    void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        tray.Visible = false;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (startMinimized) HideToTray();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RegisterHotKey(Handle, 1, 0x0002 | 0x0004, (uint)Keys.J); // Ctrl+Shift+J
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) jiggle.Checked = !jiggle.Checked;
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveSettings();
        SystemEvents.SessionSwitch -= OnSession;
        Native.UnregisterHotKey(Handle, 1);
        tray.Dispose();
        base.OnFormClosing(e);
    }

    [STAThread]
    static void Main(string[] args)
    {
        bool first;
        using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopName, out first))
        {
            if (Array.IndexOf(args, "--stop-jiggling") >= 0)
            {
                if (!first) stop.Set();
                Environment.ExitCode = first ? 1 : 0;
                return;
            }
            if (!first) { MessageBox.Show("Mouse Jiggler Pro is already running."); return; }
            Application.EnableVisualStyles();
            Application.Run(new MainForm(args, stop));
        }
    }
}
