#!/usr/bin/env python3
"""Pass 1: parse every [MessageLogging] declaration under the given source roots.

Usage:  scan.py [--repo DIR] [--out DIR] [--also NAME=DIR ...]

  --repo DIR   the repository worktree to scan (default: the one this script is in). Declarations are read from
               <repo>/public/src; call sites are read from <repo>/public/src and <repo>/public/tests.
  --out DIR    where the raw files go (default: ./out). Never inside a main checkout.
  --also N=D   another source tree read the same way for information only (for example reference-servicetypes);
               its records carry repo N and the domain "(outside)". Repeatable.

Each record carries the project (the nearest folder holding a .csproj) and the domain, which comes from the
repository's own domains.json (first matching rule, project name with a trailing .Tests removed). A project no rule
matches is reported by name and its domain is "(unmatched)": it is never given a guessed domain.

Writes: decls.raw.json, .texts.pkl, projects.json (in --out)."""
import argparse, json, os, pickle, re, sys
from collections import defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
SKIP_DIR_PARTS = ('/obj/', '/bin/', '/.git/', '/.worktrees/', '/.claude/worktrees/',
                  '/archive/', '/backups/', '/node_modules/', '/_archive/')

def arguments():
    ap = argparse.ArgumentParser()
    ap.add_argument('--repo', default=os.path.abspath(os.path.join(HERE, '..', '..', '..')))
    ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
    ap.add_argument('--also', action='append', default=[])
    a = ap.parse_args()
    a.repo = os.path.abspath(a.repo)
    a.out = os.path.abspath(a.out)
    a.also = [tuple(x.split('=', 1)) for x in a.also]
    return a

def source_files(root, subdirs):
    out = []
    for sub in subdirs:
        base = os.path.join(root, sub)
        for dirpath, dirnames, filenames in os.walk(base):
            rel = dirpath[len(root):].replace(os.sep, '/') + '/'
            if any(p in rel for p in SKIP_DIR_PARTS):
                dirnames[:] = []
                continue
            for fn in filenames:
                if fn.endswith(('.cs', '.razor', '.cshtml')):
                    out.append(os.path.join(dirpath, fn))
    return sorted(out)

_project_cache = {}
def project_of(path, stop):
    """The nearest ancestor folder holding a .csproj, as its file stem; None when there is none under `stop`."""
    d = os.path.dirname(path)
    chain = []
    while d.startswith(stop) and len(d) >= len(stop):
        if d in _project_cache:
            res = _project_cache[d]
            break
        try:
            names = [n for n in os.listdir(d) if n.endswith('.csproj')]
        except OSError:
            names = []
        if names:
            res = os.path.splitext(names[0])[0]
            _project_cache[d] = res
            break
        chain.append(d)
        nd = os.path.dirname(d)
        if nd == d:
            res = None
            break
        d = nd
    else:
        res = None
    for c in chain:
        _project_cache[c] = res
    return res

def domain_rules(repo):
    path = os.path.join(repo, 'domains.json')
    if not os.path.isfile(path):
        return None
    with open(path, encoding='utf-8-sig') as f:
        return [(re.compile(r['match']), r['domain']) for r in json.load(f)['rules']]

def domain_of(rules, project):
    if rules is None or project is None:
        return None
    base = re.sub(r'\.Tests$', '', project)
    return next((d for rx, d in rules if rx.match(base)), None)

# ---------- C#-aware paren matching ----------
def match_paren(text, i):
    """i points at '('. Return index just past the matching ')'."""
    depth = 0
    n = len(text)
    while i < n:
        c = text[i]
        if c == '"':
            # raw string?
            if text.startswith('"""', i):
                q = 3
                while text.startswith('"', i + q):
                    q += 1
                close = '"' * q
                j = text.find(close, i + q)
                i = (j + q) if j != -1 else n
                continue
            i = skip_string(text, i)
            continue
        if c == '@' and i + 1 < n and text[i+1] == '"':
            i = skip_verbatim(text, i + 1)
            continue
        if c == "'":
            i += 1
            while i < n:
                if text[i] == '\\':
                    i += 2
                    continue
                if text[i] == "'":
                    i += 1
                    break
                i += 1
            continue
        if c == '/' and i + 1 < n and text[i+1] == '/':
            j = text.find('\n', i)
            i = n if j == -1 else j
            continue
        if c == '(':
            depth += 1
        elif c == ')':
            depth -= 1
            if depth == 0:
                return i + 1
        i += 1
    return n

def skip_string(text, i):
    n = len(text)
    i += 1
    while i < n:
        if text[i] == '\\':
            i += 2
            continue
        if text[i] == '"':
            return i + 1
        if text[i] == '\n':
            return i
        i += 1
    return n

def skip_verbatim(text, i):
    n = len(text)
    i += 1
    while i < n:
        if text[i] == '"':
            if i + 1 < n and text[i+1] == '"':
                i += 2
                continue
            return i + 1
        i += 1
    return n

def split_top_commas(s):
    parts, depth, cur, i, n = [], 0, [], 0, len(s)
    while i < n:
        c = s[i]
        if c == '"':
            if s.startswith('"""', i):
                q = 3
                j = s.find('"""', i + q)
                j = n if j == -1 else j + 3
            else:
                j = skip_string(s, i)
            cur.append(s[i:j]); i = j; continue
        if c == '@' and i + 1 < n and s[i+1] == '"':
            j = skip_verbatim(s, i + 1)
            cur.append(s[i:j]); i = j; continue
        if c in '([{<':
            if c != '<' or re.match(r'<[\w\s,\.\?\[\]]*>', s[i:]):
                depth += 1 if c != '<' else 0
            if c in '([{':
                pass
        if c in '([{':
            depth += 1
        elif c in ')]}':
            depth -= 1
        elif c == ',' and depth == 0:
            parts.append(''.join(cur)); cur = []; i += 1; continue
        cur.append(c); i += 1
    if cur:
        parts.append(''.join(cur))
    return [p.strip() for p in parts if p.strip()]

STR_RE = re.compile(r'@"(?:[^"]|"")*"|"""+.*?"""+|"(?:\\.|[^"\\])*"', re.S)

def literal_text(expr):
    """Join every string literal piece in an expression (handles concatenation)."""
    pieces = []
    for m in STR_RE.finditer(expr):
        raw = m.group(0)
        if raw.startswith('@"'):
            pieces.append(raw[2:-1].replace('""', '"'))
        elif raw.startswith('"""'):
            pieces.append(raw.strip('"'))
        else:
            body = raw[1:-1]
            body = body.replace('\\"', '"').replace('\\n', '\n').replace('\\t', '\t').replace('\\\\', '\\')
            pieces.append(body)
    return ''.join(pieces) if pieces else None

LEVELS = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical', 'None']
LEVEL_RANK = {l: i for i, l in enumerate(LEVELS)}

CLASS_RE = re.compile(r'^\s*(?:\[[^\]]*\]\s*)*(?:public|internal|private|protected|static|partial|sealed|abstract|\s)*\b(?:class|record|struct)\s+(\w+)', re.M)
NS_RE = re.compile(r'^\s*namespace\s+([\w\.]+)', re.M)
TYPECODE_RE = re.compile(r'\[MessageLoggingTypeCode\(\s*"([^"]+)"')
ATTR_RE = re.compile(r'\[\s*MessageLogging\s*\(')

def parse_file(relpath, text, project, domain, repo_name):
    lines_start = [0]
    for m in re.finditer('\n', text):
        lines_start.append(m.end())
    def lineno(pos):
        lo, hi = 0, len(lines_start) - 1
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if lines_start[mid] <= pos:
                lo = mid
            else:
                hi = mid - 1
        return lo + 1

    classes = [(m.start(), m.group(1)) for m in CLASS_RE.finditer(text)]
    nss = [(m.start(), m.group(1)) for m in NS_RE.finditer(text)]
    typecodes = [(m.start(), m.group(1)) for m in TYPECODE_RE.finditer(text)]

    def before(lst, pos, default=None):
        val = default
        for p, v in lst:
            if p < pos:
                val = v
            else:
                break
        return val

    recs = []
    for m in ATTR_RE.finditer(text):
        open_paren = text.index('(', m.start())
        end = match_paren(text, open_paren)
        args_src = text[open_paren + 1:end - 1]
        args = split_top_commas(args_src)
        rec = {'eventId': None, 'level': None, 'message': None, 'eventName': None,
               'severity': None, 'autoMapSeverity': None, 'typeCodeAttr': None,
               'skipEnabledCheck': None}
        positional = []
        for a in args:
            nm = re.match(r'^(\w+)\s*=\s*(.*)$', a, re.S)
            if nm and nm.group(1) in ('EventId', 'Level', 'Message', 'EventName', 'Severity',
                                      'AutoMapSeverity', 'TypeCode', 'SkipEnabledCheck'):
                k, v = nm.group(1), nm.group(2).strip()
                if k == 'EventId':
                    dm = re.fullmatch(r'(-?\d+)', v)
                    rec['eventId'] = int(dm.group(1)) if dm else None
                    if not dm:
                        rec['eventIdExpr'] = v
                elif k == 'Level':
                    lv = re.search(r'LogLevel\.(\w+)', v)
                    rec['level'] = lv.group(1) if lv else v
                elif k == 'Message':
                    rec['message'] = literal_text(v) or v
                elif k == 'EventName':
                    rec['eventName'] = literal_text(v) or v
                elif k == 'Severity':
                    sv = re.search(r'MessageSeverity\.(\w+)', v)
                    rec['severity'] = sv.group(1) if sv else v
                elif k == 'AutoMapSeverity':
                    rec['autoMapSeverity'] = v.strip().startswith('true')
                elif k == 'TypeCode':
                    rec['typeCodeAttr'] = literal_text(v) or v
                elif k == 'SkipEnabledCheck':
                    rec['skipEnabledCheck'] = v.strip().startswith('true')
            else:
                positional.append(a)
        for a in positional:
            if re.match(r'^-?\d+$', a.strip()):
                rec['eventId'] = int(a.strip())
            elif 'LogLevel.' in a:
                rec['level'] = re.search(r'LogLevel\.(\w+)', a).group(1)
            elif '"' in a:
                rec['message'] = literal_text(a) or a
        # ---- method declaration following the attribute ----
        tail = text[end:end + 1800]
        # strip leading trivia: whitespace, comments, further attributes
        k = 0
        while k < len(tail):
            if tail[k] in ' \t\r\n':
                k += 1; continue
            if tail.startswith('//', k):
                j = tail.find('\n', k); k = len(tail) if j == -1 else j + 1; continue
            if tail.startswith('/*', k):
                j = tail.find('*/', k); k = len(tail) if j == -1 else j + 2; continue
            if tail[k] == '[':
                j = tail.find(']', k); k = len(tail) if j == -1 else j + 1; continue
            break
        decl_start = k
        semi = tail.find(';', decl_start)
        brace = tail.find('{', decl_start)
        stop = min(x for x in (semi if semi != -1 else 10**9, brace if brace != -1 else 10**9, len(tail)))
        decl = ' '.join(tail[decl_start:stop].split())
        mm = re.search(r'\b(\w+)\s*\(', decl)
        method = mm.group(1) if mm else None
        params = ''
        if mm:
            pidx = decl.index('(', mm.start(1))
            pend = match_paren(decl, pidx)
            params = decl[pidx + 1:pend - 1]
        loggerm = re.search(r'ILogger<\s*([\w\.<>]+)\s*>', params) or re.search(r'\b(ILogger)\b', params)
        logger_type = loggerm.group(1) if loggerm else None
        rettype = re.search(r'(?:partial\s+)([\w\.<>\?]+)\s+' + re.escape(method or '') + r'\s*\(', decl)
        # ---- preceding // comments (argued decisions) ----
        line_start = text.rfind('\n', 0, m.start()) + 1
        notes, why = [], False
        cursor = line_start
        for _ in range(12):
            prev_end = cursor - 1
            if prev_end <= 0:
                break
            prev_start = text.rfind('\n', 0, prev_end) + 1
            ln = text[prev_start:prev_end].strip()
            cursor = prev_start
            if ln.startswith('///'):
                continue
            if ln.startswith('//'):
                notes.append(ln.lstrip('/ ').strip())
                continue
            break
        notes.reverse()
        joined_notes = ' '.join(notes)
        if re.search(r'\bWhy\b', joined_notes) or re.search(r'\bnot\s+(Error|Warning|Information|Debug|Trace|Critical)\b', joined_notes):
            why = True
        # xml doc summary
        xml = []
        cur2 = line_start
        for _ in range(20):
            prev_end = cur2 - 1
            if prev_end <= 0:
                break
            prev_start = text.rfind('\n', 0, prev_end) + 1
            ln = text[prev_start:prev_end].strip()
            cur2 = prev_start
            if ln.startswith('///'):
                xml.append(ln.lstrip('/ ').strip())
                continue
            if ln.startswith('//'):
                continue
            break
        xml.reverse()
        summary = ' '.join(xml)
        sm = re.search(r'<summary>(.*?)</summary>', summary, re.S)
        summary = re.sub(r'<[^>]+>', ' ', sm.group(1)).strip() if sm else None
        if summary:
            summary = ' '.join(summary.split())

        recs.append({
            'file': relpath,
            'repo': repo_name,
            'project': project,
            'domain': domain,
            'line': lineno(m.start()),
            'namespace': before(nss, m.start()),
            'class': before(classes, m.start()),
            'typeCode': rec.get('typeCodeAttr') or before(typecodes, m.start()) or 'FDW',
            'method': method,
            'level': rec['level'],
            'levelDynamic': bool(re.search(r'\bLogLevel\s+\w+', params)),
            'eventId': rec['eventId'],
            'eventIdExpr': rec.get('eventIdExpr'),
            'message': rec['message'],
            'eventName': rec['eventName'],
            'severity': rec['severity'],
            'autoMapSeverity': rec['autoMapSeverity'],
            'skipEnabledCheck': rec['skipEnabledCheck'],
            'params': ' '.join(params.split()),
            'loggerType': logger_type,
            'summary': summary,
            'notes': joined_notes or None,
            'argued': why,
        })
    return recs

def main():
    a = arguments()
    os.makedirs(a.out, exist_ok=True)
    trees = [(os.path.basename(a.repo), a.repo, ('public/src',), ('public/src', 'public/tests'), True)]
    for name, path in a.also:
        path = os.path.abspath(path)
        subs = tuple(s for s in ('public/src', 'src') if os.path.isdir(os.path.join(path, s)))[:1]
        trees.append((name, path, subs or ('.',), subs or ('.',), False))
    decls, texts, projects, unmatched = [], {}, {}, set()
    for repo_name, root, decl_subs, call_subs, is_main in trees:
        rules = domain_rules(root) if is_main else None
        files = source_files(root, call_subs)
        decl_dirs = tuple(os.path.join(root, s) + os.sep for s in decl_subs)
        for p in files:
            try:
                t = open(p, encoding='utf-8-sig', errors='replace').read()
            except OSError:
                continue
            rel = os.path.relpath(p, root).replace(os.sep, '/')
            key = rel if is_main else f'{repo_name}:{rel}'
            texts[key] = t
            if p.endswith('.cs') and '[MessageLogging' in t and p.startswith(decl_dirs):
                project = project_of(p, root)
                domain = domain_of(rules, project) if is_main else '(outside)'
                if domain is None:
                    domain = '(unmatched)'
                    unmatched.add(project or '(no project)')
                projects[project] = domain
                got = parse_file(key, t, project, domain, repo_name)
                for rec in got:
                    expr = rec.get('eventIdExpr')
                    if rec['eventId'] is None and expr:
                        cm = re.search(r'\bconst\s+int\s+' + re.escape(expr.split('.')[-1]) + r'\s*=\s*(-?\d+)\s*;', t)
                        if cm:
                            rec['eventId'] = int(cm.group(1))
                            rec['eventIdFromConst'] = expr
                decls.extend(got)
    print(f'{len(texts)} files scanned, {len(decls)} declarations', file=sys.stderr)
    if unmatched:
        print('PROJECTS NO domains.json RULE MATCHES (domain left "(unmatched)"): ' + ', '.join(sorted(unmatched)), file=sys.stderr)
    json.dump({'decls': decls}, open(os.path.join(a.out, 'decls.raw.json'), 'w'), indent=0)
    json.dump(projects, open(os.path.join(a.out, 'projects.json'), 'w'), indent=0, sort_keys=True)
    with open(os.path.join(a.out, '.texts.pkl'), 'wb') as f:
        pickle.dump(texts, f, protocol=4)

if __name__ == '__main__':
    main()
