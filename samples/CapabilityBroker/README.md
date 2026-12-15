# Capability broker sample

Run on a supported Linux host with .NET 10, bubblewrap, prlimit and libseccomp installed.

```sh
dotnet run --project samples/CapabilityBroker -c Release
```

The sample starts a separate .NET worker. It tries to reach a protected file, a host TCP
listener, a Unix management socket and an environment sentinel. It then uses a generated
MessagePack RPC proxy to write and read private text and binary state, make an HTTPS GET and submit a
restricted IR module that reads the same state. The HTTP response comes from the sealed
in-memory transport so the sample needs no external service. The storage and isolation
checks run against the operating system.

The host revokes the live policy, waits for the worker and peer to stop, verifies that the
stale IR submission fails and prints a redacted audit history. Setup failures and unexpected
access fail the run. See the [deployment and threat model](../../docs/design/plugin-capability-policy/README.md)
before adapting the sample.
