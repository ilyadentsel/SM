using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

partial class FastSM {
 sealed class ComparisonData {
  public sealed class Mass {
   public decimal oldKg,newKg;
   public decimal Difference {get{return newKg-oldKg;}}
   public bool Changed {get{return Rounded(Difference)!=0;}}
   public void Add(Mass m){oldKg+=m.oldKg;newKg+=m.newKg;}
  }
  public sealed class Line {
   public string first,second;
   public Mass sum=new Mass();
   public Dictionary<int,Mass> cells=new Dictionary<int,Mass>();
   public int count;
  }
  // Aggregate by profile, grade and category before separating increases from decreases.
  public decimal oldMass,newMass,added,removed;
  public bool history,profiles,grades,marks;
  public SortedDictionary<int,string> names=new SortedDictionary<int,string>();
  public List<Line>[] pages=new List<Line>[5];
  public static decimal Rounded(decimal kg){return decimal.Round(kg,2,MidpointRounding.AwayFromZero);}
  public ComparisonData(CompareSnapshot before,CompareSnapshot after){
   history=before!=null;
   bool legacy=history&&before.legacy;
   marks=history&&!legacy;
   profiles=history&&before.lines.All(l=>!string.IsNullOrWhiteSpace(l.profile));
   grades=history&&before.lines.All(l=>!string.IsNullOrWhiteSpace(l.grade));
   profiles&=grades;
   var categories=new Dictionary<int,Line>();
   var assemblies=new Dictionary<Tuple<int,string>,Line>();
   var byProfile=new Dictionary<Tuple<string,string>,Line>();
   var bySteel=new Dictionary<string,Line>();
   foreach(bool old in new[]{true,false}){
    var snapshot=old?before:after;
    if(snapshot==null)continue;
    foreach(var kv in snapshot.names)names[kv.Key]=(kv.Value??"").Replace('|',' ');
    foreach(var item in snapshot.lines){
     if(!names.ContainsKey(item.category))names[item.category]="";
     var key=Tuple.Create(item.profile??"",item.grade??"");
     Line row;
     if(!byProfile.TryGetValue(key,out row))byProfile[key]=row=new Line{first=key.Item1,second=key.Item2};
     Mass cell;
     if(!row.cells.TryGetValue(item.category,out cell))row.cells[item.category]=cell=new Mass();
     if(old)cell.oldKg+=item.kg;else cell.newKg+=item.kg;
     if(old&&!marks)continue;
     var mark=Tuple.Create(item.category,item.mark??"");
     Line assembly;
     if(!assemblies.TryGetValue(mark,out assembly))
      assemblies[mark]=assembly=new Line{first=mark.Item2.Length==0?"Без префикса":mark.Item2};
     if(old)assembly.sum.oldKg+=item.kg;else assembly.sum.newKg+=item.kg;
    }
   }
   foreach(int id in names.Keys.ToArray()){
    if(id==0)names[id]="Без категории";
    if(string.IsNullOrWhiteSpace(names[id]))names[id]="Категория "+id;
    categories[id]=new Line{first=id==0?"—":id.ToString(),second=names[id]};
   }
   foreach(var entry in assemblies)entry.Value.second=names[entry.Key.Item1];
   foreach(var row in byProfile.Values){
    foreach(var pair in row.cells){
     var m=pair.Value;
     if(legacy&&profiles){m.newKg=Rounded(m.newKg);m.oldKg=Rounded(m.oldKg);}
     if(history&&profiles){
      if(m.Difference>0)added+=m.Difference;else removed+=m.Difference;
     }
     row.sum.Add(m);categories[pair.Key].sum.Add(m);
    }
    oldMass+=row.sum.oldKg;newMass+=row.sum.newKg;
    Line steel;
    if(!bySteel.TryGetValue(row.second,out steel))bySteel[row.second]=steel=new Line{first=row.second};
    steel.sum.Add(row.sum);
    if(row.sum.newKg>0)steel.count++;
   }
   if(legacy){oldMass=before.printedMass??oldMass;newMass=after.lines.Sum(l=>l.kg);}
   pages[0]=categories.OrderBy(z=>z.Key).Select(z=>z.Value).ToList();
   pages[1]=assemblies.Values.OrderBy(r=>new AssemblyMark(r.first)).ThenBy(r=>r.second).ToList();
   pages[2]=pages[4]=byProfile.Values.Where(r=>profiles||r.sum.newKg!=0).OrderBy(r=>new AssemblyMark(r.first)).ThenBy(r=>r.second).ToList();
   pages[3]=bySteel.Values.Where(r=>grades||r.sum.newKg!=0).OrderBy(r=>r.first).ToList();
   foreach(var grade in pages[3])grade.second=grade.count.ToString();
  }
  public bool Available(int tab){return tab==0?history:tab==1?marks:tab==3?grades:profiles;}
 }

 static string CompareNumber(decimal v,bool signed=false){
  v=ComparisonData.Rounded(v);
  return v.ToString(signed?"+#,##0.00;−#,##0.00;0.00":"N2",CultureInfo.GetCultureInfo("ru-RU"));
 }
 static Color ChangeColor(decimal x){return x>0?Blue:x<0?Color.FromArgb(174,54,39):Ink;}
 static void RenderComparison(DataGridView grid,ComparisonData data,int tab,bool onlyChanges){
  bool sheet=tab==4,known=data.Available(tab);
  var headers=new List<string>{new[]{"№","Марка","Профиль","Сталь","Профиль"}[tab],
   new[]{"Категория","Категория","Сталь","Профилей после","Сталь"}[tab]};
  if(sheet){headers.AddRange(data.names.Values);headers.Add("Итого, кг");}
  else headers.AddRange(new[]{"На чертеже, кг","В модели, кг","Разница, кг","Разница, %"});
  grid.SuspendLayout();
  try{
   grid.Rows.Clear();grid.Columns.Clear();
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
   int n=0;
   foreach(string h in headers){
    var c=new DataGridViewTextBoxColumn{Name="c"+n,HeaderText=h,SortMode=DataGridViewColumnSortMode.NotSortable};
    c.MinimumWidth=n==0?(tab==0?45:126):n==1?(tab<=1?155:93):sheet?83:106;
    c.FillWeight=n==0?(tab==0?45:170):n==1?(tab<=1?225:120):110;
    if(n>=2)c.HeaderCell.Style.Alignment=c.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
    grid.Columns.Add(c);n++;
   }
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   grid.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.True;
   grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize;
   grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
   grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
   foreach(var row in data.pages[tab]){
    if(known&&onlyChanges&&!row.sum.Changed&&!(sheet&&row.cells.Values.Any(c=>c.Changed)))continue;
    var m=row.sum;
    string name=row.first;
    if(known&&tab!=0&&m.Changed){
     if(m.oldKg==0)name+="  + новый";
     if(m.newKg==0)name+="  − исключён";
    }
    var cells=new List<string>{name,row.second};
    var highlights=new Dictionary<int,decimal>();
    if(sheet){
     foreach(var id in data.names.Keys.Concat(new[]{-1})){
      ComparisonData.Mass v;
      if(id==-1)v=m;
      else if(!row.cells.TryGetValue(id,out v)){cells.Add("");continue;}
      bool change=known&&v.Changed;
      if(change)highlights[cells.Count]=v.Difference;
      cells.Add((change?CompareNumber(v.oldKg)+"\n→ ":"")+CompareNumber(v.newKg));
     }
    }else{
     cells.Add(known?CompareNumber(m.oldKg):"—");cells.Add(CompareNumber(m.newKg));
     cells.Add(known&&m.Changed?CompareNumber(m.Difference,true):"—");
     cells.Add(known&&m.Changed&&m.oldKg!=0?CompareNumber(100*m.Difference/m.oldKg,true)+" %":"—");
     if(known&&m.Changed)highlights[4]=m.Difference;
    }
    var line=grid.Rows[grid.Rows.Add(cells.ToArray())];
    foreach(var item in highlights){
     var style=line.Cells[item.Key].Style;
     style.ForeColor=style.SelectionForeColor=ChangeColor(item.Value);
     style.BackColor=style.SelectionBackColor=item.Value>0?Color.FromArgb(226,246,239):Color.FromArgb(255,237,233);
    }
   }
   grid.ClearSelection();
  }finally{grid.ResumeLayout(true);}
 }

 static void RenderRevisionSheet(DataGridView grid){
  int count=MetalTotal().history.Length;
  grid.SuspendLayout();
  try{
   grid.Rows.Clear();grid.Columns.Clear();
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
   var headers=new List<string>{"Профиль","Сталь"};
   headers.AddRange(titles.Select(t=>t.Replace('|',' ')));headers.Add("Общая масса, кг");
   for(int i=1;i<=count;i++)headers.Add("Изм. "+i);
   headers.Add("Площадь окраски, м²");
   for(int i=0;i<headers.Count;i++){
    var col=new DataGridViewTextBoxColumn{Name="r"+i,HeaderText=headers[i],SortMode=DataGridViewColumnSortMode.NotSortable};
    col.MinimumWidth=i==0?160:i<=N+1?94:140;
    if(i<2){
     col.AutoSizeMode=DataGridViewAutoSizeColumnMode.None;
     col.Width=col.MinimumWidth;
     col.Frozen=true;
    }
    if(i==headers.Count-2){
     col.HeaderCell.Style.BackColor=col.HeaderCell.Style.SelectionBackColor=Blue;
     col.HeaderCell.Style.ForeColor=col.HeaderCell.Style.SelectionForeColor=Color.White;
    }
    if(i>=2)col.HeaderCell.Style.Alignment=col.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
    grid.Columns.Add(col);
   }
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   foreach(var row in rows.Where(r=>r.history!=null)){
    var cells=new List<string>{row.label!=""?row.label:row.left,row.mat.Split('|')[0]};
    foreach(decimal m in row.v.Take(N+1))cells.Add(m==0?"":CompareNumber(m));
    for(int i=0;i<count;i++)cells.Add(RevisionText(row,i));
    cells.Add(row.v[N+1]==0?"":CompareNumber(row.v[N+1]));
    var line=grid.Rows[grid.Rows.Add(cells.ToArray())];
    if(row.source==null)line.DefaultCellStyle.BackColor=Pale;
    for(int i=N+3;i<N+3+count;i++)if(cells[i]!=""){
     line.Cells[i].Style.ForeColor=cells[i][0]=='+'?Blue:Color.FromArgb(174,54,39);
    }
   }
   grid.ClearSelection();
   grid.FirstDisplayedScrollingColumnIndex=Math.Max(0,grid.Columns.Count-2);
  }finally{grid.ResumeLayout(true);}
 }
 static bool ConfirmComparison(CompareSnapshot before,CompareSnapshot after,string caption,List<Row> plain){
  var data=new ComparisonData(before,after);
  int available=data.history?TrimEmptyRevisions():0;
  var currentRows=rows;
  List<Row> nextRows=null;
  bool canAdd=before!=null&&before.numbered>0&&!before.collapsed;
  if(canAdd){
   // The active number compares with its base. A new one compares with
   // the selected drawing. Test the actual cells for that second case.
   try{
    rows=new List<Row>(plain);
    ApplyHistory(before,true);after.Verify();
    if(TrimEmptyRevisions()==before.numbered+1)nextRows=rows;
   }finally{rows=currentRows;}
  }
  using(var f=new Form{Text="FastSM   •   Обновление спецификации",Font=new Font("Segoe UI",10),
    MinimumSize=new Size(940,540),ClientSize=new Size(1140,700),StartPosition=FormStartPosition.CenterScreen,
    BackColor=Color.White,ForeColor=Ink,Padding=new Padding(14)}){
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6};
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(int h in new[]{58,72,0,38,-1,50})layout.RowStyles.Add(h<0?new RowStyle(SizeType.Percent,100):h==0?new RowStyle(SizeType.AutoSize):new RowStyle(SizeType.Absolute,h));
   f.Controls.Add(layout);
   var title=new Label{Text="  Обновить СМ     •     "+caption,Font=new Font("Segoe UI Semibold",13),
    BackColor=Ink,ForeColor=Color.White,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true};
   layout.Controls.Add(title,0,0);
   var totals=new TableLayoutPanel{ColumnCount=5,RowCount=2,Dock=DockStyle.Fill,BackColor=Pale};
   layout.Controls.Add(totals,0,1);
   string[] labels={"На чертеже, кг","Добавлено, кг","Убрано, кг","Разница, кг","В модели, кг"};
   decimal[] values={data.oldMass,data.added,data.removed,data.newMass-data.oldMass,data.newMass};
   for(int i=0;i<5;i++){
    totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20));
    bool show=i==4||((i==1||i==2)?data.profiles:data.history);
    bool signed=i>0&&i<4;
    totals.Controls.Add(new Label{Text=labels[i],Dock=DockStyle.Fill,TextAlign=ContentAlignment.BottomCenter},i,0);
    totals.Controls.Add(new Label{Text=show?CompareNumber(values[i],signed):"—",Font=new Font("Segoe UI Semibold",12),
     Dock=DockStyle.Fill,ForeColor=show&&signed?ChangeColor(values[i]):Ink,TextAlign=ContentAlignment.TopCenter},i,1);
   }
   string warning=string.Join("  ",new[]{before==null?"Нет сохранённых данных для сравнения.":before.warning,after.warning,
    before!=null&&before.collapsed?"Старые автоматические столбцы объединены в «Изм. 1» от первой версии СМ.":""}
    .Where(w=>!string.IsNullOrWhiteSpace(w)).Distinct());
   if(warning.Length>0)layout.Controls.Add(new Label{Text=warning,AutoSize=true,Dock=DockStyle.Fill,UseMnemonic=false,
    ForeColor=Color.FromArgb(141,74,14),Padding=new Padding(3)},0,2);
   var options=new Panel{Dock=DockStyle.Fill};
   var only=new CheckBox{Name="OnlyChanges",Text="Только изменения",Dock=DockStyle.Right,Width=185,Checked=data.history};
   var note=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
   options.Controls.Add(note);options.Controls.Add(only);
   layout.Controls.Add(options,0,3);
   var tabs=StudioTabs();tabs.Name="CompareTabs";
   foreach(string tab in new[]{"Категории","Сборки","Профили","Сталь","Спецификация"})tabs.TabPages.Add(tab);
   bool redistributed=data.pages[2].Any(r=>!r.sum.Changed&&r.cells.Values.Any(c=>c.Changed));
   tabs.SelectedIndex=data.history&&!data.profiles?0:data.profiles&&redistributed?4:2;
   layout.Controls.Add(tabs,0,4);
   var grid=Grid();grid.Name="ComparisonGrid";
   var toggle=new Button{Name="ToggleRevisions",Size=new Size(150,38)};
   Style(toggle);
   after.showChanges=available>0&&before.showChanges;
   bool next=false;
   var add=new Button{Name="AddRevision",Size=new Size(180,38)};
   Style(add);
   Action controls=()=>{
    toggle.Enabled=available>0||next;
    toggle.Text=!toggle.Enabled&&data.history?"Нет изменений":after.showChanges?"Скрыть Изм.":"Показать Изм.";
    toggle.BackColor=after.showChanges?Blue:Color.White;
    toggle.ForeColor=after.showChanges?Color.White:Ink;
    toggle.FlatAppearance.MouseOverBackColor=after.showChanges?Ink:Pale;
    add.Visible=canAdd&&(after.showChanges||available==0&&nextRows!=null);
    add.Enabled=nextRows!=null;
    if(canAdd)add.Text=(next?"Отменить":"Добавить")+" Изм. "+(before.numbered+1);
   };
   controls();
   Action render=()=>{
    int tab=tabs.SelectedIndex;
    if(tab<0)return;
    only.Visible=tab!=4||!after.showChanges;only.Enabled=data.Available(tab);
    if(grid.Parent!=tabs.SelectedTab)tabs.SelectedTab.Controls.Add(grid);
    if(tab==4&&after.showChanges){
     only.Enabled=false;
     RenderRevisionSheet(grid);
     int number=MetalTotal().history.Length;
     note.Text=(next||before.numbered==0?"Добавится":"Пересчитывается")+" «Изм. "+number+"» "+
      (number==1?"от первой версии СМ.":"от версии «Изм. "+(number-1)+"».")+
      (canAdd&&nextRows==null?" Для нового номера нет изменений объёма.":" Вверху показана разница с чертежом.");
     return;
    }
    RenderComparison(grid,data,tab,only.Checked);
    note.Text=!only.Enabled?"Сравнение недоступно. Показаны данные модели.":
     grid.Rows.Count==0&&only.Checked?"Здесь масса не изменилась. Снимите флажок, чтобы увидеть все строки.":
     !data.profiles?"Сравнение доступно только по восстановленным итогам.":
     tab==4?"Изменённые ячейки показывают массу на чертеже → массу в модели, кг.":
     "Добавлено и убрано по профилям, стали и категориям.";
   };
   tabs.SelectedIndexChanged+=(s,e)=>render();
   only.CheckedChanged+=(s,e)=>render();
   render();
   var buttons=new FlowLayoutPanel{FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Fill,WrapContents=false};
   var accept=new Button{Name="ConfirmUpdate",Text="Подтвердить обновление",Size=new Size(236,38),DialogResult=DialogResult.OK,Enabled=data.history};
   var cancel=new Button{Name="CancelUpdate",Text="Отмена",Size=new Size(120,38),DialogResult=DialogResult.Cancel};
   Style(accept,true);Style(cancel);
   Action<bool> setNext=value=>{
    if(value&&nextRows==null)return;
    rows=value?nextRows:currentRows;
    next=value;
    after.showChanges=next||available>0&&after.showChanges;
    controls();
    if(tabs.SelectedIndex!=4)tabs.SelectedIndex=4;else render();
   };
   toggle.Click+=(s,e)=>{after.showChanges=!after.showChanges;setNext(false);};
   add.Click+=(s,e)=>setNext(!next);
   buttons.Controls.Add(accept);buttons.Controls.Add(toggle);buttons.Controls.Add(add);buttons.Controls.Add(cancel);
   var native=TextModeSwitch();native.Margin=new Padding(4,11,12,0);buttons.Controls.Add(native);
   if(!data.history){
    var allow=new CheckBox{Name="AllowUncompared",Text="Обновить без сравнения",Size=new Size(270,38)};
    allow.CheckedChanged+=(s,e)=>accept.Enabled=allow.Checked;
    buttons.Controls.Add(allow);
   }
   f.CancelButton=cancel;
   layout.Controls.Add(buttons,0,5);
   return f.ShowDialog()==DialogResult.OK&&accept.Enabled;
  }
 }
}
