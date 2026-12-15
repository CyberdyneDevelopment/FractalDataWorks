using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Authorization;

/// <summary>
/// Reads and writes RFC 9396 <c>authorization_details</c> (section 2): a JSON array of objects, each with a <c>type</c> declared in
/// <see cref="AuthorizationDetailTypes"/> and the common fields that type takes. A detail that cannot be read is refused with the RFC's
/// <c>invalid_authorization_details</c>; nothing is dropped or guessed.
/// </summary>
public static class AuthorizationDetailsJson
{
    /// <summary>Reads authorization details.</summary>
    /// <param name="json">The <c>authorization_details</c> value.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The details, or the first refusal.</returns>
    public static IGenericResult<IReadOnlyList<AuthorizationDetail>> Read(string json, ILogger logger)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return GenericResult<IReadOnlyList<AuthorizationDetail>>.Failure(AuthorizationDetailsLog.NotAnArray(logger, ex.Message));
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return GenericResult<IReadOnlyList<AuthorizationDetail>>.Failure(
                    AuthorizationDetailsLog.NotAnArray(logger, $"its value is a {document.RootElement.ValueKind}"));

            var details = new List<AuthorizationDetail>();
            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var detail = ReadOne(element, index, logger);
                if (detail.IsFailure) return detail.ToNewResult<IReadOnlyList<AuthorizationDetail>>();
                details.Add(detail.Value!);
                index++;
            }

            return GenericResult<IReadOnlyList<AuthorizationDetail>>.Success(details);
        }
    }

    /// <summary>Reads one authorization detail: a JSON object, as <see cref="WriteDetail"/> writes it and a claims principal carries it.</summary>
    /// <param name="json">The detail's JSON object.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The detail, or the refusal.</returns>
    public static IGenericResult<AuthorizationDetail> ReadDetail(string json, ILogger logger)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return GenericResult<AuthorizationDetail>.Failure(AuthorizationDetailsLog.NotAnArray(logger, ex.Message));
        }

        using (document)
        {
            return ReadOne(document.RootElement, 0, logger);
        }
    }

    /// <summary>Writes authorization details as the RFC's JSON array; a member a detail does not carry is left out.</summary>
    /// <param name="details">The details.</param>
    /// <returns>The JSON.</returns>
    public static string Write(IReadOnlyList<AuthorizationDetail> details)
        => Written(writer =>
        {
            writer.WriteStartArray();
            foreach (var detail in details) WriteObject(writer, detail);
            writer.WriteEndArray();
        });

    /// <summary>Writes one authorization detail as its JSON object: the shape a claims principal carries each detail in (FDW-9648).</summary>
    /// <param name="detail">The detail.</param>
    /// <returns>The JSON object.</returns>
    public static string WriteDetail(AuthorizationDetail detail) => Written(writer => WriteObject(writer, detail));

    private static string Written(Action<Utf8JsonWriter> write)
    {
        using var stream = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            write(writer);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteObject(Utf8JsonWriter writer, AuthorizationDetail detail)
    {
        writer.WriteStartObject();
        writer.WriteString(AuthorizationDetail.TypeMember, detail.Type);
        foreach (var member in AuthorizationDetailMembers.All())
        {
            var values = member.ValuesOf(detail);
            if (values.Count == 0) continue;
            writer.WriteStartArray(member.Name);
            foreach (var value in values) writer.WriteStringValue(value);
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static IGenericResult<AuthorizationDetail> ReadOne(JsonElement element, int index, ILogger logger)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return GenericResult<AuthorizationDetail>.Failure(AuthorizationDetailsLog.NotAnArray(logger, $"detail {index} is a {element.ValueKind}"));
        if (!element.TryGetProperty(AuthorizationDetail.TypeMember, out var typeElement) || typeElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(typeElement.GetString()))
            return GenericResult<AuthorizationDetail>.Failure(AuthorizationDetailsLog.TypeMissing(logger, index));

        var typeName = typeElement.GetString()!;
        var type = AuthorizationDetailTypes.ByName(typeName);
        if (ReferenceEquals(type, AuthorizationDetailTypes.NotFound))
            return GenericResult<AuthorizationDetail>.Failure(AuthorizationDetailsLog.TypeUnknown(
                logger, index, typeName, string.Join(", ", AuthorizationDetailTypes.All().Select(known => known.Name))));

        var read = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var member in AuthorizationDetailMembers.All())
        {
            var values = Member(element, member.Name, index, type, logger);
            if (values.IsFailure) return values.ToNewResult<AuthorizationDetail>();
            if (values.Value!.Count == 0 && type.Requires.Contains(member.Name, StringComparer.Ordinal))
                return GenericResult<AuthorizationDetail>.Failure(AuthorizationDetailsLog.FieldMissing(logger, index, type.Name, member.Name));
            read[member.Name] = values.Value!;
        }

        return GenericResult<AuthorizationDetail>.Success(new AuthorizationDetail(type.Name,
            read[AuthorizationDetailMembers.locations.Name], read[AuthorizationDetailMembers.actions.Name],
            read[AuthorizationDetailMembers.datatypes.Name], read[AuthorizationDetailMembers.identifiers.Name],
            read[AuthorizationDetailMembers.privileges.Name]));
    }

    private static IGenericResult<IReadOnlyList<string>> Member(
        JsonElement element, string member, int index, IAuthorizationDetailType type, ILogger logger)
    {
        if (!element.TryGetProperty(member, out var value))
            return GenericResult<IReadOnlyList<string>>.Success([]);

        if (!type.Uses.Contains(member, StringComparer.Ordinal) || value.ValueKind != JsonValueKind.Array
            || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
            return GenericResult<IReadOnlyList<string>>.Failure(AuthorizationDetailsLog.FieldNotTaken(logger, index, type.Name, member));

        return GenericResult<IReadOnlyList<string>>.Success([.. value.EnumerateArray().Select(item => item.GetString()!)]);
    }
}
