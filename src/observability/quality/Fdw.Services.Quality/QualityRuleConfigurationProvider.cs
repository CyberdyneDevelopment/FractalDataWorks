using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Quality.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality;

/// <summary>Supplies the QualityRule configuration.</summary>
/// <remarks>
/// A rule's <c>Description</c> and that of each of its reference values are not columns of the quality tables (FDW-6208): they are rows of the descriptions table under the
/// description types <c>QualityRule</c> and <c>QualityRuleReferenceValue</c> (owned by the rule), written in the unit of the rule's save, filled once for every set this provider
/// reads, and removed with the rule.
/// </remarks>
public sealed class QualityRuleConfigurationProvider
    : DomainConfigurationProviderBase<IQualityRuleImplementationConfiguration>,
      IQualityRuleConfigurationProvider,
      IConfigurationWriteObserver<IQualityRuleImplementationConfiguration>,
      IConfigurationReadObserver<IQualityRuleImplementationConfiguration>,
      IConfigurationOwnText<IQualityRuleImplementationConfiguration>,
      IReferencedConfigurationProvider<IQualityRuleImplementationConfiguration>
{
    private const string RuleType = QualityRuleDescriptionType.OptionName;
    private const string ValueType = QualityRuleReferenceValueDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="QualityRuleConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each rule's description, and each reference value's, in the unit of the rule's save (FDW-6208).</param>
    /// <param name="reader">Reads the descriptions of the reference values of the quality rules a read has just composed, once for the set (FDW-6208).</param>
    /// <param name="queries">Supplies the parts of the one query that searches the list of quality rules and reads each one's own description with its row (FDW-8147).</param>
    public QualityRuleConfigurationProvider(
        ILogger<QualityRuleConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionReader reader,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _reader = reader;
        _queries = queries;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A rule saved with no text removes the one it had; nothing invents one. Each reference value is described by the Id the save gave it, owned by the rule, so a save that holds
    /// fewer values removes the descriptions of the ones it dropped.
    /// </remarks>
    public async Task<IGenericResult> Written(IQualityRuleImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var described = await _writer.Describe(RuleType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken).ConfigureAwait(false);
        return described.IsFailure
            ? described
            : await _writer.DescribeOwned(
                ValueType, DescriptionSubType, new DescriptionOwner(record.Id, record.Name),
                [.. record.ReferenceValues.Select(value => new OwnedDescription(value.Id, value.Name, value.Description))], unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => RuleType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [ValueType];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>A quality rule with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    public void SetOwnText(IQualityRuleImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>Fills the reference values' texts; the rule's own text is read with its row (FDW-8147). A value with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    public async Task<IGenericResult> Read(IReadOnlyList<IQualityRuleImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
    {
        // The reference values' texts are read only for the rules whose records hold values: a record-only read carries none, and a read of their texts would fetch rows nothing receives.
        var owners = records.Where(rule => rule.ReferenceValues.Count > 0).Select(rule => rule.Id).ToList();
        if (owners.Count == 0)
            return GenericResult.Success();

        var texts = await _reader.ReadOwnedBy(ValueType, DescriptionSubType, owners, cancellationToken).ConfigureAwait(false);
        if (texts.IsFailure || texts.Value is not { } held)
            return texts;

        foreach (var value in records.SelectMany(rule => rule.ReferenceValues))
        {
            if (held.TryGetValue(value.Id, out var text))
                value.Description = text.Text;
        }

        return GenericResult.Success();
    }

    /// <inheritdoc />
    /// <remarks>A rule's descriptions and those of its reference values name it, so they go with it, in every language, before it is retired.</remarks>
    public async Task<IGenericResult> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var about = await _writer.DeleteAbout(RuleType, memberId, unit, cancellationToken).ConfigureAwait(false);
        return about.IsFailure
            ? about
            : await _writer.DeleteOwnedBy(ValueType, memberId, unit, cancellationToken).ConfigureAwait(false);
    }
}
