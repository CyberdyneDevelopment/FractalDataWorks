# logging-registry

Finds the `[MessageLogging]` messages whose number is in the wrong band for the 2.0 rule, and lists every
declaration with its level, number, call sites and a rule-based verdict. Python 3, standard library only.

Moved here from the workspace folder `logging-registry/` (not a repository) for FDW-6016; that folder is untouched.
Changes from it: the band is `number // 10000` with no folding of bands 10 to 15 into 9; band 1 is not a failure band;
each record carries its project and its domain (from `domains.json`); the call-site scan also finds a message that is
assigned to a local and passed to `Failure(...)` later; a named `const int` EventId is read; the four findings below
are flags and reports.

## The 2.0 rule

Band = number // 10000. Failure bands 2 to 15: 2 Validation, 3 Missing, 4 Conflict, 5 Auth, 6 Configuration,
7 Dependency, 8 Transient, 9 Internal, 10 Forbidden, 11 GatewayTimeout, 12 Refused, 13 PayloadTooLarge,
14 NotAcceptable, 15 TooManyRequests. Band 1 (10000 to 19999) is not a failure band (10010 is Cancelled).
Below 10000 is the old range `RESULTCODE-CATALOG.md` calls reserved.

## The findings (a to e)

| | flag | meaning |
|---|---|---|
| a | `failure-level-below-20000` | Warning, Error or Critical, numbered below 20000 |
| b | `low-level-at-or-above-20000` | Trace, Debug or Information, numbered 20000 or above |
| c | `failure-result-below-20000` | the message of a failed result at a production call site, numbered below 20000, whatever its level |
| d | `failure-result-no-event-id` | the message of a failed result and no EventId stated |
| e | `number-below-10000` | numbered 1 to 9999 (reserved and invalid in the catalog), whatever the level or use |

A level or a use that disagrees with the number says only that one of the two is wrong. Which one is the judgement of
the table (`RESULTCODE-RENUMBERING.tsv`, beside `RESULTCODE-CATALOG.md`), not of this script.

Limits: a call site is found by log class name and a text search, so (c) and (d) are a floor. A message handed to
`Failure` through a field, a lambda or another method is not found. Two log classes with the same name are flagged
`ambiguous-class-name`.

## Run

From the repository root, with an output folder outside the repository:

```bash
O=/some/tmp/lr-out; S=public/tools/logging-registry
python3 -I $S/scan.py      --out $O      # every declaration -> decls.raw.json
python3 -I $S/callsites.py --out $O      # every call site   -> callsites.raw.json
python3 -I $S/analyze.py   --out $O      # the verdicts and flags -> registry.json, registry.tsv
python3 -I $S/usage.py     --out $O      # returned in a failure, only logged, or both -> usage.json
python3 -I $S/codes.py     --out $O      # the named result codes with number and severity -> named-codes.json
python3 -I $S/report.py    --out $O --reports $S/reports          # findings a to e, counted by domain and package
python3 -I $S/table.py     --out $O --tables .                    # RESULTCODE-RENUMBERING.tsv, -left.tsv
python3 -I $S/who.py       --tables . --out $O                    # RESULTCODE-RENUMBERING-who.tsv
python3 -I $S/summary.py   --out $O --tables .                    # RESULTCODE-RENUMBERING.md
```

`scan.py --repo DIR` scans another worktree; `--also NAME=DIR` (repeatable) reads another repository the same way for
information only; a second run with `--also` and `usage.py` gives `table.py --also-out` the uses that a message has in
other repositories. A project that no rule of `domains.json` matches is named on stderr and its domain is
`(unmatched)`; it is never given a guessed domain.

`judgments.tsv` is the one file written by hand: for each message or named code that a domain session named as wrong
by its meaning, the band the meaning gives (or `?` when the code does not say), the canonical number if the catalog
has one, the source of the note and the reason. `table.py` checks every row against the current source (the old number
must still be the message's number) and against how the message is used; a note about a message that is only logged is
not a row.

## Outputs

| file | one row per | use |
|---|---|---|
| `reports/wrong-band-finder.tsv` | finding (a to e) | the messages themselves, with file and line |
| `reports/wrong-band-counts.tsv`, `.txt` | package with a finding | counts by domain and package |
| `RESULTCODE-RENUMBERING.tsv` (repository root) | message or named code to move, unclear, or not sorted | the table the per-domain stories work from |
| `RESULTCODE-RENUMBERING-left.tsv` | finder row that is not moved | and why |
| `RESULTCODE-RENUMBERING-who.tsv` | row of the table | who states the old number: counts and first paths |
| `RESULTCODE-RENUMBERING.md` | | the rules, counts, headings and the proposed order |
| `registry.tsv`, `registry.json`, `callsites.tsv`, `usage.json`, `named-codes.json` (in `--out`) | | everything, including each flag's reasoning |

## The level rubrics

`analyze.py` also keeps the older level rules (FDW-583 outcome severity, the 2026-08-20 verbosity tiers); each carries
a comment naming the rubric it enforces. Two guards matter and are easy to lose: gerunds-as-nouns are not "about-to"
records, and cancellation and shutdown paths are expected rather than failures.
