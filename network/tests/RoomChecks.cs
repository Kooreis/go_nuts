using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using GoNuts.Progression;

namespace GoNuts.Rooms {
    internal static class RoomChecks {
        static readonly JavaScriptSerializer json=new JavaScriptSerializer();
        static int checks;
        static void Check(bool value,string label){if(!value)throw new Exception(label);checks++;Console.WriteLine("PASS "+label);}
        static void Until(Func<bool> check,string timeout,int limit=6000){
            double end=Clock.Now+limit/1000.0;
            while(Clock.Now<end){if(check())return;Thread.Sleep(20);}
            throw new Exception(timeout);
        }
        static RoomView Snapshot(RoomClient c){string s=c.LastView;return s==null?new RoomView():json.Deserialize<RoomView>(s);}
        static void Phase(RoomClient c,string want,int max=6000){Until(delegate{return Snapshot(c).phase==want;},"Expected "+want,max);}
        static byte[] Tone(int amp){
            var frame=new byte[AudioCodec.Bytes];
            for(int i=0;i<AudioCodec.Samples;i++)AudioCodec.Put(frame,i*2,(int)(amp*Math.Cos(i*2*Math.PI*400/AudioCodec.Rate)));
            return frame;
        }
        static void Invalid(Action action,string label){
            try{action();}catch{Check(true,label);return;}throw new Exception(label+" accepted");
        }
        static void Position(RoomClient c,int x,int seq){
            c.Command("pose\t"+seq+"\t"+x+"\t0\t30\t24\t999\t87\twalk");
        }
        static void DirectAuthority(){
            var a=new Authority(8,1);
            int x=a.Join("Host",true,0),y=a.Join("Fern",false,0);
            Action<int,string,double> cmd=(id,data,now)=>a.Do(id,data.Split('\t'),now);
            Func<double,RoomView> s=now=>json.Deserialize<RoomView>(a.Snapshot(now));
            cmd(x,"ready\t1",0);cmd(y,"ready\t1",0);cmd(x,"open\t3",0);
            a.Tick(25.1);Check(s(25.1).map==3&&s(25.1).winnerId==0,"host default map used only when vote deadline has no ballots");
            a.Tick(30);cmd(x,"entry\t0\t0\t0",30);cmd(y,"entry\t0\t0\t0",30);
            cmd(x,"loaded",30);cmd(y,"loaded",30);Check(s(30).phase=="playing","load barrier completed");
            cmd(x,"pose\t1\t100\t0\t0\t0\t99\t90\twalk",31);
            cmd(y,"pose\t1\t130\t0\t0\t0\t99\t90\twalk",31);
            cmd(x,"seed\tacorn\t100\t0\t0",31);cmd(x,"pickup\tacorn",31);
            Check(s(31).players[0].nuts==1,"holdings derive from a unique registered pickup");
            cmd(x,"down",32);cmd(y,"down",32);
            Check(s(32).phase=="post"&&s(32).teamBanked==0&&!s(32).won,"all downed causes immediate loss and zero recovered nuts");
            cmd(x,"again",33);cmd(x,"ready\t1",33);cmd(y,"ready\t1",33);cmd(x,"open\t1",33);cmd(x,"vote\t0",33);
            a.Tick(60);Check(s(60).map==0&&s(60).winnerId==x,"lottery chooses only a squirrel that voted");
            a.Tick(65);cmd(x,"entry\t0\t0\t0",65);cmd(y,"entry\t0\t0\t0",65);cmd(x,"loaded",65);cmd(y,"loaded",65);
            cmd(x,"freeze",66);Check(s(66).players[0].status=="alive","freeze rejected before winter");
            cmd(x,"freeze",73.1);Check(s(73.1).players[0].status=="frozen"&&s(73.1).players[1].status=="alive","winter supports frozen spectators and surviving peers");
            a.Tick(85.1);Check(s(85.1).phase=="post"&&s(85.1).teamBanked==0,"exposure deadline resolves final survivor and clears unreturned score");
        }
        static void ForagingSkills(){
            var a=new Authority(15,12);
            int x=a.Join("Hazel",true,0);
            Action<string,double> send=(command,now)=>a.Do(x,command.Split('\t'),now);
            Func<double,RoomView> read=now=>json.Deserialize<RoomView>(a.Snapshot(now));
            send("skills\t0\t5\t0\t0\t0\t0",0);
            Check(Skills.Capacity(read(0).players[0].skills)==1,"server rejected unearned cheek ranks");
            send("skills\t100\t5\t0\t0\t0\t0",0);
            Check(Skills.Capacity(read(0).players[0].skills)==5,"rank five allows five mouth slots");
            send("ready\t1",0);send("open\t1",0);send("vote\t1",0);a.Tick(5);
            send("entry\t0\t0\t0",5);send("loaded",5);send("pose\t1\t0\t0\t0\t0\t0\t100\tidle",5);
            send("seed\tgold_rare\t0\t0\t0",6);send("pickup\tgold_rare",6);
            for(int i=0;i<5;i++) {send("seed\tnut"+i+"\t0\t0\t0",6);send("pickup\tnut"+i,6);}
            var p=read(6).players[0];
            Check(p.mouth==5&&p.mouthValue==14&&p.mouthGold,"gold uses one slot and a full mouth blocks another pickup");
            send("stash",7);p=read(7).players[0];
            Check(p.mouth==0&&p.stash==14&&p.banked==0&&!p.mouthGold,"stashing empties cheeks and keeps the squirrel in the match");
            send("pickup\tnut4",8);send("return",9);
            Check(read(9).teamBanked==15&&read(9).won,"extraction banks stashed and carried nut value together");
            var profile=new ProfileProgress(null);
            var match=Guid.NewGuid().ToString("N");
            Check(profile.Award(match,20)&&!profile.Award(match,20)&&Skills.Points(profile.State.value)==4,"each extraction awards points once");
            profile.Rank(3,1);
            Check(profile.State.ranks[3]==0,"child perks require their parent");
            profile.Award(Guid.NewGuid().ToString("N"),9999);
            for(int node=0;node<Skills.Tree.Length;node++)for(int i=0;i<5;i++)profile.Rank(node,1);
            Check(Skills.Points(profile.State.value)==100&&Skills.Spent(profile.State.ranks)==100,"exactly 100 lifetime and assignable points");
            for(int i=0;i<5;i++)profile.Rank(1,-1);
            Check(profile.State.ranks[1]==1,"a refund preserves prerequisites for trained skills");
        }
        static void AudioMath(){
            var mixer=new Mixer();mixer.Add(1,Tone(20000));mixer.Add(2,Tone(20000));
            Check(AudioCodec.Sample(mixer.Mix(),0)==32767,"simultaneous speakers saturate instead of wrapping");
            Check(AudioCodec.Sample(mixer.Mix(),0)==0,"microphone underrun produces silence");
            Check(!AudioCodec.Audible(new byte[AudioCodec.Bytes])&&AudioCodec.Audible(Tone(1000)),"silence gate and audible-frame detection");
        }
        static void Network(){
            using(var server=new RoomServer(0,"127.0.0.1",12,1)){
                List<RoomClient> clients=new List<RoomClient>();
                try{
                    Invalid(delegate{using(var bad=new RoomClient(server.Invite.Substring(0,server.Invite.Length-64)+new string('0',64),"Guest",null)){}}, "invalid invite secret rejected");
                    string[] wrong=server.Invite.Split('/');wrong[3]=new string('0',64);
                    Invalid(delegate{using(var bad=new RoomClient(String.Join("/",wrong),"Guest",null)){}}, "incorrect certificate pin rejected");
                    clients.Add(new RoomClient(server.LocalInvite,"Hazel",server.ownerKey));
                    for(int i=1;i<8;i++)clients.Add(new RoomClient(server.Invite,"Squirrel "+(i+1),null));
                    RoomClient host=clients[0];Until(()=>Snapshot(host).players.Length==8,"roster did not fill");
                    Check(clients.Select(c=>c.Id).Distinct().Count()==8,"eight TLS clients joined one branch with distinct slots");
                    Invalid(delegate{using(var extra=new RoomClient(server.Invite,"Ninth",null)){}}, "ninth squirrel rejected");
                    foreach(var c in clients)c.Command("ready\t1");Phase(host,"choose");
                    clients[2].Command("open\t3");Thread.Sleep(160);Check(Snapshot(host).phase=="choose","only host opens map board");
                    host.Command("open\t2");Phase(host,"vote");
                    for(int i=0;i<clients.Count;i++)clients[i].Command("vote\t"+(i%4));
                    Phase(host,"lottery");var chosen=Snapshot(host);
                    Check(chosen.winnerId>0&&chosen.players.Single(p=>p.id==chosen.winnerId).vote==chosen.map,"lottery winner's ballot supplies chosen map");
                    Phase(host,"loading",7500);
                    for(int i=0;i<clients.Count;i++){
                        clients[i].Command("entry\t0\t0\t30");
                        Position(clients[i],i==1?100:(i==2?1350:3100),1);
                        if(i!=7)clients[i].Command("loaded");
                    }
                    Thread.Sleep(200);Check(Snapshot(host).phase=="loading","clock waits for last squirrel to load");
                    clients[7].Command("loaded");Phase(host,"playing");
                    for(int i=0;i<8;i++)Phase(clients[i],"playing");
                    Position(host,0,2);host.Command("seed\tbranch1\t0\t0\t30");
                    clients[4].Command("seed\tfake\t3100\t0\t30");clients[4].Command("pickup\tfake");clients[4].Command("pickup\tbranch1");
                    Thread.Sleep(200);
                    Check(Snapshot(host).caches.Length==1&&Snapshot(host).players.All(p=>p.nuts==0),"guest seed, fake holdings and out-of-range harvest rejected");
                    host.Command("pickup\tbranch1");clients[1].Command("pickup\tbranch1");
                    Until(()=>Snapshot(host).players.Sum(p=>p.nuts)==1,"duplicate claim not resolved");
                    Check(Snapshot(host).caches[0].owner>0&&Snapshot(host).players.Sum(p=>p.nuts)==1,"one shared nut credits precisely one collector");
                    int[] amplitudes=new int[8];
                    for(int i=0;i<8;i++){int slot=i;clients[i].OnVoice=delegate(int id,byte[] frame){if(id==host.Id)Interlocked.Exchange(ref amplitudes[slot],AudioCodec.Sample(frame,0));};}
                    host.Voice(Tone(10000));Until(()=>amplitudes[1]>0&&amplitudes[2]>0,"voice frames did not reach local peers");
                    Thread.Sleep(150);
                    Check(amplitudes[1]==10000&&amplitudes[2]==5000&&amplitudes[3]==0&&amplitudes[0]==0,"actual TLS voice packets arrive at full/half/zero gain with no self-echo");
                    clients[1].Command("down");Until(()=>Snapshot(host).players[1].status=="downed","downed missing");
                    host.Command("revive\t"+clients[1].Id);Thread.Sleep(150);
                    Check(Snapshot(host).players[1].status=="downed","submerged squirrel must reach shore before revival");
                    clients[1].Command("pose\t2\t100\t0\t30\t0\t0\t0\tdown");
                    clients[4].Command("revive\t"+clients[1].Id);Thread.Sleep(150);
                    Check(Snapshot(host).players[1].status=="downed","distant resuscitation rejected");
                    host.Command("revive\t"+clients[1].Id);Until(()=>Snapshot(host).players[1].status=="alive","near revive failed");
                    Check(Snapshot(host).players[1].status=="alive","nearby squirrel resuscitated");
                    for(int i=0;i<8;i++){Position(clients[i],0,3);clients[i].Command("return");}
                    Phase(host,"post");
                    Check(Snapshot(host).teamBanked==1&&Snapshot(host).won,"eight returned squirrels tally their actual banked nuts");
                    host.Command("again");Phase(host,"lobby");Check(Snapshot(host).players.All(p=>!p.ready&&p.nuts==0),"replay resets roster readiness and holdings");
                    clients[7].Dispose();Until(()=>Snapshot(host).players.Length==7,"departed guest retained");
                    using(var reconnect=new RoomClient(server.Invite,"Returning squirrel",null)){Until(()=>Snapshot(host).players.Length==8,"rejoin missing");Check(true,"departed lobby slot admits a new connection");}
                }finally{foreach(var c in clients)c.Dispose();}
            }
        }
        static void DeviceCheck(){
            Console.WriteLine("Windows default audio endpoint counts: input="+Wave.waveInGetNumDevs()+", output="+Wave.waveOutGetNumDevs());
            int captured=0, rendered=0;string inputError=null,outputError=null;
            using(var input=new WavePump(true,pcm=>Interlocked.Increment(ref captured),null,e=>inputError=e))
            using(var output=new WavePump(false,null,delegate{Interlocked.Increment(ref rendered);return new byte[AudioCodec.Bytes];},e=>outputError=e))Thread.Sleep(650);
            Console.WriteLine("Default microphone frames discarded="+captured+"; silence playback frames="+rendered);
            Check(captured>0&&inputError==null,"actual Windows microphone supplies 16 kHz PCM without retaining it");
            Check(rendered>0&&outputError==null,"actual Windows default playback device consumes silent PCM");
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool DeleteFile(string filename);
        static void PoseMailbox(string folder) {
            string mailbox=Path.Combine(folder,"pose-check-"+Guid.NewGuid().ToString("N")+".tsv");
            try {
                File.WriteAllText(mailbox,"1\t10\t20\t30\n");
                using(var writer=File.Open(mailbox,FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete)) {
                    Check(LocalSession.ReadPawn(mailbox)=="1\t10\t20\t30","pose reader shares an active file");
                    Check(DeleteFile(mailbox),"Windows put the open mailbox into delete-pending state");
                    Check(LocalSession.ReadPawn(mailbox)==null,"delete-pending pose is skipped without stopping the room");
                }
                File.WriteAllText(mailbox,"2\t11\t21\t31\n");
                Check(LocalSession.ReadPawn(mailbox)=="2\t11\t21\t31","pose reading resumes with the next write");
            } finally { File.Delete(mailbox); }
        }
        internal static int Main(string[] args){
            try{
                if(args.Length==2&&args[0]=="--pose-mailbox")PoseMailbox(args[1]);
                else { AudioMath();DirectAuthority();ForagingSkills();Network();if(args.Contains("--devices"))DeviceCheck(); }
                Console.WriteLine("TOTAL "+checks+" passed");return 0;
            }
            catch(Exception err){Console.Error.WriteLine(err);return 1;}
        }
    }
}
