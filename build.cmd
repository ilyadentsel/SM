@echo off
set "b=C:\TeklaStructures\2020.0\nt\bin\plugins"
"%windir%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /r:"%b%\Tekla.Structures.dll" /r:"%b%\Tekla.Structures.Model.dll" /r:"%b%\Tekla.Structures.Drawing.dll" FastSM.cs ReadyPreview.cs OrganizerReader.cs /r:"%b%\..\applications\Tekla\Model\ObjectBrowser\ProjectOrganizer.DataRetriever.dll" Categories.cs Preview.cs LocalEdits.cs NameBook.cs MassCheck.cs PartReview.cs Update.cs BatchUpdate.cs CompareSnapshot.cs RevisionColumns.cs CompareView.cs LegacyCompare.cs Documents.cs Theme.cs StudioTabs.cs MarkGroups.cs StageReader.cs StageLoad.cs SheetPreview.cs PhaseTree.cs WeldParent.cs /r:"%windir%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll" /r:"%windir%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Data.dll /r:System.Data.DataSetExtensions.dll
if errorlevel 1 exit /b 1
"%windir%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:library /out:FastSM.Inside2622.dll /r:"%b%\Tekla.Structures.dll" /r:"%b%\Tekla.Structures.Model.dll" /r:"%b%\Tekla.Structures.Drawing.dll" FastSM.cs ReadyPreview.cs OrganizerReader.cs /r:"%b%\..\applications\Tekla\Model\ObjectBrowser\ProjectOrganizer.DataRetriever.dll" Categories.cs Preview.cs LocalEdits.cs NameBook.cs MassCheck.cs PartReview.cs Update.cs BatchUpdate.cs CompareSnapshot.cs RevisionColumns.cs CompareView.cs LegacyCompare.cs Documents.cs Theme.cs StudioTabs.cs MarkGroups.cs StageReader.cs StageLoad.cs SheetPreview.cs PhaseTree.cs WeldParent.cs /r:"%windir%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll" /r:"%windir%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Data.dll /r:System.Data.DataSetExtensions.dll






