$ErrorActionPreference = "Stop"
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outExe = Join-Path $root "DesktopBar.exe"
$srcFiles = Get-ChildItem (Join-Path $root "src\*.cs") | ForEach-Object { $_.FullName }

& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:$outExe `
    /r:"$fw\System.Windows.Forms.dll" `
    /r:"$fw\System.Drawing.dll" `
    /r:"$fw\Microsoft.VisualBasic.dll" `
    /r:"$fw\System.Web.Extensions.dll" `
    $srcFiles

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output ("Built: " + $outExe)
