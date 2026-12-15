param(
    [switch]$Remove
)

$StartupDir = [Environment]::GetFolderPath("Startup")
$ShortcutPath = Join-Path $StartupDir "DailyVocab.lnk"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$TargetExe = Join-Path $ScriptDir "DailyVocab.exe"

if ($Remove) {
    if (Test-Path $ShortcutPath) {
        Remove-Item $ShortcutPath -Force
        Write-Output "Removed DailyVocab from Windows Startup: $ShortcutPath"
    } else {
        Write-Output "DailyVocab startup shortcut was not found."
    }
    exit 0
}

$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut($ShortcutPath)
$Shortcut.TargetPath = $TargetExe
$Shortcut.WorkingDirectory = $ScriptDir
$Shortcut.Description = "Daily Vocab - English Word Every Hour Until Read"
$Shortcut.Save()

Write-Output "Added DailyVocab to Windows Startup: $ShortcutPath"
