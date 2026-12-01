using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Tags.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tags.Tests;

/// <summary>
/// A tag's description lives in the descriptions table and not in <c>tag.TagConfiguration</c> (FDW-6208): the tag provider describes the tag in the unit of
/// its save and removes it with the tag; the domain provider's base reads the text with the tag's row (FDW-8147). The writer and the query parts are stand-ins,
/// so what is asserted is what the provider asks of them; <c>DescriptionServiceTests</c> covers what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class TagDescriptionsTests
{
    private static readonly Guid Urgent = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Archive = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private TagConfigurationProvider Provider()
        => new(
            NullLogger<TagConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "tag", "Tag",
            _writer.Object, _queries.Object);

    private static TagImplementationConfiguration Tag(Guid id, string name, string? description = null)
        => new() { Id = id, Name = name, Description = description, OwnerKind = "Tenant", OwnerId = Guid.Parse("00000000-0000-0000-0000-0000000000e1") };

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteAndOwnTextAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Provider();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<ITagImplementationConfiguration>>();
        provider.ShouldBeAssignableTo<IConfigurationOwnText<ITagImplementationConfiguration>>();
        provider.ShouldNotBeAssignableTo<IConfigurationReadObserver<ITagImplementationConfiguration>>();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<ITagImplementationConfiguration>>();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Needs an answer today")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedTagIsDescribedUnderTheTagTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Tag", "Text", Urgent, "urgent", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Provider().Written(Tag(Urgent, "urgent", text), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderReadsItsOwnTextWithItsRowAndItsListSearchesTheNameAndThatText()
    {
        var provider = Provider();
        var record = new TagImplementationConfiguration { Id = Guid.NewGuid(), Name = "described" };

        provider.SetOwnText(record, "The text the row read");

        record.Description.ShouldBe("The text the row read");
        provider.DescriptionType.ShouldBe("Tag");
        provider.SearchedFields.ShouldBe(["Name"]);
        provider.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.Descriptions.ShouldBeSameAs(_queries.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Tag", "Text", Urgent, "urgent", "Needs an answer today", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Provider().Written(Tag(Urgent, "urgent", "Needs an answer today"), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingATagRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Tag", Urgent, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var removed = await Provider().RemoveReferences(Urgent, null!, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }
}
