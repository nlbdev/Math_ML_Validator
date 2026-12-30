// ============================================================
// RulesLoader.cs
// Responsible for loading and filtering active test rules.
//
// Reads the optional rules.txt file from the input folder and
// returns a filtered list of TestRule objects to run.
// Falls back to all available tests if the file is missing,
// empty, or contains no matching rule IDs.
//
// When settings.txt names a group, the rules of that group in
// groups.txt are used instead of rules.txt. A wrong group
// setting stops the run instead of falling back to all tests.
//
// The resulting list can additionally be narrowed down to the
// rules tagged with a given Library, Language and/or MathML
// version, which can optionally be configured in settings.txt.
// ============================================================

using Math_ML_Validator;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Math_ML_Validator.Tests;

/// <summary>
/// Loads active test rules from rules.txt, or falls back to all tests.
/// Also writes a reference rules.txt when none exists.
/// </summary>
static class RulesLoader
{
    /// <summary>
    /// How to treat rules that have no Library/Language set.
    ///   true  = untagged rules are generic and always run (default).
    ///   false = when a filter is given, only rules explicitly tagged with it run.
    /// </summary>
    const bool IncludeUntaggedRules = true;

    /// <summary>
    /// Determines which tests to run: first by group (groups.txt) or by rule ID (rules.txt),
    /// then by library/language/MathML version.
    /// A null/empty filter value means "do not filter on that field".
    /// </summary>
    /// <param name="rulesFile">Full path to the rules.txt file</param>
    /// <param name="groupsFile">Full path to the groups.txt file</param>
    /// <param name="htmlFolder">Folder path used when writing the default test list</param>
    /// <param name="settings">The run settings (group and library/language/MathML version filter)</param>
    /// <returns>The list of TestRule objects to run, or null when the group setting is wrong and the run must stop</returns>
    public static List<TestRule>? Load(string rulesFile, string groupsFile, string htmlFolder, RunSettings settings)
    {
        // Write an example groups.txt the first time, so the format is easy to find
        bool groupsFileExisted = File.Exists(groupsFile);
        if (!groupsFileExisted)
            WriteGroupsTemplate(groupsFile, TESTS);

        // Step 1 — select rules by group from groups.txt when settings.txt names one,
        // otherwise by ID from rules.txt (or take all tests), as before
        List<TestRule>? selected;
        if (string.IsNullOrWhiteSpace(settings.Group))
        {
            selected = LoadByIds(rulesFile, htmlFolder);
        }
        else if (!groupsFileExisted)
        {
            Console.WriteLine($"Error: settings.txt names group '{settings.Group}', but there was no groups.txt. " +
                              $"An example was written to {groupsFile}. Add your groups there and run again.");
            return null;
        }
        else
        {
            selected = LoadByGroups(groupsFile, settings.Group);
            if (selected == null) return null;   // the reason was already printed
        }

        // Step 2 — keep only the rules for the requested library/language/MathML version
        return Filter(selected, settings.Library, settings.Language, settings.MathMLVersion);
    }

    /// <summary>
    /// Selects the rules of one or more groups in groups.txt (names separated by commas).
    /// Returns null, after printing the reason, when the run must stop: the file can't be read,
    /// a group is not in the file, or the groups hold no known rule ID.
    /// An unknown rule ID (a typo) only gives a warning.
    /// </summary>
    /// <param name="groupsFile">Full path to the groups.txt file</param>
    /// <param name="groupSetting">The group value from settings.txt, e.g. "tibi-basic, tibi-extra"</param>
    /// <returns>The rules of the groups, in Tests.cs order, or null</returns>
    static List<TestRule>? LoadByGroups(string groupsFile, string groupSetting)
    {
        var names = groupSetting.Split(',')
                                .Select(n => n.Trim())
                                .Where(n => n.Length > 0)
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .ToList();

        Dictionary<string, List<(string Id, int Line)>> groups;
        try
        {
            Console.WriteLine($"Reading groups file: {groupsFile}");
            groups = ReadGroups(groupsFile);
        }
        catch (Exception exGroups)
        {
            Console.WriteLine($"Error: failed to read groups.txt — stopping. Error: {exGroups.Message}");
            return null;
        }

        // Every requested group must be in the file
        var missing = names.Where(n => !groups.ContainsKey(n)).ToList();
        if (missing.Any())
        {
            Console.WriteLine($"Error: group(s) not found in groups.txt: {string.Join(", ", missing)} — stopping.");
            Console.WriteLine($"Groups in groups.txt: {(groups.Any() ? string.Join(", ", groups.Keys) : "(none)")}");
            return null;
        }

        // Collect the rule IDs of all requested groups; warn about IDs that are not in Tests.cs
        var known = new HashSet<string>(TESTS.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            foreach (var (id, line) in groups[name])
            {
                if (known.Contains(id)) allowed.Add(id);
                else Console.WriteLine($"Warning: groups.txt line {line}: unknown rule ID '{id}' in group '{name}' — ignored.");
            }
        }

        var selected = TESTS.Where(t => allowed.Contains(t.Id)).ToList();
        if (!selected.Any())
        {
            Console.WriteLine($"Error: group(s) {string.Join(", ", names)} contain no known rule ID — stopping.");
            return null;
        }

        Console.WriteLine($"Loaded group(s) {string.Join(", ", names)} from groups.txt — running {selected.Count} rule(s). rules.txt is not used.");
        return selected;
    }

    /// <summary>
    /// Reads groups.txt. A "Group = name" line starts a group; each following line holds one rule ID
    /// of that group, until the next "Group =" line. '#' starts a comment and blank lines are ignored.
    /// Group names are case-insensitive. Problems in the file give a warning with the line number.
    /// The window (gui\) also uses it to list the groups.
    /// </summary>
    /// <param name="groupsFile">Full path to the groups.txt file</param>
    /// <returns>Group name → list of (rule ID, line number in groups.txt)</returns>
    public static Dictionary<string, List<(string Id, int Line)>> ReadGroups(string groupsFile)
    {
        var groups = new Dictionary<string, List<(string Id, int Line)>>(StringComparer.OrdinalIgnoreCase);
        List<(string Id, int Line)>? current = null;
        bool afterNamelessGroup = false;   // IDs below a "Group =" line without a name are ignored quietly

        var lines = File.ReadAllLines(groupsFile, Encoding.UTF8);
        for (int i = 0; i < lines.Length; i++)
        {
            int lineNo = i + 1;
            var line = lines[i].Split('#')[0].Trim();   // allow '#' comments
            if (line.Length == 0) continue;

            var eq = line.IndexOf('=');
            if (eq >= 0)
            {
                // A "key = value" line: only "Group = name" is understood
                var key = line.Substring(0, eq).Trim();
                var name = line.Substring(eq + 1).Trim();
                if (!string.Equals(key, "group", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"Warning: groups.txt line {lineNo}: '{line}' is not understood — a group starts with 'Group = name'. Line ignored.");
                    continue;
                }
                if (name.Length == 0)
                {
                    Console.WriteLine($"Warning: groups.txt line {lineNo}: 'Group =' has no name — the rule IDs below it are ignored.");
                    current = null;
                    afterNamelessGroup = true;
                    continue;
                }

                if (groups.TryGetValue(name, out var existing))
                {
                    Console.WriteLine($"Warning: groups.txt line {lineNo}: group '{name}' is defined twice — the two lists are merged.");
                    current = existing;
                }
                else
                {
                    current = new List<(string Id, int Line)>();
                    groups[name] = current;
                }
                afterNamelessGroup = false;
                continue;
            }

            // A rule ID line
            if (current == null)
            {
                if (!afterNamelessGroup)
                    Console.WriteLine($"Warning: groups.txt line {lineNo}: '{line}' is before the first 'Group =' line — ignored.");
                continue;
            }
            current.Add((line, lineNo));
        }

        foreach (var g in groups.Where(g => g.Value.Count == 0))
            Console.WriteLine($"Warning: groups.txt: group '{g.Key}' has no rule IDs.");

        return groups;
    }

    /// <summary>
    /// Writes a commented-out groups.txt example so the format is easy to find.
    /// The example group lists every rule ID.
    /// </summary>
    /// <param name="groupsFile">Full path to write the groups.txt file</param>
    /// <param name="tests">The rules to list in the example group</param>
    static void WriteGroupsTemplate(string groupsFile, IEnumerable<TestRule> tests)
    {
        try
        {
            using var tw = new StreamWriter(groupsFile, false, Encoding.UTF8);
            tw.WriteLine("# Groups of rules. Choose one or more groups in settings.txt, for example:");
            tw.WriteLine("#     group = tibi-basic");
            tw.WriteLine("#     group = tibi-basic, tibi-extra");
            tw.WriteLine("# A 'Group = name' line starts a group. The rule IDs below it, one per line, belong to that");
            tw.WriteLine("# group until the next 'Group =' line. The same rule ID may be in several groups.");
            tw.WriteLine("# '#' starts a comment. Remove the leading '#' to use the example below.");
            tw.WriteLine();
            tw.WriteLine("#Group = all-rules");
            foreach (var t in tests) tw.WriteLine("#" + t.Id);
            tw.Flush();
            Console.WriteLine($"Groups template written: {groupsFile}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to write groups template: {ex.Message}");
        }
    }

    /// <summary>
    /// Keeps only the rules matching the requested library, language and/or MathML version.
    /// A rule whose Library/Language/MathML_version is null or empty is treated as generic
    /// (see <see cref="IncludeUntaggedRules"/>).
    /// </summary>
    /// <param name="tests">The rules to filter</param>
    /// <param name="library">Requested library, or null/empty for no library filtering</param>
    /// <param name="language">Requested language, or null/empty for no language filtering</param>
    /// <param name="mathmlVersion">Requested MathML version, or null/empty for no version filtering</param>
    /// <returns>The rules that match all of the given filters</returns>
    public static List<TestRule> Filter(List<TestRule> tests, string? library, string? language, string? mathmlVersion)
    {
        // No filter requested — behave exactly as before and run everything selected so far
        if (string.IsNullOrWhiteSpace(library) && string.IsNullOrWhiteSpace(language) && string.IsNullOrWhiteSpace(mathmlVersion))
            return tests;

        var selected = tests
            .Where(t => Matches(t.Library, library)
                     && Matches(t.Language, language)
                     && Matches(t.MathML_version, mathmlVersion))
            .ToList();

        Console.WriteLine($"Filtering rules by library='{(string.IsNullOrWhiteSpace(library) ? "any" : library)}', " +
                          $"language='{(string.IsNullOrWhiteSpace(language) ? "any" : language)}', " +
                          $"mathml_version='{(string.IsNullOrWhiteSpace(mathmlVersion) ? "any" : mathmlVersion)}' — " +
                          $"running {selected.Count} of {tests.Count} rule(s).");

        if (!selected.Any())
            Console.WriteLine("Warning: no rule matched the requested library/language/MathML version — nothing will be checked.");

        return selected;
    }

    /// <summary>
    /// Case-insensitive match of a rule's tag against the requested value.
    /// The rule's value may be a comma separated list ("tibi,statped").
    /// </summary>
    /// <param name="ruleValue">The rule's Library, Language or MathML_version value (may be null/empty)</param>
    /// <param name="wanted">The requested value (null/empty means "match anything")</param>
    /// <returns>True when the rule should be kept</returns>
    static bool Matches(string? ruleValue, string? wanted)
    {
        if (string.IsNullOrWhiteSpace(wanted)) return true;             // no filter on this field
        if (string.IsNullOrWhiteSpace(ruleValue)) return IncludeUntaggedRules;  // untagged / generic rule

        return ruleValue.Split(',')
                        .Select(v => v.Trim())
                        .Any(v => string.Equals(v, wanted.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Reads the optional settings file and, when present, overrides the run settings.
    /// Format is one "key = value" per line, '#' starts a comment:
    ///     library           = tibi
    ///     language          = no
    ///     mathml_version    = MathML3
    ///     group             = tibi-basic        (one or more groups from groups.txt, separated by commas)
    ///     overwrite_reports = yes               (yes/true/1 or no/false/0)
    /// A missing file, a missing key or an empty value leaves the current value untouched.
    /// When the file does not exist, a commented-out template is written for reference.
    /// </summary>
    /// <param name="settingsFile">Full path to the settings.txt file</param>
    /// <param name="settings">The settings to update (values not present in the file stay unchanged)</param>
    public static void LoadSettings(string settingsFile, RunSettings settings)
    {
        try
        {
            Console.WriteLine($"Checking for settings file: {settingsFile}");
            if (!File.Exists(settingsFile))
            {
                // No settings file — keep whatever was set in code and write a template for reference
                WriteFilterSettingsTemplate(settingsFile);
                return;
            }

            foreach (var rawLine in File.ReadAllLines(settingsFile, Encoding.UTF8))
            {
                var line = rawLine.Split('#')[0].Trim();   // allow '#' comments
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;                     // not a "key = value" line

                // Ignore '_' and '-' in keys so mathml_version / mathml-version / mathmlversion all work
                var key = line.Substring(0, eq).Trim().Replace("_", "").Replace("-", "");
                var value = line.Substring(eq + 1).Trim();
                if (string.IsNullOrEmpty(value)) continue; // empty value = no filter on this field

                if (string.Equals(key, "library", StringComparison.OrdinalIgnoreCase)) settings.Library = value;
                else if (string.Equals(key, "language", StringComparison.OrdinalIgnoreCase)) settings.Language = value;
                else if (string.Equals(key, "mathmlversion", StringComparison.OrdinalIgnoreCase)) settings.MathMLVersion = value;
                else if (string.Equals(key, "group", StringComparison.OrdinalIgnoreCase)) settings.Group = value;
                else if (string.Equals(key, "overwritereports", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryParseYesNo(value, out var overwrite)) settings.OverwriteReports = overwrite;
                    else Console.WriteLine($"Warning: settings.txt: overwrite_reports = '{value}' is not yes or no — keeping '{YesNo(settings.OverwriteReports)}'.");
                }
            }

            Console.WriteLine($"Loaded settings.txt — library='{settings.Library}', language='{settings.Language}', mathml_version='{settings.MathMLVersion}', " +
                              $"group='{settings.Group}', overwrite_reports='{YesNo(settings.OverwriteReports)}'.");
        }
        catch (Exception exSettings)
        {
            // If reading the settings file fails, fall back gracefully to the settings set in code
            Console.WriteLine($"Failed to read settings.txt — continuing with the settings set in Program.cs. Error: {exSettings.Message}");
        }
    }

    /// <summary>
    /// Reads a yes/no value: yes/true/1 or no/false/0, in any case.
    /// </summary>
    /// <param name="value">The text from settings.txt</param>
    /// <param name="result">The value read (false when the text is not understood)</param>
    /// <returns>True when the text is a yes or no value</returns>
    static bool TryParseYesNo(string value, out bool result)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "yes": case "true": case "1": result = true; return true;
            case "no": case "false": case "0": result = false; return true;
            default: result = false; return false;
        }
    }

    /// <summary>Shows a bool as "yes" or "no" in console messages.</summary>
    static string YesNo(bool value) => value ? "yes" : "no";

    /// <summary>
    /// Writes a commented-out settings.txt template so the available keys are discoverable.
    /// </summary>
    /// <param name="settingsFile">Full path to write the settings.txt file</param>
    static void WriteFilterSettingsTemplate(string settingsFile)
    {
        try
        {
            using var tw = new StreamWriter(settingsFile, false, Encoding.UTF8);
            tw.WriteLine("# Optional filter: run only the rules tagged with this library / language / MathML version.");
            tw.WriteLine("# Remove the leading '#' and set a value to activate it.");
            tw.WriteLine("# Missing or empty = no filtering on that field (all rules run).");
            tw.WriteLine("#library        = tibi");
            tw.WriteLine("#language       = no");
            tw.WriteLine("#mathml_version = MathML3");
            tw.WriteLine();
            tw.WriteLine("# Optional group: run the rules of one or more groups in groups.txt, separated by commas.");
            tw.WriteLine("# Missing or empty = use rules.txt.");
            tw.WriteLine("#group = tibi-basic");
            tw.WriteLine();
            tw.WriteLine("# Optional: yes = check every EPUB again and rewrite its JSON and HTML reports.");
            tw.WriteLine("# Missing, empty or no = skip EPUBs that already have a summary HTML.");
            tw.WriteLine("#overwrite_reports = no");
            tw.Flush();
            Console.WriteLine($"Settings template written: {settingsFile}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to write settings template: {ex.Message}");
        }
    }

    /// <summary>
    /// Determines which tests to run by reading the rules.txt file.
    /// If the file does not exist, all tests are run and a template rules.txt is written.
    /// If the file exists but is empty or has no matching IDs, all tests are run.
    /// </summary>
    /// <param name="rulesFile">Full path to the rules.txt file</param>
    /// <param name="htmlFolder">Folder path used when writing the default test list</param>
    /// <returns>The filtered (or full) list of TestRule objects to run</returns>
    static List<TestRule> LoadByIds(string rulesFile, string htmlFolder)
    {
        // Attempt to read optional rules.txt in inputFolder root
        try
        {
            //var rulesFile = Path.Combine(inputFolder, "rules.txt");
            Console.WriteLine($"Checking for rules file: {rulesFile}");
            if (!File.Exists(rulesFile))
            {
                // No rules file found — run all available tests and write the test list for reference
                Console.WriteLine("No rules.txt found; running all tests.");
                WriteTestsList(rulesFile, TESTS);
                return TESTS;
            }

            if (File.Exists(rulesFile))
            {
                // Read the rules file, strip inline '#' comments, trim whitespace, and skip blank lines
                var lines = File.ReadAllLines(rulesFile, Encoding.UTF8)
                                .Select(l => l.Split('#')[0]) // allow '#' comments
                                .Select(l => l.Trim())
                                .Where(l => !string.IsNullOrEmpty(l))
                                .ToList();

                if (lines.Any())
                {
                    // Build a case-insensitive set of allowed rule IDs and filter the full test list
                    var allowed = new HashSet<string>(lines, StringComparer.OrdinalIgnoreCase);
                    var selected = TESTS.Where(t => allowed.Contains(t.Id)).ToList();

                    if (selected.Any())
                    {
                        // At least one matching rule found — use only those tests
                        Console.WriteLine($"Loaded rules.txt — running {selected.Count} rule(s).");
                        return selected;
                    }
                    else
                    {
                        // Rules file had entries but none matched known test IDs — fall back to all tests
                        Console.WriteLine("Warning: rules.txt found but none of the listed rule IDs matched available tests. Running all tests.");
                        return TESTS;
                    }
                }
                else
                {
                    // Rules file exists but is empty — run all tests
                    Console.WriteLine("rules.txt is empty; running all tests.");
                    return TESTS;
                }
            }
        }
        catch (Exception exRules)
        {
            // If reading the rules file fails for any reason, fall back gracefully to all tests
            Console.WriteLine($"Failed to read rules.txt — continuing with all tests. Error: {exRules.Message}");
        }

        return TESTS;
    }

    /// <summary>
    /// Writes all available test rule IDs and descriptions to the rules.txt file.
    /// This creates a reference/template file when no rules.txt exists yet.
    /// Each entry is preceded by a comment line with the rule description.
    /// </summary>
    /// <param name="rulesFile">Full path to write the rules.txt file</param>
    /// <param name="tests">The collection of test rules to write out</param>
    public static void WriteTestsList(string rulesFile, IEnumerable<TestRule> tests)
    {
        try
        {
            using var tw = new StreamWriter(rulesFile, false, Encoding.UTF8);
            foreach (var t in tests)
            {
                // Show the rule's library/language tags as comments (informational only)
                var tags = (string.IsNullOrWhiteSpace(t.Library) ? "" : "# library: " + t.Library + "\n")
                         + (string.IsNullOrWhiteSpace(t.Language) ? "" : "# language: " + t.Language + "\n")
                         + (string.IsNullOrWhiteSpace(t.MathML_version) ? "" : "# mathml_version: " + t.MathML_version + "\n");

                // Write each test as a commented description block followed by its rule ID
                tw.WriteLine( "#*******" + (t.Description+ "*******" ?? "")+"\n"+ tags + t.Id +"\n");
            }
            tw.Flush();
            Console.WriteLine($"Tests list written: {rulesFile}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to write tests list: {ex.Message}");
        }
    }
}
