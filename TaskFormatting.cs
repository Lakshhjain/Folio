using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// A small local typesetter. Input is text only, never a TeX program or HTML.
// All drawing and line breaking use the same pixel fonts and measurements.
sealed class TaskTypesetter : IDisposable {
    readonly Bitmap sample=new Bitmap(1,1);
    readonly Graphics measure;
    readonly Dictionary<string,Font> fonts=new Dictionary<string,Font>();
    readonly StringFormat format=StringFormat.GenericTypographic;
    public TaskTypesetter() {
        measure=Graphics.FromImage(sample);
        format.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces|StringFormatFlags.NoWrap;
    }
    public void Dispose() {
        foreach(var f in fonts.Values) f.Dispose();
        format.Dispose();measure.Dispose();sample.Dispose();
    }
    Font Face(string family,float px,FontStyle style) {
        int size=Math.Max(10,(int)Math.Round(px));
        string key=family+":"+size+":"+style;
        Font f;
        if(!fonts.TryGetValue(key,out f))fonts[key]=f=new Font(family,size,style,GraphicsUnit.Pixel);
        return f;
    }

    // Coordinates relative to the baseline. A group can contain nested fractions and scripts.
    sealed class Box {
        public float Width,Up,Down;
        public Action<Graphics,Brush,float,float> Draw;
        public Box(float width,float up,float down,Action<Graphics,Brush,float,float> paint) {
            Width=width;Up=up;Down=down;Draw=paint;
        }
    }
    Box Word(string text,Font font) {
        float w=measure.MeasureString(text,font,PointF.Empty,format).Width;
        var family=font.FontFamily;
        float up=font.Size*family.GetCellAscent(font.Style)/family.GetEmHeight(font.Style);
        float down=font.Size*family.GetCellDescent(font.Style)/family.GetEmHeight(font.Style);
        return new Box(w,up,down,(g,b,x,y)=>g.DrawString(text,font,b,x,y-up,format));
    }
    static Box Row(List<Box> parts) {
        float w=0,a=0,d=0;
        foreach(var p in parts){w+=p.Width;a=Math.Max(a,p.Up);d=Math.Max(d,p.Down);}
        return new Box(w,a,d,(g,b,x,y)=>{foreach(var p in parts){p.Draw(g,b,x,y);x+=p.Width;}});
    }
    static Box Fit(Box part,float width) {
        if(part.Width<=width)return part;
        float scale=width/part.Width;
        return new Box(width,part.Up*scale,part.Down*scale,(g,b,x,y)=>{
            var state=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
            part.Draw(g,b,0,0);g.Restore(state);
        });
    }

    sealed class Equation {
        readonly TaskTypesetter owner;
        readonly string input;
        int i,depth;
        static readonly Dictionary<string,string> symbols=new Dictionary<string,string>();
        static Equation() {
            string[] names=("alpha beta gamma delta epsilon varepsilon zeta eta theta vartheta iota kappa lambda mu nu xi omicron pi rho varrho sigma tau upsilon phi varphi chi psi omega "+
                "Gamma Delta Theta Lambda Xi Pi Sigma Upsilon Phi Psi Omega "+
                "pm mp times div cdot ast star circ bullet le leq ge geq ne neq approx equiv propto sim simeq infty "+
                "sum prod int iint oint partial nabla forall exists in notin subset subseteq supset supseteq emptyset cup cap "+
                "to rightarrow leftarrow leftrightarrow Rightarrow Leftarrow Leftrightarrow implies iff mapsto otimes oplus perp parallel angle degree ldots cdots dots ell "+
                "langle rangle vert Vert mid lvert rvert lVert rVert prime hbar Re Im").Split(' ');
            string glyphs="αβγδεϵζηθϑικλμνξοπρϱστυϕφχψωΓΔΘΛΞΠΣΥΦΨΩ"+
                "±∓×÷⋅∗⋆∘∙≤≤≥≥≠≠≈≡∝∼≃∞"+
                "∑∏∫∬∮∂∇∀∃∈∉⊂⊆⊃⊇∅∪∩"+
                "→→←↔⇒⇐⇔⇒⇔↦⊗⊕⊥∥∠°…⋯…ℓ"+
                "⟨⟩|‖∣||‖‖′ℏℜℑ";
            for(int j=0;j<names.Length;j++)symbols.Add(names[j],glyphs[j].ToString());
        }
        public Equation(TaskTypesetter t,string source) {owner=t;input=source;}
        Box Glyph(string text,float em,FontStyle style=FontStyle.Regular) {
            return owner.Word(text,owner.Face("Cambria Math",em,style));
        }
        void Skip() {while(i<input.Length && char.IsWhiteSpace(input[i]))i++;}
        Box Argument(float em) {
            Skip();
            if(i>=input.Length || ++depth>20)throw new FormatException();
            var arg=Atom(em);
            depth--;
            return arg;
        }
        static Box Fraction(Box n,Box d,float em) {
            float w=Math.Max(n.Width,d.Width)+6,axis=em*.27f;
            float ny=-axis-2-n.Down,dy=-axis+3+d.Up;
            return new Box(w,n.Up-ny,d.Down+dy,(g,b,x,y)=>{
                n.Draw(g,b,x+(w-n.Width)/2,y+ny);
                g.FillRectangle(b,x+1,y-axis,w-2,1.3f);
                d.Draw(g,b,x+(w-d.Width)/2,y+dy);
            });
        }
        static Box Script(Box term,Box sup,Box sub,float em) {
            float high=-Math.Max(em*.48f,term.Up*.68f),low=Math.Max(em*.26f,term.Down*.8f);
            if(sup!=null && sub!=null)low=Math.Max(low,high+sup.Down+sub.Up+1);
            float w=Math.Max(sup==null?0:sup.Width,sub==null?0:sub.Width);
            float a=sup==null?term.Up:Math.Max(term.Up,sup.Up-high);
            float d=sub==null?term.Down:Math.Max(term.Down,sub.Down+low);
            return new Box(term.Width+w+1,a,d,(g,b,x,y)=>{
                term.Draw(g,b,x,y);
                if(sup!=null)sup.Draw(g,b,x+term.Width,y+high);
                if(sub!=null)sub.Draw(g,b,x+term.Width,y+low);
            });
        }
        Box Atom(float em) {
            char ch=input[i++];
            if(ch=='{')return Read(em,true);
            if(ch=='}')throw new FormatException();
            if(ch!='\\') {
                if(ch=='-')ch='−';
                return Glyph("=+−<>".IndexOf(ch)>=0 ? "\u2009"+ch+"\u2009" : ch.ToString(),em);
            }
            if(i>=input.Length)throw new FormatException();
            int start=i;
            while(i<input.Length && char.IsLetter(input[i]))i++;
            if(start==i) {
                char literal=input[i++];
                return Glyph(",;: ".IndexOf(literal)>=0?"\u2009":literal=='!'?"":literal.ToString(),em);
            }
            string cmd=input.Substring(start,i-start),symbol;
            if(symbols.TryGetValue(cmd,out symbol))return Glyph(symbol,em);
            switch(cmd) {
                case "left":case "right":case "displaystyle":case "limits":return Glyph("",em);
                case "quad":case "qquad":return Glyph(cmd=="quad"?"\u2003":"\u2003\u2003",em);
                case "frac":case "dfrac":case "tfrac":
                    return Fraction(Argument(em*.88f),Argument(em*.88f),em);
                case "boxed":
                    var inner=Argument(em);
                    return new Box(inner.Width+12,inner.Up+5,inner.Down+5,(g,b,x,y)=>{
                        using(var pen=new Pen(b))g.DrawRectangle(pen,x+1,y-inner.Up-4,inner.Width+10,inner.Up+inner.Down+8);
                        inner.Draw(g,b,x+6,y);
                    });
                case "sqrt":case "bar":case "overline":case "hat":case "vec":case "dot":
                    var v=Argument(em);
                    float lead=cmd=="sqrt"?em*.72f:1;
                    float top=v.Up+3;
                    return new Box(lead+v.Width+2,top+3,v.Down+1,(g,b,x,y)=>{
                        v.Draw(g,b,x+lead,y);
                        using(var pen=new Pen(b,1.4f)) {
                            float middle=x+lead+v.Width/2;
                            if(cmd=="dot")g.FillEllipse(b,middle-1,y-top,3,3);
                            else if(cmd=="hat")g.DrawLines(pen,new[]{new PointF(middle-4,y-top+2),new PointF(middle,y-top-1),new PointF(middle+4,y-top+2)});
                            else {
                                if(cmd=="sqrt")g.DrawLines(pen,new[]{new PointF(x+1,y-em*.28f),new PointF(x+lead*.25f,y-em*.33f),new PointF(x+lead*.55f,y+v.Down),new PointF(x+lead,y-top)});
                                if(cmd=="vec")pen.EndCap=LineCap.ArrowAnchor;
                                g.DrawLine(pen,x+lead,y-top,x+lead+v.Width,y-top);
                            }
                        }
                    });
                case "text":case "mathrm":case "operatorname":case "mathbf":case "mathit":case "mathcal":case "mathbb":
                    Skip();
                    if(i==input.Length || input[i]!='{')return Argument(em);
                    int end=input.IndexOf('}',i);
                    if(end<0)throw new FormatException();
                    string word=input.Substring(i+1,end-i-1);i=end+1;
                    if(cmd=="mathbb" && word=="R")word="ℝ";
                    if(cmd=="mathbb" && word=="E")word="𝔼";
                    return Glyph(word,em,cmd=="mathbf"?FontStyle.Bold:cmd=="mathit"?FontStyle.Italic:FontStyle.Regular);
                case "sin":case "cos":case "tan":case "log":case "ln":case "lim":case "exp":
                case "max":case "min":case "sinh":case "cosh":case "arctan":case "det":
                    return Glyph(cmd+"\u2009",em);
                default:throw new FormatException();
            }
        }
        public Box Read(float em,bool group=false) {
            var parts=new List<Box>();
            while(i<input.Length) {
                Skip();if(i==input.Length)break;
                if(input[i]=='}') {
                    if(!group)throw new FormatException();
                    i++;return Row(parts);
                }
                Box term=Argument(em),sup=null,sub=null;
                Skip();
                while(i<input.Length && (input[i]=='^'||input[i]=='_')) {
                    char type=input[i++];
                    if(type=='^' && sup==null)sup=Argument(em*.70f);
                    else if(type=='_' && sub==null)sub=Argument(em*.70f);
                    else throw new FormatException();
                    Skip();
                }
                parts.Add(sup==null && sub==null?term:Script(term,sup,sub,em));
            }
            if(group)throw new FormatException();
            return Row(parts);
        }
    }

    static readonly Regex math=new Regex(@"(?<!\\)(?:\$\$(?<expr>[\s\S]+?)\$\$|\\\[(?<expr>[\s\S]+?)\\\]|\\\((?<expr>.+?)\\\)|\$(?![\s$])(?<expr>[^\r\n$]+?)(?<!\s)\$)",
        RegexOptions.None,TimeSpan.FromMilliseconds(100));
    public static string ProtectMath(string raw,bool joinLines) {
        if(raw.IndexOf('$')<0 && raw.IndexOf('\\')<0)return raw;
        try {
            return math.Replace(raw,m=>joinLines?Regex.Replace(m.Value,@"\s*[\r\n]+\s*"," "):new string('a',m.Length));
        } catch(RegexMatchTimeoutException) { return raw; }
    }
    static readonly Regex words=new Regex(@"\r\n|\r|\n|[^\S\r\n]+|\S+");
    static readonly string[] tags={"***","**","__","==","~~","\x60","*","_"};
    static readonly char[] markers={'*','_','=','~','\x60','$','\\'};
    public sealed class Page {
        public int Height,FirstHeight;
        public readonly List<Action<Graphics,bool>> Lines=new List<Action<Graphics,bool>>();
        public void Paint(Graphics g,bool done) {
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var line in Lines)line(g,done);
        }
    }
    // Measuring, painting, and toggling a row share the same immutable line layout.
    readonly Dictionary<Tuple<string,Font,int>,Page> recent=new Dictionary<Tuple<string,Font,int>,Page>();
    readonly Queue<Tuple<string,Font,int>> order=new Queue<Tuple<string,Font,int>>();
    public Page Layout(string source,Font font,int width) {
        if(string.IsNullOrEmpty(source)||source.Length>24000||source.IndexOfAny(markers)<0)return null;
        var key=Tuple.Create(source,font,width);
        Page result;
        if(recent.TryGetValue(key,out result))return result;
        try {
            result=new Paragraph(this,font,Math.Max(12,width-10)).Build(source);
            if(source.Length<=2048) {
                if(order.Count>=96)recent.Remove(order.Dequeue());
                recent[key]=result;order.Enqueue(key);
            }
            return result;
        }
        catch(RegexMatchTimeoutException){return null;}
    }

    sealed class Paragraph {
        readonly TaskTypesetter t;
        readonly Font font;
        readonly float width;
        readonly Page page=new Page();
        readonly List<Action<Graphics,bool,float>> line=new List<Action<Graphics,bool,float>>();
        float x,y,up,down;
        bool styled;
        public Paragraph(TaskTypesetter ts,Font f,int available){t=ts;font=f;width=available;}
        void Flush() {
            if(line.Count==0)return;
            float height=Math.Max(font.Height,up+down+3);
            float baseline=y+(height-up-down)/2+up;
            if(page.Lines.Count==0)page.FirstHeight=(int)Math.Ceiling(height);
            var draw=line.ToArray();
            page.Lines.Add((g,done)=>{foreach(var place in draw)place(g,done,baseline);});
            line.Clear();x=up=down=0;y+=height;
        }
        void Place(Box box,bool highlight,bool code,bool strike,bool space=false) {
            if(x+box.Width>width+.1f)Flush();
            if(space && x==0)return;
            float left=x+5;
            line.Add((g,done,baseY)=>{
                var rect=new RectangleF(left-0.5f,baseY-box.Up,box.Width+1,box.Up+box.Down+1);
                if(highlight||code)using(var fill=new SolidBrush(done?Color.FromArgb(53,52,49):
                    highlight?Color.FromArgb(101,77,24):Color.FromArgb(44,52,64)))g.FillRectangle(fill,rect);
                using(var ink=new SolidBrush(done?Color.FromArgb(154,156,160):highlight?Color.FromArgb(255,232,158):
                    code?Color.FromArgb(172,216,251):Color.FromArgb(238,239,242))) {
                    box.Draw(g,ink,left,baseY);
                    if(done||strike)g.FillRectangle(ink,left,baseY-font.Size*.28f,box.Width+1,1.3f);
                }
            });
            up=Math.Max(up,box.Up);down=Math.Max(down,box.Down);x+=box.Width;
        }
        void Text(string s,FontStyle style,bool highlight,bool code=false) {
            Font face=t.Face(code?"Consolas":font.Name,code?font.Size*.93f:font.Size,style&~FontStyle.Strikeout);
            foreach(Match m in words.Matches(s)) {
                string value=m.Value;
                bool space=char.IsWhiteSpace(value[0]),strike=(style&FontStyle.Strikeout)!=0;
                if(value[0]=='\r'||value[0]=='\n'){Flush();continue;}
                var box=t.Word(value,face);
                if(box.Width<=width)Place(box,highlight,code,strike,space);
                else if(!space) {
                    var chars=StringInfo.GetTextElementEnumerator(value);
                    while(chars.MoveNext())Place(t.Word(chars.GetTextElement(),face),highlight,code,strike);
                }
            }
        }
        void Parse(string s,FontStyle style,bool highlight,int level) {
            if(level>6){Text(s,style,highlight);return;}
            int start=0;
            var eq=math.Match(s);
            for(int i=0;i<s.Length;) {
                while(eq.Success && eq.Index<i)eq=eq.NextMatch();
                if(eq.Success && eq.Index==i) {
                    Text(s.Substring(start,i-start),style,highlight);
                    string formula=eq.Groups["expr"].Value;
                    try {
                        if(formula.Length>1500)throw new FormatException();
                        Box box=new Equation(t,formula).Read(font.Size*1.10f);
                        if(box.Width<=0 || box.Width>width*2)throw new FormatException();
                        Place(Fit(box,width),highlight,false,(style&FontStyle.Strikeout)!=0);styled=true;
                    } catch(FormatException) {Text(eq.Value,style,highlight);}
                    start=i+=eq.Length;
                    continue;
                }
                if("*_=~\x60".IndexOf(s[i])<0 || (i>0 && s[i-1]=='\\')){i++;continue;}
                bool found=false;
                foreach(string tag in tags) {
                    int a=i+tag.Length;
                    if(a>=s.Length || string.CompareOrdinal(s,i,tag,0,tag.Length)!=0 || char.IsWhiteSpace(s[a]))continue;
                    if(tag[0]=='_' && i>0 && char.IsLetterOrDigit(s[i-1]))continue;
                    int end=s.IndexOf(tag,a,StringComparison.Ordinal);
                    if(end<=a || char.IsWhiteSpace(s[end-1]))continue;
                    Text(s.Substring(start,i-start),style,highlight);
                    string content=s.Substring(a,end-a);
                    FontStyle next=style;
                    if(tag=="**"||tag=="__"||tag=="***")next|=FontStyle.Bold;
                    if(tag=="*"||tag=="_"||tag=="***")next|=FontStyle.Italic;
                    if(tag=="~~")next|=FontStyle.Strikeout;
                    if(tag=="\x60")Text(content,style,highlight,true);
                    else Parse(content,next,highlight||tag=="==",level+1);
                    start=i=end+tag.Length;found=styled=true;break;
                }
                if(!found)i++;
            }
            Text(s.Substring(start),style,highlight);
        }
        public Page Build(string s) {
            Parse(s,font.Style,false,0);
            if(!styled)return null;
            Flush();page.Height=(int)Math.Ceiling(y);return page;
        }
    }
}

// Keep native edit/IME and clipboard behavior while a row has focus.
// The preview is only allocated for a row containing supported markup.
sealed class TaskPreview : Control {
    public TaskTypesetter.Page Content;
    public bool Done;
    public TaskPreview() {
        DoubleBuffered=true;TabStop=true;SetStyle(ControlStyles.Selectable,true);
        Dock=DockStyle.Fill;Cursor=Cursors.IBeam;
    }
    protected override void OnPaint(PaintEventArgs e) {
        if(Content!=null)Content.Paint(e.Graphics,Done);
    }
}

sealed partial class TaskField {
    public Action<Keys> Command;
    public static readonly Keys[] Hotkeys={Keys.Control|Keys.B,Keys.Control|Keys.I,Keys.Control|Keys.Shift|Keys.H,
        Keys.Control|Keys.Shift|Keys.E,Keys.Control|Keys.Oemtilde,Keys.Control|Keys.Shift|Keys.X};
    public static readonly string[] Labels={"Bold","Italic","Highlight","Equation","Code","Strikethrough"};
    public static readonly string[] Hints={"Ctrl+B","Ctrl+I","Ctrl+Shift+H","Ctrl+Shift+E","Ctrl+\x60","Ctrl+Shift+X"};
    static readonly string[] Delimiters={"**","*","==","$","\x60","~~"};
    public void FormatSelection(int kind) {
        string tag=Delimiters[kind];
        int at=SelectionStart,n=SelectionLength,k=tag.Length;
        string part=SelectedText;
        if(n>0 && part.Trim().Length>0) {
            at+=part.Length-part.TrimStart().Length;
            part=part.Trim();n=part.Length;Select(at,n);
        }
        if(n>=2*k && part.StartsWith(tag,StringComparison.Ordinal) && part.EndsWith(tag,StringComparison.Ordinal)) {
            SelectedText=part.Substring(k,n-2*k);
            Select(at,n-2*k);
        } else if(at>=k && at+n+k<=TextLength && Text.Substring(at-k,k)==tag && Text.Substring(at+n,k)==tag) {
            Select(at-k,n+2*k);SelectedText=part;Select(at-k,n);
        } else {
            SelectedText=tag+part+tag;
            Select(at+k,n);
        }
    }
}

partial class Folio {
    TaskTypesetter typesetter;
    Panel formatBar;
    TaskField selectedField;
    readonly Button[] formats=new Button[4];
    Button nextOpen;
    int nextIndex=-1;

    // Buttons don't steal focus or lose the selection before formatting it.
    sealed class FormatButton:Button {
        public FormatButton(){SetStyle(ControlStyles.Selectable,false);TabStop=false;}
#if TEST
        public void TestClick(){OnClick(EventArgs.Empty);}
#endif
    }
    void BuildFormatting() {
        typesetter=new TaskTypesetter();
        formatBar=new Panel { Dock=DockStyle.Top,Height=42,Padding=new Padding(0,1,0,7),Visible=false,BackColor=pagePaper };
        for(int i=0;i<formats.Length;i++) {
            int mode=i;
            var b=new FormatButton { Dock=DockStyle.Left,FlatStyle=FlatStyle.Flat,BackColor=pagePaper,
                ForeColor=i==2?Color.FromArgb(246,204,116):i==3?accent:Color.Gainsboro,Cursor=Cursors.Hand,
                AccessibleName=TaskField.Labels[i],Font=bold };
            if(i==0 || i==1) {
                var face=new Font("Segoe UI",17,i==0?FontStyle.Bold:FontStyle.Italic,GraphicsUnit.Pixel);
                b.Font=face;b.Disposed+=delegate{face.Dispose();};
            }
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=Color.FromArgb(47,47,47);
            b.Click+=delegate {
                var field=selectedField!=null && !selectedField.IsDisposed && selectedField.Focused?selectedField:(TaskField)draft;
                field.Focus();ApplyFormat(field,mode);
            };
            tip.SetToolTip(b,TaskField.Labels[i]+"  "+TaskField.Hints[i]);
            formats[i]=b;
            formatBar.Controls.Add(b);
            b.BringToFront();
        }
        nextOpen=NoteButton("Next open  \u2193",112,NextUnfinished);
        nextOpen.BackColor=pagePaper;
        nextOpen.FlatAppearance.MouseOverBackColor=Color.FromArgb(47,47,47);
        tip.SetToolTip(nextOpen,"Jump to the next unfinished task");
        formatBar.Controls.Add(nextOpen);
        notePanel.Disposed+=delegate{typesetter.Dispose();};
    }
    void SizeFormatting(int width) {
        bool compact=width<440;
        string[] labels=compact?new[]{"B","I","H","\u2211"}:new[]{"B","I","Highlight","\u2211  Equation"};
        int[] sizes=compact?new[]{30,30,32,32}:new[]{36,36,92,112};
        for(int i=0;i<formats.Length;i++){formats[i].Width=sizes[i];formats[i].Text=labels[i];}
        nextOpen.Visible=width>250;
        formatBar.Visible=width>=125 && taskPage.Height>=385;
    }
    void NextUnfinished() {
        var list=CurrentList.Tasks;
        if(list.Count==0)return;
        int start=nextIndex>=0 && nextIndex<list.Count && taskStarts[nextIndex]>=taskOffset &&
            taskStarts[nextIndex]<taskOffset+taskViewport.Height?nextIndex+1:TaskIndex(taskOffset);
        for(int n=0;n<list.Count;n++) {
            int i=(start+n)%list.Count;
            if(list[i].Heading!=0 || list[i].Done)continue;
            nextIndex=i;
            draft.Focus();
            taskRail.Go(taskStarts[i]);
            var row=taskRows.Controls[taskRows.Controls.Count-1-i+firstTask];
            foreach(Control c in row.Controls)if(c is CheckBox){c.Focus();break;}
            return;
        }
    }
    void ApplyFormat(TaskField field,int kind) {
        bool preview=field!=draft && field.SelectionLength>0;
        field.FormatSelection(kind);
        if(preview)draft.Focus();
    }
    void WireFormatting(TaskField field) {
        field.GotFocus+=delegate {selectedField=field;};
        field.Command=key=>ApplyFormat(field,Array.IndexOf(TaskField.Hotkeys,key));
        field.Disposed+=delegate{if(selectedField==field)selectedField=null;};
        field.GotFocus+=delegate{if(field.ContextMenuStrip==null)BuildTaskMenu(field);};
    }
    void BuildTaskMenu(TaskField field) {
        field.ContextMenuStrip=new ContextMenuStrip {BackColor=bar,ForeColor=ForeColor,ShowImageMargin=false,Renderer=new DarkMenu()};
        var menu=field.ContextMenuStrip;
        for(int i=0;i<TaskField.Labels.Length;i++) {
            int mode=i;
            Item(menu,TaskField.Labels[i]+"     "+TaskField.Hints[i],()=>ApplyFormat(field,mode));
        }
        menu.Items.Add(new ToolStripSeparator());
        Item(menu,"Undo",()=>field.Undo());
        Item(menu,"Cut",()=>field.Cut());
        Item(menu,"Copy",()=>field.Copy());
        Item(menu,"Paste",()=>field.Paste());
        Item(menu,"Select all",()=>field.SelectAll());
        field.Disposed+=delegate{menu.Dispose();};
    }
    void MoveTask(int index,int step) {
        int dest=index+step;
        var tasks=CurrentList.Tasks;
        if(dest<0 || dest>=tasks.Count)return;
        draft.Focus();
        var task=tasks[index];tasks.RemoveAt(index);tasks.Insert(dest,task);
        ResetTasks(taskOffset);ChangeNotes();
        if(taskStarts[dest]<taskOffset)taskRail.Go(taskStarts[dest]);
        else if(taskStarts[dest+1]+6>taskOffset+taskViewport.Height)
            taskRail.Go(Math.Min(taskStarts[dest],taskStarts[dest+1]+6-taskViewport.Height));
        var row=taskRows.Controls[taskRows.Controls.Count-1-dest+firstTask];
        foreach(Control child in row.Controls)if(child is Panel)
            foreach(Control c in child.Controls)if(c is TaskField){c.Visible=true;c.Focus();return;}
    }

    void WirePreview(TaskField field,Panel body,NoteTask task,int index,CheckBox check) {
        TaskPreview preview=null;
        Action edit=delegate {field.Visible=true;field.Focus();};
        Action refresh=delegate {
            if(field.IsDisposed || body.IsDisposed)return;
            var layout=field.Focused?null:typesetter.Layout(task.Text,RowFont(task),body.DisplayRectangle.Width);
            var pageCheck=check as PageCheck;
            if(pageCheck!=null)pageCheck.AlignLine(layout==null?0:layout.FirstHeight);
            if(layout==null) { if(preview!=null)preview.Visible=false;field.Visible=true;return; }
            if(preview==null) {
                preview=new TaskPreview {BackColor=field.BackColor,AccessibleName=field.AccessibleName};
                preview.GotFocus+=delegate{edit();};
                preview.MouseDown+=(s,e)=>{
                    edit();
                    int pos=field.GetCharIndexFromPosition(e.Location);
                    field.Select(pos,0);
                    if(e.Button==MouseButtons.Right)field.ContextMenuStrip.Show(field,e.Location);
                };
                body.Controls.Add(preview);
                preview.BringToFront();
            }
            preview.Content=layout;preview.Done=task.Done;
            field.Visible=false;preview.Visible=true;preview.Invalidate();
        };
        field.GotFocus+=delegate{if(preview!=null)refresh();};
        field.LostFocus+=delegate{if(!renderingTasks)refresh();};
        body.Resize+=delegate{if(!field.Focused)refresh();};
        field.TextChanged+=delegate{if(!field.Focused)refresh();};
        if(check!=null)check.CheckedChanged+=delegate{refresh();};
        field.KeyDown+=(s,e)=>{
            if(e.KeyData==(Keys.Control|Keys.Enter) && check!=null) {
                e.SuppressKeyPress=true;check.Checked=!check.Checked;draft.Focus();
            } else if(e.KeyData==Keys.Enter || e.KeyData==Keys.Escape) {
                e.SuppressKeyPress=true;draft.Focus();
            } else if(e.KeyData==(Keys.Alt|Keys.Up)||e.KeyData==(Keys.Alt|Keys.Down)) {
                e.SuppressKeyPress=true;
                int delta=e.KeyCode==Keys.Up?-1:1;
                BeginInvoke(new Action(()=>{if(!field.IsDisposed)MoveTask(index,delta);}));
            }
        };
        refresh();
    }
}


#if TEST
partial class Folio {
    void CheckFormatting() {
        var original=CurrentList;
        var list=new TaskList{Name="Exam revision"};
        notebook.Lists.Add(list);ChooseList(list);
        var text=@"# Module 4
- [x] Review **matched filters** and *white noise*.
- Derive ==maximum SNR== using $\rho_{\max}=\frac{2E}{N_0}$.
- Explain why the **signal energy** is $E=\int_0^T s^2(t)\,dt$.
" + @"## Practice
- Find the ==bit error probability== for **BPSK**.
- $P_b=Q\left(\sqrt{\frac{2E_b}{N_0}}\right)$";
        ImportTasks(draft,text);taskRail.Go(0);
        if(list.Tasks.Count!=7 || TaskCount(list)!="1 / 5") throw new Exception("Markup paste");
        for(int i=1;i<=6;i++)if(i!=4){
            var f=FieldAt(i);
            var preview=f.Parent.Controls.OfType<TaskPreview>().Single();
            if(!preview.Visible || preview.Height<preview.Content.Height)throw new Exception("Missing preview "+i);
        }
        TaskShot(this,"formatted490");
        if(typesetter.Layout(@"\(\boxed{\frac{a}{b}}\)",pageFont,400)==null ||
            typesetter.Layout(@"$$\sum_{n=0}^N x_n^2$$",pageFont,400)==null ||
            typesetter.Layout("**==Important==** and ~~removed~~",pageFont,400)==null)throw new Exception("Math or nested formatting");
        SetDocumentMode(false);
        if(!FieldAt(2).Parent.Controls.OfType<TaskPreview>().Single().Visible || formatBar.Visible)
            throw new Exception("Sidebar formatting");
        SetDocumentMode(true);
        var field=(TaskField)FieldAt(5);
        field.Parent.Controls.OfType<TaskPreview>().Single().Focus();
        if(field.Parent.Controls.OfType<TaskPreview>().Single().Visible)throw new Exception("Source editing");
        field.Select(0,4);((FormatButton)formats[0]).TestClick();
        if(!field.Text.StartsWith("**Find**") || !draft.Focused)throw new Exception("Toolbar");
        field.Parent.Controls.OfType<TaskPreview>().Single().Focus();field.Select(2,4);field.TestKey(Keys.Control|Keys.B);
        if(!field.Text.StartsWith("Find "))throw new Exception("Toggle bold");
        field.Parent.Controls.OfType<TaskPreview>().Single().Focus();field.Select(0,4);field.TestKey(Keys.Control|Keys.Shift|Keys.H);
        if(!field.Text.StartsWith("==Find=="))throw new Exception("Highlight");
        MoveTask(5,1);draft.Focus();
        if(!list.Tasks[6].Text.StartsWith("==Find=="))throw new Exception("Move");
        NextUnfinished();
        if(nextIndex!=2)throw new Exception("Next task");
        draft.Focus();draft.Text="Read this ";
        draft.Select(5,5);draft.ContextMenuStrip.Items[2].PerformClick();
        if(draft.Text!="Read ==this== ")throw new Exception("Menu format and trim");
        draft.Clear();
        bool marker;
        var multi=TaskPaste.Parse("1. SNR \\[\n\\frac{2E}{N_0}\n\\]\n2. Read",out marker);
        if(multi.Count!=2 || !multi[0].Text.EndsWith(@"\]"))throw new Exception("Display math paste");
        if(typesetter.Layout("x_y + 2 * 3 = 6",pageFont,400)!=null ||
           typesetter.Layout(@"$\unknown{a}$",pageFont,400)!=null ||
           typesetter.Layout(@"$\frac{a}{$",pageFont,400)!=null)throw new Exception("Plain text fallback");
        FlushNotes();
        if(Read<Notebook>("notebook").Current.Tasks[5].Text!=list.Tasks[5].Text)throw new Exception("Source save");
        ChooseList(original);
        notebook.Lists.Remove(list);RemoveListTab(list);FlushNotes();
        Log("Markdown, LaTeX, full preview, edit, toolbar, highlight, reorder, jump and save OK");
    }
}
#endif

