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
        Case("cn-trailing-dot", C.rDns, C.lCn9,
            [F.NoError, F.NoError]);
        Case("cn-wildcard", C.rDns, C.lCn10,
            [F.NoError, F.NoError]);
        Case("dns-trailing-dot", C.rDns, C.lDnsDot,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("dns-wildcard", C.rDns, C.lDnsStar,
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
        Case("uri-query", C.rUri, C.lUri6,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("uri-fragment", C.rUri, C.lUri7,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("uri-userinfo", C.rUri, C.lUri8,
            [F.NoError, F.NoError]);
        Case("uri-query-in", C.rUri, C.lUri9,
            [F.NoError, F.NoError]);
        Case("uri-ipv6", C.rUri, C.lUri10,
            [F.HasNotPermittedNameConstraint, F.NoError]);
        Case("uri-port-path", C.rUri, C.lUri11,
            [F.NoError, F.NoError]);
        Case("excl-mail", C.rExMail, C.lExM1,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-uri", C.rExMail, C.lExM2,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-ip", C.rExMail, C.lExM3,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-uri-userinfo", C.rExMail, C.lExM5,
            [F.HasExcludedNameConstraint, F.NoError]);
        Case("excl-uri-query", C.rExMail, C.lExM6,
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

        // As on .NET, a common name stands for a host only as it is: no
        // wildcard and no final dot, names the constraints leave unchecked.
        X509Certificate2 dot = X509Certificate2.CreateFromPem(C.lCn9);
        X509Certificate2 star = X509Certificate2.CreateFromPem(C.lCn10);
        Check("common name with a final dot", !dot.MatchesHostname("www.other.org"));
        Check("common name with a wildcard", !star.MatchesHostname("www.other.org"));
        Check("common name as it is", X509Certificate2.CreateFromPem(C.lCn1).MatchesHostname("WWW.OTHER.ORG"));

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
MIIBVTCB/aADAgECAgFkMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBETlMwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARmt2rP0MN34tNweZce/fvp
4vp0dJwzn8s0eXTIj0bHEQIJnGXhfkalNo6ezkf55UNO7BqI2rDsuRy0nD00GAym
o0IwQDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAdBgNVHR4BAf8E
EzARoA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAwRAIfF0UCKj5omBdz
fmtXZEnJyRhL1M3emXXxuxtaCD2zVAIhANgoyito/xlghpmXVTrRNQB66hl3H8x0
3nNjbVmDeOGA
-----END CERTIFICATE-----
""";
    internal const string lDns1 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQigAwIBAgIBZTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQtknd86jVX9LoB0MlObZoBDiwW
tct2O9DtkbQ3SaApD4ZmPV0ePmdVYumTg4JFJ0nvgzTCaIh3W3BiTFrkgJjvo1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAw
RAIgIRcn0uViB9iYpEV4SmYnmXaqMn2bEr56QPR6Ut2PQqECIAyWquUtILqwl3gZ
Y9dXU37AaZL5nQLuywlMiJ1uHmIi
-----END CERTIFICATE-----
""";
    internal const string lDns2 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQSgAwIBAgIBZjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT/pDiVJlbyzpNDx3jmB4SZrCfG
3zyWMWPF3Ml9M/vNOo1XGPUUUk3lAT7ksyP9ntrJnhfHNAseq4vR7XKhl8obo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBGAiEA
xoJsVj48bNbPxTBm9hIQRYoRk1LRABPWJVRSZFK6esgCIQDrgJljNYaRpUecvAw3
nKK4DuhyggYeZzXljRytD30zgA==
-----END CERTIFICATE-----
""";
    internal const string lDns3 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBZzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATfeHvDbf7bfbVpkhltZWomvbqa
0UdIw9fBwVKOeY+rzRBcl2GnwLvdjJrYnrOxeeqjOzu26hY+yNfMkHQkhJCPo1Aw
TjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAZBgNVHREEEjAQgg5iYWRleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiAZtLRcPxgCVkddujZdm+3BWYZXbB+u2MbKOsOFTCJb2AIhAKmVkwCQdZohdtVd
A+gpiCY4ZEGeAUQ7g+qXHmFaqO6j
-----END CERTIFICATE-----
""";
    internal const string lDns4 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQKgAwIBAgIBaDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAR7FOBCrPu/Tz64+WL4ezhxSJOi
g3WiXcRr/fkpOawaouE3dMQUtFMzZS/jrNUQMCvw+cXozz0POA6zVo9y4ay+o0sw
STAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAUBgNVHREEDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDRwAwRAIgCWQX
cXRIwBF71E4dB7rlbTVMfBFthQiMUtpMpL/HPMECIHD+J1rRtlJDP8j8MCgOTBb1
IMLkbvstEbG7oVYT7qQS
-----END CERTIFICATE-----
""";
    internal const string lDns5 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgIBaTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATPdmwqQxJOrZELbjkfapLZs5wq
ZY183LLzEAQsi/QHGU/1BUKz3Hh6tm+V0esjZkId3YCDu2XcGTDd+73yZBd+o1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg9XV1cuRVhBTVBMRS5DT00wCgYIKoZIzj0EAwIDSAAw
RQIhAMg2BqameKg37tbH7dOg/oaCmFgc8EXurutBBUcabuBnAiBYv9bW1lM2wCvI
WhmmdyHSvxbBm1ucbMaKQSNn+jna9w==
-----END CERTIFICATE-----
""";
    internal const string lDnsTwo = """
-----BEGIN CERTIFICATE-----
MIIBbTCCAROgAwIBAgIBajAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQ31DDG7QNzz0EIlBEPh2gTjQxC
/Zo48Wq5+eX1ky1F04V7i0+C00JTmBry5C5seA0YliHkb5S//2BVjw44p6/2o1ww
WjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAlBgNVHREEHjAcgg93d3cuZXhhbXBsZS5jb22CCW90aGVyLm9yZzAKBggq
hkjOPQQDAgNIADBFAiEA7W9uyh7sg1aK/A+kFNfDOr2PJQrBab08/ShaHn3KhWwC
IFQ88XVdByRiIq1fEVO4uY17VxSHyxpSVwJMu4vAk1Gp
-----END CERTIFICATE-----
""";
    internal const string lDnsIp = """
-----BEGIN CERTIFICATE-----
MIIBVzCB/aADAgECAgFrMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABEKZEsRDil+95EWRP7yGVHawJqxn
XZjMfsYKmhqEgu6W1YyiVXn/3PByH8McN3TcUSmbQsFShwe99MIm552pDUmjRjBE
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMA8GA1UdEQQIMAaHBAoAAAEwCgYIKoZIzj0EAwIDSQAwRgIhAKHQ47QfTdS8
orUySWPAqtEJdhfke39WYt1ur3Yd04LfAiEAoqDrYmoISz0c6lh1N+XYAtTQVl6f
HU5vCQge2BFz4GA=
-----END CERTIFICATE-----
""";
    internal const string rDot = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/qADAgECAgFsMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRG90
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBEb3QwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATcvnV/qNRw0cyE7P9/IXsC
yiQFSQiPRdw+Ri3tfyZSSoZ00B0rzQCsXC7afNLVqCjMdSSLWK1opKskEPd58vyn
o0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNVHR4BAf8E
FDASoBAwDoIMLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQCIAoCGo3znb1o
rg06TP4dPfpoT994Lh3dQMer+o9LWx5JAiB/X/+EWrRFZYiVmI+SclsRQYLhwGQ2
gbmsoFNJyJCz+Q==
-----END CERTIFICATE-----
""";
    internal const string lDot1 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgIBbTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASyBnklN1xDyv3Y38Favnfo8wI8
JGxYpHpRX7pO38zAHrSG7b9hDSKBXORso9Azs9w3y+4N9N3VtPoIOizwGpOio00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiEA
kIAijRZ7SBMXmi0J1VAzP5GuPAJgfMQGdRIX+NVDF/oCIBcU9Uk+55O2gzlRqZ5P
IWRywjdLna4cj2DZLfoFmEkq
-----END CERTIFICATE-----
""";
    internal const string lDot2 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQagAwIBAgIBbjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASZv9XU6dYYMmuVWAwc3C6mjEAF
ECvxvhSo92vsdxFxQOx0OQuUV7Wm0LyQbp2A2S4v+CZzEzmq/b732UtYJx/xo08w
TTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAYBgNVHREEETAPgg1hLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYC
IQDXrI3zsTnwlqqB3BZGJy5mGE3UPRYMz4sMLsoPITWfoQIhAJJQEvlRZNZ5oOIr
CY6vw/vk4xLQzP0mOcpf8pXddnbw
-----END CERTIFICATE-----
""";
    internal const string rExcl = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQOgAwIBAgIBbzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEV4Y2wwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATJuET5nVbdjvpwQQXH
Z1rCVdmlUxkXjT7UjSQ+8clYDutZFInsjBs+nW8erMeHGnCSF6JL0NoLWMun6nwL
m7ico0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoRMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYCIQCO
mfTGZb4xWHXbR2oAIJ1rS7gYZ8N6M7l/a4QGNoI7nAIhAIcx5NLG7RdXvZxsmF4W
mZhWiSPnax8uXik28KMJJCXC
-----END CERTIFICATE-----
""";
    internal const string lExcl1 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQugAwIBAgIBcDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEJZsNHY0oNHr3JJfX2cMM/FzO
m1dCSawR08D6ato70r9g2oRuW5iwL3/IzpTmekFW2XxMR8HbsI0O3padWYaXEqNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4IReC5iYWQuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SQAwRgIhALk/q4TvaswSbs18BKXUTKdKRxMFfj0BKhH6aGByAkECAiEAklSFqBtv
LjTiLg+fR/azcxwlI5Odz1LEi8T22467U38=
-----END CERTIFICATE-----
""";
    internal const string lExcl2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgIBcTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEydMclBO+pv9xS77o2hGfLRFd
nxF6/0fpLXUAQNc8lZXIscKOAfjWsublEpxeb+WWk66h3iDP2dNj0EUtVd0BjKNS
MFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGwYDVR0RBBQwEoIQZ29vZC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNI
ADBFAiAV2tmytRRxQdWsVbR8KKH//l2d2R55Ru9GVY4yykw+tgIhAK4FFDCu4GlX
d/BW1ifYASfygSXaR2VpqsnjMc5+eh8X
-----END CERTIFICATE-----
""";
    internal const string lExcl3 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQmgAwIBAgIBcjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAERIIbt5F4k9nktRdrwUBGEUVS
srklHZkG5njDiRsDxEakrWI1LgV9ZySXe7JY2nQxlN6aySK9zVNZ/GJXFtt6L6NR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kA
MEYCIQCOzuCzSW8mUzWpjWSjws6L/2ejCgmPwZdmLYIWcdQSJwIhALxwpJUpDAcR
VyTTk37d5cZbrHlwF95nJVRb3jmnGGhG
-----END CERTIFICATE-----
""";
    internal const string rBoth = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARSgAwIBAgIBczAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEJvdGgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQI3/l8+CiC11/OnGmc
oDdJ86jHukEfk+cgt7xw51bRB9Fqfd/bEC6bnd3NqyA3PguPOF59KrbqHKrGTLqN
9/tKo1cwVTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAyBgNVHR4B
Af8EKDAmoA8wDYILZXhhbXBsZS5jb22hEzARgg9iYWQuZXhhbXBsZS5jb20wCgYI
KoZIzj0EAwIDSQAwRgIhAL5LtHxxWRngfJSgZu/Bk2C9OcMPxix4SrK2PI/v5YL9
AiEAgoY9vftqHsXiBPioriqkXbqII183uJXYjseiicWFD/Y=
-----END CERTIFICATE-----
""";
    internal const string lBoth1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgIBdDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAENXhiyBqClIshiNOnzbXBll3+
6gNBPuUjcLu27+6AZWTH8pqavj2VMmDQ12BUDoN/wN+WxS4snr5q4EuFolXwDaNR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIDl5klCBz0IpT96tLU3DMgtpVJoyCZi/2K3wLgdtX476AiEA+azctilqqXXB
A/BWgiRoTRuhO6LtMTI5zB0aJXpaYso=
-----END CERTIFICATE-----
""";
    internal const string lBoth2 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgIBdTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdf9haPLrqr6B1Wk6/nC9h0rf
qxJvpainmljO+NCViNSvHPd36ITX9o00CadysLb8Yi1Lgg1UvrUsl+n44zrxbqNL
MEkwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFAYDVR0RBA0wC4IJb3RoZXIub3JnMAoGCCqGSM49BAMCA0gAMEUCIQCb
nfYLOg0krydzEEfaVC1nWeQqUtMT4bTVl7V+HjgVxAIgPwFFDz4sAxmNqg5chBNI
pZMIRH8+Z4zmgRh0gVUBDbk=
-----END CERTIFICATE-----
""";
    internal const string rIp = """
-----BEGIN CERTIFICATE-----
MIIBUjCB+KADAgECAgF2MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjASMRAwDgYDVQQDDAdSb290
IElQMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMCtLr7bIBdrF67iYRG17M//4
rVtvF3D+bTe5Q1iwYGHAwqKBgXDq5+rt7MvSnlIKzAJvTvNiP9qRasAgVfHzM6M/
MD0wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwGgYDVR0eAQH/BBAw
DqAMMAqHCAoAAAD/AAAAMAoGCCqGSM49BAMCA0kAMEYCIQCmEZe90peOdpfYa2m4
13zTmQx1Juv44dfnyrgarWiW4AIhAMkplSTgtv3LKykXT4v4nCQLzTqD9L81sNr0
CxNBu82v
-----END CERTIFICATE-----
""";
    internal const string lIp1 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/KADAgECAgF3MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEE0OyyL3qf2X3Omx1rjCiwwRNTIg2
IGoKNkMzTz4uHcRNRFY90CwXzG7WAqKopqcz3mzl+L1yeZ5NAbiy3Qc06qNGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECgECAzAKBggqhkjOPQQDAgNIADBFAiBF3HSxx/w7dRjv
vrTXup7jUi3cQtEK9qBAEiJEi05qmgIhAMnQjnHVQiw+BomueLYneSLPQ5MMMh0J
3TEuyS249D+O
-----END CERTIFICATE-----
""";
    internal const string lIp2 = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/KADAgECAgF4MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAErXl+5a2zNUitpEh8NftEM/TI9A+c
ux7IEJOYzPhxQOHJzlNM8z17JMqI7IRlgH7mR4qeosJXsJJJgGcw1OJDoqNGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECwAAATAKBggqhkjOPQQDAgNJADBGAiEAxJkPsAnS5mkj
l/K7ObRkGxut3JLOlbdjt3qGiJFxwYUCIQDhCFxCOsSyJnXfdy/z/JgkrtCGqfae
jpHmDjshZ2Jg8A==
-----END CERTIFICATE-----
""";
    internal const string lIp3 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgIBeTAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABKut0v41i7L+Nm/BS+lMiJoTJNrF
lrPiz1xX2S4JcK5Pnv1C2ACMCv+qJ/0DgldPNeOFsQjZYcIcbeDUsC3u1J6jUjBQ
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBsGA1UdEQQUMBKHEAAAAAAAAAAAAAAAAAAAAAEwCgYIKoZIzj0EAwIDSAAw
RQIgeR/mT8gGGeAR3YOTCGTFFODEFg/lxkmNuZxGeqd8o08CIQCUjbUiAtxwmHkc
bOfjUjMA9ARiKLuzdCTBwq6xYvDdCA==
-----END CERTIFICATE-----
""";
    internal const string lIp4 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQSgAwIBAgIBejAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABN3gsidbSf1RtgiUHSvNZSm2XPtB
6y/TvHe3/E5PmmYFHX3rhLeLSA1szs4r7TS0WwcP/3En9yZUKh6oHp5T4rSjTjBM
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBcGA1UdEQQQMA6CDGFueXRoaW5nLm9yZzAKBggqhkjOPQQDAgNJADBGAiEA
4Qq9IEZ51c1RJ9kn+vkaGVCkI+gkIRVjt+C5dcexaNkCIQC622PlmYTgn113V8j5
dLtGRJIBHQmO3XLKppxiPF/Zhg==
-----END CERTIFICATE-----
""";
    internal const string rMail = """
-----BEGIN CERTIFICATE-----
MIIBWDCB/6ADAgECAgF7MAoGCCqGSM49BAMCMBQxEjAQBgNVBAMMCVJvb3QgTWFp
bDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVJv
b3QgTWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABC4G496nQzs2UTCqOEI8
L2BoLoi74ktQ2ET+KNBqRcjGeAzFIFB/AY2jY5ETVDtdchhFERSi1R9g9uxwj0VD
5o6jQjBAMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMB0GA1UdHgEB
/wQTMBGgDzANgQtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiAkXkIl2pav
9glJWi0nhIgje3jBBBSKoccWieiL5OXE2AIhALV1j5nQAymX5w/LHcSFA4jOQCkb
c/+QI6UkxHPgbxgJ
-----END CERTIFICATE-----
""";
    internal const string lMail1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQegAwIBAgIBfDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEeVefg5Kf+s6ri4vFUk5rDeF2
/NYhA2aZC++ep9khsH+9RLKrz81FOpOxBRBEJeHUEPXqeuQynrjNnX+wywSH46NP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENYUBleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBG
AiEAuM09xnXcvHnEoDfJD1h5Q+0iZomaVOb2BS2X2AbcA7YCIQC1Xu00v+M2MpPR
ThHG0WOF0l5dlo+IsKNmmabuv8q4+A==
-----END CERTIFICATE-----
""";
    internal const string lMail2 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQugAwIBAgIBfTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEo65RNnFZhE4Ius/Tm8yG/P5a
bn658Z1etMru4RYW4kg4ndTdPbwPjIaE4sSiHnhwk6VYwTmpzyoxwZu9SFC41aNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4ERYUBzdWIuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SAAwRQIgb43wEm3xM7eJ58/6JsVTQMhy3U66HogziTgTrqD6LTECIQDK774scoMU
xJU60X4oBkhFrjD6FvpsEM3l0AMXUgzb/Q==
-----END CERTIFICATE-----
""";
    internal const string lMail3 = """
-----BEGIN CERTIFICATE-----
MIIBdjCCARugAwIBAgIBfjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQ0wCwYDVQQDDARs
ZWFmMRowGAYJKoZIhvcNAQkBFgt4QG90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABHwXj8tmeT2fiU/FPNoZpXAQ0RPS1BUmRM3RMC3ii4xgirK1yI7b
pVMTqx4Q865DNWcMQnzaKJw5fCh0OdEdXQCjRzBFMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMBAGA1UdEQQJMAeCBXgu
b3JnMAoGCCqGSM49BAMCA0kAMEYCIQCfQPd4ximZtWhHl/uh2zvrjL31dwIUJ0Ki
RiBGHRWJHwIhAMZo9wcWU9if1E+DIajsWXlmkCeG1vcO0MbcwxHBOflo
-----END CERTIFICATE-----
""";
    internal const string lMail4 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBfzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEoqGjJRpVyr4Z5fVZYk5gTQn/
91dfuy018ZASYlZxRs+mWcUAeOw5UYtEr3HIbyygIGZqGhDOgaNPJlbr/hAKC6NP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENQUBFWEFNUExFLkNPTTAKBggqhkjOPQQDAgNIADBF
AiEAhJw98yLpBfzN/CcIEmcI+8Y9h73c+Ap6bFVokcHTAz4CIEQyX64VTBbiTHPB
GyeqWYhpcfV0M5Z3pbWMFOj5/sJT
-----END CERTIFICATE-----
""";
    internal const string rMailDot = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQegAwIBAgICAIAwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBNYWlsRG90MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEeprIoRjw
koQdf8lfQ14j13ZciZxMWxlFLpwNhlEiMsSo6U5MnzKXrFv9itpl3XrQJMFYqTiJ
+yq0pecSD49cDqNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HgYDVR0eAQH/BBQwEqAQMA6BDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNHADBE
AiBigLv4Qds/Mc/S4RMvjpyqhblrhw5RfpppiLRorq9XogIgep64H/pW01QWWeH3
dinry6gSIpdpNQC+f/Yj9+rIvbo=
-----END CERTIFICATE-----
""";
    internal const string lMailDot1 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ+gAwIBAgICAIEwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABE+T3oYUgfakHwPZwIHa
Z03qpggkazCQKms/1P+e/HHur0oVH8OV6IdRsxmzGQBR7QECG5Q66RH9zFsbgnix
LCyjUzBRMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBwGA1UdEQQVMBOBEWFAc3ViLmV4YW1wbGUuY29tMAoGCCqGSM49
BAMCA0cAMEQCIGXc9h29UIkCZ/zYniV/JmWBMNQEDG3uDeYkIJb9L7XDAiA/p5Bv
bHQwjRFryyez7DPb6/qvhbeXgP61JncjFsuFxQ==
-----END CERTIFICATE-----
""";
    internal const string lMailDot2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQugAwIBAgICAIIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABDauUx65rr7ykdy8Zb9a
sbA5Hk2oXtwfgkAqQqWpokZNlgiJiKK7vtkeKDz9Dy1Lpc3uOGA3InASA+PlIZS7
j4yjTzBNMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBgGA1UdEQQRMA+BDWFAZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
RwAwRAIgBrt9huF+3a6Ogj2eMK1vwvrOvzRO1Wfk5G6DIPmMNQMCIFDLXxer8PK9
EKUtdFpWz3hNisgug8oKkY3Ocx+Zpc4c
-----END CERTIFICATE-----
""";
    internal const string rMailAt = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgICAIMwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IE1haWxBdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABH4B7zP2yolZ
Ku8lkJ+isqcKoa0EWKBkpoi73yVYnTr/c14GmvnhlSmpcQCxV/fxOyxurlBaAq0o
R1Vy8p2S676jRzBFMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCIG
A1UdHgEB/wQYMBagFDASgRBib3NzQGV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIQCMxJPtGnZ3j0eGvjtofvMXAa/7VGouI4DU0hmSP2tOrAIgdr6PZj4mXR9J
DzP0CqcpNwF3jZ1sxIIY2mFIC6F8OgM=
-----END CERTIFICATE-----
""";
    internal const string lMailAt1 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIQwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE8YO9o39J9dj6EgaleOuE
Dg3HWupDlfe9ywndGNg7JvA+y78skCyBIxQchFhzIQo0WL0eMfzg5G2xhJbFGRl3
oKNSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQYm9zc0BFWEFNUExFLmNvbTAKBggqhkjOPQQD
AgNIADBFAiBSZtYYOgpHPvlfp/kT/JAnJEGAZiW0of0m1YkgYq9hygIhAITRZeXi
5uXwETxpJXpE0ThCREauEnuBRMjHTn3BQMCi
-----END CERTIFICATE-----
""";
    internal const string lMailAt2 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQ2gAwIBAgICAIUwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEC3ctJnj3aR6tz51gUJJI
UIrD1uewfa2TrluYmGJtfdAg1SwSRnC9IqSPl/QWNgukGXYP63rpNqqStqAnjw1z
x6NSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQQm9zc0BleGFtcGxlLmNvbTAKBggqhkjOPQQD
AgNHADBEAiBDX+1S+iVIo01Zfm5AkJKW9vVTlT/g4JKSEP+j4dGWHQIgK/RCq+OR
FQTYL8te6Y49kozGV8C58Vd1dQ1Mz97bkdw=
-----END CERTIFICATE-----
""";
    internal const string rDir = """
-----BEGIN CERTIFICATE-----
MIIBazCCARGgAwIBAgICAIYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IERpcjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABI8wDTr4+f9j6UJrqMn1
urzJHbWE7H8lFznczeKyFw8SSggoQfD/W6a0LVUVpwhKbe2jT7CIyamKdLpkQTjx
Q9ejVTBTMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDAGA1UdHgEB
/wQmMCSgIjAgpB4wHDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFjbWUwCgYIKoZI
zj0EAwIDSAAwRQIgSZ+SFcheeyh3a4/xouZBKILIOnetJYIUsmtO8xAG6RMCIQDJ
+09P3FKOr4JCnZ3kn8wwVFyFP9AdRcM83JJDBnaVkQ==
-----END CERTIFICATE-----
""";
    internal const string lDir1 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQmgAwIBAgICAIcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABE2m6jOGidS9nL3nlIyJR06/9ElrFd6/fjXvWYgAFyoY+PqVVlWc
n+9nbLQ4PojQ5Rt70LARY1uADWA4rEb085ijNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0kA
MEYCIQDYMupAzzCB9v0atzFhG4qxRRB6aEwwCoV3NzLjqaXrvwIhAKWeWQAbT9jx
2KeOplWySTHQWN1rn/nQjdXmDUxj8Q7U
-----END CERTIFICATE-----
""";
    internal const string lDir2 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAvMQswCQYDVQQGEwJV
UzERMA8GA1UECgwIICBBQ01FICAxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAASaTjBJMBc/ZlDr5PwpxNM4t6FFpKJ5/JMn00WMX7q8zQhC
1FUh1udHm7iC5OlsCpkWsOi9AnHkS1mRIjQj0E8lozUwMzAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQD
AgNIADBFAiAzIfzAoZAesLuurqvKxN7dOsLqN0c+2AZZ8xLMPSerrgIhANlEfMne
tWPhqn64OTD2NWr0T5rH8cq5/cYjNFaqgoaj
-----END CERTIFICATE-----
""";
    internal const string lDir3 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICAIkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAsMQswCQYDVQQGEwJV
UzEOMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAATFAyO/38N9/hdkKXWYygGFm4D87sg4lPu7R9QjCn9eUrxcRJvs
zfsZ2lUhIsy1OFZAH+Fm4gXUILVFr0xB0dSrozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiEA1e5aECmy3PGL6dohiQx7SUgaBN9kUzR2y0op2QJo5e8CIANAv217KzIv
Nfc171QO0fVK9yfTedet2T2W7a9j+AOK
-----END CERTIFICATE-----
""";
    internal const string lDir4 = """
-----BEGIN CERTIFICATE-----
MIIBSTCB8KADAgECAgIAijAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMAAwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAASeU+NPswxf/CbM9N9uQoy/74VwXQTJTIbLu3FTzpfQJuos
jZVJifrUPQwOFLmFEjzyp72CCLVyIiDMDe56UEmJo0cwRTAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAQBgNVHREECTAH
ggV4Lm9yZzAKBggqhkjOPQQDAgNIADBFAiEA/+X22geG1CdQ2WNv3Y/vnjIE8UFl
jAcU3nKYvebiDa4CIGrokOR9OxoMt9FA1/5BnSPyY1LGoE0sgeICMDS6s9RN
-----END CERTIFICATE-----
""";
    internal const string lDir5 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB+qADAgECAgIAizAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBwxCzAJBgNVBAYTAlVT
MQ0wCwYDVQQKDARBY21lMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE6G2lvjKE
yr0NA27qnEqXMvrOmuxXqS8UcmVqaMxwalxRlvfCrS/47FTq3Dhc0Q6eIa1jdXcG
Na+FUNDbJWRE3KM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYD
VR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSQAwRgIhAL54PxWe+FkWKgyd
CFv5vSr7FxWuDcBD3z17A0N3rKoAAiEAgX1cY0THiDAW5wccWlbjBWBUOAgLOIS2
iTDv7hG1G2k=
-----END CERTIFICATE-----
""";
    internal const string rDir2 = """
-----BEGIN CERTIFICATE-----
MIIBejCCAR+gAwIBAgICAIwwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBE
aXIyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFDESMBAGA1UEAwwJ
Um9vdCBEaXIyMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEh6DrEknKPi121Iuk
MXtClN7JQiW15cvzH0NFA72VecSwsSvat8kIvSpyDHHvnl+d0oW4gObqtr98/Axx
Hn01NKNhMF8wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwPAYDVR0e
AQH/BDIwMKAuMCykKjAoMQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgG
A1UEAwwBeDAKBggqhkjOPQQDAgNJADBGAiEAtYVCrBJW0DxGGmFWkum8UgKvjtdg
LqLFYDJdJE5VZZ0CIQDEUDETUNnT4uRWgU/d47U7AtRGlhM/IFAwumlmPndlRA==
-----END CERTIFICATE-----
""";
    internal const string lDir6 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB+6ADAgECAgIAjTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IERp
cjIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAcMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABHNAI+2w
4027dUWLrYr+X/kNf7WXgjNvaRKNReVD/xmIfl378SUuTaq5i51r6hdxomaoCZpz
UUUlHdRG6g6XdCajNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMG
A1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0gAMEUCIHlcfhnqJKjMdN3Z
eLD0YV/kXyokcXvJYiHM7T8uGDlDAiEA9xI0kxqr+SuAJNXQlX02cnBGqJ3qErhF
Wc/XdylfItQ=
-----END CERTIFICATE-----
""";
    internal const string rUri = """
-----BEGIN CERTIFICATE-----
MIIBWTCB/6ADAgECAgIAjjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFVS
STAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgVVJJMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEE2m3DkAp7+jhkkIVvVtZ
W8w+Ig8aImUkWWTWD1Up990CxNAVCqMNDKR2WDOBPJZ+i/JisMN6vKHUwteRF8Mx
5KNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwHgYDVR0eAQH/
BBQwEqAQMA6GDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBGAiEAu98nJekc
nGl7giygGUrW7UHU+ZJmWS9zXJZ8cciRz1wCIQCv+Xbqv2EEfJDWZ76oxaO0mjqJ
cmQliUNEsri8wpghAw==
-----END CERTIFICATE-----
""";
    internal const string lUri1 = """
-----BEGIN CERTIFICATE-----
MIIBajCCARGgAwIBAgICAI8wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEej20y0j/2NM7befWiGfZiTth
+YcB13GiwLWg82BsDCNOuomcFtR5tAgW3PxdLWYz9ILfAYtzmE5tW2jaAupRd6NZ
MFcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIgYDVR0RBBswGYYXaHR0cHM6Ly9hLmV4YW1wbGUuY29tL3gwCgYIKoZI
zj0EAwIDRwAwRAIgWbGFNE03EWn/YM/bDKOUFyTMSbyn+lzVsBije7btnAACIClU
Wfb/tArM9pqZrAROSP1FZ+2wWNzdVjEp1n8jWO/A
-----END CERTIFICATE-----
""";
    internal const string lUri2 = """
-----BEGIN CERTIFICATE-----
MIIBazCCARKgAwIBAgICAJAwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEeSJv/ySD5fPE6bxgOKk5LLZA
hxvFgjWTLU5129sB/rzf4DB5lx8Wypila1opX4RoybEdKGijDTwCgEv73ywu2aNa
MFgwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIwYDVR0RBBwwGoYYaHR0cHM6Ly9leGFtcGxlLmNvbTo0NDMvMAoGCCqG
SM49BAMCA0cAMEQCIEGx4EsKtOOYeYzTYVYDoi4jDr+K22bG0GKH95wiyXePAiA3
YQkVdES3e5hZXElFsdGIPCPDfHAQRh6bvAOLcPNrmg==
-----END CERTIFICATE-----
""";
    internal const string lUri3 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAJEwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEq77ZW91UJqw9FyNGxj2qccM+
kdS2h6R2yU3vSyweI0nISaNR26lf3dtOCizbA9T3lHNaa99bqd+bKqS+zymsY6NJ
MEcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEgYDVR0RBAswCYYHdXJuOmZvbzAKBggqhkjOPQQDAgNHADBEAiBDk7s+
P7dPPsZ2pmB7RnI9Ofe2EGtGIo11xT8PjBsXIQIgUB16xg3POxOezQsabKDAfREF
BqWvx2bKet1Co02DV+4=
-----END CERTIFICATE-----
""";
    internal const string rUriHost = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQagAwIBAgICAJIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBVUklIb3N0MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEmL3FTOg6
JiXnfsaICtzcXtRVJdt+20lQT6KDi6i3lKgfoU1sWWHUo/Zv6hOZgkx1dUDeG3l3
PfprV+lDOmlLoqNCMEAwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HQYDVR0eAQH/BBMwEaAPMA2GC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQC
IDYhXngbacmI6sebv5g8oI85tjKy33i3idDQ6ZKoDjf1AiAualoM6lc/bg9ubu3i
oSIR0tOplWs89KNUnX2eQooerA==
-----END CERTIFICATE-----
""";
    internal const string lUri4 = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARWgAwIBAgICAJMwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABHdqjUh22lVtIkhY0B7X
+ro6Jcg++uUo7coTXxQGmia+2kFV6WcQmJMFhuuk1w4Cl+/v1n6EvZQs71i4eZPj
sLejWTBXMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCIGA1UdEQQbMBmGF2h0dHA6Ly9FWEFNUExFLmNvbTo4MC9hMAoG
CCqGSM49BAMCA0gAMEUCIBTIRyTBXomD8+8uLofAXZUnfTCqNl/gaXuUH97toUax
AiEAxXUxWOWGywcpW2laQ0UMkAl/6suNTzPJW55tWvXtZrQ=
-----END CERTIFICATE-----
""";
    internal const string lUri5 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCAROgAwIBAgICAJQwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABJocLyGlGesIu5EdGJTi
GvIrY8qa31zAEB5x7DmagLOCLHjSLb0GXTzAjHCHZ65nqLAlHyc3q+/VybkMI619
yK2jVzBVMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCAGA1UdEQQZMBeGFWh0dHA6Ly9hLmV4YW1wbGUuY29tLzAKBggq
hkjOPQQDAgNHADBEAiBp94DBEFS1rvcJN7UIql9cVSb3HiBKuBQuyVw5CXiSJAIg
B8XlExRYhW60M55fGVSYP0++DT+W/uzawYn7MBTkULk=
-----END CERTIFICATE-----
""";
    internal const string lCn1 = """
-----BEGIN CERTIFICATE-----
MIIBTzCB9qADAgECAgIAlTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXd3
dy5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARW2ECL7wRsjnQJ
gIB589GTF5FNmhxOsf+y3EzdRC8cfAw2I4115ta/aw+ijnS6x5ynqvkK0G0fegJA
Nqz7B9s3ozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNIADBFAiAvrEiFKBFeSyLmz4UQwMno
FqIZaFuN6CdRE1n8l3aaGAIhAKmEwDbYqGgl7+DSN7lsyD05g1un5qZ//Kp6TbCH
X3LJ
-----END CERTIFICATE-----
""";
    internal const string lCn2 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8qADAgECAgIAljAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVNv
bWUgTmFtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABPd23DTR9LOoZPqI3Keb
sVKUqtz6NCUB6rmqaUazBAwtFybLm4MgESHO6aDuxdAOAOKkW4LoPR6f8QY6fKRD
lAWjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0cAMEQCIHexhmHIOYwG2u99dNuMfh1GJNnW
G+RZ72bdslU9gUb5AiBt80XpYS+UlTAhqU/g8ZlIOCqBYhiOqm/XNq4KE0INqA==
-----END CERTIFICATE-----
""";
    internal const string lCn3 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCAQ6gAwIBAgICAJcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARtodI4IXNJ2wC2CNSt
C4qLiFzLYKc0HJpd9wjOahchsd++x6MCZriL7ZS4rN8IWh1TgcDGXHAoI91M34yb
xlkto1EwTzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0E
AwIDSQAwRgIhAM6jKsUq732407jlyLGd9gZaT/MzeHleVZv8sHkLcOOYAiEAzViX
t+EecOOIxSV5xx0SPOHO7DcQcTKxpJoRNIMrRDE=
-----END CERTIFICATE-----
""";
    internal const string lCn4 = """
-----BEGIN CERTIFICATE-----
MIIBUTCB+KADAgECAgIAmDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD3d3
dy5leGFtcGxlLmNvbTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIaoW850UsUX
QJ5MP1g/e+1aqKe2knKg8T1LqX2IQCV/B/Wk4on5bNa5XsertS4f0jVwyqCVfwEa
idi/DnYzXGajNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1Ud
JQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0gAMEUCIQDvkZ+A9klHDwwXOafv
+T6B5AU+8wkVeOQnY9mBpKlxaQIgRoInTWxEqeFezlaNPAa63v7kVZZan2bMDaBm
NQG2ivo=
-----END CERTIFICATE-----
""";
    internal const string lCn5 = """
-----BEGIN CERTIFICATE-----
MIIBSzCB8qADAgECAgIAmTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCWxv
Y2FsaG9zdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABKEDotHIJjHs73AuCgVo
EFXcJtNa7WCCPhrZhOgMgnm8hRFH1pigKgtWfyButgZmceoLru6y45nBMnlC/DX9
Z0OjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0gAMEUCIQC5k1hmMb3lzNcIhrVR1IwD8K0Z
pgVELUrW9mIDDoUenwIgSe5i9sGHTU37vq6en4gmlv9gwf/8JUilpjCaqfgxFqg=
-----END CERTIFICATE-----
""";
    internal const string lCn6 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8aADAgECAgIAmjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCGEt
LmIub3JnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEKBN7Yv/UDLvN/0B/XC4G
qbZGk2R5iPNCguvpIYpBMe6vF542WUQ59zyaWeDwweaFCVQ2fx+BfuYsEXnDZOHx
vaM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIgeyqzoWmqBob4qaWW9Zr/sjjMOEU6
eJCIc+iL6Qgjy04CIQCoCAvjRhbV23LF365FYGDk1TLdNnT/SWT6+YiGZeROSA==
-----END CERTIFICATE-----
""";
    internal const string lCn7 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgICAJswCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS5O75Xi4M+/B1Z+RrC
CWFGw/MNO95qirWivGbvAUtohKq1yNfOEoYeCHpUgP9KugDfOsSHsKAL6KMKOkxj
XmORo0YwRDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0gAMEUCIQCL
DQqo/gTEG90UTQTK3rOqYttVYakXx71gnPle2Xk4zQIgPfJwuqByiASNp3Px2+9j
5881x/PfG7VE/V28ars5fok=
-----END CERTIFICATE-----
""";
    internal const string lCn8 = """
-----BEGIN CERTIFICATE-----
MIIBTjCB9qADAgECAgIAnDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXhf
eS5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQah+NHo8v9/v/H
smyJFfKBzmWeA/wEHmM2i/uReL2PhYA6HA4oZcEqcCOo7Y7j2tp/K2hvxiyvW0ez
ADVPD5G4ozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNHADBEAiA0n1M2r+h7V3vlrkw2+p4k
pHJOUzMamZZkp6VDXCOdegIgIbvNMtH10DRJUnNk7o9Xes3spvHN9GpjP6+flKpf
YiM=
-----END CERTIFICATE-----
""";
    internal const string lCn9 = """
-----BEGIN CERTIFICATE-----
MIIBTzCB96ADAgECAgIAnTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBkxFzAVBgNVBAMMDnd3
dy5vdGhlci5vcmcuMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEZyhAIA+ULfn5
wn2tpneew5zTr6eNEkFPFQSr6R/gLPTdT+2HHkSDl2a7cmgW3W3DQBswMrFF1VQP
fyaLsQlKjaM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0l
BAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDRwAwRAIgT/EhC6jbn/RSvumuH813
WQupGJ/uzIFmWiD2aQMBZTsCIEIsgJ4Cnjr8EtWrkLWS4LqXuDAnJgZ5jeWEab0C
uMgC
-----END CERTIFICATE-----
""";
    internal const string lCn10 = """
-----BEGIN CERTIFICATE-----
MIIBTDCB9KADAgECAgIAnjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBYxFDASBgNVBAMMCyou
b3RoZXIub3JnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE/1pWl+BiUDb1qmPV
ajgZFZC1sgfno57v9sYqnK3E9CoCK9KjbJIPaoVhBezG4GZr8xr6HEGMHECG4gpn
iq66maM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAww
CgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDRwAwRAIgRdonIvc/ZfhNGcW0ew4v/g2Y
B/mUwC26QyHTfKH7M74CICoCEZOTSy9esrVadu1ElPQ0wJBlO6Z/8QHEg/0WPMLN
-----END CERTIFICATE-----
""";
    internal const string lDnsDot = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICAJ8wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMl1nmP6HsaqQOZO/crsaufJF
5LOLiHj6lnaHwTjZtr5tyFBQNix0hQQ5WZpEYOu8EVOqppXtANjJT4fOgGrmQqNQ
ME4wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGQYDVR0RBBIwEIIOd3d3Lm90aGVyLm9yZy4wCgYIKoZIzj0EAwIDSAAw
RQIgHvzjNvABx5Vee/5p68orgcblIJZCHjfbMp7mqxietMECIQCDzvakA4GPAlgJ
InaG1KkWRM4pRYOjMOFNADcbudmGsg==
-----END CERTIFICATE-----
""";
    internal const string lDnsStar = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQWgAwIBAgICAKAwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAExK8WDhuxeD7/jCrVZ+hP87tZ
Wzf90GiSlkatOWDtdxUwnj6CpPFjGQbrROND77nk4rQgWlL9lpPCSqWYFzYp8qNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILKi5vdGhlci5vcmcwCgYIKoZIzj0EAwIDRwAwRAIg
ZCwQa8XvvpRL0Zco1wwDEQbWJ2yQborUWQ1sLSAiuLACIC1wy5dXzpRIWa3ydaQj
JHIUIlrI7VbAmc92J7JQzaBF
-----END CERTIFICATE-----
""";
    internal const string iNc2 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgICAKIwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlJ
bnRlciBOQzIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQMJ93FqHH1ao80DQgT
CKUnAidOCmuxNc3h9k6KrS/BN4oOf270yrlizvVm1WRAdGJPbqpJbmon4GTFbHmf
jhAao0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoBMwEYIPd3d3LmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUCIQDH
cwQNseR+d+6Mf6ueO1RBMYjqr6NFy3zn3St/Bi2YNQIgMAWfIkjxdvBpKqsa9bm9
iiXvuCz4zM2utyAjF4BDYNw=
-----END CERTIFICATE-----
""";
    internal const string lI1 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQqgAwIBAgICAKMwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABBgoBlkcfOYPDDEeEmQFKKX2
V6IgWc3LbJ3lXuNkNg3l10S1jjcRinRQVHWAuNjfRes1Un98snKKSke+KToaymGj
UTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJ
ADBGAiEAqgnxQlivBOiZImBgRn//nKgteHo53z3Sn3IJqOrDWyMCIQDftqf4gAH/
k3IvZZcqHs4RSVIR3xu1fAfHUiRgtVAB7g==
-----END CERTIFICATE-----
""";
    internal const string lI2 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQagAwIBAgICAKQwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABHJH5FGqQE7HaneDhAWhyZR5
VljQ7LtR0jVhX/CDP57Dv2TWstbsKOz8NuyynmY1KenoaEjNL/5WdKihMwRdCVWj
TTBLMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBYGA1UdEQQPMA2CC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYC
IQCavlEm9YjasMsdvD/5SXQRwx1FceCeFksmXQ7wEukY8AIhAMBQwB6vuk8dffT3
IiOJVa8ai5aQIWKURGwLQLUIE26V
-----END CERTIFICATE-----
""";
    internal const string rPlain = """
-----BEGIN CERTIFICATE-----
MIIBOzCB46ADAgECAgIApTAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFTETMBEGA1UEAwwK
Um9vdCBQbGFpbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABCKsJSlwxWvqQLeO
Ar+m7Hpu3kc6hro/R3/QgijPOBXZEtd/cMc5dnE2PHrKkpmmN3TiY9Kj27tI9ez9
DVKvlvqjIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoGCCqG
SM49BAMCA0cAMEQCIAUK6UoeMdu7+mpxLTLdmVEkQJ0bPM1eXuOSIb/mYFxZAiA6
WY78RF9N9ZIJ+EUs54lAwkwyWAqabMjJOhgvM7hjIA==
-----END CERTIFICATE-----
""";
    internal const string iP = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/aADAgECAgIApjAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEjEQMA4GA1UEAwwH
SW50ZXIgUDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABPqO2D9d/eSWM/a2w17L
boU10xyERfguOVigu+so3dUlMd4wt2h+w42ogpMAh4gsAOtrpKhs9L5JN8AQf1ox
wZqjQDA+MA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMBsGA1UdHgEB
/wQRMA+hDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDSAAwRQIhAJQtsiQgseHg
Rawdk/QA6hx3lrBziGGPgwCN6iaV32khAiB42Rq43Jo1izvvMhBt0Da3EBNi4rzU
XkEt66BTHvAGMQ==
-----END CERTIFICATE-----
""";
    internal const string lI3 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgICAKcwCgYIKoZIzj0EAwIwEjEQMA4GA1UEAwwHSW50ZXIg
UDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASFRIIWjq5mjYfhYMIAHUgBW/AS
jbnCxZh/mHGo8gGjZMzakIFjP0NNk/COvvlthr8y6tdFavQILOI7HvoLqO9Vo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggthLm90aGVyLm9yZzAKBggqhkjOPQQDAgNIADBFAiAR
gn9tYykDzSkqwWxZYw6FtXcvtIvUDh/zfrL6IxoCogIhAO/8J19IGntfBw70ohSk
W1+/3pLRVn8uA/W/6WQja2AE
-----END CERTIFICATE-----
""";
    internal const string iName = """
-----BEGIN CERTIFICATE-----
MIIBPzCB5qADAgECAgIAqDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD2lu
dGVyLm90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABOQwrG5e+TRW
79F/XfVKNUsN6bWmzxYAn2+Ibg5hHc5iadqZvSkOeKMOrgahXom1gI52bGhrtzr/
DkdIIVgrtXyjIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoG
CCqGSM49BAMCA0gAMEUCIQD5nszXLWNBi8aoiH5uddNk41xE/umoFQh+vjWqb8I3
DwIgJMUrGuFnC0EXVSqx7QMG4fuT/qtqd3yEgiBxP9eKIKM=
-----END CERTIFICATE-----
""";
    internal const string lI4 = """
-----BEGIN CERTIFICATE-----
MIIBajCCARCgAwIBAgICAKkwCgYIKoZIzj0EAwIwGjEYMBYGA1UEAwwPaW50ZXIu
b3RoZXIub3JnMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsG
A1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABHXOIpDKrY0d3ni5
x67q80zRemoD4N/mgXl65LIED1AZZyIsHNVbpOIDT5khIVF1jUEJEIojhLs2LMtN
Thy3s0ujUTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQM
MAoGCCsGAQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjO
PQQDAgNIADBFAiEAhFWHbQhCy53W+opJVNCO8vCkIcI6Sh90a9t6bvXGlsMCIEya
OocwQn7hdvBBJ+Rc8EoA9yV32pPGVxKHyNZaRTrQ
-----END CERTIFICATE-----
""";
    internal const string iDir = """
-----BEGIN CERTIFICATE-----
MIIBUTCB+aADAgECAgIAqjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMC0xCzAJBgNVBAYTAlVT
MQ4wDAYDVQQKDAVPdGhlcjEOMAwGA1UEAwwFSW50ZXIwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAATWLRraXIUH7R8MbX/8Kv6LDXWZa3iIcjE8UodynvgXmelKoe2V
orcGxokzUog7dA1VtLd+QtUxpVNCVmJeZlrMoyMwITAPBgNVHRMBAf8EBTADAQH/
MA4GA1UdDwEB/wQEAwIBBjAKBggqhkjOPQQDAgNHADBEAiAJ0H2TN1BN0pAon6Kl
stq0AQYpQmdL9KaMHFiaWfmpbwIgBzoJaYJKGWO2zngUP0sNQhYH18LTc/2UJGjG
CdMQ+7s=
-----END CERTIFICATE-----
""";
    internal const string lI5 = """
-----BEGIN CERTIFICATE-----
MIIBfDCCASOgAwIBAgICAKswCgYIKoZIzj0EAwIwLTELMAkGA1UEBhMCVVMxDjAM
BgNVBAoMBU90aGVyMQ4wDAYDVQQDDAVJbnRlcjAeFw0yNjAxMDEwMDAwMDBaFw0z
NjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYD
VQQDDARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEtYYddDfk8TDLE1qU
9lGAizU0SqBCnPnuEHbohpuBp3aUkM01LJaxIu3yLw2bKDzZridKbLB6wNr1uOuB
+zqnH6M1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAww
CgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDRwAwRAIgSaetprdiJ+pH9UebmcMo4dnA
wZc3byDPZhC7xrT6J00CIHAQkfX6MykM1cG2BbAr4qifIAo/daH7X74C9e7jlXkZ
-----END CERTIFICATE-----
""";
    internal const string lDirSan1 = """
-----BEGIN CERTIFICATE-----
MIIBmTCCAUCgAwIBAgICAKwwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABEFGMx3dYQJN0qIfL0Me1GpYnqHzNCNNVYS7AQ7JnpbDaaG2DT4F
mWSN2RdKNbbpb9v+OpRTtKBnG+HL5N6/6jCjbDBqMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMDUGA1UdEQQuMCykKjAo
MQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgGA1UEAwwBeDAKBggqhkjO
PQQDAgNHADBEAiBsSCXayCSbyHsM77TjxLz43GQXSzAyp19PZoLfnPzQ1QIgTMYP
mK3KzkFC548Ggjexdig004idyQnHZrnChtDEA3o=
-----END CERTIFICATE-----
""";
    internal const string lDirSan2 = """
-----BEGIN CERTIFICATE-----
MIIBjjCCATWgAwIBAgICAK0wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABNVBt4b7DJEXf54qwtYQ47kamJ5PmsQSB+oNbVW+lfA9RmbuccOs
P8ezUHPGT0vbhOVps2qbTLUuMMxXSxCoJ5KjYTBfMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMCoGA1UdEQQjMCGkHzAd
MQswCQYDVQQGEwJVUzEOMAwGA1UECgwFT3RoZXIwCgYIKoZIzj0EAwIDRwAwRAIg
Dcfxpjt/WpZtRfFFFiugQO6BtyD4MQGeQhHaKsTgb3ECIF9FmSQqHLZHONTnXXlG
K2DK/LgUvqDdgGVKquB09n4S
-----END CERTIFICATE-----
""";
    internal const string rDirEx = """
-----BEGIN CERTIFICATE-----
MIIBcDCCARWgAwIBAgICAK4wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgRGlyRXgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARqm5bctZh0XtGg
z8ScJ6DmY84Mp9Qn6WqRbwG92OYkcSB10K4FNar1R7V5mrEs2OBbf4T4eGzP0XGm
s6Spn+aSo1UwUzAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAwBgNV
HR4BAf8EJjAkoSIwIKQeMBwxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMAoG
CCqGSM49BAMCA0kAMEYCIQD7//LI7za7NNegtCPN5Ikj9N/tUaHrq3nvaI8uo1nj
bwIhAJ5SeaNQ2QFYEoAbqg5hUKWudfC9ZayAyPPbzugZ4YdL
-----END CERTIFICATE-----
""";
    internal const string lDirEx1 = """
-----BEGIN CERTIFICATE-----
MIIBgDCCASagAwIBAgICAK8wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASoo5R7d4QAWzZhyYd19iQV
D9Ybk5eK11sUXuGngN9bW3PynF4vJHQwOdJhc51jqE/VeCT0Ff6796IxVRQKFcIB
o2wwajAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATA1BgNVHREELjAspCowKDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFj
bWUxCjAIBgNVBAMMAXgwCgYIKoZIzj0EAwIDSAAwRQIgR/XBpqFjXyuiCPS/J3qa
LW7gn1XnE7GGr4EpnDlkpVECIQDHwkIV84JOqaGtp/K2usOgpy7zjgdZ2O5/ssbk
GdWlZw==
-----END CERTIFICATE-----
""";
    internal const string lDirEx2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQugAwIBAgICALAwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYT
AlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYDVQQDDARsZWFmMFkwEwYHKoZIzj0CAQYI
KoZIzj0DAQcDQgAEpTn9GdWt+LROkup5dEnGjGYBT2Wax1Is/VLuFbgrVsXX2uFJ
Ew9WDpL2Ruduq9wOv//o1j1yKyGnyVTG+sQ7aaM1MDMwDAYDVR0TAQH/BAIwADAO
BgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwID
RwAwRAIgIDIlhg3o7cJqexFi0F/99071hRFKs1nWng5UDe5th0QCIA3OwLsd1jNv
5VKN2NnPQODbwKxdvRz9wIIB4cPtWZwZ
-----END CERTIFICATE-----
""";
    internal const string lDirEx3 = """
-----BEGIN CERTIFICATE-----
MIIBkzCCATigAwIBAgICALEwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCwxCzAJBgNVBAYT
AlVTMQ4wDAYDVQQKDAVPdGhlcjENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEG
CCqGSM49AwEHA0IABKh8zvAw1/GxBOL9KGfVYpRYktT23cPrH7UfTfqGYbvwh5/U
PCZeko1RaYIJ66ME9bl7haG/46QtI6c+9zTX0VajYTBfMAwGA1UdEwEB/wQCMAAw
DgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMCoGA1UdEQQjMCGk
HzAdMQswCQYDVQQGEwJVUzEOMAwGA1UECgwFT3RoZXIwCgYIKoZIzj0EAwIDSQAw
RgIhAPcFzLd4iMk4tDBmm6dUlr9B1EgDEwE3RO++kSnug6DPAiEAiqEb2XucMyTl
p0la3pXHNZnmm0dZ21MvNBWSZcpBDMA=
-----END CERTIFICATE-----
""";
    internal const string rMulti = """
-----BEGIN CERTIFICATE-----
MIIBbTCCAROgAwIBAgICALIwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgTXVsdGkwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAR0Z07pbgYpb+gW
gY8GjrSQtbPIIMvCOABADgVgivTiS6DibfwdCJKhm/75QMbbIWObVAGHOKUb+MbZ
6xKuA44Zo1MwUTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAuBgNV
HR4BAf8EJDAioCAwHqQcMBoxGDALBgNVBAoMBEFjbWUwCQYDVQQGEwJVUzAKBggq
hkjOPQQDAgNIADBFAiEAhCC+VAUWqXSBNAhQre2hpf5fmsCfmVIC8hMmwXsKW/gC
IGxS+k4f/FG4tb6qb0mnDVF2HsK/V1cWaGcUWkgjgoZM
-----END CERTIFICATE-----
""";
    internal const string lMulti1 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQmgAwIBAgICALMwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCkxGDAJBgNVBAYT
AlVTMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABO0gRYm9hz8ETIxSscK7T6ICW1zO+Q1l8Q5+Qp0jazWQtVvGBJDw
6nuzTk9gq+aEjpc+pCPpQzWGHcWCQY47NmujNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0kA
MEYCIQCwE+cjL49skgFuzkroMzfsypiHiH1HQdFEJNXEz9ow2wIhAPvOdBrFRzjA
In8JXzh1BwL3AnB0uF8g2QY0XUsoG1v8
-----END CERTIFICATE-----
""";
    internal const string lMulti2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICALQwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCoxGTAJBgNVBAYT
AlVTMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAASpjWH/dVzcxDHxd7FzJamqj/Hwdo0jD8aqT2iuiWXQ3oHkgVaU
PQ9mqMeklvo295I/CGsH58G7Moli07ZHQn84ozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiBBGyR2oyZZ19LiNdZWmT0mS6EVizU61Xz+7shPevFGYAIhALTl0n9L9MKc
LriBFYXkUWRqc5eR9H6Za4oneIIZCO9E
-----END CERTIFICATE-----
""";
    internal const string lUri6 = """
-----BEGIN CERTIFICATE-----
MIIBcjCCARegAwIBAgICALUwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEnivLQyF0h5fFVG5WGANNPBzE
Yg+fjs0VuqJsK1Ylf5PmTK94hJpyTrV0WQm85P/Qwf8cWOCT7BWXy+fRwqDg26Nf
MF0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwKAYDVR0RBCEwH4YdaHR0cHM6Ly9ldmlsLmNvbT8uZXhhbXBsZS5jb20w
CgYIKoZIzj0EAwIDSQAwRgIhAMt2vtmiypLeh78KzPoijaZQWuncl7oZ7DA7tHaa
dCGJAiEAscI/qbc34+Og05irmooPitTfvZW0yCyrRbrYWeYdzKg=
-----END CERTIFICATE-----
""";
    internal const string lUri7 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQqgAwIBAgICALYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEPw43UVpbhWQe2zmfyiHQQUnM
/5HdHMMUAir1Qdd614gzm4dC5j0FYePYxHUCqIsc0jHsrV2wIj0kuH5UH35V+aNS
MFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGwYDVR0RBBQwEoYQaHR0cHM6Ly9ldmlsLmNvbTAKBggqhkjOPQQDAgNJ
ADBGAiEA128nuPU/bzE6Jt3AXpnrC+pTXjV2gq1AlkvfwERvVTACIQC2twLamDqc
ae/MxbWjqt6gv1SYJ558HjT3Q5pSlDaGoQ==
-----END CERTIFICATE-----
""";
    internal const string lUri8 = """
-----BEGIN CERTIFICATE-----
MIIBazCCARKgAwIBAgICALcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMh/Onm9ANg9spp9IBXkTnBwt
UDdnMKB+4pFwj/KNdTJl81gJZFlOP414fxz0V7HOYjUNcuPL2bBlzhAs1PeCDKNa
MFgwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIwYDVR0RBBwwGoYYaHR0cHM6Ly91QGEuZXhhbXBsZS5jb20vMAoGCCqG
SM49BAMCA0cAMEQCIGbh7j8VWAPAsLVWaOSZG6Z7Z/x6r/rjr53OGWye4+M7AiAc
W5t6wwr3sX+Xk7OM/Dp+rg+V0QqG2wZOEoyPM7m+Iw==
-----END CERTIFICATE-----
""";
    internal const string lUri9 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARGgAwIBAgICALgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAENT+Rqu+7QjnY3r9UjeAqM3el
a/si5uBKTIsnTOSapY1LyiG0NPziUSAsR0jtusk3cNPMBcYaDzS93Q+Pxo/geKNZ
MFcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIgYDVR0RBBswGYYXaHR0cHM6Ly9hLmV4YW1wbGUuY29tP3gwCgYIKoZI
zj0EAwIDSQAwRgIhAOGRoQ9Y3K2A8lsyDA0dBJZ+0F674eWDMur/ZHOzugs3AiEA
5BfvwMNnXE93rYjWIj5//7d8WC2I0N5klLopuUp/ih4=
-----END CERTIFICATE-----
""";
    internal const string lUri10 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICALkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEg1zQrhkls3cpRDKPCU+C88sJ
pIYzBYXiPQaJUgaCSrGnbPf0u2uw2yxEirvx0Pc8jKzexUBCvl18oQoMeFye6qNQ
ME4wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGQYDVR0RBBIwEIYOaHR0cHM6Ly9bOjoxXS8wCgYIKoZIzj0EAwIDSAAw
RQIhANI9h+Bgt0xqFaClqg0pAmOOjjyV3TWsPbhA3BDVszZ5AiBC7gl7EyWc17bl
QJV8LxcQA9ltgks36nKimUnm13EAVw==
-----END CERTIFICATE-----
""";
    internal const string lUri11 = """
-----BEGIN CERTIFICATE-----
MIIBcTCCARigAwIBAgICALowCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEnCleWbbJAsQK93mXMbrSPD6S
3zQhujyn8a7ySXGE/2VIqzOM0r8l7GtO2Btt5pGiutZzRQ/2JhKu/lVE02cPUqNg
MF4wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwKQYDVR0RBCIwIIYeaHR0cHM6Ly9hLmV4YW1wbGUuY29tOjg0NDMveD95
MAoGCCqGSM49BAMCA0cAMEQCIH48YiZ6Uzx7EDoxPqjNfck9xM7J02gnhfwTwUPD
kjmoAiBY1VPQwbvtOskfyFsAiVKUPUMXaRtILyKuTQfmFuHfaA==
-----END CERTIFICATE-----
""";
    internal const string rExMail = """
-----BEGIN CERTIFICATE-----
MIIBcjCCARigAwIBAgICALswCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IEV4TWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABF9/4PWqLL3H
TBIjmW0QLzFriiqgIzrPB5+yecmcjwXgaiyL15pdk+EW1po2SBzwXkh9mGurMmWP
aQCtknL/+WijVjBUMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDEG
A1UdHgEB/wQnMCWhIzAKgQguYmFkLm9yZzAJhgdiYWQub3JnMAqHCMCoAAD//wAA
MAoGCCqGSM49BAMCA0gAMEUCIBgV0jPs0DhT8DO7VX5rOK+RTvfA/nDzht1Fm74c
E6JcAiEAyISlRlZJahevqbAOOx3/othC3SNzqHL2e2eaNLUhzmY=
-----END CERTIFICATE-----
""";
    internal const string lExM1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQigAwIBAgICALwwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdChZmxk+oivezWty5G4y
py98B3Oh+INH90xWKR2+dluCfKhHv54/ZhkVoKmzouuXzH1B7dKBKNQsW1DBxUaq
laNNMEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwFgYDVR0RBA8wDYELYUB4LmJhZC5vcmcwCgYIKoZIzj0EAwIDSQAw
RgIhAPNJYe3+BkCKBZkqHaikbqkMXQ0Kt2HPIoOUcuq/ya7LAiEAtA2Aj873y1dE
47flPwSPzUljs35dA6Cr/8mRDslgG6Q=
-----END CERTIFICATE-----
""";
    internal const string lExM2 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ6gAwIBAgICAL0wCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE2pB6wEDVKdMCo5KrMnpy
glh4NGgxtofh2nc8WSrQ95ltOx+BkhIKTfuNujiHFa1v9YRSDVriyXHQTD1dYVT8
nqNTMFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHAYDVR0RBBUwE4YRaHR0cHM6Ly9iYWQub3JnL3gwCgYIKoZIzj0E
AwIDSAAwRQIhAPvdJ7/ckHJ7oJxBaDPgW5TlT/AajrnMHFydMuXCEOHKAiABBSHI
KgIiGjNkqpg0mQ9dY/KX0ugMQrd2yVJ5Hu6Fnw==
-----END CERTIFICATE-----
""";
    internal const string lExM3 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAL4wCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEAiqihW2Jna///UjgGYUX
yEWZjhCT14xT5QxAe6/XUahbR+MmXWA0np7P1kTXyY/7KasNoYdlrH9vPtDqrQti
VqNGMEQwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwDwYDVR0RBAgwBocEwKgBATAKBggqhkjOPQQDAgNIADBFAiBgCMQI
GtlClFypfPozHahAbjbM2rX8xX3O4zQ+4O75vgIhANmW8Y5a9nNbf9Km/NPvuxBg
G0Sm12Y4gF56rD+SGHsq
-----END CERTIFICATE-----
""";
    internal const string lExM5 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ+gAwIBAgICAL8wCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEAoFdKLEmkeIlOVcOlQQl
59wycuHLPPyY07hQYuuftdIJEyqU3U3C2/z2uYnOwIN6bP/hRnVAkR9cVrfsTkGw
saNUMFIwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHQYDVR0RBBYwFIYSaHR0cHM6Ly94QGJhZC5vcmcvMAoGCCqGSM49
BAMCA0cAMEQCIA+Nheu4k/5ElsbUlYf/iFr+S9jHoDNI2NVUQn8sDIInAiBXRlEH
e9fkCfeJGapdwYdBJacuc/EK7pn8Ja7zhU/q4Q==
-----END CERTIFICATE-----
""";
    internal const string lExM6 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ6gAwIBAgICAMAwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfKrHEzD+/ryiFHo6oRfi
DogO+jThZgT6i5mvU0hnlQmrBMX/fwUQmXK2sCmRW7kXNVvwGnk3X1Pw7IuXibF3
AaNTMFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHAYDVR0RBBUwE4YRaHR0cHM6Ly9iYWQub3JnP3EwCgYIKoZIzj0E
AwIDRwAwRAIgNHq/cDv7NzC2exlM7+gi/t+Bj5Eg1DjqqXyjh/j6zSoCIBd9KYPW
l0hU9BzJY549yTx8Qmbr+cPy/cKiqhTkRfpK
-----END CERTIFICATE-----
""";
    internal const string lExM4 = """
-----BEGIN CERTIFICATE-----
MIIBejCCASCgAwIBAgICAMEwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEUg8GmhoWkhbLYzYCE0qq
FHYP0LncKkqS3Bw8tQuZMcPXHSpP31xso51dhgarKmdYpAT0U9MjJRdZde17PHKG
XKNlMGMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwLgYDVR0RBCcwJYEKYUBnb29kLm9yZ4YRaHR0cHM6Ly9nb29kLm9y
Zy+HBAoAAAEwCgYIKoZIzj0EAwIDSAAwRQIhAONmR/OUiuVk2FvaqRjVtSk+2FO0
ZWYwecIbOO9Qpt2mAiBhhYbA5CgbghTpSpU08FSW9Ooy0Wnp4DlePQfASV+EVA==
-----END CERTIFICATE-----
""";
    internal const string rMin = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAMIwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1pbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABBLkzVay/D4JLu8QniTz
WOZXzuUiBYKfygX2cspetWGvpqRmcZZR7kX6ZyHh7nDgpwJanV8TkCvXTpkisp13
6xOjRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYABATAKBggqhkjOPQQDAgNIADBFAiBGPwJ6
DGT6+VegZpdBd9f1VeZOzMcOW8fTItqs/12bsgIhAJBFz4oZrW710CnyqnrkjkJa
Wnxxk/rR+SfqAjFI71VB
-----END CERTIFICATE-----
""";
    internal const string lM1 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQWgAwIBAgICAMQwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEtPx0M4nsFTAwRyhVueC/aqns
mNP6iselyG412xXdZke0mlT3xk65u8p0TwlYCD+loG3f81C1qVnfjST8GlqmB6NN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSAAwRQIg
VfoDnuwhy+u+gnrSWgktF3C0nw5wq/KUh7XOHya+89YCIQCbvUSEGJCnlCA1nTn5
0Ho4IWsCAc9UGPgyvqj0yXpkWg==
-----END CERTIFICATE-----
""";
    internal const string rMax = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAMMwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1heDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABGUvQyASfK9IGWMUR0YX
j2nmgPfUXaRk1NK+XaKEPeyq/fOJRulggEieYteR9xrwK181IuYyB5/bbsD3lafL
BpKjRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYEBBTAKBggqhkjOPQQDAgNIADBFAiEAvTQy
JFV1Yd2JqkQX1e6W+TpF92OdJxTySfX2NUVDlPQCIAOw9TI5auQKMSo6SUeOqLpo
36t6GBQ0+lF9bjcQnBL1
-----END CERTIFICATE-----
""";
    internal const string lM2 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQWgAwIBAgICAMUwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAENZjFKkRjJ8U1aSSsedB1iQkZ
o7x33hqTL/8RMMdGHe8f9XRvlpnHhEuEZtnEg6AAnbrmdzuZusanOrnHbYWL5qNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSQAwRgIh
AON84kDbyrOb5W8T0dBAHvJmWk9/hg7OCwbksTECJ/bNAiEA+0P7FublYHlcyonS
qCAKQwzySSnVMrpNzCTCZrEaQQY=
-----END CERTIFICATE-----
""";
    internal const string lM3 = """
-----BEGIN CERTIFICATE-----
MIIBVzCB/qADAgECAgIAxjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IE1p
bjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQAHiYgpAI60K2fSwb9lM3lVTzT
RmAHh1WKAsq/udBuym90ln88scwbGCci9KkDvcsb8uC1flOyNB19wqNG+QO8o0Yw
RDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0gAMEUCIQD1+xzUEg4B
AXmkbPLQVhrlvfvdkxhpN+03jI6xJGwrhwIgKiLEaQzvs4Gm80PStOc9fNsI4hoD
NmeTnoq2ymDNsTk=
-----END CERTIFICATE-----
""";
    internal const string lMail5 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAMcwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBN
YWlsMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABMaRJOwcV/47Qs1uYS2RfO4l
eP/bD8RvHNqRFMnTq92QgUM4YO4aOxL3AALAmPl9zuDbaIfp5c+CejbKiVdWU9+j
SDBGMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBEGA1UdEQQKMAiBBm5vYm9keTAKBggqhkjOPQQDAgNHADBEAiBfQ08V
jY0CvRhsYVZO93Skp7j3EgsiK6IG71H1Wg9JxAIgEwXu4SRPLhWf2mVKPczihLvO
lhOVOYcQLKIYQjMreXY=
-----END CERTIFICATE-----
""";
    internal const string lMail6 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQCgAwIBAgICAMgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEzEiffeYtcwKbgT7r3W8KaYVu
BJWJ50EtFNLWD5aWTYSgD5FbJbXY+FRviwTFSiK/PB8RefoJPg+9yBoC03dJo6NI
MEYwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEQYDVR0RBAowCIEGbm9ib2R5MAoGCCqGSM49BAMCA0gAMEUCIAYXQAbX
jRWWg0XRhEESeFDEi5pe1CBEPPm5M8hTvGkiAiEAoSGeEfsr5PGlbk0LfH2UbSW+
QYM3OSB06U71QmjUw+I=
-----END CERTIFICATE-----
""";
    internal const string rOther = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQOgAwIBAgICAMkwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgT3RoZXIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQVxclWIazpXJqO
meNEbYGV0Ne2LTfJSo2CDRG6LYVd0/7m4353Fw1n+eMmCtUMwBz4vxdyIFIQ1Hck
ZUCmmYqco0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNV
HR4BAf8EFDASoBAwDqAMBgMqAwSgBQwDZm9vMAoGCCqGSM49BAMCA0kAMEYCIQDG
yw4DMAtzmvqwHksCv4Lp5x4bDKpM9eH4Kjhn8B8t5wIhAPfrXTaj9uu1wb5Bof98
zBG2YXlAxPLEWmMCKWOoKOSm
-----END CERTIFICATE-----
""";
    internal const string lO1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICAMowCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATkDnFrcMoMK3LEsQBu/a5I
vE1q2FBfqq6TVIZXcw93Apcvne0jeER84+1iuHHfzb3KTbdF2ygPO4QhMWKl6uDv
o04wTDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAXBgNVHREEEDAOoAwGAyoDBKAFDANmb28wCgYIKoZIzj0EAwIDSAAw
RQIgDZNtyxvUuIugE8pzf41pAQ5SxoTRH2TCfzfSmYbpx9oCIQCnp9DybhcwS6Vh
45IdB6t2eW9sZQK2qUIXGQh0ecsALg==
-----END CERTIFICATE-----
""";
    internal const string lO2 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAMswCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASvWbtMpEwbC3xnD+7gOLRe
ZVlSNbp/MibwPowLHfUzWzgtNnLX3pj/hvUgBWuzV6EMNzBHiLFVsGZIXima5S9H
o0cwRTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAQBgNVHREECTAHggV4Lm9yZzAKBggqhkjOPQQDAgNHADBEAiBhueU3
aylCD5ql/UD1EOAzCrYEoj2p5H3bTKvpzkQ8ZAIgGLBopvNymBJW8zbvC9AXTyJW
tj1NcGiGfrcwkStsU4c=
-----END CERTIFICATE-----
""";
    internal const string rRid = """
-----BEGIN CERTIFICATE-----
MIIBTTCB9aADAgECAgIAzDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgUklEMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEG0vewVyeTwKKHtQTBI2f
OdcLK0VKGnAQO5OuqXGhkc2cbe+cZ3P7ivvKnWrGFaQ6Bdynt96LFWo+P3im+y7p
IqM5MDcwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwFAYDVR0eAQH/
BAowCKAGMASIAioDMAoGCCqGSM49BAMCA0cAMEQCIC6MaafNbGXcBEhsZ/RZRXkE
ZFobSRkrRd0vTV+KSrnkAiBBnpOKqHFt4+PUS73E/BXrWTMaNbfx7pd+080y5SYA
+Q==
-----END CERTIFICATE-----
""";
    internal const string lO3 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB/KADAgECAgIAzTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASTOdJc2vU3k8JfqrxKl3CDNWR5
vNLVmEDRVaqRivhr5aHJflJn4aqpB7soO3Vqxp02V6JZMEk1+kcTL3UbCeppo0Qw
QjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATANBgNVHREEBjAEiAIqAzAKBggqhkjOPQQDAgNHADBEAiBsXydNFtyKEcvG
AFvNJSJPqlu65+f1SgpB/MFMPyu7VwIgQM6VgP+BM+f8myXuTBl1MAvcfixexOC3
aSfHIEXYJ4k=
-----END CERTIFICATE-----
""";
}
