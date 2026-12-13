namespace ProtoServer.Core;

/// <summary>
/// Environment variables and folders that carry the product name. The product used to be called RizzServer, so the old
/// <c>RIZZSERVER_*</c> variables and the old data folder are still honoured: existing services, unit files and scripts keep working.
/// </summary>
public static class ProductEnvironment
{
    public const string Prefix = "PROTOSERVER_";
    public const string LegacyPrefix = "RIZZSERVER_";
    public const string FolderName = "ProtoServer";
    public const string LegacyFolderName = "RizzServer";

    /// <summary>Reads <c>PROTOSERVER_&lt;name&gt;</c>, falling back to <c>RIZZSERVER_&lt;name&gt;</c>. Empty values count as unset.</summary>
    public static string? Get(string name) =>
        Environment.GetEnvironmentVariable(Prefix + name) is { Length: > 0 } value ? value
        : Environment.GetEnvironmentVariable(LegacyPrefix + name) is { Length: > 0 } legacy ? legacy
        : null;

    /// <summary>
    /// The default per-user data folder. When it doesn't exist yet but the pre-rename RizzServer folder does, the old folder is
    /// copied (not moved, so an older build can still be started) and the new one is used from then on.
    /// </summary>
    public static string DefaultDataDirectory()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var current = Path.Combine(appData, FolderName);
        var legacy = Path.Combine(appData, LegacyFolderName);
        MigrateFolder(legacy, current);
        return current;
    }

    /// <summary>Copies <paramref name="from"/> to <paramref name="to"/> once, when only the old folder exists.</summary>
    public static bool MigrateFolder(string from, string to)
    {
        try
        {
            if (Directory.Exists(to) || !Directory.Exists(from)) return false;
            var staging = to + ".migrating";
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            CopyTree(new DirectoryInfo(from), Directory.CreateDirectory(staging));
            Directory.Move(staging, to);
            return true;
        }
        catch (Exception)
        {
            // Never block start-up on the migration; the app starts with an empty folder and the old one stays intact.
            return false;
        }
    }

    private static void CopyTree(DirectoryInfo source, DirectoryInfo target)
    {
        foreach (var file in source.GetFiles())
        {
            var copy = file.CopyTo(Path.Combine(target.FullName, file.Name), overwrite: true);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(copy.FullName, File.GetUnixFileMode(file.FullName));
        }
        foreach (var dir in source.GetDirectories())
            CopyTree(dir, target.CreateSubdirectory(dir.Name));
    }
}
