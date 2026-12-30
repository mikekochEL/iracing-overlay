using System.Windows;

namespace RaceOverlay;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        MainWindow = new HomeWindow();
        MainWindow.Show();
    }
}
