@echo off
set f=%windir%\Microsoft.NET\Framework64\v4.0.30319
set m=%windir%\System32\WinMetadata
%f%\csc /nologo %* /optimize+ /target:winexe /win32icon:Folio.ico /platform:x64 /r:%f%\System.Runtime.WindowsRuntime.dll /r:%f%\System.Runtime.dll /r:%f%\System.Runtime.InteropServices.WindowsRuntime.dll /r:%m%\Windows.Data.winmd /r:%m%\Windows.Storage.winmd /r:%m%\Windows.Foundation.winmd /r:%m%\Windows.Graphics.winmd /r:%m%\Windows.System.winmd /r:%m%\Windows.UI.winmd /r:%m%\Windows.Media.winmd /r:%m%\Windows.Globalization.winmd Folio.cs PdfText.cs Selection.cs InkOptions.cs TaskLists.cs TaskFormatting.cs


