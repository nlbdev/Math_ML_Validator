// ============================================================
// Program.cs
// MathML Validator for EPUB files — Entry Point
//
// This program scans a fixed input folder for .epub files,
// validates their MathML content against a set of rules,
// and produces JSON and HTML reports for each file.
//
// Key behaviors:
//   - Reads optional rules.txt to filter which tests to run,
//     or a group from groups.txt when settings.txt names one
//   - Skips EPUB files that already have a generated HTML summary,
//     unless settings.txt says overwrite_reports = yes
//   - Writes per-file JSON and HTML reports to output folders,
//     plus a source page for each entry with issues (in src\<name>
//     next to the summaries); the summary's line numbers link to them
//
// Split across:
//   - Program.cs          : entry point (fixed folder and settings.txt)
//   - ValidatorRunner.cs  : the run loop, shared with the window in gui\
//   - Models.cs           : EpubReport and IssueEntry data classes
//   - RulesLoader.cs      : loads and filters test rules from rules.txt
//   - EpubValidator.cs    : validates a single ZIP entry for MathML issues
//   - XmlHelpers.cs       : XML serialization and text search utilities
//   - HtmlReportWriter.cs : HTML summary page generation
// ============================================================

using System.IO;

class Program
{
    // Fixed input folder; the reports go to report\json and report\html inside it
    static string inputFolder = @"C:\mathml_validator";

    // Path to the optional settings file that can set the filter, the group and overwrite_reports
    static string settingsFile = Path.Combine(inputFolder, "settings.txt");

    // Run settings. Set here in code, or in settings.txt (settings.txt wins when it gives a value):
    //   library = tibi / language = no / mathml_version = MathML3  — run only the rules tagged with these.
    //       null or empty = no filtering (previous behaviour: run every active rule).
    //   group = tibi-basic  — run the rules of this group in groups.txt instead of rules.txt.
    //   overwrite_reports = yes  — check every EPUB again and rewrite its reports.
    //       false = skip EPUBs that already have a summary HTML (previous behaviour).
    static RunSettings settings = new RunSettings
    {
        Library = null,
        Language = null,
        MathMLVersion = null,
        Group = null,
        OverwriteReports = false
    };

    /// <summary>
    /// Entry point. Reads settings.txt, then checks every EPUB in the input folder
    /// and writes the JSON and HTML reports (see ValidatorRunner).
    /// </summary>
    /// <returns>Exit code: 0 = success, 2 = input folder missing or the group setting is wrong</returns>
    static int Main()
    {
        // Optional settings.txt overrides for the filter, the group and overwrite_reports
        RulesLoader.LoadSettings(settingsFile, settings);

        // Select the rules, check every EPUB and write the reports
        return ValidatorRunner.Run(inputFolder, settings);
    }
}
