using System.Runtime.InteropServices;

namespace Ovid;

/// <summary>
/// Makes the bundled fonts (Courier Prime, VT323, Liberation Serif) available to GTK without installing
/// them system-wide: they are unpacked to ~/.cache/ovid/fonts and handed to fontconfig for this process only.
/// </summary>
internal static class FontLoader
{
    [DllImport("libfontconfig.so.1")]
    private static extern int FcConfigAppFontAddFile(IntPtr config, [MarshalAs(UnmanagedType.LPUTF8Str)] string file);

    public static void RegisterBundledFonts()
    {
        try
        {
            var cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            if (string.IsNullOrWhiteSpace(cache))
                cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
            var dir = Path.Combine(cache, "ovid", "fonts");
            Directory.CreateDirectory(dir);

            var asm = typeof(FontLoader).Assembly;
            foreach (var res in asm.GetManifestResourceNames().Where(r => r.StartsWith("Ovid.Fonts.")))
            {
                var file = Path.Combine(dir, res["Ovid.Fonts.".Length..]);
                using var stream = asm.GetManifestResourceStream(res)!;
                if (!File.Exists(file) || new FileInfo(file).Length != stream.Length)
                {
                    using var outFile = File.Create(file);
                    stream.CopyTo(outFile);
                }
                FcConfigAppFontAddFile(IntPtr.Zero, file);
            }
        }
        catch (Exception e)
        {
            // Without the bundled fonts Ovid still works with system fallbacks.
            Console.Error.WriteLine($"ovid: could not load bundled fonts: {e.Message}");
        }
    }
}
