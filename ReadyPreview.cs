using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using Tekla.Structures.Model;
public partial class FastSM {
 static string TransferPath(Guid token){
  return Path.Combine(Path.GetTempPath(),"FastSM_"+token.ToString("N")+".result");
 }
 public static void PreviewFromTekla(string appFolder){
  var m=new Model();
  if(!m.GetConnectionStatus())throw new Exception("Нет подключения к Tekla.");
  var path=m.GetInfo().ModelPath;
  var phases=m.GetPhases().Cast<Phase>().OrderBy(p=>p.PhaseNumber).ToList();
  using(var f=new Form{Text="FastSM   •   Предпросмотр из Tekla",ClientSize=new System.Drawing.Size(440,155),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=new System.Drawing.Font("Segoe UI",10)}){
   var list=new ComboBox{Left=16,Top=15,Width=408,DropDownStyle=ComboBoxStyle.DropDownList};
   foreach(var p in phases)list.Items.Add(p.PhaseNumber+"    "+p.PhaseName);
   if(phases.Count==0)throw new Exception("Нет стадий.");
   list.SelectedIndex=Math.Max(0,phases.FindIndex(p=>p.IsCurrentPhase==1));
   var note=new Label{Left=16,Top=53,Width=410,Height=46,Text="Автоматически по составу сборок, без D и PD.\nПравки категорий и вставка на чертёж доступны через СМ."};
   var run=new Button{Text="Предпросмотр",Left=270,Top=106,Width=154,Height=34};
   var cancel=new Button{Text="Закрыть",Left=135,Top=106,Width=128,Height=34,DialogResult=DialogResult.Cancel};
   f.Controls.AddRange(new Control[]{list,note,run,cancel});f.CancelButton=cancel;f.AcceptButton=run;
   run.Click+=(s,e)=>{
    try{
     f.UseWaitCursor=true;list.Enabled=run.Enabled=cancel.Enabled=false;
     note.Text="Чтение и расчёт спецификации…";note.Refresh();
     var phase=phases[list.SelectedIndex];
     if(path!=m.GetInfo().ModelPath)throw new Exception("Модель изменилась.");
     ExportReady(m,phase,appFolder);
     f.DialogResult=DialogResult.OK;
    }catch(Exception ex){note.Text=ex.GetBaseException().Message;}
    finally{f.UseWaitCursor=false;list.Enabled=run.Enabled=cancel.Enabled=true;}
   };
   f.ShowDialog();
  }
 }
 static void ExportReady(Model m,Phase phase,string appFolder){
  int n=phase.PhaseNumber;string phaseName=phase.PhaseName;
  dir=appFolder+Path.DirectorySeparatorChar;modelPath=m.GetInfo().ModelPath;
  extended=true;byMembership=true;includeRounds=false;
  var slots=Slots(m);var labels=DisplayNames(slots);
  var version=StageReader.Version(m,labels);
  var data=Dump(0,new HashSet<int>{n},true,null,false,labels);
  var r=PhaseResult(m,n,true,slots,labels,data);
  if(modelPath!=m.GetInfo().ModelPath||version!=StageReader.Version(m,labels))throw new Exception("Модель изменилась. Повторите расчёт.");
  if(r.blank!=0||r.conflicts!=0||r.blocked!=0)throw new Exception("Проверьте категории сборок через СМ перед просмотром.");
  var token=Guid.NewGuid();
  using(var output=new BinaryWriter(new FileStream(TransferPath(token),FileMode.CreateNew,FileAccess.Write,FileShare.None))){
   output.Write(n);output.Write(phaseName??"");output.Write(r.totalMass);
   output.Write(slots.Count);
   foreach(var pair in slots.OrderBy(p=>p.Value)){output.Write(pair.Key);output.Write(r.headers[pair.Value]);}
   output.Write(r.table.Count);
   foreach(var row in r.table){
    output.Write(row.std??"");output.Write(row.mat??"");output.Write(row.label??"");output.Write(row.left??"");output.Write(row.h);
    output.Write(row.v.Length);foreach(var value in row.v)output.Write(value);
   }
   if(r.reference.HasValue)output.Write(r.reference.Value);
  }

  try{
   Process.Start(new ProcessStartInfo(Path.Combine(dir,"FastSM.exe"),"ready "+token.ToString("N")){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true});
  }catch{File.Delete(TransferPath(token));throw;}
 }
 static void OpenReady(string arg){
  Guid token=Guid.ParseExact(arg,"N");
  using(var input=new BinaryReader(new FileStream(TransferPath(token),FileMode.Open,FileAccess.Read,FileShare.None,4096,FileOptions.DeleteOnClose))){
   if(input.BaseStream.Length>16777216)throw new InvalidDataException();
   int n=input.ReadInt32();string name=input.ReadString();
   var r=new Result{totalMass=input.ReadDecimal(),slots=new Dictionary<int,int>(),table=new List<Row>()};
   int cols=input.ReadInt32();if(cols<1||cols>14)throw new InvalidDataException();
   titles=r.headers=new string[cols];for(int i=0;i<cols;i++){r.slots.Add(input.ReadInt32(),i);titles[i]=input.ReadString();}
   SetEdges();r.edges=x;
   int count=input.ReadInt32();if(count<=0||count>10000)throw new InvalidDataException();
   for(int i=0;i<count;i++){
    var row=new Row{std=input.ReadString(),mat=input.ReadString(),label=input.ReadString(),left=input.ReadString(),h=input.ReadInt32()};
    int len=input.ReadInt32();if(len!=row.v.Length)throw new InvalidDataException();
    for(int j=0;j<len;j++)row.v[j]=input.ReadDecimal();
    r.table.Add(row);
   }
   if(input.BaseStream.Length-input.BaseStream.Position==16)r.reference=input.ReadDecimal();
   if(input.BaseStream.Position!=input.BaseStream.Length)throw new InvalidDataException();

   using(var owner=new Form()){
    owner.Font=new System.Drawing.Font("Segoe UI",10);
    SheetPreview(owner,r,r.slots.ToDictionary(p=>p.Key,p=>titles[p.Value].Replace("|"," ")),n,new Dictionary<int,string>{{n,name}},true,true);
   }
  }
 }
}


