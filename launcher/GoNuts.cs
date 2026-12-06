using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class GoNuts
{
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static readonly string[] PrivateEnvironment = {"GO_NUTS_EPIC_CLIENT_SECRET", "GO_NUTS_EPIC_EXCHANGE"};

    // CommandLineToArgvW doubles backslashes before embedded and closing quotes.
    static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value) {
            if (c == '\\') { slashes++; continue; }
            result.Append('\\', c == '"' ? 2 * slashes + 1 : slashes);
            result.Append(c); slashes = 0;
        }
        return result.Append('\\', 2 * slashes).Append('"').ToString();
    }

    sealed class Options {
        internal string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Go Nuts", "Branch");
        internal string channel, exchange, invite;
        internal int scale = 3;
        internal readonly List<string> room = new List<string>();
        internal Options(string[] args) {
            for (int i = 0; i < args.Length; i++) {
                string key = args[i];
                if (key.StartsWith("-AUTH_PASSWORD=", StringComparison.OrdinalIgnoreCase)) { exchange = key.Substring(key.IndexOf('=')+1); continue; }
                if (key.StartsWith("-epic", StringComparison.OrdinalIgnoreCase) || key.StartsWith("-AUTH_", StringComparison.OrdinalIgnoreCase)) continue;
                if (i + 1 >= args.Length) throw new ArgumentException("Missing value for " + key);
                string value = args[++i];
                switch (key) {
                    case "--profile": profile = Path.GetFullPath(value); break;
                    case "--platform": channel = value; break;
                    case "--invite": invite = value; break;
                    case "--pixel-scale": if (!Int32.TryParse(value,out scale) || scale<1 || scale>8) throw new ArgumentException("Pixel scale must be 1 to 8."); break;
                    case "--host": case "--port": case "--advertise": case "--seconds": case "--quota":
                        room.Add(key); room.Add(value); break;
                    case "--join":
                        if (i+1 >= args.Length) throw new ArgumentException("Expected an invitation after the player name.");
                        room.Add(key); room.Add(value); room.Add(args[++i]); break;
                    default: throw new ArgumentException("Unknown option " + key);
                }
            }
            channel = (channel ?? File.ReadAllText(Path.Combine(Root,@"platform\channel.txt"))).Trim().ToLowerInvariant();
            if (channel!="steam" && channel!="epic" && channel!="direct") throw new ArgumentException("Unknown platform.");
            if (invite!=null) {
                Uri u;
                if (invite.Length>240 || !Uri.TryCreate(invite,UriKind.Absolute,out u) || u.Scheme!="gonuts" || u.Port<=0 ||
                    u.Segments.Length!=3 || invite.Any(Char.IsControl)) throw new ArgumentException("Invalid Go Nuts invitation.");
            }
        }
    }

    static Process Start(string relative, IEnumerable<string> args, Dictionary<string,string> environment, bool account) {
        string path=Path.Combine(Root,relative);
        var start=new ProcessStartInfo(path) {WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false,
            Arguments=String.Join(" ",args.Select(Quote))};
        if (!account) foreach (string key in PrivateEnvironment) start.EnvironmentVariables.Remove(key);
        if (environment!=null) foreach (var pair in environment) start.EnvironmentVariables[pair.Key]=pair.Value;
        return Process.Start(start);
    }
    static void Stop(ref Process p) {
        if (p==null) return;
        try {
            if (!p.HasExited && (!p.CloseMainWindow() || !p.WaitForExit(1800))) { p.Kill(); p.WaitForExit(3000); }
        } catch(InvalidOperationException) {
        } catch(Win32Exception) {
            if (!p.HasExited) p.WaitForExit(1500);
        } finally { p.Dispose(); p=null; }
    }
    static void Discard(string file) {
        try { File.Delete(file); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    static void JoinInvite(string session,string invite) {
        string tmp=Path.Combine(session,"ui-"+Guid.NewGuid().ToString("N"));
        string name=String.Concat(Environment.UserName.Where(c=>!Char.IsControl(c)));
        File.WriteAllText(tmp+".tmp","join\t"+name+"\t"+invite,Utf8);
        File.Move(tmp+".tmp",tmp+".cmd");
    }
    static string Phase(string session) {
        try {
            using(var reader=new StreamReader(new FileStream(Path.Combine(session,"world.tsv"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))) {
                string first=reader.ReadLine();
                if(first!=null){string[] a=first.Split('\t');if(a.Length>=2 && a[0]=="room")return a[1];}
            }
        } catch(IOException) {}
        return "";
    }
    [STAThread] static int Main(string[] args) {
        Options o=null;
        try {
            o=new Options(args);
            string key;
            using(var hash=SHA256.Create()) key=BitConverter.ToString(hash.ComputeHash(Utf8.GetBytes(Path.GetFullPath(o.profile).TrimEnd('\\').ToUpperInvariant())));
            bool owner;
            using(var mutex=new Mutex(true,@"Local\GoNuts-"+key,out owner)) {
                if(!owner) {
                    if(o.invite!=null) JoinInvite(File.ReadAllText(Path.Combine(o.profile,"current-session.txt")),o.invite);
                    else MessageBox.Show("Go Nuts is already open for this profile.","Go Nuts");
                    return 0;
                }
                return Play(o);
            }
        } catch(Exception e) {
            if (o!=null && Directory.Exists(o.profile)) {
                try { File.WriteAllText(Path.Combine(o.profile,"launcher-error.txt"),e.ToString(),Utf8); } catch(IOException) {}
            }
            MessageBox.Show(e.Message,"Go Nuts",MessageBoxButtons.OK,MessageBoxIcon.Error); return 1;
        }
    }
    static int Play(Options o) {
        const string game=@"runtime\SquirrelGame\Binaries\Win64\SquirrelGame-Win64-Shipping.exe";
        foreach(string needed in new[]{game,@"network\ForestRoom.exe",@"ui\WinterHud.exe",@"ui\Branch.exe",@"platform\Accounts.exe",
            @"runtime\SquirrelGame\Binaries\Win64\ue4ss\Mods\GoNuts\Scripts\main.lua"})
            if(!File.Exists(Path.Combine(Root,needed)))throw new FileNotFoundException("Extract the complete Windows release. Missing "+needed);
        string session=Path.Combine(o.profile,"Rooms",Guid.NewGuid().ToString("N")), pid=Process.GetCurrentProcess().Id.ToString();
        Directory.CreateDirectory(session);
        string current=Path.Combine(o.profile,"current-session.txt");
        File.WriteAllText(current,session,Utf8);
        var common=new[]{"--session",session,"--parent",pid};
        Process room=null,branch=null,accounts=null,player=null,hud=null;
        try {
            room=Start(@"network\ForestRoom.exe",common.Concat(o.room),null,false);
            accounts=Start(@"platform\Accounts.exe",new[]{Root,session,o.channel,pid},o.exchange==null?null:
                new Dictionary<string,string>{{"GO_NUTS_EPIC_EXCHANGE",o.exchange}},true);
            branch=Start(@"ui\Branch.exe",common,null,false);
            if(o.invite!=null)JoinInvite(session,o.invite);
            while(!room.HasExited && !branch.HasExited) {
                string phase=Phase(session);
                if(phase=="lobby" || phase=="title") {
                    if(player!=null) {
                        Stop(ref hud); Stop(ref player);
                        Discard(Path.Combine(session,"game.pid")); Discard(Path.Combine(session,"pawn.tsv"));
                    }
                } else if(player==null && (phase=="loading" || phase=="playing")) {
                    string settings=Path.Combine(o.profile,@"Saved\Config\Windows\GameUserSettings.ini");
                    bool first=!File.Exists(settings);
                    if(first) {
                        Directory.CreateDirectory(Path.GetDirectoryName(settings));
                        File.WriteAllText(settings,"[/Script/SquirrelGame.SquirrelGameUserSettings]\r\nVersion=5\r\nFullscreenMode=1\r\nLastConfirmedFullscreenMode=1\r\nPreferredFullscreenMode=1\r\n",Utf8);
                    }
                    player=Start(game,new[]{"-nosteam","-UserDir="+o.profile},new Dictionary<string,string>{
                        {"GO_NUTS_SESSION",session},{"GO_NUTS_PIXEL_SCALE",o.scale.ToString()},{"GO_NUTS_BORDERLESS",first?"1":"0"}},false);
                    File.WriteAllText(Path.Combine(session,"game.pid"),player.Id.ToString(),Utf8);
                    hud=Start(@"ui\WinterHud.exe",new[]{"--pid",player.Id.ToString(),"--session",session},null,false);
                } else if(player!=null && player.HasExited && phase!="post") return player.ExitCode;
                Thread.Sleep(100);
            }
            if(room.HasExited && room.ExitCode!=0) {
                string error=Path.Combine(session,"room-error.txt");
                throw new InvalidOperationException(File.Exists(error)?File.ReadAllText(error):"The room service could not start. Check the launch options.");
            }
            return 0;
        } finally {
            Stop(ref room); Stop(ref hud); Stop(ref player); Stop(ref branch);
            if(accounts!=null && !accounts.HasExited) {
                try { File.WriteAllText(Path.Combine(session,"platform-stop.req"),"",Utf8); } catch(IOException) {}
                accounts.WaitForExit(600);
            }
            Stop(ref accounts); Discard(current);
            // Room links are private. Remove only the disposable IPC directory created by this process.
            try {
                foreach(string file in Directory.GetFiles(session)) Discard(file);
                Directory.Delete(session,false);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
}
