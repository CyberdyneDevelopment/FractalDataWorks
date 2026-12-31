#!/usr/bin/env python3
"""Pass 8: WHO STATES THE OLD NUMBER, per row of the table (FDW-6016 deliverable 4). Counts and paths, never edits.

Usage:  who.py [--tables DIR] [--out DIR] [--repos NAME=DIR ...]

Reads RESULTCODE-RENUMBERING.tsv (--tables) and named-codes.json (--out). For every row it counts, in every repository
read, the lines that state the old number:
  codeText   the Code text "<TYPECODE>-<number>" (what a generated message carries; a log search or a test matches it)
  bare       the number as a word of its own (a hand-kept table, a switch, a constant, a doc), not on the declaring line;
             bareNamingTheMessage counts those lines that also name the method, its class or its type code (outsideFdwHits
             counts those and the Code text outside fractaldataworks; a bare 41000 elsewhere is mostly something else)
  tests      the bare or code-text hits in test files (a path with tests/, .Tests, Tests.cs, .test., e2e)
  lists      the hits on a line that names [ReturnsResultCodes] or [ReturnsResultCodeRange]
  named      named result codes (the *Code classes) that carry the same number, by class: ResultTypes.ByCode and
             FailureResultCode see only the number, so a moved message and a named code on one number are one thing
  anatomy    hits in fdw-anatomy/content

Repositories read (read-only): the worktree itself, and the siblings named by --repos. Directories skipped: obj, bin,
node_modules, .git, .worktrees, dist. Files over 2 MB and binary types are skipped."""
import argparse, csv, json, os, re, sys
from collections import defaultdict, Counter

HERE = os.path.dirname(os.path.abspath(__file__))
WS = os.path.abspath(os.path.join(HERE, '..', '..', '..', '..'))
ap = argparse.ArgumentParser()
ap.add_argument('--tables', default=os.path.abspath(os.path.join(HERE, '..', '..', '..')))
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
ap.add_argument('--repo', default=None, help='the fractaldataworks tree to read (default: --tables)')
ap.add_argument('--workspace', default=None, help='the folder holding the sibling repositories (default: the parent of --repo, or of .worktrees)')
ap.add_argument('--repos', action='append', default=[])
a = ap.parse_args()
TABLES, OUT = os.path.abspath(a.tables), os.path.abspath(a.out)
REPO = os.path.abspath(a.repo or TABLES)
workspace = os.path.abspath(a.workspace) if a.workspace else os.path.dirname(REPO)
if os.path.basename(workspace) == '.worktrees':
    workspace = os.path.dirname(workspace)
default_repos = ['reference-servicetypes', 'reference-api', 'reference-etl', 'reference-scheduler', 'reference-react-ui',
                 'databases', 'databases-seed', 'techcom', 'fdw-anatomy/content']
repos = [('fractaldataworks', REPO)]
for r in default_repos:
    repos.append((r, os.path.join(workspace, r)))
for spec in a.repos:
    n, d = spec.split('=', 1)
    repos.append((n, d))

SKIP = {'obj', 'bin', 'node_modules', '.git', '.worktrees', 'dist', '.vs', '__pycache__', 'wwwroot', 'coverage'}
EXT = ('.cs', '.ts', '.tsx', '.js', '.json', '.md', '.sql', '.py', '.yml', '.yaml', '.razor', '.cshtml', '.ps1', '.sh',
       '.txt', '.tsv', '.csv', '.html', '.xml', '.props', '.targets', '.sqlproj', '.slnx')

rows = list(csv.DictReader(open(os.path.join(TABLES, 'RESULTCODE-RENUMBERING.tsv'), newline=''), delimiter='\t'))
named = json.load(open(os.path.join(OUT, 'named-codes.json')))
named_by_number = defaultdict(list)
for c in named:
    if c['number'] is not None:
        named_by_number[c['number']].append(c['class'] + '@' + (c['project'] or ''))

wanted_numbers = {int(r['oldNumber']) for r in rows}
names_of = defaultdict(set)      # number -> the method names, class names and type codes of the rows that carry it
for r in rows:
    cls, _, meth = r['logClass.method'].partition(' ')[0].rpartition('.')
    for nm in (meth, cls, r['typeCode']):
        if nm and not nm.startswith('code:'):
            names_of[int(r['oldNumber'])].add(nm)
wanted_pairs = {(r['typeCode'], int(r['oldNumber'])) for r in rows}
code_re = re.compile(r'\b([A-Z][A-Z0-9]{1,15})-(\d{4,6})\b')
num_re = re.compile(r'(?<![\w.])(\d{4,6})(?![\w])')
own = {}     # (file, number) -> declaring line range, to leave the declaration out
for r in rows:
    f, _, ln = r['file:line'].rpartition(':')
    own.setdefault((f, int(r['oldNumber'])), []).append((int(ln), int(ln) + 12))

hits = defaultdict(lambda: {'code': Counter(), 'bare': Counter(), 'strong': Counter(), 'tests': [], 'lists': [], 'anatomy': 0, 'paths': defaultdict(list)})
files_read = Counter()
for repo, root in repos:
    if not os.path.isdir(root):
        print('SKIPPED (not a folder):', repo, root, file=sys.stderr)
        continue
    for dp, dn, fn in os.walk(root):
        dn[:] = [d for d in dn if d not in SKIP]
        for f in fn:
            if not f.endswith(EXT):
                continue
            p = os.path.join(dp, f)
            try:
                if os.path.getsize(p) > 2_000_000:
                    continue
                text = open(p, encoding='utf-8-sig', errors='replace').read()
            except OSError:
                continue
            files_read[repo] += 1
            rel = os.path.relpath(p, root).replace(os.sep, '/')
            if repo == 'fractaldataworks' and (rel.startswith('RESULTCODE-RENUMBERING') or rel.startswith('public/tools/logging-registry/')):
                continue        # the table and this tool state every number they list
            low = '/' + rel.lower()
            is_test = ('/tests/' in low or '.tests' in low or 'tests.cs' in low or '.test.' in low or '/e2e/' in low or '/test/' in low)
            is_anatomy = repo.startswith('fdw-anatomy')
            for ln, line in enumerate(text.split('\n'), 1):
                if not any(c.isdigit() for c in line):
                    continue
                cs = [(m.group(1), int(m.group(2))) for m in code_re.finditer(line)]
                ns = [int(m.group(1)) for m in num_re.finditer(line)]
                for n in set(ns):
                    if n not in wanted_numbers:
                        continue
                    skip_own = repo == 'fractaldataworks' and any(s <= ln <= e for s, e in own.get((rel, n), []))
                    if skip_own:
                        continue
                    h = hits[n]
                    h['bare'][repo] += 1
                    if any(nm in line for nm in names_of[n]):
                        h['strong'][repo] += 1      # the line also names the method, its class or its type code
                    if len(h['paths'][repo]) < 3:
                        h['paths'][repo].append(f'{rel}:{ln}')
                    if is_test:
                        h['tests'].append(f'{repo}:{rel}:{ln}')
                    if 'ReturnsResultCode' in line:
                        h['lists'].append(f'{repo}:{rel}:{ln}')
                    if is_anatomy:
                        h['anatomy'] += 1
                for pair in set(cs):
                    if pair in wanted_pairs:
                        hits[('code',) + pair]['code'][repo] += 1
                        hits[('code',) + pair]['paths'][repo] = hits[('code',) + pair]['paths'][repo][:2] + [f'{rel}:{ln}'] if len(hits[('code',) + pair]['paths'][repo]) < 3 else hits[('code',) + pair]['paths'][repo]
                        if is_test:
                            hits[('code',) + pair]['tests'].append(f'{repo}:{rel}:{ln}')

def fmt(c):
    return '; '.join(f'{k}:{v}' for k, v in sorted(c.items())) or '-'

out = []
for r in rows:
    n = int(r['oldNumber'])
    hb = hits.get(n)
    hc = hits.get(('code', r['typeCode'], n))
    same = [x for x in named_by_number.get(n, []) if not (r['kind'] == 'named code' and x.startswith(r['logClass.method'].split(' ')[0] + '@'))]
    outside = 0
    if hb:
        outside += sum(v for k, v in hb['strong'].items() if k != 'fractaldataworks')
    if hc:
        outside += sum(v for k, v in hc['code'].items() if k != 'fractaldataworks')
    out.append({
        'row': f"{r['logClass.method']} {n}", 'domain': r['domain'], 'package': r['package'], 'typeCode': r['typeCode'], 'status': r['status'],
        'codeText': f"{r['typeCode']}-{n}", 'codeTextHits': fmt(hc['code']) if hc else '-',
        'bareHits': fmt(hb['bare']) if hb else '-', 'bareNamingTheMessage': fmt(hb['strong']) if hb else '-',
        'bareFirstPaths': ' | '.join(f'{k}:{v[0]}' for k, v in sorted(hb['paths'].items())) if hb else '-',
        'testHits': (len(hb['tests']) if hb else 0) + (len(hc['tests']) if hc else 0),
        'testFirst': ' | '.join(((hb['tests'] if hb else []) + (hc['tests'] if hc else []))[:3]) or '-',
        'listLines': len(hb['lists']) if hb else 0, 'listFirst': ' | '.join(hb['lists'][:3]) if hb else '-',
        'namedSameNumber': '; '.join(same[:4]) + (f' (+{len(same) - 4})' if len(same) > 4 else '') if same else '-',
        'anatomyHits': hb['anatomy'] if hb else 0, 'outsideFdwHits': outside,
    })
cols = list(out[0].keys())
with open(os.path.join(TABLES, 'RESULTCODE-RENUMBERING-who.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', lineterminator='\n')
    w.writerow(cols)
    for o in out:
        w.writerow([o[c] for c in cols])
json.dump(out, open(os.path.join(OUT, 'who.json'), 'w'), indent=0)
print('files read:', dict(files_read), file=sys.stderr)
print('rows with a statement outside fractaldataworks:', sum(1 for o in out if o['outsideFdwHits']), 'of', len(out), file=sys.stderr)
print('rows with hits in tests:', sum(1 for o in out if o['testHits']), '; in [ReturnsResultCodes] lines:', sum(1 for o in out if o['listLines']),
      '; named code on the same number:', sum(1 for o in out if o['namedSameNumber'] != '-'), file=sys.stderr)
