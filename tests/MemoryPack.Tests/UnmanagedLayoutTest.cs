using MemoryPack.Internal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MemoryPack.Tests;

// When MemoryPackUnmanagedLayout.SwitchName is enabled, the binary of an unmanaged struct is the layout of 64 bit CoreCLR.
// On 64 bit CoreCLR these tests check that the calculated layout is the real one, so they fail if a new runtime changes its layout.
// On the other runtimes, the binary tests check the conversion(the expected binaries were written by 64 bit CoreCLR).
public class UnmanagedLayoutTest
{
    public enum ByteEnum : byte { A = 1, B = 2 }
    public enum IntEnum : int { A = 1, B = 2 }
    public enum LongEnum : long { A = 1, B = 2 }

    public struct Empty { }
    public struct SequentialMixed { public byte A; public long B; public short C; }
    public struct SequentialSmall { public int I; public byte B; }
    [StructLayout(LayoutKind.Auto)]
    public struct AutoMixed { public byte A; public Guid B; public long C; public short D; }
    [StructLayout(LayoutKind.Auto)]
    public struct AutoSmall { public byte A; public short B; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Packed { public byte A; public long B; public int C; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct Packed2 { public byte A; public long B; public Guid C; public byte D; }
    [StructLayout(LayoutKind.Sequential, Size = 32)]
    public struct Sized { public int A; }
    [StructLayout(LayoutKind.Explicit)]
    public struct ExplicitLayout { [FieldOffset(0)] public int A; [FieldOffset(8)] public long B; [FieldOffset(4)] public short C; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct ExplicitSized { [FieldOffset(0)] public byte A; [FieldOffset(4)] public int B; }
    public struct SequentialWithAuto { public byte A; public DateTimeOffset B; public (bool, Guid) C; }
    [StructLayout(LayoutKind.Auto)]
    public struct AutoWithSequential { public SequentialMixed A; public bool B; public (short, byte) C; public int D; }
    public struct WithEnums { public ByteEnum A; public LongEnum B; public char C; public bool D; public IntEnum E; }
    public record struct RecordStruct(int A, Guid B, bool C);
    public struct WithNullables { public int? A; public Guid? B; public DateTimeOffset? C; public bool? D; }

    public static IEnumerable<object[]> Types()
    {
        var types = new List<Type>
        {
            typeof(bool), typeof(byte), typeof(char), typeof(short), typeof(int), typeof(long), typeof(float), typeof(double),
            typeof(ByteEnum), typeof(IntEnum), typeof(LongEnum),
            typeof(Guid), typeof(decimal), typeof(DateTime), typeof(TimeSpan), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly),
            typeof(Int128), typeof(UInt128), typeof(Half), typeof(System.Numerics.Vector3), typeof(System.Numerics.Complex),
            typeof(Net10DateTimeOffset), typeof(UnityDateTimeOffset), typeof(SafeNullable<int>),
            typeof(int?), typeof(Guid?), typeof(DateTimeOffset?), typeof(bool?), typeof(long?), typeof((int, byte)?), typeof(Int128?),
            typeof(KeyValuePair<Guid, DateTimeOffset>), typeof(KeyValuePair<byte, long>), typeof(KeyValuePair<int, (bool, Guid)>),
            typeof(Empty), typeof(SequentialMixed), typeof(SequentialSmall), typeof(AutoMixed), typeof(AutoSmall), typeof(Packed), typeof(Packed2), typeof(Sized),
            typeof(ExplicitLayout), typeof(ExplicitSized), typeof(SequentialWithAuto), typeof(AutoWithSequential), typeof(WithEnums), typeof(RecordStruct), typeof(WithNullables),
            typeof(ValueTuple<int>), typeof(ValueTuple<byte>), typeof(ValueTuple<Guid>),
            typeof((bool, int)), typeof((Guid, int)), typeof((IntEnum, Guid)), typeof((Guid, double)), typeof((int, Guid)), typeof((Guid, Guid)),
            typeof((byte, long)), typeof((long, byte)), typeof((ByteEnum, Guid)), typeof((Guid, bool)), typeof((DateTimeOffset, int)), typeof((int, DateTimeOffset)),
            typeof((SequentialSmall, int)), typeof((int, SequentialSmall)), typeof((SequentialSmall, long)), typeof((decimal, int)), typeof((int, decimal)),
            typeof((TimeSpan, bool)), typeof((DateTime, int)), typeof((int?, int)), typeof((bool, Guid?)), typeof(((int, byte), long)),
            typeof((short, byte)), typeof((byte, short)), typeof((byte, byte)), typeof((SequentialSmall, SequentialSmall)), typeof((SequentialSmall, byte)),
            typeof((byte, SequentialSmall)), typeof((Guid, byte)), typeof((Guid, short)), typeof((Int128, int)), typeof((int, Int128)), typeof((byte, Int128, byte)),
            typeof((int, int, int)), typeof((bool, Guid, long)), typeof((Guid, int, double)), typeof((byte, short, int)), typeof((Guid, bool, Guid)),
            typeof((IntEnum, Guid, bool)), typeof((bool, long, bool)), typeof((SequentialSmall, byte, int)), typeof((DateTimeOffset, bool, Guid)),
            typeof((byte, Guid, byte)), typeof((int, Guid, short)), typeof((Guid, SequentialSmall, byte)), typeof((short, Guid, long)),
            typeof(((bool, int), int)), typeof((byte, (byte, byte))), typeof((byte, (int, int, int))), typeof(((short, byte), byte)), typeof((byte, (byte, byte, byte))),
            typeof((char, bool, char)), typeof((float, byte, double, short)), typeof((byte, byte, byte, byte, byte)), typeof((long, int, short, byte, bool, Guid, decimal)),
            typeof((int, int, int, int, int, int, int, int)), typeof((byte, Guid, byte, long, byte, int, byte, short, byte)),
            typeof((AutoMixed, byte)), typeof((byte, AutoSmall)), typeof((Packed, int)), typeof((byte, ExplicitLayout)), typeof((Empty, int)), typeof((WithNullables, bool)),
            typeof((KeyValuePair<byte, long>, byte)), typeof((RecordStruct, short)),
        };
        return types.Select(x => new object[] { x });
    }

    static int SizeOf(Type type)
    {
        return (int)typeof(Unsafe).GetMethod("SizeOf")!.MakeGenericMethod(type).Invoke(null, null)!;
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void CalculatedLayoutIsLayoutOfCoreClr(Type type)
    {
        if (!UnmanagedLayout.IsReferenceRuntime) return; // the memory of the other runtimes is not the reference.

        var info = UnmanagedLayoutInfo.Get(type);

        info.LocalSize.Should().Be(SizeOf(type));
        info.WireSize.Should().Be(SizeOf(type), "size of " + type);
        info.WireOffsets.Should().Equal(info.LocalOffsets, "offsets of " + type + "(" + string.Join(", ", info.Fields.Select(x => x.Name)) + ")");
        info.IsNative.Should().BeTrue();
    }

    [Fact]
    public void MeasuredOffsets()
    {
        // measured offsets are the same as offsets that can be taken directly.
        {
            var value = default((byte, Guid, long, short));
            var info = UnmanagedLayoutInfo.Get(value.GetType());
            info.Fields.Select(x => x.Name).Should().Equal("Item1", "Item2", "Item3", "Item4");
            info.LocalOffsets.Should().Equal(
                (int)Unsafe.ByteOffset(ref Unsafe.As<(byte, Guid, long, short), byte>(ref value), ref Unsafe.As<byte, byte>(ref value.Item1)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<(byte, Guid, long, short), byte>(ref value), ref Unsafe.As<Guid, byte>(ref value.Item2)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<(byte, Guid, long, short), byte>(ref value), ref Unsafe.As<long, byte>(ref value.Item3)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<(byte, Guid, long, short), byte>(ref value), ref Unsafe.As<short, byte>(ref value.Item4)));
        }
        {
            var value = default(SequentialWithAuto);
            var info = UnmanagedLayoutInfo.Get(typeof(SequentialWithAuto));
            info.LocalOffsets.Should().Equal(
                (int)Unsafe.ByteOffset(ref Unsafe.As<SequentialWithAuto, byte>(ref value), ref Unsafe.As<byte, byte>(ref value.A)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<SequentialWithAuto, byte>(ref value), ref Unsafe.As<DateTimeOffset, byte>(ref value.B)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<SequentialWithAuto, byte>(ref value), ref Unsafe.As<(bool, Guid), byte>(ref value.C)));
        }
        {
            var value = default(WithNullables);
            var info = UnmanagedLayoutInfo.Get(typeof(WithNullables));
            info.LocalOffsets.Should().Equal(
                (int)Unsafe.ByteOffset(ref Unsafe.As<WithNullables, byte>(ref value), ref Unsafe.As<int?, byte>(ref value.A)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<WithNullables, byte>(ref value), ref Unsafe.As<Guid?, byte>(ref value.B)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<WithNullables, byte>(ref value), ref Unsafe.As<DateTimeOffset?, byte>(ref value.C)),
                (int)Unsafe.ByteOffset(ref Unsafe.As<WithNullables, byte>(ref value), ref Unsafe.As<bool?, byte>(ref value.D)));
        }
    }

    [Fact]
    public void ConvertRoundTrip()
    {
        // on 64 bit CoreCLR the conversion is a copy, on the other runtimes it is the real conversion.
        var value = (new DateTimeOffset(2026, 11, 26, 13, 45, 10, TimeSpan.FromHours(-5)), true, Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"), (short)-3);
        var info = UnmanagedLayoutInfo.Get(value.GetType());

        var wire = new byte[info.WireSize];
        info.ToWire(ref wire[0], ref Unsafe.As<(DateTimeOffset, bool, Guid, short), byte>(ref value));

        var value2 = default((DateTimeOffset, bool, Guid, short));
        info.FromWire(ref Unsafe.As<(DateTimeOffset, bool, Guid, short), byte>(ref value2), ref wire[0]);

        value2.Should().Be(value);
    }

    static readonly DateTimeOffset date = new DateTimeOffset(2026, 11, 26, 13, 45, 10, TimeSpan.FromHours(-5));
    static readonly Guid guid = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
    const string DateHex = "D4FEFFFF????????003FF865ED4BDF08"; // int offsetMinutes, padding, long utcTicks
    const string GuidHex = "33221100554477668899AABBCCDDEEFF";

    // expected: the binary written by 64 bit CoreCLR(.NET 10), ?? is padding.
    static void BinaryShouldBe<T>(T value, string expected)
    {
        var bytes = MemoryPackSerializer.Serialize(value);
        var actual = Convert.ToHexString(bytes);
        actual.Length.Should().Be(expected.Length, "binary of " + typeof(T) + " was " + actual);
        var masked = new string(actual.Select((c, i) => expected[i] == '?' ? '?' : c).ToArray());
        masked.Should().Be(expected, "binary of " + typeof(T));

        // and it is read back to the same value.
        var value2 = MemoryPackSerializer.Deserialize<T>(bytes);
        Convert.ToHexString(MemoryPackSerializer.Serialize(value2)).Select((c, i) => expected[i] == '?' ? '?' : c).Should().Equal(expected);
    }

    [Fact]
    public void BinaryOfDateTimeOffset()
    {
        if (!(UnmanagedLayout.IsReferenceRuntime || UnmanagedLayout.IsConverting) || Environment.Version.Major < 10) return;

        BinaryShouldBe(date, DateHex);
        BinaryShouldBe((DateTimeOffset?)date, "01??????????????" + DateHex);
        BinaryShouldBe(new[] { date, date }, "02000000" + DateHex + DateHex);
        BinaryShouldBe(new List<DateTimeOffset> { date }, "01000000" + DateHex);
        BinaryShouldBe(new DateTimeOffset?[] { date, null }, "02000000" + "01??????????????" + DateHex + "00??????????????" + new string('?', 32));
        BinaryShouldBe(("s", date), "FEFFFFFF0100000073" + DateHex);
        BinaryShouldBe(new Dictionary<Guid, DateTimeOffset> { { guid, date } }, "01000000" + GuidHex + DateHex);
        BinaryShouldBe((date, true, guid), "01??????????????" + DateHex + GuidHex);
    }

    [Fact]
    public void BinaryOfValueTuple()
    {
        if (!(UnmanagedLayout.IsReferenceRuntime || UnmanagedLayout.IsConverting)) return;

        BinaryShouldBe((true, 7), "0700000001??????");
        BinaryShouldBe((guid, 7), "07000000" + GuidHex + "????????");
        BinaryShouldBe((IntEnum.B, guid), "02000000" + GuidHex + "????????");
        BinaryShouldBe((guid, 1.5), "000000000000F83F" + GuidHex);
        BinaryShouldBe((1, 2, 3), "010000000200000003000000????????");
        BinaryShouldBe((guid, true, guid), "01??????" + GuidHex + GuidHex + "????????");
        BinaryShouldBe(((true, 5), 6), "06000000????????0500000001??????");
        BinaryShouldBe(((byte)1, ((byte)2, (byte)3)), "01??0203");
        BinaryShouldBe(((byte)1, (2, 3, 4)), "01??????????????020000000300000004000000????????");
        BinaryShouldBe((((short)2, (byte)3), (byte)1), "01??????020003??");
        BinaryShouldBe((12.5m, true), "01??????????????" + "00000100000000007D00000000000000");
        BinaryShouldBe(new[] { (guid, 1), (guid, 2) }, "02000000" + "01000000" + GuidHex + "????????" + "02000000" + GuidHex + "????????");
        BinaryShouldBe(new List<(IntEnum, Guid)> { (IntEnum.A, guid) }, "01000000" + "01000000" + GuidHex + "????????");
        BinaryShouldBe(new (byte, long)[,] { { (1, 2) }, { (3, 4) } }, "03" + "02000000" + "01000000" + "02000000" + "0200000000000000" + "01??????????????" + "0400000000000000" + "03??????????????");
    }

    [Fact]
    public void BinaryOfStruct()
    {
        if (!(UnmanagedLayout.IsReferenceRuntime || UnmanagedLayout.IsConverting)) return;

        // Auto: long C, short D, byte A, Guid B
        BinaryShouldBe(new AutoMixed { A = 1, B = guid, C = 2, D = 3 }, "0200000000000000" + "0300" + "01" + "??" + GuidHex + "????????");
        // Sequential is the same in all runtimes.
        BinaryShouldBe(new SequentialMixed { A = 1, B = 2, C = 3 }, "01??????????????" + "0200000000000000" + "0300????????????");
        BinaryShouldBe(new Packed { A = 1, B = 2, C = 3 }, "01" + "0200000000000000" + "03000000");
    }

    [Fact]
    public void UnsupportedTypes()
    {
        Assert.Throws<MemoryPackSerializationException>(() => UnmanagedLayoutInfo.Get(typeof(System.Runtime.Intrinsics.Vector128<int>)));
        Assert.Throws<MemoryPackSerializationException>(() => UnmanagedLayoutInfo.Get(typeof((int, System.Numerics.Vector<byte>))));
    }

    [Fact]
    public void SwitchIsOffByDefault()
    {
        MemoryPackUnmanagedLayout.IsCoreClrLayoutEnabled.Should().BeFalse();
        MemoryPackUnmanagedLayout.IsConverting.Should().BeFalse();
    }
}
