using MemoryPack;
using System.Runtime.InteropServices;
using System.Text;

namespace WasmLayoutCheck;

// One set of values, serialized on 64 bit CoreCLR and on WebAssembly(Mono) with MemoryPack.UseCoreClrUnmanagedLayout.
// Each side must read the binary of the other side back to the same value, see README.md.

public enum Kind : int { A = 1, B = 2 }
public enum Small : byte { A = 1, B = 2 }

public struct Sequential { public int I; public byte B; }

[StructLayout(LayoutKind.Auto)]
public struct AutoStruct { public byte A; public Guid B; public long C; public short D; }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct PackedStruct { public byte A; public long B; public int C; }

// the shape of the argument tuples of RPC frameworks(for example MagicOnion's DynamicArgumentTuple).
[StructLayout(LayoutKind.Auto)]
public readonly struct ArgumentTuple<T1, T2>
{
    public readonly T1 Item1;
    public readonly T2 Item2;
    public ArgumentTuple(T1 item1, T2 item2) { Item1 = item1; Item2 = item2; }
}

[StructLayout(LayoutKind.Auto)]
public readonly struct ArgumentTuple<T1, T2, T3>
{
    public readonly T1 Item1;
    public readonly T2 Item2;
    public readonly T3 Item3;
    public ArgumentTuple(T1 item1, T2 item2, T3 item3) { Item1 = item1; Item2 = item2; Item3 = item3; }
}

[StructLayout(LayoutKind.Auto)]
public readonly struct ArgumentTuple<T1, T2, T3, T4>
{
    public readonly T1 Item1;
    public readonly T2 Item2;
    public readonly T3 Item3;
    public readonly T4 Item4;
    public ArgumentTuple(T1 item1, T2 item2, T3 item3, T4 item4) { Item1 = item1; Item2 = item2; Item3 = item3; Item4 = item4; }
}

[MemoryPackable]
public partial record Members
{
    public int A { get; set; }
    public DateTimeOffset D { get; set; }
    public Guid G { get; set; }
    public string? S { get; set; }
    public DateTimeOffset? N { get; set; }
    public (Guid, int) T { get; set; }
    public AutoStruct Auto { get; set; }
    public (bool, long)? NT { get; set; }
    public PackedStruct P { get; set; }
    public Kind K { get; set; }
    // as a member: the trimmer removes the formatter of a collection that is only used at the top level.
    public Dictionary<Guid, DateTimeOffset>? Map { get; set; }
}

[MemoryPackable]
public partial record GenericHolder<T>
{
    public T? Value { get; set; }
}

public abstract class Case
{
    public abstract string Name { get; }
    public abstract byte[] Write();
    // true if the binary is read back to the value of this case.
    public abstract bool Reads(byte[] binary);
}

public sealed class Case<T> : Case
{
    readonly T value;
    readonly Func<T, T, bool> equals;

    public Case(string name, T value, Func<T, T, bool>? equals = null)
    {
        this.Name = name;
        this.value = value;
        this.equals = equals ?? EqualityComparer<T>.Default.Equals;
    }

    public override string Name { get; }

    public override byte[] Write() => MemoryPackSerializer.Serialize(value);

    public override bool Reads(byte[] binary)
    {
        var read = MemoryPackSerializer.Deserialize<T>(binary);
        if (read is null || value is null) return read is null && value is null;
        return equals(read, value);
    }
}

public static class Cases
{
    static readonly DateTimeOffset date = new DateTimeOffset(2026, 11, 26, 13, 45, 10, TimeSpan.FromHours(-5));
    static readonly DateTimeOffset date2 = new DateTimeOffset(1999, 1, 2, 3, 4, 5, 678, TimeSpan.FromMinutes(345));
    static readonly Guid guid = new Guid("00112233-4455-6677-8899-aabbccddeeff");
    static readonly Guid guid2 = new Guid("f0e1d2c3-b4a5-9687-7869-5a4b3c2d1e0f");

    static Case<T[]> Array<T>(string name, params T[] value) => new Case<T[]>(name, value, (x, y) => x.SequenceEqual(y));

    public static Case[] All()
    {
        var auto = new AutoStruct { A = 1, B = guid, C = 2, D = 3 };
        var auto2 = new AutoStruct { A = 4, B = guid2, C = 5, D = 6 };
        var packed = new PackedStruct { A = 1, B = 2, C = 3 };

        return new Case[]
        {
            new Case<DateTimeOffset>("DateTimeOffset", date),
            new Case<DateTimeOffset?>("DateTimeOffset?", date2),
            new Case<DateTimeOffset?>("DateTimeOffset? null", null),
            Array("DateTimeOffset[]", date, date2),
            Array<DateTimeOffset?>("DateTimeOffset?[]", date, null, date2),
            new Case<List<DateTimeOffset>>("List<DateTimeOffset>", new List<DateTimeOffset> { date, date2 }, (x, y) => x.SequenceEqual(y)),
            new Case<KeyValuePair<byte, DateTimeOffset>>("KeyValuePair<byte, DateTimeOffset>", new KeyValuePair<byte, DateTimeOffset>(9, date)),
            new Case<(string, DateTimeOffset)>("(string, DateTimeOffset)", ("s", date)),

            new Case<(bool, int)>("(bool, int)", (true, 7)),
            new Case<(Guid, int)>("(Guid, int)", (guid, 7)),
            new Case<(Kind, Guid)>("(Kind, Guid)", (Kind.B, guid)),
            new Case<(Guid, double)>("(Guid, double)", (guid, 1.5)),
            new Case<(int, int, int)>("(int, int, int)", (1, 2, 3)),
            new Case<(Guid, bool, Guid)>("(Guid, bool, Guid)", (guid, true, guid2)),
            new Case<(DateTimeOffset, bool, Guid)>("(DateTimeOffset, bool, Guid)", (date, true, guid)),
            new Case<(Sequential, byte, int)>("(Sequential, byte, int)", (new Sequential { I = 9, B = 8 }, 7, 6),
                (x, y) => x.Item1.I == y.Item1.I && x.Item1.B == y.Item1.B && x.Item2 == y.Item2 && x.Item3 == y.Item3),
            new Case<((bool, int), int)>("((bool, int), int)", ((true, 5), 6)),
            new Case<(byte, (byte, byte))>("(byte, (byte, byte))", (1, (2, 3))),
            new Case<(byte, (int, int, int))>("(byte, (int, int, int))", (1, (2, 3, 4))),
            new Case<((short, byte), byte)>("((short, byte), byte)", ((2, 3), 1)),
            new Case<(decimal, bool)>("(decimal, bool)", (12.5m, true)),
            new Case<(Small, long, Small, Guid, char, float, short)>("(Small, long, Small, Guid, char, float, short)", (Small.B, 2, Small.A, guid, 'x', 1.5f, 3)),
            new Case<(byte, Int128, byte)>("(byte, Int128, byte)", (1, Int128.MaxValue - 5, 2)),
            Array("(Guid, int)[]", (guid, 1), (guid2, 2)),
            new Case<List<(Kind, Guid)>>("List<(Kind, Guid)>", new List<(Kind, Guid)> { (Kind.A, guid), (Kind.B, guid2) }, (x, y) => x.SequenceEqual(y)),
            new Case<(byte, long)[,]>("(byte, long)[,]", new (byte, long)[,] { { (1, 2) }, { (3, 4) } },
                (x, y) => x.GetLength(0) == y.GetLength(0) && x.GetLength(1) == y.GetLength(1) && x.Cast<(byte, long)>().SequenceEqual(y.Cast<(byte, long)>())),

            new Case<ArgumentTuple<Kind, Guid>>("ArgumentTuple<Kind, Guid>", new ArgumentTuple<Kind, Guid>(Kind.B, guid),
                (x, y) => x.Item1 == y.Item1 && x.Item2 == y.Item2),
            new Case<ArgumentTuple<Guid, double>>("ArgumentTuple<Guid, double>", new ArgumentTuple<Guid, double>(guid, 1.5),
                (x, y) => x.Item1 == y.Item1 && x.Item2 == y.Item2),
            new Case<ArgumentTuple<int, int, int>>("ArgumentTuple<int, int, int>", new ArgumentTuple<int, int, int>(1, 2, 3),
                (x, y) => x.Item1 == y.Item1 && x.Item2 == y.Item2 && x.Item3 == y.Item3),
            new Case<ArgumentTuple<int?, Guid, bool, long>>("ArgumentTuple<int?, Guid, bool, long>", new ArgumentTuple<int?, Guid, bool, long>(5, guid, true, 9),
                (x, y) => x.Item1 == y.Item1 && x.Item2 == y.Item2 && x.Item3 == y.Item3 && x.Item4 == y.Item4),
            new Case<ArgumentTuple<DateTimeOffset, bool, Guid>>("ArgumentTuple<DateTimeOffset, bool, Guid>", new ArgumentTuple<DateTimeOffset, bool, Guid>(date, true, guid),
                (x, y) => x.Item1 == y.Item1 && x.Item2 == y.Item2 && x.Item3 == y.Item3),

            new Case<AutoStruct>("AutoStruct", auto, AutoEquals),
            new Case<AutoStruct[]>("AutoStruct[]", new[] { auto, auto2 }, (x, y) => x.Length == y.Length && x.Zip(y, AutoEquals).All(b => b)),
            new Case<PackedStruct>("PackedStruct", packed, (x, y) => x.A == y.A && x.B == y.B && x.C == y.C),
            new Case<decimal>("decimal", 12.5m),
            new Case<Guid>("Guid", guid),

            new Case<Members>("Members", new Members { A = 5, D = date, G = guid, S = "x", N = date2, T = (guid2, 7), Auto = auto, NT = (true, 4), P = packed, K = Kind.B, Map = new Dictionary<Guid, DateTimeOffset> { { guid, date }, { guid2, date2 } } },
                (x, y) => x.A == y.A && x.D == y.D && x.G == y.G && x.S == y.S && x.N == y.N && x.T == y.T && AutoEquals(x.Auto, y.Auto) && x.NT == y.NT
                    && x.P.A == y.P.A && x.P.B == y.P.B && x.P.C == y.P.C && x.K == y.K
                    && x.Map != null && y.Map != null && x.Map.Count == y.Map.Count && x.Map.All(kv => y.Map.TryGetValue(kv.Key, out var v) && v == kv.Value)),
            new Case<GenericHolder<DateTimeOffset>>("GenericHolder<DateTimeOffset>", new GenericHolder<DateTimeOffset> { Value = date }),
        };
    }

    static bool AutoEquals(AutoStruct x, AutoStruct y) => x.A == y.A && x.B == y.B && x.C == y.C && x.D == y.D;

    // "name<TAB>hex" per line.
    public static string WriteAll()
    {
        var sb = new StringBuilder();
        foreach (var item in All())
        {
            sb.Append(item.Name).Append('\t').Append(Convert.ToHexString(item.Write())).Append('\n');
        }
        return sb.ToString();
    }

    // reads the binaries that the other side wrote, returns the number of failures.
    public static int ReadAll(IReadOnlyDictionary<string, string> binaries, string writtenBy, Action<string> log)
    {
        var failed = 0;
        var same = 0;
        var cases = All();
        foreach (var item in cases)
        {
            if (!binaries.TryGetValue(item.Name, out var hex))
            {
                log($"FAIL {item.Name}: no binary from {writtenBy}");
                failed++;
                continue;
            }

            var own = Convert.ToHexString(item.Write());
            try
            {
                if (own.Length != hex.Length)
                {
                    log($"FAIL {item.Name}: {hex.Length / 2} bytes from {writtenBy}, {own.Length / 2} bytes here");
                    failed++;
                }
                else if (!item.Reads(Convert.FromHexString(hex)))
                {
                    log($"FAIL {item.Name}: the binary from {writtenBy} is read to another value. theirs {hex} ours {own}");
                    failed++;
                }
                else if (own == hex)
                {
                    same++;
                }
            }
            catch (Exception ex)
            {
                log($"FAIL {item.Name}: {ex.GetType().Name} {ex.Message}");
                failed++;
            }
        }

        // padding bytes of a value that is copied as its memory can differ, so the same binary is not required.
        log($"{cases.Length - failed} of {cases.Length} binaries from {writtenBy} are read to the same value, {same} are also the same binary.");
        return failed;
    }

    public static Dictionary<string, string> Parse(string lines)
    {
        var result = new Dictionary<string, string>();
        foreach (var line in lines.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf('\t');
            if (separator > 0) result[line.Substring(0, separator)] = line.Substring(separator + 1).Trim();
        }
        return result;
    }
}
