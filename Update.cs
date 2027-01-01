using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using D=Tekla.Structures.Drawing;
using Point=Tekla.Structures.Geometry3d.Point;
partial class FastSM {
 static bool updateExisting;
 static void CheckSheet(D.DrawingHandler dh,D.Drawing drawing){
  CheckHost();
  var current=dh.GetActiveDrawing();
  if(current==null||!drawing.IsSameDatabaseObject(current)||new Tekla.Structures.Model.Model().GetInfo().ModelPath!=modelPath)
   throw new Exception("Чертёж или модель изменились. Повторите вставку.");
 }
 static Point PickTableCorner(D.DrawingHandler dh,D.Drawing drawing){
  Point point;D.ViewBase view;
  try{dh.GetPicker().PickPoint("СМ — укажите левый верхний угол спецификации. Esc — отмена",out point,out view);}
  catch(D.PickerInterruptedException){return null;}
  if(point==null||view==null)return null;
  CheckSheet(dh,drawing);
  return view is D.ContainerView?point:D.Tools.DrawingCoordinateConverter.Convert(view,drawing.GetSheet(),point);
 }
 // Insert creates the DXF frame automatically. Modify expects the full framed size.
 static D.Size FramedSize(double width,double height){
  return new D.Size(width*1.05,height*1.05);
 }
 static Point GridCorner(Point origin,D.Size frame){
  return new Point(origin.X+frame.Width*.025,origin.Y+frame.Height*.975,origin.Z);
 }
 static Point TableOrigin(double left,double top,double w,double h,double z){
  var frame=FramedSize(w,h);
  return new Point(left-frame.Width*.025,top-frame.Height*.975,z);
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
 static extern uint GetLongPathName(string path,StringBuilder buf,uint len);
 static string Full(string path){
  var b=new StringBuilder(2048);uint n=GetLongPathName(path,b,2048);
  if(n==0||n>=2048)throw new IOException("Не удалось проверить исходный DXF "+path);
  return Path.GetFullPath(b.ToString());
 }
 static void ValidateTable(D.DwgObject o,int phase,string folder){
  if(o==null||!(o.GetView() is D.ContainerView))throw new Exception("Выберите спецификацию FastSM на листе.");
  string path=Full(o.FileName);
  if(!string.Equals(Path.GetDirectoryName(path),Full(folder),StringComparison.OrdinalIgnoreCase)||
    !Regex.IsMatch(Path.GetFileName(path),"^S"+phase+"_[a-f0-9]{8}(_[AM])?(_R)?(_G[0-7][a-f0-9]{3}|_T)?[.]dxf$",RegexOptions.IgnoreCase))
   throw new Exception("Выбранная таблица не принадлежит стадии "+phase+" текущей модели.");
  if(Math.Abs(o.Angle)>0.00001||o.Attributes.Scaling!=D.EmbeddedObjectScalingOptions.ScaleXY||
    Math.Abs(o.Attributes.XScale-1)>0.00001||Math.Abs(o.Attributes.YScale-1)>0.00001)
   throw new Exception("Обновление доступно для неповёрнутой таблицы масштаба 1:1.");
 }
 static void ReplaceTable(D.Drawing d,D.DwgObject o,int phase,string folder,string file,double width=0,double height=0,bool commit=true){
  ValidateTable(o,phase,folder);
  var p=o.InsertionPoint;double w=width==0?off-5:width,h=height==0?maxHeight:height;
  double oldW=o.Size.Width/1.05,oldH=o.Size.Height/1.05;
  var corner=GridCorner(p,o.Size);double left=corner.X,top=corner.Y;
  var originalSize=new D.Size(o.Size.Width,o.Size.Height);
  var original=o.FileName;
  bool resized=Math.Abs(w-oldW)>.001||Math.Abs(h-oldH)>.001;
  o.FileName=file;
  if(resized){o.Size=FramedSize(w,h);o.InsertionPoint=TableOrigin(left,top,w,h,p.Z);}
  if(!o.Modify())throw new Exception("Tekla не обновила объект.");
  try{
   if(!o.Select()||!string.Equals(Full(o.FileName),Full(file),StringComparison.OrdinalIgnoreCase)||
    Math.Abs(o.InsertionPoint.X+o.Size.Width*.025-left)>.01||
    Math.Abs(o.InsertionPoint.Y+o.Size.Height*.975-top)>.01||
    Math.Abs(o.Size.Width/1.05-w)>.01||Math.Abs(o.Size.Height/1.05-h)>.01)
    throw new Exception("Tekla изменила размеры или положение таблицы.");
   if(commit&&!d.CommitChanges())throw new Exception("Ошибка записи чертежа.");
  }catch{
   o.FileName=original;o.InsertionPoint=p;o.Size=originalSize;
   if(!o.Modify()||!d.CommitChanges())throw new Exception("Не удалось восстановить таблицу. Закройте чертёж без сохранения.");
   throw;
  }
 }
}



