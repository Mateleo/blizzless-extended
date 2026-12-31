// Checks that CascStorage's mirror of CascLib's CASC_FIND_DATA has the layout the native library
// actually uses. On Linux this compiles tests/CascStructOffsets/casc_offsets.c against CascLib's own
// headers and compares offsetof()/sizeof with what .NET computes - the 2.8.0 Linux port had a heap
// overrun because the C library's MAX_PATH is 1024 while the C# side assumed Windows' 260.
using System.Diagnostics;
using System.Runtime.InteropServices;
using DiIiS_NA.Core.MPQ;

var failures = 0;

void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? ": " + detail : "")}");
    if (!ok) failures++;
}

var win = CascStorage.FindDataLayout(windows: true);
Check("windows MAX_PATH", win.MaxPath == 260, win.MaxPath.ToString());
Check("windows FileSize offset", win.FileSizeOffset == 304, win.FileSizeOffset.ToString());
Check("windows struct size", win.Size == 344, win.Size.ToString());

var unix = CascStorage.FindDataLayout(windows: false);
Check("unix MAX_PATH", unix.MaxPath == 1024, unix.MaxPath.ToString());

var repo = FindRepoRoot();
var source = Path.Combine(repo, "tests", "CascStructOffsets", "casc_offsets.c");
var headerDir = Path.Combine(repo, "external", "CascLib", "src");
if (OperatingSystem.IsLinux() || (File.Exists(source) && Directory.Exists(headerDir)))
{
    if (!File.Exists(Path.Combine(headerDir, "CascLib.h")))
        throw new FileNotFoundException("Missing CascLib headers. Run git submodule update --init external/CascLib.");

    var temp = Directory.CreateTempSubdirectory("casc-offsets-");
    try
    {
        var binary = Path.Combine(temp.FullName, "casc_offsets");
        var cc = new ProcessStartInfo("cc") { ArgumentList = { "-I", headerDir, source, "-o", binary } };
        using var compile = Process.Start(cc)!;
        compile.WaitForExit();
        if (compile.ExitCode != 0)
            throw new Exception($"Could not compile {source} (cc exited {compile.ExitCode})");

        using var offsets = Process.Start(new ProcessStartInfo(binary) { RedirectStandardOutput = true })!;
        var output = offsets.StandardOutput.ReadToEnd();
        offsets.WaitForExit();
        if (offsets.ExitCode != 0)
            throw new Exception($"CascLib layout probe exited {offsets.ExitCode}");
        var values = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('='))
            .ToDictionary(pair => pair[0], pair => pair[1]);

        var nativeMaxPath = int.Parse(values["MAX_PATH"]);
        var nativeSize = int.Parse(values["sizeof"]);
        var nativeFileSize = int.Parse(values["FileSize"]);
        Check("C MAX_PATH matches", nativeMaxPath == (OperatingSystem.IsWindows() ? win.MaxPath : unix.MaxPath),
            nativeMaxPath.ToString());
        Check("C sizeof matches", nativeSize == (OperatingSystem.IsWindows() ? win.Size : unix.Size),
            $"{nativeSize} vs {(OperatingSystem.IsWindows() ? win.Size : unix.Size)}");
        Check("C FileSize offset matches",
            nativeFileSize == (OperatingSystem.IsWindows() ? win.FileSizeOffset : unix.FileSizeOffset),
            $"{nativeFileSize} vs {(OperatingSystem.IsWindows() ? win.FileSizeOffset : unix.FileSizeOffset)}");
    }
    catch (Exception ex)
    {
        Check("CascLib native layout probe", false, ex.Message);
    }
    finally { temp.Delete(true); }
}

IndexChecks.Run(Check);

Console.WriteLine(failures == 0 ? "all CascLib layout and archive index checks passed" : $"{failures} failure(s)");
return failures == 0 ? 0 : 1;

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "external", "CascLib")))
        dir = dir.Parent;
    return dir?.FullName ?? throw new DirectoryNotFoundException("could not find the repository root");
}
