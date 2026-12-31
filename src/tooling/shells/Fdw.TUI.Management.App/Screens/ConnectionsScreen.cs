using System.Threading;
using System;
using System.Globalization;
using System.Threading.Tasks;
using Fdw.TUI.Management.Navigation;
using Fdw.TUI.Management.Services;
using Fdw.UI.Abstractions.Pages;
using Fdw.UI.Abstractions.Rendering;
using Fdw.UI.Components.Pages;
using Fdw.UI.Themes;
using Spectre.Console;

namespace Fdw.TUI.Management.Screens;

/// <summary>
/// Screen for managing connections to Fdw instances.
/// </summary>
/// <remarks>
/// The list surface of this screen is expressed as a render-agnostic <see cref="ListPageModel"/>
/// (columns, rows, actions) rather than hand-rolled console output, and it is painted through the
/// render-agnostic seam (<see cref="IUIRenderer"/> + <see cref="IRenderContext"/>). The screen names
/// no rendering backend — the composition root chooses which registered renderer paints it.
/// </remarks>
public sealed class ConnectionsScreen : ScreenBase
{
    private const string ColumnName = "name";
    private const string ColumnUrl = "url";
    private const string ColumnLastUsed = "lastUsed";

    private const string ActionNew = "new";
    private const string ActionQuickConnect = "quick";
    private const string ActionDisconnect = "disconnect";

    private readonly IConnectionManager _connectionManager;
    private readonly IUIRenderer _renderer;
    private readonly IRenderContext _renderContext;

    /// <inheritdoc />
    public override string Title => "Instance Connections";

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionsScreen"/> class.
    /// </summary>
    public ConnectionsScreen(
        IAnsiConsole console,
        IMenuTheme theme,
        IScreenFactory screenFactory,
        IConnectionManager connectionManager,
        IUIRenderer renderer,
        IRenderContext renderContext)
        : base(console, theme, screenFactory)
    {
        _connectionManager = connectionManager;
        _renderer = renderer;
        _renderContext = renderContext;
    }

    /// <inheritdoc />
    public override async Task<NavigationResult> Show(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var result = await _renderer.RenderListPage(BuildPage(), _renderContext, cancellationToken).ConfigureAwait(false);

            if (!result.Success)
            {
                RenderStatus(result.Error ?? throw new InvalidOperationException("A failed list page render carries no error, which ListPageResult.Failure never produces."), isError: true);
                return NavigationResult.Pop();
            }

            if (result.ShouldExit && result.Action is null)
                return NavigationResult.Pop();

            switch (result.Action?.Id)
            {
                case ActionNew:
                    await AddNewConnection(cancellationToken).ConfigureAwait(false);
                    break;

                case ActionQuickConnect:
                    await QuickConnect(cancellationToken).ConfigureAwait(false);
                    break;

                case ActionDisconnect:
                    _connectionManager.Disconnect();
                    RenderSuccess("Disconnected from instance.");
                    await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
    }

    /// <summary>
    /// Builds the render-agnostic page model for the connections list.
    /// </summary>
    private ListPageModel BuildPage()
    {
        var status = _connectionManager.GetStatus();
        var savedConnections = _connectionManager.GetSavedConnections();

        var page = new ListPageModel
        {
            Id = "connections",
            Title = Title,
            EntityTypeName = "Connection",
            Description = status.IsConnected ? $"Currently connected to: {status.InstanceName}" : null,
            Pagination = new PaginationState { TotalItems = savedConnections.Count },
        };

        page.AddColumn(ListColumnDefinition.Create(ColumnName, "Name"));
        page.AddColumn(ListColumnDefinition.Create(ColumnUrl, "URL"));

        var lastUsedColumn = ListColumnDefinition.Create(ColumnLastUsed, "Last Used");
        lastUsedColumn.Alignment = ColumnAlignments.Right;
        page.AddColumn(lastUsedColumn);

        foreach (var connection in savedConnections)
        {
            var row = new ListRowModel { Id = connection.Name };
            row.SetValue(ColumnName, connection.Name);
            row.SetValue(ColumnUrl, connection.Url);
            row.SetValue(
                ColumnLastUsed,
                connection.LastUsed?.ToString("g", CultureInfo.CurrentCulture) ?? ScreenPlaceholders.Never);

            if (status.IsConnected
                && string.Equals(status.InstanceName, connection.Name, StringComparison.Ordinal))
            {
                row.Status = RowStatuses.Success;
            }

            page.AddRow(row);
        }

        page.AddListAction(new PageAction { Id = ActionNew, Label = "New Connection", Shortcut = 'n' });

        page.AddListAction(new PageAction { Id = ActionQuickConnect, Label = "Quick Connect (URL)", Shortcut = 'u' });

        if (status.IsConnected)
        {
            page.AddListAction(new PageAction
            {
                Id = ActionDisconnect,
                Label = "Disconnect",
                Shortcut = 'd',
                IsDestructive = true,
            });
        }

        return page;
    }

    private async Task AddNewConnection(CancellationToken cancellationToken)
    {
        Console.WriteLine();
        Console.MarkupLine($"[{Theme.Colors.Secondary}]Add New Connection[/]");
        Console.WriteLine();

        var name = Console.Prompt(new TextPrompt<string>($"[{Theme.Colors.Primary}]Connection name:[/]").Culture(CultureInfo.CurrentCulture));
        var url = Console.Prompt(new TextPrompt<string>($"[{Theme.Colors.Primary}]Instance URL:[/]").Culture(CultureInfo.CurrentCulture));

        var useAuth = Console.Confirm($"[{Theme.Colors.Primary}]Requires authentication?[/]", false);

        string? apiKey = null;
        if (useAuth)
        {
            apiKey = Console.Prompt(
                new TextPrompt<string>($"[{Theme.Colors.Primary}]API Key:[/]")
                    .Secret());
        }

        var connection = new SavedConnection
        {
            Name = name,
            Url = url,
            ApiKey = apiKey
        };

        _connectionManager.SaveConnection(connection);
        RenderSuccess($"Connection '{name}' saved.");

        // Ask if they want to connect now
        var connectNow = Console.Confirm($"[{Theme.Colors.Primary}]Connect now?[/]", true);
        if (connectNow)
        {
            await ConnectTo(connection, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task QuickConnect(CancellationToken cancellationToken)
    {
        Console.WriteLine();
        var url = Console.Prompt(new TextPrompt<string>($"[{Theme.Colors.Primary}]Instance URL:[/]").Culture(CultureInfo.CurrentCulture));

        var connection = new SavedConnection
        {
            Name = "Quick Connect",
            Url = url
        };

        return ConnectTo(connection, cancellationToken);
    }

    private async Task ConnectTo(SavedConnection connection, CancellationToken cancellationToken)
    {
        await Console.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(new Style(Theme.Colors.Primary))
            .StartAsync($"Connecting to {connection.Url}...", async ctx =>
            {
                var result = await _connectionManager.Connect(connection, cancellationToken).ConfigureAwait(false);

                if (result.Success)
                {
                    ctx.Status($"[{Theme.Colors.Success}]Connected![/]");
                }
                else
                {
                    ctx.Status($"[{Theme.Colors.Error}]Failed: {result.ErrorMessage}[/]");
                }
            }).ConfigureAwait(false);

        await Task.Delay(1500, cancellationToken).ConfigureAwait(false);
    }
}
