using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
class Categories {
 public sealed class Names:Dictionary<int,string>{
  public Dictionary<int,string> original=new Dictionary<int,string>();
 }
 public static int Match(Dictionary<int,string> labels,string target){
  if(string.IsNullOrEmpty(target))return 0;
  string wanted=Normal(target);
  var names=labels as Names;
  int found=0;
  foreach(var pair in labels){
   string value;
   if(names==null||!names.original.TryGetValue(pair.Key,out value)||value=="")value=pair.Value;
   if(Normal(value)!=wanted)continue;
   if(found!=0)return 0;
   found=pair.Key;
  }
  return found;
 }
 static string Normal(string s){return Regex.Replace(s.ToUpperInvariant().Replace('Ё','Е'),@"[^А-ЯA-Z0-9]","");}
 static readonly Dictionary<string,string> profiles=new Dictionary<string,string>{
 {"БС1","PP200X160X5"},{"БС2","PP140X120X6"},{"БС3","PK120X5"},
 {"НК1","I25H2"},{"НК2","B_WLD_A300*330*10*14"},{"НК3","B_WLD_A200*330*10*14"},{"НК4","PK140X7"},{"НК5","I20K1"},
 {"БП1","I45H1"},{"БП2","I45B2"},{"БП3","I25B2"},{"БП4","I35B2"},
 {"Р1","PK100X5"},{"Р2","PK60X5"},{"СГ1","PK120X5"},{"ОГ1","L50X5"},
 {"Б1","B_WLD_A1100*400*12*30"},{"Б2","B_WLD_A1100*250*12*20"},{"Б3","B_WLD_A450*350*12*25"},
 {"Б4","B_WLD_A750*250*10*16"},{"Б5","B_WLD_A750*300*10*20"},{"Б6","B_WLD_A750*250*8*18"},
 {"Б7","B_WLD_A600*250*8*16"},{"Б8","B_WLD_A1300*430*16*30"},{"Б9","B_WLD_A1300*430*12*25"},
 {"Б10","B_WLD_A800*300*8*20"},{"Б11","B_WLD_A800*200*8*10"},{"Б12","B_WLD_A800*350*8*20"},
 {"Б13","B_WLD_A800*370*8*25"},{"Б14","B_WLD_A600*260*8*18"},
 {"Б15","I50B1"},{"Б16","I45H1"},{"Б17","I45H1"},{"Б18","I50B1"},{"Б19","I35B1"},{"Б20","I30B2"},{"Б21","I25B2"},{"Б22","I20B2"},{"БЛ1","I20H2"},{"НБ1","I30B2"},{"НБ2","I25B2"}};
 static string Suggest(string phase,string name,string mark,string pp,int count,out bool review){
  review=false;var n=Normal(name);var m=Normal(Regex.Replace(mark,@"-\d+\(\?\)$",""));
  string expect;
  if(profiles.TryGetValue(m,out expect))review=!pp.Split(',').Any(x=>Regex.Replace(x.ToUpperInvariant(),@"(\.0)?(_\d+_\d+)?$","")==expect);
  if(phase=="207"&&n=="БАЛКА"&&Regex.IsMatch(m,@"^(Б\d+|БЛ1|НБ[12])$")&&profiles.ContainsKey(m))return "Балки и стойки перекрытия";
  if(phase!="205")return "";
  if(Regex.IsMatch(m,@"^НК\d+$")){review|=!profiles.ContainsKey(m);return "Надколонники";}
  if(Regex.IsMatch(m,@"^БС\d+$")){review|=!profiles.ContainsKey(m);return "Балки покрытия";}
  if(Regex.IsMatch(m,@"^Ф[СП]\d*[А-Я]?$")&&(n=="ФЕРМА"||n=="ПРОКЛАДКА"||n=="ПЛАСТИНА"))return "Фермы";
  if((n=="РАСПОРКА"&&Regex.IsMatch(m,@"^Р[12]$"))||(n=="СВЯЗЬГОРИЗОНТАЛЬНАЯ"&&m=="СГ1"))return "Гор. связи и распорки";
  if(n=="ПЛАСТИНА"&&count==1&&Regex.IsMatch(mark.Trim(),@"^(?:\?|0\(\?\))?$")&&Regex.IsMatch(pp.Trim().ToUpperInvariant(),@"^PL10[ХX×*]220$"))return "Фермы";
  if(n=="ОГРАЖДЕНИЕ"&&m=="ОГ1"){
   var sections=pp.Split(',').Select(x=>Regex.Replace(x.Trim().ToUpperInvariant().Replace('Х','X').Replace('×','X').Replace('*','X'),@"(\.0)?(_\d+_\d+)?$","")).ToArray();
   if(sections.All(x=>x=="L50X5")){review=false;return "Ограждение";}
   if(sections.Contains("PK50X5")&&sections.Any(x=>Regex.IsMatch(x,@"^PL6X\d+$"))&&sections.All(x=>x=="PK50X5"||Regex.IsMatch(x,@"^PL6X\d+$"))){review=false;return "Фахверк";}
   review=true;return "Ограждение";
  }
  if(n=="БАЛКАПОКРЫТИЯ"&&Regex.IsMatch(m,@"^БП[1-4]$"))return "Балки покрытия";
  return "";
 }
 public static string Decide(string phase,string name,string mark,string manual,Dictionary<int,string> labels,out string hint,out string status,string pp="",int count=0,int parentCategory=0){
  bool review;
  return DecideWithReview(phase,name,mark,manual,labels,out hint,out status,pp,count,parentCategory,out review);
 }
 public static string DecideWithReview(string phase,string name,string mark,string manual,Dictionary<int,string> labels,out string hint,out string status,string pp,int count,int parentCategory,out bool review){
  hint=Suggest(phase,name,mark,pp,count,out review);

  if(parentCategory>=5&&parentCategory<=18&&labels.ContainsKey(parentCategory)){
   hint=labels[parentCategory];review=false;
   if(string.IsNullOrWhiteSpace(manual)||manual=="0"){status="Авто";return parentCategory.ToString();}
  }
  int matched=parentCategory>=5&&parentCategory<=18&&labels.ContainsKey(parentCategory)?parentCategory:Match(labels,hint);
  if(matched>0)hint=labels[matched];

  int id;
  if(!string.IsNullOrWhiteSpace(manual)&&manual!="0"){
   status=!int.TryParse(manual,out id)||id<5||id>18||!labels.ContainsKey(id)?"Проверить ручное поле":hint!=""&&Normal(labels[id])!=Normal(hint)?"Расхождение":"Вручную";
   return manual;
  }
  if(hint==""){status="Не определено";return "";}
  if(review||matched==0){status="Проверить";return "";}
  status="Авто";return matched.ToString();
 }
 public static void Check(string dir){
  var labels=File.ReadAllLines(Path.Combine(dir,"Titles.tsv")).Select(l=>l.Split('\t')).ToDictionary(v=>int.Parse(v[0]),v=>v[1]);
  var lines=new List<string>{"IFC ID\tСтадия\tСборка\tМарка\tДеталей\tРучная\tПрофили\tПредложение\tКатегория\tСтатус"};
  string hint,status;
  foreach(string line in File.ReadLines(Path.Combine(dir,"Input.tsv"))){
   var v=line.Split('\t');var id=Decide(v[1],v[2],v[3],v[5],labels,out hint,out status,v[6],int.Parse(v[4]));
   lines.Add(line+"\t"+hint+"\t"+id+"\t"+status);
  }
  File.WriteAllLines(Path.Combine(dir,"Review.tsv"),lines,Encoding.UTF8);
  foreach(var g in lines.Skip(1).GroupBy(l=>l.Split('\t')[9]))Console.WriteLine(g.Key+" "+g.Count()+" / "+g.Sum(l=>int.Parse(l.Split('\t')[4])));
  var test=new Dictionary<int,string>{{1,"Фермы"},{18,"Фермы"},{7,"Ограждение"}};
  if(Decide("205","Ферма","ФС-1","7",test,out hint,out status)!="7"||status!="Расхождение"||Decide("205","Ферма","ФС-1","",test,out hint,out status)!="18")throw new Exception("Manual");
  test.Add(12,"Фермы");
  if(Decide("205","Ферма","ФС-1","",test,out hint,out status)!="")throw new Exception("Duplicate");
  var demo=new Dictionary<int,string>{{5,"Фермы"},{9,"Ограждение"},{10,"Фахверк"}};
  string tube="PK50X5.0_30245_2003,PL6*50,PL6*80";
  if(Decide("205","Ограждение","Ог-1","",demo,out hint,out status,tube,3)!="10"||
     Decide("205","Ограждение","Ог-1","9",demo,out hint,out status,tube,3)!="9"||status!="Расхождение"||
     Decide("205","Ограждение","Ог-1","",demo,out hint,out status,tube+",L50X5",4)!=""||
     Decide("205","ПЛАСТИНА","?","",demo,out hint,out status,"PL10*220",1)!="5"||
     Decide("205","ПЛАСТИНА","?","",demo,out hint,out status,"PL10*220",2)!=""||
     Decide("207","ПЛАСТИНА","?","",demo,out hint,out status,"PL10*220",1)!=""||
     Decide("205","ПЛАСТИНА","?","",demo,out hint,out status,"PL10*240",1)!="")throw new Exception("Profile classification");
  Console.WriteLine("PASS");
 }
}






