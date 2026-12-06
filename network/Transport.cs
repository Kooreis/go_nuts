using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace GoNuts.Rooms {
    internal static class Clock {
        static readonly Stopwatch watch=Stopwatch.StartNew();
        internal static double Now {get{return watch.Elapsed.TotalSeconds;}}
        internal static Thread Worker(ThreadStart body,string name){
            Thread t=new Thread(body){IsBackground=true,Name=name};t.Start();return t;
        }
    }
    internal sealed class Packet {
        internal readonly byte kind; internal readonly byte[] data;
        internal Packet(char type,byte[] bytes){kind=(byte)type;data=bytes;}
        internal Packet(char type,string s):this(type,Encoding.UTF8.GetBytes(s)){}
        internal string Text {get{return new UTF8Encoding(false,true).GetString(data);}}
    }
    internal sealed class Link : IDisposable {
        internal readonly TcpClient socket; internal readonly SslStream tls;
        readonly Queue<Packet> control=new Queue<Packet>(),audio=new Queue<Packet>();
        Packet latest; bool closed;
        internal Link(TcpClient client,SslStream stream){socket=client;tls=stream;}
        static void ReadAll(Stream s,byte[] b){
            for(int offset=0;offset<b.Length;){int n=s.Read(b,offset,b.Length-offset);if(n<=0)throw new EndOfStreamException();offset+=n;}
        }
        internal Packet Read(int cap) {
            byte[] h=new byte[5];ReadAll(tls,h);
            int length=(h[1]<<24)|(h[2]<<16)|(h[3]<<8)|h[4];
            if(length<0||length>cap)throw new InvalidDataException("Room packet exceeds size limit.");
            byte[] b=new byte[length];ReadAll(tls,b);return new Packet((char)h[0],b);
        }
        internal void Write(Packet p) {
            int n=p.data.Length;
            byte[] b=new byte[n+5];b[0]=p.kind;b[1]=(byte)(n>>24);b[2]=(byte)(n>>16);b[3]=(byte)(n>>8);b[4]=(byte)n;
            Buffer.BlockCopy(p.data,0,b,5,n);tls.Write(b,0,b.Length);
        }
        internal void StartWriter(){
            Clock.Worker(delegate {
                try{
                    for(;;){
                        Packet p;
                        lock(control){
                            while(!closed&&control.Count==0&&audio.Count==0&&latest==null)Monitor.Wait(control);
                            if(closed)return;
                            if(control.Count>0)p=control.Dequeue();
                            else if(latest!=null){p=latest;latest=null;}
                            else p=audio.Dequeue();
                        }
                        Write(p);
                    }
                }catch(Exception){Dispose();}
            },"Forest room writer");
        }
        internal void Send(Packet p){
            lock(control){
                if(closed)return;
                if(p.kind=='S')latest=p;
                else if(p.kind=='V'){if(audio.Count>=24)audio.Dequeue();audio.Enqueue(p);}
                else {
                    if(control.Count>=512){Dispose();return;}
                    control.Enqueue(p);
                }
                Monitor.Pulse(control);
            }
        }
        public void Dispose() {
            lock(control){if(closed)return;closed=true;Monitor.PulseAll(control);}
            try{socket.Close();}catch(Exception){}
            try{tls.Dispose();}catch(Exception){}
        }
    }
    internal static class Secrets {
        internal static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
        internal static string Random(int n){byte[] b=new byte[n];using(var r=RandomNumberGenerator.Create())r.GetBytes(b);return Hex(b);}
        internal static string Pin(X509Certificate certificate){using(var h=SHA256.Create())return Hex(h.ComputeHash(certificate.GetRawCertData()));}
        internal static bool Equal(string a,string b){
            if(a==null||b==null||a.Length!=b.Length)return false;
            int v=0;for(int i=0;i<a.Length;i++)v|=a[i]^b[i];return v==0;
        }
        internal static string Advertise(){
            try{
                foreach(var n in NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up&&x.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
                    var props=n.GetIPProperties();
                    if(props.GatewayAddresses.Count==0)continue;
                    foreach(var ip in props.UnicastAddresses)if(ip.Address.AddressFamily==AddressFamily.InterNetwork)return ip.Address.ToString();
                }
            }catch(NetworkInformationException){}
            return "127.0.0.1";
        }
        internal static X509Certificate2 Certificate(){
            using(RSA key=RSA.Create(2048)){
                var req=new CertificateRequest("CN=Go Nuts private room",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
                using(var transient=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(7))){
                    string pass=Random(24);
                    // SChannel requires a provider-backed key. No certificate-store import.
                    return new X509Certificate2(transient.Export(X509ContentType.Pfx,pass),pass,X509KeyStorageFlags.UserKeySet);
                }
            }
        }
    }
    internal sealed class RoomServer : IDisposable {
        readonly Authority authority; readonly TcpListener listener;readonly X509Certificate2 cert;
        readonly Dictionary<int,Link> peers=new Dictionary<int,Link>(); readonly SemaphoreSlim handshakes=new SemaphoreSlim(12);
        readonly HashSet<TcpClient> incoming=new HashSet<TcpClient>(); volatile bool closed;
        readonly string password=Secrets.Random(32); internal readonly string ownerKey=Secrets.Random(24);
        internal readonly int Port;internal readonly string Invite,LocalInvite;
        internal RoomServer(int port,string advertise,int duration,int quota){
            authority=new Authority(duration,quota);cert=Secrets.Certificate();
            listener=new TcpListener(IPAddress.Any,port);
            try{listener.Start(16);}catch{cert.Dispose();throw;}
            Port=((IPEndPoint)listener.LocalEndpoint).Port; string path="/"+Secrets.Pin(cert)+"/"+password;
            if(String.IsNullOrEmpty(advertise))advertise=Secrets.Advertise();
            var uri=new UriBuilder("gonuts",advertise,Port,path);Invite=uri.Uri.AbsoluteUri;
            LocalInvite=new UriBuilder("gonuts","127.0.0.1",Port,path).Uri.AbsoluteUri;
            Clock.Worker(Accept,"Forest room listener");Clock.Worker(Snapshots,"Forest room snapshots");
        }
        void Accept(){
            try{
                while(!closed){
                    TcpClient socket=listener.AcceptTcpClient();
                    if(!handshakes.Wait(0)){socket.Close();continue;}
                    lock(peers){if(closed){socket.Close();handshakes.Release();return;}incoming.Add(socket);}
                    Clock.Worker(delegate{Serve(socket);},"Forest room guest");
                }
            }catch(SocketException){}catch(ObjectDisposedException){}
        }
        void Serve(TcpClient socket){
            int id=0;Link channel=null;bool pending=true;
            try{
                socket.NoDelay=true;socket.ReceiveTimeout=6500;socket.SendTimeout=6500;
                var tls=new SslStream(socket.GetStream(),false);channel=new Link(socket,tls);
                tls.AuthenticateAsServer(cert,false,SslProtocols.Tls12,false);
                Packet first=channel.Read(512); string[] a=first.Text.Split('\t');
                if(first.kind!='H'||a.Length!=4||a[0]!="1"||!Secrets.Equal(a[1],password))throw new InvalidDataException("Invalid room invitation.");
                try{id=authority.Join(a[2],Secrets.Equal(a[3],ownerKey),Clock.Now);}
                catch(Exception ex){channel.Write(new Packet('E',ex.Message));return;}
                channel.Write(new Packet('I',id.ToString(Values.Culture)));
                lock(peers){peers[id]=channel;incoming.Remove(socket);}
                handshakes.Release();pending=false;
                socket.ReceiveTimeout=20000;socket.SendTimeout=5000;
                channel.StartWriter();
                double window=Clock.Now;int frameCount=0;
                while(!closed){
                    Packet packet=channel.Read(1200); double now=Clock.Now;
                    if(now-window>=1){window=now;frameCount=0;}
                    if(++frameCount>190)throw new InvalidDataException("Room sender rate exceeded.");
                    if(packet.kind=='C')authority.Do(id,packet.Text.Split('\t'),now);
                    else if(packet.kind=='V'&&packet.data.Length==AudioCodec.Bytes&&authority.AcceptVoice(id,now))ForwardVoice(id,packet.data);
                    else if(packet.kind!='P'&&packet.kind!='V')throw new InvalidDataException("Unknown room packet.");
                }
            }catch(Exception){}finally{
                lock(peers){incoming.Remove(socket);if(id!=0)peers.Remove(id);}
                if(id!=0)authority.Leave(id,Clock.Now);
                if(pending)handshakes.Release();
                if(channel!=null)channel.Dispose();else socket.Close();
            }
        }
        void ForwardVoice(int id,byte[] data){
            KeyValuePair<int,Link>[] all;lock(peers)all=peers.ToArray();
            foreach(var pair in all){
                double gain=authority.Gain(id,pair.Key);if(gain<=0)continue;
                byte[] voice=AudioCodec.Scale(data,gain,id);
                pair.Value.Send(new Packet('V',voice));
            }
        }
        void Snapshots(){
            while(!closed){
                var snapshot=new Packet('S',authority.Snapshot(Clock.Now));
                lock(peers){foreach(var p in peers.Values)p.Send(snapshot);}
                Thread.Sleep(100);
            }
        }
        public void Dispose(){
            if(closed)return;closed=true;listener.Stop();
            lock(peers){foreach(var p in peers.Values)p.Dispose();foreach(var s in incoming)s.Close();}
            cert.Dispose();
        }
    }
    internal sealed class RoomClient:IDisposable {
        internal readonly int Id;
        readonly Link channel; volatile bool closed;
        internal volatile string LastView,Error;
        internal Action<int,byte[]> OnVoice;
        internal RoomClient(string invite,string name,string ownerKey){
            Uri u;
            if(!Uri.TryCreate(invite,UriKind.Absolute,out u)||u.Scheme!="gonuts"||u.Port<=0||u.UserInfo.Length!=0)throw new ArgumentException("Paste a complete Go Nuts invite.");
            string[] path=u.AbsolutePath.Trim('/').Split('/');
            if(path.Length!=2||path.Any(s=>s.Length!=64||s.Any(c=>!Uri.IsHexDigit(c))))throw new ArgumentException("Incomplete room invitation.");
            string pin=path[0].ToLowerInvariant(),secret=path[1];
            TcpClient socket=new TcpClient();
            try{
                IAsyncResult ar=socket.BeginConnect(u.DnsSafeHost,u.Port,null,null);
                using(ar.AsyncWaitHandle){if(!ar.AsyncWaitHandle.WaitOne(6000))throw new IOException("The room host could not be reached.");}
                socket.EndConnect(ar);socket.NoDelay=true;socket.ReceiveTimeout=10000;socket.SendTimeout=5500;
                SslStream tls=new SslStream(socket.GetStream(),false,delegate(object sender,X509Certificate cert,X509Chain chain,SslPolicyErrors errs){
                    return cert!=null&&Secrets.Equal(Secrets.Pin(cert),pin);
                });
                channel=new Link(socket,tls);tls.AuthenticateAsClient(u.DnsSafeHost,null,SslProtocols.Tls12,false);
                channel.Write(new Packet('H',"1\t"+secret+"\t"+Values.Name(name)+"\t"+(ownerKey??"")));
                Packet p=channel.Read(512);
                if(p.kind=='E')throw new IOException(p.Text);
                int id;if(p.kind!='I'||!Int32.TryParse(p.Text,out id)||id<1||id>8)throw new IOException("The room did not accept this invite.");
                Id=id;socket.ReceiveTimeout=15000;channel.StartWriter();Clock.Worker(Receive,"Forest room client");
            }catch{socket.Close();throw;}
        }
        void Receive(){
            try{
                while(!closed){
                    Packet p=channel.Read(300000);
                    if(p.kind=='S')LastView=p.Text;
                    else if(p.kind=='V'&&p.data.Length==AudioCodec.Bytes+1){
                        var fn=OnVoice;if(fn!=null){byte[] pcm=new byte[AudioCodec.Bytes];Buffer.BlockCopy(p.data,1,pcm,0,pcm.Length);fn(p.data[0],pcm);}
                    }
                }
            }catch(Exception ex){if(!closed)Error="Room connection closed. "+ex.Message;}finally{channel.Dispose();}
        }
        internal void Command(string s){channel.Send(new Packet('C',s));}
        internal void Ping(){channel.Send(new Packet('P',""));}
        internal void Voice(byte[] data){channel.Send(new Packet('V',data));}
        public void Dispose(){closed=true;channel.Dispose();}
    }
}
