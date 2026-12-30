using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Delimited.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Builds a container's field and key rows from a request, the same way wherever a container is
/// supplied: adding one to a path, or creating a store with its whole tree in one call (FDW-920).
/// </summary>
public static class DataStoreContainerBuilder
{
    private const string ForeignKeyType = "Foreign";
    private const int MaxSeparatorLength = 10;

    // The format families each format choice belongs to (FDW-3823): a choice is stated only for a container whose format reads or writes it.
    // A choice every reader takes (ContinueOnError) is not listed.
    private static readonly Dictionary<string, string[]> ChoiceFamilies = new(StringComparer.Ordinal)
    {
        [nameof(DataContainerConfiguration.PropertyNameCaseInsensitive)] = ["Json"],
        [nameof(DataContainerConfiguration.SkipValidation)] = ["Json"],
        [nameof(DataContainerConfiguration.UseElementContent)] = ["Xml"],
        [nameof(DataContainerConfiguration.IncludeAttributes)] = ["Xml"],
        [nameof(DataContainerConfiguration.RootElementName)] = ["Xml"],
        [nameof(DataContainerConfiguration.RowElementName)] = ["Xml"],
        [nameof(DataContainerConfiguration.OmitXmlDeclaration)] = ["Xml"],
        [nameof(DataContainerConfiguration.ContainsQuotedFields)] = ["Delimited"],
        [nameof(DataContainerConfiguration.Trim)] = ["Delimited", "FixedWidth"],
        [nameof(DataContainerConfiguration.QuoteChar)] = ["Delimited"],
        [nameof(DataContainerConfiguration.WriteByteOrderMark)] = ["Delimited"],
        [nameof(DataContainerConfiguration.NeutralizeFormulas)] = ["Delimited"],
    };

    /// <summary>
    /// Refuses a file option the container's format does not take: HasHeader for a container of the Delimited family
    /// (Delimited, Csv, Tsv) or Xlsx, Separator for the plain Delimited format only (Csv and Tsv define theirs),
    /// SheetName for an Xlsx one.
    /// </summary>
    /// <param name="containerName">The container, for the refusal.</param>
    /// <param name="format">The container's serialization format; null when it states none.</param>
    /// <param name="hasHeader">Whether the first row is a header, or null when not stated.</param>
    /// <param name="separator">The field separator, or null when not stated.</param>
    /// <param name="sheetName">The worksheet name, or null when not stated.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The refusal, a validation result whose code carries the reason for the caller; a success when every option stated is one the format takes.</returns>
    /// <remarks>
    /// An option that is not stated is never refused and never defaulted: the reader treats an absent
    /// key as not stated. A container with no format states none, so it takes none of them.
    /// </remarks>
    [ReturnsResultCodeRange(21019, 21021)]
    public static Result FileOptionsRefusal(
        string containerName, string? format, bool? hasHeader, string? separator, string? sheetName, ILogger logger)
    {
        if (hasHeader.HasValue && !IsOfDelimitedFamily(format) && !IsXlsx(format))
        {
            return NotForFormat(containerName, "HasHeader", "Delimited, Csv, Tsv or Xlsx", logger);
        }

        var separatorChecked = SeparatorRefusal(containerName, format, separator, logger);
        if (!separatorChecked.IsSuccess)
        {
            return separatorChecked;
        }

        return SheetNameRefusal(containerName, format, sheetName, logger);
    }

    /// <summary>
    /// Refuses a container of a store that finds its containers as files when the container's name already ends with
    /// its format's own extension.
    /// </summary>
    /// <param name="containerName">The container's name.</param>
    /// <param name="format">The container's serialization format; null when it states none.</param>
    /// <param name="storeAddressesContainersAsFiles">Whether the store type addresses a container as a file (<c>IDataStoreType.AddressesContainersAsFiles</c>).</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The refusal, or a success when the name is one the store can find.</returns>
    /// <remarks>
    /// The store adds the extension itself, so <c>people.xlsx</c> of format Xlsx is looked up as
    /// <c>people.xlsx.xlsx</c> and is never found. A format with no file extension, a format that does not
    /// resolve, and a store that does not address files, are not refused.
    /// </remarks>
    [ReturnsResultCodes(21022)]
    public static Result NameRefusal(
        string containerName, string? format, bool storeAddressesContainersAsFiles, ILogger logger)
    {
        if (!storeAddressesContainersAsFiles || string.IsNullOrEmpty(format))
        {
            return Result.Succeeded();
        }

        // Why the sentinel is excluded: a format that does not resolve is FormatTypes.NotFound, whose canonical extension
        // is the sentinel's own text ("NotFound"), not an empty string. It has no extension to refuse by.
        var formatType = FormatTypes.ByName(format);
        var extension = formatType.CanonicalFileExtension;
        if (ReferenceEquals(formatType, FormatTypes.NotFound)
            || extension.Length == 0
            || !containerName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Succeeded();
        }

        return Failure.From(DataServiceResultCodes.ByName("ContainerNameCarriesFormatExtension"), logger, ResultDetails.Create(
                "container", containerName, "extension", extension, "expected", containerName[..^extension.Length]));
    }

    /// <summary>
    /// Refuses a format choice the container's format does not take (FDW-3823): an XML element name on a JSON container, a quote
    /// character on an XML one. A choice that is not stated is not refused here; the reader or writer refuses it when its format needs it.
    /// </summary>
    /// <param name="containerName">The container, for the refusal.</param>
    /// <param name="format">The container's serialization format; null when it states none.</param>
    /// <param name="choices">The choices by name, each with its stated value or null.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The refusal, or a success when every choice stated is one the format takes.</returns>
    [ReturnsResultCodes(21019)]
    public static Result FormatChoicesRefusal(
        string containerName, string? format, IEnumerable<KeyValuePair<string, object?>> choices, ILogger logger)
    {
        var family = FamilyOf(format);
        var misfit = choices.FirstOrDefault(choice => choice.Value is not null
            && ChoiceFamilies.TryGetValue(choice.Key, out var families)
            && !families.Contains(family, StringComparer.Ordinal));
        return misfit.Key is null ? Result.Succeeded() : NotForFormat(containerName, misfit.Key, string.Join(" or ", ChoiceFamilies[misfit.Key]), logger);
    }

    // The family of the format the container names; empty for a container that names none or a format that does not resolve.
    private static string FamilyOf(string? format)
    {
        if (string.IsNullOrEmpty(format))
            return string.Empty;
        var formatType = FormatTypes.ByName(format);
        return ReferenceEquals(formatType, FormatTypes.NotFound) ? string.Empty : formatType.Family;
    }

    [ReturnsResultCodes(21019)]
    private static Result NotForFormat(string containerName, string option, string formats, ILogger logger)
        => Failure.From(DataServiceResultCodes.ByName("ContainerFileOptionNotForFormat"), logger, ResultDetails.Create("container", containerName, "option", option, "formats", formats));

    [ReturnsResultCodes(21019, 21021)]
    private static Result SeparatorRefusal(string containerName, string? format, string? separator, ILogger logger)
    {
        if (separator is null)
        {
            return Result.Succeeded();
        }

        if (!IsPlainDelimited(format))
        {
            return NotForFormat(containerName, "Separator", "Delimited", logger);
        }

        return separator.Length is 0 or > MaxSeparatorLength
            ? Failure.From(DataServiceResultCodes.ByName("ContainerSeparatorInvalid"), logger, ResultDetails.Create("container", containerName, "length", separator.Length))
            : Result.Succeeded();
    }

    [ReturnsResultCodeRange(21019, 21020)]
    private static Result SheetNameRefusal(string containerName, string? format, string? sheetName, ILogger logger)
    {
        if (sheetName is null)
        {
            return Result.Succeeded();
        }

        if (!IsXlsx(format))
        {
            return NotForFormat(containerName, "SheetName", "Xlsx", logger);
        }

        return XlsxRowWriterOptions.IsValidSheetName(sheetName)
            ? Result.Succeeded()
            : Failure.From(DataServiceResultCodes.ByName("ContainerSheetNameInvalid"), logger, ResultDetails.Create("container", containerName, "sheetName", sheetName));
    }

    // The plain Delimited format is the one that takes a separator of the container's own; Csv and Tsv define theirs.
    private static bool IsPlainDelimited(string? format) => string.Equals(format, "Delimited", StringComparison.OrdinalIgnoreCase);

    // The family is the name of the record source that reads the format (FDW-1315): Delimited, Csv and Tsv are one family.
    private static bool IsOfDelimitedFamily(string? format)
        => !string.IsNullOrEmpty(format)
            && FormatTypes.All().Any(f => !ReferenceEquals(f, FormatTypes.NotFound)
                && string.Equals(f.Name, format, StringComparison.OrdinalIgnoreCase)
                && string.Equals(f.Family, "Delimited", StringComparison.Ordinal));

    private static bool IsXlsx(string? format) => string.Equals(format, "Xlsx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Refuses a container that states no id (FDW-9984): a container is written with the id its keys are cited by, never one made up for it.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="containerName">The container's name, for the message.</param>
    /// <param name="id">The id the request states.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success when the container states an id; otherwise the refusal.</returns>
    [ReturnsResultCodes(21473)]
    public static Result IdRefusal<TOwner>(string containerName, Guid id, ILogger<TOwner> logger)
        => id == Guid.Empty ? Failure.From(DataStoreEndpointLog<TOwner>.ContainerIdMissing(logger, containerName)) : Result.Succeeded();

    /// <summary>Builds the container's field rows, pre-assigning each an Id.</summary>
    /// <param name="fields">The fields the caller supplied.</param>
    /// <returns>The field rows.</returns>
    /// <remarks>
    /// A key can only name a field the same request defines, and it does so by field name -- the
    /// field has no Id yet anywhere the caller could have read one. Assigning it here, before the
    /// keys are built, is what lets a key resolve that name to a real Id in the same call.
    /// </remarks>
    public static List<DataContainerFieldConfiguration> Fields(IEnumerable<CreateDataStoreContainerFieldRequest> fields)
    {
        return fields.Select(f => new DataContainerFieldConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = f.Name,
            DataType = f.DataType,
            FrameworkDataType = f.FrameworkDataType,
            IsNullable = f.IsNullable,
            Ordinal = f.Ordinal,
            IsSystemProvided = f.IsSystemProvided,
            DatumTypeId = f.DatumTypeId,
            Description = f.Description,
            ClassificationId = f.ClassificationId,
            MaxLength = f.MaxLength,
            Precision = f.Precision,
            Scale = f.Scale,
        }).ToList();
    }

    /// <summary>Builds the container's keys, resolving each key field and Foreign reference by name.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="dataStoreName">The store the container belongs to, for the log.</param>
    /// <param name="keys">The keys the caller supplied.</param>
    /// <param name="container">The container, with its fields already built.</param>
    /// <param name="referenceable">The containers a Foreign key may reference, each with its path and its keys built.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The key rows, or the first key that could not be resolved.</returns>
    /// <remarks>
    /// A key field is cited by its field's name, because the caller cannot know a field's Id before the same request creates it. A key is written with
    /// the Id the caller chose, and a Foreign key cites its target by that Id and by nothing else (FDW-9984): the key belongs to one container, so its Id says the
    /// container too, and no table name is stored or matched.
    /// </remarks>
    [ReturnsResultCodeRange(21001, 21002)]
    [ReturnsResultCodes(21472, 91010)]
    [ReturnsResultCodeRange(31005, 31007)]
    public static Result<List<DataContainerKeyConfiguration>> Keys<TOwner>(
        string dataStoreName,
        IEnumerable<CreateDataStoreContainerKeyRequest> keys,
        DataContainerConfiguration container,
        IEnumerable<ReferenceableContainer> referenceable,
        ILogger<TOwner> logger)
    {
        var candidates = referenceable.ToList();
        var built = new List<DataContainerKeyConfiguration>();
        foreach (var keyRequest in keys)
        {
            var key = Key(dataStoreName, keyRequest, container, candidates, logger);
            if (!key.HasSucceeded(out var keyValue) || keyValue is not { } resolved)
                return key.PassUp<List<DataContainerKeyConfiguration>>();

            built.Add(resolved);
        }

        return Result<List<DataContainerKeyConfiguration>>.Succeeded(built);
    }

    /// <summary>Whether a key references another container's key.</summary>
    /// <param name="key">The key the caller supplied.</param>
    /// <returns><see langword="true"/> for a Foreign key.</returns>
    public static bool IsForeign(CreateDataStoreContainerKeyRequest key)
    {
        return string.Equals(key.TypeId, ForeignKeyType, StringComparison.OrdinalIgnoreCase);
    }

    [ReturnsResultCodeRange(21001, 21002)]
    [ReturnsResultCodes(21472, 91010)]
    [ReturnsResultCodeRange(31005, 31007)]
    private static Result<DataContainerKeyConfiguration> Key<TOwner>(
        string dataStoreName,
        CreateDataStoreContainerKeyRequest keyRequest,
        DataContainerConfiguration container,
        List<ReferenceableContainer> candidates,
        ILogger<TOwner> logger)
    {
        if (KeyTypes.ByName(keyRequest.TypeId) == KeyTypes.NotFound)
        {
            return Failure.From(DataStoreEndpointLog<TOwner>.InvalidKeyType(logger, keyRequest.Name, keyRequest.TypeId));
        }

        if (keyRequest.Id == Guid.Empty)
            return Failure.From(DataStoreEndpointLog<TOwner>.KeyIdMissing(logger, keyRequest.Name, container.Name));

        var reference = ReferencedKeyId(dataStoreName, keyRequest, candidates, logger);
        if (!reference.HasSucceeded(out var referenceValue))
            return reference.PassUp<DataContainerKeyConfiguration>();

        var keyFields = KeyFields(keyRequest, container, logger);
        if (!keyFields.HasSucceeded(out var keyFieldsValue) || keyFieldsValue is not { } fields)
            return keyFields.PassUp<DataContainerKeyConfiguration>();

        return Result<DataContainerKeyConfiguration>.Succeeded(new DataContainerKeyConfiguration
        {
            Id = keyRequest.Id,
            Name = keyRequest.Name,
            TypeId = keyRequest.TypeId,
            Description = keyRequest.Description,
            ReferencedKeyId = referenceValue,
            KeyFields = fields,
        });
    }

    [ReturnsResultCodes(21002, 31007)]
    private static Result<Guid?> ReferencedKeyId<TOwner>(
        string dataStoreName,
        CreateDataStoreContainerKeyRequest keyRequest,
        List<ReferenceableContainer> candidates,
        ILogger<TOwner> logger)
    {
        if (!IsForeign(keyRequest))
            return Result<Guid?>.NoValue();

        if (keyRequest.ReferencedKeyId is not { } referencedKeyId || referencedKeyId == Guid.Empty)
            return Failure.From(DataStoreEndpointLog<TOwner>.ForeignKeyReferenceMissing(logger, keyRequest.Name));

        return candidates.Exists(candidate => candidate.Container.Keys.Exists(key => key.Id == referencedKeyId))
            ? Result<Guid?>.Succeeded(referencedKeyId)
            : Failure.From(DataStoreEndpointLog<TOwner>.ReferencedKeyNotFound(logger, keyRequest.Name, referencedKeyId, dataStoreName));
    }

    [ReturnsResultCodes(31005)]
    private static Result<List<DataContainerKeyFieldConfiguration>> KeyFields<TOwner>(
        CreateDataStoreContainerKeyRequest keyRequest,
        DataContainerConfiguration container,
        ILogger<TOwner> logger)
    {
        var keyFields = new List<DataContainerKeyFieldConfiguration>();
        foreach (var keyField in keyRequest.KeyFields)
        {
            var field = container.Fields.FirstOrDefault(
                f => string.Equals(f.Name, keyField.FieldName, StringComparison.OrdinalIgnoreCase));
            if (field is null)
            {
                return Failure.From(DataStoreEndpointLog<TOwner>.KeyFieldNotFoundInContainer(logger, keyRequest.Name, keyField.FieldName));
            }

            keyFields.Add(new DataContainerKeyFieldConfiguration
            {
                Id = Guid.CreateVersion7(),
                DataContainerFieldId = field.Id,
                Ordinal = keyField.Ordinal,
                KeyType = keyRequest.TypeId,
            });
        }

        return Result<List<DataContainerKeyFieldConfiguration>>.Succeeded(keyFields);
    }
}
