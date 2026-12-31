using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Connections.MsSql.Validation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests.EndpointBehavior;

[ExcludeFromCodeCoverage]
public sealed class ConnectionEndpointBehaviorTests
{
    private static readonly ILogger Logger = NullLogger.Instance;

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    // ── Bind ─────────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    public void BindReadsTheTypesOwnFieldsAndKeepsItsDefaults()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));

        var bound = behavior.Bind(Json("""{ "host": "files.example.com", "username": "etl" }"""), Logger);

        bound.HasSucceeded(out var boundValue).ShouldBeTrue();
        var sftp = boundValue.ShouldBeOfType<SftpTestConfiguration>();
        sftp.Host.ShouldBe("files.example.com");
        sftp.Username.ShouldBe("etl");
        sftp.Port.ShouldBe(22);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindTreatsNullAsNotSuppliedSoTheDefaultApplies()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));

        var bound = behavior.Bind(Json("""{ "host": "h", "port": null }"""), Logger);

        bound.HasSucceeded(out var boundValue).ShouldBeTrue();
        boundValue.ShouldBeOfType<SftpTestConfiguration>().Port.ShouldBe(22);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindRefusesABodyThatIsNotAnObject()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));

        behavior.Bind(Json("""[ "host" ]"""), Logger).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindRefusesAValueOfTheWrongType()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));

        behavior.Bind(Json("""{ "port": "not a number" }"""), Logger).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindRefusesAConfigurationTypeThatIsNotConcrete()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(IConnectionImplementationConfiguration));

        behavior.Bind(Json("""{ }"""), Logger).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindReadsADeprecatedFieldThroughItsAlias()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));
        behavior.Alias("server", nameof(SftpTestConfiguration.Host));

        var bound = behavior.Bind(Json("""{ "Server": "legacy.example.com" }"""), Logger);

        bound.ShouldHaveSucceeded().ShouldBeOfType<SftpTestConfiguration>().Host.ShouldBe("legacy.example.com");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindPrefersTheTypedFieldOverItsAlias()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));
        behavior.Alias("server", nameof(SftpTestConfiguration.Host));

        var bound = behavior.Bind(Json("""{ "server": "old", "host": "new" }"""), Logger);

        bound.ShouldHaveSucceeded().ShouldBeOfType<SftpTestConfiguration>().Host.ShouldBe("new");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindRunsTheTypesValidationRules()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));
        behavior.Validate((configuration, logger) => string.IsNullOrEmpty(((SftpTestConfiguration)configuration).Host)
            ? Failure.From(Fdw.Services.Connections.Logging.ConnectionEndpointBehaviorLog<ConnectionEndpointBehaviorTests>.ConfigurationRejected(logger.ForOwner<ConnectionEndpointBehaviorTests>(), "Sftp", "host is required"))
            : Result.Succeeded());

        behavior.Bind(Json("""{ "username": "etl" }"""), Logger).IsFailure.ShouldBeTrue();
        behavior.Bind(Json("""{ "host": "h" }"""), Logger).IsSuccess.ShouldBeTrue();
    }

    private static ConnectionEndpointBehavior MsSqlBehaviorWithItsValidator()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(MsSqlConnectionConfiguration));
        behavior.ValidateWith(new MsSqlConnectionConfigurationValidator(), "MsSql");
        return behavior;
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindRefusesAConnectionThatStatesNoMaxSerialInsertAndNamesTheMember()
    {
        var bound = MsSqlBehaviorWithItsValidator().Bind(Json("""{ "server": "db", "database": "Ops" }"""), Logger);

        bound.IsFailure.ShouldBeTrue();
        bound.Messages[^1].Code.ShouldEndWith("-20002");
        bound.CurrentMessage.ShouldNotBeNull().ShouldContain("MaxSerialInsert must be stated and greater than 0");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindAcceptsAConnectionThatStatesMaxSerialInsert()
    {
        var bound = MsSqlBehaviorWithItsValidator().Bind(Json("""{ "server": "db", "database": "Ops", "port": 1433, "defaultSchema": "dbo", "maxSerialInsert": 1000 }"""), Logger);

        bound.HasSucceeded(out var boundValue).ShouldBeTrue();
        boundValue.ShouldBeOfType<MsSqlConnectionConfiguration>().MaxSerialInsert.ShouldBe(1000);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindNamesEveryMemberTheValidatorRefusesInOneAnswer()
    {
        var bound = MsSqlBehaviorWithItsValidator().Bind(
            Json("""{ "server": "db", "database": "Ops", "maxSerialInsert": 0, "commandTimeoutSeconds": 0 }"""), Logger);

        bound.IsFailure.ShouldBeTrue();
        var message = bound.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("MaxSerialInsert");
        message.ShouldContain("CommandTimeoutSeconds");
    }

    // What the caller is shown: the mapper puts a message's client text in the answer, and a message with none leaves the caller
    // the category's generic "The request was invalid" (FDW-3338: the dev walk refused a create and showed no member).
    [Fact]
    [Trait("Priority", "P1")]
    public void TheRefusalOfABoundConfigurationIsAClientMessageNamingTheMember()
    {
        var bound = MsSqlBehaviorWithItsValidator().Bind(Json("""{ "server": "db", "database": "Ops" }"""), Logger);

        bound.IsFailure.ShouldBeTrue();
        bound.Messages.OfType<IClientMessage>().ShouldHaveSingleItem().ClientText.ShouldContain("MaxSerialInsert");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void TheRefusalOfAMergedConfigurationIsAClientMessageNamingTheMember()
    {
        var stored = new MsSqlConnectionConfiguration { Server = "db", Database = "Ops", MaxSerialInsert = 1000 };

        var merged = MsSqlBehaviorWithItsValidator().Merge(Json("""{ "commandTimeoutSeconds": 0 }"""), stored, Logger);

        merged.IsFailure.ShouldBeTrue();
        merged.Messages.OfType<IClientMessage>().ShouldHaveSingleItem().ClientText.ShouldContain("CommandTimeoutSeconds");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AConnectionWithNoAdditionalPropertiesIsRefusedNamingTheMemberNotReadAsOneWithNoValues()
    {
        // FDW-3454: the provider read a missing dictionary as an empty one; the type's validator now refuses it where the connection is saved.
        var stored = new MsSqlConnectionConfiguration { Server = "db", Database = "Ops", MaxSerialInsert = 1000, AdditionalProperties = null! };

        var validated = new MsSqlConnectionConfigurationValidator().Validate(stored);
        var merged = MsSqlBehaviorWithItsValidator().Merge(Json("""{ "port": 1434 }"""), stored, Logger);

        validated.IsValid.ShouldBeFalse();
        validated.Errors.ShouldContain(error => error.ErrorMessage.Contains("AdditionalProperties must be stated", StringComparison.Ordinal));
        merged.IsFailure.ShouldBeTrue();
        merged.CurrentMessage.ShouldNotBeNull().ShouldContain("AdditionalProperties");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void MergeRefusesAChangeThatLeavesTheConfigurationBrokenAndKeepsAValidOne()
    {
        var behavior = MsSqlBehaviorWithItsValidator();
        var stored = new MsSqlConnectionConfiguration { Server = "db", Database = "Ops", Port = 1433, DefaultSchema = "dbo", MaxSerialInsert = 1000, CommandTimeoutSeconds = 30 };

        var refused = behavior.Merge(Json("""{ "commandTimeoutSeconds": 0 }"""), stored, Logger);
        var accepted = behavior.Merge(Json("""{ "commandTimeoutSeconds": 60 }"""), stored, Logger);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("CommandTimeoutSeconds");
        accepted.HasSucceeded(out var acceptedValue).ShouldBeTrue();
        acceptedValue.ShouldBeOfType<MsSqlConnectionConfiguration>().CommandTimeoutSeconds.ShouldBe(60);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void MergeRefusesAStoredConfigurationThatNeverStatedMaxSerialInsert()
    {
        var behavior = MsSqlBehaviorWithItsValidator();
        var stored = new MsSqlConnectionConfiguration { Server = "db", Database = "Ops" };

        var merged = behavior.Merge(Json("""{ "port": 1434 }"""), stored, Logger);

        merged.IsFailure.ShouldBeTrue();
        merged.CurrentMessage.ShouldNotBeNull().ShouldContain("MaxSerialInsert");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void BindReadsMsSqlWithCaseInsensitiveAuthenticationProperties()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(MsSqlConnectionConfiguration));

        var bound = behavior.Bind(
            Json("""{ "server": "db", "port": 1433, "database": "Ops", "encrypt": true, "trustServerCertificate": false, "authenticationType": "SqlAuth", "additionalProperties": { "username": "sa" } }"""),
            Logger);

        var msSql = bound.ShouldHaveSucceeded().ShouldBeOfType<MsSqlConnectionConfiguration>();
        msSql.Server.ShouldBe("db");
        msSql.Port.ShouldBe(1433);
        msSql.Encrypt.ShouldBeTrue();
        msSql.TrustServerCertificate.ShouldBeFalse();
        msSql.AdditionalProperties["USERNAME"].ShouldBe("sa");
    }

    // ── Merge ────────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    public void MergeReplacesTheMembersSentAndKeepsTheRest()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(AzureBlobTestConfiguration));
        var stored = new AzureBlobTestConfiguration { Id = Guid.NewGuid(), Name = "blob", AccountName = "acct", ContainerName = "raw" };

        var merged = behavior.Merge(Json("""{ "containerName": "curated" }"""), stored, Logger);

        var blob = merged.ShouldHaveSucceeded().ShouldBeOfType<AzureBlobTestConfiguration>();
        blob.ContainerName.ShouldBe("curated");
        blob.AccountName.ShouldBe("acct");
        blob.Id.ShouldBe(stored.Id);
        blob.Name.ShouldBe("blob");
        stored.ContainerName.ShouldBe("raw");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void MergeMergesADictionaryEntryByEntry()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(AzureBlobTestConfiguration));
        var stored = new AzureBlobTestConfiguration();
        stored.Metadata["owner"] = "data-team";
        stored.Metadata["User-Agent"] = "fdw";

        var merged = behavior.Merge(Json("""{ "metadata": { "user-agent": "fdw/2" } }"""), stored, Logger);

        var metadata = merged.ShouldHaveSucceeded().ShouldBeOfType<AzureBlobTestConfiguration>().Metadata;
        metadata["owner"].ShouldBe("data-team");
        metadata["User-Agent"].ShouldBe("fdw/2");
        metadata.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void MergeKeepsAStoredSecretWhenTheMaskIsSentBack()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));
        var stored = new SftpTestConfiguration { Host = "h", SecretKeyName = "sftp-key" };

        var merged = behavior.Merge(
            Json($$"""{ "secretKeyName": "{{ConnectionSecretMask.Value}}", "port": 2222 }"""), stored, Logger);

        var sftp = merged.ShouldHaveSucceeded().ShouldBeOfType<SftpTestConfiguration>();
        sftp.SecretKeyName.ShouldBe("sftp-key");
        sftp.Port.ShouldBe(2222);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void MergeKeepsAStoredDictionaryEntryWhenTheMaskIsSentBack()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(MsSqlConnectionConfiguration));
        var stored = new MsSqlConnectionConfiguration { MaxSerialInsert = 1000, Server = "db", AuthenticationType = "SqlAuth" };
        stored.AdditionalProperties["Username"] = "sa";
        stored.AdditionalProperties["SecretKeyName"] = "db-password";

        var merged = behavior.Merge(
            Json($$"""{ "additionalProperties": { "SecretKeyName": "{{ConnectionSecretMask.Value}}", "Username": "etl" } }"""), stored, Logger);

        var msSql = merged.ShouldHaveSucceeded().ShouldBeOfType<MsSqlConnectionConfiguration>();
        msSql.AdditionalProperties["SecretKeyName"].ShouldBe("db-password");
        msSql.AdditionalProperties["Username"].ShouldBe("etl");
        msSql.Server.ShouldBe("db");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void MergeReadsADeprecatedFieldThroughItsAlias()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(MsSqlConnectionConfiguration));
        behavior.Alias("authentication", nameof(MsSqlConnectionConfiguration.AdditionalProperties));
        var stored = new MsSqlConnectionConfiguration();
        stored.AdditionalProperties["Username"] = "sa";

        var merged = behavior.Merge(Json("""{ "authentication": { "Domain": "CORP" } }"""), stored, Logger);

        var entries = merged.ShouldHaveSucceeded().ShouldBeOfType<MsSqlConnectionConfiguration>().AdditionalProperties;
        entries["Username"].ShouldBe("sa");
        entries["Domain"].ShouldBe("CORP");
    }

    // ── Project ──────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P0")]
    public void ProjectShowsOnlyTheTypesOwnSettingsWithSecretsMasked()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));
        var sftp = new SftpTestConfiguration
        {
            Name = "partner", HealthCheckEnabled = true, Host = "h", Username = "etl", SecretManagerName = "Vault", SecretKeyName = "sftp-key",
        };

        var shown = behavior.Project(sftp, Logger).ShouldHaveSucceeded()!.AsObject();

        shown["host"]!.GetValue<string>().ShouldBe("h");
        shown["secretKeyName"]!.GetValue<string>().ShouldBe(ConnectionSecretMask.Value);
        shown["secretManagerName"]!.GetValue<string>().ShouldBe("Vault");
        shown.ContainsKey("name").ShouldBeFalse();
        shown.ContainsKey("healthCheckEnabled").ShouldBeFalse();
        shown.ContainsKey("id").ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ProjectMasksEveryDictionaryEntryUnlessTheTypeSaysOtherwise()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(AzureBlobTestConfiguration));
        var blob = new AzureBlobTestConfiguration { ConnectionStringSecretName = "blob-conn" };
        blob.Metadata["owner"] = "data-team";
        blob.Metadata["empty"] = null;

        var shown = behavior.Project(blob, Logger).ShouldHaveSucceeded()!.AsObject();

        shown["metadata"]!["owner"]!.GetValue<string>().ShouldBe(ConnectionSecretMask.Value);
        shown["metadata"]!["empty"].ShouldBeNull();
        shown["connectionStringSecretName"]!.GetValue<string>().ShouldBe(ConnectionSecretMask.Value);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ProjectUsesTheTypesOwnMaskForADictionary()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(MsSqlConnectionConfiguration));
        behavior.MaskEntries(nameof(MsSqlConnectionConfiguration.AdditionalProperties), (_, entries) =>
            entries.ToDictionary(
                entry => entry.Key,
                entry => string.Equals(entry.Key, "SecretKeyName", StringComparison.OrdinalIgnoreCase) ? ConnectionSecretMask.Value : entry.Value,
                StringComparer.OrdinalIgnoreCase));
        var msSql = new MsSqlConnectionConfiguration { MaxSerialInsert = 1000, Server = "db", AuthenticationType = "SqlAuth" };
        msSql.AdditionalProperties["Username"] = "sa";
        msSql.AdditionalProperties["SecretKeyName"] = "db-password";

        var shown = behavior.Project(msSql, Logger).ShouldHaveSucceeded()!.AsObject();

        shown["server"]!.GetValue<string>().ShouldBe("db");
        shown["additionalProperties"]!["Username"]!.GetValue<string>().ShouldBe("sa");
        shown["additionalProperties"]!["SecretKeyName"]!.GetValue<string>().ShouldBe(ConnectionSecretMask.Value);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ProjectThenMergeRoundTripsWithoutLosingSecrets()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(SftpTestConfiguration));
        var stored = new SftpTestConfiguration { Host = "h", Port = 22, SecretKeyName = "sftp-key" };

        var shown = behavior.Project(stored, Logger).ShouldHaveSucceeded()!;
        var merged = behavior.Merge(Json(shown.ToJsonString()), stored, Logger);

        var sftp = merged.ShouldHaveSucceeded().ShouldBeOfType<SftpTestConfiguration>();
        sftp.SecretKeyName.ShouldBe("sftp-key");
        sftp.Host.ShouldBe("h");
    }
}
