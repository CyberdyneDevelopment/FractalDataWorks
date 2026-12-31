#!/usr/bin/env python3
"""Renumbering phase 1 (FDW-6024): writes the proposed band-1 EventId of each "log line" row of the table.

Usage (from the repository root):
  apply_phase1.py apply [--domain D | --package P] [--table T] [--who W] [--applied FILE] [--dry]
  apply_phase1.py mark  --applied FILE --commit SHA [--table T]

apply  Takes ONLY the rows of RESULTCODE-RENUMBERING.tsv whose status is "move" and whose kind is "log line"; every other
       row is never read for writing. A row is also held (not written, listed) when RESULTCODE-RENUMBERING-who.tsv says
       its old number equals a named result code's number (a number named only in a list line is moved): those go to phase 2. For each row it opens the row's file, starts at the
       row's line, reads the attribute up to the declaration "partial IGenericMessage <Method>(" and requires
         - that the method is the row's method, and
         - exactly one "EventId = <old>" in that attribute (or a first positional <old>).
       Only then is the number replaced by the proposed one. A row that fails a check is refused whole, nothing of it is
       written, and it is listed with the reason; the exit code is 1 if any row was refused. Bytes outside the number are
       untouched (CRLF, BOM). Numbers are never edited by hand: if a row is refused or the tree differs, rerun table.py.
mark   Adds (or fills) the column "done in" of the table with SHA for every row key listed in the --applied file.
"""
import argparse, csv, os, re, sys

TABLE = 'RESULTCODE-RENUMBERING.tsv'
WHO = 'RESULTCODE-RENUMBERING-who.tsv'
DONE = 'done in'


def read_table(path):
    with open(path, encoding='utf-8', newline='') as f:
        text = f.read()
    nl = '\r\n' if '\r\n' in text else '\n'
    rd = csv.reader(text.split(nl), delimiter='\t', quoting=csv.QUOTE_NONE)
    recs = [r for r in rd if r]
    return recs[0], recs[1:], nl


def key_of(r):
    return r['logClass.method'] + ' ' + r['oldNumber']


def held_keys(who_path):
    held = {}
    with open(who_path, encoding='utf-8', newline='') as f:
        for r in csv.DictReader(f, delimiter='\t', quoting=csv.QUOTE_NONE):
            # Coordinator's ruling (FDW-6024, 2026-11-15): a row whose number is only named in a list line moves (the list
            # belongs to another, returned message that keeps the number); a row on a named result code's number is held.
            if r['namedSameNumber'] not in ('-', ''):
                held[r['row']] = 'same number as a named result code (phase 2)'
    return held


DECL = re.compile(r'\bpartial\s+IGenericMessage\s+(\w+)\s*\(')


def apply_row(r, dry):
    """Returns (ok, reason)."""
    path, line = r['file:line'].rsplit(':', 1)
    line = int(line)
    if not os.path.isfile(path):
        return False, 'file not found: ' + path
    with open(path, 'rb') as f:
        raw = f.read()
    bom = raw.startswith(b'\xef\xbb\xbf')
    text = raw[3:].decode('utf-8') if bom else raw.decode('utf-8')
    starts = [0]
    for m in re.finditer('\n', text):
        starts.append(m.end())
    if line > len(starts):
        return False, 'line %d is past the end of the file' % line
    begin = starts[line - 1]
    m = DECL.search(text, begin)
    if not m:
        return False, 'no "partial IGenericMessage <Method>(" after line %d' % line
    method = r['logClass.method'].split('.', 1)[1]
    if m.group(1) != method:
        return False, 'the declaration after line %d is %s, not %s' % (line, m.group(1), method)
    attr = text[begin:m.start()]
    if attr.count('[MessageLogging') != 1:
        return False, 'the span line %d to the declaration holds %d [MessageLogging attributes, expected 1' % (line, attr.count('[MessageLogging'))
    old, new = r['oldNumber'], r['proposedNumber']
    named = list(re.finditer(r'\bEventId\s*=\s*(' + re.escape(old) + r')\b(?!\s*[\w.])', attr))
    other = list(re.finditer(r'\bEventId\s*=', attr))
    if len(named) == 1 and len(other) == 1:
        s = begin + named[0].start(1)
        e = begin + named[0].end(1)
    elif not other:
        pos = re.match(r'(\s*\[MessageLogging\(\s*)(' + re.escape(old) + r')\b', attr)
        if not pos:
            return False, 'no EventId = %s in the attribute' % old
        s = begin + pos.start(2)
        e = begin + pos.end(2)
    else:
        return False, 'the attribute states EventId %d times and %s matches %d of them (expected one EventId, equal to the old number)' % (len(other), old, len(named))
    if not re.fullmatch(r'\d{5}', new) or not new.startswith('1'):
        return False, 'proposed number %r is not a band-1 number' % new
    if not dry:
        out = text[:s] + new + text[e:]
        with open(path, 'wb') as f:
            f.write((b'\xef\xbb\xbf' if bom else b'') + out.encode('utf-8'))
    return True, ''


def do_apply(a):
    header, recs, _ = read_table(a.table)
    col = {h: i for i, h in enumerate(header)}
    rows = [dict(zip(header, r)) for r in recs]
    held = held_keys(a.who)
    todo = [r for r in rows if r['status'] == 'move' and r['kind'] == 'log line']
    if a.domain:
        todo = [r for r in todo if r['domain'] == a.domain]
    if a.package:
        todo = [r for r in todo if r['package'] == a.package]
    done, refused, hold = [], [], []
    # two rows of one file are written one after the other; each re-reads the file
    for r in todo:
        k = key_of(r)
        if k in held:
            hold.append((k, held[k]))
            continue
        ok, why = apply_row(r, a.dry)
        (done if ok else refused).append((k, r['oldNumber'], r['proposedNumber'], r['file:line']) if ok else (k, why))
    for k, o, n, loc in done:
        print('%s  %s -> %s  %s' % (k, o, n, loc))
    for k, why in hold:
        print('HELD     %s: %s' % (k, why))
    for k, why in refused:
        print('REFUSED  %s: %s' % (k, why))
    print('rows selected %d, %s %d, held %d, refused %d' % (len(todo), 'would write' if a.dry else 'written', len(done), len(hold), len(refused)))
    if a.applied and not a.dry:
        with open(a.applied, 'a', encoding='utf-8', newline='') as f:
            for k, *_ in done:
                f.write(k + '\n')
    return 1 if refused else 0


def do_mark(a):
    header, recs, nl = read_table(a.table)
    if DONE not in header:
        header.append(DONE)
    di = header.index(DONE)
    keys = set(l.rstrip('\r\n') for l in open(a.applied, encoding='utf-8') if l.strip())
    ki, oi = header.index('logClass.method'), header.index('oldNumber')
    n = 0
    out = []
    for r in recs:
        r = r + [''] * (len(header) - len(r))
        if r[ki] + ' ' + r[oi] in keys:
            r[di] = a.commit
            n += 1
        out.append(r)
    with open(a.table, 'w', encoding='utf-8', newline='') as f:
        f.write('\t'.join(header) + nl)
        for r in out:
            f.write('\t'.join(r) + nl)
    print('marked %d of %d keys' % (n, len(keys)))
    return 0 if n == len(keys) else 1


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest='cmd', required=True)
    p = sub.add_parser('apply')
    p.add_argument('--domain')
    p.add_argument('--package')
    p.add_argument('--table', default=TABLE)
    p.add_argument('--who', default=WHO)
    p.add_argument('--applied')
    p.add_argument('--dry', action='store_true')
    q = sub.add_parser('mark')
    q.add_argument('--applied', required=True)
    q.add_argument('--commit', required=True)
    q.add_argument('--table', default=TABLE)
    a = ap.parse_args()
    return do_apply(a) if a.cmd == 'apply' else do_mark(a)


if __name__ == '__main__':
    sys.exit(main())
