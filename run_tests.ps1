$ErrorActionPreference = "Stop"
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$testExe = Join-Path $root "tests\DesktopBarTests.exe"
$libFiles = Get-ChildItem (Join-Path $root "src\*.cs") | Where-Object { $_.Name -ne "Program.cs" } | ForEach-Object { $_.FullName }
$testFile = Join-Path $root "tests\DesktopBarTests.cs"

& "$fw\csc.exe" /nologo /target:exe /platform:x64 /out:$testExe `
    /r:"$fw\System.Windows.Forms.dll" `
    /r:"$fw\System.Drawing.dll" `
    /r:"$fw\Microsoft.VisualBasic.dll" `
    /r:"$fw\System.Web.Extensions.dll" `
    $libFiles $testFile

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $testExe
exit $LASTEXITCODE
