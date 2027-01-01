using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class Folio {
 // Each tool keeps its own pair of settings. The two readers share the arrays.
 sealed class Swatch:Button {
  internal Color Ink{get;private set;}
  internal bool Chosen;
  bool hot;
  internal Swatch(Color ink,string name) {
   Ink=ink;AccessibleName=name;Cursor=Cursors.Hand;Size=new Size(42,42);
   SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
  }
  protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
  protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics;
   g.Clear(Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
   var circle=new Rectangle(6,6,30,30);
   using(var b=new SolidBrush(Ink))g.FillEllipse(b,circle);
   using(var outline=new Pen(Color.FromArgb(80,Color.White)))g.DrawEllipse(outline,circle);
   if(Chosen||hot||Focused){
    using(var ring=new Pen(Chosen?Color.FromArgb(126,193,255):Color.Silver,Chosen?2.5f:1))
     g.DrawEllipse(ring,3,3,36,36);
   }
   if(Chosen){
    using(var check=new Pen((299*Ink.R+587*Ink.G+114*Ink.B)>146000?Color.Black:Color.White,2.1f)){
     check.StartCap=check.EndCap=LineCap.Round;check.LineJoin=LineJoin.Round;
     g.DrawLines(check,new[]{new Point(15,21),new Point(19,25),new Point(27,17)});
    }
   }
  }
 }
 sealed class InkSlider:Control {
  const int Pad=11,Limit=48;
  internal int Value;
  internal Action<int> Changed;
  internal InkSlider(){
   AccessibleRole=AccessibleRole.Slider;AccessibleName="Thickness";
   Cursor=Cursors.Hand;TabStop=true;DoubleBuffered=true;Size=new Size(264,32);
  }
  void Set(int n){
   n=Math.Max(1,Math.Min(Limit,n));
   if(n==Value)return;
   Value=n;Invalidate();Changed(n);
  }
  internal void Seek(int x){Set(1+(int)Math.Round((x-Pad)*(Limit-1.0)/(Width-2*Pad)));}
  protected override void OnMouseDown(MouseEventArgs e){
   if(e.Button==MouseButtons.Left){Focus();Capture=true;Seek(e.X);}
  }
  protected override void OnMouseMove(MouseEventArgs e){if(Capture&&(e.Button&MouseButtons.Left)!=0)Seek(e.X);}
  protected override void OnMouseUp(MouseEventArgs e){Capture=false;}
  protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||k==Keys.Down||k==Keys.Up||base.IsInputKey(k);}
  protected override void OnKeyDown(KeyEventArgs e){
   switch(e.KeyCode){
    case Keys.Left:case Keys.Down:Set(Value-1);break;
    case Keys.Right:case Keys.Up:Set(Value+1);break;
    case Keys.Home:Set(1);break;
    case Keys.End:Set(Limit);break;
    default:base.OnKeyDown(e);return;
   }
   e.Handled=true;
  }
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   int x=Pad+(int)Math.Round((Width-2*Pad)*(Value-1.0)/(Limit-1));
   Round(g,new Rectangle(Pad,14,Width-2*Pad,4),Color.FromArgb(109,114,124),4);
   if(x>Pad)Round(g,new Rectangle(Pad,14,x-Pad,4),Color.FromArgb(122,188,255),4);
   if(Focused)g.FillEllipse(Brushes.SteelBlue,x-11,5,22,22);
   g.FillEllipse(Brushes.WhiteSmoke,x-8,8,16,16);
  }
 }
 static readonly int[] shades={
  0x000000,0x45474C,0x80838A,0xB2B4BA,0xDBDDE0,0xFFFFFF,
  0xB8005A,0xF52323,0xFF6300,0xFFAC00,0xFFD400,0xFFEF00,
  0xB0EE00,0x27DC12,0x008860,0x00B5CE,0x4169E1,0x420CD2,
  0x7100CD,0x6C0879,0xFFDDC5,0xC49770,0x935C32,0x613B2B,
  0xFF87F9,0xFFC47A,0xFFFF99,0x82FFAB,0x90DBFF,0xB7ACFF
 };
 static readonly string[] shadeNames={
  "Black","Charcoal","Grey","Silver","Light grey","White",
  "Berry","Red","Orange","Amber","Gold","Yellow",
  "Lime","Green","Emerald","Cyan","Royal blue","Indigo",
  "Violet","Plum","Peach","Tan","Brown","Chestnut",
  "Pink","Apricot","Pale yellow","Mint","Sky blue","Lavender"
 };
 ToolStripDropDown inkMenu;
 void ShowInkOptions(Control anchor){
  if(inkMenu!=null){inkMenu.Close();return;}
  int tool=mode;
  if(tool!=1&&tool!=2&&tool!=4)return;
  var panel=new Panel{Size=new Size(304,420),BackColor=Color.FromArgb(43,45,50),ForeColor=Color.WhiteSmoke,Font=Font};
  var popup=new ToolStripDropDown{Padding=Padding.Empty,Margin=Padding.Empty,BackColor=panel.BackColor,DropShadowEnabled=true};
  inkMenu=popup;
  var hostPanel=new ToolStripControlHost(panel){Margin=Padding.Empty,Padding=Padding.Empty,AutoSize=false,Size=panel.Size};
  popup.Items.Add(hostPanel);
  popup.Closed+=delegate{
   inkMenu=null;
   if(!IsDisposed&&IsHandleCreated)BeginInvoke(new Action(popup.Dispose));else popup.Dispose();
  };
  var custom=new Button{Text="Custom",AccessibleName="Choose a custom colour",FlatStyle=FlatStyle.Flat,ForeColor=accent,Font=Font,Cursor=Cursors.Hand};
  custom.SetBounds(213,8,80,32);custom.FlatAppearance.BorderSize=0;custom.FlatAppearance.MouseOverBackColor=select;
  panel.Controls.Add(custom);
  var dots=new Swatch[shades.Length];
  var preview=new Sheet{TabStop=false,BackColor=Color.FromArgb(32,34,39)};
  preview.SetBounds(20,268,264,56);
  preview.Paint+=(s,e)=>{
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   Color c=colors[tool];g.Clear(c.GetBrightness()<.22f?Color.FromArgb(227,229,232):preview.BackColor);
   if(tool==4){
    using(var font=new Font("Segoe UI",sizes[tool],GraphicsUnit.Pixel))
     TextRenderer.DrawText(g,"Aa",font,preview.ClientRectangle,c,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
   }else{
    using(var pen=new Pen(c,sizes[tool])){
     if(tool==1)pen.StartCap=pen.EndCap=LineCap.Round;
     float h=Math.Min(35,56-sizes[tool]);
     g.DrawBezier(pen,27,28,98,28-h,166,28+h,237,28);
    }
   }
  };
  panel.Controls.Add(preview);
  var slider=new InkSlider{Location=new Point(20,359),Value=sizes[tool],AccessibleName=tool==4?"Text size":"Thickness"};
  panel.Controls.Add(slider);
  panel.Paint+=(s,e)=>{
   var g=e.Graphics;
   TextRenderer.DrawText(g,"Colors",bold,new Point(17,15),panel.ForeColor);
   TextRenderer.DrawText(g,tool==4?"Text size":"Thickness",bold,new Point(17,338),panel.ForeColor);
   var right=TextFormatFlags.Right|TextFormatFlags.NoPadding;
   TextRenderer.DrawText(g,sizes[tool]+" px",bold,new Rectangle(198,338,86,22),accent,right);
   TextRenderer.DrawText(g,tool==4?"Small":"Thin",Font,new Point(17,390),Color.Silver);
   TextRenderer.DrawText(g,tool==4?"Large":"Thick",Font,new Rectangle(194,390,90,24),Color.Silver,right);
   using(var edge=new Pen(Color.FromArgb(78,82,90)))g.DrawRectangle(edge,0,0,panel.Width-1,panel.Height-1);
  };
  Action refresh=()=>{
   colour.BackColor=colors[tool];size.Text=sizes[tool]+" px";
   slider.AccessibleDescription=size.Text;
   foreach(var dot in dots){
    bool chosen=dot.Ink.ToArgb()==colors[tool].ToArgb();
    if(chosen!=dot.Chosen){dot.Chosen=chosen;dot.Invalidate();}
   }
   preview.Invalidate();panel.Invalidate(new Rectangle(190,332,100,26));
  };
  slider.Changed=n=>{sizes[tool]=n;refresh();};
  for(int i=0;i<dots.Length;i++){
   var dot=dots[i]=new Swatch(Color.FromArgb(shades[i]|unchecked((int)0xff000000)),shadeNames[i]);
   dot.Location=new Point(21+i%6*44,45+i/6*43);
   dot.Click+=delegate{colors[tool]=dot.Ink;refresh();};
   panel.Controls.Add(dot);
  }
  custom.Click+=delegate{
   popup.Close();
   using(var d=new ColorDialog{FullOpen=true,Color=colors[tool]})
    if(d.ShowDialog(this)==DialogResult.OK){colors[tool]=d.Color;SetMode(tool);}
  };
  refresh();
  popup.Show(anchor,new Point(0,anchor.Height+3),ToolStripDropDownDirection.BelowRight);
  if(anchor==size)slider.Focus();
 }
}
