using Fdw.Security.Hashing;
using Shouldly;

namespace Fdw.Security.Hashing.Tests;

public sealed class PersonalAccessTokenGeneratorTests
{
    private const string Base62Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private readonly PersonalAccessTokenGenerator _generator = new();

    [Fact]
    public void ATokenIsPrefixEnvironmentUnderscoreAnd32Base62Characters()
    {
        var token = _generator.Generate("fdw_pat_", "dev");

        token.ShouldStartWith("fdw_pat_dev_");
        var suffix = token["fdw_pat_dev_".Length..];
        suffix.Length.ShouldBe(32);
        suffix.ShouldAllBe(c => Base62Chars.Contains(c));
    }

    // FDW-8372: a host recognises a token by this form, so a token keeps it whatever prefix and environment it was generated with.
    [Theory]
    [InlineData("fdx_", "dev")]
    [InlineData("fdx_", "prod")]
    [InlineData("acme_", "agent")]
    [InlineData("a_much_longer_prefix_", "a_b")]
    public void EveryGeneratedTokenHasTheGeneratedForm(string prefix, string environment)
        => _generator.HasGeneratedForm(_generator.Generate(prefix, environment)).ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("fdx_dev_short")]
    [InlineData("0123456789ABCDEFGHIJKLMNOPQRSTUV")]
    [InlineData("fdx_dev-0123456789ABCDEFGHIJKLMNOPQRSTUV")]
    [InlineData("fdx_dev_0123456789ABCDEFGHIJKLMNOPQRST-V")]
    [InlineData("fdx_dev_0123456789ABCDEFGHIJKLMNOPQRSTUVW")]
    public void AnythingElseHasNot(string value)
        => _generator.HasGeneratedForm(value).ShouldBeFalse();

    [Fact]
    public void TwoTokensDiffer()
        => _generator.Generate("p_", "e").ShouldNotBe(_generator.Generate("p_", "e"));

    [Fact]
    public void ThePrefixIsTheFirstTwentyCharacters()
    {
        var token = _generator.Generate("fdw_pat_", "dev");

        _generator.ExtractPrefix(token).ShouldBe(token[..20]);
    }

    [Fact]
    public void AShortTokenIsItsOwnPrefix()
        => _generator.ExtractPrefix("short").ShouldBe("short");
}
