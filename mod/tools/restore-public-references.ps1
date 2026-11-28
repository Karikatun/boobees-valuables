# Restores compile-time references for the 0.2.16 plugin into a new build directory.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Get-PinnedArchive([string]$Name, [string]$Uri, [string]$Sha256) {
    $path = Join-Path $Destination "$Name.zip"
    Invoke-WebRequest -Uri $Uri -OutFile $path -TimeoutSec 120
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $Sha256) {
        throw "SHA-256 mismatch for $Name from $Uri"
    }
    return [IO.Compression.ZipFile]::OpenRead($path)
}

function Copy-Entries($Archive, [string]$Prefix, [string[]]$Libraries, [string]$Directory) {
    try {
        [IO.Directory]::CreateDirectory($Directory) | Out-Null
        foreach ($library in $Libraries) {
            $entry = $Archive.GetEntry("$Prefix/$library.dll")
            if (!$entry) { throw "Missing reference $Prefix/$library.dll" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $Directory "$library.dll"))
        }
    } finally {
        $Archive.Dispose()
    }
}

$managed = Join-Path $Destination 'REPO_Data/Managed'
$core = Join-Path $Destination 'BepInEx/core'
[IO.Directory]::CreateDirectory($Destination) | Out-Null
$nuget = 'https://api.nuget.org/v3-flatcontainer'
$game = Get-PinnedArchive 'game' "$nuget/r.e.p.o.gamelibs.steam/0.4.4-ngd.0/r.e.p.o.gamelibs.steam.0.4.4-ngd.0.nupkg" '6DB2E05B1FF27FC97E458FA01E2560F31B20193964C988F9DFD3CAFB64CDC3E4'
Copy-Entries $game 'ref/netstandard2.1' @('Assembly-CSharp','PhotonUnityNetworking','PhotonRealtime','Photon3Unity3D') $managed

$unity = Get-PinnedArchive 'unity' 'https://nuget.bepinex.dev/v3/package/unityengine.modules/6000.3.17/unityengine.modules.6000.3.17.nupkg' '6851E01977C1CAC349C4BFEB6817D85CCD7601BFF69541F2BCEFB25137C908F8'
Copy-Entries $unity 'lib/netstandard2.0' @(
    'UnityEngine','UnityEngine.CoreModule','UnityEngine.PhysicsModule','UnityEngine.AudioModule',
    'UnityEngine.ImageConversionModule','UnityEngine.JSONSerializeModule','UnityEngine.AIModule',
    'UnityEngine.UnityWebRequestModule','UnityEngine.UnityWebRequestAudioModule'
) $managed

$json = Get-PinnedArchive 'json' "$nuget/newtonsoft.json/13.0.4/newtonsoft.json.13.0.4.nupkg" 'F09081D457405BAF35A973FA0C50D6BF272ED683F2568C5A620A49DA952F6529'
Copy-Entries $json 'lib/netstandard2.0' @('Newtonsoft.Json') $managed
$bep = Get-PinnedArchive 'bepinex' 'https://thunderstore.io/package/download/BepInEx/BepInExPack/5.4.2305/' 'F99B6302B6BDCA5BAB26F275C261CCA448B29BBAC34EAA5CBEBB42C4246FB244'
Copy-Entries $bep 'BepInExPack/BepInEx/core' @('BepInEx','0Harmony','Mono.Cecil') $core
$repolib = Get-PinnedArchive 'repolib' "$nuget/zehs.repolib/4.5.1/zehs.repolib.4.5.1.nupkg" '9ED860575F587981866EB6DA3612DBA257F6706F1AD2820317724C8B2D3931DE'
Copy-Entries $repolib 'lib/netstandard2.1' @('REPOLib') $Destination

# GameLibs 0.4.4 predates Unity 6. The shipped 0.2.16 plugin calls OverrideMaterial
# with PhysicsMaterial. Update that signature only in our temporary reference assembly.
Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
$gamePath = Join-Path $managed 'Assembly-CSharp.dll'
$reader = [Mono.Cecil.ReaderParameters]::new()
$reader.InMemory = $true
$gameModule = [Mono.Cecil.ModuleDefinition]::ReadModule($gamePath, $reader)
$physics = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed 'UnityEngine.PhysicsModule.dll'))
try {
    $old = 'System.Void PhysGrabObject::OverrideMaterial(UnityEngine.PhysicMaterial,System.Single)'
    $methods = @($gameModule.GetType('PhysGrabObject').Methods | Where-Object FullName -eq $old)
    $material = $physics.GetType('UnityEngine.PhysicsMaterial')
    if ($methods.Count -ne 1 -or !$material) { throw 'Unexpected game or Unity physics API in the pinned packages.' }
    $methods[0].Parameters[0].ParameterType = $gameModule.ImportReference($material)
    $gameModule.Write($gamePath)
} finally {
    $gameModule.Dispose()
    $physics.Dispose()
}
