using System;
using System.Collections.Generic;
using System.Linq;
using Tekla.Structures.Model;
using Tekla.Structures.Model.History;
partial class FastSM {
 // Window-local snapshots only. No history cursors are created or advanced.
 sealed class StageReader {
  readonly Dictionary<int,List<string[]>> rowsByPhase=new Dictionary<int,List<string[]>>();
  readonly HashSet<int> complete=new HashSet<int>();
  string version;
  public int reused;
  public bool fullHit;
  public static string Version(Model model,Dictionary<int,string> labels){
   try{
    var s=ModelHistory.GetCurrentModificationStamp();
    if(s.LocalStamp<0||s.ServerStamp<0||(s.LocalStamp==0&&s.ServerStamp==0))return null;
    return model.GetInfo().ModelPath+"|"+s.Guid+"|"+s.LocalStamp+"|"+s.ServerStamp+"|"+
     string.Join("|",labels.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value));
   }catch(Exception){return null;}
  }
  public Dictionary<int,List<string[]>> Read(HashSet<int> wanted,bool rounds,bool force,
    Func<string> stamp,Action reset,Func<HashSet<int>,bool,List<string[]>> fetch){
   string before=stamp();
   if(force||before==null||before!=version){
    rowsByPhase.Clear();complete.Clear();reset();
   }
   version=null;
   var missing=new HashSet<int>(wanted.Where(n=>!rowsByPhase.ContainsKey(n)||(rounds&&!complete.Contains(n))));
   reused=wanted.Count-missing.Count;fullHit=missing.Count==0;
   if(!fullHit){
    var fresh=fetch(missing,!rounds);
    foreach(int n in missing){rowsByPhase[n]=new List<string[]>();if(rounds)complete.Add(n);else complete.Remove(n);}
    foreach(var row in fresh)rowsByPhase[int.Parse(row[0])].Add(row);
   }
   string after=stamp();
   if(before!=null&&after!=null&&before!=after)
    throw new Exception("Модель изменилась во время загрузки. Нажмите «Перечитать».");
   if(before!=null&&before==after)version=after;
   var result=new Dictionary<int,List<string[]>>();
   foreach(int n in wanted){
    var list=rowsByPhase[n];
    if(!rounds&&complete.Contains(n))list=list.Where(r=>!RoundProfile(r[1])).ToList();
    if(list.Count>0)result.Add(n,list);
   }
   return result;
  }
 }
}
