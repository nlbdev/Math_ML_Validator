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
//   - Program.cs          : entry point and orchestration
//   - Models.cs           : EpubReport and IssueEntry data classes
//   - RulesLoader.cs      : loads and filters test rules from rules.txt
//   - EpubValidator.cs    : validates a single ZIP entry for MathML issues
//   - XmlHelpers.cs       : XML serialization and text search utilities
//   - HtmlReportWriter.cs : HTML summary page generation
// ============================================================

using Math_ML_Validator;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using static System.Net.Mime.MediaTypeNames;
using static System.Runtime.InteropServices.JavaScript.JSType;
using static Math_ML_Validator.Tests;

class Program
{
    // Fixed folders — paths used throughout the program for input, JSON output, and HTML output
    static string inputFolder = @"C:\mathml_validator";
    static string jsonFolder = @"C:\mathml_validator\report\json";
    static string htmlFolder = @"C:\mathml_validator\report\html";

    // Path to the optional rules file that controls which tests are active
    static string rulesFile = Path.Combine(inputFolder, "rules.txt");

    // Path to the optional groups file: named groups of rule IDs, chosen with "group =" in settings.txt
    static string groupsFile = Path.Combine(inputFolder, "groups.txt");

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
    /// Entry point. Loads optional rules, discovers EPUB files, validates each one,
    /// and writes JSON + HTML reports.
    /// </summary>
    /// <returns>Exit code: 0 = success, 2 = input folder missing or the group setting is wrong</returns>
    static int Main()
    {
        // Optional settings.txt overrides for the filter, the group and overwrite_reports
        RulesLoader.LoadSettings(settingsFile, settings);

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
        var epubFiles = Directory.EnumerateFiles(inputFolder, "*.epub", SearchOption.AllDirectories).ToList();
        if (!epubFiles.Any())
        {
            Console.WriteLine("No .epub files found.");
            return 0;
        }

        // Process each EPUB file individually
        foreach (var epubPath in epubFiles)
        {
            var fileName = Path.GetFileName(epubPath);
            var safeName = HtmlReportWriter.MakeSafeFileName(Path.GetFileNameWithoutExtension(fileName));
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
                    continue;
                }
                Console.WriteLine($"Overwriting report for {fileName} (overwrite_reports = yes)");
            }

            Console.WriteLine($"Processing: {fileName}");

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

            try
            {
                // Serialize the report to indented JSON and write the HTML summary page
                var j = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(jsonPath, j);
                HtmlReportWriter.WriteHtmlSummary(report, htmlPath, sourcePages);
                Console.WriteLine($"  JSON saved: {jsonPath}");
                Console.WriteLine($"  HTML saved: {htmlPath}");
                if (sourcePages.Count > 0) Console.WriteLine($"  Source pages: {sourcePages.Count} in {sourceFolder}");
            }
            catch (Exception exWrite)
            {
                Console.WriteLine($"Failed to write report for {fileName}: {exWrite.Message}");
            }
        }

        Console.WriteLine("All done.");
        return 0;
    }
}
