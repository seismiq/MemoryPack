using MemoryPack.Internal;

namespace MemoryPack;

/// <summary>
/// The layout of an unmanaged struct(a struct that holds no references) in the binary.
/// <para>
/// By default MemoryPack writes such a value as its memory, so the binary depends on the layout that the running runtime
/// gave the type. Mono(Unity, WebAssembly) and CoreCLR do not agree on the layout of <c>LayoutKind.Auto</c> structs
/// like <see cref="DateTimeOffset"/> and <see cref="ValueTuple{T1, T2}"/>, and a 32 bit runtime does not agree with a 64 bit one.
/// </para>
/// <para>
/// If the AppContext switch <see cref="SwitchName"/> is enabled before MemoryPack is used, the binary is always the layout
/// of 64 bit CoreCLR. Nothing changes on 64 bit CoreCLR; on the other runtimes, a type whose layout differs is converted.
/// Enable it on the side that is not 64 bit CoreCLR(for example a WebAssembly client of a server), it is not required on the other side.
/// </para>
/// </summary>
public static class MemoryPackUnmanagedLayout
{
    /// <summary>
    /// <c>AppContext.SetSwitch(MemoryPackUnmanagedLayout.SwitchName, true)</c>, or
    /// <c>&lt;RuntimeHostConfigurationOption Include="MemoryPack.UseCoreClrUnmanagedLayout" Value="true" /&gt;</c> in csproj.
    /// </summary>
    public const string SwitchName = "MemoryPack.UseCoreClrUnmanagedLayout";

    /// <summary>The switch was enabled when MemoryPack was first used.</summary>
    public static bool IsCoreClrLayoutEnabled => UnmanagedLayout.IsEnabled;

    /// <summary>The running runtime writes the layout of 64 bit CoreCLR by converting the types whose layout differs.</summary>
    public static bool IsConverting => UnmanagedLayout.IsConverting;
}
