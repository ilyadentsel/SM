using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using Tekla.Structures.Model;
using D=Tekla.Structures.Drawing;
partial class FastSM {
 static List<D.Drawing> selectedDocs;
 static List<D.Drawing> SelectedDrawings(D.DrawingHandler dh){
  if(dh.GetActiveDrawing()!=null)throw new Exception("Сохраните и закройте открытый чертёж. Выделите строки в диспетчере документов.");
  var list=new List<D.Drawing>();var en=dh.GetDrawingSelector().GetSelected();
  int expected=en.GetSize();
  while(en.MoveNext())if(en.Current!=null)list.Add(en.Current);
  if(list.Count!=expected)throw new Exception("Выделение изменилось. Повторите чтение в FastSM.");

  return list;
 }
 static string Title(D.Drawing d){return d.Mark+"  "+d.Name;}
 static bool ConfirmDocuments(Form owner,List<D.Drawing> list,bool automatic,D.DrawingHandler dh){
  var blue=System.Drawing.Color.FromArgb(18,91,156);
  var border=System.Drawing.Color.FromArgb(211,220,229);
  var white=System.Drawing.Color.White;
  using(var font=new System.Drawing.Font("Segoe UI",10))
  using(var f=new Form{Text="FastSM — Обновление чертежей",ClientSize=new System.Drawing.Size(660,440),MinimumSize=new System.Drawing.Size(560,360),StartPosition=FormStartPosition.CenterParent,Font=font,BackColor=white,ForeColor=System.Drawing.Color.FromArgb(30,46,62),Padding=new Padding(16),AutoScaleMode=AutoScaleMode.Dpi}){
   var names=new CheckedListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true,CheckOnClick=true,IntegralHeight=false,BorderStyle=BorderStyle.None,ForeColor=f.ForeColor};
   var frame=new Panel{Dock=DockStyle.Fill,Padding=new Padding(1),BackColor=border};
   frame.Controls.Add(names);
   var tools=new FlowLayoutPanel{Dock=DockStyle.Top,Height=40,WrapContents=false};
   var info=new Label{Dock=DockStyle.Top,Height=44,TextAlign=System.Drawing.ContentAlignment.MiddleLeft,AutoEllipsis=true};
   var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,12,0,0)};
   Func<string,int,Button> button=(text,width)=>{
    var b=new Button{Text=text,Width=width,Height=34,Margin=new Padding(0,0,8,0),BackColor=white,FlatStyle=FlatStyle.Flat,ForeColor=f.ForeColor};
    b.FlatAppearance.BorderColor=border;
    return b;
   };
   var cancel=button("Отмена",96);cancel.DialogResult=DialogResult.Cancel;
   f.CancelButton=cancel;
   var save=button("",260);save.DialogResult=DialogResult.OK;save.Margin=Padding.Empty;save.ForeColor=white;save.FlatAppearance.BorderSize=0;
   var read=button("Прочитать выделение",195);
   var manual=button("Выбрать вручную",165);
   tools.Controls.AddRange(new Control[]{read,manual});
   bar.Controls.AddRange(new Control[]{save,cancel});
   Action<int> count=n=>{save.Enabled=n>0;save.BackColor=n>0?blue:border;save.Text="Обновить и сохранить ("+n+")";};
   names.ItemCheck+=(s,e)=>count(names.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:-1));
   Action<bool> display=direct=>{
    names.BeginUpdate();
    try{
     names.Items.Clear();
     foreach(var d in list)names.Items.Add(Title(d),direct);
     info.ForeColor=f.ForeColor;
     info.Text=direct?(list.Count==0?"Выделите чертежи в Tekla и нажмите «Прочитать выделение».":"Из диспетчера документов — "+list.Count):"Отметьте нужные чертежи.";
     if(list.Count>0)info.Text+="   •   Для старых DXF режим "+(automatic?"автоматический":"ручной");
    }finally{names.EndUpdate();count(names.CheckedIndices.Count);}
   };
   Action<bool> reload=direct=>{
    list.Clear();names.Items.Clear();count(0);
    try{
     if(new Model().GetInfo().ModelPath!=modelPath||dh.GetActiveDrawing()!=null)throw new Exception("Проверьте модель и закройте редактор чертежей.");
     if(direct)list.AddRange(SelectedDrawings(dh));
     else{var all=dh.GetDrawings();while(all.MoveNext())list.Add(all.Current);}
     display(direct);
    }catch(Exception ex){list.Clear();names.Items.Clear();count(0);info.ForeColor=System.Drawing.Color.DarkRed;info.Text=ex.GetBaseException().Message;}
   };
   read.Click+=(s,e)=>reload(true);manual.Click+=(s,e)=>reload(false);
   f.Controls.Add(frame);f.Controls.Add(info);f.Controls.Add(tools);f.Controls.Add(bar);
   display(true);
   if(f.ShowDialog(owner)!=DialogResult.OK||names.CheckedIndices.Count==0)return false;
   var chosen=names.CheckedIndices.Cast<int>().Select(i=>list[i]).ToList();
   list.Clear();list.AddRange(chosen);return true;
  }
 }
 static bool ProtectedSheet(D.Drawing d){return d.IsLocked||d.IsFrozen||d.IsIssued||d.IsIssuedButModified;}
 static int RunDocuments(Model m,D.DrawingHandler dh,List<D.Drawing> list,bool fallback,bool show){
  
  string folder=Path.Combine(modelPath,"FastSM");
  var log=new StringBuilder();var work=new List<D.Drawing>();var phases=new HashSet<int>();
  int saved=0,skipped=0,errors=0;
  Action<string> write=line=>{log.AppendLine(line);Console.WriteLine(line);};
  if(m.GetInfo().ModelPath!=modelPath||dh.GetActiveDrawing()!=null)throw new Exception("Проверьте модель и закройте редактор чертежей.");
  foreach(var d in list){
   try{
    if(ProtectedSheet(d)){write(Title(d)+" — защищён");skipped++;continue;}
    int legacy;var jobs=FindTables(d,folder,fallback,out legacy);
    if(jobs.Count==0){write(Title(d)+" — нет таблиц FastSM");skipped++;continue;}
    foreach(var j in jobs)phases.UnionWith(j.tree.Keys);
    work.Add(d);
   }catch(Exception ex){errors++;write(Title(d)+" — "+ex.GetBaseException().Message);}
  }
  extended=true;
  var data=work.Count>0?Dump(0,phases).ToLookup(v=>int.Parse(v[0])):null;
  var prepared=new Dictionary<Tuple<int,bool,bool>,Result>();
  foreach(var item in work){
   bool opened=false;
   try{
    if(m.GetInfo().ModelPath!=modelPath||dh.GetActiveDrawing()!=null)throw new Exception("Изменилась модель или открыт другой чертёж.");
    if(!dh.SetActiveDrawing(item,false))throw new Exception("Не удалось открыть");
    var d=dh.GetActiveDrawing();
    if(d==null||!item.IsSameDatabaseObject(d))throw new Exception("Выбран другой лист");
    opened=true;
    if(ProtectedSheet(d))throw new Exception("Чертёж защищён");
    string report=UpdateAll(d,m,folder,fallback,data,prepared);
    if(!item.IsSameDatabaseObject(dh.GetActiveDrawing())||!dh.SaveActiveDrawing())throw new Exception("Не удалось сохранить");
    saved++;write(Title(item)+" — сохранён. "+report);
   }catch(Exception ex){errors++;write(Title(item)+" — "+ex.GetBaseException().Message);}
   finally{
    var current=dh.GetActiveDrawing();
    if(opened&&current!=null&&item.IsSameDatabaseObject(current))dh.CloseActiveDrawing(false);
   }
   if(dh.GetActiveDrawing()!=null||m.GetInfo().ModelPath!=modelPath){write("Обработка остановлена. Проверьте активный чертёж и модель.");break;}
  }
  string summary=string.Format("Выбрано {0}, сохранено {1}, пропущено {2}, ошибок {3}, не обработано {4}.",list.Count,saved,skipped,errors,list.Count-saved-skipped-errors);
  write(summary);
  var dest=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FastSM","Logs");
  Directory.CreateDirectory(dest);var path=Path.Combine(dest,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".txt");
  File.WriteAllText(path,log.ToString(),Encoding.UTF8);
  if(show)MessageBox.Show(summary+"\nОтчёт сохранён в "+path,"FastSM");
  return saved;
 }
}

