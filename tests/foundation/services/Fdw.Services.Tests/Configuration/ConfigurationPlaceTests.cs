using System;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-9172 (h925): a provider whose place is stated by a row of the store is given the read of the place, so resolving it reads nothing; the place is read the first time a row is asked
/// for, a read that fails is not kept, and a place that is known is read once.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class ConfigurationPlaceTests
{
    private sealed class PlacedProvider : ImplementationProviderBase<DefaultConfigurationProviderGetByIdTests.TestChildConfig, ITestChildConfigImplementationConfiguration>
    {
        public PlacedProvider(Func<ConfigurationPlace> place)
            : base(
                NullLogger<ImplementationProviderBase<DefaultConfigurationProviderGetByIdTests.TestChildConfig, ITestChildConfigImplementationConfiguration>>.Instance,
                Mock.Of<IConfigurationGatewayProvider>(),
                place,
                "AzureKeyVaultSecretManager")
        {
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ConstructingOverAPlaceReadsNothing()
    {
        var reads = 0;

        _ = new PlacedProvider(() =>
        {
            reads++;
            return new ConfigurationPlace("PlatformConfiguration", "tenant");
        });

        reads.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ThePlaceIsReadTheFirstTimeAnyOfItsPartsIsAskedForAndOnceAfterThat()
    {
        var reads = 0;
        var sut = new PlacedProvider(() =>
        {
            reads++;
            return new ConfigurationPlace("PlatformConfiguration", "tenant");
        });

        sut.DataStoreName.ShouldBe("PlatformConfiguration");
        sut.PathName.ShouldBe("tenant");
        sut.DataStoreName.ShouldBe("PlatformConfiguration");

        reads.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void APlaceThatCannotBeReadThrowsAtTheAskAndTheNextAskReadsAgain()
    {
        var reads = 0;
        var sut = new PlacedProvider(() =>
        {
            reads++;
            return reads == 1
                ? throw new InvalidOperationException("the row is not there")
                : new ConfigurationPlace("PlatformConfiguration", "tenant");
        });

        Should.Throw<InvalidOperationException>(() => sut.DataStoreName).Message.ShouldContain("not there");
        sut.DataStoreName.ShouldBe("PlatformConfiguration");

        reads.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AProviderConstructedWithItsPlaceStatedAnswersItAtOnce()
    {
        var sut = new TestPlaced();

        sut.DataStoreName.ShouldBe("PlatformConfiguration");
        sut.PathName.ShouldBe("sec");
    }

    private sealed class TestPlaced : ImplementationProviderBase<DefaultConfigurationProviderGetByIdTests.TestChildConfig, ITestChildConfigImplementationConfiguration>
    {
        public TestPlaced()
            : base(
                NullLogger<ImplementationProviderBase<DefaultConfigurationProviderGetByIdTests.TestChildConfig, ITestChildConfigImplementationConfiguration>>.Instance,
                Mock.Of<IConfigurationGatewayProvider>(),
                "PlatformConfiguration",
                "sec",
                "AzureKeyVaultSecretManager")
        {
        }
    }
}
