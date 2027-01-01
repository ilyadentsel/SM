using System;
using System.Drawing;
using System.Windows.Forms;
partial class FastSM {
 static readonly Color Ink=Color.FromArgb(23,49,66),Blue=Color.FromArgb(0,112,106),Edge=Color.FromArgb(211,224,228),Pale=Color.FromArgb(237,244,246);
 static void Style(Button b,bool primary=false){
  b.FlatStyle=FlatStyle.Flat;b.UseVisualStyleBackColor=false;
  b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=primary?Blue:Edge;
  b.BackColor=primary?Blue:Color.White;b.ForeColor=primary?Color.White:Ink;
  b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(0,92,87):Pale;
  b.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(0,72,70):Edge;
  b.Cursor=Cursors.Hand;
  if(primary)b.EnabledChanged+=(s,e)=>{b.BackColor=b.Enabled?Blue:Pale;b.FlatAppearance.BorderColor=b.Enabled?Blue:Edge;};
 }
 static Panel BeamMark(){
  var mark=new Panel{Dock=DockStyle.Left,Width=132,BackColor=Ink};
  mark.Paint+=(s,e)=>{
   var g=e.Graphics;g.ScaleTransform(mark.Width/132f,mark.Height/200f);
   using(var grid=new Pen(Color.FromArgb(44,72,87)))
   using(var dim=new Pen(Color.FromArgb(87,220,195),1.5f)){
    for(int i=6;i<200;i+=20){g.DrawLine(grid,0,i,132,i);g.DrawLine(grid,i,0,i,200);}
    g.FillRectangle(Brushes.White,32,62,68,8);g.FillRectangle(Brushes.White,63,69,6,62);g.FillRectangle(Brushes.White,32,130,68,8);
    foreach(int y in new[]{46,154}){
     g.DrawLine(dim,22,y,110,y);
     foreach(int x in new[]{32,100}){g.DrawLine(dim,x,y-9,x,y+9);g.DrawLine(dim,x-4,y+4,x+4,y-4);}
    }
   }
  };
 return mark;}
 static Panel StartPanel(Button pick,Button all,Button update){
  var panel=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};
  var mark=BeamMark();  var title=new Label{Text="Спецификация металла",AutoSize=true,Location=new Point(156,16),Font=new Font("Segoe UI Semibold",16)};
  var sub=new Label{Text="Все заданные стадии или выбор из модели",AutoSize=true,Location=new Point(158,55),ForeColor=Color.FromArgb(75,98,111)};
  all.SetBounds(160,89,148,40);pick.SetBounds(320,89,160,40);
  Style(pick,true);Style(all);update.SetBounds(160,139,320,40);Style(update);
  panel.Controls.AddRange(new Control[]{mark,title,sub,pick,all,update});return panel;
 }
 static DataGridView Grid(){
  var g=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,AutoGenerateColumns=true,ColumnHeadersHeight=35,RowTemplate={Height=34},EnableHeadersVisualStyles=false,GridColor=Edge,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None};
  g.DefaultCellStyle=new DataGridViewCellStyle{Padding=new Padding(3,5,3,5),ForeColor=Ink,BackColor=Color.White,SelectionBackColor=Color.FromArgb(211,242,235),SelectionForeColor=Color.FromArgb(0,64,62)};
  g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{Padding=new Padding(3,5,3,5),ForeColor=Ink,BackColor=Pale,SelectionBackColor=Pale,SelectionForeColor=Ink,WrapMode=DataGridViewTriState.False};
  g.ColumnHeadersDefaultCellStyle.Padding=new Padding(1,0,1,0);g.CellToolTipTextNeeded+=(s,e)=>{
   if(e.RowIndex>=0&&e.ColumnIndex>=0&&g.Columns.Contains("GUID")){
    var row=g.Rows[e.RowIndex];e.ToolTipText=Convert.ToString(row.Cells[e.ColumnIndex].Value)+"\nGUID "+row.Cells["GUID"].Value;
   }
  };
  return g;
 }
}


