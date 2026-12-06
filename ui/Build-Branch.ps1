param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc=Join-Path $framework 'csc.exe'
$dest=[IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $dest | Out-Null
$refs=@('WPF/WindowsBase.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll','System.Xaml.dll',
        'System.Web.Extensions.dll') | ForEach-Object {'/reference:'+(Join-Path $framework $_)}
$source=@('BranchState.cs','BranchArt.cs','BranchDevices.cs','BranchView.cs','Branch.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
$source+=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '../progression/Skills.cs')).FullName
& $csc /nologo /target:winexe /optimize+ ("/out:"+(Join-Path $dest 'Branch.exe')) @refs @source
if($LASTEXITCODE){throw 'Branch menu build failed.'}
