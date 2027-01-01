using TF=Tekla.Structures.Filtering;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Tekla.Structures.Model;
partial class FastSM {

 static TF.FilterExpression PhaseFilter(HashSet<int> phases,bool skipRounds=false){
  var filter=new TF.BinaryFilterExpressionCollection();
  var part=new TF.BinaryFilterExpression(new TF.Categories.ObjectFilterExpressions.Type(),TF.NumericOperatorType.IS_EQUAL,new TF.NumericConstantFilterExpression(Tekla.Structures.TeklaStructuresDatabaseTypeEnum.PART));
  filter.Add(new TF.BinaryFilterExpressionItem(part,TF.BinaryFilterOperatorType.BOOLEAN_AND));
  var group=new TF.BinaryFilterExpressionCollection();
  foreach(int id in phases){
   var expr=new TF.BinaryFilterExpression(new TF.Categories.TemplateFilterExpressions.CustomNumber("PHASE"),TF.NumericOperatorType.IS_EQUAL,new TF.NumericConstantFilterExpression(id));
   group.Add(new TF.BinaryFilterExpressionItem(expr,group.Count+1==phases.Count?TF.BinaryFilterOperatorType.EMPTY:TF.BinaryFilterOperatorType.BOOLEAN_OR));
  }

  if(phases.Count==1&&!phases.Contains(1)){
   filter.Add(new TF.BinaryFilterExpressionItem(group));
   return filter;
  }
  filter.Add(new TF.BinaryFilterExpressionItem(group,TF.BinaryFilterOperatorType.BOOLEAN_AND));
  if(skipRounds)foreach(string prefix in new[]{"D","PD"}){
   var reject=new TF.BinaryFilterExpression(new TF.Categories.TemplateFilterExpressions.CustomString("PROFILE"),TF.StringOperatorType.NOT_STARTS_WITH,new TF.StringConstantFilterExpression(prefix));
   filter.Add(new TF.BinaryFilterExpressionItem(reject,TF.BinaryFilterOperatorType.BOOLEAN_AND));
  }
  foreach(string key in steelKeys.Skip(1)){
   var reject=new TF.BinaryFilterExpression(new TF.Categories.TemplateFilterExpressions.CustomString(key),TF.StringOperatorType.IS_NOT_EQUAL,new TF.StringConstantFilterExpression("CONCRETE"));
   filter.Add(new TF.BinaryFilterExpressionItem(reject,TF.BinaryFilterOperatorType.BOOLEAN_AND));
  }
  var metals=new TF.BinaryFilterExpressionCollection();
  foreach(string type in new[]{"STEEL","METAL","ALUMINIUM","ALUMINUM"}){
   var accept=new TF.BinaryFilterExpression(new TF.Categories.TemplateFilterExpressions.CustomString("MATERIAL_TYPE"),TF.StringOperatorType.IS_EQUAL,new TF.StringConstantFilterExpression(type));
   metals.Add(new TF.BinaryFilterExpressionItem(accept,type=="ALUMINUM"?TF.BinaryFilterOperatorType.EMPTY:TF.BinaryFilterOperatorType.BOOLEAN_OR));
  }
  filter.Add(new TF.BinaryFilterExpressionItem(metals));
  return filter;
 }
 static readonly int[] defaultStages={1,205,207,208,808,809};
 static Dictionary<int,Result> checkedStages=new Dictionary<int,Result>();
 static bool byMembership=true;
 static HashSet<int> PickStages(Form owner,List<Phase> phases,HashSet<int> previous){
  using(var f=new Form{Text="FastSM",Font=owner.Font,StartPosition=FormStartPosition.CenterParent,BackColor=Color.White,ForeColor=Ink,ClientSize=new Size(460,460),MinimumSize=new Size(390,350),MinimizeBox=false,ShowInTaskbar=false})
  using(var titleFont=new Font("Segoe UI Semibold",15)){
   var header=new Panel{Dock=DockStyle.Top,Height=62,BackColor=Ink};
   var mark=BeamMark();mark.Width=64;
   var title=new Label{Text="Выбор стадий",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Font=titleFont,ForeColor=Color.White};
   header.Controls.AddRange(new Control[]{title,mark});
   var body=new Panel{Dock=DockStyle.Fill,Padding=new Padding(16,16,16,12)};
   var frame=new Panel{Dock=DockStyle.Fill,BackColor=Edge,Padding=new Padding(1)};
   var inset=new Panel{Dock=DockStyle.Fill,BackColor=Color.White,Padding=new Padding(8)};
   var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false,BorderStyle=BorderStyle.None,HorizontalScrollbar=true,ForeColor=Ink,AccessibleName="Стадии модели"};
   inset.Controls.Add(list);frame.Controls.Add(inset);
   foreach(var p in phases)list.Items.Add(p.PhaseNumber+"    "+p.PhaseName,previous.Contains(p.PhaseNumber));
   f.Shown+=(s,e)=>{if(list.CheckedIndices.Count>0)list.TopIndex=Math.Max(0,list.CheckedIndices[0]-2);};
   var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=45,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,6,0,0)};
   var load=new Button{Width=140,Height=34,DialogResult=DialogResult.OK};
   var reset=new Button{Text="Снять все",Width=110,Height=34};
   Style(load,true);Style(reset);reset.ForeColor=Blue;
   Action<int> count=n=>{reset.Enabled=load.Enabled=n>0;load.Text=n==0?"Считать":"Считать ("+n+")";};
   count(list.CheckedIndices.Count);
   list.ItemCheck+=(s,e)=>count(list.CheckedIndices.Count+(e.NewValue==CheckState.Checked?1:-1));
   reset.Click+=(s,e)=>{foreach(int i in list.CheckedIndices.Cast<int>().ToArray())list.SetItemChecked(i,false);};
   var fast=new CheckBox{Text="Читать по составу сборок",Dock=DockStyle.Bottom,Height=34,Checked=byMembership,BackColor=Pale,Padding=new Padding(8,0,0,0)};
   var hint=new Label{Text="Швы проверяются только в спорных случаях.",Dock=DockStyle.Bottom,Height=34,Padding=new Padding(25,0,6,0),BackColor=Pale,ForeColor=Color.FromArgb(75,98,111)};
   fast.CheckedChanged+=(s,e)=>hint.Text=fast.Checked?"Швы проверяются только в спорных случаях.":"Проверка сварных связей включена.";
   if(!fast.Checked)hint.Text="Проверка сварных связей включена.";
   load.Click+=(s,e)=>byMembership=fast.Checked;
   bottom.Controls.AddRange(new Control[]{load,reset});
   body.Controls.AddRange(new Control[]{frame,fast,hint,bottom});
   f.Controls.AddRange(new Control[]{body,header});
   f.KeyPreview=true;
   f.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;f.DialogResult=DialogResult.Cancel;}};
   f.AcceptButton=load;
   return f.ShowDialog(owner)==DialogResult.OK?new HashSet<int>(list.CheckedIndices.Cast<int>().Select(i=>phases[i].PhaseNumber)):null;
  }
 }
}











