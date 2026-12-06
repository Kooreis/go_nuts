using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using GoNuts.Progression;

namespace GoNuts.Rooms {
    public sealed class Member {
        public int id, vote=-1, nuts, banked, mouth, mouthValue, stash, lifetimeValue;
        public int[] skills=Skills.Empty();
        public bool mouthGold, atEntrance;
        public string name, status="alive", action="idle";
        public double x,y,z,yaw,stamina=100;
        public bool ready, speaking, loaded;
    }
    public sealed class Cache {
        public string id;
        public double x,y,z;
        public int owner,value=1;
    }
    public sealed class RoomView {
        public string phase="title", invite="", error="", voice="Listening";
        public int map=-1,remaining,duration,quota,localId,hostId,winnerId,teamBanked,round,spectateId;
        public double phaseAge;
        public bool winter,won,connected,micMuted=true,pushToTalk;
        public string matchId="";
        public SquirrelProgress progress=new SquirrelProgress();
        public Member[] players=new Member[0];
        public Cache[] caches=new Cache[0];
    }
    internal class Entry {
        internal bool set,hasPose,requestedLoad;
        internal double x,y,z,voiceAt=-99,voiceWindow;
        internal int voiceFrames;
        internal long sequence=-1;
    }
    internal static class Values {
        internal static readonly CultureInfo Culture=CultureInfo.InvariantCulture;
        internal static readonly Regex Key=new Regex("^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant);
        internal static string Name(string s) {
            s=(s??"").Trim();
            if(s.Length<1 || s.Length>24 || s.Any(char.IsControl) || s.Any(char.IsSurrogate)) throw new ArgumentException("Choose a name of 1–24 characters.");
            return s;
        }
        internal static double Coordinate(string s) {
            double d;
            if(!Double.TryParse(s, NumberStyles.Float, Culture, out d) || Double.IsNaN(d) || Math.Abs(d)>100000000) throw new ArgumentException("Invalid world coordinate.");
            return d;
        }
        internal static bool Map(string s,out int m) {return Int32.TryParse(s,out m) && m>=0 && m<4;}
        internal static double Distance2(double ax,double ay,double az,double bx,double by,double bz) {
            double x=ax-bx,y=ay-by,z=az-bz; return x*x+y*y+z*z;
        }
    }
    internal sealed class Authority {
        readonly SortedDictionary<int,Member> members=new SortedDictionary<int,Member>();
        readonly Dictionary<int,Entry> tracking=new Dictionary<int,Entry>();
        readonly Dictionary<string,Cache> caches=new Dictionary<string,Cache>(StringComparer.Ordinal);
        readonly int seconds,quota;
        internal readonly object Gate=new object();
        int host,selected=-1,winner,round;
        double phaseStart,deadline;
        string phase="lobby";
        string matchId="";
        internal Authority(int duration,int target) {seconds=duration;quota=target;}
        static readonly HashSet<string> actions=new HashSet<string>{"idle","walk","run","jump","climb","swim","down","fall","glide","revive","frozen","sink"};
        void Phase(string s,double now){phase=s;phaseStart=now;}
        internal int Join(string name,bool owner,double now) {
            lock(Gate){
                if(phase!="lobby") throw new InvalidOperationException("This round has already begun.");
                if(members.Count>=8) throw new InvalidOperationException("This branch is full.");
                if(!owner && host==0) throw new InvalidOperationException("The host is still opening the room.");
                if(owner && host!=0) throw new InvalidOperationException("There is already a host.");
                int id=Enumerable.Range(1,8).First(n=>!members.ContainsKey(n));
                members.Add(id,new Member{id=id,name=Values.Name(name)});
                tracking.Add(id,new Entry());
                if(owner)host=id;
                return id;
            }
        }
        internal void Leave(int id,double now) {
            lock(Gate) {
                if(!members.ContainsKey(id))return;
                Member p=members[id];
                if(phase=="lobby"||phase=="choose"||phase=="vote"||phase=="lottery"){
                    members.Remove(id);tracking.Remove(id);
                    if(phase=="choose"||phase=="vote"||phase=="lottery"){
                        foreach(Member other in members.Values){other.ready=false;other.vote=-1;}
                        selected=-1;winner=0;Phase("lobby",now);
                    }
                } else if(p.status!="returned")p.status="gone";
                if(id==host)host=members.Keys.Where(i=>i!=id && members[i].status!="gone").DefaultIfEmpty(0).First();
                Tick(now);
            }
        }
        internal void Do(int id,string[] a,double now) {
            lock(Gate) {
                Member p;
                if(a.Length==0 || !members.TryGetValue(id,out p) || p.status=="gone")return;
                Entry e=tracking[id]; int map;
                switch(a[0]) {
                    case "skills":
                        if(phase=="lobby"&&!p.ready&&a.Length==Skills.Tree.Length+2){
                            int value, rank;
                            if(!Int32.TryParse(a[1],out value))break;
                            var ranks=Skills.Empty();
                            for(int i=0;i<ranks.Length;i++)ranks[i]=Int32.TryParse(a[i+2],out rank)?rank:-1;
                            if(Skills.Valid(value,ranks)){p.lifetimeValue=value;p.skills=ranks;}
                        }
                        break;
                    case "ready":
                        if(phase=="lobby"&&a.Length==2){
                            p.ready=a[1]=="1";
                            if(members.Count>0&&members.Values.All(m=>m.ready))Phase("choose",now);
                        }
                        break;
                    case "open":
                        if(id==host && phase=="choose" && a.Length==2 && Values.Map(a[1],out map)){
                            selected=map; Phase("vote",now);
                        }
                        break;
                    case "vote":
                        if(phase=="vote" && a.Length==2 && Values.Map(a[1],out map))p.vote=map;
                        break;
                    case "loaded":
                        if(phase=="loading"){e.requestedLoad=true;if(e.set)p.loaded=true;}
                        break;
                    case "entry":
                        if((phase=="loading"||phase=="playing")&&!e.set&&a.Length==4){
                            e.x=Values.Coordinate(a[1]);e.y=Values.Coordinate(a[2]);e.z=Values.Coordinate(a[3]);e.set=true;if(e.requestedLoad)p.loaded=true;
                        }break;
                    case "pose":
                        long seq;
                        if((phase=="loading"||phase=="playing")&&a.Length==9&&Int64.TryParse(a[1],out seq)&&seq>e.sequence){
                            double x=Values.Coordinate(a[2]),y=Values.Coordinate(a[3]),z=Values.Coordinate(a[4]);
                            double yaw=Values.Coordinate(a[5]),stamina=Values.Coordinate(a[7]);
                            if(p.status=="alive"||p.status=="downed"){
                                p.x=x;p.y=y;p.z=z;p.yaw=yaw%360;p.stamina=Math.Max(0,Math.Min(100,stamina));p.action=actions.Contains(a[8])?a[8]:"idle";
                                e.sequence=seq;e.hasPose=true;
                            }
                        }break;
                    case "seed":
                        if(id==host&&(phase=="loading"||phase=="playing")&&a.Length==5&&Values.Key.IsMatch(a[1])&&caches.Count<1024&&!caches.ContainsKey(a[1])){
                            bool gold=a[1].StartsWith("gold_",StringComparison.Ordinal);
                            if(!gold||caches.Values.Count(c=>c.value==10)<8)
                                caches[a[1]]=new Cache{id=a[1],x=Values.Coordinate(a[2]),y=Values.Coordinate(a[3]),z=Values.Coordinate(a[4]),value=gold?10:1};
                        }break;
                    case "pickup": case "forage":
                        Cache cache;
                        if(phase=="playing" && now<deadline && p.status=="alive" && e.hasPose && a.Length==2 && caches.TryGetValue(a[1],out cache)&&
                            p.mouth<Skills.Capacity(p.skills)&&cache.owner==0 &&
                            Values.Distance2(p.x,p.y,p.z,cache.x,cache.y,cache.z)<=180*180){
                            cache.owner=id;p.nuts+=cache.value;p.mouth++;p.mouthValue+=cache.value;
                            p.mouthGold=p.mouthGold||cache.value==10;
                        }break;
                    case "down":
                        if(phase=="playing"&&p.status=="alive"){p.status="downed";p.action="sink";}
                        break;
                    case "revive":
                        int target; Member other;
                        if(phase=="playing" && p.status=="alive" && e.hasPose && a.Length==2 && Int32.TryParse(a[1],out target) &&
                            members.TryGetValue(target,out other)&&other.status=="downed"&&other.action=="down"&&tracking[target].hasPose&&
                            Values.Distance2(p.x,p.y,p.z,other.x,other.y,other.z)<=185*185){
                            other.status="alive";other.stamina=45;other.action="idle";
                        }break;
                    case "stash":case "return":
                        if(phase=="playing"&&p.status=="alive"&&AtEntrance(p,e)){
                            p.stash+=p.mouthValue;p.mouth=0;p.mouthValue=0;p.mouthGold=false;
                            if(a[0]=="return"){p.status="returned";p.banked=p.stash;p.action="idle";}
                        }break;
                    case "freeze":
                        if(phase=="playing" && now>=deadline && (p.status=="alive"||p.status=="downed"))p.status="frozen";
                        break;
                    case "again":
                        if(id==host&&phase=="post"){
                            foreach(int removed in members.Keys.Where(i=>members[i].status=="gone").ToArray()){members.Remove(removed);tracking.Remove(removed);}
                            foreach(Member m in members.Values){
                                m.ready=false;m.vote=-1;m.status="alive";m.loaded=false;
                                m.nuts=m.banked=m.mouth=m.mouthValue=m.stash=0;m.mouthGold=false;m.action="idle";
                                tracking[m.id]=new Entry();
                            }
                            caches.Clear();winner=0;selected=-1;Phase("lobby",now);
                        }break;
                }
                Tick(now);
            }
        }
        static bool AtEntrance(Member p,Entry e){
            return e.set&&e.hasPose&&Values.Distance2(p.x,p.y,p.z,e.x,e.y,e.z)<=240*240;
        }
        internal void Tick(double now) {
            lock(Gate) {
                if(phase=="vote"&&(members.Values.All(p=>p.vote>=0)||now-phaseStart>=25)){
                    Member[] votes=members.Values.Where(p=>p.vote>=0).ToArray();
                    if(votes.Length>0){
                        using(var rng=RandomNumberGenerator.Create()){
                            byte[] b=new byte[1];int limit=256-256%votes.Length;
                            do{rng.GetBytes(b);}while(b[0]>=limit);
                            Member pick=votes[b[0]%votes.Length];winner=pick.id;selected=pick.vote;
                        }
                    }else winner=0;
                    Phase("lottery",now);
                } else if(phase=="lottery"&&now-phaseStart>=4.5){
                    round++;matchId=Guid.NewGuid().ToString("N");Phase("loading",now);
                } else if(phase=="loading"){
                    if(now-phaseStart>=150)foreach(Member p in members.Values.Where(m=>!m.loaded&&m.status=="alive"))p.status="frozen";
                    if(members.Count>0&&members.Values.All(p=>p.loaded||p.status!="alive")){
                        deadline=now+seconds;Phase("playing",now);
                    }
                }
                if(phase=="playing"){
                    foreach(Member p in members.Values)
                        if(now>=deadline+12+p.skills[4]*2&&(p.status=="alive"||p.status=="downed"))p.status="frozen";
                    if(!members.Values.Any(p=>p.status=="alive")) {
                        foreach(Member p in members.Values.Where(m=>m.status=="downed"))p.status="frozen";
                        Phase("post",now);
                    }
                }
            }
        }
        internal string Snapshot(double now) {
            lock(Gate){
                Tick(now);
                int bank=members.Values.Sum(p=>p.banked);
                foreach(Member p in members.Values){
                    p.speaking=now-tracking[p.id].voiceAt<0.35;p.atEntrance=AtEntrance(p,tracking[p.id]);
                }
                var view=new RoomView{phase=phase,map=selected,remaining=phase=="playing"?(int)Math.Max(0,Math.Ceiling(deadline-now)):
                        (phase=="post"?0:seconds),duration=seconds,quota=quota,hostId=host,winnerId=winner,
                    teamBanked=bank,won=phase=="post"&&bank>=quota,round=round,phaseAge=Math.Max(0,now-phaseStart),
                    winter=(phase=="playing"&&now>=deadline),players=members.Values.ToArray(),caches=caches.Values.ToArray(),matchId=matchId};
                return new JavaScriptSerializer().Serialize(view);
            }
        }
        internal bool AcceptVoice(int id,double now) {
            lock(Gate){
                Entry e;
                if(!tracking.TryGetValue(id,out e)||members[id].status=="gone")return false;
                if(now-e.voiceWindow>=1){e.voiceWindow=now;e.voiceFrames=0;}
                if(++e.voiceFrames>56)return false;
                e.voiceAt=now;return true;
            }
        }
        internal double Gain(int from,int to) {
            lock(Gate) {
                Member a,b;
                if(!members.TryGetValue(from,out a)||!members.TryGetValue(to,out b)||from==to)return 0;
                if(phase!="playing")return 1;
                if(!tracking[from].hasPose||!tracking[to].hasPose||a.status=="gone"||b.status=="gone")return 0;
                bool observerA=a.status=="frozen"||a.status=="returned",observerB=b.status=="frozen"||b.status=="returned";
                if(observerA!=observerB)return 0;
                double meters=Math.Sqrt(Values.Distance2(a.x,a.y,a.z,b.x,b.y,b.z))/100;
                return Math.Max(0,Math.Min(1,(24-meters)/21));
            }
        }
    }
}
