using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace AmbesaSql.Client.Connections;

/// <summary>
/// Whether the client trusts the certificate the server presents: the system, with its chain and the name of
/// Host, or, with Certificate Fingerprint, only the certificate with that SHA-256, whatever its name, authority or date. There is no way to
/// trust any certificate. It keeps the fingerprint of what the server presented, for the error that says whether to trust it.
/// </summary>
internal sealed class ServerCertificateTrust(string? pinnedFingerprint)
{
    public string? PresentedFingerprint { get; private set; }

    public bool Refused { get; private set; }

    public bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        PresentedFingerprint = certificate is null ? null : CertificateFingerprint.Of(certificate);
        bool trusted = pinnedFingerprint is null
            ? errors == SslPolicyErrors.None
            : PresentedFingerprint is not null && PresentedFingerprint.Equals(pinnedFingerprint, StringComparison.OrdinalIgnoreCase);
        Refused = !trusted;
        return trusted;
    }
}
