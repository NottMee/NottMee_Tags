using Microsoft.UI.Xaml;
using System.Reflection;
using System.Text;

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
            _window = new MainWindow(GetPendingFile(args.Arguments));
            _window.Activate();
        }
        catch (Exception ex)
        {
            WriteStartupError(ex);
            throw;
        }
    }

    private static string GetPendingFile(string arguments)
    {
        const string flag = "--open-list";
        var index = arguments.IndexOf(flag, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return "";
        var value = arguments[(index + flag.Length)..].TrimStart(' ', (char)9);
        var quoteStart = value.IndexOf('"');
        if (quoteStart >= 0)
        {
            var quoteEnd = value.IndexOf('"', quoteStart + 1);
            return quoteEnd > quoteStart ? value[(quoteStart + 1)..quoteEnd] : "";
        }
        var space = value.IndexOf(' ');
        return space < 0 ? value : value[..space];
    }

    private static void WriteStartupError(Exception exception)
    {
        try
        {
            var details = new StringBuilder();
            details.AppendLine(DateTimeOffset.Now.ToString("O"));
            details.AppendLine(exception.ToString());
            details.AppendLine($"HRESULT=0x{exception.HResult:X8}");
            for (var type = exception.GetType(); type is not null; type = type.BaseType)
            {
                foreach (var name in new[] { "LineNumber", "LinePosition", "ErrorCode", "Message", "Source" })
                {
                    var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                    if (property is null) continue;
                    try { details.AppendLine($"{type.Name}.{name}={property.GetValue(exception)}"); } catch { }
                }
            }
            foreach (System.Collections.DictionaryEntry item in exception.Data)
                details.AppendLine($"Data[{item.Key}]={item.Value}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "winui-startup.log"), details.ToString(), new UTF8Encoding(false));
        }
        catch
        {
        }
    }
}
