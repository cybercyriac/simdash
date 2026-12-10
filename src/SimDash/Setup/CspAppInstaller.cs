using System.Reflection;
using System.Text.RegularExpressions;

namespace SimDash.Setup;

/// <summary>
/// La app de CSP «SimDash» va dentro del exe. Al arrancar se copia a assettocorsa\apps\lua\SimDash si
/// encuentra AC (Steam o "carpetaAC" en simdash.json); si no, se deja junto al exe para copiarla a mano.
/// </summary>
public static partial class CspAppInstaller
{
    public static void Run(SimDashConfig cfg, string exeDir)
    {
        var files = EmbeddedFiles();
        string? ac = FindAcFolder(cfg.AcFolder);
        if (ac is null)
        {
            string target = Path.Combine(exeDir, "app-csp", "SimDash");
            Write(files, target);
            Log.Warn($"No encuentro Assetto Corsa. Copia la carpeta «{target}» a «assettocorsa\\apps\\lua\\» o pon \"carpetaAC\" en simdash.json.");
            return;
        }

        string dest = Path.Combine(ac, "apps", "lua", "SimDash");
        try
        {
            bool changed = Write(files, dest);
            if (changed) Log.Ok($"App de CSP instalada/actualizada en {dest} (reinicia la sesión de AC si estaba abierta).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"No pude copiar la app de CSP a {dest}: {e.Message}");
        }
    }

    private static Dictionary<string, byte[]> EmbeddedFiles()
    {
        var asm = Assembly.GetExecutingAssembly();
        var files = new Dictionary<string, byte[]>();
        foreach (var name in asm.GetManifestResourceNames())
        {
            var norm = name.Replace('\\', '/');
            if (!norm.StartsWith("csp/", StringComparison.Ordinal)) continue;
            using var s = asm.GetManifestResourceStream(name)!;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            files[norm[4..]] = ms.ToArray();
        }
        return files;
    }

    private static bool Write(Dictionary<string, byte[]> files, string dir)
    {
        bool changed = false;
        foreach (var (rel, data) in files)
        {
            var path = Path.Combine(dir, rel);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(data)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
            changed = true;
        }
        return changed;
    }

    public static string? FindAcFolder(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return IsAcFolder(configured) ? configured : null;
        if (!OperatingSystem.IsWindows()) return null;

        var steamRoots = new List<string>();
        foreach (var (hive, key, value) in new[]
        {
            (Microsoft.Win32.Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
        })
        {
            using var k = hive.OpenSubKey(key);
            if (k?.GetValue(value) is string path && Directory.Exists(path)) steamRoots.Add(path);
        }

        var libraries = new List<string>(steamRoots);
        foreach (var root in steamRoots)
        {
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (Match m in LibraryPath().Matches(File.ReadAllText(vdf)))
                libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }

        return libraries
            .Select(lib => Path.Combine(lib, "steamapps", "common", "assettocorsa"))
            .FirstOrDefault(IsAcFolder);
    }

    private static bool IsAcFolder(string dir) =>
        File.Exists(Path.Combine(dir, "acs.exe")) || File.Exists(Path.Combine(dir, "AssettoCorsa.exe"));

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();
}
