#!/usr/bin/env bash
# Checks that 64 bit CoreCLR and WebAssembly(with MemoryPack.UseCoreClrUnmanagedLayout) read each other's binary.
# Requires the wasm-tools workload and node. LAYOUT_CHECK_AOT=true also compiles the WebAssembly side ahead of time.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
work="$here/artifacts"
rm -rf "$work"
mkdir -p "$work"

properties=()
if [ -n "${LAYOUT_CHECK_TARGET_FRAMEWORK:-}" ]; then properties+=("-p:LayoutCheckTargetFramework=$LAYOUT_CHECK_TARGET_FRAMEWORK"); fi

echo "== CoreCLR writes"
dotnet run --project "$here/Clr" -c Release ${properties[@]+"${properties[@]}"} -- write "$work/coreclr.txt"

{
    echo "namespace WasmLayoutCheck;"
    echo "public static class Expected"
    echo "{"
    echo "    public const string Binaries = @\""
    cat "$work/coreclr.txt"
    echo "\";"
    echo "}"
} > "$here/Wasm/Expected.g.cs"

echo "== WebAssembly writes, and reads what CoreCLR wrote"
dotnet publish "$here/Wasm" -c Release -o "$work/wasm" ${properties[@]+"${properties[@]}"} "-p:LayoutCheckAot=${LAYOUT_CHECK_AOT:-false}" > "$work/publish.log" 2>&1 || { tail -40 "$work/publish.log"; exit 1; }
(cd "$work/wasm/wwwroot" && node ${LAYOUT_CHECK_NODE_OPTIONS:---experimental-wasm-exnref} main.mjs) | tee "$work/wasm.log"
grep '^WRITE' "$work/wasm.log" | cut -f2- > "$work/wasm.txt"

echo "== CoreCLR reads what WebAssembly wrote"
dotnet run --project "$here/Clr" -c Release --no-build ${properties[@]+"${properties[@]}"} -- read "$work/wasm.txt"

echo "== OK"
