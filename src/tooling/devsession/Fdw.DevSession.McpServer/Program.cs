using Fdw.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.DevSession.McpServer;

/// <summary>Stdio MCP server host for the development-session domain.</summary>
public static class Program
{
    /// <summary>Runs the server until its stdio transport closes.</summary>
    public static async Task<int> Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        // Every discovered domain configures and registers itself, the session domain and its MCP server included
        // (DevSessionHosting, FDW-3957); the application registers nothing (FDW056). Each phase stops the host on failure.
        var configured = PlatformServices.Configure(builder);
        if (!configured.HasSucceeded(out _))
            return await Stopped("Configure", configured.WithoutValue()).ConfigureAwait(false);

        var registered = PlatformServices.Register(builder);
        if (!registered.HasSucceeded(out _))
            return await Stopped("Register", registered.WithoutValue()).ConfigureAwait(false);

        var host = builder.Build();
        var initialized = PlatformServices.Initialize(host);
        if (!initialized.HasSucceeded(out _))
            return await Stopped("Initialize", initialized.WithoutValue()).ConfigureAwait(false);

        await host.RunAsync().ConfigureAwait(false);
        return 0;
    }

    [RunsToCompletion("Writes why the server did not start before the process ends")]
    private static async Task<int> Stopped(string phase, Result refusal)
    {
        await Console.Error.WriteLineAsync($"{phase} phase failed: {refusal.CurrentMessage}").ConfigureAwait(false);
        return 1;
    }
}
