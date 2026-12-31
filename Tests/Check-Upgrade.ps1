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
# Package distinct application builds with the same production file and registry directives.
# Strip the external prerequisite and run hooks in temporary copies only.
$script = $script.Substring(0,$script.IndexOf('[Run]')).Replace('Compression=lzma2','Compression=none')
$script = $script.Replace('..\Assets\',"$PWD\Assets\")
$script = $script.Replace('RoutePilot.Logon', "RoutePilot.Test.$([guid]::NewGuid())")
$testSource = Join-Path $work 'test.iss'
function Install-TestBuild([string]$Number,[string]$Root) {
    $script.Replace('..\publish\',"$Root\publish\") | Set-Content -Path $testSource -Encoding utf8BOM
    & $Compiler '/Q' "/O$work" "/DMyAppVersion=$Number" $testSource
    if ($LASTEXITCODE) { throw "Compile failed $Number" }
    $p = Start-Process -FilePath "$work\Setup_$Number.exe" -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=`"$target`"" -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Install failed $Number ($($p.ExitCode))" }
    if ((Get-FileHash "$target\HotspotManager.exe").Hash -ne (Get-FileHash "$Root\publish\win-x64\HotspotManager.exe").Hash) {
        throw "Unexpected installed executable for $Number"
    }
}
$previous = ([xml](Get-Content baseline/HotspotManager.csproj -Raw)).Project.PropertyGroup.Version
if ([version]$previous -ge [version]$Version -or
    (Get-FileHash 'baseline\publish\win-x64\HotspotManager.exe').Hash -eq (Get-FileHash 'publish\win-x64\HotspotManager.exe').Hash) {
    throw 'Expected distinct previous and current builds'
}
Install-TestBuild $previous "$PWD\baseline"
'{"InterfaceTheme":"mint","GatewayAddress":"192.168.1.160"}' | Set-Content $fixture
$before = (Get-FileHash $fixture).Hash
$settings = @(Get-ChildItem $profileDir -File | Where-Object { $_.Extension -in '.json','.db','.bak' } | Get-FileHash)
Install-TestBuild $Version "$PWD"
if ((Get-FileHash $fixture).Hash -ne $before) { throw 'Profile marker changed' }
foreach ($file in $settings) {
    if ((Get-FileHash $file.Path).Hash -ne $file.Hash) { throw "Changed user file $($file.Path)" }
}
Write-Host "Upgrade fixture preserved $($settings.Count) user files. Driver check and launch excluded."

# Restore the previous executable without opening the profile in the old application.
Install-TestBuild $previous "$PWD\baseline"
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
