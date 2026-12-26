using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DotBoxD.Services.Tests.Transport.Security;

/// <summary>A throwaway private CA, so the TLS tests keep full chain, purpose and host-name validation on.</summary>
internal sealed class TestCertificateAuthority : IDisposable
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthentication = "1.3.6.1.5.5.7.3.2";

    private readonly X509Certificate2 _authority;
    private readonly X509Certificate2? _parent;
    private readonly List<X509Certificate2> _issued = [];

    /// <summary>Creates a root authority, or one issued by <paramref name="parent"/>.</summary>
    public TestCertificateAuthority(TestCertificateAuthority? parent = null)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        // A unique name, or chain building takes one test authority for another and stops looking for the issuer.
        var request = new CertificateRequest($"CN=DotBoxD test CA {Guid.NewGuid():N}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        if (parent is null)
        {
            _authority = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(2));
            return;
        }

        _parent = parent._authority;
        using var signed = request.Create(
            _parent,
            DateTimeOffset.UtcNow.AddMinutes(-45),
            DateTimeOffset.UtcNow.AddMinutes(90),
            RandomNumberGenerator.GetBytes(16));
        _authority = signed.CopyWithPrivateKey(key);
    }

    public X509Certificate2 IssueServer(string dnsName) => Issue(dnsName, ServerAuthentication);

    /// <summary>Issues a certificate that is valid only for TLS clients.</summary>
    /// <param name="name">The certificate's subject.</param>
    /// <param name="issuerUrl">Where the certificate claims its issuer can be downloaded.</param>
    public X509Certificate2 IssueClient(string name, string? issuerUrl = null) =>
        Issue(name, ClientAuthentication, issuerUrl);

    public SslServerAuthenticationOptions ServerOptions(X509Certificate2 certificate) => new()
    {
        ServerCertificateContext = SslStreamCertificateContext.Create(certificate, additionalCertificates: null, offline: true),
        ClientCertificateRequired = true,
        AllowTlsResume = false,
        CertificateChainPolicy = TrustOnlyThisAuthority()
    };

    public SslClientAuthenticationOptions ClientOptions(X509Certificate2? certificate, string serverName = "localhost") => new()
    {
        TargetHost = serverName,
        // Offline, so the client does not itself download the issuer its certificate names.
        ClientCertificateContext = certificate is null
            ? null
            : SslStreamCertificateContext.Create(certificate, _parent is null ? null : [_authority], offline: true),
        CertificateChainPolicy = TrustOnlyThisAuthority()
    };

    public void Dispose()
    {
        _issued.ForEach(static certificate => certificate.Dispose());
        _authority.Dispose();
    }

    private X509ChainPolicy TrustOnlyThisAuthority()
    {
        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            DisableCertificateDownloads = true,
            RevocationMode = X509RevocationMode.NoCheck // The throwaway CA publishes no revocation list.
        };
        policy.CustomTrustStore.Add(_parent ?? _authority);
        return policy;
    }

    private X509Certificate2 Issue(string name, string purpose, string? issuerUrl = null)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(purpose)], true));
        if (issuerUrl is not null)
        {
            request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension(null, [issuerUrl]));
        }

        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        using var signed = request.Create(
            _authority,
            DateTimeOffset.UtcNow.AddMinutes(-30),
            DateTimeOffset.UtcNow.AddHours(1),
            RandomNumberGenerator.GetBytes(16));
        using var withKey = signed.CopyWithPrivateKey(key);

        // Windows TLS cannot use an ephemeral key, so round-trip through PKCS#12.
        var certificate = X509CertificateLoader.LoadPkcs12(withKey.Export(X509ContentType.Pfx), null);
        _issued.Add(certificate);
        return certificate;
    }
}
