using Gtk;

namespace Ovid;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--version"))
        {
            Console.WriteLine($"Ovid {typeof(Program).Assembly.GetName().Version?.ToString(3)}");
            return 0;
        }

        FontLoader.RegisterBundledFonts();
        Application.Init("ovid", ref args);
        Theme.Apply();

        var window = new MainWindow();
        window.ShowAll();
        Application.Run();
        return 0;
    }
}
