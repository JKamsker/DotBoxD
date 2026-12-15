using System.Reflection;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Services.Attributes;

namespace DotBoxD.Hosting.Execution;

/// <summary>
/// The shared-policy capability, resource and action a host-service IR adapter authorizes.
/// </summary>
/// <remarks>
/// A method of an <see cref="RpcServiceAttribute"/> contract with
/// <see cref="RpcMethodAttribute.CapabilityId"/> uses the RPC shape: resource = service name, action =
/// wire method name. One grant then authorizes the same call over RPC and from IR. Every other method
/// uses its binding id as the resource with the <c>invoke</c> action.
/// </remarks>
internal readonly record struct HostServiceCapabilityScope(
    string CapabilityId,
    string Resource,
    string Action,
    bool IsRpcShaped,
    string BindingId,
    string RequiredCapability)
{
    public static HostServiceCapabilityScope For(MethodInfo interfaceMethod, string bindingId, string hostCapability)
    {
        var rpcMethod = interfaceMethod.GetCustomAttribute<RpcMethodAttribute>(inherit: false);
        var serviceType = interfaceMethod.DeclaringType;
        var rpcService = serviceType?.GetCustomAttribute<RpcServiceAttribute>(inherit: false);
        if (rpcMethod?.CapabilityId is { } capabilityId && rpcService is not null)
        {
            return new HostServiceCapabilityScope(
                capabilityId,
                rpcService.Name ?? serviceType!.Name,
                rpcMethod.Name ?? interfaceMethod.Name,
                IsRpcShaped: true,
                bindingId,
                hostCapability);
        }

        return new HostServiceCapabilityScope(
            hostCapability,
            bindingId,
            SandboxContext.BindingInvokeAction,
            IsRpcShaped: false,
            bindingId,
            hostCapability);
    }
}
