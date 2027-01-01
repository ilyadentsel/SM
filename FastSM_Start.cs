namespace Tekla.Technology.Akit.UserScript
{
 public class Script
 {
  public static void Run(Tekla.Technology.Akit.IScript akit)
  {
   string path=System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),@"FastSM\App\FastSM.exe");
   if(System.IO.File.Exists(path)){
    using(var host=System.Diagnostics.Process.GetCurrentProcess()){
     var start=new System.Diagnostics.ProcessStartInfo(path);
     start.WorkingDirectory=System.IO.Path.GetDirectoryName(path);
     start.UseShellExecute=false;
     start.CreateNoWindow=true;
     start.EnvironmentVariables["FASTSM_TEKLA_PID"]=host.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
     start.EnvironmentVariables["FASTSM_TEKLA_START"]=host.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
     System.Diagnostics.Process.Start(start);
    }
   }
   else System.Windows.Forms.MessageBox.Show("Запустите установку FastSM для текущего пользователя.","FastSM");
  }
 }
}

