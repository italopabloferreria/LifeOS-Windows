# Windows PowerShell 5.1 / PowerShell 7
[CmdletBinding()]
param([switch]$KeepBuild)
$ErrorActionPreference = 'Stop'

function Find-Tool($Candidates, $Hint) {
    foreach ($candidate in $Candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            return (Get-Item -LiteralPath $candidate).FullName
        }
    }
    throw $Hint
}
$dotnet = Find-Tool @(
    "$env:DOTNET_ROOT\dotnet.exe"
    (Get-Command dotnet.exe -ErrorAction SilentlyContinue).Source
    "$env:USERPROFILE\.dotnet\dotnet.exe"
    "$env:ProgramFiles\dotnet\dotnet.exe"
) 'Instale o SDK: winget install -e --id Microsoft.DotNet.SDK.10'
$iscc = Find-Tool @(
    $env:ISCC
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    "$([Environment]::GetFolderPath('ProgramFilesX86'))\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) 'Instale o compilador: winget install -e --id JRSoftware.InnoSetup'

$build = Join-Path $PSScriptRoot '.build-installer'
$release = Join-Path $PSScriptRoot 'release'
$id = [guid]::NewGuid().ToString('N')
$job = Join-Path $build $id
$stage = Join-Path $job 'app'
$project = Join-Path $PSScriptRoot 'src\Plano2027.App\Plano2027.App.csproj'
$scriptFile = Join-Path $PSScriptRoot 'instalador\Plano2027.iss'
$final = Join-Path $release 'LifeOS.exe'
$oldTelemetry = $env:DOTNET_CLI_TELEMETRY_OPTOUT
$oldRoot = $env:DOTNET_ROOT
[void][IO.Directory]::CreateDirectory($build)
[void][IO.Directory]::CreateDirectory($release)
foreach ($folder in @($build,$release)) {
    if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Pasta redirecionada: $folder"
    }
}
[void](New-Item -Path $job -ItemType Directory)
Push-Location -LiteralPath $PSScriptRoot
try {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $artifacts = Join-Path $job 'artifacts'
    & $dotnet publish $project -c Release -r win-x64 --self-contained true --artifacts-path $artifacts -o $stage -p:DebugType=None -p:DebugSymbols=false -p:LifeOSPreview=false
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish: $LASTEXITCODE" }

    # Only the runtime, native libraries, app binaries and .NET manifests belong here.
    $files = Get-ChildItem -LiteralPath $stage -Recurse -Force -File
    $manifests = @('Plano2027.App.runtimeconfig.json','Plano2027.App.deps.json')
    foreach ($name in ($manifests + @('Plano2027.App.exe','Plano2027.Core.dll','coreclr.dll','PresentationFramework.dll','e_sqlite3.dll'))) {
        if (!(Test-Path -LiteralPath (Join-Path $stage $name) -PathType Leaf)) { throw "Ausente: $name" }
    }
    foreach ($file in $files) {
        if ($file.Extension -ne '.dll' -and $file.Name -notin $manifests -and $file.Name -notin @('Plano2027.App.exe','createdump.exe')) {
            throw "Arquivo inesperado na publicacao: $($file.Name)"
        }
    }
    $app = Get-Item -LiteralPath (Join-Path $stage 'Plano2027.App.exe')
    Write-Host "LifeOS $($app.VersionInfo.FileVersion) - $($files.Count) arquivos - $stage"
    & $iscc /Q "/DStage=$stage" "/O$job" $scriptFile
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup: $LASTEXITCODE" }
    $setup = Get-Item -LiteralPath (Join-Path $job 'LifeOS.exe')
    if ($setup.Length -lt 1MB -or $setup.VersionInfo.FileVersion.Trim() -ne $app.VersionInfo.FileVersion.Trim()) {
        throw 'Falha na verificacao de tamanho ou versao do pacote.'
    }
    if (Test-Path -LiteralPath $final) {
        [IO.File]::Replace($setup.FullName,$final,(Join-Path $job 'previous.exe'))
    } else {
        [IO.File]::Move($setup.FullName,$final)
    }
    Write-Host "Pronto: $final"
    Write-Host "SHA256: $((Get-FileHash -LiteralPath $final -Algorithm SHA256).Hash)"
}
finally {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = $oldTelemetry
    $env:DOTNET_ROOT = $oldRoot
    Pop-Location
    $actual = (Resolve-Path -LiteralPath $job).ProviderPath
    if (!$KeepBuild -and $actual -eq (Join-Path $build $id) -and
        !((Get-Item -LiteralPath $job).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
