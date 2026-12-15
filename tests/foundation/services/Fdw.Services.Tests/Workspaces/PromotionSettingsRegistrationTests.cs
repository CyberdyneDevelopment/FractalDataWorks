using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-8984 on the declared-defaults mechanism (FDW-7103): whether a promotion is refused while a question about an item in it is not answered is
/// configuration, declared on. With nothing stated the declared default applies; a value the host's configuration states under <c>Workspaces:Default</c>
/// wins; a host's <see cref="ServiceTypeDefaults.Override"/> applies when its configuration states none; a value that is neither true nor false refuses
/// registration and names the key.
/// </summary>
/// <remarks>An override is process-wide, so this runs in the collection every reader of these defaults runs in, and each test puts the declared value back.</remarks>
[Collection(nameof(ServicesTestCollection))]
[Trait("Category", "Configuration")]
public sealed class PromotionSettingsRegistrationTests
{
    private const string Section = "Workspaces:Default";

    private static (HostApplicationBuilder Builder, IGenericResult<IHostApplicationBuilder> Registered) Register(string? stated = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        if (stated is not null)
            builder.Configuration[$"{Section}:{PromotionSettings.RequiresQuestionsAnsweredKey}"] = stated;

        return (builder, new DefaultWorkspaceServiceType().Register(builder, NullLoggerFactory.Instance));
    }

    private static bool RequiresQuestionsAnswered(HostApplicationBuilder builder)
    {
        using var services = builder.Services.BuildServiceProvider();
        return services.GetRequiredService<PromotionSettings>().RequiresQuestionsAnswered;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheOptionDeclaresTheSettingOn()
    {
        new DefaultWorkspaceServiceType().DeclaredDefaults[PromotionSettings.RequiresQuestionsAnsweredKey].ShouldBe(true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheDeclaredDefaultAppliesWhenNothingIsStated()
    {
        var (builder, registered) = Register();

        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        RequiresQuestionsAnswered(builder).ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public void AValueTheConfigurationStatesWinsOverTheDeclaredOne(string stated, bool expected)
    {
        var (builder, registered) = Register(stated);

        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        RequiresQuestionsAnswered(builder).ShouldBe(expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AValueTheHostOverridesBeforeRegisteringAppliesAndTheConfigurationWinsOverIt()
    {
        try
        {
            ServiceTypeDefaults.Override(new DefaultWorkspaceServiceType(), PromotionSettings.RequiresQuestionsAnsweredKey, false);

            var (overridden, overriddenRegistered) = Register();
            overriddenRegistered.IsSuccess.ShouldBeTrue(overriddenRegistered.CurrentMessage);
            RequiresQuestionsAnswered(overridden).ShouldBeFalse();

            var (stated, statedRegistered) = Register("true");
            statedRegistered.IsSuccess.ShouldBeTrue(statedRegistered.CurrentMessage);
            RequiresQuestionsAnswered(stated).ShouldBeTrue();
        }
        finally
        {
            ServiceTypeDefaults.Override(new DefaultWorkspaceServiceType(), PromotionSettings.RequiresQuestionsAnsweredKey, true);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AStatedValueThatIsNeitherTrueNorFalseRefusesRegistrationAndNamesTheKey()
    {
        var (builder, registered) = Register("sometimes");

        registered.IsSuccess.ShouldBeFalse();
        registered.CurrentMessage!.ShouldContain($"{Section}:{PromotionSettings.RequiresQuestionsAnsweredKey}");
        builder.Services.ShouldNotContain(descriptor => descriptor.ServiceType == typeof(PromotionSettings));
    }
}
