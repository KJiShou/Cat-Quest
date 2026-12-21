# Only the local demo emulator can accept the synthetic Google identity below.
function New-CloudFixture {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Project)
    $ErrorActionPreference="Stop"
    $id=[Guid]::NewGuid().ToString("N")
    $file=Join-Path ([IO.Path]::GetTempPath()) ("cq-"+$id+".codes")
    $previous=$env:FIRESTORE_EMULATOR_HOST
    try {
        $env:FIRESTORE_EMULATOR_HOST="127.0.0.1:8080"
        $email="unity-$id@example.com"
        $identity=@{sub=$email;email=$email;email_verified=$true} | ConvertTo-Json -Compress
        $body=@{requestUri="http://localhost";postBody="id_token=$([uri]::EscapeDataString($identity))&providerId=google.com";returnSecureToken=$true} | ConvertTo-Json -Compress
        $token=Invoke-RestMethod -Uri "http://127.0.0.1:9099/identitytoolkit.googleapis.com/v1/accounts:signInWithIdp?key=demo-only" -Method POST -ContentType "application/json" -Body $body
        node (Join-Path $Project "Firebase/functions/tools/issue.js") demo-catquest-sync 1 $file | Out-Null
        if($LASTEXITCODE -ne 0 -or !$token.idToken) {throw "Could not prepare emulator fixture."}
        return @{run=$id; code=(Get-Content -LiteralPath $file -Raw).Trim(); token=$token.idToken}
    } finally {
        $env:FIRESTORE_EMULATOR_HOST=$previous
        if(Test-Path -LiteralPath $file) {Remove-Item -LiteralPath $file}
    }
}

function Set-CloudTestEnvironment {
    if (!$env:ALLUSERSPROFILE) {$env:ALLUSERSPROFILE=$env:ProgramData}
    if (!$env:PUBLIC) {$env:PUBLIC=Join-Path (Split-Path -Parent $env:USERPROFILE) 'Public'}
    if (!$env:HOME) {$env:HOME=$env:USERPROFILE}
    if (!$env:COMPUTERNAME) {$env:COMPUTERNAME=[Environment]::MachineName}
    if (!$env:PROCESSOR_ARCHITECTURE) {$env:PROCESSOR_ARCHITECTURE="AMD64"}
    if (!$env:NUMBER_OF_PROCESSORS) {$env:NUMBER_OF_PROCESSORS=[Environment]::ProcessorCount}
}
