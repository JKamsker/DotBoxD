// Exit codes: 0 = the operating system allowed the operation, 1 = it was denied,
// 2 = usage error. The probe never cooperates with the host beyond reporting.
if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
{
    return 2;
}

return await DotBoxD.Kernels.TestFixtures.WindowsProbe.Probe.RunAsync(args);
