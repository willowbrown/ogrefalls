' Starts the game from the shortcuts. Launching OgreFalls.exe straight from a .lnk freezes it at startup (in
' Windows.Gaming.Input, before any window opens); started from here, it runs fine.
Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
Set sh = CreateObject("WScript.Shell")
sh.CurrentDirectory = dir
sh.Run """" & dir & "\OgreFalls.exe""", 1, False
