using System;
using System.Security.Cryptography;
using System.Text;

namespace Fdw.Security.Hashing;

/// <summary>Generates Personal Access Tokens using cryptographically random bytes encoded in base-62.</summary>
public sealed class PersonalAccessTokenGenerator : IPersonalAccessTokenGenerator
{
    private const string Base62Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const int DisplayPrefixLength = 20;

    // One base62 character for each random byte, so the suffix is as long as the bytes are many.
    private const int SuffixLength = 32;

    /// <inheritdoc/>
    public string Generate(string prefix, string environment)
    {
        var randomBytes = new byte[SuffixLength];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        var suffix = ToBase62(randomBytes);
        return $"{prefix}{environment}_{suffix}";
    }

    /// <inheritdoc/>
    public string ExtractPrefix(string token)
        => token.Length <= DisplayPrefixLength ? token : token.Substring(0, DisplayPrefixLength);

    /// <inheritdoc />
    public bool HasGeneratedForm(string value)
    {
        var suffix = value.Length - SuffixLength;
        if (suffix < 1 || value[suffix - 1] != '_')
            return false;

        for (var i = suffix; i < value.Length; i++)
        {
            if (Base62Chars.IndexOf(value[i]) < 0)
                return false;
        }

        return true;
    }

    private static string ToBase62(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length);
        foreach (var b in bytes)
            sb.Append(Base62Chars[b % 62]);
        return sb.ToString();
    }
}
