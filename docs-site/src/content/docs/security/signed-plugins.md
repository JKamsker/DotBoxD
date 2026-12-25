---
title: Signed plugins and upgrades
description: Check who published a plugin and review what an upgrade newly asks for before installing it.
---

The kernel sandbox limits what a plugin can do. It does not tell you who made the plugin, or that an upgrade wants more
than the version you approved. The types in `DotBoxD.Plugins.Packaging` answer those two questions. They are optional:
installing a `PluginPackage` or its JSON works as before.

## Sign a package

The publisher wraps the package and signs it with an RSA key of at least 2048 bits:

```csharp
using DotBoxD.Plugins.Packaging;

PluginArtifact artifact = PluginArtifactSigning.Sign(package, "example.dev", privateKey);
File.WriteAllText("plugin.json", artifact.Serialize());
```

The plugin ID and version come from the package: its manifest ID and module version. The signature covers both, plus the
publisher, the key ID and the hash of the exact package JSON. Reformatting that JSON breaks the signature.

To sign with an HSM or another service, build the same artifact yourself. Take `CreateUnsigned`, set `KeyId` to the
lowercase hexadecimal SHA-256 of the key's SubjectPublicKeyInfo, sign `GetSigningBytes` with RSA-PSS and SHA-256 (32-byte
salt), and set `Signature` to the base64 result.

## Verify before installing

The host lists the publishers and public keys it approves:

```csharp
var trust = new PluginTrustPolicy([new PluginPublisherKey("example.dev", publicKeyBase64)]);
VerifiedPluginArtifact verified = trust.Verify(PluginArtifact.Deserialize(json));
```

`publicKeyBase64` is the base64 of `RSA.ExportSubjectPublicKeyInfo()`. Get it from the publisher over a channel you
trust, never from the artifact.

- `Verify` checks the content hash and signature before it parses the package.
- An altered, malformed or unapproved artifact throws `InvalidDataException`. A trusted artifact whose package is not
  valid throws `SandboxValidationException`.
- Unsigned artifacts are rejected unless you pass `allowUnsigned: true`. That option never excuses a bad signature.
  `verified.Publisher` is null for them, because nothing proves the claim.
- To rotate a key, approve both keys for a while. To revoke one, build a policy without it. Kernels that are already
  installed keep running until you uninstall them.

A valid signature proves origin, not safety. Install still validates the IR and checks grants. When you use a shared
[capability policy](https://github.com/JKamsker/DotBoxD/blob/main/docs/design/plugin-capability-policy/README.md),
publish it for `verified.Identity`.

## Review an upgrade

Compare the installed package with the new one:

```csharp
var changes = PluginCapabilityChanges.Compare(installedKernel.Package, verified.Package);
if (changes.RequiresAdditionalPermission)
{
    // Ask an administrator before you extend the grants and install.
    Show(changes.Capabilities.Added, changes.Effects.Added, changes.Events.Added, changes.CallbackEvents.Added);
}
```

`Capabilities`, `Effects`, `Events` and `CallbackEvents` each have sorted `Added`, `Removed` and `Unchanged` lists.
`CallbackEvents` are events whose data or result crosses to the plugin's own process.

The names come from the plugin, so escape them for the place you show them. Some things stay with the host:

- **The comparison grants nothing.** It shows what the package requests, and a mismatch between the manifest and the IR
  fails at install.
- **Grant parameters are not compared.** Network destinations, file roots and quotas are part of your policy.
- **Older versions are not rejected.** A signed old version still verifies, so compare `Package.Module.Version` if you
  want to block downgrades.
