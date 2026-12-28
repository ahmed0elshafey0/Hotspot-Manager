$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$work = Join-Path ([IO.Path]::GetTempPath()) ("hm-native-" + [Guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
    # Ship the unmodified data and its license separately, never run downloaded code.
    $data = 'publish/win-x64/Family'
    New-Item -ItemType Directory -Force $data | Out-Null
    $listRev = '8c91a7b252da73bbb8ab1449f8e6e377c1de55bd'
    $base = "https://raw.githubusercontent.com/hagezi/dns-blocklists/$listRev"
    $files = @{
        'wildcard/nsfw-onlydomains.txt' = '566cd440a6f198ca7985f777a5bc54c9a62ce161'
        'LICENSE' = 'f288702d2fa16d3cdf0035b15a9fcbc552cd88e7'
    }
    foreach ($name in $files.Keys) {
        $dest = Join-Path $data (Split-Path $name -Leaf)
        Invoke-WebRequest "$base/$name" -OutFile $dest -MaximumRetryCount 2
        if ((git hash-object --no-filters $dest) -ne $files[$name]) { throw "Unexpected family list file $name" }
    }
    "HaGeZi NSFW domain list - GPLv3 - https://github.com/hagezi/dns-blocklists/tree/$listRev" | Set-Content "$data/SOURCE.txt"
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
