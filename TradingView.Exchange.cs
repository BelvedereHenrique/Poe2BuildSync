using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Poe2BuildSync.Trading;
using TextBox=System.Windows.Controls.TextBox;

namespace Poe2BuildSync;

public partial class TradingView
{
    private void Order_Changed(object sender,RoutedEventArgs e)
    {
        if (_binding || _scope==null || !Compact) return;
        // A receipt belongs to exactly one pair of amounts.
        SetReceipt(null);
        RenderOrder();
    }
    private void RenderOrder()
    {
        if (_scope==null || PayUnit.SelectedItem is not string pay || GetUnit.SelectedItem is not string get) return;
        bool valid=TradeRatio.Read(Pay.Text,Receive.Text,out var pair) && pay!=get;
        LogOrder.IsEnabled=CaptureOrder.IsEnabled=valid;
        CopyPay.IsEnabled=TradeRatio.Read(Pay.Text,"1",out _);
        CopyReceive.IsEnabled=TradeRatio.Read(Receive.Text,"1",out _);
        if (valid)
        {
            var reduced=pair.Reduced;
            Ratio.Text=$"{reduced.Pay:N0} {pay}  :  {reduced.Receive:N0} {get}";
            PerUnit.Text=$"1 {get} costs {(decimal)pair.Pay/pair.Receive:0.######} {pay}";
        }
        else
        {
            Ratio.Text="—   :   —";
            PerUnit.Text=pay==get ? "Choose two different currencies." : "Enter two positive whole amounts.";
        }
        Orders.Children.Clear();
        var movements=TradeEntry.LatestMovements(_history).ToArray();
        decimal NetOf(string unit)=>movements.Where(e=>e.Status==FlowStatus.Confirmed && e.At.ToLocalTime().Date==DateTime.Today)
            .Sum(e=>e.AmountIn(unit));
        PairNet.Text=$"Today   ·   {NetOf(pay):+0.######;-0.######;0} {pay}    {NetOf(get):+0.######;-0.######;0} {get}";
        var pending=movements.Where(e=>e.Kind==EntryKind.Exchange && e.Status==FlowStatus.Pending)
            .OrderByDescending(e=>e.At).ToArray();
        if (pending.Length==0) Orders.Children.Add(Label("Record after placing your order. Confirm it here once filled to update both balances."));
        foreach (var order in pending) TradeRow(Orders,order,true);
    }
    private void StepAmount(object sender,MouseWheelEventArgs e)
    {
        e.Handled=true;
        if (sender is TextBox box)
        {
            int.TryParse(box.Text,out var n);
            box.Text=Math.Clamp((long)n+Math.Sign(e.Delta),1,1000000000).ToString();
        }
        else if (TradeRatio.Read(Pay.Text,Receive.Text,out var pair))
        {
            var next=pair.Step(e.Delta);
            Pay.Text=next.Pay.ToString();
            Receive.Text=next.Receive.ToString();
        }
    }
    private void Swap_Click(object sender,RoutedEventArgs e)
    {
        (PayUnit.SelectedItem,GetUnit.SelectedItem)=(GetUnit.SelectedItem,PayUnit.SelectedItem);
        (Pay.Text,Receive.Text)=(Receive.Text,Pay.Text);
    }
    private void Field(object sender,bool paste)
    {
        var box=sender==CopyPay ? Pay : Receive;
        if (!TradeRatio.Read(box.Text,"1",out var pair)) return;
        Transfer(pair.Pay.ToString(),$"{pair.Pay} {(sender==CopyPay ? PayUnit : GetUnit).SelectedItem}",paste);
    }
    private void CopyField_Click(object sender,RoutedEventArgs e)=>Field(sender,false);
    private void PasteField_Click(object sender,MouseButtonEventArgs e){ e.Handled=true;Field(sender,true); }
    private void Receipt_Click(object sender,RoutedEventArgs e)
    {
        if (_receipt!=null || NextRead==TradeRead.Receipt) {SetReceipt(null);Notice();return;}
        NextRead=TradeRead.Receipt;
        CaptureOrder.Content="Cancel capture";
        Notice($"Point to the order in game and press {PanelKey}. Review the 600 × 120 crop before saving locally.");
    }
    private static BitmapImage Decode(string receipt)
    {
        using var stream=new MemoryStream(Convert.FromBase64String(receipt));
        var image=new BitmapImage();
        image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        image.StreamSource=stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
    private void SetReceipt(string? receipt)
    {
        NextRead=TradeRead.Open;
        ReceiptImage.Source=receipt==null ? null : Decode(receipt);
        _receipt=receipt;
        CaptureOrder.Content=receipt==null ? "Attach screenshot" : "Remove screenshot";
    }
    internal void ReviewReceipt(string receipt)
    {
        OpenSide(TradePanel.Exchange,"Review the order and crop. Save only after placing the order.");
        SetReceipt(receipt);
    }
    private void ClearOrder()
    {
        SetReceipt(null);
        _orderId=Guid.NewGuid();
        Pay.Clear();
        Receive.Clear();
    }
    private void ClearOrder_Click(object sender,RoutedEventArgs e){ClearOrder();Notice();}
    private void LogOrder_Click(object sender,RoutedEventArgs e)
    {
        if (PayUnit.SelectedItem is not string pay || GetUnit.SelectedItem is not string get || get==pay ||
            !TradeRatio.Read(Pay.Text,Receive.Text,out var pair)) return;
        var order=new TradeEntry(_orderId,1,EntryKind.Exchange,DateTimeOffset.UtcNow,new(pair.Receive,get),
            "Currency Exchange",Status:FlowStatus.Pending,Zone:TimeZoneInfo.Local.Id,Paid:new(pair.Pay,pay),Receipt:_receipt);
        if (!Save(order,_orderId)) return;
        ClearOrder();
        RenderOrder();
        Notice("Order pending. Confirm when filled.");
    }

    private void Journal_Changed(object sender,RoutedEventArgs e)
    {
        if (!_binding && _scope!=null && JournalPage.Visibility==Visibility.Visible) RenderJournal();
    }
    private void RenderJournal()
    {
        JournalRows.Children.Clear();
        string query=JournalQuery.Text.Trim();
        var filter=JournalFilter.SelectedIndex switch
        { 1=>EntryKind.Sale,2=>EntryKind.Purchase,3=>EntryKind.Exchange,_=>(EntryKind?)null };
        var trades=TradeEntry.LatestMovements(_history)
            .Where(e=>e.Kind is EntryKind.Sale or EntryKind.Purchase or EntryKind.Exchange &&
                (filter==null || e.Kind==filter) &&
                $"{e.Name} {e.Base} {e.TradeLabel}".Contains(query,StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e=>e.At).ThenByDescending(e=>e.Sequence).ToArray();
        JournalCount.Text=$"{trades.Length} trades";
        if (trades.Length==0) JournalRows.Children.Add(Label("Sales, purchases and currency orders appear here. Use In game to start."));
        foreach (var e in trades) TradeRow(JournalRows,e,false);
    }
    private void TradeRow(StackPanel parent,TradeEntry entry,bool compact)
    {
        var panel=new StackPanel();
        var row=new DockPanel();
        var actions=new WrapPanel();
        void Change(string text,FlowStatus status)
        {
            var op=Guid.NewGuid();
            actions.Children.Add(ActionButton(text,()=>
            {
                if (!Save(entry with {Status=status,Revision=entry.Revision+1},op)) return;
                SyncListing();
                if (compact) RenderOrder(); else RenderJournal();
            }));
        }
        if (entry.Status==FlowStatus.Pending)
        {
            Change("Filled",FlowStatus.Confirmed);
            Change("Cancel",FlowStatus.Canceled);
        }
        if (!compact && entry.Status==FlowStatus.Confirmed) Change("Reverse entry",FlowStatus.Corrected);
        if (!compact && entry.Kind==EntryKind.Sale)
            actions.Children.Add(ActionButton("Price history",()=>
            {
                ShowClosed.IsChecked=true;
                SetPage(false);
                SelectListing(Listings().First(l=>l.Last.Id==entry.Id));
            }));
        if (entry.Receipt is {} receipt)
        {
            var preview=new System.Windows.Controls.Image{MaxHeight=120,Visibility=Visibility.Collapsed,
                HorizontalAlignment=System.Windows.HorizontalAlignment.Left};
            actions.Children.Add(ActionButton("Receipt",()=>
            {
                try {preview.Source??=Decode(receipt);preview.Visibility=Show(!preview.IsVisible);}
                catch (Exception ex) when (ex is IOException or NotSupportedException or FormatException or ArgumentException)
                {Notice("The saved screenshot could not be opened.");}
            }));
            panel.Children.Add(preview);
        }
        if (compact || _ledger==null && ActualWidth<710) DockPanel.SetDock(actions,Dock.Bottom);
        else DockPanel.SetDock(actions,Dock.Right);
        row.Children.Add(actions);
        var summary=new StackPanel();
        var kind=entry.Kind switch { EntryKind.Sale=>"Sold",EntryKind.Purchase=>"Bought",_=>"Exchange" };
        summary.Children.Add(Label($"{entry.At.ToLocalTime():dd MMM yyyy   HH:mm}    ·    {kind}    ·    {entry.Status}","Muted",12));
        string name=entry.Kind==EntryKind.Exchange ? "" : $"{entry.Name}   {entry.Base}    ·    ";
        summary.Children.Add(Label(name+entry.TradeLabel,entry.Status==FlowStatus.Confirmed ? "Gold" : "Text",15));
        row.Children.Add(summary);
        panel.Children.Insert(0,row);
        parent.Children.Add(new Border{Background=Ink("Panel"),Padding=new Thickness(10,8,10,8),
            Margin=new Thickness(0,0,0,5),Child=panel});
    }
}
