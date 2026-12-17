using System.Text;
using System.Threading;
using DotBoxD.Services.SourceGenerator.Models;

namespace DotBoxD.Services.SourceGenerator.Generation;

/// <summary>
/// Emits <c>IInboundStreamMetadataDispatcher.TryGetInboundStreamCounts</c> for a dispatcher of a service with
/// streaming members, so the peer can reject requests whose declared streams the target method does not take.
/// </summary>
internal static class DispatcherStreamMetadataGenerator
{
    public static void Emit(StringBuilder sb, ServiceModel service, CancellationToken ct)
    {
        sb.AppendLine();
        sb.AppendLine("        public bool TryGetInboundStreamCounts(string methodName, out int binaryStreams, out int itemStreams)");
        sb.AppendLine("        {");
        sb.AppendLine("            switch (methodName)");
        sb.AppendLine("            {");
        foreach (var method in service.Methods.Array)
        {
            ct.ThrowIfCancellationRequested();
            if (method.UnsupportedReason is not null)
            {
                continue;
            }

            CountStreams(method, out var binary, out var items);
            sb.AppendLine($"                case \"{method.RpcName}\":");
            sb.AppendLine($"                    binaryStreams = {binary};");
            sb.AppendLine($"                    itemStreams = {items};");
            sb.AppendLine("                    return true;");
        }

        sb.AppendLine("                default:");
        sb.AppendLine("                    binaryStreams = 0;");
        sb.AppendLine("                    itemStreams = 0;");
        sb.AppendLine("                    return false;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    private static void CountStreams(MethodModel method, out int binary, out int items)
    {
        binary = 0;
        items = 0;
        foreach (var parameter in method.Parameters.Array)
        {
            switch (parameter.StreamKind)
            {
                case ParameterStreamKind.Stream:
                case ParameterStreamKind.Pipe:
                    binary++;
                    break;
                case ParameterStreamKind.AsyncEnumerable:
                    items++;
                    break;
            }
        }
    }
}
