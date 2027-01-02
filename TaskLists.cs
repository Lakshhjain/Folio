using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml.Serialization;

public class TaskList {
    public string Name = "My tasks";
    public string Draft = "";
    public List<NoteTask> Tasks = new List<NoteTask>();
}

public class Notebook {
    private string text = "";
    public string Text {
        get { return text; }
        set { text = (value ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"); }
    }
    public List<TaskList> Lists = new List<TaskList>();
    public int ActiveList;
    [XmlIgnore] public TaskList Current { get { return Lists[ActiveList]; } }

    // Read the original single-list notebook without duplicating its tasks on save.
    [XmlArray("Tasks")] public List<NoteTask> OldTasks = new List<NoteTask>();
    [XmlElement("Draft")] public string OldDraft;
    public bool ShouldSerializeOldTasks() { return false; }
    public bool ShouldSerializeOldDraft() { return false; }

    public void OpenLists() {
        if (Lists.Count == 0) Lists.Add(new TaskList { Tasks = OldTasks, Draft = OldDraft ?? "" });
        if (ActiveList < 0 || ActiveList >= Lists.Count) ActiveList = 0;
    }
}

static class TaskPaste {
    // Avoid treating decimals, years, or hyphens in prose as item boundaries.
    const string Number = @"(?:\([0-9]{1,3}\)|[0-9]{1,3}[.)])(?=\s|\p{L}|$)";
    const string Box = @"(?:\[[ xX✓✔]?\]|[☐☑☒✓✔✅⬜])\uFE0F?";
    const string Dot = @"[•◦▪▫●○‣⁃◆►·]";
    const string Dash = @"[-*+–—](?=\s|$)";
    static readonly Regex Marker = new Regex(@"(?<!\S)(?:(?:(?<number>" + Number + ")|" + Dot +
        "|(?<dash>" + Dash + @"))\s*(?<box>" + Box + @")?|(?<box>" + Box + @"))");
    static readonly Regex Checked = new Regex("[xX☑☒✓✔✅]");
    static int IndexOfItem(Match match) {
        string number = match.Groups["number"].Value;
        return number.Length == 0 ? -1 : int.Parse(number.Trim('(', ')', '.'));
    }

    public static List<NoteTask> Parse(string input, out bool marked) {
        var result = new List<NoteTask>();
        marked = false;
        foreach (string raw in input.Split(new char[] {'\r','\n','\u2028','\u2029','\u0085'}, StringSplitOptions.RemoveEmptyEntries)) {
            string line = raw.Trim();
            int start = 0, previous = -1;
            bool done = false;
            foreach (Match match in Marker.Matches(line)) {
                int number = IndexOfItem(match);
                if (match.Index != 0) {
                    if (match.Groups["dash"].Success && !match.Groups["box"].Success) continue;
                    // "Study chapter 1. Review it." is prose. Require a sequence
                    // for inline numbers, and keep trailing page numbers intact.
                    if (number >= 0) {
                        if (match.Index + match.Length == line.Length) continue;
                        if (previous < 0) {
                            if (number != 1 || IndexOfItem(match.NextMatch()) != 2) continue;
                        } else if (number != previous + 1) continue;
                    }
                    Add(line.Substring(start, match.Index - start), result, done);
                }
                marked = true;
                previous = number;
                done = Checked.IsMatch(match.Groups["box"].Value);
                start = match.Index + match.Length;
            }
            Add(line.Substring(start), result, done);
        }
        return result;
    }

    static void Add(string part, List<NoteTask> result, bool done) {
        string text = part.Trim();
        if (text.Length > 0) result.Add(new NoteTask { Text = text, Done = done });
    }
}

// Intercept native Paste as well as keyboard shortcuts before a single-line
// Windows edit control can discard everything after the first newline.
sealed class TaskField : TextBox {
    public Func<string, bool> Import;
    public Func<string> ReadPaste = Clipboard.GetText;

    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr window, int message, IntPtr param, string text);

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        if (AccessibleName == "New task")
            SendMessage(Handle, 0x1501, (IntPtr)1, "Add or paste tasks");
    }
    bool PasteTasks() {
        try { return Import(ReadPaste()); }
        catch (ExternalException) {
            MessageBox.Show(FindForm(), "Clipboard unavailable. Try pasting again.", "Folio");
            return true;
        }
    }
#if TEST
    public bool TestKey(Keys keys) {
        var message = Message.Create(Handle, 0x100, (IntPtr)(keys & Keys.KeyCode), IntPtr.Zero);
        return ProcessCmdKey(ref message, keys);
    }
#endif
    protected override bool ProcessCmdKey(ref Message msg, Keys keys) {
        if ((keys == (Keys.Control | Keys.V) || keys == (Keys.Shift | Keys.Insert)) && PasteTasks()) return true;
        return base.ProcessCmdKey(ref msg, keys);
    }
    protected override void WndProc(ref Message msg) {
        if (msg.Msg == 0x302 && PasteTasks()) return;
        base.WndProc(ref msg);
    }
}

partial class Folio {
    Button listPicker, undoPaste;
    int pasteCount;
    TaskList CurrentList { get { return notebook.Current; } }

    void PickTaskList() {
        ShowOptions(listPicker, menu => {
            foreach (var list in notebook.Lists) {
                var target = list;
                string name = list.Name.Replace("&", "&&");
                Item(menu, (list == CurrentList ? "✓  " : "    ") + name + "   " +
                    list.Tasks.Count(t => t.Done) + " / " + list.Tasks.Count, () => SwitchList(target));
            }
        });
    }
    void SwitchList(TaskList list) {
        draft.Focus();
        notebook.ActiveList = notebook.Lists.IndexOf(list);
        draft.Text = list.Draft;
        draft.SelectionStart = draft.TextLength;
        ResetTasks(0);
        ChangeNotes();
    }
    void NameList(bool create) {
        var owner = taskSection.FindForm();
        string name = create ? "" : CurrentList.Name;
        while (true) {
            name = Ask(create ? "New to-do list" : "Rename list", name, owner);
            if (name == "") return;
            if (!notebook.Lists.Any(l => (create || l != CurrentList) && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))) break;
            MessageBox.Show(owner, "A list with that name already exists. Choose another name.", "Folio");
        }
        if (create) {
            var list = new TaskList { Name = name };
            notebook.Lists.Add(list);
            SwitchList(list);
        } else {
            CurrentList.Name = name;
            CountTasks();
            ChangeNotes();
        }
    }
    void DeleteList() {
        if (notebook.Lists.Count < 2) return;
        if (MessageBox.Show(taskSection.FindForm(), "Delete \"" + CurrentList.Name + "\" and all its tasks and draft?",
            "Folio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        int index = notebook.ActiveList;
        notebook.Lists.RemoveAt(index);
        SwitchList(notebook.Lists[Math.Min(index, notebook.Lists.Count - 1)]);
    }
    void ListOptions(Button more) {
        ShowOptions(more, menu => {
            Item(menu, "Rename list...", () => NameList(false));
            Item(menu, "Delete list...", DeleteList);
            menu.Items[1].Enabled = notebook.Lists.Count > 1;
        });
    }
    Panel ListBar() {
        var bar = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0,0,0,4) };
        listPicker = NoteButton("", 100, PickTaskList);
        listPicker.Dock = DockStyle.Fill;
        listPicker.AutoEllipsis = true;
        listPicker.UseMnemonic = false;
        listPicker.TextAlign = ContentAlignment.MiddleLeft;
        listPicker.BackColor = Color.FromArgb(37,41,48);
        Button more = null;
        more = NoteButton("•••", 36, () => ListOptions(more));
        more.AccessibleName = "List options";
        tip.SetToolTip(more, "Rename or delete list");
        bar.Controls.AddRange(new Control[] { listPicker, more });
        return bar;
    }

    TaskField NewTaskField(string name, string text) {
        var field = new TaskField { AccessibleName = name, Text = text, BackColor = paper, ForeColor = ink,
            BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, MaxLength = 0 };
        field.Import = value => ImportTasks(field, value);
        return field;
    }
    bool ImportTasks(TextBox field, string value) {
        if (string.IsNullOrWhiteSpace(value)) return false;
        bool marked;
        var items = TaskPaste.Parse(value, out marked);
        if (items.Count == 0) return false;
        // Single fragments can still be inserted into text being edited.
        if (items.Count == 1 && !marked && (field != draft || draft.TextLength > 0)) return false;
        int start = CurrentList.Tasks.Count;
        CurrentList.Tasks.AddRange(items);
        draft.Focus();
        ResetTasks(start * TaskHeight);
        pasteCount = items.Count;
        undoPaste.Text = "Undo paste (" + pasteCount + ")";
        undoPaste.Visible = true;
        ChangeNotes();
        return true;
    }
    void ForgetPaste() {
        pasteCount = 0;
        undoPaste.Visible = false;
    }
    void UndoTaskPaste() {
        if (pasteCount == 0) return;
        var tasks = CurrentList.Tasks;
        tasks.RemoveRange(tasks.Count - pasteCount, pasteCount);
        draft.Focus();
        ResetTasks(int.MaxValue);
        ChangeNotes();
    }

    // Keep a small window of controls even for thousands of pasted rows.
    int firstTask, taskOffset;
    int TaskExtent { get { return 6 + TaskHeight * CurrentList.Tasks.Count; } }
    void ResetTasks(int offset) {
        ForgetPaste();
        CountTasks();
        taskOffset = Math.Max(0, Math.Min(offset, TaskExtent - taskViewport.Height));
        DisplayTasks(true);
        taskRail.Invalidate();
    }
    bool renderingTasks;
    void DisplayTasks(bool rebuild) {
        if (renderingTasks) return;
        int visible = taskViewport.Height / TaskHeight + 2;
        int capacity = Math.Max(60, visible + 32);
        int total = CurrentList.Tasks.Count;
        int top = taskOffset / TaskHeight;
        if (rebuild || top < firstTask || Math.Min(total, top + visible) > firstTask + taskRows.Controls.Count) {
            renderingTasks = true;
            taskRows.SuspendLayout();
            try {
                if (taskRows.ContainsFocus) draft.Focus();
                firstTask = Math.Max(0, Math.Min(top - 16, total - capacity));
                for (int i = taskRows.Controls.Count - 1; i >= 0; --i) taskRows.Controls[i].Dispose();
                for (int i = firstTask; i < Math.Min(total, firstTask + capacity); ++i) TaskRow(CurrentList.Tasks[i]);
            } finally {
                taskRows.ResumeLayout(false);
                renderingTasks = false;
            }
        }
        taskRows.SetBounds(0, firstTask * TaskHeight - taskOffset, taskViewport.ClientSize.Width,
            6 + TaskHeight * taskRows.Controls.Count);
        if (rebuild) taskRows.PerformLayout();
    }
}

#if TEST
partial class Folio {
    void TestNameList(bool create, string name) {
        using (var timer = new Timer { Interval = 50 }) {
            timer.Tick += delegate {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == (create ? "New to-do list" : "Rename list"));
                if (dialog == null || dialog == taskSection.FindForm()) return;
                timer.Stop();
                dialog.Controls.OfType<TextBox>().Single().Text = name;
                dialog.AcceptButton.PerformClick();
            };
            timer.Start();
            NameList(create);
        }
    }
    void CheckLists() {
        System.IO.File.WriteAllText(System.IO.Path.Combine(root, "notebook.xml"),
            "<Notebook><Draft>Pending</Draft><Text>Keep this note</Text><Tasks><NoteTask><Text>Old task</Text><Done>true</Done></NoteTask></Tasks></Notebook>");
        ToggleNotes();
        bool marked;
        var parsed = TaskPaste.Parse("Study chapter 1. Review it.\nBuy 2.5 kg - rice\n(1)Read (2)Write\n- [x] A - [ ] B\n1. Study unit 2.\n☑ Finished\n✅ Done", out marked);
        if (!parsed.Select(t => t.Text).SequenceEqual(new[] { "Study chapter 1. Review it.", "Buy 2.5 kg - rice", "Read", "Write", "A", "B", "Study unit 2.", "Finished", "Done" }) ||
            parsed.Count(t => t.Done) != 3) throw new Exception("Mixed markers and prose");
        var original = CurrentList;
        if (original.Name != "My tasks" || draft.Text != "Pending" || !original.Tasks.Single().Done || editor.Text != "Keep this note") throw new Exception("Old notebook");
        TestNameList(true, "New subject");
        TestNameList(false, "Digital communication");
        var list = CurrentList;
        if (list.Name != "Digital communication" || notebook.Lists.Count != 2) throw new Exception("Create or rename");
        var field = (TaskField)draft;
        field.ReadPaste = () => "1. Read notes\r\n2) Review Fourier series\n\n- [x] Check results\n☐ Solve 2.5 V problem\n• Revise QPSK";
        field.Paste();
        if (!list.Tasks.Select(t => t.Text).SequenceEqual(new[] { "Read notes", "Review Fourier series", "Check results", "Solve 2.5 V problem", "Revise QPSK" }) ||
            !list.Tasks[2].Done || !taskTitle.Text.EndsWith("1 / 5") || !undoPaste.Visible) throw new Exception("Native paste");
        using (var pic = new Bitmap(notePanel.Width,notePanel.Height)) {
            notePanel.DrawToBitmap(pic,notePanel.ClientRectangle);
            pic.Save("work/list-preview.png");
        }
        draft.Text = "Second draft";
        undoPaste.PerformClick();
        if (list.Tasks.Count != 0 || draft.Text != "Second draft") throw new Exception("Undo paste");
        MoveNotes();
        field.ReadPaste = () => "1) Alpha 2) Beta 3) Gamma\n• Delta • Epsilon\n- [ ] Zeta\n[x] Eta\nTheta\nIota";
        if (!field.TestKey(Keys.Control | Keys.V)) throw new Exception("Ctrl+V");
        if (list.Tasks.Count != 9 || list.Tasks[2].Text != "Gamma" || !list.Tasks[6].Done || draft.Text != "Second draft") throw new Exception("Inline list and floating paste");
        SwitchList(original);
        if (draft.Text != "Pending" || taskRows.Controls.Count != 1 || undoPaste.Visible) throw new Exception("Switch list");
        SwitchList(list);
        FlushNotes();
        var copy = Read<Notebook>("notebook");
        if (copy.ActiveList != 1 || copy.Current.Tasks.Count != 9 || copy.Current.Draft != "Second draft" ||
            copy.Lists[0].Tasks.Single().Text != "Old task" || copy.Lists[0].Draft != "Pending" || copy.Text != "Keep this note") throw new Exception("Save lists");
        AnswerClearTasks(DialogResult.Yes);
        if (original.Tasks.Count != 1 || list.Tasks.Count != 0) throw new Exception("Scoped clear");
        field.ReadPaste = () => string.Join("\r\n", Enumerable.Range(1,3000).Select(i => "Task " + i));
        if (!field.TestKey(Keys.Shift | Keys.Insert)) throw new Exception("Shift+Insert");
        taskRail.Go(int.MaxValue);
        if (taskRows.Controls.Count > 100 || list.Tasks.Count != 3000 || taskRows.Bottom != taskViewport.Height ||
            taskRows.Controls[0].Controls.OfType<Panel>().Single().Controls.OfType<TextBox>().Single().Text != "Task 3000") throw new Exception("Long list bottom");
        taskRail.Go(8000);
        if (taskRows.Top > 0 || taskRows.Bottom < taskViewport.Height) throw new Exception("Long list scroll");
        taskRail.Go(0);
        if (firstTask != 0 || taskRows.Top != 0) throw new Exception("Long list top");
        undoPaste.PerformClick();
        if (list.Tasks.Count != 0 || original.Tasks.Count != 1) throw new Exception("Undo large paste");
        MoveNotes();
        AnswerClearTasks(DialogResult.No, DeleteList);
        if (notebook.Lists.Count != 2) throw new Exception("Cancel delete");
        AnswerClearTasks(DialogResult.Yes, DeleteList);
        if (notebook.Lists.Single() != original || draft.Text != "Pending") throw new Exception("Delete list");
        Log("Create, rename, delete, Ctrl+V, Shift+Insert and native Paste OK");
        Log("Old tasks, multi-list save, drafts, floating and docked list paste, scoped clear and 3000 tasks OK");
    }
}
#endif
