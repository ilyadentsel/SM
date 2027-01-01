using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Data;
partial class FastSM {
 const int AssemblyWeightField=24;
 sealed class ControlWeight {
  public decimal? kg;
  public int bit;
 }
 static decimal? ReadControl(string raw){
  decimal mass;
  return decimal.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out mass)&&mass>=0?(decimal?)mass:null;
 }
 static decimal? ReferenceMass(Dictionary<int,int> selection,Func<int,Result> get){
  var seen=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
  foreach(var pair in selection){
   var result=get(pair.Key);
   if(result.control.Count==0)return selection.Count==1&&pair.Value==0?result.reference:null;
   foreach(var a in result.control){
    if(pair.Value!=0&&(a.Value.bit&pair.Value)==0)continue;
    if(!a.Value.kg.HasValue)return null;
    decimal prior;
    if(seen.TryGetValue(a.Key,out prior)&&prior!=a.Value.kg.Value)return null;
    seen[a.Key]=a.Value.kg.Value;
   }
  }
  return seen.Count==0?(decimal?)null:seen.Values.Sum();
 }
 static DataTable ReviewRows(Result result,List<string[]> source){
  var table=result.details.Clone();
  table.Columns.Add("Tekla, кг",typeof(decimal));
  table.Columns.Add("Δ, кг",typeof(decimal));
  table.Columns.Add("Δ, %",typeof(decimal));
  bool categoryIssues=false;
  var remaining=new HashSet<string>(result.control.Keys,StringComparer.OrdinalIgnoreCase);
  Action<DataRow> inspect=row=>{
   string guid=(string)row["GUID"],state=(string)row["Статус"];
   remaining.Remove(guid);
   bool category=state!="Вручную"&&state!="Авто"&&state!="Сохранено";
   decimal spec=(decimal)row["Масса, кг"];
   decimal? control=result.control[guid].kg;
   bool mismatch=control.HasValue&&!MassOK(spec,control);
   if(!category&&!mismatch&&control.HasValue)return;
   categoryIssues|=category;
   var entry=table.NewRow();entry.ItemArray=row.ItemArray;
   if(control.HasValue){
    decimal mass=DisplayKg(control.Value),difference=DisplayKg(spec)-mass;
    entry["Tekla, кг"]=mass;entry["Δ, кг"]=difference;
    if(mass!=0)entry["Δ, %"]=100*difference/mass;
   }
   if(mismatch||!control.HasValue){
    entry["Статус"]=(category?state+" • ":"")+(mismatch?"Масса":"Нет веса Tekla");
    result.massIssues++;
   }
   table.Rows.Add(entry);
  };
  foreach(DataRow row in result.details.Rows)inspect(row);
  if(remaining.Count>0)foreach(var raw in source){
   if(!remaining.Contains(raw[18]))continue;
   var row=result.details.NewRow();
   row.ItemArray=new object[]{"Вне СМ",raw[20],raw[19],raw[6],"","",0,0m,raw[1],raw[18]};
   inspect(row);
  }
  if(result.massIssues==0)foreach(string title in new[]{"Tekla, кг","Δ, кг","Δ, %"})table.Columns.Remove(title);
  else if(!categoryIssues)foreach(string title in new[]{"В модели","Предложение"})table.Columns.Remove(title);
  return table;
 }
 static decimal DisplayKg(decimal m){return decimal.Round(m,2,MidpointRounding.AwayFromZero);}
 static bool MassOK(decimal spec,decimal? reference){
  return reference.HasValue&&DisplayKg(spec)==DisplayKg(reference.Value);
 }
 static string MassCheck(decimal spec,decimal? reference,bool compact=false){
  if(!reference.HasValue)return "Сверка массы недоступна";
  decimal total=DisplayKg(reference.Value),delta=DisplayKg(spec)-total;
  string label=string.Format("Tekla {0:N2} кг",total);
  if(delta==0)return label+"   ✓ Совпадает";
  decimal percent=total==0?0:delta*100/total;
  string pct=total==0?"% не определён":Math.Abs(percent)<0.001m?"менее 0,001 %":percent.ToString("+0.000;-0.000;0")+" %";
  return label+(compact?"\n":"    •    ")+"Разница "+delta.ToString("+#,##0.00;-#,##0.00;0.00")+" кг ("+pct+")";
 }
}


