using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW057 after FDW-5476: the result a Process method of a result type is handed is a failure by how it is reached, so reading its failure reason is not reported. Compiled against the real Fdw assemblies.
/// </summary>
public class FailureReasonGuardTests : ResultCodeAnalyzerTestBase<UncheckedFailureReasonAnalyzer>
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task FailureReasonOfTheResultAProcessMethodIsHandedIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            namespace Domain
            {
                public sealed class DomainOption : ResultTypeBase
                {
                    // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                    public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                    public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                    public override string ClientAction => ResultCategories.ById(9).ClientAction;

                    public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                    public DomainOption()
                        : base(20001, "Domain")
                    {
                    }

                    public override Result<T> Process<T>(Result received, ResultContext context)
                    {
                        // Why PassUp and Caused, not Failure.From(reason): the fixtures compile with no union conversion (FDW-8212).
                        var reason = received.FailureReason();
                        return received.PassUp<T>().Caused(reason);
                    }
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task FailureReasonOfAResultInAnyOtherMethodStillReports()
    {
        await Verify("""
            using Fdw.Results;

            namespace Domain
            {
                public class Reader
                {
                    public object Read(Result received) => {|FDW057:received.FailureReason()|};
                }

                public sealed class DomainOption : ResultTypeBase
                {
                    // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                    public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                    public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                    public override string ClientAction => ResultCategories.ById(9).ClientAction;

                    public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                    public DomainOption()
                        : base(20001, "Domain")
                    {
                    }

                    public override Result<T> Process<T>(Result received, ResultContext context)
                    {
                        System.Func<Result, object> later = result => {|FDW057:result.FailureReason()|};
                        later(received);
                        return received.PassUp<T>();
                    }
                }
            }
            """);
    }
}
