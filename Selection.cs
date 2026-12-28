using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using CancelSource=System.Threading.CancellationTokenSource;

partial class Folio {
 const int SelectMode=5;
 sealed class Layer {
  public readonly CancelSource Cancel=new CancelSource();
  public PageText Text;
 }
 readonly Dictionary<int,Layer> layers=new Dictionary<int,Layer>();
 struct SpanOnPage {
  public PageText Text;
  public int Start,End;
 }
 readonly SortedDictionary<int,SpanOnPage> selection=new SortedDictionary<int,SpanOnPage>();
 int anchorPage=-1,focusPage=-1;
 PointF anchorPoint,focusPoint;
 bool selecting,wordSelect,pageSelect,extended,copyPending;
 readonly Timer textScroll=new Timer{Interval=35};
 void ScrollSelection(object sender,EventArgs e){
  if(!selecting||!canvas.Capture){textScroll.Stop();return;}
  int y=canvas.PointToClient(Cursor.Position).Y;
  int shift=y<15?y-15:y>canvas.Height-15?y-canvas.Height+15:0;
  if(shift==0){textScroll.Stop();return;}
  ScrollBy(Math.Sign(shift)*Math.Min(48,6+Math.Abs(shift)/2));
 }
 Point startPixel;
 bool CanSelectText {get{return engine!=null&&!engine.IsImage;}}
 void ResetSelection(){
  textScroll.Stop();
  if(selecting){selecting=false;canvas.Capture=false;}
  anchorPage=focusPage=-1;
  wordSelect=pageSelect=extended=copyPending=false;
  selection.Clear();canvas.Invalidate();UpdateCopy();
 }
 void ReleaseText(){
  foreach(var layer in layers.Values)layer.Cancel.Cancel();
  layers.Clear();ResetSelection();
 }
 void UpdateCopy(){
  if(Active!=this||Root.size==null)return;
  Root.modes[SelectMode].Enabled=CanSelectText;
  if(mode==SelectMode)canvas.Cursor=CanSelectText?Cursors.IBeam:Cursors.Hand;
  if(mode!=SelectMode)return;
  Root.size.Enabled=selection.Count>0;
  Root.size.ForeColor=Root.accent;
 }
 void RefreshText(){
  if(mode!=SelectMode||!CanSelectText)return;
  // Keep only visible pages and the current selection. A jump never indexes an entire book.
  foreach(int n in layers.Keys.ToList()){
   if(tiles.Any(t=>t.Index==n)||selection.ContainsKey(n)||
      (n>=Math.Min(anchorPage,focusPage)&&n<=Math.Max(anchorPage,focusPage)))continue;
   layers[n].Cancel.Cancel();layers.Remove(n);
  }
  foreach(var tile in tiles)if(!layers.ContainsKey(tile.Index))ReadLayer(tile.Index);
 }
 async void ReadLayer(int n){
  var layer=new Layer();layers.Add(n,layer);
  var path=book.FileName;var token=layer.Cancel.Token;
  try{
   // Let Windows complete the initial render before another decoder reads the page.
   while(rendering)await Task.Delay(15,token);
   var text=await Task.Run(()=>PdfText.Read(path,n,token),token);
   if(token.IsCancellationRequested||canvas.IsDisposed)return;
   layer.Text=text;
   if(anchorPage>=0&&n>=Math.Min(anchorPage,focusPage)&&n<=Math.Max(anchorPage,focusPage))ResolveSelection();
   canvas.Invalidate();
  }catch(OperationCanceledException){}
 }
 void DrawSelection(Graphics g,Tile tile){
  SpanOnPage span;
  if(selection.TryGetValue(tile.Index,out span))span.Text.Paint(g,span.Start,span.End);
 }
 void DrawSelectionNotice(Graphics g){
  if(mode!=SelectMode||!CanSelectText||tiles.Count==0)return;
  int n=tiles.Any(t=>t.Index==focusPage)?focusPage:tiles[0].Index;
  Layer layer;
  if(!layers.TryGetValue(n,out layer))return;
  string hint=layer.Text==null?"Reading text…":layer.Text.Notice;
  if(hint==null&&layer.Text.Scanned)hint="Scanned page · Check copied text";
  if(hint==null)return;
  Size measured=TextRenderer.MeasureText(hint,Font);
  var bounds=new Rectangle(8,canvas.Height-40,Math.Min(measured.Width+22,canvas.Width-16),31);
  Round(g,bounds,Color.FromArgb(225,30,34,42),10);
  TextRenderer.DrawText(g,hint,Font,bounds,Color.WhiteSmoke,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
 }
 void BeginSelection(MouseEventArgs e){
  if(!CanSelectText)return;
  if(e.Button==MouseButtons.Right){
   if(selection.Count>0){
    var menu=new ContextMenuStrip{BackColor=bar,ForeColor=ForeColor,ShowImageMargin=false,Renderer=new DarkMenu()};
    Item(menu,"Copy    Ctrl+C",CopySelection);
    menu.Closed+=delegate{canvas.BeginInvoke(new Action(menu.Dispose));};
    menu.Show(canvas,e.Location);
   }
   return;
  }
  if(e.Button!=MouseButtons.Left)return;
  ResetSelection();RefreshText();
  var t=tiles.Find(v=>v.Box.Contains(e.Location));if(t==null)return;
  startPixel=e.Location;
  anchorPage=focusPage=t.Index;anchorPoint=focusPoint=Local(t,e.Location);
  wordSelect=e.Clicks>=2;selecting=true;canvas.Capture=true;
  ResolveSelection();
 }
 void ExtendSelection(Point p){
  if(!selecting||tiles.Count==0)return;
  if(!extended&&Math.Abs(p.X-startPixel.X)+Math.Abs(p.Y-startPixel.Y)<3)return;
  textScroll.Enabled=p.Y<15||p.Y>canvas.Height-15;
  var t=tiles.Find(v=>v.Box.Contains(p));
  if(t==null){
   t=tiles.OrderBy(v=>Math.Max(0,Math.Max(v.Box.Left-p.X,p.X-v.Box.Right))+
                      Math.Max(0,Math.Max(v.Box.Top-p.Y,p.Y-v.Box.Bottom))).First();
  }
  focusPage=t.Index;focusPoint=Local(t,p);extended=true;wordSelect=false;
  ResolveSelection();
 }
 void SelectPage(){
  if(!CanSelectText||tiles.Count==0)return;
  int chosen=anchorPage;
  ResetSelection();RefreshText();
  var tile=tiles.Find(t=>t.Index==chosen)??tiles.OrderByDescending(t=>Rectangle.Intersect(t.Box,canvas.ClientRectangle).Height).First();
  anchorPage=focusPage=tile.Index;pageSelect=true;ResolveSelection();
 }
 void ResolveSelection(){
  BuildSelection();
  UpdateCopy();canvas.Invalidate();
  if(copyPending&&selection.Count>0){copyPending=false;CopySelection();}
 }
 void BuildSelection(){
  selection.Clear();
  if(anchorPage<0||(!wordSelect&&!pageSelect&&!extended))return;
  int first=Math.Min(anchorPage,focusPage),lastPage=Math.Max(anchorPage,focusPage);
  for(int n=first;n<=lastPage;n++)if(!layers.ContainsKey(n)||layers[n].Text==null)return;
  var start=layers[anchorPage].Text;var end=layers[focusPage].Text;
  int a=pageSelect?0:start.Hit(anchorPoint,false);
  int b=pageSelect?start.Items.Count-1:end.Hit(focusPoint,true);
  if(a<0||b<0)return;
  if(wordSelect){
   b=a;
   while(a>0&&!start.Items[a-1].Space)a--;
   while(b+1<start.Items.Count&&!start.Items[b+1].Space)b++;
  }
  if(anchorPage>focusPage||(anchorPage==focusPage&&a>b)){int temp=a;a=b;b=temp;}
  for(int n=first;n<=lastPage;n++){
   var text=layers[n].Text;
   int lo=n==first?a:0,hi=n==lastPage?b:text.Items.Count-1;
   if(lo<=hi)selection[n]=new SpanOnPage{Text=text,Start=lo,End=hi};
  }
 }
 #if TEST
 string copiedForTest;
 #endif
 void CopySelection(){
  if(Active!=this||mode!=SelectMode)return;
  if(selection.Count==0){
   copyPending=anchorPage>=0&&(wordSelect||pageSelect||extended)&&layers.Any(pair=>pair.Value.Text==null);
   return;
  }
  string text=String.Join(Environment.NewLine,selection.Values.Select(v=>v.Text.Slice(v.Start,v.End)));
  if(String.IsNullOrWhiteSpace(text))return;
  var data=new DataObject();data.SetText(text,TextDataFormat.UnicodeText);
  #if TEST
  // Check the actual data object without replacing the user's clipboard.
  if(test){copiedForTest=data.GetText(TextDataFormat.UnicodeText);return;}
  #endif
  try{
   Clipboard.SetDataObject(data,true,5,40);
   Root.tip.Show("Copied",Root.size,0,Root.size.Height,1000);
  }catch(System.Runtime.InteropServices.ExternalException){
   Root.tip.Show("Clipboard busy. Try again.",Root.size,0,Root.size.Height,2200);
  }
 }
}
