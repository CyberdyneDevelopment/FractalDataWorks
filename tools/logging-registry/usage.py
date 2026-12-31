#!/usr/bin/env python3
"""Pass 5: how each message is USED at its production call sites: returned in a failed result, only logged, or both.

Usage:  usage.py [--out DIR]     (reads decls.raw.json, callsites.raw.json and .texts.pkl from --out; writes usage.json)

The rule of FDW-6016 (the coordinator, 2026-11-15): decide each row by how the message is used in the current code.
  yes          the message is returned in a failed result at least once (Failure.From(...), Caused, Chain, Problem
               helper), directly, through a local, or through a helper that returns it and whose own callers do
  no           every production call site is a plain statement that only logs
  both         one of each
  not sorted   a use this script cannot classify (a message returned to a caller that is not a failure helper, passed
               as an argument, stored): the row names the first such site so a person can read it
  unused       no production call site (tests only, or none)

A call is attributed by log class name and a text search over the statement, so this is a floor for "yes" and a
ceiling for "no": a message handed on through a field or a delegate looks like "not sorted" and is listed as such."""
import argparse, json, os, pickle, re, sys
from collections import defaultdict

ap = argparse.ArgumentParser()
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
OUT = os.path.abspath(ap.parse_args().out)
decls = json.load(open(os.path.join(OUT, 'decls.raw.json')))['decls']
texts = pickle.load(open(os.path.join(OUT, '.texts.pkl'), 'rb'))

by_class = defaultdict(set)
for d in decls:
    if d['class'] and d['method']:
        by_class[d['class']].add(d['method'])
classes = sorted(by_class, key=len, reverse=True)
CALL_RE = re.compile(r'\b(' + '|'.join(re.escape(c) for c in classes) + r')\s*(?:<[\w.,<>?\[\]\s]+>)?\s*\.\s*(\w+)\s*\(')
FAIL_PREFIX = re.compile(r'\b(Failure\.From|Failure\.Combine|Chain|Caused|Problem|Fail|Refuse|Refusal)\w*\s*(?:<[^;>]*>)?\s*\(')
METHOD_DECL = re.compile(
    r'^[ \t]*(?:\[[^\]]*\]\s*)*((?:(?:public|private|internal|protected|static|async|override|virtual|sealed|partial|new|extern|unsafe)\s+)+'
    r'[\w<>\[\],\.\?\s]+?)\b(\w+)\s*\(', re.M)
ASSIGN = re.compile(r'(?:\bvar|\bIGenericMessage|\bGenericMessage|\bIClientMessage)\s+(\w+)\s*=\s*$')

def statement_bounds(text, pos):
    start = 0
    for ch in (';', '{', '}'):
        i = text.rfind(ch, 0, pos)
        if i > start:
            start = i + 1
    # the end of the statement: the next ';' at paren depth 0 from pos
    depth, i, n = 0, pos, len(text)
    while i < n:
        c = text[i]
        if c == '(':
            depth += 1
        elif c == ')':
            depth -= 1
        elif c == ';' and depth <= 0:
            break
        i += 1
    return start, i

def line_of(starts, p):
    lo, hi = 0, len(starts) - 1
    while lo < hi:
        mid = (lo + hi + 1) // 2
        if starts[mid] <= p:
            lo = mid
        else:
            hi = mid - 1
    return lo + 1

sites = defaultdict(list)       # (class, method) -> [site]
helper_calls = defaultdict(list)
for rel, text in texts.items():
    low = '/' + rel.lower()
    if '/tests/' in low or '.tests' in low or '/test/' in low:
        continue
    if not CALL_RE.search(text):
        continue
    starts = [0] + [m.end() for m in re.finditer('\n', text)]
    mdecls = [(m.start(), m.group(2), ' '.join(m.group(1).split())) for m in METHOD_DECL.finditer(text)]
    for m in CALL_RE.finditer(text):
        cls, meth = m.group(1), m.group(2)
        if meth not in by_class.get(cls, ()):
            continue
        s, e = statement_bounds(text, m.start())
        prefix = re.sub(r'//[^\n]*', '', text[s:m.start()])
        ln = line_of(starts, m.start())
        enclosing, rettype, member_end = None, '', len(text)
        for idx, (p, nm, head) in enumerate(mdecls):
            if p < m.start():
                enclosing, rettype = nm, head
                member_end = mdecls[idx + 1][0] if idx + 1 < len(mdecls) else len(text)
            else:
                break
        kind = None
        if FAIL_PREFIX.search(prefix):
            kind = 'failure'
        else:
            am = ASSIGN.search(prefix.rstrip())
            if am and re.search(r'\b(Failure\.From|Failure\.Combine|Chain|Caused|Problem)\w*\s*(?:<[^;>]*>)?\s*\([^;]*\b' + re.escape(am.group(1)) + r'\b',
                                text[m.end():member_end]):
                kind = 'failure'
        if kind is None:
            stripped = prefix.strip()
            if stripped == '' or re.fullmatch(r'(?:await\s+)?', stripped):
                kind = 'plain'                      # `Log.X(...);` alone
            elif re.fullmatch(r'(?:\}\s*)?(?:else\s+if\s*\(.*\)|if\s*\(.*\)|else|case\s+[^:;]+:|default\s*:|foreach\s*\(.*\)|for\s*\(.*\)|while\s*\(.*\)|using\s*\(.*\)|lock\s*\(.*\))', stripped, re.S):
                kind = 'plain'                      # `if (cond) Log.X(...);` and the like: logged, not returned
            elif re.fullmatch(r'_\s*=', stripped) or (stripped.endswith('=>') and re.search(r'\bvoid\b', rettype)):
                kind = 'plain'                      # `_ = Log.X(...)` and a void helper whose body is the call
            elif stripped.endswith('=>') and re.search(r'\bIGenericMessage\s+(\w+)\s*(?:<[^>]*>)?\s*\(', stripped):
                kind = 'helper'                     # `IGenericMessage Name(...) => Log.X(...)`, any modifiers
                enclosing = re.search(r'\bIGenericMessage\s+(\w+)\s*(?:<[^>]*>)?\s*\(', stripped).group(1)
            elif re.fullmatch(r'return\s*', stripped) or stripped.endswith('=>'):
                if re.search(r'\b(Result|Unsuccessful|Failure)\b', rettype):
                    kind = 'failure'                # a helper that returns the result built on the message
                elif re.search(r'\bIGenericMessage\b|\bGenericMessage\b|\bIClientMessage\b', rettype):
                    kind = 'helper'                 # a helper that hands the message on
                else:
                    kind = 'other'
            elif re.search(r'\bthrow\b', prefix):
                kind = 'throw'
            else:
                kind = 'other'
        site = {'file': rel, 'line': ln, 'in': enclosing, 'kind': kind,
                'prefix': ' '.join(prefix.split())[-90:], 'ret': rettype[-60:]}
        sites[(cls, meth)].append(site)

# second hop: a helper that hands a message on is a failure use when ITS callers put the message in a failure
helper_names = {s['in'] for ss in sites.values() for s in ss if s['kind'] == 'helper' and s['in']}
helper_failure = {}
if helper_names:
    hre = re.compile(r'\b(' + '|'.join(re.escape(h) for h in helper_names) + r')\s*(?:<[^;>]*>)?\s*\(')
    for rel, text in texts.items():
        low = '/' + rel.lower()
        if '/tests/' in low or '.tests' in low or '/test/' in low:
            continue
        for m in hre.finditer(text):
            s, e = statement_bounds(text, m.start())
            prefix = text[s:m.start()]
            if FAIL_PREFIX.search(prefix):
                helper_failure.setdefault(m.group(1), []).append(f'{rel}')
for ss in sites.values():
    for s in ss:
        if s['kind'] == 'helper':
            s['kind'] = 'failure' if s['in'] in helper_failure else 'other'
            if s['kind'] == 'failure':
                s['via'] = s['in']

out = {}
for (cls, meth), ss in sites.items():
    kinds = [s['kind'] for s in ss]
    has_fail = 'failure' in kinds or 'throw' in kinds
    has_plain = 'plain' in kinds
    has_other = 'other' in kinds
    if has_other:
        verdict = 'not sorted'
    elif has_fail and has_plain:
        verdict = 'both'
    elif has_fail:
        verdict = 'yes'
    elif has_plain:
        verdict = 'no'
    else:
        verdict = 'not sorted'
    first = lambda k: next((s for s in ss if s['kind'] == k), None)
    out[f'{cls}.{meth}'] = {
        'verdict': verdict, 'sites': len(ss),
        'failure': sum(1 for k in kinds if k == 'failure'), 'plain': sum(1 for k in kinds if k == 'plain'),
        'other': sum(1 for k in kinds if k == 'other'), 'throw': sum(1 for k in kinds if k == 'throw'),
        'firstFailure': (first('failure') or {}).get('file', '') and f"{first('failure')['file']}:{first('failure')['line']}",
        'firstOther': (first('other') or {}) and f"{first('other')['file']}:{first('other')['line']} {first('other')['prefix']}",
    }
json.dump(out, open(os.path.join(OUT, 'usage.json'), 'w'), indent=0)
from collections import Counter
print(Counter(v['verdict'] for v in out.values()), file=sys.stderr)
