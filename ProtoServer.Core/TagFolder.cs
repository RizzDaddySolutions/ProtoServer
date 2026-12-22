namespace ProtoServer.Core;

/// <summary>
/// A folder of a device's tags, derived from the tag names: "/" and "." separate the levels, so "HS396-1A.DC1.PV_D.CV" is the
/// tag CV in the folder HS396-1A ▸ DC1 ▸ PV_D. Nothing is stored: the tags stay a flat list with their full names.
/// </summary>
public sealed class TagFolder
{
    private static readonly char[] Separators = ['/', '.'];

    private readonly SortedDictionary<string, TagFolder> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TagConfig> _tags = new();

    private TagFolder(string name, int depth)
    {
        Name = name;
        Depth = depth;
    }

    public string Name { get; }

    /// <summary>Number of levels below the device: 1 for a top-level folder.</summary>
    public int Depth { get; }

    /// <summary>The folders in this one, by name.</summary>
    public IReadOnlyCollection<TagFolder> Folders => _folders.Values;

    /// <summary>The tags directly in this folder, in the device's order.</summary>
    public IReadOnlyList<TagConfig> Tags => _tags;

    /// <summary>Every tag in this folder and the folders below it: its own first, then folder by folder.</summary>
    public IEnumerable<TagConfig> AllTags
    {
        get
        {
            var pending = new Stack<TagFolder>([this]);
            while (pending.TryPop(out var folder))
            {
                foreach (var t in folder._tags) yield return t;
                foreach (var f in folder._folders.Values.Reverse()) pending.Push(f);
            }
        }
    }

    /// <summary>Sorts tags into folders. The result stands for the device itself; tags without a separator are directly in it.</summary>
    public static TagFolder Build(IEnumerable<TagConfig> tags)
    {
        var root = new TagFolder("", 0);
        foreach (var tag in tags)
        {
            var folder = root;
            var levels = Split(tag.Name);
            for (var i = 0; i < levels.Length - 1; i++)
            {
                if (!folder._folders.TryGetValue(levels[i], out var next))
                    folder._folders.Add(levels[i], next = new TagFolder(levels[i], i + 1));
                folder = next;
            }
            folder._tags.Add(tag);
        }
        return root;
    }

    /// <summary>The levels of a tag name, the tag itself last. Empty levels ("a//b", a leading "/") are ignored.</summary>
    public static string[] Split(string name) =>
        name.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Length of the part of a tag name that names its first <paramref name="depth"/> folders, separators included:
    /// "A.B/C" at depth 1 is 2 ("A.").
    /// </summary>
    public static int PrefixLength(string name, int depth)
    {
        var i = 0;
        for (var level = 0; level < depth; level++)
        {
            i = SkipSeparators(name, i);
            while (i < name.Length && !IsSeparator(name[i])) i++;
        }
        return depth == 0 ? 0 : SkipSeparators(name, i);
    }

    private static int SkipSeparators(string name, int i)
    {
        // White space between separators is an empty level too.
        while (i < name.Length && (IsSeparator(name[i]) || char.IsWhiteSpace(name[i]))) i++;
        return i;
    }

    private static bool IsSeparator(char c) => c is '/' or '.';
}
