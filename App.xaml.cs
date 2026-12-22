namespace Poe2BuildSync;

public partial class App : System.Windows.Application
{
}

public static class ButtonPresentation
{
    public static readonly System.Windows.DependencyProperty RichContentProperty =
        System.Windows.DependencyProperty.RegisterAttached("RichContent", typeof(bool), typeof(ButtonPresentation));

    public static bool GetRichContent(System.Windows.DependencyObject element) => (bool)element.GetValue(RichContentProperty);
    public static void SetRichContent(System.Windows.DependencyObject element, bool value) => element.SetValue(RichContentProperty,value);
}
