using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using Tekla.Structures.Model;
using ProjectOrganizer.DataRetriever;
using ProjectOrganizer.DataRetriever.DataClasses;
using TF=Tekla.Structures.Filtering;
partial class FastSM {
 static List<TsModelObject> ReadOrganizerBatch(DataRetrieverManager reader,DataToRetrieve request,int readers){
     int count=request.ModelObjectsGuids.Count;
     int jobs=Math.Min(readers,count);
     var objects=jobs==1?reader.RetrieveData(request,System.Threading.CancellationToken.None).ToList():
      Enumerable.Range(0,jobs).AsParallel().AsOrdered().WithDegreeOfParallelism(jobs).SelectMany(i=>{
       int from=count*i/jobs, end=count*(i+1)/jobs;
       var sub=new DataToRetrieve{
        UpdateStamp=false,AreNativeObjectsRequired=true,AllReferenceModelsRequired=false,
        RetrieveOptions=RetrieveOptions.RetrieveDefinedObjects,ModelObjectsGuids=request.ModelObjectsGuids.GetRange(from,end-from),
        PropertyDefinitions=request.PropertyDefinitions.Select(d=>new TsModelObjectPropertyDefinition{Name=d.Name,PropertyType=d.PropertyType,ValueType=d.ValueType}).ToList()
       };
       return new DataRetrieverManager().RetrieveData(sub,System.Threading.CancellationToken.None).AsEnumerable();
      }).ToList();
     if(objects.Count!=request.ModelObjectsGuids.Count)throw new Exception("Missing part");

     if(!new HashSet<string>(request.ModelObjectsGuids).SetEquals(objects.Select(o=>o.Guid)))throw new InvalidDataException("Unexpected object GUID");
     return objects;
 }
 static List<string[]> OrganizerRead(HashSet<int> requested,bool skipRounds,Action<int,int> progress,Dictionary<int,string> labels,string[] names,System.Collections.ArrayList ss,System.Collections.ArrayList dd,System.Collections.ArrayList ii){
  batchSecondaryIds=null;
  var timer=Stopwatch.StartNew();
  var reader=new DataRetrieverManager();
  var f=new TF.Filter(PhaseFilter(requested,skipRounds));
  string file=f.CreateFile(TF.FilterExpressionFileType.OBJECT_GROUP_SELECTION,Path.Combine(Path.GetTempPath(),"FastSM_"+Guid.NewGuid().ToString("N")));
  try{
  var q=new DataToRetrieve{UpdateStamp=false,AreNativeObjectsRequired=true,AllReferenceModelsRequired=false,RetrieveOptions=RetrieveOptions.RetrieveByOrganizerFilter,SelectionFilterName=file};
  var defs=new List<TsModelObjectPropertyDefinition>();
  var extraFields=new System.Collections.ArrayList(new[]{names[8],names[11],names[12],names[13]});
  foreach(string field in extraFields)ss.Remove(field);
  foreach(var list in new[]{ss,dd,ii})foreach(string key in list)
    defs.Add(new TsModelObjectPropertyDefinition{Name=key,PropertyType=TsPropertyType.ReportProperty,ValueType=list==ss?TsPropertyValueType.String:list==dd?TsPropertyValueType.Double:TsPropertyValueType.Int});
  var headerKeys=new HashSet<string>(new[]{"ASSEMBLY.WEIGHT",names[6],names[18],names[19],names[20],names[21],"ASSEMBLY.PREFIX",steelKeys[1],steelKeys[3],"ASSEMBLY.MAINPART.ID","ASSEMBLY.ASSEMBLY.ID"});
  var headers=defs.Where(k=>headerKeys.Contains(k.Name)||k.Name=="ASSEMBLY.ID").ToList();
  defs=defs.Where(k=>!headerKeys.Contains(k.Name)).ToList();
  var common=new Dictionary<int,List<TsModelObjectProperty>>();

  // Only catalog fields shared by the same exact material and profile within this read.
  var fields=new HashSet<string>{names[2],names[5],steelKeys[0]};
  var catalogDefs=defs.Where(k=>fields.Contains(k.Name)).ToList();
  defs.RemoveAll(k=>fields.Contains(k.Name));
  var catalog=new Dictionary<Tuple<string,string>,List<TsModelObjectProperty>>();
  q.PropertyDefinitions=defs;
  var ids=reader.RetrieveData(q,System.Threading.CancellationToken.None).Select(x=>x.Guid).ToList();
  if(ids.Count==0||ids.Distinct().Count()!=ids.Count)throw new Exception("GUID list");
  Console.WriteLine("FILTER "+ids.Count+" "+timer.Elapsed);
  // Restrict grouped cast-unit reads to the membership mode on a single large phase.
  bool grouped=byMembership&&ids.Count>=32768&&requested.Count==1&&!requested.Contains(1);
  int selectedPhase=0;
  if(grouped){
   selectedPhase=requested.First();
   var fullName=defs.Single(x=>x.Name==names[3]);
   catalogDefs.Add(fullName);
   defs.Remove(fullName);
   var castType=defs.Single(x=>x.Name==steelKeys[2]);
   headers.Add(castType);
   defs.Remove(castType);
   defs.RemoveAll(x=>x.Name=="PHASE");
  }
  // A steel main part already present in this batch needs no second material query.
  // Keep the cast-unit and parent checks independent, including for nested assemblies.
  var optional=headers.Where(x=>x.Name==steelKeys[1]).ToList();
  if(grouped)headers.RemoveAll(x=>optional.Contains(x));
  int lazyCount=0;
  var data=new List<string[]>(ids.Count);
  var seen=new HashSet<int>();
  bool previous=ModelObjectEnumerator.AutoFetch;
  try{
   ModelObjectEnumerator.AutoFetch=true;
   // The GUID list is already required. No size survey or wait at the stage picker.
   int readers=ids.Count>=32768?Math.Min(byMembership?12:6,Environment.ProcessorCount):1;
   var pipeline=!byMembership&&readers==1?new WeldPipeline(labels,1):null;
   using(pipeline){
    int block=readers==1?1024:(byMembership?32768:40960);

    Func<int,List<TsModelObject>> fetch=startIndex=>{
     var request=new DataToRetrieve{UpdateStamp=false,AreNativeObjectsRequired=true,AllReferenceModelsRequired=false,RetrieveOptions=RetrieveOptions.RetrieveDefinedObjects,ModelObjectsGuids=ids.GetRange(startIndex,Math.Min(block,ids.Count-startIndex)),PropertyDefinitions=defs};
     return ReadOrganizerBatch(reader,request,readers);
    };
    System.Threading.Tasks.Task<HashSet<int>> scan=null;
    System.Threading.Tasks.Task<List<TsModelObject>> next=null;
    try{
    for(int start=0;start<ids.Count;start+=block){
     var objects=next==null?fetch(start):next.Result;
     next=null;
     int offset=start+block;
     if(readers>1&&offset<ids.Count)next=System.Threading.Tasks.Task.Run(()=>fetch(offset));
     var lookup=new Dictionary<string,Tuple<string,string>>();
     var unique=new Dictionary<int,string>();
     var missing=new HashSet<Tuple<string,string>>();
     var askIds=new List<string>();
     foreach(var obj in objects){

      string mat=null,profile=null;int id=0;
      foreach(var prop in obj.Properties){
       switch(prop.Name){
        case "MATERIAL":mat=Convert.ToString(prop.Value);break;
        case "PROFILE":profile=Convert.ToString(prop.Value);break;
        case "ASSEMBLY.ID":id=Convert.ToInt32(prop.Value);break;
       }
      }
      if(mat==null||profile==null)throw new InvalidDataException("Incomplete properties");
      if(grouped&&skipRounds&&RoundProfile(profile))continue;
      if(id>0&&!common.ContainsKey(id)&&!unique.ContainsKey(id))unique.Add(id,obj.Guid);
      var pair=Tuple.Create(mat,profile);
      lookup.Add(obj.Guid,pair);
      if(!catalog.ContainsKey(pair)&&missing.Add(pair))askIds.Add(obj.Guid);
     }
     if(askIds.Count>0){
      var requestCatalog=new DataToRetrieve{UpdateStamp=false,AreNativeObjectsRequired=true,AllReferenceModelsRequired=false,RetrieveOptions=RetrieveOptions.RetrieveDefinedObjects,ModelObjectsGuids=askIds,PropertyDefinitions=catalogDefs};
      foreach(var item in reader.RetrieveData(requestCatalog,System.Threading.CancellationToken.None))catalog.Add(lookup[item.Guid],item.Properties);
     }
     if(unique.Count>0){
      var ask=new DataToRetrieve{UpdateStamp=false,AreNativeObjectsRequired=true,AllReferenceModelsRequired=false,RetrieveOptions=RetrieveOptions.RetrieveDefinedObjects,ModelObjectsGuids=unique.Values.ToList(),PropertyDefinitions=headers};
      var response=ReadOrganizerBatch(reader,ask,readers);
      if(grouped){
       var steelParts=new HashSet<int>();
       foreach(var obj in objects){
        if(!lookup.ContainsKey(obj.Guid))continue;
        var type=catalog[lookup[obj.Guid]].FirstOrDefault(x=>x.Name==steelKeys[0]);
        if(type!=null&&!type.HasErrorValue&&string.Equals(Convert.ToString(type.Value).Trim(),"STEEL",StringComparison.OrdinalIgnoreCase))steelParts.Add(obj.Identifier);
       }
       var needs=new Dictionary<string,TsModelObject>();
       foreach(var v in response){
        var main=v.Properties.FirstOrDefault(x=>x.Name=="ASSEMBLY.MAINPART.ID");
        if(main==null||main.HasErrorValue||!steelParts.Contains(Convert.ToInt32(main.Value)))
          needs.Add(v.Guid,v);
       }
       if(needs.Count>0){
        var more=new DataToRetrieve{UpdateStamp=false,AreNativeObjectsRequired=true,AllReferenceModelsRequired=false,RetrieveOptions=RetrieveOptions.RetrieveDefinedObjects,ModelObjectsGuids=needs.Keys.ToList(),PropertyDefinitions=optional};
        foreach(var extra in ReadOrganizerBatch(reader,more,needs.Count<512?1:readers)){
         var target=needs[extra.Guid];
         if(target.Identifier!=extra.Identifier)throw new InvalidDataException("Assembly representative changed");
         target.Properties.AddRange(extra.Properties);
        }
        lazyCount+=needs.Count;
       }
      }
      foreach(var v in response){
       int number=Convert.ToInt32(v.Properties.First(p=>p.Name=="ASSEMBLY.ID").Value);
       if(!unique.ContainsKey(number)||unique[number]!=v.Guid)throw new InvalidDataException("Unexpected assembly ID");
       common.Add(number,v.Properties);
      }
     }
     // Overlap the weld filter only with local processing of the final batch.
     // PrepareWelds still checks the exact eligible count before applying this result.
     if(!byMembership&&offset>=ids.Count&&readers>1&&common.Count>=WeldIndexThreshold){
      scan=System.Threading.Tasks.Task.Run(()=>{try{return FindSecondaryIds();}catch(Exception ex){if(ex is OperationCanceledException||ex is OutOfMemoryException)throw;return null;}});
     }
     foreach(var obj in objects){
      if(obj.Identifier<=0||!seen.Add(obj.Identifier))throw new Exception("Invalid ID");
      if(grouped&&skipRounds&&!lookup.ContainsKey(obj.Guid))continue;
      var h=new System.Collections.Hashtable(26);
      foreach(var prop in obj.Properties)if(!prop.HasErrorValue&&prop.Value!=null)h[prop.Name]=prop.Value;
      foreach(var prop in catalog[lookup[obj.Guid]])if(!prop.HasErrorValue&&prop.Value!=null)h[prop.Name]=prop.Value;
      if(grouped)h["PHASE"]=selectedPhase;
      if(!requested.Contains(Convert.ToInt32(h["PHASE"])))throw new Exception("Unexpected phase");
      if(skipRounds&&RoundProfile(Convert.ToString(h["PROFILE"])))continue;
      if(!h.ContainsKey("MATERIAL_TYPE"))throw new Exception("No material");

      int key=Convert.ToInt32(h["ASSEMBLY.ID"]);
      if(!Steel(h))continue;
      if(key>0)parentAssemblyIds.TryAdd(obj.Identifier,key);
      foreach(var prop in common[key])if(!prop.HasErrorValue&&prop.Value!=null)h[prop.Name]=prop.Value;
      if(ExcludeFromSteel(h))continue;
      string special=Convert.ToString(h[names[7]]).Trim(),full=Convert.ToString(h[names[3]]).TrimStart();
      bool needDeck=(special=="Настил"||special=="Профлист"||full.StartsWith("Настил",StringComparison.OrdinalIgnoreCase)||full.StartsWith("Профлист",StringComparison.OrdinalIgnoreCase));

      Part p=null;
      bool plate=obj.ModelObjectType==ModelObject.ModelObjectEnum.CONTOURPLATE;
      bool beam=obj.ModelObjectType==ModelObject.ModelObjectEnum.BEAM;
      if(needDeck||obj.Identifier==Convert.ToInt32(h["ASSEMBLY.MAINPART.ID"])||
         (beam&&Convert.ToString(h["ASSEMBLY_POS"]).Trim().StartsWith("НК-4",StringComparison.OrdinalIgnoreCase))||
         (!plate&&!beam&&obj.ModelObjectType!=ModelObject.ModelObjectEnum.POLYBEAM)){

      switch(obj.ModelObjectType){
       case ModelObject.ModelObjectEnum.BEAM:p=new Beam();break;
       case ModelObject.ModelObjectEnum.CONTOURPLATE:p=new ContourPlate();break;
       case ModelObject.ModelObjectEnum.POLYBEAM:p=new PolyBeam();break;
       default:if(next!=null)next.Wait();if(scan!=null)scan.Wait();p=new Model().SelectModelObject(new Tekla.Structures.Identifier(obj.Identifier)) as Part;break;
      }
      p.Identifier=new Tekla.Structures.Identifier(obj.Identifier);
      NoteWeldPart(p,h);

      }
      if(needDeck){
       if(next!=null)next.Wait();if(scan!=null)scan.Wait();
       var deck=new System.Collections.Hashtable();
       p.GetAllReportProperties(extraFields,new System.Collections.ArrayList(new[]{"WIDTH","VOLUME_GROSS"}),ii,ref deck);
       foreach(System.Collections.DictionaryEntry value in deck)h[value.Key]=value.Value;
      }
      var row=new string[PartNameField+1];
      row[PartNameField]=Convert.ToString(h["NAME"]);
      row[PartIdField]=obj.Identifier.ToString(CultureInfo.InvariantCulture);
      row[AssemblyWeightField]=Convert.ToString(h["ASSEMBLY.WEIGHT"],CultureInfo.InvariantCulture);
      row[PrefixField]=Convert.ToString(h["ASSEMBLY.PREFIX"]).Trim();
      for(int j=0;j<names.Length;j++)row[j]=Convert.ToString(h[names[j]],CultureInfo.InvariantCulture);
      if(plate||p is ContourPlate)row[PlateField]="";
      data.Add(row);if(p!=null&&pipeline!=null)pipeline.Offer(p,row);
     }

     if(progress!=null)progress(seen.Count,ids.Count);
    }
   }
    finally{
     if(next!=null)next.Wait();
     if(scan!=null)scan.Wait();
    }
    if(scan!=null)batchSecondaryIds=scan.Result;
   }
   if(pipeline!=null)pipeline.Publish();
  }finally{ModelObjectEnumerator.AutoFetch=previous;}
  if(grouped)Console.WriteLine("LAZY "+lazyCount+" of "+common.Count);
  Console.WriteLine("PARTS "+data.Count);return data;
  }finally{
   try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
}


























