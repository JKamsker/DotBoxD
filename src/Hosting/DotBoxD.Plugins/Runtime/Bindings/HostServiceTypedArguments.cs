using System.Reflection;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Hosting.Execution;

/// <summary>
/// Reads one host-service argument of a plain scalar type straight from its sandbox value. The matching value kind is
/// the whole of what <see cref="KernelRpcMarshaller.FromSandboxValue"/> does for these types; any other value takes
/// that general conversion, so a mismatch fails exactly as it did before.
/// </summary>
internal static class HostServiceTypedArguments
{
    private static readonly Dictionary<Type, MethodInfo> Readers = new()
    {
        [typeof(string)] = Reader(nameof(ReadString)),
        [typeof(int)] = Reader(nameof(ReadInt32)),
        [typeof(long)] = Reader(nameof(ReadInt64)),
        [typeof(double)] = Reader(nameof(ReadDouble)),
        [typeof(bool)] = Reader(nameof(ReadBoolean)),
    };

    public static MethodInfo? ReaderFor(Type parameterType) => Readers.GetValueOrDefault(parameterType);

    public static string ReadString(SandboxValue value)
        => value is StringValue typed ? typed.Value : (string)KernelRpcMarshaller.FromSandboxValue(value, typeof(string))!;

    public static int ReadInt32(SandboxValue value)
        => value is I32Value typed ? typed.Value : (int)KernelRpcMarshaller.FromSandboxValue(value, typeof(int))!;

    public static long ReadInt64(SandboxValue value)
        => value is I64Value typed ? typed.Value : (long)KernelRpcMarshaller.FromSandboxValue(value, typeof(long))!;

    public static double ReadDouble(SandboxValue value)
        => value is F64Value typed ? typed.Value : (double)KernelRpcMarshaller.FromSandboxValue(value, typeof(double))!;

    public static bool ReadBoolean(SandboxValue value)
        => value is BoolValue typed ? typed.Value : (bool)KernelRpcMarshaller.FromSandboxValue(value, typeof(bool))!;

    private static MethodInfo Reader(string name)
        => typeof(HostServiceTypedArguments).GetMethod(name, BindingFlags.Public | BindingFlags.Static)!;
}
