// Diagnostic host only. Launch exclusively in a disposable copy of a Release build.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using ETS2_Local_Radio_server;

class SettingsHost
{
    static int Main(string[] args)
    {
        if (!File.Exists(".settings-test-only") || !File.Exists("web/settings/index.html")) return 2;
        int port;
        if (args.Length != 0)
        {
            if (!int.TryParse(args[0], out port) || port < 1 || port > 65535) return 2;
        }
        else
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        var server = new SimpleHTTPServer(Path.GetFullPath("web"), port, true);
        Console.WriteLine("TESTPORT " + port);
        try
        {
            // Simulate process detection without starting either game on the test machine.
            string game;
            while ((game=Console.ReadLine())!=null)
            {
                if (game=="ats" || game=="ets2" || game=="none")
                    ETS2_Local_Radio_server.Main.currentGame=game;
                else if (game=="restore-startup-favourites")
                    Favourites.Load(); // Use the same startup routine as the application.
                else break;
            }
        }
        finally { server.Stop(); }
        return 0;
    }
}
