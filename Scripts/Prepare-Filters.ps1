$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$work = Join-Path ([IO.Path]::GetTempPath()) ("hm-native-" + [Guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
    $zip = Join-Path $work 'divert.zip'
    Invoke-WebRequest 'https://github.com/basil00/WinDivert/releases/download/v2.2.2/WinDivert-2.2.2-A.zip' -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne '63cb41763bb4b20f600b6de04e991a9c2be73279e317d4d82f237b150c5f3f15') { throw 'Unexpected WinDivert package' }
    Expand-Archive $zip $work
    $driver = Get-ChildItem $work -Recurse -Filter WinDivert64.sys | Where-Object { $_.Directory.Name -eq 'x64' } | Select-Object -First 1
    if ((Get-AuthenticodeSignature $driver.FullName).Status -ne 'Valid') { throw 'Driver signature check failed' }
    $out = New-Item -ItemType Directory -Force 'publish/win-x64/PortFilter'
    Copy-Item $driver.FullName, (Join-Path $driver.DirectoryName 'WinDivert.dll') $out.FullName
    Copy-Item (Join-Path $driver.Directory.Parent.FullName 'LICENSE') $out.FullName
    Get-ChildItem $out.FullName | Get-FileHash | Format-List
    $rev = '375f99ef9fb4999d778b57bbeece171b3fa9fba6'
    $ndpi = Join-Path $work 'ndpi'
    git init -q $ndpi
    git -C $ndpi -c core.autocrlf=false fetch --depth=1 https://github.com/ntop/nDPI.git $rev
    if ($LASTEXITCODE -ne 0) { throw 'nDPI fetch failed' }
    git -C $ndpi -c core.autocrlf=false checkout -q --detach $rev
    if ((git -C $ndpi rev-parse HEAD) -ne $rev) { throw 'nDPI source mismatch' }
    $env:MSYSTEM = 'UCRT64'
    $env:CHERE_INVOKING = '1'
    $env:NDPI_SOURCE = $ndpi
    $bash = 'C:\msys64\usr\bin\bash.exe'
    if ($env:GITHUB_ACTIONS -eq 'true') {
        & $bash -lc 'pacman --noconfirm --needed -Sy make autoconf automake-wrapper automake1.18 libtool mingw-w64-ucrt-x86_64-gcc mingw-w64-ucrt-x86_64-pkgconf mingw-w64-ucrt-x86_64-libpcap'
        if ($LASTEXITCODE -ne 0) { throw 'MSYS2 dependencies failed' }
    }
    & $bash -lc 'tr -d "\r" <Scripts/Build-Classifier.sh | bash -s -- "$(cygpath -u "$NDPI_SOURCE")"'
    if ($LASTEXITCODE -ne 0) { throw 'Native classification test failed' }
    Copy-Item THIRD-PARTY-NOTICES.md 'publish/win-x64/'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
