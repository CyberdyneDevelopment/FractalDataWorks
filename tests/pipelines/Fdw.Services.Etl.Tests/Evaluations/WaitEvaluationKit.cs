using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Etl.Tests.Evaluations;

internal static class WaitEvaluationKit
{
    public static WaitEvaluationLayer Layer(string owner, string mode) => new(owner, WaitEvaluationModes.ByName(mode));

    /// <summary>
    /// The scope factory the singleton gate and reporter open a scope from: the evaluations of the run queue are scoped, as they are in a host (FDW-4611, FDW-9495), and the
    /// ambient accessor is the one singleton every scope shares.
    /// </summary>
    public static IServiceScopeFactory Scopes(IEvaluations<RunQueue> evaluations, IAuthenticationContextAccessor? accessor = null) =>
        Scopes(accessor, services => services.AddScoped(_ => evaluations));

    /// <summary>The same, with a registration of the caller's own for the scoped services.</summary>
    public static IServiceScopeFactory Scopes(IAuthenticationContextAccessor? accessor, Action<IServiceCollection> scoped)
    {
        var services = new ServiceCollection();
        services.AddSingleton(accessor ?? new AuthenticationContextAccessor());
        services.AddScoped<IPolicies, QuietPolicies>();
        scoped(services);
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }
}
