// ============================================================
// LogWriter.cs
// Sends the console output to the log box of the window.
//
// The check writes its messages with Console.WriteLine, also
// from the background thread. This writer only collects the
// text; a timer on the window's thread adds it to the TextBox
// about ten times a second. One update per line would flood the
// window during a big check, so that it could not keep up with
// clicks such as Cancel.
// ============================================================

using System.Text;

namespace MathML_Validator_GUI;

/// <summary>
/// A TextWriter that collects everything written to it, from any thread, and adds it to a TextBox in batches.
/// </summary>
sealed class LogWriter : TextWriter
{
    /// <summary>When the log gets longer than this, only the newest half is kept</summary>
    const int MaxLength = 1_000_000;

    readonly TextBox box;
    readonly StringBuilder pending = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };

    /// <summary>Must be created on the window's thread, because the timer runs there</summary>
    public LogWriter(TextBox box)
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

        if (box.TextLength + text.Length > MaxLength)
        {
            // Keep the newest half, so that a long log does not slow the window down
            var all = box.Text + text;
            box.Text = all.Substring(all.Length - MaxLength / 2);
            box.SelectionStart = box.TextLength;
            box.ScrollToCaret();
            return;
        }
        box.AppendText(text);
    }
}
