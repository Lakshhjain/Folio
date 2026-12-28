using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Storage.Streams;
using System.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

// Positions are in the same unrotated 1000-unit space used for ink.
sealed class PageText {
 internal struct Glyph {
  public string Value;
  public RectangleF Box;
  public bool Space {get{return String.IsNullOrWhiteSpace(Value);}}
 }
 public readonly List<Glyph> Items=new List<Glyph>();
 public string Notice;
 public bool Scanned;

 public int Hit(PointF point,bool extend) {
  int best=-1;
  double score=Double.MaxValue;
  for(int i=0;i<Items.Count;i++){
   var r=Items[i].Box;
   if(r.Width<=0||r.Height<=0||Items[i].Space)continue;
   float dx=Math.Max(0,Math.Max(r.Left-point.X,point.X-r.Right));
   float dy=Math.Max(0,Math.Max(r.Top-point.Y,point.Y-r.Bottom));
   if(!extend&&(dy>Math.Min(9,r.Height*.4f)||dx>Math.Max(6,Math.Min(22,r.Height))))continue;
   // Prefer the current line when the drag extends past its last character.
   double d=dx*dx+dy*dy*16+(dy>0?4000:0);
   if(d<score){best=i;score=d;if(d==0)break;}
  }
  return best;
 }
 public string Slice(int lo,int hi) {
  var text=new System.Text.StringBuilder();
  for(int i=lo;i<=hi;i++)text.Append(Items[i].Value);
  return text.ToString().Trim().Replace("\r\n","\n").Replace("\r","\n").Replace("\n","\r\n");
 }
 public void Paint(Graphics g,int lo,int hi){
  using(var brush=new SolidBrush(Color.FromArgb(100,43,137,255))){
   RectangleF run=RectangleF.Empty;
   for(int i=lo;i<=hi;i++){
    var box=Items[i].Box;
    if(box.Width<=0||box.Height<=0)continue;
    if(run.Width>0&&Math.Abs(box.Top-run.Top)<.25f*Math.Min(run.Height,box.Height)&&
       box.Left<=run.Right+box.Height*.6f&&box.Right>=run.Left-box.Height*.6f)
     run=RectangleF.Union(run,box);
    else{
     if(run.Width>0)g.FillRectangle(brush,run);
     run=box;
    }
   }
   if(run.Width>0)g.FillRectangle(brush,run);
  }
 }
}

static class PdfText {
 const string Lib="FolioPdfium7999.dll";
 [StructLayout(LayoutKind.Sequential)] struct Rect {public float Left,Top,Right,Bottom;}
 [DllImport(Lib)] static extern void FPDF_InitLibrary();
 [DllImport(Lib)] static extern IntPtr FPDF_LoadMemDocument64(IntPtr data,UIntPtr size,IntPtr password);
 [DllImport(Lib)] static extern void FPDF_CloseDocument(IntPtr doc);
 [DllImport(Lib)] static extern uint FPDF_GetDocUserPermissions(IntPtr doc);
 [DllImport(Lib)] static extern IntPtr FPDF_LoadPage(IntPtr doc,int index);
 [DllImport(Lib)] static extern void FPDF_ClosePage(IntPtr page);
 [DllImport(Lib)] static extern float FPDF_GetPageWidthF(IntPtr page);
 [DllImport(Lib)] static extern float FPDF_GetPageHeightF(IntPtr page);
 [DllImport(Lib)] static extern int FPDF_PageToDevice(IntPtr page,int x,int y,int w,int h,int turns,double px,double py,out int dx,out int dy);
 [DllImport(Lib)] static extern IntPtr FPDFText_LoadPage(IntPtr page);
 [DllImport(Lib)] static extern void FPDFText_ClosePage(IntPtr text);
 [DllImport(Lib)] static extern int FPDFText_CountChars(IntPtr text);
 [DllImport(Lib)] static extern uint FPDFText_GetUnicode(IntPtr text,int i);
 [DllImport(Lib)] static extern int FPDFText_GetLooseCharBox(IntPtr text,int i,out Rect r);
 [DllImport(Lib)] static extern int FPDFText_GetCharBox(IntPtr text,int i,out double left,out double right,out double bottom,out double top);
 [DllImport(Lib)] static extern IntPtr FPDFBitmap_Create(int w,int h,int alpha);
 [DllImport(Lib)] static extern void FPDFBitmap_Destroy(IntPtr bmp);
 [DllImport(Lib)] static extern void FPDFBitmap_FillRect(IntPtr bmp,int x,int y,int w,int h,uint color);
 [DllImport(Lib)] static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bmp);
 [DllImport(Lib)] static extern void FPDF_RenderPageBitmap(IntPtr bmp,IntPtr page,int x,int y,int w,int h,int rotation,int flags);

 // PDFium calls are serialized, including calls from the other split pane.
 static readonly object gate=new object();
 static bool initialized;
 public static PageText Read(string path,int index,CancellationToken cancel){
  try{
   lock(gate){
    cancel.ThrowIfCancellationRequested();
    if(!initialized){FPDF_InitLibrary();initialized=true;}
    // Read-only mapping handles Unicode paths and avoids copying a whole book into managed memory.
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
    using(var map=MemoryMappedFile.CreateFromFile(stream,null,0,MemoryMappedFileAccess.Read,null,HandleInheritability.None,true))
    using(var view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
     var doc=FPDF_LoadMemDocument64(view.SafeMemoryMappedViewHandle.DangerousGetHandle(),(UIntPtr)view.Capacity,IntPtr.Zero);
     if(doc==IntPtr.Zero)return new PageText{Notice="Could not read this PDF's text."};
     try{
      if((FPDF_GetDocUserPermissions(doc)&16)==0)return new PageText{Notice="Copying is restricted in this PDF."};
      var page=FPDF_LoadPage(doc,index);
      if(page==IntPtr.Zero)return new PageText{Notice="Could not read this page."};
      try{
       float ratio=FPDF_GetPageHeightF(page)/FPDF_GetPageWidthF(page);
       if(!(ratio>0&&ratio<1000))return new PageText{Notice="Unsupported page size."};
       var result=Extract(page,ratio,cancel);
       cancel.ThrowIfCancellationRequested();
       if(result.Items.Exists(c=>!c.Space&&c.Box.Width>0))return result;
       return Recognize(page,ratio);
      }finally{FPDF_ClosePage(page);}
     }finally{FPDF_CloseDocument(doc);}
    }
   }
  }catch(OperationCanceledException){throw;}
  catch(DllNotFoundException){return new PageText{Notice="Missing "+Lib+" beside Folio.exe."};}
  catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);return new PageText{Notice="Could not read text on this page."};}
 }
 static PageText Extract(IntPtr page,float ratio,CancellationToken cancel){
  var result=new PageText();
  int height=(int)Math.Round(100000*ratio);
  var text=FPDFText_LoadPage(page);
  if(text==IntPtr.Zero)return result;
  try{
   int n=FPDFText_CountChars(text);
   for(int i=0;i<n;i++){
    if((i&255)==0)cancel.ThrowIfCancellationRequested();
    uint u=FPDFText_GetUnicode(text,i);
    if(u==0||u>0x10ffff||u==0xffff||u==0xfffe)continue;
    var ch=new PageText.Glyph{Value=u<65536?((char)u).ToString():Char.ConvertFromUtf32((int)u)};
    if(!ch.Space){
     Rect r;double l,t,b,rt;
     if(FPDFText_GetLooseCharBox(text,i,out r)!=0&&r.Left!=r.Right&&r.Top!=r.Bottom){
      l=r.Left;t=r.Top;b=r.Bottom;rt=r.Right;
     }else FPDFText_GetCharBox(text,i,out l,out rt,out b,out t);
     int x1,y1,x2,y2;
     if(FPDF_PageToDevice(page,0,0,100000,height,0,l,t,out x1,out y1)!=0&&
        FPDF_PageToDevice(page,0,0,100000,height,0,rt,b,out x2,out y2)!=0)
      ch.Box=RectangleF.FromLTRB(Math.Min(x1,x2)/100f,Math.Min(y1,y2)/100f,Math.Max(x1,x2)/100f,Math.Max(y1,y2)/100f);
    }
    result.Items.Add(ch);
   }
  }finally{FPDFText_ClosePage(text);}
  return result;
 }
 // Only image-only PDF pages go through local Windows OCR. Keep the bitmap bounded.
 static PageText Recognize(IntPtr page,float ratio){
  var engine=OcrEngine.TryCreateFromUserProfileLanguages();
  if(engine==null)return new PageText{Notice="No text layer. Windows text recognition is unavailable."};
  int max=(int)Math.Min(2200u,OcrEngine.MaxImageDimension);
  int w=Math.Max(1,(int)Math.Min(1650,max/ratio)),h=Math.Max(1,(int)(w*ratio));
  byte[] data=new byte[4*w*h];
  var bmp=FPDFBitmap_Create(w,h,1);
  if(bmp==IntPtr.Zero)throw new OutOfMemoryException();
  try{
   FPDFBitmap_FillRect(bmp,0,0,w,h,0xffffffff);
   FPDF_RenderPageBitmap(bmp,page,0,0,w,h,0,0);
   Marshal.Copy(FPDFBitmap_GetBuffer(bmp),data,0,data.Length);
  }finally{FPDFBitmap_Destroy(bmp);}
  var result=new PageText{Scanned=true};
  IBuffer buffer;
  using(var writer=new DataWriter()){writer.WriteBytes(data);buffer=writer.DetachBuffer();}
  using(var image=SoftwareBitmap.CreateCopyFromBuffer(buffer,BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
   var op=engine.RecognizeAsync(image);
   try{
    while(op.Status==Windows.Foundation.AsyncStatus.Started)Thread.Sleep(10);
    float scale=1000f/w;
    foreach(var line in op.GetResults().Lines){
     bool first=true;
     foreach(var word in line.Words){
      var r=word.BoundingRect;
      if(!first)result.Items.Add(new PageText.Glyph{Value=" "});
      first=false;
      result.Items.Add(new PageText.Glyph{Value=word.Text,Box=new RectangleF((float)r.X*scale,(float)r.Y*scale,(float)r.Width*scale,(float)r.Height*scale)});
     }
     result.Items.Add(new PageText.Glyph{Value="\r\n"});
    }
   }finally{op.Close();}
  }
  if(result.Items.Count==0)result.Notice="No text detected on this page.";
  return result;
 }
}
