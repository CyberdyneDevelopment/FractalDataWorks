using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Answering;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// The removal of ended run grants: those past the time the setting states go with their permissions, one that a schedule or an open answer request names stays, and what cannot be read removes nothing.
/// </summary>
public sealed class RunGrantCleanupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherTenant = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly List<EndedRunGrantRecord> _ended = [];
    private readonly List<ScheduleGrantLinkRecord> _schedules = [];
    private readonly List<EtlPipelineAnswerRequestRecord> _requests = [];
    private readonly List<(DeleteCommand Command, Guid? Tenant)> _deletes = [];
    private readonly List<IDataCommand> _reads = [];
    private readonly AuthenticationContextAccessor _authentication = new();
    private int? _retention = 3600;
    private int _commits;
    private bool _schedulesFail;
    private bool _requestsFail;
    private bool _deleteFails;

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private Guid Ended(Guid? tenant = null)
    {
        var grant = new EndedRunGrantRecord { Id = Guid.CreateVersion7(), TenantId = tenant is { } stated ? stated : Tenant, ExpiresAt = Now.AddDays(-1), ModifyDate = Now.AddDays(-2), IsCurrent = true };
        _ended.Add(grant);
        return grant.Id;
    }

    private static IGenericResult<IEnumerable<T>> Rows<T>(bool fails, IEnumerable<T> rows) =>
        fails ? GenericResult<IEnumerable<T>>.Failure(new GenericMessage("the store is down")) : GenericResult<IEnumerable<T>>.Success([.. rows]);

    private RunGrantCleanup Sut()
    {
        var platform = new Mock<IConfigurationGateway>();
        platform.Setup(g => g.Execute<IEnumerable<EndedRunGrantRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _reads.Add(command)).ReturnsAsync(() => Rows(false, _ended));
        platform.Setup(g => g.Execute<IEnumerable<ScheduleGrantLinkRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(_schedulesFail, _schedules));
        platform.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            var transaction = new Mock<IDataGatewayTransaction>();
            transaction.Setup(t => t.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                {
                    _deletes.Add((command.ShouldBeOfType<DeleteCommand>(), _authentication.Current?.ActiveTenantId));
                    return _deleteFails ? GenericResult<int>.Failure(new GenericMessage("the store is down")) : GenericResult<int>.Success(1);
                });
            transaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            {
                _commits++;
                return GenericResult.Success();
            });
            return GenericResult<IDataGatewayTransaction>.Success(transaction.Object);
        });
        var configuration = new Mock<IConfigurationGatewayProvider>();
        configuration.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(platform.Object));

        var operational = new Mock<IDataGateway>();
        operational.Setup(g => g.Execute<IEnumerable<EtlPipelineAnswerRequestRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(_requestsFail, _requests));
        var gateways = new Mock<IDataGatewayProvider>();
        // The gateway that refuses a person: the clean-up runs as the system only, so it needs no other.
        gateways.Setup(p => p.ByName(DataGatewayNames.HostServices)).Returns(operational.Object);

        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.RunGrantRetentionSeconds, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<StatedSetting<int>>.Success(_retention is { } stated ? StatedSetting<int>.Of(stated) : StatedSetting<int>.Nothing));
        return new RunGrantCleanup(configuration.Object, gateways.Object, settings.Object, new StatedPipelineRuns("OpsDb"), _authentication, new FixedClock(), NullLogger<RunGrantCleanup>.Instance);
    }

    private IEnumerable<Guid> Removed(string field) => _deletes.SelectMany(delete => Terms(delete.Command)).Where(term => term.PropertyName == field)
        .SelectMany(term => ((IEnumerable<object?>)term.Value!).OfType<Guid>());

    private static IEnumerable<FilterCondition> Terms(DeleteCommand delete) =>
        delete.Filter!.Root is FilterGroup many ? many.Nodes.OfType<FilterCondition>() : [delete.Filter.Root.ShouldBeOfType<FilterCondition>()];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnEndedGrantGoesWithItsPermissionsInOneTransactionAsItsOwnTenant()
    {
        var one = Ended();
        var other = Ended(OtherTenant);

        (await Sut().Remove(TestContext.Current.CancellationToken)).Value.ShouldBe(2);

        Removed("GrantId").ShouldBe([one, other]);
        Removed("Id").ShouldBe([one, other]);
        _deletes.Select(delete => delete.Tenant).ShouldBe([Tenant, Tenant, OtherTenant, OtherTenant]);
        _commits.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task OnlyGrantsThatEndedOrWereRevokedBeforeTheTimeKeptAreAskedFor()
    {
        await Sut().Remove(TestContext.Current.CancellationToken);

        var asked = _reads.Cast<IQueryCommand>().Select(read => read.Filter!.Root.ShouldBeOfType<FilterGroup>().Nodes.Cast<FilterCondition>().ToList()).ToList();
        asked.Count.ShouldBe(2);
        asked[0].ShouldContain(term => term.PropertyName == "ExpiresAt" && term.Operator.Name == "LessThan" && Equals(term.Value, Now.AddHours(-1)));
        asked[1].ShouldContain(term => term.PropertyName == "ModifyDate" && term.Operator.Name == "LessThan" && Equals(term.Value, Now.AddHours(-1)));
        asked[1].ShouldContain(term => term.PropertyName == "IsDeleted" && Equals(term.Value, true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task NothingIsRemovedWhileTheSettingStatesNoTime(int? retention)
    {
        Ended();
        _retention = retention;

        (await Sut().Remove(TestContext.Current.CancellationToken)).Value.ShouldBe(0);

        _reads.ShouldBeEmpty();
        _deletes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGrantAScheduleNamesStays()
    {
        var named = Ended();
        var free = Ended();
        _schedules.Add(new ScheduleGrantLinkRecord { RunGrantId = named });

        (await Sut().Remove(TestContext.Current.CancellationToken)).Value.ShouldBe(1);

        Removed("Id").ShouldBe([free]);
    }

    [Theory]
    [InlineData("Open", 1, true)]
    [InlineData("Open", -1, false)]
    [InlineData("Answered", -1, true)]
    [InlineData("Started", 1, false)]
    [InlineData("Expired", -1, false)]
    [InlineData("AStateOfALaterVersion", -1, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGrantAnAnswerRequestMayStillUseStays(string state, int expiresInHours, bool stays)
    {
        var grant = Ended();
        _requests.Add(new EtlPipelineAnswerRequestRecord { GrantId = grant, StateName = state, ExpiresAt = Now.AddHours(expiresInHours) });

        (await Sut().Remove(TestContext.Current.CancellationToken)).Value.ShouldBe(stays ? 0 : 1);

        _deletes.Count.ShouldBe(stays ? 0 : 2);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task WhatCannotBeReadRemovesNothing(bool schedulesFail, bool requestsFail)
    {
        Ended();
        (_schedulesFail, _requestsFail) = (schedulesFail, requestsFail);

        (await Sut().Remove(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _deletes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARemovalThatFailsIsNotCommitted()
    {
        Ended();
        _deleteFails = true;

        (await Sut().Remove(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _commits.ShouldBe(0);
    }
}
