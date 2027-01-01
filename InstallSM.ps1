$ErrorActionPreference="Stop"
$ui="$HOME\AppData\Local\Trimble\Tekla Structures\2020.0\UI"
$rib="$ui\Ribbons\albl_up_Full--main_menu.xml"
$xml=New-Object System.Xml.XmlDocument
$xml.PreserveWhitespace=$true
$xml.Load($rib)
$report=$xml.SelectSingleNode("//Tab[@Header='translation:ribbon_Drawings_reports']/SimpleButton[@Command='Reports.CreateReport']")
if(!$report){throw 'Report button missing'}
$tab=$report.ParentNode
$command='Macro.CatalogMacroModelingItem?FastSM_Start?GLOBAL'
$existing=$tab.SelectSingleNode("SimpleButton[@Command='$command']")
$pos=[int]$report.X+[int]$report.Width
if(!$existing){
 foreach($node in $tab.ChildNodes){if($node.NodeType -eq 'Element' -and ([int]$node.X+[int]$node.Width) -gt $pos){throw 'Ribbon space in use'}}
 $button=$report.CloneNode($true)
 $button.SetAttribute('X',"$pos")
 $button.SetAttribute('Command',$command)
 $button.SetAttribute('Text','СМ')
 $button.SetAttribute('Icon','resource:Brush.CommandGallery.SteelAssembly')
 [void]$tab.InsertAfter($button,$report)
}
$dest="$HOME\AppData\Local\FastSM\App"
[void][IO.Directory]::CreateDirectory($dest)
foreach($file in 'FastSM.exe','FastSM.Inside2622.dll','FastSM.exe.config','strokes.txt','FastSM_Profiles.tsv','sample.txt'){
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $dest
}
foreach($folder in 'common\macros\modeling','common\macros\drawings','Russia\General\Macros\Modeling','Russia\General\Macros\Drawings'){
 $dir="C:\TeklaStructures\2020.0\Environments\$folder"
 if(Test-Path -LiteralPath $dir){
  $file=Join-Path $dir 'FastSM_Start.cs'
  if((Test-Path -LiteralPath $file) -and (Get-FileHash $file).Hash -ne (Get-FileHash "$PSScriptRoot\FastSM_Start.cs").Hash){
   if((Get-FileHash $file).Hash -ne '3129C67BF948DAADCAF76743A501FBBC952D0F13E6C9ED7094F4D255A6EC43C3'){throw "Existing macro $file"}
   Copy-Item -LiteralPath $file -Destination ($file+'.'+(Get-Date -Format yyyyMMddHHmmss)+'.bak')
  }
  Copy-Item -LiteralPath "$PSScriptRoot\FastSM_Start.cs" -Destination $file
 }
}
if(!$existing){
 $backup=$rib+'.'+(Get-Date -Format yyyyMMdd-HHmmss)+'.bak'
 $temp=$rib+'.fastsm.tmp'
 $xml.Save($temp)
 [xml]$checked=[IO.File]::ReadAllText($temp)
 if(!$checked.SelectSingleNode("//SimpleButton[@Command='$command']")){throw 'Verification failed'}
 [IO.File]::Replace($temp,$rib,$backup)
 Write-Output $backup
}
$xml.Load($rib)
$xml.SelectSingleNode("//SimpleButton[@Command='$command']").OuterXml
(Get-FileHash "$dest\FastSM.exe").Hash

$previewDir='C:\TeklaStructures\2020.0\Environments\Russia\General\Macros\Modeling'
if(Test-Path $previewDir){Copy-Item -LiteralPath "$PSScriptRoot\FastSM_Preview.cs" -Destination $previewDir}

& "$PSScriptRoot\InstallDrawingRibbon.ps1"
