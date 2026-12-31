using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW067 (FDW-5476): a single-code ResultTypes option handles a canonical code, where the number within its band is below 1000. A code
/// in a package's own range is handled by the option of its band. Compiled against the real Fdw assemblies.
/// </summary>
public class ResultCodeOptionRangeAnalyzerTests : ResultCodeAnalyzerTestBase<ResultCodeOptionRangeAnalyzer>
{
    private const string Rule = ResultCodeOptionRangeAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task SingleCodeOptionForACodeOfAPackagesOwnRangeReports()
    {
        await Verify("""
            using Fdw.Results;

            [{|FDW067:ResultCodeOption(21001)|}]
            public sealed class OwnRangeOption : ResultTypeBase
            {
                // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                public override string ClientAction => ResultCategories.ById(9).ClientAction;

                public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                public OwnRangeOption()
                    : base(21001, "OwnRange")
                {
                }

                public override Result<T> Process<T>(Result received, ResultContext context) => received.PassUp<T>();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task SingleCodeOptionForACanonicalCodeIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            [ResultCodeOption(20001)]
            public sealed class CanonicalOption : ResultTypeBase
            {
                // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                public override string ClientAction => ResultCategories.ById(9).ClientAction;

                public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                public CanonicalOption()
                    : base(20001, "Canonical")
                {
                }

                public override Result<T> Process<T>(Result received, ResultContext context) => received.PassUp<T>();
            }

            [ResultCodeOption(30999)]
            public sealed class LastCanonicalOption : ResultTypeBase
            {
                // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                public override string ClientAction => ResultCategories.ById(9).ClientAction;

                public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                public LastCanonicalOption()
                    : base(30999, "LastCanonical")
                {
                }

                public override Result<T> Process<T>(Result received, ResultContext context) => received.PassUp<T>();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task OptionOfABandIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            [ResultBandOption(2)]
            public sealed class BandOption : BandResultTypeBase
            {
                public BandOption()
                    : base(2, "Band")
                {
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task NothingIsReportedWhereTheRuleIsOffAndTheRepositoryTurnsItOn()
    {
        await VerifyOnInTheRepository("""
            using Fdw.Results;

            [{|FDW067:ResultCodeOption(21001)|}]
            public sealed class OwnRangeOption : ResultTypeBase
            {
                // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                public override string ClientAction => ResultCategories.ById(9).ClientAction;

                public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                public OwnRangeOption()
                    : base(21001, "OwnRange")
                {
                }

                public override Result<T> Process<T>(Result received, ResultContext context) => received.PassUp<T>();
            }
            """, null, Rule);
    }
}
