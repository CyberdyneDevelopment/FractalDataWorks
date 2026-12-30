using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Reads the run parameters a trigger or a schedule supplies against the parameters the pipeline declares (FDW-1109).
/// </summary>
/// <remarks>
/// Why one static resolver: the trigger, the schedule that passes parameters on every run and the engine all call it, so
/// they refuse the same things the same way: a name the pipeline does not declare, a name supplied twice, a required
/// parameter with no value, and a text that is not a value of the declared type. It never fills a missing value in: an
/// absent optional parameter stays absent. <see cref="LastSuccessfulRun"/> is the one name a pipeline does not declare; it
/// is the stored watermark, and a run may override it by supplying it as a DateTimeOffset.
/// </remarks>
public static class PipelineRunParameterValues
{
    /// <summary>The reserved run parameter that holds the time the pipeline's last successful run started.</summary>
    public const string LastSuccessfulRun = "LastSuccessfulRun";

    private const string WatermarkTypeName = "DateTimeOffset";

    /// <summary>
    /// Resolves the supplied name/value pairs to typed values.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="declared">The pipeline's declared parameters, or <see langword="null"/> when it declares none.</param>
    /// <param name="supplied">The name/value pairs a trigger or schedule supplies.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>The typed values by name (case-insensitive), or a failure naming the parameter and the reason.</returns>
    [ReturnsResultCodes(20253, 91010)]
    [ReturnsResultCodeRange(20001, 20002)]
    [ReturnsResultCodeRange(20201, 20204)]
    public static Result<IReadOnlyDictionary<string, object?>> Resolve<TOwner>(
        IEnumerable<IPipelineRunParameter>? declared,
        IReadOnlyList<KeyValuePair<string, string>> supplied,
        ILogger<TOwner> logger)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in supplied)
        {
            var read = ReadOne(declared, pair, values, logger);
            if (!read.IsSuccess)
                return read.PassUp<IReadOnlyDictionary<string, object?>>();
        }

        var required = FirstRequiredMissing(declared, values);
        if (required is not null)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterRequiredMissing(logger, required));

        var defaulted = ApplyDefaults(declared, values, logger);
        return !defaulted.IsSuccess
            ? defaulted.PassUp<IReadOnlyDictionary<string, object?>>()
            : Result<IReadOnlyDictionary<string, object?>>.Succeeded(values);
    }

    /// <summary>Lists the declared parameters a run did not give and that declare a default (FDW-1975): the ones whose value <see cref="Resolve"/> took from the pipeline.</summary>
    /// <param name="declared">The pipeline's declared parameters, or <see langword="null"/> when it declares none.</param>
    /// <param name="supplied">The names of the parameters the run gave.</param>
    /// <returns>The names of the parameters that got their default.</returns>
    public static IReadOnlySet<string> Defaulted(IEnumerable<IPipelineRunParameter>? declared, IEnumerable<string> supplied)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (declared is null)
            return names;

        var given = new HashSet<string>(supplied, StringComparer.OrdinalIgnoreCase);
        names.UnionWith(declared.Where(parameter => parameter.DefaultText is not null && !given.Contains(parameter.Name)).Select(parameter => parameter.Name));
        return names;
    }

    // A parameter the run did not give takes the default its pipeline declares, read as the parameter's own type; one with no default stays
    // absent, so a setting that names it fails the run saying so. The default is the designer's text, never a value chosen here.
    [ReturnsResultCodeRange(20001, 20002)]
    private static Result ApplyDefaults<TOwner>(IEnumerable<IPipelineRunParameter>? declared, Dictionary<string, object?> values, ILogger<TOwner> logger)
    {
        if (declared is null)
            return Result.Succeeded();

        foreach (var parameter in declared)
        {
            if (parameter.DefaultText is not { } text || values.ContainsKey(parameter.Name))
                continue;

            var type = DataTypes.ByName(parameter.ParameterType);
            object? value = null;
            JsonException? notJson = null;
            var readable = !ReferenceEquals(type, DataTypes.NotFound)
                && (parameter.IsList ? TryReadList(type, text, out value, out notJson) : TryReadSingle(type, text, out value));
            if (notJson is not null)
                return Failure.From(PipelineRunLog<TOwner>.RunParameterDefaultListNotJson(logger, notJson, parameter.Name));
            if (!readable)
                return Failure.From(PipelineRunLog<TOwner>.RunParameterDefaultUnreadable(logger, parameter.Name, Words((parameter.ParameterType, parameter.IsList))));

            values[parameter.Name] = value;
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// Checks values that are already typed (the ones a request or the execution options carry) against the declared
    /// parameters: every name is declared or reserved, every value is of its declared type, every required one is present.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="declared">The pipeline's declared parameters, or <see langword="null"/> when it declares none.</param>
    /// <param name="values">The typed values by name, or <see langword="null"/> when none were supplied.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>Success, or a failure naming the parameter and the reason.</returns>
    [ReturnsResultCodes(20201)]
    [ReturnsResultCodeRange(20203, 20204)]
    public static Result Verify<TOwner>(
        IEnumerable<IPipelineRunParameter>? declared,
        IReadOnlyDictionary<string, object?>? values,
        ILogger<TOwner> logger)
    {
        var held = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (values is not null)
        {
            foreach (var pair in values)
            {
                var checkedOne = VerifyOne(declared, pair, logger);
                if (!checkedOne.IsSuccess)
                    return checkedOne;
                held[pair.Key] = pair.Value;
            }
        }

        var required = FirstRequiredMissing(declared, held);
        return required is null
            ? Result.Succeeded()
            : Failure.From(PipelineRunLog<TOwner>.RunParameterRequiredMissing(logger, required));
    }

    /// <summary>
    /// Checks the names a caller binds against the declared parameters before any value exists: every name is declared or
    /// reserved, none repeats, and every required parameter is named (FDW-1381: a StartPipeline stage is judged when it is saved
    /// and when the run starts, and its values are only known when the run reaches it).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="declared">The pipeline's declared parameters, or <see langword="null"/> when it declares none.</param>
    /// <param name="names">The names the caller binds.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>Success, or a failure naming the parameter and the reason.</returns>
    [ReturnsResultCodeRange(20201, 20203)]
    public static Result VerifyNames<TOwner>(
        IEnumerable<IPipelineRunParameter>? declared,
        IReadOnlyList<string> names,
        ILogger<TOwner> logger)
    {
        var held = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (Find(declared, name) is null)
                return Failure.From(PipelineRunLog<TOwner>.RunParameterUndeclared(logger, name));
            if (!held.TryAdd(name, null))
                return Failure.From(PipelineRunLog<TOwner>.RunParameterRepeated(logger, name));
        }

        var required = FirstRequiredMissing(declared, held);
        return required is null
            ? Result.Succeeded()
            : Failure.From(PipelineRunLog<TOwner>.RunParameterRequiredMissing(logger, required));
    }

    [ReturnsResultCodes(20201, 20204)]
    private static Result VerifyOne<TOwner>(
        IEnumerable<IPipelineRunParameter>? declared,
        KeyValuePair<string, object?> pair,
        ILogger<TOwner> logger)
    {
        var found = Find(declared, pair.Key);
        if (found is not { } parameter)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterUndeclared(logger, pair.Key));

        var type = DataTypes.ByName(parameter.TypeName);
        var fits = !ReferenceEquals(type, DataTypes.NotFound) && pair.Value is not null
            && (parameter.IsList ? IsListOf(type, pair.Value) : type.ClrType == pair.Value.GetType());
        return fits
            ? Result.Succeeded()
            : Failure.From(PipelineRunLog<TOwner>.RunParameterUnreadable(logger, pair.Key, Words(parameter)));
    }

    // A list value is the items in order, each already of the item type (FDW-1745).
    private static bool IsListOf(IDataType type, object value) =>
        value is IReadOnlyList<object> { Count: > 0 } items && items.All(item => type.ClrType == item.GetType());

    [ReturnsResultCodes(20204, 20253)]
    [ReturnsResultCodeRange(20201, 20202)]
    private static Result ReadOne<TOwner>(
        IEnumerable<IPipelineRunParameter>? declared,
        KeyValuePair<string, string> pair,
        Dictionary<string, object?> values,
        ILogger<TOwner> logger)
    {
        var found = Find(declared, pair.Key);
        if (found is not { } parameter)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterUndeclared(logger, pair.Key));
        if (values.ContainsKey(pair.Key))
            return Failure.From(PipelineRunLog<TOwner>.RunParameterRepeated(logger, pair.Key));

        var type = DataTypes.ByName(parameter.TypeName);
        object? value = null;
        JsonException? notJson = null;
        var readable = !ReferenceEquals(type, DataTypes.NotFound)
            && (parameter.IsList ? TryReadList(type, pair.Value, out value, out notJson) : TryReadSingle(type, pair.Value, out value));
        if (notJson is not null)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterListNotJson(logger, notJson, pair.Key));
        if (!readable)
            return Failure.From(PipelineRunLog<TOwner>.RunParameterUnreadable(logger, pair.Key, Words(parameter)));

        values[pair.Key] = value;
        return Result.Succeeded();
    }

    private static bool TryReadSingle(IDataType type, string text, out object? value)
    {
        return type.Reads(text, out value);
    }

    // A list arrives as the text of a JSON array of items (a schedule keeps every parameter as text). Each item is converted to the
    // item type; an empty list, an item that is not a value of the type, or text that is not an array is unreadable. Nothing is skipped.
    // Text that is not JSON at all comes back as the parser's exception, so the refusal can say so (FDW-5189).
    private static bool TryReadList(IDataType type, string text, out object? value, out JsonException? notJson)
    {
        value = null;
        var items = ArrayItems(text, out notJson);
        if (items.Count == 0)
            return false;

        var typed = new List<object>(items.Count);
        foreach (var item in items)
        {
            if (!type.Reads(item, out var read))
                return false;
            typed.Add(read);
        }

        value = typed;
        return true;
    }

    // The items of a JSON array as text: JsonElement.ToString gives a string as itself and any other item (a number, true) as written. Not an array: no
    // items. Not JSON: no items, and the parser's exception.
    private static List<string> ArrayItems(string text, out JsonException? notJson)
    {
        notJson = null;
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Select(item => item.ToString())]
                : [];
        }
        catch (JsonException ex)
        {
            notJson = ex;
            return [];
        }
    }

    private static string Words((string TypeName, bool IsList) parameter) => parameter.IsList ? $"a list of {parameter.TypeName}" : parameter.TypeName;

    // The declared parameter a name refers to (its item type and whether it holds a list), or the reserved watermark; null when neither.
    private static (string TypeName, bool IsList)? Find(IEnumerable<IPipelineRunParameter>? declared, string name)
    {
        if (declared is not null)
        {
            foreach (var parameter in declared)
            {
                if (string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase))
                    return (parameter.ParameterType, parameter.IsList);
            }
        }

        return string.Equals(name, LastSuccessfulRun, StringComparison.OrdinalIgnoreCase) ? (WatermarkTypeName, false) : null;
    }

    private static string? FirstRequiredMissing(IEnumerable<IPipelineRunParameter>? declared, Dictionary<string, object?> values)
    {
        if (declared is null)
            return null;
        foreach (var parameter in declared)
        {
            if (parameter.IsRequired && !values.ContainsKey(parameter.Name))
                return parameter.Name;
        }

        return null;
    }
}
