using Avalonia;
using System;

namespace DynamicPdfForms.Desktop;

class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            // In headless environments (CI, Linux without display), gracefully fail
            Console.Error.WriteLine($"Desktop UI requires a display: {ex.Message}");
            Console.Error.WriteLine("Use 'dynpdf' CLI for headless/terminal operation.");
            Environment.Exit(1);
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
