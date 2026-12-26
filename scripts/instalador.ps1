# Genera Descargas\Rastro-1.0-Setup.exe (IExpress) a partir de dist\Rastro (antes: scripts/probar.sh).
$ErrorActionPreference = 'Stop'
$raiz  = Split-Path -Parent $PSScriptRoot
$stage = Join-Path $env:TEMP ('rastro-setup-' + (Get-Date -Format HHmmss))
New-Item -ItemType Directory -Force $stage | Out-Null
$app = 'Rastro.exe','Rastro.dll','Rastro.Core.dll','Rastro.deps.json','Rastro.runtimeconfig.json'
$app | ForEach-Object { Copy-Item (Join-Path "$raiz\dist\Rastro" $_) $stage }

@'
$ErrorActionPreference = 'Stop'
$destino = Join-Path $env:LOCALAPPDATA 'Programs\Rastro'
if (Get-Process Rastro -ErrorAction SilentlyContinue) {
    Write-Host 'Rastro está abierto. Ciérralo desde la bandeja (Salir) y vuelve a instalarlo.' -ForegroundColor Yellow
    Read-Host 'Pulsa Intro para salir'
    exit 1
}
New-Item -ItemType Directory -Force $destino | Out-Null
Get-ChildItem $PSScriptRoot -File | Where-Object Name -ne 'Instalar.ps1' | Copy-Item -Destination $destino -Force
$exe = Join-Path $destino 'Rastro.exe'
$ws = New-Object -ComObject WScript.Shell
$acceso = $ws.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Rastro.lnk'))
$acceso.TargetPath = $exe
$acceso.WorkingDirectory = $destino
$acceso.Description = 'Buscador de archivos'
$acceso.Save()
# Arranca con Windows, oculto, para poder buscar al momento. Se quita en Ajustes.
Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Rastro' -Value "`"$exe`" --bandeja"
Start-Process $exe -ArgumentList '--bandeja'
'@ | Set-Content -Encoding utf8 (Join-Path $stage 'Instalar.ps1')

$destinoExe = Join-Path $env:USERPROFILE 'Downloads\Rastro-1.0-Setup.exe'
$files = @('Instalar.ps1') + $app
$l = @('[Version]','Class=IEXPRESS','SEDVersion=3','[Options]','PackagePurpose=InstallApp','ShowInstallProgramWindow=0','HideExtractAnimation=1','UseLongFileName=1','InsideCompressed=0','CAB_FixedSize=0','CAB_ResvCodeSigning=0','RebootMode=N','InstallPrompt=','DisplayLicense=','FinishMessage=Rastro 1.0 instalado. Ábrelo desde el menú Inicio (escribe Rastro).',"TargetName=$destinoExe",'FriendlyName=Rastro 1.0','AppLaunched=powershell.exe -NoProfile -ExecutionPolicy Bypass -File Instalar.ps1','PostInstallCmd=<None>','AdminQuietInstCmd=','UserQuietInstCmd=','SourceFiles=SourceFiles','[Strings]')
for ($i = 0; $i -lt $files.Count; $i++) { $l += "FILE$i=`"$($files[$i])`"" }
$l += '[SourceFiles]', "SourceFiles0=$stage\", '[SourceFiles0]'
for ($i = 0; $i -lt $files.Count; $i++) { $l += "%FILE$i%=" }
Set-Content -Encoding ASCII (Join-Path $stage 'rastro.sed') $l

$antes = Get-Date
$p = Start-Process iexpress.exe -ArgumentList @('/N', '/Q', (Join-Path $stage 'rastro.sed')) -Wait -PassThru -WindowStyle Hidden
$f = Get-Item $destinoExe
if ($p.ExitCode -ne 0 -or $f.LastWriteTime -lt $antes) { throw "IExpress no ha generado el instalador (código $($p.ExitCode))" }
"instalador: $destinoExe ($([math]::Round($f.Length / 1MB, 2)) MB)"
