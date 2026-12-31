using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Calculations.Abstractions.Fluency;
using Fdw.Services.Calculations.Abstractions.Trees;
using Xunit;
using static Fdw.Services.Calculations.Abstractions.Fluency.Calc;
using static Fdw.Services.Calculations.Tests.CalculationTrees.CalculationTestSupport;

namespace Fdw.Services.Calculations.Tests.CalculationTrees;

/// <summary>
/// A tree that cannot be evaluated is refused when it is built, with a code that names what is wrong.
/// </summary>
public class CalculationBuildRefusalTests
{
    [Fact]
    public void AForwardReferenceIsRefused()
    {
        var built = CalculationArray.Named("r1").Result("a", Ref("b")).Result("b", Constant(1)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("ForwardReference");
    }

    [Fact]
    public void AResultCannotReferenceItself()
    {
        var built = CalculationArray.Named("r2").Result("a", Ref("a").Add(1)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("ForwardReference");
    }

    [Fact]
    public void AnUnknownOperatorIsRefused()
    {
        var built = CalculationArray.Named("r3").Result("a", CalculationNode.Of("Nope")).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("NodeOperatorUnknown");
    }

    [Fact]
    public void AWrongNumberOfOperandsIsRefused()
    {
        var built = CalculationArray.Named("r4").Result("a", CalculationNode.Of("Divide", Field("x"))).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("NodeArityInvalid");
    }

    [Fact]
    public void AConditionWhereANumberIsNeededIsRefused()
    {
        var built = CalculationArray.Named("r5").Result("a", Add(Equal(Field("x"), 1), 1)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("OperandTypeMismatch");
    }

    [Fact]
    public void ANumberWhereAConditionIsNeededIsRefused()
    {
        var built = CalculationArray.Named("r6").Result("a", When(Constant(1), 1, 2)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("OperandTypeMismatch");
    }

    [Fact]
    public void AResultThatIsAConditionIsRefused()
    {
        var built = CalculationArray.Named("r7").Result("a", Equal(Field("x"), 1)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("OperandTypeMismatch");
    }

    [Fact]
    public void ADuplicateResultNameIsRefused()
    {
        var built = CalculationArray.Named("r8").Result("a", Constant(1)).Result("a", Constant(2)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("DuplicateResultName");
    }

    [Fact]
    public void AResultThatShadowsAnInputFieldIsRefused()
    {
        var built = CalculationArray.Named("r9").Result("x", Field("x").Add(1)).Build(Limits, NullLogger.Instance);

        RefusalOf(built.WithoutValue()).ShouldBe("ResultShadowsField");
    }

    [Fact]
    public void ARoundNeedsAKnownModeAndPlacesInRange()
    {
        var unknownMode = CalculationArray.Named("r10").Result("a", Field("x").Round(2, "Banker")).Build(Limits, NullLogger.Instance);
        var tooManyPlaces = CalculationArray.Named("r11").Result("a", Field("x").Round(29, "ToEven")).Build(Limits, NullLogger.Instance);
        var wrongCase = CalculationArray.Named("r11b").Result("a", Field("x").Round(2, "toeven")).Build(Limits, NullLogger.Instance);
        var noMode = CalculationArray.Named("r11c").Result("a", new CalculationNode("Round", null, null, null, 2, null, [Field("x")])).Build(Limits, NullLogger.Instance);

        RefusalOf(unknownMode.WithoutValue()).ShouldBe("NodeMemberInvalid");
        RefusalOf(tooManyPlaces.WithoutValue()).ShouldBe("NodeMemberInvalid");
        RefusalOf(wrongCase.WithoutValue()).ShouldBe("NodeMemberInvalid");
        RefusalOf(noMode.WithoutValue()).ShouldBe("NodeMemberInvalid");
    }

    [Fact]
    public void AConstantNeedsExactlyOneLiteral()
    {
        var bare = new CalculationNode("Constant", null, null, null, null, null, []);

        RefusalOf(CalculationArray.Named("r12").Result("a", bare).Build(Limits, NullLogger.Instance).WithoutValue()).ShouldBe("NodeMemberInvalid");
    }

    [Fact]
    public void ALimitThatIsPassedIsRefused()
    {
        var tooManyNodes = CalculationArray.Named("r13").Result("a", Add(Field("x"), Field("y"), Field("w"))).Build(new CalculationLimits(10, 3, 5), NullLogger.Instance);
        var tooDeep = CalculationArray.Named("r14").Result("a", Negate(Negate(Negate(Field("x"))))).Build(new CalculationLimits(10, 100, 2), NullLogger.Instance);
        var tooManyResults = CalculationArray.Named("r15").Result("a", Constant(1)).Result("b", Constant(2)).Build(new CalculationLimits(1, 100, 5), NullLogger.Instance);

        RefusalOf(tooManyNodes.WithoutValue()).ShouldBe("LimitExceeded");
        RefusalOf(tooDeep.WithoutValue()).ShouldBe("LimitExceeded");
        RefusalOf(tooManyResults.WithoutValue()).ShouldBe("LimitExceeded");
    }

    [Fact]
    public void LimitsMustBeStatedAndTheListMustNotBeEmpty()
    {
        var noLimits = CalculationArray.Named("r16").Result("a", Constant(1)).Build(new CalculationLimits(0, 0, 0), NullLogger.Instance);
        var noResults = CalculationArray.Named("r17").Build(Limits, NullLogger.Instance);

        RefusalOf(noLimits.WithoutValue()).ShouldBe("ResultListInvalid");
        RefusalOf(noResults.WithoutValue()).ShouldBe("ResultListInvalid");
    }
}
