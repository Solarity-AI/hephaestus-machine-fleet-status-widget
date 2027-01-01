// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// Machines widget: a narrow capsule above the Windows taskbar that shows the computers listed in config.json in the
// data folder (live-reloaded; with none, this PC alone) as cells, each the machine's full name over a state bar (and its
// score for today when set up), at the System Stats widget's size, with exactly 3 states: green = working (reachable, and a job
// (the plan feed, a JSON file config.json names, or a claude -p run without one) or a check runs there, or the feed has a plan draft
// of the last 15 min); yellow = idle (reachable, none of the 3 known, with the reason);
// red = offline (ssh fails, the check did not answer in time, or it has not been checked yet; this PC is never red).
// Problems (signed out, old heartbeat, full disk) are listed in the card but do not change the colour.
// A left click shows a card (the next click on the pill, or a click outside, closes it; hover never opens it) with each machine's state, hardware, running jobs with
// their account, model, ETA and checks, gh and Claude sign-in, Docker and CI runners; right-click opens the menu; drag moves it.
// The menu, as in the AI usage widgets: a Windows notification when a machine stays offline for 5, 10, 15 or 30 min
// (Alerts; Snooze alerts for 1 hour or until tomorrow morning), a Compact pill (state dots only) and Show on every
// taskbar (a pill on each other monitor's taskbar too). Show all machines opens a searchable, sortable list; the
// extended view has each machine's uptime over the last 15 days (history.json); Edit config opens config.json.
// Data, collected on a background thread every 60 s (the menu's Refresh every: 1, 2, 5 or 10 min): Olympus machine heartbeats (the olympus_machines MCP tool, with
// the Bearer token Claude Code already keeps in ~/.claude.json; never logged), one read-only ssh probe per remote
// machine (Windows OpenSSH, no console window) that also reads the plan feed's file where config.json says it is, and the
// GitHub runner lists via gh. While the extended view is open, each machine's Claude Code usage (5-hour limit) from its own
// `claude -p /usage` every 5 min (a Mac: the Claude usage widget's reading.json).
// The last result goes to ~/.local/state/machines-widget/status.json, with a small rotating widget.log next to it.
// Built by install.ps1 with Windows' own C# 5 compiler, so it uses no newer C# features.
// Install gate (no window, no network): --selftest <report> writes one line per offline check and ends "N passed, M
// failed"; install.ps1 keeps a new build only when it exits 0 (otherwise it puts the previous exe back).
// Test modes (no window, no network; tests/run-tests.ps1 runs all 6): --test-plan <transcript.jsonl> <out> writes the
// session parse; --test-levels <cases> <out> writes "name => level" per case; --test-probe <out> writes the Windows
// probe's command lengths and checks replayed ssh answers; --test-ux <out> writes the focused card rows, footer, menu and pill cells; --test-strip <out>
// writes the widget strip and other-taskbar placement; --render-sample <dir> writes status.json and pill/card/details
// PNGs at both screen scales from fixed sample data with every state, plus the first-run state, a squeezed card, the
// compact pill, the card while alerts are snoozed, the menu, the all-machines list and a 3-machine config.
// Test modes and --render-sample never read config.json, history.json or settings.txt.
// --save-score-token: reads the company dashboard's day-score read token from standard input and saves it with DPAPI
// (this Windows user only) as score-token.dat; then each machine's score for today shows on the pill, card and extended
// view, read every 5 min (an empty input removes it, which turns the scores off).
// Live modes (no window, but they collect for real: ssh to every machine and the Olympus call; never in tests or by an
// agent): --render <dir> writes the same PNGs from a real collection; --render-focus <dir> the card with each machine
// in focus; --render-details <dir> the extended view, with the usage checks.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MachinesWidget
{
    internal static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT dst, ref SIZE size, IntPtr hdcSrc, ref POINT src, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern int GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfoW(IntPtr mon, ref MONITORINFO mi);
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateJobObjectW(IntPtr attr, string name);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool TerminateJobObject(IntPtr job, uint exitCode);

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, GW_HWNDPREV = 3;
        public const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int Width { get { return Right - Left; } } public int Height { get { return Bottom - Top; } } }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int cx, int cy) { CX = cx; CY = cy; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }

        public static string ClassOf(IntPtr h) { StringBuilder sb = new StringBuilder(256); GetClassNameW(h, sb, sb.Capacity); return sb.ToString(); }
        public static MONITORINFO Monitor(IntPtr h)
        {
            MONITORINFO mi = new MONITORINFO(); mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi);
            return mi;
        }

        // The full path of a process's exe, or null when Windows does not tell (PROCESS_QUERY_LIMITED_INFORMATION).
        public static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                StringBuilder sb = new StringBuilder(1024); int size = sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { CloseHandle(h); }
        }
    }

    // ------------------------------------------------------------------ JSON (Windows' own serializer, no packages)
    internal static class J
    {
        static JavaScriptSerializer Make() { JavaScriptSerializer s = new JavaScriptSerializer(); s.MaxJsonLength = int.MaxValue; s.RecursionLimit = 512; return s; }
        public static object Parse(string text) { try { return Make().DeserializeObject(text); } catch { return null; } }
        public static string Write(object o) { return Make().Serialize(o); }
        public static object Get(object o, string key)
        {
            IDictionary<string, object> d = o as IDictionary<string, object>; object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }
        public static object At(object o, params string[] keys) { foreach (string k in keys) { o = Get(o, k); if (o == null) return null; } return o; }
        public static string Str(object o) { return o as string; }
        public static double? Num(object o)
        {
            if (o == null || o is string || o is bool) return null;
            try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { return null; }
        }
        public static bool? Bool(object o) { return o is bool ? (bool?)(bool)o : null; }
        // Every ISO time read from JSON (heartbeats, the plan feed, scores) goes through here: one without a zone is
        // UTC, as machine data is; read as this PC's zone it moved by the PC's offset, so a dead heartbeat looked
        // fresh for hours. null when the text is no time.
        public static DateTimeOffset? Time(string s)
        {
            DateTimeOffset t;
            return DateTimeOffset.TryParse(s ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t) ? (DateTimeOffset?)t : null;
        }
        // Unix seconds (whole or fractional) to UTC DateTimeOffset; null when missing, non-finite or outside DateTimeOffset's range.
        public static DateTimeOffset? Unix(double? seconds)
        {
            if (!seconds.HasValue || double.IsNaN(seconds.Value) || double.IsInfinity(seconds.Value)) return null;
            if (seconds.Value < -62135596800.0 || seconds.Value > 253402300799.0) return null;
            return DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Floor(seconds.Value * 1000.0));
        }
        public static object[] Arr(object o)
        {
            object[] a = o as object[]; if (a != null) return a;
            System.Collections.ArrayList l = o as System.Collections.ArrayList;
            return l != null ? l.ToArray() : new object[0];
        }
        // The JSON string literal whose opening quote is text[start], decoded; null when there is none.
        public static string StringAt(string text, int start)
        {
            if (string.IsNullOrEmpty(text) || start < 0 || start >= text.Length || text[start] != '"') return null;
            int i = start + 1;
            while (i < text.Length && text[i] != '"') i += text[i] == '\\' ? 2 : 1;
            if (i >= text.Length) return null;
            try { return Make().Deserialize<string>(text.Substring(start, i - start + 1)); } catch { return null; }
        }
    }

    // Cutting text to a length: never between the 2 UTF-16 halves of an emoji (a half draws as a box and saves as U+FFFD).
    internal static class Text
    {
        // The first max characters, 1 fewer when the last would be half an emoji.
        public static string Head(string s, int max)
        {
            if (s == null || s.Length <= max) return s;
            int cut = Math.Max(0, max);
            if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;
            return s.Substring(0, cut);
        }
        // s when it fits in max characters, else its head and the tail ("..." or "…") within max.
        public static string Cut(string s, int max, string tail)
        {
            if (s == null || s.Length <= max) return s;
            if (max <= 0) return "";
            string t = tail ?? "";
            return max <= t.Length ? Head(t, max) : Head(s, max - t.Length) + t;
        }
        // s when it fits in max characters, else as many of its whole words as do, then "…". A word longer than half of that (a path) ends
        // at one of its own parts.
        public static string Words(string s, int max)
        {
            if (s == null || s.Length <= max) return s;
            int end = Math.Max(0, max - 1), at = s.LastIndexOf(' ', end);
            if (at * 2 < end) for (at = end; at > 0 && (char.IsLetterOrDigit(s[at]) || !char.IsLetterOrDigit(s[at - 1])); at--) { }
            return s.Substring(0, Math.Max(0, at)).TrimEnd(' ', ',', ';', ':', '.', '·', '-', '–') + "…";
        }
        // The first whole character (both halves of an emoji), "" for an empty string.
        public static string First(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length > 1 && char.IsHighSurrogate(s[0]) && char.IsLowSurrogate(s[1]) ? s.Substring(0, 2) : s.Substring(0, 1);
        }
        // True when no half of an emoji stands alone.
        public static bool Whole(string s)
        {
            if (s == null) return true;
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i])) { if (i + 1 >= s.Length || !char.IsLowSurrogate(s[i + 1])) return false; i++; }
                else if (char.IsLowSurrogate(s[i])) return false;
            }
            return true;
        }
    }

    // ------------------------------------------------------------------ a session's task list, replayed from its tool calls
    internal sealed class Plan
    {
        public readonly List<string> Steps = new List<string>();
        public readonly List<string> Status = new List<string>();   // pending | in_progress | completed
        public bool Seen, FromTodo;

        public int Done { get { int n = 0; foreach (string s in Status) if (s == "completed") n++; return n; } }
        public int Total { get { return Steps.Count; } }
        public string Current { get { int i = Status.IndexOf("in_progress"); return i >= 0 ? Steps[i] : ""; } }
        public string Next { get { int i = Status.IndexOf("pending"); return i >= 0 ? Steps[i] : ""; } }

        // update_plan: "items" replaces the list; "done" (1-based) completes steps; "start" n makes step n the one in
        // progress; "advance" completes the step in progress and starts the next pending one. wrap_up completes all.
        // TodoWrite (Claude Code CLI) replaces the list with its "todos".
        public void Apply(string tool, object input)
        {
            if (tool == "TodoWrite") { Replace(J.Arr(J.Get(input, "todos"))); FromTodo = true; return; }
            if (tool == "mcp__ccd_turn__wrap_up") { for (int i = 0; i < Status.Count; i++) Status[i] = "completed"; Seen = true; return; }
            if (tool != "mcp__ccd_turn__update_plan") return;
            object items = J.Get(input, "items");
            if (items != null) { Replace(J.Arr(items)); FromTodo = false; }
            foreach (object d in J.Arr(J.Get(input, "done")))
            {
                double? n = J.Num(d);
                if (n.HasValue && n.Value >= 1 && n.Value <= Status.Count && n.Value == Math.Floor(n.Value)) Set((int)n.Value - 1, "completed");
            }
            double? start = J.Num(J.Get(input, "start"));
            if (start.HasValue && start.Value >= 1 && start.Value <= Status.Count && start.Value == Math.Floor(start.Value))
            {
                int s = (int)start.Value - 1;
                for (int i = 0; i < Status.Count; i++) if (i != s && Status[i] == "in_progress") Status[i] = "pending";
                Status[s] = "in_progress";
            }
            if (J.Bool(J.Get(input, "advance")) == true) Advance();
            Seen = true;
        }

        void Replace(object[] items)
        {
            Steps.Clear(); Status.Clear();
            foreach (object it in items)
            {
                string st = J.Str(J.Get(it, "status")) ?? "pending";
                if (st != "in_progress" && st != "completed") st = "pending";
                Steps.Add((J.Str(J.Get(it, "content")) ?? "").Trim());
                Status.Add(st);
            }
            Seen = true;
        }

        void Set(int i, string st) { if (i >= 0 && i < Status.Count) Status[i] = st; }

        void Advance()
        {
            int cur = Status.IndexOf("in_progress");
            if (cur >= 0) Status[cur] = "completed";
            for (int i = cur + 1; i < Status.Count; i++) if (Status[i] == "pending") { Status[i] = "in_progress"; return; }
            for (int i = 0; i < Status.Count; i++) if (Status[i] == "pending") { Status[i] = "in_progress"; return; }
        }
    }

    // ------------------------------------------------------------------ reads one Claude Code transcript, line by line
    internal sealed class SessionParser
    {
        public string CustomTitle, OtherTitle, Cwd, Entry, LastPrompt;
        public bool HasAssistant;
        public readonly Plan Plan = new Plan();
        readonly HashSet<string> seen = new HashSet<string>();
        static readonly string[] Tools = { "\"name\":\"mcp__ccd_turn__update_plan\",\"input\"", "\"name\":\"mcp__ccd_turn__wrap_up\",\"input\"", "\"name\":\"TodoWrite\",\"input\"" };

        public string Title { get { return !string.IsNullOrEmpty(CustomTitle) ? CustomTitle : (OtherTitle ?? ""); } }

        public void Feed(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            // Request copies repeat earlier messages (and their tool calls) out of order: skip them.
            if (line.StartsWith("{\"type\":\"api-request", StringComparison.Ordinal)) return;
            if (line.StartsWith("{\"type\":\"custom-title\"", StringComparison.Ordinal)) { string t = Field(line, "\"customTitle\":"); if (!string.IsNullOrEmpty(t)) CustomTitle = t.Trim(); return; }
            if (line.StartsWith("{\"type\":\"ai-title\"", StringComparison.Ordinal) || line.StartsWith("{\"type\":\"summary\"", StringComparison.Ordinal))
            {
                string t = Field(line, "\"aiTitle\":") ?? Field(line, "\"title\":") ?? Field(line, "\"summary\":");
                if (!string.IsNullOrEmpty(t)) OtherTitle = t.Trim();
                return;
            }
            int ci = line.LastIndexOf("\"cwd\":\"", StringComparison.Ordinal);
            if (ci >= 0) { string c = J.StringAt(line, ci + 6); if (!string.IsNullOrEmpty(c)) Cwd = c; }
            if (Entry == null) { int ei = line.IndexOf("\"entrypoint\":\"", StringComparison.Ordinal); if (ei >= 0) Entry = J.StringAt(line, ei + 13); }
            // The owner's last typed prompt (tool results, hook feedback and other injected lines are skipped).
            if (line.IndexOf("\"type\":\"user\"", StringComparison.Ordinal) >= 0 && line.IndexOf("\"type\":\"assistant\"", StringComparison.Ordinal) < 0) { string pr = Prompts.Of(line); if (pr != null) LastPrompt = pr; return; }
            if (line.IndexOf("\"type\":\"assistant\"", StringComparison.Ordinal) < 0) return;
            HasAssistant = true;
            if (line.Length > 400000) return;
            bool tool = false;
            foreach (string t in Tools) if (line.IndexOf(t, StringComparison.Ordinal) >= 0) { tool = true; break; }
            if (!tool) return;
            object o = J.Parse(line);
            if (J.Str(J.Get(o, "type")) != "assistant" || J.Bool(J.Get(o, "isSidechain")) == true) return;
            foreach (object b in J.Arr(J.At(o, "message", "content")))
            {
                if (J.Str(J.Get(b, "type")) != "tool_use") continue;
                string id = J.Str(J.Get(b, "id")) ?? "";
                if (id.Length > 0 && !seen.Add(id)) continue;
                Plan.Apply(J.Str(J.Get(b, "name")) ?? "", J.Get(b, "input"));
            }
        }

        static string Field(string line, string key)
        {
            int i = line.IndexOf(key, StringComparison.Ordinal);
            return i < 0 ? null : J.StringAt(line, i + key.Length);
        }
    }

    internal sealed class SessionInfo
    {
        public string Project = "", Title = "", Entry = "", Step = "", File = "", Prompt = "";
        public int Done, Total, Agents;
        public double AgeMinutes;
        public bool HasPlan;

        public static SessionInfo From(SessionParser p, string file, double ageMinutes, int agents)
        {
            SessionInfo s = new SessionInfo();
            s.File = file ?? ""; s.AgeMinutes = double.IsNaN(ageMinutes) || double.IsInfinity(ageMinutes) ? 0 : Math.Max(0, ageMinutes); s.Agents = agents;
            s.Project = ProjectName(p.Cwd, s.File); s.Title = p.Title; s.Entry = p.Entry ?? ""; s.Prompt = p.LastPrompt ?? "";
            s.HasPlan = p.Plan.Seen && p.Plan.Total > 0;
            s.Done = p.Plan.Done; s.Total = p.Plan.Total;
            string cur = p.Plan.Current;
            string nxt = p.Plan.Next;
            if (!s.HasPlan) s.Step = "";
            else if (cur.Length > 0) s.Step = cur;
            else if (s.Done >= s.Total) s.Step = "all steps done";
            else s.Step = nxt.Length > 0 ? "next: " + nxt : "";
            return s;
        }

        // The project folder's name from the session's working folder; a worktree shows its repo; a home folder "home".
        public static string ProjectName(string cwd, string file)
        {
            if (!string.IsNullOrEmpty(cwd))
            {
                string c = cwd.Replace('\\', '/').TrimEnd('/');
                if (c.Length == 0) return "/";
                int wt = c.IndexOf("/.claude/worktrees/", StringComparison.OrdinalIgnoreCase);
                if (wt >= 0) return Last(c.Substring(0, wt)) + " (worktree)";
                if (Regex.IsMatch(c, "^(/Users/[^/]+|/home/[^/]+|[A-Za-z]:/Users/[^/]+)$", RegexOptions.IgnoreCase)) return "home";
                return Last(c);
            }
            string dir = (file ?? "").Replace('\\', '/').Split('/')[0];
            int p = dir.LastIndexOf("-Projects-", StringComparison.OrdinalIgnoreCase);
            return p >= 0 ? dir.Substring(p + 10) : dir;
        }

        static string Last(string path) { int i = path.LastIndexOf('/'); return i >= 0 ? path.Substring(i + 1) : path; }
    }

    // ------------------------------------------------------------------ the owner's last prompt in a session
    internal static class Prompts
    {
        public const int MaxLength = 300;
        // Text Claude Code or a hook puts into the user's turn, not something the owner typed.
        static readonly string[] Injected = { "<", "Stop hook feedback", "[Request interrupted", "[Your previous response", "Caveat:", "This session is being continued", "Base directory for this skill" };

        // The prompt text of a transcript's user line, cleaned and masked; null for tool results, meta and injected
        // lines. Works on a line the probe cut short (its JSON then does not parse) by reading the string loosely.
        public static string Of(string line)
        {
            // A line a tail cut into starts mid-way: never read as a prompt.
            if (string.IsNullOrEmpty(line) || !line.StartsWith("{", StringComparison.Ordinal)) return null;
            if (line.IndexOf("\"tool_use_id\"", StringComparison.Ordinal) >= 0 || line.IndexOf("\"isMeta\":true", StringComparison.Ordinal) >= 0
                || line.IndexOf("\"isSidechain\":true", StringComparison.Ordinal) >= 0) return null;
            string text = null;
            object o = line.Length < 300000 ? J.Parse(line) : null;
            if (o != null)
            {
                if (J.Str(J.Get(o, "type")) != "user" || J.Bool(J.Get(o, "isMeta")) == true || J.Bool(J.Get(o, "isSidechain")) == true) return null;
                object c = J.At(o, "message", "content");
                text = c as string;
                if (text == null)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (object b in J.Arr(c))
                    {
                        string t = J.Str(J.Get(b, "text"));
                        if (J.Str(J.Get(b, "type")) != "text" || t == null || t.TrimStart().StartsWith("<", StringComparison.Ordinal)) continue;
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(t);
                    }
                    text = sb.ToString();
                }
            }
            else text = Loose(line, "\"content\":\"") ?? Loose(line, "\"type\":\"text\",\"text\":\"");
            return Clean(text);
        }

        // A JSON string's text from just after its opening quote, up to its closing quote or the end of the line.
        static string Loose(string line, string key)
        {
            int i = line.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return null;
            StringBuilder sb = new StringBuilder();
            for (i += key.Length; i < line.Length && sb.Length < 4000; i++)
            {
                char ch = line[i];
                if (ch == '"') break;
                if (ch != '\\' || i + 1 >= line.Length) { sb.Append(ch); continue; }
                char e = line[++i];
                if (e == 'n' || e == 'r' || e == 't') sb.Append(' ');
                else if (e == 'u' && i + 4 < line.Length) { int cp; if (int.TryParse(line.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cp)) sb.Append((char)cp); i += 4; }
                else sb.Append(e);
            }
            return sb.ToString();
        }

        static readonly Regex Command = new Regex("^<command-message>.*?<command-name>(/[^<]+)</command-name>");
        static readonly Regex Args = new Regex("<command-args>(.*?)</command-args>");

        public static string Clean(string text)
        {
            if (text == null) return null;
            string t = Regex.Replace(text, "\\s+", " ").Trim();
            if (t.Length == 0) return null;
            // A slash command the owner typed is stored as tags: show it as typed ("/my-work-hours mixed 6 go").
            Match cmd = Command.Match(t);
            if (cmd.Success) t = (cmd.Groups[1].Value.Trim() + " " + Args.Match(t).Groups[1].Value.Trim()).Trim();
            foreach (string p in Injected) if (t.StartsWith(p, StringComparison.Ordinal)) return null;
            t = Mask(t);
            // Never cut between the 2 UTF-16 halves of an emoji: drop the whole character instead.
            return Text.Cut(t, MaxLength, "…");
        }

        // Token shapes are hidden before a prompt reaches the screen or status.json.
        static readonly Regex[] Secret = {
            new Regex("(?i)\\bbearer\\s+\\S+"),
            new Regex("(?i)\\b(password|passwd|pwd|token|secret|api[_-]?key)\\s*[:=]\\s*\\S+"),
            new Regex("\\b(gh[pousr]_[A-Za-z0-9]{16,}|github_pat_[A-Za-z0-9_]{16,}|sk-[A-Za-z0-9_\\-]{16,}|omcp_\\S+|AKIA[0-9A-Z]{16}|xox[abprs]-[A-Za-z0-9-]{10,})"),
            new Regex("[A-Za-z0-9+/_\\-]{40,}={0,2}") };

        public static string Mask(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = Secret[0].Replace(t, "Bearer [hidden]");
            t = Secret[1].Replace(t, "$1=[hidden]");
            t = Secret[2].Replace(t, "[hidden]");
            return Secret[3].Replace(t, "[hidden]");
        }
    }

    // ------------------------------------------------------------------ everything a machine is running (extended view)
    internal sealed class WorkRun { public string Id = "", Status = "", Worked = "", Hours = "", Left = "", Next = ""; public int Done, Total; }

    // Collected only while the extended view is open: work-hours runs, how long each `claude -p` run has been going,
    // and the Docker containers.
    internal sealed class WorkInfo
    {
        public List<WorkRun> Runs = new List<WorkRun>();
        public List<double> HeadlessMinutes = new List<double>();
        public List<string[]> Containers = new List<string[]>();   // name, status
        public bool Ok;
        public string Error = "";

        // Line 1 of `work-hours.js status <id>`: "Run <id> · <status> · <worked> of <h> h worked[, <left> left (hard
        // end ...)] · <done>/<total> tasks done".
        static readonly Regex RunLine = new Regex("^Run (\\S+) · (\\S+) · (.+?) of ([0-9.]+) h worked(?:, (.+?) left(?: \\(hard end .*?\\))?)? · (\\d+)/(\\d+) tasks done");

        public static WorkRun ParseRun(string line)
        {
            Match x = RunLine.Match(line ?? "");
            if (!x.Success) return null;
            WorkRun r = new WorkRun();
            r.Id = x.Groups[1].Value; r.Status = x.Groups[2].Value; r.Worked = x.Groups[3].Value; r.Hours = x.Groups[4].Value;
            r.Left = x.Groups[5].Success ? x.Groups[5].Value : "";
            int done, total;
            if (!int.TryParse(x.Groups[6].Value, NumberStyles.None, CultureInfo.InvariantCulture, out done)
                || !int.TryParse(x.Groups[7].Value, NumberStyles.None, CultureInfo.InvariantCulture, out total)) return null;
            r.Done = done; r.Total = total;
            return r;
        }

        // Seconds ("4210", Windows) or ps's elapsed time ("[[dd-]hh:]mm:ss", Linux and macOS), as minutes.
        public static double? Minutes(string s)
        {
            s = (s ?? "").Trim(); double v;
            if (s.IndexOf(':') < 0)
                return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 ? v / 60 : (double?)null;
            int days = 0, dash = s.IndexOf('-');
            if (dash > 0) { if (!int.TryParse(s.Substring(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out days)) return null; s = s.Substring(dash + 1); }
            string[] p = s.Split(':');
            if (p.Length < 2 || p.Length > 3) return null;
            double sec = 0;
            foreach (string part in p) { int n; if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return null; sec = sec * 60 + n; }
            return (double)days * 1440 + sec / 60;
        }

        // The work lines of a probe's answer: @@WRUN <status line 1>, @@WNEXT <its "Next:" line>, @@WHEAD <elapsed>,
        // @@WDOCK <name>|<status>, @@WEND.
        public static WorkInfo Parse(string output)
        {
            WorkInfo w = new WorkInfo();
            foreach (string raw in (output ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (!line.StartsWith("@@", StringComparison.Ordinal)) continue;
                int sp = line.IndexOf(' ');
                string tag = sp < 0 ? line : line.Substring(0, sp), rest = sp < 0 ? "" : line.Substring(sp + 1).Trim();
                switch (tag)
                {
                    case "@@WRUN": { WorkRun r = ParseRun(rest); if (r != null) w.Runs.Add(r); break; }
                    case "@@WNEXT": if (w.Runs.Count > 0) w.Runs[w.Runs.Count - 1].Next = rest.StartsWith("Next: ", StringComparison.Ordinal) ? rest.Substring(6) : rest; break;
                    case "@@WHEAD": { double? m = Minutes(rest); if (m.HasValue) w.HeadlessMinutes.Add(m.Value); break; }
                    case "@@WDOCK": { string[] p = rest.Split(new char[] { '|' }, 2); if (p[0].Length > 0) w.Containers.Add(new string[] { p[0], p.Length > 1 ? p[1] : "" }); break; }
                    case "@@WEND": w.Ok = true; break;
                }
            }
            w.HeadlessMinutes.Sort(); w.HeadlessMinutes.Reverse();
            if (!w.Ok) w.Error = "the work check's answer was cut off";
            return w;
        }
    }

    // ------------------------------------------------------------------ Claude Code plan limits (extended view)
    // The 5-hour and weekly limits of the Claude account signed in on one machine, from that machine's own
    // `claude -p "/usage"` (a local command: no AI request, no quota, no saved session; it prints "Current session: 18%
    // used · resets Nov 23, 10:20am (America/New_York)" and "Current week (all models): ..."). On a Mac, ssh cannot open
    // the Keychain, so the CLI prints no limits there; the Claude usage widget's last reading (reading.json) is used.
    internal sealed class UsageInfo
    {
        public double? Session, Week;                  // percent used
        public string SessionReset = "", WeekReset = "";
        public bool NoSession;                         // the reading had no 5-hour window (nothing used in it)
        public DateTimeOffset? ReadAt;                 // when the numbers were read
        public string Source = "";                     // "cli" or "widget"
        public string Error = "";                      // why the last check failed (the numbers may be an older reading)
        public string Account = "", Org = "";          // the signed-in Claude account (~/.claude.json oauthAccount)
        public bool Ok { get { return Session.HasValue || Week.HasValue; } }

        static readonly Regex Line = new Regex("^Current (session|week \\(all models\\)): ([0-9]+(?:\\.[0-9]+)?)% used(?:.*?\\bresets (.+?))?\\s*$");
        // The reset time comes in the machine's own zone; this PC's zone (HomeZone) is dropped, any other zone is kept.
        // Main sets HomeZone from Windows' zone at the widget's start; the test modes set a fixed one.
        public static Regex HomeZone;
        // The zone every clock time on screen is shown in: this PC's zone in the widget and the live modes; the test modes
        // set US Central (the zone tests/fixtures were written in), so their output is the same on every machine.
        public static TimeZoneInfo ClockZone = TimeZoneInfo.Local;
        public static DateTime Clock(DateTimeOffset t) { return TimeZoneInfo.ConvertTime(t, ClockZone).DateTime; }
        static readonly Dictionary<string, string> Zones = new Dictionary<string, string> {
            { "Eastern Standard Time", "America/(?:New_York|Detroit|Toronto|Indiana/Indianapolis|Kentucky/Louisville)|US/Eastern|EST5EDT" },
            { "Central Standard Time", "America/(?:Chicago|Winnipeg|North_Dakota/[^)]*|Indiana/(?:Knox|Tell_City)|Menominee)|US/Central|CST6CDT" },
            { "Mountain Standard Time", "America/(?:Denver|Boise|Edmonton)|US/Mountain|MST7MDT" },
            { "US Mountain Standard Time", "America/Phoenix|US/Arizona" },
            { "Pacific Standard Time", "America/(?:Los_Angeles|Vancouver)|US/Pacific|PST8PDT" },
            { "GMT Standard Time", "Europe/(?:London|Dublin|Lisbon)" },
            { "W. Europe Standard Time", "Europe/(?:Berlin|Amsterdam|Rome|Stockholm|Vienna|Zurich)" },
            { "Romance Standard Time", "Europe/(?:Paris|Madrid|Brussels|Copenhagen)" },
            { "Turkey Standard Time", "Europe/Istanbul" },
            { "UTC", "UTC|Etc/UTC" } };

        // The pattern that drops a reset time's zone label for a Windows zone id; null (keep every label) for others.
        public static Regex ZoneFor(string windowsId)
        {
            string z;
            return windowsId != null && Zones.TryGetValue(windowsId, out z) ? new Regex("\\s*\\((?:" + z + ")\\)$") : null;
        }

        // The usage check's answer: the "Current ..." lines, @@UREAD <reading.json> when there were none, then @@UEND.
        public static UsageInfo Parse(string output, DateTimeOffset now)
        {
            UsageInfo u = new UsageInfo();
            bool end = false; string read = null;
            foreach (string raw in (output ?? "").Split('\n'))
            {
                string l = raw.Trim();
                if (l == "@@UEND") { end = true; continue; }
                if (l.StartsWith("@@UREAD ", StringComparison.Ordinal)) { read = l.Substring(8); continue; }
                if (l.StartsWith("@@UACCT", StringComparison.Ordinal))
                {
                    string[] a = l.Substring(7).Trim().Split(new char[] { '|' }, 2);
                    u.Account = a[0].Trim(); u.Org = a.Length > 1 ? a[1].Trim() : "";
                    continue;
                }
                Match x = Line.Match(l);
                double v;
                if (!x.Success || !double.TryParse(x.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 1000) continue;
                Regex home = HomeZone;
                string reset = x.Groups[3].Success ? (home != null ? home.Replace(x.Groups[3].Value.Trim(), "") : x.Groups[3].Value.Trim()) : "";
                if (x.Groups[1].Value == "session") { u.Session = v; u.SessionReset = reset; } else { u.Week = v; u.WeekReset = reset; }
            }
            if (u.Ok) { u.Source = "cli"; u.ReadAt = now; return u; }
            if (read != null) FromReading(u, read);
            if (!u.Ok) u.Error = !end ? "the usage check did not finish" : read != null ? "the usage widget's reading has no limits" : "Claude Code printed no limits (signed out?)";
            return u;
        }

        // The account as the view names it: the e-mail, then the organization unless it is the personal default one.
        public string Who
        {
            get
            {
                string org = Org ?? "", acct = Account ?? "";
                string o = org.EndsWith("'s Organization", StringComparison.Ordinal) || org == acct ? "" : org;
                return acct.Length == 0 ? o : o.Length == 0 ? acct : acct + " · " + o;
            }
        }

        // The @@UACCT line for this PC, from ~/.claude.json (read as text: it can be several MB).
        static string JsonStr(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"");
            if (!m.Success) return "";
            string s = J.StringAt(json, m.Index + m.Length - 1) ?? "";
            return s.Replace("|", " ").Replace("\r", " ").Replace("\n", " ");
        }

        public static string AccountLine(string json)
        {
            if (json == null) return "";
            return "@@UACCT " + JsonStr(json, "emailAddress") + "|" + JsonStr(json, "organizationName") + "\n";
        }

        // The cache entry (usage.json), so a restarted widget shows the last numbers at once.
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["session"] = Session; d["week"] = Week; d["sessionReset"] = SessionReset; d["weekReset"] = WeekReset;
            d["noSession"] = NoSession; d["readAt"] = ReadAt.HasValue ? (object)ReadAt.Value.ToUnixTimeSeconds() : null;
            d["source"] = Source; d["error"] = Error; d["account"] = Account; d["org"] = Org;
            return d;
        }

        static double? PctNum(object v)
        {
            double? n = J.Num(v);
            return n.HasValue && !double.IsNaN(n.Value) && !double.IsInfinity(n.Value) && n.Value >= 0 && n.Value <= 1000 ? n : null;
        }

        public static UsageInfo FromDict(object o)
        {
            UsageInfo u = new UsageInfo();
            u.Session = PctNum(J.Get(o, "session")); u.Week = PctNum(J.Get(o, "week"));
            u.SessionReset = J.Str(J.Get(o, "sessionReset")) ?? ""; u.WeekReset = J.Str(J.Get(o, "weekReset")) ?? "";
            u.NoSession = J.Bool(J.Get(o, "noSession")) ?? false;
            DateTimeOffset? at = J.Unix(J.Num(J.Get(o, "readAt")));
            if (at.HasValue) u.ReadAt = at.Value.ToLocalTime();
            u.Source = J.Str(J.Get(o, "source")) ?? ""; u.Error = J.Str(J.Get(o, "error")) ?? "";
            u.Account = J.Str(J.Get(o, "account")) ?? ""; u.Org = J.Str(J.Get(o, "org")) ?? "";
            return u;
        }

        // The numbers stop counting as current after 3 missed re-reads (Collector.UsageMinutes) or once a check failed.
        public const double StaleMinutes = 15;

        // The card's note for numbers that are not current: "Claude limits from 2 d ago · last check failed"; "" when current.
        public string Stale(DateTimeOffset now)
        {
            if (!Ok) return "";
            double age = ReadAt.HasValue ? Math.Max(0, (now - ReadAt.Value).TotalMinutes) : double.PositiveInfinity;
            bool failed = !string.IsNullOrEmpty(Error);
            if (!failed && age <= StaleMinutes) return "";
            string when = !ReadAt.HasValue ? "of unknown age" : age < 1 ? "from just now" : "from " + Rules.Ago(age);
            return "Claude limits " + when + (failed ? " · last check failed" : "");
        }

        // reading.json of the macOS Claude usage widget: {"weekly":{"used":91,"resetsAt":<unix s>},"session":{...},
        // "fetchedAt":<unix s>}; "session" is left out when nothing was used in the current 5 hours.
        static void FromReading(UsageInfo u, string json)
        {
            object j;
            try { j = J.Parse(json); } catch { return; }
            DateTimeOffset? at = J.Unix(J.Num(J.Get(j, "fetchedAt")));
            object wk = J.Get(j, "weekly"), se = J.Get(j, "session");
            u.Week = PctNum(J.Get(wk, "used")); u.WeekReset = Reset(J.Num(J.Get(wk, "resetsAt")));
            u.Session = PctNum(J.Get(se, "used")); u.SessionReset = Reset(J.Num(J.Get(se, "resetsAt")));
            if (!u.Ok) return;
            u.NoSession = se == null; u.Source = "widget";
            if (at.HasValue) u.ReadAt = at.Value.ToLocalTime();
        }

        // A Unix time as the CLI writes a reset: "Nov 26, 7:59pm", in this PC's time zone.
        static string Reset(double? unix)
        {
            DateTimeOffset? at = J.Unix(unix);
            if (!at.HasValue) return "";
            DateTime t = Clock(at.Value);
            return t.ToString("MMM d, h:mm", CultureInfo.InvariantCulture) + (t.Hour < 12 ? "am" : "pm");
        }

        // Green under 70 % used, yellow from 70 %, red from 90 %.
        public static string Level(double pct) { return pct >= 90 ? "red" : pct >= 70 ? "yellow" : "green"; }
    }

    // ------------------------------------------------------------------ the plan feed: each machine's AI accounts and jobs
    // 1 JSON file a fleet job writes (config.json's "planFeed"; README.md "Plan feed" defines it). The feed decides which
    // jobs succeeded or failed; the widget shows that state and note as they are and never works them out again.
    internal sealed class FeedAccount { public string Name = ""; public bool? Ready, Active; }

    internal sealed class FeedJob
    {
        public string Title = "", Repo = "", Account = "", Model = "", Effort = "", State = "", Note = "";   // "" = not in the feed
        public DateTimeOffset? Start, Eta, End;
        public int? Passed, Total;                             // acceptance checks

        // A job still running past its ETA already counts as failed in the feed, and it still runs.
        public const string LateRunning = "late, still running";
        public bool RunsNow { get { return State == "running" || (State == "failed" && !End.HasValue && Note == LateRunning); } }

        // The order of a list of jobs: running, waiting, failed, succeeded, each by ETA (no ETA last).
        int Rank { get { int i = Array.IndexOf(new string[] { "running", "waiting", "failed", "succeeded" }, State); return i < 0 ? 4 : i; } }
        public static int Compare(FeedJob a, FeedJob b)
        {
            int c = a.Rank.CompareTo(b.Rank);
            if (c == 0) c = (a.Eta ?? DateTimeOffset.MaxValue).CompareTo(b.Eta ?? DateTimeOffset.MaxValue);
            return c != 0 ? c : string.CompareOrdinal(a.Title, b.Title);
        }

        // "3 of 5 checks"; a count the feed leaves out is unknown, never 0.
        public string Checks { get { return Passed.HasValue && Total.HasValue ? Passed.Value + " of " + Total.Value + " checks" : "checks unknown"; } }
        // An ETA or end as HH:mm.
        public static string Clock(DateTimeOffset? t) { return t.HasValue ? UsageInfo.Clock(t.Value).ToString("HH:mm", CultureInfo.InvariantCulture) : "unknown"; }
        // The account, model and thinking mode in 1 line.
        public string Who { get { return PlanFeed.Known(Account) + " · " + PlanFeed.Known(Model) + " · " + PlanFeed.Known(Effort); } }
    }

    internal sealed class FeedMachine
    {
        public string Id = "";
        public List<FeedAccount> Accounts;                     // null = not in the feed
        public List<FeedJob> Jobs;                             // null = not in the feed; sorted (FeedJob.Compare)
        public int? Succeeded, Failed, Running, Waiting;       // "day": the jobs whose ETA is today
        public int? DaySucceeded, DayFailed;                   // "last24h": the finished jobs whose ETA fell in the last 24 hours
        public DateTimeOffset? LastDraft, NextCheck;           // "lastDraftAt": its last plan draft; "nextCheckAt": when a cooling machine is looked at again
        public bool DraftUnread, Cooling;                      // a "lastDraftAt" that is no time; "cooling": no new work until it is cool

        public List<FeedJob> Now { get { return Jobs == null ? new List<FeedJob>() : Jobs.FindAll(delegate(FeedJob j) { return j.RunsNow; }); } }
    }

    internal sealed class PlanFeed
    {
        public const double FreshMinutes = 15;                 // an older feed keeps its rows, with a warning
        public DateTimeOffset? At;                             // when it was written; null = the feed does not say
        public readonly List<FeedMachine> Machines = new List<FeedMachine>();

        public static string Known(string s) { return !string.IsNullOrEmpty(s) ? s : "unknown"; }

        // Null when the text is not a version 1 plan feed: then nothing of it is shown.
        public static PlanFeed Parse(string text)
        {
            object root = J.Parse((text ?? "").Trim().TrimStart('\uFEFF'));
            if (J.Num(J.Get(root, "schema")) != 1) return null;
            PlanFeed f = new PlanFeed(); f.At = Time(root, "generatedAt");
            foreach (object o in J.Arr(J.Get(root, "machines")))
            {
                FeedMachine m = new FeedMachine(); m.Id = Str(o, "id");
                object accs = J.Get(o, "accounts");
                if (accs is object[] || accs is System.Collections.ArrayList)
                {
                    m.Accounts = new List<FeedAccount>();
                    foreach (object a in J.Arr(accs)) m.Accounts.Add(new FeedAccount { Name = Known(Str(a, "name")), Ready = J.Bool(J.Get(a, "ready")), Active = J.Bool(J.Get(a, "active")) });
                }
                object jobs = J.Get(o, "jobs");
                if (jobs is object[] || jobs is System.Collections.ArrayList)
                {
                    m.Jobs = new List<FeedJob>();
                    foreach (object x in J.Arr(jobs))
                        m.Jobs.Add(new FeedJob { Title = Str(x, "title"), Repo = Str(x, "repo"), Account = Str(x, "account"), Model = Str(x, "model"), Effort = Str(x, "effort"),
                            State = Str(x, "state").ToLowerInvariant(), Note = Str(x, "note"), Start = Time(x, "start"), Eta = Time(x, "eta"), End = Time(x, "end"), Passed = Int(x, "checksPassed"), Total = Int(x, "checksTotal") });
                    m.Jobs.Sort(FeedJob.Compare);
                }
                object day = J.Get(o, "day"), last = J.Get(o, "last24h");
                m.Succeeded = Int(day, "succeeded"); m.Failed = Int(day, "failed"); m.Running = Int(day, "running"); m.Waiting = Int(day, "waiting");
                m.DaySucceeded = Int(last, "succeeded"); m.DayFailed = Int(last, "failed");
                m.LastDraft = Time(o, "lastDraftAt"); m.DraftUnread = J.Get(o, "lastDraftAt") != null && !m.LastDraft.HasValue;
                m.Cooling = J.Bool(J.Get(o, "cooling")) == true; m.NextCheck = Time(o, "nextCheckAt");
                f.Machines.Add(m);
            }
            return f;
        }

        static string Str(object o, string key) { return Regex.Replace(J.Str(J.Get(o, key)) ?? "", "\\s+", " ").Trim(); }
        static int? Int(object o, string key) { double? v = J.Num(J.Get(o, key)); return v >= 0 && v < 1000000 && v == Math.Floor(v.Value) ? (int?)(int)v.Value : null; }
        static DateTimeOffset? Time(object o, string key) { return J.Time(Str(o, key)); }

        // "" while the feed is at most FreshMinutes old.
        public string Warning(DateTimeOffset now)
        {
            if (!At.HasValue) return "plan data has no time";
            double age = (now - At.Value).TotalMinutes;
            return age > FreshMinutes ? "plan data is " + ((long)age).ToString(CultureInfo.InvariantCulture) + " min old" : age < -FreshMinutes ? "plan data is dated in the future" : "";
        }

        // The feed's entry for a machine; null when it has none.
        public FeedMachine For(Machine m) { return Machines.Find(delegate(FeedMachine f) { return m.InFeed(f.Id); }); }

        // Gives each machine its part of the feed (null: no plan data). The jobs running now, the last draft and the cooling
        // count only while it is fresh.
        // on: a plan feed is configured, so a machine it says nothing current about has "no data"; without one it is idle.
        public static void Apply(List<Machine> ms, PlanFeed feed, DateTimeOffset now, bool on = true)
        {
            foreach (Machine m in ms)
            {
                m.FeedOn = on;
                m.Day = feed == null ? null : feed.For(m);
                m.DayWarning = m.Day == null ? "" : feed.Warning(now);
                bool fresh = m.Day != null && m.DayWarning.Length == 0;
                m.RunningJobs = fresh && m.Day.Jobs != null ? (int?)m.Day.Now.Count : null;
                m.LastDraft = fresh ? m.Day.LastDraft : null; m.DraftUnread = fresh && m.Day.DraftUnread;
                m.Cooling = fresh && m.Day.Cooling; m.NextCheck = fresh ? m.Day.NextCheck : null;
            }
        }

        // What a probe read between its @@PLAN and @@PLANEND lines: "" when the file was missing there, null when the
        // answer has no whole block (then the last feed stays and ages).
        public static string FromProbe(string output)
        {
            Match x = Regex.Match(output ?? "", "(?m)^@@PLAN\\r?\\n([\\s\\S]*?)^@@PLANEND\\r?$");
            return x.Success ? x.Groups[1].Value : null;
        }
    }

    // ------------------------------------------------------------------ one machine: what it is and what was found
    internal sealed class Machine
    {
        public string Name = "", Code = "", Alias, Kind = "", Os = "";   // Kind: local | win | unix | android
        public string Seat = "";                                         // the compute-pool seat (Claude account) it runs, "" = none
        public string[] Former = new string[0];                          // names it had before (old config, history, Olympus)
        public string[] Runners = new string[0];                         // runner name prefixes (GitHub and Docker)
        public string Icon = "";                                         // the badge's mark (Painter.Icons), "" = the name's first letter
        public string Id = "", Host = "";                                // config.json's optional names for the plan feed
        public string Via = "", Device = ""; public int BridgePort = Bridge.Port;   // android: the machine that holds the debug bridge, the tablet's name in it, and the bridge's port there
        // Olympus heartbeat
        public bool HbKnown, Hb;
        public DateTimeOffset? LastSeen;
        public double? Cpu, MemUsed, MemTotal, Battery, Uptime, CpuCount;
        public bool? OnAc;
        public List<double[]> Disks = new List<double[]>();
        public string DockerState = "";
        public int? Containers;
        public int DockerRunners, DockerRunnersUp;
        // ssh probe (or the local check on this PC)
        public bool? ProbeOk;
        public string ProbeError = "";
        public int? ClaudeProcs;
        public int? Headless;   // running `claude -p` / `claude --print` processes (work-hours and other scripted runs)
        public double? MacMemFree;
        public Hardware Own;    // the hardware the check read itself (Rules.PickHardware decides what shows); null = none
        // The plan feed's part for this machine (PlanFeed.Apply): null = no plan data; the warning is "" while it is fresh.
        public FeedMachine Day;
        public string DayWarning = "";
        public int? RunningJobs;   // jobs running here now; null = unknown (no fresh plan feed)
        public DateTimeOffset? LastDraft, NextCheck;   // from a fresh plan feed only, like the 2 below; null = not in it
        public bool DraftUnread, Cooling;
        public bool FeedOn;        // a plan feed is configured
        public bool NoData { get { return Level == "yellow" && FeedOn && !RunningJobs.HasValue; } }   // it answers, but the feed does not know what it does
        // No check has reached it yet, so nothing claims a state for it.
        public bool Unseen { get { return Kind == "local" ? (State ?? "").StartsWith("not checked yet", StringComparison.Ordinal) : !ProbeOk.HasValue; } }
        // What stands where the plan feed has nothing on it: 1 word per cause, the same in every view.
        public string NoPlan { get { return FeedOn ? "no data" : Unseen ? "not checked yet" : "no plan feed"; } }
        public string PlanText;    // the feed's file as this machine's probe read it; null = not read there
        public List<FeedJob> JobsNow { get { return RunningJobs.HasValue && Day != null && Day.Now != null ? Day.Now : new List<FeedJob>(); } }
        // The number of running jobs, or why there is none to show.
        public string JobsText { get { return RunningJobs.HasValue ? (RunningJobs.Value == 0 ? "none" : RunningJobs.Value.ToString(CultureInfo.InvariantCulture)) : !string.IsNullOrEmpty(DayWarning) ? DayWarning : FeedOn || Day == null ? NoPlan : "unknown"; } }
        public WorkInfo Work;   // null when not collected (the extended view is closed)
        public UsageInfo Usage; // null until the first usage check after the extended view opened
        public DayScore Score;  // today's productivity score; null when the scores are not set up (no read token)
        // sign-in (checked every 10 minutes); GhExit -1 = gh not installed
        public int? GhExit;
        public bool? ClaudeIn;
        public DateTimeOffset? AuthAt;
        public bool Late;   // its check had not finished when the round ended

        // Whether the plan feed or "planFeed" means this machine: its id, name, host or ssh alias, without case.
        public bool InFeed(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string a = Alias ?? "";
            foreach (string k in new string[] { Id, Name, Host, a, a.Substring(a.IndexOf('@') + 1) })
                if (!string.IsNullOrEmpty(k) && string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // GitHub runners
        public bool CiKnown;
        // Set when the runner list is an older one, kept while this PC's GitHub reads pause or after a failed read.
        public DateTime? CiAt;
        public bool CiPart;   // a runner list did not answer or is longer than 1 page, or a busy runner went offline: a check may run unseen
        public int CiTotal, CiOnline, CiBusy;
        public List<string> CiBusyNames = new List<string>();
        // result
        // Level is "green" (working), "yellow" (idle) or "red" (offline); nothing else.
        public string Level = "red", State = "not checked yet";
        public string Reason = "";   // why an idle machine is not working (Rules.WhyIdle), "" = not idle
        public string Runs = "";     // what a working machine that lists no job does (Rules.WhyWorking), "" = its jobs say it
        public List<string> Problems = new List<string>();
        public DateTimeOffset? HighCpuSince;   // when consecutive >= 90 % CPU readings began (null when normal or unknown)
        public bool HighCpu;                   // true when sustained high CPU is currently flagged as a problem
        // A missing or late Olympus heartbeat while ssh works: 1 small badge on the machine's head row ("no heartbeat",
        // "heartbeat 9 min old"), never a problem line, because the machine itself is fine. "" = none.
        public string HbBadge = "";
        // From the ssh probe (or this PC's own scan): Docker as "up", "down" (installed, not answering) or "none" (not
        // installed; "" = not read) with the running containers' names, used when Olympus sends no Docker line.
        public string ProbeDocker = "";
        public List<string> DockNames = new List<string>();
        // The compute pool's state files on the machine: each busy worker's job ("widget-repo#147"), and the weekly
        // use against the pool's pace target. PoolKnown: the machine has a compute pool.
        public bool PoolKnown;
        public List<string> PoolJobs = new List<string>();
        public double? PacePct, PaceTarget;
        // Uptime over the last 15 days (history.json): the share of each day it was reachable, oldest first (null: not
        // known that day), the share over all of them, and the first day's date. Null when there is no history.
        public double?[] UptimeDays;
        public double? UptimePct;
        public DateTime UptimeFirstDay;

        // The machines a round checks, fresh records in the configured order: config.json's list, or this PC alone.
        // No machine name, ssh alias, seat or runner prefix is built in: they come only from the owner's config.json.
        public static List<Machine> All() { return MachineConfig.Current.Fresh(); }

        // True when a name from outside (an Olympus heartbeat, a history or alerts key) means this machine: its name or
        // a former one, any case.
        public bool Is(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (string.Equals(name, Name, StringComparison.OrdinalIgnoreCase)) return true;
            if (Former != null) foreach (string f in Former) if (string.Equals(name, f, StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(MachineConfig.Canonical(name), Name, StringComparison.OrdinalIgnoreCase);
        }

        public bool IsMac { get { return !string.IsNullOrEmpty(Os) && Os.StartsWith("macOS", StringComparison.OrdinalIgnoreCase); } }
        // A tablet, read through another machine's debug bridge: no heartbeat, Claude Code, Docker, CI runner or terminal.
        public bool IsAndroid { get { return Kind == "android"; } }
    }

    // ------------------------------------------------------------------ hardware the widget reads itself (issue 237)
    // What the widget's own check read, for a machine without a fresh Olympus heartbeat: "@@CPU <percent>", "@@MEM <used>
    // <total>", "@@DISK <used> <total>" (1 per disk), "@@POWER <ac|battery|unknown> <percent|->" and "@@UP <seconds>", sizes
    // in bytes. A value that is missing, not a number or impossible stays null ("no reading" on screen), never 0.
    internal sealed class Hardware
    {
        public double? Cpu, MemUsed, MemTotal, Battery, Uptime;
        public bool? OnAc;
        public List<double[]> Disks = new List<double[]>();

        public bool Any { get { return Cpu.HasValue || MemTotal.HasValue || Battery.HasValue || Uptime.HasValue || OnAc.HasValue || Disks.Count > 0; } }

        // Only a line that ended counts: an answer cut off by the timeout can stop in the middle of a number.
        public static Hardware Parse(string output)
        {
            Hardware h = new Hardware(); string[] lines = (output ?? "").Split('\n'); double[] part;
            for (int i = 0; i < lines.Length - 1; i++)
            {
                string[] f = lines[i].TrimEnd('\r').Split(' ');
                switch (f[0])
                {
                    case "@@CPU": if (f.Length == 2) h.Cpu = Percent(f[1]); break;
                    case "@@MEM": part = f.Length == 3 ? Part(f[1], f[2]) : null; if (part != null) { h.MemUsed = part[0]; h.MemTotal = part[1]; } break;
                    case "@@DISK": part = f.Length == 3 ? Part(f[1], f[2]) : null; if (part != null) h.Disks.Add(part); break;
                    case "@@POWER": if (f.Length == 3) { h.OnAc = f[1] == "ac" ? true : f[1] == "battery" ? (bool?)false : null; h.Battery = Percent(f[2]); } break;
                    case "@@UP": if (f.Length == 2 && Num(f[1]) > 0) h.Uptime = Num(f[1]); break;
                }
            }
            return h;
        }

        static readonly Regex Plain = new Regex("^[0-9]{1,18}(\\.[0-9]{1,6})?$");
        internal static double? Num(string t) { return t != null && Plain.IsMatch(t) ? double.Parse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) : (double?)null; }
        internal static double? Percent(string t) { double? v = Num(t); return v <= 100 ? v : null; }
        // Used and total, or null: no memory or disk is quite empty, so a 0 is a failed reading.
        internal static double[] Part(string used, string total) { return Part(Num(used), Num(total)); }
        internal static double[] Part(double? u, double? t) { return u > 0 && t > 0 && !double.IsInfinity(u.Value) && !double.IsInfinity(t.Value) && u <= t ? new double[] { u.Value, t.Value } : null; }
    }

    // ------------------------------------------------------------------ today's productivity score (issue 149)
    // One part of a machine's day score, as the company dashboard sends it (GET /api/scores/today): Share is 0..1, or
    // null when the part was not measured today (its weight then goes to the measured parts); Points what it earned.
    internal sealed class ScorePart
    {
        public string Key = "", Label = "", Why = "";
        public double Weight;
        public double? Share, Points;
        public int? Lost;   // the points it lost, out of what it could earn today; null = not measured
    }

    // A machine's score for today, 0 to 100. Value null = no score to show ("–", never 0): the dashboard has none for
    // it yet, or it could not be read (Note says which). Machine.Score itself is null when scores are not set up.
    internal sealed class DayScore
    {
        public int? Value;
        public string Weakest = "", Note = "";
        public DateTimeOffset? ComputedAt;
        public List<ScorePart> Parts = new List<ScorePart>();
        public string[] Detail;   // how the score was made, 1 text per Scores.DetailLabels; null = the dashboard sent none
    }

    // The day scores: reading the dashboard's answer, matching it to the machines, the colour rule and the read token
    // (saved with Windows' DPAPI for this user only, by --save-score-token; never logged or written in clear).
    internal static class Scores
    {
        // The dashboard's address comes from config.json ("scoresUrl"); none = every score shows "–" with the reason.
        public const double Minutes = 5;        // read every 5 min, beside the rounds
        public const double StaleMinutes = 15;  // a last good answer older than this shows "–"
        public static string TokenPath { get { return Path.Combine(Log.Dir, "score-token.dat"); } }

        // 80 and up green, 50 to 79 amber, under 50 red; no score is muted ("–").
        public static string Level(int? v) { return !v.HasValue ? "muted" : v.Value >= 80 ? "green" : v.Value >= 50 ? "yellow" : "red"; }
        public static string Text(int? v) { return v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "–"; }
        public static string NoReading(DayScore s)
        {
            string why = s != null && !string.IsNullOrEmpty(s.Note) ? " (" + s.Note + ")" : "";
            return Painter.NoReading + why;
        }

        public static readonly string[] DetailLabels = { "Value", "Method", "Sample", "Period", "Confidence", "Proof" };
        const int DetailMax = 400;   // the longest text the dashboard may send, in characters
        // All 6 texts, or null when 1 of them is missing, no text, blank or too long: half an explanation misleads.
        static string[] ParseDetail(object detail)
        {
            string[] l = new string[DetailLabels.Length];
            for (int i = 0; i < l.Length; i++)
            {
                l[i] = J.Str(J.Get(detail, DetailLabels[i].ToLowerInvariant())) ?? "";
                if (l[i].Trim().Length == 0 || l[i].Length > DetailMax) return null;
            }
            return l;
        }

        // The dashboard's 200 answer, by machine id (lower case); null when the text is not a scores answer (an HTML
        // sign-in page, a cut-off body, no machines list).
        public static Dictionary<string, DayScore> Parse(string body)
        {
            object j = J.Parse(body ?? "");
            object list = J.Get(j, "machines");
            if (!(list is object[]) && !(list is System.Collections.ArrayList)) return null;
            Dictionary<string, DayScore> d = new Dictionary<string, DayScore>(StringComparer.OrdinalIgnoreCase);
            foreach (object o in J.Arr(list))
            {
                string id = J.Str(J.Get(o, "id")) ?? "";
                if (id.Length == 0) continue;
                DayScore s = new DayScore();
                double? v = J.Num(J.Get(o, "score"));
                if (v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && v.Value >= 0 && v.Value <= 100)
                    s.Value = (int)Math.Round(v.Value, MidpointRounding.AwayFromZero);
                string reason = Proc.FirstLine(J.Str(J.Get(o, "reason")) ?? "");
                if (!s.Value.HasValue) s.Note = reason.Length > 0 ? reason : (v.HasValue ? "invalid score" : "no score yet today");
                s.ComputedAt = J.Time(J.Str(J.Get(o, "computedAt")));
                double measured = 0;
                foreach (object p in J.Arr(J.Get(o, "parts")))
                {
                    ScorePart sp = new ScorePart();
                    sp.Key = J.Str(J.Get(p, "key")) ?? ""; sp.Label = J.Str(J.Get(p, "label")) ?? sp.Key; sp.Why = J.Str(J.Get(p, "why")) ?? "";
                    double? w = J.Num(J.Get(p, "weight"));
                    sp.Weight = w.HasValue && !double.IsNaN(w.Value) && !double.IsInfinity(w.Value) && w.Value > 0 ? w.Value : 0;
                    double? sh = J.Num(J.Get(p, "share"));
                    sp.Share = sh.HasValue && !double.IsNaN(sh.Value) && !double.IsInfinity(sh.Value) ? (double?)Math.Max(0, Math.Min(1, sh.Value)) : null;
                    double? pts = J.Num(J.Get(p, "points"));
                    sp.Points = pts.HasValue && !double.IsNaN(pts.Value) && !double.IsInfinity(pts.Value) ? pts : null;
                    if (sp.Share.HasValue && sp.Weight > 0) measured += sp.Weight;
                    s.Parts.Add(sp);
                }
                // What a part could earn today: its weight scaled up to 100 over the measured parts.
                foreach (ScorePart sp in s.Parts)
                {
                    if (!sp.Share.HasValue || sp.Weight <= 0 || measured <= 0) continue;
                    double avail = sp.Weight * 100 / measured;
                    double got = sp.Points.HasValue ? Math.Max(0, Math.Min(avail, sp.Points.Value)) : avail * sp.Share.Value;
                    double lost = Math.Max(0, Math.Min(100, avail - got));
                    if (!double.IsNaN(lost) && !double.IsInfinity(lost))
                        sp.Lost = (int)Math.Round(lost, MidpointRounding.AwayFromZero);
                }
                string weak = J.Str(J.Get(o, "weakest")) ?? "";
                ScorePart wp = s.Parts.Find(delegate(ScorePart x) { return x.Key == weak; });
                s.Weakest = wp != null ? wp.Label : weak;
                s.Detail = ParseDetail(J.Get(o, "detail"));
                d[id] = s;
                string label = J.Str(J.Get(o, "label")) ?? "";
                if (label.Length > 0 && !d.ContainsKey(label)) d[label] = s;
            }
            return d;
        }

        // An HTTP answer to the scores request: the scores, or an exception that says why not (shown as "–").
        public static Dictionary<string, DayScore> Read(int status, string body)
        {
            if (status == 401) throw new Exception("the read token was refused (HTTP 401)");
            if (status == 503) throw new Exception("the dashboard has no scores yet (HTTP 503)");
            if (status != 200) throw new Exception("HTTP " + status);
            Dictionary<string, DayScore> d = Parse(body);
            if (d == null) throw new Exception("the answer is not a scores list");
            return d;
        }

        // The score for one machine: its dashboard id is its pool seat (config.json "seat"), its id, else its name or a former one.
        public static DayScore Find(Dictionary<string, DayScore> got, Machine m)
        {
            DayScore s;
            if (!string.IsNullOrEmpty(m.Seat) && got.TryGetValue(m.Seat, out s)) return s;
            if (!string.IsNullOrEmpty(m.Id) && got.TryGetValue(m.Id, out s)) return s;
            foreach (KeyValuePair<string, DayScore> kv in got) if (m.Is(kv.Key)) return kv.Value;
            return null;
        }

        // Gives every machine its score for this round. on: a token is saved; got: the last good answer (null = none);
        // why: the last read's error. Stale or missing answers give "–" with the reason, never 0.
        public static void Apply(List<Machine> ms, bool on, Dictionary<string, DayScore> got, DateTimeOffset? readAt, string why, DateTimeOffset now)
        {
            string err = why ?? "";
            foreach (Machine m in ms)
            {
                if (!on) { m.Score = null; continue; }
                DayScore none = new DayScore();
                if (got == null || !readAt.HasValue) { none.Note = err.Length > 0 ? err : "not read yet"; m.Score = none; continue; }
                if (now - readAt.Value > TimeSpan.FromMinutes(StaleMinutes))
                {
                    int mins = (int)Math.Min(int.MaxValue, Math.Max(0, (now - readAt.Value).TotalMinutes));
                    none.Note = "last read " + mins.ToString(CultureInfo.InvariantCulture) + " min ago" + (err.Length > 0 ? ": " + err : "");
                    m.Score = none; continue;
                }
                DayScore s = Find(got, m);
                if (s == null) { none.Note = "the dashboard has no score for this machine"; m.Score = none; continue; }
                m.Score = s;
            }
        }

        // ------------------------------------------------ the read token, DPAPI (this Windows user only)
        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int Size; public IntPtr Data; }
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob input, string desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        const int NoUi = 1;

        static byte[] Dpapi(byte[] data, bool protect)
        {
            Blob inb = new Blob(), outb = new Blob();
            GCHandle h = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                inb.Size = data.Length; inb.Data = h.AddrOfPinnedObject();
                bool ok = protect ? CryptProtectData(ref inb, "machines-widget score token", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoUi, ref outb)
                                  : CryptUnprotectData(ref inb, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoUi, ref outb);
                if (!ok) throw new Exception("DPAPI error " + Marshal.GetLastWin32Error());
                byte[] r = new byte[outb.Size];
                Marshal.Copy(outb.Data, r, 0, outb.Size);
                return r;
            }
            finally { h.Free(); if (outb.Data != IntPtr.Zero) LocalFree(outb.Data); }
        }
        public static byte[] Protect(string text) { return Dpapi(Encoding.UTF8.GetBytes(text), true); }
        public static string Unprotect(byte[] data) { return Encoding.UTF8.GetString(Dpapi(data, false)); }

        // The saved token, or "" when there is none or it can't be opened (another user's file).
        public static string LoadToken(string path)
        {
            try { return File.Exists(path) ? Unprotect(File.ReadAllBytes(path)).Trim() : ""; } catch { return ""; }
        }

        // --save-score-token: the token from standard input (one line, e.g. piped from read-secret), checked for shape,
        // saved encrypted. An empty input deletes the saved token, which turns the scores off.
        public static int SaveToken(string text, string path)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                Console.WriteLine("✅ score token removed: the scores are off");
                return 0;
            }
            if (t.Length < 16 || Regex.IsMatch(t, "\\s")) { Console.WriteLine("❌ that does not look like a token (one word, 16 or more characters); nothing saved"); return 1; }
            Directory.CreateDirectory(TokenDir(path));
            Log.WriteAtomicBytes(path, Protect(t));
            Console.WriteLine("✅ score token saved for this Windows user; the widget reads the scores within 5 min");
            return 0;
        }
        internal static string TokenDir(string path) { return Path.GetDirectoryName(Path.GetFullPath(path)); }

        // One read of the dashboard (no redirects: a sign-in page is a failure, not an answer).
        public static Dictionary<string, DayScore> Fetch(string token)
        {
            string url = MachineConfig.Current.ScoresUrl;
            if (url.Length == 0) throw new Exception("config.json has no \"scoresUrl\" (the dashboard's scores address)");
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET"; req.Accept = "application/json"; req.AllowAutoRedirect = false;
            req.Headers["Authorization"] = "Bearer " + token;
            req.Timeout = 15000; req.ReadWriteTimeout = 15000; req.UserAgent = "machines-widget";
            int status; string text;
            try
            {
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { status = (int)res.StatusCode; text = r.ReadToEnd(); }
            }
            catch (WebException we)
            {
                using (HttpWebResponse er = we.Response as HttpWebResponse)
                {
                    if (er == null) throw new Exception(we.Status.ToString());
                    status = (int)er.StatusCode; text = "";
                }
            }
            return Read(status, text);
        }
    }

    // ------------------------------------------------------------------ config.json: which machines to show (live-reloaded)
    // %USERPROFILE%\.local\state\machines-widget\config.json, as in the CI widget. The repo is public, so it names no real
    // machine: every name, ssh alias, seat, former name and runner prefix comes from this file, and with no file the pill
    // shows this PC alone (Edit config writes the example, config.example.json, to start from).
    // The widget checks the file's time stamp every 5 s and before each round, and reloads it when it changed. A file
    // that can't be read or parsed (saved half-way, locked by the editor) keeps the last good list, with the reason in
    // the card and the log. Test modes and --render-sample never read it: they use Program.SampleConfigJson.
    // Keys: "machines" (1 to 8 of { name, code, ssh, kind, os, seat, former, icon, runners, id, host }; a tablet, kind
    // "android", has { via, device } instead of ssh, seat and runners), "runnerSources"
    // (GitHub runner lists, "orgs/<org>" or "repos/<owner>/<repo>"), "scoresUrl" (the dashboard's day-score address) and
    // "planFeed" ({ path } on this PC, or { machine, path } on 1 of the machines).
    internal sealed class MachineConfig
    {
        public List<Machine> Machines = new List<Machine>();
        public string[] RunnerSources = new string[0];   // gh api paths, "orgs/<org>" or "repos/<owner>/<repo>"
        public string ScoresUrl = "";                    // GET address of today's scores; "" = none
        public string RegisterUrl = "", RegisterPath = "";   // the 1 machines register (machines.json: https:// URL or local file path)
        public string PlanPath = "", PlanMachine = "";   // the plan feed's file ("" = none) and its machine ("" = this PC)
        public string Error = "";   // why the file could not be used ("" = fine)
        public const int MaxMachines = 8;
        static readonly Regex Alias = new Regex("^[A-Za-z0-9_][A-Za-z0-9._@-]{0,62}$");
        static readonly Regex Device = new Regex("^[A-Za-z0-9][A-Za-z0-9 ._:()-]{0,98}$");
        static readonly Regex CodeChars = new Regex("^[A-Z0-9]{1,3}$");
        static readonly Regex Source = new Regex("^(orgs/[A-Za-z0-9_.-]+|repos/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)$");

        // This PC's Windows name for the no-config list; the test modes set a made-up one (Program.Main).
        public static string HostName = Environment.MachineName;
        // The list every round uses; the widget sets it, the test modes set the sample fleet (Program.Main).
        public static volatile MachineConfig Current = Default();
        public static string FilePath { get { return Path.Combine(Log.Dir, "config.json"); } }

        // No config.json: this PC alone, under its own Windows name (runtime data, never a name from the repo).
        public static MachineConfig Default() { return ThisPcOnly(HostName); }

        public static MachineConfig ThisPcOnly(string host)
        {
            MachineConfig c = new MachineConfig();
            Machine m = new Machine();
            m.Name = Text.Head(string.IsNullOrEmpty(host) ? "This PC" : host, 20); m.Kind = "local"; m.Os = "Windows";
            m.Code = AutoCode(m.Name, c.Machines);
            c.Machines.Add(m);
            return c;
        }

        // A name from outside (history.json, alerts.json, usage.json keys, Olympus heartbeats) mapped to today's name
        // when config.json lists it as a machine's former name; any other name stays as it is.
        public static string Canonical(string name) { return Canonical(name, Current.Machines); }

        static string Canonical(string name, List<Machine> list)
        {
            if (string.IsNullOrEmpty(name)) return name;
            foreach (Machine b in list)
            {
                if (string.Equals(name, b.Name, StringComparison.OrdinalIgnoreCase)) return b.Name;
                foreach (string f in b.Former) if (string.Equals(name, f, StringComparison.OrdinalIgnoreCase)) return b.Name;
            }
            return name;
        }

        // Fresh records for a round, in the configured order.
        public List<Machine> Fresh()
        {
            List<Machine> l = new List<Machine>();
            foreach (Machine m in Machines) { Machine n = new Machine(); n.Name = m.Name; n.Code = m.Code; n.Alias = m.Alias; n.Kind = m.Kind; n.Os = m.Os; n.Runners = m.Runners; n.Seat = m.Seat; n.Former = m.Former; n.Icon = m.Icon; n.Id = m.Id; n.Host = m.Host; n.Via = m.Via; n.Device = m.Device; n.BridgePort = m.BridgePort; l.Add(n); }
            return l;
        }

        // config.example.json: the made-up sample fleet, every key shown.
        public static string Example { get { return Program.ExampleConfigJson; } }

        // The config.json "Edit config" creates when there is none: this PC alone, as the widget already shows it.
        public static string Starter(string host)
        {
            return "{\r\n  \"machines\": [\r\n    { \"name\": " + J.Write(ThisPcOnly(host).Machines[0].Name) + ", \"kind\": \"local\" }\r\n  ]\r\n}\r\n";
        }

        public static MachineConfig Load(MachineConfig lastGood)
        {
            string text;
            try
            {
                if (!File.Exists(FilePath)) return Default();
                text = Log.ReadShared(FilePath);
            }
            catch (Exception ex) { return Failed(lastGood, ex.Message); }
            return FromText(text, lastGood);
        }

        public static MachineConfig FromText(string text, MachineConfig lastGood)
        {
            try { return Parse(text); }
            catch (Exception ex) { return Failed(lastGood, ex.Message); }
        }

        // The CI widget's wording; the last good list stays in use (a copy, so the shared one is never changed).
        static MachineConfig Failed(MachineConfig lastGood, string why)
        {
            MachineConfig c = lastGood != null ? lastGood.Copy() : Default();
            why = (why ?? "").Replace("\r", " ").Replace("\n", " ");
            why = Text.Cut(why, 140, "...");
            c.Error = "config.json: " + why + (lastGood != null ? " (still using the last good config)" : " (showing this PC only)");
            return c;
        }

        MachineConfig Copy() { MachineConfig c = new MachineConfig(); c.Machines = Machines; c.RunnerSources = RunnerSources; c.ScoresUrl = ScoresUrl; c.RegisterUrl = RegisterUrl; c.RegisterPath = RegisterPath; c.PlanPath = PlanPath; c.PlanMachine = PlanMachine; return c; }

        internal static bool IsValidAlias(string alias) { return !string.IsNullOrEmpty(alias) && Alias.IsMatch(alias); }

        static string[] Strings(object o, string which)
        {
            if (o == null) return new string[0];
            if (o is string) return ((string)o).Trim().Length > 0 ? new string[] { ((string)o).Trim() } : new string[0];
            if (!(o is object[]) && !(o is System.Collections.ArrayList)) throw new FormatException(which + " must be a list of words");
            List<string> l = new List<string>();
            foreach (object x in J.Arr(o))
            {
                string s = x as string;
                if (s == null) throw new FormatException(which + " must be a list of words");
                if (s.Trim().Length > 0) l.Add(s.Trim());
            }
            return l.ToArray();
        }

        public static MachineConfig Parse(string text)
        {
            JavaScriptSerializer js = new JavaScriptSerializer(); js.RecursionLimit = 64;
            IDictionary<string, object> root = js.DeserializeObject(text ?? "") as IDictionary<string, object>;
            if (root == null) throw new FormatException("the file is not a JSON object");
            object list = J.Get(root, "machines");
            object[] arr = list == null ? new object[0] : J.Arr(list);
            if (arr.Length == 0) throw new FormatException("\"machines\" must list at least 1 machine");
            if (arr.Length > MaxMachines) throw new FormatException("\"machines\" lists " + arr.Length + "; the pill has room for " + MaxMachines);
            MachineConfig c = new MachineConfig();
            for (int i = 0; i < arr.Length; i++)
            {
                IDictionary<string, object> e = arr[i] as IDictionary<string, object>;
                string which = "machine " + (i + 1).ToString(CultureInfo.InvariantCulture);
                if (e == null) throw new FormatException(which + " is not an object");
                string name = (J.Str(J.Get(e, "name")) ?? "").Trim();
                if (name.Length == 0) throw new FormatException(which + " has no \"name\"");
                if (name.Length > 20) throw new FormatException("the name \"" + Text.Head(name, 20) + "…\" is longer than 20 characters");
                string nm = name;
                if (c.Machines.Exists(delegate(Machine x) { return string.Equals(x.Name, nm, StringComparison.OrdinalIgnoreCase) || Array.Exists(x.Former, delegate(string f) { return string.Equals(f, nm, StringComparison.OrdinalIgnoreCase); }); }))
                    throw new FormatException("\"" + name + "\" is listed twice");
                Machine m = new Machine(); m.Name = name;
                m.Seat = (J.Str(J.Get(e, "seat")) ?? "").Trim();
                m.Former = Strings(J.Get(e, "former"), name + ": \"former\"");
                HashSet<string> ownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                ownNames.Add(name);
                foreach (string fm in m.Former)
                {
                    string fn = fm;
                    if (!ownNames.Add(fn) || c.Machines.Exists(delegate(Machine x) { return string.Equals(x.Name, fn, StringComparison.OrdinalIgnoreCase) || Array.Exists(x.Former, delegate(string f) { return string.Equals(f, fn, StringComparison.OrdinalIgnoreCase); }); }))
                        throw new FormatException("\"" + fm + "\" is listed twice");
                }
                m.Icon = (J.Str(J.Get(e, "icon")) ?? "").Trim().ToLowerInvariant();
                if (m.Icon.Length > 0 && Array.IndexOf(Painter.Icons, m.Icon) < 0) throw new FormatException(name + ": \"icon\" must be one of " + string.Join(", ", Painter.Icons));
                string kind = J.Str(J.Get(e, "kind"));
                m.Kind = kind != null ? kind.Trim().ToLowerInvariant() : "unix";
                if (m.Kind != "local" && m.Kind != "win" && m.Kind != "unix" && !m.IsAndroid) throw new FormatException(name + ": \"kind\" must be \"local\" (this PC), \"win\", \"unix\" or \"android\"");
                string code = J.Str(J.Get(e, "code"));
                m.Code = code != null ? code.Trim().ToUpperInvariant() : AutoCode(name, c.Machines);
                if (!CodeChars.IsMatch(m.Code)) throw new FormatException(name + ": \"code\" must be 1 to 3 letters or digits");
                string ssh = J.Str(J.Get(e, "ssh"));
                m.Alias = ssh != null ? ssh.Trim() : null;
                if (m.Kind == "local" || m.IsAndroid) m.Alias = null;
                else if (string.IsNullOrEmpty(m.Alias)) throw new FormatException(name + ": \"ssh\" (the ssh host alias) is missing");
                else if (!Alias.IsMatch(m.Alias)) throw new FormatException(name + ": \"ssh\" must be a host alias (letters, digits, . _ - @)");
                string os = J.Str(J.Get(e, "os"));
                m.Os = os != null ? os.Trim() : m.IsAndroid ? "Android" : "";
                if (m.IsAndroid)
                {
                    m.Via = (J.Str(J.Get(e, "via")) ?? "").Trim(); m.Device = (J.Str(J.Get(e, "device")) ?? "").Trim();
                    if (m.Via.Length == 0) throw new FormatException(name + ": \"via\" (the machine that holds the debug bridge) is missing");
                    if (!Device.IsMatch(m.Device)) throw new FormatException(name + ": \"device\" must be its name in the debug bridge (letters, digits, spaces, . _ : - ( ))");
                    object port = J.Get(e, "bridgePort"); double? at = J.Num(port);
                    if (port != null && !(at >= 1 && at <= 65535 && at == Math.Floor(at.Value))) throw new FormatException(name + ": \"bridgePort\" must be a number from 1 to 65535 (the debug bridge's port, " + Bridge.Port + " when left out)");
                    if (at.HasValue) m.BridgePort = (int)at.Value;
                }
                m.Runners = Strings(J.Get(e, "runners"), name + ": \"runners\"");
                m.Id = (J.Str(J.Get(e, "id")) ?? "").Trim(); m.Host = (J.Str(J.Get(e, "host")) ?? "").Trim();
                string cd = m.Code;
                if (c.Machines.Exists(delegate(Machine x) { return x.Code == cd; })) throw new FormatException("the code \"" + m.Code + "\" is used twice");
                c.Machines.Add(m);
            }
            if (c.Machines.FindAll(delegate(Machine x) { return x.Kind == "local"; }).Count > 1) throw new FormatException("only 1 machine can be \"local\" (this PC)");
            foreach (Machine t in c.Machines)
            {
                if (!t.IsAndroid) continue;
                string via = t.Via; Machine holds = c.Machines.Find(delegate(Machine x) { return !x.IsAndroid && x.InFeed(via); });
                if (holds == null) throw new FormatException(t.Name + ": \"via\": \"" + Text.Head(via, 20) + "\" is not 1 of the computers in \"machines\"");
                t.Via = holds.Name;
            }
            c.RunnerSources = Strings(J.Get(root, "runnerSources"), "\"runnerSources\"");
            foreach (string s in c.RunnerSources)
            {
                string[] segs = s.Split('/');
                bool badSeg = Array.Exists(segs, delegate(string seg) { return seg == "." || seg == ".."; });
                if (!Source.IsMatch(s) || badSeg) throw new FormatException("\"runnerSources\": \"" + Text.Head(s, 40) + "\" must be \"orgs/<org>\" or \"repos/<owner>/<repo>\"");
            }
            c.ScoresUrl = (J.Str(J.Get(root, "scoresUrl")) ?? "").Trim();
            if (c.ScoresUrl.Length > 0 && !Regex.IsMatch(c.ScoresUrl, "^https://[^\\s/]+/\\S*$")) throw new FormatException("\"scoresUrl\" must be an https:// address");
            c.RegisterUrl = (J.Str(J.Get(root, "registerUrl")) ?? "").Trim();
            if (c.RegisterUrl.Length > 0 && !Regex.IsMatch(c.RegisterUrl, "^https://[^\\s/]+/\\S*$")) throw new FormatException("\"registerUrl\" must be an https:// address");
            c.RegisterPath = (J.Str(J.Get(root, "registerPath")) ?? "").Trim();
            if (c.RegisterPath.Length > 0 && (c.RegisterPath.Length > 260 || Regex.IsMatch(c.RegisterPath, "[\\x00-\\x1F]"))) throw new FormatException("\"registerPath\" must be a file path (at most 260 characters)");
            object feed = J.Get(root, "planFeed");
            if (feed != null)
            {
                c.PlanPath = (J.Str(J.Get(feed, "path")) ?? "").Trim();
                if (c.PlanPath.Length == 0 || c.PlanPath.Length > 260 || Regex.IsMatch(c.PlanPath, "[\\x00-\\x1F]")) throw new FormatException("\"planFeed\" needs the \"path\" of its file (at most 260 characters)");
                string on = (J.Str(J.Get(feed, "machine")) ?? "").Trim();
                Machine at = c.Machines.Find(delegate(Machine x) { return x.InFeed(on); });
                if (on.Length > 0 && at == null) throw new FormatException("\"planFeed\": \"" + Text.Head(on, 20) + "\" is not 1 of the \"machines\"");
                if (at != null && at.IsAndroid) throw new FormatException("\"planFeed\": " + at.Name + " is a tablet: the file must be on a computer");
                if (at != null && at.Kind != "local") c.PlanMachine = at.Name;
            }
            return c;
        }

        // A code for a machine listed without one: its first 2 letters, else its words' initials ("Node 2" -> N2), else
        // its first and last letter, else a number; never one already used.
        static string AutoCode(string name, List<Machine> used)
        {
            string clean = Regex.Replace(name.ToUpperInvariant(), "[^A-Z0-9 ]", "");
            string flat = clean.Replace(" ", "");
            List<string> tries = new List<string>();
            if (flat.Length >= 2) tries.Add(flat.Substring(0, 2));
            StringBuilder ini = new StringBuilder();
            foreach (string w in clean.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) if (ini.Length < 3) ini.Append(w[0]);
            if (ini.Length >= 2) tries.Add(ini.ToString());
            if (flat.Length >= 2) tries.Add(flat.Substring(0, 1) + flat.Substring(flat.Length - 1));
            if (flat.Length >= 1) tries.Add(flat.Substring(0, 1));
            for (int i = 1; i <= MaxMachines + 1; i++) tries.Add((flat.Length > 0 ? flat.Substring(0, 1) : "M") + i.ToString(CultureInfo.InvariantCulture));
            foreach (string t in tries) if (!used.Exists(delegate(Machine x) { return x.Code == t; })) return t;
            return "M";
        }

        // Writes the example next to the widget the first time, as the CI widget does.
        public static void EnsureExample()
        {
            try
            {
                Directory.CreateDirectory(Log.Dir);
                string ex = Path.Combine(Log.Dir, "config.example.json");
                if (!File.Exists(ex)) File.WriteAllText(ex, Example, new UTF8Encoding(false));
            }
            catch { }
        }

        public static DateTime Stamp()
        {
            try { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }

        public string Names() { List<string> l = new List<string>(); foreach (Machine m in Machines) l.Add(m.Name); return string.Join(", ", l.ToArray()); }
    }

    // ------------------------------------------------------------------ the 1 machines register: PC, tablet, phone (issue 232)
    // Reads the built copy of the register (machines.json: {"kinds":["PC","tablet","phone"],"devices":[{"name":"...","kind":"PC"}]}),
    // keeps no own list of machine names, groups devices in the order PC, tablet, phone (empty groups omitted; a device not in
    // the register gets no guessed kind and stands last), and keeps the last good copy on disk whenever the register cannot be read.
    internal sealed class DeviceGroup
    {
        public string Kind = "", Label = "", Heading = "";
        public List<Machine> Machines = new List<Machine>();
    }

    internal sealed class DeviceRegister
    {
        public const double Minutes = 15;
        public static readonly string[] Kinds = { "PC", "tablet", "phone" };
        public const string UnknownLabel = "Not in the register";
        public static string CachePath { get { return Path.Combine(Log.Dir, "machines-register.json"); } }

        readonly Dictionary<string, string> byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Raw = "";
        public int Count { get { return byName.Count; } }

        public static string CanonicalKind(string raw)
        {
            string s = (raw ?? "").Trim();
            foreach (string k in Kinds) if (string.Equals(s, k, StringComparison.OrdinalIgnoreCase)) return k;
            return "";
        }

        public static string Label(string kind)
        {
            if (kind == "PC") return "PC";
            if (kind == "tablet") return "Tablet";
            if (kind == "phone") return "Phone";
            return UnknownLabel;
        }

        public static string Heading(string kind, int count)
        {
            return Label(kind) + " " + count.ToString(CultureInfo.InvariantCulture);
        }

        // Parses machines.json; null when the text is unreadable, not JSON or has no "devices" list.
        public static DeviceRegister Parse(string text)
        {
            object root = J.Parse((text ?? "").Trim().TrimStart('\uFEFF'));
            object list = J.Get(root, "devices");
            if (!(list is object[]) && !(list is System.Collections.ArrayList)) return null;
            DeviceRegister r = new DeviceRegister();
            r.Raw = text;
            foreach (object o in J.Arr(list))
            {
                string name = (J.Str(J.Get(o, "name")) ?? "").Trim();
                string kind = CanonicalKind(J.Str(J.Get(o, "kind")));
                if (kind.Length == 0) continue;
                if (name.Length > 0) r.byName[name] = kind;
                foreach (string aliasKey in new string[] { "id", "host" })
                {
                    string alias = (J.Str(J.Get(o, aliasKey)) ?? "").Trim();
                    if (alias.Length > 0 && !r.byName.ContainsKey(alias)) r.byName[alias] = kind;
                }
            }
            return r;
        }

        public string KindOf(string name)
        {
            string n = (name ?? "").Trim(), k;
            return n.Length > 0 && byName.TryGetValue(n, out k) ? k : "";
        }

        // Matches the machine's current name, former names, seat, host or id in the register; "" = not in the register (never guessed).
        public string KindOf(Machine m)
        {
            if (m == null) return "";
            string k = KindOf(m.Name); if (k.Length > 0) return k;
            if (m.Former != null) foreach (string f in m.Former) { k = KindOf(f); if (k.Length > 0) return k; }
            k = KindOf(m.Seat); if (k.Length > 0) return k;
            k = KindOf(m.Host); if (k.Length > 0) return k;
            return KindOf(m.Id);
        }

        // Groups machines in the order PC, tablet, phone, then devices not in the register; empty groups are left out.
        public static List<DeviceGroup> Group(List<Machine> ms, DeviceRegister reg)
        {
            List<DeviceGroup> res = new List<DeviceGroup>();
            if (reg == null || ms == null || ms.Count == 0) return res;
            string[] order = { "PC", "tablet", "phone", "" };
            Dictionary<string, List<Machine>> buckets = new Dictionary<string, List<Machine>>(StringComparer.Ordinal);
            foreach (string k in order) buckets[k] = new List<Machine>();
            foreach (Machine m in ms)
            {
                string k = reg.KindOf(m);
                if (!buckets.ContainsKey(k)) k = "";
                buckets[k].Add(m);
            }
            foreach (string k in order)
            {
                List<Machine> items = buckets[k];
                if (items.Count == 0) continue;
                DeviceGroup g = new DeviceGroup();
                g.Kind = k; g.Label = Label(k); g.Heading = Heading(k, items.Count); g.Machines = items;
                res.Add(g);
            }
            return res;
        }

        public static DeviceRegister LoadCache(string path)
        {
            try { return !string.IsNullOrEmpty(path) && File.Exists(path) ? Parse(Log.ReadShared(path)) : null; }
            catch { return null; }
        }

        // Updates from rawText when it parses cleanly and persists it to cachePath; otherwise returns lastGood untouched.
        public static DeviceRegister Update(DeviceRegister lastGood, string rawText, string cachePath)
        {
            DeviceRegister next = Parse(rawText);
            if (next == null) return lastGood;
            if (!string.IsNullOrEmpty(cachePath))
            {
                try { Log.WriteAtomic(cachePath, rawText); } catch { }
            }
            return next;
        }

        public static string ReadSource(string url, string path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                try { return Log.ReadShared(Environment.ExpandEnvironmentVariables(Probes.Home(path))); } catch { }
            }
            if (!string.IsNullOrEmpty(url))
            {
                try { return Fetch(url); } catch { }
            }
            return null;
        }

        static string Fetch(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET"; req.Accept = "application/json"; req.AllowAutoRedirect = false;
            req.Timeout = 15000; req.ReadWriteTimeout = 15000; req.UserAgent = "machines-widget";
            try
            {
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    return (int)res.StatusCode == 200 ? r.ReadToEnd() : null;
            }
            catch (WebException we)
            {
                using (HttpWebResponse er = we.Response as HttpWebResponse) return null;
            }
        }
    }

    // ------------------------------------------------------------------ uptime history (15 days), for the trend chart
    // history.json: per machine, [unix seconds, level] rows (2 working, 1 idle, 0 offline): one when the level changes,
    // otherwise at most every 5 min, and rows older than 15 days are dropped on save, as the AI usage widgets keep
    // their 15-day history. A row counts until the next one but never past 15 min, so a gap (the widget closed, this
    // PC asleep) is unknown, not offline. A machine not checked yet, or whose check did not answer in time, adds nothing.
    internal sealed class UptimeHistory
    {
        // A day with less than 15 min on record shows as unknown rather than as a full or empty bar.
        public const int Days = 15, SpacingSeconds = 300, GapSeconds = 900, MinKnownSeconds = 900;
        readonly object gate = new object();
        public readonly Dictionary<string, List<long[]>> Rows = new Dictionary<string, List<long[]>>(StringComparer.Ordinal);
        public bool Dirty;
        public long SavedAt;
        public string Path2 = Path.Combine(Log.Dir, "history.json");

        public static int LevelCode(Machine m) { return m.Level == "green" ? 2 : m.Level == "yellow" ? 1 : 0; }
        // This PC is always known (it is running); another machine only after a check that answered, and never a remote
        // machine during a round where this PC itself has no network.
        public static bool Known(Machine m) { return m.Kind == "local" || (m.ProbeOk.HasValue && !m.Late); }
        public static bool Known(Machine m, List<Machine> ms, bool noNetwork) { return (!noNetwork || !Rules.UsesNetwork(m, ms)) && Known(m); }

        // Live config.json renames (former -> new name): merge rows under a former key into the current name so history stays intact without restart.
        // Caller must hold lock (gate).
        void Reindex()
        {
            List<string> move = null;
            foreach (string k in Rows.Keys)
            {
                string c = MachineConfig.Canonical(k);
                if (!string.IsNullOrEmpty(c) && !string.Equals(k, c, StringComparison.Ordinal))
                {
                    if (move == null) move = new List<string>();
                    move.Add(k);
                }
            }
            if (move == null) return;
            foreach (string oldKey in move)
            {
                List<long[]> src = Rows[oldKey];
                Rows.Remove(oldKey);
                string dstKey = MachineConfig.Canonical(oldKey);
                List<long[]> dst;
                if (Rows.TryGetValue(dstKey, out dst))
                {
                    dst.AddRange(src); dst.Sort(delegate(long[] x, long[] y) { return x[0].CompareTo(y[0]); });
                    for (int i = dst.Count - 1; i > 0; i--) if (dst[i][0] == dst[i - 1][0]) dst.RemoveAt(i);
                }
                else Rows[dstKey] = src;
            }
            Dirty = true;
        }

        public bool Add(List<Machine> ms, long now) { return Add(ms, now, false); }

        public bool Add(List<Machine> ms, long now, bool noNetwork)
        {
            bool added = false;
            bool lost = noNetwork || Rules.RoundNoNetwork(ms, true);
            lock (gate)
            {
                Reindex();
                foreach (Machine m in ms)
                {
                    if (!Known(m, ms, lost)) continue;
                    List<long[]> l;
                    if (!Rows.TryGetValue(m.Name, out l)) { l = new List<long[]>(); Rows[m.Name] = l; }
                    // Rows dated after this round come from a clock that ran ahead; left in place they would block new ones.
                    while (l.Count > 0 && l[l.Count - 1][0] > now + SpacingSeconds) l.RemoveAt(l.Count - 1);
                    long lv = LevelCode(m);
                    long[] last = l.Count > 0 ? l[l.Count - 1] : null;
                    if (last != null && (now <= last[0] || (last[1] == lv && now - last[0] < SpacingSeconds))) continue;
                    l.Add(new long[] { now, lv }); added = true;
                }
            }
            if (added) Dirty = true;
            return added;
        }

        // Seconds known and seconds reachable (working or idle) in each of the last `days` days, oldest first, today
        // last; each day starts at its own midnight in the given zone, so a day at a DST change has 23 or 25 hours
        // (today's UTC offset for all 15 days moved every day before the change by 1 hour).
        public void Sums(string name, long now, TimeZoneInfo zone, int days, out double[] up, out double[] known)
        {
            up = new double[days]; known = new double[days];
            long[] start = DayStarts(now, zone, days);
            long first = start[0];
            lock (gate)
            {
                Reindex();
                List<long[]> l;
                if (!Rows.TryGetValue(MachineConfig.Canonical(name), out l)) return;
                for (int i = 0; i < l.Count; i++)
                {
                    long a = l[i][0], b = Math.Min(Math.Min(i + 1 < l.Count ? l[i + 1][0] : now, a + GapSeconds), now);
                    int di = 0;
                    for (long s0 = Math.Max(a, first); s0 < b; )
                    {
                        while (di < days && s0 >= start[di + 1]) di++;
                        if (di >= days) break;
                        long e = Math.Min(b, start[di + 1]);
                        known[di] += e - s0; if (l[i][1] > 0) up[di] += e - s0;
                        s0 = e;
                    }
                }
            }
        }

        // Unix seconds of midnight in the zone at the start of each of the last `days` days, oldest first, and of
        // tomorrow last (days + 1 values). A midnight the clock skips (DST at 00:00) gives the day's first real moment.
        public static long[] DayStarts(long now, TimeZoneInfo zone, int days)
        {
            DateTime today = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(now), zone).Date;
            long[] start = new long[days + 1];
            for (int i = 0; i <= days; i++)
            {
                DateTime midnight = DateTime.SpecifyKind(today.AddDays(i - (days - 1)), DateTimeKind.Unspecified);
                start[i] = new DateTimeOffset(midnight, TimeSpan.Zero).ToUnixTimeSeconds() - (long)zone.GetUtcOffset(midnight).TotalSeconds;
            }
            return start;
        }

        // A zone that is always the given offset from UTC (the tests; the widget passes UsageInfo.ClockZone).
        public static TimeZoneInfo Fixed(TimeSpan offset) { return TimeZoneInfo.CreateCustomTimeZone("UTC" + offset, offset, "UTC" + offset, "UTC" + offset); }

        // The share of each day the machine was reachable (null: nothing known that day), and over all the days.
        public double?[] Daily(string name, long now, TimeSpan offset, out double? total) { return Daily(name, now, Fixed(offset), out total); }
        public double?[] Daily(string name, long now, TimeZoneInfo zone, out double? total)
        {
            double[] up, known; Sums(name, now, zone, Days, out up, out known);
            double?[] r = new double?[Days]; double u = 0, k = 0;
            for (int i = 0; i < Days; i++) { if (known[i] >= MinKnownSeconds) r[i] = up[i] / known[i]; u += up[i]; k += known[i]; }
            total = k >= MinKnownSeconds ? u / k : (double?)null;
            return r;
        }

        public void Apply(List<Machine> ms, long now, TimeSpan offset) { Apply(ms, now, Fixed(offset)); }
        public void Apply(List<Machine> ms, long now, TimeZoneInfo zone)
        {
            DateTime first = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(now), zone).Date.AddDays(-(Days - 1));
            foreach (Machine m in ms) { double? t; m.UptimeDays = Daily(m.Name, now, zone, out t); m.UptimePct = t; m.UptimeFirstDay = first; }
        }

        // {"v":1,"m":{"Kronos":[[t,level],...]}}; rows that ended more than 15 days ago are left out.
        public string Serialize(long now)
        {
            long keep = now - Days * 86400L - GapSeconds;
            List<string> parts = new List<string>();
            lock (gate)
            {
                Reindex();
                List<string> names = new List<string>(Rows.Keys); names.Sort(StringComparer.Ordinal);
                foreach (string n in names)
                {
                    List<string> rs = new List<string>();
                    foreach (long[] r in Rows[n]) if (r[0] >= keep) rs.Add("[" + r[0].ToString(CultureInfo.InvariantCulture) + "," + r[1].ToString(CultureInfo.InvariantCulture) + "]");
                    if (rs.Count > 0) parts.Add(J.Write(n) + ":[" + string.Join(",", rs.ToArray()) + "]");
                }
            }
            return "{\"v\":1,\"m\":{" + string.Join(",", parts.ToArray()) + "}}";
        }

        // A damaged file gives an empty history; bad rows are skipped.
        public static UptimeHistory Parse(string text)
        {
            UptimeHistory h = new UptimeHistory();
            IDictionary<string, object> m = J.Get(J.Parse(text ?? ""), "m") as IDictionary<string, object>;
            if (m == null) return h;
            foreach (KeyValuePair<string, object> kv in m)
            {
                List<long[]> l = new List<long[]>();
                foreach (object row in J.Arr(kv.Value))
                {
                    object[] a = J.Arr(row);
                    double? t = a.Length == 2 ? J.Num(a[0]) : null, lv = a.Length == 2 ? J.Num(a[1]) : null;
                    if (!t.HasValue || !lv.HasValue || double.IsNaN(t.Value) || double.IsInfinity(t.Value) || t.Value < 0 || t.Value > 253402300799.0 || Math.Floor(t.Value) != t.Value
                        || double.IsNaN(lv.Value) || double.IsInfinity(lv.Value) || lv.Value < 0 || lv.Value > 2 || Math.Floor(lv.Value) != lv.Value) continue;
                    if (l.Count > 0 && (long)t.Value <= l[l.Count - 1][0]) continue;
                    l.Add(new long[] { (long)t.Value, (long)lv.Value });
                }
                if (l.Count == 0) continue;
                // Rows saved under a former name ("Kronos") join today's name, merged in time order.
                string key = MachineConfig.Canonical(kv.Key);
                List<long[]> had;
                if (h.Rows.TryGetValue(key, out had))
                {
                    had.AddRange(l); had.Sort(delegate(long[] x, long[] y) { return x[0].CompareTo(y[0]); });
                    for (int i = had.Count - 1; i > 0; i--) if (had[i][0] == had[i - 1][0]) had.RemoveAt(i);
                }
                else h.Rows[key] = l;
            }
            return h;
        }

        public static UptimeHistory Load(string path)
        {
            UptimeHistory h = new UptimeHistory(); h.Path2 = path;
            try
            {
                if (!File.Exists(h.Path2)) return h;
                string text = Log.ReadShared(h.Path2);
                UptimeHistory r = Parse(text); r.Path2 = path;
                if (r.Rows.Count == 0 && text.Trim().Length > 0 && J.Parse(text) == null)
                {
                    // Kept for a look, as the AI usage widgets do, instead of being overwritten.
                    try { File.Copy(h.Path2, h.Path2 + ".corrupt", true); } catch { }
                    Log.Write("history.json unreadable; kept as history.json.corrupt, starting a new one");
                }
                return r;
            }
            catch (Exception e)
            {
                // The file is there but could not be read: an empty history saved over it would lose up to 15 days.
                h.Unread = true;
                Log.Write("history.json not read (" + e.Message + "); kept, it is read again before the next save");
                return h;
            }
        }

        // True while history.json exists but could not be read; Save reads it again and keeps its rows first.
        public bool Unread;

        // The rows of the file read late go before each machine's first row in memory.
        void MergeOlder(UptimeHistory old)
        {
            lock (gate)
                foreach (KeyValuePair<string, List<long[]>> kv in old.Rows)
                {
                    List<long[]> l;
                    if (!Rows.TryGetValue(kv.Key, out l)) { Rows[kv.Key] = kv.Value; continue; }
                    long first = l.Count > 0 ? l[0][0] : long.MaxValue;
                    List<long[]> older = kv.Value.FindAll(delegate(long[] r) { return r[0] < first; });
                    l.InsertRange(0, older);
                }
        }

        // Written every 5 min while something changed, and when the widget closes; atomic, so a power cut can't leave
        // an empty file. Drops the old rows from memory too.
        public void Save(long now)
        {
            if (Unread)
            {
                try
                {
                    if (File.Exists(Path2))
                    {
                        string old = Log.ReadShared(Path2);
                        UptimeHistory o = Parse(old);
                        if (o.Rows.Count == 0 && old.Trim().Length > 0 && J.Parse(old) == null) try { File.Copy(Path2, Path2 + ".corrupt", true); } catch { }
                        MergeOlder(o);
                    }
                    Unread = false;
                }
                catch (Exception e) { Log.Write("history.json still not read (" + e.Message + "); not written over"); SavedAt = now; return; }
            }
            string text = Serialize(now);
            try
            {
                Log.WriteAtomic(Path2, text);
                long keep = now - Days * 86400L - GapSeconds;
                lock (gate)
                {
                    List<string> drop = new List<string>();
                    foreach (KeyValuePair<string, List<long[]>> kv in Rows)
                    {
                        kv.Value.RemoveAll(delegate(long[] r) { return r[0] < keep; });
                        if (kv.Value.Count == 0) drop.Add(kv.Key);
                    }
                    foreach (string k in drop) Rows.Remove(k);
                }
                Dirty = false;
            }
            catch (Exception e) { Log.Write("history.json not written: " + e.Message); }
            SavedAt = now;
        }

        public void SaveSoon(long now) { if (Dirty && now - SavedAt >= SpacingSeconds) Save(now); }
    }

    // ------------------------------------------------------------------ the colour rules
    internal static class Rules
    {
        // The collectors send a heartbeat every 5 minutes (cron */5), so a heartbeat up to 5 min old is normal; the extra
        // minute keeps a beat that is a few seconds late from being listed as a problem.
        public const double StaleMinutes = 6, OfflineMinutes = 15, FullPercent = 90, LowBattery = 30, HighCpuMinutes = 5, HighCpuGapMinutes = 15, LateJobMinutes = 120, DraftMinutes = 15;
        // The state in plain words, for the card, the tooltip and screen readers.
        public static string Word(Machine m) { return m.Unseen ? "not checked yet" : m.NoData ? "no data" : Word(m.Level); }
        public static string Word(string level) { return level == "green" ? "working" : level == "yellow" ? "idle" : "offline"; }

        // Working: a job or a check runs there now, or it wrote a plan draft in the last DraftMinutes. What is not known is
        // never work and never "no work": WhyIdle names it.
        public static bool Working(Machine m, DateTimeOffset now) { return JobRuns(m) == true || CheckRuns(m) == true || Drafted(m, now) == true; }

        // While GitHub's hourly calls are short, gh's sign-in check can fail with a good sign-in, so its "no" is not believed: the
        // answer before it stays (none = "not checked yet"), until a check after the calls are back.
        internal static void SignInWhileShort(Machine m, Machine old) { if (m.GhExit > 0) m.GhExit = old == null ? null : old.GhExit; }

        // Network errors from ssh or a timed-out remote check when this PC has no network, Wi-Fi or VPN; Connection refused,
        // Permission denied, host-key failures and debug-bridge refusals prove this PC reached the far host and do not match.
        static readonly Regex NetErr = new Regex(
            @"(timed?\s*out|no answer in \d+ s|could not resolve|no such host|name or service not known|temporary failure in name resolution|nodename nor servname|getaddrinfo|network is unreachable|network is down|network dropped|network error|no route\b|host is unreachable|host is down|unreachable (network|host)|connection reset|connection abort|broken pipe|connection lost|no buffer space)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsNetworkError(string error) { return !string.IsNullOrEmpty(error) && NetErr.IsMatch(error); }

        // True when a machine's check goes over the network (ssh, or a tablet whose debug bridge lives on a remote host).
        // This PC and a tablet plugged into this PC's own debug bridge do not use the network.
        public static bool UsesNetwork(Machine m, List<Machine> all)
        {
            if (m == null || m.Kind == "local") return false;
            if (!m.IsAndroid) return true;
            if (string.IsNullOrEmpty(m.Via) || all == null) return false;
            Machine via = all.Find(delegate(Machine x) { return x != null && x.Is(m.Via); });
            return via != null && via.Kind != "local";
        }

        // True when this PC has no network for this round: either the OS reports no active network interface (and no
        // remote check answered), or at least 2 distinct remote hosts are checked and every remote check failed in this
        // round with a network error (covers VPN/Wi-Fi loss with a local adapter still up, and the 1st round after sleep).
        public static bool RoundNoNetwork(List<Machine> ms, bool localNetworkUp)
        {
            if (ms == null) return false;
            int remote = 0, failedNet = 0; bool anyOk = false;
            HashSet<string> hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Machine m in ms)
            {
                if (!UsesNetwork(m, ms)) continue;
                remote++;
                Machine via = m.IsAndroid && !string.IsNullOrEmpty(m.Via) ? ms.Find(delegate(Machine x) { return x != null && x.Is(m.Via); }) : null;
                string host = via != null ? via.Name : !string.IsNullOrEmpty(m.Name) ? m.Name : !string.IsNullOrEmpty(m.Alias) ? m.Alias : "#" + remote.ToString(CultureInfo.InvariantCulture);
                hosts.Add(host);
                if (m.ProbeOk == true) anyOk = true;
                else if (m.ProbeOk == false && IsNetworkError(m.ProbeError)) failedNet++;
            }
            if (remote == 0 || anyOk) return false;
            return !localNetworkUp || (hosts.Count >= 2 && failedNet == remote);
        }

        public static bool HasNoNetwork(Snapshot s) { return s != null && (s.NoNetwork || RoundNoNetwork(s.Machines, true)); }

        // The 3 facts: true, false, or null when their source was not read. A fresh plan feed decides about jobs; without
        // one the claude -p runs of the machine's own check count.
        static bool? JobRuns(Machine m) { return m.RunningJobs.HasValue ? m.RunningJobs.Value > 0 : m.Headless > 0 ? true : (bool?)null; }
        // A runner list kept from an older reading says nothing about now; one read in part can only show a check that runs.
        static bool? CheckRuns(Machine m) { return !m.CiKnown || m.CiAt.HasValue ? null : m.CiBusy > 0 ? true : m.CiPart ? (bool?)null : false; }
        // A clock may be 1 minute ahead; a later draft time is not believed.
        static bool? Drafted(Machine m, DateTimeOffset now)
        {
            if (!m.LastDraft.HasValue) return null;
            double age = (now - m.LastDraft.Value).TotalMinutes;
            return age < -1 ? (bool?)null : age <= DraftMinutes;
        }

        // Why a machine that answers is not working: it cools down, or which of the 3 facts are "no"; then what is unknown.
        // A feed without draft times says nothing about drafts.
        static string WhyIdle(Machine m, DateTimeOffset now)
        {
            bool? job = JobRuns(m), check = CheckRuns(m), draft = Drafted(m, now); bool runners = m.Runners != null && m.Runners.Length > 0;
            List<string> no = new List<string>(), say = new List<string>();
            if (job == false) no.Add("running job");
            if (runners && check == false) no.Add(job == false ? "CI check" : "running CI check");
            if (draft == false) no.Add("new plan draft");
            if (m.Cooling) say.Add("cooling" + (m.NextCheck > now ? ", next check at " + FeedJob.Clock(m.NextCheck) : ""));
            else if (no.Count > 0) say.Add("no " + (no.Count > 1 ? string.Join(", ", no.GetRange(0, no.Count - 1).ToArray()) + " or " : "") + no[no.Count - 1]);
            if (!job.HasValue && m.JobsText != "no data") say.Add(m.JobsText == "unknown" ? "running jobs unknown" : m.JobsText);   // "no data" is the state's word
            // A kept list says what it had, with its time; "unknown" is for a list that is not there, or that has none of this machine's runners.
            if (runners && !check.HasValue) say.Add(m.CiKnown && m.CiAt.HasValue && (m.CiTotal > 0 || !m.CiPart) ? Painter.N(m.CiBusy, "runner busy", "runners busy") + Painter.ReadAt(m.CiAt) : "CI checks unknown");
            if (m.DraftUnread || m.LastDraft.HasValue && !draft.HasValue) say.Add("plan drafts unknown");
            return string.Join(", ", say.ToArray());
        }

        // Why a machine without a listed job is working: its claude -p runs (without a fresh plan feed), CI checks, plan draft.
        static string WhyWorking(Machine m, DateTimeOffset now)
        {
            List<string> say = new List<string>();
            if (!m.RunningJobs.HasValue && m.Headless > 0) say.Add(Painter.N(m.Headless.Value, "claude -p run", "claude -p runs"));
            if (CheckRuns(m) == true) say.Add(Painter.N(m.CiBusy, "CI check", "CI checks") + " running");
            if (Drafted(m, now) == true) say.Add("plan draft " + Ago(Math.Max(0, (now - m.LastDraft.Value).TotalMinutes)));
            return string.Join(", ", say.ToArray());
        }

        // The whole reason: what does not run or is unknown, then why no job runs when the plan feed tells (Reason); for a
        // working machine what it does when its tile lists no job.
        public static string Why(Machine m)
        {
            if (m.Level == "green") return m.Runs;
            string feed = m.NoData ? "" : Reason(m);
            return string.IsNullOrEmpty(m.Reason) ? "" : feed.Length > 0 ? m.Reason + ", " + feed : m.Reason;
        }

        // The state with the whole reason behind its word: "idle · no running job, no job waiting · seen 2 min ago".
        public static string StateLine(Machine m)
        {
            string s = m.State ?? "", why = Why(m); int dot = s.IndexOf(" · ", StringComparison.Ordinal);
            return why.Length == 0 ? s : dot < 0 ? s + " · " + why : s.Substring(0, dot) + " · " + why + s.Substring(dot);
        }

        // Why a machine that answers runs no job, as far as the plan feed says; "" = it does not say.
        public static string Reason(Machine m)
        {
            if (m.Level != "yellow" || m.Day == null) return "";
            if (m.NoData) return m.DayWarning ?? "";
            List<FeedAccount> a = m.Day.Accounts;
            if (a != null && a.Count == 0) return "no AI account";
            if (a != null && a.TrueForAll(x => x != null && x.Ready == false)) return "sign-in needed";
            return m.Day.Jobs != null && !(m.Day.Waiting > 0) && !m.Day.Jobs.Exists(j => j.State == "waiting") ? "no job waiting" : "";
        }

        public static string Ago(double minutes)
        {
            if (double.IsNaN(minutes) || double.IsInfinity(minutes) || minutes >= 1e15) return "never";
            if (minutes < 1) return "just now";
            if (minutes < 60) return ((int)minutes).ToString(CultureInfo.InvariantCulture) + " min ago";
            if (minutes < 48 * 60) return ((int)(minutes / 60)).ToString(CultureInfo.InvariantCulture) + " h ago";
            return ((long)(minutes / 1440)).ToString(CultureInfo.InvariantCulture) + " d ago";
        }

        // macOS counts its file cache as used memory, so for a Mac the probe's free percentage (kern.memorystatus_level)
        // decides, and with no probe there is no memory rule.
        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        public static double? MemPercent(Machine m)
        {
            if (m.IsMac) return m.MacMemFree.HasValue && Finite(m.MacMemFree.Value) && m.MacMemFree.Value >= 0 && m.MacMemFree.Value <= 100 ? 100 - m.MacMemFree.Value : (double?)null;
            if (m.MemTotal.HasValue && Finite(m.MemTotal.Value) && m.MemTotal.Value > 0 && m.MemUsed.HasValue && Finite(m.MemUsed.Value) && m.MemUsed.Value >= 0) return m.MemUsed.Value / m.MemTotal.Value * 100;
            return null;
        }

        // Where a machine's hardware comes from. A heartbeat up to StaleMinutes old wins, and the widget's own check only fills
        // what it does not carry; with an older heartbeat or none the check wins, and the old value stays only where the check
        // read nothing. A whole group changes hands (used with total, power with battery), so no value mixes 2 readings.
        public static void PickHardware(Machine m, DateTimeOffset now)
        {
            Hardware own = m.Own;
            if (own == null) return;
            bool fresh = m.Hb && m.LastSeen.HasValue && (now - m.LastSeen.Value).TotalMinutes <= StaleMinutes;
            if (own.Cpu.HasValue && !(fresh && m.Cpu.HasValue)) m.Cpu = own.Cpu;
            bool ownMem = own.MemTotal.HasValue && Finite(own.MemTotal.Value) && own.MemTotal.Value > 0 && own.MemUsed.HasValue && Finite(own.MemUsed.Value) && own.MemUsed.Value >= 0;
            bool hbMem = m.MemUsed.HasValue && Finite(m.MemUsed.Value) && m.MemUsed.Value >= 0 && m.MemTotal.HasValue && Finite(m.MemTotal.Value) && m.MemTotal.Value > 0;
            if (ownMem && !(fresh && hbMem)) { m.MemUsed = own.MemUsed; m.MemTotal = own.MemTotal; }
            if (own.Disks != null && own.Disks.Count > 0 && !(fresh && m.Disks != null && m.Disks.Count > 0)) m.Disks = own.Disks;
            if ((own.OnAc.HasValue || own.Battery.HasValue) && !(fresh && (m.OnAc.HasValue || m.Battery.HasValue))) { m.OnAc = own.OnAc; m.Battery = own.Battery; }
            if (own.Uptime.HasValue && !(fresh && m.Uptime.HasValue)) m.Uptime = own.Uptime;
            if (ownMem && !m.MacMemFree.HasValue) m.MacMemFree = 100 - own.MemUsed.Value / own.MemTotal.Value * 100;   // MemPercent, a Mac's cut-off answer
        }

        // Tracks how long a reachable PC has stayed at >= FullPercent CPU across consecutive rounds.
        // A single normal, missing or offline reading, or a gap longer than HighCpuGapMinutes (e.g. sleep), resets it.
        public static void TrackHighCpu(Machine m, Machine prev, DateTimeOffset? prevAt, DateTimeOffset now)
        {
            if (m == null) return;
            bool reach = m.Kind == "local" || m.ProbeOk == true;
            if (!reach || m.IsAndroid || !m.Cpu.HasValue || double.IsNaN(m.Cpu.Value) || double.IsInfinity(m.Cpu.Value) || Math.Round(m.Cpu.Value) < FullPercent)
            {
                m.HighCpuSince = null;
                return;
            }
            bool continuous = prev != null && prev.HighCpuSince.HasValue && prev.HighCpuSince.Value <= now
                && (!prevAt.HasValue || (now >= prevAt.Value && (now - prevAt.Value).TotalMinutes <= HighCpuGapMinutes));
            m.HighCpuSince = continuous ? prev.HighCpuSince : now;
        }

        public static bool HighCpuSustained(Machine m, DateTimeOffset now)
        {
            return m != null && !m.IsAndroid && m.Cpu.HasValue && !double.IsNaN(m.Cpu.Value) && !double.IsInfinity(m.Cpu.Value)
                && Math.Round(m.Cpu.Value) >= FullPercent && m.HighCpuSince.HasValue && (now - m.HighCpuSince.Value).TotalMinutes >= HighCpuMinutes;
        }

        // A machine whose check had not finished when the round ended gets a fresh record (Collect drops the half-filled
        // one), which must not look idle: a remote machine counts as ssh failing.
        public static void MarkLate(Machine m, int seconds)
        {
            m.Late = true;
            if (m.Kind != "local") { m.ProbeOk = false; m.ProbeError = "no answer in " + seconds.ToString(CultureInfo.InvariantCulture) + " s"; }
        }

        // A running job at least LateJobMinutes (2 h) past its ETA raises a problem; shorter overruns stay labelled "late" only.
        public static string OverdueJobMessage(FeedJob j, DateTimeOffset now)
        {
            if (j == null || !j.RunsNow || !j.Eta.HasValue) return null;
            double overMin = (now - j.Eta.Value).TotalMinutes;
            if (double.IsNaN(overMin) || double.IsInfinity(overMin) || overMin < LateJobMinutes) return null;
            string over = overMin >= 48 * 60 ? ((long)(overMin / 1440)).ToString(CultureInfo.InvariantCulture) + " d" : ((long)(overMin / 60)).ToString(CultureInfo.InvariantCulture) + " h";
            return "Job \"" + Text.Words(PlanFeed.Known(j.Title), 60) + "\" is " + over + " past ETA";
        }

        public static void Classify(Machine m, DateTimeOffset now)
        {
            m.Problems = new List<string>();
            m.HighCpu = false; m.Reason = m.Runs = "";
            m.State = "";   // this PC is checked now: Unseen reads its state text
            bool local = m.Kind == "local", tablet = m.IsAndroid;
            double? hbAge = null;   // minutes since the last heartbeat; infinity when Olympus answered without this machine
            if (m.HbKnown) hbAge = m.LastSeen.HasValue ? Math.Max(0, (now - m.LastSeen.Value).TotalMinutes) : double.PositiveInfinity;
            bool reach = local || m.ProbeOk == true, unreach = !local && m.ProbeOk == false;
            string seen = tablet ? "via " + m.Via : hbAge.HasValue ? (double.IsInfinity(hbAge.Value) ? "no heartbeat on record" : "seen " + Ago(hbAge.Value)) : "Olympus not reached";

            // Not reachable (ssh failed, no answer in time, or not checked): red, whatever the heartbeat says.
            if (!reach)
            {
                m.Level = "red"; m.State = Word(m) + " · " + seen;
                if (unreach) m.Problems.Add(tablet ? "Offline: " + m.ProbeError : "Offline: ssh failed (" + m.ProbeError + ")");
                return;
            }

            // A missing or late heartbeat while the machine answers is a collector matter, not a machine problem: 1 badge.
            m.HbBadge = HbBadge(hbAge);
            if (m.GhExit.HasValue && m.GhExit.Value > 0) m.Problems.Add("GitHub CLI (gh) is signed out");
            if (m.ClaudeIn == false) m.Problems.Add("Claude Code is signed out");
            if (m.Disks != null)
            {
                for (int i = 0; i < m.Disks.Count; i++)
                {
                    double[] d = m.Disks[i];
                    if (d != null && d.Length >= 2 && Finite(d[0]) && Finite(d[1]) && d[0] >= 0 && d[1] > 0 && Math.Round(d[0] / d[1] * 100) >= FullPercent)
                        m.Problems.Add("Disk " + (m.Disks.Count > 1 ? (i + 1).ToString(CultureInfo.InvariantCulture) + " " : "") + "is " + Pct(d[0] / d[1] * 100) + " full");
                }
            }
            double? mem = MemPercent(m);
            if (mem.HasValue && Finite(mem.Value) && Math.Round(mem.Value) >= FullPercent) m.Problems.Add("Memory is " + Pct(mem.Value) + " used");
            m.HighCpu = HighCpuSustained(m, now);
            if (m.HighCpu)
            {
                long mins = Math.Max((long)HighCpuMinutes, (long)((now - m.HighCpuSince.Value).TotalMinutes));
                m.Problems.Add("CPU is at " + Pct(m.Cpu.Value) + " for " + mins.ToString(CultureInfo.InvariantCulture) + " min");
            }
            if (m.OnAc == false && m.Battery.HasValue && Finite(m.Battery.Value) && m.Battery.Value >= 0 && Math.Round(m.Battery.Value) < LowBattery) m.Problems.Add("On battery at " + Pct(m.Battery.Value));
            foreach (FeedJob j in m.JobsNow)
            {
                string overdue = OverdueJobMessage(j, now);
                if (overdue != null) m.Problems.Add(overdue);
            }

            // The rules above compare the rounded value the card shows (Pct), so "90 %" is always full and "30 %" never low.
            // Problems are shown in the card but no longer change the colour: reachable is green or yellow only.
            m.Level = Working(m, now) ? "green" : "yellow";
            if (m.Level == "yellow") m.Reason = WhyIdle(m, now); else if (m.JobsNow.Count == 0) m.Runs = WhyWorking(m, now);
            m.State = Word(m) + " · " + seen;
        }

        // The head-row badge for a heartbeat age in minutes (null: Olympus not reached, so nothing is known).
        public static string HbBadge(double? hbAge)
        {
            if (!hbAge.HasValue || double.IsNaN(hbAge.Value) || hbAge.Value <= StaleMinutes) return "";
            if (double.IsInfinity(hbAge.Value) || hbAge.Value > OfflineMinutes) return "no heartbeat";
            return "heartbeat " + ((int)hbAge.Value).ToString(CultureInfo.InvariantCulture) + " min old";
        }

        public static string Pct(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture) + " %"; }
    }

    // ------------------------------------------------------------------ child processes, never with a console window
    internal sealed class ProcResult { public int Exit = -1; public string Out = "", Err = ""; public bool TimedOut, Failed; }

    internal static class Proc
    {
        static readonly Regex ClaudeEnv = new Regex("^(ANTHROPIC_|CLAUDE_CODE_|CLAUDECODE$|CLAUDE_AGENT_SDK)", RegexOptions.IgnoreCase);

        // ownClaude: run Claude Code with its own stored sign-in, in the home folder, never with a host session's
        // settings (the widget may have been started from a Claude Code session, whose variables it inherited).
        // talk: writes to the program and reads its answers itself (Bridge.Talk); what it returns is the output.
        public static ProcResult Run(string exe, string args, string stdin, int timeoutMs, bool ownClaude = false, Func<Stream, Stream, string> talk = null)
        {
            ProcResult r = new ProcResult();
            if (string.IsNullOrEmpty(exe)) { r.Failed = true; r.Err = "not installed"; return r; }
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WindowStyle = ProcessWindowStyle.Hidden;
            if (ownClaude)
            {
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                List<string> drop = new List<string>();
                foreach (string k in psi.EnvironmentVariables.Keys) if (ClaudeEnv.IsMatch(k)) drop.Add(k);
                foreach (string k in drop) psi.EnvironmentVariables.Remove(k);
            }
            psi.RedirectStandardInput = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;
            Process p;
            Stopwatch started = Stopwatch.StartNew();
            try { p = Process.Start(psi); }
            catch (Exception e) { r.Failed = true; r.Err = e.Message; return r; }
            // Process.Start takes one lock for the whole process, so one slow start holds up every probe: note it.
            if (started.Elapsed.TotalSeconds > 2)
                lock (slowStarts) if (slowStarts.Count < 40) slowStarts.Add(Path.GetFileName(exe) + " " + started.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            IntPtr job = TrackTree(p);
            try
            {
                using (p)
                {
                    // Pipes are read and written on their own threads, never the thread pool: blocking pipe reads there
                    // starve the pool (8 threads on the owner's PC), so later probes start late, fill their pipes and time out.
                    string outText = null, errText = null;
                    Process pp = p;
                    Thread to = Background(delegate { try { outText = talk == null ? pp.StandardOutput.ReadToEnd() : talk(pp.StandardInput.BaseStream, pp.StandardOutput.BaseStream); } catch { } });
                    Thread te = Background(delegate { try { errText = pp.StandardError.ReadToEnd(); } catch { } });
                    Background(delegate
                    {
                        try
                        {
                            // Raw ASCII bytes, no byte order mark, so sh and PowerShell read the script as written.
                            if (talk != null) to.Join();   // the input ends with the talk
                            if (stdin != null) { byte[] b = Encoding.UTF8.GetBytes(stdin); pp.StandardInput.BaseStream.Write(b, 0, b.Length); pp.StandardInput.BaseStream.Flush(); }
                            pp.StandardInput.Close();
                        }
                        catch { }
                    });
                    if (!p.WaitForExit(timeoutMs))
                    {
                        r.TimedOut = true;
                        KillTree(p, job);
                        try { p.WaitForExit(2000); } catch { }
                    }
                    // A child process that inherited the pipes can keep them open after the exit: wait 3 s at most.
                    if (to.Join(3000)) r.Out = outText ?? "";
                    if (te.Join(1000)) r.Err = errText ?? "";
                    try { if (!r.TimedOut) r.Exit = p.ExitCode; } catch { }
                }
            }
            finally { ReleaseTree(job); }
            return r;
        }

        // Attaches a Windows job object to p so every descendant it spawns (even one whose parent exits early) can be
        // terminated together if p times out. Returns IntPtr.Zero when unsupported or unavailable; KillTree then falls
        // back to taskkill /T /F (Windows) or recursive child kill (Unix) and p.Kill().
        internal static IntPtr TrackTree(Process p)
        {
            if (p == null || Environment.OSVersion.Platform == PlatformID.Unix) return IntPtr.Zero;
            IntPtr job = IntPtr.Zero;
            try
            {
                job = Native.CreateJobObjectW(IntPtr.Zero, null);
                if (job == IntPtr.Zero) return IntPtr.Zero;
                if (!Native.AssignProcessToJobObject(job, p.Handle)) { Native.CloseHandle(job); return IntPtr.Zero; }
                return job;
            }
            catch { if (job != IntPtr.Zero) try { Native.CloseHandle(job); } catch { } return IntPtr.Zero; }
        }

        internal static void ReleaseTree(IntPtr job)
        {
            if (job != IntPtr.Zero) try { Native.CloseHandle(job); } catch { }
        }

        // Terminates p and every descendant it spawned. Runs taskkill /T /F first while p's PID is still visible in the
        // process table (catching any child spawned before job assignment), then TerminateJobObject (catching any
        // grandchild whose intermediate parent already exited), then p.Kill() as a final fallback.
        internal static void KillTree(Process p, IntPtr job)
        {
            if (p != null)
            {
                int pid = 0;
                try { pid = p.Id; } catch { }
                if (pid > 0)
                {
                    if (Environment.OSVersion.Platform == PlatformID.Unix) KillUnixChildren(pid);
                    else
                    {
                        try
                        {
                            string tk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "taskkill.exe");
                            ProcessStartInfo ki = new ProcessStartInfo(File.Exists(tk) ? tk : "taskkill.exe", "/PID " + pid.ToString(CultureInfo.InvariantCulture) + " /T /F");
                            ki.UseShellExecute = false; ki.CreateNoWindow = true; ki.WindowStyle = ProcessWindowStyle.Hidden;
                            ki.RedirectStandardOutput = true; ki.RedirectStandardError = true;
                            using (Process kp = Process.Start(ki))
                                if (kp != null)
                                {
                                    Process kpp = kp;
                                    Background(delegate { try { kpp.StandardOutput.ReadToEnd(); } catch { } });
                                    Background(delegate { try { kpp.StandardError.ReadToEnd(); } catch { } });
                                    if (!kp.WaitForExit(5000)) try { kp.Kill(); } catch { }
                                }
                        }
                        catch { }
                    }
                }
            }
            if (job != IntPtr.Zero) try { Native.TerminateJobObject(job, 1); } catch { }
            if (p != null) try { if (!p.HasExited) p.Kill(); } catch { }
        }

        static void KillUnixChildren(int pid)
        {
            try
            {
                ProcessStartInfo ki = new ProcessStartInfo("/bin/sh", "-c \"k(){ for c in $(ps -o pid= --ppid $1 2>/dev/null); do k $c; kill -9 $c 2>/dev/null; done; }; k " + pid.ToString(CultureInfo.InvariantCulture) + "\"");
                ki.UseShellExecute = false; ki.CreateNoWindow = true;
                using (Process kp = Process.Start(ki)) if (kp != null && !kp.WaitForExit(3000)) try { kp.Kill(); } catch { }
            }
            catch { }
        }

        static readonly List<string> slowStarts = new List<string>();

        // The process starts that took over 2 s since the last call, e.g. "gh.exe 12.3 s, ssh.exe 11.9 s".
        public static string TakeSlowStarts()
        {
            lock (slowStarts) { string s = string.Join(", ", slowStarts.ToArray()); slowStarts.Clear(); return s; }
        }

        public static Thread Background(ThreadStart work)
        {
            Thread t = new Thread(work); t.IsBackground = true; t.Start();
            return t;
        }

        // A task on its own thread (for work that blocks on processes or the network), not on the thread pool.
        public static Task Spawn(Action work)
        {
            return Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        public static string Find(string name, params string[] fallbacks)
        {
            return FindIn(name, Environment.GetEnvironmentVariable("PATH"), fallbacks);
        }

        internal static string FindIn(string name, string pathEnv, params string[] fallbacks)
        {
            if (fallbacks != null) foreach (string f in fallbacks) if (!string.IsNullOrEmpty(f) && File.Exists(f)) return f;
            foreach (string dir in (pathEnv ?? "").Split(';'))
            {
                string d = dir.Trim().Trim('"');
                if (d.Length == 0) continue;
                try { string p = Path.Combine(d, name); if (File.Exists(p)) return p; } catch { }
            }
            return null;
        }

        public static string FirstLine(string s)
        {
            foreach (string l in (s ?? "").Split('\n')) { string t = l.Trim(); if (t.Length > 0) return Text.Cut(t, 140, "..."); }
            return "";
        }
    }

    // ------------------------------------------------------------------ a tablet, through a machine's debug bridge (issue 237)
    // The machine a tablet is connected to runs the Android debug bridge's server, on its own port 5037. The widget sends that
    // server 2 requests (adb's docs/dev/services.md): the tablet's name, then 1 read-only shell line, each with its length in 4
    // hex digits and answered with OKAY, or FAIL and a reason. It never runs the adb program, which can start or replace a
    // server: where none runs, the tablet has no reading.
    internal static class Bridge
    {
        public const int Port = 5037, TimeoutMs = 10000;
        // Only the battery, the memory, the data partition's size and the time since the start leave the tablet.
        public const string Shell = "dumpsys battery | grep -E '(powered|present|level|scale): '; grep -E '^Mem(Total|Available):' /proc/meminfo; df -k /data; cat /proc/uptime; echo @@AEND";

        // On this PC straight to the port, on another machine through `ssh -W`, which passes the bytes on to that port there.
        public static ProcResult Read(Machine via, Machine tablet, string ssh)
        {
            if (via.Alias == null) return Local(tablet.BridgePort, tablet.Device, TimeoutMs);
            return Proc.Run(ssh, Tunnel(via, tablet), null, TimeoutMs, false, delegate(Stream to, Stream from) { return Talk(to, from, tablet.Device); });
        }
        internal static string Tunnel(Machine via, Machine tablet) { return "-W 127.0.0.1:" + tablet.BridgePort.ToString(CultureInfo.InvariantCulture) + " " + Probes.SshArgs(via.Alias); }

        internal static ProcResult Local(int port, string device, int timeoutMs)
        {
            ProcResult r = new ProcResult();
            if (port < 1 || port > 65535 || timeoutMs <= 0) return r;
            int done = 0;
            using (TcpClient c = new TcpClient())
            using (new System.Threading.Timer(delegate { if (Interlocked.CompareExchange(ref done, 1, 0) == 0) { r.TimedOut = true; try { c.Close(); } catch { } } }, null, timeoutMs, Timeout.Infinite))
                try { c.Connect("127.0.0.1", port); Stream s = c.GetStream(); r.Out = Talk(s, s, device); }
                catch { }
                finally { Interlocked.Exchange(ref done, 1); }
            return r;
        }

        // "" = the server did not answer, "FAIL <reason>" = it refused, else "OKAY" and what the tablet printed, as far as it came.
        // Each request waits for its OKAY, and the connection stays open to the end: closing it would end the shell line.
        internal static string Talk(Stream to, Stream from, string device)
        {
            if (to == null || from == null || string.IsNullOrEmpty(device) || device.IndexOfAny(new char[] { '\r', '\n', '\0' }) >= 0) return "";
            StringBuilder got = new StringBuilder();
            try
            {
                foreach (string ask in new string[] { "host:transport:" + device, "shell:" + Shell })
                {
                    byte[] payload = Encoding.UTF8.GetBytes(ask);
                    if (payload.Length > 0xffff) return "";
                    byte[] hdr = Encoding.ASCII.GetBytes(payload.Length.ToString("x4", CultureInfo.InvariantCulture));
                    to.Write(hdr, 0, hdr.Length); to.Write(payload, 0, payload.Length); to.Flush();
                    string state = Take(from, 4);
                    if (state == "FAIL")
                    {
                        int len;
                        string msg = int.TryParse(Take(from, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out len) && len > 0 ? Take(from, Math.Min(len, 4096)) : "";
                        return "FAIL " + msg;
                    }
                    if (state != "OKAY") return "";
                }
                got.Append("OKAY\n");
                byte[] buf = new byte[4096]; int n;
                while (got.Length < 65536 && !Ended(got.ToString()) && (n = from.Read(buf, 0, buf.Length)) > 0) got.Append(Encoding.ASCII.GetString(buf, 0, n));
            }
            catch { }   // the connection ended, or the deadline closed it
            return got.ToString();
        }

        static string Take(Stream from, int count)
        {
            byte[] b = new byte[count]; int have = 0, n;
            while (have < count && (n = from.Read(b, have, count - have)) > 0) have += n;
            return Encoding.ASCII.GetString(b, 0, have);
        }

        internal static bool Ended(string output) { return Regex.IsMatch(output, "(?m)^@@AEND\r?\n"); }

        // The tablet's lines. As in Hardware.Parse only a line that ended counts, and what is missing or impossible stays null.
        internal static Hardware Parse(string output)
        {
            Hardware h = new Hardware(); string t = (output ?? "").Replace("\r", "");
            double? level = Find(t, "level: ([0-9]+)", 1), scale = Find(t, "scale: ([0-9]+)", 1), mem = Find(t, "MemTotal: +([0-9]+) kB", 1), up = Find(t, "([0-9]+\\.[0-9]+) [0-9]+\\.[0-9]+", 1);
            const string df = "\\S+ +([0-9]+) +[0-9]+ +([0-9]+) +[0-9]+% +/.*";
            if (scale > 0 && level <= scale && !Regex.IsMatch(t, "(?m)^ *present: false\n")) h.Battery = level / scale * 100;
            if (Regex.IsMatch(t, "(?m)^ *[A-Za-z]+ powered: true\n")) h.OnAc = true; else if (Regex.IsMatch(t, "(?m)^ *[A-Za-z]+ powered: false\n")) h.OnAc = false;
            double[] m = Hardware.Part((mem - Find(t, "MemAvailable: +([0-9]+) kB", 1)) * 1024, mem * 1024), d = Hardware.Part((Find(t, df, 1) - Find(t, df, 2)) * 1024, Find(t, df, 1) * 1024);
            if (m != null) { h.MemUsed = m[0]; h.MemTotal = m[1]; }
            if (d != null) h.Disks.Add(d);
            if (up > 0) h.Uptime = up;
            return h;
        }

        static double? Find(string text, string line, int group) { Match x = Regex.Match(text, "(?m)^ *" + line + "\n"); return x.Success ? Hardware.Num(x.Groups[group].Value) : null; }
    }

    // ------------------------------------------------------------------ the read-only probes run on the remote machines
    internal static class Probes
    {
        // Every ssh call starts the same way: never ask for a password, give up connecting after 5 s, fail a half-open
        // link after 2 missed 5 s keepalives (10 s) instead of waiting out the 45 s round, and print only errors.
        public static string SshArgs(string alias) { return "-o BatchMode=yes -o ConnectTimeout=5 -o ServerAliveInterval=5 -o ServerAliveCountMax=2 -o LogLevel=ERROR " + alias + " "; }

        // A Mac's or Linux machine's hardware (class Hardware), from what every account may read. It runs in a subshell, so a value
        // that can't be read never ends the check. Used = total - what is free for this account; CPU = the load over 1 s; a Linux
        // machine that lists no battery runs on AC.
        internal const string UnixHardware = @"(
LC_ALL=C; export LC_ALL
if [ ""$(uname)"" = Darwin ]; then
  sysctl -n hw.memsize kern.memorystatus_level | tr '\n' ' ' | awk '$1>0&&$2!=""""{printf ""@@MEM %.0f %.0f\n"",$1*(100-$2)/100,$1}'
  sysctl -n kern.boottime | awk -v n=""$(date +%s)"" '{for(i=1;i+2<=NF;i++)if($i==""sec""){b=$(i+2)+0;if(b>0&&n>b)printf ""@@UP %.0f\n"",n-b;exit}}'
  pmset -g batt | awk '/AC Power/{s=""ac""}/Battery Power/{s=""battery""}/InternalBattery/&&match($0,/[0-9]+%/){p=substr($0,RSTART,RLENGTH-1)}END{if(s!="""")print ""@@POWER"",s,(p==""""?""-"":p)}'
else
  awk '/^MemTotal:/{t=$2}/^MemAvailable:/{a=$2}END{if(t>0&&a!="""")printf ""@@MEM %.0f %.0f\n"",(t-a)*1024,t*1024}' /proc/meminfo
  awk '{print ""@@UP"",$1;exit}' /proc/uptime
  if [ -d /sys/class/power_supply ]; then
    s=ac; k=0; t=0
    for d in /sys/class/power_supply/*; do
      [ ""$(cat ""$d/type"")"" = Battery ] && [ ""$(cat ""$d/scope"")"" != Device ] || continue
      case $(cat ""$d/status"") in Discharging) s=battery;; Charging|Full|'Not charging') ;; *) [ $s = battery ] || s=unknown;; esac
      c=$(cat ""$d/capacity""); case $c in ''|*[!0-9]*) ;; *) k=$((k+1)); t=$((t+c));; esac
    done
    if [ $k -gt 0 ]; then echo ""@@POWER $s $((t/k))""; else echo ""@@POWER $s -""; fi
  fi
fi
df -Pk / | awk 'NR==2&&$2>0{printf ""@@DISK %.0f %.0f\n"",($2-$4)*1024,$2*1024}'
if [ ""$(uname)"" = Darwin ]; then
  top -l 2 -n 0 -s 1 | awk '/^CPU usage:/{n++;for(i=2;i<=NF;i++)if($i~/^idle/)v=$(i-1)}END{if(n>1&&v!="""")printf ""@@CPU %.1f\n"",100-v}'
else
  j() { awk '/^cpu /{printf ""%.0f %.0f\n"",$2+$3+$4+$5+$6+$7+$8+$9,$5+$6;exit}' /proc/stat; }
  a=$(j); sleep 1; echo ""$a $(j)"" | awk 'NF==4&&$3>$1{printf ""@@CPU %.1f\n"",100*(1-($4-$2)/($3-$1))}'
fi
) </dev/null 2>/dev/null
";

        // Both scripts say how many Claude Code processes run, on 1 machine read the plan feed's file (at #PLAN, Plan
        // below), then check the sign-ins when asked. They never open a Claude Code transcript.
        // POSIX sh (Linux: bash, a Mac: zsh as login shell), read from stdin: `ssh host sh -s [-- auth]`.
        public const string Unix = @"PATH=""$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH""; export PATH
A=; W=; for a in ""$@""; do case $a in auth) A=1;; work) W=1;; esac; done
if [ ""$(uname)"" = Darwin ]; then
  n=$(ps -axo comm= | grep -cE '(^|/)claude$|/claude/versions/[^/]+$')
  echo ""@@MEMFREE $(sysctl -n kern.memorystatus_level 2>/dev/null)""
else
  n=$(ps -eo args= | awk '{print $1}' | grep -cE '(^|/)claude$')
fi
echo ""@@PROCS $n""
echo ""@@HEADLESS $(ps -eo args= 2>/dev/null | grep -E '^([^ ]*/)?claude( .*)? (-p|--print)( |$)' | grep -Ev ' (-p|--print) ""?/usage' | wc -l | tr -d ' ')""
" + UnixHardware + @"#PLAN
if [ -n ""$W"" ]; then
for d in ""$HOME""/.nvm/versions/node/*/bin; do [ -d ""$d"" ] && PATH=""$d:$PATH""; done
js=""$HOME/.claude/hooks/work-hours.js""
if [ -f ""$js"" ] && command -v node >/dev/null 2>&1; then
for x in ""$HOME""/.claude/work-hours/*.json; do
[ -f ""$x"" ] || continue
head -n 6 ""$x"" | grep -qE '^  ""status"": ""(planned|running|paused|reporting|stalled)""' || continue
o=$(node ""$js"" status ""$(basename ""$x"" .json)"" 2>/dev/null)
[ -n ""$o"" ] || continue
echo ""@@WRUN $(printf '%s\n' ""$o"" | head -n 1)""
printf '%s\n' ""$o"" | grep '^Next: ' | head -n 1 | sed 's/^/@@WNEXT /'
done
fi
ps -eo etime=,args= 2>/dev/null | grep -E '^ *[0-9:-]+ ([^ ]*/)?claude( .*)? (-p|--print)( |$)' | grep -Ev ' (-p|--print) ""?/usage' | awk '{print ""@@WHEAD "" $1}'
command -v docker >/dev/null 2>&1 && docker ps --format '{{.Names}}|{{.Status}}' 2>/dev/null | sed 's/^/@@WDOCK /'
echo ""@@WEND""
fi
if [ -n ""$A"" ]; then
gh auth status -h github.com >/dev/null 2>&1; g=$?
command -v gh >/dev/null 2>&1 || g=missing
c=$(claude auth status 2>/dev/null | grep -oE '""loggedIn"": *(true|false)' | grep -oE '(true|false)$' | head -n 1)
echo ""@@AUTH gh=$g claude=${c:-unknown}""
fi
if command -v docker >/dev/null 2>&1; then o=$(docker ps --format '{{.Names}}' 2>/dev/null) && { echo ""@@DOCKER up""; printf '%s\n' ""$o"" | grep . | head -n 40 | sed 's/^/@@DOCK /'; } || echo ""@@DOCKER down""; else echo ""@@DOCKER none""; fi
P=""$HOME/.local/state/compute-pool""
if [ -d ""$P"" ]; then
for x in ""$P/worker.json"" ""$P""/lanes/*/worker.json; do [ -f ""$x"" ] && echo ""@@POOL $(tr -d '\r\n' < ""$x"" | grep -o '""current"": *{[^{}]*}' | head -n 1)""; done
[ -f ""$P/pace.json"" ] && echo ""@@PACEJ $(head -c 4000 ""$P/pace.json"" | tr -d '\r\n')""
[ -f ""$P/limits.json"" ] && echo ""@@LIMJ $(head -c 4000 ""$P/limits.json"" | tr -d '\r\n')""
fi
echo ""@@END""
";

        // Windows PowerShell 5.1, sent inside -EncodedCommand (EncodeWin below), so cmd.exe quoting never applies.
        // "$auth = $true" is prepended when sign-in is checked.
        public const string Win = @"$ErrorActionPreference = 'SilentlyContinue'
$n = @(Get-Process claude | Where-Object { $_.Path -and $_.Path -notlike '*\WindowsApps\*' }).Count
""@@PROCS $n""
'@@HEADLESS ' + @(Get-CimInstance Win32_Process -Filter ""Name='claude.exe'"" | ? { $_.CommandLine -match '\s(-p|--print)(\s|$)(?!""?/usage)' }).Count
#PLAN
if ($auth) {
  $g = 'missing'; if (Get-Command gh) { & gh auth status -h github.com *> $null; $g = $LASTEXITCODE }
  $c = (& claude auth status 2>$null | Out-String)
  $ci = 'unknown'; if ($c -match '""loggedIn"":\s*true') { $ci = 'true' } elseif ($c -match '""loggedIn"":\s*false') { $ci = 'false' }
  ""@@AUTH gh=$g claude=$ci""
}
'@@END'
";

        // The Windows probe travels whole inside -EncodedCommand, never on stdin: Windows OpenSSH sometimes never passed
        // on the end of stdin, so PowerShell waited in [Console]::In.ReadToEnd() for good (2 Windows machines,
        // 2026-11-22: the probe timed out, and the waiting powershell.exe and its cmd.exe stayed behind after the
        // session ended). Not compressed: Defender on one Windows machine refuses a deflated script ("Access is denied."). Leading
        // spaces are dropped to keep the command under cmd.exe's 8191-character limit (Remote checks it).
        static readonly string WinCommand = EncodeWin(false, ""), WinCommandAuth = EncodeWin(true, "");
        public static string WinMain(bool auth, string plan) { return plan.Length > 0 ? EncodeWin(auth, plan) : auth ? WinCommandAuth : WinCommand; }
        public static string UnixMain(string plan) { return Unix.Replace("\r", "").Replace("#PLAN\n", Plan(false, plan)); }

        // The lines that read the plan feed's file, between @@PLAN and @@PLANEND (nothing between them: no such file).
        // A path may start with ~, and on Windows hold %NAME% variables. "" = the feed is not on this machine.
        static string Plan(bool win, string path)
        {
            if (path.Length == 0) return "";
            if (!win) return "f='" + path.Replace("'", "'\\''") + "'; case $f in '~/'*) f=\"$HOME/${f#??}\";; esac\necho @@PLAN; [ -f \"$f\" ] && cat \"$f\"; echo; echo @@PLANEND\n";
            // Base64 so no typographic quote (which PowerShell also treats as a string end) can break out of '...'.
            return "'@@PLAN'; $f = [Environment]::ExpandEnvironmentVariables([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('"
                + Convert.ToBase64String(Encoding.UTF8.GetBytes(Home(path)))
                + "'))); if (Test-Path -LiteralPath $f) { [IO.File]::ReadAllText($f) }; '@@PLANEND'\n";
        }
        internal static string Home(string path) { return path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal) ? "%USERPROFILE%" + path.Substring(1) : path; }

        // The extended view's work check on a Windows machine: its own ssh call, run beside the main probe only while the
        // view is open. The same @@W lines as the Unix probe.
        public const string WinWork = @"$ErrorActionPreference = 'SilentlyContinue'
$js = Join-Path $env:USERPROFILE '.claude\hooks\work-hours.js'
if ((Test-Path $js) -and (Get-Command node)) {
  foreach ($x in @(Get-ChildItem (Join-Path $env:USERPROFILE '.claude\work-hours') -Filter *.json -File)) {
    if (-not ((Get-Content $x.FullName -TotalCount 6) -match '^  ""status"": ""(planned|running|paused|reporting|stalled)""')) { continue }
    $o = @(& node $js status $x.BaseName 2>$null)
    if ($o.Count) { '@@WRUN ' + $o[0]; $o | Where-Object { $_ -like 'Next: *' } | Select-Object -First 1 | ForEach-Object { '@@WNEXT ' + $_ } }
  }
}
Get-CimInstance Win32_Process -Filter ""Name='claude.exe'"" | Where-Object { $_.CreationDate -and $_.CommandLine -match '\s(-p|--print)(\s|$)(?!""?/usage)' } | ForEach-Object { '@@WHEAD ' + [Math]::Max(0, [long]((Get-Date) - $_.CreationDate).TotalSeconds) }
if (Get-Command docker) { docker ps --format '{{.Names}}|{{.Status}}' 2>$null | ForEach-Object { '@@WDOCK ' + $_ } }
'@@WEND'
";

        public static readonly string WinWorkCommand = Encode(WinWork);

        // A Windows machine's hardware, the same lines as the Unix probe, for a standard account: no WMI and no performance
        // counters, which Windows can refuse to an account without administrator rights over ssh. BatteryChargeStatus 128 = no
        // battery, 255 = not known. GetSystemTimes counts idle time as kernel time.
        public const string WinHardware = @"$ErrorActionPreference = 'SilentlyContinue'
'@@UP ' + [long]([Diagnostics.Stopwatch]::GetTimestamp() / [Diagnostics.Stopwatch]::Frequency)
[IO.DriveInfo]::GetDrives() | ? { $_.DriveType -eq 'Fixed' -and $_.IsReady } | % { '@@DISK ' + ($_.TotalSize - $_.AvailableFreeSpace) + ' ' + $_.TotalSize }
Add-Type -AssemblyName Microsoft.VisualBasic, System.Windows.Forms
$m = New-Object Microsoft.VisualBasic.Devices.ComputerInfo
'@@MEM ' + ($m.TotalPhysicalMemory - $m.AvailablePhysicalMemory) + ' ' + $m.TotalPhysicalMemory
$w = [Windows.Forms.SystemInformation]::PowerStatus
$b = '-'; if (-not ([int]$w.BatteryChargeStatus -band 128) -and $w.BatteryLifePercent -ge 0 -and $w.BatteryLifePercent -le 1) { $b = [int][Math]::Round($w.BatteryLifePercent * 100) }
'@@POWER ' + @{ Online = 'ac'; Offline = 'battery'; Unknown = 'unknown' }[""$($w.PowerLineStatus)""] + "" $b""
$c = Add-Type -PassThru -Namespace W -Name T '[System.Runtime.InteropServices.DllImport(""kernel32"")] public static extern bool GetSystemTimes(out long i, out long k, out long u);'
$i = $k = $u = $x = $y = $z = [long]0
if ($c::GetSystemTimes([ref]$i, [ref]$k, [ref]$u)) { Start-Sleep 1; [void]$c::GetSystemTimes([ref]$x, [ref]$y, [ref]$z); $t = $y - $k + $z - $u; if ($t -gt 0) { '@@CPU ' + [Math]::Max(0, [Math]::Min(100, [int][Math]::Round(100 * (1 - ($x - $i) / $t)))) } }
";

        // The hardware, then Docker and the compute pool on a Windows machine: a small ssh call of its own beside the main probe
        // every round (Docker can be slow to answer; the hardware comes before it, so it is read either way). The same @@DOCKER,
        // @@DOCK, @@POOL, @@PACEJ and @@LIMJ lines as the Unix probe, then @@XEND.
        public const string WinExtras = WinHardware + @"if (Get-Command docker) { $o = @(docker ps --format '{{.Names}}' 2>$null); if ($LASTEXITCODE -eq 0) { '@@DOCKER up'; $o | Where-Object { $_ } | Select-Object -First 40 | ForEach-Object { '@@DOCK ' + $_ } } else { '@@DOCKER down' } } else { '@@DOCKER none' }
$p = Join-Path $env:USERPROFILE '.local\state\compute-pool'
if (Test-Path $p) {
  $w = @(Join-Path $p 'worker.json') + @(Get-ChildItem (Join-Path $p 'lanes') -Directory | ForEach-Object { Join-Path $_.FullName 'worker.json' })
  foreach ($x in $w) { if (Test-Path -LiteralPath $x) { try { '@@POOL ' + ([regex]::Match([IO.File]::ReadAllText($x), '""current""\s*:\s*\{[^{}]*\}').Value -replace '\s+', ' ') } catch {} } }
  $t = @{ pace = '@@PACEJ '; limits = '@@LIMJ ' }
  foreach ($n in $t.Keys) { $f = Join-Path $p ($n + '.json'); if (Test-Path -LiteralPath $f) { try { $t[$n] + ([IO.File]::ReadAllText($f) -replace '\s+', ' ') } catch {} } }
}
'@@XEND'
";

        public static readonly string WinExtrasCommand = Encode(WinExtras);
        internal static readonly string WinHardwareCommand = Encode(WinHardware);   // for --test-probe, on this PC

        // The extended view's usage check (UsageInfo), its own ssh call beside the rounds: Claude Code takes 3 to 10 s
        // to print it. Its stdin is /dev/null: under `sh -s` it would otherwise read the rest of this script.
        public const string UnixUsage = @"PATH=""$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH""; export PATH
cd ""$HOME"" || exit 1
o=$(claude -p /usage --no-session-persistence --strict-mcp-config </dev/null 2>/dev/null | grep -E '^Current (session|week)')
[ -n ""$o"" ] && printf '%s\n' ""$o""
f=""$HOME/Library/Application Support/ClaudeUsageWidget/reading.json""
[ -z ""$o"" ] && [ -f ""$f"" ] && echo ""@@UREAD $(head -c 20000 ""$f"" | tr -d '\r\n')""
j=""$HOME/.claude.json""
[ -f ""$j"" ] && echo ""@@UACCT $(grep -o '""emailAddress"": *""[^""]*""' ""$j"" | head -1 | cut -d'""' -f4)|$(grep -o '""organizationName"": *""[^""]*""' ""$j"" | head -1 | cut -d'""' -f4)""
echo ""@@UEND""
";

        public const string WinUsage = @"$ErrorActionPreference = 'SilentlyContinue'
Set-Location $env:USERPROFILE
& claude -p '/usage' --no-session-persistence --strict-mcp-config 2>$null | Where-Object { $_ -match '^Current (session|week)' }
$p = Join-Path $env:USERPROFILE '.claude.json'
if (Test-Path -LiteralPath $p) {
  $j = [IO.File]::ReadAllText($p)
  '@@UACCT ' + [regex]::Match($j, '""emailAddress""\s*:\s*""([^""]*)""').Groups[1].Value + '|' + [regex]::Match($j, '""organizationName""\s*:\s*""([^""]*)""').Groups[1].Value
}
'@@UEND'
";

        public static readonly string WinUsageCommand = Encode(WinUsage);

        static string EncodeWin(bool auth, string plan) { return Encode((auth ? "$auth = $true\n" : "") + Win.Replace("\r", "").Replace("#PLAN\n", Plan(true, plan))); }

        static string Encode(string body)
        {
            string script = "$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8\n" + body;
            script = Regex.Replace(script.Replace("\r", ""), "(?m)^[ \t]+", "");
            return "powershell -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        }
    }

    // ------------------------------------------------------------------ the log (small, rotating) and paths
    // Hang guard: the UI thread stamps Beat() on every tick; a background thread restarts the widget when that stamp is
    // StaleSeconds old on 2 checks in a row. Right after sleep the 1st check can see an old stamp, the 2nd never does
    // (the UI ticks again within a second), so a healthy widget is never replaced. The scheduled task can't do this
    // check: it runs the widget itself and ignores new runs while it is still running, hung or not.
    internal static class HangGuard
    {
        public const int CheckMs = 30000;
        public const double StaleSeconds = 120;
        static long beat = Stopwatch.GetTimestamp();

        public static void Beat() { Interlocked.Exchange(ref beat, Stopwatch.GetTimestamp()); }
        internal static double ElapsedSeconds(long from, long to) { long d = to - from; return d <= 0 || Stopwatch.Frequency <= 0 ? 0 : d / (double)Stopwatch.Frequency; }

        // Pure: restart when this check and the one before both saw a stale stamp.
        public static bool Decide(double ageSec, bool wasStale, out bool stale)
        {
            stale = ageSec >= StaleSeconds;
            return stale && wasStale;
        }

        public static void Start(Action<string> log)
        {
            Thread t = new Thread(delegate()
            {
                bool wasStale = false;
                while (true)
                {
                    Thread.Sleep(CheckMs);
                    double age = ElapsedSeconds(Interlocked.Read(ref beat), Stopwatch.GetTimestamp());
                    bool stale;
                    if (Decide(age, wasStale, out stale)) { Restart(age, log); return; }
                    wasStale = stale;
                }
            });
            t.IsBackground = true; t.Name = "hang guard"; t.Start();
        }

        // A new copy waits for this one's lock (--replace), then this one ends itself: its hung UI thread can't exit.
        static void Restart(double age, Action<string> log)
        {
            try
            {
                Process me = Process.GetCurrentProcess();
                try { log("hung: the UI thread was silent for " + ((int)age).ToString(CultureInfo.InvariantCulture) + " s; restarting (pid " + me.Id.ToString(CultureInfo.InvariantCulture) + ")"); } catch { }
                ProcessStartInfo psi = new ProcessStartInfo(me.MainModule.FileName, "--replace");
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                Process.Start(psi);
                me.Kill();
            }
            catch (Exception e) { try { log("restart failed: " + e.Message); } catch { } }
        }

        // --replace: the copy that takes over waits up to 15 s for the hung one to let go of the single-instance lock.
        public static bool TakeOver(Mutex mutex, string[] args)
        {
            if (mutex == null || args == null || args.Length != 1 || args[0] != "--replace") return false;
            try { return mutex.WaitOne(15000); }
            catch (AbandonedMutexException) { return true; }
        }
    }

    internal static class Log
    {
        static readonly object Gate = new object();
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local\\state\\machines-widget"); } }
        public static string FilePath { get { return Path.Combine(Dir, "widget.log"); } }
        internal static string CleanLine(string line) { return string.IsNullOrEmpty(line) ? "" : line.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' '); }

        public static void Write(string line)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    FileInfo fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 512 * 1024) { File.Copy(FilePath, FilePath + ".1", true); File.WriteAllText(FilePath, ""); }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + CleanLine(line) + "\r\n");
                }
                catch { }
            }
        }

        // The saved files (history, settings, alerts, usage, status) go through a .tmp file and a swap, so a crash or
        // power cut mid-write leaves the old file, never a half-written one. UTF-8 without a BOM, as before.
        public static void WriteAtomic(string path, string text)
        {
            WriteAtomicBytes(path, new UTF8Encoding(false).GetBytes(text ?? ""));
        }

        public static void WriteAtomicBytes(string path, byte[] data)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(dir);
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                File.WriteAllBytes(tmp, data ?? new byte[0]);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        // Reads a saved file, waiting out a short lock (a backup or virus scan holding it) with 3 tries 200 ms apart.
        // Throws when it still can't, so the caller knows the file is there but unread, not missing.
        public static string ReadShared(string path)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader r = new StreamReader(fs, Encoding.UTF8, true)) return r.ReadToEnd();
                }
                catch (IOException) { if (i >= 2 || !File.Exists(path)) throw; Thread.Sleep(200); }
            }
        }
    }

    // ------------------------------------------------------------------ one collection round's result
    internal sealed class Snapshot
    {
        public List<Machine> Machines = new List<Machine>();
        public DateTimeOffset At;
        public double Seconds;
        public bool OlympusOk, CiOk, NoNetwork;
        public string OlympusError = "";
        public string ConfigError = "";   // why config.json could not be used ("" = fine)
        public DateTimeOffset? CallsShortUntil;   // when GitHub's hourly calls are back, while they are short; else null
        public DeviceRegister Register;   // the 1 machines register (PC, tablet, phone; null when not set up or not yet read)
    }

    // ------------------------------------------------------------------ the runner lists read with gh
    // Each source's last good answer with its time, in memory and in runners.json: a restart while GitHub's hourly calls are
    // short, or a failed read, still has it. Over KeepMinutes old it is not shown any more.
    internal sealed class RunnerLists
    {
        internal const double KeepMinutes = 60;
        static readonly Regex Tag = new Regex("^(W/)?\"[A-Za-z0-9+/=_:.-]+\"$");
        readonly string path; readonly object gate = new object();
        // By address: { at, etag, total_count, runners: [{ name, status, busy }] }, as the file has it; null until it is read.
        Dictionary<string, object> saved;
        // Of the last Read: when the calls are back while they are short, the time of a kept list (null = read now), and whether a
        // source gave no whole list.
        public DateTimeOffset? ShortUntil; public DateTime? KeptAt; public bool Part;
        public RunnerLists(string path) { this.path = path; }

        // gh's arguments; with the last answer's tag an unchanged list comes back as HTTP 304, which costs no call.
        internal static string GhArgs(string address, string etag)
        {
            return "api -i \"" + address + "\"" + (Tag.IsMatch(etag ?? "") ? " -H \"If-None-Match: " + etag.Replace("\"", "\\\"") + "\"" : "");
        }

        // The runners of every source, read now or, while the calls are short or no source answers, the kept ones; null = none.
        // ask: runs gh for an address and the tag of its last answer.
        public object[] Read(string[] sources, DateTimeOffset? shortUntil, DateTimeOffset now, Func<string, string, ProcResult> ask)
        {
            ShortUntil = shortUntil; KeptAt = null; Part = false;
            if (sources == null || sources.Length == 0) return null;
            if (saved == null) saved = Load();
            object[] read = null;
            if (!shortUntil.HasValue)
            {
                List<string> good = new List<string>();
                read = Collector.ReadRunners(sources, delegate(string a) { return Fresh(a, now, ask, good); }, out Part);
                lock (gate) if (good.Count > 0) Save(sources);
            }
            if (read != null) return read;
            DateTimeOffset? oldest = null;
            read = Collector.ReadRunners(sources, delegate(string a)
            {
                lock (gate)
                {
                    object had; DateTimeOffset? at = saved.TryGetValue(a, out had) ? J.Time(J.Str(J.Get(had, "at"))) : null;
                    double age = at.HasValue ? (now - at.Value).TotalMinutes : double.NaN;
                    if (!(age >= -1 && age <= KeepMinutes)) return new ProcResult { Exit = 1 };   // a clock may be 1 minute ahead
                    if (!oldest.HasValue || at.Value < oldest.Value) oldest = at;
                    return new ProcResult { Exit = 0, Out = J.Write(had) };
                }
            }, out Part);
            if (read != null) KeptAt = UsageInfo.Clock(oldest.Value);
            return read;
        }

        // One source asked now. A good answer is kept; an unchanged one (304) is the kept one, read now.
        ProcResult Fresh(string address, DateTimeOffset now, Func<string, string, ProcResult> ask, List<string> good)
        {
            object had; lock (gate) saved.TryGetValue(address, out had);
            ProcResult r = ask(address, J.Str(J.Get(had, "etag")) ?? "");
            Match head = Regex.Match(r.Out ?? "", @"\AHTTP/\S+ (\d+).*?\r?\n\r?\n", RegexOptions.Singleline);
            object list = had;
            if (r.TimedOut || had == null || head.Groups[1].Value != "304")
            {
                if (r.TimedOut || r.Exit != 0)
                {
                    // GitHub's own word that the calls are used up, for a PC without the pause file or with an old one.
                    double reset;
                    if (Header(head.Value, "x-ratelimit-remaining") == "0" && double.TryParse(Header(head.Value, "x-ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out reset) && J.Unix(reset) > now)
                        lock (gate) ShortUntil = J.Unix(reset);
                    return r;
                }
                list = J.Parse((r.Out ?? "").Substring(head.Length));
                if (J.Get(list, "runners") == null) return new ProcResult { Exit = 0, Out = J.Write(list) };
            }
            string etag = head.Groups[1].Value == "304" ? J.Str(J.Get(had, "etag")) : Header(head.Value, "etag");
            Dictionary<string, object> keep = new Dictionary<string, object>();
            keep["at"] = now.ToString("o", CultureInfo.InvariantCulture); keep["etag"] = etag; keep["total_count"] = J.Get(list, "total_count");
            keep["runners"] = Array.ConvertAll(J.Arr(J.Get(list, "runners")), delegate(object o)
            {
                Dictionary<string, object> x = new Dictionary<string, object>();
                foreach (string k in new string[] { "name", "status", "busy" }) x[k] = J.Get(o, k);
                return (object)x;
            });
            lock (gate) { saved[address] = keep; good.Add(address); }
            return new ProcResult { Exit = 0, Out = J.Write(keep) };
        }

        static string Header(string head, string name) { return Regex.Match(head, "^" + name + @":[ \t]*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline).Groups[1].Value; }

        // A missing or damaged file is no list; the next good read writes it again.
        Dictionary<string, object> Load()
        {
            try { if (File.Exists(path)) return J.Parse(Log.ReadShared(path)) as Dictionary<string, object> ?? new Dictionary<string, object>(); }
            catch (Exception e) { Log.Write("runners.json not read: " + e.Message); }
            return new Dictionary<string, object>();
        }

        // Called under lock (gate). Only the sources config.json names now stay.
        void Save(string[] sources)
        {
            foreach (string a in new List<string>(saved.Keys)) if (!Array.Exists(sources, x => a == Collector.RunnersOf(x))) saved.Remove(a);
            try { Log.WriteAtomic(path, J.Write(saved)); }
            catch (Exception e) { Log.Write("runners.json not saved: " + e.Message); }
        }
    }

    // ------------------------------------------------------------------ the collector (background thread)
    internal sealed class Collector
    {
        static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // The Olympus machines page, from the MCP address Claude Code keeps in ~/.claude.json ("" until it is read); the
        // offline notifications and the menu open it.
        public static volatile string OlympusPage = "";

        volatile Snapshot latest;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool authNow;
        string tokenKey = "", tokenUrl = "", tokenHeader = "";
        string lastSummary = "";

        public Snapshot Latest { get { return latest; } }
        public static string StatusPath { get { return Path.Combine(Log.Dir, "status.json"); } }
        static string Ssh { get { return Proc.Find("ssh.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\OpenSSH\\ssh.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative\\OpenSSH\\ssh.exe")); } }
        static string Gh { get { return Proc.Find("gh.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI\\gh.exe")); } }
        static string Claude { get { return Proc.Find("claude.exe", Path.Combine(Home, ".local\\bin\\claude.exe")); } }

        // Whether this PC has any active non-loopback network interface; overridable in tests.
        internal static Func<bool> CheckLocalNetwork = DefaultLocalNetworkUp;
        static bool DefaultLocalNetworkUp()
        {
            try { return NetworkInterface.GetIsNetworkAvailable(); }
            catch { return true; }
        }
        internal static bool LocalNetworkUp()
        {
            try { Func<bool> f = CheckLocalNetwork; return f == null || f(); }
            catch { return true; }
        }

        public void Start()
        {
            Thread t = new Thread(Loop); t.IsBackground = true; t.Name = "collector"; t.Start();
        }

        public void RefreshNow() { authNow = true; Busy = true; wake.Set(); }

        // Seconds between rounds (the menu's Refresh every, saved in settings.txt). Applied by waking the loop.
        public static volatile int IntervalSec = 60;
        public static readonly int[] IntervalChoices = { 60, 120, 300, 600 };
        public static string IntervalLabel(int sec) { return sec % 60 == 0 ? (sec / 60 == 1 ? "1 minute" : (sec / 60).ToString(CultureInfo.InvariantCulture) + " minutes") : sec.ToString(CultureInfo.InvariantCulture) + " seconds"; }
        // The footers' "every 60 s" (every 2 min from 120 s up).
        public static string EveryText(int sec) { return sec > 60 && sec % 60 == 0 ? "every " + (sec / 60).ToString(CultureInfo.InvariantCulture) + " min" : "every " + sec.ToString(CultureInfo.InvariantCulture) + " s"; }

        // True while the extended view is open: each round then also collects every machine's work (WorkInfo).
        public volatile bool WantWork;
        // Starts a round now without the sign-in checks (the extended view just opened).
        public void Wake() { Busy = true; wake.Set(); }

        // ------------------------------------------------ Claude Code usage (extended view)
        // Each machine's 5-hour and weekly limits, re-read every UsageMinutes all the time (also while the extended
        // view is closed, so it opens on current numbers) and kept in usage.json across restarts. A read
        // takes 3 to 10 s, so it runs beside the rounds, never inside one (a late round marks a machine offline); when
        // the last read lands, a round starts so the view shows it at once.
        public const double UsageMinutes = 5;
        const int UsageTimeoutMs = 40000;
        readonly Dictionary<string, UsageInfo> usage = new Dictionary<string, UsageInfo>();
        readonly Dictionary<string, DateTimeOffset> usageTried = new Dictionary<string, DateTimeOffset>();
        readonly HashSet<string> usageBusy = new HashSet<string>();
        bool usageLoaded;
        static string UsageCache { get { return Path.Combine(Log.Dir, "usage.json"); } }

        // Parses usage.json; when a renamed machine appears under both its old and current name, the newest reading wins.
        internal static Dictionary<string, UsageInfo> ParseUsageCache(string text)
        {
            Dictionary<string, UsageInfo> r = new Dictionary<string, UsageInfo>();
            Dictionary<string, object> d = J.Parse(text ?? "") as Dictionary<string, object>;
            if (d == null) return r;
            foreach (KeyValuePair<string, object> kv in d)
            {
                UsageInfo u = UsageInfo.FromDict(kv.Value);
                if (!u.Ok) continue;
                string key = MachineConfig.Canonical(kv.Key);
                UsageInfo had;
                if (r.TryGetValue(key, out had) && (had.ReadAt ?? DateTimeOffset.MinValue) >= (u.ReadAt ?? DateTimeOffset.MinValue)) continue;
                r[key] = u;
            }
            return r;
        }

        // Live config.json renames (former -> new name): move cached usage entries to the current name, keeping the newest reading.
        internal static void ReindexUsage(Dictionary<string, UsageInfo> map)
        {
            List<string> move = null;
            foreach (string k in map.Keys)
            {
                string c = MachineConfig.Canonical(k);
                if (!string.IsNullOrEmpty(c) && !string.Equals(k, c, StringComparison.Ordinal))
                {
                    if (move == null) move = new List<string>();
                    move.Add(k);
                }
            }
            if (move == null) return;
            foreach (string oldKey in move)
            {
                UsageInfo u = map[oldKey];
                map.Remove(oldKey);
                string dst = MachineConfig.Canonical(oldKey);
                UsageInfo had;
                if (map.TryGetValue(dst, out had) && (had.ReadAt ?? DateTimeOffset.MinValue) >= (u.ReadAt ?? DateTimeOffset.MinValue)) continue;
                map[dst] = u;
            }
        }

        // The last numbers from the previous run, shown until the first new read lands.
        void LoadUsage()
        {
            usageLoaded = true;
            try
            {
                if (!File.Exists(UsageCache)) return;
                Dictionary<string, UsageInfo> got = ParseUsageCache(Log.ReadShared(UsageCache));
                lock (usage) foreach (KeyValuePair<string, UsageInfo> kv in got) usage[kv.Key] = kv.Value;
            }
            catch (Exception e) { Log.Write("usage cache not read: " + Short(e)); }
        }

        // Called under lock (usage).
        void SaveUsage()
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                foreach (KeyValuePair<string, UsageInfo> kv in usage) if (kv.Value.Ok) d[kv.Key] = kv.Value.ToDict();
                Log.WriteAtomic(UsageCache, J.Write(d));
            }
            catch (Exception e) { Log.Write("usage cache not saved: " + Short(e)); }
        }

        // ------------------------------------------------ today's scores (company dashboard, issue 149)
        // Read every Scores.Minutes beside the rounds while a read token is saved; a failed read keeps the last good
        // answer until it is Scores.StaleMinutes old, then each machine shows "–" (never 0).
        readonly object scoreGate = new object();
        Dictionary<string, DayScore> scoreGot;
        DateTimeOffset? scoreAt, scoreTried;
        bool scoreBusy;
        string scoreErr = "";

        // True while scores are set up (a token is saved); starts a read when one is due.
        bool RefreshScores(DateTimeOffset now)
        {
            if (!File.Exists(Scores.TokenPath)) { lock (scoreGate) { scoreGot = null; scoreAt = null; scoreErr = ""; } return false; }
            lock (scoreGate)
            {
                if (scoreBusy || (scoreTried.HasValue && now - scoreTried.Value < TimeSpan.FromMinutes(Scores.Minutes))) return true;
                scoreBusy = true; scoreTried = now;
            }
            Proc.Spawn(delegate
            {
                Dictionary<string, DayScore> got = null; string err = "";
                try
                {
                    string token = Scores.LoadToken(Scores.TokenPath);
                    if (token.Length == 0) throw new Exception("the saved read token can't be opened; save it again");
                    got = Scores.Fetch(token);
                }
                catch (Exception e) { err = Short(e); }
                bool first;
                lock (scoreGate)
                {
                    first = scoreAt == null && got != null;
                    if (got != null) { scoreGot = got; scoreAt = DateTimeOffset.Now; }
                    scoreErr = err; scoreBusy = false;
                }
                if (err.Length > 0) Log.Write("score read: " + err);
                if (first) Wake();
            });
            return true;
        }

        void ApplyScores(List<Machine> ms, bool on, DateTimeOffset now)
        {
            lock (scoreGate) Scores.Apply(ms, on, scoreGot, scoreAt, scoreErr, now);
        }

        // ------------------------------------------------ the 1 machines register (PC, tablet, phone, issue 232)
        // Read every DeviceRegister.Minutes beside the rounds while registerUrl or registerPath is configured;
        // an unreadable or invalid register keeps the last good copy (loaded from machines-register.json on start).
        readonly object regGate = new object();
        DeviceRegister regGot;
        DateTimeOffset? regTried;
        string regSource = "";
        bool regLoaded, regBusy;

        DeviceRegister RefreshRegister(MachineConfig cfg, DateTimeOffset now)
        {
            string url = cfg.RegisterUrl ?? "", path = cfg.RegisterPath ?? "";
            if (url.Length == 0 && path.Length == 0)
            {
                lock (regGate) { regGot = null; regTried = null; regSource = ""; }
                return null;
            }
            string source = url + "|" + path;
            DeviceRegister cur;
            bool start = false;
            lock (regGate)
            {
                if (!regLoaded) { regLoaded = true; regGot = DeviceRegister.LoadCache(DeviceRegister.CachePath); }
                if (source != regSource) { regSource = source; regTried = null; }
                if (!regBusy && (!regTried.HasValue || now - regTried.Value >= TimeSpan.FromMinutes(DeviceRegister.Minutes)))
                {
                    regBusy = true; regTried = now; start = true;
                }
                cur = regGot;
            }
            if (start)
            {
                Proc.Spawn(delegate
                {
                    string raw = DeviceRegister.ReadSource(url, path);
                    bool changed = false, invalid = false;
                    lock (regGate)
                    {
                        if (source == regSource)
                        {
                            DeviceRegister prev = regGot;
                            DeviceRegister next = DeviceRegister.Update(prev, raw, DeviceRegister.CachePath);
                            changed = next != null && (prev == null || next.Raw != prev.Raw);
                            invalid = raw != null && next == prev && (prev == null || raw != prev.Raw);
                            regGot = next;
                        }
                        regBusy = false;
                    }
                    if (raw == null) Log.Write("machines register not read; keeping last good copy");
                    else if (invalid) Log.Write("machines register could not be parsed; keeping last good copy");
                    if (changed) Wake();
                });
            }
            return cur;
        }

        void RefreshUsage(List<Machine> ms, DateTimeOffset now)
        {
            if (!usageLoaded) LoadUsage();
            lock (usage) ReindexUsage(usage);
            foreach (Machine m in ms)
            {
                if (m.IsAndroid) continue;   // no Claude Code there
                Machine mm = m;
                lock (usage)
                {
                    DateTimeOffset t;
                    if (usageBusy.Contains(mm.Name) || (usageTried.TryGetValue(mm.Name, out t) && now - t < TimeSpan.FromMinutes(UsageMinutes))) continue;
                    usageBusy.Add(mm.Name); usageTried[mm.Name] = now;
                }
                Proc.Spawn(delegate
                {
                    UsageInfo u;
                    try { u = ReadUsage(mm); } catch (Exception e) { u = new UsageInfo(); u.Error = Short(e); }
                    bool last;
                    lock (usage)
                    {
                        // A failed check keeps the last good numbers (the view shows their age) with the new error.
                        UsageInfo old;
                        if (!u.Ok && usage.TryGetValue(mm.Name, out old) && old.Ok)
                        {
                            UsageInfo k = new UsageInfo(); k.Session = old.Session; k.Week = old.Week; k.SessionReset = old.SessionReset; k.WeekReset = old.WeekReset;
                            k.NoSession = old.NoSession; k.ReadAt = old.ReadAt; k.Source = old.Source; k.Error = u.Error;
                            k.Account = u.Account.Length > 0 ? u.Account : old.Account; k.Org = u.Account.Length > 0 ? u.Org : old.Org; u = k;
                        }
                        usage[mm.Name] = u; usageBusy.Remove(mm.Name); last = usageBusy.Count == 0;
                        SaveUsage();
                    }
                    if (!u.Ok || u.Error.Length > 0) Log.Write("usage check " + mm.Code + ": " + u.Error);
                    if (last && WantWork) Wake();
                });
            }
        }

        // For the render modes: waits until no usage check is running.
        public void WaitUsage(int ms)
        {
            Stopwatch w = Stopwatch.StartNew();
            while (w.ElapsedMilliseconds < ms) { lock (usage) if (usageBusy.Count == 0) return; Thread.Sleep(250); }
        }

        static UsageInfo ReadUsage(Machine m)
        {
            ProcResult r;
            if (m.Kind == "local")
            {
                r = Proc.Run(Claude, "-p \"/usage\" --no-session-persistence --strict-mcp-config", null, UsageTimeoutMs, true);
                string acct = "";
                try { acct = UsageInfo.AccountLine(Log.ReadShared(Path.Combine(Home, ".claude.json"))); } catch { }
                if (!r.TimedOut && !r.Failed) r.Out += "\n" + acct + "@@UEND\n";
            }
            else
            {
                string ssh = Ssh;
                if (ssh == null) throw new Exception("ssh.exe not found");
                string args = Probes.SshArgs(m.Alias);
                r = m.Kind == "win" ? Proc.Run(ssh, "-n " + args + "\"" + Probes.WinUsageCommand + "\"", null, UsageTimeoutMs)
                    : Proc.Run(ssh, args + "sh -s", Probes.UnixUsage.Replace("\r", ""), UsageTimeoutMs);
            }
            UsageInfo u = UsageInfo.Parse(r.Out, DateTimeOffset.Now);
            if (!u.Ok)
            {
                string why = Proc.FirstLine(r.Err);
                if (r.TimedOut) u.Error = "no answer in " + (UsageTimeoutMs / 1000) + " s";
                else if (r.Failed) u.Error = m.Kind == "local" ? "Claude Code not found" : why;
                else if (r.Out.IndexOf("@@UEND", StringComparison.Ordinal) < 0 && why.Length > 0) u.Error = why;
            }
            return u;
        }

        // True while a round runs (and from a Refresh now click until its round ends), so the card can say so.
        public volatile bool Busy;
        // Called on the collector's thread after each round (the offline alerts).
        public Action<Snapshot> AfterRound;
        // The live widget only: config.json is checked before each round and every 5 s between rounds, and the uptime
        // history is kept. The test and render modes leave both off.
        public bool LiveConfig;
        public volatile bool ReloadConfig;   // Edit config: read the file again even if its time stamp looks the same
        public UptimeHistory History;
        DateTime cfgStamp = DateTime.MinValue, cfgSeen = DateTime.MinValue;

        // As the CI widget: a changed time stamp reloads the file; a file that failed is tried again every round
        // (its stamp is kept as MaxValue) until it parses, while the last good list stays in use.
        public void CheckConfig()
        {
            DateTime stamp = MachineConfig.Stamp();
            cfgSeen = stamp;
            if (!ReloadConfig && stamp == cfgStamp) return;
            ReloadConfig = false;
            MachineConfig old = MachineConfig.Current, next = MachineConfig.Load(old);
            cfgStamp = next.Error.Length > 0 ? DateTime.MaxValue : stamp;
            if (next.Error.Length > 0) { if (next.Error != old.Error) Log.Write(next.Error); }
            else Log.Write(stamp == DateTime.MinValue ? "config.json not found: the built-in machines (" + next.Names() + ")"
                : "config.json loaded: " + next.Machines.Count + " machines (" + next.Names() + ")");
            MachineConfig.Current = next;
        }

        void Loop()
        {
            while (true)
            {
                Busy = true;
                try
                {
                    if (LiveConfig) CheckConfig();
                    Snapshot s = Collect(latest);
                    UptimeHistory h = History;
                    if (h != null)
                    {
                        long t = s.At.ToUnixTimeSeconds();
                        h.Add(s.Machines, t, s.NoNetwork); h.Apply(s.Machines, t, UsageInfo.ClockZone); h.SaveSoon(t);
                    }
                    latest = s; Save(s, StatusPath);
                    Action<Snapshot> after = AfterRound;
                    if (after != null) after(s);
                }
                catch (Exception e) { Log.Write("collect failed: " + e.GetType().Name + ": " + e.Message); }
                Busy = false;
                // The wait in 5 s slices while config.json is watched, so a saved change shows within seconds.
                Stopwatch ws = Stopwatch.StartNew();
                while (true)
                {
                    long left = IntervalSec * 1000L - ws.ElapsedMilliseconds;
                    if (left <= 0) break;
                    if (wake.WaitOne((int)(LiveConfig ? Math.Min(left, 5000) : left))) break;
                    if (LiveConfig && (ReloadConfig || MachineConfig.Stamp() != cfgSeen)) break;
                }
            }
        }

        public Snapshot Collect(Snapshot prev)
        {
            Stopwatch sw = Stopwatch.StartNew();
            DateTimeOffset now = DateTimeOffset.Now;
            bool netBefore = LocalNetworkUp();
            bool force = authNow; authNow = false;
            bool withWork = WantWork;
            Snapshot snap = new Snapshot();
            MachineConfig cfg = MachineConfig.Current;   // one list for the whole round, even if the file changes meanwhile
            snap.Machines = cfg.Fresh(); snap.ConfigError = cfg.Error;
            // Sign-in state carries over between rounds; each machine is checked again after 10 minutes.
            foreach (Machine m in snap.Machines)
            {
                Machine old = prev == null ? null : prev.Machines.Find(delegate(Machine x) { return m.Is(x.Name); });
                if (old != null) { m.GhExit = old.GhExit; m.ClaudeIn = old.ClaudeIn; m.AuthAt = old.AuthAt; }
            }
            RefreshUsage(snap.Machines, now);
            bool scoresOn = RefreshScores(now);
            snap.Register = RefreshRegister(cfg, now);
            object hb = null; string hbErr = "";
            object[] runners = null;
            List<Task> tasks = new List<Task>();
            // When each part started and how long it took, for the log when a round is slow.
            List<string> parts = new List<string>();
            List<string> pending = new List<string>();
            Func<string, Action, Task> part = delegate(string name, Action work)
            {
                lock (parts) pending.Add(name);
                return Proc.Spawn(delegate
                {
                    double s0 = sw.Elapsed.TotalSeconds;
                    try { work(); }
                    finally
                    {
                        double s1 = sw.Elapsed.TotalSeconds;
                        lock (parts) { pending.Remove(name); parts.Add(name + " " + Secs(s0) + "+" + Secs(s1 - s0)); }
                    }
                });
            };
            tasks.Add(part("Olympus", delegate { try { hb = Olympus(); } catch (Exception e) { hbErr = Short(e); } }));
            tasks.Add(part("runners", delegate { try { runners = Runners(cfg.RunnerSources, now); } catch { } }));
            string plan = null;   // the plan feed's text when its file is on this PC
            if (cfg.PlanPath.Length > 0 && cfg.PlanMachine.Length == 0) tasks.Add(part("plan feed", delegate { plan = ReadPlan(cfg.PlanPath); }));
            bool[] probeDone = new bool[snap.Machines.Count];
            for (int i = 0; i < snap.Machines.Count; i++)
            {
                int idx = i;
                Machine mm = snap.Machines[i];
                bool auth = !mm.IsAndroid && (force || !mm.AuthAt.HasValue || now - mm.AuthAt.Value >= TimeSpan.FromMinutes(10));
                tasks.Add(part(mm.Code + (auth ? "+sign-in" : ""), delegate
                {
                    try { if (mm.Kind == "local") Local(mm, auth, withWork); else if (mm.IsAndroid) Tablet(mm, snap.Machines.Find(delegate(Machine x) { return x.Is(mm.Via); })); else Remote(mm, auth, withWork, mm.Name == cfg.PlanMachine ? cfg.PlanPath : ""); }
                    catch (Exception e) { mm.ProbeOk = false; mm.ProbeError = Short(e); }
                    finally { lock (parts) probeDone[idx] = true; }
                }));
            }
            try { Task.WaitAll(tasks.ToArray(), 45000); } catch { }
            double waited = sw.Elapsed.TotalSeconds;
            // A machine still being checked now: its late probe keeps writing to its record, which would be shown half
            // filled. Swap in a fresh record that keeps the last round's sign-in state.
            List<Machine> fresh = null;
            lock (parts)
                for (int i = 0; i < snap.Machines.Count; i++)
                {
                    if (probeDone[i]) continue;
                    if (fresh == null) fresh = cfg.Fresh();
                    Machine n = fresh[i];
                    Machine old = prev == null ? null : prev.Machines.Find(delegate(Machine x) { return n.Is(x.Name); });
                    if (old != null) { n.GhExit = old.GhExit; n.ClaudeIn = old.ClaudeIn; n.AuthAt = old.AuthAt; }
                    Rules.MarkLate(n, 45);
                    snap.Machines[i] = n;
                }

            lock (usage) { ReindexUsage(usage); foreach (Machine m in snap.Machines) { UsageInfo u; if (usage.TryGetValue(m.Name, out u)) m.Usage = u; } }
            ApplyScores(snap.Machines, scoresOn, now);
            snap.OlympusOk = hb != null; snap.OlympusError = hbErr;
            if (hb != null) MergeHeartbeats(snap.Machines, hb);
            // A list kept after a failed read is shown, but the read failed: status.json and the log still say so.
            snap.CiOk = runners != null && (!runnerLists.KeptAt.HasValue || runnerLists.ShortUntil.HasValue);
            if (runners != null) MergeRunners(snap.Machines, runners, runnerLists.KeptAt, runnerLists.Part);
            snap.CallsShortUntil = runnerLists.ShortUntil;
            snap.At = DateTimeOffset.Now;
            ApplyFeed(snap, cfg, plan);
            bool netAfter = LocalNetworkUp();
            snap.NoNetwork = Rules.RoundNoNetwork(snap.Machines, netBefore && netAfter);
            DateTimeOffset? prevAt = prev == null ? (DateTimeOffset?)null : prev.At;
            foreach (Machine m in snap.Machines)
            {
                Rules.PickHardware(m, snap.At);
                Machine old = prev == null ? null : prev.Machines.Find(delegate(Machine x) { return m.Is(x.Name); });
                Rules.TrackHighCpu(m, old, prevAt, snap.At);
                if (snap.CallsShortUntil.HasValue || snap.NoNetwork) Rules.SignInWhileShort(m, old);
                Rules.Classify(m, snap.At);
            }
            snap.Seconds = sw.Elapsed.TotalSeconds;

            StringBuilder sb = new StringBuilder();
            foreach (Machine m in snap.Machines) sb.Append(" · " + m.Code + " " + m.Level + (m.Problems.Count > 0 ? " (" + string.Join("; ", m.Problems.ToArray()) + ")" : ""));
            string summary = sb.ToString() + (snap.NoNetwork ? " · this PC has no network" : "") + (snap.OlympusOk ? "" : " · Olympus: " + hbErr) + (snap.CiOk ? "" : " · runner list unavailable") + (cfg.PlanPath.Length > 0 && feed == null ? " · plan feed not read" : "");
            Log.Write("refresh " + snap.Seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" + (summary == lastSummary ? " · unchanged" : summary));
            lastSummary = summary;
            string starts = Proc.TakeSlowStarts();
            if (snap.Seconds > 15 || starts.Length > 0)
                lock (parts)
                    Log.Write("slow round: parts (start+seconds) " + string.Join(", ", parts.ToArray()) +
                        (pending.Count > 0 ? "; still running: " + string.Join(", ", pending.ToArray()) : "") +
                        "; all parts done at " + Secs(waited) + (starts.Length > 0 ? "; slow process starts: " + starts : ""));
            return snap;
        }

        static string Secs(double s) { return s.ToString("0.0", CultureInfo.InvariantCulture); }

        internal static string Short(Exception e) { string m = Prompts.Mask((e.Message ?? "").Replace("\r", " ").Replace("\n", " ")); return Text.Cut(m, 140, "..."); }

        // ------------------------------------------------ Olympus heartbeats
        // The address and Bearer header of the Olympus MCP server Claude Code already has (~/.claude.json), as
        // ~/.claude/hooks/session-context.js finds it. Kept in memory only; never logged or written anywhere.
        void LoadToken()
        {
            string path = Path.Combine(Home, ".claude.json");
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) { tokenHeader = ""; tokenUrl = ""; OlympusPage = ""; return; }
            string key = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;
            if (key == tokenKey && tokenHeader.Length > 0) return;
            string text;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader r = new StreamReader(fs, Encoding.UTF8)) text = r.ReadToEnd();
            IDictionary<string, object> servers = J.Get(J.Parse(text), "mcpServers") as IDictionary<string, object>;
            tokenKey = key; tokenHeader = ""; tokenUrl = ""; OlympusPage = "";
            if (servers == null) return;
            List<object> order = new List<object>();
            object first; if (servers.TryGetValue("olympus", out first)) order.Add(first);
            foreach (KeyValuePair<string, object> kv in servers) if (kv.Key != "olympus") order.Add(kv.Value);
            foreach (object s in order)
            {
                string url = J.Str(J.Get(s, "url")) ?? "";
                object headers = J.Get(s, "headers");
                string auth = (J.Str(J.Get(headers, "Authorization")) ?? J.Str(J.Get(headers, "authorization")) ?? "").Trim();
                if (Regex.IsMatch(auth, "^Bearer\\s+omcp_\\S+$") && Regex.IsMatch(url, "^https://[^\\s/]+/api/mcp$"))
                {
                    tokenHeader = auth; tokenUrl = url; OlympusPage = url.Substring(0, url.Length - "/api/mcp".Length) + "/#machines"; return;
                }
            }
        }

        internal static string UnwrapSse(string type, string text)
        {
            if (type == null || type.IndexOf("event-stream", StringComparison.OrdinalIgnoreCase) < 0) return text ?? "";
            string json = "", last = "";
            foreach (string l in (text ?? "").Split('\n'))
            {
                if (!l.StartsWith("data:", StringComparison.Ordinal)) continue;
                string d = l.Substring(5).Trim();
                if (d.Length == 0) continue;
                last = d;
                if (d.StartsWith("{", StringComparison.Ordinal)) json = d;
            }
            return json.Length > 0 ? json : last;
        }

        internal static HttpWebRequest BuildOlympusRequest(string url, string auth)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST"; req.ContentType = "application/json"; req.Accept = "application/json, text/event-stream";
            req.AllowAutoRedirect = false;
            req.Headers["Authorization"] = auth;
            req.Timeout = 15000; req.ReadWriteTimeout = 15000; req.UserAgent = "machines-widget";
            return req;
        }

        object Olympus()
        {
            LoadToken();
            if (tokenHeader.Length == 0) throw new Exception("no Olympus token in ~/.claude.json");
            HttpWebRequest req = BuildOlympusRequest(tokenUrl, tokenHeader);
            byte[] body = Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"olympus_machines\",\"arguments\":{\"crossDomain\":true}}}");
            req.ContentLength = body.Length;
            using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            string text, type;
            try
            {
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { type = res.ContentType ?? ""; text = r.ReadToEnd(); }
            }
            catch (WebException we)
            {
                using (HttpWebResponse er = we.Response as HttpWebResponse)
                    throw new Exception(er != null ? "HTTP " + (int)er.StatusCode : we.Status.ToString());
            }
            text = UnwrapSse(type, text);
            object result = J.Get(J.Parse(text), "result");
            if (result == null) throw new Exception("no result in the answer");
            if (J.Bool(J.Get(result, "isError")) == true) throw new Exception("the tool answered with an error");
            object sc = J.Get(result, "structuredContent");
            if (sc == null)
            {
                object[] content = J.Arr(J.Get(result, "content"));
                if (content.Length > 0) sc = J.Parse(J.Str(J.Get(content[0], "text")) ?? "");
            }
            if (J.Get(sc, "machines") == null) throw new Exception("no machines in the answer");
            return sc;
        }

        internal static void MergeHeartbeats(List<Machine> ms, object data)
        {
            foreach (Machine m in ms) m.HbKnown = !m.IsAndroid;   // a tablet sends none
            // Olympus may list a machine under today's name or a former one (it renamed them on 2026-12-08, the widget
            // only knew the old names, so every heartbeat went unmatched); when both are listed, the newest one counts.
            Dictionary<Machine, object> pick = new Dictionary<Machine, object>();
            foreach (object o in J.Arr(J.Get(data, "machines")))
            {
                string name = J.Str(J.Get(o, "name")) ?? "";
                Machine m = ms.Find(delegate(Machine x) { return x.Is(name); });
                if (m == null || m.IsAndroid) continue;
                object had;
                // By the instant, not the text: "13:00+03:00" is older than "11:58Z" though it sorts after it.
                if (pick.TryGetValue(m, out had) && (J.Time(J.Str(J.Get(had, "lastSeenAt"))) ?? DateTimeOffset.MinValue) >= (J.Time(J.Str(J.Get(o, "lastSeenAt"))) ?? DateTimeOffset.MinValue)) continue;
                pick[m] = o;
            }
            foreach (KeyValuePair<Machine, object> kv0 in pick)
            {
                Machine m = kv0.Key; object o = kv0.Value;
                DateTimeOffset? seen = J.Time(J.Str(J.Get(o, "lastSeenAt")));
                if (seen.HasValue) m.LastSeen = seen;
                object l = J.Get(o, "latest");
                if (l == null) continue;
                m.Hb = true;
                double? cpu = J.Num(J.Get(l, "cpuPercent")); m.Cpu = cpu >= 0 && cpu <= 100 ? cpu : null;
                double? cpus = J.Num(J.Get(l, "cpuCount")); m.CpuCount = cpus > 0 ? cpus : null;
                double[] mem = Hardware.Part(J.Num(J.Get(l, "memUsedBytes")), J.Num(J.Get(l, "memTotalBytes")));
                if (mem != null) { m.MemUsed = mem[0]; m.MemTotal = mem[1]; }
                double? up = J.Num(J.Get(l, "uptimeSeconds")); m.Uptime = up > 0 ? up : null;
                foreach (object d in J.Arr(J.Get(l, "disks")))
                {
                    double[] dp = Hardware.Part(J.Num(J.Get(d, "usedBytes")), J.Num(J.Get(d, "totalBytes")));
                    if (dp != null) m.Disks.Add(dp);
                }
                m.OnAc = J.Bool(J.At(l, "power", "onAc"));
                double? bat = J.Num(J.At(l, "power", "batteryPercent")); m.Battery = bat >= 0 && bat <= 100 ? bat : null;
                object dk = J.Get(l, "docker");
                m.DockerState = J.Str(J.Get(dk, "state")) ?? "";
                double? c = J.Num(J.Get(dk, "containersRunning")); m.Containers = c >= 0 && c <= int.MaxValue ? (int?)(int)Math.Round(c.Value) : null;
                foreach (object r in J.Arr(J.Get(dk, "runners"))) { m.DockerRunners++; if (J.Str(J.Get(r, "state")) == "running") m.DockerRunnersUp++; }
            }
        }

        // ------------------------------------------------ GitHub runners (gh on this PC; skipped silently on failure)
        static readonly RunnerLists runnerLists = new RunnerLists(Path.Combine(Log.Dir, "runners.json"));

        static object[] Runners(string[] sources, DateTimeOffset now)
        {
            string gh = Gh;
            DateTimeOffset? shortUntil = PauseEnd(PauseText(), now.ToUnixTimeSeconds());
            // Without gh, or without the runner lists config.json names ("runnerSources"), the CI line stays unknown.
            if (gh == null) sources = null;
            return runnerLists.Read(sources, shortUntil, now, delegate(string a, string etag) { return Proc.Run(gh, RunnerLists.GhArgs(a, etag), null, 20000); });
        }

        internal static string RunnersOf(string source) { return source + "/actions/runners?per_page=100"; }

        // The runners of every source, each once; null when no source answered. part: a source gave no whole list.
        internal static object[] ReadRunners(string[] sources, Func<string, ProcResult> ask, out bool part)
        {
            List<object> all = new List<object>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool any = false; int whole = 0;
            object gate = new object();
            List<Task> calls = new List<Task>();
            foreach (string src in sources)
            {
                string a = RunnersOf(src);
                calls.Add(Proc.Spawn(delegate
                {
                    ProcResult r = ask(a);
                    if (r.TimedOut || r.Exit != 0) return;
                    object root = J.Parse(r.Out), runners = J.Get(root, "runners"); object[] list = J.Arr(runners);
                    lock (gate)
                    {
                        any = true;
                        if (runners != null && !(J.Num(J.Get(root, "total_count")) > list.Length)) whole++;
                        foreach (object o in list) { string nm = J.Str(J.Get(o, "name")) ?? ""; if (nm.Length > 0 && names.Add(nm)) all.Add(o); }
                    }
                }));
            }
            try { Task.WaitAll(calls.ToArray(), 30000); } catch { }
            lock (gate) { part = whole < sources.Length; return any ? all.ToArray() : null; }
        }

        internal const int PauseUnder = 1000;

        // The pause file every program of this PC shares: { remaining, realRemaining, reset (Unix seconds) }. A missing
        // or unreadable file, or a reset time that has passed, is no pause.
        internal static bool GitHubPaused(string text, long now) { return PauseEnd(text, now).HasValue; }

        // When the calls are back, while they are short; else null.
        internal static DateTimeOffset? PauseEnd(string text, long now)
        {
            if (string.IsNullOrEmpty(text)) return null;
            object o; try { o = J.Parse(text); } catch { return null; }
            double? left = J.Num(J.Get(o, "remaining")), real = J.Num(J.Get(o, "realRemaining")), reset = J.Num(J.Get(o, "reset"));
            if (real.HasValue && (!left.HasValue || real.Value < left.Value)) left = real;
            return left.HasValue && reset.HasValue && left.Value < PauseUnder && reset.Value > now ? J.Unix(reset) : null;
        }

        static string PauseText()
        {
            try { return Log.ReadShared(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local\\state\\gh-calls\\reserve.json")); }
            catch { return null; }
        }

        internal static void MergeRunners(List<Machine> ms, object[] runners, DateTime? keptAt = null, bool part = false)
        {
            foreach (Machine m in ms) { m.CiKnown = true; m.CiAt = keptAt; m.CiPart = part; }
            foreach (object o in runners)
            {
                string name = J.Str(J.Get(o, "name")) ?? "";
                if (name.Length == 0) continue;
                Machine m = ms.Find(delegate(Machine x) { if (x.Runners == null) return false; foreach (string p in x.Runners) if (!string.IsNullOrEmpty(p) && name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true; return false; });
                if (m == null) continue;
                m.CiTotal++;
                bool online = J.Str(J.Get(o, "status")) == "online", busy = J.Bool(J.Get(o, "busy")) == true;
                if (online) m.CiOnline++;
                if (online && busy) { m.CiBusy++; m.CiBusyNames.Add(name); }
                else if (busy) m.CiPart = true;   // GitHub lost it during a check: "busy" is its last known value, not one of now
            }
        }

        // ------------------------------------------------ the plan feed
        // The last feed read and where from. A machine that does not answer keeps it: its rows stay and grow old on
        // screen. A file that is missing or not a plan feed clears it ("No plan data").
        PlanFeed feed; string feedFrom = "";

        // here: the file's text on this PC (null: not there, or not read in time).
        internal void ApplyFeed(Snapshot s, MachineConfig cfg, string here)
        {
            string from = cfg.PlanMachine + "|" + cfg.PlanPath, text = here;
            if (from != feedFrom) { feed = null; feedFrom = from; }
            foreach (Machine m in s.Machines) if (m.PlanText != null) text = m.PlanText;
            if (text != null) feed = PlanFeed.Parse(text);
            PlanFeed.Apply(s.Machines, feed, s.At, !string.IsNullOrEmpty(cfg.PlanPath));
        }

        internal static string ReadPlan(string path)
        {
            string full = Environment.ExpandEnvironmentVariables(Probes.Home(path ?? ""));
            try
            {
                if (!File.Exists(full)) return "";
                return Log.ReadShared(full);
            }
            catch (IOException) { return File.Exists(full) ? null : ""; }
            catch { return ""; }
        }

        // ------------------------------------------------ a remote machine over ssh
        // plan: the plan feed's path when its file is on this machine ("" = not here).
        static void Remote(Machine m, bool auth, bool work, string plan)
        {
            string ssh = Ssh;
            if (ssh == null) { m.ProbeOk = false; m.ProbeError = "ssh.exe not found"; return; }
            string args = Probes.SshArgs(m.Alias);
            string input = null;
            ProcResult wr = null, xr = null; Task wt = null, xt = null;
            if (m.Kind == "win")
            {
                string cmd = Probes.WinMain(auth, plan);
                if (cmd.Length > 8000) { m.ProbeOk = false; m.ProbeError = "probe too long for cmd.exe (" + cmd.Length + " characters)"; return; }
                // The hardware (about 2 s), Docker and the compute pool: their own small call beside the main probe.
                string xa = "-n " + args + "\"" + Probes.WinExtrasCommand + "\"";
                xt = Proc.Spawn(delegate { xr = Proc.Run(ssh, xa, null, 17000); });
                // The work check is a second ssh call, run beside the main probe so the round takes no longer.
                if (work) { string wa = "-n " + args + "\"" + Probes.WinWorkCommand + "\""; wt = Proc.Spawn(delegate { wr = Proc.Run(ssh, wa, null, 25000); }); }
                args = "-n " + args + "\"" + cmd + "\"";
            }
            else { args += "sh -s" + (auth || work ? " --" : "") + (auth ? " auth" : "") + (work ? " work" : ""); input = Probes.UnixMain(plan); }
            int timeout = (auth ? 20000 : 10000) + (work && m.Kind != "win" ? 10000 : 0);
            ProcResult r = Proc.Run(ssh, args, input, timeout);
            if (wt != null) { try { wt.Wait(30000); } catch { } }
            if (xt != null) { try { xt.Wait(20000); } catch { } }
            ApplyRemote(m, r, xr, wr, timeout, auth, work);
        }

        // Each result belongs to this round and host. Only a complete, successful side probe can
        // establish reachability on its own. A banner or an echoed command is not a protocol line.
        static bool Complete(ProcResult r, string marker)
        {
            return r != null && !r.Failed && !r.TimedOut && r.Exit == 0 && r.Out != null &&
                Regex.IsMatch(r.Out, @"(?m)^" + Regex.Escape(marker) + @"\r?\n?\z");
        }

        internal static void ApplyRemote(Machine m, ProcResult r, ProcResult xr, ProcResult wr, int timeout, bool auth, bool work)
        {
            if (r == null) r = new ProcResult { Failed = true };
            string rOut = r.Out ?? "";
            bool extras = m.Kind == "win" && Complete(xr, "@@XEND");
            bool winWork = m.Kind == "win" && work && Complete(wr, "@@WEND");
            if (auth) { m.GhExit = null; m.ClaudeIn = null; m.AuthAt = null; }
            m.PlanText = PlanFeed.FromProbe(rOut);
            if (r.TimedOut)
            {
                // Both scripts print a process count first. A slow sign-in or work check must not discard that
                // reply or turn incomplete data into a result.
                if (r.Failed || !(extras || winWork || Regex.IsMatch(rOut, @"(?m)^@@PROCS [0-9]{1,9}\r?\n")))
                {
                    m.ProbeOk = false; m.ProbeError = "no answer in " + (timeout / 1000) + " s"; return;
                }
                m.ProbeOk = true;
            }
            else if (!Complete(r, "@@END"))
            {
                m.ProbeOk = false;
                string why = Proc.FirstLine(r.Err);
                m.ProbeError = why.Length > 0 ? why : !r.Failed && r.Exit == 0 ? "the probe's answer was cut off" : "exit code " + r.Exit;
                return;
            }
            else ParseProbe(m, rOut, DateTimeOffset.Now);
            // The machine answers: its hardware lines count even when the rest did not come in. They never prove an answer.
            m.Own = Hardware.Parse(m.Kind == "win" ? (xr == null ? "" : xr.Out) : rOut);
            if (extras) ParseExtras(m, xr.Out);
            if (!work) return;
            // A failed work check never marks the machine offline: the extended view says the work could not be read.
            if (winWork) m.Work = WorkInfo.Parse(wr.Out);
            else if (m.Kind != "win" && !r.TimedOut && rOut.IndexOf("@@WEND", StringComparison.Ordinal) >= 0)
                m.Work = WorkInfo.Parse(rOut);
            else
            {
                m.Work = new WorkInfo();
                m.Work.Error = wr == null && m.Kind == "win" ? "no answer" : wr != null && wr.TimedOut ? "no answer in 25 s"
                    : wr != null && Proc.FirstLine(wr.Err).Length > 0 ? Proc.FirstLine(wr.Err) : "the work check did not finish";
            }
        }

        // Reads the probe's lines: @@PROCS n, @@HEADLESS n, @@MEMFREE n, @@AUTH gh=<exit> claude=<true|false|unknown>, @@END.
        public static void ParseProbe(Machine m, string output, DateTimeOffset now)
        {
            bool end = false;
            foreach (string raw in (output ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (!line.StartsWith("@@", StringComparison.Ordinal)) continue;
                string[] f = line.Split(new char[] { ' ' }, 4);
                int n; double v;
                switch (f[0])
                {
                    case "@@PROCS": if (f.Length > 1 && int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out n)) m.ClaudeProcs = n; break;
                    case "@@HEADLESS": if (f.Length > 1 && int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out n)) m.Headless = n; break;
                    case "@@MEMFREE": if (f.Length > 1 && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 && v <= 100) m.MacMemFree = v; break;
                    case "@@AUTH":
                        Match g = Regex.Match(line, "gh=(\\S+)"), c = Regex.Match(line, "claude=(\\S+)");
                        if (g.Success) m.GhExit = g.Groups[1].Value == "missing" ? -1 : (int.TryParse(g.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (int?)n : null);
                        if (c.Success) m.ClaudeIn = c.Groups[1].Value == "true" ? true : c.Groups[1].Value == "false" ? (bool?)false : null;
                        m.AuthAt = now;
                        break;
                    case "@@END": end = true; break;
                }
            }
            m.ProbeOk = end;
            if (!end) m.ProbeError = "the probe's answer was cut off";
            ParseExtras(m, output);
        }

        // Docker and the compute pool: @@DOCKER up|down|none, @@DOCK <container>, @@POOL <a worker's "current" object,
        // empty when idle>, @@PACEJ <pace.json>, @@LIMJ <limits.json>. Lines it does not know are left alone.
        public static void ParseExtras(Machine m, string output)
        {
            List<string> docks = new List<string>(), jobs = new List<string>();
            bool pool = false;
            foreach (string raw in (output ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("@@DOCKER ", StringComparison.Ordinal)) m.ProbeDocker = line.Substring(9).Trim();
                else if (line.StartsWith("@@DOCK ", StringComparison.Ordinal)) { string d = line.Substring(7).Trim(); if (d.Length > 0) docks.Add(d); }
                else if (line == "@@POOL" || line.StartsWith("@@POOL ", StringComparison.Ordinal)) { pool = true; string j = PoolJob(line.Substring(6)); if (j.Length > 0) jobs.Add(j); }
                else if (line.StartsWith("@@PACEJ ", StringComparison.Ordinal)) { pool = true; double? t = JsonNum(line, "target"); if (t.HasValue && t.Value >= 0 && t.Value <= 1000) m.PaceTarget = t; }
                else if (line.StartsWith("@@LIMJ ", StringComparison.Ordinal)) { pool = true; double? p = JsonNum(line, "pct"); if (p.HasValue && p.Value >= 0 && p.Value <= 1000) m.PacePct = p; }
            }
            if (docks.Count > 0 || m.ProbeDocker.Length > 0) m.DockNames = docks;
            if (pool) { m.PoolKnown = true; m.PoolJobs = jobs; }
        }

        // A worker's current job from its "current" object: "<repo>#<issue>" for an issue, "<repo> work hours" for a
        // work-hours run ("" when the worker is idle). The repo without its owner.
        public static string PoolJob(string current)
        {
            Match r = Regex.Match(current ?? "", "\"repo\"\\s*:\\s*\"([^\"]+)\"");
            if (!r.Success) return "";
            string repo = r.Groups[1].Value; int sl = repo.LastIndexOf('/'); if (sl >= 0) repo = repo.Substring(sl + 1);
            Match k = Regex.Match(current, "\"kind\"\\s*:\\s*\"([^\"]*)\""), i = Regex.Match(current, "\"issue\"\\s*:\\s*([0-9]+)");
            if (i.Success) return repo + "#" + i.Groups[1].Value;
            return repo + (k.Success && k.Groups[1].Value == "hours" ? " work hours" : "");
        }

        // The first number under the key in a flat JSON text (null when there is none).
        static double? JsonNum(string json, string key)
        {
            Match x = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?)");
            double v;
            return x.Success && double.TryParse(x.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : (double?)null;
        }

        // A worker's "current" object out of its worker.json (the whole file can be long: it keeps the run history).
        internal static string PoolCurrent(string json)
        {
            return Regex.Replace(Regex.Match(json ?? "", "\"current\"\\s*:\\s*\\{[^{}]*\\}").Value, "\\s+", " ");
        }

        static string TryReadText(string path) { try { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null; } catch { return null; } }

        // This PC's Docker and compute pool, as the same lines the probes send.
        static string LocalExtras()
        {
            StringBuilder sb = new StringBuilder();
            string docker = Proc.Find("docker.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker\\Docker\\resources\\bin\\docker.exe"));
            if (docker == null) sb.Append("@@DOCKER none\n");
            else
            {
                ProcResult r = Proc.Run(docker, "ps --format \"{{.Names}}\"", null, 15000);
                if (r.TimedOut || r.Exit != 0) sb.Append("@@DOCKER down\n");
                else { sb.Append("@@DOCKER up\n"); foreach (string l in r.Out.Split('\n')) if (l.Trim().Length > 0) sb.Append("@@DOCK " + l.Trim() + "\n"); }
            }
            try
            {
                string pd = Path.Combine(Home, ".local\\state\\compute-pool");
                if (Directory.Exists(pd))
                {
                    List<string> ws = new List<string>(); ws.Add(Path.Combine(pd, "worker.json"));
                    string lanes = Path.Combine(pd, "lanes");
                    if (Directory.Exists(lanes)) foreach (string d in SafeDirs(lanes)) ws.Add(Path.Combine(d, "worker.json"));
                    foreach (string w in ws) { string t = TryReadText(w); if (t != null) sb.Append("@@POOL " + PoolCurrent(t) + "\n"); }
                    string pace = TryReadText(Path.Combine(pd, "pace.json")), lim = TryReadText(Path.Combine(pd, "limits.json"));
                    if (pace != null) sb.Append("@@PACEJ " + Regex.Replace(pace, "\\s+", " ") + "\n");
                    if (lim != null) sb.Append("@@LIMJ " + Regex.Replace(lim, "\\s+", " ") + "\n");
                }
            }
            catch (Exception e) { Log.Write("compute pool read failed: " + e.Message); }
            return sb.ToString();
        }

        // ------------------------------------------------ a tablet, through the machine that holds its debug bridge
        static void Tablet(Machine m, Machine via)
        {
            if (via == null) { m.ProbeOk = false; m.ProbeError = "host " + m.Via + " is not in config.json"; return; }
            string ssh = Ssh;
            if (via.Alias != null && ssh == null) { m.ProbeOk = false; m.ProbeError = "ssh.exe not found"; return; }
            ApplyTablet(m, Bridge.Read(via, m, ssh));
        }

        // The tablet answers when its lines came in whole, or at least 1 value did. The reason why not is a whole phrase.
        internal static void ApplyTablet(Machine m, ProcResult r)
        {
            string outText = r != null && r.Out != null ? r.Out : "";
            string bridge = "the debug bridge on " + m.Via, refused = outText.StartsWith("FAIL ", StringComparison.Ordinal) ? outText : "", ssh = Proc.FirstLine(r != null ? r.Err : "");
            if (outText.StartsWith("OKAY\n", StringComparison.Ordinal))
            {
                Hardware h = Bridge.Parse(outText);
                if (Bridge.Ended(outText) || h.Any) { m.ProbeOk = true; m.Own = h; return; }
            }
            m.ProbeOk = false;
            m.ProbeError = refused.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 ? "not connected to " + bridge
                : refused.IndexOf("authoriz", StringComparison.OrdinalIgnoreCase) >= 0 ? "it has not approved " + bridge
                : refused.IndexOf("offline", StringComparison.OrdinalIgnoreCase) >= 0 ? bridge + " lists it as offline"
                : refused.Length > 0 ? bridge + " refused the request"
                : r != null && r.TimedOut ? "no answer in " + (Bridge.TimeoutMs / 1000) + " s"
                : outText.Length > 0 ? "its answer was cut off"
                : ssh.Length > 0 && ssh.IndexOf("stdio forwarding failed", StringComparison.Ordinal) < 0 ? "ssh to " + m.Via + " failed (" + ssh + ")"
                : bridge + " did not answer";
        }

        // ------------------------------------------------ this PC
        void Local(Machine m, bool auth, bool work)
        {
            Task tw = work ? Proc.Spawn(delegate { m.Work = LocalWork(); }) : null;
            try { LocalMain(m, auth); }
            finally { if (tw != null) { try { tw.Wait(30000); } catch { } } }
        }

        // This PC's work for the extended view, the same @@W lines the remote probes send, built here: open work-hours
        // runs (through work-hours.js status), how long each claude -p run has gone, and the Docker containers.
        static WorkInfo LocalWork()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                string js = Path.Combine(Home, ".claude\\hooks\\work-hours.js"), dir = Path.Combine(Home, ".claude\\work-hours");
                string node = Proc.Find("node.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs\\node.exe"));
                if (File.Exists(js) && node != null && Directory.Exists(dir))
                    foreach (string f in SafeFiles(dir, "*.json"))
                    {
                        bool open = false; int n = 0;
                        try { foreach (string l in File.ReadLines(f)) { if (++n > 6) break; if (OpenRun.IsMatch(l)) open = true; } } catch { }
                        if (!open) continue;
                        ProcResult r = Proc.Run(node, "\"" + js + "\" status \"" + Path.GetFileNameWithoutExtension(f).Replace("\"", "") + "\"", null, 15000);
                        string first = Proc.FirstLine(r.Out);
                        if (first.Length == 0) continue;
                        // FirstLine shortens to 140 characters; the whole line 1 is needed for the parse.
                        string[] lines = r.Out.Replace("\r", "").Split('\n');
                        sb.Append("@@WRUN " + lines[0].Trim() + "\n");
                        foreach (string l in lines) if (l.StartsWith("Next: ", StringComparison.Ordinal)) { sb.Append("@@WNEXT " + l.Trim() + "\n"); break; }
                    }
            }
            catch (Exception e) { Log.Write("work-hours check failed: " + e.Message); }
            try
            {
                using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher("SELECT CommandLine, CreationDate FROM Win32_Process WHERE Name='claude.exe'"))
                using (System.Management.ManagementObjectCollection all = q.Get())
                    foreach (System.Management.ManagementBaseObject p in all)
                        using (p)
                        {
                            string c = p["CommandLine"] as string, cd = p["CreationDate"] as string;
                            if (c == null || !HeadlessArg.IsMatch(c) || cd == null) continue;
                            DateTime started = System.Management.ManagementDateTimeConverter.ToDateTime(cd);
                            long sec = (long)Math.Max(0, (DateTime.Now - started).TotalSeconds);
                            sb.Append("@@WHEAD " + sec.ToString(CultureInfo.InvariantCulture) + "\n");
                        }
            }
            catch (Exception e) { Log.Write("claude -p scan failed: " + e.Message); }
            string docker = Proc.Find("docker.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker\\Docker\\resources\\bin\\docker.exe"));
            if (docker != null)
            {
                ProcResult r = Proc.Run(docker, "ps --format \"{{.Names}}|{{.Status}}\"", null, 15000);
                if (!r.TimedOut && r.Exit == 0) foreach (string l in r.Out.Split('\n')) if (l.Trim().Length > 0) sb.Append("@@WDOCK " + l.Trim() + "\n");
            }
            sb.Append("@@WEND\n");
            return WorkInfo.Parse(sb.ToString());
        }

        static readonly Regex OpenRun = new Regex("^  \"status\": \"(planned|running|paused|reporting|stalled)\"");

        void LocalMain(Machine m, bool auth)
        {
            int procs = 0;
            foreach (Process p in Process.GetProcessesByName("claude"))
            {
                using (p)
                {
                    string path = Native.ImagePath(p.Id);
                    if (path != null && path.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0) procs++;
                }
            }
            m.ClaudeProcs = procs;
            m.Headless = LocalHeadless();
            m.ProbeOk = true;
            ParseExtras(m, LocalExtras());
            if (!auth) return;
            int? gh = null; bool? cl = null;
            Task tg = Proc.Spawn(delegate
            {
                string exe = Gh;
                if (exe == null) { gh = -1; return; }
                ProcResult r = Proc.Run(exe, "auth status -h github.com", null, 20000);
                if (!r.TimedOut && !r.Failed) gh = r.Exit;
            });
            Task tc = Proc.Spawn(delegate
            {
                ProcResult r = Proc.Run(Claude, "auth status", null, 20000);
                Match x = Regex.Match(r.Out, "\"loggedIn\"\\s*:\\s*(true|false)");
                if (x.Success) cl = x.Groups[1].Value == "true";
            });
            Task.WaitAll(new Task[] { tg, tc }, 25000);
            if (gh.HasValue) m.GhExit = gh;
            if (cl.HasValue) m.ClaudeIn = cl;
            m.AuthAt = DateTimeOffset.Now;
        }

        // Running `claude -p` / `claude --print` processes on this PC. The desktop app's own sessions run without -p, so an
        // open but idle desktop session does not count, nor does the widget's own usage check (claude -p "/usage").
        internal static readonly Regex HeadlessArg = new Regex("\\s(-p|--print)(\\s|$)(?!\"?/usage)");
        static int? LocalHeadless()
        {
            try
            {
                int n = 0;
                using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name='claude.exe'"))
                using (System.Management.ManagementObjectCollection all = q.Get())
                    foreach (System.Management.ManagementBaseObject p in all)
                        using (p) { string c = p["CommandLine"] as string; if (c != null && HeadlessArg.IsMatch(c)) n++; }
                return n;
            }
            catch (Exception e) { Log.Write("headless scan failed: " + e.Message); return null; }
        }

        public static SessionParser ParseFile(string path)
        {
            SessionParser p = new SessionParser();
            foreach (string l in File.ReadAllLines(path, Encoding.UTF8)) p.Feed(l);
            return p;
        }

        static string[] SafeDirs(string dir) { try { return Directory.GetDirectories(dir); } catch { return new string[0]; } }
        static string[] SafeFiles(string dir, string pattern) { try { return Directory.GetFiles(dir, pattern, SearchOption.TopDirectoryOnly); } catch { return new string[0]; } }

        static double? Finite(double? v) { return v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? v : null; }

        // ------------------------------------------------ status.json (no token, no secrets: what the card shows)
        public static void Save(Snapshot s, string path)
        {
            try
            {
                List<object> ms = new List<object>();
                foreach (Machine m in s.Machines)
                {
                    object work = null;
                    if (m.Work != null)
                    {
                        Dictionary<string, object> w = new Dictionary<string, object>();
                        List<object> runs = new List<object>();
                        foreach (WorkRun r in m.Work.Runs)
                        {
                            Dictionary<string, object> rd = new Dictionary<string, object>();
                            rd["id"] = r.Id; rd["status"] = r.Status; rd["worked"] = r.Worked; rd["hours"] = r.Hours; rd["left"] = r.Left;
                            rd["tasksDone"] = r.Done; rd["tasksTotal"] = r.Total; rd["next"] = r.Next;
                            runs.Add(rd);
                        }
                        List<object> heads = new List<object>(); foreach (double h in m.Work.HeadlessMinutes) heads.Add(Math.Round(h, 1));
                        List<object> cons = new List<object>();
                        foreach (string[] c in m.Work.Containers) { if (c == null || c.Length < 2) continue; Dictionary<string, object> cd = new Dictionary<string, object>(); cd["name"] = c[0]; cd["status"] = c[1]; cons.Add(cd); }
                        w["ok"] = m.Work.Ok; w["error"] = m.Work.Error; w["workHoursRuns"] = runs; w["headlessRunMinutes"] = heads; w["containers"] = cons;
                        work = w;
                    }
                    Dictionary<string, object> o = new Dictionary<string, object>();
                    o["name"] = m.Name; o["code"] = m.Code; o["os"] = m.Os; o["level"] = m.Level; o["status"] = Rules.Word(m.Level); o["state"] = m.State; o["idleReason"] = string.IsNullOrEmpty(m.Reason) ? null : Rules.Why(m);
                    if (s.Register != null) { string dk = s.Register.KindOf(m); o["deviceKind"] = dk.Length > 0 ? (object)dk : null; }
                    o["problems"] = m.Problems;
                    o["lastSeenAt"] = m.LastSeen.HasValue ? m.LastSeen.Value.ToString("o", CultureInfo.InvariantCulture) : null;
                    o["cpuPercent"] = Finite(m.Cpu); o["memPercent"] = Finite(Rules.MemPercent(m));
                    List<object> disks = new List<object>();
                    foreach (double[] d in m.Disks)
                        if (d != null && d.Length >= 2 && d[1] > 0 && !double.IsNaN(d[0]) && !double.IsInfinity(d[0]) && !double.IsNaN(d[1]) && !double.IsInfinity(d[1]))
                            disks.Add(Math.Round(d[0] / d[1] * 100, 1));
                    o["diskPercent"] = disks; o["onAc"] = m.OnAc; o["batteryPercent"] = Finite(m.Battery);
                    o["probeOk"] = m.ProbeOk; o["probeError"] = m.ProbeError; o["claudeProcesses"] = m.ClaudeProcs; o["headlessRuns"] = m.Headless;
                    o["runningJobs"] = m.RunningJobs; o["planWarning"] = m.Day == null ? "no plan data" : m.DayWarning;   // null: unknown
                    o["ghSignedIn"] = m.GhExit.HasValue ? (object)(m.GhExit.Value == 0) : null; o["claudeSignedIn"] = m.ClaudeIn;
                    o["signInCheckedAt"] = m.AuthAt.HasValue ? m.AuthAt.Value.ToString("o", CultureInfo.InvariantCulture) : null;
                    o["dockerState"] = m.DockerState; o["containersRunning"] = m.Containers; o["dockerRunners"] = m.DockerRunners; o["dockerRunnersRunning"] = m.DockerRunnersUp;
                    o["ciRunners"] = m.CiTotal; o["ciOnline"] = m.CiOnline; o["ciBusy"] = m.CiBusy; o["ciBusyNames"] = m.CiBusyNames;
                    o["work"] = work;   // null unless the extended view is open
                    // Today's score (issue 149): only when the scores are set up; null there means no score to show.
                    if (m.Score != null) { o["scoreToday"] = m.Score.Value; o["scoreNote"] = m.Score.Note; }
                    if (m.UptimeDays != null)
                    {
                        List<object> days = new List<object>(); foreach (double? d in m.UptimeDays) days.Add(d.HasValue ? (object)Math.Round(d.Value * 100, 1) : null);
                        o["uptimePercent15d"] = m.UptimePct.HasValue ? (object)Math.Round(m.UptimePct.Value * 100, 1) : null;
                        o["uptimeDailyPercent"] = days; o["uptimeFirstDay"] = m.UptimeFirstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }
                    object cu = null;
                    if (m.Usage != null)
                    {
                        Dictionary<string, object> ud = new Dictionary<string, object>();
                        ud["sessionPercent"] = m.Usage.Session; ud["sessionResets"] = m.Usage.SessionReset;
                        ud["weeklyPercent"] = m.Usage.Week; ud["weeklyResets"] = m.Usage.WeekReset;
                        ud["readAt"] = m.Usage.ReadAt.HasValue ? m.Usage.ReadAt.Value.ToString("o", CultureInfo.InvariantCulture) : null;
                        ud["source"] = m.Usage.Source; ud["error"] = m.Usage.Error;
                        ud["account"] = m.Usage.Account; ud["organization"] = m.Usage.Org;
                        cu = ud;
                    }
                    o["claudeUsage"] = cu;   // null until the first usage check has answered
                    ms.Add(o);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["generatedAt"] = s.At.ToString("o", CultureInfo.InvariantCulture); root["seconds"] = Math.Round(s.Seconds, 1);
                root["olympusOk"] = s.OlympusOk; root["olympusError"] = s.OlympusError; root["runnerListOk"] = s.CiOk; root["configError"] = s.ConfigError; root["noNetwork"] = Rules.HasNoNetwork(s);
                root["machines"] = ms;
                Log.WriteAtomic(path, J.Write(root));
            }
            catch (Exception e) { Log.Write("status.json not written: " + e.Message); }
        }
    }

    // ------------------------------------------------------------------ colours
    internal static class Palette
    {
        // The Solarity widget family's colours (DESIGN.md): working #34D399, idle #FBBF24, offline #F87171; never pink or
        // magenta.
        public static Color Dot(string level)
        {
            if (level == "green") return Color.FromArgb(52, 211, 153);
            if (level == "yellow") return Color.FromArgb(251, 191, 36);
            return Color.FromArgb(248, 113, 113);
        }
        // The same colours as text, darker on the light theme so they stay readable (4.5:1 or more on the tiles).
        public static Color Ink(string level, bool dark)
        {
            if (level == "link") return Link(dark);
            if (level == "muted") return Muted(dark);
            if (dark) return level == "red" ? Color.FromArgb(255, 148, 148) : Dot(level);
            if (level == "green") return Color.FromArgb(4, 120, 87);
            if (level == "yellow") return Color.FromArgb(146, 64, 14);
            return Color.FromArgb(185, 28, 28);
        }
        // The extended view's state words, and its marks, bars and outlines: there the red above reads salmon on the dark
        // theme and the amber brown on the light one, and the light theme's marks need the deeper red.
        public static Color DayInk(string level, bool dark) { return level == "red" && dark ? Dot(level) : level == "yellow" && !dark ? Color.FromArgb(194, 65, 12) : Ink(level, dark); }
        public static Color DayMark(string level, bool dark) { return level == "red" && !dark ? Ink(level, dark) : Dot(level); }
        public static Color Link(bool dark) { return dark ? Color.FromArgb(147, 197, 253) : Color.FromArgb(29, 78, 216); }
        // Per-metric accents for the hardware bars: CPU blue, RAM teal, disks indigo (the family's accent set).
        public static Color Metric(string label, bool dark)
        {
            if (label == "CPU" || label == "Battery") return dark ? Color.FromArgb(96, 165, 250) : Color.FromArgb(37, 99, 235);
            if (label == "RAM") return dark ? Color.FromArgb(45, 212, 191) : Color.FromArgb(13, 148, 136);
            return dark ? Color.FromArgb(129, 140, 248) : Color.FromArgb(79, 70, 229);
        }
        public static Color Edge(bool dark) { return dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0); }
        public static Color Text(bool dark) { return dark ? Color.FromArgb(248, 250, 252) : Color.FromArgb(17, 24, 39); }
        public static Color Muted(bool dark) { return dark ? Color.FromArgb(180, 186, 208) : Color.FromArgb(91, 100, 120); }
        // The alpha of a state tint that text sits on (chips, panels, problem bands): low enough for 4.5:1 text.
        public static int TextTint(bool dark) { return dark ? 24 : 30; }
        // Text on a solid green or amber chip (the score chips): slate 900, over 9:1 on both.
        public static readonly Color ChipInk = Color.FromArgb(15, 23, 42);
        // The pill's "–" score chip (no score yet, issue 162): a soft grey fill in a full-strength grey outline with the
        // dash in the text colour, so it reads on an offline cell's slate wash (at least 3:1 for the outline, 4.5:1 ink).
        public static Color NoScoreFill(bool dark) { return Alpha(Muted(dark), dark ? 64 : 56); }
        public static Color NoScoreEdge(bool dark) { return Muted(dark); }
        // The pill's gradient ends, under each cell's state wash.
        public static Color PillTop(bool dark) { return dark ? Color.FromArgb(255, 50, 50, 56) : Color.FromArgb(255, 255, 255, 255); }
        public static Color PillBottom(bool dark) { return dark ? Color.FromArgb(255, 30, 30, 35) : Color.FromArgb(255, 238, 241, 246); }
        // A chip's colour: the state's, the link blue, or neutral grey.
        public static Color ChipColor(string level, bool dark) { return level == "green" || level == "yellow" || level == "red" ? Dot(level) : level == "link" ? Link(dark) : Muted(dark); }
        // Surfaces: the card (a solid colour for the windows, a top-to-bottom gradient for the hover card), a machine tile
        // on it, hairlines between pill cells and the track under a meter.
        public static Color Card(bool dark) { return dark ? Color.FromArgb(255, 33, 33, 53) : Color.FromArgb(255, 246, 248, 252); }
        public static Color CardTop(bool dark) { return dark ? Color.FromArgb(255, 42, 42, 64) : Color.FromArgb(255, 255, 255, 255); }
        public static Color CardBottom(bool dark) { return dark ? Color.FromArgb(255, 24, 24, 42) : Color.FromArgb(255, 238, 241, 248); }
        public static Color Tile(bool dark) { return dark ? Color.FromArgb(255, 48, 48, 74) : Color.FromArgb(255, 255, 255, 255); }
        public static Color TileEdge(bool dark) { return dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(34, 15, 23, 42); }
        // The hover card's machine tile is a raised surface: a top-to-bottom gradient from TileTop to TileBottom, a soft
        // shadow under it and a state wash across its head (Wash alpha), so it reads as a card on the card.
        public static Color TileTop(bool dark) { return dark ? Color.FromArgb(255, 50, 50, 78) : Color.FromArgb(255, 255, 255, 255); }
        public static Color TileBottom(bool dark) { return dark ? Color.FromArgb(255, 42, 42, 66) : Color.FromArgb(255, 248, 250, 253); }
        public static Color Shadow(bool dark) { return dark ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(34, 15, 23, 42); }
        // The state wash across a tile's head: offline the faintest, so a red wash never turns the tile rose.
        public static int Wash(string level, bool dark) { return level == "green" ? (dark ? 20 : 30) : level == "yellow" ? (dark ? 18 : 28) : (dark ? 12 : 18); }
        // The tint of a limits panel at its strongest (left) end.
        public static int PanelTint(bool dark) { return dark ? 30 : 40; }
        // The header's wash of the card's accent colour.
        public static int HeaderWash(bool dark) { return dark ? 26 : 22; }
        // Red never fills a surface: tinted red reads pink or rose, so red states get a neutral slate surface and keep red only on rails, marks, bars and text.
        public static Color Surface(string level, bool dark) { return level == "red" || level == "muted" ? Color.FromArgb(100, 116, 139) : Dot(level); }
        // Every colour the card is drawn with, for the "never pink or magenta" check.
        public static List<Color> All(bool dark)
        {
            List<Color> l = new List<Color>();
            foreach (string lv in new string[] { "green", "yellow", "red" }) { l.Add(Dot(lv)); l.Add(Ink(lv, dark)); l.Add(DayInk(lv, dark)); l.Add(DayMark(lv, dark)); }
            foreach (string mt in new string[] { "CPU", "RAM", "Disk" }) l.Add(Metric(mt, dark));
            l.Add(Link(dark)); l.Add(Text(dark)); l.Add(Muted(dark)); l.Add(Card(dark)); l.Add(CardTop(dark)); l.Add(CardBottom(dark));
            l.Add(Tile(dark)); l.Add(TileTop(dark)); l.Add(TileBottom(dark));
            return l;
        }
        // Pink, magenta, fuchsia and rose: a saturated hue from 285 to 352 degrees (red #F87171 is 0, indigo #818CF8 235).
        public static bool PinkOrMagenta(Color c)
        {
            float h = c.GetHue(), s = c.GetSaturation(), b = c.GetBrightness();
            return s >= 0.25f && b > 0.15f && b < 0.95f && h >= 285f && h <= 352f;
        }
        // How many pixels of a drawn image sit inside a pink-tinted surface: a pinkish pixel (even a faint, greyish pink)
        // whose row and column are pinkish for 6 px on each side. Rails, bars, marks and text are thinner than that, so
        // only a filled surface counts. The drawn-pixel check behind "red never fills a surface": it also catches a
        // painter that tints a panel with Dot() instead of Surface().
        public static int PinkSurfacePixels(Bitmap bmp)
        {
            const int R = 6;
            int w = bmp.Width, h = bmp.Height;
            System.Drawing.Imaging.BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            int[] px = new int[w * h];
            try
            {
                for (int y = 0; y < h; y++)
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * w, w);
            }
            finally { bmp.UnlockBits(d); }
            bool[] pink = new bool[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                Color c = Color.FromArgb(px[i]);
                float hu = c.GetHue(), s = c.GetSaturation(), b = c.GetBrightness();
                pink[i] = c.A == 255 && s >= 0.10f && b > 0.10f && b < 0.97f && hu >= 285f && hu <= 352f;
            }
            int n = 0;
            for (int y = R; y < h - R; y++)
                for (int x = R; x < w - R; x++)
                {
                    bool all = true;
                    for (int k = -R; k <= R && all; k++) all = pink[y * w + x + k] && pink[(y + k) * w + x];
                    if (all) n++;
                }
            return n;
        }

        // WCAG contrast between a text colour (alpha composited over bg) and an opaque background.
        public static double Contrast(Color fg, Color bg)
        {
            Color f = Over(fg, bg);
            double a = Lum(f), b = Lum(bg);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }
        public static Color Over(Color fg, Color bg)
        {
            double a = fg.A / 255.0;
            return Color.FromArgb(255, (int)Math.Round(fg.R * a + bg.R * (1 - a)), (int)Math.Round(fg.G * a + bg.G * (1 - a)), (int)Math.Round(fg.B * a + bg.B * (1 - a)));
        }
        static double Lum(Color c)
        {
            double[] ch = { c.R / 255.0, c.G / 255.0, c.B / 255.0 };
            for (int i = 0; i < 3; i++) ch[i] = ch[i] <= 0.03928 ? ch[i] / 12.92 : Math.Pow((ch[i] + 0.055) / 1.055, 2.4);
            return 0.2126 * ch[0] + 0.7152 * ch[1] + 0.0722 * ch[2];
        }
        public static Color Sep(bool dark) { return dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0); }
        public static Color Track(bool dark) { return dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0); }
        public static Color Alpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }
        // How strongly a state tints its cell, badge, chip or callout: working strongest, offline as an outline.
        public static int Tint(string level, bool dark) { return level == "green" ? (dark ? 54 : 40) : level == "yellow" ? (dark ? 40 : 34) : (dark ? 30 : 24); }
    }

    // ------------------------------------------------------------------ a borderless per-pixel-alpha window
    internal class Layered : Form
    {
        public Rectangle Placed { get; set; }
        public Layered()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            IntPtr h = Handle;   // create the window now, so Present works before it is shown
        }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        // UpdateLayeredWindow alone sizes and places the window; without this WinForms later puts back its default
        // 300 x 300 bounds, an invisible box that overhangs the neighbouring taskbar pills.
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified) { }
        public bool Shown2 { get { return Native.IsWindowVisible(Handle); } }
        public void ShowQuiet()
        {
            Native.ShowWindow(Handle, 4);   // SW_SHOWNOACTIVATE
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
        public void HideQuiet() { Native.ShowWindow(Handle, 0); }
        public void Present(Bitmap b, int x, int y)
        {
            IntPtr screen = IntPtr.Zero, mem = IntPtr.Zero, hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                screen = Native.GetDC(IntPtr.Zero);
                mem = Native.CreateCompatibleDC(screen);
                hb = b.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(mem, hb);
                Native.SIZE size = new Native.SIZE(b.Width, b.Height);
                Native.POINT src = new Native.POINT(0, 0), dst = new Native.POINT(x, y);
                Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION(); bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref bf, 2);
                Placed = new Rectangle(x, y, b.Width, b.Height);
            }
            finally
            {
                if (mem != IntPtr.Zero && old != IntPtr.Zero) Native.SelectObject(mem, old);
                if (hb != IntPtr.Zero) Native.DeleteObject(hb);
                if (mem != IntPtr.Zero) Native.DeleteDC(mem);
                if (screen != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    // ------------------------------------------------------------------ the right-click menu's colours
    // Follows the Windows theme like the card (the HW Widget pill's menu does the same in dark mode).
    internal sealed class MenuColors : ProfessionalColorTable
    {
        readonly Color bg, hi, line;
        public MenuColors(bool dark)
        {
            bg = dark ? Color.FromArgb(255, 37, 37, 42) : Color.FromArgb(255, 252, 252, 253);
            hi = dark ? Color.FromArgb(255, 58, 58, 66) : Color.FromArgb(255, 232, 235, 241);
            line = dark ? Color.FromArgb(255, 62, 62, 70) : Color.FromArgb(255, 218, 221, 228);
        }
        public override Color ToolStripDropDownBackground { get { return bg; } }
        public override Color ImageMarginGradientBegin { get { return bg; } }
        public override Color ImageMarginGradientMiddle { get { return bg; } }
        public override Color ImageMarginGradientEnd { get { return bg; } }
        public override Color MenuBorder { get { return line; } }
        public override Color MenuItemBorder { get { return hi; } }
        public override Color MenuItemSelected { get { return hi; } }
        public override Color MenuItemSelectedGradientBegin { get { return hi; } }
        public override Color MenuItemSelectedGradientEnd { get { return hi; } }
        public override Color MenuItemPressedGradientBegin { get { return hi; } }
        public override Color MenuItemPressedGradientEnd { get { return hi; } }
        public override Color SeparatorDark { get { return line; } }
        public override Color SeparatorLight { get { return line; } }
    }

    internal sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        readonly bool dark;
        public MenuRenderer(bool dark) : base(new MenuColors(dark)) { this.dark = dark; RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Palette.Text(dark) : Color.FromArgb(255, 128, 128, 136); base.OnRenderItemText(e); }
        // A plain check mark in the text colour (the default one is drawn for the system's menu colours).
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Palette.Text(dark), Math.Max(1.5f, r.Height / 9f)))
            {
                p.LineJoin = LineJoin.Round; p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                e.Graphics.DrawLines(p, new PointF[] { new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f), new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f), new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.30f) });
            }
        }
        // A rounded highlight inset from the menu's edge, like Windows 11's own menus.
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            Rectangle r = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Painter.RoundPath(r, 4))
            using (SolidBrush b = new SolidBrush(dark ? Color.FromArgb(255, 58, 58, 66) : Color.FromArgb(255, 232, 235, 241))) e.Graphics.FillPath(b, p);
        }
    }

    // ------------------------------------------------------------------ drawing
    internal sealed class Row
    {
        // Kind: title, strip, gap, tstart, head, meter, text, sess, step, warn, tend, alert, foot
        public string Kind, Left, Right, Sub, Level;
        public bool Muted;
        public Machine M;
        public int Done, Total;
        public double?[] Days;   // an uptime row's days
        // The hover card's grid rows: "bars" (hardware gauges), "kv" (label, value, level), "lims" (the 5-hour and weekly
        // limits) and "totals" (the header's chips); each cell is { label, value, level } ("lims": + reset, used percent).
        public List<string[]> Cells = new List<string[]>();
        public List<double?> Pcts = new List<double?>();   // "bars": each gauge's percent (null: not read)
        // Icon: a glyph drawn before a text row's words (Painter.Ic*); Hero and HeroLevel: the hover card title's verdict
        // line ("Hyperion and Krios offline"), drawn beside the title. Neither is part of the row's text.
        public string Icon = "", Hero = "", HeroLevel = "";
        public string RightLevel = "";   // a "sess" row's right text in a state colour (a score part's lost points)
        // Wrap: the most lines a text, "sess" or "warn" row's words may take in a tile before they end in "…" (0 or 1: one
        // line). Problems take 2; a score part's reason, the containers line and an offline tile's line set their own.
        public int Wrap;
        // Parts: the words of a line that is only ever cut between parts (Painter.FitParts); Keep: how many stay; Shorten: the
        // part that ends in "…" instead (a task, an offline tile's reason; -1: none); Tail: that part's end, which stays (" +1").
        public List<string> Parts; public int Keep, Shorten = -1; public string Tail = "";
        // What the row's sign stands for, 1 text each: the parts its tile leaves out (Painter.Sign), the jobs behind "+1" and "+3 more".
        public List<string> More = new List<string>();
        // A head row's score; what Painter.Settle finds room for there: the heartbeat's words (2: in their chip, 1: without it) and
        // the reason. What it moves out stands whole in the line below: Own, the line's parts without it, and Moved, those it added.
        public string Score = ""; public int Beat, Fixed; public bool Why; public List<string> Own, Moved;
        public bool Numbers;   // a short working tile's limit and task as text
        public Row(string kind, string left, string right) { Kind = kind; Left = left ?? ""; Right = right ?? ""; Sub = ""; Level = ""; Wrap = kind == "warn" ? 2 : 0; }
    }

    internal static class Painter
    {
        // A task list's step row: its step, or what an empty step means (never a bare arrow).
        internal static string StepLabel(string step, int done, int total)
        {
            if (!string.IsNullOrEmpty(step) && step.Trim().Length > 0) return step;
            return total > 0 && done >= total ? "all steps done" : "next step not named yet";
        }

        internal static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            rad = Math.Max(0.1f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2)); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static GraphicsPath RoundPath(Rectangle r, float rad) { return Round(new RectangleF(r.X, r.Y, r.Width, r.Height), rad); }

        internal static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        static int R(float v) { return (int)Math.Round(v); }

        // What a row is drawn with: the surface, its edges and the shared fonts, brushes and formats.
        // Fonts per DESIGN.md: title 15 pt, machine names 12 pt, everything else 11 pt (14.7 px) or more, never smaller
        // (in pixels at 96 DPI × scale). Numbers that line up (limit percentages) use Segoe UI Bold: its digits are
        // tabular, Segoe UI Semibold's are not.
        public const float TitlePx = 20f, NamePx = 16f, TextPx = 14.7f;
        public static float[] FontPx() { return new float[] { TitlePx, NamePx, TextPx }; }

        // 1 part of a machine's drawn head or line: its place, its whole text, the row it stands in and whether it was cut
        // short or left out (Rect empty) there; Kind "sign": a drawn "…" or "+3 more", "more": what it stands for. The tests read them, and the tooltips.
        internal sealed class Part { public Machine M; public string Kind = "", Text = ""; public RectangleF Rect, Row; public bool Cut; }

        // The tooltip at p: the whole texts of what its row cuts or leaves out, 1 per line; "" = none.
        internal static string TipAt(List<Part> parts, PointF p)
        {
            return string.Join("\n", parts.FindAll(x => x.Cut && x.Row.Contains(p)).ConvertAll(x => x.Text).ToArray());
        }

        internal static void ShowTip(ToolTip tip, Control on, string text) { if (tip.GetToolTip(on) != text) tip.SetToolTip(on, text); }

        sealed class Ctx : IDisposable
        {
            public Graphics g; public Snapshot s; public bool dark; public float scale;
            public float w, pad, cx, ind, right, badge;   // w: the surface's width; cx: badge left; ind: text left; right: text right
            public Font tf, nf, chf, f, sf, usf, numf;
            public SolidBrush tb, mb; public StringFormat one, far, mid;
            public Color text, muted;
            public Rectangle button = Rectangle.Empty;
            public List<string> cuts = new List<string>();
            public List<Part> parts = new List<Part>(); public RectangleF row; public Machine m;   // row: the whole row being drawn; m: its tile's machine
            public void Note(Machine m, string kind, string text, RectangleF at, bool cut) { parts.Add(new Part { M = m, Kind = kind, Text = text, Rect = at, Row = row, Cut = cut }); }
            public Ctx(Graphics g, Snapshot s, bool dark, float scale)
            {
                this.g = g; this.s = s; this.dark = dark; this.scale = scale;
                tf = new Font("Segoe UI Semibold", TitlePx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                nf = new Font("Segoe UI Semibold", NamePx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                chf = new Font("Segoe UI Semibold", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                f = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                sf = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                usf = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                numf = new Font("Segoe UI", TextPx * scale, FontStyle.Bold, GraphicsUnit.Pixel);
                text = Palette.Text(dark); muted = Palette.Muted(dark);
                tb = new SolidBrush(text); mb = new SolidBrush(muted);
                one = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
                far = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                mid = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            }
            public void Dispose()
            {
                foreach (IDisposable d in new IDisposable[] { tf, nf, chf, f, sf, usf, numf, tb, mb, one, far, mid }) d.Dispose();
            }
        }

        // ------------------------------------------------ section icons (Segoe Fluent Icons on Windows 11, Segoe MDL2
        // Assets on Windows 10; the same code points). With neither font a small dot stands in, so nothing breaks.
        public const string IcDocker = "", IcRunner = "", IcJobs = "", IcClock = "", IcWarn = "", IcOk = "", IcChevron = "";
        static string iconFamily;
        public static string IconFamily
        {
            get
            {
                if (iconFamily != null) return iconFamily;
                string found = "";
                foreach (string n in new string[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                {
                    try { using (Font t = new Font(n, 10f, FontStyle.Regular, GraphicsUnit.Pixel)) if (t.Name == n) { found = n; break; } }
                    catch (Exception) { }
                }
                iconFamily = found;
                return found;
            }
        }
        // An icon centred in r, size px tall.
        internal static void Icon(Graphics g, string glyph, Color c, RectangleF r, float size)
        {
            if (IconFamily.Length == 0) { float d = size * 0.4f; Fill(g, c, new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d), d / 2); return; }
            using (Font f = new Font(IconFamily, size, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat mid = new StringFormat(StringFormat.GenericTypographic))
            {
                mid.Alignment = StringAlignment.Center; mid.LineAlignment = StringAlignment.Center; mid.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(glyph, f, b, new RectangleF(r.X, r.Y + 0.5f, r.Width, r.Height), mid);
            }
        }

        // A bar's fill: one hue, lighter at the start and full at the end, so a long bar reads as rising.
        internal static void GradientBar(Graphics g, Color c, RectangleF r, float rad)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Color start = Color.FromArgb(c.A, Math.Min(255, c.R + (255 - c.R) / 3), Math.Min(255, c.G + (255 - c.G) / 3), Math.Min(255, c.B + (255 - c.B) / 3));
            using (GraphicsPath p = Round(r, rad))
            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Palette.Alpha(start, c.A * 3 / 4), c, LinearGradientMode.Horizontal))
                g.FillPath(br, p);
        }

        // Shown on the card and in the extended view's title when this PC has no network in the current round.
        public const string NoNetworkAlert = "This PC has no network: other machines are not recorded as offline and alerts are held";

        // The hover card's verdict line: which machines are offline and which need a look; all reachable when none.
        // Returns { text, level }.
        public static string[] Verdict(Snapshot s)
        {
            if (Rules.HasNoNetwork(s)) return new string[] { "This PC has no network", "yellow" };
            List<string> off = new List<string>(), wait = new List<string>(), look = new List<string>();
            foreach (Machine m in s.Machines)
            {
                if (m.Unseen) wait.Add(m.Name);
                else if (m.Level == "red") off.Add(m.Name);
                else if (m.Problems.Count > 0) look.Add(m.Name);
            }
            Func<List<string>, string> names = delegate(List<string> l)
            {
                if (l.Count == 1) return l[0];
                return string.Join(", ", l.GetRange(0, l.Count - 1).ToArray()) + " and " + l[l.Count - 1];
            };
            List<string> parts = new List<string>();
            if (off.Count > 0) parts.Add(names(off) + " offline");
            if (wait.Count > 0) parts.Add((wait.Count == s.Machines.Count && wait.Count > 1 ? "All " + wait.Count.ToString(CultureInfo.InvariantCulture) + " machines" : names(wait)) + " not checked yet");
            if (look.Count > 0) parts.Add(names(look) + (look.Count == 1 ? " needs a look" : " need a look"));
            if (parts.Count == 0) return new string[] { s.Machines.Count == 1 ? "The machine is reachable" : "All " + s.Machines.Count.ToString(CultureInfo.InvariantCulture) + " machines reachable", "green" };
            return new string[] { string.Join(" · ", parts.ToArray()), off.Count > 0 ? "red" : look.Count > 0 ? "yellow" : "muted" };
        }

        // ------------------------------------------------ the hover card's size rule (DESIGN.md)
        // The whole work area of the pill's monitor, wide and tall, whatever the content (the taskbar and the pill stay
        // visible for the click that closes it); drawn CardZoom times the DPI scale, so the full-screen card's text, rows
        // and spacing read easily; 2 columns of machine tiles from TwoColumnW DIP, 3 above ThreeColumnW DIP (zoomed DIP).
        public const float CardZoom = 1.1f, TwoColumnW = 760, ThreeColumnW = 1600;

        // The card's width in pixels on a monitor monitorPx pixels wide whose work area is workPx wide, at scale sc.
        public static int CardWidth(int monitorPx, int workPx, float sc) { return CardSide(monitorPx, workPx, sc); }

        // The card's height in pixels on a monitor monitorPx pixels tall whose work area is workPx tall, at scale sc.
        public static int CardHeight(int monitorPx, int workPx, float sc) { return CardSide(monitorPx, workPx, sc); }

        static int CardSide(int monitorPx, int workPx, float sc)
        {
            return Math.Max(1, workPx);   // monitorPx and sc no longer change it; they stay for the callers
        }

        public static int Columns(int cardPx, float sc)
        {
            float dip = cardPx / sc;
            return dip > ThreeColumnW ? 3 : dip >= TwoColumnW ? 2 : 1;
        }

        internal static void Fill(Graphics g, Color c, RectangleF r, float rad) { using (GraphicsPath p = Round(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p); }
        internal static void Outline(Graphics g, Color c, RectangleF r, float rad, float width) { using (GraphicsPath p = Round(r, rad)) using (Pen pen = new Pen(c, width)) g.DrawPath(pen, p); }

        // The one state mark, as a bar (pill) or a dot (card): working is solid with a soft glow, idle is solid, offline
        // is a hollow outline, so the shape tells the state apart even where the colour is hard to see.
        internal static void Mark(Graphics g, string level, RectangleF r, float scale)
        {
            Color c = Palette.Dot(level); float rad = Math.Min(r.Width, r.Height) / 2;
            if (level == "green")
            {
                float gw = Math.Max(1.5f, r.Height * 0.8f);
                Fill(g, Palette.Alpha(c, 50), RectangleF.Inflate(r, gw, gw), rad + gw);
                Fill(g, Palette.Alpha(c, 70), RectangleF.Inflate(r, gw / 2, gw / 2), rad + gw / 2);
                Fill(g, c, r, rad);
            }
            else if (level == "yellow") Fill(g, c, r, rad);
            else { float pw = Math.Max(1.2f, 1.25f * scale); Outline(g, c, RectangleF.Inflate(r, -pw / 2, -pw / 2), rad - pw / 2, pw); }
        }

        static void Dot(Graphics g, string level, float cx, float cy, float d, float scale) { Mark(g, level, new RectangleF(cx - d / 2, cy - d / 2, d, d), scale); }

        // A capsule the size of the System Stats (HW) widget's pill (system-stats-widget windows/src/Render.cs): 34 DIP
        // tall, 8 DIP side padding, its 3 rows and fonts. Each cell is 1 machine: its full name in HW's caps label style
        // (8.6 px bold) over today's score in HW's value style (13 px bold, the score's colour; "–" when there is none)
        // over its state bar (2.6 DIP, inset 8 DIP, at y 27). With the scores off, the name takes the value row instead.
        // A cell is as wide as its name or score needs (6 DIP each side), so it never stretches; hairlines between cells.
        // The pill's layout, shared by Pill() (drawing) and PillCellEnds() (which machine the pointer is on).
        internal sealed class PillLayout
        {
            public float Pad; public int W, H;
            public bool Scored;   // the value row shows each machine's score for today (issue 149)
            public float[] X, Cell, NameWidth, NameX, DotX, Ends;   // X: each cell's left edge; DotX: its state bar's (or dot's) left edge; Ends: its right edge
        }

        // HW's geometry and type, in DIP.
        public const float PillH = 34, PillPad = 8, PillLabelPx = 8.6f, PillValuePx = 13f, PillBarH = 2.6f, PillBarY = 27f, PillBarInset = 8f, PillTextGap = 6f, PillMinCell = 30f;

        // HW's font: Segoe UI Variable Display when installed, else Segoe UI, bold.
        static string pillFontName;
        internal static string PillFontName
        {
            get
            {
                if (pillFontName != null) return pillFontName;
                string n = "Segoe UI";
                try { using (InstalledFontCollection fc = new InstalledFontCollection()) foreach (FontFamily ff in fc.Families) if (ff.Name == "Segoe UI Variable Display") { n = ff.Name; break; } }
                catch { }
                return pillFontName = n;
            }
        }
        static Font PillFont(float px, float scale) { return new Font(PillFontName, px * scale, FontStyle.Bold, GraphicsUnit.Pixel); }

        // The text a cell shows: the name in caps on the label row, or as written when it fills the value row (no scores).
        static string PillName(Machine m, bool scored) { return scored ? m.Name.ToUpperInvariant() : m.Name; }
        static string PillValue(Machine m) { return m.Score == null ? "" : Scores.Text(m.Score.Value); }

        public static PillLayout LayOut(List<Machine> ms, float scale) { return LayOut(ms, scale, false); }

        // compact (the menu's Compact pill, as in the AI usage widgets): no names, each cell only its state dot, so the
        // pill is much narrower. The cell order, tint and hover per machine stay the same.
        public const float CompactCell = 16, CompactDot = 9;
        public static PillLayout LayOut(List<Machine> ms, float scale, bool compact)
        {
            PillLayout l = new PillLayout(); int n = ms.Count;
            l.X = new float[n]; l.Cell = new float[n]; l.NameWidth = new float[n]; l.NameX = new float[n]; l.DotX = new float[n]; l.Ends = new float[n];
            l.Scored = !compact && ms.Exists(delegate(Machine m) { return m.Score != null; });
            float[] need = new float[n];
            if (!compact)
                using (Font lf = PillFont(l.Scored ? PillLabelPx : PillValuePx, scale)) using (Font vf = PillFont(PillValuePx, scale))
                using (Bitmap probe = new Bitmap(1, 1)) using (Graphics pg = Graphics.FromImage(probe))
                {
                    Setup(pg);
                    for (int i = 0; i < n; i++)
                    {
                        l.NameWidth[i] = pg.MeasureString(PillName(ms[i], l.Scored), lf, PointF.Empty, StringFormat.GenericTypographic).Width;
                        float vw = l.Scored ? pg.MeasureString(PillValue(ms[i]).Length > 0 ? PillValue(ms[i]) : "–", vf, PointF.Empty, StringFormat.GenericTypographic).Width : 0;
                        need[i] = Math.Max(PillMinCell * scale, Math.Max(l.NameWidth[i], vw) + 2 * PillTextGap * scale);
                    }
                }
            l.Pad = PillPad * scale;
            l.H = (int)Math.Ceiling(PillH * scale);
            float x = l.Pad;
            for (int i = 0; i < n; i++)
            {
                float cell = compact ? CompactCell * scale : need[i];
                l.X[i] = x; l.Cell[i] = cell;
                if (compact) { l.NameX[i] = x + cell / 2; l.DotX[i] = x + (cell - CompactDot * scale) / 2; }
                else { l.NameX[i] = x + (cell - l.NameWidth[i]) / 2; l.DotX[i] = x + PillBarInset * scale; }
                x += cell;
                l.Ends[i] = x;
            }
            l.W = (int)Math.Ceiling(x + l.Pad);
            if (n > 0) l.Ends[n - 1] = float.MaxValue;
            return l;
        }

        // A left click on a pill: true when the card is open afterwards. It opens a closed card, moves an open card to
        // another pill, and closes the card when it is already open on this pill. Hover never opens it (owner, 2026-12-06).
        public static bool ClickOpensCard(bool cardShown, bool samePill) { return !cardShown || !samePill; }

        public static Bitmap Pill(List<Machine> ms, bool dark, float scale, bool hover) { return Pill(ms, dark, scale, hover, false); }

        public static Bitmap Pill(List<Machine> ms, bool dark, float scale, bool hover, bool compact)
        {
            PillLayout lay = LayOut(ms, scale, compact);
            int h = lay.H, w = lay.W;
            Bitmap b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Font lf = PillFont(PillLabelPx, scale)) using (Font vf = PillFont(PillValuePx, scale))
            using (StringFormat mid = new StringFormat(StringFormat.GenericTypographic))
            using (Graphics g = Graphics.FromImage(b))
            {
                mid.Alignment = StringAlignment.Center; mid.LineAlignment = StringAlignment.Center;
                mid.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                Setup(g); g.TextRenderingHint = TextRenderingHint.AntiAlias; g.Clear(Color.Transparent);
                RectangleF r = new RectangleF(0.75f, 0.75f, w - 1.5f, h - 1.5f);
                using (GraphicsPath p = Round(r, r.Height / 2))
                {
                    Color top = Palette.PillTop(dark), bottom = Palette.PillBottom(dark);
                    using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(0, 0, w, h + 1), top, bottom, LinearGradientMode.Vertical)) g.FillPath(br, p);
                    if (hover) using (SolidBrush hb = new SolidBrush(dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(14, 15, 23, 42))) g.FillPath(hb, p);
                    g.SetClip(p);
                    for (int i = 0; i < ms.Count; i++)
                    {
                        // Each cell's wash uses the state's surface: slate for offline, since red never fills a surface.
                        Color c = Palette.Surface(ms[i].Level, dark);
                        float cx = i == 0 ? 0 : lay.X[i], cr = i == ms.Count - 1 ? w : lay.X[i] + lay.Cell[i];
                        RectangleF cellR = new RectangleF(cx, 0, cr - cx, h);
                        using (LinearGradientBrush tb = new LinearGradientBrush(new RectangleF(cellR.X, -1, cellR.Width, h + 2), Palette.Alpha(c, 0), Palette.Alpha(c, Palette.Tint(ms[i].Level, dark)), LinearGradientMode.Vertical))
                            g.FillRectangle(tb, cellR);
                    }
                    g.ResetClip();
                    using (Pen hl = new Pen(dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(200, 255, 255, 255), 1f))
                        g.DrawLine(hl, r.X + r.Height / 2, r.Y + 1.2f, r.Right - r.Height / 2, r.Y + 1.2f);
                    Color edge = hover ? (dark ? Color.FromArgb(140, 255, 255, 255) : Color.FromArgb(95, 0, 0, 0)) : Palette.Edge(dark);
                    using (Pen pen = new Pen(edge, 1f)) g.DrawPath(pen, p);
                }
                using (Pen sep = new Pen(Palette.Sep(dark), 1f))
                using (SolidBrush tb = new SolidBrush(Palette.Text(dark))) using (SolidBrush mb = new SolidBrush(Palette.Alpha(Palette.Muted(dark), 210)))
                using (SolidBrush pb = new SolidBrush(Palette.DayInk("yellow", dark)))
                    for (int i = 0; i < ms.Count; i++)
                    {
                        float x = lay.X[i], cell = lay.Cell[i];
                        if (i > 0) g.DrawLine(sep, x, 9.5f * scale, x, h - 9.5f * scale);
                        if (compact)
                        {
                            float d = CompactDot * scale;
                            Mark(g, ms[i].Level, new RectangleF(lay.DotX[i], (h - d) / 2f, d, d), scale);
                            if (HasProblem(ms[i])) g.FillEllipse(pb, ProblemDotRect(lay, i, scale, true));
                            continue;
                        }
                        bool off = ms[i].Level == "red";
                        if (lay.Scored)
                        {
                            // HW's rows: the label box at y 3.7 (9.4 tall), the value box at y 11.6 (15 tall).
                            g.DrawString(PillName(ms[i], true), lf, off ? mb : tb, new RectangleF(x - 2 * scale, 3.7f * scale, cell + 4 * scale, 9.4f * scale), mid);
                            DayScore sc = ms[i].Score;
                            bool none = sc == null || !sc.Value.HasValue;
                            using (SolidBrush vb = new SolidBrush(none ? Palette.Alpha(Palette.Muted(dark), 150) : Palette.Ink(Scores.Level(sc.Value), dark)))
                                g.DrawString(none ? "–" : Scores.Text(sc.Value), vf, vb, new RectangleF(x - 2 * scale, (none ? 12.6f : 11.6f) * scale, cell + 4 * scale, 15f * scale), mid);
                        }
                        else g.DrawString(PillName(ms[i], false), vf, off ? mb : tb, new RectangleF(x - 2 * scale, 4f * scale, cell + 4 * scale, 21f * scale), mid);
                        if (HasProblem(ms[i])) g.FillEllipse(pb, ProblemDotRect(lay, i, scale, false));
                        PillMark(g, ms[i].Level, new RectangleF(lay.DotX[i], PillBarY * scale, cell - 2 * PillBarInset * scale, PillBarH * scale), scale);
                    }
            }
            return b;
        }

        // Reachable machines with a problem (full disk, full memory, low battery, signed-out tool) get an amber dot on
        // the pill without changing their state colour; offline machines already show a red dashed bar and dimmed name.
        internal static bool HasProblem(Machine m) { return m != null && m.Level != "red" && m.Problems != null && m.Problems.Count > 0; }

        // Top-right of the cell, inside the 6 DIP text padding on full pills and above-right of the state dot on compact pills.
        internal static RectangleF ProblemDotRect(PillLayout lay, int i, float scale, bool compact)
        {
            float d = (compact ? 3.8f : 4f) * scale;
            return compact
                ? new RectangleF(lay.X[i] + lay.Cell[i] - 4.4f * scale, 5.5f * scale, d, d)
                : new RectangleF(lay.X[i] + lay.Cell[i] - 1.2f * scale - d, 4.5f * scale, d, d);
        }

        // The state bar at HW's 2.6 DIP: working glows, idle is solid, offline is dashed (a hollow outline does not show
        // at this height), so the shape still tells the state apart where the colour is hard to see.
        static void PillMark(Graphics g, string level, RectangleF r, float scale)
        {
            if (level != "red") { Mark(g, level, r, scale); return; }
            Color c = Palette.Dot("red"); float dash = 3.5f * scale, gap = 2.5f * scale;
            for (float x = r.X; x < r.Right - 0.5f; x += dash + gap) Fill(g, c, new RectangleF(x, r.Y, Math.Min(dash, r.Right - x), r.Height), r.Height / 2);
        }

        // What the pill draws from the machines: each name, level, problem indicator and today's score, so a pill is redrawn when any changes.
        internal static string PillKey(List<Machine> ms)
        {
            StringBuilder sb = new StringBuilder();
            foreach (Machine m in ms)
            {
                char lv = !string.IsNullOrEmpty(m.Level) ? m.Level[0] : '?';
                sb.Append(m.Name ?? "").Append(':').Append(lv).Append(HasProblem(m) ? "!" : "").Append(m.Score == null ? "" : m.Score.Value.HasValue ? m.Score.Value.Value.ToString(CultureInfo.InvariantCulture) : "-").Append(',');
            }
            return sb.ToString();
        }

        // Where each machine's cell ends on the pill, in pixels from its left edge (the hairline between cells), the last
        // one at the right edge. The same layout Pill() draws, so hover finds the right machine.
        public static float[] PillCellEnds(List<Machine> ms, float scale) { return LayOut(ms, scale).Ends; }
        public static float[] PillCellEnds(List<Machine> ms, float scale, bool compact) { return LayOut(ms, scale, compact).Ends; }

        // The machine under a point x pixels from the pill's left edge.
        public static int PillCellAt(float[] ends, float x)
        {
            for (int i = 0; i < ends.Length; i++) if (x < ends[i]) return i;
            return ends.Length - 1;
        }

        // ------------------------------------------------ badge marks (vector, in a unit box scaled to s)
        // The marks config.json's "icon" can name; a machine with none shows its first letter.
        public static readonly string[] Icons = { "bolt", "visor", "prongs", "sun", "sword" };
        static PointF P(float x, float y, float ox, float oy, float s) { return new PointF(ox + x * s, oy + y * s); }

        static void Glyph(Graphics g, Machine m, Color c, float ox, float oy, float s)
        {
            string name = m.Name;
            using (SolidBrush br = new SolidBrush(c))
            using (Pen pen = new Pen(c, Math.Max(1.2f, s * 0.11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (m.Icon)
                {
                    case "bolt":   // thunderbolt
                        g.FillPolygon(br, new PointF[] { P(0.62f, 0f, ox, oy, s), P(0.16f, 0.58f, ox, oy, s), P(0.46f, 0.58f, ox, oy, s), P(0.34f, 1f, ox, oy, s), P(0.86f, 0.40f, ox, oy, s), P(0.55f, 0.40f, ox, oy, s), P(0.70f, 0f, ox, oy, s) });
                        break;
                    case "visor":  // a helmet, with the T-shaped visor cut out
                        using (GraphicsPath hp = new GraphicsPath(FillMode.Alternate))
                        {
                            hp.AddArc(ox + 0.12f * s, oy + 0.04f * s, 0.76f * s, 0.76f * s, 180, 180);
                            hp.AddLine(ox + 0.88f * s, oy + 0.42f * s, ox + 0.88f * s, oy + 0.96f * s);
                            hp.AddLine(ox + 0.88f * s, oy + 0.96f * s, ox + 0.12f * s, oy + 0.96f * s);
                            hp.CloseFigure();
                            hp.AddRectangle(new RectangleF(ox + 0.24f * s, oy + 0.42f * s, 0.52f * s, 0.13f * s));
                            hp.AddRectangle(new RectangleF(ox + 0.43f * s, oy + 0.55f * s, 0.14f * s, 0.41f * s));
                            g.FillPath(br, hp);
                        }
                        break;
                    case "prongs":   // a three-pronged spear
                        g.DrawLine(pen, P(0.5f, 0.06f, ox, oy, s), P(0.5f, 0.98f, ox, oy, s));
                        using (GraphicsPath tp = new GraphicsPath())
                        {
                            tp.AddLine(P(0.16f, 0.08f, ox, oy, s), P(0.16f, 0.30f, ox, oy, s));
                            tp.AddArc(ox + 0.16f * s, oy + 0.08f * s, 0.68f * s, 0.44f * s, 180, -180);
                            tp.AddLine(P(0.84f, 0.30f, ox, oy, s), P(0.84f, 0.08f, ox, oy, s));
                            g.DrawPath(pen, tp);
                        }
                        break;
                    case "sun":   // sun
                        g.FillEllipse(br, ox + 0.30f * s, oy + 0.30f * s, 0.40f * s, 0.40f * s);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4; float cx = (float)Math.Cos(a), cy = (float)Math.Sin(a);
                            g.DrawLine(pen, P(0.5f + cx * 0.32f, 0.5f + cy * 0.32f, ox, oy, s), P(0.5f + cx * 0.47f, 0.5f + cy * 0.47f, ox, oy, s));
                        }
                        break;
                    case "sword":   // sword
                        g.FillPolygon(br, new PointF[] { P(0.5f, 0f, ox, oy, s), P(0.6f, 0.14f, ox, oy, s), P(0.6f, 0.66f, ox, oy, s), P(0.4f, 0.66f, ox, oy, s), P(0.4f, 0.14f, ox, oy, s) });
                        Fill(g, c, new RectangleF(ox + 0.2f * s, oy + 0.66f * s, 0.6f * s, 0.1f * s), 0.05f * s);
                        g.FillRectangle(br, ox + 0.45f * s, oy + 0.74f * s, 0.1f * s, 0.16f * s);
                        g.FillEllipse(br, ox + 0.42f * s, oy + 0.88f * s, 0.16f * s, 0.12f * s);
                        break;
                    default:   // no icon in config.json: the name's first letter
                        using (Font lf = new Font("Segoe UI Semibold", s * 0.92f, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(name.Length > 0 ? Text.First(name).ToUpperInvariant() : "?", lf, br, new RectangleF(ox - 0.2f * s, oy - 0.2f * s, s * 1.4f, s * 1.4f), sf);
                        break;
                }
            }
        }

        // A rounded badge with the machine's monogram, tinted by its state; offline is an outline. line: an outline of this
        // colour in every state (the extended view, where the amber tint reads brown).
        internal static void Badge(Graphics g, Machine m, RectangleF r, bool dark, float scale, Color? line = null)
        {
            Color c = line ?? Palette.Dot(m.Level);
            if (line.HasValue || m.Level == "red")
            {
                Outline(g, Palette.Alpha(c, 210), RectangleF.Inflate(r, -0.7f * scale, -0.7f * scale), 7 * scale, 1.3f * scale);
                Glyph(g, m, Palette.Muted(dark), r.X + r.Width * 0.19f, r.Y + r.Height * 0.19f, r.Width * 0.62f);
                return;
            }
            if (m.Level == "green") Fill(g, Palette.Alpha(c, dark ? 36 : 28), RectangleF.Inflate(r, 2.5f * scale, 2.5f * scale), 9 * scale);
            Fill(g, Palette.Alpha(c, Palette.Tint(m.Level, dark) + 10), r, 7 * scale);
            Glyph(g, m, Palette.Ink(m.Level, dark), r.X + r.Width * 0.19f, r.Y + r.Height * 0.19f, r.Width * 0.62f);
        }

        static string Gb(double bytes) { double g = bytes / 1073741824.0; return g >= 1000 ? (g / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " TB" : Math.Round(g).ToString(CultureInfo.InvariantCulture) + " GB"; }
        internal static string N(int n, string one, string many) { return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many); }

        // Power and uptime in words, the 1 place for them. A tablet's battery percent is on its gauge.
        internal static string PowerAndUptime(Machine m)
        {
            List<string> p = new List<string>();
            if (m.IsAndroid) { if (m.OnAc.HasValue) p.Add(m.OnAc.Value ? "charging" : "on battery"); }
            else if (m.OnAc == false) p.Add("on battery" + (m.Battery.HasValue ? " " + Rules.Pct(m.Battery.Value) : ""));
            else if (m.Battery.HasValue && (m.OnAc == null || m.Battery.Value < 100)) p.Add((m.OnAc == true ? "AC, " : "") + "battery " + Rules.Pct(m.Battery.Value));
            else p.Add(m.OnAc == true ? "AC power" : "power: " + NoReading);
            p.Add(m.Uptime.HasValue ? "up " + Rules.Ago(m.Uptime.Value / 60).Replace(" ago", "") : "uptime: " + NoReading);
            return string.Join(" · ", p.ToArray());
        }

        internal const string NoReading = "no reading";
        // A gauge: its label, percent (null: not read), value and level; Limit: the 5-hour limit, not hardware.
        internal sealed class Meter { public string Label, Value, Suffix = "", Level = ""; public double? Pct; public bool Limit; }

        static Meter Gauge(string label, double? pct, string suffix, bool warnCpu = false)
        {
            if (pct.HasValue && (double.IsNaN(pct.Value) || double.IsInfinity(pct.Value))) pct = null;
            if (!pct.HasValue) return new Meter { Label = label, Value = NoReading };
            // Yellow: a full RAM or disk, a low battery, or sustained high CPU (never a brief spike).
            bool warn = label == "Battery" ? Math.Round(pct.Value) < Rules.LowBattery : label == "CPU" ? warnCpu : Math.Round(pct.Value) >= Rules.FullPercent;
            return new Meter { Label = label, Pct = pct, Value = Rules.Pct(pct.Value), Suffix = suffix, Level = warn ? "yellow" : "" };
        }

        // Every machine's hardware gauges, read or not (the heartbeat has no GPU or temperature): CPU (a tablet: its battery),
        // RAM and disk. each: a gauge per disk, else the fullest one's bar with every disk's percentage in the text.
        internal static List<Meter> Meters(Machine m, bool each = false)
        {
            List<Meter> l = new List<Meter> { m.IsAndroid ? Gauge("Battery", m.Battery, "") : Gauge("CPU", m.Cpu, "", m.HighCpu), Gauge("RAM", Rules.MemPercent(m), m.MemTotal.HasValue ? " of " + Gb(m.MemTotal.Value) : "") };
            if (m.Disks.Count == 0) l.Add(Gauge("Disk", null, ""));
            else if (m.Disks.Count == 1 || each)
                for (int i = 0; i < m.Disks.Count; i++)
                {
                    double[] d = m.Disks[i];
                    bool ok = d != null && d.Length >= 2 && d[1] > 0;
                    l.Add(Gauge(m.Disks.Count == 1 ? "Disk" : "Disk " + (i + 1).ToString(CultureInfo.InvariantCulture), ok ? (double?)(d[0] / d[1] * 100) : null, ok ? " of " + Gb(d[1]) : ""));
                }
            else
            {
                Meter t = Gauge("Disks", MachineFilter.Disk(m), "");
                List<double[]> valid = m.Disks.FindAll(delegate(double[] d) { return d != null && d.Length >= 2 && d[1] > 0; });
                if (t.Pct.HasValue && valid.Count > 0) t.Value = string.Join(", ", valid.ConvertAll(d => Rules.Pct(d[0] / d[1] * 100)).ToArray());
                l.Add(t);
            }
            return l;
        }

        // The same readings as the parts of a closed tile's line: "CPU 12%", "RAM 41%", "Disk 63%" (of several: "fullest disk 80%").
        static List<string> ShortHardware(Machine m)
        {
            List<Meter> l = Meters(m);
            if (!l.Exists(t => t.Pct.HasValue)) return new List<string> { m.Level != "red" ? NoReading : (m.IsAndroid ? "battery" : "CPU") + ", RAM and disk: " + NoReading };
            return l.ConvertAll(t => (t.Label == "Battery" ? "battery" : t.Label == "Disks" && t.Pct.HasValue ? "fullest disk" : t.Label) + " " + (t.Pct.HasValue ? Rules.Pct(t.Pct.Value).Replace(" ", "") : NoReading));
        }

        // A line of whole parts: as many as fits says, from the first on; keep stay (then the first goes before a reading is cut).
        // shorten: the parts to keep stay and this one ends in "…" at a word end, as late as fits says; its tail (" +1") stays.
        // more: how many parts its tile leaves out besides. No part goes without a sign: the line ends in "+3 more", which counts the parts
        // the line dropped too, or in "…" where that has no room; "…" in front stands for the first parts, and for all where the end has no room.
        internal static string FitParts(List<string> parts, int keep, Func<string, bool> fits, int shorten = -1, string tail = "", int more = 0)
        {
            Func<List<string>, int, int, string> line = (l, from, n) =>
            {
                string t = (from > 0 ? "… " : "") + string.Join(" · ", l.GetRange(from, n - from).ToArray()), all = t + " · +" + (more + from + parts.Count - n).ToString(CultureInfo.InvariantCulture) + " more";
                string dots = (n < parts.Count || more > 0) && !t.EndsWith("…", StringComparison.Ordinal) ? t + " …" : t;
                return more > 0 && fits(all) ? all : fits(dots) ? dots : from > 0 && fits(t) ? t : null;
            };
            string s; keep = Math.Min(keep, parts.Count);
            for (int n = parts.Count; n >= keep && n > 0; n--) if ((s = line(parts, 0, n)) != null) return s;
            if (shorten >= 0 && shorten < keep)
            {
                List<string> l = parts.GetRange(0, keep); string head = l[shorten].Substring(0, l[shorten].Length - tail.Length);
                do { head = Text.Words(head, head.Length - 1); l[shorten] = head + tail; s = line(l, 0, keep); } while (s == null && head != "…");
                return s ?? string.Join(" · ", l.ToArray());
            }
            for (int from = 1; from < keep; from++) if ((s = line(parts, from, keep)) != null) return s;
            return keep > 1 ? "… " + parts[keep - 1] : parts.Count > 0 ? parts[0] : "";
        }
        static Row PartsRow(List<string> parts, int keep, int wrap)
        {
            return new Row("text", string.Join(" · ", parts.ToArray()), "") { Muted = true, Parts = parts, Keep = keep, Wrap = wrap };
        }

        public static string ClaudeLine(Machine m)
        {
            string signed = m.ClaudeIn == true ? "signed in" : m.ClaudeIn == false ? "signed out" : "sign-in not checked yet";
            string act = !m.RunningJobs.HasValue ? "running jobs: " + m.JobsText : m.RunningJobs.Value == 0 ? "no running job" : N(m.RunningJobs.Value, "running job", "running jobs");
            string runs = m.Headless.HasValue && m.Headless.Value > 0 ? " · " + N(m.Headless.Value, "claude -p run", "claude -p runs") : "";
            string procs = m.ClaudeProcs.HasValue ? " · " + N(m.ClaudeProcs.Value, "process", "processes") : "";
            return "Claude Code: " + signed + " · " + act + runs + procs;
        }

        public static string GhLine(Machine m)
        {
            string gh = !m.GhExit.HasValue ? "not checked yet" : m.GhExit.Value == 0 ? "signed in" : m.GhExit.Value < 0 ? "not installed" : "signed out";
            List<string> p = new List<string>();
            p.Add("gh: " + gh);
            if (m.Hb && !string.IsNullOrEmpty(m.DockerState))
            {
                if (m.DockerState == "not_installed") p.Add("no Docker");
                else if (m.DockerState != "running") p.Add("Docker " + m.DockerState.Replace('_', ' '));
                else p.Add("Docker: " + (m.Containers.HasValue ? N(m.Containers.Value, "container", "containers") + " up" : "running")
                    + (m.DockerRunners > 0 ? ", runners " + m.DockerRunnersUp + "/" + m.DockerRunners + " up" : ""));
            }
            else if (m.ProbeDocker == "none") p.Add("no Docker");
            else if (m.ProbeDocker == "down") p.Add("Docker not running");
            else if (m.ProbeDocker == "up") p.Add("Docker: " + N(m.DockNames.Count, "container", "containers") + " up");
            if (m.CiKnown && m.CiTotal > 0) p.Add("CI: " + m.CiOnline + "/" + m.CiTotal + " online, " + m.CiBusy + " busy" + Painter.ReadAt(m.CiAt));
            return string.Join(" · ", p.ToArray());
        }

        static string Age(double minutes) { return minutes < 1 ? "now" : Rules.Ago(minutes); }

        // focus: the machine shown in full (the pill cell under the pointer); the others get only their head line and
        // problems. -1 shows every machine in full. checking: a round is running now.
        public static List<Row> CardRows(Snapshot s, int cap, bool pinned, int focus, bool checking, DateTimeOffset now)
        {
            return CardRows(s, cap, pinned, focus, checking, now, "");
        }

        // notice: a line above the details button, e.g. "Alerts snoozed until today 21:30" (empty = none).
        public static List<Row> CardRows(Snapshot s, int cap, bool pinned, int focus, bool checking, DateTimeOffset now, string notice)
        {
            int[] caps = new int[s.Machines.Count];
            for (int i = 0; i < caps.Length; i++) caps[i] = cap;
            return CardRows(s, caps, false, pinned, focus, checking, now, notice);
        }

        // The hover card: the header's totals, then 1 tile per machine (between its tstart and tend rows), each with its
        // state first, then hardware, every disk, Docker, CI runners, claude -p runs, the Claude Code limits and every
        // running job with its checks. caps: how many jobs each tile lists (the rest as "+N more", only on a short
        // screen); lean: leave out the secondary lines (busy runner names). focus: the machine under the pointer, marked.
        public static List<Row> CardRows(Snapshot s, int[] caps, bool lean, bool pinned, int focus, bool checking, DateTimeOffset now, string notice)
        {
            return CardRows(s, caps, lean, null, pinned, focus, checking, now, notice);
        }

        // bare: the tiles drawn short on a short screen, keeping only their verdict, readings, problems and running jobs
        // (null: none).
        public static List<Row> CardRows(Snapshot s, int[] caps, bool lean, bool[] bare, bool pinned, int focus, bool checking, DateTimeOffset now, string notice)
        {
            return CardRows(s, caps, lean, bare, null, pinned, focus, checking, now, notice);
        }

        // Which tiles show in full when the card opens: only the machine in focus (none: -1); a click on a tile opens or
        // closes it.
        public static bool[] DefaultOpen(Snapshot s, int focus)
        {
            bool[] o = new bool[s.Machines.Count];
            if (focus >= 0 && focus < o.Length) o[focus] = true;
            return o;
        }

        // Which tiles a card of this size draws open: the one in focus and the ones a click opened (user: true or false
        // per machine, null: no click yet), then the room left goes to more open tiles, working machines first, then
        // idle ones, each kept only while the card still fits on the same shrink step with no job cut. Offline
        // tiles stay closed. So the card's free room is never more than 1 tile's open part.
        public static bool[] OpenToFit(Snapshot s, bool pinned, float scale, int width, int height, int focus, bool checking, DateTimeOffset now, string notice, bool?[] user)
        {
            bool[] open = DefaultOpen(s, focus);
            for (int i = 0; i < open.Length; i++) if (user != null && i < user.Length && user[i].HasValue) open[i] = user[i].Value;
            CardFit b = Fit(s, pinned, scale, width, height, focus, checking, now, notice, open);
            if (b.Height > height) return open;
            int bare = 0; foreach (bool x in b.Bare) if (x) bare++;
            foreach (string lv in new string[] { "green", "yellow" })
                for (int i = 0; i < open.Length; i++)
                {
                    if (open[i] || s.Machines[i].Level != lv || (user != null && i < user.Length && user[i].HasValue)) continue;
                    open[i] = true;
                    CardFit f = Fit(s, pinned, scale, width, height, focus, checking, now, notice, open);
                    int fb = 0; foreach (bool x in f.Bare) if (x) fb++;
                    if (f.Height > height || f.Tight != b.Tight || f.Lean != b.Lean || fb != bare || f.Bare[i] || f.Cut > b.Cut) open[i] = false;   // a bare open tile would show less than a closed one
                }
            return open;
        }

        // A state with why the machine runs no job, when the widget knows it: "idle · no job waiting".
        internal static string StateLine(Machine m, string word) { string why = m.Level == "green" ? m.Runs : Rules.Reason(m); return why.Length > 0 ? word + " · " + why : word; }
        // Today's score as every row shows it: "Score 86", "Score –" without one; "" while scores are off for all machines.
        internal static string ScoreText(Snapshot s, Machine m) { return m.Score != null || s.Machines.Exists(x => x.Score != null) ? "Score " + Scores.Text(m.Score == null ? null : m.Score.Value) : ""; }
        // Its badge (issue 149): a green or amber tint; a red or grey outline for under 50 or none (never 0).
        internal static void ScoreBadge(Graphics g, Machine m, string text, Font f, RectangleF r, bool dark, float scale)
        {
            string sl = Scores.Level(m.Score == null ? null : m.Score.Value); bool solid = sl == "green" || sl == "yellow";
            if (solid) Fill(g, Palette.Dot(sl), r, r.Height / 2);
            else Outline(g, sl == "red" ? Palette.Alpha(Palette.Dot("red"), 230) : Palette.Alpha(Palette.Muted(dark), 210), RectangleF.Inflate(r, -0.5f * scale, -0.5f * scale), r.Height / 2, 1f * scale);
            using (SolidBrush b = new SolidBrush(solid ? Palette.ChipInk : Palette.Ink(sl, dark)))
            using (StringFormat cen = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, f, b, r, cen);
        }

        // A closed tile: the name with its state chip (and the heartbeat badge), what it is, its problems and 1 row of
        // 2 to 4 numbers (bare: a working one's as text, else none). Offline: the name and 1 text with when it was last seen, why and its readings, in
        // at most 4 lines (bare: 2); a longer reason ends in "…", the readings stay.
        static void ClosedRows(List<Row> rows, Machine m, string score, string word, string seen, bool bare)
        {
            bool off = m.Level == "red";
            Row head = new Row("head", m.Name, StateLine(m, word)); head.Level = m.Level; head.M = m; head.Score = score; rows.Add(head);
            if (off)
            {
                List<string> why = new List<string>(); if (seen.Length > 0) why.Add(seen);
                int reason = m.Problems.Count > 0 ? why.Count : -1; if (reason >= 0) why.Add(m.Problems[0]);
                why.AddRange(ShortHardware(m));
                Row o = PartsRow(why, why.Count, bare ? 2 : 4); o.Shorten = reason; o.M = m; rows.Add(o);
                return;
            }
            rows.Add(SubLine(m, seen, false)); ReasonRow(rows, m);
            foreach (string p in m.Problems) { Row w = new Row("warn", p, ""); w.Level = "yellow"; rows.Add(w); }
            Row sum = Summary(m); if (sum.Cells.Count == 0) return;
            if (!bare) { rows.Add(sum); return; }
            if (m.Level != "green" || m.Runs.Length > 0) return;   // idle, or what it does stands beside its state
            // The others' limit and what they work on stay, so that working has its reason beside it: the pace goes 1st, then the end of the task.
            List<string> say = new List<string>(); string pace = null;
            foreach (string[] c in sum.Cells) if (c[0] == "Pace") pace = c[0] + " " + c[1]; else say.Add(c[0] + " " + c[1]);
            int keep = say.Count; if (pace != null) say.Add(pace);
            Row line = PartsRow(say, keep, 0); line.Shorten = keep - 1; line.Tail = sum.Tail; line.More = sum.More; line.Numbers = true; rows.Add(line);
        }

        // Why an idle machine is not working, on its own line: the line above may be cut and leaves "seen" out beside a badge.
        static void ReasonRow(List<Row> rows, Machine m)
        {
            if (string.IsNullOrEmpty(m.Reason)) return;
            Row r = new Row("text", char.ToUpperInvariant(m.Reason[0]) + m.Reason.Substring(1), ""); r.Muted = true; r.Wrap = 2; r.Own = new List<string> { r.Left }; rows.Add(r);
        }

        // What the machine is: its system, its readings (an open tile, whose gauges have the others: power and uptime), its
        // compute-pool seat, when it was seen (left out while the heartbeat badge shows) and "this PC".
        static Row SubLine(Machine m, string seen, bool full)
        {
            List<string> sub = new List<string>();
            if (!string.IsNullOrEmpty(m.Os)) sub.Add(m.Os);
            sub.AddRange(full ? new List<string>(PowerAndUptime(m).Split(new string[] { " · " }, StringSplitOptions.RemoveEmptyEntries)) : ShortHardware(m));
            int keep = sub.Count;   // a narrow tile cuts only what follows, from the line's end
            if (!string.IsNullOrEmpty(m.Seat)) sub.Add(m.Seat + "@ seat");
            if (seen.Length > 0 && string.IsNullOrEmpty(m.HbBadge)) sub.Add(seen);
            if (m.Kind == "local") sub.Add("this PC");
            Row r = PartsRow(sub, keep, 0); r.Own = sub; r.Fixed = keep; return r;
        }

        // open: the tiles shown in full (null: all of them); the others are closed (ClosedRows).
        public static List<Row> CardRows(Snapshot s, int[] caps, bool lean, bool[] bare, bool[] open, bool pinned, int focus, bool checking, DateTimeOffset now, string notice)
        {
            return CardRows(s, caps, lean, bare, open, null, pinned, focus, checking, now, notice);
        }

        // rich: open tiles that also show the extended view's lines (uptime bars, work-hours runs, containers, sign-in),
        // given to a card whose room is left over once every tile is open (Fit).
        public static List<Row> CardRows(Snapshot s, int[] caps, bool lean, bool[] bare, bool[] open, bool[] rich, bool pinned, int focus, bool checking, DateTimeOffset now, string notice)
        {
            List<Row> rows = new List<Row>();
            Row title = new Row("title", "Machines", ""); title.Level = "chips";
            List<string> sum = new List<string>();
            foreach (string[] c in Totals(s)) { title.Cells.Add(c); sum.Add(c[1]); }
            title.Right = string.Join(" · ", sum.ToArray());
            string[] verdict = Verdict(s); title.Hero = verdict[0]; title.HeroLevel = verdict[1];
            rows.Add(title);
            for (int mi = 0; mi < s.Machines.Count; mi++)
            {
                Machine m = s.Machines[mi];
                bool off = m.Level == "red";
                int cap = mi < caps.Length ? caps[mi] : 99;
                Row ts = new Row("tstart", "", ""); ts.Level = m.Level; ts.M = m; ts.Muted = mi == focus; rows.Add(ts);
                // The verdict first: name and state chip; then what it is and when it was seen.
                string word = m.State ?? "", seen = "";
                int dot = word.IndexOf(" · ", StringComparison.Ordinal);
                if (dot > 0) { seen = word.Substring(dot + 3); word = word.Substring(0, dot); }
                if (open != null && (mi >= open.Length || !open[mi])) { ClosedRows(rows, m, ScoreText(s, m), word, seen, bare != null && mi < bare.Length && bare[mi]); rows.Add(new Row("tend", "", "")); continue; }
                Row head = new Row("head", m.Name, StateLine(m, word)); head.Level = m.Level; head.M = m; head.Score = ScoreText(s, m); rows.Add(head);
                bool full = bare == null || mi >= bare.Length || !bare[mi];
                rows.Add(SubLine(m, seen, full));   // without its gauges the line has the readings
                ReasonRow(rows, m);
                // Problems next: they are what needs acting on.
                foreach (string p in m.Problems) { Row w = new Row("warn", p, ""); w.Level = off ? "red" : "yellow"; rows.Add(w); }
                if (full) rows.Add(Gauges(m, off));
                // Offline with nothing known about Docker, CI or claude -p: the panels would only say "unknown", so they go.
                Row facts = Facts(m, off);
                bool anyFact = false;
                foreach (string[] c in facts.Cells) if (c[2] != "muted" || c[1] == "not installed" || c[1] == "none") anyFact = true;
                if (full && facts.Cells.Count > 0 && (!off || anyFact && m.Hb)) rows.Add(facts);
                // The running containers by name, and the compute pool's job and pace.
                if (full && !lean && m.DockNames.Count > 0 && (!m.Hb || string.IsNullOrEmpty(m.DockerState) || m.DockerState == "running"))
                { Row dn = new Row("text", "Containers: " + string.Join(", ", m.DockNames.ToArray()), ""); dn.Muted = true; dn.Icon = IcDocker; dn.Wrap = 2; rows.Add(dn); }
                Row pool = full ? PoolRow(m, off) : null;
                if (pool != null) rows.Add(pool);
                Row lim = full ? Limits(m, off) : null;
                if (lim != null)
                {
                    rows.Add(lim);
                    // Numbers from an old reading, or kept after a failed check, say how old they are.
                    string limAge = m.Usage == null ? "" : m.Usage.Stale(now);
                    if (limAge.Length > 0) { Row la = new Row("text", limAge, ""); la.Muted = true; la.Icon = IcClock; la.M = m; rows.Add(la); }
                }
                // Every running job with its checks; cut only when the screen is too short for all of them.
                bool isRich = full && rich != null && mi < rich.Length && rich[mi];
                JobRows(rows, m, cap);
                if (!lean && m.CiBusyNames.Count > 0) { Row ci = new Row("text", "Busy runners" + ReadAt(m.CiAt) + ": " + string.Join(", ", m.CiBusyNames.ToArray()), ""); ci.Muted = true; ci.Icon = IcRunner; rows.Add(ci); }
                if (isRich) RichRows(rows, m, off);
                rows.Add(new Row("tend", "", ""));
            }
            bool noNet = Rules.HasNoNetwork(s);
            if (!noNet && !s.OlympusOk) { Row a = new Row("alert", "Olympus not reached (" + (!string.IsNullOrEmpty(s.OlympusError) ? s.OlympusError : "no answer") + "): readings come from the widget's own check", ""); a.Level = "yellow"; rows.Add(a); }
            if (!string.IsNullOrEmpty(s.ConfigError)) { Row a = new Row("alert", s.ConfigError, ""); a.Level = "yellow"; rows.Add(a); }
            if (!string.IsNullOrEmpty(notice)) { Row nr = new Row("text", notice, ""); nr.Muted = true; rows.Add(nr); }
            rows.Add(new Row("button", DetailsLabel, "all work on every machine"));
            double age = (now - s.At).TotalMinutes;
            string foot = (checking ? "Checking now… · last update " : "Updated ") + UsageInfo.Clock(s.At).ToString("HH:mm", CultureInfo.InvariantCulture)
                + (age >= StaleFootMinutes ? " (" + Rules.Ago(age) + ")" : "") + " · " + Collector.EveryText(Collector.IntervalSec) + " · sign-in every 10 min"
                + (focus >= 0 ? " · point at a machine" : "") + " · click the pill again to close · right-click for the menu";
            // The warning stands in the foot's line: a line of its own would take room from the machines.
            string footAlert = noNet ? NoNetworkAlert : s.CallsShortUntil.HasValue ? CallsShort(s) : "";
            if (footAlert.Length > 0) { Row a = new Row("alert", footAlert, foot); a.Level = "yellow"; rows.Add(a); }
            else rows.Add(new Row("foot", foot, ""));
            return rows;
        }

        // The jobs running on a machine now: a heading with their number (claude -p runs on the same line), then per job
        // its title and ETA over its account, model, thinking mode and checks. cap: how many are listed.
        static void JobRows(List<Row> rows, Machine m, int cap)
        {
            Row sh = new Row("sect", "Running jobs", m.JobsText + (m.Headless > 0 ? " · " + N(m.Headless.Value, "claude -p run", "claude -p runs") : "")); sh.Icon = IcJobs; rows.Add(sh);
            List<FeedJob> jobs = m.JobsNow;
            for (int i = 0; i < jobs.Count && i < cap; i++)
            {
                FeedJob x = jobs[i];
                Row jr = new Row("sess", JobName(x), (x.State == "running" ? "" : "late · ") + "ETA " + FeedJob.Clock(x.Eta));
                jr.Parts = new List<string> { PlanFeed.Known(x.Title) }; if (!string.IsNullOrEmpty(x.Repo)) jr.Parts.Add(x.Repo); jr.Keep = 1; jr.Shorten = 0;   // the title stays, then its first words
                jr.Level = x.State == "running" ? "green" : "yellow"; rows.Add(jr);
                Row st = new Row("step", x.Who, x.Checks); st.Muted = true; st.Done = x.Passed ?? 0; st.Total = x.Total ?? 0; rows.Add(st);
            }
            if (jobs.Count > cap) { Row more = new Row("sess", "+" + (jobs.Count - cap).ToString(CultureInfo.InvariantCulture) + " more", ""); more.Muted = true; more.More = jobs.GetRange(cap, jobs.Count - cap).ConvertAll(x => JobName(x)); rows.Add(more); }
        }
        static string JobName(FeedJob x) { return PlanFeed.Known(x.Title) + (!string.IsNullOrEmpty(x.Repo) ? " · " + x.Repo : ""); }

        // The extended view's lines a rich tile adds: open work-hours runs, the containers by status, the 15-day uptime
        // bars and the sign-in line.
        static void RichRows(List<Row> rows, Machine m, bool off)
        {
            WorkInfo wk = m.Work;
            if (wk != null && wk.Ok && wk.Runs.Count > 0)
            {
                rows.Add(new Row("sect", "Work-hours runs", wk.Runs.Count.ToString(CultureInfo.InvariantCulture)));
                foreach (WorkRun r in wk.Runs)
                {
                    Row rr = new Row("sess", "work-hours run " + r.Id + " · " + r.Status, r.Done + "/" + r.Total + " tasks" + (r.Left.Length > 0 ? " · " + r.Left + " left" : ""));
                    rr.Level = r.Status == "running" || r.Status == "reporting" ? "green" : "yellow"; rows.Add(rr);
                    if (r.Next.Length > 0) rows.Add(new Row("prompt", "Next: " + r.Next, ""));
                }
            }
            if (wk != null && wk.Ok && wk.Containers.Count > 0)
            {
                Row cs = new Row("sect", "Containers", N(wk.Containers.Count, "container", "containers") + " running"); cs.Icon = IcDocker; rows.Add(cs);
                foreach (string[] c in wk.Containers) if (c != null && c.Length >= 2) { string st = c[1] ?? ""; Row cr = new Row("sess", c[0] ?? "", st); cr.Level = st.StartsWith("Up", StringComparison.Ordinal) ? "green" : "yellow"; rows.Add(cr); }
            }
            UptimeRows(rows, m);
            if (m.IsAndroid) return;
            string gh = !m.GhExit.HasValue ? "not checked yet" : m.GhExit.Value == 0 ? "signed in" : m.GhExit.Value < 0 ? "not installed" : "signed out";
            Row si = new Row("text", ClaudeLine(m) + " · GitHub CLI (gh): " + gh, ""); si.Muted = true; si.Wrap = 2; rows.Add(si);
        }

        // Why the runner list is old or missing while GitHub's hourly calls are short, and when they are back; "" = they are not.
        internal static string CallsShort(Snapshot s)
        {
            if (!s.CallsShortUntil.HasValue) return "";
            Machine kept = s.Machines.Find(m => m.CiAt.HasValue);
            return "GitHub's hourly calls are short until " + FeedJob.Clock(s.CallsShortUntil)
                + (kept != null ? ": runners as of" + ReadAt(kept.CiAt).Substring(3) : s.Machines.Exists(m => !m.CiKnown && m.Runners != null && m.Runners.Length > 0) ? ": CI checks unknown" : "");
        }

        // A warning at the right end of the foot's line, before it as much of the foot (r.Right) as has room. On a narrow card the warning
        // goes without what stands behind its colon, which the rows say too, before "Updated 06:00" goes; pointing at the line tells all of it.
        static void FootAlert(Ctx c, Row r, float y, float rh)
        {
            float span = c.w - c.pad * 2, gap = 16 * c.scale; List<string> foot = new List<string>(r.Right.Split(new string[] { " \u00b7 " }, StringSplitOptions.None));
            Func<string, float> wide = t => c.g.MeasureString(t, c.f).Width, band = t => wide(t) + 34 * c.scale;   // with the mark in front and Callout's edges
            string say = r.Left; int colon = say.LastIndexOf(": ", StringComparison.Ordinal);
            if (wide(foot[0]) + gap + band(say) > span && colon > 0) say = say.Substring(0, colon);
            float bw = Math.Min(span, band(say));
            while (foot.Count > 0 && wide(string.Join(" \u00b7 ", foot.ToArray())) + gap + bw > span) foot.RemoveAt(foot.Count - 1);
            string left = string.Join(" \u00b7 ", foot.ToArray()); RectangleF at = new RectangleF(c.w - c.pad - bw, y, bw, rh), fr = new RectangleF(c.pad, y, left.Length > 0 ? wide(left) + 2 * c.scale : 0, rh);
            if (left.Length > 0) c.g.DrawString(left, c.sf, c.mb, fr, c.one);
            c.Note(null, "foot", r.Right, fr, left != r.Right);
            Callout(c.g, r.Level, at, say, c.f, c.one, c.dark, c.scale);
            c.Note(null, "alert", r.Left, at, say != r.Left || band(say) > span);
        }

        // " at 21:40" behind a runner count that is older than this round, else nothing.
        internal static string ReadAt(DateTime? t) { return t.HasValue ? " at " + t.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : ""; }

        // The header's totals, each { kind, text, level }: machines per state, CI runners online, running jobs and claude -p runs.
        public static List<string[]> Totals(Snapshot s)
        {
            List<string[]> l = new List<string[]>();
            int work = 0, idle = 0, none = 0, off = 0, wait = 0, on = 0, tot = 0, heads = 0; int? jobs = null; bool ci = false; DateTime? kept = null;
            foreach (Machine m in s.Machines)
            {
                if (m.Unseen) wait++; else if (m.Level == "green") work++; else if (m.NoData) none++; else if (m.Level == "yellow") idle++; else off++;
                if (m.CiKnown) { ci = true; on += m.CiOnline; tot += m.CiTotal; kept = m.CiAt; }
                if (m.RunningJobs.HasValue) jobs = (jobs ?? 0) + m.RunningJobs.Value;
                heads += m.Headless ?? 0;
            }
            if (work > 0) l.Add(new string[] { "working", work + " working", "green" });
            if (idle > 0) l.Add(new string[] { "idle", idle + " idle", "yellow" });
            if (none > 0) l.Add(new string[] { "nodata", none + " no data", "yellow" });
            if (off > 0) l.Add(new string[] { "offline", off + " offline", "red" });
            if (wait > 0) l.Add(new string[] { "unseen", wait + " not checked yet", "muted" });
            if (ci && tot > 0) l.Add(new string[] { "runners", on + "/" + tot + " runners online" + ReadAt(kept), on == tot ? "green" : on == 0 ? "red" : "yellow" });
            l.Add(new string[] { "jobs", !jobs.HasValue ? "Running jobs: " + (s.Machines.Exists(m => m.FeedOn) ? "no data" : s.Machines.Exists(m => !m.Unseen) ? "no plan feed" : "not checked yet") : N(jobs.Value, "job", "jobs") + " running", jobs > 0 ? "green" : "muted" });
            if (heads > 0) l.Add(new string[] { "runs", N(heads, "claude -p run", "claude -p runs"), "green" });
            return l;
        }

        // The hardware gauges with every disk, each cell { label, value, level, suffix }.
        static Row Gauges(Machine m, bool off)
        {
            Row r = new Row("bars", "", ""); r.Muted = off; r.M = m;
            List<Meter> l = Meters(m, true);
            foreach (Meter t in l) { r.Cells.Add(new string[] { t.Label, t.Value, t.Level, t.Suffix }); r.Pcts.Add(t.Pct); }
            r.Left = string.Join(" · ", l.ConvertAll(t => t.Label + " " + t.Value + t.Suffix).ToArray());
            return r;
        }

        // Docker and CI runners as labelled values, coloured by state; each cell { label, value, level }. A tablet has none.
        internal static Row Facts(Machine m, bool off)
        {
            Row r = new Row("kv", "", ""); r.Muted = off; r.M = m;
            if (m.IsAndroid) return r;
            string dv, dl = "muted";
            if (!m.Hb || string.IsNullOrEmpty(m.DockerState)) ProbeDockerValue(m, out dv, out dl);
            else if (m.DockerState == "not_installed") dv = "not installed";
            else if (m.DockerState != "running") { dv = m.DockerState.Replace('_', ' '); dl = "yellow"; }
            else
            {
                int down = m.DockerRunners - m.DockerRunnersUp;
                dv = (m.Containers.HasValue ? m.Containers.Value + " up" : "running") + (m.DockerRunners > 0 && down > 0 ? " · " + down + " runner" + (down == 1 ? "" : "s") + " down" : "");
                dl = m.DockerRunners > 0 && down > 0 ? "yellow" : "green";
            }
            r.Cells.Add(new string[] { "Docker", dv, dl });
            string cv, cl = "muted";
            if (!m.CiKnown) cv = "unknown";
            else if (m.CiTotal == 0) cv = m.CiPart ? "unknown" : "none";
            else { cv = m.CiOnline + "/" + m.CiTotal + " up · " + m.CiBusy + " busy" + ReadAt(m.CiAt); cl = m.CiOnline == m.CiTotal ? "green" : m.CiOnline == 0 ? "red" : "yellow"; }
            r.Cells.Add(new string[] { "CI", cv, cl });
            // An unused 5-hour limit: a small chip here instead of an empty bar.
            if (Idle5(m)) r.Cells.Add(new string[] { "5-hour", "0%", "muted" });
            KvText(r);
            return r;
        }

        static void KvText(Row r)
        {
            List<string> txt = new List<string>();
            foreach (string[] c in r.Cells) txt.Add(c[0] + ": " + c[1]);
            r.Left = string.Join(" · ", txt.ToArray());
        }

        // Docker as the ssh probe saw it (used when Olympus sends no Docker line).
        static void ProbeDockerValue(Machine m, out string dv, out string dl)
        {
            dl = "muted";
            if (m.ProbeDocker == "none") dv = "not installed";
            else if (m.ProbeDocker == "down") { dv = "not running"; dl = "yellow"; }
            else if (m.ProbeDocker == "up") { dv = m.DockNames.Count + " up"; dl = "green"; }
            else dv = "unknown";
        }

        // The machine's 5-hour limit is read and unused.
        static bool Idle5(Machine m) { return m.Usage != null && m.Usage.Ok && (m.Usage.Session ?? 0) <= 0; }

        // The compute pool's busy workers' jobs ("widget#147", "site work hours"); "idle" with none.
        public static string PoolText(Machine m) { return m.PoolJobs.Count > 0 ? string.Join(", ", m.PoolJobs.ToArray()) : "idle"; }

        // The weekly use against the pool's pace target: { "80% · target 94%", level } (green within 5 points).
        public static string[] PaceCell(Machine m)
        {
            if (!m.PacePct.HasValue) return null;
            if (!m.PaceTarget.HasValue) return new string[] { "Pace", Pct(m.PacePct.Value), "muted" };
            return new string[] { "Pace", Pct(m.PacePct.Value) + " · target " + Pct(m.PaceTarget.Value), Math.Abs(m.PacePct.Value - m.PaceTarget.Value) <= 5 ? "green" : "yellow" };
        }

        // The compute pool's panels in an open tile: its job and its pace (null without a pool).
        static Row PoolRow(Machine m, bool off)
        {
            if (!m.PoolKnown) return null;
            Row r = new Row("kv", "", ""); r.Muted = off; r.M = m;
            r.Cells.Add(new string[] { "Pool", PoolText(m), m.PoolJobs.Count > 0 ? "green" : "muted" });
            string[] pc = PaceCell(m); if (pc != null) r.Cells.Add(pc);
            KvText(r);
            return r;
        }

        // A closed tile's numbers: the 5-hour limit, the pool's pace and what it works on now.
        internal static Row Summary(Machine m)
        {
            Row r = new Row("kv", "", ""); r.M = m;
            UsageInfo u = m.Usage;
            if (u != null && u.Ok) r.Cells.Add(Idle5(m) ? new string[] { "5-hour", "0%", "muted" } : new string[] { "5-hour", Pct(u.Session ?? 0), UsageInfo.Level(u.Session ?? 0) });
            string[] pc = PaceCell(m); if (pc != null) r.Cells.Add(pc);
            List<FeedJob> jobs = m.JobsNow;
            if (jobs.Count > 0)
            {
                FeedJob x = jobs[0]; if (jobs.Count > 1) r.Tail = " +" + (jobs.Count - 1).ToString(CultureInfo.InvariantCulture);
                r.More = jobs.GetRange(1, jobs.Count - 1).ConvertAll(j => JobName(j));
                r.Cells.Add(new string[] { "Task", Text.Words(PlanFeed.Known(x.Title), 60) + r.Tail, x.State == "running" ? "green" : "yellow" });
            }
            else if (m.PoolJobs.Count > 0) r.Cells.Add(new string[] { "Pool", PoolText(m), "green" });
            else r.Cells.Add(new string[] { "Jobs", m.RunningJobs.HasValue ? "none" : m.NoPlan, "muted" });
            KvText(r);
            return r;
        }

        // The machine's Claude Code 5-hour limit; its cell { name, used, level, resets, used percent }. Null for an unused
        // limit and an offline machine with no reading; a muted line while the first reading is pending or failed.
        static Row Limits(Machine m, bool off)
        {
            UsageInfo u = m.Usage;
            if (m.IsAndroid) return null;
            if (u == null || !u.Ok)
            {
                if (off) return null;
                Row t = new Row("text", u == null ? "Claude limits: checking…" : "Claude limits: not read", ""); t.Muted = true; t.Icon = IcClock;
                return t;
            }
            Row r = new Row("lims", "", ""); r.Muted = off; r.M = m;
            double se = u.Session ?? 0;
            if (!Idle5(m)) r.Cells.Add(new string[] { "5-hour", Pct(se), UsageInfo.Level(se), u.Session.HasValue ? (u.SessionReset.Length > 0 ? "resets " + u.SessionReset : "") : "nothing used yet", se.ToString(CultureInfo.InvariantCulture) });
            List<string> txt = new List<string>();
            foreach (string[] c in r.Cells) txt.Add(c[0] + " " + c[1] + " used" + (c[3].Length > 0 ? " (" + c[3] + ")" : ""));
            r.Left = string.Join(" · ", txt.ToArray());
            return r.Cells.Count > 0 ? r : null;
        }

        // The footer adds how old the result is once it is this old (a round normally lands every minute or so; the menu sets how often).
        public const double StaleFootMinutes = 3;

        public const string DetailsLabel = "Show more details";

        // The uptime trend: one bar per day for the last 15 days, as tall as the share of the day the machine was
        // reachable (working or idle); green from 95 %, yellow from 80 %, red below; a day with no record is an empty track.
        public static void UptimeRows(List<Row> rows, Machine m)
        {
            if (m.UptimeDays == null) return;
            rows.Add(new Row("sect", "Uptime, last 15 days", m.UptimePct.HasValue ? MachineFilter.UptimeText(m) + " up" : "no history yet"));
            Row u = new Row("uptime", m.UptimeFirstDay.ToString("MMM d", CultureInfo.InvariantCulture), "Today"); u.Days = m.UptimeDays; u.M = m; rows.Add(u);
        }

        public static string UptimeLevel(double share) { return share >= 0.95 ? "green" : share >= 0.80 ? "yellow" : "red"; }

        internal static string Pct(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture) + "%"; }

        static int Height(string kind, float scale)
        {
            switch (kind)
            {
                case "title": return R(34 * scale);
                case "strip": return R(12 * scale);
                case "gap": return R(5 * scale);
                case "tstart": return R(4 * scale);
                case "tend": return R(5 * scale);
                case "head": return R(32 * scale);
                case "meter": return R(24 * scale);
                case "step": return R(22 * scale);
                case "warn": return R(26 * scale);
                case "alert": return R(30 * scale);
                case "foot": return R(22 * scale);
                case "sect": return R(28 * scale);
                case "prompt": return R(42 * scale);
                case "button": return R(40 * scale);
                case "uptime": return R(54 * scale);
                default: return R(23 * scale);
            }
        }

        static void Callout(Graphics g, string level, RectangleF band, string text, Font f, StringFormat one, bool dark, float scale)
        {
            Callout(g, level, band, band.Height, text, f, one, dark, scale);
        }

        // first: the height of the band's first line; a taller band (a problem that wraps, issue 162) keeps the mark on
        // that first line and lets the words run onto the next.
        static void Callout(Graphics g, string level, RectangleF band, float first, string text, Font f, StringFormat one, bool dark, float scale)
        {
            Color c = Palette.Dot(level);
            Fill(g, Palette.Alpha(Palette.Surface(level, dark), Palette.TextTint(dark)), band, 6 * scale);
            float d = 13 * scale, cx = band.X + 6 * scale, cy = band.Y + (first - d) / 2;
            Fill(g, c, new RectangleF(cx, cy, d, d), d / 2);
            using (Font bf = new Font("Segoe UI", 10f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush wb = new SolidBrush(level == "yellow" ? Color.FromArgb(255, 40, 30, 0) : Color.White))
            using (StringFormat mid = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("!", bf, wb, new RectangleF(cx - 2 * scale, cy - 0.5f * scale, d + 4 * scale, d + 1 * scale), mid);
            float tx = cx + d + 7 * scale;
            using (SolidBrush tb = new SolidBrush(Palette.Ink(level, dark)))
            {
                if (band.Height <= first + 0.5f) g.DrawString(text, f, tb, new RectangleF(tx, band.Y, band.Right - tx - 6 * scale, band.Height), one);
                else
                {
                    float top = (first - LineStep(scale)) / 2;
                    using (StringFormat wf = WrapFormat()) g.DrawString(WrapText(g, text, f, band.Right - tx - 6 * scale), f, tb, new RectangleF(tx, band.Y + top, band.Right - tx - 6 * scale, band.Height - top), wf);
                }
            }
        }

        // A total as a small coloured chip: the state mark, then the text in the state's ink. Working and idle are tinted,
        // offline is an outline (the shape tells it apart, like the mark), the rest neutral or the link blue.
        // The activity totals (runners, running jobs, claude -p runs) are quiet: no surface, a small mark and muted words
        // (a non-green state keeps its ink), so the 3 state chips lead.
        internal static bool Quiet(string key) { return key == "runners" || key == "jobs" || key == "runs"; }
        static void Chip(Graphics g, string text, string level, RectangleF r, Font f, bool dark, float scale) { Chip(g, text, level, r, f, dark, scale, false); }
        static void Chip(Graphics g, string text, string level, RectangleF r, Font f, bool dark, float scale, bool quiet)
        {
            float rad = r.Height / 2;
            bool state = level == "green" || level == "yellow" || level == "red";
            Color c = Palette.ChipColor(level, dark);
            if (quiet)
            {
                float qd = 6 * scale, qx = r.X + 8 * scale;
                if (state) Mark(g, level, new RectangleF(qx, r.Y + (r.Height - qd) / 2, qd, qd), scale);
                using (SolidBrush qb = new SolidBrush(level == "green" || !state ? Palette.Muted(dark) : Palette.Ink(level, dark)))
                using (StringFormat qf = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(text, f, qb, new RectangleF(qx + qd + 5 * scale, r.Y, r.Right - qx - qd - 6 * scale, r.Height), qf);
                return;
            }
            bool wait = level == "muted";   // not checked yet: the grey hollow mark of its tiles
            if (level == "red" || wait) { Outline(g, Palette.Alpha(c, 200), RectangleF.Inflate(r, -0.6f * scale, -0.6f * scale), rad, 1.2f * scale); }
            else Fill(g, Palette.Alpha(c, Palette.TextTint(dark)), r, rad);
            float d = 8 * scale, tx = r.X + (state || wait ? 9 : 13) * scale; RectangleF spot = new RectangleF(tx, r.Y + (r.Height - d) / 2, d, d);
            if (state) Mark(g, level, spot, scale); else if (wait) Outline(g, c, RectangleF.Inflate(spot, -0.6f * scale, -0.6f * scale), d / 2, 1.2f * scale);
            if (state || wait) tx += d + 5 * scale;
            using (SolidBrush b = new SolidBrush(Palette.Ink(level, dark)))
            using (StringFormat one = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(text, f, b, new RectangleF(tx, r.Y, r.Right - tx - 1 * scale, r.Height), one);
        }

        public static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int height)
        {
            return Card(s, pinned, dark, scale, height, -1, false, s.At);
        }

        public static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int height, int focus, bool checking, DateTimeOffset now)
        {
            Rectangle button;
            return Card(s, pinned, dark, scale, height, focus, checking, now, out button);
        }

        // button: where the "Show more details" button is drawn, in the card's pixels, so a click on it can be told apart.
        public static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int height, int focus, bool checking, DateTimeOffset now, out Rectangle button)
        {
            return Card(s, pinned, dark, scale, height, focus, checking, now, "", out button);
        }

        // Without a monitor: the laptop's 1536-DIP work area wide; height: the card's fixed height.
        public const float DefaultCardW = 1536;

        public static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int height, int focus, bool checking, DateTimeOffset now, string notice, out Rectangle button)
        {
            return Card(s, pinned, dark, scale, R(DefaultCardW * scale), height, focus, checking, now, notice, out button);
        }

        // width x height: the card's fixed size in pixels (CardWidth x CardHeight). The content fits into the height
        // (the shrink ladder in Fit); the room it leaves goes to the bottom of the tile columns (Layout).
        public static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int width, int height, int focus, bool checking, DateTimeOffset now, string notice, out Rectangle button)
        {
            Rectangle[] tiles;
            return Card(s, pinned, dark, scale, width, height, focus, checking, now, notice, OpenToFit(s, pinned, scale, width, height, focus, checking, now, notice, null), out button, out tiles);
        }

        // open: the tiles shown in full (OpenToFit; null: all); tiles: where each machine's tile is drawn, in the
        // card's pixels, in machine order (a click on one opens or closes it).
        public static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int width, int height, int focus, bool checking, DateTimeOffset now, string notice, bool[] open, out Rectangle button, out Rectangle[] tiles)
        {
            CardFit fit; Bitmap b = Card(s, pinned, dark, scale, width, height, focus, checking, now, notice, open, out button, out fit);
            tiles = fit.TileRects;
            return b;
        }
        internal static Bitmap Card(Snapshot s, bool pinned, bool dark, float scale, int width, int height, int focus, bool checking, DateTimeOffset now, string notice, bool[] open, out Rectangle button, out CardFit fit)
        {
            float z = scale * FillZoom(s, pinned, scale, width, height, focus, checking, now, notice, open);
            fit = Fit(s, pinned, z, width, height, focus, checking, now, notice, open, TileGap * scale / CardZoom);
            return PaintGrid(s, fit, width, height, dark, z, out button);
        }

        // A card whose every tile is open and rich and still leaves room draws its content larger to fill it: the largest
        // step up to 1.5x that keeps the same columns, shrink step, rich tiles and no cut job. The gaps stay 16 DIP.
        // Returns the factor (1: as drawn).
        public static float FillZoom(Snapshot s, bool pinned, float scale, int width, int height, int focus, bool checking, DateTimeOffset now, string notice, bool[] open)
        {
            if (open == null) return 1;
            float gap = TileGap * scale / CardZoom;
            CardFit b = Fit(s, pinned, scale, width, height, focus, checking, now, notice, open, gap);
            if (b.Height > height || b.Tight || b.Cut > 0) return 1;
            int rich = 0; foreach (bool x in b.Rich) if (x) rich++;
            for (int k = 10; k >= 1; k--)
            {
                float f = 1 + k * 0.05f, z = scale * f;
                if (Columns(width, z) != b.Columns) continue;
                CardFit c = Fit(s, pinned, z, width, height, focus, checking, now, notice, open, gap);
                int cr = 0; foreach (bool x in c.Rich) if (x) cr++;
                if (c.Height <= height && !c.Tight && c.Cut == 0 && cr >= rich) return f;
            }
            return 1;
        }

        // How the card fits its screen: the rows, the spacing, each tile's job cap and the resulting size.
        public sealed class CardFit
        {
            public List<Row> Rows; public bool Tight, Lean; public bool[] Bare, Open, Rich; public int[] Caps; public int Height, Columns, Cut; public float Gap = -1;
            public Rectangle[] TileRects = new Rectangle[0];   // set by PaintGrid
            public readonly List<string> Cuts = new List<string>();   // set by PaintGrid: the names and readings without room to show whole
            public readonly List<string> GroupHeadings = new List<string>();   // set by PaintGrid when grouped from the 1 machines register
            internal readonly List<Part> Parts = new List<Part>();   // set by PaintGrid: what the tiles' heads and lines hold
        }

        // The shrink ladder for a short screen: all running jobs with normal spacing; then tighter spacing; then without the
        // secondary lines; then the meters and panels (a closed tile: its numbers) go from tiles one at a time (offline first, then idle, never the
        // machine in focus; a closed working tile keeps its limit and task as a line of text while the card fits with it); only then fewer jobs, the machines out of focus first, each cut shown as "+N more".
        public static CardFit Fit(Snapshot s, bool pinned, float scale, int width, int maxHeight, int focus, bool checking, DateTimeOffset now, string notice)
        {
            return Fit(s, pinned, scale, width, maxHeight, focus, checking, now, notice, null);
        }

        public static CardFit Fit(Snapshot s, bool pinned, float scale, int width, int maxHeight, int focus, bool checking, DateTimeOffset now, string notice, bool[] open)
        {
            return Fit(s, pinned, scale, width, maxHeight, focus, checking, now, notice, open, TileGap * scale / CardZoom);
        }

        public static CardFit Fit(Snapshot s, bool pinned, float scale, int width, int maxHeight, int focus, bool checking, DateTimeOffset now, string notice, bool[] open, float gap)
        {
            int n = s.Machines.Count;
            List<int> shortFirst = new List<int>();
            foreach (string lv in new string[] { "red", "yellow", "green" })
                for (int i = 0; i < n; i++) if (i != focus && s.Machines[i].Level == lv) shortFirst.Add(i);
            for (int i = 0; i < n; i++) if (i != focus && !shortFirst.Contains(i)) shortFirst.Add(i);
            int all = shortFirst.Count;
            List<int[]> steps = new List<int[]>();   // { tight, lean, cap of the others, cap of the focused machine, short tiles }
            steps.Add(new int[] { 0, 0, 99, 99, 0 }); steps.Add(new int[] { 1, 0, 99, 99, 0 }); steps.Add(new int[] { 1, 1, 99, 99, 0 });
            for (int k = 1; k <= all + 1; k++) steps.Add(new int[] { 1, 1, 99, 99, k });   // all + 1: without that line of text too, and a reason on 1 line
            foreach (int c in new int[] { 8, 6, 4, 3, 2, 1, 0 }) steps.Add(new int[] { 1, 1, c, focus >= 0 ? 99 : c, all + 1 });
            if (focus >= 0) foreach (int c in new int[] { 8, 6, 4, 3, 2, 1, 0 }) steps.Add(new int[] { 1, 1, 0, c, all + 1 });
            CardFit fit = null; List<List<string[]>> parts = AllParts(s);
            int baseCols = Columns(width, scale);
            int[] colTries = s.Register != null && baseCols == 2 && width / scale >= 1000 ? new int[] { 2, 3 } : new int[] { baseCols };
            foreach (int tryCols in colTries)
            {
                foreach (int[] st in steps)
                {
                    fit = new CardFit(); fit.Tight = st[0] == 1; fit.Lean = st[1] == 1; fit.Open = open; fit.Gap = gap;
                    fit.Caps = new int[n];
                    for (int i = 0; i < fit.Caps.Length; i++) fit.Caps[i] = i == focus ? st[3] : st[2];
                    fit.Bare = new bool[n];
                    for (int k = 0; k < Math.Min(st[4], all); k++) fit.Bare[shortFirst[k]] = true;
                    fit.Rows = CardRows(s, fit.Caps, fit.Lean, fit.Bare, open, pinned, focus, checking, now, notice);
                    if (st[4] > all) { fit.Rows.RemoveAll(r => r.Numbers); foreach (Row r in fit.Rows) if (r.Own != null) r.Wrap = 1; }
                    List<Row> top = new List<Row>(), bottom = new List<Row>(); List<Tile> tiles = new List<Tile>();
                    Split(fit.Rows, top, tiles, bottom); Sign(tiles, parts);
                    Grid g = Metrics(width, scale, fit.Tight, gap, tryCols);
                    fit.Columns = g.Cols;
                    fit.Height = (int)Math.Ceiling(Layout(top, tiles, bottom, width, scale, fit.Tight, g, s.Register));
                    fit.Cut = 0;
                    for (int i = 0; i < s.Machines.Count; i++) fit.Cut += Math.Max(0, s.Machines[i].JobsNow.Count - fit.Caps[i]);
                    if (fit.Height <= maxHeight) break;
                }
                if (fit.Height <= maxHeight) break;
            }
            // Jobs were cut: give the room left back, 1 job at a time, the focused machine first.
            if (fit.Cut > 0 && fit.Height <= maxHeight)
            {
                List<int> order = new List<int>();
                if (focus >= 0 && focus < s.Machines.Count) order.Add(focus);
                for (int i = 0; i < s.Machines.Count; i++) if (i != focus) order.Add(i);
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    foreach (int i in order)
                    {
                        if (fit.Caps[i] >= s.Machines[i].JobsNow.Count) continue;
                        int[] caps = (int[])fit.Caps.Clone(); caps[i]++;
                        List<Row> rows = CardRows(s, caps, fit.Lean, fit.Bare, open, pinned, focus, checking, now, notice);
                        List<Row> top = new List<Row>(), bottom = new List<Row>(); List<Tile> tiles = new List<Tile>();
                        Split(rows, top, tiles, bottom); Sign(tiles, parts);
                        int h = (int)Math.Ceiling(Layout(top, tiles, bottom, width, scale, fit.Tight, Metrics(width, scale, fit.Tight, gap, fit.Columns), s.Register));
                        if (h > maxHeight) continue;
                        fit.Caps = caps; fit.Rows = rows; fit.Height = h; fit.Cut--; grew = true;
                    }
                }
            }
            // Every open tile fits whole with room to spare: open tiles also take the extended view's lines, the
            // machine in focus first, then working, then idle machines, each kept only while the card still fits.
            fit.Rich = new bool[n];
            if (open != null && fit.Cut == 0 && !fit.Tight && fit.Height <= maxHeight)
            {
                List<int> order = new List<int>();
                if (focus >= 0 && focus < n) order.Add(focus);
                foreach (string lv in new string[] { "green", "yellow" })
                    for (int i = 0; i < n; i++) if (i != focus && s.Machines[i].Level == lv) order.Add(i);
                foreach (int i in order)
                {
                    if (i >= open.Length || !open[i] || fit.Bare[i]) continue;
                    bool[] rich = (bool[])fit.Rich.Clone(); rich[i] = true;
                    List<Row> rows = CardRows(s, fit.Caps, fit.Lean, fit.Bare, open, rich, pinned, focus, checking, now, notice);
                    List<Row> top = new List<Row>(), bottom = new List<Row>(); List<Tile> tiles = new List<Tile>();
                    Split(rows, top, tiles, bottom); Sign(tiles, parts);
                    int h = (int)Math.Ceiling(Layout(top, tiles, bottom, width, scale, fit.Tight, Metrics(width, scale, fit.Tight, gap, fit.Columns), s.Register));
                    if (h > maxHeight) continue;
                    fit.Rich = rich; fit.Rows = rows; fit.Height = h;
                }
            }
            return fit;
        }

        // One machine's tile in the grid: its rows (without tstart/tend), where it is drawn and whether it is in focus.
        sealed class Tile { public Machine M; public string Level = ""; public bool Focus; public List<Row> Rows = new List<Row>(); public RectangleF Rect; }

        // The flat rows split into the rows above the tiles, the tiles and the rows below them (the grid sets the gaps).
        static void Split(List<Row> rows, List<Row> top, List<Tile> tiles, List<Row> bottom)
        {
            Tile cur = null; bool any = false;
            foreach (Row r in rows)
            {
                if (r.Kind == "tstart") { cur = new Tile(); cur.M = r.M; cur.Level = r.Level; cur.Focus = r.Muted; any = true; continue; }
                if (r.Kind == "tend") { if (cur != null) tiles.Add(cur); cur = null; continue; }
                if (cur != null) cur.Rows.Add(r);
                else if (r.Kind == "gap" || r.Kind == "strip") continue;
                else (any ? bottom : top).Add(r);
            }
        }

        // The grid's spacing in pixels: 16 DIP between tiles always; tight (the short-screen spacing) only trims the
        // gaps between sections and inside the tiles.
        sealed class Grid { public int Cols; public float Pad, ColGap, RowGap, SecGap, TilePadT, TilePadB, TileW; }

        // 16 px between the tiles at 100 % (the card and the extended view are drawn CardZoom larger; the gap is not).
        public const float TileGap = 16;

        static Grid Metrics(int w, float scale, bool tight) { return Metrics(w, scale, tight, TileGap * scale / CardZoom); }

        // gap: the space between tiles in pixels, kept at 16 DIP when FillZoom draws the content larger.
        static Grid Metrics(int w, float scale, bool tight, float gap) { return Metrics(w, scale, tight, gap, Columns(w, scale)); }

        static Grid Metrics(int w, float scale, bool tight, float gap, int cols)
        {
            Grid g = new Grid(); g.Cols = Math.Max(1, cols);
            g.Pad = R(16 * scale); g.ColGap = gap; g.RowGap = gap; g.SecGap = (tight ? 8 : 16) * scale;
            g.TilePadT = (tight ? 4 : 8) * scale; g.TilePadB = (tight ? 4 : 8) * scale;
            g.TileW = (w - 2 * g.Pad - (g.Cols - 1) * g.ColGap) / g.Cols;
            return g;
        }

        // The text span inside a tile: 12 DIP in from each edge.
        static float Inner(Grid g, float scale) { return g.TileW - 24 * scale; }

        static int PerLine(float span, float slot, int n) { return Math.Max(1, Math.Min(Math.Max(1, n), (int)(span / slot))); }
        static int Lines(int n, int per) { return Math.Max(1, (n + per - 1) / per); }
        const float GaugeSlot = 96, LimitsTwo = 300;

        // Each machine's parts: what its tile says when it is open with every line.
        static List<List<string[]>> AllParts(Snapshot s)
        {
            List<Row> top = new List<Row>(), bottom = new List<Row>(); List<Tile> tiles = new List<Tile>();
            Split(CardRows(s, s.Machines.ConvertAll(m => 99).ToArray(), false, null, null, s.Machines.ConvertAll(m => true).ToArray(), false, -1, false, s.At, ""), top, tiles, bottom);
            return tiles.ConvertAll(t => { t.Rows.Add(Summary(t.M)); return Says(t.M, t.Rows); });
        }

        // The sign of what each tile leaves out hangs on the line under its name (FitParts), 1 for all of it, and names each part.
        static void Sign(List<Tile> tiles, List<List<string[]>> all)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                Row head = tiles[i].Rows.Find(r => r.Kind == "head"), line = tiles[i].Rows.Find(r => r.Parts != null); if (head == null || line == null) continue;
                List<string[]> said = Says(tiles[i].M, tiles[i].Rows);
                line.More = all[i].FindAll(p => !said.Exists(q => q[0] == p[0]) && !head.Right.Contains(p[1])).ConvertAll(p => p[1]);
            }
        }

        // What a tile's rows say below its head, each part { what it is, its words }: the same part has the same name in every row that can
        // show it. A value nobody read is a part too ("CI: unknown").
        static List<string[]> Says(Machine m, List<Row> rows)
        {
            List<string[]> l = new List<string[]>(); List<FeedJob> jobs = m.JobsNow; string sect = "";
            Action<string, string> add = (what, words) => { if (!l.Exists(p => p[0] == what)) l.Add(new string[] { what, words }); };
            Action<string, string> value = (label, words) =>
            {
                string what = label.Split(' ')[0].ToLowerInvariant(); int disks = m.Disks.Count;
                if (what == "task" || what == "jobs") { for (int i = 0; i < jobs.Count; i++) add("job " + i, JobName(jobs[i])); if (jobs.Count == 0) add("jobs", "Running jobs: " + m.JobsText); }   // its "+1" names the others
                else if (disks > 1 && (what == "disk" || what == "disks" || what == "fullest"))   // each disk is a part: "Disk 2" is 1 of them, "fullest disk 80%" the one it shows, "Disks" and "disk" all
                {
                    double? most = MachineFilter.Disk(m); int no, at = what == "fullest" ? m.Disks.FindIndex(d => d != null && d.Length > 1 && d[0] / d[1] * 100 == most) : label.Length > 5 && int.TryParse(label.Substring(5), out no) ? no - 1 : -1;
                    for (int i = 0; i < disks; i++) if (at < 0 || at == i) add("disk " + i, words);
                }
                else add(Array.IndexOf(new string[] { "cpu", "ram", "disk", "battery", "5-hour", "pace", "pool", "docker", "ci" }, what) >= 0 ? what : words, words);
            };
            foreach (Row r in rows)
            {
                foreach (string[] c in r.Cells) value(c[0], c[0] + (r.Kind == "kv" ? ": " : " ") + c[1] + (r.Kind == "bars" ? c[3] : ""));
                if (r.Kind == "sect") sect = r.Left;
                if (r.Kind == "warn") add(r.Left, r.Left);
                else if (r.Kind == "text" && r.Parts != null) foreach (string t in r.Parts)
                {
                    string u = t == NoReading ? (m.IsAndroid ? "battery" : "CPU") + ", RAM and disk: " + NoReading : t; int none = u.IndexOf(": " + NoReading, StringComparison.Ordinal);
                    if (m.Problems.Contains(t)) add(t, t); else if (none < 0) value(t, t);
                    else foreach (string n in u.Substring(0, none).Split(new string[] { ", ", " and " }, StringSplitOptions.None)) value(n, n + ": " + NoReading);   // "CPU, RAM and disk: no reading" is 3 parts
                }
                else if (r.Kind == "text" && r.Own == null) add(r.Left.StartsWith("Containers:", StringComparison.Ordinal) ? "containers" : r.Left.StartsWith("Claude limits:", StringComparison.Ordinal) ? "5-hour" : r.Left, r.Left);
                else if (r.Kind == "sess" && sect == "Work-hours runs") add(r.Left, r.Left + " · " + r.Right);
                else if (r.Kind == "sect" && sect == "Running jobs") { value("Jobs", ""); if (m.Headless > 0) add("runs", N(m.Headless.Value, "claude -p run", "claude -p runs")); }
                else if (r.Kind == "sect" && sect == "Containers") add("containers", "Containers: " + string.Join(", ", m.Work.Containers.ConvertAll(c => c == null || c.Length == 0 ? "" : c[0]).ToArray()));
                else if (r.Kind == "sect" && sect.StartsWith("Uptime", StringComparison.Ordinal)) add("bars", sect + ": " + r.Right);
            }
            return l;
        }

        // The space above a tile row that starts a group (the meters, the Docker and CI panels, the limits, the sessions):
        // 8 DIP, twice the gap inside a group, so the groups read apart; none on a tight card.
        static float Lead(Row r, float scale, bool tight)
        {
            if (tight) return 0;
            return r.Kind == "bars" || r.Kind == "kv" || r.Kind == "lims" || r.Kind == "sect" ? 8 * scale : 0;
        }

        // A row's height in the grid: rows of cells wrap to the span's width.
        static int RowH(Row r, float span, float scale, bool tight)
        {
            switch (r.Kind)
            {
                case "bars": return Lines(r.Cells.Count, PerLine(span + 16 * scale, GaugeSlot * scale, r.Cells.Count)) * R((tight ? 32 : 36) * scale);
                case "kv": return KvLines(r.Cells, span, scale) * R(KvLineH(scale));
                case "lims": return Lines(r.Cells.Count, span >= LimitsTwo * scale ? 2 : 1) * R((tight ? 50 : 60) * scale);
                case "title": return R(36 * scale) + (r.Level == "chips" && !ChipsBeside(r, span, scale) ? ChipLines(r.Cells, span, scale) * R(30 * scale) : 0);
                case "head": return R((tight ? 30 : 36) * scale);
                case "sect": return R((tight ? 26 : 30) * scale);
                case "alert": return Height(r.Right.Length > 0 ? "foot" : "alert", scale);
                default: return Height(r.Kind, scale) + (WrapLines(r, span, scale) - 1) * LineStep(scale);
            }
        }

        // A wrapping row (Row.Wrap, issue 162): each line after the first adds 1 line of the text font (Segoe UI's line
        // spacing, 1.33 em) to the row's height; the first line keeps the row's own height, its dot and its right text.
        internal static int LineStep(float scale) { return (int)Math.Ceiling(TextPx * scale * 1.33f); }

        // The width a wrapping row's words get, the same in RowH and DrawRow: span runs from the tile's text left (cx) to
        // its right. A problem's callout keeps 28 DIP for its band, mark and padding; a "sess" row 14 for its dot; an icon
        // 20; and the right text its measured width, at most a third of the row.
        static float WrapWidth(Graphics g, Row r, float span, Font f, float scale)
        {
            if (r.Kind == "warn") return span - 28 * scale;
            float x = 2 * scale + (r.Kind == "sess" ? 12 * scale : 0) + (r.Icon.Length > 0 ? 20 * scale : 0);
            float rw = r.Right.Length > 0 ? Math.Min((span - 2 * scale) * 0.34f, g.MeasureString(r.Right, f).Width + 4 * scale) : 0;
            return span - x - rw;
        }

        internal static StringFormat WrapFormat()
        {
            return new StringFormat(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord, LineAlignment = StringAlignment.Near };
        }

        // A wrapping text with its line breaks put only at spaces (issue 162): GDI+ also breaks after a hyphen, which cut
        // "redis-queue" into "redis" and a next line starting "-queue". Each line takes the most words that fit in w; a
        // word wider than w keeps its own line, where GDI+ breaks it as before.
        internal static string WrapText(Graphics g, string text, Font f, float w)
        {
            text = (text ?? "").Replace(NoReading, NoReading.Replace(' ', '\u00A0'));   // stays in 1 piece
            int sp = text.LastIndexOf(' '); if (sp > 0 && (text.EndsWith(" …", StringComparison.Ordinal) || text.EndsWith(" more", StringComparison.Ordinal))) text = text.Substring(0, sp) + '\u00A0' + text.Substring(sp + 1);   // and so does the sign
            if (text.IndexOf('-') < 0 || w <= 0) return text;
            StringBuilder sb = new StringBuilder(); string line = "";
            using (StringFormat nf = new StringFormat(StringFormatFlags.NoWrap))
                foreach (string word in text.Split(' '))
                {
                    string cand = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && g.MeasureString(cand, f, new SizeF(100000f, 1000f), nf).Width > w - 1)
                    { sb.Append(line).Append('\n'); line = word; }
                    else line = cand;
                }
            return sb.Append(line).ToString();
        }

        // The lines a wrapping row's words are drawn in at this width, joined by " / " (test-ux checks the breaks).
        internal static string WrapPreview(Row r, float span, float scale)
        {
            List<string> lines = new List<string>();
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font f = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat lf = new StringFormat(StringFormatFlags.LineLimit))
            {
                Setup(g);
                float w = WrapWidth(g, r, span, f, scale), lh = f.GetHeight(g);
                string text = WrapText(g, r.Left, f, w);
                // Each character's line from where GDI+ lays it out (32 ranges per call, its limit); a space adds to its line.
                lf.FormatFlags = 0;
                StringBuilder cur = new StringBuilder(); float lastY = float.NaN;
                for (int i = 0; i < text.Length; i += 32)
                {
                    int k = Math.Min(32, text.Length - i);
                    CharacterRange[] cr = new CharacterRange[k];
                    for (int j = 0; j < k; j++) cr[j] = new CharacterRange(i + j, 1);
                    lf.SetMeasurableCharacterRanges(cr);
                    Region[] rg = g.MeasureCharacterRanges(text, f, new RectangleF(0, 0, w, 100000f), lf);
                    for (int j = 0; j < k; j++)
                    {
                        RectangleF b = rg[j].GetBounds(g); rg[j].Dispose();
                        char c = text[i + j];
                        if (c == '\r' || c == '\n') continue;
                        if (b.Width > 0 && !float.IsNaN(lastY) && b.Y > lastY + lh / 2) { lines.Add(cur.ToString().Trim()); cur.Length = 0; }
                        if (b.Width > 0) lastY = b.Y;
                        cur.Append(c);
                    }
                }
                if (cur.Length > 0) lines.Add(cur.ToString().Trim());
            }
            return string.Join(" / ", lines.ToArray());
        }

        // A head row's widths: its state word and reason, their chips' and texts' sizes, and the room that the name, the score and
        // the state leave (below 0: the name ends in "…").
        sealed class HeadFit { public string Word = "", Why = "", Beat = ""; public float Chip, Name, Score, BeatW, WhyW, Room; }
        static HeadFit MeasureHead(Graphics g, Row r, float span, Font nf, Font chf, Font f, float scale)
        {
            HeadFit h = new HeadFit(); string st = r.Right; int dot = st.IndexOf(" · ", StringComparison.Ordinal);
            h.Word = dot > 0 ? st.Substring(0, dot) : st; h.Why = dot > 0 ? st.Substring(dot + 3) : ""; h.Beat = r.M == null ? "" : r.M.HbBadge ?? "";
            if (h.Word.Length > 0) h.Word = char.ToUpper(h.Word[0]) + h.Word.Substring(1);
            h.Chip = g.MeasureString(h.Word, chf).Width + 27 * scale; h.Name = g.MeasureString(r.Left, nf).Width + 2;
            h.Score = r.Score.Length == 0 ? 0 : g.MeasureString(r.Score, f).Width + 14 * scale;
            h.BeatW = h.Beat.Length == 0 ? 0 : g.MeasureString(h.Beat, f).Width; h.WhyW = h.Why.Length == 0 ? 0 : g.MeasureString(h.Why, f).Width + 2 * scale;
            h.Room = span - h.Chip - 46 * scale - h.Name - (h.Score > 0 ? h.Score + 6 * scale : 0);   // 46: the mark and the 2 gaps
            return h;
        }

        // Decides what a tile's head has room for beside the name, the score and the state: the heartbeat's words, then the reason.
        // What has none stands whole in the line under it (the system's name may give way), or, when that is full too, in its own.
        static void Settle(List<Row> rows, float span, float scale)
        {
            int at = rows.FindIndex(r => r.Kind == "head" && r.M != null); if (at < 0) return;
            rows.RemoveAll(r => r.Own == null && r.Moved != null);
            Row head = rows[at], sub = at + 1 < rows.Count && rows[at + 1].Own != null ? rows[at + 1] : null;
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font nf = new Font("Segoe UI Semibold", NamePx * scale, FontStyle.Regular, GraphicsUnit.Pixel)) using (Font chf = new Font("Segoe UI Semibold", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font f = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Setup(g); HeadFit h = MeasureHead(g, head, span, nf, chf, f, scale); float gap = 6 * scale, room = h.Room; List<string> out1 = new List<string>();
                head.Beat = h.BeatW == 0 ? 0 : h.BeatW + 14 * scale + gap <= room ? 2 : h.BeatW + gap <= room ? 1 : 0;
                if (head.Beat > 0) room -= h.BeatW + (head.Beat == 2 ? 14 * scale : 0) + gap; else if (h.BeatW > 0) out1.Add(h.Beat);
                head.Why = h.WhyW > 0 && h.WhyW + gap <= room; if (h.WhyW > 0 && !head.Why) out1.Add(h.Why);
                if (sub == null)   // offline: its line says when it was last seen, and its sign names what found no room
                {
                    Row line = at + 1 < rows.Count ? rows[at + 1] : head; line.More.RemoveAll(t => t == h.Beat || t == h.Why); line.More.AddRange(out1); return;
                }
                sub.Moved = new List<string>();
                List<string> own = sub.Own.GetRange(0, Math.Min(sub.Fixed, sub.Own.Count)), tail = sub.Own.GetRange(own.Count, sub.Own.Count - own.Count), rest = new List<string>();
                Func<int, string, bool> fits = (from, more) => g.MeasureString((from > 0 ? "… " : "") + string.Join(" · ", own.GetRange(from, own.Count - from).ToArray()) + " · " + more + (from == 0 && tail.Count + sub.More.Count > 0 ? " …" : ""), f).Width <= span - 2 * scale;
                // The system's name gives way only where everything has room then.
                bool all = out1.Count > 0 && own.Count > 1 && own[0] == head.M.Os && fits(1, string.Join(" · ", out1.ToArray()));
                foreach (string t in out1) if (all || rest.Count == 0 && fits(0, t)) { own.Add(t); sub.Moved.Add(t); } else rest.Add(t);
                sub.Keep = own.Count; own.AddRange(tail); sub.Parts = own; sub.Left = string.Join(" · ", own.ToArray());
                Row why = at + 2 < rows.Count && rows[at + 2].Own != null ? rows[at + 2] : null;   // the reason's line takes them, else a line of their own
                if (why != null) { why.Moved = rest; why.Parts = new List<string>(why.Own); why.Parts.AddRange(rest); why.Keep = why.Parts.Count; why.Left = string.Join(" · ", why.Parts.ToArray()); }
                else if (rest.Count > 0) rows.Insert(at + 2, new Row("text", string.Join(" · ", rest.ToArray()), "") { Muted = true, Parts = rest, Keep = rest.Count, Wrap = 2, Moved = rest });
            }
        }

        // How many lines a wrapping row's words take at this width, at most its Wrap; 1 for every other row.
        static readonly Dictionary<string, int> wrapCache = new Dictionary<string, int>();
        internal static int WrapLines(Row r, float span, float scale)
        {
            if (r.Wrap < 2 || r.Left.Length == 0 || (r.Kind != "text" && r.Kind != "sess" && r.Kind != "warn")) return 1;
            string text = r.Left + (r.More.Count > 0 ? " …" : "");   // with its sign; "+3 more" never takes a line of its own
            string key = r.Kind + "|" + r.Wrap + "|" + r.Icon.Length + "|" + r.Right + "|" + span.ToString("0.0", CultureInfo.InvariantCulture) + "|" + scale.ToString("0.000", CultureInfo.InvariantCulture) + "|" + text;
            int n;
            lock (wrapCache) if (wrapCache.TryGetValue(key, out n)) return n;
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font f = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat wf = WrapFormat())
            {
                Setup(g);
                float w = WrapWidth(g, r, span, f, scale);
                if (w < 24 * scale) n = 1;
                else
                {
                    float h = g.MeasureString(WrapText(g, text, f, w), f, new SizeF(w, 100000f), wf).Height, lh = f.GetHeight(g);
                    n = Math.Max(1, Math.Min(r.Wrap, (int)Math.Ceiling(h / lh - 0.25f)));
                }
            }
            lock (wrapCache) { if (wrapCache.Count > 2000) wrapCache.Clear(); wrapCache[key] = n; }
            return n;
        }

        // The header chips: the state mark, the text and their padding; they sit beside the title and its verdict when
        // they fit, else on lines of their own under it.
        const float ChipPad = 26, ChipGap = 6;
        static int ChipLines(List<string[]> cells, float span, float scale)
        {
            int lines = 1; float x = 0;
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font chf = new Font("Segoe UI Semibold", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Setup(g);
                foreach (string[] c in cells) { float cw = ChipW(g, c[1], chf, scale); if (x > 0 && x + cw > span) { lines++; x = 0; } x += cw + ChipGap * scale; }
            }
            return lines;
        }
        static float ChipsWidth(List<string[]> cells, float scale)
        {
            float x = 0;
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font chf = new Font("Segoe UI Semibold", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Setup(g);
                foreach (string[] c in cells) x += ChipW(g, c[1], chf, scale) + ChipGap * scale;
            }
            return Math.Max(0, x - ChipGap * scale);
        }
        static float ChipW(Graphics g, string t, Font f, float scale) { return g.MeasureString(t, f).Width + ChipPad * scale; }

        // The title and its verdict: the title, a gap, the verdict's icon and its words.
        static float HeadWidth(Row r, float scale)
        {
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font tf = new Font("Segoe UI Semibold", TitlePx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font hf = new Font("Segoe UI Semibold", HeroPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Setup(g);
                float w = g.MeasureString(r.Left, tf).Width;
                if (r.Hero.Length > 0) w += HeroGap * scale + g.MeasureString(r.Hero, hf).Width;
                return w;
            }
        }
        const float HeroGap = 52;   // from the title to the verdict's words: 14 of space, the chip's 10 of padding, the 20 DIP icon and 8 more
        public const float HeroPx = 18f;   // the verdict: between the title (20) and the tile names (16), the line to read first

        // The facts row: each panel is its icon, label and value side by side; panels flow onto more lines when they
        // don't fit.
        static float KvLineH(float scale) { return 28 * scale; }
        const float KvIcon = 16, KvExtra = 40;   // the icon's size; the icon, padding and gaps around the label and value
        static float[] KvWidths(Graphics g, List<string[]> cells, Font lf, Font vf, float scale)
        {
            float[] ws = new float[cells.Count];
            for (int i = 0; i < ws.Length; i++) ws[i] = g.MeasureString(cells[i][0], lf).Width + g.MeasureString(cells[i][1], vf).Width + KvExtra * scale;
            return ws;
        }
        static int KvLines(List<string[]> cells, float span, float scale)
        {
            float[] ws;
            using (Bitmap probe = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(probe))
            using (Font lf = new Font("Segoe UI", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font vf = new Font("Segoe UI Semibold", TextPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            { Setup(g); ws = KvWidths(g, cells, lf, vf, scale); }
            int lines = 1; float x = 0, gap = 6 * scale, room = span + 8 * scale;
            for (int i = 0; i < ws.Length; i++)
            {
                if (x > 0 && x + ws[i] > room) { lines++; x = 0; }
                x += ws[i] + gap;
            }
            return lines;
        }
        static bool ChipsBeside(Row r, float span, float scale) { return ChipsWidth(r.Cells, scale) <= span - HeadWidth(r, scale) - 24 * scale; }

        // Which column each tile goes in, keeping the machines' order down each column: the split with the shortest
        // tallest column, so no column leaves a hole taller than a tile (tried in full for up to 9 tiles, otherwise each
        // tile into the shortest column). Any machine may start a column.
        internal static int[] Balance(float[] hs, int cols, float gap)
        {
            int n = hs.Length; int[] best = new int[n];
            if (cols <= 1 || n == 0) return best;
            if (n > 9)
            {
                float[] y = new float[cols];
                for (int k = 0; k < n; k++) { int c = 0; for (int i = 1; i < cols; i++) if (y[i] < y[c] - 0.5f) c = i; best[k] = c; y[c] += hs[k] + gap; }
                return best;
            }
            int total = 1; for (int k = 0; k < n; k++) total *= cols;
            float bestH = float.MaxValue; int[] cur = new int[n];
            for (int code = 0; code < total; code++)
            {
                int v = code; float[] y = new float[cols]; bool ok = cur.Length == n;
                for (int k = 0; k < n; k++) { cur[k] = v % cols; v /= cols; y[cur[k]] += hs[k] + gap; }
                // Columns fill from the left: no empty column before a used one, and machine 1 starts the first.
                for (int i = 1; i < cols && ok; i++) if (y[i] > 0 && y[i - 1] == 0) ok = false;
                if (!ok || cur[0] != 0) continue;
                float h = 0; foreach (float c in y) h = Math.Max(h, c);
                if (h < bestH - 0.5f) { bestH = h; Array.Copy(cur, best, n); }
            }
            return best;
        }

        // One device-kind group heading band above its tiles on a grouped hover card (issue 232).
        sealed class GroupBand { public string Heading = "", Label = "", Count = ""; public RectangleF Rect; }

        // Places the tiles (balanced across the columns, grouped by device kind when reg != null) and returns the card's height.
        static float Layout(List<Row> top, List<Tile> tiles, List<Row> bottom, int w, float scale, bool tight, Grid g, DeviceRegister reg)
        {
            return Layout(top, tiles, bottom, w, scale, tight, g, 0, reg, null);
        }

        // fill > 0: the card is that tall; the foot sits at the card's bottom and the room the content leaves stays below
        // the tile columns. Each tile keeps its own height: none is stretched to match a taller neighbour.
        static float Layout(List<Row> top, List<Tile> tiles, List<Row> bottom, int w, float scale, bool tight, Grid g, float fill, DeviceRegister reg, List<GroupBand> bands)
        {
            float span = w - 2 * g.Pad, y = g.Pad;
            foreach (Row r in top) y += RowH(r, span, scale, tight);
            y += g.SecGap;
            float inner = Inner(g, scale);
            foreach (Tile t in tiles) Settle(t.Rows, inner, scale);
            float end = y;
            if (reg == null || tiles.Count == 0)
            {
                float[] colY = new float[g.Cols];
                for (int i = 0; i < g.Cols; i++) colY[i] = y;
                float[] hs = new float[tiles.Count];
                for (int k = 0; k < tiles.Count; k++)
                {
                    hs[k] = g.TilePadT + g.TilePadB;
                    foreach (Row r in tiles[k].Rows) hs[k] += Lead(r, scale, tight) + RowH(r, inner, scale, tight);
                }
                int[] col = Balance(hs, g.Cols, g.RowGap);
                for (int k = 0; k < tiles.Count; k++)
                {
                    int c = col[k];
                    tiles[k].Rect = new RectangleF(g.Pad + c * (g.TileW + g.ColGap), colY[c], g.TileW, hs[k]);
                    colY[c] += hs[k] + g.RowGap;
                }
                foreach (float v in colY) end = Math.Max(end, v);
                if (tiles.Count > 0) end -= g.RowGap;
            }
            else
            {
                List<Machine> ms = new List<Machine>();
                Dictionary<Machine, Tile> byM = new Dictionary<Machine, Tile>();
                foreach (Tile t in tiles) if (t.M != null) { ms.Add(t.M); byM[t.M] = t; }
                List<DeviceGroup> groups = DeviceRegister.Group(ms, reg);
                float rowTop = y, rowBottom = y, bandH = R((tight ? 22 : 26) * scale), bandGap = (tight ? 4 : 6) * scale;
                int usedCols = 0;
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    DeviceGroup dg = groups[gi];
                    List<Tile> gt = new List<Tile>();
                    foreach (Machine m in dg.Machines) { Tile t; if (byM.TryGetValue(m, out t)) gt.Add(t); }
                    int spanCols = Math.Min(g.Cols, Math.Max(1, gt.Count));
                    if (usedCols > 0 && usedCols + spanCols > g.Cols)
                    {
                        rowTop = rowBottom + g.SecGap;
                        rowBottom = rowTop;
                        usedCols = 0;
                    }
                    int startCol = usedCols;
                    float gx = g.Pad + startCol * (g.TileW + g.ColGap);
                    float gw = spanCols * g.TileW + (spanCols - 1) * g.ColGap;
                    if (bands != null)
                        bands.Add(new GroupBand { Heading = dg.Heading, Label = dg.Label, Count = dg.Machines.Count.ToString(CultureInfo.InvariantCulture), Rect = new RectangleF(gx, rowTop, gw, bandH) });
                    float tileTop = rowTop + bandH + bandGap;
                    float[] colY = new float[spanCols];
                    for (int i = 0; i < spanCols; i++) colY[i] = tileTop;
                    float[] hs = new float[gt.Count];
                    for (int k = 0; k < gt.Count; k++)
                    {
                        hs[k] = g.TilePadT + g.TilePadB;
                        foreach (Row r in gt[k].Rows) hs[k] += Lead(r, scale, tight) + RowH(r, inner, scale, tight);
                    }
                    int[] col = Balance(hs, spanCols, g.RowGap);
                    for (int k = 0; k < gt.Count; k++)
                    {
                        int c = startCol + col[k];
                        gt[k].Rect = new RectangleF(g.Pad + c * (g.TileW + g.ColGap), colY[col[k]], g.TileW, hs[k]);
                        colY[col[k]] += hs[k] + g.RowGap;
                    }
                    float gEnd = tileTop;
                    foreach (float v in colY) gEnd = Math.Max(gEnd, v);
                    if (gt.Count > 0) gEnd -= g.RowGap;
                    rowBottom = Math.Max(rowBottom, gEnd);
                    usedCols += spanCols;
                }
                end = rowBottom;
            }
            float foot = g.SecGap + g.Pad;
            foreach (Row r in bottom) foot += RowH(r, span, scale, tight);
            if (fill > end + foot && tiles.Count > 0) end = fill - foot;
            return end + foot;
        }

        // Each tile's drawn height against the height of its rows, on a card of the given size (the self-test's check that
        // no tile is stretched to fill the card).
        internal static List<float[]> TileHeights(Snapshot s, float scale, int w, int h)
        {
            CardFit fit = Fit(s, false, scale, w, h, -1, false, s.At, "");
            List<Row> top = new List<Row>(), bottom = new List<Row>(); List<Tile> tiles = new List<Tile>();
            Split(fit.Rows, top, tiles, bottom);
            Grid gr = Metrics(w, scale, fit.Tight, TileGap * scale / CardZoom, fit.Columns > 0 ? fit.Columns : Columns(w, scale));
            Layout(top, tiles, bottom, w, scale, fit.Tight, gr, h, s.Register, null);
            List<float[]> res = new List<float[]>();
            float inner = Inner(gr, scale);
            foreach (Tile t in tiles)
            {
                float own = gr.TilePadT + gr.TilePadB;
                foreach (Row r in t.Rows) own += Lead(r, scale, fit.Tight) + RowH(r, inner, scale, fit.Tight);
                res.Add(new float[] { t.Rect.Height, own });
            }
            return res;
        }

        // The hover card: a rounded panel with the family gradient, the header, the machine tiles in the grid and the foot.
        static Bitmap PaintGrid(Snapshot s, CardFit fit, int w, int h, bool dark, float scale, out Rectangle button)
        {
            List<Row> top = new List<Row>(), bottom = new List<Row>(); List<Tile> tiles = new List<Tile>();
            Split(fit.Rows, top, tiles, bottom);
            Grid gr = Metrics(w, scale, fit.Tight, fit.Gap >= 0 ? fit.Gap : TileGap * scale / CardZoom, fit.Columns > 0 ? fit.Columns : Columns(w, scale));
            List<GroupBand> bands = new List<GroupBand>();
            Layout(top, tiles, bottom, w, scale, fit.Tight, gr, h, s.Register, bands);
            h = Math.Max(1, h);
            fit.TileRects = new Rectangle[s.Machines.Count];
            fit.GroupHeadings.Clear();
            foreach (Tile t in tiles) { int ti = s.Machines.IndexOf(t.M); if (ti >= 0) fit.TileRects[ti] = Rectangle.Round(t.Rect); }
            string accentLevel = "yellow";
            if (!Rules.HasNoNetwork(s))
            {
                foreach (Machine m in s.Machines) if (m.Level == "green") accentLevel = "green";
                foreach (Machine m in s.Machines) if (m.Level == "red") accentLevel = "red";
            }
            Color accent = Palette.Dot(accentLevel);
            float pad = gr.Pad, span = w - 2 * pad, badge = 26 * scale;
            Bitmap b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                Setup(g); g.Clear(Color.Transparent);
                // The card: the family's top-to-bottom gradient, a faint wash of the accent behind the header, a hairline
                // highlight along the top edge and a thin edge. No shadow outside: the bitmap is exactly the card.
                using (GraphicsPath p = Round(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), 12 * scale))
                {
                    using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(0, -1, w, h + 2), Palette.CardTop(dark), Palette.CardBottom(dark), LinearGradientMode.Vertical)) g.FillPath(br, p);
                    g.SetClip(p);
                    using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(0, 0, w, R(90 * scale)), Palette.Alpha(Palette.Surface(accentLevel, dark), Palette.HeaderWash(dark)), Palette.Alpha(Palette.Surface(accentLevel, dark), 0), LinearGradientMode.Vertical))
                        g.FillRectangle(br, 0, 0, w, R(90 * scale));
                    using (Pen hl = new Pen(dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(255, 255, 255, 255), 1f)) g.DrawLine(hl, 12 * scale, 1.5f, w - 12 * scale, 1.5f);
                    g.ResetClip();
                    using (Pen pen = new Pen(Palette.Edge(dark), 1f)) g.DrawPath(pen, p);
                }
                using (Ctx c = new Ctx(g, s, dark, scale))
                {
                    c.badge = badge; c.cuts = fit.Cuts; c.parts = fit.Parts; fit.Parts.Clear();
                    Action<Row, float, float, float, float> row = delegate(Row r, float x0, float x1, float y0, float rh)
                    {
                        c.cx = x0 + 12 * scale; c.right = x1 - 12 * scale; c.row = new RectangleF(x0, y0, x1 - x0, rh);
                        c.ind = r.Kind == "head" ? c.cx + badge + 10 * scale : c.cx + 2 * scale;
                        DrawRow(c, r, y0, (int)rh);
                    };
                    c.w = w; c.pad = pad;
                    float y = pad;
                    foreach (Row r in top) { float rh = RowH(r, span, scale, fit.Tight); row(r, pad, w - pad, y, rh); y += rh; }
                    foreach (GroupBand gb in bands)
                    {
                        fit.GroupHeadings.Add(gb.Heading);
                        RectangleF r = gb.Rect;
                        float lx = r.X + 4 * scale;
                        float lw = g.MeasureString(gb.Label, c.chf).Width;
                        float cw = g.MeasureString(gb.Count, c.sf).Width + 14 * scale;
                        if (lw + 6 * scale + cw > r.Width - 8 * scale) c.cuts.Add(gb.Heading);
                        g.DrawString(gb.Label, c.chf, c.tb, new RectangleF(lx, r.Y, lw + 2 * scale, r.Height), c.one);
                        float px = lx + lw + 6 * scale, ph = Math.Min(r.Height - 2 * scale, 20 * scale), py = r.Y + (r.Height - ph) / 2f;
                        RectangleF pr = new RectangleF(px, py, cw, ph);
                        Fill(g, Palette.Alpha(Palette.Muted(dark), Palette.TextTint(dark)), pr, ph / 2f);
                        g.DrawString(gb.Count, c.sf, c.mb, pr, c.mid);
                        float lineX = pr.Right + 10 * scale;
                        if (lineX < r.Right - 4 * scale)
                            using (Pen sp = new Pen(Palette.Sep(dark), 1f))
                                g.DrawLine(sp, lineX, r.Y + r.Height / 2f, r.Right - 4 * scale, r.Y + r.Height / 2f);
                    }
                    float inner = Inner(gr, scale);
                    foreach (Tile t in tiles)
                    {
                        RectangleF tr = t.Rect;
                        bool wait = t.M != null && t.M.Unseen; string lv = wait ? "red" : t.Level;   // not checked yet: grey, on the quiet wash of offline
                        Color sc = wait ? Palette.Muted(dark) : Palette.Dot(lv), shadow = Palette.Shadow(dark);
                        // A soft shadow under the tile: 4 widening layers, 2 DIP down.
                        for (int i = 4; i >= 1; i--)
                            using (GraphicsPath sp = Round(new RectangleF(tr.X - i * 0.75f * scale, tr.Y + 2 * scale - i * 0.5f * scale, tr.Width + i * 1.5f * scale, tr.Height + i * 1.25f * scale), (10 + i) * scale))
                            using (SolidBrush sb = new SolidBrush(Palette.Alpha(shadow, shadow.A / 5))) g.FillPath(sb, sp);
                        using (GraphicsPath tp = Round(tr, 12 * scale))
                        {
                            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(tr.X, tr.Y - 1, tr.Width, tr.Height + 2), Palette.TileTop(dark), Palette.TileBottom(dark), LinearGradientMode.Vertical)) g.FillPath(br, tp);
                            g.SetClip(tp);
                            // A soft wash of the state's colour across the tile's head, a highlight on its top edge and the
                            // state rail on its left, fading down.
                            float wash = Math.Min(tr.Height, 60 * scale);
                            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(tr.X, tr.Y - 1, tr.Width, wash + 2), Palette.Alpha(Palette.Surface(lv, dark), Palette.Wash(lv, dark)), Palette.Alpha(Palette.Surface(lv, dark), 0), LinearGradientMode.Vertical))
                                g.FillRectangle(br, tr.X, tr.Y, tr.Width, wash);
                            using (Pen hl = new Pen(dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(255, 255, 255, 255), 1f)) g.DrawLine(hl, tr.X + 12 * scale, tr.Y + 1.5f, tr.Right - 12 * scale, tr.Y + 1.5f);
                            int top0 = lv == "red" ? 190 : 255, bottom0 = lv == "red" ? 90 : 140;
                            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(tr.X, tr.Y - 1, 4 * scale, tr.Height + 2), Palette.Alpha(sc, top0), Palette.Alpha(sc, bottom0), LinearGradientMode.Vertical))
                                g.FillRectangle(br, tr.X, tr.Y, 4 * scale, tr.Height);
                            g.ResetClip();
                            if (t.Focus) using (Pen pen = new Pen(Palette.Alpha(Palette.Link(dark), 220), 1.6f * scale)) g.DrawPath(pen, tp);
                            else using (Pen pen = new Pen(Palette.TileEdge(dark), 1f)) g.DrawPath(pen, tp);
                        }
                        float ty = tr.Y + gr.TilePadT;
                        foreach (Row r in t.Rows) { ty += Lead(r, scale, fit.Tight); float rh = RowH(r, inner, scale, fit.Tight); row(r, tr.X, tr.Right, ty, rh); ty += rh; }
                    }
                    // The foot sits at the card's bottom whatever the tiles' heights.
                    float end = y + gr.SecGap;
                    foreach (Tile t in tiles) end = Math.Max(end, t.Rect.Bottom + gr.SecGap);
                    float footH = gr.Pad; foreach (Row r in bottom) footH += RowH(r, span, scale, fit.Tight);
                    y = Math.Max(end, h - footH);
                    foreach (Row r in bottom) { float rh = RowH(r, span, scale, fit.Tight); row(r, pad, w - pad, y, rh); y += rh; }
                    button = c.button;
                }
            }
            return b;
        }

        // Notes what a drawn line holds: each sign where it stands, the facts the head had no room for, the line itself when it is a fact or a
        // task (kind), its whole text when it is cut (else null) and what its sign stands for. text: before WrapText set its line breaks.
        static void NoteLine(Ctx k, Row r, string kind, string text, string drawn, string whole, Font f, RectangleF box, StringFormat how)
        {
            float end = box.Right;
            Action<string, int, int> spot = (what, at, length) =>
            {
                using (StringFormat sf = new StringFormat(how))
                {
                    sf.SetMeasurableCharacterRanges(new CharacterRange[] { new CharacterRange(at, length) });
                    Region[] g = k.g.MeasureCharacterRanges(drawn, f, box, sf); RectangleF b = g[0].GetBounds(k.g); g[0].Dispose();
                    k.Note(k.m, what, text.Substring(at, length), b, false); if (b.Width > 0) end = Math.Min(end, b.X);
                }
            };
            foreach (Match t in Regex.Matches(text, "…|\\+\\d+ more$" + (r.Tail.Length > 0 ? "|" + Regex.Escape(r.Tail.Trim()) + "(?= |$)" : ""))) spot("sign", t.Index, t.Length);
            string moved = r.Moved == null ? "" : string.Join(" · ", r.Moved.ToArray()); int from = moved.Length > 0 ? text.IndexOf(moved, StringComparison.Ordinal) : -1;
            if (from >= 0) spot("fact", from, moved.Length);
            RectangleF words = new RectangleF(box.X, box.Y, Math.Max(0, end - box.X), box.Height), none = new RectangleF(box.X, box.Y, 0, box.Height);
            if (kind.Length > 0) k.Note(k.m, kind, text, words, false);
            if (whole != null) k.Note(k.m, "line", whole, kind.Length > 0 ? none : words, true);
            if (r.More.Count > 0) k.Note(k.m, "more", string.Join("\n", r.More.ToArray()), none, true);
        }

        // The track of a value that was not read: only an outline, so it never looks like 0%.
        internal static void NoTrack(Graphics g, RectangleF r, bool dark, float scale)
        {
            Outline(g, Palette.Alpha(Palette.Muted(dark), 110), RectangleF.Inflate(r, -0.5f * scale, -0.5f * scale), r.Height / 2, 1f * scale);
        }

        // One row, drawn between the surface's edges in c (the card, or a machine tile in the hover card's grid).
        static void DrawRow(Ctx k, Row r, float y, int rh)
        {
            Graphics g = k.g; Snapshot s = k.s; bool dark = k.dark; float scale = k.scale;
            float w = k.w, pad = k.pad, cx = k.cx, ind = k.ind, right = k.right, badge = k.badge;
            Font tf = k.tf, nf = k.nf, chf = k.chf, f = k.f, sf = k.sf, usf = k.usf, numf = k.numf;
            SolidBrush tb = k.tb, mb = k.mb; StringFormat one = k.one, far = k.far, mid = k.mid;
            Color text = k.text, muted = k.muted;
            switch (r.Kind)
            {
                case "title":
                {
                    if (r.Level == "chips")
                    {
                        // The hover card: the title, then its totals as coloured chips, beside it when they fit.
                        int line = R(36 * scale);
                        float titleW = g.MeasureString(r.Left, tf).Width;
                        g.DrawString(r.Left, tf, tb, new RectangleF(pad, y, titleW + 4, line), one);
                        float cw = 0; List<float> ws = new List<float>();
                        foreach (string[] c0 in r.Cells) { float x0 = ChipW(g, c0[1], chf, scale); ws.Add(x0); cw += x0 + ChipGap * scale; }
                        cw = Math.Max(0, cw - ChipGap * scale);
                        bool beside = rh < line + R(16 * scale);
                        float cx2 = beside ? w - pad - cw : pad, cy = beside ? y + (line - 24 * scale) / 2f : y + line + 1 * scale;
                        // The verdict beside the title, in the worst state's ink with its icon: the one line to read first.
                        if (r.Hero.Length > 0)
                        {
                            float hx = pad + titleW + 14 * scale, hend = (beside ? cx2 - 12 * scale : w - pad);
                            if (hend - hx > 60 * scale)
                            {
                                // An 18 px verdict on a soft chip of its state's surface (slate for red, which never fills a
                                // surface), so it is the first thing read.
                                Color hc = Palette.Ink(r.HeroLevel, dark);
                                using (Font hf = new Font("Segoe UI Semibold", HeroPx * scale, FontStyle.Regular, GraphicsUnit.Pixel))
                                {
                                    float tw = Math.Min(g.MeasureString(r.Hero, hf).Width, hend - hx - 38 * scale);
                                    RectangleF hr = new RectangleF(hx, y + 3 * scale, tw + 38 * scale, line - 6 * scale);
                                    Fill(g, Palette.Alpha(Palette.Surface(r.HeroLevel, dark), Palette.TextTint(dark)), hr, hr.Height / 2);
                                    Icon(g, r.HeroLevel == "green" ? IcOk : r.HeroLevel == "muted" ? IcClock : IcWarn, hc, new RectangleF(hx + 10 * scale, y, 20 * scale, line), 18 * scale);
                                    using (SolidBrush hb = new SolidBrush(hc)) g.DrawString(r.Hero, hf, hb, new RectangleF(hx + 34 * scale, y + 1 * scale, tw + 2 * scale, line), one);
                                }
                            }
                        }
                        for (int i = 0; i < r.Cells.Count; i++)
                        {
                            // Below the title the chips wrap onto more lines on a narrow card.
                            if (!beside && cx2 > pad && cx2 + ws[i] > w - pad) { cx2 = pad; cy += R(30 * scale); }
                            Chip(g, r.Cells[i][1], r.Cells[i][2], new RectangleF(cx2, cy, Math.Min(ws[i], w - pad - cx2), 24 * scale), chf, dark, scale, Quiet(r.Cells[i][0]));
                            cx2 += ws[i] + ChipGap * scale;
                        }
                        break;
                    }
                    g.DrawString(r.Left, tf, tb, new RectangleF(pad, y, w * 0.4f, rh), one);
                    // One count per state, each with its mark, right-aligned.
                    float x = w - pad;
                    string[] lv = new string[] { "red", "yellow", "green" };
                    foreach (string l in lv)
                    {
                        int n = 0;
                        foreach (Machine m in s.Machines) if (m.Level == l) n++;
                        if (n == 0) continue;
                        string t = n + " " + Rules.Word(l);
                        float tw = g.MeasureString(t, f).Width;
                        using (SolidBrush ib = new SolidBrush(l == "green" ? text : Palette.Ink(l, dark))) g.DrawString(t, f, ib, new RectangleF(x - tw, y, tw, rh), far);
                        x -= tw + 1 * scale;
                        Dot(g, l, x - 4 * scale, y + rh / 2f, 8 * scale, scale);
                        x -= 18 * scale;
                    }
                    break;
                }
                case "strip":
                {
                    // One segment per machine, in the pill's order: the fleet in one look.
                    int n = s.Machines.Count; float gapx = 6 * scale, sw = (w - pad * 2 - gapx * (n - 1)) / n;
                    for (int i = 0; i < n; i++)
                        Mark(g, s.Machines[i].Level, new RectangleF(pad + i * (sw + gapx), y + 4 * scale, sw, 5 * scale), scale);
                    break;
                }
                case "head":
                {
                    Machine m = r.M; bool wait = m != null && m.Unseen;
                    Badge(g, m, new RectangleF(cx, y + (rh - badge) / 2f, badge, badge), dark, scale, wait ? muted : (Color?)null);
                    // The state chip and the score are always whole. What is left goes to the name, then to the heartbeat's words, then to
                    // the reason beside the state (Settle); the line below has what found no room.
                    HeadFit hf = MeasureHead(g, r, right - cx, nf, chf, f, scale);
                    // The state chip: the state's mark (glowing, solid or hollow) and its word, on a tint or an outline.
                    Color c = wait ? muted : Palette.Dot(r.Level);
                    float md = 7 * scale, chw = hf.Chip, chh = 22 * scale;
                    RectangleF chip = new RectangleF(right - chw, y + (rh - chh) / 2f, chw, chh);
                    if (r.Level == "red" || wait) Outline(g, Palette.Alpha(c, 200), RectangleF.Inflate(chip, -0.6f * scale, -0.6f * scale), chh / 2, 1.2f * scale);
                    else Fill(g, Palette.Alpha(c, Palette.TextTint(dark)), chip, chh / 2);
                    RectangleF spot = new RectangleF(chip.X + 9 * scale, chip.Y + (chh - md) / 2f, md, md);
                    if (wait) Outline(g, c, RectangleF.Inflate(spot, -0.6f * scale, -0.6f * scale), md / 2, 1.2f * scale); else Mark(g, r.Level, spot, scale);
                    using (SolidBrush cb = new SolidBrush(wait ? muted : Palette.Ink(r.Level, dark))) g.DrawString(hf.Word, chf, cb, new RectangleF(chip.X + md + 12 * scale, chip.Y, chw - md - 16 * scale, chh), one);
                    k.m = m; k.Note(m, "state", hf.Word, chip, false);
                    // Measured with the same (padded) format they are drawn with, so neither gets cut short.
                    float gap = 6 * scale, bh = 18 * scale, by = y + (rh - bh) / 2f, nx = ind - 2 * scale, left = chip.X, nw = hf.Name + Math.Min(0, hf.Room), scw = hf.Score;
                    if (r.Why)
                    {
                        RectangleF wr = new RectangleF(left - gap - hf.WhyW, y, hf.WhyW, rh);
                        g.DrawString(hf.Why, f, mb, wr, far); k.Note(m, "reason", hf.Why, wr, false); left = wr.X;
                    }
                    if (r.Beat > 0)
                    {
                        // The heartbeat badge: a small yellow outline chip, no warning line; where the chip has no room, its words alone.
                        float hbw = hf.BeatW + (r.Beat == 2 ? 14 * scale : 0); RectangleF hb = new RectangleF(left - gap - hbw, by, hbw, bh);
                        if (r.Beat == 2) Outline(g, Palette.Alpha(Palette.Dot("yellow"), 200), hb, bh / 2, 1f * scale);
                        using (SolidBrush yb = new SolidBrush(Palette.Ink("yellow", dark))) g.DrawString(hf.Beat, f, yb, hb, mid);
                        k.Note(m, "badge", hf.Beat, hb, false); left = hb.X;
                    }
                    if (hf.Room < 0) k.cuts.Add(r.Left);
                    g.DrawString(r.Left, nf, tb, new RectangleF(nx, y, nw, rh), one);
                    k.Note(m, "name", r.Left, new RectangleF(ind, y, nw - 2 * scale, rh), hf.Room < 0);
                    float ox = nx + nw + gap;
                    if (scw > 0)
                    {
                        RectangleF sr = new RectangleF(ox, by, scw, bh);
                        ScoreBadge(g, m, r.Score, f, sr, dark, scale);
                        k.Note(m, "score", r.Score, sr, false);
                        ox = sr.Right + gap;
                    }
                    g.DrawString(r.Sub, sf, mb, new RectangleF(ox, y + 1 * scale, Math.Max(0, left - ox - gap), rh), one);
                    break;
                }
                case "meter":
                {
                    float x = ind;
                    Color barC = r.Muted ? Palette.Alpha(muted, 150) : (dark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139));
                    // Typographic measuring and drawing, so the label, bar and value sit at exact gaps.
                    using (StringFormat typo = new StringFormat(StringFormat.GenericTypographic))
                    {
                        typo.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces; typo.LineAlignment = StringAlignment.Center;
                        foreach (Meter mt in Meters(r.M))
                        {
                            float lw = g.MeasureString(mt.Label, sf, PointF.Empty, typo).Width;
                            g.DrawString(mt.Label, sf, mb, new RectangleF(x, y, lw + 2, rh), typo);
                            x += lw + 6 * scale;
                            if (mt.Pct.HasValue)
                            {
                                float bw = 36 * scale, bh = 4 * scale, by = y + (rh - bh) / 2f + 0.5f * scale;
                                Fill(g, Palette.Track(dark), new RectangleF(x, by, bw, bh), bh / 2);
                                double v = Math.Max(0, Math.Min(100, mt.Pct.Value));
                                // Yellow at the problem threshold (RAM and disks; CPU load is never a problem).
                                Color fc = mt.Level == "yellow" && !r.Muted ? Palette.Dot("yellow") : barC;
                                if (v > 0) Fill(g, fc, new RectangleF(x, by, Math.Max(bh, (float)(bw * v / 100)), bh), bh / 2);
                                x += bw + 6 * scale;
                            }
                            float vw = g.MeasureString(mt.Value, f, PointF.Empty, typo).Width;
                            g.DrawString(mt.Value, f, r.Muted ? mb : tb, new RectangleF(x, y, vw + 2, rh), typo);
                            x += vw;
                            if (mt.Suffix.Length > 0) { float xw = g.MeasureString(mt.Suffix, sf, PointF.Empty, typo).Width; g.DrawString(mt.Suffix, sf, mb, new RectangleF(x, y + 0.5f * scale, xw + 2, rh), typo); x += xw; }
                            x += 16 * scale;
                        }
                    }
                    if (r.Right.Length > 0 && x < right) g.DrawString(r.Right, sf, mb, new RectangleF(x - 3 * scale, y + 0.5f * scale, right - x + 3 * scale, rh), one);
                    break;
                }
                case "warn":
                    Callout(g, r.Level, new RectangleF(ind - 6 * scale, y + 2 * scale, right - ind + 6 * scale, rh - 4 * scale), Math.Min(rh, Height("warn", scale)) - 4 * scale, r.Left, f, one, dark, scale);
                    break;
                case "alert":
                    if (r.Right.Length > 0) FootAlert(k, r, y, rh);
                    else Callout(g, r.Level, new RectangleF(pad, y + 2 * scale, w - pad * 2, rh - 6 * scale), r.Left, f, one, dark, scale);
                    break;
                case "foot":
                {
                    float rw = g.MeasureString(r.Right, sf).Width + 4 * scale;
                    g.DrawString(r.Left, sf, mb, new RectangleF(pad, y, w - pad * 2 - rw, rh), one);
                    g.DrawString(r.Right, sf, mb, new RectangleF(w - pad - rw, y, rw, rh), far);
                    break;
                }
                case "bars":
                {
                    // Hardware meters, as many to a line as fit: the label and value over a bar in the metric's colour
                    // (yellow from the full threshold, grey when offline).
                    int n = r.Cells.Count, per = PerLine(right - ind + 16 * scale, GaugeSlot * scale, n);
                    float gapx = 16 * scale, slot = (right - ind - gapx * (per - 1)) / per, lh = rh / (float)Lines(n, per);
                    for (int i = 0; i < n; i++)
                    {
                        string[] c0 = r.Cells[i];
                        float x = ind + (i % per) * (slot + gapx), ly = y + (i / per) * lh;
                        float vw = g.MeasureString(c0[1], f).Width, xw = c0[3].Length > 0 ? g.MeasureString(c0[3], usf).Width : 0;
                        float lw = g.MeasureString(c0[0], sf).Width;
                        if (lw + vw + xw > slot + 4 * scale) xw = 0;   // no room: the total goes first
                        float th = lh - 9 * scale;
                        g.DrawString(c0[0], sf, mb, new RectangleF(x - 2 * scale, ly, Math.Max(1, slot - vw - xw + 4 * scale), th), one);
                        using (SolidBrush vb = new SolidBrush(r.Muted || !r.Pcts[i].HasValue ? muted : c0[2] == "yellow" ? Palette.Ink("yellow", dark) : text))
                            g.DrawString(c0[1], f, vb, new RectangleF(x + slot - vw - xw - 2 * scale, ly, vw + 4 * scale, th), one);
                        if (xw > 0) g.DrawString(c0[3], usf, mb, new RectangleF(x + slot - xw - 2 * scale, ly + 1 * scale, xw + 4 * scale, th), one);
                        float bh = 6 * scale, by = ly + th + 1 * scale;
                        if (!r.Pcts[i].HasValue) NoTrack(g, new RectangleF(x, by, slot, bh), dark, scale);
                        else
                        {
                            Fill(g, Palette.Track(dark), new RectangleF(x, by, slot, bh), bh / 2);
                            // The fill: the metric's colour as a gradient (yellow from the full threshold, grey offline).
                            double v = Math.Max(0, Math.Min(100, r.Pcts[i].Value));
                            Color fc = r.Muted ? Palette.Alpha(muted, 150) : c0[2] == "yellow" ? Palette.Dot("yellow") : Palette.Metric(c0[0].StartsWith("Disk", StringComparison.Ordinal) ? "Disk" : c0[0], dark);
                            if (v > 0) GradientBar(g, fc, new RectangleF(x, by, Math.Max(bh, (float)(slot * v / 100)), bh), bh / 2);
                        }
                    }
                    break;
                }
                case "kv":
                {
                    // Labelled values as small panels in a row, tinted by their state: Docker, CI runners, claude -p runs.
                    float[] ws = KvWidths(g, r.Cells, usf, chf, scale);
                    float gapx = 6 * scale, lh = KvLineH(scale), x = ind - 4 * scale, ly = y, x0 = x;
                    for (int i = 0; i < ws.Length; i++)
                    {
                        string[] c0 = r.Cells[i];
                        if (x > x0 && x + ws[i] > right + 4 * scale) { x = x0; ly += lh; }
                        string lv = r.Muted ? "muted" : c0[2];
                        RectangleF pr = new RectangleF(x, ly + 2 * scale, Math.Min(ws[i], right + 4 * scale - x), lh - 4 * scale);
                        // A rounded panel tinted by its state, with its icon (Docker's box, CI's gears) in the state colour.
                        Fill(g, lv == "muted" ? Palette.Alpha(text, dark ? 12 : 10) : Palette.Alpha(Palette.Surface(lv, dark), Palette.TextTint(dark)), pr, 8 * scale);
                        string ic = c0[0] == "Docker" ? IcDocker : c0[0] == "CI" ? IcRunner : c0[0] == "5-hour" || c0[0] == "Pace" ? IcClock : c0[0] == "Task" || c0[0] == "Jobs" ? IcJobs : "";
                        Color icc = lv == "muted" ? muted : Palette.Ink(lv, dark);
                        if (ic.Length > 0) Icon(g, ic, icc, new RectangleF(pr.X + 6 * scale, pr.Y, KvIcon * scale, pr.Height), 14 * scale);
                        float lx = pr.X + (ic.Length > 0 ? 6 + KvIcon + 6 : 8) * scale;
                        float lw = g.MeasureString(c0[0], usf).Width;
                        g.DrawString(c0[0], usf, mb, new RectangleF(lx, pr.Y, lw + 2, pr.Height), one);
                        // A value that is too long ends at a word; a task keeps its "+1", and its tooltip has the whole title.
                        RectangleF box = new RectangleF(lx + lw, pr.Y, Math.Max(1, pr.Right - lx - lw - 4 * scale), pr.Height); bool task = c0[0] == "Task";
                        string whole = task ? PlanFeed.Known(r.M.JobsNow[0].Title) + r.Tail : c0[1], said = FitParts(new List<string> { c0[1] }, 1, t => g.MeasureString(t, chf).Width <= box.Width, 0, task ? r.Tail : "");
                        using (SolidBrush vb = new SolidBrush(lv == "muted" ? text : Palette.Ink(lv, dark))) g.DrawString(said, chf, vb, box, one);
                        if (task || said != whole) NoteLine(k, task ? r : new Row("kv", "", ""), task ? "task" : "", said, said, said == whole ? null : c0[0] + " " + whole, chf, box, one);
                        x += ws[i] + gapx;
                    }
                    break;
                }
                case "lims":
                {
                    // The Claude Code limits side by side: name, used share in its colour, a bar with 70% and 90% marks, reset.
                    int n = r.Cells.Count, per = right - ind >= LimitsTwo * scale ? 2 : 1, lines = Lines(n, per);
                    float gapx = 8 * scale, slot = (right - ind + 4 * scale - gapx * (per - 1)) / per, lh = rh / (float)lines;
                    // If any reset line is too long for its panel, every panel drops the word "resets", so they stay alike.
                    bool shortReset = false;
                    foreach (string[] cc in r.Cells) if (g.MeasureString(cc[3], usf).Width > slot - 20 * scale) shortReset = true;
                    for (int i = 0; i < n; i++)
                    {
                        string[] c0 = r.Cells[i];
                        Color c = r.Muted ? muted : Palette.Dot(c0[2]), ink = r.Muted ? muted : Palette.Ink(c0[2], dark);
                        RectangleF pr = new RectangleF(ind - 4 * scale + (i % per) * (slot + gapx), y + (i / per) * lh + 2 * scale, slot, lh - 4 * scale);
                        using (GraphicsPath pp = Round(pr, 10 * scale))
                        {
                            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(pr.X - 1, pr.Y, pr.Width + 2, pr.Height), Palette.Alpha(r.Muted ? c : Palette.Surface(c0[2], dark), Palette.PanelTint(dark)), Palette.Alpha(r.Muted ? c : Palette.Surface(c0[2], dark), 10), LinearGradientMode.Horizontal)) g.FillPath(br, pp);
                            g.SetClip(pp); using (SolidBrush br = new SolidBrush(c)) g.FillRectangle(br, pr.X, pr.Y, 3 * scale, pr.Height); g.ResetClip();
                        }
                        // Clock icon and name, the share used in bold tabular digits, a gradient bar with the 70% and 90%
                        // marks and a dot at the current value, then when it resets.
                        float tx = pr.X + 10 * scale, tw = pr.Width - 20 * scale, top = (pr.Height < 50 * scale ? 18 : 20) * scale;
                        float pw = g.MeasureString(c0[1], numf).Width + 2;
                        Icon(g, IcClock, r.Muted ? muted : ink, new RectangleF(tx - 1 * scale, pr.Y + 1 * scale, 16 * scale, top), 13 * scale);
                        g.DrawString(c0[0], chf, tb, new RectangleF(tx + 18 * scale, pr.Y + 1 * scale, tw - pw - 18 * scale, top), one);
                        using (SolidBrush ib = new SolidBrush(ink)) g.DrawString(c0[1], numf, ib, new RectangleF(pr.Right - 10 * scale - pw, pr.Y + 1 * scale, pw, top), far);
                        float bh = 6 * scale, by = pr.Y + top + (pr.Height < 50 * scale ? 2 : 4) * scale;
                        RectangleF track = new RectangleF(tx, by, tw, bh);
                        Fill(g, Palette.Track(dark), track, bh / 2);
                        double used; double.TryParse(c0[4], NumberStyles.Float, CultureInfo.InvariantCulture, out used);
                        float frac = (float)Math.Max(0, Math.Min(1, used / 100));
                        if (frac > 0) GradientBar(g, c, new RectangleF(tx, by, Math.Max(bh, tw * frac), bh), bh / 2);
                        using (Pen tick = new Pen(dark ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(130, 0, 0, 0), 1.4f * scale))
                            foreach (float t in new float[] { 0.7f, 0.9f }) g.DrawLine(tick, tx + tw * t, by - 2 * scale, tx + tw * t, by + bh + 2 * scale);
                        if (frac > 0)
                        {
                            float md = 10 * scale, mx = tx + Math.Max(bh, tw * frac) - md / 2f;
                            Fill(g, dark ? Palette.TileTop(true) : Color.White, new RectangleF(mx, by + bh / 2f - md / 2f, md, md), md / 2);
                            Outline(g, c, new RectangleF(mx + 1 * scale, by + bh / 2f - md / 2f + 1 * scale, md - 2 * scale, md - 2 * scale), md / 2, 2f * scale);
                        }
                        // When the reset line is too long for the panel, drop the word "resets": the clock icon already says it.
                        string rs = c0[3];
                        if (shortReset && rs.StartsWith("resets ")) rs = rs.Substring(7);
                        using (StringFormat nc = new StringFormat(one)) { nc.FormatFlags |= StringFormatFlags.NoClip; g.DrawString(rs, usf, mb, new RectangleF(tx, by + bh, tw, Math.Max(18 * scale, pr.Bottom - by - bh)), nc); }
                    }
                    break;
                }
                case "gap": case "tstart": case "tend":
                    break;
                case "uptime":
                {
                    double?[] d = r.Days; int n = d.Length;
                    float gw = 3 * scale, bw = (right - ind - gw * (n - 1)) / n, top = y + 4 * scale, bh = rh - 27 * scale, bottom = top + bh;
                    float rad = Math.Min(3 * scale, bw / 2);
                    for (int i = 0; i < n; i++)
                    {
                        RectangleF tr = new RectangleF(ind + i * (bw + gw), top, bw, bh);
                        Fill(g, Palette.Track(dark), tr, rad);
                        if (!d[i].HasValue) continue;
                        float fh = Math.Max(3 * scale, (float)(bh * Math.Max(0, Math.Min(1, d[i].Value))));
                        Fill(g, Palette.Dot(UptimeLevel(d[i].Value)), new RectangleF(tr.X, bottom - fh, bw, fh), rad);
                    }
                    RectangleF lr = new RectangleF(ind, bottom + 2 * scale, right - ind, 15 * scale);
                    g.DrawString(r.Left, usf, mb, lr, one);
                    g.DrawString(r.Right, usf, mb, lr, far);
                    break;
                }
                case "sect":
                {
                    // A section label inside a machine's tile, with a hairline above it and its icon before it.
                    using (Pen sp = new Pen(Palette.Sep(dark), 1f)) g.DrawLine(sp, ind, y + 4 * scale, right, y + 4 * scale);
                    float lx = ind - 2 * scale;
                    if (r.Icon.Length > 0) { Icon(g, r.Icon, Palette.Link(dark), new RectangleF(lx, y + 5 * scale, 16 * scale, rh - 5 * scale), 14 * scale); lx += 22 * scale; }
                    float lw = g.MeasureString(r.Left, chf).Width;
                    g.DrawString(r.Left, chf, tb, new RectangleF(lx, y + 5 * scale, lw + 2, rh - 5 * scale), one);
                    if (r.Right.Length > 0) g.DrawString(r.Right, sf, mb, new RectangleF(lx + lw + 4 * scale, y + 5 * scale, Math.Max(0, right - lx - lw - 4 * scale), rh - 5 * scale), one);
                    break;
                }
                case "prompt":
                {
                    // Up to 2 lines, cut with an ellipsis.
                    float x = ind + 24 * scale;
                    using (StringFormat two = new StringFormat() { Trimming = StringTrimming.EllipsisWord, LineAlignment = StringAlignment.Center })
                        g.DrawString(r.Left, sf, mb, new RectangleF(x, y + 1 * scale, right - x, rh - 2 * scale), two);
                    break;
                }
                case "button":
                {
                    // The way into the extended view: a raised pill across the card's foot, ending in a chevron.
                    float bh = 32 * scale, tw = g.MeasureString(r.Left, chf).Width, sw3 = g.MeasureString("· " + r.Right, sf).Width;
                    float bw = tw + sw3 + 56 * scale, bx = (w - bw) / 2, by = y + (rh - bh) / 2;
                    RectangleF br2 = new RectangleF(bx, by, bw, bh);
                    using (GraphicsPath bp = Round(br2, bh / 2))
                    using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(bx, by - 1, bw, bh + 2), Palette.TileTop(dark), Palette.TileBottom(dark), LinearGradientMode.Vertical)) g.FillPath(lg, bp);
                    Outline(g, Palette.Alpha(Palette.Link(dark), dark ? 130 : 120), br2, bh / 2, 1f * scale);
                    g.DrawString(r.Left, chf, tb, new RectangleF(bx + 16 * scale, by, tw + 4, bh), one);
                    g.DrawString("· " + r.Right, sf, mb, new RectangleF(bx + 16 * scale + tw + 2 * scale, by, sw3 + 4 * scale, bh), one);
                    Icon(g, IcChevron, Palette.Link(dark), new RectangleF(br2.Right - 30 * scale, by, 18 * scale, bh), 12 * scale);
                    k.button = Rectangle.Round(br2);
                    break;
                }
                default:
                {
                    float x = r.Kind == "sess" ? ind + 12 * scale : r.Kind == "step" ? ind + 24 * scale : ind;
                    Font font = r.Kind == "step" ? sf : f;
                    // A wrapped row (issue 162): its dot, icon and right text stay on the first line, its words run on.
                    float full = rh;
                    bool wrapped = r.Wrap > 1 && rh > Height(r.Kind, scale);
                    if (wrapped) rh = Height(r.Kind, scale);
                    float bar = r.Kind == "step" && r.Total > 0 ? 36 * scale : 0;
                    float rw = r.Right.Length > 0 ? Math.Min((right - ind) * 0.34f, g.MeasureString(r.Right, sf).Width + 4 * scale) : 0;
                    if (r.Kind == "sess" && r.Level == "muted")
                        Outline(g, Palette.Alpha(muted, 200), new RectangleF(x - 11 * scale, y + rh / 2f - 3 * scale, 6 * scale, 6 * scale), 3 * scale, 1f * scale);
                    else if (r.Kind == "sess" && r.Level.Length > 0) Dot(g, r.Level, x - 8 * scale, y + rh / 2f, 6 * scale, scale);
                    // A text row with an icon (busy runners, Claude limits not read): the icon in the sub-text colour first.
                    if (r.Icon.Length > 0) { Icon(g, r.Icon, muted, new RectangleF(x - 2 * scale, y, 16 * scale, rh), 14 * scale); x += 20 * scale; }
                    string left = r.Kind == "step" && r.Right.Length > 0 ? "→ " + r.Left : r.Left, whole = null;
                    if (r.Parts != null)
                    {
                        // Whole parts only: what does not fit goes from the line's end, or from the end of a task or an offline tile's reason.
                        float room = right - rw - x, span = right - cx; int lines = WrapLines(r, span, scale);
                        Func<string, bool> fits = t => r.Wrap > 1 ? WrapLines(new Row("text", t, "") { Wrap = 99 }, span, scale) <= lines : g.MeasureString(t, font).Width <= room;
                        string all = string.Join(" · ", r.Parts.ToArray());
                        left = FitParts(r.Parts, r.Keep, fits, r.Shorten, r.Tail, r.Tail.Length > 0 ? 0 : r.More.Count);
                        if (!fits(left)) k.cuts.Add(left);
                        if (!left.StartsWith(all, StringComparison.Ordinal) || !fits(left)) whole = all;
                    }
                    using (StringFormat wf = wrapped ? WrapFormat() : new StringFormat(one))
                    {
                        float top = wrapped ? (rh - LineStep(scale)) / 2 : 0;
                        RectangleF box = new RectangleF(x, y + top, right - rw - x - (bar > 0 ? bar + 8 * scale : 0), (wrapped ? full : rh) - top); string drawn = wrapped ? WrapText(g, left, font, box.Width) : left;
                        g.DrawString(drawn, font, r.Muted ? mb : tb, box, wf);
                        if (r.Parts != null || r.More.Count > 0) NoteLine(k, r, r.Numbers ? "fact" : r.Kind == "sess" && r.Parts != null ? "task" : "", left, drawn, whole, font, box, wf);
                    }
                    if (rw > 0 && r.RightLevel.Length > 0)
                        using (SolidBrush lb = new SolidBrush(Palette.Ink(r.RightLevel, dark))) g.DrawString(r.Right, sf, lb, new RectangleF(right - rw, y, rw, rh), far);
                    else if (rw > 0) g.DrawString(r.Right, sf, mb, new RectangleF(right - rw, y, rw, rh), far);
                    if (bar > 0)
                    {
                        // The task list's progress as a green gradient bar before its "k/n done".
                        float bh = 5 * scale, bx = right - rw - bar - 4 * scale, by = y + (rh - bh) / 2f;
                        Fill(g, Palette.Track(dark), new RectangleF(bx, by, bar, bh), bh / 2);
                        float frac = Math.Max(0, Math.Min(1, r.Done / (float)r.Total));
                        if (frac > 0) GradientBar(g, Palette.Dot("green"), new RectangleF(bx, by, Math.Max(bh, bar * frac), bh), bh / 2);
                    }
                    break;
                }
            }
        }
    }

    // ------------------------------------------------------------------ settings (dragged position, refresh interval)
    internal sealed class Settings
    {
        public int OffsetFromRight = -1;   // DIP from the taskbar's right edge; -1 = automatic (left of the other pills)
        public int IntervalSec = 60;       // seconds between rounds: one of Collector.IntervalChoices
        // The same defaults as the AI usage widgets: alerts on, a pill on every taskbar, the full pill.
        public bool Compact;               // the compact pill: state dots only, no machine codes
        public bool AllTaskbars = true;    // a pill on each other monitor's taskbar too
        public bool Alerts = true;         // a Windows notification when a machine stays offline
        public int AlertAfterMin = 10;     // minutes offline before the alert: one of OfflineAlerts.AfterChoices
        public long SnoozeUntil;           // Unix seconds; alerts wait until then (0 = not snoozed)
        // The all-machines list's search, filters and sort (as the CI widget's view.* lines).
        public string ViewSearch = "", ViewState = "", ViewOs = "", ViewSort = "";
        static string FilePath { get { return Path.Combine(Log.Dir, "settings.txt"); } }
        public string Path2 = "";   // where Save writes; empty = the data folder's settings.txt
        static string[] Lines(string text) { return text.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.None); }
        public static Settings Load() { return Load(FilePath); }
        public static Settings Load(string path)
        {
            Settings s;
            if (!File.Exists(path)) s = new Settings();
            else
                try { s = Parse(Lines(Log.ReadShared(path))); }
                catch (Exception e)
                {
                    // The file is there but could not be read (a backup or virus scan holding it): the defaults saved over it
                    // would lose the owner's choices, so Save reads it again first.
                    Log.Write("settings.txt not read (" + e.Message + "); using the defaults for now, it is read again before the next save");
                    s = new Settings(); s.Unread = true;
                }
            s.Path2 = path;
            s.loaded = s.Serialize();
            return s;
        }
        // True while settings.txt exists but could not be read; Save reads it again and keeps its values.
        public bool Unread;
        string loaded = "";   // the values at Load, to tell this session's changes from the defaults

        // The file read late: every value changed since Load stays, the rest comes from the file.
        void MergeFile(Settings file)
        {
            string[] mine = Lines(Serialize()), was = Lines(loaded), theirs = Lines(file.Serialize());
            for (int i = 0; i < mine.Length && i < was.Length && i < theirs.Length; i++) if (mine[i] == was[i]) mine[i] = theirs[i];
            Settings m = Parse(mine);
            OffsetFromRight = m.OffsetFromRight; IntervalSec = m.IntervalSec; Compact = m.Compact; AllTaskbars = m.AllTaskbars;
            Alerts = m.Alerts; AlertAfterMin = m.AlertAfterMin; SnoozeUntil = m.SnoozeUntil;
            ViewSearch = m.ViewSearch; ViewState = m.ViewState; ViewOs = m.ViewOs; ViewSort = m.ViewSort;
        }
        // "key=<number>" lines; anything else, or a value that is not a choice, is ignored (the default stays).
        public static Settings Parse(string[] lines) { return Parse(lines, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
        public static Settings Parse(string[] lines, long nowUnix)
        {
            Settings s = new Settings();
            if (lines == null) return s;
            foreach (string l in lines)
            {
                if (l == null) continue;
                int eq = l.IndexOf('=');
                string vk = eq > 0 ? l.Substring(0, eq).Trim() : "", vv = eq > 0 ? l.Substring(eq + 1).Trim() : "";
                if (vk == "view.search") { s.ViewSearch = Text.Head(vv, 200); continue; }
                if (vk == "view.state") { if (vv == "working" || vv == "idle" || vv == "no data" || vv == "offline") s.ViewState = vv; continue; }
                if (vk == "view.os") { if (vv == "windows" || vv == "linux" || vv == "macos" || vv == "android") s.ViewOs = vv; continue; }
                if (vk == "view.sort" && vv == "sessions") vv = "jobs";   // its name before 1.10.0
                if (vk == "view.sort") { if (Array.IndexOf(MachineFilter.SortKeys, vv) >= 0) s.ViewSort = vv; continue; }
                long v; string[] kv = l.Split('=');
                if (kv.Length != 2 || !long.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) continue;
                string k = kv[0].Trim();
                if (v < int.MinValue || v > int.MaxValue) { if (k != "snooze_until") continue; }
                int n = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, v));
                if (k == "offset") s.OffsetFromRight = n;
                else if (k == "interval" && Array.IndexOf(Collector.IntervalChoices, n) >= 0) s.IntervalSec = n;
                else if (k == "compact" && (n == 0 || n == 1)) s.Compact = n == 1;
                else if (k == "all_taskbars" && (n == 0 || n == 1)) s.AllTaskbars = n == 1;
                else if (k == "alerts" && (n == 0 || n == 1)) s.Alerts = n == 1;
                else if (k == "alert_after" && Array.IndexOf(OfflineAlerts.AfterChoices, n) >= 0) s.AlertAfterMin = n;
                // A snooze never lasts beyond the longest choice (tomorrow morning, under 2 days away); anything later is damage.
                else if (k == "snooze_until" && v > 0 && v <= nowUnix + 2 * 86400) s.SnoozeUntil = v;
            }
            return s;
        }
        public string Serialize()
        {
            Func<string, long, string> L = delegate(string k, long v) { return k + "=" + v.ToString(CultureInfo.InvariantCulture) + "\r\n"; };
            return L("offset", OffsetFromRight) + L("interval", IntervalSec) + L("compact", Compact ? 1 : 0) + L("all_taskbars", AllTaskbars ? 1 : 0)
                + L("alerts", Alerts ? 1 : 0) + L("alert_after", AlertAfterMin) + L("snooze_until", SnoozeUntil)
                + "view.search=" + (ViewSearch ?? "").Replace("\r", " ").Replace("\n", " ").Trim() + "\r\n" + "view.state=" + ViewState + "\r\n" + "view.os=" + ViewOs + "\r\n" + "view.sort=" + ViewSort + "\r\n";
        }
        public void Save()
        {
            string path = Path2.Length > 0 ? Path2 : FilePath;
            if (Unread)
            {
                try { if (File.Exists(path)) MergeFile(Parse(Lines(Log.ReadShared(path)))); Unread = false; }
                catch (Exception e) { Log.Write("settings.txt still not read (" + e.Message + "); not written over"); return; }
            }
            try { Log.WriteAtomic(path, Serialize()); } catch (Exception e) { Log.Write("settings.txt not saved: " + e.Message); }
        }
    }

    // ------------------------------------------------------------------ offline alerts (Windows notifications)
    // A machine that stays offline (its ssh check failing) for the chosen minutes gets one Windows notification, the
    // same mechanism and wording style as the AI usage widgets: Windows PowerShell's registered app id, a snooze from
    // the menu, and a retry 15 min later when Windows refuses the notification. "Not checked yet" never counts, and
    // this PC is never offline. A machine is alerted once per outage: it can alert again only after it was reachable.
    internal sealed class OfflineAlerts
    {
        public static readonly int[] AfterChoices = { 5, 10, 15, 30 };
        public const int RetrySeconds = 900;
        // After a gap this long with no round (the widget or the PC was off), an outage's start is not trusted.
        public const int StaleSeconds = 900;

        readonly object gate = new object();
        public Dictionary<string, long> OfflineSince = new Dictionary<string, long>();   // name -> Unix seconds of the first failed check
        public List<string> Sent = new List<string>();                                     // alerted during the current outage
        public long RetryAt, SeenAt;
        public string Path2 = "";   // where Save writes; empty in tests

        public static string AfterLabel(int min) { return "After " + min.ToString(CultureInfo.InvariantCulture) + " minutes offline"; }
        public static string Header(Settings s)
        {
            return "Alerts: " + (s.Alerts ? "on (after " + s.AlertAfterMin.ToString(CultureInfo.InvariantCulture) + " min offline)" : "off");
        }

        // Records the round: an outage starts at the first failed check and ends at the first good one.
        // During a round where this PC has no network, remote machines start no offline clock and SeenAt waits so a long
        // local outage resets stale clocks when the network returns.
        public void Observe(List<Machine> ms, long now) { Observe(ms, now, false); }

        public void Observe(List<Machine> ms, long now, bool noNetwork)
        {
            bool lost = noNetwork || Rules.RoundNoNetwork(ms, true);
            lock (gate)
            {
                if (!lost)
                {
                    if (SeenAt > 0 && now - SeenAt > StaleSeconds) { List<string> keys = new List<string>(OfflineSince.Keys); foreach (string k in keys) OfflineSince[k] = now; }
                    SeenAt = now;
                }
                // Live config.json renames (former -> new name): keep the earliest outage start and sent marker.
                foreach (string k in new List<string>(OfflineSince.Keys))
                {
                    string c = MachineConfig.Canonical(k);
                    if (!string.IsNullOrEmpty(c) && !string.Equals(k, c, StringComparison.Ordinal))
                    {
                        long t = OfflineSince[k], prev;
                        OfflineSince.Remove(k);
                        if (!OfflineSince.TryGetValue(c, out prev) || t < prev) OfflineSince[c] = t;
                    }
                }
                for (int i = 0; i < Sent.Count; i++)
                {
                    string c = MachineConfig.Canonical(Sent[i]);
                    if (!string.IsNullOrEmpty(c)) Sent[i] = c;
                }
                for (int i = Sent.Count - 1; i >= 0; i--) if (Sent.IndexOf(Sent[i]) < i) Sent.RemoveAt(i);
                // A machine taken out of config.json leaves no outage behind.
                foreach (string k in new List<string>(OfflineSince.Keys)) if (!ms.Exists(delegate(Machine x) { return x.Name == k; })) OfflineSince.Remove(k);
                Sent.RemoveAll(delegate(string k) { return !ms.Exists(delegate(Machine x) { return x.Name == k; }); });
                foreach (Machine m in ms)
                {
                    if (m.Kind == "local" || (lost && Rules.UsesNetwork(m, ms))) continue;
                    if (m.ProbeOk == false) { if (!OfflineSince.ContainsKey(m.Name)) OfflineSince[m.Name] = now; }
                    else if (m.ProbeOk == true) { OfflineSince.Remove(m.Name); Sent.Remove(m.Name); }
                }
            }
        }

        // The machines whose outage has lasted the chosen minutes and that were not alerted yet, in the pill's order.
        public List<Machine> Due(List<Machine> ms, int afterMin, long now)
        {
            List<Machine> due = new List<Machine>();
            lock (gate)
                foreach (Machine m in ms)
                {
                    long since;
                    if (OfflineSince.TryGetValue(m.Name, out since) && !Sent.Contains(m.Name) && now - since >= afterMin * 60L) due.Add(m);
                }
            return due;
        }

        public long Since(string name) { lock (gate) { long v; return OfflineSince.TryGetValue(MachineConfig.Canonical(name), out v) ? v : 0; } }

        // One notification for every machine due together.
        public static string[] Message(List<Machine> due, OfflineAlerts a, long now)
        {
            if (due == null || due.Count == 0) return new string[] { "", "" };
            if (due.Count == 1)
            {
                Machine m = due[0];
                long since = a != null ? a.Since(m.Name) : 0;
                long mins = since > 0 && now > since ? (now - since) / 60 : 0;
                int min = mins > int.MaxValue ? int.MaxValue : (int)mins;
                string how = m.IsAndroid ? "from the debug bridge" : "over ssh";
                string err = m.ProbeError ?? "";
                return new string[] { m.Name + " is offline", "No answer " + how + " for " + min.ToString(CultureInfo.InvariantCulture) + " min"
                    + (err.Length > 0 ? " (" + err + ")" : "") + ". Click to open Olympus Machines." };
            }
            List<string> names = new List<string>(); bool anyTablet = false;
            foreach (Machine m in due) { names.Add(m.Name); if (m.IsAndroid) anyTablet = true; }
            string list = string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + " and " + names[names.Count - 1];
            string via = anyTablet ? "" : " over ssh";
            return new string[] { due.Count.ToString(CultureInfo.InvariantCulture) + " machines are offline", list + " have not answered" + via + " for a while. Click to open Olympus Machines." };
        }

        // After a round: records it, then shows the notification when one is due, alerts are on and not snoozed.
        // send returns whether Windows accepted it; a refusal is tried again 15 min later. Returns the title shown, or "".
        public string Round(List<Machine> ms, Settings s, long now, Func<string, string, bool> send) { return Round(ms, s, now, send, false); }

        public string Round(List<Machine> ms, Settings s, long now, Func<string, string, bool> send, bool noNetwork)
        {
            bool lost = noNetwork || Rules.RoundNoNetwork(ms, true);
            Observe(ms, now, lost);
            // If alerts.json was locked at startup, merge its Sent/OfflineSince before checking Due so unlocking at the
            // threshold round never sends a duplicate alert for an outage already alerted before restart.
            TryMerge();
            string shown = "";
            if (s.Alerts && s.SnoozeUntil <= now && RetryAt <= now)
            {
                List<Machine> due = Due(ms, s.AlertAfterMin, now);
                if (lost) due.RemoveAll(delegate(Machine m) { return Rules.UsesNetwork(m, ms); });
                if (due.Count > 0)
                {
                    string[] msg = Message(due, this, now);
                    bool ok = false;
                    try { ok = send(msg[0], msg[1]); } catch { }
                    lock (gate)
                    {
                        if (ok) { foreach (Machine m in due) if (!Sent.Contains(m.Name)) Sent.Add(m.Name); RetryAt = 0; shown = msg[0]; }
                        else RetryAt = now + RetrySeconds;
                    }
                    if (Path2.Length > 0) Log.Write(ok ? "alert shown: " + msg[0] : "alert failed: Windows did not accept the notification; trying again in 15 min");
                }
            }
            Save();
            return shown;
        }

        public string Serialize()
        {
            lock (gate)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                Dictionary<string, object> since = new Dictionary<string, object>();
                foreach (KeyValuePair<string, long> kv in OfflineSince) since[kv.Key] = kv.Value;
                d["offline_since"] = since; d["sent"] = Sent.ToArray(); d["seen_at"] = SeenAt;
                return J.Write(d);
            }
        }

        public static OfflineAlerts Parse(string text)
        {
            OfflineAlerts a = new OfflineAlerts();
            object o = J.Parse(text ?? "");
            IDictionary<string, object> since = J.Get(o, "offline_since") as IDictionary<string, object>;
            if (since != null) foreach (KeyValuePair<string, object> kv in since)
            {
                double? v = J.Num(kv.Value);
                if (!v.HasValue || double.IsNaN(v.Value) || double.IsInfinity(v.Value) || v.Value <= 0 || v.Value > 253402300799.0) continue;
                string key = MachineConfig.Canonical((kv.Key ?? "").Trim());
                if (string.IsNullOrEmpty(key)) continue;
                long prev, t = (long)v.Value;
                if (!a.OfflineSince.TryGetValue(key, out prev) || t < prev) a.OfflineSince[key] = t;
            }
            foreach (object x in J.Arr(J.Get(o, "sent"))) { string n = MachineConfig.Canonical(((x as string) ?? "").Trim()); if (!string.IsNullOrEmpty(n) && !a.Sent.Contains(n)) a.Sent.Add(n); }
            double? seen = J.Num(J.Get(o, "seen_at"));
            if (seen.HasValue && !double.IsNaN(seen.Value) && !double.IsInfinity(seen.Value) && seen.Value > 0 && seen.Value <= 253402300799.0) a.SeenAt = (long)seen.Value;
            return a;
        }

        public static OfflineAlerts Load() { return Load(Path.Combine(Log.Dir, "alerts.json")); }
        public static OfflineAlerts Load(string p)
        {
            OfflineAlerts a;
            try { a = File.Exists(p) ? Parse(Log.ReadShared(p)) : new OfflineAlerts(); }
            catch (Exception e)
            {
                // There but unreadable (a backup or virus scan holding it): read again before the next save, so an outage's
                // start and its sent alert are not written over (that would alert the same outage twice).
                Log.Write("alerts.json not read (" + e.Message + "); starting with no outages for now, it is read again before the next save");
                a = new OfflineAlerts(); a.Unread = true;
            }
            a.Path2 = p;
            return a;
        }

        // True while alerts.json exists but could not be read.
        public bool Unread;

        // The file read late: a machine still offline keeps the earlier start and the alert already sent for this outage,
        // unless the file is older than the stale gap (then its outages are not trusted, as in Observe).
        void MergeFile(OfflineAlerts file)
        {
            lock (gate)
            {
                if (file.SeenAt <= 0 || SeenAt - file.SeenAt > StaleSeconds) return;
                foreach (KeyValuePair<string, long> kv in file.OfflineSince)
                {
                    long mine;
                    if (OfflineSince.TryGetValue(kv.Key, out mine) && kv.Value < mine) OfflineSince[kv.Key] = kv.Value;
                }
                foreach (string n in file.Sent) if (OfflineSince.ContainsKey(n) && !Sent.Contains(n)) Sent.Add(n);
            }
        }

        bool TryMerge()
        {
            if (!Unread || Path2.Length == 0) return true;
            try { if (File.Exists(Path2)) MergeFile(Parse(Log.ReadShared(Path2))); Unread = false; return true; }
            catch (Exception e) { Log.Write("alerts.json still not read (" + e.Message + "); not written over"); return false; }
        }

        void Save()
        {
            if (Path2.Length == 0) return;
            if (!TryMerge()) return;
            try { Log.WriteAtomic(Path2, Serialize()); }
            catch (Exception e) { Log.Write("could not save alerts: " + e.Message); }
        }

        // ------------------------------------------------ snooze, worded as in the AI usage widgets
        // Unix time a snooze ends: "1h", "morning" (08:00 local, tomorrow unless it is still before 05:00), "off" (0).
        public static long SnoozeUntil(string choice, DateTime nowLocal)
        {
            if (choice == "1h") return ToUnix(nowLocal) + 3600;
            if (choice == "morning") { DateTime day = nowLocal.Hour < 5 ? nowLocal.Date : nowLocal.Date.AddDays(1); return ToUnix(day.AddHours(8)); }
            return 0;
        }

        // "today 21:30", "tomorrow 08:00", "Wed 19:00" (24-hour, like the rest of the card).
        public static string SnoozeEnd(long unix, DateTime nowLocal)
        {
            DateTimeOffset? at = J.Unix(unix);
            if (!at.HasValue) return "";
            DateTime l = UsageInfo.Clock(at.Value);
            string hm = l.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (l.Date == nowLocal.Date) return "today " + hm;
            if (l.Date == nowLocal.Date.AddDays(1)) return "tomorrow " + hm;
            return l.ToString("ddd HH:mm", CultureInfo.InvariantCulture);
        }

        internal static long ToUnix(DateTime local)
        {
            DateTime u = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            TimeZoneInfo z = UsageInfo.ClockZone;
            // A wall-clock time inside a spring-forward DST gap has no instant of its own; step past the gap instead of throwing.
            while (z.IsInvalidTime(u)) u = u.AddMinutes(30);
            return new DateTimeOffset(u, z.GetUtcOffset(u)).ToUnixTimeSeconds();
        }
    }

    // Shows a Windows notification by running Windows PowerShell hidden with the AI usage widgets' Show-Toast code:
    // the WinRT toast API through PowerShell's registered app id, so nothing needs registering. Exit 0 = shown.
    internal static class Toast
    {
        public const string AppId = "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\\WindowsPowerShell\\v1.0\\powershell.exe";
        public const string Attribution = "Machines widget";

        static string Esc(string s) { return System.Security.SecurityElement.Escape(XmlChars(s ?? "")); }
        // Only for the fixed app id: PowerShell also ends a '...' string at a typographic quote, so text never goes here.
        static string Lit(string s) { return "'" + (s ?? "").Replace("'", "''") + "'"; }

        // The text without the characters XML 1.0 forbids (an ssh error's colour codes, a bell, half an emoji), which
        // would make Windows refuse the whole notification.
        internal static string XmlChars(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c).Append(s[i + 1]); i++; continue; }
                if (char.IsSurrogate(c) || c == '\uFFFE' || c == '\uFFFF' || (c < 0x20 && c != '\t' && c != '\n' && c != '\r')) continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        internal static string SafeLaunch(string launch)
        {
            string s = (launch ?? "").Trim();
            if (s.Length == 0 || Regex.IsMatch(s, "\\s")) return "";
            return s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? s : "";
        }

        // Clicking the notification opens launch; the attribution line names the widget (the app shown is PowerShell).
        public static string Xml(string title, string text, string launch)
        {
            string safe = SafeLaunch(launch);
            return "<toast" + (safe.Length == 0 ? "" : " activationType=\"protocol\" launch=\"" + Esc(safe) + "\"") + "><visual><binding template=\"ToastGeneric\"><text>" + Esc(title)
                + "</text><text>" + Esc(text) + "</text><text placement=\"attribution\">" + Esc(Attribution) + "</text></binding></visual></toast>";
        }

        public static string Script(string title, string text, string launch)
        {
            return "try {\n"
                + "$null = [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]\n"
                + "$null = [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]\n"
                + "$xml = New-Object Windows.Data.Xml.Dom.XmlDocument\n"
                // The notification goes in as base64, so no character of a name or an error can end the string early.
                + "$xml.LoadXml([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Xml(title, text, launch))) + "')))\n"
                + "$toast = [Windows.UI.Notifications.ToastNotification]::new($xml)\n"
                + "[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier(" + Lit(AppId) + ").Show($toast)\n"
                + "exit 0\n} catch { exit 1 }\n";
        }

        public static bool Send(string title, string text, string launch)
        {
            try
            {
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\powershell.exe");
                string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(Script(title, text, launch)));
                ProcessStartInfo psi = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + enc);
                psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    IntPtr job = Proc.TrackTree(p);
                    try
                    {
                        if (!p.WaitForExit(30000)) { Proc.KillTree(p, job); try { p.WaitForExit(2000); } catch { } return false; }
                        return p.ExitCode == 0;
                    }
                    finally { Proc.ReleaseTree(job); }
                }
            }
            catch (Exception e) { Log.Write("alert failed: " + e.Message); return false; }
        }
    }

    // ------------------------------------------------------------------ Start with Windows (the scheduled task)
    // install.ps1 registers the scheduled task "Machines Widget": it starts the widget at sign-in and again every 5 min
    // while it is not running. The menu's toggle enables or disables that task (schtasks.exe, no admin needed for the
    // user's own task); a disabled task neither starts it at sign-in nor restarts it.
    internal static class StartupTask
    {
        public const string Name = "Machines Widget";
        public enum State { Missing, On, Off }

        // The task's XML (schtasks /Query /XML): Off when Settings has <Enabled>false</Enabled>, else On.
        public static State FromXml(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return State.Missing;
            try
            {
                System.Xml.XmlDocument d = new System.Xml.XmlDocument(); d.XmlResolver = null;
                System.Xml.XmlReaderSettings xs = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
                using (StringReader sr = new StringReader(xml.Trim().TrimStart('\uFEFF')))
                using (System.Xml.XmlReader xr = System.Xml.XmlReader.Create(sr, xs)) d.Load(xr);
                if (d.DocumentElement == null || d.DocumentElement.LocalName != "Task") return State.Missing;
                System.Xml.XmlNode n = d.SelectSingleNode("/*[local-name()='Task']/*[local-name()='Settings']/*[local-name()='Enabled']");
                return n != null && n.InnerText.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) ? State.Off : State.On;
            }
            catch { return State.Missing; }
        }
        public static string ChangeArgs(bool on) { return "/Change /TN \"" + Name + "\" " + (on ? "/ENABLE" : "/DISABLE"); }

        static string Run(string args, out int exit)
        {
            exit = -1;
            try
            {
                ProcResult r = Proc.Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe"), args, null, 10000);
                if (r.TimedOut || r.Failed) return "";
                exit = r.Exit; return r.Out;
            }
            catch { return ""; }
        }
        public static State Query()
        {
            int exit; string xml = Run("/Query /TN \"" + Name + "\" /XML", out exit);
            return exit == 0 ? FromXml(xml) : State.Missing;
        }
        public static bool Set(bool on)
        {
            int exit; Run(ChangeArgs(on), out exit);
            return exit == 0;
        }
    }

    // ------------------------------------------------------------------ the extended view's cards
    // 1 card per machine, all of 1 size, in 2 columns over the whole window (an odd last card takes its row's full
    // width): its state and gauges, its AI accounts, today's results, the last 24 hours and the day plan, as the plan
    // feed gives them. Every text it draws goes through Say, which notes it: the tests read the picture from there.
    internal sealed class DayView
    {
        // In DIP: the band around and between the cards, the width that holds 2 columns, the least height of a card, and
        // the height under which a card is low: its gauges share the head's line, so more of its jobs show.
        public const float Gutter = 16, TwoColumnW = 1000, MinCardH = 264, LowH = 360;
        const float Pad = 14, HeadH = 30, GaugeH = 32, LineH = 24, ChipH = 24, ChipLine = 30, RowH = 25, NextLine = 18, ColGap = 12, SlotGap = 12;

        // The cards' rectangles in whole pixels. The pixels a division leaves widen the gaps between the cards, so every
        // card keeps 1 size and the outer band is the gutter.
        public static Rectangle[] Cards(int count, int cols, int width, int height, int gutter, int minH)
        {
            Rectangle[] l = new Rectangle[count];
            if (count == 0) return l;
            int rows = (count + cols - 1) / cols;
            int w = Math.Max(1, (width - (cols + 1) * gutter) / cols), h = Math.Max(Math.Max(1, minH), (height - (rows + 1) * gutter) / rows);
            int spareX = Math.Max(0, width - (cols + 1) * gutter - cols * w), spareY = Math.Max(0, height - (rows + 1) * gutter - rows * h);
            for (int i = 0; i < count; i++)
            {
                int c = i % cols, r = i / cols;
                bool wide = cols > 1 && c == 0 && i == count - 1;
                l[i] = new Rectangle(gutter + c * (w + gutter) + (cols > 1 ? spareX * c / (cols - 1) : 0), gutter + r * (h + gutter) + (rows > 1 ? spareY * r / (rows - 1) : 0), wide ? Math.Max(1, width - 2 * gutter) : w, h);
            }
            return l;
        }

        // A job belongs to today's plan when its ETA is today; one without an ETA or still running is never hidden.
        internal static List<FeedJob> Today(Machine m, DateTimeOffset now)
        {
            DateTime day = UsageInfo.Clock(now).Date;
            return m.Day == null || m.Day.Jobs == null ? new List<FeedJob>() : m.Day.Jobs.FindAll(delegate(FeedJob j) { return !j.Eta.HasValue || j.RunsNow || UsageInfo.Clock(j.Eta.Value).Date == day; });
        }

        static string Num(int? n) { return n.HasValue ? n.Value.ToString(CultureInfo.InvariantCulture) : "unknown"; }

        // "AI accounts · 2 of 6 active".
        internal static string AccountsTitle(Machine m)
        {
            if (m.Day == null || m.Day.Accounts == null) return "AI accounts";
            List<FeedAccount> a = m.Day.Accounts;
            if (a.Count == 0) return "AI accounts · none";
            int on = 0; bool known = true;
            foreach (FeedAccount x in a) { if (x.Active == true) on++; if (!x.Active.HasValue) known = false; }
            return "AI accounts · " + (known ? on.ToString(CultureInfo.InvariantCulture) : "unknown") + " of " + a.Count + " active";
        }

        // An account's chip: active with the number of its running jobs (one past its ETA is named late, as the day's line
        // counts it as failed), ready, or what it needs.
        internal static string AccountText(Machine m, FeedAccount a)
        {
            if (a == null) return "";
            if (a.Active == true)
            {
                int run = 0, late = 0;
                if (m != null && m.Day != null)
                    foreach (FeedJob j in m.Day.Now) if (string.Equals(j.Account, a.Name, StringComparison.OrdinalIgnoreCase)) { if (j.State == "running") run++; else late++; }
                return a.Name + " · " + (run + late == 0 ? "active" : (run > 0 ? run + (late > 0 ? " + " : "") : "") + (late > 0 ? late + " late" : ""));
            }
            return a.Name + (a.Ready == false ? " · sign-in needed" : a.Ready.HasValue ? "" : " · unknown");
        }

        // Today's counts, each { text, state }.
        internal static List<string[]> DayCounts(FeedMachine d)
        {
            return new List<string[]> { new string[] { Num(d.Succeeded) + " succeeded", "succeeded" }, new string[] { Num(d.Failed) + " failed", "failed" },
                new string[] { Num(d.Running) + " running", "running" }, new string[] { Num(d.Waiting) + " waiting", "waiting" } };
        }

        // The last 24 hours in 2 parts, succeeded and failed ("" = no such part): no rate without a finished job or a count.
        internal static string[] LastDay(FeedMachine d)
        {
            if (d == null || !d.DaySucceeded.HasValue || !d.DayFailed.HasValue || d.DaySucceeded.Value < 0 || d.DayFailed.Value < 0) return new string[] { "unknown", "" };
            int ok = d.DaySucceeded.Value, bad = d.DayFailed.Value;
            long all = (long)ok + bad;
            if (all == 0) return new string[] { "no finished job yet", "" };
            int pct = (int)Math.Round(100.0 * ok / all, MidpointRounding.AwayFromZero);
            // 1 failure in 300 is not "100%": a rate only rounds to 0 or 100 when it is.
            if (ok > 0 && bad > 0) pct = Math.Max(1, Math.Min(99, pct));
            return new string[] { ok + " of " + all.ToString(CultureInfo.InvariantCulture) + " succeeded (" + pct + "%)", bad + " failed (" + (100 - pct) + "%)" };
        }

        // A job's last column.
        internal static string Result(FeedJob j)
        {
            if (j == null) return "unknown";
            switch (j.State)
            {
                case "running": return j.Checks ?? "";
                case "waiting": return "not started";
                case "succeeded": return "passed" + (j.End.HasValue ? " " + FeedJob.Clock(j.End) : ", time unknown");
                case "failed": return "failed: " + (!string.IsNullOrEmpty(j.Note) ? j.Note : "reason unknown");
                default: return "unknown";
            }
        }

        // The 5-hour limit's reset, "Nov 22, 4:20pm", as 16:20 (it is never a day away). Another form stays as it is.
        internal static string ResetClock(string reset)
        {
            if (string.IsNullOrEmpty(reset)) return "";
            DateTime t;
            return DateTime.TryParseExact(reset, new string[] { "MMM d, h:mmtt", "MMM d, htt" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : reset;
        }

        // The jobs a "+N more" row stands for, by state.
        internal static string More(List<FeedJob> jobs, int from)
        {
            List<string> p = new List<string>();
            foreach (string st in new string[] { "running", "waiting", "failed", "succeeded" })
            {
                int n = 0; for (int i = from; i < jobs.Count; i++) if (jobs[i].State == st) n++;
                if (n > 0) p.Add(n + " " + st);
            }
            return "+" + (jobs.Count - from) + " more" + (p.Count > 0 ? ": " + string.Join(" · ", p.ToArray()) : "");
        }

        // An old feed's running jobs are grey: they may have ended since.
        Color StateInk(string state)
        {
            return state == "running" && !old ? Palette.Link(dark) : state == "succeeded" || state == "failed" ? Palette.DayInk(state == "failed" ? "red" : "green", dark) : Palette.Muted(dark);
        }

        // ---------------------------------------------------------------- what a drawing leaves behind
        public Rectangle[] Rects = new Rectangle[0];
        public Size Content;                                                          // the picture's size; taller than the view: it scrolls
        public readonly List<KeyValuePair<Rectangle, int>> Toggles = new List<KeyValuePair<Rectangle, int>>();   // the rows a click opens or closes, by machine
        public readonly List<KeyValuePair<Rectangle, int>> ScoreToggles = new List<KeyValuePair<Rectangle, int>>();   // the words that show or hide how a score was made, by machine
        public readonly List<List<string>> Said = new List<List<string>>();           // per card, every line of text
        public readonly List<string> Cuts = new List<string>();                       // texts that did not fit whole
        public readonly List<int> Hidden = new List<int>();                           // per card, the jobs behind "+N more"
        public readonly List<string> GroupHeadings = new List<string>();              // drawn group headings when grouped from the 1 machines register
        internal readonly List<Painter.Part> Parts = new List<Painter.Part>();        // what the cards' heads and lines hold
        void Note(Machine m, string kind, string text, RectangleF at, RectangleF row, bool cut) { Parts.Add(new Painter.Part { M = m, Kind = kind, Text = text, Rect = at, Row = row, Cut = cut }); }
        public float Zoom = 1, Smallest = float.MaxValue;                             // Smallest: the smallest text in px at 100 %

        Graphics g; bool dark, paint, low, old; float u, scale, lh; int chipLines, dropped;   // low: a card is low; old: the card's plan data is; lh: a line's height; dropped: facts left out
        bool[] told; float toldH;   // the machines whose score lines are shown; how tall they are on the card drawn last
        Font name, bold, body; StringFormat one; List<string> line; int hiddenNow; Snapshot shot; bool noting;   // noting: the card's texts are kept, not only measured
        // The day plan's table: its width, its job column's, the 5 after it and the gap between them, alike on every card.
        float room, jobW, colGap; readonly float[] colW = new float[5];
        // Alike on every card too: the accounts title's width and, from the right, the gauge slots of a low card's head.
        float titleW; readonly List<float> slotW = new List<float>();
        float SlotAt(int idx) { return idx >= 0 && idx < slotW.Count ? slotW[idx] : 0; }
        void SetSlot(int idx, float v) { if (idx < 0) return; while (slotW.Count <= idx) slotW.Add(0); if (v > slotW[idx]) slotW[idx] = v; }

        // Grouped card rectangles (issue 232): each group gets a heading band and its own rows of equal cards; on 2-column
        // screens consecutive single-device groups (such as Tablet 1 and Phone 1) sit side by side. The returned array stays
        // indexed by the original order in all, matching Rects, Said, Hidden and Toggles.
        static Rectangle[] GroupedCards(List<DeviceGroup> groups, List<Machine> all, int cols, int width, int height, int gutter, int bandH, int minH, out Rectangle[] groupRects, out int contentH)
        {
            int n = all.Count;
            Rectangle[] l = new Rectangle[n];
            groupRects = new Rectangle[groups.Count];
            if (n == 0 || groups.Count == 0) { contentH = height; return l; }
            int headGap = Math.Max(4, gutter / 2), totalBands = 0, totalRows = 0;
            for (int gi = 0; gi < groups.Count; gi++)
            {
                bool pair = cols >= 2 && groups[gi].Machines.Count == 1 && gi + 1 < groups.Count && groups[gi + 1].Machines.Count == 1;
                totalBands++;
                if (pair) { totalRows++; gi++; }
                else totalRows += (groups[gi].Machines.Count + cols - 1) / cols;
            }
            int chrome = gutter + totalBands * (bandH + headGap) + totalRows * gutter;
            int w = Math.Max(1, (width - (cols + 1) * gutter) / cols);
            int spareX = Math.Max(0, width - (cols + 1) * gutter - cols * w);
            int h = Math.Max(Math.Max(1, minH), totalRows > 0 ? (height - chrome) / totalRows : minH);
            int y = gutter;
            for (int gi = 0; gi < groups.Count; gi++)
            {
                bool pair = cols >= 2 && groups[gi].Machines.Count == 1 && gi + 1 < groups.Count && groups[gi + 1].Machines.Count == 1;
                if (pair)
                {
                    int rx = gutter + (w + gutter) + spareX;
                    groupRects[gi] = new Rectangle(gutter, y, w, bandH);
                    groupRects[gi + 1] = new Rectangle(rx, y, w, bandH);
                    y += bandH + headGap;
                    int idx0 = all.IndexOf(groups[gi].Machines[0]);
                    int idx1 = all.IndexOf(groups[gi + 1].Machines[0]);
                    if (idx0 >= 0) l[idx0] = new Rectangle(gutter, y, w, h);
                    if (idx1 >= 0) l[idx1] = new Rectangle(rx, y, w, h);
                    y += h + gutter;
                    gi++;
                    continue;
                }
                DeviceGroup dg = groups[gi];
                groupRects[gi] = new Rectangle(gutter, y, Math.Max(1, width - 2 * gutter), bandH);
                y += bandH + headGap;
                int rows = (dg.Machines.Count + cols - 1) / cols;
                for (int k = 0; k < dg.Machines.Count; k++)
                {
                    int c = k % cols, r = k / cols;
                    bool wide = cols > 1 && c == 0 && k == dg.Machines.Count - 1;
                    int idx = all.IndexOf(dg.Machines[k]);
                    if (idx >= 0) l[idx] = new Rectangle(gutter + c * (w + gutter) + (cols > 1 ? spareX * c / (cols - 1) : 0), y + r * (h + gutter), wide ? Math.Max(1, width - 2 * gutter) : w, h);
                }
                y += rows * (h + gutter);
            }
            contentH = y;
            return l;
        }

        void DrawGroupHeading(DeviceGroup dg, Rectangle gr)
        {
            GroupHeadings.Add(dg.Heading);
            line = new List<string>();
            float x = gr.X + 4 * u;
            float afterLabel = Say(dg.Label, bold, Palette.Text(dark), x, gr.Right, gr.Y, gr.Height);
            string cnt = dg.Machines.Count.ToString(CultureInfo.InvariantCulture);
            float cw = Wide(cnt, body) + 14 * u;
            float ph = Math.Min(gr.Height - 2 * u, 20 * u), py = gr.Y + (gr.Height - ph) / 2f;
            float px = afterLabel + 6 * u;
            if (paint) Painter.Fill(g, Palette.Alpha(Palette.Muted(dark), Palette.TextTint(dark)), new RectangleF(px, py, cw, ph), ph / 2f);
            Say(cnt, body, Palette.Muted(dark), px + 7 * u, gr.Right, gr.Y, gr.Height);
            float lineX = px + cw + 10 * u;
            if (lineX < gr.Right - 4 * u) Rule(lineX, gr.Right - 4 * u, gr.Y + gr.Height / 2f);
        }

        // The window's picture. scale: the monitor's DPI; open: the machines whose whole plan is shown; told: those that show
        // how their score was made. The content is drawn up to 1.5x larger while every job and text still fits, no card is low,
        // no account chip moves to a further line and no fact is left out that the plain size shows.
        public static DayView Draw(Snapshot s, bool dark, float scale, int width, int height, bool[] open, bool[] told, DateTimeOffset now, out Bitmap bmp)
        {
            Func<int, DayView> at = delegate(int step)
            {
                DayView v = new DayView(); v.Zoom = 1 + step * 0.05f; v.dark = dark; v.scale = scale; v.u = scale * v.Zoom; v.told = told;
                using (Bitmap probe = new Bitmap(1, 1)) using (Graphics mg = Graphics.FromImage(probe)) { v.Run(mg, s, width, height, open, now, false); }
                return v;
            };
            DayView plain = at(0), view = plain;
            for (int step = 10; step > 0 && view == plain; step--)
            {
                DayView v = at(step);
                if (!v.low && v.Cuts.Count == 0 && v.Content.Height <= height && v.chipLines <= plain.chipLines && v.dropped <= plain.dropped && !v.Hidden.Exists(delegate(int h) { return h > 0; })) view = v;
            }
            bmp = new Bitmap(Math.Max(1, view.Content.Width), Math.Max(1, view.Content.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics bg = Graphics.FromImage(bmp)) view.Run(bg, s, width, height, open, now, true);
            return view;
        }

        void Run(Graphics to, Snapshot s, int width, int height, bool[] open, DateTimeOffset now, bool painting)
        {
            g = to; paint = painting; low = false; shot = s; Painter.Setup(g);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;   // drawn exactly as wide as measured, so texts end and join where they should
            using (name = new Font("Segoe UI Semibold", Painter.NamePx * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (bold = new Font("Segoe UI Semibold", Painter.TextPx * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (body = new Font("Segoe UI", Painter.TextPx * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (one = new StringFormat(StringFormat.GenericTypographic))
            {
                one.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces; one.Trimming = StringTrimming.EllipsisCharacter; one.LineAlignment = StringAlignment.Center;
                int gut = (int)Math.Round(Gutter * scale), cols = width >= TwoColumnW * scale ? 2 : 1, n = s.Machines.Count;
                room = Cards(cols, cols, width, height, gut, 1)[0].Width - 2 * Pad * u; Columns(s, now);
                List<DeviceGroup> groups = s.Register != null ? DeviceRegister.Group(s.Machines, s.Register) : null;
                int bandH = (int)Math.Ceiling(26 * u);
                Rectangle[] groupRects = null; int contentH = height;
                // An opened plan makes every card as tall as it needs, so the cards stay equal and the view scrolls. A score's
                // lines take their card's free room first, then make every card taller: they never push a job out of its plan.
                float need = MinCardH * scale;
                Rectangle[] probe = groups != null ? GroupedCards(groups, s.Machines, cols, width, height, gut, bandH, 1, out groupRects, out contentH) : Cards(n, cols, width, height, gut, 1);
                float[] rest = new float[n], lines = new float[n];
                for (int i = 0; i < n; i++)
                {
                    bool whole = On(open, i);
                    if (!whole && !Told(s.Machines[i], i)) continue;
                    Rectangle b = probe[i]; b.Height = Math.Max(b.Height, (int)Math.Ceiling(LowH * u));
                    rest[i] = Card(s.Machines[i], i, b, whole, now, false) - toldH; lines[i] = toldH;
                    need = Math.Max(Math.Max(need, LowH * u), whole ? rest[i] : 0);
                }
                float without = n == 0 ? need : Math.Max(need, probe[0].Height);
                for (int i = 0; i < n; i++) if (lines[i] > 0) need = Math.Max(need, Math.Min(rest[i], without) + lines[i]);
                Toggles.Clear(); ScoreToggles.Clear(); Parts.Clear(); Said.Clear(); Cuts.Clear(); Hidden.Clear(); GroupHeadings.Clear(); chipLines = dropped = 0;
                if (groups != null)
                {
                    Rects = GroupedCards(groups, s.Machines, cols, width, height, gut, bandH, (int)Math.Ceiling(need), out groupRects, out contentH);
                    Content = new Size(width, Math.Max(height, contentH));
                }
                else
                {
                    Rects = Cards(n, cols, width, height, gut, (int)Math.Ceiling(need));
                    Content = new Size(width, Math.Max(height, n == 0 ? height : Rects[n - 1].Bottom + gut));
                }
                if (paint) using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(0, -1, Content.Width, Content.Height + 2), Palette.CardTop(dark), Palette.CardBottom(dark), LinearGradientMode.Vertical)) g.FillRectangle(br, 0, 0, Content.Width, Content.Height);
                if (groups != null) for (int gi = 0; gi < groups.Count; gi++) DrawGroupHeading(groups[gi], groupRects[gi]);
                for (int i = 0; i < n; i++) Card(s.Machines[i], i, Rects[i], On(open, i), now, true);
            }
        }
        static bool On(bool[] l, int i) { return l != null && i < l.Length && l[i]; }
        static string[] Detail(Machine m) { return m.Score == null ? null : m.Score.Detail; }
        bool Told(Machine m, int i) { return On(told, i) && Detail(m) != null; }

        static readonly string[] Titles = { "Account", "Model", "Effort", "ETA", "Result" };
        static string[] Cells(FeedJob j) { return new string[] { PlanFeed.Known(j.Account), PlanFeed.Known(j.Model), PlanFeed.Known(j.Effort), FeedJob.Clock(j.Eta), Result(j) }; }

        // Each column is as wide as its longest text on any card, the result at most a fifth of the table (it wraps). What
        // the longest job leaves widens the gaps.
        void Columns(Snapshot s, DateTimeOffset now)
        {
            float job = 0; jobW = room - 20 * u; colGap = ColGap * u;
            for (int c = 0; c < 5; c++) colW[c] = Wide(Titles[c], body);
            foreach (Machine m in s.Machines) foreach (FeedJob j in Today(m, now))
            {
                string[] t = Cells(j);
                for (int c = 0; c < 5; c++) colW[c] = Math.Max(colW[c], Wide(t[c], c == 4 ? bold : body));
                job = Math.Max(job, Wide(PlanFeed.Known(j.Title) + (!string.IsNullOrEmpty(j.Repo) ? " · " + j.Repo : ""), body));
            }
            for (int c = 0; c < 5; c++) { colW[c] = Math.Min(colW[c] + 1 * u, room * (c == 4 ? 0.2f : c == 3 ? 0.12f : 0.16f)); jobW -= colW[c] + colGap; }
            float spare = Math.Max(0, jobW - job - 1 * u); jobW -= spare; colGap += spare / 5;
            titleW = 0;
            foreach (Machine m in s.Machines) if (m.Day != null && m.Day.Accounts != null) titleW = Math.Max(titleW, Wide(AccountsTitle(m), bold));
            // The slots hold every value; where a head is too narrow for that, "no reading" widens only its own card's.
            for (int pass = 0; pass < 2; pass++)
            {
                slotW.Clear();
                foreach (Machine m in s.Machines) { List<Painter.Meter> l = Meters(m, true); for (int i = 0; i < l.Count; i++) if (pass == 0 || l[i].Pct.HasValue) SetSlot(Slot(l, i), MeterW(l[i])); }
                if (s.Machines.TrueForAll(m => SlotsW(Meters(m, true)) <= HeadRoom(m))) break;
            }
        }

        // The machine's state in words; what a low card's head has left for the gauges beside its name and state.
        static string StateText(Machine m, bool reason = true)
        {
            string st = reason ? Rules.StateLine(m) : m.State ?? "";
            return st.Length == 0 ? "" : char.ToUpperInvariant(st[0]) + st.Substring(1);
        }
        static string Word(string state) { int tail = state.IndexOf(" · ", StringComparison.Ordinal); return tail > 0 ? state.Substring(0, tail) : state; }
        float HeadRoom(Machine m) { return room - 83 * u - Wide(m.Name, name) - Wide(StateText(m, false), bold); }

        // ---------------------------------------------------------------- the pieces of a card
        float Wide(string t, Font f) { return g.MeasureString(Percent(t), f, PointF.Empty, one).Width; }
        // "78%", as the day's lines have it: the texts shared with the hover card say "78 %".
        internal static string Percent(string t) { return (t ?? "").Replace(" %", "%"); }

        // 1 line of text from x, at most to right, centred on y..y+h; returns where it ends.
        float Say(string t, Font f, Color c, float x, float right, float y, float h)
        {
            float w = Wide(t, f), room = Math.Max(0, right - x);
            line.Add(t = Percent(t));
            Smallest = Math.Min(Smallest, f.Size / scale);
            if (w > room + 0.5f) Cuts.Add(t);
            if (paint) using (SolidBrush b = new SolidBrush(c)) g.DrawString(t, f, b, new RectangleF(x, y, w > room ? room : w + 2 * scale, h), one);
            return x + Math.Min(w, room);
        }
        // The same, ending at right.
        float SayRight(string t, Font f, Color c, float left, float right, float y, float h)
        {
            float x = Math.Max(left, right - Wide(t, f));
            Say(t, f, c, x, right, y, h);
            return x;
        }
        // As many of the parts as fit, joined by " · ", with how many are left out ("+2 more").
        string Fit(List<string> parts, float room)
        {
            List<string> clean = parts.FindAll(delegate(string p) { return !string.IsNullOrEmpty(p); });
            for (int n = clean.Count; n > 0; n--)
            {
                string t = string.Join(" · ", clean.GetRange(0, n).ToArray()) + (n < clean.Count ? " · +" + (clean.Count - n) + " more" : "");
                if (Wide(t, body) <= room) { dropped += clean.Count - n; return t; }
            }
            dropped += clean.Count;
            return clean.Count > 0 ? clean[0] : "";
        }

        // The same for a machine's line; the tooltip of row holds all the parts when some are left out or cut.
        string Fit(Machine m, List<string> parts, float room, RectangleF row)
        {
            string t = Fit(parts, room), all = string.Join(" · ", parts.FindAll(p => !string.IsNullOrEmpty(p)).ToArray());
            if (noting && (t != all || Wide(t, body) > room + 0.5f)) Note(m, "line", Percent(all), RectangleF.Empty, row, true);
            return t;
        }

        // A text in lines at most width wide, broken at spaces; the last of max lines keeps the rest, which Say cuts.
        List<string> Wrap(string t, Font f, float width, int max)
        {
            List<string> l = new List<string>(); string cur = "";
            foreach (string w in t.Split(' '))
            {
                string n = cur.Length == 0 ? w : cur + " " + w;
                if (cur.Length > 0 && l.Count < max - 1 && Wide(n, f) > width) { l.Add(cur); cur = w; } else cur = n;
            }
            l.Add(cur);
            return l;
        }
        // A text in as many lines as it needs, none wider than width: a word that is too wide alone breaks inside.
        List<string> Whole(string t, Font f, float width)
        {
            List<string> l = new List<string>(); string cur = "";
            foreach (string part in Percent(t).Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                string w = part;
                if (cur.Length > 0 && Wide(cur + " " + w, f) <= width) { cur += " " + w; continue; }
                if (cur.Length > 0) l.Add(cur);
                while (w.Length > 1 && Wide(w, f) > width)
                {
                    int fits = 1, over = w.Length;
                    while (over - fits > 1) { int mid = (fits + over) / 2; if (Wide(w.Substring(0, mid), f) <= width) fits = mid; else over = mid; }
                    string head = Text.Head(w, fits); if (head.Length == 0) head = Text.First(w);
                    l.Add(head); w = w.Substring(head.Length);
                }
                cur = w;
            }
            if (cur.Length > 0) l.Add(cur);
            return l;
        }
        // On a whole pixel, so every line is equally crisp.
        void Rule(float x, float right, float y) { if (paint) using (SolidBrush b = new SolidBrush(Palette.Sep(dark))) g.FillRectangle(b, x, (float)Math.Round(y), right - x, 1); }

        // A machine's card in r; returns the height it needs with its whole plan. count: note its texts and rows (false: only measure).
        float Card(Machine m, int index, Rectangle box, bool open, DateTimeOffset now, bool count)
        {
            bool painting = paint; paint = paint && count; noting = count;
            line = new List<string>(); int cutsBefore = Cuts.Count;
            Color text = Palette.Text(dark), muted = Palette.Muted(dark);
            bool off = m.Level == "red", unseen = m.Unseen, tight = !open && box.Height < LowH * u;
            Color mark = unseen ? muted : Palette.DayMark(m.Level, dark);
            if (tight) low = true;
            old = !string.IsNullOrEmpty(m.DayWarning);
            lh = (tight ? 22 : LineH) * u;
            RectangleF r = box; float edge = (tight ? 6 : 10) * u, x = r.X + Pad * u, right = r.Right - Pad * u, y = r.Y + edge;
            if (paint) Surface(r, mark, off || unseen ? "" : m.Level);

            // The head: badge, name and state, then what the machine is, as far as it fits; on a low card its gauges.
            if (paint) Painter.Badge(g, m, new RectangleF(x, y + 3 * u, 24 * u, 24 * u), dark, u, mark);
            float hx = Say(m.Name, name, text, x + 34 * u, right, y, HeadH * u) + 12 * u, dot = 9 * u;
            RectangleF spot = new RectangleF(hx + 2 * u, y + (HeadH * u - dot) / 2, dot, dot);
            if (paint && (off || unseen)) Painter.Outline(g, mark, RectangleF.Inflate(spot, -0.7f * u, -0.7f * u), dot / 2, 1.4f * u);
            else if (paint) Painter.Mark(g, m.Level, spot, u);
            // What the head has no room for stands in the next line that has some (rest): "seen ...", then the reason, and what is left
            // of the machine's system and power or, on a low card, of its gauges.
            string full = StateText(m), state = full, word = Word(full); List<string> rest = new List<string>(), what = new List<string>(), late = new List<string>();
            float stateRoom = right - hx - 37 * u - (tight ? SlotsW(Meters(m, true)) : 0);
            if (Wide(state, bold) > stateRoom) { string why = Rules.Why(m); state = why.Length > 0 ? word + " · " + why : word; if (Wide(state, bold) > stateRoom) state = word; }
            if (state != full) rest.AddRange(full.Substring(state.Length + 3).Split(new string[] { " · " }, StringSplitOptions.None));
            RectangleF headRow = new RectangleF(r.X, y, r.Width, HeadH * u);
            if (count) Note(m, "name", m.Name, new RectangleF(x + 34 * u, y, hx - 12 * u - x - 34 * u, HeadH * u), headRow, false);
            RectangleF at = new RectangleF(hx + 23 * u, y, Wide(word, bold), HeadH * u);
            if (count) Note(m, "state", word, at, headRow, false);
            if (count && state != word) Note(m, "reason", state.Substring(word.Length + 3), new RectangleF(at.Right, y, Wide(state, bold) - at.Width, HeadH * u), headRow, false);
            hx = Say(state, bold, unseen ? muted : Palette.DayInk(m.Level, dark), hx + 23 * u, right, y, HeadH * u) + 14 * u;
            if (tight) Gauges(m, hx, right, y, off, true, rest);
            else
            {
                if (!string.IsNullOrEmpty(m.Os)) what.Add(m.Os); if (m.Kind == "local") what.Add("this PC");
                what.Add(Painter.PowerAndUptime(m));
                while (what.Count > 0 && Wide(string.Join(" · ", what.ToArray()), body) > right - hx) { late.Insert(0, what[what.Count - 1]); what.RemoveAt(what.Count - 1); dropped++; }
                if (what.Count > 0) SayRight(string.Join(" · ", what.ToArray()), body, muted, hx, right, y, HeadH * u);
            }
            y += (tight ? HeadH + 5 : HeadH) * u;
            string tail = string.Join(" · ", rest.ToArray()); bool beside = tight && rest.Count > 0 && Wide(tail, body) + 8 * u <= Beside(m, x, right);
            bool later = tight && !beside && rest.Count == 1 && tail.StartsWith("seen ", StringComparison.Ordinal) && Wide(tail, body) + 68 * u <= right - LastDayEnd(m, x);   // 68: the shortest bar and its 2 gaps
            if (tight && rest.Count > 0 && !beside && !later)
            {
                RectangleF row = new RectangleF(r.X, y, r.Width, lh); string t = Fit(m, rest, right - x - 34 * u, row);
                float end = Say(t, body, muted, x + 34 * u, right, y, lh);
                if (count) Note(m, "fact", t, new RectangleF(x + 34 * u, y, end - x - 34 * u, lh), row, false);
                y += lh;
            }

            // Its problems in 1 line; what does not fit is counted.
            if (m.Problems.Count > 0 && !unseen)
            {
                Color warn = Palette.DayInk(off ? "red" : "yellow", dark);
                if (paint) Painter.Icon(g, Painter.IcWarn, warn, new RectangleF(x, y, 16 * u, lh), 14.5f * u);
                Say(Fit(m, m.Problems, right - x - 24 * u, new RectangleF(r.X, y, r.Width, lh)), body, warn, x + 24 * u, right, y, lh);
                y += lh;
            }
            if (!tight) { Gauges(m, x, right, y, off, false, null); Facts(m, x, right, y + GaugeH * u, off, rest, late); y += (GaugeH + LineH) * u; }

            // The labels of a card share 1 column, its values the next.
            FeedMachine d = m.Day;
            List<FeedJob> jobs = Today(m, now);
            bool none = d == null || d.Accounts == null, shown = Told(m, index);
            float lx = LabelEnd(x, none);

            // Its AI accounts.
            float ay = y + 3 * u;
            if (none) { Say("AI accounts:", bold, text, x, right, ay, ChipH * u); Say(d == null ? m.NoPlan : "unknown", body, muted, lx, right, ay, ChipH * u); }
            else
            {
                Say(AccountsTitle(m), bold, text, x, right, ay, ChipH * u); float first = x + titleW + 12 * u, ax = first;
                float stop = !string.IsNullOrEmpty(m.DayWarning) ? SayRight(m.DayWarning, body, Palette.DayInk("yellow", dark), ax, right, ay, ChipH * u) - 12 * u : right;
                foreach (FeedAccount a in d.Accounts)
                {
                    string t = AccountText(m, a); float w = Wide(t, body) + 20 * u;
                    if (ax + w > stop && ax > first) { ay += ChipLine * u; ax = first; stop = right; chipLines++; }
                    AccountChip(a, t, new RectangleF(ax, ay, Math.Max(0, Math.Min(w, right - ax)), ChipH * u));
                    ax += w + 8 * u;
                }
                if (beside)
                {
                    float from = SayRight(tail, body, muted, ax, stop, ay, ChipH * u);
                    if (count) Note(m, "fact", tail, new RectangleF(from, ay, stop - from, ChipH * u), new RectangleF(r.X, ay, r.Width, ChipH * u), false);
                }
            }
            y = ay + ChipLine * u - 3 * u;

            // Today's results, then the words that show how today's score was made, and the last 24 hours.
            Say("Today:", bold, text, x, right, y, lh);
            string score = Painter.ScoreText(shot, m);
            float tx = lx;
            if (score.Length > 0)
            {
                // Its badge as in the hover card, first in the line, so no width and no low card leaves it out.
                RectangleF sr = new RectangleF(lx, y + lh / 2 - 9 * u, Wide(score, body) + 14 * u, 18 * u), today = new RectangleF(r.X, y, r.Width, lh);
                if (paint) Painter.ScoreBadge(g, m, score, body, sr, dark, u);
                line.Add(score);
                if (count) Note(m, "score", score, sr, today, sr.Right > right);
                if (count && m.Score != null && !m.Score.Value.HasValue && m.Score.Note.Length > 0) Note(m, "line", score + ": " + m.Score.Note, RectangleF.Empty, today, true);
                tx = sr.Right + 10 * u;
            }
            float cx0 = tx;
            if (d == null) tx = Say(m.NoPlan, body, muted, tx, right, y, lh);
            else
            {
                foreach (string[] c in DayCounts(d))
                {
                    if (tx > cx0) tx = Say(" · ", body, muted, tx, right, y, lh);
                    tx = Say(c[0], bold, StateInk(c[1]), tx, right, y, lh);
                }
            }
            if (Detail(m) != null)
            {
                string words = shown ? "Hide how the score was made" : "Show how the score was made";
                if (tx + 16 * u + Wide(words, bold) > right) words = shown ? "Hide details" : "Score details";
                float wx = SayRight(words, bold, Palette.Link(dark), Math.Min(tx + 16 * u, right), right, y, lh);
                ScoreToggles.Add(new KeyValuePair<Rectangle, int>(Rectangle.Round(new RectangleF(wx, y, right - wx, lh)), index));
            }
            y += lh;
            Say("Last 24 h:", bold, text, x, right, y, lh);
            string[] last = d == null ? new string[] { m.NoPlan, "" } : LastDay(d);
            float ex = Say(last[0], last[1].Length > 0 ? bold : body, last[1].Length > 0 ? StateInk("succeeded") : muted, lx, right, y, lh);
            if (last[1].Length > 0) ex = Say(last[1], bold, StateInk("failed"), Say(" · ", body, muted, ex, right, y, lh), right, y, lh) + 14 * u;
            float end24 = right;
            if (later)
            {
                end24 = SayRight(tail, body, muted, ex, right, y, lh);
                if (count) Note(m, "fact", tail, new RectangleF(end24, y, right - end24, lh), new RectangleF(r.X, y, r.Width, lh), false);
                end24 -= 14 * u;
            }
            if (paint && last[1].Length > 0) Split(d.DaySucceeded.Value, d.DayFailed.Value, new RectangleF(ex, y + lh / 2 - 4 * u, Math.Min(end24, x + room) - ex, 8 * u));
            y += lh + 4 * u;

            // How the score was made, 1 text of the dashboard per label, each in as many lines as it needs.
            float top = y;
            if (shown)
            {
                Rule(x, right, y); y += 2 * u;
                float vx = lx; foreach (string t in Scores.DetailLabels) vx = Math.Max(vx, x + Wide(t, bold) + 12 * u);
                for (int i = 0; i < Scores.DetailLabels.Length; i++)
                {
                    Say(Scores.DetailLabels[i], bold, text, x, right, y, lh);
                    List<string> l = Whole(Detail(m)[i], body, right - vx);
                    for (int k = 0; k < l.Count; k++) Say(l[k], body, muted, vx, right, y + k * NextLine * u, lh);
                    y += lh + (l.Count - 1) * NextLine * u;
                }
                y += 4 * u;
            }
            toldH = y - top;

            // The day plan takes the height left.
            float whole = Plan(m, index, jobs, open, x, lx, right, y, r.Bottom - edge);
            if (count) { Said.Add(line); Hidden.Add(hiddenNow); }
            else Cuts.RemoveRange(cutsBefore, Cuts.Count - cutsBefore);
            paint = painting;
            return whole - r.Y + edge;
        }

        // The card's surface, as a tile of the hover card: a shadow, a gradient (from a fifth down the tile's, so the red
        // state word reads well), a wash (working, idle) and a rail in the state's colour. The last 2 fill the card's own
        // shape inside a straight clip, so its round corners stay smooth.
        void Surface(RectangleF r, Color rail, string level)
        {
            using (GraphicsPath p = Painter.Round(new RectangleF(r.X, r.Y + 2 * scale, r.Width, r.Height + 1 * scale), 12 * u)) using (SolidBrush b = new SolidBrush(Palette.Alpha(Palette.Shadow(dark), dark ? 60 : 18))) g.FillPath(b, p);
            using (GraphicsPath p = Painter.Round(r, 12 * u))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - r.Height / 4, r.Width, r.Height * 5 / 4 + 1), Palette.TileTop(dark), Palette.TileBottom(dark), LinearGradientMode.Vertical)) g.FillPath(b, p);
                g.SetClip(new RectangleF(r.X, r.Y, r.Width, (float)Math.Round(60 * u)));
                if (level.Length > 0) using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, 62 * u), Palette.Alpha(rail, Palette.Wash(level, dark)), Palette.Alpha(rail, 0), LinearGradientMode.Vertical)) g.FillPath(b, p);
                g.SetClip(new RectangleF(r.X, r.Y, (float)Math.Round(4 * u), r.Height));
                using (SolidBrush b = new SolidBrush(Palette.Alpha(rail, 220))) g.FillPath(b, p);
                g.ResetClip();
                using (Pen pen = new Pen(Palette.TileEdge(dark), 1f)) g.DrawPath(pen, p);
            }
        }

        static bool FiveRead(Machine m) { return m.Usage != null && m.Usage.Ok; }
        // A machine's hardware gauges, then its 5-hour limit (a tablet has none).
        static List<Painter.Meter> Meters(Machine m, bool tight)
        {
            List<Painter.Meter> l = Painter.Meters(m); double five = FiveRead(m) ? m.Usage.Session ?? 0 : 0;
            if (!m.IsAndroid) l.Add(new Painter.Meter { Label = tight ? "5-h limit" : "5-hour limit", Limit = true, Value = m.Usage == null ? "checking" : FiveRead(m) ? Rules.Pct(five) : "not read", Pct = FiveRead(m) ? (double?)five : null, Level = FiveRead(m) ? UsageInfo.Level(five) : "" });
            return l;
        }
        float MeterW(Painter.Meter t) { return Wide(t.Label, body) + 6 * u + Wide(t.Value, t.Pct.HasValue ? bold : body); }
        // A gauge's slot on a low card, from the right; the first is the limit's, empty on a tablet, so the disks stay in 1 column.
        static int Slot(List<Painter.Meter> l, int i) { return l.Count - 1 - i + (l[l.Count - 1].Limit ? 0 : 1); }
        float SlotsW(List<Painter.Meter> l) { if (l.Count == 0) return 0; float w = l[l.Count - 1].Limit ? 0 : SlotAt(0) + SlotGap * u; for (int i = 0; i < l.Count; i++) w += SlotW(l, i) + (i > 0 ? SlotGap * u : 0); return w; }
        float SlotW(List<Painter.Meter> l, int i) { return Math.Max(SlotAt(Slot(l, i)), MeterW(l[i])); }

        // The room at the end of the last line of a machine's AI accounts: what a low card's head has no room for stands there where all
        // of it fits, so it takes no line from the jobs.
        float Beside(Machine m, float x, float right)
        {
            if (m.Day == null || m.Day.Accounts == null) return 0;
            float first = x + titleW + 12 * u, ax = first, stop = string.IsNullOrEmpty(m.DayWarning) ? right : right - Wide(m.DayWarning, body) - 12 * u;
            foreach (FeedAccount a in m.Day.Accounts)
            {
                float w = Wide(AccountText(m, a), body) + 20 * u;
                if (ax + w > stop && ax > first) { ax = first; stop = right; }
                ax += w + 8 * u;
            }
            return stop - ax;
        }

        // Where the values beside the labels of a card start, and where the words about the last 24 hours end: the end of that line has room
        // for when the machine was last seen, the bar gets shorter for it.
        float LabelEnd(float x, bool none)
        {
            float lx = 0; foreach (string t in new string[] { "Today:", "Last 24 h:", "Day plan:", none ? "AI accounts:" : "" }) lx = Math.Max(lx, x + Wide(t, bold) + 12 * u);
            return lx;
        }
        float LastDayEnd(Machine m, float x)
        {
            string[] l = m.Day == null ? new string[] { m.NoPlan, "" } : LastDay(m.Day); float lx = LabelEnd(x, m.Day == null || m.Day.Accounts == null);
            return l[1].Length == 0 ? lx + Wide(l[0], body) : lx + Wide(l[0], bold) + Wide(" · ", body) + Wide(l[1], bold);
        }

        // The gauges, each a label and value over a thin bar: equal cells across the card, on a card 2 columns wide 2 over
        // each table; tight (a low card's head): slots that end at right, alike on every card, as many as fit; the others go to rest.
        void Gauges(Machine m, float x, float right, float y, bool off, bool tight, List<string> rest)
        {
            List<Painter.Meter> l = Meters(m, tight); int n = l.Count; bool halves = !tight && n == 4 && right - x > 1.5f * room;
            float gap = (tight ? SlotGap : 16) * u, th = (tight ? HeadH : 21) * u, w = halves ? (room - gap) / 2 : (right - x - (n - 1) * gap) / n, cx = x;
            if (tight)
            {
                // 3 times "no reading" is too wide here: say it once.
                if (SlotsW(l) > right - x && !l.Exists(t => !t.Limit && t.Pct.HasValue))
                {
                    l.RemoveAll(t => !t.Limit); l.Insert(0, new Painter.Meter { Label = (m.IsAndroid ? "Battery" : "CPU") + ", RAM and disk", Value = Painter.NoReading });
                }
                while (l.Count > 1 && SlotsW(l) > right - x) { rest.Add(l[0].Label + " " + l[0].Value); l.RemoveAt(0); dropped++; }
                cx = right - SlotsW(l);
            }
            for (int i = 0; i < l.Count; i++)
            {
                Painter.Meter t = l[i]; if (tight) w = SlotW(l, i);
                bool read = t.Pct.HasValue, warn = t.Level == "yellow" || t.Level == "red";
                float vx = Say(t.Label, body, Palette.Muted(dark), cx, cx + w, y, th) + 6 * u;
                vx = Say(t.Value, read ? bold : body, !read ? Palette.Muted(dark) : warn ? Palette.DayInk(t.Level, dark) : Palette.Text(dark), vx, cx + w, y, th);
                if (!tight && t.Suffix.Length > 0 && vx + Wide(t.Suffix, body) <= cx + w) Say(t.Suffix, body, Palette.Muted(dark), vx, cx + w, y, th);
                RectangleF track = new RectangleF(cx, y + (tight ? 27 : 22) * u, w, (tight ? 4 : 5) * u);
                if (paint && !read) Painter.NoTrack(g, track, dark, scale);
                else if (paint)
                {
                    Painter.Fill(g, Palette.Track(dark), track, track.Height / 2);
                    float frac = (float)Math.Max(0, Math.Min(1, t.Pct.Value / 100));
                    Color c = off ? Palette.Alpha(Palette.Muted(dark), 150) : warn ? Palette.DayMark(t.Level, dark) : t.Limit ? Palette.Dot("green") : Palette.Metric(t.Label.StartsWith("Disk", StringComparison.Ordinal) ? "Disk" : t.Label, dark);
                    if (frac > 0) Painter.GradientBar(g, c, new RectangleF(track.X, track.Y, Math.Max(track.Height, w * frac), track.Height), track.Height / 2);
                }
                cx = halves && i == 1 ? right - room : cx + w + gap;
            }
        }

        // 1 quiet line with the rest: what the head had no room for, the limit's reset, score, Docker, CI, runs; the 15-day uptime
        // bars at its end.
        void Facts(Machine m, float x, float right, float y, bool off, List<string> head, List<string> last)
        {
            Color muted = Palette.Muted(dark); float h = LineH * u, stop = right;
            if (m.UptimeDays != null && m.UptimeDays.Length > 0)
            {
                float bw = 5 * u, step = 8 * u, bh = 14 * u, bx = right - m.UptimeDays.Length * step + (step - bw);
                stop = SayRight(MachineFilter.UptimeText(m) + (m.UptimePct.HasValue ? " up, 15 days" : ""), body, muted, x, bx - 10 * u, y, h) - 16 * u;
                for (int i = 0; paint && i < m.UptimeDays.Length; i++)
                {
                    RectangleF t = new RectangleF(bx + i * step, y + (h - bh) / 2, bw, bh); double? v = m.UptimeDays[i];
                    Painter.Fill(g, Palette.Track(dark), t, 1.5f * u);
                    if (v.HasValue) { float vh = Math.Max(2 * u, (float)(bh * Math.Max(0, Math.Min(1, v.Value)))); Painter.Fill(g, Palette.Dot(Painter.UptimeLevel(v.Value)), new RectangleF(t.X, t.Bottom - vh, bw, vh), 1.5f * u); }
                }
            }
            List<string> l = new List<string>(head);
            if (m.Usage != null && m.Usage.Ok && m.Usage.SessionReset.Length > 0) l.Add("5-hour limit resets " + ResetClock(m.Usage.SessionReset));
            // The number itself stands in the "Today:" line; here is why there is none.
            if (m.Score != null && !m.Score.Value.HasValue)
            {
                string sc = Scores.NoReading(m.Score);
                l.Add("score " + (Wide("score " + sc, body) > stop - x ? Painter.NoReading : sc));
            }
            foreach (string[] c in Painter.Facts(m, off).Cells) if (c[0] != "5-hour") l.Add(c[0] + " " + c[1]);
            if (m.PoolJobs.Count > 0) l.Add("pool " + Painter.PoolText(m));
            if (m.Headless > 0) l.Add(Painter.N(m.Headless.Value, "claude -p run", "claude -p runs"));
            if (m.Work != null && m.Work.Ok && m.Work.Runs.Count > 0) l.Add(Painter.N(m.Work.Runs.Count, "work-hours run", "work-hours runs"));
            l.AddRange(last);
            string fit = Fit(m, l, stop - x, new RectangleF(x, y, right - x, h));
            if (fit.Length > 0) Say(fit, body, muted, x, stop, y, h);
        }

        // Active: filled, with its running jobs (an old feed: only outlined). Ready: a neutral outline. Not ready: a warning outline.
        void AccountChip(FeedAccount a, string t, RectangleF r)
        {
            bool active = a.Active == true, on = active && !old, need = !active && a.Ready == false;
            if (paint)
            {
                if (on) Painter.Fill(g, Palette.Link(dark), r, r.Height / 2);
                else Painter.Outline(g, need ? Palette.DayMark("yellow", dark) : Palette.Alpha(active ? Palette.Link(dark) : Palette.Muted(dark), 150), RectangleF.Inflate(r, -0.6f * scale, -0.6f * scale), r.Height / 2, 1.2f * scale);
            }
            Color ink = on ? (dark ? Palette.ChipInk : Color.White) : need ? Palette.DayInk("yellow", dark) : Palette.Text(dark);
            Say(t, on ? bold : body, ink, r.X + 10 * u, r.Right - 2 * u, r.Y, r.Height);
        }

        // The last 24 hours as 1 bar in 2 parts.
        void Split(int ok, int bad, RectangleF r)
        {
            long total = (long)ok + bad;
            if (r.Width < 40 * u || ok < 0 || bad < 0 || total <= 0) return;
            float gap = ok > 0 && bad > 0 ? 2 * u : 0, a = (float)((r.Width - gap) * (double)ok / total);
            if (ok > 0 && bad > 0) a = Math.Max(r.Height, Math.Min(r.Width - gap - r.Height, a));
            if (ok > 0) Painter.Fill(g, Palette.Dot("green"), new RectangleF(r.X, r.Y, a, r.Height), r.Height / 2);
            if (bad > 0) Painter.Fill(g, Palette.DayMark("red", dark), new RectangleF(r.X + a + gap, r.Y, r.Width - a - gap, r.Height), r.Height / 2);
        }

        // A job's state as a shape, so it never depends on colour alone.
        void StateMark(string state, RectangleF r)
        {
            Color c = StateInk(state); float w = 1.8f * u;
            if (state == "running") { Painter.Fill(g, Palette.Alpha(c, 70), RectangleF.Inflate(r, 2 * u, 2 * u), r.Width); Painter.Fill(g, c, r, r.Width / 2); return; }
            if (state == "waiting") { Painter.Outline(g, c, RectangleF.Inflate(r, -w / 2, -w / 2), r.Width / 2, w); return; }
            using (Pen p = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (state == "succeeded") g.DrawLines(p, new PointF[] { new PointF(r.X, r.Y + r.Height * 0.55f), new PointF(r.X + r.Width * 0.38f, r.Bottom - r.Height * 0.08f), new PointF(r.Right, r.Y + r.Height * 0.1f) });
                else if (state == "failed") { g.DrawLine(p, r.X + w / 2, r.Y + w / 2, r.Right - w / 2, r.Bottom - w / 2); g.DrawLine(p, r.X + w / 2, r.Bottom - w / 2, r.Right - w / 2, r.Y + w / 2); }
                else g.DrawLine(p, r.X, r.Y + r.Height / 2, r.Right, r.Y + r.Height / 2);
            }
        }

        // The day plan: 1 table, or on a card 2 columns wide 2 side by side, each with half the rows. Returns where the whole
        // plan would end.
        float Plan(Machine m, int index, List<FeedJob> jobs, bool open, float x, float lx, float right, float y, float bottom)
        {
            hiddenNow = 0;
            Color text = Palette.Text(dark), muted = Palette.Muted(dark); float rh = RowH * u, step = NextLine * u;
            Rule(x, right, y); y += 2 * u;
            if (jobs.Count == 0)
            {
                Say("Day plan:", bold, text, x, right, y, lh);
                Say(m.Day == null ? m.NoPlan : m.Day.Jobs == null ? "unknown" : "no job today", body, muted, lx, right, y, lh);
                return y + lh;
            }
            // Each job's title and result in lines, its repo after the title or on a line of its own: its row's height.
            int n = jobs.Count, shown = n, left; bool two = right - x > 1.5f * room, more;
            List<string>[] title = new List<string>[n], result = new List<string>[n]; bool[] own = new bool[n]; float[] h = new float[n];
            for (int i = 0; i < n; i++)
            {
                title[i] = Wrap(PlanFeed.Known(jobs[i].Title), body, jobW, 3); result[i] = Wrap(Result(jobs[i]), bold, colW[4], 3);
                own[i] = !string.IsNullOrEmpty(jobs[i].Repo) && Wide(title[i][title[i].Count - 1], body) + Wide(" · " + jobs[i].Repo, body) > jobW;
                h[i] = rh + (Math.Max(title[i].Count + (own[i] ? 1 : 0), result[i].Count) - 1) * step;
            }
            // As many jobs as fit; the rest stand behind 1 row, at the end of the last table.
            float whole = 0;
            for (; ; shown--)
            {
                left = two ? (shown + 1) / 2 : shown; more = open || shown < n;
                float[] tall = new float[2]; for (int i = 0; i < shown; i++) tall[i < left ? 0 : 1] += h[i];
                if (more) tall[shown > left ? 1 : 0] += rh;
                float end = y + lh + Math.Max(tall[0], tall[1]);
                if (shown == n) whole = end;
                if (open || shown == 0 || end <= bottom + 0.5f) break;
            }
            hiddenNow = n - shown;
            int tables = shown > left ? 2 : 1;
            for (int k = 0, i = 0; k < tables; k++)
            {
                float tx = k == 0 ? x : right - room, jx = tx + 20 * u, jr = jx + jobW, ty = y, cx = jr + colGap;
                Say(k == 0 ? "Day plan" : "Day plan, continued", bold, text, tx, jr, ty, lh);
                for (int c = 0; c < 5; c++) { Say(Titles[c], body, muted, cx, cx + colW[c], ty, lh); cx += colW[c] + colGap; }
                ty += lh;
                for (; i < (k == 0 ? left : shown); ty += h[i++])
                {
                    FeedJob j = jobs[i]; float s = 9 * u, end = jx, ly = ty;
                    Rule(tx, tx + room, ty);
                    if (paint) StateMark(j.State, new RectangleF(tx + 1 * u, ty + (rh - s) / 2, s, s));
                    foreach (string t in title[i]) { end = Say(t, body, text, jx, jr, ly, rh); ly += step; }
                    if (own[i]) Say(j.Repo, body, muted, jx, jr, ly, rh);
                    else if (!string.IsNullOrEmpty(j.Repo)) Say(" · " + j.Repo, body, muted, end, jr, ly - step, rh);
                    string[] cells = Cells(j); cx = jr + colGap;
                    for (int c = 0; c < 4; c++) { Say(cells[c], body, text, cx, cx + colW[c], ty, rh); cx += colW[c] + colGap; }
                    ly = ty;
                    foreach (string t in result[i]) { Say(t, bold, StateInk(j.State), cx, cx + colW[4], ly, rh); ly += step; }
                }
                if (!more || k < tables - 1) continue;
                Rule(tx, tx + room, ty);
                Say(open ? "Show fewer" : More(jobs, shown), bold, Palette.Link(dark), jx, tx + room, ty, rh);
                Toggles.Add(new KeyValuePair<Rectangle, int>(Rectangle.Round(new RectangleF(tx, ty, room, rh)), index));
            }
            return whole;
        }
    }

    // ------------------------------------------------------------------ the extended view: every machine's day, in a real window
    // A normal, resizable window that DayView fills with the machines' cards. It scrolls only when a plan or a score's lines
    // are opened or the window is small, keeps its scroll position and what is opened when a new round lands, and stays open
    // until closed.
    internal sealed class DetailsForm : Form
    {
        sealed class ScrollPanel : Panel
        {
            public ScrollPanel() { SetStyle(ControlStyles.Selectable, true); TabStop = true; AutoScroll = true; DoubleBuffered = true; }
            // The wheel scrolls the view as soon as the pointer is over it.
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        }

        readonly ScrollPanel panel = new ScrollPanel();
        readonly PictureBox pic = new PictureBox();
        readonly ToolTip tip = new ToolTip { ShowAlways = true };   // the whole text of what a line cuts or leaves out
        readonly List<string> opened = new List<string>(), told = new List<string>();   // the machines whose whole plan is shown; whose score lines are
        Snapshot snap; DayView view; bool dark, checking; float scale = 1f; Size drawn; Icon appIcon;
        internal DateTimeOffset? Now;                        // the tests' fixed time; null = this moment
        internal DayView View { get { return view; } }

        public DetailsForm()
        {
            Text = "Machines · all work";
            FormBorderStyle = FormBorderStyle.Sizable; StartPosition = FormStartPosition.Manual; ShowInTaskbar = true;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }
            pic.SizeMode = PictureBoxSizeMode.AutoSize; pic.Location = Point.Empty;
            pic.MouseEnter += delegate { panel.Focus(); };
            panel.Dock = DockStyle.Fill;
            panel.Controls.Add(pic);
            Controls.Add(panel);
            pic.MouseMove += delegate(object o, MouseEventArgs e) { pic.Cursor = view != null && Math.Max(At(view.Toggles, e.Location), At(view.ScoreToggles, e.Location)) >= 0 ? Cursors.Hand : Cursors.Default; Painter.ShowTip(tip, pic, view == null ? "" : Painter.TipAt(view.Parts, e.Location)); };
            pic.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ClickAt(e.Location); };
            Resize += delegate { if (snap != null && WindowState != FormWindowState.Minimized && ClientSize != drawn) Render(); };
        }

        // The machine whose row or words of this list are at p; -1 = none.
        static int At(List<KeyValuePair<Rectangle, int>> places, Point p)
        {
            foreach (KeyValuePair<Rectangle, int> t in places) if (t.Key.Contains(p)) return t.Value;
            return -1;
        }

        // A click on "+N more" or "Show fewer", or on "Show how the score was made" or "Hide how the score was made".
        internal void ClickAt(Point p)
        {
            if (view == null) return;
            int plan = At(view.Toggles, p), score = At(view.ScoreToggles, p);
            Toggle(plan);
            if (plan < 0) Flip(told, score);
        }

        // Shows a machine's whole plan, or as much as fits.
        internal void Toggle(int machine) { Flip(opened, machine); }

        void Flip(List<string> shown, int machine)
        {
            if (snap == null || machine < 0 || machine >= snap.Machines.Count) return;
            string name = snap.Machines[machine].Name;
            if (!shown.Remove(name)) shown.Add(name);
            Render();
        }

        // The window's title: when the data is from, and what is wrong with all of it.
        internal static string Caption(Snapshot s, bool checking, DateTimeOffset now)
        {
            double age = (now - s.At).TotalMinutes;
            bool noNet = Rules.HasNoNetwork(s);
            return "Machines · all work · " + (checking ? "checking now, last update " : "updated ") + UsageInfo.Clock(s.At).ToString("HH:mm", CultureInfo.InvariantCulture)
                + (age >= Painter.StaleFootMinutes ? " (" + Rules.Ago(age) + ")" : "")
                + (noNet ? " · " + Painter.NoNetworkAlert
                    : s.OlympusOk ? "" : " · Olympus not reached (" + (!string.IsNullOrEmpty(s.OlympusError) ? s.OlympusError : "no answer") + "): readings come from the widget's own check")
                + (!string.IsNullOrEmpty(s.ConfigError) ? " · " + s.ConfigError : "")
                + (!noNet && s.CallsShortUntil.HasValue ? " · " + Painter.CallsShort(s) : "");
        }

        public void Display(Snapshot s, bool dark, float scale, bool checking)
        {
            bool themeChanged = dark != this.dark || !IsHandleCreated;
            snap = s; this.dark = dark; this.scale = scale; this.checking = checking;
            if (themeChanged)
            {
                BackColor = Palette.Card(dark); panel.BackColor = Palette.Card(dark);
                int on = dark ? 1 : 0;   // DWMWA_USE_IMMERSIVE_DARK_MODE: a dark title bar on the dark theme
                try { Native.DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
            }
            Render();
        }

        void Render()
        {
            if (snap == null) return;
            Point at = panel.AutoScrollPosition;
            DateTimeOffset now = Now ?? DateTimeOffset.Now;
            drawn = ClientSize; Text = Caption(snap, checking, now);
            bool[] open = snap.Machines.ConvertAll(delegate(Machine m) { return opened.Contains(m.Name); }).ToArray(), how = snap.Machines.ConvertAll(delegate(Machine m) { return told.Contains(m.Name); }).ToArray();
            Bitmap b;
            view = DayView.Draw(snap, dark, scale, Math.Max(200, drawn.Width), Math.Max(1, drawn.Height), open, how, now, out b);
            // Taller than the window: drawn again beside the scroll bar it needs.
            if (b.Height > drawn.Height) { b.Dispose(); view = DayView.Draw(snap, dark, scale, Math.Max(200, drawn.Width - SystemInformation.VerticalScrollBarWidth), Math.Max(1, drawn.Height), open, how, now, out b); }
            Image old = pic.Image;
            pic.Image = b;
            if (old != null) old.Dispose();
            panel.AutoScrollPosition = new Point(-at.X, -at.Y);
        }

        // For --test-ux: how the cards sit in the real window.
        public string Check()
        {
            Size p = pic.Image.Size; Rectangle last = view.Rects[view.Rects.Length - 1], first = view.Rects[0]; int bar = panel.ClientSize.Width < ClientSize.Width ? 1 : 0;
            int gut = (int)Math.Round(DayView.Gutter * scale);
            bool band = first.X == gut && first.Y == gut && p.Width - last.Right == gut && p.Height - last.Bottom == gut;
            return (p.Width == panel.ClientSize.Width ? "as wide as the window" : "width " + p.Width + " in " + panel.ClientSize.Width) + ", " + (p.Height == ClientSize.Height && bar == 0 ? "as tall, no scroll bar" : p.Height > ClientSize.Height && bar == 1 && panel.DisplayRectangle.Height >= p.Height ? "taller, scrolls" : "height " + p.Height + " in " + ClientSize.Height)
                + ", " + (band ? "the gutter all around" : "uneven bands");
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (pic.Image != null) { pic.Image.Dispose(); pic.Image = null; }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (pic.Image != null) { pic.Image.Dispose(); pic.Image = null; }
                if (appIcon != null) { appIcon.Dispose(); appIcon = null; }
                tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------ "Show all machines": a sortable, filterable list
    // As the CI widget's "Show all" window: a search box (every word must match), filters, a count, a list sorted by a
    // click on a column title, and the choices saved in settings.txt. The filter and sort are pure, for the tests.
    internal static class MachineFilter
    {
        public static readonly string[] SortKeys = { "name", "state", "score", "os", "seen", "jobs", "cpu", "disk", "uptime" };

        public static string OsFamily(Machine m)
        {
            if (m.IsMac) return "macOS";
            if (m.IsAndroid) return "Android";
            if (m.Os.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0 || m.Kind == "win" || m.Kind == "local") return "Windows";
            return "Linux";
        }

        public static double? Disk(Machine m)
        {
            double? max = null;
            foreach (double[] d in m.Disks)
            {
                if (d == null || d.Length < 2) continue;
                if (double.IsNaN(d[0]) || double.IsInfinity(d[0]) || double.IsNaN(d[1]) || double.IsInfinity(d[1])) continue;
                if (d[1] > 0 && d[0] >= 0) { double p = d[0] / d[1] * 100; if (!max.HasValue || p > max.Value) max = p; }
            }
            return max;
        }

        // search: every word must appear in the name, code, OS, state, problems, the check's error, the running jobs
        // (title, repo, account, model, thinking mode) or the busy runners (case-insensitive). state: "", "working", "idle",
        // "no data" or "offline". os: "", "windows", "linux", "macos" or "android". sort: one of SortKeys, or "" for the configured order.
        public static List<Machine> Apply(List<Machine> ms, string search, string state, string os, string sort)
        {
            List<Machine> list = new List<Machine>();
            if (ms == null) return list;
            string[] words = (search ?? "").Trim().ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string level = state == "working" ? "green" : state == "idle" || state == "no data" ? "yellow" : state == "offline" ? "red" : "";
            foreach (Machine m in ms)
            {
                if (m == null) continue;
                if (level.Length > 0 && (m.Level != level || m.NoData != (state == "no data"))) continue;
                if (!string.IsNullOrEmpty(os) && !string.Equals(OsFamily(m), os, StringComparison.OrdinalIgnoreCase)) continue;
                StringBuilder hay = new StringBuilder();
                hay.Append(m.Name + " " + m.Code + " " + m.Os + " " + OsFamily(m) + " " + Rules.StateLine(m) + " " + Rules.Word(m) + " " + m.ProbeError
                    + " " + (m.Problems != null ? string.Join(" ", m.Problems.ToArray()) : "")
                    + " " + (m.CiBusyNames != null ? string.Join(" ", m.CiBusyNames.ToArray()) : ""));
                foreach (FeedJob x in m.JobsNow) hay.Append(" " + x.Title + " " + x.Repo + " " + x.Who);
                string h = hay.ToString().ToLowerInvariant();
                bool all = true;
                foreach (string w in words) if (h.IndexOf(w, StringComparison.Ordinal) < 0) { all = false; break; }
                if (all) list.Add(m);
            }
            Dictionary<Machine, int> order = new Dictionary<Machine, int>();
            for (int i = 0; i < ms.Count; i++) if (ms[i] != null && !order.ContainsKey(ms[i])) order[ms[i]] = i;
            Func<Machine, int> rank = delegate(Machine m) { return m.Level == "green" ? 0 : m.Level == "yellow" ? 1 : 2; };
            // Numbers sort largest first (the busiest, the fullest, the oldest heartbeat); a missing number sorts last.
            Func<double?, double?, int> desc = delegate(double? a, double? b) { return a.HasValue && b.HasValue ? b.Value.CompareTo(a.Value) : a.HasValue ? -1 : b.HasValue ? 1 : 0; };
            Comparison<Machine> cmp;
            switch (sort)
            {
                case "name": cmp = delegate(Machine a, Machine b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); }; break;
                case "state": cmp = delegate(Machine a, Machine b) { return rank(a).CompareTo(rank(b)); }; break;
                case "score": cmp = delegate(Machine a, Machine b) { return desc(a.Score == null ? null : (double?)a.Score.Value, b.Score == null ? null : (double?)b.Score.Value); }; break;
                case "os": cmp = delegate(Machine a, Machine b) { return string.Compare(a.Os, b.Os, StringComparison.OrdinalIgnoreCase); }; break;
                case "seen": cmp = delegate(Machine a, Machine b) { return desc(Seen(a).HasValue ? (double?)Seen(a).Value.ToUnixTimeSeconds() : null, Seen(b).HasValue ? (double?)Seen(b).Value.ToUnixTimeSeconds() : null); }; break;
                case "jobs": cmp = delegate(Machine a, Machine b) { return desc(a.RunningJobs, b.RunningJobs); }; break;
                case "cpu": cmp = delegate(Machine a, Machine b) { return desc(a.Cpu, b.Cpu); }; break;
                case "disk": cmp = delegate(Machine a, Machine b) { return desc(Disk(a), Disk(b)); }; break;
                // The least reachable first: that is the one to look at.
                case "uptime": cmp = delegate(Machine a, Machine b) { return a.UptimePct.HasValue && b.UptimePct.HasValue ? a.UptimePct.Value.CompareTo(b.UptimePct.Value) : a.UptimePct.HasValue ? -1 : b.UptimePct.HasValue ? 1 : 0; }; break;
                default: cmp = delegate(Machine a, Machine b) { return 0; }; break;
            }
            // Ties keep the configured order, so the list never jumps between refreshes.
            list.Sort(delegate(Machine a, Machine b) { int c = cmp(a, b); return c != 0 ? c : order[a].CompareTo(order[b]); });
            return list;
        }

        // The last Olympus heartbeat, when there is one.
        public static DateTimeOffset? Seen(Machine m) { return m.Hb ? m.LastSeen : null; }

        public static string UptimeText(Machine m)
        {
            return m.UptimePct.HasValue ? (m.UptimePct.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %" : "no history yet";
        }

        // The state with its whole reason, without "seen ...": the next column but 2 has that.
        static string ListState(Machine m) { string t = Rules.StateLine(m); int at = t.LastIndexOf(" · seen ", StringComparison.Ordinal); return at > 0 && Seen(m).HasValue ? t.Substring(0, at) : t; }

        public static string[] Cells(Machine m, DateTimeOffset now)
        {
            double? disk = Disk(m);
            return new string[] {
                m.Name + (m.Kind == "local" ? " (this PC)" : ""), ListState(m), m.Score == null ? "" : Scores.Text(m.Score.Value), m.Os,
                Seen(m).HasValue ? Rules.Ago((now - Seen(m).Value).TotalMinutes) : m.IsAndroid ? "" : "no heartbeat",
                m.RunningJobs.HasValue ? m.RunningJobs.Value.ToString(CultureInfo.InvariantCulture) : m.NoPlan,
                m.Cpu.HasValue ? Rules.Pct(m.Cpu.Value) : m.IsAndroid ? "" : Painter.NoReading, disk.HasValue ? Rules.Pct(disk.Value) : Painter.NoReading,
                UptimeText(m), string.Join("; ", Notes(m).ToArray()) };
        }

        // The heartbeat badge (the card shows it as a chip in the head) first, then the problems.
        static List<string> Notes(Machine m)
        {
            List<string> l = new List<string>();
            if (!string.IsNullOrEmpty(m.HbBadge)) l.Add(char.ToUpperInvariant(m.HbBadge[0]) + m.HbBadge.Substring(1));
            if (m.Problems != null) l.AddRange(m.Problems);
            return l;
        }
    }

    internal sealed class AllMachinesForm : Form
    {
        readonly TextBox search = new TextBox();
        readonly ComboBox state = new ComboBox(), os = new ComboBox();
        readonly Label count = new Label();
        readonly ListView list = new ListView();
        readonly Settings settings;
        readonly System.Windows.Forms.Timer saveSoon = new System.Windows.Forms.Timer();
        Snapshot snap = new Snapshot();
        string sort;
        bool loading;
        int stateW;   // the State column is as wide as its longest text, so no state or reason is cut
        Icon appIcon;
        public bool NoSave;   // --render-sample: never write settings.txt

        static readonly string[] Columns = { "Machine", "State", "Score", "OS", "Seen", "Running jobs", "CPU", "Disk", "Uptime (15 days)", "Problems" };
        static readonly string[] ColumnSort = { "name", "state", "score", "os", "seen", "jobs", "cpu", "disk", "uptime", "" };
        static readonly int[] ColumnW = { 150, 210, 60, 130, 95, 95, 75, 75, 110, ProblemsMinWidth };
        static readonly string[] StateKeys = { "", "working", "idle", "no data", "offline" };
        static readonly string[] OsKeys = { "", "windows", "linux", "macos", "android" };

        public AllMachinesForm(Settings s)
        {
            settings = s;
            sort = s.ViewSort;
            Text = "Machines widget: all machines";
            Font uiFont = new Font("Segoe UI", 9f);
            Font = uiFont;
            Disposed += delegate { uiFont.Dispose(); };
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1280, 420);
            MinimumSize = new Size(640, 260);
            ShowInTaskbar = true;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top; bar.Height = 40; bar.Padding = new Padding(8, 8, 8, 4); bar.WrapContents = false;
            Label sl = new Label(); sl.Text = "Search"; sl.AutoSize = true; sl.Margin = new Padding(0, 6, 4, 0);
            search.Width = 260; search.Text = s.ViewSearch;
            search.AccessibleName = "Search machines";
            Label tl = new Label(); tl.Text = "State"; tl.AutoSize = true; tl.Margin = new Padding(12, 6, 4, 0);
            state.DropDownStyle = ComboBoxStyle.DropDownList; state.Width = 120; state.AccessibleName = "State filter";
            state.Items.AddRange(new object[] { "All", "Working", "Idle", "No data", "Offline" });
            Label ol = new Label(); ol.Text = "OS"; ol.AutoSize = true; ol.Margin = new Padding(12, 6, 4, 0);
            os.DropDownStyle = ComboBoxStyle.DropDownList; os.Width = 120; os.AccessibleName = "OS filter";
            os.Items.AddRange(new object[] { "All", "Windows", "Linux", "macOS", "Android" });
            count.AutoSize = true; count.Margin = new Padding(16, 6, 0, 0);
            bar.Controls.AddRange(new Control[] { sl, search, tl, state, ol, os, count });

            list.Dock = DockStyle.Fill; list.View = View.Details; list.FullRowSelect = true; list.HideSelection = false;
            list.AccessibleName = "Machines";
            for (int i = 0; i < Columns.Length; i++) list.Columns.Add(Columns[i], ColumnW[i]);
            list.ColumnClick += delegate(object o, ColumnClickEventArgs e) { if (ColumnSort[e.Column].Length > 0) { sort = ColumnSort[e.Column]; Save(); Fill(); } };
            // Problems, the last column, takes the window's spare width, and a row's tooltip shows them whole.
            list.ShowItemToolTips = true;
            list.Resize += delegate { FitLastColumn(); };
            list.ItemActivate += delegate { Open(); };

            Label hint = new Label();
            hint.Dock = DockStyle.Bottom; hint.Height = 24; hint.Padding = new Padding(8, 4, 8, 0);
            hint.Text = "Double-click a machine to open a terminal on it. Click a column title to sort.";
            hint.ForeColor = SystemColors.GrayText;

            Controls.Add(list); Controls.Add(bar); Controls.Add(hint);

            loading = true;
            state.SelectedIndex = Math.Max(0, Array.IndexOf(StateKeys, s.ViewState));
            os.SelectedIndex = Math.Max(0, Array.IndexOf(OsKeys, s.ViewOs));
            loading = false;
            // Search filters at once; the setting is written once typing pauses, not on every key.
            saveSoon.Interval = 600; saveSoon.Tick += delegate { saveSoon.Stop(); Save(); };
            search.TextChanged += delegate { saveSoon.Stop(); saveSoon.Start(); Fill(); };
            FormClosed += delegate { if (saveSoon.Enabled) { saveSoon.Stop(); Save(); } saveSoon.Dispose(); };
            state.SelectedIndexChanged += delegate { if (!loading) { Save(); Fill(); } };
            os.SelectedIndexChanged += delegate { if (!loading) { Save(); Fill(); } };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && appIcon != null) { appIcon.Dispose(); appIcon = null; }
            base.Dispose(disposing);
        }

        string StateKey { get { return StateKeys[Math.Max(0, state.SelectedIndex)]; } }
        string OsKey { get { return OsKeys[Math.Max(0, os.SelectedIndex)]; } }

        void Save()
        {
            if (loading || NoSave) return;
            settings.ViewSearch = search.Text; settings.ViewState = StateKey; settings.ViewOs = OsKey; settings.ViewSort = sort;
            settings.Save();
        }

        public void SetData(Snapshot s)
        {
            snap = s ?? new Snapshot();
            Fill();
        }

        // The selected machine and the first visible one, by name: kept across a refill, so a refresh never loses the place.
        public string SelectedName { get { return list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as string : null; } }

        static ListViewItem MakeRow(Machine m, DateTimeOffset now)
        {
            ListViewItem it = new ListViewItem(MachineFilter.Cells(m, now));
            List<string> tip = new List<string>(m.Problems); if (Rules.Why(m).Length > 0) tip.Insert(0, Rules.StateLine(m));
            if (tip.Count > 0) it.ToolTipText = string.Join(Environment.NewLine, tip.ToArray());
            it.Tag = m.Name;
            it.ForeColor = m.Unseen ? Color.FromArgb(91, 100, 120) : m.Level == "red" ? Color.FromArgb(185, 28, 28) : m.Level == "yellow" ? Color.FromArgb(146, 100, 0) : Color.FromArgb(21, 128, 61);
            it.UseItemStyleForSubItems = false;
            for (int i = 1; i < it.SubItems.Count; i++) it.SubItems[i].ForeColor = i == 1 ? it.ForeColor : SystemColors.WindowText;
            return it;
        }

        void Fill()
        {
            // Ages as of the last round, as the State column says them.
            DateTimeOffset now = snap.At == default(DateTimeOffset) ? DateTimeOffset.Now : snap.At;
            List<Machine> rows = MachineFilter.Apply(snap.Machines, search.Text, StateKey, OsKey, sort);
            string sel = SelectedName;
            string topName = null;
            if (!list.ShowGroups && list.Items.Count > 0) try { if (list.TopItem != null) topName = list.TopItem.Tag as string; } catch { }
            list.BeginUpdate();
            list.Items.Clear();
            list.Groups.Clear();
            if (snap.Register != null && rows.Count > 0)
            {
                list.ShowGroups = true;
                foreach (DeviceGroup dg in DeviceRegister.Group(rows, snap.Register))
                {
                    ListViewGroup grp = new ListViewGroup(dg.Heading, HorizontalAlignment.Left);
                    list.Groups.Add(grp);
                    foreach (Machine m in dg.Machines) { ListViewItem it = MakeRow(m, now); it.Group = grp; list.Items.Add(it); }
                }
            }
            else
            {
                list.ShowGroups = false;
                foreach (Machine m in rows) list.Items.Add(MakeRow(m, now));
            }
            ListViewItem top = null;
            foreach (ListViewItem it in list.Items)
            {
                string n = it.Tag as string;
                if (sel != null && n == sel) { it.Selected = true; it.Focused = true; }
                if (topName != null && n == topName && top == null) top = it;
            }
            int w = 0; foreach (Machine m in snap.Machines) w = Math.Max(w, TextRenderer.MeasureText(MachineFilter.Cells(m, now)[1], list.Font).Width + 12);
            if (w != stateW) { stateW = w; list.Columns[1].Width = Math.Max(ColumnW[1], w); FitLastColumn(); }   // a width set by hand stays until the texts change
            list.EndUpdate();
            if (top != null) try { list.TopItem = top; } catch (Exception) { top.EnsureVisible(); }
            else if (list.SelectedItems.Count > 0) list.SelectedItems[0].EnsureVisible();
            count.Text = rows.Count.ToString(CultureInfo.InvariantCulture) + " of " + snap.Machines.Count.ToString(CultureInfo.InvariantCulture) + (snap.Machines.Count == 1 ? " machine" : " machines");
        }

        // The Problems column's width: the list's spare width, at least ProblemsMinWidth.
        internal const int ProblemsMinWidth = 230;
        internal static int LastColumnWidth(int clientWidth, int[] others)
        {
            int used = 0; foreach (int w in others) used += w;
            return Math.Max(ProblemsMinWidth, clientWidth - used - 4);
        }

        void FitLastColumn()
        {
            if (list.Columns.Count < 2) return;
            int[] others = new int[list.Columns.Count - 1];
            for (int i = 0; i < others.Length; i++) others[i] = list.Columns[i].Width;
            list.Columns[list.Columns.Count - 1].Width = LastColumnWidth(list.ClientSize.Width, others);
        }

        // For --test-ux and the render: the count and the rows as shown (not Form.Shown, the event).
        public string ShownText()
        {
            List<string> l = new List<string>();
            foreach (ListViewItem it in list.Items) l.Add(it.Text);
            return count.Text + ": " + string.Join(", ", l.ToArray());
        }

        void Open()
        {
            if (list.SelectedItems.Count == 0) return;
            string name = list.SelectedItems[0].Tag as string;
            Machine m = snap.Machines.Find(delegate(Machine x) { return x.Name == name; });
            if (m != null && !string.IsNullOrEmpty(m.Alias)) Widget.OpenTerminal(m.Alias);
        }
    }

    // ------------------------------------------------------------------ the widget
    internal sealed class Widget : ApplicationContext
    {
        static string OlympusMachines { get { return Collector.OlympusPage; } }

        readonly Layered pill = new Layered(), card = new Layered();
        readonly ToolTip cardTip = new ToolTip { ShowAlways = true }; List<Painter.Part> cardParts = new List<Painter.Part>();   // what the card's rows hold
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        // Opens the card a moment after the pointer stops on the pill (fast, but no flash when it only passes over).
        // While the card is pinned: a click anywhere else closes it, like a Windows flyout.
        readonly System.Windows.Forms.Timer outside = new System.Windows.Forms.Timer();
        readonly Settings cfg = Settings.Load();
        readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
        readonly Collector collector = new Collector();
        Snapshot shown;
        Native.RECT tb, mon, work;
        int trayLeft, ticks, dragStartX, dragOrigX;
        int focus = -1;          // the machine whose pill cell is under the pointer: the card shows it in full
        bool cardBusy;           // whether the shown card said "Checking now"
        Rectangle cardButton;    // the card's "Show more details" button, in screen pixels
        Rectangle[] cardTiles = new Rectangle[0];   // each machine's tile on the card, in screen pixels
        bool[] cardOpen = new bool[0];              // which of them are drawn open
        // The tiles opened or closed by a click (by machine name); the others follow OpenToFit.
        readonly Dictionary<string, bool> tileOpen = new Dictionary<string, bool>();
        DetailsForm details;     // the extended view, while open
        AllMachinesForm allView; // Show all machines, while open
        bool detailsBusy;
        bool outsideWasDown;
        float scale = 1f;
        bool dark = true, hidden, hover, pinned, mouseDown, dragging;
        bool onStrip;            // the pill sits in the shared widget strip (WidgetStrip.cs), not on the taskbar
        bool managed;            // the strip's host (version 2) places the pill: this widget only draws it
        public const string PillId = "fleet";   // the pill's id in the strip's order (WidgetStrip.cs DefaultOrder)
        Point pos;
        string drawn = "";
        // Loaded after config.json, so alerts saved under a machine's former name map to it (MachineConfig.Canonical).
        readonly OfflineAlerts alerts;

        // A pill on another monitor's taskbar (Show on every taskbar, as in the AI usage widgets). The main pill is
        // `pill`, in the widget strip or on the primary taskbar; these follow it and cannot be dragged.
        internal sealed class Bar
        {
            public Layered Win; public IntPtr Handle; public Native.RECT Tb, Mon, Work; public float Scale = 1f;
            public Point Pos; public bool Want; public string Drawn = "";
        }
        readonly List<Bar> extras = new List<Bar>();
        Bar active;     // the pill the pointer used last: the card, the hover and the menu follow it (null = the main pill)
        Bar hoverBar;   // the other-taskbar pill under the pointer
        Layered AWin { get { return active != null ? active.Win : pill; } }
        Native.RECT ATb { get { return active != null ? active.Tb : tb; } }
        Native.RECT AMon { get { return active != null ? active.Mon : mon; } }
        Native.RECT AWork { get { return active != null ? active.Work : work; } }
        float AScale { get { return active != null ? active.Scale : scale; } }

        public Widget()
        {
            dark = ReadDark();
            Collector.IntervalSec = cfg.IntervalSec;
            // config.json (the machines to show) and the uptime history: only the running widget reads and writes them.
            collector.LiveConfig = true; collector.CheckConfig(); MachineConfig.EnsureExample();
            // history.json and alerts.json keys map former names through the config just loaded, so they load after it.
            collector.History = UptimeHistory.Load(Path.Combine(Log.Dir, "history.json"));
            alerts = OfflineAlerts.Load();
            collector.AfterRound = delegate(Snapshot s)
            {
                alerts.Round(s.Machines, cfg, s.At.ToUnixTimeSeconds(), delegate(string title, string text) { return Toast.Send(title, text, OlympusMachines); }, s.NoNetwork);
            };
            pill.MouseDown += PillMouseDown; pill.MouseMove += PillMouseMove; pill.MouseUp += PillMouseUp;
            card.MouseUp += CardMouseUp; card.MouseMove += delegate(object o, MouseEventArgs e) { Painter.ShowTip(cardTip, card, Painter.TipAt(cardParts, e.Location)); };
            shown = Placeholder(File.Exists(Scores.TokenPath));
            collector.Start();
            Housekeep();
            timer.Interval = 500; timer.Tick += OnTick; timer.Start();
            outside.Interval = 50; outside.Tick += OutsideTick;
        }

        internal static Snapshot Placeholder() { return Placeholder(false); }

        // scored: a score token is saved, so the first-run pill already has its score row ("–", not read yet) and keeps
        // its layout and width when the first scores arrive.
        internal static Snapshot Placeholder(bool scored)
        {
            Snapshot s = new Snapshot(); s.Machines = Machine.All(); s.At = DateTimeOffset.Now; s.OlympusOk = true;
            // Until the first round ends: this PC is up, the others are not reachable yet; every row says "not checked yet".
            foreach (Machine m in s.Machines) if (m.Kind == "local") { m.Level = "yellow"; m.State = "not checked yet"; }
            Scores.Apply(s.Machines, scored, null, null, "", s.At);
            return s;
        }

        string Levels() { return Painter.PillKey(shown.Machines); }

        string Speech()
        {
            List<string> p = new List<string>();
            foreach (Machine m in shown.Machines)
                p.Add(m.Name + " " + Rules.Word(m) + (Painter.HasProblem(m) ? ", " + Painter.N(m.Problems.Count, "problem", "problems") : "") + (m.Score == null ? "" : ", score " + (m.Score.Value.HasValue ? m.Score.Value.Value.ToString(CultureInfo.InvariantCulture) : Scores.NoReading(m.Score))));
            return "Machines: " + string.Join(", ", p.ToArray());
        }

        // ------------------------------------------------ drawing
        void Redraw()
        {
            if (hidden) return;
            // Show before painting: showing a layered window resets it to the form's default size, which a paint undoes.
            if (!pill.Shown2) { pill.ShowQuiet(); drawn = ""; }
            // Managed: the strip's host may have moved the pill since the last tick; draw where it is now.
            if (managed && !dragging) { SyncPlaced(); pos = Kept(PillSize()); }
            string key = Levels() + "|" + dark + "|" + scale + "|" + hover + "|" + pos + "|" + cfg.Compact;
            if (key != drawn)
            {
                using (Bitmap b = Painter.Pill(shown.Machines, dark, scale, hover || dragging, cfg.Compact)) pill.Present(b, pos.X, pos.Y);
                pill.Text = Speech();
                drawn = key;
            }
        }

        void RedrawExtras()
        {
            foreach (Bar b in extras)
            {
                if (!b.Want) { if (b.Win.Shown2) b.Win.HideQuiet(); continue; }
                if (!b.Win.Shown2) { b.Win.ShowQuiet(); b.Drawn = ""; }
                string key = Levels() + "|" + dark + "|" + b.Scale + "|" + (hoverBar == b) + "|" + b.Pos + "|" + cfg.Compact;
                if (key == b.Drawn) continue;
                using (Bitmap bm = Painter.Pill(shown.Machines, dark, b.Scale, hoverBar == b, cfg.Compact)) b.Win.Present(bm, b.Pos.X, b.Pos.Y);
                b.Win.Text = Speech();
                b.Drawn = key;
            }
        }

        // The text under the card's last section while alerts are snoozed.
        string Notice()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!cfg.Alerts || cfg.SnoozeUntil <= now) return "";
            string end = OfflineAlerts.SnoozeEnd(cfg.SnoozeUntil, DateTime.Now);
            return end.Length > 0 ? "Alerts snoozed until " + end : "";
        }

        void ShowCard()
        {
            if (hidden && active == null) return;
            SyncPlaced();
            float sc = AScale; Native.RECT w = AWork; Rectangle at = AWin.Placed;
            int gap = 0;   // the card lands exactly on the work area
            cardBusy = collector.Busy;
            if (pinned) outside.Start(); else outside.Stop();
            Rectangle btn;
            // All of the work area of the monitor the pill is on (every Solarity widget's card), drawn CardZoom larger.
            Native.RECT m = AMon;
            int cw = Painter.CardWidth(m.Right - m.Left, w.Right - w.Left, sc), ch = Painter.CardHeight(m.Bottom - m.Top, w.Bottom - w.Top, sc);
            bool?[] user = new bool?[shown.Machines.Count];
            for (int i = 0; i < user.Length; i++) { bool o; if (tileOpen.TryGetValue(shown.Machines[i].Name, out o)) user[i] = o; }
            bool[] open = Painter.OpenToFit(shown, pinned, sc * Painter.CardZoom, cw, ch, focus, cardBusy, DateTimeOffset.Now, Notice(), user);
            Painter.CardFit fit;
            using (Bitmap b = Painter.Card(shown, pinned, dark, sc * Painter.CardZoom, cw, ch, focus, cardBusy, DateTimeOffset.Now, Notice(), open, out btn, out fit))
            {
                Rectangle[] tiles = fit.TileRects; cardParts = fit.Parts;
                int x = at.X + at.Width / 2 - b.Width / 2;
                x = Math.Max(w.Left + gap, Math.Min(w.Right - b.Width - gap, x));
                int y = CardY(ATb, AMon, w, at.Y, b.Height, gap);
                card.Present(b, x, y);   // size and place it first, so it never flashes at the form's default 300 x 300 box
                if (!card.Shown2) card.ShowQuiet();
                cardButton = btn.IsEmpty ? Rectangle.Empty : new Rectangle(x + btn.X, y + btn.Y, btn.Width, btn.Height);
                cardTiles = new Rectangle[tiles.Length];
                for (int i = 0; i < tiles.Length; i++) cardTiles[i] = tiles[i].IsEmpty ? Rectangle.Empty : new Rectangle(x + tiles[i].X, y + tiles[i].Y, tiles[i].Width, tiles[i].Height);
                cardOpen = open;
            }
        }

        // The card's top: above a bottom taskbar, below a top bar (the widget strip, or a taskbar moved to the top),
        // above the pill on a vertical taskbar; never cut off by a short screen.
        internal static int CardY(Native.RECT bar, Native.RECT mon, Native.RECT work, int pillY, int cardH, int gap)
        {
            bool bottomBar = bar.Top > mon.Top + (mon.Bottom - mon.Top) / 2;
            int y;
            if (bar.Height > bar.Width) y = pillY - cardH - gap;
            else y = bottomBar ? bar.Top - cardH - gap : bar.Bottom + gap;
            return Math.Max(work.Top + gap, Math.Min(work.Bottom - cardH - gap, y));
        }

        float DetailsScale()
        {
            if (details != null && !details.IsDisposed && details.IsHandleCreated)
            {
                uint dpi = 0; try { dpi = Native.GetDpiForWindow(details.Handle); } catch { }
                if (dpi > 0) return dpi / 96f;
            }
            return AScale;
        }

        // ------------------------------------------------ the extended view
        void ShowDetails()
        {
            HideCard();
            if (details == null || details.IsDisposed)
            {
                details = new DetailsForm();
                details.FormClosed += delegate { collector.WantWork = false; details = null; };
                // The whole work area of the pill's monitor, maximized there (its restore size is the same area).
                float sc = AScale; Native.RECT wk = AWork;
                details.MinimumSize = new Size((int)(720 * sc), (int)(400 * sc));
                details.Bounds = new Rectangle(wk.Left, wk.Top, wk.Right - wk.Left, wk.Bottom - wk.Top);
                details.WindowState = FormWindowState.Maximized;
            }
            // The work (runs, run times, containers) is collected only while the view is open: start a round now.
            bool have = false;
            foreach (Machine m in shown.Machines) if (m.Work != null) have = true;
            collector.WantWork = true;
            if (!have) collector.Wake();
            detailsBusy = collector.Busy;
            details.Display(shown, dark, DetailsScale(), detailsBusy);
            if (details.WindowState == FormWindowState.Minimized) details.WindowState = FormWindowState.Maximized;
            if (!details.Visible) details.Show();
            details.Activate();
        }

        void ShowAll()
        {
            HideCard();
            if (allView == null || allView.IsDisposed)
            {
                allView = new AllMachinesForm(cfg);
                allView.FormClosed += delegate { allView = null; };
            }
            allView.SetData(shown);
            if (allView.WindowState == FormWindowState.Minimized) allView.WindowState = FormWindowState.Normal;
            if (!allView.Visible) allView.Show();
            allView.Activate();
        }

        // As the CI widget: creates config.json from the example the first time, opens it, and reads it again at once.
        void EditConfig()
        {
            string path = MachineConfig.FilePath;
            try
            {
                if (!File.Exists(path)) { Log.WriteAtomic(path, MachineConfig.Starter(MachineConfig.HostName)); Log.Write("config.json created for this PC (config.example.json shows every key)"); }
            }
            catch (Exception e) { Log.Write("config.json not created: " + e.Message); }
            try { Process.Start(path); }
            catch { try { Process.Start("notepad.exe", "\"" + path + "\""); } catch { } }
            collector.ReloadConfig = true;
        }

        // ------------------------------------------------ placement
        void OnTick(object sender, EventArgs e)
        {
            ticks++;
            HangGuard.Beat();
            SyncPlaced();
            Snapshot s = collector.Latest;
            // A config.json change can make the list shorter: a pointed-at cell past its end means none.
            if (s != null && s != shown && focus >= s.Machines.Count) focus = -1;
            if (s != null && s != shown) { shown = s; if (allView != null) allView.SetData(shown); Redraw(); RedrawExtras(); if (card.Shown2) ShowCard(); if (details != null) { detailsBusy = collector.Busy; details.Display(shown, dark, DetailsScale(), detailsBusy); } }
            else
            {
                if (card.Shown2 && (collector.Busy != cardBusy || ticks % 60 == 0)) ShowCard();   // "Checking now", and the age of old data
                if (details != null && (collector.Busy != detailsBusy || ticks % 60 == 0)) { detailsBusy = collector.Busy; details.Display(shown, dark, DetailsScale(), detailsBusy); }
            }
            if (ticks % 4 == 0) Housekeep(); else { KeepAboveTaskbar(pill); foreach (Bar b in extras) if (b.Want) KeepAboveTaskbar(b.Win); }
            HoverLogic();
        }

        static bool ReadDark()
        {
            try
            {
                object v = Registry.GetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "SystemUsesLightTheme", 0);
                return !(v is int) || (int)v == 0;
            }
            catch { return true; }
        }

        void Housekeep()
        {
            if (ticks % 16 == 0) { bool d = ReadDark(); if (d != dark) { dark = d; drawn = ""; foreach (Bar b in extras) b.Drawn = ""; if (card.Shown2) ShowCard(); if (details != null) details.Display(shown, dark, DetailsScale(), collector.Busy); } }
            IntPtr tray = Native.FindWindowW("Shell_TrayWnd", null);
            // The shared widget strip at the top of the primary monitor (WidgetStrip.cs): Quick Settings lifts the
            // taskbar above every always-on-top window, so the pill sits in the strip and falls back to the taskbar
            // only when the strip is turned off or a full-screen app has hidden it.
            IntPtr strip = SolarityWidgets.Strip.Ensure();
            Native.RECT sr = new Native.RECT();
            onStrip = strip != IntPtr.Zero && Native.GetWindowRect(strip, out sr) && sr.Width > 0 && sr.Height > 0;
            if (onStrip) tb = sr;
            // A version 2 strip host places every pill: then this widget only draws, and never moves its pill itself.
            managed = onStrip && SolarityWidgets.Strip.Managed(strip);
            if (managed) { SolarityWidgets.Strip.Join(pill.Handle, PillId); trayLeft = tb.Right; SyncPlaced(); }   // trayLeft: the drag's right limit
            else SolarityWidgets.Strip.Leave(pill.Handle);
            bool hide = !onStrip && (tray == IntPtr.Zero || !Native.GetWindowRect(tray, out tb));
            if (!hide)
            {
                IntPtr bar = onStrip ? strip : tray;
                Native.MONITORINFO mi = Native.Monitor(bar); mon = mi.rcMonitor; work = mi.rcWork;
                // Scale from this process's view of the taskbar (the strip may belong to a process with another DPI
                // mode); with no taskbar, from the strip's height, which is Strip.HeightDip at the monitor's scale.
                uint dpi = 0; if (tray != IntPtr.Zero) try { dpi = Native.GetDpiForWindow(tray); } catch { }
                scale = dpi > 0 ? dpi / 96f : onStrip ? tb.Height / (float)SolarityWidgets.Strip.HeightDip : 1f;
                hide = (!onStrip && TaskbarAutoHidden()) || ForegroundIsFullscreen(tray);
                if (!hide && !mouseDown)
                {
                    Size sz = PillSize();
                    pos = Spot(managed, delegate { return Kept(sz); }, delegate { return Target(tray, sz); });
                }
            }
            if (hide != hidden)
            {
                hidden = hide;
                if (hide) { pill.HideQuiet(); if (active == null) HideCard(); }
            }
            if (!hide)
            {
                if (pos != pill.Placed.Location || !pill.Shown2) { drawn = ""; Redraw(); }
                else { Redraw(); Native.SetWindowPos(pill.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }
            }
            UpdateExtras(tray);
        }

        // The other monitors' taskbars (Shell_SecondaryTrayWnd) each get a pill while Show on every taskbar is on:
        // left of the clock area, stepped past the other widgets' pills there; hidden while that taskbar is auto-hidden,
        // vertical, or under a full-screen app on its monitor.
        void UpdateExtras(IntPtr tray)
        {
            List<IntPtr> bars = new List<IntPtr>();
            if (cfg.AllTaskbars && tray != IntPtr.Zero)
                for (IntPtr h = Native.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); h != IntPtr.Zero && bars.Count < 8; h = Native.FindWindowExW(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null))
                    if (Native.IsWindowVisible(h)) bars.Add(h);
            for (int i = extras.Count - 1; i >= 0; i--)
                if (!bars.Contains(extras[i].Handle)) DropExtra(i);
            bool autoHide = AutoHideOn();
            foreach (IntPtr h in bars)
            {
                IntPtr hh = h;
                Bar b = extras.Find(delegate(Bar x) { return x.Handle == hh; });
                if (b == null)
                {
                    b = new Bar(); b.Handle = h; b.Win = new Layered();
                    Bar bb = b;
                    b.Win.MouseMove += delegate { ExtraMouseMove(bb); };
                    b.Win.MouseUp += delegate(object o, MouseEventArgs e) { ExtraMouseUp(bb, e); };
                    extras.Add(b);
                }
                Native.RECT r;
                Native.MONITORINFO mi = Native.Monitor(h);
                bool ok = Native.GetWindowRect(h, out r) && r.Width > 0 && r.Height > 0 && r.Width > r.Height;
                if (ok) { b.Tb = r; b.Mon = mi.rcMonitor; b.Work = mi.rcWork; }
                if (ok && autoHide && (r.Top < b.Mon.Top - 1 || r.Bottom > b.Mon.Bottom + 1)) ok = false;
                if (ok && FullscreenOn(tray, b.Mon)) ok = false;
                if (!ok) { b.Want = false; if (active == b) { HideCard(); active = null; } continue; }
                uint dpi = 0; try { dpi = Native.GetDpiForWindow(h); } catch { }
                b.Scale = dpi > 0 ? dpi / 96f : scale;
                Size sz;
                using (Bitmap bm = Painter.Pill(shown.Machines, dark, b.Scale, false, cfg.Compact)) sz = bm.Size;
                b.Pos = Place(r, SecondaryRightLimit(r, b.Scale), sz, b.Scale, Obstacles(tray, r, b.Scale), -1);
                b.Want = true;
            }
            RedrawExtras();
            foreach (Bar b in extras) if (b.Want) Native.SetWindowPos(b.Win.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // A secondary taskbar has no notification area, only the clock: the pill's right edge stays 200 DIP left of
        // the bar's right end, as the AI usage widgets place theirs.
        internal static int SecondaryRightLimit(Native.RECT bar, float scale) { return bar.Right - (int)Math.Round(200 * scale); }

        void DropExtra(int i)
        {
            Bar b = extras[i];
            if (active == b) { HideCard(); active = null; }
            if (hoverBar == b) hoverBar = null;
            try { b.Win.HideQuiet(); b.Win.Dispose(); } catch { }
            extras.RemoveAt(i);
        }

        // The pointer moved onto (or used) a pill: the card, its hover look and the menu follow that pill.
        void Activate(Bar b)
        {
            if (b == active) return;
            active = b; focus = -1;
            if (card.Shown2) ShowCard();
        }

        Bar ExtraAt(Point c)
        {
            foreach (Bar b in extras) if (b.Want && b.Win.Shown2 && b.Win.Placed.Contains(c)) return b;
            return null;
        }

        void ExtraMouseMove(Bar b)
        {
            if (b == active) PointAt(Cursor.Position);
        }

        void ExtraMouseUp(Bar b, MouseEventArgs e)
        {
            bool same = b == active;
            Activate(b);
            if (e.Button == MouseButtons.Right) { ShowMenu(Painter.PillCellAt(Painter.PillCellEnds(shown.Machines, b.Scale, cfg.Compact), Cursor.Position.X - b.Win.Placed.X)); return; }
            if (e.Button != MouseButtons.Left) return;
            PointAt(Cursor.Position);
            if (Painter.ClickOpensCard(card.Shown2, same)) { pinned = true; ShowCard(); } else HideCard();
        }

        // Puts a pill back above the taskbar when a taskbar click has raised the taskbar over it.
        void KeepAboveTaskbar(Layered win)
        {
            if (!win.Shown2 || (win == pill && hidden)) return;
            Native.RECT me;
            if (!Native.GetWindowRect(win.Handle, out me)) return;
            int seen = 0;
            for (IntPtr h = Native.GetWindow(win.Handle, Native.GW_HWNDPREV); h != IntPtr.Zero && ++seen < 512; h = Native.GetWindow(h, Native.GW_HWNDPREV))
            {
                if (!Native.IsWindowVisible(h)) continue;
                string cls = Native.ClassOf(h);
                if (cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd") continue;
                Native.RECT r;
                if (Native.GetWindowRect(h, out r) && r.Left < me.Right && r.Right > me.Left && r.Top < me.Bottom && r.Bottom > me.Top)
                {
                    Native.SetWindowPos(win.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                    return;
                }
            }
        }

        static bool AutoHideOn()
        {
            Native.APPBARDATA ab = new Native.APPBARDATA(); ab.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
            return (Native.SHAppBarMessage(4, ref ab).ToInt64() & 1) != 0;
        }

        bool TaskbarAutoHidden()
        {
            if (!AutoHideOn()) return false;
            return tb.Top < mon.Top - 1 || tb.Bottom > mon.Bottom + 1 || tb.Left < mon.Left - 1 || tb.Right > mon.Right + 1;
        }

        // Shell surfaces that cover the screen without being a full-screen app: the desktop, Task View, the taskbar's
        // XAML islands and overflow, Start, Search, Quick Settings and the touch keyboard. The same lists as the
        // PowerShell usage widget's ShellClasses / ShellProcesses, plus Quick Settings' ControlCenterWindow.
        static readonly string[] ShellClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "MultitaskingViewFrame", "XamlExplorerHostIslandWindow", "TaskListThumbnailWnd", "ForegroundStaging",
            "Windows.UI.Input.InputSite.WindowClass", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
            "ControlCenterWindow" };
        static readonly string[] ShellProcesses = { "explorer", "StartMenuExperienceHost", "SearchHost", "SearchApp",
            "ShellExperienceHost", "ShellHost", "TextInputHost",
            // Screenshot overlays (Win+Shift+S, Print Screen) cover the monitor while you pick an area: not a full-screen app.
            "SnippingTool", "ScreenClippingHost", "ScreenSketch" };

        internal static bool IsShellSurface(string cls, string process)
        {
            if (Array.IndexOf(ShellClasses, cls) >= 0) return true;
            foreach (string p in ShellProcesses) if (string.Equals(p, process, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string ProcessName(IntPtr h)
        {
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; }
        }

        bool ForegroundIsFullscreen(IntPtr tray) { return FullscreenOn(tray, mon); }

        // Whether a full-screen app (not a maximized window, not a shell surface) covers the monitor mon.
        bool FullscreenOn(IntPtr tray, Native.RECT mon)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == tray || fg == pill.Handle || fg == card.Handle) return false;
            foreach (Bar b in extras) if (fg == b.Win.Handle) return false;
            string cls = Native.ClassOf(fg);
            if (Array.IndexOf(ShellClasses, cls) >= 0) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(fg, out r)) return false;
            Native.MONITORINFO fm = Native.Monitor(fg);
            if (fm.rcMonitor.Left != mon.Left || fm.rcMonitor.Top != mon.Top) return false;
            if (Native.IsZoomed(fg)) return false;   // maximized, not full screen
            if (!(r.Left <= mon.Left && r.Top <= mon.Top && r.Right >= mon.Right && r.Bottom >= mon.Bottom)) return false;
            return !IsShellSurface(cls, ProcessName(fg));   // e.g. a shell overlay owned by explorer or ShellHost
        }

        // Automatic: just left of the leftmost other pill (Claude and Codex usage, HW widget, AI Sync), with 2 px more
        // gap than theirs so their own step-left logic never sees it as an overlap. Dragged: the saved offset, stepped
        // left past any pill it would overlap. In the widget strip there is no notification area: the right limit is
        // the strip's right edge.
        // Where the main pill goes: managed, where the strip's host keeps it (Strip.Keep); otherwise this widget's own
        // slot (Target: stepped past the other pills, or the saved drag offset). Only one of the 2 is ever asked.
        internal static Point Spot(bool managed, Func<Point> keep, Func<Point> own) { return managed ? keep() : own(); }

        Size PillSize()
        {
            using (Bitmap b = Painter.Pill(shown.Machines, dark, scale, false, cfg.Compact)) return b.Size;
        }

        // Managed: where the pill draws a bitmap of size sz, its right edge where the strip's host put it.
        Point Kept(Size sz)
        {
            int x, y;
            SolarityWidgets.Strip.Keep(pill.Handle, sz.Width, sz.Height, out x, out y);
            return new Point(x, y);
        }

        // Managed: the host moves the pill, so hover, the card, the menu and the next draw read its live rect.
        void SyncPlaced()
        {
            if (!managed || dragging || !pill.IsHandleCreated) return;
            Native.RECT r;
            if (Native.GetWindowRect(pill.Handle, out r) && r.Width > 0 && r.Height > 0) pill.Placed = new Rectangle(r.Left, r.Top, r.Width, r.Height);
        }

        Point Target(IntPtr tray, Size sz)
        {
            if (!onStrip && tb.Height > tb.Width)   // vertical taskbar: float in the work area's bottom-right corner
            {
                int g = (int)Math.Round(6 * scale) + 2;
                return new Point(work.Right - sz.Width - g * 2, work.Bottom - sz.Height - g * 2);
            }
            if (onStrip) trayLeft = tb.Right;
            else
            {
                IntPtr notify = Native.FindWindowExW(tray, IntPtr.Zero, "TrayNotifyWnd", null);
                Native.RECT nr;
                trayLeft = notify != IntPtr.Zero && Native.GetWindowRect(notify, out nr) && nr.Left > tb.Left ? nr.Left : tb.Right - (int)(300 * scale);
            }
            return Place(tb, trayLeft, sz, scale, Obstacles(tray, tb, scale), cfg.OffsetFromRight);
        }

        // The pill's top-left on a horizontal bar (taskbar or strip): centred vertically, right-aligned at rightLimit,
        // then stepped left past every obstacle (the other pills).
        internal static Point Place(Native.RECT bar, int rightLimit, Size sz, float scale, List<Native.RECT> obs, int offsetFromRight)
        {
            Native.RECT tb = bar;
            int w = sz.Width, h = sz.Height, gap = (int)Math.Round(6 * scale) + 2;
            int y = tb.Top + (tb.Height - h) / 2;
            int maxX = rightLimit - gap - w, minX = tb.Left + gap;
            int x;
            if (offsetFromRight >= 0) x = Math.Max(minX, Math.Min(maxX, tb.Right - (int)Math.Round(offsetFromRight * scale)));
            else
            {
                x = maxX;
                foreach (Native.RECT o in obs) if (o.Left - gap - w < x) x = o.Left - gap - w;
            }
            for (int iter = 0; iter < 12; iter++)
            {
                bool moved = false;
                foreach (Native.RECT o in obs)
                    if (x < o.Right + gap && x + w > o.Left - gap) { x = o.Left - gap - w; moved = true; }
                if (!moved) break;
            }
            return new Point(Math.Max(minX, x), y);
        }

        // The other widgets' pills on the bar: topmost, visible, small windows of other processes inside its band.
        List<Native.RECT> Obstacles(IntPtr tray, Native.RECT tb, float scale)
        {
            List<Native.RECT> list = new List<Native.RECT>();
            uint explorerPid; Native.GetWindowThreadProcessId(tray, out explorerPid);
            Native.EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h)) return true;
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid == myPid || pid == explorerPid) return true;
                if ((Native.GetWindowLongW(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) == 0) return true;
                int cloaked; if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                Native.RECT r;
                if (!Native.GetWindowRect(h, out r) || r.Width <= 0 || r.Height <= 0) return true;
                if (r.Width > 700 * scale || r.Height > tb.Height + 2) return true;
                if (r.Top < tb.Top - 2 || r.Bottom > tb.Bottom + 2 || r.Right <= tb.Left || r.Left >= tb.Right) return true;
                list.Add(r);
                return true;
            };
            Native.EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        // ------------------------------------------------ hover card, pinning, dragging

        // The timer's half-second check: the hover look, a backup for opening the card, and hiding it after the pointer
        // has left both the pill and the card for a moment (so it can travel from one to the other).
        void HoverLogic()
        {
            if (mouseDown) return;
            Point c = Cursor.Position;
            bool inMain = !hidden && pill.Shown2 && pill.Placed.Contains(c);
            Bar overExtra = ExtraAt(c);
            bool inPill = inMain || overExtra != null;
            if (inMain != hover) { hover = inMain; Redraw(); }
            if (overExtra != hoverBar) { hoverBar = overExtra; RedrawExtras(); }
            // Hover never opens or closes the card (a click does); over the pill the open card follows the machine under it.
            if (inPill && (inMain ? null : overExtra) == active) PointAt(c);
        }

        // The pointer is on the pill: the card follows the machine under it, at once when the card is open.
        void PointAt(Point screen)
        {
            int at = Painter.PillCellAt(Painter.PillCellEnds(shown.Machines, AScale, cfg.Compact), screen.X - AWin.Placed.X);
            if (at == focus) return;
            focus = at;
            if (card.Shown2) ShowCard();
        }

        void HideCard() { card.HideQuiet(); pinned = false; outside.Stop(); Painter.ShowTip(cardTip, card, ""); }

        void OutsideTick(object sender, EventArgs e)
        {
            if (!pinned || !card.Shown2) { outside.Stop(); return; }
            // Bit 15: held now; bit 0: pressed since the last check (catches a click shorter than the 50 ms tick).
            short st = Native.GetAsyncKeyState(0x01);
            bool down = (st & 0x8000) != 0 || (st & 1) != 0;
            if (down && !outsideWasDown)
            {
                Point c = Cursor.Position;
                // A click on a menu item lands outside the card too: ignore clicks while, or just after, the menu is open.
                if (!AWin.Placed.Contains(c) && !card.Placed.Contains(c) && !menuOpen && (DateTime.UtcNow - menuClosed).TotalMilliseconds > 400) HideCard();
            }
            outsideWasDown = (st & 0x8000) != 0;
        }

        void PillMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            mouseDown = true; dragging = false;
            SyncPlaced();
            dragStartX = Cursor.Position.X; dragOrigX = pill.Placed.X;
        }

        void PillMouseMove(object sender, MouseEventArgs e)
        {
            if (!mouseDown)
            {
                if (hidden) return;
                SyncPlaced();
                if (active == null) PointAt(Cursor.Position);
                return;
            }
            int dx = Cursor.Position.X - dragStartX;
            if (!dragging && Math.Abs(dx) > 4 * scale)
            {
                dragging = true; HideCard();
                if (managed) SolarityWidgets.Strip.Dragging(pill.Handle, true);   // the host leaves it alone and keeps its slot
            }
            if (!dragging || tb.Height > tb.Width) return;
            int gap = (int)Math.Round(6 * scale);
            int x = Math.Max(tb.Left + gap, Math.Min(trayLeft - gap - pill.Placed.Width, dragOrigX + dx));
            pos = new Point(x, pill.Placed.Y);
            Native.SetWindowPos(pill.Handle, Native.HWND_TOPMOST, x, pill.Placed.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            pill.Placed = new Rectangle(x, pill.Placed.Y, pill.Placed.Width, pill.Placed.Height);
        }

        void PillMouseUp(object sender, MouseEventArgs e)
        {
            bool same = active == null;
            Activate(null);
            SyncPlaced();
            if (e.Button == MouseButtons.Right) { ShowMenu(Painter.PillCellAt(Painter.PillCellEnds(shown.Machines, scale, cfg.Compact), Cursor.Position.X - pill.Placed.X)); return; }
            if (e.Button != MouseButtons.Left || !mouseDown) return;
            mouseDown = false;
            if (dragging)
            {
                dragging = false;
                // Managed: the drop point sets the pills' order (saved by the strip), not a position.
                if (managed) { SolarityWidgets.Strip.Dropped(pill.Handle); drawn = ""; Redraw(); return; }
                cfg.OffsetFromRight = (int)Math.Round((tb.Right - pill.Placed.X) / scale);
                cfg.Save();
                drawn = ""; Redraw();
                return;
            }
            PointAt(Cursor.Position);
            // 1 click opens the card, the next click on the same pill closes it; a click on another pill moves it there.
            if (Painter.ClickOpensCard(card.Shown2, same)) { pinned = true; ShowCard(); } else HideCard();
        }

        void CardMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { ShowMenu(focus); return; }
            if (e.Button != MouseButtons.Left) return;
            if (cardButton.Contains(Cursor.Position)) { ShowDetails(); return; }
            // A click on a machine's tile opens its details in place, or closes them again.
            for (int i = 0; i < cardTiles.Length && i < shown.Machines.Count; i++)
                if (cardTiles[i].Contains(Cursor.Position)) { tileOpen[shown.Machines[i].Name] = !(i < cardOpen.Length && cardOpen[i]); ShowCard(); return; }
            // A left click elsewhere on the card keeps it open; the pill or a click outside closes it.
        }

        // ------------------------------------------------ menu (plain items, no shortcuts)
        bool menuOpen;
        DateTime menuClosed = DateTime.MinValue;

        internal static string EscapeMenuText(string text) { return (text ?? "").Replace("&", "&&"); }

        // The menu for a right-click on a machine's cell (or on the card while it shows that machine).
        public static List<string> MenuLabels(Machine m)
        {
            List<string> l = new List<string>();
            if (m != null && !string.IsNullOrEmpty(m.Alias)) l.Add("Open a terminal on " + m.Name);
            l.AddRange(BuildLabels(new MenuHandlers()));
            return l;
        }

        void ShowMenu(int at)
        {
            Machine m = at >= 0 && at < shown.Machines.Count ? shown.Machines[at] : null;
            MenuHandlers h = new MenuHandlers();
            h.Details = delegate { ShowDetails(); };
            h.All = delegate { ShowAll(); };
            h.EditConfig = delegate { EditConfig(); };
            h.Refresh = delegate { collector.RefreshNow(); if (card.Shown2) ShowCard(); };
            h.Interval = delegate(int sec) { cfg.IntervalSec = sec; cfg.Save(); Collector.IntervalSec = sec; collector.Wake(); Log.Write("refresh every " + Collector.IntervalLabel(sec)); if (card.Shown2) ShowCard(); };
            h.IntervalSec = Collector.IntervalSec;
            h.Olympus = delegate { try { if (OlympusMachines.Length > 0) Process.Start(OlympusMachines); } catch { } };
            h.Log = delegate { Open(File.Exists(Log.FilePath) ? Log.FilePath : Log.Dir); };
            h.DataFolder = delegate { Open(Log.Dir); };
            h.Reset = delegate { cfg.OffsetFromRight = -1; cfg.Save(); Housekeep(); };
            h.Startup = StartupTask.Query();
            h.ToggleStartup = delegate
            {
                bool on = h.Startup != StartupTask.State.On;
                bool ok = StartupTask.Set(on);
                Log.Write(ok ? "start with Windows " + (on ? "on" : "off") : "start with Windows: could not change the scheduled task");
                if (!ok) MessageBox.Show("Could not change the scheduled task \"" + StartupTask.Name + "\". Run install.ps1 again if it is missing.", "Machines widget", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            h.Alerts = cfg.Alerts; h.AlertAfterMin = cfg.AlertAfterMin; h.SnoozeUntil = cfg.SnoozeUntil; h.NowLocal = DateTime.Now;
            h.Compact = cfg.Compact; h.AllTaskbars = cfg.AllTaskbars;
            h.Snooze = delegate(string choice)
            {
                cfg.SnoozeUntil = OfflineAlerts.SnoozeUntil(choice, DateTime.Now); cfg.Save();
                Log.Write(cfg.SnoozeUntil > 0 ? "alerts snoozed until " + OfflineAlerts.SnoozeEnd(cfg.SnoozeUntil, DateTime.Now) : "alerts resumed");
                if (card.Shown2) ShowCard();
            };
            h.ToggleAlerts = delegate { cfg.Alerts = !cfg.Alerts; cfg.Save(); Log.Write("alerts " + (cfg.Alerts ? "on" : "off")); if (card.Shown2) ShowCard(); };
            h.AlertAfter = delegate(int min) { cfg.AlertAfterMin = min; cfg.Save(); Log.Write("alerts after " + min + " min offline"); };
            h.TestAlert = delegate
            {
                int after = cfg.AlertAfterMin;
                Proc.Spawn(delegate
                {
                    bool ok = Toast.Send("Machines widget alerts work", "You will be told when a machine has been offline for " + after + " min.", OlympusMachines);
                    Log.Write(ok ? "test alert shown" : "test alert failed");
                    if (!ok) MessageBox.Show("Windows did not accept the notification. Check that notifications are on for Windows PowerShell (Settings > System > Notifications).", "Machines widget", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            };
            h.ToggleCompact = delegate { cfg.Compact = !cfg.Compact; cfg.Save(); drawn = ""; foreach (Bar b in extras) b.Drawn = ""; Housekeep(); if (card.Shown2) ShowCard(); };
            h.ToggleAllTaskbars = delegate { cfg.AllTaskbars = !cfg.AllTaskbars; cfg.Save(); Housekeep(); };
            h.About = delegate { try { Process.Start(HomeUrl); } catch { Log.Write("could not open the repo page"); } };
            h.Uninstall = delegate { Uninstall(); };
            h.Close = delegate { Quit(); };
            ContextMenuStrip menu = BuildMenu(dark, AScale, h);
            if (m != null && !string.IsNullOrEmpty(m.Alias))
            {
                string alias = m.Alias;
                ToolStripItem t = new ToolStripMenuItem(EscapeMenuText(MenuLabels(m)[0]), null, delegate { OpenTerminal(alias); });
                t.Padding = menu.Items[0].Padding;
                menu.Items.Insert(0, t);
                menu.Items.Insert(1, new ToolStripSeparator());
            }
            menu.Closed += delegate { menuOpen = false; menuClosed = DateTime.UtcNow; menu.Dispose(); };
            menuOpen = true;
            menu.Show(Cursor.Position);
        }

        const string HomeUrl = "https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget";

        // Confirms, then runs the uninstall.ps1 that install.ps1 copied next to the exe (it stops this widget and
        // removes the scheduled task, the state and the log). Only starts the existing uninstaller.
        void Uninstall()
        {
            string script = Path.Combine(Log.Dir, "uninstall.ps1");
            if (!File.Exists(script)) { MessageBox.Show("The uninstaller is not installed next to the widget. Run uninstall.ps1 from the repo folder instead.", "Machines widget", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (MessageBox.Show("Uninstall the Machines widget from this PC?\n\nThis stops it, removes its scheduled task and deletes its folder (settings and log included).", "Machines widget", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\powershell.exe"),
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"");
                psi.WindowStyle = ProcessWindowStyle.Hidden; psi.CreateNoWindow = true; psi.UseShellExecute = false;
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                Process.Start(psi);
                Log.Write("uninstall started from the menu");
            }
            catch (Exception e) { MessageBox.Show("The uninstaller could not be started: " + e.Message + "\n\nRun uninstall.ps1 from the repo folder instead.", "Machines widget"); }
        }

        // Windows Terminal running ssh to the machine's alias; plain cmd when Windows Terminal is missing.
        internal static void OpenTerminal(string alias)
        {
            if (!MachineConfig.IsValidAlias(alias)) return;
            try { Process.Start(new ProcessStartInfo("wt.exe", "ssh " + alias) { UseShellExecute = true }); return; } catch { }
            try { Process.Start(new ProcessStartInfo("cmd.exe", "/k ssh " + alias) { UseShellExecute = true }); } catch { }
        }

        // What the menu does and shows; BuildMenu with an empty one draws the menu for --render-sample and the tests.
        internal sealed class MenuHandlers
        {
            public EventHandler Details, All, Refresh, Olympus, Log, EditConfig, DataFolder, Reset, ToggleStartup, About, Uninstall, Close;
            public EventHandler ToggleAlerts, TestAlert, ToggleCompact, ToggleAllTaskbars;
            public Action<int> Interval, AlertAfter;
            public Action<string> Snooze;   // "1h", "morning" or "off"
            public int IntervalSec = 60;
            public StartupTask.State Startup = StartupTask.State.On;
            // The defaults of a new install, as in the AI usage widgets: alerts on, every taskbar, the full pill.
            public bool Alerts = true, Compact, AllTaskbars = true;
            public int AlertAfterMin = 10;
            public long SnoozeUntil;
            public DateTime NowLocal = DateTime.Now;
            public bool Snoozed { get { return SnoozeUntil > OfflineAlerts.ToUnix(NowLocal); } }
            public string SnoozeHeader { get { string end = Snoozed ? OfflineAlerts.SnoozeEnd(SnoozeUntil, NowLocal) : ""; return end.Length > 0 ? "Snoozed until " + end : "Snooze alerts"; } }
            public string AlertsHeader { get { return "Alerts: " + (Alerts ? "on (after " + AlertAfterMin.ToString(CultureInfo.InvariantCulture) + " min offline)" : "off"); } }
        }

        // The menu's labels in order ("-" = a separator; a submenu's items are in [ ]; a checked item starts with "x ").
        // The order follows the AI usage widgets' menu: actions, alerts, the pill's options, links, then About and Exit.
        // --test-ux prints them.
        public const string AllLabel = "Show all machines";

        internal static List<string> BuildLabels(MenuHandlers h)
        {
            List<string> l = new List<string>();
            l.Add(Painter.DetailsLabel); l.Add(AllLabel); l.Add("Refresh now"); l.Add("-");
            l.Add(h.SnoozeHeader + " [For 1 hour, Until tomorrow morning" + (h.Snoozed ? ", -, Resume alerts now" : "") + "]");
            List<string> al = new List<string>();
            al.Add((h.Alerts ? "x " : "") + "Show alerts"); al.Add("-");
            foreach (int min in OfflineAlerts.AfterChoices) al.Add((min == h.AlertAfterMin ? "x " : "") + OfflineAlerts.AfterLabel(min));
            al.Add("-"); al.Add("Send a test alert");
            l.Add(h.AlertsHeader + " [" + string.Join(", ", al.ToArray()) + "]");
            List<string> ch = new List<string>();
            foreach (int sec in Collector.IntervalChoices) ch.Add((sec == h.IntervalSec ? "x " : "") + Collector.IntervalLabel(sec));
            l.Add("Refresh every [" + string.Join(", ", ch.ToArray()) + "]");
            l.Add((h.Compact ? "x " : "") + "Compact pill"); l.Add((h.AllTaskbars ? "x " : "") + "Show on every taskbar"); l.Add("-");
            l.Add("Open Olympus Machines"); l.Add("Open the log"); l.Add("Edit config"); l.Add("Open the data folder"); l.Add("Reset position");
            l.Add((h.Startup == StartupTask.State.On ? "x " : "") + "Start with Windows" + (h.Startup == StartupTask.State.Missing ? " (not installed)" : ""));
            l.Add("-"); l.Add("About (version " + Program.Version + ")"); l.Add("Uninstall..."); l.Add("-"); l.Add("Close until the next sign-in");
            return l;
        }

        // The menu in the widget's theme: the card's colours, Segoe UI at the taskbar's scale, roomier items and
        // Windows 11's rounded corners. --render-sample draws it with no handlers.
        internal static ContextMenuStrip BuildMenu(bool dark, float scale, MenuHandlers h)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false; menu.ShowCheckMargin = true;
            menu.Renderer = new MenuRenderer(dark);
            menu.BackColor = Palette.Tile(dark); menu.ForeColor = Palette.Text(dark);
            Font menuFont = new Font("Segoe UI", 13f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            menu.Font = menuFont;
            menu.Disposed += delegate { menuFont.Dispose(); };
            menu.Padding = new Padding(0, (int)Math.Round(4 * scale), 0, (int)Math.Round(4 * scale));
            Padding pad = new Padding((int)Math.Round(6 * scale), (int)Math.Round(5 * scale), (int)Math.Round(14 * scale), (int)Math.Round(5 * scale));
            Func<string, ToolStripMenuItem> Sub = delegate(string text)
            {
                ToolStripMenuItem it = new ToolStripMenuItem(text);
                ToolStripDropDownMenu dd = (ToolStripDropDownMenu)it.DropDown;
                dd.ShowImageMargin = false; dd.ShowCheckMargin = true; dd.Renderer = new MenuRenderer(dark);
                dd.BackColor = menu.BackColor; dd.ForeColor = menu.ForeColor; dd.Font = menu.Font;
                return it;
            };
            Func<ToolStripMenuItem, string, bool, EventHandler, ToolStripMenuItem> Item = delegate(ToolStripMenuItem parent, string text, bool check, EventHandler click)
            {
                ToolStripMenuItem c = new ToolStripMenuItem(text); c.Checked = check; c.Padding = pad;
                if (click != null) c.Click += click;
                parent.DropDownItems.Add(c);
                return c;
            };
            menu.Items.Add(Painter.DetailsLabel, null, h.Details);
            menu.Items.Add(AllLabel, null, h.All);
            menu.Items.Add("Refresh now", null, h.Refresh);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem snooze = Sub(h.SnoozeHeader);
            Item(snooze, "For 1 hour", false, delegate { if (h.Snooze != null) h.Snooze("1h"); });
            Item(snooze, "Until tomorrow morning", false, delegate { if (h.Snooze != null) h.Snooze("morning"); });
            if (h.Snoozed) { snooze.DropDownItems.Add(new ToolStripSeparator()); Item(snooze, "Resume alerts now", false, delegate { if (h.Snooze != null) h.Snooze("off"); }); }
            snooze.Enabled = h.Alerts;   // nothing to snooze while alerts are off
            menu.Items.Add(snooze);

            ToolStripMenuItem al = Sub(h.AlertsHeader);
            Item(al, "Show alerts", h.Alerts, h.ToggleAlerts);
            al.DropDownItems.Add(new ToolStripSeparator());
            foreach (int min in OfflineAlerts.AfterChoices)
            {
                int m2 = min;
                Item(al, OfflineAlerts.AfterLabel(min), min == h.AlertAfterMin, delegate { if (h.AlertAfter != null) h.AlertAfter(m2); }).Enabled = h.Alerts;
            }
            al.DropDownItems.Add(new ToolStripSeparator());
            Item(al, "Send a test alert", false, h.TestAlert);
            menu.Items.Add(al);

            ToolStripMenuItem every = Sub("Refresh every");
            foreach (int sec in Collector.IntervalChoices)
            {
                int s2 = sec;
                Item(every, Collector.IntervalLabel(sec), sec == h.IntervalSec, delegate { if (h.Interval != null) h.Interval(s2); });
            }
            menu.Items.Add(every);
            ToolStripMenuItem compact = new ToolStripMenuItem("Compact pill", null, h.ToggleCompact); compact.Checked = h.Compact; menu.Items.Add(compact);
            ToolStripMenuItem bars = new ToolStripMenuItem("Show on every taskbar", null, h.ToggleAllTaskbars); bars.Checked = h.AllTaskbars; menu.Items.Add(bars);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Open Olympus Machines", null, h.Olympus);
            menu.Items.Add("Open the log", null, h.Log);
            menu.Items.Add("Edit config", null, h.EditConfig);
            menu.Items.Add("Open the data folder", null, h.DataFolder);
            menu.Items.Add("Reset position", null, h.Reset);
            ToolStripMenuItem start = new ToolStripMenuItem("Start with Windows", null, h.ToggleStartup);
            start.Name = "startup";
            start.Checked = h.Startup == StartupTask.State.On; start.Enabled = h.Startup != StartupTask.State.Missing;
            if (h.Startup == StartupTask.State.Missing) start.Text += " (not installed)";
            menu.Items.Add(start);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("About (version " + Program.Version + ")", null, h.About);
            menu.Items.Add("Uninstall...", null, h.Uninstall);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Close until the next sign-in", null, h.Close);
            foreach (ToolStripItem it in menu.Items)
                if (!(it is ToolStripSeparator)) it.Padding = pad;
            menu.HandleCreated += delegate
            {
                int round = 3;   // DWMWCP_ROUNDSMALL; ignored before Windows 11
                try { Native.DwmSetWindowAttribute(menu.Handle, 33, ref round, 4); } catch { }
            };
            return menu;
        }

        static void Open(string target)
        {
            try { if (!string.IsNullOrEmpty(target) && (File.Exists(target) || Directory.Exists(target))) Process.Start(target); } catch { }
        }

        void Quit()
        {
            // The scheduled task restarts the widget every 5 minutes; a marker for this sign-in keeps it closed.
            try { Log.WriteAtomic(Path.Combine(Log.Dir, "closed.txt"), Program.SessionKey()); } catch { }
            Log.Write("closed until the next sign-in");
            if (collector.History != null) collector.History.Save(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            timer.Stop(); outside.Stop(); timer.Dispose(); outside.Dispose(); pill.HideQuiet(); card.HideQuiet();
            foreach (Bar b in extras) b.Win.HideQuiet();
            SolarityWidgets.Strip.Leave(pill.Handle);   // out of the strip's layout before the strip may close
            SolarityWidgets.Strip.Close();   // gives the strip's space back when this widget hosted it
            ExitThread();
        }
    }

    internal static class Program
    {
        // Shown in the menu's About line; bump with each release (the CHANGELOG's newest heading).
        public const string Version = "1.14.1";

        // Identifies this sign-in: the session id and when its taskbar (explorer) started, so "Close until the next
        // sign-in" lasts until a sign-out, a restart or an explorer restart.
        public static string SessionKey()
        {
            uint pid = 0; IntPtr tray = Native.FindWindowW("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero) Native.GetWindowThreadProcessId(tray, out pid);
            string explorerStart = "";
            try { if (pid != 0) using (Process p = Process.GetProcessById((int)pid)) explorerStart = p.StartTime.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture); } catch { }
            return Process.GetCurrentProcess().SessionId.ToString(CultureInfo.InvariantCulture) + "|" + explorerStart;
        }

        // --test-levels: one case per line, "name; kind; os; hbAgeMinutes|none|unknown; probe ok|fail|late|-; gh 0|1|-1|-;
        // claude true|false|-; disk %; mem %; macfree %|-; battery %|-; onAc true|false|-; running jobs (-: no fresh
        // plan feed); busy runners (- list not read, 1~ kept from an older reading, 1? read in part); claude -p runs|-; last plan
        // draft: minutes ago|bad|-; cooling: yes|minutes to the next check|- => expected". The last 2 may be left out. Writes
        // "name => level" per case, and "name => level | reason" where the case expects a reason.
        static int TestLevels(string casesPath, string outPath)
        {
            StringBuilder sb = new StringBuilder();
            DateTimeOffset now = new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
            foreach (string raw in File.ReadAllLines(casesPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] lr = line.Split(new string[] { "=>" }, StringSplitOptions.None);
                string[] f = lr[0].Split(';');
                for (int i = 0; i < f.Length; i++) f[i] = f[i].Trim();
                Machine m = new Machine(); m.Name = f[0]; m.Kind = f[1]; m.Os = f[2];
                if (f[3] == "none") { m.HbKnown = true; }
                else if (f[3] != "unknown") { m.HbKnown = true; m.Hb = true; m.LastSeen = now.AddMinutes(-double.Parse(f[3], CultureInfo.InvariantCulture)); }
                m.ProbeOk = f[4] == "ok" ? true : f[4] == "fail" ? (bool?)false : null;
                if (f[4] == "fail") m.ProbeError = "Connection timed out";
                if (f[4] == "late") Rules.MarkLate(m, 45);
                if (f[5] != "-") m.GhExit = int.Parse(f[5], CultureInfo.InvariantCulture);
                if (f[6] != "-") m.ClaudeIn = f[6] == "true";
                m.Disks.Add(new double[] { double.Parse(f[7], CultureInfo.InvariantCulture), 100 });
                m.MemTotal = 100; m.MemUsed = double.Parse(f[8], CultureInfo.InvariantCulture);
                if (f[9] != "-") m.MacMemFree = double.Parse(f[9], CultureInfo.InvariantCulture);
                if (f[10] != "-") m.Battery = double.Parse(f[10], CultureInfo.InvariantCulture);
                if (f[11] != "-") m.OnAc = f[11] == "true";
                if (f[12] != "-") m.RunningJobs = int.Parse(f[12], CultureInfo.InvariantCulture);
                if (!m.IsAndroid) m.Runners = new string[] { "runner-" };
                m.CiKnown = f[13] != "-"; m.CiPart = f[13].EndsWith("?", StringComparison.Ordinal);
                if (f[13].EndsWith("~", StringComparison.Ordinal)) m.CiAt = now.AddMinutes(-40).DateTime;
                if (m.CiKnown) m.CiBusy = int.Parse(f[13].TrimEnd('~', '?'), CultureInfo.InvariantCulture);
                if (f.Length > 14 && f[14] != "-") m.Headless = int.Parse(f[14], CultureInfo.InvariantCulture);
                if (f.Length > 15 && f[15] == "bad") m.DraftUnread = true;
                else if (f.Length > 15 && f[15] != "-") m.LastDraft = now.AddMinutes(-double.Parse(f[15], CultureInfo.InvariantCulture));
                if (f.Length > 16 && f[16] != "-") { m.Cooling = true; if (f[16] != "yes") m.NextCheck = now.AddMinutes(double.Parse(f[16], CultureInfo.InvariantCulture)); }
                Rules.Classify(m, now);
                sb.Append(m.Name + " => " + m.Level + (lr[1].IndexOf('|') >= 0 ? " | " + Rules.Why(m) : "") + "\n");
            }
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            return 0;
        }

        // --test-strip: the pill's place in the widget strip (stacked from its right edge, centred) and on the taskbar
        // (left of the notification area), where the card opens (below a top bar, above a bottom one), and which
        // foreground windows count as shell surfaces rather than full-screen apps. Fixed rects; no windows.
        static int TestStrip(string outPath)
        {
            Func<int, int, int, int, Native.RECT> R = delegate(int l, int t, int r, int b) { Native.RECT x = new Native.RECT(); x.Left = l; x.Top = t; x.Right = r; x.Bottom = b; return x; };
            Native.RECT mon = R(0, 0, 1920, 1200), strip = R(0, 0, 1920, 50), task = R(0, 1140, 1920, 1200);
            Native.RECT workStrip = R(0, 50, 1920, 1140), workTask = R(0, 0, 1920, 1140);
            Size pill = new Size(180, 45);   // 36 DIP at 125 %
            List<Native.RECT> none = new List<Native.RECT>();
            List<Native.RECT> two = new List<Native.RECT>(); two.Add(R(1800, 3, 1910, 47)); two.Add(R(1600, 5, 1790, 45));
            List<Native.RECT> onTask = new List<Native.RECT>(); onTask.Add(R(1400, 1145, 1500, 1195));
            StringBuilder sb = new StringBuilder();
            Action<string, Point> P = delegate(string n, Point p) { sb.Append(n + " => " + p.X + "," + p.Y + "\n"); };
            P("strip alone", Widget.Place(strip, strip.Right, pill, 1.25f, none, -1));
            P("strip after 2 pills", Widget.Place(strip, strip.Right, pill, 1.25f, two, -1));
            P("strip dragged 600 DIP", Widget.Place(strip, strip.Right, pill, 1.25f, two, 600));
            P("taskbar fallback", Widget.Place(task, 1600, pill, 1.25f, none, -1));
            P("taskbar fallback after 1 pill", Widget.Place(task, 1600, pill, 1.25f, onTask, -1));
            Native.RECT second = R(1920, 1032, 3840, 1080);   // a 2nd monitor's taskbar at 100 %
            List<Native.RECT> onSecond = new List<Native.RECT>(); onSecond.Add(R(3500, 1036, 3620, 1076));
            Size pill1 = new Size(144, 34);
            sb.Append("secondary right limit => " + Widget.SecondaryRightLimit(second, 1f) + " at 100 %, " + Widget.SecondaryRightLimit(second, 1.5f) + " at 150 %\n");
            P("secondary taskbar alone", Widget.Place(second, Widget.SecondaryRightLimit(second, 1f), pill1, 1f, none, -1));
            P("secondary taskbar after 1 pill", Widget.Place(second, Widget.SecondaryRightLimit(second, 1f), pill1, 1f, onSecond, -1));
            sb.Append("card below strip => " + Widget.CardY(strip, mon, workStrip, 2, 400, 8) + "\n");
            sb.Append("card above taskbar => " + Widget.CardY(task, mon, workTask, 1147, 400, 8) + "\n");
            string[][] shell = { new[] { "XamlExplorerHostIslandWindow", "explorer" }, new[] { "ControlCenterWindow", "ShellHost" },
                new[] { "Windows.UI.Core.CoreWindow", "ShellHost" }, new[] { "Windows.UI.Core.CoreWindow", "StartMenuExperienceHost" }, new[] { "XamlWindow", "SnippingTool" },
                new[] { "Chrome_WidgetWin_1", "chrome" }, new[] { "UnrealWindow", "Game" } };
            foreach (string[] c in shell) sb.Append("shell " + c[0] + "/" + c[1] + " => " + Widget.IsShellSurface(c[0], c[1]) + "\n");
            // Strip version 2: the strip's host packs every joined pill (WidgetStrip.cs). Managed, the pill asks only
            // Strip.Keep for its spot and never its own slot code; not managed, only its own slot code.
            sb.Append("strip version => " + SolarityWidgets.Strip.Version + ", pill id " + Widget.PillId + "\n");
            string[] def = SolarityWidgets.Strip.ParseOrder(null);
            sb.Append("default order => " + string.Join(",", def) + "; fleet rank " + SolarityWidgets.Strip.Rank(Widget.PillId, def) + " of " + def.Length + "\n");
            string[] own = SolarityWidgets.Strip.ParseOrder(" FLEET, ci ,,fleet,claude ");
            sb.Append("saved order => " + string.Join(",", own) + "; fleet rank " + SolarityWidgets.Strip.Rank(Widget.PillId, own) + ", hw rank " + SolarityWidgets.Strip.Rank("hw", own) + "\n");
            sb.Append("gap => " + SolarityWidgets.Strip.Gap(50) + " px in a 50 px strip, " + SolarityWidgets.Strip.Gap(90) + " in a 90 px strip\n");
            SolarityWidgets.Strip.RECT s2 = new SolarityWidgets.Strip.RECT(); s2.Left = 0; s2.Top = 0; s2.Right = 1920; s2.Bottom = 50;
            int[][] at = SolarityWidgets.Strip.Pack(s2, new int[] { 200, 180, 110 }, new int[] { 44, 45, 40 });
            sb.Append("pack ci,claude,fleet => " + at[0][0] + "," + at[0][1] + " | " + at[1][0] + "," + at[1][1] + " | " + at[2][0] + "," + at[2][1] + "\n");
            foreach (bool m in new bool[] { true, false })
            {
                string asked = "";
                Point p = Widget.Spot(m, delegate { asked += "keep "; return new Point(1, 2); }, delegate { asked += "own-slot "; return new Point(3, 4); });
                sb.Append("pill spot " + (m ? "managed" : "not managed") + " => asks " + asked.Trim() + ", gets " + p.X + "," + p.Y + "\n");
            }
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            return 0;
        }

        // --test-ux: the card rows with one machine in focus and with none, the footer while checking and when the
        // result is old, the right-click menu per machine, and which pill cell a point falls in. Fixed sample data.
        static int TestUx(string outPath)
        {
            DateTimeOffset now = new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
            Snapshot s = new Snapshot(); s.Machines = TestFleet(); s.At = now; s.OlympusOk = true;
            foreach (Machine m in s.Machines) { m.HbKnown = true; m.Hb = true; m.LastSeen = now; m.ProbeOk = true; m.GhExit = 0; m.ClaudeIn = true; m.ClaudeProcs = 1; }
            Machine ze = s.Machines[0], po = s.Machines[2], he = s.Machines[3];
            PlanFeed.Apply(s.Machines, SampleFeed(now), now);
            po.GhExit = 1;
            he.ProbeOk = false; he.ProbeError = "Connection timed out";
            foreach (Machine m in s.Machines) Rules.Classify(m, now);
            StringBuilder sb = new StringBuilder();
            sb.Append("pill font: " + Painter.PillFontName + "\n");
            Action<string, List<Row>> dump = delegate(string name, List<Row> rows)
            {
                sb.Append("## " + name + "\n");
                foreach (Row r in rows) if (r.Kind != "div" && r.Kind != "gap" && r.Kind != "strip" && r.Kind != "tstart" && r.Kind != "tend") sb.Append(r.Kind + " | " + r.Left + (r.Right.Length > 0 ? " | " + r.Right : "") + "\n");
            };
            dump("focus Kronos", Painter.CardRows(s, 99, false, 0, false, now));
            dump("focus Okeanos, pinned", Painter.CardRows(s, 99, true, 2, false, now));
            dump("all, cap 2", Painter.CardRows(s, 2, false, -1, false, now));
            List<Row> busy = Painter.CardRows(s, 0, false, 1, true, now); sb.Append("checking: " + busy[busy.Count - 1].Left + "\n");
            List<Row> old = Painter.CardRows(s, 0, false, 1, false, now.AddMinutes(7)); sb.Append("old: " + old[old.Count - 1].Left + "\n");
            foreach (Machine m in s.Machines) sb.Append("menu " + m.Code + ": " + string.Join(" / ", Widget.MenuLabels(m).ToArray()) + "\n");
            // The menu's new items: labels per state, the built menu against them, the scheduled-task toggle's parsing
            // (nothing is read or changed on this PC), the saved interval and the footers' wording.
            foreach (StartupTask.State st in new StartupTask.State[] { StartupTask.State.On, StartupTask.State.Off, StartupTask.State.Missing })
            {
                Widget.MenuHandlers mh = new Widget.MenuHandlers(); mh.Startup = st; mh.IntervalSec = st == StartupTask.State.On ? 60 : 300;
                sb.Append("menu items " + st + ", every " + mh.IntervalSec + " s: " + string.Join(" / ", Widget.BuildLabels(mh).ToArray()) + "\n");
                using (ContextMenuStrip built = Widget.BuildMenu(true, 1f, mh))
                {
                    List<string> got = new List<string>();
                    foreach (ToolStripItem it in built.Items)
                    {
                        ToolStripMenuItem mi = it as ToolStripMenuItem;
                        if (mi == null) { got.Add("-"); continue; }
                        if (mi.HasDropDownItems)
                        {
                            List<string> ch = new List<string>();
                            foreach (ToolStripItem ci in mi.DropDownItems) { ToolStripMenuItem c = ci as ToolStripMenuItem; ch.Add(c == null ? "-" : (c.Checked ? "x " : "") + c.Text); }
                            got.Add(mi.Text + " [" + string.Join(", ", ch.ToArray()) + "]");
                        }
                        else got.Add((mi.Checked ? "x " : "") + mi.Text);
                    }
                    sb.Append("built menu matches the labels: " + (string.Join("|", got.ToArray()) == string.Join("|", Widget.BuildLabels(mh).ToArray())) + ", Start with Windows enabled " + built.Items["startup"].Enabled + "\n");
                }
            }
            string taskOn = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><Enabled>true</Enabled></Settings></Task>";
            sb.Append("task xml: on " + StartupTask.FromXml(taskOn) + ", off " + StartupTask.FromXml(taskOn.Replace("<Enabled>true</Enabled></Settings>", "<Enabled>false</Enabled></Settings>"))
                + ", no setting " + StartupTask.FromXml(taskOn.Replace("<Enabled>true</Enabled></Settings>", "</Settings>")) + ", trigger off only " + StartupTask.FromXml(taskOn.Replace("<Enabled>true</Enabled></LogonTrigger>", "<Enabled>false</Enabled></LogonTrigger>"))
                + ", empty " + StartupTask.FromXml("") + ", broken " + StartupTask.FromXml("<Task") + "\n");
            sb.Append("task commands: " + StartupTask.ChangeArgs(true) + " | " + StartupTask.ChangeArgs(false) + "\n");
            Settings cs = Settings.Parse(new string[] { "offset=40", "interval=300" });
            sb.Append("settings: offset " + cs.OffsetFromRight + ", interval " + cs.IntervalSec + ", saved text " + cs.Serialize().Replace("\r\n", ";")
                + " round trip " + Settings.Parse(cs.Serialize().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries)).IntervalSec
                + ", old file (offset only) interval " + Settings.Parse(new string[] { "offset=5" }).IntervalSec + ", bad interval " + Settings.Parse(new string[] { "interval=7" }).IntervalSec + ", text interval " + Settings.Parse(new string[] { "interval=abc" }).IntervalSec + "\n");
            // Wave 2: the new settings lines, defaults and damage; the alert and snooze menu per state; the alerts
            // themselves (threshold, once per outage, not while snoozed, a refused notification retried after 15 min,
            // not checked yet never counts, this PC never alerts); the notification's XML; the compact pill.
            long t0 = new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            Settings sd = Settings.Parse(new string[0], t0);
            sb.Append("settings defaults: alerts " + sd.Alerts + ", after " + sd.AlertAfterMin + ", every taskbar " + sd.AllTaskbars + ", compact " + sd.Compact + ", snooze " + sd.SnoozeUntil + "\n");
            Settings s2 = Settings.Parse(new string[] { "compact=1", "all_taskbars=0", "alerts=0", "alert_after=30", "snooze_until=" + (t0 + 3600) }, t0);
            sb.Append("settings set: alerts " + s2.Alerts + ", after " + s2.AlertAfterMin + ", every taskbar " + s2.AllTaskbars + ", compact " + s2.Compact + ", snooze +" + (s2.SnoozeUntil - t0) + " s"
                + ", round trip " + (Settings.Parse(s2.Serialize().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries), t0).Serialize() == s2.Serialize()) + "\n");
            Settings s3 = Settings.Parse(new string[] { "compact=2", "alerts=x", "alert_after=7", "snooze_until=" + (t0 + 30 * 86400), "all_taskbars=-1" }, t0);
            sb.Append("settings damaged: alerts " + s3.Alerts + ", after " + s3.AlertAfterMin + ", every taskbar " + s3.AllTaskbars + ", compact " + s3.Compact + ", snooze " + s3.SnoozeUntil
                + ", huge snooze " + Settings.Parse(new string[] { "snooze_until=99999999999999999" }, t0).SnoozeUntil + "\n");
            DateTime evening = new DateTime(2026, 11, 22, 21, 30, 0), night = new DateTime(2026, 11, 23, 2, 0, 0);
            sb.Append("snooze: 1 hour -> " + OfflineAlerts.SnoozeEnd(OfflineAlerts.SnoozeUntil("1h", evening), evening) + ", morning in the evening -> " + OfflineAlerts.SnoozeEnd(OfflineAlerts.SnoozeUntil("morning", evening), evening)
                + ", morning after midnight -> " + OfflineAlerts.SnoozeEnd(OfflineAlerts.SnoozeUntil("morning", night), night) + ", off " + OfflineAlerts.SnoozeUntil("off", evening)
                + ", in 3 days -> " + OfflineAlerts.SnoozeEnd(OfflineAlerts.SnoozeUntil("1h", evening) + 3 * 86400, evening) + "\n");
            Widget.MenuHandlers ah = new Widget.MenuHandlers(); ah.NowLocal = evening; ah.SnoozeUntil = OfflineAlerts.SnoozeUntil("1h", evening); ah.AlertAfterMin = 30; ah.Compact = true; ah.AllTaskbars = false;
            sb.Append("menu snoozed: " + string.Join(" / ", Widget.BuildLabels(ah).ToArray()) + "\n");
            using (ContextMenuStrip built = Widget.BuildMenu(true, 1f, ah))
            {
                List<string> got = new List<string>();
                foreach (ToolStripItem it in built.Items)
                {
                    ToolStripMenuItem mi = it as ToolStripMenuItem;
                    if (mi == null) { got.Add("-"); continue; }
                    if (!mi.HasDropDownItems) { got.Add((mi.Checked ? "x " : "") + mi.Text); continue; }
                    List<string> ch = new List<string>();
                    foreach (ToolStripItem ci in mi.DropDownItems) { ToolStripMenuItem c = ci as ToolStripMenuItem; ch.Add(c == null ? "-" : (c.Checked ? "x " : "") + c.Text); }
                    got.Add(mi.Text + " [" + string.Join(", ", ch.ToArray()) + "]");
                }
                sb.Append("built snoozed menu matches the labels: " + (string.Join("|", got.ToArray()) == string.Join("|", Widget.BuildLabels(ah).ToArray())) + "\n");
            }
            ah.Alerts = false;
            using (ContextMenuStrip built = Widget.BuildMenu(true, 1f, ah))
            {
                ToolStripMenuItem sn = (ToolStripMenuItem)built.Items[4], al = (ToolStripMenuItem)built.Items[5];
                sb.Append("menu alerts off: " + al.Text + ", snooze enabled " + sn.Enabled + ", threshold enabled " + al.DropDownItems[2].Enabled + ", test alert enabled " + al.DropDownItems[al.DropDownItems.Count - 1].Enabled + "\n");
            }
            {
                List<Machine> am = TestFleet();
                Machine ze2 = am[0], ha2 = am[1], po2 = am[2], he2 = am[3], ar2 = am[4];
                OfflineAlerts oa = new OfflineAlerts();
                Settings on = new Settings();   // alerts on, after 10 min
                List<string> shownT = new List<string>();
                bool accept = true;
                Func<string, string, bool> send = delegate(string title, string text) { shownT.Add(title + " | " + text); return accept; };
                Action<long> round = delegate(long t)
                {
                    string r = oa.Round(am, on, t0 + t, send);
                    sb.Append("  alerts at +" + (t / 60) + " min: " + (r.Length > 0 ? r : "none") + (oa.RetryAt > 0 ? " (retry at +" + ((oa.RetryAt - t0) / 60) + " min)" : "") + "\n");
                };
                sb.Append("alerts:\n");
                ze2.ProbeOk = false; ha2.ProbeOk = false; ha2.ProbeError = "Connection timed out"; po2.ProbeOk = true; he2.ProbeOk = null; ar2.ProbeOk = true;
                round(0); round(9 * 60); round(10 * 60); round(11 * 60);
                ha2.ProbeOk = true; round(12 * 60); ha2.ProbeOk = false; round(13 * 60);
                po2.ProbeOk = false; po2.ProbeError = "Connection refused"; ar2.ProbeOk = false; ar2.ProbeError = "";
                on.SnoozeUntil = t0 + 40 * 60; round(23 * 60); round(30 * 60);
                on.SnoozeUntil = 0; accept = false; round(31 * 60); round(40 * 60); accept = true; round(46 * 60);
                on.Alerts = false; po2.ProbeOk = true; po2.ProbeOk = false; round(47 * 60);
                OfflineAlerts back = OfflineAlerts.Parse(oa.Serialize());
                sb.Append("  saved and read back: offline " + string.Join(",", new List<string>(back.OfflineSince.Keys).ToArray()) + ", sent " + string.Join(",", back.Sent.ToArray())
                    + ", broken file " + OfflineAlerts.Parse("{not json").OfflineSince.Count + "\n");
                oa.Observe(am, t0 + 47 * 60 + OfflineAlerts.StaleSeconds + 60);
                sb.Append("  after a gap with no rounds the outage restarts at the next round: +" + ((oa.Since("Okeanos") - t0) / 60) + " min\n");
                foreach (string t in shownT) sb.Append("  handed to Windows: " + t + "\n");
            }
            sb.Append("toast xml: " + Toast.Xml("A & B <x>", "It's \"down\"", "https://example.com/?a=1&b=2") + "\n");
            string script = Toast.Script("It's", "x", "u");
            sb.Append("toast script: apostrophe escaped " + Toast.Xml("It's", "x", "u").Contains("<text>It&apos;s</text>") + ", app id " + script.Contains(Toast.AppId) + ", exit codes " + (script.Contains("exit 0") && script.Contains("exit 1")) + "\n");
            // A machine name or an ssh error with typographic quotes or control characters (a banner's colour codes) still
            // gives a notification: its XML loads and the script that shows it parses (run-tests.ps1 parses each
            // toast-script-<n>.ps1 written here; it never runs them).
            string[][] odd = {
                new string[] { "Atlas’s PC is offline", "No answer over ssh for 12 min (Connection refused)" },
                new string[] { "‘Lab’ box is offline", "No answer (“banner” ‚quoted‛)" },
                new string[] { "Nyx is offline", "No answer (\u001B[1mWelcome\u001B[0m\u0007 to the box)" },
                new string[] { "Odd 🚀 PC is offline", "half \uD83D emoji and \uFFFF" } };
            for (int i = 0; i < odd.Length; i++)
            {
                string ox = Toast.Xml(odd[i][0], odd[i][1], "https://example.com/");
                string loads;
                try { System.Xml.XmlDocument xd = new System.Xml.XmlDocument(); xd.LoadXml(ox); loads = "loads, text '" + xd.SelectSingleNode("//text[2]").InnerText + "'"; }
                catch (Exception e) { loads = "does not load (" + e.GetType().Name + ")"; }
                string sp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath)), "toast-script-" + (i + 1) + ".ps1");
                File.WriteAllText(sp, Toast.Script(odd[i][0], odd[i][1], "https://example.com/"), new UTF8Encoding(true));
                bool ascii = true; foreach (char c in Toast.Script(odd[i][0], odd[i][1], "u")) if (c > 126) ascii = false;
                sb.Append("toast " + (i + 1) + ": xml " + loads + ", script ASCII only " + ascii + "\n");
            }
            foreach (float sc in new float[] { 1f, 1.25f })
            {
                Painter.PillLayout full = Painter.LayOut(s.Machines, sc), small = Painter.LayOut(s.Machines, sc, true);
                bool between = true; for (int i = 0; i + 1 < small.Ends.Length; i++) between &= small.Ends[i] > small.DotX[i] + Painter.CompactDot * sc && small.Ends[i] < small.DotX[i + 1];
                using (Bitmap cb = Painter.Pill(s.Machines, true, sc, false, true))
                    sb.Append("compact pill at " + sc.ToString(CultureInfo.InvariantCulture) + ": width " + small.W + " of " + full.W + ", matches drawn " + (cb.Width == small.W) + ", cell edges between dots " + between
                        + ", cells " + string.Join(" ", Array.ConvertAll(new float[] { 0, small.Ends[0] + 1, small.W - 1 }, x => s.Machines[Painter.PillCellAt(Painter.PillCellEnds(s.Machines, sc, true), x)].Code)) + "\n");
            }
            List<Row> snoozedRows = Painter.CardRows(s, 0, false, 1, false, now, "Alerts snoozed until today 13:00");
            sb.Append("card notice: " + snoozedRows[snoozedRows.Count - 3].Left + " / then " + snoozedRows[snoozedRows.Count - 2].Kind + "\n");
            sb.Append("footers: " + Collector.EveryText(60) + " / " + Collector.EveryText(120) + " / " + Collector.EveryText(600) + "; labels " + string.Join(", ", Array.ConvertAll(Collector.IntervalChoices, new Converter<int, string>(Collector.IntervalLabel))) + "\n");
            // The extended view: a probe's work lines (with a cut-off second answer), then every machine's rows.
            Machine ha = s.Machines[1];
            ha.Headless = 1;
            string work = "@@WRUN Run 2026-11-23-01-07-0708 · running · 4 h 10 min of 5.5 h worked, 1 h 20 min left (hard end 06:41 New York (UTC−5)) · 26/32 tasks done\n"
                + "@@WNEXT Next: task 27 \"Add the export test\"\n@@WHEAD 01:02:03\n@@WHEAD 4210\n@@WDOCK forge-01|Up 3 hours\n@@WDOCK old-db|Exited (0) 2 days ago\n@@WEND\n";
            ha.Work = WorkInfo.Parse(work);
            WorkInfo cut = WorkInfo.Parse("@@WRUN Run x · paused · 1 h of 2 h worked · 1/3 tasks done\n");
            sb.Append("work parse: ok " + ha.Work.Ok + ", runs " + ha.Work.Runs.Count + ", run " + ha.Work.Runs[0].Id + " " + ha.Work.Runs[0].Status + " " + ha.Work.Runs[0].Done + "/" + ha.Work.Runs[0].Total
                + " left " + ha.Work.Runs[0].Left + ", next " + ha.Work.Runs[0].Next + ", headless " + string.Join(";", ha.Work.HeadlessMinutes.ConvertAll(v => v.ToString("0.#", CultureInfo.InvariantCulture)).ToArray())
                + ", containers " + ha.Work.Containers.Count + "\n");
            sb.Append("work parse cut off: ok " + cut.Ok + ", runs " + cut.Runs.Count + ", error " + cut.Error + "\n");
            FeedTests(sb, now);
            ViewTests(sb, now);
            DetailTests(sb, now);
            WordTests(sb, now);
            // The card's Show more details button, where a click opens the view, and the view's window itself.
            foreach (float sc in new float[] { 1.25f, 1f })
            {
                Rectangle btn;
                using (Bitmap cb = Painter.Card(Sample(), false, true, sc, 1380, -1, false, now, out btn))
                    sb.Append("details button at " + sc.ToString(CultureInfo.InvariantCulture) + ": " + (!btn.IsEmpty && new Rectangle(Point.Empty, cb.Size).Contains(btn) ? "inside the card" : "missing") + "\n");
                using (DetailsForm f = new DetailsForm())
                {
                    f.Opacity = 0; f.ShowInTaskbar = false; f.Now = Sample().At;
                    // Windows cuts a window to the screen (1024 x 768 on the CI machine) unless its MaximumSize allows more.
                    Action<int, int> size = delegate(int w, int h)
                    {
                        Size want = new Size((int)(w * sc), (int)(h * sc)); f.MaximumSize = want;
                        Native.SetWindowPos(f.Handle, IntPtr.Zero, 0, 0, want.Width, want.Height, Native.SWP_NOMOVE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE); Application.DoEvents();
                        if (f.Size != want) sb.Append("(the screen cut the window to " + f.Width + " x " + f.Height + ") ");
                    };
                    f.Location = Point.Empty; f.Show(); size(900, 600);
                    f.Display(Sample(), sc != 1f, sc, false); Application.DoEvents();
                    sb.Append("details window at " + sc.ToString(CultureInfo.InvariantCulture) + ": " + f.Check());
                    size(640, 500);
                    sb.Append("; after a resize: " + f.Check() + "\n");
                    size(1300, 860);
                    sb.Append("details window, larger: " + f.Check());
                    f.Toggle(0); sb.Append("; Atlas opened: " + f.Check()); f.Toggle(0); sb.Append("; closed again: " + f.Check() + "\n");
                    // A click on the words, a click beside them, then a click on the words that hide the lines again.
                    Action<string, int> click = delegate(string what, int beside)
                    {
                        Rectangle w = f.View.ScoreToggles[0].Key; f.ClickAt(new Point(w.X + w.Width / 2 - beside, w.Y + w.Height / 2));
                        sb.Append((what.Length > 0 ? "; " + what : "") + ": score lines on " + f.View.Said.FindAll(l => l.Contains("Confidence")).Count + " card(s), " + f.Check());
                    };
                    sb.Append("details window, click on how Atlas's score was made"); click("", 0); click("beside the words", 400); click("on them again", 0); sb.Append("\n");
                    Snapshot alone = Sample(); alone.Machines.RemoveRange(1, 3);
                    f.Display(alone, sc != 1f, sc, false); sb.Append("details window, 1 machine: " + f.Check() + "\n");
                    f.Close();
                }
            }
            po.Work = cut;
            // Claude Code usage: CLI lines (this PC's zone dropped, another zone kept), an older reading whose latest check
            // failed, no limits printed, the Mac usage widget's reading, and not read yet (Krios).
            ze.Usage = UsageInfo.Parse("You are currently using your subscription\n\nCurrent session: 18% used · resets Nov 23, 10:20am (America/New_York)\n"
                + "Current week (all models): 96% used · resets Nov 25, 3pm (America/New_York)\nCurrent week (Fable): 28% used · resets Nov 25, 3pm (America/New_York)\n@@UACCT owner@example.com|Example Labs\n@@UEND\n", now);
            ha.Usage = UsageInfo.Parse("Current session: 0% used · resets Nov 23, 11:59am (America/Detroit)\nCurrent week (all models): 72.5% used · resets Nov 26, 7:59pm (America/Los_Angeles)\n@@UEND\n", now.AddMinutes(-20));
            ha.Usage.Error = "no answer in 40 s";
            po.Usage = UsageInfo.Parse("@@UEND\n", now);
            he.Usage = UsageInfo.Parse("@@UREAD {\"scoped\":[],\"fetchedAt\":" + (now.ToUnixTimeSeconds() - 750) + ".5,\"weekly\":{\"used\":91,\"kind\":\"weekly\"}}\n@@UEND\n", now);
            UsageInfo ucut = UsageInfo.Parse("", now);
            sb.Append("usage parse: Kronos " + ze.Usage.Session + "/" + ze.Usage.Week + " " + ze.Usage.Source + ", Hyperion " + he.Usage.Week + " " + he.Usage.Source + " no 5-hour " + he.Usage.NoSession
                + ", empty ok " + ucut.Ok + " error " + ucut.Error + "\n");
            sb.Append("claude -p counts: work run " + Collector.HeadlessArg.IsMatch("claude.exe -p \"go\"") + ", usage check " + Collector.HeadlessArg.IsMatch("claude.exe -p \"/usage\" --no-session-persistence")
                + ", remote usage check " + Collector.HeadlessArg.IsMatch("claude.exe -p /usage --no-session-persistence") + "\n");
            // The account line from ~/.claude.json text, and a personal default organization left out of the name.
            UsageInfo ua = UsageInfo.Parse(UsageInfo.AccountLine("{\"x\":1,\"oauthAccount\": {\"emailAddress\": \"a@b.c\", \"organizationName\": \"a@b.c's Organization\"}}") + "@@UEND\n", now);
            sb.Append("usage account: " + ua.Who + " | " + ze.Usage.Who + "\n");
            float[] ends = Painter.PillCellEnds(s.Machines, 1f);
            List<string> hits = new List<string>();
            foreach (float x in new float[] { 0, ends[0] - 1, ends[0] + 1, ends[3] + 1, 5000 }) hits.Add(s.Machines[Painter.PillCellAt(ends, x)].Code);
            sb.Append("cells: " + string.Join(" ", hits.ToArray()) + "\n");
            foreach (float sc in new float[] { 1f, 1.25f })
                using (Bitmap pb = Painter.Pill(s.Machines, true, sc, false))
                {
                    Painter.PillLayout lay = Painter.LayOut(s.Machines, sc);
                    bool inside = true; for (int i = 0; i + 1 < lay.Ends.Length; i++) inside &= lay.Ends[i] > lay.NameX[i] + lay.NameWidth[i] && lay.Ends[i] < lay.DotX[i + 1];
                    // The System Stats widget's pill height (34 DIP, rounded up as it does) and its 8 DIP side padding.
                    bool hw = pb.Height == (int)Math.Ceiling(34 * sc) && Math.Abs(lay.X[0] - 8 * sc) < 0.01f;
                    List<string> cw = new List<string>(); for (int i = 0; i < lay.Cell.Length; i++) cw.Add(Math.Round(lay.Cell[i] / sc).ToString(CultureInfo.InvariantCulture));
                    sb.Append("pill layout at " + sc.ToString(CultureInfo.InvariantCulture) + ": " + pb.Width + "x" + pb.Height + " px, width matches drawn pill " + (lay.W == pb.Width ? "yes" : "no") + ", cell edges between names " + (inside ? "yes" : "no")
                        + ", HW height and padding " + (hw ? "yes" : "no") + ", cell widths (DIP) " + string.Join(" ", cw.ToArray()) + "\n");
                }
            // Wave 3: config.json (valid, broken, each refused value, the example), the pill for 3 and 8 machines, the
            // uptime history (spacing, unknown rounds, gaps, a clock ahead, pruning, days in a time zone, a round trip, a
            // damaged file), the all-machines filter and sort, the view settings, the uptime rows and the alerts' pruning.
            {
                Func<MachineConfig, string> desc = delegate(MachineConfig c)
                {
                    List<string> l = new List<string>();
                    foreach (Machine m in c.Machines) l.Add(m.Name + "/" + m.Code + "/" + m.Kind + "/" + (m.Alias ?? "-") + "/" + m.Os + "/" + m.Runners.Length);
                    return string.Join(", ", l.ToArray()) + (c.Error.Length > 0 ? " | error: " + c.Error : "");
                };
                // No config.json: this PC alone, under its Windows name (a made-up one here).
                sb.Append("config default: " + desc(MachineConfig.ThisPcOnly("DEMO-PC")) + "\n");
                sb.Append("config Edit config creates: " + desc(MachineConfig.FromText(MachineConfig.Starter("DEMO-PC"), null)) + "\n");
                MachineConfig good = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\",\"os\":\"Windows 11 Home\"},{\"name\":\"Talos\",\"ssh\":\"typhon-lan\",\"os\":\"Ubuntu 22.04\",\"runners\":[\"typhon-\",\"talos-\"]},{\"name\":\"Build box\",\"ssh\":\"builder@build-1.test\",\"os\":\"Ubuntu 24.04\",\"runners\":[\"build-\"]}]}", SampleConfig());
                sb.Append("config 3 machines: " + desc(good) + "\n");
                // Every value comes from the file: seat, former names (a string or a list), icon, runner lists, scores address.
                {
                    MachineConfig full = MachineConfig.FromText("{\"machines\":[{\"name\":\"Talos\",\"ssh\":\"typhon\",\"seat\":\"typhon\",\"former\":\"Typhon\",\"icon\":\"visor\"},{\"name\":\"Box\",\"ssh\":\"box\",\"former\":[\"Old box\",\"Crate\"]}],\"runnerSources\":[\"orgs/example-org\"],\"scoresUrl\":\"https://scores.example.com/api/today\"}", null);
                    sb.Append("config every key: " + desc(full) + ", seat " + full.Machines[0].Seat + ", former " + string.Join("/", full.Machines[0].Former) + " and " + string.Join("/", full.Machines[1].Former)
                        + ", icons " + full.Machines[0].Icon + " and " + (full.Machines[1].Icon.Length == 0 ? "(first letter)" : full.Machines[1].Icon) + ", runner sources " + string.Join(" ", full.RunnerSources) + ", scores " + full.ScoresUrl + "\n");
                }
                sb.Append("config broken JSON: " + desc(MachineConfig.FromText("{\"machines\": [ {\"name\": \"Kronos\"", good)) + "\n");
                sb.Append("config broken at the first start: " + desc(MachineConfig.FromText("not json", null)) + "\n");
                string[] bad = {
                    "[]", "{}", "{\"machines\":[]}", "{\"machines\":[1]}", "{\"machines\":[{\"code\":\"X\"}]}",
                    "{\"machines\":[{\"name\":\"A\",\"ssh\":\"-oProxyCommand=calc\"}]}", "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a b\"}]}",
                    "{\"machines\":[{\"name\":\"A\"}]}", "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a\",\"kind\":\"mac\"}]}",
                    "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a\",\"code\":\"ABCD\"}]}", "{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\"},{\"name\":\"kronos\",\"ssh\":\"z\"}]}",
                    "{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\",\"former\":[\"Old\"]},{\"name\":\"old\",\"ssh\":\"o\"}]}",
                    "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a\",\"icon\":\"crown\"}]}", "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a\",\"former\":[1]}]}",
                    "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a\"}],\"runnerSources\":[\"users/x\"]}", "{\"machines\":[{\"name\":\"A\",\"ssh\":\"a\"}],\"scoresUrl\":\"http://x.test/s\"}",
                    "{\"machines\":[{\"name\":\"Alpha\",\"ssh\":\"a\"},{\"name\":\"Alps\",\"ssh\":\"b\"}]}",
                    "{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\"},{\"name\":\"Other\",\"kind\":\"local\",\"code\":\"OT\"}]}",
                    "{\"machines\":[{\"name\":\"A name that is far too long\",\"ssh\":\"a\"}]}",
                    "{\"machines\":[{\"name\":\"M1\",\"ssh\":\"a\"},{\"name\":\"M2\",\"ssh\":\"a\"},{\"name\":\"M3\",\"ssh\":\"a\"},{\"name\":\"M4\",\"ssh\":\"a\"},{\"name\":\"M5\",\"ssh\":\"a\"},{\"name\":\"M6\",\"ssh\":\"a\"},{\"name\":\"M7\",\"ssh\":\"a\"},{\"name\":\"M8\",\"ssh\":\"a\"},{\"name\":\"M9\",\"ssh\":\"a\"}]}" };
                foreach (string b in bad) { MachineConfig c = MachineConfig.FromText(b, good); sb.Append("config refused: " + c.Error + " | kept " + c.Machines.Count + "\n"); }
                // A tablet: what it needs, and that its ssh alias is left out. #T = the tablet's keys.
                foreach (string t in new string[] { "\"device\":\"echo-tablet:5555\"", "\"via\":\"Box\"", "\"via\":\"Box\",\"device\":\"a;reboot\"", "\"via\":\"Bax\",\"device\":\"echo-tablet\"", "\"via\":\"Echo\",\"device\":\"echo-tablet\"",
                    "\"via\":\"BOX\",\"device\":\"adb-echo-1 (2)._adb-tls-connect._tcp\",\"ssh\":\"echo\"",
                    "\"via\":\"Box\",\"device\":\"127.0.0.1:5555\",\"bridgePort\":5099", "\"via\":\"Box\",\"device\":\"echo\",\"bridgePort\":0", "\"via\":\"Box\",\"device\":\"echo\",\"bridgePort\":5037.5", "\"via\":\"Box\",\"device\":\"echo\",\"bridgePort\":\"5099\"" })
                {
                    MachineConfig c = MachineConfig.FromText("{\"machines\":[{\"name\":\"Box\",\"ssh\":\"box\"},{\"name\":\"Echo\",\"kind\":\"android\"," + t + "}]}", good);
                    sb.Append(c.Error.Length > 0 ? "config tablet refused: " + c.Error + " | kept " + c.Machines.Count + "\n" : "config tablet: " + desc(c) + ", device " + c.Fresh()[1].Device + ", ssh " + Bridge.Tunnel(c.Fresh()[0], c.Fresh()[1]).Trim() + "\n");
                }
                sb.Append("config plan feed on a tablet: " + MachineConfig.FromText(MachineConfig.Example.Replace("\"machine\": \"Selene\"", "\"machine\": \"Echo\""), good).Error + "\n");
                MachineConfig ex = MachineConfig.FromText(MachineConfig.Example, null);
                sb.Append("config example: " + (ex.Error.Length == 0 && desc(ex) == desc(SampleConfig()) + ", Echo/EC/android/-/Android 16/0" && ex.Machines[4].Via == "Atlas" && ex.RunnerSources.Length == 2 && ex.ScoresUrl.Length > 0 && ex.PlanMachine == "Selene" ? "parses to the sample fleet and a tablet" : "differs: " + desc(ex)) + "\n");
                sb.Append("config local kind drops the ssh alias: " + desc(MachineConfig.FromText("{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\",\"ssh\":\"kronos\"}]}", null)) + "\n");
                // The pill grows and shrinks with the list.
                foreach (int n in new int[] { 3, 8 })
                {
                    StringBuilder js = new StringBuilder("{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\"}");
                    for (int i = 1; i < n; i++) js.Append(",{\"name\":\"Node " + i + "\",\"ssh\":\"node" + i + "\"}");   // no codes: made from the names
                    MachineConfig c = MachineConfig.FromText(js.Append("]}").ToString(), null);
                    List<Machine> ms = c.Fresh();
                    foreach (Machine m in ms) { m.ProbeOk = true; m.HbKnown = true; Rules.Classify(m, now); }
                    using (Bitmap pb = Painter.Pill(ms, true, 1f, false))
                    using (Bitmap cb = Painter.Pill(ms, true, 1f, false, true))
                    {
                        float[] e2 = Painter.PillCellEnds(ms, 1f);
                        sb.Append("pill with " + n + " machines: " + c.Error + "codes " + string.Join(" ", c.Machines.ConvertAll(delegate(Machine m) { return m.Code; }).ToArray())
                            + ", width " + pb.Width + " (compact " + cb.Width + "), height " + pb.Height + ", cells " + e2.Length + ", last cell " + ms[Painter.PillCellAt(e2, 5000)].Name + "\n");
                    }
                }
                // Uptime history.
                long d0 = new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
                UptimeHistory uh = new UptimeHistory();
                List<Machine> hm = TestFleet();
                Machine hzeu = hm[0], hhad = hm[1], hpos = hm[2], hsun = hm[3], hare = hm[4];
                Action<long, bool?, string> step = delegate(long t, bool? ok, string lvl)
                {
                    foreach (Machine m in hm) { m.Late = false; m.ProbeOk = true; m.Level = "yellow"; }
                    hzeu.Level = "green"; hhad.ProbeOk = ok; hhad.Level = lvl; hare.ProbeOk = null; hare.Level = "red";
                    hsun.ProbeOk = false; hsun.Late = true; hsun.Level = "red";   // a check that did not answer in time: unknown
                    uh.Add(hm, d0 + t);
                };
                // Day 1 (Nov 20): Forge working 06:00-12:00, idle until 18:00, offline 18:00-20:00, nothing after (widget closed).
                for (long t = 6 * 3600; t < 12 * 3600; t += 60) step(t, true, "green");
                for (long t = 12 * 3600; t < 18 * 3600; t += 60) step(t, true, "yellow");
                for (long t = 18 * 3600; t < 20 * 3600; t += 60) step(t, false, "red");
                int rows1 = uh.Rows["Forge"].Count;
                sb.Append("history rows: Forge " + rows1 + " (a level change or every 5 min), Atlas " + uh.Rows["Atlas"].Count + ", Nyx " + (uh.Rows.ContainsKey("Nyx") ? "some" : "none (never checked)")
                    + ", Selene " + (uh.Rows.ContainsKey("Selene") ? "some" : "none (late checks)") + "\n");
                // Day 3 (Nov 22), from 08:00: Forge up 4 h. A row from a clock that ran ahead (+2 h) is dropped first.
                uh.Rows["Forge"].Add(new long[] { d0 + 2 * 86400 + 10 * 3600, 2 });
                for (long t = 2 * 86400 + 8 * 3600; t < 2 * 86400 + 12 * 3600; t += 60) step(t, true, "green");
                long nowH = d0 + 2 * 86400 + 12 * 3600;
                double? tot; double?[] days = uh.Daily("Forge", nowH, TimeSpan.Zero, out tot);
                Func<double?[], string> show = delegate(double?[] a)
                {
                    List<string> l = new List<string>();
                    foreach (double? x in a) l.Add(x.HasValue ? (x.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) : "-");
                    return string.Join(" ", l.ToArray());
                };
                sb.Append("history Forge days (UTC): " + show(days) + " | total " + (tot.HasValue ? (tot.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) : "-") + "\n");
                days = uh.Daily("Forge", nowH, TimeSpan.FromHours(-6), out tot);
                sb.Append("history Forge days (UTC-6): " + show(days) + "\n");
                sb.Append("history Nyx: " + show(uh.Daily("Nyx", nowH, TimeSpan.Zero, out tot)) + " | total " + (tot.HasValue ? "?" : "none") + "\n");
                string ser = uh.Serialize(nowH);
                UptimeHistory back = UptimeHistory.Parse(ser);
                sb.Append("history round trip: " + (back.Serialize(nowH) == ser) + ", " + ser.Length + " characters\n");
                Func<long, string> kept = delegate(long at) { UptimeHistory pr = UptimeHistory.Parse(uh.Serialize(at)); return pr.Rows.ContainsKey("Forge") ? pr.Rows["Forge"].Count.ToString(CultureInfo.InvariantCulture) : "0"; };
                sb.Append("history prune, Forge rows: now " + kept(nowH) + ", 15 days after Nov 20 15:00 " + kept(d0 + 15 * 86400L + 15 * 3600) + ", 16 days after the last " + kept(nowH + 16 * 86400L) + "\n");
                sb.Append("history damaged: " + UptimeHistory.Parse("{\"v\":1,\"m\":{\"A\":[[1,2],[\"x\",1],[3,9],[2],[0,1],[5,0]]}}").Serialize(10) + ", not JSON " + UptimeHistory.Parse("{{").Rows.Count + "\n");
                // A machine taken out of config.json (Talos): its history.json rows still load, no shown machine takes them, and
                // they age out after 15 days.
                {
                    UptimeHistory retiredH = UptimeHistory.Parse("{\"v\":1,\"m\":{\"Atlas\":[[" + (nowH - 1800) + ",2]],\"Talos\":[[" + (nowH - 1800) + ",1],[" + (nowH - 900) + ",2]]}}");
                    List<Machine> shownNow = Machine.All(); retiredH.Apply(shownNow, nowH, TimeSpan.Zero);
                    List<string> ok = new List<string>(retiredH.Rows.Keys); ok.Sort(StringComparer.Ordinal);
                    sb.Append("history with an unlisted machine's rows: keys " + string.Join(" ", ok.ToArray()) + " (Talos " + retiredH.Rows["Talos"].Count + " rows), shown "
                        + string.Join(" ", shownNow.ConvertAll(delegate(Machine m) { return m.Code + (m.UptimePct.HasValue ? " " + (m.UptimePct.Value * 100).ToString("0", CultureInfo.InvariantCulture) : " -"); }).ToArray())
                        + ", Talos rows 16 days later " + (UptimeHistory.Parse(retiredH.Serialize(nowH + 16 * 86400L)).Rows.ContainsKey("Talos") ? "kept" : "gone") + "\n");
                }
                string hdir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath)), "history-test");
                Directory.CreateDirectory(hdir);
                string hpath = Path.Combine(hdir, "history.json");
                foreach (string f in new string[] { hpath, hpath + ".corrupt" }) if (File.Exists(f)) File.Delete(f);
                uh.Path2 = hpath; uh.Save(nowH);
                UptimeHistory loaded = UptimeHistory.Load(hpath);
                sb.Append("history file: saved and loaded the same " + (loaded.Serialize(nowH) == ser) + ", not dirty " + !uh.Dirty + "\n");
                File.WriteAllText(hpath, "{\"v\":1,\"m\":{\"Forge\":[[1,");
                UptimeHistory dmg = UptimeHistory.Load(hpath);
                sb.Append("history file damaged: " + dmg.Rows.Count + " machines, kept as .corrupt " + File.Exists(hpath + ".corrupt") + "\n");
                // A history.json another program held at start (a backup or virus scan) is added to, never written over.
                Func<string> keys = delegate { UptimeHistory a = UptimeHistory.Load(hpath); List<string> k = new List<string>(a.Rows.Keys); k.Sort(StringComparer.Ordinal); return k.Count == 0 ? "none" : string.Join(" ", k.ToArray()); };
                File.WriteAllText(hpath, "{\"v\":1,\"m\":{\"Old\":[[" + (nowH - 3600).ToString(CultureInfo.InvariantCulture) + ",2]]}}");
                UptimeHistory lk;
                using (new FileStream(hpath, FileMode.Open, FileAccess.Read, FileShare.None)) lk = UptimeHistory.Load(hpath);
                lk.Rows["Forge"] = new List<long[]> { new long[] { nowH - 60, 2 } }; lk.Dirty = true;
                using (new FileStream(hpath, FileMode.Open, FileAccess.Read, FileShare.None)) lk.Save(nowH);
                string stillLocked = keys();
                lk.Save(nowH);
                sb.Append("history file locked at start: after a save while still locked " + stillLocked + ", after the next save " + keys() + "\n");
                // A settings.txt another program held at start keeps the owner's choices: a change made meanwhile is added to
                // them, and nothing is written while the file still can't be read.
                string spath = Path.Combine(hdir, "settings.txt");
                File.WriteAllText(spath, "compact=1\r\ninterval=300\r\n");
                Settings ls;
                using (new FileStream(spath, FileMode.Open, FileAccess.Read, FileShare.None)) ls = Settings.Load(spath);
                ls.Alerts = false;
                using (new FileStream(spath, FileMode.Open, FileAccess.Read, FileShare.None)) ls.Save();
                string sLocked = File.ReadAllText(spath).Replace("\r\n", ";");
                ls.Save();
                Settings sBack = Settings.Load(spath);
                sb.Append("settings file locked at start: file while still locked '" + sLocked + "', after the next save compact " + sBack.Compact + ", interval " + sBack.IntervalSec
                    + ", alerts " + sBack.Alerts + ", in use compact " + ls.Compact + "\n");
                // The same for alerts.json: an outage's start and its sent alert survive, so the alert is not shown twice.
                string alpath = Path.Combine(hdir, "alerts.json");
                long at0 = 1765300000;
                File.WriteAllText(alpath, "{\"offline_since\":{\"Selene\":" + at0 + "},\"sent\":[\"Selene\"],\"seen_at\":" + (at0 + 60) + "}");
                List<Machine> ams = SampleConfig().Fresh(); foreach (Machine am in ams) am.ProbeOk = am.Name == "Selene" ? (bool?)false : true;
                OfflineAlerts la;
                using (new FileStream(alpath, FileMode.Open, FileAccess.Read, FileShare.None)) la = OfflineAlerts.Load(alpath);
                List<string> toasts = new List<string>();
                Func<string, string, bool> send = delegate(string title, string body) { toasts.Add(title); return true; };
                using (new FileStream(alpath, FileMode.Open, FileAccess.Read, FileShare.None)) la.Round(ams, new Settings(), at0 + 120, send);
                la.Round(ams, new Settings(), at0 + 180, send);
                la.Round(ams, new Settings(), at0 + 800, send);
                OfflineAlerts aBack = OfflineAlerts.Load(alpath);
                sb.Append("alerts file locked at start: Selene offline since the saved start " + (aBack.Since("Selene") == at0) + ", alerts shown again " + toasts.Count + "\n");
                // Text cut to a length keeps every emoji whole (the Task cell, the saved search, config.json messages).
                string emo = "🚀";
                Machine tm = new Machine(); tm.Name = "Demo"; tm.ProbeOk = true;
                tm.Day = new FeedMachine { Jobs = new List<FeedJob> { new FeedJob { Title = new string('s', 58) + emo + "tail", State = "running" } } }; tm.RunningJobs = 1;
                string taskCell = "";
                foreach (string[] c in Painter.Summary(tm).Cells) if (c[0] == "Task") taskCell = c[1];
                string cfgErr = MachineConfig.FromText("{\"machines\":[{\"name\":\"" + new string('n', 19) + emo + "\",\"ssh\":\"demo-host\"}]}", null).Error;

                Settings srch = Settings.Parse(new string[] { "view.search=" + new string('q', 199) + emo });
                sb.Append("text cuts whole: task cell " + Text.Whole(taskCell) + " (" + taskCell.Length + " chars), config name message " + Text.Whole(cfgErr)
                    + ", saved search " + Text.Whole(srch.ViewSearch) + " (" + srch.ViewSearch.Length + " chars), 140-char cut " + Text.Whole(Text.Cut(new string('e', 136) + emo + "rest", 140, "..."))
                    + ", monogram '" + Text.First(emo + "Box") + "' " + Text.Whole(Text.First(emo + "Box")) + "\n");
                // Saved files are swapped in whole: the new text replaces the old one and no .tmp is left behind.
                string apath = Path.Combine(hdir, "atomic.txt");
                foreach (string f in new string[] { apath, apath + ".tmp" }) if (File.Exists(f)) File.Delete(f);
                Log.WriteAtomic(apath, "first"); string a1 = File.ReadAllText(apath);
                Log.WriteAtomic(apath, "second é"); byte[] a2 = File.ReadAllBytes(apath);
                sb.Append("atomic write: new file '" + a1 + "', replaced '" + Encoding.UTF8.GetString(a2) + "', BOM " + (a2.Length > 2 && a2[0] == 0xEF) + ", .tmp left " + File.Exists(apath + ".tmp")
                    + ", read back '" + Log.ReadShared(apath) + "'\n");
                // The age wording at each boundary (cards, footers and lists all use it).
                List<string> ages = new List<string>();
                foreach (double am in new double[] { -5, 0, 0.99, 1, 59.9, 60, 2879, 2880, double.PositiveInfinity }) ages.Add(am.ToString(CultureInfo.InvariantCulture) + " => " + Rules.Ago(am));
                sb.Append("ages: " + string.Join(" | ", ages.ToArray()) + "\n");
                sb.Append("ssh options: " + Probes.SshArgs("demo-host") + "|\n");
                // The extended view's uptime rows and the status file, from the sample.
                Snapshot smp = Sample();
                List<Row> up = new List<Row>();
                foreach (Machine m in smp.Machines) Painter.UptimeRows(up, m);
                dump("uptime rows (sample)", up);
                foreach (Machine m in smp.Machines) sb.Append("uptime " + m.Code + ": " + show(m.UptimeDays) + "\n");
                // The all-machines list.
                Func<List<Machine>, string> codes = delegate(List<Machine> l) { return l.Count == 0 ? "none" : string.Join(" ", l.ConvertAll(delegate(Machine m) { return m.Code; }).ToArray()); };
                sb.Append("filter none: " + codes(MachineFilter.Apply(smp.Machines, "", "", "", "")) + "\n");
                foreach (string q in new string[] { "ubuntu", "connection reset", "demo", "SAMPLE checks", "windows signed", "nothing-matches", "runner-1" })
                    sb.Append("filter \"" + q + "\": " + codes(MachineFilter.Apply(smp.Machines, q, "", "", "")) + "\n");
                foreach (string st in new string[] { "working", "idle", "no data", "offline" }) sb.Append("filter state " + st + ": " + codes(MachineFilter.Apply(smp.Machines, "", st, "", "")) + "\n");
                foreach (string o in new string[] { "windows", "linux", "macos" }) sb.Append("filter os " + o + ": " + codes(MachineFilter.Apply(smp.Machines, "", "", o, "")) + "\n");
                foreach (string k in MachineFilter.SortKeys) sb.Append("sort " + k + ": " + codes(MachineFilter.Apply(smp.Machines, "", "", "", k)) + "\n");
                sb.Append("filter offline windows: " + codes(MachineFilter.Apply(smp.Machines, "", "offline", "windows", "name")) + "\n");
                foreach (Machine m in smp.Machines) sb.Append("list row " + m.Code + ": " + string.Join(" | ", MachineFilter.Cells(m, smp.At)) + "\n");
                // The view settings next to the wave 2 ones.
                Settings vs = Settings.Parse(new string[] { "alerts=0", "view.search=demo = api", "view.state=offline", "view.os=macos", "view.sort=cpu" }, t0);
                sb.Append("view settings: search '" + vs.ViewSearch + "', state " + vs.ViewState + ", os " + vs.ViewOs + ", sort " + vs.ViewSort + ", alerts " + vs.Alerts
                    + ", round trip " + (Settings.Parse(vs.Serialize().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries), t0).Serialize() == vs.Serialize()) + "\n");
                Settings vb = Settings.Parse(new string[] { "view.state=gone", "view.os=amiga", "view.sort=random", "view.search=" + new string('x', 300) }, t0);
                sb.Append("view settings damaged: state '" + vb.ViewState + "', os '" + vb.ViewOs + "', sort '" + vb.ViewSort + "', search " + vb.ViewSearch.Length + " characters\n");
                // The card and the extended view say when config.json is refused.
                Snapshot ce = Sample(); ce.ConfigError = MachineConfig.FromText("{", good).Error;
                List<Row> cr = Painter.CardRows(ce, 0, false, -1, false, now);
                foreach (Row r in cr) if (r.Kind == "alert") sb.Append("card alert: " + r.Left + "\n");
                sb.Append("extended view title: " + DetailsForm.Caption(ce, false, now) + "\nextended view title, checking 5 min later: " + DetailsForm.Caption(ce, true, now.AddMinutes(5)) + "\n");
                // A machine taken out of config.json leaves no outage or sent alert behind.
                OfflineAlerts pa = new OfflineAlerts();
                List<Machine> five = TestFleet(); five[3].ProbeOk = false; five[4].ProbeOk = false;
                Settings pon = new Settings();
                pa.Round(five, pon, t0, delegate(string a, string b) { return true; });
                pa.Round(five, pon, t0 + 11 * 60, delegate(string a, string b) { return true; });
                int before = pa.OfflineSince.Count, sentBefore = pa.Sent.Count;
                pa.Round(five.GetRange(0, 4), pon, t0 + 12 * 60, delegate(string a, string b) { return true; });
                sb.Append("alerts after Krios is removed: offline " + before + " -> " + pa.OfflineSince.Count + ", alerted " + sentBefore + " -> " + pa.Sent.Count + "\n");
                // The menu's new items, with what they do.
                Widget.MenuHandlers nh = new Widget.MenuHandlers(); int clicks = 0;
                nh.All = delegate { clicks += 1; }; nh.EditConfig = delegate { clicks += 10; };
                using (ContextMenuStrip built = Widget.BuildMenu(true, 1f, nh))
                {
                    foreach (ToolStripItem it in built.Items) if (it.Text == Widget.AllLabel || it.Text == "Edit config") it.PerformClick();
                    sb.Append("menu new items: " + Widget.AllLabel + " at " + built.Items.IndexOf(FindItem(built, Widget.AllLabel)) + ", Edit config at " + built.Items.IndexOf(FindItem(built, "Edit config"))
                        + " (Open the data folder at " + built.Items.IndexOf(FindItem(built, "Open the data folder")) + "), clicks " + clicks + "\n");
                }
                // The window itself, never shown: the filter boxes start from the saved settings and the count follows.
                Settings ws = new Settings(); ws.ViewState = "offline"; ws.ViewSort = "name";
                using (AllMachinesForm f = new AllMachinesForm(ws))
                {
                    f.NoSave = true; f.SetData(smp);
                    sb.Append("all machines window: " + f.Text + " | " + f.ShownText() + "\n");
                    f.SetData(Widget.Placeholder());
                    sb.Append("all machines window, first run: " + f.ShownText() + "\n");
                }
            }
            // A step row is never a bare arrow: an empty step says what it means.
            sb.Append("step label: " + Painter.StepLabel("", 2, 5) + " | " + Painter.StepLabel(" ", 5, 5) + " | " + Painter.StepLabel("Ship it", 1, 2) + "\n");
            // Problems, the last all-machines column, takes the spare width and never drops under its minimum.
            sb.Append("problems column: " + AllMachinesForm.LastColumnWidth(1400, new int[] { 150, 210, 130, 75, 75, 75, 75, 110 }) + " | "
                + AllMachinesForm.LastColumnWidth(700, new int[] { 150, 210, 130, 75, 75, 75, 75, 110 }) + "\n");
            // TC-88: Claude limits from an old reading, or kept after a failed check, say how old they are on the card.
            foreach (double[] tc88 in new double[][] { new double[] { 2, 0 }, new double[] { 2880, 0 }, new double[] { 2, 1 } })
            {
                UsageInfo tu = new UsageInfo(); tu.Session = 95; tu.SessionReset = "Nov 20, 1:59pm"; tu.ReadAt = now.AddMinutes(-tc88[0]);
                if (tc88[1] > 0) tu.Error = "the usage check did not finish";
                ze.Usage = tu;
                List<string> tl = new List<string>();
                foreach (Row r in Painter.CardRows(s, 99, false, 0, false, now)) if (r.M == ze && (r.Kind == "lims" || r.Kind == "text")) tl.Add(r.Kind + ": " + r.Left);
                sb.Append("TC-88 limits read " + tc88[0] + " min ago" + (tc88[1] > 0 ? ", last check failed" : "") + " => " + string.Join(" | ", tl.ToArray()) + "\n");
            }
            ze.Usage = null;
            // TC-93: a rule compares the value the card shows, so 89.6 % (shown "90 %") is full and 29.6 % battery ("30 %") is not low.
            Machine tc93 = new Machine(); tc93.Name = "round"; tc93.Kind = "unix"; tc93.Os = "Ubuntu 22.04"; tc93.HbKnown = true; tc93.Hb = true; tc93.LastSeen = now;
            tc93.ProbeOk = true; tc93.GhExit = 0; tc93.ClaudeIn = true; tc93.Disks.Add(new double[] { 89.6, 100 }); tc93.MemTotal = 100; tc93.MemUsed = 89.6;
            tc93.Battery = 29.6; tc93.OnAc = false;
            Rules.Classify(tc93, now);
            sb.Append("TC-93 disk, memory 89.6 %, battery 29.6 % => " + (tc93.Problems.Count == 0 ? "no problems" : string.Join(" / ", tc93.Problems.ToArray())) + "\n");
            // TC-98: a long prompt is cut before an emoji, never through its 2 UTF-16 halves.
            StringBuilder tc98 = new StringBuilder();
            for (int i = 0; i < 99; i++) tc98.Append("ab ");
            tc98.Append("a\U0001F600 and more words after the cut");
            string cut98 = Prompts.Clean(tc98.ToString());
            sb.Append("TC-98 long prompt with an emoji at the cut => " + cut98.Length + " chars, half an emoji left " + char.IsHighSurrogate(cut98[cut98.Length - 2]) + "\n");
            // Issue 147: the renamed machines, Olympus heartbeats under either name, the heartbeat badge, the probe's
            // Docker and compute pool lines, closed tiles and which tiles a full card opens.
            foreach (Machine b in Machine.All()) sb.Append("name map: " + b.Name + " " + b.Code + ", seat " + b.Seat + ", was " + string.Join("/", b.Former) + ", ssh " + (b.Alias ?? "(this PC)") + ", icon " + b.Icon + "\n");
            sb.Append("canonical: kronos -> " + MachineConfig.Canonical("kronos") + ", OKEANOS -> " + MachineConfig.Canonical("OKEANOS") + ", Talos -> " + MachineConfig.Canonical("Talos") + ", Box -> " + MachineConfig.Canonical("Box") + "\n");
            {
                List<Machine> hm = TestFleet();
                // Olympus lists Atlas under its new name and an older row under the old one, Iris in lower case, Selene
                // under its old name only; Forge and Nyx are not listed.
                object hb = J.Parse("{\"machines\":[{\"name\":\"Atlas\",\"lastSeenAt\":\"2026-11-22T11:58:00Z\",\"latest\":{\"cpuPercent\":12}},"
                    + "{\"name\":\"Kronos\",\"lastSeenAt\":\"2026-11-21T08:00:00Z\",\"latest\":{\"cpuPercent\":99}},"
                    + "{\"name\":\"iris\",\"lastSeenAt\":\"2026-11-22T11:48:00Z\",\"latest\":{\"cpuPercent\":5}},"
                    + "{\"name\":\"Hyperion\",\"lastSeenAt\":\"2026-11-22T11:59:00Z\",\"latest\":{\"cpuPercent\":7}}]}");
                Collector.MergeHeartbeats(hm, hb);
                foreach (Machine m in hm)
                {
                    m.ProbeOk = true; m.GhExit = 0; m.ClaudeIn = true; Rules.Classify(m, now);
                    sb.Append("heartbeat " + m.Name + ": " + (m.LastSeen.HasValue ? ((int)(now - m.LastSeen.Value).TotalMinutes) + " min old, cpu " + m.Cpu : "none") + ", badge '" + m.HbBadge + "', problems " + m.Problems.Count + "\n");
                }
                Collector.MergeRunners(hm, new object[] { J.Parse("{\"name\":\"iris-docker-1\",\"status\":\"online\",\"busy\":true}"), J.Parse("{\"name\":\"okeanos-all-repos-docker-1\",\"status\":\"online\",\"busy\":false}"), J.Parse("{\"name\":\"hyperion-demo-docker-arm-1\",\"status\":\"offline\",\"busy\":false}") });
                sb.Append("runners: Iris " + hm[2].CiOnline + "/" + hm[2].CiTotal + " busy " + string.Join(",", hm[2].CiBusyNames.ToArray()) + ", Selene " + hm[3].CiOnline + "/" + hm[3].CiTotal + "\n");
            }
            List<string> badges = new List<string>();
            foreach (double? a in new double?[] { null, 4, 5, 9.7, 600, double.PositiveInfinity }) badges.Add((a.HasValue ? a.Value.ToString(CultureInfo.InvariantCulture) : "unknown") + " => '" + Rules.HbBadge(a) + "'");
            sb.Append("heartbeat badge: " + string.Join(" | ", badges.ToArray()) + "\n");
            {
                Machine px = new Machine(); px.Name = "probe";
                Collector.ParseExtras(px, "@@OS x\n@@DOCKER up\n@@DOCK runner-a\n@@DOCK \n@@DOCK db\n@@POOL {\"kind\":\"issue\",\"repo\":\"Example/demo-app\",\"issue\":147}\n@@POOL\n@@POOL {\"kind\":\"hours\",\"repo\":\"site\"}\n@@PACEJ {\"target\": 80.5}\n@@LIMJ {\"pct\":64,\"other\":1}\n");
                sb.Append("probe extras: docker " + px.ProbeDocker + ", containers " + string.Join(",", px.DockNames.ToArray()) + ", pool known " + px.PoolKnown + ", jobs " + string.Join(", ", px.PoolJobs.ToArray())
                    + ", pace " + px.PacePct + " target " + px.PaceTarget + ", cell " + string.Join(" / ", Painter.PaceCell(px)) + "\n");
                Machine py = new Machine(); py.Name = "none"; Collector.ParseExtras(py, "@@DOCKER none\n");
                sb.Append("probe extras without a pool: docker " + py.ProbeDocker + ", pool known " + py.PoolKnown + ", pool text " + Painter.PoolText(py) + ", pace cell " + (Painter.PaceCell(py) == null ? "none" : "shown") + "\n");
                sb.Append("worker.json current: " + Collector.PoolCurrent("{\"history\":[{\"repo\":\"old\"}],\"current\": {\n \"repo\": \"Example/api\", \"issue\": 9 }}") + " => " + Collector.PoolJob(Collector.PoolCurrent("{\"current\": {\"repo\": \"Example/api\", \"issue\": 9 }}")) + ", idle '" + Collector.PoolJob(Collector.PoolCurrent("{\"current\":null}")) + "'\n");
            }
            {
                Snapshot cs2 = Sample(); int n2 = cs2.Machines.Count;
                int[] caps2 = new int[n2]; for (int i = 0; i < n2; i++) caps2[i] = 99;
                dump("closed tiles, Atlas open (sample)", Painter.CardRows(cs2, caps2, false, new bool[n2], Painter.DefaultOpen(cs2, 0), false, 0, false, now, ""));
                foreach (int[] area in new int[][] { new int[] { 1536, 872 }, new int[] { 2560, 1352 } })
                {
                    float sz = Painter.CardZoom; int cw = Painter.CardWidth(area[0], area[0], sz), ch = Painter.CardHeight(area[1], area[1], sz);
                    bool[] op = Painter.OpenToFit(cs2, false, sz, cw, ch, -1, false, now, "", null);
                    bool?[] user = new bool?[n2]; user[0] = false; user[3] = true;
                    bool[] op2 = Painter.OpenToFit(cs2, false, sz, cw, ch, -1, false, now, "", user);
                    List<string> o1 = new List<string>(), o2 = new List<string>();
                    for (int i = 0; i < n2; i++) { if (op[i]) o1.Add(cs2.Machines[i].Code); if (op2[i]) o2.Add(cs2.Machines[i].Code); }
                    sb.Append("open on a " + area[0] + "x" + area[1] + " card: " + string.Join(" ", o1.ToArray()) + "; after closing AT and opening SE: " + string.Join(" ", o2.ToArray()) + "\n");
                }
            }
            // Issue 149: today's productivity score per machine (company dashboard): colours, parsing, a missing API ("–",
            // never 0), the pill's score row, the 6 parts and the DPAPI-saved read token.
            {
                List<string> lv = new List<string>();
                foreach (int? v in new int?[] { null, 0, 49, 50, 79, 80, 100 }) lv.Add((v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "none") + " => " + Scores.Text(v) + " " + Scores.Level(v));
                sb.Append("score colours: " + string.Join(" | ", lv.ToArray()) + "\n");
                Dictionary<string, DayScore> got = Scores.Parse(SampleScoresJson(now));
                foreach (string id in new string[] { "kronos", "okeanos", "hyperion" })
                {
                    DayScore d = got[id]; List<string> pl = new List<string>();
                    foreach (ScorePart p in d.Parts) pl.Add(p.Key + " " + (!p.Lost.HasValue ? "not measured" : p.Lost.Value == 0 ? "full points" : "\u2212" + p.Lost.Value + " pts"));
                    sb.Append("score parse " + id + ": " + Scores.Text(d.Value) + ", weakest " + (d.Weakest.Length > 0 ? d.Weakest : "none") + ", " + string.Join(", ", pl.ToArray()) + "\n");
                }
                Func<int, string, string> read = delegate(int st, string body)
                {
                    try { Dictionary<string, DayScore> r = Scores.Read(st, body); return "ok, " + r.Count + " keys"; }
                    catch (Exception e) { return "error: " + e.Message; }
                };
                sb.Append("score answers: 401 " + read(401, "") + " | 503 " + read(503, "") + " | 302 " + read(302, "") + " | HTML " + read(200, "<!DOCTYPE html><html>Sign in</html>")
                    + " | no machines " + read(200, "{\"day\":\"2026-11-22\"}") + " | empty list " + read(200, "{\"machines\":[]}") + " | cut off " + read(200, "{\"machines\":[{\"id\":\"kronos\",") + "\n");
                Func<List<Machine>, string> shown = delegate(List<Machine> l)
                {
                    List<string> o = new List<string>();
                    foreach (Machine m in l) o.Add(m.Code + " " + (m.Score == null ? "off" : Scores.Text(m.Score.Value) + (m.Score.Note.Length > 0 ? " (" + m.Score.Note + ")" : "")));
                    return string.Join(", ", o.ToArray());
                };
                List<Machine> sm = Machine.All();
                Scores.Apply(sm, false, got, now, "", now); sb.Append("scores off (no token): " + shown(sm) + "\n");
                Scores.Apply(sm, true, null, null, "the read token was refused (HTTP 401)", now); sb.Append("scores, API refused: " + shown(sm) + "\n");
                Scores.Apply(sm, true, got, now.AddMinutes(-20), "HTTP 503", now); sb.Append("scores, last read 20 min ago: " + shown(sm) + "\n");
                Scores.Apply(sm, true, got, now.AddMinutes(-14), "HTTP 503", now); sb.Append("scores, last read 14 min ago: " + shown(sm) + "\n");
                Dictionary<string, DayScore> zero = Scores.Parse("{\"machines\":[{\"id\":\"KRIOS\",\"score\":0,\"parts\":[]},{\"id\":\"Box\",\"score\":120}]}");
                Scores.Apply(sm, true, zero, now, "", now); sb.Append("scores, a real 0 and an unknown id: " + shown(sm) + ", NY colour " + Scores.Level(Named(sm, "Nyx").Score.Value) + "\n");
                // The pill is redrawn when only a score changes (its key carries the scores, not only the levels).
                {
                    List<Machine> k = Machine.All(); string k0 = Painter.PillKey(k);
                    Scores.Apply(k, true, got, now, "", now); string k1 = Painter.PillKey(k);
                    Scores.Apply(k, true, Scores.Parse(SampleScoresJson(now).Replace("\"score\":89", "\"score\":90")), now, "", now); string k2 = Painter.PillKey(k);
                    sb.Append("pill redraw key changes: scores arrive " + (k0 != k1) + ", 1 score changes " + (k1 != k2) + "\n");
                }
                // The pill grows to the strip's 40 DIP for the score row, keeps its width, and the compact pill stays dots only.
                Snapshot ps = Sample(); List<Machine> plain = Machine.All();
                foreach (Machine m in plain) { m.Level = "green"; }
                foreach (float sc in new float[] { 1f, 1.25f, 1.5f })
                    using (Bitmap a = Painter.Pill(ps.Machines, true, sc, false)) using (Bitmap b = Painter.Pill(plain, true, sc, false))
                    using (Bitmap c = Painter.Pill(ps.Machines, true, sc, false, true))
                        sb.Append("score pill at " + sc.ToString(CultureInfo.InvariantCulture) + ": height " + a.Height + " (without scores " + b.Height + ", compact " + c.Height + "), fits the strip " + (a.Height <= SolarityWidgets.Strip.HeightDip * sc + 0.5f)
                            + ", width same as without " + (a.Width == b.Width) + "\n");
                // Issue 162: how many lines a long text, a problem and the containers line wrap to.
                {
                    List<string> wl = new List<string>();
                    Row lr = new Row("sess", "AI pace · No comparable midnight and current daily quota readings or daily target", "not measured"); lr.Wrap = 3;
                    Row wr = new Row("warn", "Offline: ssh failed (kex_exchange_identification: read: Connection reset by peer)", "");
                    Row cr = new Row("text", "Containers: actions-runner-1, actions-runner-2, actions-runner-3, cache, db", ""); cr.Icon = "x"; cr.Wrap = 2;
                    Row one = new Row("sess", "Busy time · 612 / 720 minutes working", "−3 pts"); one.Wrap = 3;
                    Row nowrap = new Row("text", "Containers: actions-runner-1, actions-runner-2, actions-runner-3, cache, db", "");
                    foreach (float span in new float[] { 300f, 420f, 900f })
                        wl.Add(span.ToString(CultureInfo.InvariantCulture) + " px: pace " + Painter.WrapLines(lr, span, 1f) + ", problem " + Painter.WrapLines(wr, span, 1f)
                            + ", containers " + Painter.WrapLines(cr, span, 1f) + ", busy " + Painter.WrapLines(one, span, 1f) + ", no wrap " + Painter.WrapLines(nowrap, span, 1f));
                    sb.Append("wrapped lines: " + string.Join(" | ", wl.ToArray()) + "\n");
                    // Breaks fall only at spaces: a hyphenated container name ("redis-queue") stays whole on 1 line.
                    Row hc = new Row("text", "Containers: build-runner-1, build-runner-2, build-runner-3, buildkit-cache, postgres-dev, redis-queue", ""); hc.Icon = "x"; hc.Wrap = 2;
                    foreach (float span in new float[] { 420f, 560f, 690f })
                        sb.Append("containers at " + span.ToString(CultureInfo.InvariantCulture) + " px: " + Painter.WrapPreview(hc, span, 1f) + "\n");
                }
                // status.json carries the score (null = "–"), never the token.
                string spath = Path.Combine(Path.GetTempPath(), "mw-score-test-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    Collector.Save(ps, spath);
                    object sj = J.Parse(File.ReadAllText(spath)); List<string> st = new List<string>();
                    foreach (object o in J.Arr(J.Get(sj, "machines"))) { object v = J.Get(o, "scoreToday"); st.Add((J.Str(J.Get(o, "code")) ?? "") + " " + (v == null ? "null" : Convert.ToString(v, CultureInfo.InvariantCulture))); }
                    sb.Append("status.json scoreToday: " + string.Join(", ", st.ToArray()) + "\n");
                }
                finally { try { File.Delete(spath); } catch { } }
                // The read token: DPAPI round trip on a fake value, never stored in clear; a bad shape is refused; empty removes it.
                string fake = "fake-score-token-0123456789abcdef", tpath = Path.Combine(Path.GetTempPath(), "mw-score-token-" + Guid.NewGuid().ToString("N") + ".dat");
                try
                {
                    byte[] enc = Scores.Protect(fake);
                    bool clear = Encoding.UTF8.GetString(enc).Contains(fake) || Encoding.Unicode.GetString(enc).Contains(fake);
                    int saved = Scores.SaveToken("  " + fake + "\r\n", tpath);
                    bool fileClear = File.ReadAllText(tpath, Encoding.UTF8).Contains(fake);
                    string back = Scores.LoadToken(tpath);
                    int bad = Scores.SaveToken("two words", tpath);
                    string kept = Scores.LoadToken(tpath);
                    int off = Scores.SaveToken("", tpath);
                    bool left = File.Exists(tpath);
                    File.WriteAllBytes(tpath, new byte[] { 1, 2, 3 });
                    string broken = Scores.LoadToken(tpath);
                    sb.Append("score token: round trip " + (Scores.Unprotect(enc) == fake) + ", clear in the blob " + clear + ", saved " + saved + ", clear in the file " + fileClear + ", loads back " + (back == fake)
                        + ", bad shape refused " + bad + " (kept " + (kept == fake) + "), empty removes " + off + " (file left " + left + "), damaged file reads as none " + (broken.Length == 0) + "\n");
                }
                finally { try { File.Delete(tpath); } catch { } }
            }
            SevenTests(sb);
            RowTests(sb);
            FactTests(sb); SignTests(sb, 0);
            NoNetworkTests(sb, now);
            // The footer's clock time depends on this PC's time zone.
            File.WriteAllText(outPath, Regex.Replace(sb.ToString(), "\\b\\d\\d:\\d\\d\\b", "hh:mm"), new UTF8Encoding(false));
            return 0;
        }

        // Issue 424: when every remote check fails in the same round with a network error, this PC has no network: no
        // history row for a remote machine, no offline alert clock started, and the card says so. When 1 remote machine
        // fails while another answers, the failed one is still recorded as offline and still starts its alert clock.
        static void NoNetworkTests(StringBuilder sb, DateTimeOffset now)
        {
            sb.Append("## this PC has no network\n");
            long t0 = now.ToUnixTimeSeconds();
            // Case 1: every remote machine fails with a network error.
            List<Machine> lost = TestFleet();
            lost[0].ProbeOk = true;
            string[] netErrs = {
                "ssh: connect to host forge port 22: Connection timed out",
                "ssh: connect to host iris port 22: Network is unreachable",
                "ssh: Could not resolve hostname selene: No such host is known.",
                "no answer in 10 s"
            };
            for (int i = 1; i < lost.Count; i++) { lost[i].ProbeOk = false; lost[i].ProbeError = netErrs[i - 1]; }
            foreach (Machine m in lost) Rules.Classify(m, now);
            UptimeHistory h1 = new UptimeHistory();
            h1.Add(lost, t0);
            int remoteRows1 = 0;
            foreach (Machine m in lost) if (m.Kind != "local" && h1.Rows.ContainsKey(m.Name)) remoteRows1 += h1.Rows[m.Name].Count;
            OfflineAlerts a1 = new OfflineAlerts(); int sent1 = 0;
            Func<string, string, bool> send1 = delegate(string x, string y) { sent1++; return true; };
            a1.Round(lost, new Settings(), t0, send1);
            a1.Round(lost, new Settings(), t0 + 11 * 60, send1);
            Snapshot s1 = new Snapshot { Machines = lost, At = now, OlympusOk = false, OlympusError = "NameResolutionFailure" };
            string[] v1 = Painter.Verdict(s1);
            List<string> al1 = Painter.CardRows(s1, 0, false, -1, false, now).FindAll(delegate(Row r) { return r.Kind == "alert"; }).ConvertAll(delegate(Row r) { return r.Left; });
            sb.Append("no network, all remotes failed: remote history rows " + remoteRows1 + ", offline clocks " + a1.OfflineSince.Count + ", alerts sent " + sent1 + "\n");
            sb.Append("no network, card: verdict " + v1[0] + " (" + v1[1] + "), alert " + (al1.Count == 0 ? "none" : string.Join(" | ", al1.ToArray())) + "\n");
            sb.Append("no network, extended view title: " + DetailsForm.Caption(s1, false, now) + "\n");

            // Case 2: 1 remote machine fails with a network error while another remote answers.
            List<Machine> one = TestFleet();
            for (int i = 0; i < one.Count; i++) one[i].ProbeOk = true;
            one[1].ProbeOk = false; one[1].ProbeError = "ssh: connect to host forge port 22: Connection timed out";
            foreach (Machine m in one) Rules.Classify(m, now);
            UptimeHistory h2 = new UptimeHistory();
            h2.Add(one, t0);
            int forgeRows = h2.Rows.ContainsKey("Forge") ? h2.Rows["Forge"].Count : 0;
            long forgeLevel = forgeRows > 0 ? h2.Rows["Forge"][0][1] : -1;
            OfflineAlerts a2 = new OfflineAlerts(); int sent2 = 0;
            Func<string, string, bool> send2 = delegate(string x, string y) { sent2++; return true; };
            a2.Round(one, new Settings(), t0, send2);
            a2.Round(one, new Settings(), t0 + 10 * 60, send2);
            Snapshot s2 = new Snapshot { Machines = one, At = now, OlympusOk = true };
            string[] v2 = Painter.Verdict(s2);
            List<string> al2 = Painter.CardRows(s2, 0, false, -1, false, now).FindAll(delegate(Row r) { return r.Kind == "alert"; }).ConvertAll(delegate(Row r) { return r.Left; });
            sb.Append("1 remote failed, others answer: Forge history " + forgeRows + " (level " + forgeLevel + "), offline clock " + (a2.Since("Forge") == t0) + ", alerts sent " + sent2
                + ", verdict " + v2[0] + " (" + v2[1] + "), alert " + (al2.Count == 0 ? "none" : string.Join(" | ", al2.ToArray())) + "\n");

            // Case 3: every remote machine fails with a non-network error (Connection refused -> network is up).
            List<Machine> refd = TestFleet();
            refd[0].ProbeOk = true;
            for (int i = 1; i < refd.Count; i++) { refd[i].ProbeOk = false; refd[i].ProbeError = "ssh: connect to host box port 22: Connection refused"; }
            foreach (Machine m in refd) Rules.Classify(m, now);
            UptimeHistory h3 = new UptimeHistory();
            h3.Add(refd, t0);
            int remoteRows3 = 0;
            foreach (Machine m in refd) if (m.Kind != "local" && h3.Rows.ContainsKey(m.Name)) remoteRows3 += h3.Rows[m.Name].Count;
            OfflineAlerts a3 = new OfflineAlerts();
            a3.Observe(refd, t0);
            Snapshot s3 = new Snapshot { Machines = refd, At = now, OlympusOk = true };
            string[] v3 = Painter.Verdict(s3);
            sb.Append("all remotes refused: remote history rows " + remoteRows3 + ", offline clocks " + a3.OfflineSince.Count + ", verdict " + v3[0] + " (" + v3[1] + ")\n");
        }

        // The plan feed: read or refused, too old, matched to the machines, what a missing field says, and the 3 cases of
        // the owner's rule (the feed decides them; the widget shows its state and note as they are).
        static void FeedTests(StringBuilder sb, DateTimeOffset now)
        {
            Func<string, List<Machine>, string> shown = delegate(string text, List<Machine> l)
            {
                PlanFeed.Apply(l, PlanFeed.Parse(text), now); List<string> o = new List<string>();
                foreach (Machine m in l) { m.ProbeOk = true; Rules.Classify(m, now); o.Add(m.Code + " " + m.JobsText + " (" + Rules.Word(m) + ")"); }
                return string.Join(", ", o.ToArray());
            };
            sb.Append("feed, 4 machines: " + shown(SampleFeedJson(now), Machine.All()) + "\nfeed, 5 machines: " + shown(SampleFeedJson(now), TestFleet()) + "\n");
            sb.Append("feed with a byte order mark and other keys: " + shown("\uFEFF" + SampleFeedJson(now).Replace("\"schema\":1", "\"schema\":1,\"more\":{\"x\":[1]}"), Machine.All()) + "\n");
            foreach (string bad in new string[] { null, "", "not json", "[]", "{\"schema\":1,\"machines\":[", "{\"schema\":2,\"machines\":[]}", "{\"machines\":[]}" })
                sb.Append("feed refused, " + (bad ?? "no file") + ": " + shown(bad, Machine.All()) + "\n");
            sb.Append("feed without a machine: " + shown("{\"schema\":1,\"generatedAt\":\"2026-11-22T12:00:00Z\",\"machines\":[{\"id\":\"atlas\",\"jobs\":[]}, 5, {}]}", Machine.All()) + "\n");
            foreach (double age in new double[] { 15, 15.9, 16, 90, -30 }) sb.Append("feed " + age.ToString(CultureInfo.InvariantCulture) + " min old: " + shown(SampleFeedJson(now.AddMinutes(-age)), Machine.All().GetRange(0, 1)) + "\n");
            sb.Append("feed without its time: " + shown("{\"schema\":1,\"machines\":[{\"id\":\"atlas\",\"jobs\":[{\"state\":\"running\"}]}]}", Machine.All().GetRange(0, 1)) + "\n");
            // A feed machine is the one with that id, name, host or ssh alias, without case; nothing else matches.
            MachineConfig ids = MachineConfig.FromText("{\"machines\":[{\"name\":\"One\",\"id\":\"Machine-A\",\"ssh\":\"a1\"},{\"name\":\"Machine-B\",\"ssh\":\"b1\"},{\"name\":\"Three\",\"host\":\"machine-c\",\"ssh\":\"c1\"},{\"name\":\"Four\",\"ssh\":\"me@machine-d\"},{\"name\":\"Machine-E2\",\"ssh\":\"e1\"}]}", null);
            string entry = "{\"id\":\"MACHINE-x\",\"jobs\":[{\"state\":\"running\"}]}";
            sb.Append("feed ids: " + ids.Error + shown("{\"schema\":1,\"generatedAt\":\"2026-11-22T12:00:00Z\",\"machines\":[" + string.Join(",", Array.ConvertAll(new string[] { "a", "b", "c", "d", "e" }, c => entry.Replace("x", c))) + "]}", ids.Fresh()) + "\n");
            // The 3 rule cases, a job with only a title, and one with a state the widget does not know.
            PlanFeed rule = PlanFeed.Parse("{\"schema\":1,\"generatedAt\":\"2026-11-22T12:00:00Z\",\"machines\":[{\"id\":\"atlas\",\"jobs\":["
                + "{\"title\":\"On time\",\"state\":\"succeeded\",\"eta\":\"2026-11-22T14:05:00-06:00\",\"end\":\"2026-11-22T14:02:00-06:00\",\"checksPassed\":5,\"checksTotal\":5},"
                + "{\"title\":\"After its ETA\",\"state\":\"failed\",\"eta\":\"2026-11-22T14:00:00-06:00\",\"end\":\"2026-11-22T14:20:00-06:00\",\"checksPassed\":5,\"checksTotal\":5,\"note\":\"passed late 14:20\"},"
                + "{\"title\":\"Past its ETA\",\"state\":\"failed\",\"eta\":\"2026-11-22T05:30:00-06:00\",\"end\":null,\"checksPassed\":2,\"checksTotal\":5,\"note\":\"late, still running\"},"
                + "{\"title\":\"Only a title\"},{\"title\":\"Another state\",\"state\":\"paused\"}]}]}");
            foreach (FeedJob j in rule.Machines[0].Jobs)
                sb.Append("job " + j.Title + ": " + PlanFeed.Known(j.State) + (j.Note.Length > 0 ? ", " + j.Note : "") + ", ETA " + FeedJob.Clock(j.Eta) + ", end " + FeedJob.Clock(j.End) + ", " + j.Checks + ", " + j.Who + ", runs now " + j.RunsNow + "\n");
            // config.json's planFeed: on this PC, on a machine, refused.
            foreach (string pf in new string[] { "{\"path\":\"C:/demo/plan-feed.json\"}", "{\"machine\":\"box\",\"path\":\"~/plan-feed.json\"}", "{\"machine\":\"Here\",\"path\":\"~/plan-feed.json\"}",
                "\"plan-feed.json\"", "{}", "{\"machine\":\"gone\",\"path\":\"x\"}" })
            {
                MachineConfig c = MachineConfig.FromText("{\"machines\":[{\"name\":\"Here\",\"kind\":\"local\"},{\"name\":\"Box\",\"ssh\":\"box\"}],\"planFeed\":" + pf + "}", null);
                sb.Append("config planFeed " + pf + ": " + (c.Error.Length > 0 ? c.Error : "path " + c.PlanPath + ", read on " + (c.PlanMachine.Length > 0 ? c.PlanMachine : "this PC")) + "\n");
            }
        }

        // The extended view: where its cards sit at the 2 screen sizes, every text on them, and what they say without a feed,
        // with an old one and with parts of one missing.
        static void ViewTests(StringBuilder sb, DateTimeOffset now)
        {
            foreach (int[] z in new int[][] { new int[] { 2560, 1387, 100 }, new int[] { 1920, 1080, 125 }, new int[] { 1920, 1080, 100 } })
                foreach (Snapshot s in new Snapshot[] { Sample(), Sample5() })
                {
                    DayView v = Cards(s, z[2] / 100f, z[0], z[1]); int gut = (int)Math.Round(DayView.Gutter * z[2] / 100f), n = v.Rects.Length, same = 0;
                    while (same < n && v.Rects[same].Size == v.Rects[0].Size) same++;
                    Rectangle last = v.Rects[n - 1]; int gapX = v.Rects[1].X - v.Rects[0].Right, gapY = v.Rects[2].Y - v.Rects[0].Bottom;
                    sb.Append("view of " + n + " machines at " + z[0] + "x" + z[1] + ", " + z[2] + "%: " + string.Join(" | ", Array.ConvertAll(v.Rects, r => r.X + "," + r.Y + " " + r.Width + "x" + r.Height)) + "\n  the first " + same + " equal"
                        + (same < n ? ", the last " + (last.X == gut && last.Right == z[0] - gut ? "spans its row" : "does not span its row") : "") + ", bands " + v.Rects[0].X + " " + v.Rects[0].Y + " " + (z[0] - last.Right) + " " + (z[1] - last.Bottom) + ", gaps " + gapX + " " + gapY
                        + " px (gutter " + gut + "), " + (v.Content == new Size(z[0], z[1]) ? "no scroll bar" : "scrolls to " + v.Content.Height) + ", smallest text " + v.Smallest.ToString("0.#", CultureInfo.InvariantCulture) + " px, texts cut: "
                        + (v.Cuts.Count == 0 ? "none" : string.Join(" | ", v.Cuts.ToArray())) + ", jobs behind +N more: " + string.Join(" ", v.Hidden.ConvertAll(h => h.ToString(CultureInfo.InvariantCulture)).ToArray()) + "\n");
                }
            Snapshot five = Sample5(); DayView w = Cards(five, 1f, 2560, 1387);
            for (int i = 0; i < five.Machines.Count; i++)
            {
                Machine m = five.Machines[i]; List<FeedJob> jobs = DayView.Today(m, now);
                Func<string, int> rows = st => jobs.FindAll(j => j.State == st).Count;
                sb.Append("card " + m.Name + ": " + string.Join(" | ", w.Said[i].FindAll(t => t != " · ").ToArray()) + "\n  rows: " + rows("succeeded") + " succeeded, " + rows("failed") + " failed, " + rows("running") + " running, " + rows("waiting") + " waiting\n");
            }
            DayView small = Cards(five, 1.25f, 1920, 1080);
            foreach (List<string> l in small.Said) sb.Append("low card: " + string.Join(" | ", l.GetRange(0, l.FindIndex(t => t.StartsWith("AI accounts", StringComparison.Ordinal)) + 1).ToArray()) + "\n");
            // A busy fleet: the rows behind "+N more", then Atlas's whole plan.
            Snapshot heavy = HeavySample();
            foreach (string open in new string[] { "", "Atlas" })
            {
                DayView v = Cards(heavy, 1.25f, 1920, 1080, open);
                sb.Append("busy view" + (open.Length > 0 ? ", " + open + " opened" : "") + ": cards " + v.Rects[0].Width + "x" + v.Rects[0].Height + (Array.TrueForAll(v.Rects, r => r.Size == v.Rects[0].Size) ? ", all equal" : ", not equal") + ", " + (v.Content.Height > 1080 ? "scrolls" : "no scroll bar")
                    + ", hidden " + string.Join(" ", v.Hidden.ConvertAll(h => h.ToString(CultureInfo.InvariantCulture)).ToArray()) + ", rows to click " + v.Toggles.Count + ": " + string.Join(" | ", v.Said[0].FindAll(t => t.StartsWith("+", StringComparison.Ordinal) || t == "Show fewer").ToArray()) + "\n");
            }
            // No feed, a broken one, 1 without the machine, an old one, 1 with parts missing.
            foreach (string[] c in new string[][] { new string[] { "no feed", null }, new string[] { "broken feed", "{\"schema\":1," }, new string[] { "not in the feed", "{\"schema\":1,\"generatedAt\":\"2026-11-22T12:00:00Z\",\"machines\":[]}" },
                new string[] { "42 min old", SampleFeedJson(now.AddMinutes(-42)) }, new string[] { "parts missing", "{\"schema\":1,\"generatedAt\":\"2026-11-22T12:00:00Z\",\"machines\":[{\"id\":\"atlas\",\"accounts\":[{\"name\":\"Account A\"},{\"name\":\"Account B\",\"ready\":true}],\"jobs\":[{\"title\":\"Only a title\"}],\"day\":{\"failed\":1},\"last24h\":{\"failed\":2}}]}" } })
            {
                Snapshot s = Sample(); s.Machines.RemoveRange(1, 3); PlanFeed.Apply(s.Machines, PlanFeed.Parse(c[1]), now); Rules.Classify(s.Machines[0], now);
                List<string> said = Cards(s, 1f, 1400, 700).Said[0].FindAll(t => t != " · "); int from = Math.Max(0, said.FindIndex(t => t.StartsWith("AI accounts", StringComparison.Ordinal)));
                sb.Append("card, " + c[0] + ": " + s.Machines[0].State + " | " + string.Join(" | ", said.GetRange(from, said.Count - from).ToArray()) + "\n");
            }
            FeedMachine two = PlanFeed.Parse("{\"schema\":1,\"machines\":[{\"id\":\"a\",\"jobs\":[{\"account\":\"B\",\"state\":\"running\"},{\"account\":\"b\",\"state\":\"failed\",\"note\":\"late, still running\"},{\"account\":\"C\",\"state\":\"failed\",\"note\":\"late, still running\"}]}]}").Machines[0];
            Machine tm = new Machine(); tm.Day = two;
            sb.Append("chips: " + string.Join(" | ", Array.ConvertAll(new string[] { "A", "B", "C" }, a => DayView.AccountText(tm, new FeedAccount { Name = a, Ready = true, Active = true })))
                + " | " + DayView.AccountText(tm, new FeedAccount { Name = "D", Ready = false, Active = false }) + " | " + DayView.AccountText(tm, new FeedAccount { Name = "E" }) + "\n");
            sb.Append("5-hour reset: " + string.Join(", ", Array.ConvertAll(new string[] { "Nov 22, 4:20pm", "Nov 22, 5am", "Nov 22, 12:05am", "Nov 22, 4:20pm (Europe/Rome)", "" }, t => "\"" + DayView.ResetClock(t).Replace(":", ".") + "\"")) + "\n");
            foreach (int?[] c in new int?[][] { new int?[] { 0, 0 }, new int?[] { 7, 2 }, new int?[] { 1, 0 }, new int?[] { 0, 3 }, new int?[] { 299, 1 }, new int?[] { 1, 299 }, new int?[] { null, 2 }, new int?[] { 2, null } })
            {
                FeedMachine d = new FeedMachine(); d.DaySucceeded = c[0]; d.DayFailed = c[1]; string[] l = DayView.LastDay(d);
                sb.Append("last 24 h, " + (c[0].HasValue ? c[0].ToString() : "?") + " and " + (c[1].HasValue ? c[1].ToString() : "?") + ": " + l[0] + (l[1].Length > 0 ? " · " + l[1] : "") + "\n");
            }
        }

        // Issue 233: the 6 texts that say how a score was made. Closed, they cost a card nothing but the words that open them;
        // opened, they hide no job; an answer without them, or with a wrong one, draws the view as it was before them.
        static void DetailTests(StringBuilder sb, DateTimeOffset now)
        {
            const string words = "Show how the score was made";
            string[] keys = Array.ConvertAll(Scores.DetailLabels, l => l.ToLowerInvariant());
            Func<string[], Dictionary<string, object>> texts = delegate(string[] v)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                for (int i = 0; i < keys.Length; i++) d[keys[i]] = v[i];
                return d;
            };
            // The sample fleet with this detail on every score; null = an older dashboard's answer.
            Func<Snapshot, object, Snapshot> fleet = delegate(Snapshot s, object detail)
            {
                object j = J.Parse(SampleScoresJson(now));
                foreach (object o in J.Arr(J.Get(j, "machines")))
                {
                    Dictionary<string, object> m = (Dictionary<string, object>)o; m.Remove("detail");
                    if (detail != null) m["detail"] = detail;
                }
                Scores.Apply(s.Machines, true, Scores.Parse(J.Write(j)), now.AddMinutes(-3), "", now);
                return s;
            };
            Func<DayView, string> whole = v => string.Join("\n", v.Said.ConvertAll(l => string.Join("|", l.ToArray())).ToArray()) + "\n" + string.Join(" ", Array.ConvertAll(v.Rects, r => r.ToString()))
                + v.Content + v.Zoom + " " + string.Join(" ", v.Hidden.ConvertAll(h => h.ToString()).ToArray()) + string.Join("|", v.Cuts.ToArray()) + string.Join(" ", v.Toggles.ConvertAll(t => t.ToString()).ToArray());
            Func<DayView, string> hidden = v => string.Join(" ", v.Hidden.ConvertAll(h => h.ToString(CultureInfo.InvariantCulture)).ToArray());
            // Each of the 6 labels is followed by its own text, whole; what follows the last is the day plan.
            Func<List<string>, string[], bool> says = delegate(List<string> l, string[] v)
            {
                for (int k = 0; k < 6; k++)
                {
                    int from = l.IndexOf(Scores.DetailLabels[k]) + 1, to = k < 5 ? l.IndexOf(Scores.DetailLabels[k + 1]) : l.FindLastIndex(t => t == "Day plan" || t == "Day plan:");
                    if (from < 1 || to <= from || string.Join("", l.GetRange(from, to - from).ToArray()).Replace(" ", "") != v[k].Replace(" ", "")) return false;
                }
                return true;
            };

            string[] six = { "37 of 100", "a method", "a sample", "a period", "a confidence", "https://dashboard.example.com/scores" };
            foreach (int[] z in new int[][] { new int[] { 2560, 1387, 100 }, new int[] { 1920, 1080, 125 } })
                foreach (bool five in new bool[] { false, true })
                {
                    Func<object, Snapshot> of = detail => fleet(five ? Sample5() : Sample(), detail); float sc = z[2] / 100f;
                    DayView before = Cards(of(null), sc, z[0], z[1]), closed = Cards(of(texts(six)), sc, z[0], z[1]), open = Cards(of(texts(six)), sc, z[0], z[1], "", "Atlas"); int links = 0;
                    foreach (List<string> l in closed.Said) links += l.RemoveAll(t => t == words);
                    bool kept = true; for (int i = 0; i < before.Hidden.Count; i++) kept &= open.Hidden[i] <= before.Hidden[i];
                    sb.Append("score detail, " + before.Rects.Length + " machines at " + z[0] + "x" + z[1] + ", " + z[2] + "%: closed, \"" + words + "\" on " + links + " cards and else the same view as without the texts " + (whole(closed) == whole(before))
                        + "; Atlas opened, its 6 texts " + says(open.Said[0], six) + ", on another card " + open.Said.GetRange(1, open.Said.Count - 1).Exists(l => l.Contains("Value")) + ", jobs behind +N more " + hidden(before) + " then " + hidden(open)
                        + (kept ? ", none lost" : ", JOBS LOST") + ", " + (open.Content.Height > z[1] ? "scrolls" : "no scroll bar") + "\n");
                }

            string old = whole(Cards(fleet(Sample(), null), 1.25f, 1920, 1080));
            List<string> bad = new List<string>();
            Action<string, object> check = (what, detail) => bad.Add(what + " " + (whole(Cards(fleet(Sample(), detail), 1.25f, 1920, 1080, "", "*")) == old ? "as without" : "shown"));
            foreach (string k in keys) { Dictionary<string, object> d = texts(six); d.Remove(k); check("no " + k, d); }
            Dictionary<string, object> odd = texts(six); odd["value"] = 37; check("a number", odd);
            odd = texts(six); odd["proof"] = null; check("a null", odd);
            odd = texts(six); odd["sample"] = " "; check("a blank text", odd);
            odd = texts(six); odd["method"] = new string('m', 401); check("401 characters", odd);
            check("a text", "37 of 100"); check("a list", six);
            odd = texts(six); odd["method"] = new string('m', 400); check("400 characters", odd);
            odd = texts(six); odd["other"] = 1; check("a 7th field", odd);
            sb.Append("score detail refused or shown: " + string.Join(", ", bad.ToArray()) + "\n");

            // The longest texts, 1 of them without a space, on every card, also in a narrow window: whole, and no job lost.
            string longest = ""; while (longest.Length < 400) longest += "word" + longest.Length + " "; longest = Text.Head(longest, 399) + ".";
            string[] full = { longest, new string('W', 400), longest, longest, longest, longest };
            foreach (int[] z in new int[][] { new int[] { 1920, 1080, 125 }, new int[] { 2560, 1387, 100 }, new int[] { 700, 700, 100 } })
                foreach (bool five in new bool[] { false, true })
                {
                    DayView before = Cards(fleet(five ? Sample5() : Sample(), null), z[2] / 100f, z[0], z[1]), v = Cards(fleet(five ? Sample5() : Sample(), texts(full)), z[2] / 100f, z[0], z[1], "", "*"); bool kept = true;
                    for (int i = 0; i < before.Hidden.Count; i++) kept &= v.Hidden[i] <= before.Hidden[i];
                    sb.Append("score detail, 6 texts of 400 characters, " + v.Rects.Length + " machines at " + z[0] + "x" + z[1] + ", " + z[2] + "%: whole " + v.Said.GetRange(0, 3).TrueForAll(l => says(l, full)) + ", texts cut " + v.Cuts.Count
                        + ", every plan row inside its card " + v.Toggles.TrueForAll(t => v.Rects[t.Value].Contains(t.Key)) + ", no job lost " + kept + "\n");
                }
        }

        // 7 machines, a PC without a heartbeat and a tablet among them (issue 237): they fit the pill, the card and the extended
        // view at 100% and 150% with whole names, and every reading that is missing says so.
        static void SevenTests(StringBuilder sb)
        {
            sb.Append("## 7 machines\n");
            Func<bool, string> yes = b => b ? "yes" : "NO"; Snapshot[] both = { Sample7(true), Sample7(false) }; Snapshot lost = Lost7();
            foreach (float sc in new float[] { 1f, 1.5f })
            {
                Painter.PillLayout p = Painter.LayOut(both[0].Machines, sc);
                sb.Append("pill at " + sc.ToString(CultureInfo.InvariantCulture) + ": at most " + (sc == 1f ? 280 : 420) + " px wide " + yes(p.W <= (sc == 1f ? 280 : 420)) + ", " + p.Ends.Length + " cells, codes " + string.Join(" ", both[0].Machines.ConvertAll(m => m.Code).ToArray()) + "\n");
            }
            Func<List<Row>, bool> shown = rows => { int n = 0; bool read = false; foreach (Row r in rows) { if (r.Kind == "tstart") read = false; else if (r.Kind == "tend" && read) n++; else if (r.M != null || r.Parts != null) read |= Regex.IsMatch(r.Left, "RAM (\\d|no reading)|: no reading|· no reading"); } return n == 7; };
            // { screen, work area height and window height in DIP, scale }; 1280x720 at 150% is a 1920x1080 px screen; the last stands upright.
            foreach (int[] z in new int[][] { new int[] { 1536, 960, 872, 912, 100 }, new int[] { 1536, 960, 872, 912, 125 }, new int[] { 1536, 960, 872, 912, 150 }, new int[] { 2560, 1440, 1352, 1387, 100 }, new int[] { 2560, 1440, 1352, 1387, 150 }, new int[] { 1920, 1080, 992, 1027, 100 }, new int[] { 1280, 720, 632, 672, 150 }, new int[] { 1000, 1440, 1352, 1387, 100 } })
                foreach (Snapshot s in new Snapshot[] { both[0], both[1], lost })
                {
                    float sc = z[4] / 100f; Func<int, int> px = dip => (int)Math.Round(dip * sc);
                    int w = Painter.CardWidth(px(z[0]), px(z[0]), sc), h = Painter.CardHeight(px(z[1]), px(z[2]), sc); float k = sc * Painter.CardZoom;
                    sb.Append(px(z[0]) + "x" + px(z[1]) + " px at " + z[4] + "%, " + (s == both[0] ? "all read" : s == lost ? "6 offline" : "2 not read"));
                    foreach (bool closed in new bool[] { true, false })
                    {
                        Rectangle btn; Painter.CardFit fit; bool[] open = closed ? new bool[7] : Painter.OpenToFit(s, false, k, w, h, -1, false, s.At, "", null);
                        using (Bitmap b = Painter.Card(s, false, true, k, w, h, -1, false, s.At, "", open, out btn, out fit)) { }
                        sb.Append((closed ? ": all closed" : "; as it opens") + ", fits " + yes(fit.Height <= h) + ", tiles inside " + yes(fit.TileRects.Length == 7 && Array.TrueForAll(fit.TileRects, r => r.Width > 0 && new Rectangle(0, 0, w, h).Contains(r)))
                            + ", names and readings whole " + yes(fit.Cuts.Count == 0) + (fit.Cuts.Count > 0 ? " (" + string.Join(" | ", fit.Cuts.ToArray()) + ")" : "") + ", readings on every tile " + yes(shown(fit.Rows)) + ", jobs cut " + fit.Cut);
                    }
                    // So narrow, the extended view's low cards show as many gauges as fit (DESIGN.md); there a reason is 1 line, cut.
                    if (z[0] < 1200 || s == lost) { sb.Append("\n"); continue; }
                    DayView v = Cards(s, sc, px(z[0]), px(z[3])); bool names = true, gauges = true; int once = 0;
                    for (int i = 0; i < 7; i++)
                    {
                        Machine m = s.Machines[i]; List<string> said = v.Said[i]; names &= said[0] == m.Name && !v.Cuts.Contains(m.Name);
                        if (said.Exists(t => t.EndsWith(", RAM and disk", StringComparison.Ordinal))) { once++; continue; }
                        foreach (Painter.Meter t in Painter.Meters(m)) { int at = said.IndexOf(t.Label); gauges &= at > 0 && said[at + 1] == t.Value.Replace(" %", "%"); }
                    }
                    sb.Append("; extended view, names whole " + yes(names) + ", every gauge there " + yes(gauges) + (once > 0 ? " (" + once + " cards say no reading once)" : "") + ", texts cut " + v.Cuts.Count + (v.Cuts.Count > 0 ? " (" + string.Join(" | ", v.Cuts.ToArray()) + ")" : "") + "\n");
                }
            foreach (Snapshot s in both)
            {
                string[][] text = new string[3][];
                for (int k = 0; k < 2; k++)
                {
                    List<string> l = new List<string>(); bool[] open = s.Machines.ConvertAll(m => k == 1).ToArray();
                    foreach (Row r in Painter.CardRows(s, Array.ConvertAll(open, o => 99), false, null, open, open, false, -1, false, s.At, ""))
                        if (r.Kind == "tstart") l.Add(""); else if (r.Kind == "alert") break; else if (r.Kind != "tend" && l.Count > 0) l[l.Count - 1] += (l[l.Count - 1].Length > 0 ? " | " : "") + r.Left + (r.Right.Length > 0 ? " > " + r.Right : "");
                    text[k] = l.ToArray();
                }
                text[2] = Cards(s, 1f, 2560, 1387).Said.ConvertAll(l => string.Join(" | ", l.ToArray())).ToArray();
                for (int i = 0; i < 7; i++) for (int k = 0; k < 3; k++) sb.Append((s == both[0] ? "all read, " : "2 not read, ") + s.Machines[i].Name + (k == 0 ? " closed: " : k == 1 ? " open: " : " extended: ") + text[k][i] + "\n");
                if (s == both[0]) continue;
                foreach (int i in new int[] { 5, 6 })
                {
                    string first = i == 5 ? "CPU" : "Battery"; Func<string, string, bool> none = (t, sep) => t.Contains(first + sep + "no reading") && t.Contains("RAM" + sep + "no reading") && t.Contains("Disk" + sep + "no reading");
                    sb.Append("not read, " + s.Machines[i].Name + ": closed tile says no reading " + yes(text[0][i].Contains("no reading")) + ", open tile for each value " + yes(none(text[1][i], " ")) + ", extended card for each value " + yes(none(text[2][i], " | "))
                        + ", a value that starts with 0 " + (Array.Exists(text, t => Regex.IsMatch(t[i], "(CPU|RAM|Disks?|battery|up)[ |]+0", RegexOptions.IgnoreCase)) ? "YES" : "none") + "\n");
                }
            }
            foreach (Snapshot s in both) foreach (int i in new int[] { 5, 6 }) sb.Append("list row, " + (s == both[0] ? "all read" : "2 not read") + ": " + MachineFilter.OsFamily(s.Machines[i]) + " | " + string.Join(" | ", MachineFilter.Cells(s.Machines[i], s.At)) + "\n");
            sb.Append("filter os android: " + string.Join(" ", MachineFilter.Apply(both[0].Machines, "", "", "android", "").ConvertAll(m => m.Name).ToArray()) + ", saved and read back " + Settings.Parse(new string[] { "view.os=android" }).ViewOs
                + "; cpu order " + string.Join(" ", MachineFilter.Apply(both[0].Machines, "", "", "", "cpu").ConvertAll(m => m.Code).ToArray()) + "\n");
            Machine tab = both[0].Machines[6]; List<string> lev = new List<string>();
            foreach (double? c in new double?[] { 95, 30, 29, 0, null }) { tab.Battery = c; Painter.Meter t = Painter.Meters(tab)[0]; lev.Add(t.Value + " " + (t.Level.Length > 0 ? t.Level : "plain")); }
            sb.Append("battery gauge: " + string.Join(", ", lev.ToArray()) + "\n");
            List<string> line = new List<string> { "seen 2 min ago", "Offline: a reason that is too long", "CPU 23%", "Disk 30%" };
            foreach (int n in new int[] { 72, 60, 40, 10 }) sb.Append("offline line in " + n + " characters: " + Painter.FitParts(line, 4, t => t.Length <= n, 1) + "\n");
            Snapshot busy = HeavySample();   // Atlas has 3 disks
            sb.Append("3 disks, closed tile: " + Painter.CardRows(busy, new int[] { 99, 99, 99, 99 }, false, null, new bool[4], false, -1, false, busy.At, "")[3].Left + "\n");
        }

        // Every machine's row shows its score (issue 332): each state with and without a heartbeat badge, at 4 text scales, on the
        // card, in the extended view and in the pill; what gives way for it stands in its row's tooltip.
        static void RowTests(StringBuilder sb)
        {
            sb.Append("## every row shows its score\n");
            // { screen in pixels, text scale, long names, grouped from the register, problem lines per machine }; the last card
            // takes 3 columns on a small screen.
            foreach (int[] z in new int[][] { new int[] { 1920, 1080, 100, 0, 0, 0 }, new int[] { 1920, 1080, 125, 1, 1, 0 }, new int[] { 1920, 1080, 150, 1, 0, 0 }, new int[] { 1920, 1080, 200, 0, 1, 0 }, new int[] { 1920, 1080, 200, 1, 0, 0 },
                new int[] { 2560, 1440, 100, 1, 1, 0 }, new int[] { 2560, 1440, 125, 0, 1, 0 }, new int[] { 2560, 1440, 150, 1, 0, 0 }, new int[] { 2560, 1440, 200, 1, 1, 0 }, new int[] { 1920, 1080, 150, 0, 1, 4 } })
            {
                Snapshot s = SampleRows(z[3] == 1, z[4] == 1, true, z[5]); float sc = z[2] / 100f; Rectangle btn; Painter.CardFit fit;
                string at = z[0] + "x" + z[1] + " px at " + z[2] + "%" + (z[3] == 1 ? ", long names" : "") + (z[5] > 0 ? ", full tiles" : "") + ": ";
                using (Bitmap b = RowCard(s, z[0], z[1], sc, out btn, out fit)) sb.Append("card, " + at + RowFaults(s, fit.Parts, fit.TileRects, sc * Painter.CardZoom) + "\n");
                if (z[5] > 0) continue;
                DayView v = Cards(s, sc, z[0], z[1] - (int)(80 * sc)); sb.Append("extended view, " + at + RowFaults(s, v.Parts, v.Rects, sc) + "\n");
            }
            // The picture itself: another score changes every machine's tile, card and pill cell, whatever was noted.
            Snapshot one = SampleRows(true, false, true, 0), two = SampleRows(true, false, true, 0);
            foreach (Machine m in two.Machines) if (m.Score.Value.HasValue) m.Score.Value = m.Score.Value == 100 ? 90 : m.Score.Value + 1; else m.Score.Value = 7;
            foreach (int pct in new int[] { 100, 200 })
            {
                Rectangle btn; Painter.CardFit fit; Bitmap a, b; int w = 960 * pct / 100, h = 540 * pct / 100; float sc = pct / 100f;
                using (a = RowCard(one, w, h, sc, out btn, out fit)) using (b = RowCard(two, w, h, sc, out btn, out fit)) sb.Append("another score is seen at " + pct + "%, card: " + Changed(one, a, b, fit.TileRects));
                DayView v = DayView.Draw(one, true, sc, w, h, null, null, one.At, out a); DayView.Draw(two, true, sc, w, h, null, null, two.At, out b);
                using (a) using (b) sb.Append("; extended view: " + Changed(one, a, b, v.Rects));
                Painter.PillLayout l = Painter.LayOut(one.Machines, sc); List<Rectangle> cells = new List<Rectangle>();
                for (int i = 0; i < one.Machines.Count; i++) cells.Add(Rectangle.Round(new RectangleF(l.X[i], 0, l.Cell[i], l.H)));
                using (a = Painter.Pill(one.Machines, true, sc, false)) using (b = Painter.Pill(two.Machines, true, sc, false)) sb.Append("; pill: " + Changed(one, a, b, cells.ToArray()) + "\n");
            }
            // What the rows say, where there is room for all of it.
            Snapshot wide = SampleRows(false, false, true, 0); Rectangle nb; Painter.CardFit wf; using (Bitmap b = RowCard(wide, 1920, 1080, 1f, out nb, out wf)) { }
            DayView wv = Cards(wide, 1f, 3000, 2400);
            foreach (Machine m in wide.Machines)
            {
                Func<List<Painter.Part>, string> said = parts => string.Join(" | ", parts.FindAll(p => p.M == m && p.Kind != "name" && p.Kind != "line" && p.Kind != "sign" && p.Kind != "more" && p.Kind != "task").ConvertAll(p => p.Text).ToArray());
                sb.Append(m.Name + ", card: " + said(wf.Parts) + "; extended view: " + said(wv.Parts) + "\n");
            }
            sb.Append("header: " + string.Join(", ", Painter.Totals(wide).ConvertAll(c => c[1]).ToArray()) + "\n");
            // The tooltip of a row that has no room for all of it, and of one that has.
            Painter.CardFit nf; using (Bitmap b = RowCard(one, 1920, 1080, 2f, out nb, out nf)) { }
            Func<List<Painter.Part>, Machine, string> tip = (parts, m) => { RectangleF row = parts.Find(p => p.M == m && p.Kind == "name").Row; string t = Painter.TipAt(parts, new PointF(row.X + row.Width / 2, row.Y + row.Height / 2)); return t.Length == 0 ? "none" : t.Replace("\n", " | "); };
            sb.Append("tooltip of a narrow row: " + tip(nf.Parts, one.Machines[3]) + "; of a wide row: " + tip(wf.Parts, wide.Machines[3]) + "\n");
            // What a machine that answers says, per plan feed: only a configured one can be without data.
            Func<string, string, string> says = (path, feed) =>
            {
                Snapshot r = new Snapshot { At = one.At }; Machine m = new Machine { Id = "pc9", Name = "PC 9", Code = "P9", Kind = "win", ProbeOk = true }; r.Machines.Add(m);
                MachineConfig cfg = MachineConfig.ThisPcOnly("DEMO-PC"); cfg.PlanPath = path; new Collector().ApplyFeed(r, cfg, feed); Rules.Classify(m, r.At);
                return Painter.CardRows(r, 0, false, -1, false, r.At).Find(x => x.Kind == "head").Right;
            };
            Func<double, string, string[], string> of = (age, line, jobs) => FeedJson(one.At.AddMinutes(-age), new string[] { line }, new List<string>(jobs));
            string[] idle = new string[0], next = { "pc9|Check the sample links|website|A|Haiku 5.5|medium||09:00||waiting|0/2|" }, runs = { "pc9|Run the sample checks|demo-app|A|Opus 5.6|max|05:20|07:00||running|3/5|" };
            foreach (string[] c in new string[][] { new string[] { "none is set up", says("", null) }, new string[] { "its file is missing", says("feed.json", "") }, new string[] { "the machine is not in it", says("feed.json", of(3, "pc1 0/0 A", idle)) },
                new string[] { "it is 42 min old", says("feed.json", of(42, "pc9 0/0 A", runs)) }, new string[] { "no job", says("feed.json", of(3, "pc9 0/0 A", idle)) }, new string[] { "a job waits", says("feed.json", of(3, "pc9 0/0 A", next)) },
                new string[] { "1 of 2 accounts signed out", says("feed.json", of(3, "pc9 0/0 A! B", next)) }, new string[] { "every account signed out", says("feed.json", of(3, "pc9 0/0 A! B!", next)) }, new string[] { "no account", says("feed.json", of(3, "pc9 0/0", next)) },
                new string[] { "a job runs", says("feed.json", of(3, "pc9 0/0 A", runs)) } }) sb.Append("plan feed, " + c[0] + ": " + c[1] + "\n");
        }

        // The hover card of these machines on a screen of this many pixels, every tile closed.
        static Bitmap RowCard(Snapshot s, int width, int height, float scale, out Rectangle button, out Painter.CardFit fit)
        {
            int w = Painter.CardWidth(width, width, scale), h = Painter.CardHeight(height, height - (int)(48 * scale), scale);
            return Painter.Card(s, false, true, scale * Painter.CardZoom, w, h, -1, false, s.At, "", new bool[s.Machines.Count], out button, out fit);
        }

        // What is wrong with the drawn rows: a score that is missing, cut or outside its box, a part that covers another, a cut state
        // word, a name with no room at all, and a cut or left out part that its row's tooltip does not hold.
        static string RowFaults(Snapshot s, List<Painter.Part> parts, Rectangle[] boxes, float scale)
        {
            List<string> none = new List<string>(), over = new List<string>(), tips = new List<string>();
            for (int i = 0; i < s.Machines.Count; i++)
            {
                Machine m = s.Machines[i]; List<Painter.Part> mine = parts.FindAll(p => p.M == m);
                Painter.Part score = mine.Find(p => p.Kind == "score"), state = mine.Find(p => p.Kind == "state"), name = mine.Find(p => p.Kind == "name");
                if (score == null || score.Cut || score.Text != "Score " + Scores.Text(m.Score.Value) || score.Rect.Width < 1 || !((RectangleF)boxes[i]).Contains(score.Rect)) none.Add(m.Code);
                if (state == null || state.Cut || !((RectangleF)boxes[i]).Contains(state.Rect) || name == null || name.Rect.Width < 24 * scale) over.Add(m.Code + " state or name");
                foreach (Painter.Part a in mine) foreach (Painter.Part b in mine)
                    if (mine.IndexOf(a) < mine.IndexOf(b) && RectangleF.Intersect(RectangleF.Inflate(a.Rect, -scale, -scale), RectangleF.Inflate(b.Rect, -scale, -scale)).Width > 0) over.Add(m.Code + " " + a.Kind + " and " + b.Kind);
                foreach (Painter.Part p in mine) if (p.Cut && !Painter.TipAt(parts, new PointF(p.Row.X + p.Row.Width / 2, p.Row.Y + p.Row.Height / 2)).Contains(p.Text)) tips.Add(m.Code + " " + p.Kind);
            }
            Func<List<string>, string> list = l => l.Count == 0 ? "none" : string.Join(", ", l.ToArray()).ToUpperInvariant();
            return "scores missing " + list(none) + ", parts over each other " + list(over) + ", cut without a tooltip " + list(tips);
        }

        // Issue 333: what a row knows stands there in words, also at 150% on a 1920x1080 px screen: nothing gives way to the score or
        // to a reason without a sign, a working machine shows its limit and its task, and 1 state has 1 word in every view.
        static void FactTests(StringBuilder sb)
        {
            sb.Append("## every fact in words\n"); Func<List<string>, string> list = l => l.Count == 0 ? "none" : string.Join(", ", l.ToArray());
            Func<string, string> head = t => { int dot = t.IndexOf(" · ", StringComparison.Ordinal); return (dot > 0 ? t.Substring(0, dot) : t).ToLowerInvariant(); };
            foreach (KeyValuePair<string, Snapshot> set in new Dictionary<string, Snapshot> { { "7 machines", Sample7(true) }, { "2 of 7 not read", Sample7(false) }, { "grouped", SampleGrouped(true) }, { "long names", SampleRows(true, false, true, 0) }, { "working rule", SampleRule() } })
                foreach (float sc in new float[] { 1f, 1.5f })
                {
                    Snapshot s = set.Value; Rectangle btn; Painter.CardFit fit; int w = Painter.CardWidth(1920, 1920, sc), h = Painter.CardHeight(1080, sc == 1f ? 992 : 948, sc);
                    using (Bitmap b = Painter.Card(s, false, true, sc * Painter.CardZoom, w, h, -1, false, s.At, "", new bool[s.Machines.Count], out btn, out fit)) { }
                    DayView v = Cards(s, sc, 1920, 1008); List<string> beat = new List<string>(), why = new List<string>(), seen = new List<string>(), gauges = new List<string>(), work = new List<string>(), link = new List<string>();
                    for (int i = 0; i < s.Machines.Count; i++)
                    {
                        Machine m = s.Machines[i]; string[] reason = Rules.Why(m).Split(new string[] { ", " }, StringSplitOptions.RemoveEmptyEntries); string view = string.Join(" ", v.Said[i].ToArray()); int dot = m.State.IndexOf(" · ", StringComparison.Ordinal);
                        string card = string.Join("\n", fit.Parts.FindAll(p => p.M == m && !p.Cut && p.Rect.Width > 1).ConvertAll(p => p.Text).ToArray());
                        // A line of text that is not cut is drawn whole. Offline: its line starts with when it was last seen.
                        int from = fit.Rows.FindIndex(r => r.Kind == "tstart" && r.M == m), to = fit.Rows.FindIndex(from, r => r.Kind == "tend"); List<Row> tile = fit.Rows.GetRange(from, to - from); card += "\n" + string.Join("\n", tile.FindAll(r => r.Kind == "text" && (r.Wrap == 2 || r.Parts != null) && !fit.Parts.Exists(p => p.M == m && p.Cut && p.Text == r.Left)).ConvertAll(r => r.Left).ToArray());
                        if (m.HbBadge.Length > 0 && !card.Contains(m.HbBadge) && !(m.Level == "red" && tile.Exists(r => r.Left.StartsWith(m.State.Substring(dot + 3), StringComparison.Ordinal)))) beat.Add(m.Code);
                        if (reason.Length == 0 && (m.Level == "yellow" || m.Level == "green" && m.JobsNow.Count == 0) && !m.NoData) why.Add(m.Code + " has none");
                        if (!Array.TrueForAll(reason, r => card.IndexOf(r, StringComparison.OrdinalIgnoreCase) >= 0)) why.Add(m.Code + " on the card"); if (!Array.TrueForAll(reason, r => view.IndexOf(r, StringComparison.OrdinalIgnoreCase) >= 0)) why.Add(m.Code + " in the details");
                        if (dot > 0 && !view.Contains(m.State.Substring(dot + 3))) seen.Add(m.Code);
                        if (!view.Contains(", RAM and disk")) foreach (Painter.Meter t in Painter.Meters(m)) if (!view.Contains(t.Label + " " + t.Value.Replace(" %", "%"))) gauges.Add(m.Code + " " + t.Label);
                        if (m.Score != null && m.Score.Detail != null && !v.Said[i].Exists(t => t == "Show how the score was made" || t == "Score details")) link.Add(m.Code);
                        if (m.Level != "green" || m.JobsNow.Count == 0) continue;
                        Row numbers = tile.Find(r => r.Kind == "kv"); string drawn = numbers != null ? numbers.Left : card, title = m.JobsNow[0].Title;
                        if (!Regex.IsMatch(drawn, "5-hour:? \\d+%.* Task:? " + Regex.Escape(title.Substring(0, Math.Min(12, title.Length))))) work.Add(m.Code);
                    }
                    sb.Append(set.Key + " at " + sc * 100 + "%, fits " + (fit.Height <= h ? "yes" : "NO") + ", not in words: heartbeat " + list(beat) + ", reason " + list(why) + ", limit and task of a working one " + list(work)
                        + ", last seen in the details " + list(seen) + ", gauges " + list(gauges) + ", the words that open the score " + list(link) + "\n");
                }
            // The state's word on the card, in the details, in the list and for screen readers.
            Snapshot off = Sample(), old = Sample(), first = Widget.Placeholder(true); PlanFeed.Apply(off.Machines, null, off.At); PlanFeed.Apply(old.Machines, PlanFeed.Parse(SampleFeedJson(old.At.AddMinutes(-42))), old.At);
            foreach (Snapshot x in new Snapshot[] { off, old }) foreach (Machine m in x.Machines) Rules.Classify(m, x.At);
            foreach (KeyValuePair<string, Snapshot> set in new Dictionary<string, Snapshot> { { "plan data", Sample() }, { "no plan data", off }, { "old plan data", old }, { "a machine that is not in it", Sample3() }, { "a phone that is not in it", SampleGrouped(true) }, { "first run", first } })
            {
                Snapshot s = set.Value; List<Row> heads = Painter.CardRows(s, Array.ConvertAll(s.Machines.ToArray(), m => 99), false, null, new bool[s.Machines.Count], false, -1, false, s.At, "").FindAll(r => r.Kind == "head"); DayView v = Cards(s, 1f, 2560, 1387); List<string> say = new List<string>();
                for (int i = 0; i < s.Machines.Count; i++)
                {
                    Machine m = s.Machines[i]; List<string> words = new List<string>();
                    foreach (string t in new string[] { head(heads[i].Right), head(v.Parts.Find(p => p.M == m && p.Kind == "state").Text), head(MachineFilter.Cells(m, s.At)[1]), Rules.Word(m) }) if (!words.Contains(t)) words.Add(t);
                    say.Add(m.Name + " " + string.Join(" / ", words.ToArray()));
                }
                sb.Append("state, " + set.Key + ": " + string.Join(", ", say.ToArray()) + "\n");
            }
            sb.Append("first run, score: " + list(first.Machines.ConvertAll(m => Painter.ScoreText(first, m))) + "\n");
            List<string> titles = new List<string>(); using (AllMachinesForm f = new AllMachinesForm(new Settings())) { f.NoSave = true; f.SetData(Sample()); foreach (Control c in f.Controls) if (c is ListView) foreach (ColumnHeader x in ((ListView)c).Columns) titles.Add(x.Text); }
            int at = titles.IndexOf("Score"); sb.Append("list, score: " + (at < 0 ? "NO COLUMN" : list(Sample().Machines.ConvertAll(m => m.Name + " " + MachineFilter.Cells(m, Sample().At)[at]))) + "\n");
            using (AllMachinesForm f = new AllMachinesForm(new Settings()))
            {
                Snapshot s = SampleRule(); f.NoSave = true; f.SetData(s); List<string> cut = new List<string>(), state = s.Machines.ConvertAll(m => m.Name + " " + MachineFilter.Cells(m, s.At)[1]);
                foreach (Control c in f.Controls) if (c is ListView) foreach (ListViewItem x in ((ListView)c).Items) if (TextRenderer.MeasureText(x.SubItems[1].Text, c.Font).Width > ((ListView)c).Columns[1].Width) cut.Add(x.Text);
                sb.Append("list, state: " + list(state) + "\nlist, state cut: " + list(cut) + "\n");
            }
            List<string> parts = new List<string> { "Windows 11 Pro", "CPU 23%", "RAM 50%", "Disk 93%", "okeanos@ seat" };
            foreach (int n in new int[] { 70, 50, 40, 31, 28 }) sb.Append("line in " + n + " characters: " + Painter.FitParts(parts, 4, t => t.Length <= n) + "\n");
            foreach (int n in new int[] { 60, 50, 43, 33, 31 }) sb.Append("line in " + n + " characters, 2 parts not shown: " + Painter.FitParts(parts.GetRange(0, 4), 4, t => t.Length <= n, -1, "", 2) + "\n");
        }

        // Issue 333: no part of a machine leaves its tile on the card without a sign that names it, and no task ends inside a word: every
        // sample fleet on 6 card sizes, its tiles closed, opened as the room allows, with 1 in focus, or all open. A size takes 1 of these 4,
        // the next fleet the next 1; turn 0 to 3 together are all of them (40 s).
        static void SignTests(StringBuilder sb, int turn)
        {
            sb.Append("## every part that is left out has a sign\n"); string[] ways = { "closed", "as the room allows", "1 in focus", "open" };
            foreach (KeyValuePair<string, Snapshot> set in new Dictionary<string, Snapshot> { { "4 machines", Sample() }, { "busy", HeavySample() }, { "2 of 7 not read", Sample7(false) }, { "lost network", Lost7() }, { "grouped", SampleGrouped(true) },
                { "7 machines", Sample7(true) }, { "long names", SampleRows(true, false, true, 0) }, { "full tiles", SampleRows(false, true, true, 4) }, { "working rule", SampleRule() }, { "long tasks", LongTasks() }, { "first run", Widget.Placeholder(true) } })
            {
                Snapshot s = set.Value; List<string> lost = new List<string>(), cut = new List<string>(); int tiles = 0, signs = 0, tasks = 0; Action<List<string>, string> add = (l, t) => { if (!l.Contains(t)) l.Add(t); };
                // { screen in pixels, its height without the taskbar (0: the card itself is this large), text scale }
                int nth = turn++; foreach (int[] z in new int[][] { new int[] { 1920, 1200, 1090, 125 }, new int[] { 1920, 1080, 948, 150 }, new int[] { 1920, 1080, 984, 200 }, new int[] { 2560, 1440, 1352, 100 }, new int[] { 1000, 1440, 1352, 100 }, new int[] { 1920, 640, 0, 125 } })
                    {
                        string way = ways[nth++ % 4];
                        float sc = z[3] / 100f, zoom = z[2] == 0 ? sc : sc * Painter.CardZoom; int w = z[2] == 0 ? z[0] : Painter.CardWidth(z[0], z[0], sc), h = z[2] == 0 ? z[1] : Painter.CardHeight(z[1], z[2], sc), focus = way == "1 in focus" ? 5 % s.Machines.Count : -1; Rectangle btn; Painter.CardFit fit;
                        bool[] open = way == "closed" ? new bool[s.Machines.Count] : way == "open" ? Only(s, "*") : Painter.OpenToFit(s, false, zoom, w, h, focus, false, s.At, "", null);
                        using (Bitmap b = Painter.Card(s, false, true, zoom, w, h, focus, false, s.At, "", open, out btn, out fit)) { }
                        for (int i = 0; i < s.Machines.Count; i++)
                        {
                            Machine m = s.Machines[i]; List<Painter.Part> mine = fit.Parts.FindAll(p => p.M == m); int from = fit.Rows.FindIndex(r => r.Kind == "tstart" && r.M == m); List<Row> tile = fit.Rows.GetRange(from, fit.Rows.FindIndex(from, r => r.Kind == "tend") - from); tiles++;
                            // What its rows show, and what their signs name.
                            string said = string.Join("\n", tile.ConvertAll(r => r.Left + " " + r.Right + " " + string.Join(" ", r.Cells.ConvertAll(c => c[0] + " " + c[1]).ToArray())).ToArray()) + "\n" + string.Join("\n", mine.ConvertAll(p => p.Text).ToArray());
                            foreach (string[] k in Known(m)) if (!Regex.IsMatch(said, k[1])) add(lost, m.Code + " " + k[0]);
                            foreach (Painter.Part p in mine)
                            {
                                if (p.Kind != "more" && p.Kind != "line") continue;
                                Painter.Part sign = mine.Find(q => q.Kind == "sign" && q.Row == p.Row && q.Rect.Width > 1 && ((RectangleF)fit.TileRects[i]).Contains(q.Rect)); Match n = Regex.Match(sign == null ? "" : sign.Text, "\\+(\\d+)");
                                if (sign == null) add(lost, m.Code + " has no sign at \"" + p.Text.Replace("\n", " | ") + "\""); else signs++;
                                // "+3 more" names 3 parts; a line that is cut too counts those it dropped.
                                if (p.Kind == "more" && n.Success) { int parts = p.Text.Split('\n').Length, say = int.Parse(n.Groups[1].Value); if (say < parts || say > parts && !mine.Exists(q => q.Kind == "line" && q.Row == p.Row)) add(lost, m.Code + " says +" + say + " for " + parts); }
                            }
                            // Every task that is drawn: a closed tile's number, its line of text, an open tile's list.
                            List<string> drawn = mine.FindAll(p => p.Kind == "task").ConvertAll(p => p.Text);
                            foreach (Painter.Part p in mine) { Match t = Regex.Match(p.Text, "(?:^| )Task (.+)$"); if (p.Kind == "fact" && t.Success) drawn.Add(t.Groups[1].Value); }
                            if (drawn.Count < tile.FindAll(r => r.Numbers && r.Left.Contains("Task ") || r.Cells.Exists(c => c[0] == "Task") || r.Kind == "sess" && r.Right.Contains("ETA ")).Count) add(cut, m.Code + " has a task that no test can read");
                            foreach (string t in drawn)
                            {
                                int end = t.IndexOf('…'); string head = end < 0 ? t : t.Substring(0, end).TrimEnd(); tasks++;
                                if (!m.JobsNow.Exists(j => t == j.Title || t.StartsWith(j.Title + " ", StringComparison.Ordinal) || end >= 0 && j.Title.StartsWith(head, StringComparison.Ordinal) && (head.Length == 0 || head.Length < j.Title.Length && !char.IsLetterOrDigit(j.Title[head.Length])))) add(cut, m.Code + " \"" + t + "\"");
                            }
                        }
                    }
                Func<List<string>, string> list = l => l.Count == 0 ? "none" : string.Join(", ", l.ToArray());
                sb.Append(set.Key + ", " + tiles + " tiles" + (signs == 0 ? ", NO SIGN" : "") + (tasks == 0 && s.Machines.Exists(m => m.JobsNow.Count > 0) ? ", NO TASK" : "") + ": parts without a sign " + list(lost) + "; tasks cut inside a word " + list(cut) + "\n");
            }
        }

        // What is known about a machine, each { what, a pattern of its words }: read from the machine, not from the rows that show it. A
        // value nobody read is a part of it too; an offline machine has no Docker, CI and limit when nothing is known about them, a tablet has none of a PC's rows.
        static List<string[]> Known(Machine m)
        {
            List<string[]> l = new List<string[]>(); Action<bool, string, string> add = (known, what, words) => { if (known) l.Add(new string[] { what, words }); }; Func<string, string> e = t => Regex.Escape(t);
            bool pc = !m.IsAndroid, beat = m.Hb && !string.IsNullOrEmpty(m.DockerState), facts = pc && (m.Level != "red" || m.Hb && (beat || m.ProbeDocker.Length > 0 || m.CiKnown)); string state = m.State ?? ""; int dot = state.IndexOf(" · ", StringComparison.Ordinal);
            add(!string.IsNullOrEmpty(m.Os), "system", e(m.Os ?? "")); add(pc || m.OnAc.HasValue, "power", (pc ? "AC power|battery" : "charging|on battery") + "|power: no reading"); add(true, "uptime", "\\bup \\d|uptime: no reading"); add(m.Seat.Length > 0, "seat", e(m.Seat + "@ seat"));
            add(dot > 0 && m.HbBadge.Length == 0, "last seen", e(state.Substring(Math.Max(0, dot)).Replace(" · ", ""))); add(m.Kind == "local", "this PC", "this PC"); add(m.HbBadge.Length > 0, "heartbeat", e(m.HbBadge));
            foreach (string t in Rules.Why(m).Split(new string[] { ", " }, StringSplitOptions.RemoveEmptyEntries)) add(true, "reason", "(?i)" + e(t)); foreach (string t in m.Problems) add(true, "problem", e(t));
            string unread = "|(?m:^|· )no reading(?m: ·| ?$)"; add(true, pc ? "CPU" : "battery", (pc ? "CPU" : "[Bb]attery") + unread); add(true, "RAM", "RAM" + unread); add(m.Disks.Count < 2, "disk", "[Dd]isk" + unread);
            Func<double[], double> full = d => d != null && d.Length > 1 && d[1] > 0 ? d[0] / d[1] : -1;   // of several disks each is a part, and "fullest disk 80%" shows 1 of them
            for (int i = 0; i < m.Disks.Count; i++) { double own = full(m.Disks[i]); add(m.Disks.Count > 1, "disk " + (i + 1), "Disk " + (i + 1) + " (?!is )|Disks no reading|disk: no reading" + unread + (m.Disks.TrueForAll(d => full(d) <= own) ? "|fullest disk" : "")); }
            add(facts, "Docker", "Docker:? "); add(facts, "CI", "\\bCI:? (?!checks)"); if (!beat || m.DockerState == "running") foreach (string t in m.DockNames) add(true, "container", e(t)); foreach (string t in m.CiBusyNames) add(true, "busy runner", e(t));
            add(m.PoolKnown, "pool", "Pool:? "); add(m.PacePct.HasValue, "pace", "Pace"); add(m.Usage != null && m.Usage.Ok || pc && m.Level != "red", "5-hour limit", "5-hour|Claude limits"); add(m.JobsNow.Count == 0, "jobs", "Running jobs|Jobs "); foreach (FeedJob j in m.JobsNow) add(true, "job", e(j.Title.Substring(0, Math.Min(12, j.Title.Length)))); add(m.Headless > 0, "claude -p runs", "claude -p run");
            if (m.Work != null && m.Work.Ok) { foreach (WorkRun r in m.Work.Runs) add(true, "work-hours run", e("work-hours run " + r.Id)); foreach (string[] c in m.Work.Containers) if (c != null && c.Length > 1) add(true, "container", e(c[0] ?? "")); } add(m.UptimeDays != null, "uptime bars", "Uptime, last 15 days"); add(pc, "sign-in", "Claude Code: .*GitHub CLI");
            return l;
        }

        // The machines whose box in 2 pictures of the same size is the same to the pixel: the 1 thing that differs is not shown.
        static string Changed(Snapshot s, Bitmap a, Bitmap b, Rectangle[] boxes)
        {
            List<string> same = new List<string>(); if (a.Size != b.Size) return "NOT THE SAME SIZE";
            for (int i = 0; i < boxes.Length; i++)
            {
                int n = 0; Rectangle r = Rectangle.Intersect(boxes[i], new Rectangle(Point.Empty, a.Size));
                System.Drawing.Imaging.BitmapData x = a.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb), y = b.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                int[] p = new int[r.Width], q = new int[r.Width];
                for (int row = 0; row < r.Height; row++)
                {
                    Marshal.Copy(new IntPtr(x.Scan0.ToInt64() + (long)row * x.Stride), p, 0, r.Width); Marshal.Copy(new IntPtr(y.Scan0.ToInt64() + (long)row * y.Stride), q, 0, r.Width);
                    for (int c = 0; c < r.Width; c++) if (p[c] != q[c]) n++;
                }
                a.UnlockBits(x); b.UnlockBits(y);
                if (n < 8) same.Add(s.Machines[i].Code);
            }
            return same.Count == 0 ? "on every machine" : "NOT ON " + string.Join(", ", same.ToArray());
        }

        // Every word of every view: the hover card, the extended view with its title, the all-machines list and the menu.
        // Running jobs and the day plan replaced the sessions, and another widget shows the weekly limit.
        static void WordTests(StringBuilder sb, DateTimeOffset now)
        {
            List<string> all = new List<string>();
            foreach (Snapshot s in new Snapshot[] { Sample(), Sample5(), HeavySample(), Sample7(true), Sample7(false), Sample3(), SampleGrouped(true), SampleRows(false, false, true, 0), Widget.Placeholder() })
            {
                bool[] open = s.Machines.ConvertAll(m => true).ToArray(); int[] caps = Array.ConvertAll(open, o => 99);
                foreach (Row r in Painter.CardRows(s, caps, false, new bool[open.Length], open, false, 0, false, now, "")) { all.Add(r.Left); all.Add(r.Right); all.Add(r.Sub); all.Add(r.Hero); foreach (string[] c in r.Cells) all.AddRange(c); }
                foreach (List<string> card in Cards(s, 1f, 2560, 1387).Said) all.AddRange(card);
                all.Add(DetailsForm.Caption(s, true, now));
                foreach (Machine m in s.Machines) { all.AddRange(MachineFilter.Cells(m, now)); all.AddRange(Widget.MenuLabels(m)); }
            }
            using (AllMachinesForm f = new AllMachinesForm(new Settings())) { f.NoSave = true; f.SetData(Sample()); Words(f, all); }
            using (ContextMenuStrip menu = Widget.BuildMenu(true, 1f, new Widget.MenuHandlers())) Words(menu.Items, all);
            List<string> bad = all.FindAll(t => t != null && Regex.IsMatch(t, "session|weekly", RegexOptions.IgnoreCase));
            sb.Append("words of every view: " + (all.Count > 1000 ? "over 1000 texts" : all.Count + " texts") + ", " + bad.Count + " with a removed word" + (bad.Count > 0 ? ": " + string.Join(" | ", bad.ToArray()) : ""));
            // Issue 333: "no data" has no 2nd word.
            bad = all.FindAll(t => t != null && Regex.IsMatch(t, "no plan data|jobs unknown", RegexOptions.IgnoreCase));
            sb.Append(", " + bad.Count + " with another word for no data" + (bad.Count > 0 ? ": " + string.Join(" | ", bad.ToArray()) : "") + "\n");
        }
        static void Words(ToolStripItemCollection items, List<string> all)
        {
            foreach (ToolStripItem i in items) { all.Add(i.Text); all.Add(i.ToolTipText); if (i is ToolStripDropDownItem) Words(((ToolStripDropDownItem)i).DropDownItems, all); }
        }
        static void Words(Control c, List<string> all)
        {
            all.Add(c.Text); all.Add(c.AccessibleName);
            if (c is ListView) foreach (ColumnHeader h in ((ListView)c).Columns) all.Add(h.Text);
            if (c is ComboBox) foreach (object o in ((ComboBox)c).Items) all.Add(o.ToString());
            foreach (Control x in c.Controls) Words(x, all);
        }

        // The extended view's drawing without its picture. opened, told: the machine whose whole plan, or whose score lines, are
        // shown; "*" = every machine.
        static DayView Cards(Snapshot s, float scale, int width, int height, string opened = "", string told = "")
        {
            Bitmap b; DayView v = DayView.Draw(s, true, scale, width, height, Only(s, opened), Only(s, told), s.At, out b); b.Dispose();
            return v;
        }
        static bool[] Only(Snapshot s, string name) { return s.Machines.ConvertAll(m => name == "*" || m.Name == name).ToArray(); }

        static ToolStripItem FindItem(ContextMenuStrip m, string text) { foreach (ToolStripItem it in m.Items) if (it.Text == text) return it; return null; }

        // --selftest <report>: the installer's gate (install.ps1 runs it on the new exe before keeping it). Offline checks
        // of the parts every start needs: the colour rules, settings, alerts, the pill, card, extended view and menu.
        // Writes one "ok"/"FAIL" line per check and ends with "N passed, M failed"; exit 0 only when none failed.
        static int SelfTest(string report)
        {
            int pass = 0, fail = 0;
            StringBuilder sb = new StringBuilder();
            Action<string, Func<bool>> check = delegate(string name, Func<bool> f)
            {
                bool ok = false; string why = "";
                try { ok = f(); } catch (Exception e) { why = " (" + e.GetType().Name + ": " + e.Message + ")"; }
                if (ok) pass++; else fail++;
                sb.Append((ok ? "ok   " : "FAIL ") + name + why + "\r\n");
            };
            DateTimeOffset now = new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
            Snapshot s = Sample();
            check("no machine is built in: no config.json lists this PC alone; the sample fleet is 4", delegate
            {
                MachineConfig d = MachineConfig.ThisPcOnly("DEMO-PC");
                return d.Machines.Count == 1 && d.Machines[0].Kind == "local" && d.Machines[0].Name == "DEMO-PC" && d.RunnerSources.Length == 0 && d.ScoresUrl.Length == 0 && Machine.All().Count == 4;
            });
            check("config.json: the example parses, a broken file keeps the last good list", delegate
            {
                MachineConfig ex = MachineConfig.FromText(MachineConfig.Example, null);
                MachineConfig two = MachineConfig.FromText("{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\"},{\"name\":\"Box\",\"ssh\":\"box\"}]}", ex);
                MachineConfig broken = MachineConfig.FromText("{\"machines\":", two);
                MachineConfig unsafeAlias = MachineConfig.FromText("{\"machines\":[{\"name\":\"Box\",\"ssh\":\"-oProxyCommand=x\"}]}", two);
                return ex.Error.Length == 0 && ex.Machines.Count == 5 && ex.Machines[4].IsAndroid && two.Error.Length == 0 && two.Machines.Count == 2
                    && broken.Error.Length > 0 && broken.Machines.Count == 2 && unsafeAlias.Error.Length > 0 && unsafeAlias.Machines.Count == 2;
            });
            check("config.json and planFeed: duplicate former names and control chars refused; Windows plan path is ASCII base64", delegate
            {
                MachineConfig dupName = MachineConfig.FromText("{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\"},{\"name\":\"Atlas\",\"ssh\":\"a\",\"former\":[\"Kronos\"]}]}", null);
                MachineConfig dupFormer = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\",\"former\":[\"Old\"]},{\"name\":\"Iris\",\"ssh\":\"i\",\"former\":[\"old\"]}]}", null);
                MachineConfig badPath = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"planFeed\":{\"path\":\"~/a\\rb.json\"}}", null);
                string cmd = Probes.WinMain(true, "~/Owner\u2019s Plans/feed.json");
                int sp = cmd.LastIndexOf(' ');
                string script = sp > 0 ? Encoding.Unicode.GetString(Convert.FromBase64String(cmd.Substring(sp + 1))) : "";
                bool ascii = script.Length > 0; foreach (char ch in script) if (ch > 126) ascii = false;
                string wantB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("%USERPROFILE%/Owner\u2019s Plans/feed.json"));
                return dupName.Error.Length > 0 && dupFormer.Error.Length > 0 && badPath.Error.Length > 0
                    && ascii && script.Contains(wantB64) && Probes.WinMain(true, new string('p', 260)).Length <= 8000
                    && Probes.Home("~/feed.json") == "%USERPROFILE%/feed.json" && Probes.Home("~backup/feed.json") == "~backup/feed.json";
            });
            check("uptime: a gap is unknown, not offline", delegate
            {
                UptimeHistory h = new UptimeHistory(); long t = now.ToUnixTimeSeconds() - 6 * 3600;
                h.Rows["Iris"] = new List<long[]> { new long[] { t, 2 }, new long[] { t + 3600, 2 }, new long[] { t + 5 * 3600, 0 } };
                double? tot; double?[] d = h.Daily("Okeanos", t + 6 * 3600, TimeSpan.Zero, out tot);
                // Each row counts 15 min at most: 30 min up, then 15 min offline; the hours between are unknown.
                return d.Length == UptimeHistory.Days && tot.HasValue && Math.Abs(tot.Value - 1800.0 / 2700.0) < 1e-9 && !d[0].HasValue;
            });
            check("uptime: each day ends at its own midnight across a DST change (a 25-hour day, the days before it not moved by 1 hour)", delegate
            {
                // A made-up US Central zone (DST ends Sunday Nov 1 2026, 02:00). Up all of Oct 30, offline all of Oct 31,
                // up all 25 hours of Nov 1, local days; seen on Nov 10 (today = index 14, Oct 30 = index 3).
                TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2007, 1, 1), DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                    TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 2, DayOfWeek.Sunday),
                    TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1, DayOfWeek.Sunday));
                TimeZoneInfo central = TimeZoneInfo.CreateCustomTimeZone("Test Central", TimeSpan.FromHours(-6), "Test Central", "CST", "CDT", new TimeZoneInfo.AdjustmentRule[] { rule });
                Func<int, int, int, long> utc = delegate(int mo, int d0, int hr) { return new DateTimeOffset(2026, mo, d0, hr, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(); };
                UptimeHistory h = new UptimeHistory(); List<long[]> rows = new List<long[]>();
                for (long t = utc(10, 30, 5); t < utc(10, 31, 5); t += 600) rows.Add(new long[] { t, 2 });
                for (long t = utc(10, 31, 5); t < utc(11, 1, 5); t += 600) rows.Add(new long[] { t, 0 });
                for (long t = utc(11, 1, 5); t < utc(11, 2, 6); t += 600) rows.Add(new long[] { t, 2 });
                rows.Add(new long[] { utc(11, 2, 6), 0 });
                h.Rows["Forge"] = rows;
                double? tot; double?[] days = h.Daily("Forge", utc(11, 10, 18), central, out tot);
                return days[3] == 1.0 && days[4] == 0.0 && days[5] == 1.0;
            });
            check("all machines: search, state filter and sort", delegate
            {
                List<Machine> f = MachineFilter.Apply(s.Machines, "macos", "", "", "");
                List<Machine> o = MachineFilter.Apply(s.Machines, "", "offline", "", "name");
                return f.Count == 1 && f[0].Name == "Selene" && o.Count == 2 && o[0].Name == "Nyx" && o[1].Name == "Selene";
            });
            check("omitted os: starter local PC is Windows (not Linux), MacOS matches macOS, and DayView draws no leading separator", delegate
            {
                Snapshot c = new Snapshot(); c.At = now; c.OlympusOk = true;
                c.Machines = MachineConfig.FromText(MachineConfig.Starter("DEMO-PC"), null).Fresh();
                Machine mac = new Machine { Name = "Mini", Kind = "unix", Os = "MacOS 15", ProbeOk = true };
                c.Machines.Add(mac);
                foreach (Machine m in c.Machines) Rules.Classify(m, now);
                bool osOk = MachineFilter.OsFamily(c.Machines[0]) == "Windows" && MachineFilter.Apply(c.Machines, "", "", "windows", "").Count == 1
                    && MachineFilter.Apply(c.Machines, "", "", "linux", "").Count == 0 && MachineFilter.OsFamily(mac) == "macOS" && mac.IsMac;
                Bitmap bmp; DayView v = DayView.Draw(c, true, 1f, 1200, 800, null, null, now, out bmp);
                using (bmp)
                {
                    bool noStray = v.Said.Count == 2;
                    foreach (List<string> card in v.Said) foreach (string t in card) if (t.StartsWith(" · ", StringComparison.Ordinal) || t.EndsWith(" · ", StringComparison.Ordinal) || t.IndexOf(" ·  · ", StringComparison.Ordinal) >= 0) noStray = false;
                    return osOk && noStray;
                }
            });
            check("a machine from config.json draws in the card", delegate
            {
                Snapshot c = new Snapshot(); c.At = now; c.OlympusOk = true;
                c.Machines = MachineConfig.FromText("{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"local\"},{\"name\":\"Build box\",\"ssh\":\"box\"}]}", null).Fresh();
                foreach (Machine m in c.Machines) Rules.Classify(m, now);
                using (Bitmap b = Painter.Card(c, false, true, 1f, 1000)) using (Bitmap p = Painter.Pill(c.Machines, true, 1f, false)) return b.Height > 0 && p.Width > 0;
            });
            check("colour rules: working, idle, offline", delegate
            {
                return s.Machines.Count == 4 && s.Machines[0].Level == "green" && s.Machines[1].Level == "yellow" && s.Machines[2].Level == "red" && s.Machines[3].Level == "red";
            });
            check("this PC is never offline", delegate { Machine m = Machine.All()[0]; Rules.Classify(m, now); return m.Level != "red"; });
            check("heartbeat times: one without a zone is UTC, and of 2 names the newest instant wins, not the text that sorts last", delegate
            {
                // Atlas (once Kronos) under both names: Atlas 11:58 UTC, Kronos 13:00+03:00 = 10:00 UTC, older though its text sorts later.
                List<Machine> hm = TestFleet();
                Collector.MergeHeartbeats(hm, J.Parse("{\"machines\":[{\"name\":\"Atlas\",\"lastSeenAt\":\"2026-11-22T11:58:00Z\",\"latest\":{\"cpuPercent\":12}},"
                    + "{\"name\":\"Kronos\",\"lastSeenAt\":\"2026-11-22T13:00:00+03:00\",\"latest\":{\"cpuPercent\":99}},"
                    + "{\"name\":\"Iris\",\"lastSeenAt\":\"2026-11-22T11:48:00\",\"latest\":{\"cpuPercent\":5}}]}"));
                Machine atlas = Named(hm, "Atlas"), iris = Named(hm, "Iris");
                DateTimeOffset? zoneless = J.Time("2026-11-22T11:48:00");
                return atlas.Cpu == 12 && atlas.LastSeen == new DateTimeOffset(2026, 11, 22, 11, 58, 0, TimeSpan.Zero)
                    && iris.LastSeen.HasValue && iris.LastSeen.Value.UtcDateTime == new DateTime(2026, 11, 22, 11, 48, 0) && iris.LastSeen.Value.Offset == TimeSpan.Zero
                    && zoneless.HasValue && zoneless.Value.Offset == TimeSpan.Zero && J.Time("not a time") == null && J.Time(null) == null;
            });
            check("usage, work and probe numbers: out-of-range Unix times, NaN, Infinity, negatives and overflows are ignored without crashing", delegate
            {
                UsageInfo u1 = UsageInfo.Parse("@@UREAD {\"weekly\":{\"used\":40,\"resetsAt\":1764000000000},\"fetchedAt\":1764000000000}\n@@UEND\n", now);
                UsageInfo u2 = UsageInfo.FromDict(J.Parse("{\"session\":15,\"readAt\":999999999999999}"));
                WorkInfo w = WorkInfo.Parse("@@WRUN Run r1 · running · 1 h of 2 h worked · 999999999999/10 tasks done\n@@WHEAD NaN\n@@WHEAD Infinity\n@@WHEAD -10\n@@WHEAD -5:00\n@@WHEAD 1:2:3:4\n@@WHEAD 02:30\n@@WEND\n");
                Machine pm = new Machine { Name = "Mini", Kind = "unix", Os = "macOS 15" };
                Collector.ParseProbe(pm, "@@PROCS -1\n@@HEADLESS -2\n@@MEMFREE NaN\n@@MEMFREE Infinity\n@@MEMFREE 150\n@@END\n", now);
                return u1.Ok && u1.Week == 40 && !u1.ReadAt.HasValue && u1.WeekReset.Length == 0
                    && u2.Ok && u2.Session == 15 && !u2.ReadAt.HasValue
                    && w.Ok && w.Runs.Count == 0 && w.HeadlessMinutes.Count == 1 && Math.Abs(w.HeadlessMinutes[0] - 2.5) < 1e-9
                    && pm.ProbeOk == true && !pm.ClaudeProcs.HasValue && !pm.Headless.HasValue && !pm.MacMemFree.HasValue;
            });
            check("renamed machine caches and relative score token path: newest usage and earliest outage win; bare filename resolves", delegate
            {
                long tNew = now.ToUnixTimeSeconds(), tOld = tNew - 3600;
                Dictionary<string, UsageInfo> uc = Collector.ParseUsageCache("{\"Atlas\":{\"session\":20,\"readAt\":" + tNew + "},\"Kronos\":{\"session\":90,\"readAt\":" + tOld + "}}");
                OfflineAlerts a1 = OfflineAlerts.Parse("{\"offline_since\":{\"Atlas\":" + tNew + ",\"Kronos\":" + tOld + "}}");
                OfflineAlerts a2 = OfflineAlerts.Parse("{\"offline_since\":{\"Kronos\":" + tOld + ",\"Atlas\":" + tNew + "}}");
                return uc.ContainsKey("Atlas") && uc["Atlas"].Session == 20
                    && a1.Since("Atlas") == tOld && a2.Since("Atlas") == tOld
                    && Scores.TokenDir("score-token.dat").Length > 0;
            });
            check("settings: defaults and a round trip", delegate
            {
                Settings d = Settings.Parse(new string[0]);
                Settings r = Settings.Parse(d.Serialize().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries));
                return d.Alerts && d.AllTaskbars && !d.Compact && d.AlertAfterMin == 10 && r.Serialize() == d.Serialize();
            });
            check("alerts: once per outage after the threshold", delegate
            {
                List<Machine> ms = Machine.All(); ms[3].ProbeOk = false;
                OfflineAlerts a = new OfflineAlerts(); Settings on = new Settings(); int sent = 0;
                long t = now.ToUnixTimeSeconds();
                Func<string, string, bool> send = delegate(string x, string y) { sent++; return true; };
                a.Round(ms, on, t, send); a.Round(ms, on, t + 9 * 60, send); a.Round(ms, on, t + 10 * 60, send); a.Round(ms, on, t + 20 * 60, send);
                return sent == 1;
            });
            check("alerts: unlocking alerts.json at the threshold round sends no duplicate, and a tablet alert names the debug bridge", delegate
            {
                string tmp = Path.Combine(Path.GetTempPath(), "mw-alerts-selftest-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    long t0 = now.ToUnixTimeSeconds();
                    File.WriteAllText(tmp, "{\"offline_since\":{\"Nyx\":" + (t0 - 700) + "},\"sent\":[\"Nyx\"],\"seen_at\":" + (t0 - 60) + "}");
                    List<Machine> ms = Machine.All(); foreach (Machine m in ms) m.ProbeOk = m.Name == "Nyx" ? (bool?)false : true;
                    // Simulate alerts.json locked at startup and at round 1, then unlocked right before the 10-min threshold round.
                    OfflineAlerts a = new OfflineAlerts(); a.Unread = true; a.Observe(ms, t0); a.Path2 = tmp;
                    int sent = 0;
                    a.Round(ms, new Settings(), t0 + 10 * 60, delegate(string x, string y) { sent++; return true; });
                    Machine tab = new Machine { Name = "Echo", Kind = "android", Via = "Atlas", ProbeOk = false, ProbeError = "not connected to the debug bridge on Atlas" };
                    OfflineAlerts ta = new OfflineAlerts(); ta.OfflineSince["Echo"] = t0 - 600;
                    string[] one = OfflineAlerts.Message(new List<Machine> { tab }, ta, t0);
                    string[] two = OfflineAlerts.Message(new List<Machine> { tab, ms[3] }, ta, t0);
                    return sent == 0 && !a.Unread && a.Since("Nyx") == t0 - 700
                        && one[1].Contains("debug bridge") && !one[1].Contains("over ssh")
                        && !two[1].Contains("over ssh");
                }
                finally { try { File.Delete(tmp); } catch { } }
            });
            check("notification text is escaped", delegate { return Toast.Xml("a & b", "<x>", "u").Contains("a &amp; b") && Toast.Script("t", "x", "u").Contains(Toast.AppId); });
            foreach (bool compact in new bool[] { false, true })
                foreach (float sc in new float[] { 1f, 1.25f, 1.5f })
                {
                    bool c2 = compact; float s2 = sc;
                    check((compact ? "compact " : "") + "pill fits the taskbar at " + sc.ToString(CultureInfo.InvariantCulture), delegate
                    {
                        using (Bitmap b = Painter.Pill(s.Machines, true, s2, false, c2)) return b.Height <= 48 * s2 && b.Width <= 200 * s2;
                    });
                }
            check("card draws", delegate { using (Bitmap b = Painter.Card(s, false, true, 1.25f, 1128)) return b.Width > 0 && b.Height == 1128; });
            // The full-screen size rule (every Solarity widget's): all of the work area, wide and tall, drawn CardZoom larger;
            // 2 columns from 760 DIP, 3 above 1600 DIP (zoomed DIP).
            check("card is the work area wide (1536 for 1536@1, 2304 for 2304@1.5, 2560 for 2560@1, 500 for 500@1, never 0)", delegate { return Painter.CardWidth(1536, 1536, 1f) == 1536 && Painter.CardWidth(2304, 2304, 1.5f) == 2304 && Painter.CardWidth(2560, 2560, 1f) == 2560 && Painter.CardWidth(500, 500, 1f) == 500 && Painter.CardWidth(0, 0, 1f) == 1; });
            check("card is the work area tall (872 for 960/872, 1352 for 1440/1352, 1308 for 1440/1308@1.5)", delegate { return Painter.CardHeight(960, 872, 1f) == 872 && Painter.CardHeight(1440, 1352, 1f) == 1352 && Painter.CardHeight(1440, 1308, 1.5f) == 1308; });
            // The 2 screens at scale 1, a short and a long sample: the card is exactly the work area, and its only click
            // area (the Show more details button) lies inside it.
            foreach (int[] mw in new int[][] { new int[] { 1536, 960, 872, 1536, 872 }, new int[] { 2560, 1440, 1352, 2560, 1352 } })
                foreach (bool heavy in new bool[] { false, true })
                {
                    int[] m2 = mw; bool h2 = heavy;
                    check("card is exactly " + mw[3] + "x" + mw[4] + " on a " + mw[0] + "x" + mw[1] + " monitor (work area " + mw[0] + "x" + mw[2] + "), " + (heavy ? "long" : "short") + " content, button inside", delegate
                    {
                        Snapshot x = h2 ? HeavySample() : Sample(); Rectangle btn;
                        using (Bitmap b = WorkAreaCard(x, true, 1f, m2[0], m2[1], m2[0], m2[2], out btn))
                            return b.Width == m2[3] && b.Height == m2[4] && !btn.IsEmpty && new Rectangle(0, 0, b.Width, b.Height).Contains(btn);
                    });
                }
            check("card columns: 1 under 760 DIP, 2 from 760, 3 above 1600", delegate { return Painter.Columns(759, 1f) == 1 && Painter.Columns(760, 1f) == 2 && Painter.Columns(1600, 1f) == 2 && Painter.Columns(1601, 1f) == 3 && Painter.Columns(1140, 1.5f) == 2; });
            check("columns balance and keep the order down each column", delegate
            {
                // 300+200 | 250+150+100 (530 with the gaps) is the best split; greedy placement gives 560.
                float[] hs = { 300, 250, 200, 150, 100 }; int[] c = Painter.Balance(hs, 2, 10); float[] y = new float[2];
                for (int i = 0; i < hs.Length; i++) y[c[i]] += hs[i] + 10;
                return c[0] == 0 && Math.Max(y[0], y[1]) <= 530;
            });
            // Issue 147: the tiles pack with no holes: 16 px apart at 100 % (24 px at 150 %), none overlapping; no column
            // ends more than 1 closed tile (240 DIP) above the longest one, and the longest ends at most 160 DIP above the
            // Show more details button (the Olympus callout and gaps between), on the laptop and the monitor.
            foreach (int[] area in new int[][] { new int[] { 1536, 872 }, new int[] { 2560, 1352 } })
                foreach (float dpi in new float[] { 1f, 1.5f })
                {
                    int[] a3 = area; float d3 = dpi;
                    check("tiles pack with no holes and 16 px gaps on a " + area[0] + "x" + area[1] + " DIP work area at " + dpi.ToString(CultureInfo.InvariantCulture), delegate
                    {
                        Snapshot x = Sample(); float sc3 = d3 * Painter.CardZoom; int cw = (int)(a3[0] * d3), ch = (int)(a3[1] * d3);
                        Rectangle btn; Rectangle[] t;
                        bool[] open = Painter.OpenToFit(x, false, sc3, cw, ch, -1, false, x.At, "", null);
                        using (Bitmap b = Painter.Card(x, false, true, sc3, cw, ch, -1, false, x.At, "", open, out btn, out t))
                        {
                            float gap = 16 * d3; int tallest = 0, colBottom = 0;
                            Dictionary<int, List<Rectangle>> cols = new Dictionary<int, List<Rectangle>>();
                            foreach (Rectangle r in t)
                            {
                                if (r.IsEmpty) return false;
                                if (!cols.ContainsKey(r.X)) cols[r.X] = new List<Rectangle>();
                                cols[r.X].Add(r); tallest = Math.Max(tallest, r.Height); colBottom = Math.Max(colBottom, r.Bottom);
                            }
                            if (cols.Count < 2) return false;
                            List<int> xs = new List<int>(cols.Keys); xs.Sort();
                            for (int i = 0; i + 1 < xs.Count; i++) if (Math.Abs(xs[i + 1] - cols[xs[i]][0].Right - gap) > 1.01f) return false;
                            foreach (List<Rectangle> c in cols.Values)
                            {
                                c.Sort(delegate(Rectangle p, Rectangle q) { return p.Y.CompareTo(q.Y); });
                                for (int i = 0; i + 1 < c.Count; i++) if (Math.Abs(c[i + 1].Y - c[i].Bottom - gap) > 1.01f) return false;
                                if (colBottom - c[c.Count - 1].Bottom > 240 * d3) return false;
                            }
                            if (btn.IsEmpty || btn.Y - colBottom > 160 * d3) return false;
                            for (int i = 0; i < t.Length; i++) for (int j = i + 1; j < t.Length; j++) if (t[i].IntersectsWith(t[j])) return false;
                            return b.Height == ch && b.Width == cw;
                        }
                    });
                }
            foreach (int[] area in new int[][] { new int[] { 1536, 960, 872 }, new int[] { 2560, 1440, 1352 } })
                foreach (float sc in new float[] { 1f, 1.25f, 1.5f })
                {
                    int[] a2 = area; float s2 = sc;
                    check("full-screen card fits a " + area[0] + "x" + area[1] + " DIP monitor at " + sc.ToString(CultureInfo.InvariantCulture) + " in 2+ columns with every running job", delegate
                    {
                        Snapshot x = Sample();
                        int mw = (int)Math.Round(a2[0] * s2), mh = (int)Math.Round(a2[1] * s2), wh = (int)Math.Round(a2[2] * s2);
                        int cw = Painter.CardWidth(mw, mw, s2), ch = Painter.CardHeight(mh, wh, s2);
                        float z2 = s2 * Painter.CardZoom;
                        Painter.CardFit fit = Painter.Fit(x, false, z2, cw, ch, -1, false, x.At, "");
                        Rectangle btn;
                        using (Bitmap b = Painter.Card(x, false, true, z2, cw, ch, -1, false, x.At, "", out btn))
                            return fit.Columns == Painter.Columns(cw, z2) && fit.Columns >= 2 && fit.Cut == 0 && fit.Height <= ch && b.Width == cw && b.Height == ch && !btn.IsEmpty && new Rectangle(0, 0, b.Width, b.Height).Contains(btn);
                    });
                }
            // Issue 147: a tall card may draw its content up to 1.5x larger (FillZoom), so the foot's margin may grow by as much.
            check("the room short content leaves goes to the bottom of the tile columns, the foot at the card's bottom", delegate
            {
                Snapshot x = Sample(); Rectangle small, tall;
                using (Bitmap a = Painter.Card(x, false, true, 1f, 2048, 700, -1, false, x.At, "", out small))
                using (Bitmap b = Painter.Card(x, false, true, 1f, 2048, 1152, -1, false, x.At, "", out tall))
                    return a.Height == 700 && b.Height == 1152 && !small.IsEmpty && !tall.IsEmpty && tall.Y - small.Y >= 400 &&
                        tall.Bottom <= 1152 && 1152 - tall.Bottom <= (700 - small.Bottom) * 1.5f + 1;
            });
            check("on a tall card every tile keeps its own height (none stretched to the foot) and the verdict, pill and quiet activity chips keep their sizes", delegate
            {
                Snapshot x = Sample();
                List<float[]> hs = Painter.TileHeights(x, 1f, 2048, 1152);
                bool own = hs.Count > 0;
                foreach (float[] t in hs) if (Math.Abs(t[0] - t[1]) > 0.5f) own = false;
                return own && Painter.HeroPx >= 18 && Painter.PillH == 34 && Painter.PillLabelPx == 8.6f && Painter.PillValuePx == 13f && Painter.PillBarH == 2.6f &&
                    Painter.Quiet("jobs") && Painter.Quiet("runners") && Painter.Quiet("runs") && !Painter.Quiet("working") && !Painter.Quiet("offline");
            });
            check("a 600 DIP card has 1 column, wraps its header chips and fits", delegate
            {
                Snapshot x = Sample(); int cw = Painter.CardWidth(600, 600, 1f);
                Painter.CardFit fit = Painter.Fit(x, false, 1f, cw, 1252, -1, false, x.At, "");
                Rectangle btn;
                using (Bitmap b = Painter.Card(x, false, true, 1f, cw, 1252, -1, false, x.At, "", out btn))
                    return cw == 600 && fit.Columns == 1 && fit.Cut == 0 && fit.Height <= 1252 && b.Width == 600 && b.Height == 1252;
            });
            check("a short screen cuts running jobs as +N more and still fits", delegate
            {
                Snapshot x = HeavySample();
                Painter.CardFit fit = Painter.Fit(x, false, 1.25f, 960, 800, -1, false, x.At, "");
                bool more = false;
                foreach (Row r in fit.Rows) if (r.Kind == "sess" && r.Left.StartsWith("+", StringComparison.Ordinal) && r.Left.EndsWith(" more", StringComparison.Ordinal)) more = true;
                return fit.Cut > 0 && more && fit.Height <= 800;
            });
            check("a very short screen keeps every tile and fits (verdicts only)", delegate
            {
                Snapshot x = Sample();
                Painter.CardFit fit = Painter.Fit(x, false, 1.25f, 960, 640, -1, false, x.At, "");
                int tiles = 0; foreach (Row r in fit.Rows) if (r.Kind == "tstart") tiles++;
                return fit.Height <= 640 && tiles == x.Machines.Count;
            });
            check("GitHub pause: under 1,000 calls left before the reset pauses, a passed reset or no file does not", delegate
            {
                return Collector.GitHubPaused("{\"remaining\":980,\"realRemaining\":980,\"reset\":2000}", 1000)
                    && Collector.GitHubPaused("{\"remaining\":4000,\"realRemaining\":0,\"reset\":2000}", 1000)
                    && !Collector.GitHubPaused("{\"remaining\":980,\"reset\":900}", 1000)
                    && !Collector.GitHubPaused("{\"remaining\":1000,\"reset\":2000}", 1000)
                    && !Collector.GitHubPaused("{}", 1000) && !Collector.GitHubPaused("not json", 1000) && !Collector.GitHubPaused(null, 1000);
            });
            check("a kept runner list shows its time, a fresh one shows none", delegate
            {
                Machine k = new Machine { Name = "Kept", Level = "green", Runners = new string[] { "kept-" } };
                List<Machine> l = new List<Machine> { k };
                object[] rs = new object[] { J.Parse("{\"name\":\"kept-1\",\"status\":\"online\",\"busy\":true}") };
                Collector.MergeRunners(l, rs, new DateTime(2026, 11, 22, 21, 40, 0));
                Snapshot ks = new Snapshot(); ks.Machines = l;
                bool old = Painter.Facts(k, false).Cells.Exists(c => c[0] == "CI" && c[1] == "1/1 up \u00b7 1 busy at 21:40")
                    && Painter.Totals(ks).Exists(c => c[1] == "1/1 runners online at 21:40");
                k.CiTotal = k.CiOnline = k.CiBusy = 0; k.CiBusyNames.Clear();
                Collector.MergeRunners(l, rs);
                return old && Painter.Totals(ks).Exists(c => c[1] == "1/1 runners online");
            });
            check("the last good runner list outlives a restart while calls are short, a failed read and a part read, with its time; over 60 min old it is dropped and the checks are unknown", delegate
            {
                string file = Path.Combine(Path.GetTempPath(), "mw-runners-test-" + Guid.NewGuid().ToString("N") + ".json");
                string[] src = { "one", "two" }; string two = "good"; Machine a = null; List<string> got = new List<string>();
                Func<string, string, ProcResult> ask = delegate(string call, string etag)
                {
                    bool first = call.StartsWith("one/", StringComparison.Ordinal);
                    if (two == "down" || !first && two == "fails") return new ProcResult { Exit = 1 };
                    return new ProcResult { Exit = 0, Out = "{\"total_count\":1,\"runners\":[{\"name\":\"" + (first ? "atlas-1" : "iris-1") + "\",\"status\":\"online\",\"busy\":" + (two == "busy" ? "true" : "false") + "}]}" };
                };
                // One round of a widget: what Iris's row says about its checks, then the CI line.
                Action<RunnerLists, bool, double, string> round = delegate(RunnerLists rl, bool low, double min, string want)
                {
                    DateTimeOffset at = now.AddMinutes(min);
                    a = new Machine { Name = "Iris", Kind = "unix", ProbeOk = true, RunningJobs = 0, Runners = new string[] { "iris-" }, Score = new DayScore { Value = 71 } };
                    object[] rs = rl.Read(src, low ? now.AddMinutes(200) : (DateTimeOffset?)null, at, ask);
                    if (rs != null) Collector.MergeRunners(new List<Machine> { a }, rs, rl.KeptAt, rl.Part);
                    Rules.Classify(a, at);
                    string is_ = Rules.Word(a) + " " + a.Score.Value + ": " + a.Reason + " | " + Painter.Facts(a, false).Cells.Find(c => c[0] == "CI")[1];
                    if (is_ != want) got.Add((got.Count + 1) + ". at +" + min + " min: " + is_);
                };
                const string none = "idle 71: no running job or CI check | 1/1 up \u00b7 0 busy", kept = "idle 71: no running job, 0 runners busy at 06:00 | 1/1 up \u00b7 0 busy at ", lost = "idle 71: no running job, CI checks unknown | unknown";
                try
                {
                    RunnerLists w = new RunnerLists(file);
                    round(w, true, 0, lost);                                     // short from the start: nothing to show yet
                    round(w, false, 0, none);
                    round(w, true, 5, kept + "06:00");                           // short
                    round(new RunnerLists(file), true, 10, kept + "06:00");      // short after a restart
                    two = "down"; round(w, false, 15, kept + "06:00");           // a failed read
                    round(new RunnerLists(file), false, 20, kept + "06:00");     // a failed read after a restart
                    two = "fails"; round(w, false, 25, lost);                    // 1 of 2 lists fails: the other is of now, this row's is not known
                    two = "down"; round(w, false, 30, kept + "06:00");           // and the good one is still there
                    round(new RunnerLists(file), true, 60, kept + "06:00");
                    round(w, true, 61, lost);                                    // too old
                    round(new RunnerLists(file), true, 61, lost);
                    two = "busy"; round(w, false, 70, "working 71:  | 1/1 up \u00b7 1 busy");   // calls back
                    round(new RunnerLists(file), true, 40, lost);                // a time that is still to come is not believed
                    src = new string[] { "three" }; round(new RunnerLists(file), true, 75, lost);   // another list than config.json names now
                    foreach (string bad in new string[] { "{\"one/act", "[]", "{\"two/actions/runners?per_page=100\":7}" })
                    { src = new string[] { "one", "two" }; File.WriteAllText(file, bad); round(new RunnerLists(file), true, 5, lost); }
                    two = "good"; round(new RunnerLists(file), false, 80, none);
                }
                finally { if (File.Exists(file)) File.Delete(file); }
                if (got.Count > 0) throw new Exception(string.Join(" ; ", got.ToArray()));
                return true;
            });
            check("an unchanged runner list (HTTP 304, which costs no call) counts as read now, and gh's headers are not part of the list", delegate
            {
                string file = Path.Combine(Path.GetTempPath(), "mw-runners-test-" + Guid.NewGuid().ToString("N") + ".json"), tag = "W/\"0a1b\""; List<string> sent = new List<string>();
                Func<string, string, ProcResult> ask = delegate(string call, string etag)
                {
                    sent.Add(etag);
                    return etag == tag ? new ProcResult { Exit = 1, Out = "HTTP/2.0 304 Not Modified\nEtag: \"0a1b\"\r\n\r\n", Err = "gh: HTTP 304" }
                        : new ProcResult { Exit = 0, Out = "HTTP/2.0 200 OK\nContent-Type: application/json\r\nEtag: " + tag + "\r\n\r\n{\"total_count\":1,\"runners\":[{\"name\":\"iris-1\",\"status\":\"online\",\"busy\":true}]}" };
                };
                try
                {
                    string[] src = { "one" }; bool ok = true;
                    foreach (int min in new int[] { 0, 50, 100 })   // the 3rd after a restart
                    {
                        RunnerLists w = new RunnerLists(file); object[] rs = w.Read(src, null, now.AddMinutes(min), ask);
                        ok &= rs != null && rs.Length == 1 && J.Str(J.Get(rs[0], "name")) == "iris-1" && J.Bool(J.Get(rs[0], "busy")) == true && !w.KeptAt.HasValue && !w.Part;
                    }
                    RunnerLists low = new RunnerLists(file);
                    return ok && string.Join(",", sent.ToArray()) == "," + tag + "," + tag && low.Read(src, now.AddMinutes(200), now.AddMinutes(150), ask) != null && low.KeptAt == UsageInfo.Clock(now.AddMinutes(100)) && sent.Count == 3
                        && RunnerLists.GhArgs("orgs/example-org/x", tag) == "api -i \"orgs/example-org/x\" -H \"If-None-Match: W/\\\"0a1b\\\"\"" && RunnerLists.GhArgs("orgs/example-org/x", "\" & calc") == "api -i \"orgs/example-org/x\"";
                }
                finally { if (File.Exists(file)) File.Delete(file); }
            });
            check("an answer of GitHub that the hourly calls are used up counts as short calls until its reset time; any other refusal does not", delegate
            {
                Func<string, string, DateTimeOffset?> until = delegate(string left, string reset)
                {
                    RunnerLists w = new RunnerLists(Path.Combine(Path.GetTempPath(), "mw-runners-test-none.json"));
                    object[] rs = w.Read(new string[] { "one", "two" }, null, now, delegate { return new ProcResult { Exit = 1, Out = "HTTP/2.0 403 Forbidden\nX-Ratelimit-Remaining: " + left + "\r\nX-Ratelimit-Reset: " + reset + "\r\n\r\n{\"message\":\"no\"}" }; });
                    return rs == null ? w.ShortUntil : DateTimeOffset.MaxValue;
                };
                long at = now.AddMinutes(20).ToUnixTimeSeconds();
                return until("0", at.ToString(CultureInfo.InvariantCulture)) == now.AddMinutes(20) && !until("4000", at.ToString(CultureInfo.InvariantCulture)).HasValue
                    && !until("0", (at - 3600).ToString(CultureInfo.InvariantCulture)).HasValue && !until("0", "soon").HasValue;
            });
            check("while GitHub's hourly calls are short the card and the title say so with the time they are back, never that gh is signed out when it was signed in", delegate
            {
                Func<bool, int?, string> gh = delegate(bool low, int? before)
                {
                    Machine a = new Machine { Name = "Atlas", Kind = "unix", ProbeOk = true, RunningJobs = 0, GhExit = 1 };
                    if (low) Rules.SignInWhileShort(a, before.HasValue ? new Machine { GhExit = before } : null);
                    Rules.Classify(a, now);
                    return string.Join("; ", a.Problems.ToArray()) + "|" + Painter.GhLine(a);
                };
                Snapshot x = ShortSample(), y = Sample(); string say = "GitHub's hourly calls are short until 06:20: runners as of 05:38";
                Func<Snapshot, string> alerts = v => string.Join("|", Painter.CardRows(v, new int[] { 9, 9, 9, 9 }, false, null, null, false, -1, false, v.At, "").FindAll(r => r.Kind == "alert").ConvertAll(r => r.Left).ToArray());
                Snapshot z = ShortSample(); foreach (Machine m in z.Machines) { m.CiKnown = false; m.CiAt = null; }
                return gh(true, 0) == "|gh: signed in" && gh(true, null) == "|gh: not checked yet"
                    && gh(true, 1) == "GitHub CLI (gh) is signed out|gh: signed out" && gh(false, 0) == "GitHub CLI (gh) is signed out|gh: signed out"
                    && alerts(x).Contains(say) && DetailsForm.Caption(x, false, x.At).Contains(" \u00b7 " + say) && alerts(z).Contains("GitHub's hourly calls are short until 06:20: CI checks unknown")
                    && !alerts(y).Contains("GitHub") && !DetailsForm.Caption(y, false, y.At).Contains("GitHub")
                    && Collector.PauseEnd("{\"remaining\":0,\"reset\":2000}", 1000) == DateTimeOffset.FromUnixTimeSeconds(2000) && !Collector.PauseEnd("{\"remaining\":4000,\"reset\":2000}", 1000).HasValue;
            });
            check("the warning that GitHub's hourly calls are short takes no room from the machines: every tile shows the same with it as without it, and the warning stands whole", delegate
            {
                List<string> got = new List<string>(); Snapshot pcs = Sample7(true); pcs.Register = SampleGrouped(false).Register;   // 6 PCs and 1 tablet
                foreach (KeyValuePair<string, Snapshot> set in new Dictionary<string, Snapshot> { { "4 machines", Sample() }, { "7 machines", Sample7(true) }, { "6 PCs and 1 tablet", pcs }, { "grouped", SampleGrouped(true) } })
                    foreach (string how in new string[] { "short", "old" })
                    {
                        Snapshot x = ShortSample(set.Value, how); DateTimeOffset? until = x.CallsShortUntil;
                        foreach (int[] z in new int[][] { new int[] { 1920, 1080, 992, 100 }, new int[] { 1920, 1080, 948, 150 }, new int[] { 1080, 1920, 1848, 150 }, new int[] { 1080, 1920, 1824, 200 } })
                            foreach (bool closed in new bool[] { true, false })
                            {
                                float sc = z[3] / 100f, k = sc * Painter.CardZoom; int w = Painter.CardWidth(z[0], z[0], sc), h = Painter.CardHeight(z[1], z[2], sc); string[] said = new string[2];
                                for (int i = 0; i < 2; i++)
                                {
                                    x.CallsShortUntil = i == 0 ? null : until; Rectangle btn; Painter.CardFit fit;
                                    bool[] open = closed ? new bool[x.Machines.Count] : Painter.OpenToFit(x, false, k, w, h, -1, false, x.At, "", null);
                                    using (Bitmap b = Painter.Card(x, false, true, k, w, h, -1, false, x.At, "", open, out btn, out fit)) { }
                                    said[i] = string.Join("\n", fit.Rows.GetRange(0, fit.Rows.FindLastIndex(r => r.Kind == "tend")).ConvertAll(r => r.Kind + " " + r.Left + " " + r.Right + " " + string.Join(" ", r.More.ToArray()) + " " + r.Wrap).ToArray())
                                        + "\n" + string.Join(" ", Array.ConvertAll(fit.TileRects, t => t.ToString())) + "\ncut: " + string.Join(", ", fit.Cuts.ToArray()) + (fit.Height > h && z[0] == 1920 ? "\nTOO TALL" + i : "");
                                    Painter.Part say = fit.Parts.Find(p => p.Kind == "alert"), foot = fit.Parts.Find(p => p.Kind == "foot");   // a narrow card may shorten the warning, the narrowest does
                                    if (i == 0 ? say != null : say == null || say.Text != Painter.CallsShort(x) || say.Cut && z[0] == 1920 || !say.Cut && z[3] == 200 || !foot.Text.StartsWith("Updated 06:00", StringComparison.Ordinal) || foot.Rect.Width == 0 && z[0] == 1920 || foot.Rect.Right > say.Rect.X || say.Rect.Right > w || say.Rect.Bottom > Math.Max(h, fit.Height)) got.Add("warning: " + set.Key + " " + how + " " + z[0] + " at " + z[3] + "%: " + (say == null ? "none" : say.Rect + (say.Cut ? " cut" : "")) + ", foot " + (foot == null ? "none" : foot.Rect + "") + ", card " + w + "x" + h + " needs " + fit.Height);
                                }
                                if (said[0] != said[1]) got.Add(set.Key + " " + how + " " + z[0] + " at " + z[3] + "% " + (closed ? "closed" : "open"));
                            }
                    }
                if (got.Count > 0) throw new Exception(string.Join(" ; ", got.ToArray()));
                return true;
            });
            check("the busy runners of a kept list have the time of the list in front of their names; those read now have none", delegate
            {
                Func<Snapshot, string> busy = v => string.Join("|", Painter.CardRows(v, new int[] { 9, 9, 9, 9 }, false, null, null, false, -1, false, v.At, "").FindAll(r => r.Left.StartsWith("Busy runners", StringComparison.Ordinal)).ConvertAll(r => r.Left).ToArray());
                string got = busy(ShortSample()) + " / " + busy(ShortSample(Sample(), "failed")) + " / " + busy(ShortSample(Sample(), "old")) + " / " + busy(Sample());
                if (got != "Busy runners at 05:38: atlas-1 / Busy runners at 05:38: atlas-1 /  / Busy runners: runner-1") throw new Exception(got);
                return true;
            });
            check("a row with a kept runner list says what the list had, with its time, and stays idle; only a dropped list is \"CI checks unknown\"", delegate
            {
                List<string> got = new List<string>(); Snapshot pcs = Sample7(true); pcs.Register = SampleGrouped(false).Register;
                foreach (string how in new string[] { "short", "failed", "old" })
                    foreach (Snapshot fleet in new Snapshot[] { Sample(), Sample7(true), pcs })
                    {
                        Snapshot x = ShortSample(fleet, how); Machine iris = Named(x.Machines, "Iris"), atlas = Named(x.Machines, "Atlas");
                        string want = how == "old" ? "CI checks unknown" : "0 runners busy at 05:38", where = how + ", " + x.Machines.Count + (x.Register != null ? " grouped" : "") + ": ";
                        if (iris.Level != "yellow" || iris.Reason != "no running job, " + want) got.Add(where + iris.Level + " " + iris.Reason);
                        foreach (float sc in new float[] { 1f, 1.5f })
                        {
                            int w = Painter.CardWidth(1920, 1920, sc), h = Painter.CardHeight(1080, sc == 1f ? 992 : 948, sc); float k = sc * Painter.CardZoom; Rectangle btn; Painter.CardFit fit;
                            using (Bitmap b = Painter.Card(x, false, true, k, w, h, -1, false, x.At, "", Painter.OpenToFit(x, false, k, w, h, -1, false, x.At, "", null), out btn, out fit)) { }
                            int from = fit.Rows.FindIndex(r => r.Kind == "tstart" && r.M == iris); List<Row> tile = fit.Rows.GetRange(from, fit.Rows.FindIndex(from, r => r.Kind == "tend") - from);
                            if (!tile.Exists(r => r.Kind == "text" && r.Left.Contains(want)) || fit.Parts.Exists(p => p.M == iris && p.Cut && p.Text.Contains(want))) got.Add(where + "not whole on the card at " + sc * 100 + "%");
                            if (!string.Join(" ", Cards(x, sc, 1920, 1008).Said[x.Machines.IndexOf(iris)].ToArray()).Contains(want)) got.Add(where + "not in the details at " + sc * 100 + "%");
                            if (how != "old" && fit.Rows.Exists(r => r.Left.IndexOf("CI checks unknown", StringComparison.OrdinalIgnoreCase) >= 0)) got.Add(where + "the card says unknown at " + sc * 100 + "%");
                        }
                        // Its list had 1 busy runner: with no job of its own the old list does not make it green.
                        atlas.RunningJobs = 0; atlas.Headless = 0; Rules.Classify(atlas, x.At);
                        if (atlas.Level != "yellow" || atlas.Reason != "no running job, " + (how == "old" ? want : "1 runner busy at 05:38")) got.Add(where + "Atlas " + atlas.Level + " " + atlas.Reason);
                    }
                if (got.Count > 0) throw new Exception(string.Join(" ; ", got.ToArray()));
                return true;
            });
            check("a runner list that did not answer or is longer than 1 page, or a busy runner that went offline, leaves the checks unknown; a busy runner online still counts", delegate
            {
                Func<string, string> list = names => "{\"total_count\":" + (names == "long" ? 101 : 1) + ",\"runners\":[{\"name\":\"" + names + "-1\",\"status\":\"" + (names == "lost" ? "offline" : "online") + "\",\"busy\":" + (names == "busy" || names == "lost" ? "true" : "false") + "}]}";
                Func<string, string, string> row = delegate(string one, string two)
                {
                    bool part; Machine a = new Machine { Name = "Atlas", Kind = "unix", ProbeOk = true, RunningJobs = 0, Runners = new string[] { "idle-", "busy-", "long-", "lost-" } };
                    object[] rs = Collector.ReadRunners(new string[] { "one", "two" }, delegate(string call)
                    {
                        string say = call.StartsWith("one/", StringComparison.Ordinal) ? one : two;
                        return say == "fails" ? new ProcResult { Exit = 1 } : new ProcResult { Exit = 0, Out = say == "odd" ? "{\"message\":\"moved\"}" : list(say) };
                    }, out part);
                    if (rs != null) Collector.MergeRunners(new List<Machine> { a }, rs, null, part);
                    Rules.Classify(a, now);
                    return Rules.Word(a) + ": " + a.Reason;
                };
                string none = "idle: no running job or CI check", unknown = "idle: no running job, CI checks unknown";
                return row("idle", "idle") == none && row("idle", "fails") == unknown && row("odd", "idle") == unknown && row("long", "idle") == unknown
                    && row("fails", "fails") == unknown && row("fails", "busy") == "working: "
                    && row("lost", "idle") == unknown && row("lost", "busy") == "working: ";
            });
            check("plan feed: a draft and a cooling machine are read from a fresh feed only, and a missing one says nothing", delegate
            {
                Func<string, double, string> row = delegate(string more, double age)
                {
                    Machine a = new Machine { Name = "Atlas", Kind = "android", Via = "Forge", ProbeOk = true };
                    PlanFeed.Apply(new List<Machine> { a }, PlanFeed.Parse("{\"schema\":1,\"generatedAt\":\"" + now.AddMinutes(-age).ToString("o") + "\",\"machines\":[{\"id\":\"atlas\",\"jobs\":[]" + more + "}]}"), now);
                    Rules.Classify(a, now);
                    return Rules.Word(a) + ": " + a.Reason;
                };
                string none = "idle: no running job";
                return row("", 1) == none && row(",\"lastDraftAt\":null,\"cooling\":false", 1) == none
                    && row(",\"lastDraftAt\":\"2026-11-22T05:50:00-06:00\"", 1) == "working: "
                    && row(",\"lastDraftAt\":\"2026-11-22T05:44:00-06:00\"", 1) == "idle: no running job or new plan draft"
                    && row(",\"lastDraftAt\":\"yesterday\"", 1) == "idle: no running job, plan drafts unknown"
                    && row(",\"cooling\":true,\"nextCheckAt\":\"2026-11-22T06:20:00-06:00\"", 1) == "idle: cooling, next check at 06:20"
                    && row(",\"cooling\":true", 1) == "idle: cooling"
                    && row(",\"lastDraftAt\":\"2026-11-22T05:50:00-06:00\",\"cooling\":true", 20) == "no data: plan data is 20 min old";
            });
            check("an idle machine's reason is on its open and closed tile, in the extended view, the list and its search; no other state has one", delegate
            {
                Snapshot x = Sample(); Machine iris = Named(x.Machines, "Iris"); string why = iris.Reason, big = why.Length == 0 ? "?" : char.ToUpperInvariant(why[0]) + why.Substring(1);
                bool tiles = true;
                foreach (bool open in new bool[] { true, false })
                    tiles &= Painter.CardRows(x, new int[] { 9, 9, 9, 9 }, false, null, x.Machines.ConvertAll(m => open).ToArray(), false, -1, false, x.At, "").FindAll(r => r.Kind == "text" && r.Left == big).Count == 1;
                return why.Length > 0 && tiles && Cards(x, 1f, 1400, 900).Said[x.Machines.IndexOf(iris)].Contains("Idle · " + why + " · seen 9 min ago")
                    && MachineFilter.Cells(iris, x.At)[1] == "idle · " + why && MachineFilter.Apply(x.Machines, why, "", "", "name").Count == 1
                    && x.Machines.TrueForAll(m => (m.Level == "yellow") == (m.Reason.Length > 0));
            });
            check("header totals: 1 working, 1 idle, 1 offline, 1 not checked yet, 4/4 runners online, 3 jobs running", delegate
            {
                List<string> t = new List<string>();
                foreach (string[] c in Painter.Totals(Sample())) t.Add(c[1] + "/" + c[2]);
                return string.Join("|", t.ToArray()) == "1 working/green|1 idle/yellow|1 offline/red|1 not checked yet/muted|4/4 runners online/green|3 jobs running/green|1 claude -p run/green";
            });
            check("tile shows every disk, Docker, CI and the 5-hour limit", delegate
            {
                Snapshot x = HeavySample(); Painter.CardFit fit = Painter.Fit(x, false, 1f, 1280, 1252, -1, false, x.At, "");
                bool disk3 = false, docker = false, ci = false, lims = false;
                foreach (Row r in fit.Rows)
                {
                    if (r.M != x.Machines[0]) continue;
                    if (r.Kind == "bars") foreach (string[] c in r.Cells) if (c[0] == "Disk 3") disk3 = true;
                    if (r.Kind == "kv") foreach (string[] c in r.Cells) { if (c[0] == "Docker" && c[1] == "5 up") docker = true; if (c[0] == "CI" && c[1] == "4/4 up · 1 busy") ci = true; }
                    if (r.Kind == "lims" && r.Cells.Count == 1) lims = true;
                }
                return disk3 && docker && ci && lims;
            });
            foreach (bool dk in new bool[] { true, false })
            {
                bool d2 = dk;
                check("text contrast is at least 4.5:1 on tiles and the card (" + (dk ? "dark" : "light") + ")", delegate
                {
                    Color[] bgs = { Palette.Tile(d2), Palette.TileTop(d2), Palette.TileBottom(d2), Palette.CardTop(d2), Palette.CardBottom(d2) };
                    Color[] fgs = { Palette.Text(d2), Palette.Muted(d2), Palette.Ink("green", d2), Palette.Ink("yellow", d2), Palette.Ink("red", d2), Palette.Link(d2) };
                    foreach (Color bg in bgs) foreach (Color fg in fgs) if (Palette.Contrast(fg, bg) < 4.5) return false;
                    // The extended view's cards start a fifth down the tile's gradient.
                    Color high = Palette.Over(Palette.Alpha(Palette.TileBottom(d2), 51), Palette.TileTop(d2));
                    foreach (string lv in new string[] { "green", "yellow", "red" }) if (Palette.Contrast(Palette.DayInk(lv, d2), high) < 4.5) return false;
                    // State ink (and sub text) on every tinted surface it is drawn on: header and head chips (over the
                    // tile's state wash), facts panels, limits panels at their strongest end, problem bands.
                    foreach (string lv in new string[] { "green", "yellow", "red", "link", "muted" })
                    {
                        bool state = lv == "green" || lv == "yellow" || lv == "red";
                        Color dot = state ? Palette.Surface(lv, d2) : Palette.ChipColor(lv, d2), tile = Palette.TileTop(d2);
                        int tt = Palette.TextTint(d2);
                        // Only state colours wash a tile's head; link and grey chips sit on the plain card.
                        Color wash = state ? Palette.Over(Palette.Alpha(dot, Palette.Wash(lv, d2)), tile) : tile;
                        Color[] tints = {
                            Palette.Over(Palette.Alpha(dot, Palette.HeaderWash(d2)), Palette.CardTop(d2)),
                            Palette.Over(Palette.Alpha(dot, tt), Palette.CardTop(d2)),
                            Palette.Over(Palette.Alpha(dot, tt), wash),
                            Palette.Over(Palette.Alpha(dot, tt), tile),
                            Palette.Over(Palette.Alpha(dot, tt), Palette.TileBottom(d2)),
                            Palette.Over(Palette.Alpha(dot, Palette.PanelTint(d2)), tile) };
                        foreach (Color t in tints) if (Palette.Contrast(Palette.Ink(lv, d2), t) < 4.5 || Palette.Contrast(Palette.Muted(d2), t) < 4.5) return false;
                    }
                    return true;
                });
            }
            foreach (bool dk in new bool[] { true, false })
            {
                bool d2 = dk;
                // The pill's "–" chip (issue 162) on the pill and on an offline cell's slate wash at its strongest: the
                // outline at least 3:1 against what is around it, the dash at least 4.5:1 on the chip's fill.
                check("the pill's \u2013 score chip has 3:1 edge and 4.5:1 dash contrast (" + (dk ? "dark" : "light") + ")", delegate
                {
                    foreach (Color pill in new Color[] { Palette.PillTop(d2), Palette.PillBottom(d2) })
                        foreach (string lv in new string[] { "red", "yellow", "green" })
                        {
                            Color bg = Palette.Over(Palette.Alpha(Palette.Surface(lv, d2), Palette.Tint(lv, d2)), pill);
                            Color fill = Palette.Over(Palette.NoScoreFill(d2), bg);
                            if (Palette.Contrast(Palette.NoScoreEdge(d2), bg) < 3 || Palette.Contrast(Palette.Text(d2), fill) < 4.5) return false;
                        }
                    return true;
                });
            }
            foreach (bool dk in new bool[] { true, false })
            {
                bool d2 = dk;
                check("no pink, magenta or rose in the card palette (" + (dk ? "dark" : "light") + ")", delegate
                {
                    foreach (Color c in Palette.All(d2)) if (Palette.PinkOrMagenta(c)) return false;
                    foreach (string lv in new string[] { "green", "yellow", "red" })
                    {
                        // Each state's surface tint over the tile, at every strength the card draws it.
                        foreach (int a in new int[] { Palette.Wash(lv, d2), Palette.TextTint(d2), Palette.PanelTint(d2), Palette.HeaderWash(d2) })
                            if (Palette.PinkOrMagenta(Palette.Over(Palette.Alpha(Palette.Surface(lv, d2), a), Palette.TileTop(d2)))) return false;
                    }
                    // The rule's own probes: rose and magenta are caught, the state red and the link blue are not.
                    return Palette.PinkOrMagenta(Color.FromArgb(244, 114, 182)) && Palette.PinkOrMagenta(Color.FromArgb(217, 70, 239))
                        && !Palette.PinkOrMagenta(Palette.Dot("red")) && !Palette.PinkOrMagenta(Palette.Link(d2));
                });
                check("every row keeps its state and score, its tooltip the rest (" + (dk ? "dark" : "light") + ")", delegate
                {
                    Snapshot rows = SampleRows(true, false, true, 0); Rectangle rb; Painter.CardFit rf;
                    using (Bitmap b = RowCard(rows, 1280, 720, dk ? 1f : 1.5f, out rb, out rf)) return RowFaults(rows, rf.Parts, rf.TileRects, (dk ? 1f : 1.5f) * Painter.CardZoom) == "scores missing none, parts over each other none, cut without a tooltip none";
                });
                check("red never tints a surface (" + (dk ? "dark" : "light") + ")", delegate
                {
                    Color r = Palette.Surface("red", d2);
                    return r.GetSaturation() < 0.25f && Palette.Surface("green", d2) == Palette.Dot("green") && Palette.Surface("yellow", d2) == Palette.Dot("yellow");
                });
            }
            check("no card text below 11 pt (14.67 px)", delegate { foreach (float px in Painter.FontPx()) if (px < 14.6f) return false; return true; });
            check("the hero verdict names who is offline, who is not checked yet and who needs a look", delegate
            {
                string[] v = Painter.Verdict(s);
                Snapshot ok = Sample(); foreach (Machine m in ok.Machines) { m.Level = "green"; m.ProbeOk = true; m.Problems.Clear(); }
                string[] v2 = Painter.Verdict(ok);
                return v[0] == "Selene offline · Nyx not checked yet · Iris needs a look" && v[1] == "red" && v2[1] == "green" && v2[0].StartsWith("All ");
            });
            check("extended view draws", delegate { using (Bitmap b = DayCards(s, false, 1f, 880, 600)) return b.Width == 880 && b.Height > 600; });
            foreach (bool dk in new bool[] { true, false })
            {
                bool d2 = dk;
                // Red and amber stay on marks, bars, outlines and words: they never tint a card's surface (before the fix,
                // the old view's dark laptop picture had about 14,000 pink surface pixels).
                check("Show more details fills no surface with pink, failed jobs and offline machines included (" + (dk ? "dark" : "light") + ")", delegate
                {
                    using (Bitmap b = DayCards(s, d2, 1.25f, 1920, 1080)) return Palette.PinkSurfacePixels(b) == 0;
                });
                // The same drawn-pixel rule on the hover card and the pill, which share the state colours.
                check("the hover card and pill fill no surface with pink (" + (dk ? "dark" : "light") + ")", delegate
                {
                    using (Bitmap c = Painter.Card(s, false, d2, 1.25f, 1128)) using (Bitmap p = Painter.Pill(s.Machines, d2, 1.25f, false))
                        return Palette.PinkSurfacePixels(c) == 0 && Palette.PinkSurfacePixels(p) == 0;
                });
            }
            check("menu matches its labels", delegate
            {
                Widget.MenuHandlers h = new Widget.MenuHandlers();
                using (ContextMenuStrip m = Widget.BuildMenu(true, 1f, h)) return m.Items.Count == Widget.BuildLabels(h).Count;
            });
            check("first-run pill with a score token has the score row, so the first scores keep its width", delegate
            {
                Snapshot f = Widget.Placeholder(true); Snapshot g = Sample();
                return Painter.LayOut(f.Machines, 1f).Scored && Painter.LayOut(f.Machines, 1f).W == Painter.LayOut(g.Machines, 1f).W && f.Machines[0].Score != null && !f.Machines[0].Score.Value.HasValue;
            });
            check("first-run state", delegate { Snapshot f = Widget.Placeholder(); return f.Machines[0].Level == "yellow" && f.Machines[1].Level == "red"; });
            bool hs1, hs2, hs3;
            check("click toggle: a click opens a closed card, closes it on the same pill, moves it to another pill", delegate {
                return Painter.ClickOpensCard(false, true) && !Painter.ClickOpensCard(true, true) && Painter.ClickOpensCard(true, false);
            });
            check("hang guard: restarts only after 2 stale checks in a row; a stale stamp right after sleep alone never does", delegate {
                return !HangGuard.Decide(150, false, out hs1) && hs1 && HangGuard.Decide(180, true, out hs2) && hs2 && !HangGuard.Decide(5, true, out hs3) && !hs3;
            });
            check("machines register groups PC, tablet and phone in order with counts, omits empty groups and puts unknown devices last without guessing", delegate
            {
                Snapshot gs = SampleGrouped(true);
                List<Machine> shuffled = new List<Machine>();
                shuffled.Add(Named(gs.Machines, "Lyra")); shuffled.Add(Named(gs.Machines, "Rhea")); shuffled.Add(Named(gs.Machines, "Echo"));
                foreach (Machine m in gs.Machines) if (!shuffled.Contains(m)) shuffled.Add(m);
                List<DeviceGroup> groups = DeviceRegister.Group(shuffled, gs.Register);
                List<string> heads = groups.ConvertAll(delegate(DeviceGroup dg) { return dg.Heading; });
                // Empty group omitted: remove the tablet -> only PC, Phone, Not in the register.
                List<Machine> noTab = shuffled.FindAll(delegate(Machine m) { return m.Name != "Echo"; });
                List<string> headsNoTab = DeviceRegister.Group(noTab, gs.Register).ConvertAll(delegate(DeviceGroup dg) { return dg.Heading; });
                // Unknown Android device is never guessed as tablet or phone.
                Machine unkAndroid = new Machine { Name = "Vega", Code = "VG", Kind = "android", Os = "Android 16" };
                // Former-name lookup matches Atlas via Kronos.
                DeviceRegister formerReg = DeviceRegister.Parse("{\"kinds\":[\"PC\",\"tablet\",\"phone\"],\"devices\":[{\"name\":\"Kronos\",\"kind\":\"PC\"}]}");
                return string.Join("|", heads.ToArray()) == "PC 5|Tablet 1|Phone 1|Not in the register 1"
                    && string.Join("|", headsNoTab.ToArray()) == "PC 5|Phone 1|Not in the register 1"
                    && gs.Register.KindOf(Named(gs.Machines, "Rhea")) == ""
                    && gs.Register.KindOf(unkAndroid) == ""
                    && formerReg != null && formerReg.KindOf(Named(gs.Machines, "Atlas")) == "PC";
            });
            check("machines register keeps the last good copy on disk and in memory when unreadable or invalid", delegate
            {
                string tmp = Path.Combine(Path.GetTempPath(), "mw-reg-test-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    string goodJson = "{\"kinds\":[\"PC\",\"tablet\",\"phone\"],\"devices\":[{\"name\":\"Atlas\",\"kind\":\"PC\"},{\"name\":\"Echo\",\"kind\":\"tablet\"}]}";
                    DeviceRegister good = DeviceRegister.Update(null, goodJson, tmp);
                    DeviceRegister fromDisk = DeviceRegister.LoadCache(tmp);
                    DeviceRegister afterNull = DeviceRegister.Update(good, null, tmp);
                    DeviceRegister afterBad = DeviceRegister.Update(good, "{not json", tmp);
                    DeviceRegister afterNoList = DeviceRegister.Update(good, "{\"kinds\":[\"PC\"]}", tmp);
                    DeviceRegister stillOnDisk = DeviceRegister.LoadCache(tmp);
                    MachineConfig okCfg = MachineConfig.Parse("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"registerUrl\":\"https://example.com/machines.json\",\"registerPath\":\"~/machines.json\"}");
                    bool badUrl = false, badPath = false;
                    try { MachineConfig.Parse("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"registerUrl\":\"http://example.com/machines.json\"}"); } catch (FormatException) { badUrl = true; }
                    try { MachineConfig.Parse("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"registerPath\":\"~/bad\\npath.json\"}"); } catch (FormatException) { badPath = true; }
                    return good != null && fromDisk != null && fromDisk.KindOf("Echo") == "tablet"
                        && ReferenceEquals(afterNull, good) && ReferenceEquals(afterBad, good) && ReferenceEquals(afterNoList, good)
                        && stillOnDisk != null && stillOnDisk.KindOf("Atlas") == "PC" && stillOnDisk.KindOf("Echo") == "tablet"
                        && okCfg.RegisterUrl == "https://example.com/machines.json" && okCfg.RegisterPath == "~/machines.json"
                        && badUrl && badPath;
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            });
            check("grouped hover card and extended view show group headings with no cut text at widget sizes", delegate
            {
                Snapshot gs = SampleGrouped(true);
                string want = "PC 5|Tablet 1|Phone 1|Not in the register 1";
                float[][] cardSizes = new float[][] { new float[] { 1.25f, 1536, 960, 1536, 872 }, new float[] { 1.5f, 1280, 720, 1280, 632 }, new float[] { 1f, 2560, 1440, 2560, 1352 } };
                foreach (float[] cs in cardSizes)
                {
                    float sc = cs[0];
                    int cw = Painter.CardWidth((int)Math.Round(cs[1] * sc), (int)Math.Round(cs[3] * sc), sc);
                    int ch = Painter.CardHeight((int)Math.Round(cs[2] * sc), (int)Math.Round(cs[4] * sc), sc);
                    float z = sc * Painter.CardZoom;
                    bool[] open = Painter.OpenToFit(gs, false, z, cw, ch, -1, false, gs.At, "", null);
                    Rectangle btn; Painter.CardFit fit;
                    using (Bitmap bmp = Painter.Card(gs, false, true, z, cw, ch, -1, false, gs.At, "", open, out btn, out fit))
                    {
                        if (bmp.Width != cw || bmp.Height != ch || fit.Height > ch || fit.Cuts.Count > 0) return false;
                        if (btn.IsEmpty || btn.Bottom > ch) return false;
                        if (string.Join("|", fit.GroupHeadings.ToArray()) != want) return false;
                        if (fit.TileRects.Length != gs.Machines.Count) return false;
                        foreach (Rectangle tr in fit.TileRects) if (tr.Width <= 0 || tr.Height <= 0 || tr.Bottom > btn.Top) return false;
                    }
                }
                foreach (float[] ds in new float[][] { new float[] { 1.25f, 1920, 1080 }, new float[] { 1f, 2560, 1387 } })
                {
                    Bitmap bmp;
                    DayView v = DayView.Draw(gs, true, ds[0], (int)ds[1], (int)ds[2], null, null, gs.At, out bmp);
                    using (bmp)
                    {
                        if (v.Cuts.Count > 0 || v.Smallest < 14.6f || v.Rects.Length != gs.Machines.Count) return false;
                        if (string.Join("|", v.GroupHeadings.ToArray()) != want) return false;
                        foreach (Rectangle r in v.Rects) if (r.Width <= 0 || r.Height <= 0) return false;
                    }
                }
                return true;
            });
            check("missing score keeps dashboard reason, matches by id, never clamps invalid score to 0/100 and shows no reading with reason in Show more details", delegate
            {
                string body = "{\"machines\":["
                    + "{\"id\":\"echo-id\",\"label\":\"Tablet 1\",\"score\":null,\"reason\":\"Not enough data yet\",\"parts\":[]},"
                    + "{\"id\":\"rhea\",\"label\":\"Rhea\",\"score\":-5,\"parts\":[]},"
                    + "{\"id\":\"forge\",\"label\":\"Forge\",\"score\":150,\"parts\":[]}"
                    + "]}";
                Dictionary<string, DayScore> got = Scores.Parse(body);
                Machine echo = new Machine { Name = "Echo", Code = "EC", Id = "echo-id", Kind = "android", Via = "Atlas", Os = "Android 16", ProbeOk = true };
                Machine rhea = new Machine { Name = "Rhea", Code = "RH", Kind = "win", Os = "Windows 11 Pro", ProbeOk = true };
                Machine forge = new Machine { Name = "Forge", Code = "FG", Kind = "unix", Os = "Ubuntu 22.04", ProbeOk = true };
                List<Machine> ms = new List<Machine> { echo, rhea, forge };
                DateTimeOffset tNow = Sample().At;
                Scores.Apply(ms, true, got, tNow.AddMinutes(-2), "", tNow);
                foreach (Machine m in ms) Rules.Classify(m, tNow);
                Snapshot sn = new Snapshot { Machines = ms, At = tNow, OlympusOk = true };
                Bitmap bmp, narrowBmp;
                DayView dv = DayView.Draw(sn, true, 1f, 2560, 1387, null, null, tNow, out bmp);
                DayView nv = DayView.Draw(Sample(), true, 1f, 700, 700, null, null, tNow, out narrowBmp);
                using (bmp) using (narrowBmp)
                {
                    bool echoLine = dv.Said.Count == 3 && dv.Said[0].Exists(delegate(string t) { return t.IndexOf("score no reading (Not enough data yet)", StringComparison.Ordinal) >= 0; });
                    bool rheaNull = rhea.Score != null && !rhea.Score.Value.HasValue && rhea.Score.Note == "invalid score";
                    bool forgeNull = forge.Score != null && !forge.Score.Value.HasValue && forge.Score.Note == "invalid score";
                    return got != null && echo.Score != null && !echo.Score.Value.HasValue && echo.Score.Note == "Not enough data yet"
                        && Scores.NoReading(new DayScore()) == "no reading" && Scores.NoReading(echo.Score) == "no reading (Not enough data yet)"
                        && rheaNull && forgeNull && echoLine && dv.Cuts.Count == 0 && nv.Cuts.Count == 0;
                }
            });
            check("ssh probes and tablet bridge tunnels set ServerAliveInterval and ServerAliveCountMax so half-open links fail fast", delegate
            {
                string sa = Probes.SshArgs("demo-host");
                string tun = Bridge.Tunnel(new Machine { Name = "Box", Alias = "box" }, new Machine { Name = "Echo", Kind = "android", Via = "Box", BridgePort = 5037 });
                return sa.IndexOf("-o ServerAliveInterval=5 ", StringComparison.Ordinal) >= 0
                    && sa.IndexOf("-o ServerAliveCountMax=2 ", StringComparison.Ordinal) >= 0
                    && tun.IndexOf("-o ServerAliveInterval=5 ", StringComparison.Ordinal) >= 0
                    && tun.IndexOf("-o ServerAliveCountMax=2 ", StringComparison.Ordinal) >= 0;
            });
            check("tablet bridge ignores unterminated power lines, non-uptime integers and malformed FAIL headers, and UnixHardware runs in C locale", delegate
            {
                // Unterminated powered: true line must not mark a truncated tablet answer online.
                Hardware cut = Bridge.Parse("OKAY\n  AC powered: true");
                Machine tab = new Machine { Name = "Echo", Kind = "android", Via = "Atlas" };
                Collector.ApplyTablet(tab, new ProcResult { Out = "OKAY\n  AC powered: true" });
                // Stray integer pair must not be misread as /proc/uptime.
                Hardware stray = Bridge.Parse("OKAY\n1 2\n@@AEND\n");
                // Malformed or truncated FAIL length must return FAIL (refused), not empty (did not answer).
                string failBad, failCut;
                using (MemoryStream to1 = new MemoryStream()) using (MemoryStream fr1 = new MemoryStream(Encoding.ASCII.GetBytes("FAILzzzz"))) failBad = Bridge.Talk(to1, fr1, "echo-tablet:5555");
                using (MemoryStream to2 = new MemoryStream()) using (MemoryStream fr2 = new MemoryStream(Encoding.ASCII.GetBytes("FAIL"))) failCut = Bridge.Talk(to2, fr2, "echo-tablet:5555");
                Machine tabFail = new Machine { Name = "Echo", Kind = "android", Via = "Atlas" };
                Collector.ApplyTablet(tabFail, new ProcResult { Out = failBad });
                // Case-insensitive refusal matching.
                Machine tabCase = new Machine { Name = "Echo", Kind = "android", Via = "Atlas" };
                Collector.ApplyTablet(tabCase, new ProcResult { Out = "FAIL Device 'echo' NOT FOUND" });
                return !cut.OnAc.HasValue && !cut.Any && tab.ProbeOk == false && tab.ProbeError == "its answer was cut off"
                    && !stray.Uptime.HasValue
                    && failBad == "FAIL " && failCut == "FAIL " && tabFail.ProbeError == "the debug bridge on Atlas refused the request"
                    && tabCase.ProbeError == "not connected to the debug bridge on Atlas"
                    && Probes.UnixHardware.IndexOf("LC_ALL=C", StringComparison.Ordinal) >= 0;
            });
            check("pill marks a reachable machine with a problem by a dot without changing pill size or marking offline machines", delegate
            {
                DateTimeOffset tNow = Sample().At;
                Machine ok = new Machine { Name = "Atlas", Code = "AT", Kind = "local", ProbeOk = true, RunningJobs = 1 };
                Machine bad = new Machine { Name = "Atlas", Code = "AT", Kind = "local", ProbeOk = true, RunningJobs = 1 };
                bad.Disks.Add(new double[] { 93, 100 });
                Machine off = new Machine { Name = "Selene", Code = "SE", Kind = "unix", ProbeOk = false, ProbeError = "ssh failed" };
                Rules.Classify(ok, tNow); Rules.Classify(bad, tNow); Rules.Classify(off, tNow);
                if (Painter.HasProblem(ok) || !Painter.HasProblem(bad) || Painter.HasProblem(off)) return false;
                Painter.PillLayout lay = Painter.LayOut(new List<Machine> { bad, off }, 1.25f, false);
                RectangleF dr = Painter.ProblemDotRect(lay, 0, 1.25f, false);
                if (dr.X < lay.NameX[0] + lay.NameWidth[0] || dr.Right > lay.X[0] + lay.Cell[0]) return false;
                List<Machine> lOk = new List<Machine> { ok, off };
                List<Machine> lBad = new List<Machine> { bad, off };
                if (Painter.PillKey(lOk) == Painter.PillKey(lBad)) return false;
                Func<Bitmap, Bitmap, int> diffs = delegate(Bitmap a, Bitmap b)
                {
                    if (a.Width != b.Width || a.Height != b.Height) return -1;
                    int d = 0;
                    for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++) if (a.GetPixel(x, y) != b.GetPixel(x, y)) d++;
                    return d;
                };
                foreach (bool dk in new bool[] { true, false })
                    foreach (bool cmp in new bool[] { false, true })
                        using (Bitmap p0 = Painter.Pill(lOk, dk, 1.25f, false, cmp))
                        using (Bitmap p1 = Painter.Pill(lBad, dk, 1.25f, false, cmp))
                        {
                            if (diffs(p0, p1) <= 0 || Palette.PinkSurfacePixels(p1) > 0) return false;
                        }
                return true;
            });
            check("DayView handles machines with 6+ disks without slot overflow and unseen machines whose State has no separator", delegate
            {
                Snapshot snapMany = Sample();
                snapMany.Machines[0].Disks.Clear();
                for (int d = 0; d < 7; d++) snapMany.Machines[0].Disks.Add(new double[] { 20 + d * 5, 100 });
                snapMany.Machines[1].ProbeOk = null;
                snapMany.Machines[1].State = "offline";
                bool ok = false;
                try
                {
                    Bitmap bm;
                    DayView dv = DayView.Draw(snapMany, true, 1f, 1200, 700, null, null, snapMany.At, out bm);
                    using (bm) ok = bm.Width > 0 && bm.Height > 0 && dv.Rects.Length == snapMany.Machines.Count;
                }
                catch { ok = false; }
                return ok;
            });
            check("snooze uses UsageInfo.ClockZone across DST spring-forward, handles invalid gap times and ignores out-of-range timestamps", delegate
            {
                DateTime preDst = new DateTime(2026, 3, 8, 1, 30, 0);
                long u1h = OfflineAlerts.SnoozeUntil("1h", preDst);
                string end1h = OfflineAlerts.SnoozeEnd(u1h, preDst);
                // Invalid spring-forward gap time (02:30 on 2026-03-08 in US Central) must not throw.
                bool gapOk = false;
                try { long ug = OfflineAlerts.SnoozeUntil("1h", new DateTime(2026, 3, 8, 2, 30, 0)); gapOk = ug > u1h; } catch { }
                // Out-of-range Unix timestamp must return "" instead of throwing.
                string oob = ""; bool oobOk = false;
                try { oob = OfflineAlerts.SnoozeEnd(long.MaxValue, preDst); oobOk = oob == ""; } catch { }
                // MenuHandlers.Snoozed must use the same ClockZone as SnoozeUntil (1 second before/after).
                DateTime eve = new DateTime(2026, 11, 22, 21, 30, 0);
                long uEve = OfflineAlerts.SnoozeUntil("1h", eve);
                Widget.MenuHandlers mhOn = new Widget.MenuHandlers { NowLocal = eve, SnoozeUntil = uEve - 3599 };
                Widget.MenuHandlers mhOff = new Widget.MenuHandlers { NowLocal = eve, SnoozeUntil = uEve - 3601 };
                return end1h == "today 03:30" && gapOk && oobOk && mhOn.Snoozed && !mhOff.Snoozed;
            });
            check("timed-out check kills the whole process tree, leaving no child process running", delegate
            {
                string pidFile = Path.Combine(Path.GetTempPath(), "mw-tree-pid-" + Guid.NewGuid().ToString("N") + ".txt");
                int childPid = 0;
                try
                {
                    ProcResult tr;
                    if (Environment.OSVersion.Platform == PlatformID.Unix)
                    {
                        tr = Proc.Run("/bin/sh", "-c \"sleep 60 & echo $! > '" + pidFile + "'; wait\"", null, 800);
                    }
                    else
                    {
                        string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\powershell.exe");
                        string ping = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ping.exe");
                        string pingB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(ping));
                        string pidB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(pidFile));
                        string script = "$ping = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + pingB64 + "')); "
                            + "$out = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + pidB64 + "')); "
                            + "$psi = New-Object Diagnostics.ProcessStartInfo $ping, '-n 60 127.0.0.1'; "
                            + "$psi.UseShellExecute = $false; $psi.CreateNoWindow = $true; "
                            + "$c = [Diagnostics.Process]::Start($psi); "
                            + "[IO.File]::WriteAllText($out, [string]$c.Id); Start-Sleep -Seconds 60";
                        string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                        tr = Proc.Run(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + enc, null, 5000);
                    }
                    if (!tr.TimedOut || !File.Exists(pidFile)) return false;
                    if (!int.TryParse(File.ReadAllText(pidFile, Encoding.UTF8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out childPid) || childPid <= 0) return false;
                    Stopwatch sw = Stopwatch.StartNew();
                    bool alive = true;
                    while (sw.ElapsedMilliseconds < 2000)
                    {
                        try { using (Process cp = Process.GetProcessById(childPid)) { alive = !cp.HasExited; } }
                        catch { alive = false; }
                        if (!alive) break;
                        Thread.Sleep(50);
                    }
                    return !alive;
                }
                finally
                {
                    if (childPid > 0) try { using (Process cp = Process.GetProcessById(childPid)) if (!cp.HasExited) cp.Kill(); } catch { }
                    try { if (File.Exists(pidFile)) File.Delete(pidFile); } catch { }
                }
            });
            check("89.6% RAM and disk gauges warn yellow like Rules.Classify, impossible heartbeat values stay null, zero-size disks and empty State never crash", delegate
            {
                // 89.6% rounds to "90 %" and triggers a problem; the gauge bar must also warn yellow.
                Machine m89 = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Cpu = 10, MemUsed = 89.6, MemTotal = 100 };
                m89.Disks.Add(new double[] { 89.6, 100 });
                List<Painter.Meter> ms89 = Painter.Meters(m89, true);
                bool warn89 = ms89.Count == 3 && ms89[1].Value == "90 %" && ms89[1].Level == "yellow" && ms89[2].Value == "90 %" && ms89[2].Level == "yellow";
                // Impossible heartbeat numbers stay null ("no reading") instead of negative, >100% or overflowing containers.
                List<Machine> hm = TestFleet();
                Collector.MergeHeartbeats(hm, J.Parse("{\"machines\":[{\"name\":\"Atlas\",\"lastSeenAt\":\"2026-11-22T11:58:00Z\",\"latest\":{\"cpuPercent\":150,\"memUsedBytes\":200,\"memTotalBytes\":100,\"uptimeSeconds\":-5,\"disks\":[{\"usedBytes\":200,\"totalBytes\":100},{\"usedBytes\":-1,\"totalBytes\":100}],\"power\":{\"batteryPercent\":-10},\"docker\":{\"containersRunning\":1e15}}}]}"));
                Machine at = Named(hm, "Atlas");
                bool hbClean = !at.Cpu.HasValue && !at.MemTotal.HasValue && !at.Uptime.HasValue && at.Disks.Count == 0 && !at.Battery.HasValue && !at.Containers.HasValue;
                // Zero-size disk never produces NaN/Infinity in Meters or aborts status.json Save.
                Machine badDisk = new Machine { Name = "Iris", Code = "IR", Kind = "win", State = "" };
                badDisk.Disks.Add(new double[] { 10, 0 });
                List<Painter.Meter> badMeters = Painter.Meters(badDisk, true);
                bool metersSafe = badMeters.Count == 3 && !badMeters[2].Pct.HasValue;
                string tmp = Path.Combine(Path.GetTempPath(), "mw-save-test-" + Guid.NewGuid().ToString("N") + ".json");
                bool savedOk = false, daySafe = false;
                try
                {
                    Snapshot badSnap = new Snapshot { At = DateTimeOffset.UtcNow };
                    badSnap.Machines.Add(badDisk);
                    Collector.Save(badSnap, tmp);
                    savedOk = File.Exists(tmp) && J.Parse(File.ReadAllText(tmp, Encoding.UTF8)) != null;
                    Bitmap bmp;
                    DayView dv = DayView.Draw(badSnap, true, 1f, 1200, 800, null, null, badSnap.At, out bmp);
                    using (bmp) daySafe = dv.Rects.Length == 1;
                }
                catch { }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
                return warn89 && hbClean && metersSafe && savedOk && daySafe;
            });
            check("PlanFeed rejects non-array accounts/jobs and fractional counts, StartupTask blocks DTD XML, and WorkInfo.Minutes avoids int overflow", delegate
            {
                PlanFeed bad = PlanFeed.Parse("{\"schema\":1,\"generatedAt\":\"2026-11-22T06:00:00-06:00\",\"machines\":[{\"id\":\"atlas\",\"accounts\":\"none\",\"jobs\":{},\"day\":{\"succeeded\":1.7,\"failed\":2}}]}");
                bool feedOk = bad != null && bad.Machines.Count == 1 && bad.Machines[0].Accounts == null && bad.Machines[0].Jobs == null
                    && !bad.Machines[0].Succeeded.HasValue && bad.Machines[0].Failed == 2;
                StartupTask.State dtd = StartupTask.FromXml("<!DOCTYPE t [<!ENTITY x \"a\">]><Task><Settings><Enabled>false</Enabled></Settings></Task>");
                StartupTask.State off = StartupTask.FromXml("<Task><Settings><Enabled>false</Enabled></Settings></Task>");
                StartupTask.State on = StartupTask.FromXml("<Task><Settings><Enabled>true</Enabled></Settings></Task>");
                double? bigDays = WorkInfo.Minutes("2000000-00:00");
                Plan pl = new Plan();
                pl.Apply("mcp__ccd_turn__update_plan", J.Parse("{\"items\":[{\"content\":\"a\",\"status\":\"pending\"}],\"done\":[1.5,1e15]}"));
                return feedOk && dtd == StartupTask.State.Missing && off == StartupTask.State.Off && on == StartupTask.State.On
                    && bigDays.HasValue && bigDays.Value > 2e9 && pl.Done == 0;
            });
            check("rules, usage, settings and search guard NaN, zero totals, negative percentages, null lines and tab searches", delegate
            {
                DateTimeOffset tNow = Sample().At;
                Machine mac = new Machine { Name = "Selene", Kind = "unix", Os = "macOS", Own = new Hardware { MemUsed = 0, MemTotal = 0 } };
                Rules.PickHardware(mac, tNow);
                Machine pc = new Machine { Name = "Atlas", Kind = "local", Os = "Windows 11", Hb = true, LastSeen = tNow.AddMinutes(-1), MemUsed = 0, MemTotal = 0, Own = new Hardware { MemUsed = 8, MemTotal = 32 } };
                Rules.PickHardware(pc, tNow);
                bool rulesOk = !mac.MacMemFree.HasValue && pc.MemTotal == 32 && pc.MemUsed == 8
                    && Rules.Ago(double.NaN) == "never" && Rules.Ago(1e16) == "never" && Rules.HbBadge(double.NaN) == "";
                UsageInfo uBad = UsageInfo.FromDict(J.Parse("{\"session\":-5,\"week\":2500}"));
                UsageInfo uRead = UsageInfo.Parse("@@UREAD {\"session\":{\"used\":-1},\"weekly\":{\"used\":10000}}\n@@UEND\n", tNow);
                bool usageOk = !uBad.Ok && !uRead.Ok;
                Settings sn = Settings.Parse(new string[] { null, "compact=1" }, 1000);
                sn.ViewSearch = null;
                bool setOk = sn.Compact && sn.Serialize().IndexOf("view.search=\r\n", StringComparison.Ordinal) >= 0;
                List<Machine> found = MachineFilter.Apply(new List<Machine> { pc, mac }, "atlas\twindows", "", "", "");
                return rulesOk && usageOk && setOk && found.Count == 1 && found[0].Name == "Atlas";
            });
            check("collector SSE unwrap keeps JSON past trailing keepalives and error messages mask tokens", delegate
            {
                string sse = "event: message\ndata: {\"result\":{\"ok\":true}}\n\ndata: [DONE]\n";
                string sseEmpty = "data: {\"result\":{\"ok\":true}}\ndata: \n";
                string secret = "omcp_" + "sample_secret_123456";
                string masked = Collector.Short(new Exception("auth failed for Bearer " + secret + " and " + secret));
                return Collector.UnwrapSse("text/event-stream; charset=utf-8", sse) == "{\"result\":{\"ok\":true}}"
                    && Collector.UnwrapSse("text/event-stream", sseEmpty) == "{\"result\":{\"ok\":true}}"
                    && masked.IndexOf(secret, StringComparison.Ordinal) < 0 && masked.IndexOf("[hidden]", StringComparison.Ordinal) >= 0;
            });
            check("Text.Cut respects tiny max, Hardware.Part rejects infinity, UptimeHistory rejects negative/fractional rows and Proc.Find ignores empty PATH entries", delegate
            {
                bool cutOk = Text.Cut("abcdef", 2, "...").Length <= 2 && Text.Cut("abcdef", 0, "...").Length == 0 && Text.Cut("abcdef", 4, null) == "abcd";
                bool partOk = Hardware.Part(1, double.PositiveInfinity) == null && Hardware.Part(double.PositiveInfinity, double.PositiveInfinity) == null;
                UptimeHistory uh = UptimeHistory.Parse("{\"v\":1,\"m\":{\"A\":[[-10,1],[100,1.5],[200.5,2],[300,2]]}}");
                bool histOk = uh.Rows.ContainsKey("A") && uh.Rows["A"].Count == 1 && uh.Rows["A"][0][0] == 300;
                string cwdFile = null;
                try { string[] fs = Directory.GetFiles(Directory.GetCurrentDirectory()); if (fs.Length > 0) cwdFile = Path.GetFileName(fs[0]); } catch { }
                bool findOk = cwdFile == null || Proc.FindIn(cwdFile, ";;\"\" ;") == null;
                return cutOk && partOk && histOk && findOk;
            });
            check("Windows/Unix probes guard battery/CPU/uptime bounds and DeviceRegister matches optional id, host and seat", delegate
            {
                DeviceRegister reg = DeviceRegister.Parse("{\"devices\":[{\"name\":\"BoxOne\",\"id\":\"box-id-1\",\"host\":\"box1.test\",\"kind\":\"PC\"},{\"name\":\"seat-box-2\",\"kind\":\"PC\"}]}");
                Machine byId = new Machine { Name = "RenamedPC", Id = "box-id-1" };
                Machine byHost = new Machine { Name = "OtherPC", Host = "box1.test" };
                Machine bySeat = new Machine { Name = "SeatPC", Seat = "seat-box-2" };
                bool regOk = reg != null && reg.KindOf(byId) == "PC" && reg.KindOf(byHost) == "PC" && reg.KindOf(bySeat) == "PC";
                bool probeOk = Probes.WinHardware.IndexOf("BatteryLifePercent -le 1", StringComparison.Ordinal) >= 0
                    && Probes.WinHardware.IndexOf("[Math]::Max(0, [Math]::Min(100,", StringComparison.Ordinal) >= 0
                    && Probes.WinWork.IndexOf("[Math]::Max(0, [long]", StringComparison.Ordinal) >= 0
                    && Probes.Unix.IndexOf("grep -Ev ' (-p|--print) \"?/usage'", StringComparison.Ordinal) >= 0;
                return regOk && probeOk;
            });
            check("J.StringAt, ApplyTablet and Collector.Save guard nulls/malformed rows, and Olympus HTTP requests disallow auto-redirects", delegate
            {
                bool strOk = false;
                try { strOk = J.StringAt(null, 0) == null && J.StringAt("\"hi\"", 0) == "hi"; } catch { strOk = false; }
                bool tabOk = false;
                try
                {
                    Machine tab = new Machine { Name = "Echo", Kind = "android", Via = "Atlas" };
                    Collector.ApplyTablet(tab, null);
                    tabOk = tab.ProbeOk == false && tab.ProbeError.IndexOf("Atlas", StringComparison.Ordinal) >= 0;
                }
                catch { tabOk = false; }
                bool saveOk = false;
                string tmp = Path.Combine(Path.GetTempPath(), "mw-save-selftest-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    Snapshot snapSave = Sample();
                    snapSave.Machines[0].Work = new WorkInfo { Ok = true };
                    snapSave.Machines[0].Work.Containers.Add(null);
                    snapSave.Machines[0].Work.Containers.Add(new string[] { "only-one" });
                    snapSave.Machines[0].Work.Containers.Add(new string[] { "runner", "Up 2 hours" });
                    Collector.Save(snapSave, tmp);
                    string saved = File.Exists(tmp) ? File.ReadAllText(tmp, Encoding.UTF8) : "";
                    saveOk = saved.Contains("\"runner\"") && !saved.Contains("\"only-one\"");
                }
                catch { saveOk = false; }
                finally { try { File.Delete(tmp); } catch { } }
                bool reqOk = false;
                try
                {
                    HttpWebRequest req = Collector.BuildOlympusRequest("https://olympus.example.test/api/mcp", "Bearer omcp_demo");
                    reqOk = req != null && !req.AllowAutoRedirect && req.Method == "POST";
                }
                catch { reqOk = false; }
                return strOk && tabOk && saveOk && reqOk;
            });
            check("ApplyRemote reports cut-off exit-0 probes clearly, ParseProbe/ParseExtras guard nulls and negative pace, and AccountLine decodes JSON safely", delegate
            {
                Machine cutM = new Machine { Name = "Iris", Kind = "win" };
                Collector.ApplyRemote(cutM, new ProcResult { Exit = 0, Out = "@@PROCS 1\n" }, null, null, 10000, false, false);
                bool cutOk = cutM.ProbeOk == false && cutM.ProbeError == "the probe's answer was cut off";
                bool nullOk = false;
                try
                {
                    Machine nm = new Machine { Name = "Selene", Kind = "unix" };
                    Collector.ParseProbe(nm, null, DateTimeOffset.UtcNow);
                    Collector.ParseExtras(nm, null);
                    Collector.ParseExtras(nm, "@@PACEJ {\"target\":-5}\n@@LIMJ {\"pct\":-10}\n");
                    nullOk = nm.ProbeOk == false && !nm.PaceTarget.HasValue && !nm.PacePct.HasValue;
                }
                catch { nullOk = false; }
                bool acctOk = false;
                try
                {
                    string aNull = UsageInfo.AccountLine(null);
                    string aEsc = UsageInfo.AccountLine("{\"oauthAccount\":{\"emailAddress\":\"demo@example.test\",\"organizationName\":\"R\\u0026D|Org\"}}");
                    acctOk = aNull == "" && aEsc == "@@UACCT demo@example.test|R&D Org\n";
                }
                catch { acctOk = false; }
                return cutOk && nullOk && acctOk;
            });
            check("Bridge guards port/device/UTF-8 framing, MergeRunners skips empty prefixes, and Machine/DetailsForm guard nulls", delegate
            {
                Machine mNull = new Machine { Name = null, Id = null, Host = null, Alias = null, RunningJobs = 1, Day = null, DayWarning = null };
                Machine mWarn = new Machine { Name = "Atlas", Day = new FeedMachine(), DayWarning = null };
                bool machOk = mNull.JobsNow.Count == 0 && !mNull.InFeed("Atlas") && !mWarn.InFeed(null) && mWarn.JobsText == "unknown";
                ProcResult b0 = Bridge.Local(0, "echo", 50), bHi = Bridge.Local(70000, "echo", 50);
                string badDev, utfOut;
                byte[] utfSent;
                using (MemoryStream to1 = new MemoryStream()) using (MemoryStream fr1 = new MemoryStream()) { badDev = Bridge.Talk(to1, fr1, "echo\nbad"); if (to1.Length != 0) badDev = "wrote"; }
                using (MemoryStream to2 = new MemoryStream()) using (MemoryStream fr2 = new MemoryStream(Encoding.ASCII.GetBytes("FAIL0002no")))
                {
                    utfOut = Bridge.Talk(to2, fr2, "echo-\u00e9");
                    utfSent = to2.ToArray();
                }
                string hdr = utfSent.Length >= 4 ? Encoding.ASCII.GetString(utfSent, 0, 4) : "";
                bool bridgeOk = !b0.TimedOut && b0.Out == "" && !bHi.TimedOut && bHi.Out == "" && badDev == ""
                    && utfOut == "FAIL no" && hdr == Encoding.UTF8.GetByteCount("host:transport:echo-\u00e9").ToString("x4", CultureInfo.InvariantCulture);
                Machine rEmpty = new Machine { Name = "Atlas", Runners = new string[] { "", null } };
                Collector.MergeRunners(new List<Machine> { rEmpty }, new object[] { J.Parse("{\"name\":\"some-runner-1\",\"status\":\"online\",\"busy\":true}") });
                Snapshot sNull = new Snapshot { At = Sample().At, OlympusOk = false, OlympusError = null, ConfigError = null };
                string cap = DetailsForm.Caption(sNull, false, Sample().At);
                return machOk && bridgeOk && rEmpty.CiTotal == 0 && cap.IndexOf("no answer", StringComparison.Ordinal) >= 0;
            });
            check("locked local plan feed keeps last good feed, live rename keeps cached usage, and FitParts/DayView.Percent guard bounds and nulls", delegate
            {
                MachineConfig prevCfg = MachineConfig.Current;
                string tmp = Path.Combine(Path.GetTempPath(), "mw-plan-lock-" + Guid.NewGuid().ToString("N") + ".json");
                string missing = Path.Combine(Path.GetTempPath(), "mw-plan-missing-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    File.WriteAllText(tmp, "{\"schema\":1,\"generatedAt\":\"2026-11-22T06:00:00-06:00\",\"machines\":[]}", new UTF8Encoding(false));
                    string lockedRead = "not-run";
                    using (new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.None)) lockedRead = Collector.ReadPlan(tmp);
                    string missingRead = Collector.ReadPlan(missing);
                    bool planLockOk = lockedRead == null && missingRead == "";
                    MachineConfig.Current = MachineConfig.Parse("{\"machines\":[{\"name\":\"Atlas\",\"former\":[\"Kronos\"],\"kind\":\"win\",\"ssh\":\"atlas\"}]}");
                    Dictionary<string, UsageInfo> umap = new Dictionary<string, UsageInfo>();
                    umap["Kronos"] = new UsageInfo { Session = 42, ReadAt = DateTimeOffset.UtcNow };
                    Collector.ReindexUsage(umap);
                    bool usageOk = umap.ContainsKey("Atlas") && !umap.ContainsKey("Kronos") && umap["Atlas"].Session == 42;
                    bool fitOk = Painter.FitParts(new List<string> { "one" }, 1, delegate { return false; }, 5) == "one";
                    bool pctOk = DayView.Percent(null) == "";
                    return planLockOk && usageOk && fitOk && pctOk;
                }
                catch { return false; }
                finally { MachineConfig.Current = prevCfg; try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            });
            check("config.json rejects non-list former/runnerSources, self-duplicate former names and dot runner segments; MachineFilter.Disk and DetailsForm.Toggle guard bad inputs", delegate
            {
                MachineConfig badFormerType = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\",\"former\":42}]}", null);
                MachineConfig badSrcType = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"runnerSources\":{}}", null);
                MachineConfig selfFormer = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\",\"former\":[\"atlas\"]}]}", null);
                MachineConfig dupSelfFormer = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\",\"former\":[\"Old\",\"old\"]}]}", null);
                MachineConfig dotOrg = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"runnerSources\":[\"orgs/..\"]}", null);
                MachineConfig dotRepo = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"}],\"runnerSources\":[\"repos/org/..\"]}", null);
                bool cfgOk = badFormerType.Error.Length > 0 && badSrcType.Error.Length > 0
                    && selfFormer.Error.Length > 0 && dupSelfFormer.Error.Length > 0
                    && dotOrg.Error.Length > 0 && dotRepo.Error.Length > 0
                    && MachineConfig.IsValidAlias("demo-host")
                    && !MachineConfig.IsValidAlias("-oProxyCommand=calc")
                    && !MachineConfig.IsValidAlias("a;calc")
                    && !MachineConfig.IsValidAlias("a & calc")
                    && !MachineConfig.IsValidAlias("")
                    && !MachineConfig.IsValidAlias(null);
                Machine dm = new Machine { Name = "Atlas" };
                dm.Disks.Add(null);
                dm.Disks.Add(new double[] { 10 });
                dm.Disks.Add(new double[] { double.NaN, 100 });
                dm.Disks.Add(new double[] { -5, 100 });
                dm.Disks.Add(new double[] { 40, 100 });
                double? dp = null;
                bool diskOk = false;
                try { dp = MachineFilter.Disk(dm); diskOk = dp.HasValue && Math.Abs(dp.Value - 40) < 0.01; } catch { diskOk = false; }
                bool toggleOk = true;
                try { using (DetailsForm df = new DetailsForm()) df.Toggle(0); } catch { toggleOk = false; }
                bool groupRefreshOk = true;
                try
                {
                    Snapshot gs = Sample();
                    gs.Register = DeviceRegister.Parse("{\"kinds\":[\"PC\",\"tablet\",\"phone\"],\"devices\":[{\"name\":\"Atlas\",\"kind\":\"PC\"},{\"name\":\"Iris\",\"kind\":\"PC\"}]}");
                    using (AllMachinesForm am = new AllMachinesForm(new Settings())) { am.NoSave = true; am.SetData(gs); am.SetData(gs); groupRefreshOk = am.ShownText().Contains("Atlas"); }
                }
                catch { groupRefreshOk = false; }
                return cfgOk && diskOk && toggleOk && groupRefreshOk;
            });
            check("live config rename preserves uptime history and offline alerts, OfflineAlerts guards extreme times and empty due, and ReadShared reads shared-write files", delegate
            {
                MachineConfig prevCfg = MachineConfig.Current;
                string tmp = Path.Combine(Path.GetTempPath(), "mw-readshared-" + Guid.NewGuid().ToString("N") + ".txt");
                try
                {
                    long t0 = 1763800000L;
                    // Start under old name "Kronos" with history + an already-alerted offline outage.
                    MachineConfig.Current = MachineConfig.Parse("{\"machines\":[{\"name\":\"Kronos\",\"kind\":\"win\",\"ssh\":\"kronos\"}]}");
                    UptimeHistory uh = new UptimeHistory(); uh.Path2 = "";
                    uh.Rows["Kronos"] = new List<long[]> { new long[] { t0 - 1800, 2 }, new long[] { t0 - 1200, 2 }, new long[] { t0 - 600, 2 } };
                    OfflineAlerts oa = new OfflineAlerts(); oa.Path2 = ""; oa.SeenAt = t0;
                    oa.OfflineSince["Kronos"] = t0 - 900; oa.Sent.Add("Kronos");
                    // Live reload config renaming "Kronos" -> "Atlas" with former=["Kronos"].
                    MachineConfig.Current = MachineConfig.Parse("{\"machines\":[{\"name\":\"Atlas\",\"former\":[\"Kronos\"],\"kind\":\"win\",\"ssh\":\"atlas\"}]}");
                    List<Machine> ms = MachineConfig.Current.Fresh();
                    ms[0].ProbeOk = false; ms[0].Level = "red"; ms[0].ProbeError = null;
                    oa.Observe(ms, t0 + 60);
                    bool alertKept = oa.Since("Atlas") == t0 - 900 && oa.Due(ms, 10, t0 + 60).Count == 0 && !oa.OfflineSince.ContainsKey("Kronos");
                    double? tot; uh.Daily("Atlas", t0, TimeSpan.Zero, out tot);
                    bool histKept = tot.HasValue && tot.Value > 0.99 && uh.Rows.ContainsKey("Atlas") && !uh.Rows.ContainsKey("Kronos");
                    // OfflineAlerts.Parse rejects huge overflowing timestamps and blank sent entries; Message handles empty due, missing since and null ProbeError.
                    OfflineAlerts badOa = OfflineAlerts.Parse("{\"offline_since\":{\"Atlas\":1e30,\"Iris\":1763800000},\"sent\":[\"   \"],\"seen_at\":1e30}");
                    bool parseOk = badOa.OfflineSince.Count == 1 && badOa.OfflineSince.ContainsKey("Iris") && badOa.Sent.Count == 0 && badOa.SeenAt == 0;
                    string[] emptyMsg = OfflineAlerts.Message(new List<Machine>(), oa, t0);
                    string[] nullErrMsg = OfflineAlerts.Message(new List<Machine> { new Machine { Name = "NewBox", ProbeError = null } }, oa, t0);
                    bool msgOk = emptyMsg.Length == 2 && emptyMsg[0] == "" && nullErrMsg[1].IndexOf("for 0 min.", StringComparison.Ordinal) >= 0;
                    // Log.ReadShared reads a file held open for writing with FileShare.ReadWrite.
                    File.WriteAllText(tmp, "shared-ok", new UTF8Encoding(true));
                    string readBack = "";
                    using (new FileStream(tmp, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) readBack = Log.ReadShared(tmp);
                    return alertKept && histKept && parseOk && msgOk && readBack == "shared-ok";
                }
                catch { return false; }
                finally
                {
                    MachineConfig.Current = prevCfg;
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            });
            check("sustained high CPU (>=90% for 5+ min) raises a problem and yellow CPU gauge without alerting on brief spikes, gaps or tablets", delegate
            {
                DateTimeOffset t0 = Sample().At;
                // Round 0: first 95% reading is a brief spike, not sustained yet.
                Machine r0 = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, Cpu = 95, RunningJobs = 1 };
                Rules.TrackHighCpu(r0, null, null, t0);
                Rules.Classify(r0, t0);
                bool spikeQuiet = r0.HighCpuSince == t0 && !r0.HighCpu && r0.Problems.Count == 0 && !Painter.HasProblem(r0)
                    && Painter.Meters(r0)[0].Level == "" && r0.Level == "green";
                // Round 1 (+4 min): still under 5 min, no problem yet.
                Machine r1 = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, Cpu = 92, RunningJobs = 1 };
                Rules.TrackHighCpu(r1, r0, t0, t0.AddMinutes(4));
                Rules.Classify(r1, t0.AddMinutes(4));
                bool underFiveQuiet = r1.HighCpuSince == t0 && !r1.HighCpu && r1.Problems.Count == 0;
                // Round 2 (+5 min at 89.6%, which rounds to 90%): sustained problem active, CPU gauge yellow, pill dot on, state stays green.
                Machine r2 = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, Cpu = 89.6, RunningJobs = 1 };
                Rules.TrackHighCpu(r2, r1, t0.AddMinutes(4), t0.AddMinutes(5));
                Rules.Classify(r2, t0.AddMinutes(5));
                bool sustainedActive = r2.HighCpuSince == t0 && r2.HighCpu && r2.Level == "green" && Painter.HasProblem(r2)
                    && r2.Problems.Count == 1 && r2.Problems[0] == "CPU is at 90 % for 5 min"
                    && Painter.Meters(r2)[0].Level == "yellow";
                // After a sleep gap (> 15 min), timer resets instead of falsely alerting across the gap.
                Machine rGap = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, Cpu = 96, RunningJobs = 1 };
                Rules.TrackHighCpu(rGap, r2, t0.AddMinutes(5), t0.AddMinutes(25));
                Rules.Classify(rGap, t0.AddMinutes(25));
                bool gapResets = rGap.HighCpuSince == t0.AddMinutes(25) && !rGap.HighCpu && rGap.Problems.Count == 0;
                // Normal CPU reading clears HighCpuSince and problem.
                Machine rCool = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, Cpu = 45, RunningJobs = 1 };
                Rules.TrackHighCpu(rCool, r2, t0.AddMinutes(5), t0.AddMinutes(6));
                Rules.Classify(rCool, t0.AddMinutes(6));
                bool coolResets = !rCool.HighCpuSince.HasValue && !rCool.HighCpu && rCool.Problems.Count == 0 && Painter.Meters(rCool)[0].Level == "";
                // Offline round or Android tablet resets/ignores CPU problem.
                Machine rOff = new Machine { Name = "Selene", Code = "SE", Kind = "unix", ProbeOk = false, ProbeError = "ssh failed", Cpu = 99 };
                Rules.TrackHighCpu(rOff, r2, t0.AddMinutes(5), t0.AddMinutes(6));
                Rules.Classify(rOff, t0.AddMinutes(6));
                Machine tab = new Machine { Name = "Echo", Code = "EC", Kind = "android", Via = "Atlas", ProbeOk = true, Cpu = 99 };
                Rules.TrackHighCpu(tab, r2, t0.AddMinutes(5), t0.AddMinutes(6));
                Rules.Classify(tab, t0.AddMinutes(6));
                return spikeQuiet && underFiveQuiet && sustainedActive && gapResets && coolResets
                    && !rOff.HighCpuSince.HasValue && !rOff.HighCpu && !tab.HighCpuSince.HasValue && !tab.HighCpu && tab.Problems.Count == 0;
            });
            check("running job 2+ hours past ETA raises a problem while <2h late, finished, no-ETA and stale-feed jobs do not", delegate
            {
                DateTimeOffset tNow = Sample().At;
                Machine m = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true };
                m.Day = new FeedMachine
                {
                    Jobs = new List<FeedJob>
                    {
                        new FeedJob { Title = "Slightly late job", State = "failed", Note = FeedJob.LateRunning, Eta = tNow.AddMinutes(-119) },
                        new FeedJob { Title = "Stuck migration", State = "failed", Note = FeedJob.LateRunning, Eta = tNow.AddMinutes(-120) },
                        new FeedJob { Title = "Long running build", State = "running", Eta = tNow.AddMinutes(-210) },
                        new FeedJob { Title = "Days overdue", State = "running", Eta = tNow.AddHours(-50) },
                        new FeedJob { Title = "No ETA job", State = "running", Eta = null },
                        new FeedJob { Title = "Finished late", State = "failed", End = tNow.AddHours(-1), Eta = tNow.AddHours(-5), Note = "passed late" },
                        new FeedJob { Title = "Waiting job", State = "waiting", Eta = tNow.AddHours(-5) }
                    }
                };
                m.RunningJobs = m.Day.Now.Count;
                Rules.Classify(m, tNow);
                bool activeOk = m.Level == "green" && Painter.HasProblem(m) && m.Problems.Count == 3
                    && m.Problems.Contains("Job \"Stuck migration\" is 2 h past ETA")
                    && m.Problems.Contains("Job \"Long running build\" is 3 h past ETA")
                    && m.Problems.Contains("Job \"Days overdue\" is 2 d past ETA");
                // Stale feed (RunningJobs == null) must not raise overdue job problems.
                Machine stale = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, Day = m.Day, DayWarning = "plan data is 20 min old", RunningJobs = null };
                Rules.Classify(stale, tNow);
                // Existing sample feed's 15-min-late job stays problem-free.
                Snapshot samp = Sample();
                bool sampleClean = samp.Machines[0].Problems.Count == 0;
                return activeOk && stale.Problems.Count == 0 && sampleClean;
            });
            check("Scores, Prompts and SessionInfo guard non-finite/extreme score parts, null errors, spaced meta/sidechain lines and empty plan steps", delegate
            {
                // Negative weights and extreme points must not corrupt measured totals or overflow Lost into int.MinValue.
                Dictionary<string, DayScore> sc = Scores.Parse("{\"machines\":[{\"id\":\"atlas\",\"score\":72,\"parts\":[{\"key\":\"a\",\"label\":\"A\",\"weight\":-50,\"share\":0.5},{\"key\":\"b\",\"label\":\"B\",\"weight\":50,\"share\":0.5,\"points\":-1e20}]}]}");
                bool scoreOk = sc != null && sc.ContainsKey("atlas") && sc["atlas"].Parts.Count == 2
                    && sc["atlas"].Parts[0].Weight == 0 && !sc["atlas"].Parts[0].Lost.HasValue
                    && sc["atlas"].Parts[1].Lost == 100;
                // Scores.Apply with null why must not throw.
                bool applyOk = true;
                try
                {
                    List<Machine> ms = new List<Machine> { new Machine { Name = "Atlas" } };
                    Scores.Apply(ms, true, null, null, null, DateTimeOffset.UtcNow);
                    Scores.Apply(ms, true, sc, DateTimeOffset.UtcNow.AddMinutes(-30), null, DateTimeOffset.UtcNow);
                    applyOk = ms[0].Score != null && ms[0].Score.Note.StartsWith("last read ", StringComparison.Ordinal);
                }
                catch { applyOk = false; }
                // Prompts.Of must skip spaced "isMeta": true / "isSidechain": true; Prompts.Mask(null) must not throw.
                bool promptOk = Prompts.Of("{\"type\":\"user\", \"isMeta\": true, \"message\":{\"content\":\"injected\"}}") == null
                    && Prompts.Of("{\"type\":\"user\", \"isSidechain\": true, \"message\":{\"content\":\"subagent\"}}") == null;
                try { promptOk = promptOk && Prompts.Mask(null) == ""; } catch { promptOk = false; }
                // SessionInfo.From must not produce NaN age, dangling "next: ", or NRE on null file.
                SessionParser sp = new SessionParser();
                sp.Plan.Apply("TodoWrite", J.Parse("{\"todos\":[{\"content\":\"\",\"status\":\"in_progress\"}]}"));
                bool sessOk = false;
                try
                {
                    SessionInfo si = SessionInfo.From(sp, null, double.NaN, 0);
                    sessOk = !double.IsNaN(si.AgeMinutes) && si.AgeMinutes == 0 && si.Step == "" && si.Project == "";
                }
                catch { sessOk = false; }
                return scoreOk && applyOk && promptOk && sessOk;
            });
            check("DayView avoids 24h int overflow and null crashes, MachineFilter handles nulls, and WinUsage guards missing .claude.json", delegate
            {
                FeedMachine big = new FeedMachine { DaySucceeded = int.MaxValue, DayFailed = 1 };
                string[] ld = DayView.LastDay(big);
                FeedMachine neg = new FeedMachine { DaySucceeded = -1, DayFailed = 5 };
                string[] lNeg = DayView.LastDay(neg);
                string acct = DayView.AccountText(new Machine { Name = "Atlas", Day = null }, new FeedAccount { Name = "A", Active = true });
                string resNull = DayView.Result(new FeedJob { State = "failed", Note = null });
                string rcNull = DayView.ResetClock(null);
                List<Machine> fNull = MachineFilter.Apply(null, "atlas", "", "", "");
                Machine mBad = new Machine { Name = "Atlas", HbBadge = null, Problems = null, CiBusyNames = null };
                List<Machine> fOne = MachineFilter.Apply(new List<Machine> { null, mBad }, "atlas", "", "", "");
                string[] cells = MachineFilter.Cells(mBad, Sample().At);
                return ld[0].IndexOf("2147483648", StringComparison.Ordinal) >= 0 && ld[0].IndexOf("99%", StringComparison.Ordinal) >= 0
                    && lNeg[0] == "unknown" && acct == "A · active" && resNull == "failed: reason unknown" && rcNull == ""
                    && fNull.Count == 0 && fOne.Count == 1 && cells.Length == 10
                    && Probes.WinUsage.IndexOf("Test-Path -LiteralPath", StringComparison.Ordinal) >= 0
                    && Probes.UnixUsage.IndexOf("tr -d '\\r\\n'", StringComparison.Ordinal) >= 0;
            });
            check("Painter.Summary handles RunningJobs > 0 with empty JobsNow and CardRows/WrapText guard null strings", delegate
            {
                Machine m = new Machine { Name = "Atlas", State = null, Os = null, Seat = null, HbBadge = null, DockerState = null, Hb = true, RunningJobs = 2, Day = new FeedMachine(), Level = "green" };
                Row sum = Painter.Summary(m);
                Snapshot sn = new Snapshot { At = Sample().At, OlympusOk = false, OlympusError = null, ConfigError = null };
                sn.Machines.Add(m);
                List<Row> rows = Painter.CardRows(sn, 5, false, -1, false, sn.At);
                string gh = Painter.GhLine(m);
                string wrapped;
                using (Bitmap b = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(b)) using (Font f = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
                    wrapped = Painter.WrapText(g, null, f, 100);
                return sum != null && rows.Count > 0 && gh.IndexOf("gh:", StringComparison.Ordinal) == 0 && wrapped == "";
            });
            check("PillKey changes when a machine is renamed, guards empty Level, and menu text escapes ampersands", delegate
            {
                List<Machine> a = new List<Machine> { new Machine { Name = "Atlas", Level = "green" } };
                List<Machine> b = new List<Machine> { new Machine { Name = "Nova", Level = "green" } };
                bool renamed = Painter.PillKey(a) != Painter.PillKey(b);
                bool emptyOk = false;
                try { string k = Painter.PillKey(new List<Machine> { new Machine { Name = "Atlas", Level = "" } }); emptyOk = k.Length > 0; } catch { emptyOk = false; }
                return renamed && emptyOk
                    && Widget.EscapeMenuText("Open a terminal on R&D") == "Open a terminal on R&&D"
                    && Widget.EscapeMenuText(null) == "";
            });
            check("Rules, UsageInfo, Prompts, HangGuard, Log and extras probes guard malformed inputs, nulls and clock jumps", delegate
            {
                DateTimeOffset tNow = Sample().At;
                Machine bad = new Machine { Name = "Atlas", Code = "AT", Kind = "local", Os = "Windows 11", ProbeOk = true, MemUsed = double.NaN, MemTotal = 100, OnAc = false, Battery = double.NegativeInfinity };
                bad.Disks.Add(null);
                bad.Disks.Add(new double[] { 95 });
                bad.Disks.Add(new double[] { double.NaN, 100 });
                bad.Disks.Add(new double[] { 95, double.PositiveInfinity });
                bool rulesSafe = false;
                try
                {
                    Rules.Classify(bad, tNow);
                    Machine macBad = new Machine { Name = "Selene", Kind = "unix", Os = "macOS", MacMemFree = double.NaN };
                    Machine macOob = new Machine { Name = "Selene", Kind = "unix", Os = "macOS", MacMemFree = 150 };
                    Machine nullDisks = new Machine { Name = "Iris", Kind = "local", Os = "Windows 11", Disks = null };
                    Rules.Classify(nullDisks, tNow);
                    rulesSafe = bad.Problems.Count == 0 && !Rules.MemPercent(bad).HasValue && !Rules.MemPercent(macBad).HasValue && !Rules.MemPercent(macOob).HasValue;
                }
                catch { }
                bool nullSafe = false;
                try
                {
                    UsageInfo un = new UsageInfo { Session = 10, Account = null, Org = null, Error = null, ReadAt = tNow };
                    nullSafe = un.Who == "" && un.Stale(tNow) == "" && Prompts.Of(null) == null && !HangGuard.TakeOver(null, null);
                }
                catch { }
                bool probesSafe = Probes.Unix.IndexOf("| head -n 1)", StringComparison.Ordinal) >= 0
                    && Probes.Unix.IndexOf("tr -d '\\r\\n'", StringComparison.Ordinal) >= 0
                    && Probes.WinExtras.IndexOf("try { '@@POOL '", StringComparison.Ordinal) >= 0
                    && Probes.WinExtras.IndexOf("try { $t[$n]", StringComparison.Ordinal) >= 0;
                bool hangMono = Math.Abs(HangGuard.ElapsedSeconds(100, 100 + Stopwatch.Frequency * 5) - 5.0) < 0.01
                    && HangGuard.ElapsedSeconds(500, 100) == 0;
                bool logClean = Log.CleanLine("a\r\nb\nc") == "a b c" && Log.CleanLine(null) == "";
                string binPath = Path.Combine(Path.GetTempPath(), "mw-bin-test-" + Guid.NewGuid().ToString("N") + ".dat");
                bool binOk = false;
                try
                {
                    Log.WriteAtomicBytes(binPath, new byte[] { 1, 2, 3 });
                    Log.WriteAtomicBytes(binPath, new byte[] { 4, 5, 6, 7 });
                    byte[] got = File.ReadAllBytes(binPath);
                    binOk = got.Length == 4 && got[0] == 4 && got[3] == 7;
                }
                catch { }
                finally { try { if (File.Exists(binPath)) File.Delete(binPath); } catch { } }
                return rulesSafe && nullSafe && probesSafe && hangMono && logClean && binOk;
            });
            check("Toast allows only http/https launch URLs, StartupTask rejects non-Task XML, Settings.Parse handles null, and unknown CLI args are refused", delegate
            {
                string badToast = Toast.Xml("A", "B", "file:///C:/Windows/System32/cmd.exe");
                string msdtToast = Toast.Xml("A", "B", "ms-msdt:foo");
                string goodToast = Toast.Xml("A", "B", "https://example.com/a");
                bool toastOk = !badToast.Contains("launch=") && !msdtToast.Contains("launch=") && goodToast.Contains("launch=\"https://example.com/a\"");
                bool taskOk = StartupTask.FromXml("<Error><Settings><Enabled>true</Enabled></Settings></Error>") == StartupTask.State.Missing
                    && StartupTask.FromXml("<Task><Settings><Enabled>true</Enabled></Settings></Task>") == StartupTask.State.On;
                bool setOk = false;
                try { setOk = Settings.Parse(null).IntervalSec == 60; } catch { }
                bool cliOk = Program.IsWidgetStartArgs(new string[0]) && Program.IsWidgetStartArgs(new string[] { "--replace" })
                    && !Program.IsWidgetStartArgs(new string[] { "--unknown" }) && !Program.IsWidgetStartArgs(new string[] { "--replace", "extra" });
                return toastOk && taskOk && setOk && cliOk;
            });
            check("local network loss adds no remote history, holds offline alerts and says this PC has no network", delegate
            {
                long t0 = now.ToUnixTimeSeconds();
                // Network error classification: transport/DNS/timeout errors match; refused/auth/bridge errors do not.
                bool errOk = Rules.IsNetworkError("ssh: connect to host box port 22: Connection timed out")
                    && Rules.IsNetworkError("ssh: connect to host box port 22: Network is unreachable")
                    && Rules.IsNetworkError("ssh: Could not resolve hostname box: No such host is known.")
                    && Rules.IsNetworkError("no answer in 45 s")
                    && Rules.IsNetworkError("ssh to Forge failed (ssh: no route)")
                    && !Rules.IsNetworkError("ssh: connect to host box port 22: Connection refused")
                    && !Rules.IsNetworkError("Permission denied (publickey).")
                    && !Rules.IsNetworkError("ssh.exe not found")
                    && !Rules.IsNetworkError("the debug bridge on Atlas did not answer")
                    && !Rules.IsNetworkError("") && !Rules.IsNetworkError(null);
                // Single remote PC: OS offline triggers no-network, while OS online treats a single timeout as a real outage.
                List<Machine> solo = new List<Machine> {
                    new Machine { Name = "Atlas", Kind = "local", ProbeOk = true },
                    new Machine { Name = "Forge", Kind = "unix", ProbeOk = false, ProbeError = "Connection timed out" } };
                bool soloOk = Rules.RoundNoNetwork(solo, false) && !Rules.RoundNoNetwork(solo, true);
                // Single remote PC + tablet through that same remote PC is only 1 independent remote host.
                List<Machine> soloWithTab = new List<Machine>(solo);
                soloWithTab.Add(new Machine { Name = "Echo", Kind = "android", Via = "Forge", ProbeOk = false, ProbeError = "no answer in 10 s" });
                bool oneHostOk = !Rules.RoundNoNetwork(soloWithTab, true) && Rules.RoundNoNetwork(soloWithTab, false);
                // Local USB tablet answering does not hide a local network outage when all remote PCs fail with network errors.
                List<Machine> withUsb = new List<Machine> {
                    new Machine { Name = "Atlas", Kind = "local", ProbeOk = true },
                    new Machine { Name = "Echo", Kind = "android", Via = "Atlas", ProbeOk = true },
                    new Machine { Name = "Forge", Kind = "unix", ProbeOk = false, ProbeError = "Connection timed out" },
                    new Machine { Name = "Iris", Kind = "win", ProbeOk = false, ProbeError = "no answer in 45 s", Late = true } };
                bool usbOk = !Rules.UsesNetwork(withUsb[1], withUsb) && Rules.RoundNoNetwork(withUsb, true);
                // If any remote host actually answers, even an OS false report never marks the round no-network.
                List<Machine> oneUp = TestFleet();
                oneUp[0].ProbeOk = true; oneUp[1].ProbeOk = false; oneUp[1].ProbeError = "Connection timed out";
                oneUp[2].ProbeOk = true; oneUp[3].ProbeOk = false; oneUp[3].ProbeError = "Network is unreachable"; oneUp[4].ProbeOk = false; oneUp[4].ProbeError = "no answer in 10 s";
                bool anyUpOk = !Rules.RoundNoNetwork(oneUp, false) && !Rules.RoundNoNetwork(oneUp, true);
                // Explicit noNetwork=true skips remote history even on a 1-remote fleet, while keeping this PC's row.
                foreach (Machine m in solo) Rules.Classify(m, now);
                UptimeHistory hSolo = new UptimeHistory(); hSolo.Add(solo, t0, true);
                bool soloHistOk = hSolo.Rows.ContainsKey("Atlas") && !hSolo.Rows.ContainsKey("Forge");
                // Pre-existing offline clock is held during a local network outage and cleared if the machine answers when network returns.
                List<Machine> held = TestFleet();
                for (int i = 0; i < held.Count; i++) held[i].ProbeOk = true;
                held[1].ProbeOk = false; held[1].ProbeError = "Connection timed out";
                OfflineAlerts oa = new OfflineAlerts(); int sent = 0; Settings on = new Settings();
                Func<string, string, bool> send = delegate(string x, string y) { sent++; return true; };
                oa.Round(held, on, t0, send);
                for (int i = 1; i < held.Count; i++) { held[i].ProbeOk = false; held[i].ProbeError = "Network is unreachable"; }
                oa.Round(held, on, t0 + 5 * 60, send);
                oa.Round(held, on, t0 + 11 * 60, send);
                bool heldMid = sent == 0 && oa.Since("Forge") == t0 && oa.Since("Iris") == 0 && oa.OfflineSince.Count == 1;
                for (int i = 1; i < held.Count; i++) { held[i].ProbeOk = true; held[i].ProbeError = ""; }
                oa.Round(held, on, t0 + 12 * 60, send);
                bool heldBack = sent == 0 && oa.OfflineSince.Count == 0;
                // Long local network outage (> StaleSeconds): SeenAt waits so a still-offline machine restarts its clock instead of alerting immediately.
                for (int i = 1; i < held.Count; i++) held[i].ProbeOk = true;
                held[1].ProbeOk = false; held[1].ProbeError = "Connection timed out";
                OfflineAlerts oaLong = new OfflineAlerts(); int sentLong = 0;
                Func<string, string, bool> sendLong = delegate(string x, string y) { sentLong++; return true; };
                oaLong.Round(held, on, t0, sendLong);
                for (int i = 1; i < held.Count; i++) { held[i].ProbeOk = false; held[i].ProbeError = "Network is unreachable"; }
                oaLong.Round(held, on, t0 + 12 * 60, sendLong);
                oaLong.Round(held, on, t0 + 18 * 60, sendLong);
                for (int i = 2; i < held.Count; i++) { held[i].ProbeOk = true; held[i].ProbeError = ""; }
                oaLong.Round(held, on, t0 + 20 * 60, sendLong);
                bool longOk = sentLong == 0 && oaLong.Since("Forge") == t0 + 20 * 60;
                // status.json writes noNetwork and the card draws without overflow with the warning visible.
                Snapshot sn = new Snapshot { Machines = solo, At = now, OlympusOk = false, OlympusError = "NameResolutionFailure", NoNetwork = true };
                string stPath = Path.Combine(Path.GetTempPath(), "mw-nonet-" + Guid.NewGuid().ToString("N") + ".json");
                bool statusOk = false, cardOk = false;
                try
                {
                    Collector.Save(sn, stPath);
                    object sj = J.Parse(File.ReadAllText(stPath));
                    statusOk = J.Bool(J.Get(sj, "noNetwork")) == true;
                    Rectangle btn; Painter.CardFit fit;
                    using (Bitmap bmp = Painter.Card(sn, false, true, Painter.CardZoom, 1920, 992, -1, false, now, "", new bool[solo.Count], out btn, out fit))
                    {
                        Painter.Part alertPart = fit.Parts.Find(delegate(Painter.Part p) { return p.Kind == "alert"; });
                        cardOk = fit.Height <= 992 && alertPart != null && alertPart.Text == Painter.NoNetworkAlert && !alertPart.Cut;
                    }
                }
                finally { try { if (File.Exists(stPath)) File.Delete(stPath); } catch { } }
                return errOk && soloOk && oneHostOk && usbOk && anyUpOk && soloHistOk && heldMid && heldBack && longOk && statusOk && cardOk;
            });
            sb.Append(pass.ToString(CultureInfo.InvariantCulture) + " passed, " + fail.ToString(CultureInfo.InvariantCulture) + " failed\r\n");
            try { File.WriteAllText(report, sb.ToString(), new UTF8Encoding(false)); } catch { return 2; }
            return fail == 0 ? 0 : 1;
        }

        // --render-focus <dir>: collects once, then the card as it looks with each machine in focus (and with none),
        // dark, at the laptop (scale 1.25) and the monitor (scale 1).
        static int RenderFocus(string dir)
        {
            Directory.CreateDirectory(dir);
            Snapshot s = new Collector().Collect(null);
            for (int f = -1; f < s.Machines.Count; f++)
                foreach (float scale in new float[] { 1.25f, 1f })
                {
                    string name = "card-" + (f < 0 ? "all" : s.Machines[f].Code) + (scale == 1f ? "-monitor" : "-laptop") + ".png";
                    int maxH = scale == 1f ? 1380 : 1140;
                    using (Bitmap b = Painter.Card(s, false, true, scale, maxH, f, false, s.At)) b.Save(Path.Combine(dir, name));
                }
            return 0;
        }

        // --render-details <dir>: collects once with the extended view's work check on, then writes status.json and
        // the extended view, dark at the laptop (scale 1.25) and light at the monitor (scale 1).
        static int RenderDetails(string dir)
        {
            Directory.CreateDirectory(dir);
            Collector c = new Collector(); c.WantWork = true;
            Snapshot s = c.Collect(null);
            // The usage checks run beside the round: wait for them, then collect again to show them.
            c.WaitUsage(45000); s = c.Collect(s);
            Collector.Save(s, Path.Combine(dir, "status.json"));
            using (Bitmap b = DayCards(s, true, 1.25f, 1920, 1080)) b.Save(Path.Combine(dir, "details-laptop-dark.png"));
            using (Bitmap b = DayCards(s, false, 1f, 2560, 1387)) b.Save(Path.Combine(dir, "details-monitor-light.png"));
            return 0;
        }

        // The extended view's cards in a window of width x height pixels; opened, told: as in Cards.
        static Bitmap DayCards(Snapshot s, bool dark, float scale, int width, int height, string opened = "", string told = "")
        {
            Bitmap b;
            DayView.Draw(s, dark, scale, width, height, Only(s, opened), Only(s, told), s.At, out b);
            return b;
        }

        static int TestPlan(string path, string outPath)
        {
            SessionParser p = Collector.ParseFile(path);
            SessionInfo s = SessionInfo.From(p, "C--Users-x-Desktop-Projects-Demo/s.jsonl", 0, 0);
            StringBuilder sb = new StringBuilder();
            sb.Append("title=" + s.Title + "\n");
            sb.Append("project=" + s.Project + "\n");
            sb.Append("assistant=" + (p.HasAssistant ? "yes" : "no") + "\n");
            sb.Append("step=" + s.Step + "\n");
            sb.Append("done=" + s.Done + "/" + s.Total + "\n");
            sb.Append("prompt=" + s.Prompt + "\n");
            for (int i = 0; i < p.Plan.Total; i++) sb.Append(p.Plan.Status[i] + " " + p.Plan.Steps[i] + "\n");
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            return 0;
        }

        static int Render(string dir)
        {
            Directory.CreateDirectory(dir);
            Snapshot s = new Collector().Collect(null);
            Collector.Save(s, Path.Combine(dir, "status.json"));
            Draw(s, dir);
            return 0;
        }

        // The pill (plain and hovered) and the card, dark and light, at the owner's 2 screens: the laptop (125 %, so
        // scale 1.25, a 1536 x 912 DIP work area) and the monitor (100 %, scale 1, 2560 x 1392).
        static void Draw(Snapshot s, string dir)
        {
            foreach (float scale in new float[] { 1.25f, 1f })
                foreach (bool dark in new bool[] { true, false })
                {
                    string t = (scale == 1f ? "monitor-" : "laptop-") + (dark ? "dark" : "light");
                    using (Bitmap b = Painter.Pill(s.Machines, dark, scale, false)) b.Save(Path.Combine(dir, "pill-" + t + ".png"));
                    using (Bitmap b = Painter.Pill(s.Machines, dark, scale, true)) b.Save(Path.Combine(dir, "pill-hover-" + t + ".png"));
                    using (Bitmap b = WorkAreaCard(s, dark, scale, scale == 1f ? 2560 : 1536, scale == 1f ? 1440 : 960, scale == 1f ? 2560 : 1536, scale == 1f ? 1352 : 872)) b.Save(Path.Combine(dir, "card-" + t + ".png"));
                    using (Bitmap b = DayCards(s, dark, scale, scale == 1f ? 2560 : 1920, scale == 1f ? 1387 : 1080)) b.Save(Path.Combine(dir, "details-" + t + ".png"));
                }
        }

        // The hover card as ShowCard sizes it on a monitor of monW x monH DIP whose work area is workW x workH DIP.
        internal static Bitmap WorkAreaCard(Snapshot s, bool dark, float scale, int monW, int monH, int workW, int workH)
        {
            Rectangle btn;
            return WorkAreaCard(s, dark, scale, monW, monH, workW, workH, out btn);
        }

        internal static Bitmap WorkAreaCard(Snapshot s, bool dark, float scale, int monW, int monH, int workW, int workH, out Rectangle btn)
        {
            Func<int, int> px = delegate(int dip) { return (int)Math.Round(dip * scale); };
            int cw = Painter.CardWidth(px(monW), px(workW), scale), ch = Painter.CardHeight(px(monH), px(workH), scale);
            return Painter.Card(s, false, dark, scale * Painter.CardZoom, cw, ch, -1, false, s.At, "", out btn);
        }

        // A busy sample: Atlas with 8 running jobs and 3 disks, Iris with 3, so the lists are long.
        public static Snapshot HeavySample()
        {
            Snapshot s = Sample();
            Machine ze = Named(s.Machines, "Atlas");
            ze.Disks.Add(new double[] { 1.6e12, 2e12 }); ze.Disks.Add(new double[] { 90e9, 500e9 });
            List<string> more = new List<string>();
            string[] titles = { "Draw the sample map", "Check the sample forms", "Sort the sample list", "Write the sample notes", "Run the sample build" };
            for (int i = 0; i < titles.Length; i++) more.Add("atlas|" + titles[i] + "|project-" + (i + 1) + "|D|Sonnet 5.6|high|05:3" + i + "|07:4" + i + "||running|" + i + "/6|");
            foreach (string t in new string[] { "Fix the sample docs", "Build the sample site", "Test the sample API" }) more.Add("iris|" + t + "|demo-site|B|Opus 5.6|max|05:10|08:20||running|1/3|");
            PlanFeed.Apply(s.Machines, PlanFeed.Parse(SampleFeedJson(s.At.AddMinutes(-3), more.ToArray())), s.At);
            Named(s.Machines, "Iris").ClaudeProcs = 3; ze.ClaudeProcs = 7;
            foreach (Machine m in s.Machines) Rules.Classify(m, s.At);
            return s;
        }

        // The sample with a 5th machine: Forge, a Linux server, on the last, wide card with a long plan.
        internal static Snapshot Sample5()
        {
            Snapshot s = Sample(); Machine f = TestFleet()[1]; DateTimeOffset now = s.At;
            f.HbKnown = true; f.Hb = true; f.LastSeen = now.AddMinutes(-1); f.ProbeOk = true; f.GhExit = 0; f.ClaudeIn = true;
            f.Cpu = 61; f.MemTotal = 68719476736; f.MemUsed = 30064771072; f.Disks.Add(new double[] { 700e9, 2000e9 }); f.OnAc = true; f.Uptime = 21 * 86400;
            f.ClaudeProcs = 2; f.Headless = 0; f.DockerState = "running"; f.Containers = 3;
            f.Usage = UsageInfo.Parse("Current session: 42% used · resets Nov 22, 3:10pm (America/New_York)\n@@UEND\n", now);
            new UptimeHistory().Apply(new List<Machine> { f }, now.ToUnixTimeSeconds(), TimeSpan.Zero);
            s.Machines.Add(f);
            PlanFeed.Apply(s.Machines, SampleFeed(now), now);
            foreach (Machine m in s.Machines) Rules.Classify(m, now);
            return s;
        }

        // What Rhea's ssh check and the tablet's debug bridge answer in the 7-machine sample.
        const string RheaAnswer = "@@UP 273600\r\n@@DISK 410000000000 1000000000000\r\n@@MEM 21474836480 34359738368\r\n@@POWER ac -\r\n@@CPU 34\r\n@@DOCKER none\r\n@@XEND\r\n";
        const string EchoAnswer = "OKAY\n  AC powered: false\n  USB powered: true\n  present: true\n  level: 84\n  scale: 100\nMemTotal:       11534336 kB\nMemAvailable:    4718592 kB\n" +
            "Filesystem      1K-blocks     Used Available Use% Mounted on\n/dev/block/dm-45 234881024 70464307 164416717  30% /data/user/0\n270000.55 1900000.10\n@@AEND\n";

        // The sample with 7 machines: Sample5, Rhea (a PC without a heartbeat) and Echo (the tablet), both read the way a round
        // reads them. answers: false = Rhea's check brought no hardware and the tablet is not connected.
        internal static Snapshot Sample7(bool answers)
        {
            Snapshot s = Sample5(); DateTimeOffset now = s.At; List<Machine> all = MachineConfig.Parse(SevenConfigJson).Fresh();
            Machine rhea = Named(all, "Rhea"), echo = Named(all, "Echo"); List<Machine> two = new List<Machine> { rhea, echo };
            Collector.ApplyRemote(rhea, new ProcResult { Exit = 0, Out = "@@PROCS 1\r\n@@HEADLESS 0\r\n@@AUTH gh=0 claude=true\r\n@@END\r\n" }, new ProcResult { Exit = 0, Out = answers ? RheaAnswer : "@@DOCKER none\r\n@@XEND\r\n" }, null, 20000, true, false);
            Collector.ApplyTablet(echo, new ProcResult { Out = answers ? EchoAnswer : "FAIL device 'echo-tablet:5555' not found" });
            rhea.HbKnown = true; rhea.Usage = UsageInfo.Parse("Current session: 7% used · resets Nov 22, 6pm (America/New_York)\n@@UEND\n", now);
            new UptimeHistory().Apply(two, now.ToUnixTimeSeconds(), TimeSpan.Zero);
            s.Machines.AddRange(two);
            PlanFeed.Apply(s.Machines, SampleFeed(now), now);
            foreach (Machine m in s.Machines) { Rules.PickHardware(m, now); Rules.Classify(m, now); }
            return s;
        }

        // The working rule (issue 333): Atlas works on a job, Selene on 1 check, Echo by a plan draft and Rhea by claude -p runs alone;
        // Iris has no work, Forge is cooling and Nyx is offline.
        internal static Snapshot SampleRule()
        {
            Snapshot s = Sample7(true); Machine selene = Named(s.Machines, "Selene"), nyx = Named(s.Machines, "Nyx"), echo = Named(s.Machines, "Echo"), rhea = Named(s.Machines, "Rhea"), forge = Named(s.Machines, "Forge");
            selene.ProbeOk = true; selene.ProbeError = ""; selene.Hb = true; selene.LastSeen = s.At.AddMinutes(-2); selene.CiKnown = true; selene.CiTotal = selene.CiOnline = 2; selene.CiBusy = 1; selene.CiBusyNames = new List<string> { "selene-1" };
            nyx.ProbeOk = false; nyx.ProbeError = "connection timed out"; echo.LastDraft = s.At.AddMinutes(-6); rhea.Day = null; rhea.RunningJobs = null; rhea.Headless = 2;
            forge.RunningJobs = 0; forge.Day.Running = 0; forge.Day.Jobs.RemoveAll(j => j.RunsNow); forge.Cooling = true; forge.NextCheck = s.At.AddMinutes(40);
            foreach (Machine m in new Machine[] { selene, nyx, echo, rhea, forge }) { Rules.PickHardware(m, s.At); Rules.Classify(m, s.At); }
            return s;
        }

        // A config.json with 3 machines, one of them not built in: the plan feed does not know it.
        static Snapshot Sample3()
        {
            Snapshot s = Sample(); Machine src = s.Machines[2];
            Machine bb = MachineConfig.FromText("{\"machines\":[{\"name\":\"Atlas\",\"kind\":\"local\"},{\"name\":\"Iris\",\"ssh\":\"okeanos\"},{\"name\":\"Build box\",\"code\":\"BB\",\"ssh\":\"build-box\",\"os\":\"Ubuntu 24.04\"}]}", null).Fresh()[2];
            bb.HbKnown = true; bb.Hb = true; bb.LastSeen = src.LastSeen; bb.ProbeOk = true; bb.GhExit = 0; bb.ClaudeIn = true; bb.Cpu = 12; bb.MemTotal = src.MemTotal; bb.MemUsed = src.MemUsed;
            bb.Disks.Add(new double[] { 120e9, 500e9 }); bb.ClaudeProcs = 0; bb.Headless = 0; bb.DockerState = "not_installed";
            s.Machines = new List<Machine> { s.Machines[0], s.Machines[1], bb }; PlanFeed.Apply(s.Machines, SampleFeed(s.At), s.At); Rules.Classify(bb, s.At);
            return s;
        }

        // PCs in every state, with and without a heartbeat badge: 1 and 2 work, 3 and 4 are idle, the plan feed does not know 5 and 6,
        // 7 is offline. Only 3 has nothing left to do; no account of 4 is signed in. whole: also 8, offline with a badge, and no
        // score read for 6; problems: this many warning lines on each.
        internal static Snapshot SampleRows(bool longNames, bool grouped, bool whole, int problems)
        {
            Snapshot s = new Snapshot(); DateTimeOffset now = s.At = Sample().At; s.OlympusOk = true; int?[] scores = { 96, 100, 71, 88, 83, whole ? (int?)null : 64, 35, 52 };
            for (int i = 0; i < (whole ? 8 : 7); i++)
            {
                bool beat = i % 2 == 0;
                Machine m = new Machine { Id = "pc" + (i + 1), Name = "PC " + (i + 1) + (longNames ? " in the meeting room upstairs" : ""), Code = "P" + (i + 1), Kind = i == 0 ? "local" : "win", Os = "Windows 11 Pro",
                    ProbeOk = i < 6, ProbeError = i < 6 ? "" : "timed out", HbKnown = true, Hb = beat, LastSeen = beat ? (DateTimeOffset?)now.AddMinutes(-2) : null, GhExit = 0, ClaudeIn = true, Score = new DayScore { Value = scores[i] } };
                m.Own = new Hardware { Cpu = 12 + 7 * i, MemUsed = (9 + i) * 1073741824.0, MemTotal = 34359738368, OnAc = true, Uptime = 273600 }; m.Own.Disks.Add(new double[] { (410 + 40 * i) * 1e9, 1e12 });
                m.Usage = UsageInfo.Parse("Current session: " + (7 + 6 * i) + "% used · resets Nov 22, 6pm (America/New_York)\n@@UEND\n", now);
                s.Machines.Add(m);
            }
            string[] ms = { "pc1 3/0 A B", "pc2 2/1 A", "pc3 4/0 A B", "pc4 1/0 A! B!", "pc7 0/0 A" };
            PlanFeed.Apply(s.Machines, PlanFeed.Parse(FeedJson(now.AddMinutes(-3), ms, new List<string> { "pc1|Run the sample checks|demo-app|A|Opus 5.6|max|05:20|07:00||running|3/5|",
                "pc2|Build the nightly sample|demo-app|A|Opus 5.6|high|05:30|06:20||running|2/3|", "pc2|Check the sample links|website|A|Haiku 5.5|medium||09:00||waiting|0/2|",
                "pc3|Fix the sample typos|docs-site|A|Haiku 5.5|low|01:15|02:00|01:40|succeeded|3/3|", "pc4|Write the sample report|docs-site|B|Opus 5.6|high||07:45||waiting|0/3|" })), now);
            foreach (Machine m in s.Machines) { Rules.PickHardware(m, now); Rules.Classify(m, now); for (int k = 0; k < problems; k++) m.Problems.Add("Disk " + (k + 1) + " is 9" + k + " % full"); }
            if (whole) s.Machines[7].HbBadge = "no heartbeat";
            if (grouped) s.Register = DeviceRegister.Parse("{\"kinds\":[\"PC\",\"tablet\",\"phone\"],\"devices\":[" + string.Join(",", s.Machines.ConvertAll(m => "{\"name\":\"" + m.Name + "\",\"kind\":\"PC\"}").ToArray()) + "]}");
            return s;
        }

        // The same 7 on a PC that lost its network: the other 6 are offline, for a reason as long as the widget keeps one.
        static Snapshot Lost7()
        {
            Snapshot s = Sample7(true);
            string why = Proc.FirstLine("ssh: connect to host sample-host.example port 22: Connection timed out, a made-up reason that is just as long as the longest one the widget keeps");
            foreach (Machine m in s.Machines) if (m.Kind != "local") { m.ProbeOk = false; m.ProbeError = why; Rules.Classify(m, s.At); }
            return s;
        }

        // The 7 with long tasks: 1 of over 60 characters, and 1 that is a single word with no room anywhere.
        static Snapshot LongTasks()
        {
            Snapshot s = Sample7(true); string[] more = { "iris|Compare every sample invoice of the last 3 quarters with its order, its payment and its refund|demo-api|A|Opus 5.6|high|05:10|08:20||running|1/3|",
                "echo|samples/pages/landing/compare-the-old-and-the-new-version-of-the-page-with-each-other-and-again|website|A|Opus 5.6|high|05:15|08:25||running|1/3|" };
            PlanFeed.Apply(s.Machines, PlanFeed.Parse(SampleFeedJson(s.At.AddMinutes(-3), more)), s.At); foreach (Machine m in s.Machines) Rules.Classify(m, s.At);
            return s;
        }

        // The sample fleet with a register (PC, tablet, phone) and a made-up phone Lyra; includeUnknown leaves Rhea out
        // of the register so the "Not in the register" fallback group is covered too.
        internal static Snapshot SampleGrouped(bool includeUnknown)
        {
            Snapshot s = Sample7(true); DateTimeOffset now = s.At;
            Machine lyra = new Machine { Name = "Lyra", Code = "LY", Kind = "android", Via = "Atlas", Device = "lyra-phone:5555", Os = "Android 15" };
            Collector.ApplyTablet(lyra, new ProcResult { Out = EchoAnswer });
            new UptimeHistory().Apply(new List<Machine> { lyra }, now.ToUnixTimeSeconds(), TimeSpan.Zero);
            s.Machines.Add(lyra); PlanFeed.Apply(s.Machines, SampleFeed(now), now);   // the plan feed does not know it
            Rules.PickHardware(lyra, now); Rules.Classify(lyra, now);
            string extra = includeUnknown ? "" : ",{\"name\":\"Rhea\",\"kind\":\"PC\"}";
            string json = "{\"kinds\":[\"PC\",\"tablet\",\"phone\"],\"devices\":["
                + "{\"name\":\"Atlas\",\"kind\":\"PC\"},{\"name\":\"Iris\",\"kind\":\"PC\"},{\"name\":\"Selene\",\"kind\":\"PC\"},"
                + "{\"name\":\"Nyx\",\"kind\":\"PC\"},{\"name\":\"Forge\",\"kind\":\"PC\"},"
                + "{\"name\":\"Echo\",\"kind\":\"tablet\"},{\"name\":\"Lyra\",\"kind\":\"phone\"}" + extra + "]}";
            s.Register = DeviceRegister.Parse(json);
            return s;
        }

        // The made-up plan feed of the samples and tests (README.md "Plan feed"), all on the sample's day. Forge shows only
        // on the 5-machine fleet, Rhea and Echo on the 7-machine one; Nyx and Echo have no job. Each job: machine|title|repo|account|model|effort|start|ETA|end|state|
        // checks passed/total|note.
        static readonly string[] SampleJobs = {
            "atlas|Run the sample checks|demo-app|A|Opus 5.6|max|05:20|07:00||running|3/5|",
            "atlas|Make the landing page faster|website|B|Opus 5.6|high|05:41|06:30||running|1/4|",
            "atlas|Move the sample data to the new tables|demo-api|C|Sonnet 5.6|max|04:10|05:45||failed|2/6|late, still running",
            "atlas|Check the sample links|website|B|Haiku 5.5|medium|03:05|03:30|03:52|failed|4/4|passed late 03:52",
            "atlas|Write the release notes|demo-app|A|Sonnet 5.6|max||08:15||waiting|0/3|",
            "atlas|Update the sample pictures|docs-site|D|Haiku 5.5|medium||09:00||waiting|0/2|",
            "atlas|Draw the sample chart|demo-app|B|Opus 5.6|max||10:30||waiting|0/4|",
            "atlas|Fix the sample typos|docs-site|A|Haiku 5.5|low|01:15|02:00|01:40|succeeded|3/3|",
            "atlas|Add a search box to the docs|docs-site|D|Opus 5.6|high|01:45|03:00|02:35|succeeded|5/5|",
            "atlas|Upgrade the sample packages|demo-api|A|Sonnet 5.6|max|04:00|05:00|04:50|succeeded|4/4|",
            "forge|Build the nightly sample|demo-app|D|Opus 5.6|max|05:30|06:20||running|2/3|",
            "forge|Load test the sample API|demo-api|B|Sonnet 5.6|high|02:00|04:00|03:41|failed|1/4|3 checks failed",
            "forge|Clean the sample cache|demo-app|A|Haiku 5.5|low||11:00||waiting|0/1|",
            "forge|Check the sample backups|demo-api|D|Opus 5.6|high|05:05|07:15||running|1/2|",
            "forge|Sort the sample photos|website|A|Haiku 5.5|low||08:45||waiting|0/2|",
            "forge|Compare the sample prices|website|B|Sonnet 5.6|medium||09:30||waiting|0/3|",
            "forge|Import the sample orders|demo-api|D|Opus 5.6|max|00:40|02:00|01:31|succeeded|4/4|",
            "forge|Shrink the sample images|website|A|Haiku 5.5|medium|03:00|03:45|03:20|succeeded|2/2|",
            "forge|Rename the sample tables|demo-api|B|Sonnet 5.6|high|04:10|05:00|04:44|succeeded|3/3|",
            "iris|Write the sample report|docs-site|A|Opus 5.6|high||07:45||waiting|0/3|",
            "iris|Publish the sample package|demo-api|A|Sonnet 5.6|max|04:40|05:15|05:02|failed|2/3|the package name is taken",
            "iris|Test the sample form|website|B|Opus 5.6|max|03:50|04:30|04:05|succeeded|3/3|",
            "iris|Translate the sample page|website|B|Haiku 5.5|medium|02:10|03:00|02:48|succeeded|2/2|",
            "selene|Record the sample demo|demo-app|A|Opus 5.6|max|02:00|02:45|02:20|succeeded|2/2|",
            "selene|Build the sample Mac app|demo-app|B|Sonnet 5.6|high||08:00||waiting|0/4|",
            "rhea|Build the sample tablet app|demo-app|B|Opus 5.6|high|05:15|06:45||running|2/4|" };
        // Per machine: its id, last24h succeeded/failed, its accounts (! not ready; active = a job of it still runs there).
        static readonly string[] SampleMachines = { "atlas 7/2 A B C D E! F", "forge 4/1 A B D", "iris 2/1 A B F!", "selene 1/0 A B", "nyx 0/0 A", "rhea 1/0 B", "echo 0/0 A" };

        internal static string SampleFeedJson(DateTimeOffset at, params string[] more)
        {
            List<string> all = new List<string>(SampleJobs); all.AddRange(more);
            return FeedJson(at, SampleMachines, all);
        }

        // A plan feed of these machine and job lines (SampleMachines, SampleJobs).
        static string FeedJson(DateTimeOffset at, string[] machines, List<string> all)
        {
            Func<string, object> time = delegate(string t) { return t.Length == 0 ? null : "2026-11-22T" + t + ":00-06:00"; };
            string[] states = { "succeeded", "failed", "running", "waiting" };
            List<object> ms = new List<object>();
            foreach (string line in machines)
            {
                string[] w = line.Split(' '), last = w[1].Split('/');
                List<object> accounts = new List<object>(), jobs = new List<object>(); int[] n = new int[4];
                for (int i = 2; i < w.Length; i++)
                    accounts.Add(new Dictionary<string, object> { { "name", "Account " + w[i][0] }, { "ready", !w[i].EndsWith("!", StringComparison.Ordinal) }, { "active", all.Exists(delegate(string j) { string[] x = j.Split('|'); return x[0] == w[0] && x[3][0] == w[i][0] && (x[9] == "running" || x[11].EndsWith("still running", StringComparison.Ordinal)); }) } });
                foreach (string j in all)
                {
                    string[] x = j.Split('|'); if (x[0] != w[0]) continue;
                    string[] c = x[10].Split('/'); n[Array.IndexOf(states, x[9])]++;
                    jobs.Add(new Dictionary<string, object> { { "id", "J" + (jobs.Count + 1) }, { "title", x[1] }, { "repo", x[2] }, { "account", "Account " + x[3] }, { "model", x[4] }, { "effort", x[5] },
                        { "start", time(x[6]) }, { "eta", time(x[7]) }, { "end", time(x[8]) }, { "state", x[9] }, { "checksPassed", int.Parse(c[0]) }, { "checksTotal", int.Parse(c[1]) }, { "note", x[11] } });
                }
                ms.Add(new Dictionary<string, object> { { "id", w[0] }, { "accounts", accounts }, { "jobs", jobs },
                    { "day", new Dictionary<string, object> { { "planned", jobs.Count }, { "succeeded", n[0] }, { "failed", n[1] }, { "running", n[2] }, { "waiting", n[3] } } },
                    { "last24h", new Dictionary<string, object> { { "succeeded", int.Parse(last[0]) }, { "failed", int.Parse(last[1]) } } } });
            }
            return J.Write(new Dictionary<string, object> { { "schema", 1 }, { "generatedAt", at.ToString("o") }, { "machines", ms } });
        }
        static PlanFeed SampleFeed(DateTimeOffset now) { return PlanFeed.Parse(SampleFeedJson(now.AddMinutes(-3))); }

        // A machine of a list by its name (the samples and tests, so a change in the built-in order breaks nothing).
        static Machine Named(List<Machine> ms, string name)
        {
            Machine m = ms.Find(delegate(Machine x) { return x.Name == name; });
            if (m == null) throw new InvalidOperationException("no machine named " + name);
            return m;
        }

        // The made-up fleet every test mode, --selftest, --render-sample and config.example.json use: no real machine,
        // seat, ssh alias, runner or address (the repo is public; the real ones live only in the owner's config.json).
        // Each machine has a former name, so the rename mapping is tested too.
        const string SampleFour = "{\r\n  \"machines\": [\r\n"
            + "    { \"name\": \"Atlas\", \"code\": \"AT\", \"kind\": \"local\", \"os\": \"Windows 11 Home\", \"seat\": \"pallas\", \"former\": [\"Kronos\"], \"icon\": \"bolt\", \"runners\": [\"kronos-\", \"atlas-\", \"build-pc-\", \"ops-pc-\", \"build-runner-\", \"ops-runner-\"] },\r\n"
            + "    { \"name\": \"Iris\", \"code\": \"IR\", \"id\": \"desktop-demo01\", \"host\": \"desktop-demo01.test\", \"ssh\": \"okeanos\", \"kind\": \"win\", \"os\": \"Windows 11 Pro\", \"seat\": \"okeanos\", \"former\": [\"Okeanos\"], \"icon\": \"prongs\", \"runners\": [\"okeanos-\", \"iris-\", \"desktop-demo01-\", \"lab-runner-\"] },\r\n"
            + "    { \"name\": \"Selene\", \"code\": \"SE\", \"ssh\": \"hyperion\", \"kind\": \"unix\", \"os\": \"macOS (M4)\", \"seat\": \"eurybia\", \"former\": [\"Hyperion\"], \"icon\": \"sun\", \"runners\": [\"hyperion-\", \"selene-\", \"mac-demo-\"] },\r\n"
            + "    { \"name\": \"Nyx\", \"code\": \"NY\", \"ssh\": \"krios\", \"kind\": \"win\", \"os\": \"Windows 10 Pro\", \"seat\": \"krios\", \"former\": [\"Krios\"], \"icon\": \"sword\", \"runners\": [\"krios-\", \"nyx-\"] }";
        // The tablet, read through Atlas's debug bridge.
        const string SampleTablet = ",\r\n    { \"name\": \"Echo\", \"code\": \"EC\", \"kind\": \"android\", \"via\": \"Atlas\", \"device\": \"echo-tablet:5555\", \"os\": \"Android 16\" }";
        const string SampleEnd = "\r\n  ],\r\n"
            + "  \"runnerSources\": [\"orgs/example-org\", \"repos/example-org/demo-app\"],\r\n"
            + "  \"scoresUrl\": \"https://dashboard.example.com/api/scores/today\",\r\n"
            + "  \"planFeed\": { \"machine\": \"Selene\", \"path\": \"~/plan-feed.json\" }\r\n"
            + "}\r\n";

        public const string SampleConfigJson = SampleFour + SampleEnd;
        // What a new config.example.json holds: the 4 machines and a tablet.
        public const string ExampleConfigJson = SampleFour + SampleTablet + SampleEnd;
        // 7 machines: the 4, a Linux server, a Windows PC without a heartbeat and the tablet.
        const string SevenConfigJson = SampleFour
            + ",\r\n    { \"name\": \"Forge\", \"code\": \"FG\", \"ssh\": \"forge\", \"kind\": \"unix\", \"os\": \"Ubuntu 22.04\", \"seat\": \"forge\", \"runners\": [\"forge-\"] }"
            + ",\r\n    { \"name\": \"Rhea\", \"code\": \"RH\", \"ssh\": \"rhea\", \"kind\": \"win\", \"os\": \"Windows 11 Pro\", \"seat\": \"rhea\" }" + SampleTablet + SampleEnd;

        internal static MachineConfig SampleConfig() { return MachineConfig.Parse(SampleConfigJson); }

        // The tests' fleet: the sample 4 with a made-up Linux machine (Forge) second, so the tests keep 5 machines in
        // every state. Never shown by the widget or --render-sample.
        static List<Machine> TestFleet()
        {
            List<Machine> l = Machine.All();
            Machine f = new Machine(); f.Name = "Forge"; f.Code = "FG"; f.Alias = "forge"; f.Kind = "unix"; f.Os = "Ubuntu 22.04"; f.Seat = "forge"; f.Runners = new string[] { "forge-" };
            l.Insert(1, f);
            return l;
        }

        // Only for the sample: the first-run state (before the first round ends), a card squeezed by a short screen
        // and the right-click menu.
        static void DrawExtras(string dir)
        {
            // The all-machines window, drawn without showing it: everything, and filtered (Windows, busiest CPU first).
            foreach (string[] v in new string[][] { new string[] { "all-machines", "", "", "" }, new string[] { "all-machines-filtered", "windows", "", "cpu" } })
            {
                Settings ws = new Settings(); ws.ViewSearch = v[1]; ws.ViewState = v[2]; ws.ViewSort = v[3];
                using (AllMachinesForm f = new AllMachinesForm(ws))
                {
                    // Shown fully transparent, off every screen and out of the taskbar: the list draws its rows only once shown.
                    f.NoSave = true; f.StartPosition = FormStartPosition.Manual; f.ShowInTaskbar = false; f.Opacity = 0;
                    f.Location = new Point(-32000, -32000);
                    f.SetData(Sample());
                    f.Show(); Application.DoEvents();
                    using (Bitmap b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size)); b.Save(Path.Combine(dir, v[0] + ".png")); }
                    f.Close();
                }
            }
            // Just after a restart while GitHub's hourly calls are short (issue 337).
            foreach (bool dark in new bool[] { true, false })
                using (Bitmap b = Painter.Card(ShortSample(), false, dark, 1.25f, 1128)) b.Save(Path.Combine(dir, "calls-short-card-laptop-" + (dark ? "dark" : "light") + ".png"));
            // A config.json with 3 machines, one of them not built in (its badge is its first letter).
            {
                Snapshot c3 = Sample3();
                using (Bitmap b = Painter.Pill(c3.Machines, true, 1.25f, false)) b.Save(Path.Combine(dir, "config-3-pill-laptop-dark.png"));
                using (Bitmap b = Painter.Card(c3, false, true, 1.25f, 1128)) b.Save(Path.Combine(dir, "config-3-card-laptop-dark.png"));
            }
            // The 80% x 80% card on both screens at 100 % and 150 %, and the busy sample at the owner's 2 screens
            // (monitor, then work area: the top strip and the taskbar take the rest).
            foreach (bool dark in new bool[] { true, false })
            {
                string t = dark ? "dark" : "light";
                foreach (float scale in new float[] { 1f, 1.5f })
                {
                    string pc = scale == 1f ? "100" : "150";
                    using (Bitmap b = WorkAreaCard(Sample(), dark, scale, 1536, 960, 1536, 872)) b.Save(Path.Combine(dir, "card-full-laptop-" + pc + "-" + t + ".png"));
                    using (Bitmap b = WorkAreaCard(Sample(), dark, scale, 2560, 1440, 2560, 1352)) b.Save(Path.Combine(dir, "card-full-dell-" + pc + "-" + t + ".png"));
                }
                using (Bitmap b = WorkAreaCard(HeavySample(), dark, 1.25f, 1536, 960, 1536, 872)) b.Save(Path.Combine(dir, "card-heavy-laptop-" + t + ".png"));
                using (Bitmap b = WorkAreaCard(Sample(), dark, 1f, 1000, 1440, 1000, 1352)) b.Save(Path.Combine(dir, "card-narrow-" + t + ".png"));
                using (Bitmap b = WorkAreaCard(HeavySample(), dark, 1f, 2560, 1440, 2560, 1352)) b.Save(Path.Combine(dir, "card-heavy-monitor-" + t + ".png"));
            }
            // 7 machines, a PC without a heartbeat and a tablet among them; "unread": neither gave a reading. 1280x720 at 150 % is a
            // 1920x1080 px screen.
            foreach (bool dark in new bool[] { true, false })
            {
                string t = dark ? "-dark.png" : "-light.png"; Snapshot seven = Sample7(true);
                foreach (float scale in new float[] { 1f, 1.5f })
                {
                    string pc = scale == 1f ? "100" : "150";
                    using (Bitmap b = Painter.Pill(seven.Machines, dark, scale, false)) b.Save(Path.Combine(dir, "seven-pill-" + pc + t));
                    using (Bitmap b = DayCards(seven, dark, scale, scale == 1f ? 2560 : 1920, scale == 1f ? 1387 : 1008)) b.Save(Path.Combine(dir, "seven-details-" + pc + t));
                }
                using (Bitmap b = WorkAreaCard(seven, dark, 1f, 1920, 1080, 1920, 992)) b.Save(Path.Combine(dir, "seven-card-1920x1080-100" + t));
                using (Bitmap b = WorkAreaCard(seven, dark, 1.5f, 1280, 720, 1280, 632)) b.Save(Path.Combine(dir, "seven-card-1920x1080-150" + t));
                using (Bitmap b = WorkAreaCard(seven, dark, 1f, 2560, 1440, 2560, 1352)) b.Save(Path.Combine(dir, "seven-card-2560x1440-100" + t));
                using (Bitmap b = WorkAreaCard(Sample7(false), dark, 1f, 1920, 1080, 1920, 992)) b.Save(Path.Combine(dir, "seven-card-unread" + t));
                using (Bitmap b = DayCards(Sample7(false), dark, 1.5f, 1920, 1008)) b.Save(Path.Combine(dir, "seven-details-unread" + t));
                foreach (string who in new string[] { "Rhea", "Echo" })
                {
                    Rectangle nb; Rectangle[] at; int i = seven.Machines.FindIndex(m => m.Name == who);
                    using (Bitmap b = Painter.Card(seven, false, dark, 1.5f * Painter.CardZoom, 2304, 1308, -1, false, seven.At, "", Only(seven, who), out nb, out at))
                    using (Bitmap c = b.Clone(Rectangle.Intersect(new Rectangle(Point.Empty, b.Size), Rectangle.Inflate(at[i], 12, 12)), b.PixelFormat)) c.Save(Path.Combine(dir, "seven-tile-" + who.ToLowerInvariant() + t));
                }
            }
            // PCs in every state, with and without a heartbeat badge (issue 332), on a 1920x1080 px screen at 150 %.
            Snapshot every = SampleRows(true, false, false, 0);
            using (Bitmap b = Painter.Pill(every.Machines, true, 1.5f, false)) b.Save(Path.Combine(dir, "rows-pill-150-dark.png"));
            using (Bitmap b = WorkAreaCard(every, true, 1.5f, 1280, 720, 1280, 672)) b.Save(Path.Combine(dir, "rows-card-150-dark.png"));
            using (Bitmap b = WorkAreaCard(SampleRows(false, false, false, 0), true, 1.5f, 1280, 720, 1280, 672)) b.Save(Path.Combine(dir, "rows-card-short-names-150-dark.png"));
            using (Bitmap b = WorkAreaCard(SampleRule(), true, 1.5f, 1280, 720, 1280, 672)) b.Save(Path.Combine(dir, "work-rule-150-dark.png"));
            using (Bitmap b = DayCards(every, true, 1.5f, 1920, 960)) b.Save(Path.Combine(dir, "rows-details-150-dark.png"));
            // Machines grouped from the 1 register (PC, tablet, phone and Not in the register) at the widget's sizes.
            foreach (bool dark in new bool[] { true, false })
            {
                string t = dark ? "-dark.png" : "-light.png"; Snapshot grp = SampleGrouped(true);
                using (Bitmap b = WorkAreaCard(grp, dark, 1.25f, 1536, 960, 1536, 872)) b.Save(Path.Combine(dir, "grouped-card-laptop" + t));
                using (Bitmap b = WorkAreaCard(grp, dark, 1.5f, 1280, 720, 1280, 632)) b.Save(Path.Combine(dir, "grouped-card-1920x1080-150" + t));
                using (Bitmap b = WorkAreaCard(grp, dark, 1f, 2560, 1440, 2560, 1352)) b.Save(Path.Combine(dir, "grouped-card-monitor" + t));
                using (Bitmap b = DayCards(grp, dark, 1.25f, 1920, 1080)) b.Save(Path.Combine(dir, "grouped-details-laptop" + t));
                using (Bitmap b = DayCards(grp, dark, 1f, 2560, 1387)) b.Save(Path.Combine(dir, "grouped-details-monitor" + t));
            }
            // The extended view with 5 machines, a busy plan closed and open, without a plan feed, with an old one, and with how
            // Atlas's score was made.
            Snapshot none = Sample(), old = Sample(); PlanFeed.Apply(none.Machines, null, none.At); PlanFeed.Apply(old.Machines, PlanFeed.Parse(SampleFeedJson(old.At.AddMinutes(-42))), old.At);
            foreach (Snapshot x in new Snapshot[] { none, old }) foreach (Machine m in x.Machines) Rules.Classify(m, x.At);
            Action<string, Snapshot, bool, bool, string> day = delegate(string what, Snapshot x, bool laptop, bool dark, string opened)
            {
                using (Bitmap b = DayCards(x, dark, laptop ? 1.25f : 1f, laptop ? 1920 : 2560, laptop ? 1080 : 1387, opened)) b.Save(Path.Combine(dir, "details-" + what + (laptop ? "-laptop-" : "-monitor-") + (dark ? "dark" : "light") + ".png"));
            };
            foreach (bool laptop in new bool[] { true, false }) { day("5", Sample5(), laptop, true, ""); day("busy", HeavySample(), laptop, true, ""); }
            day("opened", HeavySample(), true, true, "Atlas"); day("no-feed", none, true, true, ""); day("old-feed", old, true, true, "");
            foreach (bool dark in new bool[] { true, false })
            {
                using (Bitmap b = DayCards(Sample(), dark, 1.25f, 1920, 1080, "", "Atlas")) b.Save(Path.Combine(dir, "details-score-laptop-" + (dark ? "dark" : "light") + ".png"));
                using (Bitmap b = DayCards(Sample(), dark, 1f, 2560, 1387, "", "Atlas")) b.Save(Path.Combine(dir, "details-score-monitor-" + (dark ? "dark" : "light") + ".png"));
            }
            Snapshot first = Widget.Placeholder(true);
            day("first-run", first, true, true, "");
            foreach (bool dark in new bool[] { true, false })
            {
                string t = dark ? "dark" : "light";
                using (Bitmap b = Painter.Pill(first.Machines, dark, 1.25f, false)) b.Save(Path.Combine(dir, "first-run-pill-laptop-" + t + ".png"));
                using (Bitmap b = Painter.Card(first, false, dark, 1.25f, 1128)) b.Save(Path.Combine(dir, "first-run-card-laptop-" + t + ".png"));
                using (Bitmap b = Painter.Card(Sample(), true, dark, 1.25f, 640)) b.Save(Path.Combine(dir, "squeezed-card-laptop-" + t + ".png"));
                foreach (float scale in new float[] { 1.25f, 1f })
                    using (Bitmap b = Painter.Pill(Sample().Machines, dark, scale, false, true)) b.Save(Path.Combine(dir, "compact-pill-" + (scale == 1f ? "monitor-" : "laptop-") + t + ".png"));
                Rectangle nb; Snapshot sn = Sample();
                using (Bitmap b = Painter.Card(sn, false, dark, 1.25f, 1128, 3, false, sn.At, "Alerts snoozed until tomorrow 08:00", out nb)) b.Save(Path.Combine(dir, "snoozed-card-laptop-" + t + ".png"));
                foreach (float scale in new float[] { 1.25f, 1f })
                    using (ContextMenuStrip menu = Widget.BuildMenu(dark, scale, new Widget.MenuHandlers()))
                    {
                        Size sz = menu.GetPreferredSize(Size.Empty);
                        menu.Size = sz;
                        menu.Items[1].Select();   // shows the hover highlight on the second item
                        using (Bitmap b = new Bitmap(sz.Width, sz.Height))
                        {
                            menu.DrawToBitmap(b, new Rectangle(Point.Empty, sz));
                            b.Save(Path.Combine(dir, "menu-" + (scale == 1f ? "monitor-" : "laptop-") + t + ".png"));
                        }
                    }
            }
        }

        // The sample just after a restart while GitHub's hourly calls are short: its runner list was read at 05:38 by the widget before.
        static Snapshot ShortSample() { return ShortSample(Sample(), "short"); }
        // The same for any made-up fleet s. how: "short"; "old" = short, and the list is over 60 minutes old; "failed" = the calls are not
        // short, but the read failed.
        internal static Snapshot ShortSample(Snapshot s, string how)
        {
            s.OlympusOk = true; string file = Path.Combine(Path.GetTempPath(), "mw-runners-sample-" + Guid.NewGuid().ToString("N") + ".json");
            const string list = "{\"total_count\":3,\"runners\":[{\"name\":\"atlas-1\",\"status\":\"online\",\"busy\":true},{\"name\":\"atlas-2\",\"status\":\"online\",\"busy\":false},{\"name\":\"iris-1\",\"status\":\"online\",\"busy\":false}]}";
            RunnerLists after = new RunnerLists(file); object[] rs;
            try
            {
                string[] src = { "orgs/example-org" };
                new RunnerLists(file).Read(src, null, s.At.AddMinutes(how == "old" ? -61 : -22), delegate { return new ProcResult { Exit = 0, Out = list }; });
                rs = after.Read(src, how == "failed" ? (DateTimeOffset?)null : s.At.AddMinutes(20), s.At, delegate { return new ProcResult { Exit = 1 }; });
            }
            finally { if (File.Exists(file)) File.Delete(file); }
            s.CallsShortUntil = after.ShortUntil;
            foreach (Machine m in s.Machines)
            {
                m.CiKnown = false; m.CiTotal = m.CiOnline = m.CiBusy = 0; m.CiBusyNames.Clear();
                if (m.Name == "Atlas" || m.Name == "Iris") m.Runners = new string[] { m.Name.ToLowerInvariant() + "-" };
            }
            if (rs != null) Collector.MergeRunners(s.Machines, rs, after.KeptAt, after.Part);
            // GitHub refused the sign-in check of Iris too, which was signed in before.
            foreach (Machine m in s.Machines) { m.Problems.Clear(); Rules.SignInWhileShort(m, new Machine { GhExit = 0 }); Rules.Classify(m, s.At); }
            return s;
        }

        // --render-sample <dir>: the same images from fixed sample data that shows every state: working (3 jobs and
        // a claude -p run), idle with a stale heartbeat and a signed-out gh, offline (ssh failed) and offline (not
        // checked yet), with Olympus not answering. Needs no network.
        public static Snapshot Sample()
        {
            DateTimeOffset now = new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
            Snapshot s = new Snapshot(); s.Machines = Machine.All(); s.At = now; s.OlympusOk = false; s.OlympusError = "timed out";
            foreach (Machine m in s.Machines)
            {
                m.HbKnown = true; m.Hb = true; m.LastSeen = now.AddMinutes(-2); m.ProbeOk = true; m.GhExit = 0; m.ClaudeIn = true;
                m.Cpu = 23; m.MemTotal = 34359738368; m.MemUsed = 17179869184; m.Disks.Add(new double[] { 300e9, 1000e9 });
                m.OnAc = true; m.Uptime = 2 * 86400; m.ClaudeProcs = 1; m.Headless = 0; m.DockerState = "not_installed";
            }
            // The sample 4, found by name; Atlas also runs 1 claude -p (the work-hours
            // run itself is tested on --test-ux's fleet).
            Machine ze = Named(s.Machines, "Atlas"), po = Named(s.Machines, "Iris"), he = Named(s.Machines, "Selene"), ar = Named(s.Machines, "Nyx");
            ze.ClaudeProcs = 4; ze.Battery = 80; ze.DockerState = "running"; ze.Containers = 5; ze.DockerRunners = 3; ze.DockerRunnersUp = 3;
            ze.CiKnown = true; ze.CiTotal = 4; ze.CiOnline = 4; ze.CiBusy = 1; ze.CiBusyNames.Add("runner-1");
            ze.Headless = 1;
            ze.Work = WorkInfo.Parse("@@WDOCK runner-1|Up 5 hours\n@@WDOCK runner-2|Up 5 hours\n@@WDOCK runner-3|Up 5 hours\n@@WDOCK cache|Up 2 days\n@@WDOCK db|Up 2 days\n@@WEND\n");
            po.Work = WorkInfo.Parse("@@WEND\n");
            ze.Usage = UsageInfo.Parse("Current session: 18% used · resets Nov 22, 4:20pm (America/New_York)\nCurrent week (all models): 64% used · resets Nov 25, 3pm (America/New_York)\n@@UACCT owner@example.com|Example Labs\n@@UEND\n", now);
            po.Usage = UsageInfo.Parse("Current session: 0% used · resets Nov 22, 5pm (America/New_York)\nCurrent week (all models): 31% used · resets Nov 27, 9am (America/New_York)\n@@UEND\n", now);
            // The compute pool's job and pace, and Docker from the ssh probe where the heartbeat has no Docker line.
            Collector.ParseExtras(ze, "@@POOL {\"kind\":\"issue\",\"repo\":\"Example/demo-app\",\"issue\":147}\n@@PACEJ {\"target\":70}\n@@LIMJ {\"pct\":64}\n");
            po.DockerState = ""; Collector.ParseExtras(po, "@@DOCKER up\n@@DOCK build-runner-1\n@@DOCK build-runner-2\n@@DOCK build-runner-3\n@@DOCK buildkit-cache\n@@DOCK postgres-dev\n@@DOCK redis-queue\n@@POOL\n@@PACEJ {\"target\":80}\n@@LIMJ {\"pct\":31}\n");
            po.LastSeen = now.AddMinutes(-9); po.GhExit = 1; po.Disks[0] = new double[] { 930e9, 1000e9 };
            // A failed probe leaves no process counts; the sign-in results stay from the last check.
            he.ProbeOk = false; he.ProbeError = "kex_exchange_identification: read: Connection reset by peer"; he.ClaudeProcs = null; he.Headless = null;
            ar.ProbeOk = null; ar.HbKnown = false; ar.Hb = false; ar.ClaudeProcs = null; ar.Headless = null; ar.GhExit = null; ar.ClaudeIn = null;
            ar.Cpu = ar.MemTotal = ar.MemUsed = ar.Uptime = null; ar.OnAc = null; ar.Disks.Clear();
            PlanFeed.Apply(s.Machines, SampleFeed(now), now);
            foreach (Machine m in s.Machines) Rules.Classify(m, now);
            SampleHistory(now.ToUnixTimeSeconds()).Apply(s.Machines, now.ToUnixTimeSeconds(), TimeSpan.Zero);
            // Today's scores (issue 149): Atlas green, Iris red (AI pace and CI not measured), Selene none yet and
            // Nyx not listed, so both show "–".
            Scores.Apply(s.Machines, true, Scores.Parse(SampleScoresJson(now)), now.AddMinutes(-3), "", now);
            return s;
        }

        // A made-up dashboard answer in the shape GET /api/scores/today sends: each part's
        // points are its share of what it could earn, its weight scaled up to 100 over the parts measured today.
        internal static string SampleScoresJson(DateTimeOffset now)
        {
            string[] keys = { "shipped", "busy", "pace", "quality", "ci", "health" };
            string[] labels = { "Shipped work", "Busy time", "AI pace", "Quality", "CI service", "Health" };
            int[] w = { 30, 20, 20, 15, 10, 5 };
            // The dashboard's own texts: a measured part's detail, with
            // "Lost N points: " before it when it lost some; a part not measured today says what was missing.
            string[] missing = { "No worker or attributed merge count reported", "No working-minute history reported",
                "No comparable midnight and current weekly quota readings or daily target", "No attributed PR quality or completed pool run reported",
                "No completed jobs on this machine\u2019s runners", "Online minutes or active problem count unavailable" };
            object[][] rows = {
                // Atlas shipped more than its target (issue 162: "10 PRs (target 4.5)", not "10 / 4.5").
                new object[] { "kronos", "Atlas", new double?[] { 1, 0.85, 1, 0.8, 0.7, 0.6 }, new string[] { "10 / 4.5 attributed merged PRs", "612 / 720 minutes working", "35 weekly percentage points used, 35 planned so far", "8 / 10 PRs kept", "7 / 10 completed runner jobs succeeded", "720 / 720 minutes online, 4 active problems" } },
                new object[] { "okeanos", "Iris", new double?[] { 0.2, 0.5, null, 0.6, null, 0.6 }, new string[] { "1 / 5 attributed merged PRs", "360 / 720 minutes working", "", "3 / 5 PRs kept", "", "504 / 720 minutes online, 2 active problems" } },
                new object[] { "hyperion", "Selene", new double?[] { null, null, null, null, null, null }, new string[6] } };
            // How each score was made, in the dashboard's wording; Nyx has no answer, so its card cannot say it.
            const string method = "Add up the points of every part (Shipped work 30, Busy time 20, AI pace 20, Quality 15, CI service 10, Health 5), each times the share of its target that was reached; a part without data is left out and the others are scaled up to 100.";
            const string rule = " Rule: high = every part measured and no AI use split, low = half the parts or fewer, medium = the rest.";
            string period = "2026-11-21 05:53 to 2026-11-22 05:53", site = "https://dashboard.example.com/";
            Dictionary<string, string[]> how = new Dictionary<string, string[]>();
            how["kronos"] = new string[] { "89 of 100", method, "10 finished checks (6 more cancelled, skipped or neutral: not counted); 10 merged pull requests; 96 readings of its state (online, busy); AI use of 2 accounts (Account A, Account B)", period,
                "Medium: 6 of 6 parts measured, AI use split between machines by pull requests." + rule, site + "scores (card Atlas) and " + site + "m/atlas" };
            how["okeanos"] = new string[] { "40 of 100", method, "no finished check; 1 merged pull request; 96 readings of its state (online, busy)", period, "Medium: 4 of 6 parts measured (not AI pace, CI service)." + rule, site + "scores (card Iris) and " + site + "m/iris" };
            how["hyperion"] = new string[] { "No score: Not enough data yet", method, "no finished check; 0 merged pull requests; 0 readings of its state (online, busy)", period,
                "Low: 0 of 6 parts measured (not Shipped work, Busy time, AI pace, Quality, CI service, Health)." + rule, site + "scores (card Selene) and " + site + "m/selene" };
            List<object> ms = new List<object>();
            foreach (object[] row in rows)
            {
                double?[] sh = (double?[])row[2]; string[] what = (string[])row[3];
                double measured = 0; for (int i = 0; i < 6; i++) if (sh[i].HasValue) measured += w[i];
                List<object> parts = new List<object>(); double total = 0, worst = -1; string weakest = null;
                for (int i = 0; i < 6; i++)
                {
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["key"] = keys[i]; p["label"] = labels[i]; p["weight"] = w[i]; p["share"] = sh[i];
                    if (sh[i].HasValue && measured > 0)
                    {
                        double avail = w[i] * 100.0 / measured, pts = Math.Round(avail * sh[i].Value, 1), lost = avail - pts;
                        total += pts; p["points"] = pts;
                        int ln = (int)Math.Round(lost, MidpointRounding.AwayFromZero);
                        p["why"] = ln > 0 ? "Lost " + ln + " points: " + what[i] : what[i];
                        if (lost > worst) { worst = lost; weakest = keys[i]; }
                    }
                    else { p["points"] = null; p["why"] = missing[i]; }
                    parts.Add(p);
                }
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["id"] = row[0]; m["label"] = row[1];
                m["score"] = measured > 0 ? (object)(int)Math.Round(total, MidpointRounding.AwayFromZero) : null;
                m["band"] = measured > 0 ? Scores.Level((int)Math.Round(total, MidpointRounding.AwayFromZero)).Replace("yellow", "amber") : "unknown";
                m["parts"] = parts; m["weakest"] = weakest; m["computedAt"] = now.AddMinutes(-7).ToString("o");
                Dictionary<string, object> detail = new Dictionary<string, object>();
                for (int i = 0; i < 6; i++) detail[Scores.DetailLabels[i].ToLowerInvariant()] = how[(string)row[0]][i];
                m["detail"] = detail;
                ms.Add(m);
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["day"] = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); d["machines"] = ms; d["seats"] = new object[0];
            return J.Write(d);
        }

        // 15 days of made-up uptime ending at the sample's noon (UTC): Kronos always up;
        // Okeanos down most of one day and 1 h on another; Hyperion with a 2-day gap (closed) and offline since 09:00
        // today; Krios never checked.
        static UptimeHistory SampleHistory(long now)
        {
            UptimeHistory h = new UptimeHistory();
            long start = now - 14 * 86400L - 12 * 3600, day = 86400;
            Func<long, int> kronos = delegate(long t) { return 2; };
            Func<long, int> okeanos = delegate(long t) { long o = t - start; return (o >= 9 * day && o < 10 * day && !(o >= 9 * day + 12 * 3600 && o < 9 * day + 14 * 3600 + 1440)) || (o >= 11 * day + 15 * 3600 && o < 11 * day + 16 * 3600) ? 0 : 1; };
            Func<long, int> hyperion = delegate(long t) { long o = t - start; return o >= 6 * day && o < 8 * day ? -1 : o >= 14 * day + 9 * 3600 ? 0 : 2; };
            string[] names = { "Atlas", "Iris", "Selene" };
            Func<long, int>[] fs = { kronos, okeanos, hyperion };
            for (int i = 0; i < names.Length; i++)
            {
                List<long[]> l = new List<long[]>();
                for (long t = start; t < now; t += UptimeHistory.SpacingSeconds) { int lv = fs[i](t); if (lv >= 0) l.Add(new long[] { t, lv }); }
                h.Rows[names[i]] = l;
            }
            return h;
        }

        // Replay the exact SSH results used by Remote without contacting a machine.
        static string TestReachability()
        {
            DateTimeOffset now = DateTimeOffset.Now;
            ProcResult extra = new ProcResult { Exit = 0, Out = "@@DOCKER none\r\n@@XEND\r\n" };
            ProcResult work = new ProcResult { Exit = 0, Out = "@@WEND\r\n" };
            ProcResult silent = new ProcResult { TimedOut = true };
            foreach (string kind in new string[] { "win", "unix" })
            {
                string nl = kind == "win" ? "\r\n" : "\n";
                string prefix = "@@PROCS 0" + nl + "@@HEADLESS 0" + nl + "@@AUTH gh=0 claude=true" + nl;
                Machine m = new Machine { Kind = kind, GhExit = 0, ClaudeIn = true, AuthAt = now.AddMinutes(-20) };
                Collector.ApplyRemote(m, new ProcResult { TimedOut = true, Out = prefix }, null, null, 20000, true, false);
                Rules.Classify(m, now);
                if (m.ProbeOk != true || m.Level != "yellow" || !m.State.StartsWith("idle") || m.Problems.Count != 0) return kind + " partial answer";
                if (m.AuthAt.HasValue || m.GhExit.HasValue || m.ClaudeIn.HasValue || m.Headless.HasValue)
                    return kind + " incomplete sign-in";
                Snapshot s = new Snapshot(); s.Machines.Add(m);
                foreach (string[] t in Painter.Totals(s)) if (t[0] == "offline") return kind + " totals";
                if (MachineFilter.Apply(s.Machines, "", "idle", "", "").Count != 1) return kind + " filter";
                foreach (ProcResult fail in new ProcResult[] { silent, new ProcResult { TimedOut = true, Out = "bad @@PROCS 1\n@@PROCS -1\n@@PROCS 0" },
                    new ProcResult { Exit = 255, Out = prefix, Err = "connection lost" } })
                {
                    m = new Machine { Kind = kind, HbKnown = true, LastSeen = now };
                    Collector.ApplyRemote(m, fail, null, null, 10000, false, false);
                    Rules.Classify(m, now);
                    if (m.ProbeOk != false || m.Level != "red" || m.ProbeError.Length == 0) return kind + " offline";
                }
                m = new Machine { Kind = kind };
                Collector.ApplyRemote(m, new ProcResult { Exit = 0, Out = prefix + "@@END" + nl }, null, null, 20000, true, false);
                Rules.Classify(m, now);
                if (m.ProbeOk != true || !m.State.StartsWith("idle") || m.GhExit != 0 || m.ClaudeIn != true) return kind + " complete";
            }
            Machine win = new Machine { Kind = "win" };
            Collector.ApplyRemote(win, silent, extra, null, 10000, false, false);
            if (win.ProbeOk != true || win.ProbeDocker != "none") return "extras reply";
            win = new Machine { Kind = "win" };
            Collector.ApplyRemote(win, silent, null, work, 10000, false, true);
            if (win.ProbeOk != true || win.Work == null || !win.Work.Ok) return "work reply";
            foreach (ProcResult bad in new ProcResult[] { new ProcResult { Exit = 0, Out = "bad @@XEND\n" },
                new ProcResult { Exit = 255, Out = extra.Out }, new ProcResult { TimedOut = true, Out = extra.Out } })
            {
                win = new Machine { Kind = "win" };
                Collector.ApplyRemote(win, silent, bad, null, 10000, false, false);
                if (win.ProbeOk != false) return "invalid extras";
            }
            return "passed";
        }

        // The plan feed as a probe's answer brings it: read whole, missing there, cut off (the last feed stays), then not a
        // feed any more. Returns "passed" or what went wrong.
        static string TestPlanProbe()
        {
            DateTimeOffset now = DateTimeOffset.Now; string feed = SampleFeedJson(now), head = "@@PROCS 0\n@@HEADLESS 0\n";
            MachineConfig cfg = SampleConfig();   // its plan feed is on Selene
            Collector c = new Collector();
            Func<ProcResult, string> round = delegate(ProcResult r)
            {
                Snapshot s = new Snapshot(); s.At = now; s.Machines = cfg.Fresh();
                Machine from = Named(s.Machines, "Selene"), atlas = Named(s.Machines, "Atlas");
                Collector.ApplyRemote(from, r, null, null, 10000, false, false);
                c.ApplyFeed(s, cfg, null); Rules.Classify(atlas, now);
                return atlas.JobsText + " " + Rules.Word(atlas) + (from.ProbeOk == true ? "" : ", " + from.Name + " offline");
            };
            string[] got = {
                round(new ProcResult { Exit = 0, Out = head + "@@PLAN\n" + feed + "\n@@PLANEND\n@@END\n" }),
                round(new ProcResult { TimedOut = true, Out = head + "@@PLAN\n" + Text.Head(feed, 200) }),
                round(new ProcResult { Exit = 255, Err = "connection lost" }),
                round(new ProcResult { Exit = 0, Out = head + "@@PLAN\n@@PLANEND\n@@END\n" }),
                round(new ProcResult { Exit = 0, Out = head.Replace("\n", "\r\n") + "@@PLAN\r\n" + feed + "\r\n@@PLANEND\r\n@@END\r\n" }),
                round(new ProcResult { Exit = 0, Out = head + "@@PLAN\n{\"schema\":\n@@PLANEND\n@@END\n" }) };
            string[] want = { "3 working", "3 working", "3 working, Selene offline", "no data no data", "3 working", "no data no data" };
            for (int i = 0; i < want.Length; i++) if (got[i] != want[i]) return "answer " + (i + 1) + ": " + got[i];
            return "passed";
        }

        // A machine's hardware in 1 line for the 2 tests below; "-" = not read.
        static string Hard(Hardware h)
        {
            Func<double?, string> n = delegate(double? v) { return v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) : "-"; };
            string disks = ""; foreach (double[] d in h.Disks) disks += " " + n(d[0]) + "/" + n(d[1]);
            return "cpu " + n(h.Cpu) + ", mem " + n(h.MemUsed) + "/" + n(h.MemTotal) + ", disk" + (disks.Length == 0 ? " -" : disks) + ", " +
                (h.OnAc == true ? "ac" : h.OnAc == false ? "battery" : "-") + " " + n(h.Battery) + ", up " + n(h.Uptime);
        }

        static string Hard(Machine m) { return Hard(new Hardware { Cpu = m.Cpu, MemUsed = m.MemUsed, MemTotal = m.MemTotal, Disks = m.Disks, OnAc = m.OnAc, Battery = m.Battery, Uptime = m.Uptime }); }

        // The hardware the ssh check reads (issue 237): its lines, which source wins, and the Windows lines run for real on this
        // PC, the Mac and Linux lines with made-up commands and files in dir (Git's sh). Returns "passed" or what went wrong.
        static string TestHardware(string dir)
        {
            const string none = "cpu -, mem -/-, disk -, - -, up -", all = "@@CPU 7\n@@MEM 20 40\n@@DISK 1 2\r\n@@DISK 3 4\n@@POWER battery 50\n@@UP 99.5\n", read = "cpu 7, mem 20/40, disk 1/2 3/4, battery 50, up 99.5";
            string[][] lines = {
                new string[] { all, read },
                new string[] { "@@CPU 0\n@@POWER ac -\n", "cpu 0, mem -/-, disk -, ac -, up -" },
                new string[] { "@@CPU 7\n@@MEM 2 4", "cpu 7, mem -/-, disk -, - -, up -" },
                new string[] { "@@CPU 101\n@@CPU -1\n@@CPU\n@@CPU \n@@MEM 0 40\n@@MEM 41 40\n@@MEM x 40\n@@DISK 0 0\n@@DISK 5\n@@POWER unknown 255\n@@POWER ac\n@@UP 0\n@@UP 1e9\nsay @@CPU 5\n", none },
                new string[] { "", none }, new string[] { null, none } };
            foreach (string[] l in lines) if (Hard(Hardware.Parse(l[0])) != l[1]) return "\"" + (l[0] ?? "null").Replace("\n", "|").Replace("\r", "") + "\" gave " + Hard(Hardware.Parse(l[0]));

            // Which source wins: the heartbeat's age in minutes (-1 = none), what the check read, what shows.
            DateTimeOffset now = DateTimeOffset.Now;
            object[][] wins = {
                new object[] { 6.0, all, "cpu 10, mem 1/2, disk 5/10, ac 80, up 1000" },
                new object[] { 7.0, all, read },
                new object[] { -1.0, all, read },
                new object[] { 7.0, "@@CPU 7\n@@POWER unknown -\n", "cpu 7, mem 1/2, disk 5/10, ac 80, up 1000" },
                new object[] { 7.0, null, "cpu 10, mem 1/2, disk 5/10, ac 80, up 1000" },
                new object[] { -1.0, null, none } };
            foreach (object[] w in wins)
            {
                double age = (double)w[0]; Machine m = new Machine { HbKnown = true, Own = w[1] == null ? null : Hardware.Parse((string)w[1]) };
                if (age >= 0) { m.Hb = true; m.LastSeen = now.AddMinutes(-age); m.Cpu = 10; m.MemUsed = 1; m.MemTotal = 2; m.Disks.Add(new double[] { 5, 10 }); m.OnAc = true; m.Battery = 80; m.Uptime = 1000; }
                Rules.PickHardware(m, now);
                if (Hard(m) != (string)w[2]) return "heartbeat " + age + " min old: " + Hard(m);
            }
            Machine part = new Machine { Hb = true, LastSeen = now, OnAc = true, MemUsed = 1, MemTotal = 2, Own = Hardware.Parse(all) };
            Rules.PickHardware(part, now);
            if (Hard(part) != "cpu 7, mem 1/2, disk 1/2 3/4, ac -, up 99.5") return "a fresh heartbeat with gaps: " + Hard(part);

            // The answers of a round: the hardware counts from a cut-off answer too, but it never shows that a machine answers.
            ProcResult main = new ProcResult { Exit = 0, Out = "@@PROCS 0\r\n@@HEADLESS 0\r\n@@END\r\n" }, lost = new ProcResult { Exit = 255, Err = "connection lost", Out = all };
            object[][] answers = {
                new object[] { "win", main, new ProcResult { Exit = 0, Out = all + "@@DOCKER none\r\n@@XEND\r\n" }, "yes " + read },
                new object[] { "win", main, new ProcResult { TimedOut = true, Out = all + "@@DOCK" }, "yes " + read },
                new object[] { "win", main, null, "yes nothing" },
                new object[] { "win", lost, new ProcResult { TimedOut = true, Out = all }, "no nothing" },
                new object[] { "unix", new ProcResult { Exit = 0, Out = "@@PROCS 0\n@@HEADLESS 0\n" + all + "@@END\n" }, null, "yes " + read },
                new object[] { "unix", new ProcResult { TimedOut = true, Out = "@@PROCS 0\n@@HEADLESS 0\n@@UP 9\n@@ME" }, null, "yes cpu -, mem -/-, disk -, - -, up 9" },
                new object[] { "unix", new ProcResult { TimedOut = true, Out = all }, null, "no nothing" },
                new object[] { "unix", lost, null, "no nothing" } };
            foreach (object[] a in answers)
            {
                Machine m = new Machine { Kind = (string)a[0] };
                Collector.ApplyRemote(m, (ProcResult)a[1], (ProcResult)a[2], null, 10000, false, false);
                string got = (m.ProbeOk == true ? "yes " : "no ") + (m.Own == null ? "nothing" : Hard(m.Own));
                if (got != (string)a[3] && !(m.Own != null && !m.Own.Any && (string)a[3] == "yes nothing")) return a[0] + " answer: " + got;
            }

            // This PC answers the Windows lines the way a listed one does: through cmd.exe, under the account that runs the test.
            ProcResult here = Proc.Run("cmd.exe", "/c \"" + Probes.WinHardwareCommand + "\"", null, 60000);
            Hardware pc = Hardware.Parse(here.Out);
            if (!pc.Cpu.HasValue || !pc.MemTotal.HasValue || pc.Disks.Count == 0 || !pc.Uptime.HasValue || !Regex.IsMatch(here.Out, @"(?m)^@@POWER (ac|battery|unknown) ([0-9]{1,3}|-)\r?\n"))
                return "this PC: " + Hard(pc) + " · " + Proc.FirstLine(here.Err);

            const string df = "df() { echo 'Filesystem 1024-blocks Used Available Capacity Mounted on'; echo '/dev/sda1 1000 400 550 43% /'; }\n",
                linux = df + "uname() { echo Linux; }\nsleep() { echo 'cpu  1100 0 1000 8400 500 0 0 0 0 0' > $D/stat; }\necho 'cpu  1000 0 1000 8000 500 0 0 0 0 0' > $D/stat\n" +
                    "echo '93784.21 300000.10' > $D/uptime\n{ echo 'MemTotal: 32000 kB'; echo 'MemFree: 1000 kB'; echo 'MemAvailable: 24000 kB'; } > $D/meminfo\n" +
                    "bat() { mkdir -p $D/power/$1; echo Battery > $D/power/$1/type; echo $2 > $D/power/$1/scope; echo $3 > $D/power/$1/status; echo $4 > $D/power/$1/capacity; }\nbat mouse Device Discharging 5\n",
                mac = df + "uname() { echo Darwin; }\ndate() { echo 1735500000; }\nsysctl() { case \"$*\" in '-n hw.memsize kern.memorystatus_level') echo 1000000; echo 64;; '-n kern.boottime') echo '{ sec = 1735400000, usec = 123 } Sat Dec 28';; esac; }\n" +
                    "top() { echo 'CPU usage: 50.0% user, 40.0% sys, 10.0% idle'; echo 'CPU usage: 5.26% user, 10.52% sys, 84.21% idle'; }\n",
                unixRead = "cpu 20, mem 8192000/32768000, disk 460800/1024000, ", macRead = "cpu 15.8, mem 360000/1000000, disk 460800/1024000, ";
            string[][] unix = {
                new string[] { linux + "bat BAT0 System Discharging 81\nbat BAT1 System Full 100\n", unixRead + "battery 90, up 93784.2" },
                new string[] { linux + "bat BAT0 System 'Not charging' 80\n", unixRead + "ac 80, up 93784.2" },
                new string[] { linux, unixRead + "ac -, up 93784.2" },
                new string[] { "uname() { echo Linux; }\ndf() { return 1; }\nsleep() { :; }\n", none },
                new string[] { mac + "pmset() { echo \"Now drawing from 'Battery Power'\"; echo ' -InternalBattery-0 (id=1)\t81%; discharging; 5:31 remaining present: true'; }\n", macRead + "battery 81, up 100000" },
                new string[] { mac + "pmset() { echo \"Now drawing from 'AC Power'\"; }\n", macRead + "ac -, up 100000" } };
            string sh = Proc.Find("sh.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git\\bin\\sh.exe"));
            string[] gave = new string[unix.Length]; List<Task> tasks = new List<Task>();
            for (int i = 0; i < unix.Length; i++)
            {
                int at = i; string d = Path.Combine(dir, "unix" + i).Replace('\\', '/');
                tasks.Add(Proc.Spawn(delegate
                {
                    ProcResult r = Proc.Run(sh, "-s", "PATH=\"/usr/bin:$PATH\"; D='" + d + "'; mkdir -p \"$D\"\n" + unix[at][0] + Probes.UnixHardware.Replace("/proc/", "$D/").Replace("/sys/class/power_supply", "$D/power") + "echo @@END\n", 60000);
                    gave[at] = r.Out.EndsWith("@@END\n", StringComparison.Ordinal) ? Hard(Hardware.Parse(r.Out)) : "no end · " + r.Out + r.Err;
                }));
            }
            Task.WaitAll(tasks.ToArray());
            for (int i = 0; i < unix.Length; i++) if (gave[i] != unix[i][1]) return "unix lines " + (i + 1) + ": " + gave[i];
            return "passed";
        }

        // The tablet's reading against a made-up debug bridge on this PC: straight to its port, and through the pipes of a program
        // that passes the bytes on, as `ssh -W` does (here a PowerShell line). The server refuses a client that does not wait for
        // its answers or that hangs up early. Every case has its own server, so they all run at the same time.
        // Returns "passed" or what went wrong.
        static string TestBridge()
        {
            const string tablet = "  AC powered: false\n  USB powered: true\n  present: true\n  level: 42\n  scale: 50\nMemTotal:        8000 kB\nMemAvailable:    3000 kB\n" +
                "Filesystem      1K-blocks   Used Available Use% Mounted on\n/dev/block/dm-5      9000   4000      4500  48% /data/user/0\n93784.21 300000.10\n@@AEND\n";
            const string read = "idle · via Atlas: cpu -, mem 5120000/8192000, disk 4608000/9216000, ac 84, up 93784.2", bridge = "the debug bridge on Atlas";
            const string relay = "$c = New-Object Net.Sockets.TcpClient('127.0.0.1', #PORT); $s = $c.GetStream(); $t = [Console]::OpenStandardInput().CopyToAsync($s); $o = [Console]::OpenStandardOutput(); " +
                "$b = New-Object byte[] 4096; while (($n = $s.Read($b, 0, 4096)) -gt 0) { $o.Write($b, 0, $n); $o.Flush() }";
            string[][] cases = {   // what the server does, how the widget reaches it, what shows
                new string[] { tablet, "port", read },
                new string[] { tablet, "pipes", read },
                new string[] { tablet.Replace("\n", "\r\n"), "port", read },
                new string[] { tablet.Replace("USB powered: true", "USB powered: false").Replace("level: 42", "level: 51").Replace("3000 kB", "8000 kB").Replace("4500 ", "9000 "), "port", "idle · via Atlas: cpu -, mem -/-, disk -, battery -, up 93784.2" },
                new string[] { "sh: dumpsys: not found\n@@AEND\n", "port", "idle · via Atlas: cpu -, mem -/-, disk -, - -, up -" },
                new string[] { tablet.Substring(0, tablet.IndexOf("3000 kB", StringComparison.Ordinal)), "port", "idle · via Atlas: cpu -, mem -/-, disk -, ac 84, up -" },
                new string[] { "", "port", "Offline: its answer was cut off" },
                new string[] { "FAIL device 'echo-tablet:5555' not found", "port", "Offline: not connected to " + bridge },
                new string[] { "FAIL device unauthorized.\nThis server's key is not set", "pipes", "Offline: it has not approved " + bridge },
                new string[] { "FAIL device offline", "port", "Offline: " + bridge + " lists it as offline" },
                new string[] { "FAIL closed", "port", "Offline: " + bridge + " refused the request" },
                new string[] { "silent", "port", "Offline: no answer in 10 s" },
                new string[] { "silent", "pipes", "Offline: no answer in 10 s" },
                new string[] { "nobody", "port", "Offline: " + bridge + " did not answer" } };
            Func<string[], string> run = delegate(string[] c)
            {
                string does = c[0], fault = ""; bool nobody = does == "nobody", silent = does == "silent"; int wait = silent ? 1500 : 20000;
                TcpListener server = new TcpListener(IPAddress.Loopback, 0); server.Start(); int port = ((IPEndPoint)server.LocalEndpoint).Port;
                if (nobody) server.Stop();
                Thread serving = nobody ? null : Proc.Background(delegate
                {
                    try
                    {
                        using (TcpClient client = server.AcceptTcpClient())
                        {
                            Stream s = client.GetStream(); Action<string> say = delegate(string text) { byte[] b = Encoding.ASCII.GetBytes(text); s.Write(b, 0, b.Length); s.Flush(); Thread.Sleep(20); };
                            foreach (string want in new string[] { "host:transport:echo-tablet:5555", "shell:" + Bridge.Shell })
                            {
                                byte[] b = new byte[want.Length + 4]; int have = 0, n;
                                while (have < b.Length && (n = s.Read(b, have, b.Length - have)) > 0) have += n;
                                if (Encoding.ASCII.GetString(b, 0, have) != want.Length.ToString("x4", CultureInfo.InvariantCulture) + want) { fault = "asked " + Encoding.ASCII.GetString(b, 0, have); return; }
                                Thread.Sleep(100);
                                if (client.Available > 0) { fault = "did not wait for the answer"; return; }
                                if (silent) { s.ReadByte(); return; }
                                if (does.StartsWith("FAIL ", StringComparison.Ordinal)) { say("FAIL" + (does.Length - 5).ToString("x4", CultureInfo.InvariantCulture)); say(does.Substring(5)); return; }
                                say("OK"); say("AY");
                            }
                            for (int i = 0; i < does.Length; i += 70)
                            {
                                if (client.Client.Poll(0, SelectMode.SelectRead)) { fault = "hung up early"; return; }
                                say(does.Substring(i, Math.Min(70, does.Length - i)));
                            }
                        }
                    }
                    catch (Exception e) { if (!silent) fault = e.Message; }
                });
                Machine m = new Machine { Kind = "android", Via = "Atlas", Device = "echo-tablet:5555" }; Stopwatch took = Stopwatch.StartNew();
                ProcResult r = c[1] == "port" ? Bridge.Local(port, m.Device, wait)
                    : Proc.Run("powershell.exe", "-NoProfile -InputFormat None -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(relay.Replace("#PORT", port.ToString(CultureInfo.InvariantCulture)))),
                        null, wait, false, delegate(Stream to, Stream from) { return Bridge.Talk(to, from, m.Device); });
                Collector.ApplyTablet(m, r); Rules.PickHardware(m, DateTimeOffset.Now); Rules.Classify(m, DateTimeOffset.Now);
                server.Stop();
                if (serving != null) serving.Join(3000);
                string got = m.Problems.Count > 0 ? string.Join("; ", m.Problems.ToArray()) : m.State + ": " + Hard(m);
                return fault.Length == 0 && got == c[2] && took.ElapsedMilliseconds <= wait + 10000 ? ""
                    : "case " + (Array.IndexOf(cases, c) + 1) + " (" + c[1] + "): " + got + (fault.Length > 0 ? " · the client " + fault : "") + " · " + took.ElapsedMilliseconds + " ms";
            };
            string[] failed = new string[cases.Length]; List<Task> all = new List<Task>();
            for (int i = 0; i < cases.Length; i++) { int at = i; all.Add(Proc.Spawn(delegate { failed[at] = run(cases[at]); })); }
            Task.WaitAll(all.ToArray());
            foreach (string f in failed) if (f.Length > 0) return f;
            // ssh's own words when it can't reach the machine, or when nothing listens on the port there.
            foreach (string[] c in new string[][] { new string[] { "stdio forwarding failed", bridge + " did not answer" }, new string[] { "ssh: no route", "ssh to Atlas failed (ssh: no route)" } })
            {
                Machine m = new Machine { Kind = "android", Via = "Atlas" };
                Collector.ApplyTablet(m, new ProcResult { Exit = 255, Err = c[0] + "\r\n" });
                if (m.ProbeOk != false || m.Own != null || m.ProbeError != c[1]) return "ssh said \"" + c[0] + "\": " + m.ProbeError;
            }
            return "passed";
        }

        [STAThread]
        static int Main(string[] args)
        {
            // The test modes, --selftest and --render-sample use the made-up sample fleet and a fixed home zone, so their
            // output never depends on this PC's config.json, name or zone. The widget and the live modes read the real ones.
            bool live = args.Length == 0 || args[0] == "--replace" || args[0] == "--render" || args[0] == "--render-focus" || args[0] == "--render-details";
            if (live) UsageInfo.HomeZone = UsageInfo.ZoneFor(TimeZoneInfo.Local.Id);
            else { MachineConfig.HostName = "DEMO-PC"; MachineConfig.Current = SampleConfig(); UsageInfo.HomeZone = UsageInfo.ZoneFor("Eastern Standard Time");
                UsageInfo.ClockZone = TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time"); }
            if (args.Length == 3 && args[0] == "--test-levels") return TestLevels(args[1], args[2]);
            if (args.Length == 3 && args[0] == "--test-plan") return TestPlan(args[1], args[2]);
            if ((args.Length == 1 || args.Length == 2) && args[0] == "--save-score-token")
            {
                // The day scores' read token from standard input, saved with DPAPI; the widget picks it up within 5 min.
                // A second argument saves to that file instead (the tests, so they never touch the real token).
                try
                {
                    int rc = Scores.SaveToken(Console.In.ReadToEnd(), args.Length == 2 ? args[1] : Scores.TokenPath);
                    if (args.Length == 1) Log.Write(rc == 0 ? "score token saved or removed" : "score token refused (bad shape)");
                    return rc;
                }
                catch (Exception e) { Console.WriteLine("\u274C could not save the token: " + e.Message); return 1; }
            }
            if (args.Length == 2 && args[0] == "--selftest")
            {
                try { return SelfTest(args[1]); }
                catch (Exception e) { try { File.WriteAllText(args[1], "FAIL " + e.GetType().Name + ": " + e.Message + "\r\n0 passed, 1 failed\r\n"); } catch { } return 1; }
            }
            if (args.Length == 2 && args[0] == "--render") return Render(args[1]);
            if (args.Length == 2 && args[0] == "--test-ux") return TestUx(args[1]);
            if (args.Length == 2 && args[0] == "--test-strip") return TestStrip(args[1]);
            if (args.Length == 2 && args[0] == "--render-focus") return RenderFocus(args[1]);
            if (args.Length == 2 && args[0] == "--render-details") return RenderDetails(args[1]);
            if (args.Length == 2 && args[0] == "--render-sample") { Directory.CreateDirectory(args[1]); Snapshot s = Sample(); Collector.Save(s, Path.Combine(args[1], "status.json")); Draw(s, args[1]); DrawExtras(args[1]); return 0; }
            if (args.Length == 2 && args[0] == "--test-probe")
            {
                // The ssh command lines for the Windows probe: cmd.exe on the far side refuses more than 8191 characters.
                File.WriteAllText(args[1], "win " + Probes.WinMain(false, "").Length + "\nwin-auth " + Probes.WinMain(true, "").Length + "\nwin-work " + Probes.WinWorkCommand.Length
                    + "\nwin-plan " + Probes.WinMain(true, new string('p', 260)).Length + "\nwin-extras " + Probes.WinExtrasCommand.Length + "\n");
                string result = TestReachability(), plan = TestPlanProbe(), hardware = "", bridge = "";
                Task.WaitAll(Proc.Spawn(delegate { hardware = TestHardware(Path.GetDirectoryName(Path.GetFullPath(args[1]))); }), Proc.Spawn(delegate { bridge = TestBridge(); }));
                File.AppendAllText(args[1], "reachability " + result + "\nplan feed " + plan + "\nhardware " + hardware + "\nbridge " + bridge + "\n");
                return result == "passed" && plan == "passed" && hardware == "passed" && bridge == "passed" ? 0 : 1;
            }
            if (!IsWidgetStartArgs(args))
            {
                try { Console.Error.WriteLine("Unknown arguments: " + string.Join(" ", args)); } catch { }
                return 2;
            }

            try
            {
                string closed = Path.Combine(Log.Dir, "closed.txt");
                if (File.Exists(closed) && File.ReadAllText(closed) == SessionKey()) return 0;
            }
            catch { }

            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\SolarityMachinesWidget", out created))
            {
                if (!created && !HangGuard.TakeOver(mutex, args)) return 0;
                // Task Scheduler starts programs below normal priority. With the CPU at 100 % (the owner's PC, 2026-11-22 16:08,
                // processor queue 75), the probes then waited 5 to 35 s just to start and every ssh timed out.
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal; } catch { }
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { try { Native.SetProcessDPIAware(); } catch { } }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { Log.WriteAtomic(Path.Combine(Log.Dir, "running.txt"), "running " + DateTime.Now.ToString("o", CultureInfo.InvariantCulture) + "\n"); } catch { }
                Log.Write("started (pid " + Process.GetCurrentProcess().Id + (args.Length == 1 && args[0] == "--replace" ? ", replacing a hung copy" : "") + ")");
                HangGuard.Start(Log.Write);
                Application.Run(new Widget());
            }
            return 0;
        }

        internal static bool IsWidgetStartArgs(string[] args) { return args == null || args.Length == 0 || (args.Length == 1 && args[0] == "--replace"); }
    }
}
