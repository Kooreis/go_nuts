using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;

namespace GoNuts.Branch {
    internal static class Drum {
        private static SoundPlayer player;
        internal static void Play() {
            try {
                if(player==null) {
                    const int hz=22050;int samples=(int)(2.62*hz);
                    short[] pcm=new short[samples];var random=new Random(3207);
                    double beat=0;
                    while(beat<2.12){Hit(pcm,hz,beat,.15+.10*beat/2.12,false,random); beat+=.103-.052*Math.Min(1,beat/2.12);}
                    Hit(pcm,hz,2.22,.37,true,random);
                    var stream=new MemoryStream();var w=new BinaryWriter(stream);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));w.Write(36+samples*2);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);
                    w.Write(hz);w.Write(hz*2);w.Write((short)2);w.Write((short)16);w.Write(System.Text.Encoding.ASCII.GetBytes("data"));w.Write(samples*2);
                    foreach(short s in pcm)w.Write(s);
                    w.Flush();stream.Position=0;player=new SoundPlayer(stream);player.Load();
                }player.Play();
            }catch(InvalidOperationException){}catch(TimeoutException){}catch(System.ComponentModel.Win32Exception){}
        }
        private static void Hit(short[] a,int hz,double start,double gain,bool accent,Random random){
            double prev=0;int first=(int)(hz*start),duration=(int)(hz*(accent?.37:.114));
            for(int i=0;i<duration&&first+i<a.Length;i++){
                double t=(double)i/hz,n=random.NextDouble()*2-1;double rustle=n-prev*.72;prev=n;
                double shell=Math.Sin(2*Math.PI*(accent?108:157)*t+1.4*(1-Math.Exp(-38*t)));
                double wave=(shell*.65*Math.Exp(-(accent?13:38)*t)+rustle*.37*Math.Exp(-58*t))*gain;
                a[first+i]=(short)Math.Max(-32760,Math.Min(32760,a[first+i]+wave*32767));
            }
        }
    }
    internal static class Win {
        [StructLayout(LayoutKind.Sequential)] internal struct Pt {internal int X,Y;}
        [StructLayout(LayoutKind.Sequential)] internal struct Rect {internal int L,T,R,B;}
        [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr h,ref Pt p);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint opt);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] internal static extern int GetStyle(IntPtr h,int idx);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")] internal static extern int SetStyle(IntPtr h,int idx,int v);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    }
    internal sealed class Pad {
        [StructLayout(LayoutKind.Sequential)] private struct Packet {
            internal UInt32 index; internal UInt16 buttons;internal byte lt,rt;internal short lx,ly,rx,ry;
        }
        [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")] private static extern uint GetNew(uint id,out Packet state);
        [DllImport("xinput9_1_0.dll",EntryPoint="XInputGetState")] private static extern uint GetOld(uint id,out Packet state);
        private bool old,disabled;private ushort last;private int lastX,lastY;private double repeat;
        internal void Poll(BranchView view,double now){
            if(disabled)return;
            for(uint i=0;i<4;i++) {
                Packet p; uint result;
                try{result=old?GetOld(i,out p):GetNew(i,out p);}catch(DllNotFoundException){if(old)disabled=true;else old=true;return;}
                if(result!=0)continue;
                int edges=p.buttons&~last; last=p.buttons;
                if((edges&0x1000)!=0 || (edges&0x10)!=0)view.Activate(true);
                if((edges&0x2000)!=0)view.Back();
                int x=(p.buttons&4)!=0||p.lx < -18500?-1:(p.buttons&8)!=0||p.lx>18500?1:0;
                int y=(p.buttons&1)!=0||p.ly>18500?-1:(p.buttons&2)!=0||p.ly< -18500?1:0;
                if(x!=0)y=0;
                if((x!=0||y!=0)&&(x!=lastX||y!=lastY||now>=repeat)){view.Navigate(x,y);repeat=now+(x!=lastX||y!=lastY?.33:.14);}
                lastX=x;lastY=y;return;
            }last=0;lastX=lastY=0;
        }
    }
}
