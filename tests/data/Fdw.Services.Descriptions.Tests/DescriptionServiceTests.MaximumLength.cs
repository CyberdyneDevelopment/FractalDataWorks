using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Descriptions.Tests;

// The one limit on a description's length (FDW-8303): a stated setting, else what the service type declares; 0 is no limit; a bad value refuses every save.
public sealed partial class DescriptionServiceTests
{
    private static DescriptionKey Limited => new("DataSet", DescriptionTextSubType.OptionName, Thing, "en-US");

    private static ITypeOption Declaring(object? maximum)
    {
        var declared = new Dictionary<string, object>(StringComparer.Ordinal);
        if (maximum is not null)
            declared[SettingDefinitions.DescriptionMaximumLength] = maximum;

        var option = new Mock<ITypeOption>();
        option.As<IDeclaresDefaults>().SetupGet(d => d.DeclaredDefaults).Returns(declared);
        return option.Object;
    }

    private Task<IGenericResult> SaveOf(int length, IEffectiveSettingsProvider? settings = null, ITypeOption? declaring = null)
        => Service(settings: settings, declaring: declaring)
            .Save(Limited, "Orders", null, new string('a', length), TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheShippedLimitIsNoneSoADescriptionOfManyPartsIsSaved()
    {
        var saved = await SaveOf(20_000);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        _saved.Count.ShouldBe(5);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATextAsLongAsTheStatedLimitIsSaved()
    {
        var saved = await SaveOf(10, new StatedLimit("10"));

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("10", null)]
    [InlineData(null, 10)]
    [InlineData("10", 100)]
    public async Task ATextOverTheLimitInForceIsRefusedAndNothingIsWritten(string? stated, int? declared)
    {
        var saved = await SaveOf(11, new StatedLimit(stated), declared is { } own ? Declaring(own) : null);

        saved.Code!.Name.ShouldBe("DescriptionTextTooLong");
        _saved.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStatedZeroLiftsADeclaredLimit()
    {
        var saved = await SaveOf(11, new StatedLimit("0"), Declaring(10));

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("-1", 0)]
    [InlineData("ten", 0)]
    [InlineData("", 0)]
    [InlineData(null, -1)]
    [InlineData(null, "ten")]
    [InlineData(null, null)]
    public async Task ALimitThatIsNoWholeNumberOfZeroOrMoreOrIsNeitherStatedNorDeclaredRefusesTheSave(string? stated, object? declared)
    {
        var saved = await SaveOf(1, new StatedLimit(stated), Declaring(declared));

        saved.Code!.Name.ShouldBe("DescriptionMaximumLengthInvalid");
        _saved.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOwnedTextThatDidNotChangeIsNotJudgedAgainUnderALowerLimit()
    {
        var service = Service(settings: new StatedLimit("3"));
        _held = [Held(FieldA, "PlayerId", "The player's key")];

        var described = await service.DescribeOwned(
            "DataContainerField", DescriptionTextSubType.OptionName, StoreOwner,
            [new OwnedDescription(FieldA, "PlayerId", "The player's key")], null!, TestContext.Current.CancellationToken);

        described.IsSuccess.ShouldBeTrue(described.CurrentMessage);
        _saved.ShouldBeEmpty();
    }

    // A server that writes today's descriptions in en-US and states this length limit; null states none.
    private sealed class StatedLimit(string? maximum) : IEffectiveSettingsProvider
    {
        public Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)
            => Task.FromResult(Read<T>(settingName, tenantId, roleName));

        public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
        {
            var held = settingName == SettingDefinitions.DescriptionMaximumLength ? maximum : "en-US";
            return GenericResult<StatedSetting<T>>.Success(held is null ? StatedSetting<T>.Nothing : StatedSetting<T>.Of((T)(object)held));
        }
    }
}
