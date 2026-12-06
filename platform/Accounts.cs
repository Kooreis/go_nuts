using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GoNuts.Accounts {
    internal sealed class Friend {
        public string Id, Name;
        public override string ToString() { return Name; }
    }
    internal interface IAccount : IDisposable {
        void Login(bool interactive);
        void Tick();
        void SetRoom(string invite);
        void Friends(Action<List<Friend>> done);
        void Invite(Friend friend, string invite);
    }
    internal sealed class AccountContext : ApplicationContext {
        private readonly string dir, channel;
        private readonly int parent;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private IAccount provider;
        private readonly Timer timer = new Timer();
        private string name = "", status = "", room = "", lastError = "";
        private bool signedIn;
        private int frames;
        private Form friends, incoming;
        internal AccountContext(string root, string folder, string edition, int launcher) {
            dir=folder; channel=edition; parent=launcher;
            if (edition=="steam") provider=new SteamAccount(this,root);
#if EOS_SDK
            if (edition=="epic") provider=new EpicAccount(this,root);
#endif
            if (provider==null) Update("",edition=="epic"?"Epic SDK required. Direct play is available.":"Direct play",false);
            else {
                try { provider.Login(false); }
                catch(Exception e) { Update("", e.Message, false); }
            }
            timer.Interval=50; timer.Tick+=delegate { Pump(); }; timer.Start();
        }
        internal static bool RoomLink(string text) {
            Uri u;
            return text!=null && text.Length<=240 && text.IndexOfAny(new[]{'\t','\r','\n',' ','"'})<0
                && Uri.TryCreate(text,UriKind.Absolute,out u) && u.Scheme=="gonuts"
                && u.Host.Length>0 && u.Port>0 && u.Port<=65535 && u.Segments.Length>=3;
        }
        internal void Update(string who, string message, bool authenticated) {
            name=who??""; status=message; signedIn=authenticated;
            string path=Path.Combine(dir,"platform-state.json"), tmp=path+".tmp";
            File.WriteAllText(tmp,json.Serialize(new{platform=channel, displayName=name,status=status,signedIn=signedIn}),new UTF8Encoding(false));
            if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
        }
        private bool Request(string file) {
            string path=Path.Combine(dir,file);
            if (!File.Exists(path)) return false;
            File.Delete(path); return true;
        }
        private void Command(string invite) {
            if(!RoomLink(invite)) return;
            string display=(name.Length==0 ? Environment.UserName : name).Replace("\t"," ").Replace("\r"," ").Replace("\n"," ");
            string file=Path.Combine(dir,"ui-"+Guid.NewGuid().ToString("N"));
            File.WriteAllText(file+".tmp","join\t"+display+"\t"+invite,new UTF8Encoding(false));
            File.Move(file+".tmp",file+".cmd");
        }
        internal void Received(string invite, Action<bool> complete, bool alreadyAccepted) {
            if(!RoomLink(invite)) { complete(false); return; }
            if(alreadyAccepted) { Command(invite); complete(true); return; }
            if(incoming!=null) {complete(false); return;}
            incoming=new Form { Text="Go Nuts invitation", Width=355,Height=146,StartPosition=FormStartPosition.CenterScreen };
            var label=new Label {Text="Join your friend’s Go Nuts room?",AutoSize=true,Left=18,Top=15};
            var yes=new Button {Text="Join",Left=146,Top=54};
            var no=new Button {Text="Decline",Left=232,Top=54};
            bool accept=false;
            yes.Click+=delegate {accept=true; incoming.Close();};
            no.Click+=delegate {incoming.Close();};
            incoming.Controls.AddRange(new Control[]{label,yes,no});
            incoming.FormClosed+=delegate {incoming=null; if(accept) Command(invite); complete(accept);};
            incoming.Show();
        }
        private void ChooseFriend() {
            if(provider==null || !signedIn || !RoomLink(room)) { Update(name,signedIn?"Host a room to invite friends.":status,signedIn); return; }
            if(friends!=null){friends.Activate();return;}
            friends=new Form { Text="Invite a friend · Go Nuts", Width=360, Height=430,StartPosition=FormStartPosition.CenterScreen };
            var list=new ListBox { Dock=DockStyle.Fill, DisplayMember="Name" };
            var hint=new Label { Dock=DockStyle.Top, Height=32, Text="  Loading friends…",TextAlign=ContentAlignment.MiddleLeft };
            var send=new Button { Dock=DockStyle.Bottom,Height=38,Text="Send game invitation",Enabled=false};
            friends.Controls.Add(list); friends.Controls.Add(hint); friends.Controls.Add(send);
            friends.FormClosed+=delegate {friends=null;};
            list.SelectedIndexChanged+=delegate {send.Enabled=list.SelectedItem is Friend;};
            send.Click+=delegate { var selection=list.SelectedItem as Friend; if(selection!=null && RoomLink(room)) provider.Invite(selection,room); friends.Close(); };
            friends.Show();
            provider.Friends(delegate(List<Friend> found){
                if(list.IsDisposed)return;
                found.Sort((a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name));
                foreach(Friend f in found)list.Items.Add(f);
                hint.Text=found.Count==0?"  No available friends for this game.":"  Choose a friend.";
            });
        }
        private void Pump() {
            try {
                if(provider!=null)provider.Tick();
                if(++frames%5!=0)return;
                if(frames%20==0 && parent>0) {
                    try{using(var p=Process.GetProcessById(parent))if(p.HasExited){ExitThread();return;}}
                    catch(ArgumentException){ExitThread();return;}
                }
                string path=Path.Combine(dir,"companion.json");
                if(File.Exists(path)) {
                    var snapshot=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
                    object invite;
                    string next=snapshot.TryGetValue("invite",out invite)?invite as string:"";
                    if(!RoomLink(next))next="";
                    if(next!=room){room=next;if(provider!=null)provider.SetRoom(room);}
                }
                if(Request("platform-login.req") && provider!=null) provider.Login(true);
                if(Request("platform-invite.req"))ChooseFriend();
                if(Request("platform-stop.req"))ExitThread();
            } catch(IOException){} catch(Exception e) {
                if(e.Message!=lastError){lastError=e.Message;Update(name,"Platform connection: "+e.Message,signedIn);}
            }
        }
        protected override void ExitThreadCore() {
            timer.Stop(); if(provider!=null)provider.Dispose();
            if(friends!=null)friends.Close(); if(incoming!=null)incoming.Close();
            base.ExitThreadCore();
        }
    }
    internal static class AccountsMain {
        [STAThread] static int Main(string[] args) {
            if(args.Length!=4)return 2;
            Application.EnableVisualStyles();
            try { Application.Run(new AccountContext(Path.GetFullPath(args[0]),Path.GetFullPath(args[1]),args[2],Int32.Parse(args[3]))); return 0; }
            catch(Exception e) {Console.Error.WriteLine(e.Message);return 1;}
        }
    }
}
