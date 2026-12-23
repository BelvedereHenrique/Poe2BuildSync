namespace Poe2BuildSync;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        _ = Task.Run(() =>
        {
            try
            {
                if (Crafting.ProjectStore.Tablets.Exists) Crafting.TabletAnalysis.Shared.Recover();
            }
            // Opening Tablet Analysis retries recovery and reports storage errors inline.
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Tablet recovery failed. {0}", ex.Message); }
        });
    }
}

public static class ButtonPresentation
{
    public static readonly System.Windows.DependencyProperty RichContentProperty =
        System.Windows.DependencyProperty.RegisterAttached("RichContent", typeof(bool), typeof(ButtonPresentation));

    public static bool GetRichContent(System.Windows.DependencyObject element) => (bool)element.GetValue(RichContentProperty);
    public static void SetRichContent(System.Windows.DependencyObject element, bool value) => element.SetValue(RichContentProperty,value);
}
