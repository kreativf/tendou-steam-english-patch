@echo off
rem Builds the setup with the C# compiler that is part of Windows (.NET Framework 4).
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /target:winexe /platform:anycpu /out:Tendou-English-Patch.exe /resource:payload.zip,payload.zip /resource:manifest.txt,manifest.txt /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Setup.cs Formats.cs
