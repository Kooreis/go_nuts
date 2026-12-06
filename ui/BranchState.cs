using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using GoNuts.Progression;

namespace GoNuts.Branch {
    public sealed class Squirrel {
        public string id {get;set;}
        public string name {get;set;}
        public bool ready {get;set;}
        public string status {get;set;}
        public int vote {get;set;}
        public int nuts {get;set;}
        public int banked {get;set;}
        public int lifetimeValue {get;set;}
        public int[] skills {get;set;}
        public double stamina {get;set;}
        public bool speaking {get;set;}
        public Squirrel() { vote=-1; stamina=100; status="alive"; skills=Skills.Empty(); }
    }
    public sealed class ProgressView {
        public int value {get;set;}
        public int[] ranks {get;set;}
        public ProgressView(){ranks=Skills.Empty();}
    }
    public sealed class Room {
        public string phase {get;set;}
        public double phaseAge {get;set;}
        public string localId {get;set;}
        public string hostId {get;set;}
        public string winnerId {get;set;}
        public string spectateId {get;set;}
        public string invite {get;set;}
        public string error {get;set;}
        public string voice {get;set;}
        public bool micMuted {get;set;}
        public bool pushToTalk {get;set;}
        public bool connected {get;set;}
        public int map {get;set;}
        public int remaining {get;set;}
        public int duration {get;set;}
        public int quota {get;set;}
        public int round {get;set;}
        public int teamBanked {get;set;}
        public List<Squirrel> players {get;set;}
        public ProgressView progress {get;set;}
        public Room() { phase="title"; localId=""; hostId=""; map=-1; micMuted=true; players=new List<Squirrel>(); progress=new ProgressView(); }
        public Squirrel Local() { return players.Find(p=>p.id==localId); }
        public bool Host() {return localId!="" && localId==hostId;}
    }
    public sealed class PlatformInfo {
        public string platform {get;set;}
        public string displayName {get;set;}
        public string status {get;set;}
        public bool signedIn {get;set;}
    }
    internal sealed class Session {
        internal readonly string Dir;
        internal Room Room=new Room();
        internal PlatformInfo Platform=new PlatformInfo();
        internal bool HasGame;
        internal int GamePid;
        internal string Trouble="";
        internal double LastRead;
        internal double LastChange;
        private DateTime roomWrite, platformWrite;
        private JavaScriptSerializer json=new JavaScriptSerializer();
        internal Session(string dir) { Dir=Path.GetFullPath(dir); Directory.CreateDirectory(Dir); }
        private T Read<T>(string name,ref DateTime stamp) where T:class {
            string path=Path.Combine(Dir,name);
            if(!File.Exists(path)) return null;
            DateTime next=File.GetLastWriteTimeUtc(path);
            if(next==stamp) return null;
            T value;
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(f,Encoding.UTF8)) value=json.Deserialize<T>(reader.ReadToEnd());
            stamp=next;
            return value;
        }
        internal void Poll(double now) {
            if(now-LastRead<.09) return;
            LastRead=now;
            try {
                Room next=Read<Room>("companion.json",ref roomWrite);
                if(next!=null) {
                    if(next.players==null) next.players=new List<Squirrel>();
                    next.players.RemoveAll(p=>p==null);
                    if(next.players.Count>8) next.players.RemoveRange(8,next.players.Count-8);
                    foreach(var p in next.players) { p.name=Clean(p.name,32); p.id=p.id??""; }
                    if(next.phase!=Room.phase || next.round!=Room.round) LastChange=now;
                    Room=next;
                }
                var platform=Read<PlatformInfo>("platform-state.json",ref platformWrite);
                if(platform!=null) Platform=platform;
                string pfile=Path.Combine(Dir,"game.pid");
                int id;
                HasGame=File.Exists(pfile) && int.TryParse(File.ReadAllText(pfile).Trim(),out id) && (GamePid=id)>0;
                Trouble="";
            } catch(IOException) {} catch(UnauthorizedAccessException ex) { Trouble=ex.Message; }
              catch(InvalidOperationException) { Trouble="Waiting for the room update"; }
              catch(ArgumentException) { Trouble="Waiting for the room update"; }
        }
        internal static string Clean(string s,int limit) {
            if(String.IsNullOrEmpty(s)) return "";
            StringBuilder b=new StringBuilder();
            foreach(char c in s) { if(!char.IsControl(c)) b.Append(c); if(b.Length>=limit) break; }
            return b.ToString();
        }
        internal void Send(string op,params string[] args) {
            var parts=new List<string>{op};
            foreach(string v in args) parts.Add(Clean(v,512));
            string b=Path.Combine(Dir,"ui-"+Guid.NewGuid().ToString("N"));
            File.WriteAllText(b+".tmp",String.Join("\t",parts.ToArray()),new UTF8Encoding(false));
            File.Move(b+".tmp",b+".cmd");
        }
        internal void Signal(string name) {
            string dest=Path.Combine(Dir,name+".req"), temp=dest+"."+Guid.NewGuid().ToString("N");
            File.WriteAllText(temp,Guid.NewGuid().ToString("N"),new UTF8Encoding(false));
            if(File.Exists(dest)) File.Replace(temp,dest,null); else File.Move(temp,dest);
        }
    }
}
