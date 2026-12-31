using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Services.Pipelines.Webhooks;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-11040: the webhooks that hold rights, and their rights taken off.</summary>
[Trait("Category", "Security")]
public sealed class WebhookRunRightsHoldersTests
{
    private const string Kind = "Webhook";

    private static readonly Guid Tenant = Guid.Parse("11040000-0000-0000-0000-0000000000a1");
    private static readonly Guid Roled = Guid.Parse("11040000-0000-0000-0000-000000000002");
    private static readonly Guid Plain = Guid.Parse("11040000-0000-0000-0000-000000000003");
    private static readonly Guid Pipeline = Guid.Parse("11040000-0000-0000-0000-0000000000b1");

    private readonly List<WebhookTriggerConfiguration> _saved = [];
    private readonly List<bool> _readsUncached = [];
    private bool _switchedOff;

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADisabledWebhookStillHoldsItsRights()
    {
        _switchedOff = true;

        var holders = await Holders().Holders(TestContext.Current.CancellationToken);

        holders.ShouldHaveSucceeded().ShouldNotBeNull().Select(holder => holder.Id).ShouldBe([Roled], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OnlyTheWebhooksWithRunRolesHoldRights()
    {
        var holders = await Holders().Holders(TestContext.Current.CancellationToken);

        var held = holders.ShouldHaveSucceeded().ShouldNotBeNull();
        held.Select(holder => holder.Id).ShouldBe([Roled]);
        held.ShouldAllBe(holder => string.Equals(holder.Kind, RunRightsHolderKinds.Webhook, StringComparison.Ordinal) && holder.PipelineId == Pipeline);
        held.Single().RunRoles.ShouldBe(["Loader"]);
    }

    // FDW-11244: a webhook another host just made is not in this host's cache yet.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheHoldersAreReadFromTheStoreAndNotFromTheCache()
    {
        var holders = await Holders().Holders(TestContext.Current.CancellationToken);

        holders.IsSuccess.ShouldBeTrue(holders.CurrentMessage);
        _readsUncached.ShouldNotBeEmpty();
        _readsUncached.ShouldAllBe(uncached => uncached);
        UncachedConfigurationReads.IsActive.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task RemovingTheRightsTakesTheRunRolesAndSwitchesTheWebhookOff()
    {
        var removed = await Holders().RemoveRights(
            new RunRightsHolder(RunRightsHolderKinds.Webhook, Roled, Tenant, "roled", Pipeline, null, ["Loader"]), TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        var saved = _saved.ShouldHaveSingleItem();
        saved.Id.ShouldBe(Roled);
        saved.RunRoleNames.ShouldBeEmpty();
        saved.IsEnabled.ShouldBeFalse();
    }

    private WebhookTriggerConfiguration Stored(Guid id)
    {
        var stored = new WebhookTriggerConfiguration
        {
            Id = id, PipelineId = Pipeline, PipelineName = "Orders", IsEnabled = !_switchedOff, TenantId = Tenant, SecretHash = "stored-hash", SecretPrefix = "stored",
            SecretCreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        };
        if (id == Roled)
            stored.ReplaceRunRoles(["Loader"]);
        return stored;
    }

    // The real provider over two stored webhooks; what is saved is recorded.
    private WebhookRunRightsHolders Holders()
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(
            Tenant, "WebhookTrigger",
            (Row(Roled, "roled"), Tenant), (Row(Plain, "plain"), Tenant));

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        writer.Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string>()));

        var implementation = new Mock<IConfigurationWriteParticipant<IWebhookTriggerImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(WebhookTriggerConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) => Result<IWebhookTriggerImplementationConfiguration>.Succeeded(Stored(id)));
        implementation.Setup(p => p.GetSet(It.IsAny<IEnumerable<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<Guid> ids, int _, CancellationToken _) =>
                Result<IReadOnlyDictionary<Guid, IWebhookTriggerImplementationConfiguration>>.Succeeded(
                    ids.ToDictionary(id => id, id => (IWebhookTriggerImplementationConfiguration)Stored(id))))
            .Callback(() => _readsUncached.Add(UncachedConfigurationReads.IsActive));
        implementation.Setup(p => p.Save(
                It.IsAny<IWebhookTriggerImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((IWebhookTriggerImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _)
                => _saved.Add((WebhookTriggerConfiguration)record))
            .ReturnsAsync(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));

        var provider = new WebhookTriggerConfigurationProvider(
            NullLogger<WebhookTriggerConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "WebhookTrigger",
            writer.Object, queries.Object);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return new WebhookRunRightsHolders(provider, new AuthenticationContextAccessor());
    }

    private static DomainConfiguration Row(Guid id, string name) => new() { Id = id, Name = name, Domain = "WebhookTrigger", Implementation = Kind };
}
