using System.Text.RegularExpressions;
using Fdw.Data;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Configuration;

namespace Fdw.Web.Api.Tests;

/// <summary>
/// Every child list a save writes to a table that hangs from its owner's durable Id declares how a save treats it (FDW-4240): without a
/// [ConfigurationChildCascade] the provider refuses every save of the owner (SERVICES-21067), and only a save through a real schema finds it
/// (FDW-9855). This walks the child lists of every configuration class the host can write and reads each child table's DDL.
/// </summary>
/// <remarks>
/// A table with a foreign key to a RowId hangs from that row: its rows are retired with the row's version and need no mode. A table with none
/// hangs from a durable Id. The runtime asks the same of the container metadata of the host's schema, which no framework test holds.
/// </remarks>
public sealed class DurableChildListCascadeModeTests
{
    // Aegis keeps these two in a file store, described by aegisSchema.json of reference-servicetypes, where each hangs from its owner's RowId
    // and so has no mode. No framework DDL describes their tables, and their save commands are in Fdw.Aegis, which this host does not load.
    private static readonly string[] KeptInAFileStore =
    [
        "ParameterAllowEntryConfiguration.PermittedValues",
        "PreApprovedCommandConfiguration.ParameterAllowList",
    ];

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static readonly Regex LineComment = new(@"--[^\r\n]*", RegexOptions.CultureInvariant, Patience);

    private static readonly Regex Table = new(
        @"CREATE\s+TABLE\s+\[?\w+\]?\.\[?(?<name>\w+)\]?(?<body>.*?)(?=^\s*GO\s*$|\z)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        Patience);

    private static readonly Regex ReferenceToARow = new(
        @"REFERENCES\s+\[?\w+\]?\.\[?\w+\]?\s*\(\s*\[?RowId\]?\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        Patience);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void EveryChildListThatHangsFromADurableIdDeclaresHowASaveTreatsIt()
    {
        var tables = TablesThatHangFromARow();
        var durable = new List<string>();
        var undeclared = new List<string>();
        var unplaced = new List<string>();

        foreach (var owner in ConfigurationValidatorCoverageTests.WrittenTypes())
        {
            var mapper = PocoMapperCollection.ByName(owner.Name);
            if (ReferenceEquals(mapper, PocoMapperCollection.NotFound))
            {
                unplaced.Add(owner.Name);
                continue;
            }

            // A tree list holds members of its owner's own type, saved on their own; the provider asks no mode of it.
            foreach (var child in mapper.CascadeChildren.Where(child => child.IsPropertyCollection || child.ChildType != owner))
            {
                var list = $"{owner.Name}.{child.BoundPropertyName}";
                var table = child.IsPropertyCollection
                    ? child.ChildContainerName
                    : ConfigurationCommands.All().FirstOrDefault(command => command.ConfigType == child.ChildType)?.ContainerName;

                if (string.IsNullOrEmpty(table) || !tables.TryGetValue(table, out var hangsFromARow))
                {
                    unplaced.Add(list);
                    continue;
                }

                if (hangsFromARow)
                    continue;

                durable.Add(list);
                if (string.IsNullOrEmpty(child.CascadeModeName) || ReferenceEquals(ChildCascadeModes.ByName(child.CascadeModeName), ChildCascadeModes.NotFound))
                    undeclared.Add(list);
            }
        }

        // Any other name is a list this test cannot judge (no one DDL answers for its table, or the class has no mapper): it fails here
        // rather than being skipped.
        unplaced.Order(StringComparer.Ordinal).ToArray().ShouldBe(KeptInAFileStore, string.Join("; ", unplaced));
        // The walk reached the evaluation kinds, so an empty answer below is not an empty walk.
        durable.ShouldContain("QualityInReferenceSetEvaluationConfiguration.Rules");
        durable.ShouldContain("WaitsEvaluationConfiguration.Rules");
        durable.ShouldContain("DateEvaluationConfiguration.Rules");
        undeclared.ShouldBeEmpty(string.Join("; ", undeclared));
    }

    // Each table of the framework's DDL, by name: whether it has a foreign key to a RowId. A name whose DDL files disagree is left out, so a
    // list written to it is reported instead of being judged by either.
    private static Dictionary<string, bool> TablesThatHangFromARow()
    {
        var found = Directory.EnumerateFiles(Sources(), "*.sql", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "obj" or "bin"))
            .SelectMany(path => Table.Matches(LineComment.Replace(File.ReadAllText(path), string.Empty)))
            .Select(match => (Name: match.Groups["name"].Value, HangsFromARow: ReferenceToARow.IsMatch(match.Groups["body"].Value)))
            .GroupBy(table => table.Name, StringComparer.Ordinal)
            .Where(named => named.Select(table => table.HangsFromARow).Distinct().Count() == 1)
            .ToDictionary(named => named.Key, named => named.First().HangsFromARow, StringComparer.Ordinal);

        found.ShouldNotBeEmpty();
        return found;
    }

    private static string Sources()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fdw.DeveloperKit.slnx")))
            directory = directory.Parent;

        return directory is null
            ? throw new InvalidOperationException("The framework sources were not found above the test output folder.")
            : Path.Combine(directory.FullName, "src");
    }
}
