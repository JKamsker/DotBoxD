# Capability broker sample

Run on a supported Linux or Windows host with .NET 10. Linux additionally needs bubblewrap,
prlimit and libseccomp.

```sh
dotnet run --project samples/CapabilityBroker -c Release
```

The sample starts a separate .NET worker through the default fail-closed isolation backend. On
Windows the worker is a Less Privileged AppContainer, which cannot read runtime installs that
grant only ALL APPLICATION PACKAGES, so the sample copies `dotnet.exe`, `host\fxr` and the running
`Microsoft.NETCore.App` into its host-owned temporary directory and grants that copy. It
tries to reach a protected file, a host TCP listener, the Linux management socket when present
and an environment sentinel. It then uses a generated
MessagePack RPC proxy to write and read private text and binary state, make an HTTPS GET and submit a
restricted IR module that reads the same state. The HTTP response comes from the sealed
in-memory transport so the sample needs no external service. The storage and isolation
checks run against the operating system.

The host verifies that a different lease for the same identity cannot claim the authenticated
channel and that even the original lease cannot claim it twice. It discards worker stderr
without buffering it in memory or printing it to host logs.

The host revokes the live policy, waits for the worker and peer to stop, verifies that the
stale IR submission fails and prints a redacted audit history. Setup failures and unexpected
access fail the run. See the [deployment and threat model](../../docs/design/plugin-capability-policy/README.md)
before adapting the sample.
