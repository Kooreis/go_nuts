using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace GoNuts.Rooms {
    internal sealed class Options {
        internal string directory,profile,advertise,name,invite; internal int port=47821,duration=180,quota=12,parent;
        internal static Options Read(string[] args) {
            Options o=new Options();
            for(int i=0;i<args.Length;i++){
                string option=args[i];
                if(i+1>=args.Length)throw new ArgumentException("Expected a value for "+option);
                string value=args[++i];
                switch(option){
                    case "--session":o.directory=Path.GetFullPath(value);break;
                    case "--profile":o.profile=Path.GetFullPath(value);break;
                    case "--seconds":o.duration=Number(value,5,3600);break;
                    case "--quota":o.quota=Number(value,1,100);break;
                    case "--port":o.port=Number(value,0,65535);break;
                    case "--parent":o.parent=Number(value,1,Int32.MaxValue);break;
                    case "--advertise":o.advertise=value;break;
                    case "--host":o.name=Values.Name(value);break;
                    case "--join":o.name=Values.Name(value);if(++i>=args.Length)throw new ArgumentException("Expected invite after name.");o.invite=args[i];break;
                    default:throw new ArgumentException("Unknown option "+option);
                }
            }
            if(String.IsNullOrEmpty(o.directory))throw new ArgumentException("Expected --session <directory>.");
            return o;
        }
        static int Number(string text,int low,int high){int n;if(!Int32.TryParse(text,out n)||n<low||n>high)throw new ArgumentException("Number outside supported range.");return n;}
    }
    internal sealed class LocalSession:IDisposable {
        readonly Options options;readonly string dir;readonly JavaScriptSerializer json=new JavaScriptSerializer();
        readonly Process parent;
        readonly ProfileProgress progression;
        string profileSync="",awardError="";
        string publishedCacheData;
        long cacheGeneration;
        int cacheRound=-1,cacheCount,cacheOwners;
        RoomServer server;RoomClient client;VoiceDevices devices;string activeInvite="",error="",lastPose="",lastJson;
        RoomView view=new RoomView(); int spectateId,spectateSeq;double lastTick,lastPing;bool quit;
        internal LocalSession(Options o){
            options=o;dir=o.directory;Directory.CreateDirectory(dir);
            progression=new ProfileProgress(o.profile);
            if(o.parent>0)parent=Process.GetProcessById(o.parent);
            view.duration=o.duration;view.remaining=o.duration;view.quota=o.quota;
            if(o.name!=null)Connect(o.name,o.invite);
        }
        void CloseRoom(){
            if(devices!=null){devices.Dispose();devices=null;}
            if(client!=null){client.Dispose();client=null;}
            if(server!=null){server.Dispose();server=null;}
            activeInvite="";lastJson=null;lastPose="";spectateId=0;profileSync="";awardError="";
            cacheRound=-1;
            view=new RoomView{duration=options.duration,remaining=options.duration,quota=options.quota};
        }
        void Connect(string name,string join){
            if(client!=null)throw new InvalidOperationException("Leave the current room first.");
            try{
                if(join==null){
                    server=new RoomServer(options.port,options.advertise,options.duration,options.quota);
                    activeInvite=server.Invite;client=new RoomClient(server.LocalInvite,name,server.ownerKey);
                }else {client=new RoomClient(join,name,null);activeInvite=join;}
                RoomClient current=client;devices=new VoiceDevices(current.Voice);client.OnVoice=devices.Hear;
                SyncSkills();
                lastPose="";error="";
            }catch{CloseRoom();throw;}
        }
        void SyncSkills(){
            if(client==null)return;
            var p=progression.State;
            string command="skills\t"+p.value+"\t"+String.Join("\t",p.ranks);
            if(command==profileSync)return;
            client.Command(command);profileSync=command;
        }
        internal void Run(){
            while(!quit && (parent==null||!parent.HasExited)){
                double now=Clock.Now;
                if(client!=null&&client.Error!=null){error=client.Error;CloseRoom();}
                ReadPose();
                Drain("ui-");Drain("game-");
                if(now-lastPing>=2){lastPing=now;if(client!=null)client.Ping();}
                if(now-lastTick>=0.09){lastTick=now;Publish();}
                Thread.Sleep(22);
            }
        }
        void ReadPose(){
            if(client==null||!(view.phase=="loading"||view.phase=="playing"))return;
            try{
                string s=ReadPawn(Path.Combine(dir,"pawn.tsv"));
                if(s==null)return;
                if(s.Length>0&&s.Length<400&&s!=lastPose){client.Command("pose\t"+s);lastPose=s;}
            }catch(IOException){}
        }
        internal static string ReadPawn(string path) {
            try {
                // Lua replaces this file while the engine is running. Windows can report
                // a file pending deletion as ACCESS_DENIED until its last handle closes.
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(file))
                    return reader.ReadToEnd().TrimEnd('\r','\n');
            }catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
        }
        void Drain(string prefix){
            string[] files=Directory.GetFiles(dir,prefix+"*.cmd");
            if(files.Length==0)return;
            foreach(string file in files.OrderBy(File.GetCreationTimeUtc).ThenBy(f=>f,StringComparer.Ordinal).Take(256)){
                string line;
                try{
                    FileInfo fi=new FileInfo(file);
                    if(fi.Length>1000){File.Delete(file);continue;}
                    line=File.ReadAllText(file).TrimEnd('\r','\n');
                    File.Delete(file);
                }catch(IOException){continue;}
                if(line.Contains("\n")||line.Contains("\r"))continue;
                string[] a=line.Split('\t');
                try {
                    if(prefix=="ui-"){
                        switch(a[0]){
                            case "host":if(a.Length==2)Connect(a[1],null);continue;
                            case "join":if(a.Length==3)Connect(a[1],a[2]);continue;
                            case "leave":CloseRoom();error="";continue;
                            case "quit":quit=true;return;
                            case "mute":if(devices!=null&&a.Length==2)devices.SetMute(a[1]!="0");continue;
                            case "ptt":if(devices!=null&&a.Length==2)devices.SetPtt(a[1]=="1");continue;
                            case "clearerror":error="";continue;
                            case "rank":
                                int node,delta;
                                if((view.phase=="title"||view.phase=="lobby")&&a.Length==3&&Int32.TryParse(a[1],out node)&&Int32.TryParse(a[2],out delta)){
                                    Member myself=view.players.FirstOrDefault(m=>m.id==view.localId);
                                    if(myself==null||!myself.ready){progression.Rank(node,delta);SyncSkills();}
                                }
                                continue;
                        }
                    }
                    if(a[0]=="spectate"&&a.Length==2){int move;if(Int32.TryParse(a[1],out move))ChooseObserver(Math.Sign(move));continue;}
                    if(client!=null)client.Command(line);
                }catch(Exception ex){error=ex.Message;}
            }
        }
        void ChooseObserver(int step){
            Member own=view.players.FirstOrDefault(m=>m.id==view.localId);
            int[] alive=view.players.Where(m=>m.id!=view.localId&&m.status=="alive").Select(m=>m.id).ToArray();
            int id=0;
            if(own!=null&&(own.status=="frozen"||own.status=="returned"||own.status=="downed")&&alive.Length>0){
                int pos=Array.IndexOf(alive,spectateId);
                if(pos<0)pos=0;else pos=(pos+step+alive.Length)%alive.Length;
                id=alive[pos];
            }
            if(id!=spectateId){spectateId=id;spectateSeq++;}
        }
        static string Num(double n){return n.ToString("0.###",Values.Culture);}
        static readonly Encoding Utf8=new UTF8Encoding(false);
        static bool Atomic(string path,string data){
            string tmp=path+".writing";
            try{
                File.WriteAllText(tmp,data,Utf8);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                return true;
            }catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        void PublishCaches(){
            int owners=0;
            foreach(Cache c in view.caches)owners+=c.owner;
            if(cacheRound==view.round&&cacheCount==view.caches.Length&&cacheOwners==owners)return;
            var contents=new StringBuilder();
            foreach(Cache c in view.caches){
                contents.AppendLine(String.Join("\t",new object[]{"cache",c.id,Num(c.x),Num(c.y),Num(c.z),c.value}));
                if(c.owner!=0)contents.AppendLine(String.Join("\t",new object[]{"nut",c.id,c.owner}));
            }
            string next=contents.ToString();
            if(next!=publishedCacheData){
                long generation=cacheGeneration+1;
                if(!Atomic(Path.Combine(dir,"caches.tsv"),generation+"\n"+next))return;
                cacheGeneration=generation;publishedCacheData=next;
            }
            cacheRound=view.round;cacheCount=view.caches.Length;cacheOwners=owners;
        }
        void Publish(){
            string remote=client==null?null:client.LastView;
            if(remote!=null&&remote!=lastJson){view=json.Deserialize<RoomView>(remote);lastJson=remote;}
            view.localId=client==null?0:client.Id;view.connected=client!=null;view.invite=activeInvite;view.error=error;
            if((view.phase=="playing"||view.phase=="post")&&awardError!=view.matchId){
                Member local=view.players.FirstOrDefault(m=>m.id==view.localId);
                if(local!=null&&local.status=="returned"){
                    try{progression.Award(view.matchId,local.banked);}
                    catch(IOException ex){awardError=view.matchId;view.error=error="Progress could not be saved. "+ex.Message;}
                    catch(UnauthorizedAccessException ex){awardError=view.matchId;view.error=error="Progress could not be saved. "+ex.Message;}
                }
            }
            if(view.phase=="lobby")SyncSkills();
            view.progress=progression.State;
            if(devices!=null) {
                int game=0;
                if(view.phase=="playing") {
                    try { Int32.TryParse(File.ReadAllText(Path.Combine(dir,"game.pid")),out game); }
                    catch(IOException) {}
                }
                devices.GamePid=game;
            }
            view.micMuted=devices==null||devices.Muted;view.voice=devices==null?"Microphone muted":devices.Status;view.pushToTalk=devices!=null&&devices.Ptt;
            ChooseObserver(0);view.spectateId=spectateId;
            PublishCaches();
            StringBuilder s=new StringBuilder();
            s.AppendLine(String.Join("\t",new object[]{"room",view.phase,view.map,view.remaining,view.quota,view.localId,view.hostId,view.winnerId,view.teamBanked,view.round,cacheGeneration}));
            foreach(Member p in view.players)s.AppendLine(String.Join("\t",new object[]{"p",p.id,p.name,p.status,Num(p.x),Num(p.y),Num(p.z),Num(p.yaw),p.nuts,Num(p.stamina),p.action,p.ready?"1":"0",p.vote,
                p.mouth,p.mouthGold?"1":"0",p.stash,String.Join(",",p.skills)}));
            Atomic(Path.Combine(dir,"world.tsv"),s.ToString());
            Atomic(Path.Combine(dir,"spectate.tsv"),spectateSeq+"\t"+spectateId+"\n");
            Atomic(Path.Combine(dir,"companion.json"),json.Serialize(view));
        }
        public void Dispose(){CloseRoom();if(parent!=null)parent.Dispose();}
    }
    internal static class ForestRoom {
        [STAThread]internal static int Main(string[] args){
            Options options=null;
            try{
                options=Options.Read(args);
                using(var session=new LocalSession(options))session.Run();
                return 0;
            }catch(Exception ex){
                if(options!=null){
                    try{File.WriteAllText(Path.Combine(options.directory,"room-error.txt"),ex.Message);}catch(IOException){}
                }
                Console.Error.WriteLine(ex.Message);return 1;
            }
        }
    }
}
