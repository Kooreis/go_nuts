using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GoNuts.Progression;

namespace GoNuts.Branch {
    internal sealed class Choice {
        internal Rect Box; internal string Id; internal Action Action;
    }
    internal sealed class BranchView : FrameworkElement {
        internal Room Room=new Room(); internal PlatformInfo Platform=new PlatformInfo();
        internal Action<string,string[]> Command; internal Action<string> Signal; internal Action Exit;
        internal double Time,Age; internal string Trouble="";
        internal bool Preview; private bool controllerAction;
        internal bool NativeScene;
        internal string SquirrelFocus {get;private set;}
        internal string BoardLayout { get { return boards.ToString(); } }
        private readonly StringBuilder boards=new StringBuilder();
        private bool captureBoards;
        private readonly DrawingImage background=Art.Background();
        private readonly List<Choice> choices=new List<Choice>();
        private readonly Dictionary<string,double> arrivals=new Dictionary<string,double>();
        private string phase="", focus="", modal="", edit="name", keyboard="", flash="";
        private string nickname="", invitation=""; private double flashUntil;
        private bool lower; private Point mouse=new Point(-1,-1);
        private string pending=""; private double pendingAt;
        private double screenScale=1, left, top;
        internal BranchView() {
            Focusable=true;ClipToBounds=true;
            MouseMove+=delegate(object sender,MouseEventArgs e){mouse=Logical(e.GetPosition(this));};
            MouseLeave+=delegate{mouse=new Point(-1,-1);};
            MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                controllerAction=false;
                e.Handled=Tap(Logical(e.GetPosition(this)));
            };
            TextInput+=delegate(object sender,TextCompositionEventArgs e){
                if((modal=="host"||modal=="join") && !String.IsNullOrEmpty(e.Text)) {Append(e.Text); e.Handled=true;}
            };
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape){Back();e.Handled=true;}
                else if(e.Key==Key.Enter || (e.Key==Key.Space && modal=="")){Activate();e.Handled=true;}
                else if(e.Key==Key.Left||e.Key==Key.Right||e.Key==Key.Up||e.Key==Key.Down||e.Key==Key.Tab){
                    int dx=e.Key==Key.Left?-1:e.Key==Key.Right||e.Key==Key.Tab?1:0,dy=e.Key==Key.Up?-1:e.Key==Key.Down?1:0;
                    Navigate(dx,dy);e.Handled=true;
                }else if(e.Key==Key.Back && modal!=""){Erase();e.Handled=true;}
                else if(e.Key==Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && modal!=""){Paste();e.Handled=true;}
            };
        }
        private Point Logical(Point p) {return new Point((p.X-left)/screenScale,(p.Y-top)/screenScale);}
        internal bool Tap(Point p){for(int i=choices.Count-1;i>=0;i--)if(choices[i].Box.Contains(p)){focus=choices[i].Id;choices[i].Action();InvalidateVisual();return true;}return false;}
        private static double Sat(double t){return Math.Max(0,Math.Min(1,t));}
        private static double Ease(double t){t=Sat(t);return t*t*(3-2*t);}
        private static double Mix(double a,double b,double t){return a+(b-a)*t;}
        private static double TopOfBranch(double x){
            double[] xs={0,120,240,420,600,725,935,1110,1250},ys={290,348,385,408,414,409,382,356,347};
            for(int i=1;i<xs.Length;i++)if(x<=xs[i])return Mix(ys[i-1],ys[i],Sat((x-xs[i-1])/(xs[i]-xs[i-1])));
            return ys[ys.Length-1];
        }
        private static double Slot(int i){return 218+i*129;}
        private void Send(string op,params string[] args){if(Command!=null) Command(op,args);}
        private void Flash(string text){flash=text;flashUntil=Time+3.1;}
        private void Copy(string value){try{if(!String.IsNullOrEmpty(value)){Clipboard.SetText(value);Flash("Invite copied");}}catch(Exception){Flash("Clipboard unavailable");}}
        private void Paste(){try{if(Clipboard.ContainsText())Append(Clipboard.GetText());}catch(Exception){Flash("Clipboard unavailable");}}
        private void Append(string s){if(edit=="name") nickname=Session.Clean(nickname+s,24);else invitation=Session.Clean(invitation+s,320);}
        private void Erase(){if(edit=="name" && nickname.Length>0)nickname=nickname.Substring(0,nickname.Length-1);else if(edit=="invite" && invitation.Length>0)invitation=invitation.Substring(0,invitation.Length-1);}
        internal void Back(){if(SquirrelFocus!=null){SquirrelFocus=null;focus="";}else if(keyboard!=""){keyboard="";focus="field-"+edit;}else if(modal!=""){modal="";focus="";}else if(Room.phase=="title"){modal="quit";focus="cancel";}else if(Room.phase!="playing"){modal="leave";focus="cancel";}InvalidateVisual();}
        internal void Activate(bool fromController=false) {controllerAction=fromController;var hit=choices.Find(c=>c.Id==focus);if(hit==null && choices.Count>0)hit=choices[0];if(hit!=null)hit.Action();}
        internal void Navigate(int dx,int dy) {
            if(choices.Count==0)return;
            int i=choices.FindIndex(c=>c.Id==focus);
            if(i<0){focus=choices[0].Id;return;}
            Point a=Middle(choices[i].Box);double best=Double.MaxValue;Choice pick=null;
            foreach(var c in choices){if(c==choices[i])continue;var b=Middle(c.Box);double f=(b.X-a.X)*dx+(b.Y-a.Y)*dy;
                if(f<=1)continue;double cross=Math.Abs((b.Y-a.Y)*dx-(b.X-a.X)*dy);double score=f+cross*4;
                if(score<best){best=score;pick=c;}
            }
            if(pick==null)pick=choices[(i+(dx+dy>=0?1:-1)+choices.Count)%choices.Count];
            focus=pick.Id; if(focus.StartsWith("field-"))edit=focus.Substring(6);mouse=new Point(-1,-1);InvalidateVisual();
        }
        private static Point Middle(Rect r){return new Point(r.X+r.Width/2,r.Y+r.Height/2);}
        private bool Hit(Rect r,string id,Action a,bool active) {
            if(active)choices.Add(new Choice{Box=r,Id=id,Action=a});
            return active && (r.Contains(mouse) || id==focus);
        }
        private void Button(DrawingContext d,double x,double y,double w,double h,string text,string id,Action action,bool primary=false,bool active=true) {
            var r=new Rect(x,y,w,h);bool hover=Hit(r,id,action,active);
            if(captureBoards) {
                RecordBoard(id,x,y,w,h,text,hover||primary&&active);
                if(NativeScene)return;
            }
            if(!active)d.PushOpacity(.65);
            Art.Board(d,r,hover||primary,!primary);
            if(hover){Art.Line(d,Art.Honey,3,x+10,y+h-5,x+w-10,y+h-5);}
            Art.Txt(d,text,x+w/2,y+(h-24)/2-1,h>52?21:16,active?Art.Cream:Art.Light,false,w-20,true);
            if(!active)d.Pop();
        }
        private void RecordBoard(string id,double x,double y,double w,double h,string label,bool highlighted) {
            boards.AppendFormat(CultureInfo.InvariantCulture,"{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\n",
                id,x,y,w,h,highlighted?1:0,Session.Clean(label,60));
        }
        internal void SetRoom(Room next,double now) {
            if(next.phase!=phase){
                phase=next.phase; focus="";modal="";keyboard="";pending="";SquirrelFocus=null;
                if(phase=="post" && !Preview) Drum.Play();
            }
            var here=new HashSet<string>(); foreach(var p in next.players){
                here.Add(p.id);if(!arrivals.ContainsKey(p.id)) arrivals.Add(p.id,now);
            }
            foreach(var k in new List<string>(arrivals.Keys)) if(!here.Contains(k))arrivals.Remove(k);
            if(nickname=="" && !String.IsNullOrWhiteSpace(Platform.displayName))nickname=Session.Clean(Platform.displayName,24);
            Room=next;
            if(SquirrelFocus!=null&&SquirrelFocus!="0"&&!here.Contains(SquirrelFocus))SquirrelFocus=null;
        }
        private void Prompt(string kind){modal=kind;edit=kind=="join"?"invite":"name";focus="field-"+edit;if(String.IsNullOrWhiteSpace(nickname))nickname="Squirrel";}
        private void Submit() {
            string who=nickname.Trim();
            if(who.Length==0){Flash("Enter a name");return;}
            if(modal=="join"&&String.IsNullOrWhiteSpace(invitation)){Flash("Enter an invite");return;}
            if(pending!="" && Time-pendingAt<3)return;
            if(modal=="join")Send("join",who,invitation.Trim()); else Send("host",who);
            pending=modal=="join"?"Joining the branch…":"Opening the branch…";pendingAt=Time;modal="";keyboard="";focus="";
        }
        protected override void OnRender(DrawingContext d) {
            choices.Clear();boards.Clear();
            d.DrawRectangle(Art.B(NativeScene?"#01000000":"#243D37"),null,new Rect(RenderSize));
            screenScale=Math.Min(ActualWidth/1280,ActualHeight/720);if(screenScale<=0)return;
            left=(ActualWidth-1280*screenScale)/2;top=(ActualHeight-720*screenScale)/2;
            d.PushTransform(new TranslateTransform(left,top));d.PushTransform(new ScaleTransform(screenScale,screenScale));d.PushClip(new RectangleGeometry(new Rect(0,0,1280,720)));
            string p=Room.phase??"title";bool board=p=="choose"||p=="vote"||p=="lottery";
            if(SquirrelFocus!=null){SkillTree(d);}
            else if(p=="loading"||p=="intro"){Load(d,p);}
            else {
                if(!NativeScene)d.DrawImage(background,new Rect(-2,-2,1284,724));
                if(p=="post"){Results(d);}else if(board){MapBoard(d);}else{
                    if(!NativeScene){Art.Bough(d);DrawTitleSign(d,p=="title");BranchSquirrels(d,p=="title");}
                    captureBoards=true;
                    if(p=="title")Title(d);else Lobby(d);
                    SquirrelTargets(d,p=="title");
                    captureBoards=false;
                }
            }
            if(modal!="")Modal(d);
            string msg=Time<flashUntil?flash:!String.IsNullOrEmpty(Room.error)?Session.Clean(Room.error,115):Trouble;
            if(!String.IsNullOrEmpty(msg)){
                d.DrawRoundedRectangle(Art.B("#E92B3430"),null,new Rect(244,10,792,31),6,6);
                Art.Txt(d,msg,640,15,15,Art.Cream,false,770,true);
            }
            d.Pop();d.Pop();d.Pop();
        }
        private void SquirrelTargets(DrawingContext d,bool title) {
            if(modal!="")return;
            int count=title?1:Room.players.Count;
            for(int seat=0;seat<count;seat++){
                var squirrel=title?null:Room.players[seat];
                string id=title?"0":squirrel.id;
                double x=NativeScene?(title?742:362+seat*76):(title?778:Slot(seat));
                Rect region=new Rect(x-36,NativeScene?359:TopOfBranch(x)-78,72,114);
                bool hover=Hit(region,"squirrel-"+id,()=>{
                    if(squirrel!=null&&id==Room.localId&&squirrel.ready)Send("ready","0");
                    SquirrelFocus=id;focus="skills-back";InvalidateVisual();
                },true);
                if(hover)Art.Txt(d,id=="0"||id==Room.localId?"Edit skills":"View skills",x,region.Y-24,14,Art.Cream,true,108,true);
            }
            if(title&&count>0)Art.Txt(d,"Select your squirrel to open skills",742,497,16,Art.Cream,false,320,true);
        }
        private void SkillTree(DrawingContext d) {
            Squirrel player=Room.players.Find(p=>p.id==SquirrelFocus);
            bool own=SquirrelFocus=="0"||SquirrelFocus==Room.localId;
            var progress=Room.progress??new ProgressView();
            int value=own?progress.value:player==null?0:player.lifetimeValue;
            int[] ranks=own?progress.ranks:player==null?Skills.Empty():player.skills;
            if(!Skills.Valid(value,ranks))ranks=Skills.Empty();
            if(!NativeScene){d.DrawImage(background,new Rect(0,0,1280,720));Art.SquirrelBody(d,270,552,3.15,0,Time*1.6);}
            d.DrawRoundedRectangle(Art.B("#EE25342E"),Art.P("#BA9062",2),new Rect(508,39,737,642),15,15);
            int level=Skills.Points(value),available=level-Skills.Spent(ranks);
            string label=own&&player==null?"Your squirrel":player==null?"Squirrel":player.name;
            Art.Txt(d,label,544,65,36,Art.Cream,true,648);
            Art.Txt(d,"Level "+level+" / 100   ·   "+available+" unspent",545,113,19,Art.Honey,false,655);
            string detail=level==Skills.PointLimit?"All skill points earned":
                (value%Skills.ValuePerPoint)+" / "+Skills.ValuePerPoint+" returned nut value toward next level";
            Art.Txt(d,detail,545,143,15,Art.Light,false,655);
            double[] x={548,548,894,548,894},y={186,326,326,466,466};
            string hint=own?"Return nuts to level up. Assign or refund ranks between rounds.":"Viewing this player’s skills";
            Art.Line(d,Art.Honey,2,698,446,698,466);
            Art.Line(d,Art.Honey,2,846,527,894,527);
            for(int node=0;node<Skills.Tree.Length;node++){
                Perk perk=Skills.Tree[node];int rank=ranks[node],key=node;
                double px=x[node],py=y[node];
                bool unlocked=perk.Parent<0||ranks[perk.Parent]>0;
                var box=new Rect(px,py,294,119);
                if(box.Contains(mouse))hint=perk.Description;
                d.DrawRoundedRectangle(Art.B(unlocked?"#344A3C":"#2C3934"),Art.P(unlocked?"#77674D":"#4A5143",1),box,8,8);
                Art.Txt(d,perk.Name,px+13,py+7,21,Art.Cream,true,212);
                Art.Txt(d,rank+" / "+Skills.RankLimit,px+235,py+12,16,Art.Honey,true,54);
                bool next=own&&rank<Skills.RankLimit;
                string effect=unlocked?(next?"Next  ":"")+Skills.Detail(node,next?rank+1:rank):"Requires "+Skills.Tree[perk.Parent].Name+" I";
                Art.Txt(d,effect,px+13,py+42,16,Art.Light,false,268);
                for(int j=0;j<Skills.RankLimit;j++)
                    d.DrawRoundedRectangle(Art.B(j<rank?Art.Honey:"#596451"),null,new Rect(px+13+j*20,py+82,14,6),2,2);
                if(!own)continue;
                bool ready=player!=null&&player.ready;
                bool children=rank==1&&Enumerable.Range(0,Skills.Tree.Length).Any(i=>Skills.Tree[i].Parent==key&&ranks[i]>0);
                Button(d,px+151,py+72,36,32,"−","refund-"+node,()=>Send("rank",key.ToString(),"-1"),false,!ready&&rank>0&&!children);
                Button(d,px+195,py+72,83,32,"+  "+Skills.RankCost+" pts","rank-"+node,()=>Send("rank",key.ToString(),"1"),true,
                    !ready&&unlocked&&rank<Skills.RankLimit&&available>=Skills.RankCost);
            }
            Art.Txt(d,hint,545,608,15,Art.Light,false,658);
            Button(d,548,630,150,32,"Back","skills-back",Back);
        }
        private void DrawTitleSign(DrawingContext d,bool large) {
            d.PushTransform(new TranslateTransform(large?80:58,large?36:29));d.PushTransform(new RotateTransform(-2.5,185,65));
            if(!large)d.PushTransform(new ScaleTransform(.78,.78));
            Art.Rope(d,59,-73,24);Art.Rope(d,308,-73,24);
            Art.Board(d,new Rect(0,0,374,111),true);
            Art.Shape(d,"M 4,1 L 20,-4 56,-6 100,-2 139,-5 166,-3 203,-7 239,-3 272,-4 319,-2 359,-5 371,-2 375,6 366,9 354,6 338,11 294,6 259,10 218,5 180,8 158,5 120,9 83,5 61,8 40,5 18,9 4,7 Z","#F4E9CB");
            Art.Txt(d,"GO NUTS",189,22,59,"#563C2D",true,350,true);Art.Txt(d,"GO NUTS",187,18,59,Art.Cream,true,350,true);
            d.DrawEllipse(Art.B("#433B2C"),null,new Point(56,14),4,4);d.DrawEllipse(Art.B("#433B2C"),null,new Point(307,14),4,4);
            if(!large)d.Pop();d.Pop();d.Pop();
        }
        private void BranchSquirrels(DrawingContext d,bool atTitle) {
            if(atTitle){Art.SquirrelBody(d,778,TopOfBranch(778),1.43,0,Time*1.8);return;}
            for(int i=0;i<8;i++){
                double x=Slot(i),y=TopOfBranch(x);
                if(i>=Room.players.Count){d.DrawEllipse(Art.B("#9B8966"),null,new Point(x,y+9),4,1.8);continue;}
                Squirrel p=Room.players[i]; double age=Preview?5:Time-arrivals[p.id],t=Sat(age/1.55),ax=x,ay=y,angle=0;
                if(t<.35){double k=t/.35; ax=Mix(-90,87,k)+Math.Sin(k*Math.PI*2)*29;ay=Mix(-52,371,k);angle=79-12*k;}
                else if(t<.65){double k=(t-.35)/.3;ax=Mix(87,190,Ease(k));ay=Mix(371,TopOfBranch(190),k)+Math.Sin(k*Math.PI)*67;angle=Mix(66,-23,k);}
                else if(t<1){double k=(t-.65)/.35;ax=Mix(190,x,Ease(k));ay=Mix(TopOfBranch(190),y,k)-Math.Abs(Math.Sin(k*3*Math.PI))*9;angle=Mix(-23,0,k);}
                d.PushTransform(new RotateTransform(angle,ax,ay));
                Art.SquirrelBody(d,ax,ay,.84,i,Time*(t<1?19:1.8)+i);d.Pop();
                double opacity=Sat((t-.7)/.3);if(opacity<=0)continue;d.PushOpacity(opacity);
                double tagY=y+26+(i%2)*4;Art.Rope(d,x-38,y+7,tagY+4);Art.Rope(d,x+39,y+7,tagY+4);
                Art.Board(d,new Rect(x-60,tagY,120,37),false,true);
                string name=String.IsNullOrWhiteSpace(p.name)?"Squirrel":p.name;
                Art.Txt(d,name,x,tagY+8,15,p.id==Room.localId?Art.Honey:Art.Cream,false,100,true);
                if(p.ready){var badge=new Rect(x-23,tagY+32,48,17);d.DrawRoundedRectangle(Art.B("#456955"),null,badge,2,2);Art.Txt(d,"READY",x+1,tagY+33,10,Art.Cream,false,45,true);}
                d.Pop();
            }
        }
        private void Title(DrawingContext d){
            if(!NativeScene)Art.Txt(d,"Play",154,509,28,Art.Cream,true);
            Button(d,148,551,194,55,"Host a branch","host",()=>Prompt("host"),true);
            Button(d,359,551,183,55,"Join a branch","join",()=>Prompt("join"));
            Button(d,557,551,99,55,"Quit","quit",()=>{modal="quit";focus="cancel";});
            if(!String.IsNullOrEmpty(Platform.platform)){
                if(!Platform.signedIn && String.Equals(Platform.platform,"epic",StringComparison.OrdinalIgnoreCase))
                    Button(d,961,553,178,49,"Epic sign in","signin",()=>Signal("platform-login"));
            }
            if(pending!=""&&Time-pendingAt<8)Art.Txt(d,pending,152,620,16,Art.Light);
        }
        private void Lobby(DrawingContext d){
            Squirrel me=Room.Local();int ready=Room.players.FindAll(q=>q.ready).Count;
            if(!NativeScene){
                Art.Txt(d,"On the branch",112,533,32,Art.Cream,true);
                Art.Txt(d,String.Format("{0} / 8 players   ·   {1} ready",Room.players.Count,ready),115,578,19,Art.Light);
            }
            RecordBoard("roster",112,546,319,55,Room.players.Count+" / 8 players   |   "+ready+" ready",false);
            Button(d,480,546,158,55,me!=null&&me.ready?"Unready":"Ready","ready",()=>Send("ready",me!=null&&me.ready?"0":"1"),true,me!=null);
            Button(d,650,546,161,55,"Invite friends","friends",()=>{Signal("platform-invite");if(!Platform.signedIn && !String.IsNullOrEmpty(Room.invite))Copy(Room.invite);else Flash("Opening friends");});
            Button(d,823,546,143,55,"Copy invite","copy",()=>Copy(Room.invite),false,!String.IsNullOrEmpty(Room.invite));
            Button(d,976,546,105,55,"Leave","leave",()=>{modal="leave";focus="cancel";});
            Button(d,481,616,133,37,Room.micMuted?"Mic off":"Mic on","mic",()=>Send("mute",Room.micMuted?"0":"1"));
            Button(d,627,616,176,37,Room.pushToTalk?"Push to talk · V":"Open mic","ptt",()=>Send("ptt",Room.pushToTalk?"0":"1"));
            if(!String.IsNullOrWhiteSpace(Room.voice))Art.Txt(d,Room.voice,819,626,13,Art.Light,false,291);
        }
        private void MapBoard(DrawingContext d){
            string p=Room.phase;
            double z=p=="choose"?Ease(Age/.95):1;
            d.PushTransform(new ScaleTransform(1+.34*z,1+.34*z,640,355));Art.Bough(d);
            if(z<.99){d.PushOpacity(1-z);BranchSquirrels(d,false);d.Pop();}
            d.Pop();
            d.DrawRectangle(Art.B("#55273532"),null,new Rect(0,0,1280,720));
            double drop=p=="choose"?1-Ease((Age-.23)/.70):0;
            double y=-520*drop;
            d.PushTransform(new TranslateTransform(0,y));
            Art.Rope(d,316,-60,81);Art.Rope(d,965,-60,81);
            Art.Board(d,new Rect(232,57,816,473),false,true);
            string h=p=="lottery"?"The draw":p=="choose"?(Room.Host()?"Choose your host pick":"Waiting for the host"):"Vote for a map";
            Art.Txt(d,h,640,84,35,Art.Cream,true,780,true);
            if(p=="lottery"){DrawLottery(d);}
            else{
                for(int i=0;i<4;i++){
                    int k=i; var r=new Rect(265+(i%2)*378,148+(i/2)*156,365,141);
                    Squirrel me=Room.Local();
                    bool mine=(p=="choose"&&Room.map==i)||(p=="vote"&&me!=null&&me.vote==i);
                    bool active=(p=="choose"?Room.Host():true)&&drop<.02;
                    bool hover=Hit(r,"map"+i,()=>{if(p=="choose")Send("open",k.ToString());else Send("vote",k.ToString());},active);
                    Art.Board(d,r,mine||hover);Art.MapArt(d,new Rect(r.X+6,r.Y+6,r.Width-12,89),i);
                    Art.Txt(d,Art.Maps[i],r.X+13,r.Y+100,21,Art.Cream,true,225);
                    if(p=="vote"){
                        int n=Room.players.FindAll(q=>q.vote==k).Count;
                        Art.Txt(d,(mine?"✓  ":"")+n+(n==1?" vote":" votes"),r.Right-95,r.Y+105,15,Art.Light,false,86);
                    }else if(hover) Art.Txt(d,"Select",r.Right-75,r.Y+105,15,Art.Honey);
                }
                string foot=p=="vote"?"One ballot per squirrel":Room.Host()?"Your pick opens the ballot":"The host opens the ballot";
                Art.Txt(d,foot,640,475,15,Art.Light,false,700,true);
            }
            d.Pop();
            // In this camera the player looks out past the squirrels' ears.
            Art.Shape(d,"M -20,651 Q 253,613 549,642 T 991,640 L 1302,602 1300,742 -10,751 Z","#503F30");
            int count=Math.Max(1,Room.players.Count);for(int i=0;i<count;i++){
                double x=640+(i-(count-1)/2.0)*Math.Min(132,880.0/count);
                double floor=699+(1-z)*96+Math.Cos(i*.65)*10;
                Art.SquirrelBody(d,x,floor,.67+.56*z,i,0,true);
                if(i<Room.players.Count)Art.Txt(d,Room.players[i].name,x,floor-122,15,Art.Cream,false,113,true);
            }
            if(p=="lottery" && Age>4){d.PushOpacity(Ease((Age-4)/.5));d.DrawRectangle(Art.B("#192824"),null,new Rect(0,0,1280,720));d.Pop();}
        }
        private void DrawLottery(DrawingContext d){
            var voted=Room.players.FindAll(p=>p.vote>=0&&p.vote<4);
            if(voted.Count==0){
                if(Room.map>=0&&Room.map<4)Art.Txt(d,Art.Maps[Room.map],640,281,39,Art.Honey,true,700,true);
                Art.Txt(d,"Host’s fallback",640,335,18,Art.Light,false,600,true);
                return;
            }
            int win=Math.Max(0,voted.FindIndex(p=>p.id==Room.winnerId));
            double t=Sat(Age/3.6),turns=voted.Count*3+win;
            double cursor=turns*(1-Math.Pow(1-t,2.25));
            int index=((int)Math.Floor(cursor+.5))%voted.Count;
            int columns=Math.Min(4,voted.Count);
            for(int i=0;i<voted.Count;i++){
                int row=i/4, n=Math.Min(columns,voted.Count-row*4);
                double x=640+(i%4-(n-1)/2.0)*158, y=(voted.Count>4?198+row*132:267);
                double amount=1-Math.Min(1,Math.Abs(cursor-Math.Round((cursor-i)/voted.Count)*voted.Count-i));
                bool marked=i==index;
                Art.Txt(d,voted[i].name,x,y-29,16,marked?Art.Honey:Art.Cream,false,151,true);
                d.PushTransform(new ScaleTransform(Math.Max(.12,Math.Abs(Math.Cos((1-t)*Age*8+i*.17)))*(.83+.26*amount),.83+.26*amount,x,y+34));
                var badge=new Rect(x-44,y,88,74);Art.Board(d,badge,marked);
                Art.Portrait(d,x,y+48,.67,Room.players.IndexOf(voted[i]));d.Pop();
                Art.Txt(d,voted[i].vote>=0&&voted[i].vote<4?Art.Maps[voted[i].vote]:"",x,y+74,13,Art.Light,false,141,true);
            }
            if(t>=1 && Room.map>=0&&Room.map<4)Art.Txt(d,Art.Maps[Room.map],640,463,22,Art.Honey,true,700,true);
        }
        private void Load(DrawingContext d,string p){
            d.DrawRectangle(Art.B("#192824"),null,new Rect(0,0,1280,720));
            int count=Math.Max(1,Room.players.Count);
            if(Age<1.8 || p=="loading"){
                double run=Time*11;double x=640+Math.Sin(Time*1.7)*14;
                Art.SquirrelBody(d,x,344-Math.Abs(Math.Sin(run))*6,1,0,run);
                for(int i=0;i<5;i++){double t=(Time*.85+i*.22)%1;d.PushOpacity(1-t);Art.Line(d,"#8B8866",2,603-42*t,351+i%2*2,600-42*t,351+i%2*2);d.Pop();}
                Art.Txt(d,Room.map>=0&&Room.map<4?"Loading "+Art.Maps[Room.map]:"Loading the park",640,380,26,Art.Cream,true,800,true);
            }else Intro(d,count,Age-1.8);
        }
        internal void Intro(DrawingContext d,int count,double age){
            for(int i=0;i<count;i++){
                double x=640+(i-(count-1)/2.0)*Math.Min(121,850.0/count), t=Sat((age-i*.1)/.65);
                d.DrawEllipse(Art.B("#0F1C19"),null,new Point(x,442),40,8);
                if(t>0){d.PushClip(new RectangleGeometry(new Rect(x-78,285,156,156)));Art.SquirrelBody(d,x,442+77*(1-t)-28*Math.Sin(t*Math.PI),.88,i,age*5);d.Pop();}
            }
        }
        private void Results(DrawingContext d){
            d.DrawRectangle(Art.B("#88233430"),null,new Rect(0,0,1280,720));Art.Rope(d,382,-50,94);Art.Rope(d,903,-50,94);
            Art.Board(d,new Rect(268,72,744,560),false,true);
            bool home=Room.players.Exists(q=>q.status=="returned");
            Art.Txt(d,home?"Back at the tree":"Winter took the stash",640,102,35,Art.Cream,true,690,true);
            double tally=Ease((Age-.35)/2.1);
            Art.Txt(d,Math.Floor(Room.teamBanked*tally).ToString()+" / "+Room.quota+" nuts returned",640,158,25,Art.Honey,true,680,true);
            Art.Txt(d,"Foraged",765,202,13,Art.Light,false,73,true);Art.Txt(d,"Brought home",895,202,13,Art.Light,false,115,true);
            int n=Math.Min(8,Room.players.Count);double h=36;
            for(int i=0;i<n;i++){
                var a=Room.players[i];double y=225+i*h;
                Art.Line(d,"#68634E",1,324,y+h-2,960,y+h-2);
                Art.SquirrelBody(d,354,y+31,.29,i,0);
                Art.Txt(d,a.name,390,y+6,17,Art.Cream,false,286);
                string status=a.status=="returned"?"Reached the tree":a.status=="downed"?"Stranded":a.status=="gone"?"Left the park":"Frozen";
                Art.Txt(d,status,567,y+7,14,Art.Light,false,145);
                Art.Txt(d,Math.Floor(Math.Max(a.nuts,a.banked)*tally).ToString(),765,y+5,18,Art.Cream,true,70,true);
                Art.Txt(d,"+"+Math.Floor(Math.Max(0,a.banked)*tally),895,y+5,19,Art.Honey,true,82,true);
            }
            Button(d,423,550,208,49,Room.Host()?"Back to branch":"Waiting for host","again",()=>Send("again"),true,Room.Host());
            Button(d,647,550,208,49,"Leave","leave",()=>{modal="leave";focus="cancel";});
        }
        private void Modal(DrawingContext d){
            choices.Clear();d.DrawRectangle(Art.B("#C61A2926"),null,new Rect(0,0,1280,720));
            if(keyboard!=""){Keys(d);return;}
            if(modal=="leave"||modal=="quit"){
                Art.Board(d,new Rect(400,239,480,210),false,true);
                Art.Txt(d,modal=="leave"?"Leave this branch?":"Quit Go Nuts?",640,273,29,Art.Cream,true,420,true);
                Button(d,448,350,167,54,"Stay","cancel",()=>{modal="";focus="";});
                Button(d,661,350,167,54,modal=="leave"?"Leave":"Quit","yes",()=>{if(modal=="leave"){Send("leave");modal="";}else{Send("quit");if(Exit!=null)Exit();}},true);return;
            }
            bool join=modal=="join"; double y=join?157:219,h=join?406:285;
            Art.Board(d,new Rect(383,y,514,h),false,true);
            Art.Txt(d,join?"Join a branch":"Host a branch",640,y+26,31,Art.Cream,true,475,true);
            Field(d,"name","Your name",nickname,424,y+94,432);
            if(join){Field(d,"invite","Invite",invitation,424,y+200,338);Button(d,770,y+222,84,43,"Paste","paste",Paste);}
            Button(d,427,y+h-81,150,50,"Back","back",()=>{modal="";focus="";});
            Button(d,625,y+h-81,229,50,join?"Join branch":"Open branch","submit",Submit,true);
        }
        private void Field(DrawingContext d,string key,string name,string value,double x,double y,double w){
            Art.Txt(d,name,x,y-5,15,Art.Light);var r=new Rect(x,y+22,w,42);
            bool hover=Hit(r,"field-"+key,()=>{edit=key;if(controllerAction){keyboard=key;focus="kbd-"+(lower?"a":"A");}},true);
            d.DrawRoundedRectangle(Art.B("#303932"),Art.P(hover||edit==key?Art.Honey:"#6C704F",1.5),r,3,3);
            Art.Txt(d,value+(edit==key&&Math.Sin(Time*6)>0?"│":""),x+12,r.Y+8,17,Art.Cream,false,w-22);
        }
        private void Keys(DrawingContext d){
            Art.Board(d,new Rect(174,108,932,491),false,true);Art.Txt(d,edit=="name"?"Your name":"Invite",640,135,28,Art.Cream,true,860,true);
            Art.Txt(d,edit=="name"?nickname:invitation,640,191,20,Art.Honey,false,840,true);
            string[] rows=lower?new[]{"1234567890","qwertyuiop","asdfghjkl:","zxcvbnm.-/"}:new[]{"1234567890","QWERTYUIOP","ASDFGHJKL:","ZXCVBNM.-/"};
            for(int r=0;r<rows.Length;r++){for(int c=0;c<rows[r].Length;c++){
                string ch=rows[r][c].ToString();Button(d,233+c*82,241+r*56,70,45,ch,"kbd-"+ch,()=>Append(ch));}}
            Button(d,233,488,130,48,"Shift","shift",()=>lower=!lower);Button(d,375,488,142,48,"Space","space",()=>Append(" "));
            Button(d,529,488,139,48,"Delete","delete",Erase);Button(d,680,488,135,48,"Paste","paste",Paste);
            Button(d,827,488,205,48,"Done","done",()=>{keyboard="";focus="submit";},true);
        }
    }
}
