using MemoryPack;
using WasmLayoutCheck;

// Prints the binaries that WebAssembly writes("WRITE<TAB>name<TAB>hex"), and reads the binaries that 64 bit CoreCLR wrote(Expected.g.cs).
if (!MemoryPackUnmanagedLayout.IsConverting)
{
    Console.WriteLine("FAIL the layout is not converted here: is the switch enabled, and is this WebAssembly?");
    return 1;
}

foreach (var line in Cases.WriteAll().Split('\n', StringSplitOptions.RemoveEmptyEntries))
{
    Console.WriteLine("WRITE\t" + line);
}

return Cases.ReadAll(Cases.Parse(Expected.Binaries), "CoreCLR", Console.WriteLine) == 0 ? 0 : 1;
