using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;
using Match = System.Text.RegularExpressions.Match;

namespace Fdw.Services.Tests.Configuration;

/// <summary>FDW-10949: every domain provider is limited to the tenant of a system context, or gives the reason it is not.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class TenantLimitDeclaredGuardTests
{
    // The source has 82 domain providers. A scan that finds far fewer no longer reads the declarations.
    private const int FewestProviders = 75;

    private static readonly Regex Provider = new(
        @"(?<attributes>(?:^[ \t]*\[[^\n]*\][ \t]*\n)*)^[^\n/]*\bclass\s+(?<name>\w+)[^{;]*?:\s*DomainConfigurationProviderBase<(?<records>[^>]+)>(?<interfaces>[^{;]*)",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex TenantRecord = new(@"\bclass\s+(?<name>\w+)[^{;]*\bI(?:Tenant|Organization)OwnedDomainConfiguration\b", RegexOptions.Compiled);

    private static readonly Regex Reason = new(@"\[NotLimitedToTenant\(""[^""]+""\)\]", RegexOptions.Compiled);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void EveryDomainProviderIsLimitedToTheTenantOrGivesTheReasonItIsNot()
    {
        var sources = Sources();
        var tenantRecords = sources
            .SelectMany(source => TenantRecord.Matches(source).Select(match => match.Groups["name"].Value))
            .ToHashSet(StringComparer.Ordinal);
        var providers = sources
            .SelectMany(source => Provider.Matches(source))
            .Where(match => !string.Equals(match.Groups["name"].Value, "DomainConfigurationProviderBase", StringComparison.Ordinal))
            .ToList();

        providers.Count.ShouldBeGreaterThanOrEqualTo(FewestProviders, "the domain providers were not found; the pattern of this guard must be updated");

        providers.Where(provider => Declarations(provider, tenantRecords) != 1).Select(provider => provider.Groups["name"].Value).ShouldBeEmpty(
            "each of these providers must have exactly one of: IConfigurationTableCarriesTenant when its table has a TenantId column, "
            + "[NotLimitedToTenant(\"reason\")] when it has none or reaches further, or a record that holds its tenant");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("public sealed class Things\n    : DomainConfigurationProviderBase<IThing, Thing>,\n      IThings\n{", 0)]
    [InlineData("[NotLimitedToTenant(\"\")]\npublic sealed class Things : DomainConfigurationProviderBase<IThing>\n{", 0)]
    [InlineData("[NotLimitedToTenant(\"One set.\")]\npublic sealed class Things : DomainConfigurationProviderBase<IThing>\n{", 1)]
    [InlineData("public sealed class Things : DomainConfigurationProviderBase<IThing, Thing>, IConfigurationTableCarriesTenant\n{", 1)]
    [InlineData("public sealed class Things : DomainConfigurationProviderBase<IThing, OwnedThing>\n{", 1)]
    [InlineData("[NotLimitedToTenant(\"One set.\")]\npublic sealed class Things : DomainConfigurationProviderBase<IThing>, IConfigurationTableCarriesTenant\n{", 2)]
    public void TheGuardCountsTheDeclarationsOfAProvider(string source, int declarations)
        => Declarations(Provider.Matches(source).ShouldHaveSingleItem(), new HashSet<string>(StringComparer.Ordinal) { "OwnedThing" }).ShouldBe(declarations);

    private static int Declarations(Match provider, HashSet<string> tenantRecords)
        => (tenantRecords.Contains(provider.Groups["records"].Value.Split(',')[^1].Trim()) ? 1 : 0)
            + (provider.Groups["interfaces"].Value.Contains("IConfigurationTableCarriesTenant", StringComparison.Ordinal) ? 1 : 0)
            + (Reason.IsMatch(provider.Groups["attributes"].Value) ? 1 : 0);

    private static List<string> Sources()
    {
        var root = SourceRoot().ShouldNotBeNull("the source folder was not found");
        return
        [
            .. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(Path.GetRelativePath(root, file)))
                .Select(file => File.ReadAllText(file).ReplaceLineEndings("\n")),
        ];
    }

    private static bool IsBuildOutput(string file)
        => file.Split(Path.DirectorySeparatorChar).Any(folder => folder is "obj" or "bin");

    // The directory that holds public/src, walking up from the test assembly.
    private static string? SourceRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "public", "src")))
                return Path.Combine(directory.FullName, "public", "src");
        }

        return null;
    }
}
