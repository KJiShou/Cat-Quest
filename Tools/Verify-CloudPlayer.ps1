# Isolated developer player. No production configuration, authored scenes or real user saves.
[CmdletBinding()]
param(
    [ValidateSet("Android","Win64","OSXUniversal","iOS")][string]$Platform="Android",
    [string]$Unity="C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe",
    [ValidatePattern('^(emulator-\d+|127\.0\.0\.1:\d+)$')][string]$Emulator="emulator-5582",
    [string]$Staging,
    [string]$WithWindows,
    [switch]$SkipBuild,
    [switch]$BuildOnly
)
$ErrorActionPreference="Stop"
$project=Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'CloudSmoke/New-CloudFixture.ps1')
Set-CloudTestEnvironment
if($WithWindows -and $Platform -ne 'Android') {throw 'Use -WithWindows with an Android staging directory.'}
if (!$Staging) { $Staging=Join-Path $env:TEMP "CatQuest-CloudTest-$Platform" }
$Staging=[IO.Path]::GetFullPath($Staging)
$marker=Join-Path $Staging ".isolated-cloud-test"
if (Test-Path -LiteralPath $Staging) {
    if (!(Test-Path -LiteralPath $marker) -or $Staging -eq $project) {throw "Choose an empty test directory."}
} else {
    New-Item -ItemType Directory -Path $Staging | Out-Null
    Set-Content -LiteralPath $marker -Value 'Use isolated test data only'
}

if(!$SkipBuild) {
    foreach($dir in @("Assets/Scripts","Assets/Plugins","Assets/Spine","ProjectSettings","Packages")) {
        $source=Join-Path $project $dir
        $destination=Join-Path $Staging $dir
        robocopy $source $destination /E /XJ /R:1 /W:1 /MT:4 /NFL /NDL /NJH /NJS /NP | Out-Null
        if($LASTEXITCODE -ge 8) {throw "Could not stage $dir."}
    }
    # Reuse the exact git revision pinned by the Unity project's manifest.
    # This avoids requiring a second GitHub download for a disposable player.
    $manifest=Get-Content -LiteralPath (Join-Path $project 'Packages/manifest.json') -Raw | ConvertFrom-Json
    $revision=$manifest.dependencies.'com.gilzoide.sqlite-net'.Split('#')[-1]
    if($revision -match '^[0-9a-f]{40}$') {
        $cached=Join-Path $project ('Library/PackageCache/com.gilzoide.sqlite-net@'+$revision.Substring(0,12))
        $embedded=Join-Path $Staging 'Packages/com.gilzoide.sqlite-net'
        if((Test-Path -LiteralPath $cached) -and !(Test-Path -LiteralPath $embedded)) {
            Copy-Item -LiteralPath $cached -Destination $embedded -Recurse
        }
    }
    $editor=Join-Path $Staging "Assets/Editor"
    New-Item -ItemType Directory -Path $editor -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $project "Assets/Editor/Mobile/CloudMobileBuild.cs"),(Join-Path $PSScriptRoot "CloudSmoke/CloudSmokeBuild.cs") -Destination $editor
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "CloudSmoke/CloudSmokePlayer.cs") -Destination "$Staging/Assets"
    Get-ChildItem -LiteralPath (Join-Path $project "Assets/Packages/2D SD Monster Pack/Scripts") -Filter "*.cs" -File |
        Copy-Item -Destination "$Staging/Assets"
    $log=Join-Path $Staging "$Platform-build.log"
    $arguments="-batchmode -nographics -quit -buildTarget $Platform -projectPath ""$Staging"" -executeMethod CloudSmokeBuild.Build -logFile ""$log"""
    $process=Start-Process -FilePath $Unity -WindowStyle Hidden -ArgumentList $arguments -PassThru
    $process.WaitForExit()
    $expected=@{Win64='StandaloneWindows64';OSXUniversal='StandaloneOSX';Android='Android';iOS='iOS'}[$Platform]
    if($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -Pattern "^CLOUD_BUILD_PASS $expected$" -Quiet)) {
        throw "Isolated build failed. See $log"
    }
    if($Platform -eq 'iOS') {
        if(!(Select-String -LiteralPath $log -Pattern '^CLOUD_IOS_EXPORT_PASS$' -Quiet)) {
            throw "Xcode export validation failed. See $log"
        }
        Write-Output 'CLOUD_IOS_EXPORT_PASS'
    }
    Write-Output "CLOUD_BUILD_PASS $Platform"
}
if($BuildOnly -or $Platform -in @("OSXUniversal","iOS")) {return}

function Invoke-CloudAndroidCheck {
    param([string]$data,[string]$run)
    $adb=Join-Path (Split-Path -Parent $Unity) "Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
    if($Emulator.StartsWith("127.0.0.1:")) { & $adb connect $Emulator }
    if ((& $adb -s $Emulator shell getprop ro.kernel.qemu).Trim() -ne "1") {throw "Target is not a test emulator."}
    $appId="com.catquest.cloudtest"
    $apk=Join-Path $Staging "Checks/CloudVerification.apk"
    & $adb -s $Emulator reverse tcp:5001 tcp:5001
    if($LASTEXITCODE -ne 0) {throw "Could not route the local Functions emulator."}
    $inputFile=Join-Path $Staging "$run.json"
    try {
        & $adb -s $Emulator install -r $apk
        if($LASTEXITCODE -ne 0) {throw "APK installation failed."}
        $destination="/sdcard/Android/data/$appId/files"
        & $adb -s $Emulator shell mkdir -p $destination
        [IO.File]::WriteAllText($inputFile,$data)
        & $adb -s $Emulator push $inputFile "$destination/cloud-test.json"
        if($LASTEXITCODE -ne 0){throw "Could not send the local test fixture."}
        $activity=(& $adb -s $Emulator shell cmd package resolve-activity --brief $appId | Select-Object -Last 1).Trim()
        if(!$activity.StartsWith($appId+"/")){throw "No test activity found."}
        & $adb -s $Emulator shell am start -W -n $activity
        $until=[DateTime]::UtcNow.AddMinutes(6)
        do {
            $log=(& $adb -s $Emulator logcat -d -t 2000 Unity:I '*:S' | Select-String 'CLOUD_').Line
            if ($log -match "CLOUD_DEVICE_PASS $run") { $log | Select-Object -Last 5;return }
            if ($log -match "CLOUD_DEVICE_FAIL $run") { $log | Select-Object -Last 5;throw "Android verification failed." }
            Start-Sleep -Seconds 2
        } while([DateTime]::UtcNow -lt $until)
        throw "Android verification timed out."
    } finally {
        if(Test-Path -LiteralPath $inputFile) {Remove-Item -LiteralPath $inputFile}
        & $adb -s $Emulator reverse --remove tcp:5001
    }
}

$fixture=New-CloudFixture -Project $project
$run=$fixture.run
if($Platform -eq "Android" -and !$WithWindows) {
    Invoke-CloudAndroidCheck ($fixture|ConvertTo-Json -Compress) $run
    return
}

$root=$Staging
if($WithWindows) {
    $root=[IO.Path]::GetFullPath($WithWindows)
    if(!(Test-Path -LiteralPath (Join-Path $root ".isolated-cloud-test"))) {
        throw "Use a Windows test build produced by this script."
    }
    $fixture.role="windows"
}
$app=Join-Path $root "Checks/CloudVerification.exe"
$folder=Join-Path $env:USERPROFILE "AppData/LocalLow/CatQuestCloudTest/CloudVerification"
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$inputFile=Join-Path $folder "cloud-test.json"
$log=Join-Path $root "win64-player.log"
[IO.File]::WriteAllText($inputFile,($fixture | ConvertTo-Json -Compress))
$player=$null
try {
    $player=Start-Process -FilePath $app -WindowStyle Hidden -ArgumentList "-batchmode -nographics -logFile ""$log""" -PassThru
    if($WithWindows) {
        $fixture.role="android"
        Invoke-CloudAndroidCheck ($fixture | ConvertTo-Json -Compress) $run
    }
    if(!$player.WaitForExit(360000)) {throw "Windows verification timed out."}
    (Select-String -LiteralPath $log -Pattern "CLOUD_").Line
    if ($player.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -Pattern "CLOUD_DEVICE_PASS $run" -Quiet)) {
        throw "Windows verification failed. See $log"
    }
    if ($WithWindows -and !(Select-String -LiteralPath $log -Pattern "CLOUD_PAIR_PASS windows" -Quiet)) {
        throw "Rebuild both test players to enable paired checks."
    }
} finally {
    if($player -and !$player.HasExited) {$player.Kill()}
    if(Test-Path -LiteralPath $inputFile) {Remove-Item -LiteralPath $inputFile}
}
