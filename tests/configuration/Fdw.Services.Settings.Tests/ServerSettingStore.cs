using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;
using Moq;

namespace Fdw.Services.Settings.Tests;

/// <summary>What the server settings hold of the join setting, as the policy of a test reads them (FDW-8053).</summary>
internal static class ServerSettingStore
{
    /// <summary>A provider that holds no record of the setting.</summary>
    /// <returns>The provider.</returns>
    public static Mock<IServerSettingConfigurationProvider> Empty()
    {
        var settings = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        settings.Setup(s => s.Get(AskingForTheSetting(), It.IsAny<CancellationToken>())).ReturnsAsync(Records());
        return settings;
    }

    /// <summary>A provider that holds the setting's record, with this member row or none.</summary>
    /// <param name="row">The member row, or null for a record whose row is missing.</param>
    /// <returns>The provider.</returns>
    public static Mock<IServerSettingConfigurationProvider> Holding(ServerSettingImplementationConfiguration? row)
    {
        var settings = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        settings.Setup(s => s.Get(AskingForTheSetting(), It.IsAny<CancellationToken>())).ReturnsAsync(Records(Record()));
        settings.Setup(s => s.Get(SettingDefinitions.InMemoryJoinIgnoresCase, It.IsAny<CancellationToken>()))
            .ReturnsAsync((row is null ? Result<IServerSettingImplementationConfiguration>.NoValue() : Result<IServerSettingImplementationConfiguration>.Succeeded(row)));
        return settings;
    }

    /// <summary>A provider whose store does not answer.</summary>
    /// <returns>The provider.</returns>
    public static Mock<IServerSettingConfigurationProvider> Unreadable()
    {
        var settings = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        settings.Setup(s => s.Get(AskingForTheSetting(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(Refusal()));
        return settings;
    }

    /// <summary>Makes a mock answer the read of several settings together: the rows of the names asked for.</summary>
    /// <param name="settings">The mock.</param>
    /// <param name="rows">Every row the server holds, or the failure of the read.</param>
    public static void AnswersTogether(
        this Mock<IServerSettingConfigurationProvider> settings, Func<Result<IReadOnlyList<IServerSettingImplementationConfiguration>>> rows) =>
        settings.Setup(s => s.Get(It.IsAny<DomainQuery>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, int _, ConfigurationReadOptions _, CancellationToken _) =>
            {
                var held = rows();
                if (!held.HasSucceeded(out var all) || all is null)
                    return held.PassUp<ConfigurationPage<IServerSettingImplementationConfiguration>>();

                var asked = ((FilterCondition)query.Filter!.Root!).Value;
                var names = (asked is IEnumerable<object?> many ? many : [asked]).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
                IServerSettingImplementationConfiguration[] found = [.. all.Where(row => names.Contains(row.Name))];
                return Result<ConfigurationPage<IServerSettingImplementationConfiguration>>.Succeeded(
                    new ConfigurationPage<IServerSettingImplementationConfiguration>(0, int.MaxValue, false, _ => found.ToAsyncEnumerable()));
            });

    /// <summary>The setting's member row.</summary>
    /// <param name="value">The value it states.</param>
    /// <param name="active">Whether the row is active.</param>
    /// <returns>The row.</returns>
    public static ServerSettingImplementationConfiguration Row(string value, bool active = true) => new()
    {
        Name = SettingDefinitions.InMemoryJoinIgnoresCase,
        DataType = "Boolean",
        SettingValue = value,
        IsActive = active,
    };

    /// <summary>The domain record of the setting.</summary>
    /// <returns>The record.</returns>
    public static DomainConfiguration Record() => new() { Name = SettingDefinitions.InMemoryJoinIgnoresCase };

    /// <summary>A page of these domain records.</summary>
    /// <param name="records">The records.</param>
    /// <returns>The successful read of the page.</returns>
    public static Result<ConfigurationPage<DomainConfiguration>> Records(params DomainConfiguration[] records) =>
        Result<ConfigurationPage<DomainConfiguration>>.Succeeded(new ConfigurationPage<DomainConfiguration>(0, 1, false, _ => records.ToAsyncEnumerable()));

    /// <summary>The refusal a store that does not answer gives.</summary>
    /// <returns>The message.</returns>
    public static GenericMessage Refusal() => new("the store did not answer");

    /// <summary>Matches the domain query that asks for this setting and no other.</summary>
    /// <returns>The matcher.</returns>
    public static DomainQuery AskingForTheSetting() => Match.Create<DomainQuery>(query => AsksForTheSetting(query));

    /// <summary>Matches the domain query that asks for the record of this name and no other (FDW-8119).</summary>
    /// <param name="name">The record's name.</param>
    /// <returns>The matcher.</returns>
    public static DomainQuery AskingFor(string name) => Match.Create<DomainQuery>(query =>
        query.Filter?.Root is FilterCondition condition
        && string.Equals(condition.PropertyName, "Name", StringComparison.Ordinal)
        && string.Equals(condition.Value as string, name, StringComparison.Ordinal));

    private static bool AsksForTheSetting(DomainQuery query) =>
        query.Filter?.Root is FilterCondition condition
        && string.Equals(condition.PropertyName, "Name", StringComparison.Ordinal)
        && string.Equals(condition.Value as string, SettingDefinitions.InMemoryJoinIgnoresCase, StringComparison.Ordinal);
}
