using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GoNuts.Branch {
    internal sealed class GameStatus : FrameworkElement {
        internal Room Room=new Room(); internal string Mode="stamina";internal double IntroAge;
        internal Action<int> Cycle;
        internal GameStatus(){
            MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(Mode!="spectate"||Living()<2)return;
                double x=e.GetPosition(this).X*(360/Math.Max(1,ActualWidth));
                if(x>258 && x<298)Cycle(-1);else if(x>=304)Cycle(1);
            };
        }
        private int Living(){return Room.players.FindAll(p=>p.status=="alive" && p.id!=Room.localId).Count;}
        protected override void OnRender(DrawingContext d) {
            if(ActualWidth<=0||ActualHeight<=0)return;
            if(Mode=="intro"){
                d.PushTransform(new ScaleTransform(ActualWidth/1280,ActualHeight/145));
                int n=Math.Max(1,Room.players.Count);
                for(int i=0;i<n;i++){
                    double x=640+(i-(n-1)/2.0)*Math.Min(118,860.0/n);
                    double t=Math.Max(0,Math.Min(1,(IntroAge-i*.08)/.62));
                    if(t>0){
                        d.PushOpacity(Math.Max(0,Math.Min(1,(1.85-IntroAge)/.4)));
                        d.PushClip(new RectangleGeometry(new Rect(x-69,5,138,124)));
                        Art.SquirrelBody(d,x,127+(1-t)*80-29*Math.Sin(t*Math.PI),.83,i,IntroAge*4);d.Pop();d.Pop();
                    }
                }d.Pop();return;
            }
            bool bar=Mode=="stamina";d.PushTransform(new ScaleTransform(ActualWidth/(bar?175:360),ActualHeight/(bar?16:64)));
            Squirrel local=Room.Local();
            if(bar){
                double ratio=local==null?1:Math.Max(0,Math.Min(1,local.stamina/100));
                d.DrawRoundedRectangle(Art.B("#E32C382E"),Art.P("#A1926A",1),new Rect(1,2,172,11),3,3);
                if(ratio>.005)d.DrawRoundedRectangle(Art.B(ratio<.22?"#D18F5B":"#AEC17B"),null,new Rect(3,4,168*ratio,7),2,2);
                for(int i=1;i<4;i++)Art.Line(d,"#583F493C",1,3+42*i,4,3+42*i,11);
            }else{
                d.DrawRoundedRectangle(Art.B("#EB2B392F"),Art.P("#B39366",1.4),new Rect(1,1,357,61),5,5);
                if(Mode=="down"){
                    Art.Txt(d,"Stranded",13,7,18,Art.Cream,true);Art.Txt(d,"A nearby squirrel can revive you",13,33,14,Art.Light);
                }else{
                    var target=Room.players.Find(q=>q.id==Room.spectateId && q.status=="alive");
                    if(target==null)target=Room.players.Find(q=>q.status=="alive" && q.id!=Room.localId);
                    Art.Txt(d,"SPECTATING",14,7,11,Art.Honey);
                    Art.Txt(d,target==null?"Waiting for survivors":target.name,14,22,20,Art.Cream,true,232);
                    bool more=Living()>1;
                    if(!more)d.PushOpacity(.36);
                    Art.Board(d,new Rect(260,12,36,38),false,true);Art.Board(d,new Rect(306,12,36,38),false,true);
                    Art.Poly(d,Art.Cream,282,22,273,31,282,40);Art.Poly(d,Art.Cream,318,22,327,31,318,40);
                    if(!more)d.Pop();
                }
            }d.Pop();
        }
    }
    internal sealed class StatusWindow : Window {
        private GameStatus status=new GameStatus();private IntPtr hwnd;
        private bool clickable;
        internal StatusWindow(Action<int> cycle) {
            status.Cycle=cycle;Content=status;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            Background=Brushes.Transparent;AllowsTransparency=true;ShowActivated=false;ShowInTaskbar=false;Focusable=false;
            Width=1;Height=1;Left=-32000;Top=-32000;Title="Go Nuts player status";
            SourceInitialized+=delegate{hwnd=new WindowInteropHelper(this).Handle;Styles();};
        }
        private void Styles(){if(hwnd==IntPtr.Zero)return;int ex=Win.GetStyle(hwnd,-20)|0x08000000|0x80;
            if(clickable)ex&=~0x20;else ex|=0x20;Win.SetStyle(hwnd,-20,ex);}
        internal void Update(Room r,IntPtr game,string mode,double age) {
            Win.Rect g;Win.Pt p=new Win.Pt();
            if(game==IntPtr.Zero||!Win.IsWindowVisible(game)||Win.IsIconic(game)||!Win.GetClientRect(game,out g)||!Win.ClientToScreen(game,ref p)){if(IsVisible)Hide();return;}
            uint fg;Win.GetWindowThreadProcessId(Win.GetForegroundWindow(),out fg);
            uint gp;Win.GetWindowThreadProcessId(game,out gp);
            if(fg!=gp && fg!=(uint)Process.GetCurrentProcess().Id){if(IsVisible)Hide();return;}
            double scale=Math.Min(g.R/1280.0,g.B/720.0);if(scale<=0)return;
            int w,h,x,y;
            if(mode=="intro"){w=g.R;h=(int)(145*scale);x=p.X;y=p.Y+g.B-h-(int)(12*scale);}
            else if(mode=="stamina"){w=(int)(175*scale);h=(int)(16*scale);x=p.X+(int)(g.R*.027);y=p.Y+g.B-(int)(48*scale);}
            else{w=(int)(360*scale);h=(int)(64*scale);x=p.X+(int)(23*scale);y=p.Y+g.B-h-(int)(18*scale);}
            status.Room=r;status.Mode=mode;status.IntroAge=age;clickable=mode=="spectate";
            if(!IsVisible)Show();Styles();
            Win.SetWindowPos(hwnd,new IntPtr(-1),x,y,Math.Max(1,w),Math.Max(1,h),0x10|0x40);status.InvalidateVisual();
        }
    }
    internal sealed class BranchWindow : Window {
        private readonly Session link;private readonly BranchView view=new BranchView();private readonly Pad pad=new Pad();
        private readonly Stopwatch watch=Stopwatch.StartNew();private readonly DispatcherTimer timer=new DispatcherTimer();
        private readonly StatusWindow status;private readonly int parent;private double lastProbe=-1,lastParent;
        private int gameId;private IntPtr game;private string phase="";private DateTime loadingStartedUtc;
        private double freezeRevealUntil;
        private bool wasWinter;
        private string displayedBoards,displayedFocus;
        private bool hasNativeScene;
        private IntPtr hwnd;
        private Win.Rect lastViewport;
        private int round=-1;private bool showedGame,shutting;private double revealedAt;
        internal BranchWindow(string dir,int parentId) {
            link=new Session(dir);parent=parentId;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowState=WindowState.Maximized;Title="Go Nuts";
            AllowsTransparency=true;Background=Brushes.Transparent;Content=view;
            SourceInitialized+=delegate{hwnd=new WindowInteropHelper(this).Handle;};
            status=new StatusWindow(delta=>Command("spectate",new[]{delta.ToString()}));
            view.Command=Command;view.Signal=delegate(string n){try{link.Signal(n);}catch(IOException ex){view.Trouble=ex.Message;}};
            view.Exit=Stop;
            Closed+=delegate{if(!shutting){try{link.Send("quit");}catch(IOException){}Stop();}};
            Loaded+=delegate{view.Focus();};
            timer.Interval=TimeSpan.FromMilliseconds(33);timer.Tick+=delegate{Tick();};timer.Start();
        }
        private void Stop(){if(shutting)return;shutting=true;timer.Stop();status.Close();Application.Current.Shutdown();}
        private void Command(string op,string[] args){try{link.Send(op,args);}catch(IOException ex){view.Trouble=ex.Message;}catch(UnauthorizedAccessException ex){view.Trouble=ex.Message;}}
        private void PublishVisual(string name,string layout,ref string displayed) {
            if(layout==displayed)return;
            string file=Path.Combine(link.Dir,name);
            try {
                File.WriteAllText(file+".tmp",layout,new System.Text.UTF8Encoding(false));
                if(File.Exists(file))File.Replace(file+".tmp",file,null);
                else File.Move(file+".tmp",file);
                displayed=layout;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        private bool MatchViewport(IntPtr target) {
            Win.Rect viewport; var origin=new Win.Pt();
            if(hwnd==IntPtr.Zero||!Win.IsWindowVisible(target)||Win.IsIconic(target)||
                !Win.GetClientRect(target,out viewport)||!Win.ClientToScreen(target,ref origin)||viewport.R<=0||viewport.B<=0)return false;
            if(!view.NativeScene||origin.X!=lastViewport.L||origin.Y!=lastViewport.T||
                viewport.R!=lastViewport.R||viewport.B!=lastViewport.B) {
                WindowState=WindowState.Normal;
                Win.SetWindowPos(hwnd,IntPtr.Zero,origin.X,origin.Y,viewport.R,viewport.B,0x10|0x4);
                viewport.L=origin.X;viewport.T=origin.Y;lastViewport=viewport;
            }
            return true;
        }
        private void Tick() {
            double now=watch.Elapsed.TotalSeconds;link.Poll(now);Room r=link.Room;
            if(parent>0 && now-lastParent>1){lastParent=now;try{using(var p=Process.GetProcessById(parent)){if(p.HasExited){Stop();return;}}}catch(ArgumentException){Stop();return;}}
            if(r.phase=="closed"||r.phase=="quit"){Stop();return;}
            if(phase!=r.phase || (r.phase=="loading"&&r.round!=round)) {
                Squirrel local=r.Local();
                if(r.phase=="post" && phase=="playing" && wasWinter && local!=null && local.status=="frozen")
                    freezeRevealUntil=now+1.4;
                if(r.phase=="loading"){
                    // Include a short scheduling skew between writer and UI reads.
                    loadingStartedUtc=DateTime.UtcNow.AddSeconds(-Math.Max(.5,r.phaseAge+.25));showedGame=false;
                }else if(r.phase=="lobby" || r.phase=="title"){showedGame=false;game=IntPtr.Zero;gameId=0;}
                phase=r.phase;round=r.round;
            }
            if(r.phase=="playing") wasWinter=r.remaining==0;
            if(now-lastProbe>.2) {
                lastProbe=now;
                try{if(link.HasGame){using(var p=Process.GetProcessById(link.GamePid)){game=p.MainWindowHandle;gameId=p.Id;}}else{game=IntPtr.Zero;gameId=0;}}
                catch(ArgumentException){game=IntPtr.Zero;}catch(InvalidOperationException){game=IntPtr.Zero;}
                hasNativeScene=game!=IntPtr.Zero && File.Exists(Path.Combine(link.Dir,"branch-live.tsv"));
            }
            bool native=hasNativeScene&&(r.phase=="title"||r.phase=="lobby")&&MatchViewport(game);
            uint front;
            Win.GetWindowThreadProcessId(Win.GetForegroundWindow(),out front);
            if(native && !view.NativeScene && front==(uint)gameId) { Show(); Activate(); view.Focus(); }
            Topmost=native&&(IsActive||front==(uint)gameId);
            if(native && front==(uint)gameId && !IsActive){Activate();view.Focus();}
            if(!native && view.NativeScene) WindowState=WindowState.Maximized;
            view.NativeScene=native;
            view.Platform=link.Platform;view.SetRoom(r,now);view.Time=now;view.Age=r.phaseAge>0?r.phaseAge:now-link.LastChange;
            view.Trouble=link.Trouble;
            if(r.phase=="loading" && game!=IntPtr.Zero && !showedGame){
                string pawn=Path.Combine(link.Dir,"pawn.tsv");
                try {
                    if(File.GetLastWriteTimeUtc(pawn)>=loadingStartedUtc) {
                        using(var stream=new FileStream(pawn,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                        using(var reader=new StreamReader(stream)) {
                            string[] record=reader.ReadToEnd().Trim().Split('\t');
                            double x,y,z;
                            if(record.Length>=4 && Double.TryParse(record[1],NumberStyles.Float,CultureInfo.InvariantCulture,out x) &&
                               Double.TryParse(record[2],NumberStyles.Float,CultureInfo.InvariantCulture,out y) &&
                               Double.TryParse(record[3],NumberStyles.Float,CultureInfo.InvariantCulture,out z) && (x!=0||y!=0||z!=0)){
                                showedGame=true;revealedAt=now;
                            }
                        }
                    }
                } catch(IOException){} catch(UnauthorizedAccessException){}
            }
            if(r.phase=="playing" && game!=IntPtr.Zero && !showedGame){showedGame=true;revealedAt=now;}
            bool park=(r.phase=="playing" || r.phase=="loading" || (r.phase=="post" && now<freezeRevealUntil)) && showedGame && game!=IntPtr.Zero;
            if(park){
                if(IsVisible){bool active=IsActive;Hide();if(active)Win.SetForegroundWindow(game);}
                Squirrel me=r.Local();string state=me==null?"alive":me.status;
                string mode=now-revealedAt<1.85?"intro":state=="frozen"||state=="returned"||state=="gone"?"spectate":state=="downed"?"down":"stamina";
                status.Update(r,game,mode,now-revealedAt);
            }else {
                if(status.IsVisible) status.Hide();
                if(!IsVisible){Show();Activate();view.Focus();}
                // Show a loading runner, including the brief process-start gap.
                if(r.phase=="playing" && game==IntPtr.Zero){var wait=new Room{phase="loading",map=r.map,players=r.players};view.SetRoom(wait,now);}
                if(IsActive)pad.Poll(view,now);
                PublishVisual("branch-boards.tsv",r.phase=="title"||r.phase=="lobby"?view.BoardLayout:"",ref displayedBoards);
                PublishVisual("branch-focus.tsv",view.SquirrelFocus??"",ref displayedFocus);
                view.InvalidateVisual();
            }
        }
    }
    internal static class Program {
        private static Room Sample(string phase,int count) {
            string[] names={"Juniper","Pip","Bramble","Sorrel","Maple","Ash","Hazel","Cedar"};
            Room r=new Room{phase=phase,localId="1",hostId="1",winnerId="3",map=1,remaining=53,duration=180,quota=12,teamBanked=28,invite="localhost"};
            for(int i=0;i<count;i++)r.players.Add(new Squirrel{id=(i+1).ToString(),name=names[i],ready=i%3!=1,vote=i%4,
                nuts=2+i,banked=i%3!=2?2+i:0,status=i%3!=2?"returned":"frozen",stamina=72});
            return r;
        }
        [STAThread] public static int Main(string[] args) {
            try{
                string dir=null,preview=null,phase="lobby";int parent=0,count=8;double age=3;
                for(int i=0;i<args.Length;i+=2){if(i+1>=args.Length)return 2;
                    switch(args[i]){
                        case "--session":dir=args[i+1];break;case "--parent":parent=Int32.Parse(args[i+1]);break;
                        case "--preview":preview=args[i+1];break;case "--phase":phase=args[i+1];break;
                        case "--count":count=Math.Min(8,Math.Max(0,Int32.Parse(args[i+1])));break;
                        case "--age":age=Double.Parse(args[i+1],CultureInfo.InvariantCulture);break;default:return 2;
                    }
                }
                if(preview!=null){
                    var view=new BranchView{Preview=true,Time=20,Age=age};
                    Room r=Sample(phase,count);
                    if(dir!=null){Session s=new Session(dir);s.Poll(1);r=s.Room;}
                    view.SetRoom(r,0);view.Measure(new Size(1280,720));view.Arrange(new Rect(0,0,1280,720));view.UpdateLayout();
                    var bmp=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);bmp.Render(view);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                    using(var f=File.Create(preview))png.Save(f);return 0;
                }
                if(String.IsNullOrEmpty(dir))return 2;
                try{Win.SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){Win.SetProcessDPIAware();}
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                return app.Run(new BranchWindow(dir,parent));
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
