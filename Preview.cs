using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Tekla.Structures.Model;
using D=Tekla.Structures.Drawing;
partial class FastSM {
 static bool extended;
 static string modelPath;
 static bool includeRounds;
 static bool RoundProfile(string profile){
  string value=(profile??"").TrimStart();
  return value.StartsWith("D",StringComparison.OrdinalIgnoreCase)||value.StartsWith("PD",StringComparison.OrdinalIgnoreCase);
 }
 static Result readyResult;
 class Result {
  public DataTable review;public int massIssues;
  public decimal? reference;
  public Dictionary<string,ControlWeight> control=new Dictionary<string,ControlWeight>(StringComparer.OrdinalIgnoreCase);
  public List<Row> table;public decimal totalMass;public List<Item> items;public string[] headers;public int[] edges;public Dictionary<int,int> slots;
  public DataTable totals=new DataTable(),details=new DataTable();
  public int blocked,conflicts,blank,zeroRounds;
  public string summary,headline;
 }
 static Result Prepare(int phase,bool automatic){
  var slots=Slots(new Model());
  var labels=DisplayNames(slots);
  extended=true;
  var data=Dump(phase);
  return Calculate(slots,labels,data,automatic,new LocalEdits(new Model(),phase).Load(data));
 }
 class AssemblyInput {
  public string key,phase,name,mark,manual,profiles,prefix;
  public int count,parts,zero;
  public decimal mass;
  public List<Item> members=new List<Item>();
  public string suggestion,status,assigned;
 }
 static List<AssemblyInput> PrepareInputs(Dictionary<int,int> slots,List<string[]> data){
  var inputs=new List<AssemblyInput>();
  // The key includes every profile field used by Decode except category.
  // Non-deck, single-item profiles reuse geometry with the actual mass and area.
  var templates=new Dictionary<object,List<Item>>();
  foreach(var g in data.Where(v=>includeRounds||!RoundProfile(v[1])).GroupBy(x=>x[18])){
   Guid guid;if(!Guid.TryParse(g.Key,out guid)||guid==Guid.Empty)throw new Exception("Нет GUID сборки");
   var v=g.First();
   var input=new AssemblyInput{prefix=v.Length>PrefixField?v[PrefixField]:"",key=g.Key,phase=v[0],name=string.IsNullOrWhiteSpace(v[19])?v[21]:v[19],mark=v[20],manual=v[6],count=g.Count(),profiles=string.Join(",",g.Select(z=>z[1]).Distinct())};
   foreach(var row in g){
    if(row[6]!=v[6]||row[20]!=v[20])throw new Exception("Разные свойства сборки "+g.Key);
    var key=new {profile=row[1],standard=row[2],full=row[3],material=row[4],norm=row[5],special=row[7],tpl=row[8],gost=row[11],title=row[12],native=row.Length>PlateField?row[PlateField]:null};
    List<Item> decoded;
    bool reuse=templates.TryGetValue(key,out decoded);
    if(!reuse){
     var local=(string[])row.Clone();local[6]="";
     decoded=Decode(local,slots);
     if(decoded.Count==0||(decoded.Count==1&&decoded[0].kind!="Настил"))templates[key]=decoded;
    }
    if(row.Length>ProfileLabelField)row[ProfileLabelField]=decoded.Count==0?null:decoded[0].kind=="Лист"&&!IsWeldProfile(row[1])?"Лист "+decoded[0].label.TrimStart('-')+" мм":row[1];
    if(decoded.Count==0)continue;
    decimal weight=Num(row[9]),area=Num(row[10]);
    if(includeRounds&&RoundProfile(row[1])&&weight==0&&area>0)input.zero++;
    else if(weight<=0||area<=0)throw new Exception("Проверьте массу и площадь "+row[1]);
    if(reuse){
     var item=decoded[0].CopyToColumn(-1);item.kg=weight;item.area=area/1000000m;
     input.members.Add(item);input.mass+=weight;
    }else{
     decimal sum=decoded.Sum(z=>z.kg);
     if(Math.Abs(sum-weight)>.000001m)throw new Exception("Не сходится масса "+row[1]);
     input.members.AddRange(decoded);input.mass+=sum;
    }
    input.parts++;
   }
   if(input.parts>0)inputs.Add(input);
  }
  return inputs;
 }
 static Result Calculate(Dictionary<int,int> slots,Dictionary<int,string> labels,List<string[]> data,bool automatic,Dictionary<string,string> edits,List<AssemblyInput> inputs=null){
  var r=new Result();
  foreach(string col in new[]{"№","Категория","Сборки","Детали","Масса, кг"})r.totals.Columns.Add(col,col=="Масса, кг"?typeof(decimal):col=="№"||col=="Категория"?typeof(string):typeof(int));
  foreach(string col in new[]{"Статус","Марка","Сборка","В модели","Предложение","Итог","Детали","Масса, кг","Профили","GUID"})r.details.Columns.Add(col,col=="Масса, кг"?typeof(decimal):col=="Детали"?typeof(int):typeof(string));
  var items=new List<Item>();var counts=new int[N+1];var parts=new int[N+1];var mass=new decimal[N+1];
  if(inputs==null)inputs=PrepareInputs(slots,data);
  foreach(var raw in data){
   if(!includeRounds&&RoundProfile(raw[1]))continue;
   string key=raw[18];
   if(!r.control.ContainsKey(key))r.control.Add(key,new ControlWeight{kg=raw.Length>AssemblyWeightField?ReadControl(raw[AssemblyWeightField]):null,bit=16384});
  }
  if(automatic)PrepareWelds(inputs,labels);
  foreach(var g in inputs){
   string id=g.manual,status="Вручную",hint="";
   if(automatic){
    if(g.assigned==null)g.assigned=Categories.Decide(g.phase,g.name,g.mark,g.manual,labels,out g.suggestion,out g.status,g.profiles,g.count,WeldParent(g.key,g.phase,g.mark,g.profiles,labels));
    id=g.assigned;hint=g.suggestion;status=g.status;
   }
   string chosen;
   if(edits.TryGetValue(g.key,out chosen)){id=chosen;status="Сохранено";}
   int key,col=N;
   bool missing=string.IsNullOrWhiteSpace(id)||id=="0";
   bool invalid=!missing&&(!int.TryParse(id,out key)||!slots.TryGetValue(key,out col));
   if(invalid){status="Нет названия";col=N;}
   if(missing&&!automatic)status="Без категории";
   if(invalid||automatic&&missing)r.blocked++;
   if(status=="Расхождение")r.conflicts++;
   if(col==N)r.blank++;
   if(col!=N)r.control[g.key].bit=Bit(int.Parse(id));
   r.zeroRounds+=g.zero;
   counts[col]++;parts[col]+=g.parts;mass[col]+=g.mass;
   foreach(var item in g.members){var copy=item.CopyToColumn(col==N?-1:col);copy.prefix=g.prefix;items.Add(copy);}
   r.details.Rows.Add(status,g.mark,g.name,g.manual,hint,col==N?"":id,g.parts,g.mass,g.profiles,g.key);
  }
  r.items=items;r.headers=titles;r.edges=FastSM.x;r.slots=slots;
  Build(items);
  var total=rows.Single(z=>z.left=="Всего масса металла:");
  r.table=new List<Row>(rows);r.totalMass=total.v[N];
  r.reference=ReferenceMass(new Dictionary<int,int>{{0,0}},n=>r);
  foreach(var pair in slots.OrderBy(x=>x.Value)){
   int j=pair.Value;
   if(Math.Abs(total.v[j]-mass[j])>.000001m)throw new Exception("Ошибка распределения массы");
   r.totals.Rows.Add(pair.Key.ToString(),labels[pair.Key],counts[j],parts[j],mass[j]);
  }
  if(r.blank>0)r.totals.Rows.Add("—","Без категории",counts[N],parts[N],mass[N]);
  if(Math.Abs(total.v[N]-mass.Sum())>.000001m)throw new Exception("Ошибка итоговой массы");
  r.headline=string.Format("Сборок  {0}     •     Деталей  {1}     •     Масса  {2:N2} кг",counts.Sum(),parts.Sum(),mass.Sum());
  r.review=ReviewRows(r,data);
  r.summary=string.Format("Сборок {0}    •    Деталей {1}    •    {2:N2} кг    •    Без категории {3}    •    Расхождений {4}",counts.Sum(),parts.Sum(),mass.Sum(),r.blank,r.conflicts);
  if(r.zeroRounds>0)r.summary+="   •   D/PD с нулевой массой: "+r.zeroRounds;
  Console.WriteLine(r.summary);return r;
 }
 static void PreviewOnly(int phase,string mode){
  if(mode!="auto"&&mode!="manual")throw new Exception("auto / manual");
  var r=Prepare(phase,mode=="auto");
  foreach(DataRow row in r.totals.Rows)Console.WriteLine(string.Join("\t",row.ItemArray));
  foreach(DataRow row in r.details.Rows)if((string)row[0]!="Вручную")Console.WriteLine(string.Join("\t",row.ItemArray));
  if(r.blocked>0)throw new Exception("Требуют решения "+r.blocked);
 }
 static void Bind(DataGridView grid,DataTable data){
  grid.SuspendLayout();
  try{
   grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
   grid.DataSource=data;
   bool totals=data.Columns.Contains("Категория");bool massView=data.Columns.Contains("Δ, кг");
   foreach(DataGridViewColumn c in grid.Columns){
    if(c.Name=="GUID"||c.Name=="Состав"||c.Name=="Профили"){c.Visible=false;continue;}
    int weight;
    switch(c.Name){
     case "№":weight=56;break;
     case "Сталь":case "Профиль":weight=320;break;
     case "Категория":weight=410;break;
     case "Статус":weight=104;break;
     case "Марка":weight=118;break;
     case "Сборка":weight=148;break;
     case "В модели":weight=90;break;
     case "Предложение":weight=158;break;
     case "Итог":weight=60;break;
     case "Tekla, кг":weight=110;c.DefaultCellStyle.Format="N2";break;
     case "Δ, кг":case "Δ, %":
      weight=94;c.DefaultCellStyle.NullValue="—";
      c.DefaultCellStyle.Format=c.Name=="Δ, кг"?"+#,##0.00;-#,##0.00;0.00":"+0.000;-0.000;0.000";
      c.DefaultCellStyle.ForeColor=Color.DarkRed;
      c.HeaderCell.ToolTipText=c.Name=="Δ, кг"?"СМ минус Tekla":"Разница в процентах от массы Tekla";break;
     case "Масса, кг":if(massView)c.HeaderText="СМ, кг";weight=totals?188:120;c.DefaultCellStyle.Format="N2";break;
     default:weight=totals?140:78;break;
    }
    if(massView&&data.Columns.Contains("Предложение")){
     if(c.Name=="Сборка"||c.Name=="Марка"||c.Name=="Статус")weight=96;
     if(c.Name=="Предложение")weight=110;
    }
    c.MinimumWidth=weight*3/4;
    c.FillWeight=weight;
    c.AutoSizeMode=DataGridViewAutoSizeColumnMode.NotSet;
    c.Resizable=DataGridViewTriState.False;
    if(c.Name=="Итог"||c.Name=="В модели"||c.Name=="№")
     c.HeaderCell.Style.Alignment=c.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
    else if(c.ValueType!=typeof(string))
     c.HeaderCell.Style.Alignment=c.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
    else c.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
   }
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
  }finally{grid.ResumeLayout(true);}
 }
 static CheckBox TextModeSwitch(){
  var box=new CheckBox{Name="NativeDxfText",Text="Текст AutoCAD",AutoSize=true,Checked=!vector,ForeColor=Ink,Cursor=Cursors.Hand};
  box.CheckedChanged+=(sender,e)=>vector=!box.Checked;
  return box;
 }
 // Keep assignments pending until the user confirms the selected table.
 sealed class UpdateReview {
  public readonly int number;
  public readonly bool automatic;
  public readonly List<string[]> parts;
  public readonly Dictionary<string,string> edits;
  public readonly HashSet<string> changed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  readonly LocalEdits store;
  public Result result;
  public UpdateReview(int number,bool automatic,List<string[]> parts,Result result,LocalEdits store){
   this.number=number;this.automatic=automatic;this.parts=parts;this.result=result;
   this.store=store;edits=store.Load(parts);
  }
  public DataTable Problems(Result current){
   var table=current.details.Clone();
   table.Columns.Add("ID",typeof(string)).SetOrdinal(0);
   foreach(DataRow row in current.details.Rows){
    var key=(string)row["GUID"];
    if(row["Итог"].ToString()!="")continue;
    var line=table.NewRow();
    foreach(DataColumn col in current.details.Columns)line[col.ColumnName]=row[col];
    line["ID"]=Guid.Parse(key).ToString("N").Substring(0,8);
    table.Rows.Add(line);
   }
   return table;
  }
  public void Save(){if(changed.Count>0)store.Save(changed,edits);}
 }
 static bool Choose(Model model,D.DrawingHandler dh,out int phase,UpdateReview review=null){

  phase=0;if(review==null)modelPath=null;
  var phases=new List<Phase>();
  var requested=new HashSet<int>();
  var loaded=new Dictionary<int,List<string[]>>();
  Application.EnableVisualStyles();
  using(var f=new Form{Text="FastSM",StartPosition=FormStartPosition.CenterScreen,Font=new Font("Segoe UI",10),ClientSize=new Size(510,200),MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedSingle,ForeColor=Ink,BackColor=Color.White,Padding=Padding.Empty,AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi}){
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7};
   foreach(int h in new[]{62,48,0,-1,0,0,48})layout.RowStyles.Add(new RowStyle(h<0?SizeType.Percent:SizeType.Absolute,h<0?100:h));
   layout.Visible=false;
   f.Controls.Add(layout);
   var firstPick=new Button{Text="Выбор стадии"};
   var firstAll=new Button{Text="Считать все"};
   var firstUpdate=new Button{Text="Обновить СМ"};
   var startPanel=StartPanel(firstPick,firstAll,firstUpdate);f.Controls.Add(startPanel);
   Action enterWorkspace=()=>{
    if(!startPanel.Visible)return;
    f.SuspendLayout();
    float k=startPanel.Width/510f;
    startPanel.Visible=false;f.FormBorderStyle=FormBorderStyle.Sizable;f.MaximizeBox=true;
    f.MinimumSize=new Size((int)(1040*k),(int)(590*k));f.ClientSize=new Size((int)(1060*k),(int)((review==null?600:650)*k));
    f.Padding=new Padding((int)(16*k));layout.Visible=true;
    var screen=Screen.FromControl(f).WorkingArea;
    f.Location=new Point(screen.Left+Math.Max(0,(screen.Width-f.Width)/2),screen.Top+Math.Max(0,(screen.Height-f.Height)/2));
    f.ResumeLayout(true);f.Refresh();
   };
   var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,BackColor=Ink,Margin=new Padding(0)};
   var badge=BeamMark();badge.Size=new Size(64,62);badge.Margin=Padding.Empty;
   var brand=new Label{Text="FastSM",Width=94,Height=62,Margin=Padding.Empty,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI Semibold",15),ForeColor=Color.White};
   var settings=new Button{Text="Параметры  ▾",Width=118,Height=32};
   Style(settings);
   var editNames=new Button{Text="Категории",Width=106,Height=32};Style(editNames);
   var options=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=44,Visible=false,BackColor=Pale,Padding=new Padding(8,5,0,0),WrapContents=false};
   var stages=new ComboBox{Width=216,DropDownStyle=ComboBoxStyle.DropDownList};

   var readAll=new Button{Text="Считать все",Width=104,Height=32};
   var pickStages=new Button{Text="Выбор стадии",Width=128,Height=32};
   Style(readAll);Style(pickStages,true);
   stages.Width=200;stages.DropDownWidth=450;
   var mode=new ComboBox{Width=158,DropDownStyle=ComboBoxStyle.DropDownList};
   mode.Items.AddRange(new[]{"Ручной","Автоматический"});mode.SelectedIndex=review==null||review.automatic?1:0;
   var refresh=new Button{Text="Перечитать",Width=108,Height=32};
   var lines=new ComboBox{Width=84,MaxLength=6,AccessibleName="Минимум строк в секции"};
   lines.Items.AddRange(new object[]{"Авто","20","25","30","35","40","0"});
   lines.SelectedIndex=0;
   var tip=new ToolTip();
   tip.SetToolTip(lines,"Авто — как раньше. Число — перенос после группы профиля. 0 — одна секция.");
   f.FormClosed+=(s,e)=>tip.Dispose();
   Func<bool> validLines=()=>{
    
    var value=lines.Text.Trim();
    int number;
    if(string.Equals(value,"Авто",StringComparison.OrdinalIgnoreCase))minLines=-1;
    else if(int.TryParse(value,out number)&&number>=0)minLines=number;
    else {
     
     MessageBox.Show(f,"Введите целое число от 0 или выберите «Авто».","FastSM");
     if(!options.Visible)settings.PerformClick();lines.Focus();lines.SelectAll();return false;
    } return true;
   };

   tip.SetToolTip(readAll,"Стадии 1, 205, 207, 208, 808 и 809");
   tip.SetToolTip(firstAll,tip.GetToolTip(readAll));
   tip.SetToolTip(refresh,"Заново загрузить выбранные стадии");
   Style(refresh);stages.Margin=new Padding(0,18,14,0);
   foreach(var b in new[]{pickStages,readAll,refresh,editNames,settings}){
    b.Margin=new Padding(4,15,4,0);
    if(b!=pickStages){
     b.ForeColor=Color.White;b.BackColor=Ink;b.FlatAppearance.BorderColor=Color.FromArgb(78,105,119);
     b.FlatAppearance.MouseOverBackColor=Color.FromArgb(45,76,92);b.FlatAppearance.MouseDownBackColor=Blue;
    }
   }
   bar.Controls.AddRange(new Control[]{badge,brand,stages,pickStages,readAll,refresh,editNames,settings});
   options.Controls.AddRange(new Control[]{new Label{Text="Режим",AutoSize=true,Padding=new Padding(0,4,0,0)},mode,new Label{Text="Мин. строк",AutoSize=true,Padding=new Padding(20,4,0,0)},lines});
   EventHandler openDocs=(s,e)=>{ if(!validLines())return;
    try{
     CheckHost();if(model.GetInfo().ModelPath!=modelPath)throw new Exception("Сменилась модель. Перезапустите FastSM.");
     var list=SelectedDrawings(dh);
     if(!ConfirmDocuments(f,list,mode.SelectedIndex==1,dh))return;
     selectedDocs=list;f.DialogResult=DialogResult.OK;
    }catch(Exception ex){MessageBox.Show(f,ex.GetBaseException().Message,"FastSM");}
   };

   var summary=new Label{Dock=DockStyle.Fill,ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(f.Font,FontStyle.Bold)};
   var tabs=StudioTabs();
   var totals=Grid();var details=Grid();var issues=Grid();var profilesGrid=Grid();var steelGrid=Grid();var steelParts=Grid();
   foreach(var g in new[]{totals,details,profilesGrid,steelGrid,issues}){
    var tab=new TabPage(g==totals?"Категории":g==details?"Сборки":g==profilesGrid?"Профили":g==steelGrid?"Сталь":"Проверить");tab.Controls.Add(g);tabs.TabPages.Add(tab);
   }
   var editor=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,5,0,0)};
   var category=new ComboBox{Width=280,DropDownStyle=ComboBoxStyle.DropDownList};
   var apply=new Button{Text="Применить",Width=110,Height=31};
   var revert=new Button{Text="Сбросить",Width=105,Height=31};
   var delta=new Label{AutoSize=true,Padding=new Padding(4,6,0,0)};
   editor.Controls.AddRange(new Control[]{new Label{Text="Категория",AutoSize=true,Padding=new Padding(0,6,0,0)},category,apply,revert,delta});
   var filters=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
   var fields=new[]{"Марка","Сборка","Профили"};
   var boxes=new[]{new TextBox{Width=115},new TextBox{Width=145},new TextBox{Width=155}};
   for(int i=0;i<3;i++){
    filters.Controls.Add(new Label{Text=new[]{"Марка","Имя","Профиль"}[i],AutoSize=true,Padding=new Padding(0,6,0,0)});
    filters.Controls.Add(boxes[i]);
   }
   var wipe=new Button{Text="Очистить",Width=96,Height=30};
   var all=new Button{Text="Выбрать все",Width=175,Height=30};
   filters.Controls.Add(wipe);
   editor.Controls.Add(all);
   steelGrid.MultiSelect=profilesGrid.MultiSelect=totals.MultiSelect=details.MultiSelect=issues.MultiSelect=true;
   issues.CellFormatting+=(s,e)=>{
    if(e.ColumnIndex<0||issues.Columns[e.ColumnIndex].Name!="Δ, %"||!(e.Value is decimal))return;
    decimal pct=(decimal)e.Value;
    if(pct!=0&&Math.Abs(pct)<0.001m){e.Value=pct.ToString("+0.00E+0;-0.00E+0");e.FormattingApplied=true;}
   };
   var note=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
   var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
   var cancel=new Button{Text="Закрыть",DialogResult=DialogResult.Cancel,Width=110,Height=36};
   var create=new Button{Text="Указать точку",Width=140,Height=36,BackColor=Color.FromArgb(12,89,145),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
   var update=new Button{Text="Обновить СМ",Width=178,Height=36,Enabled=false};
   tip.SetToolTip(create,"Укажите левый верхний угол спецификации на чертеже. Esc — отмена.");
   tip.SetToolTip(firstUpdate,"Выберите таблицу FastSM на чертеже. Стадии определятся автоматически.");
   EventHandler openBatch=(s,e)=>{ if(!validLines())return;
    if(model.GetInfo().ModelPath!=modelPath||dh.GetActiveDrawing()==null){MessageBox.Show(f,"Откройте чертёж в исходной модели.");return;}
    batchUpdate=true;f.DialogResult=DialogResult.OK;
   };
   var more=new Button{Text="Ещё  ▾",Width=105,Height=36};
   var menu=new ContextMenuStrip{Font=f.Font,ShowImageMargin=false};
   menu.Items.Add("Обновить все на листе",null,openBatch);
   menu.Items.Add("Выбранные чертежи…",null,openDocs);
   more.Click+=(s,e)=>menu.Show(more,new Point(0,0),ToolStripDropDownDirection.AboveRight);
   f.FormClosed+=(s,e)=>menu.Dispose();
   foreach(var b in new[]{update,more,wipe,all,revert,cancel})Style(b);
   Style(apply,true);Style(create,true);
   var view=new Button{Text="Предпросмотр",Width=175,Height=36,Enabled=false};Style(view,true);
   Action drawingActions=()=>{
    if(review!=null){create.Visible=update.Visible=false;return;}
    create.Visible=create.Enabled;update.Enabled=update.Visible=dh!=null&&dh.GetActiveDrawing()!=null;
   };
   create.EnabledChanged+=(s,e)=>drawingActions();drawingActions();
   var locate=new Button{Text="Выбрать в модели",Width=175,Height=36,Visible=false,Enabled=false};
   Style(locate);tip.SetToolTip(locate,"Выделить все сборки выбранных категорий на этой стадии. Для нескольких категорий используйте Ctrl или Shift.");
   buttons.Controls.AddRange(new Control[]{create,update,view,more,cancel,locate});f.CancelButton=cancel;
   var rounds=new CheckBox{Text="Учесть круглые профили",TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Right,Width=220,FlatStyle=FlatStyle.Flat,ForeColor=Blue,Checked=includeRounds};
   rounds.FlatAppearance.BorderColor=Edge;rounds.FlatAppearance.CheckedBackColor=Blue;
   tip.SetToolTip(rounds,"Включить детали с профилями D* и PD* (анкеры и шайбы).");
   var info=new Panel{Dock=DockStyle.Fill,Padding=new Padding(0,0,0,5)};
   var toggle=new Button{Text="Фильтры  ▾",Dock=DockStyle.Right,Width=124,Visible=false};Style(toggle);
   info.Padding=new Padding(0,6,0,4);
   var checkMass=new Label{Dock=DockStyle.Bottom,Visible=false,Height=24,TextAlign=ContentAlignment.MiddleLeft};
   tip.SetToolTip(checkMass,"Масса спецификации минус сумма WEIGHT уникальных сборок Tekla. Процент от массы Tekla. Сборки учитываются целиком.");
   Action sizeInfo=()=>layout.RowStyles[1].Height=pickStages.Height+16+(options.Visible?options.Height:0)+(checkMass.Visible?checkMass.Height:0);
   info.Controls.Add(checkMass);
   info.Controls.Add(summary);summary.BringToFront();info.Controls.Add(toggle);
   rounds.Dock=DockStyle.None;rounds.Margin=new Padding(28,2,0,0);rounds.Height=26;options.Controls.Add(rounds);
   var native=TextModeSwitch();native.Margin=new Padding(8,5,0,0);
   tip.SetToolTip(native,"Записывать надписи как TEXT в DXF. Снимите флажок для вывода штрихами.");
   options.Controls.Add(native);
   info.Controls.Add(options);
   settings.Click+=(s,e)=>{
    bool open=!options.Visible;

    options.Visible=open;sizeInfo();settings.Text=open?"Параметры  ▴":"Параметры  ▾";
   };
   note.TextChanged+=(s,e)=>layout.RowStyles[5].Height=note.Text.Length==0?0:note.Font.Height*2+6;
   var clean=new Label{Text=review==null?"Расхождений и сборок без категории нет":"Все категории назначены",ForeColor=Blue,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Visible=false,BackColor=Pale};
   tabs.TabPages[4].Controls.Add(clean);clean.BringToFront();
   Action checkEmpty=()=>{
    var table=issues.DataSource as DataTable;
    bool empty=table!=null&&table.Rows.Count==0;issues.Visible=!empty;clean.Visible=empty;
   };
   int index=0;foreach(Control c in new Control[]{bar,info,filters,tabs,editor,note,buttons})layout.Controls.Add(c,0,index++);
   Result result=null;
   LocalEdits store=null;
   var edits=new Dictionary<string,string>();
   List<string[]> data=null;Dictionary<int,int> slots=null;Dictionary<int,string> labels=null;
   var breakdown=AttachParts(issues,tabs,()=>model,()=>data,()=>result);
   var categoryMarks=Grid();var categoryAssemblies=Grid();
   var partList=Grid();var assemblyList=Grid();

   Func<bool> steelTab=()=>tabs.SelectedIndex==3;
   Func<DataGridView> materialGrid=()=>steelTab()?steelGrid:profilesGrid;
   Func<DataGridView> materialParts=()=>steelTab()?steelParts:partList;
   Action showProfiles=()=>{if(steelTab()&&result!=null&&data!=null&&steelGrid.DataSource==null)Bind(steelGrid,ProfileSummary(data,true));if(tabs.SelectedIndex==2&&result!=null&&data!=null&&profilesGrid.DataSource==null)Bind(profilesGrid,ProfileSummary(data));};
   var ids=new List<int>();
   Func<DataGridView> active=()=>tabs.SelectedIndex==1?details:tabs.SelectedIndex==4?issues:null;
   var reader=new StageReader();
   bool useSnapshot=false;
   Action loadSelection=()=>{useSnapshot=true;try{refresh.PerformClick();}finally{useSnapshot=false;}};
   string readTime="";
   var prefixes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   bool busy=false;
   Func<DataRow[]> selected=()=>{
    var grid=active();if(grid==null)return new DataRow[0];
    if(grid==details&&assemblyList.Visible)grid=assemblyList;
    return grid.SelectedRows.Cast<DataGridViewRow>().Where(l=>l.Visible&&l.DataBoundItem is DataRowView).SelectMany(l=>Members(((DataRowView)l.DataBoundItem).Row)).ToArray();
   };
   Func<DataGridView> categoryScope=()=>categoryAssemblies.Visible?categoryAssemblies:categoryMarks.Visible?categoryMarks:totals;

   locate.Click+=(s,e)=>{
    if(result==null)return;
    try{
     IEnumerable<DataRow> targets=selected();
     if(tabs.SelectedIndex==0&&categoryScope()!=totals){
      targets=categoryScope().SelectedRows.Cast<DataGridViewRow>().Where(l=>l.Visible&&l.DataBoundItem is DataRowView).SelectMany(l=>Members(((DataRowView)l.DataBoundItem).Row));
     }else if(tabs.SelectedIndex==0){
      var numbers=new HashSet<string>(totals.SelectedRows.Cast<DataGridViewRow>()
       .Where(row=>row.Visible&&row.DataBoundItem is DataRowView)
       .Select(row=>Convert.ToString(row.Cells["№"].Value)));
      targets=result.details.Rows.Cast<DataRow>().Where(row=>{
       string id=Convert.ToString(row["Итог"]);
       return numbers.Contains(string.IsNullOrEmpty(id)?"—":id);
      });
     }else if(active()==details&&!assemblyList.Visible){
      var marks=new HashSet<string>(targets.Select(r=>prefixes[(string)r["GUID"]]),StringComparer.OrdinalIgnoreCase);
      targets=result.details.Rows.Cast<DataRow>().Where(r=>marks.Contains(prefixes[(string)r["GUID"]]));
     }
     var guids=targets.Select(r=>Guid.Parse((string)r["GUID"])).Distinct().ToArray();
     bool byProfile=tabs.SelectedIndex==2||steelTab();
     if(!byProfile&&guids.Length==0)return;
     f.UseWaitCursor=true;
     CheckHost();Func<bool> currentModel=()=>model!=null&&model.GetConnectionStatus()&&model.GetInfo().ModelPath==modelPath;
     if(!currentModel())throw new Exception("Откройте исходную модель и перечитайте стадию.");
     if(dh!=null&&dh.GetActiveDrawing()!=null)throw new Exception("Для выделения вернитесь в режим модели.");
     var objects=new System.Collections.ArrayList();
     if(byProfile){
      var chosen=materialGrid().SelectedRows.Cast<DataGridViewRow>().Where(line=>line.Visible&&line.DataBoundItem is DataRowView).ToArray();
      var individual=materialParts().Visible?new HashSet<int>(materialParts().SelectedRows.Cast<DataGridViewRow>().Where(l=>l.Visible&&l.DataBoundItem is DataRowView).Select(l=>(int)l.Cells["ID"].Value)):null;
      if(individual==null?chosen.Length==0:individual.Count==0)return;
      var profiles=new HashSet<string>(chosen.Select(line=>(string)line.Cells[steelTab()?"Сталь":"Профиль"].Value),StringComparer.OrdinalIgnoreCase);
      int expected=individual!=null?individual.Count:chosen.Sum(line=>(int)line.Cells["Детали"].Value);
      var seen=new HashSet<int>();
      foreach(var raw in data.Where(v=>IncludedPart(v)&&(individual!=null?individual.Contains(int.Parse(v[PartIdField],inv)):profiles.Contains(steelTab()?Clean(v[4]):v[ProfileLabelField])))){
       int partId=int.Parse(raw[PartIdField],inv);
       if(partId<=0||!seen.Add(partId))continue;
       var part=model.SelectModelObject(new Tekla.Structures.Identifier(partId)) as Part;
       if(part==null)continue;
       int phaseId=0;string profile="";
       if(!part.GetReportProperty("PHASE",ref phaseId)||phaseId!=int.Parse(raw[0],inv)||
          !part.GetReportProperty("PROFILE",ref profile)||!string.Equals(profile.Trim(),raw[1].Trim(),StringComparison.OrdinalIgnoreCase))continue;
       if(steelTab()){string grade="";if(!part.GetReportProperty("MATERIAL",ref grade)||!string.Equals(Clean(grade),Clean(raw[4]),StringComparison.OrdinalIgnoreCase))continue;}
       objects.Add(part);
      }
      if(expected==0||objects.Count!=expected)throw new Exception("Состав деталей изменился. Перечитайте стадию. Выделение не изменено.");
     }else{
     foreach(var guid in guids){
      var identifier=model.GetIdentifierByGUID(guid.ToString());
      if(identifier==null)continue;
      var assembly=model.SelectModelObject(identifier) as Assembly;
      if(assembly!=null)objects.Add(assembly);
     }
     if(objects.Count!=guids.Length)throw new Exception("Не найдено сборок: "+(guids.Length-objects.Count)+". Перечитайте стадию. Выделение не изменено.");
     }
     if(!currentModel()||!new Tekla.Structures.Model.UI.ModelObjectSelector().Select(objects,false))
      throw new Exception("Tekla не подтвердила выделение. Проверьте открытую модель.");
    }catch(Exception ex){MessageBox.Show(f,ex.GetBaseException().Message,"FastSM");}
    finally{f.UseWaitCursor=false;}
   };
   Action sync=()=>{
    if(busy)return;
    var grid=active();var pick=selected();filters.Enabled=grid!=null&&result!=null;
    editor.Enabled=result!=null;
    category.Enabled=pick.Length>0;
    locate.Visible=review==null;
    bool singleScope=(tabs.SelectedIndex==2||steelTab())&&materialParts().Visible;
    bool individualAssembly=grid==details&&assemblyList.Visible;
    if(grid==details)tip.SetToolTip(locate,individualAssembly?"Выделить отмеченные сборки в Tekla. Для нескольких строк используйте Ctrl или Shift.":"Выделить все сборки выбранных марок, включая скрытые фильтром.");
    locate.Text=individualAssembly?"Выбрать сборки ("+pick.Length+")":singleScope?"Выбрать детали ("+materialParts().SelectedRows.Count+")":"Выбрать в модели";
    if(steelTab())tip.SetToolTip(locate,singleScope?"Выделить отмеченные детали":"Выделить детали выбранных марок стали");
    if(tabs.SelectedIndex==2)tip.SetToolTip(locate,singleScope?"Выделить только отмеченные детали в Tekla. Для нескольких строк используйте Ctrl или Shift.":"Выделить все детали выбранных профилей в Tekla.");
    if(tabs.SelectedIndex==0&&categoryScope()!=totals){
     locate.Text=categoryAssemblies.Visible?"Выбрать сборки ("+categoryAssemblies.SelectedRows.Count+")":"Выбрать в модели";
     tip.SetToolTip(locate,categoryAssemblies.Visible?"Выделить только отмеченные сборки":"Выделить сборки выбранных марок только в этой категории");
    }
    locate.Enabled=result!=null&&((tabs.SelectedIndex==2||steelTab())?(singleScope?materialParts():materialGrid()).SelectedRows.Count>0:tabs.SelectedIndex==0
     ?(categoryScope()!=totals?categoryScope().SelectedRows.Count>0:totals.SelectedRows.Cast<DataGridViewRow>().Any(row=>row.Visible&&row.DataBoundItem is DataRowView&&Convert.ToInt32(row.Cells["Сборки"].Value)>0))
     :pick.Length>0);
    var keys=pick.Select(r=>r["Итог"].ToString()).Distinct().ToArray();
    int key;category.SelectedIndex=keys.Length==1&&int.TryParse(keys[0],out key)?ids.IndexOf(key):-1;
    revert.Enabled=pick.Any(r=>edits.ContainsKey(r["GUID"].ToString()));
    delta.Text="Выбрано "+pick.Length+(review==null&&edits.Count>0?"   •   Сохранено "+edits.Count:"");
    all.Text="Выбрать все ("+(individualAssembly?assemblyList.RowCount:grid==null?0:grid==details&&result!=null?result.details.DefaultView.Count:grid.Rows.Count)+")";
    all.Enabled=grid!=null&&grid.Rows.Count>0;
   };
   var expandCategory=AttachParts(totals,tabs,()=>model,()=>data,()=>result,categoryMarks,sync,false,row=>{
    var viewRows=new DataView(result.details);
    viewRows.RowFilter="[Итог] = '"+((string)row["№"]=="—"?"":(string)row["№"])+"'";
    using(viewRows)return GroupMarks(viewRows,prefixes);
   },categoryAssemblies);
   var expandCategoryMark=AttachParts(categoryMarks,tabs,()=>model,()=>data,()=>result,categoryAssemblies,sync,true);
   foreach(var child in new[]{categoryMarks,categoryAssemblies}){
    child.SelectionChanged+=(s,e)=>sync();child.VisibleChanged+=(s,e)=>sync();
   }
   var expandMark=AttachParts(details,tabs,()=>model,()=>data,()=>result,assemblyList,sync,true);
   assemblyList.SelectionChanged+=(s,e)=>sync();assemblyList.VisibleChanged+=(s,e)=>sync();
   var expandSteel=AttachParts(steelGrid,tabs,()=>model,()=>data,()=>result,steelParts,sync);
   steelGrid.SelectionChanged+=(s,e)=>sync();steelParts.SelectionChanged+=(s,e)=>sync();steelParts.VisibleChanged+=(s,e)=>sync();
   var expandProfile=AttachParts(profilesGrid,tabs,()=>model,()=>data,()=>result,partList,sync);
   Action filter=()=>{
    if(busy||result==null)return;
    busy=true;
    try{
     var clauses=new List<string>();
     for(int i=0;i<3;i++){
      string text=boxes[i].Text.Trim();
      if(text.Length==0)continue;
      string escaped=string.Concat(text.Select(ch=>ch==(char)39?"''":"*%[]".Contains(ch)?"["+ch+"]":ch.ToString()));
      clauses.Add("["+fields[i]+"] LIKE "+(char)39+"%"+escaped+"%"+(char)39);
     }
     string query=string.Join(" AND ",clauses);
     result.details.DefaultView.RowFilter=query;
     Bind(details,GroupMarks(result.details.DefaultView,prefixes));
     details.ClearSelection();
     var table=issues.DataSource as DataTable;
     if(table!=null)table.DefaultView.RowFilter=query;
     issues.ClearSelection();
    }finally{busy=false;sync();}
   };
   foreach(var box in boxes)box.TextChanged+=(s,e)=>filter();
   wipe.Click+=(s,e)=>{busy=true;foreach(var box in boxes)box.Clear();busy=false;filter();};
   all.Click+=(s,e)=>{if(active()!=null){(active()==details&&assemblyList.Visible?assemblyList:active()).SelectAll();sync();}};
   bool filtersAvailable=false,searchOpen=false;
   Action adjustTools=()=>{
    bool show=(review==null&&tabs.SelectedIndex==1)||(tabs.SelectedIndex==4&&issues.DataSource!=null&&((DataTable)issues.DataSource).Rows.Count>0);
    bool searching=boxes.Any(b=>b.Text.Trim().Length>0);
    bool expanded=filtersAvailable&&show&&(searchOpen||searching);
    toggle.Visible=filtersAvailable&&show;toggle.Text=expanded?"Фильтры  ▴":"Фильтры  ▾";
    layout.SuspendLayout();
    filters.Visible=expanded;editor.Visible=show;
    layout.RowStyles[2].Height=expanded?wipe.Height+12:0;
    layout.RowStyles[4].Height=show?apply.Height+17:0;
    layout.ResumeLayout();sync();
   };
   tabs.SelectedIndexChanged+=(s,e)=>{
    showProfiles();
    tip.SetToolTip(locate,tabs.SelectedIndex==2?"Выделить детали выбранных профилей на этой стадии. Листы объединены по толщине. Для нескольких строк используйте Ctrl или Shift.":tabs.SelectedIndex==0?"Выделить все сборки выбранных категорий на этой стадии. Для нескольких категорий используйте Ctrl или Shift.":active()==details?"Выделить все сборки выбранных марок на этой стадии, включая скрытые фильтром. Для нескольких марок используйте Ctrl или Shift.":"Выделить отмеченные сборки в Tekla.");
    adjustTools();
   };
   toggle.Click+=(s,e)=>{
    if(filters.Visible&&boxes.Any(b=>b.Text.Trim().Length>0))wipe.PerformClick();
    searchOpen=!filters.Visible;adjustTools();
   };
   tip.SetToolTip(toggle,"Открыть фильтры или сбросить их и свернуть");
   filters.Visible=editor.Visible=false;
   partList.SelectionChanged+=(s,e)=>sync();partList.VisibleChanged+=(s,e)=>sync();
   profilesGrid.SelectionChanged+=(s,e)=>sync();totals.SelectionChanged+=(s,e)=>sync();details.SelectionChanged+=(s,e)=>sync();issues.SelectionChanged+=(s,e)=>sync();
   category.SelectedIndexChanged+=(s,e)=>apply.Enabled=category.SelectedIndex>=0;
   apply.Enabled=false;
   Func<bool> drawing=()=>dh!=null&&dh.GetActiveDrawing()!=null;
   int preferredPhase=205;
   bool syncingPhases=false,reuseIndex=false;
   var failures=new Dictionary<int,string>();
   Func<int,string> warningSuffix=id=>{
    if(failures.ContainsKey(id))return "   •   Ошибка";
    Result check;
    int count=checkedStages.TryGetValue(id,out check)?check.review.Rows.Count+check.zeroRounds:0;
    return count>0?"   •   Проверить "+count:"";
   };
   Action<string,int,int> report=(caption,done,total)=>{
    summary.Text=caption+"   "+(100L*done/Math.Max(total,1))+" %";
    Application.DoEvents();
    if(f.IsDisposed)throw new OperationCanceledException();
   };
   Action reloadStage=()=>{reuseIndex=true;try{refresh.PerformClick();}finally{reuseIndex=false;}};
   Func<bool> syncPhases=()=>{
    if(model.GetInfo().ModelPath!=modelPath)throw new Exception("Модель изменилась. Перезапустите FastSM.");
    var fresh=model.GetPhases().Cast<Phase>().OrderBy(x=>x.PhaseNumber).ToList();
    if(fresh.Count==0)throw new Exception("Нет стадий");
    int number=stages.SelectedIndex<0?(loaded.ContainsKey(preferredPhase)?preferredPhase:loaded.Keys.OrderBy(id=>id).FirstOrDefault()):phases[stages.SelectedIndex].PhaseNumber;
    elementPhases.Clear();
    elementPhases.UnionWith(loaded.Keys);
    fresh.RemoveAll(p=>!loaded.ContainsKey(p.PhaseNumber));
    bool changed=!phases.Select(p=>p.PhaseNumber).SequenceEqual(fresh.Select(p=>p.PhaseNumber));
    var captions=fresh.Select(p=>p.PhaseNumber+"  "+p.PhaseName+warningSuffix(p.PhaseNumber)).ToArray();
    phases=fresh;
    if(!changed&&stages.Items.Cast<string>().SequenceEqual(captions))return false;
    syncingPhases=true;stages.BeginUpdate();
    try{
     stages.Items.Clear();stages.Items.AddRange(captions);
     stages.SelectedIndex=phases.Count==0?-1:Math.Max(0,phases.FindIndex(p=>p.PhaseNumber==number));
    }finally{stages.EndUpdate();syncingPhases=false;}
    if(selectedTree!=null&&selectedTree.Keys.Any(id=>!phases.Any(p=>p.PhaseNumber==id))){
     selectedTree=null;view.Text="Предпросмотр";
     MessageBox.Show(f,"Выбранная стадия удалена. Проверьте выбор групп.","FastSM");
    }
    return changed;
   };
   Action checkPhases=()=>{
    try{if(syncPhases())reloadStage();}
    catch(Exception ex){result=null;checkMass.Visible=false;sizeInfo();create.Enabled=view.Enabled=false;note.Text=ex.GetBaseException().Message;note.ForeColor=Color.DarkRed;}
   };
   stages.DropDown+=(s,e)=>{if(model!=null)checkPhases();};
   view.Click+=(s,e)=>{
    if(review!=null){
     if(result!=null&&result.blank==0&&result.blocked==0){
      review.result=result;f.DialogResult=DialogResult.OK;
     }
     return;
    }
    checkPhases();
    if(result==null||!validLines())return;
    var names=phases.Where(p=>checkedStages.ContainsKey(p.PhaseNumber)).ToDictionary(p=>p.PhaseNumber,p=>p.PhaseName);
    int number=phases[stages.SelectedIndex].PhaseNumber;
    names[number]=phases[stages.SelectedIndex].PhaseName;
    if(SheetPreview(f,result,labels,number,names,mode.SelectedIndex==1))
     view.Text=selectedTree.Count==1&&selectedTree.ContainsKey(number)&&selectedTree[number]==0?"Предпросмотр":"Предпросмотр • выбор";
   };
   stages.SelectedIndexChanged+=(s,e)=>{if(syncingPhases)return;selectedTree=null;view.Text="Предпросмотр";};
   f.Activated+=(s,e)=>{if(review==null&&result!=null)create.Enabled=result.blocked==0&&drawing();drawingActions();};
   Action clear=()=>{
    view.Enabled=false;checkMass.Visible=false;sizeInfo();
    edits.Clear();result=null;filters.Enabled=false;foreach(var box in boxes)box.Clear();editor.Enabled=false;delta.Text="";create.Enabled=false;summary.Text="Загрузка…";

    note.Text="";steelGrid.DataSource=profilesGrid.DataSource=totals.DataSource=details.DataSource=issues.DataSource=null;issues.Visible=true;clean.Visible=false;tabs.SelectedIndex=0;tabs.TabPages[4].Text="Проверить";
   };
   EventHandler switched=(s,e)=>{if(!syncingPhases)reloadStage();};
   stages.SelectedIndexChanged+=switched;clear();
   var loadedInputs=new Dictionary<bool,List<AssemblyInput>>();
   bool usePrepared=false;
   Action render=()=>{
    create.Enabled=false;
    int activeId=phases[stages.SelectedIndex].PhaseNumber;
    if(review!=null&&usePrepared)result=review.result;
    else if(usePrepared&&checkedStages.ContainsKey(activeId))result=checkedStages[activeId];
    else{
    List<AssemblyInput> prepared;
    if(!loadedInputs.TryGetValue(includeRounds,out prepared))loadedInputs[includeRounds]=prepared=PrepareInputs(slots,data);
    result=Calculate(slots,labels,data,mode.SelectedIndex==1,edits,prepared);
    }
    int current=phases[stages.SelectedIndex].PhaseNumber;
    if(review==null)checkedStages[current]=result;
    syncingPhases=true;
    try{stages.Items[stages.SelectedIndex]=current+"  "+phases[stages.SelectedIndex].PhaseName+(review==null?warningSuffix(current):"");}finally{syncingPhases=false;}
     Bind(totals,result.totals);steelGrid.DataSource=profilesGrid.DataSource=null;showProfiles();
     prefixes.Clear();
     foreach(var row in data)if(!prefixes.ContainsKey(row[18]))prefixes[row[18]]=row[PrefixField]??"";
     var problems=review==null?result.review.Copy():review.Problems(result);
     Bind(issues,problems);checkEmpty();tabs.TabPages[4].Text="Проверить ("+problems.Rows.Count+")";
     if(review!=null){
      issues.Columns["ID"].HeaderText="GUID";
      issues.Columns["ID"].HeaderCell.ToolTipText="Первые 8 знаков GUID сборки";
      issues.Columns["ID"].FillWeight=108;
      issues.Columns["Статус"].FillWeight=160;
      foreach(string name in new[]{"В модели","Предложение"})
       issues.Columns[name].Visible=problems.AsEnumerable().Any(row=>!string.IsNullOrWhiteSpace(row[name].ToString()));
      issues.Columns["Профили"].Visible=true;issues.Columns["Профили"].FillWeight=115;
     }
     summary.Text=result.headline+readTime;
     checkMass.Text=MassCheck(result.totalMass,result.reference);
     if(result.massIssues>0){
      checkMass.Text=checkMass.Text.Replace("✓ Совпадает","Итог совпадает")+"   •   Проверить массу сборок: "+result.massIssues;
     }
     checkMass.ForeColor=MassOK(result.totalMass,result.reference)&&result.massIssues==0?Blue:Color.DarkRed;
     checkMass.Visible=true;sizeInfo();
     note.ForeColor=problems.Rows.Count>0?Color.FromArgb(142,78,6):Color.DarkGreen;
     note.Text=result.blocked>0?"Не распределено сборок: "+result.blocked+". Назначьте категорию на вкладке «Проверить».":result.blank>0?"Сборки без категории входят только в общую массу.":result.conflicts>0?"При расхождениях используются ручные категории.":"";
     if(result.zeroRounds>0){note.Text="D/PD с нулевой массой: "+result.zeroRounds+". "+note.Text;note.ForeColor=Color.DarkRed;}
     view.Enabled=review==null||result.blank==0;create.Enabled=review==null&&result.blocked==0&&drawing();drawingActions();
     if(review!=null){
      note.Text=result.blank>0?"Назначьте категории. Осталось сборок без категории "+result.blank+".":"Правки сохранятся на этом ПК после подтверждения обновления.";
      note.ForeColor=result.blank>0?Color.FromArgb(142,78,6):Blue;
     }

    filter();adjustTools();
   };

   Action validateStages=()=>{
    checkedStages.Clear();failures.Clear();
    foreach(var pair in loaded){
     report("Проверка стадии "+pair.Key,checkedStages.Count,loaded.Count);
     weldProgress=(done,total)=>report("Сварные связи • стадия "+pair.Key,done,total);
     try{checkedStages[pair.Key]=PhaseResult(model,pair.Key,mode.SelectedIndex==1,slots,labels,pair.Value);}
     catch(Exception error){failures[pair.Key]=error.GetBaseException().Message;}
     finally{weldProgress=null;}
    }
   };
   mode.SelectedIndexChanged+=(s,e)=>{if(modelPath!=null){failures.Clear();checkedStages.Clear();reloadStage();}};
   rounds.CheckedChanged+=(s,e)=>{
    includeRounds=rounds.Checked;
    rounds.ForeColor=includeRounds?Blue:Ink;
    if(model!=null)loadSelection();
   };
   refresh.Click+=(s,e)=>{
    loadedInputs.Clear();data=null;store=null;
    clear();f.UseWaitCursor=true;layout.Enabled=false;
    try{
     CheckHost();if(model.GetInfo().ModelPath!=modelPath)throw new Exception("Сменилась модель. Перезапустите FastSM.");

     if(!reuseIndex){
      if(stages.SelectedIndex>=0)preferredPhase=phases[stages.SelectedIndex].PhaseNumber;
      syncingPhases=true;
      try{stages.Items.Clear();phases.Clear();}finally{syncingPhases=false;}
      loaded.Clear();checkedStages.Clear();failures.Clear();selectedTree=null;view.Text="Предпросмотр";
      slots=Slots(model);labels=DisplayNames(slots);
      extended=true;
      summary.Text="Загрузка выбранных стадий…";summary.Refresh();
      var timer=System.Diagnostics.Stopwatch.StartNew();
      loaded=reader.Read(requested,includeRounds,!useSnapshot,()=>StageReader.Version(model,labels),
       ()=>BeginWeldRead(model),(missing,skip)=>Dump(0,missing,skip,(done,total)=>report("Чтение деталей",done,total),true,mode.SelectedIndex==1?labels:null));
      CheckHost();if(model.GetInfo().ModelPath!=modelPath)throw new Exception("Сменилась модель. Перезапустите FastSM.");
      timer.Stop();
      readTime="     •     Считывание  "+timer.Elapsed.TotalSeconds.ToString("N1")+" с";
      if(reader.fullHit)readTime="     •     Из памяти";
      else if(reader.reused>0)readTime+="  (частично из памяти)";
     }
     if(checkedStages.Count+failures.Count!=loaded.Count)validateStages();
     syncPhases();
     if(phases.Count==0)throw new Exception("В выбранных стадиях нет подходящих металлических деталей.");
     ids=slots.Keys.OrderBy(x=>x).ToList();category.Items.Clear();
     foreach(int key in ids)category.Items.Add(key+"  "+labels[key]);
     int number=phases[stages.SelectedIndex].PhaseNumber;
     if(failures.ContainsKey(number))throw new Exception("Стадия "+number+" — "+failures[number]);
     data=loaded[number];
     store=new LocalEdits(model,number);
     edits=store.Load(data);
     usePrepared=true;
     try{render();}finally{usePrepared=false;}
     if(phases.Count>1){
      var warnings=phases.Where(p=>warningSuffix(p.PhaseNumber).Length>0).Select(p=>p.PhaseNumber.ToString()).ToArray();
      note.Text=(warnings.Length==0?"Проверено стадий "+phases.Count:"Проверить стадии "+string.Join(", ",warnings))+"    "+note.Text;
      if(warnings.Length>0)note.ForeColor=Color.DarkRed;
     }
    }catch(Exception ex){summary.Text="Предпросмотр недоступен";note.ForeColor=Color.DarkRed;note.Text=ex.GetBaseException().Message;}
    finally{if(!f.IsDisposed){layout.Enabled=true;f.UseWaitCursor=false;}}
   };

   refresh.Enabled=more.Enabled=stages.Enabled=false;
   summary.Text="Выберите стадии для загрузки";
   EventHandler loadStages=(sender,e)=>{
    try{
     Session();if(model==null)model=new Model();
     if(!model.GetConnectionStatus()){model=null;throw new Exception("Нет подключения к Tekla.");}
     string path=model.GetInfo().ModelPath;
     if(modelPath!=null&&modelPath!=path)throw new Exception("Сменилась модель. Перезапустите FastSM.");
     var available=model.GetPhases().Cast<Phase>().OrderBy(p=>p.PhaseNumber).ToList();
     bool previousMode=byMembership;
     var choice=sender==readAll?new HashSet<int>(available.Select(p=>p.PhaseNumber).Intersect(defaultStages)):PickStages(f,available,requested);
     if(choice==null)return;
     if(model.GetInfo().ModelPath!=path)throw new Exception("Сменилась модель. Повторите выбор.");
     if(choice.Count==0)throw new Exception("В модели нет стадий 1, 205, 207, 208, 808 или 809. Нажмите «Выбор стадии».");
     if(sender==readAll)byMembership=true;
     if(previousMode!=byMembership){reader=new StageReader();checkedStages.Clear();}
     modelPath=path;dh=new D.DrawingHandler();requested=choice;
     f.Text="FastSM   •   "+Path.GetFileName(path)+(byMembership?"   •   По составу сборок":"");
     enterWorkspace();refresh.Enabled=more.Enabled=stages.Enabled=true;
     loadSelection();
    }catch(Exception ex){MessageBox.Show(f,ex.GetBaseException().Message,"FastSM");}
   };
   editNames.Click+=(s,e)=>{
    try{
     Func<bool> same=()=>model!=null&&model.GetInfo().ModelPath==modelPath;
     if(!same())throw new Exception("Сменилась модель. Перезапустите FastSM.");
     if(EditNames(f,NameBook.ForModel(model),same)){
      reader=new StageReader();loadSelection();
     }
    }catch(Exception ex){MessageBox.Show(f,ex.GetBaseException().Message,"FastSM");}
   };
   firstPick.Click+=(s,e)=>loadStages(pickStages,e);
   firstAll.Click+=(s,e)=>loadStages(readAll,e);
   readAll.Click+=loadStages;pickStages.Click+=loadStages;
   Action<bool> change=reset=>{
    var pick=selected();if(pick.Length==0||(!reset&&category.SelectedIndex<0))return;
    if(reset)pick=pick.Where(r=>edits.ContainsKey(r["GUID"].ToString())).ToArray();
    var keys=new HashSet<string>(pick.Select(r=>r["GUID"].ToString()));
    var prev=new Dictionary<string,string>(edits,StringComparer.OrdinalIgnoreCase);
    string id=reset?"":ids[category.SelectedIndex].ToString();
    foreach(var key in keys){if(reset)edits.Remove(key);else edits[key]=id;}
    var grid=active();var sort=grid.SortedColumn==null?null:grid.SortedColumn.Name;var direction=grid.SortOrder;
    try{
     render();busy=true;
     if(sort!=null&&grid.Columns.Contains(sort))grid.Sort(grid.Columns[sort],direction==SortOrder.Descending?System.ComponentModel.ListSortDirection.Descending:System.ComponentModel.ListSortDirection.Ascending);
     grid.ClearSelection();
     bool first=true;
     foreach(DataGridViewRow line in grid.Rows)if(line.DataBoundItem is DataRowView&&Members(((DataRowView)line.DataBoundItem).Row).Any(r=>keys.Contains((string)r["GUID"]))){
      if(first){grid.CurrentCell=line.Cells[0];grid.ClearSelection();first=false;}
      line.Selected=true;
     }
     if(review!=null){review.changed.UnionWith(keys);return;}
     store.Save(keys,edits);
     note.Text=string.Format("Сборок {0}   •   {1:N2} кг   •   {2}",pick.Length,pick.Sum(r=>(decimal)r["Масса, кг"]),reset?"Исходные назначения восстановлены":"Категория "+id+" сохранена на этом ПК");
     if(result.blocked>0)note.Text+="   •   Осталось распределить "+result.blocked;
     note.ForeColor=result.blocked>0?Color.FromArgb(142,78,6):Color.DarkGreen;
    }catch(Exception ex){
     checkedStages.Clear();failures.Clear();view.Enabled=false;
     edits=prev;result=null;checkMass.Visible=false;sizeInfo();create.Enabled=false;editor.Enabled=false;steelGrid.DataSource=profilesGrid.DataSource=totals.DataSource=details.DataSource=issues.DataSource=null;
     summary.Text="Изменение не сохранено. Обновите предпросмотр.";note.Text=ex.GetBaseException().Message;note.ForeColor=Color.DarkRed;
    }finally{busy=false;sync();}
   };
   apply.Click+=(s,e)=>change(false);revert.Click+=(s,e)=>change(true);
   EventHandler finish=(s,e)=>{ if(!validLines())return;
    if(result==null||result.blocked!=0)return;
    if(model.GetInfo().ModelPath!=modelPath||dh.GetActiveDrawing()==null){MessageBox.Show(f,"Откройте чертёж в исходной модели и повторите попытку.");return;}
    if((result.blank+result.conflicts+result.zeroRounds)>0&&MessageBox.Show(f,result.summary+"\nПроверьте сборки без категории и расхождения. Продолжить создание?","FastSM",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    readyResult=result;updateExisting=false;
    f.DialogResult=DialogResult.OK;
   };
   create.Click+=finish;
   EventHandler pickUpdate=(sender,e)=>{
    try{
     Session();if(model==null)model=new Model();
     if(!model.GetConnectionStatus())throw new Exception("Нет подключения к Tekla.");
     var path=model.GetInfo().ModelPath;
     if(modelPath!=null&&modelPath!=path)throw new Exception("Сменилась модель. Перезапустите FastSM.");
     dh=new D.DrawingHandler();
     if(dh.GetActiveDrawing()==null)throw new Exception("Откройте чертёж с таблицей FastSM.");
     modelPath=path;updateExisting=true;f.DialogResult=DialogResult.OK;
    }catch(Exception ex){MessageBox.Show(f,ex.GetBaseException().Message,"FastSM");}
   };
   firstUpdate.Click+=pickUpdate;update.Click+=pickUpdate;
   if(review!=null){
    f.Text="FastSM   •   Обновить СМ   •   "+Path.GetFileName(modelPath);
    data=review.parts;slots=review.result.slots;labels=DisplayNames(slots);edits=review.edits;
    phases.Add(model.GetPhases().Cast<Phase>().Single(p=>p.PhaseNumber==review.number));
    syncingPhases=true;stages.Items.Add(review.number.ToString());stages.SelectedIndex=0;syncingPhases=false;
    ids=slots.Keys.OrderBy(x=>x).ToList();
    foreach(int key in ids)category.Items.Add(key+"  "+labels[key]);
    foreach(Control c in new Control[]{pickStages,readAll,refresh,editNames,settings,more})c.Visible=false;
    bar.Controls.Add(new Label{Text="Обновить СМ    /    Назначение категорий",AutoSize=true,ForeColor=Color.White,Margin=new Padding(8,21,0,0)});
    cancel.Text="Отмена";view.Text="К сравнению";view.Name="ContinueUpdate";
    view.BackColor=Pale;view.EnabledChanged+=(s,e)=>view.BackColor=view.Enabled?Blue:Pale;
    issues.Name="ReviewAssemblies";apply.Name="ApplyCategory";category.Name="ReviewCategory";
    f.Shown+=(s,e)=>{
     enterWorkspace();tabs.SelectedIndex=4;usePrepared=true;
     try{render();issues.ClearSelection();sync();}finally{usePrepared=false;}
    };
   }
   if(f.ShowDialog()!=DialogResult.OK)return false;
   if(review!=null)return true;
   automaticMode=mode.SelectedIndex==1;
   phase=stages.SelectedIndex<0?0:phases[stages.SelectedIndex].PhaseNumber;return true;
  }
 }
}








































