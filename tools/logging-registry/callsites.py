#!/usr/bin/env python3
"""Pass 2: resolve every call site of every [MessageLogging] method and record the syntactic context it is used in
(failure result, success result, throw, ...).

Usage:  callsites.py [--out DIR]     (reads decls.raw.json and .texts.pkl that scan.py wrote there)

A call is attributed by class name, so two log classes with the same name are ambiguous: analyze.py flags them
("ambiguous-class-name") and the counts that depend on a call site name them.

Contexts:
  failure           the statement holding the call also holds `Failure.From(`, i.e. the message is the
                    message of a failed result built on the spot.
  failure-via-var   the call is assigned to a local (`var m = Log.X(...)`) that a later `Failure.From(... m ...)` in the
                    same member passes. Found by a text search to the end of the member; a message handed on through a
                    field, a lambda or another method is NOT found, so (c) is a floor, not a ceiling.
  success, throw, error-collection, return   as before."""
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
print(f'{len(classes)} log classes', file=sys.stderr)
CALL_RE = re.compile(r'\b(' + '|'.join(re.escape(c) for c in classes) + r')\s*(?:<[\w.,<>?\[\]\s]+>)?\s*\.\s*(\w+)\s*\(')

METHOD_DECL_RE = re.compile(
    r'^[ \t]*(?:\[[^\]]*\]\s*)*(?:(?:public|private|internal|protected|static|async|override|virtual|sealed|partial|new|extern|unsafe)\s+)+'
    r'[\w<>\[\],\.\?\s]+?\b(\w+)\s*\(', re.M)
ASSIGN_RE = re.compile(r'(?:\bvar|\bIGenericMessage|\bGenericMessage|\bIClientMessage)\s+(\w+)\s*=\s*$')

def statement_of(text, pos):
    start = 0
    for ch in (';', '{', '}'):
        i = text.rfind(ch, 0, pos)
        if i > start:
            start = i + 1
    return text[start:pos]

sites = defaultdict(list)
for rel, text in texts.items():
    if not CALL_RE.search(text):
        continue
    line_starts = [0] + [m.end() for m in re.finditer('\n', text)]
    def lineno(p):
        lo, hi = 0, len(line_starts) - 1
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if line_starts[mid] <= p:
                lo = mid
            else:
                hi = mid - 1
        return lo + 1
    mdecls = [(m.start(), m.group(1)) for m in METHOD_DECL_RE.finditer(text)]
    for m in CALL_RE.finditer(text):
        cls, meth = m.group(1), m.group(2)
        if meth not in by_class.get(cls, ()):
            continue
        stmt = statement_of(text, m.start())
        ln = lineno(m.start())
        enclosing, member_end = None, len(text)
        for idx, (p, nm) in enumerate(mdecls):
            if p < m.start():
                enclosing = nm
                member_end = mdecls[idx + 1][0] if idx + 1 < len(mdecls) else len(text)
            else:
                break
        ctx = []
        if re.search(r'\bFailure\.(?:From|Combine)\s*\(', stmt):
            ctx.append('failure')
        else:
            am = ASSIGN_RE.search(stmt.rstrip())
            if am:
                rest = text[m.end():member_end]
                if re.search(r'\bFailure\.(?:From|Combine)\s*\([^;]*\b' + re.escape(am.group(1)) + r'\b', rest):
                    ctx.append('failure-via-var')
        if re.search(r'\bSucceeded\s*\(', stmt):
            ctx.append('success')
        if re.search(r'\bthrow\b', stmt):
            ctx.append('throw')
        if re.search(r'\bAddError\b|\bErrors\.Add\b', stmt):
            ctx.append('error-collection')
        if re.search(r'\breturn\b', stmt):
            ctx.append('return')
        line_text = text[line_starts[ln-1]: text.find('\n', m.start()) if text.find('\n', m.start()) != -1 else len(text)]
        low = '/' + rel.lower()
        sites[(cls, meth)].append({
            'file': rel, 'line': ln, 'in': enclosing,
            'ctx': ctx, 'text': ' '.join(line_text.split())[:240],
            'test': ('/tests/' in low) or ('.tests' in low) or ('/test/' in low),
        })

json.dump({f'{k[0]}.{k[1]}': v for k, v in sites.items()},
          open(os.path.join(OUT, 'callsites.raw.json'), 'w'), indent=0)
tot = sum(len(v) for v in sites.values())
print(f'{tot} call sites for {len(sites)} distinct methods', file=sys.stderr)
