using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Abstractions.Tests;

/// <summary>
/// FDW-8981: a limit a type declares may be zero, meaning no limit (FDW-8303 states its limits the same way). A value the host states at <c>{section}:{field}</c> wins;
/// with none, the host's override applies, else the declared default (an int or a long); text that is not a whole number, or one below zero, refuses and names the
/// key. A count (<see cref="DeclaredSetting.ConfiguredCount"/>) still refuses zero. Each test uses its own option type, because overrides are held per type for the process.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "CoreFramework")]
public sealed class DeclaredSettingConfiguredLimitTests
{
    private const string Section = "Stub:Default";
    private const string Field = "MaxBytes";

    private abstract class LimitTypeStub : ITypeOption, IDeclaresDefaults
    {
        public string Name => GetType().Name;

        public string Category => GetType().Name;

        public virtual IReadOnlyDictionary<string, object> DeclaredDefaults { get; } =
            new Dictionary<string, object>(StringComparer.Ordinal) { [Field] = 0L };
    }

    private sealed class NoLimitType : LimitTypeStub
    {
    }

    private sealed class WholeNumberType : LimitTypeStub
    {
        public override IReadOnlyDictionary<string, object> DeclaredDefaults { get; } =
            new Dictionary<string, object>(StringComparer.Ordinal) { [Field] = 250 };
    }

    private sealed class NegativeType : LimitTypeStub
    {
        public override IReadOnlyDictionary<string, object> DeclaredDefaults { get; } =
            new Dictionary<string, object>(StringComparer.Ordinal) { [Field] = -1L };
    }

    private sealed class NotANumberType : LimitTypeStub
    {
        public override IReadOnlyDictionary<string, object> DeclaredDefaults { get; } =
            new Dictionary<string, object>(StringComparer.Ordinal) { [Field] = "lots" };
    }

    private sealed class OverriddenType : LimitTypeStub
    {
    }

    private sealed class DeclaresNothingType : LimitTypeStub
    {
        public override IReadOnlyDictionary<string, object> DeclaredDefaults { get; } =
            new Dictionary<string, object>(StringComparer.Ordinal);
    }

    private static HostApplicationBuilder Builder(string? stated)
    {
        var builder = Host.CreateApplicationBuilder();
        if (stated is not null)
            builder.Configuration[$"{Section}:{Field}"] = stated;

        return builder;
    }

    [Fact]
    public void ADeclaredZeroIsNoLimit()
    {
        var resolved = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder(null), Section, new NoLimitType(), Field, null);

        resolved.IsSuccess.ShouldBeTrue(resolved.CurrentMessage);
        resolved.ShouldHaveSucceeded().ShouldBe(0L);
    }

    [Fact]
    public void ADeclaredWholeNumberIsTheLimit()
    {
        var resolved = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder(null), Section, new WholeNumberType(), Field, null);

        resolved.IsSuccess.ShouldBeTrue(resolved.CurrentMessage);
        resolved.ShouldHaveSucceeded().ShouldBe(250L);
    }

    [Fact]
    public void AValueTheHostStatesWinsAndZeroIsAccepted()
    {
        var stated = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder("5000000000"), Section, new NoLimitType(), Field, null);
        var zero = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder("0"), Section, new WholeNumberType(), Field, null);

        stated.ShouldHaveSucceeded().ShouldBe(5_000_000_000L);
        zero.IsSuccess.ShouldBeTrue(zero.CurrentMessage);
        zero.ShouldHaveSucceeded().ShouldBe(0L);
    }

    [Fact]
    public void TheHostsOverrideAppliesWhenItsConfigurationStatesNone()
    {
        ServiceTypeDefaults.Override(new OverriddenType(), Field, 40);

        var resolved = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder(null), Section, new OverriddenType(), Field, null);

        resolved.IsSuccess.ShouldBeTrue(resolved.CurrentMessage);
        resolved.ShouldHaveSucceeded().ShouldBe(40L);
    }

    [Theory]
    [InlineData("lots", "ABSTRACTIONS3-61051")]
    [InlineData("1.5", "ABSTRACTIONS3-61051")]
    [InlineData("-3", "ABSTRACTIONS3-61050")]
    public void AStatedValueThatIsNotAWholeNumberOfAtLeastZeroIsRefusedNamingTheKey(string stated, string code)
    {
        var resolved = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder(stated), Section, new NoLimitType(), Field, null);

        resolved.IsSuccess.ShouldBeFalse();
        resolved.Messages.ShouldContain(m => m.Code == code);
        resolved.CurrentMessage!.ShouldContain($"{Section}:{Field}");
    }

    [Fact]
    public void ADeclaredLimitBelowZeroIsRefused()
    {
        var resolved = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder(null), Section, new NegativeType(), Field, null);

        resolved.IsSuccess.ShouldBeFalse();
        resolved.Messages.ShouldContain(m => m.Code == "ABSTRACTIONS3-61049");
    }

    [Theory]
    [InlineData(typeof(DeclaresNothingType))]
    [InlineData(typeof(NotANumberType))]
    public void ALimitThatIsNotDeclaredAsAWholeNumberIsRefusedNamingTheField(Type option)
    {
        var resolved = DeclaredSetting.ConfiguredLimit<DeclaredSettingConfiguredLimitTests>(Builder(null), Section, (ITypeOption)Activator.CreateInstance(option, true)!, Field, null);

        resolved.IsSuccess.ShouldBeFalse();
        resolved.Messages.ShouldContain(m => m.Code == "ABSTRACTIONS3-61033");
        resolved.CurrentMessage!.ShouldContain(Field);
    }

    [Fact]
    public void ACountStillRefusesZero()
    {
        var resolved = DeclaredSetting.ConfiguredCount<DeclaredSettingConfiguredLimitTests>(Builder("0"), Section, new NoLimitType(), Field, null);

        resolved.IsSuccess.ShouldBeFalse();
        resolved.Messages.ShouldContain(m => m.Code == "ABSTRACTIONS3-61036");
    }
}
