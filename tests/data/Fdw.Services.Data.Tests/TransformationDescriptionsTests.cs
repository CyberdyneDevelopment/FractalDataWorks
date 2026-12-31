using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A transformation's description lives in the descriptions table and in none of the seven kinds' tables (FDW-6208): the transformation provider describes the
/// transformation in the unit of its save, declares the description a read takes with the transformation and a list searches (FDW-8146), and removes it with the
/// transformation. The writer and the query parts are strict stand-ins, so what is asserted is what the provider asks of them and what it does with their answer;
/// <c>DescriptionServiceTests</c> and <c>DescriptionQueriesTests</c> cover what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class TransformationDescriptionsTests
{
    private static readonly Guid Trim = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Active = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private TransformationConfigurationProvider Provider()
        => new(
            NullLogger<TransformationConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "transform", "Transformation",
            _writer.Object, _queries.Object, Mock.Of<IRunContentSaveGate>(MockBehavior.Strict));

    private static FilterTransformationConfiguration Filter(Guid id, string name, string? description = null)
        => new() { Id = id, Name = name, Description = description, Implementation = FilterTransformationConfiguration.ImplementationName };

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteObserverTheListSearchAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Provider();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<ITransformationImplementationConfiguration>>();
        var declared = provider.ShouldBeAssignableTo<IConfigurationOwnText<ITransformationImplementationConfiguration>>().ShouldNotBeNull();
        declared.DescriptionType.ShouldBe("Transformation");
        declared.SearchedFields.ShouldBe(["Name"]);
        declared.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<ITransformationImplementationConfiguration>>();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(typeof(FieldTransformationConfiguration))]
    [InlineData(typeof(MapTransformationConfiguration))]
    [InlineData(typeof(FilterTransformationConfiguration))]
    [InlineData(typeof(CalculateTransformationConfiguration))]
    [InlineData(typeof(BuiltTransformationConfiguration))]
    [InlineData(typeof(AggregateTransformationConfiguration))]
    [InlineData(typeof(LookupTransformationConfiguration))]
    public void NoKindsDescriptionIsStoredInItsOwnTable(Type kind)
    {
        // The member stays, so every caller still gets the text; the column is gone, so no read selects it and no save writes it.
        var description = kind.GetProperty("Description").ShouldNotBeNull();

        description.GetCustomAttribute<NotStoredAttribute>().ShouldNotBeNull();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Keeps the rows a person trimmed")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedTransformationIsDescribedUnderTheTransformationTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Transformation", "Text", Trim, "trim", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());

        var written = await Provider().Written(Filter(Trim, "trim", text), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Transformation", "Text", Trim, "trim", "Keeps the rows a person trimmed", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Provider().Written(Filter(Trim, "trim", "Keeps the rows a person trimmed"), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    // A real provider over a store that holds one domain row, and the implementation read that answers its record: the read the base makes for one member by id.
    private TransformationConfigurationProvider Holding(FilterTransformationConfiguration record)
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<DomainConfiguration>>.Succeeded([new DomainConfiguration { Id = record.Id, Name = record.Name, Domain = "Transformation", Implementation = "Held" }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get("PlatformConfiguration")).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var implementation = new Mock<IImplementationConfigurationProvider<ITransformationImplementationConfiguration>>();
        implementation.Setup(p => p.Get(record.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ITransformationImplementationConfiguration>.Succeeded(record));
        var provider = new TransformationConfigurationProvider(
            NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation", _writer.Object, _queries.Object, Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())));
        provider.Register("Held", implementation.Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadOfOneTransformationByIdTakesItsOwnDescription()
    {
        var record = Filter(Trim, "trim");
        _queries
            .Setup(q => q.OwnTexts("Transformation", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string> { [record.Id] = "Keeps the rows a person trimmed" }));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue.ShouldNotBeNull().Description.ShouldBe("Keeps the rows a person trimmed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionReadFailsTheReadOfOneTransformation()
    {
        var record = Filter(Trim, "trim");
        _queries
            .Setup(q => q.OwnTexts("Transformation", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("language not stated")));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingATransformationRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Transformation", Trim, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

        var removed = await Provider().RemoveReferences(Trim, null!, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }
}
