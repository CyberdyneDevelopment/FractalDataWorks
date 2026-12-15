namespace Fdw.Security.Hashing;

/// <summary>Generates and parses Personal Access Tokens.</summary>
public interface IPersonalAccessTokenGenerator
{
    /// <summary>Generates a new random PAT in format <c>{prefix}{environment}_{base62suffix}</c>.</summary>
    /// <param name="prefix">The credential service's configured prefix (e.g. <c>fdx_</c>), used as given.</param>
    /// <param name="environment">The segment after the prefix: the environment for a PAT, <c>agent</c> for an agent key.</param>
    /// <returns>The raw token.</returns>
    string Generate(string prefix, string environment);

    /// <summary>Returns the first 20 characters of the token for safe display (e.g. <c>fdx_prod_K7mN2pQrXy</c>).</summary>
    string ExtractPrefix(string token);

    /// <summary>
    /// Whether a value has the form <see cref="Generate"/> gives every token, whatever prefix and environment it was generated with
    /// (FDW-8372): an underscore, then a suffix of exactly the generated length in base62. It says nothing about who holds the token.
    /// </summary>
    /// <param name="value">The value as presented.</param>
    /// <returns>True when the value has the generated form.</returns>
    bool HasGeneratedForm(string value);
}
