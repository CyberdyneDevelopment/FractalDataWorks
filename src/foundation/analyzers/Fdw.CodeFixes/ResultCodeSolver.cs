using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace Fdw.CodeFixes;

/// <summary>
/// Works out the declared result codes of every method FDW066 reports in a set of projects, in one pass (FDW-5766).
/// </summary>
/// <remarks>
/// <para>
/// A method's list is its own failures united with the list of each callee whose result it returns; an interface or abstract member's
/// list is the union of the lists of the implementations and overrides the solution holds. The lists a run is about to write are
/// handed to the analyzers' own reading of a return (<c>ResultReturnCodes</c>) as provisional lists, so the fix and the analyzer
/// cannot disagree about what a shape carries; the analyzers themselves never see a provisional list.
/// </para>
/// <para>
/// Two fixed points, in this order. First the derivable set: every reported method is taken as derivable, a method with a body is
/// read with its derivable callees counting as adding nothing, and a method with a return the reading cannot follow is out, and with
/// it every method that returns what an out method returns; a member with no body is derivable when it has implementations and each
/// is declared or derivable. Then the lists: they start empty and only grow over a finite set of codes, so the run ends; a member of
/// the same cycle with no list yet adds nothing.
/// </para>
/// <para>
/// A derived list for a member with no body is a lower bound: an implementer outside the solution cannot be seen. What the run could
/// not derive is left unwritten and is named.
/// </para>
/// <para>
/// A member that can be overridden is a contract whether or not it has a body (FDW-5794): FDW065 holds each override inside the list of the
/// member it replaces, so that list is its own body united with the lists of its overrides. Members are found by assembly name and
/// documentation id, not by the symbol object, which differs between builds of one project.
/// </para>
/// </remarks>
internal sealed class ResultCodeSolver
{
    // Why two and band nine: the results consultant's decision on FDW-5806. A contract an outside implementer can implement declares whole
    // failure bands, written only where at least two FDW implementations (the body of an overridable member counts as one) each have a list,
    // never from one; and band 9 always, because an unexpected failure can happen in any implementation.
    private const int MinimumImplementationsForBands = 2;
    private const int UnexpectedFailureBand = 9;

    private readonly Solution _solution;
    private readonly ContractMemberPolicy _policy;
    private readonly Dictionary<string, Member> _members = new(StringComparer.Ordinal);
    private readonly HashSet<Member> _nothingInCommon = [];
    private readonly Dictionary<Member, string> _outsideRoot = new();
    private readonly Dictionary<Member, List<string>> _belowBands = new();
    private readonly Dictionary<Member, string> _nameBlocked = new();
    private Dictionary<Member, List<string>>? _forwarders;
    private readonly CancellationToken _cancellationToken;
    private readonly bool _refreshing;

    private ResultCodeSolver(Solution solution, ContractMemberPolicy policy, bool refreshing, CancellationToken cancellationToken)
    {
        _solution = solution;
        _policy = policy;
        _refreshing = refreshing;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Works out the lists of the methods <paramref name="reported"/> names.</summary>
    /// <param name="solution">The solution the diagnostics are in.</param>
    /// <param name="reported">The FDW066 diagnostics of the run.</param>
    /// <param name="policy">What to do with a member no body defines and an outside implementer can implement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="refreshing">Whether the members are ones whose written list is stale and is to be worked out again (FDW-6097): a loaded member never counts as declaring a list, so what it returns and what a caller of it takes come from this solve alone.</param>
    /// <returns>The solved diagnostics and what the run did with each member.</returns>
    public static async Task<SolvedLists> SolveAsync(Solution solution, IEnumerable<Diagnostic> reported, ContractMemberPolicy policy, CancellationToken cancellationToken, bool refreshing = false)
    {
        var solver = new ResultCodeSolver(solution, policy, refreshing, cancellationToken);
        await solver.LoadAsync(reported).ConfigureAwait(false);
        await solver.FindImplementationsAsync().ConfigureAwait(false);
        solver.FindNames();
        solver.FindFailuresBelowTheFailureBands();
        solver.MarkDerivable();
        solver.SolveLists();
        while (solver.DropFollowersWithNothingInCommon() | solver.DropMembersOutsideTheListAboveThem())
        {
            solver.MarkDerivable();
            solver.SolveLists();
        }

        return solver.Result();
    }

    private async Task LoadAsync(IEnumerable<Diagnostic> reported)
    {
        foreach (var diagnostic in reported)
        {
            if (diagnostic.Location.SourceTree is not { } tree ||
                _solution.GetDocument(tree) is not { } document ||
                await document.GetSemanticModelAsync(_cancellationToken).ConfigureAwait(false) is not { } model ||
                await tree.GetRootAsync(_cancellationToken).ConfigureAwait(false) is not { } root ||
                root.FindNode(diagnostic.Location.SourceSpan).AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault() is not { } syntax ||
                model.GetDeclaredSymbol(syntax, _cancellationToken) is not IMethodSymbol symbol ||
                ResultCodeSymbols.For(model.Compilation) is not { CanDeclare: true } symbols)
            {
                continue;
            }

            Add(new Member(diagnostic, symbol, syntax, model, symbols));
        }
    }

    // Why a key and not the symbol: whole-solution run 5 recorded callees that the same solve wrote and that the reading still did not find,
    // because the caller's compilation referenced another build of the callee's project, so the symbol it met was not the one the member was
    // stored under. A member is what its assembly name and its documentation id say, of its ORIGINAL definition, so a constructed
    // InstanceDefault.Resolve<T> and its definition are one member. A symbol with no documentation id (a local function, a lambda) has no
    // key: it is never found, and a member without one is refused. Two different symbols with one key (a multi-target set, FDW-5208: net10.0
    // and net11.0 of one project share an assembly name) are refused too, because the attribute is written once in the shared file and
    // which list covers both is for FDW-5208 to decide; a last-one-wins would be silent.
    //
    // Why ReducedFrom first: a call gateway.Execute(call) to an extension method is bound to its REDUCED form, whose documentation id is not
    // the static method's, so the key missed the extension method's own entry and its callers stayed blocked until a second pass (whole-solution
    // run 9, exit 5, FDW-5806). The reduced symbol and the static method are one member.
    private static string? KeyOf(IMethodSymbol symbol)
    {
        var original = (symbol.ReducedFrom ?? symbol).OriginalDefinition;
        return original.GetDocumentationCommentId() is { } id && original.ContainingAssembly is { } assembly
            ? assembly.Name + "|" + id
            : null;
    }

    private Member? Lookup(IMethodSymbol symbol) =>
        KeyOf(symbol) is { } key && _members.TryGetValue(key, out var member) ? member : null;

    private void Add(Member member)
    {
        var key = KeyOf(member.Symbol) ?? throw new InvalidOperationException(
            "The result-code fix cannot solve " + member.Symbol.ToDisplayString() + ": it has no documentation id, so it has no key to be found by.");
        if (_members.TryGetValue(key, out var existing))
        {
            if (SymbolEqualityComparer.Default.Equals(existing.Symbol, member.Symbol))
            {
                return;
            }

            throw new InvalidOperationException(
                "The result-code fix refuses: " + member.Symbol.ToDisplayString() + " has the key '" + key + "' in two projects (" + existing.ProjectName + " and " +
                member.ProjectName + "), a multi-target set. The attribute is written once in the shared file, so which list covers both is not decided here (FDW-5208).");
        }

        _members[key] = member;
    }

    // Why both finders: an interface member is implemented and an abstract or virtual member is overridden, and the member may be either.
    private async Task FindImplementationsAsync()
    {
        foreach (var member in _members.Values.Where(member => !member.HasBody || member.Overridable))
        {
            var found = new Dictionary<IMethodSymbol, bool>(SymbolEqualityComparer.Default);
            foreach (var implementation in await SymbolFinder.FindImplementationsAsync(member.Symbol, _solution, null, _cancellationToken).ConfigureAwait(false))
            {
                Add(found, implementation);
            }

            foreach (var overriding in await SymbolFinder.FindOverridesAsync(member.Symbol, _solution, null, _cancellationToken).ConfigureAwait(false))
            {
                Add(found, overriding);
            }

            await AddOverridesOfTheImplementationsAsync(found).ConfigureAwait(false);
            member.Implementations = [.. found.Keys];
        }
    }

    // Why the overrides of each implementation too: a member below an implementation is below the root as well, so its evidence is part of the
    // root's bands (FDW-5993: an interface's bands that lacked what the overrides of its virtual implementation return left them outside).
    private async Task AddOverridesOfTheImplementationsAsync(Dictionary<IMethodSymbol, bool> found)
    {
        foreach (var implementation in found.Keys.Where(candidate => candidate.IsVirtual || candidate.IsAbstract || candidate.IsOverride).ToList())
        {
            foreach (var overriding in await SymbolFinder.FindOverridesAsync(implementation, _solution, null, _cancellationToken).ConfigureAwait(false))
            {
                Add(found, overriding);
            }
        }
    }

    private static void Add(Dictionary<IMethodSymbol, bool> found, ISymbol symbol)
    {
        if (symbol is IMethodSymbol method)
        {
            found[method] = true;
        }
    }

    private void MarkDerivable()
    {
        // Why a printed contract member starts out of the set: its callers must then stay blocked, as for any member that cannot be derived.
        foreach (var member in _members.Values)
        {
            member.Derivable = !member.IsPrintedContract(_policy) && !_nothingInCommon.Contains(member) && !_outsideRoot.ContainsKey(member) && !_belowBands.ContainsKey(member) && !_nameBlocked.ContainsKey(member);
        }

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var member in _members.Values.Where(member => member.Derivable))
            {
                if (!StillDerivable(member))
                {
                    member.Derivable = false;
                    changed = true;
                }
            }
        }
    }

    // Why the overrides count for a member with a body too: it is a contract for them (FDW065 holds each override inside its list), so it is
    // derivable only when its own body is and every override the solution holds is declared or derivable.
    private bool StillDerivable(Member member)
    {
        if (member.IsFollower)
        {
            return InterfacesHaveLists(member);
        }

        if (member.IsOpenOverride)
        {
            return RootHasList(member);
        }

        if (member.UsesBands)
        {
            return member.ImplementationCount >= MinimumImplementationsForBands &&
                   (!member.HasBody || Evaluate(member, callee => IsDerivable(callee) ? ResultCodeSet.Empty : null) is not null) &&
                   member.Implementations.All(implementation => EvidenceKnown(implementation, member.Symbols));
        }

        if (!member.HasBody)
        {
            return member.Implementations.Length > 0 && OverridesKnown(member);
        }

        return Evaluate(member, callee => IsDerivable(callee) ? ResultCodeSet.Empty : null) is not null && OverridesKnown(member);
    }

    // Why evidence and not the list: the bands of a root come from what the bodies below it return, never from the lists written on them. An
    // open override's list is its root's, so a root derived from the lists of its overrides would wait on them while they wait on it.
    private bool EvidenceKnown(IMethodSymbol implementation, ResultCodeSymbols symbols) =>
        Lookup(implementation) is { } member
            ? !member.HasBody || Evaluate(member, callee => IsDerivable(callee) ? ResultCodeSet.Empty : null) is not null
            : Declared(implementation, symbols) is not null;

    private ResultCodeSet? EvidenceOf(IMethodSymbol implementation, ResultCodeSymbols symbols) =>
        Lookup(implementation) is { } member
            ? (member.HasBody ? Evaluate(member, ListOf) : ResultCodeSet.Empty)
            : Declared(implementation, symbols);

    // The root of an override has a list when it declares one (by hand, in this solution or in an assembly the solve does not hold, where
    // the attribute is read from metadata) or the solve derives one.
    private bool RootHasList(Member member) => Declared(member.Root, member.Symbols) is not null || IsDerivable(member.Root);

    private ResultCodeSet? RootList(Member member) =>
        Declared(member.Root, member.Symbols) ?? (Lookup(member.Root) is { Derivable: true } root ? root.List : null);

    // A class member that implements interface members is bounded by each of them (DeclaredResultCodes.Bounds), so it takes what they have in
    // common; it has a list as soon as every one of them has one, declared by hand or derived in this solve.
    private bool InterfacesHaveLists(Member member) =>
        member.InterfaceMembers.All(contract => Declared(contract, member.Symbols) is not null || IsDerivable(contract));

    private ResultCodeSet? CommonBands(Member member)
    {
        ResultCodeSet? common = null;
        foreach (var contract in member.InterfaceMembers)
        {
            if ((Declared(contract, member.Symbols) ?? (Lookup(contract) is { Derivable: true } solved ? solved.List : null)) is not { } list)
            {
                return null;
            }

            common = common is null ? list : common.Intersect(list);
        }

        return common;
    }

    // Why a pass more: a follower whose interfaces share no band is printed, and what waits on it waits as for any member not derived.
    private bool DropFollowersWithNothingInCommon()
    {
        var dropped = false;
        foreach (var member in _members.Values.Where(member => member.IsFollower && member.Derivable && member.List is { IsEmpty: true }))
        {
            dropped |= _nothingInCommon.Add(member);
        }

        return dropped;
    }

    // Why before the lists and before the numbers below the failure bands are read: which parameters a member forwards is a property of its body
    // and of the names its callees declare, not of any list, and a caller that hands a lambda to a callee is read through the argument only once
    // the callee's names are known (FDW-5881). The pass repeats until no member's names change: a member that hands a lambda to a callee forwards
    // a parameter the lambda calls only when that callee's names are known, and they grow. Then each member's names are held to the member it
    // replaces, so nothing is written that FDW065 would refuse.
    private void FindNames()
    {
        var withBodies = _members.Values.Where(member => member.HasBody).ToList();
        bool changed;
        do
        {
            changed = false;
            foreach (var member in withBodies)
            {
                var collected = new List<string>();
                var collections = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);

                // Why ListOrItsArguments: no list is solved yet, so a callee of this run that names parameters is read as one with an empty list, and
                // what the member hands it is read; with ListOf alone a parameter passed on to such a callee was never found (FDW-6170, r109).
                var reader = Reader(member, null, null, ListOrItsArguments);
                reader.Collected = collected;
                reader.CollectedCollections = collections;
                foreach (var expression in ResultDealing.ReturnedExpressions(member.Syntax))
                {
                    reader.OfReturn(expression, member.Symbol);
                }

                var names = member.Symbol.Parameters.Where(parameter => collected.Contains(parameter.Name, StringComparer.Ordinal)).Select(parameter => parameter.Name).ToList();
                member.Collections = collections;
                if (!names.SequenceEqual(member.Names, StringComparer.Ordinal))
                {
                    member.Names = names;
                    changed = true;
                }
            }
        }
        while (changed);

        foreach (var member in _members.Values.OrderBy(member => Depth(member.Symbol)))
        {
            HoldNamesToTheMemberAbove(member);
        }
    }

    private static int Depth(IMethodSymbol symbol)
    {
        var depth = 0;
        for (var overridden = symbol.OverriddenMethod; overridden is not null; overridden = overridden.OverriddenMethod)
        {
            depth++;
        }

        return depth;
    }

    // Why the position and not the name: an override may call a parameter something else, and FDW065 compares by position. Why the nearest
    // overridden member and every interface member: those are the members FDW065 holds the declaration to. An open override takes the names of
    // the member it replaces whole (FDW-5881: it copies its root's declaration with its bands); any other member keeps the names its body
    // forwards, if the member above names them too, and is left unwritten when it does not.
    private void HoldNamesToTheMemberAbove(Member member)
    {
        var above = new List<IMethodSymbol>();
        if (member.Symbol.OverriddenMethod is { } overridden)
        {
            above.Add(overridden);
        }

        above.AddRange(member.InterfaceMembers);
        if (above.Count == 0)
        {
            return;
        }

        var allowed = above.Select(bound => NamedAt(bound, member.Symbols)).Aggregate((left, right) => [.. left.Intersect(right)]);
        var forwarded = member.Names.Select(name => member.Symbol.Parameters.First(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal)).Ordinal).ToList();
        var missing = forwarded.Where(position => !allowed.Contains(position)).ToList();
        if (missing.Count > 0)
        {
            _nameBlocked[member] = "it returns what the argument handed to " + string.Join(", ", missing.Select(position => "'" + member.Symbol.Parameters[position].Name + "'")) +
                                   " carries, and " + (member.Symbol.IsOverride ? "its root " : "an interface member it implements, ") +
                                   string.Join(", ", above.Where(bound => !missing.All(position => NamedAt(bound, member.Symbols).Contains(position))).Select(bound => bound.ToDisplayString())) +
                                   " does not name it: an override or an implementation declares only what the member it replaces declares";
            member.Names = [];
            return;
        }

        if (member.IsOpenOverride)
        {
            member.Names = [.. allowed.Select(position => member.Symbol.Parameters[position].Name)];
        }
    }

    // The positions a member above names: the ones it declares and the ones this solve is about to declare on it.
    private List<int> NamedAt(IMethodSymbol bound, ResultCodeSymbols symbols)
    {
        var positions = DeclaredResultCodes.NamedPositions(bound, symbols);
        if (Lookup(bound) is { } solved)
        {
            foreach (var name in solved.Names)
            {
                if (bound.Parameters.FirstOrDefault(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal)) is { } parameter && !positions.Contains(parameter.Ordinal))
                {
                    positions.Add(parameter.Ordinal);
                }
            }
        }

        return positions;
    }

    private List<string> NamesOf(IMethodSymbol method) => Lookup(method) is { } member ? member.Names : [];

    private Dictionary<string, INamedTypeSymbol> CollectionsOf(IMethodSymbol method) =>
        Lookup(method) is { } member ? member.Collections : new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);

    // Why a callee that names parameters is read here as one with an empty list: the lambda handed to it is the caller's own code, and a failure
    // below the failure numbers inside it is the caller's, whether or not the callee has a list yet. Only the numbers below the bands are
    // collected from this reading, so what the call carries is not used (FDW-5881).
    private ResultCodeSet? ListOrItsArguments(IMethodSymbol callee)
    {
        if (ListOf(callee) is { } list)
        {
            return list;
        }

        return NamesOf(callee).Count > 0 ? ResultCodeSet.Empty : null;
    }

    // Why before anything is solved: a failed result built from a number below 20000 is not a failure's number, so no list can carry it, and a list
    // written for the member from its other returns would omit a failure it returns, which the runner never takes back (FDW-6004: run 13 wrote two
    // such lists from named codes). The reading is independent of any list, so it is done once; a member found here is never derivable, whatever
    // kind it is (a follower or an open override takes its list from above, and its own body still returns such a failure), and the analyzer's own
    // fix, which cannot follow the return either, writes nothing for it.
    private void FindFailuresBelowTheFailureBands()
    {
        foreach (var member in _members.Values.Where(member => member.HasBody))
        {
            var below = new List<string>();

            var reader = Reader(member, null, null, ListOrItsArguments);
            reader.BelowFailureBands = below;
            foreach (var expression in ResultDealing.ReturnedExpressions(member.Syntax))
            {
                reader.OfReturn(expression, member.Symbol);
            }

            if (below.Count > 0)
            {
                _belowBands[member] = [.. below.Distinct(StringComparer.Ordinal)];
            }
        }
    }

    // Why a pass more: a list written on a member lies inside the list of each member above it (the base member it overrides and each interface
    // member it implements, as DeclaredResultCodes.Bounds finds them), or FDW065 refuses it (FDW-5993: run 13 wrote three that fell outside a hand
    // list or a follower's list). A root whose list is built from the evidence under it holds that evidence, so only a member below a list that
    // does not come from it is caught. It is left unwritten, with the codes and the list in its blocker; nothing is widened from here.
    private bool DropMembersOutsideTheListAboveThem()
    {
        var dropped = false;
        foreach (var member in _members.Values.Where(member => member.Derivable && member.List is not null).ToList())
        {
            var outside = BoundsOf(member).Where(bound => !bound.Codes.Covers(member.List!)).ToList();
            if (outside.Count == 0)
            {
                continue;
            }

            _outsideRoot[member] = string.Join(
                "; ",
                outside.Select(bound => "its list " + member.List!.ToText() + " is outside " + bound.Codes.ToText() + ", the list of " + bound.Member.ToDisplayString()));
            dropped = true;
        }

        return dropped;
    }

    // The lists that bound a member: the nearest member it overrides that has one, and each interface member it implements that has one, a
    // list being the one declared (by hand, in this solution or in metadata) or the one the solve gave it.
    private List<(IMethodSymbol Member, ResultCodeSet Codes)> BoundsOf(Member member)
    {
        var bounds = new List<(IMethodSymbol Member, ResultCodeSet Codes)>();
        for (var overridden = member.Symbol.OverriddenMethod; overridden is not null; overridden = overridden.OverriddenMethod)
        {
            if (ListAbove(overridden, member.Symbols) is { } fromBase)
            {
                bounds.Add((overridden, fromBase));
                break;
            }
        }

        foreach (var contract in member.InterfaceMembers)
        {
            if (ListAbove(contract, member.Symbols) is { } fromInterface)
            {
                bounds.Add((contract, fromInterface));
            }
        }

        return bounds;
    }

    private ResultCodeSet? ListAbove(IMethodSymbol above, ResultCodeSymbols symbols) => Declared(above, symbols) ?? ListOf(above);

    private bool OverridesKnown(Member member) =>
        member.Implementations.All(implementation => Declared(implementation, member.Symbols) is not null || IsDerivable(implementation));

    private bool IsDerivable(IMethodSymbol symbol) => Lookup(symbol) is { Derivable: true };

    // Why a loaded member is never declared when refreshing: its written list is the stale one, and what it holds now is what this solve works out.
    private ResultCodeSet? Declared(IMethodSymbol method, ResultCodeSymbols symbols) => Superseded(method) ? null : DeclaredResultCodes.ForReturns(method, symbols);

    private bool Superseded(IMethodSymbol method) => _refreshing && Lookup(method) is not null;

    // The reading of a member's returns; in a refresh a loaded callee is read from the provisional list alone (ResultReturnCodes.Superseded).
    private ResultReturnCodes Reader(Member member, List<string>? reasons, List<string>? assemblies, Func<IMethodSymbol, ResultCodeSet?> provisional) =>
        new(member.Model, member.Symbols, reasons, assemblies, provisional, _cancellationToken) { Superseded = Superseded, NamesOf = NamesOf, CollectionsOf = CollectionsOf };

    private void SolveLists()
    {
        foreach (var member in _members.Values.Where(member => member.Derivable))
        {
            member.List = ResultCodeSet.Empty;
        }

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var member in _members.Values.Where(member => member.Derivable))
            {
                if (Worked(member) is { } codes && !member.List!.Covers(codes))
                {
                    member.List = member.List!.Union(codes);
                    changed = true;
                }
            }
        }
    }

    // The body's codes (none for a member with no body) united with the codes of the overrides or implementations; null when either is not known yet.
    private ResultCodeSet? Worked(Member member)
    {
        if (member.IsFollower)
        {
            return CommonBands(member);
        }

        if (member.IsOpenOverride)
        {
            return RootList(member);
        }

        if (member.UsesBands)
        {
            return BandsOf(member);
        }

        var body = member.HasBody ? Evaluate(member, ListOf) : ResultCodeSet.Empty;
        var implementations = UnionOfImplementations(member);
        if (body is null || implementations is null)
        {
            return null;
        }

        return body.Union(implementations);
    }

    // The bands of a root: band 9 and the bands of the evidence of its own body and of every override below it.
    private ResultCodeSet? BandsOf(Member member)
    {
        var codes = member.HasBody ? Evaluate(member, ListOf) : ResultCodeSet.Empty;
        foreach (var implementation in member.Implementations)
        {
            if (codes is null || EvidenceOf(implementation, member.Symbols) is not { } evidence)
            {
                return null;
            }

            codes = codes.Union(evidence);
        }

        return codes?.Bands(UnexpectedFailureBand);
    }

    private ResultCodeSet? ListOf(IMethodSymbol callee) =>
        Lookup(callee) is { Derivable: true } member ? member.List : null;

    private ResultCodeSet? UnionOfImplementations(Member member)
    {
        var all = ResultCodeSet.Empty;
        foreach (var implementation in member.Implementations)
        {
            var list = Declared(implementation, member.Symbols) ?? ListOf(implementation);
            if (list is null)
            {
                return null;
            }

            all = all.Union(list);
        }

        return all;
    }

    // The codes the returns of a method with a body carry, with the given lists for the callees that declare none; null when one
    // return cannot be followed.
    private ResultCodeSet? Evaluate(Member member, Func<IMethodSymbol, ResultCodeSet?> provisional)
    {
        var reader = Reader(member, null, null, provisional);
        var carried = ResultCodeSet.Empty;
        foreach (var expression in ResultDealing.ReturnedExpressions(member.Syntax))
        {
            if (reader.OfReturn(expression, member.Symbol) is not { } codes)
            {
                return null;
            }

            carried = carried.Union(codes);
        }

        return carried;
    }

    private SolvedLists Result()
    {
        var solved = ImmutableDictionary.CreateBuilder<Diagnostic, Diagnostic>();
        var members = ImmutableArray.CreateBuilder<ResultCodeFixMember>();
        var refused = ImmutableHashSet.CreateBuilder<Diagnostic>();
        var onType = MembersWrittenOnTheirType();
        foreach (var member in _members.Values.OrderBy(member => member.Symbol.ToDisplayString(), StringComparer.Ordinal))
        {
            if (!member.Derivable)
            {
                // Why only a contract: the analyzer's own list for a plain method is exact for its body, so if the solver cannot derive it
                // the miss is the solver's and the analyzer's list is right to write; for a member that can be replaced it is the body's
                // alone, narrower than the contract, and writing it recreates FDW065 on every override.
                if (member.IsContract || _outsideRoot.ContainsKey(member) || _belowBands.ContainsKey(member))
                {
                    refused.Add(member.Diagnostic);
                }

                members.Add(Unwritten(member));
                continue;
            }

            var text = member.List!.ToText();
            var properties = member.Diagnostic.Properties.SetItem(ResultCodeFixProperties.Carried, text);
            var declared = DeclaredResultCodes.NamedParameters(member.Symbol, member.Symbols);
            if (member.Names.Where(name => !declared.Contains(name, StringComparer.Ordinal)).ToList() is { Count: > 0 } toName)
            {
                properties = properties.SetItem(ResultCodeFixProperties.Arguments, string.Join(";", toName.Select(name => Written(member, name))));
            }

            solved[member.Diagnostic] = Diagnostic.Create(
                new DiagnosticDescriptor("FDW066", "solved", "solved", "Usage", DiagnosticSeverity.Info, isEnabledByDefault: true),
                member.Diagnostic.Location,
                additionalLocations: null,
                onType.Contains(member) ? properties.SetItem(ResultCodeFixProperties.TypeLevel, "true") : properties,
                messageArgs: []);

            members.Add(new ResultCodeFixMember(
                member.Symbol.ToDisplayString(),
                member.Kind,
                member.ProjectName,
                member.FilePath,
                text,
                true,
                member.Implementations.Length,
                member.OutsideImplementerPossible,
                ResultCodeFixBlocker.None,
                [],
                0,
                0,
                null,
                SitesOfWritten(member),
                ForwardersOf(member),
                EvidenceOutside(member),
                TypeShapeOf(member)));
        }

        return new SolvedLists(solved.ToImmutable(), members.ToImmutable(), refused.ToImmutable());
    }

    // Why the type: a type-level list is the default of the members that declare none (DeclaredResultCodes.Own), so where every result-returning
    // member of a type without a list of its own takes the same bands the decision is one attribute on the type, and a member added later takes
    // it too; FDW065 then holds its implementers to those bands. A type is written once when it is a single declaration, it has at least two
    // such members, and each is a solved contract member with one list; anything else is written member by member.
    private HashSet<Member> MembersWrittenOnTheirType()
    {
        var flagged = new HashSet<Member>();
        foreach (var group in _members.Values.Where(member => member.Derivable && member.UsesBands && member.Names.Count == 0).GroupBy<Member, INamedTypeSymbol>(member => member.Symbol.ContainingType.OriginalDefinition, SymbolEqualityComparer.Default))
        {
            if (group.Key.DeclaringSyntaxReferences.Length != 1)
            {
                continue;
            }

            var symbols = group.First().Symbols;
            var candidates = group.Key.GetMembers().OfType<IMethodSymbol>()
                .Where(method => method.MethodKind == MethodKind.Ordinary && symbols.IsUnion(method.ReturnType) && !symbols.IsMachinery(method) && DeclaredResultCodes.Of(method, symbols) is null)
                .Select(Lookup)
                .ToList();
            if (candidates.Count >= 2 &&
                candidates.All(candidate => candidate is { Derivable: true, UsesBands: true, Names.Count: 0 }) &&
                candidates.Select(candidate => candidate!.List!.ToText()).Distinct(StringComparer.Ordinal).Count() == 1)
            {
                flagged.UnionWith(candidates.Select(candidate => candidate!));
            }
        }

        return flagged;
    }

    private ResultCodeFixMember Unwritten(Member member)
    {
        var sites = new List<string>();
        var (blocker, detail) = Why(member, sites);
        var (known, total, bands) = EvidenceSoFar(member);
        return new ResultCodeFixMember(
            member.Symbol.ToDisplayString(),
            member.Kind,
            member.ProjectName,
            member.FilePath,
            null,
            false,
            member.Implementations.Length,
            member.OutsideImplementerPossible,
            blocker,
            detail,
            known,
            total,
            bands,
            [.. sites.Distinct(StringComparer.Ordinal)],
            ForwardersOf(member),
            EvidenceOutside(member),
            TypeShapeOf(member));
    }

    // What a person who decides a contract reads: of the FDW members in its chain (its own body and every implementation or override), how
    // many have evidence yet, and the bands that evidence gives with band 9. A member whose evidence is not known is not in the bands, so
    // the bands are a floor, never a decision.
    private (int Known, int Total, string? Bands) EvidenceSoFar(Member member)
    {
        if (!member.IsRoot)
        {
            return (0, 0, null);
        }

        var codes = ResultCodeSet.Empty;
        var known = 0;
        if (member.HasBody && Evaluate(member, ListOf) is { } body)
        {
            known++;
            codes = codes.Union(body);
        }

        foreach (var implementation in member.Implementations)
        {
            if (EvidenceOf(implementation, member.Symbols) is { } evidence)
            {
                known++;
                codes = codes.Union(evidence);
            }
        }

        // Why bands only for a root an outside package can implement: a closed-world member is not given whole bands, its list is the exact
        // union of its implementations, so k of n says how much of that is known and there are no bands to show.
        return (known, member.ImplementationCount, member.UsesBands ? codes.Bands(UnexpectedFailureBand).ToText() : null);
    }

    // Why the reading is run again: the fixed point only says a member is out, and the reasons the analyzer's own reading gives (the
    // callee that declares nothing and its assembly, the return it cannot follow) are what the person who reads the report needs.
    private (ResultCodeFixBlocker Blocker, IReadOnlyList<string> Detail) Why(Member member, List<string> sites)
    {
        if (_belowBands.TryGetValue(member, out var below))
        {
            return (ResultCodeFixBlocker.FailureNumberBelowFailureBands, below);
        }

        if (_outsideRoot.TryGetValue(member, out var outsideRoot))
        {
            return (ResultCodeFixBlocker.EvidenceOutsideRootList, [outsideRoot]);
        }

        if (_nameBlocked.TryGetValue(member, out var nameBlocked))
        {
            return (ResultCodeFixBlocker.ReturnCannotBeFollowed, [nameBlocked]);
        }

        if (member.IsPrintedContract(_policy))
        {
            return (ResultCodeFixBlocker.ContractMemberPrintedOnly, ["an outside implementer can implement it, and the policy is to print it only"]);
        }

        if (member.IsFollower && WhyFollowerHasNoList(member) is { } follower)
        {
            return follower;
        }

        if (member.IsOpenOverride && !RootHasList(member))
        {
            return (ResultCodeFixBlocker.RootHasNoList, ["its root " + member.Root.ToDisplayString() + " declares no list, and none was derived"]);
        }

        if (member.UsesBands && member.ImplementationCount < MinimumImplementationsForBands)
        {
            return (ResultCodeFixBlocker.NoImplementationDerived, [
                "fewer than " + MinimumImplementationsForBands.ToString(System.Globalization.CultureInfo.InvariantCulture) + " FDW implementations (" +
                member.ImplementationCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " seen, the body of an overridable member counting as one): a contract is written only where they agree"]);
        }

        if (!member.HasBody)
        {
            return (ResultCodeFixBlocker.NoImplementationDerived, [member.Implementations.Length == 0 ? "no implementation or override is visible" : "an implementation it can see is not derived"]);
        }

        var reasons = new List<string>();
        var assemblies = new List<string>();
        var missed = new List<IMethodSymbol>();
        var unfollowed = new List<string>();
        var stored = new List<string>();
        var reader = Reader(member, reasons, assemblies, callee => Provisional(callee, missed));
        reader.Sites = sites;
        reader.UnfollowedArguments = unfollowed;
        reader.StoredDelegates = stored;
        foreach (var expression in ResultDealing.ReturnedExpressions(member.Syntax))
        {
            reader.OfReturn(expression, member.Symbol);
        }

        var detail = reasons.Distinct(StringComparer.Ordinal).ToList();
        detail.AddRange(missed.Distinct(SymbolEqualityComparer.Default).OfType<IMethodSymbol>().Select(Identity));
        if (reasons.Count == 0 && member.Overridable && !OverridesKnown(member))
        {
            return (ResultCodeFixBlocker.NoImplementationDerived, ["an override it can see is neither declared nor derived"]);
        }

        return (BlockerOf(assemblies, unfollowed, stored), detail);
    }

    // Why this order: a callee that declares nothing is the one reason a run can mend by including its project; an argument that cannot be followed
    // and a delegate that is not a parameter are the domain's to mend, and they say so (FDW-5881).
    private static ResultCodeFixBlocker BlockerOf(List<string> assemblies, List<string> unfollowed, List<string> stored)
    {
        if (assemblies.Count > 0)
        {
            return ResultCodeFixBlocker.CalleeDeclaresNothing;
        }

        if (unfollowed.Count > 0)
        {
            return ResultCodeFixBlocker.ArgumentCannotBeFollowed;
        }

        return stored.Count > 0 ? ResultCodeFixBlocker.DelegateIsNotAParameter : ResultCodeFixBlocker.ReturnCannotBeFollowed;
    }

    private ResultCodeSet? Provisional(IMethodSymbol callee, List<IMethodSymbol> missed)
    {
        if (IsDerivable(callee))
        {
            return ResultCodeSet.Empty;
        }

        missed.Add(callee);
        return null;
    }

    // Why the identity is printed: a member blocked by a callee the same solve wrote means the callee symbol the reading met is not the
    // key the member was stored under (FDW-5794, whole-solution run 4). This says what the reading met, and what the solved member of the
    // same type, name and assembly is, so the difference is read and not guessed.
    private string Identity(IMethodSymbol callee)
    {
        var assembly = callee.ContainingAssembly;
        var met = (callee.Locations.Any(location => location.IsInSource) ? "a source symbol" : "a metadata symbol") + " of assembly " + (assembly?.Identity.ToString() ?? string.Empty);
        var found = _members.Values.Select(candidate => candidate.Symbol).FirstOrDefault(key =>
            string.Equals(key.Name, callee.Name, StringComparison.Ordinal) &&
            string.Equals(key.ContainingType.Name, callee.ContainingType.Name, StringComparison.Ordinal) &&
            string.Equals(key.ContainingAssembly?.Name, assembly?.Name, StringComparison.Ordinal));
        if (found is null)
        {
            return "identity: the reading met " + callee.ToDisplayString() + ", " + met + "; no solved member has that type, name and assembly";
        }

        return "identity: the reading met " + callee.ToDisplayString() + ", " + met + "; the solved member of that type, name and assembly is " + found.ToDisplayString() +
               ", " + (found.Locations.Any(location => location.IsInSource) ? "a source symbol" : "a metadata symbol") + " of assembly " + (found.ContainingAssembly?.Identity.ToString() ?? string.Empty) +
               "; same symbol " + Yes(SymbolEqualityComparer.Default.Equals(found, callee)) + "; same assembly object " + Yes(ReferenceEquals(found.ContainingAssembly, assembly)) +
               "; solved member derivable " + Yes(Lookup(found) is { Derivable: true });
    }

    // Why a written member has sites too: a call the reading follows but cannot state a code for is listed in the report with its file and line.
    private IReadOnlyList<string> SitesOfWritten(Member member)
    {
        var sites = new List<string>();
        var reader = Reader(member, null, null, ListOf);
        reader.Sites = sites;
        foreach (var expression in ResultDealing.ReturnedExpressions(member.Syntax))
        {
            reader.OfReturn(expression, member.Symbol);
        }

        return [.. sites.Distinct(StringComparer.Ordinal)];
    }

    // What the member's containing type is, for the people who decide whether it is a contract or should be sealed.
    private static string TypeShapeOf(Member member)
    {
        var type = member.Symbol.ContainingType;
        if (type.TypeKind == TypeKind.Interface)
        {
            return "an interface";
        }

        return type.IsSealed ? "a sealed class" : type.IsAbstract ? "an abstract class" : "a class with virtual members";
    }

    private static string Yes(bool value) => value ? "yes" : "no";

    // How a name goes to the editor: a string parameter as name=Collection, the collection named as the member's file sees it, because the
    // attribute is written on the member's declaration (FDW-6170); any other parameter by its name alone.
    private static string Written(Member member, string name) =>
        member.Collections.TryGetValue(name, out var collection)
            ? name + "=" + collection.ToMinimalDisplayString(member.Model, member.Syntax.SpanStart)
            : name;

    // Why a class member that follows its interfaces is not written: they share no band, or one of them has no list yet. Null when neither.
    private (ResultCodeFixBlocker Blocker, IReadOnlyList<string> Detail)? WhyFollowerHasNoList(Member member)
    {
        if (_nothingInCommon.Contains(member))
        {
            return (ResultCodeFixBlocker.NoCommonBands, ["the interface members it implements declare no band in common: " + InterfaceNames(member.InterfaceMembers)]);
        }

        if (InterfacesHaveLists(member))
        {
            return null;
        }

        return (ResultCodeFixBlocker.InterfaceHasNoList, [
            "an interface member it implements declares no list, and none was derived: " +
            InterfaceNames(member.InterfaceMembers.Where(contract => Declared(contract, member.Symbols) is null && !IsDerivable(contract)))]);
    }

    private static string InterfaceNames(IEnumerable<IMethodSymbol> members) =>
        string.Join(", ", members.Select(contract => contract.ContainingType.Name + "." + contract.Name));

    // What lies outside a member's own list, written once, reported, never repaired: the failure messages of a taken or copied list's own body whose
    // codes the list does not hold (the measured list of messages numbered in a band their contract does not declare), and every implementation or
    // override the solution holds whose list (declared by hand, or the evidence of its body) the list does not hold (FDW-5993).
    private IReadOnlyList<string> EvidenceOutside(Member member) =>
        member.List is { } declared ? [.. OutsideInItsBody(member, declared), .. OutsideBelowIt(member, declared)] : [];

    private IReadOnlyList<string> OutsideInItsBody(Member member, ResultCodeSet declared)
    {
        if (!member.HasBody || !(member.IsFollower || member.IsOpenOverride))
        {
            return [];
        }

        var messages = new List<(int Code, string Message)>();
        var reader = Reader(member, null, null, ListOf);
        reader.Messages = messages;
        foreach (var expression in ResultDealing.ReturnedExpressions(member.Syntax))
        {
            reader.OfReturn(expression, member.Symbol);
        }

        return
        [
            .. messages.Distinct()
                .Where(message => !declared.Contains(message.Code))
                .Select(message => message.Code.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + message.Message + ", band " +
                                   (message.Code / 10000).ToString(System.Globalization.CultureInfo.InvariantCulture) + ", declared " + declared.ToText()),
        ];
    }

    // Why not for a root of bands: its list is built from the evidence under it, so nothing below it can be outside.
    private List<string> OutsideBelowIt(Member member, ResultCodeSet declared)
    {
        if (member.UsesBands)
        {
            return [];
        }

        var outside = new List<string>();
        foreach (var implementation in member.Implementations)
        {
            var list = Declared(implementation, member.Symbols) ?? (Lookup(implementation) is { HasBody: true } below ? Evaluate(below, ListOf) : null);
            if (list is null || declared.Covers(list))
            {
                continue;
            }

            outside.Add(implementation.ToDisplayString() + " " + declared.Missing(list).ToText() + ", " + BandsText(declared.Missing(list)) + ", outside " + declared.ToText());
        }

        return outside;
    }

    private static string BandsText(ResultCodeSet codes)
    {
        var bands = codes.ToText().Split(';')
            .Select(range => int.Parse(range.Split('-')[0], System.Globalization.CultureInfo.InvariantCulture) / 10000)
            .Distinct()
            .Select(band => band.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .ToList();
        return (bands.Count == 1 ? "band " : "bands ") + string.Join(", ", bands);
    }

    // The explicit interface implementations whose body calls a root: it is a hook behind an interface, not an implementation of one, so it
    // stays a root; the call is not followed (the report counts them).
    private IReadOnlyList<string> ForwardersOf(Member hook)
    {
        if (_forwarders is null)
        {
            _forwarders = new Dictionary<Member, List<string>>();
            foreach (var forwarder in _members.Values.Where(candidate => candidate.HasBody && candidate.Symbol.MethodKind == MethodKind.ExplicitInterfaceImplementation))
            {
                foreach (var invocation in forwarder.Syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (forwarder.Model.GetSymbolInfo(invocation, _cancellationToken).Symbol is IMethodSymbol callee &&
                        Lookup(callee) is { IsRoot: true } target)
                    {
                        if (!_forwarders.TryGetValue(target, out var names))
                        {
                            _forwarders[target] = names = [];
                        }

                        names.Add(forwarder.Symbol.ToDisplayString());
                    }
                }
            }
        }

        return _forwarders.TryGetValue(hook, out var found) ? [.. found.Distinct(StringComparer.Ordinal)] : [];
    }

    private sealed class Member(Diagnostic diagnostic, IMethodSymbol symbol, MethodDeclarationSyntax syntax, SemanticModel model, ResultCodeSymbols symbols)
    {
        public Diagnostic Diagnostic { get; } = diagnostic;

        public IMethodSymbol Symbol { get; } = symbol;

        public MethodDeclarationSyntax Syntax { get; } = syntax;

        public SemanticModel Model { get; } = model;

        public ResultCodeSymbols Symbols { get; } = symbols;

        public bool HasBody => Syntax.Body is not null || Syntax.ExpressionBody is not null;

        public bool Overridable => ContractMembers.IsOverridable(Symbol);

        // The member an override replaces, at the end of its chain: the contract. An override is bounded by it (FDW065) and, where an outside
        // package can override it again, declares its bands unchanged.
        public IMethodSymbol Root
        {
            get
            {
                var root = Symbol;
                while (root.OverriddenMethod is { } replaced)
                {
                    root = replaced;
                }

                return root;
            }
        }

        // The interface members this member implements, found as DeclaredResultCodes.Bounds finds them (the interfaces of its type, and what the type
        // implements each with), never by name: a member of the same name that implements nothing is not one of them.
        public List<IMethodSymbol> InterfaceMembers => _interfaceMembers ??= FindInterfaceMembers();

        // A class member an outside package can override that implements interface members: FDW065 bounds it by each of them, so it takes their
        // bands (the bands common to all). It is a root, with no override above it.
        public bool IsFollower => IsRoot && OutsideImplementerPossible && Symbol.ContainingType.TypeKind != TypeKind.Interface && InterfaceMembers.Count > 0;

        private List<IMethodSymbol> FindInterfaceMembers()
        {
            var found = new List<IMethodSymbol>();
            var type = Symbol.ContainingType;
            if (type.TypeKind == TypeKind.Interface)
            {
                return found;
            }

            foreach (var contract in type.AllInterfaces)
            {
                foreach (var candidate in contract.GetMembers(Symbol.Name).OfType<IMethodSymbol>())
                {
                    if (SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(candidate), Symbol))
                    {
                        found.Add(candidate);
                    }
                }
            }

            return found;
        }

        // An override an outside package can override again (non-sealed, in a non-sealed type, public or protected on a public type).
        public bool IsOpenOverride => HasBody && Symbol.IsOverride && Overridable && ContractMembers.CanBeImplementedOutside(Symbol);

        // An override nobody outside can override: an implementation, exact.
        public bool IsClosedOverride => HasBody && Symbol.IsOverride && !IsOpenOverride;

        public ResultCodeFixMemberKind Kind
        {
            get
            {
                if (IsFollower)
                {
                    return ResultCodeFixMemberKind.InterfaceFollower;
                }

                if (!HasBody)
                {
                    return Symbol.ContainingType.TypeKind == TypeKind.Interface ? ResultCodeFixMemberKind.Interface : ResultCodeFixMemberKind.Abstract;
                }

                if (IsOpenOverride)
                {
                    return ResultCodeFixMemberKind.OpenOverride;
                }

                if (IsClosedOverride)
                {
                    return ResultCodeFixMemberKind.ClosedOverride;
                }

                return Overridable ? ResultCodeFixMemberKind.Overridable : ResultCodeFixMemberKind.Method;
            }
        }

        // A contract is a member another type can replace or implement, with a body or not.
        public bool IsContract => !HasBody || Overridable;

        public bool OutsideImplementerPossible => IsContract && ContractMembers.CanBeImplementedOutside(Symbol);

        // Why the root: the contract is the member that replaces nothing (an interface member, an abstract member, a virtual member that is not
        // itself an override). An override is an implementation of it: FDW065 bounds an override by the member it replaces, and its own list is
        // exact. Were an override a contract too, it would be one with a single implementation, never written, and it would keep its base from
        // being derived, since a base is derived only once its overrides are.
        public bool IsRoot => !HasBody || (Overridable && !Symbol.IsOverride);

        // A contract an outside implementer can implement declares bands; a closed-world member, and an override, keep the exact union.
        public bool UsesBands => IsRoot && OutsideImplementerPossible && !IsFollower;

        // The implementations seen, and the body of an overridable member as one more.
        public int ImplementationCount => Implementations.Length + (HasBody ? 1 : 0);

        public string ProjectName => Model.Compilation.AssemblyName ?? string.Empty;

        public string FilePath => Syntax.SyntaxTree.FilePath;

        public bool IsPrintedContract(ContractMemberPolicy policy) => policy == ContractMemberPolicy.Print && UsesBands;

        public ImmutableArray<IMethodSymbol> Implementations { get; set; } = [];

        public bool Derivable { get; set; }

        public ResultCodeSet? List { get; set; }

        // The parameters of this member that the argument's codes are returned for: the ones its body forwards, held to the member it replaces
        // (FDW-5881). Written as [ReturnsCodesOfArgument] besides the list, minus the names the member declares already.
        public List<string> Names { get; set; } = [];

        // The collection each string parameter among the names is looked up in (FDW-6170), written as the attribute's Collection.
        public Dictionary<string, INamedTypeSymbol> Collections { get; set; } = new(StringComparer.Ordinal);

        private List<IMethodSymbol>? _interfaceMembers;
    }
}
