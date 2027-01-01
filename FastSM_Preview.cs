#pragma reference "Tekla.Macros.Runtime"
using System;
using System.IO;
using System.Reflection;
namespace UserMacros {
 public sealed class Macro {
  [Tekla.Macros.Runtime.MacroEntryPointAttribute()]
  public static void Run(Tekla.Macros.Runtime.IMacroRuntime runtime){
   try{
    string app=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FastSM","App");
    string org=@"C:\TeklaStructures\2020.0\nt\bin\applications\Tekla\Model\ObjectBrowser\ProjectOrganizer.DataRetriever.dll";
    Assembly.LoadFrom(org);
    var lib=Assembly.LoadFrom(Path.Combine(app,"FastSM.Inside2622.dll"));
    lib.GetType("FastSM").GetMethod("PreviewFromTekla").Invoke(null,new object[]{app});
   }catch(Exception e){System.Windows.Forms.MessageBox.Show(e.GetBaseException().Message,"FastSM");}
  }
 }
}
