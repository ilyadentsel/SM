using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
partial class FastSM {
 const int RevisionWidth=25;
 class RevisionProfile {
  public Item item;
  public decimal[] masses;
 }
 static string ProfileKey(string label,string steel){
  return label.Replace('х','x').Replace("|","")+"\t"+steel.Replace('С','C');
 }
 static string RevisionText(Row row,int index){
  if(row.history==null)return "";
  decimal current=index+1==row.history.Length?row.v[N]:row.history[index+1];
  decimal delta=ComparisonData.Rounded(current-row.history[index]);
  if(delta==0)return "";
  return delta.ToString("+0.00;-0.00",CultureInfo.GetCultureInfo("ru-RU"))+
   (row.source!=null&&current==0&&delta<0?" (Аннул.)":"");
 }
 static void SumHistory(Row target,decimal[] values){
  if(target.history==null)target.history=new decimal[values.Length];
  for(int i=0;i<values.Length;i++)target.history[i]+=values[i];
 }
 static Row MetalTotal(){return rows.Single(r=>r.left=="Всего масса металла:");}
 static int TrimEmptyRevisions(){
  var history=MetalTotal().history;
  if(history==null)return 0;
  int count=history.Length;
  while(count>0&&!rows.Any(r=>RevisionText(r,count-1)!="")){
   count--;
   // Keep the first baseline even when nothing is printed.
   if(count>0)foreach(var row in rows)if(row.history!=null)Array.Resize(ref row.history,count);
  }
  return count;
 }
 static void ApplyHistory(CompareSnapshot before,bool next=false){
  if(before==null)return;
  if(next&&before.numbered<1)throw new InvalidOperationException("Сначала подтвердите Изм. 1.");
  var items=new List<Item>(MetalTotal().parts);
  var old=before.profiles;
  if(old.Count==0){
   // Older snapshots only identify a profile and steel grade.
   old=new List<RevisionProfile>();
   foreach(var g in before.lines.GroupBy(l=>ProfileKey(l.profile,l.grade))){
    var matches=rows.Where(r=>r.source!=null&&ProfileKey(r.label,r.source.grade)==g.Key).ToList();
    if(matches.Count>1)throw new InvalidDataException("Старая СМ не различает ГОСТ для "+g.First().profile);
    var first=g.First();
    var similar=items.FirstOrDefault(i=>i.label==first.profile);
    var material=items.FirstOrDefault(i=>i.grade.Replace('С','C')==first.grade);
    var item=matches.Count==1?matches[0].source:new Item{label=first.profile,grade=material==null?first.grade:material.grade,
     material=material==null?first.grade:material.material,group=similar==null?"Профили из|предыдущей СМ":similar.group,
     rank=similar==null?99:similar.rank,min=similar==null?3:similar.min};
    old.Add(new RevisionProfile{item=item,masses=new[]{g.Sum(l=>l.kg)}});
   }
  }
  var previous=old.ToDictionary(p=>Tuple.Create(p.item.group,p.item.material,p.item.label));
  // The last saved mass is the current drawing, not a new numbered revision.
  // Only an explicit new revision freezes that mass as the next baseline.
  int bases=Math.Max(1,before.numbered);
  int count=bases+(next?1:0);
  Func<decimal[],decimal[]> baselines=values=>{
   var selected=new decimal[count];
   Array.Copy(values,selected,bases);
   if(next)selected[bases]=values.Last();
   return selected;
  };
  foreach(var entry in old){
   if(!baselines(entry.masses).Any(kg=>kg!=0))continue;
   var ghost=entry.item.CopyToColumn(-1);ghost.kg=ghost.area=0;items.Add(ghost);
  }
  Build(items);
  var total=MetalTotal();
  var steels=rows.SkipWhile(r=>r!=total).Skip(2).ToDictionary(r=>r.left);
  var group=new decimal[count];var materialSum=new decimal[count];string steel=null;
  foreach(var row in rows){
   if(row==total)break;
   if(row.source!=null){
    RevisionProfile prior;
    row.history=previous.TryGetValue(Tuple.Create(row.std,row.mat,row.label),out prior)?baselines(prior.masses):new decimal[count];
    steel=row.source.grade;
    SumHistory(steels[steel],row.history);
    for(int i=0;i<count;i++){materialSum[i]+=row.history[i];group[i]+=row.history[i];}
   }else if(row.label=="Итого:"){row.history=materialSum;materialSum=new decimal[count];}
   else if(row.left=="Всего профиля:"){row.history=group;SumHistory(total,group);group=new decimal[count];}
  }
  if(before.totals!=null)total.history=baselines(before.totals);
  else if(before.printedMass.HasValue)total.history[count-1]=before.printedMass.Value;
 }
 static void WriteHistory(BinaryWriter w){
  var total=MetalTotal();
  var prior=total.history??new decimal[0];
  w.Write(prior.Length+1);foreach(var kg in prior)w.Write(kg);w.Write(total.v[N]);
  var list=rows.Where(r=>r.source!=null).ToList();w.Write(list.Count);
  foreach(var r in list){
   w.Write(r.std);w.Write(r.mat);w.Write(r.label);w.Write(r.source.grade);w.Write(r.source.rank);w.Write(r.source.min);
   if(r.history!=null)foreach(var kg in r.history)w.Write(kg);
   w.Write(r.v[N]);
  }
 }
 static void ReadHistory(BinaryReader reader,CompareSnapshot snapshot){
  int count=reader.ReadInt32();
  if(count<1||count>reader.BaseStream.Length/16)throw new InvalidDataException("Ошибка истории изменений СМ.");
  Func<decimal[]> read=()=>Enumerable.Range(0,count).Select(i=>reader.ReadDecimal()).ToArray();
  snapshot.totals=read();
  int size=reader.ReadInt32();
  if(size<1)throw new InvalidDataException("Не найдены строки СМ.");
  for(int i=0;i<size;i++){
   var item=new Item{group=reader.ReadString(),material=reader.ReadString(),label=reader.ReadString(),grade=reader.ReadString(),rank=reader.ReadInt32(),min=reader.ReadInt32()};
   snapshot.profiles.Add(new RevisionProfile{item=item,masses=read()});
  }
  if(snapshot.totals.Last()!=snapshot.profiles.Sum(p=>p.masses.Last()))throw new InvalidDataException("Итог СМ не совпадает с историей.");
 }
}
