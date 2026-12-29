$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$env:CGO_ENABLED='1'
$env:CC='zig cc -target x86_64-windows-gnu'
Push-Location upstream
try {
    Copy-Item ../partylink.go ./partylink.go -Force
    Copy-Item ../profile_edit*.go internal/basic/ -Force
    go build -trimpath -p 3 -buildmode=c-shared -ldflags "-s -w" -o ../PartyCore.dll partylink.go embed_platforms.go embed_gamestats.go
    if($LASTEXITCODE){throw 'PartyCore build failed'}
} finally {Pop-Location}
./Build.ps1
./PartyLink.exe --test | Out-String
if($LASTEXITCODE){throw 'Self-test failed'}

