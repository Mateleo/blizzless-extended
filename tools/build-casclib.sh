#!/usr/bin/env bash
# Builds libCascLib.so from external/CascLib and copies it to src/DiIiS-NA/libs, where the server loads it
# to read the game's CASC storage. "dotnet build" and "dotnet publish" run this on Linux when the library
# is missing. Needs git, cmake, make and a C/C++ compiler.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
casc="$repo/external/CascLib"
# Keep in step with the external/CascLib submodule; used when the source isn't a git checkout (Docker).
commit=38a34665624b8775bb875274b36191b21c38d97b

if [ ! -f "$casc/CMakeLists.txt" ]; then
  if git -C "$repo" rev-parse --git-dir >/dev/null 2>&1; then
    git -C "$repo" submodule update --init external/CascLib
  else
    git clone --quiet https://github.com/ladislav-zezula/CascLib "$casc"
    git -C "$casc" checkout --quiet "$commit"
  fi
fi

# The pinned commit misses one typedef on Linux (fixed upstream later).
if ! grep -qE 'typedef DWORD\s+\* LPDWORD;' "$casc/src/CascPort.h"; then
  patch -d "$casc" -p1 --forward --silent < "$repo/tools/casclib-linux.patch"
fi
# Open .build.info and the other build files read-only, so a read-only game folder works (shared with Windows).
if grep -q 'FileStream_OpenFile(szFileName, 0)' "$casc/src/CascFiles.cpp"; then
  patch -d "$casc" -p1 --forward --silent < "$repo/tools/casclib-read-only.patch"
fi

build="$repo/external/casclib-build"
cmake -S "$casc" -B "$build" -DCMAKE_BUILD_TYPE=Release -DCASC_BUILD_SHARED_LIB=ON -DCASC_BUILD_STATIC_LIB=OFF \
  -DCMAKE_POLICY_VERSION_MINIMUM=3.5 -Wno-dev -Wno-deprecated >/dev/null
cmake --build "$build" -j "$(nproc)" >/dev/null
cp -f "$(readlink -f "$build/libcasc.so")" "$repo/src/DiIiS-NA/libs/libCascLib.so"
echo "built src/DiIiS-NA/libs/libCascLib.so"
