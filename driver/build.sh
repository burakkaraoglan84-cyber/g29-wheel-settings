#!/bin/sh
# Builds the force feedback driver with Zig (https://ziglang.org, tested with 0.17.1).
# Usage: sh driver/build.sh path/to/zig
set -e
cd "$(dirname "$0")"
for t in x86_64:x64 x86:x86; do
  "${1:-zig}" cc -target "${t%%:*}-windows-gnu" -O2 -shared -s -Wall -Wextra -Wno-missing-field-initializers \
    -o "g29ff-${t##*:}.dll" g29ff.c g29ff.def -lole32 -ladvapi32 -lwinmm -lhid
done
rm -f ./*.lib ./*.pdb
