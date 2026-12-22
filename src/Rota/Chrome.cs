using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using static Rota.Ui;

namespace Rota;

/// <summary>
/// One title bar for every Rota window: content runs up to the top edge and Rota draws the caption buttons itself.
/// The ones Windows draws live in the glass frame and vanish under an opaque window (the light theme is opaque),
/// so drawing our own keeps them visible in every theme and lets them match the app.
/// </summary>
internal static class Chrome
{
    private static readonly DependencyProperty DoneProperty = DependencyProperty.RegisterAttached("Done", typeof(bool), typeof(Chrome));

    public static void Apply(Window w)
    {
        if ((bool)w.GetValue(DoneProperty) || w.Content is not UIElement content) return;
        w.SetValue(DoneProperty, true);

        var chrome = WindowChrome.GetWindowChrome(w);
        var ownTitle = chrome is null; // a plain window: we also draw its icon and title
        chrome ??= new WindowChrome { CaptionHeight = 40, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(6) };
        chrome.UseAeroCaptionButtons = false;
        WindowChrome.SetWindowChrome(w, chrome);

        var root = new Grid();
        w.Content = null;
        if (ownTitle)
        {
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(chrome.CaptionHeight) });
            root.RowDefinitions.Add(new RowDefinition());
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/rota-256.png")), Width = 16, Height = 16 });
            var text = new TextBlock { Margin = new Thickness(10, 0, 0, 0), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Window.Title)) { Source = w });
            title.Children.Add(text);
            root.Children.Add(title);
            Grid.SetRow((FrameworkElement)content, 1);
        }
        root.Children.Add(content);
        var buttons = Buttons(w, chrome.CaptionHeight);
        Grid.SetRowSpan(buttons, 2);
        root.Children.Add(buttons);
        w.Content = root;

        // Maximized windows overhang the screen by the resize border; pad so nothing is cut off.
        void Fit() => root.Margin = w.WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        w.StateChanged += (_, _) => Fit();
        Fit();
    }

    private static StackPanel Buttons(Window w, double height)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        var resizable = w.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        if (w.Owner is null && w.ResizeMode != ResizeMode.NoResize)
            panel.Children.Add(Button("\uE921", T("Minimize", "Simge durumuna küçült"), height, false, () => w.WindowState = WindowState.Minimized));
        if (resizable)
        {
            var max = Button("\uE922", T("Maximize", "Ekranı kapla"), height, false, () => w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            w.StateChanged += (_, _) =>
            {
                var big = w.WindowState == WindowState.Maximized;
                ((TextBlock)max.Content).Text = big ? "\uE923" : "\uE922";
                max.ToolTip = big ? T("Restore", "Önceki boyut") : T("Maximize", "Ekranı kapla");
            };
            panel.Children.Add(max);
        }
        panel.Children.Add(Button("\uE8BB", T("Close", "Kapat"), height, true, w.Close));
        return panel;
    }

    private static Button Button(string glyph, string name, double height, bool close, Action act)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10 },
            Width = 46, Height = Math.Min(height, 40), ToolTip = name, Focusable = false,
            Style = (Style)Application.Current.FindResource(close ? "CaptionCloseButton" : "CaptionButton"),
        };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => act();
        return b;
    }
}
