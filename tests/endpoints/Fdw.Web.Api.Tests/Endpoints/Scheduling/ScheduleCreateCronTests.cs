using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Scheduling;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Endpoints;
using Fdw.Services.Settings;
using Fdw.Tests.Shared;
using FastEndpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Scheduling;

/// <summary>
/// The create route refuses a cron expression that would not run as stated, and saves one that will (FDW-11155).
/// </summary>
public sealed class ScheduleCreateCronTests
{
    private const string Kind = "Cron";
    private const string HeldRole = "etl-runner";

    private static readonly Guid Tenant = Guid.Parse("11155000-0000-0000-0000-0000000000a1");
    private static readonly Guid Pipeline = Guid.Parse("11155000-0000-0000-0000-0000000000b1");
    private static readonly Guid Person = Guid.Parse("11155000-0000-0000-0000-0000000000d1");

    private readonly Mock<IRunGrants> _grants = new();
    private readonly Mock<IRoleGrants> _roleGrants = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new();
    private readonly List<IScheduleImplementationConfiguration> _saved = [];

    public ScheduleCreateCronTests()
    {
        _roleGrants.Setup(r => r.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyCollection<string>>.Succeeded(["pipelines:execute"]));
        _settings.Setup(s => s.Read<int>(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(3)));
    }

    [Theory]
    [InlineData("99 99 * * *", "SCHEDULING-21014")]
    [InlineData("0 0 4 * * ?", "SCHEDULING-21015")]
    [InlineData("0 9 1 * MON", "SCHEDULING-21015")]
    [Trait("Priority", "P0")]
    public async Task AWrongCronExpressionIsRefusedWithItsCodeAndNothingIsSaved(string expression, string code)
    {
        var result = await Create(expression);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe(code);
        _saved.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARightCronExpressionIsSaved()
    {
        var result = await Create("0 4 * * MON-FRI");

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _saved.ShouldHaveSingleItem().CronExpression.ShouldBe("0 4 * * MON-FRI");
    }

    private async Task<Result<ScheduleDetailDto>> Create(string expression)
    {
        var caller = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimDefinitions.sub.Name, Person.ToString()),
                new Claim(ClaimDefinitions.tenantId.Name, Tenant.ToString()),
                new Claim(ClaimDefinitions.perm.Name, "pipelines:execute"),
                new Claim(ClaimDefinitions.roles.Name, HeldRole),
            ],
            "Test"));
        var endpoint = Factory.Create<Endpoint>(
            context => context.User = caller, Schedules(), _roleGrants.Object, _grants.Object, new Lazy<IEffectiveSettingsProvider>(() => _settings.Object));

        return await endpoint.Run(
            new CreateScheduleRequest
            {
                Name = "Nightly",
                PipelineId = Pipeline,
                PipelineName = "Orders",
                SchedulerType = Kind,
                CronExpression = expression,
                TimeZoneId = "Etc/UTC",
                MissedFireRule = "Skip",
                IsEnabled = true,
                RunRoles = [HeldRole],
            },
            TestContext.Current.CancellationToken);
    }

    // The real provider over an empty table of schedules; what is saved is recorded.
    private ScheduleConfigurationProvider Schedules()
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(Tenant, "Schedule");

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string>()));

        var implementation = new Mock<IConfigurationWriteParticipant<IScheduleImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(ScheduleImplementationConfiguration));
        implementation.Setup(p => p.Save(
                It.IsAny<IScheduleImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((IScheduleImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) => _saved.Add(record))
            .ReturnsAsync(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));

        var provider = new ScheduleConfigurationProvider(
            NullLogger<ScheduleConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "Schedule", writer.Object, queries.Object);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }

    /// <summary>The create as a host closes it, with its protected step opened to the test.</summary>
    public sealed class Endpoint(ScheduleConfigurationProvider provider, IRoleGrants grants, IRunGrants runGrants, Lazy<IEffectiveSettingsProvider> settings)
        : CreateScheduleEndpointBase<IScheduleImplementationConfiguration>(
            NullLogger<CreateScheduleEndpointBase<IScheduleImplementationConfiguration>>.Instance, provider, grants, runGrants, settings)
    {
        /// <summary>Runs the create.</summary>
        public Task<Result<ScheduleDetailDto>> Run(CreateScheduleRequest request, CancellationToken cancellationToken)
            => Create(request, cancellationToken);

        /// <inheritdoc />
        protected override IScheduleImplementationConfiguration CreateConfiguration(CreateScheduleRequest request, Guid scheduleId, IReadOnlyList<string> runRoles)
        {
            var config = new ScheduleImplementationConfiguration
            {
                Id = scheduleId,
                Name = request.Name,
                Domain = "Schedule",
                Implementation = request.SchedulerType,
                PipelineId = request.PipelineId,
                PipelineName = request.PipelineName,
                CronExpression = request.CronExpression,
                TimeZoneId = request.TimeZoneId,
                MissedFireRule = request.MissedFireRule,
            };
            config.ReplaceRunRoles(runRoles);
            return config;
        }

        /// <inheritdoc />
        protected override ScheduleDetailDto MapToDetail(IScheduleImplementationConfiguration savedConfig, CreateScheduleRequest request, Guid scheduleId)
            => ScheduleDtoMapper.Detail(savedConfig);
    }
}
