// Duet Window (unofficial): a window of its own for Claude Duet on Windows.
// It opens the normal web page claude.ai/duet in Edge or Chrome's app mode, with its own browser profile.
// It never reads, clicks or changes anything inside that page, and it sends nothing anywhere itself.
// Built with the compiler that comes with Windows: build.cmd
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
[assembly: System.Reflection.AssemblyTitle("Duet Window (unofficial)")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

static class Win {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint tid, uint time);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int how);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc f, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}

class Settings {
    public string Hotkey = "Ctrl+Alt+D", Folder = "", ClaudeConfigDir = "", Browser = ""; public bool OnTop = false;
    public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DuetWindow");
    public static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }
    public static Settings Parse(IEnumerable<string> lines) {
        var s = new Settings();
        foreach (var raw in lines) {
            var line = raw.Trim(); int i = line.IndexOf('='); if (line.StartsWith("#") || i < 1) continue;
            string k = line.Substring(0, i).Trim().ToLowerInvariant(), v = line.Substring(i + 1).Trim().Trim('"');
            if (k == "hotkey") s.Hotkey = v; else if (k == "folder") s.Folder = v; else if (k == "browser") s.Browser = v;
            else if (k == "claudeconfigdir") s.ClaudeConfigDir = v; else if (k == "ontop") s.OnTop = v == "1";
        }
        return s;
    }
    public static Settings Load() { try { return Parse(File.ReadAllLines(FilePath, Encoding.UTF8)); } catch (IOException) { return new Settings(); } catch (UnauthorizedAccessException) { return new Settings(); } }
    public string[] Lines() { return new[] { "# Duet Window. Change a line, then restart the app.", "hotkey=" + Hotkey, "folder=" + Folder, "claudeconfigdir=" + ClaudeConfigDir, "browser=" + Browser, "ontop=" + (OnTop ? "1" : "0") }; }
    public bool TrySave(out string err) {
        err = null;
        try { Directory.CreateDirectory(Dir); File.WriteAllLines(FilePath, Lines(), new UTF8Encoding(false)); return true; }
        catch (IOException e) { err = e.Message; return false; }
        catch (UnauthorizedAccessException e) { err = e.Message; return false; }
    }
    public void Save() { string err; TrySave(out err); }
}

static class Core {
    public const string Page = "https://claude.ai/duet";
    /// <summary>With its full path, so a file of the same name next to this app can't be started instead</summary>
    public static string Notepad { get { return Path.Combine(Environment.SystemDirectory, "notepad.exe"); } }
    public static string Profile { get { return Path.Combine(Settings.Dir, "browser"); } }
    public static string FindBrowser(string wanted) {
        if (wanted != "" && Path.IsPathRooted(wanted) && File.Exists(wanted)) return wanted;
        foreach (var exe in new[] { "msedge.exe", "chrome.exe" })
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe)) {
                    var p = k == null ? null : k.GetValue("") as string;
                    if (p != null && File.Exists(p.Trim('"'))) return p.Trim('"');
                }
        return null;
    }
    public static string BrowserArgs(string profile) { return "--app=" + Page + " --user-data-dir=\"" + profile + "\" --no-first-run --no-default-browser-check --disable-sync --disable-extensions --disable-features=msImplicitSignin,msEdgeSyncConsent --window-size=1100,820"; }
    public static bool ParseHotkey(string text, out uint mod, out uint key) {
        mod = 0; key = 0;
        foreach (var part in text.Split('+')) {
            var p = part.Trim().ToLowerInvariant();
            if (p == "ctrl") mod |= 2; else if (p == "alt") mod |= 1; else if (p == "shift") mod |= 4; else if (p == "win") mod |= 8;
            else { Keys k; if (key != 0 || p.Length == 0) return false; if (p.Length == 1 && char.IsDigit(p[0])) p = "d" + p; if (!Enum.TryParse(p, true, out k)) return false; key = (uint)k; }
        }
        return mod != 0 && key != 0;
    }
    public static bool HasOurProfile(string c, string profile) {
        if (c == null || c.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        string q = "--user-data-dir=\"" + profile + "\"", u = "--user-data-dir=" + profile;
        if (c.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        int i = c.IndexOf(u, StringComparison.OrdinalIgnoreCase);
        return i >= 0 && (i + u.Length == c.Length || char.IsWhiteSpace(c[i + u.Length]));
    }
    /// <summary>The browser process that runs our own profile, 0 = none</summary>
    public static HashSet<uint> OurBrowsers(string customBrowser = "") {
        var found = new HashSet<uint>();
        var customExe = string.IsNullOrEmpty(customBrowser) ? "" : Path.GetFileName(customBrowser);
        try {
            using (var q = new ManagementObjectSearcher("SELECT ProcessId, Name, CommandLine FROM Win32_Process WHERE CommandLine LIKE '%--user-data-dir=%'"))
            using (var results = q.Get())
                foreach (ManagementObject p in results)
                    using (p) {
                        var name = p["Name"] as string ?? "";
                        bool okName = name.Equals("msedge.exe", StringComparison.OrdinalIgnoreCase) || name.Equals("chrome.exe", StringComparison.OrdinalIgnoreCase) || (customExe != "" && name.Equals(customExe, StringComparison.OrdinalIgnoreCase));
                        if (okName && HasOurProfile(p["CommandLine"] as string, Profile)) found.Add((uint)p["ProcessId"]);
                    }
        } catch (ManagementException) { } catch (COMException) { }
        return found;
    }
    /// <summary>A normal browser window ends in the browser's name, an app window doesn't</summary>
    public static bool IsAppTitle(string t) { return t.Length > 0 && !t.EndsWith("Edge") && !t.EndsWith("Google Chrome"); }
    public static IntPtr FindWindow(string customBrowser = "") {
        var ours = OurBrowsers(customBrowser); IntPtr hit = IntPtr.Zero; if (ours.Count == 0) return hit;
        Win.EnumWindows((h, l) => {
            uint pid; Win.GetWindowThreadProcessId(h, out pid); if (!ours.Contains(pid) || !Win.IsWindowVisible(h)) return true;
            var c = new StringBuilder(64); Win.GetClassName(h, c, 64); var t = new StringBuilder(200); Win.GetWindowText(h, t, 200);
            if (c.ToString() != "Chrome_WidgetWin_1" || !IsAppTitle(t.ToString())) return true;
            hit = h; return false;
        }, IntPtr.Zero);
        return hit;
    }
    public static string FindClaude() {
        var places = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".local\bin\claude.exe") };
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) { var dir = d.Trim().Trim('"'); try { if (dir.Length > 0 && Path.IsPathRooted(dir)) places.Add(Path.Combine(dir, "claude.exe")); } catch (ArgumentException) { } }
        return places.Find(File.Exists);
    }
    /// <summary>Claude Code's own Remote Control in a normal, visible window. The folder is never part of a command line</summary>
    public static ProcessStartInfo LinkStart(string claude, string folder, string configDir) { return ClaudeStart(claude, "remote-control", folder, configDir); }
    /// <summary>Claude Code by itself, so it can show its question whether you trust the folder. Only you answer that</summary>
    public static ProcessStartInfo TrustStart(string claude, string folder, string configDir) { return ClaudeStart(claude, "", folder, configDir); }
    static ProcessStartInfo ClaudeStart(string claude, string what, string folder, string configDir) {
        var i = new ProcessStartInfo(claude, what) { WorkingDirectory = folder, UseShellExecute = false };
        i.EnvironmentVariables.Remove("CLAUDE_CONFIG_DIR"); if (configDir != "") i.EnvironmentVariables["CLAUDE_CONFIG_DIR"] = configDir;
        foreach (var k in new[] { "ANTHROPIC_API_KEY", "CLAUDECODE", "CLAUDE_CODE_ENTRYPOINT" }) i.EnvironmentVariables.Remove(k);
        return i;
    }
}

class Tray : Form {
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name_ = "DuetWindow";
    readonly NotifyIcon icon = new NotifyIcon(); readonly Settings set = Settings.Load(); Process link; bool linking; readonly ToolStripMenuItem onTop, start, linkItem;
    IntPtr fgHook, lastFg; Win.WinEventProc fgProc; readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
    public Tray(EventWaitHandle again, bool quiet) {
        ShowInTaskbar = false; FormBorderStyle = FormBorderStyle.FixedToolWindow; WindowState = FormWindowState.Minimized; Opacity = 0; var force = Handle;
        fgProc = (hk, ev, hw, o, c, tid, tm) => {
            uint pid; Win.GetWindowThreadProcessId(hw, out pid);
            var cl = new StringBuilder(64); Win.GetClassName(hw, cl, 64); string s = cl.ToString();
            if (pid != myPid && s != "Shell_TrayWnd" && s != "NotifyIconOverflowWindow" && s != "TopLevelWindowForOverflowXamlIsland") lastFg = hw;
        };
        fgHook = Win.SetWinEventHook(3, 3, IntPtr.Zero, fgProc, 0, 0, 0);
        var m = new ContextMenuStrip();
        m.Items.Add("Open or hide Duet\t" + set.Hotkey, null, (s, e) => Toggle(false));
        m.Items.Add(onTop = new ToolStripMenuItem("Keep on top", null, (s, e) => { set.OnTop = !set.OnTop; SaveField(d => d.OnTop = set.OnTop); Pin(Core.FindWindow(set.Browser)); }));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(linkItem = new ToolStripMenuItem("Laptop link", null, (s, e) => Link()));
        m.Items.Add("Choose the laptop link's folder...", null, (s, e) => Choose());
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(start = new ToolStripMenuItem("Start with Windows", null, (s, e) => Autostart(!IsAuto())));
        m.Items.Add("Settings file", null, (s, e) => OpenSettings());
        m.Items.Add("Exit", null, (s, e) => Application.Exit());
        m.Opening += (s, e) => { onTop.Checked = set.OnTop; start.Checked = IsAuto(); linkItem.Text = Linked() ? "Laptop link is on (close its window to stop it)" : "Start the laptop link"; linkItem.Enabled = !linking && !Linked(); };
        icon.Icon = Draw(); icon.Text = "Duet Window (unofficial)"; icon.ContextMenuStrip = m; icon.Visible = true;
        icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Toggle(false); };
        uint mod, key;
        if (!Core.ParseHotkey(set.Hotkey, out mod, out key) || !Win.RegisterHotKey(Handle, 1, mod | 0x4000, key)) Say("The keys " + set.Hotkey + " are taken by another app. Pick others in the settings file.");
        ThreadPool.RegisterWaitForSingleObject(again, (o, t) => { try { BeginInvoke((Action)(() => Toggle(true))); } catch (InvalidOperationException) { } }, null, -1, false);
        if (!quiet) Toggle(true);
    }
    protected override void SetVisibleCore(bool v) { base.SetVisibleCore(false); }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x0312) Toggle(false); base.WndProc(ref m); }
    protected override void Dispose(bool d) { if (d) { if (fgHook != IntPtr.Zero) { Win.UnhookWinEvent(fgHook); fgHook = IntPtr.Zero; } Win.UnregisterHotKey(Handle, 1); icon.Visible = false; icon.Dispose(); } base.Dispose(d); }
    void Say(string t) { icon.ShowBalloonTip(6000, "Duet Window", t, ToolTipIcon.Info); }
    void SaveField(Action<Settings> update) {
        var disk = Settings.Load(); update(disk); string err;
        if (!disk.TrySave(out err)) Say("Couldn't save settings: " + err);
    }
    void OpenSettings() {
        if (!File.Exists(Settings.FilePath)) { string err; if (!set.TrySave(out err)) { Say("Couldn't save settings: " + err); return; } }
        try { Process.Start(new ProcessStartInfo(Core.Notepad, "\"" + Settings.FilePath + "\"") { UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception e) { Say("Couldn't open Notepad: " + e.Message); }
    }
    void Toggle(bool onlyShow) {
        var h = Core.FindWindow(set.Browser);
        if (h == IntPtr.Zero) {
            var b = Core.FindBrowser(set.Browser); if (b == null) { Say("Microsoft Edge or Google Chrome is needed."); return; }
            try {
                Directory.CreateDirectory(Core.Profile);
                using (Process.Start(new ProcessStartInfo(b, Core.BrowserArgs(Core.Profile)) { UseShellExecute = false })) { }
            } catch (Exception e) {
                if (e is System.ComponentModel.Win32Exception || e is IOException || e is UnauthorizedAccessException) { Say("Couldn't open the browser: " + e.Message); return; }
                throw;
            }
            if (set.OnTop) { int n = 0; var t = new System.Windows.Forms.Timer { Interval = 700 }; t.Tick += (s, e) => { var w = Core.FindWindow(set.Browser); if (w != IntPtr.Zero || ++n > 15) { t.Dispose(); Pin(w); } }; t.Start(); }
            return;
        }
        var fg = Win.GetForegroundWindow();
        if (!onlyShow && !Win.IsIconic(h) && (fg == h || lastFg == h)) { Win.ShowWindowAsync(h, 6); return; }
        if (Win.IsIconic(h)) Win.ShowWindowAsync(h, 9);
        Win.SetForegroundWindow(h); Pin(h);
    }
    void Pin(IntPtr h) { if (h != IntPtr.Zero) Win.SetWindowPos(h, new IntPtr(set.OnTop ? -1 : -2), 0, 0, 0, 0, 0x13); }
    bool Linked() { try { return link != null && !link.HasExited; } catch (InvalidOperationException) { return false; } }
    bool Choose() {
        using (var d = new FolderBrowserDialog { Description = "Claude Code will work in this folder when Duet hands it a job. Choose one project folder, not your whole user folder.", SelectedPath = set.Folder }) {
            if (d.ShowDialog() != DialogResult.OK) return false;
            if (d.SelectedPath.TrimEnd('\\').Equals(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase) || Path.GetPathRoot(d.SelectedPath) == d.SelectedPath) { Say("That's your whole user folder or drive. Choose one project folder inside it."); return false; }
            set.Folder = d.SelectedPath; SaveField(x => x.Folder = set.Folder); return true;
        }
    }
    void Link() {
        if (linking || Linked()) return;
        linking = true;
        try {
            var c = Core.FindClaude(); if (c == null) { Say("Claude Code isn't installed. See code.claude.com/docs"); return; }
            if (!Directory.Exists(set.Folder) && !Choose()) return;
            if (MessageBox.Show("Claude Code's Remote Control starts in\n" + set.Folder + "\n\nDuet can then hand it jobs for this folder. Claude Code still asks you before risky steps, as you set it up. Close its window to end the link.", "Start the laptop link?", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Process proc;
            try { proc = Process.Start(Core.LinkStart(c, set.Folder, set.ClaudeConfigDir)); } catch (System.ComponentModel.Win32Exception e) { Say("It didn't start: " + e.Message); return; }
            if (link != null) link.Dispose();
            link = proc;
            // Claude Code ends at once in a folder it doesn't know, or without a sign-in. Its window is gone before anyone can read why
            int n = 0; var t = new System.Windows.Forms.Timer { Interval = 1000 };
            t.Tick += (s, e) => {
                if (!proc.HasExited) { if (++n >= 15) t.Dispose(); return; }
                t.Dispose();
                if (proc.ExitCode != 0 && proc.ExitCode != unchecked((int)0xC000013A)) Trust(c);
            };
            t.Start();
        } finally { linking = false; }
    }
    void Trust(string claude) {
        if (MessageBox.Show("Claude Code ended right away. Most often it doesn't know this folder yet, or you aren't signed in.\n\nOpen Claude Code in\n" + set.Folder + "\nnow? Answer its questions there, type /exit, then start the laptop link again.", "The laptop link didn't start", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
        try { Process.Start(Core.TrustStart(claude, set.Folder, set.ClaudeConfigDir)); } catch (System.ComponentModel.Win32Exception e) { Say("It didn't start: " + e.Message); }
    }
    static bool IsAuto() { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name_) != null; } catch (System.Security.SecurityException) { return false; } catch (UnauthorizedAccessException) { return false; } }
    void Autostart(bool on) {
        try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue(Name_, "\"" + Application.ExecutablePath + "\" --quiet"); else k.DeleteValue(Name_, false); }
        catch (System.Security.SecurityException e) { Say("Couldn't change startup setting: " + e.Message); }
        catch (UnauthorizedAccessException e) { Say("Couldn't change startup setting: " + e.Message); }
    }
    public static Icon Draw() {
        using (var b = new Bitmap(32, 32)) using (var g = Graphics.FromImage(b)) {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var f = new SolidBrush(Color.FromArgb(38, 70, 83))) g.FillEllipse(f, 1, 1, 30, 30);
            using (var f = new SolidBrush(Color.FromArgb(233, 196, 106))) { g.FillEllipse(f, 7, 11, 10, 10); g.FillEllipse(f, 16, 11, 10, 10); }
            return Icon.FromHandle(b.GetHicon());
        }
    }
}

static class Program {
    static int Test() {
        int bad = 0; Action<string, bool> ok = (n, r) => { Console.WriteLine((r ? "ok    " : "WRONG ") + n); if (!r) bad++; };
        uint m, k; ok("hotkey", Core.ParseHotkey("Ctrl+Alt+D", out m, out k) && m == 3 && k == 0x44); ok("digit hotkey", Core.ParseHotkey("win+shift+7", out m, out k) && m == 12 && k == 0x37);
        foreach (var x in new[] { "D", "", "Ctrl+", "Ctrl+Nope", "Ctrl+A+B" }) ok("refuses '" + x + "'", !Core.ParseHotkey(x, out m, out k));
        var s = Settings.Parse(new[] { "# x", "hotkey = Ctrl+Alt+Q", "folder=\"C:\\a=b\"", "ontop=1", "junk", "=1" }); ok("settings", s.Hotkey == "Ctrl+Alt+Q" && s.Folder == "C:\\a=b" && s.OnTop);
        var r2 = Settings.Parse(s.Lines()); ok("settings round trip", r2.Folder == s.Folder && r2.OnTop && r2.Hotkey == s.Hotkey);
        ok("profile match quoted & unquoted", Core.HasOurProfile("msedge.exe --user-data-dir=\"C:\\p\\b\"", "C:\\p\\b") && Core.HasOurProfile("chrome.exe --user-data-dir=C:\\p\\b --app=x", "C:\\p\\b") && !Core.HasOurProfile("chrome.exe --user-data-dir=C:\\p\\b2", "C:\\p\\b") && !Core.HasOurProfile("chrome.exe --type=gpu --user-data-dir=\"C:\\p\\b\"", "C:\\p\\b"));
        ok("relative browser refused", Core.FindBrowser("DuetWindow.cs") != "DuetWindow.cs");
        ok("only claude.ai opens", Core.BrowserArgs("p").StartsWith("--app=https://claude.ai/duet ")); ok("app window, not a tab", Core.IsAppTitle("Claude Duet - Claude") && !Core.IsAppTitle("Start - Personal - Microsoft\u200b Edge") && !Core.IsAppTitle("x - Google Chrome") && !Core.IsAppTitle("")); ok("a browser is found", Core.FindBrowser("") != null);
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", "other"); Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "x");
        var i = Core.LinkStart("claude.exe", "C:\\my & folder", ""); ok("link: folder stays out of the command", i.Arguments == "remote-control" && i.WorkingDirectory == "C:\\my & folder" && !i.UseShellExecute);
        ok("link: right login, no key passed on", !i.EnvironmentVariables.ContainsKey("CLAUDE_CONFIG_DIR") && !i.EnvironmentVariables.ContainsKey("ANTHROPIC_API_KEY")); ok("first visit: Claude Code asks by itself", Core.TrustStart("c", "C:\\", "").Arguments == ""); ok("link: chosen login", Core.LinkStart("c", "C:\\", "D:\\cfg").EnvironmentVariables["CLAUDE_CONFIG_DIR"] == "D:\\cfg");
        ok("Windows' own Notepad", Path.IsPathRooted(Core.Notepad) && File.Exists(Core.Notepad)); ok("the browser has a full path", Path.IsPathRooted(Core.FindBrowser("") ?? ""));
        using (var ic = Tray.Draw()) ok("icon", ic.Width == 32);
        Console.WriteLine(bad == 0 ? "all right" : bad + " wrong"); return bad;
    }
    [STAThread] static int Main(string[] a) {
        if (a.Length > 0 && a[0] == "--test") return Test();
        bool first; using (var one = new Mutex(true, "Local\\DuetWindow", out first)) using (var again = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DuetWindowShow")) {
            if (!first) { again.Set(); return 0; }
            Win.SetProcessDPIAware(); Application.EnableVisualStyles(); using (var t = new Tray(again, a.Length > 0 && a[0] == "--quiet")) Application.Run(); return 0;
        }
    }
}
