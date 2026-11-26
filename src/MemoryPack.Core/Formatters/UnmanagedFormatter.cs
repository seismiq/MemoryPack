using MemoryPack.Internal;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace MemoryPack.Formatters;

// for unamanged types( https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/unmanaged-types )
// * sbyte, byte, short, ushort, int, uint, long, ulong, char, float, double, decimal, or bool
// * Any enum type
// * Any pointer type
// * Any user-defined struct type that contains fields of unmanaged types only
[Preserve]
public sealed class UnmanagedFormatter<T> : MemoryPackFormatter<T>
where T : unmanaged
{
    [Preserve]
    public override void Serialize<TBufferWriter>(ref MemoryPackWriter<TBufferWriter> writer, scoped ref T value)
    {
        UnmanagedLayout.Write(ref writer.GetSpanReference(UnmanagedLayout.SizeOf<T>()), value);
        writer.Advance(UnmanagedLayout.SizeOf<T>());
    }

    [Preserve]
    public override void Deserialize(ref MemoryPackReader reader, scoped ref T value)
    {
        value = UnmanagedLayout.Read<T>(ref reader.GetSpanReference(UnmanagedLayout.SizeOf<T>()));
        reader.Advance(UnmanagedLayout.SizeOf<T>());
    }
}

[Preserve]
public sealed class DangerousUnmanagedFormatter<T> : MemoryPackFormatter<T>
{
    [Preserve]
    public override void Serialize<TBufferWriter>(ref MemoryPackWriter<TBufferWriter> writer, scoped ref T? value)
    {
        UnmanagedLayout.Write(ref writer.GetSpanReference(UnmanagedLayout.SizeOf<T>()), value);
        writer.Advance(UnmanagedLayout.SizeOf<T>());
    }

    [Preserve]
    public override void Deserialize(ref MemoryPackReader reader, scoped ref T? value)
    {
        value = UnmanagedLayout.Read<T>(ref reader.GetSpanReference(UnmanagedLayout.SizeOf<T>()));
        reader.Advance(UnmanagedLayout.SizeOf<T>());
    }
}
