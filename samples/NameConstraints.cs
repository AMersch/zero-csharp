// Example: name constraints (lib/CryptoX509NameConstraints.cs). A CA
// certificate can limit the names of the certificates under it: a company's
// root for its own domain only, say. Each case builds a chain to a root with
// such constraints and checks the flags each certificate gets against what
// .NET 11 on Linux reported for the same chain (scripts/name-constraints/,
// OpenSSL 3.5). The certificates are P-256 ones made by
// scripts/name-constraints/make-certs.sh.
// Exit code = number of failed checks.
// Build: ./build.sh NameConstraints

using System;
using System.Security.Cryptography.X509Certificates;
using F = System.Security.Cryptography.X509Certificates.X509ChainStatusFlags;

namespace NameConstraintsSample;

public static class Program
{
    static int s_failures;
    static int s_checks;

    public static int Main()
    {
        // name, then the chain from the root down to the leaf, then each
        // certificate's flags from the leaf up, as .NET 11 reported them.

        Case("dns-www.example.com", C.rDns, C.lDns1,
            [F.NoError, F.NoError]);
        Case("dns-example.com", C.rDns, C.lDns2,
            [F.NoError, F.NoError]);
        Case("dns-badexample.com", C.rDns, C.lDns3,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dns-other.org", C.rDns, C.lDns4,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dns-WWW.EXAMPLE.COM", C.rDns, C.lDns5,
            [F.NoError, F.NoError]);
        Case("dns-two", C.rDns, C.lDnsTwo,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dns-ip-only", C.rDns, C.lDnsIp,
            [F.NoError, F.NoError]);
        Case("dot-apex", C.rDot, C.lDot1,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dot-sub", C.rDot, C.lDot2,
            [F.NoError, F.NoError]);
        Case("excl-sub", C.rExcl, C.lExcl1,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-other", C.rExcl, C.lExcl2,
            [F.NoError, F.NoError]);
        Case("excl-same", C.rExcl, C.lExcl3,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("both-excl", C.rBoth, C.lBoth1,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("both-notperm", C.rBoth, C.lBoth2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("ip-in", C.rIp, C.lIp1,
            [F.NoError, F.NoError]);
        Case("ip-out", C.rIp, C.lIp2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("ip-v6", C.rIp, C.lIp3,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("ip-dns", C.rIp, C.lIp4,
            [F.NoError, F.NoError]);
        Case("mail-host", C.rMail, C.lMail1,
            [F.NoError, F.NoError]);
        Case("mail-sub", C.rMail, C.lMail2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("mail-subject", C.rMail, C.lMail3,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("mail-case", C.rMail, C.lMail4,
            [F.NoError, F.NoError]);
        Case("maildot-sub", C.rMailDot, C.lMailDot1,
            [F.NoError, F.NoError]);
        Case("maildot-apex", C.rMailDot, C.lMailDot2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("mailat-domaincase", C.rMailAt, C.lMailAt1,
            [F.NoError, F.NoError]);
        Case("mailat-localcase", C.rMailAt, C.lMailAt2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dir-in", C.rDir, C.lDir1,
            [F.NoError, F.NoError]);
        Case("dir-canon", C.rDir, C.lDir2,
            [F.NoError, F.NoError]);
        Case("dir-out", C.rDir, C.lDir3,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dir-empty", C.rDir, C.lDir4,
            [F.NoError, F.NoError]);
        Case("dir-equal", C.rDir, C.lDir5,
            [F.NoError, F.NoError]);
        Case("dir-shorter", C.rDir2, C.lDir6,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("uri-sub", C.rUri, C.lUri1,
            [F.NoError, F.NoError]);
        Case("uri-apex", C.rUri, C.lUri2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("uri-urn", C.rUri, C.lUri3,
            [F.InvalidNameConstraints, F.NoError]);
        Case("urihost-port", C.rUriHost, C.lUri4,
            [F.NoError, F.NoError]);
        Case("urihost-sub", C.rUriHost, C.lUri5,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("cn-dns-out", C.rDns, C.lCn1,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("cn-plain", C.rDns, C.lCn2,
            [F.NoError, F.NoError]);
        Case("cn-with-san", C.rDns, C.lCn3,
            [F.NoError, F.NoError]);
        Case("cn-dns-in", C.rDns, C.lCn4,
            [F.NoError, F.NoError]);
        Case("cn-one-label", C.rDns, C.lCn5,
            [F.NoError, F.NoError]);
        Case("cn-bad-hyphen", C.rDns, C.lCn6,
            [F.NoError, F.NoError]);
        Case("cn-ip-san", C.rDns, C.lCn7,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("cn-underscore", C.rDns, C.lCn8,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("inter-ok", C.rDns, C.iNc2, C.lI1,
            [F.NoError, F.NoError, F.NoError]);
        Case("inter-out", C.rDns, C.iNc2, C.lI2,
            [F.HasNotPermittedNameConstraint, F.NoError, F.NoError]);
        Case("inter-excl", C.rPlain, C.iP, C.lI3,
            [F.HasExcludedNameConstraint, F.NoError, F.NoError]);
        Case("inter-cn-not-checked", C.rDns, C.iName, C.lI4,
            [F.NoError, F.NoError, F.NoError]);
        Case("inter-dir-out", C.rDir, C.iDir, C.lI5,
            [F.NoError, F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dir-san-in", C.rDir, C.lDirSan1,
            [F.NoError, F.NoError]);
        Case("dir-san-out", C.rDir, C.lDirSan2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dir-san-excluded", C.rDirEx, C.lDirEx1,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("dir-subject-excluded", C.rDirEx, C.lDirEx2,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("dir-excluded-other", C.rDirEx, C.lDirEx3,
            [F.NoError, F.NoError]);
        Case("multi-rdn-in", C.rMulti, C.lMulti1,
            [F.NoError, F.NoError]);
        Case("multi-rdn-out", C.rMulti, C.lMulti2,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("excl-mail", C.rExMail, C.lExM1,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-uri", C.rExMail, C.lExM2,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-ip", C.rExMail, C.lExM3,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-none", C.rExMail, C.lExM4,
            [F.NoError, F.NoError]);
        Case("subtree-min", C.rMin, C.lM1,
            [F.HasNotSupportedNameConstraint, F.NoError]);
        Case("subtree-max", C.rMax, C.lM2,
            [F.HasNotSupportedNameConstraint, F.NoError]);
        Case("subtree-min-other-type", C.rMin, C.lM3,
            [F.NoError, F.NoError]);
        Case("mail-no-at", C.rMail, C.lMail5,
            [F.InvalidNameConstraints, F.NoError]);
        Case("mail-no-at-dns-root", C.rDns, C.lMail6,
            [F.NoError, F.NoError]);
        Case("othername", C.rOther, C.lO1,
            [F.HasNotSupportedNameConstraint, F.NoError]);
        Case("othername-dns", C.rOther, C.lO2,
            [F.NoError, F.NoError]);
        Case("rid", C.rRid, C.lO3,
            [F.HasNotSupportedNameConstraint, F.NoError]);

        // IgnoreInvalidName overlooks every name constraint flag, as on .NET,
        // and the elements still say what was found.
        using (X509Chain chain = NewChain(C.rDns))
        {
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreInvalidName;
            bool built = chain.Build(X509Certificate2.CreateFromPem(C.lDns4));
            Check("IgnoreInvalidName", built
                && chain.ChainElements[0].ChainElementStatus.Length == 1
                && chain.ChainElements[0].ChainElementStatus[0].Status == F.HasNotPermittedNameConstraint);
        }

        Out.Line($"{(s_failures == 0 ? "PASS" : "FAIL")} Name constraints ({s_checks} checks)");
        return s_failures;
    }

    static X509Chain NewChain(string rootPem)
    {
        X509Chain chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(X509Certificate2.CreateFromPem(rootPem));
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return chain;
    }

    static void Case(string name, string root, string leaf, F[] expected) =>
        Case(name, root, null, leaf, expected);

    static void Case(string name, string root, string intermediate, string leaf, F[] expected)
    {
        using X509Chain chain = NewChain(root);
        if (intermediate != null)
            chain.ChainPolicy.ExtraStore.Add(X509Certificate2.CreateFromPem(intermediate));
        bool built = chain.Build(X509Certificate2.CreateFromPem(leaf));
        bool same = chain.ChainElements.Count == expected.Length;
        F all = F.NoError;
        for (int i = 0; same && i < expected.Length; i++)
        {
            all |= expected[i];
            same = Status(chain.ChainElements[i].ChainElementStatus) == expected[i];
        }
        Check(name, same && built == (all == F.NoError));
        if (!same)
        {
            Out.Write("    got     ");
            for (int i = 0; i < chain.ChainElements.Count; i++)
                Out.Write($" {(int)Status(chain.ChainElements[i].ChainElementStatus):X}");
            Out.Write("\n    expected");
            for (int i = 0; i < expected.Length; i++)
                Out.Write($" {(int)expected[i]:X}");
            Out.Line("");
        }
    }

    static F Status(X509ChainStatus[] status)
    {
        F flags = F.NoError;
        foreach (X509ChainStatus s in status)
            flags |= s.Status;
        return flags;
    }

    static void Check(string name, bool ok)
    {
        s_checks++;
        if (!ok)
        {
            s_failures++;
            Out.Line($"  failed: {name}");
        }
    }
}


// The certificates (scripts/name-constraints/make-certs.sh).
static class C
{
    internal const string rDns = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/aADAgECAgFkMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBETlMwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARzXSWiB75TIIOhTSUnh0bK
EsDoNnssqsYZQBijHFmdRoCxaevsxNJ2rxQAmfF0uvN2iwuy4Qb74M5UZ5al+e20
o0IwQDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAdBgNVHR4BAf8E
EzARoA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSAAwRQIgOGUrJXq1t8Ro
OPICmyKDiI0HSrBKwunuXKuoM2CcWTECIQDIff386C+qhxqDc8F9jMaKe20F1b8J
x53wYPa9V8hbnA==
-----END CERTIFICATE-----
""";
    internal const string lDns1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgIBZTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQoD3gX0EfRafoY3tb36Rtycv/o
xP5fKbYu0JxJfwnmDd/xxfaR5xsMX7BCRVmKOAhut8iAUUVgwMcwc3FgYVCIo1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSAAw
RQIgcGa3p1zJ8Y/qOLGj79/Byyqqdhs7heOwKGBw7gF62c4CIQDfCA/VrJP5B6sV
9rRZSo7AoYOPmoH/mMUWqQmPwwU6wg==
-----END CERTIFICATE-----
""";
    internal const string lDns2 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQSgAwIBAgIBZjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS57o23X6L6jM4Ule4l2X5cXhcQ
rCL614/kLkZ163kB69Fsvr3SSFtXJn9raIruwBcM2aTSopixtfqK20o/+Jsao00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNHADBEAiA0
kGHtFjcO9eDlOFdIY1hoDdD1RkCxoGrNv2yCpRiXxgIgGCEbyRl6YLkbw5bv3+kr
Lc/UfgSY0vrd+RDrD6FlYPY=
-----END CERTIFICATE-----
""";
    internal const string lDns3 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBZzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAR+6c+tYKFSGVuqyfaAjM/6Xc9E
sf/g+z5NPpT7yfvd1YqQXtOL54ijAAu6GScbWQVJ/TCEqm9T0aw2gQzBMW8To1Aw
TjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAZBgNVHREEEjAQgg5iYWRleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiEAg6tQyqhqppYTZfKEu5FwD6ViYpzW21GE1l/baO42P1MCIFWFKfjxC855KYrw
Qh1tk84rM5fX5AWMLObze3kS7mJt
-----END CERTIFICATE-----
""";
    internal const string lDns4 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQKgAwIBAgIBaDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS8/pcr8hHQBEPa9EFdg+tniOGZ
2w8xjuKETeCe7WZZ1nezXrmlcUOMOJ0pwEkWqts4NKsBIT0X7Z1Dv3CFCNXdo0sw
STAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAUBgNVHREEDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDRwAwRAIgNPYc
6a4NF4G5Hv9Mq934kSyU7r38ezNOdm9D+HkCM0wCIEd4fcMEONt2f2T9z8s0XPRu
Ajpd1g1tF7Fi918WMU8y
-----END CERTIFICATE-----
""";
    internal const string lDns5 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQigAwIBAgIBaTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAThYLVUahA3IrqL/kliMH7sDSYK
cMXy9Y6ALIoV5Xu+QQ7pAsk/e+4V9I3RojRicwkz7oTg2n1Z552MtnTjZrcio1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg9XV1cuRVhBTVBMRS5DT00wCgYIKoZIzj0EAwIDRwAw
RAIgTjyIhwR3z1wTDLO+N23Njgzy628gRdpI3K2PNVPE5VYCIHSXv1xJFqufnPsr
rJRDk/jbb5Rk5H5TAu/YHuS8u+bd
-----END CERTIFICATE-----
""";
    internal const string lDnsTwo = """
-----BEGIN CERTIFICATE-----
MIIBbjCCAROgAwIBAgIBajAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQlAobEnzY3Y9+XSW5ZFHim5kxX
gM4GTRuwLOGGLnVOm/GDCVL9iumBOGpxaFCAHWzoB+vgTaZh1LduX47nwXWNo1ww
WjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAlBgNVHREEHjAcgg93d3cuZXhhbXBsZS5jb22CCW90aGVyLm9yZzAKBggq
hkjOPQQDAgNJADBGAiEA78Y1xQVTolPmpKvyXd0aXw8VzRUX95JvjcKC21iNdzMC
IQDQy+CYH78Rvk2RJNhi6e1beZQcPRWWygltY1mOR+pKgQ==
-----END CERTIFICATE-----
""";
    internal const string lDnsIp = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/aADAgECAgFrMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABMwC4z10nK1kHNBgtckDm0LFuS4f
ZLx5Q6r3NZMTsLUR0dPWgtGHM5DPCWGRPm0HeAhNgmyZ7ZXczv0MFjB5dU2jRjBE
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMA8GA1UdEQQIMAaHBAoAAAEwCgYIKoZIzj0EAwIDRwAwRAIgKqqcsMqPB5fp
om35l2O36nyWLIFIHsFzmODMV8zSbNYCIHJVCfpjg23jYres9aH0cUlV+TrvCzBU
UMGId9Auh6l3
-----END CERTIFICATE-----
""";
    internal const string rDot = """
-----BEGIN CERTIFICATE-----
MIIBWDCB/qADAgECAgFsMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRG90
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBEb3QwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS8LyninPC8jyNKUVOLuO40
KQ/N2Y9bQxqYFJC3dL7PQvGLOHwwUOIfcqEGkNyqMMAJPXh05GGeTHwmu/8MTrq5
o0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNVHR4BAf8E
FDASoBAwDoIMLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYCIQD3MLx9Syzh
xrE4bx5GWOk0IP8N7VRbOdyf4d/CDgsYTgIhALo3/SqpQLTGKCUbZyyRLKtqwiyQ
4n+uI887tb7sBvU5
-----END CERTIFICATE-----
""";
    internal const string lDot1 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQSgAwIBAgIBbTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARWL+SMcUEuITGLuuYLNnID9ckz
YFBDoBTQ9qTfW/1XYeGzGXXC/xcsnxOcY2qnYk0hbYuPb1MgtIT8F8iUJChno00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNHADBEAiAB
Lr3LZdZncI0/KnpJJFXtPpXldr35z3/Eivn/LaYrXAIgZpubvBDJCsjrvISnl/Nk
tqJVCqtQTs8ZZsXLk72Ivas=
-----END CERTIFICATE-----
""";
    internal const string lDot2 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQagAwIBAgIBbjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARIEER9JGHHBIf2oYB6j9+r9VP1
eJWdnEQiALb3ba2RidikkflAKTKDrKN7J7ld5lv3SEFUnOOPGbFDeMCkjFYPo08w
TTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAYBgNVHREEETAPgg1hLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUC
IH7HBSuVGUOaHPrud5H+4crG1pzug5fCqHOQa5pROHo8AiEAivuYsjgOJzTfV303
E3Q1sv9YiUqJI/yG/M37QsEpjPU=
-----END CERTIFICATE-----
""";
    internal const string rExcl = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgIBbzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEV4Y2wwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASGMCHROs/MZ0H6SRaV
cLu+ZUPHuBJNeerWMPTnqCXOPqNFjF1ClTRw7lNKphYMH9AvOIzGVjq33MmCoGX+
7VbLo0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoRMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUCIQDe
i8Zc52m9SFkKsZ0AXTiak5Ri5E9uj/wrbBTzDYR5TAIgcviNIruvJ2kI3lQirmcs
zOQIApq5gBZnZMaGJQrAPzI=
-----END CERTIFICATE-----
""";
    internal const string lExcl1 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQugAwIBAgIBcDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEC7OBqHXYvWns2hTSL83ne0ao
jnMnEoaa0hrJ8fneDF+wfNpoR6MjRi/hc9Ktu9v5pfDGpsAXwiZVq3NnVGWtEKNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4IReC5iYWQuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
RwAwRAIgCxjY5ACDAtwsfH6mP5lFclXVd/2YcNdQi4MG0OUQLFUCIFqrjvlr3UjY
lqI3DmfffazPn3+pTHlvoDKlg8WE3Lqt
-----END CERTIFICATE-----
""";
    internal const string lExcl2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgIBcTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEVtiewKFxhOes/w/kPwA5de9P
M1SgdN0nzfEeVUoNeGpSpvsg+m9iJ07Db3PAJH26pu1Cx0A+NOUNMd1LFWep/KNS
MFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGwYDVR0RBBQwEoIQZ29vZC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNI
ADBFAiEAgpa7cQ3Ny7SoyKPz2T5oIXcen9lEv1/YeTw6ZJgHKtcCIHZiREll7I9n
IOfW/PG8/yVS0MiQZwmxQ5J0u5lCherv
-----END CERTIFICATE-----
""";
    internal const string lExcl3 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgIBcjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEiJrbLqmnfmvu1W4NMsexV6ch
20bzGMSXgDHBfzulKfr2+T9iKYR54UJEAD4zCwc6h7JRsuUmgXjXWEXSYFndUqNR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIA42vtLrs2i0F3qEEPtQYxvhdvPDkZHn8JNCE9YmnJIoAiEApDZKzswTrUy0
Jio9JSzujam+3ODhhxhL7VET0aUfyaI=
-----END CERTIFICATE-----
""";
    internal const string rBoth = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARSgAwIBAgIBczAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEJvdGgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQ/9CxNUxMuQcmNd7ru
aHbFW8eBZwgfAx9REXOQpdFoDF5p+s1Jbva/Tv7DGAdk41dmano16N5b3z/G374E
QbPpo1cwVTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAyBgNVHR4B
Af8EKDAmoA8wDYILZXhhbXBsZS5jb22hEzARgg9iYWQuZXhhbXBsZS5jb20wCgYI
KoZIzj0EAwIDSQAwRgIhAKnmM1Hc/BR7L/O9cHOu6osgs1ol/RDFfHdt4gUoiaqE
AiEA288cxNM6pCfCM6DBk2ZDOiM9NFHnWnFPNO4H7bfiviA=
-----END CERTIFICATE-----
""";
    internal const string lBoth1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgIBdDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAELHGhWlwTr70hVsI3AIDaWXxS
N9j8amymULfBcxn7Gbf6feYu3n4IPKd7h1IAwt36yBThb57Mpd/K+9UvPpgla6NR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIBL5vm1Q2dW1WlK1pcoNxm179pqz5SRx4Yotwj3Y2a1PAiEAlpN88CYaKkWA
vMkD9oR1k8nywl9zxzkvn2bCDqnO5zs=
-----END CERTIFICATE-----
""";
    internal const string lBoth2 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQOgAwIBAgIBdTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEweYQ6b9v8T32nqun/glylZE4
iPhZgC/Y63g+gN5IzcoW/QbeDWSQSyMkUw0kdpCqsFlURPz6DrWpSlqmwWlOoKNL
MEkwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFAYDVR0RBA0wC4IJb3RoZXIub3JnMAoGCCqGSM49BAMCA0cAMEQCIEc8
K8QZBJr18/z5v6LHzASIm/sQM+U0OaN4XrQRjMMUAiB/JfzWNMXD+ugJ9nVM2MoE
X/a7y0SpJ/FL3ezubYzT1w==
-----END CERTIFICATE-----
""";
    internal const string rIp = """
-----BEGIN CERTIFICATE-----
MIIBUjCB+KADAgECAgF2MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjASMRAwDgYDVQQDDAdSb290
IElQMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEPZNMdfBhIRpJLFAEXo/mXVFI
rk8gLL7EFOykoKDQr1OZZMSOiIfBjET3RXdF11GcOllVYDVSdfMHIDwZ87RlaKM/
MD0wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwGgYDVR0eAQH/BBAw
DqAMMAqHCAoAAAD/AAAAMAoGCCqGSM49BAMCA0kAMEYCIQDFXiCEoM4npMom4nJx
3AZ2O1B/KcjWOct0ogmted4KmwIhALUKGrTOzi19b5ZZfshdXGS1g6Qjupvo1LbR
ZWxF9WZa
-----END CERTIFICATE-----
""";
    internal const string lIp1 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB/KADAgECAgF3MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEnpfLp8uqyY5dNRaaCo8Q6+kLtnwm
m+tbJlWDQts48Gn8ug8uicD+rf6KhMAnTp/nwh7nR6aBNzCl5X54ALaK+aNGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECgECAzAKBggqhkjOPQQDAgNHADBEAiA/BTVRyrXisvkB
Gqi2XLNrPUGqPtTR4B9GlvdVJhtUAQIgOmUHQGv+bLo8nXItr0svYlDEIEoH3KgH
DV3a2X9Gf/0=
-----END CERTIFICATE-----
""";
    internal const string lIp2 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/KADAgECAgF4MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfeeO0bBzFurCm10QYqeoEQqe3Rci
ycjXyn69HV9w6uYbe4nqLevvP4wF4NjQv1jpeN8AfHEI6wlSCc8c/O1Qw6NGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECwAAATAKBggqhkjOPQQDAgNIADBFAiBTkxALhQpaP0XV
p9RgDeO3L7/NSua+z/kyxAM3bQyxIAIhALJ4G39EgCMHG/3rWgTMM12MoEnwdDIJ
MC57+hRzilyR
-----END CERTIFICATE-----
""";
    internal const string lIp3 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgIBeTAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABN8GwpELr7eIVNa0A9tZfeN+T0EZ
K35+AyNf+26N/FF2LYpKRyRdkcQlqTJ3Se7sAk585XlJ40/UTqiso3xmry2jUjBQ
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBsGA1UdEQQUMBKHEAAAAAAAAAAAAAAAAAAAAAEwCgYIKoZIzj0EAwIDSAAw
RQIhAOmUFzqiH7gUSW8IoSRO/JpcmetjH8KnTHqH+XeaGcywAiAoWUb1c0sQA6dd
J+zEn4aC6Bsu8ZR6fRb9f5COMlr02w==
-----END CERTIFICATE-----
""";
    internal const string lIp4 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgIBejAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABCfEYEZdPqBQeU/9CWPVudbdo2p8
ct1K8daLaLgB7/bqaPLp1bkftBJ+vryS6asGkvvsZmtn1KU2CraGtNyW7WejTjBM
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBcGA1UdEQQQMA6CDGFueXRoaW5nLm9yZzAKBggqhkjOPQQDAgNIADBFAiBf
sI1WkppPi095W+isDMZBXtF4JZip4E6dwrqsb/HPogIhAIoUpUIMvbBEFxlrAA8P
ERzhFKMvduxdgOPmBQGuCQFm
-----END CERTIFICATE-----
""";
    internal const string rMail = """
-----BEGIN CERTIFICATE-----
MIIBWTCB/6ADAgECAgF7MAoGCCqGSM49BAMCMBQxEjAQBgNVBAMMCVJvb3QgTWFp
bDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVJv
b3QgTWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABLnvktbOMNBBUV49uTXl
O3fUyjAx+FE3LfzmFJUZ9BSUjcxl8oHHj60AXXveiyn95Wa+Bqa7StOF49jQDs1+
PJKjQjBAMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMB0GA1UdHgEB
/wQTMBGgDzANgQtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBGAiEAyEx8ay5W
PhYOU5yRURq5lrLaGEHfLb6aZzfFSNTn+cwCIQDV5Yl6iGSLhH28gjB7VCiBWI+a
jBFa8KZw3mZD9aD1vA==
-----END CERTIFICATE-----
""";
    internal const string lMail1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQegAwIBAgIBfDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE1QX4Nf1HuwBN5yCY+kmbvq+p
AT+SPezC8K1ZbJ1ALoIn7AnW3773IS8OeGiFa4VKtmCXqBRrouVirJyvGlIm1KNP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENYUBleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBG
AiEA2WlfchbI0MDTha28uJPrN+IP5JEBcgMvU77yAQNA2zoCIQCz+et4Zkxyh1Yh
GytXylbYIIRW4fEwGQ71XTTwKsqG0Q==
-----END CERTIFICATE-----
""";
    internal const string lMail2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQugAwIBAgIBfTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE68eklTauU6qxy1SVkuxuN+Ew
s6SkYZKBl5R/aigeDwypdOZCJBTF+UPMNEELcrOTXecuvbwmsiiMkAjtK5x6f6NT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4ERYUBzdWIuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
RwAwRAIgdDp4H+ob+C9dwSa8yJs41FfjvHEBotvgpgK0+b3ylzsCIBaR4wjNV8yn
Sq074KLvDf9U+MpIce95qPP7zn/AX8g0
-----END CERTIFICATE-----
""";
    internal const string lMail3 = """
-----BEGIN CERTIFICATE-----
MIIBdTCCARugAwIBAgIBfjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQ0wCwYDVQQDDARs
ZWFmMRowGAYJKoZIhvcNAQkBFgt4QG90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABOTtspAEC0SwAjQqXUs6SMC9IWPitbQjfJ+bATUF/is9cYmD4Usq
nlU74e1TYmBJRsxkq+xOCF95I3KlCR3HU6ejRzBFMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMBAGA1UdEQQJMAeCBXgu
b3JnMAoGCCqGSM49BAMCA0gAMEUCIQDtYp7Hcj9jma6VBsGT6qQVVtyJUHSQaKKG
1OFFLWeo/QIgZs21K7oDQdBcd1ooWZicFiu4AUI3GDJQazxr97Ud+iI=
-----END CERTIFICATE-----
""";
    internal const string lMail4 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBfzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfsfcxiDrqDIMXYqgmH//C8XZ
RbRj8E+R2RZjNt5aOzVaGl/jjqQlWlJqqyn3Yd/ibhKokAe8Kp7IOK/ZY7XR66NP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENQUBFWEFNUExFLkNPTTAKBggqhkjOPQQDAgNIADBF
AiEAwLENRztAYcY26C7BIBdQezMIaKOoT1+VSmHmTkZw2yYCID6AqVjjgWuTBHPd
d/hwofgJAgEv3UmdEwau8iR4Na5Q
-----END CERTIFICATE-----
""";
    internal const string rMailDot = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgICAIAwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBNYWlsRG90MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAExeRQ03va
+/XAQr0Q35Wtz1a+m6A3PUofUu1m93KbvtXyHahPj50JxoF3mxxkd1Q+zuuCy6Yt
xAVi1L17FaowuaNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HgYDVR0eAQH/BBQwEqAQMA6BDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiEA4ifHVJKL2Ctm/hQ2KZJRW2XVnW4nUxF8zv1YXoSc5cUCIB6FkKNdKh4AwBv2
cLpMZsSw9c7WH5OSeCIBD1SetWOr
-----END CERTIFICATE-----
""";
    internal const string lMailDot1 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCAQ+gAwIBAgICAIEwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABMelUSFYsA8S53w9S1SN
7awaACXvEQdHf7N/iRBCW1uB1nExER4ZZCFcW4CjJykHMd/FLUtzI2fo86MExuOc
HcCjUzBRMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBwGA1UdEQQVMBOBEWFAc3ViLmV4YW1wbGUuY29tMAoGCCqGSM49
BAMCA0gAMEUCIQDIscKsB9gI3hXx5uov67qVAUYIiOKOTwkUL7lHVF2jlwIgedwk
tV+kFLUdDcOpfIr05Klubp/8EDf1FP4QHCrznmE=
-----END CERTIFICATE-----
""";
    internal const string lMailDot2 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQugAwIBAgICAIIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABDNyfpBC/GGwSCBjvd4f
gmp1Jpi78ZJ/bW7Bou4fvEyzbbZwmhbfKb5MxJx8oIlVOfagXkm8wR+bHrzLY/T7
s0+jTzBNMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBgGA1UdEQQRMA+BDWFAZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SAAwRQIgDjvJbiHq4sOql7KdAmo5HKPNOATTndt43D48/bQt6jsCIQDrMt4QQuoS
u/SFcjkq7rVY1IbvBdURT8V4t1CcwUScrQ==
-----END CERTIFICATE-----
""";
    internal const string rMailAt = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgICAIMwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IE1haWxBdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABF7RemfiXzGM
3nOS2+SvMoN+ejslqaNdPIGHyg/mb4fqwfyjfTokWmZ0h2InW0SeV9oCY4sFkq9O
nAcF31eYNi6jRzBFMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCIG
A1UdHgEB/wQYMBagFDASgRBib3NzQGV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIQC/OymP/GAUhADSDamxNIS1Hk9QGmVng8sNTAbMQ4tvSAIgV30S9e1ff5bF
4qmbMrtEsqcoo7Y5fcMSdhqtOUa4Y4M=
-----END CERTIFICATE-----
""";
    internal const string lMailAt1 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIQwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAELaeF9wpRjeLP5SEjyk3V
KU3KEZCEeSfUbFNNtNcqdMWOKx4ANYvtrSL5tTh1WMMYHUsGtHHrpTEZM/Usd+/z
taNSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQYm9zc0BFWEFNUExFLmNvbTAKBggqhkjOPQQD
AgNIADBFAiBOPLn435cePxOXlRkXZtYlUONwIXp8BodaUc/aeGecTgIhAKc6rMaN
jtoEMWXlCzJDnFeXembj34PF0xGIc2eGb6BO
-----END CERTIFICATE-----
""";
    internal const string lMailAt2 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIUwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAETotSHGGcNuW2RsJNZtqx
CH25KYivt6GYHzwsYRmxmZvNs/uv8cKdZqa6U57U88xHgf491HFDU7hIjEHgbPIK
JqNSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQQm9zc0BleGFtcGxlLmNvbTAKBggqhkjOPQQD
AgNIADBFAiB5iWlDCVPG0sR/mwWWKRRNbRbOGxyT9mnhfoo4sHW/fAIhAMZEcR7R
VqqZlux9hnkTmWnOP7STrUL8OOykyqhKFMKW
-----END CERTIFICATE-----
""";
    internal const string rDir = """
-----BEGIN CERTIFICATE-----
MIIBazCCARGgAwIBAgICAIYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IERpcjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABPWRWNQ7x5+gea3CFsaS
mYgjjnFoGyNDKGeOPkDKxZ/tcfORZ+JKgITbv3YOwPbMiDIpV5ExfU5diotWoJ6i
aD6jVTBTMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDAGA1UdHgEB
/wQmMCSgIjAgpB4wHDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFjbWUwCgYIKoZI
zj0EAwIDSAAwRQIhAP3bI1H6fF/vGD+1tE1SDEsMGMHvF/FHrI/zb5703SpNAiAp
KBnrFThezdG2SIJ6PA8rEzTmNvn0iyEc/zxH/UKTlA==
-----END CERTIFICATE-----
""";
    internal const string lDir1 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQmgAwIBAgICAIcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABC0sCVlAawXXTLLher17DuJXsev7fgqWcQiGWEShi1WOKBaAlCQO
cZypE/RFjw23H6IWJPzAcLRlVoaJhQwld8ejNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0kA
MEYCIQCM5DyMjjWIkec8lNZ1NolL2P19dWBVkP6x5ntodPIy5QIhANA7ngXupTKC
LpXP52G+kA2HifFIDUOHJgaFhMKRDoHL
-----END CERTIFICATE-----
""";
    internal const string lDir2 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQ2gAwIBAgICAIgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAvMQswCQYDVQQGEwJV
UzERMA8GA1UECgwIICBBQ01FICAxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAATHLnfuTKyTO4ts1xeHuiwgAn+IeOz3qe1+qTrhfRJkbOn7
j3rXiYwOryfMWcXGeWWkx59/hndcWVHOnTRoZ5aiozUwMzAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQD
AgNHADBEAiAhkvJrIqOI0oycv85HDuZoBeAZcKx4+T0qBteA8GHTDgIgcsiTa2Et
LSfCmdNTPWbYs0nnnKVNAFsxADHmZedqBn4=
-----END CERTIFICATE-----
""";
    internal const string lDir3 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICAIkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAsMQswCQYDVQQGEwJV
UzEOMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAASnP386NAGaqFpsk3Zu7b6spu+C95w1YCuEdg64/OAlCGJWJDJA
o1qJuqXOTaPq4qThJHeVmyWCFcqUk5jQjrxjozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiAtg2zlbBzAhI1JFoCY7s+1YmbGC+SPKLtEqsEmM4FF9gIhAJhfUyUHpSgb
6b5by4cUL47eDyBpEm0KVixt8dMA4n2S
-----END CERTIFICATE-----
""";
    internal const string lDir4 = """
-----BEGIN CERTIFICATE-----
MIIBSDCB8KADAgECAgIAijAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMAAwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAASHMfD3GUg+34a5D8TFy81hmS5tmeoREP9u5W/ro9tPRPyA
RJj0JGYc28HyVQZ7K7+bVreyjI+3DN+e3mPRD6iIo0cwRTAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAQBgNVHREECTAH
ggV4Lm9yZzAKBggqhkjOPQQDAgNHADBEAiBkpZryMlRo39QsqeGYFMP1r82YYQCM
i/pB3JX7SzAVnwIgeWfOO1tUEwLcKzwiHRPdLY1jioDMrKkE2TmvwhSkWGU=
-----END CERTIFICATE-----
""";
    internal const string lDir5 = """
-----BEGIN CERTIFICATE-----
MIIBUzCB+qADAgECAgIAizAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBwxCzAJBgNVBAYTAlVT
MQ0wCwYDVQQKDARBY21lMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEwAB55yHo
oUC5/vgP2AJprMjuc1ptUpVn8BJ0mcsmw4VbRxX6cJzpoz1ff8d/sRl0w8ltCbvB
4Xd3eqZSJGGTEqM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYD
VR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhAJKnwS++ZZSYlUgM
q9mjRU3z/MXq6HPzMnH//IFNJoQ6AiAA08r381K3kggO+T8/7vTn18x7M/2My41m
Pp7s0F04lA==
-----END CERTIFICATE-----
""";
    internal const string rDir2 = """
-----BEGIN CERTIFICATE-----
MIIBeTCCAR+gAwIBAgICAIwwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBE
aXIyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFDESMBAGA1UEAwwJ
Um9vdCBEaXIyMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEFS1aZvVtwx9JxpFu
IA5blgrozvDZCj/wRknwndFH+AC3E5ec8Cac9a68jeKzAtzZ7r7Nx3v28UB3/wiU
5cFJHaNhMF8wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwPAYDVR0e
AQH/BDIwMKAuMCykKjAoMQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgG
A1UEAwwBeDAKBggqhkjOPQQDAgNIADBFAiEA6YxhXSAnSiLtRcTzFeJFpDmW0/pN
nn/b59Q1vWtrbAQCIH3uKFivTMuAC9rdR3D75KvOBgsX9h5cmbyHe6eelorz
-----END CERTIFICATE-----
""";
    internal const string lDir6 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB+6ADAgECAgIAjTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IERp
cjIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAcMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIWaJ/wz
Q2Jz5Xp96TbZE9+oS05PwJCT2qZfH8jqIEesYOhOlilFFeG27ZnQgoGQJDDfpuRc
EpylP9pnUW7lhcSjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMG
A1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0gAMEUCIQCQy2258Bx9TKvY
Z8oh63qDlRuAHT7URlgSBOr6hS1ZUgIgQUCUAFjPXV6SjCxNY3I4v2Bh5NYf6Wx7
dWVKtSTEbb0=
-----END CERTIFICATE-----
""";
    internal const string rUri = """
-----BEGIN CERTIFICATE-----
MIIBWDCB/6ADAgECAgIAjjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFVS
STAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgVVJJMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMRZEcBfFxeLda/+ucMrc
ZM+UdKlPj2xwGF/+jliL58+C9BB7NX4Gb7YJzC+BwKZxtjbKdKmu3iY/pwgZjLDc
l6NDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwHgYDVR0eAQH/
BBQwEqAQMA6GDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiBwxyP66MbW
RR0mU62F61HUOh/0/uNM/QD5VA7aDe/ZVQIhAKoQ7K+a14zV45NeiUvuXmWlWdLY
paH5b2KhFRe72Tvv
-----END CERTIFICATE-----
""";
    internal const string lUri1 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCARGgAwIBAgICAI8wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE2aFRPMaxigL+zH2wlPUUTv5F
GEU0DZZb7LDA1e0TvtG5FLGShR6tp+8nKWWp4OcjPzEnki1GIoHGHpbEYRhVVaNZ
MFcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIgYDVR0RBBswGYYXaHR0cHM6Ly9hLmV4YW1wbGUuY29tL3gwCgYIKoZI
zj0EAwIDRgAwQwIfUUEE0Z6/lTRxcDWekbhMHEX4wdQF8OnbK3OAVISzFwIgHNSp
XMRR2uBhsHEgvgte310mPVEJ6luXjBzSGocc6YE=
-----END CERTIFICATE-----
""";
    internal const string lUri2 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARKgAwIBAgICAJAwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE6RT02UQO8MGhwLLWwoNnAo9B
phUD69mGJEYubnxeNbH26ARF1brnfy/V85bJC9ZqkAJkbrTw3XZYYzYMu83WmKNa
MFgwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIwYDVR0RBBwwGoYYaHR0cHM6Ly9leGFtcGxlLmNvbTo0NDMvMAoGCCqG
SM49BAMCA0gAMEUCIC1I/DtjQFrr0PfuynGyfokBz1Eush0lDw5/6CenQSKBAiEA
o4z5UrCM7/svorlVLyptBsvQsTaGbxcProlNyfMY/Cg=
-----END CERTIFICATE-----
""";
    internal const string lUri3 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAJEwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEEFlnATfQ8r2tD4oDnzBUeGQx
m7dtWL4Lciyy52/wD2iLKCOuqocFGr+ILLP8bbMK/16ce2hvx7cUWZDlV/dnk6NJ
MEcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEgYDVR0RBAswCYYHdXJuOmZvbzAKBggqhkjOPQQDAgNIADBFAiEAy9kO
3uYUYNr1bZqzI6QSLVF9Wa05p6kwVZmUtlNV6b8CIErRrAR78NWdP4f87DEdDLP0
itFDZyPDFJQEkJx2oU9o
-----END CERTIFICATE-----
""";
    internal const string rUriHost = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQagAwIBAgICAJIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBVUklIb3N0MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEYGtkvO2O
f14Z1w8qfxD40MItegLxong+nJUOBYWG6bQwD8K3hUEZYzyIaK45FxYHAa9OJ02z
/zx8TWJezkaEVKNCMEAwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HQYDVR0eAQH/BBMwEaAPMA2GC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUC
IQD0VroBQJrjqOgq+GFqxN2vzogyKLs53gzW/k64G4+tpgIgcsupmD1X0tDEMQYy
kxmVxwX2Nhn+WfWcbfcItQIezIA=
-----END CERTIFICATE-----
""";
    internal const string lUri4 = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARWgAwIBAgICAJMwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABCTYcC9XL15FGFhQN5rD
L89lpxzPHKUtXinJG5hAJCHCfm8hMJCdcPc/wO85bRYZkLGvHXp5Mx/wjQiT9ji+
WGKjWTBXMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCIGA1UdEQQbMBmGF2h0dHA6Ly9FWEFNUExFLmNvbTo4MC9hMAoG
CCqGSM49BAMCA0gAMEUCIBEdF9LMElHt6Be/L+GsGwucI96Ht0vsQ5y9osSU+rRP
AiEAwHIqy1pQQW6hmgFtuHYPShMY3ZULK8lyKBKuln9zE5Q=
-----END CERTIFICATE-----
""";
    internal const string lUri5 = """
-----BEGIN CERTIFICATE-----
MIIBbTCCAROgAwIBAgICAJQwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABH7FXJk407zxXQdVRljo
8He2LlYlqoy4hJE6zIc8bVoAPERt1wlaC6HAZlng6tVAt7uF2YwgXdL+n9oK2Q4r
FlKjVzBVMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCAGA1UdEQQZMBeGFWh0dHA6Ly9hLmV4YW1wbGUuY29tLzAKBggq
hkjOPQQDAgNIADBFAiB3/7s7756MgJWTNr2oq6qdx4o1jLTXAqLrz7YYTcv/6AIh
APRvxjavgpvUV+LXmH2gL5390C46KpuVJkh0ciH6xd6q
-----END CERTIFICATE-----
""";
    internal const string lCn1 = """
-----BEGIN CERTIFICATE-----
MIIBTzCB9qADAgECAgIAlTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXd3
dy5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT81kgqyJNn4/ts
Px16ucIblvaE/e7ZbPiEd1z+hf/FmF/IwRkFxcjLx1xhbxT2EQ7z/CSLVFnqNSW1
QIKBCcyhozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNIADBFAiEAlrFNWsa4Cyk+p08QSHSH
bKRPLgVHRG7hujP2hcV0BXQCIB2XdIjrG5eCoLdjaHJ2uJHItEhAEwn5WtBHaAUm
Yrtz
-----END CERTIFICATE-----
""";
    internal const string lCn2 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8qADAgECAgIAljAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVNv
bWUgTmFtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABMok8UUdAOmoaV488kyF
oIyC1AB/GuCZs+mnRIW7TlO06N2F/ZcSEnTWBRM4zbFj56GEpdU+PasWM17Lg/RQ
UFyjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0cAMEQCIEQZBzxSPhkG4BHRl2yvfZGfDWX/
5vJFaZkDEl/NfjsbAiBIzdqoRXZPv7t+58CRjkQzRcUbHlvDEeCndbd7udMALw==
-----END CERTIFICATE-----
""";
    internal const string lCn3 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ6gAwIBAgICAJcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARYe7baIZgHPWmMv43+
9/E5knpEIY/N7dMvlgzzgif9+vu1qlC13ZVoSESZei0sL9flwlJVHSrLSSHqgQ1a
BqGpo1EwTzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0E
AwIDSAAwRQIhALubZuADmGXMmiIgk75G45uOXUZ43dFnc/EG28zdiZ8nAiB/PY1L
jNvdo73BwnPtpAvs3wCxdNeYroAjSuhXMQczKQ==
-----END CERTIFICATE-----
""";
    internal const string lCn4 = """
-----BEGIN CERTIFICATE-----
MIIBUDCB+KADAgECAgIAmDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD3d3
dy5leGFtcGxlLmNvbTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABI/u0diEmIxW
UpvQDbn76tWtiZUy2OTQzyENmlhyLelqDp3Y/m5yU1gu1YQTyXkNG1m7ljNNA13D
IbUzlBFRouGjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1Ud
JQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0cAMEQCIAQO/0iiEcMO0fnDX2zk
qTEyM8tUimWbpWUpbgghLWgMAiAaq23KwKA+L6y6nvGq4rxWwZ244Qk1ntSYlLWE
26BU9w==
-----END CERTIFICATE-----
""";
    internal const string lCn5 = """
-----BEGIN CERTIFICATE-----
MIIBSzCB8qADAgECAgIAmTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCWxv
Y2FsaG9zdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABMMP+Litsriw3cDOLZwM
0d7QpfH4XocIQxB6tEayUPMBbD45x4zL0FUV/gX2vfr+tVFSvEG/2NFR7gmY6GS+
DfSjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0gAMEUCIARwthWTNvrspIFd2ioQEKU6iA7L
kYrdrjMw6tg+mbVhAiEA4iKPJ00Q10mmd4Lcx7FIANW6RkOZKUymRoGBO0yOoXg=
-----END CERTIFICATE-----
""";
    internal const string lCn6 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8aADAgECAgIAmjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCGEt
LmIub3JnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE41a+ucuFL7VJBPRHSEvp
+Vbu6yEBFebH5eOthGX3mAkm1cZerMHkXxYTdtKcEHupBB/Evi68w9U2RWAsS7R/
vaM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhAJC1WG4rDa/jkW2rwex+3FNhpWZc
pIkYziLWyydZEKfnAiAwIOVsBe2OsjQyRFTxl886JGsXoBI0YH9RUvS6JMCdPg==
-----END CERTIFICATE-----
""";
    internal const string lCn7 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQOgAwIBAgICAJswCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASRfXzPdtVL9D07l119
qTCzZi1dMnn0evVgRf3BU/gWYD4e2FZdU+bCV0e5YH3oMrkD8UjmW9OheHZ94nRl
+VwCo0YwRDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0kAMEYCIQDj
Qk649T4XqAKZUhJIQcUDT3EtDwNlyT2whcP5Mx1c4gIhALeTm8rSDJ8iA5HtaKzs
cBqeJS3Op+UnAkJ/tdVLJMpY
-----END CERTIFICATE-----
""";
    internal const string lCn8 = """
-----BEGIN CERTIFICATE-----
MIIBTjCB9qADAgECAgIAnDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXhf
eS5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARsWi4ofB6xpsJX
MUV5WX9E/WkOmDoo5pVr3aFAioi2+0RfeqcVZ0jPD9otNsyT+UviUxXMuezfCTq1
DUmbZt1wozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNHADBEAiAZM4aO+AzJtBNRC4tDuqqb
T5Y5rDPLJ3dAsKTegQDwhAIgG1R7hs5AFv0Mp9hmOC/g8QNaM08iArBYqssOvGYd
NbM=
-----END CERTIFICATE-----
""";
    internal const string iNc2 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgICAJ4wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlJ
bnRlciBOQzIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASVwE/cyhbAmGFW2Pb5
yVfhffO7DxxKc1gxjfdtiMwLdSfDQvkWt/1QJLS1FLgse+pyHe8NE1mLYzSChtzF
YInso0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoBMwEYIPd3d3LmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUCIQDH
3k7Kv2hra8gmcvcUJb2mS5zbYtsiUDHsaS7D3pLgHAIgLAJTE3uZaf9egVhRiIfZ
UGr0mh+qTacv1e7N3sVfdKI=
-----END CERTIFICATE-----
""";
    internal const string lI1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQqgAwIBAgICAJ8wCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABB9Yn9Vts692adSaTk+VjEuE
rrXv9Ukes3ReSc9rrFBI/e17XcqoMii/hwe/vaZs2riNd25o5mDO0Q4Ux/lC91ej
UTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNH
ADBEAiA+nZDMJAi5ijzXpN5/oyjqcSARpsafmG/bR4SbXm/umwIgfQamjxpz5tyX
uB+9/9ZFDFMkLojjEZ/u9iWPZPrRrfM=
-----END CERTIFICATE-----
""";
    internal const string lI2 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQagAwIBAgICAKAwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABAu50BXPy0CA5dC9LHqAr5Wm
iolXxPI8WnQtzNU00J66G4tf5GQx3gmNb5kYuABsIwsNVxzs6GylmnbGStxtaUSj
TTBLMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBYGA1UdEQQPMA2CC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYC
IQCMg8ZYOy6p3kV6c7kMqAG48Tt6ViIPV2398ctVbb98QwIhAL4M0hvlmIOiSbdN
rREkwnLwdAvkRLwj2mwJgFLw1uyc
-----END CERTIFICATE-----
""";
    internal const string rPlain = """
-----BEGIN CERTIFICATE-----
MIIBOzCB46ADAgECAgIAoTAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFTETMBEGA1UEAwwK
Um9vdCBQbGFpbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABH26KWmJrgrSLMHf
NLCAzDmGTjL+ACbCIB9XkeIH8M8YzMYTF7/c16dMUyUad8Ve5hWey5QJoZT47eQY
05oTZuWjIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoGCCqG
SM49BAMCA0cAMEQCICCZ5KKwGNn+ao9qQ+0HIfTHrkiwiZmb+7MbuAGpkGQ9AiBO
LMsndI0fomo58aKCCBJHBVFklK1xu2jPn9aJXEt6fA==
-----END CERTIFICATE-----
""";
    internal const string iP = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/aADAgECAgIAojAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEjEQMA4GA1UEAwwH
SW50ZXIgUDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABFn5V7asqbA+aepbikBk
CgBzECYMWrKterhuK2C8+pddcK0n9B/sHufy8ln56PD/7nuC5LtubYFpd/r1CWls
4AijQDA+MA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMBsGA1UdHgEB
/wQRMA+hDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDRwAwRAIgbfuyMxvls4Ji
vjishKD0SCDRU8rSQUf/p3OvLjyEFmkCIAYAHken/lNF6DQB51XEdJQaUsF9yuZS
rH/fK8JueTsP
-----END CERTIFICATE-----
""";
    internal const string lI3 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgICAKMwCgYIKoZIzj0EAwIwEjEQMA4GA1UEAwwHSW50ZXIg
UDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAR0ihNf1cDNv+KtBN8wD8CI8QGP
MhJKoWOYByag0dT19OS1j9fcM7W8S7PWlVUBemayT+MVveo5TvDFjhK30pywo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggthLm90aGVyLm9yZzAKBggqhkjOPQQDAgNIADBFAiEA
lQF5BIAoowrsQNdixOIehV2O7Z7VFiNc/06SIYWY5mICIDNho6M+uNEYFGRpgtcq
30inwEjlQM7boeo7GwzBtfzy
-----END CERTIFICATE-----
""";
    internal const string iName = """
-----BEGIN CERTIFICATE-----
MIIBPzCB5qADAgECAgIApDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD2lu
dGVyLm90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABJRW8RQWyxI5
Wdxmy6v6w2X4CmW7JrgWfxQNDqXOMmC6O6RM/wuqRj5xXnC8zbvc/0R2Wam/IzOP
OAdWXHDwYLajIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoG
CCqGSM49BAMCA0gAMEUCID6itfa4mJ6aoMOgRBALjfpSmW2zf+Gbcs2l9DewQvxU
AiEA1OuqYbjV63GIVyIvb9ORZGFda61bxZG2jydig0hgvDE=
-----END CERTIFICATE-----
""";
    internal const string lI4 = """
-----BEGIN CERTIFICATE-----
MIIBajCCARCgAwIBAgICAKUwCgYIKoZIzj0EAwIwGjEYMBYGA1UEAwwPaW50ZXIu
b3RoZXIub3JnMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsG
A1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABPCU4fj3PIXDPtF0
GONkwmwaSrZuORip/0yOJ79WBtFWCqNInpzEP2e2UefP8hH9N8ePK2EJUfc8sgI0
W5DWwbCjUTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQM
MAoGCCsGAQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjO
PQQDAgNIADBFAiAGUOC5EJo6zEpri41Sgd6wnXN+LUJq9PSjjqRWCNZ+lAIhAKX0
Up3YhQaW7B46aiHtfpp0zHw9Wv5GapFcER2ncefT
-----END CERTIFICATE-----
""";
    internal const string iDir = """
-----BEGIN CERTIFICATE-----
MIIBUzCB+aADAgECAgIApjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMC0xCzAJBgNVBAYTAlVT
MQ4wDAYDVQQKDAVPdGhlcjEOMAwGA1UEAwwFSW50ZXIwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAARoN1L8Gu/bCUwITBtIqm149H6JMwyvF8QZnZxKAXvTe0VJOXO/
1fo3U5/u1srYc6j/IYMiDyYeceqenHjTTW+9oyMwITAPBgNVHRMBAf8EBTADAQH/
MA4GA1UdDwEB/wQEAwIBBjAKBggqhkjOPQQDAgNJADBGAiEAy04zSpCousiug+DM
W7u8N5UeTLCf0ILe5rBxXE8O2jsCIQCepDUFmgPeexc4pRN3q+IX8AXaMKLlrcJY
hYDxD3o5zw==
-----END CERTIFICATE-----
""";
    internal const string lI5 = """
-----BEGIN CERTIFICATE-----
MIIBfjCCASOgAwIBAgICAKcwCgYIKoZIzj0EAwIwLTELMAkGA1UEBhMCVVMxDjAM
BgNVBAoMBU90aGVyMQ4wDAYDVQQDDAVJbnRlcjAeFw0yNjAxMDEwMDAwMDBaFw0z
NjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYD
VQQDDARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEt/cX9ucxThRgTM01
YCsKr/tlJ5LjoBI5zSPKp8FEVnMDp+o31RnzVJzAUH/3S/mCN8R8rFbca20z/Hgq
cUreX6M1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAww
CgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSQAwRgIhAM0roYgn6GHPdpkpjztWOxTe
pJOmgzINlriw9LVRCwpiAiEAtztXYlD97YpS5sUeTWJbe7kHSh3Ta+s8sALMzynl
K8w=
-----END CERTIFICATE-----
""";
    internal const string lDirSan1 = """
-----BEGIN CERTIFICATE-----
MIIBmzCCAUCgAwIBAgICAKgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABLFVic5ZgUFqDEf/Ny27WUyOAFtvKTkTrpnDZ+yMSUgcgKySIkTQ
p7jI1PSXrPDut504ZU1CpdtB44iEjsSABjajbDBqMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMDUGA1UdEQQuMCykKjAo
MQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgGA1UEAwwBeDAKBggqhkjO
PQQDAgNJADBGAiEAv8GeeGl68chFNS/uF8ko6KkTui+pBU01TviKWzePgacCIQDb
1wLsOxnwCgLrbayA9rN6hiGFpP1kfvpwT6dz7gqNbg==
-----END CERTIFICATE-----
""";
    internal const string lDirSan2 = """
-----BEGIN CERTIFICATE-----
MIIBkDCCATWgAwIBAgICAKkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABKd7kwcCll9Pkg6ca4V81vjzl7e1v3nZP9uKu+1Qpg53fI/zdzvK
1NpkTsBWunxzzxeHHa+GpAEw9G2eOt1ar2ijYTBfMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMCoGA1UdEQQjMCGkHzAd
MQswCQYDVQQGEwJVUzEOMAwGA1UECgwFT3RoZXIwCgYIKoZIzj0EAwIDSQAwRgIh
APJB+WJRMi0zzTzsdk/dtrcs0hGPQA/Y4LfwChev+7QSAiEAwDP9eLP19ITVVAAN
/7xTx/y7Cq7pAKWbxABcBqyJ1aw=
-----END CERTIFICATE-----
""";
    internal const string rDirEx = """
-----BEGIN CERTIFICATE-----
MIIBbjCCARWgAwIBAgICAKowCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgRGlyRXgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQxFf/ye3mVFbq3
44nUZXAd2Y46uiYxJ4NUJGEN1r7EzBQ8+TIvs+I5gJsTpRM3BLH1lsmROKObzREK
mskaIndNo1UwUzAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAwBgNV
HR4BAf8EJjAkoSIwIKQeMBwxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMAoG
CCqGSM49BAMCA0cAMEQCIHuT/wRg56+FPFG30310StE3Rvzae34LviTYOF6r38fw
AiB+Dpiv+HxdWdYgvDNTyu824nkduMqcEpq0EL4DxGUPpw==
-----END CERTIFICATE-----
""";
    internal const string lDirEx1 = """
-----BEGIN CERTIFICATE-----
MIIBfzCCASagAwIBAgICAKswCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQG5zqNgv55ejl0vCNw9iTT
JNnZiXooJio5mU/IRrcv+ZHR9je+3jzBbh7ah9dY8gHRehhUEZ8puOxWyI7Kglfo
o2wwajAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATA1BgNVHREELjAspCowKDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFj
bWUxCjAIBgNVBAMMAXgwCgYIKoZIzj0EAwIDRwAwRAIgZcd7yZ1ey1Qh2PIyisee
OKQoZLwsXy0Adbu6nRhk6L0CID1uH6BviX7yC2vf/gEGbC6zbxNitqab5IYy1eAR
thuT
-----END CERTIFICATE-----
""";
    internal const string lDirEx2 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQugAwIBAgICAKwwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYT
AlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYDVQQDDARsZWFmMFkwEwYHKoZIzj0CAQYI
KoZIzj0DAQcDQgAEPgmVcVh2ownvJcf24w0rSOvJAGy/s1+nLX0BYruSwGeGx2oZ
lJZjKXdHaO3TLjKvn7dAWKakR8C3OYjNduNlb6M1MDMwDAYDVR0TAQH/BAIwADAO
BgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwID
SAAwRQIhALtlA1I03GObJs06ZW+ks+Wfsrs36a5awQH4lz2pca+7AiBro6KBvP0Z
328Rk377eP0gE8Xyh/Fyawe7CmqNoZsayA==
-----END CERTIFICATE-----
""";
    internal const string lDirEx3 = """
-----BEGIN CERTIFICATE-----
MIIBkjCCATigAwIBAgICAK0wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCwxCzAJBgNVBAYT
AlVTMQ4wDAYDVQQKDAVPdGhlcjENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEG
CCqGSM49AwEHA0IABCZmJA5ikJbbioQ1+EMcFMBfzPlieoWryTZBFBZtmB0PnkmJ
yI9MTrvoojGEN1UHncIYgIouvhd21uQZUIaZWE2jYTBfMAwGA1UdEwEB/wQCMAAw
DgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMCoGA1UdEQQjMCGk
HzAdMQswCQYDVQQGEwJVUzEOMAwGA1UECgwFT3RoZXIwCgYIKoZIzj0EAwIDSAAw
RQIhAPl1kUnWGcKN11fgDYMplevaCbCsHO8K7VZmmaRropKkAiBUtt5Zmsk5JNyQ
SOQpuOhXAz76gJAytDUwo39JY+qfOQ==
-----END CERTIFICATE-----
""";
    internal const string rMulti = """
-----BEGIN CERTIFICATE-----
MIIBbDCCAROgAwIBAgICAK4wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgTXVsdGkwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARmIVXkR6aSSTU+
0DDVTJoFKVguyAFRWq0C8puhuHh+B1BWaIIPL76XKYW6ry6GgeII6NBIV8p1Viq1
pSISoHQZo1MwUTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAuBgNV
HR4BAf8EJDAioCAwHqQcMBoxGDALBgNVBAoMBEFjbWUwCQYDVQQGEwJVUzAKBggq
hkjOPQQDAgNHADBEAiBdsymw8KMjKWySRfTqKuykREdTSCE5R5ZXbiw9ZtP9nwIg
OICFkIz19OeAsB2dwT1R8+7WLod5zLTcORWUEYjTu/o=
-----END CERTIFICATE-----
""";
    internal const string lMulti1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgICAK8wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCkxGDAJBgNVBAYT
AlVTMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABASqJd5wdjtCrz2kbA7IKfnu/EGcDxMm8ugJcbubEtDyWiwYQmRv
IvJi8y5q5Ln17ra+cUE8lUwOfPKpmp/hDUujNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0gA
MEUCIFfpz5aKv+f6fSlxiEQVgGU1rb+LQGZdmrlaYWLkhO7eAiEAujFhSyG/BPsO
joEcCisbKarjzZ4QY+olmf8X/9mbn8w=
-----END CERTIFICATE-----
""";
    internal const string lMulti2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICALAwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCoxGTAJBgNVBAYT
AlVTMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAASeiEuhX4YaU8OcJX2/VCHtcqwSjIBnnH3RItbK2TO5QRsrF+RQ
uEOqTq8H3S16RLv9PBDGBNTbEUr147dIgWu8ozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiEA8PDyTDQ9wNd65H+sgTILlF8k6Fus5SBn+Zriv2QDsRACIGx+Uh4Ydw0Y
NDP81Rs0fBvjCky0yFziIBIOiPsUndRk
-----END CERTIFICATE-----
""";
    internal const string rExMail = """
-----BEGIN CERTIFICATE-----
MIIBcjCCARigAwIBAgICALEwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IEV4TWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABCY1GZ67WeAk
a+gHDP4Sy8FTaupKlRQKMM2rPtA6TC1RgPYfHE+xWWddryldd5tFDTBrK2NxQpBU
xZW33QvMo+6jVjBUMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDEG
A1UdHgEB/wQnMCWhIzAKgQguYmFkLm9yZzAJhgdiYWQub3JnMAqHCMCoAAD//wAA
MAoGCCqGSM49BAMCA0gAMEUCIDEcFoL6K+N7EbmBRdamnbYg4VpKe9km3NKCvUCU
GSj4AiEAiXzVONUVfKF9zgkJGjqluJzLY2fE9aodIKQdb1UsEvM=
-----END CERTIFICATE-----
""";
    internal const string lExM1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQigAwIBAgICALIwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAElXRKttSSKLsyRcMnihUj
7unxa6FuZL/cYhZ+f42dFZqy6ZAegS34fS2Z82ERP7QFVEAkYJM+6uLZoyO02f47
1KNNMEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwFgYDVR0RBA8wDYELYUB4LmJhZC5vcmcwCgYIKoZIzj0EAwIDSQAw
RgIhAPph9nwpCPv85uIYWj/ZDzM+ohXVd0vq5agB87naXj3+AiEArY4oBjdqAKlO
P9w2FKFM15/TdyT9PDs02CanBsjYK6M=
-----END CERTIFICATE-----
""";
    internal const string lExM2 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ6gAwIBAgICALMwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE7alPaPsSFEa2TsBzacDX
W5ZG6zAxshq4xmf0lm4cYl00T2qPGEE+bXzgaW4gcAG7DISZZPFRbX4ForjUb1uZ
TKNTMFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHAYDVR0RBBUwE4YRaHR0cHM6Ly9iYWQub3JnL3gwCgYIKoZIzj0E
AwIDSAAwRQIgCyUGry0KLmMS/5L/tFj10I79pUweHebif4e6sPGj+EgCIQDqCZjS
lJhjHKIY9u8PF2TPxcMZDApIxc/fNiyfjkK2zw==
-----END CERTIFICATE-----
""";
    internal const string lExM3 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICALQwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE1+Ce0oHEyS0HxwlNhfEW
eXA2NHOTAeQanzzqDsR/wqkOHaZ1E1H7YCfobcbpSLa/LbD9FBOUyf5Z4AHrTPg8
OKNGMEQwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwDwYDVR0RBAgwBocEwKgBATAKBggqhkjOPQQDAgNIADBFAiEAyJD/
scZ5ZYlUA/HeXMWmrfOrbNsfRZ6PSPSo/FRW9kACIEG88kbWLkQLV+lwkLfcR41w
Qu7JhLYakDtY+U4GRSXL
-----END CERTIFICATE-----
""";
    internal const string lExM4 = """
-----BEGIN CERTIFICATE-----
MIIBejCCASCgAwIBAgICALUwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEwB+qBZMgHcuP3+BkNE9W
N3XtloVsCKcCMiEFQUr8JVuIBBdDz/MWlnjfSUcKRGPVxYVQhqGDbqtTKPaH/n+j
A6NlMGMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwLgYDVR0RBCcwJYEKYUBnb29kLm9yZ4YRaHR0cHM6Ly9nb29kLm9y
Zy+HBAoAAAEwCgYIKoZIzj0EAwIDSAAwRQIhAJUwwQ9E9GlwaEotuLMS+EDVamY2
xnyl4rndXeIfFD3bAiBYmlhErB9NewQs0Pev4j8WRjjGpubX5JtrcJJQHXktGA==
-----END CERTIFICATE-----
""";
    internal const string rMin = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICALYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1pbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABDs0U3QAXS+4Cu25WmDi
7AVV0AKImERiv+4B3WKdfk5wHqbydIr8AnKPuaTir0XN4LQBIiftwV6VWNQjbsgi
/V+jRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYABATAKBggqhkjOPQQDAgNIADBFAiEAiIqn
fiPkAtCYFEyecWY93Vn8IoE+vJvkDAPtKt1PZDACIEBfRsh+uP6v5JncTRBzyPsO
66nEfUUp90D27OEOd2KJ
-----END CERTIFICATE-----
""";
    internal const string lM1 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQWgAwIBAgICALgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEgiWMBnlAvKT2ywsXq3GNc9am
GuemKXH/mjv5Jh+IYQXmAZ2wNRtHgjKzHv65B/S4IO+LFaog93LqTZ5KWh9uqqNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSQAwRgIh
AI75d99e/aIW64zjJQRv2LgC6T6YhgTgxtSXSbknxU40AiEAutBKvxHh0/4LwaG6
pk/Yt/g6JNFUhk1amORPPDM/koQ=
-----END CERTIFICATE-----
""";
    internal const string rMax = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICALcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1heDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABI4wxwOhyUtBseuCMXH3
7h7wosFhrosvMsyTfTRLmZkV34pZ6LLNVW60x2yZLN1s5bKXI745qy9FByJfh4wq
Qz+jRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYEBBTAKBggqhkjOPQQDAgNIADBFAiEApDlw
owmFE0BdDsGCpVP5KnfWJDPB/wXHYi9ayccVQbYCIE2iD7KCeUIA9CmBGWAvbSSp
gGucVw0wB3tdMrTw6hsQ
-----END CERTIFICATE-----
""";
    internal const string lM2 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQWgAwIBAgICALkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEeNUSLRnvvNl/4XpsaeL19d3M
6IkV8vRfxCDjvf0jvXMOJHxBxTKTF2rqU3E3L+/kmy/3fVnLT20jNQ7hPDTV7qNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAwRAIg
BtM1auLV5S+neSgdApMOz/NS4f3ndOgDdTKveu3g4nUCIB6xJ9q4hW0TIgdcUZSi
dlJIMsXLu9ua2Ei8oSHuV4CS
-----END CERTIFICATE-----
""";
    internal const string lM3 = """
-----BEGIN CERTIFICATE-----
MIIBVzCB/qADAgECAgIAujAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IE1p
bjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT59iCX/loYsXml9viRFYxGZCJ8
YiL/qlNA3jw8i7wX3h5Hp8t2LEq4INWIc2/6NbYHm8bODsa7PkXQrdkTPCqOo0Yw
RDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0gAMEUCICjOQjpS/Bxg
+Wnlrwo2WklazGhXfN7YnbgDoNy5FsdsAiEAwpbUkJP7jkAQk/+LgxErRX4/Ljhq
dA5t1FFUW0MwruM=
-----END CERTIFICATE-----
""";
    internal const string lMail5 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQGgAwIBAgICALswCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBN
YWlsMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABABlbps6Lqw7twVGtV/paXCI
EeBp9MM8SmQeSoi2sL4HDfeYd/k25mFIy/simS4CHbVWvdkUnbUDRWdlJ8gu94Kj
SDBGMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBEGA1UdEQQKMAiBBm5vYm9keTAKBggqhkjOPQQDAgNJADBGAiEAqiSL
sQRL+6MQwrubMqsi9r02AMf4BLmDUBRthdQR5fYCIQCJ89Q6UzYiIdtJrs5QeY79
Bd0/tqdoHU7epVHUsneDfA==
-----END CERTIFICATE-----
""";
    internal const string lMail6 = """
-----BEGIN CERTIFICATE-----
MIIBWTCCAQCgAwIBAgICALwwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEGcaf2ekqeHBUzBVYrDTikOSf
uMBT0cqXLt3tTCe4pz3onHLuhIgIKWqgoROgJgeH4weM10kz+5bonapKsj+lB6NI
MEYwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEQYDVR0RBAowCIEGbm9ib2R5MAoGCCqGSM49BAMCA0cAMEQCIEQRGqA1
Crncx5Yit3bKVRSodyqE/ZuALjzN/nBeGMT/AiA4JvYOCQgfPaHTbNqsG1tinuwI
nX90eW/gaAMxryP3CA==
-----END CERTIFICATE-----
""";
    internal const string rOther = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgICAL0wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgT3RoZXIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQSqXFQLoymyc+z
o6gOlhM5yJ6PqkGKpbv3S8uiOFXR0kWd1MAHXRmzHjVACjwpPboTca1xGmqd8i95
EcJCnJy7o0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNV
HR4BAf8EFDASoBAwDqAMBgMqAwSgBQwDZm9vMAoGCCqGSM49BAMCA0gAMEUCIC6t
j+PerxU1g0CRXd0eKQ0lTLmRhvlJM0iCS7y9i1yuAiEAxcjFS9DVQNN+cya2D3OI
X3VKr2QExq7ji/bzcqgvdA0=
-----END CERTIFICATE-----
""";
    internal const string lO1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICAL4wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASQ85QDJSlkyS+I8Qo7Niq1
QbyOFbP+hTNMGAdl4u3c9F2W7CtegPCWCKKX3w/yklq3kYlS5v1qtqvZIODdGeXA
o04wTDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAXBgNVHREEEDAOoAwGAyoDBKAFDANmb28wCgYIKoZIzj0EAwIDSAAw
RQIhAMLXcgCus7xRake+nDu5fj9eZBAjh1PQ0C85tHu0Pa2vAiAcjc5UCj9G/Vab
3bSYrkpuTxHk/YBDKnJFyhnEoyHdTA==
-----END CERTIFICATE-----
""";
    internal const string lO2 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAL8wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARTx8M907kr8luBtBOvLC/J
gmylx32YERCmoM3HN56KWpPjyeFAXfitdI27G7eM1ITB2mpXts22IAXldckHqPZ+
o0cwRTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAQBgNVHREECTAHggV4Lm9yZzAKBggqhkjOPQQDAgNHADBEAiBRQQfl
dIznFdtPci43fiM/y4d5BKwaBxod2wgnzRGp4AIgR3am88YRxA5OoHhnLSPE6qdv
m7oVj9COHoWyGA8lZuE=
-----END CERTIFICATE-----
""";
    internal const string rRid = """
-----BEGIN CERTIFICATE-----
MIIBTzCB9aADAgECAgIAwDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgUklEMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEzD8Me92PNNYusS3qyNqg
uYBiG6xAUQ27J+Ljzcr0j/JfAhJw5/A8CmeoZuQiB612uvE8sMwYrAvh1eoJRqNh
aaM5MDcwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwFAYDVR0eAQH/
BAowCKAGMASIAioDMAoGCCqGSM49BAMCA0kAMEYCIQD/nlfRsoE+a8q/HhtdC2RZ
so6AY7cYM3qKyp68Gh2R6gIhAPv6pW/XgxStayN853p9uv6wy2MVAGm59iSbpDda
RxvT
-----END CERTIFICATE-----
""";
    internal const string lO3 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/KADAgECAgIAwTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS2IwzfGzdxRdT1NW8LqpdT45P1
xd/Ir0pFp7zzkwmH1Tgbv80MDDhk20GsIyzG2pE7hWJtufGUntKUQXafBAujo0Qw
QjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATANBgNVHREEBjAEiAIqAzAKBggqhkjOPQQDAgNIADBFAiBrdnpThZ3iOf7k
XXSQhZo+ENBiLG8Gu+SiMkqlUYS3RQIhAJ7vu04tuaAknjkIs5AhuFPwUn9Tdh1y
7sL8PADvH2nA
-----END CERTIFICATE-----
""";
}
