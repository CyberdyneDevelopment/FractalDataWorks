using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// The fill of a data set read reads the texts of the fields only for the data sets whose records hold fields (FDW-6124): a record-only read, as a list page makes,
/// carries none, and the read would fetch rows that nothing receives. The data sets' own texts are given to the records before the fill runs, joined to their rows
/// or read by the provider base (FDW-8143), so the fill reads none. The reader is strict, so a read the test did not expect fails it.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class DataSetFillReadsTests
{
    private const string Language = "en-US";
    private static readonly Guid WithFields = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid RecordOnly = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Field = Guid.Parse("00000000-0000-0000-0000-0000000000f1");

    private readonly Mock<IDescriptionReader> _reader = new(MockBehavior.Strict);

    private DataSetConfigurationProvider Provider()
        => new(
            NullLogger<DataSetConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "data", "DataSet",
            new UnavailablePlacement(), new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, _reader.Object,
            new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object,
            new Mock<Fdw.Services.Data.Transformations.ITransformationAttachmentProvider>(MockBehavior.Strict).Object,
            new global::System.Lazy<global::Fdw.Services.Data.IDataStoreConfigurationProvider>(() => new Mock<global::Fdw.Services.Data.IDataStoreConfigurationProvider>(MockBehavior.Strict).Object), new UnavailableAppLinks());

    private static SimpleDataSetConfiguration DataSet(Guid id, params Guid[] fields)
        => new()
        {
            Id = id,
            Name = "Orders",
            Implementation = SimpleDataSetConfiguration.ImplementationName,
            Fields = fields.Select(fieldId => new DataSetFieldConfiguration { Id = fieldId, Name = "Total" }).ToList(),
        };

    private static DescriptionEntry Entry(string type, Guid id, string text)
        => new(new DescriptionKey(type, DescriptionTextSubType.OptionName, id, Language), "Name", null, text);

    private void FieldTexts(params (Guid Id, string Text)[] texts)
        => _reader
            .Setup(r => r.ReadOwnedBy("DataSetField", DescriptionTextSubType.OptionName, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, DescriptionEntry>>.Success(texts.ToDictionary(text => text.Id, text => Entry("DataSetField", text.Id, text.Text))));

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARecordOnlyReadReadsNoDescriptions()
    {
        var records = new List<IDataSetImplementationConfiguration> { DataSet(RecordOnly) };

        var filled = await Provider().Read(records, null, TestContext.Current.CancellationToken);

        filled.IsSuccess.ShouldBeTrue(filled.CurrentMessage);
        // The record keeps the empty text it started with: its own description comes to it before this fill, joined to its row or read for it.
        records[0].Description.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadOfRecordsThatHoldFieldsReadsTheirFieldTextsOnceAndNotTheirOwn()
    {
        FieldTexts((Field, "The order total"));
        var records = new List<IDataSetImplementationConfiguration> { DataSet(WithFields, Field) };

        var filled = await Provider().Read(records, null, TestContext.Current.CancellationToken);

        filled.IsSuccess.ShouldBeTrue(filled.CurrentMessage);
        records[0].Fields.Single().Description.ShouldBe("The order total");
        _reader.Verify(r => r.ReadOwnedBy("DataSetField", DescriptionTextSubType.OptionName, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        _reader.Verify(r => r.ReadMany(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AMixedPageReadsFieldTextsForTheDataSetsThatHoldFieldsOnly()
    {
        FieldTexts((Field, "The order total"));
        var records = new List<IDataSetImplementationConfiguration> { DataSet(WithFields, Field), DataSet(RecordOnly) };

        var filled = await Provider().Read(records, null, TestContext.Current.CancellationToken);

        filled.IsSuccess.ShouldBeTrue(filled.CurrentMessage);
        _reader.Verify(
            r => r.ReadOwnedBy("DataSetField", DescriptionTextSubType.OptionName, It.Is<IReadOnlyCollection<Guid>>(owners => owners.SequenceEqual(new[] { WithFields })), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedReadOfTheFieldTextsIsTheAnswer()
    {
        _reader
            .Setup(r => r.ReadOwnedBy("DataSetField", DescriptionTextSubType.OptionName, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, DescriptionEntry>>.Failure(new GenericMessage(MessageSeverity.Error, "no language stated", "TST-61401")));

        var filled = await Provider().Read([DataSet(WithFields, Field)], null, TestContext.Current.CancellationToken);

        filled.IsFailure.ShouldBeTrue();
    }
}
