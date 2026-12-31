using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Xml.XPath;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Data.Transformations;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.DataSets;

/// <summary>
/// Extracts records from XML payloads using XPath expressions.
/// Strips all XML namespaces as preprocessing, then evaluates RecordSelector to find repeating elements,
/// and evaluates each FieldMapping's PhysicalFieldName as relative XPath per element.
/// All extracted values are raw string? — type coercion is the transform chain's responsibility.
/// </summary>
[TypeOption(typeof(DataSetSourceMapperTypes), "XPath")]
public sealed class XPathDataSetSourceMapper : DataSetSourceMapperTypeBase
{
    private static readonly ILogger<XPathDataSetSourceMapper> Logger = NullLogger<XPathDataSetSourceMapper>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="XPathDataSetSourceMapper"/> class.
    /// </summary>
    public XPathDataSetSourceMapper()
        : base(
            name: "XPath",
            displayName: "XPath",
            description: "Extracts records from XML payloads using XPath expressions.",
            category: "Mapper")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31001)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MapRecords(
        DataSetSourceMapperContext context,
        CancellationToken cancellationToken = default)
    {
        XElement root;
        try
        {
            root = ResolvePayload(context.Payload);
        }
        catch (Exception ex)
        {
            return Failure.From(DataSetSourceMapperLog<XPathDataSetSourceMapper>.PayloadParseFailed(Logger, Name, ex.Message));
        }

        StripNamespaces(root);

        IEnumerable<XElement> recordElements;
        try
        {
            var evaluated = root.XPathEvaluate(context.RecordSelector);

            recordElements = evaluated is IEnumerable<object> enumerable
                ? enumerable.OfType<XElement>().ToList()
                : Array.Empty<XElement>();
        }
        catch (Exception ex)
        {
            return Failure.From(DataSetSourceMapperLog<XPathDataSetSourceMapper>.RecordSelectorFailed(Logger, context.RecordSelector, Name, ex.Message));
        }

        var orderedMappings = context.FieldMappings
            .OrderBy(m => m.Ordinal)
            .ToList();

        var records = new List<Dictionary<string, object?>>();

        foreach (var element in recordElements)
        {
            var record = new Dictionary<string, object?>(StringComparer.Ordinal);

            foreach (var mapping in orderedMappings)
            {
                var logicalName = mapping.LogicalFieldName;

                if (string.IsNullOrEmpty(mapping.PhysicalFieldName))
                {
                    record[logicalName] = null;
                    continue;
                }

                try
                {
                    var value = EvaluateFieldXPath(element, mapping.PhysicalFieldName);
                    record[logicalName] = value;
                }
                catch (Exception ex)
                {
                    return Failure.From(DataSetSourceMapperLog<XPathDataSetSourceMapper>.FieldExtractionFailed(Logger, mapping.PhysicalFieldName, logicalName, Name, ex.Message));
                }

                var transformed = await ApplyTransforms(record, mapping, cancellationToken).ConfigureAwait(false);
                if (!transformed.IsSuccess)
                {
                    return transformed.PassUp<IReadOnlyList<Dictionary<string, object?>>>();
                }
            }

            records.Add(record);
        }

        return Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded(records);
    }

    // The transform chain of one mapping, in ascending ordinal order, applied to the record's value of the field: split out of MapRecords to keep
    // it under FDW007's complexity limit (build list r300). A non-success is handed back whole; MapRecords passes it up.
    [ReturnsResultCodes(31001)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static async Task<Result> ApplyTransforms(Dictionary<string, object?> record, SourceFieldMapping mapping, CancellationToken cancellationToken)
    {
        var logicalName = mapping.LogicalFieldName;
        foreach (var step in mapping.Transformations.OrderBy(s => s.Ordinal))
        {
            var typeOption = TransformationTypes.ByName(step.TransformType);
            if (typeOption == TransformationTypes.NotFound)
            {
                return Failure.From(DataSetSourceMapperLog<XPathDataSetSourceMapper>.TransformTypeNotFound(Logger, step.TransformType, logicalName));
            }

            if (typeOption is not FieldTransformationBase fieldTransformer)
            {
                return Failure.From(DataSetSourceMapperLog<XPathDataSetSourceMapper>.TransformTypeNotFieldTransformer(Logger, step.TransformType, logicalName));
            }

            var transformContext = new TransformationContext
            {
                OperatingDate = DateOnly.FromDateTime(DateTime.UtcNow),
                ExecutionTimestamp = DateTimeOffset.UtcNow,
                CurrentRecord = record,
                Parameters = step.Parameters,
                CancellationToken = cancellationToken
            };

            var stepResult = await fieldTransformer.Transform(record[logicalName], transformContext, cancellationToken).ConfigureAwait(false);
            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (stepResult.IsCancelled)
            {
                return stepResult.WithoutValue();
            }

            if (!stepResult.HasSucceeded(out var stepResultValue))
            {
                return stepResult.Caused(DataSetSourceMapperLog<XPathDataSetSourceMapper>.TransformStepFailed(Logger, step.TransformType, step.Ordinal, logicalName, (stepResult.IsFailure ? stepResult.FailureReason().Message : stepResult.CurrentMessage ?? string.Empty))).WithoutValue();
            }

            record[logicalName] = stepResultValue;
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// Resolves the payload to an XElement, handling both string and XElement input types.
    /// </summary>
    private static XElement ResolvePayload(object payload)
    {
        var kind = XPathPayloadKinds.OfValue(payload);
        return ReferenceEquals(kind, XPathPayloadKinds.NotFound)
            ? throw new InvalidOperationException(
                $"XPath mapper expects XElement or string payload, got {payload.GetType().Name}")
            : kind.Read(payload);
    }

    /// <summary>
    /// Removes all namespace declarations and prefixes from the element tree.
    /// </summary>
    private static void StripNamespaces(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf())
        {
            element.Name = element.Name.LocalName;

            var attributes = element.Attributes()
                .Where(a => a.IsNamespaceDeclaration || a.Name.Namespace != XNamespace.None)
                .ToList();

            foreach (var attr in attributes)
            {
                if (attr.IsNamespaceDeclaration)
                {
                    attr.Remove();
                }
                else
                {
                    var value = attr.Value;
                    attr.Remove();
                    element.SetAttributeValue(attr.Name.LocalName, value);
                }
            }
        }
    }

    /// <summary>
    /// Evaluates a relative XPath expression against an element and returns the string value.
    /// </summary>
    private static string? EvaluateFieldXPath(XElement element, string xpath)
    {
        var result = element.XPathEvaluate(xpath);

        if (result is IEnumerable<object> nodes)
        {
            var first = nodes.FirstOrDefault();
            return first is null ? null : XPathNodeKinds.OfValue(first).Text(first);
        }

        return result?.ToString();
    }
}
