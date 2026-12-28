using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Radiata.TestHarness;

/// <summary><c>UnpackedFileHold</c> against a scratch folder: a held DLL refuses deletion, still loads, and is
/// deletable once released; the exe's own folder is never picked. The harness is a multi-file build, so the
/// single-file path itself is only provable on a published exe (docs/BUILD-RELEASE.md).</summary>
internal static class T_UnpackedHold
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibraryW(string path);
    [DllImport("kernel32")] private static extern bool FreeLibrary(IntPtr module);

    public static void Run()
    {
        H.Group("Unpacked native files are held against temp cleanup");
        var type = H.AppType("UnpackedFileHold");
        if (type is null) { H.Fail("UnpackedFileHold exists", "type not found"); return; }

        string root = Path.Combine(Path.GetTempPath(), "radiata-hold-" + Guid.NewGuid().ToString("N"));
        string exeDir = Path.Combine(root, "exe"), unpack = Path.Combine(root, "unpack");
        Directory.CreateDirectory(exeDir);
        Directory.CreateDirectory(Path.Combine(unpack, "drivers"));
        string dll = Path.Combine(unpack, "late.dll"), nested = Path.Combine(unpack, "drivers", "setup.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), dll);
        File.WriteAllText(nested, "x");
        var held = new List<FileStream>();
        H.Try("hold a scratch unpack folder", () =>
        {
            var folders = (List<string>)H.InvokeStatic(type, "UnpackFolders",
                string.Join(';', exeDir + "\\", unpack + "\\", unpack, Path.Combine(root, "missing")), exeDir);
            H.Check("only the unpack folder is picked, once", folders.Count == 1 && folders[0] == unpack, string.Join(" | ", folders));

            H.Check("an unheld file can be deleted (the defect's precondition)", CanDelete(Copy(dll, "free.dll")));
            int failed = (int)H.InvokeStatic(type, "HoldFolder", unpack, held);
            H.Check("every file is held, subfolders included", failed == 0 && held.Count == 2, $"held {held.Count}, failed {failed}");
            H.Check("a held DLL refuses deletion", !CanDelete(dll));
            H.Check("a held nested file refuses deletion", !CanDelete(nested));
            IntPtr module = LoadLibraryW(dll);
            H.Check("a held DLL still loads", module != IntPtr.Zero, $"error {Marshal.GetLastWin32Error()}");
            if (module != IntPtr.Zero) FreeLibrary(module);
        });
        foreach (var f in held) f.Dispose();
        H.Check("a released DLL can be deleted", CanDelete(dll));
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    private static string Copy(string from, string name)
    {
        string to = Path.Combine(Path.GetDirectoryName(from), name);
        File.Copy(from, to);
        return to;
    }

    private static bool CanDelete(string path)
    {
        try { File.Delete(path); return !File.Exists(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
