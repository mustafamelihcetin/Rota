using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Rota;

/// <summary>Rota's own question box, in the app's look (same family as Kestrel): a rounded card, a tinted icon,
/// the question as a title, details under it. Same shape as MessageBox.Show, so call sites read the same.</summary>
public sealed class Dialog : Window
{
    MessageBoxResult _result;
    static string T(string en, string tr) => Ui.T(en, tr);

    Dialog(Window? owner, string text, string caption, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult def)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = owner is null;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = caption;
        if (owner is { IsVisible: true }) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // A caption other than the app's name is the title; otherwise the first paragraph is.
        bool own = caption != "Rota" && !string.IsNullOrWhiteSpace(caption);
        var parts = text.Split("\n\n", 2);
        string title = own ? caption : parts[0];
        string body = own ? text : parts.Length > 1 ? parts[1] : "";

        var (glyph, brush) = image switch
        {
            MessageBoxImage.Warning => ("", "SystemFillColorCautionBrush"),
            MessageBoxImage.Error => ("", "SystemFillColorCriticalBrush"),
            MessageBoxImage.Question => ("", "AccentFillColorDefaultBrush"),
            _ => ("", "AccentFillColorDefaultBrush"),
        };
        var stack = new StackPanel { Margin = new Thickness(28, 26, 28, 22), MaxWidth = 460 };
        var tint = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Opacity = 0.16 };
        tint.SetResourceReference(Border.BackgroundProperty, brush);
        var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
        var tile = new Grid { Width = 40, Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
        tile.Children.Add(tint);
        tile.Children.Add(icon);
        stack.Children.Add(tile);
        var t = new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        stack.Children.Add(t);
        if (body.Length > 0)
        {
            var b = new TextBlock { Text = body, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 21 };
            b.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            stack.Children.Add(new ScrollViewer { Content = b, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        (MessageBoxResult r, string label)[] choices = buttons switch
        {
            MessageBoxButton.OKCancel => [(MessageBoxResult.Cancel, T("Cancel", "Vazgeç")), (MessageBoxResult.OK, T("Continue", "Devam et"))],
            MessageBoxButton.YesNo => [(MessageBoxResult.No, T("No", "Hayır")), (MessageBoxResult.Yes, T("Yes", "Evet"))],
            MessageBoxButton.YesNoCancel => [(MessageBoxResult.Cancel, T("Cancel", "Vazgeç")), (MessageBoxResult.No, T("No", "Hayır")), (MessageBoxResult.Yes, T("Yes", "Evet"))],
            _ => [(MessageBoxResult.OK, T("OK", "Tamam"))],
        };
        // Escape and closing mean the cautious answer; Enter means the default.
        var cautious = choices[0].r;
        _result = buttons == MessageBoxButton.OK ? MessageBoxResult.OK : cautious;
        var primary = def == MessageBoxResult.None ? choices[^1].r : def;
        foreach (var (r, label) in choices)
        {
            var btn = new Button { Content = label, MinWidth = 104, Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(8, 0, 0, 0), IsDefault = r == primary, IsCancel = r == cautious };
            if (r == choices[^1].r && Application.Current.TryFindResource("AccentButtonStyle") is Style s) btn.Style = s;
            btn.Click += (_, _) => { _result = r; Close(); };
            row.Children.Add(btn);
        }
        stack.Children.Add(row);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = stack, Margin = new Thickness(24),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.35 },
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
        };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Content = card;
        System.Windows.Automation.AutomationProperties.SetName(this, title);

        if (SystemParameters.ClientAreaAnimation)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Opacity = 0;
            Loaded += (_, _) =>
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                var sc = (ScaleTransform)card.RenderTransform;
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            };
        }
    }

    public static MessageBoxResult Show(Window? owner, string text, string caption = "Rota", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.Information, MessageBoxResult def = MessageBoxResult.None)
    {
        var d = new Dialog(owner, text, caption, buttons, image, def);
        d.ShowDialog();
        return d._result;
    }

    public static MessageBoxResult Show(string text, string caption = "Rota", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.Information, MessageBoxResult def = MessageBoxResult.None) =>
        Show(Application.Current?.MainWindow, text, caption, buttons, image, def);
}
