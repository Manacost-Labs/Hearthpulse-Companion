using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Hearthpulse.Core.Accounts;

/// <summary>
/// Keeps the account's refresh token (rotated on every refresh, so rewritten each time), profile and last known paid
/// access between starts. On Windows the file is encrypted with DPAPI for the current Windows user, so a copied file is
/// useless elsewhere; on macOS and Linux it is readable by the owner only.
/// </summary>
public sealed class TokenStore(string path)
{
    internal enum WriteResult { Stored, Failed, Superseded }
    internal enum Removal { Done, Deferred, Failed }
    private enum FileState { Present, Missing, Other, Unreadable }

    // File format: 2 = device flow on the HeartPulse site. Older files (the email/password draft, the OIDC draft) have
    // no Format and are dropped unread, so their tokens never go to a service that did not issue them.
    private const int CurrentFormat = 2;

    // The last known paid access is kept too, so a start without network shows it as it was. Site is the origin that
    // issued the token. ExpiresAt is the sign-in's absolute end (refreshing does not extend it). AvatarInitials came later:
    // a file without it still loads (the letters are then taken from the name).
    private sealed record Saved(string RefreshToken, string Id, string DisplayName, bool HasAccess = false, string[]? Sources = null,
        string[]? Sections = null, bool Stale = true, DateTime? CheckedAt = null, DateTime? ExpiresAt = null, int Format = 0,
        string? Site = null, string? AvatarInitials = null);

    private string TempPath => path + ".tmp";

    /// <summary>
    /// The session saved for <paramref name="site"/> (an origin such as https://hearthpulse.net), or null. A file from
    /// another site or an older format is deleted. The paid access comes back marked stale: it is only what the site
    /// said last time.
    /// </summary>
    public (string RefreshToken, AccountUser User, DateTime? ExpiresAt)? Load(string site) =>
        Read(site, dropIncompatible: true);

    // A refresh never removes an incompatible session: it might belong to a newer instance.
    internal (string RefreshToken, AccountUser User, DateTime? ExpiresAt)? Read(string site, bool dropIncompatible)
    {
        using var gate = dropIncompatible && File.Exists(path) ? Enter() : null;
        return ReadFile(site, dropIncompatible && gate is not null, out _);
    }

    private (string RefreshToken, AccountUser User, DateTime? ExpiresAt)? ReadFile(string site, bool dropIncompatible, out FileState state)
    {
        state = FileState.Unreadable;
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (OperatingSystem.IsWindows())
            {
                bytes = Dpapi.Unprotect(bytes);
            }

            var saved = JsonSerializer.Deserialize<Saved>(bytes);
            if (saved is not { RefreshToken.Length: > 0, Format: CurrentFormat } || !string.Equals(saved.Site, site, StringComparison.OrdinalIgnoreCase))
            {
                state = FileState.Other;
                if (dropIncompatible)
                {
                    Diag.Info("account: saved session is for another site or format, dropped");
                    DeleteFile();
                }

                return null;
            }

            if (SignedOut(saved.RefreshToken))
            {
                state = FileState.Other;
                if (dropIncompatible && DeleteFile())
                {
                    TryDelete(SignOutPath);
                }

                return null;
            }

            state = FileState.Present;
            return (saved.RefreshToken, new AccountUser(saved.Id, saved.DisplayName,
                new Entitlements(saved.HasAccess, saved.Sources ?? [], saved.Sections ?? [], Stale: true, saved.CheckedAt))
            {
                AvatarInitials = AccountUser.Initials(saved.AvatarInitials, saved.DisplayName),
            }, saved.ExpiresAt);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            state = FileState.Missing;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicFailure)
        {
            Diag.Info($"account: saved session unreadable ({ex.GetType().Name})");
            return null;
        }
    }

    /// <summary>
    /// Writes the session atomically (temp file, then rename): the site revokes the whole sign-in when an already rotated
    /// refresh token comes back, so a half-written file must never replace the last good one. False when it could not be
    /// written; the previous file is then left as it was.
    /// </summary>
    public bool Save(string refreshToken, AccountUser user, DateTime? expiresAt, string site)
    {
        using var gate = Enter();
        return gate is not null && WriteFile(refreshToken, user, expiresAt, site);
    }

    /// <summary>A late reply can only rotate the exact session that made the request.</summary>
    internal WriteResult Replace(string? expected, string refreshToken, AccountUser user, DateTime? expiresAt, string site)
    {
        using var gate = Enter();
        if (gate is null)
        {
            return WriteResult.Failed;
        }

        var current = ReadFile(site, dropIncompatible: false, out var state);
        if (state == FileState.Unreadable)
        {
            return WriteResult.Failed;
        }

        if (expected is null ? state != FileState.Missing : current?.RefreshToken != expected)
        {
            return WriteResult.Superseded;
        }

        return WriteFile(refreshToken, user, expiresAt, site) ? WriteResult.Stored : WriteResult.Failed;
    }

    private bool WriteFile(string refreshToken, AccountUser user, DateTime? expiresAt, string site)
    {
        var temp = TempPath;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Saved(refreshToken, user.Id, user.DisplayName, user.Entitlements.HasAccess,
                [.. user.Entitlements.Sources], [.. user.Entitlements.Sections], user.Entitlements.Stale, user.Entitlements.CheckedAt, expiresAt,
                CurrentFormat, site, user.AvatarInitials));
            if (OperatingSystem.IsWindows())
            {
                bytes = Dpapi.Protect(bytes);
            }
            else
            {
                using (File.Create(temp, 1, FileOptions.None))
                {
                }

                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }

            MoveWithRetry(temp, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicFailure)
        {
            Diag.Error("account: could not save the session", ex);
            TryDelete(temp);
            return false;
        }
    }

    /// <summary>
    /// Replaces the session file, retrying briefly: on Windows an antivirus scanner or the search indexer can hold the
    /// freshly written file for a moment, and losing the rotated refresh token to that would end the sign-in.
    /// </summary>
    private static void MoveWithRetry(string temp, string target)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, target, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(25 << attempt);
            }
        }
    }

    // All instances use the same empty lock file. Keeping it avoids races with an opener on Unix.
    // The lock spans only local I/O, never a network request or a callback.
    private FileStream? Enter()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 6)
            {
                Thread.Sleep(10 << attempt);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Diag.Info($"account: cannot lock saved session ({ex.GetType().Name})");
                return null;
            }
        }
    }

    public void Delete()
    {
        using var gate = Enter();
        if (gate is not null)
        {
            DeleteFile();
        }
    }

    internal Removal DeleteIfCurrent(string expected, string site)
    {
        using var gate = Enter();
        if (gate is not null)
        {
            var current = ReadFile(site, dropIncompatible: false, out var state);
            if (state != FileState.Unreadable && (current?.RefreshToken != expected || DeleteFile()))
            {
                return Removal.Done;
            }
        }

        // Even when another program has the credential file open, the next start must not restore this session.
        // Store only its digest. Another sign-in has a different token and is never deleted on its behalf.
        try
        {
            // Several instances may sign out offline while the credential is locked. No write can replace an
            // earlier request. A concurrent reader unable to open the marker also refuses to restore the file.
            var options = new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using var file = new FileStream(SignOutPath, options);
            file.Write(Digest(expected));
            file.Flush(flushToDisk: true);
            return Removal.Deferred;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"account: cannot remember pending sign-out ({ex.GetType().Name})");
            return Removal.Failed;
        }
    }

    private string SignOutPath => path + ".signed-out";

    private static byte[] Digest(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private bool SignedOut(string token)
    {
        try
        {
            using var file = File.OpenRead(SignOutPath);
            var expected = Digest(token);
            Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
            while (file.Position < file.Length)
            {
                file.ReadExactly(digest);
                if (digest.SequenceEqual(expected))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private bool DeleteFile()
    {
        var deleted = TryDelete(path);
        TryDelete(TempPath);
        return deleted;
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("account: could not delete the saved session", ex);
            return false;
        }
    }

    internal sealed class CryptographicFailure(string message) : Exception(message);

    [SupportedOSPlatform("windows")]
    internal static class Dpapi
    {
        // An app-specific entropy keeps other programs of the same user from decrypting the file by accident.
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Hearthpulse.Account.v1");

        public static byte[] Protect(byte[] data) => Run(data, protect: true);

        public static byte[] Unprotect(byte[] data) => Run(data, protect: false);

        private static unsafe byte[] Run(byte[] data, bool protect)
        {
            fixed (byte* input = data)
            fixed (byte* entropy = Entropy)
            {
                var inBlob = new Blob { Size = data.Length, Data = (nint)input };
                var entropyBlob = new Blob { Size = Entropy.Length, Data = (nint)entropy };
                var ok = protect
                    ? CryptProtectData(ref inBlob, null, ref entropyBlob, 0, 0, UiForbidden, out var outBlob)
                    : CryptUnprotectData(ref inBlob, 0, ref entropyBlob, 0, 0, UiForbidden, out outBlob);
                if (!ok)
                {
                    throw new CryptographicFailure($"DPAPI failed ({Marshal.GetLastPInvokeError()})");
                }

                try
                {
                    var result = new byte[outBlob.Size];
                    Marshal.Copy(outBlob.Data, result, 0, outBlob.Size);
                    return result;
                }
                finally
                {
                    LocalFree(outBlob.Data);
                }
            }
        }

        private const int UiForbidden = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        private struct Blob
        {
            public int Size;
            public nint Data;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref Blob dataIn, string? description, ref Blob entropy, nint reserved, nint prompt, int flags, out Blob dataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(ref Blob dataIn, nint description, ref Blob entropy, nint reserved, nint prompt, int flags, out Blob dataOut);

        [DllImport("kernel32.dll")]
        private static extern nint LocalFree(nint memory);
    }
}
