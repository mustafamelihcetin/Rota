using System.Windows;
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
            Text = "Rota",
            Visible = true,
        };
        _tray.BalloonTipClicked += (_, _) => { MainWindow?.Activate(); };
        _tray.ShowBalloonTip(8000, "Rota", T($"{due} thing(s) need you today.", $"Bugün {due} iş seni bekliyor."), System.Windows.Forms.ToolTipIcon.None);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }
}
