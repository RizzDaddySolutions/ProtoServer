using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ProtoServer.App.Views;

/// <summary>
/// The content of a dialog or tool window. On the desktop it is shown in a <see cref="Window"/>; in a browser, where there
/// are no windows, in an in-page window drawn over the main view (<see cref="OverlayDialogPresenter"/>). Views use it the
/// way they used <see cref="Window"/>: set the title and size in XAML, call <see cref="Close"/>, handle <see cref="Opened"/>.
/// </summary>
public class DialogContent : UserControl
{
    public static readonly StyledProperty<string> TitleProperty = AvaloniaProperty.Register<DialogContent, string>(nameof(Title), "");

    public DialogContent()
    {
        // So the dialog's own key bindings (Escape) work before the user clicks into it: the presenter focuses it.
        Focusable = true;
    }

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The window size; NaN sizes to content (see <see cref="SizeToContent"/>).</summary>
    public double DialogWidth { get; set; } = double.NaN;
    public double DialogHeight { get; set; } = double.NaN;
    public double DialogMinWidth { get; set; }
    public double DialogMinHeight { get; set; }
    public double DialogMaxHeight { get; set; } = double.PositiveInfinity;
    public bool CanResize { get; set; }
    public SizeToContent SizeToContent { get; set; } = SizeToContent.Manual;

    /// <summary>When set, the dialog's size is remembered under this key (<see cref="WindowPlacementService"/>). Its position always starts centred.</summary>
    public string? PlacementKey { get; set; }

    /// <summary>Raised once the dialog is on screen.</summary>
    public event EventHandler? Opened;

    /// <summary>Raised after the dialog closed.</summary>
    public event EventHandler? Closed;

    internal Action<object?>? CloseHandler { get; set; }
    internal Action? ActivateHandler { get; set; }

    /// <summary>True while the dialog is shown.</summary>
    public bool IsOpen { get; internal set; }

    /// <summary>Closes the dialog; <paramref name="result"/> is what <see cref="DialogHost.ShowDialogAsync{T}"/> returns.</summary>
    public void Close(object? result = null) => CloseHandler?.Invoke(result);

    /// <summary>Brings the dialog to the front.</summary>
    public void Activate() => ActivateHandler?.Invoke();

    internal void RaiseOpened() => Opened?.Invoke(this, EventArgs.Empty);
    internal void RaiseClosed() => Closed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Shows <see cref="DialogContent"/>: as windows on the desktop, in the page in a browser.</summary>
public interface IDialogPresenter
{
    Task<object?> ShowDialogAsync(DialogContent content);
    void Show(DialogContent content);
    bool HasModal { get; }
}

/// <summary>Where views open dialogs. The main view sets <see cref="Presenter"/> when it is attached.</summary>
public static class DialogHost
{
    public static IDialogPresenter? Presenter { get; set; }

    /// <summary>A modal dialog is open (main-window shortcuts are ignored meanwhile).</summary>
    public static bool HasModal => Presenter?.HasModal ?? false;

    public static Task<object?> ShowDialogAsync(DialogContent content) =>
        Presenter?.ShowDialogAsync(content) ?? Task.FromResult<object?>(null);

    public static async Task<T?> ShowDialogAsync<T>(DialogContent content) =>
        await ShowDialogAsync(content) is T result ? result : default;

    /// <summary>Shows a tool window that does not block the main window.</summary>
    public static void Show(DialogContent content) => Presenter?.Show(content);

    internal static void FocusFirst(DialogContent content)
    {
        var top = TopLevel.GetTopLevel(content);
        if (top?.FocusManager?.GetFocusedElement() is Visual focused && (focused == content || content.IsVisualAncestorOf(focused))) return;
        content.Focus();
    }
}

/// <summary>Desktop: each dialog is a real window, owned by the window it was opened from.</summary>
public sealed class WindowDialogPresenter(Window main) : IDialogPresenter
{
    private readonly List<Window> _modal = [];

    public bool HasModal => _modal.Count > 0;

    public async Task<object?> ShowDialogAsync(DialogContent content)
    {
        var window = Wrap(content);
        var owner = _modal.Count > 0 ? _modal[^1] : main;
        _modal.Add(window);
        try { return await window.ShowDialog<object?>(owner); }
        finally { _modal.Remove(window); }
    }

    public void Show(DialogContent content) => Wrap(content).Show(main);

    private Window Wrap(DialogContent content)
    {
        var window = new Window
        {
            Content = content,
            Icon = main.Icon,
            Width = content.DialogWidth,
            Height = content.DialogHeight,
            MinWidth = content.DialogMinWidth,
            MinHeight = content.DialogMinHeight,
            MaxHeight = content.DialogMaxHeight,
            CanResize = content.CanResize,
            SizeToContent = content.SizeToContent,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        if (content.Name is { Length: > 0 } name) window.Name = name;
        window.Bind(Window.TitleProperty, content.GetObservable(DialogContent.TitleProperty));
        if (content.PlacementKey is { } key) WindowPlacementService.Attach(window, key, restorePosition: false);

        content.CloseHandler = result => window.Close(result);
        content.ActivateHandler = window.Activate;
        window.Opened += (_, _) =>
        {
            content.IsOpen = true;
            DialogHost.FocusFirst(content);
            content.RaiseOpened();
        };
        window.Closed += (_, _) =>
        {
            content.IsOpen = false;
            content.CloseHandler = null;
            content.ActivateHandler = null;
            content.RaiseClosed();
        };
        return window;
    }
}

/// <summary>
/// Browser: dialogs are in-page windows on a layer above the main view, with a title bar to drag them by, a close
/// button and (when the dialog can be resized) a resize grip. A modal dialog dims and blocks everything below it.
/// </summary>
public sealed class OverlayDialogPresenter(Panel layer) : IDialogPresenter
{
    private const double Margin = 16;
    private readonly List<Frame> _open = [];

    public bool HasModal => _open.Any(f => f.Modal);

    public Task<object?> ShowDialogAsync(DialogContent content) => Open(content, modal: true).Result.Task;

    public void Show(DialogContent content) => Open(content, modal: false);

    private Frame Open(DialogContent content, bool modal)
    {
        var frame = new Frame(this, content, modal);
        _open.Add(frame);
        if (frame.Backdrop is { } backdrop) layer.Children.Add(backdrop);
        layer.Children.Add(frame.Chrome);
        Dispatcher.UIThread.Post(() =>
        {
            if (!frame.IsClosed) frame.OnOpened();
        }, DispatcherPriority.Loaded);
        return frame;
    }

    private void Remove(Frame frame)
    {
        _open.Remove(frame);
        layer.Children.Remove(frame.Chrome);
        if (frame.Backdrop is { } backdrop) layer.Children.Remove(backdrop);
        if (_open.LastOrDefault() is { } next) DialogHost.FocusFirst(next.Content);
    }

    private void BringToFront(Frame frame)
    {
        // Above every non-modal window, but never above a modal dialog opened later.
        if (_open.Skip(_open.IndexOf(frame) + 1).Any(f => f.Modal)) return;
        // Already in front: leave it in place. Taking it out of the layer and back in (on every press, since Activate
        // runs as the pointer goes down) detaches the control under the pointer, which loses the press, so a click on
        // a button or check box in the dialog did nothing.
        if (_open.LastOrDefault() == frame && layer.Children.LastOrDefault() == frame.Chrome) return;
        _open.Remove(frame);
        _open.Add(frame);
        layer.Children.Remove(frame.Chrome);
        layer.Children.Add(frame.Chrome);
    }

    private sealed class Frame
    {
        private readonly OverlayDialogPresenter _owner;
        private readonly TranslateTransform _offset = new();
        private Point? _dragFrom;
        private Point? _resizeFrom;
        private Size _resizeStart;

        public Frame(OverlayDialogPresenter owner, DialogContent content, bool modal)
        {
            _owner = owner;
            Content = content;
            Modal = modal;

            if (modal)
                Backdrop = new Border { Background = new SolidColorBrush(Colors.Black, 0.32) };   // blocks clicks on the main view

            var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            title.Bind(TextBlock.TextProperty, content.GetObservable(DialogContent.TitleProperty));
            var cross = new Avalonia.Controls.Shapes.Path { Width = 10, Height = 10, Stretch = Stretch.Uniform };
            cross.Bind(Avalonia.Controls.Shapes.Path.DataProperty, cross.GetResourceObservable("CrossIcon"));
            cross.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, cross.GetResourceObservable("SystemControlForegroundBaseHighBrush"));
            var close = new Button
            {
                Content = cross, Padding = new Thickness(12, 8), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center, Focusable = false,
            };
            ToolTip.SetTip(close, "Close");
            close.Click += (_, _) => Close(null);

            var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 34, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeAll) };
            bar.Children.Add(new Border { Padding = new Thickness(12, 0), Child = title });
            Grid.SetColumn(close, 1);
            bar.Children.Add(close);
            bar.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed) return;
                _dragFrom = e.GetPosition(_owner.Layer) - new Vector(_offset.X, _offset.Y);
                e.Pointer.Capture(bar);
                Activate();
            };
            bar.PointerMoved += (_, e) =>
            {
                if (_dragFrom is not { } from) return;
                var p = e.GetPosition(_owner.Layer) - from;
                _offset.X = p.X;
                _offset.Y = p.Y;
            };
            bar.PointerReleased += (_, e) => { _dragFrom = null; e.Pointer.Capture(null); };

            var titleBar = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1) };
            titleBar.Bind(Border.BackgroundProperty, titleBar.GetResourceObservable("ChromeBrush"));
            titleBar.Bind(Border.BorderBrushProperty, titleBar.GetResourceObservable("LineBrush"));

            var body = new DockPanel();
            DockPanel.SetDock(titleBar, Dock.Top);
            body.Children.Add(titleBar);

            var host = new Panel();
            host.Children.Add(content);
            if (content.CanResize)
            {
                var grip = new Border
                {
                    Width = 14, Height = 14, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom, Cursor = new Cursor(StandardCursorType.BottomRightCorner),
                    Child = new Avalonia.Controls.Shapes.Path
                    {
                        Data = Geometry.Parse("M 12,2 L 2,12 M 12,6 L 6,12 M 12,10 L 10,12"), Stroke = Brushes.Gray, StrokeThickness = 1,
                    },
                };
                grip.PointerPressed += (_, e) =>
                {
                    _resizeFrom = e.GetPosition(_owner.Layer);
                    _resizeStart = Chrome!.Bounds.Size;
                    e.Pointer.Capture(grip);
                    e.Handled = true;
                };
                grip.PointerMoved += (_, e) =>
                {
                    if (_resizeFrom is not { } from) return;
                    var d = e.GetPosition(_owner.Layer) - from;
                    // The window is centred, so growing it by d moves its corner by d/2: keep the corner under the pointer.
                    Chrome!.Width = Math.Max(content.DialogMinWidth, _resizeStart.Width + d.X * 2);
                    Chrome.Height = Math.Max(content.DialogMinHeight, _resizeStart.Height + d.Y * 2);
                };
                grip.PointerReleased += (_, e) =>
                {
                    _resizeFrom = null;
                    e.Pointer.Capture(null);
                    RememberSize();
                };
                host.Children.Add(grip);
            }
            body.Children.Add(host);

            var settings = content.PlacementKey is { } key ? UiSettings.Instance.Windows.GetValueOrDefault(key) : null;
            Chrome = new Border
            {
                Child = body,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = _offset,
                BoxShadow = BoxShadows.Parse("0 8 28 0 #50000000"),
                Width = settings is { Width: > 0 } ? Math.Max(content.DialogMinWidth, settings.Width)
                    : content.SizeToContent.HasFlag(SizeToContent.Width) ? double.NaN : content.DialogWidth,
                Height = settings is { Height: > 0 } ? Math.Max(content.DialogMinHeight, settings.Height)
                    : content.SizeToContent.HasFlag(SizeToContent.Height) ? double.NaN : content.DialogHeight,
                MinWidth = content.DialogMinWidth,
                MinHeight = content.DialogMinHeight,
                MaxHeight = content.DialogMaxHeight,
            };
            Chrome.Bind(Border.BackgroundProperty, Chrome.GetResourceObservable("SystemControlBackgroundAltHighBrush"));
            Chrome.Bind(Border.BorderBrushProperty, Chrome.GetResourceObservable("LineBrush"));
            Chrome.Classes.Add("dialogFrame");
            if (content.Name is { Length: > 0 } name) Chrome.Name = name;
            KeyboardNavigation.SetTabNavigation(Chrome, KeyboardNavigationMode.Cycle);
            Chrome.AddHandler(InputElement.PointerPressedEvent, (_, _) => Activate(), RoutingStrategies.Tunnel);

            // Never larger than the page: the window shrinks and its content scrolls or wraps, as a window on a small screen would.
            owner.Track(this);

            content.CloseHandler = Close;
            content.ActivateHandler = Activate;
        }

        public DialogContent Content { get; }
        public bool Modal { get; }
        public Border? Backdrop { get; }
        public Border Chrome { get; }
        public bool IsClosed { get; private set; }
        public TaskCompletionSource<object?> Result { get; } = new();

        public void OnOpened()
        {
            Content.IsOpen = true;
            DialogHost.FocusFirst(Content);
            Content.RaiseOpened();
        }

        public void FitTo(Size page)
        {
            if (page.Width <= 0 || page.Height <= 0) return;
            Chrome.MaxWidth = Math.Max(200, page.Width - 2 * Margin);
            Chrome.MaxHeight = Math.Max(150, Math.Min(Content.DialogMaxHeight, page.Height - 2 * Margin));
        }

        private void Activate() => _owner.BringToFront(this);

        private void RememberSize()
        {
            if (Content.PlacementKey is not { } key) return;
            var s = UiSettings.Instance;
            var p = s.Windows.GetValueOrDefault(key) ?? new WindowPlacement();
            p.Width = Chrome.Bounds.Width;
            p.Height = Chrome.Bounds.Height;
            s.Windows[key] = p;
            s.Save();
        }

        private void Close(object? result)
        {
            if (IsClosed) return;
            IsClosed = true;
            _owner.Remove(this);
            Content.IsOpen = false;
            Content.CloseHandler = null;
            Content.ActivateHandler = null;
            Content.RaiseClosed();
            Result.TrySetResult(result);
        }
    }

    private Panel Layer => layer;

    private bool _watching;

    private void Track(Frame frame)
    {
        frame.FitTo(layer.Bounds.Size);
        if (_watching) return;
        _watching = true;
        layer.SizeChanged += (_, e) =>
        {
            foreach (var f in _open) f.FitTo(e.NewSize);
        };
    }
}
