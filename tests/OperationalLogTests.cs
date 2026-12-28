using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Run beside disposable copies of LocalRadioNG.exe and its dependencies.
internal static class OperationalLogTests
{
    private const BindingFlags Methods = BindingFlags.Static | BindingFlags.NonPublic;
    private const string Secret = "PRIVATE-NAME-XY";
    private static readonly Assembly Radio = Assembly.LoadFrom("LocalRadioNG.exe");
    private static readonly Type Logger = Radio.GetType("ETS2_Local_Radio_server.Log",true);
    private static readonly Type Event = Radio.GetType("ETS2_Local_Radio_server.LogEvent",true);
    private static readonly Type Level = Radio.GetType("ETS2_Local_Radio_server.LogLevel",true);
    private static readonly Type Player = Radio.GetType("ETS2_Local_Radio_server.LogPlayer",true);
    private static readonly MethodInfo Record = Logger.GetMethod("Record",Methods);
    private static readonly MethodInfo Flush = Logger.GetMethod("Flush",Methods);
    private static readonly string DirectoryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"logs");
    private static string NewestLog => Directory.GetFiles(DirectoryPath,"LocalRadioNG-*.log")
        .OrderByDescending(Path.GetFileName,StringComparer.Ordinal).First();
    private static string Recent => (string)Logger.GetMethod("ReadRecent",Methods).Invoke(null,null);

    private static void Main(string[] args)
    {
        if (!File.Exists(".logging-test-only")) throw new InvalidOperationException("Use a disposable test directory.");
        Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
        if(args.Length>0)
        {
            Write("StreamPlaying", operation: 100001);
            Flush.Invoke(null,null);
            Check(Recent.Contains("ApplicationStarted"),"Restart preserves previous log entries");
            Check(File.ReadAllText(NewestLog).Contains("operation=100001"),"Restart appends to the same file");
            return;
        }

        File.WriteAllText(DirectoryPath,"Temporarily unavailable");
        Write("ApplicationStarted");
        Flush.Invoke(null,null);
        File.Delete(DirectoryPath);
        string previous=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LocalRadioNG.log");
        File.WriteAllText(previous,"Legacy log line"+Environment.NewLine);
        Write("ApplicationStarted");
        Write("HttpRequestError", status:403, game:Secret,
            error:new IOException("C:\\Users\\"+Secret+"\\"+"log.txt https://example.invalid/?token="+Secret));
        Flush.Invoke(null,null);
        string prefix=File.ReadAllText(NewestLog);
        Check(Recent.Contains("Legacy log line") && !File.Exists(previous),"Existing logs move to the logs directory");
        Check(prefix.Contains("LogEntriesSkipped"),"A write failure is reported when the folder becomes writable again");
        Check(prefix.Contains("http=403") && prefix.Contains("hresult=0x") && !prefix.Contains(Secret),
            "An HTTP code and HRESULT survive while the exception and unapproved game text are omitted");
        Check(!prefix.Contains("token=") && !prefix.Contains("example.invalid"),"Paths, addresses and tokens are omitted");

        // Simulate typed events from both players, including deliberately hostile
        // text fields. Only the public record referenced by the ID may reach disk.
        var engine=Radio.GetType("ETS2_Local_Radio_server.NativeRadio",true).GetMethod("RecordStreamEvent",Methods);
        var parse=engine.GetParameters()[0].ParameterType.GetMethod("Parse",new[]{typeof(string)});
        void Send(string value, string player="WebView2")
        {
            engine.Invoke(null,new object[]{parse.Invoke(null,new object[]{value}),Enum.Parse(Player,player)});
        }
        Send("{phase:'playing',game:'ats',stationRef:327765781,index:2,requestId:72,ready:4,network:2}");
        Send("{phase:'error',game:'ats',stationRef:327765781,index:2,requestId:73,code:2,http:403,elapsedMs:181,ready:0,network:3,url:'http://example.invalid/?token="+Secret+"'}");
        Send("{phase:'error',game:'ets2',stationRef:327765781,index:99,code:3,station:'"+Secret+"',place:'"+Secret+"'}");
        Send("{phase:'script-error',game:'ats',file:1,line:117,column:36,message:'"+Secret+"'}");
        Send("{phase:'catalogue-error',game:'ets2',file:6,http:503}");
        Send("{phase:'selected',game:'ets2',stationRef:357758087,index:0}");
        Flush.Invoke(null,null);
        Send("{phase:'reception-level',game:'ats',stationRef:327765781,index:2,bars:0,simulation:1,program:5,noise:285}","Map");
        Send("{phase:'reception-level',game:'ats',bars:6,simulation:2,program:9999,noise:-1}","Map");
        Write("UpdateError", error:new IOException(Secret,new System.Net.WebException(Secret,
            System.Net.WebExceptionStatus.SecureChannelFailure)));
        Flush.Invoke(null,null);
        var events=File.ReadAllLines(NewestLog);
        Check(events.Any(v=>v.Contains("player=Map") && v.Contains("DANCE 89.5") &&
            v.Contains("simulation=1 bars=0 program_permille=5 static_permille=285")),"Map receiver levels");
        Check(!events.Any(v=>v.Contains("bars=6") || v.Contains("program_permille=9999")),"Reject invalid levels");
        Check(events.Any(v=>v.Contains("network_status=SecureChannelFailure")),"Nested TLS status");
        var good=events.Single(v=>v.Contains("operation=72"));
        var bad=events.Single(v=>v.Contains("operation=73"));
        Check(good.Contains("DANCE 89.5") && good.Contains("Seattle, WA") && !good.Contains("url="),"Public identity without an address on success");
        Check(bad.Contains("http=403") && bad.Contains("url=http") && bad.Contains("media=network") &&
            bad.Contains("index=2") && bad.Contains("ready=0 network=3") && !bad.Contains("?"),"Public error URL and media state");
        Check(events.Any(v=>v.Contains("index=99") && v.Contains("url=[redacted]") && !v.Contains("Seattle")),"Unverified identity suppressed");
        Check(events.Any(v=>v.Contains("file=main.js line=117 column=36")) && events.Any(v=>v.Contains("file=stations-europe.js") && v.Contains("http=503")),"Script and data diagnostics");
        Check(events.Any(v=>v.Contains("Christmas Channel") && v.Contains("Winterland")),"European catalogue");
        Check(!Recent.Contains(Secret) && !Recent.Contains("example.invalid"),"No user strings in event viewer");
        Console.WriteLine("OK public station references, game mismatch, script locations and private URL rejection");

        for(int batch=0;batch<160;batch++)
        {
            Parallel.For(0,512,number=>Write("StreamPlaying", operation:batch*512+number+1));
            Flush.Invoke(null,null);
        }
        Write("ApplicationStarted");
        Flush.Invoke(null,null);
        var files=Directory.GetFiles(DirectoryPath,"LocalRadioNG-*.log");
        Check(files.Length==10,"Rotation retains the ten newest dated log files");
        var format = new Regex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z \[(INFO|WARNING|ERROR)\] [A-Za-z]+ .+$");
        foreach (string file in files)
        {
            Check(Regex.IsMatch(Path.GetFileName(file),@"^LocalRadioNG-\d{8}-\d{9}\.log$"),"Log filenames contain date and time");
            Check(new FileInfo(file).Length<=1024*1024,"Each log is at most 1 MiB");
            var lines=File.ReadAllLines(file);
            Check(lines.Length>0 && lines.All(line=>format.IsMatch(line)&&!line.Contains(Secret)),"All entries are complete and UTC formatted");
        }
        Check(File.ReadAllText(NewestLog).Contains("operation=81920"),"The current file retains the newest batch");
        string recent=(string)Logger.GetMethod("ReadRecent",Methods).Invoke(null,null);
        Check(recent.Contains("operation=81920") && recent.Length<=64*1024,"The event view reads a bounded tail");
        Console.WriteLine("OK rotation, concurrent writers, UTC English text, privacy, and recovery after an unavailable log path");
    }

    private static void Write(string entry,int? status=null,string game="ats",int? operation=null,Exception error=null)
    {
        Record.Invoke(null,new object[]{Enum.Parse(Event,entry),Enum.Parse(Level,error==null?"Info":"Warning"),
            status,null,20L,game,Enum.Parse(Player,"WebView2"),operation,error,null});
    }

    private static void Check(bool success,string detail)
    {
        if(!success)throw new InvalidOperationException(detail);
    }
}
