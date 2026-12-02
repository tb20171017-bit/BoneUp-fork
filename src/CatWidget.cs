// BoneUp for Windows — floating pixel office-cat widget (port of Resources/web/cat.html, C# 5).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace BoneUp
{
    // ------------------------------------------------------------------ tiny RGBA layer with src-over blending
    public struct Col
    {
        public double R, G, B, A;
        public Col(double r, double g, double b, double a) { R = r; G = g; B = b; A = a; }
    }

    public class Layer
    {
        public const int W = 56, H = 50;
        public readonly double[] Px = new double[W * H * 4]; // r,g,b,a (0..255, a 0..1)
        public double Alpha = 1;   // like canvas globalAlpha
        public int OX, OY;         // like canvas translate
        public bool Atop;          // like 'source-atop'

        static readonly Dictionary<string, Col> cache = new Dictionary<string, Col>();

        public static Col C(string s)
        {
            Col c;
            if (cache.TryGetValue(s, out c)) return c;
            if (s.StartsWith("#"))
            {
                string h = s.Substring(1);
                c = new Col(Convert.ToInt32(h.Substring(0, 2), 16), Convert.ToInt32(h.Substring(2, 2), 16), Convert.ToInt32(h.Substring(4, 2), 16), 1);
            }
            else
            {
                string inner = s.Substring(s.IndexOf('(') + 1).TrimEnd(')');
                string[] p = inner.Split(',');
                c = new Col(double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture),
                            double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture),
                            double.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture),
                            p.Length > 3 ? double.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture) : 1);
            }
            cache[s] = c;
            return c;
        }

        public void Clear() { Array.Clear(Px, 0, Px.Length); }

        public void Blend(int x, int y, Col c, double extraAlpha)
        {
            x += OX; y += OY;
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            int i = (y * W + x) * 4;
            double a = c.A * Alpha * extraAlpha;
            if (a <= 0) return;
            double da = Px[i + 3];
            if (Atop) { if (da <= 0) return; Px[i] = Px[i] * (1 - a) + c.R * a; Px[i + 1] = Px[i + 1] * (1 - a) + c.G * a; Px[i + 2] = Px[i + 2] * (1 - a) + c.B * a; return; }
            double oa = a + da * (1 - a);
            if (oa <= 0) return;
            Px[i] = (c.R * a + Px[i] * da * (1 - a)) / oa;
            Px[i + 1] = (c.G * a + Px[i + 1] * da * (1 - a)) / oa;
            Px[i + 2] = (c.B * a + Px[i + 2] * da * (1 - a)) / oa;
            Px[i + 3] = oa;
        }

        public void R(double x, double y, double w, double h, string c)
        {
            Col col = C(c);
            int x0 = (int)x, y0 = (int)y;
            for (int yy = y0; yy < y0 + (int)h; yy++) for (int xx = x0; xx < x0 + (int)w; xx++) Blend(xx, yy, col, 1);
        }

        public void P(double x, double y, string c) { Blend((int)x, (int)y, C(c), 1); }

        public void L(double fx0, double fy0, double fx1, double fy1, string c, int w)
        {
            int x0 = (int)Math.Round(fx0, MidpointRounding.AwayFromZero), y0 = (int)Math.Round(fy0, MidpointRounding.AwayFromZero);
            int x1 = (int)Math.Round(fx1, MidpointRounding.AwayFromZero), y1 = (int)Math.Round(fy1, MidpointRounding.AwayFromZero);
            Col col = C(c);
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, e = dx + dy;
            for (int guard = 0; guard < 500; guard++)
            {
                for (int yy = 0; yy < w; yy++) for (int xx = 0; xx < w; xx++) Blend(x0 + xx, y0 + yy, col, 1);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * e;
                if (e2 >= dy) { e += dy; x0 += sx; }
                if (e2 <= dx) { e += dx; y0 += sy; }
            }
        }
        public void L(double x0, double y0, double x1, double y1, string c) { L(x0, y0, x1, y1, c, 1); }

        public void Draw(Layer src)
        {
            int ox = OX, oy = OY; OX = 0; OY = 0;
            for (int i = 0; i < W * H; i++)
            {
                double a = src.Px[i * 4 + 3];
                if (a <= 0) continue;
                Blend(i % W + ox, i / W + oy, new Col(src.Px[i * 4], src.Px[i * 4 + 1], src.Px[i * 4 + 2], a), 1);
            }
            OX = ox; OY = oy;
        }
    }

    // ------------------------------------------------------------------ cat definitions
    public class CatDef
    {
        public string breed, fur, furS, stripe, muzzle, ruff, ruffS, ear, tuft, tip, eye, pupil, nose, whisk, paw;
        public int tailW = 2;
        // extra skins: ears = pointy | round | long | floppy | bumps | fin | ossicones | big;  tail = null | puff | fin | croc
        public string ears, shape, earC, earIn, earTip, patch, spot, oss, ossTip, scale, teeth, dark, mask, crown, mane, maneL, tusk, belly, tail, tailC, lid;
        // what each skin says in bubbles, what it calls itself, and its voice clip (assets\voice_*.wav)
        public static readonly Dictionary<string, string[]> Voice = new Dictionary<string, string[]> {
            { "maine", new[] { "喵", "猫", "voice_meow" } }, { "golden", new[] { "喵~", "猫", "voice_meow_hi" } }, { "panda", new[] { "嘤嘤", "熊猫", "voice_panda" } },
            { "giraffe", new[] { "呣~", "长颈鹿", "voice_giraffe" } }, { "croc", new[] { "嘶——", "鳄鱼", "voice_croc" } }, { "husky", new[] { "嗷呜~", "哈士奇", "voice_husky" } },
            { "retriever", new[] { "汪！", "金毛", "voice_bark" } }, { "wolf", new[] { "嗷呜——", "狼", "voice_howl" } }, { "lion", new[] { "吼！", "狮子", "voice_roar" } },
            { "tiger", new[] { "嗷~", "老虎", "voice_tiger" } }, { "rabbit", new[] { "吱吱", "兔子", "voice_rabbit" } }, { "fox", new[] { "嘤~", "狐狸", "voice_fox" } },
            { "elephant", new[] { "噗——", "大象", "voice_trumpet" } }, { "shark", new[] { "咕噜噜", "鲨鱼", "voice_shark" } },
            { "curl", new[] { "喵呜~", "猫", "voice_meow_hi" } } };
        static CatDef Suit(CatDef d) { d.outfit = "suit"; if (d.tie == null) d.tie = "#141c20"; return d; }
        static CatDef Dress(CatDef d) { d.outfit = "dress"; d.bow = "#ff4900"; return d; }
        public string suit = "#1f2c30", suitS = "#17222a", shirt = "#f4f1ea", tie, outfit, leg, shoe = "#0f1316", bow;

        public string pattern;
        static CatDef Cat(string fur,string shade,string cream,string eyes,string pattern) {
            return new CatDef {breed="curl",ears="pointy",shape="golden",outfit="fur",fur=fur,furS=shade,
                stripe=pattern=="tabby"?shade:null,tip=shade,belly=cream,muzzle=cream,earC=fur,earIn="#e5a2a1",
                eye=eyes,pupil="#252b36",nose="#d28f91",paw=cream,whisk=cream,tailW=3,
                suit=fur,suitS=shade,shirt=cream,leg=fur,shoe=cream,pattern=pattern};
        }
        static CatDef() { foreach(string id in All.Keys)Voice[id]=new[]{"喵~","猫","voice_meow_hi"}; }
        public static readonly Dictionary<string, CatDef> All = new Dictionary<string, CatDef> {
            {"maine",Cat("#967453","#694e39","#eee1cb","#81b494","tabby")},
            {"golden",Cat("#edc58d","#cea16c","#fff1d5","#73a982","tabby")},
            {"panda",Cat("#f5eee3","#d4cbbb","#fff8ed","#80b78f","cow")},
            {"giraffe",Cat("#f5e5cc","#ccac87","#fff4e0","#99b565","calico")},
            {"croc",Cat("#bbc9be","#8b9c94","#eef2df","#b89e51","tabby")},
            {"husky",Cat("#dfd1b8","#75695d","#f2e6cf","#74afe2","point")},
            {"retriever",Cat("#e7d8c7","#b8a38e","#fff5e4","#8ebde8","point")},
            {"wolf",Cat("#8493aa","#5f7088","#c9d2dc","#dfb45c","solid")},
            {"lion",Cat("#e9aa63","#b9793f","#ffe7bf","#89aa72","tabby")},
            {"tiger",Cat("#b4b8bc","#69727b","#f0ece3","#84ad7c","tabby")},
            {"rabbit",Cat("#f5f0e9","#d8d2cb","#fffaf4","#8abbe1","solid")},
            {"fox",Cat("#665047","#3e3635","#d8ae7d","#c7b365","calico")},
            {"elephant",Cat("#464953","#30333d","#f8eee0","#acc67c","tux")},
            {"shark",Cat("#3e424e","#292e39","#606572","#e6bd65","solid")},
            {"curl",Cat("#99704b","#70472f","#efdabd","#7caee1","curl")}
        };
    }

    public class Pose
    {
        public int plx, ply, prx, pry, bob, look = 1, jaw, ear;
        public int headBob, headX; public double lean;
        public bool blink, mug, happy, lick, chop, noodle, phone, half, noWhisk, mouth;
        // 1.1 click actions
        public bool howl, roar, blush, slap, hat, angry, hiss, trunkUp, claw, flowersOn;
        public double bamboo, neck;
        public int flx, fly;
        public Pose Clone() { return (Pose)MemberwiseClone(); }
    }

    class Part { public double x, y, vx, vy, g, life, max; public string c; public bool z, puff, heart, note; }

    // a standing / walking cat (front view)
    public class StandOpts
    {
        public int step, look, y, jaw;
        public string arms;
        public bool happy, blink, half, phone, bag, sweat, pulled;
        // 1.1: any skin can stand (guests), dance moves, props
        public string skin;
        public bool glove, kick, toe, blush, slap, hat, flowers;
        public int moon = -1;
        public StandOpts Clone() { return (StandOpts)MemberwiseClone(); }
    }
    // the bed during the nap: state = empty | sleep | messy
    public class BedOpts
    {
        public string state = "sleep";
        public bool ring, awake, yawn;
        public int ear;
    }
    // one timed piece of a scene transition: f(k 0..1, now)
    class Step
    {
        public double D; public Action<double, double> F;
        public Step(double d, Action<double, double> f) { D = d; F = f; }
    }

    // ------------------------------------------------------------------ simulation + renderer
    // Virtual key names are used only for short-lived visual keycaps; never stored or converted to input text.
    // The native callback does no drawing, file access or queued UI dispatch.
    public sealed class InputPulse : IDisposable
    {
        delegate IntPtr Hook(int code, IntPtr msg, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Hook cb, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr msg, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        readonly Hook callback;
        IntPtr handle;
        struct KeyPulse {public int Key; public bool Down;}
        readonly Queue<KeyPulse> pulses = new Queue<KeyPulse>(64);
        readonly bool[] held = new bool[256];
        bool reconcile;
        Pt last; bool sampled, left;
        public InputPulse() { callback = Receive; }
        public bool Start()
        {
            if (handle == IntPtr.Zero) handle = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
            return handle != IntPtr.Zero;
        }
        IntPtr Receive(int code, IntPtr msg, IntPtr data)
        {
            if(code>=0) {
                long message=msg.ToInt64();
                if(message==0x100 || message==0x104)QueueKey(Marshal.ReadInt32(data),true);
                else if(message==0x101 || message==0x105)QueueKey(Marshal.ReadInt32(data),false);
            }
            return CallNextHookEx(handle, code, msg, data);
        }
        void QueueKey(int key,bool down) {
            if(key<0 || key>=held.Length)return;
            if(held[key]==down)return; // Ignore OS auto-repeat; preserve down/up edges.
            held[key]=down;
            if(pulses.Count==64){pulses.Dequeue();reconcile=true;}
            pulses.Enqueue(new KeyPulse {Key=key,Down=down});
        }
        public void Poll(CatSim sim, bool suppressed)
        {
            while (pulses.Count > 0) {
                KeyPulse pulse=pulses.Dequeue();
                if(!pulse.Down)sim.InputKeyUp(pulse.Key);
                else if(sampled && !suppressed)sim.InputKeyDown(pulse.Key,KeyLabel(pulse.Key));
            }
            if(suppressed || !sampled)sim.ReleaseHeldKeys();
            if(reconcile){for(int k=0;k<held.Length;k++)if(!held[k])sim.InputKeyUp(k);reconcile=false;}
            Pt pos; if (!GetCursorPos(out pos)) return;
            sim.SetPointer(pos.X,pos.Y);
            bool clicked = GetAsyncKeyState(1) < 0;
            if (sampled && !suppressed)
            {

                int dx = pos.X - last.X, dy = pos.Y - last.Y;
                if (dx != 0 || dy != 0 || (clicked && !left)) sim.InputMouse(dx, dy, clicked && !left);
            }
            last = pos; left = clicked; sampled = true;
        }
        static string KeyLabel(int k)
        {
            if (k >= 65 && k <= 90 || k >= 48 && k <= 57) return ((char)k).ToString();
            if (k >= 96 && k <= 105) return (k - 96).ToString();
            if (k >= 112 && k <= 135) return "F" + (k - 111);
            switch(k) {
                case 186:return ";";case 187:return "=";case 188:return ",";case 189:return "-";case 190:return ".";case 191:return "/";case 192:return "`";case 219:return "[";case 220:return "\\";case 221:return "]";case 222:return "'";case 20:return "CAPS";case 91:case 92:return "WIN";
                case 32: return "SPACE"; case 13: return "ENTER"; case 8: return "BACK";
                case 9: return "TAB"; case 27: return "ESC"; case 46: return "DEL";
                case 16: case 160:return "SHIFT";case 161:return "RSHIFT";
                case 17: case 162: case 163: return "CTRL";
                case 18: case 164:return "ALT";case 165:return "RALT";
                case 37:return "←";case 38:return "↑";case 39:return "→";case 40:return "↓";


                default:return "•";
            }
        }
        public void Dispose()
        {
            if (handle != IntPtr.Zero) { UnhookWindowsHookEx(handle); handle = IntPtr.Zero; }
            pulses.Clear(); Array.Clear(held,0,held.Length); reconcile=false; sampled = false;
        }
    }

    public class CatSim
    {
        const int W = Layer.W, H = Layer.H, FLOOR = 42, TOP = 2;
        static readonly string[][] AGE = {
            new[] { "#fff8ea", "#e3d6bd", "#a99a80" }, new[] { "#f1e6c9", "#cdbb93", "#8f7c5c" },
            new[] { "#e9d9b0", "#c4ad80", "#857152" }, new[] { "#e2cf9f", "#bba273", "#7a6648" } };
        static readonly double[] TIER_GAIN = { 1, .75, .5, .25 };
        const double REST_FRACTION = 1.0 / 12;

        readonly Layer fG = new Layer();
        public readonly Layer Out = new Layer(), Body = new Layer(), Front = new Layer(); // the room / the cat, who can leave it / props and particles
        public bool Tumbling; // thrown around inside the glass ball
        readonly Random rnd = new Random();

        public string Gender = "maine";
        public bool Focus, Active = true, Away;
        public double HourMs = 3600000;
        public double Level, SkelSince, RestUntil;
        public bool Scarred;
        public int Tier = -1;
        // honest sitting clock + today's stats
        public double SitStart = Now(), Longest, LastStand;
        public int Stands;
        public string StatsDay = DateTime.Now.ToString("yyyy-MM-dd");
        double bubbleUntil;
        readonly List<KeyValuePair<double, string>> queuedSounds = new List<KeyValuePair<double, string>>();

        public Action<string> Sound = delegate { };
        public Action<string, string, int> Say = delegate { };
        public Action Grave = delegate { };
        public Action SaveState = delegate { };
        public Action WakeRendering = delegate { };
        public Action Stood = delegate { };
        // Start/end callbacks flush statistics before the activity classification changes.
        public Action<double> BreakEnding = delegate { };
        double breakStarted,breakReturnAt,upStretchStarted;
        Point upStretchLeft,upStretchRight;
        void FinishUpStretch(double now) {
            if(upStretchStarted==0)return;
            upStretchStarted=0;returnLeft=SmoothLeft;returnRight=SmoothRight;breakReturnAt=now;
            lastInputAt=now;
        }
        Point breakLeft,breakRight,returnLeft,returnRight;
        public double Stretch,RestEase,LastBreakMs,LastBreakEnded;
        public double RefreshAt {get;private set;}
        public double FreshLift;
        public int LifeHour=DateTime.Now.Hour;
        public double LifeCalm {get{return LifeHour>=18?.7:LifeHour>=13&&LifeHour<16?.5:0;}}
        public bool Resting {get{return breakStarted>0;}}
        public double BreakElapsed(double now){return Resting?Math.Max(0,now-breakStarted):0;}
        public string LifeLabel {get{return Resting?"陪你休息":Scene=="nap"?"午睡中":Scene=="gone"?"已下班":LifeHour>=18?"安静陪伴":LifeHour>=13&&LifeHour<16?"午后慢一点":"精神满满";}}
        public void EndBreak(bool announce=true) {
            if(!Resting)return;
            double now=Now(),elapsed=BreakElapsed(now);
            BreakEnding(elapsed);
            breakStarted=0;LastBreakMs=elapsed;LastBreakEnded=now;
            returnLeft=SmoothLeft;returnRight=SmoothRight;breakReturnAt=now;
            leftStart=SmoothLeft;rightStart=SmoothRight;InputMouseAt=0;lastLeftReceived=now;
            mouseReturnAt=0;wasUsingMouse=false;Away=false;SitStart=now;SitWhy="back";
            lastInputAt=now;catActionStart=0;actName=null;nextAction=now+15000;
            if(announce)SayIf("这次活动了 "+Fmt(elapsed),"欢迎回来，猫猫也舒展开啦",6500);
            Save();
        }
        static Point Mix(Point a,Point b,double t){return new Point(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t);}
        static double StretchAt(double t){return t<.5?0:t<1.6?Ease5((t-.5)/1.1):t<2.3?1:t<3.8?1-Ease5((t-2.3)/1.5):0;}
        static double UpStretchAt(double t){return Ease5((t-.18)/.82)*(1-Ease5((t-1.35)/.85));}
        void RestMotion(double now,double dt) {
            if(upStretchStarted>0) {
                double t=(now-upStretchStarted)/1000;
                if(!CanAnimate || t>=3.9)FinishUpStretch(now);
                else {
                    Stretch=UpStretchAt(t);RestEase=0;
                    FreshLift=Ease5((t-1.65)/.65)*(1-Ease5((t-2.8)/.9));
                    Point l=new Point(24,25.4),r=new Point(30,25.4);
                    if(t<.18){SmoothLeft=Mix(upStretchLeft,l,Ease5(t/.18));SmoothRight=Mix(upStretchRight,r,Ease5(t/.18));}
                    else {SmoothLeft=Mix(l,new Point(21.7,31.3),Stretch);SmoothRight=Mix(r,new Point(33,31.3),UpStretchAt(t-.07));}
                    SmoothLeft+=new Vector(0,-FreshLift*.4);SmoothRight+=new Vector(0,-FreshLift*.4);
                    return;
                }
            }
            if(Resting) {
                FreshLift*=Math.Exp(-dt/.14);
                double t=(now-breakStarted)/1000;
                Stretch=StretchAt(t);
                RestEase+=((t>=3.8?1:0)-RestEase)*(1-Math.Exp(-dt/.35));
                Point l=new Point(24,25.4),r=new Point(30,25.4);
                if(t<.5){SmoothLeft=Mix(breakLeft,l,Ease5(t/.5));SmoothRight=Mix(breakRight,r,Ease5(t/.5));}
                else {SmoothLeft=Mix(l,new Point(21.7,31.3),Stretch);SmoothRight=Mix(r,new Point(33,31.3),StretchAt(t-.08));}
                SmoothLeft+=new Vector(-.3*RestEase,.25*RestEase);SmoothRight+=new Vector(.3*RestEase,.25*RestEase);
            } else {
                Stretch*=Math.Exp(-dt/.14);RestEase*=Math.Exp(-dt/.18);FreshLift*=Math.Exp(-dt/.14);
                if(inputPose && now-breakReturnAt<240) {
                    double a=Ease5((now-breakReturnAt)/240);
                    if(InputLeftAt<breakReturnAt && !UsingMouse)SmoothLeft=Mix(returnLeft,SmoothLeft,a);
                    if(InputRightAt<breakReturnAt)SmoothRight=Mix(returnRight,SmoothRight,a);
                }
            }
        }

        double lastT, nextAction, shakeUntil, codeScroll, lastSave;
        int lastAgeIdx;
        string actName; double actStart, actDur; bool actFired;
        double healFrom, healTo, healStart; bool healing;
        readonly List<Part> parts = new List<Part>();

        public static double Now() { return (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        public CatSim() { lastT = Now();lastInputAt=lastT;nextEar=lastT+6500;nextTail=lastT+8500; nextAction = lastT + 15000; }

        double BoneHours(double now) { return Level >= 1 ? (now - SkelSince) / HourMs : 0; }
        int AgeIndex(double now) { double h = BoneHours(now); return h < 1 ? 0 : h < 2 ? 1 : h < 3 ? 2 : h < 4 ? 3 : 4; }
        void Snd(string n) { if (!Focus) Sound(n); }
        void Save() { if (!previewing) SaveState(); }
        // previews are temporary: remember the real state and put it back after 12 s
        bool previewing; double pvLevel, pvSkel, pvRest; bool pvScarred; int pvTier;
        public bool Previewing { get { return previewing; } }
        void EndPreview()
        {
            if (!previewing) return;
            previewing = false; Level = pvLevel; Scarred = pvScarred; SkelSince = pvSkel; Tier = pvTier; RestUntil = pvRest;
            healing = false; actName = null; lastAgeIdx = AgeIndex(Now());
        }
        bool booted;
        string[] V { get { return CatDef.Voice.ContainsKey(Gender) ? CatDef.Voice[Gender] : CatDef.Voice["maine"]; } }
        string Cry { get { return V[0]; } }
        string Noun { get { return V[1]; } }
        void VoiceNow() { Snd(V[2]); }
        void Groan(int d) { lastGroan = Now(); Snd("cat_blip"); }

        public static string Fmt(double ms)
        {
            int sec = (int)Math.Max(0, Math.Round(ms / 1000));
            int h = sec / 3600;
            if (h > 0) return h + ":" + (sec % 3600 / 60).ToString("00") + ":" + (sec % 60).ToString("00");
            return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
        }

        // ---------- rules ----------
        void SayIf(string a, string b, int ms) { if (!Focus) { Say(a, b, ms); bubbleUntil = Now() + ms; } }

        /// Time since you last stood up (paused while away / off duty / walking).
        public double SitMs(double now) { return (Active && !Away && !Resting) ? Math.Max(0, now - Math.Max(SitStart, RestUntil)) : 0; }
        public void RollDay() { string d = DateTime.Now.ToString("yyyy-MM-dd"); if (d != StatsDay) { StatsDay = d; Longest = 0; Stands = 0; LastStand = 0; WakeRendering(); } }
        // why the sitting clock last restarted (shown in the hover tooltip)
        public string SitWhy = "start";
        public static readonly Dictionary<string, string> WhyText = new Dictionary<string, string> {
            { "start", "上班开始" }, { "stand", "你点了 STAND UP" }, { "away", "离开电脑后回来" }, { "back", "休息完回来" } };
        void ResetSit(double now, bool counted, string why = null) { RollDay(); Longest = Math.Max(Longest, SitMs(now)); if (counted) { Stands++; LastStand = now; } SitStart = now; if (why != null) SitWhy = why; }

        /// Schedule moments that used to be full-screen popups: a speech bubble + sound.
        public void Notify(string kind, string time, string next)
        {
            string a, b, snd;
            switch (kind)
            {
                case "lunch": a = "干饭时间 " + Cry; b = (string.IsNullOrEmpty(time) ? "" : time + " · ") + "离开工位好好吃饭"; snd = "chime"; break;
                case "sleep": a = "午休啦 zZ"; b = string.IsNullOrEmpty(next) ? "关灯睡觉" : "关灯睡觉，" + next + " 叫你起床"; snd = "sleep"; break;
                case "wake": a = "起床啦！"; b = string.IsNullOrEmpty(next) ? "新一轮开始" : "新一轮开始 · 下次检查 " + next; snd = "wake"; break;
                case "offWork": a = "下班啦！"; b = "今天辛苦了 · 加班可右键猫咪，在设置 → 更多里调整"; snd = "fanfare"; break;
                case "overtimeEnd": a = "收工！别卷了"; b = "今天就到这儿，明天见"; snd = "fanfare"; break;
                case "offWorkOt": a = "下班时间到了"; b = "今天加班到 " + next + "，先起来动一动"; snd = "chime"; break;
                default: return;
            }
            SayIf(a, b, kind == "wake" ? 30000 : 15000);
            Snd(snd);
            if (kind == "wake" && !demoing) { double n = Now(); queuedSounds.Add(new KeyValuePair<double, string>(n + 5000, "wake")); queuedSounds.Add(new KeyValuePair<double, string>(n + 10000, "wake")); }
        }

        public void SayLater(double ms, string a, string b, int showMs) { Later(ms, () => SayIf(a, b, showMs)); }

        void BecameSkeleton(double now)
        {
            Level = 1; Scarred = true; SkelSince = now; lastAgeIdx = 0;
            Groan(0);
            SayIf("STAND UP! " + Cry, "坐满" + DurTxt(HourMs) + "，猫猫开始犯困了，起来活动一下吧", 6000); Save();
        }

        public void StandUp()
        {
            double now = Now();
            if (previewing) { EndPreview(); return; }
            if (!Active) return;
            if(now-RefreshAt<600)return; // One reset per deliberate click, not a burst of double-clicks.
            RefreshAt=now;
            if(Resting)EndBreak(false);
            ResetSit(now,true,"stand");Stood();
            Away=false;RestUntil=0;LastBreakEnded=0;Scarred=false;Tier=-1;
            actName=null;catActionStart=0;
            HealTo(0,now,true);
            if(CanAnimate && upStretchStarted==0) {
                upStretchLeft=SmoothLeft;upStretchRight=SmoothRight;upStretchStarted=now;
                ReleaseHeldKeys();pendingKeys.Clear();InputMouseAt=0;lastLeftReceived=now;
                mouseReturnAt=0;wasUsingMouse=false;lastInputAt=now;
            }
            FxList.RemoveAll(f=>f.type=="refresh");
            AddFx("refresh",27.4,28,2400);
            SayIf("舒展一下，重新出发", "久坐计时已归零",2200);
            Save();
        }

        void HealTo(double to, double now, bool standing = false)
        {
            healing = true; healFrom = Level; healTo = to; healStart = now;
            if (Level >= 1) SkelSince = now;
            Snd(standing ? "cat_revive" : "cat_blip"); if(!standing)StartAction("stretch");
        }

        public void SetActive(bool on, bool fresh, double since = 0)
        {
            if(on!=Active)WakeRendering();
            double now = Now();
            bool boot = !booted; booted = true;
            if (on && !Active)
            {
                DateTime st = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(SitStart).ToLocalTime();
                bool keep = boot && !fresh && SitStart <= now && st.Date == DateTime.Now.Date;
                if (!keep) { SitStart = now; SitWhy = "back"; }
            }
            if(!on && Resting)EndBreak();
            if (!on && Active) ResetSit(now, false);
            bool quiet = now < bubbleUntil;
            if (on && !Active && fresh)
            {
                healing = false; Level = 0; Scarred = false; Tier = -1; RestUntil = 0; SitWhy = "start";
                // the clock always starts at clock-in time (e.g. 09:20), even if the PC was asleep or the app opened later
                if (since > 0 && since <= now && now - since < 3 * 3600e3) { SitStart = since; Level = Math.Min(.999, (now - since) / HourMs); }
                Save(); if (!quiet) SayIf("上班啦 " + Cry, null, 1800);
            }
            if (!on && Active && Level > 0) { HealTo(0, now); Scarred = false; Tier = -1; Save(); if (!quiet) SayIf("下班 / 休息啦", "猫猫恢复精神啦", 3000); }
            Active = on;
            if (boot && on && Level >= 1 && !previewing) Later(1500, () => { lastGroan = 0; Groan(lastAgeIdx); shakeUntil = Now() + 500; SayIf("STAND UP! " + Cry, "猫猫还困着呢，起来动一动", 6000); });
        }

        /// idleMs = how long the input has already been idle: that time wasn't sitting, and a STAND UP clicked inside it is the same stand.
        public void SetAway(bool on, double idleMs = 0)
        {
            double now = Now();
            if(Resting)return;
            if (on && !Away)
            {
                int standsBefore = Stands; double lastBefore = LastStand, longestBefore = Longest, sitBefore = SitMs(now);
                ResetSit(now,Active && now>=RestUntil);
                if(Level>0 && now>=RestUntil){Scarred=false;Tier=-1;HealTo(0,now);}
                if (Stands > standsBefore && lastBefore > 0 && now - lastBefore < idleMs) { Stands = standsBefore; LastStand = lastBefore; }
                if (idleMs > 0) Longest = Math.Max(longestBefore, sitBefore - idleMs);
                SitWhy = "away"; Away = true;
            }
            else if (!on && Away) { Away = false; SitStart = now; SitWhy = "away"; }
        }

        public void Preview(double lv, double boneH)
        {
            double now = Now();
            if (!previewing) { previewing = true; pvLevel = Level; pvScarred = Scarred; pvSkel = SkelSince; pvTier = Tier; pvRest = RestUntil; }
            timed.RemoveAll(q => q.Value == (Action)EndPreview);
            Later(12000, EndPreview);
            healing = false; RestUntil = 0; actName = null; Tier = -1;
            if (lv < 1) { Level = lv; Scarred = false; if (lv >= .99) Later(900, () => { if (previewing && Level < 1) BecameSkeleton(Now()); }); }
            else { Level = 1; Scarred = true; SkelSince = now - boneH * HourMs; lastAgeIdx = AgeIndex(now); }
        }

        public void Poke()
        {
            if (catMode == "bed" && trSteps == null) { bedO.ear = 1; Later(300, delegate { bedO.ear = 0; }); SayIf("zZ…", "再睡五分钟…" + Cry, 1600); }
            else if (catMode == "seat" && trSteps == null && actName == null)
            {
                StartAction(new[]{"groom","stretch","yawn","ear"}[rnd.Next(4)]);VoiceNow();

            }
        }

        // ---------- actions ----------
        static readonly string[] ACTIONS = { "sip", "stretch", "look", "groom", "ear" };
        static readonly string[] ACTIONS_OT = { "sip", "stretch", "look", "groom", "ear", "sigh", "sigh" };
        void StartAction(string n)
        {
            actName=null;catActionStart=Now();
            catActionKind=n=="stretch"||n=="cheer"?1:n=="groom"||n=="sip"?0:n=="ear"||n=="look"?2:3;

        }

        void ApplyAction(Pose p, double now)
        {
            if (actName == null) return;
            double k = (now - actStart) / actDur;
            if (k >= 1) { actName = null; return; }
            Func<double, double> e = x => x < .5 ? 2 * x * x : 1 - Math.Pow(-2 * x + 2, 2) / 2;
            double a = k < .25 ? e(k / .25) : k > .75 ? e((1 - k) / .25) : 1;
            Func<int, int, int, int, int[]> lerp = (x0, y0, x1, y1) => new[] { (int)Math.Round(x0 + (x1 - x0) * a, MidpointRounding.AwayFromZero), (int)Math.Round(y0 + (y1 - y0) * a, MidpointRounding.AwayFromZero) };
            int[] q;
            switch (actName)
            {
                case "sip": p.mug = true; p.look = 0; q = lerp(24, 26, 26, 14); p.plx = q[0]; p.ply = q[1]; if (a > .95 && Level > .5 && rnd.NextDouble() < .45) Drip(); break;
                case "stretch": q = lerp(24, 26, 19, 3); p.plx = q[0]; p.ply = q[1]; q = lerp(30, 26, 35, 3); p.prx = q[0]; p.pry = q[1];
                    p.bob = -(int)Math.Round(a); p.jaw = a > .6 ? 1 : 0; p.happy = a > .6; break;
                case "look": p.look = 0; p.plx = 24; p.ply = 26; p.prx = 30; p.pry = 26;
                    if (k > .2 && !actFired) { actFired = true; if (Level < 1) SayIf(Cry + "?", null, 1100); } break;
                case "groom": p.look = 0; q = lerp(30, 26, 28, 13); p.prx = q[0]; p.pry = q[1]; p.happy = a > .5; p.lick = a > .6 && Math.Floor(now / 160) % 2 == 0; break;
                case "ear": p.ear = (int)(Math.Floor(now / 110) % 2); break;
                case "chatter": p.jaw = (int)(Math.Floor(now / 80) % 2); break;
                case "call":
                    p.mouth = k > .08 && k < .85; p.look = 0; p.plx = 24; p.ply = 26; p.prx = 30; p.pry = 26; p.blink = p.mouth && k > .2;
                    if (Gender == "wolf" && p.mouth) p.bob = -1;
                    break;
                case "sigh": p.bob = 1; p.half = true; p.look = 0; p.plx = 24; p.ply = 27; p.prx = 30; p.pry = 27; p.jaw = k > .2 && k < .5 ? 1 : 0;
                    // idle sighs stay silent: they repeat for the whole overtime. Only the phone call on arrival makes the sound.
                    if (k > .2 && !actFired) { actFired = true; Burst("sigh", 3); if (Level < 1) SayIf("唉……", null, 1500); } break;
                case "cheer": q = lerp(24, 26, 19, 4); p.plx = q[0]; p.ply = q[1]; q = lerp(30, 26, 35, 4); p.prx = q[0]; p.pry = q[1];
                    p.happy = true; p.bob = -(int)(Math.Floor(now / 120) % 2); break;
            }
        }

        // ---------- particles ----------
        void Drip() { parts.Add(new Part { x = 27, y = 15, vy = 8, g = 60, c = "#6b3d22", max = 1.6 }); }
        void Burst(string kind, int n)
        {
            for (int i = 0; i < n; i++)
            {
                double y = 7 + rnd.NextDouble() * 38;
                if (kind == "bone") parts.Add(new Part { x = 20 + rnd.NextDouble() * 15, y = y, vx = (rnd.NextDouble() - .5) * 14, vy = -8 - rnd.NextDouble() * 14, g = 50, c = rnd.NextDouble() < .5 ? "#f3ead5" : "#6dff96", max = .8 + rnd.NextDouble() * .6 });
                if (kind == "heal") parts.Add(new Part { x = 20 + rnd.NextDouble() * 15, y = y, vx = (rnd.NextDouble() - .5) * 10, vy = -10 - rnd.NextDouble() * 12, g = 25, c = new[] { "#fff4c2", "#ffd166", "#ff4900", "#ffffff" }[i % 4], max = .7 + rnd.NextDouble() * .5 });
                if (kind == "dirt") parts.Add(new Part { x = 20 + rnd.NextDouble() * 15, y = 39, vx = (rnd.NextDouble() - .5) * 20, vy = -18 - rnd.NextDouble() * 14, g = 70, c = "#7a5233", max = 1 });
                if (kind == "z") parts.Add(new Part { x = 33, y = 6, vx = 4, vy = -3, g = 0, c = "#cfd8ff", max = 2.4, z = true });
                if (kind == "zbed") parts.Add(new Part { x = 16, y = 15, vx = 3, vy = -3, g = 0, c = "#cfd8ff", max = 2.4, z = true });
                if (kind == "sigh") parts.Add(new Part { x = 28 + i, y = 13, vx = 7 + rnd.NextDouble() * 3, vy = 2 + rnd.NextDouble() * 2, g = -3, c = "#dfe3ea", max = 1.8, puff = true });
                if (kind == "nom") parts.Add(new Part { x = 24 + rnd.NextDouble() * 7, y = 12, vx = (rnd.NextDouble() - .5) * 10, vy = -8 - rnd.NextDouble() * 6, g = 30, c = new[] { "#ffd166", "#ffffff", "#ff8fa0" }[i % 3], max = .6 });
                if (kind == "pop") parts.Add(new Part { x = 20 + rnd.NextDouble() * 15, y = 20 + rnd.NextDouble() * 8, vx = (rnd.NextDouble() - .5) * 10, vy = -10 - rnd.NextDouble() * 12, g = 25, c = new[] { "#fff4c2", "#ffd166", "#ff4900", "#ffffff" }[i % 4], max = .7 + rnd.NextDouble() * .5 });
                if (kind == "dust") parts.Add(new Part { x = 22 + rnd.NextDouble() * 11, y = 5 + rnd.NextDouble() * 10, vy = 2, g = 22, c = "#cfc6b0", max = 1.6 });
            }
        }
        void StepParts(Layer g, double dt)
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                Part p = parts[i];
                p.life += dt;
                if (p.life > p.max) { parts.RemoveAt(i); continue; }
                if (p.life < 0) continue;
                p.vy += p.g * dt; p.x += p.vx * dt; p.y += p.vy * dt;
                if (p.y > FLOOR - 1) { p.y = FLOOR - 1; p.vy = 0; p.vx = 0; }
                g.Alpha = Math.Min(1, (1 - p.life / p.max) * 2);
                int x = (int)Math.Round(p.x), y = (int)Math.Round(p.y);
                if (p.note) { g.R(x, y, 2, 1, p.c); g.R(x + 1, y - 3, 1, 3, p.c); g.P(x + 2, y - 3, p.c); g.P(x + 3, y - 2, p.c); }
                else if (p.heart) { g.P(x, y, p.c); g.P(x + 2, y, p.c); g.R(x, y + 1, 3, 1, p.c); g.P(x + 1, y + 2, p.c); }
                else if (p.puff) { int r = p.life > .6 ? 1 : 0; g.R(x - r, y, 2 + 2 * r, 2, p.c); g.P(x, y - 1, p.c); }
                else if (p.z) { g.P(x, y, p.c); g.P(x + 1, y, p.c); g.P(x + 2, y, p.c); g.P(x + 1, y + 1, p.c); g.P(x, y + 2, p.c); g.P(x + 1, y + 2, p.c); g.P(x + 2, y + 2, p.c); }
                else g.P(x, y, p.c);
                g.Alpha = 1;
            }
        }

        // ---------- art ----------
        static void HeadShape(Layer g, int oy, string c, string breed)
        {
            if (breed == "golden") { g.R(23, 6 + oy, 9, 1, c); g.R(22, 7 + oy, 11, 2, c); g.R(21, 9 + oy, 13, 4, c); g.R(22, 13 + oy, 11, 1, c); g.R(24, 14 + oy, 7, 1, c); }
            else { g.R(23, 6 + oy, 9, 1, c); g.R(22, 7 + oy, 11, 7, c); g.R(23, 14 + oy, 9, 1, c); }
        }
        static double[][] TailPts(double t, bool alive)
        {
            double s = alive ? Math.Sin(t * 2.2) : 0;
            return new[] { new double[] { 33, 34 }, new double[] { 36, 35 }, new double[] { 38, 33 }, new[] { 38 + s * .6, 31 }, new[] { 37 + s, 30 } };
        }
        public class FloatingKey { public string Text; public double At, X, Y; public int Side; }
        public readonly List<FloatingKey> FloatingKeys = new List<FloatingKey>(24);
        public bool ShowKeyNames = true;
        public bool InputSync = true;
        public double InputLeftAt, InputRightAt, InputMouseAt, InputClickAt;
        public double InputMX, InputMY;
        double lastKeyAt, lastInputAt, lastLeftReceived;
        class KeyPress {public string Label; public int Slot; public double DownAt,StartedAt,Speed,ReleasedAt;}
        class PendingKey { public string Label; public double At; public bool Float; public KeyPress Press; }
        readonly Dictionary<int,KeyPress> heldKeys=new Dictionary<int,KeyPress>();
        readonly KeyPress[] keyVisuals=new KeyPress[Keys.Length];
        KeyPress leftPress,rightPress;
        int leftHeld,rightHeld;
        static double HeldAge(double age,KeyPress press,double started,double speed,double now) {
            if(press==null || (press.ReleasedAt>0 && press.ReleasedAt<=started+170*speed))return age;
            if(age<170)return age;
            if(press.ReleasedAt==0)return 170;
            // A held key releases over 110 ms, then the paw eases home over 150 ms.
            double elapsed=Math.Max(0,now-press.ReleasedAt);
            return elapsed<110?170+elapsed*160/110:330+(elapsed-110)*180/150;
        }
        double StrokeAge(bool right,double now) {
            return HeldAge(KeyAge(right,now),right?rightPress:leftPress,
                right?InputRightAt:InputLeftAt,right?rightSpeed:leftSpeed,now);
        }
        public void InputKeyDown(int key,string label) {
            if(!CanInput || heldKeys.ContainsKey(key))return;
            var press=new KeyPress {Label=label,Slot=SlotFor(label),DownAt=Now()};
            heldKeys.Add(key,press);if(KeyPosition(press.Slot).X<27)leftHeld++;else rightHeld++;
            QueueStroke(label,true,press);
        }
        public void InputKeyUp(int key) {
            KeyPress press;if(!heldKeys.TryGetValue(key,out press))return;
            press.ReleasedAt=Now();heldKeys.Remove(key);lastInputAt=press.ReleasedAt;catActionStart=0;
            if(KeyPosition(press.Slot).X<27)leftHeld--;else rightHeld--;
            foreach(var other in heldKeys.Values)if(other.Slot==press.Slot)keyVisuals[press.Slot]=other;
        }
        public void ReleaseHeldKeys() {
            if(heldKeys.Count==0)return;
            double now=Now();lastInputAt=now;foreach(var press in heldKeys.Values)press.ReleasedAt=now;
            heldKeys.Clear();leftHeld=rightHeld=0;
        }
        void RestoreHeldPaw(bool right,double now) {
            KeyPress active=right?rightPress:leftPress;
            if((active!=null && active.ReleasedAt==0) || StrokeAge(right,now)<330)return;
            KeyPress latest=null;
            foreach(var press in heldKeys.Values)if((KeyPosition(press.Slot).X>=27)==right && press.StartedAt>0 &&
                (latest==null || press.DownAt>latest.DownAt))latest=press;
            if(latest==null)return;
            if(right){rightStart=SmoothRight;rightSlot=latest.Slot;rightPress=latest;InputRightAt=now;rightSpeed=.5;}
            else{leftStart=SmoothLeft;leftSlot=latest.Slot;leftPress=latest;InputLeftAt=now;leftSpeed=.5;lastLeftReceived=now;}
        }
        readonly Queue<PendingKey> pendingKeys=new Queue<PendingKey>(64);
        double lastReceived, keyInterval=200, leftSpeed=.6, rightSpeed=.6;
        public int PendingKeys { get { return pendingKeys.Count; } }
        public double KeyAge(bool right,double now) { return (now-(right?InputRightAt:InputLeftAt))/(right?rightSpeed:leftSpeed); }
        void ProcessTyping(double now)
        {
            if(!CanInput){pendingKeys.Clear();ReleaseHeldKeys();return;}
            if(pendingKeys.Count==0){RestoreHeldPaw(false,now);RestoreHeldPaw(true,now);}
            while(pendingKeys.Count>0 && now-pendingKeys.Peek().At>2500)pendingKeys.Dequeue();
            if(pendingKeys.Count==0 || now-lastKeyAt<30)return;
            int targetSlot=SlotFor(pendingKeys.Peek().Label);
            bool right=KeyPosition(targetSlot).X>=27;
            if(KeyAge(right,now)<330)return; // finish contact and release before starting this paw again
            PendingKey pending=pendingKeys.Dequeue();string label=pending.Label;
            int slot=targetSlot;Point key=KeyPosition(slot);
            Point current=right?SmoothRight:SmoothLeft;
            if(!right && now-lastKeyAt>650)current=SmoothLeft;
            if(right)rightStart=current;else leftStart=current;
            double speed=pendingKeys.Count>1 || keyInterval<75 ? .14 : keyInterval<150 ? .28 : .5;
            nextRight=right;lastKeyAt=lastInputAt=now;
            if(right){InputRightAt=now;rightSlot=slot;rightSpeed=speed;}else{InputLeftAt=now;leftSlot=slot;leftSpeed=speed;}
            if(right)rightPress=pending.Press;else leftPress=pending.Press;
            if(pending.Press!=null){pending.Press.StartedAt=now;pending.Press.Speed=speed;keyVisuals[slot]=pending.Press;}
            if(pending.Float) {
                if(FloatingKeys.Count>=24)FloatingKeys.RemoveAt(0);
                FloatingKeys.Add(new FloatingKey{Text=ShowKeyNames?label:"•",At=now+170*speed,X=key.X+.5,Y=Rnd(key.Y)+8.5,Side=right?1:-1});
            }
            actName=null;nextAction=now+2500;
        }
        bool nextRight, inputPose;
        public Pose VisualPose = new Pose {plx=24,ply=26,prx=30,pry=26};
        public string VisualMode {get{return catMode;}}
        public double VisualCamera {get{return camX;}}
        public double VisualX {get{return fx-camX;}}
        public int VisualBowl {get{return propBowl;}}
        public int VisualPhone {get{return propPhone;}}
        public bool SmoothInput { get { return inputPose || Resting || upStretchStarted>0 || FreshLift>.001 || Stretch>.001; } }
        public Point SmoothLeft = new Point(24,26), SmoothRight = new Point(30,26);
        Point leftStart = new Point(24,26), rightStart = new Point(30,26);
        public double SwayX, SwayY, NodX, NodY, ShoulderX, ShoulderY;
        public double Breath,BodyLean,MouseGrip,MouseLean,LeftEar,RightEar,TailAim,TailLift;
        double nextEar,nextTail,earStart,tailStart,earDirection,tailTarget;
        void SmallMotions(double now,double dt) {
            Point look=EyeTarget;
            if(now>=nextEar){earStart=now;earDirection=look.X;nextEar=now+10000+LifeCalm*4000+rnd.NextDouble()*6000;}
            double earAge=(now-earStart)/2400;
            double earPulse=earAge>=0&&earAge<1?Math.Pow(Math.Sin(Math.PI*earAge),2):0;
            LeftEar=(earDirection*3.2-1.2)*earPulse+EarTurn-FreshLift*3;
            RightEar=(earDirection*3.2+.8)*earPulse-EarTurn*.35+FreshLift*3;
            if(now>=nextTail){tailStart=now;tailTarget=look.X;nextTail=now+9000+LifeCalm*4000+rnd.NextDouble()*5000;}
            TailAim+=(tailTarget-TailAim)*(1-Math.Exp(-dt/1.1));
            double tailAge=(now-tailStart)/3600;
            TailLift=(tailAge>=0&&tailAge<1?.65*Math.Pow(Math.Sin(Math.PI*tailAge),2):0)+Stretch*.8+FreshLift*1.8;
        }

        public Point BodyPoint(double x,double y) {
            // Feet and hips stay planted; movement increases smoothly toward the shoulders.
            double u=Math.Max(0,Math.Min(1,(40-y)/17)),w=u*u*(3-2*u);
            double chest=Math.Sin(Math.PI*u);
            return new Point(x+(ShoulderX+BodyLean+SwayX*.45)*w+(x-27.4)*(Breath*.018*chest+Stretch*.025*w),
                y+(ShoulderY+SwayY*.35)*w-Breath*.22*w+Stretch*(2.5*w-.65*chest)+RestEase*.45*w-FreshLift*1.4*w);
        }
        public Point ShoulderRoot(bool right) {return BodyPoint(right?32:22.7,28.5);}
        public double PointerAnchorX,PointerAnchorY,PointerSpanX=650,PointerSpanY=450;
        Point pointer;bool pointerSet,mouseAttached;
        public void SetPointer(double x,double y) {
            pointer=new Point(Math.Max(-1,Math.Min(1,(x-PointerAnchorX)/PointerSpanX)),Math.Max(-1,Math.Min(1,(y-PointerAnchorY)/PointerSpanY)));
            pointerSet=true;
        }
        public Point EyeTarget {get {Point look=Resting?new Point(0,.12+Stretch*.3):InputSync && pointerSet ? pointer : new Point(0,.04);return Mix(look,new Point(0,-.25),FreshLift*.65);}}
        public Point MousePosition {get{return new Point(8.6+InputMX*.65,35.5+InputMY);}}
        public bool UsingMouse {get{return InputSync && leftHeld==0 && InputMouseAt>=lastLeftReceived && Now()-InputMouseAt<8000;}}

        double smoothTime, mouseReachAt, mouseReturnAt;
        bool wasUsingMouse;
        Point mouseReachFrom, mouseReturnFrom;
        public double MouseLeanAngle {get{return catMode=="seat"?-7*MouseLean:0;}}
        public Point MouseBodyPoint(Point p) {
            double a=MouseLeanAngle*Math.PI/180,c=Math.Cos(a),s=Math.Sin(a);
            double x=p.X-27.4,y=p.Y-40;
            return new Point(27.4+x*c-y*s,40+x*s+y*c);
        }
        static double Ease5(double t) { t=Math.Max(0,Math.Min(1,t));return t*t*t*(10+t*(-15+6*t)); }
        public Point PawPosition(bool right, double age, int slot)
        {
            Point key=KeyPosition(slot), start=right?rightStart:leftStart;
            double x=key.X,y=key.Y-1, home=right?30:24;
            if(age<0)return start;
            if(age<130) { double q=Ease5(age/130); return new Point(start.X+(x-start.X)*q, start.Y+(y-start.Y)*q-6*Math.Pow(Math.Sin(Math.PI*age/130),2)); }
            if(age<=330)return new Point(x,y+PressDepth(age)*.55);
            double back=Ease5((age-330)/180);
            return new Point(x+(home-x)*back,y+(26-y)*back-.6*Math.Sin(Math.PI*back));
        }
        void UpdateSmooth(double now)
        {
            double dt=Math.Min(.05,Math.Max(.001,(now-smoothTime)/1000));smoothTime=now;EarTurn*=Math.Exp(-dt*8);
            bool usingMouse=inputPose && UsingMouse;
            Point previousLeft=SmoothLeft;
            if(inputPose) {
                SmoothLeft=PawPosition(false,StrokeAge(false,now),leftSlot);
                SmoothRight=PawPosition(true,StrokeAge(true,now),rightSlot);
                if(usingMouse) {
                    if(!wasUsingMouse) {mouseReachAt=now;mouseReachFrom=previousLeft;mouseAttached=false;mouseReturnAt=0;}
                    Point m=MousePosition;Point target=new Point(m.X-.5,m.Y-9.8);
                    double t=Math.Max(0,Math.Min(1,(now-mouseReachAt)/160)),a=Ease5(t);
                    if(t>=1)mouseAttached=true;
                    SmoothLeft=mouseAttached?target:new Point(mouseReachFrom.X+(target.X-mouseReachFrom.X)*a,
                        mouseReachFrom.Y+(target.Y-mouseReachFrom.Y)*a-.8*Math.Pow(Math.Sin(Math.PI*t),2));
                } else {
                    // A real keystroke retains its original timing and starts at the current paw.
                    // Only a quiet timeout needs a separate, unhurried return to the keyboard.
                    if(wasUsingMouse && KeyAge(false,now)>510) {mouseReturnAt=now;mouseReturnFrom=previousLeft;}
                    mouseAttached=false;
                    if(KeyAge(false,now)<=510)mouseReturnAt=0;
                    if(mouseReturnAt>0) {
                        double t=Math.Min(1,(now-mouseReturnAt)/240),a=Ease5(t);
                        SmoothLeft=new Point(mouseReturnFrom.X+(SmoothLeft.X-mouseReturnFrom.X)*a,
                            mouseReturnFrom.Y+(SmoothLeft.Y-mouseReturnFrom.Y)*a-.8*Math.Pow(Math.Sin(Math.PI*t),2));
                        if(t>=1)mouseReturnAt=0;
                    }
                }

            }
            RestMotion(now,dt);
            double l=inputPose?PressDepth(StrokeAge(false,now)):0, rr=inputPose?PressDepth(StrokeAge(true,now)):0;
            double blend=1-Math.Exp(-dt/.10);
            SwayX+=(.5*(rr-l)-SwayX)*blend;SwayY+=(.7*(l+rr)-SwayY)*blend;
            wasUsingMouse=usingMouse;
            SmallMotions(now,dt);MouseGrip+=((usingMouse?1:0)-MouseGrip)*(1-Math.Exp(-dt/.09));
            MouseLean+=(MouseGrip-MouseLean)*(1-Math.Exp(-dt/.12));
            Point look=EyeTarget;double shoulder=1-Math.Exp(-dt/.32);
            ShoulderX+=(look.X*.45-ShoulderX)*shoulder;ShoulderY+=(look.Y*.12-ShoulderY)*shoulder;
            BodyLean+=(ShoulderX*.22-BodyLean)*(1-Math.Exp(-dt/.55));
            double breathing=Math.Sin(now*(2*Math.PI/(4300+LifeCalm*1400+RestEase*1000)));
            Breath+=(breathing-Breath)*(1-Math.Exp(-dt/.12));
            double head=1-Math.Exp(-dt/.15);
            NodX+=(SwayX*.75-NodX)*head;NodY+=(SwayY*.65+SleepNod(now)-NodY)*head;
        }
        double lastSleepZ;
        double SleepNod(double now) {
            double tired=Math.Max(0,Math.Min(1,(Level-.45)/.55));
            return tired*(heldKeys.Count==0 && now-lastInputAt>15000?1.0+.45*Math.Sin(now/1500):0);
        }
        void SleepPose(Pose p,double now) {
            if(!Active || catMode!="seat")return;
            if(heldKeys.Count>0 || now-lastInputAt<15000) {p.half=false;p.blink=false;return;}
            if(Level<.9)return;
            p.half=Level<1 && Math.Sin(now/2200)>.6;
            p.blink=Level>=1;
            if(Level>=1 && now-lastSleepZ>5000){Burst("z",1);lastSleepZ=now;}

        }
        public int FrameDelay { get { double quiet=Now()-lastInputAt;if(upStretchStarted>0 || (Resting && BreakElapsed(Now())<4500)||Now()-breakReturnAt<400)return 16;return pendingKeys.Count>0 || Now()-catActionStart<6000 || quiet<1100 || trSteps!=null || actName!=null || FxList.Count>0 ? 16 : Active?33:80; } }
        public bool OffscreenIdle {get {
            double now=Now();
            return Scene=="gone" && catMode=="none" && !Active && !Commuting && !demoing && !previewing &&
                trSteps==null && timed.Count==0 && queuedSounds.Count==0 && parts.Count==0 && FxList.Count==0 &&
                !healing && !Resting && upStretchStarted<=0 && now>=shakeUntil && now>=FxShakeUntil;
        }}
        double catActionStart;int catActionKind;
        public double EarTurn;
        void CatIdle(Pose p,double now) {
            if(upStretchStarted>0 || now-breakReturnAt<240)return;
            bool forced=catActionStart>0 && now-catActionStart<6000;
            if(!inputPose || heldKeys.Count>0 || UsingMouse || (!forced && (now-lastInputAt<15000 || Level>=.65)))return;
            double phase=forced?(now-catActionStart)/1000:((now-lastInputAt-15000)%60000)/1000;
            if(!forced && phase%12>=6)return;
            int kind=forced?catActionKind:(int)(phase/12);
            double u=phase%6, a=Math.Pow(Math.Sin(Math.PI*u/6),2);
            double breath=Math.Sin(now/1300)*.22;SwayY+=breath*.15;NodY+=breath*.12;
            if(kind==0) { // lift a paw to lick, then brush the cheek
                SmoothLeft=new Point(24+1.4*a,26-12*a+Math.Sin(u*4)*a*.45);p.lick=a>.65&&Math.Sin(u*5)>0;p.half=a>.7;
            } else if(kind==1) { // stretch forelegs forward, never lift them over the head
                SmoothLeft=new Point(24-1.2*a,26+5*a);SmoothRight=new Point(30+1.2*a,26+5*a);NodY+=a*.16;p.half=a>.5;
            } else if(kind==2) {double twitch=(u-2)/1.2;EarTurn=twitch>0&&twitch<1?-3*Math.Pow(Math.Sin(Math.PI*twitch),2):0;}
            else if(kind==3) {p.jaw=a>.55?1:0;p.blink=a>.65;NodY-=a*.12;}
            else {p.blink=a>.6;}
        }
        public class KeySpec {public string Label;public double X,Y,Width;public Geometry Top;}
        public static readonly KeySpec[] Keys=BuildKeyboard();
        static KeySpec[] BuildKeyboard() {
            var keys=new List<KeySpec>();
            AddKeyRow(keys,34.1,new[]{"ESC","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","DEL"},new[]{1.5,1.0,1,1,1,1,1,1,1,1,1,1,1,1.5});
            AddKeyRow(keys,36.3,new[]{"`","1","2","3","4","5","6","7","8","9","0","-","=","BACK"},new[]{1.0,1,1,1,1,1,1,1,1,1,1,1,1,2});
            AddKeyRow(keys,38.5,new[]{"TAB","Q","W","E","R","T","Y","U","I","O","P","[","]","\\"},new[]{1.5,1,1,1,1,1,1,1,1,1,1,1,1,1.5});
            AddKeyRow(keys,40.7,new[]{"CAPS","A","S","D","F","G","H","J","K","L",";","'","ENTER"},new[]{1.75,1,1,1,1,1,1,1,1,1,1,1,2.25});
            AddKeyRow(keys,42.9,new[]{"SHIFT","Z","X","C","V","B","N","M",",",".","/","RSHIFT","↑"},new[]{2.25,1,1,1,1,1,1,1,1,1,1,1.75,1});
            AddKeyRow(keys,45.1,new[]{"CTRL","WIN","ALT","SPACE","RALT","FN","←","↓","→"},new[]{1.25,1.25,1.25,6.0,1,1,1,1,1.25});
            return keys.ToArray();
        }
        static void AddKeyRow(List<KeySpec> keys,double y,string[] labels,double[] widths) {
            double depth=1-(y-34.1)/11, scale=.88+.12*depth;
            double x=13;for(int i=0;i<labels.Length;i++){
                double w=widths[i]*1.95, pw=(w-.22)*scale;
                double px=27.6-(x+(w-.22)/2-27.6)*scale-pw/2, py=35.9+depth*11*.86;
                var shape=new StreamGeometry();using(var g=shape.Open()){g.BeginFigure(new Point(px+.09,py),true,true);g.LineTo(new Point(px+pw-.09,py),true,false);g.LineTo(new Point(px+pw+.02,py+1.42),true,false);g.LineTo(new Point(px-.02,py+1.42),true,false);}shape.Freeze();
                keys.Add(new KeySpec{Label=labels[i],X=px,Y=py,Width=pw,Top=shape});x+=w;
            }
        }
        int leftSlot = SlotFor("F"), rightSlot = SlotFor("J");
        public static Point KeyPosition(int slot) {KeySpec key=Keys[Math.Max(0,Math.Min(Keys.Length-1,slot))];return new Point(key.X+key.Width/2-.5,key.Y-10);}
        public static int SlotFor(string label) {for(int i=0;i<Keys.Length;i++)if(Keys[i].Label==label)return i;return 0;}
        public double KeyDepth(int slot) {
            double n=Now(),depth=Math.Max(slot==leftSlot?PressDepth(StrokeAge(false,n)):0,slot==rightSlot?PressDepth(StrokeAge(true,n)):0);
            KeyPress press=keyVisuals[slot];
            if(press!=null)depth=Math.Max(depth,PressDepth(HeldAge((n-press.StartedAt)/press.Speed,press,press.StartedAt,press.Speed,n)));
            return depth;
        }
        public static double PressDepth(double age)
        {
            if (age < 130 || age > 330) return 0;
            if (age < 170) return .5-.5*Math.Cos(Math.PI*(age-130)/40);
            return .5+.5*Math.Cos(Math.PI*(age-170)/160);
        }
        static int PressY(double age) { return Rnd(PressDepth(age)); }
        void AimPaw(Pose p, bool right, double age, int slot)
        {
            Point point=PawPosition(right,age,slot);
            if(right){p.prx=Rnd(point.X);p.pry=Rnd(point.Y);}else{p.plx=Rnd(point.X);p.ply=Rnd(point.Y);}
        }
        bool CanInput { get { return InputSync && CanAnimate; } }
        bool CanAnimate { get { return Active && !Away && !Tumbling && !previewing &&
            !Resting && Now() >= RestUntil && catMode == "seat" && trSteps == null && (Scene == "work" || Scene == "overtime"); } }
        public void InputKey(string label = "•", bool floatKey = true) {QueueStroke(label,floatKey,null);}
        void QueueStroke(string label,bool floatKey,KeyPress press)
        {
            double n=Now();if(!CanInput)return;FinishUpStretch(n);catActionStart=0;if(KeyPosition(SlotFor(label)).X<27)lastLeftReceived=n;
            if(lastReceived>0)keyInterval=.65*keyInterval+.35*Math.Min(500,n-lastReceived);
            lastReceived=n;
            if(pendingKeys.Count==64)pendingKeys.Dequeue();
            pendingKeys.Enqueue(new PendingKey{Label=label,At=n,Float=floatKey,Press=press});
            ProcessTyping(n);
        }
        public void InputMouse(int dx, int dy, bool click)
        {
            if (!CanInput) return;
            double n = Now();FinishUpStretch(n);catActionStart=0; InputMouseAt = lastInputAt = n;
            InputMX = pointerSet?pointer.X*1.5:Math.Max(-1.5,Math.Min(1.5,InputMX+dx*.025));
            InputMY = pointerSet?pointer.Y*.7:Math.Max(-.7,Math.Min(.7,InputMY+dy*.015));
            if (click) InputClickAt = n;
            actName = null; nextAction = n + 2500;
        }
        static double Stroke(double age)
        {
            if(age<0 || age>130)return 0;
            if(age<70)return -6*(.5-.5*Math.Cos(Math.PI*age/70));
            return -6*(.5+.5*Math.Cos(Math.PI*(age-70)/60));
        }
        Pose BasePose(double t)
        {
            double n = Now();
            inputPose = CanAnimate && actName == null;
            Pose p = new Pose { plx = 24, ply = 26, prx = 30, pry = 26 };
            if (!inputPose) { UpdateSmooth(n); return p; }
            AimPaw(p,false,StrokeAge(false,n),leftSlot); AimPaw(p,true,StrokeAge(true,n),rightSlot);
            p.look=0;
            UpdateSmooth(n);
            CatIdle(p,n);
            return p;
        }
        void DrawInputDesk(Layer g)
        {
            double n = Now();
            int mx = 12 + (inputPose ? Rnd(InputMX) : 0), my = 24 + (inputPose ? Rnd(InputMY) : 0);
            g.R(10, 25, 5, 2, "#514957");
            g.R(mx, my, 3, 2, "#eee9dd"); g.P(mx+1, my-1, "#eee9dd");
            g.P(mx+1, my, inputPose && n-InputClickAt < 130 ? "#ff4900" : "#77717b");
        }

        static void DrawTypingPaw(Layer g,int x,int y,string paw,string sleeve)
        {
            // Short forearm and outlined round paw stay above the keyboard layer.
            g.L(x,y-5,x,y-2,sleeve,2);
            g.R(x-1,y-2,4,2,"#493b34");g.R(x,y-3,2,4,"#493b34");
            g.R(x,y-2,2,3,paw);g.R(x-1,y-1,4,1,paw);
            g.P(x,y-2,"#fff3df");
        }
        void DrawInputKeys(Layer g)
        {
            double n=Now(); g.R(13,27,30,10,"#302d36");g.R(14,27,28,9,"#706b71");
            if(inputPose)return; // Continuous key travel is painted with the smooth paws.
            for(int slot=0;slot<33;slot++) {
                Point p=KeyPosition(slot); double age=slot==leftSlot?n-InputLeftAt:slot==rightSlot?n-InputRightAt:10000;
                int d=inputPose?PressY(age):0;int x=Rnd(p.X),y=Rnd(p.Y);
                g.R(x,y+1,2,2,"#49434c");
                g.R(x,y+d,2,2,d>0?"#ff4900":"#f5ede1");
                if(d==0)g.P(x,y,"#ffffff");
            }
        }

        void DrawScene(Layer g, double t, bool mugOnDesk, bool dead, bool monOff)
        {
            for (int x = 19; x < 40; x++) g.P(x, 42, "rgba(65,45,30,.18)");
            g.OY = 10; DrawInputDesk(g); g.OY = 0;
        }

        void DrawFlesh(Layer g, Pose p, CatDef k, double t)
        {
            g.Clear(); g.OY = -6;
            int by = p.bob;
            double[][] tp = TailPts(t, true);
            if (k.tail == "puff") { g.R(33, 32, 3, 3, k.tailC); g.P(34, 31, k.tailC); g.P(36, 33, k.tailC); }
            else if (k.tail == "fin")
            {
                int w = (int)Math.Round(Math.Sin(t * 3), MidpointRounding.AwayFromZero);
                g.L(33, 34, 37, 33, k.fur, 2); g.R(38, 30 + w, 1, 3, k.fur); g.R(38, 33, 1, 3 - w, k.fur); g.P(39, 29 + w, k.fur); g.P(39, 35, k.fur); g.P(37, 34, k.furS);
            }
            else
            {
                for (int i = 1; i < tp.Length; i++) g.L(tp[i - 1][0], tp[i - 1][1], tp[i][0], tp[i][1], k.fur, k.tailW);
                if (k.stripe != null) { g.P(35, 35, k.stripe); g.P(38, 33, k.stripe); g.P(Math.Round(tp[3][0], MidpointRounding.AwayFromZero), 31, k.stripe); }
                if (k.tail == "croc") { g.P(34, 33, k.scale); g.P(36, 34, k.scale); g.P(38, 32, k.scale); g.P(38, 30, k.scale); }
                if (k.tip != null) { g.P(Math.Round(tp[4][0], MidpointRounding.AwayFromZero), 30, k.tip); if (k.tailW >= 3) g.P(Math.Round(tp[4][0], MidpointRounding.AwayFromZero) + 1, 30, k.tip); }
            }
            g.OY = 0;
            g.R(19, 23, 17, 7, k.suit); g.R(18, 25, 19, 4, k.suit);
            g.R(20, 27, 2, 3, k.suitS); g.R(33, 27, 2, 3, k.suitS);
            g.R(21, 30, 5, 2, k.paw); g.R(29, 30, 5, 2, k.paw);
            g.R(23, 31, 9, 1, k.suitS);
            for (int row = 0; row < 15; row++)
            {
                int half = row < 2 ? 7 : row < 4 ? 9 : row < 6 ? 11 : row < 12 ? 12 : row < 14 ? 11 : 9;
                g.R(27 - half, 15 + row + by, half * 2 + 1, 1, k.suit);
                g.P(27 - half, 15 + row + by, k.suitS);
                g.P(27 + half, 15 + row + by, k.suitS);
            }
            if (k.outfit == "suit") { g.R(26, 15 + by, 3, 4, k.shirt); g.R(27, 16 + by, 1, 1, k.tie); g.R(27, 17 + by, 1, 5, k.tie); g.P(25, 16 + by, k.suitS); g.P(29, 16 + by, k.suitS); }
            else { g.R(25, 15 + by, 5, 1, k.shirt); g.P(26, 16 + by, k.shirt); g.P(28, 16 + by, k.shirt); if (k.bow != null) { g.P(26, 16 + by, k.bow); g.P(28, 16 + by, k.bow); g.P(27, 16 + by, "#c43600"); } }
            if (k.outfit == "fur")
            {
                DrawFurBody(g, k, by);
                g.R(16, 24, 23, 5, k.fur);
                g.R(20, 22, 15, 6, k.belly); g.R(22, 28, 11, 2, k.belly);
                g.R(16, 25, 2, 3, k.furS); g.R(37, 25, 2, 3, k.furS);
                g.R(21, 30, 5, 2, k.paw); g.R(29, 30, 5, 2, k.paw);
            }
            if (!inputPose) {
            g.L(22, 17 + by, p.plx, p.ply - 1, k.suit, 2); g.L(32, 17 + by, p.prx + 1, p.pry - 1, k.suit, 2);
            g.R(p.plx, p.ply, 2, 1, k.paw); g.R(p.prx, p.pry, 2, 1, k.paw);
            }
            if (p.mug) { g.R(p.plx - 1, p.ply - 3, 3, 3, "#ff4900"); g.P(p.plx - 2, p.ply - 2, "#c43600"); }
            if (p.neck > 0) // giraffe: the neck grows up and out of the frame
            {
                int n = Rnd(p.neck);
                g.R(25, 12 + by - n, 5, n + 4, k.fur); g.R(29, 12 + by - n, 1, n + 3, k.furS); g.R(24, 12 + by - n, 1, n + 3, k.furS);
                int j = 0;
                for (int y = 13 + by - n; y < 15 + by; y += 3, j++)
                {
                    int x = 25 + (j % 2 == 1 ? 2 : 0);
                    g.R(x, y, 2, 2, k.spot ?? k.furS);
                    if (j % 3 == 1) g.P(x + (j % 2 == 1 ? -1 : 2), y + 1, k.spot ?? k.furS);
                }
                for (int y = 12 + by - n; y < 15 + by; y += 2) g.P(30, y, k.mane ?? k.spot ?? k.furS);
                Pose hp = p.Clone(); hp.bob = by - n;
                DrawCatHead(g, hp, k);
            }
            else DrawCatHead(g, p, k);
            DrawHeld(g, p, k);
        }

        // chopsticks (+ noodles) or a phone at the ear, held in the right paw
        static void DrawHeld(Layer g, Pose p, CatDef k)
        {
            int x = p.prx, y = p.pry;
            if (p.chop)
            {
                g.L(x, y, x - 3, y - 3, "#8a5f3c"); g.L(x + 1, y, x - 2, y - 4, "#a7764d");
                if (p.noodle) { g.P(x - 3, y - 2, "#f2c84b"); g.P(x - 3, y - 1, "#f2c84b"); g.P(x - 2, y - 1, "#ffe08a"); g.P(x - 3, y, "#f2c84b"); }
            }
            if (p.phone) { g.R(x, y - 3, 2, 4, "#1b1a22"); g.P(x, y - 2, "#3b4a6b"); g.R(x, y + 1, 2, 1, k.paw); }
            if (p.claw) { g.R(x - 1, y - 1, 4, 3, k.paw); g.P(x - 1, y - 2, "#ffffff"); g.P(x + 1, y - 3, "#ffffff"); g.P(x + 3, y - 2, "#ffffff"); }
            if (p.bamboo > 0)
            {
                int n = BambooLen(p.bamboo);
                for (int i = 0; i <= n; i++) { int bx = Rnd(27 + i * .5), byy = 12 + i; g.P(bx, byy, "#7fbf4a"); g.P(bx + 1, byy, i % 4 == 3 ? "#4f8f30" : "#a8dc6c"); }
                int ex = Rnd(27 + n * .5), ey = 12 + n;
                g.P(ex - 1, ey + 1, "#59a343"); g.P(ex - 2, ey + 2, "#3d7a2e"); g.P(ex + 2, ey, "#59a343"); g.P(ex + 3, ey - 1, "#3d7a2e"); g.P(ex + 2, ey + 2, "#59a343"); g.P(ex + 3, ey + 3, "#3d7a2e");
                foreach (int[] bp in BambooPaws(p.bamboo)) g.R(bp[0] - 1, bp[1], 2, 2, k.paw);
            }
            if (p.flowersOn) DrawBouquet(g, p.flx, p.fly);
        }
        static int BambooLen(double b) { return Rnd(5 + b * 11); }
        static int[][] BambooPaws(double b)
        {
            int n = BambooLen(b);
            return new[] { new[] { Rnd(27 + n * .35 * .5), 12 + Rnd(n * .35) }, new[] { Rnd(27 + n * .75 * .5) + 1, 12 + Rnd(n * .75) } };
        }
        static void DrawBouquet(Layer g, int x, int y)
        {
            g.L(x, y + 4, x - 2, y, "#3d7a2e"); g.L(x, y + 4, x, y - 1, "#59a343"); g.L(x, y + 4, x + 2, y, "#3d7a2e");
            g.R(x - 2, y - 1, 2, 2, "#ff4f7b"); g.R(x, y - 2, 2, 2, "#ffd23f"); g.R(x + 2, y - 1, 2, 2, "#ff8fb3"); g.R(x - 1, y + 1, 2, 2, "#ff4f7b"); g.R(x + 1, y, 2, 2, "#fff4c2");
            g.R(x - 1, y + 4, 3, 2, "#f4f1ea");
        }

        // heads for the other skins (same 11x9 head box as the cats, so eyes / blink / poses all line up)
        static void DrawAnimalFace(Layer g, CatDef k, int oy, int el, bool trunkUp)
        {
            string E = k.earC ?? k.fur, I = k.earIn ?? k.furS;
            if (k.mane != null)
                for (int y = 3; y < 17; y++) { int w = y < 5 || y > 14 ? 11 : y < 7 || y > 12 ? 15 : 17; g.R(Math.Floor(27.5 - w / 2.0), y + oy, w, 1, y % 3 == 0 ? k.maneL : k.mane); }
            if (k.ears == "big")
            {
                g.R(15, 6 + oy + el, 7, 9, E); g.R(16, 7 + oy + el, 5, 7, I); g.R(15, 14 + oy, 2, 2, E);
                g.R(33, 6 + oy, 7, 9, E); g.R(34, 7 + oy, 5, 7, I); g.R(38, 14 + oy, 2, 2, E);
            }
            if (k.ears == "pointy")
            {
                g.R(22, 5 + oy + el, 4, 2, E); g.R(23, 3 + oy + el, 2, 2, E); g.P(23, 2 + oy + el, k.earTip ?? E); g.P(23, 4 + oy + el, I); g.R(23, 5 + oy + el, 2, 1, I);
                g.R(29, 5 + oy, 4, 2, E); g.R(30, 3 + oy, 2, 2, E); g.P(31, 2 + oy, k.earTip ?? E); g.P(31, 4 + oy, I); g.R(30, 5 + oy, 2, 1, I);
            }
            else if (k.ears == "round")
            {
                g.R(22, 3 + oy + el, 2, 1, E); g.R(21, 4 + oy + el, 4, 3, E); g.R(22, 5 + oy + el, 2, 1, I);
                g.R(31, 3 + oy, 2, 1, E); g.R(30, 4 + oy, 4, 3, E); g.R(31, 5 + oy, 2, 1, I);
            }
            else if (k.ears == "long") { g.R(22, 0 + oy + el, 3, 7, E); g.R(23, 1 + oy + el, 1, 5, I); g.R(30, 0 + oy, 3, 7, E); g.R(31, 1 + oy, 1, 5, I); }
            else if (k.ears == "bumps") { g.R(22, 6 + oy, 4, 2, E); g.R(23, 5 + oy, 2, 1, E); g.R(29, 6 + oy, 4, 2, E); g.R(30, 5 + oy, 2, 1, E); }
            else if (k.ears == "fin") { g.P(27, 1 + oy, E); g.R(26, 2 + oy, 2, 1, E); g.R(26, 3 + oy, 3, 1, E); g.R(25, 4 + oy, 4, 1, E); g.R(25, 5 + oy, 5, 1, E); g.P(25, 4 + oy, k.furS); g.P(25, 5 + oy, k.furS); }
            else if (k.ears == "ossicones")
            {
                g.R(24, 2 + oy + el, 1, 4, k.oss); g.R(23, 1 + oy + el, 2, 2, k.ossTip); g.R(30, 2 + oy, 1, 4, k.oss); g.R(30, 1 + oy, 2, 2, k.ossTip);
                g.R(19, 7 + oy + el, 3, 2, E); g.P(20, 7 + oy + el, I); g.R(33, 7 + oy, 3, 2, E); g.P(34, 7 + oy, I);
            }
            HeadShape(g, oy, k.fur, k.shape == "maine" ? "maine" : "golden");
            switch (k.breed)
            {
                case "curl":
                    g.R(20, 9 + oy, 1, 4, k.fur); g.R(34, 9 + oy, 1, 4, k.fur); g.P(19, 11 + oy, k.fur); g.P(35, 11 + oy, k.fur); // round, fluffy cheeks
                    g.P(21, 13 + oy, k.furS); g.P(33, 13 + oy, k.furS); g.P(22, 6 + oy, k.fur); g.P(32, 6 + oy, k.fur);
                    g.R(25, 11 + oy, 5, 3, k.muzzle); g.R(24, 12 + oy, 7, 2, k.muzzle); g.R(26, 14 + oy, 3, 1, k.muzzle);
                    { // the orange forelock, curling over to one side
                        string o1 = k.pattern=="curl"?"#f2691e":k.fur, o2 = k.pattern=="curl"?"#ff9a3c":k.fur;
                        g.P(26, 4 + oy, o2); g.R(26, 5 + oy, 3, 1, o1); g.R(27, 6 + oy, 3, 1, o1); g.P(29, 7 + oy, o1); g.P(27, 5 + oy, o2);
                    }
                    if(k.pattern=="tabby") { g.R(26,6+oy,1,2,k.furS);g.R(29,6+oy,1,2,k.furS);g.R(21,10+oy,2,1,k.furS);g.R(32,10+oy,2,1,k.furS); }
                    if(k.pattern=="point") { g.R(23,7+oy,9,4,k.furS);g.R(25,11+oy,5,2,k.furS); }
                    if(k.pattern=="cow" || k.pattern=="calico") { string patch=k.pattern=="cow"?"#45434a":k.furS;g.R(22,6+oy,4,4,patch);g.R(30,6+oy,3,3,k.pattern=="cow"?patch:"#d9914d"); }
                    if(k.pattern=="tux") {g.R(27,7+oy,1,4,k.muzzle);g.R(26,9+oy,3,3,k.muzzle);}
                    break;
                case "panda": g.R(23, 8 + oy, 3, 3, k.patch); g.R(29, 8 + oy, 3, 3, k.patch); g.P(22, 9 + oy, k.patch); g.P(32, 9 + oy, k.patch); g.R(25, 11 + oy, 5, 3, k.muzzle); g.R(22, 13 + oy, 11, 1, k.furS); break;
                case "giraffe":
                    foreach (int[] q in new[] { new[] { 23, 7 }, new[] { 31, 8 }, new[] { 22, 11 }, new[] { 32, 12 }, new[] { 29, 6 } }) { g.R(q[0], q[1] + oy, 2, 1, k.spot); g.P(q[0], q[1] + 1 + oy, k.spot); }
                    g.R(24, 11 + oy, 7, 3, k.muzzle); g.P(26, 12 + oy, k.nose); g.P(28, 12 + oy, k.nose); break;
                case "croc":
                    g.R(22, 7 + oy, 11, 1, k.furS); g.P(24, 8 + oy, k.scale); g.P(30, 8 + oy, k.scale); g.P(27, 7 + oy, k.scale);
                    g.R(22, 11 + oy, 11, 3, k.muzzle); g.R(22, 11 + oy, 11, 1, k.fur); g.P(25, 11 + oy, k.nose); g.P(29, 11 + oy, k.nose);
                    g.P(23, 12 + oy, k.teeth); g.P(31, 12 + oy, k.teeth); g.R(23, 13 + oy, 9, 1, "#2f5525"); g.P(25, 13 + oy, k.teeth); g.P(29, 13 + oy, k.teeth); break;
                case "husky": g.R(22, 6 + oy, 11, 3, k.dark); g.R(23, 9 + oy, 9, 5, k.mask); g.P(24, 7 + oy, k.mask); g.P(30, 7 + oy, k.mask); g.R(27, 8 + oy, 1, 2, k.dark); g.P(22, 9 + oy, k.dark); g.P(32, 9 + oy, k.dark); break;
                case "retriever":
                    g.R(25, 11 + oy, 5, 3, k.muzzle);
                    g.R(20, 6 + oy, 3, 9, E); g.R(19, 8 + oy, 1, 6, E); g.P(21, 15 + oy, E); g.P(21, 6 + oy, k.fur);
                    g.R(32, 6 + oy, 3, 9, E); g.R(35, 8 + oy, 1, 6, E); g.P(33, 15 + oy, E); g.P(33, 6 + oy, k.fur); g.R(26, 11 + oy, 3, 1, k.nose); break;
                case "wolf": g.R(22, 7 + oy, 11, 1, k.furS); g.R(24, 11 + oy, 7, 3, k.muzzle); g.P(22, 12 + oy, k.muzzle); g.P(32, 12 + oy, k.muzzle); g.P(23, 8 + oy, k.dark); g.P(31, 8 + oy, k.dark); break;
                case "lion": g.R(25, 11 + oy, 5, 3, k.muzzle); g.R(23, 7 + oy, 9, 1, k.furS); break;
                case "tiger":
                    g.P(25, 6 + oy, k.stripe); g.P(27, 6 + oy, k.stripe); g.P(29, 6 + oy, k.stripe); g.P(27, 7 + oy, k.stripe);
                    g.R(21, 10 + oy, 2, 1, k.stripe); g.R(32, 10 + oy, 2, 1, k.stripe); g.R(22, 12 + oy, 2, 1, k.stripe); g.R(31, 12 + oy, 2, 1, k.stripe);
                    g.R(24, 11 + oy, 7, 3, k.muzzle); g.P(23, 12 + oy, k.muzzle); g.P(31, 12 + oy, k.muzzle); break;
                case "rabbit": g.R(25, 11 + oy, 5, 3, k.muzzle); g.P(27, 13 + oy, "#ffffff"); g.P(23, 11 + oy, "#f8c9d2"); g.P(31, 11 + oy, "#f8c9d2"); break;
                case "fox": g.R(21, 11 + oy, 5, 3, k.muzzle); g.R(29, 11 + oy, 5, 3, k.muzzle); g.R(25, 12 + oy, 5, 2, k.muzzle); g.R(23, 7 + oy, 9, 1, k.furS); break;
                case "elephant":
                    g.R(23, 7 + oy, 9, 1, k.furS);
                    if (trunkUp) { g.R(26, 7 + oy, 3, 5, k.fur); g.R(27, 3 + oy, 3, 4, k.fur); g.R(29, 1 + oy, 3, 3, k.fur); g.P(31, 1 + oy, k.furS); g.P(27, 9 + oy, k.furS); g.P(28, 5 + oy, k.furS); g.R(26, 12 + oy, 3, 2, "#5a1a24"); g.P(27, 13 + oy, "#ff8fa0"); }
                    else { g.R(26, 11 + oy, 3, 4, k.fur); g.R(26, 15 + oy, 3, 2, k.fur); g.R(27, 17 + oy, 3, 1, k.fur); g.P(27, 12 + oy, k.furS); g.P(27, 14 + oy, k.furS); }
                    g.P(25, 12 + oy, k.furS); g.P(29, 12 + oy, k.furS);
                    g.R(23, 13 + oy, 2, 1, k.tusk); g.P(22, 14 + oy, k.tusk); g.R(30, 13 + oy, 2, 1, k.tusk); g.P(32, 14 + oy, k.tusk); break;
                case "shark":
                    g.R(22, 11 + oy, 11, 3, k.belly); g.R(21, 9 + oy, 1, 4, k.belly); g.R(33, 9 + oy, 1, 4, k.belly);
                    g.P(22, 9 + oy, k.furS); g.P(22, 10 + oy, k.furS); g.P(32, 9 + oy, k.furS); g.P(32, 10 + oy, k.furS);
                    g.R(24, 12 + oy, 7, 1, "#3a2030"); g.P(24, 12 + oy, k.teeth); g.P(26, 12 + oy, k.teeth); g.P(28, 12 + oy, k.teeth); g.P(30, 12 + oy, k.teeth); break;
            }
        }

        // no clothes on this one: a round, fluffy body and a cream belly
        static void DrawFurBody(Layer g, CatDef k, int by)
        {
            g.R(21, 19 + by, 1, 8, k.fur); g.R(33, 19 + by, 1, 8, k.fur); g.R(22, 27 + by, 11, 3, k.fur);
            g.R(25, 17 + by, 5, 11, k.belly); g.R(24, 19 + by, 7, 7, k.belly); g.R(26, 28 + by, 3, 1, k.belly);
            g.P(22, 21 + by, k.furS); g.P(32, 21 + by, k.furS); g.P(22, 25 + by, k.furS); g.P(32, 25 + by, k.furS);
        }

        // wolf howling: head thrown back, snout to the sky, eyes squeezed shut
        void DrawHowlHead(Layer g, Pose p, CatDef k, int oy)
        {
            string F = k.fur, S = k.furS, M = k.muzzle ?? k.fur, D = "#3a1420", E = k.pupil ?? "#1d1b21";
            g.R(19, 6 + oy, 4, 2, k.earC ?? F); g.P(18, 7 + oy, k.earC ?? F); g.R(20, 7 + oy, 2, 1, k.earIn ?? S);
            g.R(22, 6 + oy, 8, 8, F); g.R(21, 7 + oy, 10, 6, F); g.R(23, 14 + oy, 6, 1, F);
            g.R(23, 11 + oy, 7, 3, M); g.R(24, 14 + oy, 4, 1, M);
            for (int i = 0; i < 6; i++) g.R(27 + i, 6 - i + oy, 3, 2, F);
            for (int i = 0; i < 5; i++) g.R(29 + i, 9 - i + oy, 2, 2, M);
            for (int i = 0; i < 4; i++) g.P(30 + i, 8 - i + oy, D);
            g.P(31, 8 + oy, "#ff8fa0");
            for (int i = 0; i < 5; i++) g.P(27 + i, 5 - i + oy, S);
            g.P(34, 1 + oy, k.nose ?? E); g.P(34, 0 + oy, k.nose ?? E); g.P(33, 0 + oy, S);
            g.P(24, 10 + oy, E); g.P(25, 9 + oy, E); g.P(26, 9 + oy, E); g.P(23, 8 + oy, k.dark ?? S);
            if (k.crown != null) { string c = k.crown; g.R(20, 4 + oy, 6, 2, c); g.P(20, 3 + oy, c); g.P(22, 2 + oy, c); g.P(22, 3 + oy, c); g.P(25, 3 + oy, c); g.P(22, 4 + oy, "#ff4900"); }
        }

        readonly Layer bigHead = new Layer();
        void DrawCatHead(Layer g, Pose p, CatDef k)
        {
            bigHead.Clear();Pose hp=p.Clone();hp.bob=0;
            DrawCatHeadCore(bigHead,hp,k);
            // Inverse sampling makes a wider, taller head without holes between pixels.
            for(int y=0;y<19;y++)for(int x=14;x<41;x++) {
                int sx=Rnd(27+(x-27)/1.4),sy=Rnd(14+(y-16)/1.25);
                if(sy<0 || sy>=Layer.H)continue;
                int i=(sy*Layer.W+sx)*4;
                if(bigHead.Px[i+3]>0)g.Blend(x+p.headX,y+p.bob+p.headBob,new Col(bigHead.Px[i],bigHead.Px[i+1],bigHead.Px[i+2],bigHead.Px[i+3]),1);
            }
        }
        void DrawCatHeadCore(Layer g, Pose p, CatDef k)
        {
            if (p.howl) { DrawHowlHead(g, p, k, p.bob); return; }
            int oy = p.bob, el = p.ear > 0 ? 1 : 0;
            if (k.breed == "maine")
            {
                g.R(23, 4 + oy + el, 3, 2, k.fur); g.P(24, 3 + oy + el, k.fur); g.P(24, 2 + oy + el, k.tuft); g.P(24, 5 + oy + el, k.ear); g.P(24, 4 + oy + el, k.ear);
                g.R(29, 4 + oy, 3, 2, k.fur); g.P(30, 3 + oy, k.fur); g.P(30, 2 + oy, k.tuft); g.P(30, 5 + oy, k.ear); g.P(30, 4 + oy, k.ear);
                g.R(21, 13 + oy, 13, 2, k.ruff); g.R(22, 15 + oy, 11, 1, k.ruff); g.P(21, 14 + oy, k.ruffS); g.P(33, 14 + oy, k.ruffS); g.P(24, 15 + oy, k.ruffS); g.P(30, 15 + oy, k.ruffS);
                HeadShape(g, oy, k.fur, "maine");
                int[][] m = { new[] { 24, 7 }, new[] { 26, 7 }, new[] { 28, 7 }, new[] { 30, 7 }, new[] { 25, 8 }, new[] { 27, 8 }, new[] { 29, 8 } };
                foreach (int[] q in m) g.P(q[0], q[1] + oy, k.stripe);
                g.P(22, 10 + oy, k.stripe); g.P(22, 12 + oy, k.stripe); g.P(32, 10 + oy, k.stripe); g.P(32, 12 + oy, k.stripe);
                g.R(25, 11 + oy, 5, 3, k.muzzle); g.R(23, 13 + oy, 9, 1, k.ruff);
            }
            else if (k.ears != null) DrawAnimalFace(g, k, oy, el, p.trunkUp);
            else
            {
                g.R(23, 5 + oy + el, 2, 1, k.tip); g.P(23, 6 + oy, k.fur); g.P(24, 5 + oy + el, k.ear);
                g.R(30, 5 + oy, 2, 1, k.tip); g.P(30, 5 + oy, k.ear);
                HeadShape(g, oy, k.fur, "golden");
                g.R(23, 6 + oy, 9, 1, k.tip); g.R(22, 7 + oy, 11, 1, k.furS); g.P(21, 9 + oy, k.furS); g.P(33, 9 + oy, k.furS);
                g.R(25, 11 + oy, 5, 3, k.muzzle); g.R(24, 13 + oy, 7, 1, k.muzzle);
            }
            if (k.bow != null) { g.P(22, 5 + oy, k.bow); g.P(21, 4 + oy, k.bow); g.P(21, 6 + oy, k.bow); }
            string lid = k.lid ?? k.pupil;
            foreach (int[] eye in new[] { new[] { 24, 9 }, new[] { 30, 9 } })
            {
                int ex = eye[0] + p.look, ey = eye[1] + oy;
                if (p.blink) g.P(ex, ey + 1, lid);
                else if (p.half) { g.P(ex, ey, lid); g.P(ex, ey + 1, k.eye); }
                else if (p.happy) { g.P(ex - 1, ey + 1, lid); g.P(ex, ey, lid); g.P(ex + 1, ey + 1, lid); }
                else if (k.breed == "curl") { g.R(ex, ey, 2, 2, k.eye); g.P(ex + (eye[0] == 24 ? 1 : 0), ey + 1, k.pupil); g.P(ex + (eye[0] == 24 ? 0 : 1), ey, "#ffffff"); }
                else { g.R(ex, ey, 1, 2, k.eye); g.P(ex, ey + 1, k.pupil); }
            }
            if (k.nose != null) g.P(27, 11 + oy, k.nose);
            int mouthY = k.breed == "shark" || k.breed == "croc" ? 13 : 12;
            if (k.breed != "elephant" && (p.jaw > 0 || p.lick)) { g.P(27, mouthY + oy, "#c2455a"); if (p.lick) g.P(27, mouthY + 1 + oy, "#ff8fa0"); }
            if (p.roar) // huge open mouth with fangs, angry brows
            {
                string D = "#5a1a24";
                g.R(24, 11 + oy, 7, 3, D); g.P(24, 11 + oy, "#ffffff"); g.P(30, 11 + oy, "#ffffff"); g.P(25, 13 + oy, "#ffffff"); g.P(29, 13 + oy, "#ffffff"); g.P(27, 13 + oy, "#ff8fa0"); g.P(26, 13 + oy, "#ff8fa0");
                g.R(23, 8 + oy, 2, 1, k.stripe ?? k.furS); g.R(30, 8 + oy, 2, 1, k.stripe ?? k.furS);
            }
            if (p.angry)
            {
                string B = "#24170f";
                g.P(22, 7 + oy, B); g.P(23, 7 + oy, B); g.P(24, 8 + oy, B); g.P(25, 8 + oy, B); g.P(29, 8 + oy, B); g.P(30, 8 + oy, B); g.P(31, 7 + oy, B); g.P(32, 7 + oy, B);
                if (p.hiss) { g.R(25, 12 + oy, 5, 2, "#5a1a24"); g.P(25, 12 + oy, "#ffffff"); g.P(29, 12 + oy, "#ffffff"); g.P(27, 13 + oy, "#ff8fa0"); }
            }
            if (p.blush) { g.R(22, 11 + oy, 2, 2, "#ff7d93"); g.R(31, 11 + oy, 2, 2, "#ff7d93"); g.P(22, 11 + oy, "#ffb0bf"); g.P(31, 11 + oy, "#ffb0bf"); }
            if (p.slap) { string c = "#e8455a"; g.P(24, 9 + oy, c); g.P(23, 8 + oy, c); g.P(22, 9 + oy, c); g.P(21, 10 + oy, c); g.R(22, 10 + oy, 3, 2, c); g.P(25, 11 + oy, c); }
            if (p.hat) { g.R(20, 4 + oy, 15, 1, "#16141a"); g.R(22, 3 + oy, 11, 1, "#16141a"); g.R(23, 0 + oy, 9, 3, "#1f1c24"); g.R(23, 2 + oy, 9, 1, "#f4f1ea"); g.P(24, 0 + oy, "#2e2a35"); }
            if (p.mouth) // calling out: mouth wide open
            {
                string D = "#5a1a24", T = "#ff8fa0", Wt = "#ffffff";
                if (k.breed == "lion" || k.breed == "tiger") { g.R(25, 12 + oy, 5, 2, D); g.P(25, 12 + oy, Wt); g.P(29, 12 + oy, Wt); g.P(27, 13 + oy, T); }
                else if (k.breed == "shark") { g.R(23, 12 + oy, 9, 2, "#3a2030"); for (int x = 23; x < 32; x += 2) { g.P(x, 12 + oy, Wt); g.P(x + 1, 13 + oy, Wt); } }
                else if (k.breed == "croc") { g.R(22, 13 + oy, 11, 2, "#2f5525"); for (int x = 23; x < 32; x += 2) g.P(x, 13 + oy, Wt); g.P(27, 14 + oy, T); }
                else if (k.breed == "elephant") g.R(24, 13 + oy, 2, 1, D);
                else { g.R(26, 12 + oy, 3, 2, D); g.P(27, 13 + oy, T); }
            }
            if (k.crown != null)
            {
                string c = k.crown;
                g.R(24, 3 + oy, 7, 2, c); g.P(24, 2 + oy, c); g.P(27, 1 + oy, c); g.P(27, 2 + oy, c); g.P(30, 2 + oy, c);
                g.P(27, 3 + oy, "#ff4900"); g.P(25, 4 + oy, "#c99a12"); g.P(29, 4 + oy, "#c99a12");
            }
            if (p.noWhisk || k.whisk == null) return;
            int wl = k.breed == "maine" ? 20 : 19;
            foreach (int wy in new[] { 10, 12 }) { g.R(wl, wy + oy, 2, 1, k.whisk); g.R(54 - wl - 1, wy + oy, 2, 1, k.whisk); }
        }

        void DrawSkel(Layer g, Pose p, CatDef k, string[] a, double t)
        {
            g.Clear(); g.OY = -6;
            string b = a[0], bs = a[1];
            int by = p.bob;
            double[][] tp = TailPts(t, false);
            for (int i = 1; i < tp.Length; i++)
            {
                g.P(Math.Round(tp[i - 1][0], MidpointRounding.AwayFromZero), Math.Round(tp[i - 1][1], MidpointRounding.AwayFromZero), b);
                g.P(Math.Round((tp[i - 1][0] + tp[i][0]) / 2, MidpointRounding.AwayFromZero), Math.Round((tp[i - 1][1] + tp[i][1]) / 2, MidpointRounding.AwayFromZero), bs);
            }
            g.OY = 0;
            g.L(24, 27, 21, 29, b); g.L(30, 27, 33, 29, b);
            g.R(21, 30, 5, 1, b); g.R(29, 30, 5, 1, b);
            g.R(24, 29, 7, 1, bs);
            g.R(27, 15 + by, 1, 13, b);
            for (int i = 0; i < 4; i++) { int y = 17 + i * 2 + by, w = 4 - (i > 2 ? 1 : 0); g.R(27 - w, y, w, 1, b); g.R(28, y, w, 1, b); g.P(27 - w, y + 1, bs); g.P(27 + w, y + 1, bs); }
            if (k.outfit == "suit") { g.R(26, 15 + by, 3, 1, k.shirt); g.R(27, 16 + by, 1, 6, k.tie); }
            else if (k.outfit != "fur") { g.R(25, 15 + by, 5, 1, k.shirt); if (k.bow != null) { g.P(26, 16 + by, k.bow); g.P(28, 16 + by, k.bow); g.P(27, 16 + by, "#c43600"); } }
            if (!inputPose) {
            g.L(22, 17 + by, p.plx, p.ply - 1, b); g.L(32, 17 + by, p.prx + 1, p.pry - 1, b);
            g.P(p.plx, p.ply, b); g.P(p.plx + 1, p.ply, bs); g.P(p.prx, p.pry, bs); g.P(p.prx + 1, p.pry, b);
            }
            if (p.mug) { g.R(p.plx - 1, p.ply - 3, 3, 3, "#ff4900"); g.P(p.plx - 2, p.ply - 2, "#c43600"); }
            int oy = by + p.headBob;
            string ears = k.ears ?? (k.breed == "maine" ? "pointy" : "round");
            if (ears == "pointy") { g.R(23, 4 + oy, 3, 2, b); g.R(29, 4 + oy, 3, 2, b); g.P(24, 3 + oy, b); g.P(30, 3 + oy, b); }
            else if (ears == "round" || ears == "floppy") { g.R(23, 5 + oy, 2, 1, b); g.R(30, 5 + oy, 2, 1, b); }
            else if (ears == "long") { g.R(23, 0 + oy, 2, 6, b); g.R(30, 0 + oy, 2, 6, b); g.P(23, 2 + oy, bs); g.P(31, 3 + oy, bs); }
            else if (ears == "fin") { g.P(27, 2 + oy, b); g.R(26, 3 + oy, 3, 1, b); g.R(25, 4 + oy, 5, 2, b); }
            else if (ears == "ossicones") { g.R(24, 2 + oy, 1, 4, b); g.R(30, 2 + oy, 1, 4, b); g.R(23, 1 + oy, 2, 1, bs); g.R(30, 1 + oy, 2, 1, bs); }
            else if (ears == "big") { g.R(17, 7 + oy, 4, 7, bs); g.R(34, 7 + oy, 4, 7, bs); }
            HeadShape(g, oy, b, k.shape ?? k.breed); g.R(23, 14 + oy, 9, 1, bs);
            if (k.tusk != null) { g.R(23, 13 + oy, 2, 1, b); g.P(22, 14 + oy, b); g.R(30, 13 + oy, 2, 1, b); g.P(32, 14 + oy, b); }
            if (k.crown != null) { g.R(24, 3 + oy, 7, 2, k.crown); g.P(24, 2 + oy, k.crown); g.P(27, 1 + oy, k.crown); g.P(30, 2 + oy, k.crown); }
            if (k.bow != null) { g.P(22, 5 + oy, k.bow); g.P(21, 4 + oy, k.bow); g.P(21, 6 + oy, k.bow); }
            int side = 0;
            foreach (int[] eye in new[] { new[] { 23, 9 }, new[] { 30, 9 } })
            {
                int ex = eye[0] + p.look, ey = eye[1] + oy;
                if (p.blink || p.happy) { g.R(ex, ey + 1, 2, 1, "#2a2224"); side++; continue; }
                g.R(ex, ey, 2, 2, "#2a2224");
                int lx = side == 0 ? ex + 1 : ex, ly = ey + 1;
                double pulse = .55 + .45 * Math.Sin(t * 4 + side);
                string halo = "rgba(255,40,40," + (.18 + .22 * pulse).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")";
                foreach (int[] d in new[] { new[] { -1, 0 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { 0, 1 } })
                {
                    int x = lx + d[0], y = ly + d[1];
                    if (!(x >= ex && x <= ex + 1 && y >= ey && y <= ey + 1)) g.P(x, y, halo);
                }
                g.P(lx, ly, pulse > .5 ? "#ff3b3b" : "#e01e1e");
                side++;
            }
            g.P(27, 11 + oy, "#2a2224");
            int jo = p.jaw > 0 || p.lick ? 1 : 0;
            g.R(25, 13 + oy + jo, 5, 1, "#2a2224"); g.P(26, 13 + oy + jo, b); g.P(28, 13 + oy + jo, b);
        }

        void DrawGrave(Layer g, double t, CatDef k)
        {
            string st = "#b9bcc6", ss = "#9497a3", sd = "#6e717c";
            g.R(22, 10, 11, 18, st); g.R(23, 9, 9, 1, st); g.R(22, 9, 2, 1, st); g.R(31, 9, 2, 1, st);
            g.R(22, 7, 3, 2, st); g.R(30, 7, 3, 2, st); g.P(23, 6, st); g.P(31, 6, st);
            g.R(32, 10, 1, 18, ss); g.R(22, 10, 1, 18, "#c9ccd5");
            string[][] letters = { new[] { "110", "101", "110", "101", "101" }, new[] { "1", "1", "1", "1", "1" }, new[] { "110", "101", "110", "100", "100" } };
            int x = 23;
            foreach (string[] L3 in letters) { for (int y = 0; y < 5; y++) for (int i = 0; i < L3[y].Length; i++) if (L3[y][i] == '1') g.P(x + i, 12 + y, sd); x += L3[0].Length + 1; }
            g.R(24, 19, 7, 1, ss); g.R(25, 21, 5, 1, ss);
            g.P(25, 24, sd); g.P(29, 24, sd); g.P(27, 25, "#f4a9b6");
            if (k.tie != null) { g.R(26, 10, 3, 1, k.shirt); g.R(27, 11, 1, 5, k.tie); }
            if (k.bow != null) { g.P(23, 9, k.bow); g.P(22, 8, k.bow); g.P(22, 10, k.bow); }
            g.R(19, 40, 17, 2, "#7a5233"); g.R(21, 39, 13, 1, "#8e6340");
            object[][] flowers = { new object[] { 21, 38, "#ff8fb3" }, new object[] { 25, 38, "#ffd23f" }, new object[] { 31, 38, "#9fd0ff" } };
            for (int i = 0; i < flowers.Length; i++)
            {
                int fx = (int)flowers[i][0], fy = (int)flowers[i][1]; string c = (string)flowers[i][2];
                g.P(fx, fy + 1, "#59a343"); g.P(fx, fy, c); if (Math.Sin(t * 2 + i) > .6) g.P(fx + 1, fy, c);
            }
            DrawGhost(g, t, 1);
        }

        void DrawGhost(Layer g, double t, int baseY)
        {
            int gy = (int)Math.Round(baseY + Math.Sin(t * 1.6) * 1.5), gx = (int)Math.Round(36 + Math.Sin(t * .9) * 2);
            g.Alpha = .85;
            g.R(gx, gy + 1, 5, 4, "#f4f8ff"); g.P(gx, gy, "#f4f8ff"); g.P(gx + 4, gy, "#f4f8ff"); g.P(gx, gy + 5, "#f4f8ff"); g.P(gx + 2, gy + 5, "#f4f8ff"); g.P(gx + 4, gy + 5, "#f4f8ff");
            g.P(gx + 1, gy + 2, "#3a3550"); g.P(gx + 3, gy + 2, "#3a3550"); g.P(gx + 2, gy + 3, "#ff9fa8");
            g.Alpha = 1;
        }

        void DrawCobwebs(Layer g, int amount)
        {
            string c = "rgba(255,255,255,.75)";
            g.L(32, 6, 37, 13, c); if (amount > 1) g.L(33, 9, 38, 15, c);
            g.L(20, 11, 23, 4, c); for (int i = 0; i < 3; i++) g.P(20 + i, 13 + i, c);
        }

        double LineAt(double lv, int x, double t)
        {
            return FLOOR - lv * (FLOOR - TOP) + Math.Round(Math.Sin(x * 1.9 + t * 2.2) * .9 + Math.Sin(x * .7 - t * 1.3) * .8, MidpointRounding.AwayFromZero);
        }

        // ---------- desk props, bed, standing / lying cat ----------
        static void DrawFront(Layer g, double t, int bowl, int phone, bool chopInPaw)
        {
            if (bowl > 0) // ramen bowl: 1 full, 2 eaten
            {
                g.R(23, 25, 9, 3, "#f4f1ea"); g.R(24, 28, 7, 1, "#d8d2c4"); g.R(22, 24, 11, 1, "#ffffff");
                g.R(23, 26, 9, 1, "#e0503c"); g.P(25, 26, "#ffffff"); g.P(28, 26, "#ffffff"); g.P(31, 26, "#ffffff");
                if (bowl == 1)
                {
                    g.R(23, 23, 9, 1, "#f2c84b"); g.P(24, 22, "#f2c84b"); g.P(27, 22, "#ffe08a"); g.P(26, 23, "#e98a7a"); g.P(29, 22, "#59a343"); g.P(30, 23, "#f7f3e6");
                    int s = (int)(Math.Floor(t * 3) % 3); g.Alpha = .55;
                    g.P(25 + s % 2, 20 - s % 2, "#ffffff"); g.P(29 - (s == 1 ? 1 : 0), 19, "#ffffff"); g.P(27, 17 + s % 2, "#ffffff"); g.Alpha = 1;
                }
                else { g.R(23, 23, 9, 1, "#c9c2b2"); g.P(26, 23, "#f2c84b"); }
                if (!chopInPaw) { g.L(30, 22, 35, 25, "#8a5f3c"); g.L(31, 22, 35, 24, "#a7764d"); }
            }
            if (phone > 0) // 2 = ringing
            {
                bool blinkOn = Math.Floor(t * 6) % 2 == 1;
                int j = phone == 2 ? (Math.Floor(t * 24) % 2 == 1 ? 1 : -1) : 0;
                g.R(34 + j, 26, 4, 2, "#1b1a22"); g.R(35 + j, 26, 2, 1, phone == 2 ? (blinkOn ? "#9fe6b0" : "#ffffff") : "#3b4a6b");
                if (phone == 2 && blinkOn) { g.P(33, 24, "#ffffff"); g.P(39, 24, "#ffffff"); g.P(32, 23, "#ffffff"); g.P(40, 23, "#ffffff"); }
            }
        }

        static void DrawBed(Layer g, double t, string state, bool ring, bool lamp, bool pull)
        {
            for (int x = 3; x < 54; x++) { g.P(x, 42, "rgba(120,80,30,.22)"); if (x > 8 && x < 48) g.P(x, 43, "rgba(120,80,30,.22)"); }
            // small window (right), pendant lamp with a pull chain over the pillow
            g.R(33, 4, 12, 10, "#3b3a45"); g.R(34, 5, 10, 8, "#8fd3ff"); g.R(34, 10, 10, 3, "#bfe6ff"); g.R(38, 5, 1, 8, "#3b3a45"); g.R(34, 8, 10, 1, "#3b3a45"); g.P(41, 6, "#fff4c2");
            if (lamp) for (int y = 11; y < 33; y++) { int w = (int)Math.Round(3 + (y - 11) * .7); g.R(14 - w, y, w * 2 + 1, 1, "rgba(255,214,120,.13)"); }
            g.R(14, 0, 1, 6, "#3b3a45"); g.R(11, 6, 7, 1, "#c43600"); g.R(10, 7, 9, 2, "#ff4900"); g.R(9, 9, 11, 1, "#c43600");
            g.R(12, 10, 5, 1, lamp ? "#fff4c2" : "#5a5560"); if (lamp) { g.P(13, 11, "#fff4c2"); g.P(15, 11, "#fff4c2"); }
            int cy = pull ? 2 : 0; g.R(20, 10, 1, 3 + cy, "#b9b4aa"); g.R(20, 13 + cy, 1, 2, "#ffd166");
            g.R(3, 19, 4, 23, "#7a5233"); g.R(3, 19, 4, 1, "#a7764d"); g.R(4, 18, 2, 1, "#a7764d");
            g.R(44, 27, 3, 15, "#7a5233"); g.R(44, 27, 3, 1, "#a7764d");
            g.R(7, 35, 37, 2, "#8a5f3c"); g.R(7, 37, 37, 1, "#6e4a2e"); g.R(8, 38, 2, 4, "#7a5233"); g.R(41, 38, 2, 4, "#7a5233");
            g.R(7, 31, 37, 4, "#f4f1ea"); g.R(7, 34, 37, 1, "#d8d2c4");
            g.R(7, 26, 11, 5, "#ffffff"); g.R(7, 30, 11, 1, "#dcd7cc"); g.P(7, 26, "#dcd7cc"); g.P(17, 26, "#dcd7cc");
            string bl = "#4f7bd6", blS = "#3a5fb0", blL = "#7fa3ec";
            if (state == "sleep") { /* the cat + its blanket are drawn by DrawLying */ }
            else if (state == "messy")
            {
                g.R(32, 28, 12, 4, bl); g.R(32, 28, 12, 1, blL); g.R(30, 30, 3, 2, bl); g.P(35, 30, blS); g.P(39, 30, blS); g.P(42, 29, blS);
            }
            else
            {
                g.R(17, 29, 27, 3, bl); g.R(17, 29, 27, 1, blL); for (int x = 20; x < 43; x += 4) g.P(x, 31, blS);
            }
            g.R(48, 32, 8, 10, "#8a5f3c"); g.R(48, 32, 8, 1, "#a7764d"); g.R(49, 36, 6, 1, "#6e4a2e"); g.P(52, 34, "#e0cfae");
            int j = ring ? (Math.Floor(t * 20) % 2 == 1 ? 1 : -1) : 0;
            g.R(49 + j, 27, 6, 5, "#ff4900"); g.R(50 + j, 28, 4, 3, "#fff4e6"); g.P(52 + j, 29, "#1b1a22"); g.P(52 + j, 28, "#1b1a22"); g.P(53 + j, 29, "#1b1a22");
            g.P(49 + j, 26, "#ffd166"); g.P(54 + j, 26, "#ffd166"); g.P(49 + j, 32, "#3b3a45"); g.P(54 + j, 32, "#3b3a45");
            if (ring && Math.Floor(t * 8) % 2 == 1) { g.P(47, 26, "#ffffff"); g.P(46, 25, "#ffffff"); g.P(56, 26, "#ffffff"); g.P(57, 25, "#ffffff"); g.P(52, 24, "#ffffff"); }
        }

        void DrawStand(Layer g, double x, StandOpts o, double t)
        {
            CatDef k = CatDef.All[o.skin != null && CatDef.All.ContainsKey(o.skin) ? o.skin : Gender];
            int sx = g.OX, sy = g.OY; g.OX += Rnd(x) - 27; g.OY += o.y;
            int st = o.step, by = st != 0 ? -1 : 0;
            double s = Math.Sin(t * 5);
            if (k.tail == "puff") g.R(31, 24, 3, 3, k.tailC);
            else if (k.tail == "fin") { g.L(31, 26, 34, 25, k.fur, 2); g.R(35, 22 + Rnd(s), 1, 6, k.fur); g.P(36, 21 + Rnd(s), k.fur); g.P(36, 27, k.fur); }
            else
            {
                g.L(31, 26, 35, 24, k.fur, k.tailW); g.L(35, 24, 36 + s, 20, k.fur, k.tailW);
                if (k.tip != null) g.P(Rnd(36 + s), 20, k.tip);
                if (k.stripe != null) g.P(34, 24, k.stripe);
            }
            int lyL = st == 1 ? -2 : 0, lyR = st == -1 ? -2 : 0;
            if (o.moon == 0 || o.moon == 1) // moonwalk: one leg straight & flat, sliding back; the other knee bent, up on its toe (white socks)
            {
                if (o.moon == 0) { MoonFlat(g, k, 24); MoonBent(g, k, 29); } else { MoonBent(g, k, 24); MoonFlat(g, k, 29); }
            }
            else
            {
                if (o.kick) { g.L(24, 27, 19, 33, k.leg, 2); g.R(17, 33, 3, 2, k.shoe); }
                else { g.R(24, 27, 2, 12 + lyL, k.leg); g.R(23, 39 + lyL, 3, 2, k.shoe); }
                g.R(29, 27, 2, 12 + lyR, k.leg); g.R(29, 39 + lyR, 3, 2, k.shoe);
            }
            if (k.outfit == "dress") { g.R(22, 26 + by, 11, 3, k.suit); g.R(21, 29 + by, 13, 1, k.suitS); }
            g.R(22, 15 + by, 11, 12, k.suit); g.R(22, 15 + by, 1, 12, k.suitS); g.R(32, 15 + by, 1, 12, k.suitS);
            if (k.outfit == "suit") { g.R(26, 15 + by, 3, 4, k.shirt); g.R(27, 16 + by, 1, 1, k.tie); g.R(27, 17 + by, 1, 5, k.tie); g.P(25, 16 + by, k.suitS); g.P(29, 16 + by, k.suitS); }
            else { g.R(25, 15 + by, 5, 1, k.shirt); g.P(26, 16 + by, k.shirt); g.P(28, 16 + by, k.shirt); if (k.bow != null) { g.P(26, 16 + by, k.bow); g.P(28, 16 + by, k.bow); g.P(27, 16 + by, "#c43600"); } }
            if (k.outfit == "fur") DrawFurBody(g, k, by);
            int plx = 19, ply = 25 - (st == -1 ? 1 : 0) + by, prx = 34, pry = 25 - (st == 1 ? 1 : 0) + by;
            if (o.arms == "up") { plx = 19; ply = 4; prx = 35; pry = 4; }
            if (o.arms == "wave") { prx = 36; pry = Math.Floor(t * 6) % 2 == 1 ? 5 : 7; }
            if (o.phone) { prx = 33; pry = 12 + by; }
            if (o.arms == "pull") { plx = 17; ply = o.pulled ? 15 : 13; }
            if (o.arms == "cheek") { plx = 22; ply = 12 + by; }
            if (o.arms == "offer") { plx = 24; ply = 19 + by; prx = 30; pry = 19 + by; }
            if (o.arms == "hat") { prx = 33; pry = 3 + by; }
            if (o.arms == "point") { prx = 37; pry = 6 + by; plx = 19; ply = 27 + by; }
            if (o.arms == "hips") { plx = 21; ply = 23 + by; prx = 33; pry = 23 + by; }
            if (o.phone) { prx = 33; pry = 12 + by; }
            g.L(22, 17 + by, plx + 1, ply - 1, k.suit, 2); g.L(32, 17 + by, prx, pry - 1, k.suit, 2);
            g.R(plx, ply, 2, 1, o.glove ? "#ffffff" : k.paw); g.R(prx, pry, 2, 1, k.paw);
            if (o.glove) { g.P(plx, ply - 1, "#ffffff"); g.P(plx + 1, ply - 1, "#e8e4dc"); }
            if (o.bag) { g.R(plx - 2, ply + 1, 5, 5, "#7a5233"); g.R(plx - 1, ply, 3, 1, "#4e3524"); g.R(plx - 2, ply + 2, 5, 1, "#8a6342"); }
            DrawCatHead(g, new Pose { bob = by, look = o.look, blink = o.blink, happy = o.happy, jaw = o.jaw, half = o.half, blush = o.blush, slap = o.slap, hat = o.hat }, k);
            if (o.flowers) DrawBouquet(g, 27, 17 + by);
            if (o.phone) { g.R(34, 8 + by, 2, 5, "#1b1a22"); g.P(34, 9 + by, "#3b4a6b"); }
            if (o.sweat) { g.P(33, 7 + by, "#9fd0ff"); g.P(33, 8 + by, "#9fd0ff"); }
            g.OX = sx; g.OY = sy;
        }

        static void MoonFlat(Layer g, CatDef k, int x) { g.R(x, 27, 2, 10, k.leg); g.R(x, 37, 2, 2, "#f4f1ea"); g.R(x - 1, 39, 4, 2, k.shoe); }
        static void MoonBent(Layer g, CatDef k, int x)
        {
            g.R(x, 27, 2, 5, k.leg); g.R(x + 1, 31, 2, 2, k.leg); g.R(x + 2, 33, 2, 3, k.leg); g.R(x + 2, 36, 2, 2, "#f4f1ea");
            g.R(x + 2, 38, 2, 1, k.shoe); g.R(x + 3, 39, 2, 1, k.shoe); g.P(x + 5, 40, k.shoe); g.R(x + 3, 40, 2, 1, k.shoe);
        }

        // cat asleep with its back to us: back of the head on the pillow, a body-shaped lump under the blanket
        // back of the head when lying on its side (only the upper ear shows, pointing to the headboard) — see Hugh's sketch
        static readonly Dictionary<string, string[]> BACK_HEAD = new Dictionary<string, string[]> {
            { "maine", new[] { ".K...........", ".FK..........", ".FFK.........", ".FFFF........", "FFFFFFFF.....", "FFFFFFFFFF...", "FTTFFFFFFFF..", "FFFFFTTFFFFS.", "FFFFFFFFFFSS.", ".FTTFFFFFSSS.", "..FFFFFFSSS..", "...FFFFSS...." } },
            { "golden", new[] { ".P...........", ".PP..........", ".FFP.........", ".FFFF........", "PFFFFFFF.....", "PFFFFFFFFF...", "PFFFFFFFFFF..", "FFFFFFFFFFFS.", "FFFFFFFFFFSS.", ".FFFFFFFFSSS.", "..FFFFFFSSS..", "...FFFFSS...." } },
        };
        static readonly string[] BACK_BASE = { "FFFFFFFF.....", "FFFFFFFFFF...", "FTTFFFFFFFF..", "FFFFFTTFFFFS.", "FFFFFFFFFFSS.", ".FTTFFFFFSSS.", "..FFFFFFSSS..", "...FFFFSS...." };
        static readonly Dictionary<string, string[]> BACK_EARS = new Dictionary<string, string[]> {
            { "pointy", new[] { ".K...........", ".EK..........", ".EEK.........", ".EEEE........" } },
            { "round", new[] { ".............", ".EE..........", "EEEE.........", "EEEE........." } },
            { "long", new[] { "EE...........", ".EE..........", "..EE.........", "..EEE........" } },
            { "floppy", new[] { ".............", ".............", ".............", "............." } },
            { "bumps", new[] { ".............", ".............", ".............", ".EE.........." } },
            { "fin", new[] { "....E........", "....EE.......", "...EEE.......", "...EEEE......" } },
            { "ossicones", new[] { "K............", "E...K........", "E...E........", ".EE.E........" } },
            { "big", new[] { ".............", "EEEEE........", "EEEEEE.......", "EEEEEE......." } },
        };
        void DrawLyingHead(Layer g, CatDef k, int ear)
        {
            Dictionary<char, string> pal = new Dictionary<char, string>();
            pal['F'] = k.fur; pal['S'] = k.furS ?? k.fur; pal['T'] = k.stripe ?? k.furS; pal['K'] = k.tuft ?? k.tip ?? k.furS; pal['P'] = k.tip ?? k.furS;
            List<string> rows;
            if (BACK_HEAD.ContainsKey(k.breed)) rows = new List<string>(BACK_HEAD[k.breed]);
            else
            {
                string[] top = BACK_EARS.ContainsKey(k.ears ?? "") ? BACK_EARS[k.ears] : BACK_EARS["round"];
                rows = new List<string>(top); rows.AddRange(BACK_BASE);
                if (k.ears == "floppy" || k.ears == "big")
                    for (int y = 4; y <= 9; y++) { string r = rows[y]; rows[y] = r.Substring(0, 1) + (y < 9 ? "EEEE" : "EEE") + r.Substring(y < 9 ? 5 : 4); }
                string stripes = k.stripe ?? k.spot ?? k.dark ?? k.scale;
                pal['E'] = k.ears == "ossicones" ? k.oss : (k.earC ?? k.fur);
                pal['K'] = k.earTip ?? k.ossTip ?? k.earC ?? k.fur;
                pal['T'] = stripes ?? k.fur;
                if (k.mane != null) { pal['F'] = k.mane; pal['S'] = "#7d4519"; pal['T'] = k.maneL; }
            }
            if (ear > 0) // ear flick
            {
                List<string> f = new List<string> { "............." };
                for (int y = 0; y < 3; y++) f.Add("." + rows[y].Substring(0, 12));
                for (int y = 4; y < rows.Count; y++) f.Add(rows[y]);
                rows = f;
            }
            for (int y = 0; y < rows.Count; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    string c;
                    if (pal.TryGetValue(rows[y][x], out c) && c != null) g.P(7 + x, 17 + y, c);
                }
            if (k.breed == "golden" && k.bow != null) { g.P(11, 20, k.bow); g.P(12, 19, k.bow); g.P(12, 21, k.bow); }
        }

        void DrawLying(Layer g, double t, BedOpts o)
        {
            CatDef k = CatDef.All[Gender];
            string bl = "#4f7bd6", blS = "#3a5fb0", blD = "#2c4a8c", blL = "#86a9ee";
            DrawLyingHead(g, k, o.ear);
            // blanket wedge: tallest at the shoulder, sloping down to the feet
            int br = Math.Sin(t * 1.6) > 0 ? 1 : 0;
            Func<int, int> top = xx => xx < 19 ? 20 : (int)Math.Round(20 + (xx - 19) * .33, MidpointRounding.AwayFromZero) - (xx < 27 ? br : 0) - (xx >= 31 && xx <= 35 ? 1 : 0);
            for (int x = 17; x < 45; x++)
            {
                int ty = top(x);
                for (int y = ty; y < 34; y++)
                {
                    string c = bl;
                    if (y == ty) c = blL; else if (y >= 31) c = blS;
                    if (y == 33) c = blD;
                    if (x >= 36 && x <= 37 && y > ty && y < ty + 3) c = blS;
                    g.P(x, y, c);
                }
            }
            for (int x = 22; x < 44; x += 5) g.P(x, 30, blS);
            for (int x = 25; x < 44; x += 5) g.P(x, top(x) + 3, "#6f93e0");
            g.R(17, 20, 2, 13, "#f4f1ea"); g.R(17, 20, 2, 1, "#ffffff"); g.R(17, 33, 2, 1, "#d8d2c4");
            double s = Math.Sin(t * (o.awake ? 5 : 1.2));
            if (k.tail == "puff") g.R(43, 27, 3, 3, k.tailC);
            else if (k.tail == "fin") { g.R(44, 24, 1, 6, k.fur); g.P(45, 23, k.fur); g.P(45, 29, k.fur); }
            else
            {
                g.L(43, 29, 45 + s * .4, 25, k.fur, k.tailW);
                if (k.tip != null) g.P(Rnd(45 + s * .4), 24, k.tip);
                if (k.stripe != null) g.P(44, 27, k.stripe);
            }
        }

        // ---------- scenes: work | lunch | nap | gone | overtime ----------
        static readonly Dictionary<string, string> LOC = new Dictionary<string, string> { { "work", "desk" }, { "lunch", "desk" }, { "overtime", "desk" }, { "nap", "bed" }, { "gone", "out" } };
        const double BED_X = 64;
        public string Scene = "work";
        string realScene = "work";
        bool demoing;
        string loc = "desk", catMode = "seat";     // loc: desk | bed | out;  catMode: seat | stand | bed | none
        double camX, fx = 27, sceneSince = Now();
        public bool Commuting {get;private set;}
        public double CommuteSide {get;private set;}
        public double CommutePhase {get;private set;}
        public double CommuteWeight {get;private set;}
        public double CommuteLean {get;private set;}
        public bool CommuteFacingRight {get;private set;}
        StandOpts fo = new StandOpts();
        BedOpts bedO = new BedOpts();
        Action<Pose, double> seatOv;
        int propBowl, propPhone;
        bool lampOn = true; double dark;
        List<Step> trSteps; int trI; double trT0; Action trEnd;
        readonly HashSet<string> trFlags = new HashSet<string>();
        readonly List<KeyValuePair<double, Action>> timed = new List<KeyValuePair<double, Action>>();

        static double Clamp(double v, double a, double b) { return Math.Max(a, Math.Min(b, v)); }
        static double Ease(double k) { return k < .5 ? 2 * k * k : 1 - Math.Pow(-2 * k + 2, 2) / 2; }
        static double Bell(double k) { return Math.Sin(Math.PI * Clamp(k, 0, 1)); }
        static int Rnd(double v) { return (int)Math.Floor(v + .5); }
        static int StepOf(double x) { int[] s = { 0, 1, 0, -1 }; return s[(int)Math.Floor(Math.Abs(x) / 2) % 4]; }
        void Later(double ms, Action f) { timed.Add(new KeyValuePair<double, Action>(Now() + ms, f)); WakeRendering(); }

        void Play(List<Step> steps, Action end) { trSteps = steps; trI = 0; trT0 = Now(); trEnd = end; trFlags.Clear(); WakeRendering(); }
        void RunTr(double now)
        {
            while (trSteps != null)
            {
                Step st = trSteps[trI];
                double k = (now - trT0) / st.D;
                if (k < 1) { st.F(Math.Max(0, k), now); return; }
                st.F(1, now); trI++; trT0 += st.D;
                if (trI >= trSteps.Count) { Action e = trEnd; trSteps = null; seatOv = null; if (e != null) e(); }
            }
        }

        Step PullStep(double d, bool on)
        {
            return new Step(d, (k, n) =>
            {
                catMode = "stand"; fx = BED_X + 30; fo = new StandOpts { arms = "pull", pulled = k > .4 && k < .75, look = -1 };
                if (k > .5 && trFlags.Add("click")) { lampOn = on; Snd("lamp_click"); }
            });
        }
        Step StandForWalk() {
            Point left=SmoothLeft,right=SmoothRight;
            return new Step(500,(k,n)=>{
                catMode="stand";fx=27;CommuteSide=Ease5(k);CommuteWeight=0;
                SmoothLeft=Mix(left,new Point(24,26),Ease5(k));SmoothRight=Mix(right,new Point(30,26),Ease5(k));
            });
        }
        Step SitStep() { return new Step(650, (k, n) => {
            catMode="stand";CommuteSide=1-Ease5(k);CommuteWeight=0;
            SmoothLeft=new Point(24,26);SmoothRight=new Point(30,26);
        }); }
        Step StretchSeat(double d)
        {
            return new Step(d, (k, n) =>
            {
                catMode = "seat"; double a = Bell(k);
                seatOv = (p, nn) => { p.plx = Rnd(24 - 5 * a); p.ply = Rnd(26 - 22 * a); p.prx = Rnd(30 + 5 * a); p.pry = Rnd(26 - 22 * a); p.bob = -Rnd(a); p.jaw = a > .6 ? 1 : 0; p.happy = a > .6; };
            });
        }
        Step Walk(double d, double x0, double x1, StandOpts o, Func<double, double> cam)
        {
            return new Step(d, (k, n) =>
            {
                catMode = "stand"; fx = x0 + (x1 - x0) * Ease5(k);
                CommuteSide=1;CommuteFacingRight=x1>=x0;
                CommutePhase=Math.Abs(fx-x0)*Math.PI*2/16;
                CommuteWeight=Ease5(k/.12)*(1-Ease5((k-.82)/.18));
                StandOpts w = o != null ? o.Clone() : new StandOpts();
                w.step = StepOf(fx); w.look = Math.Sign(x1 - x0); fo = w;
                if (cam != null) camX = cam(k);
            });
        }
        List<Step> SighSteps()
        {
            return new List<Step> { new Step(2800, (k, n) =>
            {
                catMode = "seat"; double kk = k;
                seatOv = (p, nn) => { p.bob = 1; p.half = true; p.look = 0; p.plx = 24; p.ply = 27; p.prx = 30; p.pry = 27; p.jaw = kk > .15 && kk < .55 ? 1 : 0; };
                if (k > .15 && trFlags.Add("sighed")) { Burst("sigh", 3); Snd("cat_sigh"); SayIf("唉……", "又要加班了", 3200); }
            }) };
        }
        List<Step> PhoneCall(bool pickUp)
        {
            List<Step> st = new List<Step>();
            if (pickUp)
            {
                st.Add(new Step(1600, (k, n) => { catMode = "seat"; propPhone = 2; if (trFlags.Add("rang")) Snd("phone_ring"); seatOv = (p, nn) => { p.look = 1; }; }));
                st.Add(new Step(500, (k, n) => { propPhone = 0; double kk = k; seatOv = (p, nn) => { p.prx = Rnd(34 - 2 * kk); p.pry = Rnd(26 - 14 * kk); p.phone = true; }; }));
            }
            st.Add(new Step(1800, (k, n) =>
            {
                catMode = "seat"; propPhone = 0;
                if (trFlags.Add("talked")) { if (pickUp) SayIf("喂？…好的老板", "今晚要加班是吧", 1700); else SayIf("嗯…嗯…知道了", null, 1700); }
                double kk = k;
                seatOv = (p, nn) => { p.prx = 32; p.pry = 12; p.phone = true; p.look = 0; p.jaw = (int)(Math.Floor(nn / 120) % 2); p.half = kk > .5; };
            }));
            st.Add(new Step(500, (k, n) =>
            {
                double kk = k;
                seatOv = (p, nn) => { p.prx = Rnd(32 + 2 * kk); p.pry = Rnd(12 + 14 * kk); p.phone = kk < .9; };
                if (k >= 1) propPhone = 1;
            }));
            st.AddRange(SighSteps());
            return st;
        }
        void LeaveDesk() { if (propBowl == 1) propBowl = 2; codeScroll = 0; }
        void ArriveDesk() { propBowl = Scene == "lunch" ? 1 : 0; if (Scene != "overtime") propPhone = 0; sceneSince = Now(); }

        void StartMove(string from, string to)
        {
            CommuteLean=to=="out"?MouseLeanAngle:0;
            propPhone=0;camX=0;Commuting=to!="bed";CommutePhase=CommuteWeight=0;CommuteFacingRight=true;
            CommuteSide=to=="out"?0:1;
            if(to=="bed") {Play(new List<Step>{new Step(1000,(k,n)=>{catMode="seat";seatOv=(q,nn)=>{q.blink=true;q.headBob=Rnd(k*2);};})},()=>{loc="bed";catMode="bed";});}
            else if(to=="out") {Play(new List<Step>{StandForWalk(),Walk(2100,27,84,null,null)},()=>{Commuting=false;loc="out";catMode="none";});}
            else {Play(new List<Step>{Walk(from=="bed"?1100:2200,from=="bed"?10:-30,27,null,null),SitStep()},()=>{Commuting=false;loc="desk";catMode="seat";ArriveDesk();StartAction("stretch");});}
            // Establish the first pose immediately, so an arriving cat cannot flash at its old position.
            RunTr(Now());
        }

        void Settle()
        {
            if (trSteps != null) return;
            string want = LOC[Scene];
            if (loc != want) { StartMove(loc, want); return; }
            // Resting scenes always keep the cat on the visible stage, even after
            // an interrupted animation left an old mode or camera offset behind.
            if(want=="bed") {Commuting=false;catMode="bed";camX=0;fx=27;return;}
            if(want=="out") {Commuting=false;catMode="none";camX=0;return;}
            if (loc != "desk") return;
            if (Scene == "lunch" && propBowl != 1)
            {
                Play(new List<Step> { new Step(700, (k, n) =>
                {
                    catMode = "seat"; double kk = k; seatOv = (p, nn) => { p.happy = kk > .3; p.look = 0; };
                    if (propBowl != 1 && k > .3) { propBowl = 1; Burst("pop", 10); Snd("cat_blip"); }
                }) }, () => { sceneSince = Now(); });
                return;
            }
            if (Scene != "lunch" && propBowl != 0) propBowl = 0;
            propPhone=0;
            if (Scene == "work" && propPhone != 0) propPhone = 0;
        }

        void ApplyScene(string sc, bool animate)
        {
            if (!LOC.ContainsKey(sc)) return;
            WakeRendering();
            Scene = sc; sceneSince = Now();
            if(sc=="gone") {Commuting=false;trSteps=null;trEnd=null;seatOv=null;actName=null;FinishUpStretch(Now());ReleaseHeldKeys();pendingKeys.Clear();FloatingKeys.Clear();camX=0;fx=27;}
            if(LOC[sc]=="bed") {
                Commuting=false;trSteps=null;trEnd=null;seatOv=null;actName=null;catActionStart=0;
                FinishUpStretch(Now());ReleaseHeldKeys();pendingKeys.Clear();FloatingKeys.Clear();
                camX=0;fx=27;InputMouseAt=0;mouseReturnAt=0;wasUsingMouse=false;
                if(animate && loc!="bed") {StartMove(loc,"bed");return;}
            }
            if (!animate)
            {
                Commuting=false;trSteps = null; seatOv = null; loc = LOC[sc];
                catMode = loc == "desk" ? "seat" : loc == "bed" ? "bed" : "none";
                camX = 0; bedO = new BedOpts();
                propBowl = sc == "lunch" ? 1 : 0; propPhone = 0;
                lampOn = loc != "bed"; dark = lampOn ? 0 : 1;
                return;
            }
            Settle();
        }
        public void InitScene(string sc) { if (!LOC.ContainsKey(sc)) return; realScene = sc; ApplyScene(sc, false); }
        public void SetScene(string sc, bool animate) { if (!LOC.ContainsKey(sc)) return; realScene = sc; if (!demoing) ApplyScene(sc, animate); }

        // menu preview: play a schedule moment, then go back to what's really going on
        public void Demo(string kind)
        {
            timed.Clear(); demoing = true;
            Action<double> back = ms => Later(ms, () => { demoing = false; ApplyScene(realScene, true); });
            if (kind == "lunch") { Notify("lunch", "", ""); ApplyScene("lunch", true); back(16000); }
            else if (kind == "sleep") { Notify("sleep", "", "13:30"); ApplyScene("nap", true); back(17000); }
            else if (kind == "wake")
            {
                if (loc != "bed") ApplyScene("nap", false);
                Later(800, () => { Notify("wake", "", ""); ApplyScene(realScene == "nap" ? "work" : realScene, true); });
                back(16000);
            }
            else if (kind == "offWork") { Notify("offWork", "", ""); ApplyScene("gone", true); back(10000); }
            else if (kind == "overtime")
            {
                ApplyScene("gone", true);
                Later(loc == "out" && trSteps == null ? 300 : 7600, () => ApplyScene("overtime", true));
                back(24000);
            }
        }

        // lunch at the desk: slurp noodles for ~10 minutes, then a food coma
        void LunchPose(Pose p, double now)
        {
            p.plx=24;p.ply=28;p.prx=30;p.pry=28;p.half=true;
            if(now-sceneSince>10*60000){p.blink=true;return;}
            double dip=.5-.5*Math.Cos((now-sceneSince)/900);p.headBob=Rnd(4*dip);p.lick=dip>.6;

        }

        // ================= 1.1: click actions, fourth-wall effects (drawn by the window), guests =================
        public class FxItem
        {
            public string type; public double t0, life, x, y, maxR, len, sx, sy;
            public List<double[]> pts; public List<List<double[]>> lines, ring; public List<double[]> shards; public byte r, g, b;
        }
        public class Guest { public string skin; public double x; public StandOpts o; }
        public readonly List<FxItem> FxList = new List<FxItem>();
        public double FxShakeUntil, FxShakeAmp = 1;
        public readonly List<Guest> Guests = new List<Guest>();
        double slapUntil, lastGroan;
        int onceCounter;
        static readonly Dictionary<string, string> ALT = new Dictionary<string, string> {
            { "act_howl", "voice_howl" }, { "act_roar_lion", "voice_roar" }, { "act_roar_tiger", "voice_tiger" }, { "act_chomp", "cat_crumble" }, { "act_glass_crack", "crack" },
            { "act_scratch", "cat_crumble" }, { "act_hiss", "voice_meow" }, { "act_slash", "act_scratch" }, { "act_bamboo", "cat_crumble" }, { "act_neck", "rise" },
            { "act_love", "chime" }, { "act_slap", "cat_blip" }, { "act_dance", "fanfare" }, { "act_moonwalk", "rise" }, { "act_shockwave", "cat_toll" } };
        static readonly HashSet<string> SELF_VOICED = new HashSet<string> { "maine", "wolf", "lion", "tiger", "shark", "elephant" };
        void Sfx(string n) { string alt; Snd(ALT.TryGetValue(n, out alt) ? n + "|" + alt : n); }
        void Shake(double ms, double amp) { FxShakeUntil = Now() + ms; FxShakeAmp = amp; }
        static int MoonOf(double x) { return (int)(Math.Floor(Math.Abs(x) / 2.5) % 2); }
        public static string DurTxt(double ms)
        {
            int m = (int)Math.Round(ms / 60000);
            if (m % 60 == 0) return m / 60 == 1 ? "一小时" : (m / 60) + " 小时";
            if (m > 60) return (m / 60) + " 小时 " + (m % 60) + " 分钟";
            return m + " 分钟";
        }

        // --- effect generators (positions in stage pixels; the window draws them over the whole widget) ---
        List<double[]> Jag(double x, double y, double a, double len, double step)
        {
            List<double[]> pts = new List<double[]> { new[] { x, y } };
            double d = 0;
            while (d < len) { double s = step * (.6 + rnd.NextDouble() * .8); a += (rnd.NextDouble() - .5) * .7; x += Math.Cos(a) * s; y += Math.Sin(a) * s; d += s; pts.Add(new[] { x, y }); }
            return pts;
        }
        void AddCrack(double cx, double cy, double size)
        {
            List<List<double[]>> rays = new List<List<double[]>>();
            int n = 8 + rnd.Next(4); double a0 = rnd.NextDouble();
            for (int i = 0; i < n; i++) { double a = (i + a0) / n * Math.PI * 2 + (rnd.NextDouble() - .5) * .5; rays.Add(Jag(cx, cy, a, size * (.55 + rnd.NextDouble() * .6), 2)); }
            List<List<double[]>> lines = new List<List<double[]>>(rays), ring = new List<List<double[]>>();
            foreach (List<double[]> pts in rays)
                for (int j = 3; j < pts.Count - 1; j += 3)
                    if (rnd.NextDouble() < .3) lines.Add(Jag(pts[j][0], pts[j][1], Math.Atan2(pts[j][1] - cy, pts[j][0] - cx) + (rnd.NextDouble() < .5 ? .8 : -.8), size * .2, 1.5));
            foreach (double fr in new[] { .22, .45 })
                for (int i = 0; i < n; i++)
                {
                    List<double[]> A = rays[i], B = rays[(i + 1) % n];
                    int ia = (int)Math.Round(fr * size / 2), ib = (int)Math.Round(fr * size / 2 * (.85 + rnd.NextDouble() * .3));
                    if (ia < A.Count && ib < B.Count && rnd.NextDouble() < (fr < .3 ? .9 : .55))
                        ring.Add(new List<double[]> { A[ia], new[] { (A[ia][0] + B[ib][0]) / 2 + (rnd.NextDouble() - .5) * 2, (A[ia][1] + B[ib][1]) / 2 + (rnd.NextDouble() - .5) * 2 }, B[ib] });
                }
            List<double[]> shards = new List<double[]>();
            for (int i = 0; i < 7; i++) shards.Add(new[] { cx + (rnd.NextDouble() - .5) * 4, cy + (rnd.NextDouble() - .5) * 4, (rnd.NextDouble() - .5) * 26, -8 - rnd.NextDouble() * 22, rnd.NextDouble() < .5 ? 0 : 1 });
            FxList.Add(new FxItem { type = "crack", t0 = Now(), life = 6000, lines = lines, ring = ring, shards = shards, x = cx, y = cy });
        }
        void AddSlashes(double x, double y) // four big red claw slashes, upper-right to lower-left, ragged edges
        {
            double dx = -.6, dy = .8, nx = .8, ny = .6;
            double[] L4 = { 36, 50, 44, 32 }, st = { 5, 0, 4, 11 };
            for (int i = 0; i < 4; i++)
            {
                double len = L4[i], sx = x + nx * i * 6.5 + dx * st[i], sy = y + ny * i * 6.5 + dy * st[i], w = 1.6 + (i == 1 || i == 2 ? .5 : 0);
                List<double[]> left = new List<double[]>(), right = new List<double[]>();
                for (int j = 0; j <= 36; j++)
                {
                    double u = j / 36.0, t = u * len, bend = Math.Sin(u * Math.PI) * 2.5, cx = sx + dx * t - nx * bend, cy = sy + dy * t - ny * bend;
                    double ww = w * Math.Pow(Math.Sin(Math.PI * Math.Min(1, u * 1.08)), .75);
                    double sl = (j % 5 == 2 && u > .1 && u < .9) ? .9 + rnd.NextDouble() * .6 : 0, sr = (j % 7 == 4 && u > .1 && u < .9) ? .7 + rnd.NextDouble() * .5 : 0;
                    left.Add(new[] { cx + nx * (ww + sl), cy + ny * (ww + sl) }); right.Add(new[] { cx - nx * (ww + sr), cy - ny * (ww + sr) });
                }
                right.Reverse(); left.AddRange(right);
                FxList.Add(new FxItem { type = "slash", t0 = Now() + i * 35, life = 5200, pts = left, sx = sx, sy = sy, len = len });
            }
        }
        void AddFx(string type, double x, double y, double life) { FxList.Add(new FxItem { type = type, t0 = Now(), life = life, x = x, y = y }); }
        void AddRing(double x, double y, double maxR) { FxList.Add(new FxItem { type = "ring", t0 = Now(), life = 900, x = x, y = y, maxR = maxR }); }
        void AddFlash(double ms, byte r, byte g, byte b) { FxList.Add(new FxItem { type = "flash", t0 = Now(), life = ms, r = r, g = g, b = b }); }
        void AddHearts(double x, double y)
        {
            for (int i = 0; i < 5; i++) parts.Add(new Part { x = x + (rnd.NextDouble() - .5) * 8, y = y, vx = (rnd.NextDouble() - .5) * 6, vy = -8 - rnd.NextDouble() * 8, g = -2, c = "#ff4f7b", life = -i * .25, max = 2, heart = true });
        }
        void Notes(double x, double y)
        {
            parts.Add(new Part { x = x + (rnd.NextDouble() - .5) * 10, y = y, vx = (rnd.NextDouble() - .5) * 8, vy = -10 - rnd.NextDouble() * 6, g = -2, c = rnd.NextDouble() < .5 ? "#ffd23f" : "#9fe6b0", max = 1.4, note = true });
        }
        void Stars(double x, double y)
        {
            for (int i = 0; i < 10; i++) { double a = i / 10.0 * Math.PI * 2; parts.Add(new Part { x = x, y = y, vx = Math.Cos(a) * 24, vy = Math.Sin(a) * 24, g = 0, c = i % 2 == 1 ? "#ffd23f" : "#ffffff", max = .45 }); }
        }

        // --- scripted steps ---
        Step SeatStep(double d, Action<Pose, double, double> fn) { return SeatStep(d, fn, -1, null); }
        Step SeatStep(double d, Action<Pose, double, double> fn, double onceAt, Action once)
        {
            string key = "once" + (onceCounter++);
            return new Step(d, (k, now) =>
            {
                catMode = "seat";
                if (once != null && k >= onceAt && trFlags.Add(key)) once();
                double kk = k;
                seatOv = (p, nn) => fn(p, kk, nn);
            });
        }
        void SetGuest(string skin, double x, StandOpts o) { Guests.Clear(); Guests.Add(new Guest { skin = skin, x = x, o = o }); }

        List<Step> ActWolf()
        {
            return new List<Step> {
                SeatStep(600, (p, k, n) => { p.bob = -Rnd(Ease(k) * 2); p.look = 0; }),
                SeatStep(2600, (p, k, n) => { p.bob = -2; p.howl = true; p.blink = true; p.plx = 24; p.ply = 26; p.prx = 30; p.pry = 26; }, 0, () => { Sfx("act_howl"); SayIf("嗷呜————", null, 2400); AddFx("arcs", 35, -1, 1800); }),
                SeatStep(500, (p, k, n) => { p.bob = -Rnd((1 - Ease(k)) * 2); }) };
        }
        List<Step> ActRoar(bool lion)
        {
            return new List<Step> {
                SeatStep(350, (p, k, n) => { p.bob = Rnd(Ease(k)); p.half = true; }),
                SeatStep(1300, (p, k, n) => { p.roar = true; p.bob = -(int)(Math.Floor(n / 70) % 2); p.half = true; p.plx = 22; p.ply = 24; p.prx = 32; p.pry = 24; },
                    0, () => { Sfx(lion ? "act_roar_lion" : "act_roar_tiger"); SayIf(lion ? "吼——！" : "嗷呜——！", null, 1600); Shake(900, 1.5); AddFx("lines", 27, 10, 1300); }),
                SeatStep(400, (p, k, n) => { p.half = true; }) };
        }
        List<Step> ActScratch() // 金渐层: white scratches on the glass
        {
            return new List<Step> {
                SeatStep(500, (p, k, n) => { p.prx = Rnd(30 + 3 * Ease(k)); p.pry = Rnd(26 - 18 * Ease(k)); p.claw = true; p.look = 1; p.half = true; }),
                SeatStep(260, (p, k, n) => { p.prx = Rnd(33 - 10 * k); p.pry = Rnd(8 + 16 * k); p.claw = true; p.happy = true; }, .3, () => { Sfx("act_scratch"); AddFx("scratch", 38, 2, 5500); }),
                SeatStep(1100, (p, k, n) => { p.happy = true; p.prx = 23; p.pry = 24; }, 0, () => SayIf(Cry + "！", "（抓花了屏幕）", 1600)) };
        }
        List<Step> ActMaine() // angry hiss, then four red claw slashes
        {
            return new List<Step> {
                SeatStep(600, (p, k, n) => { p.angry = true; p.half = true; p.hiss = k > .4; p.look = 0; p.bob = k > .4 ? 1 : 0; p.prx = Rnd(30 + 4 * Ease(k)); p.pry = Rnd(26 - 20 * Ease(k)); p.claw = true; },
                    .4, () => { Sfx("act_hiss"); Shake(200, .7); }),
                SeatStep(200, (p, k, n) => { p.angry = true; p.half = true; p.hiss = true; p.prx = Rnd(34 - 13 * k); p.pry = Rnd(6 + 18 * k); p.claw = true; },
                    .25, () => { Sfx("act_slash"); AddSlashes(50, -9); Shake(350, 1.8); }),
                SeatStep(1600, (p, k, n) => { p.angry = true; p.half = true; p.hiss = k < .4; p.prx = 22; p.pry = 24; p.look = 0; }, 0, () => SayIf("嘶——！", "（别惹本喵）", 1800)) };
        }
        List<Step> ActShark()
        {
            return new List<Step> {
                SeatStep(500, (p, k, n) => { p.mouth = true; p.bob = -1; p.look = 0; }),
                SeatStep(420, (p, k, n) => { p.mouth = true; }, 0, () => { AddFx("jaws", 0, 0, 900); Sfx("act_chomp"); }),
                SeatStep(1300, (p, k, n) => { p.happy = true; }, 0, () => { Sfx("act_glass_crack"); AddFlash(180, 235, 248, 255); Shake(500, 2); AddCrack(27, 20, 26); SayIf("咔嚓！", null, 1400); }) };
        }
        List<Step> ActElephant()
        {
            return new List<Step> {
                SeatStep(700, (p, k, n) => { p.trunkUp = k > .3; p.bob = -Rnd(Ease(k)); p.blink = k > .5; }),
                SeatStep(1600, (p, k, n) => { p.trunkUp = true; p.blink = true; p.ear = (int)(Math.Floor(k * 12) % 2); }, 0, () =>
                {
                    Sfx("act_shockwave"); AddFlash(320, 255, 248, 225); AddRing(31, 1, 70); Later(180, () => AddRing(31, 1, 70)); Shake(1100, 2.5);
                    Later(260, () => { Sfx("act_glass_crack"); AddCrack(10, 30, 22); AddCrack(46, 12, 22); }); Later(420, () => AddCrack(30, 46, 18));
                    SayIf("噗————！！", null, 1800);
                }),
                SeatStep(500, (p, k, n) => { p.trunkUp = k < .5; }) };
        }
        static void Hold(Pose p, double b) { p.bamboo = b; int[][] bp = BambooPaws(b); p.plx = bp[0][0] - 1; p.ply = bp[0][1]; p.prx = bp[1][0] - 1; p.pry = bp[1][1]; p.look = 0; }
        List<Step> ActPanda()
        {
            return new List<Step> {
                SeatStep(500, (p, k, n) => { if (k > .4) Hold(p, 1); else { p.plx = 24; p.ply = 24; p.prx = 30; p.pry = 22; } }),
                SeatStep(3800, (p, k, n) => { Hold(p, 1 - k * .85); p.jaw = (int)(Math.Floor(n / 140) % 2); p.happy = Math.Floor(n / 1200) % 2 == 0; p.half = !p.happy; if (rnd.NextDouble() < .06) Burst("nom", 1); },
                    0, () => { Sfx("act_bamboo"); SayIf("咔嚓咔嚓", null, 2600); }),
                SeatStep(700, (p, k, n) => { p.happy = true; p.jaw = (int)(Math.Floor(k * 6) % 2); }, .1, () => SayIf("嗝~", null, 900)) };
        }
        List<Step> ActGiraffe()
        {
            return new List<Step> {
                SeatStep(1000, (p, k, n) => { p.neck = Ease(k) * 22; p.look = 0; }, 0, () => Sfx("act_neck")),
                SeatStep(1400, (p, k, n) => { p.neck = 22; }, .3, () => SayIf("（上面空气真好）", null, 1200)),
                SeatStep(900, (p, k, n) => { p.neck = (1 - Ease(k)) * 22; }) };
        }
        List<Step> ActHusky() // flowers, blushing … off he goes to give them to her. Off-screen: a slap. He comes back.
        {
            return new List<Step> {
                SeatStep(500, (p, k, n) => { p.flowersOn = k > .3; p.flx = 27; p.fly = 20; p.plx = 25; p.ply = 24; p.prx = 29; p.pry = 24; p.look = 1; }),
                SeatStep(2600, (p, k, n) => { p.flowersOn = true; p.flx = 27; p.fly = 20; p.plx = 25; p.ply = 24; p.prx = 29; p.pry = 24; p.blush = true; p.look = (int)(Math.Floor(n / 900) % 2); p.happy = Math.Floor(n / 900) % 2 == 0; if (rnd.NextDouble() < .04) AddHearts(33 + rnd.NextDouble() * 6, 3); },
                    0, () => { Sfx("act_love"); SayIf("（脸红）", null, 2000); }),
                new Step(400, (k, n) => { catMode = k < .5 ? "seat" : "stand"; fx = 27; fo = new StandOpts { flowers = true, arms = "offer", blush = true, look = 1 }; if (trFlags.Add("go")) SayIf("我…我去送花！", null, 1300); }),
                new Step(2200, (k, n) => { catMode = "stand"; fx = 27 + 47 * k; fo = new StandOpts { step = StepOf(fx), flowers = true, arms = "offer", blush = true, look = 1, happy = true }; }),
                new Step(3400, (k, n) => { catMode = "none"; if (k > .55 && trFlags.Add("off")) { Sfx("act_slap"); Stars(53, 12); Shake(320, 1.6); SayIf("啪！！", null, 1100); } }),
                new Step(600, (k, n) => { catMode = "none"; }),
                new Step(3400, (k, n) => { catMode = "stand"; fx = 74 - 47 * k; fo = new StandOpts { step = StepOf(fx * .7), arms = "cheek", slap = true, half = true, sweat = true, look = -1, y = 1 }; }),
                new Step(400, (k, n) => { catMode = k < .5 ? "stand" : "seat"; slapUntil = Now() + 15000; if (trFlags.Add("s")) SayIf("……她说不要", null, 1800); }) };
        }
        // 金毛 / 兔子: the suitor walks in and gets slapped
        List<Step> ActSlapStory(string suitor, string line, bool moonIn)
        {
            bool fox = suitor == "fox";
            return new List<Step> {
                new Step(moonIn ? 1800 : 1600, (k, n) =>
                {
                    catMode = "seat"; seatOv = (p, nn) => { p.look = 1; };
                    double x = (moonIn ? 74 : 72) - (moonIn ? 27 : 25) * (moonIn ? k : Ease(k));
                    StandOpts o = moonIn ? new StandOpts { moon = MoonOf(x), hat = true, glove = true, look = 1, happy = true }
                                          : new StandOpts { step = StepOf(x), flowers = true, arms = "offer", blush = true, look = -1 };
                    SetGuest(suitor, x, o);
                    if (moonIn && trFlags.Add("mw")) Sfx("act_moonwalk");
                }),
                new Step(fox ? 800 : 900, (k, n) =>
                {
                    if (trFlags.Add("said")) { if (!fox) Sfx("act_love"); SayIf(line, null, 1000); }
                    seatOv = (p, nn) => { p.look = 1; p.half = true; };
                    SetGuest(suitor, 47, fox ? new StandOpts { hat = true, glove = true, arms = "hat", look = -1, happy = true } : new StandOpts { flowers = true, arms = "offer", blush = true, look = -1, happy = true });
                }),
                new Step(450, (k, n) =>
                {
                    double kk = k;
                    seatOv = (p, nn) => { p.prx = Rnd(30 + 11 * Ease(kk)); p.pry = Rnd(26 - 15 * Ease(kk)); p.claw = kk > .5; p.half = true; p.look = 1; };
                    if (k > .6 && trFlags.Add("hit")) { Sfx("act_slap"); Stars(43, 10); Shake(250, 1.5); AddFx("lines", 43, 10, 1300); }
                    bool hit = trFlags.Contains("hit");
                    SetGuest(suitor, 47 + (hit ? 3 : 0), fox ? new StandOpts { hat = !hit, glove = true, arms = hit ? "cheek" : "hat", slap = hit, blink = hit, look = -1 }
                                                           : new StandOpts { flowers = !hit, arms = hit ? "cheek" : "offer", slap = hit, blink = hit, look = -1 });
                }),
                new Step(1800, (k, n) =>
                {
                    if (trFlags.Add("hm")) SayIf("哼！", null, 1400);
                    seatOv = (p, nn) => { p.look = 0; p.half = true; };
                    double x = 50 + 28 * Ease(k);
                    SetGuest(suitor, x, new StandOpts { step = StepOf(x), arms = "cheek", slap = true, half = true, sweat = true, look = 1 });
                }),
                new Step(10, (k, n) => { Guests.Clear(); }) };
        }
        static readonly StandOpts[] DANCE = {
            new StandOpts { moon = 0, arms = "hat" }, new StandOpts { moon = 1, arms = "hat" }, new StandOpts { kick = true, arms = "point" },
            new StandOpts { moon = 0, arms = "hips", look = -1 }, new StandOpts { moon = 1, arms = "hips", look = -1 }, new StandOpts { toe = true, arms = "point", look = 1 },
            new StandOpts { moon = 0, arms = "hat", happy = true }, new StandOpts { moon = 1, arms = "hat", happy = true }, new StandOpts { kick = true, arms = "point", look = -1 } };
        List<Step> ActFox() // Billie-Jean-style moves, moonwalk off, a slap off-screen, back with a hand print
        {
            return new List<Step> {
                new Step(400, (k, n) => { catMode = "stand"; fx = 27; fo = new StandOpts { hat = k > .4, glove = true, look = 0 }; if (trFlags.Add("d")) { Sfx("act_dance"); Burst("heal", 8); } }),
                new Step(4200, (k, n) =>
                {
                    catMode = "stand";
                    StandOpts m = DANCE[(int)Math.Floor(k * 15) % DANCE.Length].Clone(); m.hat = true; m.glove = true; if (m.toe) m.y = -1; fo = m;
                    fx = 27 + (Math.Floor(k * 12) % 2 == 1 ? 1 : -1) * (k > .5 ? 1 : 0);
                    if (rnd.NextDouble() < .05) Notes(fx, 6);
                }),
                new Step(2600, (k, n) => { catMode = "stand"; fx = 27 - 44 * k; fo = new StandOpts { hat = true, glove = true, moon = MoonOf(fx), look = 1 }; if (trFlags.Add("m")) { Sfx("act_moonwalk"); SayIf("Hee-hee!", null, 1000); } }),
                new Step(8000, (k, n) => { catMode = "none"; if (k > .5 && trFlags.Add("off")) { Sfx("act_slap"); Stars(3, 12); Shake(320, 1.6); SayIf("啪！！", null, 1100); } }),
                new Step(600, (k, n) => { catMode = "none"; }),
                new Step(3600, (k, n) => { catMode = "stand"; fx = -16 + 43 * k; fo = new StandOpts { step = StepOf(fx * .7), arms = "cheek", slap = true, half = true, sweat = true, look = 1, y = 1 }; }),
                new Step(400, (k, n) => { catMode = k < .5 ? "stand" : "seat"; slapUntil = Now() + 15000; if (trFlags.Add("s")) SayIf("……别问", null, 1600); }) };
        }
        List<Step> Special(string g)
        {
            return new List<Step> {
                SeatStep(700,(p,k,n)=>{p.happy=true;p.plx=22;p.prx=32;p.ply=p.pry=Rnd(26-14*Ease(k));}),
                SeatStep(600,(p,k,n)=>{p.happy=true;p.plx=22;p.prx=32;p.ply=p.pry=12;p.jaw=1;}),
                SeatStep(850,(p,k,n)=>{p.blink=k<.5;p.plx=22;p.prx=32;p.ply=p.pry=Rnd(12+14*Ease(k));}) };

        }

        /// A stand-up time on the schedule (every interval): a groan if bones, a nudge if you've sat long enough.
        public void StandPing()
        {
            if (!Active || Away || previewing) return;
            double now = Now(); int mins = (int)Math.Round((now - SitStart) / 60000);
            // the clock's own groan (turning to bones, aging a stage) often lands on the same minute: don't groan twice
            if (Level >= 1) { if (now - lastGroan > 30000) Groan(lastAgeIdx); shakeUntil = now + 500; SayIf("STAND UP! " + Cry, "已经坐了 " + mins + " 分钟", 6000); }
            else if (mins >= Math.Max(1, (int)Math.Round(HourMs / 120000))) { Snd("rattle|cat_blip"); shakeUntil = now + 300; SayIf("整点啦，起来动一动 " + Cry, "已经坐了 " + mins + " 分钟", 5000); }
        }
        /// New "how long until bones": keep the cat's progress proportional to the time already sat.
        public void SetHour(double ms)
        {
            if (ms <= 0 || ms == HourMs) return;
            double now = Now();
            if (!healing && !previewing)
            {
                if (Level >= 1) { double el = now - SitStart; if (el < ms) { Level = Math.Max(0, el / ms); lastAgeIdx = 0; } }
                else Level = Math.Min(.999, Level * HourMs / ms);
            }
            HourMs = ms; Save();
        }
        /// Something inside a frame went wrong: drop whatever scripted bit was running so the cat never freezes.
        public void Recover()
        {
            Commuting=false;trSteps = null; seatOv = null; Guests.Clear(); FxList.Clear(); actName = null;
            if(LOC[Scene]=="bed"){loc="bed";camX=0;fx=27;}
            catMode = loc == "desk" ? "seat" : loc == "bed" ? "bed" : "none";
            if (Scene == "overtime") propPhone = 1; // otherwise Settle would restart the phone call (and its ring)
        }

        // ---------- one frame ----------
        public int ShakeX;
        public void Frame()
        {
            double now = Now();
            ProcessTyping(now);
            FloatingKeys.RemoveAll(k => now - k.At > 950);
            if (!CanInput) FloatingKeys.Clear();
            double dt = Math.Min(.1, Math.Max(0, (now - lastT) / 1000)); lastT = now;
            for (int qi = queuedSounds.Count - 1; qi >= 0; qi--) if (queuedSounds[qi].Key <= now) { Snd(queuedSounds[qi].Value); queuedSounds.RemoveAt(qi); }
            double t = (now % 1e7) / 1000;
            if (healing)
            {
                double k = Math.Min(1, (now - healStart) / 900);
                Level = healFrom + (healTo - healFrom) * (1 - Math.Pow(1 - k, 3));
                if (k >= 1) healing = false;
            }
            else if (Active && !Away && !Resting && Level < 1 && now >= RestUntil)
            {
                Level = Math.Min(1, Level + dt * 1000 / HourMs);
                if (Level >= 1) BecameSkeleton(now);
            }
            if (Level >= 1 && (!Active || Away)) SkelSince += dt * 1000;
            int ai = Level >= 1 ? AgeIndex(now) : 0;
            if(ai>lastAgeIdx) {lastAgeIdx=ai;SayIf("起来活动一下吧", "猫猫困得打盹了，陪它伸个懒腰吧", 6000);}
            codeScroll += dt * (!Active ? 0 : Level < 1 ? 2.2 : ai < 2 ? 1 : .25);

            // scene transitions (walking to bed, leaving, coming back) + delayed bits
            if(timed.Count>0) { var due=timed.Where(tq=>tq.Key<=now).ToList();foreach(var q in due){timed.Remove(q);q.Value();} }
            RunTr(now); if (trSteps == null) Settle();
            bool inTr = trSteps != null, atDesk = catMode == "seat" && !inTr;

            // pose + idle actions (only while working at the desk)
            if (!atDesk || !Active || Scene == "lunch") { if (actName != null && (inTr || !Active)) actName = null; }
            else if (actName == null && now > nextAction)
            {
                string[] list = Scene == "overtime" ? ACTIONS_OT : ACTIONS;
                nextAction = now + 12000 + rnd.NextDouble() * 9000;
            }
            Pose p = BasePose(t);
            if (Level >= 1 && ai >= 2) { p.plx = 24; p.ply = 26; p.prx = 30; p.pry = 26; }
            if (Math.Floor(t * 10) % 37 == 0) p.blink = true;
            if (Scene == "lunch" && catMode == "seat" && !inTr) LunchPose(p, now);
            else if (!Active && Level < 1 && catMode == "seat" && !inTr) { p.blink = true; p.plx = 24; p.ply = 26; p.prx = 30; p.pry = 26; p.bob = (int)(Math.Floor(t * .8) % 2); if (rnd.NextDouble() < .012) Burst("z", 1); }
            ApplyAction(p, now);
            if (seatOv != null) seatOv(p, now);
            if (now < slapUntil && catMode == "seat") p.slap = true;
            if (Tumbling && catMode == "seat") { p.plx = 20; p.ply = 19; p.prx = 34; p.pry = 19; p.mouth = true; p.look = 0; p.blink = false; }
            SleepPose(p,now);
            if (catMode == "bed" && !inTr && rnd.NextDouble() < .012) Burst("zbed", 1);

            CatDef k2 = CatDef.All[Gender];
            Out.Clear(); Body.Clear(); Front.Clear();
            bool deskOn = Active && (Scene == "work" || Scene == "overtime") && catMode == "seat";
            VisualPose=p;
            FxList.RemoveAll(f => now - f.t0 > f.life);
            // lights off for the nap: the room goes dim
            dark += ((lampOn ? 0 : 1) - dark) * Math.Min(1, dt * 5);
            if (dark > .01 && camX > 0) foreach (Layer ly in new[] { Out, Body, Front }) { ly.Atop = true; ly.Alpha = .55 * dark; ly.R(0, 0, W, H, "#101430"); ly.Alpha = 1; ly.Atop = false; }

            StepParts(Front, dt);
            ShakeX = now < shakeUntil ? (int)Math.Round((rnd.NextDouble() - .5) * 2) : 0;
            if (now - lastSave > 10000) { lastSave = now; Save(); }
        }
    }

    // ------------------------------------------------------------------ 1.1: the fourth-wall effects layer (cracks, slashes, shockwaves…)
    // Covers the whole widget window (never the rest of the screen). Coordinates come in stage pixels.
    public class FxView : FrameworkElement
    {
        public CatSim Sim; public FrameworkElement Stage; public Visual Root;
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        static SolidColorBrush B(string css)
        {
            SolidColorBrush b;
            if (brushes.TryGetValue(css, out b)) return b;
            Col c = Layer.C(css);
            b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(c.A * 255), (byte)c.R, (byte)c.G, (byte)c.B)); b.Freeze();
            brushes[css] = b; return b;
        }
        static Pen Pn(string css, double w) { Pen p = new Pen(B(css), w); p.Freeze(); return p; }
        static readonly Pen refreshRing=Pn("#d97757",.28),refreshMint=Pn("#a5b797",.22),refreshStar=Pn("#e1b46e",.32);
        static void FillR(DrawingContext dc, double x, double y, double w, double h, string css) { if (w > 0 && h > 0) dc.DrawRectangle(B(css), null, new Rect(x, y, w, h)); }
        static double Ease(double k) { return k < .5 ? 2 * k * k : 1 - Math.Pow(-2 * k + 2, 2) / 2; }

        public FxView() { IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            if (Sim == null || Stage == null || Root == null || Sim.FxList.Count == 0 || Stage.ActualWidth <= 0) return;
            Point o;
            try { o = Stage.TranslatePoint(new Point(0, 0), this); } catch (Exception) { return; }
            double u = Stage.ActualWidth / Layer.W, ox = o.X / u, oy = o.Y / u, W = ActualWidth / u, H = ActualHeight / u;
            double now = CatSim.Now();
            dc.PushTransform(new ScaleTransform(u, u));
            foreach (CatSim.FxItem f in Sim.FxList.ToArray())
            {
                double age = now - f.t0; if (age < 0 || age > f.life) continue;
                double k = age / f.life;
                switch (f.type)
                {
                    case "refresh":
                        {
                            // A small, bounded vector effect: no particle objects or full-window flash.
                            double wave=Math.Min(1,age/1100),ease=1-Math.Pow(1-wave,3);
                            dc.PushOpacity(.55*Math.Pow(1-wave,1.5));
                            dc.DrawEllipse(null,refreshRing,new Point(ox+f.x,oy+35),5+19*ease,1.5+5*ease);
                            dc.DrawEllipse(null,refreshMint,new Point(ox+f.x,oy+35),3+15*ease,1+4*ease);
                            dc.Pop();
                            for(int i=0;i<12;i++) {
                                double p=(age-i%3*65)/1700;if(p<0 || p>1)continue;
                                double a=i*Math.PI*2/12+.16,r=9+13*(1-Math.Pow(1-p,2));
                                double x=ox+f.x+Math.Cos(a)*r,y=oy+f.y+Math.Sin(a)*r*.65-7*p;
                                double alpha=Math.Min(1,p*9)*Math.Pow(1-p,1.4);
                                dc.PushOpacity(alpha*.8);
                                if(i%3==0) {
                                    double size=.35+.65*Math.Sin(Math.PI*p);
                                    dc.DrawLine(refreshStar,new Point(x-size,y),new Point(x+size,y));
                                    dc.DrawLine(refreshStar,new Point(x,y-size*1.3),new Point(x,y+size*1.3));
                                } else dc.DrawEllipse(B(i%2==0?"#d97757":"#a5b797"),null,new Point(x,y),.23+.14*(1-p),.23+.14*(1-p));
                                dc.Pop();
                            }
                            break;
                        }
                    case "crack":
                        {
                            double a = age < 4300 ? 1 : Math.Max(0, 1 - (age - 4300) / 1700), grow = Math.Min(1, age / 220);
                            dc.PushOpacity(a);
                            dc.DrawEllipse(B("rgba(225,242,255,.12)"), null, new Point(ox + f.x, oy + f.y), 5, 5);
                            Pen sh = Pn("rgba(8,16,30,.5)", .5), wl = Pn("rgba(240,250,255,.92)", .5), wr = Pn("rgba(205,235,255,.85)", .5);
                            foreach (List<double[]> pts in f.lines) Poly(dc, pts, sh, ox + .5, oy + .5, grow);
                            if (grow >= 1) foreach (List<double[]> pts in f.ring) Poly(dc, pts, sh, ox + .5, oy + .5, 1);
                            foreach (List<double[]> pts in f.lines) Poly(dc, pts, wl, ox, oy, grow);
                            if (grow >= 1) foreach (List<double[]> pts in f.ring) Poly(dc, pts, wr, ox, oy, 1);
                            FillR(dc, ox + f.x - 1, oy + f.y - 1, 2, 2, "#ffffff");
                            double t = age / 1000;
                            if (t < 1.3) foreach (double[] s in f.shards) FillR(dc, ox + s[0] + s[2] * t, oy + s[1] + s[3] * t + 45 * t * t, 1, .5, s[4] < .5 ? "#f2faff" : "#bfe3ff");
                            if (Math.Floor(age / 300) % 6 == 1) dc.DrawLine(Pn("#ffffff", .5), new Point(ox + f.x + 3, oy + f.y - 4), new Point(ox + f.x + 5, oy + f.y - 6));
                            dc.Pop();
                            break;
                        }
                    case "scratch":
                        {
                            double a = age < 4000 ? 1 : Math.Max(0, 1 - (age - 4000) / 1500);
                            dc.PushOpacity(a);
                            for (int i = 0; i < 4; i++)
                            {
                                double p0 = Math.Min(1, Math.Max(0, (age - i * 45) / 150)); if (p0 <= 0) continue;
                                double x0 = ox + f.x + i * 4, y0 = oy + f.y - i, len = 30 - Math.Abs(i - 1.5) * 4; int n = (int)Math.Round(len * p0);
                                for (int j = 0; j <= n; j++)
                                {
                                    double t = j / len; double x = Math.Round(x0 - t * 17 + Math.Sin(t * 3) * 1.5), y = Math.Round(y0 + t * len * .85); int w = t > .15 && t < .8 ? 2 : 1;
                                    FillR(dc, x + 1, y + 1, w, 1, "rgba(10,12,25,.45)"); FillR(dc, x, y, w, 1, "#f6fbff"); if (w == 2) FillR(dc, x + 1, y, 1, 1, "#bcdcff");
                                }
                            }
                            dc.Pop();
                            break;
                        }
                    case "slash":
                        {
                            double a = age < 3800 ? 1 : Math.Max(0, 1 - (age - 3800) / 1400), grow = Math.Min(1, age / 120);
                            dc.PushOpacity(a);
                            dc.PushClip(new RectangleGeometry(new Rect(-ox, -oy, W, Math.Max(0, oy + f.sy + (f.len * .8 + 6) * grow))));
                            dc.DrawGeometry(B("rgba(30,0,4,.6)"), null, Shape(f.pts, ox + .6, oy + .6));
                            dc.DrawGeometry(B("#e8141e"), null, Shape(f.pts, ox, oy));
                            dc.Pop(); dc.Pop();
                            break;
                        }
                    case "ring":
                        {
                            double r = Math.Max(.1, k * f.maxR);
                            dc.PushOpacity(1 - k);
                            dc.DrawEllipse(null, Pn("#fff4c2", 2), new Point(ox + f.x, oy + f.y), r, r);
                            dc.DrawEllipse(null, Pn("#ffb43a", 1), new Point(ox + f.x, oy + f.y), r * .7, r * .7);
                            dc.Pop();
                            break;
                        }
                    case "arcs":
                        for (int i = 0; i < 3; i++)
                        {
                            double kk = ((age / 600) + i / 3.0) % 1, r = 3 + kk * 12;
                            dc.PushOpacity(1 - kk);
                            List<double[]> arc = new List<double[]>();
                            for (int j = 0; j <= 10; j++) { double an = Math.PI * (1.15 + .7 * j / 10); arc.Add(new[] { f.x + Math.Cos(an) * r, f.y + Math.Sin(an) * r }); }
                            Poly(dc, arc, Pn("#dfe9ff", 1), ox, oy, 1);
                            dc.Pop();
                        }
                        break;
                    case "lines":
                        for (int w = 0; w < 2; w++)
                        {
                            double kk = k * 1.6 - w * .45; if (kk < 0 || kk > 1) continue;
                            dc.PushOpacity(1 - kk);
                            for (int i = 0; i < 11; i++)
                            {
                                double an = Math.PI * (.85 + i * .13) + w * .06, r0 = 8 + kk * 14;
                                dc.DrawLine(Pn(i % 2 == 1 ? "#ffe9a8" : "#ffffff", 1), new Point(ox + f.x + Math.Cos(an) * r0, oy + f.y + Math.Sin(an) * r0 * .8), new Point(ox + f.x + Math.Cos(an) * (r0 + 5), oy + f.y + Math.Sin(an) * (r0 + 5) * .8));
                            }
                            dc.Pop();
                        }
                        break;
                    case "flash":
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)Math.Round(.45 * (1 - k) * 255), f.r, f.g, f.b)), null, new Rect(0, 0, W, H));
                        break;
                    case "jaws": // the shark bites the glass: jaws with big teeth close in from top and bottom
                        {
                            double c = k < .35 ? Ease(k / .35) : k < .55 ? 1 : Math.Max(0, 1 - (k - .55) / .45), H2 = oy + 22; int T = 7;
                            double ty = Math.Round(H2 - (H2 + T + 2) * (1 - c)) - 1, by = Math.Round(H2 + (H - H2 + T + 2) * (1 - c)) + 1;
                            FillR(dc, 0, 0, W, ty - T, "#4a0f1a"); FillR(dc, 0, by + T, W, H, "#4a0f1a");
                            FillR(dc, 0, ty - T - 2, W, 2, "#8a2234"); FillR(dc, 0, by + T, W, 2, "#8a2234");
                            for (double x = -2; x < W; x += 8)
                                for (int j = 0; j < T; j++)
                                {
                                    double w = 8 - j - (j >> 1); string col = j < 2 ? "#ffffff" : "#e9e6dc";
                                    FillR(dc, x + (8 - w) / 2, ty - T + j, w, 1, col); FillR(dc, x + 4 + (8 - w) / 2, by + T - 1 - j, w, 1, col);
                                }
                            break;
                        }
                }
            }
            dc.Pop();
        }
        static void Poly(DrawingContext dc, List<double[]> pts, Pen pen, double ox, double oy, double frac)
        {
            int m = Math.Max(1, (int)Math.Round((pts.Count - 1) * frac));
            for (int i = 1; i <= m && i < pts.Count; i++) dc.DrawLine(pen, new Point(ox + pts[i - 1][0], oy + pts[i - 1][1]), new Point(ox + pts[i][0], oy + pts[i][1]));
        }
        static StreamGeometry Shape(List<double[]> pts, double ox, double oy)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(ox + pts[0][0], oy + pts[0][1]), true, true);
                for (int i = 1; i < pts.Count; i++) c.LineTo(new Point(ox + pts[i][0], oy + pts[i][1]), false, false);
            }
            g.Freeze(); return g;
        }
    }

    // ------------------------------------------------------------------ what moves inside the glass ball (stage pixels, seconds)
    // Dragging the window is a moving reference frame: everything inside keeps its velocity while the glass moves.
    // Seated, the cat hangs on a spring and sways; yank hard enough and it comes loose as a rigid capsule,
    // bouncing off the glass and the floor. Once it has settled it jumps back to its chair.
    // ------------------------------------------------------------------ the floating window
    public class KeyCapView : FrameworkElement
    {
        public CatSim Sim; public double Unit = 1;
        static readonly Typeface Font = new Typeface("Consolas");
        protected override void OnRender(DrawingContext dc)
        {
            if (Sim == null || Sim.FloatingKeys.Count == 0) return;
            dc.PushTransform(new ScaleTransform(Unit, Unit));
            double now = CatSim.Now();
            foreach (CatSim.FloatingKey k in Sim.FloatingKeys)
            {
                double age = (now - k.At) / 950;
                if (age < 0 || age > 1) continue;
                double x = k.X + k.Side * age * 8, y = k.Y - age * 20;
                var text = new FormattedText(k.Text, System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Font, 3.1, Brushes.Black);
                double w = Math.Max(5.5, text.Width + 2);
                dc.PushOpacity(Math.Min(1, (1-age) * 3));
                dc.PushTransform(new RotateTransform(k.Side * (age * 12 - 5), x, y));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(250,249,245)), new Pen(new SolidColorBrush(Color.FromRgb(217,119,87)), .35), new Rect(x-w/2,y-3,w,5.5),1,1);
                dc.DrawText(text, new Point(x-text.Width/2,y-2.3));
                dc.Pop(); dc.Pop();
            }
            dc.Pop();
        }
    }

    public class FluidPetView : FrameworkElement
    {
        public CatSim Sim; public BitmapSource Sprite; public double Unit=1; public bool Arms,HideDesk,HidePaws;
        public bool HandoverActor,FacingRight=true;
        public double SidePose,ArchPose,ArchGather,TailArch,WalkPhase,WalkWeight,TalkPose;
        public Point? LookOverride;
        Pen handoverNearLeg,handoverFarLeg;
        static Brush Ink(string c) {var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));b.Freeze();return b;}
        static Brush Fade(string top,string bottom) {var b=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),(Color)ColorConverter.ConvertFromString(bottom),90);b.Freeze();return b;}
        static Brush Glow(Color center,Color edge,Point origin) {
            var b=new RadialGradientBrush(center,edge){GradientOrigin=origin,Center=new Point(.5,.5),RadiusX=.5,RadiusY=.5};b.Freeze();return b;
        }
        static Color ColorOf(string s){return (Color)ColorConverter.ConvertFromString(s);}
        static Geometry Shape(string data) {var g=Geometry.Parse(data);g.Freeze();return g;}
        static Pen Line(Brush brush,double w) {var p=new Pen(brush,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};p.Freeze();return p;}
        static readonly Geometry torso=Shape("M 22,23.4 C 20.8,28 17.5,31.8 18,35.8 C 18.3,39.6 22.7,41 27.5,41 C 32.5,41 36.5,39.7 36.6,35.8 C 36.9,31.8 33.8,28 33,23.4 Z");
        static readonly Geometry ears=Shape("M 18.7,16 L 18.4,7.7 Q 18.5,6.8 19.3,7.4 L 24,12.2 M 30.5,12.2 L 35.2,7.4 Q 36,6.8 36.1,7.7 L 35.8,16 Z");
        static readonly Geometry innerEars=Shape("M 19.9,13 L 19.8,9.3 L 23,13 Z M 31.8,13 L 34.6,9.3 L 34.8,13 Z");
        static readonly Geometry leftEarClip=Shape("M 10,0 L 27.4,0 L 27.4,20 L 10,20 Z"),rightEarClip=Shape("M 27.4,0 L 44,0 L 44,20 L 27.4,20 Z");
        static readonly Geometry head=Shape("M 18,16 C 18.6,12 22,10.9 27.3,10.9 C 32.6,10.9 36.3,12.5 36.8,17 C 37.2,22.8 33.7,25.1 27.4,25.1 C 21.3,25.1 17.1,23 18,16 Z");
        static readonly Geometry eyeShape=Shape("M -3.15,0 C -3.05,-1.65 -1.85,-2.65 0,-2.65 C 1.85,-2.65 3.05,-1.55 3.15,-.05 C 3.05,1.55 1.7,2.55 0,2.55 C -1.8,2.55 -3.02,1.55 -3.15,0 Z");
        static readonly Geometry upperLid=Shape("M -3.15,0 C -3.05,-1.65 -1.85,-2.65 0,-2.65 C 1.85,-2.65 3.05,-1.55 3.15,-.05");
        static readonly Geometry closedEye=Shape("M -2.8,0 Q 0,1.2 2.8,0");
        static readonly Geometry noseShape=Shape("M 26.7,21.4 Q 27.4,21.1 28.1,21.4 Q 28.15,21.7 27.4,22 Q 26.65,21.7 26.7,21.4 Z");
        static readonly Geometry mouthShape=Shape("M 25.9,22.5 Q 26.5,23.1 27.4,22.25 Q 28.3,23.1 28.9,22.5");
        static readonly Geometry muzzle=Shape("M 23.9,21.4 Q 25.2,20 27.4,21 Q 29.5,20 31,21.4 Q 31.8,23.6 27.4,24 Q 23.3,23.6 23.9,21.4 Z");
        readonly Brush ink=Ink("#51463f"),white=Ink("#fffdf6"),pink=Ink("#dca6a0"),black=Ink("#262936"),keyTop=Fade("#fffaf0","#e5dbc9"),keyBase=Fade("#e8e6dc","#d8d4c8"),orange=Ink("#d97757");
        Brush fur,cream,shade,eye,paw,arm,softMuzzle,faceFur,eyeSocket,eyeGlass,pointMask;Pen outline,detail,tailPen,stripePen,keyMark,eyelid;
        double gazeX,gazeY,eyeTime,eyeClose,turnX,turnY;
        readonly LinearGradientBrush[] forelegs=new LinearGradientBrush[2]; readonly Pen[] forelegPens=new Pen[2];string skin;CatDef def;
        FormattedText[] keyLabels;
        DrawingGroup keyboardDrawing;
        TranslateTransform[] keyOffsets;
        GeometryDrawing[] keyFaces;
        static readonly Geometry deck=Shape("M 14,35.3 L 41.3,35.3 L 43,47.1 L 12.3,47.1 Z"),deckEdge=Shape("M 12.3,47.1 L 43,47.1 L 42.8,48.1 L 12.5,48.1 Z");
        readonly Brush deckShadow=Ink("#b0aea5");
        readonly Brush calico=Ink("#cf9154"),eyeWhite=Ink("#c6c5a9");
        readonly FormattedText sleepy=new FormattedText("z",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),3,Brushes.SlateGray);
        void Palette() {
            if(keyLabels==null){keyLabels=new FormattedText[CatSim.Keys.Length];for(int i=0;i<keyLabels.Length;i++) {
                string label=CatSim.Keys[i].Label;switch(label){case "SPACE":label="";break;case "BACK":label="Bk";break;case "ENTER":label="Enter";break;case "RSHIFT":case "SHIFT":label="Shift";break;case "CAPS":label="Caps";break;case "CTRL":label="Ctrl";break;case "RALT":case "ALT":label="Alt";break;}
                keyLabels[i]=new FormattedText(label,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),label.Length>2?.62:.78,ink);
            }}
            if(skin==Sim.Gender)return;skin=Sim.Gender;def=CatDef.All[skin];
            var coat=new LinearGradientBrush(ColorOf(def.belly),ColorOf(def.fur),90){MappingMode=BrushMappingMode.Absolute,StartPoint=new Point(27.4,12),EndPoint=new Point(27.4,41)};coat.Freeze();
            fur=coat;cream=Ink(def.belly);shade=Ink(def.furS);
            faceFur=fur;
            Color iris=ColorOf(def.eye),deep=Color.FromRgb((byte)(iris.R*.65),(byte)(iris.G*.78),(byte)(iris.B*.8));
            eye=Glow(iris,deep,new Point(.45,.85));
            eyeSocket=Glow(Color.FromArgb(32,48,36,30),Color.FromArgb(0,48,36,30),new Point(.5,.35));
            eyeGlass=Fade("#30181722","#00181722");eyelid=Line(Ink("#8052443b"),.11);
            pointMask=Glow(ColorOf(def.furS),Color.FromArgb(0,100,82,66),new Point(.5,.5));
            var mc=(Color)ColorConverter.ConvertFromString(def.muzzle);mc.A=90;softMuzzle=Glow(mc,Color.FromArgb(0,mc.R,mc.G,mc.B),new Point(.5,.5));
            paw=Ink(def.pattern=="point"?def.furS:def.paw);arm=Fade(def.fur,def.pattern=="point"?def.furS:def.paw);
            handoverNearLeg=Line(fur,3.1);handoverFarLeg=Line(shade,2.7);
            outline=Line(Ink("#6051463f"),.16);detail=Line(Ink("#b051463f"),.18);stripePen=Line(shade,.7);keyMark=Line(ink,.12);tailPen=Line(shade,1.8);
            Color root=(Color)ColorConverter.ConvertFromString(def.fur), chest=(Color)ColorConverter.ConvertFromString(def.belly), tip=(Color)ColorConverter.ConvertFromString(def.pattern=="point"?def.furS:def.paw);
            root=Color.FromRgb((byte)((root.R+chest.R)/2),(byte)((root.G+chest.G)/2),(byte)((root.B+chest.B)/2));
            Color fade=root;fade.A=0;
            for(int i=0;i<2;i++) {
                var brush=new LinearGradientBrush {MappingMode=BrushMappingMode.Absolute};
                brush.GradientStops.Add(new GradientStop(fade,0));brush.GradientStops.Add(new GradientStop(root,.32));brush.GradientStops.Add(new GradientStop(tip,1));
                forelegs[i]=brush;forelegPens[i]=new Pen(brush,3.5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            }
        }
        protected override void OnRender(DrawingContext dc) {
            if(Sim==null)return;Palette();dc.PushTransform(new ScaleTransform(Unit,Unit));
            if(HandoverActor){DrawHandover(dc,CatSim.Now());dc.Pop();return;}
            if(!Arms && Sim.Commuting) {
                // The schedule uses the same four-paw rig as coat handovers, without extra actors or timers.
                SidePose=Sim.CommuteSide;WalkPhase=Sim.CommutePhase;WalkWeight=Sim.CommuteWeight;
                FacingRight=Sim.CommuteFacingRight;ArchPose=ArchGather=TailArch=TalkPose=0;
                Point gaze=Sim.EyeTarget;
                LookOverride=new Point((FacingRight?1:-1)*SidePose*.85+gaze.X*(1-SidePose),gaze.Y*(1-SidePose));
                dc.PushTransform(new TranslateTransform(Sim.VisualX-27,0));
                dc.PushTransform(new RotateTransform(Sim.CommuteLean*(1-SidePose),27.4,40));
                DrawHandover(dc,CatSim.Now());dc.Pop();dc.Pop();dc.Pop();return;
            }
            LookOverride=null;
            if(Arms) {
                dc.PushTransform(new TranslateTransform(-Sim.VisualCamera,0));
                if(!HideDesk && Sim.VisualCamera<56)Desk(dc);
                dc.Pop();
                if(Sim.VisualMode=="seat" && !HidePaws) {
                    dc.PushTransform(new TranslateTransform(-Sim.VisualCamera,0));
                    Pose p=Sim.VisualPose;
                    Arm(dc,false,Sim.SmoothInput?Sim.SmoothLeft:new Point(p.plx,p.ply));
                    Arm(dc,true,Sim.SmoothInput?Sim.SmoothRight:new Point(p.prx,p.pry));
                    if(p.mug)dc.DrawRoundedRectangle(orange,outline,new Rect(p.plx-1,p.ply+7,3,3),.6,.6);
                    dc.Pop();
                }
            } else if(Sim.VisualMode!="none") {
                double now=CatSim.Now(), walk=Sim.VisualMode=="stand"?Math.Sin(now/130)*.45:0;
                double x=Sim.VisualMode=="seat"?-Sim.VisualCamera:Sim.VisualMode=="bed"?0:Sim.VisualX-27.5;
                dc.PushTransform(new TranslateTransform(x,walk));
                dc.PushTransform(new RotateTransform(Sim.MouseLeanAngle,27.4,40));
                if(Sim.VisualMode=="bed") {dc.PushTransform(new ScaleTransform(1,.72,27,39));}
                Tail(dc,now);
                dc.DrawGeometry(fur,outline,BodyShape());dc.DrawGeometry(cream,null,BodyEllipse(27.4,34.7,5.4,5.2));
                if(def.pattern=="cow"||def.pattern=="calico")dc.DrawGeometry(shade,null,BodyEllipse(21.2,34.8,1.5,2.5));
                dc.DrawEllipse(paw,outline,new Point(22.5,40),2,1);dc.DrawEllipse(paw,outline,new Point(32.3,40),2,1);

                Point neck=Sim.BodyPoint(27.4,24);
                dc.PushTransform(new TranslateTransform(neck.X-27.4+Math.Max(-.18,Math.Min(.18,Sim.NodX)),neck.Y-24+.8+Math.Max(-.25,Math.Min(1.1,Sim.NodY+Sim.VisualPose.headBob))));Face(dc,now);dc.Pop();
                if(Sim.VisualMode=="stand") {Arm(dc,false,new Point(24,28+walk),true);Arm(dc,true,new Point(30,28-walk),true);}
                if(Sim.VisualMode=="bed")dc.Pop();
                dc.Pop();dc.Pop();
            }
            dc.Pop();
        }
        void Curve(StreamGeometryContext g,double x1,double y1,double x2,double y2,double x3,double y3) {
            g.BezierTo(Sim.BodyPoint(x1,y1),Sim.BodyPoint(x2,y2),Sim.BodyPoint(x3,y3),true,false);
        }
        Point HandoverPoint(double x,double y,double px,double py) {return HandoverPoint(x,y,px,py,false);}
        Point HandoverPoint(double x,double y,double px,double py,bool grounded) {
            Point seated=Sim.BodyPoint(x,y);
            if(!grounded) {
                // Weight the spine and shoulders; planted paws never inherit the body's sway.
                double weight=Math.Max(0,Math.Min(1,(40-py)/17));
                py+=weight*(ArchGather*.65+WalkWeight*(Math.Cos(WalkPhase*2-.35)*.25+Math.Sin(WalkPhase-.3)*(px-25)*.025));
                px+=weight*Math.Sin(WalkPhase-.25)*WalkWeight*.22;
            }
            if(!FacingRight)px=54.8-px;
            return new Point(seated.X+(px-seated.X)*SidePose,seated.Y+(py-seated.Y)*SidePose);
        }
        void HandoverCurve(StreamGeometryContext g,double x1,double y1,double x2,double y2,double x3,double y3,
            double px1,double py1,double px2,double py2,double px3,double py3) {
            g.BezierTo(HandoverPoint(x1,y1,px1,py1),HandoverPoint(x2,y2,px2,py2),HandoverPoint(x3,y3,px3,py3),true,false);
        }
        static Point HandoverStep(double phase,bool front,bool far) {
            // Four-beat walk: each paw has its own contact and swing, rather than two trotting pairs.
            const double duty=.72,cycle=16;
            double q=phase/(Math.PI*2)+(front?0:.25)+(far?.5:0);q-=Math.Floor(q);
            if(q<duty)return new Point((duty*.5-q)*cycle,0);
            double u=(q-duty)/(1-duty),smooth=u*u*(3-2*u);
            // Match the backward contact velocity at lift-off and landing to avoid a visible hitch.
            double stride=-duty*cycle*.5+duty*cycle*smooth-cycle*(1-duty)*(2*u*u*u-3*u*u+u);
            return new Point(stride,2.5*Math.Pow(Math.Sin(Math.PI*u),2));
        }
        void HandoverLeg(DrawingContext dc,bool front,bool far) {
            Point step=HandoverStep(WalkPhase,front,far);
            double direction=FacingRight?1:-1;
            double stride=step.X*WalkWeight*direction,lift=step.Y*WalkWeight;
            double px=front?32.3:17.7,offset=far?1.9:0,spread=(front?.65:-.65)*ArchPose;
            bool seatedRight=front==FacingRight;
            Point root=HandoverPoint(seatedRight?31.5:23.3,29,px,28.5-ArchPose*.6);
            Point foot=HandoverPoint(seatedRight?32.3:22.5,40,px+stride+offset+spread,40-lift,true);
            double bend=direction*(front?-1.3:2.2)*SidePose*(1+lift*.13);
            var g=new StreamGeometry();using(var c=g.Open()) {
                c.BeginFigure(root,false,false);
                c.BezierTo(new Point(root.X+bend,root.Y+4.2),new Point(foot.X+bend*.65,foot.Y-3.2),foot,true,false);
            }
            dc.PushOpacity(far?SidePose*.7:1);dc.DrawGeometry(null,far?handoverFarLeg:handoverNearLeg,g);dc.DrawEllipse(paw,null,foot,1.8,1.05);dc.Pop();
        }
        void DrawHandover(DrawingContext dc,double now) {
            double tailSway=Math.Sin(WalkPhase-.9)*WalkWeight;
            var tail=new StreamGeometry();using(var g=tail.Open()) {
                g.BeginFigure(HandoverPoint(34,37.8,16,29),false,false);
                g.BezierTo(HandoverPoint(40,39,10,30-TailArch*6+tailSway*.3),HandoverPoint(39,32,10.5+tailSway*.5,19-TailArch*4),
                    HandoverPoint(43,33,7.5+tailSway*1.1,21-TailArch*6+Math.Sin(WalkPhase-1.2)*WalkWeight*.65),true,false);
            }dc.DrawGeometry(null,tailPen,tail);
            HandoverLeg(dc,false,true);HandoverLeg(dc,true,true);
            var body=new StreamGeometry();using(var g=body.Open()) {
                g.BeginFigure(HandoverPoint(22,23.4,32.5,22.8),true,true);
                HandoverCurve(g,20.8,28,17.5,31.8,18,35.8,29,17-ArchPose*3.5,21,17-ArchPose*4,17.2,22);
                HandoverCurve(g,18.3,39.6,22.7,41,27.5,41,14.4,25,14.6,31,18,33.3);
                HandoverCurve(g,32.5,41,36.5,39.7,36.6,35.8,23,35,29,34,32.4,31);
                HandoverCurve(g,36.9,31.8,33.8,28,33,23.4,35,28,35.5,25,32.5,22.8);
            }
            dc.DrawGeometry(fur,outline,body);dc.PushClip(body);
            Point belly=HandoverPoint(27.4,34.7,25.7,31);
            dc.DrawEllipse(cream,null,belly,5.4+SidePose*1.4,5.2-SidePose*2);
            if(def.pattern=="cow"||def.pattern=="calico")dc.DrawEllipse(shade,null,HandoverPoint(21.2,34.8,18.5,26),1.5+SidePose,2.5);
            dc.Pop();HandoverLeg(dc,false,false);HandoverLeg(dc,true,false);
            double direction=FacingRight?1:-1;
            Point neck=Sim.BodyPoint(27.4,24);
            dc.PushTransform(new TranslateTransform((neck.X-27.4+Math.Max(-.18,Math.Min(.18,Sim.NodX)))*(1-SidePose)+direction*7.1*SidePose,
                (neck.Y-24+.8+Math.Max(-.25,Math.Min(1.1,Sim.NodY+Sim.VisualPose.headBob)))*(1-SidePose)+SidePose*(1.3+ArchPose*.9+ArchGather*.45+Math.Cos(WalkPhase*2-.65)*WalkWeight*.24)+TalkPose*.23));
            dc.PushTransform(new ScaleTransform(1-.23*SidePose,1-.10*SidePose,27.4,20));
            dc.PushTransform(new RotateTransform(direction*(ArchPose*3+Math.Sin(WalkPhase-.55)*WalkWeight*.9)*SidePose,27.4,24));
            Face(dc,now);dc.Pop();dc.Pop();dc.Pop();
            if(SidePose<1) {
                dc.PushOpacity(1-SidePose);
                Arm(dc,false,Sim.SmoothLeft);Arm(dc,true,Sim.SmoothRight);dc.Pop();
            }
        }
        Geometry BodyShape() {
            var shape=new StreamGeometry();using(var g=shape.Open()) {
                g.BeginFigure(Sim.BodyPoint(22,23.4),true,true);
                Curve(g,20.8,28,17.5,31.8,18,35.8);Curve(g,18.3,39.6,22.7,41,27.5,41);
                Curve(g,32.5,41,36.5,39.7,36.6,35.8);Curve(g,36.9,31.8,33.8,28,33,23.4);
            }return shape;
        }
        Geometry BodyEllipse(double x,double y,double rx,double ry) {
            const double k=.55228475;var shape=new StreamGeometry();using(var g=shape.Open()) {
                g.BeginFigure(Sim.BodyPoint(x+rx,y),true,true);
                Curve(g,x+rx,y+ry*k,x+rx*k,y+ry,x,y+ry);Curve(g,x-rx*k,y+ry,x-rx,y+ry*k,x-rx,y);
                Curve(g,x-rx,y-ry*k,x-rx*k,y-ry,x,y-ry);Curve(g,x+rx*k,y-ry,x+rx,y-ry*k,x+rx,y);
            }return shape;
        }
        void Tail(DrawingContext dc,double now) {
            var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(new Point(34,37.8),false,false);c.BezierTo(new Point(40,39),new Point(39+Sim.TailAim*.3,32-Sim.TailLift*.6),new Point(43+Sim.TailAim*.75,33-Sim.TailLift),true,false);}dc.DrawGeometry(null,tailPen,g);
        }
        void Face(DrawingContext dc,double now) {
            Pose p=Sim.VisualPose;
            double elapsed=Math.Min(.08,Math.Max(.001,(now-eyeTime)/1000));Point desiredLook=LookOverride??Sim.EyeTarget;
            double turnBlend=1-Math.Exp(-elapsed/.22);turnX+=(desiredLook.X-turnX)*turnBlend;turnY+=(desiredLook.Y-turnY)*turnBlend;
            // The silhouette is rigid and turns about the neck; only subtle feature foreshortening remains.
            dc.PushTransform(new RotateTransform(turnX*1.1,27.4,25));
            double farLeft=Math.Max(0,-turnX),farRight=Math.Max(0,turnX);
            for(int ear=0;ear<2;ear++) {
                dc.PushClip(ear==0?leftEarClip:rightEarClip);
                dc.PushTransform(new RotateTransform(ear==0?Sim.LeftEar:Sim.RightEar,ear==0?22:33,14));
                dc.DrawGeometry(shade,outline,ears);dc.DrawGeometry(pink,null,innerEars);dc.Pop();dc.Pop();
            }dc.DrawGeometry(faceFur,null,head);
            dc.PushClip(head);
            if(def.pattern=="point") {dc.DrawEllipse(pointMask,null,new Point(27.4,19.3),8.2,5.4);}
            if(def.pattern=="cow"||def.pattern=="calico") {dc.DrawEllipse(shade,null,new Point(21.6,15),3.3,4.2);if(def.pattern=="calico")dc.DrawEllipse(calico,null,new Point(33.4,15.2),2.7,3.8);}
            if(def.pattern=="tabby"||def.pattern=="curl") {
                var stripe=stripePen;for(int i=0;i<3;i++)dc.DrawLine(stripe,new Point(25.2+i*2,11.4),new Point(25.5+i*1.8,14.2));
                dc.DrawLine(stripe,new Point(18.3,19.6),new Point(20.4,20.1));dc.DrawLine(stripe,new Point(34.4,20.1),new Point(36.6,19.6));
            }
            dc.Pop();
            dc.PushTransform(new TranslateTransform(turnX*.1,turnY*.12));
            dc.DrawEllipse(softMuzzle,null,new Point(27.4+turnX*.22,22.1+turnY*.1),3-Math.Abs(turnX)*.08,1.8);
            double dt=Math.Min(.08,Math.Max(.001,(now-eyeTime)/1000));eyeTime=now;
            Point target=LookOverride??Sim.EyeTarget;double follow=1-Math.Exp(-dt/.16);
            gazeX+=(target.X-gazeX)*follow;gazeY+=(target.Y-gazeY)*follow;
            double phase=now%(5700+Sim.LifeCalm*1200+Sim.RestEase*1800);
            double blink=phase<240?Math.Pow(Math.Sin(Math.PI*phase/240),2):0;
            double desired=Sim.VisualMode=="bed" || (p.blink && Sim.Level>.8)?1:p.half?.14:0;
            desired=Math.Max(desired,Sim.Stretch*.8+Sim.RestEase*.12);
            eyeClose+=(desired-eyeClose)*(1-Math.Exp(-dt/.10));
            double close=Math.Max(blink,eyeClose);
            for(int i=0;i<2;i++) {
                double far=i==0?farLeft:farRight;
                double x=27.4+(i==0?-3.95:3.95)*(1-far*.06);
                dc.PushTransform(new TranslateTransform(x,18.7+far*.03));
                dc.PushTransform(new ScaleTransform(1-far*.06,1-far*.03));
                dc.DrawEllipse(eyeSocket,null,new Point(0,-.05),3.45,2.95);
                if(p.happy || close>.94)dc.DrawGeometry(null,eyelid,closedEye);
                else {
                    dc.PushTransform(new ScaleTransform(1,1-close*.94));
                    dc.PushClip(eyeShape);
                    dc.DrawGeometry(eyeWhite,null,eyeShape);
                    dc.DrawEllipse(eye,null,new Point(gazeX*.4,gazeY*.3),3.03,2.8);
                    dc.DrawEllipse(black,null,new Point(gazeX,gazeY+.1),1.67,2.13);
                    dc.DrawRectangle(eyeGlass,null,new Rect(-3.3,-2.8,6.6,2.7));
                    dc.DrawEllipse(white,null,new Point(-.65+gazeX*.3,-1.04+gazeY*.2),.43,.53);
                    dc.DrawEllipse(white,null,new Point(.63+gazeX*.3,1.12+gazeY*.2),.13,.13);
                    dc.Pop();dc.DrawGeometry(null,eyelid,upperLid);dc.Pop();
                }
                dc.Pop();dc.Pop();
            }
            dc.PushTransform(new TranslateTransform(turnX*.25,turnY*.1));
            dc.PushTransform(new ScaleTransform(.8,.8,27.4,21.8));
            dc.DrawGeometry(pink,null,noseShape);
            if(p.jaw>0) {double opening=HandoverActor?Math.Max(.15,TalkPose):1;dc.DrawEllipse(black,null,new Point(27.4,23),1.1,1.45*opening);dc.DrawEllipse(pink,null,new Point(27.4,23+.7*opening),.65,.35*opening);}
            else dc.DrawGeometry(null,eyelid,mouthShape);
            if(p.lick)dc.DrawEllipse(pink,null,new Point(26.7,23.1),.42,.65);dc.Pop();dc.Pop();
            for(int i=0;i<2;i++){dc.DrawLine(detail,new Point(20.2,21.5+i),new Point(16.7+farLeft*.3,21+i*1.8));dc.DrawLine(detail,new Point(34.7,21.5+i),new Point(38-farRight*.3,21+i*1.8));}
            dc.Pop();dc.Pop();
            if(Sim.Level>=1||Sim.VisualMode=="bed")dc.DrawText(sleepy,new Point(38,9-Math.Sin(now/1000)));
        }
        void CacheKeyboard() {
            if(keyboardDrawing!=null)return;
            keyboardDrawing=new DrawingGroup();keyOffsets=new TranslateTransform[CatSim.Keys.Length];keyFaces=new GeometryDrawing[CatSim.Keys.Length];
            var baseDrawing=new DrawingGroup();using(var d=baseDrawing.Open()) {
                d.DrawGeometry(deckShadow,null,deckEdge);d.DrawGeometry(keyBase,outline,deck);
            }baseDrawing.Freeze();keyboardDrawing.Children.Add(baseDrawing);
            for(int slot=0;slot<CatSim.Keys.Length;slot++) {
                CatSim.KeySpec key=CatSim.Keys[slot];
                var shadow=new DrawingGroup();using(var d=shadow.Open()) {
                    d.PushTransform(new TranslateTransform(0,.28));d.DrawGeometry(deckShadow,null,key.Top);d.Pop();
                }shadow.Freeze();keyboardDrawing.Children.Add(shadow);
                var face=new DrawingGroup();keyOffsets[slot]=new TranslateTransform();face.Transform=keyOffsets[slot];
                keyFaces[slot]=new GeometryDrawing(keyTop,null,key.Top);face.Children.Add(keyFaces[slot]);
                var label=new DrawingGroup();using(var d=label.Open()) {
                    var text=keyLabels[slot];d.PushTransform(new RotateTransform(180,key.X+key.Width/2,key.Y+.71));
                    d.DrawText(text,new Point(key.X+(key.Width-text.Width)/2,key.Y+(1.42-text.Height)/2));d.Pop();
                }label.Freeze();face.Children.Add(label);keyboardDrawing.Children.Add(face);
            }
        }
        void Desk(DrawingContext dc) {
            CacheKeyboard();
            // Retain deck, shadows and glyphs. Only pressed key offsets and fills change per frame.
            for(int slot=0;slot<CatSim.Keys.Length;slot++) {
                double depth=Sim.KeyDepth(slot)*.55;
                if(keyOffsets[slot].Y!=depth)keyOffsets[slot].Y=depth;
                Brush fill=depth>.08?orange:keyTop;
                if(keyFaces[slot].Brush!=fill)keyFaces[slot].Brush=fill;
            }
            dc.DrawDrawing(keyboardDrawing);
            if(Sim.VisualBowl>0) {
                dc.DrawRoundedRectangle(cream,outline,new Rect(23.5,34,8,3),1.4,1.4);
                dc.DrawEllipse(Sim.VisualBowl==1?calico:shade,outline,new Point(27.5,34),4,1);

            }
            Point mouse=Sim.MousePosition;double mx=mouse.X-1,my=mouse.Y-1;
            dc.PushTransform(new RotateTransform(188,mouse.X,mouse.Y));
            dc.DrawEllipse(keyTop,outline,new Point(mx+1,my+1),1.65,2.2);dc.DrawLine(detail,new Point(mx+1,my-.9),new Point(mx+1,my+.6));
            dc.DrawRoundedRectangle(CatSim.Now()-Sim.InputClickAt<130?orange:shade,null,new Rect(mx+.75,my-.4,.5,.9),.2,.2);dc.Pop();

        }
        // Reuse contour buffers: mouse posing must not add per-frame array allocations.
        readonly Point[] legOuter=new Point[25],legInner=new Point[25];
        static readonly double[] legTaper=BuildLegTaper();
        static double[] BuildLegTaper() {
            var w=new double[25];for(int i=0;i<w.Length;i++)w[i]=1.08+1.15*Math.Pow(1-i/24.0,1.5);return w;
        }
        void Arm(DrawingContext dc,bool right,Point p,bool local=false) {
            double grip=right||local?0:Sim.MouseGrip;
            Point start=Sim.BodyPoint(right?32:22.7+.8*grip,right?28.5:28.5-2*grip);
            if(!local)start=Sim.MouseBodyPoint(start);
            Point end=new Point(p.X+.5,p.Y+10);
            Point c1=new Point(start.X+(right?1:-1)*(1-grip)-3.9*grip,start.Y+3-.5*grip);
            Point c2=new Point(end.X+3.7*grip,end.Y-3+1.4*grip);
            Point wrist=new Point(end.X,end.Y-.25*grip);
            int side=right?1:0;forelegs[side].StartPoint=start;forelegs[side].EndPoint=end;
            var curve=new StreamGeometry();
            if(grip<.001) {
                using(var g=curve.Open()){g.BeginFigure(start,false,false);g.BezierTo(c1,c2,wrist,true,false);}
                dc.DrawGeometry(null,forelegPens[side],curve);
            } else {
                // Blend continuously from the typing leg to A's tapered, diagonal foreleg.
                for(int i=0;i<=24;i++) {
                    double t=i/24.0,u=1-t;
                    Point q=new Point(u*u*u*start.X+3*u*u*t*c1.X+3*u*t*t*c2.X+t*t*t*wrist.X,
                        u*u*u*start.Y+3*u*u*t*c1.Y+3*u*t*t*c2.Y+t*t*t*wrist.Y);
                    Vector d=new Vector(3*u*u*(c1.X-start.X)+6*u*t*(c2.X-c1.X)+3*t*t*(wrist.X-c2.X),
                        3*u*u*(c1.Y-start.Y)+6*u*t*(c2.Y-c1.Y)+3*t*t*(wrist.Y-c2.Y));
                    if(d.LengthSquared<.000001)d=new Vector(-1,1);d.Normalize();
                    double w=1.75+(legTaper[i]-1.75)*grip;Vector n=new Vector(-d.Y*w,d.X*w);
                    legOuter[i]=q+n;legInner[i]=q-n;
                }
                using(var g=curve.Open()) {
                    g.BeginFigure(legOuter[0],true,true);
                    for(int i=1;i<=24;i++)g.LineTo(legOuter[i],true,false);
                    for(int i=24;i>=0;i--)g.LineTo(legInner[i],true,false);
                }
                dc.DrawGeometry(forelegs[side],null,curve);
            }
            double click=CatSim.Now()-Sim.InputClickAt;
            double press=click>=0&&click<180?Math.Sin(Math.PI*click/180)*.12*grip:0;
            Point center=new Point(end.X,end.Y-.2+press);
            dc.PushTransform(new RotateTransform(8*grip,center.X,center.Y));
            dc.DrawEllipse(paw,null,center,1.6-.2*grip,1.15-.13*grip);dc.Pop();
        }

    }
    public class CatWindow : Window
    {
        readonly Controller app;
        readonly InputPulse input = new InputPulse();
        readonly KeyCapView keyCaps = new KeyCapView { IsHitTestVisible = false };
        bool inputStarted;
        public readonly CatSim Sim = new CatSim();
        readonly WriteableBitmap roomBmp = NewBmp(), bodyBmp = NewBmp(), frontBmp = NewBmp();
        readonly byte[] buf = new byte[Layer.W * Layer.H * 4];
        readonly Image roomImg = new Image(), bodyImg = new Image(), frontImg = new Image();
        readonly FluidPetView fluidBody=new FluidPetView(), fluidArms=new FluidPetView { Arms=true };
        FluidPetView departingCat,incomingCat;
        string handoverTarget,pendingBreed;
        double handoverStarted;
        int handoverCues;
        readonly Border handoverCaption=new Border {CornerRadius=new CornerRadius(9),Padding=new Thickness(9,6,9,6),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        readonly TextBlock handoverWords=new TextBlock {FontSize=12,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center};
        public bool HandoverRunning {get{return incomingCat!=null;}}
        // the glass ball, and what's inside it

        readonly Grid ball = new Grid();
        readonly Canvas plate = new Canvas();
        double unit = 4, grabX, grabY, dpiNow = 1;
        bool dragging;
        readonly System.Windows.Shapes.Path[] cells = new System.Windows.Shapes.Path[20];
        readonly TextBlock timeText = new TextBlock(), clockText = new TextBlock();
        double lastStats = -1;
        readonly Button standBtn = new Button();
        readonly ScaleTransform upButtonScale=new ScaleTransform(1,1),resetTimeScale=new ScaleTransform(1,1);
        bool upFeedbackVisible;
        readonly Border bubble = new Border();
        readonly TextBlock bubbleTitle = new TextBlock(), bubbleSub = new TextBlock();
        readonly Button focusBtn = new Button(), statsBtn = new Button();
        readonly Canvas hud = new Canvas();
        readonly System.Windows.Shapes.Path[] bandEdges = new System.Windows.Shapes.Path[2], bands = new System.Windows.Shapes.Path[2];
        readonly Viewbox timeBox = new Viewbox { StretchDirection = StretchDirection.DownOnly };
        readonly Border timeChip = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(3, 0, 3, 0) };
        static readonly Color Graphite = Argb(245, 250, 249, 245);
        static SolidColorBrush HudBrush(Color color) {var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
        static readonly Brush hudOrange=HudBrush(Color.FromRgb(217,119,87)),hudWarning=HudBrush(Color.FromRgb(166,78,54));
        static readonly Brush hudInk=HudBrush(Color.FromRgb(20,20,19)),hudInactive=HudBrush(Color.FromRgb(120,118,110));
        static readonly Brush hudRest=HudBrush(Color.FromRgb(105,125,90)),hudAway=HudBrush(Color.FromRgb(105,125,140)),hudFresh=HudBrush(Color.FromRgb(105,139,99));
        static readonly Brush hudGraphite=HudBrush(Graphite),hudEmpty=HudBrush(Argb(210,232,230,220));
        static readonly Brush hudMuted=HudBrush(Color.FromRgb(190,99,72)),hudPanel=HudBrush(Color.FromRgb(232,230,220));
        static readonly Brush[] hudProgress={HudBrush(SittingColor(0)),HudBrush(SittingColor(.5)),HudBrush(SittingColor(.8))};
        int hudLit=-1,hudBand=-1,hudSeconds=-1;
        string hudTimeMode;
        int tipSitSeconds=-1,tipLongestSeconds=-1,tipStands=-1;
        double tipLastStand=double.NaN,tipStart=double.NaN;
        string tipWhy,tipLife;
        readonly DispatcherTimer frameTimer = new DispatcherTimer(), bubbleTimer = new DispatcherTimer();
        readonly List<MediaPlayer> players = new List<MediaPlayer>();
        int scale = 4;
        Point downPt; bool down;
        // 1.1: effects layer + volume / interval panels
        readonly FxView fxView = new FxView();
        StackPanel colPanel;
        bool fxDirty;
        readonly Random rnd2 = new Random();
        readonly Border volPanel = new Border(), ivlPanel = new Border();
        readonly Slider volSlider = new Slider(), ivlSlider = new Slider();
        readonly TextBlock volPct = new TextBlock(), ivlVal = new TextBlock();
        readonly Button volMute = new Button();
        readonly DispatcherTimer panelTimer = new DispatcherTimer();
        bool syncing;

        IntPtr petHandle;
        uint petProcess;
        double nextTopmostCheck;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint command);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct WindowRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WindowRect rect);
        [StructLayout(LayoutKind.Sequential)] struct CursorPt { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPt p);
        static WriteableBitmap NewBmp() { return new WriteableBitmap(Layer.W, Layer.H, 96, 96, PixelFormats.Bgra32, null); }
        static Point CursorNow() { CursorPt p; GetCursorPos(out p); return new Point(p.X, p.Y); }

        public CatWindow(Controller app)
        {
            this.app = app;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight; Title = "BoneUp Cat";

            BuildBall();

            // speech bubble
            bubble.Background = new SolidColorBrush(Color.FromRgb(250,249,245)); bubble.BorderBrush = new SolidColorBrush(Color.FromRgb(20, 17, 24)); bubble.BorderThickness = new Thickness(2);
            bubble.Padding = new Thickness(9, 5, 9, 5); bubble.HorizontalAlignment = HorizontalAlignment.Center; bubble.Opacity = 0; bubble.IsHitTestVisible = false;
            StackPanel bs = new StackPanel();
            bubbleTitle.FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"); bubbleTitle.FontWeight = FontWeights.Bold; bubbleTitle.FontSize = 12;
            bubbleSub.FontFamily = new FontFamily("Microsoft YaHei UI"); bubbleSub.FontSize = 11; bubbleSub.Foreground = new SolidColorBrush(Color.FromRgb(91, 85, 96));
            bs.Children.Add(bubbleTitle); bs.Children.Add(bubbleSub); bubble.Child = bs;
            Grid bubbleHost = new Grid(); bubbleHost.Height = 58; bubbleHost.Children.Add(bubble); bubble.VerticalAlignment = VerticalAlignment.Bottom;

            // the controls hug the ball: sitting clock on the left arc, buttons on the right one
            for (int i = 0; i < 2; i++)
            {
                bandEdges[i] = new System.Windows.Shapes.Path { Stroke = new SolidColorBrush(Argb(210, 232, 230, 220)), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
                bands[i] = new System.Windows.Shapes.Path { Stroke = new SolidColorBrush(Argb(170, 176, 174, 165)), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Cursor = Cursors.SizeAll };
                bands[i].MouseLeftButtonDown += OnDown;
                hud.Children.Add(bandEdges[i]); hud.Children.Add(bands[i]);
            }
            for (int i = 0; i < 20; i++) { cells[i] = new System.Windows.Shapes.Path { IsHitTestVisible = false }; hud.Children.Add(cells[i]); }
            timeText.FontFamily = new FontFamily("Consolas"); timeText.FontWeight = FontWeights.Bold; timeText.FontSize = 11;
            timeText.TextAlignment = TextAlignment.Center; timeText.Background = Brushes.Transparent; timeText.Cursor = Cursors.Hand;
            timeText.ToolTip="连续久坐时长";
            timeText.MouseLeftButtonDown += (s, e) => { e.Handled = true; TogglePanel(ivlPanel); };
            timeBox.Child = timeText; timeChip.Child = timeBox; timeChip.Background = hudGraphite; hud.Children.Add(timeChip);
            // speaker: always visible, one click = mute / focus mode
            ArcBtnInit(focusBtn, 10); focusBtn.FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI Symbol");
            focusBtn.ToolTip = "Volume / Focus";
            focusBtn.Click += delegate { TogglePanel(volPanel); };
            hud.Children.Add(focusBtn);
            ArcBtnInit(standBtn, 12); standBtn.FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"); standBtn.FontWeight = FontWeights.Bold;
            standBtn.Content = "UP"; standBtn.ToolTip = "单击归零并开始新一轮久坐计时";standBtn.Foreground=Brushes.White;
            standBtn.RenderTransformOrigin=new Point(.5,.5);standBtn.RenderTransform=upButtonScale;
            timeChip.RenderTransformOrigin=new Point(.5,.5);timeChip.RenderTransform=resetTimeScale;
            standBtn.Click += delegate {Sim.StandUp();lastHud=0;};
            hud.Children.Add(standBtn);
            // chart: the day / week / month summary, no tray menu needed
            ArcBtnInit(statsBtn, 10); statsBtn.FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI Symbol");
            statsBtn.Background = hudGraphite; statsBtn.Foreground = hudInk;
            statsBtn.Content = "\U0001F4CA"; statsBtn.ToolTip = "Day / Week / Month";
            statsBtn.Click += delegate { app.OpenStats(); };
            hud.Children.Add(statsBtn);

            // floating wall clock to the left of the cat, with a soft orange glow
            clockText.FontFamily = new FontFamily("Consolas"); clockText.FontWeight = FontWeights.Bold; clockText.FontSize = 15;
            clockText.Foreground = new SolidColorBrush(Color.FromRgb(196, 72, 16)); clockText.IsHitTestVisible = false;
            clockText.Background = new SolidColorBrush(Argb(190, 255, 255, 255)); clockText.Padding = new Thickness(2, 0, 2, 0); // stays readable over any desktop
            Canvas clockLayer = new Canvas { IsHitTestVisible = false };
            clockLayer.Children.Add(clockText); clockLayer.Visibility = Visibility.Collapsed;


            plate.Children.Insert(plate.Children.IndexOf(fluidBody), clockLayer);
            Grid stageBox = new Grid { ClipToBounds = false };
            stageBox.Children.Add(ball); stageBox.Children.Add(hud);
            BuildPanels();
            stageBox.Children.Add(volPanel); stageBox.Children.Add(ivlPanel);
            StackPanel col = new StackPanel { Margin = new Thickness(8, 0, 8, 10) };
            col.Children.Add(bubbleHost); col.Children.Add(stageBox);
            colPanel = col;
            Grid root = new Grid();
            root.Children.Add(col);
            fxView.Sim = Sim; fxView.Stage = plate; fxView.Root = root;
            root.Children.Add(fxView);
            Content = root;
            MouseRightButtonUp += delegate(object sender,MouseButtonEventArgs e) {e.Handled=true;app.OpenPetMenu(this);};

            Sim.Sound = PlaySound;
            Sim.Say = ShowBubble;
            Sim.Grave = delegate { app.CatReachedGrave(); };
            Sim.SaveState = delegate { app.SaveCatState(Sim); };
            Sim.WakeRendering = delegate { parkedFrame=false;frameTimer.Interval=TimeSpan.FromMilliseconds(16); };

            frameTimer.Interval = TimeSpan.FromMilliseconds(16);
            frameTimer.Tick += delegate { Render(); };
            bubbleTimer.Tick += delegate { bubbleTimer.Stop(); bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200))); };

            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                // tool window (no Alt-Tab) + never steal focus from the app you're typing in
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000);
                petHandle=h;GetWindowThreadProcessId(h,out petProcess);
            };

            IsVisibleChanged += delegate {nextTopmostCheck=0;};
            Closed += delegate {EndHandover(false);petHandle=IntPtr.Zero;input.Dispose();frameTimer.Stop();};
        }

        static double HandoverEase(double t){t=Math.Max(0,Math.Min(1,t));return t*t*t*(10+t*(-15+6*t));}
        bool CanHandover {get{return Sim.Active && !Sim.Previewing && Sim.VisualMode=="seat" && Math.Abs(Sim.VisualCamera)<.01 && (Sim.Scene=="work"||Sim.Scene=="overtime");}}
        public void ChangeBreed(string breed)
        {
            if(!CatDef.All.ContainsKey(breed))breed="maine";
            if(HandoverRunning){pendingBreed=breed==handoverTarget?null:breed;return;}
            if(breed==Sim.Gender)return;
            if(!CanHandover){Sim.Gender=breed;return;}
            handoverTarget=breed;handoverStarted=CatSim.Now();handoverCues=0;
            departingCat=NewHandoverActor(Sim.Gender);departingCat.FacingRight=false;
            incomingCat=NewHandoverActor(breed);
            int index=plate.Children.IndexOf(fluidArms);plate.Children.Insert(index,departingCat);plate.Children.Insert(index+1,incomingCat);
            fluidBody.Opacity=0;fluidArms.HidePaws=true;
            UpdateHandover(handoverStarted);
            frameTimer.Interval=TimeSpan.FromMilliseconds(16);
        }
        FluidPetView NewHandoverActor(string breed)
        {
            var sim=new CatSim {Gender=breed,Active=true,InputSync=false};sim.InitScene("work");
            return new FluidPetView {Sim=sim,HandoverActor=true,Unit=unit,Width=plate.Width,Height=plate.Height,IsHitTestVisible=false,RenderTransform=new MatrixTransform()};
        }
        void CopyHandoverMotion(FluidPetView actor,double side,double arch,double gather,double tailArch,double walk,double phase,bool talking,double time)
        {
            CatSim s=actor.Sim;
            s.Breath=Sim.Breath;s.ShoulderX=Sim.ShoulderX;s.ShoulderY=Sim.ShoulderY;s.BodyLean=Sim.BodyLean;
            s.SwayX=Sim.SwayX;s.SwayY=Sim.SwayY;s.NodX=Sim.NodX;s.NodY=Sim.NodY;
            s.SmoothLeft=Sim.SmoothLeft;s.SmoothRight=Sim.SmoothRight;
            s.LeftEar=Sim.LeftEar*(1-side)-tailArch*9;s.RightEar=Sim.RightEar*(1-side)+tailArch*9;
            actor.SidePose=side;actor.ArchPose=arch;actor.ArchGather=gather;actor.TailArch=tailArch;actor.WalkWeight=walk;actor.WalkPhase=phase;
            actor.TalkPose=talking?Math.Pow(Math.Sin(time*19.8),2):0;s.VisualPose.jaw=actor.TalkPose>.08?1:0;
            actor.LookOverride=new Point((actor.FacingRight?1:-1)*side*.85+Sim.EyeTarget.X*(1-side),Sim.EyeTarget.Y*(1-side));
        }
        void PlaceHandoverActor(FluidPetView actor,double center,double scale)
        {
            actor.Unit=unit;actor.Width=plate.Width;actor.Height=plate.Height;
            ((MatrixTransform)actor.RenderTransform).Matrix=new Matrix(scale,0,0,scale,(center-27.4*scale)*unit,40*(1-scale)*unit);
            actor.InvalidateVisual();
        }
        void UpdateHandover(double now)
        {
            if(!HandoverRunning)return;
            if(!CanHandover){EndHandover(false);return;}
            double t=Math.Max(0,(now-handoverStarted)/1000);
            if(t>=6.25){EndHandover(true);return;}
            double aside=HandoverEase(t/.95),arrive=HandoverEase(t/1.5);
            double arch=HandoverEase((t-1.4)/.7)*(1-HandoverEase((t-3.45)/.75));
            double oldArch=HandoverEase((t-1.55)/.7)*(1-HandoverEase((t-3.35)/.7));
            double gather=HandoverEase((t-1.15)/.5)*(1-HandoverEase((t-3.55)/.8));
            double tailArch=HandoverEase((t-1.6)/.8)*(1-HandoverEase((t-3.6)/.8));
            double leave=HandoverEase((t-4.2)/1.45),approach=HandoverEase((t-4.3)/1.45),sit=HandoverEase((t-5.25)/.8);
            double oldSide=t<3.55?HandoverEase((t-.15)/.75):t<3.95?1-HandoverEase((t-3.55)/.4):HandoverEase((t-3.95)/.4);
            departingCat.FacingRight=t>=3.95;
            double oldWalk=t<.95?HandoverEase(t/.18)*(1-HandoverEase((t-.72)/.23)):HandoverEase((t-4.2)/.18)*(1-HandoverEase((t-5.35)/.3));
            double newWalk=t<1.5?HandoverEase(t/.18)*(1-HandoverEase((t-1.2)/.3)):HandoverEase((t-4.3)/.18)*(1-HandoverEase((t-5.45)/.3));
            // Phase follows distance, so accelerating, slowing and stopping do not produce treadmill feet.
            double oldDistance=13.1*aside+35*leave,newDistance=31.5*arrive+12.9*approach;
            double phasePerUnit=Math.PI*2/(16*.82);
            bool newTalk=t>=1.9&&t<2.7,oldTalk=t>=2.95&&t<3.75;
            CopyHandoverMotion(departingCat,oldSide,oldArch,gather,tailArch,oldWalk,oldDistance*phasePerUnit,oldTalk,t);
            CopyHandoverMotion(incomingCat,1-sit,arch,gather,tailArch,newWalk,newDistance*phasePerUnit+.6,newTalk,t);
            PlaceHandoverActor(departingCat,27.4+13.1*aside+35*leave,1-.18*aside);
            PlaceHandoverActor(incomingCat,-17+31.5*arrive+12.9*approach,.82+.18*HandoverEase((t-5.05)/1.0));
            departingCat.Opacity=1-HandoverEase((t-5.1)/.4);
            double join=HandoverEase((t-6.0)/.25);
            incomingCat.Opacity=1-join;
            if(t>=6){Sim.Gender=handoverTarget;fluidBody.Opacity=join;fluidArms.HidePaws=false;}
            if(newTalk||oldTalk) {
                handoverWords.Text=newTalk?"喵！你又霸占键盘！":"哈！你敲得还没我快！";
                handoverCaption.Visibility=Sim.Focus?Visibility.Collapsed:Visibility.Visible;
                handoverCaption.Width=Math.Min(180,plate.Width*.55);
                Canvas.SetLeft(handoverCaption,Math.Max(0,Math.Min(plate.Width-handoverCaption.Width,(newTalk?14.5:40.5)*unit-handoverCaption.Width/2)));
                Canvas.SetTop(handoverCaption,-32);
                double age=newTalk?t-1.9:t-2.95,duration=.8;
                handoverCaption.Opacity=HandoverEase(age/.12)*(1-HandoverEase((age-duration+.15)/.15));
            } else handoverCaption.Visibility=Visibility.Collapsed;
            if(t>=1.9 && (handoverCues&1)==0){handoverCues|=1;if(newTalk&&!Sim.Focus)Sim.Sound("voice_meow");}
            if(t>=2.95 && (handoverCues&2)==0){handoverCues|=2;if(oldTalk&&!Sim.Focus)Sim.Sound("act_hiss");}
        }
        void EndHandover(bool playPending)
        {
            if(!HandoverRunning)return;
            string next=pendingBreed;
            Sim.Gender=playPending?handoverTarget:pendingBreed??handoverTarget;
            plate.Children.Remove(departingCat);plate.Children.Remove(incomingCat);
            departingCat=null;incomingCat=null;handoverTarget=null;pendingBreed=null;
            handoverCaption.Visibility=Visibility.Collapsed;fluidBody.Opacity=1;fluidArms.HidePaws=false;
            fluidBody.InvalidateVisual();fluidArms.InvalidateVisual();
            if(playPending && next!=null && next!=Sim.Gender)ChangeBreed(next);
        }

        void MaintainTopmost(double now)
        {
            // Reuse the animation clock, but inspect stacking at most once per 750 ms.
            if(now<nextTopmostCheck)return;
            nextTopmostCheck=now+750;
            if(petHandle==IntPtr.Zero || !IsVisible || IsIconic(petHandle) || app.PetMenuOpen)return;
            uint foregroundProcess;
            GetWindowThreadProcessId(GetForegroundWindow(),out foregroundProcess);
            if(foregroundProcess==petProcess)return; // Keep our settings and reminders usable.
            WindowRect bounds;
            if(!GetWindowRect(petHandle,out bounds))return;
            bool covered=(GetWindowLong(petHandle,-20)&0x8)==0; // Native WS_EX_TOPMOST may have been cleared.
            IntPtr above=GetWindow(petHandle,3); // GW_HWNDPREV: only inspect windows above the pet.
            for(int i=0;above!=IntPtr.Zero && i<64;i++,above=GetWindow(above,3)) {
                WindowRect other;
                if(!IsWindowVisible(above) || IsIconic(above) || !GetWindowRect(above,out other))continue;
                if(other.Right<=bounds.Left || other.Left>=bounds.Right || other.Bottom<=bounds.Top || other.Top>=bounds.Bottom)continue;
                uint process;GetWindowThreadProcessId(above,out process);
                if(process==petProcess)return; // Do not cover owned popups or full-screen reminders.
                covered=true;
            }
            if(covered)Native.SetWindowPos(petHandle,Native.HWND_TOPMOST,0,0,0,0,
                0x0001|0x0002|Native.SWP_NOACTIVATE|0x0200); // No resize, move, focus or owner-order change.
        }

        public void Start(int newScale)
        {
            SetScale(newScale);
            UpdateFocusBtn();

            SetInputSync(app.Config.InputSync);
            frameTimer.Start();
        }

        public void SetScale(int s)
        {
            Sim.WakeRendering();
            scale = Math.Max(2, Math.Min(6, s));
            double dpi = 1;
            try { PresentationSource ps = PresentationSource.FromVisual(this); if (ps != null) dpi = ps.CompositionTarget.TransformToDevice.M11; } catch (Exception) { }
            unit = scale * 1.5 / dpi; dpiNow = dpi;
            LayoutBall();
            volPanel.Width = Math.Max(hud.Width, 268); ivlPanel.Width = volPanel.Width;
            clockText.FontSize = Math.Round(scale * 3.6) / dpi;
            Canvas.SetLeft(clockText, 6.5 * unit);
            Canvas.SetTop(clockText, 12 * unit);
            // the ball is taller than the old stage: don't leave the HUD below the screen edge
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                Rect wa = SystemParameters.WorkArea;
                if (Left + ActualWidth > wa.Left && Left < wa.Right && Top + ActualHeight > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - ActualHeight);
            }));
        }

        // ---------- the glass ball ----------
        static Brush Radial(double ox, double oy, params object[] stops)
        {
            RadialGradientBrush b = new RadialGradientBrush { GradientOrigin = new Point(ox, oy) };
            for (int i = 0; i < stops.Length; i += 2) b.GradientStops.Add(new GradientStop((Color)stops[i], (double)stops[i + 1]));
            return b;
        }
        static Color Argb(int a, int r, int g, int b) { return Color.FromArgb((byte)a, (byte)r, (byte)g, (byte)b); }

        const double BandW = 18, BandGap = 4, BandSpan = 58, BtnInset = 1.5, BtnGap = 2;

        static void ArcBtnInit(Button b, double font)
        {
            b.FontSize = font; b.Padding = new Thickness(0); b.Focusable = false; b.Cursor = Cursors.Hand; b.BorderThickness = new Thickness(0);
        }

        void LayoutRing()
        {
            double w=Math.Max(268,plate.Width), h=plate.Height;
            ((FrameworkElement)ball.Parent).Width=w;((FrameworkElement)ball.Parent).Height=h+43;
            hud.Width=268;hud.Height=38;hud.HorizontalAlignment=HorizontalAlignment.Center;hud.VerticalAlignment=VerticalAlignment.Bottom;
            for(int i=0;i<2;i++){bands[i].Visibility=Visibility.Collapsed;bandEdges[i].Visibility=Visibility.Collapsed;}
            for(int i=0;i<20;i++)cells[i].Data=new RectangleGeometry(new Rect(i*13.4,0,11.4,3),1,1);
            timeBox.Width=72;timeBox.Height=24;Canvas.SetLeft(timeChip,0);Canvas.SetTop(timeChip,9);
            FlatButton(focusBtn,84,32);FlatButton(standBtn,122,100);FlatButton(statsBtn,228,36);
        }
        void FlatButton(Button b,double x,double width)
        {
            b.Width=width;b.Height=27;Canvas.SetLeft(b,x);Canvas.SetTop(b,8);
            FrameworkElementFactory border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            FrameworkElementFactory content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
            border.AppendChild(content);
            b.Template=new ControlTemplate(typeof(Button)){VisualTree=border};
        }

        void BuildBall()
        {
            foreach(Image im in new[]{roomImg,bodyImg,frontImg}){RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.NearestNeighbor);im.Stretch=Stretch.Fill;im.IsHitTestVisible=false;}
            roomImg.Source=roomBmp;bodyImg.Source=bodyBmp;frontImg.Source=frontBmp;
            plate.IsHitTestVisible=false;
            fluidBody.Sim=fluidArms.Sim=Sim;fluidBody.Sprite=fluidArms.Sprite=bodyBmp;
            fluidBody.IsHitTestVisible=fluidArms.IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(fluidBody,BitmapScalingMode.NearestNeighbor);
            frontImg.Visibility=Visibility.Collapsed;
            plate.Children.Add(roomImg);plate.Children.Add(fluidBody);plate.Children.Add(frontImg);plate.Children.Add(fluidArms);
            keyCaps.Sim=Sim;plate.Children.Add(keyCaps);
            handoverCaption.Background=new SolidColorBrush(Color.FromRgb(250,249,245));
            handoverCaption.BorderBrush=new SolidColorBrush(Color.FromRgb(217,119,87));handoverCaption.BorderThickness=new Thickness(1);
            handoverWords.Foreground=new SolidColorBrush(Color.FromRgb(81,70,63));handoverCaption.Child=handoverWords;plate.Children.Add(handoverCaption);
            ball.Children.Add(plate);ball.Background=Brushes.Transparent;
            ball.MouseLeftButtonDown+=OnDown;ball.MouseMove+=OnMove;ball.MouseLeftButtonUp+=OnUp;
            ball.LostMouseCapture+=delegate { EndDrag(); };
        }

        void LayoutBall()
        {
            plate.Width=Layer.W*unit;plate.Height=Layer.H*unit;plate.Margin=new Thickness(0);
            ball.Width=plate.Width;ball.Height=plate.Height;ball.VerticalAlignment=VerticalAlignment.Top;
            foreach(Image im in new[]{roomImg,bodyImg,frontImg}){im.Width=plate.Width;im.Height=plate.Height;}
            keyCaps.Width=plate.Width;keyCaps.Height=plate.Height;keyCaps.Unit=unit;
            foreach(var v in new[]{fluidBody,fluidArms}){v.Width=plate.Width;v.Height=plate.Height;v.Unit=unit;}
            LayoutRing();
        }

        void UpdateFocusBtn()
        {
            Brush foreground=Sim.Focus?Brushes.White:hudInk,background=Sim.Focus?hudOrange:hudGraphite;
            if(focusBtn.Background!=background)focusBtn.Background=background;
            if(focusBtn.Foreground!=foreground)focusBtn.Foreground=foreground;
            string content=Sim.Focus?"\U0001F507":"\U0001F50A";
            if(!object.Equals(focusBtn.Content,content))focusBtn.Content=content;
            background=Sim.Focus?hudMuted:hudPanel;
            if(volMute.Background!=background)volMute.Background=background;
            if(volMute.Foreground!=foreground)volMute.Foreground=foreground;
            if(Sim.Focus && bubble.Opacity!=0)bubble.Opacity=0;
        }
        public void SetFocus(bool on) { Sim.Focus = on; UpdateFocusBtn(); }

        void OnDown(object s, MouseButtonEventArgs e)
        {
            down = true; dragging = false;
            // where it was pressed, not where the cursor is by the time this runs
            Point g = e.GetPosition(this); grabX = g.X; grabY = g.Y; downPt = new Point((Left + g.X) * dpiNow, (Top + g.Y) * dpiNow);
            ball.CaptureMouse();
        }
        void OnMove(object s, MouseEventArgs e)
        {
            if (!down) return;
            if (e.LeftButton != MouseButtonState.Pressed) { ball.ReleaseMouseCapture(); return; }
            Point c = CursorNow();
            if (!dragging && Math.Abs(c.X - downPt.X) + Math.Abs(c.Y - downPt.Y) > 4) { dragging = true; }
            if (dragging) { Left = c.X / dpiNow - grabX; Top = c.Y / dpiNow - grabY; }
        }
        void OnUp(object s, MouseButtonEventArgs e)
        {
            bool click = down && !dragging;
            ball.ReleaseMouseCapture();
            if (click) Sim.Poke();
        }
        void EndDrag()
        {
            if (dragging) app.SaveCatPosition(Left, Top);
            down = false; dragging = false;
        }

        // ---------- 1.1 panels: volume (click the speaker) and "how long until bones" (click the timer) ----------
        static TextBlock Lbl(string t, double size, Color c)
        {
            return new TextBlock { Text = t, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontWeight = FontWeights.Bold, FontSize = size, Foreground = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center };
        }
        static Button PixBtn(string t)
        {
            return new Button { Content = t, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontWeight = FontWeights.Bold, FontSize = 10, Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(2, 0, 2, 0),
                Focusable = false, Cursor = Cursors.Hand, Background = new SolidColorBrush(Color.FromRgb(232, 230, 220)), Foreground = new SolidColorBrush(Color.FromRgb(20, 20, 19)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(210, 206, 195)) };
        }
        void StylePanel(Border b)
        {
            b.Background = new SolidColorBrush(Color.FromArgb(250, 250, 249, 245)); b.BorderBrush = new SolidColorBrush(Color.FromRgb(210, 206, 195)); b.BorderThickness = new Thickness(2);
            b.CornerRadius = new CornerRadius(8); b.Padding = new Thickness(8, 6, 8, 7); b.VerticalAlignment = VerticalAlignment.Bottom; b.HorizontalAlignment = HorizontalAlignment.Center;
            b.Margin = new Thickness(0, 0, 0, 4); b.Visibility = Visibility.Collapsed;
        }
        void BuildPanels()
        {
            Color fg = Color.FromRgb(20, 20, 19), green = Color.FromRgb(120, 134, 103), yellow = Color.FromRgb(190, 99, 72), dim = Color.FromRgb(120, 118, 110);
            // volume
            StylePanel(volPanel);
            DockPanel vp = new DockPanel();
            TextBlock vl = Lbl("VOL", 11, fg); vl.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(vl, Dock.Left); vp.Children.Add(vl);
            volMute.Content = "FOCUS"; volMute.FontFamily = new FontFamily("Microsoft YaHei UI"); volMute.FontSize = 10; volMute.FontWeight = FontWeights.Bold; volMute.Focusable = false; volMute.Cursor = Cursors.Hand;
            volMute.Padding = new Thickness(6, 2, 6, 2); volMute.Margin = new Thickness(6, 0, 0, 0); volMute.ToolTip = "静音 + 不弹气泡";
            volMute.Click += delegate { bool was = Sim.Focus; Sim.Focus = !Sim.Focus; app.CatFocusChanged(Sim.Focus); UpdateFocusBtn(); KeepOpen(); if (was) ShowBubble("声音回来了", "音效和气泡恢复", 2200); };
            DockPanel.SetDock(volMute, Dock.Right); vp.Children.Add(volMute);
            volPct.FontFamily = new FontFamily("Consolas"); volPct.FontWeight = FontWeights.Bold; volPct.FontSize = 11; volPct.Foreground = new SolidColorBrush(green); volPct.MinWidth = 34;
            volPct.TextAlignment = TextAlignment.Right; volPct.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(volPct, Dock.Right); vp.Children.Add(volPct);
            volSlider.Minimum = 0; volSlider.Maximum = 1; volSlider.SmallChange = .1; volSlider.LargeChange = .1; volSlider.IsMoveToPointEnabled = true; volSlider.VerticalAlignment = VerticalAlignment.Center; volSlider.Focusable = false;
            volSlider.ValueChanged += delegate { if (syncing) return; double v = Math.Round(volSlider.Value * 10) / 10; volPct.Text = Math.Round(v * 100) + "%"; app.SetVolume(v); KeepOpen(); };
            volSlider.PreviewMouseLeftButtonUp += delegate { if (!Sim.Focus) PlaySound("cat_blip"); };
            vp.Children.Add(volSlider);
            volPanel.Child = vp;
            // how long until bones
            StylePanel(ivlPanel);
            StackPanel ip = new StackPanel();
            DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            ivlVal.FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"); ivlVal.FontWeight = FontWeights.Bold; ivlVal.FontSize = 13; ivlVal.Foreground = new SolidColorBrush(yellow);
            DockPanel.SetDock(ivlVal, Dock.Right); top.Children.Add(ivlVal); top.Children.Add(Lbl("久坐提醒间隔", 11, fg));
            ip.Children.Add(top);
            ivlSlider.Minimum = 1; ivlSlider.Maximum = 60; ivlSlider.TickFrequency = 1; ivlSlider.IsSnapToTickEnabled = true; ivlSlider.IsMoveToPointEnabled = true; ivlSlider.Focusable = false;
            ivlSlider.ValueChanged += delegate { ivlVal.Text = (int)ivlSlider.Value + " 分钟"; if (!syncing) KeepOpen(); };
            ivlSlider.PreviewMouseLeftButtonUp += delegate { Pick((int)Math.Round(ivlSlider.Value)); };
            ip.Children.Add(ivlSlider);
            UniformGrid chips = new UniformGrid { Rows = 1, Columns = 6, Margin = new Thickness(0, 5, 0, 4) };
            foreach (int m in new[] { 10, 15, 20, 30, 45, 60 }) { int mm = m; Button b = PixBtn(m.ToString()); b.Click += delegate { Pick(mm); }; chips.Children.Add(b); }
            ip.Children.Add(chips);
            TextBlock hint = new TextBlock { Text = "拖动或点选（1–60 分钟），设置里也能改", FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 10, Foreground = new SolidColorBrush(dim), TextWrapping = TextWrapping.Wrap };
            ip.Children.Add(hint);
            ivlPanel.Child = ip;
            panelTimer.Tick += delegate { panelTimer.Stop(); volPanel.Visibility = Visibility.Collapsed; ivlPanel.Visibility = Visibility.Collapsed; };
        }
        void KeepOpen() { panelTimer.Stop(); panelTimer.Interval = TimeSpan.FromSeconds(6); panelTimer.Start(); }
        void TogglePanel(Border which)
        {
            bool open = which.Visibility != Visibility.Visible;
            volPanel.Visibility = Visibility.Collapsed; ivlPanel.Visibility = Visibility.Collapsed;
            if (!open) { panelTimer.Stop(); return; }
            syncing = true;
            volSlider.Value = app.Config.Volume; volPct.Text = Math.Round(app.Config.Volume * 100) + "%";
            ivlSlider.Value = Math.Max(1, Math.Min(60, Math.Round(Sim.HourMs / 60000))); ivlVal.Text = (int)ivlSlider.Value + " 分钟";
            syncing = false;
            UpdateFocusBtn();
            which.Visibility = Visibility.Visible; KeepOpen();
        }
        void Pick(int m)
        {
            m = Math.Max(1, Math.Min(60, m));
            syncing = true; ivlSlider.Value = m; syncing = false; ivlVal.Text = m + " 分钟";
            Sim.SetHour(m * 60000.0); app.SetInterval(m);
            if (!Sim.Focus) PlaySound("cat_blip");
            panelTimer.Stop(); panelTimer.Interval = TimeSpan.FromSeconds(2.5); panelTimer.Start();
        }

        // finds assets\<name>.wav/.mp3/.m4a/.wma; "name|alt" falls back to alt when name isn't there yet
        string SoundPath(string name)
        {
            foreach (string ext in new[] { ".wav", ".mp3", ".m4a", ".wma", ".aac" })
            {
                string p = System.IO.Path.Combine(app.AssetsDir, name + ext);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        void PlaySound(string name)
        {
            if (!app.Config.SoundEnabled) return;
            string path = null;
            foreach (string n in name.Split('|')) { path = SoundPath(n); if (path != null) break; }
            if (path == null) return;
            try
            {
                MediaPlayer mp = new MediaPlayer();
                mp.Volume = app.Config.Volume;
                mp.MediaEnded += delegate { mp.Close(); players.Remove(mp); };
                mp.MediaFailed += delegate { mp.Close(); players.Remove(mp); };
                players.Add(mp);
                mp.Open(new Uri(path)); mp.Play();
            }
            catch (Exception) { }
        }

        void ShowBubble(string title, string sub, int ms)
        {
            if (Sim.Focus) return;
            bubbleTitle.Text = title ?? "";
            bubbleSub.Text = sub ?? ""; bubbleSub.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
            bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
            bubbleTimer.Stop(); bubbleTimer.Interval = TimeSpan.FromMilliseconds(ms); bubbleTimer.Start();
        }

        public static Color SittingColor(double fraction) {
            return fraction<.5?Color.FromRgb(100,155,104):fraction<.8?Color.FromRgb(209,165,57):Color.FromRgb(193,79,63);
        }
        static Color Hsl(double h, double s, double l)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = l - c / 2, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else { g = c; b = x; }
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }

        void Blit(Layer l, WriteableBitmap target)
        {
            double[] px = l.Px;
            for (int i = 0; i < Layer.W * Layer.H; i++)
            {
                double a = px[i * 4 + 3];
                buf[i * 4] = (byte)Math.Max(0, Math.Min(255, px[i * 4 + 2]));
                buf[i * 4 + 1] = (byte)Math.Max(0, Math.Min(255, px[i * 4 + 1]));
                buf[i * 4 + 2] = (byte)Math.Max(0, Math.Min(255, px[i * 4]));
                buf[i * 4 + 3] = (byte)Math.Max(0, Math.Min(255, a * 255));
            }
            target.WritePixels(new Int32Rect(0, 0, Layer.W, Layer.H), buf, Layer.W * 4, 0);
        }

        public void SetInputSync(bool enabled)
        {
            Sim.ReleaseHeldKeys(); Sim.InputSync = enabled; input.Dispose(); inputStarted = false;
            if (enabled) inputStarted = input.Start();
            if (enabled && !inputStarted) ShowBubble("键鼠同步暂未启动", "可右键猫咪，在设置中关闭后重试", 4000);
        }
        double lastHud;
        bool parkedFrame;
        void RenderUpFeedback(double now)
        {
            double age=now-Sim.RefreshAt;
            if(Sim.RefreshAt>0 && age>=0 && age<850) {
                upFeedbackVisible=true;
                double s=age<90?1-.09*Math.Sin(Math.PI*.5*age/90):age<270?.91+.15*Math.Sin(Math.PI*.5*(age-90)/180):1+.06*Math.Exp(-(age-270)/140)*Math.Cos((age-270)/95);
                upButtonScale.ScaleX=upButtonScale.ScaleY=s;
                double t=Math.Min(1,age/650);resetTimeScale.ScaleX=resetTimeScale.ScaleY=1+.13*Math.Sin(Math.PI*t)*(1-t);
            } else if(upFeedbackVisible) {
                upFeedbackVisible=false;upButtonScale.ScaleX=upButtonScale.ScaleY=1;resetTimeScale.ScaleX=resetTimeScale.ScaleY=1;
            }
        }
        void Render()
        {
            double parkedNow=CatSim.Now();
            bool parked=Sim.OffscreenIdle && !HandoverRunning && !upFeedbackVisible && parkedNow-Sim.RefreshAt>=1100;
            if(parked && parkedFrame) {
                // Keep draining input edges and checking z-order, but leave the unchanged drawing alone.
                if(inputStarted)input.Poll(Sim,true);
                MaintainTopmost(parkedNow);
                if(frameTimer.Interval.TotalMilliseconds!=500)frameTimer.Interval=TimeSpan.FromMilliseconds(500);
                return;
            }
            if (inputStarted) {
                Point anchor=fluidBody.PointToScreen(new Point(27.4*unit,20*unit));
                Sim.PointerAnchorX=anchor.X;Sim.PointerAnchorY=anchor.Y;
                input.Poll(Sim, down || dragging || IsMouseOver || app.PetMenuOpen);
            }
            Sim.ShowKeyNames = app.Config.ShowKeyNames;
            try { Sim.Frame(); } catch (Exception) { Sim.Recover(); }
            keyCaps.InvalidateVisual();
            double nowF = CatSim.Now();
            UpdateHandover(nowF);
            RenderUpFeedback(nowF);
            MaintainTopmost(nowF);
            if (nowF < Sim.FxShakeUntil) colPanel.RenderTransform = new TranslateTransform(Math.Round((rnd2.NextDouble() - .5) * 4 * Sim.FxShakeAmp), Math.Round((rnd2.NextDouble() - .5) * 4 * Sim.FxShakeAmp));
            else if (colPanel.RenderTransform != Transform.Identity) colPanel.RenderTransform = Transform.Identity;
            if (Sim.FxList.Count > 0 || fxDirty) { fxView.InvalidateVisual(); fxDirty = Sim.FxList.Count > 0; }
            // Pet and desk are resolution-independent vector drawings; no bitmap uploads.
            fluidBody.InvalidateVisual();fluidArms.InvalidateVisual();
            double now = CatSim.Now();
            parkedFrame=Sim.OffscreenIdle && !HandoverRunning && !upFeedbackVisible && now-Sim.RefreshAt>=1100;
            int delay=parkedFrame?500:HandoverRunning?16:Sim.FrameDelay;if(frameTimer.Interval.TotalMilliseconds!=delay)frameTimer.Interval=TimeSpan.FromMilliseconds(delay);
            if(!parkedFrame && now-lastHud<250)return;lastHud=now;
            UpdateHud(now);
        }
        void UpdateHud(double now)
        {
            // honest sitting clock: bar fills toward one interval (green -> red); past it, red + still counting
            double sit = Sim.SitMs(now), frac = Math.Min(1, sit / Sim.HourMs);
            bool over = sit >= Sim.HourMs;
            int band=frac<.5?0:frac<.8?1:2;
            int lit = Math.Max(sit > 0 ? 1 : 0, (int)Math.Ceiling(frac * 20));
            if(lit!=hudLit || band!=hudBand) {
                for(int i=0;i<20;i++){Brush fill=i<lit?hudProgress[band]:hudEmpty;if(cells[i].Fill!=fill)cells[i].Fill=fill;}
                hudLit=lit;hudBand=band;
            }
            string fixedTime=null;Brush timeInk;
            if(!Sim.Active){fixedTime=Sim.Scene=="lunch"?"LUNCH":Sim.Scene=="nap"?"ZZZ":"OFF";timeInk=hudInactive;}
            else if(Sim.Resting){fixedTime="00:00";timeInk=hudRest;}
            else if(Sim.Away){fixedTime="AWAY";timeInk=hudAway;}
            else if(now<Sim.RestUntil){fixedTime="00:00";timeInk=hudAway;}
            else timeInk=over?hudWarning:hudInk;
            int seconds=(int)Math.Max(0,Math.Round(sit/1000));
            if(fixedTime!=null){if(timeText.Text!=fixedTime)timeText.Text=fixedTime;}
            else if(hudTimeMode!=null || hudSeconds!=seconds){string text=CatSim.Fmt(sit);if(timeText.Text!=text)timeText.Text=text;}
            hudTimeMode=fixedTime;hudSeconds=seconds;
            bool fresh=now-Sim.RefreshAt<1100;
            if(fresh)timeInk=hudFresh;
            if(timeText.Foreground!=timeInk)timeText.Foreground=timeInk;
            if (Math.Floor(now / 1000) != lastStats)
            {
                lastStats = Math.Floor(now / 1000);
                double longest=Math.Max(Sim.Longest,sit),start=Math.Max(Sim.SitStart,Sim.RestUntil);
                int longestSeconds=(int)Math.Max(0,Math.Round(longest/1000));string life=Sim.LifeLabel;
                if(tipSitSeconds!=seconds || tipLongestSeconds!=longestSeconds || tipStands!=Sim.Stands || tipLastStand!=Sim.LastStand || tipStart!=start || tipWhy!=Sim.SitWhy || tipLife!=life) {
                    string ls = Sim.LastStand > 0 ? "上次站起来 " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Sim.LastStand).ToLocalTime().ToString("HH:mm") : "今天还没站起来过";
                    string from = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(start).ToLocalTime().ToString("HH:mm");
                    string why = CatSim.WhyText.ContainsKey(Sim.SitWhy) ? CatSim.WhyText[Sim.SitWhy] : "";
                    string text=life+"\n已连续坐了 " + CatSim.Fmt(sit) + "（从 " + from + " 算起 · " + why + "）\n" + ls + " · 今天最长连坐 " + CatSim.Fmt(longest) + " · 站起来 " + Sim.Stands + " 次";
                    if(!object.Equals(hud.ToolTip,text))hud.ToolTip=text;
                    tipSitSeconds=seconds;tipLongestSeconds=longestSeconds;tipStands=Sim.Stands;tipLastStand=Sim.LastStand;tipStart=start;tipWhy=Sim.SitWhy;tipLife=life;
                }
            }
            double opacity=Sim.Active?1:.4;if(standBtn.Opacity!=opacity)standBtn.Opacity=opacity;
            string content=Sim.Level<1 && fresh?"✓ UP":"UP";
            if(!object.Equals(standBtn.Content,content))standBtn.Content=content;
            Brush background=Sim.Level>=1 && Math.Floor(now/500)%2!=0?hudWarning:hudOrange;
            if(standBtn.Background!=background)standBtn.Background=background;
        }
    }
}
