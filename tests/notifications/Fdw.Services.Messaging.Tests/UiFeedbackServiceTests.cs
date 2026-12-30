using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Messages;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Configuration;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Tests.Shared;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// FDW-2143: <see cref="UiFeedbackService"/>, the UI comments testers pin to a screen. The gateway is a fake that answers every read with the rows it was
/// seeded with and records which container each write touched, so these tests are about what the service decides (what it refuses, who may do what, which
/// tenants a caller reaches, what a list is ordered by), not about the store's filtering.
/// </summary>
[Collection(MessagingDefaultsOverrideCollection.Name)]
public sealed class UiFeedbackServiceTests
{
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();
    private static readonly Guid SystemTenant = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");

    private sealed class StubGatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    private sealed class StubAccessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    // The settings the service reads: only the setting that maps routes to the permissions that answer them, as the fixture states it.
    private sealed class StubSettings(Fixture fixture) : IEffectiveSettingsProvider
    {

        public Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default)
            => Task.FromResult(TryGetEffectiveValue<T>(settingName, out var value, tenantId, roleName)
                ? Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Of(value))
                : Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Nothing));

        public bool TryGetEffectiveValue<T>(string settingName, out T value, Guid? tenantId = null, string? roleName = null)
        {
            if (string.Equals(settingName, SettingDefinitions.UiFeedbackQuestionAnswerers, StringComparison.Ordinal) && fixture.AnswerersSetting is { } stated)
            {
                value = (T)(object)stated;
                return true;
            }

            value = default!;
            return false;
        }
    }

    private sealed class Fixture
    {
        public Fixture()
            : this(Declared())
        {
        }

        public Fixture(UiFeedbackLimits limits)
        {
            var gateway = new Mock<IDataGateway>(MockBehavior.Loose);
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                {
                    RowReads.Add(command);
                    return RowsReadBringsNothing ? Result<IEnumerable<UiFeedbackRow>>.NoValue() : Result<IEnumerable<UiFeedbackRow>>.Succeeded(Rows.ToList());
                });
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackAnchorRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IEnumerable<UiFeedbackAnchorRow>>.Succeeded(Anchors.ToList()));
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackTagRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IEnumerable<UiFeedbackTagRow>>.Succeeded(Tags.ToList()));
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackScreenshotRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IEnumerable<UiFeedbackScreenshotRow>>.Succeeded(Pictures.ToList()));
            gateway
                .Setup(g => g.Execute<IEnumerable<AlertActionRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IEnumerable<AlertActionRow>>.Succeeded(Acks.ToList()));
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackAgreementRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => ScriptedAgreementReads.Count > 0
                    ? ScriptedAgreementReads.Dequeue()
                    : Result<IEnumerable<UiFeedbackAgreementRow>>.Succeeded(Agreements.ToList()));
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackCommentMarkRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IEnumerable<UiFeedbackCommentMarkRow>>.Succeeded(Comments.Select(c => new UiFeedbackCommentMarkRow { FeedbackId = c.FeedbackId }).ToList()));
            gateway
                .Setup(g => g.Execute<IEnumerable<UiFeedbackCommentRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IEnumerable<UiFeedbackCommentRow>>.Succeeded(Comments.ToList()));
            gateway
                .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Returns<IDataCommand, DataStoreTarget, CancellationToken>((_, target, _) =>
                {
                    Writes.Add(target.Container);
                    return Task.FromResult<Result<int>>(
                        Writes.Count == FailWrite ? Failure.From(new Fdw.Messages.GenericMessage("the stand-in call failed"))
                        : Writes.Count == CancelWrite ? Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>()
                        : Result<int>.Succeeded(UpdatedRows));
                });

            var messaging = new Mock<IMessagingConfigurationProvider>(MockBehavior.Loose);
            // Dispatch reads WithoutFilledMembers now (FDW-10803); answer that overload with the by-name setup below.
            messaging
                .Setup(m => m.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
                .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => messaging.Object.Get(name, ct));
            messaging
                .Setup(m => m.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IMessagingImplementationConfiguration>.Succeeded(new MessagingImplementationConfiguration { Name = "Messaging", DataStoreName = "OpsDb", PathName = "msg" }));

            var holders = new Mock<IPermissionHolders>(MockBehavior.Loose);
            holders
                .Setup(h => h.Get(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string permission, Guid _, CancellationToken _) => string.Equals(permission, "ui-feedback:read", StringComparison.Ordinal)
                    ? TenantLookup ?? Result<IReadOnlyList<Guid>>.Succeeded(TenantReaders)
                    : AnswererLookup ?? Result<IReadOnlyList<Guid>>.Succeeded(TenantAnswerers.Where(h => h.Permission == permission).Select(h => h.UserId).ToList()));
            holders
                .Setup(h => h.GetInOrganization(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string permission, Guid _, Guid organization, CancellationToken _) =>
                {
                    OrganizationsAsked.Add(organization);
                    return Result<IReadOnlyList<Guid>>.Succeeded(OrganizationAnswerers.Where(h => h.Permission == permission && h.OrganizationId == organization).Select(h => h.UserId).ToList());
                });
            holders
                .Setup(h => h.GetOnPlatform(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => PlatformLookup ?? Result<IReadOnlyList<Guid>>.Succeeded(PlatformReaders));

            var messages = new Mock<IMessageService>(MockBehavior.Loose);
            messages
                .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((CreateMessageRequest request, CancellationToken _) =>
                {
                    Told.Add(request);
                    return request.RecipientUserId == UnreachableReader
                        ? Failure.From(new GenericMessage("the message store is down"))
                        : Result<MessagePayload>.Succeeded(new MessagePayload { Id = Guid.NewGuid() });
                });
            messages
                .Setup(m => m.GetMessages(It.IsAny<MessageQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IReadOnlyList<MessagePayload>>.Succeeded(Alerts.ToList()));
            messages
                .Setup(m => m.MarkRead(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) =>
                {
                    MarkedRead.Add(id);
                    return Result.Succeeded();
                });

            // A person's name is read from their account (FDW-2199), so the account answers the name SignedInAs was given, and fails for a person it does not know.
            var names = new Mock<IUserNames>(MockBehavior.Loose);
            names
                .Setup(n => n.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) => AccountNames.TryGetValue(id, out var name)
                    ? Result<string>.Succeeded(name)
                    : Failure.From(new GenericMessage("the signed-in person has no account")));

            Service = new UiFeedbackService(
                NullLogger<UiFeedbackService>.Instance, new StubGatewayProvider(gateway.Object), messaging.Object, Accessor, Reach.Scopes(Accessor), names.Object, holders.Object,
                messages.Object, limits,
                new Lazy<IEffectiveSettingsProvider>(() => new StubSettings(this)));
        }

        /// <summary>The value of the setting that maps routes to the permissions that answer them; null when the deployment states none.</summary>
        public string? AnswerersSetting { get; set; } =
            "[{\"routePrefix\":\"/documents\",\"permission\":\"document-setup:write\"},{\"routePrefix\":\"/data\",\"permission\":\"data:write\"},"
            + "{\"routePrefix\":\"/datasets\",\"permission\":\"datasets:write\"},{\"routePrefix\":\"/datasets/$name/fields\",\"permission\":\"fields:write\"}]";

        /// <summary>The people who hold a permission through a role in the comment's tenant, other than the read permission.</summary>
        public List<(Guid UserId, string Permission)> TenantAnswerers { get; } = [];

        /// <summary>The people who hold a permission through what an organization grants them.</summary>
        public List<(Guid UserId, string Permission, Guid OrganizationId)> OrganizationAnswerers { get; } = [];

        /// <summary>The organizations whose holders were asked for.</summary>
        public List<Guid> OrganizationsAsked { get; } = [];

        /// <summary>When set, the lookup of the tenant's answerers answers this.</summary>
        public Result<IReadOnlyList<Guid>>? AnswererLookup { get; set; }

        public UiFeedbackService Service { get; }

        public StubAccessor Accessor { get; } = new();

        /// <summary>The server settings that widen what a caller reaches (FDW-8429).</summary>
        public ExecutionReachStore Reach { get; } = new();

        /// <summary>The reads of comment rows the service asked the store for.</summary>
        public List<IDataCommand> RowReads { get; } = [];

        public List<UiFeedbackRow> Rows { get; } = [];

        /// <summary>When set, the read of the comments succeeds with no value at all.</summary>
        public bool RowsReadBringsNothing { get; set; }

        public List<UiFeedbackTagRow> Tags { get; } = [];

        public List<UiFeedbackAnchorRow> Anchors { get; } = [];

        public List<UiFeedbackScreenshotRow> Pictures { get; } = [];

        /// <summary>The actions people took on alerts; a test seeds the acknowledgements here.</summary>
        public List<AlertActionRow> Acks { get; } = [];

        public List<UiFeedbackAgreementRow> Agreements { get; } = [];

        /// <summary>The answers the next reads of the agreements give, in order, before the read answers with <see cref="Agreements"/>.</summary>
        public Queue<Result<IEnumerable<UiFeedbackAgreementRow>>> ScriptedAgreementReads { get; } = new();

        public List<UiFeedbackCommentRow> Comments { get; } = [];

        /// <summary>The user name of each person's account; a person not here has no account.</summary>
        public Dictionary<Guid, string> AccountNames { get; } = [];

        /// <summary>The people who hold the read permission in the comment's tenant.</summary>
        public List<Guid> TenantReaders { get; } = [];

        /// <summary>The people who hold the read permission on the platform.</summary>
        public List<Guid> PlatformReaders { get; } = [];

        /// <summary>When set, the lookup of the tenant's readers answers this instead of <see cref="TenantReaders"/>.</summary>
        public Result<IReadOnlyList<Guid>>? TenantLookup { get; set; }

        /// <summary>When set, the lookup of the platform's readers answers this instead of <see cref="PlatformReaders"/>.</summary>
        public Result<IReadOnlyList<Guid>>? PlatformLookup { get; set; }

        /// <summary>The one reader whose message fails to be created.</summary>
        public Guid? UnreachableReader { get; set; }

        /// <summary>The messages created to tell readers.</summary>
        public List<CreateMessageRequest> Told { get; } = [];

        /// <summary>The alerts the message store holds for the caller about a comment.</summary>
        public List<MessagePayload> Alerts { get; } = [];

        /// <summary>The messages marked read.</summary>
        public List<Guid> MarkedRead { get; } = [];

        /// <summary>The container each write touched, in order.</summary>
        public List<string> Writes { get; } = [];

        /// <summary>How many rows a write reports changing.</summary>
        public int UpdatedRows { get; set; } = 1;

        /// <summary>The number (from 1) of the write that fails; 0 for none.</summary>
        public int FailWrite { get; set; }

        /// <summary>The number (from 1) of the write that is cancelled, by its code alone and with no message; 0 for none.</summary>
        public int CancelWrite { get; set; }

        // Why read and write: the routes that save and comment asked for the write right before the service did, so a reader in these tests could always write.
        public Fixture SignedInAs(Guid userId, Guid tenantId, string name, bool globalTenant = false)
            => SignedIn(userId, tenantId, name, globalTenant, ["ui-feedback:read", "ui-feedback:write"]);

        /// <summary>Signs in a person who holds none of the comment rights, only the permissions stated, acting in an organization when one is named.</summary>
        public Fixture SignedInHolding(Guid userId, Guid tenantId, string name, string[] permissions, Guid? organizationId = null)
            => SignedIn(userId, tenantId, name, false, permissions, organizationId);

        /// <summary>Signs in a person who holds neither right to see comments.</summary>
        public Fixture SignedInWithoutRights(Guid userId, Guid tenantId, string name)
            => SignedIn(userId, tenantId, name, false, []);

        /// <summary>Signs in a reviewer: someone who holds the write right and not the read right.</summary>
        public Fixture SignedInAsReviewer(Guid userId, Guid tenantId, string name)
            => SignedIn(userId, tenantId, name, false, ["ui-feedback:write"]);

        private Fixture SignedIn(Guid userId, Guid tenantId, string name, bool globalTenant, string[] permissions, Guid? organizationId = null)
        {
            var context = new Mock<IAuthenticationContext>(MockBehavior.Loose);
            context.SetupGet(c => c.IsAuthenticated).Returns(true);
            context.SetupGet(c => c.UserId).Returns(userId.ToString("D"));
            // The context's Username is the user id, as it is when the token carries no name claim: a service that took the name from it would record the id.
            context.SetupGet(c => c.Username).Returns(userId.ToString("D"));
            AccountNames[userId] = name;
            context.SetupGet(c => c.ActiveTenantId).Returns(tenantId);
            context.SetupGet(c => c.ActiveOrgId).Returns(organizationId);
            context.SetupGet(c => c.IsSystemContext).Returns(false);
            context.SetupGet(c => c.Permissions).Returns(permissions);
            context.SetupGet(c => c.Claims).Returns(globalTenant
                ? new Dictionary<string, object> { [ClaimDefinitions.globalTenant.Name] = "true" }
                : new Dictionary<string, object>());
            Accessor.Current = context.Object;
            return this;
        }

        public AlertActionRow Acknowledged(Guid alertId, Guid userId)
        {
            var row = new AlertActionRow { TenantId = TenantA, Kind = UiFeedbackAlert.Kind, AlertId = alertId, UserId = userId, Action = UiFeedbackAlert.AcknowledgeAction, UserName = "Ben", ActedAt = DateTimeOffset.UtcNow };
            Acks.Add(row);
            return row;
        }

        public UiFeedbackRow Add(Guid tenantId, Guid authorId, string urgency = "Normal", string state = "Open", int minutesAgo = 0, bool hasScreenshot = false)
        {
            var row = new UiFeedbackRow
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                AuthorUserId = authorId,
                AuthorName = authorId == Ana ? "Ana" : "Ben",
                Screen = "https://console/datasets/Teams",
                Route = "/datasets/$name",
                AreaX = 10,
                AreaY = 20,
                AreaW = 30,
                AreaH = 40,
                ViewportW = 1280,
                ViewportH = 720,
                Body = "The totals column is cut off",
                Urgency = urgency,
                State = state,
                ResolvedAt = state == "Resolved" ? DateTimeOffset.UtcNow : null,
                ResolvedByName = state == "Resolved" ? "Ben" : null,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo),
                HasScreenshot = hasScreenshot
            };
            Rows.Add(row);
            return row;
        }
    }

    private static Fixture AnaInA() => new Fixture().SignedInAs(Ana, TenantA, "Ana");

    // The limits the messaging option declares, as a host that changes none of them and states none in its configuration gets them (FDW-7058).
    private static UiFeedbackLimits Declared() => new(
        MessagingDefaults.Of("MaxBodyLength"),
        MessagingDefaults.Of("MaxPictureBytes"),
        MessagingDefaults.Of("MaxAnchors"),
        MessagingDefaults.Of("MaxAnchorLength"),
        MessagingDefaults.Of("MaxPageSize"));

    private static UiFeedbackLimits WithPictureLimit(int maxPictureBytes) => new(
        MessagingDefaults.Of("MaxBodyLength"),
        maxPictureBytes,
        MessagingDefaults.Of("MaxAnchors"),
        MessagingDefaults.Of("MaxAnchorLength"),
        MessagingDefaults.Of("MaxPageSize"));

    private static CreateUiFeedbackRequest ValidRequest()
        => new()
        {
            Screen = "https://console/datasets/Teams",
            Route = "/datasets/$name",
            Area = new UiFeedbackArea { X = 10, Y = 20, W = 30, H = 40 },
            Viewport = new UiFeedbackSize { W = 1280, H = 720 },
            Theme = "dark",
            AnchorsJson = ["{\"role\":\"table\",\"name\":\"Totals\"}", "{\"role\":\"heading\",\"name\":\"Report\"}"],
            Urgency = "High",
            Tags = ["UsabilityIssue", "CalculationIssue"],
            Body = "The totals column is cut off"
        };

    private static string PngDataUrl(int length)
    {
        var bytes = new byte[length];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ── Create ──────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CreateKeepsTheCommentItsTagsAndItsPicture()
    {
        var fixture = AnaInA();
        var request = ValidRequest();
        request.Screenshot = PngDataUrl(64);

        var result = await fixture.Service.Create(request, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        fixture.Writes.ShouldBe(["UiFeedback", "UiFeedbackTag", "UiFeedbackTag", "UiFeedbackAnchor", "UiFeedbackAnchor", "UiFeedbackScreenshot"]);
        resultValue!.State.ShouldBe("Open");
        resultValue.AcknowledgedByMe.ShouldBeFalse();
        resultValue.IsMine.ShouldBeTrue();
        resultValue.AuthorName.ShouldBe("Ana");
        resultValue.Urgency.ShouldBe("High");
        resultValue.Tags.ShouldBe(["CalculationIssue", "UsabilityIssue"]);
        resultValue.HasScreenshot.ShouldBeTrue();
        resultValue.AnchorsJson.ShouldBe(["{\"role\":\"table\",\"name\":\"Totals\"}", "{\"role\":\"heading\",\"name\":\"Report\"}"]);
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("screen-blank", "screen", "MESSAGING-21000")]
    [InlineData("route-blank", "route", "MESSAGING-21000")]
    [InlineData("area-missing", "area", "MESSAGING-21000")]
    [InlineData("area-negative", "area", "MESSAGING-21001")]
    [InlineData("viewport-missing", "viewport", "MESSAGING-21000")]
    [InlineData("viewport-zero", "viewport", "MESSAGING-21001")]
    [InlineData("theme-blank", "theme", "MESSAGING-21001")]
    [InlineData("anchors-missing", "anchors", "MESSAGING-21000")]
    [InlineData("anchors-empty", "anchors", "MESSAGING-21001")]
    [InlineData("anchor-not-json", "anchors", "MESSAGING-21001")]
    [InlineData("anchor-not-an-object", "anchors", "MESSAGING-21001")]
    [InlineData("anchor-blank", "anchors", "MESSAGING-21001")]
    [InlineData("anchors-too-many", "anchors", "MESSAGING-21001")]
    [InlineData("anchor-too-long", "anchors", "MESSAGING-21001")]
    [InlineData("urgency-missing", "urgency", "MESSAGING-21000")]
    [InlineData("urgency-unknown", "urgency", "MESSAGING-21001")]
    [InlineData("tag-unknown", "tag", "MESSAGING-21001")]
    [InlineData("tag-twice", "tags", "MESSAGING-21001")]
    [InlineData("tags-missing", "tags", "MESSAGING-21001")]
    [InlineData("body-blank", "body", "MESSAGING-21000")]
    [InlineData("body-long", "body", "MESSAGING-21001")]
    [InlineData("shot-not-a-data-url", "screenshot", "MESSAGING-21001")]
    [InlineData("shot-not-png", "screenshot", "MESSAGING-21001")]
    [InlineData("shot-too-big", "screenshot", "MESSAGING-21001")]
    public async Task CreateRefusesAWrongFieldByNamingItAndKeepsNothing(string mistake, string field, string code)
    {
        var fixture = AnaInA();
        var request = ValidRequest();
        switch (mistake)
        {
            case "screen-blank": request.Screen = " "; break;
            case "route-blank": request.Route = null; break;
            case "area-missing": request.Area = null; break;
            case "area-negative": request.Area = new UiFeedbackArea { X = 1, Y = 1, W = -5, H = 2 }; break;
            case "viewport-missing": request.Viewport = null; break;
            case "viewport-zero": request.Viewport = new UiFeedbackSize { W = 0, H = 700 }; break;
            case "theme-blank": request.Theme = "  "; break;
            case "anchors-missing": request.AnchorsJson = null; break;
            case "anchors-empty": request.AnchorsJson = []; break;
            case "anchor-not-json": request.AnchorsJson = ["{not json"]; break;
            case "anchor-not-an-object": request.AnchorsJson = ["{\"role\":\"table\"}", "[1,2]"]; break;
            case "anchor-blank": request.AnchorsJson = [" "]; break;
            case "anchors-too-many": request.AnchorsJson = [.. Enumerable.Repeat("{\"role\":\"table\"}", fixture.Service.Limits.MaxAnchors + 1)]; break;
            case "anchor-too-long": request.AnchorsJson = ["{\"name\":\"" + new string('x', fixture.Service.Limits.MaxAnchorLength) + "\"}"]; break;
            case "urgency-missing": request.Urgency = null; break;
            case "urgency-unknown": request.Urgency = "Whenever"; break;
            case "tag-unknown": request.Tags = ["Annoying"]; break;
            case "tag-twice": request.Tags = ["UsabilityIssue", "UsabilityIssue"]; break;
            case "tags-missing": request.Tags = null; break;
            case "body-blank": request.Body = ""; break;
            case "body-long": request.Body = new string('x', fixture.Service.Limits.MaxBodyLength + 1); break;
            case "shot-not-a-data-url": request.Screenshot = "https://elsewhere/shot.png"; break;
            case "shot-not-png": request.Screenshot = "data:image/png;base64," + Convert.ToBase64String(new byte[32]); break;
            case "shot-too-big": request.Screenshot = PngDataUrl(fixture.Service.Limits.MaxPictureBytes + 10); break;
            default: throw new InvalidOperationException(mistake);
        }

        var result = await fixture.Service.Create(request, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == code);
        result.CurrentMessage!.ShouldContain(field);
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task CreateKeepsAThreeMegabytePictureUnderTheDeclaredDefault()
    {
        // FDW-7058: the old 2 MB cap is gone; the declared default holds a picture larger than it.
        var fixture = AnaInA();
        var request = ValidRequest();
        request.Screenshot = PngDataUrl(3 * 1024 * 1024);

        var result = await fixture.Service.Create(request, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.HasScreenshot.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task CreateKeepsAPictureAboveTheDeclaredDefaultWhenTheHostConfiguresMore()
    {
        var configured = MessagingDefaults.Of("MaxPictureBytes") + 1024;
        var fixture = new Fixture(WithPictureLimit(configured)).SignedInAs(Ana, TenantA, "Ana");
        var request = ValidRequest();
        request.Screenshot = PngDataUrl(MessagingDefaults.Of("MaxPictureBytes") + 512);

        var result = await fixture.Service.Create(request, Ct);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        fixture.Writes.ShouldContain("UiFeedbackScreenshot");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task CreateRefusesAPictureOverAConfiguredLimitAndNamesThatLimit()
    {
        var fixture = new Fixture(WithPictureLimit(1000)).SignedInAs(Ana, TenantA, "Ana");
        var request = ValidRequest();
        request.Screenshot = PngDataUrl(2000);

        var result = await fixture.Service.Create(request, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-21001");
        result.CurrentMessage!.ShouldContain("screenshot");
        result.CurrentMessage!.ShouldContain("1000 bytes");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CreateKeepsANoteLongerThanTheDeclaredDefaultWhenTheHostConfiguresMore()
    {
        // FDW-7101: the note columns are NVARCHAR(MAX), so a configured length above the old 4000 is the only limit a note meets.
        var fixture = new Fixture(new UiFeedbackLimits(MessagingDefaults.Of("MaxBodyLength") * 2, MessagingDefaults.Of("MaxPictureBytes"),
            MessagingDefaults.Of("MaxAnchors"), MessagingDefaults.Of("MaxAnchorLength"), MessagingDefaults.Of("MaxPageSize")))
            .SignedInAs(Ana, TenantA, "Ana");
        var request = ValidRequest();
        request.Body = new string('x', MessagingDefaults.Of("MaxBodyLength") + 1000);

        var result = await fixture.Service.Create(request, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Body.Length.ShouldBe(MessagingDefaults.Of("MaxBodyLength") + 1000);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CreateRefusesANoteOverAConfiguredLengthAndNamesThatLength()
    {
        var fixture = new Fixture(new UiFeedbackLimits(10, MessagingDefaults.Of("MaxPictureBytes"), MessagingDefaults.Of("MaxAnchors"),
            MessagingDefaults.Of("MaxAnchorLength"), MessagingDefaults.Of("MaxPageSize"))).SignedInAs(Ana, TenantA, "Ana");
        var request = ValidRequest();
        request.Body = new string('x', 11);

        var result = await fixture.Service.Create(request, Ct);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage!.ShouldContain("longer than 10 characters");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task CreateNeedsASignedInCaller()
    {
        var fixture = new Fixture();

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-51001");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task CreateTakesBackTheRowsAlreadyWrittenWhenALaterOneFails()
    {
        var fixture = AnaInA();
        fixture.FailWrite = 2;
        var request = ValidRequest();
        request.Screenshot = PngDataUrl(64);

        var result = await fixture.Service.Create(request, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
        fixture.Writes.ShouldBe(["UiFeedback", "UiFeedbackTag", "UiFeedbackAnchor", "UiFeedbackComment", "UiFeedbackAgreement", "AlertAction", "AlertEveryoneAction", "UiFeedbackTag", "UiFeedbackScreenshot", "UiFeedback"]);
    }

    // ── Telling the readers ─────────────────────────────────────────────────

    private static readonly Guid Cy = Guid.NewGuid();
    private static readonly Guid Dee = Guid.NewGuid();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task SavingACommentTellsEachReaderOnceExceptItsAuthor()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.AddRange([Ana, Ben, Cy]);
        fixture.PlatformReaders.AddRange([Cy, Dee]);

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        result.Messages.ShouldBeEmpty();
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben, Cy, Dee], ignoreOrder: true);
        var alert = fixture.Told.First();
        alert.MessageType.ShouldBe("UiFeedback");
        alert.SenderUserId.ShouldBe(Ana);
        alert.TenantId.ShouldBe(TenantA);
        alert.ReferenceId.ShouldBe(resultValue!.Id.ToString("D"));
        alert.ActionUrl.ShouldBe($"/feedback/{resultValue.Id:D}");
        alert.Subject.ShouldBe("Ana left a UI comment on /datasets/$name");
        alert.Severity.ShouldBe("Warning");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ASecurityIssueIsToldAsAnError()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.Add(Ben);
        var request = ValidRequest();
        request.Urgency = "SecurityIssue";

        await fixture.Service.Create(request, Ct);

        fixture.Told.Single().Severity.ShouldBe("Error");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReaderWhoCannotBeToldIsReportedAndTheCommentAndTheOtherReadersAreKept()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.AddRange([Ben, Cy]);
        fixture.UnreachableReader = Ben;

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-71005");
        fixture.Writes.ShouldContain("UiFeedback");
        fixture.Told.Select(m => m.RecipientUserId).ShouldContain(Cy);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ReadersThatCannotBeFoundAreReportedAndTheCommentIsKept()
    {
        var fixture = AnaInA();
        fixture.TenantLookup = Failure.From(new GenericMessage("the roles are unreadable"));
        fixture.PlatformReaders.Add(Dee);

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-71006");
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Dee]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task APlatformLookupThatFailsIsReportedAndTheTenantsReadersAreStillTold()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.Add(Ben);
        fixture.PlatformLookup = Failure.From(new GenericMessage("the tenants are unreadable"));

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-71006");
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben]);
    }

    // ── The comment as an alert (FDW-2420) ──────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ACommentIsAnAlertOfKindUiFeedbackThatOffersEveryAction()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");

        fixture.Service.Kind.ShouldBe("UiFeedback");
        fixture.Service.OfferedActions.ShouldBe(["Acknowledge", "Snooze", "Silence", "Dismiss", "Discard"]);
        foreach (var name in fixture.Service.OfferedActions)
            AlertActions.ByName(name).ShouldNotBeSameAs(AlertActions.NotFound);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task FindAnswersTheCommentTheCallerReachesWithItsTenant()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var comment = fixture.Add(TenantA, Ana, "SecurityIssue");

        var found = await fixture.Service.Find(comment.Id, Ct);

        found.HasSucceeded(out var foundValue).ShouldBeTrue();
        foundValue!.Id.ShouldBe(comment.Id);
        foundValue.TenantId.ShouldBe(TenantA);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task FindAnswersNothingForACommentOutOfReachOrMissing()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var theirs = fixture.Add(TenantB, Cy);

        var outOfReach = await fixture.Service.Find(theirs.Id, Ct);
        var missing = await fixture.Service.Find(Guid.NewGuid(), Ct);

        outOfReach.HasSucceeded(out var outOfReachValue).ShouldBeTrue();
        outOfReachValue.ShouldBeNull();
        missing.HasSucceeded(out var missingValue).ShouldBeTrue();
        missingValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task FindAnswersNothingForAPersonWhoHoldsNeitherRightToSeeComments()
    {
        var fixture = new Fixture().SignedInWithoutRights(Ben, TenantA, "Ben");
        var comment = fixture.Add(TenantA, Ana);

        var found = await fixture.Service.Find(comment.Id, Ct);

        found.HasSucceeded(out var foundValue).ShouldBeTrue();
        foundValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotFindSomeoneElsesSecurityComment()
    {
        var fixture = new Fixture().SignedInAsReviewer(Ana, TenantA, "Ana");
        var security = fixture.Add(TenantA, Ben, "SecurityIssue");

        var found = await fixture.Service.Find(security.Id, Ct);

        found.HasSucceeded(out var foundValue).ShouldBeTrue();
        foundValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ActingOnTheAlertMarksTheCallersNoticeRead()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var comment = fixture.Add(TenantA, Ana, "SecurityIssue");
        var alert = new MessagePayload { Id = Guid.NewGuid(), MessageType = "UiFeedback", ReferenceId = comment.Id.ToString("D") };
        fixture.Alerts.Add(alert);

        var told = await fixture.Service.Acted(comment.Id, AlertActions.ByName("Dismiss"), Ct);

        told.IsSuccess.ShouldBeTrue();
        fixture.MarkedRead.ShouldBe([alert.Id]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AnActionTakenForEveryoneDoesNotMarkTheCallersNoticeRead()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var comment = fixture.Add(TenantA, Ana, "SecurityIssue");
        fixture.Alerts.Add(new MessagePayload { Id = Guid.NewGuid(), MessageType = "UiFeedback", ReferenceId = comment.Id.ToString("D") });

        var told = await fixture.Service.Acted(comment.Id, AlertActions.ByName("Discard"), Ct);

        told.IsSuccess.ShouldBeTrue();
        fixture.MarkedRead.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task EveryAnswerSaysWhetherTheCallerHasAcknowledged()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        // Why pending first: the fake gateway answers a read of one comment with the first row it was seeded with, so opening it describes this one.
        var pending = fixture.Add(TenantA, Ana, "SecurityIssue");
        var acknowledged = fixture.Add(TenantA, Ana, "SecurityIssue");
        fixture.Acknowledged(acknowledged.Id, Ben);

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);
        var opened = await fixture.Service.Get(pending.Id, Ct);

        var comments = listed.ShouldHaveSucceeded().ShouldNotBeNull();
        comments.Single(c => c.Id == acknowledged.Id).AcknowledgedByMe.ShouldBeTrue();
        comments.Single(c => c.Id == pending.Id).AcknowledgedByMe.ShouldBeFalse();
        opened.ShouldHaveSucceeded().ShouldNotBeNull().AcknowledgedByMe.ShouldBeFalse();
    }

    // ── Reach ───────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task ACommentOfAnotherTenantDoesNotExistForTheCaller()
    {
        var fixture = AnaInA();
        var theirs = fixture.Add(TenantB, Ben);

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task APlatformAdministratorReachesEveryTenantsComments()
    {
        var fixture = new Fixture().SignedInAs(Ana, TenantA, "Ana", globalTenant: true);
        var theirs = fixture.Add(TenantB, Ben);

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.IsMine.ShouldBeFalse();
        resultValue.AuthorName.ShouldBe("Ben");
    }

    // A run acting in the global tenant reads executions of every tenant (FDW-7989); a comment is not an execution, so such a run reaches only its own
    // tenant's comments, as before.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunOfTheGlobalTenantDoesNotReachAnotherTenantsComment()
    {
        var fixture = new Fixture();
        var theirs = fixture.Add(TenantB, Ben);
        fixture.Accessor.Current = new TenantRunAuthenticationContext(Guid.NewGuid(), "Orders", Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"), ["etl-runner"], []);

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    // ── Edit and delete are the author's ────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task OnlyTheAuthorCanEditOrDeleteAComment()
    {
        var fixture = AnaInA();
        var bens = fixture.Add(TenantA, Ben);

        var edited = await fixture.Service.Edit(bens.Id, "new note", Ct);
        var deleted = await fixture.Service.Delete(bens.Id, Ct);

        edited.Messages.ShouldContain(m => m.Code == "MESSAGING-100000");
        deleted.Messages.ShouldContain(m => m.Code == "MESSAGING-100000");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task EditChangesTheNoteOfTheAuthorsOwnComment()
    {
        var fixture = AnaInA();
        var mine = fixture.Add(TenantA, Ana);

        var result = await fixture.Service.Edit(mine.Id, "clearer note", Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Body.ShouldBe("clearer note");
        resultValue.UpdatedAt.ShouldNotBeNull();
        fixture.Writes.ShouldBe(["UiFeedback"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task EditRefusesABlankNoteBeforeReadingAnything()
    {
        var fixture = AnaInA();
        var mine = fixture.Add(TenantA, Ana);

        var result = await fixture.Service.Edit(mine.Id, "  ", Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-21000");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task DeleteRemovesWhatWasDoneToTheAlertTheTagsAndThePictureBeforeTheComment()
    {
        var fixture = AnaInA();
        var mine = fixture.Add(TenantA, Ana, hasScreenshot: true);

        var result = await fixture.Service.Delete(mine.Id, Ct);

        result.IsSuccess.ShouldBeTrue();
        fixture.Writes.ShouldBe(["UiFeedbackAnchor", "UiFeedbackComment", "UiFeedbackAgreement", "AlertAction", "AlertEveryoneAction", "UiFeedbackTag", "UiFeedbackScreenshot", "UiFeedback"]);
    }

    // ── Resolve and reopen ──────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ResolveRecordsWhoResolvedItAndWhen()
    {
        var fixture = AnaInA();
        var open = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.Resolve(open.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.State.ShouldBe("Resolved");
        resultValue.ResolvedByName.ShouldBe("Ana");
        resultValue.ResolvedAt.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ReopenClearsWhoResolvedItAndWhen()
    {
        var fixture = AnaInA();
        var resolved = fixture.Add(TenantA, Ben, state: "Resolved");

        var result = await fixture.Service.Reopen(resolved.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.State.ShouldBe("Open");
        resultValue.ResolvedByName.ShouldBeNull();
        resultValue.ResolvedAt.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommentAlreadyInTheStateAskedForIsAConflict()
    {
        // Why one comment per fixture: the fake gateway answers a read of one comment with the first row it was seeded with, whatever identifier is asked for.
        var resolvedFixture = AnaInA();
        var resolved = resolvedFixture.Add(TenantA, Ben, state: "Resolved");
        var openFixture = AnaInA();
        var open = openFixture.Add(TenantA, Ben);

        var resolveOpenAgain = await resolvedFixture.Service.Resolve(resolved.Id, Ct);
        var reopenOpen = await openFixture.Service.Reopen(open.Id, Ct);

        resolveOpenAgain.Messages.ShouldContain(m => m.Code == "MESSAGING-41000");
        reopenOpen.Messages.ShouldContain(m => m.Code == "MESSAGING-41000");
        resolvedFixture.Writes.ShouldBeEmpty();
        openFixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommentSomeoneElseMovedFirstIsAConflictAndNotASecondChange()
    {
        var fixture = AnaInA();
        var open = fixture.Add(TenantA, Ben);
        fixture.UpdatedRows = 0;

        var result = await fixture.Service.Resolve(open.Id, Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-41000");
    }

    // ── List ────────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ListByUrgencyPutsTheMostUrgentFirstThenTheNewest()
    {
        var fixture = AnaInA();
        fixture.Add(TenantA, Ben, "Low", minutesAgo: 1);
        fixture.Add(TenantA, Ben, "SecurityIssue", minutesAgo: 90);
        fixture.Add(TenantA, Ben, "High", minutesAgo: 30);
        fixture.Add(TenantA, Ben, "High", minutesAgo: 5);

        var result = await fixture.Service.List(new UiFeedbackQuery { SortByUrgency = true }, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var byUrgency = resultValue.ShouldNotBeNull();
        byUrgency.Select(c => c.Urgency).ShouldBe(["SecurityIssue", "High", "High", "Low"]);
        byUrgency[1].CreatedAt.ShouldBeGreaterThan(byUrgency[2].CreatedAt);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ListByTagKeepsOnlyTheCommentsCarryingIt()
    {
        var fixture = AnaInA();
        var tagged = fixture.Add(TenantA, Ben);
        fixture.Add(TenantA, Ben);
        fixture.Tags.Add(new UiFeedbackTagRow { FeedbackId = tagged.Id, Tag = "FeatureRequest" });

        var result = await fixture.Service.List(new UiFeedbackQuery { Tag = "FeatureRequest" }, Ct);

        var taggedOnly = result.ShouldHaveSucceeded().ShouldNotBeNull();
        taggedOnly.Select(c => c.Id).ShouldBe([tagged.Id]);
        taggedOnly[0].Tags.ShouldBe(["FeatureRequest"]);
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("take-zero", "take")]
    [InlineData("take-over", "take")]
    [InlineData("skip-negative", "skip")]
    [InlineData("state-unknown", "state")]
    [InlineData("urgency-unknown", "urgency")]
    [InlineData("tag-unknown", "tag")]
    [InlineData("route-blank", "route")]
    public async Task ListRefusesAConditionItCannotUseByNamingIt(string mistake, string field)
    {
        var fixture = AnaInA();
        var query = new UiFeedbackQuery();
        switch (mistake)
        {
            case "take-zero": query.Take = 0; break;
            case "take-over": query.Take = fixture.Service.Limits.MaxPageSize + 1; break;
            case "skip-negative": query.Skip = -1; break;
            case "state-unknown": query.State = "Closed"; break;
            case "urgency-unknown": query.Urgency = "Whenever"; break;
            case "tag-unknown": query.Tag = "Annoying"; break;
            case "route-blank": query.Route = " "; break;
            default: throw new InvalidOperationException(mistake);
        }

        var result = await fixture.Service.List(query, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-21001");
        result.CurrentMessage!.ShouldContain(field);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task OrderingByAnUrgencyNoLongerDeclaredFailsInsteadOfGuessingItsRank()
    {
        var fixture = AnaInA();
        fixture.Add(TenantA, Ben, "Whenever");

        var result = await fixture.Service.List(new UiFeedbackQuery { SortByUrgency = true }, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91001");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AListThatWouldIncludeAnotherTenantsCommentFailsInsteadOfShowingIt()
    {
        // The test gateway ignores filters, as a store query with no tenant would: the service must not trust the query alone.
        var fixture = AnaInA();
        var mine = fixture.Add(TenantA, Ben);
        var theirs = fixture.Add(TenantB, Cy);

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91001");
        result.CurrentMessage!.ShouldContain(theirs.Id.ToString("D"));
        result.CurrentMessage!.ShouldNotContain(mine.Id.ToString("D"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task APlatformAdministratorListsEveryTenantsComments()
    {
        var fixture = new Fixture().SignedInAs(Ana, TenantA, "Ana", globalTenant: true);
        fixture.Add(TenantA, Ben);
        fixture.Add(TenantB, Cy);

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APlatformAdministratorsListAsksTheStoreToLeaveOutTheSystemTenant()
    {
        var fixture = new Fixture().SignedInAs(Ana, TenantA, "Ana", globalTenant: true);
        fixture.Add(TenantB, Cy);

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        var read = fixture.RowReads.ShouldHaveSingleItem().ShouldBeAssignableTo<QueryCommand<UiFeedbackRow>>().ShouldNotBeNull();
        var tenant = Conditions((read.Filter as FilterExpression)?.Root).Single(c => c.PropertyName == "TenantId");
        tenant.Operator.Name.ShouldBe("NotEqual");
        tenant.Value.ShouldBe(SystemTenant);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APlatformAdministratorReachesASystemTenantCommentOnlyWhereTheSettingIsOn(bool on)
    {
        var fixture = new Fixture().SignedInAs(Ana, TenantA, "Ana", globalTenant: true);
        if (on)
            fixture.Reach.State(SettingDefinitions.GlobalCallerReachesSystemTenant, "true");
        var system = fixture.Add(SystemTenant, Ben);

        var result = await fixture.Service.Get(system.Id, Ct);

        result.HasSucceeded(out _).ShouldBe(on, result.CurrentMessage);
        if (!on)
            result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerActingInTheSystemTenantListsNothingAndAsksTheStoreNothing()
    {
        var fixture = new Fixture().SignedInAs(Ana, SystemTenant, "Ana");
        fixture.Add(SystemTenant, Ben);

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.ShouldBeEmpty();
        fixture.RowReads.ShouldBeEmpty();
    }

    private static IEnumerable<FilterCondition> Conditions(IFilterNode? node) => node switch
    {
        FilterCondition c => [c],
        FilterGroup g => g.Nodes.SelectMany(Conditions),
        _ => []
    };

    // ── Picture ─────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ThePictureIsServedAsItWasKept()
    {
        var fixture = AnaInA();
        var withPicture = fixture.Add(TenantA, Ben, hasScreenshot: true);
        fixture.Pictures.Add(new UiFeedbackScreenshotRow { FeedbackId = withPicture.Id, ContentType = "image/png", Picture = [1, 2, 3] });

        var result = await fixture.Service.GetPicture(withPicture.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.ContentType.ShouldBe("image/png");
        resultValue.Content.ShouldBe(new byte[] { 1, 2, 3 });
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ACommentSavedWithoutAPictureHasNoneToServe()
    {
        var fixture = AnaInA();
        var without = fixture.Add(TenantA, Ben, hasScreenshot: false);

        var result = await fixture.Service.GetPicture(without.Id, Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    // ── A reviewer sees the comments that are not security issues (FDW-2246) ──

    private static Fixture ReviewerAna() => new Fixture().SignedInAsReviewer(Ana, TenantA, "Ana");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerListsAnotherPersonsNonSecurityCommentAndTheirOwnSecurityComment()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben, urgency: "High");
        var mine = fixture.Add(TenantA, Ana, urgency: "SecurityIssue", minutesAgo: 5);

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Select(c => c.Id).ShouldBe([theirs.Id, mine.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AListThatWouldShowAReviewerAnotherPersonsSecurityIssueFailsInsteadOfShowingIt()
    {
        var fixture = ReviewerAna();
        fixture.Add(TenantA, Ben, urgency: "SecurityIssue");

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReadHolderListsEverySecurityIssueToo()
    {
        var fixture = AnaInA();
        var security = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");

        var result = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Select(c => c.Id).ShouldBe([security.Id]);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("Low")]
    [InlineData("Normal")]
    [InlineData("High")]
    public async Task AReviewerOpensAnotherPersonsNonSecurityComment(string urgency)
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben, urgency: urgency);

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.IsMine.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotOpenAnotherPersonsSecurityIssueAndItDoesNotExistForThem()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotReadThePictureOfAnotherPersonsSecurityIssue()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben, urgency: "SecurityIssue", hasScreenshot: true);

        var result = await fixture.Service.GetPicture(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerOpensTheirOwnSecurityIssue()
    {
        var fixture = ReviewerAna();
        var mine = fixture.Add(TenantA, Ana, urgency: "SecurityIssue");

        var result = await fixture.Service.Get(mine.Id, Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerDoesNotSeeAnotherCompanysNonSecurityComment()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantB, Ben, urgency: "Normal");

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUrgencyTheCollectionDoesNotDeclareFailsTheReviewersReadInsteadOfBeingGuessedAt()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben, urgency: "Removed");

        var result = await fixture.Service.Get(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91001");
    }

    // ── Agreeing (FDW-2247) ─────────────────────────────────────────────────

    private static UiFeedbackAgreementRow AgreementOf(UiFeedbackRow comment, Guid person)
        => new() { FeedbackId = comment.Id, UserId = person, UserName = person == Ana ? "Ana" : "Ben", AgreedAt = DateTimeOffset.UtcNow };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AReviewerAgreesWithAnotherPersonsComment()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.Agree(theirs.Id, Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        fixture.Writes.ShouldBe(["UiFeedbackAgreement"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AgreeingAgainChangesNothingAndStillSucceeds()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);
        fixture.Agreements.Add(AgreementOf(theirs, Ana));

        var result = await fixture.Service.Agree(theirs.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        fixture.Writes.ShouldBeEmpty();
        resultValue!.AgreedByMe.ShouldBeTrue();
        resultValue.AgreeCount.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ThePersonWhoLeftACommentCannotAgreeWithIt()
    {
        var fixture = ReviewerAna();
        var mine = fixture.Add(TenantA, Ana);

        var result = await fixture.Service.Agree(mine.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-41001");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotAgreeWithACommentTheyMayNotSee()
    {
        var fixture = ReviewerAna();
        var security = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");
        var otherCompany = fixture.Add(TenantB, Ben);

        var first = await fixture.Service.Agree(security.Id, Ct);
        var second = await fixture.Service.Agree(otherCompany.Id, Ct);

        first.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        second.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACommentCarriesHowManyPeopleAgreeAndWhetherTheCallerDoes()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);
        var other = fixture.Add(TenantA, Ben, minutesAgo: 5);
        fixture.Agreements.Add(AgreementOf(theirs, Ana));
        fixture.Agreements.Add(AgreementOf(theirs, Guid.NewGuid()));
        fixture.Agreements.Add(AgreementOf(other, Guid.NewGuid()));

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);
        var opened = await fixture.Service.Get(theirs.Id, Ct);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue();
        listedValue!.Single(c => c.Id == theirs.Id).AgreeCount.ShouldBe(2);
        listedValue!.Single(c => c.Id == theirs.Id).AgreedByMe.ShouldBeTrue();
        listedValue!.Single(c => c.Id == other.Id).AgreedByMe.ShouldBeFalse();
        opened.ShouldHaveSucceeded()!.AgreeCount.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AReviewerTakesBackTheirAgreement()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.TakeBackAgreement(theirs.Id, Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        fixture.Writes.ShouldBe(["UiFeedbackAgreement"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotTakeBackAnAgreementOnACommentTheyMayNotSee()
    {
        var fixture = ReviewerAna();
        var security = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");

        var result = await fixture.Service.TakeBackAgreement(security.Id, Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailedAgreementWriteIsReportedWhenThePersonDoesNotAgreeAfterwards()
    {
        var fixture = ReviewerAna();
        fixture.FailWrite = 1;
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.Agree(theirs.Id, Ct);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AListWhoseReadSucceedsWithNoValueIsAnsweredAsTheStoresFailure()
    {
        // FDW-7926: the store passes up a cancel whole; a read that succeeded with nothing is still the store's failure, never a success.
        var fixture = AnaInA();
        fixture.RowsReadBringsNothing = true;

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        listed.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnEditWhoseWriteWasCancelledPassesTheCancelUp()
    {
        // FDW-7831: a cancel made from its code alone carries no message; the store passes it up as the cancel, never as a failure of its own.
        var fixture = AnaInA();
        fixture.CancelWrite = 1;
        var mine = fixture.Add(TenantA, Ana);

        var result = await fixture.Service.Edit(mine.Id, "clearer note", Ct);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACancelledAgreementWritePassesTheCancelUp()
    {
        var fixture = ReviewerAna();
        fixture.CancelWrite = 1;
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.Agree(theirs.Id, Ct);

        result.IsCancelled.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAgreementWriteThatFailedAndWhoseRecheckWasCancelledPassesTheCancelUp()
    {
        // FDW-6830: the recheck is asked again after the write failed; a cancel on it is the answer, never the write's failure.
        var fixture = ReviewerAna();
        fixture.FailWrite = 1;
        var theirs = fixture.Add(TenantA, Ben);
        fixture.ScriptedAgreementReads.Enqueue(Result<IEnumerable<UiFeedbackAgreementRow>>.Succeeded([]));
        fixture.ScriptedAgreementReads.Enqueue(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<UiFeedbackAgreementRow>>());

        var result = await fixture.Service.Agree(theirs.Id, Ct);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // ── Comments on a note (FDW-2248) ───────────────────────────────────────

    private static UiFeedbackCommentRow CommentOn(UiFeedbackRow note, Guid person, string body, int minutesAgo = 0)
        => new()
        {
            Id = Guid.NewGuid(),
            FeedbackId = note.Id,
            TenantId = note.TenantId,
            AuthorUserId = person,
            AuthorName = person == Ana ? "Ana" : "Ben",
            Body = body,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo)
        };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AReviewerCommentsOnAnotherPersonsNote()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.AddComment(theirs.Id, "Same here on the totals column", Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        fixture.Writes.ShouldBe(["UiFeedbackComment"]);
        resultValue!.FeedbackId.ShouldBe(theirs.Id);
        resultValue.AuthorUserId.ShouldBe(Ana);
        resultValue.AuthorName.ShouldBe("Ana");
        resultValue.Body.ShouldBe("Same here on the totals column");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(null, "MESSAGING-21000")]
    [InlineData("   ", "MESSAGING-21000")]
    public async Task ACommentWithNoTextIsRefusedNamingTheField(string? body, string code)
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.AddComment(theirs.Id, body, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == code);
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommentLongerThanTheLimitIsRefusedNotCut()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.AddComment(theirs.Id, new string('x', fixture.Service.Limits.MaxBodyLength + 1), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-21001");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotCommentOnANoteTheyMayNotSee()
    {
        var fixture = ReviewerAna();
        var security = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");
        var otherCompany = fixture.Add(TenantB, Ben);

        var first = await fixture.Service.AddComment(security.Id, "Seen this too", Ct);
        var second = await fixture.Service.AddComment(otherCompany.Id, "Seen this too", Ct);

        first.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        second.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARefusalOfTheTextDoesNotTellAPersonWhoMayNotSeeTheNoteAnything()
    {
        var fixture = ReviewerAna();
        var security = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");

        var result = await fixture.Service.AddComment(security.Id, null, Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheCommentsOnANoteAreListed()
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);
        var newer = CommentOn(theirs, Ben, "second", minutesAgo: 1);
        var older = CommentOn(theirs, Ana, "first", minutesAgo: 5);
        fixture.Comments.Add(newer);
        fixture.Comments.Add(older);

        var result = await fixture.Service.ListComments(theirs.Id, 0, 50, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        // The order is the store's ORDER BY (CreatedAt, Id); the fake gateway ignores it, so this shows the service returns every comment of the note.
        resultValue!.Select(c => c.Body).ShouldBe(["second", "first"], ignoreOrder: true);
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(-1, 50)]
    [InlineData(0, 0)]
    [InlineData(0, 201)]
    public async Task AWindowOutsideTheLimitsIsRefused(int skip, int take)
    {
        var fixture = ReviewerAna();
        var theirs = fixture.Add(TenantA, Ben);

        var result = await fixture.Service.ListComments(theirs.Id, skip, take, Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-21001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReviewerCannotListTheCommentsOnANoteTheyMayNotSee()
    {
        var fixture = ReviewerAna();
        var security = fixture.Add(TenantA, Ben, urgency: "SecurityIssue");

        var result = await fixture.Service.ListComments(security.Id, 0, 50, Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ANoteCarriesHowManyCommentsItHas()
    {
        var fixture = ReviewerAna();
        var busy = fixture.Add(TenantA, Ben);
        var quiet = fixture.Add(TenantA, Ben, minutesAgo: 5);
        fixture.Comments.Add(CommentOn(busy, Ben, "one"));
        fixture.Comments.Add(CommentOn(busy, Ana, "two"));

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);
        var opened = await fixture.Service.Get(busy.Id, Ct);

        listed.ShouldHaveSucceeded()!.Single(c => c.Id == busy.Id).CommentCount.ShouldBe(2);
        listed.ShouldHaveSucceeded()!.Single(c => c.Id == quiet.Id).CommentCount.ShouldBe(0);
        opened.ShouldHaveSucceeded()!.CommentCount.ShouldBe(2);
    }

    // ── A person's name is read from their account (FDW-2199) ───────────────

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommentIsSavedUnderTheAccountsNameNotTheUserIdTheContextAnswers()
    {
        var fixture = AnaInA();

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.AuthorName.ShouldBe("Ana");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommentIsRefusedWhenItsAuthorHasNoAccountToTakeANameFrom()
    {
        var fixture = AnaInA();
        fixture.AccountNames.Clear();

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.IsFailure.ShouldBeTrue();
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ResolvingRecordsTheResolversAccountName()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var note = fixture.Add(TenantA, Ana);

        var result = await fixture.Service.Resolve(note.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.ResolvedByName.ShouldBe("Ben");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ResolvingIsRefusedWhenTheResolverHasNoAccountAndNothingIsWritten()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var note = fixture.Add(TenantA, Ana);
        fixture.AccountNames.Clear();

        var result = await fixture.Service.Resolve(note.Id, Ct);

        result.IsFailure.ShouldBeTrue();
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReopenNeedsNoNameFromTheAccount()
    {
        var fixture = new Fixture().SignedInAs(Ben, TenantA, "Ben");
        var note = fixture.Add(TenantA, Ana, state: "Resolved");
        fixture.AccountNames.Clear();

        var result = await fixture.Service.Reopen(note.Id, Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.ResolvedByName.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AgreeingAndCommentingRecordTheAccountName()
    {
        var fixture = new Fixture().SignedInAsReviewer(Ana, TenantA, "Ana");
        var note = fixture.Add(TenantA, Ben);

        var agreed = await fixture.Service.Agree(note.Id, Ct);
        var commented = await fixture.Service.AddComment(note.Id, "Same here", Ct);

        agreed.HasSucceeded(out _).ShouldBeTrue();
        commented.HasSucceeded(out var commentedValue).ShouldBeTrue();
        commentedValue!.AuthorName.ShouldBe("Ana");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AgreeingAndCommentingAreRefusedWhenThePersonHasNoAccount()
    {
        var fixture = new Fixture().SignedInAsReviewer(Ana, TenantA, "Ana");
        var note = fixture.Add(TenantA, Ben);
        fixture.AccountNames.Clear();

        var agreed = await fixture.Service.Agree(note.Id, Ct);
        var commented = await fixture.Service.AddComment(note.Id, "Same here", Ct);

        agreed.IsFailure.ShouldBeTrue();
        commented.IsFailure.ShouldBeTrue();
        fixture.Writes.ShouldBeEmpty();
    }

    // ── A comment names several components (FDW-2343) ───────────────────────

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACommentIsReadBackWithEveryComponentInTheOrderTheyWereGiven()
    {
        var fixture = AnaInA();
        var note = fixture.Add(TenantA, Ana);
        // The store hands the rows back in any order; the position is what orders them.
        fixture.Anchors.Add(new UiFeedbackAnchorRow { FeedbackId = note.Id, Ordinal = 2, Anchor = "{\"name\":\"third\"}" });
        fixture.Anchors.Add(new UiFeedbackAnchorRow { FeedbackId = note.Id, Ordinal = 0, Anchor = "{\"name\":\"first\"}" });
        fixture.Anchors.Add(new UiFeedbackAnchorRow { FeedbackId = note.Id, Ordinal = 1, Anchor = "{\"name\":\"second\"}" });

        var opened = await fixture.Service.Get(note.Id, Ct);
        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        var expected = new[] { "{\"name\":\"first\"}", "{\"name\":\"second\"}", "{\"name\":\"third\"}" };
        opened.ShouldHaveSucceeded()!.AnchorsJson.ShouldBe(expected);
        listed.ShouldHaveSucceeded()!.Single().AnchorsJson.ShouldBe(expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task EachCommentGetsOnlyItsOwnComponents()
    {
        var fixture = AnaInA();
        var first = fixture.Add(TenantA, Ana);
        var second = fixture.Add(TenantA, Ana, minutesAgo: 5);
        fixture.Anchors.Add(new UiFeedbackAnchorRow { FeedbackId = first.Id, Ordinal = 0, Anchor = "{\"name\":\"mine\"}" });
        fixture.Anchors.Add(new UiFeedbackAnchorRow { FeedbackId = second.Id, Ordinal = 0, Anchor = "{\"name\":\"theirs\"}" });

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        listed.ShouldHaveSucceeded()!.Single(c => c.Id == first.Id).AnchorsJson.ShouldBe(["{\"name\":\"mine\"}"]);
        listed.ShouldHaveSucceeded()!.Single(c => c.Id == second.Id).AnchorsJson.ShouldBe(["{\"name\":\"theirs\"}"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommentWithAnAnchorThatFailsToBeKeptIsTakenBack()
    {
        var fixture = AnaInA();
        // Writes: the note (1), its two tags (2, 3), then its first component (4).
        fixture.FailWrite = 4;

        var result = await fixture.Service.Create(ValidRequest(), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
        fixture.Writes.ShouldBe(["UiFeedback", "UiFeedbackTag", "UiFeedbackTag", "UiFeedbackAnchor", "UiFeedbackAnchor", "UiFeedbackComment", "UiFeedbackAgreement", "AlertAction", "AlertEveryoneAction", "UiFeedbackTag", "UiFeedbackScreenshot", "UiFeedback"]);
    }

    // ── Questions ───────────────────────────────────────────────────────────

    private static readonly Guid Eve = Guid.NewGuid();
    private static readonly Guid Fay = Guid.NewGuid();
    private static readonly Guid Finance = Guid.NewGuid();

    private static CreateUiFeedbackRequest QuestionOn(string route, params string[] tags)
    {
        var request = ValidRequest();
        request.Route = route;
        request.Urgency = "Normal";
        request.Tags = tags.Length == 0 ? ["Question"] : tags;
        request.Body = "Where does this number come from?";
        return request;
    }

    private static UiFeedbackRow QuestionIn(Fixture fixture, Guid authorId, string route, string urgency = "Normal")
    {
        var row = fixture.Add(TenantA, authorId, urgency);
        row.Route = route;
        fixture.Tags.Add(new UiFeedbackTagRow { FeedbackId = row.Id, Tag = "Question" });
        return row;
    }

    private static Fixture DatasetOwnerEve() => new Fixture().SignedInHolding(Eve, TenantA, "Eve", ["datasets:write"]);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AQuestionIsToldToTheHoldersOfThePermissionItsScreenMapsToOnceAndAsAQuestion()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.Add(Ben);
        fixture.TenantAnswerers.AddRange([(Eve, "datasets:write"), (Eve, "datasets:write"), (Fay, "data:write")]);

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        result.Messages.ShouldBeEmpty();
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben, Eve], ignoreOrder: true);
        var asked = fixture.Told.Single(m => m.RecipientUserId == Eve);
        asked.Subject.ShouldBe("Ana asked a question on /datasets/$name");
        asked.MessageType.ShouldBe("UiFeedback");
        asked.ActionUrl.ShouldBe($"/feedback/{resultValue!.Id:D}");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    [InlineData("/datasets/$name/fields/$field", "fields:write")]
    [InlineData("/datasets/$name/fields", "fields:write")]
    [InlineData("/datasets", "datasets:write")]
    [InlineData("/datasets/$name", "datasets:write")]
    [InlineData("/data/sources", "data:write")]
    [InlineData("/documents/", "document-setup:write")]
    public async Task TheLongestRoutePrefixThatMatchesWholeSegmentsSaysWhoAnswers(string route, string permission)
    {
        var fixture = AnaInA();
        fixture.TenantAnswerers.Add((Eve, permission));
        fixture.TenantAnswerers.AddRange(new[] { "fields:write", "datasets:write", "data:write", "document-setup:write" }
            .Where(other => other != permission).Select(other => (Fay, other)));

        await fixture.Service.Create(QuestionOn(route), Ct);

        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Eve]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AQuestionOnAScreenNoPrefixMatchesIsToldOnlyToTheReaders()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.Add(Ben);
        fixture.TenantAnswerers.Add((Eve, "datasets:write"));

        var result = await fixture.Service.Create(QuestionOn("/pipelines"), Ct);

        result.Messages.ShouldBeEmpty();
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ADeploymentWithNoAnswerersSettingTellsAQuestionOnlyToTheReaders()
    {
        var fixture = AnaInA();
        fixture.AnswerersSetting = null;
        fixture.TenantReaders.Add(Ben);
        fixture.TenantAnswerers.Add((Eve, "datasets:write"));

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldBeEmpty();
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben]);
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("not json")]
    [InlineData("[{\"routePrefix\":\"datasets\",\"permission\":\"datasets:write\"}]")]
    [InlineData("[{\"routePrefix\":\"/datasets\",\"permission\":\" \"}]")]
    [InlineData("[{\"routePrefix\":\"/datasets\",\"permission\":\"a:write\"},{\"routePrefix\":\"/datasets/\",\"permission\":\"b:write\"}]")]
    public async Task ASettingThatIsNotAListOfPrefixesAndPermissionsIsReportedAndTheQuestionIsKeptAndToldToItsReaders(string setting)
    {
        var fixture = AnaInA();
        fixture.AnswerersSetting = setting;
        fixture.TenantReaders.Add(Ben);

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-61005");
        fixture.Writes.ShouldContain("UiFeedback");
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AnAnswererWhoIsTheAuthorOrAlreadyAReaderIsNotToldTwice()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.Add(Ben);
        fixture.PlatformReaders.Add(Cy);
        fixture.TenantAnswerers.AddRange([(Ana, "datasets:write"), (Ben, "datasets:write"), (Cy, "datasets:write"), (Eve, "datasets:write")]);

        await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben, Cy, Eve], ignoreOrder: true);
        fixture.Told.Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AQuestionAskedInAnOrganizationIsToldToThoseItsRolesGiveThePermissionToo()
    {
        var other = Guid.NewGuid();
        var fixture = new Fixture().SignedInHolding(Ana, TenantA, "Ana", [], Finance);
        fixture.TenantAnswerers.Add((Eve, "document-setup:write"));
        fixture.OrganizationAnswerers.AddRange([(Fay, "document-setup:write", Finance), (Dee, "document-setup:write", other), (Cy, "datasets:write", Finance)]);

        await fixture.Service.Create(QuestionOn("/documents/$id"), Ct);

        fixture.OrganizationsAsked.ShouldBe([Finance]);
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Eve, Fay], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AQuestionAskedInNoOrganizationAsksForNoOrganizationsHolders()
    {
        var fixture = AnaInA();
        fixture.OrganizationAnswerers.Add((Fay, "datasets:write", Finance));

        await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        fixture.OrganizationsAsked.ShouldBeEmpty();
        fixture.Told.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ACommentThatIsNotAQuestionIsToldToNoAnswerer()
    {
        var fixture = AnaInA();
        fixture.TenantAnswerers.Add((Eve, "datasets:write"));

        await fixture.Service.Create(QuestionOn("/datasets/$name", "UsabilityIssue"), Ct);

        fixture.Told.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAnswererWhoCannotBeToldIsReportedAndTheQuestionAndTheOtherAnswerersAreKept()
    {
        var fixture = AnaInA();
        fixture.TenantAnswerers.AddRange([(Eve, "datasets:write"), (Fay, "datasets:write")]);
        fixture.UnreachableReader = Eve;

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-71007");
        fixture.Writes.ShouldContain("UiFeedback");
        fixture.Told.Select(m => m.RecipientUserId).ShouldContain(Fay);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnswerersThatCannotBeFoundAreReportedAndTheQuestionIsKept()
    {
        var fixture = AnaInA();
        fixture.TenantReaders.Add(Ben);
        fixture.AnswererLookup = Failure.From(new GenericMessage("the roles are unreadable"));

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        result.HasSucceeded(out _).ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-71008");
        fixture.Told.Select(m => m.RecipientUserId).ShouldBe([Ben]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWithoutTheCommentRightsMayAskAQuestion()
    {
        var fixture = new Fixture().SignedInHolding(Ana, TenantA, "Ana", []);

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name"), Ct);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Tags.ShouldBe(["Question"]);
        resultValue.IsMine.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("UsabilityIssue")]
    [InlineData("Question,FeatureRequest")]
    public async Task APersonWithoutTheWriteRightMayLeaveNothingButAQuestion(string tags)
    {
        var fixture = new Fixture().SignedInHolding(Ana, TenantA, "Ana", ["ui-feedback:read"]);

        var result = await fixture.Service.Create(QuestionOn("/datasets/$name", tags.Split(',')), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-100002");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWithoutTheWriteRightMayNotLeaveACommentWithNoTag()
    {
        var fixture = new Fixture().SignedInHolding(Ana, TenantA, "Ana", []);
        var request = QuestionOn("/datasets/$name");
        request.Tags = [];

        var result = await fixture.Service.Create(request, Ct);

        result.Messages.ShouldContain(m => m.Code == "MESSAGING-100002");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAnswererOpensTheQuestionItsPictureAndItsThreadAndAnswersIt()
    {
        var fixture = DatasetOwnerEve();
        var question = QuestionIn(fixture, Ana, "/datasets/$name");
        question.HasScreenshot = true;
        fixture.Pictures.Add(new UiFeedbackScreenshotRow { FeedbackId = question.Id, ContentType = "image/png", Picture = [1, 2, 3] });
        fixture.Comments.Add(new UiFeedbackCommentRow { Id = Guid.NewGuid(), FeedbackId = question.Id, AuthorUserId = Ana, AuthorName = "Ana", Body = "Anyone?", CreatedAt = DateTimeOffset.UtcNow });

        var opened = await fixture.Service.Get(question.Id, Ct);
        var picture = await fixture.Service.GetPicture(question.Id, Ct);
        var thread = await fixture.Service.ListComments(question.Id, 0, 50, Ct);
        var answer = await fixture.Service.AddComment(question.Id, "It is the sum of the rows", Ct);

        opened.HasSucceeded(out _).ShouldBeTrue();
        picture.HasSucceeded(out _).ShouldBeTrue();
        thread.HasSucceeded(out var threadValue).ShouldBeTrue();
        threadValue!.Count.ShouldBe(1);
        answer.HasSucceeded(out _).ShouldBeTrue();
        fixture.Writes.ShouldBe(["UiFeedbackComment"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAnswererFindsTheAlertOfAQuestionPutToThem()
    {
        var fixture = DatasetOwnerEve();
        var question = QuestionIn(fixture, Ana, "/datasets/$name");

        var found = await fixture.Service.Find(question.Id, Ct);

        found.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAnswerersRightOpensASecurityQuestionPutToThem()
    {
        var fixture = DatasetOwnerEve();
        var question = QuestionIn(fixture, Ana, "/datasets/$name", "SecurityIssue");

        var opened = await fixture.Service.Get(question.Id, Ct);

        opened.HasSucceeded(out _).ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("/datasets/$name", false)]
    [InlineData("/documents/$id", true)]
    [InlineData("/pipelines", true)]
    public async Task AnAnswererCannotOpenWhatWasNotPutToThemAndItDoesNotExistForThem(string route, bool question)
    {
        var fixture = DatasetOwnerEve();
        var comment = question ? QuestionIn(fixture, Ana, route) : fixture.Add(TenantA, Ana);
        comment.Route = route;

        var opened = await fixture.Service.Get(comment.Id, Ct);
        var picture = await fixture.Service.GetPicture(comment.Id, Ct);
        var thread = await fixture.Service.ListComments(comment.Id, 0, 50, Ct);
        var answer = await fixture.Service.AddComment(comment.Id, "An answer", Ct);
        var found = await fixture.Service.Find(comment.Id, Ct);

        opened.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        picture.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        thread.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        answer.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
        found.ShouldHaveSucceeded().ShouldBeNull();
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAnswererCannotOpenAQuestionOfAnotherTenant()
    {
        var fixture = DatasetOwnerEve();
        var question = QuestionIn(fixture, Ana, "/datasets/$name");
        question.TenantId = TenantB;

        var opened = await fixture.Service.Get(question.Id, Ct);

        opened.Messages.ShouldContain(m => m.Code == "MESSAGING-31004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAnswererMayNotChangeTheQuestion()
    {
        var fixture = DatasetOwnerEve();
        var question = QuestionIn(fixture, Ana, "/datasets/$name");

        var edited = await fixture.Service.Edit(question.Id, "changed", Ct);

        edited.Messages.ShouldContain(m => m.Code == "MESSAGING-100000");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheAskerWithoutTheCommentRightsRepliesInTheThreadOfTheirQuestion()
    {
        var fixture = new Fixture().SignedInHolding(Ana, TenantA, "Ana", []);
        var question = QuestionIn(fixture, Ana, "/pipelines");

        var reply = await fixture.Service.AddComment(question.Id, "Thanks", Ct);

        reply.HasSucceeded(out _).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReaderWithoutTheWriteRightMayNotCommentOnANoteThatIsNotAQuestionPutToThem()
    {
        var fixture = new Fixture().SignedInHolding(Ben, TenantA, "Ben", ["ui-feedback:read"]);
        var note = fixture.Add(TenantA, Ana);

        var comment = await fixture.Service.AddComment(note.Id, "Seen", Ct);

        comment.Messages.ShouldContain(m => m.Code == "MESSAGING-100003");
        fixture.Writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWithoutTheCommentRightsListsTheirOwnCommentsAndTheQuestionsPutToThem()
    {
        var fixture = DatasetOwnerEve();
        var own = fixture.Add(TenantA, Eve);
        var asked = QuestionIn(fixture, Ana, "/datasets/$name");
        QuestionIn(fixture, Ana, "/documents/$id");
        fixture.Add(TenantA, Ana);

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue();
        listedValue!.Select(c => c.Id).ShouldBe([own.Id, asked.Id], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AskedOfMeListsOnlyTheQuestionsPutToTheCaller()
    {
        var fixture = new Fixture().SignedInHolding(Eve, TenantA, "Eve", ["ui-feedback:read", "ui-feedback:write", "datasets:write"]);
        fixture.Add(TenantA, Eve);
        var asked = QuestionIn(fixture, Ana, "/datasets/$name");
        QuestionIn(fixture, Ana, "/documents/$id");
        fixture.Add(TenantA, Ana);

        var listed = await fixture.Service.List(new UiFeedbackQuery { AskedOfMe = true }, Ct);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue();
        listedValue!.Select(c => c.Id).ShouldBe([asked.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AListThatWouldShowAnAnswererAnotherTenantsQuestionFailsInsteadOfShowingIt()
    {
        var fixture = DatasetOwnerEve();
        var question = QuestionIn(fixture, Ana, "/datasets/$name");
        question.TenantId = TenantB;

        var listed = await fixture.Service.List(new UiFeedbackQuery(), Ct);

        listed.IsFailure.ShouldBeTrue();
        listed.Messages.ShouldContain(m => m.Code == "MESSAGING-91001");
    }
}
