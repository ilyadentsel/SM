param([string]$RibbonDir="$HOME\AppData\Local\Trimble\Tekla Structures\2020.0\UI\Ribbons")
$ErrorActionPreference='Stop'
$path=Join-Path $RibbonDir 'albl_up_Full--edit_draw_menu.xml'
$xml=New-Object System.Xml.XmlDocument
$xml.PreserveWhitespace=$true
if(Test-Path -LiteralPath $path){$xml.Load($path)}else{
 $lib=[Reflection.Assembly]::LoadFile('C:\TeklaStructures\2020.0\nt\bin\TeklaStructuresResources.dll')
 $reader=New-Object System.Resources.ResourceReader($lib.GetManifestResourceStream('TeklaStructuresResources.g.resources'))
 try{
  $it=$reader.GetEnumerator()
  while($it.MoveNext()){if($it.Key -eq 'ribbons/albl_up_full--edit_draw_menu.xml'){$xml.Load($it.Value);break}}
 }finally{$reader.Close()}
}
$tab=$xml.SelectSingleNode("//Tab[@Header='translation:ribbon_Drawing']")
$clone=$tab.SelectSingleNode("*[@Command='Edit.CloneArea']")
if(!$clone){throw 'Missing drawing clone button'}
$cmd='Macro.CatalogMacroDrawingItem?FastSM_Start?GLOBAL'
if($xml.SelectSingleNode("//*[@Command='$cmd']")){Write-Output 'Already installed';return}
$pos=[int]$clone.X+[int]$clone.Width
foreach($node in $tab.ChildNodes){
 if($node.NodeType -ne 'Element'){continue}
 if([int]$node.X -ge $pos){$node.SetAttribute('X',([int]$node.X+3).ToString())}
 elseif([int]$node.X+[int]$node.Width -gt $pos){throw 'Drawing ribbon space occupied'}
}
$button=$xml.CreateElement('SimpleButton')
$attrs=@{X="$pos";Y="0";Width="3";Height="4";Command=$cmd;Text="СМ";Icon='resource:Brush.CommandGallery.SteelAssembly';ShowText='true';ShowIcon='true'}
foreach($key in $attrs.Keys){$button.SetAttribute($key,$attrs[$key])}
[void]$tab.InsertAfter($button,$clone)
$temp=$path+'.fastsm.tmp'
$xml.Save($temp)
$xml.Load($temp)
if($xml.SelectNodes("//SimpleButton[@Command='$cmd']").Count -ne 1){throw 'Invalid drawing ribbon'}
if(Test-Path -LiteralPath $path){[IO.File]::Replace($temp,$path,$path+'.'+(Get-Date -Format yyyyMMddHHmmss)+'.bak')}
else{[IO.File]::Move($temp,$path)}
Write-Output $path
