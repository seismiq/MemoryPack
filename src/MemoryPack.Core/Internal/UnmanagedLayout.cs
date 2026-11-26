using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MemoryPack.Internal;

// MemoryPack writes a value that holds no references as its memory, so the binary of such a value is the layout
// the running runtime gave its type. Runtimes do not agree on that layout: Mono keeps the declared order of a
// LayoutKind.Auto struct(DateTimeOffset, ValueTuple) where CoreCLR reorders it, and a 32 bit runtime rounds sizes
// differently from a 64 bit one.
//
// When MemoryPackUnmanagedLayout.SwitchName is enabled, such a value is always written in the layout that 64 bit
// CoreCLR gives its type. On 64 bit CoreCLR that is the memory itself, so nothing changes(IsNative is always true).
// On another runtime, a type whose layout differs is copied field by field.

internal static class UnmanagedLayout
{
    public static readonly bool IsEnabled = AppContext.TryGetSwitch(MemoryPackUnmanagedLayout.SwitchName, out var enabled) && enabled;

    // The runtime whose layout is the format. NativeAOT lays types out as CoreCLR does.
    public static readonly bool IsReferenceRuntime = IntPtr.Size == 8 && !IsMono();

    public static readonly bool IsConverting = IsEnabled && !IsReferenceRuntime;

    static bool IsMono()
    {
        // Mono.RuntimeStructs: Mono of dotnet/runtime(includes WebAssembly), Mono.Runtime: Mono of Unity.
        return Type.GetType("Mono.RuntimeStructs") != null || Type.GetType("Mono.Runtime") != null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNative<T>()
    {
        return UnmanagedLayout<T>.IsNative;
    }

    /// <summary>Size of T in the binary.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int SizeOf<T>()
    {
        return UnmanagedLayout<T>.IsNative ? Unsafe.SizeOf<T>() : UnmanagedLayout<T>.Info.WireSize;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Write<T>(ref byte destination, T? value)
    {
        if (UnmanagedLayout<T>.IsNative)
        {
            Unsafe.WriteUnaligned(ref destination, value);
            return;
        }

        UnmanagedLayout<T>.Info.ToWire(ref destination, ref Unsafe.As<T?, byte>(ref value));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Read<T>(ref byte source)
    {
        if (UnmanagedLayout<T>.IsNative)
        {
            return Unsafe.ReadUnaligned<T>(ref source);
        }

        T value = default!;
        UnmanagedLayout<T>.Info.FromWire(ref Unsafe.As<T, byte>(ref value), ref source);
        return value;
    }

    /// <summary>Copy elements of T from memory to the binary, wireByteCount is (count * SizeOf&lt;T&gt;()).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CopyToWire<T>(ref byte destination, ref byte source, uint wireByteCount)
    {
        if (UnmanagedLayout<T>.IsNative)
        {
            Unsafe.CopyBlockUnaligned(ref destination, ref source, wireByteCount);
            return;
        }

        var info = UnmanagedLayout<T>.Info;
        var count = (int)(wireByteCount / (uint)info.WireSize);
        for (int i = 0; i < count; i++)
        {
            info.ToWire(ref Unsafe.Add(ref destination, i * info.WireSize), ref Unsafe.Add(ref source, i * info.LocalSize));
        }
    }

    /// <summary>Copy elements of T from the binary to memory, wireByteCount is (count * SizeOf&lt;T&gt;()).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CopyFromWire<T>(ref byte destination, ref byte source, uint wireByteCount)
    {
        if (UnmanagedLayout<T>.IsNative)
        {
            Unsafe.CopyBlockUnaligned(ref destination, ref source, wireByteCount);
            return;
        }

        var info = UnmanagedLayout<T>.Info;
        var count = (int)(wireByteCount / (uint)info.WireSize);
        for (int i = 0; i < count; i++)
        {
            info.FromWire(ref Unsafe.Add(ref destination, i * info.LocalSize), ref Unsafe.Add(ref source, i * info.WireSize));
        }
    }
}

internal static class UnmanagedLayout<T>
{
    // On 64 bit CoreCLR, or when the switch is off, this is true for every T and JIT removes the other path.
    public static readonly bool IsNative = !UnmanagedLayout.IsConverting
        || RuntimeHelpers.IsReferenceOrContainsReferences<T>()
        || UnmanagedLayoutInfo.Get(typeof(T)).IsNative;

    // only used when IsNative is false.
    public static readonly UnmanagedLayoutInfo Info = IsNative ? null! : UnmanagedLayoutInfo.Get(typeof(T));
}

/// <summary>
/// Layout of an unmanaged type in memory of the running runtime(measured) and in memory of 64 bit CoreCLR(calculated).
/// </summary>
internal sealed class UnmanagedLayoutInfo
{
    const int ReferencePointerSize = 8;

    static readonly Dictionary<Type, UnmanagedLayoutInfo> cache = new Dictionary<Type, UnmanagedLayoutInfo>();
    static readonly MethodInfo unsafeSizeOf = typeof(Unsafe).GetMethod("SizeOf")!;

    readonly Run[] runs;

    public Type Type { get; }
    public int LocalSize { get; }
    public int WireSize { get; }
    public int WireAlignment { get; }
    // primitive, enum: CoreCLR places these fields of Auto layout struct by its size, before the other fields.
    public bool IsPrimitive { get; }
    public bool IsNative { get; }

    // instance fields in declared order, and its offset in each layout. empty for a primitive.
    public FieldInfo[] Fields { get; }
    public int[] LocalOffsets { get; }
    public int[] WireOffsets { get; }

    UnmanagedLayoutInfo(Type type, int localSize, int wireSize, int wireAlignment, bool isPrimitive, FieldInfo[] fields, int[] localOffsets, int[] wireOffsets, Run[] runs)
    {
        this.Type = type;
        this.LocalSize = localSize;
        this.WireSize = wireSize;
        this.WireAlignment = wireAlignment;
        this.IsPrimitive = isPrimitive;
        this.Fields = fields;
        this.LocalOffsets = localOffsets;
        this.WireOffsets = wireOffsets;
        this.runs = runs;

        var isNative = localSize == wireSize;
        foreach (var run in runs)
        {
            if (run.LocalOffset != run.WireOffset) isNative = false;
        }
        this.IsNative = isNative;
    }

    public static UnmanagedLayoutInfo Get(Type type)
    {
        lock (cache)
        {
            if (!cache.TryGetValue(type, out var info))
            {
                info = Create(type);
                cache[type] = info;
            }
            return info;
        }
    }

    public void ToWire(ref byte wire, ref byte local)
    {
        // padding of the binary is always zero.
        Unsafe.InitBlockUnaligned(ref wire, 0, (uint)WireSize);
        foreach (var run in runs)
        {
            Unsafe.CopyBlockUnaligned(ref Unsafe.Add(ref wire, run.WireOffset), ref Unsafe.Add(ref local, run.LocalOffset), (uint)run.Length);
        }
    }

    public void FromWire(ref byte local, ref byte wire)
    {
        Unsafe.InitBlockUnaligned(ref local, 0, (uint)LocalSize);
        foreach (var run in runs)
        {
            Unsafe.CopyBlockUnaligned(ref Unsafe.Add(ref local, run.LocalOffset), ref Unsafe.Add(ref wire, run.WireOffset), (uint)run.Length);
        }
    }

#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Instance fields of a value type are kept with the type, removing them would change its layout.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Instance fields of a value type are kept with the type, removing them would change its layout.")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "Unsafe.SizeOf<T> has no requirements for T.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Used only on the runtime that is not 64 bit CoreCLR or NativeAOT.")]
#endif
    static UnmanagedLayoutInfo Create(Type type)
    {
        var layoutType = type.IsEnum ? Enum.GetUnderlyingType(type) : type;

        if (layoutType.IsPointer || layoutType == typeof(IntPtr) || layoutType == typeof(UIntPtr))
        {
            if (IntPtr.Size != ReferencePointerSize)
            {
                throw new MemoryPackSerializationException($"{type.FullName} is the pointer size of the runtime, it has no layout that is common to 32 bit and 64 bit.");
            }
            return Primitive(type, ReferencePointerSize);
        }

        if (layoutType.IsPrimitive)
        {
            var size = (layoutType == typeof(bool) || layoutType == typeof(byte) || layoutType == typeof(sbyte)) ? 1
                : (layoutType == typeof(char) || layoutType == typeof(short) || layoutType == typeof(ushort)) ? 2
                : (layoutType == typeof(int) || layoutType == typeof(uint) || layoutType == typeof(float)) ? 4
                : 8; // long, ulong, double
            return Primitive(type, size);
        }

        if (!type.IsValueType)
        {
            throw new MemoryPackSerializationException($"{type.FullName} is not unmanaged type.");
        }

        if (type.Namespace == "System.Runtime.Intrinsics" || (type.Namespace == "System.Numerics" && type.Name == "Vector`1"))
        {
            throw new MemoryPackSerializationException($"{type.FullName} has the size or alignment that depends on the hardware, it has no common layout.");
        }

        var localSize = (int)unsafeSizeOf.MakeGenericMethod(type).Invoke(null, null)!;

        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Array.Sort(fields, (x, y) => x.MetadataToken.CompareTo(y.MetadataToken));

        var children = new UnmanagedLayoutInfo[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            children[i] = Get(fields[i].FieldType);
        }

        var (wireSize, wireAlignment, wireOffsets) = CalculateWireLayout(type, fields, children);
        var localOffsets = GetLocalOffsets(type, localSize, fields, children, wireOffsets);

        var runs = new List<Run>();
        for (int i = 0; i < children.Length; i++)
        {
            foreach (var run in children[i].runs)
            {
                runs.Add(new Run(localOffsets[i] + run.LocalOffset, wireOffsets[i] + run.WireOffset, run.Length));
            }
        }

        foreach (var run in runs)
        {
            if (run.LocalOffset + run.Length > localSize || run.WireOffset + run.Length > wireSize)
            {
                throw new MemoryPackSerializationException($"Failed to get the layout of {type.FullName}.");
            }
        }

        return new UnmanagedLayoutInfo(type, localSize, wireSize, wireAlignment, false, fields, localOffsets, wireOffsets, runs.ToArray());
    }

    static UnmanagedLayoutInfo Primitive(Type type, int size)
    {
        return new UnmanagedLayoutInfo(type, size, size, size, true, Array.Empty<FieldInfo>(), Array.Empty<int>(), Array.Empty<int>(), new[] { new Run(0, 0, size) });
    }

    // Offset of each field in memory of the running runtime.
    static int[] GetLocalOffsets(Type type, int localSize, FieldInfo[] fields, UnmanagedLayoutInfo[] children, int[] wireOffsets)
    {
        var offsets = new int[fields.Length];
        if (fields.Length == 0) return offsets;

        // Explicit: the offsets are declared, every runtime follows them.
        if (type.IsExplicitLayout)
        {
            return wireOffsets;
        }

        // Sequential with Pack: every runtime follows the declared order and Pack. These fields can be unaligned,
        // and setting an unaligned field by reflection crashes on some platforms, so the offsets are calculated.
        var structLayout = type.StructLayoutAttribute;
        if (!type.IsAutoLayout && structLayout != null && structLayout.Pack != 0)
        {
            var position = 0;
            var alignment = 1;
            for (int i = 0; i < fields.Length; i++)
            {
                var fieldAlignment = Math.Min(children[i].WireAlignment, structLayout.Pack);
                position = AlignUp(position, fieldAlignment);
                offsets[i] = position;
                position += children[i].LocalSize;
                alignment = Math.Max(alignment, fieldAlignment);
            }

            if (Math.Max(structLayout.Size, AlignUp(position, alignment)) != localSize)
            {
                throw new MemoryPackSerializationException($"Failed to get the layout of {type.FullName}, the runtime does not follow Pack as expected.");
            }
            return offsets;
        }

        // Otherwise it is measured, not assumed: set all bits of one field of a zeroed instance and find the first byte that is not zero.

        var nullableUnderlyingType = Nullable.GetUnderlyingType(type);
        if (nullableUnderlyingType != null)
        {
            // Nullable<T> can not be boxed as itself, but its layout is known: (bool hasValue, T value) and value is the last.
            if (fields.Length != 2 || fields[0].FieldType != typeof(bool))
            {
                throw new MemoryPackSerializationException($"Failed to get the layout of {type.FullName}.");
            }
            offsets[0] = 0;
            offsets[1] = localSize - children[1].LocalSize;
            return offsets;
        }

        for (int i = 0; i < fields.Length; i++)
        {
            var instance = RuntimeHelpers.GetUninitializedObject(type);

            // boxed Nullable<T> is boxed T.
            var fieldType = Nullable.GetUnderlyingType(fields[i].FieldType) ?? fields[i].FieldType;
            var fieldValue = RuntimeHelpers.GetUninitializedObject(fieldType);
            Unsafe.InitBlockUnaligned(ref GetRawData(fieldValue), 0xFF, (uint)Get(fieldType).LocalSize);

            fields[i].SetValue(instance, fieldValue);

            ref var data = ref GetRawData(instance);
            var offset = -1;
            for (int j = 0; j < localSize; j++)
            {
                if (Unsafe.Add(ref data, j) != 0)
                {
                    offset = j;
                    break;
                }
            }

            if (offset == -1 || offset + children[i].LocalSize > localSize)
            {
                throw new MemoryPackSerializationException($"Failed to get the layout of {type.FullName}, field: {fields[i].Name}.");
            }
            offsets[i] = offset;
        }

        return offsets;
    }

    // The layout that 64 bit CoreCLR(.NET 8 or later) gives the type.
    static (int Size, int Alignment, int[] Offsets) CalculateWireLayout(Type type, FieldInfo[] fields, UnmanagedLayoutInfo[] children)
    {
        var offsets = new int[fields.Length];
        var structLayout = type.StructLayoutAttribute;
        var pack = (structLayout != null && structLayout.Pack != 0) ? structLayout.Pack : ReferencePointerSize * 2;
        var declaredSize = structLayout?.Size ?? 0;

        if (type.IsExplicitLayout)
        {
            var end = 0;
            var alignment = 1;
            for (int i = 0; i < fields.Length; i++)
            {
                var fieldOffset = fields[i].GetCustomAttribute<FieldOffsetAttribute>();
                if (fieldOffset == null)
                {
                    throw new MemoryPackSerializationException($"Failed to get the layout of {type.FullName}, field: {fields[i].Name}.");
                }
                offsets[i] = fieldOffset.Value;
                end = Math.Max(end, offsets[i] + children[i].WireSize);
                alignment = Math.Max(alignment, Math.Min(children[i].WireAlignment, pack));
            }
            return (Math.Max(Math.Max(declaredSize, AlignUp(end, alignment)), 1), alignment, offsets);
        }

        if (!type.IsAutoLayout)
        {
            // Sequential: declared order, each field at its alignment.
            var position = 0;
            var alignment = 1;
            for (int i = 0; i < fields.Length; i++)
            {
                var fieldAlignment = Math.Min(children[i].WireAlignment, pack);
                position = AlignUp(position, fieldAlignment);
                offsets[i] = position;
                position += children[i].WireSize;
                alignment = Math.Max(alignment, fieldAlignment);
            }

            // Int128, UInt128 is aligned to 16 bytes on 64 bit CoreCLR.
            if (type.FullName == "System.Int128" || type.FullName == "System.UInt128")
            {
                alignment = 16;
            }

            return (Math.Max(Math.Max(declaredSize, AlignUp(position, alignment)), 1), alignment, offsets);
        }

        // Auto: primitive fields by its size(8, 4, 2, 1) in declared order, then the other fields in declared order.
        {
            var position = 0;
            var alignment = 1;
            for (int size = 8; size >= 1; size /= 2)
            {
                for (int i = 0; i < fields.Length; i++)
                {
                    if (!children[i].IsPrimitive || children[i].WireSize != size) continue;
                    position = AlignUp(position, size);
                    offsets[i] = position;
                    position += size;
                    alignment = Math.Max(alignment, size);
                }
            }

            for (int i = 0; i < fields.Length; i++)
            {
                if (children[i].IsPrimitive) continue;
                position = AlignUp(position, children[i].WireAlignment);
                offsets[i] = position;
                position += children[i].WireSize;
                alignment = Math.Max(alignment, children[i].WireAlignment);
            }

            // larger than a pointer: multiple of a pointer(or the largest alignment), otherwise: the next power of two.
            int total;
            if (position > ReferencePointerSize)
            {
                alignment = Math.Max(alignment, ReferencePointerSize);
                total = AlignUp(position, alignment);
            }
            else
            {
                total = 1;
                while (total < position) total *= 2;
                alignment = total;
            }

            return (total, alignment, offsets);
        }
    }

    static int AlignUp(int value, int alignment)
    {
        return (value + alignment - 1) / alignment * alignment;
    }

    // data of a boxed value type.
    static ref byte GetRawData(object boxed)
    {
        return ref Unsafe.As<RawData>(boxed).Data;
    }

    sealed class RawData
    {
        public byte Data;
    }

    readonly struct Run
    {
        public readonly int LocalOffset;
        public readonly int WireOffset;
        public readonly int Length;

        public Run(int localOffset, int wireOffset, int length)
        {
            LocalOffset = localOffset;
            WireOffset = wireOffset;
            Length = length;
        }
    }
}
