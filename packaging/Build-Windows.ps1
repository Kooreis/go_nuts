[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$UE4SSZip,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$EosSdkDirectory = $env:GO_NUTS_EOS_SDK,
    [ValidateSet('steam','epic','direct')][string]$Channel,
    [switch]$UpdateOnly,
    [switch]$StageOnly
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$Channel) { $Channel = (Get-Content -LiteralPath (Join-Path $project 'platform/channel.txt')).Trim() }
if ($Channel -eq 'epic' -and !$EosSdkDirectory) { throw 'Supply -EosSdkDirectory to build the Epic channel.' }
$game = (Resolve-Path -LiteralPath $GameDirectory).ProviderPath
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($StageOnly -and $UpdateOnly) { throw 'Use a full staged build for a standalone demo folder.' }
if ($output -eq $project -or $output.StartsWith($project.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Select a release output directory outside the source repository.'
}
$ueZip = (Resolve-Path -LiteralPath $UE4SSZip).ProviderPath
$ueHash = '251ad0d1381a241750e036f5918cbf2b5d7ec58ebc608cb2dd09d459d0c81e45'
if ((Get-FileHash -LiteralPath $ueZip).Hash -ne $ueHash) { throw 'UE4SS v4.0.0 release archive checksum mismatch.' }
$shipping = Join-Path $game 'SquirrelGame/Binaries/Win64/SquirrelGame-Win64-Shipping.exe'
if ((Get-FileHash -LiteralPath $shipping).Hash -ne '30baa04a23ba6e374cd849c6e250d1bf65729021dac332447736f52f006a06da') {
    throw 'This release targets a different Squirreled Away shipping executable.'
}
[void][IO.Directory]::CreateDirectory($output)
$archiveName = 'GoNuts-' + $Channel + '-Windows-x64' + $(if ($UpdateOnly) {'-Update'}) + '.zip'
$archivePath = Join-Path $output $archiveName
if ($StageOnly) {
    if (Get-ChildItem -LiteralPath $output -Force | Select-Object -First 1) { throw 'Select an empty demo output directory.' }
    $stage = $output
} else {
    if (Test-Path -LiteralPath $archivePath) { throw 'A release zip already exists here. Select a new output directory for this build.' }
    $stage = Join-Path $output ('staging-' + [Guid]::NewGuid().ToString('N'))
}
$runtime = Join-Path $stage 'runtime'
$binaryDir = Join-Path $runtime 'SquirrelGame/Binaries/Win64'
[void][IO.Directory]::CreateDirectory($runtime)

function Copy-ReleaseFile([string]$Source, [string]$Destination) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Destination))
    [IO.File]::Copy($Source, $Destination, $false)
}

if (!$UpdateOnly) {
# Source the original staging manifest and the five observed cooked containers.
# No directory tree from an installed game, profile or analysis project is copied wholesale.
$looseList = Get-Content -LiteralPath (Join-Path $game 'Manifest_NonUFSFiles_Win64.txt')
foreach ($line in $looseList) {
    $relative = ($line -split "`t", 2)[0]
    if ($relative -eq 'SquirrelGame.exe') { continue }
    if ($relative -notmatch '^(Engine|SquirrelGame)/(Binaries|Content)/' -or $relative -match '(\.\.|:|\\)') {
        throw "Unexpected shipped manifest path: $relative"
    }
    if ($StageOnly -and $Channel -eq 'direct' -and
        ($relative -match '^Engine/Binaries/(ThirdParty/CEF3/|Win64/EpicWebHelper\.exe$)' -or
         $relative -match '^SquirrelGame/Content/Movies/(Far Seas|Game Studio Logo|Splash2)')) {
        continue
    }
    Copy-ReleaseFile (Join-Path $game $relative) (Join-Path $runtime $relative)
}
foreach ($name in @('global.utoc','global.ucas','SquirrelGame-Windows.utoc','SquirrelGame-Windows.ucas','SquirrelGame-Windows.pak')) {
    $relative = "SquirrelGame/Content/Paks/$name"
    Copy-ReleaseFile (Join-Path $game $relative) (Join-Path $runtime $relative)
}

$package = [IO.Compression.ZipFile]::OpenRead($ueZip)
try {
    foreach ($name in @('dwmapi.dll', 'ue4ss/LICENSE', 'ue4ss/UE4SS-settings.ini', 'ue4ss/UE4SS.dll',
                        'ue4ss/UE4SS_SDK_Backends/UE4SS.json', 'ue4ss/Mods/shared/UEHelpers/UEHelpers.lua')) {
        $entry = $package.GetEntry($name)
        if (!$entry) { throw "Upstream UE4SS archive lacks $name" }
        $path = Join-Path $binaryDir $name
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $false)
    }
} finally { $package.Dispose() }
}
$modPath = Join-Path $binaryDir 'ue4ss/Mods'
if ($UpdateOnly) { [void][IO.Directory]::CreateDirectory($modPath) }
[IO.File]::WriteAllText((Join-Path $modPath 'mods.txt'), "GoNuts : 1`r`n")
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $project 'mod/Scripts') -Filter '*.lua' -File)) {
    Copy-ReleaseFile $file.FullName (Join-Path $modPath ('GoNuts/Scripts/' + $file.Name))
}

$sources = @('README.md','THIRD-PARTY-NOTICES.md','Play.ps1','launcher/GoNuts.cs','ui/WinterHud.cs','ui/Build-Branch.ps1',
    'platform/Accounts.cs','platform/SteamAccount.cs','platform/EpicAccount.cs','platform/channel.txt','progression/Skills.cs')
$sources += Get-ChildItem -LiteralPath (Join-Path $project 'ui') -Filter 'Branch*.cs' -File | ForEach-Object { 'ui/' + $_.Name }
$sources += Get-ChildItem -LiteralPath (Join-Path $project 'network') -Filter '*.cs' -File | ForEach-Object { 'network/' + $_.Name }
foreach ($name in $sources) { Copy-ReleaseFile (Join-Path $project $name) (Join-Path $stage $name) }
[IO.File]::WriteAllText((Join-Path $stage 'platform/channel.txt'), "$Channel`n")
& (Join-Path $stage 'Play.ps1') -BuildOnly -OutputDirectory $stage -EosSdkDirectory $EosSdkDirectory
if ($EosSdkDirectory) {
    foreach ($notice in @('license.txt','ThirdPartySoftwareNotice.txt')) {
        $source = Join-Path $EosSdkDirectory $notice
        if (Test-Path -LiteralPath $source) { Copy-ReleaseFile $source (Join-Path $stage "platform/$notice") }
    }
}
foreach ($name in @('GoNuts.exe','ui/WinterHud.exe','ui/Branch.exe','network/ForestRoom.exe','platform/Accounts.exe',
                   'runtime/SquirrelGame/Binaries/Win64/ue4ss/Mods/GoNuts/Scripts/main.lua')) {
    if (![IO.File]::Exists((Join-Path $stage $name))) { throw "Missing release output $name" }
}
if ($StageOnly) {
    [pscustomobject]@{Stage=$stage;Launcher=(Join-Path $stage 'GoNuts.exe')}
    return
}

$partial = Join-Path $output ('archive-' + [Guid]::NewGuid().ToString('N') + '.partial')
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $partial, [IO.Compression.CompressionLevel]::Fastest, $false)
if ((Get-Item -LiteralPath $partial).Length -ge 2GB) { throw 'The package exceeds the single release-asset size limit.' }

# Read all entries back and compare their SHA-256 to the staged files.
$archive = [IO.Compression.ZipFile]::OpenRead($partial)
$digest = [Security.Cryptography.SHA256]::Create()
try {
    $files = @(Get-ChildItem -LiteralPath $stage -Recurse -File)
    $entries = @($archive.Entries | Where-Object Name)
    if ($files.Count -ne $entries.Count) { throw 'Package entry count differs from staging.' }
    foreach ($entry in $entries) {
        $stagedPath = Join-Path $stage $entry.FullName
        $stream = $entry.Open()
        try { $hash = [BitConverter]::ToString($digest.ComputeHash($stream)).Replace('-','') }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath $stagedPath).Hash) { throw "Archive verification failed for $($entry.FullName)" }
    }
} finally { $digest.Dispose(); $archive.Dispose() }
[IO.File]::Move($partial, $archivePath)
$checksum = (Get-FileHash -LiteralPath $archivePath).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$archivePath.sha256", "$checksum  $archiveName`n")
[pscustomobject]@{ Archive=$archivePath; SHA256=$checksum; Stage=$stage; Files=$files.Count; Bytes=(Get-Item -LiteralPath $archivePath).Length }
