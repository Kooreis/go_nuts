param(
    [switch]$BuildOnly,
    [string]$OutputDirectory = $PSScriptRoot,
    [ValidateRange(5,3600)][int]$Seconds = 180,
    [ValidateRange(1,100)][int]$Quota = 12
)
$ErrorActionPreference = 'Stop'
$sdk = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $sdk 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Windows with the .NET Framework 4.x compiler is required.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$ui = Join-Path $output 'ui'
New-Item -ItemType Directory -Force -Path $ui | Out-Null
$launcher = Join-Path $output 'GoNuts.exe'
$hud = Join-Path $ui 'WinterHud.exe'
$launcherSource = Join-Path $PSScriptRoot 'launcher/GoNuts.cs'
$hudSource = Join-Path $PSScriptRoot 'ui/WinterHud.cs'
if ($BuildOnly -or -not (Test-Path -LiteralPath $launcher)) {
    & $csc /nologo /target:winexe /optimize+ "/out:$launcher" /reference:System.Windows.Forms.dll $launcherSource
    if ($LASTEXITCODE) { throw 'The launcher build failed.' }
}
if ($BuildOnly -or -not (Test-Path -LiteralPath $hud)) {
    $references = @('WPF/WindowsBase.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll','System.Xaml.dll') |
        ForEach-Object { '/reference:' + (Join-Path $sdk $_) }
    & $csc /nologo /target:winexe /optimize+ "/out:$hud" @references $hudSource
    if ($LASTEXITCODE) { throw 'The winter HUD build failed.' }
}
if (-not $BuildOnly) {
    $run = Start-Process -FilePath $launcher -ArgumentList @('--seconds', $Seconds, '--quota', $Quota) -PassThru
    $run.WaitForExit()
    exit $run.ExitCode
}
