Option Explicit
Dim files, shell, scriptPath, interfaceName, command, exitCode
Set files = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
scriptPath = files.BuildPath(files.GetParentFolderName(WScript.ScriptFullName), "Start-PcControlMatterBridge.ps1")
interfaceName = "Ethernet"
If WScript.Arguments.Count > 0 Then interfaceName = WScript.Arguments(0)
If InStr(interfaceName, Chr(34)) > 0 Or InStr(interfaceName, vbCr) > 0 Or InStr(interfaceName, vbLf) > 0 Then WScript.Quit 2
command = Chr(34) & shell.ExpandEnvironmentStrings("%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe") & Chr(34)
command = command & " -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File " & Chr(34) & scriptPath & Chr(34)
command = command & " -InterfaceName " & Chr(34) & interfaceName & Chr(34)
' Wait for the hidden process so Task Scheduler can restart it after a failure.
exitCode = shell.Run(command, 0, True)
WScript.Quit exitCode
