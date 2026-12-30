
# MathML EPUB Validator

This application scans EPUB files and validates MathML content based on customizable rule sets. It generates structured JSON reports and human‑readable HTML summaries.

## Features
- Reads EPUB files from a predefined folder
- Extracts and validates MathML from HTML/XHTML/XML entries
- Supports optional rule filtering using `rules.txt`
- Supports named groups of rules in `groups.txt`, chosen in `settings.txt`
- Supports running only the rules tagged with a given library, language and/or MathML version
- Can rewrite existing reports on every run (`overwrite_reports = yes`)
- Outputs JSON and HTML validation reports; each report shows the group, filters and rules it was made with
- Line numbers in the HTML report link to a page with the whole file, with that line highlighted
- A window (WinForms, in `gui/`) to choose the group, filters and files, and run the check

## Processing Flow
1. Optionally load settings from `settings.txt`, then the rules of a group from `groups.txt` or the rule IDs from `rules.txt`.
2. Enumerate all EPUB files recursively in the input directory.
3. Open each EPUB as a ZIP archive.
4. Parse HTML/XHTML/XML files.
5. Run MathML validation rules.
6. Produce JSON and HTML summary reports, and a source page for each file with issues.

## Setup
Instructions on how to download and run the validator can be found here: [How to download and run the validator](https://github.com/nlbdev/Math_ML_Validator/blob/master/doc/build-csharp-from-github.md).

## Usage
Place EPUB files inside the folder:
```
C:/mathml_validator
```
Run the program. Reports will be saved to:
```
C:/mathml_validator/report/json
C:/mathml_validator/report/html
```

### Running only some rules
Each rule may optionally be tagged with a `Library`, `Language` and/or `MathML_version` in `Tests.cs`:
```csharp
new TestRule {
    Id = "math-wrong-number-of-children-3",
    Library = "tibi",
    Language = "no",
    MathML_version = "MathML3",
    ...
}
```
To run only the matching rules, set the filter in `settings.txt` next to the EPUB files
(`C:/mathml_validator/settings.txt`). A commented-out template is written automatically on the first run:
```
library        = tibi
language       = no
mathml_version = MathML3
```
Notes:
- Without a settings file, or with all values empty, every active rule runs, exactly as before.
- Any combination of the three keys can be used; each one is optional.
- The values can also be set directly in code (`settings` in `Program.cs`);
  `settings.txt` overrides them when it supplies a non-empty value.
- Matching is case-insensitive, and a rule may list several values: `MathML_version = "MathML3,MathML4"`.
- A rule with no `Library`/`Language`/`MathML_version` is treated as generic and runs for every filter.
  To make untagged rules be skipped when a filter is given, set `IncludeUntaggedRules = false` in `RulesLoader.cs`.
- The library/language/MathML version filter is applied *after* the `rules.txt` ID filter (or the group), so they can be combined.

### Adding a rule to rules.txt
`C:/mathml_validator/rules.txt` lists the rules to run, one rule ID per line. For example, this file runs two rules:
```
math-hyphen-minus-used
math-missing-invisible-times
```
To run `math-mfenced` as well, add its ID on a new line:
```
math-hyphen-minus-used
math-missing-invisible-times
math-mfenced
```
Notes:
- "List all rules" in the window shows every rule ID. `#` starts a comment.
- An ID with a typo is ignored without a warning. The line "Loaded rules.txt — running 3 rule(s)" shows how many
  rules were found.
- If `rules.txt` does not exist, all rules run and a `rules.txt` with every rule ID and description is written.

### Groups of rules
Named groups of rule IDs are kept in one file, `C:/mathml_validator/groups.txt`. The team can change it before
any run without changing the code. A `Group = name` line starts a group; the rule IDs below it, one per line,
belong to that group until the next `Group =` line. The same rule ID may be in several groups, and `#` starts a comment:
```
Group = tibi-basic
math-mfenced
math-hyphen-minus-used
math-missing-invisible-times

Group = tibi-extra
math-hyphen-minus-used
math-missing-invisible-times
```
Choose the group in `settings.txt`. Several groups can be given, separated by commas; their rules all run together:
```
group = tibi-basic
group = tibi-basic, tibi-extra
```
Notes:
- Without a `group` line, `rules.txt` is used exactly as before. With a `group` line, `rules.txt` is not used.
- Group names are case-insensitive.
- If `groups.txt` does not exist, a commented-out example listing every rule ID is written.
- The run stops (exit code 2) with a clear message when `groups.txt` is missing, a group is not in the file
  (the message lists the groups that are there), or the chosen groups contain no known rule ID.
  Unlike `rules.txt`, a wrong group never falls back to running all rules.
- An unknown rule ID (for example a typo), an ID before the first `Group =` line, a `Group =` line without a name,
  an empty group and a group name used twice each give a warning with the line number in `groups.txt`.
  A group name used twice has its two lists merged.

### Rewriting reports
By default an EPUB that already has a summary HTML in `report/html` is skipped. To check every EPUB again and
rewrite its JSON and HTML report, add this to `settings.txt`:
```
overwrite_reports = yes
```
`yes`/`true`/`1` and `no`/`false`/`0` are accepted in any case. Missing, empty or `no` keeps the default (skip);
any other value gives a warning and also keeps the default. Running a second group on the same book with
`overwrite_reports = yes` replaces the first report.

### Run settings in the report
The top of every HTML report shows what the report was made with: the group (or "none (rules from rules.txt)"),
the library, language and MathML version filters ("any" when not set), how many rules ran (for example
"4 of 30", with the rule IDs in a fold-out list) and the date of the run. The JSON report has the same
information in its `Run` field.

### Line links and source pages
In the HTML report, the line number of each issue is a link. It opens the whole XHTML file in a second tab, with
that line highlighted. The other lines with issues have a red line number (hover over one to see its rules).
A parse error links to the line where the XML breaks.

The file is not copied into the report. Each XHTML file with at least one issue gets its own page. All pages
are in one `src` folder next to the reports, with one folder per book, so the reports stay small and a page
only loads when you click:
```
C:/mathml_validator/report/html/book_summary.html
C:/mathml_validator/report/html/src/book/OEBPS_chapter1.xhtml.html
```
Notes:
- The page name is the path inside the EPUB with `/` replaced by `_`, plus `.html`. If two files would get the
  same name, `_2`, `_3` ... is added. Files without issues get no page.
- The pages are plain HTML without JavaScript, so they work when the report is opened from disk.
  A page is about twice the size of its XHTML file.
- Keep the summaries and the `src` folder together when you move or share reports. Without it the reports
  still work; only the links do not.
- With `overwrite_reports = yes` the pages are rewritten. Old pages are never deleted: a page for a file that
  no longer has issues stays, but nothing links to it.

### The window
`gui/` holds a window (WinForms) for the same check. It runs the same rules and writes the same reports as the
console program. It opens `C:/mathml_validator`; Browse chooses another folder, and so does starting it with
`--folder <path>`.

`MathML_Validator_GUI.exe` is not in the repository. You have to build it yourself: once after downloading the
code, and again each time you pull changes. Run one of these in the project folder:
```
dotnet build                 # builds the console program and the window
dotnet run --project gui     # builds the window if needed, and opens it
```
- After `dotnet build`, or **Build Solution** in Visual Studio, the window is
  `gui/bin/Debug/net9.0-windows/MathML_Validator_GUI.exe`. Opening that file does not build anything, so after a
  pull it is still the old version until you build again.
- In Visual Studio, F5 builds and opens the startup project. Right-click `MathML_Validator_GUI` and choose
  **Set as Startup Project** first; otherwise F5 may start the console program.
- Close the window before you build, because a running exe can't be replaced.

Notes:
- The starting values come from `settings.txt` (group, filters, `overwrite_reports`). Changes in the window apply
  to that run only; the window never writes `settings.txt`.
- The rules come from `rules.txt` or from the ticked groups in `groups.txt`.
- "Edit rules", "Edit groups" and "Edit settings" open `rules.txt`, `groups.txt` and `settings.txt` in Notepad.
  Press Reload after saving `groups.txt` or `settings.txt`; `rules.txt` is read again at every run.
- "List all rules" shows the ID and description of every rule. "Example" shows what the three files can look like.
  Both open in a small window that can stay open next to Notepad, so that you can copy text from it.
- The filter boxes list the tags that the rules in `Tests.cs` have. As long as no rule has a tag, they only offer
  "any", and the window says so.
- Only the ticked EPUB files are checked. Double-click a file to open its report.
- "Last modified" is the date of the EPUB file, as in Explorer. Reload updates it, and so does checking the file.
- EPUB files can be dropped on the list. They are copied to the `input` folder inside the chosen folder, and only
  the dropped files are ticked. If a file with the same name is already in the chosen folder, the window asks
  before replacing it. If a dropped file already has a report, it offers to turn on "Rewrite existing reports".
  Windows blocks dropping when the window runs as administrator (for example, started from a Visual Studio that does).
- The log shows the same messages as the console program. Every run starts with a bold line, for example
  "* New run 2026-12-30 13:16". "Clear Log" empties the log.
- Cancel stops after the file being checked, so no report is left half-written; closing the window during a check
  does the same.

## Regression check
`tools/RegressionCheck` is a small separate program for developers. It runs **every** rule in `Tests.cs` on the
test EPUBs in `test_files` and compares the number of hits per rule with `test_files/expected.txt`.
It compiles the validator's own `src` files (all except `Program.cs`) and uses the same `EpubValidator.ValidateEntry`
as the real program. It ignores `rules.txt` and `settings.txt`, writes no reports and does not touch `C:/mathml_validator`.

Run it from the project folder:
```
dotnet run --project tools/RegressionCheck
```
Each expected line prints `PASS` or `FAIL`. The exit code is 0 when everything passes and 1 when something fails.
A rule that gives hits on an EPUB without being listed for it in `expected.txt` is also a `FAIL`, so a new rule
that breaks an old one shows up.

`expected.txt` has one line per EPUB and rule (file names may contain spaces; `#` starts a comment):
```
test_issue_9.epub    math-units-mathvariant   7
```
Lines starting with `# PLANNED` hold the counts for rules that are not implemented yet.

Options (after `--`):
- `--only <text>`: check only the EPUBs whose file name contains the text, e.g. `--only test_issue_23`
- `--details`: list every hit with entry, line:column and the exact node
- `--print`: print the current counts in `expected.txt` format without comparing (to create or update the baseline)
- `--expected <file>`: use another expected counts file
- a folder path: use another folder of test EPUBs

Workflow for a new rule: add the rule to `Tests.cs`, remove `# PLANNED` from its line in `expected.txt`
(or add a line), run the check, then add the rule ID to `C:/mathml_validator/rules.txt` so the real program runs it,
and to the groups in `C:/mathml_validator/groups.txt` that should run it.
