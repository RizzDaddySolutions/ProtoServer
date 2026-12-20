namespace ProtoServer.App;

/// <summary>A file the user picked to open: its name (a full path on the desktop, the file name in a browser) and its contents.</summary>
public sealed record OpenedFile(string Name, byte[] Content);

/// <summary>Where the user chose to save: its name (a full path on the desktop, the file name in a browser) and how to write it.</summary>
public sealed record SaveTarget(string Name, Func<byte[], Task> WriteAsync);

/// <summary>
/// File pickers and message boxes for view models. The main view supplies the implementations,
/// which keeps the view models free of UI types (and testable). Files are read and written through the picker, not by
/// path, because in a browser there is no file system to open a path in.
/// </summary>
public static class FileService
{
    /// <summary>Title → the chosen file, read; null if cancelled.</summary>
    public static Func<string, Task<OpenedFile?>>? PickOpen { get; set; }

    /// <summary>(Title, suggested file name) → where to save, or null if cancelled.</summary>
    public static Func<string, string, Task<SaveTarget?>>? PickSave { get; set; }

    /// <summary>(Title, text) → shown until the user dismisses it.</summary>
    public static Func<string, string, Task>? Message { get; set; }

    /// <summary>Reads text from the system clipboard (null when it has none).</summary>
    public static Func<Task<string?>>? PasteText { get; set; }

    /// <summary>Puts text on the system clipboard.</summary>
    public static Func<string, Task>? CopyText { get; set; }
}
