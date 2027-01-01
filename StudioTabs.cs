using System;
using System.Drawing;
using System.Windows.Forms;

partial class FastSM {
 static TabControl StudioTabs(){
  var tabs=new TabControl{
   Dock=DockStyle.Fill,DrawMode=TabDrawMode.OwnerDrawFixed,
   SizeMode=TabSizeMode.Fixed,ItemSize=new Size(158,36),
   HotTrack=true
  };
  Action measure=()=>{
   if(!tabs.IsHandleCreated)return;
   using(var g=tabs.CreateGraphics())
   using(var bold=new Font(tabs.Font,FontStyle.Bold)){
    float k=g.DpiX/96f;
    var title=TextRenderer.MeasureText(g,"Проверить (88888)",bold);
    tabs.ItemSize=new Size(Math.Max((int)(158*k),title.Width+(int)(24*k)),
                           Math.Max((int)(36*k),title.Height+(int)(12*k)));
   }
  };
  tabs.HandleCreated+=(s,e)=>measure();
  tabs.FontChanged+=(s,e)=>measure();
  tabs.ControlAdded+=(s,e)=>{
   var page=e.Control as TabPage;
   if(page==null)return;
   page.BackColor=Color.White;
   page.TextChanged+=(sender,args)=>tabs.Invalidate();
  };
  tabs.DrawItem+=(s,e)=>{
   if(e.Index<0||e.Index>=tabs.TabCount)return;
   bool active=e.Index==tabs.SelectedIndex;
   bool hot=(e.State&DrawItemState.HotLight)!=0;
   var box=e.Bounds;
   using(var background=new SolidBrush(hot&&!active?Pale:Color.White))
    e.Graphics.FillRectangle(background,box);
   int weight=active?Math.Max(2,(int)Math.Round(e.Graphics.DpiY/32f)):1;
   using(var rule=new SolidBrush(active?Blue:Edge))
    e.Graphics.FillRectangle(rule,box.Left,box.Bottom-weight,box.Width,weight);
   using(var font=new Font(tabs.Font,active?FontStyle.Bold:FontStyle.Regular))
    TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,font,box,active?Blue:Ink,
     TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|
     TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   if(active&&tabs.Focused&&(e.State&DrawItemState.Focus)!=0)
    ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(box,-4,-4));
  };
  return tabs;
 }
}
