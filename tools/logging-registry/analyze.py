#!/usr/bin/env python3
"""Pass 3: judge every declaration's level against its number and emit the registry.

Usage:  analyze.py [--out DIR]     (reads decls.raw.json and callsites.raw.json that scan.py and callsites.py wrote)

THE 2.0 BAND RULE (FDW-6016; 2026-11-15 "Renumber each one", FDW-5820): band = number // 10000. Bands 2 to 15 are
the failure bands (2 Validation, 3 Missing, 4 Conflict, 5 Auth, 6 Configuration, 7 Dependency, 8 Transient,
9 Internal, 10 Forbidden, 11 GatewayTimeout, 12 Refused, 13 PayloadTooLarge, 14 NotAcceptable, 15 TooManyRequests).
Band 1 (10000-19999) is not a failure band (10010 is Cancelled). Band 0 (below 10000) is the old, reserved range.
The old script folded bands 10 to 15 into 9; it does not any more.

The findings of FDW-6016 (a to e), as flags:
  (a) failure-level-below-20000        Warning, Error or Critical, numbered below 20000
  (b) low-level-at-or-above-20000      Trace, Debug or Information, numbered 20000 or above
  (c) failure-result-below-20000       returned through Failure.From(...) at a production call site and
                                       numbered below 20000, whatever its level
  (d) failure-result-no-event-id       returned through Failure.From(...) and no EventId stated on the attribute
  (e) number-below-10000               numbered 1 to 9999 (reserved and invalid in the catalog), whatever the level or use

Rubrics applied (both are prior, shipped decisions in this workspace):
  FDW-583 severity — level follows the OUTCOME, not whether it threw.
    Error = the operation could not complete (incl. non-exception failure paths)
    Warning = expected/handled denial, validation, retry, fallback
    Information = operator-actionable milestone only
    Debug/Trace = success-path breadcrumbs, never the sole record of a failure
  Verbosity (2026-08-20) — Trace = "about-to" records and per-item loop bodies;
    Debug = per-call outcomes, cache hits, resolution; Information = lifecycle,
    config loaded, user-initiated state change, health TRANSITIONS.
  ResultCode bands — the EventId IS the result code; Id/10000 is the category and
    IsFailure => Id >= 20000. A level that contradicts its own band is a defect in
    one of the two.
"""
import argparse, json, os, re, csv
from collections import defaultdict, Counter

ap = argparse.ArgumentParser()
ap.add_argument('--out', default=os.path.join(os.getcwd(), 'out'))
OUT = os.path.abspath(ap.parse_args().out)
decls = json.load(open(os.path.join(OUT, 'decls.raw.json')))['decls']
sites = json.load(open(os.path.join(OUT, 'callsites.raw.json')))

LEVELS = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical']
RANK = {l: i for i, l in enumerate(LEVELS)}
LOW = {'Trace', 'Debug', 'Information'}

BANDS = {0: 'reserved (below 10000)', 1: 'non-failure', 2: 'Validation', 3: 'Missing', 4: 'Conflict', 5: 'Auth',
         6: 'Configuration', 7: 'Dependency', 8: 'Transient', 9: 'Internal', 10: 'Forbidden',
         11: 'GatewayTimeout', 12: 'Refused', 13: 'PayloadTooLarge', 14: 'NotAcceptable', 15: 'TooManyRequests'}
FIRST_FAILURE_NUMBER = 20000
LAST_BAND = 15

# Gerunds that name an OUTCOME or a one-shot state, not an "about-to" record.
# This list is the 2026-08-20 correction: a bulk participle heuristic matched these
# and 13 demotions had to be reverted.
GERUND_NOUNS = {'Binding', 'Containing', 'Coupling', 'Existing', 'Naming', 'Nothing',
                'Routing', 'Trailing', 'Setting', 'Signing', 'Monitoring', 'Missing',
                'Warning', 'Mapping', 'Pending', 'Remaining', 'Building', 'Heading',
                'Meaning', 'Ordering', 'Grouping', 'Handling', 'Logging', 'Encoding',
                'Scheduling', 'Tracking', 'Being', 'Timing', 'Sizing', 'Backing',
                'Working', 'Running', 'Living', 'Leading', 'Landing', 'Recording',
                'Reporting', 'Rating', 'Ranking', 'Testing', 'Casing', 'Spacing'}

ACTION_PARTICIPLES = re.compile(
    r'^(Fetching|Creating|Listing|Starting|Attempting|Loading|Saving|Deleting|Updating|'
    r'Querying|Executing|Sending|Registering|Resolving|Opening|Closing|Writing|Reading|'
    r'Adding|Removing|Applying|Checking|Validating|Processing|Initializing|Disposing|'
    r'Retrying|Connecting|Requesting|Publishing|Subscribing|Importing|Exporting|Parsing|'
    r'Generating|Rendering|Invoking|Calling|Dispatching|Enqueuing|Scanning|Searching|'
    r'Refreshing|Reloading|Restarting|Stopping|Cancelling|Canceling|Acquiring|Releasing|'
    r'Serializing|Deserializing|Compiling|Migrating|Seeding|Uploading|Downloading|'
    r'Copying|Moving|Renaming|Merging|Committing|Pushing|Pulling|Cloning|Syncing|'
    r'Evaluating|Calculating|Computing|Transforming|Aggregating|Filtering|Sorting|'
    r'Preparing|Configuring|Provisioning|Deploying|Installing|Authenticating|Authorizing)\b')

FAIL_WORDS = re.compile(
    r'\b(fail(ed|s|ure)?|could not|couldn.t|cannot|can.t|unable|refus\w*|invalid|'
    r'missing|not found|no such|denied|reject\w*|error|timed out|timeout|abort\w*|'
    r'unexpected|corrupt\w*|unreadable|unavailable|crashed|threw|exception|conflict|'
    r'duplicate|violat\w*|forbidden|unauthori\w*|expired|exhausted|out of|broken)\b', re.I)

BENIGN_WORDS = re.compile(
    r'\b(succeed\w*|success\w*|completed|complete\b|loaded|created|registered|cached|'
    r'found|resolved|ready|initialized|started|finished|added|updated|saved|served|'
    r'assembled|bound|matched|applied|returning|returned)\b', re.I)

# Cancellation and host-shutdown paths are EXPECTED, not failures: the rubric puts
# them at Debug/Trace even though they arrive on an exception and return a failure result.
CANCELLATION = re.compile(
    r'\b(cancel\w*|shutdown|shutting down|teardown|tearing down|interrupt\w*|'
    r'already exited|disconnected|circuit was already|navigation)\b', re.I)

# "No factory registered", "not yet implemented" — a negation turns benign wording into
# failure wording. Without this guard the success-wording rule fires on the negated form.
NEGATION = re.compile(r'\b(no|not|never|without|none|nothing|neither|nor|un\w+able)\b', re.I)

PAYLOAD = re.compile(r'\{(sql|sqlText|tsql|query|queryText|commandText|command|statement|script)\}', re.I)

HARD_FAIL = re.compile(
    r'\b(fail(ed|ure)|could not|cannot|unable|unexpected|corrupt\w*|unreadable|crashed|'
    r'threw|exception|abort\w*)\b', re.I)

def band_of(eid):
    # No folding: band 10 is Forbidden, not Internal. A number above band 15 has a band of its own and is flagged.
    return None if eid is None else eid // 10000

# ---- duplicate result codes -------------------------------------------------
dupmap = defaultdict(list)
for d in decls:
    if d['eventId'] is not None:
        dupmap[(d['typeCode'], d['eventId'])].append(d)

classrepo = defaultdict(set)
for d in decls:
    classrepo[d['class']].add(f"{d.get('repo')}:{d.get('project')}")

rows = []
for d in decls:
    key = f"{d['class']}.{d['method']}"
    all_sites = sites.get(key, [])
    prod_sites = [s for s in all_sites if not s['test']]
    test_sites = [s for s in all_sites if s['test']]
    is_template = ('/templates/' in '/' + d['file']) or ('template' in os.path.basename(d['file']).lower()) \
                  or ('/fdw-starter-kit/' in '/' + d['file'])
    is_test_decl = ('/tests/' in '/' + d['file']) or ('.Tests' in d['file'])
    lvl = d['level']
    rank = RANK.get(lvl)
    b = band_of(d['eventId'])
    text = ' '.join(filter(None, [d['method'] or '', d['message'] or '', d['summary'] or '']))
    msg = d['message'] or ''
    flags, proposed, why = [], None, []

    def add(code, sev, note):
        flags.append({'code': code, 'sev': sev, 'note': note})

    if lvl is None:
        add('level-missing', 'high' if not is_template else 'info',
            'No Level on the attribute — defaults to LogLevel.None, so the record never emits.')
    if d['eventId'] is None and not is_template:
        add('no-result-code', 'medium', 'No EventId/result code on the attribute.')

    # --- rule A: used as the message of a failure result, declared below Warning
    fail_ctx = [s for s in prod_sites if ('failure' in s['ctx'] or 'failure-via-var' in s['ctx']
                                          or 'throw' in s['ctx'] or 'error-collection' in s['ctx'])]
    failure_result_sites = [s for s in prod_sites if 'failure' in s['ctx'] or 'failure-via-var' in s['ctx']]
    cancellation = bool(CANCELLATION.search(text))
    if fail_ctx and rank is not None and rank < RANK['Warning']:
        add('failure-use-below-warning', 'medium' if cancellation else 'high',
            f"Carried as the message of a failure result at {len(fail_ctx)} site(s) but declared {lvl}. "
            "FDW-583: a failure's sole record is never Debug/Trace/Information."
            + (' Reads as a cancellation/shutdown path, where a low level is defensible — '
               'but it is still returned to the caller as a failure.' if cancellation else ''))
        if not cancellation:
            proposed = 'Error' if HARD_FAIL.search(text) else 'Warning'
            why.append('failure call-site context')

    # --- rule B: the 2.0 band rule against the level and the use (findings a to d of FDW-6016)
    if b is not None and b > LAST_BAND:
        add('band-out-of-range', 'high',
            f"Number {d['eventId']} is in band {b}; the bands end at {LAST_BAND} (159999).")
    if b is not None and rank is not None:
        if b < 2 and rank >= RANK['Warning']:
            add('failure-level-below-20000', 'medium',
                f"Number {d['eventId']} is in {BANDS[b]} (below 20000, not a failure band) but the level is {lvl}. "
                "One of the two is wrong: by the 2.0 rule a failure-level message is numbered 20000 or above.")
        elif b >= 2 and rank < RANK['Warning']:
            add('low-level-at-or-above-20000', 'medium',
                f"Number {d['eventId']} is in the {BANDS.get(b, 'band ' + str(b))} band (a failure band) but the "
                f"level is {lvl}. Either it is not really a failure, or the level is too low.")
        elif b == 0 and not is_template:
            pass
    if d['eventId'] is not None and 1 <= d['eventId'] <= 9999 and not is_template:
        add('number-below-10000', 'medium',
            f"Number {d['eventId']} is in 1 to 9999: the catalog calls 1 to 9999 reserved and invalid (0 is the sentinel); "
            "ResultTypes.ByCode answers NotFound below 10000 and the HTTP mapper ignores such a code.")
    if b is not None and b < 2 and failure_result_sites:
        add('failure-result-below-20000', 'high',
            f"Number {d['eventId']} ({BANDS[b]}) is the message of a failed result at "
            f"{len(failure_result_sites)} production call site(s): {failure_result_sites[0]['file']}:"
            f"{failure_result_sites[0]['line']}. ResultTypes.ByCode hands a result numbered below 20000 to a "
            "non-failure option.")
    if d['eventId'] is None and failure_result_sites and not is_template:
        add('failure-result-no-event-id', 'high',
            f"No EventId stated ({'expression ' + d['eventIdExpr'] if d.get('eventIdExpr') else 'none'}) and the "
            f"message is the message of a failed result at {len(failure_result_sites)} production call site(s): "
            f"{failure_result_sites[0]['file']}:{failure_result_sites[0]['line']}. The generator hashes the method "
            "name for the number; a result built from it carries a number nobody chose.")

    # --- rule C: takes an Exception but is not an error
    if re.search(r'\bException\b', d['params'] or '') and rank is not None:
        if rank < RANK['Warning'] and CANCELLATION.search(text):
            add('cancellation-path', 'info',
                f"Takes an Exception but reads as a cancellation/shutdown path; {lvl} is correct "
                "under the rubric (expected, not a failure).")
        elif rank < RANK['Warning']:
            add('exception-param-below-warning', 'high',
                f"Takes an Exception parameter but is declared {lvl}.")
            proposed = proposed or 'Error'
            why.append('exception parameter')
        elif rank == RANK['Warning']:
            add('exception-param-at-warning', 'info',
                'Takes an Exception but is Warning — legitimate only if the failure is handled.')

    # --- rule D: "about-to" record at Information or above
    first_word = re.match(r'([A-Z][a-z]+)', d['method'] or '')
    fw = first_word.group(1) if first_word else ''
    msg_starts_participle = bool(re.match(r'^\s*(\w+ing)\b', msg))
    name_is_about_to = bool(ACTION_PARTICIPLES.match(d['method'] or '')) and \
        not re.search(r'(Failed|Failure|Error|Missing|NotFound|Invalid|Refused|Denied|Unavailable)$',
                      d['method'] or '')
    if name_is_about_to and fw not in GERUND_NOUNS and rank is not None \
       and rank >= RANK['Information'] and not d['argued'] and not FAIL_WORDS.search(text):
        add('about-to-at-information', 'medium' if rank == RANK['Information'] else 'high',
            f"Reads as an about-to record ('{fw}') declared {lvl}. Verbosity rubric puts about-to "
            "records at Trace.")
        if rank == RANK['Information'] and not proposed:
            proposed = 'Trace'
            why.append('about-to record')

    # --- rule D2: statement text in the message at Information or above, on a success path.
    # Per-query payload is a per-call record: Debug at most (verbosity rubric). Failure records
    # SHOULD carry the statement, so this only fires below Warning.
    if rank == RANK['Information'] and PAYLOAD.search(msg) and not d['argued']:
        add('payload-at-information', 'high',
            "Interpolates statement/query/command text into an Information record. That fires per "
            "call and reaches production (Default: Information). Per-call records are Debug; "
            "about-to records are Trace.")
        if not proposed:
            proposed = 'Debug'
            why.append('per-call payload at Information')

    # --- rule D3: the method name claims a level the attribute does not declare
    nm_level = re.match(r'^(Trace|Debug)(?=[A-Z])', d['method'] or '')
    if nm_level and rank is not None and rank > RANK[nm_level.group(1)]:
        add('name-says-lower-level', 'high',
            f"Named '{d['method']}' but declared {lvl}. The name and the attribute disagree.")
        # The name wins over the payload rule: it records what the author meant the level to be.
        proposed = nm_level.group(1)
        why.append('method name states the level')

    # --- rule E: wording contradicts level
    if rank is not None and (FAIL_WORDS.search(text) or NEGATION.search(msg)) \
       and rank < RANK['Warning'] and not d['argued']:
        add('failure-wording-low-level', 'medium' if rank == RANK['Information'] else 'info',
            f"Message reads as a failure but is declared {lvl}. Legitimate only when the caller "
            "treats it as a non-event (probe miss, optional lookup).")
    if rank is not None and rank >= RANK['Warning'] and BENIGN_WORDS.search(text) \
       and not FAIL_WORDS.search(text) and not NEGATION.search(text) and not d['argued']:
        add('success-wording-high-level', 'medium',
            f"Message reads as a success/outcome but is declared {lvl}.")

    # --- rule F: nothing calls it
    if not all_sites and not is_template:
        add('dead', 'info' if rank is None or rank < RANK['Warning'] else 'medium',
            'No call site anywhere in the workspace — the level cannot be observed. '
            'Delete it or wire it up.')
    elif not prod_sites and test_sites:
        add('test-only', 'info', 'Only called from tests.')

    # --- rule G: duplicate result code
    group = dupmap.get((d['typeCode'], d['eventId']), [])
    if len(group) > 1:
        others = [f"{g['class']}.{g['method']} ({g['level']})" for g in group
                  if not (g['file'] == d['file'] and g['line'] == d['line'])]
        differing = len({g['level'] for g in group}) > 1
        legacy = (d['eventId'] or 0) < 10000
        add('duplicate-legacy-code' if legacy else 'duplicate-result-code',
            ('high' if differing else 'medium') if not legacy else 'info',
            f"{d['typeCode']}-{d['eventId']} is also used by: " + '; '.join(others[:6])
            + ('' if len(others) <= 6 else f' (+{len(others)-6} more)')
            + ('. The levels differ.' if differing else '.'))

    # --- rule I: explicit severity override disagreeing with the level
    if d['autoMapSeverity'] is False and d['severity']:
        mapped = {'Trace': 'Trace', 'Debug': 'Debug', 'Information': 'Information',
                  'Warning': 'Warning', 'Error': 'Error', 'Critical': 'Critical'}.get(lvl)
        if mapped and d['severity'] != mapped:
            add('severity-override', 'medium',
                f"AutoMapSeverity=false with Severity={d['severity']} against Level={lvl}.")

    if lvl == 'Critical':
        add('critical', 'info', 'Critical — read the justification; Critical means the host cannot '
                                'do the thing it exists for.')
    if d['argued']:
        add('argued-decision', 'info',
            'Carries a "// Why" comment above the declaration — an argued decision. '
            'Do not re-level without reading it.')
    if len(classrepo[d['class']]) > 1:
        add('ambiguous-class-name', 'info',
            f"Class name also exists in: {', '.join(sorted(classrepo[d['class']]))}. "
            "Call sites may be attributed across repos.")

    sevs = [f['sev'] for f in flags if f['code'] not in ('critical', 'argued-decision',
                                                         'ambiguous-class-name', 'legacy-event-id',
                                                         'duplicate-legacy-code', 'cancellation-path',
                                                         'test-only', 'dead')]
    verdict = 'suspect' if 'high' in sevs else ('review' if 'medium' in sevs else 'ok')
    if is_template:
        verdict = 'template'

    rows.append({
        'id': f"{d['typeCode']}:{d['class']}.{d['method']}",
        'repo': d.get('repo') or d['file'].split('/')[0], 'domain': d.get('domain'), 'project': d.get('project'),
        'class': d['class'], 'method': d['method'], 'level': lvl, 'levelDynamic': d.get('levelDynamic'),
        'typeCode': d['typeCode'], 'eventIdExpr': d.get('eventIdExpr'), 'eventIdFromConst': d.get('eventIdFromConst'),
        'resultCode': (f"{d['typeCode']}-{d['eventId']}" if d['eventId'] is not None
                       else (d.get('eventIdExpr') or '')),
        'eventId': d['eventId'], 'band': b, 'bandName': BANDS.get(b) if b is not None else None,
        'message': d['message'], 'summary': d['summary'], 'notes': d['notes'],
        'params': d['params'], 'loggerType': d['loggerType'],
        'namespace': d['namespace'], 'file': d['file'], 'line': d['line'],
        'severity': d['severity'], 'autoMapSeverity': d['autoMapSeverity'],
        'argued': d['argued'], 'isTemplate': is_template, 'isTestDecl': is_test_decl,
        'calls': len(prod_sites), 'testCalls': len(test_sites),
        'failureUses': len(fail_ctx), 'failureResultSites': len(failure_result_sites),
        'razorCalls': sum(1 for s in all_sites if s['file'].endswith(('.razor', '.cshtml'))),
        'sites': [{'file': s['file'], 'line': s['line'], 'in': s['in'], 'ctx': s['ctx'],
                   'test': s['test'], 'text': s['text']} for s in all_sites],
        'flags': flags, 'verdict': verdict, 'proposed': proposed,
        'proposedWhy': '; '.join(why) or None,
    })

rows.sort(key=lambda r: ({'suspect': 0, 'review': 1, 'ok': 2, 'template': 3}[r['verdict']],
                         r['repo'], r['class'] or '', r['method'] or ''))

json.dump(rows, open(os.path.join(OUT, 'registry.json'), 'w'), indent=1)

with open(os.path.join(OUT, 'registry.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', quoting=csv.QUOTE_MINIMAL, lineterminator='\n')
    w.writerow(['verdict', 'proposed', 'level', 'resultCode', 'band', 'repo', 'domain', 'project', 'class', 'method',
                'calls', 'failureUses', 'flags', 'file', 'line', 'message'])
    for r in rows:
        w.writerow([r['verdict'], r['proposed'] or '', r['level'] or '', r['resultCode'],
                    r['bandName'] or '', r['repo'], r['domain'] or '', r['project'] or '', r['class'], r['method'], r['calls'],
                    r['failureUses'], ','.join(fl['code'] for fl in r['flags']),
                    r['file'], r['line'], (r['message'] or '').replace('\n', ' ')])

with open(os.path.join(OUT, 'callsites.tsv'), 'w', newline='') as f:
    w = csv.writer(f, delimiter='\t', lineterminator='\n')
    w.writerow(['class', 'method', 'level', 'verdict', 'callFile', 'callLine', 'callingMember',
                'context', 'isTest', 'lineText'])
    for r in rows:
        for s in r['sites']:
            w.writerow([r['class'], r['method'], r['level'] or '', r['verdict'], s['file'],
                        s['line'], s['in'] or '', ','.join(s['ctx']), int(s['test']), s['text']])

# ---- summary ---------------------------------------------------------------
summary = {
    'totalDeclarations': len(rows),
    'production': sum(1 for r in rows if not r['isTemplate']),
    'byVerdict': Counter(r['verdict'] for r in rows),
    'byLevel': Counter(r['level'] for r in rows),
    'byRepo': Counter(r['repo'] for r in rows),
    'flagCounts': Counter(fl['code'] for r in rows for fl in r['flags']),
    'callSites': sum(r['calls'] + r['testCalls'] for r in rows),
    'dead': sum(1 for r in rows if not r['calls'] and not r['testCalls'] and not r['isTemplate']),
}
json.dump({k: (dict(v) if isinstance(v, Counter) else v) for k, v in summary.items()},
          open(os.path.join(OUT, 'summary.json'), 'w'), indent=1)
for k, v in summary.items():
    print(k, dict(v) if isinstance(v, Counter) else v)
