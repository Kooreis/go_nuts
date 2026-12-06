using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace GoNuts.Rooms {
    internal static class AudioCodec {
        internal const int Rate=16000, Samples=320, Bytes=Samples*2;
        internal static short Sample(byte[] b,int i){return (short)(b[i*2]|(b[i*2+1]<<8));}
        internal static void Put(byte[] b,int offset,int value){b[offset]=(byte)value;b[offset+1]=(byte)(value>>8);}
        internal static bool Audible(byte[] b){long power=0;for(int i=0;i<Samples;i++){int v=Sample(b,i);power+=(long)v*v;}return power>Samples*60*60;}
        internal static byte[] Scale(byte[] frame,double gain,int id){
            var result=new byte[Bytes+1];result[0]=(byte)id;
            for(int i=0;i<Samples;i++)Put(result,1+2*i,(int)(Sample(frame,i)*gain));
            return result;
        }
    }
    internal sealed class Mixer {
        readonly Dictionary<int,Queue<byte[]>> peers=new Dictionary<int,Queue<byte[]>>();
        internal void Add(int id,byte[] frame){
            if(id<1||id>8||frame==null||frame.Length!=AudioCodec.Bytes)return;
            lock(peers){
                Queue<byte[]> q;if(!peers.TryGetValue(id,out q))peers[id]=q=new Queue<byte[]>();
                while(q.Count>=5)q.Dequeue();
                q.Enqueue(frame);
            }
        }
        internal byte[] Mix(){
            byte[][] blocks;
            lock(peers){blocks=peers.Values.Where(q=>q.Count>0).Select(q=>q.Dequeue()).ToArray();}
            var b=new byte[AudioCodec.Bytes];
            if(blocks.Length==0)return b;
            for(int i=0;i<AudioCodec.Samples;i++){
                int sum=0;foreach(var frame in blocks)sum+=AudioCodec.Sample(frame,i);
                AudioCodec.Put(b,i*2,Math.Max(Int16.MinValue,Math.Min(Int16.MaxValue,sum)));
            }return b;
        }
    }
    internal static class Wave {
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        internal struct Format{internal ushort tag,channels;internal uint rate,bytes;internal ushort alignment,bits,extra;}
        [StructLayout(LayoutKind.Sequential)]
        internal struct Header{internal IntPtr data;internal uint length,recorded;internal UIntPtr user;internal uint flags,loops;internal IntPtr next;internal UIntPtr reserved;}
        internal const int Mapper=-1,Event=0x50000; internal const uint Done=1;
        [DllImport("winmm.dll")] internal static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll")] internal static extern uint waveOutGetNumDevs();
        [DllImport("winmm.dll")] internal static extern uint waveInOpen(out IntPtr dev,int id,ref Format fmt,IntPtr ev,IntPtr instance,int flags);
        [DllImport("winmm.dll")] internal static extern uint waveOutOpen(out IntPtr dev,int id,ref Format fmt,IntPtr ev,IntPtr instance,int flags);
        [DllImport("winmm.dll")] internal static extern uint waveInPrepareHeader(IntPtr dev,IntPtr head,uint n);
        [DllImport("winmm.dll")] internal static extern uint waveOutPrepareHeader(IntPtr dev,IntPtr head,uint n);
        [DllImport("winmm.dll")] internal static extern uint waveInAddBuffer(IntPtr dev,IntPtr head,uint n);
        [DllImport("winmm.dll")] internal static extern uint waveOutWrite(IntPtr dev,IntPtr head,uint n);
        [DllImport("winmm.dll")] internal static extern uint waveInStart(IntPtr dev);
        [DllImport("winmm.dll")] internal static extern uint waveInReset(IntPtr dev);
        [DllImport("winmm.dll")] internal static extern uint waveOutReset(IntPtr dev);
        [DllImport("winmm.dll")] internal static extern uint waveInUnprepareHeader(IntPtr dev,IntPtr head,uint n);
        [DllImport("winmm.dll")] internal static extern uint waveOutUnprepareHeader(IntPtr dev,IntPtr head,uint n);
        [DllImport("winmm.dll")] internal static extern uint waveInClose(IntPtr dev);
        [DllImport("winmm.dll")] internal static extern uint waveOutClose(IntPtr dev);
        internal static Format Pcm(){return new Format{tag=1,channels=1,rate=AudioCodec.Rate,bytes=AudioCodec.Rate*2,alignment=2,bits=16};}
        internal static void Check(uint code){if(code!=0)throw new InvalidOperationException("Windows audio error "+code);}
        internal static readonly uint Size=(uint)Marshal.SizeOf(typeof(Header));
    }
    internal sealed class WavePump:IDisposable {
        readonly bool capture;readonly Action<byte[]> accept;readonly Func<byte[]> render;readonly Action<string> error;
        readonly Thread worker;volatile bool stop;
        internal WavePump(bool recording,Action<byte[]> input,Func<byte[]> output,Action<string> onError){
            capture=recording;accept=input;render=output;error=onError;
            worker=Clock.Worker(Run,capture?"Forest microphone":"Forest headphones");
        }
        void Run(){
            IntPtr dev=IntPtr.Zero;var headers=new List<IntPtr>();var buffers=new List<IntPtr>();int prepared=0;
            using(var ev=new AutoResetEvent(false)){
                try{
                    var fmt=Wave.Pcm();IntPtr callback=ev.SafeWaitHandle.DangerousGetHandle();
                    Wave.Check(capture?Wave.waveInOpen(out dev,Wave.Mapper,ref fmt,callback,IntPtr.Zero,Wave.Event):
                        Wave.waveOutOpen(out dev,Wave.Mapper,ref fmt,callback,IntPtr.Zero,Wave.Event));
                    for(int i=0;i<4;i++){
                        IntPtr buffer=Marshal.AllocHGlobal(AudioCodec.Bytes);buffers.Add(buffer);
                        IntPtr header=Marshal.AllocHGlobal((int)Wave.Size);headers.Add(header);
                        Marshal.Copy(new byte[AudioCodec.Bytes],0,buffer,AudioCodec.Bytes);
                        Marshal.StructureToPtr(new Wave.Header{data=buffer,length=AudioCodec.Bytes},header,false);
                        Wave.Check(capture?Wave.waveInPrepareHeader(dev,header,Wave.Size):Wave.waveOutPrepareHeader(dev,header,Wave.Size));prepared++;
                        Submit(dev,header);
                    }
                    if(capture)Wave.Check(Wave.waveInStart(dev));
                    int readIndex=0;
                    while(!stop){
                        ev.WaitOne(35);
                        for(int k=0;k<headers.Count;k++){
                            IntPtr head=headers[readIndex];var h=(Wave.Header)Marshal.PtrToStructure(head,typeof(Wave.Header));
                            if((h.flags&Wave.Done)==0)break;
                            if(capture){
                                if(h.recorded==AudioCodec.Bytes){var frame=new byte[AudioCodec.Bytes];Marshal.Copy(h.data,frame,0,frame.Length);accept(frame);}
                            }else {byte[] frame=render();Marshal.Copy(frame,0,h.data,frame.Length);}
                            if(stop)break;Submit(dev,head);readIndex=(readIndex+1)%headers.Count;
                        }
                    }
                }catch(Exception ex){if(!stop)error(ex.Message);}
                finally{
                    if(dev!=IntPtr.Zero){
                        if(capture)Wave.waveInReset(dev);else Wave.waveOutReset(dev);
                        for(int i=0;i<prepared;i++){if(capture)Wave.waveInUnprepareHeader(dev,headers[i],Wave.Size);else Wave.waveOutUnprepareHeader(dev,headers[i],Wave.Size);}
                        if(capture)Wave.waveInClose(dev);else Wave.waveOutClose(dev);
                    }
                    foreach(var h in headers)Marshal.FreeHGlobal(h);
                    foreach(var b in buffers)Marshal.FreeHGlobal(b);
                    GC.KeepAlive(ev);
                }
            }
        }
        void Submit(IntPtr d,IntPtr h){Wave.Check(capture?Wave.waveInAddBuffer(d,h,Wave.Size):Wave.waveOutWrite(d,h,Wave.Size));}
        public void Dispose(){stop=true;if(worker!=Thread.CurrentThread)worker.Join(1000);}
    }
    internal sealed class VoiceDevices:IDisposable {
        readonly object gate=new object();readonly Mixer mixer=new Mixer();readonly Action<byte[]> send;
        WavePump mic,outbound; bool dead;internal volatile bool Muted=true,Ptt;
        internal volatile int GamePid;
        internal volatile string Status="Microphone muted";
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        internal VoiceDevices(Action<byte[]> sender){send=sender;}
        bool VoiceKey(){
            int game=GamePid;
            if(game<=0||(GetAsyncKeyState(0x56)&0x8000)==0)return false;
            uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            return pid==(uint)game;
        }
        internal void SetMute(bool mute){
            lock(gate){
                if(dead||Muted==mute)return;
                Muted=mute;
                if(mic!=null){mic.Dispose();mic=null;}
                if(mute){Status="Microphone muted";return;}
                if(Wave.waveInGetNumDevs()==0){Muted=true;Status="No microphone found";return;}
                Status=Ptt?"Hold V to speak":"Microphone on";
                mic=new WavePump(true,delegate(byte[] b){
                    if(!Muted&&(!Ptt||VoiceKey())&&AudioCodec.Audible(b))send(b);
                },null,delegate(string s){Muted=true;Status="Microphone unavailable: "+s;});
            }
        }
        internal void SetPtt(bool value){Ptt=value;if(!Muted)Status=value?"Hold V to speak":"Microphone on";}
        internal void Hear(int id,byte[] pcm){
            lock(gate){
                if(dead)return;
                mixer.Add(id,pcm);
                if(outbound==null)outbound=new WavePump(false,null,mixer.Mix,delegate(string s){Status="Playback unavailable: "+s;});
            }
        }
        public void Dispose(){
            lock(gate){dead=true;Muted=true;if(mic!=null)mic.Dispose();if(outbound!=null)outbound.Dispose();}
        }
    }
}
