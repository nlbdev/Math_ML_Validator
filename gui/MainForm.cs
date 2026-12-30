// ============================================================
// MainForm.cs
// The window of the MathML validator.
//
// Shows the folder, the rule source (rules.txt or groups from
// groups.txt), the library/language/MathML version filter,
// "Rewrite existing reports" and the EPUB files, and runs the
// same check as the console program (ValidatorRunner) in the
// background. The starting values come from settings.txt; the
// window never writes settings.txt. EPUB files dropped on the
// list are copied to the "input" folder and ticked.
//
// The Edit buttons open the text files in Notepad. "List all
// rules" and "Example" show their text in a small window.
//
// The layout is built in code (no designer file).
// ============================================================

using System.Diagnostics;
using Math_ML_Validator;

namespace MathML_Validator_GUI;

/// <summary>
/// The main window: choose what to check, run the check and open the reports.
/// </summary>
sealed class MainForm : Form
{
    /// <summary>A group in groups.txt, shown as "name (number of rule IDs)"</summary>
    sealed record GroupItem(string Name, int Count)
    {
        public override string ToString() => $"{Name} ({Count})";
    }

    /// <summary>The filter value that means "no filter"</summary>
    const string Any = "any";

    readonly TextBox folderBox = new() { ReadOnly = true, Dock = DockStyle.Fill };
    readonly Button browseButton = new() { Text = "Browse…", Size = new Size(118, 42) };
    readonly Button reloadButton = new() { Text = "Reload", Size = new Size(96, 42) };
    readonly RadioButton rulesTxtRadio = new() { Text = "Rules from rules.txt", AutoSize = true };
    readonly RadioButton groupsRadio = new() { Text = "Groups from groups.txt (tick one or more)", AutoSize = true };
    readonly CheckedListBox groupsList = new() { CheckOnClick = true, IntegralHeight = false, Dock = DockStyle.Fill };
    readonly Button listRulesButton = new() { Text = "List all rules", Width = 100 };
    readonly Button editRulesButton = new() { Text = "Edit rules", Width = 100 };
    readonly Button editGroupsButton = new() { Text = "Edit groups", Width = 100 };
    readonly Button editSettingsButton = new() { Text = "Edit settings", Width = 100 };
    readonly Button exampleButton = new() { Text = "Example", Width = 100 };
    readonly ComboBox libraryBox = new() { Dock = DockStyle.Fill };
    readonly ComboBox languageBox = new() { Dock = DockStyle.Fill };
    readonly ComboBox versionBox = new() { Dock = DockStyle.Fill };
    readonly CheckBox overwriteBox = new() { Text = "Rewrite existing reports", AutoSize = true };
    readonly ListView epubList = new() { View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, AllowDrop = true, Dock = DockStyle.Fill };
    readonly LinkLabel tickAllLink = new() { Text = "Tick all", AutoSize = true };
    readonly LinkLabel tickNoneLink = new() { Text = "Tick none", AutoSize = true };
    readonly Button runButton = new() { Text = "Run", Width = 80 };
    readonly Button cancelButton = new() { Text = "Cancel", Width = 80, Enabled = false };
    readonly ProgressBar progressBar = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    readonly Label statusLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    readonly Button clearLogButton = new() { Text = "Clear Log", Width = 80 };
    readonly BoldTextBox logBox = new() { AccessibleName = "Log" };
    readonly LogWriter logWriter;

    CancellationTokenSource? cancelSource;   // set while a check runs
    bool closeWhenDone;                      // the window was closed during a check: close it when the check stops
    int checkedCount, skippedCount;          // books checked and skipped in the current check

    /// <summary>The row of each EPUB file in the list, by its full path</summary>
    readonly Dictionary<string, ListViewItem> rowsByPath = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folder with the EPUB files and rules.txt, groups.txt and settings.txt</summary>
    string Folder => folderBox.Text.Trim();

    public MainForm(string folder)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "MathML Validator";
        ClientSize = new Size(900, 720);
        MinimumSize = new Size(700, 595);
        StartPosition = FormStartPosition.CenterScreen;

        // Folder row: "Folder" and the path are lower than the buttons, so they have a row of their own at the top
        var pathRow = Row(2);
        pathRow.Dock = DockStyle.Top;
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.Controls.Add(new Label { Text = "Folder", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        pathRow.Controls.Add(folderBox, 1, 0);
        var folderRow = Row(3);
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.Controls.Add(pathRow, 0, 0);
        folderRow.Controls.Add(browseButton, 1, 0);
        folderRow.Controls.Add(reloadButton, 2, 0);

        // Rules: rules.txt or groups from groups.txt
        var rulesPanel = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill };
        rulesPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // keeps the group list and its scroll bar inside the box
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rulesPanel.Controls.Add(rulesTxtRadio, 0, 0);
        rulesPanel.Controls.Add(groupsRadio, 0, 1);
        rulesPanel.Controls.Add(groupsList, 0, 2);
        var rulesBox = new GroupBox { Text = "Rules", Dock = DockStyle.Fill };
        rulesBox.Controls.Add(rulesPanel);

        // Filters and "Rewrite existing reports"
        var filtersPanel = new TableLayoutPanel { ColumnCount = 2, RowCount = 5, Dock = DockStyle.Fill };
        filtersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filtersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) filtersPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        filtersPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        AddFilterRow(filtersPanel, 0, "Library", libraryBox);
        AddFilterRow(filtersPanel, 1, "Language", languageBox);
        AddFilterRow(filtersPanel, 2, "MathML version", versionBox);
        filtersPanel.Controls.Add(overwriteBox, 0, 3);
        filtersPanel.SetColumnSpan(overwriteBox, 2);
        if (!Tests.TESTS.Any(t => HasTag(t.Library) || HasTag(t.Language) || HasTag(t.MathML_version)))
        {
            // Explains why the filter boxes only offer "any"
            var noTagsLabel = new Label { Text = "No rules have tags for library, language or MathML version yet, so these filters change nothing.", Dock = DockStyle.Fill };
            filtersPanel.Controls.Add(noTagsLabel, 0, 4);
            filtersPanel.SetColumnSpan(noTagsLabel, 2);
        }
        var filtersBox = new GroupBox { Text = "Filters", Dock = DockStyle.Fill };
        filtersBox.Controls.Add(filtersPanel);

        var settingsRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        settingsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settingsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settingsRow.Controls.Add(rulesBox, 0, 0);
        settingsRow.Controls.Add(filtersBox, 1, 0);

        // The rule list, the text files and an example: a row of its own, because a small window has no room for it in the Rules box
        var editRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        editRow.Controls.AddRange(listRulesButton, editRulesButton, editGroupsButton, editSettingsButton, exampleButton);

        // The EPUB files
        var epubHeader = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        epubHeader.Controls.Add(new Label { Text = "EPUB files (drop files here to add them, double-click a file to open its report):", AutoSize = true, Margin = new Padding(3, 6, 12, 3) });
        tickAllLink.Margin = new Padding(3, 6, 6, 3);
        tickNoneLink.Margin = new Padding(3, 6, 3, 3);
        epubHeader.Controls.Add(tickAllLink);
        epubHeader.Controls.Add(tickNoneLink);
        epubList.Columns.Add("File");
        epubList.Columns.Add("Report");
        epubList.Columns.Add("Issues", 60, HorizontalAlignment.Right);
        epubList.Columns.Add("Last modified");

        // Run, Cancel and progress
        var runRow = Row(4);
        runRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        runRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        runRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        runRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        runRow.Controls.Add(runButton, 0, 0);
        runRow.Controls.Add(cancelButton, 1, 0);
        runRow.Controls.Add(progressBar, 2, 0);
        runRow.Controls.Add(statusLabel, 3, 0);

        // "Log" and Clear Log
        var logHeader = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        logHeader.Controls.Add(new Label { Text = "Log", AutoSize = true, Margin = new Padding(3, 7, 6, 3) });
        logHeader.Controls.Add(clearLogButton);

        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 8, Dock = DockStyle.Fill, Padding = new Padding(8) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // keeps everything inside the window, also on a screen with another scaling
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // folder
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));     // rules and filters
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // rule list, Edit buttons and example
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // EPUB header
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));       // EPUB list
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // run row
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // log header
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));       // log
        root.Controls.Add(folderRow, 0, 0);
        root.Controls.Add(settingsRow, 0, 1);
        root.Controls.Add(editRow, 0, 2);
        root.Controls.Add(epubHeader, 0, 3);
        root.Controls.Add(epubList, 0, 4);
        root.Controls.Add(runRow, 0, 5);
        root.Controls.Add(logBox, 0, 7);          // added before its header, so that the focus goes from Run and Cancel to the log and not to Clear Log
        root.Controls.Add(logHeader, 0, 6);
        Controls.Add(root);

        // Everything the check writes to the console goes to the log
        logWriter = new LogWriter(logBox);
        Console.SetOut(logWriter);
        folderBox.Text = folder;

        browseButton.Click += (s, e) => BrowseFolder();
        reloadButton.Click += (s, e) => LoadFolder();
        listRulesButton.Click += (s, e) => ShowText("All rules", WriteRuleList);
        editRulesButton.Click += (s, e) => EditFile("rules.txt", "The first check with rules.txt writes one with all rules.", "Save it, then press Run.");
        editGroupsButton.Click += (s, e) => EditFile("groups.txt", "The first check writes an example.", "Save it, then press Reload to see the changes.");
        editSettingsButton.Click += (s, e) => EditFile("settings.txt", "Reload writes an example.", "Save it, then press Reload to use the changes.");
        exampleButton.Click += (s, e) => ShowText("Example", WriteExample);
        clearLogButton.Click += (s, e) => logWriter.Clear();
        groupsList.ItemCheck += (s, e) => { if (e.NewValue == CheckState.Checked) groupsRadio.Checked = true; };
        tickAllLink.LinkClicked += (s, e) => TickAll(true);
        tickNoneLink.LinkClicked += (s, e) => TickAll(false);
        epubList.ItemCheck += (s, e) =>
        {
            // No changes during a check. And a double-click on a file (to open its report) must not tick or
            // untick it: with the mouse button down, only a click on the check box itself changes it.
            if (cancelSource != null || (Control.MouseButtons != MouseButtons.None && !MouseOnCheckBox()))
                e.NewValue = e.CurrentValue;
        };
        epubList.ItemActivate += (s, e) => OpenSelectedReport();
        epubList.Resize += (s, e) => SizeColumns();
        // Scroll to the top before the window changes its scaling, because a list that is scrolled down can look empty afterwards
        epubList.DpiChangedBeforeParent += (s, e) => { if (epubList.Items.Count > 0) epubList.EnsureVisible(0); };
        epubList.DragEnter += (s, e) =>
        {
            if (cancelSource == null && e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
        };
        epubList.DragDrop += (s, e) =>
        {
            // Not inside the event: Explorer waits until it ends, and AddDroppedFiles may ask questions
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) BeginInvoke(() => AddDroppedFiles(paths));
        };
        runButton.Click += async (s, e) => await RunCheckAsync();
        cancelButton.Click += (s, e) => CancelCheck();
        Load += (s, e) => { SizeColumns(); LoadFolder(); ActiveControl = runButton; };
        FormClosing += OnFormClosing;

        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>A one-row table for a line of controls</summary>
    static TableLayoutPanel Row(int columns) =>
        new() { ColumnCount = columns, RowCount = 1, Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };

    /// <summary>Adds a label and its filter box to the filters table</summary>
    static void AddFilterRow(TableLayoutPanel panel, int row, string label, ComboBox box)
    {
        panel.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        panel.Controls.Add(box, 1, row);
    }

    /// <summary>Writes a line to the log, the same way the check does</summary>
    static void Log(string line) => Console.WriteLine(line);

    /// <summary>
    /// Reads settings.txt, groups.txt and the list of EPUB files of the folder into the window.
    /// </summary>
    void LoadFolder()
    {
        var folder = Folder;
        groupsList.Items.Clear();
        epubList.Items.Clear();
        rowsByPath.Clear();
        progressBar.Value = 0;
        statusLabel.Text = "";
        if (!Directory.Exists(folder))
        {
            Log($"Folder not found: {folder}. Choose another folder with Browse.");
            return;
        }

        // The starting values come from settings.txt; the window never writes it
        var settings = new RunSettings();
        RulesLoader.LoadSettings(Path.Combine(folder, "settings.txt"), settings);
        var wantedGroups = SplitNames(settings.Group);

        // The groups in groups.txt; the ones named in settings.txt are ticked
        var groupsFile = Path.Combine(folder, "groups.txt");
        if (File.Exists(groupsFile))
        {
            try
            {
                foreach (var group in RulesLoader.ReadGroups(groupsFile))
                {
                    int i = groupsList.Items.Add(new GroupItem(group.Key, group.Value.Count));
                    if (wantedGroups.Contains(group.Key)) groupsList.SetItemChecked(i, true);
                }
            }
            catch (Exception ex)
            {
                Log($"Could not read groups.txt: {ex.Message}");
            }
        }
        else
        {
            Log("There is no groups.txt in this folder yet. The first check writes an example.");
        }

        var known = groupsList.Items.Cast<GroupItem>().Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = wantedGroups.Where(n => !known.Contains(n)).ToList();
        if (missing.Any())
            Log($"settings.txt names group(s) that are not in groups.txt: {string.Join(", ", missing)}");

        if (wantedGroups.Any()) groupsRadio.Checked = true;
        else rulesTxtRadio.Checked = true;

        FillTags(libraryBox, t => t.Library, settings.Library);
        FillTags(languageBox, t => t.Language, settings.Language);
        FillTags(versionBox, t => t.MathML_version, settings.MathMLVersion);
        overwriteBox.Checked = settings.OverwriteReports;

        // The EPUB files, all ticked
        try
        {
            foreach (var epub in ValidatorRunner.FindEpubs(folder))
            {
                AddRow(folder, epub).Checked = true;
            }
        }
        catch (Exception ex)
        {
            Log($"Could not list the EPUB files: {ex.Message}");
        }
        statusLabel.Text = $"{epubList.Items.Count} EPUB file(s)";
    }

    /// <summary>Adds an EPUB file to the list, not ticked</summary>
    ListViewItem AddRow(string folder, string epub)
    {
        var item = new ListViewItem(Path.GetRelativePath(folder, epub)) { Tag = epub };
        item.SubItems.Add(File.Exists(ValidatorRunner.SummaryPath(folder, epub)) ? "From an earlier run" : "None yet");
        item.SubItems.Add("");
        item.SubItems.Add(ModifiedText(epub));
        epubList.Items.Add(item);
        rowsByPath[epub] = item;
        return item;
    }

    /// <summary>When an EPUB file was last modified, as Explorer shows it</summary>
    static string ModifiedText(string epub) => File.GetLastWriteTime(epub).ToString("yyyy-MM-dd HH:mm");

    /// <summary>
    /// Copies the EPUB files dropped on the list to the "input" folder, and ticks only them.
    /// A file that is already in the folder is not copied. The rest of the window stays as it is.
    /// </summary>
    void AddDroppedFiles(string[] paths)
    {
        var folder = Folder;
        if (cancelSource != null) return;   // a check started in the meantime
        if (!Directory.Exists(folder))
        {
            MessageBox.Show(this, "The folder does not exist. Choose another folder with Browse.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var dropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();
        foreach (var path in paths)
        {
            var name = Path.GetFileName(path);
            if (!File.Exists(path) || !name.EndsWith(".epub", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{name}: not an EPUB file");
                continue;
            }

            var relative = Path.GetRelativePath(folder, path);
            bool inFolder = !Path.IsPathRooted(relative) && relative.Split('\\')[0] != "..";
            string epub;
            if (inFolder)
            {
                epub = Path.Combine(folder, relative);   // written the same way as in FindEpubs
            }
            else
            {
                // Two books with the same file name would share one report, so replace the one that is there, also in another subfolder
                epub = rowsByPath.Keys.FirstOrDefault(p => string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase))
                       ?? Path.Combine(folder, "input", name);
                if (File.Exists(epub) &&
                    MessageBox.Show(this, $"{Path.GetRelativePath(folder, epub)} already exists. Replace it with the dropped file?", Text,
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    Log($"Not added, the file in the folder was kept: {name}");
                    continue;
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(epub)!);
                    File.Copy(path, epub, overwrite: true);
                    Log($"Copied {name} to {epub}");
                }
                catch (Exception ex)
                {
                    problems.Add($"{name}: {ex.Message}");
                    continue;
                }
            }

            if (!rowsByPath.TryGetValue(epub, out var item)) item = AddRow(folder, epub);
            else if (!inFolder)
            {
                // The file was replaced, so its report and issue count are about the old one
                item.SubItems[1].Text = File.Exists(ValidatorRunner.SummaryPath(folder, epub)) ? "Of the replaced file" : "None yet";
                item.SubItems[2].Text = "";
                item.SubItems[3].Text = ModifiedText(epub);
            }
            dropped.Add(epub);
        }

        if (dropped.Count > 0)
        {
            foreach (ListViewItem item in epubList.Items) item.Checked = dropped.Contains((string)item.Tag!);
            rowsByPath[dropped.First()].EnsureVisible();
            statusLabel.Text = $"{epubList.Items.Count} EPUB file(s), {dropped.Count} ticked";
        }
        if (problems.Count > 0)
            MessageBox.Show(this, "Not added:\n\n" + string.Join("\n", problems), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

        // Without "Rewrite existing reports" the check would skip these files, and the old report would look like the new one
        int withReport = dropped.Count(epub => File.Exists(ValidatorRunner.SummaryPath(folder, epub)));
        if (withReport > 0 && !overwriteBox.Checked &&
            MessageBox.Show(this, $"{withReport} of the dropped file(s) already have a report, so Run would skip them.\n\nTurn on \"{overwriteBox.Text}\"?", Text,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            overwriteBox.Checked = true;
    }

    /// <summary>The group names in a "group = a, b" value</summary>
    static HashSet<string> SplitNames(string? value) =>
        (value ?? "").Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when a rule has a value for a tag</summary>
    static bool HasTag(string? value) => !string.IsNullOrWhiteSpace(value);

    /// <summary>Fills a filter box with "any" and the tags the rules in Tests.cs have, and selects the value from settings.txt</summary>
    static void FillTags(ComboBox box, Func<TestRule, string?> tag, string? value)
    {
        box.Items.Clear();
        box.Items.Add(Any);
        box.Items.AddRange(Tests.TESTS.Select(tag)
                                      .Where(v => !string.IsNullOrWhiteSpace(v))
                                      .SelectMany(v => v!.Split(','))
                                      .Select(v => v.Trim())
                                      .Where(v => v.Length > 0)
                                      .Distinct(StringComparer.OrdinalIgnoreCase)
                                      .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
                                      .Cast<object>()
                                      .ToArray());
        box.Text = string.IsNullOrWhiteSpace(value) ? Any : value.Trim();
    }

    /// <summary>The value of a filter box, or null for "any"</summary>
    static string? FilterValue(ComboBox box)
    {
        var value = box.Text.Trim();
        return value.Length == 0 || value.Equals(Any, StringComparison.OrdinalIgnoreCase) ? null : value;
    }

    /// <summary>
    /// Runs the check on the ticked EPUB files in the background, with the settings shown in the window.
    /// </summary>
    async Task RunCheckAsync()
    {
        var folder = Folder;
        var groups = groupsList.CheckedItems.Cast<GroupItem>().Select(g => g.Name).ToList();
        if (groupsRadio.Checked && groups.Count == 0)
        {
            MessageBox.Show(this, "Tick at least one group, or choose rules.txt.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var epubs = epubList.CheckedItems.Cast<ListViewItem>().Select(i => (string)i.Tag!).ToList();
        if (epubs.Count == 0)
        {
            MessageBox.Show(this, "Tick at least one EPUB file.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var settings = new RunSettings
        {
            Library = FilterValue(libraryBox),
            Language = FilterValue(languageBox),
            MathMLVersion = FilterValue(versionBox),
            Group = groupsRadio.Checked ? string.Join(", ", groups) : null,
            OverwriteReports = overwriteBox.Checked
        };

        cancelSource = new CancellationTokenSource();
        var cancel = cancelSource.Token;
        checkedCount = skippedCount = 0;
        progressBar.Maximum = epubs.Count;
        progressBar.Value = 0;
        statusLabel.Text = $"0 of {epubs.Count}";
        SetRunning(true);
        logWriter.WriteHeading($"* New run {DateTime.Now:yyyy-MM-dd HH:mm}");

        var progress = new Progress<EpubResult>(ShowProgress);
        try
        {
            int exitCode = await Task.Run(() => ValidatorRunner.Run(folder, settings, epubs, progress, cancel));
            if (exitCode == 2)
            {
                statusLabel.Text = "Stopped: see the log";
                MessageBox.Show(this, "The check could not run. The log says why.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (cancel.IsCancellationRequested && progressBar.Value < epubs.Count)
            {
                statusLabel.Text = $"Cancelled after {progressBar.Value} of {epubs.Count}";
            }
            else
            {
                statusLabel.Text = $"Done: {checkedCount} checked, {skippedCount} skipped";
            }
        }
        catch (Exception ex)
        {
            Log($"The check stopped because of an error: {ex}");
            statusLabel.Text = "Stopped by an error: see the log";
            MessageBox.Show(this, "The check stopped because of an error:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            cancelSource.Dispose();
            cancelSource = null;
            SetRunning(false);
        }

        if (closeWhenDone) Close();
    }

    /// <summary>Shows what is happening to a book in the list and in the progress bar</summary>
    void ShowProgress(EpubResult r)
    {
        rowsByPath.TryGetValue(r.EpubPath, out var item);
        switch (r.Status)
        {
            case EpubStatus.Checking:
                if (item != null) { item.SubItems[1].Text = "Checking…"; item.SubItems[2].Text = ""; item.SubItems[3].Text = ModifiedText(r.EpubPath); item.EnsureVisible(); }
                return;
            case EpubStatus.Skipped:
                skippedCount++;
                if (item != null) item.SubItems[1].Text = "Skipped: report exists";
                break;
            case EpubStatus.Done:
                checkedCount++;
                if (item != null) { item.SubItems[1].Text = "Written now"; item.SubItems[2].Text = r.IssueCount.ToString(); }
                break;
            case EpubStatus.ReportNotWritten:
                checkedCount++;
                if (item != null) { item.SubItems[1].Text = "Not written: see the log"; item.SubItems[2].Text = r.IssueCount.ToString(); }
                break;
        }
        progressBar.Value = Math.Min(r.Index, progressBar.Maximum);
        statusLabel.Text = $"{r.Index} of {r.Total}";
    }

    /// <summary>Turns the controls off during a check, and on again after it</summary>
    void SetRunning(bool running)
    {
        runButton.Enabled = !running;
        cancelButton.Enabled = running;
        foreach (var control in new Control[] { browseButton, reloadButton, rulesTxtRadio, groupsRadio, groupsList, editRulesButton, editGroupsButton,
                                                editSettingsButton, libraryBox, languageBox, versionBox, overwriteBox, tickAllLink, tickNoneLink })
            control.Enabled = !running;
    }

    /// <summary>Stops the check after the book being checked</summary>
    void CancelCheck()
    {
        cancelSource?.Cancel();
        cancelButton.Enabled = false;
        statusLabel.Text = "Stopping after the current file…";
    }

    /// <summary>During a check, the window closes only after the book being checked is finished</summary>
    void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (cancelSource == null) return;
        closeWhenDone = true;
        CancelCheck();
        e.Cancel = true;
    }

    /// <summary>Lets the user choose another folder, then reads it</summary>
    void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the folder with the EPUB files",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(Folder) ? Folder : ""
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        folderBox.Text = dialog.SelectedPath;
        LoadFolder();
    }

    /// <summary>Opens rules.txt, groups.txt or settings.txt in Notepad</summary>
    /// <param name="name">The file name</param>
    /// <param name="whenMissing">Shown when the file does not exist: how it gets there</param>
    /// <param name="afterEdit">Written to the log: what to do after editing</param>
    void EditFile(string name, string whenMissing, string afterEdit)
    {
        var file = Path.Combine(Folder, name);
        if (!File.Exists(file))
        {
            MessageBox.Show(this, $"There is no {name} in this folder yet. {whenMissing}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { file }, UseShellExecute = false });
            Log($"{name} is open in Notepad. {afterEdit}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open {name}:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Shows text in a small window, which can stay open next to Notepad so that text can be copied from it</summary>
    /// <param name="title">The title of the small window; if it is already open, it comes to the front</param>
    /// <param name="write">Writes the text to its text box</param>
    void ShowText(string title, Action<BoldTextBox> write)
    {
        var window = OwnedForms.FirstOrDefault(f => f.Text == title);
        if (window != null)
        {
            window.Activate();
            return;
        }

        var box = new BoldTextBox { BorderStyle = BorderStyle.None };
        window = new Form { Text = title, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, BackColor = box.BackColor, Padding = new Padding(8, 8, 0, 0) };
        window.SuspendLayout();   // without this, the size does not follow the scaling of the screen
        window.AutoScaleDimensions = new SizeF(96F, 96F);
        window.AutoScaleMode = AutoScaleMode.Dpi;
        window.ClientSize = new Size(700, 460);
        window.Controls.Add(box);
        window.ResumeLayout(false);
        window.PerformLayout();
        window.Load += (s, e) => { write(box); box.Select(0, 0); };
        window.Show(this);
    }

    /// <summary>Writes the ID and description of every rule. The other lines are comments, so any part can be pasted in rules.txt or groups.txt</summary>
    static void WriteRuleList(BoldTextBox box)
    {
        box.AppendText($"# All {Tests.TESTS.Count} rules. Copy the IDs you need to rules.txt, or to a group in groups.txt.\n\n");
        foreach (var rule in Tests.TESTS)
        {
            box.AppendBoldLine(rule.Id);
            box.AppendText($"# {rule.Description}\n\n");
        }
    }

    /// <summary>Writes an example of rules.txt, groups.txt and settings.txt</summary>
    static void WriteExample(BoldTextBox box)
    {
        box.AppendBoldLine("Example of rules.txt");
        box.AppendText("""
              math-hyphen-minus-used
              math-missing-invisible-times


            """);
        box.AppendBoldLine("Example of groups.txt");
        box.AppendText("""
              Group = tibi-basic
                math-mfenced
                math-hyphen-minus-used
                math-missing-invisible-times
              Group = tibi-extra
                math-hyphen-minus-used
                math-missing-invisible-times


            """);
        box.AppendBoldLine("Example of settings.txt");
        box.AppendText("""
              group = tibi-basic

              # Or more than one group. Use only one "group" line, because only the last one counts:
              group = tibi-basic, tibi-extra
            """);
    }

    /// <summary>True when the mouse is over the check box of a file in the list</summary>
    bool MouseOnCheckBox() =>
        epubList.HitTest(epubList.PointToClient(Cursor.Position)).Location == ListViewHitTestLocations.StateImage;

    /// <summary>Ticks or unticks all EPUB files</summary>
    void TickAll(bool tick)
    {
        foreach (ListViewItem item in epubList.Items) item.Checked = tick;
    }

    /// <summary>Opens the summary HTML of the selected EPUB file in the default browser</summary>
    void OpenSelectedReport()
    {
        if (epubList.SelectedItems.Count == 0) return;
        var summary = ValidatorRunner.SummaryPath(Folder, (string)epubList.SelectedItems[0].Tag!);
        if (!File.Exists(summary))
        {
            MessageBox.Show(this, "This file has no report yet. Tick it and press Run.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(summary) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open the report:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Shares the list width between the columns: file 44 %, report 24 %, issues 10 %, last modified 22 %</summary>
    void SizeColumns()
    {
        int width = epubList.ClientSize.Width;
        if (width <= 0) return;
        epubList.Columns[1].Width = width * 24 / 100;
        epubList.Columns[2].Width = width * 10 / 100;
        epubList.Columns[3].Width = width * 22 / 100;
        epubList.Columns[0].Width = width - epubList.Columns[1].Width - epubList.Columns[2].Width - epubList.Columns[3].Width - 1;
    }
}
