Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
barDir = fso.GetParentFolderName(WScript.ScriptFullName)
exePath = fso.BuildPath(barDir, "DesktopBar.exe")
If fso.FileExists(exePath) Then
    shell.CurrentDirectory = barDir
    shell.Run Chr(34) & exePath & Chr(34), 0, False
End If
