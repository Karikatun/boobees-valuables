[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CloneDirectory,
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [switch]$Headless
)
$ErrorActionPreference='Stop'
$taskClone=(Resolve-Path -LiteralPath $CloneDirectory).Path
$taskEvidence=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($EvidenceDirectory)
if(Get-Process -Name REPO -ErrorAction SilentlyContinue){throw 'Close R.E.P.O. before running a private smoke test.'}
$taskMarker=Join-Path $taskClone '.obruchnik-dev-owned.json'
if(!(Test-Path -LiteralPath $taskMarker) -or (Get-Content -Raw -LiteralPath $taskMarker) -notmatch 'Boobees isolated full-game development'){throw 'Expected the owned Boobees test clone.'}
if($taskEvidence.StartsWith($taskClone+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Keep evidence outside the clone.'}
if(Test-Path -LiteralPath $taskEvidence){throw 'Use a fresh evidence directory for every run.'}
New-Item -ItemType Directory -Path $taskEvidence -Force | Out-Null
$taskData=Join-Path $env:USERPROFILE 'AppData/LocalLow/semiwork/Repo'
$taskBuild=Join-Path $taskEvidence 'build'
$env:DOTNET_CLI_HOME=Join-Path $taskBuild 'dotnet'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
foreach($taskProject in @(
    @{path='isolation/IsolationPatcher.csproj';output='isolation'},
    @{path='BoobeesSmoke.csproj';output='probe'})){
    & dotnet build (Join-Path $PSScriptRoot $taskProject.path) -c Release "-p:GameRoot=$taskClone" '-p:NuGetAudit=false' '-p:UseSharedCompilation=false' --ignore-failed-sources -o (Join-Path $taskBuild $taskProject.output) *> (Join-Path $taskEvidence ($taskProject.output+'-build.log'))
    if($LASTEXITCODE -ne 0){throw "Build failed: $($taskProject.path). See the evidence directory."}
}
$taskPatchers=Join-Path $taskClone 'BepInEx/patchers'
$taskOldPatcher=Join-Path $taskPatchers 'Obruchnik.TestIsolation.dll'
if(Test-Path -LiteralPath $taskOldPatcher){
    # One explicitly named file in a verified owned clone; retain its original bytes.
    Move-Item -LiteralPath $taskOldPatcher -Destination (Join-Path $taskEvidence 'old-Obruchnik.TestIsolation.dll')
}
Copy-Item -LiteralPath (Join-Path $taskBuild 'isolation/Boobees.TestIsolation.dll') -Destination (Join-Path $taskPatchers 'Boobees.TestIsolation.dll') -Force
Copy-Item -LiteralPath (Join-Path $taskBuild 'probe/BoobeesSmoke.dll') -Destination (Join-Path $taskClone 'BepInEx/plugins/BoobeesSmoke.dll') -Force
$taskAllowed=@('BoobeesSmoke.dll','BoobeesValuables/BoobeesValuables.dll','Zehs-REPOLib/REPOLib.dll')
$taskPlugins=Join-Path $taskClone 'BepInEx/plugins'
foreach($taskFile in (Get-ChildItem -LiteralPath $taskPlugins -File -Recurse -Filter '*.dll')){
    $taskRelative=[IO.Path]::GetRelativePath($taskPlugins,$taskFile.FullName).Replace('\','/')
    if($taskRelative -notin $taskAllowed){throw "Unexpected plugin in the private test clone: $taskRelative"}
}
if(@(Get-ChildItem -LiteralPath $taskPatchers -Filter '*.dll' -File -Recurse | Where-Object Name -ne 'Boobees.TestIsolation.dll').Count){throw 'Unexpected preloader patcher in the test clone.'}
function Original-Files {
    @(Get-ChildItem -LiteralPath $taskData -File -Recurse |
        Where-Object { $_.Extension -in '.es3','.bak','.tmp','.json' -and $_.Name -ne 'RemoteConfigCache.json' -and
            !$_.FullName.StartsWith((Join-Path $taskData 'Unity')+'\',[StringComparison]::OrdinalIgnoreCase) -and
            !$_.FullName.StartsWith((Join-Path $taskData 'Cache')+'\',[StringComparison]::OrdinalIgnoreCase) } |
        Sort-Object FullName | ForEach-Object {[pscustomobject]@{
            path=[IO.Path]::GetRelativePath($taskData,$_.FullName)
            sha256=(Get-FileHash -LiteralPath $_.FullName).Hash
        }})
}
$taskBefore=Original-Files
$taskBefore | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $taskEvidence 'original-before.json')
foreach($taskFile in $taskBefore){
    $taskDestination=Join-Path (Join-Path $taskEvidence 'original-backup') $taskFile.path
    New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($taskDestination)) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $taskData $taskFile.path) -Destination $taskDestination
    if((Get-FileHash -LiteralPath $taskDestination).Hash -ne $taskFile.sha256){throw 'Original backup differs.'}
}
if(Get-Process -Name REPO -ErrorAction SilentlyContinue){throw 'A game started during preparation; private run cancelled.'}
$taskArgs=@('-force-d3d11','-screen-fullscreen','0','-screen-width','1200','-screen-height','900',
    '-boobees-test-root',('"{0}"' -f $taskClone),'-boobees-smoke',('"{0}"' -f $taskEvidence),
    '-logFile',('"{0}"' -f (Join-Path $taskEvidence 'player.log')))
if($Headless){$taskArgs+=@('-batchmode','-nographics')}
$taskProcess=Start-Process -FilePath (Join-Path $taskClone 'REPO.exe') -WorkingDirectory $taskClone -ArgumentList $taskArgs -WindowStyle Hidden -PassThru
$taskProcess.Id | Set-Content -LiteralPath (Join-Path $taskEvidence 'pid.txt')
$taskDeadline=[DateTimeOffset]::UtcNow.AddMinutes(6)
while(!$taskProcess.WaitForExit(1000) -and [DateTimeOffset]::UtcNow -lt $taskDeadline){}
$taskTimedOut=!$taskProcess.HasExited
if($taskTimedOut){$taskProcess.Kill();$taskProcess.WaitForExit()}
$taskAfter=Original-Files
$taskAfter | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $taskEvidence 'original-after.json')
$taskDifference=@(Compare-Object $taskBefore $taskAfter -Property path,sha256)
$taskReceipt=Get-Content -LiteralPath (Join-Path $taskClone 'isolation-preloader.txt')
Copy-Item -LiteralPath (Join-Path $taskClone 'isolation-preloader.txt') -Destination (Join-Path $taskEvidence 'isolation-preloader.txt')
$taskSuccess=$false
if(Test-Path -LiteralPath (Join-Path $taskEvidence 'smoke.json')){$taskSuccess=(Get-Content -Raw -LiteralPath (Join-Path $taskEvidence 'smoke.json') | ConvertFrom-Json).success -eq $true}
$taskIsolated=$taskReceipt -contains 'version=2' -and $taskReceipt -contains ('pid='+$taskProcess.Id) -and
    $taskReceipt -contains ('persistentDataPath='+(Join-Path $taskClone 'userdata')) -and $taskReceipt -contains 'playerPrefs=13'
[ordered]@{success=$taskSuccess -and $taskIsolated -and !$taskDifference.Count -and !$taskTimedOut -and $taskProcess.ExitCode -eq 0;isolationVerified=$taskIsolated;checkedOriginalFiles=$taskBefore.Count;originalDataUnchanged=$taskDifference.Count -eq 0;differences=$taskDifference;timedOut=$taskTimedOut;exitCode=$taskProcess.ExitCode} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $taskEvidence 'run.json')
if($taskDifference.Count){throw 'Private test changed original data. Retained exact pre-run backups; inspect before any further run.'}
if(!$taskSuccess -or !$taskIsolated -or $taskTimedOut -or $taskProcess.ExitCode -ne 0){throw 'Private smoke failed; inspect the retained logs.'}
Get-Content -LiteralPath (Join-Path $taskEvidence 'run.json')
