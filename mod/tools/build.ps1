[CmdletBinding()]
param(
  [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/REPO',
  [string]$RepoLibPath,
  [string]$BepInExCore,
  [string]$PreparedAssets,
  [string]$Blender,
  [string]$OutputDirectory,
  [string]$FFmpeg,
  [switch]$IncludeCoop = $true,
  [switch]$PublicReferences
)
$ErrorActionPreference = 'Stop'

$source = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$manifest = Get-Content -Raw -LiteralPath (Join-Path $source 'mod/packaging/manifest.json') | ConvertFrom-Json
if (!$PreparedAssets -and $IncludeCoop -and $manifest.version_number -in @('0.2.15', '0.2.16', '0.2.17')) {
  $PreparedAssets = Join-Path $source 'production/meshy-regeneration-v2/throne-owner-0.2.12/prepared-assets'
  if (!(Test-Path -LiteralPath $PreparedAssets -PathType Container)) { throw "Missing 0.2.12 assets: $PreparedAssets" }
}
if (!$OutputDirectory) { $OutputDirectory = Join-Path $source 'dist' }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ($PublicReferences -and ($PSBoundParameters.ContainsKey('GameRoot') -or $RepoLibPath -or $BepInExCore)) {
  throw 'Choose either -PublicReferences or local dependency paths.'
}
if ((!$PublicReferences -and !$RepoLibPath) -or (!$PreparedAssets -and (!$Blender -or !$FFmpeg))) {
  $documents = [Environment]::GetFolderPath('MyDocuments')
  $reference = Join-Path $documents 'ChatGPT/repo/repo-modding'
}
if (!$PublicReferences -and !$RepoLibPath) {
  $RepoLibPath = Join-Path $reference '.cache/Obruchnik-dev/BepInEx/plugins/Zehs-REPOLib/REPOLib.dll'
}
if (!$PreparedAssets -and (!$Blender -or !$FFmpeg)) {
  $toolchain = Get-Content -Raw -LiteralPath (Join-Path $reference '.tools/toolchain.local.json') | ConvertFrom-Json
  if (!$Blender) { $Blender = $toolchain.blender }
  if (!$FFmpeg) { $FFmpeg = $toolchain.ffmpeg }
}

[IO.Directory]::CreateDirectory($OutputDirectory) | Out-Null
$archive = Join-Path $OutputDirectory ("{0}-{1}.zip" -f $manifest.name,$manifest.version_number)
if (Test-Path -LiteralPath $archive) { throw "Archive already exists: $archive" }
$work = Join-Path $OutputDirectory ('.build-' + [Guid]::NewGuid().ToString('N'))
$package = Join-Path $work 'package'
$plugin = Join-Path $package 'plugins/BoobeesValuables'
[IO.Directory]::CreateDirectory($plugin) | Out-Null

if ($PreparedAssets) {
  $PreparedAssets = (Resolve-Path -LiteralPath $PreparedAssets).Path
  foreach ($id in @('01-honey-tin','03-hive-radio','04-honeycomb-lantern','05-boo-globe','06-cast-iron-boobee')) {
    if (!(Test-Path -LiteralPath (Join-Path $PreparedAssets "$id/model.bvb"))) { throw "Missing prepared asset: $id" }
  }
  Copy-Item -LiteralPath $PreparedAssets -Destination (Join-Path $plugin 'assets') -Recurse
} else {
  & $Blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python (Join-Path $PSScriptRoot 'export_assets.py') -- --root $source --output (Join-Path $plugin 'assets') --ffmpeg $FFmpeg
  if ($LASTEXITCODE -ne 0) { throw 'Blender export failed.' }
  Move-Item -LiteralPath (Join-Path $plugin 'geometry.json') -Destination (Join-Path $work 'geometry.json')
  if ($IncludeCoop) {
    $coop = Join-Path $source 'production/co-op-v1'
    & $Blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python (Join-Path $coop 'export_development_assets.py') -- --root $coop --output (Join-Path $plugin 'assets') --ffmpeg $FFmpeg
    if ($LASTEXITCODE -ne 0) { throw 'Coop valuable export failed.' }
  }
}
if ($IncludeCoop) {
  $catalogPath = Join-Path $plugin 'assets/coop/catalog.json'
  $catalog = Get-Content -Raw -LiteralPath $catalogPath | ConvertFrom-Json
  if ($catalog.items.Count -ne 5) { throw 'The release requires five additional valuables.' }
  foreach ($item in $catalog.items) {
    if (!(Test-Path -LiteralPath (Join-Path $plugin "assets/coop/$($item.id)/model.bvb"))) { throw "Missing coop model: $($item.id)" }
  }
  if (!(Test-Path -LiteralPath (Join-Path $plugin 'assets/coop/pop-bee/model.bvb'))) { throw 'Missing Boo Box toy.' }
}

$env:DOTNET_CLI_HOME = Join-Path $work 'dotnet'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
if ($PublicReferences) {
  $GameRoot = Join-Path $work 'references'
  & (Join-Path $PSScriptRoot 'restore-public-references.ps1') -Destination $GameRoot
  $RepoLibPath = Join-Path $GameRoot 'REPOLib.dll'
  $BepInExCore = Join-Path $GameRoot 'BepInEx/core'
}
$built = Join-Path $work 'compiled'
$arguments = @('build', (Join-Path $source 'mod/BoobeesValuables.csproj'), '-c', 'Release',
    "-p:GameRoot=$GameRoot", "-p:RepoLibPath=$RepoLibPath", '-p:NuGetAudit=false',
    '-p:UseSharedCompilation=false', '--no-incremental', '--ignore-failed-sources', '-o', $built)
if ($BepInExCore) { $arguments += "-p:BepInExCore=$BepInExCore" }
Push-Location $source
try {
  & dotnet @arguments
  if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed.' }
} finally { Pop-Location }
Copy-Item -LiteralPath (Join-Path $built 'BoobeesValuables.dll') -Destination $plugin
foreach ($file in @('manifest.json','icon.png','README.md')) {
  Copy-Item -LiteralPath (Join-Path $source "mod/packaging/$file") -Destination $package
}
Copy-Item -LiteralPath (Join-Path $source 'mod/packaging/images') -Destination $package -Recurse
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($package,$archive,[IO.Compression.CompressionLevel]::Optimal,$false)
Get-FileHash -LiteralPath $archive
