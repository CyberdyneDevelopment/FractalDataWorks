using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>
/// Base class for the options of <see cref="FlowComponentBuilders"/>, using the CRTP pattern.
/// </summary>
/// <remarks>
/// The settings a component states have already been checked against its kind (every required one is there, none is
/// one the kind does not take), so a builder reads what its kind requires without testing for it. A flow component refuses what
/// it cannot work with by throwing an <see cref="ArgumentException"/> from its constructor; <see cref="Build"/> turns that into
/// a failure that names the component.
/// </remarks>
public abstract class FlowComponentBuilderBase : TypeOptionBase<FlowComponentBuilderBase>, IFlowComponentBuilder
{
    /// <summary>Initializes a new instance of the <see cref="FlowComponentBuilderBase"/> class.</summary>
    /// <param name="name">The component kind this builder builds.</param>
    protected FlowComponentBuilderBase(string name) : base(name)
    {
    }

    /// <inheritdoc />
    public virtual IReadOnlyList<Type> Needs => [];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IFlowComponent> Build(PipelineComponentConfiguration component, FlowBuildContext context)
    {
        var needs = context.NeedsMet(component, Needs);
        if (!needs.IsSuccess)
        {
            return needs.PassUp<IFlowComponent>();
        }

        try
        {
            var created = Create(component, context);
            return !created.HasSucceeded(out var createdValue) || createdValue is null ? created : MapInputs(component, createdValue, context);
        }
        catch (ArgumentException ex)
        {
            return Failure.From(GraphLog<FlowBuildContext>.ComponentInvalid(context.Logger, component.Name, component.ComponentType, ex.Message));
        }
    }

    // The component works on the rows its inputs map as they arrive (FDW-2013): each input that states a mapping is wrapped, whatever the kind.
    [ReturnsResultCodes(20001, 20956, 91010)]
    [ReturnsResultCodeRange(20958, 20959)]
    private static Result<IFlowComponent> MapInputs(PipelineComponentConfiguration component, IFlowComponent inner, FlowBuildContext context)
    {
        var mapped = component.Fields
            .Where(field => string.Equals(field.SettingName, ComponentTypeBase.MappingsSetting, StringComparison.OrdinalIgnoreCase))
            .Select(field => field.InputName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (mapped.Count == 0)
        {
            return Result<IFlowComponent>.Succeeded(inner);
        }

        var byInput = new Dictionary<string, IReadOnlyList<FlowFieldMap>>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in mapped)
        {
            if (input is null)
            {
                return Failure.From(GraphLog<FlowBuildContext>.ComponentInvalid(context.Logger, component.Name, component.ComponentType, "a mapping names no input"));
            }

            var maps = Maps(component, ComponentTypeBase.MappingsSetting, input, context);
            if (!maps.HasSucceeded(out var mapsValue) || mapsValue is null)
            {
                return maps.PassUp<IFlowComponent>();
            }

            byInput[input] = mapsValue;
        }

        return Result<IFlowComponent>.Succeeded(new FlowMappedComponent(inner, byInput, context.Logger));
    }

    /// <summary>Builds the flow component.</summary>
    /// <param name="component">The stored component.</param>
    /// <param name="context">What the run builds with.</param>
    /// <returns>The flow component, or the failure that says what the component's settings get wrong.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<IFlowComponent> Create(PipelineComponentConfiguration component, FlowBuildContext context);

    /// <summary>Reads a list of field mappings of one setting, in order.</summary>
    /// <param name="component">The stored component.</param>
    /// <param name="setting">The setting the mappings belong to.</param>
    /// <param name="inputName">The input node the mappings belong to, or <see langword="null"/> when the setting is not per input.</param>
    /// <param name="context">What the run builds with.</param>
    /// <returns>The mappings, or the failure that says which one is incomplete or unreadable.</returns>
    [ReturnsResultCodes(20001, 91010)]
    [ReturnsResultCodeRange(20958, 20959)]
    protected static Result<IReadOnlyList<FlowFieldMap>> Maps(
        PipelineComponentConfiguration component, string setting, string? inputName, FlowBuildContext context)
    {
        var maps = new List<FlowFieldMap>();
        var rows = component.Fields
            .Where(field => string.Equals(field.SettingName, setting, StringComparison.OrdinalIgnoreCase)
                && string.Equals(field.InputName, inputName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(field => field.Ordinal);
        foreach (var row in rows)
        {
            var made = MapOf(component, row, context);
            if (!made.HasSucceeded(out var madeValue) || madeValue is null)
            {
                return made.PassUp<IReadOnlyList<FlowFieldMap>>();
            }

            maps.Add(madeValue);
        }

        return Result<IReadOnlyList<FlowFieldMap>>.Succeeded(maps);
    }

    // One mapping: where its value comes from, and what it does to the value when it states a default, a chain, a type or a required flag (FDW-2000).
    [ReturnsResultCodes(20001, 91010)]
    [ReturnsResultCodeRange(20958, 20959)]
    private static Result<FlowFieldMap> MapOf(PipelineComponentConfiguration component, PipelineComponentFieldConfiguration row, FlowBuildContext context)
    {
        var plain = PlainMap(component, row, context);
        if (!plain.HasSucceeded(out var plainValue) || plainValue is null)
        {
            return plain;
        }

        var conversion = ConversionOf(component, row, context);
        if (!conversion.HasSucceeded(out var conversionValue))
        {
            return conversion.PassUp<FlowFieldMap>();
        }

        return conversionValue is null ? plain : Result<FlowFieldMap>.Succeeded(plainValue.WithConversion(conversionValue));
    }

    [ReturnsResultCodeRange(20958, 20959)]
    private static Result<FlowFieldMap> PlainMap(PipelineComponentConfiguration component, PipelineComponentFieldConfiguration row, FlowBuildContext context)
    {
        if (row.SourceField is not null)
        {
            return Result<FlowFieldMap>.Succeeded(FlowFieldMap.From(row.TargetField, row.SourceField));
        }

        if (string.IsNullOrWhiteSpace(row.ConstantType))
        {
            return Failure.From(GraphLog<FlowBuildContext>.FieldMappingIncomplete(context.Logger, component.Name, row.TargetField));
        }

        var type = DataTypes.ByName(row.ConstantType);
        if (ReferenceEquals(type, DataTypes.NotFound))
        {
            return Failure.From(GraphLog<FlowBuildContext>.FieldMappingIncomplete(context.Logger, component.Name, row.TargetField));
        }

        if (row.ConstantText is null)
        {
            return Result<FlowFieldMap>.Succeeded(FlowFieldMap.Of(row.TargetField, null));
        }

        return !type.Reads(row.ConstantText, out var value)
            ? Failure.From(GraphLog<FlowBuildContext>.ConstantUnreadable(context.Logger, component.Name, row.TargetField, row.ConstantText, row.ConstantType))
            : Result<FlowFieldMap>.Succeeded(FlowFieldMap.Of(row.TargetField, value));
    }

    // Null when the mapping states none of the four parts. A type a mapping may not convert to, a default the type cannot read and a chain the run did
    // not resolve are each a failure that names the mapping.
    [ReturnsResultCodes(20001)]
    private static Result<FlowFieldConversion?> ConversionOf(PipelineComponentConfiguration component, PipelineComponentFieldConfiguration row, FlowBuildContext context)
    {
        if (row.TargetType is null && row.DefaultText is null && !row.IsRequired && row.TransformationChain.Count == 0)
        {
            return Result<FlowFieldConversion?>.NoValue();
        }

        if (row.TargetType is { } targetType && !FieldTypeConversion.IsSupported(targetType))
        {
            return Failure.From(GraphLog<FlowBuildContext>.FieldConversionInvalid(context.Logger, component.Name, row.TargetField, $"the type '{targetType}' is not one a mapping converts to"));
        }

        if (row.TargetType is { } type && row.DefaultText is { } text && row.TransformationChain.Count == 0
            && !FieldTypeConversion.TryConvert(text, type, out _, out var unreadable))
        {
            return Failure.From(GraphLog<FlowBuildContext>.FieldConversionInvalid(context.Logger, component.Name, row.TargetField, $"the default '{text}' cannot be read as {type}: {unreadable}"));
        }

        IReadOnlyList<IFieldMappingTransformation> chain = [];
        if (row.TransformationChain.Count > 0 && !context.FieldChains.TryGetValue(row.Id, out chain!))
        {
            return Failure.From(GraphLog<FlowBuildContext>.FieldConversionInvalid(context.Logger, component.Name, row.TargetField, "its chain of transformations was not resolved for this run"));
        }

        return Result<FlowFieldConversion?>.Succeeded(new FlowFieldConversion(row.TargetType, row.DefaultText, row.IsRequired, chain));
    }

    /// <summary>Reads a list of columns of one setting, in order.</summary>
    /// <param name="component">The stored component.</param>
    /// <param name="setting">The setting the columns belong to.</param>
    /// <returns>The column names.</returns>
    protected static IReadOnlyList<string> Columns(PipelineComponentConfiguration component, string setting) =>
        [.. component.Columns
            .Where(column => string.Equals(column.SettingName, setting, StringComparison.OrdinalIgnoreCase))
            .OrderBy(column => column.Ordinal)
            .Select(column => column.ColumnName)];

    /// <summary>Makes the unmatched-rows rule a component's <c>unmatchedOutput</c> setting states.</summary>
    /// <param name="component">The stored component.</param>
    /// <returns>An unmatched row goes to the named output, or fails the run when none is named.</returns>
    protected static FlowUnmatched Unmatched(PipelineComponentConfiguration component) =>
        component.UnmatchedOutput is { } output ? FlowUnmatched.SendTo(output) : FlowUnmatched.Fail;
}
