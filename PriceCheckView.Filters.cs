using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Poe2BuildSync.Crafting;
using CheckBox = System.Windows.Controls.CheckBox;
using TextBox = System.Windows.Controls.TextBox;

namespace Poe2BuildSync;

public partial class PriceCheckView
{
    private int _changes;
    private bool _building;
    private Action? _fix, _undo;
    private CheckBox? _highlight;

    private void RebuildFilters(PriceItem item)
    {
        _building=true;
        try
        {
            Filters.Children.Clear();
            _filterInputs.Clear();
            FillFilters(item);
        }
        finally { _building=false; }
        UpdateCount();
    }

    private void UpdateCount() =>
        SelectionCount.Text=$"{_filterInputs.Count(i=>i.Selection.IsChecked==true)} selected";

    private void FilterChanged(object sender,RoutedEventArgs e)
    {
        if (_building || e.OriginalSource is not (CheckBox or TextBox or System.Windows.Controls.ComboBox)) return;
        MarkEdited();
    }

    private void MarkEdited()
    {
        _changes++;
        ClearReview();
        _undo=null;
        UndoButton.Visibility=Visibility.Collapsed;
        UpdateCount();
        if (_result!=null) Stale.Visibility=Visibility.Visible;
    }

    private void Reset_Click(object sender,RoutedEventArgs e)
    {
        if (_item==null) return;
        _seller.SelectedIndex=_currency.SelectedIndex=0;
        RebuildFilters(_item);
        FilterScroll.ScrollToTop();
        MarkEdited();
    }

    private void SetUndo(Action undo)
    {
        _undo=undo;
        UndoButton.Visibility=Visibility.Visible;
    }

    private void Undo_Click(object sender,RoutedEventArgs e) => _undo?.Invoke();
    private void Fix_Click(object sender,RoutedEventArgs e) => _fix?.Invoke();

    private CheckBox? FindInput(PriceFilter filter) => _filterInputs.FirstOrDefault(i=>
        i.Filter.Group==filter.Group && i.Filter.Field==filter.Field && i.Filter.Label==filter.Label).Selection;

    private void ClearReview()
    {
        if (_highlight!=null)
        {
            _highlight.ClearValue(BackgroundProperty);
            _highlight=null;
        }
        if (_fix!=null) Status.Text="";
        _fix=null;
        Review.Visibility=Visibility.Collapsed;
    }

    private void ShowReview(PriceFilter filter,string message,string action,Action fix)
    {
        _highlight=FindInput(filter);
        if (_highlight!=null)
        {
            _highlight.Background=(System.Windows.Media.Brush)FindResource("NavActiveBrush");
            for (DependencyObject? node=_highlight;node!=null;node=LogicalTreeHelper.GetParent(node))
                if (node is Expander section) section.IsExpanded=true;
            _highlight.BringIntoView();
        }
        ReviewText.Text=filter.Label+" · "+message;
        FixButton.Content=action;
        Review.Visibility=Visibility.Visible;
        _fix=fix;
    }

    private void SuggestRelaxation()
    {
        foreach (var input in _filterInputs)
        {
            if (input.Selection.IsChecked!=true || input.Min==null ||
                input.Filter.Value is not PriceRange { Min:decimal original } ||
                !TryBound(input.Min.Text,out var current) || !(current>original)) continue;
            var before=input.Min.Text;
            ShowReview(input.Filter,$"Minimum {before} exceeds the copied value.",
                $"Use {original} and retry",()=>
                {
                    input.Min.Text=original.ToString(CultureInfo.InvariantCulture);
                    SetUndo(()=>input.Min.Text=before);
                    Search_Click(this,new RoutedEventArgs());
                });
            break;
        }
    }

    internal static decimal DragValue(decimal start,double delta)
    {
        var steps=(decimal)Math.Round(delta/8,MidpointRounding.AwayFromZero);
        var step=1m;
        for (int i=0;i<start.Scale;i++) step/=10m;
        try { return start+steps*step; }
        catch (OverflowException) { return start; }
    }

    private static void EnableDrag(TextBox box,decimal fallback,bool signed)
    {
        double origin=0;
        decimal start=0;
        bool dragging=false, tracking=false;
        box.LostMouseCapture+=(_,_)=>tracking=false;
        box.Cursor=System.Windows.Input.Cursors.SizeWE;
        box.PreviewMouseLeftButtonDown+=(_,e)=>
        {
            if (!TryBound(box.Text,out var value)) return;
            origin=e.GetPosition(box).X;
            start=value??fallback;
            dragging=false;
            box.Focus();
            e.Handled=tracking=box.CaptureMouse();
        };
        box.PreviewMouseMove+=(_,e)=>
        {
            if (!tracking || e.LeftButton!=MouseButtonState.Pressed) return;
            var dx=e.GetPosition(box).X-origin;
            if (!dragging && Math.Abs(dx)<SystemParameters.MinimumHorizontalDragDistance) return;
            dragging=true;
            var value=DragValue(start,dx);
            if (!signed && start>=0) value=Math.Max(0,value);
            box.Text=value.ToString(CultureInfo.InvariantCulture);
            e.Handled=true;
        };
        box.PreviewMouseLeftButtonUp+=(_,e)=>
        {
            if (!tracking) return;
            box.ReleaseMouseCapture();
            if (!dragging) box.SelectAll();
            e.Handled=true;
        };
    }
}
