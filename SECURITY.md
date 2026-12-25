# Security Policy

DotBoxD is a **plugin runtime for .NET hosts** whose safety rests on a real, in-process sandbox
boundary, so we hold that boundary to a high standard and document it precisely. Please read the
boundary model below before deploying.

## Reporting a vulnerability

Please report suspected vulnerabilities **privately** - do not open a public issue for a security
problem.

- Use GitHub's **"Report a vulnerability"** (Security → Advisories) on this repository, or
- email the maintainer (see the GitHub profile of `@JKamsker`).

Include a description, affected package(s)/version(s), and a minimal reproduction if possible. We aim
to acknowledge within a few days and will coordinate a fix and disclosure timeline with you.

## Supported versions

DotBoxD is pre-1.0 (`0.x`). Only the latest published version receives security fixes while the API
stabilizes. The [compatibility policy](https://dotboxd.kamsker.at/reference/compatibility/) covers
wire versions and what changes after 1.0.

## The trust boundary - what is and isn't a sandbox

DotBoxD has three distinct **trust postures** with very different guarantees (not to be confused
with the three interaction modes, call/react/extend, or the `ExecutionMode` interpreter/compiler
setting):

| Trust posture | What runs | Boundary? |
|------|-----------|-----------|
| **Safe mode (Kernels)** | Validated, capability-gated, fuel/quota-metered restricted **IR** (intermediate representation) - never C#, IL, reflection, CLR member names, or arbitrary host calls. Compiled kernels are additionally verified before execution. | **Yes** - this is the real in-process boundary DotBoxD is built to defend. |
| **Trusted-plugin mode** | Normal .NET assemblies loaded via `AssemblyLoadContext`. | **No.** `AssemblyLoadContext` is *not* a security sandbox - loaded code runs with the full permissions of the process. Use only for code you already trust. |
| **Untrusted arbitrary .NET code** | Any third-party assembly you do not trust. | Requires an **OS-enforced** boundary such as a sandboxed worker, container or VM. An ordinary child process alone provides insufficient isolation. |

The kernel sandbox defends against runaway resource use, disallowed effects, and disallowed host
access for *author-supplied logic expressed as IR*. It does **not** turn `AssemblyLoadContext` into a
sandbox and does **not** make loading untrusted compiled assemblies safe.

For the full threat model, capability/binding model, and the verifier's guarantees, see
[Sandbox caveats](https://dotboxd.kamsker.at/security/sandbox-caveats/) and the kernel sandbox specification under
[`docs/Specs/`](https://github.com/JKamsker/DotBoxD/tree/main/docs/Specs).

## Native worker preview

The Linux bubblewrap launcher, Windows AppContainer launcher and capability broker are experimental.
The Windows launcher runs workers as Less Privileged AppContainers by default. Opting into a standard
AppContainer is weaker because the worker can then read everything granted to ALL APPLICATION PACKAGES.
After a host crash, call `WindowsAppContainerBackend.RemoveOrphanedResources` to undo leftover profiles
and ACL grants.
Treat all worker input, including IR, callback targets and resource identifiers, as untrusted.
Keep permission grants, session identity, credentials and private storage in the trusted broker.
Approved destinations can still receive information a plugin can read.
On Linux the launcher refuses to run as root and fails closed unless the host supplies a delegated
cgroup v2 parent for per-worker memory and task limits. List broker private roots in
`WorkerSupervisorOptions.DeniedPaths` so no backend mounts them into a worker.
The [deployment and threat model](docs/design/plugin-capability-policy/README.md)
describes the OS prerequisites, residual risks, cancellation semantics and unsupported platforms.
An independent security review is outstanding. No production guarantee for hostile multi-tenant
deployment is made.
