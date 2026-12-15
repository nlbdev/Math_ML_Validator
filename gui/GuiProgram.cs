// ============================================================
// GuiProgram.cs
// Start-up of the window (WinForms) for the MathML validator.
//
// Usage: MathML_Validator_GUI.exe [--folder <path>]
//   --folder  the folder with the EPUB files and rules.txt,
//             groups.txt and settings.txt. Default:
//             C:\mathml_validator, the folder the console
//             program uses.
// ============================================================

namespace MathML_Validator_GUI;

/// <summary>
/// Starts the window and shows unexpected errors instead of closing it.
/// </summary>
static class GuiProgram
{
    /// <summary>The folder the console program uses; the window starts there unless --folder says otherwise</summary>
    const string DefaultFolder = @"C:\mathml_validator";

    [STAThread]
    static void Main(string[] args)
    {
        var folder = DefaultFolder;
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], "--folder", StringComparison.OrdinalIgnoreCase)) folder = args[i + 1];

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // Show unexpected errors in a message instead of closing the window
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => ShowError(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => { if (e.ExceptionObject is Exception ex) ShowError(ex); };

        Application.Run(new MainForm(folder));
    }

    static void ShowError(Exception ex) =>
        MessageBox.Show("Something went wrong:\n\n" + ex.Message, "MathML Validator", MessageBoxButtons.OK, MessageBoxIcon.Error);
}
