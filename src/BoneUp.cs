// BoneUp for Windows — 久坐提醒托盘小闹钟
// Compiled by install.bat with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.3.7.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.7.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.3.7")]

namespace BoneUp
{
    // ------------------------------------------------------------------ time helpers
    static class HM
    {
        public static int Parse(string s)
        {
            if (s == null) return -1;
            string[] p = s.Trim().Split(':');
            int h, m;
            if (p.Length != 2 || !int.TryParse(p[0], out h) || !int.TryParse(p[1], out m)) return -1;
            if (h < 0 || h > 23 || m < 0 || m > 59) return -1;
            return h * 60 + m;
        }

        public static string Format(int minutes)
        {
            int m = ((minutes % 1440) + 1440) % 1440;
            return string.Format("{0:00}:{1:00}", m / 60, m % 60);
        }

        public static int MinutesOf(DateTime d) { return d.Hour * 60 + d.Minute; }

        public static string DayKey(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
    }

    // ------------------------------------------------------------------ config
    public class Config
    {
        // DayOfWeek numbers: 0 = 周日, 1 = 周一 … 6 = 周六
        public int[] Workdays = new int[] { 1, 2, 3, 4, 5 };
        public string MorningFirst = "09:20";
        public string MorningLast = "11:20";
        public string Lunch = "11:50";
        public string Sleep = "12:30";
        public string Wake = "13:30";
        public string OffWork = "18:00";
        public int IntervalMinutes = 60;
        public int AwayMinutes = 5;   // 离开键盘鼠标多少分钟算「站起来了」
        public int SnoozeMinutes = 5;
        public int AutoCloseSeconds = 120;
        public bool VoiceEnabled = true;
        public bool SoundEnabled = true;
        public double Volume = 0.85;
        // 上班作息（固定时间表）；关掉后只在任务模式里提醒
        public bool ScheduleEnabled = true;
        // 任务模式最近一次选择的提醒间隔（分钟）
        public int TaskInterval = 60;
        // 悬浮打工猫（代替整点「站起来」全屏弹窗）
        public bool CatEnabled = true;
        public string CatBreed = "scar";
        public int CatScale = 4;
        public bool CatFocus = false;
        public bool InputSync = true;
        public bool ShowKeyNames = true;
    }

    // one day's desk time, kept in history.json. Only counts while the cat is on duty (not lunch, nap or after work).
    public class DayStats
    {
        public long SitMs, ActiveMs, BoneMs, OvertimeMs, LongestMs;
        public int Stands;
        public long[] HourSit = new long[24], HourActive = new long[24];

        [ScriptIgnore] public bool HasData { get { return SitMs + ActiveMs >= 60000; } }

        public void Add(DayStats o)
        {
            SitMs += o.SitMs; ActiveMs += o.ActiveMs; BoneMs += o.BoneMs; OvertimeMs += o.OvertimeMs;
            LongestMs = Math.Max(LongestMs, o.LongestMs);
            Stands += o.Stands;
            for (int h = 0; h < 24; h++) { HourSit[h] += o.HourSit[h]; HourActive[h] += o.HourActive[h]; }
        }

        public static string Dur(double ms)
        {
            int m = (int)Math.Round(Math.Max(0, ms) / 60000);
            if (m < 60) return m + " 分钟";
            return m % 60 == 0 ? (m / 60) + " 小时" : (m / 60) + " 小时 " + (m % 60) + " 分";
        }

        public string Verdict(int intervalMinutes)
        {
            if (!HasData) return "这天没有上班记录。";
            string s = "坐了 " + Dur(SitMs) + "，站起来 " + Stands + " 次";
            if (Stands > 0) s += "，平均每 " + Dur((double)SitMs / Stands) + "一次";
            double limit = Math.Max(1, intervalMinutes) * 60000.0;
            if (LongestMs > limit * 2) return s + "。最长一次连坐 " + Dur(LongestMs) + "，下次早点起来。";
            if (LongestMs > limit * 1.2) return s + "。最长连坐 " + Dur(LongestMs) + "，比设定的 " + intervalMinutes + " 分钟长了一些。";
            return s + "。基本都在 " + intervalMinutes + " 分钟内站起来了，节奏不错。";
        }
    }

    // A STAND UP click starts a gap that ends at the next keyboard / mouse input: a two-minute walk counts,
    // long before the cat's own "away" kicks in. Clicking and carrying on working counts as nothing.
    public class StandGap
    {
        const double LeavingMs = 8000, MinMs = 30000; // the hand coming off the mouse; below this it wasn't a break
        double anchor;

        public void Start(double at) { anchor = at; }
        public void Clear() { anchor = 0; }

        /// lastInput = time of the latest input. Returns the finished gap in ms, or 0.
        public double Update(double lastInput)
        {
            if (anchor <= 0 || lastInput <= anchor) return 0;
            if (lastInput - anchor <= LeavingMs) { anchor = lastInput; return 0; }
            double gap = lastInput - anchor;
            anchor = 0;
            return gap >= MinMs ? gap : 0;
        }
    }

    static class Store
    {
        public static string Folder
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BoneUp"); }
        }

        static string ConfigFile { get { return System.IO.Path.Combine(Folder, "config.json"); } }
        static string StateFile { get { return System.IO.Path.Combine(Folder, "state.json"); } }
        static string HistoryFile { get { return System.IO.Path.Combine(Folder, "history.json"); } }

        // a crash or power cut mid-write must not leave a half-written file behind
        static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch (IOException) { File.WriteAllText(path, text); }
            catch (UnauthorizedAccessException) { File.WriteAllText(path, text); }
        }

        public static Dictionary<string, DayStats> LoadHistory()
        {
            try
            {
                if (File.Exists(HistoryFile))
                {
                    Dictionary<string, DayStats> d = new JavaScriptSerializer().Deserialize<Dictionary<string, DayStats>>(File.ReadAllText(HistoryFile));
                    if (d != null) return d;
                }
            }
            catch (Exception)
            {
                // keep an unreadable file instead of overwriting months of records with an empty one
                try { File.Move(HistoryFile, HistoryFile + "." + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ".bad"); } catch (Exception) { }
            }
            return new Dictionary<string, DayStats>();
        }

        public static void SaveHistory(Dictionary<string, DayStats> d)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                WriteAtomic(HistoryFile, new JavaScriptSerializer().Serialize(d));
            }
            catch (Exception) { }
        }

        public static Config LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigFile))
                {
                    Config c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(ConfigFile));
                    if (c != null) return c;
                }
            }
            catch (Exception) { }
            Config d = new Config();
            SaveConfig(d);
            return d;
        }

        public static void SaveConfig(Config c)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                WriteAtomic(ConfigFile, new JavaScriptSerializer().Serialize(c));
            }
            catch (Exception) { }
        }

        public static Dictionary<string, string> LoadState()
        {
            try
            {
                if (File.Exists(StateFile))
                {
                    Dictionary<string, string> d = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(StateFile));
                    if (d != null) return d;
                }
            }
            catch (Exception) { }
            return new Dictionary<string, string>();
        }

        public static void SaveState(Dictionary<string, string> d)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                // keep only the last few days
                string cutoff = HM.DayKey(DateTime.Now.AddDays(-7));
                Dictionary<string, string> keep = new Dictionary<string, string>();
                foreach (KeyValuePair<string, string> kv in d)
                {
                    bool perDay = kv.Key.StartsWith("ot.") || kv.Key.StartsWith("ov.");
                    if (!perDay || string.CompareOrdinal(kv.Key.Substring(3), cutoff) >= 0) keep[kv.Key] = kv.Value;
                }
                WriteAtomic(StateFile, new JavaScriptSerializer().Serialize(keep));
            }
            catch (Exception) { }
        }
    }

    // ------------------------------------------------------------------ schedule
    public enum Kind { Stand, Lunch, Sleep, Wake, OffWork, OvertimeEnd, Task }

    static class Kinds
    {
        public static readonly Kind[] All = new Kind[] { Kind.Stand, Kind.Lunch, Kind.Sleep, Kind.Wake, Kind.OffWork, Kind.OvertimeEnd, Kind.Task };

        public static string Duration(int minutes)
        {
            int m = Math.Max(0, minutes);
            if (m < 60) return m + " 分钟";
            return m % 60 == 0 ? (m / 60) + " 小时" : (m / 60) + " 小时 " + (m % 60) + " 分钟";
        }

        public static string Label(Kind k)
        {
            switch (k)
            {
                case Kind.Lunch: return "吃饭";
                case Kind.Sleep: return "关灯午睡";
                case Kind.Wake: return "起床 · 下午开始";
                case Kind.OffWork: return "下班";
                case Kind.OvertimeEnd: return "加班结束";
                case Kind.Task: return "任务模式提醒";
                default: return "站起来活动";
            }
        }

        public static string Video(Kind k)
        {
            switch (k)
            {
                case Kind.Lunch: return "lunch.mp4";
                case Kind.Sleep: return "sleep.mp4";
                case Kind.Wake: return "wake.mp4";
                case Kind.OffWork: return "offWork.mp4";
                case Kind.OvertimeEnd: return "offWork.mp4";
                case Kind.Task: return "stand.mp4";
                default: return "stand.mp4";
            }
        }
    }

    public class Reminder
    {
        public int Minute;
        public Kind Kind;
        public DateTime Date;
        public string Key;
    }

    static class Schedule
    {
        public static List<Reminder> Build(Config c, DateTime day, int overtimeUntil)
        {
            List<KeyValuePair<int, Kind>> items = new List<KeyValuePair<int, Kind>>();
            int step = Math.Max(1, c.IntervalMinutes);

            // MorningFirst = clock-in time (上班). The day starts counting there; the first stand-up is one interval later,
            // then every interval until shortly before lunch.
            int first = HM.Parse(c.MorningFirst), lunchT = HM.Parse(c.Lunch);
            if (first >= 0 && lunchT >= 0)
                for (int t = first + step; t <= lunchT - 10; t += step) items.Add(new KeyValuePair<int, Kind>(t, Kind.Stand));

            int lunch = HM.Parse(c.Lunch);
            if (lunch >= 0) items.Add(new KeyValuePair<int, Kind>(lunch, Kind.Lunch));
            int sleep = HM.Parse(c.Sleep);
            if (sleep >= 0) items.Add(new KeyValuePair<int, Kind>(sleep, Kind.Sleep));

            int off = HM.Parse(c.OffWork);
            int wake = HM.Parse(c.Wake);
            if (wake >= 0)
            {
                items.Add(new KeyValuePair<int, Kind>(wake, Kind.Wake));
                if (off >= 0)
                    for (int t = wake + step; t < off; t += step) items.Add(new KeyValuePair<int, Kind>(t, Kind.Stand));
            }
            if (off >= 0)
            {
                items.Add(new KeyValuePair<int, Kind>(off, Kind.OffWork));
                if (overtimeUntil > off)
                {
                    for (int t = off + step; t < overtimeUntil; t += step) items.Add(new KeyValuePair<int, Kind>(t, Kind.Stand));
                    items.Add(new KeyValuePair<int, Kind>(overtimeUntil, Kind.OvertimeEnd));
                }
            }

            string dk = HM.DayKey(day);
            DateTime start = day.Date;
            return items
                .Where(i => i.Key < 24 * 60)
                .OrderBy(i => i.Key)
                .Select(i => new Reminder
                {
                    Minute = i.Key,
                    Kind = i.Value,
                    Date = start.AddMinutes(i.Key),
                    Key = dk + "-" + HM.Format(i.Key) + "-" + i.Value.ToString()
                })
                .ToList();
        }
    }

    // ------------------------------------------------------------------ win32
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        /// seconds since the last keyboard / mouse input
        public static double IdleSeconds()
        {
            LASTINPUTINFO li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
        }

        [DllImport("kernel32.dll")]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        public static void WakeDisplay()
        {
            SetThreadExecutionState(ES_DISPLAY_REQUIRED);
            mouse_event(0x0001, 1, 0, 0, UIntPtr.Zero);
            mouse_event(0x0001, -1, 0, 0, UIntPtr.Zero);
        }

        public static void SleepDisplay()
        {
            // SC_MONITORPOWER, 2 = off
            PostMessage(new IntPtr(0xFFFF), 0x0112, new IntPtr(0xF170), new IntPtr(2));
        }
    }

    static class LoginItem
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsEnabled
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    return k != null && k.GetValue("BoneUp") != null;
                }
            }
        }

        public static void SetEnabled(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("BoneUp", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                    else if (k.GetValue("BoneUp") != null) k.DeleteValue("BoneUp");
                }
            }
            catch (Exception) { }
        }
    }

    // ------------------------------------------------------------------ copy (texts on the overlay)
    class Copy
    {
        public string Eyebrow, Title, Sub, Say;
        public List<KeyValuePair<string, Action>> Actions = new List<KeyValuePair<string, Action>>();

        static readonly string[] StandSubs =
        {
            "再坐下去，就要长蜘蛛网了。",
            "起来走两步，接杯水，看看窗外 20 秒。",
            "伸个懒腰，转转脖子，把肩膀往后打开。",
            "坐久了容易犯困——去趟茶水间吧。",
            "站起来深呼吸三次，再回来接着干。"
        };
        static readonly Random Rng = new Random();

        public static Copy For(Kind kind, string time, string next, string ot, string elapsed, Controller app, Overlay ov)
        {
            Copy c = new Copy();
            string nextLine = string.IsNullOrEmpty(next) ? "" : "\n下一次提醒 " + next;
            switch (kind)
            {
                case Kind.Wake:
                    c.Eyebrow = time + " · 午休结束"; c.Title = "起床！新一轮开始";
                    c.Sub = "洗把脸，喝口水，清醒一下。" + nextLine; c.Say = "起床啦，新一轮开始";
                    c.Add("我醒了", delegate { app.CloseOverlay(); });
                    c.Add("再睡 5 分钟", delegate { app.Snooze(ov.Kind); });
                    break;
                case Kind.Lunch:
                    c.Eyebrow = time + " · 午饭"; c.Title = "干饭时间到";
                    c.Sub = "离开工位，好好吃饭。\n午睡前少刷会儿手机。"; c.Say = "干饭时间到了";
                    c.Add("去吃饭", delegate { app.CloseOverlay(); });
                    break;
                case Kind.Sleep:
                    c.Eyebrow = time + " · 午休"; c.Title = "关灯，熄屏，睡觉";
                    c.Sub = string.IsNullOrEmpty(next) ? "到点叫你起床。" : next + " 叫你起床。"; c.Say = "该关灯睡觉了";
                    c.Add("帮我熄屏", delegate { app.SleepDisplay(); });
                    c.Add("晚安", delegate { app.CloseOverlay(); });
                    break;
                case Kind.OffWork:
                    if (!string.IsNullOrEmpty(ot))
                    {
                        c.Eyebrow = time + " · 下班时间"; c.Title = "正点下班时间到了";
                        c.Sub = "今天加班到 " + ot + "，先站起来活动一下。"; c.Say = "下班时间到了，起来活动一下";
                        c.Add("好，继续", delegate { app.CloseOverlay(); });
                        c.Add("不加了，现在下班", delegate { app.CancelOvertime(); });
                    }
                    else
                    {
                        c.Eyebrow = time + " · 下班"; c.Title = "下班！今天辛苦了";
                        c.Sub = "关电脑，走人。\n要加班的话，选个结束时间。"; c.Say = "下班啦，今天辛苦了";
                        c.Add("下班 👋", delegate { app.CloseOverlay(); });
                        int t0 = HM.Parse(time);
                        for (int h = 1; h <= 4 && t0 >= 0; h++)
                        {
                            int m = t0 + h * 60;
                            if (m >= 24 * 60) break;
                            int until = m;
                            c.Add("加班到 " + HM.Format(m), delegate { app.SetOvertime(until); });
                        }
                    }
                    break;
                case Kind.Task:
                    c.Eyebrow = "任务模式 · 已专注 " + (string.IsNullOrEmpty(elapsed) ? "60 分钟" : elapsed);
                    c.Title = "站起来，活动一下";
                    c.Sub = StandSubs[Rng.Next(StandSubs.Length)] + (string.IsNullOrEmpty(next) ? "" : "\n活动完回来继续，下一次提醒 " + next);
                    c.Say = "专注很久了，站起来活动一下";
                    c.Add("继续任务", delegate { app.CloseOverlay(); });
                    c.Add("5 分钟后再提醒", delegate { app.Snooze(ov.Kind); });
                    c.Add("结束任务模式", delegate { app.EndTask(); });
                    break;
                case Kind.OvertimeEnd:
                    c.Eyebrow = time + " · 加班结束"; c.Title = "收工！别卷了";
                    c.Sub = "今天就到这儿，明天见。"; c.Say = "加班结束，收工吧";
                    c.Add("下班 👋", delegate { app.CloseOverlay(); });
                    c.Add("再加 1 小时", delegate { app.ExtendOvertime(60); });
                    break;
                default:
                    c.Eyebrow = time + " · 久坐提醒"; c.Title = "站起来，活动一下";
                    c.Sub = StandSubs[Rng.Next(StandSubs.Length)] + nextLine; c.Say = "该站起来活动一下了";
                    c.Add("我起来了", delegate { app.CloseOverlay(); });
                    c.Add("5 分钟后再提醒", delegate { app.Snooze(ov.Kind); });
                    break;
            }
            return c;
        }

        void Add(string label, Action a) { Actions.Add(new KeyValuePair<string, Action>(label, a)); }
    }

    // ------------------------------------------------------------------ full-screen overlay
    public class Overlay
    {
        public readonly Kind Kind;
        readonly Controller app;
        readonly List<Window> windows = new List<Window>();
        readonly List<FrameworkElement> roots = new List<FrameworkElement>();
        MediaPlayer media;
        DispatcherTimer illustrationTimer;
        bool alarmLoop;
        DispatcherTimer closeTimer, speakTimer;
        bool closed;
        Copy copy;

        const string OverlayXaml = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
      xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='Transparent'>
  <Grid.Resources>
    <Style x:Key='Pill' TargetType='Button'>
      <Setter Property='Foreground' Value='#141413'/>
      <Setter Property='Background' Value='#F9FFFCF7'/>
      <Setter Property='BorderBrush' Value='#DFD4C6'/>
      <Setter Property='FontSize' Value='17'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='FontFamily' Value='Microsoft YaHei UI, Segoe UI Emoji'/>
      <Setter Property='Padding' Value='28,13'/>
      <Setter Property='Margin' Value='6'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' CornerRadius='14' Background='{TemplateBinding Background}'
                    BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.82'/></Trigger>
              <Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.65'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Grid.Resources>
  <Grid.RowDefinitions>
    <RowDefinition x:Name='stageRow' Height='50*'/>
    <RowDefinition x:Name='copyRow' Height='50*'/>
  </Grid.RowDefinitions>
  <Rectangle x:Name='backdrop' Grid.RowSpan='2' IsHitTestVisible='False'>
    <Rectangle.Fill>
      <RadialGradientBrush Center='0.5,0.4' GradientOrigin='0.5,0.4' RadiusX='0.6' RadiusY='0.475'>
        <GradientStop Color='#F7FFF9ED' Offset='0'/>
        <GradientStop Color='#F6F2F0E9' Offset='0.55'/>
        <GradientStop Color='#FBECE5D9' Offset='1'/>
      </RadialGradientBrush>
    </Rectangle.Fill>
  </Rectangle>
  <Rectangle x:Name='dim' Grid.RowSpan='2' Fill='Black' Opacity='0' IsHitTestVisible='False'/>
  <Viewbox x:Name='stageBox' Grid.Row='0' Stretch='Uniform' VerticalAlignment='Bottom' Margin='24,24,24,0' Opacity='0'>
    <Grid Width='420' Height='314'>
      <Ellipse Width='277' Height='277' Fill='#65F0CEAA' Margin='0,19,0,0'/>
      <Path Fill='#D57D56' Data='M 0,13 Q 11,12 13,0 Q 15,12 26,13 Q 15,15 13,26 Q 11,15 0,13 Z' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='60,91,0,0'/>
      <Path Fill='#7D996E' Data='M 0,9 Q 8,8 9,0 Q 10,8 18,9 Q 10,10 9,18 Q 8,10 0,9 Z' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,59,69,0'/>
      <Canvas x:Name='art' Width='336' Height='300' IsHitTestVisible='False'/>
    </Grid>
  </Viewbox>
  <Viewbox Grid.Row='1' Stretch='Uniform' StretchDirection='DownOnly' Margin='12,10,12,44' VerticalAlignment='Top' x:Name='messageBox'>
  <StackPanel x:Name='copy' HorizontalAlignment='Center' Opacity='0'>
    <StackPanel.RenderTransform><TranslateTransform x:Name='copyShift' Y='14'/></StackPanel.RenderTransform>
    <TextBlock x:Name='eyebrow' Foreground='#B15333' FontFamily='Microsoft YaHei UI' FontSize='16' FontWeight='SemiBold' HorizontalAlignment='Center'/>
    <TextBlock x:Name='title' Foreground='#141413' FontFamily='Microsoft YaHei UI' FontWeight='Bold' FontSize='76' HorizontalAlignment='Center' Margin='0,8,0,6'/>
    <TextBlock x:Name='sub' Foreground='#B0141413' FontFamily='Microsoft YaHei UI' FontSize='20' TextAlignment='Center' HorizontalAlignment='Center' LineHeight='32'/>
    <WrapPanel x:Name='actions' HorizontalAlignment='Center' Margin='0,22,0,0'/>
  </StackPanel>
  </Viewbox>
  <TextBlock x:Name='hint' Grid.Row='1' VerticalAlignment='Bottom' HorizontalAlignment='Center' Margin='0,0,0,18'
             Foreground='#A14F463B' FontFamily='Microsoft YaHei UI' FontSize='12'/>
</Grid>";

        public Overlay(Controller app, Kind kind, string time, string next, string ot, string elapsed)
        {
            this.app = app;
            Kind = kind;
            copy = Copy.For(kind, time, next, ot, elapsed, app, this);

            WinForms.Screen[] screens = WinForms.Screen.AllScreens;
            Drawing.Point cursor = WinForms.Cursor.Position;
            int primary = 0;
            for (int i = 0; i < screens.Length; i++)
                if (screens[i].Bounds.Contains(cursor)) { primary = i; break; }

            for (int i = 0; i < screens.Length; i++)
                windows.Add(MakeWindow(screens[i].Bounds, i == primary, time));
        }

        Window MakeWindow(Drawing.Rectangle b, bool isPrimary, string time)
        {
            Window w = new Window();
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.Topmost = true;
            w.ShowInTaskbar = false;
            w.ShowActivated = isPrimary;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            double scale = DpiScale();
            w.Left = b.X / scale; w.Top = b.Y / scale; w.Width = b.Width / scale; w.Height = b.Height / scale;
            w.Title = "BoneUp";

            EventHandler place = delegate
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                Native.SetWindowPos(h, Native.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            };
            w.SourceInitialized += place;
            w.ContentRendered += place;

            FrameworkElement root = (FrameworkElement)XamlReader.Parse(OverlayXaml);
            w.Content = root;
            roots.Add(root);

            ((TextBlock)root.FindName("eyebrow")).Text = copy.Eyebrow;
            double hDip = b.Height / scale;
            TextBlock titleText = (TextBlock)root.FindName("title");
            titleText.Text = copy.Title;
            titleText.FontSize = Math.Max(28, Math.Min(66, Math.Min(w.Width/11,hDip*.065)));
            TextBlock subText = (TextBlock)root.FindName("sub");
            subText.Text = copy.Sub;
            subText.FontSize = Math.Max(15, Math.Min(21, hDip * 0.02));
            subText.LineHeight = subText.FontSize * 1.55;
            subText.TextWrapping=TextWrapping.Wrap;subText.MaxWidth=w.Width*.86;
            if(Kind==Kind.Sleep){
                ((Rectangle)root.FindName("dim")).Fill=new SolidColorBrush(Color.FromRgb(51,53,62));
                ((Rectangle)root.FindName("dim")).Opacity=.84;
                titleText.Foreground=Brushes.FloralWhite;subText.Foreground=Brushes.WhiteSmoke;
                ((TextBlock)root.FindName("eyebrow")).Foreground=Brushes.PeachPuff;
                ((TextBlock)root.FindName("hint")).Foreground=Brushes.WhiteSmoke;
            }
            int autoClose = app.Config.AutoCloseSeconds;
            ((TextBlock)root.FindName("hint")).Text = "Enter 确认 · Esc 关闭" + (autoClose > 0 ? " · " + autoClose + " 秒后自动关闭" : "");

            WrapPanel actions = (WrapPanel)root.FindName("actions");
            actions.MaxWidth=Math.Max(360,w.Width-48);
            Style pill = (Style)root.FindResource("Pill");
            for (int i = 0; i < copy.Actions.Count; i++)
            {
                Button btn = new Button();
                btn.Style = pill;
                btn.Content = copy.Actions[i].Key;
                if (i == 0)
                {
                    btn.Background = new SolidColorBrush(Color.FromRgb(198,97,61));
                    btn.BorderBrush = btn.Background;
                    btn.Foreground = Brushes.White;
                }
                Action a = copy.Actions[i].Value;
                btn.Click += delegate { if (!closed) a(); };
                actions.Children.Add(btn);
            }

            Viewbox stageBox = (Viewbox)root.FindName("stageBox");
            if (isPrimary)
            {
                media=new MediaPlayer();
                AddIllustration((Canvas)root.FindName("art"));
            }
            else
            {
                stageBox.Visibility = Visibility.Collapsed;
                ((RowDefinition)root.FindName("stageRow")).Height = new GridLength(0);
                ((Viewbox)root.FindName("messageBox")).VerticalAlignment = VerticalAlignment.Center;
            }

            w.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) app.CloseOverlay();
                else if (e.Key == Key.Enter && copy.Actions.Count > 0 && !closed) copy.Actions[0].Value();
            };
            w.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                // Alt+F4 etc. behaves like the close button
                if (!closed) { e.Cancel = true; app.CloseOverlay(); }
            };
            return w;
        }

        static double DpiScale()
        {
            try
            {
                using (Drawing.Graphics g = Drawing.Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1.0, g.DpiX / 96.0);
            }
            catch (Exception) { return 1.0; }
        }

        void AddIllustration(Canvas stage)
        {
            if(Kind==Kind.OffWork || Kind==Kind.OvertimeEnd) {
                // The companion has left the desk. Keep the farewell independent of its state.
                stage.Children.Add((FrameworkElement)XamlReader.Parse(@"
<Canvas xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='336' Height='300'>
  <Canvas.Clip><EllipseGeometry Center='168,159.5' RadiusX='138' RadiusY='138'/></Canvas.Clip>
  <Ellipse Canvas.Left='30' Canvas.Top='21.5' Width='276' Height='276'>
    <Ellipse.Fill><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'><GradientStop Color='#EB9774' Offset='0'/><GradientStop Color='#FFE4B2' Offset='.61'/></LinearGradientBrush></Ellipse.Fill>
  </Ellipse>
  <Ellipse Canvas.Left='120' Canvas.Top='91' Width='96' Height='96' Fill='#FFF4D3'/>
  <Path Fill='#F1B084' Data='M0,171 Q75,106 152,166 T336,136 V300 H0Z'/>
  <Path Fill='#BF6C51' Data='M0,177 C105,250 180,115 336,183 V300 H0Z'/>
  <Path Fill='#85524C' Data='M0,154 Q95,163 189,217 T336,203 V300 H0Z'/>
  <Path Fill='#4D4647' Data='M0,257 Q135,261 336,189 V300 H0Z'/>
  <Path Stroke='#78473E' StrokeThickness='3.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Data='M90,91 Q99,87 104,98 Q107,89 117,90 M210,70 Q219,67 223,78 Q227,69 236,70 M230,103 Q236,101 241,109 Q245,102 251,103'/>
  <Path Stroke='#4D4647' StrokeThickness='5' StrokeLineJoin='Round' Fill='#4D4647' Data='M219,236 L219,180 235,159 252,180 252,236 Z M234,160 L264,160 280,180 251,180 Z'/>
  <Path Fill='#FFD69F' Data='M227,185 H236 V197 H227 Z M240,185 H248 V197 H240 Z'/>
</Canvas>"));
                return;
            }
            string coat=app.Config.CatBreed;
            var sim=new CatSim {Gender=CatDef.Resolve(coat),InputSync=false,Focus=true,HourMs=36000000};
            sim.InitScene(Kind==Kind.Lunch?"lunch":Kind==Kind.Sleep?"nap":"work");
            sim.Active=Kind!=Kind.Lunch && Kind!=Kind.Sleep;
            sim.Frame();
            if(sim.Active)sim.StandUp();
            var body=new FluidPetView{Sim=sim,Unit=6,Width=336,Height=300};
            var paws=new FluidPetView{Sim=sim,Unit=6,Width=336,Height=300,Arms=true};
            stage.Children.Add(body);stage.Children.Add(paws);
            illustrationTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
            illustrationTimer.Tick+=delegate {
                sim.Frame();body.InvalidateVisual();paws.InvalidateVisual();
                double interval=sim.Active && CatSim.Now()-sim.RefreshAt<2700?33:Kind==Kind.Lunch?40:80;
                if(illustrationTimer.Interval.TotalMilliseconds!=interval)illustrationTimer.Interval=TimeSpan.FromMilliseconds(interval);
            };
        }

        public void Show()
        {
            foreach (Window w in windows) w.Show();
            if (windows.Count > 0)
            {
                Window main = windows.FirstOrDefault(x => x.ShowActivated) ?? windows[0];
                main.Activate();
                main.Focus();
            }

            foreach (FrameworkElement root in roots)
            {
                StackPanel copyPanel = (StackPanel)root.FindName("copy");
                TranslateTransform shift = (TranslateTransform)root.FindName("copyShift");
                DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600));
                fade.BeginTime = TimeSpan.FromMilliseconds(900);
                copyPanel.BeginAnimation(UIElement.OpacityProperty, fade);
                DoubleAnimation up = new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(800));
                up.BeginTime = TimeSpan.FromMilliseconds(900);
                up.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                shift.BeginAnimation(TranslateTransform.YProperty, up);

                Viewbox stageBox = (Viewbox)root.FindName("stageBox");
                stageBox.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)));

                Rectangle backdrop = (Rectangle)root.FindName("backdrop");
                backdrop.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)));
                if (Kind == Kind.Sleep)
                {
                    // Darken the background while retaining readable contrast.
                    DoubleAnimation dim = new DoubleAnimation(.84, .96, TimeSpan.FromMilliseconds(2600));
                    dim.BeginTime = TimeSpan.FromMilliseconds(2100);
                    ((Rectangle)root.FindName("dim")).BeginAnimation(UIElement.OpacityProperty, dim);
                }
            }

            if(illustrationTimer!=null)illustrationTimer.Start();
            if (media != null)
            {
                // Video files carry the same cues as the desktop notifications.
                string path = System.IO.Path.Combine(app.AssetsDir, Kinds.Video(Kind));
                media.Volume = app.Config.Volume;
                media.IsMuted = !app.Config.SoundEnabled || app.Config.CatFocus;
                media.MediaEnded += OnMediaEnded;
                media.Open(new Uri(path, UriKind.Absolute));
                media.Play();
            }

            int seconds = app.Config.AutoCloseSeconds;
            if (seconds > 0)
            {
                closeTimer = new DispatcherTimer();
                closeTimer.Interval = TimeSpan.FromSeconds(seconds);
                closeTimer.Tick += delegate { closeTimer.Stop(); app.OverlayTimedOut(); };
                closeTimer.Start();
            }

            speakTimer = new DispatcherTimer();
            speakTimer.Interval = TimeSpan.FromMilliseconds(1300);
            speakTimer.Tick += delegate { speakTimer.Stop(); if (!closed) app.Speak(copy.Say); };
            speakTimer.Start();
        }

        void OnMediaEnded(object sender, EventArgs e)
        {
            if (closed || media == null) return;
            if (Kind == Kind.Sleep)
            {
                // loop the breathing / Zzz part quietly
                media.IsMuted = true;
                media.Position = TimeSpan.FromSeconds(5.0);
                media.Play();
                return;
            }
            if (media.NaturalDuration.HasTimeSpan)
                media.Position = media.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(60);
            media.Pause();
            // Reuse the volume-controlled player for the full-screen alarm.
            if (Kind == Kind.Wake && !media.IsMuted && media.Volume>0)
            {
                string wav = System.IO.Path.Combine(app.AssetsDir, "wake.wav");
                if (!File.Exists(wav))return;
                if(!alarmLoop){alarmLoop=true;media.Open(new Uri(wav,UriKind.Absolute));}
                else media.Position=TimeSpan.Zero;
                media.Play();
            }
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            if (closeTimer != null) closeTimer.Stop();
            if (speakTimer != null) speakTimer.Stop();
            if(illustrationTimer!=null)illustrationTimer.Stop();
            if (media != null) { media.MediaEnded-=OnMediaEnded;media.Stop(); media.Close(); }

            foreach (FrameworkElement root in roots)
                root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280)));

            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(320);
            t.Tick += delegate
            {
                t.Stop();
                foreach (Window w in windows) w.Close();
            };
            t.Start();
        }
    }

    // ------------------------------------------------------------------ settings window
    class SettingsWindow
    {
        const string SliderMarkup=@"<Style TargetType='Slider'><Setter Property='Height' Value='28'/><Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Track x:Name='PART_Track' Height='22' VerticalAlignment='Center'><Track.DecreaseRepeatButton><RepeatButton Command='{x:Static Slider.DecreaseLarge}'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='4' CornerRadius='2' Background='#C6613D' VerticalAlignment='Center'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='16' Height='16'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='#FFFEFA' Stroke='#C6613D' StrokeThickness='2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='{x:Static Slider.IncreaseLarge}'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='4' CornerRadius='2' Background='#E1DACE' VerticalAlignment='Center'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton></Track></ControlTemplate></Setter.Value></Setter></Style>";
        const string Xaml = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='#FAF9F5' TextElement.Foreground='#3D3932' TextElement.FontFamily='Microsoft YaHei UI' TextElement.FontSize='13' UseLayoutRounding='True'>
  <Grid.Resources>
    <Style TargetType='TextBlock'><Setter Property='VerticalAlignment' Value='Center'/></Style>
    <Style x:Key='Hint' TargetType='TextBlock'><Setter Property='Foreground' Value='#756B60'/><Setter Property='FontSize' Value='12'/><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='Margin' Value='0,5,0,0'/></Style>
    <Style x:Key='PageTitle' TargetType='TextBlock'><Setter Property='FontSize' Value='24'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='#353128'/></Style>
    <Style TargetType='Button'>
      <Setter Property='Background' Value='#EEEAE1'/><Setter Property='Foreground' Value='#514A40'/><Setter Property='BorderBrush' Value='Transparent'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Padding' Value='16,9'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='chrome' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chrome' Property='Opacity' Value='.82'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='chrome' Property='Opacity' Value='.65'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='chrome' Property='BorderBrush' Value='#C6613D'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='CheckBox'><Setter Property='Foreground' Value='#3D3932'/>
      <Setter Property='MinHeight' Value='36'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><Border x:Name='row' CornerRadius='7' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' Padding='0,6'><Grid><ContentPresenter VerticalAlignment='Center' Margin='0,0,58,0' RecognizesAccessKey='True'/><Border x:Name='rail' Width='38' Height='22' CornerRadius='11' Background='#D6D0C5' HorizontalAlignment='Right' VerticalAlignment='Center'><Ellipse x:Name='knob' Width='16' Height='16' Fill='#FFFEFA' HorizontalAlignment='Left' Margin='3,0'/></Border></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='rail' Property='Background' Value='#C6613D'/><Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='row' Property='Background' Value='#F1EEE6'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='row' Property='BorderBrush' Value='#C6613D'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='DayChip' TargetType='CheckBox'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='Margin' Value='0,0,4,6'/><Setter Property='MinWidth' Value='42'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><Border x:Name='chip' Background='#F0EDE5' BorderBrush='Transparent' BorderThickness='1' CornerRadius='7' Padding='5,8'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='chip' Property='Background' Value='#EEDDD0'/><Setter Property='Foreground' Value='#8B5038'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chip' Property='BorderBrush' Value='#D6BCAB'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='chip' Property='BorderBrush' Value='#C6613D'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='TextBox'>
      <Setter Property='Width' Value='86'/><Setter Property='Height' Value='36'/><Setter Property='Background' Value='#F0EDE5'/><Setter Property='BorderBrush' Value='Transparent'/><Setter Property='Foreground' Value='#3D3932'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Padding' Value='10,7'/><Setter Property='HorizontalContentAlignment' Value='Center'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='SelectionBrush' Value='#C6613D'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border x:Name='field' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8'><ScrollViewer x:Name='PART_ContentHost' Margin='0'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='field' Property='BorderBrush' Value='#C6613D'/><Setter TargetName='field' Property='Background' Value='#FFFEFA'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='ComboBoxItem'><Setter Property='Padding' Value='10,8'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='item' CornerRadius='6' Padding='{TemplateBinding Padding}' Background='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='item' Property='Background' Value='#F0ECE3'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='item' Property='Background' Value='#EEDDD0'/><Setter Property='Foreground' Value='#8B5038'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='ComboBox'><Setter Property='Foreground' Value='#3D3932'/>
      <Setter Property='MinWidth' Value='130'/><Setter Property='Height' Value='36'/><Setter Property='MaxDropDownHeight' Value='300'/><Setter Property='HorizontalContentAlignment' Value='Left'/><Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/><Setter Property='ScrollViewer.VerticalScrollBarVisibility' Value='Auto'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
        <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='box' CornerRadius='8' BorderBrush='Transparent' BorderThickness='1' Background='#F0EDE5'><Path Data='M 0,0 L 4,4 L 8,0' Stroke='#81776B' StrokeThickness='1.4' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='Background' Value='#EAE5DB'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#C6613D'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
        <ContentPresenter IsHitTestVisible='False' Margin='12,0,32,0' VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
        <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' IsOpen='{TemplateBinding IsDropDownOpen}' Focusable='False' PopupAnimation='Fade'><Border Background='#FFFEFA' BorderBrush='#E0D9CD' BorderThickness='1' CornerRadius='9' Padding='5' Margin='0,4,0,0' MinWidth='{TemplateBinding ActualWidth}'><ScrollViewer MaxHeight='{TemplateBinding MaxDropDownHeight}' CanContentScroll='True' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup>
        <Border x:Name='focusRing' CornerRadius='8' BorderBrush='Transparent' BorderThickness='1' IsHitTestVisible='False'/>
      </Grid><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='focusRing' Property='BorderBrush' Value='#C6613D'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
    " + SliderMarkup + @"
    <Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='Background' Value='Transparent'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='{TemplateBinding Orientation}'><Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border x:Name='thumb' CornerRadius='3' Margin='1' Background='#D6CFC2'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Background' Value='#B9AE9C'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton></Track></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='GroupBox'>
      <Setter Property='Margin' Value='0,0,0,14'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='GroupBox'>
        <Border CornerRadius='15' Background='#FFFEFA' BorderBrush='#E9E2D8' BorderThickness='1' Padding='17,12,17,10'>
          <StackPanel><TextBlock Text='{TemplateBinding Header}' FontWeight='SemiBold' Foreground='#935035' Margin='0,0,0,6'/><ContentPresenter/></StackPanel>
        </Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='TabItem'>
      <Setter Property='Foreground' Value='#403933'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TabItem'>
        <Border x:Name='nav' Background='Transparent' CornerRadius='10' BorderBrush='Transparent' BorderThickness='1' Padding='4,9'>
          <ContentPresenter x:Name='navLabel' ContentSource='Header' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border><ControlTemplate.Triggers>
          <Trigger Property='IsSelected' Value='True'><Setter TargetName='nav' Property='Background' Value='#FFFEFA'/><Setter TargetName='nav' Property='BorderBrush' Value='#E5DBCD'/><Setter TargetName='navLabel' Property='TextElement.Foreground' Value='#A44424'/><Setter TargetName='navLabel' Property='TextElement.FontWeight' Value='SemiBold'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='navLabel' Property='TextElement.Foreground' Value='#B34726'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='nav' Property='BorderBrush' Value='#C6613D'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='TabControl'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TabControl'>
      <Grid><Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition/></Grid.RowDefinitions>
        <Border Background='#EEE9E0' Padding='3' CornerRadius='12' Margin='0,0,8,16'><UniformGrid Rows='1' IsItemsHost='True' KeyboardNavigation.TabNavigation='Once'/></Border>
        <ContentPresenter x:Name='PART_SelectedContentHost' Grid.Row='1' ContentSource='SelectedContent'/>
      </Grid>
    </ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='Expander'><Setter Property='Margin' Value='0,6,0,10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Expander'><StackPanel><ToggleButton IsChecked='{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' Content='{TemplateBinding Header}' Cursor='Hand'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent' Padding='0,10'><Grid><ContentPresenter Margin='0,0,20,0'/><Path x:Name='arrow' Data='M 0,0 L 4,4 L 0,8' Stroke='#8A8175' StrokeThickness='1.3' HorizontalAlignment='Right' VerticalAlignment='Center'/></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='arrow' Property='Data' Value='M 0,0 L 4,4 L 8,0'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton><ContentPresenter x:Name='content' Visibility='Collapsed' Margin='0,4,0,4'/></StackPanel><ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='content' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='PageScroll' TargetType='ScrollViewer'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollViewer'><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='8'/></Grid.ColumnDefinitions><ScrollContentPresenter x:Name='PART_ScrollContentPresenter' CanContentScroll='{TemplateBinding CanContentScroll}' Content='{TemplateBinding Content}' ContentTemplate='{TemplateBinding ContentTemplate}'/><ScrollBar x:Name='PART_VerticalScrollBar' Grid.Column='1' Width='6' Orientation='Vertical' Minimum='0' Maximum='{TemplateBinding ScrollableHeight}' ViewportSize='{TemplateBinding ViewportHeight}' Value='{Binding VerticalOffset, RelativeSource={RelativeSource TemplatedParent}, Mode=OneWay}' Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'/></Grid></ControlTemplate></Setter.Value></Setter></Style>
  </Grid.Resources>
  <Grid.RowDefinitions><RowDefinition Height='56'/><RowDefinition/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
  <Border x:Name='titleBar' Background='#FAF9F5' Padding='22,0,12,0' BorderBrush='#ECE7DC' BorderThickness='0,0,0,1'><Grid><StackPanel Orientation='Horizontal' VerticalAlignment='Center'><Border Width='25' Height='25' CornerRadius='7' Background='#C6613D' Margin='0,0,10,0'><Viewbox Margin='4'><Path Fill='#FFFAF0' Data='M 1,8 L 1,1 Q 1,0 2,0 L 7,4 Q 10,3 13,4 L 18,0 Q 19,0 19,1 L 19,8 C 23,20 -3,20 1,8 Z M 5,9 A 1.45,1.8 0 1 0 7.9,9 A 1.45,1.8 0 1 0 5,9 M 12,9 A 1.45,1.8 0 1 0 14.9,9 A 1.45,1.8 0 1 0 12,9'/></Viewbox></Border><TextBlock Text='BoneUp' FontSize='15' FontWeight='SemiBold'/><TextBlock Text='设置' Foreground='#9A9082' Margin='12,0,0,0'/></StackPanel><StackPanel Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Center'><Button x:Name='minimizeWindow' Content='−' Background='Transparent' Padding='12,5' ToolTip='最小化'/><Button x:Name='closeWindow' Content='×' Background='Transparent' FontSize='18' Padding='12,3' ToolTip='关闭'/></StackPanel></Grid></Border>
  <Grid Grid.Row='1' Margin='24,20,16,2'>
    <Grid.ColumnDefinitions><ColumnDefinition Width='270'/><ColumnDefinition Width='22'/><ColumnDefinition/></Grid.ColumnDefinitions>
    <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' Style='{StaticResource PageScroll}'>
      <StackPanel>
        <Border Background='#F2E8D9' CornerRadius='19' Padding='0,6,0,18'>
          <StackPanel>
            <Grid Height='218'>
              <Ellipse Width='184' Height='184' Fill='#FAF4E9'/>
              <Path Fill='#D28B60' Data='M 0,8 Q 7,7 8,0 Q 9,7 16,8 Q 9,9 8,16 Q 7,9 0,8 Z' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='38,67,0,0'/>
              <Path Fill='#8E9E78' Data='M 0,6 Q 5,5 6,0 Q 7,5 12,6 Q 7,7 6,12 Q 5,7 0,6 Z' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,39,41,0'/>
              <Canvas x:Name='skinPreview' Width='250' Height='218' IsHitTestVisible='False'/>
            </Grid>
            <TextBlock x:Name='skinPreviewName' HorizontalAlignment='Center' FontSize='19' FontWeight='SemiBold'/>
            <TextBlock Text='保存设置后换班' HorizontalAlignment='Center' Style='{StaticResource Hint}'/>
          </StackPanel>
        </Border>
        <TextBlock Text='选择搭档' FontWeight='SemiBold' Margin='3,16,0,6'/>
        <UniformGrid x:Name='coats' Rows='1'/>
        <ComboBox x:Name='breed' Visibility='Collapsed'/>
      </StackPanel>
    </ScrollViewer>
    <TabControl x:Name='tabs' Grid.Column='2'>
    <TabItem Header='桌面猫咪'><ScrollViewer Style='{StaticResource PageScroll}' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><StackPanel>
      <GroupBox Header='外观'><StackPanel><CheckBox x:Name='catEnabled' Content='显示桌面猫咪'/>
        <DockPanel Margin='0,5,0,4'><TextBlock Text='猫咪大小'/><ComboBox x:Name='scale' HorizontalAlignment='Right'/></DockPanel>
      </StackPanel></GroupBox>
      <GroupBox Header='互动'><StackPanel><CheckBox x:Name='inputSync' Content='跟随键盘和鼠标'/><CheckBox x:Name='keyNames' Content='显示漂浮键名'/><TextBlock Text='共享屏幕时可关闭键名。' Style='{StaticResource Hint}'/></StackPanel></GroupBox>
      <GroupBox Header='声音'><StackPanel><CheckBox x:Name='focus' Content='专注模式（静音并隐藏气泡）'/><CheckBox x:Name='sound' Content='播放音效'/><Grid Margin='0,8,0,0'><Grid.ColumnDefinitions><ColumnDefinition Width='70'/><ColumnDefinition/><ColumnDefinition Width='46'/></Grid.ColumnDefinitions><TextBlock Text='音量'/><Slider x:Name='volume' Grid.Column='1' Minimum='0' Maximum='1'/><TextBlock Grid.Column='2' HorizontalAlignment='Right' Foreground='#8A8175' Text='{Binding Value, ElementName=volume, StringFormat={}{0:P0}}'/></Grid></StackPanel></GroupBox>
    </StackPanel></ScrollViewer></TabItem>
    <TabItem Header='作息与提醒'><ScrollViewer Style='{StaticResource PageScroll}' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><StackPanel Margin='0' TextElement.FontWeight='Normal'>
      <GroupBox Header='提醒节奏'><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='86'/><ColumnDefinition Width='42'/></Grid.ColumnDefinitions><Grid.RowDefinitions><RowDefinition Height='46'/><RowDefinition Height='46'/></Grid.RowDefinitions><TextBlock Text='每隔多久提醒'/><TextBox x:Name='interval' Grid.Column='1'/><TextBlock Grid.Column='2' Text='分钟' Foreground='#8A8175' HorizontalAlignment='Right'/><TextBlock Grid.Row='1' Text='离开多久计为活动'/><TextBox x:Name='awayMin' Grid.Row='1' Grid.Column='1'/><TextBlock Grid.Row='1' Grid.Column='2' Text='分钟' Foreground='#8A8175' HorizontalAlignment='Right'/></Grid></GroupBox>
      <GroupBox Header='固定作息'><StackPanel><CheckBox x:Name='schedule' Content='按固定时间表提醒'/><TextBlock Text='关闭后，可以在「更多选项」中开始任务模式。' Style='{StaticResource Hint}'/><UniformGrid Columns='5' Margin='-3,12,-3,4'>
        <StackPanel Margin='3,0'><TextBlock Text='上班' HorizontalAlignment='Center' Margin='0,0,0,6'/><TextBox x:Name='morningFirst' Width='Auto' Padding='2,6'/></StackPanel>
        <StackPanel Margin='3,0'><TextBlock Text='午饭' HorizontalAlignment='Center' Margin='0,0,0,6'/><TextBox x:Name='lunch' Width='Auto' Padding='2,6'/></StackPanel>
        <StackPanel Margin='3,0'><TextBlock Text='午睡' HorizontalAlignment='Center' Margin='0,0,0,6'/><TextBox x:Name='sleep' Width='Auto' Padding='2,6'/></StackPanel>
        <StackPanel Margin='3,0'><TextBlock Text='下午开始' HorizontalAlignment='Center' Margin='0,0,0,6'/><TextBox x:Name='wake' Width='Auto' Padding='2,6'/></StackPanel>
        <StackPanel Margin='3,0'><TextBlock Text='下班' HorizontalAlignment='Center' Margin='0,0,0,6'/><TextBox x:Name='offWork' Width='Auto' Padding='2,6'/></StackPanel>
      </UniformGrid></StackPanel></GroupBox>
      <GroupBox Header='工作日'><WrapPanel x:Name='days'/></GroupBox>
    </StackPanel></ScrollViewer></TabItem>
    <TabItem Header='更多选项'><ScrollViewer Style='{StaticResource PageScroll}' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><StackPanel Margin='0' TextElement.FontWeight='Normal'>
      <GroupBox Header='临时安排'><StackPanel><Border Background='#F0EDE5' CornerRadius='8' Padding='12,10' Margin='0,0,0,14'><TextBlock x:Name='todayStatus' TextWrapping='Wrap' Foreground='#716758'/></Border><TextBlock Text='这里的安排立即生效，无需保存。' Style='{StaticResource Hint}' Margin='0,0,0,12'/><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><ComboBox x:Name='taskInterval' Margin='0,0,10,0'/><Button x:Name='taskToggle' Grid.Column='1'/></Grid><Grid Margin='0,14,0,10'><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='86'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><TextBlock Text='加班到'/><TextBox x:Name='overtimeUntil' Grid.Column='1'/><Button x:Name='overtimeSet' Grid.Column='2' Content='确定' Margin='8,0,0,0' Padding='12,7'/><Button x:Name='overtimeCancel' Grid.Column='3' Content='取消加班' Background='Transparent' Padding='10,7' Margin='4,0,0,0'/></Grid><Button x:Name='todayToggle' HorizontalAlignment='Left' Background='Transparent' Padding='0,8' Foreground='#AC6347'/><Expander Header='今日安排'><TextBlock x:Name='todayPlan' TextWrapping='Wrap' Foreground='#81776B' LineHeight='26'/></Expander></StackPanel></GroupBox>
      <GroupBox Header='启动'><CheckBox x:Name='login' Content='开机自动启动'/></GroupBox>
      <Expander Header='动画预览与其他'><StackPanel><Grid Margin='0,6,0,0'><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><ComboBox x:Name='previewKind' Margin='0,0,10,0'/><Button x:Name='preview' Grid.Column='1' Content='预览'/></Grid><TextBlock Text='先显示猫咪再预览，播放后会自动恢复。' Style='{StaticResource Hint}'/><WrapPanel Margin='0,12,0,0'><Button x:Name='screenOff' Content='现在熄屏' Background='Transparent' Foreground='#81776B' Padding='0,8' Margin='0,0,24,0'/></WrapPanel></StackPanel></Expander>
    </StackPanel></ScrollViewer></TabItem>
  </TabControl>
  </Grid>
  <Border Grid.Row='2' Background='#FAF9F5' BorderBrush='#ECE7DC' BorderThickness='0,1,0,0' Padding='22,12'><StackPanel><TextBlock x:Name='error' Foreground='#AF593D' TextWrapping='Wrap' Margin='148,0,0,6'><TextBlock.Style><Style TargetType='TextBlock'><Style.Triggers><Trigger Property='Text' Value=''><Setter Property='Visibility' Value='Collapsed'/></Trigger></Style.Triggers></Style></TextBlock.Style></TextBlock><DockPanel><Button x:Name='reset' Content='恢复默认' DockPanel.Dock='Left' Background='Transparent' Foreground='#8A8175' Padding='8,9'/><StackPanel Orientation='Horizontal' HorizontalAlignment='Right'><Button x:Name='cancel' Content='取消' IsCancel='True' Background='Transparent' Margin='0,0,12,0'/><Button x:Name='save' Content='保存设置' IsDefault='True' Background='#C6613D' Foreground='#FFFEFA' Padding='23,9'/></StackPanel></DockPanel></StackPanel></Border>
  <StackPanel Visibility='Collapsed'><CheckBox x:Name='voice'/><TextBox x:Name='morningLast'/><TextBox x:Name='snooze'/><TextBox x:Name='autoClose'/></StackPanel>
</Grid>
";

        static Style quickSlider;
        public static Style QuickSlider() {
            if(quickSlider==null) {
                quickSlider=(Style)XamlReader.Parse(SliderMarkup.Replace("<Style ","<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' "));
            }
            return quickSlider;
        }

        static readonly string[] DayNames = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

        public static Window Open(Controller app, bool show = true)
        {
            FrameworkElement root = (FrameworkElement)XamlReader.Parse(Xaml);
            Window w = new Window();
            w.Title = "BoneUp 设置";
            w.Background = new SolidColorBrush(Color.FromRgb(250,249,245));w.Foreground = new SolidColorBrush(Color.FromRgb(20,20,19));
            w.Content = root;
            w.Width=Math.Min(812,SystemParameters.WorkArea.Width);w.Height=Math.Min(670,SystemParameters.WorkArea.Height-36);
            w.MinWidth=Math.Min(736,w.Width);w.MinHeight=Math.Min(500,w.Height);w.ResizeMode=ResizeMode.CanResize;
            w.WindowStyle=WindowStyle.None;
            System.Windows.Shell.WindowChrome.SetWindowChrome(w,new System.Windows.Shell.WindowChrome {CaptionHeight=0,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(10),UseAeroCaptionButtons=false});
            T<Button>(root,"closeWindow").Click+=delegate {w.Close();};
            T<Button>(root,"minimizeWindow").Click+=delegate {w.WindowState=WindowState.Minimized;};
            T<Border>(root,"titleBar").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(e.ClickCount==2)w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;else if(e.LeftButton==MouseButtonState.Pressed)w.DragMove();};
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.FontFamily = new FontFamily("Microsoft YaHei UI");
            string ico = System.IO.Path.Combine(app.AssetsDir, "app.ico");
            if (File.Exists(ico))
            {
                try { w.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(ico)); } catch (Exception) { }
            }

            WrapPanel days = (WrapPanel)root.FindName("days");
            CheckBox[] dayBoxes = new CheckBox[7];
            int[] order = { 1, 2, 3, 4, 5, 6, 0 };
            foreach (int d in order)
            {
                CheckBox cb = new CheckBox();
                cb.Content = DayNames[d]; cb.Style=(Style)root.FindResource("DayChip");
                dayBoxes[d] = cb;
                days.Children.Add(cb);
            }

            ComboBox breed=T<ComboBox>(root,"breed"),scale=T<ComboBox>(root,"scale"),task=T<ComboBox>(root,"taskInterval"),preview=T<ComboBox>(root,"previewKind");
            foreach(string[] skin in Controller.CatSkins)breed.Items.Add(new ComboBoxItem {Content=skin[1],Tag=skin[0]});
            foreach(int value in new[]{3,4,5})scale.Items.Add(new ComboBoxItem {Content=value==3?"小":value==4?"中":"大",Tag=value});
            foreach(int value in new[]{25,45,60,90})task.Items.Add(new ComboBoxItem {Content="每 "+value+" 分钟提醒",Tag=value});
            foreach(string[] item in new[]{new[]{"开始犯困","tired"},new[]{"低头打盹","doze"},new[]{"困得睡着","asleep"},new[]{"午饭","lunch"},new[]{"午睡","sleep"},new[]{"起床","wake"},new[]{"下班离开","offWork"},new[]{"加班陪伴","overtime"}})preview.Items.Add(new ComboBoxItem {Content=item[0],Tag=item[1]});
            preview.SelectedIndex=0;
            // A separate, silent simulation renders only on selection changes; no hooks or timer.
            var skinSim=new CatSim();skinSim.InitScene("work");skinSim.Active=true;skinSim.InputSync=false;skinSim.Focus=true;skinSim.HourMs=36000000;
            var skinBody=new FluidPetView {Sim=skinSim,HideBlink=true,Unit=4.55,Width=255,Height=228,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,RenderTransform=new TranslateTransform(0,-13)};
            var skinArms=new FluidPetView {Sim=skinSim,Unit=4.55,Width=255,Height=228,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Arms=true,HideDesk=false,RenderTransform=new TranslateTransform(0,-13)};
            T<Canvas>(root,"skinPreview").Children.Add(skinBody);T<Canvas>(root,"skinPreview").Children.Add(skinArms);
            var coats=T<System.Windows.Controls.Primitives.UniformGrid>(root,"coats");
            foreach(ComboBoxItem option in breed.Items) {
                var swatch=new Button{ToolTip=option.Content,Padding=new Thickness(0),Height=96,Margin=new Thickness(3),Tag=option};
                System.Windows.Automation.AutomationProperties.SetName(swatch,(string)option.Content);
                var card=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};
                var icon=FluidPetView.Portrait((string)option.Tag);icon.Width=58;icon.Height=55;
                card.Children.Add(icon);
                card.Children.Add(new TextBlock {Text=(string)option.Content,FontSize=13,Margin=new Thickness(0,4,0,0),HorizontalAlignment=HorizontalAlignment.Center});
                swatch.Content=card;
                swatch.Click+=delegate {breed.SelectedItem=swatch.Tag;};
                coats.Children.Add(swatch);
            }
            breed.SelectionChanged+=delegate {
                ComboBoxItem item=breed.SelectedItem as ComboBoxItem;if(item==null)return;
                foreach(Button swatch in coats.Children) {
                    bool chosen=swatch.Tag==item;
                    swatch.Background=chosen?new SolidColorBrush(Color.FromRgb(251,229,213)):Brushes.Transparent;
                    swatch.BorderBrush=chosen?new SolidColorBrush(Color.FromRgb(202,100,65)):Brushes.Transparent;
                }
                skinSim.Gender=(string)item.Tag;skinSim.Frame();skinBody.InvalidateVisual();skinArms.InvalidateVisual();
                T<TextBlock>(root,"skinPreviewName").Text=(string)item.Content;
            };
            Action refresh=delegate {
                T<TextBlock>(root,"todayStatus").Text=app.TodayStatus;
                T<TextBlock>(root,"todayPlan").Text=app.TodayPlan;
                T<Button>(root,"taskToggle").Content=app.TaskRunning?"结束任务模式":"开始任务模式";
                T<Button>(root,"todayToggle").Content=app.RemindingToday?"今天不提醒":"今天照常提醒";
                T<Button>(root,"overtimeCancel").IsEnabled=app.TodayOvertime>0;
            };
            T<TextBox>(root,"overtimeUntil").Text=HM.Format(app.TodayOvertime>0?app.TodayOvertime:Math.Min(1439,Math.Max(HM.MinutesOf(DateTime.Now),HM.Parse(app.Config.OffWork))+60));
            T<CheckBox>(root,"login").IsChecked=LoginItem.IsEnabled;
            T<Button>(root,"taskToggle").Click+=delegate {if(app.TaskRunning)app.EndTask();else app.StartTask((int)((ComboBoxItem)task.SelectedItem).Tag);refresh();};
            T<Button>(root,"todayToggle").Click+=delegate {app.ToggleToday();refresh();};
            T<Button>(root,"overtimeSet").Click+=delegate {
                int until=HM.Parse(T<TextBox>(root,"overtimeUntil").Text.Trim().Replace("：",":"));
                if(until<=HM.MinutesOf(DateTime.Now)){T<TextBlock>(root,"error").Text="请输入今天晚于当前时间的加班结束时间（HH:MM）。";return;}
                app.SetOvertime(until);T<TextBlock>(root,"error").Text="";refresh();
            };
            T<Button>(root,"overtimeCancel").Click+=delegate {app.CancelOvertime();refresh();};
            T<Button>(root,"preview").Click+=delegate {T<TextBlock>(root,"error").Text=app.PreviewCat((string)((ComboBoxItem)preview.SelectedItem).Tag)?"":"请先开启「显示桌面猫咪」并保存，再预览。";};
            T<Button>(root,"screenOff").Click+=delegate {app.SleepDisplay();};
            T<Button>(root,"cancel").Click+=delegate {w.Close();};
            w.Activated+=delegate {refresh();};refresh();
            Action<Config> fill = delegate(Config c)
            {
                T<TextBox>(root, "morningFirst").Text = c.MorningFirst;
                T<TextBox>(root, "morningLast").Text = c.MorningLast;
                T<TextBox>(root, "lunch").Text = c.Lunch;
                T<TextBox>(root, "sleep").Text = c.Sleep;
                T<TextBox>(root, "wake").Text = c.Wake;
                T<TextBox>(root, "offWork").Text = c.OffWork;
                T<TextBox>(root, "interval").Text = c.IntervalMinutes.ToString();
                T<TextBox>(root, "awayMin").Text = c.AwayMinutes.ToString();
                T<TextBox>(root, "snooze").Text = c.SnoozeMinutes.ToString();
                T<TextBox>(root, "autoClose").Text = c.AutoCloseSeconds.ToString();
                T<CheckBox>(root, "sound").IsChecked = c.SoundEnabled;
                T<CheckBox>(root, "voice").IsChecked = c.VoiceEnabled;
                T<Slider>(root, "volume").Value = c.Volume;
                T<CheckBox>(root, "schedule").IsChecked = c.ScheduleEnabled;
                T<CheckBox>(root,"catEnabled").IsChecked=c.CatEnabled;
                T<CheckBox>(root,"inputSync").IsChecked=c.InputSync;
                T<CheckBox>(root,"keyNames").IsChecked=c.ShowKeyNames;
                T<CheckBox>(root,"focus").IsChecked=c.CatFocus;
                foreach(ComboBoxItem item in breed.Items)if((string)item.Tag==c.CatBreed)breed.SelectedItem=item;
                if(breed.SelectedIndex<0)breed.SelectedIndex=0;
                foreach(ComboBoxItem item in scale.Items)if((int)item.Tag==c.CatScale)scale.SelectedItem=item;
                if(scale.SelectedIndex<0)scale.SelectedIndex=1;
                foreach(ComboBoxItem item in task.Items)if((int)item.Tag==c.TaskInterval)task.SelectedItem=item;
                if(task.SelectedIndex<0)task.SelectedIndex=0;
                for (int d = 0; d < 7; d++) dayBoxes[d].IsChecked = c.Workdays != null && c.Workdays.Contains(d);
            };
            fill(app.Config);

            T<Button>(root, "reset").Click += delegate { fill(new Config()); };
            T<Button>(root, "save").Click += delegate
            {
                Config c = new Config();
                List<string> bad = new List<string>();
                c.MorningFirst = Time(root, "morningFirst", "第一次提醒", bad);
                c.MorningLast = Time(root, "morningLast", "上午最后一次", bad); // no longer used; kept for old configs
                c.Lunch = Time(root, "lunch", "吃饭", bad);
                c.Sleep = Time(root, "sleep", "关灯睡觉", bad);
                c.Wake = Time(root, "wake", "起床", bad);
                c.OffWork = Time(root, "offWork", "下班", bad);
                c.IntervalMinutes = Num(root, "interval", 1, 60, 60, "久坐提醒间隔", bad);
                c.AwayMinutes = Num(root, "awayMin", 3, 30, 5, "离开电脑几分钟算站起来", bad);
                c.SnoozeMinutes = Num(root, "snooze", 1, 30, 5, "稍后提醒", bad);
                c.AutoCloseSeconds = Num(root, "autoClose", 0, 600, 120, "自动关闭", bad);
                c.SoundEnabled = T<CheckBox>(root, "sound").IsChecked == true;
                c.VoiceEnabled = T<CheckBox>(root, "voice").IsChecked == true;
                c.Volume = T<Slider>(root, "volume").Value;
                c.ScheduleEnabled = T<CheckBox>(root, "schedule").IsChecked == true;
                c.TaskInterval = (int)((ComboBoxItem)task.SelectedItem).Tag;
                c.CatEnabled=T<CheckBox>(root,"catEnabled").IsChecked==true;
                c.CatBreed=(string)((ComboBoxItem)breed.SelectedItem).Tag;
                c.CatScale=(int)((ComboBoxItem)scale.SelectedItem).Tag;
                c.InputSync=T<CheckBox>(root,"inputSync").IsChecked==true;
                c.ShowKeyNames=T<CheckBox>(root,"keyNames").IsChecked==true;
                c.CatFocus=T<CheckBox>(root,"focus").IsChecked==true;
                List<int> wd = new List<int>();
                for (int d = 0; d < 7; d++) if (dayBoxes[d].IsChecked == true) wd.Add(d);
                c.Workdays = wd.ToArray();
                if (bad.Count > 0)
                {
                    T<TextBlock>(root, "error").Text = "请检查：" + string.Join("、", bad.ToArray());
                    return;
                }
                app.ApplyConfig(c);
                bool login=T<CheckBox>(root,"login").IsChecked==true;if(login!=LoginItem.IsEnabled)LoginItem.SetEnabled(login);
                w.Close();
            };
            if(show){w.Show();w.Activate();}
            return w;
        }

        static TT T<TT>(FrameworkElement root, string name) where TT : class { return root.FindName(name) as TT; }

        static string Time(FrameworkElement root, string name, string label, List<string> bad)
        {
            string s = T<TextBox>(root, name).Text.Trim().Replace("：", ":");
            int m = HM.Parse(s);
            if (m < 0) { bad.Add(label); return "00:00"; }
            return HM.Format(m);
        }

        static int Num(FrameworkElement root, string name, int min, int max, int fallback, string label, List<string> bad)
        {
            int v;
            if (!int.TryParse(T<TextBox>(root, name).Text.Trim(), out v) || v < min || v > max)
            {
                bad.Add(label + "（" + min + "–" + max + "）");
                return fallback;
            }
            return v;
        }
    }

    // ------------------------------------------------------------------ summary window (day / week / month)
    public enum StatsMode { Day, Week, Month }

    public class StatsWindow
    {
        static readonly Brush Surface = Solid(250,249,245), Card = Solid(255,254,251), Grid_ = Solid(231,225,214);
        static readonly Brush Ink = Solid(0x14, 0x14, 0x13), Muted = Solid(0x7A, 0x78, 0x70);
        static readonly Brush SitFill = Solid(211,108,72), ActiveFill = Solid(93,137,110), Hit = Solid(0xFF, 0xFF, 0xFF, 0x00);
        static readonly string[] Week = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
        const double ChartW = 492, ChartH = 108, AxisW = 30;

        readonly Dictionary<string, DayStats> history;
        readonly int interval, awayMinutes;
        readonly bool catEnabled;
        readonly StackPanel root = new StackPanel { Margin = new Thickness(23, 16, 23, 20), Width = 524 };
        StatsMode mode = StatsMode.Day;
        DateTime day = DateTime.Today; // any date inside the period on screen

        static Brush Solid(byte r, byte g, byte b, byte a = 255)
        {
            SolidColorBrush s = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            s.Freeze();
            return s;
        }

        StatsWindow(Dictionary<string, DayStats> history, int interval, int awayMinutes, bool catEnabled)
        {
            this.history = history; this.interval = interval; this.awayMinutes = awayMinutes; this.catEnabled = catEnabled;
        }

        public static Window Open(string assetsDir, Dictionary<string, DayStats> history, int interval, int awayMinutes, bool catEnabled, DateTime? show = null, StatsMode startMode = StatsMode.Day, string coat = "lion")
        {
            StatsWindow s = new StatsWindow(history, interval, awayMinutes, catEnabled);
            s.mode = startMode;
            if (show.HasValue) s.day = show.Value.Date;
            s.Render();
            Window w = new Window();
            w.Title = "BoneUp 总结";
            var shell=new DockPanel{Background=Surface};
            var titleBar=new DockPanel {Background=Surface,Margin=new Thickness(20,12,16,0)};
            var close=new Button {Content="×",FontSize=20,Background=Brushes.Transparent,Foreground=Ink,
                BorderThickness=new Thickness(0),Cursor=Cursors.Hand,Width=32,Height=32,ToolTip="关闭"};
            close.Click+=delegate{w.Close();};DockPanel.SetDock(close,Dock.Right);titleBar.Children.Add(close);
            var icon=FluidPetView.Portrait(CatDef.Resolve(coat));titleBar.Children.Add(icon);
            var name=Text("活动总结",18,Ink,true);name.Margin=new Thickness(10,0,0,0);titleBar.Children.Add(name);
            titleBar.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)w.DragMove();};
            DockPanel.SetDock(titleBar,Dock.Top);shell.Children.Add(titleBar);
            shell.Children.Add(new ScrollViewer{Content=s.root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            w.Content=shell;w.WindowStyle=WindowStyle.None;
            System.Windows.Shell.WindowChrome.SetWindowChrome(w,new System.Windows.Shell.WindowChrome {
                CaptionHeight=0,ResizeBorderThickness=new Thickness(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
            w.MaxHeight=Math.Max(200,SystemParameters.WorkArea.Height-32);
            w.Width=590;
            w.Background = Surface;
            w.SizeToContent = SizeToContent.Height;
            w.ResizeMode = ResizeMode.NoResize;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.FontFamily = new FontFamily("Microsoft YaHei UI");
            string ico = System.IO.Path.Combine(assetsDir, "app.ico");
            if (File.Exists(ico))
            {
                try { w.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(ico)); } catch (Exception) { }
            }
            w.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) w.Close();
                else if (e.Key == Key.Left) s.Go(-1);
                else if (e.Key == Key.Right) s.Go(1);
            };
            DispatcherTimer live = new DispatcherTimer();
            live.Interval = TimeSpan.FromSeconds(30);
            live.Tick += delegate { s.Render(); };
            live.Start();
            w.Closed += delegate { live.Stop(); };
            w.Show();
            w.Activate();
            return w;
        }

        // ---------- periods

        static DateTime MondayOf(DateTime d) { return d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }

        DateTime Start(DateTime d)
        {
            if (mode == StatsMode.Week) return MondayOf(d);
            if (mode == StatsMode.Month) return new DateTime(d.Year, d.Month, 1);
            return d.Date;
        }

        DateTime Shift(DateTime d, int delta)
        {
            if (mode == StatsMode.Week) return d.AddDays(7 * delta);
            if (mode == StatsMode.Month) return d.AddMonths(delta);
            return d.AddDays(delta);
        }

        void Go(int delta)
        {
            DateTime d = Shift(day, delta);
            if (Start(d) > DateTime.Today) return;
            day = d > DateTime.Today ? DateTime.Today : d;
            Render();
        }

        DayStats Of(DateTime d)
        {
            DayStats s;
            return history.TryGetValue(HM.DayKey(d), out s) ? s : null;
        }

        List<DateTime> DaysOf(DateTime anyDay)
        {
            DateTime start = Start(anyDay), end = Shift(start, 1);
            List<DateTime> list = new List<DateTime>();
            for (DateTime d = start; d < end; d = d.AddDays(1)) list.Add(d);
            return list;
        }

        DayStats SumOf(List<DateTime> days, out int worked)
        {
            DayStats total = new DayStats();
            worked = 0;
            foreach (DateTime d in days)
            {
                DayStats s = Of(d);
                if (s == null || !s.HasData) continue;
                total.Add(s);
                worked++;
            }
            return total;
        }

        string Title()
        {
            DateTime today = DateTime.Today, start = Start(day);
            if (mode == StatsMode.Week)
            {
                DateTime last = start.AddDays(6);
                return start.Month + " 月 " + start.Day + " 日 – " + (last.Month != start.Month ? last.Month + " 月 " : "") + last.Day + " 日" + (start == MondayOf(today) ? " · 本周" : "");
            }
            if (mode == StatsMode.Month)
                return start.Year + " 年 " + start.Month + " 月" + (start.Year == today.Year && start.Month == today.Month ? " · 本月" : "");
            return day.Month + " 月 " + day.Day + " 日 " + Week[(int)day.DayOfWeek] + (day == today ? " · 今天" : "");
        }

        string PeriodVerdict(List<DateTime> days, DayStats total, int worked)
        {
            if (worked == 0) return "这段时间没有上班记录。";
            string s = "上班 " + worked + " 天，日均坐 " + DayStats.Dur((double)total.SitMs / worked) + "，共站起来 " + total.Stands + " 次";
            if (total.Stands > 0) s += "，平均每 " + DayStats.Dur((double)total.SitMs / total.Stands) + "一次";
            s += "。";

            DateTime peak = days[0];
            long peakSit = -1;
            foreach (DateTime d in days)
            {
                DayStats ds = Of(d);
                if (ds != null && ds.SitMs > peakSit) { peakSit = ds.SitMs; peak = d; }
            }
            s += "坐得最久的是" + (mode == StatsMode.Week ? Week[(int)peak.DayOfWeek] : " " + peak.Month + " 月 " + peak.Day + " 日") + "（" + DayStats.Dur(peakSit) + "）。";

            int prevWorked;
            DayStats prev = SumOf(DaysOf(Shift(Start(day), -1)), out prevWorked);
            if (prevWorked > 0)
            {
                string name = mode == StatsMode.Week ? "上周" : "上月";
                double diff = (double)total.SitMs / worked - (double)prev.SitMs / prevWorked;
                if (Math.Abs(diff) < 5 * 60000) s += "日均久坐和" + name + "差不多。";
                else s += "日均比" + name + (diff > 0 ? "多坐 " : "少坐 ") + DayStats.Dur(Math.Abs(diff)) + "。";
            }
            return s;
        }

        // ---------- drawing

        static TextBlock Text(string t, double size, Brush fg, bool bold = false)
        {
            TextBlock b = new TextBlock { Text = t, FontSize = size, Foreground = fg, VerticalAlignment = VerticalAlignment.Center };
            if (bold) b.FontWeight = FontWeights.Bold;
            return b;
        }

        void Render()
        {
            root.Children.Clear();
            root.Children.Add(Tabs());

            DockPanel head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBlock next = NavArrow("›", 1, Start(Shift(day, 1)) <= DateTime.Today);
            DockPanel.SetDock(next, Dock.Right); head.Children.Add(next);
            TextBlock prev = NavArrow("‹", -1, true);
            DockPanel.SetDock(prev, Dock.Left); head.Children.Add(prev);
            TextBlock titleText = Text(Title(), 16, Ink, true);
            titleText.TextAlignment = TextAlignment.Center;
            head.Children.Add(titleText);
            root.Children.Add(head);

            List<DateTime> days = DaysOf(day);
            int worked;
            DayStats d;
            if (mode == StatsMode.Day) { d = Of(day) ?? new DayStats(); worked = d.HasData ? 1 : 0; }
            else d = SumOf(days, out worked);

            TextBlock verdict = Text(mode == StatsMode.Day ? d.Verdict(interval) : PeriodVerdict(days, d, worked), 13, Ink);
            verdict.TextWrapping = TextWrapping.Wrap; verdict.LineHeight = 20; verdict.Margin = new Thickness(0, 0, 0, 12);
            var insight=new Border {Background=Solid(246,237,226),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,14,0,0),Padding=new Thickness(15,11,15,11),Child=verdict};
            verdict.Margin=new Thickness(0);

            System.Windows.Controls.Primitives.UniformGrid cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 2, Margin = new Thickness(-3, 0, -3, 0) };
            if (mode == StatsMode.Day)
            {
                cards.Children.Add(StatCard("久坐", DayStats.Dur(d.SitMs)));
                cards.Children.Add(StatCard("活动", DayStats.Dur(d.ActiveMs)));
                cards.Children.Add(StatCard("站起来", d.Stands + " 次"));
                cards.Children.Add(StatCard("最长连坐", DayStats.Dur(d.LongestMs)));
                cards.Children.Add(StatCard("超时久坐", DayStats.Dur(d.BoneMs)));
                cards.Children.Add(StatCard("加班", DayStats.Dur(d.OvertimeMs)));
            }
            else
            {
                cards.Children.Add(StatCard("久坐合计", DayStats.Dur(d.SitMs)));
                cards.Children.Add(StatCard("日均久坐", DayStats.Dur(worked > 0 ? (double)d.SitMs / worked : 0)));
                cards.Children.Add(StatCard("活动合计", DayStats.Dur(d.ActiveMs)));
                cards.Children.Add(StatCard("站起来", d.Stands + " 次"));
                cards.Children.Add(StatCard("最长连坐", DayStats.Dur(d.LongestMs)));
                cards.Children.Add(StatCard("加班合计", DayStats.Dur(d.OvertimeMs)));
            }
            root.Children.Add(cards);
            double total=d.SitMs+(double)d.ActiveMs;
            if(total>0){
                var ratio=new Grid {Height=8,Margin=new Thickness(2,13,2,0)};
                ratio.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(d.SitMs/total,GridUnitType.Star)});
                ratio.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(d.ActiveMs/total,GridUnitType.Star)});
                var sitting=new Border{Background=SitFill,CornerRadius=new CornerRadius(4),ToolTip="久坐 "+(d.SitMs/total).ToString("P0")};
                var moving=new Border{Background=ActiveFill,CornerRadius=new CornerRadius(4),ToolTip="活动 "+(d.ActiveMs/total).ToString("P0")};
                Grid.SetColumn(moving,1);ratio.Children.Add(sitting);ratio.Children.Add(moving);root.Children.Add(ratio);
            }

            if (mode == StatsMode.Day)
            {
                Chart("分时记录  ·  分钟",HourChart(d,1));
            }
            else
            {
                Chart("每日记录  ·  小时   /   点柱子查看当天",DayChart(days));
                Chart("每小时平均  ·  分钟",HourChart(d,Math.Max(1,worked)));
            }
            root.Children.Add(insight);
            TextBlock note = Text("活动时长按离开键鼠的时间估算，离开满 " + awayMinutes + " 分钟计入。午饭、午睡和下班后不计入。"
                + (catEnabled ? "" : "猫咪隐藏期间暂停记录。"), 11, Muted);
            note.TextWrapping = TextWrapping.Wrap; note.LineHeight = 16; note.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(note);
        }

        void Chart(string title,FrameworkElement plot) {
            var content=new StackPanel();
            content.Children.Add(Section(title));content.Children.Add(plot);
            root.Children.Add(new Border {Child=content,CornerRadius=new CornerRadius(14),Margin=new Thickness(0,14,0,0),
                BorderBrush=Grid_,BorderThickness=new Thickness(1),Padding=new Thickness(14,0,14,14),Background=Card});
        }

        FrameworkElement Tabs()
        {
            System.Windows.Controls.Primitives.UniformGrid g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 1, Margin = new Thickness(0) };
            string[] names = { "按日", "按周", "按月" };
            StatsMode[] modes = { StatsMode.Day, StatsMode.Week, StatsMode.Month };
            for (int i = 0; i < 3; i++)
            {
                StatsMode m = modes[i];
                bool on = m == mode;
                TextBlock t = Text(names[i], 13, on ? Brushes.White : Muted, on);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                Border b = new Border { Child = t, Padding = new Thickness(0, 7, 0, 7), CornerRadius = new CornerRadius(9), Background = on ? SitFill : Hit, Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += delegate { mode = m; Render(); };
                b.MouseEnter+=delegate{if(!on)b.Background=Card;};
                b.MouseLeave+=delegate{if(!on)b.Background=Hit;};
                g.Children.Add(b);
            }
            return new Border{Child=g,Background=Solid(239,235,227),Padding=new Thickness(3),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,0,10)};
        }

        TextBlock NavArrow(string glyph, int delta, bool enabled)
        {
            TextBlock t = Text(glyph, 22, enabled ? Ink : Grid_, true);
            t.Padding = new Thickness(10, 0, 10, 2); t.Background = Hit;
            if (enabled)
            {
                t.Cursor = Cursors.Hand;
                t.MouseLeftButtonUp += delegate { Go(delta); };
            }
            return t;
        }

        static FrameworkElement StatCard(string label, string value)
        {
            StackPanel s = new StackPanel();
            s.Children.Add(Text(label, 11, Muted));
            Brush color=label.StartsWith("活动")?Solid(62,112,85):label.StartsWith("久坐")?Solid(175,76,44):Ink;
            TextBlock v=Text(value,17,color,true);v.Margin=new Thickness(0,4,0,0);
            s.Children.Add(v);
            return new Border { Background = Card, BorderBrush=Grid_,BorderThickness=new Thickness(1),CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 10, 6, 11), Margin = new Thickness(3), Child = s };
        }

        static FrameworkElement Section(string title)
        {
            DockPanel p = new DockPanel { Margin = new Thickness(0, 14, 0, 13) };
            StackPanel legend = new StackPanel { Orientation = Orientation.Horizontal };
            legend.Children.Add(Swatch(SitFill)); legend.Children.Add(Text("久坐", 11, Muted));
            legend.Children.Add(Swatch(ActiveFill)); legend.Children.Add(Text("活动", 11, Muted));
            DockPanel.SetDock(legend, Dock.Right); p.Children.Add(legend);
            p.Children.Add(Text(title, 12, Ink, true));
            return p;
        }

        static FrameworkElement Swatch(Brush fill)
        {
            return new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = fill, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        }

        static Canvas Plot(double max, double[] ticks)
        {
            Canvas c = new Canvas { Width = ChartW, Height = ChartH + 18 };
            foreach (double t in ticks)
            {
                double y = ChartH - t / max * ChartH;
                Rectangle line = new Rectangle { Width = ChartW - AxisW, Height = 1, Fill = Grid_ };
                Canvas.SetLeft(line, AxisW); Canvas.SetTop(line, y);
                c.Children.Add(line);
                TextBlock lb = Text(t.ToString(CultureInfo.InvariantCulture), 10, Muted);
                Canvas.SetLeft(lb, 0); Canvas.SetTop(lb, y - 7);
                c.Children.Add(lb);
            }
            return c;
        }

        // sitting at the bottom, activity on top, a 2 px gap between them; only the top end of the stack is rounded
        static void Stack(Canvas c, double x, double w, double sitH, double activeH)
        {
            const double gap = 2;
            bool both = sitH >= 1 && activeH >= 1;
            if (sitH >= 1)
            {
                Border s = new Border { Width = w, Height = sitH, Background = SitFill, CornerRadius = both ? new CornerRadius(0) : new CornerRadius(3, 3, 0, 0) };
                Canvas.SetLeft(s, x); Canvas.SetTop(s, ChartH - sitH);
                c.Children.Add(s);
            }
            if (activeH >= 1)
            {
                double bottom = sitH >= 1 ? sitH + gap : 0;
                Border a = new Border { Width = w, Height = activeH, Background = ActiveFill, CornerRadius = new CornerRadius(3, 3, 0, 0) };
                Canvas.SetLeft(a, x); Canvas.SetTop(a, ChartH - bottom - activeH);
                c.Children.Add(a);
            }
        }

        static TextBlock AxisLabel(string t, double centerX, Brush fg, bool bold, double width)
        {
            TextBlock lb = Text(t, 10, fg, bold);
            lb.Width = width; lb.TextAlignment = TextAlignment.Center;
            Canvas.SetLeft(lb, centerX - width / 2); Canvas.SetTop(lb, ChartH + 3);
            return lb;
        }

        // divide = 1 for one day, or the number of days worked for an average over a week / month
        FrameworkElement HourChart(DayStats d, int divide)
        {
            int first = -1, last = -1;
            for (int h = 0; h < 24; h++)
                if (d.HourSit[h] + d.HourActive[h] > 0) { if (first < 0) first = h; last = h; }
            if (first < 0) { first = 9; last = 18; }
            first = Math.Min(first, 9); last = Math.Max(last, 18);
            int n = last - first + 1;

            Canvas c = Plot(60, new double[] { 30, 60 });
            double slot = (ChartW - AxisW) / n, barW = Math.Max(4, Math.Min(16, slot - 6));
            for (int i = 0; i < n; i++)
            {
                int h = first + i;
                double x = AxisW + slot * i, sit = d.HourSit[h] / 60000.0 / divide, act = d.HourActive[h] / 60000.0 / divide;
                Stack(c, x + (slot - barW) / 2, barW, sit / 60 * ChartH, act / 60 * ChartH);
                if (n <= 12 || h % 2 == 0) c.Children.Add(AxisLabel(h.ToString(), x + slot / 2, Muted, false, slot + 6));
                Rectangle hit = new Rectangle { Width = slot, Height = ChartH + 18, Fill = Hit };
                hit.ToolTip = string.Format("{0}:00–{1}:00\n久坐 {2} 分钟 · 活动 {3} 分钟", h, h + 1, Math.Round(sit), Math.Round(act));
                Canvas.SetLeft(hit, x); Canvas.SetTop(hit, 0);
                c.Children.Add(hit);
            }
            return c;
        }

        FrameworkElement DayChart(List<DateTime> days)
        {
            double peakMs = 0;
            foreach (DateTime dt in days)
            {
                DayStats s = Of(dt);
                if (s != null) peakMs = Math.Max(peakMs, s.SitMs + s.ActiveMs);
            }
            double max = Math.Max(4, Math.Ceiling(peakMs / 3600000.0 / 2) * 2);
            Canvas c = Plot(max, new double[] { max / 2, max });
            double slot = (ChartW - AxisW) / days.Count, barW = Math.Min(22, Math.Max(4, slot - 4));
            for (int i = 0; i < days.Count; i++)
            {
                DateTime dt = days[i];
                DayStats s = Of(dt) ?? new DayStats();
                double x = AxisW + slot * i;
                Stack(c, x + (slot - barW) / 2, barW, s.SitMs / 3600000.0 / max * ChartH, s.ActiveMs / 3600000.0 / max * ChartH);
                bool isToday = dt == DateTime.Today;
                if (mode == StatsMode.Week) c.Children.Add(AxisLabel(Week[(int)dt.DayOfWeek], x + slot / 2, isToday ? Ink : Muted, isToday, slot));
                else if (isToday || ((dt.Day == 1 || dt.Day % 5 == 0) && Math.Abs((dt-DateTime.Today).TotalDays)>1)) c.Children.Add(AxisLabel(dt.Day.ToString(), x + slot / 2, isToday ? Ink : Muted, isToday, 24));
                Rectangle hit = new Rectangle { Width = slot, Height = ChartH + 18, Fill = Hit };
                hit.ToolTip = dt.Month + "/" + dt.Day + " " + Week[(int)dt.DayOfWeek] + (s.HasData
                    ? "\n久坐 " + DayStats.Dur(s.SitMs) + " · 活动 " + DayStats.Dur(s.ActiveMs) + "\n站起来 " + s.Stands + " 次 · 最长连坐 " + DayStats.Dur(s.LongestMs)
                    : "\n没有记录");
                if (dt <= DateTime.Today)
                {
                    DateTime target = dt;
                    hit.Cursor = Cursors.Hand;
                    hit.MouseLeftButtonUp += delegate { mode = StatsMode.Day; day = target; Render(); };
                }
                Canvas.SetLeft(hit, x); Canvas.SetTop(hit, 0);
                c.Children.Add(hit);
            }
            return c;
        }
    }

    // ------------------------------------------------------------------ main controller
    public class Controller
    {
        public Config Config;
        public readonly string AssetsDir;
        Dictionary<string, string> state;
        readonly HashSet<string> fired = new HashSet<string>();
        readonly List<Reminder> extra = new List<Reminder>();
        WinForms.NotifyIcon tray;
        WinForms.ContextMenuStrip menu;
        DispatcherTimer timer;
        Overlay overlay;
        bool overlayPreview;
        Window settingsWindow;
        SpeechSynthesizer synth;
        bool napOn;
        static readonly TimeSpan Grace = TimeSpan.FromMinutes(3);

        public Controller()
        {
            AssetsDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets");
            Config = Store.LoadConfig();
            Config.CatBreed=CatDef.Resolve(Config.CatBreed);
            state = Store.LoadState();
            history = Store.LoadHistory();
        }

        public void Start()
        {
            menu = new WinForms.ContextMenuStrip();
            menu.Font = new Drawing.Font("Microsoft YaHei UI", 9.5f);
            menu.Renderer=new WinForms.ToolStripProfessionalRenderer(new TrayColors());
            menu.ForeColor=Drawing.Color.FromArgb(62,52,44);
            menu.Padding=new WinForms.Padding(4,6,4,6);
            menu.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e) { BuildMenu(); e.Cancel = false; };

            tray = new WinForms.NotifyIcon();
            string ico = System.IO.Path.Combine(AssetsDir, "app.ico");
            tray.Icon = File.Exists(ico) ? new Drawing.Icon(ico) : Drawing.SystemIcons.Application;
            tray.Text = "BoneUp";
            tray.ContextMenuStrip = menu;
            tray.MouseUp += delegate(object s, WinForms.MouseEventArgs e)
            {
                if (e.Button != WinForms.MouseButtons.Left) return;
                try
                {
                    System.Reflection.MethodInfo mi = typeof(WinForms.NotifyIcon).GetMethod("ShowContextMenu",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (mi != null) mi.Invoke(tray, null);
                }
                catch (Exception) { }
            };
            tray.Visible = true;

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(10);
            timer.Tick += delegate { Tick(); };
            timer.Start();
            SystemEvents.PowerModeChanged += delegate(object s, PowerModeChangedEventArgs e)
            {
                if (e.Mode == PowerModes.Resume) Application.Current.Dispatcher.BeginInvoke(new Action(Tick));
            };

            if (!state.ContainsKey("firstRun"))
            {
                state["firstRun"] = "done";
                Store.SaveState(state);
                LoginItem.SetEnabled(true);
                tray.ShowBalloonTip(6000, "BoneUp 已启动", "右键猫咪或托盘图标，查看活动总结或调整作息。", WinForms.ToolTipIcon.Info);
            }
            if (TaskActive && TaskNext < DateTime.Now.AddMinutes(-TaskInterval * 2)) EndTaskState();
            if (Config.CatEnabled) ShowCat();
            Tick();
        }

        // ---------- floating cat

        CatWindow cat;
        string catBlockSeen = "__init__";
        string catSceneSeen;
        bool catAway;
        double catHourMs;

        void ShowCat()
        {
            if (cat != null) return;
            cat = new CatWindow(this);
            CatSim sim = cat.Sim;
            sim.Gender = CatDef.Resolve(Config.CatBreed);
            sim.Focus = Config.CatFocus;
            sim.Stood = delegate { RecordStats(DateTime.Now); standGap.Clear(); };
            sim.BreakEnding = delegate(double elapsed) {RecordStats(DateTime.Now);Store.SaveHistory(history);};
            sim.Active = false;
            sim.HourMs = Math.Max(1, Config.IntervalMinutes) * 60000.0;
            double d;
            if (state.ContainsKey("cat.level") && double.TryParse(state["cat.level"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) sim.Level = Math.Max(0, Math.Min(1, d));
            if (state.ContainsKey("cat.skelSince") && double.TryParse(state["cat.skelSince"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) sim.SkelSince = d; else sim.SkelSince = CatSim.Now();
            if (state.ContainsKey("cat.restUntil") && double.TryParse(state["cat.restUntil"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) sim.RestUntil = d;
            sim.Scarred = state.ContainsKey("cat.scarred") && state["cat.scarred"] == "1";
            int ti;
            if (state.ContainsKey("cat.tier") && int.TryParse(state["cat.tier"], out ti)) sim.Tier = ti;
            if (state.ContainsKey("cat.sitStart") && double.TryParse(state["cat.sitStart"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) sim.SitStart = d;
            if (state.ContainsKey("cat.sitWhy")) sim.SitWhy = state["cat.sitWhy"];
            if (state.ContainsKey("cat.statsDay") && state["cat.statsDay"] == sim.StatsDay)
            {
                if (state.ContainsKey("cat.longest") && double.TryParse(state["cat.longest"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) sim.Longest = d;
                if (state.ContainsKey("cat.stands") && int.TryParse(state["cat.stands"], out ti)) sim.Stands = ti;
                if (state.ContainsKey("cat.lastStand") && double.TryParse(state["cat.lastStand"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) sim.LastStand = d;
            }

            Rect wa = SystemParameters.WorkArea;
            double x, y;
            if (state.ContainsKey("cat.x") && state.ContainsKey("cat.y") &&
                double.TryParse(state["cat.x"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x) &&
                double.TryParse(state["cat.y"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y) &&
                x > SystemParameters.VirtualScreenLeft - 100 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50 &&
                y > SystemParameters.VirtualScreenTop - 100 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50)
            { cat.Left = x; cat.Top = y; }
            else
            {
                cat.WindowStartupLocation = WindowStartupLocation.Manual;
                cat.Left = wa.Right - 330; cat.Top = wa.Bottom - 380;
            }
            catSceneSeen = CatScene(DateTime.Now);
            sim.InitScene(catSceneSeen);
            cat.Show();
            cat.Start(Config.CatScale);
            catBlockSeen = "__init__"; catHourMs = 0;
        }

        void HideCat()
        {
            if (cat == null) return;
            if(cat.Sim.Resting)cat.Sim.EndBreak(false);
            SaveCatState(cat.Sim);
            Store.SaveHistory(history);
            cat.Close(); cat = null;
        }

        // ---------- daily stats

        readonly Dictionary<string, DayStats> history;
        readonly StandGap standGap = new StandGap();
        double statAt, statSavedAt;
        Window statsWindow;
        const double StatMaxGap = 60000; // a longer gap between ticks means the PC was asleep: count it as nothing

        // Called every tick (10 s) after the cat has been updated.
        void RecordStats(DateTime now)
        {
            CatSim sim = cat.Sim;
            sim.RollDay();
            double ms = CatSim.Now(), delta = ms - statAt;
            statAt = ms;
            string key = HM.DayKey(now);
            DayStats d;
            if (!history.TryGetValue(key, out d))
            {
                if (!sim.Active) return;
                d = new DayStats(); history[key] = d;
            }
            if (sim.Active && !sim.Previewing && delta > 0 && delta < StatMaxGap)
            {
                DateTime cursor=now.AddMilliseconds(-delta);
                while(cursor<now) {
                    DateTime edge=cursor.Date.AddHours(cursor.Hour+1);if(edge>now)edge=now;
                    string day=HM.DayKey(cursor);DayStats bucket;
                    if(!history.TryGetValue(day,out bucket)){bucket=new DayStats();history[day]=bucket;}
                    long dl=(long)(edge-cursor).TotalMilliseconds;
                    if(sim.Away || sim.Resting){bucket.ActiveMs+=dl;bucket.HourActive[cursor.Hour]+=dl;}
                    else {bucket.SitMs+=dl;bucket.HourSit[cursor.Hour]+=dl;if(sim.Level>=1)bucket.BoneMs+=dl;}
                    if(CatScene(cursor)=="overtime")bucket.OvertimeMs+=dl;
                    cursor=edge;
                }
            }
            d.Stands = sim.Stands;
            d.LongestMs = Math.Max(d.LongestMs, (long)Math.Max(sim.Longest, sim.SitMs(ms)));
            if (ms - statSavedAt > 60000) { statSavedAt = ms; Store.SaveHistory(history); }
        }

        // The cat only notices "away" after AwayMinutes of no input, but that stretch was already activity, not sitting.
        void MoveIdleToActive(DateTime now, double idleMs)
        {
            DayStats d;
            if (!cat.Sim.Active || !history.TryGetValue(HM.DayKey(now), out d)) return;
            long left = (long)Math.Min(idleMs, Math.Max(3, Config.AwayMinutes) * 60000.0 + 20000);
            for (int h = now.Hour; h >= 0 && left > 0; h--)
            {
                long m = Math.Min(left, d.HourSit[h]);
                d.HourSit[h] -= m; d.HourActive[h] += m;
                d.SitMs -= m; d.ActiveMs += m;
                left -= m;
            }
        }

        public void OpenStats()
        {
            if (statsWindow != null) { statsWindow.Activate(); return; }
            statsWindow = StatsWindow.Open(AssetsDir, history, Config.IntervalMinutes, Config.AwayMinutes, Config.CatEnabled,coat:Config.CatBreed);
            statsWindow.Closed += delegate { statsWindow = null; };
        }

        public void SaveCatState(CatSim sim)
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            state["cat.level"] = sim.Level.ToString("R", ci);
            state["cat.skelSince"] = sim.SkelSince.ToString("R", ci);
            state["cat.restUntil"] = sim.RestUntil.ToString("R", ci);
            state["cat.scarred"] = sim.Scarred ? "1" : "0";
            state["cat.tier"] = sim.Tier.ToString();
            state["cat.sitStart"] = sim.SitStart.ToString("R", ci);
            state["cat.longest"] = sim.Longest.ToString("R", ci);
            state["cat.stands"] = sim.Stands.ToString();
            state["cat.lastStand"] = sim.LastStand.ToString("R", ci);
            state["cat.statsDay"] = sim.StatsDay;
            state["cat.sitWhy"] = sim.SitWhy;
            Store.SaveState(state);
        }

        public void SaveCatPosition(double x, double y)
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            state["cat.x"] = x.ToString("R", ci); state["cat.y"] = y.ToString("R", ci);
            Store.SaveState(state);
        }

        public void CatFocusChanged(bool on) { Config.CatFocus = on; Store.SaveConfig(Config); }
        public void SetVolume(double v) { Config.Volume = Math.Max(0, Math.Min(1, v)); if (Config.Volume > 0) Config.SoundEnabled = true; Store.SaveConfig(Config); }
        public void SetInterval(int minutes)
        {
            Config.IntervalMinutes = Math.Max(1, Math.Min(60, minutes));
            Store.SaveConfig(Config);
            catBlockSeen = "__init__"; catHourMs = 0;
            MarkPastFired();
            Tick();
        }

        public void CatReachedGrave()
        {
            // nobody has been around for hours: a forgotten task mode ends itself
            if (TaskActive) { EndTaskState(); Tick(); }
        }

        // the current stretch of desk time the cat counts (id + hour length); null id = off duty
        string CatBlock(DateTime now, out double hourMs, out DateTime start)
        {
            hourMs = Math.Max(1, Config.IntervalMinutes) * 60000.0; start = now;
            if (TaskActive) { hourMs = TaskInterval * 60000.0; start = TaskStart; return "task-" + TaskStart.Ticks; }
            if (!Config.ScheduleEnabled || !IsActive(now)) return null;
            int m = HM.MinutesOf(now), step = Math.Max(1, Config.IntervalMinutes);
            string day = HM.DayKey(now);
            int first = HM.Parse(Config.MorningFirst), lunch = HM.Parse(Config.Lunch), wake = HM.Parse(Config.Wake), off = HM.Parse(Config.OffWork);
            if (first >= 0 && lunch >= 0 && m >= first && m < lunch) { start = now.Date.AddMinutes(first); return day + "-am-" + Config.MorningFirst; }
            if (wake >= 0 && off >= 0)
            {
                int end = Math.Max(off, Overtime(now));
                if (m >= wake && m < end) { start = now.Date.AddMinutes(wake); return day + "-pm-" + Config.Wake; }
            }
            return null;
        }

        // what the cat is doing right now: work | lunch | nap | gone (walked home) | overtime
        string CatScene(DateTime now)
        {
            if (TaskActive) return "work";
            if (!Config.ScheduleEnabled || !IsActive(now)) return "gone";
            int m = HM.MinutesOf(now);
            int first = HM.Parse(Config.MorningFirst), lunch = HM.Parse(Config.Lunch), sleep = HM.Parse(Config.Sleep), wake = HM.Parse(Config.Wake), off = HM.Parse(Config.OffWork);
            if (first >= 0 && lunch >= 0 && m >= first && m < lunch) return "work";
            if (lunch >= 0 && sleep >= 0 && m >= lunch && m < sleep) return "lunch";
            if (sleep >= 0 && wake >= 0 && m >= sleep && m < wake) return "nap";
            if (wake >= 0 && off >= 0)
            {
                int end = Math.Max(off, Overtime(now));
                if (m >= wake && m < end) return m >= off ? "overtime" : "work";
            }
            return "gone";
        }

        void UpdateCat(DateTime now)
        {
            if (!Config.CatEnabled || cat == null) return;
            double hourMs; DateTime blockStart;
            string block = CatBlock(now, out hourMs, out blockStart);
            if (block != null && hourMs != catHourMs) { catHourMs = hourMs; cat.Sim.SetHour(hourMs); }
            if (block != catBlockSeen)
            {
                if (block != null)
                {
                    bool fresh = !state.ContainsKey("cat.block") || state["cat.block"] != block;
                    state["cat.block"] = block; Store.SaveState(state);
                    cat.Sim.SetActive(true, fresh, (blockStart.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds);
                }
                else cat.Sim.SetActive(false, false);
                catBlockSeen = block;
            }
            // walk between the desk, the bed and home as the day goes on
            string scene = CatScene(now);
            if (scene != catSceneSeen) { cat.Sim.SetScene(scene, catSceneSeen != null); catSceneSeen = scene; }
            cat.Sim.LifeHour=now.Hour;
            double idle = Native.IdleSeconds();
            bool away = !cat.Sim.Resting && idle >= Math.Max(3, Config.AwayMinutes) * 60;
            if (away != catAway)
            {
                catAway = away; cat.Sim.SetAway(away, idle * 1000);
                if (away) MoveIdleToActive(now, idle * 1000);
            }
            if (away || cat.Sim.Resting) standGap.Clear();
            else
            {
                double gap = standGap.Update(CatSim.Now() - idle * 1000);
                if (gap > 0) MoveIdleToActive(now, gap);
            }
            RecordStats(now);
        }

        // ---------- task mode state

        bool TaskActive { get { return state.ContainsKey("task.active") && state["task.active"] == "1"; } }

        DateTime TaskStart { get { return Ticks("task.start"); } }

        DateTime TaskNext
        {
            get { return Ticks("task.next"); }
            set { state["task.next"] = value.Ticks.ToString(); Store.SaveState(state); }
        }

        int TaskInterval
        {
            get { int v; return state.ContainsKey("task.interval") && int.TryParse(state["task.interval"], out v) && v > 0 ? v : 60; }
        }

        int TaskIgnored
        {
            get { int v; return state.ContainsKey("task.ignored") && int.TryParse(state["task.ignored"], out v) ? v : 0; }
            set { state["task.ignored"] = value.ToString(); Store.SaveState(state); }
        }

        DateTime Ticks(string key)
        {
            long t;
            if (state.ContainsKey(key) && long.TryParse(state[key], out t)) return new DateTime(t);
            return DateTime.MinValue;
        }

        public void StartTask(int interval)
        {
            Config.TaskInterval = interval;
            Store.SaveConfig(Config);
            extra.Clear();
            DateTime now = DateTime.Now;
            state["task.active"] = "1";
            state["task.start"] = now.Ticks.ToString();
            state["task.interval"] = interval.ToString();
            state["task.ignored"] = "0";
            TaskNext = now.AddMinutes(interval);
            tray.ShowBalloonTip(4000, "任务模式已开始", "每 " + interval + " 分钟提醒你站起来活动一次。", WinForms.ToolTipIcon.Info);
            Tick();
        }

        void EndTaskState()
        {
            state["task.active"] = "0";
            state["task.ignored"] = "0";
            Store.SaveState(state);
            MarkPastFired();
        }

        public void EndTask()
        {
            if (!overlayPreview) EndTaskState();
            DismissOverlay();
            Tick();
        }

        // ---------- schedule

        bool IsActive(DateTime day)
        {
            string v;
            if (state.TryGetValue("ov." + HM.DayKey(day), out v))
            {
                if (v == "on") return true;
                if (v == "off") return false;
            }
            return Config.Workdays != null && Config.Workdays.Contains((int)day.DayOfWeek);
        }

        int Overtime(DateTime day)
        {
            string v;
            int m;
            if (state.TryGetValue("ot." + HM.DayKey(day), out v) && int.TryParse(v, out m)) return m;
            return -1;
        }

        void SetOvertimeValue(int minutes)
        {
            string k = "ot." + HM.DayKey(DateTime.Now);
            if (minutes > 0) state[k] = minutes.ToString(); else state.Remove(k);
            Store.SaveState(state);
        }

        List<Reminder> Today(DateTime now)
        {
            List<Reminder> list;
            if (TaskActive)
            {
                DateTime n = TaskNext;
                list = new List<Reminder>();
                list.Add(new Reminder { Minute = HM.MinutesOf(n), Kind = Kind.Task, Date = n, Key = "task-" + n.Ticks });
            }
            else if (Config.ScheduleEnabled && IsActive(now)) list = Schedule.Build(Config, now, Overtime(now));
            else list = new List<Reminder>();
            list.AddRange(extra.Where(r => r.Date.Date == now.Date));
            return list.OrderBy(r => r.Date).ToList();
        }

        void Tick()
        {
            DateTime now = DateTime.Now;
            List<Reminder> list = Today(now);
            Reminder due = null;
            foreach (Reminder r in list)
            {
                if (r.Date <= now && !fired.Contains(r.Key))
                {
                    fired.Add(r.Key);
                    if (now - r.Date <= Grace) due = r;
                }
            }
            extra.RemoveAll(r => r.Date < now.AddHours(-1));
            if (due != null) NotifyCat(due);
            UpdateNap(now);
            UpdateTray(now, list);
            UpdateCat(now);
        }

        void MarkPastFired()
        {
            DateTime limit = DateTime.Now.AddSeconds(30);
            foreach (Reminder r in Today(DateTime.Now)) if (r.Date <= limit) fired.Add(r.Key);
        }

        void UpdateTray(DateTime now, List<Reminder> list)
        {
            Reminder next = list.FirstOrDefault(r => r.Date > now);
            string text;
            if (next != null && TaskActive) text = "BoneUp · 任务模式 · 下一次 " + HM.Format(next.Minute);
            else if (next != null) text = "BoneUp · 下一次 " + HM.Format(next.Minute) + " " + Kinds.Label(next.Kind);
            else if (!Config.ScheduleEnabled) text = "BoneUp · 设置 → 更多 → 任务模式";
            else text = IsActive(now) ? "BoneUp · 今天的提醒都结束了" : "BoneUp · 今天不提醒";
            if (text.Length > 63) text = text.Substring(0, 63);
            tray.Text = text;
        }

        // keeps the PC from idle-sleeping during the nap so the wake alarm can ring (the screen may still turn off)
        void UpdateNap(DateTime now)
        {
            int s = HM.Parse(Config.Sleep), w = HM.Parse(Config.Wake), m = HM.MinutesOf(now);
            bool on = Config.ScheduleEnabled && !TaskActive && IsActive(now) && s >= 0 && w > s && m >= s - 5 && m < w + 3;
            if (on == napOn) return;
            napOn = on;
            Native.SetThreadExecutionState(on ? (Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED) : Native.ES_CONTINUOUS);
        }

        // ---------- overlay

        // Schedule moments (lunch, nap, wake-up, end of day) become a speech bubble + sound from the cat.
        // Hourly stand-ups and task-mode reminders are the cat's own bone clock.
        void NotifyCat(Reminder r)
        {
            if (r.Kind == Kind.Task && TaskActive) TaskNext = DateTime.Now.AddMinutes(TaskInterval);
            if (r.Kind == Kind.Wake) Native.WakeDisplay();
            if (r.Kind == Kind.Stand && cat != null) { cat.Sim.StandPing(); return; } // a groan if bones, a nudge if you've sat long enough
            if (r.Kind == Kind.Task || cat == null) return;
            string next = "";
            if (r.Kind == Kind.Sleep) next = Config.Wake;
            int w = HM.Parse(Config.Wake);
            if (r.Kind == Kind.Wake && w >= 0) next = HM.Format(w + Math.Max(1, Config.IntervalMinutes));
            int ot = Overtime(DateTime.Now);
            bool stayingLate = r.Kind == Kind.OffWork && ot > r.Minute;
            if (stayingLate) next = HM.Format(ot);
            string kind = r.Kind == Kind.Lunch ? "lunch" : r.Kind == Kind.Sleep ? "sleep" : r.Kind == Kind.Wake ? "wake" : stayingLate ? "offWorkOt" : r.Kind == Kind.OffWork ? "offWork" : "overtimeEnd";
            cat.Sim.Notify(kind, HM.Format(r.Minute), next);
            if (kind == "offWork" || kind == "overtimeEnd")
            {
                DayStats d;
                if (history.TryGetValue(HM.DayKey(DateTime.Now), out d) && d.HasData)
                    cat.Sim.SayLater(16000, "今日总结 · 点猫下面的图表看详情", "久坐 " + DayStats.Dur(d.SitMs) + " · 站起来 " + d.Stands + " 次", 12000);
            }
        }

        void Present(Reminder r, bool preview = false)
        {
            if (overlay != null) { overlay.Close(); overlay = null; }
            StopSpeaking();
            overlayPreview = preview;
            DateTime now = DateTime.Now;
            DateTime after = (now > r.Date ? now : r.Date).AddSeconds(30);
            Reminder next = Today(now).FirstOrDefault(x => x.Date > after);
            string nextText = next != null ? HM.Format(next.Minute) : "";
            string elapsed = "";
            if (r.Kind == Kind.Task)
            {
                int interval = TaskActive ? TaskInterval : Config.TaskInterval;
                nextText = HM.Format(HM.MinutesOf(now) + interval);
                int mins = TaskActive && !preview ? (int)(now - TaskStart).TotalMinutes : interval;
                elapsed = Kinds.Duration(mins);
            }
            int ot = Overtime(now);
            if (r.Kind == Kind.Wake) Native.WakeDisplay();
            overlay = new Overlay(this, r.Kind, HM.Format(r.Minute), nextText, ot > 0 ? HM.Format(ot) : "", elapsed);
            overlay.Show();
        }

        // "continue" / Esc on a task popup restarts the countdown; two task popups in a row that
        // close by themselves mean nobody is at the desk, so task mode ends.
        public void CloseOverlay()
        {
            FinishTaskPopup(false);
            DismissOverlay();
        }

        public void OverlayTimedOut()
        {
            FinishTaskPopup(true);
            DismissOverlay();
            Tick();
        }

        void FinishTaskPopup(bool timedOut)
        {
            if (overlay == null || overlay.Kind != Kind.Task || overlayPreview || !TaskActive) return;
            if (timedOut)
            {
                int ignored = TaskIgnored + 1;
                if (ignored >= 2)
                {
                    EndTaskState();
                    tray.ShowBalloonTip(5000, "任务模式已自动结束", "连续两次提醒都没人回应，看起来你已经离开了。", WinForms.ToolTipIcon.Info);
                    return;
                }
                TaskIgnored = ignored;
            }
            else TaskIgnored = 0;
            TaskNext = DateTime.Now.AddMinutes(TaskInterval);
        }

        void DismissOverlay()
        {
            if (overlay != null) { overlay.Close(); overlay = null; }
            StopSpeaking();
        }

        public void Snooze(Kind kind)
        {
            DateTime d = DateTime.Now.AddMinutes(Math.Max(1, Config.SnoozeMinutes));
            if (kind == Kind.Task && TaskActive && !overlayPreview)
            {
                TaskIgnored = 0;
                TaskNext = d;
            }
            else extra.Add(new Reminder { Minute = HM.MinutesOf(d), Kind = kind, Date = d, Key = "snooze-" + d.Ticks });
            DismissOverlay();
            Tick();
        }

        public void SetOvertime(int until)
        {
            SetOvertimeValue(until);
            CloseOverlay();
            MarkPastFired();
            Tick();
        }

        public void ExtendOvertime(int minutes)
        {
            DateTime now = DateTime.Now;
            int cur = Overtime(now);
            int baseM = Math.Max(cur > 0 ? cur : Math.Max(0, HM.Parse(Config.OffWork)), HM.MinutesOf(now));
            SetOvertimeValue(Math.Min(baseM + minutes, 23 * 60 + 59));
            CloseOverlay();
            MarkPastFired();
            Tick();
        }

        public void CancelOvertime()
        {
            SetOvertimeValue(-1);
            CloseOverlay();
            Tick();
        }

        public void SleepDisplay()
        {
            CloseOverlay();
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromSeconds(1);
            t.Tick += delegate { t.Stop(); Native.SleepDisplay(); };
            t.Start();
        }

        public void Speak(string text)
        {
            if (!Config.VoiceEnabled || string.IsNullOrEmpty(text)) return;
            try
            {
                if (synth == null)
                {
                    synth = new SpeechSynthesizer();
                    InstalledVoice zh = synth.GetInstalledVoices()
                        .FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
                    if (zh == null) { synth.Dispose(); synth = null; Config.VoiceEnabled = false; return; }
                    synth.SelectVoice(zh.VoiceInfo.Name);
                }
                synth.Volume = (int)Math.Round(Math.Max(0, Math.Min(1, Config.Volume)) * 100);
                synth.SpeakAsync(text);
            }
            catch (Exception) { }
        }

        void StopSpeaking()
        {
            try { if (synth != null) synth.SpeakAsyncCancelAll(); } catch (Exception) { }
        }

        // ---------- tray menu

        sealed class TrayColors : WinForms.ProfessionalColorTable {
            static readonly Drawing.Color Paper=Drawing.Color.FromArgb(255,252,246),Edge=Drawing.Color.FromArgb(228,217,202),Tint=Drawing.Color.FromArgb(249,228,214);
            public override Drawing.Color ToolStripDropDownBackground {get{return Paper;}}
            public override Drawing.Color ImageMarginGradientBegin {get{return Paper;}}
            public override Drawing.Color ImageMarginGradientMiddle {get{return Paper;}}
            public override Drawing.Color ImageMarginGradientEnd {get{return Paper;}}
            public override Drawing.Color MenuBorder {get{return Edge;}}
            public override Drawing.Color SeparatorDark {get{return Edge;}}
            public override Drawing.Color SeparatorLight {get{return Paper;}}
            public override Drawing.Color MenuItemSelected {get{return Tint;}}
            public override Drawing.Color MenuItemBorder {get{return Tint;}}
            public override Drawing.Color CheckBackground {get{return Tint;}}
            public override Drawing.Color CheckSelectedBackground {get{return Tint;}}
        }

        WinForms.ToolStripMenuItem Item(string text, Action onClick)
        {
            WinForms.ToolStripMenuItem it = new WinForms.ToolStripMenuItem(text){Padding=new WinForms.Padding(3,6,11,6)};
            if (onClick != null) it.Click += delegate { onClick(); };
            else it.Enabled = false;
            return it;
        }

        public static readonly string[][] CatSkins = {
            new[] {"scar","刀疤猫"}, new[] {"dango","橘子团子"}, new[] {"curly","卷毛哥"}
        };

        public bool TaskRunning {get{return TaskActive;}}
        public bool RemindingToday {get{return IsActive(DateTime.Now);}}
        public int TodayOvertime {get{return Overtime(DateTime.Now);}}
        public string TodayStatus {get {
            DateTime now=DateTime.Now;Reminder next=Today(now).FirstOrDefault(r=>r.Date>now);
            if(TaskActive)return "任务模式 · 每 "+TaskInterval+" 分钟提醒";
            if(!Config.ScheduleEnabled)return "固定作息已关闭，可开始任务模式";
            if(!IsActive(now))return "今天不提醒";
            string text=next!=null?"下一次 "+HM.Format(next.Minute)+"  "+Kinds.Label(next.Kind):"今天的提醒已结束";
            if(Overtime(now)>0)text+=" · 加班到 "+HM.Format(Overtime(now));return text;
        }}
        public string TodayPlan {get {var list=Today(DateTime.Now);return list.Count==0?"今天没有安排":string.Join("\n",list.Select(r=>(r.Date<=DateTime.Now?"✓  ":"○  ")+HM.Format(r.Minute)+"  "+Kinds.Label(r.Kind)).ToArray());}}
        public void ToggleToday() {
            state["ov."+HM.DayKey(DateTime.Now)]=IsActive(DateTime.Now)?"off":"on";
            Store.SaveState(state);MarkPastFired();Tick();
        }
        public bool PreviewCat(string kind) {
            if(cat==null)return false;
            if(kind=="tired")cat.Sim.Preview(.999,0);
            else if(kind=="doze")cat.Sim.Preview(1,2.05);
            else if(kind=="asleep")cat.Sim.Preview(1,4.05);
            else cat.Sim.Demo(kind);
            return true;
        }
        public void ToggleFocus() {
            Config.CatFocus=!Config.CatFocus;Store.SaveConfig(Config);if(cat!=null)cat.SetFocus(Config.CatFocus);
        }
        public void ToggleCatVisible() {
            Config.CatEnabled=!Config.CatEnabled;Store.SaveConfig(Config);
            if(Config.CatEnabled){ShowCat();Tick();}else HideCat();
        }
        void ToggleReminderQuick() {if(TaskActive)EndTask();else ToggleToday();}
        void BuildMenu() {
            menu.Items.Clear();
            menu.Items.Add(Item(TodayStatus,null));
            menu.Items.Add(new WinForms.ToolStripSeparator());
            var rest=Item("重置久坐计时",delegate {if(cat!=null)cat.Sim.StandUp();});
            rest.Enabled=cat!=null&&cat.Sim.Active;menu.Items.Add(rest);
            menu.Items.Add(Item("活动总结…",OpenStats));
            menu.Items.Add(Item("设置…",OpenSettings));
            menu.Items.Add(new WinForms.ToolStripSeparator());
            var focus=Item("专注模式",ToggleFocus);focus.Checked=Config.CatFocus;menu.Items.Add(focus);
            menu.Items.Add(Item(TaskActive?"结束任务模式":RemindingToday?"今天不提醒":"今天照常提醒",ToggleReminderQuick));
            var visible=Item("显示猫咪",ToggleCatVisible);visible.Checked=Config.CatEnabled;menu.Items.Add(visible);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(Item("退出 BoneUp",Quit));
        }
        const string PetMenuXaml=@"
<ContextMenu xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='#FAF9F5' Foreground='#3D3932' BorderBrush='#DDD5C8' BorderThickness='1' FontFamily='Microsoft YaHei UI' FontSize='13' MinWidth='244' HasDropShadow='True'>
 <ContextMenu.Template><ControlTemplate TargetType='ContextMenu'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='15' Padding='8'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></ControlTemplate></ContextMenu.Template>
 <ContextMenu.Resources>
  <Style TargetType='MenuItem'><Setter Property='Padding' Value='12,10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'><Border x:Name='row' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='22'/><ColumnDefinition/></Grid.ColumnDefinitions><TextBlock x:Name='check' Text='✓' Foreground='#B56A4E' Visibility='Hidden' VerticalAlignment='Center'/><ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#F6E4D9'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='check' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='#9B9082'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style TargetType='Separator'><Setter Property='Margin' Value='10,5'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Background='#E5DFD4'/></ControlTemplate></Setter.Value></Setter></Style>
 </ContextMenu.Resources>
</ContextMenu>";
        ContextMenu petContextMenu;
        public bool PetMenuOpen {get{return petContextMenu!=null&&petContextMenu.IsOpen;}}
        static MenuItem PetItem(string label,Action action,bool enabled=true) {
            var item=new MenuItem {Header=label,IsEnabled=enabled&&action!=null};
            if(action!=null)item.Click+=delegate {action();};return item;
        }
        public ContextMenu CreatePetMenu() {
            var popup=(ContextMenu)XamlReader.Parse(PetMenuXaml);
            var status=PetItem(TodayStatus,null);status.FontSize=12;
            var identity=new StackPanel{Orientation=Orientation.Horizontal};
            identity.Children.Add(FluidPetView.Portrait(CatDef.Resolve(Config.CatBreed)));
            identity.Children.Add(new TextBlock{Text=TodayStatus,MaxWidth=218,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,Foreground=new SolidColorBrush(Color.FromRgb(97,73,56))});
            status.Header=identity;status.Padding=new Thickness(0,6,12,8);popup.Items.Add(status);popup.Items.Add(new Separator());
            popup.Items.Add(PetItem("重置久坐计时",delegate {if(cat!=null)cat.Sim.StandUp();},cat!=null&&cat.Sim.Active));
            popup.Items.Add(PetItem("活动总结…",OpenStats));popup.Items.Add(PetItem("设置…",OpenSettings));popup.Items.Add(new Separator());
            var focus=PetItem("专注模式",ToggleFocus);focus.IsCheckable=true;focus.IsChecked=Config.CatFocus;popup.Items.Add(focus);
            popup.Items.Add(PetItem(TaskActive?"结束任务模式":RemindingToday?"今天不提醒":"今天照常提醒",ToggleReminderQuick));
            var visible=PetItem("显示猫咪",ToggleCatVisible);visible.IsCheckable=true;visible.IsChecked=Config.CatEnabled;popup.Items.Add(visible);
            popup.Items.Add(new Separator());popup.Items.Add(PetItem("退出 BoneUp",Quit));return popup;
        }
        public void OpenPetMenu(FrameworkElement target) {
            if(petContextMenu!=null)petContextMenu.IsOpen=false;
            petContextMenu=CreatePetMenu();var currentMenu=petContextMenu;currentMenu.Closed+=delegate {currentMenu.PlacementTarget=null;};petContextMenu.PlacementTarget=target;
            petContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;petContextMenu.IsOpen=true;
        }

        public void OpenSettings()
        {
            if (settingsWindow != null) {if(settingsWindow.WindowState==WindowState.Minimized)settingsWindow.WindowState=WindowState.Normal;settingsWindow.Activate();return;}
            settingsWindow = SettingsWindow.Open(this);
            settingsWindow.Closed += delegate { settingsWindow = null; };
        }

        public void ApplyConfig(Config c)
        {
            Config previous=Config;Config = c;
            if(!c.CatEnabled)HideCat();
            else if(cat==null)ShowCat();
            else {
                cat.SetFocus(c.CatFocus);
                if(previous.CatScale!=c.CatScale)cat.SetScale(c.CatScale);
                if(previous.InputSync!=c.InputSync)cat.SetInputSync(c.InputSync);
                if(previous.ShowKeyNames!=c.ShowKeyNames)cat.Sim.FloatingKeys.Clear();
                cat.ChangeBreed(CatDef.Resolve(c.CatBreed));
            }
            catBlockSeen = "__init__"; catHourMs = 0;
            Store.SaveConfig(c);
            MarkPastFired();
            Tick();
        }

        void Quit()
        {
            HideCat();
            CloseOverlay();
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
            tray.Visible = false;
            tray.Dispose();
            Application.Current.Shutdown();
        }
    }

    // ------------------------------------------------------------------ entry
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "BoneUp.SingleInstance", out created))
            {
                if (!created) return;
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Controller c = new Controller();
                app.Startup += delegate { c.Start(); };
                app.Run();
            }
        }
    }
}
