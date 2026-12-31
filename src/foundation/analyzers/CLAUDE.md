# The analyzers domain

The FDW Roslyn analyzers, code fixes and convention checks that every project builds with, and the shared source generators.

This folder, `public/src/foundation/analyzers/`, holds the domain's fractaldataworks projects; its tests are under `public/tests/foundation/analyzers/`.

## Projects

fractaldataworks:

- `Fdw.Analyzers` (not a package)
- `Fdw.CodeFixes` (not a package)
- `Fdw.Conventions.Analyzers` (not a package)
- `Fdw.Conventions.CodeFixes` (not a package)
- `Fdw.Conventions.FileSplitter`: CLI tool that splits multi-type C# files into one file per type (fixes FDW005)
- `Fdw.ServiceTypes.Analyzers` (not a package)
- `Fdw.SourceGenerators`

## Seams

This domain has no `.Abstractions` project; its projects above are its surface.

## Rules that matter here

- Every project except tests and the analyzers themselves builds with these analyzers (Directory.Build.props). A change here changes every package's build.
- No fallbacks: a `??` never falls back to a value that could be a real one, and a missing value fails with a MessageLogging error and a failed result. Allowed: a null logger, `?? string.Empty`, `?? []`, `??=` on a field or local, a chain of failure results or messages, a `[PlaceholderText]` constant, a `[PlatformDefault]` member, and a member approved with `[ApprovedFallback]`. Never a default message. FDW055 enforces it.
- Log through MessageLogging (source-generated messages), never raw `ILogger` calls.
- A method that returns a result declares the codes it can return (`[ReturnsResultCodes]`, `[ReturnsResultCodeRange]`, `[ReturnsCodesOfArgument]` in `Fdw.Abstractions`), and a failure it receives is returned, passed up, handed to ResultTypes, handed whole to something that takes a result, or ended with `LogAndEnd` (FDW064 to FDW067). The declarations (FDW065, FDW066, FDW067) are errors for every domain in `public/.editorconfig`; enforcement (FDW064) is an error in the domains whose sections at the end of that file switch it on.
- A member that returns what an argument carries names the parameter: `[ReturnsCodesOfArgument(nameof(run), nameof(received))]` names a result parameter (its argument's codes are added) and a delegate parameter that returns a result or a task of one (a lambda is read by its returns, a method group by its declared list). A caller is read as the member's list united with what each named argument carries; an argument the reader cannot follow (a delegate held in a variable, a field or a property, a parameter passed on, a lambda whose return is not known) leaves the caller unwritten, never read from the member's list alone. A delegate that is a field, a property or a local is not a parameter: its codes are declared by hand where it is accepted. A message parameter, a result-code parameter and a string parameter the member looks a named code up by can be named too (FDW-6170): the caller is read by the message's number or list, the code's number, or the code a constant name names in the collection the attribute states, `[ReturnsCodesOfArgument(nameof(code), Collection = typeof(TagsResultCodes))]`, one attribute per collection. FDW068 refuses a name that is not a parameter, a parameter of any other kind, a string parameter with no `Collection`, a non-string parameter beside a `Collection`, a `Collection` with no static `ByName(string)`, and an attribute that names nothing; it is enabled by default.
- Return `Result` or `Result<T>`. A failure is made with `Failure.From` from a logged message or a result code; there is no factory that takes a plain string.
- A method that makes a message with no number of its own (a check that picks one of several logged messages, a reader such as `NoValueReason`)
  declares its codes on itself, never through its type's list: `[ReturnsResultCodes]` for the messages it picks and `[ReturnsCodesOfArgument]` for a
  result whose message it gives (FDW-6005). FDW065 holds its returns inside that list (a `null` return carries nothing), FDW066 reports it when it
  declares none, and the fix writes it. A logged message and a static method of a type with a `public const int ResultCode` state their own number.
  `GenericMessage.Create` carries no list and is not reported: its number is an argument, and a list there would hide a failure built without a code.
- All data access goes through `IDataGateway.Execute()` with command objects. No `SqlConnection`, `SqlCommand` or connection string outside the connection projects.
- The connection type is invisible above the connection layer: no `is`/`as`/`typeof` on a connection type, no switch on connection type names.
- Services register only through the ServiceTypeCollection three-phase lifecycle; no `AddXxx` extension methods and no ad-hoc `services.Add*` in applications.
- Every async method takes `CancellationToken cancellationToken = default` and passes it on. Compare strings with an explicit `StringComparison`.
- One type per file. Before adding a type, search the repo for one with the same name.

## Tests

Run a test project from the repository root:

- `dotnet test public/tests/foundation/analyzers/Fdw.Analyzers.Tests/Fdw.Analyzers.Tests.csproj -c Release`
- `dotnet test public/tests/foundation/analyzers/Fdw.Conventions.Analyzers.Tests/Fdw.Conventions.Analyzers.Tests.csproj -c Release`
- `dotnet test public/tests/foundation/analyzers/Fdw.ServiceTypes.Analyzers.Tests/Fdw.ServiceTypes.Analyzers.Tests.csproj -c Release`

## Applying the result-code fix (`fix`)

`Fdw.CodeFixes` holds `ResultCodeFixProvider` (FDW064, FDW065, FDW066) and its own Fix All. Over a project or the whole solution, run it with the
repository's own runner (FDW-5794), never with `dotnet format`:
`Fdw.ResultCodeReport fix --target <set.slnx or project.csproj> --include <folder> [<folder> ...] --rules FDW066 FDW065 --contract-members write|print
--parallel <n> --json <report.json>`. Every argument is required. It loads the solution once, refuses a set that does not compile, runs the rules whatever
their severity, writes attribute lines only, and ends with an error when a second pass would still change a file. The gate's job `fdw-result-code-lists` runs
it at a commit and leaves the change as a patch. FDW064 is not one of its rules: a received failure is dealt with by hand or with the single fix of the IDE.

Why not `dotnet format`: on the whole solution its load did not end in 28 minutes, and it exits 0 when it wrote nothing. In a project of your own it does
apply the fix; then these hold:

- **Debug DLLs.** dotnet format loads the workspace in Debug, so `Fdw.Analyzers` and `Fdw.CodeFixes` must be built in Debug as well as Release in that
  checkout, or it runs without the FDW rules and reports nothing.
- **The folder.** `--include <folder>` without a trailing slash matches no document, and dotnet format answers that with exit 0 (FDW-5765).
- **What the tool passes Fix All.** For each diagnostic id it takes the first diagnostic with a syntax tree, calls `RegisterCodeFixesAsync` for it, keeps
  the first action registered, and passes that action's equivalence key (null when none registered) with `FixAllScope.Solution`. A Fix All provider that
  needs the key refuses the call; `ResultCodeFixAllProvider` reads the title from the context's diagnostic ids instead. `ResultCodeFixAllProviderTests`
  runs that sequence.
- **Nothing is written when the codes are not known.** FDW066 states the codes to write only when every return of the method is a shape
  `ResultReturnCodes` follows (a `Succeeded`, a `Failure.From` of a logged message or of a method that makes a message and declares its list, alone or in `new Result<T>(...)` or `Task.FromResult(...)`, a call to a
  member that declares its list, `PassUp`/`WithoutValue`/`Caused`/`WithDetails` of one, a dispatch through `ResultTypes`). A `Failure.From` of a parameter and an interface member
  give no property, so the fix is accepted and writes nothing; those are written by hand. `Fdw.Results` is mostly that shape, so it is the wrong project
  to prove the fix on. dotnet format's `Formatted N of M files` counts its own whitespace pass and proves nothing; read `git diff`.
- **Release rules the Roslyn tools do not run** (RS2001, MA0008, CA1859, MA0002, CA1861) have failed this domain five times after a merge: the build owner
  builds `Fdw.Analyzers`, `Fdw.CodeFixes` and `Fdw.Analyzers.Tests` in Release in the worktree before any change to them is merged.

## Refreshing the written lists after a renumbering (`fix refresh`)

When a message or a named result code gets a new number (FDW-5820), every exact `[ReturnsResultCodes(...)]` line that names the old number is wrong,
FDW065 fires, and the fix runner never takes a written line back. `fix refresh` brings those lines up to date. The order of a renumbering story:
renumber (the EventId, or the named code's number, from `RESULTCODE-RENUMBERING.tsv`); make the moves file; refresh; narrow by hand the contract bands
that were widened only to fit the old number; one fix-runner pass; then a run to prove the fixed point.

- **The moves file** is made from the table, never by hand: `python3 -I public/tools/analyzers/moves_from_table.py --tsv <RESULTCODE-RENUMBERING.tsv> --out <moves.json>
  --domains <domain> [<domain> ...]` (every argument required; it refuses a domain the table does not hold, a move row with no proposed number, and one member twice).
  A row is keyed by assembly, type and member (a message), or assembly, code type and option (a named code); a row may carry a `documentationId` by hand, which then names the message.
- **The run**: `Fdw.ResultCodeReport fix refresh --moves <moves.json> --target <set.slnx> --include <folder> [<folder> ...] --parallel <n> --json <report.json> --patch <refresh.patch>`.
  Every argument is required. The report says, per row, whether the message or code is found in the source and which number it carries (moved, not moved yet, other number, not found, ambiguous with its
  candidates), how many member lines were rewritten, left for a person and unchanged, and for each member left for a person its written list, its recomputed list and why they differ.
- **The rule.** The member's list is worked out again from the source, where each message already carries its new number, with every member being refreshed counted as declaring nothing (so a caller reads the
  refreshed list of its callee). The line is rewritten only if the recomputed list passes three tests: (1) every number it lost is the old number of a row the written list names; (2) every number it gained is
  a new number of a row whose old number the written list names; (3) every old number of a row the written list names is still accounted for, by itself (a message that did not move carries it: a number
  shared by two messages of which one moved keeps the old number and gains the new) or by a new number of it. Anything else is left for a person. A band range is never rewritten, a list on a type is only
  listed, and a rewrite that would put a list outside the list above it is left for a person: nothing is widened from here.
- **The proof** is part of the run: the write check (attribute lines only, inside the include folders); a second pass that changes nothing; FDW065 counted before and after, which may hold nothing new and nothing inside a
  member the run rewrote. The report and the patch are written even when a step refuses, and then no source file is written. Exit codes: 0 done; 1 a project cannot be relied on; 2 an argument or the moves file; 3 nothing to analyse; 4 a check
  before writing failed; 5 the second pass changed something; 6 a file could not be written; 7 the solve refused; 8 the FDW065 proof failed.
- The count of FDW065 back at its baseline (run 14: 0) is checked by the person after the contract bands are narrowed; the run cannot see the baseline.

## Dependencies

Depends on: `roslyn` (2).
Depended on by: `configuration` (2).
(The number is how many references cross between the two domains' src projects.)

A foundation project that references a domain outside the foundation is a layering defect or a misfiled project:

- `Fdw.SourceGenerators` -> `Fdw.CodeBuilder.Abstractions` (roslyn)
- `Fdw.SourceGenerators` -> `Fdw.CodeBuilder.CSharp` (roslyn)

What a change here builds and ships: `python3 public/tools/versioning/changeset.py plan --repo . --base-ref <ref>`.

## Further reading

fdw-anatomy (the cited reference): `analyzers`, `conventions`.
