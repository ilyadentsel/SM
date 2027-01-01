using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Tekla.Structures.Model;
partial class FastSM {
 static HashSet<int> elementPhases=new HashSet<int>();
 static Dictionary<int,int> selectedTree;
 static Dictionary<int,int> ReadTree(string path,int anchor){
  string full=Full(path);
  if(!full.EndsWith("_T.dxf",StringComparison.OrdinalIgnoreCase))
   return new Dictionary<int,int>{{anchor,SavedGroups(full)}};
  string file=Path.ChangeExtension(full,".stages");
  if(!File.Exists(file))throw new IOException("Отсутствует список стадий "+file);
  var tree=new Dictionary<int,int>();
  foreach(var line in File.ReadAllLines(file)){
   var fields=line.Split('=');
   int phase,mask;
   if(fields.Length!=2||!int.TryParse(fields[0],out phase)||!int.TryParse(fields[1],out mask)||mask<0||mask>32767||tree.ContainsKey(phase))
    throw new IOException("Проверьте список стадий "+file);
   tree.Add(phase,mask);
  }
  if(tree.Count<1)throw new IOException("Неполный список стадий "+file);
  return tree;
 }
 static string TreeBase(string folder,int anchor,bool auto,Dictionary<int,int> tree){
  if(tree.Count==1&&tree.ContainsKey(anchor))return NewBase(folder,anchor,auto,tree[anchor]);
  string name=NewBase(folder,anchor,auto)+"_T";
  File.WriteAllLines(name+".stages",tree.OrderBy(p=>p.Key).Select(p=>p.Key+"="+p.Value));
  return name;
 }
 static decimal MergeStages(Dictionary<int,int> tree,Func<int,Result> get,CompareSnapshot snapshot=null){
  var all=new List<Item>();Result first=null;int union=0;
  foreach(var pair in tree.OrderBy(z=>z.Key)){
   Result r=get(pair.Key);
   if(first==null)first=r;
   if(!first.headers.SequenceEqual(r.headers)||!first.slots.OrderBy(z=>z.Key).SequenceEqual(r.slots.OrderBy(z=>z.Key)))
    throw new Exception("Изменились группы проекта. Перечитайте модель.");
   if(r.blocked!=0)throw new Exception("Стадия "+pair.Key+" — проверьте категории сборок.");
   if(snapshot!=null)snapshot.Append(r,pair.Value);
   if(tree.Count==1)return Compose(r,pair.Value);
   int mask=pair.Value;
   var bits=r.slots.ToDictionary(p=>p.Value,p=>Bit(p.Key));
   int known=bits.Values.Sum();
   if((mask&16383&~known)!=0)throw new Exception("Стадия "+pair.Key+" — отсутствует группа проекта.");
   union|=mask==0?known|16384:mask;
   all.AddRange(r.items.Where(i=>mask==0||(mask&(i.col<0?16384:bits[i.col]))!=0));
  }
  if(first==null||all.Count==0)throw new Exception("В выбранных группах нет деталей.");
  return Compose(new Result{headers=first.headers,edges=first.edges,slots=first.slots,items=all},union);
 }
 static Result PhaseResult(Model m,int number,bool auto,Dictionary<int,int> slots,Dictionary<int,string> labels,List<string[]> parts){
  if(parts.Count==0)throw new Exception("Нет деталей стадии "+number);
  var edits=new LocalEdits(m,number).Load(parts);
  return Calculate(slots,labels,parts,auto,edits);
 }
 static void ComposeTree(Model m,int anchor,Dictionary<int,int> tree,bool auto,CompareSnapshot snapshot=null){
  var extra=new HashSet<int>(tree.Keys.Where(n=>n!=anchor&&!checkedStages.ContainsKey(n)));
  var labels=readyResult.slots.ToDictionary(p=>p.Key,p=>readyResult.headers[p.Value].Replace("|"," "));
  var lookup=extra.Count==0?null:Dump(0,extra).ToLookup(v=>int.Parse(v[0]));
  MergeStages(tree,n=>n==anchor?readyResult:checkedStages.ContainsKey(n)?checkedStages[n]:PhaseResult(m,n,auto,readyResult.slots,labels,lookup[n].ToList()),snapshot);
 }
}


