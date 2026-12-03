using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class Setup
{
    private const string Title = "Native Splash Switch Setup";
    private const string Module = "native_splash_switch";
    private static readonly string[] ModuleFiles = { "__init__.py", "manual.html" };
    private static readonly string[] AssetFiles = { "Krita Splash Switch.exe", "splash.kra", "splash.png" };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string from, string to, int flags);

    [STAThread]
    private static int Main(string[] args)
    {
#if TESTING
        if (args.Length == 2 && args[0] == "--fixture-install")
        {
            Install(args[1]);
            return 0;
        }
#endif
        if (args.Length != 0)
            return 2;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            RequireClosedKrita();
            if (MessageBox.Show(
                    "Install or update Native Splash Switch for this Windows account?\r\n" +
                    "Existing artwork and author credits will be kept.",
                    Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return 0;
            RequireClosedKrita();
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "krita", "pykrita");
            string assets = Install(root);
            MessageBox.Show("Installed. Open Krita and activate Native Splash Switch in " +
                "Settings → Configure Krita → Python Plugin Manager. Restart after activating it.\r\n\r\n" +
                "Artwork folder:\r\n" + assets, Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static void RequireClosedKrita()
    {
        var processes = Process.GetProcessesByName("krita");
        try
        {
            foreach (var process in processes)
                if (!process.HasExited)
                    throw new InvalidOperationException("Close all Krita windows and run Setup again.");
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private static string Install(string root)
    {
        string module = Path.Combine(root, Module);
        string config = Path.Combine(module, "assets-path.txt");
        string assets = File.Exists(config)
            ? File.ReadAllText(config, Encoding.UTF8).Trim()
            : Path.Combine(module, "assets");
        if (!Path.IsPathRooted(assets) || (File.Exists(config) &&
                (!Directory.Exists(assets) || !string.Equals(
                    Path.GetFullPath(assets), assets, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("The existing artwork folder is invalid. Check " + config);

        using (var stream = typeof(Setup).Assembly.GetManifestResourceStream("PluginPackage.zip"))
        using (var package = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            Directory.CreateDirectory(module);
            Directory.CreateDirectory(assets);
            foreach (string name in AssetFiles)
                CopyEntry(package, Module + "/assets/" + name, Path.Combine(assets, name),
                    name.EndsWith(".exe", StringComparison.Ordinal));
            foreach (string name in ModuleFiles)
                CopyEntry(package, Module + "/" + name, Path.Combine(module, name), true);
            CopyEntry(package, Module + ".desktop", Path.Combine(root, Module + ".desktop"), true);
        }
        return assets;
    }

    private static void CopyEntry(ZipArchive package, string entryName, string outputPath, bool replace)
    {
        if (!replace && File.Exists(outputPath))
            return;
        var entry = package.GetEntry(entryName);
        if (entry == null)
            throw new InvalidDataException("Missing installer file: " + entryName);
        string stage = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var input = entry.Open())
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
            const int writeThrough = 8;
            const int replaceExisting = 1;
            if (!MoveFileEx(stage, outputPath, writeThrough | (replace ? replaceExisting : 0)))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not install " + outputPath);
        }
        finally
        {
            File.Delete(stage);
        }
    }
}
