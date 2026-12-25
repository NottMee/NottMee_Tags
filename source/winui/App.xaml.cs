using Microsoft.UI.Xaml;

namespace NottMee.Tags.WinUI;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        try
        {
            InitializeComponent();
            UnhandledException += (_, e) => WriteStartupError(e.Exception);
        }
        catch (Exception ex)
        {
            WriteStartupError(ex);
            throw;
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception ex)
        {
            WriteStartupError(ex);
            throw;
        }
    }

    private static void WriteStartupError(Exception exception)
    {
        try
        {
            File.WriteAllText(
                Path.Combine(AppContext.BaseDirectory, "winui-startup.log"),
                DateTimeOffset.Now.ToString("O") + Environment.NewLine + exception,
                new System.Text.UTF8Encoding(false));
        }
        catch
        {
        }
    }
}
