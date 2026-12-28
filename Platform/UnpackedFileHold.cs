using System.IO;

namespace ControllerWheel;

/// <summary>Keeps the native files the single-file exe unpacks at launch on disk for the life of the process.
/// The runtime unpacks them under <c>%TEMP%\.net\Radiata\</c> and only checks they exist at launch. Windows'
/// temp cleanup deletes any that no process has open, and several are loaded on first use (WPF's pen/touch
/// DLL loads when a touch device appears, a Remote Desktop reconnect included), so an unheld file can be
/// gone by the time it is needed and the load throws DllNotFoundException. An open handle without
/// FILE_SHARE_DELETE refuses the delete and still lets the loader map the file.
/// See docs/BUILD-RELEASE.md ▸ Unpacked native files.</summary>
internal static class UnpackedFileHold
{
    // Static so the handles are never finalized: closing one makes its file deletable again.
    private static readonly List<FileStream> Held = [];

    /// <summary>What <see cref="Engage"/> did, for the startup trace (it runs before tracing exists).</summary>
    public static string Summary { get; private set; } = "not engaged";

    /// <summary>Holds every unpacked file. Runs first in OnStartup, before the command-line modes, so the
    /// long-lived watchdog process is covered too. Never throws; a no-op for a multi-file build.</summary>
    public static void Engage()
    {
        try
        {
#pragma warning disable IL3000 // the empty Location of a bundled assembly is the test itself
            if (typeof(UnpackedFileHold).Assembly.Location.Length > 0)
            {
                Summary = "multi-file build, nothing unpacked";
                return;
            }
#pragma warning restore IL3000
            int failed = 0;
            foreach (var folder in UnpackFolders(AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string,
                                                 AppContext.BaseDirectory))
                failed += HoldFolder(folder, Held);
            Summary = $"holding {Held.Count} unpacked file(s)" + (failed > 0 ? $", {failed} could not be held" : "");
        }
        catch (Exception ex) { Summary = $"failed: {ex.Message}"; }
    }

    /// <summary>The runtime's native search folders minus the exe's own folder, which leaves the unpack
    /// folder. The exe's folder must stay out: a held file there would block the updater replacing it.</summary>
    private static List<string> UnpackFolders(string? searchFolders, string exeFolder)
    {
        static string Normal(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        string exe = Normal(exeFolder);
        return (searchFolders ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normal)
            .Where(p => !p.Equals(exe, StringComparison.OrdinalIgnoreCase) && Directory.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Opens every file under <paramref name="folder"/> into <paramref name="held"/>; returns how
    /// many could not be opened.</summary>
    private static int HoldFolder(string folder, List<FileStream> held)
    {
        int failed = 0;
        foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            try { held.Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed++; }
        return failed;
    }
}
