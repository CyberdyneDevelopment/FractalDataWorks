#!/usr/bin/env python3
"""Pass 4: the four findings of FDW-6016 (a to d), counted by domain and by package, and listed one row per message.

Usage:  report.py [--out DIR] [--reports DIR]    (reads registry.json that analyze.py wrote in --out)

  (a) failure-level-below-20000     Warning, Error or Critical, numbered below 20000
  (b) low-level-at-or-above-20000   Trace, Debug or Information, numbered 20000 or above
  (c) failure-result-below-20000    the message of a failed result at a production call site, numbered below 20000
  (d) failure-result-no-event-id    the message of a failed result and no EventId stated on the attribute

Also counted, because they decide what the other counts mean: methods with no EventId (any use), methods whose level is
taken from a LogLevel parameter, numbers above band 15, and the log classes whose name is shared (a call site is found
by class name, so (c) and (d) cannot tell such classes apart: they are listed, never silently dropped).

Writes to --reports: wrong-band-finder.tsv (one row per finding), wrong-band-counts.tsv (by domain and package),
wrong-band-counts.txt (the same, readable)."""
import argparse, csv, json, os
from collections import Counter, defaultdict

ap = argparse.ArgumentParser()
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
ap.add_argument('--reports', default=None)
a = ap.parse_args()
OUT = os.path.abspath(a.out)
REPORTS = os.path.abspath(a.reports or OUT)
os.makedirs(REPORTS, exist_ok=True)

rows = json.load(open(os.path.join(OUT, 'registry.json')))
KINDS = [('a', 'failure-level-below-20000'), ('b', 'low-level-at-or-above-20000'),
         ('c', 'failure-result-below-20000'), ('d', 'failure-result-no-event-id'),
         ('e', 'number-below-10000')]

def flag_codes(r):
    return {f['code'] for f in r['flags']}

inside = [r for r in rows if ':' not in r['file'].split('/')[0]]      # the repository itself
outside = [r for r in rows if ':' in r['file'].split('/')[0]]         # trees given with --also

def count_by(sel, key):
    c = defaultdict(Counter)
    for r in sel:
        fc = flag_codes(r)
        for letter, code in KINDS:
            if code in fc:
                c[key(r)][letter] += 1
        c[key(r)]['declared'] += 1
    return c

by_domain = count_by(inside, lambda r: r['domain'] or '(none)')
by_package = count_by(inside, lambda r: (r['domain'] or '(none)', r['project'] or '(none)'))

with open(os.path.join(REPORTS, 'wrong-band-finder.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', quoting=csv.QUOTE_MINIMAL, lineterminator='\n')
    w.writerow(['finding', 'domain', 'package', 'typeCode', 'class', 'method', 'level', 'number', 'band',
                'bandName', 'productionFailureSites', 'ambiguousClassName', 'file', 'line', 'message'])
    for letter, code in KINDS:
        for r in sorted(inside, key=lambda r: (r['domain'] or '', r['project'] or '', r['file'], r['line'])):
            fc = flag_codes(r)
            if code in fc:
                w.writerow([letter, r['domain'] or '', r['project'] or '', r['typeCode'], r['class'], r['method'],
                            r['level'] or '', r['eventId'] if r['eventId'] is not None else '', r['band'] if r['band'] is not None else '',
                            r['bandName'] or '', r['failureResultSites'], int('ambiguous-class-name' in fc),
                            r['file'], r['line'], (r['message'] or '').replace('\n', ' ').replace('\t', ' ')])

with open(os.path.join(REPORTS, 'wrong-band-counts.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', lineterminator='\n')
    w.writerow(['domain', 'package', 'declared', 'a', 'b', 'c', 'd', 'e'])
    for (dom, pkg), c in sorted(by_package.items()):
        if any(c[k] for k in 'abcde'):
            w.writerow([dom, pkg, c['declared'], c['a'], c['b'], c['c'], c['d'], c['e']])

tot = Counter()
for r in inside:
    for letter, code in KINDS:
        if code in flag_codes(r):
            tot[letter] += 1
no_id = [r for r in inside if r['eventId'] is None]
dyn = [r for r in inside if r.get('levelDynamic') and not r['level']]
over = [r for r in inside if r['eventId'] is not None and r['band'] > 15]
amb = sorted({f"{r['class']}" for r in inside if 'ambiguous-class-name' in flag_codes(r)
              and (flag_codes(r) & {k[1] for k in KINDS})})
lines = []
lines.append(f"{len(inside)} declarations in the repository; {sum(1 for r in inside if r['calls'] or r['testCalls'])} have a call site.")
lines.append(f"(a) Warning/Error/Critical below 20000 : {tot['a']}")
lines.append(f"(b) Trace/Debug/Information 20000 up   : {tot['b']}")
lines.append(f"(c) failed result, number below 20000  : {tot['c']}  (call sites found by text; a floor)")
lines.append(f"(d) failed result, no EventId stated    : {tot['d']}")
lines.append(f"(e) numbered 1 to 9999 (reserved)      : {tot['e']}")
lines.append(f"methods with no EventId stated (any use): {len(no_id)}")
lines.append(f"methods whose EventId is a named constant, read from `const int`: {sum(1 for r in inside if r.get('eventIdFromConst'))}")
lines.append(f"methods whose level is a LogLevel parameter: {len(dyn)}")
lines.append(f"numbers above band 15                  : {len(over)}")
lines.append(f"log classes sharing a name AND carrying a finding: {len(amb)} {amb[:12]}")
lines.append('')
lines.append('BY DOMAIN        declared    a    b    c    d    e')
for dom, c in sorted(by_domain.items(), key=lambda kv: -(kv[1]['a'] + kv[1]['b'] + kv[1]['c'] + kv[1]['d'] + kv[1]['e'])):
    lines.append(f"{dom:<16}{c['declared']:>8}{c['a']:>5}{c['b']:>5}{c['c']:>5}{c['d']:>5}{c['e']:>5}")
lines.append('')
lines.append('BY PACKAGE (only packages with a finding)')
for (dom, pkg), c in sorted(by_package.items(), key=lambda kv: (kv[0][0], -(kv[1]['a'] + kv[1]['b'] + kv[1]['c'] + kv[1]['d'] + kv[1]['e']))):
    if any(c[k] for k in 'abcde'):
        lines.append(f"{dom:<16}{pkg:<52}{c['declared']:>6}{c['a']:>5}{c['b']:>5}{c['c']:>5}{c['d']:>5}{c['e']:>5}")
if outside:
    lines.append('')
    lines.append('OUTSIDE THE REPOSITORY (information only; --also trees)')
    oc = count_by(outside, lambda r: r['repo'])
    for repo, c in sorted(oc.items()):
        lines.append(f"{repo:<28}{c['declared']:>6}{c['a']:>5}{c['b']:>5}{c['c']:>5}{c['d']:>5}{c['e']:>5}")
open(os.path.join(REPORTS, 'wrong-band-counts.txt'), 'w').write('\n'.join(lines) + '\n')
print('\n'.join(lines))
