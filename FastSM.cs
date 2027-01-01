using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using Tekla.Structures.Model;
using TF=Tekla.Structures.Filtering;
using System.Text.RegularExpressions;
using D=Tekla.Structures.Drawing;


partial class FastSM {
 const string root=@"C:\TeklaStructures\2020.0\";
 static string dir=AppDomain.CurrentDomain.BaseDirectory;
 static string[] titles=new string[0];
 static int N {get{return titles.Length;}}
 static int[] x;
 static int MassEnd {get{return 100+15*N;}}
 static int Width {get{return MassEnd+55;}}
 class Row {
  public string std="",mat="",label="",left="";
  public Item source;public List<Item> parts;public decimal[] history;
  public int h=8;
  public decimal[] v=new decimal[N+2];
  public void Add(Row r){for(int j=0;j<=N;j++)v[j]+=r.v[j];}
 }
 static List<Row> rows=new List<Row>();
 [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool FreeConsole();
 [STAThread] static void Main(string[] args){
  if(args.Length==0){Console.SetOut(TextWriter.Null);FreeConsole();}
  AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{foreach(var d in new[]{root+@"nt\bin\plugins",root+@"nt\bin",root+@"nt\bin\applications\Tekla\Model\ObjectBrowser"}){var p=Path.Combine(d,new System.Reflection.AssemblyName(e.Name).Name+".dll");if(File.Exists(p))return System.Reflection.Assembly.LoadFrom(p);}return null;};
  try{
   if(args.Length==2&&args[0]=="ready"){
    try{System.Windows.Forms.Application.EnableVisualStyles();OpenReady(args[1]);}catch(Exception ex){System.Windows.Forms.MessageBox.Show(ex.GetBaseException().Message,"FastSM");Environment.ExitCode=1;}
    return;
   }
   if(args.Length==1&&args[0]=="test"){Test();return;}
   if(args.Length==1&&args[0]=="snapshot"){Audit(205,true);Audit(206,true);return;}
   if(args.Length==0){if(Environment.GetEnvironmentVariable("FASTSM_TEKLA_PID")!=null)Session();RunSheet(args);return;}
   Session();
   if(args.Length==1&&args[0]=="selection"){
    var selection=SelectedDrawings(new D.DrawingHandler());
    Console.WriteLine("Выбрано чертежей "+selection.Count);
    foreach(var drawing in selection)Console.WriteLine(Title(drawing));
    return;
   }
   if(args.Length==3&&args[0]=="preview"){PreviewOnly(int.Parse(args[1]),args[2]);return;}
   if(args.Length==2&&args[0]=="fast")Fast(int.Parse(args[1]));
   else if(args.Length==2&&args[0]=="audit")Audit(int.Parse(args[1]));else RunSheet(args);
  }
  catch(Exception e){if(args.Length==0)System.Windows.Forms.MessageBox.Show(e.GetBaseException().Message,"FastSM");else Console.WriteLine(e.GetBaseException().Message);Environment.ExitCode=1;}

 }
 [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern Microsoft.Win32.SafeHandles.SafePipeHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
 [System.Runtime.InteropServices.DllImport("kernel32.dll")]
 static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe,out uint id);
 static bool OwnsChannel(string channel,int pid){
  using(var handle=CreateFileW(channel,0,0,IntPtr.Zero,3,0,IntPtr.Zero)){
   uint owner;
   return !handle.IsInvalid&&GetNamedPipeServerProcessId(handle,out owner)&&owner==pid;
  }
 }
 static string boundChannel;
 static int hostId;
 static long hostStart;
 static void CheckHost(){
  if(hostId==0)return;
  try{
   using(var host=Process.GetProcessById(hostId)){
    if(host.ProcessName.Equals("TeklaStructures",StringComparison.OrdinalIgnoreCase)&&
       host.StartTime.ToUniversalTime().Ticks==hostStart&&host.SessionId==Process.GetCurrentProcess().SessionId)return;
   }
  }catch(ArgumentException){}catch(InvalidOperationException){}
  throw new Exception("Исходный сеанс Tekla закрыт или недоступен. Запустите СМ из нужной модели.");
 }
 static void Session(){
  if(boundChannel!=null){CheckHost();return;}
  string pid=Environment.GetEnvironmentVariable("FASTSM_TEKLA_PID");
  string stamp=Environment.GetEnvironmentVariable("FASTSM_TEKLA_START");
  var pipes=Directory.GetFiles(@"\\.\pipe\").Where(p=>Regex.IsMatch(p,@"Tekla\.Structures\.Model-[^:]+:2020\.")).ToArray();
  if(pid==null&&stamp==null){
   if(pipes.Length!=1)throw new Exception("Запустите СМ с ленты нужной модели Tekla.");
   boundChannel=pipes[0];
  }else{
   if(!int.TryParse(pid,out hostId)||hostId<=0||!long.TryParse(stamp,out hostStart))throw new Exception("Запустите СМ из Tekla повторно.");
   CheckHost();
   var candidates=pipes.OrderByDescending(p=>p.Contains("-"+pid+":")).ToArray();
   for(int attempt=0;attempt<5&&boundChannel==null;attempt++){
    foreach(string pipe in candidates){
     if(!OwnsChannel(pipe,hostId)||!OwnsChannel(pipe.Replace("Structures.Model-","Structures.Drawing-"),hostId)||
        !OwnsChannel(pipe.Replace("Structures.Model-","Structures-"),hostId))continue;
     boundChannel=pipe;break;
    }
    if(boundChannel==null)System.Threading.Thread.Sleep(100);
   }
   if(boundChannel==null)throw new Exception("Не удалось подтвердить сеанс исходной модели Tekla. Повторите запуск СМ.");
  }
  string session=Regex.Match(boundChannel,@"Tekla\.Structures\.Model-([^:]+):2020\.").Groups[1].Value;
  Environment.SetEnvironmentVariable("SESSIONNAME",session);
 }
 static readonly string[] steelKeys={"MATERIAL_TYPE","ASSEMBLY.MAINPART.MATERIAL_TYPE","CAST_UNIT.MAINPART.MATERIAL_TYPE","ASSEMBLY.ASSEMBLY.MAINPART.MATERIAL_TYPE"};
 static bool Steel(System.Collections.Hashtable h){
  string type=Convert.ToString(h[steelKeys[0]]).Trim().ToUpperInvariant();
  if(type!="STEEL"&&type!="ALUMINIUM"&&type!="ALUMINUM"&&type!="METAL")return false;
  for(int i=1;i<steelKeys.Length;i++)if(string.Equals(Convert.ToString(h[steelKeys[i]]).Trim(),"CONCRETE",StringComparison.OrdinalIgnoreCase))return false;
  return true;
 }
 static bool ExcludeFromSteel(System.Collections.Hashtable h){
  if(!Steel(h))return true;
  string mark=Convert.ToString(h["ASSEMBLY_POS"]).Trim();
  return Regex.IsMatch(mark,@"^Здк[- ]?7(?:\(\?\)|-\d+\(\?\))?$",RegexOptions.IgnoreCase)
   &&new[]{"ASSEMBLY.NAME","ASSEMBLY.MAINPART.NAME"}.Any(k=>string.Equals(Convert.ToString(h[k]).Trim(),"Закладная деталь",StringComparison.OrdinalIgnoreCase));
 }
 static List<string[]> Dump(int phase,System.Collections.Generic.HashSet<int> wanted=null,bool skipRounds=false,Action<int,int> progress=null,bool append=false,Dictionary<int,string> overlapLabels=null){

  var m=new Model();if(!append)BeginWeldRead(m);

  var requested=wanted??new HashSet<int>{phase};
  string[] names={"PHASE","PROFILE","PROFILE.GOST_NAME","PROFILE.FULL_NAME","MATERIAL","MATERIAL.STANDARD","ASSEMBLY.MAINPART.USERDEFINED.cm_kat","USERDEFINED.ru_tip_elementa","PROFILE.TPL_NAME","WEIGHT","AREA","USERDEFINED.ru_gost_name","USERDEFINED.ru_proektnoe_imya","USERDEFINED.ru_sprav_massa","VOLUME_GROSS","WIDTH","LENGTH","VOLUME"};
  var ss=new System.Collections.ArrayList(names.Skip(1).Take(8).Concat(names.Skip(11).Take(3)).ToArray());
  if(extended){var extra=new[]{"ASSEMBLY.GUID","ASSEMBLY.NAME","ASSEMBLY_POS","ASSEMBLY.MAINPART.NAME"};ss.AddRange(extra);names=names.Concat(extra).ToArray();}
  ss.AddRange(steelKeys);
  if(extended)ss.AddRange(new[]{"ASSEMBLY.PREFIX","NAME"});
  if(!extended)ss.AddRange(new[]{"ASSEMBLY.NAME","ASSEMBLY_POS","ASSEMBLY.MAINPART.NAME"});
  var dd=new System.Collections.ArrayList(names.Skip(9).Take(2).Concat(names.Skip(14).Take(extended?0:4)).ToArray());
  if(extended)dd.Add("ASSEMBLY.WEIGHT");
  var deckFields=new System.Collections.ArrayList(new[]{"VOLUME_GROSS","WIDTH"});
  var ii=new System.Collections.ArrayList(new[]{"PHASE"});
  if(extended)ii.AddRange(new[]{"ASSEMBLY.MAINPART.ID","ASSEMBLY.ID","ASSEMBLY.ASSEMBLY.ID"});
  int n=0;var data=new List<string[]>();



  if(requested.Count==0)return data;
  // Organizer is optional. Keep the legacy property lists intact for a retry.
  if(extended&&overlapLabels!=null&&File.Exists(root+@"nt\bin\applications\Tekla\Model\ObjectBrowser\ProjectOrganizer.DataRetriever.dll")){
   try{
    return OrganizerRead(requested,skipRounds,progress,overlapLabels,names,(System.Collections.ArrayList)ss.Clone(),dd,ii);
   }catch(Exception ex){
    if(ex is OperationCanceledException||ex is OutOfMemoryException)throw;
    Console.WriteLine("Organizer fallback: "+ex.GetBaseException().Message);
   }
  }
  bool prev=ModelObjectEnumerator.AutoFetch;
  try{
   ModelObjectEnumerator.AutoFetch=false;
   var en=m.GetModelObjectSelector().GetObjectsByFilter(PhaseFilter(requested,skipRounds));
   en.SelectInstances=false;
   int size=en.GetSize();
   if(size>0)data.Capacity=size;
   // Enumerate on the calling thread. Workers only read independent part properties.
   int workers=extended&&size>=2000?Math.Min(4,Environment.ProcessorCount):1;
   if(overlapLabels!=null&&size>=4000&&workers>=2)ModelObjectEnumerator.AutoFetch=true;
   var pipeline=!byMembership&&overlapLabels!=null&&size>=4000&&workers>=2?new WeldPipeline(overlapLabels,2):null;
   if(pipeline!=null)workers=Math.Min(workers,2);
   using(pipeline){
   var batch=new List<Part>(1000);
   var props=new System.Collections.Hashtable[1000];
   var extraFields=new System.Collections.ArrayList(new[]{names[8],names[11],names[12],names[13]});
   if(extended)foreach(string field in extraFields)ss.Remove(field);
   var following=new List<Part>(1000);
   bool finished=false;
   Action<List<Part>> enumerate=target=>{
    target.Clear();
    while(!finished&&target.Count<props.Length){
     if(!en.MoveNext()){finished=true;break;}
     var part=en.Current as Part;
     if(part!=null)target.Add(part);
    }
   };
   enumerate(batch);
   while(batch.Count!=0){
    // Claim small contiguous ranges so slow API calls do not hold up the whole batch.
    int next=0;
    Action<int> read=worker=>{
     var strings=(System.Collections.ArrayList)ss.Clone();
     var doubles=(System.Collections.ArrayList)dd.Clone();
     var integers=(System.Collections.ArrayList)ii.Clone();
     while(true){
      int first=System.Threading.Interlocked.Add(ref next,16)-16;
      if(first>=batch.Count)return;
      int end=Math.Min(first+16,batch.Count);
      for(int i=first;i<end;i++){
      var values=new System.Collections.Hashtable();
      batch[i].GetAllReportProperties(strings,doubles,integers,ref values);
      if(!values.ContainsKey("PHASE")||(!values.ContainsKey("MATERIAL_TYPE")&&!RoundProfile(Convert.ToString(values["PROFILE"])))||(values.ContainsKey("MATERIAL_TYPE")&&Steel(values)&&
         extended&&string.IsNullOrEmpty(Convert.ToString(values["ASSEMBLY.GUID"]))))
       throw new Exception("Не удалось прочитать свойства детали "+batch[i].Identifier+". Перечитайте модель.");
      props[i]=values;
      }
     }
    };
    Action load=()=>{
     if(workers>1){
      try{System.Threading.Tasks.Parallel.For(0,workers,read);}
      catch(AggregateException){workers=1;next=0;read(0);}
     }else read(0);
    };
    if(workers>1&&!finished){
     var pending=System.Threading.Tasks.Task.Factory.StartNew(load,System.Threading.CancellationToken.None,System.Threading.Tasks.TaskCreationOptions.None,System.Threading.Tasks.TaskScheduler.Default);
     try{enumerate(following);}finally{pending.Wait();}
    }else{load();enumerate(following);}
    for(int i=0;i<batch.Count;i++){
     var p=batch[i];var h=props[i];props[i]=null;
     if(!requested.Contains(Convert.ToInt32(h["PHASE"]))||ExcludeFromSteel(h))continue;
     if(skipRounds&&RoundProfile(Convert.ToString(h["PROFILE"])))continue;
     if(extended){
      NoteWeldPart(p,h);
      string special=Convert.ToString(h[names[7]]).Trim();
      string full=Convert.ToString(h[names[3]]).TrimStart();
      if(special=="Настил"||special=="Профлист"||full.StartsWith("Настил",StringComparison.OrdinalIgnoreCase)||full.StartsWith("Профлист",StringComparison.OrdinalIgnoreCase)){
       var deck=new System.Collections.Hashtable();
       p.GetAllReportProperties(extraFields,deckFields,ii,ref deck);
       if(!deck.ContainsKey("PHASE"))throw new Exception("Не получены свойства настила "+p.Identifier);
       foreach(System.Collections.DictionaryEntry value in deck)h[value.Key]=value.Value;
      }
     }
     var row=new string[extended?PartNameField+1:p is ContourPlate?PlateField+1:names.Length];
     if(extended)row[PartNameField]=Convert.ToString(h["NAME"]);
     if(extended)row[PartIdField]=p.Identifier.ID.ToString(inv);
     if(extended)row[AssemblyWeightField]=Convert.ToString(h["ASSEMBLY.WEIGHT"],CultureInfo.InvariantCulture);
     if(extended)row[PrefixField]=Convert.ToString(h["ASSEMBLY.PREFIX"]).Trim();
     for(int j=0;j<names.Length;j++)row[j]=extended&&(j==16||j==17)?"":Convert.ToString(h[names[j]],CultureInfo.InvariantCulture);
     if(p is ContourPlate)row[PlateField]=p.Profile==null?"":p.Profile.ProfileString??"";
     data.Add(row);
     if(pipeline!=null)pipeline.Offer(p,row);
    }
    n+=batch.Count;
    var prior=batch;batch=following;following=prior;
    if(progress!=null)progress(n,size);
   }
   }
   if(pipeline!=null)pipeline.Publish();
   }finally{ModelObjectEnumerator.AutoFetch=prev;}
  Console.WriteLine("Проверено "+n+" деталей, выбрано "+data.Count);return data;
 }
 static int maxHeight;
 static string outputBase;
 static bool vector=false;
 const double LabelHeight=2.5;
 static readonly CultureInfo inv=CultureInfo.InvariantCulture;
 static decimal Num(string s){return decimal.Parse(s.Replace(',','.'),NumberStyles.Float,inv);}
 static string Clean(string s){return Regex.Replace((s??"").Trim(),@"\s+"," ").Replace('–','-').Replace('—','-').Replace('×','x');}
 static string KeySize(string s){var m=Regex.Match(s,@"\d+(?:[.,]\d+)?");return m.Success?Num(m.Value).ToString("0000000000.0000",inv):s;}
 static string Dim(decimal x){return x.ToString("0.####",inv);}
 static string First(string a,string b){return string.IsNullOrWhiteSpace(a)||a=="???"?b:a;}
 class Item {
  public string group,label,grade,material,kind,prefix;
  public int rank,min,col;
  public Item CopyToColumn(int index){var copy=(Item)MemberwiseClone();copy.col=index;return copy;}
  public decimal kg,area;
 }
 static readonly string[] types={"Двутавр","Швеллер","Уголок","Тавр","Круг","Квадрат","Лист","ПВ","Риф","ЧРиф","Труба","Профлист","Настил"};
 static readonly string[] descriptions={"Двутавры стальные","Швеллеры стальные","Уголки стальные","Тавры стальные","Прокат стальной круглый","Прокат стальной квадратный","Сталь листовая","Листы просечно-вытяжные","Листы рифлёные","Листы рифлёные","Трубы стальные","Профили листовые гнутые","Настил"};
 static readonly Dictionary<string,string> extra=new Dictionary<string,string>{
  {"ГОСТ 8239-89","Двутавры стальные горячекатаные"},{"ГОСТ 26020-83","Двутавры горячекатаные с параллельными гранями полок"},
  {"ГОСТ Р 57837-2017","Двутавры стальные горячекатаные с параллельными гранями полок"},
  {"СТО АСЧМ 20-93","Двутавры горячекатаные с параллельными гранями полок"},
  {"ГОСТ 19425-74","Балки двутавровые и швеллеры стальные специальные"},
  {"ГОСТ 8278-83","Швеллеры стальные гнутые равнополочные"},
  {"ГОСТ 19771-93","Уголки стальные гнутые равнополочные"},{"ГОСТ 19772-93","Уголки стальные гнутые неравнополочные"},
  {"ГОСТ 8732-78","Трубы стальные бесшовные горячедеформированные"},{"ГОСТ 8734-75","Трубы стальные бесшовные холоднодеформированные"},
  {"ГОСТ 10704-91","Трубы стальные электросварные прямошовные"},{"ГОСТ 32931-2015","Трубы стальные профильные для металлоконструкций"},
  {"ГОСТ 33228-2015","Трубы стальные сварные общего назначения"},{"ГОСТ Р 58064-2018","Трубы стальные сварные для строительных конструкций"},
  {"ГОСТ 8706-78","Листы стальные просечно-вытяжные"},{"ГОСТ 8568-77","Листы стальные с ромбическим и чечевичным рифлением"},
  {"ГОСТ 24045-2016","Профили стальные листовые гнутые с трапециевидными гофрами для строительства"},
  {"ГОСТ 24045-2010","Профили стальные листовые гнутые с трапециевидными гофрами для строительства"}
 };
 static Dictionary<int,int> Slots(Model m){
  var names=NameBook.ForModel(m);
  var slots=Configure(id=>names.Current[id]);
  return new NameSlots(slots,names.Base);
 }
 static string ColumnTitle(string value,int id){
   string label=Wrap(value.Trim(),12);
   if(label.Split('|').Length>4)label=Wrap(value.Trim(),Math.Max(13,value.Length/3));
   if(label.Split('|').Length>4)throw new Exception("Сократите название категории "+id+".");
   return label;
 }
 static Dictionary<int,int> Configure(Func<int,string> read){
  var slots=new Dictionary<int,int>();var labels=new List<string>();
  for(int id=5;id<=18;id++){
   string value=read(id);
   if(string.IsNullOrWhiteSpace(value))continue;
   string label=ColumnTitle(value,id);
   slots.Add(id,labels.Count);labels.Add(label);
  }
  if(labels.Count==0)throw new InvalidOperationException("Свойства проекта → СМ Названия: заполните названия категорий и примените изменения.");
  titles=labels.ToArray();
  SetEdges();return slots;
 }
 static void SetEdges(){
  var edges=new List<int>{0,30,60,90,100};
  for(int j=1;j<=N;j++)edges.Add(100+15*j);
  edges.Add(MassEnd+25);edges.Add(Width);x=edges.ToArray();
 }
 const int PlateField=22; // Only ContourPlate rows carry the native plate profile.
 static decimal PlateThickness(string native,string report){
  foreach(var candidate in new[]{native,report}){
   var match=Regex.Match(Clean(candidate).ToUpperInvariant(),@"^(?:PLATE|TANKO|ПОЛОСА|BPL|FLT|FPL|PLT|PL|BL|FL|-)?\s*(\d+(?:[.,]\d+)?)(?=\s*(?:$|[*XХ]))");
   if(match.Success&&Num(match.Groups[1].Value)>0)return Num(match.Groups[1].Value);
  }
  throw new Exception("Не определена толщина контурной пластины "+native+" / "+report);
 }
 static List<Item> Decode(string[] v,Dictionary<int,int> slots){
  string raw=Clean(v[1]),upper=raw.ToUpperInvariant(),full=Clean(v[3]),grade=Clean(v[4]),gost=Clean(v[2]).Replace("ГОCТ","ГОСТ");
  string special=Clean(v[7]),tpl=Clean(v[8]);
  if(grade==""||raw=="")throw new Exception("Не задан профиль или материал "+raw);
  var result=new List<Item>();
  if(special=="Метизы"||Regex.IsMatch(gost,@"(10605-94|5915-70|4032-2014|6402-70|11371-78)"))return result;
  int cat,col=-1;
  if(!string.IsNullOrWhiteSpace(v[6])&&v[6]!="0"&&(!int.TryParse(v[6],out cat)||!slots.TryGetValue(cat,out col)))throw new Exception("В свойствах проекта → СМ Названия нет названия для категории "+v[6]+" ("+raw+")");
  decimal kg=Num(v[9]),area=Num(v[10])/1000000m;
  string norm=Clean(v[5]);
  if(norm==""&&Regex.IsMatch(grade,@"^[CС]\d{3}Б-\d"))norm="ГОСТ 35087-2024";
  if(norm==""&&Regex.IsMatch(grade,@"^[CС]\d{3}-\d"))norm="ГОСТ 27772-2021";
  string material=grade+(norm==""?"":"|"+Wrap(norm,16));
  Action<string,string,string,decimal,decimal> add=(kind,size,standard,weight,surface)=>{
   int rank=Array.IndexOf(types,kind);
   string name=std.FirstOrDefault(z=>standard.Length>0&&z.Replace("|"," ").EndsWith(standard,StringComparison.Ordinal));
   string title=rank<0?kind:descriptions[rank];
   if(name==null)name=Wrap((extra.ContainsKey(standard)?extra[standard]:title)+" "+standard,17);
   int min=name==std[5]?6:name==std[0]?4:Math.Max(3,(int)Math.Ceiling(name.Split('|').Length*3.25/8));
   if(standard.Contains("57837-")||standard.Contains("8568-")||standard.Contains("26020-"))min=Math.Max(min,4);
   if(standard.Contains("24045-"))min=Math.Max(min,5);
   string normalized=Regex.Replace(size,@"(?<=\d)[хХX](?=\d)","x");
   result.Add(new Item{group=name,label=rank<0?size:Profile(kind+" "+normalized,standard),grade=grade,material=material,kind=kind,rank=rank<0?99:rank,min=min,col=col,kg=weight,area=surface});
  };
  if(Regex.IsMatch(upper,@"^(B_WLD_[A-L]|(?:PHI|HI|WI)\d)")){
   var plates=Weld(upper);decimal sum=plates.Values.Sum(),balance=kg,paint=area;int left=plates.Count;
   foreach(var p in plates){left--;decimal w=left==0?balance:kg*p.Value/sum,a=left==0?paint:area*p.Value/sum;
    add("Лист",Dim(p.Key),"ГОСТ 19903-2015",w,a);balance-=w;paint-=a;}
   return result;
  }
  if(Regex.IsMatch(upper,@"^(B_WLD_[M-P]|HII[0-9])")){
   string tag=upper.StartsWith("HII")?"HII":upper.Substring(0,7);
   add("Сварные профили",tag+" "+raw.Substring(tag.Length),"",kg,area);return result;
  }
  string family=types.FirstOrDefault(z=>full.StartsWith(z+" ",StringComparison.OrdinalIgnoreCase));
  string value=family==null?raw:full.Substring(family.Length).Trim();
  var plate=Regex.Match(upper,@"^(?:PLATE|TANKO|ПОЛОСА|BPL|FLT|FPL|PLT|PL|BL|FL|-)\s*(\d+(?:[.,]\d+)?)");
  var sheet=Regex.Match(upper,@"^(ЧРИФ|РИФ|ПВ)\s*[-_]?(.+)$");
  if(special=="Профлист"||special=="Настил"||family=="Настил"||family=="Профлист"){
   family=special=="Настил"||special=="Профлист"?special:family;
   value=First(v[12],First(tpl,value));gost=First(v[11],First(gost,family=="Профлист"?"ГОСТ 24045-2016":""));
   decimal unit;
   if(family=="Настил"&&decimal.TryParse(v[13].Replace(',','.'),NumberStyles.Float,inv,out unit)&&unit>0&&v[14]!=""&&v[15]!=""&&Num(v[15])>0)kg=Num(v[14])/Num(v[15])*unit/1000000m;
  }else if(sheet.Success||Regex.IsMatch(grade,@"^(ЧРИФ|РИФ|ПВ)",RegexOptions.IgnoreCase)){
   string prefix=sheet.Success?sheet.Groups[1].Value:Regex.Match(grade.ToUpperInvariant(),@"^(ЧРИФ|РИФ|ПВ)").Value;
   family=prefix=="ПВ"?"ПВ":prefix=="РИФ"?"Риф":"ЧРиф";value=sheet.Success?sheet.Groups[2].Value:plate.Success?plate.Groups[1].Value:raw;
   if(Regex.IsMatch(grade,@"^(ЧРИФ|РИФ|ПВ)",RegexOptions.IgnoreCase)){
    value=Regex.Replace(grade,@"^(ЧРИФ|РИФ|ПВ)","",RegexOptions.IgnoreCase);
    grade="C235";material=grade;
   }
  }else if(v.Length>PlateField&&v[PlateField]!=null){
   family="Лист";value=Dim(PlateThickness(v[PlateField],raw));
  }else if(plate.Success){family="Лист";value=Dim(Num(plate.Groups[1].Value));}
  else if(family==null){
   var m=Regex.Match(upper,@"^(ROD|SQR|D|IPE|HEA|HEB|HEM|IPN|UPN|UPE|UNP|RHS|SHS|CHS|PK|PP|L|T|I|U|C|B|TR|PIPE)\s*[-_]?(\d.*)$");
   if(m.Success){
    string code=m.Groups[1].Value;value=m.Groups[2].Value.Split('_')[0];
    switch(code){
     case "D":case "ROD":family="Круг";break;case "SQR":family="Квадрат";break;
     case "L":family="Уголок";break;case "T":family="Тавр";break;
     case "UPN":case "UPE":case "UNP":case "U":case "C":family="Швеллер";break;
     case "RHS":case "SHS":case "CHS":case "PK":case "PP":case "TR":case "PIPE":family="Труба";if(code=="PP"||code=="RHS")value="(пр.) "+value;break;
     default:family="Двутавр";break;
    }
    if(Regex.IsMatch(code,@"^(IPE|HEA|HEB|HEM|IPN|UPN|UPE|UNP)$"))value=code+value;
   }else if(Regex.IsMatch(upper,@"^(НС|Н|С)(10|15|18|20|21|35|44|57|60|75|114)-"))family="Профлист";
   else if(Regex.IsMatch(upper,@"^\d+(Б|К|Ш|ДБ|ДШ)\d"))family="Двутавр";
   else if(Regex.IsMatch(upper,@"^\d+([.,]\d+)?[ПУЭЛ]$"))family="Швеллер";
  }
  if(gost==""||gost=="???"){
   switch(family){
    case "Лист":gost="ГОСТ 19903-2015";break;case "Круг":gost="ГОСТ 2590-2006";break;case "Квадрат":gost="ГОСТ 2591-2006";break;
    case "ПВ":gost="ГОСТ 8706-78";break;case "Риф":case "ЧРиф":gost="ГОСТ 8568-77";break;
    case "Профлист":gost="ГОСТ 24045-2016";break;default:gost="";break;
   }
  }
  if(family==null){family="Прочие профили";value=First(full,raw);}
  add(family,value,gost,kg,area);return result;
 }
 static Dictionary<decimal,decimal> Weld(string name){
  var plates=new Dictionary<decimal,decimal>();
  Action<decimal,decimal> add=(t,width)=>{
   if(t<=0||width<=0)throw new Exception("Проверьте размеры "+name);
   if(!plates.ContainsKey(t))plates[t]=0;plates[t]+=t*width;
  };
  var d=Regex.Matches(name,@"\d+(?:[.,]\d+)?").Cast<Match>().Select(z=>Num(z.Value)).ToArray();
  char k=name.StartsWith("B_WLD_")?name[6]:'Z';
  int count=k=='C'?2:"HIJKL".Contains(k)?6:4;
  if(k=='F'&&d.Length==3)d=d.Concat(new[]{d[2]}).ToArray();
  if((k=='G'&&d.Length==5)||(k=='I'&&d.Length==7))d=d.Take(count).ToArray();
  if((k=='J'||k=='K')&&d.Length==5)count=5;
  if(d.Length!=count)throw new Exception("Проверьте параметры сварного профиля "+name);
  switch(k){
   case 'C':add(d[1],2*d[0]-d[1]);break;
   case 'B':case 'E':add(d[3],d[1]);add(d[2],d[0]-d[3]);break;
   case 'H':case 'L':add(d[4],d[1]);add(d[5],d[2]);add(d[3],(k=='L'?2:1)*(d[0]-d[4]-d[5]));break;
   case 'I':add(d[3],d[1]);add(d[5],2*d[4]);add(d[2],2*(d[0]-d[3]-d[5]));break;
   case 'J':case 'K':add(d[4],2*d[2]);add(d[3],(k=='J'?2:1)*((d[0]+d[1])/2-2*d[4]));break;
   case 'Z':add(d[2],2*d[3]);add(d[1],d[0]-2*d[2]);break;
   default:add(d[3],2*d[1]);add(d[2],(k=='F'||k=='G'?2:1)*(d[0]-2*d[3]));break;
  }
  return plates;
 }
 static void Build(List<Item> items){
  rows.Clear();if(items.Count==0)throw new Exception("Нет подходящих деталей");
  var total=new Row{left="Всего масса металла:",parts=items};var materials=new SortedDictionary<string,Row>();
  foreach(var g in items.GroupBy(z=>z.group).OrderBy(g=>g.Min(z=>z.rank)).ThenBy(g=>Array.IndexOf(std,g.Key)).ThenBy(g=>g.Key)){
   var subtotal=new Row{left="Всего профиля:"};int first=rows.Count;
   foreach(var mat in g.GroupBy(z=>z.material).OrderBy(z=>z.Key)){
    string grade=mat.First().grade;
    if(!materials.ContainsKey(grade))materials[grade]=new Row{left=grade};
    var sum=new Row{label="Итого:",mat=mat.Key,std=g.Key};
    foreach(var section in mat.GroupBy(z=>z.label).OrderBy(z=>KeySize(Regex.Replace(z.Key,@"^[^\d]+","")),StringComparer.Ordinal)){
     var r=new Row{source=section.First(),label=section.Key,mat=mat.Key,std=g.Key};
     foreach(var z in section){if(z.col>=0)r.v[z.col]+=z.kg;r.v[N]+=z.kg;r.v[N+1]+=z.area;}
     total.v[N+1]+=r.v[N+1]; // Only profile rows contribute to the painted area.
     rows.Add(r);sum.Add(r);
    }
    rows.Add(sum);subtotal.Add(sum);materials[grade].Add(sum);
   }
   while(rows.Count-first<g.Max(z=>z.min))rows.Insert(rows.Count-1,new Row{std=g.Key,mat=rows.Last().mat});
   rows.Add(subtotal);total.Add(subtotal);
  }
  rows.Add(total);rows.Add(new Row{left="В том числе по маркам или|наименованиям:",h=16});rows.AddRange(materials.Values);
  Console.WriteLine("Групп {0}, строк {1}, без категории {2}",items.Select(z=>z.group).Distinct().Count(),rows.Count,items.Count(z=>z.col<0));
 }
 static void Fast(int phase){
  var slots=Slots(new Model());var data=Dump(phase);
  var items=new List<Item>();int welded=0;
  foreach(var v in data){
   if(Num(v[9])<=0||Num(v[10])<=0)throw new Exception("Проверьте тело, массу и площадь "+v[1]);
   if(!includeRounds&&RoundProfile(v[1]))continue;
   var part=Decode(v,slots);
   if(Regex.IsMatch(v[1],@"^(B_WLD_|(?:PHI|HI|WI)[0-9]|HII)")){
    welded++;
    if(Math.Abs(part.Sum(q=>q.kg)-Num(v[9]))>.000001m)throw new Exception("Не сходится масса "+v[1]);
   }
   items.AddRange(part);
  }
  Console.WriteLine("Виды: "+string.Join(", ",items.Select(q=>q.kind).Distinct())+". Сварных "+welded);

  Build(items);
  if(outputBase==null)File.WriteAllLines(Path.Combine(dir,"Rows"+phase+".tsv"),rows.Select((r,i)=>(i+1)+"\t"+r.std+"\t"+r.mat+"\t"+r.label+"\t"+r.left+"\t"+r.h),Encoding.UTF8);
  
  var file=(outputBase??Path.Combine(dir,"Stage"+phase))+".dxf";
  Draw(file);

 }
 static string[] Fixture(string raw,string full,string standard,string grade){
  return new[]{"205",raw,standard,full,grade,"","5","","","123.45","2500000","","","","","","1000"};
 }
  static decimal Nominal(string raw){
  string name=raw.ToUpperInvariant();
  decimal[] q=Regex.Matches(name,@"\d+(?:[.,]\d+)?").Cast<Match>().Select(z=>Num(z.Value)).ToArray();
  if(name.StartsWith("HII")){
   if(q.Length<7||q.Length>9)throw new FormatException();
   decimal w=q[4],a=q[1]-w,b=q[5]-w;
   decimal sa=q.Length>7?q[7]:.5m,sb=q.Length>8?q[8]:1m;
   return (q[0]+q[3])*w/2+a*q[2]+b*q[6]+(a*a*sa+b*b*sb)/4;
  }
  if(name.StartsWith("B_WLD_M")&&q.Length==5)
   return 2*q[0]*q[1]+4*(q[4]-q[1])*q[2]+4*q[3];
  if(name.StartsWith("B_WLD_N")&&q.Length==9)
   return 2*q[0]*q[2]+4*(q[1]-q[2])*q[3]+q[5]*q[7]+q[6]*q[8];
  if(name.StartsWith("B_WLD_O")&&q.Length==8)
   return 2*q[0]*q[1]+2*q[3]*q[4]+(q[6]-2*q[1])*q[2]+(q[7]-2*q[4]-q[2])*q[5];
  if(name.StartsWith("B_WLD_P")&&q.Length==8)
   return 2*q[0]*q[2]+(q[1]-2*q[2])*q[3]+q[4]*q[5]+q[6]*q[7];
  if(Regex.IsMatch(name,@"^B_WLD_[M-P]"))throw new FormatException();
  return Weld(name).Values.Sum();
 }
 static void Audit(int phase,bool snapshot=false){
  var data=new List<string[]>();string model;
  if(snapshot){
   model="FastSM_Profiles";
   foreach(var line in File.ReadAllLines(Path.Combine(dir,"FastSM_Profiles.tsv"))){
    var a=line.Split((char)9);if(a[0]!=phase.ToString())continue;
    var v=new string[18];v[1]=a[1];v[16]=a[2];v[17]=a[3];data.Add(v);
   }
  }else{
   model=Path.GetFileName(new Model().GetInfo().ModelPath);data=Dump(phase);
  }
  var result=new StringBuilder();int n=0,issues=0;decimal max=0;
  result.AppendLine("Стадия\tПрофиль\tДлина, мм\tОбъём, мм³\tРасчёт, мм²\tОбъём / длина, мм²\tРазница, мм²\tОтклонение, %\tВ спецификации\tПроверка");
  foreach(var v in data.OrderBy(z=>z[1])){
   string name=v[1].ToUpperInvariant();
   if(!Regex.IsMatch(name,@"^(B_WLD_[A-P]|(?:PHI|HI|WI|HII)\d)"))continue;
   n++;
   string how=Regex.IsMatch(name,@"^(B_WLD_[M-P]|HII)")?"Целиком":"По листам";
   try{
    decimal length=Num(v[16]),vol=Num(v[17]),calc=Nominal(name);
    if(length<=0||vol<=0||calc<=0)throw new FormatException();
    decimal real=vol/length,diff=calc-real,err=Math.Abs(diff)*100/real;
    max=Math.Max(max,err);if(err>.01m)issues++;
    result.AppendFormat(CultureInfo.GetCultureInfo("ru-RU"),"{0}\t{1}\t{2:0.###}\t{3:0.###}\t{4:0.####}\t{5:0.####}\t{6:0.####}\t{7:0.######}\t{8}\t{9}\r\n",phase,name,length,vol,calc,real,diff,err,how,err>.01m?"Проверить":"В пределах 0,01 %");
   }catch(Exception e){if(!(e is ArithmeticException||e is FormatException||e is IndexOutOfRangeException))throw;issues++;result.AppendLine(phase+"\t"+name+"\t\t\t\t\t\t\t"+how+"\tНе рассчитано");}
  }
  string prefix=snapshot?"Snapshot_":"Audit_";
  var lines=result.ToString().Split(new[]{(char)10},StringSplitOptions.RemoveEmptyEntries);
  File.WriteAllLines(Path.Combine(dir,prefix+model+"_"+phase+".tsv"),lines.Select((s,i)=>(i==0?"Модель":model)+(char)9+s.TrimEnd((char)13)),Encoding.UTF8);
  if(n==0){Console.WriteLine("Нет сварных деталей для проверки");return;}
  Console.WriteLine("Сварные: "+n+", проверить: "+issues+", максимум: "+max.ToString("0.######")+" %");
 }
 static void Test(){
  foreach(string sample in new[]{"S207_57087347_A.dxf","S207_12345678_M_R_G0003.dxf","S207_12345678_A_T.dxf","S207_12345678.dxf"}){
   var match=TableIdentity(sample);
   if(!match.Success||match.Groups[1].Value!="207"||match.Groups[2].Value!=(sample.Contains("_M")?"M":sample.Contains("_A")?"A":""))throw new Exception("Stage parsing");
  }
  if(TableIdentity("other_S207_12345678.dxf").Success)throw new Exception("Not FastSM");
  Console.WriteLine("PASS phase detection");
  var corner=new Tekla.Structures.Geometry3d.Point(20,415,0);
  foreach(double width in new[]{210.0,525.0,574.0,1200.0}){
   foreach(double height in new[]{100.0,322.0,415.0,900.0}){
    var origin=TableOrigin(corner.X,corner.Y,width,height,0);
    if(Math.Abs(origin.X+width*1.05*.025-corner.X)>.00001||
       Math.Abs(origin.Y+height*1.05*.975-corner.Y)>.00001)throw new Exception("Table corner");
   }
  }
  var changed=FramedSize(525,322);
  if(Math.Abs(changed.Width-551.25)>.01||Math.Abs(changed.Height-338.1)>.01)throw new Exception("DXF frame");
  var fixedCorner=GridCorner(new Tekla.Structures.Geometry3d.Point(6.21875,85.3525,0),changed);
  if(Math.Abs(fixedCorner.X-20)>.01||Math.Abs(fixedCorner.Y-415)>.01)throw new Exception("Resize anchor");
  Console.WriteLine("PASS table corner");
  var sampleSteel=new System.Collections.Hashtable();
  foreach(string type in new[]{"CONCRETE","TIMBER","MISCELLANEOUS","", "STEEL","ALUMINIUM"}){
   sampleSteel["MATERIAL_TYPE"]=type;
   if(Steel(sampleSteel)!=(type=="STEEL"||type=="ALUMINIUM"))throw new Exception("Material "+type);
  }
  sampleSteel["MATERIAL_TYPE"]="STEEL";
  foreach(string k in steelKeys.Skip(1)){sampleSteel[k]="CONCRETE";if(Steel(sampleSteel))throw new Exception(k);sampleSteel.Remove(k);}
  Console.WriteLine("PASS metal");

  var plateSlots=Configure(j=>j==5?"Листы":"");
  var plates=new List<Item>();
  foreach(var native in new[]{"8","PL8","8,0"}){
   var plateRow=Fixture(native=="PL8"?"PL8*80":"8*122","","","C355-5");
   Array.Resize(ref plateRow,PlateField+1);plateRow[PlateField]=native;
   plates.Add(Decode(plateRow,plateSlots).Single());
  }
  Build(plates);
  if(plates.Any(z=>z.kind!="Лист")||plates.Select(z=>z.label).Distinct().Count()!=1||
     rows.Single(z=>z.label==plates[0].label).v[N]!=370.35m||
     Decode(Fixture("8*122","","","C355-5"),plateSlots).Single().kind=="Лист"||
     PlateThickness("PL17","PL17*80")!=17||PlateThickness("","8,5*122")!=8.5m)
   throw new Exception("ContourPlate");
  Console.WriteLine("PASS ContourPlate");
  bool stopped=false;
  try{Configure(j=>"  ");}catch(InvalidOperationException){stopped=true;}
  if(!stopped)throw new Exception("Empty project");
  foreach(int count in new[]{1,7,14}){
   var map=Configure(j=>j>=5&&j<5+count?"Группа "+j:"");
   rows.Clear();var check=new List<Item>();
   for(int j=5;j<5+count;j++){
    var f=Fixture("PL10*80","","","C245-4");f[6]=j.ToString();f[9]=(j*2).ToString();
    check.Add(Decode(f,map).Single());
   }
   Build(check);
   if(rows.Single(r=>r.left=="Всего масса металла:").v[N+1]!=count*2.5m||rows.Count(r=>r.v[N+1]!=0)!=2)throw new Exception("Paint area total");
   foreach(var pair in map)if(rows[0].v[pair.Value]!=pair.Key*2||rows.Last().v[pair.Value]!=pair.Key*2)throw new Exception("Column");
   if(rows.Last().v[N]!=map.Keys.Sum()*2||rows[0].v[N+1]!=count*2.5m||x.Length!=count+7)throw new Exception("Total");
   Draw(Path.Combine(dir,"Test"+count+".dxf"));Console.WriteLine("PASS "+count+" / "+Width+" mm");
  }
  var sparse=Configure(j=>{if(j<5||j>18)throw new Exception("Range");return j==5?"Первая":j==18?"Последняя":"";});
  rows.Clear();
  var ends=new List<Item>();
  foreach(int id in new[]{5,18}){
   var f=Fixture("PL10*80","","","C245-4");f[6]=id.ToString();f[9]=id.ToString();
   ends.Add(Decode(f,sparse).Single());
  }
  Build(ends);
  if(N!=2||rows.Last().v[0]!=5||rows.Last().v[1]!=18||rows.Last().v[2]!=23)throw new Exception("Sparse totals");
  if(sparse[18]!=1||titles[1]!="Последняя"||sparse.ContainsKey(6))throw new Exception("Sparse");
  var slots=Configure(j=>j>=5&&j<=11?"Группа "+j:"");
  string[] names={"Двутавр 20К1","Швеллер 12П","Уголок 50x5","Труба (пр.) 100x50x4","Тавр 20","Круг 20","Квадрат 12","Лист 10","ПВ 406","Риф 5","ЧРиф 6","ПРОФЛИСТ Н75","НАСТИЛ Н60"};
  string[] raw={"20К1","12П","L50*5","PP100X50X4","T20","ROD20","SQR12","PL10*80","ПВ406","РИФ5","ЧРИФ6","Н75","Н60"};
  string[] expected={"I 20К1","C 12П","L 50x5","Гн. □ 100x50x4","T 20","O 20","□ 12","-10","ПВ 406","Риф 5","ЧРиф 6","Н75","Н60"};
  var items=new List<Item>();
  for(int j=0;j<names.Length;j++){
   var v=Fixture(raw[j],names[j],j==3?"ГОСТ 30245-2003":"","С245-4");
   var z=Decode(v,slots).Single();if(z.label!=expected[j])throw new Exception(names[j]+" "+z.label);items.Add(z);
  }
  Build(items);Draw(Path.Combine(dir,"Types.dxf"));
  foreach(char c in "ABCDEFGHIJKL"){
   string dims=c=='C'?"80*6":c=='I'?"400*180*8*12*90*10*80":c=='G'?"400*180*8*12*150":"JK".Contains(c)?"400*500*180*8*12":"HL".Contains(c)?"400*180*120*8*12*10":"400*180*8*12";
   var z=Decode(Fixture("B_WLD_"+c+dims,"","","C245-4"),slots);
   if(z.Sum(q=>q.kg)!=123.45m||z.Sum(q=>q.area)!=2.5m)throw new Exception("Weld "+c);
  }
  foreach(string prefix in new[]{"HI","PHI","WI"})if(Decode(Fixture(prefix+"400-8-12*180","","","C245-4"),slots).Count!=2)throw new Exception(prefix);
  Console.WriteLine("PASS 13 + 15");
  rows.Clear();Demo();var reference=rows.ToArray();items.Clear();
  foreach(var r in reference.Where(z=>z.label!=""&&z.label!="Итого:")){
   int i=Array.IndexOf(std,r.std);string code=new[]{"35087-2024","8240-97","8510-86","8509-93","19903-2015","30245-2003"}[i];
   string name=r.label.Replace("I ","Двутавр ").Replace("C ","Швеллер ").Replace("L ","Уголок ").Replace("Гн. □ ","Труба (пр.) ").Replace("Гн.","Труба (кв.) ");
   var v=Fixture(i==4?"PL"+r.label.Substring(1)+"*100":r.label,i==4?"":name,"ГОСТ "+code,r.mat.Split('|')[0]);
   for(int j=0;j<7;j++)if(r.v[j]!=0){
    var z=Decode(v,slots).Single();z.col=j;z.kg=r.v[j];items.Add(z);
   }
  }
  Build(items);
  if(rows.Count!=reference.Length)throw new Exception("Row count");
  for(int i=0;i<rows.Count;i++){
   var a=rows[i];var b=reference[i];
   if(a.std!=b.std||a.mat!=b.mat||a.left!=b.left||a.h!=b.h||a.label!=b.label)throw new Exception("Строка "+(i+1)+" "+a.label+" / "+b.label+" "+a.mat+" / "+b.mat);
  }
  Draw(Path.Combine(dir,"Regrouped.dxf"));
  if(off!=530||maxHeight!=330)throw new Exception("Split");
  Console.WriteLine("PASS 66");
 }
 [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 static extern uint GetShortPathName(string path,StringBuilder buf,uint len);
 static void RunSheet(string[] args){
  int id=0;
  if(args.Length==0&&!Choose(null,null,out id))return;
  CheckHost();
  var m=new Model();if(!m.GetConnectionStatus())throw new Exception("Нет подключения Tekla");
  var dh=new D.DrawingHandler();bool bench=args.Length==2&&args[0]=="benchmark";
  var d=dh.GetActiveDrawing();
  if(bench && (d!=null||m.GetInfo().ModelName!="FastSM_Profiles.db1"))throw new Exception("Ожидалась тестовая модель без открытого листа.");
  if(bench){var all=dh.GetDrawings();while(all.MoveNext())if(all.Current.Name=="FastSM Standalone "+args[1])throw new Exception("Тестовый лист уже существует");}
  if(bench)id=int.Parse(args[1]);
  else{
   if(args.Length!=0)throw new Exception("Неизвестный режим запуска");

   if(selectedDocs!=null){RunDocuments(m,dh,selectedDocs,automaticMode,true);return;}
   d=dh.GetActiveDrawing();
   if(d==null||m.GetInfo().ModelPath!=modelPath)throw new Exception("Проверьте модель и чертёж");
  }
  
  Tekla.Structures.Geometry3d.Point anchor=null;
  if(!bench&&!batchUpdate&&!updateExisting){
   anchor=PickTableCorner(dh,d);
   if(anchor==null)return;
  }
  var folder=Path.Combine(m.GetInfo().ModelPath,"FastSM");
  if(updateExisting){
   D.DrawingObject picked;D.ViewBase view;
   try{dh.GetPicker().PickObject("СМ — выберите таблицу FastSM для обновления. Esc — отмена",out picked,out view);}
   catch(D.PickerInterruptedException){return;}
   if(picked==null)return;
   CheckSheet(dh,d);
   var selected=picked as D.DwgObject;
   if(selected==null||!Directory.Exists(folder))throw new Exception("Выберите таблицу FastSM текущей модели.");
   string report=UpdateAll(d,m,folder,automaticMode,selected:selected);if(report==null)return;
   System.Windows.Forms.MessageBox.Show(report+"\nПроверьте и сохраните чертёж.","FastSM");return;
  }
  Directory.CreateDirectory(folder);
  if(batchUpdate){
   string result=UpdateAll(d,m,folder,automaticMode);
   System.Windows.Forms.MessageBox.Show(result+"\nПроверьте и сохраните чертёж.","FastSM");return;
  }
  var snapshot=new CompareSnapshot();
  if(bench)outputBase=NewBase(folder,id,automaticMode);
  else{
   var tree=selectedTree??new Dictionary<int,int>{{id,0}};
   ComposeTree(m,id,tree,automaticMode,snapshot);snapshot.Verify();
   if(!tree.ContainsKey(id))id=tree.Keys.Min();
   outputBase=TreeBase(folder,id,automaticMode,tree);
  }
  if(bench)Fast(id);else {Draw(outputBase+".dxf");snapshot.Save(outputBase+".dxf");}
  var dxf=outputBase+".dxf";
  var shortPath=new StringBuilder(1024);uint len=GetShortPathName(dxf,shortPath,1024);if(len==0||len>=1024||shortPath.ToString().Any(c=>c>127))throw new Exception("Нет короткого пути DXF");
  if(bench){
   if(off-5>574||maxHeight>405)throw new Exception("Не помещается");
   var test=new D.GADrawing("standard",new D.Size(594,420));test.Name="FastSM Standalone "+id;
   if(!test.Insert()||!dh.SetActiveDrawing(test,false))throw new Exception("Ошибка создания тестового листа");
   d=dh.GetActiveDrawing();Console.WriteLine(d.Mark);
  }
  var sheet=d.GetSheet();
  double w=off-5,h=maxHeight;
  if(bench)anchor=new Tekla.Structures.Geometry3d.Point(20,sheet.Height-5,0);
  if(!bench)CheckSheet(dh,d);
  var attr=new D.EmbeddedObjectAttributes{Scaling=D.EmbeddedObjectScalingOptions.ScaleXY,XScale=1,YScale=1};
  attr.Frame.Color=D.DrawingColors.Invisible;
  var pt=TableOrigin(anchor.X,anchor.Y,w,h,0);
  var obj=new D.DwgObject(sheet,pt,new D.Size(w,h),shortPath.ToString(),attr);
  if(!obj.Insert())throw new Exception("Ошибка вставки");
  try{
   if(!obj.Select())throw new Exception("Не удалось проверить точку вставки.");
   var actual=GridCorner(obj.InsertionPoint,obj.Size);
   double dx=anchor.X-actual.X,dy=anchor.Y-actual.Y;
   if(Math.Abs(dx)>.01||Math.Abs(dy)>.01){
    var p=obj.InsertionPoint;
    obj.InsertionPoint=new Tekla.Structures.Geometry3d.Point(p.X+dx,p.Y+dy,p.Z);
    if(!obj.Modify()||!obj.Select())throw new Exception("Не удалось выровнять таблицу.");
    actual=GridCorner(obj.InsertionPoint,obj.Size);
    if(Math.Abs(actual.X-anchor.X)>.01||Math.Abs(actual.Y-anchor.Y)>.01)
     throw new Exception("Tekla сместила таблицу относительно указанного угла.");
   }
  }catch{
   if(!obj.Delete())throw new Exception("Не удалось отменить вставку. Закройте чертёж без сохранения.");
   throw;
  }

  if(!d.CommitChanges())throw new Exception("Ошибка записи");
  
  if(bench){if(!dh.SaveActiveDrawing())throw new Exception("Ошибка сохранения");}
  else System.Windows.Forms.MessageBox.Show("Таблица создана. Сохраните чертёж.","FastSM");
  
  
  Console.WriteLine(dxf);
 }
 static string Profile(string text,string standard){
  text=(text??"").Trim();standard=standard??"";
  int i=text.IndexOf(' ');if(i<0)return text;
  string v=text.Substring(i+1).Trim();
  int space=v.IndexOf(' ');
  string kind=space>0?v.Substring(0,space).ToUpperInvariant():"";
  string size=kind.StartsWith("(")?v.Substring(space+1).Trim():v;
  switch(text.Substring(0,i).ToUpperInvariant()){
   case "ДВУТАВР":return "I "+v;
   case "ШВЕЛЛЕР":return "C "+v;
   case "УГОЛОК":return (standard.Contains("19771")||standard.Contains("19772")?"Гн. L ":"L ")+v;
   case "ТАВР":return "T "+v;
   case "КРУГ":return "O "+v;
   case "КВАДРАТ":return "□ "+v;
   case "ЛИСТ":return "-"+v;
   case "ПВ":case "РИФ":case "ЧРИФ":return text;
   case "НАСТИЛ":case "ПРОФЛИСТ":return v;
   case "ТРУБА":
    if(standard.Contains("30245"))return (kind=="(ПР.)"?"Гн. □ ":"Гн.")+size;
    if(standard.Contains("67-2287"))return "Гн. □ "+size;
    if(standard.Contains("36-2287"))return "Гн."+size;
    if(standard.Contains("54157"))return "ПК"+size;
    if(standard.Contains("8732"))return "ТБ"+v;
    if(standard.Contains("10704"))return "ТЭ"+v;
    return "Т"+v;
   default:return text;
  }
 }
 static string Wrap(string s,int n){
  string line="";var lines=new List<string>();
  foreach(var word in s.Split(new[]{' ','\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
   if(line.Length>0&&line.Length+word.Length+1>n){lines.Add(line);line="";}
   line+=(line.Length==0?"":" ")+word;
  }lines.Add(line);return string.Join("|",lines);
 }
 static string[] std={"Двутавры стальные|горячекатанные|ГОСТ 35087-2024","Швеллеры стальные|горячекатаные|ГОСТ 8240-97","Уголки стальные|горячекатаные|неравнополочные|ГОСТ 8510-86","Уголки стальные|горячекатаные|равнополочные ГОСТ|8509-93","Сталь листовая|горячекатанная|ГОСТ 19903-2015","Профили стальные|гнутые замкнутые|сварные|квадратные и|прямоугольные для|строительных|конструкций ГОСТ|30245-2003"};
 static void Demo(){
  foreach(var line in File.ReadAllLines(Path.Combine(dir,"sample.txt"))){
   var r=new Row();foreach(var cell in line.Trim().Split(' ').Skip(1)){var pair=cell.Split('=');r.v[int.Parse(pair[0])]=decimal.Parse(pair[1],CultureInfo.GetCultureInfo("ru-RU"));}rows.Add(r);
  }
  int k=0;
  Action<int,string,string> group=(s,mat,profiles)=>{
   foreach(string p in (profiles+";Итого:").Split(';')){var r=rows[k++];r.label=p;r.std=std[s];r.mat=mat+"|ГОСТ "+(mat.Contains("Б")?"35087-2024":"27772-2021");}
  };
  Action end=()=>rows[k++].left="Всего профиля:";
  group(0,"С245Б-4","I 25Ш2");group(0,"С345Б-5","I 20К1;I 25Б2;I 35Б2;I 45Ш1;I 45Б2");end();
  group(1,"С245-4","C 12П;");end();group(2,"С355-5","L 100x63x8;");end();group(3,"С245-4","L 50x5;");end();
  group(4,"С245-4","-5;-6;-8;-10");group(4,"С355-5","-5;-6;-8;-10;-14;-16;-20;-30;-40");end();
  group(5,"С245-4","Гн.50x5;Гн.60x5;Гн. □ 100x50x4;Гн.100x5;Гн.120x5");group(5,"С255-4","Гн.50x5;Гн.60x5;Гн.80x5;Гн.100x5;Гн.120x5");
  group(5,"С355-5","Гн.80x5;Гн.100x5;Гн.120x5;Гн. □ 140x120x6;Гн.140x5;Гн.140x7;Гн.160x6;Гн. □ 200x160x5");end();
  rows[k++].left="Всего масса металла:";rows[k].h=16;rows[k++].left="В том числе по маркам или|наименованиям:";
  foreach(string s in new[]{"С245-4","С245Б-4","С255-4","С345Б-5","С355-5"})rows[k++].left=s;
 }
 static StreamWriter w;static double off;
 static void Emit(params object[] values){if(segments!=null)return;foreach(var v in values)w.WriteLine(Convert.ToString(v,CultureInfo.InvariantCulture));}
 static readonly Dictionary<double,string> coords=new Dictionary<double,string>();
 static string Coord(double value){
  string text;
  if(!coords.TryGetValue(value,out text)){
   if(coords.Count>=32768)coords.Clear();
   coords[value]=text=value.ToString(CultureInfo.InvariantCulture);
  }
  return text;
 }
 static void Segment(double x,double y,double u,double v,bool grid=false){
  if(segments!=null){segments.Add(new[]{(float)x,(float)y,(float)u,(float)v,grid?1f:0f});return;}
  if(!vector){Entity("LINE","AcDbLine");Emit(10,Coord(x),20,Coord(y),11,Coord(u),21,Coord(v));return;}
  w.Write("0\r\nLINE\r\n8\r\n0\r\n10\r\n");w.Write(Coord(x));w.Write("\r\n20\r\n");w.Write(Coord(y));
  w.Write("\r\n11\r\n");w.Write(Coord(u));w.Write("\r\n21\r\n");w.WriteLine(Coord(v));
 }
 static void GridLine(double x,double y,double u,double v){Segment(x+off,-y,u+off,-v,true);}
 static void Line(double x,double y,double u,double v){Segment(x+off,-y,u+off,-v);}
 static Dictionary<char,double[]> glyphs;
 static void LoadGlyphs(){
  if(glyphs==null)glyphs=File.ReadAllLines(Path.Combine(dir,"strokes.txt")).Select(l=>l.Split(' ').Select(q=>double.Parse(q,CultureInfo.InvariantCulture)).ToArray()).ToDictionary(a=>(char)a[0]);
 }
 static double StrokeLength(string str){
  LoadGlyphs();
  foreach(char ch in str)if(!glyphs.ContainsKey(ch))throw new Exception("Нет знака "+ch);
  return str.Sum(c=>glyphs[c][1])/42;
 }
 static void Stroke(string str,double x,double y,double scale,bool left,bool rot){
  double unit=1.0/42,pos=left?0:-StrokeLength(str)*scale/2;
  foreach(char c in str){
   var g=glyphs[c];
   for(int t=2;t<g.Length;t+=4){
    double a=pos+g[t]*unit*scale,b=(g[t+1]-46)*unit*1.05,u=pos+g[t+2]*unit*scale,v=(g[t+3]-46)*unit*1.05;
    Segment(x+(rot?-b:a),y+(rot?a:b),x+(rot?-v:u),y+(rot?u:v));
   }pos+=g[1]*unit*scale;
  }
 }
 const string ItalicFace="ISOCPEUR";
 const string ItalicFile="isocpeui.ttf";
 static readonly Lazy<System.Windows.Media.GlyphTypeface> italicMetrics=new Lazy<System.Windows.Media.GlyphTypeface>(()=>{
  string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),ItalicFile);
  if(!File.Exists(file))return null;
  try{return new System.Windows.Media.GlyphTypeface(new Uri(file));}
  catch(IOException){return null;}
  catch(ArgumentException){return null;}
 });
 static double TextAdvance(string value){
  // Include the overhang of the final italic glyph when centring DXF TEXT.
  var face=italicMetrics.Value;
  if(face==null)LoadGlyphs();
  double advance=0,bearing=0;
  foreach(char ch in value){
   ushort index;
   if(face!=null&&face.CharacterToGlyphMap.TryGetValue(ch,out index)){
    advance+=face.AdvanceWidths[index]/face.CapsHeight;
    bearing=face.RightSideBearings[index]/face.CapsHeight;
   }else{
    double[] glyph;
    advance+=face==null&&glyphs.TryGetValue(ch,out glyph)?glyph[1]/90:1.1;
    bearing=0;
   }
  }
  // AutoCAD keeps the advance when the last glyph ends inside it.
  return advance-Math.Min(0,bearing);
 }
 static readonly Encoding DxfEncoding=Encoding.GetEncoding(1251,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
 static string DxfLabel(string value){
  var result=new StringBuilder();
  foreach(char ch in value){
   if(char.IsControl(ch)){result.Append(' ');continue;}
   try{DxfEncoding.GetByteCount(ch.ToString());result.Append(ch);}
   catch(EncoderFallbackException){result.Append(@"\U+").Append(((int)ch).ToString("X4",inv));}
  }
  return result.ToString();
 }
 const double CellInset=1,LinePitch=3.25;
 static bool StrokeMode {get{return vector||(segments!=null&&previewText==null);}}
 static double TextLength(string s){return StrokeMode?StrokeLength(s):LabelHeight*TextAdvance(s);}
 // Find word breaks at full width first. For a short cell, fit the words in
 // the available lines before applying one width factor to the whole block.
 static string CellWords(string value,double width,double height){
  if(string.IsNullOrEmpty(value))return value;
  var words=Regex.Matches(value.Replace('|',' '),@"ГОСТ (?:Р )?\d\S*|ГОСТ, ТУ|(?:для|с) \S+|\S+").Cast<Match>().Select(m=>m.Value).ToArray();
  int limit=Math.Max(1,1+(int)Math.Floor((height-2*CellInset-LabelHeight)/LinePitch));
  Func<double,List<string>> pack=available=>{
   var result=new List<string>();string line="";
   foreach(string word in words){
    string next=line==""?word:line+" "+word;
    if(line!=""&&TextLength(next)>available){result.Add(line);line=word;}
    else line=next;
   }
   if(line!="")result.Add(line);
   return result;
  };
  // An unbreakable designation already sets the scale for all other lines.
  double low=Math.Max(width,words.Select(word=>TextLength(word)).DefaultIfEmpty().Max());
  double high=TextLength(string.Join(" ",words));
  var lines=pack(low);
  if(lines.Count>limit){
   while(high-low>.001){
    double mid=(high+low)/2;
    if(pack(mid).Count>limit)low=mid;else high=mid;
   }
   lines=pack(high);
  }
  return string.Join("|",lines);
 }
 static double TextDrop(string line){
  var face=italicMetrics.Value;
  double drop=0;
  if(face!=null)foreach(char c in line){
   ushort ix;
   if(face.CharacterToGlyphMap.TryGetValue(c,out ix))
    drop=Math.Max(drop,face.DistancesFromHorizontalBaselineToBlackBoxBottom[ix]*LabelHeight/face.CapsHeight);
  }
  return drop;
 }
 static double CellFactor(string s,double width){
  double factor=Math.Min(1,width/s.Split('|').Max(line=>TextLength(line)));
  // Round down so the single-precision preview cannot exceed the fitted width.
  return Math.Floor(factor*1000000)/1000000;
 }
 static void Text(double x,double y,string s,double width,bool left=false,bool rotate=false,double cellHeight=8,double maxFactor=1){
  if(string.IsNullOrEmpty(s))return;var lines=s.Split('|');
  bool strokes=StrokeMode;
  double factor=Math.Min(maxFactor,CellFactor(s,width));
  double pitch=LinePitch,shift=0;
  if(!strokes&&lines.Length>1){
   double drop=TextDrop(lines.Last()),room=cellHeight-2*CellInset-LabelHeight;
   pitch=Math.Min(pitch,(room-drop)/(lines.Length-1));
   shift=Math.Min(0,(room-(lines.Length-1)*pitch)/2-drop);
  }
  for(int i=0;i<lines.Length;i++){
   var str=lines[i];if(str.Length==0)continue;
   double d=pitch*(i-(lines.Length-1)/2.0)+shift,cx=x+off+(rotate?d:0),cy=-y-.12-(rotate?0:d);

   if(strokes){Stroke(str,cx,cy,factor,left,rotate);continue;}
   NativeText(str,cx,-y-(rotate?0:d),width,left,rotate,factor);
  }
 }
 static void NativeText(string str,double cx,double cy,double width,bool left,bool rotate,double widthFactor){
  // Provide both the baseline origin (Tekla) and the alignment point (AutoCAD).
  double advance=TextAdvance(str);
  // Keep the cap height fixed. DXF group 41 scales along the local text baseline.
  double height=LabelHeight;
  double length=height*advance*widthFactor;
  double start=left?0:length/2;
  double bx=rotate?cx+height/2:cx-start;
  double by=rotate?cy-start:cy-height/2;
  if(previewText!=null){
   previewText.Add(new PrintLabel{value=str,x=(float)bx,y=(float)by,width=(float)width,height=(float)height,widthFactor=(float)widthFactor,rotated=rotate});
   return;
  }
  Entity("TEXT","AcDbText");Emit(10,bx,20,by,30,0,40,height,1,DxfLabel(str),7,ItalicFace,41,widthFactor,50,rotate?90:0,51,0,72,left?0:1,11,cx,21,cy,31,0,100,"AcDbText",73,2);
 }

 // R14 supports explicit TrueType italic metadata on STYLE. R12 remains the stroke format.
 static int entityId;
 static void Entity(string type,string subclass){
  Emit(0,type,5,(++entityId).ToString("X",inv),330,"34",100,"AcDbEntity",8,"0",100,subclass);
 }
 static void BeginTextDxf(){
  entityId=0x100;
  Emit(0,"SECTION",2,"HEADER",9,"$ACADVER",1,"AC1014",9,"$DWGCODEPAGE",3,"ANSI_1251",9,"$HANDSEED",5,"1000000",0,"ENDSEC",0,"SECTION",2,"TABLES");
  Action<string,string,int> table=(type,id,n)=>Emit(0,"TABLE",2,type,5,id,100,"AcDbSymbolTable",70,n);
  Action<string,string,string,string> record=(type,id,owner,sub)=>Emit(0,type,type=="DIMSTYLE"?105:5,id,330,owner,100,"AcDbSymbolTableRecord",100,sub);
  table("VPORT","20",1);record("VPORT","38","20","AcDbViewportTableRecord");
  Emit(2,"*ACTIVE",70,0,10,0,20,0,11,1,21,1,40,400,41,1,0,"ENDTAB");
  table("LTYPE","21",3);
  foreach(var name in new[]{"CONTINUOUS","BYLAYER","BYBLOCK"}){
   record("LTYPE",name=="CONTINUOUS"?"31":name=="BYLAYER"?"36":"37","21","AcDbLinetypeTableRecord");
   Emit(2,name,70,0,3,"",72,65,73,0,40,0);
  }
  Emit(0,"ENDTAB");
  table("LAYER","22",1);record("LAYER","30","22","AcDbLayerTableRecord");
  Emit(2,"0",70,0,62,7,6,"CONTINUOUS",0,"ENDTAB");
  table("VIEW","23",0);Emit(0,"ENDTAB");
  table("UCS","24",0);Emit(0,"ENDTAB");
  table("APPID","10",1);record("APPID","11","10","AcDbRegAppTableRecord");
  Emit(2,"ACAD",70,0,0,"ENDTAB");
  table("STYLE","12",2);record("STYLE","13","12","AcDbTextStyleTableRecord");
  Emit(2,ItalicFace,70,0,40,0,41,1,50,0,71,0,42,LabelHeight,3,ItalicFile,4,"",1001,"ACAD",1000,ItalicFace,1071,0x01000000);
  record("STYLE","32","12","AcDbTextStyleTableRecord");
  Emit(2,"STANDARD",70,0,40,0,41,1,50,0,71,0,42,2,3,"txt",4,"",0,"ENDTAB");
  table("DIMSTYLE","25",1);record("DIMSTYLE","33","25","AcDbDimStyleTableRecord");
  Emit(2,"STANDARD",70,0,340,"32",0,"ENDTAB");
  table("BLOCK_RECORD","26",2);
  var spaces=new[]{"*Model_Space","*Paper_Space"};
  for(int i=0;i<2;i++){
   record("BLOCK_RECORD",i==0?"34":"35","26","AcDbBlockTableRecord");Emit(2,spaces[i]);
  }
  Emit(0,"ENDTAB",0,"ENDSEC",0,"SECTION",2,"BLOCKS");
  for(int i=0;i<2;i++){
   string owner=i==0?"34":"35";
   Emit(0,"BLOCK",5,i==0?"40":"42",330,owner,100,"AcDbEntity",8,"0",100,"AcDbBlockBegin",2,spaces[i],70,0,10,0,20,0,30,0,3,spaces[i],1,"");
   Emit(0,"ENDBLK",5,i==0?"41":"43",330,owner,100,"AcDbEntity",8,"0",100,"AcDbBlockEnd");
  }
  Emit(0,"ENDSEC",0,"SECTION",2,"ENTITIES");
 }
 static int minLines=-1;
 static int ProfileCut(int start,int section,int limit){
  if(limit==0)return rows.Count;
  // SMPlugin tests the next sequential row number after each complete profile.
  for(int i=start;i+1<rows.Count;i++){
   if(rows[i].left=="Всего профиля:" && rows[i+1].left!="Всего масса металла:" &&
      i+2 >= (long)section*limit)return i+1;
  }
  return rows.Count;
 }
 static void Draw(string path,bool hiddenHistory=false){
  int changes=rows.Where(r=>r.history!=null).Select(r=>r.history.Length).DefaultIfEmpty().Max();
  int sheetWidth=Width+changes*RevisionWidth;
  var edges=x.Take(x.Length-1).Concat(Enumerable.Range(1,changes).Select(n=>MassEnd+25+n*RevisionWidth)).Concat(new[]{sheetWidth}).ToArray();
  maxHeight=0;
  using(w=path==null?null:new StreamWriter(path,false,Encoding.GetEncoding(1251),32768)){
   if(changes>0||hiddenHistory)Emit(999,"FastSM.Revisions="+changes);
   if(vector)Emit(999,"FastSM.TextHeight=1.05");
   if(vector)Emit(0,"SECTION",2,"HEADER",9,"$ACADVER",1,"AC1009",9,"$DWGCODEPAGE",3,"ANSI_1251",0,"ENDSEC",0,"SECTION",2,"TABLES",0,"TABLE",2,"STYLE",70,1,0,"STYLE",2,"ISO",70,0,40,0,41,1,50,0,71,0,42,2.25,3,ItalicFile,4,"",0,"ENDTAB",0,"ENDSEC",0,"SECTION",2,"ENTITIES");
   else BeginTextDxf();
   int start=0,section=0;off=0;
   var heights=new int[rows.Count+1];
   for(int i=0;i<rows.Count;i++)heights[i+1]=heights[i]+rows[i].h;
   while(start<rows.Count){
    section++;
    int stop=start,units=0;
    if(minLines>=0)stop=ProfileCut(start,section,minLines);
    else {
    while(stop<rows.Count&&units+rows[stop].h<=296)units+=rows[stop++].h;
    if(stop<rows.Count){
     // Prefer a complete group only when it does not add another section.
     int remaining=heights[rows.Count]-heights[stop];
     int budget=((remaining+295)/296)*296;
     int best=-1,score=-1;
     for(int cut=stop;cut>start&&remaining<=budget;cut--){
      var a=rows[cut-1];var b=rows[cut];
      int priority=0;
      if(a.left=="Всего профиля:")priority=4;
      else if(b.left=="Всего профиля:"||b.label=="Итого:"||a.left=="Всего масса металла:"||a.h==16)priority=-1;
      else if(a.std!=""&&a.std==b.std){
       int before=0,after=0;
       for(int i=cut-1;i>=start&&rows[i].std==a.std;i--)before++;
       for(int i=cut;i<rows.Count&&rows[i].std==a.std;i++)after++;
       int need=Math.Max(2,(int)Math.Ceiling(a.std.Split('|').Length*3.25/8));
       if(before>=need&&after>=need)priority=a.mat!=b.mat?3:2;
      }
      if(priority>score){best=cut;score=priority;}
      remaining+=a.h;
     }
     if(best>start)stop=best;
    }
    }
    Console.WriteLine("Секция {0}: {1}–{2}",1+(int)(off/(sheetWidth+5)),start+1,stop);
    int bottom=34+heights[stop]-heights[start];maxHeight=Math.Max(bottom,maxHeight);
    foreach(int y in new[]{0,30,34})GridLine(0,y,sheetWidth,y);
    GridLine(100,8,MassEnd,8);
    for(int j=0;j<edges.Length;j++){
     GridLine(edges[j],j>4&&j<4+N?8:0,edges[j],j==1?34:bottom);
     if(j<edges.Length-1)Text((edges[j]+edges[j+1])/2.0,32,(j+1).ToString(),edges[j+1]-edges[j]-2*CellInset);
    }
    double col=30-2*CellInset,rev=RevisionWidth-2*CellInset;
    Text(15,15,"Наименование|профиля|ГОСТ, ТУ",col,cellHeight:30);
    Text(45,15,"Наименование|или марка|металла|ГОСТ, ТУ",col,cellHeight:30);
    Text(75,15,"Номер или|размеры|профиля, мм",col,cellHeight:30);
    Text(95,15,"№ п.п.",10-2*CellInset);
    double band=15*N-2*CellInset;
    const string massTitle="Масса металла по элементам конструкций, кг";
    Text(100+7.5*N,4,TextLength(massTitle)>band?"Масса металла по|элементам конструкций, кг":massTitle,band);
    for(int j=0;j<N;j++){
     double span=22-2*CellInset;
     Text(107.5+15*j,19,CellWords(titles[j],span,15),span,false,true,15);
    }
    Text(MassEnd+12.5,15,"Общая|масса, кг",25-2*CellInset,cellHeight:30);
    for(int c=0;c<changes;c++)Text(MassEnd+25+(c+.5)*RevisionWidth,15,"Изм. "+(c+1),rev);
    Text(sheetWidth-15,15,"Площадь|окрашиваемой|поверхности, м2",col,cellHeight:30);
    int top=34;
    for(int i=start;i<stop;i++){
     var r=rows[i];int mid=top+r.h/2;
     if(r.std!=""||r.left=="Всего профиля:")GridLine(30,top,30,top+r.h);
     for(int j=0;j<2;j++){
      Func<Row,string> key=z=>j==0?z.std:z.mat;
      if(key(r)==""||(i>start&&key(rows[i-1])==key(r)))continue;
      int e=i+1;while(e<stop&&key(rows[e])==key(r))e++;
      double center=j==1?8:r.std==std[0]?16:r.std==std[5]?24:12;
      double height=heights[e]-heights[i];
      string block=key(r);
      if(j==0)block=CellWords(block,col,height);
      else if(block.Contains("|")){
       int split=block.IndexOf('|');
       block=block.Substring(0,split+1)+CellWords(block.Substring(split+1),col,height-LinePitch);
      }
      center=Math.Min(height/2,Math.Max(center,CellInset+block.Split('|').Length*LinePitch/2));
      Text(15+30*j,top+center,block,col,cellHeight:2*center);
     }
     Text(CellInset,mid,r.left,(r.left=="Всего профиля:"?30:60)-2*CellInset,true,cellHeight:r.h);
     string label=r.label;double lx=60+CellInset;
     double left=61.375;
     bool bent=label.StartsWith("Гн. L ")||label.StartsWith("Гн. □ ");
     if(bent){left=68;label=label.Substring(4);}
     if(label.Length>2&&label[1]==' '&&"ICLTO□".Contains(label[0])){
      char symbol=label[0];double right=left+1.25,upper=mid-1,lower=mid+1.25;
      if(symbol=='□'){
       Line(left,mid-.9375,left+2,mid-.9375);Line(left,mid+1.0625,left+2,mid+1.0625);
       foreach(double u in new[]{left,left+2})Line(u,mid-.9375,u,mid+1.0625);
      }else if(symbol=='O'){
       for(int a=0;a<24;a++){
        double t=a*Math.PI/12,u=(a+1)*Math.PI/12;
        Line(left+1+Math.Cos(t),mid+Math.Sin(t),left+1+Math.Cos(u),mid+Math.Sin(u));
       }
      }else{
       if(symbol!='T')Line(left,lower,right,lower);
       if(symbol!='L')Line(left,upper,right,upper);
       double u=symbol=='I'||symbol=='T'?left+.625:left;Line(u,upper,u,lower);
      }
      lx=left+(symbol=='□'||symbol=='O'?3:2.625);label=label.Substring(2);
     }
     double available=90-CellInset-lx;
     if(!label.Contains("|")&&label.Length>1&&TextLength(label)>available){
      int cut=Enumerable.Range(1,label.Length-1).Where(k=>"*-xх".Contains(label[k-1])&&k>1).OrderBy(k=>Math.Max(TextLength(label.Substring(0,k)),TextLength(label.Substring(k)))).FirstOrDefault();
      if(cut>0)label=label.Insert(cut,"|");
     }
     double prefixWidth=left-60-2*CellInset;
     double common=bent?Math.Min(CellFactor("Гн.",prefixWidth),CellFactor(label,available)):1;
     if(bent)Text(60+CellInset,mid,"Гн.",prefixWidth,true,maxFactor:common);
     Text(lx,mid,label,available,true,maxFactor:common);Text(95,mid,(i+1).ToString(),10-2*CellInset);
     for(int j=0;j<=N;j++)if(r.v[j]!=0)Text((edges[4+j]+edges[5+j])/2.0,mid,r.v[j].ToString("F2",CultureInfo.GetCultureInfo("ru-RU")),edges[5+j]-edges[4+j]-2*CellInset);
     for(int c=0;c<changes;c++)Text(MassEnd+25+(c+.5)*RevisionWidth,mid,CellWords(RevisionText(r,c),rev,r.h),rev);
     if(r.v[N+1]!=0)Text(sheetWidth-15,mid,r.v[N+1].ToString("F2",CultureInfo.GetCultureInfo("ru-RU")),col);
     top+=r.h;int from=i+1==stop||r.std==""||rows[i+1].std!=r.std?0:rows[i+1].mat!=r.mat?30:60;
     GridLine(from,top,sheetWidth,top);
    }
    start=stop;off+=sheetWidth+5;
   }
   Emit(0,"ENDSEC");
   if(!vector){
    Emit(0,"SECTION",2,"OBJECTS",0,"DICTIONARY",5,"50",100,"AcDbDictionary",3,"ACAD_GROUP",350,"51",3,"ACAD_MLINESTYLE",350,"52");
    foreach(string id in new[]{"51","52"})Emit(0,"DICTIONARY",5,id,330,"50",100,"AcDbDictionary");
    Emit(0,"ENDSEC");
   }
   Emit(0,"EOF");
  }
 }
}




































