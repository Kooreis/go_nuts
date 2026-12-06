param(
    [switch]$BuildOnly,
    [string]$OutputDirectory = $PSScriptRoot,
    [string]$EosSdkDirectory = $env:GO_NUTS_EOS_SDK,
    [ValidateRange(5,3600)][int]$Seconds = 180,
    [ValidateRange(1,100)][int]$Quota = 12
)
$ErrorActionPreference = 'Stop'
$sdk = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $sdk 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Windows with the .NET Framework 4.x compiler is required.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$ui = Join-Path $output 'ui'
$network = Join-Path $output 'network'
$platform = Join-Path $output 'platform'
New-Item -ItemType Directory -Force -Path $ui,$network,$platform | Out-Null
$launcher = Join-Path $output 'GoNuts.exe'
if ($BuildOnly -or -not (Test-Path -LiteralPath $launcher)) {
    & $csc /nologo /target:winexe /optimize+ "/out:$launcher" /reference:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'launcher/GoNuts.cs')
    if ($LASTEXITCODE) { throw 'The launcher build failed.' }

    $references = @('WPF/WindowsBase.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll','System.Xaml.dll','System.Web.Extensions.dll') |
        ForEach-Object { '/reference:' + (Join-Path $sdk $_) }
    & $csc /nologo /target:winexe /optimize+ "/out:$ui/WinterHud.exe" @references (Join-Path $PSScriptRoot 'ui/WinterHud.cs') (Join-Path $PSScriptRoot 'progression/Skills.cs')
    if ($LASTEXITCODE) { throw 'The winter HUD build failed.' }
    & (Join-Path $PSScriptRoot 'ui/Build-Branch.ps1') -OutputDirectory $ui

    $roomSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'network') -Filter '*.cs' -File).FullName
    $roomSources += (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'progression/Skills.cs')).FullName
    & $csc /nologo /target:winexe /optimize+ "/out:$network/ForestRoom.exe" /reference:System.Web.Extensions.dll /reference:System.Security.dll @roomSources
    if ($LASTEXITCODE) { throw 'The room service build failed.' }

    if (!$EosSdkDirectory) { $EosSdkDirectory = $platform }
    $binding = Join-Path $EosSdkDirectory 'Epic.OnlineServices.dll'
    $withEpic = (Test-Path -LiteralPath $binding) -and (Test-Path -LiteralPath (Join-Path $EosSdkDirectory 'EOSSDK-Win64-Shipping.dll'))
    if ($withEpic) {
        foreach ($name in 'Epic.OnlineServices.dll','EOSSDK-Win64-Shipping.dll') {
            $source = (Resolve-Path -LiteralPath (Join-Path $EosSdkDirectory $name)).Path
            $destination = Join-Path $platform $name
            if ($source -ne $destination) { Copy-Item -LiteralPath $source -Destination $destination }
        }
    } elseif ((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'platform/channel.txt')).Trim() -eq 'epic') {
        throw 'Supply the Windows x64 EOS SDK and .NET bindings using -EosSdkDirectory.'
    }
    $accounts = @(Get-Item -LiteralPath (Join-Path $PSScriptRoot 'platform/Accounts.cs'),(Join-Path $PSScriptRoot 'platform/SteamAccount.cs')).FullName
    $epicReferences = @()
    if ($withEpic) {
        $accounts += Join-Path $PSScriptRoot 'platform/EpicAccount.cs'
        $epicReferences = @('/define:EOS_SDK',"/reference:$binding")
    }
    & $csc /nologo /target:winexe /platform:x64 /optimize+ "/out:$platform/Accounts.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll @epicReferences @accounts
    if ($LASTEXITCODE) { throw 'The platform account companion build failed.' }
    $channel = Join-Path $PSScriptRoot 'platform/channel.txt'
    $destChannel = Join-Path $platform 'channel.txt'
    if ($channel -ne $destChannel -and (Resolve-Path -LiteralPath $channel).Path -ne $destChannel) {
        Copy-Item -LiteralPath $channel -Destination $destChannel -Force
    }
}
if (-not $BuildOnly) {
    $run = Start-Process -FilePath $launcher -ArgumentList @('--seconds', $Seconds, '--quota', $Quota) -PassThru
    $run.WaitForExit()
    exit $run.ExitCode
}
