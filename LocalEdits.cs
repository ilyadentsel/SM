using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Tekla.Structures.Model;
partial class FastSM {
 sealed class LocalEdits {
  readonly string location;
  string snapshot;
  Dictionary<string,string> stored;
  public static string Folder(Model m){
   var info=m.GetInfo();
   string identity=Path.GetFullPath(info.ModelPath).TrimEnd('\\').ToUpperInvariant()+"|"+m.GetProjectInfo().GUID;
   string key;
   using(var hash=System.Security.Cryptography.SHA256.Create())
    key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","");
   return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FastSM","Categories",key);
  }
  public LocalEdits(Model m,int phase){
   location=Path.Combine(Folder(m),"Phase"+phase+".tsv");
  }
  string Read(){
   try{return File.ReadAllText(location,Encoding.UTF8);}
   catch(FileNotFoundException){return null;}
   catch(DirectoryNotFoundException){return null;}
  }
  public Dictionary<string,string> Load(List<string[]> data){
   
   snapshot=Read();stored=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(string line in (snapshot??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
    var cells=line.Split('\t');Guid guid;int id;
    if(cells.Length!=2||!Guid.TryParse(cells[0],out guid)||guid==Guid.Empty||!int.TryParse(cells[1],out id)||id<5||id>18||stored.ContainsKey(guid.ToString()))
     throw new InvalidDataException("Проверьте файл правок "+location);
    stored.Add(guid.ToString(),id.ToString());
   }
   var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var row in data){Guid guid;string value;if(Guid.TryParse(row[18],out guid)&&stored.TryGetValue(guid.ToString(),out value))edits[row[18]]=value;}
   Console.WriteLine("Загружено правок {0}",edits.Count);
   return edits;
  }
  public void Save(HashSet<string> changed,Dictionary<string,string> edits){
   
   Directory.CreateDirectory(Path.GetDirectoryName(location));
   using(var handle=new FileStream(location+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None)){
    if(Read()!=snapshot)throw new IOException("Правки изменены в другом окне. Обновите предпросмотр.");
    var next=new Dictionary<string,string>(stored,StringComparer.OrdinalIgnoreCase);
    foreach(var key in changed){
     string guid=Guid.Parse(key).ToString(),value;
     if(edits.TryGetValue(key,out value))next[guid]=value;else next.Remove(guid);
    }
    var text=string.Join("\r\n",next.OrderBy(x=>x.Key).Select(x=>x.Key+"\t"+x.Value));
    var temp=location+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{
     File.WriteAllText(temp,text,Encoding.UTF8);
     if(snapshot==null)File.Move(temp,location);else File.Replace(temp,location,null);
    }finally{if(File.Exists(temp))File.Delete(temp);}
    snapshot=text;stored=next;
   }
   Console.WriteLine("Сохранено правок {0}",edits.Count);
  }
 }
}


