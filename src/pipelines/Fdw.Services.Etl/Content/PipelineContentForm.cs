using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Content;

/// <summary>The content form of a pipeline or a transformation, and its SHA-256.</summary>
/// <remarks>
/// Every public property is in the form unless it is declared out here, so a new one is compared without an edit. Members are written by name, and the items of a
/// list in the order of their own forms, so rows that a save makes again, with new ids and in another order, give the same form.
/// </remarks>
public sealed class PipelineContentForm : IPipelineContentForm
{
    // Out of every configuration: the ids and dates of rows, the owner, texts about the thing, and where it is drawn.
    private static readonly HashSet<string> OutEverywhere = new(StringComparer.Ordinal)
    {
        "Id", "CreateDate", "ModifyDate", "OrganizationId", "Description", "DescribedParameters", "Domain", "LayoutX", "LayoutY",
    };

    // Out of a pipeline itself: what does not change what a run does. A stage's IsEnabled does, so it is not listed above.
    private static readonly HashSet<string> OutOfPipeline = new(StringComparer.Ordinal)
    {
        "IsEnabled", "DisabledByFailureRuleAt", "DisabledByFailureRuleRunId", "IntendedFlows", "TemplateName", "TemplateVersion",
    };

    private readonly ILogger<PipelineContentForm> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineContentForm"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public PipelineContentForm(ILogger<PipelineContentForm>? logger = null)
    {
        _logger = logger ?? NullLogger<PipelineContentForm>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(60870, 91010)]
    public Result<string> Fingerprint(IImplementationConfiguration configuration)
    {
        var form = Form(configuration);
        return !form.HasSucceeded(out var formValue) || formValue is null
            ? form.PassUp<string>()
            : Result<string>.Succeeded(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(formValue))));
    }

    /// <summary>Gets the content form of a configuration.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The form, as JSON.</returns>
    [ReturnsResultCodes(60870, 91010)]
    internal Result<string> Form(IGenericConfiguration configuration)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            var written = WriteObject(writer, configuration);
            if (!written.IsSuccess)
            {
                return written.PassUp<string>();
            }
        }

        return Result<string>.Succeeded(Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>Gets whether a property is declared out of the content form.</summary>
    /// <param name="configuration">The configuration that has the property.</param>
    /// <param name="property">The property's name.</param>
    /// <returns>Whether it is out.</returns>
    internal static bool IsOut(IGenericConfiguration configuration, string property) =>
        OutEverywhere.Contains(property) || (configuration is IPipelineImplementationConfiguration && OutOfPipeline.Contains(property));

    [ReturnsResultCodes(60870)]
    private Result WriteObject(Utf8JsonWriter writer, IGenericConfiguration configuration)
    {
        writer.WriteStartObject();
        foreach (var property in configuration.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                     .Where(property => property.GetIndexParameters().Length == 0 && !IsOut(configuration, property.Name))
                     .OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            writer.WritePropertyName(property.Name);
            var written = WriteValue(writer, configuration, property.Name, property.GetValue(configuration));
            if (!written.IsSuccess)
            {
                return written;
            }
        }

        writer.WriteEndObject();
        return Result.Succeeded();
    }

    [ReturnsResultCodes(60870)]
    private Result WriteValue(Utf8JsonWriter writer, IGenericConfiguration owner, string member, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                return Result.Succeeded();
            case IGenericConfiguration nested:
                return WriteObject(writer, nested);
            case string text:
                writer.WriteStringValue(text);
                return Result.Succeeded();
            case bool flag:
                writer.WriteBooleanValue(flag);
                return Result.Succeeded();
            case int number:
                writer.WriteNumberValue(number);
                return Result.Succeeded();
            case long number:
                writer.WriteNumberValue(number);
                return Result.Succeeded();
            case decimal number:
                // Why G29: a stored decimal comes back with the column's scale, and 1.50 and 1.5 are one value.
                writer.WriteStringValue(number.ToString("G29", System.Globalization.CultureInfo.InvariantCulture));
                return Result.Succeeded();
            case Guid id:
                writer.WriteStringValue(id);
                return Result.Succeeded();
            case DateTimeOffset moment:
                writer.WriteStringValue(moment.UtcDateTime);
                return Result.Succeeded();
            case IEnumerable items:
                return WriteList(writer, owner, member, items);
            default:
                return Failure.From(PipelineContentLog<PipelineContentForm>.MemberNotComparable(_logger, owner.GetType().Name, member, value.GetType().Name));
        }
    }

    [ReturnsResultCodes(60870)]
    private Result WriteList(Utf8JsonWriter writer, IGenericConfiguration owner, string member, IEnumerable items)
    {
        var forms = new List<string>();
        foreach (var item in items)
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var itemWriter = new Utf8JsonWriter(buffer))
            {
                var written = WriteValue(itemWriter, owner, member, item);
                if (!written.IsSuccess)
                {
                    return written;
                }
            }

            forms.Add(Encoding.UTF8.GetString(buffer.WrittenSpan));
        }

        forms.Sort(StringComparer.Ordinal);
        writer.WriteStartArray();
        foreach (var form in forms)
        {
            writer.WriteRawValue(form);
        }

        writer.WriteEndArray();
        return Result.Succeeded();
    }
}
