// ============================================================
// MainForm.cs
// The window of the MathML validator.
//
// Shows the folder, the rule source (rules.txt or groups from
// groups.txt), the library/language/MathML version filter,
// "Rewrite existing reports" and the EPUB files, and runs the
// same check as the console program (ValidatorRunner) in the
// background. The starting values come from settings.txt; the
// window never writes settings.txt.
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
    readonly Button browseButton = new() { Text = "Browse…", AutoSize = true };
    readonly Button reloadButton = new() { Text = "Reload", AutoSize = true };
    readonly RadioButton rulesTxtRadio = new() { Text = "Rules from rules.txt", AutoSize = true };
    readonly RadioButton groupsRadio = new() { Text = "Groups from groups.txt (tick one or more)", AutoSize = true };
    readonly CheckedListBox groupsList = new() { CheckOnClick = true, IntegralHeight = false, Dock = DockStyle.Fill };
    readonly Button editGroupsButton = new() { Text = "Edit groups.txt", AutoSize = true };
    readonly ComboBox libraryBox = new() { Dock = DockStyle.Fill };
    readonly ComboBox languageBox = new() { Dock = DockStyle.Fill };
    readonly ComboBox versionBox = new() { Dock = DockStyle.Fill };
    readonly CheckBox overwriteBox = new() { Text = "Rewrite existing reports", AutoSize = true };
    readonly ListView epubList = new() { View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill };
    readonly LinkLabel tickAllLink = new() { Text = "Tick all", AutoSize = true };
    readonly LinkLabel tickNoneLink = new() { Text = "Tick none", AutoSize = true };
    readonly Button runButton = new() { Text = "Run", AutoSize = true };
    readonly Button cancelButton = new() { Text = "Cancel", AutoSize = true, Enabled = false };
    readonly ProgressBar progressBar = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    readonly Label statusLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    readonly TextBox logBox = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window, Font = new Font("Consolas", 9F), Dock = DockStyle.Fill };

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
        MinimumSize = new Size(700, 560);
        StartPosition = FormStartPosition.CenterScreen;

        // Folder row
        var folderRow = Row(4);
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.Controls.Add(new Label { Text = "Folder", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        folderRow.Controls.Add(folderBox, 1, 0);
        folderRow.Controls.Add(browseButton, 2, 0);
        folderRow.Controls.Add(reloadButton, 3, 0);

        // Rules: rules.txt or groups from groups.txt
        var rulesPanel = new TableLayoutPanel { ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill };
        rulesPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // keeps the group list and its scroll bar inside the box
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rulesPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rulesPanel.Controls.Add(rulesTxtRadio, 0, 0);
        rulesPanel.Controls.Add(groupsRadio, 0, 1);
        rulesPanel.Controls.Add(groupsList, 0, 2);
        rulesPanel.Controls.Add(editGroupsButton, 0, 3);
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
        var filtersBox = new GroupBox { Text = "Filters", Dock = DockStyle.Fill };
        filtersBox.Controls.Add(filtersPanel);

        var settingsRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        settingsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settingsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settingsRow.Controls.Add(rulesBox, 0, 0);
        settingsRow.Controls.Add(filtersBox, 1, 0);

        // The EPUB files
        var epubHeader = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        epubHeader.Controls.Add(new Label { Text = "EPUB files (double-click a file to open its report):", AutoSize = true, Margin = new Padding(3, 6, 12, 3) });
        tickAllLink.Margin = new Padding(3, 6, 6, 3);
        tickNoneLink.Margin = new Padding(3, 6, 3, 3);
        epubHeader.Controls.Add(tickAllLink);
        epubHeader.Controls.Add(tickNoneLink);
        epubList.Columns.Add("File");
        epubList.Columns.Add("Report");
        epubList.Columns.Add("Issues", 60, HorizontalAlignment.Right);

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

        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 7, Dock = DockStyle.Fill, Padding = new Padding(8) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // keeps everything inside the window, also on a screen with another scaling
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // folder
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));     // rules and filters
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // EPUB header
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));       // EPUB list
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // run row
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // log label
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));       // log
        root.Controls.Add(folderRow, 0, 0);
        root.Controls.Add(settingsRow, 0, 1);
        root.Controls.Add(epubHeader, 0, 2);
        root.Controls.Add(epubList, 0, 3);
        root.Controls.Add(runRow, 0, 4);
        root.Controls.Add(new Label { Text = "Log", AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, 0, 5);
        root.Controls.Add(logBox, 0, 6);
        Controls.Add(root);

        // Everything the check writes to the console goes to the log
        Console.SetOut(new LogWriter(logBox));
        folderBox.Text = folder;

        browseButton.Click += (s, e) => BrowseFolder();
        reloadButton.Click += (s, e) => LoadFolder();
        editGroupsButton.Click += (s, e) => EditGroups();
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
                var item = new ListViewItem(Path.GetRelativePath(folder, epub)) { Tag = epub, Checked = true };
                item.SubItems.Add(File.Exists(ValidatorRunner.SummaryPath(folder, epub)) ? "From an earlier run" : "None yet");
                item.SubItems.Add("");
                epubList.Items.Add(item);
                rowsByPath[epub] = item;
            }
        }
        catch (Exception ex)
        {
            Log($"Could not list the EPUB files: {ex.Message}");
        }
        statusLabel.Text = $"{epubList.Items.Count} EPUB file(s)";
    }

    /// <summary>The group names in a "group = a, b" value</summary>
    static HashSet<string> SplitNames(string? value) =>
        (value ?? "").Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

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
        Log($"--- Check started {DateTime.Now:yyyy-MM-dd HH:mm:ss} ---");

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
                if (item != null) { item.SubItems[1].Text = "Checking…"; item.SubItems[2].Text = ""; item.EnsureVisible(); }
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
        foreach (var control in new Control[] { browseButton, reloadButton, rulesTxtRadio, groupsRadio, groupsList, editGroupsButton,
                                                libraryBox, languageBox, versionBox, overwriteBox, tickAllLink, tickNoneLink })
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

    /// <summary>Opens groups.txt in Notepad</summary>
    void EditGroups()
    {
        var groupsFile = Path.Combine(Folder, "groups.txt");
        if (!File.Exists(groupsFile))
        {
            MessageBox.Show(this, "There is no groups.txt in this folder yet. The first check writes an example.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { groupsFile }, UseShellExecute = false });
            Log("groups.txt is open in Notepad. Save it, then press Reload to see the changes.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open groups.txt:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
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

    /// <summary>Shares the list width between the columns: file 60 %, report 28 %, issues 12 %</summary>
    void SizeColumns()
    {
        int width = epubList.ClientSize.Width;
        if (width <= 0) return;
        epubList.Columns[1].Width = width * 28 / 100;
        epubList.Columns[2].Width = width * 12 / 100;
        epubList.Columns[0].Width = width - epubList.Columns[1].Width - epubList.Columns[2].Width - 1;
    }
}
