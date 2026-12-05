using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class GoNuts
{
    private static string Quote(string path)
    {
        return "\"" + path + "\"";
    }

    private static int Number(string value, int minimum, int maximum, string name)
    {
        int parsed;
        if (!Int32.TryParse(value, out parsed) || parsed < minimum || parsed > maximum)
            throw new ArgumentException(name + " must be between " + minimum + " and " + maximum + ".");
        return parsed;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool ownsLock;
        using (Mutex instance = new Mutex(true, @"Local\GoNutsWinterRound", out ownsLock))
        {
            if (!ownsLock) { MessageBox.Show("Go Nuts is already running.", "Go Nuts"); return 1; }
            try { return Play(args); }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "Go Nuts", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }

    private static int Play(string[] args)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string gameDir = Path.Combine(root, @"runtime\SquirrelGame\Binaries\Win64");
        string game = Path.Combine(gameDir, "SquirrelGame-Win64-Shipping.exe");
        string overlay = Path.Combine(root, @"ui\WinterHud.exe");
        string log = Path.Combine(gameDir, @"ue4ss\UE4SS.log");
        string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "Go Nuts", "Winter Run");
        int seconds = 180, quota = 12;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length) throw new ArgumentException("Expected a value after " + args[i]);
            switch (args[i])
            {
                case "--seconds": seconds = Number(args[i+1], 5, 3600, "Round seconds"); break;
                case "--quota": quota = Number(args[i+1], 1, 100, "Nut quota"); break;
                case "--profile": profile = Path.GetFullPath(args[i+1]); break;
                default: throw new ArgumentException("Unknown option " + args[i]);
            }
        }
        if (!File.Exists(game) || !File.Exists(overlay) ||
            !File.Exists(Path.Combine(gameDir, @"ue4ss\Mods\GoNuts\Scripts\main.lua")))
            throw new FileNotFoundException("Extract the complete Go Nuts Windows release into one folder, then open GoNuts.exe.");
        Directory.CreateDirectory(profile);
        ProcessStartInfo start = new ProcessStartInfo(game);
        start.UseShellExecute = false;
        start.WorkingDirectory = gameDir;
        start.Arguments = "-nosteam -windowed -ResX=1280 -ResY=720 -UserDir=" + Quote(profile);
        start.EnvironmentVariables["GO_NUTS_SECONDS"] = seconds.ToString(CultureInfo.InvariantCulture);
        start.EnvironmentVariables["GO_NUTS_QUOTA"] = quota.ToString(CultureInfo.InvariantCulture);
        using (Process player = Process.Start(start))
        {
            ProcessStartInfo hud = new ProcessStartInfo(overlay);
            hud.UseShellExecute = false;
            hud.Arguments = "--pid " + player.Id.ToString(CultureInfo.InvariantCulture) + " --log " + Quote(log);
            using (Process overlayProcess = Process.Start(hud))
            {
                player.WaitForExit();
                // The HUD also watches the process so it exits if the launcher is closed.
                overlayProcess.WaitForExit(3000);
                return player.ExitCode;
            }
        }
    }
}
