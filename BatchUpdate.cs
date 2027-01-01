using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tekla.Structures.Model;
using D=Tekla.Structures.Drawing;
using Point=Tekla.Structures.Geometry3d.Point;
partial class FastSM {
 static bool batchUpdate,automaticMode;
 static bool HasRounds(string file){return Regex.IsMatch(Path.GetFileName(Full(file)),@"_R(?=_|[.])",RegexOptions.IgnoreCase);}
 static string NewBase(string folder,int phase,bool automatic,int mask=0){
  return Path.Combine(folder,"S"+phase+"_"+Guid.NewGuid().ToString("N").Substring(0,8)+(automatic?"_A":"_M")+(includeRounds?"_R":"")+(mask==0?"":"_G"+mask.ToString("X4")));
 }
 class TableJob{
  public D.DwgObject obj;
  public int phase;
  public Dictionary<int,int> tree;
  public bool auto;
  public Point p;
  public double left,top,w,h,oldW,oldH;
  public string original,file;
 }
 static Match TableIdentity(string path){return Regex.Match(Path.GetFileName(path),@"^S(\d+)_[a-f0-9]{8}(?:_([AM]))?(?:_R)?(?:_G[0-7][a-f0-9]{3}|_T)?[.]dxf$",RegexOptions.IgnoreCase);}
 static List<TableJob> FindTables(D.Drawing d,string folder,bool fallback,out int legacy,D.DwgObject selected=null){
  var en=selected==null?d.GetSheet().GetAllObjects(typeof(D.DwgObject)):null;
  var jobs=new List<TableJob>();legacy=0;
  bool single=selected!=null;
  while(single||(en!=null&&en.MoveNext())){
   single=false;
   var obj=selected??(en.Current as D.DwgObject);
   if(obj==null||string.IsNullOrEmpty(obj.FileName)||!obj.FileName.EndsWith(".dxf",StringComparison.OrdinalIgnoreCase))continue;
   string path;
   try{path=Full(obj.FileName);}catch(IOException){
    if(string.Equals(Path.GetFileName(Path.GetDirectoryName(obj.FileName)),"FastSM",StringComparison.OrdinalIgnoreCase))throw;
    continue;
   }
   if(!string.Equals(Path.GetDirectoryName(path),Full(folder),StringComparison.OrdinalIgnoreCase))continue;
   var match=TableIdentity(path);
   if(!match.Success)continue;
   int phase=int.Parse(match.Groups[1].Value);string mode=match.Groups[2].Value.ToUpperInvariant();
   if(mode=="")legacy++;
   ValidateTable(obj,phase,folder);
   var p=obj.InsertionPoint;
   jobs.Add(new TableJob{obj=obj,tree=ReadTree(path,phase),original=obj.FileName,p=new Point(p.X,p.Y,p.Z),phase=phase,auto=mode==""?fallback:mode=="A",
    left=p.X+obj.Size.Width*.025,top=p.Y+obj.Size.Height*.975,oldW=obj.Size.Width/1.05,oldH=obj.Size.Height/1.05});
  }
  return jobs;
 }
 static string UpdateAll(D.Drawing d,Model m,string folder,bool fallback,ILookup<int,string[]> shared=null,Dictionary<Tuple<int,bool,bool>,Result> prepared=null,D.DwgObject selected=null){
  if(prepared==null)prepared=new Dictionary<Tuple<int,bool,bool>,Result>();
  int legacy,blank=0,conflicts=0;
  var jobs=FindTables(d,folder,fallback,out legacy,selected);
  if(selected!=null&&jobs.Count==0)throw new Exception("Выберите связанную таблицу FastSM текущей модели.");
  if(jobs.Count==0)throw new Exception("На листе нет связанных спецификаций FastSM текущей модели.");
  var phases=new HashSet<int>(jobs.SelectMany(j=>j.tree.Keys));
  var slots=Slots(m);var labels=DisplayNames(slots);
  var path=selected==null?null:Full(jobs[0].original);
  string identity=path==null?null:CompareSnapshot.Identity(path);
  var before=path==null?null:CompareSnapshot.Load(path,identity,labels);
  bool oldMember=byMembership;int oldLimit=minLines;
  try{
  if(before!=null&&!before.legacy){byMembership=before.member;minLines=before.limit;}
  extended=true;var data=shared??Dump(0,phases).ToLookup(v=>int.Parse(v[0]));

  var headers=titles;var edges=FastSM.x;
  foreach(var group in jobs.GroupBy(j=>new{j.phase,j.auto,j.original,rounds=HasRounds(j.original),key=string.Join(",",j.tree.OrderBy(p=>p.Key).Select(p=>p.Key+"="+p.Value))})){
   int phase=group.Key.phase;
   var tree=group.First().tree;
   bool previous=includeRounds;includeRounds=group.Key.rounds;
   try{
    var snapshot=new CompareSnapshot();
    var pending=new List<UpdateReview>();
    foreach(int n in tree.Keys.OrderBy(id=>id)){
     var key=Tuple.Create(n,group.Key.auto,includeRounds);
     Result result;
     if(!prepared.TryGetValue(key,out result)||!result.headers.SequenceEqual(headers)||!result.slots.OrderBy(z=>z.Key).SequenceEqual(slots.OrderBy(z=>z.Key))){
      var parts=data[n].ToList();
      result=PhaseResult(m,n,group.Key.auto,slots,labels,parts);
      if(selected!=null&&result.blank>0){
       var review=new UpdateReview(n,group.Key.auto,parts,result,new LocalEdits(m,n));
       int unused;
       if(!Choose(m,new D.DrawingHandler(),out unused,review))return null;
       CheckSheet(new D.DrawingHandler(),d);
       result=review.result;
       pending.Add(review);
      }
      result.details=null;result.totals=null;
      prepared[key]=result;
     }
     blank+=result.blank;conflicts+=result.conflicts;
    }
    MergeStages(tree,n=>prepared[Tuple.Create(n,group.Key.auto,includeRounds)],snapshot);
    snapshot.Verify();
    var plain=new List<Row>(rows);
    if(selected==null){
     var sourcePath=Full(group.Key.original);
     before=CompareSnapshot.Load(sourcePath,CompareSnapshot.Identity(sourcePath),labels);
     if(before==null)throw new InvalidDataException("Не удалось восстановить историю СМ. Обновите таблицу отдельно.");
    }
    snapshot.numbered=before==null?0:before.numbered;
    snapshot.showChanges=before!=null&&before.showChanges;
    ApplyHistory(before);snapshot.Verify();
    if(selected!=null){
     string caption="Лист "+d.Mark+"   •   Стадии "+string.Join(", ",tree.Keys.OrderBy(n=>n))+
      "   •   "+(group.Key.auto?"Авто":"Вручную")+(includeRounds?"   •   С круглыми профилями":"   •   Без D и PD");
     snapshot.warning=(legacy>0?"Старый DXF без режима. Применён текущий режим. ":"")+
      (blank>0?"Без категории "+blank+". ":"")+(conflicts>0?"Расхождений "+conflicts+". Использованы ручные категории.":"");
     if(!ConfirmComparison(before,snapshot,caption,plain))return null;
     CheckSheet(new D.DrawingHandler(),d);
     if(!selected.Select()||!string.Equals(selected.FileName,jobs[0].original,StringComparison.OrdinalIgnoreCase)||CompareSnapshot.Identity(path)!=identity)
      throw new Exception("Таблица изменилась. Выберите её ещё раз.");
     foreach(var review in pending)review.Save();
    }
    string file=TreeBase(folder,phase,group.Key.auto,tree)+".dxf";snapshot.DrawUpdate(file,plain,snapshot.showChanges);
   var buf=new StringBuilder(1024);uint len=GetShortPathName(file,buf,1024);
   if(len==0||len>=1024||buf.ToString().Any(c=>c>127))throw new Exception("Нет короткого пути DXF");
   foreach(var j in group){
    j.file=buf.ToString();j.w=off-5;j.h=maxHeight;
   }
  }
   finally{includeRounds=previous;titles=headers;FastSM.x=edges;}
  }
  for(int i=0;i<jobs.Count;i++)for(int k=0;k<i;k++){
   var a=jobs[i];var b=jobs[k];
   if(a.left<b.left+b.w-.01&&b.left<a.left+a.w-.01&&a.top>b.top-b.h+.01&&b.top>a.top-a.h+.01)
    throw new Exception("После обновления таблицы стадий "+a.phase+" и "+b.phase+" перекроются.");
  }
  
  if(selected!=null){
   CheckSheet(new D.DrawingHandler(),d);
   if(!selected.Select()||!string.Equals(selected.FileName,jobs[0].original,StringComparison.OrdinalIgnoreCase))throw new Exception("Таблица изменилась. Выберите её ещё раз.");
  }
  var done=new Stack<TableJob>();
  try{
   foreach(var j in jobs){
    ReplaceTable(d,j.obj,j.phase,folder,j.file,j.w,j.h,false);done.Push(j);
   }
   if(!d.CommitChanges())throw new Exception("Ошибка записи чертежа.");
  }catch(Exception ex){
   bool ok=true;
   foreach(var j in done)try{
    j.obj.FileName=j.original;j.obj.Size=FramedSize(j.oldW,j.oldH);j.obj.InsertionPoint=j.p;
    ok&=j.obj.Modify();
   }catch{ok=false;}
   if(done.Count>0)ok&=d.CommitChanges();
   throw new Exception(ex.Message+(ok?"":" Закройте чертёж без сохранения."));
  }
  return "Обновлено таблиц "+jobs.Count+". Стадии "+string.Join(", ",phases.OrderBy(x=>x))+"."+
   (legacy>0?"\nДля старых таблиц ("+legacy+") применён "+(fallback?"автоматический":"ручной")+" режим.":"")+
   (blank+conflicts>0?"\nБез категории "+blank+", расхождений "+conflicts+".":"");
  }finally{byMembership=oldMember;minLines=oldLimit;}
 }
}





