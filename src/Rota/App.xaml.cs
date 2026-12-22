using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static Rota.Ui;

namespace Rota;

public partial class App : Application
{
    private State? _state;
    private System.Windows.Forms.NotifyIcon? _tray;
    private DateOnly _notified;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((w, _) => Paint((Window)w)));
        ApplyPalette();
        // Theme changes reach WPF a moment after the setting; repaint after that so no brush is left from the old theme.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(ApplyPalette, DispatcherPriority.ContextIdle);
        if (args.Contains("--daily") || args.Contains("--find-jobs")) { _ = Daily(); return; }
        var view = Array.IndexOf(args, "--view") is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        // --demo opens sample mode (for screenshots); it never touches real data.
        _state = new State(demo: args.Contains("--demo"));
        var main = new MainWindow(_state, view);
        MainWindow = main;
        main.Show();

        if (!args.Contains("--quiet"))
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
            timer.Tick += (_, _) => Notify();
            timer.Start();
            main.ContentRendered += (_, _) => Notify();
        }
    }

    /// <summary>Rota's violet: light lavender on dark windows, deep violet on light ones, so it always reads.</summary>
    private void ApplyPalette()
    {
        var dark = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        System.Windows.Media.Color C(string hex) => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        Resources["Accent"] = new System.Windows.Media.SolidColorBrush(C(dark ? "#B9A3FF" : "#4B2FB0"));
        Resources["AccentSoft"] = new System.Windows.Media.SolidColorBrush(C(dark ? "#33B9A3FF" : "#1F4B2FB0"));
        Resources["OnAccent"] = new System.Windows.Media.SolidColorBrush(C(dark ? "#1E1250" : "#FFFFFF"));
        // Windows' own controls (check boxes, toggles, selection) take Rota's violet too, not the system colour.
        var fill = C(dark ? "#B9A3FF" : "#4B2FB0");
        foreach (var k in new[] { "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush", "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush" })
            Resources[k] = new System.Windows.Media.SolidColorBrush(fill) { Opacity = k.Contains("Secondary") ? 0.9 : k.Contains("Tertiary") ? 0.8 : 1 };
        foreach (var k in new[] { "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed",
                                  "CheckBoxCheckBackgroundStrokeChecked", "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed",
                                  "TextControlElevationBorderFocusedBrush", "TextControlBorderBrushFocused", "ComboBoxBorderBrushFocused", "CalendarViewSelectedBorderBrush", "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedFillPointerOver", "SliderTrackValueFill", "SliderThumbBackground" })
            Resources[k] = new System.Windows.Media.SolidColorBrush(fill);
        Resources["CheckBoxCheckGlyphForegroundChecked"] = new System.Windows.Media.SolidColorBrush(C(dark ? "#1E1250" : "#FFFFFF"));
        Resources["TextOnAccentFillColorPrimaryBrush"] = new System.Windows.Media.SolidColorBrush(C(dark ? "#1E1250" : "#FFFFFF"));
        // Light theme: a calm, slightly cool grey instead of glass. Mica over a warm wallpaper turned the window
        // cream and bright; this sits lower and lets the white cards and dark text carry the contrast.
        // Both themes paint a solid canvas: under glass Windows still drew its own caption buttons beside Rota's.
        _canvas = new System.Windows.Media.SolidColorBrush(C(dark ? "#1D1C22" : "#ECEBF0"));
        _dark = dark;
        foreach (Window w in Windows) Paint(w);
        (MainWindow as MainWindow)?.Refresh();
    }

    private System.Windows.Media.Brush? _canvas;
    private bool? _dark;

    private void Paint(Window w)
    {
        Chrome.Apply(w);
        if (_canvas is not null) w.Background = _canvas;
        else if (_dark == true) w.ClearValue(Control.BackgroundProperty);
    }

    /// <summary>
    /// The morning check, without a window: follow-ups that are due and, if turned on, a job search.
    /// One notification for both; nothing when there is nothing to say. Clicking it opens Rota.
    /// </summary>
    private async Task Daily()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var lines = new List<string>();
            // An open Rota already reminds by itself; only the search is left to do then.
            var open = System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName).Length > 1;
            if (!open)
            {
                var state = new State(demo: false);
                await Finder.CheckSavedAsync(state, CancellationToken.None);
                var due = state.Apps.Select(state.Next).Count(n => n is not null && n.Due <= state.Today);
                if (due > 0) lines.Add(T($"{due} follow-up(s) due", $"{due} takip zamanı geldi"));
            }
            Finder.Load();
            var set = Finder.Data.Settings;
            if (set.SetupDone && set.DailyScan)
            {
                var report = await Finder.ScanAsync(_ => { }, CancellationToken.None);
                if (report?.NewLeads.Count is > 0 and var n) lines.Add(T($"{n} new job(s)", $"{n} yeni ilan"));
            }
            if (lines.Count == 0) return;
            using var tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = Rota.Core.AppId.Name, Visible = true };
            tray.BalloonTipClicked += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
            tray.ShowBalloonTip(10000, Rota.Core.AppId.Name, string.Join(" · ", lines), System.Windows.Forms.ToolTipIcon.None);
            await Task.Delay(12000);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Finder.Log("Günlük kontrol hatası: " + ex.Message); }
        finally { Shutdown(); }
    }

    /// <summary>One Windows notification a day when something is due, while Rota is open.</summary>
    private void Notify()
    {
        if (_state is null || _state.IsDemo || _notified == _state.Today) return;
        var due = _state.Apps.Select(_state.Next).Count(n => n is not null && n.Due <= _state.Today);
        if (due == 0) return;
        _notified = _state.Today;
        _tray ??= new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = Rota.Core.AppId.Name,
            Visible = true,
        };
        _tray.BalloonTipClicked += (_, _) => { MainWindow?.Activate(); };
        _tray.ShowBalloonTip(8000, Rota.Core.AppId.Name, T($"{due} thing(s) need you today.", $"Bugün {due} iş seni bekliyor."), System.Windows.Forms.ToolTipIcon.None);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }
}
