# WasmLayoutCheck

Checks `MemoryPack.UseCoreClrUnmanagedLayout` on a runtime that is not 64 bit CoreCLR: .NET on WebAssembly (Mono), run under node.

`./compare.sh` serializes one set of values (`Cases.cs`) on CoreCLR with the switch off, and on WebAssembly with the switch on. It fails unless WebAssembly reads every binary of CoreCLR back to the same value, and CoreCLR reads every binary of WebAssembly back to the same value. The binaries need not be the same byte for byte: padding of a value that is copied as its memory is not defined.

It requires the `wasm-tools` workload and node. `LAYOUT_CHECK_AOT=true ./compare.sh` compiles the WebAssembly side ahead of time.
