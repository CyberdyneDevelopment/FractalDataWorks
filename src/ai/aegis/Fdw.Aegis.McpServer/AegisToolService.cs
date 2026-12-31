using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Aegis;
using Fdw.Aegis.Abstractions;
using Fdw.Aegis.Configuration;
using Fdw.Aegis.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Server;

namespace Fdw.Aegis.McpServer;

/// <summary>
/// Exposes the Aegis Gateway's Phase 1 approval + injection pipeline as three MCP tools:
/// <c>list_connections</c>, <c>describe_action</c>, <c>request_action</c>.
/// </summary>
/// <remarks>
/// <para>
/// Non-exposure by construction: no tool method here ever holds, logs, or returns a resolved
/// secret. <see cref="AegisInjector"/> keeps the plaintext <c>SecretValue</c> inside its own
/// <see langword="using"/> block; the only thing that crosses back out to this service (and from
/// here, to Claude) is the sanitized <see cref="Fdw.Aegis.AegisInjectionOutcome"/>.
/// </para>
/// <para>
/// <see cref="ModelContextProtocol"/>'s <c>WithTools&lt;T&gt;()</c> activates a fresh instance of
/// this type per tool call from the current request's DI scope (via
/// <c>ActivatorUtilities.CreateInstance</c>) — this class holds no mutable instance state itself.
/// </para>
/// </remarks>
[McpServerToolType]
public sealed class AegisToolService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IAegisCommandConfigurationProvider _commands;
    private readonly IApprovalPolicyEvaluator _evaluator;
    private readonly AegisInjector _injector;
    private readonly ILogger<AegisToolService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AegisToolService"/> class.
    /// </summary>
    public AegisToolService(
        IAegisCommandConfigurationProvider commands,
        IApprovalPolicyEvaluator evaluator,
        AegisInjector injector,
        ILogger<AegisToolService>? logger = null)
    {
        _commands = commands;
        _evaluator = evaluator;
        _injector = injector;
        _logger = logger ?? NullLogger<AegisToolService>.Instance;
    }

    [McpServerTool(Name = "list_connections")]
    [Description("List the Aegis commands declared for this host: name, target connection, and approval policy kind. Never includes secret references.")]
    public async Task<string> ListConnections(CancellationToken cancellationToken = default)
    {
        AegisLog<AegisToolService>.ToolInvoked(_logger, "list_connections");

        return Answer(await _commands.Get(cancellationToken).ConfigureAwait(false), "list_connections", commands =>
        {
            var payload = commands.Select(c => new
            {
                name = c.Name,
                connectionName = c.ConnectionName,
                policy = c.Implementation,
            }).ToArray();

            AegisLog<AegisToolService>.ConnectionsListed(_logger, payload.Length);

            return JsonSerializer.Serialize(payload, JsonOptions);
        });
    }

    [McpServerTool(Name = "describe_action")]
    [Description("Describe the declared parameter allow-list for one Aegis command. Never emits the secret manager or key name.")]
    public async Task<string> DescribeAction(
        [Description("The declared command name (see list_connections).")] string commandName,
        CancellationToken cancellationToken = default)
    {
        AegisLog<AegisToolService>.ToolInvoked(_logger, "describe_action");

        return Answer(await _commands.Get(cancellationToken).ConfigureAwait(false), "describe_action", commands =>
        {
            var command = commands.FirstOrDefault(c => string.Equals(c.Name, commandName, StringComparison.Ordinal));
            if (command is null)
                return Error($"Command '{commandName}' is not declared. Use list_connections to discover available commands.");

            var (allowList, _, _) = ExtractPolicyDetails(command);

            AegisLog<AegisToolService>.ActionDescribed(_logger, command.Name, allowList.Count);

            var payload = new
            {
                name = command.Name,
                connectionName = command.ConnectionName,
                policy = command.Implementation,
                secretRequired = true,
                parameters = allowList.Select(p => new
                {
                    name = p.ParameterName,
                    permittedValues = p.PermittedValues.Select(v => v.Value).ToArray(),
                    required = p.Required,
                }).ToArray(),
            };

            return JsonSerializer.Serialize(payload, JsonOptions);
        });
    }

    [McpServerTool(Name = "request_action")]
    [Description("Request approval and brokered execution of a declared Aegis command. Never returns the resolved secret.")]
    public async Task<string> RequestAction(
        [Description("The declared connection name (see list_connections).")] string connectionName,
        [Description("The declared command name (see list_connections).")] string commandName,
        [Description("JSON object of submitted parameters. Pass '{}' for commands with no parameters.")] string parametersJson,
        CancellationToken cancellationToken = default)
    {
        AegisLog<AegisToolService>.ToolInvoked(_logger, "request_action");

        var (submitted, parseError) = ParseParameters(parametersJson);
        if (submitted is null)
            return Error(parseError);

        return Answer(
            await Request(connectionName, commandName, submitted, cancellationToken).ConfigureAwait(false), "request_action", static answer => answer);
    }

    // The answer of a request that was approved and run, or denied; or the failure that stopped it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string>> Request(
        string connectionName, string commandName, Dictionary<string, object?> submitted, CancellationToken cancellationToken)
    {
        var declared = await _commands.Get(cancellationToken).ConfigureAwait(false);
        if (!declared.HasSucceeded(out var declaredValue))
            return declared.PassUp<string>();

        var command = declaredValue!.FirstOrDefault(c =>
            string.Equals(c.ConnectionName, connectionName, StringComparison.Ordinal)
            && string.Equals(c.Name, commandName, StringComparison.Ordinal));
        if (command is null)
        {
            return Failure.From(AegisLog<AegisToolService>.ConnectionNotDeclared(_logger, connectionName, commandName));
        }

        var (allowList, secretManagerName, secretKeyName) = ExtractPolicyDetails(command);
        var invalidParameter = FindInvalidParameter(submitted, allowList);
        if (invalidParameter is not null)
        {
            return Failure.From(AegisLog<AegisToolService>.ParameterNotInAllowList(_logger, invalidParameter, commandName));
        }

        AegisLog<AegisToolService>.ParametersValidated(_logger, commandName, submitted.Count);

        var request = new ApprovalRequest
        {
            CorrelationId = Guid.NewGuid(),
            ConnectionName = connectionName,
            CommandName = commandName,
            Parameters = submitted,
            SecretManagerName = secretManagerName,
            SecretKeyName = secretKeyName,
            RequestedAt = DateTimeOffset.UtcNow,
        };

        AegisLog<AegisToolService>.ActionRequested(_logger, connectionName, commandName, request.CorrelationId);

        var verdictResult = await _evaluator.Evaluate(request, cancellationToken).ConfigureAwait(false);
        if (!verdictResult.HasSucceeded(out var verdict))
        {
            return verdictResult.PassUp<string>();
        }

        if (verdict is null)
        {
            return Failure.From(AegisLog<AegisToolService>.ActionDenied(_logger, commandName, "the approval evaluation gave no verdict"));
        }

        AegisLog<AegisToolService>.VerdictReached(_logger, verdict.Disposition.Name, commandName, request.CorrelationId);

        if (!verdict.Disposition.AllowsInjection)
        {
            var denyPayload = new
            {
                success = false,
                disposition = verdict.Disposition.Name,
                reason = verdict.Reason,
            };
            return Result<string>.Succeeded(JsonSerializer.Serialize(denyPayload, JsonOptions));
        }

        AegisLog<AegisToolService>.InjectionStarting(_logger, commandName, request.CorrelationId);

        var injectionResult = await _injector.Execute(request, cancellationToken).ConfigureAwait(false);
        if (!injectionResult.HasSucceeded(out var injection))
        {
            return injectionResult.PassUp<string>();
        }

        if (injection is null)
        {
            return Failure.From(AegisLog<AegisToolService>.InjectionFailed(_logger, commandName, "the injection gave no outcome"));
        }

        AegisLog<AegisToolService>.InjectionSucceeded(_logger, commandName, injection.CorrelationId);

        var successPayload = new
        {
            success = true,
            correlationId = injection.CorrelationId,
            @ref = injection.Reference,
        };

        return Result<string>.Succeeded(JsonSerializer.Serialize(successPayload, JsonOptions));
    }

    /// <summary>
    /// Parses the raw parametersJson from the MCP boundary into a parameter dictionary.
    /// </summary>
    /// <returns>
    /// The parsed parameters, or null with a caller-returnable reason when the input is not a usable
    /// JSON object.
    /// </returns>
    private static (Dictionary<string, object?>? Parameters, string Error) ParseParameters(string parametersJson)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, object?>>(
                string.IsNullOrWhiteSpace(parametersJson) ? "{}" : parametersJson, JsonOptions);
            return parsed is null
                ? (null, "parametersJson must be a JSON object.")
                : (parsed, string.Empty);
        }
        catch (JsonException ex)
        {
            return (null, $"Invalid parametersJson: {ex.Message}");
        }
    }

    private static (IReadOnlyList<ParameterAllowEntryConfiguration> AllowList, string SecretManagerName, string SecretKeyName) ExtractPolicyDetails(
        IApprovalPolicyConfiguration command) => command switch
        {
            PreApprovedCommandConfiguration pre => (pre.ParameterAllowList.ToList(), pre.SecretManagerName, pre.SecretKeyName),
            _ => (Array.Empty<ParameterAllowEntryConfiguration>(), command.SecretManagerName, command.SecretKeyName),
        };

    private static string? FindInvalidParameter(
        Dictionary<string, object?> submitted,
        IReadOnlyList<ParameterAllowEntryConfiguration> allowList)
    {
        foreach (var kvp in submitted)
        {
            var entry = allowList.FirstOrDefault(e => string.Equals(e.ParameterName, kvp.Key, StringComparison.Ordinal));

            if (entry is null || kvp.Value is null)
                return kvp.Key;

            if (kvp.Value.ToString() is not { } value
                || !entry.PermittedValues.Any(v => string.Equals(v.Value, value, StringComparison.Ordinal)))
                return kvp.Key;
        }

        foreach (var entry in allowList)
        {
            if (entry.Required && !submitted.ContainsKey(entry.ParameterName))
                return entry.ParameterName;
        }

        return null;
    }

    // A tool answers text, so the reason of a failure goes to the agent in that text.
    private string Answer<T>(Result<T> result, string toolName, Func<T, string> describe)
        where T : class
    {
        if (!result.HasSucceeded(out var value))
            return Error(result.CurrentMessage ?? string.Empty);

        return value is null
            ? Error(AegisLog<AegisToolService>.CommandsNotRead(_logger, toolName).Message)
            : describe(value);
    }

    private static string Error(string message) =>
        JsonSerializer.Serialize(new { success = false, error = message }, JsonOptions);
}
