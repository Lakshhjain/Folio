using System.Runtime.InteropServices;
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using WI=Windows.Graphics.Imaging;
using Windows.Storage.Streams;
class Engine {
 PdfDocument pdf;
 WI.BitmapDecoder decoder;
 public bool IsImage {get{return decoder!=null;}}
 public int Count {get{return IsImage?1:(int)pdf.PageCount;}}
 public double Ratio(int i){
 if(IsImage)return (double)decoder.OrientedPixelHeight/decoder.OrientedPixelWidth;
 using(var p=pdf.GetPage((uint)i))return p.Size.Height/p.Size.Width;
 }
 [System.Runtime.InteropServices.DllImport("shcore.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
 static extern void CreateRandomAccessStreamOnFile(string path,uint mode,ref Guid iid,[System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.IInspectable)]out object result);
 IRandomAccessStream source;
 public async Task Open(string path){
 Guid id=new Guid("905a0fe1-bc53-11df-8c49-001e4fc686da");
 object o;
 CreateRandomAccessStreamOnFile(path,0,ref id,out o);
 source=(IRandomAccessStream)o;
 if(!path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)){
 var image=WI.BitmapDecoder.CreateAsync(source);
 while(image.Status==Windows.Foundation.AsyncStatus.Started)await Task.Delay(8);
 try{decoder=image.GetResults();}finally{image.Close();}
 return;
 }
 var op=PdfDocument.LoadFromStreamAsync(source);
 while(op.Status==Windows.Foundation.AsyncStatus.Started)await Task.Delay(8);
 try{pdf=op.GetResults();}finally{op.Close();}
 }
 public async Task<Bitmap> Render(int i,int width){
 if(IsImage){
 bool swapped=decoder.OrientedPixelWidth!=decoder.PixelWidth;
 int h=Math.Max(1,(int)Math.Round(width*Ratio(0)));
 if((long)width*h>12000000)throw new Exception("Image is too tall.");
 var transform=new WI.BitmapTransform{ScaledWidth=(uint)(swapped?h:width),ScaledHeight=(uint)(swapped?width:h),InterpolationMode=WI.BitmapInterpolationMode.Fant};
 var pixels=decoder.GetPixelDataAsync(WI.BitmapPixelFormat.Bgra8,WI.BitmapAlphaMode.Premultiplied,transform,WI.ExifOrientationMode.RespectExifOrientation,WI.ColorManagementMode.DoNotColorManage);
 while(pixels.Status==Windows.Foundation.AsyncStatus.Started)await Task.Delay(8);
 byte[] data;
 try{data=pixels.GetResults().DetachPixelData();}finally{pixels.Close();}
 if(data.Length!=width*h*4)throw new Exception("Unexpected image size.");
 var result=new Bitmap(width,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
 try{
 var bits=result.LockBits(new Rectangle(0,0,width,h),System.Drawing.Imaging.ImageLockMode.WriteOnly,result.PixelFormat);
 try{Marshal.Copy(data,0,bits.Scan0,data.Length);}finally{result.UnlockBits(bits);}
 return result;
 }catch{result.Dispose();throw;}
 }
 using(var p=pdf.GetPage((uint)i))
 using(var s=new InMemoryRandomAccessStream()){
 var opt=new PdfPageRenderOptions{DestinationWidth=(uint)width};
 var op=p.RenderToStreamAsync(s,opt);
 while(op.Status==Windows.Foundation.AsyncStatus.Started)await Task.Delay(8);
 try{op.GetResults();}finally{op.Close();}
 s.Seek(0);
 using(var reader=new DataReader(s)){
 var read=reader.LoadAsync((uint)s.Size);
 while(read.Status==Windows.Foundation.AsyncStatus.Started)await Task.Delay(5);
 var bytes=new byte[read.GetResults()];
 reader.ReadBytes(bytes);read.Close();
 using(var a=new MemoryStream(bytes))using(var b=new Bitmap(a))return b.Clone(new Rectangle(0,0,b.Width,b.Height),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
 }}}

 public void Release(){decoder=null;if(pdf!=null&&System.Runtime.InteropServices.Marshal.IsComObject(pdf))System.Runtime.InteropServices.Marshal.ReleaseComObject(pdf);pdf=null;if(source!=null)source.Dispose();}
}
// Only edited, open documents need history. Keep it out of session.xml
// and never retain a reader pane or a rendered page through an edit.
class InkEdit{
 public long Order;
 public int Page,Position;
 public Mark Mark;
 public bool Added;
}
class InkHistory{
 public readonly Stack<InkEdit> Undo=new Stack<InkEdit>(),Redo=new Stack<InkEdit>();
 public readonly Dictionary<int,List<Mark>> Pages=new Dictionary<int,List<Mark>>();
}
public class Book{ public string Group;
 internal InkHistory History;
 public string FileName,Id=Guid.NewGuid().ToString("N");
 public int Page,Cols=1,Turns;
 public float Zoom=1,Offset,Pan;
 public string ListId,ListName;
 public bool IsList{get{return ListId!=null;}}
 public string Caption{get{return IsList?ListName:Path.GetFileName(FileName);}}
 public string Title{get{return IsList?ListName:Path.GetFileNameWithoutExtension(FileName);}}
}
public class Subject{public string Folder;public string Id=Guid.NewGuid().ToString("N"); public bool Folded;public string Name; public List<string> Files=new List<string>();}
public class Session{
 public List<Book> Books=new List<Book>();
 public List<Subject> Groups=new List<Subject>();
 public List<string> Tabs=new List<string>();
 public string Current;
 public bool Sidebar=true,DeepBlack;
}
public class Mark{
 public int Color;
 public float Width;
 public List<PointF> Points=new List<PointF>();
 // Transient page-space bounds for skipping highlights outside a repaint.
 internal RectangleF? Extent;
 public string Text;
}
class Tile{
 public int Index,W;
 public Rectangle Box;
 public Bitmap Image;
 public bool Failed;
 public List<Mark> Ink;
}
class Sheet:Panel{
 public Sheet(){DoubleBuffered=true;ResizeRedraw=true;TabStop=true;}
}
class ChromeButton:Button{
 bool hot;
 protected override void OnMouseEnter(EventArgs e){hot=true;base.OnMouseEnter(e);Invalidate();}
 protected override void OnMouseLeave(EventArgs e){hot=false;base.OnMouseLeave(e);Invalidate();}
 protected override void OnPaint(PaintEventArgs e){
 var a=e.Graphics;a.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 a.Clear(Parent.BackColor);
 var r=ClientRectangle;r.Inflate(-1,-1);
 if(Text==""&&Enabled){
 int d=Math.Min(22,Math.Min(Width,Height)-6);
 var dot=new Rectangle((Width-d)/2,(Height-d)/2,d,d);
 using(var b=new SolidBrush(BackColor))a.FillEllipse(b,dot);
 using(var edge=new Pen(hot?Color.White:Color.FromArgb(120,Color.White),hot?2:1))a.DrawEllipse(edge,dot);
 }
 else Folio.Round(a,r,hot&&Enabled?FlatAppearance.MouseOverBackColor:BackColor,12);
 var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
 TextRenderer.DrawText(a,Text,Font,r,Enabled?ForeColor:Color.FromArgb(151,157,167),flags|(TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
 }
}
class DarkMenu:ToolStripProfessionalRenderer{
 protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Color.FromArgb(35,35,35));}
 protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
 using(var b=new SolidBrush(e.Item.Selected?Color.FromArgb(63,63,63):e.Item.BackColor))e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));}
 protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.BackColor.GetBrightness()>.55?Color.Black:Color.WhiteSmoke;base.OnRenderItemText(e);}
}
public class NoteTask{
 public string Text;
 public bool Done;
 [System.ComponentModel.DefaultValue(0)] public int Heading;
}
partial class Folio:Form,IMessageFilter{
 static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FolioReader");
 static bool test;
 static string[] args;
 static class Codec<T>{internal static readonly System.Xml.Serialization.XmlSerializer Instance=new System.Xml.Serialization.XmlSerializer(typeof(T));}
 static T Read<T>(string name) where T:new(){
 string f=Path.Combine(root,name+".xml");
 foreach(string path in new[]{f,f+".bak"})if(File.Exists(path))try{
 using(var a=File.OpenRead(path))return (T)Codec<T>.Instance.Deserialize(a);
 }catch{if(path.EndsWith(".bak")||!File.Exists(f+".bak"))throw;}
 return new T();
 }
 bool Save<T>(string name,T value){
 try{
 string f=Path.Combine(root,name+".xml");
 using(var a=File.Create(f+".tmp")){Codec<T>.Instance.Serialize(a,value);a.Flush(true);}
 if(File.Exists(f))File.Replace(f+".tmp",f,f+".bak");else File.Move(f+".tmp",f);
 return true;
 }catch(Exception ex){MessageBox.Show("Could not save changes. "+ex.Message);return false;}
 }
 Session state;
 Book book;
 Engine engine;
 int count,version,mode;
 bool rendering;Engine runningEngine;
 Color dark=Color.Black,bar=Color.Black,accent=Color.FromArgb(142,199,255),select=Color.FromArgb(47,78,111);
 readonly Sheet rail=new Sheet{Dock=DockStyle.Right,Visible=false,Width=14,BackColor=Color.FromArgb(12,12,12)};
 int railGrab;
 bool railDrag;
 int ThumbSize{get{return Math.Min(rail.Height,Math.Max(30,rail.Height/Math.Max(1,count)));}}
 int ThumbTop{get{return book==null?0:(int)((rail.Height-ThumbSize)*(book.Page+book.Offset)/Math.Max(1,count));}}
 void SetupRail(){
 rail.Paint+=(s,e)=>{if(ThumbSize>6)Round(e.Graphics,new Rectangle(4,ThumbTop,6,ThumbSize),Color.FromArgb(122,122,122),6);};
 rail.MouseDown+=(s,e)=>{
 if(engine==null||e.Button!=MouseButtons.Left)return;
 if(e.Y<ThumbTop||e.Y>=ThumbTop+ThumbSize){ScrollBy((e.Y<ThumbTop?-1:1)*canvas.Height*.85f);return;}
 railGrab=e.Y-ThumbTop;railDrag=true;rail.Capture=true;};
 rail.MouseMove+=(s,e)=>{
 if(!railDrag||engine==null)return;
 float pos=Math.Max(0,Math.Min(count,(e.Y-railGrab)*(float)count/Math.Max(1,rail.Height-ThumbSize)));
 int n=Math.Min(count-1,(int)pos);book.Page=n-n%book.Cols;book.Offset=pos-n;ScrollBy(0);};
 rail.MouseUp+=delegate{railDrag=false;};
 rail.MouseCaptureChanged+=delegate{if(!rail.Capture)railDrag=false;};
 rail.MouseWheel+=(s,e)=>ScrollBy(-e.Delta*1.3f);
 }
 Sheet canvas=new Sheet();
 FlowLayoutPanel side=new FlowLayoutPanel(),tools=new FlowLayoutPanel();
 TextBox page=new TextBox();
 Label total=new Label(),status=new Label();
 Button zoom,layout,colour,size,rotateLeft,rotateRight;
 Button[] modes=new Button[6];
 Color[] colors={Color.Empty,Color.RoyalBlue,Color.FromArgb(255,239,0),Color.Empty,Color.DarkBlue};
 int[] sizes={0,3,21,0,20};
 Timer delay=new Timer{Interval=350};
 ToolTip tip=new ToolTip();
 List<Tile> tiles=new List<Tile>();
 string message;
 Button undoButton,redoButton;
 Button Btn(string title,int width,Action click){
 var b=new ChromeButton{Text=title,Width=width,Height=40,UseMnemonic=false,FlatStyle=FlatStyle.Flat,BackColor=bar,ForeColor=ForeColor,Margin=new Padding(2),Cursor=Cursors.Hand,AutoEllipsis=true,TabStop=false};
 b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(66,72,82);
 b.Click+=delegate{Active.canvas.Focus();click();};return b;
 }
 Button Tool(string t,int w,Action a){var b=Btn(t,w,a);tools.Controls.Add(b);return b;}
 void Later(){if(host!=null){host.Later();return;}delay.Stop();delay.Start();}
 void Persist(){delay.Stop();Save("session",state);}
 Subject expanded;
 readonly Dictionary<string,Book> index=new Dictionary<string,Book>();
 Book FindBook(string id){
 if(id==null)return null;
 if(index.Count!=state.Books.Count){index.Clear();foreach(var b in state.Books)index[b.Id]=b;}
 Book result;return index.TryGetValue(id,out result)?result:null;
 }
 // Windows Common Item Dialog, using the Explorer shell's folder selection mode.
 [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IFileDialog {
 [PreserveSig]int Show(IntPtr parent);
 void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
 void SetOptions(uint flags);void GetOptions(out uint flags);
 void SetDefaultFolder();void SetFolder();void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();
 void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
 void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
 void SetFileNameLabel();void GetResult(out IShellItem item);
 }
 [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IShellItem {
 void BindToHandler();void GetParent();
 void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)]out string name);
 }
 IFileDialog FolderDialog(){
 var dialog=(IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
 uint flags;dialog.GetOptions(out flags);dialog.SetOptions(flags|0x20u|0x40u|0x800u|0x8u);
 dialog.SetTitle("Add a folder to Folio");dialog.SetOkButtonLabel("Select folder");return dialog;
 }
 void PickFolder(){
 IFileDialog dialog=null;IShellItem item=null;
 try{
 dialog=FolderDialog();int hr=dialog.Show(Handle);
 if(hr==unchecked((int)0x800704C7))return;
 Marshal.ThrowExceptionForHR(hr);
 dialog.GetResult(out item);string path;item.GetDisplayName(0x80058000u,out path);Scan(path);
 }catch(Exception ex){MessageBox.Show(this,ex.Message+" You can also drag a folder from Arke or Explorer into Folio.","Folder picker");}
 finally{if(item!=null)Marshal.ReleaseComObject(item);if(dialog!=null)Marshal.ReleaseComObject(dialog);}
 }
 async void Scan(string path){
 try{
 var files=await Task.Run(()=>Directory.EnumerateFiles(path,"*",SearchOption.TopDirectoryOnly)
 .Where(Supported).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray());
 if(IsDisposed)return;
 SaveFolder(path,files);
 }catch(Exception e){if(!IsDisposed)MessageBox.Show(this,e.Message,"Cannot read folder");}
 }
 void SaveFolder(string path,string[] files){
 var g=state.Groups.Find(x=>String.Equals(x.Folder,path,StringComparison.OrdinalIgnoreCase));
 if(g==null){g=new Subject{Name=new DirectoryInfo(path).Name,Folder=path};state.Groups.Add(g);}
 var byPath=new Dictionary<string,Book>(StringComparer.OrdinalIgnoreCase);
 foreach(var b in state.Books)if(!b.IsList)byPath[b.FileName]=b;
 var matching=new List<string>();
 foreach(string file in files){
 Book b;
 if(!byPath.TryGetValue(file,out b)){b=new Book{FileName=file,Group=""};state.Books.Add(b);byPath[file]=b;}
 matching.Add(b.Id);
 }
 // Keep manual additions from outside the folder. Never discard reading history.
 var found=new HashSet<string>(matching);foreach(var id in g.Files){
 var b=FindBook(id);if(b==null)continue;
 if(b.IsList||!String.Equals(Path.GetDirectoryName(b.FileName),path,StringComparison.OrdinalIgnoreCase))matching.Add(id);
 else if(b.Group==g.Id&&!found.Contains(id))b.Group="";
 }
 var available=new HashSet<string>(matching);
 g.Files=g.Files.Where(available.Contains).Concat(matching).Distinct().ToList();
 expanded=g;sideKey=null;state.Sidebar=side.Visible=true;Bars();Persist();
 }
 void OpenOne(Subject g,string id){
 if(!g.Files.Contains(id))return;
 if(!state.Tabs.Contains(id))state.Tabs.Add(id);
 FindBook(id).Group=g.Id;g.Folded=false;Switch(id);
 }
 void Browse(Subject g){expanded=expanded==g?null:g;sideKey=null;Bars();}
 // Keep closed files in their slots when the user moves an open tab.
 void SyncFromStrip(Subject group){
 var open=state.Tabs.Where(id=>GroupOf(id)==group).ToList();
 var ids=new HashSet<string>(open);int n=0;
 for(int i=0;i<group.Files.Count;i++)if(ids.Contains(group.Files[i]))group.Files[i]=open[n++];
 }
 void ReorderFile(Subject group,int from,int to){
 if(from<0||from>=group.Files.Count)return;
 to=Math.Max(0,Math.Min(to,group.Files.Count-1));
 if(from==to)return;
 TrackMove("file move",()=>{
 Remember();
 string id=group.Files[from];group.Files.RemoveAt(from);group.Files.Insert(to,id);
 Bars();Ease();Later();
 },group);
 }
 Action cancelFileDrag;
 void FileList(Subject g){
 if(g.Files.Count==0){side.Controls.Add(new Label{Text="    No files in this group",Width=226,Height=30,ForeColor=Color.Silver});return;}
 int rows=Math.Min(10,g.Files.Count),first=0,hot=-1,grabY=0;
 bool scrolling=false;
 var list=new Sheet{Width=224,Height=32*rows,BackColor=side.BackColor,Cursor=Cursors.Hand,AccessibleName=g.Name};
 int last=g.Files.Count-rows,thumb=Math.Max(24,list.Height*rows/g.Files.Count);
 Func<int> top=()=>last==0?0:(list.Height-thumb)*first/last;
 Action<int> scroll=n=>{first=Math.Max(0,Math.Min(n,last));hot=-1;list.Invalidate();};
 list.Paint+=(s,e)=>{
 for(int i=first;i<first+rows&&i<g.Files.Count;i++){
 var id=g.Files[i];var b=FindBook(id);if(b==null)continue;
 var r=new Rectangle(0,32*(i-first),212,32);bool active=id==state.Current;
 if(active||hot==i)Round(e.Graphics,r,active?select:bar,10);
 TextRenderer.DrawText(e.Graphics,"\uEA90",icons,new Rectangle(8,r.Y,26,32),Color.Salmon,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
 TextRenderer.DrawText(e.Graphics,b.Title,Font,new Rectangle(38,r.Y,171,32),active?accent:ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
 }
 if(last>0)Round(e.Graphics,new Rectangle(217,top(),5,thumb),Color.DimGray,5);
 };
 list.MouseWheel+=(s,e)=>{scroll(first-3*Math.Sign(e.Delta));var h=e as HandledMouseEventArgs;if(h!=null)h.Handled=true;};
 int source=-1,slot=-1,mouseY=0;bool dragged=false;
 var tick=new Timer{Interval=95};
 Action update=()=>{slot=Math.Max(0,Math.Min(g.Files.Count,first+(mouseY+16)/32));list.Invalidate();};
 Action reset=()=>{tick.Stop();source=-1;slot=-1;dragged=scrolling=false;list.Cursor=Cursors.Hand;list.Invalidate();cancelFileDrag=null;};
 tick.Tick+=delegate{if(!dragged)return;scroll(first+(mouseY<16?-1:1));update();};
 list.Disposed+=delegate{tick.Dispose();if(dragged)cancelFileDrag=null;};
 list.Paint+=(s,e)=>{
 if(!dragged||slot<0)return;
 int y=Math.Max(2,Math.Min(list.Height-2,(slot-first)*32));
 using(var pen=new Pen(accent,2))e.Graphics.DrawLine(pen,4,y,209,y);
 using(var brush=new SolidBrush(accent))e.Graphics.FillEllipse(brush,1,y-3,6,6);
 };
 list.MouseMove+=(s,e)=>{
 if(scrolling){scroll((e.Y-grabY)*last/Math.Max(1,list.Height-thumb));return;}
 if(source>=0){
 if(!dragged&&Math.Abs(e.Y-grabY)<4)return;
 if(!dragged){dragged=true;hot=-1;list.Cursor=Cursors.SizeNS;tip.SetToolTip(list,null);}
 mouseY=e.Y;tick.Enabled=mouseY<16||mouseY>list.Height-16;update();return;
 }
 int i=first+e.Y/32;if(i>=0&&i<g.Files.Count&&i!=hot){hot=i;tip.SetToolTip(list,(FindBook(g.Files[i]).FileName??FindBook(g.Files[i]).Title)+"\nDrag to reorder or right-click for move options.");list.Invalidate();}};
 list.MouseLeave+=delegate{hot=-1;list.Invalidate();};
 list.MouseDown+=(s,e)=>{
 int i=first+e.Y/32;
 if(e.Button==MouseButtons.Right&&i>=0&&i<g.Files.Count){
 var menu=new ContextMenuStrip{BackColor=bar,ForeColor=ForeColor,ShowImageMargin=false,Renderer=new DarkMenu()};
 Item(menu,"Move up",()=>ReorderFile(g,i,i-1));Item(menu,"Move down",()=>ReorderFile(g,i,i+1));
 Item(menu,"Move to top",()=>{scroll(0);ReorderFile(g,i,0);});
 Item(menu,"Move to bottom",()=>{scroll(last);ReorderFile(g,i,g.Files.Count-1);});
 menu.Items[0].Enabled=menu.Items[2].Enabled=i>0;
 menu.Items[1].Enabled=menu.Items[3].Enabled=i<g.Files.Count-1;
 if(state.Current!=null&&g.Files[i]!=state.Current&&!(FindBook(g.Files[i]).IsList&&Active.book!=null&&Active.book.IsList))Item(menu,"Open side by side",()=>{var id=g.Files[i];if(!state.Tabs.Contains(id)){FindBook(id).Group=g.Id;g.Folded=false;}StartSplit(id);});
 menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};menu.Show(list,e.Location);return;}
 if(e.Button!=MouseButtons.Left)return;
 if(e.X>=212&&last>0){scrolling=true;list.Capture=true;grabY=e.Y>=top()&&e.Y<top()+thumb?e.Y-top():thumb/2;scroll((e.Y-grabY)*last/Math.Max(1,list.Height-thumb));return;}
 if(i>=0&&i<g.Files.Count){source=i;grabY=e.Y;list.Capture=true;cancelFileDrag=()=>{reset();list.Capture=false;};}};
 list.MouseCaptureChanged+=delegate{if(!list.Capture)reset();};
 list.MouseUp+=(s,e)=>{
 int from=source,dest=slot;bool moved=dragged;
 reset();if(from<0||e.Button!=MouseButtons.Left)return;
 if(moved){if(e.X>=0&&e.X<list.Width)ReorderFile(g,from,dest>from?dest-1:dest);}
 else if(list.ClientRectangle.Contains(e.Location))OpenOne(g,g.Files[from]);
 };
 side.Controls.Add(list);side.SetFlowBreak(list,true);
 }
 string Ask(string title,string value,Form owner=null){
 using(var d=new Form{Text=title,ClientSize=new Size(375,105),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,Font=Font,BackColor=dark,MinimizeBox=false,MaximizeBox=false}){
 var field=new TextBox{BackColor=bar,ForeColor=ForeColor,Left=16,Top=15,Width=341,Text=value};
 var ok=Btn("Save",88,()=>{});ok.Location=new Point(269,55);ok.DialogResult=DialogResult.OK;
 var cancel=Btn("Cancel",90,()=>{});cancel.Location=new Point(170,55);cancel.DialogResult=DialogResult.Cancel;
 int on=1;DwmSetWindowAttribute(d.Handle,20,ref on,4);d.CancelButton=cancel;ok.BackColor=select;d.Controls.AddRange(new Control[]{field,ok,cancel});d.AcceptButton=ok;
 return d.ShowDialog(owner??this)==DialogResult.OK?field.Text.Trim():"";}
 }
 const string Pictures="*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.tif;*.tiff;*.webp";
 const string FileFilter="PDFs and images|*.pdf;"+Pictures+"|Images|"+Pictures+"|PDF documents|*.pdf";
 static bool Supported(string path){
 string ext=Path.GetExtension(path);
 return ext.Length>1&&(ext.Equals(".pdf",StringComparison.OrdinalIgnoreCase)||Pictures.Split(';').Contains("*"+ext,StringComparer.OrdinalIgnoreCase));
 }
 void PasteFiles(IDataObject data){
 if(data==null)return;
 if(data.GetDataPresent(DataFormats.FileDrop)){
 var paths=(string[])data.GetData(DataFormats.FileDrop);
 var files=paths.Where(File.Exists).Where(Supported).ToArray();
 foreach(string folder in paths.Where(Directory.Exists))Scan(folder);
 if(files.Length>0){Import(files,null);return;}
 if(paths.Any(Directory.Exists))return;
 }
 var stream=data.GetData("PNG") as Stream;
 if(stream!=null&&stream.CanSeek)stream.Position=0;
 using(var image=stream!=null?Image.FromStream(stream):data.GetData(DataFormats.Bitmap) as Image){
 if(image==null){MessageBox.Show(this,"Copy an image, PDF or folder first.","Folio");return;}
 string folder=Path.Combine(root,"Pasted");
 Directory.CreateDirectory(folder);
 string file=Path.Combine(folder,"Paste "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff")+".png");
 using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))image.Save(output,System.Drawing.Imaging.ImageFormat.Png);
 Import(new[]{file},null);
 }
 }
 void Pick(Subject g){
 using(var d=new OpenFileDialog{Filter=FileFilter,Multiselect=true}){
 if(d.ShowDialog(this)!=DialogResult.OK)return;
 if(g==null){Import(d.FileNames,null);return;}
 foreach(var file in d.FileNames){
 var b=state.Books.Find(x=>String.Equals(x.FileName,file,StringComparison.OrdinalIgnoreCase));
 if(b==null){b=new Book{FileName=file,Group=""};state.Books.Add(b);}
 if(!g.Files.Contains(b.Id))g.Files.Add(b.Id);
 }
 expanded=g;sideKey=null;Bars();Persist();}
 }
 void Import(IEnumerable<string> paths,Subject g){
 string first=null;
 foreach(string path in paths.Where(Supported)){
 string f=Path.GetFullPath(path);
 var b=state.Books.Find(x=>String.Equals(x.FileName,f,StringComparison.OrdinalIgnoreCase));
 if(b==null){b=new Book{FileName=f};state.Books.Add(b);}
 if(g!=null){if(!g.Files.Contains(b.Id))g.Files.Add(b.Id);b.Group=g.Id;g.Folded=false;}
 if(!state.Tabs.Contains(b.Id))state.Tabs.Add(b.Id);
 first=first??b.Id;
 }
 if(first!=null)Switch(first);
 }
 void NewSubject(bool all){
 string name=Ask("Name your subject","");
 if(name=="")return;
 var g=new Subject{Name=name};
 if(all)TrackMove("group tabs",()=>{state.Groups.Add(g);g.Files.AddRange(state.Tabs);foreach(var id in state.Tabs)FindBook(id).Group=g.Id;});
 else state.Groups.Add(g);
 state.Sidebar=side.Visible=true;Bars();Persist();
 if(!all)Pick(g);
 }
 void OpenGroup(Subject g){
 if(g.Files.Count==0){Pick(g);return;}
 g.Folded=false;foreach(string id in g.Files)FindBook(id).Group=g.Id;state.Tabs.RemoveAll(x=>g.Files.Contains(x));state.Tabs.AddRange(g.Files);Switch(g.Files[0]);
 }
 // Tab operations are global. Ink stays local to the active document.
 // Sequence numbers let the same two buttons pick the most recent applicable action.
 class TabChange{
 public long Order;
 public string Label;
 public Action<bool> Apply;
 public HashSet<string> Closed;
 }
 long historyOrder;
 readonly List<TabChange> tabUndo=new List<TabChange>(),tabRedo=new List<TabChange>();
 TabChange LastClosed(){
 return tabUndo.LastOrDefault(c=>c.Closed!=null&&c.Closed.Any(id=>!state.Tabs.Contains(id)));
 }
 void ReopenClosed(){
 Active.Finish();
 var change=LastClosed();
 if(change==null)return;
 // Only the files still missing from a batch should participate in redo.
 change.Closed.RemoveWhere(state.Tabs.Contains);
 tabUndo.Remove(change);
 change.Order=++historyOrder;tabRedo.Add(change);
 change.Apply(false);
 if(change.Closed.Count==1&&!change.Closed.Contains(state.Current))Switch(change.Closed.First());
 Active.canvas.Focus();Active.UpdateHistoryButtons();
 }
 void ReopenItem(ContextMenuStrip menu){
 Item(menu,"Reopen closed tab    Ctrl+Shift+T",ReopenClosed);
 menu.Items[menu.Items.Count-1].Enabled=LastClosed()!=null;
 }
 Button reopenButton;
 readonly Timer reopenTimer=new Timer{Interval=5500};
 void ShowReopen(){
 reopenTimer.Stop();
 reopenButton.Visible=LastClosed()!=null;
 if(reopenButton.Visible&&state.Tabs.Count>0)reopenTimer.Start();
 }
 void RecordTabChange(string label,Action<bool> apply,HashSet<string> closed=null){
 // Return shortcuts to the reader after a tab action, even if Notes had focus.
 Active.canvas.Focus();
 tabRedo.Clear();
 tabUndo.Add(new TabChange{Order=++historyOrder,Label=label,Apply=apply,Closed=closed});
 if(tabUndo.Count>100){
 var expired=tabUndo[0];tabUndo.RemoveAt(0);
 if(expired.Closed!=null)foreach(var id in expired.Closed)
 if(!state.Tabs.Contains(id)&&!tabUndo.Any(c=>c.Closed!=null&&c.Closed.Contains(id)))FindBook(id).History=null;
 }
 Active.UpdateHistoryButtons();
 }
 // Reorder only the entries affected by this operation. Preserve later imports
 // and never reopen a file as a side effect of undoing a move.
 static void RestoreOrder(List<string> current,List<string> target,List<string> source){
 var keep=new HashSet<string>(target);
 var known=new HashSet<string>(source);
 current.RemoveAll(id=>known.Contains(id)&&!keep.Contains(id));
 var present=new HashSet<string>(current);
 foreach(var id in target)if(!known.Contains(id)&&present.Add(id))current.Add(id);
 int at=0;
 foreach(var id in target)if(present.Contains(id)){
 while(!keep.Contains(current[at]))at++;
 current[at++]=id;
 }
 }
 class TabLayout{
 public List<string> Tabs;
 public Dictionary<string,string> Membership;
 public Dictionary<Subject,List<string>> Files;
 public Dictionary<Subject,bool> Folded;
 }
 TabLayout CaptureLayout(IEnumerable<Subject> groups){
 return new TabLayout{Tabs=state.Tabs.ToList(),
 Membership=state.Tabs.ToDictionary(id=>id,id=>FindBook(id).Group),
 Files=groups.ToDictionary(g=>g,g=>g.Files.ToList()),Folded=groups.ToDictionary(g=>g,g=>g.Folded)};
 }
 void TrackMove(string label,Action move,params Subject[] affected){
 var groups=affected.Where(g=>g!=null).Distinct().ToList();
 var before=CaptureLayout(groups);
 int countBefore=state.Groups.Count;
 move();
 // Dropping one tab on another can create a new group.
 groups.AddRange(state.Groups.Skip(countBefore));
 var after=CaptureLayout(groups);
 var changed=before.Tabs.Where(id=>before.Membership[id]!=after.Membership[id]).ToList();
 if(changed.Count==0&&before.Tabs.SequenceEqual(after.Tabs)&&groups.All(g=>before.Files.ContainsKey(g)&&before.Files[g].SequenceEqual(after.Files[g])))return;
 RecordTabChange(label,forward=>{
 var target=forward?after:before;var source=forward?before:after;
 Remember();
 foreach(var g in groups){
 bool created=!before.Files.ContainsKey(g);
 if(created&&forward&&!state.Groups.Contains(g))state.Groups.Add(g);
 if(!state.Groups.Contains(g))continue;
 List<string> from,to;
 if(!source.Files.TryGetValue(g,out from))from=new List<string>();
 if(!target.Files.TryGetValue(g,out to))to=new List<string>();
 RestoreOrder(g.Files,to,from);
 g.Files.RemoveAll(id=>FindBook(id)==null);
 if(created&&!forward&&g.Files.Count==0){state.Groups.Remove(g);if(expanded==g)expanded=null;}
 else if(target.Folded.ContainsKey(g)&&(created||before.Folded[g]!=after.Folded[g]))g.Folded=target.Folded[g];
 }
 foreach(var id in changed){
 var b=FindBook(id);if(b==null)continue;string group=target.Membership[id];
 if(b.Group!=source.Membership[id])continue;
 bool valid=String.IsNullOrEmpty(group)||state.Groups.Any(g=>g.Id==group&&g.Files.Contains(id));
 b.Group=valid?group:"";
 }
 RestoreOrder(state.Tabs,target.Tabs,source.Tabs);
 sideKey=null;Bars();Ease();Persist();
 });
 }
 void CloseTabs(IEnumerable<string> ids){
 var closing=new HashSet<string>(ids);closing.IntersectWith(state.Tabs);
 if(closing.Count==0)return;
 var order=state.Tabs.ToList();
 string current=state.Current;
 bool restoreSplit=SplitOn&&(closing.Contains(book.Id)||closing.Contains(partner.book.Id));
 string left=restoreSplit?book.Id:null,right=restoreSplit?partner.book.Id:null;
 int divider=restoreSplit?panes.SplitterDistance:0;
 CloseCore(closing);
 RecordTabChange(closing.Count==1?"close tab":"close tabs",forward=>{
 if(forward){CloseCore(closing);return;}
 // Insert closed tabs at their former positions without dropping newer tabs.
 for(int i=0;i<order.Count;i++)if(closing.Contains(order[i])&&!state.Tabs.Contains(order[i]))
 state.Tabs.Insert(Math.Min(i,state.Tabs.Count),order[i]);
 if(restoreSplit&&state.Tabs.Contains(left)&&state.Tabs.Contains(right)){
 if(SplitOn)EndSplit(left);else Switch(left);
 StartSplit(right);
 panes.SplitterDistance=Math.Max(panes.Panel1MinSize,Math.Min(divider,panes.Width-panes.SplitterWidth-panes.Panel2MinSize));
 if(current==right)ActivatePane(partner);
 }else if(closing.Contains(current)&&state.Tabs.Contains(current))Switch(current);
 Bars();Persist();
 },closing);
 ShowReopen();
 }
 void CloseCore(HashSet<string> closing){
 int n=state.Tabs.IndexOf(state.Current);
 if(book!=null&&closing.Contains(book.Id))Finish();
 if(SplitOn&&partner.book!=null&&closing.Contains(partner.book.Id))partner.Finish();
 state.Tabs.RemoveAll(closing.Contains);
 if(SplitOn&&(!state.Tabs.Contains(book.Id)||!state.Tabs.Contains(partner.book.Id))){
 string keep=state.Tabs.Contains(book.Id)?book.Id:state.Tabs.Contains(partner.book.Id)?partner.book.Id:state.Tabs.FirstOrDefault();
 EndSplit(keep);return;}
 if(!state.Tabs.Contains(state.Current))Switch(state.Tabs.Count==0?null:state.Tabs[Math.Max(0,Math.Min(n,state.Tabs.Count-1))]);
 else{Bars();Persist();}
 }
 void ShowOptions(Control c,Action<ContextMenuStrip> items){
 var menu=new ContextMenuStrip{BackColor=bar,ForeColor=ForeColor,ShowImageMargin=false,Renderer=new DarkMenu()};items(menu);menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};menu.Show(c,0,c.Height);
 }
 void Item(ContextMenuStrip m,string s,Action a){m.Items.Add(s,null,delegate{a();});}
 void ResetBar(FlowLayoutPanel p){p.SuspendLayout();while(p.Controls.Count>0){tip.SetToolTip(p.Controls[0],null);p.Controls[0].Dispose();}}
 string sideKey;
 void Bars(){
 ArrangeTabs();
 if(reopenButton!=null&&reopenButton.Visible&&(LastClosed()==null||!reopenTimer.Enabled&&state.Tabs.Count>0))reopenButton.Hide();
 string key=String.Join("|",state.Groups.Select(g=>g.Id+":"+g.Files.Count+":"+g.Name));
 if(sideKey==key){foreach(Control c in side.Controls)if(c is Sheet)c.Invalidate();return;}
 sideKey=key;ResetBar(side);
 var brand=new Label{Text="  Library",Width=225,Height=42,Font=bold,TextAlign=ContentAlignment.MiddleLeft};side.Controls.Add(brand);
 var folder=Btn("Open folder",224,PickFolder);folder.BackColor=select;folder.Font=bold;side.Controls.Add(folder);
 side.Controls.Add(Btn("+  Group",110,()=>NewSubject(false)));
 side.Controls.Add(Btn("Group all",110,()=>NewSubject(true)));
 foreach(var g in state.Groups){
 var b=Btn((expanded==g?"  \u2304  ":"  \u203A  ")+g.Name+"   ("+g.Files.Count+")",180,()=>Browse(g));b.ForeColor=Tint(g);b.Tag=g;b.TextAlign=ContentAlignment.MiddleLeft;b.BackColor=side.BackColor;
 tip.SetToolTip(b,g.Folder??g.Name);
 side.Controls.Add(b);
 Button more=null;more=Btn("\u2022\u2022\u2022",40,()=>ShowOptions(more,m=>{
 Item(m,"Open all as tabs",()=>OpenGroup(g));
 if(g.Folder!=null)Item(m,"Refresh folder",()=>Scan(g.Folder));
Item(m,"Add PDFs…",()=>Pick(g));
 Item(m,"Add current tab",()=>TrackMove("group tabs",()=>{if(Active.book!=null){if(!g.Files.Contains(state.Current))g.Files.Add(state.Current);Active.book.Group=g.Id;g.Folded=false;}Bars();Persist();},g));
 Item(m,"Add all open tabs",()=>TrackMove("group tabs",()=>{foreach(string id in state.Tabs){if(!g.Files.Contains(id))g.Files.Add(id);FindBook(id).Group=g.Id;}g.Folded=false;Bars();Persist();},g));
 Item(m,"Close subject tabs",()=>CloseTabs(g.Files));
 Item(m,"Rename",()=>{var s=Ask("Rename subject",g.Name);if(s!="")g.Name=s;Bars();Persist();});
 var remove=new ToolStripMenuItem("Remove from subject");m.Items.Add(remove);remove.DropDown.BackColor=bar;remove.DropDown.ForeColor=ForeColor;remove.DropDown.Renderer=m.Renderer;
 foreach(var id in g.Files)remove.DropDownItems.Add(FindBook(id).Title,null,delegate{g.Files.Remove(id);if(FindBook(id).Group==g.Id)FindBook(id).Group=null;Bars();Persist();});
 Item(m,"Delete group",()=>{if(MessageBox.Show("Delete group "+g.Name+"? Files and notes will remain.","Folio",MessageBoxButtons.YesNo)==DialogResult.Yes){foreach(string id in g.Files)if(FindBook(id).Group==g.Id)FindBook(id).Group=null;state.Groups.Remove(g);Bars();Persist();}});
 }));more.Tag=g;side.Controls.Add(more);side.SetFlowBreak(more,true);if(g==expanded)FileList(g);
 }
 if(!test){
 var auto=new CheckBox{Width=222,Height=58,Text="Open at Windows sign-in",ForeColor=Color.Silver};
 string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
 using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(run))auto.Checked=k!=null&&k.GetValue("FolioReader")!=null;
 auto.Click+=delegate{try{using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run)){
 if(auto.Checked)k.SetValue("FolioReader","\""+Application.ExecutablePath+"\"");else k.DeleteValue("FolioReader",false);
 }}catch(Exception ex){auto.Checked=!auto.Checked;MessageBox.Show(ex.Message);}};
 side.Controls.Add(auto);
 }
 side.ResumeLayout();
 }
 readonly Sheet strip=new Sheet();
 readonly List<string> shown=new List<string>();
 int offset,tabWidth=180,hover=-1,drop=-1,zone;
 Point origin;
 string pressed;
 bool moving,closeHit;
 readonly Timer slide=new Timer{Interval=105};
 readonly Color[] palette={Color.FromArgb(117,185,255),Color.FromArgb(189,156,255),Color.FromArgb(95,211,181),Color.FromArgb(255,182,106),Color.FromArgb(255,145,180)};
 Subject GroupOf(string id){
 var b=FindBook(id);
 if(b==null||b.Group=="")return null;
 return state.Groups.Find(g=>g.Files.Contains(id)&&(b.Group==null||b.Group==g.Id));
 }
 Color Tint(Subject g){return palette[state.Groups.IndexOf(g)%palette.Length];}
 void Assign(string id,Subject g){
 var b=FindBook(id);
 var old=GroupOf(id);
 if(old!=null&&old!=g&&old.Folder==null)old.Files.Remove(id);
 b.Group=g==null?"":g.Id;
 if(g!=null&&!g.Files.Contains(id))g.Files.Add(id);
 }
 void ArrangeTabs(){
 var ordered=new List<string>();var openIds=new HashSet<string>(state.Tabs);
 foreach(string id in state.Tabs){
 if(ordered.Contains(id))continue;
 var g=GroupOf(id);
 if(g==null)ordered.Add(id);
 else ordered.AddRange(g.Files.Where(x=>openIds.Contains(x)&&GroupOf(x)==g));
 }
 state.Tabs=ordered;hover=-1;
 shown.Clear();
 foreach(string key in titles.Keys.Where(k=>k.StartsWith("#")?Header(k)==null:!openIds.Contains(k)).ToArray()){titles.Remove(key);captions.Remove(key);labelWidths.Remove(key);}
 foreach(string id in ordered){
 var g=GroupOf(id);
 if(g!=null&&!shown.Contains("#"+g.Id))shown.Add("#"+g.Id);
 if(g==null||!g.Folded)shown.Add(id);
 }
 FitStrip();
 }
 Subject Header(string key){return state.Groups.Find(g=>key=="#"+g.Id);}
 readonly Dictionary<string,int> labelWidths=new Dictionary<string,int>();
 readonly Dictionary<string,string[]> titles=new Dictionary<string,string[]>();
 readonly Dictionary<string,string> captions=new Dictionary<string,string>();
 const TextFormatFlags tabFlags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
 int NameWidth(string text){return TextRenderer.MeasureText(text,Font,new Size(32767,32767),tabFlags).Width;}
 string[] WrapName(string name,int space){
 var lines=new List<string>();
 while(NameWidth(name)>space){
 int lo=1,hi=name.Length;
 while(lo<hi){int mid=(lo+hi+1)/2;if(NameWidth(name.Substring(0,mid))<=space)lo=mid;else hi=mid-1;}
 int boundary=name.LastIndexOfAny(new[]{' ','-','_'},lo-1)+1;
 if(boundary>lo*2/3)lo=boundary;
 if(lo>1&&Char.IsHighSurrogate(name[lo-1]))lo--;
 lines.Add(name.Substring(0,lo));name=name.Substring(lo);
 }
 lines.Add(name);return lines.ToArray();
 }
 int Slot(int i){return Math.Min(Math.Max(1,strip.Width),labelWidths[shown[i]]);}
 int LeftOf(int i){int x=0;for(int n=offset;n<i;n++)x+=Slot(n);return x;}
 int Capacity{get{int i=offset,x=0;while(i<shown.Count&&x+Slot(i)<=strip.Width)x+=Slot(i++);return Math.Max(1,i-offset);}}
 int lastLimit;
 bool sizing;
 void FitStrip(){
 if(sizing||strip.Width<90)return;
 sizing=true;
 try{
 int limit=Math.Min(325,strip.Width),lines=1;
 if(lastLimit!=limit){titles.Clear();lastLimit=limit;}
 foreach(var key in shown){
 string name=key.StartsWith("#")?Header(key).Name:FindBook(key).Caption;
 int padding=key.StartsWith("#")?28:68;
 string old;
 if(!titles.ContainsKey(key)||!captions.TryGetValue(key,out old)||old!=name){
 captions[key]=name;
 labelWidths[key]=Math.Max(key.StartsWith("#")?62:126,Math.Min(limit,NameWidth(name)+padding));
 titles[key]=WrapName(name,labelWidths[key]-padding);
 }
 lines=Math.Max(lines,titles[key].Length);
 }
 int height=Math.Max(49,14+lines*Font.Height);
 if(strip.Parent!=null&&strip.Parent.Height!=height)strip.Parent.Height=height;
 }finally{sizing=false;}
 offset=Math.Max(0,Math.Min(offset,shown.Count-1));
 int n=shown.IndexOf(state.Current);
 if(n<0&&Active.book!=null&&GroupOf(state.Current)!=null)n=shown.IndexOf("#"+GroupOf(state.Current).Id);
 if(n>=0){offset=Math.Min(offset,n);while(offset<n&&n>=offset+Capacity)offset++;}
 Shift(0);
 }
 void Shift(int n){
 offset=Math.Max(0,Math.Min(Math.Max(0,shown.Count-1),offset+n));
 if(offset+Capacity>=shown.Count)while(offset>0&&LeftOf(shown.Count)+Slot(offset-1)<=strip.Width)offset--;
 strip.Invalidate();
 }
 int IndexAt(int x){
 if(x<0||x>=strip.Width)return -1;
 int end=Math.Min(shown.Count,offset+Capacity);
 for(int i=offset;i<end;i++){x-=Slot(i);if(x<0)return i;}
 return -1;
 }
 int Relative(int x){int i=IndexAt(x);return i<0?0:x-LeftOf(i);}
 int SpanAt(int x){int i=IndexAt(x);return i<0?tabWidth:Slot(i);}
 readonly Timer motion=new Timer{Interval=15};
 readonly Dictionary<string,int> previous=new Dictionary<string,int>();
 int started,mouseX,grab;
 bool overX;
 void Remember(){
 previous.Clear();int end=Math.Min(shown.Count,offset+Capacity);
 for(int i=offset;i<end;i++)previous[shown[i]]=LeftOf(i);
 if(moving&&pressed!=null)previous[pressed]=mouseX-grab;
 }
 void Ease(){started=Environment.TickCount;motion.Start();strip.Invalidate();}
 internal static void Round(Graphics a,Rectangle r,Color c,int d){
 using(var path=new System.Drawing.Drawing2D.GraphicsPath())
 using(var brush=new SolidBrush(c)){
 path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
 path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
 path.CloseFigure();a.FillPath(brush,path);}
 }
 readonly Font icons=new Font("Segoe MDL2 Assets",16,GraphicsUnit.Pixel);
 readonly Font bold=new Font("Segoe UI Semibold",14,GraphicsUnit.Pixel);
 void Glyph(Graphics a,string glyph,int x,Color c){
 TextRenderer.DrawText(a,glyph,icons,new Rectangle(x,1,26,strip.Height),c,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
 }
 void DrawName(Graphics a,string key,int x,int width,Color color,bool centered){
 var lines=titles[key];int y=3+(strip.Height-lines.Length*Font.Height)/2;
 foreach(string line in lines){
 TextRenderer.DrawText(a,line,Font,new Rectangle(x,y,width,Font.Height),color,tabFlags|(centered?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
 y+=Font.Height;
 }}
 void DrawStrip(object sender,PaintEventArgs e){
 var a=e.Graphics;a.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 int end=Math.Min(shown.Count,offset+Capacity);
 float t=motion.Enabled?Math.Min(1,Math.Max(0,(Environment.TickCount-started)/95f)):1;
 float decay=(1-t)*(1-t)*(1-t);
 for(int i=offset;i<end;i++){
 int x=LeftOf(i),w=Slot(i),old;
 string key=shown[i];var head=Header(key);var g=head??GroupOf(key);
 if(motion.Enabled){
 if(previous.TryGetValue(key,out old))x+=(int)((old-x)*decay);
 else if(g!=null&&previous.TryGetValue("#"+g.Id,out old))x+=(int)((old-x)*decay);
 }
 var tint=g==null?accent:Tint(g);
 bool current=key==state.Current;
 if(moving&&key==pressed)continue;
 if(head!=null){
 int th=Math.Max(25,titles[key].Length*Font.Height+6);
 var tag=new Rectangle(x+5,3+(strip.Height-th)/2,w-10,th);Round(a,tag,tint,9);
 DrawName(a,key,x+8,w-16,Color.Black,true);
 }else{
 var r=new Rectangle(x+1,6,w-2,strip.Height-2);
 if(current||hover==i)Round(a,r,current?Color.FromArgb(50,50,50):Color.FromArgb(32,32,32),16);
 else using(var p=new Pen(Color.FromArgb(68,68,68)))a.DrawLine(p,x+w-1,15,x+w-1,strip.Height-13);
 if(FindBook(key).IsList)Glyph(a,"\uE73A",x+3,accent);
 else Glyph(a,"\uEA90",x+3,Color.FromArgb(255,114,112));
 DrawName(a,key,x+30,w-61,current?Color.White:ForeColor,false);
 int cx=x+w-16,cy=strip.Height/2+2;
 if(hover==i&&overX&&!moving)Round(a,new Rectangle(cx-11,cy-11,22,22),Color.FromArgb(81,81,81),10);
 using(var pen=new Pen(Color.WhiteSmoke,1.35f)){a.DrawLine(pen,cx-4,cy-4,cx+4,cy+4);a.DrawLine(pen,cx-4,cy+4,cx+4,cy-4);}
 }
 if(g!=null)using(var p=new Pen(tint,2))a.DrawLine(p,x,5,x+w,5);
 if(moving&&i==drop&&key!=pressed){
 if(zone==0){using(var p=new Pen(g==null?palette[state.Groups.Count%palette.Length]:tint,2))a.DrawRectangle(p,x+1,4,w-2,strip.Height-7);}
 else using(var p=new Pen(accent,3)){int edge=x+(zone<0?2:w-3);a.DrawLine(p,edge,6,edge,strip.Height-3);}
 }
 }
 if(moving&&pressed!=null){
 var g=Header(pressed);

 var ghost=new Rectangle(Math.Max(0,Math.Min(strip.Width-heldWidth,mouseX-grab)),5,heldWidth-2,strip.Height-7);
 Round(a,ghost,Color.FromArgb(53,53,53),13);
 if(g==null)Glyph(a,"\uEA90",ghost.X+3,Color.Salmon);
 var text=ghost;text.Inflate(-6,0);if(g==null){text.X+=24;text.Width-=24;}
 DrawName(a,pressed,text.Left,text.Width,Color.White,g!=null);
 if(!detach&&drop>=0&&drop<shown.Count){
 var dest=Header(shown[drop])??GroupOf(shown[drop]);
 if(zone==0||dest!=null&&dest==GroupOf(pressed)){
 using(var p=new Pen(dest==null?palette[state.Groups.Count%palette.Length]:Tint(dest),2))a.DrawRectangle(p,ghost);
 }}
 }
 }
 void MoveTab(string id,string target,int edge){
 if(target==id||!state.Tabs.Contains(id))return;
 TrackMove("tab move",()=>MoveTabCore(id,target,edge),GroupOf(id),Header(target)??GroupOf(target));
 }
 void MoveTabCore(string id,string target,int edge){
 var header=Header(target);var g=header??GroupOf(target);
 if(edge==0&&g==null&&target!=null){
 int n=1;while(state.Groups.Exists(v=>v.Name=="Group "+n))n++;
 g=new Subject{Name="Group "+n};state.Groups.Add(g);Assign(target,g);
 }
 state.Tabs.Remove(id);
 int at=target==null?state.Tabs.Count:header!=null?state.Tabs.FindIndex(k=>GroupOf(k)==g):state.Tabs.IndexOf(target);
 if(at<0)at=state.Tabs.Count;
 else if(edge>=0&&header==null&&target!=null)at++;
 if(edge!=0&&header==null&&g!=null&&GroupOf(id)!=g){
 if((at==0||GroupOf(state.Tabs[at-1])!=g)||(at==state.Tabs.Count||GroupOf(state.Tabs[at])!=g))g=null;
 }
 if(header!=null&&edge<0)g=null;
 Assign(id,g);state.Tabs.Insert(at,id);
 if(g!=null){g.Folded=false;SyncFromStrip(g);}
 Bars();Later();
 }
 void TabMenu(string id){
 ShowOptions(strip,m=>{
 if(id!=state.Current&&!(FindBook(id).IsList&&Active.book!=null&&Active.book.IsList))Item(m,"Open side by side",()=>StartSplit(id));
 else Item(m,SplitOn?"Exit split view":"Split view...",ChooseSplit);
 Item(m,"Move left    Ctrl+Shift+PgUp",()=>Nudge(id,-1));
 Item(m,"Move right    Ctrl+Shift+PgDn",()=>Nudge(id,1));
 Item(m,"Move out of group",()=>TrackMove("ungroup tab",()=>{Assign(id,null);Bars();Persist();},GroupOf(id)));
 foreach(var g in state.Groups)Item(m,"Move to "+g.Name,()=>MoveTab(id,"#"+g.Id,0));
 Item(m,"Group all tabs",()=>NewSubject(true));
 Item(m,"Close other tabs",()=>CloseTabs(state.Tabs.Where(x=>x!=id).ToArray()));
 Item(m,"Close tab",()=>CloseTabs(new[]{id}));
 ReopenItem(m);
 });}
 void MoveGroup(Subject group,string target,bool after){
 var dest=Header(target)??GroupOf(target);
 if(dest==group)return;
 TrackMove("group move",()=>{
 var block=state.Tabs.Where(x=>GroupOf(x)==group).ToList();
 state.Tabs.RemoveAll(x=>block.Contains(x));
 int at=target==null?state.Tabs.Count:dest==null?state.Tabs.IndexOf(target)+(after?1:0):
 after?state.Tabs.FindLastIndex(x=>GroupOf(x)==dest)+1:state.Tabs.FindIndex(x=>GroupOf(x)==dest);
 state.Tabs.InsertRange(Math.Max(0,at),block);Bars();Later();
 });
 }
 void InitStrip(){
 motion.Tick+=delegate{if(Environment.TickCount-started>=95){motion.Stop();previous.Clear();}strip.Invalidate();};
 strip.Paint+=DrawStrip;strip.Resize+=delegate{FitStrip();};
 strip.MouseWheel+=(s,e)=>Shift(-Math.Sign(e.Delta));
 strip.MouseLeave+=delegate{hover=-1;strip.Invalidate();};
 slide.Tick+=delegate{int x=strip.PointToClient(Cursor.Position).X;Shift(x<24?-1:1);Target(x);};
 strip.MouseDown+=(s,e)=>{
 int i=IndexAt(e.X);if(i<0){if(e.Button==MouseButtons.Right)ShowOptions(strip,ReopenItem);else MoveWindowBar(e);return;}
 string id=shown[i];var g=Header(id);
 if(e.Button==MouseButtons.Right){if(g==null)TabMenu(id);else Rename(g);return;}
 if(e.Button==MouseButtons.Middle){if(g==null)CloseTabs(new[]{id});return;}
 if(e.Button!=MouseButtons.Left)return;
 insertOnly=(ModifierKeys&Keys.Shift)!=0;motion.Stop();origin=e.Location;heldWidth=Slot(i);grab=Relative(e.X);pressed=id;closeHit=g==null&&grab>=Slot(i)-29;strip.Capture=true;
 };
 strip.MouseMove+=(s,e)=>{
 if(pressed!=null&&!closeHit&&(moving||Math.Abs(e.X-origin.X)>3||Math.Abs(e.Y-origin.Y)>3)){
 if(!moving){moving=true;tip.SetToolTip(strip,null);strip.Cursor=Cursors.Hand;}
 slide.Enabled=e.X<24||e.X>strip.Width-24;Target(e.X);return;}
 int i=IndexAt(e.X);bool h=i>=0&&Relative(e.X)>=Slot(i)-29;if(i==hover&&overX==h)return;overX=h;hover=i;strip.Invalidate();
 tip.SetToolTip(strip,i<0?null:Header(shown[i])!=null?"Click to fold, drag to move, or right-click to rename.":(FindBook(shown[i]).FileName??FindBook(shown[i]).Title)+"\nShift + drag to reorder. Drag onto another tab to group.");
 };
 strip.MouseUp+=(s,e)=>{
 string id=pressed;bool drag=moving;int i=IndexAt(e.X);
 if(id==null)return;if(drag)Target(e.X);int hit=drop;Remember();CancelMove();if(drag)Ease();
 var header=Header(id);
 if(header!=null){
 if(drag){if(strip.ClientRectangle.Contains(e.Location))MoveGroup(header,i<0?null:shown[i],Relative(e.X)>=SpanAt(e.X)/2);}
 else if(i>=0&&shown[i]==id){header.Folded=!header.Folded;ArrangeTabs();Ease();Persist();}
 return;}
 if(drag){
 var pt=side.PointToClient(strip.PointToScreen(e.Location));
 var c=side.GetChildAtPoint(pt);
 if(side.Visible&&c!=null&&c.Tag is Subject)MoveTab(id,"#"+((Subject)c.Tag).Id,0);
 else if(e.Y>=strip.Height&&e.Y<strip.Height+tools.Height&&GroupOf(id)!=null)MoveTab(id,null,1);
 else if(e.Y>=-12&&e.Y<strip.Height){
 if(detach)DetachTab(id,zone);
 else if(hit<0&&GroupOf(id)!=null)DetachTab(id,1);
 else MoveTab(id,hit<0?null:shown[hit],zone);
 }
 }else if(i>=0&&shown[i]==id){if(closeHit){if(Relative(e.X)>=Slot(i)-29)CloseTabs(new[]{id});}else Switch(id);}
 };
 strip.MouseCaptureChanged+=delegate{if(!strip.Capture)CancelMove();};
 }
 bool insertOnly;
 void Nudge(string id,int step){
 int at=state.Tabs.IndexOf(id),next=at+step;
 if(at<0||next<0||next>=state.Tabs.Count)return;
 var target=state.Tabs[next];var g=GroupOf(target);
 // Cross a different group as a block, keeping its members together.
 if(g!=null&&g!=GroupOf(id))target=step<0?state.Tabs.First(x=>GroupOf(x)==g):state.Tabs.Last(x=>GroupOf(x)==g);
 Remember();MoveTab(id,target,step);Ease();
 }
 bool detach;
 int heldWidth;
 void Target(int x){
 mouseX=x;detach=false;
 var label=Header(pressed);
 int center=x-grab+heldWidth/2;
 drop=IndexAt(center);zone=1;
 if(label!=null||insertOnly||(ModifierKeys&Keys.Shift)!=0){
 drop=IndexAt(x);
 if(drop>=0)zone=x-LeftOf(drop)<Slot(drop)/2?-1:1;
 strip.Invalidate();return;
 }
 int home=shown.IndexOf(pressed);
 var source=GroupOf(pressed);
 if(home<0){CancelMove();return;}
 int delta=center-(LeftOf(home)+heldWidth/2);
 if(drop==home){
 int dir=Math.Sign(delta),adj=home+dir;
 // A short outward pull breaks the group outline before the next tab is reached.
 if(source!=null&&Math.Abs(delta)>=18&&(dir>0||home==0||Header(shown[home-1])==source)){
 detach=true;zone=dir;
 }
 if(adj>=offset&&adj<Math.Min(shown.Count,offset+Capacity)&&dir!=0&&
 Math.Abs(delta)>=Math.Max(26,Math.Min(heldWidth,Slot(adj))*(source==null?32:45)/100)&&
 GroupOf(shown[adj])!=source&&Header(shown[adj])!=source){
 drop=adj;zone=0;detach=false;
 }else if(source==null&&adj>=offset&&adj<Math.Min(shown.Count,offset+Capacity)&&dir!=0&&Math.Abs(delta)>=heldWidth*.32){
 drop=adj;zone=0;
 }
 }else if(drop>=0){
 int w=Slot(drop),position=center-LeftOf(drop);
 var other=Header(shown[drop])??GroupOf(shown[drop]);
 if(source!=null&&other==source)zone=position<w/2?-1:1;
 else if(Header(shown[drop])!=null)zone=0;
 else zone=position<w*.12?-1:position>w*.88?1:0;
 }else if(center<0){drop=0;zone=-1;}
 strip.Invalidate();
 }
 void DetachTab(string id,int dir){
 var g=GroupOf(id);if(g==null)return;
 TrackMove("ungroup tab",()=>{
 int pos=dir>0?state.Tabs.FindLastIndex(k=>GroupOf(k)==g):state.Tabs.FindIndex(k=>GroupOf(k)==g);
 state.Tabs.Remove(id);Assign(id,null);state.Tabs.Insert(Math.Max(0,pos),id);
 Bars();Later();
 },g);
 }
 void CancelMove(){slide.Stop();pressed=null;moving=false;drop=-1;strip.Cursor=Cursors.Hand;strip.Invalidate();}
 void Rename(Subject g){string name=Ask("Rename group",g.Name);if(name!=""){g.Name=name;Bars();Persist();}}
 Button IconButton(string glyph,string label,Action click){
 var b=Btn(glyph,40,click);b.AccessibleName=label;b.Font=icons;tip.SetToolTip(b,label);return b;
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool ReleaseCapture();
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
 void ToggleWindow(){
 MaximizedBounds=Screen.FromControl(this).WorkingArea;
 WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool DragDetect(IntPtr hwnd,Point point);
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);
 void MoveWindowBar(MouseEventArgs e){
 if(e.Button!=MouseButtons.Left)return;
 if(e.Clicks==2){ToggleWindow();return;}
 if(WindowState==FormWindowState.Maximized){
 var pt=Cursor.Position;float fraction=PointToClient(pt).X/(float)Width;
 if(!DragDetect(Handle,pt))return;
 WindowState=FormWindowState.Normal;Location=new Point(Cursor.Position.X-(int)(fraction*Width),Cursor.Position.Y-20);
 }
 ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);
 }
 protected override CreateParams CreateParams{
 get{
 var cp=base.CreateParams;
 // Keep native taskbar minimize support with the custom title bar.
 const int WS_MINIMIZEBOX=0x20000,WS_SYSMENU=0x80000;
 if(FormBorderStyle==FormBorderStyle.None)cp.Style|=WS_MINIMIZEBOX|WS_SYSMENU;
 return cp;
 }}
 protected override void WndProc(ref Message m){
 base.WndProc(ref m);
 if(m.Msg!=0x84||WindowState!=FormWindowState.Normal)return;
 var p=PointToClient(Cursor.Position);
 int x=p.X<5?-1:p.X>=Width-5?1:0,y=p.Y<5?-1:p.Y>=Height-5?1:0;
 if(x!=0||y!=0)m.Result=(IntPtr)(y<0?13+x:y>0?16+x:x<0?10:11);
 }
 void Caption(Panel top){
 var min=IconButton("\uE921","Minimize",()=>WindowState=FormWindowState.Minimized);
 var max=IconButton("\uE922","Maximize or restore",ToggleWindow);
 var exit=IconButton("\uE8BB","Close Folio",Close);
 foreach(var b in new[]{min,max,exit}){b.Width=46;b.Height=46;b.BackColor=Color.Black;top.Controls.Add(b);}
 exit.FlatAppearance.MouseOverBackColor=Color.FromArgb(196,43,28);
 Action align=()=>{min.Left=top.Width-138;max.Left=top.Width-92;exit.Left=top.Width-46;};
 top.Resize+=delegate{align();};align();
 Resize+=delegate{max.Text=WindowState==FormWindowState.Maximized?"\uE923":"\uE922";Padding=WindowState==FormWindowState.Normal?new Padding(5):Padding.Empty;};
 top.MouseDown+=(s,e)=>MoveWindowBar(e);
 }
 void InitChrome(){
 var top=new Panel{Dock=DockStyle.Top,Height=49,BackColor=dark};
 var menu=IconButton("\uE700","Show or hide subjects",()=>{
 bool show=!side.Visible;
 if(show&&noteDock.Visible&&ClientSize.Width-Padding.Horizontal<side.Width+567){
 if(!FlushNotes())return;
 ShowDock(false);
 }
 side.Visible=state.Sidebar=show;Later();
 });
 var add=IconButton("\uE710","Open PDFs or images  (Ctrl+O)",()=>Pick(null));
 var prev=IconButton("\uE76B","Scroll tabs left",()=>Shift(-1));
 var next=IconButton("\uE76C","Scroll tabs right",()=>Shift(1));
 Button list=null;list=IconButton("\uE70D","All open tabs",()=>ShowOptions(list,m=>{
 ReopenItem(m);
 Item(m,"Group all tabs",()=>NewSubject(true));
 foreach(string id in state.Tabs)Item(m,FindBook(id).Caption.Replace("&","&&"),()=>Switch(id));}));
 splitButton=Btn("Split",68,ChooseSplit);splitButton.Top=5;splitButton.BackColor=Color.FromArgb(38,38,38);splitButton.ForeColor=accent;
 tip.SetToolTip(splitButton,"Read two files side by side  (Ctrl+Shift+S)");
 notesButton=Btn("Notes",72,ToggleNotes);notesButton.Top=5;notesButton.ForeColor=accent;notesButton.BackColor=splitButton.BackColor;
 tip.SetToolTip(notesButton,"Notes and to-do lists  (Ctrl+N)");
 top.Controls.AddRange(new Control[]{strip,menu,add,prev,next,list,splitButton,notesButton});
 foreach(Button b in new[]{menu,add,prev,next,list}){b.BackColor=dark;b.Top=5;}
 top.Resize+=delegate{menu.Left=5;prev.Left=47;next.Left=top.Width-429;add.Left=top.Width-389;list.Left=top.Width-349;splitButton.Left=top.Width-307;notesButton.Left=top.Width-233;strip.SetBounds(90,0,Math.Max(1,top.Width-522),top.Height);};
 Caption(top);InitStrip();
 side.Dock=DockStyle.Left;side.Width=266;side.BackColor=Color.FromArgb(21,21,21);side.Padding=new Padding(10,12,0,0);side.AutoScroll=true;side.Visible=state.Sidebar;
 tools.Dock=DockStyle.Top;tools.Height=54;tools.BackColor=bar;tools.WrapContents=false;
 
 panes=new SplitContainer{Dock=DockStyle.Fill,Panel2Collapsed=true,SplitterWidth=6,BackColor=Color.FromArgb(64,68,73),TabStop=false};
 AttachReader(panes.Panel1);
 reopenButton=Btn("Reopen closed tab     Ctrl+Shift+T",242,ReopenClosed);
 reopenButton.BackColor=select;reopenButton.ForeColor=Color.White;reopenButton.Visible=false;
 canvas.Controls.Add(reopenButton);
 canvas.Resize+=delegate{
 reopenButton.Width=Math.Min(242,Math.Max(1,canvas.Width-16));
 reopenButton.Text=reopenButton.Width<232?"Reopen tab":"Reopen closed tab     Ctrl+Shift+T";
 reopenButton.Location=new Point((canvas.Width-reopenButton.Width)/2,Math.Max(0,canvas.Height-58));
 };
 reopenTimer.Tick+=delegate{reopenTimer.Stop();reopenButton.Hide();};
 FormClosed+=delegate{reopenTimer.Dispose();};
 Controls.AddRange(new Control[]{panes,noteDivider,noteDock,side,tools,top});
 side.VisibleChanged+=delegate{FitNotes();};
 Resize+=delegate{FitNotes();};
 panes.Panel1MinSize=140;panes.Panel2MinSize=140;
 var open=Tool("Open file",100,()=>Pick(null));open.ForeColor=accent;open.Font=bold;
 string[] labels={"Hand","Pen","Highlight","Erase","Text","Select"};
 string[] glyphs={"\uE7C9","\uED63","\uE7E6","\uE75C","\uE8D2","Select"};
 foreach(int i in new[]{0,SelectMode,1,2,3,4}){
 int j=i;modes[i]=Tool(labels[i],i==2?100:76,()=>{
 if(j==mode&&colour.Enabled)ShowInkOptions(modes[j]);else SetMode(j);
 });
 string help=i==SelectMode?"Select PDF text (S)  ·  Drag or double-click, then Ctrl+C":i==2?"Highlight · Hold Shift for a straight line":i==4?"Add text to the page":labels[i];
 modes[i].AccessibleName=labels[i];tip.SetToolTip(modes[i],help);
 }
 colour=Tool("",36,()=>ShowInkOptions(colour));
 colour.AccessibleName="Ink colour and thickness";tip.SetToolTip(colour,colour.AccessibleName);
 size=Tool("Size",64,()=>{
 if(mode==SelectMode){Active.CopySelection();return;}
 ShowInkOptions(size);
 });
 undoButton=IconButton("\uE7A7","Undo  (Ctrl+Z)",()=>Active.StepHistory(false));
 redoButton=IconButton("\uE7A6","Redo  (Ctrl+Y or Ctrl+Shift+Z)",()=>Active.StepHistory(true));
 undoButton.Enabled=redoButton.Enabled=false;
 tools.Controls.AddRange(new Control[]{undoButton,redoButton});
 var back=IconButton("\uE70E","Previous page",()=>Active.StepPage(-1));
 var forward=IconButton("\uE70D","Next page",()=>Active.StepPage(1));
 var minus=IconButton("\uE738","Zoom out",()=>Active.ZoomBy(1/1.15f));
 var plus=IconButton("\uE710","Zoom in",()=>Active.ZoomBy(1.15f));
 zoom=Btn("100%",70,()=>Active.ZoomBy(0));zoom.Font=bold;tip.SetToolTip(zoom,"Reset zoom  (Ctrl+0)");
 layout=Btn("1 page",88,()=>Active.ToggleLayout());
 rotateLeft=IconButton("\u21BA","Rotate left 90°  (Ctrl+Shift+R)",()=>Active.Turn(-1));
 rotateRight=IconButton("\u21BB","Rotate right 90°  (Ctrl+R)",()=>Active.Turn(1));
 rotateLeft.Font=rotateRight.Font=new Font("Segoe UI Symbol",23,GraphicsUnit.Pixel);
 tip.SetToolTip(layout,"Current layout. Click to switch between one and two pages.");
 layout.BackColor=Color.FromArgb(36,36,36);
 page.Width=52;page.Font=bold;page.BackColor=Color.FromArgb(43,43,43);page.ForeColor=Color.White;page.BorderStyle=BorderStyle.FixedSingle;page.TextAlign=HorizontalAlignment.Center;page.AccessibleName="Page number";
 page.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){int n;Active.canvas.Focus();if(int.TryParse(page.Text,out n))Active.Jump(n-1);else Active.RefreshView();e.SuppressKeyPress=true;}};
 total.Width=66;total.Height=40;total.TextAlign=ContentAlignment.MiddleLeft;
 var line=new Label{Width=1,Height=26,BackColor=Color.FromArgb(85,90,99)};
 var theme=IconButton("\uE790","Switch between charcoal and black backgrounds",()=>{state.DeepBlack=!state.DeepBlack;ApplySurface();if(partner!=null)partner.ApplySurface();Later();});
 var nav=new Control[]{line,minus,zoom,plus,back,page,total,forward,layout,rotateLeft,rotateRight,theme};
 tools.Controls.AddRange(nav);
 page.Margin=new Padding(3,10,3,0);line.Margin=new Padding(8,8,8,0);
 total.Margin=new Padding(2);total.Width=56;page.Width=48;
 status.Visible=false;
 EventHandler fitTools=delegate{
 tools.SuspendLayout();
 bool compact=tools.Width<1330,tight=tools.Width<1160;
 open.Visible=!tight;open.Width=86;rotateLeft.Width=rotateRight.Width=tight?27:36;
 for(int i=0;i<modes.Length;i++){
 bool symbol=compact&&i!=SelectMode;
 modes[i].Width=symbol?(tight?28:40):i==2?96:compact?55:68;
 modes[i].Text=symbol?glyphs[i]:labels[i];modes[i].Font=symbol?icons:Font;
 }
 foreach(Control b in tools.Controls)if(b is Button&&b.Font==icons&&!modes.Contains(b as Button))b.Width=tight?24:38;
 line.Visible=!tight;layout.Width=tight?64:78;zoom.Width=tight?52:66;
 colour.Width=tight?30:36;size.Width=tight?49:64;
 page.Width=tight?40:48;total.Width=tight?46:60;
 foreach(Control b in tools.Controls)if(b is Button)b.Margin=new Padding(tight?0:2,2,tight?0:2,2);
 int used=tools.Controls.Cast<Control>().Where(c=>c.Visible).Sum(c=>c.Width+c.Margin.Horizontal);
 tools.Padding=new Padding(Math.Max(0,(tools.Width-used)/2),5,0,0);
 tools.ResumeLayout();
 };
 tools.Resize+=fitTools;Shown+=fitTools;fitTools(null,null);
 ApplySurface();
 }
 // A second reader owns only its page controls, PDF engine and annotation history.
 Folio host,partner,selected;
 Folio Root{get{return host??this;}}
 Folio Active{get{return Root.selected??Root;}}
 SplitContainer panes;
 Button splitButton;
 Label paneTitle;
 bool SplitOn{get{return panes!=null&&!panes.Panel2Collapsed;}}
 Folio(Folio parent){
 host=parent;state=host.state;Font=host.Font;colors=host.colors;sizes=host.sizes;
 canvas.Dock=DockStyle.Fill;ApplySurface();SetMode(host.mode);
 }
 void AttachReader(Panel panel){
 paneTitle=new Label{Dock=DockStyle.Top,Height=33,Padding=new Padding(10,0,8,0),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,Cursor=Cursors.Hand,Visible=false};
 panel.Controls.AddRange(new Control[]{canvas,rail,paneTitle});
 paneTitle.Click+=delegate{Root.ActivatePane(this);canvas.Focus();};
 canvas.MouseDown+=(s,e)=>Root.ActivatePane(this);
 rail.MouseDown+=(s,e)=>Root.ActivatePane(this);
 }
 void UpdateTitle(){
 if(paneTitle==null)return;
 paneTitle.Visible=Root.SplitOn;
 paneTitle.Text=book==null?"":book.Caption;
 paneTitle.BackColor=Active==this?Root.select:Color.FromArgb(31,31,31);
 paneTitle.ForeColor=Active==this?Color.White:Color.Silver;
 Root.tip.SetToolTip(paneTitle,book==null?null:book.FileName);
 }
 void ActivatePane(Folio view){
 if(view==null||view.book==null||view==Active)return;
 Active.Finish();selected=view;state.Current=view.book.Id;view.canvas.Focus();
 Text=view.book.Title+"  -  Folio";
 UpdateTitle();partner.UpdateTitle();view.UpdateToolbar();Bars();Later();
 }
 void UpdateToolbar(){
 if(Active!=this||Root.zoom==null)return;
 UpdateHistoryButtons();UpdateCopy();
 var ui=Root;
 ui.rotateLeft.Enabled=ui.rotateRight.Enabled=engine!=null;
 ui.layout.Enabled=engine!=null&&count>1;
 ui.zoom.Text=engine==null?"100%":(int)Math.Round(book.Zoom*100)+"%";
 ui.layout.Text=book!=null&&book.Cols==2?"2 pages":"1 page";
 if(!ui.page.Focused)ui.page.Text=engine==null?"":(book.Page+1).ToString();
 ui.total.Text="/ "+count;ui.status.Text=engine==null?message:book.Title;
 }
 void ChooseSplit(){
 if(SplitOn){EndSplit(state.Current);return;}
 if(book==null){Pick(null);return;}
 ShowOptions(splitButton,m=>{
 Item(m,"Browse for another file...",BrowseSecond);
 foreach(string id in state.Tabs)if(id!=book.Id&&(!book.IsList||!FindBook(id).IsList)){
 var b=FindBook(id);Item(m,b.Caption.Replace("&","&&"),()=>StartSplit(id));
 m.Items[m.Items.Count-1].ToolTipText=b.FileName;
 }
 });
 }
 void BrowseSecond(){
 using(var d=new OpenFileDialog{Filter=FileFilter,Title="Open beside current file"}){
 if(d.ShowDialog(this)!=DialogResult.OK)return;
 var b=state.Books.Find(x=>String.Equals(x.FileName,d.FileName,StringComparison.OrdinalIgnoreCase));
 if(b==null){b=new Book{FileName=d.FileName};state.Books.Add(b);}
 if(b==Active.book){MessageBox.Show(this,"Choose a different file for the other pane.","Folio");return;}
 StartSplit(b.Id);
 }}
 void StartSplit(string id){
 if(FindBook(id)==null||id==state.Current)return;
 if(!state.Tabs.Contains(id))state.Tabs.Add(id);
 if(Active.book!=null&&Active.book.IsList&&FindBook(id).IsList){Switch(id);return;}
 if(book==null){Switch(id);return;}
 if(partner==null){partner=new Folio(this);partner.AttachReader(panes.Panel2);partner.WireReader();}
 if(!SplitOn){
 tools.Visible=true;panes.Panel2Collapsed=false;panes.SplitterDistance=Math.Max(1,(panes.ClientSize.Width-panes.SplitterWidth)/2);
 splitButton.Text="Unsplit";splitButton.BackColor=select;
 tip.SetToolTip(splitButton,"Return to the focused file  (Ctrl+Shift+S)");
 }
 var other=Active==this?partner:this;
 if(other.book==null||other.book.Id!=id)other.LoadDocument(id);
 UpdateTitle();partner.UpdateTitle();Bars();Later();
 }
 void EndSplit(string keep){
 if(!SplitOn)return;
 selected=null;partner.Finish();partner.LoadDocument(null);panes.Panel2Collapsed=true;
 splitButton.Text="Split";splitButton.BackColor=Color.FromArgb(38,38,38);
 tip.SetToolTip(splitButton,"Read two files side by side  (Ctrl+Shift+S)");
 UpdateTitle();Switch(keep);UpdateToolbar();canvas.Focus();
 }
 void Switch(string id){
 if(SplitOn&&taskView!=null&&id!=null&&FindBook(id)!=null&&FindBook(id).IsList)ActivatePane(taskView);
 if(SplitOn&&id!=null){
 if(book!=null&&book.Id==id){ActivatePane(this);Bars();return;}
 if(partner.book!=null&&partner.book.Id==id){ActivatePane(partner);Bars();return;}
 }
 Active.LoadDocument(id);
 }
 void ToggleLayout(){
 if(engine==null||count<=1)return;
 book.Cols=3-book.Cols;if(book.Cols==2){book.Page-=book.Page%2;book.Offset=0;}book.Pan=0;RefreshView();
 }
 void StepPage(int delta){if(book!=null&&book.Page+delta*book.Cols<count)Jump(book.Page+delta*book.Cols);}
 async void LoadDocument(string id){
 if(id!=null&&GroupOf(id)!=null&&(id!=state.Current||book!=null))GroupOf(id).Folded=false;
 if(engine!=null&&book!=null&&id==book.Id&&state.Books.Contains(book)){
 if(Active==this){state.Current=id;Root.Text=book.Title+"  -  Folio";UpdateToolbar();}
 Root.Bars();Root.Persist();return;}
 if(Root.taskView==this){
 Root.CurrentList.Scroll=Root.taskOffset;
 if(id==null||FindBook(id)==null||!FindBook(id).IsList)Root.ReturnTasksToNotes();
 }
 Finish();int token=++version;if(Active==this)state.Current=id;book=FindBook(id);
 ReleaseText();ClearTiles();count=0;
 var old=engine;engine=null;
 if(old!=null){Retire(old);GC.Collect();}
 message=book==null?"":"Opening…";UpdateTitle();if(Active==this)Root.Text=book==null?"Folio":book.Title+"  —  Folio";
 if(book!=null&&book.IsList){message="";Root.ShowTaskPage(this,book);}
 Root.Bars();Root.Persist();RefreshView();if(book==null||book.IsList)return;
 var next=new Engine();
 try{
 await next.Open(book.FileName);
 if(token!=version){next.Release();return;}
 count=next.Count;if(count==0)throw new Exception("No pages.");
 engine=next;message="";RefreshView();
 }catch(Exception ex){next.Release();if(token==version){message="Unable to open file.   "+ex.Message;canvas.Invalidate();}}
 }
 async void Retire(Engine e){while(runningEngine==e)await Task.Delay(25);e.Release();}

 int PageWidth{get{
 if(engine!=null&&engine.IsImage){
 double r=engine.Ratio(0);
 double fit=Math.Min(canvas.Width-36,(canvas.Height-28)*(Sideways?r:1/r));
 return Math.Max(1,(int)(fit*book.Zoom));
 }
 return Math.Max(90,(int)(Math.Min(980,(canvas.Width-36)/book.Cols)*book.Zoom));}}
 Dictionary<int,double> ratio=new Dictionary<int,double>();
 int HeightOf(int i){
 if(i>=count)return 0;
 double r;
 if(!ratio.TryGetValue(i,out r))ratio[i]=r=engine.Ratio(i);
 return Math.Max(1,(int)(PageWidth*(Sideways?1/r:r)));
 }
 int Row(int i){return 14+Math.Max(HeightOf(i),book.Cols==2?HeightOf(i+1):0);}
 int Overflow{get{return Math.Max(0,(PageWidth+12)*book.Cols-canvas.Width+12);}}
 void ClearTiles(){foreach(var t in tiles)if(t.Image!=null)t.Image.Dispose();tiles.Clear();ratio.Clear();}
 string Key(int i){return book.Id+"-"+i;}
 void RefreshView(){
 if(Root.zoom==null||canvas.Width<10||canvas.Height<10)return;
 if(engine==null){UpdateToolbar();rail.Visible=false;canvas.Invalidate();return;}
 if(count==1)book.Cols=1;
 book.Page=Math.Max(0,Math.Min(count-1,book.Page));
 book.Pan=Math.Max(-.5f,Math.Min(.5f,book.Pan));
 rail.Visible=true;rail.Invalidate();PreviewMarker(new Point(-100000,-100000));
 int w=PageWidth,cols=book.Cols,left=(canvas.Width-cols*(w+12)+12)/2-(int)(book.Pan*Overflow);
 int y=14-(int)(book.Offset*Row(book.Page));
 if(engine.IsImage){
 int h=HeightOf(0);
 y=h+28<=canvas.Height?(canvas.Height-h)/2:Math.Max(y,canvas.Height-h-14);
 book.Offset=Math.Max(0,14-y)/(float)Row(0);
 }
 var visible=new List<Tile>();
 for(int i=book.Page;i<count&&y<canvas.Height&&visible.Count<8;i+=cols){
 for(int j=0;j<cols&&i+j<count;j++){
 int n=i+j,h=HeightOf(n);if(y+h<0)continue;
 Tile t=tiles.Find(v=>v.Index==n);
 if(t==null){
 List<Mark> ink;
 if(book.History==null||!book.History.Pages.TryGetValue(n,out ink))ink=Read<List<Mark>>(Key(n));
 t=new Tile{Index=n,Ink=ink};
 }
 t.Box=new Rectangle(left+j*(w+12),y,w,h);
 int rw=Sideways?h:w,rh=Sideways?w:h;
 t.W=Math.Max(1,Math.Min(Math.Min(rw,2450),(int)Math.Sqrt(2100000.0*rw/rh)));
 visible.Add(t);
 }
 y+=Row(i);
 }
 foreach(var t in tiles)if(!visible.Contains(t)&&t.Image!=null)t.Image.Dispose();
 tiles=visible;
 UpdateToolbar();
 canvas.Invalidate();Later();Pump();RefreshText();
 }
 async void Pump(){
 if(rendering)return;
 rendering=true;
 try{
 while(engine!=null){
 Tile t=tiles.Find(x=>!x.Failed&&(x.Image==null||(Sideways?x.Image.Height:x.Image.Width)!=x.W));
 if(t==null)break;
 int width=t.W;
 try{
 runningEngine=engine;var b=await engine.Render(t.Index,width);
 if(!tiles.Contains(t)||width!=t.W)b.Dispose();
 else{if(book.Turns!=0)b.RotateFlip((RotateFlipType)book.Turns);if(t.Image!=null)t.Image.Dispose();t.Image=b;canvas.Invalidate();}
 }catch(Exception ex){t.Failed=true;status.Text=ex.Message;canvas.Invalidate();}
 }
 }finally{runningEngine=null;rendering=false;}
 }
 void ScrollBy(float dy){
 if(engine==null||drawing!=null)return;
 int i=book.Page,step=book.Cols;
 float y=book.Offset*Row(i)+dy;
 while(y<0&&i>0){i=Math.Max(0,i-step);y+=Row(i);}
 while(y>=Row(i)&&i+step<count){y-=Row(i);i+=step;}
 if(i+step>=count)y=Math.Min(y,Math.Max(0,Row(i)+14-canvas.Height));
 book.Page=i;book.Offset=Math.Max(0,y/Row(i));RefreshView();
 if(selecting)ExtendSelection(canvas.PointToClient(Cursor.Position));
 }
 void Jump(int n){if(engine==null)return;book.Page=Math.Max(0,Math.Min(count-1,n));book.Page-=book.Page%book.Cols;book.Offset=0;RefreshView();}
 void ZoomBy(float factor){if(engine==null)return;book.Zoom=factor==0?1:Math.Min(4,Math.Max(.3f,book.Zoom*factor));RefreshView();}
 void MarkerTest(){
 using(var src=new Bitmap(120,50))using(var dst=new Bitmap(120,50)){
 using(var a=Graphics.FromImage(src)){a.Clear(Color.White);a.FillRectangle(Brushes.Black,55,0,10,50);}
 using(var a=Graphics.FromImage(dst)){
 a.DrawImageUnscaled(src,0,0);
 var t=new Tile{Image=src,Box=new Rectangle(0,0,120,50)};
 var mark=new Mark{Color=Color.FromArgb(128,colors[2]).ToArgb(),Width=20};
 mark.Points.Add(new PointF(15,25));mark.Points.Add(new PointF(105,25));
 Highlight(a,t,mark,t.Box);}
 var c=dst.GetPixel(16,16);
 if(dst.GetPixel(60,25).R!=0||dst.GetPixel(14,25).B!=255||c.R<250||c.B>140||c.B<115)throw new Exception("Highlight pixels "+c);
 Log("Marker black preserved, flat ends, fill "+c);
 }}
 void SetMode(int m){
 if(mode==SelectMode&&m!=SelectMode)ReleaseText();
 mode=m;if(partner!=null)partner.SetMode(m);if(host==null){
 for(int i=0;i<modes.Length;i++){modes[i].BackColor=i==mode?select:bar;modes[i].ForeColor=i==mode?accent:ForeColor;}
 colour.Enabled=size.Enabled=m!=0&&m!=3&&m!=SelectMode;
 colour.BackColor=colour.Enabled?colors[m]:bar;
 size.Text=m==SelectMode?"Copy":size.Enabled?sizes[m]+" px":"Size";
 size.ForeColor=ForeColor;tip.SetToolTip(size,m==SelectMode?"Copy selected text  (Ctrl+C)":"Annotation size");
 Active.UpdateCopy();}
 canvas.Cursor=m==0?Cursors.Hand:m==4||m==SelectMode?Cursors.IBeam:Cursors.Cross;
 PreviewMarker(new Point(-100000,-100000));RefreshText();
 }
 bool Sideways{get{return book!=null&&(book.Turns&1)!=0;}}
 void Turn(int direction){
 if(engine==null)return;
 Finish();
 book.Turns=(book.Turns+direction+4)%4;book.Pan=0;
 foreach(var t in tiles)if(t.Image!=null)t.Image.RotateFlip(direction>0?RotateFlipType.Rotate90FlipNone:RotateFlipType.Rotate270FlipNone);
 RefreshView();
 }
 // Map the original 1000-unit page coordinates to the current screen orientation.
 System.Drawing.Drawing2D.Matrix PageMatrix(Tile t){
 var r=t.Box;float s=(Sideways?r.Height:r.Width)/1000f;
 switch(book.Turns){
 case 1:return new System.Drawing.Drawing2D.Matrix(0,s,-s,0,r.Right,r.Top);
 case 2:return new System.Drawing.Drawing2D.Matrix(-s,0,0,-s,r.Right,r.Bottom);
 case 3:return new System.Drawing.Drawing2D.Matrix(0,-s,s,0,r.Left,r.Bottom);
 default:return new System.Drawing.Drawing2D.Matrix(s,0,0,s,r.Left,r.Top);
 }}
 PointF Local(Tile t,Point p){
 var pts=new PointF[]{p};using(var m=PageMatrix(t)){m.Invert();m.TransformPoints(pts);}return pts[0];
 }
 Rectangle markerOutline;
 void PreviewMarker(Point p){
 var old=markerOutline;markerOutline=Rectangle.Empty;
 if(mode==2&&drawing==null&&!dragging){
 var t=tiles.Find(x=>x.Box.Contains(p));
 if(t!=null){int h=Math.Max(6,(int)Math.Round(sizes[2]*(Sideways?t.Box.Height:t.Box.Width)/1000f));
 int w=Math.Max(4,h/2);markerOutline=new Rectangle(p.X-w/2,p.Y-h/2,w,h);}
 }
 if(!old.IsEmpty)canvas.Invalidate(Rectangle.Inflate(old,3,3));
 if(!markerOutline.IsEmpty)canvas.Invalidate(Rectangle.Inflate(markerOutline,3,3));
 }
 void ApplySurface(){
 canvas.BackColor=rail.BackColor=state.DeepBlack?Color.FromArgb(12,12,12):Color.FromArgb(51,51,51);
 }
 // Tint only the damaged patch of the page, then stroke with its pixels.
 // A textured pen keeps black text black without widening a clip path on every move.
 static RectangleF MarkBounds(Mark m){
 if(!m.Extent.HasValue){
 var pt=m.Points[0];float l=pt.X,r=l,t=pt.Y,b=t;
 foreach(var p in m.Points){l=Math.Min(l,p.X);r=Math.Max(r,p.X);t=Math.Min(t,p.Y);b=Math.Max(b,p.Y);}
 float d=m.Width/2;
 m.Extent=RectangleF.FromLTRB(l-d,t-d,r+d,b+d);
 }
 return m.Extent.Value;
 }
 static Rectangle PixelBounds(RectangleF area,System.Drawing.Drawing2D.Matrix matrix){
 var corners=new[]{new PointF(area.Left,area.Top),new PointF(area.Right,area.Bottom)};
 matrix.TransformPoints(corners);
 var a=corners[0];var b=corners[1];
 return Rectangle.FromLTRB((int)Math.Floor(Math.Min(a.X,b.X))-3,(int)Math.Floor(Math.Min(a.Y,b.Y))-3,
 (int)Math.Ceiling(Math.Max(a.X,b.X))+3,(int)Math.Ceiling(Math.Max(a.Y,b.Y))+3);
 }
 // Map the invalid rectangle back to source pixels. At high zoom the page can
 // be much larger than the window, even when only a few pixels have changed.
 static void PaintPatch(Graphics g,Tile tile,Rectangle patch,bool local,System.Drawing.Imaging.ImageAttributes attr){
 float sx=(float)tile.Image.Width/tile.Box.Width,sy=(float)tile.Image.Height/tile.Box.Height;
 var dest=local?new Rectangle(Point.Empty,patch.Size):patch;
 g.DrawImage(tile.Image,dest,(patch.X-tile.Box.X)*sx,(patch.Y-tile.Box.Y)*sy,
 patch.Width*sx,patch.Height*sy,GraphicsUnit.Pixel,attr);
 }
 static void Highlight(Graphics a,Tile tile,Mark m,Rectangle dirty){
 if(m.Points.Count==0)return;
 using(var transform=a.Transform){
 var patch=Rectangle.Intersect(dirty,PixelBounds(MarkBounds(m),transform));
 patch.Intersect(tile.Box);
 if(patch.Width<=0||patch.Height<=0)return;
 var points=m.Points.ToArray();transform.TransformPoints(points);
 var unit=new[]{new PointF(m.Width,0)};transform.TransformVectors(unit);
 float width=Math.Max(1,Math.Abs(unit[0].X)+Math.Abs(unit[0].Y));
 Color c=Color.FromArgb(m.Color);
 float amount=c.A==88?.5f:c.A/255f;
 var saved=a.Save();
 try{
 a.ResetTransform();a.SetClip(patch,System.Drawing.Drawing2D.CombineMode.Intersect);
 a.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 using(var pixels=new Bitmap(patch.Width,patch.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
 using(var g=Graphics.FromImage(pixels)){
 g.Clear(Color.FromArgb((int)(255*(1-amount)+amount*c.R),(int)(255*(1-amount)+amount*c.G),(int)(255*(1-amount)+amount*c.B)));
 if(tile.Image!=null){
 var matrix=new System.Drawing.Imaging.ColorMatrix();
 matrix.Matrix00=1-amount*(1-c.R/255f);
 matrix.Matrix11=1-amount*(1-c.G/255f);
 matrix.Matrix22=1-amount*(1-c.B/255f);
 using(var attr=new System.Drawing.Imaging.ImageAttributes()){
 attr.SetColorMatrix(matrix);
 PaintPatch(g,tile,patch,true,attr);
 }
 }
 }
 using(var brush=new TextureBrush(pixels)){
 brush.TranslateTransform(patch.X,patch.Y);
 if(points.Length==1||points.All(p=>p==points[0])){
 a.FillRectangle(brush,points[0].X-width/2,points[0].Y-width/2,width,width);
 }else using(var pen=new Pen(brush,width)){
 pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Flat;
 pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
 a.DrawLines(pen,points);
 }
 }
 }
 }finally{a.Restore(saved);}
 }}
 static bool Marker(Mark m){return m.Text==null&&Color.FromArgb(m.Color).A<255;}
 void PaintPage(object sender,PaintEventArgs e){
 var a=e.Graphics;a.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 if(engine==null){
 var box=canvas.ClientRectangle;box.Inflate(-25,-12);
 using(var f=new Font("Segoe UI Semibold",19))
 TextRenderer.DrawText(a,book==null?"Drop PDFs or images here":message,f,box,accent,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
 if(book==null){box.Y+=44;TextRenderer.DrawText(a,"Ctrl + V to paste    /    Ctrl + O to open   ·   Drag one tab onto another to group them",Font,box,Color.Silver,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}
 return;}
 foreach(var t in tiles){
 if(!t.Box.IntersectsWith(e.ClipRectangle))continue;
 a.FillRectangle(Brushes.White,t.Box);
 if(t.Image!=null)PaintPatch(a,t,Rectangle.Intersect(t.Box,e.ClipRectangle),false,null);
 else TextRenderer.DrawText(a,t.Failed?"Page unavailable":"Loading…",Font,t.Box,Color.Gray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
 var saved=a.Save();a.SetClip(t.Box,System.Drawing.Drawing2D.CombineMode.Intersect);using(var matrix=PageMatrix(t))a.Transform=matrix;
 foreach(var m in t.Ink)if(Marker(m))Highlight(a,t,m,e.ClipRectangle);
 foreach(var m in t.Ink){
 if(Marker(m))continue;
 Color c=Color.FromArgb(m.Color);PointF pt=m.Points[0];
 if(m.Text!=null){using(var f=new Font("Segoe UI",m.Width,GraphicsUnit.Pixel))using(var brush=new SolidBrush(c))a.DrawString(m.Text,f,brush,pt);}
 else if(m.Points.Count==1){using(var brush=new SolidBrush(c))a.FillEllipse(brush,pt.X-m.Width/2,pt.Y-m.Width/2,m.Width,m.Width);}
 else using(var pen=new Pen(c,m.Width)){
 pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
 a.DrawLines(pen,m.Points.ToArray());}
 }
 DrawSelection(a,t);a.Restore(saved);
 }
 DrawSelectionNotice(a);
 if(mode==2&&drawing==null&&!markerOutline.IsEmpty){
 using(var outline=new Pen(Color.FromArgb(170,60,60,60),1))a.DrawRectangle(outline,markerOutline);
 }
 }
 Tile drawing;
 Mark stroke;
 Point last;
 bool dragging;
 // Tab history must remain available even with no document loaded.
 bool NextChange(bool redo,out TabChange tab,out InkEdit ink){
 var tabs=redo?Root.tabRedo:Root.tabUndo;
 tab=tabs.LastOrDefault();
 var h=engine==null||book==null?null:book.History;
 var edits=h==null?null:(redo?h.Redo:h.Undo);
 ink=edits!=null&&edits.Count>0?edits.Peek():null;
 if(tab!=null&&ink!=null){
 if(tab.Order>ink.Order)ink=null;else tab=null;
 }
 return tab!=null||ink!=null;
 }
 void UpdateHistoryButtons(){
 if(Active!=this)return;
 UpdateHistoryButton(Root.undoButton,false);UpdateHistoryButton(Root.redoButton,true);
 }
 void UpdateHistoryButton(Button button,bool redo){
 TabChange tab;InkEdit ink;
 button.Enabled=NextChange(redo,out tab,out ink);
 string action=tab!=null?" "+tab.Label:ink!=null?" annotation":"";
 string label=(redo?"Redo":"Undo")+action+(redo?"  (Ctrl+Y or Ctrl+Shift+Z)":"  (Ctrl+Z)");
 if(button.AccessibleName!=label){button.AccessibleName=label;Root.tip.SetToolTip(button,label);}
 }
 void ApplyEdit(InkEdit edit,bool forward){
 var ink=book.History.Pages[edit.Page];
 if(forward==edit.Added)ink.Insert(edit.Position,edit.Mark);
 else ink.RemoveAt(edit.Position);
 Save(Key(edit.Page),ink);
 canvas.Invalidate();
 }
 void Commit(Tile t,Mark m,bool add){
 var history=book.History??(book.History=new InkHistory());
 history.Pages[t.Index]=t.Ink;
 Root.tabRedo.Clear();
 var edit=new InkEdit{Order=++Root.historyOrder,Page=t.Index,Position=add?t.Ink.Count:t.Ink.IndexOf(m),Mark=m,Added=add};
 ApplyEdit(edit,true);
 history.Redo.Clear();history.Undo.Push(edit);
 UpdateHistoryButtons();
 }
 void StepHistory(bool redo){
 Finish();
 TabChange tab;InkEdit ink;
 if(!NextChange(redo,out tab,out ink))return;
 if(tab!=null){
 var from=redo?Root.tabRedo:Root.tabUndo;
 from.RemoveAt(from.Count-1);
 tab.Order=++Root.historyOrder;
 (redo?Root.tabUndo:Root.tabRedo).Add(tab);
 tab.Apply(redo);
 if(tab.Closed!=null)Root.ShowReopen();
 }else{
 var history=book.History;
 (redo?history.Redo:history.Undo).Pop();
 ApplyEdit(ink,redo);
 ink.Order=++Root.historyOrder;
 (redo?history.Undo:history.Redo).Push(ink);
 }
 Active.UpdateHistoryButtons();
 }
 void Finish(){
 if(drawing!=null&&stroke!=null){drawing.Ink.Remove(stroke);Commit(drawing,stroke,true);}
 drawing=null;stroke=null;dragging=false;selecting=false;textScroll.Stop();canvas.Capture=false;
 }
 bool Hit(Mark m,PointF p){
 var a=m.Points[0];
 if(m.Text!=null){using(var f=new Font("Segoe UI",m.Width,GraphicsUnit.Pixel))return new RectangleF(a,TextRenderer.MeasureText(m.Text,f)).Contains(p);}
 foreach(var b in m.Points){
 float dx=b.X-a.X,dy=b.Y-a.Y,k=Math.Max(0,Math.Min(1,((p.X-a.X)*dx+(p.Y-a.Y)*dy)/Math.Max(.001f,dx*dx+dy*dy)));
 float x=p.X-a.X-k*dx,y=p.Y-a.Y-k*dy;
 if(x*x+y*y<Math.Pow(m.Width/2+7,2))return true;
 a=b;}
 return false;
 }
 void Erase(Tile t,PointF p){var m=t.Ink.LastOrDefault(x=>Hit(x,p));if(m!=null)Commit(t,m,false);}
 void Down(object sender,MouseEventArgs e){
 canvas.Focus();if(engine==null)return;
 if(Root.reopenButton.Visible)Root.reopenButton.Hide();
 if(mode==0||e.Button==MouseButtons.Middle||(mode==SelectMode&&!CanSelectText)){dragging=true;last=e.Location;canvas.Capture=true;return;}
 if(mode==SelectMode){BeginSelection(e);return;}
 var t=tiles.Find(x=>x.Box.Contains(e.Location));if(t==null)return;
 PointF p=Local(t,e.Location);
 if(mode==3){Erase(t,p);return;}
 var m=new Mark{Color=Color.FromArgb(mode==2?128:255,colors[mode]).ToArgb(),Width=sizes[mode]};m.Points.Add(p);
 if(mode==4){m.Text=Root.Ask("Write on page","");if(m.Text!="")Commit(t,m,true);return;}
 drawing=t;stroke=m;t.Ink.Add(m);canvas.Capture=true;
 PreviewMarker(e.Location);InvalidateStroke(0);
 }
 void InvalidateStroke(int from){
 var pts=stroke.Points;
 float l=pts[from].X,r=l,t=pts[from].Y,b=t;
 for(int i=from+1;i<pts.Count;i++){
 var p=pts[i];l=Math.Min(l,p.X);r=Math.Max(r,p.X);t=Math.Min(t,p.Y);b=Math.Max(b,p.Y);
 }
 float d=stroke.Width/2;
 using(var matrix=PageMatrix(drawing))canvas.Invalidate(PixelBounds(RectangleF.FromLTRB(l-d,t-d,r+d,b+d),matrix));
 }
 void ExtendStroke(Point location,bool straight){
 var p=Local(drawing,location);var pts=stroke.Points;int n=pts.Count;
 if(straight){if(Sideways)p.X=pts[0].X;else p.Y=pts[0].Y;}
 if(p==pts[n-1]&&(!straight||n<=2))return;
 // Repaint the old tail too, including the initial square dab or a replaced Shift line.
 int from=straight?0:Math.Max(0,n-2);
 InvalidateStroke(from);
 if(straight){
 if(n>1)pts.RemoveRange(1,n-1);
 }else if(n>=2&&Marker(stroke)){
 // Smooth interior samples only. Both endpoints stay exactly under the pointer.
 var a=pts[n-2];var b=pts[n-1];
 float dx=(a.X+p.X-2*b.X)*.25f,dy=(a.Y+p.Y-2*b.Y)*.25f;
 float cap=Math.Min(stroke.Width*.18f,3f);
 float scale=Math.Max(1,Math.Max(Math.Abs(dx),Math.Abs(dy))/cap);
 pts[n-1]=new PointF(b.X+dx/scale,b.Y+dy/scale);
 }
 pts.Add(p);stroke.Extent=null;
 InvalidateStroke(from);
 }
 void MovePen(object sender,MouseEventArgs e){
 if(selecting){ExtendSelection(e.Location);return;}
 if(mode==2&&drawing==null)PreviewMarker(e.Location);
 if(dragging){if(Overflow>0)book.Pan+=(last.X-e.X)/(float)Overflow;ScrollBy(last.Y-e.Y);last=e.Location;return;}
 if(drawing!=null)ExtendStroke(e.Location,(ModifierKeys&Keys.Shift)!=0);
 else if(mode==3&&e.Button==MouseButtons.Left){var t=tiles.Find(x=>x.Box.Contains(e.Location));if(t!=null)Erase(t,Local(t,e.Location));}
 }

 protected override bool ProcessCmdKey(ref Message msg,Keys k){
 if(k==(Keys.Control|Keys.Shift|Keys.T)){ReopenClosed();return true;}
 if(k==(Keys.Control|Keys.N)){ToggleNotes();return true;}
 if(taskView!=null && taskSection.ContainsFocus){
 if(k==(Keys.Control|Keys.W)){CloseTabs(new[]{taskView.book.Id});return true;}
 if(k==Keys.F6&&SplitOn){ActivatePane(Active==this?partner:this);Active.canvas.Focus();return true;}
 if(k==(Keys.Control|Keys.Tab)){Switch(state.Tabs[(state.Tabs.IndexOf(taskView.book.Id)+1)%state.Tabs.Count]);return true;}
 if(k==(Keys.Control|Keys.O)){Pick(null);return true;}
 if(k==(Keys.Control|Keys.Shift|Keys.S)){ChooseSplit();return true;}
 if(k==Keys.Escape){taskView.canvas.Focus();return true;}
 return base.ProcessCmdKey(ref msg,k);
 }
 if(noteDock.ContainsFocus){
 if(k==Keys.Escape){Active.canvas.Focus();return true;}
 return base.ProcessCmdKey(ref msg,k);
 }
 if(k==(Keys.Control|Keys.V)&&Active==taskView&&taskView!=null&&!page.Focused&&Clipboard.ContainsText()){
 draft.Focus();draft.Paste();return true;
 }
 if(k==(Keys.Control|Keys.V)&&!page.Focused){
 try{PasteFiles(Clipboard.GetDataObject());}catch(Exception ex){MessageBox.Show(this,ex.Message,"Unable to paste");}
 }
 else if(k==(Keys.Control|Keys.Shift|Keys.S))ChooseSplit();
 else if(k==Keys.F6&&SplitOn){ActivatePane(Active==this?partner:this);Active.canvas.Focus();}
 else if(k==Keys.Escape&&cancelFileDrag!=null)cancelFileDrag();
 else if(k==Keys.Escape&&moving){CancelMove();strip.Capture=false;}
 else if(k==(Keys.Control|Keys.Shift|Keys.O))PickFolder();
 else if(k==(Keys.Control|Keys.R))Active.Turn(1);
 else if(k==(Keys.Control|Keys.Shift|Keys.R))Active.Turn(-1);
 else if(k==(Keys.Control|Keys.Shift|Keys.PageUp)&&Active.book!=null)Nudge(Active.book.Id,-1);
 else if(k==(Keys.Control|Keys.Shift|Keys.PageDown)&&Active.book!=null)Nudge(Active.book.Id,1);
 else if(k==(Keys.Control|Keys.O))Pick(null);
 else if(k==(Keys.Control|Keys.W)&&Active.book!=null)CloseTabs(new[]{Active.book.Id});
 else if(k==(Keys.Control|Keys.Tab)&&Active.book!=null)Switch(state.Tabs[(state.Tabs.IndexOf(Active.book.Id)+1)%state.Tabs.Count]);
 else if(!page.Focused&&k==(Keys.Control|Keys.Z))Active.StepHistory(false);
 else if(!page.Focused&&(k==(Keys.Control|Keys.Y)||k==(Keys.Control|Keys.Shift|Keys.Z)))Active.StepHistory(true);
 else if(k==(Keys.Control|Keys.G)){page.Focus();page.SelectAll();}
 else if(!page.Focused&&k==Keys.S&&Active.CanSelectText){Active.canvas.Focus();SetMode(SelectMode);}
 else if(!page.Focused&&mode==SelectMode&&k==(Keys.Control|Keys.A))Active.SelectPage();
 else if(!page.Focused&&mode==SelectMode&&(k==(Keys.Control|Keys.C)||k==(Keys.Control|Keys.Insert)))Active.CopySelection();
 else if(k==Keys.Escape&&mode==SelectMode&&Active.anchorPage>=0)Active.ResetSelection();
 else if(k==Keys.Escape){Active.canvas.Focus();SetMode(0);}
 else if(page.Focused)return base.ProcessCmdKey(ref msg,k);
 else if(k==Keys.PageDown||k==Keys.Right){if(Active.book!=null)Active.Jump(Math.Min(Active.count-1,Active.book.Page+Active.book.Cols));}
 else if(k==Keys.PageUp||k==Keys.Left){if(Active.book!=null)Active.Jump(Active.book.Page-Active.book.Cols);}
 else if(k==Keys.Down)Active.ScrollBy(100);
 else if(k==Keys.Up)Active.ScrollBy(-100);
 else if(k==Keys.Home)Active.Jump(0);
 else if(k==Keys.End)Active.Jump(Active.count-1);
 else if(k==(Keys.Control|Keys.Oemplus))Active.ZoomBy(1.15f);
 else if(k==(Keys.Control|Keys.OemMinus))Active.ZoomBy(1/1.15f);
 else if(k==(Keys.Control|Keys.D0))Active.ZoomBy(0);
 else return base.ProcessCmdKey(ref msg,k);
 return true;
 }
 void WireReader(){
 textScroll.Tick+=ScrollSelection;
 SetupRail();

 canvas.Paint+=PaintPage;canvas.Resize+=delegate{RefreshView();};
 canvas.MouseLeave+=delegate{PreviewMarker(new Point(-100000,-100000));};canvas.MouseDown+=Down;canvas.MouseMove+=MovePen;canvas.MouseUp+=(s,e)=>{if(selecting)ExtendSelection(e.Location);if(drawing!=null)ExtendStroke(e.Location,(ModifierKeys&Keys.Shift)!=0);Finish();};
 canvas.MouseCaptureChanged+=delegate{if(!canvas.Capture&&(drawing!=null||selecting))Finish();};
 canvas.MouseWheel+=(s,e)=>{Root.ActivatePane(this);if((ModifierKeys&Keys.Control)!=0)ZoomBy(e.Delta>0?1.15f:1/1.15f);else ScrollBy(-e.Delta*1.3f);};
 }
 Folio(){
 Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
 Directory.CreateDirectory(root);state=Read<Session>("session");
 Text="Folio";Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);ForeColor=Color.WhiteSmoke;BackColor=dark;MinimumSize=new Size(720,460);Size=new Size(1280,850);
 FormBorderStyle=FormBorderStyle.None;Padding=new Padding(5);MaximizedBounds=Screen.FromControl(this).WorkingArea;
 StartPosition=FormStartPosition.CenterScreen;
 if(!test||args.Contains("--max"))WindowState=FormWindowState.Maximized;
 canvas.Dock=DockStyle.Fill;canvas.BackColor=Color.FromArgb(12,12,12);
 InitChrome();
 WireReader();SetMode(0);delay.Tick+=delegate{Persist();};
 AllowDrop=true;DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
 DragDrop+=(s,e)=>{var paths=(string[])e.Data.GetData(DataFormats.FileDrop);foreach(var folder in paths.Where(Directory.Exists))Scan(folder);Import(paths.Where(File.Exists),null);};
 FormClosing+=(s,e)=>{if(!FlushNotes()){e.Cancel=true;return;}Finish();if(partner!=null)partner.Finish();Persist();};
 FormClosed+=delegate{ReleaseText();textScroll.Dispose();if(partner!=null){partner.ReleaseText();partner.textScroll.Dispose();}noteTimer.Dispose();if(noteWindow!=null)noteWindow.Dispose();};
 Shown+=delegate{canvas.Focus();if(test)Check();else if(args.Any(Supported))Import(args,null);else Switch(state.Current);};
 }
 async Task Ready(){
 for(int i=0;i<400;i++){if(tiles.Any(t=>t.Failed))throw new Exception(status.Text);if(engine!=null&&!rendering&&tiles.Count>0&&tiles.All(t=>t.Image!=null))return;await Task.Delay(25);}
 throw new Exception("Render timeout "+message+" "+status.Text);
 }
 void Simulate(string action,int x){
 typeof(Control).GetMethod("OnMouse"+action,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(strip,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,25,0)});
 }
 void DragTest(int start,int end,int zone){
 int x=LeftOf(start)+Slot(start)/2,y=LeftOf(end)+Slot(end)/2+zone*Slot(end)*44/100;
 Simulate("Down",x);Simulate("Move",y);Simulate("Up",y);
 }
 #if TEST
 async Task TextReady(){
 for(int i=0;i<500;i++){
 if(layers.Count>0&&layers.Values.All(l=>l.Text!=null))return;
 await Task.Delay(20);
 }
 throw new Exception("Timeout waiting for text");
 }
 Point GlyphCenter(int n,int i){
 var r=layers[n].Text.Items[i].Box;
 var pts=new[]{new PointF(r.Left+r.Width*.5f,r.Top+r.Height*.5f)};
 using(var matrix=PageMatrix(tiles.Find(t=>t.Index==n)))matrix.TransformPoints(pts);
 return Point.Round(pts[0]);
 }
 void SelectDrag(Point a,Point b,int clicks){
 Down(canvas,new MouseEventArgs(MouseButtons.Left,clicks,a.X,a.Y,0));
 MovePen(canvas,new MouseEventArgs(MouseButtons.Left,clicks,b.X,b.Y,0));Finish();
 }
 async Task CheckSelection(){
 Import(new[]{"work/test.pdf","work/Signals in time.pdf","work/scan.pdf","work/unicode.pdf","Folio-Split.png"}.Select(Path.GetFullPath),null);
 await Ready();
 var ids=state.Tabs.ToArray();
 Action<Keys> key=k=>{var msg=new Message();if(!ProcessCmdKey(ref msg,k))throw new Exception("Shortcut "+k);};
 Action<string> copied=expected=>{
 if(Active.copiedForTest!=expected)throw new Exception("Wanted ["+expected+"] got ["+Active.copiedForTest+"]");
 Active.copiedForTest=null;
 };
 modes[SelectMode].PerformClick();await TextReady();
 if(mode!=SelectMode||size.Text!="Copy"||size.Enabled)throw new Exception("Selection tool");
 // Known position in the fixture, independent of PDFium's reported hit boxes.
 var box=tiles[0].Box;
 SelectDrag(new Point(box.X+box.Width*65/595,box.Y+box.Height*92/842),new Point(box.X+box.Width*133/595,box.Y+box.Height*92/842),1);
 key(Keys.Control|Keys.C);copied("Digital");
 var point=GlyphCenter(0,11);SelectDrag(point,point,2);size.PerformClick();copied("Communication");
 SelectDrag(GlyphCenter(0,20),GlyphCenter(0,0),1);
 key(Keys.Control|Keys.C);copied("Digital Communication");
 if(tiles[0].Ink.Count!=0||undoButton.Enabled)throw new Exception("Selection recorded as ink");
 Log("Known coordinates, double-click, reverse drag, Copy, Ctrl+C and no ink OK");
 ZoomBy(1.15f);await Ready();
 for(int turn=0;turn<4;turn++){
 Turn(1);await Ready();SelectDrag(GlyphCenter(0,1),GlyphCenter(0,5),1);
 key(Keys.Control|Keys.C);copied("igita");
 }
 ZoomBy(0);ToggleLayout();await Ready();await TextReady();
 SelectDrag(GlyphCenter(0,8),GlyphCenter(1,6),1);
 key(Keys.Control|Keys.C);copied("Communication\r\nDigital");
 key(Keys.Escape);if(size.Enabled)throw new Exception("Did not clear");
 Log("Zoom, rotations, cross-page drag, escape OK");
 Switch(ids[1]);await Ready();await TextReady();
 if(tiles[0].Image.GetPixel(100,5).R>150)throw new Exception("Page content missing after tab switch");
 var items=layers[0].Text.Items;
 int first=String.Concat(items.Select(c=>c.Value)).IndexOf("Signals in time");
 SelectDrag(GlyphCenter(0,first),GlyphCenter(0,first+14),1);
 key(Keys.Control|Keys.C);copied("Signals in time");
 using(var snap=new Bitmap(Width,Height)){DrawToBitmap(snap,ClientRectangle);snap.Save("work/selection.png");}
 SelectDrag(GlyphCenter(0,first),GlyphCenter(0,first+24),1);
 key(Keys.Control|Keys.C);copied("Signals in time\r\nChanging");
 StartSplit(ids[3]);await partner.Ready();await partner.TextReady();ActivatePane(partner);
 key(Keys.Control|Keys.A);key(Keys.Control|Keys.C);copied("Caf\u00e9 \u0394 \u00b5 \u03a9 42");
 ActivatePane(this);size.PerformClick();copied("Signals in time\r\nChanging");
 EndSplit(ids[1]);await Ready();
 Log("Multiline selection, Unicode clipboard data, split pane isolation OK");
 Switch(ids[2]);await Ready();key(Keys.Control|Keys.A);key(Keys.Control|Keys.C);await TextReady();
 copied("Select this text from a scan");
 if(!layers[0].Text.Scanned)throw new Exception("Missing OCR flag");
 var scan=GlyphCenter(0,2);SelectDrag(scan,scan,2);size.PerformClick();copied("this");
 Log("Scanned PDF OCR and word selection OK");
 Switch(ids[4]);await Ready();
 if(modes[SelectMode].Enabled||size.Enabled||selection.Count!=0||layers.Count!=0)throw new Exception("Image selection");
 Switch(ids[0]);await Ready();key(Keys.Escape);key(Keys.S);await TextReady();
 if(mode!=SelectMode)throw new Exception("S");
 for(int cycle=0;cycle<3;cycle++){
 Switch(ids[1]);await Ready();await TextReady();
 if(tiles[0].Image.GetPixel(100,5).R>150)throw new Exception("Blank on switch "+cycle);
 Switch(ids[0]);await Ready();await TextReady();
 }
 Log("Repeated PDF switches while Select remains enabled OK");
 foreach(int w in new[]{1360,1340,1280,1170,1110,1024,720}){
 Width=w;await Ready();
 if(tools.Controls.Cast<Control>().Any(c=>c.Visible&&c.Right>tools.Width))throw new Exception("Toolbar overflow "+w);
 }
 SetMode(1);if(size.Text=="Copy"||!size.Enabled||layers.Count!=0)throw new Exception("Exit select");
 Log("Reset on switch, image guard, compact toolbar, keyboard mode, pen restore OK");
 }
 async Task CheckTabHistory(){
 Import(new[]{Path.GetFullPath("work/test.pdf"),Path.GetFullPath("Folio-Split.png"),Path.GetFullPath("Folio-Library.png")},null);
 await Ready();
 var original=state.Tabs.ToArray();var a=original[0];var b=original[1];var c=original[2];
 Action<string,string[]> order=(step,expected)=>{
 if(!state.Tabs.SequenceEqual(expected)||!Read<Session>("session").Tabs.SequenceEqual(expected))throw new Exception(step);
 };
 Action<Keys> key=k=>{var msg=new Message();if(!ProcessCmdKey(ref msg,Keys.Control|k))throw new Exception("Shortcut "+k);};
 if(undoButton.Enabled||redoButton.Enabled)throw new Exception("Empty history");
 int closeX=LeftOf(1)+Slot(1)-16;
 Simulate("Down",closeX);Simulate("Up",closeX);
 order("Click tab close",new[]{a,c});
 undoButton.PerformClick();order("Undo close button",original);
 redoButton.PerformClick();order("Redo close button",new[]{a,c});
 key(Keys.Z);order("Reopen background tab",original);
 if(state.Current!=a)throw new Exception("Background close changed focus");
 key(Keys.Shift|Keys.PageDown);
 if(!undoButton.Enabled||redoButton.Enabled||state.Tabs[0]!=b)throw new Exception("Move buttons");
 undoButton.PerformClick();order("Move undo",original);
 if(undoButton.Enabled||!redoButton.Enabled)throw new Exception("Undo buttons");
 redoButton.PerformClick();order("Move redo",new[]{b,a,c});
 key(Keys.Z);order("Keyboard undo",original);
 DragTest(0,1,0);
 var group=GroupOf(a);
 if(redoButton.Enabled||group==null||GroupOf(b)!=group)throw new Exception("Group or branch");
 var grouped=state.Tabs.ToArray();
 key(Keys.Z);order("Drag undo",original);
 if(state.Groups.Count!=0||GroupOf(a)!=null)throw new Exception("Undo grouping");
 key(Keys.Shift|Keys.Z);order("Drag redo",grouped);
 if(GroupOf(a)!=group||GroupOf(b)!=group)throw new Exception("Redo grouping");
 ReorderFile(group,0,1);key(Keys.Z);order("Sidebar undo",grouped);
 if(!group.Files.SequenceEqual(grouped.Take(2)))throw new Exception("Sidebar restore");
 key(Keys.Y);order("Sidebar redo",new[]{grouped[1],grouped[0],c});
 key(Keys.Z);
 MoveGroup(group,c,true);key(Keys.Z);order("Group move undo",grouped);
 key(Keys.Y);order("Group move redo",new[]{c,grouped[0],grouped[1]});
 DetachTab(a,1);key(Keys.Z);
 if(GroupOf(a)!=group)throw new Exception("Undo detach");
 key(Keys.Y);if(GroupOf(a)!=null)throw new Exception("Redo detach");
 Log("Toolbar, drag, shortcuts, groups, sidebar, detach and redo branching OK");
 var prior=state.Tabs.ToArray();
 CloseTabs(new[]{b,c});undoButton.PerformClick();order("Undo batch close",prior);
 redoButton.PerformClick();order("Redo batch close",new[]{a});
 key(Keys.W);order("Last close",new string[0]);
 if(book!=null||!undoButton.Enabled)throw new Exception("Empty window undo");
 undoButton.PerformClick();await Ready();order("Restore last tab",new[]{a});
 key(Keys.Y);order("Reclose last tab",new string[0]);
 key(Keys.Z);await Ready();key(Keys.Z);order("Restore all",prior);
 Log("Close others and close last tab OK");
 StartSplit(b);await partner.Ready();ActivatePane(partner);
 key(Keys.W);await Ready();
 if(SplitOn||book.Id!=a)throw new Exception("Close split");
 undoButton.PerformClick();await Ready();await partner.Ready();
 if(!SplitOn||book.Id!=a||partner.book.Id!=b||Active!=partner)throw new Exception("Restore split");
 redoButton.PerformClick();await Ready();
 if(SplitOn||book.Id!=a||state.Tabs.Contains(b))throw new Exception("Redo split close");
 key(Keys.Z);await partner.Ready();
 CloseTabs(new[]{a});await Ready();key(Keys.Z);await Ready();await partner.Ready();
 if(!SplitOn||book.Id!=a||partner.book.Id!=b||Active!=partner)throw new Exception("Restore left");
 Log("Undo and redo closing either split pane OK");
 EndSplit(a);await Ready();
 CloseTabs(new[]{c});Import(new[]{Path.GetFullPath("work/Signals in time.pdf")},null);await Ready();
 string newer=state.Current;key(Keys.Z);
 if(!state.Tabs.Contains(c)||!state.Tabs.Contains(newer)||state.Tabs.Distinct().Count()!=4)throw new Exception("Preserve imported tab");
 key(Keys.Y);if(state.Tabs.Contains(c)||!state.Tabs.Contains(newer))throw new Exception("Redo with newer tab");
 Log("Newly opened tabs preserved OK");
 CloseTabs(state.Tabs.ToArray());key(Keys.Z);await Ready();
 if(book.Id!=newer||state.Tabs.Count!=3)throw new Exception("Reopen all");
 key(Keys.Y);if(state.Tabs.Count!=0||engine!=null)throw new Exception("Redo close all");
 Log("Close and restore all tabs OK");
 }
 async Task CheckHistory(){
 Import(new[]{Path.GetFullPath("work/test.pdf"),Path.GetFullPath("Folio-Split.png")},null);await Ready();
 var pdf=book.Id;var image=state.Tabs[1];
 var undoTool=tools.Controls.OfType<Button>().Single(b=>(b.AccessibleName??"").StartsWith("Undo"));
 var redoTool=tools.Controls.OfType<Button>().Single(b=>(b.AccessibleName??"").StartsWith("Redo"));
 Action<int> draw=tool=>{
 SetMode(tool);var pane=Active;var box=pane.tiles[0].Box;
 pane.Down(pane.canvas,new MouseEventArgs(MouseButtons.Left,1,box.Left+50,box.Top+55,0));
 pane.MovePen(pane.canvas,new MouseEventArgs(MouseButtons.Left,1,box.Left+120,box.Top+55,0));pane.Finish();
 };
 Action<int,string> check=(expected,step)=>{
 var t=Active.tiles[0];
 if(t.Ink.Count!=expected||Read<List<Mark>>(Active.Key(t.Index)).Count!=expected)throw new Exception(step);
 };
 Action<Keys> key=k=>{var msg=new Message();if(!ProcessCmdKey(ref msg,Keys.Control|k))throw new Exception("Shortcut "+k);};
 draw(1);check(1,"Pen");undoTool.PerformClick();check(0,"Undo button");redoTool.PerformClick();check(1,"Redo button");
 draw(2);key(Keys.Z);check(1,"Undo highlight");key(Keys.Y);check(2,"Redo highlight");
 Log("Same tab buttons, Ctrl+Z, Ctrl+Y and saved ink OK");
 Switch(image);await Ready();draw(1);undoTool.PerformClick();check(0,"Image undo");
 Switch(pdf);await Ready();undoTool.PerformClick();check(1,"Undo after switching tabs");
 Switch(image);await Ready();redoTool.PerformClick();check(1,"Image redo after switching tabs");
 Log("Independent tab histories OK");
 Nudge(image,-1);key(Keys.Z);check(1,"Move before ink");
 if(state.Tabs[0]!=pdf)throw new Exception("Move undo priority");
 key(Keys.Z);check(0,"Ink after move");key(Keys.Y);check(1,"Redo ink before move");
 key(Keys.Y);if(state.Tabs[0]!=image)throw new Exception("Move redo priority");
 key(Keys.W);await Ready();key(Keys.Z);await Ready();check(1,"Reopened drawing");
 if(!undoButton.AccessibleName.Contains("tab move"))throw new Exception("Missing move after reopening "+undoButton.AccessibleName);
 key(Keys.Z);check(1,"Undo redone move after reopen");
 if(state.Tabs[0]!=pdf||!undoButton.AccessibleName.Contains("annotation"))throw new Exception("Expected ink after undoing move "+undoButton.AccessibleName);
 key(Keys.Z);check(0,"Undo ink after reopen");draw(1);
 if(redoButton.Enabled)throw new Exception("Stale redo");
 Log("Tab and annotation history ordering OK");
 }
 [DllImport("user32.dll")]static extern IntPtr GetActiveWindow();
 [DllImport("user32.dll")]static extern IntPtr GetDlgItem(IntPtr dialog,int id);
 void AnswerClearTasks(DialogResult answer,Action action=null){
 // Only click a button in the modal dialog on this test's UI thread.
 using(var timer=new Timer{Interval=50}){
 bool answered=false;
 timer.Tick+=delegate{
 var dialog=GetActiveWindow();
 if(dialog==IntPtr.Zero||dialog==clearTasksButton.FindForm().Handle)return;
 var button=GetDlgItem(dialog,(int)answer);
 if(button==IntPtr.Zero)return;
 timer.Stop();answered=true;
 SendMessage(button,0xF5,IntPtr.Zero,IntPtr.Zero);
 };
 timer.Start();if(action==null)clearTasksButton.PerformClick();else action();
 if(!answered)throw new Exception("Missing clear confirmation");
 }
 }
 async Task CheckReaderTools(){
 MarkerTest();
 Import(new[]{"work/Signals in time.pdf","work/test.pdf","work/Practice questions.pdf"}.Select(Path.GetFullPath),null);
 await Ready();
 var ids=state.Tabs.ToArray();
 Action<Keys> key=k=>{var msg=new Message();if(!ProcessCmdKey(ref msg,Keys.Control|k))throw new Exception("Shortcut "+k);};
 Jump(1);await Ready();
 key(Keys.W);await Ready();
 if(!reopenButton.Visible)throw new Exception("Reopen button missing");
 SetMode(2);
 var r=tiles[0].Box;
 Down(canvas,new MouseEventArgs(MouseButtons.Left,1,r.X+42,r.Y+60,0));
 ExtendStroke(new Point(r.X+220,r.Y+60),false);Finish();
 key(Keys.Shift|Keys.T);await Ready();
 if(book.Id!=ids[0]||book.Page!=1||!state.Tabs.SequenceEqual(ids))throw new Exception("Reopen after mark");
 Switch(ids[1]);await Ready();
 if(tiles[0].Ink.Count!=1)throw new Exception("Lost later annotation");
 CloseTabs(new[]{ids[0]});CloseTabs(new[]{ids[2]});reopenButton.PerformClick();await Ready();
 if(book.Id!=ids[2]||state.Tabs.Count!=2)throw new Exception("Background restore");
 key(Keys.Shift|Keys.T);await Ready();
 if(book.Id!=ids[0]||!state.Tabs.SequenceEqual(ids))throw new Exception("Repeated reopen");
 StartSplit(ids[1]);await partner.Ready();CloseTabs(new[]{ids[1]});key(Keys.Shift|Keys.T);await partner.Ready();
 if(!SplitOn||Active!=partner||partner.book.Id!=ids[1])throw new Exception("Split recovery");
 EndSplit(ids[0]);await Ready();
 CloseTabs(state.Tabs.ToArray());if(!reopenButton.Visible)throw new Exception("Last close");
 key(Keys.Shift|Keys.T);await Ready();
 if(!state.Tabs.SequenceEqual(ids))throw new Exception("Batch recovery");
 Log("Reopen after ink, multiple tabs, page position, background, split and last close OK");
 WindowState=FormWindowState.Normal;Size=new Size(720,460);await Task.Delay(100);
 if(tools.Controls.Cast<Control>().Any(c=>c.Visible&&c.Right>tools.Width))throw new Exception("Compact toolbar");
 SetMode(2);colour.PerformClick();await Task.Delay(100);
 var panel=((ToolStripControlHost)inkMenu.Items[0]).Control;
 var slider=panel.Controls.OfType<InkSlider>().Single();
 var dots=panel.Controls.OfType<Swatch>().ToArray();
 if(dots.Length!=30||!inkMenu.Visible)throw new Exception("Palette missing");
 dots[14].PerformClick();slider.Seek(0);
 if(sizes[2]!=1||size.Text!="1 px"||colors[2]!=dots[14].Ink||!dots[14].Chosen)throw new Exception("Choose ink");
 slider.Seek(300);if(sizes[2]!=48)throw new Exception("Thickness range");
 dots[11].PerformClick();slider.Seek(114);
 using(var pic=new Bitmap(panel.Width,panel.Height)){panel.DrawToBitmap(pic,panel.ClientRectangle);pic.Save("work/ink-popup.png");}
 inkMenu.Close();await Task.Delay(80);
 SetMode(1);size.PerformClick();await Task.Delay(50);
 if(sizes[1]!=3||sizes[2]!=21||inkMenu==null)throw new Exception("Independent sizes");
 inkMenu.Close();SetMode(2);modes[2].PerformClick();await Task.Delay(60);
 if(inkMenu==null)throw new Exception("Repeat click");
 inkMenu.Close();Log("Colour selection, thickness bounds, independent tools and compact toolbar OK");
 Size=new Size(1280,850);
 foreach(string id in ids){
 Switch(id);await Ready();Jump(0);await Ready();
 for(int i=0;i<4;i++){
 if(i==1)ZoomBy(1.8f);
 if(i==2)ZoomBy(3);
 if(i==3)ZoomBy(0);
 Turn(1);await Ready();
 var tile=tiles[0];r=tile.Box;
 var visible=Rectangle.Intersect(r,canvas.ClientRectangle);
 int x=visible.Left+90,y=visible.Top+75;
 int length=Math.Min(275,visible.Width-110);
 if(length<50)throw new Exception("Insufficient visible area");
 int before=tile.Ink.Count;
 Down(canvas,new MouseEventArgs(MouseButtons.Left,1,x,y,0));
 using(var bmp=new Bitmap(canvas.Width,canvas.Height))using(var g=Graphics.FromImage(bmp)){
 var watch=System.Diagnostics.Stopwatch.StartNew();
 for(int k=1;k<=length;k++){
 int py=y+(int)(Math.Sin(k/14.0)*4);
 ExtendStroke(new Point(x+k,py),false);
 if(k%8==0){
 var area=Rectangle.Intersect(new Rectangle(x+k-55,py-48,102,96),canvas.ClientRectangle);
 g.SetClip(area);PaintPage(canvas,new PaintEventArgs(g,area));
 }
 }
 watch.Stop();
 Log("Live ink "+(int)(book.Zoom*100)+"% "+(length/8)+" paints in "+watch.ElapsedMilliseconds+" ms");
 if(watch.ElapsedMilliseconds>1500)throw new Exception("Slow live ink "+watch.ElapsedMilliseconds);
 // The textured stroke must sample the same glyph pixels in small and full repaints.
 g.ResetClip();
 PaintPage(canvas,new PaintEventArgs(g,canvas.ClientRectangle));
 var areaCheck=new Rectangle(x+22,y-6,125,13);
 using(var original=bmp.Clone(areaCheck,bmp.PixelFormat)){
 g.SetClip(areaCheck);
 PaintPage(canvas,new PaintEventArgs(g,areaCheck));
 for(int cx=0;cx<original.Width;cx++)for(int cy=0;cy<original.Height;cy++){
 var prior=original.GetPixel(cx,cy);var after=bmp.GetPixel(cx+areaCheck.X,cy+areaCheck.Y);
 if(Math.Abs(prior.R-after.R)>10||Math.Abs(prior.G-after.G)>10||Math.Abs(prior.B-after.B)>10)
 throw new Exception("Patch alignment "+prior+" vs "+after);
 }
 }
 g.ResetClip();
 ExtendStroke(new Point(x+length,y+28),true);
 if(stroke.Points.Count!=2)throw new Exception("Straight stroke");
 Finish();
 g.ResetClip();PaintPage(canvas,new PaintEventArgs(g,canvas.ClientRectangle));
 if(tile.Ink.Count!=before+1)throw new Exception("Stroke missing");
 if(i==3&&id==ids[0])bmp.Save("work/ink-canvas.png");
 }
 key(Keys.Z);if(tile.Ink.Count!=before)throw new Exception("Marker undo");
 key(Keys.Y);if(tile.Ink.Count!=before+1)throw new Exception("Marker redo");
 }
 Log("Marker zoom, four rotations, curves, Shift, undo and redo OK "+book.Title);
 }
 }
 void CheckTasks(){
 ToggleNotes();
 if(clearTasksButton.Enabled)throw new Exception("Empty list");
 editor.Text="Keep this note";
 for(int i=1;i<=30;i++){draft.Text="Practice question "+i;AddTask();}
 draft.Text="Keep this draft";
 var row=taskRows.Controls[0];
 var check=row.Controls.OfType<CheckBox>().Single();
 var field=row.Controls.OfType<Panel>().Single().Controls.OfType<TextBox>().Single();
 check.Checked=true;
 if(!field.Font.Strikeout||!taskTitle.Text.EndsWith("1 / 30"))throw new Exception("Complete task");
 check.Checked=false;
 if(field.Font.Strikeout||field.ForeColor!=ink||!taskTitle.Text.EndsWith("0 / 30"))throw new Exception("Reopen task");
 check.Checked=true;
 taskRail.Go(int.MaxValue);
 AnswerClearTasks(DialogResult.No);
 if(taskRows.Controls.Count!=30||CurrentList.Tasks.Count!=30||!field.Font.Strikeout)throw new Exception("Cancel clear");
 MoveNotes();
 AnswerClearTasks(DialogResult.Yes);
 if(!row.IsDisposed||taskRows.Controls.Count!=0||taskRows.Top!=0||clearTasksButton.Enabled||!taskTitle.Text.EndsWith("0 / 0"))throw new Exception("Clear tasks");
 FlushNotes();
 var copy=Read<Notebook>("notebook");
 if(copy.Current.Tasks.Count!=0||copy.Text!="Keep this note"||copy.Current.Draft!="Keep this draft")throw new Exception("Clear save");
 AddTask();
 if(!clearTasksButton.Enabled||taskRows.Controls.Count!=1||CurrentList.Tasks.Single().Text!=copy.Current.Draft)throw new Exception("Add after clear");
 MoveNotes();
 Log("Task strikeout, reopen, cancel, clear, scroll reset, saved note and draft, add again OK");
 }
 #endif
 async void Check(){
 try{
 #if TEST
 if(args.Contains("--reader-tools")){await CheckReaderTools();Close();return;}
 if(args.Contains("--task-restart")){CheckTaskRestart();Close();return;}
 if(args.Contains("--task-tabs")){await CheckTaskTabs();Close();return;}
 if(args.Contains("--lists")){CheckLists();Close();return;}
 if(args.Contains("--tasks")){CheckTasks();Close();return;}
 if(args.Contains("--selection")){await CheckSelection();Close();return;}
 if(args.Contains("--tab-history")){await CheckTabHistory();Close();return;}
 if(args.Contains("--history")){
 await CheckHistory();Close();return;}
 if(args.Contains("--wheel")){
 Import(new[]{Path.GetFullPath("work/Signals in time.pdf")},null);await Ready();
 ToggleNotes();
 editor.Text=string.Join("\r\n",Enumerable.Range(1,80).Select(i=>"Lecture note "+i));
 for(int i=1;i<=30;i++){draft.Text="Practice question "+i;AddTask();}
 foreach(bool floating in new[]{false,true}){
 if(floating)MoveNotes();
 await Task.Delay(150);
 editor.Focus();editor.Select(0,0);noteRail.Go(0);taskRail.Go(0);
 var start=book.Offset;bool hadFocus=editor.Focused;
 for(int i=0;i<4;i++)RouteWheel(editor,-30);
 if(FirstLine()<=0||taskRows.Top!=0)throw new Exception("Note wheel "+FirstLine());
 int line=FirstLine();
 RouteWheel(taskRows.Controls[29].Controls.OfType<CheckBox>().First(),-120);
 if(taskRows.Top>=0||FirstLine()!=line||book.Offset!=start||editor.Focused!=hadFocus)throw new Exception("Task wheel");
 using(var pic=new Bitmap(notePanel.Width,notePanel.Height)){notePanel.DrawToBitmap(pic,notePanel.ClientRectangle);pic.Save("work/wheel"+floating+".png");}
 noteRail.Go(int.MaxValue);taskRail.Go(int.MaxValue);
 if(FirstLine()+VisibleLines()<80||taskRows.Bottom!=taskViewport.Height)throw new Exception("Bottom "+FirstLine()+" "+VisibleLines());
 RouteWheel(draft,120);if(taskRows.Bottom<=taskViewport.Height)throw new Exception("Draft wheel");
 taskRows.Controls[29].Controls.OfType<CheckBox>().First().Select();
 if(taskRows.Top+taskRows.Controls[29].Top<0)throw new Exception("Keyboard reveal");
 Log("Wheel OK floating="+floating);
 }
 MoveNotes();Close();return;
 }
 if(args.Contains("--notes")){
 Import(new[]{Path.GetFullPath("work/Signals in time.pdf")},null);await Ready();
 ToggleNotes();
 editor.Text="Sampling theorem\r\n\r\nReview the worked example on page 2.\r\nCompare the original and sampled waveforms.";
 draft.Text="Review lecture notes";AddTask();draft.Text="Solve questions 4 and 5";AddTask();
 taskRows.Controls[1].Controls.OfType<CheckBox>().First().Checked=true;
 await Task.Delay(600);
 var copy=Read<Notebook>("notebook");
 if(copy.Text!=editor.Text||copy.Current.Tasks.Count!=2||!copy.Current.Tasks[0].Done)throw new Exception("Save");
 await Ready();
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,new Rectangle(0,0,Width,Height));pic.Save("work/notes43.png");}
 MoveNotes();await Task.Delay(150);
 if(editor.FindForm()!=noteWindow||noteDock.Visible)throw new Exception("Pop");
 if((GetWindowLong(Handle,-16)&0x20000)==0)throw new Exception("Style");
 SendMessage(Handle,0x112,(IntPtr)0xf020,IntPtr.Zero);await Task.Delay(200);
 if(WindowState!=FormWindowState.Minimized||!noteWindow.Visible||noteWindow.WindowState==FormWindowState.Minimized)throw new Exception("Minimize");
 SendMessage(Handle,0x112,(IntPtr)0xf120,IntPtr.Zero);await Task.Delay(200);
 if(WindowState==FormWindowState.Minimized)throw new Exception("Restore");
 MoveNotes();WindowState=FormWindowState.Normal;Size=new Size(720,460);await Task.Delay(200);
 if(editor.FindForm()!=this||!noteDock.Visible||panes.Width<280)throw new Exception("Dock");
 MoveNotes();noteWindow.Close();ToggleNotes();
 if(editor.Text!=copy.Text||!editor.Visible)throw new Exception("Reopen");
 Log("Notes save, tasks, pop, minimize, restore, compact, reopen OK");Close();return;
 }
 #endif
 if(args.Contains("--max")&&WindowState!=FormWindowState.Maximized)throw new Exception("Maximize failed");
 if(args.Contains("--image-resume")){
 Switch(state.Current);await Ready();
 if(state.Tabs.Count!=4||!engine.IsImage||!book.FileName.Contains("Pasted"))throw new Exception("Restart image");
 Switch(state.Tabs[2]);await Ready();ZoomBy(3);await Ready();ScrollBy(4000);
 if(Math.Abs(tiles[0].Box.Bottom-canvas.Height+14)>1)throw new Exception("Scroll image");
 ZoomBy(0);await Ready();if(tiles[0].Box.Top<13)throw new Exception("Fit image");
 Log("Pasted images restart, scroll and fit OK");Close();return;}
 if(args.Contains("--images")){
 var files=new DataObject();files.SetData(DataFormats.FileDrop,new[]{Path.GetFullPath("Folio-Split.png"),Path.GetFullPath("work/test.pdf")});
 PasteFiles(files);await Ready();
 if(!engine.IsImage||count!=1||state.Tabs.Count!=2)throw new Exception("File paste");
 Turn(1);await Ready();ZoomBy(1.15f);await Ready();
 Switch(state.Tabs[1]);await Ready();if(engine.IsImage)throw new Exception("PDF");
 var shot=new DataObject();shot.SetData(DataFormats.Bitmap,new Bitmap(160,300));
 PasteFiles(shot);await Ready();
 if(!File.Exists(book.FileName)||tiles[0].Image.Height<=tiles[0].Image.Width)throw new Exception("Screenshot");
 var png=new DataObject();png.SetData("PNG",new MemoryStream(File.ReadAllBytes("Folio-Library.png")));
 PasteFiles(png);await Ready();Persist();
 if(Read<Session>("session").Tabs.Count!=4)throw new Exception("Session");
 Log("Images, rotate, zoom, PDF, bitmap and PNG paste, session OK");Close();return;}
 if(args.Contains("--resume")){
 Switch(state.Current);await Ready();
 if(state.Tabs.Count!=20||tiles[0].Ink.Count!=1||book.Cols!=2||book.Offset<=0||state.Groups[0].Files.Count!=20)throw new Exception("Restart failure");
 Log("Fresh process restore OK");Close();return;}
 string path=Path.GetFullPath("work/test.pdf");
 if(args.Contains("--folder")){
 MarkerTest();
 state.DeepBlack=true;ApplySurface();Persist();if(!Read<Session>("session").DeepBlack||canvas.BackColor.R!=12)throw new Exception("Theme save");
 state.DeepBlack=false;ApplySurface();Log("Surface preference saved");
 var dlg=FolderDialog();uint flags;dlg.GetOptions(out flags);Marshal.ReleaseComObject(dlg);if((flags&0x20)==0)throw new Exception("Folder mode");Log("Explorer folder dialog initialized");
 var dir=Path.GetDirectoryName(path);var paths=Directory.GetFiles(dir,"*.pdf");
 SaveFolder(dir,paths);var stack=expanded;Browse(stack);Browse(stack);
 if(engine!=null||tiles.Count!=0||state.Tabs.Count!=0||stack.Files.Count!=paths.Length||version!=0)throw new Exception("Folder eagerly loaded");
 Log("Folder listed "+paths.Length+" PDFs, zero opened");
 if(args.Contains("--names")){
 var x=stack.Files.Take(4).ToArray();
 OpenOne(stack,x[2]);await Ready();OpenOne(stack,x[0]);await Ready();
 if(!state.Tabs.SequenceEqual(new[]{x[0],x[2]}))throw new Exception("Open order");
 var list=side.Controls.OfType<Sheet>().First();
 Action<string,int> mouse=(kind,y)=>typeof(Control).GetMethod("OnMouse"+kind,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(list,new object[]{new MouseEventArgs(MouseButtons.Left,1,45,y,0)});
 int token=version;mouse("Down",80);mouse("Move",2);mouse("Up",2);
 if(version!=token||stack.Files[0]!=x[2]||!state.Tabs.SequenceEqual(new[]{x[2],x[0]}))throw new Exception("Sidebar drag");
 mouse("Down",80);mouse("Move",120);mouse("Up",120);
 if(version!=token||state.Tabs.Count!=2||stack.Files[3]!=x[1])throw new Exception("Closed drag");
 SaveFolder(dir,paths);if(stack.Files[0]!=x[2]||stack.Files[3]!=x[1])throw new Exception("Refresh lost order");
 var restored=Read<Session>("session");if(!restored.Groups[0].Files.SequenceEqual(stack.Files))throw new Exception("Order persistence");
 Nudge(x[2],1);if(stack.Files[0]!=x[0]||stack.Files[1]!=x[2])throw new Exception("Reverse sync");
 Log("Sidebar drag, inactive reorder, reverse sync, refresh and restore OK");
 FindBook(x[0]).FileName=Path.Combine(dir,"Digital Communication - Module 2 - Solved Question Bank (2026).pdf");
 FindBook(x[2]).FileName=Path.Combine(dir,"Electromagnetic_Fields_Theory_Notes_Unit_3_Exercises_Updated.pdf");
 stack.Name="Semester 5 - Class notes";Bars();motion.Stop();
 foreach(int width in new[]{1280,720}){
 Width=width;await Ready();
 foreach(var key in shown)if(string.Concat(titles[key])!=captions[key]||titles[key].Any(l=>NameWidth(l)>labelWidths[key]-(key.StartsWith("#")?28:68)))throw new Exception("Clipping");
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,ClientRectangle);pic.Save("work/names"+width+".png");}}
 Log("Full names OK");Close();return;}

 OpenOne(stack,stack.Files[0]);await Ready();
 if(state.Tabs.Count!=1)throw new Exception("Opened too many");
 MoveTab(book.Id,null,1);if(stack.Files.Count!=paths.Length||GroupOf(book.Id)!=null)throw new Exception("Folder detach");
 MoveTab(book.Id,"#"+stack.Id,0);if(GroupOf(book.Id)!=stack)throw new Exception("Folder join");
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,ClientRectangle);pic.Save("work/folder.png");}
 CloseTabs(state.Tabs.ToArray());if(engine!=null||tiles.Count!=0||stack.Files.Count!=paths.Length)throw new Exception("Unload");
 Persist();var check=Read<Session>("session");if(check.Groups[0].Folder!=dir||check.Tabs.Count!=0||check.Groups[0].Files.Count!=paths.Length)throw new Exception("Folder restore");
 Log("Single open, close, keep stack and restore OK");Close();return;}

 var g=new Subject{Name="Circuits"};state.Groups.Add(g);
 Import(new[]{path},g);await Ready();
 Log("One tab");
 if(args.Contains("--split")){
 string secondPath=Path.GetFullPath("work/Reference.pdf");File.Copy(path,secondPath,true);
 var secondary=new Book{FileName=secondPath};state.Books.Add(secondary);
 var original=book;StartSplit(secondary.Id);await partner.Ready();await Ready();
 if(!SplitOn||partner.engine==engine||Active!=this||state.Tabs.Count!=2)throw new Exception("Split creation");
 ActivatePane(partner);Active.Jump(1);Active.ZoomBy(1.15f);rotateRight.PerformClick();await partner.Ready();
 if(partner.book.Page!=1||book.Page!=0||book.Zoom!=1||book.Turns!=0||partner.book.Turns!=1||page.Text!="2")throw new Exception("Independent controls");
 SetMode(2);int x=partner.tiles[0].Box.Left+55;partner.Down(partner.canvas,new MouseEventArgs(MouseButtons.Left,1,x,50,0));partner.Finish();
 if(partner.tiles[0].Ink.Count!=1||tiles[0].Ink.Count!=0)throw new Exception("Ink isolation");
 panes.SplitterDistance=panes.Width*4/10;await Ready();await partner.Ready();
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,ClientRectangle);pic.Save("work/split.png");}
 Log("Two documents, focus, page, zoom, rotate, ink, divider OK");
 EndSplit(secondary.Id);await Ready();
 if(SplitOn||book!=secondary||partner.engine!=null||partner.tiles.Count!=0||tiles[0].Ink.Count!=1)throw new Exception("Unsplit");
 StartSplit(original.Id);await partner.Ready();CloseTabs(new[]{secondary.Id});await Ready();
 if(book!=original||SplitOn||state.Tabs.Count!=1)throw new Exception("Close pane");
 StartSplit(secondary.Id);await partner.Ready();Switch(secondary.Id);
 var third=new Book{FileName=Path.GetFullPath("work/Third.pdf")};File.Copy(path,third.FileName,true);
 state.Books.Add(third);state.Tabs.Add(third.Id);Switch(third.Id);await partner.Ready();
 if(book!=original||partner.book!=third||state.Current!=third.Id)throw new Exception("Third tab");
 CloseTabs(new[]{third.Id});await Ready();
 if(SplitOn||book!=original||state.Current!=original.Id)throw new Exception("Active right close");
 StartSplit(secondary.Id);await partner.Ready();CloseTabs(new[]{secondary.Id});await Ready();
 if(SplitOn||book!=original||state.Current!=original.Id)throw new Exception("Inactive right close");
 Log("Unsplit, switch, close left and right OK");Close();return;}

 for(int i=1;i<20;i++){string f=Path.GetFullPath("work/test"+i+".pdf");File.Copy(path,f,true);state.Books.Add(new Book{FileName=f});g.Files.Add(state.Books.Last().Id);}
 OpenGroup(g);await Ready();
 if(layout.Text!="1 page"||tiles[0].Box.Width<800)throw new Exception("Single label");
 layout.PerformClick();await Ready();
 if(layout.Text!="2 pages"||tiles[1].Box.Left<=tiles[0].Box.Left||tiles[1].Box.Top!=tiles[0].Box.Top)throw new Exception("Spread label");
 Log("Layout labels match rendered pages");
 if(tiles.Count<2)throw new Exception("Two pages");
 SetMode(2);Down(canvas,new MouseEventArgs(MouseButtons.Left,1,tiles[0].Box.X+45,89,0));MovePen(canvas,new MouseEventArgs(MouseButtons.Left,1,tiles[0].Box.X+277,89,0));Finish();
 if(tiles[0].Ink.Count!=1)throw new Exception("Ink");
 Erase(tiles[0],tiles[0].Ink[0].Points[0]);if(tiles[0].Ink.Count!=0)throw new Exception("Erase");
 undoButton.PerformClick();
 rotateRight.PerformClick();await Ready();
 if(book.Turns!=1||tiles[0].Box.Width<=tiles[0].Box.Height||tiles[0].Image.Width<=tiles[0].Image.Height)throw new Exception("Right rotation");
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,ClientRectangle);pic.Save("work/right.png");}
 rotateLeft.PerformClick();await Ready();if(book.Turns!=0)throw new Exception("Reset");
 rotateLeft.PerformClick();await Ready();
 if(book.Turns!=3)throw new Exception("Left");
 var tile=tiles[0];var pt=tile.Ink[0].Points[0];var xy=new[]{pt};using(var matrix=PageMatrix(tile))matrix.TransformPoints(xy);
 if(!Hit(tile.Ink[0],Local(tile,Point.Round(xy[0]))))throw new Exception("Rotated markup");
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,ClientRectangle);pic.Save("work/left.png");}
 rotateRight.PerformClick();await Ready();Log("Both directions and annotation mapping OK");
 ScrollBy(70);Persist();Log("20 tabs, spread");
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,new Rectangle(0,0,Width,Height));pic.Save("work/ui.png");}
 var id=book.Id;CloseTabs(g.Files);if(state.Tabs.Count!=0)throw new Exception("Close");OpenGroup(g);await Ready();Persist();
 state=Read<Session>("session");index.Clear();sideKey=null;Switch(state.Current);await Ready();
 if(book.Id!=id||state.Tabs.Count!=20||tiles[0].Ink.Count!=1||book.Cols!=2||book.Offset<=0)throw new Exception("Restore");
 Log("Restore OK");
 for(int i=0;i<20;i++){Switch(state.Tabs[i]);await Ready();if(i%5==4)Log("Switched "+(i+1));}
 Switch(id);await Ready();Log("After cycling 20 tabs");if(args.Contains("--zoom")){ZoomBy(3);await Ready();Log("300 percent spread");ZoomBy(0);await Ready();}
 if(args.Contains("--drag")){
 var all=state.Tabs.ToList();state.Groups.Clear();Bars();
 int start=Slot(0)/2,end=LeftOf(1)+Slot(1)*3/4;
 Simulate("Down",start);insertOnly=true;Simulate("Move",end);Simulate("Up",end);
 if(state.Tabs[1]!=all[0]||state.Groups.Count!=0)throw new Exception("Shift reorder");
 Nudge(all[0],-1);if(state.Tabs[0]!=all[0])throw new Exception("Nudge");
 Log("Reorder without grouping OK");
 DragTest(0,1,0);
 if(state.Groups.Count!=1||state.Groups[0].Files.Count!=2)throw new Exception("Pair drag");
 DragTest(3,0,0);
 if(state.Groups[0].Files.Count!=3)throw new Exception("Join drag");
 DragTest(1,3,1);
 if(state.Tabs[2]!=all[2])throw new Exception("Reorder drag");
 Simulate("Down",20);Simulate("Up",20);
 if(shown.Count!=18)throw new Exception("Fold");
 Simulate("Down",20);Simulate("Up",20);
 DragTest(2,4,1);
 if(state.Groups[0].Files.Count!=2)throw new Exception("Detach");
 DragTest(0,4,1);
 if(shown.IndexOf("#"+state.Groups[0].Id)!=2)throw new Exception("Group move");
 Log("Drag, reorder, fold, detach, move group OK");
 int ix=shown.IndexOf("#"+state.Groups[0].Id)+2;
 int xx=LeftOf(ix)+Slot(ix)/2;string pulled=shown[ix];
 Simulate("Down",xx);Simulate("Move",xx+23);Simulate("Up",xx+23);
 if(GroupOf(pulled)!=null)throw new Exception("Short pull");
 Log("Short pull OK");
 Width=720;await Ready();
 using(var pic=new Bitmap(Width,Height)){DrawToBitmap(pic,new Rectangle(0,0,Width,Height));pic.Save("work/small.png");}
 if(tools.Controls.Cast<Control>().Any(c=>c.Visible&&c.Right>tools.Width))throw new Exception("Toolbar overflow");
 Log("Compact OK");
 }
 }catch(Exception e){File.AppendAllText("work/results",e.ToString());}
 Close();
 }
 void Log(string s){File.AppendAllText("work/results",s+" "+System.Diagnostics.Process.GetCurrentProcess().WorkingSet64/1048576+" MiB\r\n");}
 #if TEST
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
 #endif
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [STAThread]static void Main(string[] input){
 args=input;test=false;
 #if TEST
 test=input.Contains("--selftest");
 #endif
 if(test)root=Path.GetFullPath("work/trial"+Guid.Parse(input[1]).ToString("N"));
 using(var mutex=new System.Threading.Mutex(false,test?Guid.NewGuid().ToString():"Local\\FolioReaderSingle")){
 if(!mutex.WaitOne(0)){MessageBox.Show("Folio is already open. Drop the files into its window.");return;}
 SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 try{Application.Run(new Folio());}catch(Exception e){if(test)File.AppendAllText("work/results",e.ToString());else MessageBox.Show(e.Message);}
 }}
}


partial class Folio{
 readonly Panel noteDock=new Panel{Dock=DockStyle.Right,Width=386,Visible=false};
 readonly Splitter noteDivider=new Splitter{Dock=DockStyle.Right,Width=5,Visible=false,MinSize=274,MinExtra=288,BackColor=Color.FromArgb(60,65,73)};
 readonly Timer noteTimer=new Timer{Interval=450};
 readonly Color paper=Color.FromArgb(24,26,30),ink=Color.FromArgb(235,238,243);
 Notebook notebook;
 Panel notePanel,taskRows,taskViewport;
 NoteRail noteRail,taskRail;
 // The editor works in wrapped lines. The checklist moves in pixels.
 int FirstLine(){return (int)SendMessage(editor.Handle,0xCE,IntPtr.Zero,IntPtr.Zero);}
 int LineCount(){return (int)SendMessage(editor.Handle,0xBA,IntPtr.Zero,IntPtr.Zero);}
 int VisibleLines(){
 // The Windows edit control rounds line spacing differently from Font.Height.
 int second=editor.GetFirstCharIndexFromLine(1);
 int pitch=second<0?0:editor.GetPositionFromCharIndex(second).Y-editor.GetPositionFromCharIndex(0).Y;
 return Math.Max(1,editor.ClientSize.Height/(pitch>0?pitch:editor.Font.Height));
 }
 void ScrollEditor(int line){
 SendMessage(editor.Handle,0xB6,IntPtr.Zero,(IntPtr)(line-FirstLine()));
 noteRail.Invalidate();
 }
 [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
 bool IMessageFilter.PreFilterMessage(ref Message m){
 if(taskView!=null&&SplitOn&&m.Msg==0x201&&taskSection.Contains(Control.FromChildHandle(m.HWnd)))ActivatePane(taskView);
 if(m.Msg!=0x20A||(!notePanel.Visible&&!taskSection.Visible))return false;
 var point=new Point(unchecked((int)m.LParam.ToInt64()));
 var target=Control.FromChildHandle(WindowFromPoint(point));
 return RouteWheel(target,unchecked((short)(m.WParam.ToInt64()>>16)));
 }
 bool RouteWheel(Control target,int delta){
 if(target==null)return false;
 var list=documentMode?taskPage:taskSection;
 if(target==list||list.Contains(target))taskRail.Wheel(delta,24);
 else if(notePanel.Contains(target))noteRail.Wheel(delta,1);
 else return false;
 return true;
 }
 sealed class NoteRail:Sheet{
 readonly Func<int> total,page,position;
 readonly Action<int> move;
 int grab;
 double remainder;
 bool hot;
 public NoteRail(string name,Func<int> extent,Func<int> visible,Func<int> offset,Action<int> scroll){
 total=extent;page=visible;position=offset;move=scroll;
 AccessibleName=name;AccessibleRole=AccessibleRole.ScrollBar;
 Dock=DockStyle.Right;Width=18;TabStop=false;SetStyle(ControlStyles.Selectable,false);
 }
 int Max{get{return Math.Max(0,total()-page());}}
 int Length{get{return Math.Min(Math.Max(1,Height-8),Math.Max(28,(int)(Height*(double)page()/Math.Max(1,total()))));}}
 int TopY{get{return (int)Math.Round((Height-Length)*(double)position()/Math.Max(1,Max));}}
 public void Go(int value){
 int n=Math.Max(0,Math.Min(Max,value));if(n!=position())move(n);Invalidate();
 }
 public void Wheel(int delta,int unit){
 int lines=SystemInformation.MouseWheelScrollLines;
 if(Math.Sign(delta)==Math.Sign(remainder))remainder=0;
 remainder-=delta*(lines<0?page():(double)lines*unit)/120;
 int step=(int)remainder;remainder-=step;
 if(step!=0)Go(position()+step);
 }
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);if(Max==0||Height<10)return;
 var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 int w=hot||Capture?10:6;
 if(hot||Capture)Round(g,new Rectangle(4,0,10,Height),Color.FromArgb(43,49,58),10);
 Round(g,new Rectangle((Width-w)/2,TopY,w,Length),Capture?Color.FromArgb(142,199,255):hot?Color.FromArgb(172,190,212):Color.FromArgb(112,128,148),Math.Min(w,Length));
 }
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){
 if(e.Button!=MouseButtons.Left||Max==0){Capture=false;return;}
 grab=e.Y-TopY;
 if(grab<0||grab>=Length){Capture=false;Go(position()+(grab<0?-page():page()));}
 else Capture=true;
 Invalidate();
 }
 protected override void OnMouseMove(MouseEventArgs e){
 if(Capture&&e.Button==MouseButtons.Left)Go((int)Math.Round((e.Y-grab)*(double)Max/Math.Max(1,Height-Length)));
 }
 protected override void OnMouseUp(MouseEventArgs e){Capture=false;Invalidate();}
 }
 Panel taskSection;
 TextBox editor,draft;
 Button notesButton,pop,clearTasksButton;
 Font completedTaskFont;
 Label savedNote,taskTitle;
 Form noteWindow;
 bool dirtyNotes;
 void FitNotes(){
 if(!noteDock.Visible||WindowState==FormWindowState.Minimized)return;
 int limit=ClientSize.Width-Padding.Horizontal-293;
 side.Visible=state.Sidebar&&limit>=side.Width+274;
 noteDock.Width=Math.Max(274,Math.Min(noteDock.Width,limit-(side.Visible?side.Width:0)));
 }
 void ChangeNotes(){
 dirtyNotes=true;savedNote.Text="Saving...";
 noteTimer.Stop();noteTimer.Start();
 }
 bool FlushNotes(){
 noteTimer.Stop();
 if(!dirtyNotes)return true;
 dirtyNotes=!Save("notebook",notebook);
 savedNote.Text=dirtyNotes?"Unsaved":"Saved locally";
 return !dirtyNotes;
 }
 Button NoteButton(string text,int width,Action action){
 var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,ForeColor=accent,BackColor=paper,Width=width,Dock=DockStyle.Right,Cursor=Cursors.Hand,Font=bold};
 b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=select;
 b.Click+=delegate{action();};return b;
 }
 Label NoteLabel(string text){
 return new Label{Dock=DockStyle.Fill,Text=text,Font=bold,TextAlign=ContentAlignment.MiddleLeft,ForeColor=ink};
 }
 TextBox NoteField(string name,string text){
 return new TextBox{AccessibleName=name,Text=text,BackColor=paper,ForeColor=ink,BorderStyle=BorderStyle.None,Dock=DockStyle.Fill,MaxLength=0};
 }
 void CountTasks(){
 listPicker.Text=(documentMode?"":"  \u25BE   ")+CurrentList.Name;
 listPicker.AccessibleName="Switch list: "+CurrentList.Name;
 tip.SetToolTip(listPicker,"Switch list: "+CurrentList.Name);
 var count=TaskCount(CurrentList);
 taskTitle.Text="To-do   "+count;
 nextOpen.Enabled=CurrentList.Tasks.Any(t=>t.Heading==0&&!t.Done);
 if(pageCount!=null)pageCount.Text=count+" complete";
 if(progressLine!=null)progressLine.Invalidate();
 clearTasksButton.Enabled=CurrentList.Tasks.Count>0;
 }
 void ClearTasks(){
 if(CurrentList.Tasks.Count==0)return;
 if(MessageBox.Show(taskSection.FindForm(),"Clear all tasks and headings from \""+CurrentList.Name+"\"? This includes unfinished tasks.",
 "Folio",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
 draft.Focus();
 CurrentList.Tasks.Clear();
 ResetTasks(0);ChangeNotes();
 }
 void StyleTask(TextBox field,bool done){
 field.Font=done?(documentMode?pageDoneFont:completedTaskFont):BodyFont;
 field.ForeColor=done?Color.DarkGray:ink;
 }
 void AddTask(){
 if(draft.Text.Trim().Length>0){
 var task=TaskPaste.FromLine(draft.Text.Trim());
 CurrentList.Tasks.Add(task);draft.Clear();ResetTasks(int.MaxValue);ChangeNotes();
 }
 draft.Focus();
 }
 void BuildNotes(){
 notePanel=new Panel{Dock=DockStyle.Fill,BackColor=paper,Padding=new Padding(14,6,14,6),Font=Font};
 taskMeasure.Font=taskFont;
 completedTaskFont=new Font(taskFont,FontStyle.Strikeout);
 InitPageFonts();
 BuildFormatting();
 notePanel.Disposed+=delegate{taskMeasure.Dispose();taskFont.Dispose();completedTaskFont.Dispose();DisposePageFonts();};
 var header=new Panel{Dock=DockStyle.Top,Height=40};
 var close=NoteButton("×",30,()=>{if(noteWindow!=null)noteWindow.Close();else ToggleNotes();});
 close.AccessibleName="Close notes";
 pop=NoteButton("Pop out",78,MoveNotes);
 header.Controls.AddRange(new Control[]{NoteLabel("Notes"),pop,close});
 var sections=new SplitContainer{Size=new Size(300,420),Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,SplitterDistance=149,SplitterWidth=5,BackColor=Color.FromArgb(52,56,63),Panel1MinSize=60,Panel2MinSize=181,TabStop=false};
 noteSections=sections;
 taskSection=new Panel{Dock=DockStyle.Fill,BackColor=paper,Font=Font};
 sections.Panel2.Controls.Add(taskSection);
 sections.Panel1.BackColor=sections.Panel2.BackColor=paper;
 sections.Panel1.Padding=new Padding(2,9,2,8);
 editor=NoteField("Notes",notebook.Text);editor.Multiline=true;editor.AcceptsReturn=true;
 editor.Font=new Font("Segoe UI",16,GraphicsUnit.Pixel);
 editor.Select(0,0);
 noteRail=new NoteRail("Scroll notes",LineCount,VisibleLines,FirstLine,ScrollEditor);
 editor.TextChanged+=delegate{notebook.Text=editor.Text;ChangeNotes();noteRail.Invalidate();};
 editor.Resize+=delegate{noteRail.Invalidate();};
 editor.KeyUp+=delegate{noteRail.Invalidate();};
 editor.MouseUp+=delegate{noteRail.Invalidate();};
 editor.GotFocus+=delegate{noteRail.Invalidate();};
 sections.Panel1.Controls.AddRange(new Control[]{editor,noteRail});
 taskHeader=new Panel{Dock=DockStyle.Top,Height=38};
 taskTitle=NoteLabel("");
 var newList=NoteButton("+ New list",85,()=>NameList(true));
 clearTasksButton=NoteButton("Clear all",72,ClearTasks);
 clearTasksButton.AccessibleName="Clear all tasks";
 taskHeader.Controls.AddRange(new Control[]{taskTitle,newList,clearTasksButton});
 var listBar=ListBar();
 CountTasks();
 progressLine=new Panel{Dock=DockStyle.Top,Height=3,BackColor=Color.FromArgb(45,51,60)};
 progressLine.Paint+=DrawTaskProgress;
 progressLine.Resize+=delegate{progressLine.Invalidate();};
 entry=new Panel{Dock=DockStyle.Top,Height=40,BackColor=select,Padding=new Padding(1)};
 var input=new Panel{Dock=DockStyle.Fill,Padding=new Padding(9,8,3,2),BackColor=paper};
 draft=NewTaskField("New task",CurrentList.Draft);input.Controls.Add(draft);
 tip.SetToolTip(draft,"Type a task or paste a list (Ctrl+V)");
 draft.TextChanged+=delegate{CurrentList.Draft=draft.Text;ResizeDraft();ChangeNotes();};
 draft.Resize+=delegate{ResizeDraft();};
 taskSection.Resize+=delegate{ResizeDraft();};
 draft.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;AddTask();}};
 addTaskButton=NoteButton("+ Add",64,AddTask);addTaskButton.BackColor=select;
 headingButton=NoteButton("+ Heading",95,HeadingMenu);
 headingButton.Visible=false;
 headingButton.AccessibleName="Add heading or subheading";
 tip.SetToolTip(headingButton,"Add heading or subheading");
 addTaskButton.AccessibleName="Add task";
 entry.Controls.AddRange(new Control[]{input,addTaskButton,headingButton});
 var taskArea=new Panel{Dock=DockStyle.Fill};
 taskViewport=new Panel{Dock=DockStyle.Fill};
 taskRows=new Panel{Padding=new Padding(0,6,0,0)};
 taskRail=new NoteRail("Scroll tasks",()=>TaskExtent,()=>taskViewport.Height,()=>taskOffset,n=>{taskOffset=n;DisplayTasks(false);});
 taskViewport.Controls.Add(taskRows);
 taskViewport.MouseDown+=delegate{draft.Focus();};
 taskRows.MouseDown+=delegate{draft.Focus();};
 taskViewport.Resize+=delegate{LayoutTasks();};
 taskViewport.VisibleChanged+=delegate{LayoutTasks();};
 taskArea.Controls.AddRange(new Control[]{taskViewport,taskRail});
 taskSection.Controls.AddRange(new Control[]{taskArea,entry,formatBar,listBar,taskHeader,progressLine});
 LayoutTasks();
 savedNote=NoteLabel("Local notebook");savedNote.ForeColor=Color.Silver;savedNote.Font=Font;
 var footer=taskFooter=new Panel{Dock=DockStyle.Bottom,Height=31,BackColor=paper};
 savedNote.Dock=DockStyle.Fill;
 undoPaste=NoteButton("Undo paste",139,UndoTaskPaste);undoPaste.Visible=false;
 undoPaste.VisibleChanged+=delegate{SizePageControls();};
 pageCount=NoteLabel("");pageCount.Dock=DockStyle.Right;pageCount.Width=155;
 pageCount.TextAlign=ContentAlignment.MiddleRight;pageCount.Visible=false;
 footer.Controls.AddRange(new Control[]{savedNote,undoPaste,pageCount});
 notePanel.Controls.AddRange(new Control[]{sections,header,footer});
 noteDock.Controls.Add(notePanel);
 noteTimer.Tick+=delegate{FlushNotes();};
 Application.AddMessageFilter(this);
 FormClosed+=delegate{Application.RemoveMessageFilter(this);};
 }
 void ShowDock(bool show){
 noteDock.Visible=noteDivider.Visible=show;
 if(show){FitNotes();editor.Focus();}
 else{side.Visible=state.Sidebar;Active.canvas.Focus();}
 notesButton.BackColor=show?select:Color.FromArgb(38,38,38);
 }
 void ToggleNotes(){
 if(noteWindow!=null){
 if(noteWindow.WindowState==FormWindowState.Minimized)noteWindow.WindowState=FormWindowState.Normal;
 noteWindow.Activate();editor.Focus();return;
 }
 if(!EnsureNotebook())return;
 if(noteDock.Visible&&!FlushNotes())return;
 ShowDock(!noteDock.Visible);
 }
 void MoveNotes(){
 if(noteWindow!=null){
 var old=noteWindow;noteWindow=null;noteDock.Controls.Add(notePanel);old.Dispose();
 pop.Text="Pop out";ShowDock(true);Activate();editor.Focus();return;
 }
 noteWindow=new Form{Text="Folio Notes",Icon=Icon,Font=Font,BackColor=paper,ForeColor=ink,MinimumSize=new Size(300,370),Size=new Size(410,580),StartPosition=FormStartPosition.CenterScreen};
 pop.Text="Dock";noteWindow.Controls.Add(notePanel);ShowDock(false);
 noteWindow.FormClosing+=(s,e)=>{
 if(!FlushNotes()){e.Cancel=true;return;}
 noteDock.Controls.Add(notePanel);pop.Text="Pop out";noteWindow=null;
 };
 noteWindow.Show();editor.Focus();
 }
}
