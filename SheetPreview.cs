using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
partial class FastSM {
 
 static int Bit(int id){return 1<<(id-5);}
 static int SavedGroups(string path){
  var m=System.Text.RegularExpressions.Regex.Match(Path.GetFileName(Full(path)),@"_G([0-9a-fA-F]{4})[.]");
  return m.Success?Convert.ToInt32(m.Groups[1].Value,16):0;
 }
 static decimal Compose(Result r,int mask){
  titles=r.headers;x=r.edges;
  if(mask==0){
   if(r.table!=null){rows=new List<Row>(r.table);return r.totalMass;}
   Build(r.items);return r.items.Sum(i=>i.kg);
  }
  var keys=r.slots.Keys.Where(k=>(mask&Bit(k))!=0).OrderBy(k=>k).ToArray();
  if(keys.Length==0)throw new Exception("Выберите хотя бы одну группу конструкций.");
  if( keys.Sum(k=>Bit(k))!=(mask&16383))throw new Exception("Проверьте названия выбранных групп в свойствах проекта.");
  var map=keys.Select((k,i)=>new{key=r.slots[k],index=i}).ToDictionary(p=>p.key,p=>p.index);
  var subset=r.items.Where(i=>map.ContainsKey(i.col)||(i.col<0&&(mask&16384)!=0)).Select(i=>i.CopyToColumn(i.col<0?-1:map[i.col])).ToList();
  if(subset.Count==0)throw new Exception("В выбранных группах нет деталей.");
  titles=keys.Select(k=>r.headers[r.slots[k]]).ToArray();SetEdges();
  Build(subset);return subset.Sum(i=>i.kg);
 }
 static List<float[]> segments;
 sealed class PrintLabel {
  public string value;
  public float x,y,height,width,widthFactor;
  public bool rotated;
 }
 static List<PrintLabel> previewText;
 class Paper:Panel,IMessageFilter {
  public List<PrintLabel> labels;
  public void RenderSheet(){
   try{
    segments=new List<float[]>();
    if(!vector)previewText=new List<PrintLabel>();
    Draw(null);lines=segments;labels=previewText;
   }finally{segments=null;previewText=null;}
  }
  void PaintLabels(Graphics g,Rectangle clip){
   if(labels==null)return;
   var saved=g.Save();
   try{
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
    using(var font=new Font(ItalicFace,100,FontStyle.Italic,GraphicsUnit.Pixel))
    using(var format=(StringFormat)StringFormat.GenericTypographic.Clone())
    using(var brush=new SolidBrush(Color.FromArgb(12,31,44))){
     var family=font.FontFamily;
     float ascent=100f*family.GetCellAscent(font.Style)/family.GetEmHeight(font.Style);
     float cap=family.Name==ItalicFace?64.453125f:72f;

     foreach(var t in labels){
      float a=originX+t.x*scale,b=originY-t.y*scale;
      float margin=scale*(t.width+3);
      if(a+margin<clip.Left||b+margin<clip.Top||a-margin>clip.Right||b-margin>clip.Bottom)continue;
      var state=g.Save();
      g.TranslateTransform(a,b);
      if(t.rotated)g.RotateTransform(-90);
      float k=scale*t.height/cap;g.ScaleTransform(k*t.widthFactor,k);

      g.DrawString(t.value,font,brush,0,-ascent,format);
      g.Restore(state);
     }
    }
   }finally{g.Restore(saved);}
  }
  const int blockSize=128;
  List<float[]> strokes;
  RectangleF[] blocks;
  public List<float[]> lines {
   get{return strokes;}
   set{
    strokes=value;
    if(value==null){blocks=null;return;}
    blocks=new RectangleF[(value.Count+blockSize-1)/blockSize];
    for(int k=0;k<blocks.Length;k++){
     float x0=float.MaxValue,y0=float.MaxValue,x1=float.MinValue,y1=float.MinValue;
     int end=Math.Min(value.Count,(k+1)*blockSize);
     for(int i=k*blockSize;i<end;i++){
      var l=value[i];
      x0=Math.Min(x0,Math.Min(l[0],l[2]));x1=Math.Max(x1,Math.Max(l[0],l[2]));
      y0=Math.Min(y0,Math.Min(-l[1],-l[3]));y1=Math.Max(y1,Math.Max(-l[1],-l[3]));
     }
     blocks[k]=RectangleF.FromLTRB(x0,y0,x1,y1);
    }
   }
  }
  float scale=1,originX,originY,sheetWidth=1,sheetHeight=1;
  bool fitted=true,dragging;
  Point last;
  Size previous;
  public Paper(){
   DoubleBuffered=true;ResizeRedraw=true;Dock=DockStyle.Fill;
   BackColor=Color.FromArgb(229,237,242);Cursor=Cursors.Hand;
   SetStyle(ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);
  }
  float FitScale(){
   return Math.Min(Math.Max(1,ClientSize.Width-48)/sheetWidth,Math.Max(1,ClientSize.Height-48)/sheetHeight);
  }
  public void SetSheet(float w,float h){
   sheetWidth=Math.Max(1,w);sheetHeight=Math.Max(1,h);
   if(fitted)Fit();else{RefreshPosition();}
  }
  public void Fit(){
   fitted=true;scale=FitScale();
   originX=(ClientSize.Width-sheetWidth*scale)/2;
   originY=(ClientSize.Height-sheetHeight*scale)/2;
   Invalidate();
  }
  void RefreshPosition(){
   originX=Math.Min(ClientSize.Width-24,Math.Max(24-sheetWidth*scale,originX));
   originY=Math.Min(ClientSize.Height-24,Math.Max(24-sheetHeight*scale,originY));
   Invalidate();
  }
  protected override void OnResize(EventArgs e){
   base.OnResize(e);
   if(ClientSize.Width<50||ClientSize.Height<50)return;
   if(lines!=null){
    if(fitted)Fit();
    else{
     originX+=(ClientSize.Width-previous.Width)/2f;
     originY+=(ClientSize.Height-previous.Height)/2f;
     RefreshPosition();
    }
   }
   previous=ClientSize;
  }
  public void Zoom(float factor){ZoomAt(new Point(ClientSize.Width/2,ClientSize.Height/2),factor);}
  void ZoomAt(Point p,float factor){
   if(lines==null||dragging)return;
   float fit=FitScale();
   float next=Math.Max(fit/4,Math.Min(Math.Max(40,fit*4),scale*factor));
   originX=p.X+(originX-p.X)*(next/scale);
   originY=p.Y+(originY-p.Y)*(next/scale);
   scale=next;fitted=false;RefreshPosition();
  }
  // Forward the wheel only above the sheet, even when the tree has focus.
  public bool PreFilterMessage(ref Message m){
   const int WM_MOUSEWHEEL=0x020A;
   if(m.Msg!=WM_MOUSEWHEEL||!Visible||Form.ActiveForm!=FindForm())return false;
   var p=PointToClient(Control.MousePosition);
   if(!ClientRectangle.Contains(p))return false;
   int delta=unchecked((short)(m.WParam.ToInt64()>>16));
   ZoomAt(p,(float)Math.Pow(1.25,delta/120.0));return true;
  }
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);
   if(lines==null||(e.Button!=MouseButtons.Left&&e.Button!=MouseButtons.Middle))return;
   if(e.Clicks==2){Fit();return;}
   last=e.Location;dragging=true;Capture=true;Cursor=Cursors.SizeAll;
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   if(!dragging||last==e.Location)return;
   originX+=e.X-last.X;originY+=e.Y-last.Y;
   last=e.Location;fitted=false;RefreshPosition();
  }
  protected override void OnMouseUp(MouseEventArgs e){
   base.OnMouseUp(e);
   if(dragging)Capture=false;
  }
  protected override void OnMouseCaptureChanged(EventArgs e){
   base.OnMouseCaptureChanged(e);
   if(!Capture){dragging=false;Cursor=Cursors.Hand;}
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);if(lines==null)return;
   e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   var c=e.ClipRectangle;
   float w=sheetWidth*scale+24,h=sheetHeight*scale+24;
   using(var shadow=new SolidBrush(Edge))e.Graphics.FillRectangle(shadow,originX-10,originY-9,w,h);
   e.Graphics.FillRectangle(Brushes.White,originX-12,originY-12,w,h);
   using(var textPen=new Pen(Color.FromArgb(12,31,44),Math.Max(.93f,scale*.18f)))using(var pen=new Pen(Ink,Math.Max(.8f,scale*.13f))){
    textPen.StartCap=textPen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
    c.Inflate((int)Math.Ceiling(pen.Width),(int)Math.Ceiling(pen.Width));
    for(int k=0;k<blocks.Length;k++){
     var block=blocks[k];
     if(originX+block.Right*scale<c.Left-3||originX+block.Left*scale>c.Right+3||originY+block.Bottom*scale<c.Top-3||originY+block.Top*scale>c.Bottom+3)continue;
     int end=Math.Min(lines.Count,(k+1)*blockSize);
     for(int i=k*blockSize;i<end;i++){
     var l=lines[i];
     float a=originX+l[0]*scale,b=originY-l[1]*scale,u=originX+l[2]*scale,v=originY-l[3]*scale;
     if(Math.Max(a,u)<c.Left-2||Math.Min(a,u)>c.Right+2||Math.Max(b,v)<c.Top-2||Math.Min(b,v)>c.Bottom+2)continue;
     e.Graphics.DrawLine(l.Length>4&&l[4]>0?pen:textPen,a,b,u,v);
     }
    }
   }
   PaintLabels(e.Graphics,c);
  }
 }
 static bool SheetPreview(Form owner,Result r,Dictionary<int,string> labels,int phase,Dictionary<int,string> names,bool automatic,bool readyOnly=false){
  using(var titleFont=new Font("Segoe UI Semibold",15))
  using(var strong=new Font("Segoe UI Semibold",10))
  using(var f=new Form{Text="FastSM   •   Предпросмотр",Font=owner.Font,StartPosition=FormStartPosition.CenterParent,MinimumSize=new Size(850,510),ClientSize=new Size(1160,680),BackColor=Color.White,ForeColor=Ink}){
   var bar=new Panel{Dock=DockStyle.Top,Height=62,BackColor=Ink};
   var badge=BeamMark();badge.Width=64;
   var title=new Label{Dock=DockStyle.Fill,Text="Спецификация",UseMnemonic=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=titleFont,ForeColor=Color.White};
   var side=new Panel{Dock=DockStyle.Left,Width=312,Padding=new Padding(14,4,14,14)};
   var area=new Panel{Dock=DockStyle.Fill};
   var paper=new Paper();area.Controls.Add(paper);
   var list=new TreeView{Dock=DockStyle.Fill,CheckBoxes=true,BorderStyle=BorderStyle.None,HideSelection=false,ItemHeight=23,ShowNodeToolTips=true};
   var ids=r.slots.Keys.OrderBy(i=>i).ToArray();
   var initial=selectedTree??new Dictionary<int,int>{{phase,0}};
   var cache=new Dictionary<int,Result>(checkedStages);cache[phase]=r;
   foreach(var pair in names.OrderBy(p=>p.Key)){
    int number=pair.Key,mask;
    bool use=initial.TryGetValue(number,out mask);
    var root=list.Nodes.Add(number+"   "+pair.Value);
    root.Tag=number;root.ToolTipText=root.Text;
    foreach(int id in ids){
     var node=root.Nodes.Add(id+"   "+labels[id]);node.Tag=Bit(id);
     node.Checked=use&&(mask==0||(mask&Bit(id))!=0);
    }
    var blank=root.Nodes.Add("Без категории");blank.Tag=16384;
    blank.Checked=use&&(mask==0||(mask&16384)!=0);
    root.Checked=use&&mask==0;
    if(use||number==phase)root.Expand();
   }
   list.SelectedNode=list.Nodes.Cast<TreeNode>().First(n=>(int)n.Tag==phase);
   list.ForeColor=Ink;list.LineColor=Edge;
   var heading=new Label{Dock=DockStyle.Top,Text="Стадии и группы",Height=40,Font=strong,ForeColor=Blue,TextAlign=ContentAlignment.MiddleLeft};
   var select=new Button{Dock=DockStyle.Top,Height=32};
   var status=new Label{Dock=DockStyle.Bottom,Height=116,TextAlign=ContentAlignment.MiddleLeft};
   var apply=new Button{Dock=DockStyle.Bottom,Height=38,Text="Применить"};
   var zoom=new FlowLayoutPanel{Dock=DockStyle.Right,Width=204,Padding=new Padding(0,12,0,0),WrapContents=false};
   var fit=new Button{Text="Вписать",Width=96,Height=32};
   var plus=new Button{Text="+",Width=38,Height=32,AccessibleName="Приблизить"};
   var minus=new Button{Text="−",Width=38,Height=32,AccessibleName="Отдалить"};
   foreach(var b in new[]{plus,minus,select})Style(b);
   Style(fit,true);Style(apply,true);apply.Font=strong;
   zoom.Controls.AddRange(new Control[]{minus,plus,fit});
   bar.Controls.AddRange(new Control[]{title,badge,zoom});
   var hint=new Label{Dock=DockStyle.Bottom,Text="Колесо — масштаб   ·   Тяните лист мышью   ·   Двойной щелчок — вписать",TextAlign=ContentAlignment.MiddleCenter,Height=42,ForeColor=Ink,BackColor=Pale};
   area.Controls.Add(hint);
   side.Controls.AddRange(new Control[]{list,select,heading,status,apply});
   f.Controls.Add(area);f.Controls.Add(side);f.Controls.Add(bar);
   bool busy=false;var current=new Dictionary<int,int>();
   Action render=()=>{
    if(f.IsDisposed)return;
    apply.Enabled=readyOnly;zoom.Enabled=false;paper.lines=null;paper.Invalidate();
    current.Clear();
    foreach(TreeNode root in list.Nodes){
     int mask=0,count=0;
     foreach(TreeNode child in root.Nodes)if(child.Checked){mask|=(int)child.Tag;count++;}
     int number=(int)root.Tag;
     bool partial=count>0&&count<root.Nodes.Count;
     root.Text=root.ToolTipText+(partial?"  ("+count+"/"+root.Nodes.Count+")":"");
     root.ForeColor=partial?Blue:Ink;
     if(count>0)current[number]=partial?mask:0;
    }
    string caption="Спецификация";
    if(current.Count==1){
     int stage=current.Keys.First();caption+="   ·   "+stage+" "+names[stage];
    }else if(current.Count>1)caption+="   ·   Выбрано стадий "+current.Count;
    title.Text=caption;
    select.Text=current.Count==names.Count&&current.Values.All(v=>v==0)?"Снять все":"Выбрать все";
    status.ForeColor=Ink;
    if(current.Count==0){status.Text="Выберите стадию или группы.";return;}
    try{
     f.UseWaitCursor=true;
     var missing=new HashSet<int>(current.Keys.Where(n=>!cache.ContainsKey(n)));
     if(missing.Count>0){
      var model=new Tekla.Structures.Model.Model();
      if(model.GetInfo().ModelPath!=modelPath)throw new Exception("Изменилась модель.");
      var parts=Dump(0,missing).ToLookup(v=>int.Parse(v[0]));
      foreach(int n in missing)cache[n]=PhaseResult(model,n,automatic,r.slots,labels,parts[n].ToList());
     }
     var mass=MergeStages(current,n=>cache[n]);
     paper.RenderSheet();
     float width=(float)off-5,height=maxHeight;
     status.Text=string.Format("{0:N2} кг\n{1} × {2} мм   •   Строк {3}",mass,width,height,rows.Count);
     decimal? reference=ReferenceMass(current,n=>cache[n]);
     decimal shown=rows.Single(z=>z.left=="Всего масса металла:").v[N];
     status.Text+="\n"+MassCheck(shown,reference,true);
     if(!MassOK(shown,reference))status.ForeColor=Color.DarkRed;
     paper.SetSheet(width,height);zoom.Enabled=true;apply.Enabled=true;
    }catch(Exception ex){status.Text=ex.GetBaseException().Message;}
    finally{f.UseWaitCursor=false;segments=null;titles=r.headers;x=r.edges;rows=new List<Row>(r.table);}
   };
   list.AfterCheck+=(s,e)=>{
    if(busy)return;
    busy=true;
    try{
     if(e.Node.Parent==null){
      foreach(TreeNode child in e.Node.Nodes)child.Checked=e.Node.Checked;
      if(e.Node.Checked)e.Node.Expand();
     }else{
      var parent=e.Node.Parent;
      parent.Checked=parent.Nodes.Cast<TreeNode>().All(c=>c.Checked);
     }
    }finally{busy=false;}
    render();
   };
   select.Click+=(s,e)=>{
    busy=true;bool check=list.Nodes.Cast<TreeNode>().Any(n=>!n.Checked);
    list.BeginUpdate();
    foreach(TreeNode node in list.Nodes){node.Checked=check;foreach(TreeNode child in node.Nodes)child.Checked=check;}
    list.EndUpdate();busy=false;render();
   };
   fit.Click+=(s,e)=>paper.Fit();
   plus.Click+=(s,e)=>paper.Zoom(1.25f);
   minus.Click+=(s,e)=>paper.Zoom(.8f);
   apply.Click+=(s,e)=>{selectedTree=current;f.DialogResult=DialogResult.OK;};
   if(readyOnly){
    f.Text="FastSM   •   Предпросмотр   •   "+phase+" "+names[phase];
    list.Enabled=false;select.Visible=false;heading.Text="Стадия и группы";
    apply.Text="Закрыть";f.CancelButton=apply;
   }
   f.Shown+=(s,e)=>render();
   Application.AddMessageFilter(paper);
   try{return f.ShowDialog(owner)==DialogResult.OK;}
   finally{Application.RemoveMessageFilter(paper);}
  }
 }
}









