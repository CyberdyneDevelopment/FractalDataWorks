using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Commands.Data;

/// <summary>
/// Retires the current configuration rows that match and returns the key values of every row it
/// retired.
/// </summary>
/// <remarks>
/// A delete marks the rows deleted and leaves them current. A save retires the children of the version
/// it replaces without deleting them, because the new version re-inserts the children it still has.
/// </remarks>
[TypeOption(typeof(DataCommands), "ConfigurationRetire", RestrictToCurrentCompilation = true)]
public sealed class ConfigurationRetireCommand
    : ConfigurationWriteCommand<IReadOnlyDictionary<string, object?>>, IConfigurationRetireCommand
{
    private static readonly IReadOnlyDictionary<string, object?> NoFieldValues =
        new Dictionary<string, object?>(0, StringComparer.Ordinal);

    /// <summary>Initializes a retire of the rows whose fields hold these values.</summary>
    /// <param name="fieldValues">The field values to match, keyed by field name.</param>
    /// <param name="markDeleted">Whether the retired rows are marked deleted.</param>
    public ConfigurationRetireCommand(IReadOnlyDictionary<string, object?> fieldValues, bool markDeleted)
        : base("ConfigurationRetire", fieldValues)
    {
        FieldValues = fieldValues;
        KeyValues = [];
        MarkDeleted = markDeleted;
        ConfigurationRetireCommandLog<ConfigurationRetireCommand>.FieldMatchCreated(
            NullLogger<ConfigurationRetireCommand>.Instance, string.Join(", ", fieldValues.Keys), markDeleted);
    }

    /// <summary>Initializes a retire of the row whose declared key of <paramref name="keyType"/> holds these values.</summary>
    /// <param name="keyType">The type of the declared key to match on.</param>
    /// <param name="keyValues">The key's field values, in key-field order.</param>
    /// <param name="markDeleted">Whether the retired row is marked deleted.</param>
    public ConfigurationRetireCommand(KeyTypeBase keyType, IReadOnlyList<object?> keyValues, bool markDeleted)
        : base("ConfigurationRetire", NoFieldValues)
    {
        KeyType = keyType;
        KeyValues = keyValues;
        MarkDeleted = markDeleted;
        ConfigurationRetireCommandLog<ConfigurationRetireCommand>.KeyMatchCreated(
            NullLogger<ConfigurationRetireCommand>.Instance, keyType.Name, keyValues.Count, markDeleted);
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?>? FieldValues { get; }

    /// <inheritdoc/>
    public KeyTypeBase? KeyType { get; }

    /// <inheritdoc/>
    public IReadOnlyList<object?> KeyValues { get; }

    /// <inheritdoc/>
    public bool MarkDeleted { get; }

    /// <summary>
    /// Gets the version the retired row must still be, as the values that identify that one version; null when any current version is
    /// retired.
    /// </summary>
    /// <remarks>
    /// When it is stated and no row is retired, another change replaced that version first, and the command fails (FDW-8366). It is
    /// compared in the write itself, so it needs no lock and is the same on every store.
    /// </remarks>
    public IReadOnlyDictionary<string, object?>? ExpectedVersion { get; init; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IReadOnlyList<ExpandedCommand>> Expand(IStorageContainer container)
    {
        var log = NullLogger<ConfigurationRetireCommand>.Instance;
        if (container is not IDataContainer dataContainer)
            return Refused(ConfigurationWriteLog<ConfigurationRetireCommand>.ContainerHasNoKeys(log, CommandType, container.Name));

        var match = Match(dataContainer);
        if (!match.HasSucceeded(out var matchValue) || matchValue is null)
            return match.PassUp<IReadOnlyList<ExpandedCommand>>();

        match = OnlyExpectedVersion(dataContainer, matchValue);
        if (!match.HasSucceeded(out matchValue))
            return match.PassUp<IReadOnlyList<ExpandedCommand>>();

        var referenced = ReferencedFields(dataContainer);
        if (!referenced.HasSucceeded(out var referencedValue))
            return referenced.PassUp<IReadOnlyList<ExpandedCommand>>();

        var returned = Answered(dataContainer, referencedValue!, matchValue!);
        ConfigurationWriteLog<ConfigurationRetireCommand>.RetirePlanned(log, container.Name, string.Join(", ", matchValue!.Keys), MarkDeleted, string.Join(", ", returned));
        return Result<IReadOnlyList<ExpandedCommand>>.Succeeded(
        [
            ReadCurrentRows(matchValue, returned, notDeleted: MarkDeleted),
            FlagCurrentRows(matchValue, MarkDeleted ? DeletedColumn : CurrentColumn, flagValue: MarkDeleted),
        ]);
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(62021, 42023)]
    public override Result<ConfigurationWriteResult> Assemble(IReadOnlyList<ExpansionAnswer> answers)
        => answers.Count != 2 || answers[0].Rows is null
            ? Failure.From(
                ConfigurationWriteLog<ConfigurationRetireCommand>.AnswersNotAssemblable(NullLogger<ConfigurationRetireCommand>.Instance, CommandType, answers.Count))
            : Retired(answers[0].Rows!, answers[1].Affected);

    // The fields the retire answers for each row it closes: the ones children are filled from (or the match fields when nothing references the
    // container), and the container's Logical key, so whatever observes the removal of a row can tell which row went whatever the connection (FDW-9173).
    private static List<string> Answered(IDataContainer container, IReadOnlyList<string> referenced, IReadOnlyDictionary<string, object?> match)
    {
        List<string> fields = referenced.Count > 0 ? [.. referenced] : [.. match.Keys];
        if (container.LogicalKeyField() is { } logical && !fields.Contains(logical, StringComparer.Ordinal))
            fields.Add(logical);

        return fields;
    }

    // The count of the step that retires the row decides, never the rows read before it: two units can read the same version, and only
    // one of them can retire it.
    [ReturnsResultCodes(42023)]
    private Result<ConfigurationWriteResult> Retired(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, int retired)
        => ExpectedVersion is not null && retired == 0
            ? Failure.From(
                ConfigurationWriteLog<ConfigurationRetireCommand>.ExpectedVersionReplaced(NullLogger<ConfigurationRetireCommand>.Instance, CommandType))
            : Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult(rows, null));

    // Adds the version the row must still be to what the command matches; unchanged when the command states none.
    [ReturnsResultCodes(22019)]
    [ReturnsResultCodeRange(62017, 62018)]
    private Result<IReadOnlyDictionary<string, object?>> OnlyExpectedVersion(
        IDataContainer container, IReadOnlyDictionary<string, object?> match)
    {
        if (ExpectedVersion is not { } expected)
            return Result<IReadOnlyDictionary<string, object?>>.Succeeded(match);

        var log = NullLogger<ConfigurationRetireCommand>.Instance;
        if (expected.Count == 0)
            return Failure.From(ConfigurationWriteLog<ConfigurationRetireCommand>.NothingToMatch(log, container.Name));

        var narrowed = new Dictionary<string, object?>(match, StringComparer.Ordinal);
        foreach (var field in expected)
        {
            if (!container.Schema.Fields.Any(f => string.Equals(f.Name, field.Key, StringComparison.Ordinal)))
                return Failure.From(
                    ConfigurationWriteLog<ConfigurationRetireCommand>.MatchFieldNotDeclared(log, container.Name, field.Key));
            if (field.Value is null)
                return Failure.From(
                    ConfigurationWriteLog<ConfigurationRetireCommand>.MatchValueMissing(log, CommandType, container.Name, field.Key));

            narrowed[field.Key] = field.Value;
        }

        return Result<IReadOnlyDictionary<string, object?>>.Succeeded(narrowed);
    }

    // The fields to match and their values: the command's field values, or the fields of the key it names paired with its key
    // values. Every field must be one the container declares, and every one must have a value.
    [ReturnsResultCodes(22019, 62010)]
    [ReturnsResultCodeRange(62016, 62018)]
    private Result<IReadOnlyDictionary<string, object?>> Match(IDataContainer container)
    {
        var log = NullLogger<ConfigurationRetireCommand>.Instance;
        var match = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (KeyType is { } keyType)
        {
            var key = container.Keys.FirstOrDefault(k =>
                k.ReferencedContainer is null && string.Equals(k.KeyType.Name, keyType.Name, StringComparison.Ordinal) && k.KeyFields.Count > 0);
            if (key is null)
                return Failure.From(ConfigurationWriteLog<ConfigurationRetireCommand>.KeyNotDeclared(log, container.Name, keyType.Name));
            if (key.KeyFields.Count != KeyValues.Count)
                return Failure.From(
                    ConfigurationWriteLog<ConfigurationRetireCommand>.KeyValueCountMismatch(log, container.Name, keyType.Name, key.KeyFields.Count, KeyValues.Count));

            for (var i = 0; i < key.KeyFields.Count; i++)
                match[key.KeyFields[i].LocalField.Name] = KeyValues[i];
        }
        else if (FieldValues is { } fieldValues)
        {
            var declared = container.Schema.Fields;
            foreach (var field in fieldValues)
            {
                if (!declared.Any(f => string.Equals(f.Name, field.Key, StringComparison.Ordinal)))
                    return Failure.From(ConfigurationWriteLog<ConfigurationRetireCommand>.MatchFieldNotDeclared(log, container.Name, field.Key));
                match[field.Key] = field.Value;
            }
        }

        if (match.Count == 0)
            return Failure.From(ConfigurationWriteLog<ConfigurationRetireCommand>.NothingToMatch(log, container.Name));

        var empty = match.FirstOrDefault(m => m.Value is null);
        return empty.Key is not null
            ? Failure.From(ConfigurationWriteLog<ConfigurationRetireCommand>.MatchValueMissing(log, CommandType, container.Name, empty.Key))
            : Result<IReadOnlyDictionary<string, object?>>.Succeeded(match);
    }
}
