using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProtoServer.Core;

namespace ProtoServer.App.ViewModels;

/// <summary>A tag as listed on a folder's page: its name is shown and edited without the folder's own path.</summary>
public sealed class TagRow : ObservableObject
{
    private readonly int _depth;

    public TagRow(TagConfig tag, int depth)
    {
        Tag = tag;
        _depth = depth;
        tag.PropertyChanged += OnTagChanged;
    }

    public TagConfig Tag { get; }

    public string Name
    {
        get => Tag.Name[TagFolder.PrefixLength(Tag.Name, _depth)..];
        set
        {
            // A blank name would leave only the folder's path.
            if (string.IsNullOrWhiteSpace(value)) { OnPropertyChanged(); return; }
            Tag.Name = Tag.Name[..TagFolder.PrefixLength(Tag.Name, _depth)] + value.Trim();
        }
    }

    public void Detach() => Tag.PropertyChanged -= OnTagChanged;

    private void OnTagChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TagConfig.Name)) OnPropertyChanged(nameof(Name));
    }
}

/// <summary>
/// A folder of tags below a device in the project tree (see <see cref="TagFolder"/>). Its page lists every tag in it and in the
/// folders below it.
/// </summary>
public sealed partial class TagFolderNode : NavNode
{
    private TagFolder _folder;
    private bool _shown;

    public TagFolderNode(DeviceNode device, NavNode parent, TagFolder folder) : base(folder.Name, Res("FolderIcon"))
    {
        Device = device;
        Parent = parent;
        _folder = folder;
        IsExpanded = false;
        SelectedRows.CollectionChanged += (_, _) => RemoveTagCommand.NotifyCanExecuteChanged();
        Sync(this, device, folder);
    }

    public DeviceNode Device { get; }

    /// <summary>The device, or the folder this one is in.</summary>
    public NavNode Parent { get; }

    /// <summary>The path below the device, e.g. "HS396-1A ▸ DC1".</summary>
    public string PathText => Parent is TagFolderNode p ? $"{p.PathText} ▸ {Title}" : Title;

    public string Header => $"Tag Folder — {Device.ChannelName}.{Device.Title} ▸ {PathText}";
    public string CountText => Rows.Count == 1 ? "1 tag" : $"{Rows.Count} tags";

    /// <summary>The tags on the page; filled when the folder is first selected.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    private IReadOnlyList<TagRow> _rows = [];

    /// <summary>All rows selected in the grid (Shift/Ctrl/Cmd-click), kept in sync by <see cref="SelectedItemsBehavior"/>.</summary>
    public ObservableCollection<TagRow> SelectedRows { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveTagCommand), nameof(CopyAddressCommand))]
    private TagRow? _selectedRow;

    /// <summary>Called when the folder is selected in the tree: lists its tags.</summary>
    public void Show()
    {
        _shown = true;
        OnPropertyChanged(nameof(Header));   // the channel or device may have been renamed
        SyncRows();
    }

    private void SyncRows()
    {
        if (!_shown) return;
        var tags = _folder.AllTags.ToList();
        if (tags.Count == Rows.Count && tags.Zip(Rows).All(p => ReferenceEquals(p.First, p.Second.Tag))) return;
        var old = Rows.ToDictionary(r => r.Tag);
        var selected = SelectedRow?.Tag;
        var rows = tags.Select(t => old.Remove(t, out var row) ? row : new TagRow(t, _folder.Depth)).ToList();
        foreach (var gone in old.Values) gone.Detach();
        Rows = rows;
        SelectedRow = rows.FirstOrDefault(r => r.Tag == selected);
    }

    /// <summary>
    /// Makes a node's folder children match <paramref name="folder"/>, keeping the nodes that are still there (and with them
    /// what is expanded and selected).
    /// </summary>
    internal static void Sync(NavNode node, DeviceNode device, TagFolder folder)
    {
        var existing = node.Children.OfType<TagFolderNode>().ToDictionary(n => n.Title, StringComparer.OrdinalIgnoreCase);
        var keep = folder.Folders.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gone in existing.Values.Where(n => !keep.Contains(n.Title)))
        {
            gone.Detach();
            node.Children.Remove(gone);
        }
        var i = 0;
        foreach (var f in folder.Folders)
        {
            if (existing.TryGetValue(f.Name, out var child))
            {
                child._folder = f;
                Sync(child, device, f);
                child.SyncRows();
            }
            else node.Children.Insert(i, new TagFolderNode(device, node, f));
            i++;
        }
    }

    public override void Detach()
    {
        foreach (var child in Children) child.Detach();
        foreach (var row in Rows) row.Detach();
        base.Detach();
    }

    protected override IEnumerable<MenuEntry> CreateMenu()
    {
        yield return Item("New Tag", () => AddTagCommand.Execute(null), () => Editable);
        yield return Sep();
        yield return ItemAsync("Delete Folder", DeleteFolderAsync, () => Editable);
    }

    /// <summary>Adds a tag to this folder and selects it.</summary>
    [RelayCommand]
    private void AddTag()
    {
        // Named like the tags that are here already, so "/" stays "/".
        var sample = _folder.AllTags.First().Name;
        var prefix = sample[..TagFolder.PrefixLength(sample, _folder.Depth)];
        var tag = Device.NewTag(prefix);
        Device.SyncFolders();
        SelectedRow = Rows.FirstOrDefault(r => r.Tag == tag);
    }

    /// <summary>Deletes every selected tag; more than one asks once for confirmation.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedRows))]
    private async Task RemoveTagAsync()
    {
        var doomed = TagSelection.Targets(SelectedRows.Select(r => r.Tag), SelectedRow?.Tag);
        if (doomed.Count == 0) return;
        if (doomed.Count > 1 && Host is not null && !await Host.ConfirmAsync($"Delete {doomed.Count} tags from '{Title}'?")) return;
        var rest = Rows.Select(r => r.Tag).ToList();
        var next = TagSelection.Remove(rest, doomed);
        Device.RemoveTags(doomed);
        SelectedRow = Rows.FirstOrDefault(r => r.Tag == next);
    }

    private async Task DeleteFolderAsync()
    {
        var doomed = _folder.AllTags.ToList();
        if (Host is not null && !await Host.ConfirmAsync($"Delete folder '{PathText}' and its {doomed.Count} tag(s)?")) return;
        Device.RemoveTags(doomed);
    }

    [RelayCommand(CanExecute = nameof(HasSelectedRow))]
    private async Task CopyAddressAsync()
    {
        if (SelectedRow is not null && FileService.CopyText is { } copy) await copy(SelectedRow.Tag.Address);
    }

    private bool HasSelectedRow() => SelectedRow is not null;
    private bool HasSelectedRows() => SelectedRow is not null || SelectedRows.Count > 0;
}
