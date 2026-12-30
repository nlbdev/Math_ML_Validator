// ============================================================
// ValidatorRunner.cs
// The run loop, shared by the console program (Program.cs) and
// the window (gui\).
//
// Selects the rules (a group from groups.txt or rules.txt, then
// the library/language/MathML version filter), checks each EPUB
// in the folder and writes its JSON report, HTML summary and
// source pages. Messages go to the console; the window sends the
// console output to its log.
// ============================================================

using Math_ML_Validator;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using static Math_ML_Validator.Tests;

/// <summary>
/// What is happening to one EPUB in a run.
/// </summary>
enum EpubStatus
{
    /// <summary>The book is being checked now</summary>
    Checking,

    /// <summary>Skipped, because its summary HTML already exists and overwrite_reports is off</summary>
    Skipped,

    /// <summary>Checked, and its reports were written</summary>
    Done,

    /// <summary>Checked, but its reports could not be written (the reason is in the log)</summary>
    ReportNotWritten
}

/// <summary>
/// The progress of one EPUB in a run, reported when the book starts and when it is finished.
/// </summary>
class EpubResult
{
    /// <summary>Full path of the EPUB file</summary>
    public string EpubPath { get; set; } = "";

    /// <summary>What is happening to the book</summary>
    public EpubStatus Status { get; set; }

    /// <summary>The number of issues found (for Done and ReportNotWritten)</summary>
    public int IssueCount { get; set; }

    /// <summary>The position of the book in this run, starting at 1</summary>
    public int Index { get; set; }

    /// <summary>The number of books in this run</summary>
    public int Total { get; set; }
}

/// <summary>
/// Runs a check: selects the rules, checks the EPUB files and writes their reports.
/// </summary>
static class ValidatorRunner
{
    /// <summary>The folder for the JSON reports inside the input folder</summary>
    public static string JsonFolder(string inputFolder) => Path.Combine(inputFolder, "report", "json");

    /// <summary>The folder for the HTML summaries (and the src folder with the source pages) inside the input folder</summary>
    public static string HtmlFolder(string inputFolder) => Path.Combine(inputFolder, "report", "html");

    /// <summary>The path of an EPUB's summary HTML: the same path the run writes</summary>
    public static string SummaryPath(string inputFolder, string epubPath) =>
        Path.Combine(HtmlFolder(inputFolder), SafeName(epubPath) + "_summary.html");

    /// <summary>All EPUB files in the input folder and its subfolders, in the order the run checks them</summary>
    public static List<string> FindEpubs(string inputFolder) =>
        Directory.EnumerateFiles(inputFolder, "*.epub", SearchOption.AllDirectories).ToList();

    /// <summary>The name of an EPUB's reports: its file name without the extension, made safe for file names</summary>
    static string SafeName(string epubPath) => HtmlReportWriter.MakeSafeFileName(Path.GetFileNameWithoutExtension(epubPath));

    /// <summary>
    /// Checks the EPUB files in the input folder and writes their JSON and HTML reports and source pages.
    /// </summary>
    /// <param name="inputFolder">The folder with the EPUB files and rules.txt, groups.txt and settings.txt</param>
    /// <param name="settings">The run settings: group, library/language/MathML version filter and overwrite_reports</param>
    /// <param name="onlyEpubs">Check only these EPUB files (full paths, as FindEpubs gives them); null = all of them</param>
    /// <param name="progress">Told when each book starts and when it is finished; may be null</param>
    /// <param name="cancel">Stops the run before the next book; the book being checked is finished first</param>
    /// <returns>Exit code: 0 = success, 2 = input folder missing or the group setting is wrong</returns>
    public static int Run(string inputFolder, RunSettings settings, ICollection<string>? onlyEpubs = null,
                          IProgress<EpubResult>? progress = null, CancellationToken cancel = default)
    {
        // The report folders inside the input folder
        var jsonFolder = JsonFolder(inputFolder);
        var htmlFolder = HtmlFolder(inputFolder);

        // Path to the optional rules file that controls which tests are active
        var rulesFile = Path.Combine(inputFolder, "rules.txt");

        // Path to the optional groups file: named groups of rule IDs, chosen with "group =" in settings.txt
        var groupsFile = Path.Combine(inputFolder, "groups.txt");

        // Load active test rules from the group or rules.txt, then keep only those matching the requested filters
        List<TestRule>? ActiveTests = RulesLoader.Load(rulesFile, groupsFile, htmlFolder, settings);
        if (ActiveTests == null)
        {
            // The group setting is wrong; RulesLoader has printed why
            return 2;
        }

        // What this run used, shown at the top of every report
        var runInfo = new RunInfo
        {
            Group = string.IsNullOrWhiteSpace(settings.Group) ? null : settings.Group.Trim(),
            Library = string.IsNullOrWhiteSpace(settings.Library) ? null : settings.Library.Trim(),
            Language = string.IsNullOrWhiteSpace(settings.Language) ? null : settings.Language.Trim(),
            MathMLVersion = string.IsNullOrWhiteSpace(settings.MathMLVersion) ? null : settings.MathMLVersion.Trim(),
            RuleIds = ActiveTests.Select(t => t.Id).ToList(),
            RulesAvailable = TESTS.Count,
            Date = DateTime.Now
        };

        // Verify the input folder exists before proceeding
        if (!Directory.Exists(inputFolder))
        {
            Console.WriteLine($"Input folder not found: {inputFolder}");
            return 2;
        }

        // Ensure output directories exist (creates them if they don't)
        Directory.CreateDirectory(jsonFolder);
        Directory.CreateDirectory(htmlFolder);

        // Discover all .epub files recursively under the input folder
        var epubFiles = FindEpubs(inputFolder);
        if (!epubFiles.Any())
        {
            Console.WriteLine("No .epub files found.");
            return 0;
        }

        // The window can check only some of the books
        if (onlyEpubs != null)
        {
            var wanted = new HashSet<string>(onlyEpubs, StringComparer.OrdinalIgnoreCase);
            epubFiles = epubFiles.Where(wanted.Contains).ToList();
            if (!epubFiles.Any())
            {
                Console.WriteLine("None of the chosen .epub files were found.");
                return 0;
            }
        }

        // Tell the window what is happening to a book
        int index = 0;
        void Report(string epubPath, EpubStatus status, int issueCount = 0) =>
            progress?.Report(new EpubResult { EpubPath = epubPath, Status = status, IssueCount = issueCount, Index = index, Total = epubFiles.Count });

        // Process each EPUB file individually
        foreach (var epubPath in epubFiles)
        {
            // Stop between books when the window asks to; the book before this one was finished
            if (cancel.IsCancellationRequested)
            {
                Console.WriteLine($"Stopped after {index} of {epubFiles.Count} file(s).");
                return 0;
            }
            index++;

            var fileName = Path.GetFileName(epubPath);
            var safeName = SafeName(epubPath);
            var jsonPath = Path.Combine(jsonFolder, safeName + ".report.json");
            var htmlPath = Path.Combine(htmlFolder, safeName + "_summary.html");

            // Source pages: one per entry with issues, in src\<name> next to the summaries.
            // The summary's line numbers link to them. Old pages are overwritten, never deleted.
            var sourceFolder = Path.Combine(htmlFolder, "src", safeName);
            var sourceLink = "src/" + safeName;   // the same folder, as a link from the summary

            // If corresponding summary HTML already exists, skip validation (unless overwrite_reports = yes)
            if (File.Exists(htmlPath))
            {
                if (!settings.OverwriteReports)
                {
                    Console.WriteLine($"Skipping {fileName} because summary already exists: {htmlPath}");
                    Report(epubPath, EpubStatus.Skipped);
                    continue;
                }
                Console.WriteLine($"Overwriting report for {fileName} (overwrite_reports = yes)");
            }

            Console.WriteLine($"Processing: {fileName}");
            Report(epubPath, EpubStatus.Checking);

            // Initialize a new report object for this EPUB
            var report = new EpubReport { FileName = fileName, FilePath = epubPath, Run = runInfo, Issues = new List<IssueEntry>() };

            // Entry path → its source page (relative to the summary), and the page names used so far
            var sourcePages = new Dictionary<string, string>();
            var usedPageNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // Open the EPUB (which is a ZIP archive) and iterate relevant document entries
                using var zip = ZipFile.OpenRead(epubPath);
                var entries = zip.Entries
                    .Where(e => !e.FullName.EndsWith("/") &&
                                (e.FullName.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase)
                                 || e.FullName.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                                 || e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                // Validate each qualifying entry and collect any issues
                foreach (var entry in entries)
                {
                    try
                    {
                        var entryIssues = EpubValidator.ValidateEntry(entry, ActiveTests);
                        report.Issues.AddRange(entryIssues);

                        // Write the source page that this entry's line numbers link to
                        if (entryIssues.Any(i => i.Line > 0))
                        {
                            try
                            {
                                Directory.CreateDirectory(sourceFolder);
                                var pageName = HtmlReportWriter.SourcePageName(entry.FullName, usedPageNames);
                                HtmlReportWriter.WriteSourcePage(Path.Combine(sourceFolder, pageName), fileName, entry.FullName,
                                                                 "../../" + Path.GetFileName(htmlPath), EpubValidator.ReadText(entry), entryIssues);
                                sourcePages[entry.FullName] = sourceLink + "/" + pageName;
                            }
                            catch (Exception exPage)
                            {
                                // The report is still written; only this entry's line numbers get no link
                                Console.WriteLine($"  Could not write the source page for {entry.FullName}: {exPage.Message}");
                            }
                        }
                    }
                    catch (Exception exEntry)
                    {
                        // If a single entry fails to validate, record the error and continue with others
                        report.Issues.Add(new IssueEntry
                        {
                            EntryPath = entry.FullName,
                            TestId = "entry-parse-error",
                            TestDesc = exEntry.Message,
                            Snippet = "",
                            ExactNode = "",
                            Line = 0,
                            Column = 0
                        });
                    }
                }
            }
            catch (Exception exZip)
            {
                // If the entire EPUB ZIP cannot be opened, record a top-level error for this file
                report.Issues.Add(new IssueEntry
                {
                    EntryPath = "",
                    TestId = "epub-open-error",
                    TestDesc = exZip.Message,
                    Snippet = "",
                    ExactNode = "",
                    Line = 0,
                    Column = 0
                });
            }

            bool written = false;
            try
            {
                // Serialize the report to indented JSON and write the HTML summary page
                var j = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(jsonPath, j);
                HtmlReportWriter.WriteHtmlSummary(report, htmlPath, sourcePages);
                Console.WriteLine($"  JSON saved: {jsonPath}");
                Console.WriteLine($"  HTML saved: {htmlPath}");
                if (sourcePages.Count > 0) Console.WriteLine($"  Source pages: {sourcePages.Count} in {sourceFolder}");
                written = true;
            }
            catch (Exception exWrite)
            {
                Console.WriteLine($"Failed to write report for {fileName}: {exWrite.Message}");
            }
            Report(epubPath, written ? EpubStatus.Done : EpubStatus.ReportNotWritten, report.Issues.Count);
        }

        Console.WriteLine("All done.");
        return 0;
    }
}
