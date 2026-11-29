// ============================================================
// Models.cs
// Data model classes used across the MathML Validator.
//
// Contains:
//   - EpubReport  : top-level report for a single EPUB file
//   - IssueEntry  : a single MathML validation issue
//   - RunSettings : the settings read from settings.txt
//   - RunInfo     : which group, filters and rules a report was made with
// ============================================================

using System;
using System.Collections.Generic;

/// <summary>
/// Represents the validation report for a single EPUB file.
/// </summary>
class EpubReport
{
    /// <summary>The original file name of the EPUB (e.g. "book.epub")</summary>
    public string FileName { get; set; }

    /// <summary>The full file system path to the EPUB file</summary>
    public string FilePath { get; set; }

    /// <summary>Which group, filters and rules this report was made with (null if not known)</summary>
    public RunInfo? Run { get; set; }

    /// <summary>All validation issues found across the EPUB's entries</summary>
    public List<IssueEntry> Issues { get; set; }
}

/// <summary>
/// Represents a single MathML validation issue found within an EPUB entry.
/// </summary>
class IssueEntry
{
    /// <summary>The path of the entry within the EPUB ZIP where the issue was found</summary>
    public string EntryPath { get; set; }

    /// <summary>The rule ID that triggered this issue (e.g. "math-001")</summary>
    public string TestId { get; set; }

    /// <summary>Human-readable description of the violated rule</summary>
    public string TestDesc { get; set; }

    /// <summary>A surrounding context snippet of XML around the problematic node</summary>
    public string Snippet { get; set; }

    /// <summary>The exact serialized XML of the node that failed the rule</summary>
    public string ExactNode { get; set; }

    /// <summary>1-based line number of the issue within the entry file</summary>
    public int Line { get; set; }

    /// <summary>1-based column number of the issue within the entry file</summary>
    public int Column { get; set; }
}

/// <summary>
/// The run settings, set in code (Program.cs) or in settings.txt.
/// Null or empty text values mean "no filter" / "no group".
/// </summary>
class RunSettings
{
    /// <summary>Run only the rules tagged with this library, e.g. "tibi"</summary>
    public string? Library { get; set; }

    /// <summary>Run only the rules tagged with this language, e.g. "no"</summary>
    public string? Language { get; set; }

    /// <summary>Run only the rules tagged with this MathML version, e.g. "MathML3"</summary>
    public string? MathMLVersion { get; set; }

    /// <summary>One or more group names from groups.txt, separated by commas. Empty = use rules.txt</summary>
    public string? Group { get; set; }

    /// <summary>True = check every EPUB again and rewrite its reports. False = skip EPUBs that already have a summary HTML</summary>
    public bool OverwriteReports { get; set; }
}

/// <summary>
/// Which group, filters and rules a report was made with. Shown at the top of the HTML report.
/// </summary>
class RunInfo
{
    /// <summary>The group name(s) from settings.txt, or null when the rules came from rules.txt</summary>
    public string? Group { get; set; }

    /// <summary>The library filter, or null for no filter</summary>
    public string? Library { get; set; }

    /// <summary>The language filter, or null for no filter</summary>
    public string? Language { get; set; }

    /// <summary>The MathML version filter, or null for no filter</summary>
    public string? MathMLVersion { get; set; }

    /// <summary>The IDs of the rules that ran</summary>
    public List<string> RuleIds { get; set; } = new List<string>();

    /// <summary>The number of rules that exist in Tests.cs</summary>
    public int RulesAvailable { get; set; }

    /// <summary>When the run started</summary>
    public DateTime Date { get; set; }
}
