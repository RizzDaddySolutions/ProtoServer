using System.Collections;
using Avalonia;
using Avalonia.Controls;

namespace ProtoServer.App;

/// <summary>
/// Mirrors a <see cref="DataGrid"/>'s multi-selection (Shift/Ctrl/Cmd-click) into a view model list,
/// since <c>DataGrid.SelectedItems</c> can't be bound directly. The list is replaced on every selection change.
/// </summary>
public static class SelectedItemsBehavior
{
    public static readonly AttachedProperty<IList?> SelectedItemsProperty =
        AvaloniaProperty.RegisterAttached<DataGrid, IList?>("SelectedItems", typeof(SelectedItemsBehavior));

    public static IList? GetSelectedItems(DataGrid grid) => grid.GetValue(SelectedItemsProperty);
    public static void SetSelectedItems(DataGrid grid, IList? value) => grid.SetValue(SelectedItemsProperty, value);

    static SelectedItemsBehavior()
    {
        SelectedItemsProperty.Changed.AddClassHandler<DataGrid>((grid, e) =>
        {
            grid.SelectionChanged -= OnSelectionChanged;
            if (e.NewValue is IList)
            {
                grid.SelectionChanged += OnSelectionChanged;
                Sync(grid);
            }
        });
    }

    private static void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid) Sync(grid);
    }

    private static void Sync(DataGrid grid)
    {
        if (GetSelectedItems(grid) is not { } target) return;
        var current = grid.SelectedItems.Cast<object>().ToList();
        if (target.Count == current.Count && current.All(target.Contains)) return;
        target.Clear();
        foreach (var item in current) target.Add(item);
    }
}
