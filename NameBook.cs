using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Tekla.Structures.Model;
partial class FastSM {
 sealed class NameSlots:Dictionary<int,int>{
  public readonly string[] original;
  public NameSlots(Dictionary<int,int> map,string[] source):base(map){original=source;}
 }
 static Dictionary<int,string> DisplayNames(Dictionary<int,int> slots){
  var names=new Categories.Names();var tagged=slots as NameSlots;
  foreach(var pair in slots){
   names[pair.Key]=titles[pair.Value].Replace("|"," ");
   if(tagged!=null)names.original[pair.Key]=tagged.original[pair.Key];
  }
  return names;
 }
 sealed class NameBook {
  static readonly string[] defaults={"Фермы","Надколонники","Гор. связи и распорки","Балки покрытия","Ограждение","Фахверк","Балки и стойки перекрытия"};
  public readonly string[] Base=new string[19],Current;
  public static readonly int[] Numbers=Enumerable.Range(5,14).ToArray();
  readonly string path,snapshot;
  public static NameBook ForModel(Model model){
   var project=model.GetProjectInfo();
   return new NameBook(Path.Combine(LocalEdits.Folder(model),"Names.tsv"),id=>{
    string name="";return project.GetUserProperty("cm_kat_"+id,ref name)?name:"";
   });
  }
  string Read(){
   try{return File.ReadAllText(path);}
   catch(FileNotFoundException){return "";}
   catch(DirectoryNotFoundException){return "";}
  }
  public NameBook(string file,Func<int,string> read){
   path=file;
   foreach(int i in Numbers)Base[i]=(read(i)??"").Trim();
   if(Numbers.All(i=>Base[i]==""))defaults.CopyTo(Base,5);
   Current=(string[])Base.Clone();snapshot=Read();
   foreach(string line in snapshot.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
    var cells=line.Split('\t');int n;
    if(cells.Length!=2||!int.TryParse(cells[0],out n)||n<5||n>18)throw new IOException("Проверьте "+path);
    Current[n]=cells[1];
   }
   if(Numbers.All(i=>Current[i]==""))Array.Copy(Base,Current,19);
  }
  public bool Save(string[] values){
   if(Numbers.All(i=>values[i]==""))throw new Exception("Укажите хотя бы одну категорию.");
   foreach(int n in Numbers){
    string value=values[n];
    if(value.IndexOfAny(new[]{'|','\t','\n','\r'})>=0)throw new Exception("Недопустимый разделитель в категории "+n+".");
    if(value!="")ColumnTitle(value,n);
   }
   string text=string.Join("\r\n",Numbers.Where(n=>values[n]!=Base[n]).Select(n=>n+"\t"+values[n]));
   if(snapshot==text)return false;
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   using(var guard=File.Open(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None)){
    if(Read()!=snapshot)throw new IOException("Названия изменились. Откройте окно заново.");
    var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{
     File.WriteAllText(temp,text);
     if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }finally{if(File.Exists(temp))File.Delete(temp);}
   }
   return true;
  }
 }
 static bool EditNames(Form owner,NameBook book,Func<bool> sameModel){
  using(var f=new Form{Text="FastSM",StartPosition=FormStartPosition.CenterParent,Font=owner.Font,ClientSize=new Size(486,600),MinimumSize=new Size(486,510),BackColor=Color.White,ForeColor=Ink,MinimizeBox=false})
  using(var titleFont=new Font("Segoe UI Semibold",15)){
   var head=new Panel{Dock=DockStyle.Top,Height=62,BackColor=Ink};
   var mark=BeamMark();mark.Width=64;
   head.Controls.Add(new Label{Text="Категории",Dock=DockStyle.Fill,ForeColor=Color.White,Font=titleFont,TextAlign=ContentAlignment.MiddleLeft});head.Controls.Add(mark);
   var foot=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=58,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(8,6,12,0)};
   var save=new Button{Text="Сохранить",Width=124,Height=36};
   var cancel=new Button{Text="Отмена",Width=92,Height=36,DialogResult=DialogResult.Cancel};
   var restore=new Button{Text="Вернуть исходные",Width=165,Height=36};
   Style(save,true);Style(cancel);Style(restore);
   foot.Controls.AddRange(new Control[]{save,cancel,restore});
   var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(16,6,16,0)};
   var hint=new Label{Dock=DockStyle.Top,Text="Названия для всех стадий этой модели. Только в FastSM.",Height=42,BackColor=Pale,Padding=new Padding(16,0,0,0),TextAlign=ContentAlignment.MiddleLeft};
   var fields=new TextBox[19];
   foreach(int n in NameBook.Numbers.Reverse()){
    var row=new Panel{Height=30,Dock=DockStyle.Top};
    fields[n]=new TextBox{Dock=DockStyle.Fill,Text=book.Current[n],AccessibleName="Категория "+n,TabIndex=0};
    row.TabIndex=n;row.Controls.Add(fields[n]);row.Controls.Add(new Label{Text=n.ToString(),Width=40,Dock=DockStyle.Left,ForeColor=Blue,Padding=new Padding(4,4,0,0)});
    body.Controls.Add(row);
   }
   f.Controls.AddRange(new Control[]{body,hint,foot,head});
   f.AcceptButton=save;f.CancelButton=cancel;
   restore.Click+=(s,e)=>{foreach(int n in NameBook.Numbers)fields[n].Text=book.Base[n];};
   save.Click+=(s,e)=>{
    try{
     if(!sameModel())throw new Exception("Сменилась модель. Перезапустите FastSM.");
     var values=new string[19];foreach(int n in NameBook.Numbers)values[n]=fields[n].Text.Trim();
     f.DialogResult=book.Save(values)?DialogResult.OK:DialogResult.Cancel;
    }catch(Exception ex){MessageBox.Show(f,ex.GetBaseException().Message,"FastSM");}
   };
   return f.ShowDialog(owner)==DialogResult.OK;
  }
 }
}

