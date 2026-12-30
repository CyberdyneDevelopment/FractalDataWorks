using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of the settings a Read data options step stores (FDW-6261).</summary>
[Binding]
internal sealed class ReadDataOptionsStepSettingsSteps(ReadDataOptionsStepSettingsScenario scenario)
{
    private const string TableFile = "src/pipelines/Fdw.Services.Pipelines/Database/pipe.PipelineComponent.sql";

    private static readonly Regex ColumnLine = new(@"^\s*,?\s*\[?(?<name>[A-Za-z_][A-Za-z0-9_]*)\]?\s+(?<type>[A-Za-z]+)\b", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> NotColumns = new(StringComparer.OrdinalIgnoreCase) { "CONSTRAINT", "PRIMARY", "UNIQUE", "INDEX", "CHECK", "FOREIGN", "CREATE" };

    [Given("a stored row of a Read data options step with the options data store {string}, the options container {string} and the option values container {string}")]
    public void GivenAStoredRow(string optionsDataStore, string optionsContainer, string optionValuesContainer) =>
        scenario.Row = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Id"] = Guid.CreateVersion7(),
            ["Name"] = "options",
            ["ComponentType"] = "ReadDataOptions",
            ["OptionsDataStore"] = optionsDataStore,
            ["OptionsContainer"] = optionsContainer,
            ["OptionValuesContainer"] = optionValuesContainer,
        };

    [When("the row is read into a step and the step is written back")]
    public void WhenTheRowIsReadAndWrittenBack()
    {
        var mapper = Mapper();
        var read = mapper.MapFromDictionary(scenario.Row, NullLogger.Instance);
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        scenario.Step = readValue.ShouldBeOfType<PipelineComponentConfiguration>();
        scenario.Written = mapper.MapToParameters(scenario.Step);
    }

    [Then("the step states the options data store {string}, the options container {string} and the option values container {string}")]
    public void ThenTheStepStatesThem(string optionsDataStore, string optionsContainer, string optionValuesContainer)
    {
        var step = scenario.Step.ShouldNotBeNull();
        step.OptionsDataStore.ShouldBe(optionsDataStore);
        step.OptionsContainer.ShouldBe(optionsContainer);
        step.OptionValuesContainer.ShouldBe(optionValuesContainer);
    }

    [Then("the written step carries the three under the columns {string}, {string} and {string}")]
    public void ThenTheWrittenStepCarriesThem(string optionsDataStore, string optionsContainer, string optionValuesContainer)
    {
        var written = scenario.Written.ShouldNotBeNull();
        written[optionsDataStore].ShouldBe(scenario.Row[optionsDataStore]);
        written[optionsContainer].ShouldBe(scenario.Row[optionsContainer]);
        written[optionValuesContainer].ShouldBe(scenario.Row[optionValuesContainer]);
    }

    [Given("the table file of the components of a pipeline")]
    public void GivenTheTableFile()
    {
        var file = FindTableFile();
        scenario.Columns = [.. File.ReadAllLines(file).Select(line => ColumnLine.Match(line)).Where(match => match.Success && !NotColumns.Contains(match.Groups["name"].Value))
            .Select(match => match.Groups["name"].Value)];
        scenario.Columns.ShouldNotBeEmpty("no column was read from " + file);
    }

    [When("the stored settings of a step are listed")]
    public void WhenTheSettingsAreListed()
    {
        var childLists = typeof(PipelineComponentConfiguration).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(IsChildList)
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);
        scenario.Settings = [.. Mapper().GetPropertyNames().Where(name => !childLists.Contains(name))];
        scenario.Settings.Count.ShouldBeGreaterThan(50, "the settings of a step were not found by what they are");
    }

    [Then("every one is a column of that table under its own name")]
    public void ThenEveryOneIsAColumn()
    {
        var missing = scenario.Settings.Where(setting => !scenario.Columns.Contains(setting, StringComparer.Ordinal)).ToList();
        missing.ShouldBeEmpty("a setting with no column of its own name is lost on save: " + string.Join(", ", missing));
    }

    // The mapper registers itself in a module initializer of the assembly that declares the step, which runs when that module is first used: it is run here, so the lookup does not depend on
    // which scenario touched the assembly first.
    private static IPocoMapper Mapper()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(PipelineComponentConfiguration).Module.ModuleHandle);
        return PocoMapperCollection.ByName(nameof(PipelineComponentConfiguration));
    }

    private static bool IsChildList(PropertyInfo property) =>
        property.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(property.PropertyType);

    // The table file is found from the repository root, which is the folder holding both Directory.Build.props and src/ (the repo's own marker, as ConnectionNameScan.SourceRoot finds it):
    // the repository is public/ in the monorepo and the top folder of the flattened GitHub mirror, so no folder name above it is assumed (FDW-9025).
    private static string FindTableFile()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (!File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) || !Directory.Exists(Path.Combine(directory.FullName, "src")))
                continue;

            var file = Path.Combine(directory.FullName, TableFile);
            return File.Exists(file)
                ? file
                : throw new FileNotFoundException("the table file " + TableFile + " was not found in the repository root " + directory.FullName, file);
        }

        throw new DirectoryNotFoundException("the repository root (the folder holding Directory.Build.props and src) was not found above " + AppContext.BaseDirectory);
    }
}
