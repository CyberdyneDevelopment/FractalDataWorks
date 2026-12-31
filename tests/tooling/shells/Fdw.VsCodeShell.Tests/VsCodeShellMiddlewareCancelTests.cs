using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.VsCodeShell.Abstractions;
using Fdw.VsCodeShell.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.VsCodeShell.Tests;

/// <summary>
/// FDW-6830: a command handler whose result is a cancel is answered with the cancel's HTTP status (499), not the 500 a failed handler used to
/// be answered with and never 200.
/// </summary>
public class VsCodeShellMiddlewareCancelTests
{
    private const string CommandId = "pidgin.cancelled";

    private sealed class CancelledHandler : IVsCodeCommandHandler
    {
        public Task<Result<object?>> Invoke(EditorContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<Result<object?>>(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<object?>());
    }

    private static VsCodeShellMiddleware MiddlewareDeclaring(string commandId)
    {
        var command = new Mock<IVsCodeCommandDescriptor>(MockBehavior.Strict);
        command.SetupGet(c => c.Id).Returns(commandId);
        var manifest = new Mock<IVsCodeManifest>(MockBehavior.Strict);
        manifest.SetupGet(m => m.Commands).Returns(new List<IVsCodeCommandDescriptor> { command.Object });
        return new VsCodeShellMiddleware(_ => Task.CompletedTask, manifest.Object, NullLogger<VsCodeShellMiddleware>.Instance);
    }

    [Fact]
    public async Task ACommandWhoseHandlerWasCancelledAnswers499()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton<IVsCodeCommandHandler>(CommandId, new CancelledHandler());
        using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/vscode/commands/" + CommandId;
        context.Response.Body = new MemoryStream();

        await MiddlewareDeclaring(CommandId).Invoke(context);

        context.Response.StatusCode.ShouldBe(499);
    }
}
