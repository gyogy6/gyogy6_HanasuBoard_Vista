param([switch]$Test)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$ver = ([regex]::Match((Get-Content -Raw -Encoding UTF8 "$here\HanasuBoard.cs"), 'Version = "([0-9.]+)"')).Groups[1].Value
$csc = "$env:WINDIR\Microsoft.NET\Framework\v3.5\csc.exe"
$fx2 = "$env:WINDIR\Microsoft.NET\Framework\v2.0.50727"
$fx3 = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\v3.0"
foreach ($p in $csc, "$fx2\mscorlib.dll", "$fx3\System.Speech.dll") { if (-not (Test-Path $p)) { throw "見つかりません: $p（.NET Framework 3.5 機能を有効にしてください）" } }

$out = Join-Path $here 'build'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out "HanasuBoard-Vista-$ver.exe"
$refs = @("$fx2\mscorlib.dll", "$fx2\System.dll", "$fx2\System.Xml.dll", "$fx2\System.Security.dll",
          "$fx3\System.Speech.dll", "$fx3\PresentationCore.dll", "$fx3\PresentationFramework.dll", "$fx3\WindowsBase.dll") | ForEach-Object { "-r:$_" }
& $csc -nologo -noconfig -nostdlib -target:winexe -platform:anycpu -optimize+ -codepage:65001 `
    "-win32icon:$here\icon.ico" "-resource:$here\icon.png,icon.png" @refs "-out:$exe" "$here\HanasuBoard.cs"
if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
Write-Output ("built {0} ({1:N0} bytes)" -f $exe, (Get-Item $exe).Length)

$usb = Join-Path $out 'usb'
Remove-Item -Recurse -Force $usb -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $usb | Out-Null
Copy-Item $exe (Join-Path $usb 'はなすボード.exe')
Copy-Item (Join-Path $here 'はじめに.html') (Join-Path $usb 'はじめに.html')
Write-Output "usb  $usb"

if ($Test) {
    $t = Join-Path $out 'selftest'
    $p = Start-Process -FilePath $exe -ArgumentList "--selftest `"$t`"" -Wait -PassThru
    Get-Content -Encoding UTF8 (Join-Path $t 'selftest.txt')
    if ($p.ExitCode -ne 0) { throw "selftest failed" }
}
