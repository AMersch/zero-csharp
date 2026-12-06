#!/usr/bin/env python3
"""Prints samples/NameConstraints.cs from a run.sh directory: the
certificates (<name>.pem), the chains (cases.txt) and what .NET reported for
each (dotnet.txt, Program.cs's output)."""
import sys, os

work = sys.argv[1]
PRE = "// Example: name constraints (lib/CryptoX509NameConstraints.cs). A CA\n// certificate can limit the names of the certificates under it: a company's\n// root for its own domain only, say. Each case builds a chain to a root with\n// such constraints and checks the flags each certificate gets against what\n// .NET 11 on Linux reported for the same chain (scripts/name-constraints/,\n// OpenSSL 3.5). The certificates are P-256 ones made by\n// scripts/name-constraints/make-certs.sh.\n// Exit code = number of failed checks.\n// Build: ./build.sh NameConstraints\n\nusing System;\nusing System.Security.Cryptography.X509Certificates;\nusing F = System.Security.Cryptography.X509Certificates.X509ChainStatusFlags;\n\nnamespace NameConstraintsSample;\n\npublic static class Program\n{\n    static int s_failures;\n    static int s_checks;\n\n    public static int Main()\n    {\n        // name, then the chain from the root down to the leaf, then each\n        // certificate's flags from the leaf up, as .NET 11 reported them.\n"
POST = '\n        // As on .NET, a common name stands for a host only as it is: no\n        // wildcard and no final dot, names the constraints leave unchecked.\n        X509Certificate2 dot = X509Certificate2.CreateFromPem(C.lCn9);\n        X509Certificate2 star = X509Certificate2.CreateFromPem(C.lCn10);\n        Check("common name with a final dot", !dot.MatchesHostname("www.other.org"));\n        Check("common name with a wildcard", !star.MatchesHostname("www.other.org"));\n        Check("common name with a long s", !X509Certificate2.CreateFromPem(C.lCnLongS).MatchesHostname("microsoft.com"));\n        Check("two common names", !X509Certificate2.CreateFromPem(C.lCnTwo).MatchesHostname("www.other.org"));\n        Check("common name in a multi-valued RDN", !X509Certificate2.CreateFromPem(C.lCnMulti).MatchesHostname("www.other.org"));\n        Check("common name as it is", X509Certificate2.CreateFromPem(C.lCn1).MatchesHostname("WWW.OTHER.ORG"));\n\n        // IgnoreInvalidName overlooks every name constraint flag, as on .NET,\n        // and the elements still say what was found.\n        using (X509Chain chain = NewChain(C.rDns))\n        {\n            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreInvalidName;\n            bool built = chain.Build(X509Certificate2.CreateFromPem(C.lDns4));\n            Check("IgnoreInvalidName", built\n                && chain.ChainElements[0].ChainElementStatus.Length == 1\n                && chain.ChainElements[0].ChainElementStatus[0].Status == F.HasNotPermittedNameConstraint);\n        }\n\n        Out.Line($"{(s_failures == 0 ? "PASS" : "FAIL")} Name constraints ({s_checks} checks)");\n        return s_failures;\n    }\n\n    static X509Chain NewChain(string rootPem)\n    {\n        X509Chain chain = new X509Chain();\n        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;\n        chain.ChainPolicy.CustomTrustStore.Add(X509Certificate2.CreateFromPem(rootPem));\n        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;\n        chain.ChainPolicy.VerificationTime = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);\n        return chain;\n    }\n\n    static void Case(string name, string root, string leaf, F[] expected) =>\n        Case(name, root, null, leaf, expected);\n\n    static void Case(string name, string root, string intermediate, string leaf, F[] expected)\n    {\n        using X509Chain chain = NewChain(root);\n        if (intermediate != null)\n            chain.ChainPolicy.ExtraStore.Add(X509Certificate2.CreateFromPem(intermediate));\n        bool built = chain.Build(X509Certificate2.CreateFromPem(leaf));\n        bool same = chain.ChainElements.Count == expected.Length;\n        F all = F.NoError;\n        for (int i = 0; same && i < expected.Length; i++)\n        {\n            all |= expected[i];\n            same = Status(chain.ChainElements[i].ChainElementStatus) == expected[i];\n        }\n        Check(name, same && built == (all == F.NoError));\n        if (!same)\n        {\n            Out.Write("    got     ");\n            for (int i = 0; i < chain.ChainElements.Count; i++)\n                Out.Write($" {(int)Status(chain.ChainElements[i].ChainElementStatus):X}");\n            Out.Write("\\n    expected");\n            for (int i = 0; i < expected.Length; i++)\n                Out.Write($" {(int)expected[i]:X}");\n            Out.Line("");\n        }\n    }\n\n    static F Status(X509ChainStatus[] status)\n    {\n        F flags = F.NoError;\n        foreach (X509ChainStatus s in status)\n            flags |= s.Status;\n        return flags;\n    }\n\n    static void Check(string name, bool ok)\n    {\n        s_checks++;\n        if (!ok)\n        {\n            s_failures++;\n            Out.Line($"  failed: {name}");\n        }\n    }\n}\n\n'

cases = [l.split() for l in open(os.path.join(work, "cases.txt")) if l.strip()]
results = {}
for line in open(os.path.join(work, "dotnet.txt")):
    if not line.strip():
        continue
    name = line[:25].strip()
    fields = line[25:].split(None, 2)
    results[name] = [e.strip() for e in fields[2].split("|")]

def flags(e):
    return "F.NoError" if e == "-" else " | ".join("F." + x for x in e.split("+"))

used = []
out = [PRE]
for c in cases:
    name, chain = c[0], c[1:]
    elements = results[name]
    assert len(elements) == len(chain), name
    for n in chain:
        if n not in used:
            used.append(n)
    out.append('        Case("%s", %s,\n            [%s]);' % (
        name, ", ".join("C." + n for n in chain), ", ".join(flags(e) for e in elements)))
out.append(POST)
out.append("// The certificates (scripts/name-constraints/make-certs.sh).\nstatic class C\n{")
for n in used:
    pem = open(os.path.join(work, n + ".pem")).read().strip()
    out.append('    internal const string %s = """\n%s\n""";' % (n, pem))
out.append("}")
print("\n".join(out))
