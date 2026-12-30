using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Results;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Makes the payload of a new pipeline from a template and the values given for its parameters (FDW-3379).
/// </summary>
/// <remarks>
/// <para>
/// A template is an ordinary pipeline whose declared parameters are the places to fill. Each parameter that is given a value is replaced everywhere its <c>{{Name}}</c>
/// appears (in settings, scripts, names and nested lists) and is removed from the new pipeline's parameters. A parameter that is not given stays a run parameter,
/// and so does every <c>{{Name}}</c> that refers to it.
/// </para>
/// <para>
/// The values are read and placed by the engine's own rules (<see cref="PipelineRunParameterValues"/> and <see cref="PipelineRunParameterReferences"/>): a name the
/// template does not declare, a name given twice and a text that is not a value of the declared type are refused naming the parameter, and a text value holds only
/// the characters a run parameter's value may. It works on the payload, so the result goes through the same read, check and save as a pipeline typed in the builder.
/// The new pipeline is not a template, and it records the template it was made from and that template's version.
/// </para>
/// </remarks>
public static class TemplateFill
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Makes the new pipeline's payload.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="template">The template as the API states it.</param>
    /// <param name="templateVersion">The version of the template, the time it was last changed; the new pipeline records it.</param>
    /// <param name="name">The name of the new pipeline.</param>
    /// <param name="values">The name and text of each value given.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The payload of the new pipeline, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<GraphPayload> Apply<TOwner>(
        GraphPayload template, DateTimeOffset templateVersion, string name, IReadOnlyList<KeyValuePair<string, string>> values, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(name))
            return GraphRefusal.From<GraphPayload>(Failure.From(PipelineEndpointLog<TOwner>.TemplatePipelineNameRequired(logger, template.Name)), logger);

        // Why only the parameters that are given: a parameter nobody gives stays a run parameter, so it must not be asked for, defaulted or refused here.
        var given = new HashSet<string>(values.Select(pair => pair.Key), StringComparer.OrdinalIgnoreCase);
        IEnumerable<IPipelineRunParameter> declared = [.. template.Parameters.Where(parameter => given.Contains(parameter.Name)).Select(parameter => new TemplateParameter(parameter))];
        var typed = PipelineRunParameterValues.Resolve(declared, values, logger);
        if (!typed.HasSucceeded(out var typedValue) || typedValue is null)
        {
            return GraphRefusal.From<GraphPayload>(typed.PassUp(), logger);
        }

        var root = JsonSerializer.SerializeToNode(template, Web);
        var filled = Fill(root, template.Name, typedValue, logger);
        if (!filled.IsSuccess)
        {
            return GraphRefusal.From<GraphPayload>(filled, logger);
        }

        if (root.Deserialize<GraphPayload>(Web) is not { } made)
        {
            return GraphRefusal.Of<GraphPayload>($"template '{template.Name}' could not be read back after its values were filled in", logger);
        }

        made.Name = name;
        made.IsTemplate = false;
        made.TemplateName = template.Name;
        made.TemplateVersion = templateVersion;
        made.Parameters = [.. made.Parameters.Where(parameter => !typedValue.ContainsKey(parameter.Name))];
        return Result<GraphPayload>.Succeeded(made);
    }

    // Replaces the references in every text under the node, in place; stops at the first refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result Fill<TOwner>(JsonNode? node, string owner, IReadOnlyDictionary<string, object?> values, ILogger<TOwner> logger)
    {
        return TemplateNodeFills.All().FirstOrDefault(kind => kind.Matches(node)) is { } fill && node is not null
            ? fill.Fill(node, child => FillChild(child, owner, values, logger))
            : Result.Succeeded();
    }

    // A text is replaced by its filled text; an object or array is filled in place and kept.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<JsonNode?> FillChild<TOwner>(JsonNode? child, string owner, IReadOnlyDictionary<string, object?> values, ILogger<TOwner> logger)
    {
        if (child is JsonValue value && value.TryGetValue<string>(out var text))
        {
            var resolved = PipelineRunParameterReferences.ResolveGiven(owner, text, values, logger);
            return !resolved.HasSucceeded(out var resolvedValue) || resolvedValue is null
                ? resolved.PassUp<JsonNode?>()
                : Result<JsonNode?>.Succeeded(JsonValue.Create(resolvedValue));
        }

        var filled = Fill(child, owner, values, logger);
        return !filled.IsSuccess
            ? filled.PassUp<JsonNode?>()
            : child?.DeepClone() is { } cloned ? Result<JsonNode?>.Succeeded(cloned) : Result<JsonNode?>.NoValue();
    }
}
