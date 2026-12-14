using ProtoServer.Core;

namespace ProtoServer.App.ViewModels;

/// <summary>Helpers for deleting several selected tags from a tag list at once.</summary>
public static class TagSelection
{
    /// <summary>The tags a delete acts on: the multi-selection, or the single selected tag when there is none.</summary>
    public static List<TagConfig> Targets(IEnumerable<TagConfig> selected, TagConfig? current)
    {
        var list = selected.Distinct().ToList();
        if (list.Count == 0 && current is not null) list.Add(current);
        return list;
    }

    /// <summary>
    /// Removes <paramref name="doomed"/> from <paramref name="tags"/> and returns the tag to select next:
    /// the first survivor at or after the first removed row, else the last remaining tag, else null.
    /// </summary>
    public static TagConfig? Remove(IList<TagConfig> tags, IReadOnlyCollection<TagConfig> doomed)
    {
        var set = doomed.ToHashSet();
        var first = -1;
        for (var i = 0; i < tags.Count; i++)
            if (set.Contains(tags[i])) { first = i; break; }
        if (first < 0) return null;

        TagConfig? next = null;
        for (var i = first; i < tags.Count && next is null; i++)
            if (!set.Contains(tags[i])) next = tags[i];

        for (var i = tags.Count - 1; i >= 0; i--)
            if (set.Contains(tags[i])) tags.RemoveAt(i);

        return next ?? (tags.Count > 0 ? tags[^1] : null);
    }
}
