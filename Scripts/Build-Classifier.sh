#!/usr/bin/env bash
set -euo pipefail
src="$PWD"
out="$src/publish/win-x64/Classifier"
mkdir -p "$out"
cd "$1"
sh autogen.sh
./configure --with-only-libndpi --disable-npcap
make -C src/lib -j4 > build.log 2>&1 || { tail -60 build.log; exit 1; }
cp src/lib/libndpi-*.dll "$out/"
cp COPYING "$out/nDPI-LGPL.txt"
gcc -O2 -Isrc/include "$src/Native/Classifier.c" "$out"/libndpi-*.dll -o "$out/Classifier.exe" -lws2_32
cd "$out"
for f in $(ldd ./Classifier.exe ./libndpi-*.dll | awk '$3 ~ /^\/ucrt64\/bin\// {print $3}' | sort -u); do
  cp "$f" .
done
printf 'www.tiktok.com\nexample.org\n' | ./Classifier.exe | tr -d '\r' > actual.txt
cat actual.txt
diff -u <(printf 'ready\ntiktok.com\nother\n') actual.txt
rm actual.txt
