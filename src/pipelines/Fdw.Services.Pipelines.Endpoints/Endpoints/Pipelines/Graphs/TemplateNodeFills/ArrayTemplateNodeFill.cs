using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>A JSON array: each item is filled.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(TemplateNodeFills), "Array")]
public sealed class ArrayTemplateNodeFill : TemplateNodeFillBase
{
    /// <summary>Initializes a new instance of the <see cref="ArrayTemplateNodeFill"/> class.</summary>
    public ArrayTemplateNodeFill()
        : base("Array")
    {
    }

    /// <inheritdoc />
    public override bool Matches(JsonNode? node) => node is JsonArray;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result Fill(JsonNode node, Func<JsonNode?, Result<JsonNode?>> fillChild)
    {
        var items = (JsonArray)node;
        for (var index = 0; index < items.Count; index++)
        {
            var replaced = fillChild(items[index]);
            if (!replaced.HasSucceeded(out var replacedValue))
            {
                return replaced.PassUp();
            }

            items[index] = replacedValue;
        }

        return Result.Succeeded();
    }
}
