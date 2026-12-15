using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-8053: how the policy reads the join setting. What a server's setting answers is in Features/InMemoryJoinSetting.feature, whose one test
/// class holds every case that depends on the declared value; these cases do not.
/// </summary>
public sealed class InMemoryJoinPolicyTests
{
    // The read goes through a connection that may join in memory and ask again; the nested ask is refused and the setting is read once.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task AReadOfTheSettingThatAsksForTheSettingIsRefusedAndNotReadInsideItself()
    {
        var settings = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        var policy = Policy(settings);
        IGenericResult<bool>? nested = null;
        settings.Setup(s => s.Get(ServerSettingStore.AskingForTheSetting(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                nested = await policy.IgnoresCase(TestContext.Current.CancellationToken);
                return GenericResult<ConfigurationPage<DomainConfiguration>>.Failure(ServerSettingStore.Refusal());
            });

        var outer = await policy.IgnoresCase(TestContext.Current.CancellationToken);

        outer.IsFailure.ShouldBeTrue();
        nested.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        nested.Messages.Select(message => message.Code).ShouldContain("INMEMORYJOIN-22955");
        settings.Verify(s => s.Get(ServerSettingStore.AskingForTheSetting(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task AJoinThatAsksWhileAnotherFlowIsReadingTheSettingIsAnswered()
    {
        var held = new TaskCompletionSource<IGenericResult<ConfigurationPage<DomainConfiguration>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var settings = ServerSettingStore.Holding(ServerSettingStore.Row("false"));
        settings.SetupSequence(s => s.Get(ServerSettingStore.AskingForTheSetting(), It.IsAny<CancellationToken>()))
            .Returns(held.Task)
            .ReturnsAsync(ServerSettingStore.Records(ServerSettingStore.Record()));
        var policy = Policy(settings);

        var first = policy.IgnoresCase(TestContext.Current.CancellationToken);
        var second = await policy.IgnoresCase(TestContext.Current.CancellationToken);

        first.IsCompleted.ShouldBeFalse();
        second.IsSuccess.ShouldBeTrue(second.CurrentMessage);
        second.Value.ShouldBeFalse();
        held.SetResult(ServerSettingStore.Records(ServerSettingStore.Record()));
        var answered = await first;
        answered.IsSuccess.ShouldBeTrue(answered.CurrentMessage);
        answered.Value.ShouldBeFalse();
    }

    // The flag ends with the read: a refused or failed read leaves the next ask in the same flow free to read.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW8053")]
    public async Task AJoinThatAsksAfterAFailedReadReadsTheSettingAgain()
    {
        var settings = ServerSettingStore.Unreadable();
        var policy = Policy(settings);

        await policy.IgnoresCase(TestContext.Current.CancellationToken);
        var again = await policy.IgnoresCase(TestContext.Current.CancellationToken);

        again.Messages.Select(message => message.Code).ShouldContain("INMEMORYJOIN-22952");
        settings.Verify(s => s.Get(ServerSettingStore.AskingForTheSetting(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task APageThatEndsInAFailureIsAFailedReadAndNotASettingNobodyStated()
    {
        var settings = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        settings.Setup(s => s.Get(ServerSettingStore.AskingForTheSetting(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationPage<DomainConfiguration>>.Success(new ConfigurationPage<DomainConfiguration>(
                0, 1, false, fail =>
                {
                    fail(GenericResult.Failure(ServerSettingStore.Refusal()));
                    return Array.Empty<DomainConfiguration>().ToAsyncEnumerable();
                })));

        var result = await Policy(settings).IgnoresCase(TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.Select(message => message.Code).ShouldContain("INMEMORYJOIN-22952");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ACancelledReadIsACancelAndNotAFailedSetting()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => Policy(ServerSettingStore.Unreadable()).IgnoresCase(cancelled.Token));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void TheSettingIsDefinedAsABooleanUnderTheNameTheOptionDeclares()
    {
        SettingDefinitions.InMemoryJoinIgnoresCase.ShouldBe(InMemoryJoinOption.InMemoryJoinIgnoresCase);
        SettingDefinitions.TryGet(SettingDefinitions.InMemoryJoinIgnoresCase, out var definition).ShouldBeTrue();
        definition.DataType.ShouldBe("Boolean");
    }

    private static InMemoryJoinPolicy Policy(Mock<IServerSettingConfigurationProvider> settings) =>
        new(settings.Object, NullLogger<InMemoryJoinPolicy>.Instance);
}
