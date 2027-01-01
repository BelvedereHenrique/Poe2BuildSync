using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Button = System.Windows.Controls.Button;

namespace Poe2BuildSync;

internal sealed record GuideStep(Func<FrameworkElement?> Find, string Title, string Body,
    bool Interactive = false, Func<bool>? Ready = null, Action? Enter = null, Func<string>? Hint = null);

public partial class Spotlight : Canvas
{
    private IReadOnlyList<GuideStep> _steps = [];
    private readonly List<int> _history = new();
    private FrameworkElement? _target;
    private IInputElement? _restore;
    private int _index, _revision;
    private bool _moving;
    private Rect _hole;
    private Size _bounds;
    private Size _card;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(85) };
    internal bool Active => _steps.Count != 0;
    internal FrameworkElement? Page { get; private set; }
    internal event Action? SkipAll;
    internal event Action? Ended;
    internal bool Navigating { get; private set; }

    public Spotlight()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) => { if (!IsVisible && Active && !_moving) Stop(); };
        Unloaded += (_, _) => Stop();
    }

    internal void Start(IReadOnlyList<GuideStep> steps, bool reducedMotion, FrameworkElement? page=null)
    {
        Stop();
        if (steps.Count == 0) return;
        Page=page;
        _restore = Keyboard.FocusedElement;
        _index=0;
        _steps = steps;
        if (!reducedMotion && SystemParameters.ClientAreaAnimation)
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        Move(0, false);
    }

    private void Move(int index, bool remember)
    {
        if (_moving || !Active) return;
        _moving = true;
        int ticket = ++_revision;
        _tick.Stop();
        if (remember) _history.Add(_index);
        Resolve(index);

        void Resolve(int i)
        {
            if (ticket != _revision || !Active) return;
            if (i >= _steps.Count) { Stop(); return; }
            var step = _steps[i];
            Navigating = true;
            try { step.Enter?.Invoke(); }
            finally { Navigating = false; }
            Dispatcher.InvokeAsync(() =>
            {
                if (ticket != _revision || !Active) return;
                if (Window.GetWindow(this) is not { IsVisible: true }) { Stop(); return; }
                var target = step.Find();
                if (target is not { IsVisible: true })
                {
                    if (step.Ready != null) Stop();
                    else Resolve(i + 1);
                    return;
                }
                _index = i;
                _target = target;
                if (target.ActualHeight < ActualHeight || ActualHeight == 0) target.BringIntoView();
                Title.Text = step.Title;
                Body.Text = step.Hint?.Invoke() ?? step.Body;
                BodyScroll.ScrollToTop();
                UpdateProgress();
                Visibility = Visibility.Visible;
                UpdateLayout();
                _hole = Rect.Empty;
                _moving = false;
                Refresh();
                if (!Active) return;
                if (Window.GetWindow(this)?.IsActive == true)
                {
                    if (Next.IsEnabled) Next.Focus();
                    else if (target.Focusable) target.Focus();
                    else Back.Focus();
                }
                _tick.Start();
            }, DispatcherPriority.Loaded);
        }
    }

    // A practice step can open a different panel. Count its destination
    // without invoking Enter, which could reset the user's current example.
    private bool Available(int index)
    {
        var step=_steps[index];
        return step.Enter!=null || step.Find() is { IsVisible:true } target &&
            Window.GetWindow(target)==Window.GetWindow(this);
    }

    private void UpdateProgress()
    {
        _history.RemoveAll(i=>!Available(i));
        int current=_history.Count+1, total=current;
        for(int i=_index+1;i<_steps.Count;i++)
            if(Available(i)) total++;
        bool waiting=_steps[_index].Ready!=null && !Next.IsEnabled;
        Count.Text=waiting ? $"Step {current}" : $"{current}  /  {total}";
        Back.Visibility=_history.Count==0 ? Visibility.Hidden : Visibility.Visible;
        Next.Content=current==total && !waiting ? "Finish" : "Next  →";
    }

    private void Refresh()
    {
        if (!Active || _moving) return;
        if (!IsVisible || ActualWidth < 1 || ActualHeight < 1) { Stop(); return; }
        var step = _steps[_index];
        if (step.Find() is not { IsVisible: true } target || Window.GetWindow(target) != Window.GetWindow(this))
        {
            Move(_index + 1, false);
            return;
        }
        if (target!=_target && target.ActualHeight<ActualHeight) target.BringIntoView();
        _target = target;
        Next.IsEnabled = step.Ready?.Invoke() ?? true;
        UpdateProgress();
        var hint = step.Hint?.Invoke() ?? step.Body;
        if (Body.Text != hint) Body.Text = hint;

        var hole = target.TransformToVisual(this).TransformBounds(new Rect(target.RenderSize));
        for (var p = VisualTreeHelper.GetParent(target); p is Visual v; p = VisualTreeHelper.GetParent(v))
            if (v is ScrollContentPresenter sc)
                hole.Intersect(sc.TransformToVisual(this).TransformBounds(new Rect(sc.RenderSize)));
        var bounds = new Rect(RenderSize);
        hole.Intersect(bounds);
        if (!hole.IsEmpty) { hole.Inflate(5,5); hole.Intersect(bounds); }
        var card = Card.RenderSize;
        Shield.IsHitTestVisible = !step.Interactive || Next.IsEnabled && step.Ready != null;
        if (hole == _hole && RenderSize == _bounds && card == _card) return;
        _hole = hole;
        _bounds = RenderSize;
        _card = card;
        Card.Width = Math.Min(368, Math.Max(1,ActualWidth - 16));
        BodyScroll.MaxHeight = Math.Clamp(ActualHeight - 190, 36, 112);
        Shield.Width = ActualWidth;
        Shield.Height = ActualHeight;
        Geometry mask = new RectangleGeometry(bounds);
        if (!hole.IsEmpty)
        {
            mask = new CombinedGeometry(GeometryCombineMode.Exclude, mask, new RectangleGeometry(hole,6,6));
            SetLeft(Ring,hole.Left);
            SetTop(Ring,hole.Top);
        }
        Ring.Width = hole.IsEmpty ? 0 : hole.Width;
        Ring.Height = hole.IsEmpty ? 0 : hole.Height;
        Mask.Data = mask;
        var point = CardPosition(RenderSize,card,hole);
        SetLeft(Card,point.X);
        SetTop(Card,point.Y);
    }

    internal static Point CardPosition(Size host, Size card, Rect anchor)
    {
        double Clamp(double x, double room) => Math.Clamp(x,8,Math.Max(8,room - 8));
        double w = host.Width-card.Width, h = host.Height-card.Height;
        if (anchor.IsEmpty) return new(Clamp(w/2,w),Clamp(h/2,h));
        double x = Clamp(anchor.Left + (anchor.Width-card.Width)/2,w);
        double y = Clamp(anchor.Top + (anchor.Height-card.Height)/2,h);
        if (anchor.Right + 20 <= w) return new(anchor.Right+12,y);
        if (anchor.Left >= card.Width+20) return new(anchor.Left-card.Width-12,y);
        if (anchor.Bottom + 20 <= h) return new(x,anchor.Bottom+12);
        if (anchor.Top >= card.Height+20) return new(x,anchor.Top-card.Height-12);
        return new(x,anchor.Top > host.Height-anchor.Bottom ? 8 : Math.Max(8,h-8));
    }

    internal bool HandleKey(System.Windows.Input.KeyEventArgs e)
    {
        if (!Active) return false;
        if (e.Key == Key.Escape) { if (!e.IsRepeat) Stop(); return true; }
        if (_moving) return e.Key is Key.Tab or Key.Enter;
        if (e.Key == Key.Tab && Card.IsKeyboardFocusWithin && _steps[_index].Interactive && _target!=null &&
            Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (!_target.Focus()) _target.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            return true;
        }
        if (e.Key == Key.Tab && !Card.IsKeyboardFocusWithin)
        {
            Card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            return true;
        }
        if (e.Key != Key.Enter) return false;
        if (e.IsRepeat || _moving) return true;
        if (Keyboard.FocusedElement is Button b && Card.IsAncestorOf(b)) return false;
        if (_target != null && _steps[_index].Interactive && Keyboard.FocusedElement is UIElement focused &&
            (focused == _target || _target.IsAncestorOf(focused)) &&
            focused is Button or System.Windows.Controls.ComboBox or System.Windows.Controls.Primitives.ToggleButton)
            return false;
        Advance();
        return true;
    }

    internal void Advance()
    {
        if (!Active || _moving || _steps[_index].Ready?.Invoke() == false) return;
        if (_index == _steps.Count - 1) Stop();
        else Move(_index+1,true);
    }
    private void Next_Click(object sender,RoutedEventArgs e) => Advance();
    private void Back_Click(object sender,RoutedEventArgs e)
    {
        if (_moving || _history.Count == 0) return;
        var previous = _history[^1];
        _history.RemoveAt(_history.Count-1);
        Move(previous,false);
    }
    private void SkipAll_Click(object sender,RoutedEventArgs e) { Stop(); SkipAll?.Invoke(); }
    private void Skip_Click(object sender,RoutedEventArgs e) => Stop();

    internal void Stop()
    {
        if (!Active) return;
        _revision++;
        _moving = false;
        _tick.Stop();
        _steps = [];
        Page = null;
        _history.Clear();
        _target = null;
        Visibility = Visibility.Collapsed;
        BeginAnimation(OpacityProperty,null);
        if (_restore is UIElement { IsVisible:true } old && Window.GetWindow(old)?.IsActive == true)
            Keyboard.Focus(old);
        _restore = null;
        Ended?.Invoke();
    }
}
