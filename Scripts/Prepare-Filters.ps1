$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$work = Join-Path ([IO.Path]::GetTempPath()) ("hm-native-" + [Guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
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
