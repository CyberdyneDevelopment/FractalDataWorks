#!/usr/bin/env python3
"""Pass 9: RESULTCODE-RENUMBERING.md, the readable half of the table (FDW-6016 deliverables 3 to 6).

Usage:  summary.py [--out DIR] [--tables DIR]     (after table.py and who.py)

Everything numeric in the file is computed here from the tables; the prose around it is this file's own text."""
import argparse, csv, json, os, re
from collections import Counter, defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
ap = argparse.ArgumentParser()
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
ap.add_argument('--tables', default=os.path.abspath(os.path.join(HERE, '..', '..', '..')))
a = ap.parse_args()
OUT, TABLES = os.path.abspath(a.out), os.path.abspath(a.tables)
rd = lambda n: list(csv.DictReader(open(os.path.join(TABLES, n), newline=''), delimiter='\t'))
rows = rd('RESULTCODE-RENUMBERING.tsv')
left = rd('RESULTCODE-RENUMBERING-left.tsv')
who = {w['row']: w for w in json.load(open(os.path.join(OUT, 'who.json')))}
state = json.load(open(os.path.join(OUT, 'table-state.json')))
registry = json.load(open(os.path.join(OUT, 'registry.json')))
usage = json.load(open(os.path.join(OUT, 'usage.json')))

L = []
def p(s=''):
    L.append(s)

def table(head, body):
    p('| ' + ' | '.join(head) + ' |')
    p('|' + '|'.join('---' for _ in head) + '|')
    for b in body:
        p('| ' + ' | '.join(str(x) for x in b) + ' |')
    p()

moves = [r for r in rows if r['status'] == 'move']
unclear = [r for r in rows if r['status'] == 'unclear']
notsorted = [r for r in rows if r['status'] == 'not sorted']
logs = [r for r in moves if r['kind'] == 'log line']
judged = [r for r in moves if r['kind'] != 'log line']

p('# RESULTCODE-RENUMBERING')
p()
p('The table of messages (and named result codes) whose number sits in the wrong band under the 2.0 rule, made by FDW-6016.')
p('**Nothing is renumbered by this file.** It is the list the per-domain renumbering stories work from (2026-11-15, FDW-5820: "Renumber each one").')
p()
p('Made over `feature/FDW-5418` of fractaldataworks by `public/tools/logging-registry` (see its README). Regenerate:')
p()
p('```bash')
p('O=/some/tmp/lr-out')
p('S=public/tools/logging-registry')
p('python3 -I $S/scan.py --out $O && python3 -I $S/callsites.py --out $O && python3 -I $S/analyze.py --out $O')
p('python3 -I $S/usage.py --out $O && python3 -I $S/codes.py --out $O && python3 -I $S/report.py --out $O --reports $S/reports')
p('python3 -I $S/table.py --out $O --tables .      # RESULTCODE-RENUMBERING.tsv and RESULTCODE-RENUMBERING-left.tsv')
p('python3 -I $S/who.py --tables . --out $O         # RESULTCODE-RENUMBERING-who.tsv')
p('python3 -I $S/summary.py --out $O --tables .     # this file')
p('```')
p()
p('The rows are in `RESULTCODE-RENUMBERING.tsv`; the judgments they rest on (which band a message means, and why) are in')
p('`public/tools/logging-registry/judgments.tsv`; who states each old number is in `RESULTCODE-RENUMBERING-who.tsv`.')
p()
p('## The rules applied')
p()
p('1. **Returned in a failed result** (`Failure.From(...)`, a `Problem` helper, or a helper that hands the message to one): the number moves to the band of its meaning, 2 to 15. A returned message with level Trace, Debug or Information says `levelStatesSuccess`; no level change is proposed.')
p('2. **Only logged**, numbered in a failure band with a Trace, Debug or Information level (finding b), or numbered 1 to 9999 (finding e): it is a log line and moves to band 1, the package\'s open range 11000 to 19999 (RESULTCODE-CATALOG.md section 2). Nothing reads the band of a message that is only logged, so these are the lowest-risk rows. The one hazard: an Information message that rides inside a failed result\'s messages, where `FirstFailureMessage` can pick it by number.')
p('3. **Warning, Error or Critical, only logged, numbered in band 1** (finding a): not wrong by any rule in code or catalog. These are not rows; they are in `RESULTCODE-RENUMBERING-left.tsv`.')
p('4. A message lands at x1000 or above inside its band, the number after the highest its type code holds in that band, skipping any number a named result code carries, any number this table already gave and any canonical number. The 0 to 999 slice is used only when the message IS that canonical error (column `canonical` in `judgments.tsv`: 90004 NotSupported). Numbers treated as taken in every package: 10000, 10001, 10010; 20000-20003; 30000; 40000-40002; 50000-50002; 60000-60004; 70000-70003; 80000, 80001; 90000-90005; 100000-100012. No single-code `ResultTypes` option exists in `src` today (a grep for `[ResultCodeOption]` finds only tests and the analyzer), but FDW067 treats the whole 0 to 999 slice as canonical.')
p('5. Where the meaning is not clear from the code the band is empty, the status is `unclear` and no number is proposed; the reason says what is unclear.')
p('6. The generator derives the `Code` text and the `ResultCode` int from the EventId, so moving a generated message moves both. Only a named result code carries its number in its own constructor, and a `const` that a switch reads (RowSourceLog.FormatChoiceNotStatedId) is a second place; both are in the who-states file.')
p()

p('## Counts')
p()
p(f'{len(rows)} rows: {len(moves)} to move ({len(logs)} log lines to band 1, {len(judged)} by meaning), {len(unclear)} unclear, {len(notsorted)} not sorted. '
  f'{len(left)} finder rows are left as they are. {len(state["kept"])} returned messages keep their number and are listed below.')
p()
byband = Counter((r['kind'], r['bandByMeaning']) for r in moves)
table(['kind', 'band by meaning', 'rows'], [(k, b, v) for (k, b), v in sorted(byband.items(), key=lambda kv: (kv[0][0], int(kv[0][1])))])
dom = defaultdict(Counter)
for r in rows:
    dom[r['domain']]['rows'] += 1
    dom[r['domain']][r['status']] += 1
    if r['kind'] == 'log line':
        dom[r['domain']]['log'] += 1
table(['domain', 'rows', 'log lines', 'by meaning', 'unclear', 'not sorted'],
      [(d, c['rows'], c['log'], c['move'] - c['log'], c['unclear'], c['not sorted']) for d, c in sorted(dom.items(), key=lambda kv: -kv[1]['rows'])])

p('## Left as they are')
p()
lc = Counter(l['whyLeft'] for l in left)
p('The finder\'s (a) rows that no failed result carries. A band is read from a number only when a failed result carries it (`ResultTypes.ByCode`, the HTTP mapper); a message that is only logged is not wrong at Warning, Error or Critical in band 1.')
p()
table(['why', 'rows'], [(k, v) for k, v in lc.items()])
p('Full list with file and line: `RESULTCODE-RENUMBERING-left.tsv`.')
p()

p('## Returned in a failed result, number kept, level states success')
p()
p('The number\'s band reads as the meaning (so no row), and the level is Trace, Debug or Information. The domain looks at the level; this table proposes none.')
p()
table(['message', 'level', 'number', 'returned at'], [(k, lv, n, d.split(':')[0].replace('public/src/', '') + ':' + d.split(':')[1] if ':' in str(d) else d) for k, n, lv, loc, e, d in state['kept']])

p('## Cancelled (no number proposed)')
p()
p('Which failure band a cancellation gets is not in the catalog (the catalog puts Cancelled at 10010, band 1, a non-failure). Every message and named code that means "cancelled", and how it is returned:')
p()
canc = []
for r in registry:
    t = (r['method'] or '') + ' ' + (r['message'] or '')
    if re.search(r'cancel', t, re.I) and not re.search(r'cancellationToken|CancellationToken', r['message'] or ''):
        k = f"{r['class']}.{r['method']}"
        u = usage.get(k, {'verdict': 'unused'})
        how = {'yes': 'returned in a failed result', 'both': 'logged and returned in a failed result', 'no': 'only logged',
               'unused': 'no production call site', 'not sorted': 'not sorted'}[u['verdict']]
        canc.append((k, r['level'], r['eventId'], how, f"{r['file'].replace('public/src/', '')}:{r['line']}"))
table(['message', 'level', 'number', 'how used', 'file:line'], canc)
table(['named result code', 'severity', 'number', 'how returned', 'file'],
      [('ParseCancelledCode (ParseCancelled)', 'Error', 10010, 'Failure(..., ByName("ParseCancelled")) at RoslynCSharpParser.cs:55', 'tooling/roslyn/Fdw.CodeBuilder.CSharp/Results/ParseCancelledCode.cs'),
       ('RequestCancelledCode (RequestCancelled)', 'Error', 10010, 'no use in this tree; reference-servicetypes\' HttpConnection answers a cancelled probe with it (FDW-5822 comment, HttpConnection.cs:177-186)', 'connections/Fdw.Services.Connections.Http.Abstractions/Results/RequestCancelledCode.cs'),
       ('SqlResultCodes.CommandExecutionCancelled (a static field, not a TypeOption)', 'Error', 10010, 'Failure(SqlResultCodes.CommandExecutionCancelled, ...) at SqlCommandHandler.cs:57', 'connections/Fdw.Sql.Commands.Abstractions/Results/SqlResultCodes.cs:12'),
       ('CommandExecutionCancelledCode (Roslyn)', 'Error', 91000, 'Failure(RoslynResultCodes.ByName("CommandExecutionCancelled")) at RoslynCommandHandler.cs:106, :224; mirrored by CommandHandlerLog.CommandCancelled 91000 (Info, only logged)', 'tooling/roslyn/Fdw.Roslyn.Commands.Abstractions/Results/CommandExecutionCancelledCode.cs')])

p('## Notes on the stories that were read and not carried into the table')
p()
p('Each is a message or code that a domain session named as wrong-band; I opened it in the current tree.')
p()
table(['note', 'why it is not a row'], [
    ('DataStoreProviderLog.NoDataStoreTypeFoundAtStartup 61017; ConfigurationGatewayProviderLog.ConnectionDeclaresNoKind 61024 and ConnectionKindNotRegistered 61025', 'their numbers are right (Configuration, 6). They share a number with a message that moves (ConfigurationGatewayAlreadyRegistered 61017, ResolveContainerNotFoundInAnyPath 61024, ResolveContainerEmpty 61025); moving those frees the numbers'),
    ('AuthorizationLog.AuthorizationDenied 51001; AuthorizationEndpointLog.RoleRevokedSessionsNotEnded 3125 and the other finder (a) rows', 'only logged: rule 3'),
    ('ResiliencyLog.RetryAttempt 81000', 'Warning in band 8, only logged: not wrong by rule 3 (band 8 is a failure band and the level is Warning)'),
    ('Webhook, Email, Teams notification services fold remote failures into band 7', 'not a number: the codes they return are inside band 7; the loss is of the remote\'s own band, an owner decision on the pass-up'),
    ('PostgreSqlConnectionLog.NoMapperFound 71004; PostgreSqlConnectionLog.AuthenticationFailed 51000', 'no production call site in this tree. Same condition as MsSqlConnectionLogger.NoMapperFound 90003 (unclear row): the owner decides one band for both. The PostgreSql named AuthenticationValidationFailed 50000 is listed with the MsSql and Sqlite ones'),
    ('Sign-in steps of reference-servicetypes: 91162, 91303, 91214 (ExchangeRefused), reference steps 91300 and 91310', 'defined in reference-servicetypes, not in this tree'),
    ('CredentialVault.Change 41000; EnvironmentVariable and UserSecrets secret managers 41000 and 41001; HttpHealthMonitor 41002', 'defined in reference-servicetypes, not in this tree'),
    ('SqlServerDataStoreResultCode StoredProceduresSkipped 11000 and its ten siblings', 'deleted from this tree (FDW-5992); nothing to renumber'),
    ('DataSetBuilderLog 21010 (Build before Configure), DataSetResolverLog RootMissing 40002', 'DataSetBuilder 21010 and RootMissing were named without a log method: the method that returns them could not be found by number in this tree. ParentMissing 40001 is a row'),
    ('The connections consultant\'s "about twenty-five" (consultation 01a1dea7)', 'the comments on FDW-5806 and FDW-5822 quote about ten of them (timeouts, permission refusals, a login failure, a null violation, a size cap, a missing mapper); those are rows. The rest are in the consultation, which only the session that asked can read'),
    ('Connections consultant\'s list, entries that are not rows', 'ConnectionLimitLog.QueryTimeoutExceededNoLimit 81006, MsSql AuthValidationFailed 51002 and AuthProcessingFailed 51003, ConnectionProviderLogger.ConnectionNotDataConnection 41000 and PostgreSqlConnectionLog.SlowQuery 81001: no production call site in any repository read, so by rule 3 and the unused rule no row (their meaning, if wired: 51002 Validation 2 or Configuration 6, 51003 Internal 9, 41000 Internal 9 or Configuration 6, SlowQuery a log line that collides with the timeout number until SqlQueryTimeout moves). ConnectionDisabledLog.Refused 12231 is only logged (the code returned, 120000, is right): in the left list. PostgreSqlConnectionLog.UnitOfWorkNoLongerActive 40000 is already right (canonical InvalidState). MsSqlConnectionLogger.MappingFailed 90002 is the canonical ConversionFailed. CommandTimedOut 81010 (MsSql and PostgreSql timeout loggers) and the FileSystem PathTraversalDenied 50001 are defined in reference-servicetypes, not in this tree; LoginFailedCode 50002 and PostgreSql AuthenticationFailed 51000 are in band 5 already'),
    ('Not a renumbering: Http collapses every non-2xx answer into HttpErrorResponse 71003', 'an upstream 401, 403, 404, 429 or 504 all come back as band 7; it needs one message per reason (reference-servicetypes\' HttpConnection side). Named here so it is not lost'),
    ('IDataGateway callers: DataGatewayLogger.ContainerNotFound 31005, DataSetNotFound 31006, DataStoreNotFoundForSource 31008', 'band 3 and returned: right. Their numbers are shared with other messages of the same type code (a duplicate-number list, below), not wrong-band'),
])
p('Duplicate numbers: the consultation counted 128 (type code, number) pairs used by more than one method; this table gives every moved message a number no other message of its type code holds. The registry counts: ' +
  str(sum(1 for v in Counter((r['typeCode'], r['eventId']) for r in registry if r['eventId'] is not None).values() if v > 1)) +
  ' pairs in this tree. They are the renumbering stories\' to read with the unclear rows, not rows here.')
p()

p('## Who states the old numbers')
p()
ws = list(who.values())
p(f'Per row: `RESULTCODE-RENUMBERING-who.tsv` (counts of the Code text and of the bare number in fractaldataworks, reference-servicetypes, reference-api, reference-etl, reference-scheduler, reference-react-ui, databases, databases-seed, techcom and fdw-anatomy/content; hand-kept test tables; lines naming `[ReturnsResultCodes]` or `[ReturnsResultCodeRange]`; named result codes on the same number). '
  f'Of {len(ws)} rows: {sum(1 for w in ws if w["outsideFdwHits"] > 0)} have a statement outside fractaldataworks, {sum(1 for w in ws if w["testHits"])} have a hit in a test file, '
  f'{sum(1 for w in ws if w["listLines"])} have a hit on a result-code list line, {sum(1 for w in ws if w["namedSameNumber"] != "-")} share a number with a named result code, '
  f'{sum(1 for w in ws if int(w["anatomyHits"]) > 0)} have the bare number in fdw-anatomy/content. '
  'A bare number is a count of lines holding that number as a word; many are unrelated (a port, an HTTP status): the per-row paths say which.')
p()

p('## Proposed order of the per-domain stories')
p()
p('Smallest consumer impact first: domains whose rows are all sorted and whose old numbers nobody outside FDW states come first; then by how many rows have outside statements, test or list hits, and last the domains with unclear rows.')
p()
agg = defaultdict(lambda: Counter())
for r in rows:
    w = who.get(f"{r['logClass.method']} {r['oldNumber']}")
    d = agg[r['domain']]
    d['rows'] += 1
    d['unclear'] += r['status'] == 'unclear'
    d['notsorted'] += r['status'] == 'not sorted'
    if w:
        d['outside'] += 1 if w['outsideFdwHits'] > 0 else 0
        d['tests'] += 1 if w['testHits'] else 0
        d['lists'] += 1 if w['listLines'] else 0
        d['named'] += 1 if w['namedSameNumber'] != '-' else 0
    d['bylevel'] += r['kind'] != 'log line'
order = sorted(agg.items(), key=lambda kv: (kv[1]['unclear'] + kv[1]['notsorted'] > 0, kv[1]['outside'] > 0, kv[1]['outside'], kv[1]['lists'] + kv[1]['tests'], kv[1]['rows']))
table(['#', 'domain', 'rows', 'judged rows (incl. unclear)', 'unclear/not sorted', 'rows stated outside FDW', 'rows in tests', 'rows in lists', 'rows sharing a named code'],
      [(i + 1, d, c['rows'], c['bylevel'], c['unclear'] + c['notsorted'], c['outside'], c['tests'], c['lists'], c['named']) for i, (d, c) in enumerate(order)])

p('## The guard (a proposal; not built here)')
p()
p('One check that refuses two shapes: (1) a failed result built from a number below 20000, and (2) a failure-level message numbered in band 1. It would live in `Fdw.Analyzers` beside the FDW06x result-code rules, because ReturnResultCodes already reads the numbers a member can return and FDW065 already compares them with a declared list. Rule FDW068 (the next free id): report, at the call that builds a failed result, any message or named code whose number is below 20000 (the number comes from the generated `[MessageLogging]` EventId, or the constructor argument of a named code); and report, at the declaration, a `[MessageLogging]` method with Level Warning, Error or Critical that some failed result carries and whose number is below 20000. A message that is only logged is not reported (rule 3 above). It is switched on per domain through `.editorconfig` (`dotnet_diagnostic.FDW068.severity = warning` under the domain\'s folder), the way FDW065 ships disabled today; a domain turns it on in the story that renumbers it, and the checked-in table is the list of what that story must clear before the switch. A test over the table is the fallback if the analyzer is not wanted: for each row, assert the generated Code of the method equals the proposed number. See the comment on FDW-6016 for the full text.')
p()

p('## Defects in the docs found on the way (not fixed here)')
p()
p('- `RESULTCODE-CATALOG.md` still lists nine categories (sections 3, 4, 8); bands 10 to 15 are fully wired (Forbidden, GatewayTimeout, Refused, PayloadTooLarge, NotAcceptable, TooManyRequests) and its `IsFailure => Id >= 20000` line is right but its "2..9" wording is not. Its section 5 and 6 describe an analyzer (nothing in 1..9999, EventId == Id, no duplicate Id per assembly) that does not exist.')
p('- `public/CLAUDE.md` (the EventId range table from 500) and `fractaldataworks/CLAUDE.md` ("Available ranges 4140-4199, ...") still list ranges below 10000; `.claude/skills/result-logging/SKILL.md` lists 5000-5999 and the like and a ResultCode constructor with an `eventId:` argument.')
p('- `.claude/skills/messagelog-patterns` is a dangling symlink to `claude-tools/skills/dotnet/messagelog-patterns`, which no longer exists.')
p()
open(os.path.join(TABLES, 'RESULTCODE-RENUMBERING.md'), 'w', newline='\n').write('\n'.join(L) + '\n')
print('written', len(L), 'lines')
