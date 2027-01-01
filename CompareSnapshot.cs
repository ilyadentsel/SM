using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
partial class FastSM {
 sealed class CompareLine {
  public string profile,grade,mark;
  public int category;
  public decimal kg;
 }
 sealed class CompareSnapshot {
  public decimal? printedMass;public decimal[] totals;public List<RevisionProfile> profiles=new List<RevisionProfile>();
  public Dictionary<int,string> names=new Dictionary<int,string>();
  public List<CompareLine> lines=new List<CompareLine>();
  public bool legacy,member=byMembership;
  public int limit=minLines;
  public string warning;
  public void Append(Result r,int mask){
   var numbers=r.slots.ToDictionary(p=>p.Value,p=>p.Key);
   foreach(var p in numbers)if(mask==0||(mask&Bit(p.Value))!=0)names[p.Value]=r.headers[p.Key].Replace('|',' ');
   foreach(var g in r.items.GroupBy(i=>new{category=i.col<0?0:numbers[i.col],i.label,i.grade,i.prefix})){
    int id=g.Key.category;
    if(mask!=0&&(mask&(id==0?16384:Bit(id)))==0)continue;
    lines.Add(new CompareLine{category=id,profile=g.Key.label.Replace('х','x').Replace("|",""),grade=g.Key.grade.Replace('С','C'),mark=g.Key.prefix??"",kg=g.Sum(i=>i.kg)});
   }
  }
  public void Verify(){
   if(Math.Abs(lines.Sum(l=>l.kg)-rows.Single(r=>r.left=="Всего масса металла:").v[N])>.000001m)
    throw new InvalidDataException("Сумма сравнения не совпадает с итогом СМ.");
  }
  public static string Identity(string path){
   using(var hash=SHA256.Create())using(var stream=File.OpenRead(path))
    return Path.GetFileName(path).ToUpperInvariant()+Convert.ToBase64String(hash.ComputeHash(stream))+
     (path.EndsWith("_T.dxf",StringComparison.OrdinalIgnoreCase)?Convert.ToBase64String(hash.ComputeHash(File.ReadAllBytes(Path.ChangeExtension(path,".stages")))):"");
  }
  public bool showChanges,collapsed;
  public int numbered;
  // Old FastSM3 files could publish an empty column. Keep the current
  // drawing as the comparison source, but release unused trailing numbers.
  void ReleaseEmptyNumbers(){
   int original=numbered;
   while(numbered>0){
    int i=numbered-1;
    Func<RevisionProfile,decimal> delta=p=>p.masses.Last()-p.masses[i];
    if(ComparisonData.Rounded(totals.Last()-totals[i])!=0||
       profiles.Any(p=>ComparisonData.Rounded(delta(p))!=0)||
       profiles.GroupBy(p=>new{p.item.group,p.item.material}).Any(g=>ComparisonData.Rounded(g.Sum(delta))!=0)||
       profiles.GroupBy(p=>p.item.group).Any(g=>ComparisonData.Rounded(g.Sum(delta))!=0)||
       profiles.GroupBy(p=>p.item.grade).Any(g=>ComparisonData.Rounded(g.Sum(delta))!=0))break;
    numbered--;
   }
   if(numbered==original)return;
   showChanges&=numbered>0;
   warning=original==numbered+1?"Пустой столбец «Изм. "+original+"» будет удалён. Номер освободится.":
    "Пустые столбцы изменений в конце таблицы будут удалены.";
  }
  static int VisibleColumns(string path){
   using(var reader=File.OpenText(path)){
    const string prefix="FastSM.Revisions=";
    if(reader.ReadLine()!="999")return 0;
    string header=reader.ReadLine();int count;
    if(header==null||!header.StartsWith(prefix,StringComparison.Ordinal))return 0;
    if(!int.TryParse(header.Substring(prefix.Length),out count)||count<0)throw new InvalidDataException("Проверьте номера изменений СМ.");
    return count;
   }
  }
  public void DrawUpdate(string file,List<Row> plain,bool visible){
   int available=TrimEmptyRevisions();
   numbered=Math.Min(numbered,available);
   visible&=available>0;
   var complete=rows;
   try{
    if(!visible)rows=plain;
    Draw(file,!visible&&complete.Any(r=>r.history!=null));
   }finally{rows=complete;}
   Save(file);
  }
  public void Save(string path){
   int visible=VisibleColumns(path);
   if(visible>0)numbered=visible;
   showChanges=visible>0;
   using(var data=new MemoryStream())using(var w=new BinaryWriter(data)){
    w.Write("FastSM3");w.Write(Identity(path));w.Write(member);w.Write(limit);
    w.Write(names.Count);foreach(var p in names){w.Write(p.Key);w.Write(p.Value);}
    w.Write(lines.Count);foreach(var l in lines){w.Write(l.category);w.Write(l.profile);w.Write(l.grade);w.Write(l.mark);w.Write(l.kg);}
    WriteHistory(w);w.Write(numbered);w.Flush();var payload=data.ToArray();
    using(var hash=SHA256.Create())using(var file=new FileStream(Path.ChangeExtension(path,".fsm"),FileMode.CreateNew,FileAccess.Write)){
     file.Write(hash.ComputeHash(payload),0,32);file.Write(payload,0,payload.Length);
    }
   }
  }
  public static CompareSnapshot Load(string path,string identity,Dictionary<int,string> labels){
   string file=Path.ChangeExtension(path,".fsm");
   if(!File.Exists(file)){
    using(var header=File.OpenText(path)){
     if(header.ReadLine()=="999"&&(header.ReadLine()??"").StartsWith("FastSM.Revisions=",StringComparison.Ordinal))
      throw new InvalidDataException("Для сохранения столбцов изменений восстановите файл "+file);
    }
    return ReadLegacySnapshot(path,labels);
   }
   var s=new CompareSnapshot();
   using(var stream=File.OpenRead(file))using(var r=new BinaryReader(stream))using(var hash=SHA256.Create()){
    if(!r.ReadBytes(32).SequenceEqual(hash.ComputeHash(stream)))throw new InvalidDataException("Повреждена история СМ.");
    stream.Position=32;
    string format=r.ReadString();if((format!="FastSM1"&&format!="FastSM2"&&format!="FastSM3")||r.ReadString()!=identity)throw new InvalidDataException("История СМ не соответствует таблице или стадиям.");
    s.member=r.ReadBoolean();s.limit=r.ReadInt32();
    int count=r.ReadInt32();for(int i=0;i<count;i++)s.names.Add(r.ReadInt32(),r.ReadString());
    count=r.ReadInt32();for(int i=0;i<count;i++)s.lines.Add(new CompareLine{category=r.ReadInt32(),profile=r.ReadString(),grade=r.ReadString(),mark=r.ReadString(),kg=r.ReadDecimal()});
    if(format!="FastSM1"){
     ReadHistory(r,s);
     int visible=VisibleColumns(path);
     s.showChanges=visible>0;
     if(format=="FastSM3"){
      s.numbered=r.ReadInt32();
      if(s.numbered<0||(visible>0&&visible!=s.numbered)||
         (s.numbered==0?s.totals.Length>2:s.numbered!=s.totals.Length-1))
       throw new InvalidDataException("Номера изменений не совпадают с историей СМ.");
      s.ReleaseEmptyNumbers();
     }else{
      // Old versions recorded every refresh, including those without columns.
      s.numbered=s.showChanges?1:0;
      s.collapsed=visible>1;
     }
    }
    if(stream.Position!=stream.Length||s.lines.Count==0)throw new InvalidDataException("Неполная история СМ.");
   }
   return s;
  }
 }
}
