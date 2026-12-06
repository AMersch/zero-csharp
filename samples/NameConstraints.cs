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
        Case("cn-long-s", C.rDns, C.lCnLongS,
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
        Check("common name with a long s", !X509Certificate2.CreateFromPem(C.lCnLongS).MatchesHostname("microsoft.com"));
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
dCBETlMwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT4P+z4l5lwXknV4cuDufKF
IixD4+N8/d8fPCtqGP/EoIRB6dNaKy3t6lpxqaEsqzrTh5AWVUqJK4T4CkwJl7mJ
o0IwQDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAdBgNVHR4BAf8E
EzARoA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAwRAIgCUlEYcf4V8B+
4EIZvoJFN+09XYhsU+y3mkuRopnhB4ACIBBO6dUn90DbNsS9BhW+9frkL3dBCwnm
CBX+s5oNLZ0X
-----END CERTIFICATE-----
""";
    internal const string lDns1 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQigAwIBAgIBZTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASQu+5xTIq+y3+DLzCPqPU9/ksJ
izAkEuZECprO7/h2SlmpvBOsZUIZFXCPpNRKkKcfxocEaMiIt24puGYakSm7o1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAw
RAIgV0E4HAB/nvXRD2FZTbLcMcKLtdSrTLaYv80ob7t4/FMCICV+CkBKnU58WtuC
80sDoqCkJgp2bPbUsuV49vx3sdp3
-----END CERTIFICATE-----
""";
    internal const string lDns2 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQSgAwIBAgIBZjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQI7DPufg80nS9v7FlkoGaHofy6
glUcfmwNfVtIA+zVajQMvypZQcOwgOCbl+5DnfMKTqAgcPqPsJxDLVLs+xeoo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBGAiEA
3nj6NyJsRTDft4nQr3JHCbDhXqnvSxDWyoIDmYEnQxUCIQDOVvfU71tqycKmkj56
HNTep0fPRggxTdacUsxp94N3Og==
-----END CERTIFICATE-----
""";
    internal const string lDns3 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBZzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT3F3MLYTJ6Ku/2vySrBnW+fzPN
gj3y0YDLGpFo0nAjUG4CcqZJ1gVPvC594Nt0fNNqTUl0Z9Y7hSG3Z4mzNmuyo1Aw
TjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAZBgNVHREEEjAQgg5iYWRleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiAWFVdzCBGxnEu3N72qyByvU2mlQnjRRVWb0wjFfqhBDQIhAJ1Q1OKt/b9MQ40w
4czsRGgF4xeTqBkeo3y0fB3AGhQ3
-----END CERTIFICATE-----
""";
    internal const string lDns4 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQKgAwIBAgIBaDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASdbDFtNQW0EVjb7CiMryjzBrdj
WHxyN7ov/JfUugu71h6y/gN41Dqh4Od2Hh4ARWZZKaait44qPJr2SN+qQXI0o0sw
STAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAUBgNVHREEDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDSAAwRQIgJAYm
CwkgEwco/e0FifL5fcc0Cj9T8+wEgrD5mkZ+7GsCIQC1zGxdsgSBkI9dDcIKv7Jw
iFqK3rZNsYbU/8vhKhA8SA==
-----END CERTIFICATE-----
""";
    internal const string lDns5 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQigAwIBAgIBaTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASO5SRt5FCi/S882SD3va1qrvY8
YmpEzvS76f14ofezyaPi3p4qz1rdNZ2zLkUvcWQcASrvjFePCbhDFK9HPzBHo1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg9XV1cuRVhBTVBMRS5DT00wCgYIKoZIzj0EAwIDSQAw
RgIhANaNKdpOVq+TAJo53qNKAet+7HvM8bB9WA7BZYrqCYQ8AiEA6PtmBZytIJTd
odhvUQv1NmYxL0FN4KSsgU8OxJoGJ44=
-----END CERTIFICATE-----
""";
    internal const string lDnsTwo = """
-----BEGIN CERTIFICATE-----
MIIBbTCCAROgAwIBAgIBajAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARpsdHtYuHPG2age6jEQ4V4EECb
pvDtcaecAJbALec0nvxzulXcvdNQp+9Q4P2pQ1apS/uXeTPCBYo2KRCCFESPo1ww
WjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAlBgNVHREEHjAcgg93d3cuZXhhbXBsZS5jb22CCW90aGVyLm9yZzAKBggq
hkjOPQQDAgNIADBFAiAXN4wM4+phhU7h71b1+UN9Oxzml40DIjFWj7fY0ymMyQIh
AO+F3boDDOdXX84dXEBvr1GGUqKgtCwGNXXFiZrQanW3
-----END CERTIFICATE-----
""";
    internal const string lDnsIp = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/aADAgECAgFrMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABJbMto3oTh5aM1i72P8SNkPRkYbE
NA71MD9WNSZQiVaKE6Kvs9jbMSetAoWiUkVu2+trZYtZ/48D0OP/V8SfKZmjRjBE
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMA8GA1UdEQQIMAaHBAoAAAEwCgYIKoZIzj0EAwIDSAAwRQIhAOnJziEmmNiH
N8S4zIldepAdBFpJqHZpx5J3evS9AF0YAiBHV0frd6a1QUTcSHg80RVKVwTVqmHH
eeS92RzvqmxZjQ==
-----END CERTIFICATE-----
""";
    internal const string rDot = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/qADAgECAgFsMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRG90
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBEb3QwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATHWWj5eXB1Qureg8wLniD3
758Kf9C2WmW77xwqqQ3KEO3EybS9gFnqvD5a+crxXVIgV64NcQ3CNdEk5aK7vqRw
o0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNVHR4BAf8E
FDASoBAwDoIMLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQCID4SY2O7Gaon
/V4aMfudKzpmuYE79yhFxiWaitRbX8+eAiBv6zHoR124BYkrK09tT57OlGw9Rg7b
2FYjI9gIvQ8LLw==
-----END CERTIFICATE-----
""";
    internal const string lDot1 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgIBbTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT18iSarD873koERQAh5FP4E1Zv
uyx+ZRpz9vnjsvHDiXwWUUmVteRr2pGUva0IUkC/yUWLuD2n5YPAFIcqp7ZCo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiEA
nMdSlrjbFwAVoXUMSIxN4hoMA7+F6l66Nvazia8dwhICIDBeNr3uMrNzOytVBGNR
YDngPCa4CafSjFbfVKSf0Mbz
-----END CERTIFICATE-----
""";
    internal const string lDot2 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQagAwIBAgIBbjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATWelJ8GLcROnbujdL//Zn+1hxt
xnQ4qQPlj7DSnINvLwn9zg4iclKYaQuzVaUIpicgUjx2KZdXjhvo/5TZ2czwo08w
TTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAYBgNVHREEETAPgg1hLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQC
IDhf5Yab5bW622LCX3lE2vyn2r8hzmvt1t1Ti73nI4oZAiBAQY56wehK0Q1iLt2d
Q/cyQWrvMD4MffKH4Sdheyqk2w==
-----END CERTIFICATE-----
""";
    internal const string rExcl = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgIBbzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEV4Y2wwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT17quZPe9Q+7dH897G
+wgqo5+qQr9B29wRpxeBzZ0trDBxGsf6J9k22EcclcVULPcBAn8t9REVT42EwCwI
ZzoIo0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoRMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUCIQCe
0lML6cnFPzHYDa9mminv+kxkcFArSpbPWFEu9B36qAIgN47qY4IxVzyoTGRW8FET
agvtcuryik1oFYuuq0ldSJ4=
-----END CERTIFICATE-----
""";
    internal const string lExcl1 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQugAwIBAgIBcDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEl0edO6yu8JxpzTPmWH6vfvaf
GhnQaNXgsmP4WOGXinYOuWmq2uSbknaeo20HSvCMxpS5TPY7wYdh6Ty/3w1BXKNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4IReC5iYWQuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SAAwRQIgS6dM1HvE0HvNdgX7s16+pNBoPCk130az5eJ7KjQTULsCIQCkYQB03pkj
EbJgw+MaR4bu9dY4Umj05hEPDSYhJ98sSQ==
-----END CERTIFICATE-----
""";
    internal const string lExcl2 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQqgAwIBAgIBcTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0rXWOvIM34P9NrSJsFhbG6Kk
+2v+h0LDTFwOtrkMdtrkA+BNdY+gbIObn3kYmdVlwQymwNFjWi48ADnWWp6XAKNS
MFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGwYDVR0RBBQwEoIQZ29vZC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNH
ADBEAiBycQyBuJCcf5jj6pMJ3kdu3HBVxfbWyOhDpq3SCsblCwIgFLo8PqMoFJbY
+UEpZZMR1oxxYs7CcgxOVe18fD9NKHI=
-----END CERTIFICATE-----
""";
    internal const string lExcl3 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgIBcjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEXE1jqOCC/zEvwXPABHNUNs8b
9lFG4UIxNzblpi9Fj5gEK3o+AyDdEXdSYlOVBINSed+JJ5XAyary/CFIe3fkJ6NR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIQDvN9D8VMvPlfM/DA1VYkb0R26r/cpbRr1ICNV3e72exQIgRZekSkEm7dik
8Mix2oW8QU8thsmPra9P4eSAp7ms9Dc=
-----END CERTIFICATE-----
""";
    internal const string rBoth = """
-----BEGIN CERTIFICATE-----
MIIBbTCCARSgAwIBAgIBczAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEJvdGgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARWw82/hs0vjuzZsZgX
dhl1Dmhqo3qaqwmF1zeNuY8Lg8oxwDIfgOPKuBodAE7oMFLfbzNi94eDODoK+M3b
ZCM8o1cwVTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAyBgNVHR4B
Af8EKDAmoA8wDYILZXhhbXBsZS5jb22hEzARgg9iYWQuZXhhbXBsZS5jb20wCgYI
KoZIzj0EAwIDRwAwRAIgMcY5K8L4jJVBLc5PKfu7OXGdww6a8Jx9KLd7LLSZPtQC
IBW0D1SM052+4ZKwiKC1ZWSm1ukDt7wmBq+2//sxhVO2
-----END CERTIFICATE-----
""";
    internal const string lBoth1 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQmgAwIBAgIBdDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEL/0gy/E4w2IjP0bs6a/eqz0r
kixZ0L/LZBuOOde/wgxoBvdGl1/OsTshQklknOtSX7hznc7IDQgVeYu2fDl8ZaNR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kA
MEYCIQCYE6zMRCdo/T/gQpPQSiCWG7bNOQKvsQP3p70rYpk16wIhAIIn9FrYyjMF
xXTSBGJLv1XXyabWth71dG9wT4lmAK6M
-----END CERTIFICATE-----
""";
    internal const string lBoth2 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgIBdTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEcVBeMc8vea4BwTrp1cebSAVg
7xJp2ZDH1/ulE9KoeIIiETAptjStnW9QOEshQQKCmnf+uKEklWYQeLAADepYLqNL
MEkwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFAYDVR0RBA0wC4IJb3RoZXIub3JnMAoGCCqGSM49BAMCA0gAMEUCID/L
8DQcZ/v33xRDkhub1vGV/Ev+iXUlvnZ4dlTW4Ki7AiEAy7ej0swVCDRTjg5X+pXb
LVJjbFojaf75czTDfWfjt0I=
-----END CERTIFICATE-----
""";
    internal const string rIp = """
-----BEGIN CERTIFICATE-----
MIIBUTCB+KADAgECAgF2MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjASMRAwDgYDVQQDDAdSb290
IElQMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEUPyMWYoIU1+syAjuFyd+gas2
yRD3zCO5VdyZSiHpyULe8opoL/CbK+GOHVoknpyuvsrolNYRzlgEVV4O2p67WqM/
MD0wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwGgYDVR0eAQH/BBAw
DqAMMAqHCAoAAAD/AAAAMAoGCCqGSM49BAMCA0gAMEUCIEMpJ/B7ZDpajafPkYMS
OnXNp77wWxbmcnsMeXQMWoCnAiEAmytnrldLLLxC5CcrrE2vxI/zS6RgYRX9bi2h
/rSNd7Y=
-----END CERTIFICATE-----
""";
    internal const string lIp1 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB/KADAgECAgF3MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEpU8lQDGdrw72PoIoyw/qJFW2x/1+
GJe7Sb2bk5H22wB1N6wyCNSVD+J5yUOlBRZTt6USZ4IhepEysG1hH1OitqNGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECgECAzAKBggqhkjOPQQDAgNHADBEAiBbiQZ73bxBunmW
p1xC5qN3kA7ejcC2+8YAVtRb/U/X7AIgVEmqUEJsnR6zH/1oRzANW85vqUjpQ4n3
QWkQl1oJpgE=
-----END CERTIFICATE-----
""";
    internal const string lIp2 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB/KADAgECAgF4MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAElmw0ya8thuFLepBK/3m9m+I8+wrJ
gWb3YlagfJNe0lpjmkMnDNKuMH0GMXVtQ6V6Ikd+A3adNx8GbMLMsNnnHaNGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECwAAATAKBggqhkjOPQQDAgNHADBEAiBGzzFHTlzg4Ua6
jbtxlam2gJLBK7q4QpPeDR4k0Q//3AIgZEskV5gw5DdgA7MBfTy4rI67+TfqSsbf
vNXaywjY9KQ=
-----END CERTIFICATE-----
""";
    internal const string lIp3 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgIBeTAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABNHbQXD9D/n+SEn5m/yv3sEZNXVj
TaLuHOsOuk5ikoSTNQDWTOpLD4Jd2Y5p+hF2BWcAYX7OTJ/0rt5yESCBadCjUjBQ
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBsGA1UdEQQUMBKHEAAAAAAAAAAAAAAAAAAAAAEwCgYIKoZIzj0EAwIDSAAw
RQIhANvKLytFiW93wIXZFR8r5cYpreOZMGtRz7pzs+keBspLAiA3jCjxVJudR6aj
ZUMsJlayjlCERx75dXqn28Ers+vXLA==
-----END CERTIFICATE-----
""";
    internal const string lIp4 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQSgAwIBAgIBejAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIF6iDD2imBK/JShRmNM6vf6H8W3
cNpExaYsVSpY6MfVjaoDPB0NoMmTGTA9qqhnP1oe1r1gEkBDANtRW7SDYMqjTjBM
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBcGA1UdEQQQMA6CDGFueXRoaW5nLm9yZzAKBggqhkjOPQQDAgNHADBEAiBO
BRj4vom9skvTL93ybQ7Xz0kWO7/oTwtA79/XN3YnywIgXvOvNvHx3o/SDjNHc7Iv
eNXfIarDSJ6hnsloVCJBTv0=
-----END CERTIFICATE-----
""";
    internal const string rMail = """
-----BEGIN CERTIFICATE-----
MIIBWDCB/6ADAgECAgF7MAoGCCqGSM49BAMCMBQxEjAQBgNVBAMMCVJvb3QgTWFp
bDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVJv
b3QgTWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABOLIjOgP/E2J7IAfFwN9
NaQZ+Vw6IpB3w4I5hltmRqaGlecsvrdOpT0iJRkKm1D7Iu0TxHEVjpO2wX4LhtC7
f5+jQjBAMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMB0GA1UdHgEB
/wQTMBGgDzANgQtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiEAy9A3I2CX
TfpzEE0BTQ1tFaYnyP0Vv6TtAfkNUh5yCMACIE/2XxMFVSBiU2XL36bSC3edyCek
3RJmZaxSIBA2rot1
-----END CERTIFICATE-----
""";
    internal const string lMail1 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBfDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEsU64KXav6BYtAw3Z+VHw228w
KrdfumaDD3+JEftER0wGxEcGj/9XDb8uWwYXGRqIMmHZlSd9GUjdbvQ3VXxcYaNP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENYUBleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiEAu5/EgVBP5Jgoc00DokYSlYBWamyIdxzO6fQoqbXwLNQCIEockFvU1u4TmI17
D/4vpACk8IxlYAwd8oX+7xRNdGzU
-----END CERTIFICATE-----
""";
    internal const string lMail2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQugAwIBAgIBfTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE7JFxdG1cyIGL0wCL3cWW+Zhf
5ysfzOHjM0cbWM+PLin9flVqjZZp9PFV9XtO1QMyxQK1buA9xC+nloIGSn2cbaNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4ERYUBzdWIuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
RwAwRAIgXnLIkuDc9UDk4vdcwgjiLI5VqWEth3pG9lzr47qwBdUCIEUISgFGCsB6
6fd2zN3vv/x1bhZ6auwsHZFVMLj/yztW
-----END CERTIFICATE-----
""";
    internal const string lMail3 = """
-----BEGIN CERTIFICATE-----
MIIBdTCCARugAwIBAgIBfjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQ0wCwYDVQQDDARs
ZWFmMRowGAYJKoZIhvcNAQkBFgt4QG90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABBBO/kvddMcngsrExb1GKJTSAozh7IA3jibxzRPxY7R6RiTx5cfy
3uzJPPlksRUrLB1T9L1eKabC8gzygUCCSimjRzBFMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMBAGA1UdEQQJMAeCBXgu
b3JnMAoGCCqGSM49BAMCA0gAMEUCIQCSfRsGaYq+htrawv0t7iQHcRcU7OC9/v93
/H3w8e86KwIgV52IHH6wTZRfq3FjuqKKJ7URALeB4KtelqyroRe6HQo=
-----END CERTIFICATE-----
""";
    internal const string lMail4 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQegAwIBAgIBfzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAExWH6+zDjIZ8R7sVGhRnljv6t
2Yu5c9Y6WyMZNEJrWWRO9XWhj8lucZ+eYhhx3FlSYThTdSnEYl0gDLS4OMIAGqNP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENQUBFWEFNUExFLkNPTTAKBggqhkjOPQQDAgNJADBG
AiEA54YGegzNabAIeOysZsaNP8DmIPo7Y8WiPx8AbT1IscgCIQC2HDyZE5NvUTO9
kyi8x2Im3yeHD0qW0O7b0kjNR9A9Ww==
-----END CERTIFICATE-----
""";
    internal const string rMailDot = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgICAIAwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBNYWlsRG90MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE3T0Op6x2
CKaOc+cqI0gHXg/A4S2UMfxevNuUWkvtxFMd8UHxIb+/6o4d3tfk8DoObHDPzuK8
ypkOgtUndJLa6aNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HgYDVR0eAQH/BBQwEqAQMA6BDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiB0Sh1SBKDuGmO1zb/yxvCrxfzQ3uGUJ0UWXsBMo0wlAQIhAMsfYRmbQRQuVaG3
Tnu9KGaeZ4Xmzn6t3VsLh25C9CYB
-----END CERTIFICATE-----
""";
    internal const string lMailDot1 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCAQ+gAwIBAgICAIEwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABFVvwdUCqZhORzysoawW
bKcr4BAIliJKS7/RqTubotjIVSyBuWrXtY6R4/7QL3pH8Z4o7klGoXdopR4jyJ9O
yDyjUzBRMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBwGA1UdEQQVMBOBEWFAc3ViLmV4YW1wbGUuY29tMAoGCCqGSM49
BAMCA0gAMEUCIQDZzg96FVLfcqn4R9Zc7LP1i6GMcH0ejWPA1rlrpaJgaQIgdDgb
BuEVnOejD2gGIdfkDTLpMdhZhpGwjgW30lhQEcs=
-----END CERTIFICATE-----
""";
    internal const string lMailDot2 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQugAwIBAgICAIIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABD4FfVwvSrtxqHO7RLK0
555GzwSuhnQvqDhoob5+ofdKvyWC8WZW8n+jqT82VNhaXSYnFtXILdt0hGSkwfVd
MdejTzBNMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBgGA1UdEQQRMA+BDWFAZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SQAwRgIhAIfcsbdjnnWAW+K7OSzA5mY1aQMvKeO5vwbqDT22g9qrAiEApBXyTIYd
iKLeGLckTiX/TFy1KvNEXiw6A0WHVHiCN44=
-----END CERTIFICATE-----
""";
    internal const string rMailAt = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgICAIMwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IE1haWxBdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABCNy9eTte7QM
MvDSxmgAvaNmHVhfdFj1CZMdf+pZAry6FrU5qZ6e+nKwe+yPzL6Fo5Gj5r0K8oxG
sKbIJqslbRajRzBFMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCIG
A1UdHgEB/wQYMBagFDASgRBib3NzQGV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIQDJT4+9JK4s3a0RYoRJYfr4VsScqgkjnqn+HlrjCJcnYQIgWbOqMQsu0hO1
WKeHvEqyZjVPclTg5euvrvoIM+hGA9I=
-----END CERTIFICATE-----
""";
    internal const string lMailAt1 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIQwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE/TSOi+7ykz1lBS4o1hP9
nyH8lFOIqCV2ntA3F44Xmij2I6MmC1BaZsVMNEGbQmuSiouDFSXm/CVKyCzssvWQ
JaNSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQYm9zc0BFWEFNUExFLmNvbTAKBggqhkjOPQQD
AgNIADBFAiBYlNwYmp93W8DEBIW5xY/iHrk6aEOU4Bb1aXvJcMFXjQIhAO33K2r2
jFaCZzVeYFV/V59Tmm8cIZRS8sLlJQ6QcJiC
-----END CERTIFICATE-----
""";
    internal const string lMailAt2 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIUwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAECfln8K2qqJEmB1H+TLO2
vqDsG6PpXcYVEhwDgM2keVX59gDj4F/wOl24r/2CSMO7C0tRj6EUvtWVL7W25a1w
MqNSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQQm9zc0BleGFtcGxlLmNvbTAKBggqhkjOPQQD
AgNIADBFAiEAlX2bXvVRQpB/Q3IiwMP37xuM6RYzFzcUoX1wQxnmAeICIAGooDJ2
saNykwBL221owpLj9JFa9EVy6+1n+Stv054P
-----END CERTIFICATE-----
""";
    internal const string rDir = """
-----BEGIN CERTIFICATE-----
MIIBazCCARGgAwIBAgICAIYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IERpcjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABDfw7e+i/i01wuloBASA
p2t9aeXO/OGrVyZhu+5MvAqSR9yoYu6rscliTObYZB4dUZfQSiob5FKDR2bv+wzz
6dSjVTBTMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDAGA1UdHgEB
/wQmMCSgIjAgpB4wHDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFjbWUwCgYIKoZI
zj0EAwIDSAAwRQIhAPbqD+Jo1VI9yEMjgQnh+TDzwOUKauA7HRVatX+pjOsEAiA2
AT1o8wJW2RKTW9opwbYbOY4VpjEIrgzkumjYgcScFw==
-----END CERTIFICATE-----
""";
    internal const string lDir1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQmgAwIBAgICAIcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABAs2+rMidtOzSHwh523htW2fle631FYbBezxskjH8vTJ13+I9Icy
r7BnC64iW2k1QlfyiU/h0O6R233/sR+7rFqjNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0cA
MEQCIBKjGdwXjGAOmcGlFGF8EHfBwIhGnDHzCSLKaYhZWPIZAiBe5mcitUHlaRfL
v7o5XSdwwqQyg6y0tlaeqWKbNoz8fg==
-----END CERTIFICATE-----
""";
    internal const string lDir2 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQ2gAwIBAgICAIgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAvMQswCQYDVQQGEwJV
UzERMA8GA1UECgwIICBBQ01FICAxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAAQcBuYKsP91rMRZtyKQOKGxHrOoxfZyVP0nreNW51cM36K8
f1+ZO75qLWry8GwXsDnacjEe4S1DewrOhW/+o32TozUwMzAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQD
AgNHADBEAiBO822GcNelK2OyyaQfOMJaGSZHS7sdH87DGbv6e5fwpgIgWLIuyvf/
otJMiY6UYXcBimxE+qpxo/o6cSs9ZBGYRZo=
-----END CERTIFICATE-----
""";
    internal const string lDir3 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICAIkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAsMQswCQYDVQQGEwJV
UzEOMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAARBQFeSoduQAWQH6X6SdJlZnwdiFaXM3BTN9ytTV+nNPKo0Z7N1
nPCbl3uQUlO77YLdCxdOzBs358skxupzZjxfozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiBATb566qcOiZXF5jVMdNmjPAourJRY4r4vyK/DXGRnwgIhANu+zxjeolYV
nkxN458CsH9VV+ArOi7BR705GbDAEGoL
-----END CERTIFICATE-----
""";
    internal const string lDir4 = """
-----BEGIN CERTIFICATE-----
MIIBSTCB8KADAgECAgIAijAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMAAwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAAQfIRfkQy/9LYX7l7iDc2wfqUTAXy7YKVwpynQTJlYAA5JJ
4ADwv7PK+l4+PMsuEik57CYY7226iWfkgI8xZTZqo0cwRTAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAQBgNVHREECTAH
ggV4Lm9yZzAKBggqhkjOPQQDAgNIADBFAiATuh392/ROxlMnGfXmhf2ta7/VI40K
33MVABCu8e3Z8AIhAM17xCgdew6mMfYbSnZWIhHfyx+PFcqXB4pZDWI2YozE
-----END CERTIFICATE-----
""";
    internal const string lDir5 = """
-----BEGIN CERTIFICATE-----
MIIBVDCB+qADAgECAgIAizAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBwxCzAJBgNVBAYTAlVT
MQ0wCwYDVQQKDARBY21lMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEhgWBo6s4
cf8aHV/3izHTzdK+pw/f7S+FlaArbiEbDMa4SqzT2Aknh4AqgbvbvMHSbZTVPhnj
MLOYtw0bMlDX5aM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYD
VR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSQAwRgIhAM8Sn6CxRY1kvhRy
GhG6rhP1DqIwjQgOq5YaNdlJZZ22AiEAqfPuYE3IwLCUyQnDkeWQ6LKavX3nUFoc
oy5mvYl6mCg=
-----END CERTIFICATE-----
""";
    internal const string rDir2 = """
-----BEGIN CERTIFICATE-----
MIIBeTCCAR+gAwIBAgICAIwwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBE
aXIyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFDESMBAGA1UEAwwJ
Um9vdCBEaXIyMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEXf46XxMLxMZFM0SU
WUoJsasBO8KTA9PBvpxosIhlhU3M6jVGQNiRtyuMHKlv2vQ0WlkSwI8jinERK/In
HQXakaNhMF8wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwPAYDVR0e
AQH/BDIwMKAuMCykKjAoMQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgG
A1UEAwwBeDAKBggqhkjOPQQDAgNIADBFAiEA6ZmamRkj9JKlBGHrqxl9CqvDhgOv
OQzs2/vgCAOQJZoCIGHymL8ZZyk9q8QWZcAqtGJ5BxptLfcydwMx8BYDP6Y9
-----END CERTIFICATE-----
""";
    internal const string lDir6 = """
-----BEGIN CERTIFICATE-----
MIIBUzCB+6ADAgECAgIAjTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IERp
cjIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAcMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABEJ4NVgL
3BXnrwZEGfiAqWkHlQEi/59fsA/wWNyGcVoJBTtU7PBsPPbQJzh+C2Nw+JUPYUTj
ZV4eiqMIZSP8o3+jNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMG
A1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0cAMEQCICvXrp1ZJ65wbyJ1
LiL17qzd1s3OhIyD5Mn7Gma109BtAiAPSH5abPPgRK8yg9zPKiEEaLaw3LoIHfW7
oKvu+Jg/6Q==
-----END CERTIFICATE-----
""";
    internal const string rUri = """
-----BEGIN CERTIFICATE-----
MIIBWTCB/6ADAgECAgIAjjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFVS
STAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgVVJJMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEGh5lErF/ITECYjcjKDBi
A/3Eo0vPVswoMoL/X1iamT2iIsxqwQJbcXHWliJYpxi2mLI3ODgdrH4Pyj8iU6Hb
nqNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwHgYDVR0eAQH/
BBQwEqAQMA6GDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBGAiEA03InlxKF
ihxOyZJ28SShTNEqZMXqYlywbNtsW3QRjnkCIQC256pZq7NDNAGfiWqP2pgbRKdK
qWlLIx5AyA+I7YETQA==
-----END CERTIFICATE-----
""";
    internal const string lUri1 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARGgAwIBAgICAI8wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfhIOboN1aKaZ5xwT7W9ryo7i
k8EHhWajwrYxQKOWLYBOpYc6uQm0mXYVFTDeyUw1vX0JMi31ONU8qobBYjmJRqNZ
MFcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIgYDVR0RBBswGYYXaHR0cHM6Ly9hLmV4YW1wbGUuY29tL3gwCgYIKoZI
zj0EAwIDSQAwRgIhAIFZf3MVNSlNpP93LZQopWUzAEdVrrF5DJFMkdF1SsInAiEA
stpikpdLhkHvobu2RxWAz8HTQE17loPG5ClWb/uWc74=
-----END CERTIFICATE-----
""";
    internal const string lUri2 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARKgAwIBAgICAJAwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEhLqygP+RluI4+683e5+3KVjv
MgX1q8o1BF+oUiXZKMR74FM7TQKCPzQcSVsJaukmHYNEttaV9v1Gt1xq9UupN6Na
MFgwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIwYDVR0RBBwwGoYYaHR0cHM6Ly9leGFtcGxlLmNvbTo0NDMvMAoGCCqG
SM49BAMCA0gAMEUCIQCj2aiExh6DrP7MkuG9skE0vL15lg5cPMB/gm3cnCHsEwIg
LxBFopn6f0dwoHt+PEbytHmFvnNbBoBKqhPkOe91o28=
-----END CERTIFICATE-----
""";
    internal const string lUri3 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAJEwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEBZAYUaN/wKVUa4m07DxKtYAb
af9nLvLQvW5xAgy6edYP6MZl0IimrHe/XWQVFAjp7ngTFRHH+OxpZK5S4MqaIqNJ
MEcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEgYDVR0RBAswCYYHdXJuOmZvbzAKBggqhkjOPQQDAgNHADBEAiA7A/rN
qYqKHuZHCGLPD/aRUOYpJO3CmSCya0e0KoAvXQIgSe3j+JLbPB5Z8rnSi8i1yegx
KWfF7ctwA2YVkE7NBzg=
-----END CERTIFICATE-----
""";
    internal const string rUriHost = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQagAwIBAgICAJIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBVUklIb3N0MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEX1d+eCWM
Uv8lfeVxGxVK6Df0q4jbCESZLt9+gnOBdTL0EWSX4pAjB8cEHhxUwfDdwxtzEzId
vTHc5tG5XPX9uaNCMEAwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HQYDVR0eAQH/BBMwEaAPMA2GC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQC
IC0xGnbX1xwiULP/PSj6YyvXcivslcydgqNgoc18n4z4AiBTSFG75ARhswXPZ0l3
I3kWJchUKVGU8cBTI1zpXm3OOw==
-----END CERTIFICATE-----
""";
    internal const string lUri4 = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARWgAwIBAgICAJMwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABLXhFgMnRqMIeXJShLmo
ohYLWKf3qnrZqpyC9E9j5L6hJjaAjCPUK2duCYqoPpN3ZKIFbjChRFI1xXugrer1
LECjWTBXMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCIGA1UdEQQbMBmGF2h0dHA6Ly9FWEFNUExFLmNvbTo4MC9hMAoG
CCqGSM49BAMCA0gAMEUCIQDOfaevmZpJ/ax3DWrkSE4+oa3lfNVYq8tG0x70K8jS
gAIgBg77LbfWYcjZRx34fU8quB8EyRWFv1XvvWm0JEX5mXI=
-----END CERTIFICATE-----
""";
    internal const string lUri5 = """
-----BEGIN CERTIFICATE-----
MIIBbjCCAROgAwIBAgICAJQwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABKVO8cz0O/O2EjX4mxRb
1mh/ZJID+epn8M61vUa8LwsgvMZY93PLO+n29oFbY+GbGe4S8EpXbpvNxjv4ucI4
/7yjVzBVMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCAGA1UdEQQZMBeGFWh0dHA6Ly9hLmV4YW1wbGUuY29tLzAKBggq
hkjOPQQDAgNJADBGAiEAkv3aW96IDiwLmUrZBOuOaL/IagGSlV5RsL3zvYhkGIoC
IQCvoO/fgrRB7EDbsPznSRM76dW5M8Sn3KRSdQWodvrslA==
-----END CERTIFICATE-----
""";
    internal const string lCn1 = """
-----BEGIN CERTIFICATE-----
MIIBTzCB9qADAgECAgIAlTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXd3
dy5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQWoE3Yb3SnK263
mXh3wis/GVJvDSStrjfMyh9/4ab6RK4fC/i9qh/BVMMTuoiBa706IrcqAF1ilwsA
hDntYBTLozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNIADBFAiEAoN6WSpOOBavb0f8JJ69a
CC23Wesb8oy+DYf4blN3xjYCIBld5GkqF8v3UGpwwaxOzPJii22J/TpAth617bP9
dowt
-----END CERTIFICATE-----
""";
    internal const string lCn2 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8qADAgECAgIAljAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVNv
bWUgTmFtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABFZDLLN2BrGDvfi/VG1c
cpvrsk/Wet8jJr+2B5PY2h/Ybwu14TRS5wPexsSfwf6vW4ckrxz6Kky15YYu8uwR
V56jNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0cAMEQCIH/teCTja5k8zqpNfN/bN1FMfyKz
K4KVFEqzhIfEj9MDAiAYXYs5I2nGtKK1hj7r+DMY43bGlin+VD+edt7Dee2khQ==
-----END CERTIFICATE-----
""";
    internal const string lCn3 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ6gAwIBAgICAJcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQlG5ons/w5L+lU40Na
ijgUJ7+pfaV4Fm6IUNnS4ZXylbbDwf3CI5kPRuLFhGH9g+OUVoTET9AV5ED5Xjhv
d2Nco1EwTzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0E
AwIDSAAwRQIhAOTJCMaMqBhN12HJhdWaz2UyQPQFlqcRvT8tGgddj6ibAiAcJNBj
eofg1QV8N26nqlDwQfMoqQ06k5sgXN9Ea99zng==
-----END CERTIFICATE-----
""";
    internal const string lCn4 = """
-----BEGIN CERTIFICATE-----
MIIBUjCB+KADAgECAgIAmDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD3d3
dy5leGFtcGxlLmNvbTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABAgsCbV/hyg5
TlwVQUPmWlPLex07oADEVmf3qZfTH+lp0LCM7gyL+GUFH2f7QuT1pM1oEjjia9Uy
uj8tFHJ4gAmjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1Ud
JQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0kAMEYCIQDQu5dZormH6+O07Gl3
UjmpGjuyZ5GzFQHBak7uOMU37QIhAIbj2/wn5PBD63BJo1QgqyiH9eaVQ25zQRmK
TxQWXAcI
-----END CERTIFICATE-----
""";
    internal const string lCn5 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8qADAgECAgIAmTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCWxv
Y2FsaG9zdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABK7jk6mhzS3ZeV1afLuS
OFK/M0neXS5iKZ5o7vB8V+sDxgAfrz2yzZuTpAhIFy6MLA6kyF8NuApvbDDj/MPq
chSjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0cAMEQCIDjxdb6dlzZm4VFit+y5YLhG00Tw
crvZ0akCzs3JgpjRAiAsR7FxM6ZrrecdgIwz3FpELHJaN5sNpUXOVJrEp7NPXg==
-----END CERTIFICATE-----
""";
    internal const string lCn6 = """
-----BEGIN CERTIFICATE-----
MIIBSTCB8aADAgECAgIAmjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCGEt
LmIub3JnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAENq9zhGbO9miA0uHzRP6E
w98YIdWyPSjUAyDKJRdCeSheOcFHfJUTpxrxcwMK54XP830pintK0QtDkrSOBAMV
UKM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwCgYIKoZIzj0EAwIDRwAwRAIgTQs7iw8hVN4+d1q2ZHyCSKQ13Ipq
6eoX37Nw19vtWvMCIAmpuJOZxJ9FvCz8apnH9fVSAtkDvBVweWddEtstSxfR
-----END CERTIFICATE-----
""";
    internal const string lCn7 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQOgAwIBAgICAJswCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATuaNO33QO0yeVeLjzY
VAx9Hl8pitbUflIVS4+jiuFPpkhLVSJ9p01PZK+/9adwu28T9jsVO5cJsJushxUO
Afp/o0YwRDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0cAMEQCIC5R
PclK3vpfpSWqICHdsE+A3zPonMMYKPIsztzGNcHCAiAzafyRV+KcQerTFC0/c0qF
Kaj73+44vPTjPCdIzX8n2Q==
-----END CERTIFICATE-----
""";
    internal const string lCn8 = """
-----BEGIN CERTIFICATE-----
MIIBTzCB9qADAgECAgIAnDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXhf
eS5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATN75JleGSC+rcN
xLann6xjTylgg7Mn/QoF4LcyLXGh6ewFT8ph3T/t16z42BtWGPevGb19K0xNHX8M
9WVXSMI6ozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNIADBFAiAJA6+wdBFbyaYGMiZMian1
gMQANt56xrmtcpVq9ZWlEgIhALSVjO+EjDvuf5tDPIdViW/xTlK1Pn3vBuTnuiHV
JEt9
-----END CERTIFICATE-----
""";
    internal const string lCn9 = """
-----BEGIN CERTIFICATE-----
MIIBUDCB96ADAgECAgIAnTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBkxFzAVBgNVBAMMDnd3
dy5vdGhlci5vcmcuMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEBOZbc1s9nJ25
8vTVXUWVFPVYyw4jumEZ4uQCbpecg4UiFCiCpctVgD9qnJYQLFAWnI402qFDXyXx
WXshxEsTBKM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0l
BAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhAN/y2fe7CVu3bFLfqFpy
NYMLx/yDt8E/AEE4JkU1Pwm7AiBgdFdEQc+luM0X0UcYDqREEpXjd0Sx6WdH/mZN
/iBlcg==
-----END CERTIFICATE-----
""";
    internal const string lCn10 = """
-----BEGIN CERTIFICATE-----
MIIBTTCB9KADAgECAgIAnjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBYxFDASBgNVBAMMCyou
b3RoZXIub3JnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEQC7lQ7Ut1VrgJ1QE
cVGdxB8Re9KIEO5MWUQ3fVqcjYEi/FjtnTZpEcKkS9f6+Bs3EY3vdpmgD5dyDT8Y
HRH2daM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAww
CgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhAKsStpLKXxC8UkUyP/Oe9rpN
LxDPpk72QYsY5zWzu+8nAiA3+2azrtGimbY1YI84wo1Er9aeer9X1Xz2OZ//U8B9
bA==
-----END CERTIFICATE-----
""";
    internal const string lCnLongS = """
-----BEGIN CERTIFICATE-----
MIIBUDCB96ADAgECAgIAnzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBkxFzAVBgNVBAMMDm1p
Y3Jvxb9vZnQuY29tMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEA7xI3j8U+UUG
fR7m7RmTELFApZ60Zdqd3xf7TYBRXM6GP2mSGkumh0O2fFJe9aHL1fmjag8fKQMy
c7vv+axztqM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0l
BAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhALnSQ//xbjHubybrLcdq
57MYPjF6wp06hRaZHsxG5O1AAiA6tVB9R8gxeTjEyBdAUAXMSLUqWZtm+EoU8dNY
ocTTig==
-----END CERTIFICATE-----
""";
    internal const string lDnsDot = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQigAwIBAgICAKAwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEOgZ68skbP7aIOJqhEY5pG+M6
tQ+PhI2S+UsU9JZlQcjryhfc0Y05oU6omJFhLE9Mf4JdhMWgZbFM5vdThNoFMqNQ
ME4wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGQYDVR0RBBIwEIIOd3d3Lm90aGVyLm9yZy4wCgYIKoZIzj0EAwIDRwAw
RAIgai/di8dCsw/gE8RdQvVNCwWW7rnKC4pavocux28cBoQCIHsbxQNvlWuyJaUW
tkcMSlva5rQl1Ir/RlxUOIZsEYyx
-----END CERTIFICATE-----
""";
    internal const string lDnsStar = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQWgAwIBAgICAKEwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEOAU9s5BXJMe2dbo2+9DegmUu
6jsG4OHgxJzrE59dh0Y/j1InqK2eW9B5JNOHrhJgaMB60TjqDSOUPujpoXrV5KNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILKi5vdGhlci5vcmcwCgYIKoZIzj0EAwIDSAAwRQIh
ANHP/QqNvJeYvec5APIhEy4PLDjhKeNc8uSpu/+ZRPlFAiBVsRe7zB9sC0vWtVbx
tNQDeE+/gyJ/uN0dIIQe3uPSNg==
-----END CERTIFICATE-----
""";
    internal const string iNc2 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQOgAwIBAgICAKMwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlJ
bnRlciBOQzIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATNvWN6zOQw1CUfXxt+
9xZVOE+TKkMqUKlYo02MR1fxNVwnkkcZVPb45SrxIcZIEEsICwJpHXcA1+ok0+eZ
oNrio0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoBMwEYIPd3d3LmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQCIDd5
CToyyVMgiQW58/jFDF4srNByXr4bc3w8QD3ggd5hAiBVTR/31MHp9rxqvWryfeVx
OF3rAgpUPXQl4/rkuuCv/Q==
-----END CERTIFICATE-----
""";
    internal const string lI1 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICAKQwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIQ1kK7cZ0kRodgiWyGW7yUs
pMnoYiZATVjkcQaorqD9/qAMu2GpghP3ZCIiZx9ROQNLIyKkYsLCubGv14o/fzKj
UTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNI
ADBFAiEAlIW1YKcv7ikuOXx7PsVAU0vJ3kaq946DyWiYROt38YECIBgKn9xePZ5w
SeOoLLGbVCBDmqvQdEnKj1u6KtppihCS
-----END CERTIFICATE-----
""";
    internal const string lI2 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQagAwIBAgICAKUwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABFIxxigtO7TVyNM6kRFHajqf
3w1Bus71vH9qDofJ5PqDda9mc9CP5WyZsRZGDgf8UHrilVFkTPFyUAk8XKPUrG+j
TTBLMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBYGA1UdEQQPMA2CC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUC
ICID13jiUzmHfTYBsxB96erYWKJfs4Rq7uMn2vKrSs8KAiEAgUNLwjChigNE8/v4
NHNCrr98MsYEkg8SWQ1fGithw1w=
-----END CERTIFICATE-----
""";
    internal const string rPlain = """
-----BEGIN CERTIFICATE-----
MIIBPDCB46ADAgECAgIApjAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFTETMBEGA1UEAwwK
Um9vdCBQbGFpbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABNi9CojNW0RqTDWy
Ajn8Y4Aw2XZZbWq02T82cQiTp8qcT8UxysFTy9Lqa1WIWfrLWEDHS5HfvRrbR2XJ
62COjo2jIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoGCCqG
SM49BAMCA0gAMEUCIDvmCLSLwbMENysYjjt9bAuzsL7JLO6jqw6fleLNACIxAiEA
hpXYyJgJFhlNtc0eRw0iSbsNr64PJA1Cu5Ui+4GgApU=
-----END CERTIFICATE-----
""";
    internal const string iP = """
-----BEGIN CERTIFICATE-----
MIIBVzCB/aADAgECAgIApzAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEjEQMA4GA1UEAwwH
SW50ZXIgUDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABEnW8ZNsO5LRLZC/bDSw
Agh+4jw05Dy5Q3RVTucHyizeu4177yM4j+xEeufHfC/n459WEscHzMFbOCJscIxe
5n6jQDA+MA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMBsGA1UdHgEB
/wQRMA+hDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDSQAwRgIhAJNHU8t1wQ3S
Vf8KH5JkpS73Q9hpoXUeN3N9XOImugiqAiEA5E2dTF8IMX1jFnZ2vQFE6AUK3o0L
+0EwaZjA3Ljzoe8=
-----END CERTIFICATE-----
""";
    internal const string lI3 = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQSgAwIBAgICAKgwCgYIKoZIzj0EAwIwEjEQMA4GA1UEAwwHSW50ZXIg
UDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASobYjReq4RkDFfEyNFoibpKn//
9W2R/o3y8gedts1U7BAtCdCiBypKYVFERhxodXfk3EjsSkfwB0tUwI/3u37Qo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggthLm90aGVyLm9yZzAKBggqhkjOPQQDAgNHADBEAiAu
krfwX7Vbxa0hy4mvyjUCzSSG+bAAdz02YzFbm6AF9AIgGqCkSts7EWdZkeU30c9Y
C6DehcBqRoF74XnNJCHApIE=
-----END CERTIFICATE-----
""";
    internal const string iName = """
-----BEGIN CERTIFICATE-----
MIIBQDCB5qADAgECAgIAqTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD2lu
dGVyLm90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABLJF577OdN1P
vp2UzD1R++HenI+GiLzZTevs4g5XqdTOvXbqmWPjh177Rl5KKg4ghT+bCt3IGeUg
EdQdrY5CkYCjIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoG
CCqGSM49BAMCA0kAMEYCIQDdC1fIz8DdBDxUH455OkRkmEPBgHk/J1/MuCzLKKNO
CQIhAOes9ps6fpYXCrdG+MGMUfWJeFBHsYQ1sap8XbvNKo7z
-----END CERTIFICATE-----
""";
    internal const string lI4 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCARCgAwIBAgICAKowCgYIKoZIzj0EAwIwGjEYMBYGA1UEAwwPaW50ZXIu
b3RoZXIub3JnMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsG
A1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABClS3qzTUTSoOLAt
2HilLQXiD72DiRRaoHv4IGT4R/lAy0wpkjYN7Trh+Mc1zejdt4NUpMol63594DlO
+CC8JZSjUTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQM
MAoGCCsGAQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjO
PQQDAgNHADBEAiBorOM2OPTUftERjbppuBekR2egHjleGo0phO91Asa5GQIgZgbM
HzWD9A8UaZjDRA1kwNAqUPLySAfIc5SIcag0I54=
-----END CERTIFICATE-----
""";
    internal const string iDir = """
-----BEGIN CERTIFICATE-----
MIIBUjCB+aADAgECAgIAqzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMC0xCzAJBgNVBAYTAlVT
MQ4wDAYDVQQKDAVPdGhlcjEOMAwGA1UEAwwFSW50ZXIwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAATzQ1Nf3gGSqs+pRG8b9+Eko4u6YZ+yMrY4TO0BBrdhZHLtoaFd
V7I5O5ZurnYLPgGGAjcINt5ilOinlQVGwvkzoyMwITAPBgNVHRMBAf8EBTADAQH/
MA4GA1UdDwEB/wQEAwIBBjAKBggqhkjOPQQDAgNIADBFAiA6SMcRRS0w70GKPdPu
h/zC8bvd9oHPD2wY70FiVY2niAIhAP+vVUrGN9v4E8rO/+vX6U+Gu41f303717fu
m+ZH/qjN
-----END CERTIFICATE-----
""";
    internal const string lI5 = """
-----BEGIN CERTIFICATE-----
MIIBfTCCASOgAwIBAgICAKwwCgYIKoZIzj0EAwIwLTELMAkGA1UEBhMCVVMxDjAM
BgNVBAoMBU90aGVyMQ4wDAYDVQQDDAVJbnRlcjAeFw0yNjAxMDEwMDAwMDBaFw0z
NjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYD
VQQDDARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEDTbcTE7b0VJRl2gL
/G83sgeDOIG3/ZmQinXT2yNSyBgvtPNj/YGhmmjy8I9oB7/gdfbWwKRU56YePOrJ
s51ztqM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAww
CgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhAJEVG5U90fDoVwgier4x+8cb
HvQuGZSe1qlSduImODQaAiBNp69SCfm248euChE6RS/Tam7skXPJqkyb9zzhqEGU
Wg==
-----END CERTIFICATE-----
""";
    internal const string lDirSan1 = """
-----BEGIN CERTIFICATE-----
MIIBmTCCAUCgAwIBAgICAK0wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABNE1+EYBQ2DuQJVDIBGx+7Mksvl8/+GyCQjUf41FpvA/OLpnzpAo
n74+BHQL9xGNMINzq+qDZLIEyRxTMeg+4H+jbDBqMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMDUGA1UdEQQuMCykKjAo
MQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgGA1UEAwwBeDAKBggqhkjO
PQQDAgNHADBEAiAZ2srDBMyTCxfxFTqeqKlHbjCIxglj7se1JSmImswF/wIgKDLD
1AuBsDqAVZcKL4TcJwGw+UFxdYkjRdhlMdZG2/w=
-----END CERTIFICATE-----
""";
    internal const string lDirSan2 = """
-----BEGIN CERTIFICATE-----
MIIBjjCCATWgAwIBAgICAK4wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABH4gUOnwA2HFSjHQ8mUMiZ59PPF3gRsspep58yAvfiOCRZLZB0py
NoYGW1MirLtFteKSWUfMwf+nLXXAXRbk/oajYTBfMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMCoGA1UdEQQjMCGkHzAd
MQswCQYDVQQGEwJVUzEOMAwGA1UECgwFT3RoZXIwCgYIKoZIzj0EAwIDRwAwRAIf
HlhFukyhZQ8LTIY9CIpTiP/JnW3tJR/yNj6ecKI+lwIhAORRVhPJU9kyAWPUiTT6
N8s+UqWAxotoxWfpRbpkK3Zd
-----END CERTIFICATE-----
""";
    internal const string rDirEx = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARWgAwIBAgICAK8wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgRGlyRXgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQ8eJM+DKjpZEdy
JBVenMV4JW2jn4EoTRMoStEC5iSpHmufznao4+xXt9iioaQmbnAcGd0GFpuZn4dY
GW6wyy+so1UwUzAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAwBgNV
HR4BAf8EJjAkoSIwIKQeMBwxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMAoG
CCqGSM49BAMCA0gAMEUCIQDqZXE40/X1V8MerY7ZH5K4OhmfUGMMiDppmWvFf+3T
0AIgczpkV+Bz0ZWT4xV+hqwWyLrVDZhVOmJ6QAVsOB9ykn4=
-----END CERTIFICATE-----
""";
    internal const string lDirEx1 = """
-----BEGIN CERTIFICATE-----
MIIBgDCCASagAwIBAgICALAwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASlRwULxndbPh/KlsI5MluC
5OmXT1DGrVM0J5WacakBdObX8rT8jWiNawRbCb/3WYm38FWWz8bvlZTffWTnmrTZ
o2wwajAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATA1BgNVHREELjAspCowKDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFj
bWUxCjAIBgNVBAMMAXgwCgYIKoZIzj0EAwIDSAAwRQIhAI/5/frCc4liK0+OZsw6
OD0T9cxnHi+Dr2KXqKAT9DskAiBVdoztGyq8VFzTClJRpqFy0I/pwPTGjN4pt+dB
4En9pQ==
-----END CERTIFICATE-----
""";
    internal const string lDirEx2 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQugAwIBAgICALEwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYT
AlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYDVQQDDARsZWFmMFkwEwYHKoZIzj0CAQYI
KoZIzj0DAQcDQgAEHeTMXIq/QBKAmMpl8eya7GJy4LHWkmUVgqQZAoXuUKFpeJaa
56b6bIatfzrOg19uqJ2IGRbvDatSNqOgb60QdaM1MDMwDAYDVR0TAQH/BAIwADAO
BgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwID
SQAwRgIhALvOxLfO6XNRAqV7S1q6GB9iXDYXWPKttfgPnOFLl7QIAiEApPMrvFrG
o2p91gQ6CKjLIHSGXrNsPqDtBL++J5cGj8A=
-----END CERTIFICATE-----
""";
    internal const string lDirEx3 = """
-----BEGIN CERTIFICATE-----
MIIBkzCCATigAwIBAgICALIwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBE
aXJFeDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCwxCzAJBgNVBAYT
AlVTMQ4wDAYDVQQKDAVPdGhlcjENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEG
CCqGSM49AwEHA0IABBu+OQTuoMBtZI/ji8BDcKmZXSBvPoXzwpqKaValg4+tGuqo
oZWpr1mkTxiJ4G+BcY21vM/rPwTlDiUd/UUIvKSjYTBfMAwGA1UdEwEB/wQCMAAw
DgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMCoGA1UdEQQjMCGk
HzAdMQswCQYDVQQGEwJVUzEOMAwGA1UECgwFT3RoZXIwCgYIKoZIzj0EAwIDSQAw
RgIhAPs7XK+N1gAnSV8Pvqd5n8J+DMzdmr72qHBN8/rWauvdAiEA+a1sTmzTlGub
G1c5PJhKcwjwDbsotUldsjboS4jt/k8=
-----END CERTIFICATE-----
""";
    internal const string rMulti = """
-----BEGIN CERTIFICATE-----
MIIBbTCCAROgAwIBAgICALMwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgTXVsdGkwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATha3FdUmZES9NX
TtEd/Kv+xY+ria/xCdXHmGnoFJ7UEHEBEFQq1mrSkZYYOAkUbDGiXG1nVO5Ova3R
IjUMLSujo1MwUTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAuBgNV
HR4BAf8EJDAioCAwHqQcMBoxGDALBgNVBAoMBEFjbWUwCQYDVQQGEwJVUzAKBggq
hkjOPQQDAgNIADBFAiEAlhzu/t9w7of85J/kjQDusruhbz/odxoILbHyxf1PCpwC
IGmwzqboNyb+2azC5kJWv+s2GxHBZsbImP0skn8sxxCq
-----END CERTIFICATE-----
""";
    internal const string lMulti1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgICALQwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCkxGDAJBgNVBAYT
AlVTMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABL4a7axqa10BHMSooCwha3kAnOO48DNXuif4XVW4UW3iyahSqJUl
LTL+xdA3kVem2Pne8JmPQvzh6CpQFqrWK7ijNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0gA
MEUCIG0Wc2K/psOo7MyfcmeyYoq8hw+s+eJfoKmjRnY7PIoqAiEA9J7trw/cjXZK
KQiZn7wCSmtvsjval4bwhe2+K2X1lBA=
-----END CERTIFICATE-----
""";
    internal const string lMulti2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICALUwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBN
dWx0aTAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMCoxGTAJBgNVBAYT
AlVTMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAARcVip7QtfR9vq854FAVMm/9iSTr5PeEvkk2YLGYQwMfYn9AY7j
Sl9VPU/hi9wr/mHGkqzkyUtCao6lX15/HgAgozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiB4iv31d7APbem2VYmz7dPgXacYGFwzdhy7jrzgqXXRjAIhAN/wz3GuETZ6
uzWjESrvlN/GdLq+Jto0Uy4yLNpS/hqz
-----END CERTIFICATE-----
""";
    internal const string lUri6 = """
-----BEGIN CERTIFICATE-----
MIIBcjCCARegAwIBAgICALYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjkYezs6sZ85Ymmuhf48/KQlC
qEX/+yMJw82IfZEgZDLvhaj/exD287hSx1IQy5/RzHeEkrr5hNNDWdoajGwVa6Nf
MF0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwKAYDVR0RBCEwH4YdaHR0cHM6Ly9ldmlsLmNvbT8uZXhhbXBsZS5jb20w
CgYIKoZIzj0EAwIDSQAwRgIhANBxuDvVjSKsAGjDMkXR0HqVVZlU9JeM/3COgNPN
z7f3AiEAmaCvK2kSH6xVriscrnrQe2cCRYfB9rxDI21Xhnq0lUE=
-----END CERTIFICATE-----
""";
    internal const string lUri7 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQqgAwIBAgICALcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEU+rMyS/i/7MuWuTD7zyTeotF
FSpNXW2vkpCY9wDiwyZyEPLSB/21Tk7cJfd8ZyAKrZqbyi2Gi/LzGgf80w80jaNS
MFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGwYDVR0RBBQwEoYQaHR0cHM6Ly9ldmlsLmNvbTAKBggqhkjOPQQDAgNH
ADBEAiAqENNnvWg3TqAwuVb2JZnLCtwjgp227X0FYvcDSeTNjQIgJFVz2T+APXQa
enIONncmckLDP2i598CP3k/M4/qSGrc=
-----END CERTIFICATE-----
""";
    internal const string lUri8 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARKgAwIBAgICALgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0TkaMGtWg61BiD9c88fBc++y
fIqa9hZUSxIFcO/6VSLXWqW7F9nzPC4Rskt7rIZAYEdxtzgrlopN6UTfEAK/paNa
MFgwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIwYDVR0RBBwwGoYYaHR0cHM6Ly91QGEuZXhhbXBsZS5jb20vMAoGCCqG
SM49BAMCA0gAMEUCIEgvQQTo2aAEJonbLuDdgmmtUBE33jFt4zwviaXlCet6AiEA
lY0AeosUSA2UQS5ZwRArtLJzPCnBeyrH6NUtIZnrXHg=
-----END CERTIFICATE-----
""";
    internal const string lUri9 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARGgAwIBAgICALkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEhR8mh3TcHYZidXVCPV2UYJ9c
TR0xC0h9tpBLt0vcBzm7rQY/SAmH83JmIqgLyTV8VOCj+VgKUu5G5YpB0d4jr6NZ
MFcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIgYDVR0RBBswGYYXaHR0cHM6Ly9hLmV4YW1wbGUuY29tP3gwCgYIKoZI
zj0EAwIDSQAwRgIhAPVnp0lFYXFQ74VwVsQ0hhn8urz7tCcNHN8LAn8yiZHzAiEA
6yqX4KhToyv4K7O1pMxyHnbDgChHfvRdE09Mm6nixgg=
-----END CERTIFICATE-----
""";
    internal const string lUri10 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQigAwIBAgICALowCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEuBgXRRZslo/lkCNlDsOF8R4q
U5yy8E6UhjgmFaLcdKqR8fQFIyFyfsfOSr4FSPEPNc+3Qlrg0Quml//hNOu056NQ
ME4wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGQYDVR0RBBIwEIYOaHR0cHM6Ly9bOjoxXS8wCgYIKoZIzj0EAwIDSQAw
RgIhAO+EYojZbKtDlM5zb9EY6g1AqvFTjF4HYnZXe74buD5+AiEAg1LaH5tKLyg8
C7+hhv7Wj68sMY8FSsrXLzrpxPkwHJU=
-----END CERTIFICATE-----
""";
    internal const string lUri11 = """
-----BEGIN CERTIFICATE-----
MIIBcTCCARigAwIBAgICALswCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEI0yoNepaQE1ZxhHMToI+70Mb
iuK+m6kln9Ahj4xbxro4L69/rpmt5vMd8TJb92jeBLh1QMmDJ/BXgy6aiyZUcaNg
MF4wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwKQYDVR0RBCIwIIYeaHR0cHM6Ly9hLmV4YW1wbGUuY29tOjg0NDMveD95
MAoGCCqGSM49BAMCA0cAMEQCIFEU/Z6RKdtzMZ4my+5FqhzCMpktTxijrsoKcGSD
wk3hAiA7iaTOXM5Ap6QDHxYDN1YjpvGxW2NjcTke9C3ZCufL2Q==
-----END CERTIFICATE-----
""";
    internal const string rExMail = """
-----BEGIN CERTIFICATE-----
MIIBczCCARigAwIBAgICALwwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IEV4TWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABGiNKRuXOG56
csnDZgQDd+MG08n8RKeWrv5xZ2+R2nzSOyF9O8uB8V8AUxKmBZOizu618vUk27bd
hw5ccxQgyn2jVjBUMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDEG
A1UdHgEB/wQnMCWhIzAKgQguYmFkLm9yZzAJhgdiYWQub3JnMAqHCMCoAAD//wAA
MAoGCCqGSM49BAMCA0kAMEYCIQCgCmH19p5SverKBsYNAprQgIbEIVrzNyR/bA4R
CWvHqAIhANifxNkgTrwk9Fnei99hElnrcMpu3Ha572LVt/sb3xpW
-----END CERTIFICATE-----
""";
    internal const string lExM1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICAL0wCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEhxnmaLxOjX01HGJBxk7V
Xjf2McoRjFwxWRFudrniDEnX3hl7t15baMbPBKXmYryBJN/wPYVhaLhKo/4wfD9/
86NNMEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwFgYDVR0RBA8wDYELYUB4LmJhZC5vcmcwCgYIKoZIzj0EAwIDSAAw
RQIhAMtMTJAd73qJTthbpqIYr2u20XltQDqT1GXEV2zpb4ebAiBWk5d/KCZOCc72
8nxFd81QbcWl+CyUxyOq/HU9SMAsoA==
-----END CERTIFICATE-----
""";
    internal const string lExM2 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ6gAwIBAgICAL4wCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEvOs9GutqaSb5tCBcQ8NK
Fkbtxs9qSaXkxIWErPj1VzMuLnobPrEbDy2SIOrb4D6TiiXru2Mid71GOYMwFKb8
H6NTMFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHAYDVR0RBBUwE4YRaHR0cHM6Ly9iYWQub3JnL3gwCgYIKoZIzj0E
AwIDSAAwRQIgP4/KRYsxNsxhpDe81ws/TYAlvzyW5QOxZYilNdjBCl8CIQCzK7+s
ZEqv52VDm4sCH+bvyy2n/YZP2NltfBNgVgupFA==
-----END CERTIFICATE-----
""";
    internal const string lExM3 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAL8wCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEM9HOUC8yBwk79hXGOXkI
QBjxNV1nyCHvD453jrYIDnb5N50oNvbRit3QGVP5jPVo9F2/ZV2xbe4fPLtbxWmO
faNGMEQwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwDwYDVR0RBAgwBocEwKgBATAKBggqhkjOPQQDAgNIADBFAiAicwDX
JDqdiucMGAI0EEzJoQOoQv3saE4DWw2r1zas8QIhALCMcRMp9VcGg4XOUJH0Ywjz
jEefwXwKFBYgb4RJUdoU
-----END CERTIFICATE-----
""";
    internal const string lExM5 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ+gAwIBAgICAMAwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEwP6GQqp28U2m0eg4Bm4n
v9GDJ6mTB2cZH9u4CT/6twDnwaVOj5l4gD0eOfBUcBuIh+OzWkssEg3VLadTsrLB
t6NUMFIwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHQYDVR0RBBYwFIYSaHR0cHM6Ly94QGJhZC5vcmcvMAoGCCqGSM49
BAMCA0cAMEQCIBq3B5L4znfN3Xpa50TmkBUOXS+YapaO3c5I+mlUFdawAiAnSwHV
3ZfDsVmGOuSHOfKpH01uU/hFE3ViNMuS1PKAUg==
-----END CERTIFICATE-----
""";
    internal const string lExM6 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCAQ6gAwIBAgICAMEwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfmU2S9tnNc+8lGzgKsLN
16hPIH+ReeWjXhiOTOd4n8/FhW01UDe7TZZU8PkUIwVPFFKBhEha5y/P9HgMZCME
LKNTMFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwHAYDVR0RBBUwE4YRaHR0cHM6Ly9iYWQub3JnP3EwCgYIKoZIzj0E
AwIDSQAwRgIhAOuAUbQkFww9YwU7SEEI0PXsphdM2jKGzVxcPYA+x/oqAiEA2uZM
++ACQ+ZyYwAdDwn3utH2XO3wBGlcCftSaS54pME=
-----END CERTIFICATE-----
""";
    internal const string lExM4 = """
-----BEGIN CERTIFICATE-----
MIIBezCCASCgAwIBAgICAMIwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBF
eE1haWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEpW3Rv2sjLh0jrvsnN3iH
Ji7S8P9gQXZ96ps/MRjZeiqxPeY4vYrxWNU3IG27HQZyD7HIsu/ki3kkBfA8x3V8
YaNlMGMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwLgYDVR0RBCcwJYEKYUBnb29kLm9yZ4YRaHR0cHM6Ly9nb29kLm9y
Zy+HBAoAAAEwCgYIKoZIzj0EAwIDSQAwRgIhANZWVmwUFbLVnhbsgXsaWcOJOESb
J75lZn9ZQfEt6stvAiEA670fb4vTBdJZafM8eFjzqCgl2368OOJ2JNmT/zMxLl0=
-----END CERTIFICATE-----
""";
    internal const string rMin = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAMMwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1pbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABEwpLA7dO2YGUj8fYOdP
7hRdjwDAU+dHO5epz1ygO/w3HbtVUhzcO+DkbFv2n8TN7uHTJiF7/cLB6fBUEKbE
3kKjRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYABATAKBggqhkjOPQQDAgNIADBFAiA2GFC4
ZohssmvhTLfbxtWm2StUDBKLEsSxoi1Mf/tp3wIhAOhG4pyjODsHHP3Z+Y3paMfu
fvI4R/AKHydOVY2YBDL8
-----END CERTIFICATE-----
""";
    internal const string lM1 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQWgAwIBAgICAMUwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdQDuhtcPBqeYhUUYEwA+1PP0
nBN7tLu5xl60B7/6uGaX1LC5KjYBlE9EHs5FubbGCzHRr8nDXoijihRmS45e66NN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSQAwRgIh
AP7MaeWepdjty/5VdQe7P+SOQu9fMwCUt/+de9DkjLR8AiEA9730dQFm6ssOCt2H
6NFFXijuS8B1WaSySaFk2qqgtkg=
-----END CERTIFICATE-----
""";
    internal const string rMax = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAMQwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1heDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABJd/DoqRi3y/xpo71Egp
LhT1mcdrhVqQumwrA6vL/JoJYLRvwRMIRjUkRUWFqszVCQOiyGRXsk1pPwQoNbqU
UASjRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYEBBTAKBggqhkjOPQQDAgNHADBEAiB/UzG9
G91ZR0lsumK08ByDXZNpWW+DNvH663B4scxWnQIgCBBk2n8tn4Md6idwEtIZ09zf
IBq7Em8D9jo+or7u9nY=
-----END CERTIFICATE-----
""";
    internal const string lM2 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQWgAwIBAgICAMYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEGEUhmS/OtM1lyta9ZzIPTyl1
yx7imgKNHsxRQl5No+pVfxL8NUatAkosVm9MlGU0uXgCCD6LXz1nutyF5a5o8KNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSAAwRQIg
WXpqgLf3qMzoj1nllhOMhnMB8aqrpvx6hBw73nT4RNICIQCVusgPZ5/eggqlWCWX
qNKZR+vqp81TqzEGr6os6ffyBA==
-----END CERTIFICATE-----
""";
    internal const string lM3 = """
-----BEGIN CERTIFICATE-----
MIIBWDCB/qADAgECAgIAxzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IE1p
bjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARkYbD5HxsyZ3eOa3ejNP7cHh3i
HcXlNootPj+bxY1yNQl3+XNMIwvj3AJrBzUYzw3RflFjyrlFtYGYRtay+bBvo0Yw
RDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0kAMEYCIQCWix3vrzJ3
stneJcfrzC40T90424YoBLPF3d8eRO4svwIhAL7TUwg3M0mghL8dQwYDClzlIkYJ
KzEa6/IYSEfcPQPv
-----END CERTIFICATE-----
""";
    internal const string lMail5 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAMgwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBN
YWlsMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABNOkEVpLDK0/qlu1D/e3hJ6M
nJsqyjWFfhnQueP03t5IUwzXVGOP0Kwxa6cOo4JqIL4UWM5lrIJDIFWI6WmpFkWj
SDBGMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBEGA1UdEQQKMAiBBm5vYm9keTAKBggqhkjOPQQDAgNHADBEAiB6vhTe
GVLLVKvCOmKvljvtdycG45t7Svq3ZXItywncZwIgerO/+X8NE33c73Bab6qrMVaw
jpBbdqWIPvQLrtPTkv4=
-----END CERTIFICATE-----
""";
    internal const string lMail6 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQCgAwIBAgICAMkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEGGpGfIyZXfvmXiZdDU4XSbfU
lQ++FZlEGVTKPWR9GGKoWd4ryMabZFueR3R/A9FEGO3A/OV2qW5qZVPU50l256NI
MEYwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEQYDVR0RBAowCIEGbm9ib2R5MAoGCCqGSM49BAMCA0gAMEUCICmhTLY0
r/OVw04RGU7YYs5dUd+SV4zjAbCSCmForIH9AiEA9si+J+3ZdZurD9UN2ZNVGSJJ
Cm5BoBoZQ6aY1+Mr7I8=
-----END CERTIFICATE-----
""";
    internal const string rOther = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQOgAwIBAgICAMowCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgT3RoZXIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS4vN5xUdZIBiYq
0sjFS/u9nwbNOneXMWgB2PTlp7Epn8IaXFHTA2oaipMxMOhI0r/9DoFDgk0xnWe8
0MmnkN4fo0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNV
HR4BAf8EFDASoBAwDqAMBgMqAwSgBQwDZm9vMAoGCCqGSM49BAMCA0cAMEQCIAfp
yelaAjNikfhO/FGLTfklblV8UMfl3SjvkV4AKeh+AiB15T9jTwJer+7uVzuIBLUI
fK9HC0c6NTqC/uMVLLwP6w==
-----END CERTIFICATE-----
""";
    internal const string lO1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICAMswCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQbZVBmSY475n2Mmpkk3alg
hqZ4QgTCSsMlCDnSL4lrI+K9PqcvELNSPr0HhLKnKJIhABw4dSEWboNme8LUPOL8
o04wTDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAXBgNVHREEEDAOoAwGAyoDBKAFDANmb28wCgYIKoZIzj0EAwIDSAAw
RQIgTxCCCTvM4cnA3g+iuagHvYTVPuUwOfnEDA+cmjalVtMCIQCdHStgBtyJLqsv
I41GYeEqPPAFJPUeZH3HOSJvXEejww==
-----END CERTIFICATE-----
""";
    internal const string lO2 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQGgAwIBAgICAMwwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQIO4WMVQ75z9dzjjlGqcqf
x5h/37Yn/VRABsvvfz/GT7zON+oQm76Xrk1Jg0e2NdoPAfSTOILv8SpzVlXUaw3w
o0cwRTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAQBgNVHREECTAHggV4Lm9yZzAKBggqhkjOPQQDAgNJADBGAiEAxJsF
QrPU+yG9RSQUI8Jmi2ieXSnJqH+LuoPy8w1n/9ACIQCBBV5bSNiD6XHSdLu6ynOp
+SCmaPZjb0xsX6WQJNJe6w==
-----END CERTIFICATE-----
""";
    internal const string rRid = """
-----BEGIN CERTIFICATE-----
MIIBTTCB9aADAgECAgIAzTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgUklEMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEePu1N0ovkrIk0WVbsO92
ObPBOy1zVvaoDNpPOSP2zTfXqtSC+J3MQfO8L+qCRslaYqRWHS6c3/Tbs4rKyVoT
n6M5MDcwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwFAYDVR0eAQH/
BAowCKAGMASIAioDMAoGCCqGSM49BAMCA0cAMEQCIG87D3XCSlBEq3RQy/1nwCBp
K3QM7HWKgdfvIG20l5puAiA2yY3QUIKyAxaT0NJMUnzom4aJVrC1d3PdFYL+iJpT
nQ==
-----END CERTIFICATE-----
""";
    internal const string lO3 = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/KADAgECAgIAzjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASm3Y1Z7Dxj5vKVzPKIwMApSmCu
bGtZy3iRffZZXy6GkMRFslxOUfQDGzMEM1ZnNaYaqmGxJt5dlNev2mWAc8TDo0Qw
QjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATANBgNVHREEBjAEiAIqAzAKBggqhkjOPQQDAgNJADBGAiEAwYoE0kGh00oG
mcpVO/9nvRIIyiACSQTKdBbovD6uDHQCIQCK1SYqXA0KBO2bCI9VHtCBJbOgpAVe
r+q3MLVXlO9LDw==
-----END CERTIFICATE-----
""";
}
