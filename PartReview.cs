using System;
using System.IO;
using System.Linq;
using System.Data;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using Tekla.Structures.Model;
using System.Text.RegularExpressions;
partial class FastSM {
 const int PartIdField=25,ProfileLabelField=26,PartNameField=27;
 static bool IsWeldProfile(string s){return Regex.IsMatch(s.Trim(),@"^(B_WLD_|(?:PHI|HI|WI)\d)",RegexOptions.IgnoreCase);}
 static bool IncludedPart(string[] row){return row.Length>ProfileLabelField&&row[ProfileLabelField]!=null&&(includeRounds||!RoundProfile(row[1]));}
 static DataTable ProfileSummary(List<string[]> data,bool steel=false){
  var table=new DataTable();
  table.Columns.Add(steel?"Сталь":"Профиль");table.Columns.Add("Сборки",typeof(int));table.Columns.Add("Детали",typeof(int));table.Columns.Add("Масса, кг",typeof(decimal));
  var groups=data.Where(IncludedPart).GroupBy(x=>steel?Clean(x[4]):x[ProfileLabelField],StringComparer.OrdinalIgnoreCase);
  foreach(var g in groups.OrderBy(g=>Regex.Replace(g.Key,@"\d+",m=>m.Value.PadLeft(8,'0'))))
   table.Rows.Add(g.Key,g.Select(v=>v[18]).Distinct().Count(),g.Count(),g.Sum(v=>Num(v[9])));
  return table;
 }
 static DataTable PartBreakdown(Model model,List<string[]> data,Result result,DataRow selectedRow,out string caption){
  CheckHost();
  if(model==null||!model.GetConnectionStatus()||model.GetInfo().ModelPath!=modelPath)throw new Exception("Откройте исходную модель.");
  string guid=(string)selectedRow["GUID"];
  var assembly=model.SelectModelObject(model.GetIdentifierByGUID(guid)) as Assembly;
  if(assembly==null)throw new Exception("Сборка не найдена. Перечитайте стадию.");
  var raw=data.Where(v=>string.Equals(v[18],guid,StringComparison.OrdinalIgnoreCase)).ToList();
  var source=raw.ToDictionary(v=>int.Parse(v[PartIdField]));
  var live=new Dictionary<int,Part>();
  var visited=new HashSet<int>();
  Action<ModelObject> add=obj=>{var p=obj as Part;if(p!=null)live[p.Identifier.ID]=p;};
  Action<Assembly> visit=null;
  visit=a=>{
   if(!visited.Add(a.Identifier.ID))return;
   add(a.GetMainPart());
   foreach(ModelObject obj in a.GetSecondaries())add(obj);
   foreach(Assembly sub in a.GetSubAssemblies())visit(sub);
  };
  visit(assembly);
  var table=new DataTable();
  foreach(string key in new[]{"ID","Деталь","Профиль","СМ, кг","Tekla, кг","Δ, кг","Δ, %","Причина"})
   table.Columns.Add(key,key=="ID"?typeof(int):key.Contains(", ")?typeof(decimal):typeof(string));
  decimal sum=0,control=0;int changed=0,unknown=0;
  var ss=new System.Collections.ArrayList(new[]{"NAME","PROFILE","MATERIAL_TYPE","ASSEMBLY.GUID"});
  var dd=new System.Collections.ArrayList(new[]{"WEIGHT"});
  var ii=new System.Collections.ArrayList(new[]{"PHASE"});
  foreach(int id in live.Keys.Union(source.Keys)){
   Part p;string[] row;source.TryGetValue(id,out row);
   decimal sm=row!=null&&IncludedPart(row)?Num(row[9]):0m;
   sum+=sm;
   var h=new System.Collections.Hashtable();
   if(live.TryGetValue(id,out p))p.GetAllReportProperties(ss,dd,ii,ref h);
   string name=Convert.ToString(h["NAME"]),profile=Convert.ToString(h["PROFILE"]);
   if(profile==""&&row!=null)profile=row[1];
   if(h["WEIGHT"]==null){
    unknown++;table.Rows.Add(id,name,profile,sm,null,null,null,p==null?"Нет в составе Tekla":"Вес недоступен");continue;
   }
   decimal kg=Convert.ToDecimal(h["WEIGHT"]),diff=sm-kg;control+=kg;
   string why="";
   if(Math.Abs(diff)>0.000001m){
    changed++;
    if(row!=null&&IncludedPart(row))why="Разный вес";
    else if(!includeRounds&&RoundProfile(profile))why="Исключён D/PD";
    else if(h["PHASE"]!=null&&Convert.ToString(h["PHASE"])!=raw[0][0])why="Стадия "+h["PHASE"];
    else if(row!=null)why="Исключена из СМ";
    else if(h["ASSEMBLY.GUID"]!=null&&!string.Equals(Convert.ToString(h["ASSEMBLY.GUID"]),guid,StringComparison.OrdinalIgnoreCase))why="Подсборка";
    else why="Нет в СМ";
   }else diff=0;
   table.Rows.Add(id,name,profile,sm,kg,diff,kg==0?null:(object)(100*diff/kg),why);
  }
  if(model.GetInfo().ModelPath!=modelPath)throw new Exception("Сменилась модель. Перечитайте стадию.");
  decimal? total=result.control[guid].kg;
  bool aligned=unknown==0&&MassOK(control,total)&&MassOK(sum,(decimal)selectedRow["Масса, кг"]);
  caption=selectedRow["Марка"]+"   •   Деталей "+table.Rows.Count+"   •   Отклонений "+changed;
  if(!aligned)caption+="   •   Суммы деталей не подтверждают итог. Перечитайте стадию.";
  else if(changed==0&& !MassOK(sum,total))caption+="   •   Проверьте округление";
  return table.AsEnumerable().OrderByDescending(z=>z["Причина"].ToString()!="").ThenByDescending(z=>z.IsNull("Δ, кг")?0m:Math.Abs((decimal)z["Δ, кг"])).CopyToDataTable();
 }
 static DataTable ProfileParts(List<string[]> data,DataRow selectedRow,out string caption){
  bool steel=selectedRow.Table.Columns.Contains("Сталь");
  string label=(string)selectedRow[steel?"Сталь":"Профиль"];
  var table=new DataTable();
  foreach(string key in new[]{"ID","Деталь","Профиль","Материал","Марка","Масса, кг"})
   table.Columns.Add(key,key=="ID"?typeof(int):key=="Масса, кг"?typeof(decimal):typeof(string));
  foreach(var v in data.Where(x=>IncludedPart(x)&&string.Equals(steel?Clean(x[4]):x[ProfileLabelField],label,StringComparison.OrdinalIgnoreCase)))
   table.Rows.Add(int.Parse(v[PartIdField],inv),v[PartNameField],v[1],v[4],v[20],Num(v[9]));
  if(table.Rows.Count!=(int)selectedRow["Детали"])throw new Exception("Состав профиля изменился. Перечитайте стадию.");
  caption=label+"   •   Деталей "+table.Rows.Count;
  return table;
 }
 static Action<int> AttachParts(DataGridView grid,TabControl tabs,Func<Model> model,Func<List<string[]>> source,Func<Result> result,DataGridView profileParts=null,Action refreshScope=null,bool assemblies=false,Func<DataRow,DataTable> marks=null,DataGridView nested=null){
  var page=grid.Parent;
  var panel=new Panel{Dock=DockStyle.Bottom,Visible=false,BackColor=Pale};
  var header=new Panel{Dock=DockStyle.Top,Height=36};
  var title=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(8,0,0,0),ForeColor=Blue};
  var close=new Button{Dock=DockStyle.Right,Width=110,Text="Свернуть"};Style(close);
  header.Controls.Add(title);header.Controls.Add(close);
  bool inlineRows=profileParts!=null;
  var parts=profileParts??Grid();parts.Name=marks!=null?"CategoryMarks":assemblies?"AssemblyRows":inlineRows?"ProfileParts":"PartBreakdown";parts.MultiSelect=inlineRows;
  string profileTitle="";
  if(inlineRows)parts.SelectionChanged+=(sender,args)=>title.Text=profileTitle+"   •   Выбрано "+parts.SelectedRows.Count;
  panel.Controls.Add(parts);panel.Controls.Add(header);
  if(inlineRows){
   panel.Dock=DockStyle.None;header.Visible=false;
   panel.Padding=new Padding(3,0,0,2);panel.BackColor=Blue;
   grid.Controls.Add(panel);panel.BringToFront();
  }else{page.Controls.Add(panel);grid.BringToFront();}
  grid.RowHeadersVisible=true;grid.RowHeadersWidth=34;grid.RowHeadersWidthSizeMode=DataGridViewRowHeadersWidthSizeMode.DisableResizing;
  int opened=-1,baseHeight=0;DataGridViewRow expanded=null;
  Padding original=Padding.Empty;bool arranging=false;
  Action position=()=>{
   if(!inlineRows||expanded==null||expanded.Index<0||expanded.DataGridView!=grid)return;
   var rect=grid.GetRowDisplayRectangle(expanded.Index,false);
   int top=rect.Top+baseHeight;
   int width=grid.ClientSize.Width-grid.RowHeadersWidth-SystemInformation.VerticalScrollBarWidth-1;
   panel.SetBounds(grid.RowHeadersWidth,rect.Height==0||rect.Top<grid.ColumnHeadersHeight?-panel.Height-1:top,Math.Max(width,1),panel.Height);
  };
  Action hide=()=>{
   opened=-1;panel.Visible=false;parts.DataSource=null;
   var old=expanded;expanded=null;
   if(old!=null&&old.DataGridView==grid&&old.Index>=0){old.DefaultCellStyle.Padding=original;old.Height=baseHeight;}
   grid.Invalidate();if(refreshScope!=null)refreshScope();
  };
  Action resize=()=>{
   if(!inlineRows){panel.Height=Math.Max(70,Math.Min(page.ClientSize.Height-75,(int)(page.ClientSize.Height*.65)));return;}
   if(arranging||expanded==null||expanded.DataGridView!=grid||expanded.Index<0)return;
   arranging=true;
   try{
    int available=grid.ClientSize.Height-grid.ColumnHeadersHeight-baseHeight-5;
    int needed=parts.ColumnHeadersHeight+3;
    for(int i=0;i<Math.Min(12,parts.RowCount);i++)needed+=Math.Max(34,parts.Rows[i].Height);
    if(nested!=null&&nested.DataSource is DataTable){
     needed=parts.ColumnHeadersHeight+3+34*Math.Min(12,parts.RowCount)+nested.ColumnHeadersHeight+8+34*Math.Min(12,((DataTable)nested.DataSource).Rows.Count);
    }
    panel.Height=Math.Max(70,Math.Min(available,needed));
    expanded.Height=baseHeight+panel.Height;
    expanded.DefaultCellStyle.Padding=new Padding(original.Left,original.Top,original.Right,original.Bottom+panel.Height);
    position();
   }finally{arranging=false;}
  };
  if(nested!=null)nested.DataSourceChanged+=(s,e)=>{
   resize();
   if(expanded!=null&&expanded.Index>=0&&expanded.DataGridView==grid&&nested.DataSource!=null&&grid.GetRowDisplayRectangle(expanded.Index,false).Bottom>grid.ClientSize.Height)
    grid.FirstDisplayedScrollingRowIndex=expanded.Index;
  };
  page.Resize+=(s,e)=>resize();
  if(inlineRows){grid.Scroll+=(s,e)=>position();grid.SizeChanged+=(s,e)=>resize();}
  close.Click+=(s,e)=>hide();grid.DataSourceChanged+=(s,e)=>hide();grid.Sorted+=(s,e)=>hide();
  grid.DataBindingComplete+=(s,e)=>{if(opened>=0)hide();};
  tabs.SelectedIndexChanged+=(s,e)=>hide();
  grid.CellPainting+=(s,e)=>{
   if(e.ColumnIndex!=-1||e.RowIndex<0)return;
   using(var back=new SolidBrush(Pale))e.Graphics.FillRectangle(back,e.CellBounds);
   if(marks!=null&&Convert.ToInt32(grid.Rows[e.RowIndex].Cells["Сборки"].Value)==0){e.Handled=true;return;}
   var box=e.CellBounds;if(inlineRows&&opened==e.RowIndex)box.Height=baseHeight;
   TextRenderer.DrawText(e.Graphics,opened==e.RowIndex?"−":"+",grid.Font,box,Blue,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
   e.Handled=true;
  };
  grid.CellToolTipTextNeeded+=(s,e)=>{if(e.ColumnIndex<0&&e.RowIndex>=0)e.ToolTipText=marks!=null?"Показать марки категории":assemblies?"Показать сборки марки":grid.Columns.Contains("Сталь")?"Показать детали марки стали":inlineRows?"Показать детали профиля":"Показать детали сборки";};
  Action<int> open=index=>{
   if(index<0||index>=grid.Rows.Count||result()==null)return;
   if(opened==index){hide();return;}
   hide();var row=((DataRowView)grid.Rows[index].DataBoundItem).Row;
   try{
    grid.UseWaitCursor=true;
    string text="";DataTable table;
    if(marks!=null){table=marks(row);if(table.Rows.Count==0)return;}
    else if(assemblies){
     var members=Members(row);
     table=members[0].Table.Clone();
     table.Columns.Add("ID",typeof(string));
     foreach(var member in members){
      var item=table.Rows.Add(member.ItemArray);
      item["ID"]=Guid.Parse((string)member["GUID"]).ToString("N").Substring(0,8);
     }
     table.Columns["ID"].SetOrdinal(0);
    }else table=inlineRows?ProfileParts(source(),row,out text):PartBreakdown(model(),source(),result(),row,out text);
    opened=index;resize();profileTitle=text;panel.Visible=true;title.Text=text;
    if(inlineRows){
     grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;
     expanded=grid.Rows[index];baseHeight=expanded.Height;original=expanded.InheritedStyle.Padding;
     Bind(parts,table);
     if(assemblies){
      parts.Columns["ID"].HeaderText="GUID";
      parts.Columns["ID"].HeaderCell.ToolTipText="Первые 8 знаков GUID сборки";
      parts.Columns["ID"].FillWeight=105;
      parts.Columns["Марка"].FillWeight=130;
     }else if(marks==null){
     parts.Columns["Профиль"].FillWeight=205;
     parts.Columns["Деталь"].FillWeight=180;
     parts.Columns["Масса, кг"].DefaultCellStyle.Format="N3";
     } parts.ClearSelection();resize();
     if(grid.GetRowDisplayRectangle(index,false).Bottom>grid.ClientSize.Height||!expanded.Displayed)grid.FirstDisplayedScrollingRowIndex=index;
     position();panel.BringToFront();grid.Invalidate();if(refreshScope!=null)refreshScope();return;
    }
    Bind(parts,table);
    parts.Columns["ID"].FillWeight=88;parts.Columns["Деталь"].FillWeight=155;
    parts.Columns["Профиль"].FillWeight=175;parts.Columns["Причина"].FillWeight=180;
    foreach(string key in new[]{"СМ, кг","Tekla, кг","Δ, кг","Δ, %"}){
     var c=parts.Columns[key];c.FillWeight=105;c.DefaultCellStyle.NullValue="—";
     c.DefaultCellStyle.ForeColor=Ink;
     c.DefaultCellStyle.Format=key.StartsWith("Δ")?"+0.000;-0.000;0.000":"N3";
    }
    parts.ClearSelection();
    foreach(DataGridViewRow line in parts.Rows){
     if(line.Cells["Причина"].Value.ToString()=="")break;
     line.DefaultCellStyle.BackColor=Color.FromArgb(255,239,222);
     foreach(string k in new[]{"Δ, кг","Δ, %"})line.Cells[k].Style.ForeColor=Color.DarkRed;
    }
    grid.Invalidate();
   }catch(Exception ex){hide();MessageBox.Show(grid,ex.GetBaseException().Message,"FastSM");}
   finally{grid.UseWaitCursor=false;}
  };
  grid.CurrentCellChanged+=(s,e)=>{if(opened>=0&&(grid.CurrentCell==null||grid.CurrentCell.RowIndex!=opened))hide();};
  grid.CellClick+=(s,e)=>{if(e.ColumnIndex==-1)open(e.RowIndex);};
  grid.CellDoubleClick+=(s,e)=>{if(e.ColumnIndex>=0)open(e.RowIndex);};
  grid.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter&&grid.CurrentRow!=null){e.SuppressKeyPress=true;open(grid.CurrentRow.Index);}};
  return open;
 }
}







