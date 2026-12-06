using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GoNuts.Accounts {
    internal sealed class SteamAccount : IAccount {
        const string dll="steam_api64.dll";
        const CallingConvention C=CallingConvention.Cdecl;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryW(string path);
        [DllImport(dll,CallingConvention=C)] [return:MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_Init();
        [DllImport(dll,CallingConvention=C)] static extern void SteamAPI_Shutdown();
        [DllImport(dll,CallingConvention=C)] static extern IntPtr SteamAPI_SteamUtils_v010();
        [DllImport(dll,CallingConvention=C)] static extern uint SteamAPI_ISteamUtils_GetAppID(IntPtr utils);
        [DllImport(dll,CallingConvention=C)] static extern IntPtr SteamAPI_SteamUser_v021();
        [DllImport(dll,CallingConvention=C)] [return:MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUser_BLoggedOn(IntPtr user);
        [DllImport(dll,CallingConvention=C)] static extern IntPtr SteamAPI_SteamApps_v008();
        [DllImport(dll,CallingConvention=C)] static extern int SteamAPI_ISteamApps_GetLaunchCommandLine(IntPtr apps,byte[] buffer,int length);
        [DllImport(dll,CallingConvention=C)] static extern IntPtr SteamAPI_SteamFriends_v017();
        [DllImport(dll,CallingConvention=C)] static extern IntPtr SteamAPI_ISteamFriends_GetPersonaName(IntPtr friends);
        [DllImport(dll,CallingConvention=C)] static extern int SteamAPI_ISteamFriends_GetFriendCount(IntPtr friends,int flags);
        [DllImport(dll,CallingConvention=C)] static extern ulong SteamAPI_ISteamFriends_GetFriendByIndex(IntPtr friends,int index,int flags);
        [DllImport(dll,CallingConvention=C)] static extern IntPtr SteamAPI_ISteamFriends_GetFriendPersonaName(IntPtr friends,ulong id);
        [DllImport(dll,CallingConvention=C)] [return:MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamFriends_InviteUserToGame(IntPtr friends,ulong target,string connect);
        [DllImport(dll,CallingConvention=C)] static extern int SteamAPI_GetHSteamPipe();
        [DllImport(dll,CallingConvention=C)] static extern void SteamAPI_ManualDispatch_Init();
        [DllImport(dll,CallingConvention=C)] static extern void SteamAPI_ManualDispatch_RunFrame(int pipe);
        [StructLayout(LayoutKind.Sequential)] struct Message { public int user,kind; public IntPtr data; public int size; }
        [DllImport(dll,CallingConvention=C)] [return:MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ManualDispatch_GetNextCallback(int pipe,out Message message);
        [DllImport(dll,CallingConvention=C)] static extern void SteamAPI_ManualDispatch_FreeLastCallback(int pipe);
        readonly AccountContext ui; readonly string root; bool active, signed; IntPtr friends,user; int pipe,frames; string who="";
        internal SteamAccount(AccountContext context,string path){ui=context;root=path;}
        static string Utf8(IntPtr p,int cap) {
            if(p==IntPtr.Zero)return ""; int n=0; while(n<cap && Marshal.ReadByte(p,n)!=0)n++;
            byte[] bytes=new byte[n];Marshal.Copy(p,bytes,0,n);return Encoding.UTF8.GetString(bytes);
        }
        internal static string LaunchInvite(string command) {
            foreach(string word in (command??"").Split(new[]{' ','\t','"','\0'},StringSplitOptions.RemoveEmptyEntries))
                if(AccountContext.RoomLink(word))return word;
            return null;
        }
        public void Login(bool interactive) {
            if(active){Refresh();return;}
            uint id;
            string configured=Environment.GetEnvironmentVariable("GO_NUTS_STEAM_APP_ID");
            if(String.IsNullOrEmpty(configured))configured=Environment.GetEnvironmentVariable("SteamAppId");
            if(!UInt32.TryParse(configured,out id)||id==0||id==2977620) {
                ui.Update("","Steam registration pending · direct play available",false);return;
            }
            var sdk=Path.Combine(root,@"runtime\Engine\Binaries\ThirdParty\Steamworks\Steamv157\Win64\steam_api64.dll");
            if(LoadLibraryW(sdk)==IntPtr.Zero)throw new IOException("Steamworks redistributable unavailable.");
            Environment.SetEnvironmentVariable("SteamAppId",id.ToString());
            Environment.SetEnvironmentVariable("SteamGameId",id.ToString());
            if(!SteamAPI_Init()){ui.Update("","Open Steam and sign in to Go Nuts.",false);return;}
            IntPtr utils=SteamAPI_SteamUtils_v010();
            if(utils==IntPtr.Zero||SteamAPI_ISteamUtils_GetAppID(utils)!=id){SteamAPI_Shutdown();ui.Update("","Steam returned a different application ID.",false);return;}
            friends=SteamAPI_SteamFriends_v017();user=SteamAPI_SteamUser_v021();pipe=SteamAPI_GetHSteamPipe();
            if(friends==IntPtr.Zero||user==IntPtr.Zero||pipe==0){SteamAPI_Shutdown();ui.Update("","Steam account interfaces are unavailable.",false);return;}
            active=true;
            SteamAPI_ManualDispatch_Init(); Refresh();
            var buffer=new byte[2048]; IntPtr apps=SteamAPI_SteamApps_v008();
            int n=apps==IntPtr.Zero?0:SteamAPI_ISteamApps_GetLaunchCommandLine(apps,buffer,buffer.Length);
            if(n>0){string invite=LaunchInvite(Encoding.UTF8.GetString(buffer,0,Math.Min(n,buffer.Length)));if(invite!=null)ui.Received(invite,delegate{},true);}
        }
        private void Refresh(){
            signed=SteamAPI_ISteamUser_BLoggedOn(user);who=signed?Utf8(SteamAPI_ISteamFriends_GetPersonaName(friends),256):"";
            ui.Update(who,signed?"Signed in to Steam":"Steam is offline",signed);
        }
        public void Tick(){
            if(!active)return;
            if(++frames%100==0 && signed!=SteamAPI_ISteamUser_BLoggedOn(user))Refresh();
            SteamAPI_ManualDispatch_RunFrame(pipe);Message msg;
            while(SteamAPI_ManualDispatch_GetNextCallback(pipe,out msg)){
                try {
                    if(msg.kind==337 && msg.size>=264 && msg.data!=IntPtr.Zero){
                        string invite=LaunchInvite(Utf8(IntPtr.Add(msg.data,8),256));
                        if(invite!=null)ui.Received(invite,delegate{},true);
                    }
                } finally {SteamAPI_ManualDispatch_FreeLastCallback(pipe);}
            }
        }
        public void Friends(Action<List<Friend>> done){
            var list=new List<Friend>();int n=SteamAPI_ISteamFriends_GetFriendCount(friends,4);
            for(int i=0;i<n;i++){ulong id=SteamAPI_ISteamFriends_GetFriendByIndex(friends,i,4);
                list.Add(new Friend{Id=id.ToString(),Name=Utf8(SteamAPI_ISteamFriends_GetFriendPersonaName(friends,id),256)});}
            done(list);
        }
        public void Invite(Friend f,string value){
            bool ok=SteamAPI_ISteamFriends_InviteUserToGame(friends,UInt64.Parse(f.Id),"--invite "+value);
            ui.Update(who,ok?"Steam invitation sent":"Steam could not send this invitation",signed);
        }
        public void SetRoom(string invite){}
        public void Dispose(){if(active)SteamAPI_Shutdown();active=false;}
    }
}
