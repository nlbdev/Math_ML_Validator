// ============================================================
// LogWriter.cs
// Sends the console output to the log box of the window.
//
// The check writes its messages with Console.WriteLine, also
// from the background thread. This writer only collects the
// text; a timer on the window's thread adds it to the log box
// about ten times a second. One update per line would flood the
// window during a big check, so that it could not keep up with
// clicks such as Cancel.
//
// Also holds BoldTextBox, the text box with bold lines that is
// used for the log.
// ============================================================

using System.Text;

namespace MathML_Validator_GUI;

/// <summary>
/// A TextWriter that collects everything written to it, from any thread, and adds it to the log box in batches.
/// </summary>
sealed class LogWriter : TextWriter
{
    /// <summary>When the log gets longer than this, only the newest half is kept</summary>
    const int MaxLength = 1_000_000;

    readonly BoldTextBox box;
    readonly StringBuilder pending = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };

    /// <summary>Must be created on the window's thread, because the timer runs there</summary>
    public LogWriter(BoldTextBox box)
    {
        this.box = box;
        timer.Tick += (s, e) => AddPendingText();
        box.Disposed += (s, e) => timer.Dispose();
        timer.Start();
    }

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value) { lock (pending) pending.Append(value); }

    public override void Write(char[] buffer, int index, int count) { lock (pending) pending.Append(buffer, index, count); }

    public override void Write(string? value) { if (value != null) lock (pending) pending.Append(value); }

    public override void WriteLine(string? value) { lock (pending) pending.Append(value).Append(Environment.NewLine); }

    /// <summary>Adds a bold line with an empty line above and below it; runs on the window's thread</summary>
    public void WriteHeading(string line)
    {
        WriteLine("");
        AddPendingText();   // what was written before the heading comes above it
        box.AppendBoldLine(line);
        WriteLine("");
    }

    /// <summary>Empties the log, also the text that is not shown yet; runs on the window's thread</summary>
    public void Clear()
    {
        lock (pending) pending.Clear();
        box.Clear();
    }

    /// <summary>Adds the collected text to the box; runs on the window's thread</summary>
    void AddPendingText()
    {
        string text;
        lock (pending)
        {
            if (pending.Length == 0) return;
            text = pending.ToString();
            pending.Clear();
        }
        if (box.IsDisposed) return;

        // Keep the newest half, so that a long log does not slow the window down
        int length = box.TextLength + text.Length;
        if (length > MaxLength) box.RemoveStart(length - MaxLength / 2);

        box.AppendText(text);
        box.ScrollToCaret();   // a RichTextBox without the focus does not follow the new text by itself
    }
}

/// <summary>
/// A read-only text box that can show lines in bold: the log, "List all rules" and "Example".
/// </summary>
sealed class BoldTextBox : RichTextBox
{
    /// <summary>The text of the lines that are bold</summary>
    readonly HashSet<string> boldLines = new();

    public BoldTextBox()
    {
        ReadOnly = true;
        DetectUrls = false;
        BackColor = SystemColors.Window;
        Font = new Font("Consolas", 9F);
        Dock = DockStyle.Fill;

        // A RichTextBox has no right-click menu of its own
        ContextMenuStrip = new ContextMenuStrip();
        ContextMenuStrip.Items.Add("Copy", null, (s, e) => Copy());
        ContextMenuStrip.Items.Add("Select all", null, (s, e) => SelectAll());
    }

    /// <summary>Adds a line in bold</summary>
    public void AppendBoldLine(string line)
    {
        boldLines.Add(line);
        int start = TextLength;
        AppendText(line + Environment.NewLine);
        MakeBold(start, line.Length);
    }

    /// <summary>Removes text from the start. Setting Text would remove the bold as well</summary>
    public void RemoveStart(int length)
    {
        ReadOnly = false;   // a read-only box keeps its text
        Select(0, length);
        SelectedText = "";
        ReadOnly = true;
    }

    /// <summary>On a screen with another scaling the box gets a new font, which removes the bold: make the lines bold again</summary>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (boldLines.Count == 0) return;
        int start = 0;
        foreach (var line in Text.Split('\n'))
        {
            if (boldLines.Contains(line)) MakeBold(start, line.Length);
            start += line.Length + 1;
        }
    }

    void MakeBold(int start, int length)
    {
        int oldStart = SelectionStart, oldLength = SelectionLength;
        Select(start, length);
        using var bold = new Font(SelectionFont ?? Font, FontStyle.Bold);
        SelectionFont = bold;
        Select(oldStart, oldLength);
    }
}
