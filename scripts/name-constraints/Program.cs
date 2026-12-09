// Prints what .NET (X509Chain) says about each chain of a make-certs.sh
// directory: per case, whether it built, whether it builds with
// IgnoreInvalidName, and each certificate's status from the leaf up.
// Run by run.sh, on Linux in Docker: macOS's .NET checks names differently.

using System.Security.Cryptography.X509Certificates;
string dir = args[0];
foreach (string line in File.ReadAllLines(Path.Combine(dir, "cases.txt")))
{
    string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    X509Certificate2 Load(string n) => X509Certificate2.CreateFromPem(File.ReadAllText(Path.Combine(dir, n + ".pem")));
    using var chain = new X509Chain();
    chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
    chain.ChainPolicy.CustomTrustStore.Add(Load(p[1]));
    for (int i = 2; i < p.Length - 1; i++) chain.ChainPolicy.ExtraStore.Add(Load(p[i]));
    chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
    chain.ChainPolicy.VerificationTime = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    bool ok = chain.Build(Load(p[^1]));
    chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreInvalidName;
    bool okIgnoring = chain.Build(Load(p[^1]));
    chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
    chain.Build(Load(p[^1]));
    var els = chain.ChainElements.Select(e => string.Join("+", e.ChainElementStatus.Select(s => s.Status.ToString()).DefaultIfEmpty("-")));
    Console.WriteLine($"{p[0],-24} {(ok ? "ok  " : "FAIL")} {(okIgnoring ? "ign-ok  " : "ign-FAIL")} {string.Join(" | ", els)}");
}
