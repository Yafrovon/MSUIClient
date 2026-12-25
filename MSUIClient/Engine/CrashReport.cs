using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MSUIClient.Engine;

/// <summary>
/// The file a crash leaves behind: Diagnostics/crash-&lt;time&gt;.txt next to the exe, holding the build,
/// the exception and the last console lines. It is written on this machine and sent nowhere. The
/// account name, the password and anything shaped like a session key are taken out first.
/// </summary>
public static partial class CrashReport
{
    private const int LogLines = 80;
    private const int MostPerRun = 5;
    private static readonly object Gate = new();
    private static readonly List<Exception> Written = [];

    /// <summary>The live console log, once it is open.</summary>
    public static string? ConsoleLogPath { get; set; }

    /// <summary>Words that must not reach a report. Asked for only while one is being written, so
    /// this class never keeps a password.</summary>
    public static Func<IEnumerable<string?>>? Secrets { get; set; }

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write(e.ExceptionObject as Exception, "unhandled exception");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            if (e.Exception.Flatten().InnerExceptions.Any(x => x is not OperationCanceledException))
                Write(e.Exception, "background task");
        };
    }

    /// <summary>Write one report and print its path. Never throws: the crash itself is the news.</summary>
    public static string? Write(Exception? exception, string kind, string? directory = null)
    {
        try
        {
            lock (Gate)
            {
                if (exception is null || Written.Count >= MostPerRun ||
                    Written.Any(x => ReferenceEquals(x, exception))) return null;
                Written.Add(exception);
                directory ??= Path.Combine(AppContext.BaseDirectory, "Diagnostics");
                Directory.CreateDirectory(directory);
                DateTime now = DateTime.Now;
                string stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string path = Path.Combine(directory, $"crash-{stamp}.txt");
                for (int n = 2; File.Exists(path); n++)
                    path = Path.Combine(directory, $"crash-{stamp}-{n}.txt");
                File.WriteAllText(path, Compose(exception, kind, now, ClientWindow.BuildStamp,
                    LastLines(ConsoleLogPath), Secrets?.Invoke() ?? []));
                Console.Error.WriteLine($"[crash] report written to {path}");
                return path;
            }
        }
        catch
        {
            return null;
        }
    }

    public static string Compose(Exception exception, string kind, DateTime when, string build,
        IEnumerable<string> consoleLines, IEnumerable<string?> secrets)
    {
        var text = new StringBuilder();
        text.AppendLine($"MSUIClient crash report ({kind})");
        text.AppendLine($"time   {when.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
        text.AppendLine($"build  {build}");
        text.AppendLine($"system {Environment.OSVersion}, .NET {Environment.Version}");
        text.AppendLine().AppendLine(exception.ToString()).AppendLine();
        text.AppendLine("Last console lines:");
        foreach (string line in consoleLines) text.AppendLine(line);
        return Scrub(text.ToString(), secrets);
    }

    public static string Scrub(string text, IEnumerable<string?> secrets)
    {
        // The folder path names the Windows user.
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 3) text = text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        foreach (string secret in secrets.OfType<string>().Select(s => s.Trim()).Where(s => s.Length > 0)
                     .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(s => s.Length))
            text = text.Replace(secret, "<hidden>", StringComparison.OrdinalIgnoreCase);
        return KeyShaped().Replace(text, "<hidden>");
    }

    /// <summary>Sixteen or more bytes written as hex, run together or split by dashes or spaces.</summary>
    [GeneratedRegex(@"(?<![0-9A-Fa-f])(?:[0-9A-Fa-f]{2}[- ]?){15,}[0-9A-Fa-f]{2}(?![0-9A-Fa-f])")]
    private static partial Regex KeyShaped();

    private static IEnumerable<string> LastLines(string? path)
    {
        if (path is null) return [];
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var last = new Queue<string>();
            while (reader.ReadLine() is { } line)
            {
                last.Enqueue(line);
                if (last.Count > LogLines) last.Dequeue();
            }
            return last;
        }
        catch (IOException)
        {
            return [];
        }
    }
}
