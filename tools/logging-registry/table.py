#!/usr/bin/env python3
"""Pass 7: the table of messages to move (FDW-6016), from the finder's flags, the usage sort and judgments.tsv.

Usage:  table.py [--out DIR] [--also-out DIR] [--judgments FILE] [--tables DIR]

Reads from --out: registry.json, usage.json, named-codes.json. --also-out is a second run that also read the other
repositories (usage.json there tells whether a message that this tree never uses is returned by them).

Writes to --tables (the repository root, beside RESULTCODE-CATALOG.md):
  RESULTCODE-RENUMBERING.tsv        one row per message or named code to move, or whose band is unclear, or not sorted
  RESULTCODE-RENUMBERING-left.tsv   the finder's rows that are not moved, and why
  RESULTCODE-RENUMBERING.md         the rules applied, the counts, and the lists that are not rows

RULES (the coordinator, 2026-11-15, from the results consultant, consultation 01a1e0e0):
  1. Returned in a failed result (Failure.From(...), Problem helper, or a helper that hands the message to one):
     the number moves to the band of its meaning, 2 to 15. A returned message whose level is Trace, Debug or Information
     also says "level states success"; no level change is proposed.
  2. Never returned, only logged, numbered in a failure band with a low level (finding b) or numbered 1 to 9999
     (finding e): it moves to band 1, the package's open range 11000 to 19999 (RESULTCODE-CATALOG.md section 2).
  3. Warning, Error or Critical, only logged, numbered in band 1 (finding a): not wrong by any rule; listed as left.
  4. A message lands at x1000 or above inside its band, never in the 0 to 999 slice, unless it IS the canonical error
     (judgments.tsv column canonical); the next number after the highest the type code holds in that band, skipping a number
     any named result code carries and any number this table already gave.
  5. Where the meaning is not clear from the code the band is '?' and no number is proposed."""
import argparse, csv, json, os, re, sys
from collections import Counter, defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
ap = argparse.ArgumentParser()
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
ap.add_argument('--also-out', default=None)
ap.add_argument('--judgments', default=os.path.join(HERE, 'judgments.tsv'))
ap.add_argument('--tables', default=os.path.abspath(os.path.join(HERE, '..', '..', '..')))
a = ap.parse_args()
OUT = os.path.abspath(a.out)
rows = json.load(open(os.path.join(OUT, 'registry.json')))
usage = json.load(open(os.path.join(OUT, 'usage.json')))
usage2 = json.load(open(os.path.join(os.path.abspath(a.also_out), 'usage.json'))) if a.also_out else {}
named = json.load(open(os.path.join(OUT, 'named-codes.json')))
judged = {}
with open(a.judgments, newline='') as f:
    for r in csv.DictReader(f, delimiter='\t'):
        judged[(r['key'], int(r['old']))] = r

# messages whose use as a failure was read by hand (the call chain is longer than the usage sort follows)
READ_RETURNED = {
    'MsSqlConnectionLogger.PermissionDenied': 'ErrorHandlers/*Handler.CreateFailureMessage -> SqlErrorHandlers.FailureMessages -> MsSqlSessionContextBase.cs:202 (read)',
    'MsSqlConnectionLogger.SqlLoginFailed': 'ErrorHandlers/LoginFailedHandler -> SqlErrorHandlers.FailureMessages -> MsSqlSessionContextBase.cs:202 (read)',
    'MsSqlConnectionLogger.SqlQueryTimeout': 'ErrorHandlers/QueryTimeoutHandler -> SqlErrorHandlers.FailureMessages -> MsSqlSessionContextBase.cs:202 (read)',
    'MsSqlConnectionLogger.SqlStatementRefused': 'ErrorHandlers/NullViolationHandler and another -> SqlErrorHandlers.FailureMessages (read)',
    'MsSqlConnectionLogger.SqlStageRowCountMismatch': 'ErrorHandlers/StageRowCountMismatchHandler.CreateFailureMessage -> SqlErrorHandlers.FailureMessages -> MsSqlSessionContextBase.cs:202 (read)',
    'RowSourceLog.FormatChoiceNotStated': 'StreamRecordsEndpointBase.cs:262 switch on RowSourceLog.FormatChoiceNotStatedId, builds Failure (read)',
    'RowSourceLog.FormatChoiceNotUsable': 'StreamRecordsEndpointBase.cs switch on the constant, builds Failure (read)',
}
CANONICAL_TAKEN = set([10000, 10001, 10010, 20000, 20001, 20002, 20003, 30000, 40000, 40001, 40002, 50000, 50001, 50002,
                       60000, 60001, 60002, 60003, 60004, 70000, 70001, 70002, 70003, 80000, 80001,
                       90000, 90001, 90002, 90003, 90004, 90005] + list(range(100000, 100013)))

def flags(r):
    return {f['code'] for f in r['flags']}

def effective(key):
    m = usage.get(key)
    v = m['verdict'] if m else 'unused'
    detail = ''
    if key in READ_RETURNED:
        return 'yes', 'read: ' + READ_RETURNED[key]
    if m:
        detail = m['firstFailure'] if v in ('yes', 'both') else (m['firstOther'] if isinstance(m['firstOther'], str) else '')
    if v == 'unused':
        o = usage2.get(key)
        if o and o['verdict'] != 'unused':
            return o['verdict'], 'only in other repositories: ' + (o['firstFailure'] or (o['firstOther'] if isinstance(o['firstOther'], str) else ''))
    return v, detail

# ---- numbers in use: by type code, and every named code
used = defaultdict(set)
for r in rows:
    if r['eventId'] is not None:
        used[r['typeCode']].add(r['eventId'])
named_numbers = {c['number'] for c in named if c['number'] is not None}
named_by_class = defaultdict(list)
for c in named:
    named_by_class[c['class']].append(c)
for c in named:
    if c['number'] is not None:
        used['code:' + (c['project'] or '')].add(c['number'])

by_key = defaultdict(list)
for r in rows:
    by_key[f"{r['class']}.{r['method']}"].append(r)

out_rows, left_rows, unjudged, notfound, kept_rows, notsorted_rows = [], [], [], [], [], []
claimed = set()      # (key, old) of judged entries matched

def package(r):
    return r['project'] or ''

def add_row(status, kind, r, key, eff, effdetail, band, proposed, reason, source, canonical='', note=''):
    out_rows.append({
        'status': status, 'domain': r['domain'] or '', 'package': package(r), 'typeCode': r['typeCode'],
        'kind': kind, 'message': key, 'level': r['level'] or '', 'old': r['eventId'], 'bandNow': r['eventId'] // 10000,
        'bandByMeaning': band, 'proposed': proposed, 'reason': reason, 'returned': eff, 'uses': effdetail,
        'source': source, 'fileLine': f"{r['file']}:{r['line']}", 'note': note, 'canonical': canonical,
        'levelStatesSuccess': 'yes' if (r['level'] in ('Trace', 'Debug', 'Information') and eff in ('yes', 'both')) else ''})

pending = []   # rows that need a number allocated: (row dict, band)
for r in rows:
    key = f"{r['class']}.{r['method']}"
    fl = flags(r)
    finder = [t for t, c in (('a', 'failure-level-below-20000'), ('b', 'low-level-at-or-above-20000'),
                              ('c', 'failure-result-below-20000'), ('e', 'number-below-10000')) if c in fl]
    j = judged.get((key, r['eventId']))
    if j:
        claimed.add((key, r['eventId']))
    if not finder and not j:
        continue
    eff, effdetail = effective(key)
    returned = eff in ('yes', 'both')
    logged_only = eff in ('no', 'unused')
    src = (j['source'] if j else '') or ''
    src = ', '.join(x for x in [src, 'finder ' + '+'.join(finder) if finder else ''] if x)
    # rule 2: only logged, finding b or e: band 1
    if logged_only and ('b' in finder or 'e' in finder):
        why = ('only logged' if eff == 'no' else 'no production call site in this tree') + \
              ('; numbered 1 to 9999 (reserved)' if 'e' in finder and 'b' not in finder else '; failure band with level ' + (r['level'] or '')) + \
              ': a log line, which the catalog places in band 1\'s open range (section 2)'
        pending.append((dict(status='move', kind='log line', r=r, key=key, eff=eff, effdetail=effdetail, band=1,
                             reason=why + (' [' + j['reason'] + ']' if j else ''), source=src, canonical=''), 1))
        continue
    if returned or (j and j['key'].startswith('code:')):
        if not j:
            if 'b' in finder and 'e' not in finder and 'c' not in finder and 'a' not in finder:
                kept_rows.append((r, key, eff, effdetail))
            else:
                unjudged.append((key, r['eventId'], finder, eff))
            continue
        band = j['band']
        if band == '?':
            add_row('unclear', 'message', r, key, eff, effdetail, '', '', j['reason'], src)
        elif j['canonical']:
            add_row('move', 'message', r, key, eff, effdetail, int(j['canonical']) // 10000, int(j['canonical']),
                    j['reason'], src, canonical=j['canonical'])
        else:
            pending.append((dict(status='move', kind='message', r=r, key=key, eff=eff, effdetail=effdetail, band=int(band),
                                 reason=j['reason'], source=src, canonical=''), int(band)))
        continue
    if eff == 'not sorted':
        notsorted_rows.append((r, key, eff, effdetail, finder, j))
        continue
    left_rows.append((r, key, eff, finder, j))

for r, key, eff, d, fl, j in notsorted_rows:
    add_row('not sorted', 'message', r, key, eff, d, '', '', 'a use this script cannot sort (first such site in the uses column); read it before moving', 'finder ' + '+'.join(fl))

# ---- named codes judged
for (key, old), j in judged.items():
    if not key.startswith('code:'):
        continue
    cname, _, proj = key[5:].partition('@')
    cands = [c for c in named_by_class.get(cname, []) if c['number'] == old and (not proj or c['project'] == proj)]
    if not cands:
        notfound.append((key, old))
        continue
    c = cands[0]
    claimed.add((key, old))
    r = {'domain': c['domain'], 'project': c['project'], 'typeCode': 'code:' + (c['project'] or ''), 'level': c['severity'],
         'eventId': c['number'], 'file': c['file'], 'line': c['line']}
    src = j['source']
    band = j['band']
    if band == '?':
        add_row('unclear', 'named code', r, f"{cname} ({c['name']})", 'yes', 'a named result code is carried by the failure it builds', '', '', j['reason'], src)
    else:
        pending.append((dict(status='move', kind='named code', r=r, key=f"{cname} ({c['name']})", eff='yes',
                             effdetail='a named result code is carried by the failure it builds', band=int(band),
                             reason=j['reason'], source=src, canonical=''), int(band)))
# message judgments not matched
for (key, old), j in judged.items():
    if key.startswith('code:') or (key, old) in claimed:
        continue
    cur = [f"{x['eventId']}" for x in by_key.get(key, [])]
    notfound.append((key, old, 'now numbered ' + ','.join(cur) if cur else 'method not found'))

# ---- allocate numbers: file order, next after the highest the type code holds in the band's open range
assigned = set()
vacated = {(p[0]['r']['typeCode'], p[0]['r']['eventId']) for p in pending}
pending.sort(key=lambda p: (p[0]['r']['typeCode'], p[0]['band'], p[0]['r']['file'], p[0]['r']['line']))
for p, band in pending:
    r = p['r']
    tc = r['typeCode']
    lo, hi = band * 10000 + 1000, band * 10000 + 9999
    inband = [n for n in used[tc] if lo <= n <= hi]
    cur = (max(inband) + 1) if inband else lo
    while cur in named_numbers or (tc, cur) in assigned or cur in CANONICAL_TAKEN or (tc, cur) in vacated:
        cur += 1
    if cur > hi:
        raise SystemExit(f'no free number in band {band} for {tc}')
    assigned.add((tc, cur))
    used[tc].add(cur)
    add_row(p['status'], p['kind'], r, p['key'], p['eff'], p['effdetail'], band, cur, p['reason'], p['source'])

out_rows.sort(key=lambda x: (x['domain'], x['package'], x['fileLine']))
cols = ['status', 'domain', 'package', 'typeCode', 'kind', 'message', 'level', 'old', 'bandNow', 'bandByMeaning', 'proposed',
        'reason', 'returned', 'levelStatesSuccess', 'uses', 'source', 'fileLine']
os.makedirs(a.tables, exist_ok=True)
with open(os.path.join(a.tables, 'RESULTCODE-RENUMBERING.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', lineterminator='\n')
    w.writerow(['status', 'domain', 'package', 'typeCode', 'kind', 'logClass.method', 'level', 'oldNumber', 'bandNow',
                'bandByMeaning', 'proposedNumber', 'reason', 'returnedAsFailure', 'levelStatesSuccess', 'uses', 'source', 'file:line'])
    for x in out_rows:
        w.writerow([x[c] for c in cols])

def left_reason(r, eff, fl):
    if eff == 'no':
        return 'only logged: a log line, whose band nothing reads'
    if eff == 'unused':
        return 'no production call site in this tree'
    return eff

with open(os.path.join(a.tables, 'RESULTCODE-RENUMBERING-left.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', lineterminator='\n')
    w.writerow(['domain', 'package', 'typeCode', 'logClass.method', 'level', 'number', 'finding', 'whyLeft', 'judgedNote', 'file:line'])
    for r, key, eff, fl, j in sorted(left_rows, key=lambda t: (t[0]['domain'] or '', t[0]['project'] or '', t[0]['file'], t[0]['line'])):
        w.writerow([r['domain'], package(r), r['typeCode'], key, r['level'], r['eventId'], '+'.join(fl) or 'judged note', left_reason(r, eff, fl),
                    (j['reason'] if j else ''), f"{r['file']}:{r['line']}"])

summary = {
    'rows': len(out_rows), 'move': sum(1 for x in out_rows if x['status'] == 'move'),
    'unclear': sum(1 for x in out_rows if x['status'] == 'unclear'),
    'logLines': sum(1 for x in out_rows if x['kind'] == 'log line'),
    'left': len(left_rows), 'keptNumberLevelStatesSuccess': len(kept_rows), 'notSorted': len(notsorted_rows),
    'unjudged': len(unjudged), 'judgedNotFound': len(notfound),
}
json.dump({'summary': summary, 'rows': out_rows,
           'kept': [(f"{r['class']}.{r['method']}", r['eventId'], r['level'], r['file'] + ':' + str(r['line']), eff, d) for r, k, eff, d in kept_rows],
           'notsorted': [(k, r['eventId'], r['level'], r['file'] + ':' + str(r['line']), d, fl) for r, k, eff, d, fl, j in notsorted_rows],
           'unjudged': unjudged, 'notfound': notfound},
          open(os.path.join(OUT, 'table-state.json'), 'w'), indent=0)
print(json.dumps(summary), file=sys.stderr)
for u in unjudged:
    print('UNJUDGED', u, file=sys.stderr)
for n in notfound:
    print('NOT FOUND', n, file=sys.stderr)
