using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Fdw.CodeFixes;

/// <summary>
/// Fix All for the result-code fix (FDW-5478): it gathers every diagnostic of a document, a project or a solution and edits each method
/// once, so many sites in one method write its declared list once.
/// </summary>
/// <remarks>
/// Why not the batch fixer: it applies one fix to a document per diagnostic and merges the changed documents, and several fixes that
/// each add to the same attribute of one method would each start from the method as it was and conflict. Here the diagnostics of a
/// document are handed to <see cref="ResultCodeEdits"/> together.
/// </remarks>
internal sealed class ResultCodeFixAllProvider : FixAllProvider
{
    private const string AllRulesTitle = "Declare the result codes and deal with the failures";

    /// <summary>Gets the provider.</summary>
    public static ResultCodeFixAllProvider Instance { get; } = new();

    /// <summary>The title of the action for a rule.</summary>
    /// <param name="id">The diagnostic id.</param>
    /// <returns>The title.</returns>
    public static string TitleOf(string id) => id switch
    {
        "FDW064" => "Deal with the failure through ResultTypes",
        "FDW065" => "Add the returned codes to the method's declared list",
        _ => "Declare the result codes the method returns",
    };

    /// <inheritdoc/>
    public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() =>
        ImmutableArray.Create(FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution);

    /// <inheritdoc/>
    public override Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
    {
        var title = TitleFor(fixAllContext);
        if (title is null)
        {
            return Task.FromResult<CodeAction?>(null);
        }

        return Task.FromResult<CodeAction?>(CodeAction.Create(
            title,
            cancellationToken => FixAsync(fixAllContext, cancellationToken),
            equivalenceKey: title));
    }

    // Why the title is read from the ids when there is no key: an editor's Fix All carries the key of the action the provider registered,
    // which is its title. `dotnet format` registers the fixes for the first diagnostic it finds and passes the key of the first action
    // that gave, which is none when that diagnostic carries nothing the fix can write, and then fixes the whole solution by the ids it
    // names. The action is ours only when every id asked for is one this provider fixes; any other id gets no action.
    private static string? TitleFor(FixAllContext fixAllContext)
    {
        var ids = fixAllContext.DiagnosticIds;
        if (ids.Count == 0 || ids.Any(id => !ResultCodeFixProvider.FixableIds.Contains(id, System.StringComparer.Ordinal)))
        {
            return null;
        }

        if (fixAllContext.CodeActionEquivalenceKey is { } key)
        {
            return key;
        }

        return ids.Count == 1 ? TitleOf(ids.First()) : AllRulesTitle;
    }

    private static async Task<Solution> FixAsync(FixAllContext context, CancellationToken cancellationToken)
    {
        await RefuseUnreadableAsync(context, cancellationToken).ConfigureAwait(false);

        var byDocument = new Dictionary<DocumentId, List<Diagnostic>>();
        switch (context.Scope)
        {
            case FixAllScope.Document when context.Document is { } scoped:
                Add(byDocument, scoped, await context.GetDocumentDiagnosticsAsync(scoped).ConfigureAwait(false));
                break;
            case FixAllScope.Project:
                await AddProjectAsync(byDocument, context, context.Project).ConfigureAwait(false);
                break;
            case FixAllScope.Solution:
                foreach (var project in context.Solution.Projects)
                {
                    await AddProjectAsync(byDocument, context, project).ConfigureAwait(false);
                }

                break;
        }

        // Why Write: the editor's Fix All has no place to ask, and it has always derived the list of a member from the implementations it
        // can see; the runner of a whole solution is where the policy is a required choice.
        return (await ResultCodeFixRun.ApplyAsync(context.Solution, byDocument, ContractMemberPolicy.Write, cancellationToken).ConfigureAwait(false)).Solution;
    }

    // Why an exception: a CodeAction returns a solution and has no other way to say why it wrote nothing, and a run that stops here has
    // changed nothing, because no edit has been made yet. The text names each project and what stopped it (FDW-5671).
    private static async Task RefuseUnreadableAsync(FixAllContext context, CancellationToken cancellationToken)
    {
        IEnumerable<Project> projects = context.Scope switch
        {
            FixAllScope.Solution => context.Solution.Projects,
            FixAllScope.Project => [context.Project],
            _ => context.Document is { } scoped ? [scoped.Project] : [],
        };

        var refusals = await WorkspaceReadiness.Refusals(projects, cancellationToken).ConfigureAwait(false);
        if (!refusals.IsEmpty)
        {
            throw new System.InvalidOperationException(
                "The result-code fix wrote nothing: the projects it was asked to read cannot be relied on. " + string.Join(" ## ", refusals));
        }
    }

    private static async Task AddProjectAsync(Dictionary<DocumentId, List<Diagnostic>> byDocument, FixAllContext context, Project project)
    {
        foreach (var diagnostic in await context.GetAllDiagnosticsAsync(project).ConfigureAwait(false))
        {
            if (diagnostic.Location.SourceTree is { } tree && project.GetDocument(tree) is { } owner)
            {
                Add(byDocument, owner, ImmutableArray.Create(diagnostic));
            }
        }
    }

    private static void Add(Dictionary<DocumentId, List<Diagnostic>> byDocument, Document document, ImmutableArray<Diagnostic> diagnostics)
    {
        if (!byDocument.TryGetValue(document.Id, out var list))
        {
            list = new List<Diagnostic>();
            byDocument[document.Id] = list;
        }

        list.AddRange(diagnostics);
    }
}
