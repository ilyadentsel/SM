using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

partial class FastSM {
 // Legacy DXFs store ordered pen strokes, not text or assembly identifiers.
 // Fail closed on an unfamiliar font, layout, category or inconsistent totals.
 static CompareSnapshot ReadLegacySnapshot(string path,Dictionary<int,string> labels){
  try{return new LegacyReader().Read(path,labels);}
  catch(InvalidDataException){return null;}
  catch(FormatException){return null;}
  catch(OverflowException){return null;}
  catch(IOException){return null;}
 }
 sealed class LegacyReader {
  struct Pen {
   public double x,y,u,v;public string text;
   public Pen(double a,double b,double c,double d,string label=null){x=a;y=b;u=c;v=d;text=label;}
   public Pen Rotate(){return new Pen(y,-x,v,-u,text);}
  }
  static void Require(bool condition){if(!condition)throw new InvalidDataException("Неизвестный формат FastSM.");}
  static bool Near(double a,double b){return Math.Abs(a-b)<.000001;}
  readonly double[][] font=File.ReadAllLines(Path.Combine(dir,"strokes.txt")).Select(l=>l.Split(' ').Select(q=>double.Parse(q,CultureInfo.InvariantCulture)).ToArray()).Where(a=>a.Length>2).OrderByDescending(a=>a.Length).ThenByDescending(a=>a[0]).ToArray();
  // Match a glyph from relative coordinates. Stroke() scales only the advance axis.
  string DecodeText(List<Pen> p,bool number=false){
   if(p.Any(a=>a.text!=null)){
    Require(p.All(a=>a.text!=null));
    return string.Join("|",p.Select(a=>a.text));
   }
   var s=new StringBuilder();double baseline=0,end=0;
   for(int i=0;i<p.Count;){
    Pen a=p[i];bool found=false;
    foreach(var g in font){
     char ch=(char)g[0];if(number&&"0123456789,".IndexOf(ch)<0)continue;
     int n=(g.Length-2)/4;
     if(i+n>p.Count||!Near((a.v-a.y)*42/height,g[5]-g[3]))continue;
     double scale=1;
     for(int k=0;k<n;k++){
      var b=p[i+k];int t=2+4*k;
      if(g[t+2]!=g[2]){scale=(b.u-a.x)*42/(g[t+2]-g[2]);break;}
      if(g[t]!=g[2]){scale=(b.x-a.x)*42/(g[t]-g[2]);break;}
     }
     if(scale<=0||scale>1.000001)continue;
     bool ok=true;
     for(int k=0;k<n;k++){
      var b=p[i+k];int t=2+4*k;
      if(!Near((b.y-a.y)*42/height,g[t+1]-g[3])||!Near((b.v-a.y)*42/height,g[t+3]-g[3])||
         !Near((b.x-a.x)*42,(g[t]-g[2])*scale)||!Near((b.u-a.x)*42,(g[t+2]-g[2])*scale)){ok=false;break;}
     }
     if(!ok)continue;
     double start=a.x-g[2]*scale/42,baseY=a.y-(g[3]-46)*height/42;
     if(i>0){
      if(!Near(baseY,baseline))s.Append('|');
      else if(start-end>.1)s.Append(' ');
     }
     s.Append(ch);baseline=baseY;end=start+g[1]*scale/42;
     i+=n;found=true;break;
    }
    Require(found);
   }
   return s.ToString();
  }
  double height=1;
  IEnumerable<Pen> Segments(string file){
   using(var r=new StreamReader(file,Encoding.GetEncoding(1251))){
    bool r14=false;string line;do{line=r.ReadLine();if(line=="AC1014")r14=true;Require(line!=null);if(line=="FastSM.TextHeight=1.05")height=1.05;}while(line!="ENTITIES");
    while(true){
     Require(r.ReadLine()=="0");string kind=r.ReadLine();
     if(kind=="ENDSEC"){
      if(r14){
       Require(r.ReadLine()=="0"&&r.ReadLine()=="SECTION"&&r.ReadLine()=="2"&&r.ReadLine()=="OBJECTS");
       while(true){string code=r.ReadLine(),value=r.ReadLine();Require(value!=null);if(code=="0"&&value=="ENDSEC")break;}
      }
      Require(r.ReadLine()=="0"&&r.ReadLine()=="EOF");yield break;
     }
     Func<string,string> field=code=>{Require(r.ReadLine()==code);var value=r.ReadLine();Require(value!=null);return value;};
     if(r14){field("5");field("330");Require(field("100")=="AcDbEntity");}
     string layer=field("8");Require(layer=="0"||layer=="FSM_GRID");
     if(r14)Require(field("100")==(kind=="TEXT"?"AcDbText":"AcDbLine"));
     if(kind=="TEXT"){
      field("10");field("20");field("30");field("40");
      string valueText=field("1");string style=field("7");Require(style=="ISO"||style=="ISOCPEUR");field("41");field("50");if(style=="ISOCPEUR")field("51");field("72");
      double tx=double.Parse(field("11"),CultureInfo.InvariantCulture),ty=double.Parse(field("21"),CultureInfo.InvariantCulture);
      field("31");if(r14)Require(field("100")=="AcDbText");Require(field("73")=="2");
      yield return new Pen(tx,ty,tx,ty,Regex.Replace(valueText,@"\\U\+([A-Fa-f0-9]{4})",m=>((char)Convert.ToInt32(m.Groups[1].Value,16)).ToString()));
      continue;
     }
     Require(kind=="LINE");
     Func<string,double> read=key=>{Require(r.ReadLine()==key);return double.Parse(r.ReadLine()??"",CultureInfo.InvariantCulture);};
     var pen=new Pen(read("10"),read("20"),read("11"),read("21"));if(layer=="0")yield return pen;
    }
   }
  }
  static string NameKey(string s){
   string a="CEKHTOXAcxopn",b="СЕКНТОХАсхорп";
   for(int i=0;i<a.Length;i++)s=s.Replace(a[i],b[i]);
   return Regex.Replace(s,@"[\s|]","").ToUpperInvariant();
  }
  static string NormGrade(string s){return s.Split('|')[0].Replace('С','C');}
  static List<Pen> Cell(List<Pen> p,double left,double right){
   return p.Where(a=>a.x>left&&a.x<right).ToList();
  }
  string Profile(List<Pen> p,double mid){
   string prefix="";
   foreach(double x0 in new[]{61.375,68}){
    var symbol=p.Where(a=>a.x==x0&&a.u==x0+1.25).ToList();
    bool top=symbol.Any(a=>a.y==-mid+1),bottom=symbol.Any(a=>a.y==-mid-1.25);
    bool square=p.Any(a=>a.x==x0&&a.u==x0+2&&a.y==-mid+.9375);
    bool circle=p.Any(a=>a.x==x0+2&&a.y==-mid&&a.u<x0+2);
    if(!(top||bottom||square||circle))continue;
    prefix=(x0==68?"Гн. ":"")+(square?"□":circle?"O":!top?"L":!bottom?"T":p.Any(a=>a.x==x0+.625&&a.u==a.x)?"I":"C")+" ";
    p=p.Where(a=>a.x>x0+2).ToList();break;
   }
   return prefix+DecodeText(p).Replace("х","x").Replace("|","");
  }
  decimal Kg(List<Pen> cell){
   if(cell.Count==0)return 0;
   string n=DecodeText(cell,true);Require(Regex.IsMatch(n,@"^\d+,\d{2}$"));
   return decimal.Parse(n.Replace(',','.'),CultureInfo.InvariantCulture);
  }
  public CompareSnapshot Read(string path,Dictionary<int,string> labels){
   var result=new CompareSnapshot{legacy=true,warning="Из старого DXF восстановлены округлённые массы. Истории марок сборок нет."};
   int width=0,n=0,serial=0;double offset=0,top=0;string grade="";
   var header=new List<Pen>();var row=new List<Pen>();
   var ids=new List<int>();decimal[] totals=null;bool standard=false;
   foreach(var seg in Segments(path)){
    if(seg.y==0&&seg.v==0&&seg.u-seg.x>=170){
     Require(row.Count==0&&header.Count==0);
     if(width==0){width=(int)(seg.u-seg.x);n=(width-155)/15;Require(n>=1&&n<=14&&width==155+15*n);}
     Require(seg.u-seg.x==width);offset=seg.x;top=34;continue;
    }
    Require(width!=0);
    var a=new Pen(seg.x-offset,seg.y,seg.u-offset,seg.v,seg.text);
    if(a.x>100&&a.x<100+n*15&&a.y< -8&&a.y> -30){header.Add(a);continue;}
    if(a.x==30&&a.u==30&&a.y<=-34){standard=true;continue;} if(a.y>=-34||a.x==width)continue;
    if(header.Count!=0){
     var previous=ids.ToArray();ids.Clear();
     for(int j=0;j<n;j++){
      var name=DecodeText(Cell(header,100+j*15,115+j*15).Select(z=>z.Rotate()).ToList());
      var keys=labels.Where(k=>k.Key>=5&&k.Key<=18&&!string.IsNullOrWhiteSpace(k.Value)&&NameKey(k.Value)==NameKey(name)).Select(k=>k.Key).ToList();
      Require(keys.Count==1&&!ids.Contains(keys[0]));
      ids.Add(keys[0]);result.names[keys[0]]=labels[keys[0]];
     }
     Require(previous.Length==0||ids.SequenceEqual(previous));header.Clear();
    }
    if(a.u!=width||a.y!=a.v){row.Add(a);continue;}
    Require(ids.Count==n&&(-a.y-top==8||-a.y-top==16));
    double mid=(top-a.y)/2;top=-a.y;
    Require(DecodeText(Cell(row,90,100),true)==(++serial).ToString());
    var mat=Cell(row,30,60);
    string left=standard?"":DecodeText(Cell(row,0,60));standard=false;
    var values=new decimal[n+1];
    for(int j=0;j<=n;j++)values[j]=Kg(Cell(row,100+15*j,j==n?width-30:115+15*j));
    if(left=="Всего масса металла:"){Require(totals==null);totals=values;}
    if(totals==null&&left==""){
     if(mat.Count!=0)grade=NormGrade(DecodeText(mat));
     string label=Profile(Cell(row,60,90),mid);
     if(label!=""&&label!="Итого:"){
      Require(grade!="");decimal sum=0;int filled=0;
      for(int j=0;j<n;j++)if(values[j]!=0){
       result.lines.Add(new CompareLine{profile=label,grade=grade,category=ids[j],kg=values[j]});
       sum+=values[j];filled++;
      }
      // The total includes unassigned parts. Each printed amount can differ by 0.005 kg.
      decimal residual=values[n]-sum,rounding=(filled+1)*.005m;
      Require(residual>=-rounding);
      if(residual>rounding)result.lines.Add(new CompareLine{profile=label,grade=grade,category=0,kg=residual});
     }
    }
    row.Clear();
   }
   Require(totals!=null&&row.Count==0&&header.Count==0&&result.lines.Count!=0);
   for(int i=0;i<=n;i++){
    var items=result.lines.Where(l=>i==n||l.category==ids[i]).ToList();
    Require(Math.Abs(items.Sum(l=>l.kg)-totals[i])<=(items.Count+1)*.005m);
   }
   if(result.lines.Any(l=>l.category==0))result.warning+=" Остаток по строкам учтён без категории.";
   result.printedMass=totals[n];return result;
  }
 }
}



