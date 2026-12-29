using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Poe2BuildSync.Crafting;
using Xunit;

namespace Poe2BuildSync.Tests;

internal static class TabletRender
{
    internal static void Check()
    {
        var dir=Directory.CreateTempSubdirectory();
        var previous=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            var store=new ProjectStore(Path.Combine(dir.FullName,"tablet.db"));
            var plan=TabletTests.Seed(store);
            var view=new CraftingView(store);
            view.Open(new Models.CharacterProfile(Guid.NewGuid(),"Test"),plan.League);
            Assert.Contains(view.TabletsButton,view.CraftingMenu.Children.Cast<UIElement>());
            Render(view,685,"crafting-menu");
            view.TabletsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var page=view.Tablets;
            Assert.Equal(Visibility.Visible,page.Visibility);
            Assert.Same(view.FindResource("NavActive"),view.TabletsButton.Style);
            Assert.Equal(Visibility.Collapsed,page.Return.Visibility);
            Assert.Equal(8,page.Tiles.Children.Count);
            var frame=(Border)page.Tiles.Children[0];
            static StackPanel Preview(Border tile) => (StackPanel)((Viewbox)((Border)((Grid)tile.Child).Children[2]).Child).Child;
            var buttons=(StackPanel)Preview(frame).Children[1];
            var analyze=(Button)buttons.Children[0];
            Wait(()=>analyze.IsEnabled);
            var emptyPanel=Preview((Border)page.Tiles.Children[1]);
            Assert.False(((Button)((StackPanel)emptyPanel.Children[1]).Children[0]).IsEnabled);
            Assert.Null(store.ReadTablet(plan.Context));
            Render(view,418,"gallery");
            Assert.Equal(frame.ActualWidth,frame.ActualHeight);
            Render(view,1050,"wide");
            Assert.True(page.Tiles.Children[3].TranslatePoint(new Point(),page.Tiles).X>600);
            frame.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0)
                { RoutedEvent=UIElement.MouseEnterEvent });
            Assert.Equal(Visibility.Visible,analyze.Visibility);
            Render(view,418,"hover");
            analyze.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            analyze.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(Visibility.Visible,page.Report.Visibility);
            Wait(()=>page.Phase.Text.Contains("Analyzing") && page.Rows.Items.Count>0);
            Render(view,690,"live");
            page.Return.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>((Button)buttons.Children[1]).Visibility==Visibility.Visible);
            ((Button)buttons.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>page.Phase.Text.Contains("Analyzed") && page.Counts.Text.StartsWith("3 priced"));
            Assert.Equal(Visibility.Visible,page.ExportButton.Visibility);
            var file=Path.Combine(dir.FullName,"shared.tablet.json");
            TabletSharing.Export(store.ReadTablet(plan.Context,true)!,file);
            store.ImportReport(file);
            Render(view,418,"report");
            Render(view,1050,"result");
            page.Return.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            frame.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0)
                { RoutedEvent=UIElement.MouseEnterEvent });
            Assert.Equal(4,((StackPanel)Preview(frame).Children[0]).Children.Count);
            Render(view,690,"completed");
            Render(view,418,"completed-narrow");
            var limited=new TabletAnalysis(store,(_,_,_)=>throw new MarketDelay(DateTimeOffset.UtcNow.AddMinutes(2)),
                lookup:(_,_,_,_)=>throw new Exception("Unexpected broad search"));
            page.Open("Standard",store,limited);
            var fullTile=(Border)page.Tiles.Children[1];
            var fullButton=(Button)((StackPanel)Preview(fullTile).Children[1]).Children[0];
            Wait(()=>fullButton.IsEnabled);
            var sampleTile=(Border)page.Tiles.Children[0];
            var sampleButtons=(StackPanel)Preview(sampleTile).Children[1];
            ((Button)sampleButtons.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>page.ReportBatch.Visibility==Visibility.Visible);
            Assert.Contains("unmatched in sample",page.Progress.Text);
            page.ReportBatch.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,true);
            page.ReportBatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("Start full scan",page.Primary.Content);
            page.ReportBatch.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,false);
            page.ReportBatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("Refresh sample",page.Primary.Content);
            page.Return.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var original=TradeMarket.Delay;
            try
            {
                page.DelayPanel.IsExpanded=true;
                Render(view,418,"timing");
                page.MinDelay.Text="10";
                page.MaxDelay.Text="4";
                page.ApplyDelay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.NotEmpty(page.DelayMessage.Text);
                Assert.Equal(original,TradeMarket.Delay);
                page.MinDelay.Text="4";
                page.ApplyDelay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(new TabletDelay(4,4),TradeMarket.Delay);
                page.MaxDelay.Text="7.5";
                page.ApplyDelay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(new TabletDelay(4,7.5),TradeMarket.Delay);
            }
            finally { TradeMarket.Delay=original; }
            Assert.Single(page.ImportedReports.Items.Cast<TabletImport>());
            ((Button)page.Library.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>page.Phase.Text.Contains("Shared report") && page.Counts.Text.StartsWith("3 priced"));
            Assert.Equal(Visibility.Collapsed,page.Primary.Visibility);
            Assert.Equal(Visibility.Collapsed,page.Recalculate.Visibility);
            Render(view,418,"imported");
            page.Return.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(page.Batch.IsChecked);
            page.Batch.IsChecked=true;
            page.Batch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("Start full scan",fullButton.Content);
            Render(view,418,"scan-narrow");
            Render(view,1050,"scan-wide");
            fullButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>page.Progress.Text.Contains("Rate limited"));
            Assert.Contains("Full scan",page.MarketStatus.Text);
            Assert.Contains("left · Expected finish",page.Progress.Text);
            Render(view,690,"cooldown");
            var scanBorder=((Grid)fullTile.Child).Children.OfType<TabletScanBorder>().Single();
            Assert.Equal(Visibility.Visible,scanBorder.Visibility);
            Assert.Same(TabletScanBorder.TrackBrush,fullTile.BorderBrush);
            page.Return.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            fullTile.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0)
                { RoutedEvent=UIElement.MouseEnterEvent });
            Assert.Same(TabletScanBorder.TrackBrush,fullTile.BorderBrush);
            Render(view,690,"running-tile");
            ((Button)((StackPanel)Preview(fullTile).Children[1]).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>page.Progress.Text.Contains("Rate limited"));
            Assert.Equal(Visibility.Visible,page.FinishEarly.Visibility);
            page.FinishEarly.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>page.Phase.Text.Contains("Finished early") && page.ExportButton.Visibility==Visibility.Visible);
            Assert.Equal(Visibility.Collapsed,scanBorder.Visibility);
            page.Return.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(view,690,"early");
            view.ArmourTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Same(view.FindResource("NavActive"),view.ArmourTab.Style);
            Assert.Equal(Visibility.Collapsed,page.Visibility);
            Assert.Equal(Visibility.Visible,view.ProjectContent.Visibility);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); dir.Delete(true); }
    }

    private static void Wait(Func<bool> done)
    {
        var deadline=DateTime.UtcNow.AddSeconds(50);
        while(!done())
        {
            Assert.True(DateTime.UtcNow<deadline,"Timed out waiting for a committed Tablet view");
            Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
    }

    private static void Render(FrameworkElement view,int width,string name)
    {
        const int height=780;
        view.Measure(new Size(width,height));
        view.Arrange(new Rect(0,0,width,height));
        view.UpdateLayout();
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=File.Create(Path.Combine(AppContext.BaseDirectory,"tablet-"+name+".png"));
        encoder.Save(file);
    }
}
