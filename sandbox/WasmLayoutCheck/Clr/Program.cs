using WasmLayoutCheck;

// write <file>: the binaries of 64 bit CoreCLR(the layout switch is off: this is what MemoryPack writes by default).
// read <file>: reads the binaries that WebAssembly wrote.
if (args.Length == 2 && args[0] == "write")
{
    File.WriteAllText(args[1], Cases.WriteAll());
    return 0;
}

if (args.Length == 2 && args[0] == "read")
{
    return Cases.ReadAll(Cases.Parse(File.ReadAllText(args[1])), "WebAssembly", Console.WriteLine) == 0 ? 0 : 1;
}

Console.Error.WriteLine("usage: write <file> | read <file>");
return 2;
