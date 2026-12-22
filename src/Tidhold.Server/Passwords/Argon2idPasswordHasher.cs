using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Hashes account and link passwords with Argon2id through libsodium (ADR 0043). A hash is a PHC string that carries its own
/// salt, memory and passes, so a hash made under earlier settings still verifies. A hash weaker than the current settings,
/// or one made by Identity's former PBKDF2 hasher, verifies with <see cref="PasswordVerificationResult.SuccessRehashNeeded"/>
/// so that it is replaced at the next successful check.
/// </summary>
internal sealed partial class Argon2idPasswordHasher<TSubject>(
    IOptions<PasswordStorageOptions> options,
    IOptions<PasswordHasherOptions> legacyOptions,
    PasswordHashingGate gate,
    ILogger<Argon2idPasswordHasher<TSubject>> logger) : IPasswordHasher<TSubject>
    where TSubject : class
{
    private readonly PasswordHasher<TSubject> _legacy = new(legacyOptions);

    public string HashPassword(TSubject user, string password)
    {
        var cost = PasswordHashCost.Of(options.Value);
        return gate.Run(() => Compute(password, cost));
    }

    public PasswordVerificationResult VerifyHashedPassword(TSubject user, string hashedPassword, string providedPassword)
    {
        if (hashedPassword.StartsWith(PasswordHashCost.Prefix, StringComparison.Ordinal))
        {
            return VerifyArgon2id(user, hashedPassword, providedPassword);
        }

        // Identity's own formats are base64 text: anything else starting with '$' is another algorithm Tidhold never wrote.
        return hashedPassword.StartsWith('$') ? PasswordVerificationResult.Failed : VerifyLegacy(user, hashedPassword, providedPassword);
    }

    private PasswordVerificationResult VerifyArgon2id(TSubject user, string hashedPassword, string providedPassword)
    {
        if (PasswordHashCost.ReadFrom(hashedPassword) is not { } stored || hashedPassword.Length > Geralt.Argon2id.HashSize)
        {
            return PasswordVerificationResult.Failed;
        }

        // A hash read from a corrupted or tampered database could ask for gigabytes or billions of passes, and each attempt at
        // that account would hold a computation for minutes or take the process down. The ceilings are the ones the settings obey.
        if (stored.ExceedsCeiling)
        {
            LogRefusedCost(SubjectId(user));
            return PasswordVerificationResult.Failed;
        }

        // libsodium compares the computed hash with the stored one in constant time.
        if (!gate.Run(() => WithUtf8(providedPassword, bytes => Geralt.Argon2id.VerifyHash(hashedPassword, bytes))))
        {
            return PasswordVerificationResult.Failed;
        }

        return stored.IsBelow(PasswordHashCost.Of(options.Value)) ? PasswordVerificationResult.SuccessRehashNeeded : PasswordVerificationResult.Success;
    }

    private PasswordVerificationResult VerifyLegacy(TSubject user, string hashedPassword, string providedPassword)
    {
        try
        {
            var result = gate.Run(() => _legacy.VerifyHashedPassword(user, hashedPassword, providedPassword));
            return result == PasswordVerificationResult.Failed ? result : PasswordVerificationResult.SuccessRehashNeeded;
        }
        catch (FormatException)
        {
            // A stored value that is not base64 cannot be a hash Identity wrote: the password does not match it, and the
            // caller answers like any other wrong password.
            return PasswordVerificationResult.Failed;
        }
    }

    private static string SubjectId(TSubject user) => user switch
    {
        TidholdUser account => account.Id.ToString(),
        PublicLink link => link.Id.ToString(),
        _ => typeof(TSubject).Name,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored password hash of {SubjectId} asks for more memory or passes than Tidhold ever writes, so it was not computed and the password was refused. The database may be damaged: set a new password for it.")]
    private partial void LogRefusedCost(string subjectId);

    private static string Compute(string password, PasswordHashCost cost)
    {
        var encoded = new char[Geralt.Argon2id.HashSize];
        WithUtf8(password, bytes =>
        {
            Geralt.Argon2id.ComputeHash(encoded, bytes, cost.Iterations, cost.MemoryBytes);
            return true;
        });

        // libsodium writes a null-terminated string in the buffer it is given.
        var end = Array.IndexOf(encoded, '\0');
        return new string(encoded, 0, end < 0 ? encoded.Length : end);
    }

    // The password bytes are wiped once used, so they do not linger in a pooled buffer.
    private static T WithUtf8<T>(string password, Func<ReadOnlySpan<byte>, T> use)
    {
        var length = Encoding.UTF8.GetByteCount(password);
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            Encoding.UTF8.GetBytes(password, buffer);
            return use(buffer.AsSpan(0, length));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
