using System.Threading.Tasks;
using Xunit;
using VerifyCS = Microsoft.CodeAnalysis.CSharp.Testing.CSharpAnalyzerVerifier<
    Fdw.ServiceTypes.Analyzers.DomainAttachedAtStartAnalyzer,
    Microsoft.CodeAnalysis.Testing.DefaultVerifier>;

namespace Fdw.ServiceTypes.Analyzers.Tests;

/// <summary>
/// Tests for <see cref="DomainAttachedAtStartAnalyzer"/> (FDW077, FDW-8314): a service type, service type collection or endpoint collection that
/// builds a domain configuration provider declares it with AttachesAtStart, by its own type or the service it is registered as.
/// </summary>
public class DomainAttachedAtStartAnalyzerTests
{
    private const string Fixture = """
        using System;

        namespace Fdw.Services.Configuration
        {
            public abstract class DomainConfigurationProviderBase<TImplementation, TDomain> { }

            public abstract class DomainConfigurationProviderBase<TImplementation> : DomainConfigurationProviderBase<TImplementation, object> { }
        }

        namespace Fdw.Services.Abstractions
        {
            public abstract class ServiceTypeBase
            {
                protected void AttachesAtStart<TDomainProvider>() where TDomainProvider : class { }

                protected void Registration(Func<int, int> method) { }
            }

            public abstract class ServiceTypeCollectionBase<TBase>
            {
                protected static void AttachesAtStart<TDomainProvider>() where TDomainProvider : class { }

                protected static void Registration(Func<int, int> method) { }
            }

            public abstract class EndpointTypeCollectionBase<TBase>
            {
                protected void AttachesAtStart<TDomainProvider>() where TDomainProvider : class { }
            }
        }

        namespace TestNamespace
        {
            using Fdw.Services.Configuration;

            public interface IThingConfigurationProvider { }

            public sealed class ThingConfigurationProvider : DomainConfigurationProviderBase<string>, IThingConfigurationProvider { }

            public sealed class NotADomain { }
        }

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ServiceTypeBuildingAnUndeclaredDomainProvider_ReportsDiagnostic()
    {
        var test = Fixture + """
            namespace TestNamespace
            {
                using Fdw.Services.Abstractions;

                public sealed class ThingServiceType : ServiceTypeBase
                {
                    public ThingServiceType()
                    {
                        Registration(value =>
                        {
                            var domain = {|#0:new ThingConfigurationProvider()|};
                            return value;
                        });
                    }
                }
            }
            """;

        await VerifyCS.VerifyAnalyzerAsync(
            test,
            VerifyCS.Diagnostic("FDW077").WithLocation(0).WithArguments("ThingServiceType", "ThingConfigurationProvider"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ServiceTypeDeclaringTheProvidersOwnType_NoDiagnostic()
    {
        var test = Fixture + """
            namespace TestNamespace
            {
                using Fdw.Services.Abstractions;

                public sealed class ThingServiceType : ServiceTypeBase
                {
                    public ThingServiceType()
                    {
                        AttachesAtStart<ThingConfigurationProvider>();
                        Registration(value =>
                        {
                            var domain = new ThingConfigurationProvider();
                            return value;
                        });
                    }
                }
            }
            """;

        await VerifyCS.VerifyAnalyzerAsync(test);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task CollectionDeclaringTheInterfaceItRegistersUnder_NoDiagnostic()
    {
        var test = Fixture + """
            namespace TestNamespace
            {
                using Fdw.Services.Abstractions;

                public partial class ThingTypes : ServiceTypeCollectionBase<object>
                {
                    static ThingTypes()
                    {
                        AttachesAtStart<IThingConfigurationProvider>();
                        Registration(value =>
                        {
                            var domain = new ThingConfigurationProvider();
                            return value;
                        });
                    }
                }
            }
            """;

        await VerifyCS.VerifyAnalyzerAsync(test);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task CollectionDeclaringAnotherDomain_ReportsDiagnostic()
    {
        var test = Fixture + """
            namespace TestNamespace
            {
                using Fdw.Services.Abstractions;

                public interface IOtherConfigurationProvider { }

                public partial class ThingTypes : ServiceTypeCollectionBase<object>
                {
                    static ThingTypes()
                    {
                        AttachesAtStart<IOtherConfigurationProvider>();
                        Registration(value =>
                        {
                            var domain = {|#0:new ThingConfigurationProvider()|};
                            return value;
                        });
                    }
                }
            }
            """;

        await VerifyCS.VerifyAnalyzerAsync(
            test,
            VerifyCS.Diagnostic("FDW077").WithLocation(0).WithArguments("ThingTypes", "ThingConfigurationProvider"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task EndpointCollectionBuildingAnUndeclaredDomainProvider_ReportsDiagnostic()
    {
        var test = Fixture + """
            namespace TestNamespace
            {
                using Fdw.Services.Abstractions;

                public sealed class ThingEndpoints : EndpointTypeCollectionBase<object>
                {
                    public object Build() => {|#0:new ThingConfigurationProvider()|};
                }
            }
            """;

        await VerifyCS.VerifyAnalyzerAsync(
            test,
            VerifyCS.Diagnostic("FDW077").WithLocation(0).WithArguments("ThingEndpoints", "ThingConfigurationProvider"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task StaticHelperAndNonDomainConstruction_NoDiagnostic()
    {
        var test = Fixture + """
            namespace TestNamespace
            {
                using Fdw.Services.Abstractions;

                public static class ThingRegistration
                {
                    public static object Build() => new ThingConfigurationProvider();
                }

                public sealed class ThingServiceType : ServiceTypeBase
                {
                    public object Build() => new NotADomain();
                }
            }
            """;

        await VerifyCS.VerifyAnalyzerAsync(test);
    }
}
