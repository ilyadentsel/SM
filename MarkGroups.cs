using System;
using System.Data;
using System.Linq;
using System.Collections.Generic;
partial class FastSM {
 // Keep the same numeric order for initial display and DataView header sorting.
 sealed class AssemblyMark : IComparable {
  [System.Runtime.InteropServices.DllImport("shlwapi.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
  static extern int StrCmpLogicalW(string a,string b);
  readonly string value;
  public AssemblyMark(string text){value=text;}
  public override string ToString(){return value.Length==0?"Без префикса":value;}
  public int CompareTo(object other){
   if(other==null)return 1;
   string b=((AssemblyMark)other).value;
   int order=StrCmpLogicalW(value,b);
   return order!=0?order:StringComparer.OrdinalIgnoreCase.Compare(value,b);
  }
 }
 const int PrefixField=23;
 static string CommonValue(DataRow[] rows,string column){
  string first=(string)rows[0][column];
  return rows.All(r=>(string)r[column]==first)?first:"Разные";
 }
 static DataTable GroupMarks(DataView source,Dictionary<string,string> prefixes){
  var table=new DataTable();
  foreach(string key in new[]{"Статус","Марка","Сборка","В модели","Предложение","Итог","Сборки","Детали","Масса, кг"})
   table.Columns.Add(key,key=="Марка"?typeof(AssemblyMark):key=="Сборки"?typeof(int):source.Table.Columns[key].DataType);
  table.Columns.Add("Состав",typeof(DataRow[]));
  foreach(var group in source.Cast<DataRowView>().Select(v=>v.Row).GroupBy(r=>prefixes[(string)r["GUID"]],StringComparer.OrdinalIgnoreCase).OrderBy(g=>new AssemblyMark(g.Key))){
   var a=group.ToArray();
   table.Rows.Add(CommonValue(a,"Статус"),new AssemblyMark(group.Key),CommonValue(a,"Сборка"),CommonValue(a,"В модели"),CommonValue(a,"Предложение"),CommonValue(a,"Итог"),a.Length,a.Sum(r=>(int)r["Детали"]),a.Sum(r=>(decimal)r["Масса, кг"]),a);
  }
  return table;
 }
 static DataRow[] Members(DataRow r){
  return r.Table.Columns.Contains("Состав")?(DataRow[])r["Состав"]:new[]{r};
 }
}

