param([string]$Unity="C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe",
      [string]$Log="$env:TEMP\catquest-cloud-verify.log")
$ErrorActionPreference="Stop"
$project=Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'CloudSmoke/New-CloudFixture.ps1')
Set-CloudTestEnvironment
$fixture=New-CloudFixture -Project $project
$previousToken=$env:CQ_DEMO_TOKEN
$previousCode=$env:CQ_DEMO_CODE
$previousStore=$env:CATQUEST_TASK_TEST_STORE
try {
    $env:CQ_DEMO_TOKEN=$fixture.token
    $env:CQ_DEMO_CODE=$fixture.code
    $env:CATQUEST_TASK_TEST_STORE=Join-Path ([IO.Path]::GetTempPath()) ("cq-"+$fixture.run+"/test.json")
    $arguments="-batchmode -nographics -projectPath ""$project"" -executeMethod CloudSyncVerification.RunSuite -logFile ""$Log"""
    $proc=Start-Process -FilePath $Unity -WindowStyle Hidden -ArgumentList $arguments -PassThru
    if(!$proc.WaitForExit(1200000)) { $proc.Kill();throw "Unity verification timed out. See $Log" }
    if ($proc.ExitCode -ne 0 -or !(Select-String -LiteralPath $Log -Pattern "CLOUD_ACCOUNT_REGRESSION_PASS" -Quiet)) {
        Get-Content -LiteralPath $Log -Tail 35
        throw "Cloud integration verification failed. See $Log"
    }
    (Select-String -LiteralPath $Log -Pattern "CLOUD_WIRE|CLOUD_INTEGRATION_PASS|CLOUD_ACCOUNT_REGRESSION_PASS").Line
} finally {
    $env:CQ_DEMO_TOKEN=$previousToken
    $env:CQ_DEMO_CODE=$previousCode
    $env:CATQUEST_TASK_TEST_STORE=$previousStore
}
