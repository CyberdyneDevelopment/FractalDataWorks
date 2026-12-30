using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json.Nodes;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>A JSON object: each property is filled.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(TemplateNodeFills), "Object")]
public sealed class ObjectTemplateNodeFill : TemplateNodeFillBase
{
    /// <summary>Initializes a new instance of the <see cref="ObjectTemplateNodeFill"/> class.</summary>
    public ObjectTemplateNodeFill()
        : base("Object")
    {
    }

    /// <inheritdoc />
    public override bool Matches(JsonNode? node) => node is JsonObject;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result Fill(JsonNode node, Func<JsonNode?, Result<JsonNode?>> fillChild)
    {
        var properties = (JsonObject)node;
        foreach (var key in properties.Select(pair => pair.Key).ToList())
        {
            var replaced = fillChild(properties[key]);
            if (!replaced.HasSucceeded(out var replacedValue))
            {
                return replaced.PassUp();
            }

            properties[key] = replacedValue;
        }

        return Result.Succeeded();
    }
}
