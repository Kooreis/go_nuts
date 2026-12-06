using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GoNuts.Progression;

namespace GoNuts {
    internal sealed class RunState {
        internal string Phase = "waiting";
        internal int Remaining, Duration, Held, Quota;
        internal double Received;
        internal bool RoomMode;
        internal int Mouth,Capacity=1,MouthValue;
        internal bool AtEntrance,CanStash;
        private static readonly Regex Message = new Regex(
            @"\[GoNuts\]\s+state\s+(waiting|playing|won|lost)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        internal void Accept(string line, double now) {
            Match m = Message.Match(line);
            int remaining, duration, held, quota;
            if (!m.Success || !int.TryParse(m.Groups[2].Value, out remaining)
                || !int.TryParse(m.Groups[3].Value, out duration)
                || !int.TryParse(m.Groups[4].Value, out held)
                || !int.TryParse(m.Groups[5].Value, out quota)) return;
            if (m.Groups[1].Value == "playing" && (duration == 0 || quota == 0)) return;
            Phase = m.Groups[1].Value;
            Remaining = remaining; Duration = duration; Held = held; Quota = quota; Received = now;
        }

        internal double Seconds(double now) {
            return Math.Max(0, Remaining - (Phase == "playing" ? Math.Max(0, now - Received) : 0));
        }
        internal double Winter(double now) {
            if (Phase == "waiting" || Phase == "won") return 0;
            if (Phase == "lost") return 1;
            double progress = 1 - Math.Min(1, Seconds(now) / Math.Max(1, Duration));
            return progress * progress;
        }
    }

    internal sealed class RoomWeather {
        private readonly string path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        internal RoomWeather(string session) { path=Path.Combine(session,"companion.json"); }
        private static int Number(Dictionary<string,object> data,string key) {
            object x; return data.TryGetValue(key,out x)&&x is int?(int)x:0;
        }
        internal void Poll(RunState state, double now) {
            try {
                using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using (var reader=new StreamReader(stream)) {
                    var room=json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
                    state.Phase=(string)room["phase"];
                    if (state.Phase!="playing") return;
                    state.Duration=(int)room["duration"];
                    state.Quota=(int)room["quota"];
                    int remaining=(int)room["remaining"];
                    if (remaining!=state.Remaining || state.Received==0) state.Received=now;
                    state.Remaining=remaining;
                    state.Held=0;
                    state.AtEntrance=state.CanStash=false;
                    foreach (object entry in (System.Collections.IEnumerable)room["players"]) {
                        var member=(Dictionary<string,object>)entry;
                        string status=(string)member["status"];
                        if(status!="gone"&&status!="frozen")state.Held+=Number(member,"stash");
                        if(!Object.Equals(member["id"],room["localId"]))continue;
                        state.Mouth=Number(member,"mouth");
                        state.MouthValue=Number(member,"mouthValue");
                        state.AtEntrance=member.ContainsKey("atEntrance")&&Object.Equals(member["atEntrance"],true)&&status=="alive";
                        state.CanStash=status=="alive";
                        object raw;
                        if(member.TryGetValue("skills",out raw)&&raw is System.Collections.IEnumerable) {
                            int[] ranks=((System.Collections.IEnumerable)raw).Cast<object>().OfType<int>().ToArray();
                            if(ranks.Length==Skills.Tree.Length)state.Capacity=Skills.Capacity(ranks);
                        }
                    }
                }
            } catch (IOException) { }
        }
    }

    internal sealed class StateLog {
        private readonly string filename;
        private long offset;
        private DateTime created;
        private string unfinished = "";
        internal StateLog(string path) { filename = path; }

        internal void Poll(RunState state, double now) {
            try {
                using (FileStream stream = new FileStream(filename, FileMode.Open, FileAccess.Read,
                                                          FileShare.ReadWrite | FileShare.Delete)) {
                    DateTime stamp = File.GetCreationTimeUtc(filename);
                    if (created != stamp || stream.Length < offset) {
                        created = stamp; offset = 0; unfinished = "";
                    }
                    // UE4SS can emit a large startup log. State messages fit in its last 256 KiB.
                    if (stream.Length - offset > 262144) { offset = stream.Length - 262144; unfinished = ""; }
                    stream.Position = offset;
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true)) {
                        string lines = unfinished + reader.ReadToEnd();
                        offset = stream.Position;
                        int start = 0, next;
                        while ((next = lines.IndexOf('\n', start)) >= 0) {
                            state.Accept(lines.Substring(start, next - start), now);
                            start = next + 1;
                        }
                        unfinished = lines.Length - start <= 2048 ? lines.Substring(start) : "";
                    }
                }
            } catch (IOException) { /* UE4SS is starting, reopening or rotating its log. */ }
              catch (UnauthorizedAccessException) { /* Retry at the next sample. */ }
        }
    }

    internal sealed class WinterView : FrameworkElement {
        internal readonly RunState State = new RunState();
        internal double Time;
        private double windTravel, fallTravel;
        private static readonly CultureInfo English = CultureInfo.InvariantCulture;
        private static readonly Typeface TitleFont = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Typeface BodyFont = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface NumberFont = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Brush Parchment = Paint("#FFF4DF"), Honey = Paint("#F0BF71"), Muted = Paint("#D8C5A1");
        private static readonly Brush Dark = Paint("#412F22"), Copper = Paint("#AD6434"), Amber = Paint("#EBA858");
        private static readonly Pen Edge = Stroke("#B39466", 1), Stitch = Stroke("#806A50", 1);
        private static readonly Brush Wood = Gradient("#F03D342C", "#ED272821", 90);
        private static readonly Brush Paper = Gradient("#FFF0CE", "#E8C788", 80);
        private static readonly Brush Shell = Gradient("#F4C37D", "#B96B39", 75);
        private static readonly Geometry Acorn = Shape("M -13,-5 Q -17,5 -10,13 Q -7,18 0,21 Q 1,24 3,20 Q 12,13 14,4 L 13,-5 Q 2,-8 -13,-5 Z");
        private static readonly Geometry Cap = Shape("M -16,-4 Q -15,-16 -3,-17 Q 7,-18 14,-10 Q 19,-4 14,-2 Q 8,0 -1,-2 Q -10,-3 -16,-2 Z");
        private static readonly Geometry Stem = Shape("M 0,-16 Q -1,-23 6,-25 Q 8,-25 8,-23 Q 4,-20 4,-16 Z");
        private static readonly Geometry Glint = Shape("M -9,3 Q -10,11 -4,14 Q -8,7 -7,2 Z");
        private static readonly Geometry[] Ridges = {
            Shape("M -10,-9 Q -5,-12 -4,-13"), Shape("M -7,-6 Q -1,-10 0,-14"),
            Shape("M 0,-5 Q 3,-9 4,-12"), Shape("M 5,-5 Q 8,-8 8,-10")
        };
        private static readonly Geometry Crystal = Shape("M 0,0 L 0,-30 M 0,-8 L -7,-14 M 0,-8 L 6,-15 M 0,-17 L -7,-24 M 0,-17 L 6,-24 M 0,-24 L -3,-28");
        private static readonly Brush White = Paint("#ECF8FA"), BlueWhite = Paint("#CBE4EB");
        private static readonly Brush FrostTop = Gradient("#B7C5E1E9", "#00DCECF2", 90);
        private static readonly Brush FrostBottom = Gradient("#00DCECF2", "#91BCD9E5", 90);
        private static readonly Brush FrostLeft = Gradient("#94C6DEE7", "#00DCECF2", 0);
        private static readonly Brush FrostRight = Gradient("#00DCECF2", "#94C6DEE7", 0);
        private static readonly Pen FlakeTrail = Stroke("#EBF4F5", 1.4), Rime = Stroke("#DAF0F1", 1.05);
        private static readonly Brush Shadow = Paint("#4D1D1C19");
        private static readonly Pen Line = Stroke("#B49A76", 0.85), NutLine = Stroke("#754827", 0.9);
        private static readonly Brush GaugeTrack = Paint("#665541"), StormBar = Paint("#ADD5DB");
        private static readonly Random Seed = new Random(24877);
        private struct Particle { internal double X, Y, Depth, Drift, Size; }
        private readonly Particle[] snow = new Particle[210];
        private readonly Point[] grain = new Point[64];

        internal WinterView() {
            IsHitTestVisible = false;
            for (int i = 0; i < snow.Length; i++) {
                snow[i] = new Particle {X = Seed.NextDouble(), Y = Seed.NextDouble(), Depth = Seed.NextDouble(),
                    Drift = Seed.NextDouble()*6.28, Size = 0.65 + Seed.NextDouble()*1.8};
            }
            for (int i = 0; i < grain.Length; i++) grain[i] = new Point(9+Seed.NextDouble()*308,6+Seed.NextDouble()*71);
        }
        private static T Frozen<T>(T item) where T : Freezable { item.Freeze(); return item; }
        private static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static Brush Paint(string hex) { return Frozen(new SolidColorBrush(ColorOf(hex))); }
        private static Pen Stroke(string hex, double width) {
            return Frozen(new Pen(Paint(hex), width) {StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round});
        }
        private static Brush Gradient(string a, string b, double angle) { return Frozen(new LinearGradientBrush(ColorOf(a),ColorOf(b),angle)); }
        private static Geometry Shape(string svg) { return Frozen(Geometry.Parse(svg)); }
        private void Text(DrawingContext dc, string s, Typeface font, double size, Brush ink, double x, double y) {
            dc.DrawText(new FormattedText(s,English,FlowDirection.LeftToRight,font,size,ink,
                                          VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x,y));
        }
        internal void Advance(double now) {
            double delta=Math.Min(0.2,Math.Max(0,now-Time));
            Time=now;
            double winter=State.Winter(now), speed=28+88*winter;
            windTravel+=delta*speed*(0.6+1.65*winter);
            fallTravel+=delta*speed;
        }
        private static double Wrap(double n, double span) { return n - Math.Floor(n/span)*span; }
        protected override void OnRender(DrawingContext dc) {
            double w = ActualWidth, h = ActualHeight;
            if (w < 100 || h < 100) return;
            if (State.RoomMode && State.Phase!="playing") return;
            double uiScale = Math.Min(1.35, Math.Max(0.62, Math.Min(w/1150, h/720)));
            double winter = State.Winter(Time);
            if (winter > 0.001) Atmosphere(dc, w, h, uiScale, winter);
            double cardWidth = State.Phase == "playing" ? 326 : 292;
            double cardHeight = State.Phase == "playing" ? (State.RoomMode?125:87) : 74;
            double margin = 22 * uiScale;
            dc.PushTransform(new TranslateTransform(w - margin - cardWidth*uiScale, margin));
            dc.PushTransform(new ScaleTransform(uiScale,uiScale));
            Card(dc,cardWidth,cardHeight);
            dc.Pop(); dc.Pop();
        }
        private void Atmosphere(DrawingContext dc, double w, double h, double scale, double winter) {
            double narrow = Math.Min(w,h);
            double border = narrow*(0.035+0.105*winter);
            dc.PushOpacity(0.65*winter);
            dc.DrawRectangle(FrostTop,null,new Rect(0,0,w,border));
            dc.DrawRectangle(FrostBottom,null,new Rect(0,h-border,w,border));
            dc.DrawRectangle(FrostLeft,null,new Rect(0,0,border,h));
            dc.DrawRectangle(FrostRight,null,new Rect(w-border,0,border,h));
            dc.Pop();
            int count = Math.Min(snow.Length, (int)((8+202*winter)*Math.Min(1.0,w*h/(1280*720.0))));
            for (int i = 0; i < count; i++) {
                Particle p = snow[i];
                double parallax = (0.42+1.35*p.Depth)*scale;
                double x = Wrap(p.X*(w+64) - parallax*windTravel + 12*Math.Sin(Time*0.7+p.Drift),w+64)-32;
                double y = Wrap(p.Y*(h+32) + parallax*fallTravel,h+32)-16;
                double edge = Math.Max(Math.Abs(x/w-0.5)*2,Math.Abs(y/h-0.5)*2);
                double opacity = (0.22+0.53*p.Depth)*Math.Min(1,winter*2)*(0.12+0.88*edge*edge);
                double radius = p.Size*(0.55+p.Depth)*scale;
                dc.PushOpacity(opacity);
                if (p.Depth > 0.61 && winter > 0.35) {
                    dc.DrawLine(FlakeTrail,new Point(x,y),new Point(x+(2+7*p.Depth)*winter*scale,y-2.3*winter*scale));
                }
                dc.DrawEllipse(p.Depth < 0.5 ? BlueWhite : White,null,new Point(x,y),radius*1.2,radius*0.85);
                dc.Pop();
            }
            if (winter < 0.3) return;
            dc.PushOpacity((winter-0.3)*0.54);
            for (int i=0; i<32; i++) {
                Particle p=snow[180+i%30]; bool top=i%2==0;
                double x=w*(i+0.5)/32 + 12*Math.Sin(p.Drift);
                dc.PushTransform(new TranslateTransform(x,top ? -2 : h+2));
                dc.PushTransform(new ScaleTransform(scale*(0.6+p.Depth)*winter,scale*(0.6+p.Depth)*winter));
                dc.PushTransform(new RotateTransform((top ? 180 : 0)+25*Math.Sin(p.Drift)));
                dc.DrawGeometry(null,Rime,Crystal);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
            dc.Pop();
        }
        private static void DrawNut(DrawingContext dc, double x, double y, double angle, double scale) {
            dc.PushTransform(new TranslateTransform(x,y));
            dc.PushTransform(new RotateTransform(angle));
            dc.PushTransform(new ScaleTransform(scale,scale));
            dc.DrawGeometry(Shell,NutLine,Acorn);
            dc.DrawGeometry(Parchment,null,Glint);
            dc.DrawGeometry(Copper,NutLine,Stem);
            dc.DrawGeometry(Dark,NutLine,Cap);
            foreach (Geometry g in Ridges) dc.DrawGeometry(null,Line,g);
            dc.Pop(); dc.Pop(); dc.Pop();
        }
        private void Card(DrawingContext dc, double w, double h) {
            dc.DrawRoundedRectangle(Shadow,null,new Rect(1,3,w,h),14,14);
            dc.DrawRoundedRectangle(Wood,Edge,new Rect(0,0,w,h),14,14);
            dc.PushOpacity(0.16);
            foreach (Point p in grain) if (p.X<w-7 && p.Y<h-6) dc.DrawEllipse(Muted,null,p,0.85,0.43);
            dc.Pop();
            dc.DrawEllipse(Paper,null,new Point(38,h/2),24,24);
            dc.DrawEllipse(null,Stitch,new Point(38,h/2),21.6,21.6);
            DrawNut(dc,38,h/2+0.4,-20,0.79);
            if (State.Phase == "playing") {
                double seconds=State.Seconds(Time);
                int left=(int)Math.Ceiling(seconds);
                string time=(left/60).ToString()+":"+(left%60).ToString("00");
                string nuts=State.Held.ToString()+" / "+State.Quota.ToString();
                Text(dc,left>0?"Winter in":"Winter is here",BodyFont,12,Muted,75,10);
                Text(dc,time,NumberFont,29,Parchment,73,24);
                dc.DrawLine(Stitch,new Point(188,17),new Point(188,56));
                Text(dc,State.RoomMode?"Team stash value":"Nuts gathered",BodyFont,12,Muted,204,10);
                Text(dc,nuts,NumberFont,nuts.Length>9 ? 18 : 24,Honey,203,28);
                double bar=w-91;
                dc.DrawRoundedRectangle(GaugeTrack,null,new Rect(75,66,bar,4),2,2);
                double fill=Math.Max(0,Math.Min(1,seconds/Math.Max(1,State.Duration)))*bar;
                if (fill>0.5) dc.DrawRoundedRectangle(seconds<State.Duration*0.2 ? StormBar : Amber,null,new Rect(75,66,fill,4),2,2);
                if(State.RoomMode&&State.CanStash) {
                    Text(dc,"Mouth "+State.Mouth+"/"+State.Capacity+"   ·   "+State.MouthValue+" value",BodyFont,15,Honey,75,79);
                    string hint=State.AtEntrance?(State.Mouth>0?"E / X to stash   ·   Hold to return":"Hold E / X to return"):
                        (State.Mouth>=State.Capacity?"Mouth full   ·   Stash at the entrance":"Bring each mouthful to the entrance");
                    Text(dc,hint,BodyFont,12,Muted,75,102);
                }
            } else {
                bool waiting = State.Phase=="waiting", won=State.Phase=="won";
                string title=waiting ? "Go Nuts" : won ? "Stash complete" : "Winter is here";
                Text(dc,title,TitleFont,22,Parchment,75,10);
                if (waiting) {
                    Text(dc,"Press Space at the beach prompt",BodyFont,13,Muted,76,42);
                } else {
                    Text(dc,State.Held+" / "+State.Quota+" nuts   ·   F7  Replay",BodyFont,13,won ? Honey : Muted,76,42);
                }
            }
        }
    }

    internal static class Native {
        [StructLayout(LayoutKind.Sequential)] internal struct Box { internal int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct XY { internal int X,Y; }
        [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr hwnd,ref XY point);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr hwnd,int how);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] internal static extern int GetStyle(IntPtr hwnd,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")] internal static extern int SetStyle(IntPtr hwnd,int index,int value);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr dpi);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    }

    internal sealed class Overlay : Window {
        private readonly Process game;
        private readonly StateLog log;
        private readonly RoomWeather weather;
        private readonly WinterView view = new WinterView();
        private readonly Stopwatch time = Stopwatch.StartNew();
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private IntPtr hwnd;
        private double nextPoll;
        private bool mapped;
        internal Overlay(Process process,string logPath,string session) {
            game=process;
            if (session==null) log=new StateLog(logPath);
            else { weather=new RoomWeather(session); view.State.RoomMode=true; }
            Title="Go Nuts winter HUD"; WindowStyle=WindowStyle.None; AllowsTransparency=true;
            Background=Brushes.Transparent; ResizeMode=ResizeMode.NoResize; ShowInTaskbar=false;
            ShowActivated=false; Focusable=false; Left=-32000; Top=-32000; Width=1; Height=1;
            Content=view;
            SourceInitialized += delegate {
                hwnd=new WindowInteropHelper(this).Handle;
                EnsureInputStyles();
                HwndSource.FromHwnd(hwnd).AddHook(Hook);
            };
            Loaded += delegate { EnsureInputStyles(); timer.Interval=TimeSpan.FromMilliseconds(33); timer.Tick+=Tick; timer.Start(); };
            Closed += delegate { timer.Stop(); game.Dispose(); };
        }
        private void EnsureInputStyles() {
            // WPF can update its native styles while first showing the window or changing DPI.
            const int required=0x20|0x80|0x08000000; // transparent, tool window, no activate
            int flags=Native.GetStyle(hwnd,-20);
            if ((flags & required)!=required) Native.SetStyle(hwnd,-20,flags|required);
        }
        private IntPtr Hook(IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled) {
            if (msg==0x84) { handled=true; return new IntPtr(-1); } // HTTRANSPARENT
            if (msg==0x21) { handled=true; return new IntPtr(3); } // MA_NOACTIVATE
            return IntPtr.Zero;
        }
        private void Tick(object sender,EventArgs args) {
            view.Advance(time.Elapsed.TotalSeconds);
            if (view.Time>=nextPoll) {
                nextPoll=view.Time+0.16;
                if (game.HasExited) { Close(); return; }
                EnsureInputStyles();
                if (weather==null) log.Poll(view.State,view.Time);
                else weather.Poll(view.State,view.Time);
                game.Refresh();
                IntPtr target=game.MainWindowHandle;
                uint active;
                Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out active);
                Native.Box box; Native.XY origin = new Native.XY();
                bool visible=target!=IntPtr.Zero && active==(uint)game.Id && Native.IsWindowVisible(target) && !Native.IsIconic(target);
                if (visible && Native.GetClientRect(target,out box) && Native.ClientToScreen(target,ref origin)
                    && box.Right>0 && box.Bottom>0) {
                    Native.SetWindowPos(hwnd,new IntPtr(-1),origin.X,origin.Y,box.Right,box.Bottom,0x10|0x40);
                    mapped=true;
                } else if (mapped) {
                    Native.ShowWindow(hwnd,0);
                    mapped=false;
                }
            }
            if (mapped) view.InvalidateVisual();
        }
    }

    internal static class Program {
        [STAThread]
        internal static int Main(string[] args) {
            try {
                string log=null, preview=null, session=null; int pid=0;
                for (int i=0;i<args.Length;i+=2) {
                    if (i+1>=args.Length) return 2;
                    switch(args[i]) {
                        case "--log": log=args[i+1]; break;
                        case "--session": session=args[i+1]; break;
                        case "--pid": if (!int.TryParse(args[i+1],out pid)) return 2; break;
                        case "--preview": preview=args[i+1]; break;
                        default: return 2;
                    }
                }
                if (preview!=null) {
                    WinterView v=new WinterView(); v.Time=31;
                    if (log==null) v.State.Accept("[GoNuts] state playing 17 180 16 20",v.Time);
                    else new StateLog(log).Poll(v.State,v.Time);
                    Size size=new Size(1280,720); v.Measure(size); v.Arrange(new Rect(size)); v.UpdateLayout();
                    RenderTargetBitmap bmp=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);
                    bmp.Render(v); PngBitmapEncoder png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                    using (FileStream f=File.Create(preview)) png.Save(f);
                    return 0;
                }
                if (pid<=0 || (String.IsNullOrEmpty(log) && String.IsNullOrEmpty(session))) return 2;
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
                catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
                Application app=new Application();
                return app.Run(new Overlay(Process.GetProcessById(pid),log,session));
            } catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
    }
}
