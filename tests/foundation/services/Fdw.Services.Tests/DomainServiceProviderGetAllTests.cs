using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Results;
using Fdw.Abstractions;
using static Fdw.Services.Tests.ServiceProviderLifetimeTests;

namespace Fdw.Services.Tests;

/// <summary>
/// FDW-3574: the base get-all reads every member through the domain configuration provider and
/// builds each one. It returned <c>Success([])</c> whatever was stored.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class DomainServiceProviderGetAllTests
{
    [Fact]
    public async Task GetAllBuildsEveryStoredMember()
    {
        var provider = Provider(new TestServiceConfigurationProvider(
        [
            new TestServiceConfiguration { Name = "first", Implementation = "TypeA", Value = "1" },
            new TestServiceConfiguration { Name = "second", Implementation = "TypeA", Value = "2" },
        ]));
        provider.Register("TypeA", () => new TestServiceImplementationProvider(new TestServiceFactory()));

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Select(s => s.ConfigurationValue).ShouldBe(["1", "2"]);
    }

    [Fact]
    public async Task GetAllAnswersAnEmptyListOnlyWhenNothingIsStored()
    {
        var provider = Provider(new TestServiceConfigurationProvider([]));
        provider.Register("TypeA", () => new TestServiceImplementationProvider(new TestServiceFactory()));

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetAllFailsWhenAMemberNamesAnUnregisteredImplementation()
    {
        var provider = Provider(new TestServiceConfigurationProvider(
        [
            new TestServiceConfiguration { Name = "first", Implementation = "TypeA" },
            new TestServiceConfiguration { Name = "orphan", Implementation = "NotRegistered" },
        ]));
        provider.Register("TypeA", () => new TestServiceImplementationProvider(new TestServiceFactory()));

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBe(ServicesResultCodes.ByName("NoFactoryRegistered"));
    }

    [Fact]
    public async Task GetAllPassesTheConfigurationReadFailureThrough()
    {
        var read = new GenericMessage("the configuration store is unreachable");
        var store = new Mock<IDomainConfigurationProvider<TestServiceConfiguration>>();
        store.Setup(s => s.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(read));
        var provider = Provider(store.Object);

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Messages.ShouldContain(read);
    }

    [Fact]
    public async Task GetAllFailsWithNoDomainConfigurationProvider()
    {
        var provider = new TestServiceProvider(NullLogger<TestServiceProvider>.Instance);

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBe(ServicesResultCodes.ByName("NoDomainConfigurationProvider"));
    }

    [Fact]
    public async Task GetAllPassesACancelledAdmissionUpAsCancelled()
    {
        // FDW-6830: a refused member is left out of the list; a cancelled admission is not a refusal, and the list answers cancelled.
        var provider = new CancelledAdmissionProvider();
        provider.Register(new TestServiceConfigurationProvider([new TestServiceConfiguration { Name = "first", Implementation = "TypeA" }])).IsSuccess.ShouldBeTrue();
        provider.Register("TypeA", () => new TestServiceImplementationProvider(new TestServiceFactory()));

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task GetAllCarriesAMemberThatIsNotAdmittedOnItsSuccess()
    {
        var provider = new RefusingAdmissionProvider();
        provider.Register(new TestServiceConfigurationProvider(
        [
            new TestServiceConfiguration { Name = "first", Implementation = "TypeA", Value = "1" },
            new TestServiceConfiguration { Name = "refused", Implementation = "TypeA", Value = "2" },
        ])).IsSuccess.ShouldBeTrue();
        provider.Register("TypeA", () => new TestServiceImplementationProvider(new TestServiceFactory()));

        var result = await provider.Get(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var services).ShouldBeTrue(result.CurrentMessage);
        services!.Select(s => s.ConfigurationValue).ShouldBe(["1"]);
        var leftOut = result.Messages.ShouldHaveSingleItem().ShouldBeOfType<LeftOutListMemberMessage>();
        leftOut.Member.Name.ShouldBe("refused");
        leftOut.Member.Implementation.ShouldBe("TypeA");
        leftOut.Code.ShouldBe("TEST-51000");
    }

    private static TestServiceProvider Provider(IDomainConfigurationProvider<TestServiceConfiguration> store)
    {
        var provider = new TestServiceProvider(NullLogger<TestServiceProvider>.Instance);
        provider.Register(store).IsSuccess.ShouldBeTrue();
        return provider;
    }

    // Refuses the member "refused" and admits every other.
    private sealed class RefusingAdmissionProvider : DomainServiceProviderBase<
        ITestService,
        TestServiceConfiguration,
        IServiceFactory<ITestService>,
        IDomainConfigurationProvider<TestServiceConfiguration>>
    {
        public RefusingAdmissionProvider()
            : base(NullLogger<RefusingAdmissionProvider>.Instance)
        {
        }

        protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.Whole;

        protected override Task<Result> Admit(TestServiceConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(string.Equals(configuration.Name, "refused", System.StringComparison.Ordinal)
                ? Failure.From(new GenericMessage(MessageSeverity.Error, "the member is disabled", "TEST-51000", "Test"))
                : Result.Succeeded());
    }

    // Every member's admission answers cancelled.
    private sealed class CancelledAdmissionProvider : DomainServiceProviderBase<
        ITestService,
        TestServiceConfiguration,
        IServiceFactory<ITestService>,
        IDomainConfigurationProvider<TestServiceConfiguration>>
    {
        public CancelledAdmissionProvider()
            : base(NullLogger<CancelledAdmissionProvider>.Instance)
        {
        }

        protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.Whole;

        protected override Task<Result> Admit(TestServiceConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());
    }
}
