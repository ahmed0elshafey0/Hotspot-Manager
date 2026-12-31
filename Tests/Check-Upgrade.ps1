# Run only on an ephemeral hosted Windows runner. No driver installation or sharing.
param([Parameter(Mandatory)][string]$Compiler, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'Only disposable GitHub-hosted Windows runners are supported'
}
$work = Join-Path $env:RUNNER_TEMP "RoutePilot-$([guid]::NewGuid())"
$target = Join-Path $work 'app'
$profileDir = Join-Path $env:LOCALAPPDATA 'HotspotManager'
$fixture = Join-Path $profileDir 'upgrade-marker.json'
New-Item -Type Directory -Path $work | Out-Null
New-Item -Type Directory -Path $profileDir -Force | Out-Null
if (Test-Path $fixture) { throw 'Unexpected profile marker' }
$script = Get-Content Installer/HotspotManager.iss -Raw
# Test two version numbers with the production file and registry directives.
# Strip the external prerequisite and run hooks in temporary copies only.
$script = $script.Substring(0,$script.IndexOf('[Run]')).Replace('Compression=lzma2','Compression=none')
$script = $script.Replace('..\Assets\',"$PWD\Assets\").Replace('..\publish\',"$PWD\publish\")
$script = $script.Replace('RoutePilot.Logon', "RoutePilot.Test.$([guid]::NewGuid())")
$testSource = Join-Path $work 'test.iss'
$script | Set-Content -Path $testSource -Encoding utf8BOM
function Install-TestBuild([string]$Number) {
    & $Compiler '/Q' "/O$work" "/DMyAppVersion=$Number" $testSource
    if ($LASTEXITCODE) { throw "Compile failed $Number" }
    $p = Start-Process -FilePath "$work\Setup_$Number.exe" -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=`"$target`"" -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Install failed $Number ($($p.ExitCode))" }
}
Install-TestBuild '1.0.65'
'{"InterfaceTheme":"mint","GatewayAddress":"192.168.1.160"}' | Set-Content $fixture
$before = (Get-FileHash $fixture).Hash
$settings = @(Get-ChildItem $profileDir -Filter '*.json' -File | Get-FileHash)
Install-TestBuild $Version
if ((Get-FileHash $fixture).Hash -ne $before) { throw 'Profile marker changed' }
foreach ($file in $settings) {
    if ((Get-FileHash $file.Path).Hash -ne $file.Hash) { throw "Changed user file $($file.Path)" }
}
if ((Get-FileHash "$target\HotspotManager.exe").Hash -ne (Get-FileHash 'publish\win-x64\HotspotManager.exe').Hash) {
    throw 'Unexpected installed executable'
}
Write-Host "Upgrade fixture preserved $($settings.Count) user files. Driver check and launch excluded."

# Exercise a lower installer version with the same payload. No old executable is launched.
Install-TestBuild '1.0.65'
foreach ($file in $settings) {
    if ((Get-FileHash $file.Path).Hash -ne $file.Hash) { throw "Downgrade changed user file $($file.Path)" }
}
Write-Host "Lower-version installer fixture preserved $($settings.Count) user files."

# Only the temporary install is removed. No production profile or driver hooks.
$uninstaller = @(Get-ChildItem -LiteralPath $target -Filter 'unins*.exe' -File)
if ($uninstaller.Count -ne 1) { throw 'Missing or ambiguous test uninstaller' }
$remove = Start-Process -FilePath $uninstaller[0].FullName -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
if ($remove.ExitCode -ne 0 -or (Test-Path "$target\HotspotManager.exe")) { throw 'Uninstall fixture failed' }
foreach ($file in $settings) {
    if ((Get-FileHash $file.Path).Hash -ne $file.Hash) { throw "Uninstall changed user file $($file.Path)" }
}
Write-Host "Uninstall fixture removed application and preserved $($settings.Count) user files."
