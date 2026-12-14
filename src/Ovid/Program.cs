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
        GLib.Global.ProgramName = "ovid";      // matches ovid.desktop, so the dock shows the right icon
        Application.Init("ovid", ref args);
        SetAppIcon();
        Theme.Apply();

        // Test hook: collect garbage constantly to flush out GTK# object-lifetime bugs.
        if (Environment.GetEnvironmentVariable("OVID_DEBUG_GC") == "1") GLib.Timeout.Add(300, () => { GC.Collect(); GC.WaitForPendingFinalizers(); return true; });
        var window = new MainWindow();
        window.ShowAll();
        Application.Run();
        return 0;
    }

    /// <summary>The broken-column icon for the window and dock, even when Ovid isn't installed from the .deb.</summary>
    private static void SetAppIcon()
    {
        try
        {
            using var stream = typeof(Program).Assembly.GetManifestResourceStream("Ovid.icon.png");
            if (stream != null) Window.DefaultIcon = new Gdk.Pixbuf(stream);
        }
        catch (GLib.GException) { }
    }
}
