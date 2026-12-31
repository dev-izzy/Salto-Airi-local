param([switch]$Testar,[switch]$CompilarTestes,[switch]$ValidarGemini,[switch]$Compatibilidade)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices','System.Threading.Tasks','System.Xaml','System.Speech','WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes','UIAutomationProvider','System.Net.Http','System.Security','System.Web.Extensions','System.Drawing','System.Windows.Forms')
$argsFx = foreach ($name in $refs) {
    $file=Join-Path "$fx\WPF" "$name.dll"
    if (!(Test-Path $file)) { $file=Join-Path $fx "$name.dll" }
    "/reference:$file"
}
foreach ($name in 'Foundation','Graphics','Media','Globalization','Storage','System','UI','Devices') {
    $argsFx += "/reference:$env:WINDIR\System32\WinMetadata\Windows.$name.winmd"
}
& "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /out:Salto.exe /win32icon:Salto.ico /resource:Airi.png /resource:AiriDigitando.png /resource:Painel.xaml /resource:Estilos.xaml @argsFx *.cs
if ($LASTEXITCODE) {Write-Host "COPIE AS LINHAS COM error CS ACIMA"; exit 1}
& "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /out:Instalar-Salto.exe /win32icon:Salto.ico /win32manifest:setup\usuario.manifest /resource:Salto.exe /reference:System.Windows.Forms.dll /reference:Microsoft.CSharp.dll setup\Instalar.cs
if ($LASTEXITCODE) {throw "Erro ao compilar instalador"}
if ($Testar) {
    $start=Start-Process -FilePath "$PSScriptRoot\Salto.exe" -WindowStyle Hidden -ArgumentList '--teste' -PassThru
    if (!$start.WaitForExit(15000) -or $start.ExitCode) {throw "Falha ao iniciar Salto.exe"}
    Write-Output "OK Salto.exe sem chave em perfil temporario"
    $check=Start-Process -FilePath "$PSScriptRoot\Instalar-Salto.exe" -WindowStyle Hidden -ArgumentList '--teste' -Wait -PassThru
    if ($check.ExitCode) {throw "Falha no teste local do instalador"}
    Write-Output "OK Instalar e atualizar em pasta temporaria"
}
if ($Testar -or $ValidarGemini -or $CompilarTestes) {
    & "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /target:exe /platform:x64 /out:Testes.exe /resource:Airi.png /resource:AiriDigitando.png /resource:Painel.xaml /resource:Estilos.xaml /main:Salto.Testes @argsFx *.cs testes\*.cs
    if ($LASTEXITCODE) {throw "Erro ao compilar testes"}
}
if ($Testar) {
    if ($Compatibilidade) { & .\Testes.exe --compat } else { & .\Testes.exe }
    if ($LASTEXITCODE) {throw "Falha nos testes"}
}
if ($ValidarGemini) {
    & .\Testes.exe --gemini-live
    if ($LASTEXITCODE) {throw "Falha na verificacao Gemini Live"}
}

