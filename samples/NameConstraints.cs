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
MIIBVTCB/aADAgECAgFkMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBETlMwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASNKyJba/XM7Bu5kcBFlEcE
I6q9ikQXN5CB+0dTg+zohoH0YYRvcIP9Lxam47s31gq9DrzGOcMVK+3jhKZhqz4a
o0IwQDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAdBgNVHR4BAf8E
EzARoA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAwRAIgZxLIcX3efGyh
pBhR2r9OR4QC5wcIwefgCgTrszHEiqUCIAztLaatdyxkzlTqpbig5H7ZLBGEMxwS
xV/VwrmvRZrN
-----END CERTIFICATE-----
""";
    internal const string lDns1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgIBZTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQtHOrEYWWYwKNPr+vAHQmKjM6q
Z5JcynaR6EunDO6kLPYLYJp4hC3oYJnmrLYhEyEl5LmQjgYnSjRX21Bf4pF5o1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSAAw
RQIhAM0dcs+MZ0Hf/Njx6OWUH0NU2ou1YLduEOpvcPHb9DA2AiBbHjP1GprduHDb
kFw53x9vTwGwLjMpSky/sqWmdko38g==
-----END CERTIFICATE-----
""";
    internal const string lDns2 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgIBZjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARFIppNYZdZQ2QTSaJYzaGvGI4F
nEC3/E44nmcZh7TQRG9Pzlfvzxw25qp4//+RuTAvQ6AII4tqqmzX8PWJpRqEo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiA9
SQVXifGOAGIkAh1eh0fZmZN2aIuU4ownaO0v3JpwiAIhAJkQrH/LZ1HxiB8szjVp
IgiJeGsu1YKWUA0QUcm29Bxm
-----END CERTIFICATE-----
""";
    internal const string lDns3 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBZzAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT5uNz+HHeq91hBi7DByKEA/z6l
wG0ncLXDM3gryRD9D1ZLsSysSHTAaRvoiLycnYbzxLZCz2YcC18f+hq0BIHYo1Aw
TjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAZBgNVHREEEjAQgg5iYWRleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBF
AiEAl/UkigofGDsuMuYUxXMBvArp9jNQTfI8hBSR2d3CF4MCIAU1RYz4s2Dx3sMO
vbtsAw4C+0gJMJf3hmgYvyHN3rri
-----END CERTIFICATE-----
""";
    internal const string lDns4 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQKgAwIBAgIBaDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATBiJx0JV6LwM4/EFXzutyfgjl3
wQ+U3cc7VYj9KYG1W5TUi52NHONw2zKJ6n2xdhfYTwZpBZ5b4D2ZgsbEufDco0sw
STAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAUBgNVHREEDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDSAAwRQIgN2qi
thp4dJ0CmS5b4p6FXTf2qRC5ccPHENztCCv1YuwCIQDTbvdEYoMjBKA0HsDj2fYa
xEdyPSMcFug2OTK0gsfIcw==
-----END CERTIFICATE-----
""";
    internal const string lDns5 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQigAwIBAgIBaTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASYFXCRoFwDRFpkG3ia68I1lETN
1Gvcp5w7o82Ko/QA7Maj7Sdc0iOavMgQviG3CxsRFv7VtcM2T3AW1dD/AZ33o1Ew
TzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAaBgNVHREEEzARgg9XV1cuRVhBTVBMRS5DT00wCgYIKoZIzj0EAwIDSQAw
RgIhAKf0J+D/x8kbThEVXKebPjXpDsl6IinfC2B/6paE9W0cAiEA3ZMJmoUKLzoq
a+T8AgDBq3hO5p807OtC78pGIU74IsU=
-----END CERTIFICATE-----
""";
    internal const string lDnsTwo = """
-----BEGIN CERTIFICATE-----
MIIBbTCCAROgAwIBAgIBajAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQlJathBmwNBOGe4NJPMyHDyDZf
9jx9Q5aY8hjxpZMZiQaM48SXMt69yKmC4750d5ZPWv5bHYm6mjz0z1I0ij3co1ww
WjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAlBgNVHREEHjAcgg93d3cuZXhhbXBsZS5jb22CCW90aGVyLm9yZzAKBggq
hkjOPQQDAgNIADBFAiEA9D2oOmnSMiJmUR5T4MDX748gHt8C7dOnn7PW9Jkbn7cC
IGsvxp/AQsEjizaH/db0+qKDAhipUfwQaqsVZP7HU9VE
-----END CERTIFICATE-----
""";
    internal const string lDnsIp = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/aADAgECAgFrMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRE5T
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABBQWQ+MOK3HKpuGfjms0EPlQqpHa
d5Bm+27k/jCdHSgrRyXFEkVh4gjeaKV/MQDgL/XP6QhE7aXVcz1dDa/Ya4qjRjBE
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMA8GA1UdEQQIMAaHBAoAAAEwCgYIKoZIzj0EAwIDSAAwRQIgHVzTYrcjcrZ+
MmCL0RFuBKMNgGZgQN2IYg8QASiNrQcCIQDYovY4eZliCvcpifSFXfN33ieeXyHR
/P3DfMNcMaBC2Q==
-----END CERTIFICATE-----
""";
    internal const string rDot = """
-----BEGIN CERTIFICATE-----
MIIBWDCB/qADAgECAgFsMAoGCCqGSM49BAMCMBMxETAPBgNVBAMMCFJvb3QgRG90
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEzERMA8GA1UEAwwIUm9v
dCBEb3QwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARkpXrT+gvA9Yrk2fZDjk9A
yJPFnKLc9rwRNIDel0I/lOPMVXnFwJYIDxD7btSTPl7kD2DV+DTnglJulZPMtT+C
o0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNVHR4BAf8E
FDASoBAwDoIMLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYCIQD+OcILBBFl
tFNsqtGy/Up08B/UG1T8/DAcN9Lmx5td9AIhAMJW/0OsTcsUoCv2xnqfgcgWc/3p
CZes6c1jn3BP5ZBW
-----END CERTIFICATE-----
""";
    internal const string lDot1 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgIBbTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASN1rBA092jmp7UpMpMx5fznLjw
FusVi+Dp9ZZ96CXYiRoJMn14jhjk5Shky7V+PfrpxBKgJatDTYCxDBCZuMMAo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNIADBFAiEA
y7dp+3G4H4VlFSlZ+OghxjW9KYohKNdUzphAqe2NYiICIHpUp5gZTbIkrwMZBS4g
x0EmnGku6CpcVuA8v5al2yzR
-----END CERTIFICATE-----
""";
    internal const string lDot2 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQagAwIBAgIBbjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERv
dDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATtZr3de3I/rTIPVSEn6Om+WorH
tbDCKXpc8WSOY/gEVVk0XpeqCZHeHwzC+3nYYpKBIvKTqNc0vkZJ7NiuqA/4o08w
TTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAYBgNVHREEETAPgg1hLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUC
IQDPYJEMMDThFt+Yqp5EOsPkJ7LDLcPaFYmtIwJyw8ANDAIgHrXZ0huOjr6IIcvt
Yo1/EslMfa6mHy016OkTiqp6oKE=
-----END CERTIFICATE-----
""";
    internal const string rExcl = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQOgAwIBAgIBbzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEV4Y2wwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQPJBNdLtt9nHPluLVc
J9a4PUPEpeHHxcEswz1DkO9cCl0TaLNOFwC3ZDRCtb2T7Ym7myqRUTPktV5CfFAg
CdLuo0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoRMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0kAMEYCIQCt
sEjMmM3w7C5dDnV9ZwYcXtUpYm7aMMvcSJFyoSDgtwIhAPi9CNTPTQv1nHZ+Vm89
iDM8LZLDYrpFY0ZM+3lhOjAh
-----END CERTIFICATE-----
""";
    internal const string lExcl1 = """
-----BEGIN CERTIFICATE-----
MIIBZTCCAQugAwIBAgIBcDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEtXIgGd5+SmHpAFqTfeEoSoBy
AntMOfYsQpHTBXd89brQ3BKmZnVGgkp7dn+Gw4WNtjQA37hIia1I7GmzREo0ZaNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4IReC5iYWQuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SAAwRQIhALR1Fe37MK0AnqTQDJHOVJPCFD2wcAZCyrm/K0EjNT9BAiA79qwO4RVo
oOdPKIX82ir4Ov/cW7fprT8Il2apXkdpHw==
-----END CERTIFICATE-----
""";
    internal const string lExcl2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgIBcTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE2FdAgih9bYlPOSZR3DoDkcGF
cQP7SV0Cx0anQjOlxypyPNmc4KYp0dxv8ZnXj1Di+cCgJNu4n5XCun3fv0X2+aNS
MFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGwYDVR0RBBQwEoIQZ29vZC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNI
ADBFAiEAyalmplvd9NdSPhJb1Jdj1yhVkmcCjpY/gKpCa1VyBJ0CIGdxVVJOMUVk
d1rApyBV0J9TLVXs+PShc6A6iVDLWLlB
-----END CERTIFICATE-----
""";
    internal const string lExcl3 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgIBcjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEV4
Y2wwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEDR8puRt0uOekSGnCejy9aso8
qFYtoy179m2lAZgO0URNDis/KO/sSfxERr+1O+P6dk4SnRrKSR99b0gL31RZ1qNR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIAkM7FZmR+I4IPRJKtKHFrmno9Elsp/HXmMTNmfgjv3wAiEA29OEBhmlHL5D
eTrpRQzmcF035JJQcrrl8dwOkHfo6IU=
-----END CERTIFICATE-----
""";
    internal const string rBoth = """
-----BEGIN CERTIFICATE-----
MIIBbTCCARSgAwIBAgIBczAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlS
b290IEJvdGgwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAARBl0QVw6OVz9FwFzHK
nXZw1Tg9HKS1PVJuWIo0sXrHAtOR4irJz36v/xwmKSrI/Eyjg3mbUwKfQNbstZUB
PO7Xo1cwVTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAyBgNVHR4B
Af8EKDAmoA8wDYILZXhhbXBsZS5jb22hEzARgg9iYWQuZXhhbXBsZS5jb20wCgYI
KoZIzj0EAwIDRwAwRAIgc5C268RfG15CVmnuiUtiqRk4AW2F/cS83yoP7dvcRg4C
IAcZqv5aD17SO3Uaif2qsHFvtbJcblPAJf4MiPG6V2Uz
-----END CERTIFICATE-----
""";
    internal const string lBoth1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgIBdDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAENHvWovBfbQv2FtfYjk3sA+3z
rYXb1TocGENOKA0pPJUbdm/CAtEvlz58ew0o28/RpmtQ5dC+lXnPkPZmAIpIhqNR
ME8wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGgYDVR0RBBMwEYIPYmFkLmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gA
MEUCIDAvoQT9ntibMNOL8FHAXHc/Qgd7DHOBBwdSos85Cz7/AiEA3qGHJpVrryy9
LHb4T8mYm6Qzlm5eKxAsw/V+K5zbE8A=
-----END CERTIFICATE-----
""";
    internal const string lBoth2 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQOgAwIBAgIBdTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IEJv
dGgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEZ+5qrDBKqajsySWOYs72BXDN
oGzsEAngCsjyEMbdyWYFAF/GEuKembmYYmpMk48Q+07i7DEUMWm3MAe7Ru9rOaNL
MEkwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFAYDVR0RBA0wC4IJb3RoZXIub3JnMAoGCCqGSM49BAMCA0kAMEYCIQDl
vwVZTaF/uIsIjOvKqkjOdGAMIj1nIaYU69lMqKT8UgIhAML/esE5nYo3a6zWookt
ISQKyNHe6WOZAL6215sUeQ1e
-----END CERTIFICATE-----
""";
    internal const string rIp = """
-----BEGIN CERTIFICATE-----
MIIBUTCB+KADAgECAgF2MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjASMRAwDgYDVQQDDAdSb290
IElQMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAExDNvAsCRiGP5niTlDKeK6uiI
mw9vcJeHuSO5y6WuO55X9kYUbyyBxP0pciNVWEzvdRM+yxhKG8+AszQUd14W5qM/
MD0wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwGgYDVR0eAQH/BBAw
DqAMMAqHCAoAAAD/AAAAMAoGCCqGSM49BAMCA0gAMEUCIQDkGOBEH/BnchHLlkrx
+NlgR1ilBRqPDbq2GA6PYFVL/AIgFmLcXD9HyhBdRLymTFOUpmls5VYTuETJXGJz
sh4yfHE=
-----END CERTIFICATE-----
""";
    internal const string lIp1 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/KADAgECAgF3MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjZecWBMtv8zIciGoSUt++//PtkCl
yFVCKELnnE6+jG7wzJ6LH30CGrvx4OyYlHI6lNeG2OzijmC1siEN7tGix6NGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECgECAzAKBggqhkjOPQQDAgNIADBFAiBozRhARiO+6cgf
GLn0ovwoNajy1gNZAG0ywlWcaH/nNQIhAKadbXkongAmRrom/WFs6g6AQPgEekvq
U9vQ2Kdhf97Q
-----END CERTIFICATE-----
""";
    internal const string lIp2 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/KADAgECAgF4MAoGCCqGSM49BAMCMBIxEDAOBgNVBAMMB1Jvb3QgSVAw
HhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARsZWFm
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEzBVvFyeTvL+fwuLR8U0EqOxdb80B
cZg5rPCwZjJMmCs6YKFJQY9uIrZtnxS7LrypU7B6YXPzvOExUUwHn4/Ic6NGMEQw
DAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYBBQUH
AwEwDwYDVR0RBAgwBocECwAAATAKBggqhkjOPQQDAgNIADBFAiEA7eDPAnH/yX1N
k8nB1jm6i978GlPoQfoT+yPuOVKVbLcCIFGDCo8pWIsaaMQ4BBxE6tuI7X9P1+fu
h59SxmUdnBb/
-----END CERTIFICATE-----
""";
    internal const string lIp3 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQigAwIBAgIBeTAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABLnF8vcQYlKcWnFqoxXET+Duh1CK
9ZwEGoTWYRXTaKjqihSdODdmb/BRvSKLokB22LWZMZJwvIm1iQ6JLYCi4nKjUjBQ
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBsGA1UdEQQUMBKHEAAAAAAAAAAAAAAAAAAAAAEwCgYIKoZIzj0EAwIDRwAw
RAIgHYvbPUbEhpK5yfKdIWlmCBDXZHLVHlEAf/gPXhAfbeQCIGUXwEfs9LsQf9Hz
o9Uf0j0XCvoujPnhBzwKHmTlGlNW
-----END CERTIFICATE-----
""";
    internal const string lIp4 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgIBejAKBggqhkjOPQQDAjASMRAwDgYDVQQDDAdSb290IElQ
MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwEbGVh
ZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIbCh2tYe0B7j5umCanjm+dpRpUh
nN0P5N0CkcKKoUBqqiq9qF3qhueN+pHr7Uso/xmd2TBDiuZhrcR9PjqNFJijTjBM
MAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUF
BwMBMBcGA1UdEQQQMA6CDGFueXRoaW5nLm9yZzAKBggqhkjOPQQDAgNIADBFAiBb
R8zryUqePCFWUwuvgcLWeozSrAny9B7fw7S1axVd7wIhAKsqXwofGE9arWTsrB5k
vjPwTlUa3tf3f90OQxPumUkJ
-----END CERTIFICATE-----
""";
    internal const string rMail = """
-----BEGIN CERTIFICATE-----
MIIBVzCB/6ADAgECAgF7MAoGCCqGSM49BAMCMBQxEjAQBgNVBAMMCVJvb3QgTWFp
bDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVJv
b3QgTWFpbDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABNpDRO5Do5oCBipc6xFu
8JPhD/f/KMwshOre2iDw/KtnRfEHtKw5TrfvF2rjhf4HABZ5y6T+2M02fX8Y6Ckd
zcmjQjBAMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMB0GA1UdHgEB
/wQTMBGgDzANgQtleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNHADBEAiAKHKiFNUNr
JLRtma5lSvVYftne2lZUVxT1ImC5ST+WxgIgIoxsY3IyttNjMPN6LlXN6qbmwBUP
PFmjaMP5ImCBLqY=
-----END CERTIFICATE-----
""";
    internal const string lMail1 = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQegAwIBAgIBfDAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEh1V/cGyQAS+6cqN51O2d/gOL
Uh424bUbC02/mV6k6qXZh6HNUlsUvU6p7/7vYKAxqOOIKv5klus0B+SaNN9KxaNP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENYUBleGFtcGxlLmNvbTAKBggqhkjOPQQDAgNHADBE
AiAWrFoiIorLxi9V1eetjQuLLVeotEVRwtoS7szTq/Ns9wIgWUtj2Xd/bQjoV3dU
VXvr9OAmPLeCCFAxNPHvu4sOfic=
-----END CERTIFICATE-----
""";
    internal const string lMail2 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQugAwIBAgIBfTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEKBTpJ4H4UdAuXKMu8vs1CjK1
n46S4UYvbcbu4duDzqla5XQbMDnTomFYb4bkuvtEVYWlH/Wg6n+Z82qkfRneOaNT
MFEwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwHAYDVR0RBBUwE4ERYUBzdWIuZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
SQAwRgIhAOL54mBJjW6AP/DIpGFHWWg5tSSXhU1Ez0SCtNw+hYzXAiEA478lSeVl
MM3qOAP+TzHWtvessuRkSBob+x5yE+aWi6g=
-----END CERTIFICATE-----
""";
    internal const string lMail3 = """
-----BEGIN CERTIFICATE-----
MIIBdjCCARugAwIBAgIBfjAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQ0wCwYDVQQDDARs
ZWFmMRowGAYJKoZIhvcNAQkBFgt4QG90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABM7qh/DnELSETLeVzb0BMaQKoaQ+zcnX1abwZ58/Rfxxt1i1Nk/y
KqFfYvd4A+GD4RNQvp4VUZM9SRGZVjqmZjajRzBFMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMBAGA1UdEQQJMAeCBXgu
b3JnMAoGCCqGSM49BAMCA0kAMEYCIQDHHB044j95XTk+WgVDZdCSlKLbG9hxKati
LfCIR4z2rwIhAImby0Fif2cisDFWAw/buvT8a2eL2SB7MGm3SeJCYEUD
-----END CERTIFICATE-----
""";
    internal const string lMail4 = """
-----BEGIN CERTIFICATE-----
MIIBYTCCAQegAwIBAgIBfzAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IE1h
aWwwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEFcGfVRxe0hK+FH7YVH0tYRtD
2TWFaHA3XRy+YnhTrEFl5Ow2vKcPnBWfRkQuGfQm3/DwQCIiBcig5iIY0KMOkaNP
ME0wDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwGAYDVR0RBBEwD4ENQUBFWEFNUExFLkNPTTAKBggqhkjOPQQDAgNIADBF
AiEAkgBQIyIA2pmNgAQFvwcvrQpYj2ueenTyfgImFrAcNkwCIGuLQDUIDWO9EdN9
pj7ZgaLroIDWRnCsK0sUtDlSuw6d
-----END CERTIFICATE-----
""";
    internal const string rMailDot = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQegAwIBAgICAIAwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBNYWlsRG90MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAERCserUk/
hFdzpqw6dFzRsBw7JvCpAz5N1CfeKfV+Mrykz3lp/ig0jTMpdLBebbunFpRrT9dA
RVVuwTbAeP2hsqNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HgYDVR0eAQH/BBQwEqAQMA6BDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNHADBE
AiBt19rmOKrHMZnyVBvp6b9o6PsfWyqCaE7wihG8qUlm+wIgbVInJB2zS77kY04p
ZY7s9w8vB9io+uJ3MDTKbBXMbVc=
-----END CERTIFICATE-----
""";
    internal const string lMailDot1 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ+gAwIBAgICAIEwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIPR9SKSsTrMhpqdWGtQ
ROmChl5ur4Pme6XNmqAGEmPYW1JbP9sGr0OPsfoJNPuGjeBKGcVAZXFpv+KC82g4
JYyjUzBRMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBwGA1UdEQQVMBOBEWFAc3ViLmV4YW1wbGUuY29tMAoGCCqGSM49
BAMCA0cAMEQCIF2m6JlAajpK4jbatiU6gU47xn5S2KKcpHv5CNKuqbHgAiAkL//O
j/cC+A5z8lWjiMuGBzAuhEcJ0gXkIFrbasN9wg==
-----END CERTIFICATE-----
""";
    internal const string lMailDot2 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQugAwIBAgICAIIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBN
YWlsRG90MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABM0OCWz7JrzlBi6csnLJ
eDRAlUP6sE5e/PwpJOdyBmzXoSgvhTjrqhg7zC4PNwUQgg1zruf/ul2cbNlYpwgj
9kOjTzBNMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMBgGA1UdEQQRMA+BDWFAZXhhbXBsZS5jb20wCgYIKoZIzj0EAwID
RwAwRAIgNIhNJXmNp5/lgdJ945z/vVMT1eYQVYXIvl5Ouh8u7Y0CIGXzKgwdOk4e
T6n9wgskh143TcHc3iN2y1pnKchiuW2J
-----END CERTIFICATE-----
""";
    internal const string rMailAt = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQmgAwIBAgICAIMwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAWMRQwEgYDVQQD
DAtSb290IE1haWxBdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABI16pMRziGIx
0zU0IOiXCuS1ImFd7V3lM66+CuRwJUQImDoDRlM2cvrFu+enMkY9yRhV8COVrJ4V
5NKiJ9zDdzqjRzBFMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCIG
A1UdHgEB/wQYMBagFDASgRBib3NzQGV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cA
MEQCIHCXx4yFkzFhEbK9gb+6Vc/0Jyxmfq02+DT4K6uQOPB6AiBeB1izemDAuhXd
a2l3EOqTke2SBNMkKLqPfeAi5ZhQAQ==
-----END CERTIFICATE-----
""";
    internal const string lMailAt1 = """
-----BEGIN CERTIFICATE-----
MIIBZjCCAQ2gAwIBAgICAIQwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEkUCwpEAkYqD9WjkLqi92
nkx+AKbIE+B3hf1J6IV7aBJ54FYZC0OdUBZueiHrns6ozkjysokCH4L41Z/coG5Z
nKNSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQYm9zc0BFWEFNUExFLmNvbTAKBggqhkjOPQQD
AgNHADBEAiBM2bC11lK0bMs6Vuz9wKrTy3kw8Iyp7nqJSPzXWqz8iQIgHRtPUnKs
ez7hBLvw6z6Blrf3MPsxXzFoDAhNpniVv5o=
-----END CERTIFICATE-----
""";
    internal const string lMailAt2 = """
-----BEGIN CERTIFICATE-----
MIIBZzCCAQ2gAwIBAgICAIUwCgYIKoZIzj0EAwIwFjEUMBIGA1UEAwwLUm9vdCBN
YWlsQXQwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQD
DARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAExwjClP1fIJJZUvPr8WQF
6EeAadRpqHU9KfjuoMYYAOhlwTI+MYPR7FW4wVFkjMZkj3dfMLCWZe8+30EvfUN0
p6NSMFAwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwGwYDVR0RBBQwEoEQQm9zc0BleGFtcGxlLmNvbTAKBggqhkjOPQQD
AgNIADBFAiBWmrbVWF0FNMhMTRnlPa8NEEq+5VhqR+8jS+spJI8snAIhANCBGyZy
ao0/A3ruUARt+vwzz9My3MCF6yp4gb/O+NRs
-----END CERTIFICATE-----
""";
    internal const string rDir = """
-----BEGIN CERTIFICATE-----
MIIBajCCARGgAwIBAgICAIYwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IERpcjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABL+Su1SLh/KNwfzQ41F9
sdjJy3f6wAS598zll8dIdc8WkoiR2EB/O0X0wpfq8Soy/gmUKrz7QNffM7MpzKoK
C8OjVTBTMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMDAGA1UdHgEB
/wQmMCSgIjAgpB4wHDELMAkGA1UEBhMCVVMxDTALBgNVBAoMBEFjbWUwCgYIKoZI
zj0EAwIDRwAwRAIgGz3l+9wWA8gxZyn6OflTRyZb7bZnNHqWDQOR51EthRwCIAaM
1QywleUSzShts27gu8AaM+dR0AGO/bcNWD+9+ys2
-----END CERTIFICATE-----
""";
    internal const string lDir1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQmgAwIBAgICAIcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjArMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTENMAsGA1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqG
SM49AwEHA0IABLj59N5QnrmIeGhmS/8O5LzINGpzOvDyOXum6XDSP7Uvrof66LB9
9Cc3qhmw1JUmzntXI3bl3Fta26tNWX7u1iWjNTAzMAwGA1UdEwEB/wQCMAAwDgYD
VR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0gA
MEUCIBuJ6vPRkt8ONKMp8VewalNlR3di5Rcwz3UzEP7jYfw0AiEAot8IUHz9uFTF
4rWS/cDwTWO7lzyY2BSWcBQ/8j5CFDc=
-----END CERTIFICATE-----
""";
    internal const string lDir2 = """
-----BEGIN CERTIFICATE-----
MIIBaDCCAQ2gAwIBAgICAIgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAvMQswCQYDVQQGEwJV
UzERMA8GA1UECgwIICBBQ01FICAxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAAQ/a7Oovbu/z9mUgqKdoPs71QJPOLAwaCTHGUbcfD3oksPc
bMH+TjzOXRxqyhwwTCAAETFZEBbzyMqeSPq52rUFozUwMzAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQD
AgNJADBGAiEAirMjcnPRw+MXcDeuV/c8ZusD7/pDZn+MjlQsYBZYcgYCIQCxHgzQ
rjqs0glcgMTZnidqU5G2ynhaFLuFrbpOuYfzSA==
-----END CERTIFICATE-----
""";
    internal const string lDir3 = """
-----BEGIN CERTIFICATE-----
MIIBZDCCAQqgAwIBAgICAIkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
aXIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAsMQswCQYDVQQGEwJV
UzEOMAwGA1UECgwFT3RoZXIxDTALBgNVBAMMBGxlYWYwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAARIulUSLUc1YNeLhl31z4+EwmdrIzMYz+atKxGDaCO9TaB5mR2U
4lxJHbKGUGfP8z5h+Jq4kpCUhco9STJkAKR7ozUwMzAMBgNVHRMBAf8EAjAAMA4G
A1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNI
ADBFAiEA8D8hplIyvs3L1kPVkKoHlXWd8Yi5Oci26C5sFcd5TL8CIGrMfKr14Ccl
iwxnPuEoMcWmHDGMucHZXy0O+EF+TvX8
-----END CERTIFICATE-----
""";
    internal const string lDir4 = """
-----BEGIN CERTIFICATE-----
MIIBSDCB8KADAgECAgIAijAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMAAwWTATBgcqhkjOPQIB
BggqhkjOPQMBBwNCAATomgJ5RniR7OcLu+NeDSFW4JJftuRtIVb6mkX1Qz38PLNa
GwoK2eF6RFwNCYpgGylBJpAHmWoMqFY5Aw7oWtFGo0cwRTAMBgNVHRMBAf8EAjAA
MA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEFBQcDATAQBgNVHREECTAH
ggV4Lm9yZzAKBggqhkjOPQQDAgNHADBEAiABrsIKq89CijKd9c5fo5XTNj0O1nqy
aHw1krqdAPOaRQIgUreqbYF9cVySRQsSlhYqDFRRa3kp+GNgYNAdW/Rh2yI=
-----END CERTIFICATE-----
""";
    internal const string lDir5 = """
-----BEGIN CERTIFICATE-----
MIIBUzCB+qADAgECAgIAizAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBwxCzAJBgNVBAYTAlVT
MQ0wCwYDVQQKDARBY21lMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEXUJ0iAB3
RRC1j9iutH+C2hpAhH9+Dt1ybSw+GvmLKQDVCmIj7uNrzLRr12IEtMZMmvSAh00b
QKKIKYhw+lL76KM1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYD
VR0lBAwwCgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIgaTidOlAKqwFJL2BS
w6krRAzaLMV5Xv+1AaFxZLLF0ugCIQCBFipgcKDMJR8ghXG9lELBvxyCP0falSI4
xmBU+FJpgA==
-----END CERTIFICATE-----
""";
    internal const string rDir2 = """
-----BEGIN CERTIFICATE-----
MIIBeTCCAR+gAwIBAgICAIwwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBE
aXIyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFDESMBAGA1UEAwwJ
Um9vdCBEaXIyMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAECXJtlOrb7k+fY6tk
669rC0ShwGOJ3CxxKkg3XTu36hZjJO8pNVTVnL6nNjmXmor8rhEJ1XV/04mj66GV
Gn5+A6NhMF8wDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwPAYDVR0e
AQH/BDIwMKAuMCykKjAoMQswCQYDVQQGEwJVUzENMAsGA1UECgwEQWNtZTEKMAgG
A1UEAwwBeDAKBggqhkjOPQQDAgNIADBFAiB7tzHQVfJZjUpRr34Q17IF5/iLXq9Z
nXpOlwsFqjjA8AIhAK240oSNgI/iCe55+Vg5QqG/RR5xXObljvHudkwpZUEd
-----END CERTIFICATE-----
""";
    internal const string lDir6 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB+6ADAgECAgIAjTAKBggqhkjOPQQDAjAUMRIwEAYDVQQDDAlSb290IERp
cjIwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAcMQswCQYDVQQGEwJV
UzENMAsGA1UECgwEQWNtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABE5hFJb0
Ca2Ro/QWYpJGO6Kacf++gUWHULLfAYJfXAOzGvyA74zCW/TYA5zXegXmz9HbDh7O
WOgIJiyW3RPKVvSjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMG
A1UdJQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0kAMEYCIQDKVkVZ7CkDyqfD
iGLvc+UMcyOkARHMDTOZGCsM18FdggIhALstqJIpL1GBgQZIpTglsmCxHmsyENj2
E6fQ+VSWczgr
-----END CERTIFICATE-----
""";
    internal const string rUri = """
-----BEGIN CERTIFICATE-----
MIIBWTCB/6ADAgECAgIAjjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFVS
STAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgVVJJMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEk+5EiqojxFuax/rWZKDM
XU+gAbsfgk0tHK71X+nOCPIS/DEKdKWH2RGw8Wa9aW66Wim3YEDJiw6L2W8LS5so
4KNDMEEwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwHgYDVR0eAQH/
BBQwEqAQMA6GDC5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNJADBGAiEAoodVcfQK
lo3ULmnay8xBcHNTMKLpDN+ebWW5xd6R640CIQCsQneLlkXKA7aF3qkUUC7WnrOB
mH/ewfqTOHXusS+hVg==
-----END CERTIFICATE-----
""";
    internal const string lUri1 = """
-----BEGIN CERTIFICATE-----
MIIBbDCCARGgAwIBAgICAI8wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEOdfP9pw4IKQg8VMildZEdL/o
vtRlYvlGu1rSXgcZ7cv4edhrRnAjp/Q7KRuLUeZ/89fHwtrqKYkzvrdGD+jNFqNZ
MFcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIgYDVR0RBBswGYYXaHR0cHM6Ly9hLmV4YW1wbGUuY29tL3gwCgYIKoZI
zj0EAwIDSQAwRgIhANiyD4r72U7FdboRUzkV0LOhaYTPRFwE9kcNzLN27aXYAiEA
0e9UQ4C5U7GxWDnzMErqE17Oa4EYsgqbq+8h9fpG0m4=
-----END CERTIFICATE-----
""";
    internal const string lUri2 = """
-----BEGIN CERTIFICATE-----
MIIBazCCARKgAwIBAgICAJAwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEpXLkdH/t8keKSM0z4E45lnXt
XetCueKzIL3lk7ru6gPT3RZb3y5i+F5BB7tsT3is0Mi2SNhUOKesBvD/gCk74KNa
MFgwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwIwYDVR0RBBwwGoYYaHR0cHM6Ly9leGFtcGxlLmNvbTo0NDMvMAoGCCqG
SM49BAMCA0cAMEQCICZs9nNW0jBcJm7XQWnMn1ajW2AEbQV0+ZvGJmvyfSl9AiBb
mECZ7i56BCTpF+jITwA1DfAirayqwZe1+c+pJGAVRw==
-----END CERTIFICATE-----
""";
    internal const string lUri3 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICAJEwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBV
UkkwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEb+EVUYI7pXY6l7NhWysKSWSm
QenRqysx9jGZBwlAGCaLQrI6smBTfS8fidzID3AHI6WB/PhAlRFrtch5gI9oT6NJ
MEcwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEgYDVR0RBAswCYYHdXJuOmZvbzAKBggqhkjOPQQDAgNIADBFAiBbdP/c
EFrU6AIJVPF/fjigtoQFCFIQ10fZlsfFCgpSzAIhANVWg0AIu6z9T9g/5jibQOll
+XZE2ahnaSYtDKjM23s6
-----END CERTIFICATE-----
""";
    internal const string rUriHost = """
-----BEGIN CERTIFICATE-----
MIIBYDCCAQagAwIBAgICAJIwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFzEVMBMGA1UE
AwwMUm9vdCBVUklIb3N0MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEUkaTfjZI
Q8ubQsTbVxTH3vDpMpXdAsltRAq/KuUEIcFBlkMRNlMda2+2PA5HkdNn1/qIDbeX
5thzN4yDHyYZOKNCMEAwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYw
HQYDVR0eAQH/BBMwEaAPMA2GC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0gAMEUC
IAaglJOdAm7ZjYtOESOTVTDHpSM6v9dauod0I1UHUZ/kAiEAnbxmVbY/azQgAA1O
vJf+8281fccbl21PkFGgbsrMRJQ=
-----END CERTIFICATE-----
""";
    internal const string lUri4 = """
-----BEGIN CERTIFICATE-----
MIIBbzCCARWgAwIBAgICAJMwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABM2Y2QVT7VTuhF2ft9xN
ZrldcfFNAv8Cv4tMGsE79xd+LBqKof+/IZTkUSdu+kTuAh63tipLvPfPrlmZ9wxu
CyWjWTBXMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCIGA1UdEQQbMBmGF2h0dHA6Ly9FWEFNUExFLmNvbTo4MC9hMAoG
CCqGSM49BAMCA0gAMEUCIBqhRQnvSY8QEbDgmyiNj8FgX7OLE/iv1EJLO8/e7KHc
AiEAx4KMvzBJ934qCWcp2mjJ2HGTkWN3qiX2GqXVSD55BKA=
-----END CERTIFICATE-----
""";
    internal const string lUri5 = """
-----BEGIN CERTIFICATE-----
MIIBbjCCAROgAwIBAgICAJQwCgYIKoZIzj0EAwIwFzEVMBMGA1UEAwwMUm9vdCBV
UklIb3N0MB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UE
AwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABLnRG1LWgKMu9d4sq+hS
zVV2wzM888Tjae80vE+TrEKk2pEcdZ20tu57N6GC4UUtqy4QV/n/+0KWeWP0bOnM
CNujVzBVMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMCAGA1UdEQQZMBeGFWh0dHA6Ly9hLmV4YW1wbGUuY29tLzAKBggq
hkjOPQQDAgNJADBGAiEAkrjRKn7LU08QTQ2ld0oEUUk7dIh0SyEP9bkH6fg/DpAC
IQCe5/FohPpXwupA7t2pcwkNSyjTO6WeY3JnX6LsNDMsDA==
-----END CERTIFICATE-----
""";
    internal const string lCn1 = """
-----BEGIN CERTIFICATE-----
MIIBTjCB9qADAgECAgIAlTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXd3
dy5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQTkqkhx8qwAYkC
pOhTGFzKZWI8NeZlO7eMqKW/TFqiGxJFaSGePaUeEK96/qCH7uZm7qv0Ry+h8TD8
vWgLcccLozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNHADBEAiA1VDRPKWmIdqZqpcZSl9D7
MoNKHPgBZ4MAfwH+pL4DCgIgV4vsNrl+NUAunwe0J4DeGGS9gMFo+9KzgsfRbze6
8t8=
-----END CERTIFICATE-----
""";
    internal const string lCn2 = """
-----BEGIN CERTIFICATE-----
MIIBTDCB8qADAgECAgIAljAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCVNv
bWUgTmFtZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABPfcYlERJ/H3b4zJ1EM8
g8+VsnJQJtjQRnZi/EZ9A2CzVVgmFe2Y8tFNHCjCmEvL+YL+MUHjHFWrM8rB28HB
2ZSjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0kAMEYCIQDeXutucjRqG9kBmEzCrwhFDlAX
XtTq8Ynu/T+kmrmRxAIhALkceh+3bJw4vq0qpejq6iWucMOt1QxZPJ0eAJGwVKXn
-----END CERTIFICATE-----
""";
    internal const string lCn3 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCAQ6gAwIBAgICAJcwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQxUS3vYPvAl7OGokDX
C3f4VvXV5zsuJdDDmh9BN6BqVf8Kg/H1BfUwBmN1nnokGWONmuGiKGwJOYC1Xh10
Fcnno1EwTzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAaBgNVHREEEzARgg93d3cuZXhhbXBsZS5jb20wCgYIKoZIzj0E
AwIDSQAwRgIhAJpCsdMGcnewI3LomfnieP3cdu/o23BV/e5v1DZYmeImAiEAt9GE
86exevq5Z8n3Zk6J+hSAYg4nswyIj0G8jU/BRTg=
-----END CERTIFICATE-----
""";
    internal const string lCn4 = """
-----BEGIN CERTIFICATE-----
MIIBUjCB+KADAgECAgIAmDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD3d3
dy5leGFtcGxlLmNvbTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABPvzaVUG0HcG
pkMSypXVGnGpZxaQ0xtn/XX89i47KbXWOUm51xmBaYFp1uy3++Xenw/f7Urs+Zei
nNWSuz+pzi2jNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1Ud
JQQMMAoGCCsGAQUFBwMBMAoGCCqGSM49BAMCA0kAMEYCIQDNljGXJ1enuRWn7HIE
P4kpbeRe18vRQxt4x0QzVM/Q0gIhAPdhS8ZsaLp+gYSzHRmsE+d1pEv4R++5YgY2
OPE+HhbD
-----END CERTIFICATE-----
""";
    internal const string lCn5 = """
-----BEGIN CERTIFICATE-----
MIIBSzCB8qADAgECAgIAmTAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBQxEjAQBgNVBAMMCWxv
Y2FsaG9zdDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABNF7K+pH5IHV8lN/+xFM
QNEzQ2eVuDiuxBhowtyWcEGUbU+YBLf3bH2ptEuPEdKegxCSpvqwnJsjom3eM5Yw
J1SjNTAzMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoG
CCsGAQUFBwMBMAoGCCqGSM49BAMCA0gAMEUCIHSQyC3O68FDC0GHIx6hzKDDxPpX
+t8Q+G6J4M+8jt/QAiEA8lGH8KgnqPiCJenycxP5d62rbw60K1Pa5dekQQeTWzE=
-----END CERTIFICATE-----
""";
    internal const string lCn6 = """
-----BEGIN CERTIFICATE-----
MIIBSjCB8aADAgECAgIAmjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCGEt
LmIub3JnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE3GfUwIz6SuriKIA/uDm6
nnmTaxoN1QGGPgo0xN9KUFEshEPBmlFabxej8zlVfqllgk/WLP0ACVTXiKZZAdUA
w6M1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYI
KwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIhAIBVDx7+OCxt2l3ZZMrpONqRoR0B
VvKHkpqcfxZlc/LuAiBZwRGMd3+rAdsd8Nk2ysLTv0RSm36t9hdDWtHzRNco5Q==
-----END CERTIFICATE-----
""";
    internal const string lCn7 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQOgAwIBAgICAJswCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlv
dGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQ3rxstM5bFC/grsb7W
OpJRHEmuTMNTbei7NroC04Krj/aq04eIbZx4c6NgjdLZL9D1LohI4EhlAKJbymr6
5us3o0YwRDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAK
BggrBgEFBQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0kAMEYCIQCx
WKkzNoHVVmkonqLGcQjlVVlxw+uVYkTK+V8iDCML/wIhANDNU2EacA+6k/dti7+r
jYqVk4A3SxYQd72G9lQXYHNn
-----END CERTIFICATE-----
""";
    internal const string lCn8 = """
-----BEGIN CERTIFICATE-----
MIIBTjCB9qADAgECAgIAnDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBgxFjAUBgNVBAMMDXhf
eS5vdGhlci5vcmcwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQDX6ezer790+J2
E6cn9PrVrimJguBScTuvnGjBEXpzDlkxRXsyHgn+e/iothwZoD5oh6qfaDHBF+Nb
RMQAnBlkozUwMzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUE
DDAKBggrBgEFBQcDATAKBggqhkjOPQQDAgNHADBEAiBH2bG4dVbGpFlXX4ikY6Yx
y1rSx5Vvk3ewCG/ek4NdIQIgae8Ws3N0DZ6GwfGU4w5hiXGXQ8A3oxwCbtNx+qJx
HZ4=
-----END CERTIFICATE-----
""";
    internal const string iNc2 = """
-----BEGIN CERTIFICATE-----
MIIBXDCCAQOgAwIBAgICAJ4wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAUMRIwEAYDVQQDDAlJ
bnRlciBOQzIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAS0EjuE0nRxpWTQGH/0
7KuBaPOf8wXL/1R+TCdWCU5gkACx8ku7tgbhLRFdlenRsNl9JNcXW6mvC+liz9rG
onrSo0YwRDAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAhBgNVHR4B
Af8EFzAVoBMwEYIPd3d3LmV4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQCIHuV
Z35I5f5cwCh/Vw3WG2WwepHzKOH1HLDQdkYlFD7eAiBtGlafjXW+wMAAV6AAtXLX
kpZkZXvGYAHiz1s0fjgjag==
-----END CERTIFICATE-----
""";
    internal const string lI1 = """
-----BEGIN CERTIFICATE-----
MIIBYzCCAQqgAwIBAgICAJ8wCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABHjccRoUIBZP2/4WKBxp8Urb
9EpN/82p/02jLdMFUp+pt3FqDq4OrCoqU/XfZ2enU7ItyQ8XWSASqeuGuNKDPOCj
UTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjOPQQDAgNH
ADBEAiBXphT+x8//OIqNPuWJbRxjSlon7stx2imagahCxsIPnwIgay+H8fFkvYs6
nQmMp7EThUigC0AOYzMejRoJn2PRurE=
-----END CERTIFICATE-----
""";
    internal const string lI2 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQagAwIBAgICAKAwCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJSW50ZXIg
TkMyMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABFwvh2MBl23UEoQiWb69ZTeD
Xe9WrypGg/PUSCf2NRD9ubm8gQ6Zcw8onBYhtl+ojZWtj1WU/3sfSNBnc1iD8vmj
TTBLMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBYGA1UdEQQPMA2CC2V4YW1wbGUuY29tMAoGCCqGSM49BAMCA0cAMEQC
IAxHOSLn4kL02UI9oSdT7PvWWVNe6wl23phcUQwnAdArAiBO8c2azkgiRzv3WxAu
/ANGkHyhxz2ZjtixtlfkfI6rAw==
-----END CERTIFICATE-----
""";
    internal const string rPlain = """
-----BEGIN CERTIFICATE-----
MIIBOzCB46ADAgECAgIAoTAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowFTETMBEGA1UEAwwK
Um9vdCBQbGFpbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABCnJNAGmLNigfaHz
AhcWPvmIgI+TgsHMAWJ37RICA22JBw5Db4JtQYoXSt9qD712crPOl0NJzitU9mfc
T7IyFvejIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoGCCqG
SM49BAMCA0cAMEQCIEFp5cBittDrBJqWoNGWxdYD6+K3SSJC5eHO6fric3V1AiBz
tTrga04DlGkYm00mx2JX2wVyLTI+kLO9P8nIK3GySQ==
-----END CERTIFICATE-----
""";
    internal const string iP = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/aADAgECAgIAojAKBggqhkjOPQQDAjAVMRMwEQYDVQQDDApSb290IFBs
YWluMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowEjEQMA4GA1UEAwwH
SW50ZXIgUDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABBIi6vRVDOmU2Q2JWYWQ
iM9k+I2ulLWsS1p+PTAbBL/aDhJTFZybLtspdBEixv9CVQYdPmhgEnrX4yI7v6nD
Yq2jQDA+MA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMBsGA1UdHgEB
/wQRMA+hDTALgglvdGhlci5vcmcwCgYIKoZIzj0EAwIDSAAwRQIgOgngMWeRR0gr
d2dCv9Kn+5XauVQCSfisqSYbzHjIQiYCIQDev4Pb8+VUKyYjg6fNffM9hdrY+K9n
hS+ie0z8wEIDqw==
-----END CERTIFICATE-----
""";
    internal const string lI3 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQSgAwIBAgICAKMwCgYIKoZIzj0EAwIwEjEQMA4GA1UEAwwHSW50ZXIg
UDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATyfmjjZWwEPbltVpiQfLT0JILF
49CzN7Ks7pw0nc3Bw+XW1V3Q7WhUbvndMfxpvTZXx+nrGysHd0Tn9nM2/llmo00w
SzAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAWBgNVHREEDzANggthLm90aGVyLm9yZzAKBggqhkjOPQQDAgNIADBFAiBo
kuTRqM7ZySS7U5DF0Y/zYFGMAZNxX04u3LbPF4CeZwIhAL+5/o9Y8yP8UmaQUoBy
pTbJ/q5HS1vtjxa/tSXVjzUl
-----END CERTIFICATE-----
""";
    internal const string iName = """
-----BEGIN CERTIFICATE-----
MIIBPjCB5qADAgECAgIApDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERO
UzAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBoxGDAWBgNVBAMMD2lu
dGVyLm90aGVyLm9yZzBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIokJuun5r+D
RxkAeHJT8c5xFAA8CFAFrucYtUZJlnJI2U8QIawmespoFhhSwygTdl/cIn/ECTtc
CL8lpKtJwWyjIzAhMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMAoG
CCqGSM49BAMCA0cAMEQCIFpR7r2RmgCwZJVkbXDK//M7ahWf9P7iOGlQMlJmZazo
AiBXGKRI6p/iQL5smI1fgJVwsxXOODFitVA77rJVnYywXA==
-----END CERTIFICATE-----
""";
    internal const string lI4 = """
-----BEGIN CERTIFICATE-----
MIIBaTCCARCgAwIBAgICAKUwCgYIKoZIzj0EAwIwGjEYMBYGA1UEAwwPaW50ZXIu
b3RoZXIub3JnMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsG
A1UEAwwEbGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABKilYjjvLWhkxeIS
2OBv3J8Ni5RLcsAzmQpL564TKRHK+iySJ9SUFbGIM/aXdZl8v4pr3j8pQ4MzEid2
D/2+NLCjUTBPMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQM
MAoGCCsGAQUFBwMBMBoGA1UdEQQTMBGCD3d3dy5leGFtcGxlLmNvbTAKBggqhkjO
PQQDAgNHADBEAiAOwTuWeTZtxQxCxTzXuSyKb/Mxa3LItgxdv0KbicumdAIgA8WD
IMH4M5/ngE9cH7xp+/ETD8601AtmKRK8w3/T6Ok=
-----END CERTIFICATE-----
""";
    internal const string iDir = """
-----BEGIN CERTIFICATE-----
MIIBUTCB+aADAgECAgIApjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IERp
cjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMC0xCzAJBgNVBAYTAlVT
MQ4wDAYDVQQKDAVPdGhlcjEOMAwGA1UEAwwFSW50ZXIwWTATBgcqhkjOPQIBBggq
hkjOPQMBBwNCAAT1C1w44XW692iHlebeRweNqnYNh3qTngmnKP8sa+ehzHhlcBln
xYB3RoUeqIG7GAV/00TB18x7lJgKuY8Gv9HNoyMwITAPBgNVHRMBAf8EBTADAQH/
MA4GA1UdDwEB/wQEAwIBBjAKBggqhkjOPQQDAgNHADBEAiB0qgEhcFdV/EapJLw3
CeE8izo+TbFWwOIUU6JFoxCOIQIgXbaCF4gDsBVRcN80vFKLaFK5TQ9EtgJbOepH
o6f80V8=
-----END CERTIFICATE-----
""";
    internal const string lI5 = """
-----BEGIN CERTIFICATE-----
MIIBfTCCASOgAwIBAgICAKcwCgYIKoZIzj0EAwIwLTELMAkGA1UEBhMCVVMxDjAM
BgNVBAoMBU90aGVyMQ4wDAYDVQQDDAVJbnRlcjAeFw0yNjAxMDEwMDAwMDBaFw0z
NjAxMDEwMDAwMDBaMCsxCzAJBgNVBAYTAlVTMQ0wCwYDVQQKDARBY21lMQ0wCwYD
VQQDDARsZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEVAgJSb62EUQ/dIBo
H+cZZdveDFkT7JzSdCrBD4IRgMKnOtd2KEmzUjymrV/2UBm0ml9AmKRrmtKlLdno
KCN+Z6M1MDMwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAww
CgYIKwYBBQUHAwEwCgYIKoZIzj0EAwIDSAAwRQIgGnv6TWX60VATdwMQjg57jER+
vR4llEVsBl3sDF2XVOECIQDcqUSY6fjycDZhia1Be+jPgOK03X7gXKzgzYIQOGy+
6Q==
-----END CERTIFICATE-----
""";
    internal const string rMin = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAKgwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1pbjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABDMggebeKQTIQVEXWbFo
1ZnDRsRwi6fNC4NrKnamMfZOHEogvsoEbQHAB8BumzveW9eMxh9kNzVPGx+AU017
1LGjRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYABATAKBggqhkjOPQQDAgNHADBEAiAfJEDT
yPqgcVDTAUSvAwxuSsM/x/09dcP2mNdixTLIDQIgYkt2SMwnQhQr13SE5OxAbT44
y426lzFzGaCF7OI/W9E=
-----END CERTIFICATE-----
""";
    internal const string lM1 = """
-----BEGIN CERTIFICATE-----
MIIBXjCCAQWgAwIBAgICAKowCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
aW4wHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAECTLjcXdCGqOapJRsEnoAan5o
OHNDJoxrBAHRrhRGTP2RmqWO5DMdkjGZr0uOANMO0q5KdrgEVyYQksmw7C/OHqNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDRwAwRAIg
N+EbNu8NAiOr8DHPRlOypFtNJectIl4ohTyAHcCcSjECIBZtMNnPGNhzlVjXrX7D
20/BP2aInUzXpZGeUGrYzLOL
-----END CERTIFICATE-----
""";
    internal const string rMax = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAKkwCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjATMREwDwYDVQQDDAhS
b290IE1heDBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIBRek/XuGZ1OMFEzHY4
vnwQIQdOhc244PHmpNxzF2YTqoR1CYlFWSWBgABRstFSND9J/Yih8TCZRxQpglzj
D1ijRTBDMA8GA1UdEwEB/wQFMAMBAf8wDgYDVR0PAQH/BAQDAgEGMCAGA1UdHgEB
/wQWMBSgEjAQggtleGFtcGxlLmNvbYEBBTAKBggqhkjOPQQDAgNHADBEAiApaFSI
ttzjdnJxs8ubvL75kPPYEZWARSGhcrsV+BtGfAIgeh657o3Ivy3iYqqSdvsXpbx2
1BNOaiGMlf5l5SI33vU=
-----END CERTIFICATE-----
""";
    internal const string lM2 = """
-----BEGIN CERTIFICATE-----
MIIBXzCCAQWgAwIBAgICAKswCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBN
YXgwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEyki/XAS2HUOXhBFUSyzDhLiA
AIhA/EANlAz2OXz5+2nHCkEWr3sLiTTKcorE95xrG0jAFuu4t9jzC5nnk8Gt8KNN
MEswDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwFgYDVR0RBA8wDYILZXhhbXBsZS5jb20wCgYIKoZIzj0EAwIDSAAwRQIh
AIw2Las8nTrJNNUCa7hfAiJLaOfbH3yhuvaJs1ExDAuNAiAkUbuHj5Z1VXrA+Nd/
ZF4PkoWve4qOuHILtLEYXa4Fhg==
-----END CERTIFICATE-----
""";
    internal const string lM3 = """
-----BEGIN CERTIFICATE-----
MIIBVjCB/qADAgECAgIArDAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IE1p
bjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAT7ZLVgGMfeKd+Be0dwwHYhgzbx
z9Ts0X8ylCXWgcBGC7nxKxPqTvsugHc95415HE5Kfjt267B/SMuI/JBigtBwo0Yw
RDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATAPBgNVHREECDAGhwQKAAABMAoGCCqGSM49BAMCA0cAMEQCIEOKddAeHKFR
SJIHVRp1zJrZIpqB7G1RRlz8Q0CZFcEuAiAVOl9KxxqNzgygOYBI1sLOemwYywyX
jJwonzEvLmXxLw==
-----END CERTIFICATE-----
""";
    internal const string lMail5 = """
-----BEGIN CERTIFICATE-----
MIIBWjCCAQGgAwIBAgICAK0wCgYIKoZIzj0EAwIwFDESMBAGA1UEAwwJUm9vdCBN
YWlsMB4XDTI2MDEwMTAwMDAwMFoXDTM2MDEwMTAwMDAwMFowDzENMAsGA1UEAwwE
bGVhZjBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABH8xlam4d3efUBMBLRmxxlyr
1eeYKSSTUMCWlvZO4jNIrlxelFl7cLVkJza7PnVZBvewUM1M1KixkywPxAexMt+j
SDBGMAwGA1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgeAMBMGA1UdJQQMMAoGCCsG
AQUFBwMBMBEGA1UdEQQKMAiBBm5vYm9keTAKBggqhkjOPQQDAgNHADBEAiAachq+
OZ4PDe3Og4JXHcti/IS85wK2DsdAj3Y8Vx6B/AIgekC4UbxVPbadYkBQ0UEcd0iX
cgpA5jTFPzsT+UHYyto=
-----END CERTIFICATE-----
""";
    internal const string lMail6 = """
-----BEGIN CERTIFICATE-----
MIIBWTCCAQCgAwIBAgICAK4wCgYIKoZIzj0EAwIwEzERMA8GA1UEAwwIUm9vdCBE
TlMwHhcNMjYwMTAxMDAwMDAwWhcNMzYwMTAxMDAwMDAwWjAPMQ0wCwYDVQQDDARs
ZWFmMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAETQIsAO1yVJ0B3SKxTq6e6LOi
zhh7JJl3BAZSDW8hN0NtlHFUAOrL7dT5nmR+PuGSJk9jiumAXVxX1861Z15OL6NI
MEYwDAYDVR0TAQH/BAIwADAOBgNVHQ8BAf8EBAMCB4AwEwYDVR0lBAwwCgYIKwYB
BQUHAwEwEQYDVR0RBAowCIEGbm9ib2R5MAoGCCqGSM49BAMCA0cAMEQCIAJRGohB
GDUm8e82QQBAHI8lnJetlk76Hm+3IPsiMT/jAiBdsJkm8oTSxt5w+ywJswmItWOA
u6NneLfQRBJr0YNwJw==
-----END CERTIFICATE-----
""";
    internal const string rOther = """
-----BEGIN CERTIFICATE-----
MIIBXTCCAQOgAwIBAgICAK8wCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBUxEzARBgNVBAMM
ClJvb3QgT3RoZXIwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATRjT/ofgo/VMNH
9hRcWyw5emP0hU6lhdzLF8vgX50fZri28UV5WciW9IEYf6l/EhX1LEJQJS9QGIfp
2ApilbCao0MwQTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAeBgNV
HR4BAf8EFDASoBAwDqAMBgMqAwSgBQwDZm9vMAoGCCqGSM49BAMCA0gAMEUCIFsf
uyS2rZkK/xwZGB9EnQ+UbLvsOhjYt+JoJ3hk9PalAiEAq+eW/NuXnU5Cz2PukzdK
deCM11kyqnI36TdW1cVnt3I=
-----END CERTIFICATE-----
""";
    internal const string lO1 = """
-----BEGIN CERTIFICATE-----
MIIBYjCCAQigAwIBAgICALAwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAASyMJnCH3Y0A1e75okrAbom
+S/hNChV0m00rjgvUJnOy5i0O6/S9uD/fxxHhpl2UIIGna+nbsjSorWMzMiUkapL
o04wTDAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAXBgNVHREEEDAOoAwGAyoDBKAFDANmb28wCgYIKoZIzj0EAwIDSAAw
RQIhAJysiUiaD9e7YgYMlQlKOsVcQ4uazmP6KKk+oZ6xJeCkAiAmiZ7XaloBCCKj
RsDdbXppto970pQVA8dKV8EvdVrdvg==
-----END CERTIFICATE-----
""";
    internal const string lO2 = """
-----BEGIN CERTIFICATE-----
MIIBWzCCAQGgAwIBAgICALEwCgYIKoZIzj0EAwIwFTETMBEGA1UEAwwKUm9vdCBP
dGhlcjAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMM
BGxlYWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAAQmVxV5XF40ZfLuh11OmpGe
wyaWA5Gw+DF9yZOxBNLSNA0isx//NPOMX03DcJlIeCnu1fBC5/z4rEZitkghqHkD
o0cwRTAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggr
BgEFBQcDATAQBgNVHREECTAHggV4Lm9yZzAKBggqhkjOPQQDAgNIADBFAiBmxJx8
+R0WBuCiJv2trYKRzXzMDxKnsmxltBgv2uMtPAIhAN+b5EbXTM7xOegFgMS+mGH0
2Hep5x2ddz880xkLqQo2
-----END CERTIFICATE-----
""";
    internal const string rRid = """
-----BEGIN CERTIFICATE-----
MIIBTTCB9aADAgECAgIAsjAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMBMxETAPBgNVBAMMCFJv
b3QgUklEMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfnZUS0CxPM2VZYYmxARZ
fZLFL739yjT5B443Dr4xCzZa0tQcQPDrXc6//DnVf73xBQOU/VaTv8L2Uu3vlVCm
pKM5MDcwDwYDVR0TAQH/BAUwAwEB/zAOBgNVHQ8BAf8EBAMCAQYwFAYDVR0eAQH/
BAowCKAGMASIAioDMAoGCCqGSM49BAMCA0cAMEQCIBZqdZOvWWztQ25CCR6QQbDp
125rxpds49SlnULESA0JAiAxRu2YGo0I7Bh3BSCFeCM4SJ0bS7j9JvMi2SoAO3Jo
lQ==
-----END CERTIFICATE-----
""";
    internal const string lO3 = """
-----BEGIN CERTIFICATE-----
MIIBVTCB/KADAgECAgIAszAKBggqhkjOPQQDAjATMREwDwYDVQQDDAhSb290IFJJ
RDAeFw0yNjAxMDEwMDAwMDBaFw0zNjAxMDEwMDAwMDBaMA8xDTALBgNVBAMMBGxl
YWYwWTATBgcqhkjOPQIBBggqhkjOPQMBBwNCAATeonqT2ZV/C1oXlKjvb6ocWfnj
Dx/dWDxoptBxt8j6t6oMbNO/+yso8/fQdpLSpHUSd6TmomHUoyVNxAiZxWkoo0Qw
QjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIHgDATBgNVHSUEDDAKBggrBgEF
BQcDATANBgNVHREEBjAEiAIqAzAKBggqhkjOPQQDAgNIADBFAiEAijWL8yhO4tuM
ZY2XaF7JyTGh9EpU+psGXsSciEiaUnICIA19cEOZlU3qdD7I8CaZpX/4aoko5Uyb
T0DcX9n8lR/E
-----END CERTIFICATE-----
""";
}
