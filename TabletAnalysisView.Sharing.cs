using Poe2BuildSync.Crafting;
using System.Windows;

namespace Poe2BuildSync;

public partial class TabletAnalysisView
{
    private const string ReportFilter="Tablet analysis (*.tablet.json)|*.tablet.json";

    private void BindImports(TabletImport[] files)
    {
        ImportedReports.ItemsSource=files;
        ImportedReports.SelectedIndex=files.Length==0?-1:0;
        Library.Visibility=Show(files.Length>0);
        ImportButton.IsEnabled=true;
    }

    private async void Export_Click(object sender,RoutedEventArgs e)
    {
        if (Current is not {} run) return;
        var dialog=new Microsoft.Win32.SaveFileDialog
        {
            Title="Export Tablet analysis",Filter=ReportFilter,DefaultExt=".tablet.json",
            FileName=$"{run.Plan.Base} {run.Ended:yyyy-MM-dd HHmm}.tablet.json"
        };
        if (dialog.ShowDialog(Window.GetWindow(this))!=true) return;
        var path=dialog.FileName;
        ExportButton.IsEnabled=false;
        try
        {
            await Task.Run(()=>TabletSharing.Export(run,path));
            if (Current==run) Warning.Text="Analysis exported to "+path;
        }
        catch (Exception ex) { Warning.Text="Could not export analysis. "+ex.Message; }
        finally { ExportButton.IsEnabled=true; }
    }

    private void Import_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new Microsoft.Win32.OpenFileDialog { Filter=ReportFilter,Title="Import Tablet analysis" };
        if (dialog.ShowDialog(Window.GetWindow(this))==true)
        {
            var path=dialog.FileName;
            OpenImport(()=>store.ImportReport(path));
        }
    }

    private void OpenImport_Click(object sender,RoutedEventArgs e)
    {
        if (ImportedReports.SelectedItem is TabletImport file)
            OpenImport(()=>store.OpenSharedReport(file.Digest));
    }

    private async void OpenImport(Func<TabletRun> load)
    {
        var version=++generation;
        ImportButton.IsEnabled=Library.IsEnabled=false;
        Warning.Text="Opening shared analysis…";
        try
        {
            var (report,files)=await Task.Run(()=>(load(),store.SharedReports()));
            if (version!=generation) return;
            BindImports(files);
            var card=cards.Values.Single(c=>c.Plan.Base==report.Plan.Base);
            selected=card;
            imported=report;
            prior=false;
            busy=false;
            Warning.Text="";
            Enter(card);
            Draw();
        }
        catch (Exception ex)
        {
            if (version==generation) Warning.Text="Could not open analysis. "+ex.Message;
        }
        finally { ImportButton.IsEnabled=Library.IsEnabled=true; }
    }
}
