using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace Hearthpulse.Core.Updates;

/// <summary>What Windows says about a file's Authenticode signature.</summary>
internal enum AuthenticodeStatus
{
    /// <summary>The file carries no Authenticode signature (CI has no code-signing certificate today).</summary>
    Unsigned,

    /// <summary>Signed, and the signature and its chain check out.</summary>
    Valid,

    /// <summary>Signed, but the signature is broken, the file changed after signing, or the chain is not trusted.</summary>
    Invalid,

    /// <summary>Not Windows: there is no Authenticode to check.</summary>
    NotApplicable,
}

/// <summary>A file's signature: the status, the signer's name (the certificate's simple name) and WinVerifyTrust's code.</summary>
internal sealed record AuthenticodeResult(AuthenticodeStatus Status, string? Publisher = null, int Code = 0);

/// <summary>
/// The Authenticode rule for a setup the updater is about to run with /S.
/// <list type="bullet">
/// <item><see cref="Required"/>: an unsigned setup is refused. Switched on by itself once signed builds ship: when the
/// running exe is itself validly signed, or once <see cref="UpdateAuthenticode.KnownPublishers"/> names a publisher.</item>
/// <item><see cref="Publishers"/>: a signed setup must come from one of these (empty: any valid signer).</item>
/// </list>
/// A broken signature is always refused. An unsigned setup while not required is allowed: the Ed25519 signature on the
/// release's SHA256SUMS.txt already vouches for it, and the log says so.
/// </summary>
internal sealed record AuthenticodePolicy(bool Required, IReadOnlyList<string> Publishers);

/// <summary>What to do with a setup.</summary>
internal enum AuthenticodeVerdict
{
    /// <summary>Signed by an expected publisher (or nothing to check on this system): run it.</summary>
    Allow,

    /// <summary>Unsigned while signatures are not required yet: run it on the strength of the Ed25519 check, logged.</summary>
    AllowUnsigned,

    /// <summary>Do not run it: a broken signature, an unexpected publisher, or unsigned once signatures are required.</summary>
    Refuse,
}

/// <summary>
/// Authenticode check of a downloaded Windows setup before it runs silently (WinVerifyTrust, no UI, revocation from the
/// cache only, so an offline PC does not fail a valid signature).
/// </summary>
internal static partial class UpdateAuthenticode
{
    /// <summary>
    /// The publishers (certificate simple names) the project's setups are signed by. Empty until the project has a
    /// code-signing certificate; adding its name here also makes the signature required for every later build.
    /// </summary>
    internal static readonly IReadOnlyList<string> KnownPublishers = [];

    // Only a Hearthpulse exe counts as "this build": a test host or dotnet.exe is signed by Microsoft and must not switch
    // the rule on.
    private static readonly Lazy<AuthenticodePolicy> CurrentPolicy = new(() => PolicyFor(
        OperatingSystem.IsWindows() && Environment.ProcessPath is { } exe
            && Path.GetFileName(exe).StartsWith("Hearthpulse", StringComparison.OrdinalIgnoreCase)
            ? Check(exe)
            : new AuthenticodeResult(AuthenticodeStatus.NotApplicable),
        KnownPublishers));

    /// <summary>The policy of this copy, worked out once per run from its own exe.</summary>
    public static AuthenticodePolicy Current => CurrentPolicy.Value;

    /// <summary>
    /// The automatic switch: a validly signed running exe (a signed build shipped) or a known publisher requires a
    /// signature; the expected publishers are the known ones and the running exe's own signer.
    /// </summary>
    internal static AuthenticodePolicy PolicyFor(AuthenticodeResult self, IReadOnlyList<string> known)
    {
        var publishers = new List<string>(known);
        if (self is { Status: AuthenticodeStatus.Valid, Publisher: { Length: > 0 } own } && !publishers.Contains(own, StringComparer.Ordinal))
        {
            publishers.Add(own);
        }

        return new AuthenticodePolicy(self.Status == AuthenticodeStatus.Valid || known.Count > 0, publishers);
    }

    /// <summary>The verdict on a setup's signature under <paramref name="policy"/> (pure: the table the tests read).</summary>
    internal static AuthenticodeVerdict Decide(AuthenticodeResult result, AuthenticodePolicy policy) => result.Status switch
    {
        AuthenticodeStatus.NotApplicable => AuthenticodeVerdict.Allow,
        AuthenticodeStatus.Invalid => AuthenticodeVerdict.Refuse,
        AuthenticodeStatus.Unsigned => policy.Required ? AuthenticodeVerdict.Refuse : AuthenticodeVerdict.AllowUnsigned,
        _ => policy.Publishers.Count == 0 || (result.Publisher is { } who && policy.Publishers.Contains(who, StringComparer.Ordinal))
            ? AuthenticodeVerdict.Allow
            : AuthenticodeVerdict.Refuse,
    };

    /// <summary>Checks <paramref name="path"/> under this copy's policy and logs the outcome; false: do not run it.</summary>
    public static bool Allows(string path, string version) => Allows(path, version, Current);

    internal static bool Allows(string path, string version, AuthenticodePolicy policy)
    {
        var result = OperatingSystem.IsWindows() ? Check(path) : new AuthenticodeResult(AuthenticodeStatus.NotApplicable);
        var verdict = Decide(result, policy);
        switch (verdict)
        {
            case AuthenticodeVerdict.AllowUnsigned:
                Diag.Info($"Update {version}: the setup is not Authenticode-signed; it runs on the release's verified Ed25519 signature.");
                break;
            case AuthenticodeVerdict.Allow when result.Status == AuthenticodeStatus.Valid:
                Diag.Info($"Update {version}: Authenticode signature by \"{result.Publisher}\" verified.");
                break;
            case AuthenticodeVerdict.Refuse:
                Diag.Info($"Update {version} not installed: Authenticode {result.Status} (0x{result.Code:x8}), publisher \"{result.Publisher ?? "none"}\""
                          + $"{(policy.Publishers.Count > 0 ? ", expected " + string.Join(" or ", policy.Publishers) : string.Empty)}"
                          + $"{(policy.Required ? ", signature required" : string.Empty)}.");
                break;
        }

        return verdict != AuthenticodeVerdict.Refuse;
    }

    /// <summary>WinVerifyTrust on a file, then its signer's name when the signature is valid.</summary>
    [SupportedOSPlatform("windows")]
    internal static AuthenticodeResult Check(string path)
    {
        int code;
        try
        {
            code = VerifyFile(path);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            Diag.Error("Update: Authenticode could not be checked", ex);
            return new AuthenticodeResult(AuthenticodeStatus.Invalid, null, -1);
        }

        return code switch
        {
            0 => new AuthenticodeResult(AuthenticodeStatus.Valid, Signer(path), 0),
            TrustNoSignature or TrustSubjectFormUnknown or TrustProviderUnknown => new AuthenticodeResult(AuthenticodeStatus.Unsigned, null, code),
            _ => new AuthenticodeResult(AuthenticodeStatus.Invalid, null, code),
        };
    }

    // TRUST_E_NOSIGNATURE: no signature at all; TRUST_E_SUBJECT_FORM_UNKNOWN / TRUST_E_PROVIDER_UNKNOWN: a file type
    // Authenticode does not cover (no signature either).
    private const int TrustNoSignature = unchecked((int)0x800B0100);
    private const int TrustSubjectFormUnknown = unchecked((int)0x800B0003);
    private const int TrustProviderUnknown = unchecked((int)0x800B0001);

    private static string? Signer(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057 // The certificate of a signed file: no X509CertificateLoader equivalent exists.
            using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using var full = new X509Certificate2(certificate);
            return full.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        }
        catch (System.Security.Cryptography.CryptographicException ex)
        {
            Diag.Error("Update: the setup's signer could not be read", ex);
            return null;
        }
    }

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint UiNone = 2;
    private const uint RevokeNone = 0;
    private const uint ChoiceFile = 1;
    private const uint StateVerify = 1;
    private const uint StateClose = 2;
    private const uint CacheOnlyUrlRetrieval = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct TrustFileInfo
    {
        public uint Size;
        public char* Path;
        public nint File;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct TrustData
    {
        public uint Size;
        public nint PolicyCallbackData;
        public nint SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public TrustFileInfo* File;
        public uint StateAction;
        public nint StateData;
        public char* UrlReference;
        public uint ProvFlags;
        public uint UiContext;
        public nint SignatureSettings;
    }

    private static unsafe int VerifyFile(string path)
    {
        fixed (char* file = path)
        {
            var info = new TrustFileInfo { Size = (uint)sizeof(TrustFileInfo), Path = file };
            var data = new TrustData
            {
                Size = (uint)sizeof(TrustData),
                UiChoice = UiNone,
                RevocationChecks = RevokeNone,
                UnionChoice = ChoiceFile,
                File = &info,
                StateAction = StateVerify,
                ProvFlags = CacheOnlyUrlRetrieval,
            };
            var action = GenericVerifyV2;
            var result = WinVerifyTrust(-1, &action, &data);
            data.StateAction = StateClose;
            _ = WinVerifyTrust(-1, &action, &data);
            return result;
        }
    }

    [LibraryImport("wintrust.dll")]
    private static unsafe partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);
}
