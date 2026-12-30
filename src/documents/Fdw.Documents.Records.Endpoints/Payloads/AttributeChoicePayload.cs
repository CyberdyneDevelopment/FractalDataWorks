using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>One of the values an attribute may take.</summary>
public sealed record AttributeChoicePayload : IAttributeChoice
{
    /// <inheritdoc />
    public string Code { get; init; } = string.Empty;

    /// <inheritdoc />
    public string Label { get; init; } = string.Empty;
}
