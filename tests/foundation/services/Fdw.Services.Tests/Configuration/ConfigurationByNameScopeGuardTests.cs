using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-10867: every by-name read of a configuration in the domain provider is scoped to the tenant the system context carries.
/// A by-name call to the command factory is scoped when a read threads the gateway's <c>SystemContextTenant</c> (through
/// <c>DomainRowByName</c> or the <c>systemTenant</c> argument) and a write or delete chooses the tenant's own member with
/// <c>GetInTenant</c> beside the plain by-name command. This guard fails a new by-name factory call that does neither, so the
/// scope is not dropped by a later edit; a kept call states its scope on or next to the same line.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class ConfigurationByNameScopeGuardTests
{
    // A by-name call to the command factory: Find or Get with the string name argument. The by-Id reads pass a Guid instead.
    private static readonly Regex ByNameCall = new(@"_commands\.(Find|Get)\(DataStoreName, PathName, name\b", RegexOptions.Compiled);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void EveryByNameFactoryCallInTheDomainProviderIsScopedToTheSystemContextTenant()
    {
        var files = ProviderSourceFiles().ToList();
        files.ShouldNotBeEmpty("the domain configuration provider source was not found to scan");

        var matched = 0;
        var unscoped = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!ByNameCall.IsMatch(lines[i]))
                    continue;

                matched++;

                // Scoped when the call threads the gateway's tenant (a read) or sits beside the own-tenant command (a write or delete).
                var window = string.Join('\n', lines[Math.Max(0, i - 3)..Math.Min(lines.Length, i + 4)]);
                if (window.Contains("SystemContextTenant", StringComparison.Ordinal) || window.Contains("GetInTenant(", StringComparison.Ordinal))
                    continue;

                unscoped.Add($"{Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}");
            }
        }

        // The known scoped sites: the by-name read (DomainRowByName) and the by-name write/delete choices (HoldIn, NameHolder, Delete).
        // A count below these means the factory's parameter names moved and the guard no longer sees them — stale, not safe.
        matched.ShouldBeGreaterThanOrEqualTo(4, "the by-name factory calls were not found; the guard's pattern is stale and must be updated");

        unscoped.ShouldBeEmpty(
            "a by-name configuration read must thread the system context's tenant (FDW-10867): a read through DomainRowByName or the systemTenant argument, a write or delete choosing the tenant's own member with GetInTenant. Unscoped by-name factory calls:\n"
            + string.Join('\n', unscoped));
    }

    private static IEnumerable<string> ProviderSourceFiles()
    {
        var directory = Path.Combine(SourceRoot(), "foundation", "services", "Fdw.Services", "Configuration");
        return Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "DomainConfigurationProviderBase*.cs") : [];
    }

    // The repo's src directory, found by walking up from the test assembly to the first folder that holds both
    // Directory.Build.props and src/ — public/ in our checkout (public/src/...), the repo root in the flattened GitHub
    // mirror (src/...). Both resolve to that src. Same marker as ConnectionSecretWritersGuardTests, green on GitHub.
    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
                return Path.Combine(directory.FullName, "src");

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the public/src folder (beside Directory.Build.props) above the test output directory.");
    }
}
