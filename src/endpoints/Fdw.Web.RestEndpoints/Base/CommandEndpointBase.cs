using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Logging;

namespace Fdw.Web.RestEndpoints.Base;

/// <summary>
/// Base class for CQRS command operations with RBAC and validation.
/// Commands are operations that modify state and typically require strict authorization.
/// </summary>
/// <typeparam name="TCommand">The command request type.</typeparam>
/// <typeparam name="TResult">The command result type.</typeparam>
public abstract class CommandEndpointBase<TCommand, TResult> : GenericEndpointBase<TCommand, TResult>
    where TCommand : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandEndpointBase{TCommand, TResult}"/> class.
    /// </summary>
    protected CommandEndpointBase(
        ILogger<GenericEndpointBase<TCommand, TResult>> logger)
        : base(logger)
    {
    }

    /// <summary>
    /// Configures the command endpoint with authentication, authorization, and rate limiting.
    /// </summary>
    public override void Configure()
    {
        ConfigureAsPostEndpoint();

        // Commands require authentication and specific permissions
        Policies("RequireAuthentication");
        Roles(GetRequiredRoles());

        // Stricter rate limiting for commands
        Throttle(hitLimit: 50, durationSeconds: 60);

        // Request validation
        // Validator will be configured by derived classes if needed

        ConfigureEndpoint();
    }

    /// <summary>
    /// Enhanced authorization check for commands with role-based access control.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> CheckAuthorization(TCommand request, CancellationToken ct)
    {
        // Base authorization check
        var baseResult = await base.CheckAuthorization(request, ct).ConfigureAwait(false);
        if (!baseResult.IsSuccess)
            return baseResult;

        // Command-specific authorization
        return await CheckCommandAuthorization(request, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes the command logic. Override this to implement your command.
    /// </summary>
    /// <param name="command">The validated command request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of the command execution.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TResult>> ExecuteCommand(TCommand command, CancellationToken ct);

    /// <summary>
    /// Executes the command with additional error handling for command-specific scenarios.
    /// </summary>
    public override async Task<object> Execute(TCommand request, CancellationToken ct)
    {
        try
        {
            return await ExecuteCommand(request, ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return (Result<TResult>)Failure.From(EndpointLogger<GenericEndpointBase<TCommand, TResult>>.InvalidOperation(Logger, ex, typeof(TCommand).Name));
        }
        catch (ArgumentException ex)
        {
            return (Result<TResult>)Failure.From(EndpointLogger<GenericEndpointBase<TCommand, TResult>>.InvalidArgument(Logger, ex, typeof(TCommand).Name));
        }
    }

    /// <summary>
    /// Performs command-specific authorization checks.
    /// Override this to implement business-specific authorization rules.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result> CheckCommandAuthorization(TCommand command, CancellationToken ct)
        => Task.FromResult<Result>(Result.Succeeded());

    /// <summary>
    /// Gets the roles required to execute this command.
    /// Override to specify specific roles like "Admin", "Manager", etc.
    /// </summary>
    protected virtual string[] GetRequiredRoles() => ["User"];

    /// <summary>
    /// Configures this endpoint as a POST endpoint. Override to customize HTTP method or routing.
    /// </summary>
    protected virtual void ConfigureAsPostEndpoint()
    {
        // Override in derived classes to set route: Post("/api/endpoint");
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
        // Override in derived classes for additional configuration
    }
}

/// <summary>
/// Command endpoint for commands that don't return specific data (void commands).
/// Returns a success/failure result without a specific value.
/// </summary>
/// <typeparam name="TCommand">The command request type.</typeparam>
public abstract class CommandEndpointBase<TCommand> : CommandEndpointBase<TCommand, object>
    where TCommand : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandEndpointBase{TCommand}"/> class.
    /// </summary>
    protected CommandEndpointBase(
        ILogger<GenericEndpointBase<TCommand, object>> logger)
        : base(logger)
    {
    }

    /// <summary>
    /// Executes a void command that returns success/failure without data.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> ExecuteVoidCommand(TCommand command, CancellationToken ct);

    /// <summary>
    /// Wraps the void command execution to match the base class signature.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<object>> ExecuteCommand(TCommand command, CancellationToken ct)
    {
        var result = await ExecuteVoidCommand(command, ct).ConfigureAwait(false);
        if (result.IsCancelled) return result.PassUp<object>();

        return result.IsSuccess
            ? Result<object>.Succeeded(new { Success = true })
            : result.Messages.Count > 0
                ? result.PassUp<object>()
                : Failure.From(EndpointLogger<GenericEndpointBase<TCommand, object>>.CommandExecutionFailed(Logger, typeof(TCommand).Name));
    }
}