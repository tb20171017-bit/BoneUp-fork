// BoneUp for Windows — animated vector office cat (C# 5).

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
using System.Windows.Shapes;
using System.Windows.Threading;

namespace BoneUp
{
    // ------------------------------------------------------------------ stage dimensions and effect colors
    public struct Col
    {
        public double R, G, B, A;
        public Col(double r, double g, double b, double a) { R = r; G = g; B = b; A = a; }
    }

    public static class PetArt
    {
        public const int W = 56, H = 50;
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

    }

    // ------------------------------------------------------------------ cat definitions
    // Older coat IDs map to the default character on load.
    public static class CatDef
    {
        public static string Resolve(string id) {return id!=null && Voice.ContainsKey(id)?id:"scar";}
        public static string HandoverLine(string current,string next,bool arriving){
            if(arriving){
                if(next=="curly")return "让一让，卷毛哥来了～";
                if(next=="scar")return "这片键盘，归我了。";
                return current=="curly"?"卷毛哥，该我啦！":"老大，该我值班啦！";
            }
            if(current=="curly")return "嘘，别弄乱我的发型。";
            return current=="scar"?"行。小鱼干留下。":"哼！别碰我的橘子！";
        }
        public static readonly Dictionary<string,string[]> Voice=new Dictionary<string,string[]> {
            {"scar",new[]{"喵。","刀疤猫","voice_meow"}},
            {"dango",new[]{"喵~","橘子团子","voice_meow_hi"}},
            {"curly",new[]{"喵嗷～","卷毛哥","voice_curly"}}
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
                if(suppressed && pulse.Down)sim.NoteBrimInput();
                if(!pulse.Down)sim.InputKeyUp(pulse.Key);
                else if(sampled && !suppressed)sim.InputKeyDown(pulse.Key,KeyLabel(pulse.Key));
            }
            if(suppressed || !sampled)sim.ReleaseHeldKeys();
            if(reconcile){for(int k=0;k<held.Length;k++)if(!held[k])sim.InputKeyUp(k);reconcile=false;}
            Pt pos; if (!GetCursorPos(out pos)) return;
            if(suppressed && sampled && (pos.X!=last.X || pos.Y!=last.Y))sim.NoteBrimInput();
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

    // Timed once by CatSim so the two drawing layers always agree on the hat position.
    internal sealed class BrimMotion
    {
        double started, interrupted, nextAllowed, due, time, leftHandoff;
        public bool Playing { get { return started!=0; } }
        public double Weight, Lift, Bow, Press, Peek, Grin, Gleam, Blink, LookX, LookY;
        public double Lean, Neck, Tilt, Sway, HatAngle, HatDrop, Breath, Tail, PawBob;

        // Use a quiet slot of the normal idle sequence, never a second independent timer.
        public void Reset() {
            ChatLeft=ChatRight=ChatBeat=ChatAccent=ChatMouth=0;
            started=interrupted=due=leftHandoff=Weight=Lift=time=0;
            Bow=Press=Peek=Grin=Gleam=Blink=LookX=LookY=Lean=Neck=Tilt=Sway=Tail=PawBob=HatDrop=HatAngle=Breath=0;
        }
        public bool TryStart(double now,double lastInput,Random random) {
            if(now<nextAllowed)return false;
            if(due==0){
                double first=lastInput+27000;
                if(first<now-150)first+=12000*Math.Ceiling((now-150-first)/12000);
                due=first+12000*random.Next(3);
            }
            if(now<due)return false;
            if(now>due+300){due=0;return false;}
            started=now;
            nextAllowed=now+6000+random.Next(180000,300001);
            return true;
        }
        public void Interrupt(double now,bool left=false) {
            due=0;
            if(!Playing)return;
            // Repeated mouse packets or key repeats never restart the blend.
            if(interrupted==0)interrupted=now;
            if(left && leftHandoff==0)leftHandoff=now;
        }
        static double Ease(double r){r=Math.Max(0,Math.Min(1,r));return r*r*r*(10+r*(-15+6*r));}
        static double SmoothReturn(double x){x=Math.Min(1,Math.Max(0,x));return x*x*(3-2*x);}
        static double Bell(double x,double a,double width){double h=(x-a)/width;return Math.Exp(-h*h);}
        double Cue(double a,double b){return Ease((time-a)/(b-a));}
        double Span(double a,double b,double c,double end){return Cue(a,b)-Cue(c,end);}
        // Share the quiet-time scheduler with the brim tip. The two paws lead in
        // and settle at different times, but both can hand back to a keystroke.
        public double ChatLeft, ChatRight, ChatBeat, ChatAccent, ChatMouth;
        void Explain(double fade,double pawFade){
            double phrase=Span(.86,1.38,4.18,4.86);
            double first=Bell(time,1.79,.16), second=Bell(time,2.31,.18);
            double last=Bell(time,3.77,.22);
            ChatLeft=Span(.55,1.39,4.14,5.05)*pawFade;
            ChatRight=Span(.74,1.61,4.31,5.24)*pawFade;
            ChatBeat=(first-.78*second+.9*last)*fade;
            ChatAccent=(Span(1.39,1.62,1.86,2.12)+Span(3.44,3.66,3.92,4.23))*fade;
            ChatMouth=(.26*phrase+first+.59*second+.78*Bell(time,3.22,.15)+last)*fade;
            double nod=Bell(time,2.49,.24)+.73*Bell(time,4.02,.22);
            double wave=Math.Sin(time*Math.PI*1.2);
            Lean=(-1.6*phrase+1.7*wave)*Weight;
            Neck=(4.3*nod-2.3*phrase+1.6*Bell(time,5.16,.19))*Weight;
            Tilt=(2.8*phrase-2.1*nod+.5*wave)*Weight;
            Sway=.14*wave*Weight;
            Breath=Math.Sin(Math.PI*time*.5);
            LookX=.19*wave;LookY=-.12*phrase;
            Blink=Math.Max(Bell(time,.42,.09),Math.Max(Bell(time,2.68,.092),Bell(time,5.24,.10)));
            Tail=4*wave-6*first;
        }

        public void Advance(double now,bool explaining) {
            if(!Playing)return;
            double age=now-started;
            if(age<0 || age>=6000 || (interrupted>0 && now-interrupted>=230)){Reset();return;}
            // Freeze the authored pose on interruption and ease it into the live input pose.
            if(interrupted==0)time=age/1000;
            double fade=interrupted==0?1:1-Ease((now-interrupted)/230);
            double pawFade=interrupted==0?1:1-SmoothReturn((now-interrupted)/178);
            if(leftHandoff>0)pawFade*=1-SmoothReturn((now-leftHandoff)/96);
            Weight=Span(0,.56,5.6,6)*fade;
            if(explaining){Explain(fade,pawFade);return;}
            Lift=Span(1.06,1.98,4.23,5.31)*pawFade;
            double hold=Span(1.06,1.94,4.66,5.35)*fade;
            Press=Span(1.98,2.54,4.42,5.13)*fade;
            Bow=(Span(1.01,2.30,2.65,3.34)*.72+Span(1.10,1.86,4.47,5.38)*.28)*fade;
            Peek=Span(2.71,3.23,5.08,5.78)*fade;
            Grin=Span(3.09,3.58,4.65,5.52)*fade;
            double release=(Bell(time,5.15,.17)-.37*Bell(time,5.43,.15))*fade;
            double phase=2*Math.PI*time/8;
            Lean=-7.5*hold+3.2*Peek+1.4*Bell(time,.96,.23)*fade;
            Neck=9*Bow+3*hold-2*Peek+1.8*Bell(time,5.2,.16)*fade;
            Tilt=-6*hold-3*Bow+2.2*Peek+.44*Math.Sin(phase)*Weight;
            Sway=.18*Math.Sin(phase)*Weight-.66*Bow+.34*Peek;
            Breath=Math.Sin(phase*2);
            HatAngle=-5*hold-12*Press+3.4*release;
            HatDrop=6*hold+16*Press-3.4*release;
            double glance=Span(2.79,3.04,5.36,5.64);
            LookX=1.5*glance-.52*Span(.8,1.1,1.62,1.99);
            LookY=-.73*glance+.42*Lift;
            Blink=Math.Max(Span(2.07,2.41,2.69,2.98),Math.Max(Bell(time,5.46,.092),Bell(time,.63,.085)));
            Gleam=Bell(time,3.37,.116)*fade;
            Tail=5*Math.Sin(time*Math.PI*.5)-12*Bell(time,3.3,.4)+6*Bell(time,3.76,.34);
            PawBob=(-2.8*Bell(time,1.86,.12)+2.4*Bell(time,5.18,.09))*pawFade;
        }
        public Point Contact(){
            Matrix hat=Matrix.Identity;
            hat.Rotate(-10-2*Sway+HatAngle);
            hat.Translate(-8+2*Sway,81+HatDrop);
            hat.Translate(0,-256);hat.Scale(1,1+.016*Breath);hat.Rotate(Tilt);hat.Translate(Lean,256+Neck);
            return hat.Transform(new Point(-60,-9));
        }
    }



    public class CatSim
    {
        const int W = PetArt.W, H = PetArt.H, FLOOR = 42, TOP = 2;
        static readonly string[][] AGE = {
            new[] { "#fff8ea", "#e3d6bd", "#a99a80" }, new[] { "#f1e6c9", "#cdbb93", "#8f7c5c" },
            new[] { "#e9d9b0", "#c4ad80", "#857152" }, new[] { "#e2cf9f", "#bba273", "#7a6648" } };
        static readonly double[] TIER_GAIN = { 1, .75, .5, .25 };
        const double REST_FRACTION = 1.0 / 12;

        public bool Tumbling; // thrown around inside the glass ball
        readonly Random rnd = new Random();

        public string Gender = "scar";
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
        public Func<bool> CanPlaySound = delegate {return true;};
        internal void CancelWakeRepeats(){queuedSounds.Clear();}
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
        public string LifeLabel {get{return Scene=="lunch"?"埋头吃猫粮":Resting?"陪你休息":Scene=="nap"?"午睡中":Scene=="gone"?"已下班":LifeHour>=18?"安静陪伴":LifeHour>=13&&LifeHour<16?"午后慢一点":"精神满满";}}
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

        double lastT, nextAction, shakeUntil, lastSave;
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
        string[] V { get { return CatDef.Voice[CatDef.Resolve(Gender)]; } }
        string Cry { get { return V[0]; } }
        string Noun { get { return V[1]; } }
        void VoiceNow() { Snd(V[2]); }
        void Groan(int d) { lastGroan = Now(); Snd("cat_toll|cat_blip"); }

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
                case "offWorkOt": a = "下班时间到了"; b = "今天加班到 " + next + "，先起来动一动"; snd = "overtime|chime"; break;
                default: return;
            }
            SayIf(a, b, kind == "wake" ? 30000 : 15000);
            CancelWakeRepeats();
            Snd(snd);
            if (kind == "wake" && !demoing && !Focus && CanPlaySound()) { double n = Now(); queuedSounds.Add(new KeyValuePair<double, string>(n + 5000, "wake")); queuedSounds.Add(new KeyValuePair<double, string>(n + 10000, "wake")); }
        }

        public void SayLater(double ms, string a, string b, int showMs) { Later(ms, () => SayIf(a, b, showMs)); }

        void BecameSkeleton(double now)
        {
            Level = 1; Scarred = true; SkelSince = now; lastAgeIdx = 0;
            if(now-lastGroan>30000)Groan(0);
            SayIf("STAND UP! " + Cry, "坐满" + DurTxt(HourMs) + "，猫猫开始犯困了，起来活动一下吧", 6000); Save();
        }

        public void StandUp()
        {
            double now = Now();
            if (previewing) { EndPreview(); return; }
            if (!Active) return;
            if(now-RefreshAt<600)return; // One reset per deliberate click, not a burst of double-clicks.
            Brim.Interrupt(now);
            CancelWakeRepeats();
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
        // Legacy particles are no longer displayed. Keep their lifetime bookkeeping:
        // offscreen parking and scripted action cleanup still wait for them to expire.
        void StepParts(double dt)
        {
            for (int i = parts.Count - 1; i >= 0; i--) {
                Part p = parts[i]; p.life += dt;
                if (p.life > p.max) parts.RemoveAt(i);
            }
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
            double earPulse=earAge>=0&&earAge<1?Math.Pow(Math.Sin(Math.PI*earAge),2)*(1+.38*Math.Sin(earAge*17)):0;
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
        public Point EyeTarget {get {Point look=Scene=="lunch"?new Point(0,.7):Scene=="nap"?new Point(0,.2):Resting?new Point(0,.12+Stretch*.3):InputSync && pointerSet ? pointer : new Point(0,.04);return Mix(look,new Point(0,-.25),FreshLift*.65);}}
        public Point MousePosition {get{return new Point(10.7+InputMX*.51,36.65+InputMY*.86);}}
        public bool UsingMouse {get{return InputSync && leftHeld==0 && InputMouseAt>=lastLeftReceived && Now()-InputMouseAt<8000;}}

        double smoothTime, mouseReachAt, mouseReturnAt, breathPhase, motionDt;
        internal double LeanToKey, ReachToKey;
        double leftRoom,rightRoom;
        internal double StrokeWeight, FollowThrough, Activity, Groom, Wash, Lick, IdleReach, Yawn, SlowBlink;
        double contact, lastGesture;
        Point gestureLeft,gestureRight;
        bool gestureWasActive;
        // Movement uses real elapsed time. The key scheduler and held key timing stay independent.
        static double Follow(double x,double target,double dt,double tau) {
            if(x==target)return x;
            double v=target+(x-target)*Math.Exp(-dt/tau);
            return Math.Abs(v-target)<.0001?target:v;
        }
        bool wasUsingMouse;
        Point mouseReachFrom, mouseReturnFrom;
        public double MouseLeanAngle {get{return catMode=="seat"?-4.6*MouseLean:0;}}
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
            if(age<130) {
                double u=age/130, q=Ease5(u);
                double speed=right?rightSpeed:leftSpeed;
                double lift=(1.65+Math.Min(2.35,Math.Abs(x-start.X)*.27))*(.45+speed);
                // Leave the old key first; ease into the next cap along a shallow arc.
                double arc=16*u*u*(1-u)*(1-u);
                return new Point(start.X+(x-start.X)*q,start.Y+(y-start.Y)*q-lift*arc);
            }
            if(age<=330)return new Point(x,y+PressDepth(age)*.55);
            double back=Ease5((age-330)/210);
            if(back>=1)return new Point(home,26);
            return new Point(x+(home-x)*back,y+(26-y)*back-1.55*Math.Sin(Math.PI*back));
        }
        void UpdateSmooth(double now)
        {
            double dt=Math.Min(.05,Math.Max(.001,(now-smoothTime)/1000));smoothTime=now;motionDt=dt;EarTurn*=Math.Exp(-dt*8);
            bool usingMouse=inputPose && UsingMouse;
            Point previousLeft=SmoothLeft;
            if(inputPose) {
                SmoothLeft=PawPosition(false,StrokeAge(false,now),leftSlot);
                SmoothRight=PawPosition(true,StrokeAge(true,now),rightSlot);
                if(usingMouse) {
                    if(!wasUsingMouse) {mouseReachAt=now;mouseReachFrom=previousLeft;mouseAttached=false;mouseReturnAt=0;}
                    Point m=MousePosition;Point target=new Point(m.X-.5,m.Y-11.14);
                    double t=Math.Max(0,Math.Min(1,(now-mouseReachAt)/178)),a=Ease5(t);
                    if(t>=1)mouseAttached=true;
                    SmoothLeft=mouseAttached?target:new Point(mouseReachFrom.X+(target.X-mouseReachFrom.X)*a,
                        mouseReachFrom.Y+(target.Y-mouseReachFrom.Y)*a-1.7*Math.Pow(Math.Sin(Math.PI*t),2));
                } else {
                    // A real keystroke retains its original timing and starts at the current paw.
                    // Only a quiet timeout needs a separate, unhurried return to the keyboard.
                    if(wasUsingMouse && KeyAge(false,now)>540) {mouseReturnAt=now;mouseReturnFrom=previousLeft;}
                    mouseAttached=false;
                    if(KeyAge(false,now)<=540)mouseReturnAt=0;
                    if(mouseReturnAt>0) {
                        double t=Math.Min(1,(now-mouseReturnAt)/240),a=Ease5(t);
                        SmoothLeft=new Point(mouseReturnFrom.X+(SmoothLeft.X-mouseReturnFrom.X)*a,
                            mouseReturnFrom.Y+(SmoothLeft.Y-mouseReturnFrom.Y)*a-.8*Math.Pow(Math.Sin(Math.PI*t),2));
                        if(t>=1)mouseReturnAt=0;
                    }
                }

            }
            // Shift only a free paw. Store the adjusted position so the next stroke
            // begins exactly where the paw was drawn, even during a quick chord.
            if(inputPose && !usingMouse && upStretchStarted==0 && !Brim.Playing){
                double gap=SmoothRight.X-SmoothLeft.X;
                double room=Math.Min(3.5,Math.Max(0,5.65-gap))*(1-Ease5(Math.Abs(SmoothLeft.Y-SmoothRight.Y)/5));
                bool freeLeft=StrokeAge(false,now)>=540,freeRight=StrokeAge(true,now)>=540;
                leftRoom=freeLeft?Follow(leftRoom,room,dt,.044):0;
                rightRoom=freeRight?Follow(rightRoom,room,dt,.044):0;
                SmoothLeft.X-=leftRoom;SmoothRight.X+=rightRoom;
            } else leftRoom=rightRoom=0;
            RestMotion(now,dt);
            // The shoulders follow the active key without delaying the toe contact.
            double leftExtent=usingMouse?0:Math.Min(1,Math.Max(0,(23-SmoothLeft.X)/8));
            double rightExtent=Math.Min(1,Math.Max(0,(SmoothRight.X-31)/8));
            double depth=Math.Min(1,Math.Max(0,(Math.Max(SmoothLeft.Y,SmoothRight.Y)-26)/8));
            bool typing=inputPose && upStretchStarted<=0 && !Brim.Playing && (heldKeys.Count>0 || now-lastKeyAt<2800);
            LeanToKey=Follow(LeanToKey,typing?rightExtent-leftExtent:0,dt,.082);
            ReachToKey=Follow(ReachToKey,typing?depth:0,dt,.091);
            double l=inputPose?PressDepth(StrokeAge(false,now)):0, rr=inputPose?PressDepth(StrokeAge(true,now)):0;
            double blend=1-Math.Exp(-dt/.10);
            SwayX+=(.37*(rr-l)-SwayX)*blend;SwayY+=(.52*(l+rr)-SwayY)*blend;
            wasUsingMouse=usingMouse;
            SmallMotions(now,dt);MouseGrip=Follow(MouseGrip,usingMouse?1:0,dt,usingMouse?.079:.065);
            MouseLean+=(MouseGrip-MouseLean)*(1-Math.Exp(-dt/.12));
            Point look=EyeTarget;double shoulder=1-Math.Exp(-dt/.245);
            ShoulderX+=(look.X*.45-ShoulderX)*shoulder;ShoulderY+=(look.Y*.12-ShoulderY)*shoulder;
            BodyLean+=(ShoulderX*.22-BodyLean)*(1-Math.Exp(-dt/.55));
            breathPhase=(breathPhase+dt*2*Math.PI/(4.3+LifeCalm*1.4+RestEase))%(2*Math.PI);
            double breathing=Math.Sin(breathPhase);
            double age=Math.Min(KeyAge(false,now),KeyAge(true,now));
            double impulse=inputPose && age<520?Pulse(age,165,104):0;
            contact=Follow(contact,impulse,dt,impulse>contact?.023:.079);
            StrokeWeight=Follow(StrokeWeight,contact,dt,.047);
            FollowThrough=Follow(FollowThrough,StrokeWeight,dt,.086);
            Activity=Follow(Activity,inputPose&&age<305?1:0,dt,.103);
            Breath+=(breathing-Breath)*(1-Math.Exp(-dt/.12));
            double head=1-Math.Exp(-dt/.114);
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
        public int FrameDelay { get { double quiet=Now()-lastInputAt;if(Scene=="lunch" && trSteps==null)return 33;if(upStretchStarted>0 || (Resting && BreakElapsed(Now())<4500)||Now()-breakReturnAt<400)return 16;return Brim.Playing || pendingKeys.Count>0 || Now()-catActionStart<6000 || quiet<1100 || trSteps!=null || actName!=null || FxList.Count>0 ? 16 : Active?33:80; } }
        public bool OffscreenIdle {get {
            double now=Now();
            return Scene=="gone" && catMode=="none" && !Active && !Commuting && !demoing && !previewing &&
                trSteps==null && timed.Count==0 && queuedSounds.Count==0 && parts.Count==0 && FxList.Count==0 &&
                !healing && !Resting && upStretchStarted<=0 && now>=shakeUntil && now>=FxShakeUntil;
        }}
        internal readonly BrimMotion Brim=new BrimMotion();
        internal bool BrimBlocked;
        internal void NoteBrimInput(){
            if(Gender!="scar" && Gender!="curly")return;
            lastInputAt=Now();Brim.Interrupt(lastInputAt);
        }
        void UpdateBrim(double now) {
            if((Gender!="scar" && Gender!="curly") || !InputSync || demoing){Brim.Reset();return;}
            if(BrimBlocked || upStretchStarted>0 || now-breakReturnAt<240 || heldKeys.Count>0 || UsingMouse ||
                pendingKeys.Count>0 || Now()-catActionStart<6000 || Level>=.65 || now-lastInputAt<15000)
                Brim.Interrupt(now);
            else if(!Brim.Playing)Brim.TryStart(now,lastInputAt,rnd);
            Brim.Advance(now,Gender=="curly");
        }
        double catActionStart;int catActionKind;
        public double EarTurn;
        static double WindowWeight(double t,double a,double b,double c,double d) {
            return Ease5((t-a)/(b-a))*(1-Ease5((t-c)/(d-c)));
        }
        static double Pulse(double t,double center,double width) {
            double x=(t-center)/width;return Math.Exp(-x*x);
        }
        void CatIdle(Pose p,double now) {
            bool forced=catActionStart>0 && now-catActionStart<6000;
            bool ready=!Brim.Playing && upStretchStarted==0 && now-breakReturnAt>=240 && inputPose &&
                heldKeys.Count==0 && !UsingMouse && (forced || (now-lastInputAt>=15000 && Level<.65));
            double phase=forced?(now-catActionStart)/1000:((now-lastInputAt-15000)%60000)/1000;
            int kind=ready && phase%12<6?(forced?catActionKind:(int)(phase/12)):-1;
            double u=phase%6;
            // Two small licks followed by a sweep across the cheek, with a pause before settling.
            double groom=kind==0?WindowWeight(u,.34,1.29,4.37,5.39):0;
            double wash=kind==0?WindowWeight(u,2.54,3.21,3.56,4.37):0;
            double lick=kind==0?Pulse(u,1.53,.126)+Pulse(u,2.13,.135):0;
            double reach=kind==1?WindowWeight(u,.46,1.65,2.53,3.95):0;
            double yawn=kind==3?WindowWeight(u,.84,1.85,2.13,3.24):0;
            double eyes=kind==4?WindowWeight(u,1.0,1.42,1.89,2.47):0;
            Groom=Follow(Groom,groom,motionDt,.056);Wash=Follow(Wash,wash,motionDt,.054);
            Lick=Follow(Lick,lick,motionDt,.039);IdleReach=Follow(IdleReach,reach,motionDt,.079);
            Yawn=Follow(Yawn,yawn,motionDt,.095);SlowBlink=Follow(SlowBlink,eyes,motionDt,.06);
            if(kind==2)EarTurn=-5*Pulse(u,1.42,.19)+2*Pulse(u,1.71,.23)-2*Pulse(u,2.21,.14);
            bool moving=groom>0||reach>0;
            if(moving){
                double arc=Math.Sin(Math.PI*groom);
                SmoothLeft=new Point(24-.91*groom-5.44*wash-3.6*arc-2.25*reach,
                    26-4.76*groom-5.46*wash-.31*lick-1.15*arc+4.7*reach);
                SmoothRight=new Point(30+2*reach,26+4.7*reach);
                gestureLeft=SmoothLeft;gestureRight=SmoothRight;lastGesture=now;
            } else if(gestureWasActive && now-lastGesture<236 && upStretchStarted==0) {
                // A real stroke or pointer reach already starts at the last visible paw.
                double k=Ease5((now-lastGesture)/236);
                if(InputLeftAt<lastGesture && !UsingMouse)SmoothLeft=Mix(gestureLeft,SmoothLeft,k);
                if(InputRightAt<lastGesture)SmoothRight=Mix(gestureRight,SmoothRight,k);
                return;
            }
            gestureWasActive=moving;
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
                var shape=new RectangleGeometry(new Rect(px,py,pw,1.42),.23,.23);shape.Freeze();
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
            double n=Now();if(!CanInput)return;FinishUpStretch(n);catActionStart=0;
            bool left=KeyPosition(SlotFor(label)).X<27;
            Brim.Interrupt(n,left || Gender=="curly");
            if(left)lastLeftReceived=n;
            if(lastReceived>0)keyInterval=.65*keyInterval+.35*Math.Min(500,n-lastReceived);
            lastReceived=n;
            if(pendingKeys.Count==64)pendingKeys.Dequeue();
            pendingKeys.Enqueue(new PendingKey{Label=label,At=n,Float=floatKey,Press=press});
            ProcessTyping(n);
        }
        public void InputMouse(int dx, int dy, bool click)
        {
            if (!CanInput) return;
            double n = Now();FinishUpStretch(n);Brim.Interrupt(n);catActionStart=0; InputMouseAt = lastInputAt = n;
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
            if (!inputPose) {
                UpdateSmooth(n); Brim.Reset();gestureWasActive=false;
                Groom=Wash=Lick=Yawn=IdleReach=SlowBlink=0;return p;
            }
            AimPaw(p,false,StrokeAge(false,n),leftSlot); AimPaw(p,true,StrokeAge(true,n),rightSlot);
            p.look=0;
            UpdateSmooth(n);
            UpdateBrim(n);
            CatIdle(p,n);
            return p;
        }
        static int BambooLen(double b) { return Rnd(5 + b * 11); }
        static int[][] BambooPaws(double b)
        {
            int n = BambooLen(b);
            return new[] { new[] { Rnd(27 + n * .35 * .5), 12 + Rnd(n * .35) }, new[] { Rnd(27 + n * .75 * .5) + 1, 12 + Rnd(n * .75) } };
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
        bool lampOn = true;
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
        // The rear pad lifts just before the forepad on the same side.
        // Each step is a world-space transfer between two fixed contacts.
        const double Flight=.375, PairDelay=.20, LeadIn=.71;
        const double ExtraBeat=Flight+PairDelay-.5;
        public static int Cycles(double distance){
            return Math.Max(2,(int)Math.Round(distance/13.5+LeadIn-ExtraBeat));
        }
        public static double StridePhase(double k,double distance){
            return k*(Cycles(distance)+ExtraBeat)*2*Math.PI;
        }
        public static double Travel(double k,double distance){
            k=Clamp(k,0,1);
            double ramp=LeadIn/(Cycles(distance)+ExtraBeat);
            double edge=Math.Min(k,1-k);
            double u=edge/ramp;
            double s=(edge<ramp?ramp*(u-Math.Sin(Math.PI*u)/Math.PI)*.5:edge-ramp*.5)/(1-ramp);
            return k>.5?1-s:s;
        }
        public static Point Foot(double k,double distance,bool front,bool far){
            if(distance<=0 || k<=0 || k>=1)return new Point();
            int count=Cycles(distance);
            double span=count+ExtraBeat;
            double lag=(far?.5:0)+(front?PairDelay:0);
            double phase=k*span-lag,ground=Travel(k,distance);
            if(phase<0)return new Point(-distance*ground,0);
            int i=(int)phase;
            if(i>=count)return new Point(distance*(1-ground),0);
            double anchor=(i+lag+(Flight+1)*.5)/span;
            double stop=i+1==count?1:Travel(anchor,distance);
            double u=(phase-i)/Flight;
            if(u>=1)return new Point(distance*(stop-ground),0);
            double start=i==0?0:Travel(anchor-1/span,distance);
            // Lift the heel before reaching forward. The wrist unfolds as the
            // toes reach the ground, with zero vertical velocity at contact.
            double arch=Math.Sin(u*Math.PI);
            double height=(front?2.18:1.76)*Math.Min(1,(stop-start)*distance/8);
            double swing=u*u*(3-2*u);
            return new Point(distance*(start+(stop-start)*swing-ground),
                height*arch*arch*(1+.28*Math.Cos(u*Math.PI)));
        }

        public double WalkTime {get;private set;}
        public double WalkDistance {get;private set;}
        Step Walk(double d,double x0,double x1)
        {
            return new Step(d, (k,n) => {
                catMode="stand";WalkTime=k;WalkDistance=Math.Abs(x1-x0);
                fx=x0+(x1-x0)*Travel(k,WalkDistance);
                CommuteSide=1;CommuteFacingRight=x1>=x0;
                CommutePhase=Math.Abs(fx-x0)*Math.PI*2/16;
                CommuteWeight=Ease5(k/.16)*(1-Ease5((k-.84)/.16));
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
        void LeaveDesk() { if (propBowl == 1) propBowl = 2; }
        void ArriveDesk() { propBowl = Scene == "lunch" ? 1 : 0; if (Scene != "overtime") propPhone = 0; sceneSince = Now(); }

        void StartMove(string from, string to)
        {
            CommuteLean=to=="out"?MouseLeanAngle:0;
            propPhone=0;camX=0;Commuting=to!="bed";CommutePhase=CommuteWeight=WalkTime=WalkDistance=0;CommuteFacingRight=true;
            CommuteSide=to=="out"?0:1;
            if(to=="bed") {Play(new List<Step>{new Step(1000,(k,n)=>{catMode="seat";seatOv=(q,nn)=>{q.blink=true;q.headBob=Rnd(k*2);};})},()=>{loc="bed";catMode="bed";});}
            else if(to=="out") {Play(new List<Step>{StandForWalk(),Walk(2100,27,84)},()=>{Commuting=false;loc="out";catMode="none";});}
            else {Play(new List<Step>{Walk(from=="bed"?1100:2200,from=="bed"?10:-30,27),SitStep()},()=>{Commuting=false;loc="desk";catMode="seat";ArriveDesk();StartAction("stretch");});}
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
                    if (propBowl != 1 && k > .3) { propBowl = 1; Burst("pop", 10); }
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
            if(Scene!=sc)Brim.Reset();
            Scene = sc; sceneSince = Now();
            if(sc!="lunch")propBowl=0;
            if(sc=="lunch") {FinishUpStretch(Now());ReleaseHeldKeys();pendingKeys.Clear();FloatingKeys.Clear();actName=null;catActionStart=0;InputMouseAt=0;}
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
                lampOn = loc != "bed";
                MealMix=sc=="lunch"?1:0;NapMix=sc=="nap"?1:0;NoonMotion(Now(),0);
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

        // Time-based lunch loop: eager bites, then a short swallow/lick, for the whole meal.
        public double MealMix,NapMix,MealLower,MealChew,MealLick,MealGulp;
        public bool NoonPose {get{return !Commuting && (Scene=="lunch"||Scene=="nap");}}
        void NoonMotion(double now,double dt) {
            if(Scene!="lunch" && Scene!="nap" && MealMix==0 && NapMix==0)return;
            double blend=1-Math.Exp(-dt/(Scene=="nap"?.54:.32));
            MealMix+=((Scene=="lunch"?1:0)-MealMix)*blend;
            NapMix+=((Scene=="nap"?1:0)-NapMix)*blend;
            if(MealMix<.001)MealMix=0;if(MealMix>.999)MealMix=1;
            if(NapMix<.001)NapMix=0;if(NapMix>.999)NapMix=1;
            double t=Math.Max(0,(now-sceneSince)/1000),cycle=t%8;
            double swallow=Ease5((cycle-5.35)/.82)*(1-Ease5((cycle-7.15)/.85));
            double bite=cycle+.025*Math.Sin(cycle*7);
            MealChew=(.5-.5*Math.Cos(bite*Math.PI*2/.41))*(1-swallow)*(1-Ease5((cycle-4.9)/.35));
            MealLick=cycle>6.68 && cycle<7.12 ? Math.Pow(Math.Sin((cycle-6.68)*Math.PI/.44),2):0;
            MealGulp=cycle>6.1 && cycle<6.75 ? Math.Pow(Math.Sin((cycle-6.1)*Math.PI/.65),2):0;
            MealLower=MealMix*(1-swallow*.65);
        }
        void LunchPose(Pose p, double now) {
            p.plx=19;p.ply=30;p.prx=35;p.pry=30;p.half=false;p.blink=false;
            p.headBob=0;p.jaw=MealLower>.7?1:0;p.lick=MealLower<.65;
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
            else if (mins >= Math.Max(1, (int)Math.Round(HourMs / 120000))) { lastGroan=now; Snd("rattle|cat_blip"); shakeUntil = now + 300; SayIf("整点啦，起来动一动 " + Cry, "已经坐了 " + mins + " 分钟", 5000); }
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
            Brim.Reset();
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
            for (int qi = queuedSounds.Count - 1; qi >= 0; qi--) if (queuedSounds[qi].Key <= now) {
                var cue=queuedSounds[qi];queuedSounds.RemoveAt(qi);
                if(now-cue.Key<1000)Snd(cue.Value);
            }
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

            // scene transitions (walking to bed, leaving, coming back) + delayed bits
            if(timed.Count>0) { var due=timed.Where(tq=>tq.Key<=now).ToList();foreach(var q in due){timed.Remove(q);q.Value();} }
            RunTr(now); if (trSteps == null) Settle();
            NoonMotion(now,dt);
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

            VisualPose=p;
            FxList.RemoveAll(f => now - f.t0 > f.life);
            StepParts(dt);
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
            Col c = PetArt.C(css);
            b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(c.A * 255), (byte)c.R, (byte)c.G, (byte)c.B)); b.Freeze();
            brushes[css] = b; return b;
        }
        static Pen Pn(string css, double w) { Pen p = new Pen(B(css), w); p.Freeze(); return p; }
        static readonly Brush sparkGold=B("#E7A645"),sparkClay=B("#D86642"),sparkLeaf=B("#83AA86");
        static readonly Pen refreshRing=Pn("#d97757",.28),refreshMint=Pn("#a5b797",.22),refreshStar=Pn("#e1b46e",.32);
        static void FillR(DrawingContext dc, double x, double y, double w, double h, string css) { if (w > 0 && h > 0) dc.DrawRectangle(B(css), null, new Rect(x, y, w, h)); }
        static double Ease(double k) { return k < .5 ? 2 * k * k : 1 - Math.Pow(-2 * k + 2, 2) / 2; }

        public FxView() { IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            if (Sim == null || Stage == null || Root == null || Sim.FxList.Count == 0 || Stage.ActualWidth <= 0) return;
            Point o;
            try { o = Stage.TranslatePoint(new Point(0, 0), this); } catch (Exception) { return; }
            double u = Stage.ActualWidth / PetArt.W, ox = o.X / u, oy = o.Y / u, W = ActualWidth / u, H = ActualHeight / u;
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
                                    dc.DrawEllipse(sparkGold,null,new Point(x,y),size*.44,size*.59);
                                } else dc.DrawEllipse(i%2==0?sparkClay:sparkLeaf,null,new Point(x,y),.27+.21*(1-p),.27+.21*(1-p));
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
        static readonly Typeface Font = new Typeface("Segoe UI Black");
        static readonly Brush Fill = FrozenBrush(Color.FromRgb(250,249,245));
        static readonly Pen Border = FrozenBorder();
        const int CacheLimit = 128;
        readonly Dictionary<string, DrawingGroup> faces = new Dictionary<string, DrawingGroup>();
        readonly ScaleTransform scale = new ScaleTransform();
        readonly TranslateTransform[] positions = new TranslateTransform[24];
        readonly RotateTransform[] rotations = new RotateTransform[24];
        static Brush FrozenBrush(Color color) {var b=new SolidColorBrush(color);b.Freeze();return b;}
        static Pen FrozenBorder() {var p=new Pen(FrozenBrush(Color.FromRgb(68,47,49)),.35);p.Freeze();return p;}
        DrawingGroup Face(string label)
        {
            DrawingGroup face;
            if(faces.TryGetValue(label,out face))return face;
            var text=new FormattedText(label,System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,Font,2.9,Brushes.SaddleBrown);
            double w=Math.Max(4.8,text.Width+1.6);
            face=new DrawingGroup();
            using(var dc=face.Open()) {
                dc.DrawRoundedRectangle(Border.Brush,null,new Rect(-w/2,-2.15,w,4.8),1.3,1.3);
                dc.DrawRoundedRectangle(Fill,Border,new Rect(-w/2,-2.6,w,4.8),1.3,1.3);
                dc.DrawText(text,new Point(-text.Width/2,-2.05));
            }
            face.Freeze();
            // Input labels are finite; also bound the cache for programmatic/custom labels.
            if(faces.Count>=CacheLimit)faces.Clear();
            faces.Add(label,face);return face;
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (Sim == null || Sim.FloatingKeys.Count == 0) return;
            if(scale.ScaleX!=Unit)scale.ScaleX=scale.ScaleY=Unit;
            dc.PushTransform(scale);
            double now = CatSim.Now();int slot=0;
            foreach (CatSim.FloatingKey k in Sim.FloatingKeys)
            {
                double age = (now - k.At) / 950;
                if (age < 0 || age > 1) continue;
                // Leave the source key first, then drift beside the face.
                double lane=k.Side<0?6.8:48.5;
                double drift=1-Math.Pow(1-age,3.45);
                double x=k.X+(lane-k.X)*drift+k.Side*1.4*Math.Sin(age*Math.PI), y=k.Y-(k.Y-21.5)*drift-8*age;
                // At most 24 live keys, matching CatSim's existing limit. Each key needs its
                // own retained transform; sharing one would move all recorded drawings together.
                if(slot==positions.Length)break;
                if(positions[slot]==null){positions[slot]=new TranslateTransform();rotations[slot]=new RotateTransform();}
                var position=positions[slot];var rotation=rotations[slot++];
                position.X=x;position.Y=y;rotation.Angle=k.Side*(age*12-5);rotation.CenterX=x;rotation.CenterY=y;
                dc.PushOpacity(Math.Min(1,Math.Min(age*14,(1-age)*3)));
                dc.PushTransform(rotation);dc.PushTransform(position);
                dc.DrawDrawing(Face(k.Text));
                dc.Pop();dc.Pop();dc.Pop();
            }
            dc.Pop();
        }
    }

    public class FluidPetView : FrameworkElement
    {
        public CatSim Sim; public double Unit=1; public bool Arms,HideDesk,HidePaws;
        public bool HandoverActor,FacingRight=true,HideBlink;
        public double SidePose,ArchPose,ArchGather,TailArch,WalkWeight,TalkPose,DeskFold;
        public Point? LookOverride;
        DrawingContext d;
        static Brush B(string c){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+c));b.Freeze();return b;}
        static readonly Brush separator=B("976F62"),mint=B("B8DAB4"),paper=B("FFF8EB"),milk=B("FFFCF4"),ink=B("442F31"),coat=B("494353"),candy=B("FF9F93"),rose=B("EC716B"),peach=B("FFC5AD"),gold=B("FFD15A"),honey=B("FF9D43"),sage=B("88BF87"),sand=B("ECD4BE"),shadow=B("F4E5D5");
        static readonly Dictionary<string,Geometry> cache=new Dictionary<string,Geometry>();
        static Geometry PathOf(string s){Geometry g;if(!cache.TryGetValue(s,out g)){g=Geometry.Parse(s);g.Freeze();cache[s]=g;}return g;}
        static readonly Dictionary<KeyValuePair<Brush,double>,Pen> pens=new Dictionary<KeyValuePair<Brush,double>,Pen>();
        static Pen P(Brush b,double w){
            var key=new KeyValuePair<Brush,double>(b,w);Pen p;
            if(!pens.TryGetValue(key,out p)){
                p=new Pen(b,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
                p.Freeze();pens.Add(key,p);
            }
            return p;
        }
        void E(Brush b,double x,double y,double rx,double ry,double w=0){d.DrawEllipse(b,w>0?P(ink,w):null,new Point(x,y),rx,ry);}
        void G(string s,Brush b,double w=0){d.DrawGeometry(b,w>0?P(ink,w):null,PathOf(s));}
        void L(string s,double w,Brush col=null){d.DrawGeometry(null,P(col??ink,w),PathOf(s));}
        void T(double x,double y){d.PushTransform(new TranslateTransform(x,y));}
        void R(double a){d.PushTransform(new RotateTransform(a));}
        void S(double a,double b){d.PushTransform(new ScaleTransform(a,b));}
        void Pop(int n=1){for(int i=0;i<n;i++)d.Pop();}
        void Rect(Brush b,double x,double y,double w,double h,double r,Pen p){d.DrawRoundedRectangle(b,p,new Rect(x,y,w,h),r,r);}
        static double Sin(double a){return Math.Sin(a);}
        static double Clamp(double a){return Math.Min(1,Math.Max(0,a));}
        static double Ramp(double x){x=Clamp(x);return x*x*(3-2*x);}

        static double Bell(double x,double a,double len){double h=(x-a)/len;return Math.Exp(-h*h);}
        double t,work,joy,beat,bounce,blink,sway,breath;

        void Star(double x,double y,double size,double rot){
          T(x,y);R(rot);S(size,size);
          G("M 0,-16 Q 2,-3 13,0 Q 2,3 0,16 Q -2,3 -13,0 Q -2,-3 0,-16 Z",gold,2.8);Pop(3);
        }
        void Fruit(){
          T(-5+2*sway,78-2*breath+beat*1.4-bounce*8);R(-10-7*sway+beat*7);
          G("M -23,-12 C -23,-25 -11,-32 0,-29 C 13,-32 24,-25 23,-11 C 23,7 -22,8 -23,-12 Z",honey,4);
          G("M 0,-29 Q 4,-49 26,-38 Q 16,-21 0,-29Z",sage,3.8);
          L("M -1,-30 L -5,-37",3.6);L("M -15,-15 Q -14,-19 -10,-20",4,paper);Pop(2);
        }
        void Face(){
          T(3*sway,164+beat*4-4*breath-joy*4+dip*31+gazeY*2);R(2.3*sway);
          for(int k=-1;k<=1;k+=2){
            S(k,1);
            E(candy,66,17,17,8);
            L("M 60,16 L 58,20 M 68,15 L 66,19",2.6,rose);
            if(closeEyes>.78) L("M 30,2 Q 42,-14 54,2",6.5);
            else if(blink>.81) L("M 33,1 Q 41,4 50,1",5.8);
            else {
              T(42+k*(3*sway+gazeX*5),-2+5*work+3*gazeY+dip*4);
              S(1,Math.Max(.1,1-blink));
              E(ink,0,0,7.8,10.7-1.5*work); E(milk,-2.35*k,-4.1,2.25,2.5);Pop(2);
            }
            L("M 104,11 L 127,6 M 105,22 L 125,26",4.3);
            Pop();
          }

          if(open>.08){
           T(0,8);S(1,open);
           G("M -10,0 C -10,25 10,25 10,0 L 0,-3Z",rose,4.3);
           E(candy,0,11.75,5.6,3.55);Pop(2);
          }
          L("M -15,5 Q -10,15 0,4 Q 10,15 15,5",4.6);Pop(2);
        }
        void Body(){
          T(Tip.Lean+shift,256+Tip.Neck+bow-raise+(1-brimWeight)*Math.Min(9,Sim.NodY*7));
          R(Tip.Tilt+tilt+(1-brimWeight)*(sway*1.5+.085*(Sim.LeftEar+Sim.RightEar)));
          S(1+.007*breath*(1-brimWeight),1+.016*breath);T(0,-256);
          if(Curly)d.PushTransform(new RotateTransform(4.5,0,158));
          string body="M -95,266 Q -108,253 -94,226 C -118,211 -120,177 -105,139 C -104,118 -100,66 -85,62 C -76,59 -56,77 -46,86 Q 0,73 46,86 C 65,69 78,58 87,62 C 101,68 104,116 105,139 C 122,181 116,211 94,226 Q 108,253 95,266 C 78,299 -78,299 -95,266 Z";
          Geometry silhouette=PathOf(body);
          d.DrawGeometry(Curly?biscuit:Mittens,null,silhouette);
          d.PushClip(silhouette);
          if(Curly){
              G("M -114,134 Q -69,122 -48,80 L -110,44 Z M 114,134 Q 69,122 48,80 L 110,44 Z",caramel);
          }else{
              G("M -114,153 Q -84,157 -61,137 C -36,115 -25,129 -2,114 Q 21,98 12,68 L -113,46Z",coat);
              G("M 34,65 Q 46,119 110,132 L 108,49 Z",coat);
          }
          G("M -95,119 Q -93,98 -86,82 Q -84,76 -78,81 L -61,97 Q -81,106 -95,119 Z",candy);
          G("M 66,96 Q 79,78 85,81 Q 92,88 95,115 Q 81,100 66,96 Z",candy);
          G("M -120,227 Q -60,226 -68,290 L -122,290Z M 75,290 Q 57,242 112,222 L 120,293 Z",TailColor);
          if(!Sim.NoonPose){if(Boss)Suit();else if(Curly)ZipJacket();}
          Pop();d.DrawGeometry(null,P(ink,5.6),silhouette);
          if(Boss){
              Hat();BossFace();
              E(gold,-103,134,8,10,3.2);E(ink,-103,134,3.5,5.5);
          }else if(Curly){Quiff();CurlyFace();}
          else{Fruit();Face();}
          if(Sim.VisualPose.lick || Sim.MealLick>.1)E(candy,8,185+dip*31,5,6);
          if(Sim.Lick>.01)E(candy,-4+4*sway,177+5*Sim.Lick,5,7*Sim.Lick);
          if(Curly)Pop();
          Pop(4);
        }
        void Tail(){
          // Keep the base attached to the hip. The bend travels toward the tip.
          double free=1-brimWeight;
          double wave=Sin(t*1.84), late=Sin(t*1.84-.86);
          double lift=Sim.TailLift+Reach*.85+Sim.Yawn*.55;
          double dx=(wave*5+Sim.TailAim*5+work*3-6*lift)*free;
          double dy=(late*7-14*lift+Sim.SwayX*3+Sim.MouseLean*5)*free;
          T(90,268);R(Tip.Tail*brimWeight+free*(2.5*wave+Sim.TailAim*3-2*lift));
          var curve=new StreamGeometry();
          using(var g=curve.Open()){
             g.BeginFigure(new Point(2,17),false,false);
             g.BezierTo(new Point(73+dx*.35,20+dy*.18),new Point(41+dx,-44+dy*.54),new Point(61+dx,-52+dy),true,false);
             g.BezierTo(new Point(69+dx,-58+dy),new Point(80+dx+late*3,-57+dy),new Point(81+dx+late*4,-46+dy),true,false);
          }
          d.DrawGeometry(null,P(ink,29),curve);d.DrawGeometry(null,P(TailColor,23),curve);
          var tip=new StreamGeometry();
          using(var g=tip.Open()){
             g.BeginFigure(new Point(61+dx,-52+dy),false,false);
             g.BezierTo(new Point(69+dx,-58+dy),new Point(80+dx+late*3,-57+dy),new Point(81+dx+late*4,-46+dy),true,false);
          }
          d.DrawGeometry(null,P(Mittens,22.6),tip);Pop(2);
        }
        // The dark side of the chest and the lifted leg share a silhouette.
        // Draw all the outlines first, then merge the coat and rounded toes.
        void Paw(Point pos,int sign){
            double x=sign*(pos.X+.5-27.6)*8,y=(pos.Y+10)*8-36;
            double grip=sign<0?Ramp((x-95)/33)*Sim.MouseGrip:0;
            double groom=sign<0?Ramp((242-y)/34)*Ramp(Sim.Groom/.56):0;
            double hat=sign<0?Tip.Lift:0;
            double arc=Sin(Math.PI*hat);
            if(hat>0){
                Point brim=Tip.Contact();
                x+=(7-brim.X-x)*hat+41*arc*(1-grip);
                y+=(brim.Y-1-y)*hat-8*arc+Tip.PawBob;
            }
            double fold=Ramp(hat/.75),up=Clamp(groom+fold);
            double reach=Reach,click=grip*Bell(CatSim.Now()-Sim.InputClickAt,55,48);
            y+=2.6*click;
            double outside=Ramp((x-26)/77);
            double shiftX=sign*(Sim.LeanToKey*10+Sim.ShoulderX*5+Sim.BodyLean*4+Sim.SwayX*2-14*Sim.MouseLean+Tip.Lean);
            double sx=52+outside*22+shiftX+4*reach;
            sx+=(66+shiftX-sx)*up;
            double sy=238+reach*12+7*Sim.ReachToKey-12*grip-5*Sim.FreshLift-2*Sim.Breath+Tip.Neck;
            sy-=up*(3+21*fold);
            double dx=x-sx,dy=y-sy;
            double r=21.1+1.6*Clamp(click+reach)-1.7*up;
            double h=17.6+up*1.4-click;
            double roll=Math.Atan2(dx,Math.Max(36,dy))*7+grip*11;
            roll+=(202+9*groom-12*Sim.Wash-roll)*up;
            Point root=new Point(sx,sy),toe=new Point(x,y);
            Point elbow=new Point(sx+dx*.36+5+6*reach+grip*9,sy+dy*.32-1-grip*7);
            Point wrist=new Point(x-dx*.16,y-dy*.42-3);
            elbow+=new Vector((sx+32+15*fold-elbow.X)*up,(sy+18-8*fold-elbow.Y)*up);
            wrist+=new Vector((x+16+18*fold-wrist.X)*up,(y+25+18*fold-wrist.Y)*up);
            double talk=sign<0?Tip.ChatLeft:Tip.ChatRight;
            if(talk>0){
                // Curl outward around the cheeks before rotating the pads toward the viewer.
                double swing=Sin(Math.PI*talk),accent=Tip.ChatBeat*sign;
                x+=((sign>0?121:122)+4*accent-x)*talk+27*swing;
                y+=((sign>0?171:148)+8*accent-y)*talk-14*swing;
                double angle=(sign>0?-5:-9)+6*accent+15*swing;
                Matrix pose=Matrix.Identity;pose.Rotate(angle);pose.Translate(x,y);
                Point shoulder=pose.Transform(sign>0?new Point(-55,61):new Point(-66,77));
                Point bend=pose.Transform(sign>0?new Point(8,84):new Point(11,98));
                Point end=pose.Transform(new Point(0,15));
                root+=(shoulder-root)*talk;
                root.Y+=Tip.Neck;
                // The raised sleeve is a quadratic arc expressed as a cubic.
                elbow+=(root+(bend-root)*(2.0/3)-elbow)*talk;
                wrist+=(end+(bend-end)*(2.0/3)-wrist)*talk;
                elbow.X+=18*swing;wrist.X+=16*swing;
                toe=new Point(x,y);toe+=(end-toe)*Ramp((talk-.35)/.6);
                sx=root.X;sy=root.Y;
                roll+=(-angle-roll)*talk;
            }
            var leg=new StreamGeometry();
            using(var g=leg.Open()){
                g.BeginFigure(root,false,false);
                g.BezierTo(elbow,wrist,toe,true,false);
            }
            S(sign,1);
            Brush fur=Mittens;
            // Keep the upper body open at the shoulder. No circular joint on the lapel.
            d.DrawGeometry(null,P(ink,44.5),leg);
            T(x,y);R(-roll);
            E(ink,0,0,r+2.4,h+2.4);Pop(2);
            d.DrawGeometry(null,P(Sleeve,37),leg);
            E(Sleeve,sx,sy,22.1,20.4);
            // Rotate the pads into view on a single opaque paw. The watch
            // stays on the sleeve, appearing only after the wrist has unfolded.
            if(talk>.18){
                double turn=Ramp((talk-.18)/.52);
                T(x,y);R(-roll);S(.76+.24*turn,.66+.34*turn);
                TalkingPaw(sign,turn,Ramp((talk-.76)/.23));Pop(4);return;
            }
            // Blend the cream marking into the leg, in the direction the paw is pointing.
            double start=.76+.115*up+(talk>0?.24*Ramp(talk/.18):0);
            Point b=root+(elbow-root)*start,c=elbow+(wrist-elbow)*start,e=wrist+(toe-wrist)*start;
            Point h1=b+(c-b)*start,h2=c+(e-c)*start;
            Point mark=h1+(h2-h1)*start;
            var sock=new StreamGeometry();
            using(var g=sock.Open()){g.BeginFigure(mark,false,false);g.BezierTo(h2,e,toe,true,false);}
            d.DrawGeometry(null,P(fur,35.8),sock);
            T(x,y);R(-roll);
            E(fur,0,0,r-1.65,h-1.65);
            T(0,h-1.65);
            double toes=Math.Pow(2*up-1,2)*(talk>0?1-Ramp(talk/.18):1);
            if(toes>.025){d.PushOpacity(toes);L("M -6,0 Q -8,-3 -6,-6 M 6,0 Q 4,-3 6,-6",2.8,ink);Pop();}
            Pop(4);
        }

        static readonly Brush burgundy=B("AD3545"), charcoal=B("393442"), ribbon=B("C04346"), scar=B("DE7464"), amber=B("FFC862"), lapel=B("635A6C"), bone=B("FFF3DB");
        bool Boss {get{return Sim.Gender=="scar";}}
        bool Curly {get{return Sim.Gender=="curly";}}
        static readonly Brush biscuit=B("F1B06E"), caramel=B("CC865B"), curls=B("2F2733"), sheen=B("574E5E"),
            jacket=B("282833"), collar=B("464655"), silver=B("CDD3DE"), warmWhite=B("FFF0D4"), cheek=B("EF906A");
        Brush Mittens {get{return Curly?warmWhite:Boss?bone:milk;}}
        Brush Sleeve {get{return Curly?jacket:Boss?charcoal:milk;}}
        Brush TailColor {get{return Curly?caramel:coat;}}
        static readonly Brush toffee=B("CE7847"), latte=B("FFE3B2"), glint=B("756777"), apricot=B("F8AB48"), liner=B("38252D"), blush=B("F98163");
        void ZipJacket(){
            G("M -125,208 Q -85,204 -69,192 L -29,221 L 27,227 L 67,191 L 117,211 L 120,305 L -115,305 Z",jacket);
            for(int j=-1;j<=1;j+=2){
                S(j,1);
                G("M 2,235 Q 47,210 64,181 Q 70,174 76,181 L 91,209 Q 54,212 2,246 Z",collar,3.6);
                L("M 10,236 Q 55,207 69,189",3.7,sheen);
                L("M 42,214 L 55,203",3.1,silver);
                Pop();
            }
            L("M 1,239 L 1,278",4.7,sheen);
            Rect(silver,-4,234,10,16,3,P(ink,2));E(jacket,1,245,1.9,2.2);
        }
        void Quiff(bool rings=true){
            T(-4+2*sway,beat-bounce*2);R(.8*sway);
            // Short swept locks, with a longer curl falling toward the raised eyebrow.
            G("M -40,76 L -32,66 L -8,78 L -28,83Z",curls);
            G("M -72,114 Q -77,93 -62,83 C -74,71 -61,54 -43,60 C -36,37 -17,42 -8,48 Q -10,40 -4,35 Q 1,46 14,44 C 35,38 43,49 44,57 C 65,49 74,66 69,79 C 88,89 78,109 74,123 L 63,104 C 49,111 38,103 37,94 C 24,98 14,90 9,81 C -4,90 -24,87 -30,79 C -38,85 -52,83 -56,99 Q -60,109 -72,114 Z",curls,4);
            L("M -58,72 C -52,64 -43,67 -43,74 M -31,59 C -19,48 -10,64 -21,67 M 3,62 Q 13,52 24,59 M 24,77 C 33,90 45,76 36,70 M 54,76 C 70,83 58,98 51,91",5.2,sheen);
            L("M -29,57 Q -24,54 -20,56 M 12,58 L 16,58",3,glint);
            Pop(2);
            if(!rings)return;
            for(int k=-1;k<=1;k+=2){
                S(k,1);
                const string ring="M 100,123 C 90,140 115,146 111,126";
                L(ring,9.4,liner);L(ring,4.9,silver);E(milk,109,136,2.4,2.2);
                if(k==1)E(milk,101,113,4.6,4.6,2.6);
                Pop();
            }
        }
        void CurlyFace(){
            for(int k=-1;k<=1;k+=2){
                S(k,1);L("M 90,164 L 122,154 M 94,175 L 120,180",4.7,liner);Pop();
            }
            T(-8+4*sway,150+beat*2-3*breath+4*Reach+dip*31+gazeY*2);R(1.5*sway);
            G("M -55,34 Q -50,24 -32,20 Q -19,17 -12,8 Q -4,-2 5,8 Q 12,15 27,17 Q 52,19 55,31 C 50,52 26,66 -4,66 Q -44,63 -55,34 Z",latte);
            for(int k=-1;k<=1;k+=2){
                S(k,1);E(blush,69+k*5,20,13,6.2);
                L("M 65,19 L 63,22 M 72,18 L 70,21",2.2,peach);Pop();
            }
            // A high left brow, lower at the nose on the other side.
            G("M -66,-24 Q -57,-46 -31,-34 Q -26,-31 -30,-28 Q -31,-26 -37,-28 Q -54,-34 -66,-24 Z",curls);
            G("M 24,-24 Q 41,-41 60,-22 Q 45,-31 29,-20 Q 24,-17 24,-24 Z",curls);
            for(int k=-1;k<=1;k+=2){
                S(k,1);T(40-2*k*sway,work*1.8+(k<0?-1:0));
                if(blink>.84)L("M -14,2 Q 0,-12 16,1",5.8);
                else {
                    S(1,(k<0?.74:1.09)*Math.Max(.08,1-blink));
                    const string lid="M -17,0 Q -3,-16 17,-4 C 15,9 -6,16 -17,0 Z";
                    G(lid,apricot,3.6);d.PushClip(PathOf(lid));
                    E(curls,-2+k*(gazeX*5+sway),0+gazeY*2,10.5,11.5);
                    E(milk,-2+k*(gazeX*5+sway-3),-2.7+gazeY*2,2.7,2.7);Pop();
                    L("M -17,0 Q -3,-16 19,-4",5.3,liner);Pop();
                }
                Pop(2);
            }
            T(-4,2);
            T(0,24);R(-3);S(1,.68+.32*Math.Min(1,Tip.ChatMouth)+.23*open);
            G("M -18,1 Q 1,-8 20,-3 C 16,23 -11,30 -18,1 Z",liner,2.5);
            G("M -10,13 Q -2,4 10,12 Q 1,23 -10,13 Z",rose);
            G("M 5,-1 L 10,7 L 14,-3 Z",milk);
            Pop(3);
            G("M -8,49 Q -2,52 9,47 Q 6,57 -1,58 Q -7,57 -8,49 Z",curls);
            G("M -32,27 Q -24,10 -5,14 L -1,16 C 11,10 23,12 30,23 Q 20,20 15,23 Q 3,26 -1,20 Q -7,27 -19,24 Q -25,23 -32,27 Z",curls,1.7);
            G("M -8,7 Q 0,4 7,7 Q 6,11 -1,14 Q -7,11 -8,7Z",liner,1.9);
            E(milk,9,7,2.6,2.6,1.3);
            Pop(3);
        }

        void TalkingPaw(int k,double turn,double cuff){
            if(cuff>0){
                d.PushOpacity(cuff);
                L("M -15,40 Q 4,47 17,39",k==1?11:6,silver);
                if(k==1){E(silver,2,43,12,12,2.5);E(collar,2,43,8,8);L("M 2,38 L 2,43 L 6,45",2.4,milk);}
                Pop();
            }
            G("M -19,6 C -34,-5 -23,-17 -17,-16 C -13,-31 -1,-29 3,-23 C 11,-30 20,-21 20,-14 Q 30,-11 26,2 Q 23,23 7,27 Q -9,31 -19,6 Z",warmWhite,4.5);
            d.PushOpacity(turn);
            L("M -18,-16 L -14,-10 M 3,-23 L 5,-16 M 20,-14 L 19,-9",3);
            G("M -12,4 Q -9,-6 -2,-1 Q 5,-3 6,6 Q 12,17 0,16 Q -10,15 -12,4 Z",peach);
            Pop();
        }
        void Hat(){
            T(-8+2*sway,81+beat*3-bounce*4+Tip.HatDrop+Reach*4);
            R(-10-2*sway+beat*1.6+Tip.HatAngle+1.2*Sim.FollowThrough);
            G("M -44,-5 L -36,-48 C -34,-61 -18,-50 -3,-50 C 9,-50 29,-63 33,-49 L 44,-3 Z",charcoal,5);
            G("M -40,-29 Q 2,-20 39,-29 L 42,-9 Q 1,-1 -43,-10 Z",burgundy,3);
            G("M -62,-11 Q -36,-6 0,-8 Q 41,-8 61,-15 C 70,-17 71,-8 63,-4 C 38,8 -37,9 -63,-1 Q -71,-8 -62,-11 Z",coat,4.6);
            G("M -20,-42 Q -2,-33 20,-44 Q 3,-27 -20,-42 Z",lapel);
            G("M 22,-26 L 29,-19 L 22,-11 L 15,-18 Z",gold,2.4);
            Pop(2);
        }
        void BossFace(){
            double peek=Tip.Peek,grin=Tip.Grin;
            T(4*sway+4*peek,163+beat*2-(3-brimWeight)*breath+4*Reach+dip*31+gazeY*2+6*Tip.Bow); R(1.25*sway+1.6*peek);
            // A single stylised notch, interrupted by the lid.
            G("M 66,-47 L 57,-18 L 61,-19 L 31,34 L 39,5 L 34,6 Z",scar);
            for(int side=-1;side<=1;side+=2){
                S(side,1);
                E(peach,72,16,12,5);
                L("M 98,10 L 123,3 M 99,21 L 124,23",4.6);
                T(43-2.4*Math.Max(0,side*sway),-1+work*2-(side==1?3:0)*peek);
                if(peek>0)R((side==1?12:6)*peek);
                if(blink>.87) {
                    if(closeEyes>.72)L("M -15,1 Q 1,-12 15,-2",6);
                    else L("M -13,1 Q 0,6 15,-3",5.5);
                } else {
                    S(1,Math.Max(.08,(1-blink)*(1+(side==1?.21:-.11)*peek)));
                    const string lid="M -16,-2 C -15,15 13,17 15,-9 Z";
                    G(lid,amber,3.6);
                    d.PushClip(PathOf(lid));
                    E(ink,side*(gazeX*4+sway*1.6)-2,0+gazeY*2,6.1,10.5); Pop();
                    L("M -17,-2 Q -1,-4 19,-10",5.3);
                    Pop();
                }
                Pop(peek>0?3:2);
            }
            G("M -6,4 Q 0,2 6,4 L 0,9 Z",ink,2.8);
            if(open>.08){
                T(0,12);S(1,open);
                G("M -13,0 Q -2,30 14,-3 Z",rose,3.9);
                Pop(2);
            }
            if(grin>0){T(0,10);R(-10*grin);S(1+.19*grin,1+.13*grin);T(0,-10);}
            G("M 7,13 L 12,22 L 17,9 Z",milk,2.65);
            L("M -14,14 Q -6,15 0,10 Q 12,17 22,6",4.6);
            if(grin>0)Pop(4);
            Pop(2);
        }
        void Suit(){
            G("M -103,212 Q -73,203 -43,209 L -11,251 L 11,251 L 43,209 Q 73,203 103,212 L 101,288 L -103,288 Z",charcoal);
            G("M -83,208 L -55,195 L -28,232 L -76,226 L -65,216 Z M 83,208 L 55,195 L 28,232 L 76,226 L 65,216 Z",lapel,3.4);
            G("M -11,215 L 11,215 L 6,226 L 12,244 L 0,255 L -12,244 L -6,226 Z",ribbon,3);
            L("M -5,226 L 5,226",2.8);
            E(gold,-75,214,4.2,4.2,1.8);
        }


        DrawingGroup keyboardDrawing;
        TranslateTransform[] keyOffsets;
        GeometryDrawing[] keyFaces;
        Brush[] restingKeys;
        void CacheKeyboard(){
            if(keyboardDrawing!=null)return;
            int count=CatSim.Keys.Length;
            keyboardDrawing=new DrawingGroup();
            keyOffsets=new TranslateTransform[count];keyFaces=new GeometryDrawing[count];restingKeys=new Brush[count];
            DrawingContext parent=d;
            using(d=keyboardDrawing.Open()){
                E(shadow,3,354,136,10);
                G("M -110,251 Q -109,246 -104,246 L 104,246 Q 110,246 111,252 L 124,339 Q 126,354 117,354 L -117,354 Q -126,354 -124,339Z",peach,4.1);
                G("M -110,251 Q -109,246 -104,246 L 104,246 Q 110,246 111,252 L 124,339 Q 125,345 117,345 L -117,345 Q -125,345 -124,339Z",sand,3.6);
                Pen sep=P(separator,1.8);
                for(int j=0;j<count;j++){
                    var key=CatSim.Keys[j];double x=(key.X-27.6)*8,y=key.Y*8-36;
                    Brush cap=key.Width>1.9?peach:milk;
                    if(key.Label=="SPACE"||key.Label.StartsWith("F")&&key.Label.Length>1&&key.Label.Length<4&&j%3==0)cap=mint;
                    if(key.Label=="ESC"||key.Label=="ENTER")cap=candy;
                    if(key.Label=="BACK"||key.Label=="WIN")cap=gold;
                    restingKeys[j]=cap;
                    var shape=new RectangleGeometry(new Rect(x+.5,y+1,key.Width*8-1,10),2.9,2.9);shape.Freeze();
                    keyFaces[j]=new GeometryDrawing(cap,sep,shape);
                    keyOffsets[j]=new TranslateTransform();
                    d.PushTransform(keyOffsets[j]);d.DrawDrawing(keyFaces[j]);Pop();
                }
            }
            d=parent;
        }
        void Board(){
            CacheKeyboard();
            for(int i=0;i<keyFaces.Length;i++){
                double push=Sim.KeyDepth(i);
                if(keyOffsets[i].Y!=push*3)keyOffsets[i].Y=push*3;
                Brush b=push>.08?(restingKeys[i]==gold?honey:gold):restingKeys[i];
                if(keyFaces[i].Brush!=b)keyFaces[i].Brush=b;
            }
            d.DrawDrawing(keyboardDrawing);
            Point m=Sim.MousePosition;
            T((m.X-27.6)*8,m.Y*8-36+2*Bell(CatSim.Now()-Sim.InputClickAt,55,48));
            E(shadow,0,22,25,7);R(14);
            G("M -19,2 C -19,-31 19,-33 19,2 C 19,31 -19,31 -19,2Z",milk,4.2);
            L("M 0,9 L 0,20",2.3);Rect(candy,-3.5,4,7,10,3,P(ink,2.2));Pop(2);
        }

        double gazeX,gazeY,lastPaint,dip,open;
        double pointerX,pointerY,brimWeight;
        double bow,raise,tilt,shift,closeEyes;
        double Reach {get{return Math.Max(Sim.Stretch,Sim.IdleReach);}}
        BrimMotion Tip {get{return Sim.Brim;}}
        void ReadPose(double now){
            t=now/1000;
            double dt=Math.Min(.12,Math.Max(.001,(now-lastPaint)/1000));lastPaint=now;
            Point look=LookOverride??Sim.EyeTarget;
            double follow=1-Math.Exp(-dt/.085);
            pointerX+=(look.X-pointerX)*follow;pointerY+=(look.Y-pointerY)*follow;
            brimWeight=Tip.Weight;
            gazeX=pointerX+(Tip.LookX-pointerX)*brimWeight;
            gazeY=pointerY+(Tip.LookY-pointerY)*brimWeight;
            beat=Sim.StrokeWeight;
            bounce=Sim.FollowThrough*.84+Sim.FreshLift;
            work=Sim.Activity;
            breath=Sim.Breath;
            joy=Math.Max(Sim.Stretch,Sim.FreshLift);
            double desk=Sim.VisualMode=="seat" && !Sim.NoonPose && !HandoverActor ? 1-brimWeight:0;
            double reach=Reach;
            bow=desk*(7*Sim.ReachToKey+23*reach+11*Sim.Groom+5*Sim.Lick+3*beat-1.5*Sim.FollowThrough);
            raise=desk*(10*Sim.FreshLift+13*Sim.Yawn);
            tilt=desk*(-4*Sim.Groom+7*Sim.Wash-4*Sim.Yawn+2.1*Sim.SwayX-1.5*Sim.MouseLean
                +2.2*reach-2.4*Sim.FreshLift);
            shift=desk*(10*Sim.LeanToKey+5*Sim.ShoulderX+4*Sim.BodyLean+4*Sim.NodX-5*Sim.Groom+7*Sim.Wash);
            gazeX+=desk*(-.38*Sim.Groom-.27*Sim.Wash);
            gazeY+=desk*(.64*Sim.Groom+.5*work+.38*reach);
            dip=Sim.NoonPose?Sim.MealLower:0;
            double phase=now%5200;
            blink=HideBlink?0:Bell(phase,3700,74);
            if(Sim.NoonPose)blink=Math.Max(blink,Math.Max(Sim.NapMix,Sim.MealGulp));
            else if(Sim.VisualPose.blink&&Sim.Level>=1)blink=1;
            else if(Sim.VisualPose.half)blink=Math.Max(blink,.38);
            blink=Math.Max(blink,desk*Math.Max(Math.Max(Sim.Yawn,Sim.SlowBlink),Math.Max(.39*Sim.Groom+.57*Sim.Wash,.68*Sim.IdleReach)));
            closeEyes=Ramp((joy-.24)/.44);
            blink=Math.Max(blink,closeEyes);
            if(Sim.VisualPose.happy){joy=Math.Max(joy,.78);closeEyes=blink=1;}
            sway=Sim.ShoulderX+Sim.SwayX*1.6+Sim.NodX+gazeX*.6+Sin(t*1.63)*.16;
            if(brimWeight>0){
                breath+=(Tip.Breath-breath)*brimWeight;
                blink+=(Tip.Blink-blink)*brimWeight;
                sway=sway*(1-brimWeight)+Tip.Sway;
            }
            open=Math.Max(joy,Math.Max(TalkPose,Sim.NoonPose?Sim.MealChew*dip:Sim.VisualPose.jaw>0?.76:0));
            open=Math.Max(open,Math.Max(Sim.Yawn,Sim.Lick*.68));
            if(!Boss&&!Sim.NoonPose&&!HandoverActor)open=Math.Max(open,.51*Bell(now%11400,5000,390));
        }
        static readonly Dictionary<string,DrawingImage> icons=new Dictionary<string,DrawingImage>();
        public static FrameworkElement Portrait(string id) {
            id=CatDef.Resolve(id);DrawingImage icon;
            if(!icons.TryGetValue(id,out icon)){
                var view=new FluidPetView{Sim=new CatSim{Gender=id},HideBlink=true};
                var drawing=new DrawingGroup();
                using(view.d=drawing.Open()){
                    view.d.PushClip(new EllipseGeometry(new Point(0,122),126,121));
                    view.Body();view.Pop();
                }
                icon=new DrawingImage(drawing);icon.Freeze();icons[id]=icon;
            }
            return new Image {Source=icon,Width=36,Height=33,Stretch=Stretch.Uniform};
        }
        void FrontPaws(){
            Pose pose=Sim.VisualPose;
            Point left=Sim.SmoothInput||Sim.Commuting?Sim.SmoothLeft:new Point(pose.plx,pose.ply);
            Point right=Sim.SmoothInput||Sim.Commuting?Sim.SmoothRight:new Point(pose.prx,pose.pry);
            if(left.Y>right.Y){Paw(right,1);Paw(left,-1);}
            else {Paw(left,-1);Paw(right,1);}
            if(Tip.ChatAccent>.01){
                d.PushOpacity(Tip.ChatAccent);
                L("M -155,115 L -168,103 M -163,134 L -181,132 M 157,140 L 169,126 M 162,158 L 179,154",6,toffee);
                Pop();
            }
            if(Tip.Gleam>.01)Star(136+4*Tip.Peek,123-10*Tip.Peek,Tip.Gleam*.94,10);
        }
        void Noon(){
            double meal=Sim.MealMix,nap=Sim.NapMix,amount=meal+nap;
            if(Arms){
                if(!HideDesk && amount<.35){T(0,155*Ramp(amount/.35)); Board();Pop();}
                if(meal>.36) Bowl(Ramp((meal-.36)/.6));
                return;
            }
            E(shadow,0,298,120,9);
            T(-15*nap,5+12*meal+49*nap+28*dip-3*Sim.MealGulp);
            S(1,1-.16*nap-.145*meal);
            if(nap<.77) {d.PushOpacity(1-Ramp(nap/.77));T(0,-44*meal);Tail();Pop(2);}
            Body();Pop(2);
            if(nap>.23){
                d.PushOpacity(Ramp((nap-.23)/.5));
                G("M 78,230 C 115,215 135,277 85,288 C 63,294 19,294 9,279 C 0,257 40,259 62,258 Q 90,258 78,230 Z",TailColor,5);
                Pop();
            }
            for(int k=-1;k<=1;k+=2){
                T(k*(87-64*nap)-46*nap,270+10*nap);
                E(Curly?warmWhite:milk,0,0,21,14,4.4);L("M -7,12 L -7,6 M 5,12 L 5,6",3.6);Pop();
            }
        }
        void Bowl(double show){
            T(0,142*(1-show));
            E(peach,0,249,71,18,4);
            for(int j=-5;j<=5;j++){
                double h=246+Math.Abs(j)*1.75;
                if(j==0)h-=Sim.MealChew*6;
                E(j%2==0?honey:scar,j*11.5,h,8,7,2.9);
            }
            G("M -72,249 Q 0,267 72,249 L 62,285 Q 59,297 45,297 L -45,297 Q -59,297 -62,285 Z",Boss?burgundy:candy,4.6);
            E(milk,0,281,10,6);
            for(int j=-1;j<=1;j++)E(milk,j*9,269+Math.Abs(j)*3,3.4,4);
            Pop();
        }
        protected override void OnRender(DrawingContext dc){
            if(Sim==null)return;
            d=dc;double now=CatSim.Now();
            try {
                S(Unit,Unit);
                bool commute=!Arms&&Sim.Commuting;
                if(HandoverActor||commute){
                    if(commute){
                        SidePose=Sim.CommuteSide;TravelTime=Sim.WalkTime;TravelLength=Sim.WalkDistance;
                        WalkWeight=Sim.CommuteWeight;
                        FacingRight=Sim.CommuteFacingRight;ArchPose=ArchGather=TailArch=TalkPose=0;
                        Point gaze=Sim.EyeTarget;
                        LookOverride=new Point((FacingRight?1:-1)*SidePose*.85+gaze.X*(1-SidePose),gaze.Y*(1-SidePose));
                        T(Sim.VisualX-27,0);dc.PushTransform(new RotateTransform(Sim.CommuteLean*(1-SidePose),27.4,40));
                    }
                    ReadPose(now);DrawHandover(dc);if(commute)Pop(2);Pop();return;
                }
                LookOverride=null;
                T(27.6,4.5);S(.125,.125);
                if(Sim.NoonPose){
                    ReadPose(now);dc.PushClip(stage);Noon();Pop();
                } else if(Arms){
                    T(-Sim.VisualCamera*8,0);
                    if(!HideDesk && Sim.VisualCamera<56){
                        double fold=Sim.Commuting?Sim.CommuteSide:DeskFold;
                        if(fold<1){
                            if(fold>0){T(0,354);S(1-.1*fold,1-.74*fold);T(0,-354);dc.PushOpacity(1-Ramp(fold));}
                            Board();if(fold>0)Pop(4);
                        }
                    }
                    if(Sim.Commuting||HidePaws) {
                        double visibility=1-Ramp(((Sim.Commuting?Sim.CommuteSide:DeskFold)-.03)/.37);
                        if(visibility>0){
                            // Bring the front paws out from the chest onto the keys.
                            T(0,232);S(.74+.26*visibility,.64+.36*visibility);T(0,-232);
                            dc.PushOpacity(Ramp(visibility/.34));FrontPaws();Pop(4);
                        }
                    } else if(Sim.VisualMode=="seat")FrontPaws();
                    Pop();
                } else if(Sim.VisualMode!="none"){
                    ReadPose(now);
                    T((Sim.VisualMode=="seat"?-Sim.VisualCamera:Sim.VisualX-27.5)*8,0);
                    dc.PushTransform(new RotateTransform(Sim.MouseLeanAngle,0,260));
                    Tail();Body();
                    if(Sim.VisualMode!="seat"){
                        E(Curly?warmWhite:milk,-48,278,21,14,4);E(Curly?warmWhite:milk,48,278,21,14,4);
                    }
                    Pop(2);
                }
                Pop(3);
            } finally {d=null;}
        }
        static readonly RectangleGeometry stage=new RectangleGeometry(new Rect(-220,-36,448,400));

        internal double TravelTime,TravelLength,Turn,Hop,Tap,Spark,Reaction,Attention;
        Brush WalkFur {get{return Curly?biscuit:Mittens;}}
        static void Curve(StreamGeometryContext g,double a,double b,double c,double e,double x,double y){
            g.BezierTo(new Point(a,b),new Point(c,e),new Point(x,y),true,false);
        }
        // Draw the feet from the ground up. The upper edge is open so that the
        // thigh and chest share the torso colour without an outline at the joint.
        void Pad(bool front,bool far,double root,double top,double side){
            Point step=CatSim.Foot(TravelTime,TravelLength,front,far);
            double reach=front&&!far?Tap:0;
            double lift=8*step.Y;
            double spread=.52+.48*side;
            double x=(front?54:-72)*spread+(far?16:-6)+8*step.X;
            double y=-(far?7:0)-lift-9*(1-side)*(front?0:1);
            x+=(151-x)*reach;
            y-=26*reach+12*Sin(reach*Math.PI);
            double heel=x-17, toe=x+21;
            double elbow=(root+x)*.5-(front?11:23)-lift*.4;
            double h=(top+y)*.5;
            var path=new StreamGeometry();
            using(var g=path.Open()){
                g.BeginFigure(new Point(root-(front?20:26),top),true,false);
                if(front){
                    Curve(g,root-22,top+18+reach*40,elbow-17+reach*10,h+11+reach*26,heel,y-12+reach*7);
                }else{
                    Curve(g,root-35,top+24,elbow-8,h-7,heel,y-12);
                }
                Curve(g,heel+1,y-2,x-10,y,x,y);
                Curve(g,x+13,y,toe,y-1,toe,y-9);
                Curve(g,toe+2*reach,y-17-7*reach,x+16,y-23-10*reach,x+10,y-22-10*reach);
                if(front)Curve(g,elbow+20+8*reach,h+1-2*reach,root+23,top+26,root+18,top);
                else Curve(g,elbow+21,h+2,root+36,top+32,root+25,top);
            }
            path.Freeze();
            d.DrawGeometry(far?(Curly?caramel:sand):WalkFur,null,path);
            if(Curly){
                d.PushClip(path);E(far?sand:warmWhite,x,y-4-9*reach,28,17+5*reach); Pop();
            }
            d.DrawGeometry(null,P(ink,5.4),path);
            if(!far){T(x,y);L("M 9,-2 Q 8,-6 11,-9",3.2);Pop();}
        }
        void Plume(double hip,double high,double wave,double side){
            double stretch=TailArch;
            double wrap=1-Ramp((side-.28)/.60);
            double x=(-136+wave*6+stretch*14)*(1-wrap), y=high-83-38*stretch+wave*10+wrap*68;
            var plume=new StreamGeometry();
            using(var g=plume.Open()){
                g.BeginFigure(new Point(hip,high),false,false);
                Curve(g,hip-67*(1-wrap),high+4,x-6,y+43,x,y);
                Curve(g,x+2,y-28,x+27,y-28,x+26,y-6);
            }
            plume.Freeze();
            d.DrawGeometry(null,P(ink,33),plume);d.DrawGeometry(null,P(TailColor,22),plume);
            T(x,y);L("M 5,-14 C 13,-26 27,-20 26,-6",22,Mittens);Pop();
        }
        void ProfileHead(double ear,double eyelid,double rotate){
            Brush cap=Curly?caramel:coat;
            // The second ear peeks over the forehead. The muzzle projects past
            // the brow and the cheek runs right down into the ruff.
            T(38+16*rotate,-42);R(ear*.48+rotate*10);
            G("M -23,-6 Q -2,-42 12,-38 Q 21,-34 20,19 Z",cap,5.6);
            G("M 1,-18 L 10,-29 L 14,-10 Z",candy);Pop(2);
            const string head="M -83,2 C -83,-40 -47,-69 3,-66 C 49,-65 73,-42 76,-9 Q 77,-1 82,4 C 94,16 82,36 71,44 C 56,56 33,64 4,64 C -48,64 -85,48 -86,22 Q -87,12 -83,2Z";
            G(head,WalkFur);
            d.PushClip(PathOf(head));
            G("M -92,10 Q -63,13 -41,-9 C -14,-31 24,-12 44,-64 L -68,-81 Z",cap);
            if(Curly)G("M -43,63 Q 17,41 39,24 Q 55,4 96,9 L 92,73 Z",latte);
            Pop();L(head,5.6);
            T(-47-5*rotate,-27);R(ear-rotate*7);
            G("M -27,29 C -31,2 -39,-46 -28,-50 Q -18,-55 23,-13",cap,5.6);
            G("M -20,8 Q -26,-12 -24,-35 Q -16,-33 5,-13 Q -10,-8 -20,8Z",candy);Pop(2);
            if(Boss){T(10-12*rotate,-119);R(14-rotate*13);S(.81,.81);Hat();Pop(3);}
            else if(Curly){T(16-15*rotate,-111);R(5);S(.69,.69);Quiff(false);Pop(3);}
            else{T(4-4*rotate,-121);S(.86,.86);Fruit();Pop(2);}
            if(Curly||Boss){
                E(Curly?silver:gold,-72,-12,8,10,3);E(ink,-72,-12,3.5,5.5);
                if(Curly)E(milk,-65,-4,3,3);
            }
            // During a turn the nose comes in from the contour, and the
            // second cheek and lid become visible beyond it.
            if(rotate>.16){
                double reveal=Ramp((rotate-.16)/.64);
                T(78-28*rotate,4);S(.06+.80*reveal,.06+.94*reveal);
                E(Curly?blush:Boss?peach:candy,17,16,11,5);
                if(eyelid>.82)L("M -12,2 Q -1,-11 11,1",5);
                else{
                    S(1,1-eyelid);
                    if(Boss)G("M -15,-2 L 17,-7 Q 10,11 -1,9 Q -14,8 -15,-2Z",amber,4);
                    E(ink,0,0,Boss?5:8,Boss?6:10);E(milk,3,-3,2,2);Pop();
                }
                Pop(2);
            }
            T(-56*rotate,0);
            E(Curly?blush:Boss?peach:candy,7,20,15,6.8);
            if(!Boss)L("M 2,18 L 0,22 M 10,18 L 8,22",2.4,rose);
            T(15*rotate,0);L("M -29,19 L -55,15 M -31,28 L -53,32",3.6);Pop();
            if(Boss)G("M 50,-34 L 44,-12 L 49,-14 L 23,31 L 30,10 L 25,12 Z",scar);
            if(Curly)L("M 16,-16 Q 28,-30 45,-19",6.4,curls);
            T(34,4);
            if(eyelid>.82)L("M -12,2 Q -1,-11 11,1",5);
            else{
                S(1,1-eyelid);
                if(Boss){
                    G("M -17,-7 L 15,-2 Q 11,12 -2,9 Q -14,8 -17,-7Z",amber,4.5);
                    E(ink,5,2,4.6,7);L("M -19,-8 L 16,-3",4);
                }else if(Curly){
                    G("M -14,1 Q 0,-14 14,0 Q 1,13 -14,1Z",milk,3.7);
                    E(curls,4,0,7,7);
                }else E(ink,2,0,9.4,11.7);
                E(milk,5,-3,2.4,2.4);Pop();
            }
            Pop();
            T(-8*rotate,0);
            G("M 73,2 Q 87,0 87,6 L 81,12 Q 74,11 73,2Z",ink);
            T(65,22);
            if(TalkPose>.04){
                S(1,TalkPose);
                G("M -13,-2 Q -3,3 9,-3 Q 5,21 -5,18 Q -13,17 -13,-2Z",burgundy,3.7);
                G("M -10,12 Q -7,7 2,12 Q -5,21 -10,12Z",candy);Pop();
            }
            if(Boss)G("M -13,0 L -8,9 L -4,2Z",milk,2.6);
            L("M -18,-4 Q -9,6 5,-1 L 12,-8",3.9);
            if(Curly){
                G("M -33,-2 Q -15,-17 1,-13 Q 10,-16 14,-9 Q 7,-6 -2,-8 Q -16,1 -33,-2Z",curls,2.8);
                G("M -22,18 L -9,17 Q -18,31 -22,18 Z",curls);
            }
            Pop(3);
        }
        void DrawHandover(DrawingContext dc) {
            double yaw=SidePose*Math.Abs(2*Turn-1);
            double side=Ramp(yaw), pivot=4*Turn*(1-Turn);
            double a=ArchPose, gather=ArchGather;
            double phase=CatSim.StridePhase(TravelTime,TravelLength);
            double swayHip=WalkWeight*Sin(phase), swayChest=WalkWeight*Sin(phase-1.47);
            double bounceHip=WalkWeight*Math.Cos(phase*2-.25), bounceChest=WalkWeight*Math.Cos(phase*2-2.77);
            double hip=-59*(.52+.48*side), shoulder=55*(.52+.48*side)+Tap*15;
            double ha=-78+4*bounceHip-24*a+12*gather+3*swayHip;
            double sh=-85+4*bounceChest-9*a+17*gather-3*swayChest+4*Tap;
            double spine=(ha+sh)*.5-55-59*a-1.8*Sin(t*3.2), tummy=(ha+sh)*.5+51-21*a;
            double blinkTurn=1-Ramp(Math.Abs(yaw-.40)/.30);
            double eyelid=Math.Max(Math.Max(Reaction,Ramp((Tap-.68)/.31)),blinkTurn);
            T(27.4,40.6);S(.125,.125);
            // Move the desk tail behind the rump during the turn. At the
            // midpoint the cat faces the viewer, with both paws pointing out.
            double stand=Ramp((SidePose-.06)/.30);
            if(stand<1){
                T(1.6-158*stand,-288.8-55*stand);Tail();Pop();
            }
            if(yaw<=.36){
                double dir=FacingRight?1:-1;
                double center=dir*side*46;
                double width=1-.255*stand;
                double dip=Sin(Math.PI*stand)*9;
                if(stand>0){
                    E(shadow,0,1+Hop*45,84*stand,7*(1-Hop*.67));
                    for(int i=-1;i<=1;i+=2){
                        T(center*.35+33*i,-2-11*(1-stand)+Math.Min(0,dir*i)*side*6-10*pivot*Math.Max(0,dir*i));
                        S(i,1);
                        G("M -19,-59 Q -14,-33 -19,-19 C -26,4 -18,2 3,2 C 29,2 16,-14 22,-58 Z",Mittens,5.3);
                        L("M -6,0 Q -7,-6 -5,-9 M 6,0 Q 5,-5 7,-8",3);
                        Pop(2);
                    }
                }
                T(1.6+center,-132+dip+9*stand+8*pivot);
                R(dir*side*8);S(width,width);T(0,-156.8);
                blink=Math.Max(blink,blinkTurn);closeEyes=Math.Max(closeEyes,blinkTurn);
                open=0;
                Body();Pop(6);return;
            }
            S(FacingRight?1:-1,1);
            double span=.96+.04*side;
            E(shadow,0,1+Hop*45,104*span,8*(1-Hop*.67));
            S(span,1);
            Plume(hip,ha,Sin(phase-2.3)*WalkWeight+.5*Sin(t*3.3),side);
            Pad(false,true,hip,ha,side);Pad(true,true,shoulder,sh,side);
            var torso=new StreamGeometry();
            double ridge=hip*(.42-.24*a);
            using(var g=torso.Open()){
                g.BeginFigure(new Point(hip-43,ha+10),true,true);
                Curve(g,hip-48,ha-41-42*a,ridge-44,spine,ridge,spine);
                Curve(g,ridge+56,spine,shoulder+29,sh-46,shoulder+33,sh+4);
                Curve(g,shoulder+37,sh+45,shoulder-12,tummy,0,tummy);
                Curve(g,hip+10,tummy,hip-39,ha+65,hip-43,ha+10);
            }
            torso.Freeze();d.DrawGeometry(WalkFur,null,torso);
            dc.PushClip(torso);
            T(hip,ha);
            if(Curly)G("M -49,-33 Q -19,-15 -17,-40 L -29,-79 L -50,-70 Z M -20,-68 Q 7,-25 7,-66 L 2,-114 Z",caramel);
            else G("M -50,4 C -34,-28 -10,-4 1,-39 Q 6,-67 44,-72 L 47,-161 L -71,-150 Z",coat);
            Pop(2);d.DrawGeometry(null,P(ink,5.6),torso);
            Pad(false,false,hip,ha+4,side);Pad(true,false,shoulder,sh+6,side);
            Pop();
            double nod=WalkWeight*(2.3*Sin(phase-1.2)+2.9*Math.Cos(phase*2-3.6));
            double cx=side*(66+2*swayChest-10*Reaction+5*Attention-7*a-7*Tap);
            double cy=-132+nod+16*gather+13*a+6*Reaction-6*TalkPose+3*Tap+8*pivot;
            T(cx,cy);R(2*WalkWeight*Sin(phase-.96)+7*a+5*gather-8*TalkPose+6*Tap-5*Hop);
            if(Boss||Curly){
                G("M -69,29 Q -46,93 22,63 L 30,48 Z",Curly?jacket:burgundy,4.6);
                E(Curly?silver:gold,-11,67,6,6,3);
            }
            ProfileHead(-18*a+3*WalkWeight*Sin(phase-1.4)+4*TalkPose,eyelid,1-Ramp((yaw-.34)/.48));
            Pop(2);
            if(Spark>.005){Star(171,-74,1.06*Spark,8);Star(149,-88,.52*Spark,-9);}
            Pop(3);
        }

    }
    public class CatWindow : Window
    {
        readonly Controller app;
        readonly InputPulse input = new InputPulse();
        readonly KeyCapView keyCaps = new KeyCapView { IsHitTestVisible = false };
        bool inputStarted;
        public readonly CatSim Sim = new CatSim();
        readonly FluidPetView fluidBody=new FluidPetView(), fluidArms=new FluidPetView { Arms=true };
        FluidPetView departingCat,incomingCat;
        string handoverTarget,pendingBreed;
        double handoverStarted;
        int handoverCues;
        readonly Border handoverCaption=new Border {CornerRadius=new CornerRadius(9),Padding=new Thickness(9,6,9,6),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        readonly TextBlock handoverWords=new TextBlock {FontSize=12,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center};
        public bool HandoverRunning {get{return incomingCat!=null;}}
        // Desktop stage and controls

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
        readonly Viewbox timeBox = new Viewbox { StretchDirection = StretchDirection.DownOnly };
        readonly Border timeChip = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(3, 0, 3, 0) };
        static readonly Color Graphite = Argb(253, 255, 252, 246);
        static SolidColorBrush HudBrush(Color color) {var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
        static readonly Brush hudOrange=HudBrush(Color.FromRgb(255,73,0)),hudWarning=HudBrush(Color.FromRgb(166,78,54));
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
        static Point CursorNow() { CursorPt p; GetCursorPos(out p); return new Point(p.X, p.Y); }

        public CatWindow(Controller app)
        {
            this.app = app;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight; Title = "BoneUp Cat";

            BuildStage();

            // speech bubble
            bubble.Background = new SolidColorBrush(Color.FromRgb(250,249,245)); bubble.BorderBrush = HudBrush(Argb(255,221,207,187)); bubble.BorderThickness = new Thickness(1); bubble.CornerRadius=new CornerRadius(14);bubbleTitle.Foreground=hudInk;
            bubble.Padding = new Thickness(14, 7, 14, 7); bubble.HorizontalAlignment = HorizontalAlignment.Center; bubble.Opacity = 0; bubble.IsHitTestVisible = false;
            StackPanel bs = new StackPanel();
            bubbleTitle.FontFamily = new FontFamily("Microsoft YaHei UI"); bubbleTitle.FontWeight = FontWeights.Bold; bubbleTitle.FontSize = 12;
            bubbleSub.FontFamily = new FontFamily("Microsoft YaHei UI"); bubbleSub.FontSize = 11; bubbleSub.Foreground = new SolidColorBrush(Color.FromRgb(91, 85, 96));
            bs.Children.Add(bubbleTitle); bs.Children.Add(bubbleSub); bubble.Child = bs;
            Grid bubbleHost = new Grid(); bubbleHost.Height = 58; bubbleHost.Children.Add(bubble); bubble.VerticalAlignment = VerticalAlignment.Bottom;

            // The timer and all actions share a single floating control strip.
            var dock=new Border {Width=268,Height=54,CornerRadius=new CornerRadius(18),Background=hudGraphite,
                BorderBrush=HudBrush(Argb(225,225,213,198)),BorderThickness=new Thickness(1)};
            dock.MouseLeftButtonDown+=OnDown;
            hud.Children.Add(dock);
            for (int i = 0; i < 20; i++) { cells[i] = new System.Windows.Shapes.Path { IsHitTestVisible = false }; hud.Children.Add(cells[i]); }
            timeText.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); timeText.FontWeight = FontWeights.SemiBold; timeText.FontSize = 16;
            timeText.TextAlignment = TextAlignment.Center; timeText.Background = Brushes.Transparent; timeText.Cursor = Cursors.Hand;
            timeText.ToolTip="连续久坐时长 · 点击调整提醒间隔";
            timeText.MouseLeftButtonDown += (s, e) => { e.Handled = true; TogglePanel(ivlPanel); };
            timeBox.Child = timeText; timeChip.Child = timeBox; timeChip.Background = hudGraphite; hud.Children.Add(timeChip);
            // speaker: always visible, one click = mute / focus mode
            InitAction(focusBtn, 16); focusBtn.FontFamily = new FontFamily("Segoe MDL2 Assets");
            focusBtn.ToolTip = "音量与专注模式";
            focusBtn.Click += delegate { TogglePanel(volPanel); };
            hud.Children.Add(focusBtn);
            InitAction(standBtn, 16); standBtn.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); standBtn.FontWeight = FontWeights.Bold;
            standBtn.Content = "UP"; standBtn.ToolTip = "单击归零并开始新一轮久坐计时";standBtn.Foreground=Brushes.White;
            standBtn.RenderTransformOrigin=new Point(.5,.5);standBtn.RenderTransform=upButtonScale;
            timeChip.RenderTransformOrigin=new Point(.5,.5);timeChip.RenderTransform=resetTimeScale;
            standBtn.Click += delegate {Sim.StandUp();lastHud=0;};
            hud.Children.Add(standBtn);
            // chart: the day / week / month summary, no tray menu needed
            InitAction(statsBtn, 16); statsBtn.FontFamily = new FontFamily("Segoe MDL2 Assets");
            statsBtn.Background = hudGraphite; statsBtn.Foreground = hudInk;
            statsBtn.Content = "\uE9D2"; statsBtn.ToolTip = "查看日、周、月总结";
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
            Sim.CanPlaySound = AudioEnabled;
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
            Closed += delegate {StopSounds();EndHandover(false);petHandle=IntPtr.Zero;input.Dispose();frameTimer.Stop();};
        }

        static double HandoverEase(double t){t=Math.Max(0,Math.Min(1,t));return t*t*t*(10+t*(-15+6*t));}
        bool CanHandover {get{return Sim.Active && !Sim.Previewing && Sim.VisualMode=="seat" && Math.Abs(Sim.VisualCamera)<.01 && (Sim.Scene=="work"||Sim.Scene=="overtime");}}
        public void ChangeBreed(string breed)
        {
            breed=CatDef.Resolve(breed);
            if(HandoverRunning){pendingBreed=breed==handoverTarget?null:breed;return;}
            if(breed==Sim.Gender)return;
            Sim.Brim.Reset();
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
        static double Beat(double t,double start,double end) {
            return HandoverEase((t-start)/(end-start));
        }
        static double Hold(double t,double start,double up,double release,double end) {
            return Beat(t,start,up)-Beat(t,release,end);
        }
        static double Progress(double t,double start,double end){
            return Math.Min(1,Math.Max(0,(t-start)/(end-start)));
        }
        static double CallLength(string id,bool greeting) {
            if(id=="curly")return greeting?.57:.40;
            if(id=="dango")return greeting?.464:.406;
            return greeting?.69:.47;
        }
        void CopyHandoverMotion(FluidPetView actor,bool arriving,double t,double travel,double length)
        {
            CatSim s=actor.Sim;
            s.Breath=Sim.Breath;s.ShoulderX=Sim.ShoulderX;s.ShoulderY=Sim.ShoulderY;s.BodyLean=Sim.BodyLean;
            s.SwayX=Sim.SwayX;s.SwayY=Sim.SwayY;s.NodX=Sim.NodX;s.NodY=Sim.NodY;
            s.SmoothLeft=Sim.SmoothLeft;s.SmoothRight=Sim.SmoothRight;
            s.LeftEar=Sim.LeftEar;s.RightEar=Sim.RightEar;
            double side=arriving?1-Beat(t,5.58,6.09):Beat(t,.18,.82);
            double turn=arriving?0:Progress(t,4.09,4.57);
            actor.Turn=turn;actor.FacingRight=arriving||turn>=.5;
            actor.Hop=arriving?0:Hold(t,.25,.58,.6,.99);
            actor.SidePose=side;
            actor.TravelLength=length;actor.TravelTime=travel;
            actor.WalkWeight=Hold(travel,0,.16,.84,1);
            // They notice each other, pull back in sequence, then lean in to tap paws.
            double u=t-(arriving?0:.33);
            actor.ArchGather=Hold(u,1.30,1.55,1.58,1.91)+.34*Hold(u,2.73,3.04,3.08,3.43);
            actor.ArchPose=Hold(u,1.51,1.97,2.06,3.08)*(.78+.22*Hold(u,1.58,1.9,1.94,2.32));
            actor.TailArch=Hold(u,1.64,2.11,2.31,3.33);
            actor.Attention=Hold(t,1.09,1.59,1.63,1.95);
            actor.Reaction=arriving?Hold(t,1.38,1.58,1.62,1.8)+Hold(t,2.92,3.11,3.16,3.48)
                :Hold(t,.04,.2,.24,.42)+Hold(t,.78,1,1.05,1.27)+Hold(t,1.9,2.13,2.17,2.52);
            actor.Tap=Hold(t,arriving?3.38:3.56,3.82,3.95,arriving?4.32:4.17);
            actor.Spark=!arriving?0:Hold(t,3.79,3.87,3.91,4.08);
            double voice=(t-(arriving?1.9:2.95))/CallLength(s.Gender,arriving);
            actor.TalkPose=voice>0 && voice<1?Hold(voice,0,.21,.66,1)*(.77+.22*Math.Sin(voice*9)):0;
            actor.HideBlink=side>.05;
            actor.LookOverride=new Point((arriving?1:2*Beat(t,4,4.43)-1)*side+Sim.EyeTarget.X*(1-side),
                Sim.EyeTarget.Y*(1-side)+.84*Hold(t,3.39,3.7,4,4.36));
        }
        void PlaceHandoverActor(FluidPetView actor,double center,double scale)
        {
            actor.Unit=unit;actor.Width=plate.Width;actor.Height=plate.Height;
            ((MatrixTransform)actor.RenderTransform).Matrix=new Matrix(scale,0,0,scale,(center-27.4*scale)*unit,
                (40*(1-scale)-actor.Hop*3.7)*unit);
            actor.InvalidateVisual();
        }
        void UpdateHandover(double now)
        {
            if(!HandoverRunning)return;
            if(!CanHandover){EndHandover(false);return;}
            double t=Math.Max(0,(now-handoverStarted)/1000);
            if(t>=6.25){EndHandover(true);return;}
            const double scale=.65, left=13.4, right=41.4;
            double aside=Beat(t,.26,.98);
            double arrive=Progress(t,0,1.59),depart=Progress(t,4.55,5.98),takeSeat=Progress(t,4.91,5.59);
            double inLength=(left+17)/scale, outLength=(76-right)/scale, deskLength=(27.4-left)/scale;
            fluidArms.DeskFold=Hold(t,.08,.72,5.46,6.09);
            CopyHandoverMotion(departingCat,false,t,depart,outLength);
            CopyHandoverMotion(incomingCat,true,t,t<4?arrive:takeSeat,t<4?inLength:deskLength);
            PlaceHandoverActor(departingCat,27.4+(right-27.4)*aside+(76-right)*CatSim.Travel(depart,outLength),
                1-(1-scale)*Beat(t,.14,.91));
            PlaceHandoverActor(incomingCat,-17+(left+17)*CatSim.Travel(arrive,inLength)+(27.4-left)*CatSim.Travel(takeSeat,deskLength),
                scale+(1-scale)*Beat(t,5.59,6.09));
            bool newTalk=t>=1.9&&t<2.7,oldTalk=t>=2.95&&t<3.75;
            double join=t>=6.09?1:0;
            incomingCat.Opacity=1-join;
            if(t>=5.53)Sim.Gender=handoverTarget;
            fluidBody.Opacity=join;

            if(newTalk||oldTalk) {
                handoverWords.Text=CatDef.HandoverLine(Sim.Gender,handoverTarget,newTalk);
                handoverCaption.Visibility=Sim.Focus?Visibility.Collapsed:Visibility.Visible;
                handoverCaption.Width=Math.Min(180,plate.Width*.55);
                Canvas.SetLeft(handoverCaption,Math.Max(0,Math.Min(plate.Width-handoverCaption.Width,(newTalk?14.5:40.5)*unit-handoverCaption.Width/2)));
                Canvas.SetTop(handoverCaption,-32);
                double age=newTalk?t-1.9:t-2.95,duration=.8;
                handoverCaption.Opacity=HandoverEase(age/.12)*(1-HandoverEase((age-duration+.15)/.15));
            } else handoverCaption.Visibility=Visibility.Collapsed;
            if(t>=1.9 && (handoverCues&1)==0){handoverCues|=1;if(newTalk&&!Sim.Focus)Sim.Sound(CatDef.Voice[CatDef.Resolve(handoverTarget)][2]);}
            if(t>=2.95 && (handoverCues&2)==0){handoverCues|=2;if(oldTalk&&!Sim.Focus)Sim.Sound("reply_"+CatDef.Resolve(Sim.Gender)+"|act_hiss");}
        }
        void EndHandover(bool playPending)
        {
            if(!HandoverRunning)return;
            string next=pendingBreed;
            Sim.Gender=playPending?handoverTarget:pendingBreed??handoverTarget;
            plate.Children.Remove(departingCat);plate.Children.Remove(incomingCat);
            departingCat=null;incomingCat=null;handoverTarget=null;pendingBreed=null;
            handoverCaption.Visibility=Visibility.Collapsed;fluidBody.Opacity=1;fluidArms.HidePaws=false;fluidArms.DeskFold=0;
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
            LayoutStage();
            volPanel.Width = Math.Max(hud.Width, 268); ivlPanel.Width = volPanel.Width;
            clockText.FontSize = Math.Round(scale * 3.6) / dpi;
            Canvas.SetLeft(clockText, 6.5 * unit);
            Canvas.SetTop(clockText, 12 * unit);
            // Keep the controls inside the work area after resizing.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                Rect wa = SystemParameters.WorkArea;
                if (Left + ActualWidth > wa.Left && Left < wa.Right && Top + ActualHeight > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - ActualHeight);
            }));
        }

        // ---------- desktop controls ----------
        static Color Argb(int a, int r, int g, int b) { return Color.FromArgb((byte)a, (byte)r, (byte)g, (byte)b); }

        static void InitAction(Button b, double font)
        {
            b.FontSize = font; b.Padding = new Thickness(0); b.Focusable = false; b.Cursor = Cursors.Hand; b.BorderThickness = new Thickness(0);
        }

        void LayoutControls()
        {
            double w=Math.Max(268,plate.Width), h=plate.Height;
            ((FrameworkElement)ball.Parent).Width=w;((FrameworkElement)ball.Parent).Height=h+60;
            hud.Width=268;hud.Height=54;hud.HorizontalAlignment=HorizontalAlignment.Center;hud.VerticalAlignment=VerticalAlignment.Bottom;
            for(int i=0;i<20;i++)cells[i].Data=new RectangleGeometry(new Rect(16+i*7.85,40,6.55,4),2,2);
            timeBox.Width=73;timeBox.Height=26;Canvas.SetLeft(timeChip,11);Canvas.SetTop(timeChip,7);
            FlatButton(focusBtn,97,32);FlatButton(statsBtn,136,32);FlatButton(standBtn,181,79);
            standBtn.Height=38;Canvas.SetTop(standBtn,8);
        }
        void FlatButton(Button b,double x,double width)
        {
            b.Width=width;b.Height=27;Canvas.SetLeft(b,x);Canvas.SetTop(b,7);
            FrameworkElementFactory border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            FrameworkElementFactory content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
            border.AppendChild(content);
            var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            var hover=new Trigger{Property=IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(OpacityProperty,.76));template.Triggers.Add(hover);
            var press=new Trigger{Property=Button.IsPressedProperty,Value=true};
            press.Setters.Add(new Setter(OpacityProperty,.54));template.Triggers.Add(press);b.Template=template;
        }

        void BuildStage()
        {
            plate.IsHitTestVisible=false;
            fluidBody.Sim=fluidArms.Sim=Sim;
            fluidBody.IsHitTestVisible=fluidArms.IsHitTestVisible=false;
            plate.Children.Add(fluidBody);plate.Children.Add(fluidArms);
            keyCaps.Sim=Sim;plate.Children.Add(keyCaps);
            handoverCaption.Background=new SolidColorBrush(Color.FromRgb(250,249,245));
            handoverCaption.BorderBrush=new SolidColorBrush(Color.FromRgb(217,119,87));handoverCaption.BorderThickness=new Thickness(1);
            handoverWords.Foreground=new SolidColorBrush(Color.FromRgb(81,70,63));handoverCaption.Child=handoverWords;plate.Children.Add(handoverCaption);
            ball.Children.Add(plate);ball.Background=Brushes.Transparent;
            ball.MouseLeftButtonDown+=OnDown;ball.MouseMove+=OnMove;ball.MouseLeftButtonUp+=OnUp;
            ball.LostMouseCapture+=delegate { EndDrag(); };
        }

        void LayoutStage()
        {
            plate.Width=PetArt.W*unit;plate.Height=PetArt.H*unit;plate.Margin=new Thickness(0);
            ball.Width=plate.Width;ball.Height=plate.Height;ball.VerticalAlignment=VerticalAlignment.Top;
            keyCaps.Width=plate.Width;keyCaps.Height=plate.Height;keyCaps.Unit=unit;
            foreach(var v in new[]{fluidBody,fluidArms}){v.Width=plate.Width;v.Height=plate.Height;v.Unit=unit;}
            LayoutControls();
        }

        void UpdateFocusBtn()
        {
            Brush foreground=Sim.Focus?Brushes.White:hudInk,background=Sim.Focus?hudOrange:hudGraphite;
            if(focusBtn.Background!=background)focusBtn.Background=background;
            if(focusBtn.Foreground!=foreground)focusBtn.Foreground=foreground;
            string content=Sim.Focus?"\uE74F":"\uE767";
            if(!object.Equals(focusBtn.Content,content))focusBtn.Content=content;
            background=Sim.Focus?hudMuted:hudPanel;
            if(volMute.Background!=background)volMute.Background=background;
            if(volMute.Foreground!=foreground)volMute.Foreground=foreground;
            if(Sim.Focus && bubble.Opacity!=0)bubble.Opacity=0;
        }
        public void SetFocus(bool on) { Sim.Focus = on; SyncAudio(); UpdateFocusBtn(); }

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

        // ---------- sound and interval popovers ----------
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
            b.Background = new SolidColorBrush(Color.FromArgb(250, 250, 249, 245)); b.BorderBrush = new SolidColorBrush(Color.FromRgb(210, 206, 195)); b.BorderThickness = new Thickness(1);
            b.CornerRadius = new CornerRadius(14); b.Padding = new Thickness(14, 10, 14, 10); b.VerticalAlignment = VerticalAlignment.Bottom; b.HorizontalAlignment = HorizontalAlignment.Center;
            b.Margin = new Thickness(0, 0, 0, 57); b.Visibility = Visibility.Collapsed;
        }
        void BuildPanels()
        {
            Color fg = Color.FromRgb(20, 20, 19), green = Color.FromRgb(120, 134, 103), yellow = Color.FromRgb(190, 99, 72), dim = Color.FromRgb(120, 118, 110);
            // volume
            StylePanel(volPanel);
            volSlider.Style=ivlSlider.Style=SettingsWindow.QuickSlider();
            FlatButton(volMute,0,46);
            DockPanel vp = new DockPanel();
            TextBlock vl = Lbl("音量", 12, fg); vl.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(vl, Dock.Left); vp.Children.Add(vl);
            volMute.Content = "专注"; volMute.FontFamily = new FontFamily("Microsoft YaHei UI"); volMute.FontSize = 10; volMute.FontWeight = FontWeights.Bold; volMute.Focusable = false; volMute.Cursor = Cursors.Hand;
            volMute.Padding = new Thickness(6, 2, 6, 2); volMute.Margin = new Thickness(6, 0, 0, 0); volMute.ToolTip = "静音 + 不弹气泡";
            volMute.Click += delegate { bool was = Sim.Focus; SetFocus(!was); app.CatFocusChanged(Sim.Focus); KeepOpen(); if (was) ShowBubble("声音回来了", "音效和气泡恢复", 2200); };
            DockPanel.SetDock(volMute, Dock.Right); vp.Children.Add(volMute);
            volPct.FontFamily = new FontFamily("Consolas"); volPct.FontWeight = FontWeights.Bold; volPct.FontSize = 11; volPct.Foreground = new SolidColorBrush(green); volPct.MinWidth = 34;
            volPct.TextAlignment = TextAlignment.Right; volPct.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(volPct, Dock.Right); vp.Children.Add(volPct);
            volSlider.Minimum = 0; volSlider.Maximum = 1; volSlider.SmallChange = .1; volSlider.LargeChange = .1; volSlider.IsMoveToPointEnabled = true; volSlider.VerticalAlignment = VerticalAlignment.Center; volSlider.Focusable = false;
            volSlider.ValueChanged += delegate { if (syncing) return; double v = Math.Round(volSlider.Value * 10) / 10; volPct.Text = Math.Round(v * 100) + "%"; app.SetVolume(v); SyncAudio(); KeepOpen(); };
            volSlider.PreviewMouseLeftButtonUp += delegate { if (!Sim.Focus) PlaySound("cat_blip"); };
            vp.Children.Add(volSlider);
            volPanel.Child = vp;
            // Reminder interval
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
            foreach (int m in new[] { 10, 15, 20, 30, 45, 60 }) { int mm = m; Button b = PixBtn(m.ToString()); FlatButton(b,0,34); b.Click += delegate { Pick(mm); }; chips.Children.Add(b); }
            ip.Children.Add(chips);
            TextBlock hint = new TextBlock { Text = "拖动滑块，或选择常用间隔", FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 10, Foreground = new SolidColorBrush(dim), TextWrapping = TextWrapping.Wrap };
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

        bool AudioEnabled() {
            return !Sim.Focus && app.Config.SoundEnabled && app.Config.Volume>0;
        }
        void ReleasePlayer(MediaPlayer mp) {
            if(players.Remove(mp))mp.Close();
        }
        void StopSounds() {
            Sim.CancelWakeRepeats();
            while(players.Count>0)ReleasePlayer(players[0]);
        }
        void SyncAudio() {
            if(!AudioEnabled()){StopSounds();return;}
            foreach(var mp in players)mp.Volume=app.Config.Volume;
        }
        void PlaySound(string name)
        {
            if (!AudioEnabled()) return;
            string path = null;
            foreach (string n in name.Split('|')) { path = SoundPath(n); if (path != null) break; }
            if (path == null) return;
            MediaPlayer mp = null;
            try
            {
                // A deliberate reset takes priority over the previous reminder.
                // Also cap simultaneous voices during rapid UI interaction.
                var source=new Uri(path);
                if (name=="cat_revive")StopSounds();
                else foreach(var active in players)if(active.Source==source)return;
                if(players.Count>=3)ReleasePlayer(players[0]);
                mp = new MediaPlayer();
                mp.Volume = app.Config.Volume;
                mp.MediaEnded += delegate { ReleasePlayer(mp); };
                mp.MediaFailed += delegate { ReleasePlayer(mp); };
                players.Add(mp);
                mp.Open(source);mp.Play();
            }
            catch (Exception) { if(mp!=null)ReleasePlayer(mp); }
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

        public void SetInputSync(bool enabled)
        {
            Sim.ReleaseHeldKeys(); Sim.InputSync = enabled; input.Dispose(); inputStarted = false;
            if (enabled) inputStarted = input.Start();
            if (enabled && !inputStarted) ShowBubble("键鼠同步暂未启动", "可右键猫咪，在设置中关闭后重试", 4000);
        }
        double lastHud;
        bool parkedFrame, keysDirty;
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
            Sim.BrimBlocked=HandoverRunning || dragging || down || app.PetMenuOpen;
            Sim.ShowKeyNames = app.Config.ShowKeyNames;
            try { Sim.Frame(); } catch (Exception) { Sim.Recover(); }
            if(Sim.FloatingKeys.Count>0 || keysDirty){keyCaps.InvalidateVisual();keysDirty=Sim.FloatingKeys.Count>0;}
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
