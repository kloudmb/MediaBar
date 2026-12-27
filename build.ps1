# Compila com o compilador C# que já vem no Windows, roda os testes e monta dist\MediaBar.zip.
# Uso: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $md = "$env:WINDIR\System32\WinMetadata"
$refs = @("$fw\WPF\PresentationCore.dll","$fw\WPF\PresentationFramework.dll","$fw\WPF\WindowsBase.dll","$fw\System.Xaml.dll",
  "$fw\WPF\UIAutomationClient.dll","$fw\WPF\UIAutomationTypes.dll","$fw\System.Runtime.dll","$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
  "$md\Windows.Foundation.winmd","$md\Windows.Media.winmd","$md\Windows.Storage.winmd") | ForEach-Object { "/r:$_" }
New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
$common = @('/nologo','/codepage:65001','/optimize+','/platform:x64') + $refs
& "$fw\csc.exe" $common /target:winexe "/out:$PSScriptRoot\dist\MediaBar.exe" "/win32icon:$PSScriptRoot\src\MediaBar.ico" "/win32manifest:$PSScriptRoot\src\app.manifest" "/resource:$PSScriptRoot\src\Styles.xaml,Styles.xaml" "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE) { exit 1 }
& "$fw\csc.exe" /nologo /codepage:65001 "/out:$env:TEMP\MediaBarTests.exe" "$PSScriptRoot\src\Settings.cs" "$PSScriptRoot\tests\Tests.cs"
if ($LASTEXITCODE) { exit 1 }
& "$env:TEMP\MediaBarTests.exe"
if ($LASTEXITCODE) { exit 1 }
$pkg = "$env:TEMP\MediaBarPacote\MediaBar"; New-Item -ItemType Directory -Force $pkg | Out-Null
Copy-Item "$PSScriptRoot\dist\MediaBar.exe", "$PSScriptRoot\LEIA-ME.txt", "$PSScriptRoot\LICENSE" $pkg -Force
Compress-Archive -Path $pkg -DestinationPath "$PSScriptRoot\dist\MediaBar.zip" -Force
