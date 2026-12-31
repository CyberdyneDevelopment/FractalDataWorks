using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The four catalog child lists save and read back on a real SQL Server (FDW-9918).</summary>
public sealed class RealMsSqlCatalogChildListTests(CatalogDatabaseFixture fixture) : IClassFixture<CatalogDatabaseFixture>
{
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(typeof(GlossaryTermImplementationConfiguration), "GlossaryTerm")]
    [InlineData(typeof(DataSetAnnotationImplementationConfiguration), "DataSetAnnotation")]
    public void WritesBothChildListsOfACatalogRecord(Type implementation, string domain)
    {
        var lists = ConfigurationChildCommands.Check(implementation, domain, domain, NullLogger<RealMsSqlCatalogChildListTests>.Instance);

        lists.IsSuccess.ShouldBeTrue(lists.CurrentMessage);
        // A list the mapper does not take as child records is not walked, and its rows would never be written.
        lists.ShouldHaveSucceeded().ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGlossaryTermSavesItsRelatedTermsAndLinkedDataSets()
    {
        var gateway = await Gateway();
        var name = $"Churn-{Guid.NewGuid():N}";

        var saved = await Terms(gateway).Save(
            new GlossaryTermImplementationConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                Domain = "GlossaryTerm",
                Implementation = "GlossaryTerm",
                Definition = "Customers lost in a period",
                Owner = "dana",
                Steward = "lee",
                RelatedTerms = [new GlossaryTermRelationConfiguration { Name = "r", RelatedTermName = "Retention", RelationType = "Antonym" }],
                LinkedDataSets = [new GlossaryTermLinkedDataSetConfiguration { Name = "l", DataSetName = "Customers", FieldName = "LeftOn" }],
            },
            "GlossaryTerm", "GlossaryTerm", name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        var read = await Terms(gateway).Get(name, TestContext.Current.CancellationToken);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var term = read.ShouldHaveSucceeded().ShouldBeOfType<GlossaryTermImplementationConfiguration>();
        term.RelatedTerms.ShouldHaveSingleItem().RelatedTermName.ShouldBe("Retention");
        term.RelatedTerms[0].RelationType.ShouldBe("Antonym");
        term.LinkedDataSets.ShouldHaveSingleItem().DataSetName.ShouldBe("Customers");
        term.LinkedDataSets[0].FieldName.ShouldBe("LeftOn");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAnnotationSavesItsFieldNamesAndDescriptions()
    {
        var gateway = await Gateway();
        var name = $"Orders-{Guid.NewGuid():N}";
        // The description text lives in the descriptions tables, which this database does not hold: what the save hands over is what a read gets back.
        var held = new Dictionary<Guid, DescriptionEntry>();

        var saved = await Annotations(gateway, held).Save(
            new DataSetAnnotationImplementationConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                Domain = "DataSetAnnotation",
                Implementation = "DataSetAnnotation",
                DataSetName = name,
                FieldDescriptions = [new DataSetAnnotationFieldDescriptionConfiguration { Name = "d", FieldName = "Total", Description = "With tax" }],
                FieldBusinessNames = [new DataSetAnnotationFieldBusinessNameConfiguration { Name = "b", FieldName = "Total", BusinessName = "Order value" }],
            },
            "DataSetAnnotation", "DataSetAnnotation", name, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        var read = await Annotations(gateway, held).Get(name, TestContext.Current.CancellationToken);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var annotation = read.ShouldHaveSucceeded().ShouldBeOfType<DataSetAnnotationImplementationConfiguration>();
        annotation.FieldBusinessNames.ShouldHaveSingleItem().BusinessName.ShouldBe("Order value");
        var description = annotation.FieldDescriptions.ShouldHaveSingleItem();
        description.FieldName.ShouldBe("Total");
        description.Description.ShouldBe("With tax");
        held.Keys.ShouldBe([description.Id]);
    }

    private async Task<SqlServerConfigurationGateway> Gateway()
    {
        fixture.RequireDatabase();
        return new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open);
    }

    private static GlossaryTermConfigurationProvider Terms(SqlServerConfigurationGateway gateway)
    {
        var terms = new GlossaryTermConfigurationProvider(
            NullLogger<GlossaryTermConfigurationProvider>.Instance, gateway, CatalogDatabaseFixture.StoreName, CatalogDatabaseFixture.Schema, "GlossaryTerm");
        terms.Register("GlossaryTerm", new GlossaryTermImplementationConfigurationProvider(
            NullLogger<GlossaryTermImplementationConfigurationProvider>.Instance,
            gateway, CatalogDatabaseFixture.StoreName, CatalogDatabaseFixture.Schema, "GlossaryTermConfiguration"));
        return terms;
    }

    private static DataSetAnnotationConfigurationProvider Annotations(SqlServerConfigurationGateway gateway, Dictionary<Guid, DescriptionEntry> held)
    {
        var writer = new Mock<IDescriptionWriter>();
        writer
            .Setup(w => w.Describe(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        writer
            .Setup(w => w.DescribeOwned(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DescriptionOwner>(), It.IsAny<IReadOnlyList<OwnedDescription>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((string type, string subType, DescriptionOwner owner, IReadOnlyList<OwnedDescription> things, ConfigurationWriteScope _, CancellationToken _) =>
            {
                foreach (var thing in things)
                    held[thing.ThingId] = new DescriptionEntry(new DescriptionKey(type, subType, thing.ThingId, "en"), thing.ThingName, owner, thing.Text ?? string.Empty);
            })
            .ReturnsAsync(Result.Succeeded());

        var reader = new Mock<IDescriptionReader>();
        reader
            .Setup(r => r.ReadOwnedBy(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, DescriptionEntry>>.Succeeded(held));

        var queries = new Mock<IDescriptionQueries>();
        queries
            .Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string>()));

        var annotations = new DataSetAnnotationConfigurationProvider(
            NullLogger<DataSetAnnotationConfigurationProvider>.Instance, gateway, CatalogDatabaseFixture.StoreName, CatalogDatabaseFixture.Schema, "DataSetAnnotation",
            writer.Object, reader.Object, queries.Object);
        annotations.Register("DataSetAnnotation", new DataSetAnnotationImplementationConfigurationProvider(
            NullLogger<DataSetAnnotationImplementationConfigurationProvider>.Instance,
            gateway, CatalogDatabaseFixture.StoreName, CatalogDatabaseFixture.Schema, "DataSetAnnotationConfiguration"));
        return annotations;
    }
}
