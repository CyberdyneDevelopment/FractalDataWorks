using System;
using System.Linq;
using System.Reflection;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6060: a cancelled result is neither a success nor a failure. The status says so (<c>IsFailure</c> is on the status now), and a status
/// option an outside package built with the constructor that has no <c>isFailure</c> still reports <c>IsFailure</c> correctly.
/// </summary>
public sealed class CancelledStatusTests
{
    /// <summary>
    /// An outside package's status, built the way it was built before IsFailure existed. It can be a success kind or a failure kind and nothing
    /// else: the constructor that states IsFailure apart from IsSuccess is private protected and reaches only the results package (InternalsVisibleTo), so an outside option cannot make
    /// a third state. That is a compile-time fact here; the reflection test below pins it.
    /// </summary>
    private sealed class OutsideStatus : ResultStatusBase
    {
        public OutsideStatus(bool isSuccess)
            : base(90, "Outside", isSuccess, requiresAttention: true)
        {
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCancelledStatusIsId5AndIsNeitherASuccessNorAFailureAndNeedsNoAttention()
    {
        var status = ResultStatuses.ByName("Cancelled");

        status.Id.ShouldBe(5);
        status.IsSuccess.ShouldBeFalse();
        status.IsFailure.ShouldBeFalse();
        status.RequiresAttention.ShouldBeFalse();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    [InlineData("Success", false)]
    [InlineData("SuccessWithWarnings", false)]
    [InlineData("SuccessAfterRetry", false)]
    [InlineData("PartialSuccess", false)]
    [InlineData("Failure", true)]
    [InlineData("Cancelled", false)]
    public void EveryStatusSaysWhetherItIsAFailure(string name, bool isFailure)
    {
        ResultStatuses.ByName(name).IsFailure.ShouldBe(isFailure);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheNotFoundStatusIsAFailure()
    {
        ResultStatuses.NotFound.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AnOutsideStatusBuiltWithTheOldConstructorIsAFailureWhenItIsNotASuccess()
    {
        var failing = new OutsideStatus(isSuccess: false);
        var succeeding = new OutsideStatus(isSuccess: true);

        failing.IsFailure.ShouldBeTrue();
        succeeding.IsFailure.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheConstructorThatStatesIsFailureIsNotReachableFromAnotherAssembly()
    {
        var constructors = typeof(ResultStatusBase).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        var stating = constructors.Single(constructor => constructor.GetParameters().Length == 5);
        stating.IsFamilyAndAssembly.ShouldBeTrue("the constructor with isFailure is private protected, so only a derived type in the results package can state a third state");
        stating.IsAssembly.ShouldBeFalse();
        stating.IsPublic.ShouldBeFalse();
        stating.IsFamily.ShouldBeFalse();
        stating.IsFamilyOrAssembly.ShouldBeFalse();

        constructors.Where(constructor => constructor.GetParameters().Length == 4)
            .ShouldHaveSingleItem()
            .IsFamily.ShouldBeTrue("the four-argument constructor an outside option calls stays protected");
    }
}
