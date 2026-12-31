#!/usr/bin/env python3
"""Pass 6: the NAMED result codes (the `*Code` classes that derive from a ResultCodeBase), with their number and severity.

Usage:  codes.py [--repo DIR] [--out DIR]     (writes named-codes.json and named-codes.tsv in --out)

A named result code is a second way a number reaches a result: the class passes a number to its base constructor, and a
failure built from the code carries that number. The 2.0 band rule applies to it as it does to a message. This reads the
constructor call text only (the first numeric argument or a `const int` it names, the first ResultSeverities.ByName
literal, the first string literals), so a code whose number is computed is listed with number null.

Flags: severity Error/Critical/Warning with a number below 20000 (kind (f-a)), severity Information/Success with a number
of 20000 or more (kind (f-b))."""
import argparse, json, os, re, sys, csv

HERE = os.path.dirname(os.path.abspath(__file__))
ap = argparse.ArgumentParser()
ap.add_argument('--repo', default=os.path.abspath(os.path.join(HERE, '..', '..', '..')))
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
a = ap.parse_args()
REPO, OUT = os.path.abspath(a.repo), os.path.abspath(a.out)
os.makedirs(OUT, exist_ok=True)
sys.path.insert(0, HERE)

SKIP = ('/obj/', '/bin/', '/.git/', '/.worktrees/')
OPT = re.compile(r'\[TypeOption\(\s*typeof\((\w+)\)\s*,\s*"(\w+)"')
CLS = re.compile(r'\bclass\s+(\w+)\s*:\s*([\w\.<>]*ResultCodeBase\w*|[\w\.]*ResultCode\w*)')
BASE = re.compile(r'\bbase\s*\(')
CONST = lambda name: re.compile(r'\bconst\s+int\s+' + re.escape(name) + r'\s*=\s*(-?\d+)\s*;')
SEV = re.compile(r'ResultSeverities\.ByName\(\s*"(\w+)"\s*\)')

def paren_end(t, i):
    depth = 0
    while i < len(t):
        c = t[i]
        if c == '"':
            j = i + 1
            while j < len(t) and t[j] != '"':
                j += 2 if t[j] == '\\' else 1
            i = j + 1
            continue
        if c == '(':
            depth += 1
        elif c == ')':
            depth -= 1
            if depth == 0:
                return i + 1
        i += 1
    return len(t)

from scan import domain_rules, domain_of, project_of
rules = domain_rules(REPO)
root = os.path.join(REPO, 'public', 'src')
rows = []
for dp, dn, fn in os.walk(root):
    rel = dp[len(REPO):].replace(os.sep, '/') + '/'
    if any(s in rel for s in SKIP):
        dn[:] = []
        continue
    for f in fn:
        if not f.endswith('.cs'):
            continue
        p = os.path.join(dp, f)
        t = open(p, encoding='utf-8-sig', errors='replace').read()
        if 'ResultCode' not in t or 'TypeOption' not in t:
            continue
        for cm in CLS.finditer(t):
            cls = cm.group(1)
            om = None
            for m in OPT.finditer(t[:cm.start()]):
                om = m
            bm = BASE.search(t, cm.end())
            if not bm:
                continue
            args = t[bm.end():paren_end(t, bm.end() - 1) - 1]
            nm = re.match(r'\s*(-?\d+)\s*,', args)
            number = int(nm.group(1)) if nm else None
            if number is None:
                ident = re.match(r'\s*([\w\.]+)\s*,', args)
                if ident:
                    cc = CONST(ident.group(1).split('.')[-1]).search(t)
                    number = int(cc.group(1)) if cc else None
            sev = SEV.search(args)
            line = t.count('\n', 0, cm.start()) + 1
            project = project_of(p, REPO)
            rows.append({'file': os.path.relpath(p, REPO).replace(os.sep, '/'), 'line': line, 'class': cls,
                         'name': om.group(2) if om else None, 'collection': om.group(1) if om else None,
                         'number': number, 'severity': sev.group(1) if sev else None,
                         'project': project, 'domain': domain_of(rules, project) or '(unmatched)'})
json.dump(rows, open(os.path.join(OUT, 'named-codes.json'), 'w'), indent=0)
with open(os.path.join(OUT, 'named-codes.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', lineterminator='\n')
    w.writerow(['domain', 'package', 'class', 'name', 'severity', 'number', 'band', 'file', 'line'])
    for r in sorted(rows, key=lambda r: (r['domain'], r['project'] or '', r['class'])):
        w.writerow([r['domain'], r['project'] or '', r['class'], r['name'] or '', r['severity'] or '',
                    r['number'] if r['number'] is not None else '', (r['number'] // 10000) if r['number'] is not None else '',
                    r['file'], r['line']])
low = [r for r in rows if r['number'] is not None and r['severity'] in ('Error', 'Critical', 'Warning') and r['number'] < 20000]
high = [r for r in rows if r['number'] is not None and r['severity'] in ('Information', 'Success', 'Debug', 'Trace') and r['number'] >= 20000]
print(f"{len(rows)} named result codes; number unknown {sum(1 for r in rows if r['number'] is None)}; "
      f"Warning/Error/Critical below 20000: {len(low)}; Information/Success at 20000 or above: {len(high)}", file=sys.stderr)
