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
    public string Id = Guid.NewGuid().ToString("N");
    internal int Scroll;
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

    // Explicit heading markers keep normal questions and unmarked prose intact.
    static int HeadingLevel(string text) {
        return text.StartsWith("# ") ? 1 : text.StartsWith("## ") ? 2 : text.StartsWith("### ") ? 3 : 0;
    }
    public static NoteTask FromLine(string text) {
        int level = HeadingLevel(text);
        return new NoteTask { Text = level==0 ? text : text.Substring(level+1).Trim(), Heading=Math.Min(2,level) };
    }

    public static List<NoteTask> Parse(string input, out bool marked) {
        var result = new List<NoteTask>();
        marked = false;
        input=TaskTypesetter.ProtectMath(input,true);
        foreach (string raw in input.Split(new char[] {'\r','\n','\u2028','\u2029','\u0085'}, StringSplitOptions.RemoveEmptyEntries)) {
            string line = raw.Trim();
            if (HeadingLevel(line)!=0) {
                result.Add(FromLine(line));
                marked=true;
                continue;
            }
            int start = 0, previous = -1;
            bool done = false;
            foreach (Match match in Marker.Matches(TaskTypesetter.ProtectMath(line,false))) {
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
sealed partial class TaskField : TextBox {
    public Func<string, bool> Import;
    public Func<string> ReadPaste = Clipboard.GetText;

    void DrawHint(Graphics g) {
        string hint=Width<110 ? "Task" : Width<180 ? "Add or paste" : "Add or paste tasks";
        TextRenderer.DrawText(g,hint,Font,ClientRectangle,Color.FromArgb(147,159,175),
            TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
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
        if(Command!=null && Array.IndexOf(Hotkeys,keys)>=0){Command(keys);return true;}
        if ((keys == (Keys.Control | Keys.V) || keys == (Keys.Shift | Keys.Insert)) && PasteTasks()) return true;
        return base.ProcessCmdKey(ref msg, keys);
    }
    protected override void WndProc(ref Message msg) {
        if (msg.Msg == 0x302 && PasteTasks()) return;
        base.WndProc(ref msg);
        if ((msg.Msg==0xF || msg.Msg==0x318) && AccessibleName=="New task" && TextLength==0) {
            using (var g=msg.WParam==IntPtr.Zero ? CreateGraphics() : Graphics.FromHdc(msg.WParam)) DrawHint(g);
        }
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
                    TaskCount(list), () => ChooseList(target));
            }
        });
    }
    void SwitchList(TaskList list) {
        CurrentList.Scroll = taskOffset;
        draft.Focus();
        notebook.ActiveList = notebook.Lists.IndexOf(list);
        renderingTasks=true;
        try {
            draft.Text = list.Draft;
            draft.SelectionStart = draft.TextLength;
        } finally { renderingTasks=false; }
        ResetTasks(list.Scroll);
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
            ChooseList(list);
        } else {
            CurrentList.Name = name;
            UpdateListName(CurrentList);
            CountTasks();
            ChangeNotes();
        }
    }
    void DeleteList() {
        if (notebook.Lists.Count < 2) return;
        if (MessageBox.Show(taskSection.FindForm(), "Delete \"" + CurrentList.Name + "\" and all its tasks and draft?",
            "Folio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        int index = notebook.ActiveList;
        var deleted = CurrentList;
        var next = notebook.Lists[index+1 < notebook.Lists.Count ? index+1 : index-1];
        SwitchList(next);
        notebook.Lists.RemoveAt(index);
        notebook.ActiveList = notebook.Lists.IndexOf(next);
        RemoveListTab(deleted);
    }
    void ListOptions(Button more) {
        ShowOptions(more, menu => {
            Item(menu, "Rename list...", () => NameList(false));
            Item(menu, "Delete list...", DeleteList);
            menu.Items[1].Enabled = notebook.Lists.Count > 1;
            if (taskView == null) Item(menu, "Open as tab", () => OpenTaskTab(CurrentList));
            else {
                if (!headingButton.Visible) AddHeadingOptions(menu);
                Item(menu, "New list...", () => NameList(true));
                Item(menu, "Clear all...", ClearTasks);
                menu.Items[menu.Items.Count-1].Enabled=clearTasksButton.Enabled;
            }
        });
    }
    Panel ListBar() {
        var bar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0,0,0,4) };
        listPicker = NoteButton("", 100, PickTaskList);
        listPicker.Dock = DockStyle.Fill;
        listPicker.AutoEllipsis = true;
        listPicker.UseMnemonic = false;
        listPicker.TextAlign = ContentAlignment.MiddleLeft;
        listPicker.BackColor = Color.FromArgb(37,41,48);
        Button more = null;
        more = NoteButton("Menu", 58, () => ListOptions(more));
        listMore=more;
        more.AccessibleName = "List options";
        tip.SetToolTip(more, "Rename or delete list");
        openListButton = NoteButton("Open as tab", 108, () => OpenTaskTab(CurrentList));
        tip.SetToolTip(openListButton, "Open this list in its own Folio tab");
        bar.Controls.AddRange(new Control[] { listPicker, openListButton, more });
        return bar;
    }

    TaskField NewTaskField(string name, string text) {
        var field = new TaskField { AccessibleName = name, Text = text, BackColor = paper, ForeColor = ink,
            BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, MaxLength = 0 };
        field.Multiline = true;
        field.WordWrap = true;
        field.Font = taskFont;
        field.Import = value => ImportTasks(field, value);
        WireFormatting(field);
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
        ResetTasks(0, start);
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

    // Use the same Windows edit control for measuring and editing. Its line
    // breaks differ from DrawText, particularly for long words and equations.
    // The native edit rectangle must fit the largest font even at minimum split width.
    readonly TextBox taskMeasure = new TextBox { Multiline=true, Height=128, WordWrap=true, BorderStyle=BorderStyle.None };
    readonly Font taskFont = new Font("Segoe UI", 16, GraphicsUnit.Pixel);
    const int TaskSides = 30;
    sealed class RowMetrics {
        public string Text;
        public Font Face;
        public int Width,Height;
    }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<NoteTask,RowMetrics> measurements =
        new System.Runtime.CompilerServices.ConditionalWeakTable<NoteTask,RowMetrics>();
    Font BodyFont { get { return documentMode ? pageFont : taskFont; } }
    Font RowFont(NoteTask task) {
        if (task.Heading==0) return BodyFont;
        if (!documentMode) return smallHeading;
        return task.Heading==1 ? sectionFont : subsectionFont;
    }
    int RowInset(NoteTask task) {
        if (!documentMode) return 10;
        return task.Heading==0 ? 8 : (task.Heading==1 ? 20 : 16);
    }
    int firstTask, taskOffset, measuredWidth = -1;
    int[] taskStarts = new int[] { 0 };
    bool renderingTasks;
    int TaskExtent { get { return 6 + taskStarts[taskStarts.Length-1]; } }
    int TaskIndex(int y) {
        int i = Array.BinarySearch(taskStarts, Math.Max(0,y));
        return Math.Min(Math.Max(0, taskStarts.Length - 2), i < 0 ? ~i - 1 : i);
    }
    static readonly char[] lineBreaks={'\r','\n','\t'};
    int MeasureTask(NoteTask task) {
        var metrics=measurements.GetOrCreateValue(task);
        var face=RowFont(task);
        if(metrics.Face==face && metrics.Width==measuredWidth && metrics.Text==task.Text)return metrics.Height;
        int width=Math.Max(32,measuredWidth-(task.Heading==0?TaskSides:0));
        int height=face.Height;
        // A short, single line needs no native edit-control round trip.
        if(task.Text.Length>160 || task.Text.IndexOfAny(lineBreaks)>=0 ||
           TextRenderer.MeasureText(task.Text,face,Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine).Width+12>=width) {
            taskMeasure.Font=face;
            taskMeasure.Width=width;
            taskMeasure.Text=task.Text;
            height*=Math.Max(1,(int)SendMessage(taskMeasure.Handle,0xBA,IntPtr.Zero,IntPtr.Zero));
        }
        var preview=typesetter.Layout(task.Text,face,width);
        if(preview!=null)height=Math.Max(height,preview.Height);
        metrics.Face=face;metrics.Width=measuredWidth;metrics.Text=task.Text;
        return metrics.Height=height+RowInset(task)+(documentMode?9:12);
    }
    void MeasureList() {
        measuredWidth = taskViewport.ClientSize.Width;
        var tasks = CurrentList.Tasks;
        taskStarts = new int[tasks.Count+1];
        for (int i=0; i<tasks.Count; ++i)
            taskStarts[i+1] = taskStarts[i] + MeasureTask(tasks[i]);
    }
    void RemeasureRow(int index) {
        int delta = MeasureTask(CurrentList.Tasks[index]) - (taskStarts[index+1]-taskStarts[index]);
        if (delta == 0) return;
        for (int i=index+1; i<taskStarts.Length; ++i) taskStarts[i] += delta;
        taskOffset = Math.Min(taskOffset, Math.Max(0, TaskExtent - taskViewport.Height));
        DisplayTasks(true);
        taskRail.Invalidate();
    }
    void ResetTasks(int offset, int revealIndex = -1) {
        nextIndex=-1;
        ForgetPaste();
        CountTasks();
        MeasureList();
        if (revealIndex >= 0) offset = taskStarts[revealIndex];
        taskOffset = Math.Max(0, Math.Min(offset, TaskExtent - taskViewport.Height));
        DisplayTasks(true);
        taskRail.Invalidate();
    }
    void LayoutTasks() {
        if (renderingTasks || !taskViewport.Visible || taskViewport.Width < 1) return;
        if (measuredWidth != taskViewport.ClientSize.Width) {
            int i = Math.Min(CurrentList.Tasks.Count,TaskIndex(taskOffset));
            int within = taskOffset - taskStarts[i];
            MeasureList();
            taskOffset = taskStarts[i] + (i < CurrentList.Tasks.Count ?
                Math.Min(within, taskStarts[i+1]-taskStarts[i]-1) : 0);
        }
        taskOffset = Math.Min(taskOffset, Math.Max(0,TaskExtent-taskViewport.Height));
        DisplayTasks(false);
        taskRail.Invalidate();
    }
    void RevealTask(Control row) {
        if (renderingTasks) return;
        int top = taskStarts[firstTask]+row.Top;
        if (row.Height > taskViewport.Height) {
            if (top >= taskOffset + taskViewport.Height || top + row.Height <= taskOffset) taskRail.Go(top-6);
        } else if (top < taskOffset) taskRail.Go(top);
        else if (top+row.Height > taskOffset+taskViewport.Height) taskRail.Go(top+row.Height-taskViewport.Height);
    }
    void RevealCaret(TextBox field, int index) {
        if (!field.Focused || renderingTasks || field.IsDisposed) return;
        int y = taskStarts[index]+6+RowInset(CurrentList.Tasks[index])+field.GetPositionFromCharIndex(field.SelectionStart).Y;
        if (y < taskOffset) taskRail.Go(y-6);
        else if (y+field.Font.Height > taskOffset+taskViewport.Height)
            taskRail.Go(y+field.Font.Height+6-taskViewport.Height);
    }

    // Retain a small buffer of rows on both sides of the visible range.
    void DisplayTasks(bool rebuild) {
        if (renderingTasks) return;
        int total=CurrentList.Tasks.Count;
        int top=TaskIndex(taskOffset), bottom=TaskIndex(taskOffset+taskViewport.Height);
        var rows=taskRows.Controls;
        int end=firstTask+rows.Count;
        bool shift=top<firstTask || (total>0 && bottom>=end);
        if(!rebuild && !shift && taskRows.Width==measuredWidth &&
           taskRows.Height==6+taskStarts[end]-taskStarts[firstTask]) {
            taskRows.Top=taskStarts[firstTask]-taskOffset;
            return;
        }
        renderingTasks=true;
        taskRows.SuspendLayout();
        try {
            if(rebuild || shift) {
                // Keep overlapping controls (including the active editor) when crossing a buffer edge.
                int start=total<=30?0:Math.Max(0,top-5);
                int stop=total<=30?total:Math.Min(total,bottom+6);
                for(int i=end-1;i>=firstTask;i--) {
                    var row=rows[rows.Count-1-(i-firstTask)];
                    if(i>=start && i<stop && row.Tag==CurrentList.Tasks[i] &&
                       row.BackColor==(documentMode?pagePaper:paper))continue;
                    if(row.ContainsFocus)draft.Focus();
                    row.Dispose();
                }
                firstTask=start;
                for(int i=start;i<stop;i++) {
                    int position=rows.Count-1-(i-start);
                    if(position>=0 && rows[position].Tag==CurrentList.Tasks[i])continue;
                    TaskRow(CurrentList.Tasks[i],i);
                    rows.SetChildIndex(rows[rows.Count-1],position+1);
                }
                end=stop;
            }
            for(int i=firstTask;i<end;i++)rows[end-1-i].Height=taskStarts[i+1]-taskStarts[i];
            taskRows.SetBounds(0,taskStarts[firstTask]-taskOffset,measuredWidth,6+taskStarts[end]-taskStarts[firstTask]);
        } finally {
            taskRows.ResumeLayout(true);
            renderingTasks=false;
        }
    }

    // Keep a native checkbox for keyboard access and screen readers.
    sealed class PageCheck : CheckBox {
        bool over;
        int lineOffset;
        public void AlignLine(int height) { lineOffset=Math.Max(0,(height-27)/2);Invalidate(); }
        public PageCheck() {
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
        }
#if TEST
        public void VerifyPaint() {
            using(var surface=new Bitmap(Width,Height))
            using(var g=Graphics.FromImage(surface)) {
                foreach(var clip in new[]{ClientRectangle,new Rectangle(0,33,Width,Height-33)}) {
                    g.ResetClip();
                    g.Clear(Color.Magenta);
                    g.SetClip(clip);
                    using(var paint=new PaintEventArgs(g,clip))OnPaint(paint);
                    for(int y=clip.Top;y<Height;y++)
                        for(int x=0;x<Width;x++)
                            if((y<9 || y>=34 || x>=26) && surface.GetPixel(x,y).ToArgb()!=BackColor.ToArgb())
                                throw new Exception("Stale checkbox background at "+x+","+y);
                }
            }
        }
#endif
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over=false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            // The checkbox occupies the full row height, including wrapped lines.
            // Paint every invalidated pixel before drawing the first-line glyph.
            using(var background=new SolidBrush(BackColor))
                g.FillRectangle(background,e.ClipRectangle);
            int y=12+lineOffset;
            if(!e.ClipRectangle.IntersectsWith(new Rectangle(0,y-1,25,22)))return;
            var state=g.Save();
            try {
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                bool keyboard=Focused && ShowFocusCues;
                Color stroke=keyboard?Color.LightSkyBlue:over?Color.WhiteSmoke:Color.FromArgb(148,148,148);
                Round(g,new Rectangle(2,y,20,20),Checked?(keyboard?Color.WhiteSmoke:Color.FromArgb(137,193,247)):stroke,6);
                if(!Checked)Round(g,new Rectangle(4,y+2,16,16),BackColor,3);
                else using(var pen=new Pen(BackColor,2.2f)) {
                    pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                    pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
                    g.DrawLines(pen,new[]{new Point(6,y+10),new Point(10,y+14),new Point(18,y+5)});
                }
            } finally { g.Restore(state); }
        }
    }

    static string TaskCount(TaskList list) {
        return list.Tasks.Count(t=>t.Heading==0 && t.Done)+" / "+list.Tasks.Count(t=>t.Heading==0);
    }
    void InsertHeading(int index,int level) {
        string name=Ask(level==1?"New heading":"New subheading","",taskSection.FindForm());
        if(name.Length==0)return;
        draft.Focus();
        CurrentList.Tasks.Insert(index,new NoteTask{Text=name,Heading=level});
        ResetTasks(0,index);
        ChangeNotes();
    }
    void HeadingMenu() {
        ShowOptions(headingButton,AddHeadingOptions);
    }
    void AddHeadingOptions(ContextMenuStrip menu) {
        Item(menu,"Add heading...",()=>InsertHeading(CurrentList.Tasks.Count,1));
        Item(menu,"Add subheading...",()=>InsertHeading(CurrentList.Tasks.Count,2));
    }
    void RowMenu(ContextMenuStrip menu,NoteTask task,int index,Action remove) {
            menu.Items.Add(new ToolStripSeparator());
            Item(menu,"Move up      Alt+Up",()=>MoveTask(index,-1));
            Item(menu,"Move down    Alt+Down",()=>MoveTask(index,1));
            menu.Items[menu.Items.Count-2].Enabled=index>0;
            menu.Items[menu.Items.Count-1].Enabled=index+1<CurrentList.Tasks.Count;
            menu.Items.Add(new ToolStripSeparator());
            Item(menu,"Insert heading above...",()=>InsertHeading(index,1));
            Item(menu,"Insert subheading above...",()=>InsertHeading(index,2));
            menu.Items.Add(new ToolStripSeparator());
            Item(menu,task.Heading==0?"Remove task...":"Remove heading...",remove);
    }
    void TaskRow(NoteTask task, int index) {
        bool page=documentMode, heading=task.Heading!=0;
        int inset=RowInset(task);
        var row=new Sheet { Dock=DockStyle.Top, Height=taskStarts[index+1]-taskStarts[index], TabStop=false,
            Tag=task, BackColor=page?pagePaper:paper, Width=measuredWidth };
        row.Enter+=delegate { RevealTask(row); };
        var body=new Panel { Dock=DockStyle.Fill, Padding=new Padding(0,inset,0,5) };
        var field=NewTaskField(heading?"Edit heading":"Edit task",task.Text);
        field.BackColor=page?pagePaper:paper;
        body.Controls.Add(field);
        row.Controls.Add(body);
        CheckBox check=null;
        if (heading) field.Font=RowFont(task);
        else {
            check=new PageCheck { BackColor=row.BackColor };
            check.Dock=DockStyle.Left;
            check.Width=30;
            check.Checked=task.Done;
            check.AccessibleName="Complete "+task.Text;
            StyleTask(field,task.Done);
            check.CheckedChanged+=delegate {
                ForgetPaste(); task.Done=check.Checked; StyleTask(field,task.Done); CountTasks(); ChangeNotes();
            };
            row.Controls.Add(check);
        }
        field.TextChanged+=delegate {
            ForgetPaste();
            task.Text=field.Text;
            if(check!=null) check.AccessibleName="Complete "+task.Text;
            RemeasureRow(index);
            RevealCaret(field,index);
            ChangeNotes();
        };
        field.KeyUp+=delegate { RevealCaret(field,index); };
        Action remove=()=>{
            if (MessageBox.Show(row.FindForm(),heading?"Remove this heading and keep its tasks?":"Remove this task?",
                "Folio",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
            draft.Focus(); CurrentList.Tasks.Remove(task); ResetTasks(taskOffset); ChangeNotes();
        };
        field.GotFocus+=delegate {
            if(field.ContextMenuStrip.Tag!=null)return;
            field.ContextMenuStrip.Tag=task;
            RowMenu(field.ContextMenuStrip,task,index,remove);
        };
        WirePreview(field,body,task,index,check);
        taskRows.Controls.Add(row);
    }

    static readonly Color pagePaper=Color.FromArgb(25,25,25);
    bool documentMode;
    Panel taskHeader,entry;
    Button addTaskButton,headingButton,listMore;
    Label pageCount;
    Font pageFont,pageDoneFont,sectionFont,subsectionFont,smallHeading;
    void InitPageFonts() {
        pageFont=new Font("Segoe UI",19,GraphicsUnit.Pixel);
        pageDoneFont=new Font(pageFont,FontStyle.Strikeout);
        listHeading=new Font("Segoe UI",36,FontStyle.Bold,GraphicsUnit.Pixel);
        sectionFont=new Font("Segoe UI",26,FontStyle.Bold,GraphicsUnit.Pixel);
        subsectionFont=new Font("Segoe UI Semibold",21,GraphicsUnit.Pixel);
        smallHeading=new Font("Segoe UI Semibold",18,GraphicsUnit.Pixel);
    }
    void DisposePageFonts() {
        foreach(var font in new[]{pageFont,pageDoneFont,listHeading,sectionFont,subsectionFont,smallHeading}) font.Dispose();
    }
    void SizePageControls() {
        if (!documentMode) return;
        int width=taskPage.DisplayRectangle.Width;
        SizeFormatting(width);
        listPicker.Font=width<520 ? subsectionFont : listHeading;
        listPicker.Parent.Height=width<520 || taskPage.Height<500 ? 50 : 60;
        addTaskButton.Text=width<290 ? "+" : "+ Add";
        addTaskButton.Width=width<290 ? 32 : 64;
        headingButton.Visible=width>=235;
        headingButton.Text=width<385 ? "H+" : "+ Heading";
        headingButton.Width=width<385 ? 42 : 95;
        pageCount.Visible=width>=320 && (width>=440 || !undoPaste.Visible);
    }
    void SetDocumentMode(bool page) {
        if(documentMode==page) { SizePageControls(); LayoutTasks(); return; }
        int index=TaskIndex(taskOffset);
        documentMode=page;
        var surface=page?pagePaper:paper;
        var hover=page?Color.FromArgb(36,36,36):select;
        taskSection.SuspendLayout();
        try {
            taskHeader.Visible=openListButton.Visible=!page;
            formatBar.Visible=page;
            progressLine.Height=page?2:3;
            progressLine.BackColor=page?Color.FromArgb(45,45,45):Color.FromArgb(45,51,60);
            taskSection.BackColor=taskFooter.BackColor=listMore.BackColor=undoPaste.BackColor=surface;
            listPicker.BackColor=page?surface:Color.FromArgb(37,41,48);
            listPicker.FlatAppearance.MouseOverBackColor=listMore.FlatAppearance.MouseOverBackColor=hover;
            listPicker.ForeColor=page?Color.WhiteSmoke:accent;
            listMore.ForeColor=page?Color.Silver:accent;
            listMore.Text=page?"List menu":"Menu";
            listMore.Width=page?88:58;
            tip.SetToolTip(listMore,page?"List options":"Rename or delete list");
            listPicker.Font=bold;
            listPicker.Parent.Height=40;
            savedNote.ForeColor=page?Color.FromArgb(146,146,146):Color.Silver;
            pageCount.ForeColor=Color.Silver;
            pageCount.Visible=headingButton.Visible=page;
            addTaskButton.Text="+ Add";
            addTaskButton.Width=64;
            entry.Dock=page?DockStyle.Bottom:DockStyle.Top;
            taskSection.Controls.SetChildIndex(progressLine,page?2:taskSection.Controls.Count-1);
            draft.Font=page?smallHeading:taskFont;
            draft.BackColor=draft.Parent.BackColor=page?Color.FromArgb(34,34,34):paper;
            draft.Parent.Padding=page?new Padding(12,10,2,3):new Padding(9,8,3,2);
            entry.BackColor=page?Color.FromArgb(54,54,54):select;
            addTaskButton.BackColor=headingButton.BackColor=page?draft.BackColor:select;
            addTaskButton.ForeColor=headingButton.ForeColor=page?Color.Gainsboro:accent;
            SizePageControls();
            ResizeDraft();
            CountTasks();
        } finally {
            renderingTasks=true;
            try { taskSection.ResumeLayout(true); }
            finally { renderingTasks=false; }
        }
        MeasureList();
        taskOffset=taskStarts[index];
        DisplayTasks(true);
        LayoutTasks();
    }

    SplitContainer noteSections;
    Panel taskPage, taskFooter, progressLine;
    Button openListButton;
    Font listHeading;
    Folio taskView;
    bool restoreDock;

    bool EnsureNotebook() {
        if (notebook != null) return true;
        try {
            var data = Read<Notebook>("notebook");
            data.OpenLists();
            notebook = data;
        } catch (Exception ex) {
            MessageBox.Show(this,"Cannot open notes. "+ex.Message);
            return false;
        }
        BuildNotes();
        return true;
    }
    Book ListBook(TaskList list) {
        return state.Books.Find(b=>b.ListId==list.Id);
    }
    void UpdateListName(TaskList list) {
        var tab = ListBook(list);
        if (tab == null) return;
        tab.ListName = list.Name;
        if (state.Current == tab.Id) Text = list.Name + "  —  Folio";
        if (taskView != null) taskView.UpdateTitle();
        sideKey=null; Bars(); Persist();
    }
    void ChooseList(TaskList list) {
        if (taskView == null) SwitchList(list);
        else OpenTaskTab(list);
    }
    void OpenTaskTab(TaskList list) {
        // Commit newly assigned list IDs before the session refers to them.
        ChangeNotes();
        if (!FlushNotes()) return;
        var tab = ListBook(list);
        if (tab == null) {
            tab = new Book { ListId=list.Id, ListName=list.Name };
            state.Books.Add(tab);
        }
        if (!state.Tabs.Contains(tab.Id)) state.Tabs.Add(tab.Id);
        if (WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
        Activate();
        Switch(tab.Id);
        draft.Focus();
    }
    void RemoveListTab(TaskList list) {
        var tab = ListBook(list);
        if (tab == null) return;
        string id = tab.Id;
        if (state.Tabs.Contains(id)) CloseCore(new HashSet<string>{id});
        foreach (var group in state.Groups) group.Files.Remove(id);
        foreach (var history in new[]{tabUndo,tabRedo}) {
            foreach (var change in history) if(change.Closed!=null) change.Closed.Remove(id);
            history.RemoveAll(c=>c.Closed!=null && c.Closed.Count==0);
        }
        state.Books.Remove(tab);
        index.Clear();sideKey=null;Bars();Persist();
    }
    void ShowTaskPage(Folio view, Book tab) {
        if (!EnsureNotebook()) return;
        var list = notebook.Lists.Find(l=>l.Id==tab.ListId);
        if (list == null) {
            if(taskView==view) ReturnTasksToNotes();
            view.message="This to-do list is no longer available.";
            view.canvas.Invalidate();
            return;
        }
        tab.ListName=list.Name;
        if (taskPage==null) {
            taskPage = new Panel { Dock=DockStyle.Fill, BackColor=pagePaper };
            taskPage.Resize += delegate {
                int gutter=Math.Max(10,Math.Max(Math.Min(104,taskPage.Width/9),(taskPage.Width-940)/2));
                if (taskPage.Width<640) gutter=Math.Max(8,taskPage.Width/22);
                taskPage.Padding=new Padding(gutter,Math.Max(8,Math.Min(54,(taskPage.Height-380)/8)),gutter,8);
                SizePageControls();
            };
        }
        if (taskView==null) {
            restoreDock=noteDock.Visible;
            if (restoreDock) ShowDock(false);
        }
        taskView=view;
        if (CurrentList!=list) SwitchList(list);
        else list.Scroll=taskOffset;
        noteSections.Panel2Collapsed=true;
        view.canvas.Controls.Add(taskPage);
        taskPage.BringToFront();
        taskPage.Controls.AddRange(new Control[]{taskSection,taskFooter});
        taskPage.Visible=true;
        SetDocumentMode(true);
        view.UpdateTitle();
        tools.Visible=SplitOn;
        CountTasks();
    }
    void ReturnTasksToNotes() {
        if (taskView==null) return;
        taskView=null;
        taskPage.Visible=false;
        noteSections.Panel2.Controls.Add(taskSection);
        noteSections.Panel2Collapsed=false;
        notePanel.Controls.Add(taskFooter);
        taskFooter.SendToBack();
        SetDocumentMode(false);
        tools.Visible=true;
        if (restoreDock && noteWindow==null && !noteDock.Visible) ShowDock(true);
        LayoutTasks();
        restoreDock=false;
        Active.canvas.Focus();
    }
    void DrawTaskProgress(object sender, PaintEventArgs e) {
        int count=CurrentList.Tasks.Count(t=>t.Heading==0);
        if (count==0) return;
        int width=(int)(progressLine.Width * (double)CurrentList.Tasks.Count(t=>t.Heading==0 && t.Done) / count);
        using (var brush=new SolidBrush(accent)) e.Graphics.FillRectangle(brush,0,0,width,progressLine.Height);
    }
    void ResizeDraft() {
        if (!draft.IsHandleCreated || draft.Parent==null || draft.Parent.Parent==null) return;
        int lines = (int)SendMessage(draft.Handle,0xBA,IntPtr.Zero,IntPtr.Zero);
        int extra = Math.Min(3, Math.Max(0,lines-1))*draft.Font.Height;
        draft.Parent.Parent.Height=(documentMode ? 48 : 40)+Math.Min(extra,Math.Max(0,taskSection.Height-176));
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
        var timer=System.Diagnostics.Stopwatch.StartNew();
        if (!field.TestKey(Keys.Shift | Keys.Insert)) throw new Exception("Shift+Insert");
        Log("3000 rows import ms "+timer.ElapsedMilliseconds);
        taskRail.Go(int.MaxValue);
        if (taskRows.Controls.Count > 100 || list.Tasks.Count != 3000 || taskRows.Bottom != taskViewport.Height ||
            taskRows.Controls[0].Controls.OfType<Panel>().Single().Controls.OfType<TextBox>().Single().Text != "Task 3000") throw new Exception("Long list bottom");
        taskRail.Go(8000);
        if (taskRows.Top > 0 || taskRows.Bottom < taskViewport.Height) throw new Exception("Long list scroll");
        taskRail.Go(0);
        if (firstTask != 0 || taskRows.Top != 0) throw new Exception("Long list top");
        var retained=FieldAt(6);
        taskRail.Go(taskStarts[6]);
        if(FieldAt(6)!=retained)throw new Exception("Rebuilt visible editor");
        taskRail.Go(0);
        timer.Restart();
        for(int step=0;step<120;step++) {
            taskRail.Go(step*75);
            int visible=TaskIndex(taskOffset);
            if(FieldAt(visible).Text!="Task "+(visible+1))throw new Exception("Incorrect scroll binding");
        }
        Log("120 scroll steps ms "+timer.ElapsedMilliseconds);
        for(int step=119;step>=0;step--) {
            taskRail.Go(step*75);
            int visible=TaskIndex(taskOffset);
            if(FieldAt(visible).Text!="Task "+(visible+1))throw new Exception("Incorrect reverse binding");
        }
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
#if TEST
partial class Folio {
    TextBox FieldAt(int i) {
        return taskRows.Controls[taskRows.Controls.Count-1-i+firstTask].Controls.OfType<Panel>().Single().Controls.OfType<TextBox>().Single();
    }
    void CheckWrap(int i) {
        var field=FieldAt(i);
        int lines=(int)SendMessage(field.Handle,0xBA,IntPtr.Zero,IntPtr.Zero);
        int first=(int)SendMessage(field.Handle,0xCE,IntPtr.Zero,IntPtr.Zero);
        if(!field.Multiline || !field.WordWrap || first!=0 || lines*field.Font.Height>field.Height)
            throw new Exception("Clipped row "+i+" lines "+lines+" first "+first+" field "+field.Size+" font "+field.Font.Height+" width "+measuredWidth);
    }
    void TaskShot(Control c, string name) {
        using(var pic=new Bitmap(c.Width,c.Height)){
            c.DrawToBitmap(pic,c.ClientRectangle);
            pic.Save("work/"+name+".png");
        }
    }
    void CheckDocumentPage(string question) {
        var original=CurrentList;
        var sample=new TaskList{Name="To-do list"};
        notebook.Lists.Add(sample);
        ChooseList(sample);
        ImportTasks(draft,"# Today\n## Top priorities\nRun propulsion test\nVerify course calculations\nInspect fuel tanks\n## If time allows\nInspect radiation shields\nTest communication systems\nWrite status report");
        taskRail.Go(0);
        if(!documentMode || taskHeader.Visible || TaskCount(sample)!="0 / 6" || entry.Top<=taskViewport.Top)
            throw new Exception("Document controls or heading counts");
        for(int i=0;i<sample.Tasks.Count;i++) CheckWrap(i);
        TaskShot(this,"document480");
        var check=FieldAt(2).Parent.Parent.Controls.OfType<CheckBox>().Single();
        FieldAt(0).Focus();
        var options=FieldAt(0).ContextMenuStrip.Items;
        if(!options[0].Enabled || options.Cast<ToolStripItem>().Single(x=>x.Text.StartsWith("Move up")).Enabled ||
            !options.Cast<ToolStripItem>().Any(x=>x.Text.StartsWith("Remove heading")))throw new Exception("Row menu");
        draft.Focus();
        check.Checked=true;
        FieldAt(1).Text=question+" "+question;
        CheckWrap(1);
        if(!FieldAt(2).Font.Strikeout || TaskCount(sample)!="1 / 6")throw new Exception("Page check");
        FlushNotes();
        var copy=Read<Notebook>("notebook").Current;
        if(copy.Tasks[0].Heading!=1||copy.Tasks[1].Heading!=2||!copy.Tasks[2].Done)
            throw new Exception("Heading save");
        draft.Text="## Practice";AddTask();
        if(sample.Tasks.Last().Heading!=2)throw new Exception("Typed heading");
        ImportTasks(draft,"# Review\n- [x] Completed task\n- [ ] Next task");
        if(TaskCount(sample)!="2 / 8") throw new Exception("Mixed paste");
        undoPaste.PerformClick();
        if(TaskCount(sample)!="1 / 6" || sample.Tasks.Last().Text!="Practice")throw new Exception("Undo headings");
        ChooseList(original);
        notebook.Lists.Remove(sample);
        RemoveListTab(sample);
        FlushNotes();
        Log("Document layout, editable headings, count, check and saved hierarchy OK");
        CheckFormatting();
    }

    void CheckTaskRestart() {
        Switch(state.Current);
        if (book==null || !book.IsList || taskView!=this || CurrentList.Name!="Revision / practice" ||
            !FieldAt(0).Text.StartsWith("Explain the significance") || !taskSection.Visible)
            throw new Exception("List tab did not restore");
        CheckWrap(0);
        TaskShot(this,"restored480");
        CloseTabs(new[]{book.Id});
        ToggleNotes();
        if (!CurrentList.Tasks.Single().Text.StartsWith("Explain")) throw new Exception("Missing after restart");
        Log("Restored selected list tab after restarting and verified closed list in Notes");
    }
    async System.Threading.Tasks.Task CheckTaskTabs() {
        Import(new[]{System.IO.Path.GetFullPath("work/Signals in time.pdf")},null);await Ready();
        string pdf=book.Id;
        ToggleNotes();
        var first=CurrentList;
        first.Name="Digital communication";
        editor.Text="Module 4\r\n\r\nWork through the derivations first.";
        string question="Explain the significance of a matched filter and show that the maximum output signal-to-noise ratio depends only on signal energy and noise power spectral density.";
        ImportTasks(draft,"1. "+question+"\n2. Draw the block diagram of a coherent BPSK receiver and explain how it works.\n- [x] List the properties of a maximum-length sequence.\n4. Compare fast and slow frequency hopping with an example.");
        await System.Threading.Tasks.Task.Delay(100);
        taskRail.Go(0);
        CheckWrap(0);
        int narrow=FieldAt(0).Height;
        if(narrow<80)throw new Exception("No wrap");
        TaskShot(notePanel,"wrapped");
        var wrappedCheck=FieldAt(0).Parent.Parent.Controls.OfType<PageCheck>().Single();
        wrappedCheck.VerifyPaint();
        wrappedCheck.Checked=true;
        wrappedCheck.VerifyPaint();
        wrappedCheck.Checked=false;
        noteDock.Width=274;CheckWrap(0);
        MoveNotes();CheckWrap(0);
        MoveNotes();
        openListButton.PerformClick();
        await System.Threading.Tasks.Task.Delay(120);
        if (!book.IsList || taskView!=this || !taskSection.Visible || tools.Visible || state.Tabs.Count!=2)throw new Exception("Task tab");
        CheckWrap(0);
        if(FieldAt(0).Height>=narrow)throw new Exception("No reflow");
        TaskShot(this,"tab480");
        foreach(var row in taskRows.Controls.OfType<Panel>())
            row.Controls.OfType<PageCheck>().Single().VerifyPaint();
        Log("Checkbox background, partial repaint and wrapped rows OK");
        string id=book.Id;
        var saved=Read<Session>("session");
        if(saved.Current!=id||saved.Books.Single(b=>b.Id==id).ListId!=Read<Notebook>("notebook").Current.Id)throw new Exception("Restore ID");
        CheckDocumentPage(question);
        FieldAt(0).Text=question+" "+question+" "+new string('A',120);
        CheckWrap(0);
        FieldAt(0).Text=question;
        CheckWrap(0);
        draft.Text=question+question;
        if (draft.Parent.Parent.Height<=40) throw new Exception("Draft not wrapping");
        var second=new TaskList{Name="Revision / practice"};
        notebook.Lists.Add(second);
        ChooseList(second);
        if(CurrentList!=second||state.Tabs.Count!=3||book.Title!=second.Name)throw new Exception("Second tab");
        draft.Text="Solve problem 3";AddTask();
        var other=book.Id;
        Switch(id);CheckWrap(0);
        if(CurrentList!=first||FieldAt(0).Text!=question||draft.Text!=question+question)throw new Exception("Lost list");
        draft.Clear();
        TestNameList(false,"Revision questions");
        if(book.Title!=first.Name||captions[id]!=first.Name)throw new Exception("Tab rename");
        Switch(pdf);await Ready();
        if(!tools.Visible||!noteDock.Visible||!taskSection.Visible||CurrentList!=first)throw new Exception("Return to sidebar");
        CheckWrap(0);
        FieldAt(0).Text="Edited in notes";
        openListButton.PerformClick();
        if(state.Tabs.Count!=3||FieldAt(0).Text!="Edited in notes")throw new Exception("Duplicate tab");
        CloseTabs(new[]{id});
        if(!notebook.Lists.Contains(first))throw new Exception("Deleted on close");
        ReopenClosed();
        if(book.Id!=id||FieldAt(0).Text!="Edited in notes")throw new Exception("Reopen");
        Switch(pdf);await Ready();
        StartSplit(id);
        if(taskView!=partner||!SplitOn||!taskSection.Visible)throw new Exception("Split list");
        CheckWrap(0);
        TaskShot(taskPage,"split480");
        var distance=panes.SplitterDistance;
        panes.SplitterDistance=panes.Width-panes.SplitterWidth-panes.Panel2MinSize;
        CheckWrap(0);
        if(draft.Width<50 || !RouteWheel(taskPage,-120) || taskOffset==0) throw new Exception("Narrow pane or page scroll");
        panes.SplitterDistance=distance;
        taskRail.Go(0);
        ActivatePane(partner);EndSplit(id);CheckWrap(0);
        AnswerClearTasks(DialogResult.Yes,DeleteList);
        if(state.Tabs.Contains(id)||FindBook(id)!=null||notebook.Lists.Contains(first))throw new Exception("Delete cleanup");
        Switch(other);
        if(CurrentList!=second||FieldAt(0).Text!="Solve problem 3")throw new Exception("Deleted wrong list");
        FieldAt(0).Text=question;
        FlushNotes();Persist();
        Log("Wrapped questions, width changes, editing, list tabs, rename, reopen, restore IDs, split and delete OK");
    }
}
#endif
