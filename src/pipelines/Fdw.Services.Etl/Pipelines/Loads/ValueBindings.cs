using System;
using System.Collections.Generic;
using Fdw.Commands.Data.ValueSources;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads.ValueSources;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Turns the value sources of a load row into command-layer bindings, and into the values a load that takes rows gives its
/// rows itself (FDW-1109).
/// </summary>
public static class ValueBindings
{
    /// <summary>Builds one binding per value source, in the order stated.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="sources">The value source rows.</param>
    /// <param name="owner">What they belong to, for refusal messages.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>The bindings, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<IReadOnlyList<ColumnValueBinding>> Build<TOwner>(
        IList<PipelineLoadValueSourceConfiguration> sources,
        string owner,
        ILogger<TOwner> logger)
    {
        var bindings = new List<ColumnValueBinding>(sources.Count);
        foreach (var source in sources)
        {
            var factory = ValueSourceFactories.ByName(source.SourceKind);
            if (ReferenceEquals(factory, ValueSourceFactories.NotFound))
                return Failure.From(PipelineRunLog<TOwner>.ValueSourceKindUnbuildable(logger, owner, source.ColumnName, source.SourceKind));

            var built = factory.Create(source, owner, logger);
            if (!built.HasSucceeded(out var builtValue))
                return built.PassUp<IReadOnlyList<ColumnValueBinding>>();
            bindings.Add(new ColumnValueBinding(source.ColumnName, builtValue!));
        }

        return Result<IReadOnlyList<ColumnValueBinding>>.Succeeded(bindings);
    }

    /// <summary>
    /// Gives each binding the producer of the value it puts in the rows of a load that takes rows (Insert, Update). A kind that needs
    /// the database to number or stamp the rows set-based cannot be given to rows, and is refused. So is a kind that only an insert may
    /// give, when the load replaces rows that exist.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="bindings">The bindings.</param>
    /// <param name="owner">What they belong to, for refusal messages.</param>
    /// <param name="loadKind">The kind of load, for refusal messages.</param>
    /// <param name="replacesRows">Whether the load changes rows that already exist, so an insert-only kind is refused.</param>
    /// <param name="now">The moment the load began, the same for every row.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>Column and value producer pairs, or the first refusal.</returns>
    [ReturnsResultCodes(20213)]
    public static Result<IReadOnlyList<KeyValuePair<string, Func<object?>>>> RowValues<TOwner>(
        IReadOnlyList<ColumnValueBinding> bindings,
        string owner,
        string loadKind,
        bool replacesRows,
        DateTimeOffset now,
        ILogger<TOwner> logger)
    {
        var values = new List<KeyValuePair<string, Func<object?>>>(bindings.Count);
        foreach (var binding in bindings)
        {
            var factory = ValueSourceFactories.ByName(binding.Source.Kind);
            if (ReferenceEquals(factory, ValueSourceFactories.NotFound) || !factory.SuppliesRowValue || (replacesRows && factory.InsertOnly))
                return Failure.From(PipelineRunLog<TOwner>.ValueSourceNotForLoad(logger, owner, binding.Column, binding.Source.Kind, loadKind));
            values.Add(new KeyValuePair<string, Func<object?>>(binding.Column, factory.RowValueProducer(binding.Source, now)));
        }

        return Result<IReadOnlyList<KeyValuePair<string, Func<object?>>>>.Succeeded(values);
    }
}
