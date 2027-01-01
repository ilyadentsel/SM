using TF=Tekla.Structures.Filtering;using System.Collections.Concurrent;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Tekla.Structures.Model;
using Tekla.Structures.Geometry3d;
partial class FastSM {
 static Model weldModel;
 static Dictionary<string,int> weldParents=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
 static readonly ConcurrentDictionary<string,Part> knownMain=new ConcurrentDictionary<string,Part>(StringComparer.OrdinalIgnoreCase);
 static readonly ConcurrentDictionary<string,int> topLevel=new ConcurrentDictionary<string,int>(StringComparer.OrdinalIgnoreCase);
 static void NoteWeldPart(Part p,System.Collections.Hashtable h){
  if(p is Beam&&Convert.ToInt32(h["PHASE"])==205&&Convert.ToString(h["ASSEMBLY_POS"]).Trim().StartsWith("НК-4",StringComparison.OrdinalIgnoreCase)&&
    NormalizeMark(Convert.ToString(h["ASSEMBLY_POS"]))=="НК-4"){
   postParts[p.Identifier.ID]=(Beam)p;postBounds=null;
  }
  var assembly=Convert.ToString(h["ASSEMBLY.GUID"]);
  if(assembly.Length>0&&p.Identifier.ID==Convert.ToInt32(h["ASSEMBLY.MAINPART.ID"])){
    int id=Convert.ToInt32(h["ASSEMBLY.ID"]);
    if(id>0&&Convert.ToInt32(h["ASSEMBLY.ASSEMBLY.ID"])<=0)topLevel[assembly]=id;
    knownMain[assembly]=p;
   }
 }
 static readonly ConcurrentDictionary<int,int> parentCategories=new ConcurrentDictionary<int,int>();
 static readonly ConcurrentDictionary<int,int> parentAssemblyIds=new ConcurrentDictionary<int,int>();
 static readonly Dictionary<int,string> postMarks=new Dictionary<int,string>();
 static readonly HashSet<string> ogParents=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 static void BeginWeldRead(Model m){
  batchSecondaryIds=null;weldModel=m;weldParents.Clear();knownMain.Clear();topLevel.Clear();ogParents.Clear();
  parentCategories.Clear();parentAssemblyIds.Clear();postMarks.Clear();postParts.Clear();postBounds=null;
 }
 static string Attribute(Part p,string key){string value="";p.GetReportProperty(key,ref value);return value??"";}
 static string Mark(Part p){return NormalizeMark(Attribute(p,"ASSEMBLY_POS"));}
 static string NormalizeMark(string value){return Regex.Replace(value.Trim().ToUpperInvariant(),@"-\d+\(\?\)$","");}
 static int ParentCategory(Part p,Dictionary<int,string> labels){
  int id,key=p.Identifier.ID;
  if(parentCategories.TryGetValue(key,out id))return id;
  if(int.TryParse(Attribute(p,"ASSEMBLY.MAINPART.USERDEFINED.cm_kat"),out id)&&labels.ContainsKey(id))return parentCategories[key]=id;
  if(Regex.IsMatch(Mark(p),@"^НК-?\d+$"))return parentCategories[key]=Categories.Match(labels,"Надколонники");
  return parentCategories[key]=0;
 }
 static bool SurfaceAt(Solid solid,Point p,Vector axis){
  var line=solid.Intersect(p-axis*2.0,p+axis*2.0);
  return line.Cast<Point>().Any(q=>Distance.PointToPoint(q,p)<.05);
 }
 // Phase 205: check the four wall midpoints at a PK50x5 end, not just bounding boxes.
 static bool TouchesEnd(Beam tube,Beam post,Solid a){
  var cs=tube.GetCoordinateSystem();var axis=cs.AxisX.GetNormal();
  var across=cs.AxisY.GetNormal();var up=Vector.Cross(axis,across).GetNormal();
  if(Math.Abs(Vector.Dot(axis,post.GetCoordinateSystem().AxisX.GetNormal()))>.001)return false;
  var b=post.GetSolid();
  foreach(Point end in new[]{tube.StartPoint,tube.EndPoint}){
   bool hit=true;
   foreach(var v in new[]{across,up})foreach(int sign in new[]{-1,1}){
    Point p=end+v*(22.5*sign);
    if(!hit||!SurfaceAt(a,p,axis)||!SurfaceAt(b,p,axis)){hit=false;break;}
   }
   if(hit)return true;
  }
  return false;
 }

 sealed class BoundPost {
  public Beam beam; public Point min,max;
  public bool Near(Point p){
   const double margin=26;
   return p.X>=min.X-margin&&p.X<=max.X+margin&&p.Y>=min.Y-margin&&p.Y<=max.Y+margin&&p.Z>=min.Z-margin&&p.Z<=max.Z+margin;
  }
 }
 static readonly Dictionary<int,Beam> postParts=new Dictionary<int,Beam>();
 static List<BoundPost> postBounds;
 static int IndexedContact(Beam tube,Dictionary<int,string> labels){
  if(postBounds==null){
   var bounds=new List<BoundPost>();
   foreach(var post in postParts.Values){
    if(!post.Select())throw new Exception("Перечитайте модель. Не найден НК-4.");
    var shape=post.GetSolid();
    bounds.Add(new BoundPost{beam=post,min=shape.MinimumPoint,max=shape.MaximumPoint});
   }
   postBounds=bounds;
   Console.WriteLine("POSTS "+bounds.Count);
  }
  int result=0;Solid solid=null;
  foreach(var candidate in postBounds){
   if(!candidate.Near(tube.StartPoint)&&!candidate.Near(tube.EndPoint))continue;
   if(solid==null)solid=tube.GetSolid();
   if(!TouchesEnd(tube,candidate.beam,solid))continue;
   if(result!=0)return 0;
   result=ParentCategory(candidate.beam,labels);
   Console.WriteLine("Contact "+tube.Identifier.ID+" -> "+candidate.beam.Identifier.ID+" category "+result);
  }
  return result;
 }
 static int ContactParent(Beam tube,Dictionary<int,string> labels){
  // The filtered enumerator yields identifiers without profile or endpoints.
  if(tube==null)return 0;
  if(!tube.Select())throw new Exception("Не удалось прочитать геометрию Ог-1. Перечитайте модель.");
  if(!Regex.IsMatch(tube.Profile.ProfileString,@"^PK50X5(?:\.0)?(?:_|$)",RegexOptions.IgnoreCase))return 0;
  if(postParts.Count>0)return IndexedContact(tube,labels);
  var solid=tube.GetSolid();var margin=new Vector(1,1,1);
  var near=weldModel.GetModelObjectSelector().GetObjectsByBoundingBox(solid.MinimumPoint-margin,solid.MaximumPoint+margin);
  int found=0;
  while(near.MoveNext()){
   var post=near.Current as Beam;
   if(post==null||post.Identifier.ID==tube.Identifier.ID)continue;
   string postMark;
   if(!postMarks.TryGetValue(post.Identifier.ID,out postMark))postMarks[post.Identifier.ID]=postMark=Mark(post);
   if(postMark!="НК-4")continue;
   int phase=0;post.GetReportProperty("PHASE",ref phase);
   if(phase!=205||!TouchesEnd(tube,post,solid))continue;
   if(found!=0)return 0;
   found=ParentCategory(post,labels);
   Console.WriteLine("Contact "+tube.Identifier.ID+" -> "+post.Identifier.ID+" category "+found);
  }
  return found;
 }
 static bool NeedsContactCheck(string phase,string mark,string profiles){
  return phase=="205"&&Regex.IsMatch(mark.Trim(),@"^ОГ-?1(?:-\d+\(\?\))?$",RegexOptions.IgnoreCase)&&profiles.IndexOf("PK50X5",StringComparison.OrdinalIgnoreCase)>=0;
 }
 static void SaveParent(string guid,bool og,int value){
  if(og)ogParents.Add(guid);else ogParents.Remove(guid);
  weldParents[guid]=value;
 }
 // Workers only receive finished main parts. Geometry and cache publication stay on the caller.
 sealed class WeldPipeline : IDisposable {
  readonly BlockingCollection<string> queue=new BlockingCollection<string>(768);
  readonly ConcurrentDictionary<string,int> answers=new ConcurrentDictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  readonly System.Threading.Tasks.Task[] tasks;
  volatile bool stopping;
  public WeldPipeline(Dictionary<int,string> labels,int count){
   tasks=Enumerable.Range(0,count).Select(i=>System.Threading.Tasks.Task.Factory.StartNew(()=>{
    foreach(string id in queue.GetConsumingEnumerable()){
     if(stopping)break;
     try{
      Beam ignored;
      answers[id]=ReadWelds(id,false,labels,out ignored);
     }catch(Exception){break;} // Unresolved keys are retried in PrepareWelds.
    }
   },System.Threading.CancellationToken.None,System.Threading.Tasks.TaskCreationOptions.LongRunning,System.Threading.Tasks.TaskScheduler.Default)).ToArray();
  }
  public void Offer(Part part,string[] row){
   string id=row[18];Part main;
   if(!knownMain.TryGetValue(id,out main)||!ReferenceEquals(part,main)||weldParents.ContainsKey(id))return;
   if(row[0]=="205"&&row[20].Trim().StartsWith("ОГ",StringComparison.OrdinalIgnoreCase))return;
   queue.TryAdd(id);
  }
  public void Dispose(){
   stopping=true;queue.CompleteAdding();
   try{System.Threading.Tasks.Task.WaitAll(tasks);}
   finally{queue.Dispose();}
  }
  public void Publish(){
   Console.WriteLine("OVERLAP "+answers.Count);
   foreach(var pair in answers)SaveParent(pair.Key,false,pair.Value);
  }
 }
 // Only top-level main parts use the fast negative check. Nested assemblies and
 // geometry-dependent contacts still require the complete per-part inspection.
 // Empirical break-even. Count only outstanding direct checks.
 const int WeldIndexThreshold=9000;
 static bool DirectWeldCandidate(AssemblyInput g){
  Part main;
  return knownMain.TryGetValue(g.key,out main)&&main.Identifier.ID>0&&topLevel.ContainsKey(g.key)&&!NeedsContactCheck(g.phase,g.mark,g.profiles);
 }
 static HashSet<int> batchSecondaryIds;
 static HashSet<int> FindSecondaryIds(){
  var scanTimer=System.Diagnostics.Stopwatch.StartNew();
  var filter=new TF.BinaryFilterExpressionCollection();
  filter.Add(new TF.BinaryFilterExpressionItem(new TF.BinaryFilterExpression(new TF.Categories.ObjectFilterExpressions.Type(),TF.NumericOperatorType.IS_EQUAL,new TF.NumericConstantFilterExpression(Tekla.Structures.TeklaStructuresDatabaseTypeEnum.WELDING)),TF.BinaryFilterOperatorType.BOOLEAN_AND));
  filter.Add(new TF.BinaryFilterExpressionItem(new TF.BinaryFilterExpression(new TF.Categories.TemplateFilterExpressions.CustomNumber("SECONDARY.MAIN_PART"),TF.NumericOperatorType.IS_EQUAL,new TF.NumericConstantFilterExpression(1))));
  var links=weldModel.GetModelObjectSelector().GetObjectsByFilter(filter);
  var ids=new HashSet<int>();
  int count=0;
  while(links.MoveNext()){
   var weld=links.Current as BaseWeld;
   if(weld==null)return null;
   count++;
   if(!weld.ShopWeld)continue;
   var part=weld.SecondaryObject as Part;
   if(part==null||part.Identifier.ID<=0)return null;
   ids.Add(part.Identifier.ID);
  }
  if(count==0||count!=links.GetSize())return null;

  Console.WriteLine("LINKS "+count+" "+scanTimer.Elapsed);
  return ids;
 }
 static void IndexSecondaryMains(AssemblyInput[] eligible){
  var timer=System.Diagnostics.Stopwatch.StartNew();
  var ids=batchSecondaryIds??FindSecondaryIds();
  if(ids==null)return;

  // Publish only after the entire result is validated.
  var absent=eligible.Where(g=>!ids.Contains(knownMain[g.key].Identifier.ID)).ToArray();
  int cleared=absent.Length;
  foreach(var g in absent)SaveParent(g.key,false,0);
  Console.WriteLine("INDEX shop parts "+ids.Count+" cleared "+cleared+" "+timer.Elapsed);
 }
 static Action<int,int> weldProgress;
 static void PrepareWelds(List<AssemblyInput> inputs,Dictionary<int,string> labels){
  if(weldModel==null)return;
  // Finish all reads for a block before publishing. The geometry API stays on the UI thread.
  var pending=inputs.Where(g=>g.assigned==null&&!weldParents.ContainsKey(g.key)).ToArray();
  if(byMembership){
   int skipped=0;
   // Only the rule inputs are shared. Each assembly retains its own contacts and edits.
   var decisions=new Dictionary<Tuple<string,string,string,string,string,int>,Tuple<string,string,string,bool>>();
   foreach(var g in pending){
    Part main;
    if(!knownMain.TryGetValue(g.key,out main)||!topLevel.ContainsKey(g.key))continue;
    var rule=Tuple.Create(g.phase,g.name,g.mark,g.manual,g.profiles,g.count);
    Tuple<string,string,string,bool> decision;
    string status,hint,id;bool review;
    if(!decisions.TryGetValue(rule,out decision)){
     id=Categories.DecideWithReview(g.phase,g.name,g.mark,g.manual,labels,out hint,out status,g.profiles,g.count,0,out review);
     decisions.Add(rule,Tuple.Create(id,hint,status,review));
    }else{
     id=decision.Item1;hint=decision.Item2;status=decision.Item3;review=decision.Item4;
    }
    if(review||(status!="Авто"&&status!="Вручную")||string.IsNullOrWhiteSpace(hint))continue;
    bool og=NeedsContactCheck(g.phase,g.mark,g.profiles);
    int contact=og?ContactParent(main as Beam,labels):0;
    SaveParent(g.key,og,contact);
    if(contact==0){g.assigned=id;g.suggestion=hint;g.status=status;}
    skipped++;
   }
   pending=pending.Where(g=>!weldParents.ContainsKey(g.key)).ToArray();
   Console.WriteLine("MEMBERS "+skipped+" remaining "+pending.Length);
  }
  if(pending.Length<128||Environment.ProcessorCount<2)return;
  bool previous=ModelObjectEnumerator.AutoFetch;
  try{
  ModelObjectEnumerator.AutoFetch=true;
  if(!byMembership&&pending.Length>=WeldIndexThreshold){
   var eligible=pending.Where(DirectWeldCandidate).ToArray();
   if(eligible.Length>=WeldIndexThreshold){
    try{IndexSecondaryMains(eligible);}
    catch(Exception ex){
     if(ex is OperationCanceledException||ex is OutOfMemoryException)throw;
     Console.WriteLine("Index error "+ex.Message);
    }
    pending=pending.Where(g=>!weldParents.ContainsKey(g.key)).ToArray();
   }
  }
  Console.WriteLine("DIRECT "+pending.Length);
  const int block=1024;
  var options=new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=Math.Min(12,Environment.ProcessorCount)};
  for(int start=0;start<pending.Length;start+=block){
   int count=Math.Min(block,pending.Length-start);
   var values=new int[count];var og=new bool[count];var contacts=new Beam[count];
   Action<int> resolve=i=>{
    var g=pending[start+i];
    og[i]=NeedsContactCheck(g.phase,g.mark,g.profiles);
    values[i]=ReadWelds(g.key,og[i],labels,out contacts[i]);
   };
   try{System.Threading.Tasks.Parallel.For(0,count,options,resolve);}
   catch(AggregateException){
    // No incomplete block is visible. The normal serial path handles any remaining assemblies.
    parentCategories.Clear();parentAssemblyIds.Clear();return;
   }
   for(int i=0;i<count;i++){
    int value=contacts[i]==null?values[i]:ContactParent(contacts[i],labels);
    SaveParent(pending[start+i].key,og[i],value);
   }
   if(weldProgress!=null)weldProgress(start+count,pending.Length);
  }
  }finally{ModelObjectEnumerator.AutoFetch=previous;
  }
 }
 static int WeldParent(string guid,string phase,string mark,string profiles,Dictionary<int,string> labels){
  if(weldModel==null)return 0;
  bool og=NeedsContactCheck(phase,mark,profiles);
  int saved;if(weldParents.TryGetValue(guid,out saved)&&ogParents.Contains(guid)==og)return saved;
  Beam contact;
  int value=ReadWelds(guid,og,labels,out contact);
  if(contact!=null)value=ContactParent(contact,labels);
  SaveParent(guid,og,value);
  return value;
 }
 static int ReadWelds(string guid,bool og,Dictionary<int,string> labels,out Beam contact){
  contact=null;
  // Reuse the main part from this model read. Older environments may omit its GUID.
  Part main;
  int ownId=0;
  bool direct=knownMain.TryGetValue(guid,out main)&&!og&&topLevel.TryGetValue(guid,out ownId);
  var a=direct||main==null?null:main.GetAssembly();
  if(!direct&&a==null){
   a=weldModel.SelectModelObject(weldModel.GetIdentifierByGUID(guid)) as Assembly;
   if(a==null)throw new Exception("Перечитайте модель. Нет сборки "+guid);
   main=a.GetMainPart() as Part;
  }
  if(main==null)return 0;
  var candidates=new HashSet<int>();
  var parts=new List<Part>{main};
  if(!direct){
   ownId=a.Identifier.ID;
   if(og||a.GetAssembly()!=null)parts.AddRange(a.GetSecondaries().OfType<Part>());
  }
  var own=new HashSet<int>(parts.Select(p=>p.Identifier.ID));
  foreach(var part in parts){
   var welds=part.GetWelds();
   while(welds.MoveNext()){
    var weld=welds.Current as BaseWeld;
    if(weld==null||!weld.ShopWeld)continue;
    var child=weld.SecondaryObject;
    if(child==null||child.Identifier.ID!=part.Identifier.ID)continue;
    var parent=weld.MainObject as Part;
    if(parent==null||own.Contains(parent.Identifier.ID))continue;
    int parentId;
    if(!parentAssemblyIds.TryGetValue(parent.Identifier.ID,out parentId)){
     var pa=parent.GetAssembly();
     if(pa==null)continue;
     parentAssemblyIds[parent.Identifier.ID]=parentId=pa.Identifier.ID;
    }
    if(parentId==ownId)continue;
    candidates.Add(ParentCategory(parent,labels));
    if(candidates.Count>1)return 0;
   }
  }
  int result=candidates.Count==1?candidates.First():0;
  if(candidates.Count==0&&og)contact=main as Beam;
  return result;
 }
}





















