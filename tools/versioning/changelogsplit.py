#!/usr/bin/env python3
"""Split a repo's changelog at a cut: the shipped release is main's section, the next release holds what it did not ship (FDW-9208).

  changelogsplit.py split --main FILE --current FILE --shipped 1.8.0 --next 1.8.1 --next-date DATE --item-prefix FDW [--item-prefix RUI ...] --out FILE [options]
  changelogsplit.py check --main FILE --file FILE        --shipped 1.8.0 --next 1.8.1 --item-prefix FDW [--item-prefix RUI ...] [options]

options (both subcommands):
  --reviewed FILE      the reviewed pass list of the repo: a JSON list of {"hash", "item", "reason"} (see "Reviewed passes")
  --from-unreleased --shipped-date DATE --release-items FILE --repo NAME [--earlier-items FILE]
                       for a repo whose main is the squashed release and holds no `[<shipped>]` heading: main's `[Unreleased]` IS what
                       shipped (Release-Supervisor, 2026-12-06). See "A repo whose main has no [<shipped>] section".

Release-Supervisor's rule (2026-12-06): main's `## [<shipped>]` section is the truth of what shipped, copied byte for byte. At the cut the
release tree's changelog gets a `[<shipped>]` section identical to main's, and `[<next>]` holds exactly the entries of `[Unreleased]` that
are NOT in main's section, matched by entry text. The by-package Breaking block (a comment-marked block of the Breaking list) stays under
`[<next>]`. An entry that mentions both (a shipped line the next release amends) stays in `[<shipped>]` and its amendment is its own
`[<next>]` line: the script cannot split a line by meaning, so `check` lists every `[<next>]` entry whose headline names an item that a
`[<shipped>]` entry's headline names, and a person splits it.

An entry is a top-level `- ` line with its continuation lines (sub-bullets, indented text, tables) up to the next top-level `- `, `###`,
`##` or comment-marker line. Two entries are the same when their lines are equal with trailing whitespace stripped. An item is a key with
one of the stated prefixes (`FDW-8880`); result codes (`DATASETS-20040`) have other prefixes and are not read as items.

split   writes the changelog of the release tree: the preamble of --current, an empty `## [Unreleased]`, `## [<next>] - <next-date>` with
        the kept entries (their `###` headings and comment markers stay; a heading left with no entry goes), main's `[<shipped>]` section
        verbatim, then the older sections of --current. It then runs `check` on what it wrote, prints the refusals and exits 1 on any (the
        file is written either way, so it can be read). Refused up front, nothing written: main holds no `[<shipped>]` section, or
        --current holds none of `[Unreleased]`, or --current already holds a `[<shipped>]` section (it is already split).
check   exit 1 on any of: (1) the `[<shipped>]` section of --file is not byte-identical to main's (an entry edited or missing: each
        missing or edited entry is listed); (2) an entry is in both `[<shipped>]` and `[<next>]`; (3) a `[<next>]` entry names an item
        that a `[<shipped>]` entry names. Every refusal is printed. Exit 0 prints the two counts.

Reviewed passes: an entry that names a shipped item but states a change made after the shipped release (it passes) is recorded in the
repo's reviewed pass list: `{"hash": sha256 of the entry text, "item": the shipped item it names, "reason": one line}`. A pass covers one
entry text and one item; edit the entry and its hash no longer matches, so the check refuses it again. There is no blanket allow: an entry
that is not on the list is refused. A pass that matches no `[<next>]` entry is printed as a note and does not fail the check.

A repo whose main has no [<shipped>] section: the hosts and databases (the squashed release on main holds the shipped lines under
`## [Unreleased]`). With --from-unreleased main's `[Unreleased]` body is the shipped set, copied byte for byte under a heading made for it,
`## [<shipped>] - <shipped-date>`; the date is the release's, stated by the caller. The check also refuses an item in that body that the
release does not list for the repo (--release-items: a JSON object of repo name to the item keys the release carries; --repo names the repo).
The heading of main itself is made by the cut, not by hand.
An entry whose headline names items and the release lists none of them is not the release's (Release-Supervisor, 2026-12-06): the old lines of
1.5 to 1.7 that main's `[Unreleased]` never had cut into a section, and 1.7.0 items the hosts never sectioned. They stay main's text byte
for byte under `## [Before <shipped>] (main's Unreleased, never cut into a section)`, placed by the script below `[<shipped>]` and never by hand.
The check requires that section equal main's, and that no entry sit in it and in `[<shipped>]` or `[<next>]`. An entry whose headline names a
listed item beside an unlisted one stays in `[<shipped>]` and is a MIXED note. With --earlier-items (the output of `changelogitems.py
releases`, one repo's file) each BEFORE note says which earlier release's commits carry each item; the script moves nothing for it.

Nothing is assumed: every value is an argument, a missing one is refused, and no date, prefix or version has a default.
"""
import argparse
import hashlib
import json
import re
import sys

UNRELEASED = "Unreleased"
SECTION = re.compile(r"^## \[([^\]]+)\]")
BULLET = "- "
HEADING = "### "
BEFORE_NOTE = "(main's Unreleased, never cut into a section)"


class ChangelogError(Exception):
    """The input cannot be split or checked."""


def lines_of(text):
    """The lines of a text, each with its own line ending; only \\n ends a line."""
    return re.findall(r"[^\n]*\n|[^\n]+", text)


def stripped(line):
    return line.rstrip("\r\n")


def sections(lines):
    """(preamble lines, [(name, start, end)]): each section runs from its `## [` line to the next one."""
    marks = [(i, SECTION.match(line).group(1)) for i, line in enumerate(lines) if SECTION.match(line)]
    found = []
    for n, (start, name) in enumerate(marks):
        end = marks[n + 1][0] if n + 1 < len(marks) else len(lines)
        found.append((name, start, end))
    first = marks[0][0] if marks else len(lines)
    return lines[:first], found


def section(lines, name):
    """The lines of the section `## [name]` (heading included), or None."""
    for found, start, end in sections(lines)[1]:
        if found == name:
            return lines[start:end]
    return None


def parse(body):
    """The items of a section's body (the lines after its heading): ('entry', lines, trailing blank lines) or ('line', line)."""
    items = []
    current = None
    for line in body:
        text = stripped(line)
        if text.startswith(BULLET):
            current = ["entry", [line], []]
            items.append(current)
        elif current is not None and (text == "" or text[0] in " \t"):
            if text == "":
                current[2].append(line)
            else:
                current[1].extend(current[2])
                current[2] = []
                current[1].append(line)
        else:
            current = None
            items.append(["line", line])
    return items


def entry_text(entry_lines):
    return "\n".join(stripped(line).rstrip() for line in entry_lines)


def entries(lines):
    """The entry texts of a section, headline first, in order."""
    return [entry_text(item[1]) for item in parse(lines[1:]) if item[0] == "entry"]


def item_keys(text, prefixes):
    """The item keys in an entry's headline (its first line)."""
    headline = text.split("\n", 1)[0]
    alternatives = "|".join(re.escape(prefix) for prefix in prefixes)
    return sorted(set(re.findall(r"(?<![A-Za-z0-9])(?:%s)-\d+(?!\d)" % alternatives, headline)))


def short(text):
    headline = text.split("\n", 1)[0]
    return headline if len(headline) <= 140 else headline[:137] + "..."


def required(name, value):
    if value is None or value == "":
        raise ChangelogError("%s is not stated" % name)


def entry_hash(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def parse_reviewed(text, prefixes):
    """The pass list as a dict of (hash, item) to reason. Raises ChangelogError on a row that is not complete."""
    try:
        rows = json.loads(text)
    except ValueError as error:
        raise ChangelogError("the reviewed pass list is not JSON: %s" % error)
    if not isinstance(rows, list):
        raise ChangelogError("the reviewed pass list is not a list")
    alternatives = "|".join(re.escape(prefix) for prefix in prefixes)
    passes = {}
    for number, row in enumerate(rows, 1):
        if not isinstance(row, dict) or set(row) != {"hash", "item", "reason"}:
            raise ChangelogError("pass %d states anything but hash, item and reason" % number)
        if not re.fullmatch(r"[0-9a-f]{64}", str(row["hash"])):
            raise ChangelogError("pass %d: hash is not a sha256" % number)
        if not re.fullmatch(r"(?:%s)-\d+" % alternatives, str(row["item"])):
            raise ChangelogError("pass %d: item %r is not an item of the stated prefixes" % (number, row["item"]))
        reason = str(row["reason"])
        if reason.strip() == "" or "\n" in reason:
            raise ChangelogError("pass %d: reason is empty or not one line" % number)
        key = (row["hash"], row["item"])
        if key in passes:
            raise ChangelogError("pass %d repeats an earlier one (%s, %s)" % (number, row["hash"][:12], row["item"]))
        passes[key] = reason
    return passes


def parse_release_items(text, repo):
    """The item keys the release lists for a repo. Raises ChangelogError when the repo has none listed."""
    try:
        listed = json.loads(text)
    except ValueError as error:
        raise ChangelogError("the release items file is not JSON: %s" % error)
    if not isinstance(listed, dict) or repo not in listed or not isinstance(listed[repo], list) or not listed[repo]:
        raise ChangelogError("the release items file lists no item for %s" % repo)
    return set(listed[repo])


def before_name(shipped):
    return "Before %s" % shipped


def is_before(text, prefixes, release_items):
    """An entry whose headline names items and the release lists none of them: it is not the release's."""
    keys = item_keys(text, prefixes)
    return bool(keys) and not any(key in release_items for key in keys)


def grouped(items):
    """Parsed items grouped under their `###` headings: [[heading line or None, [items]]]."""
    groups = [[None, []]]
    for item in items:
        if item[0] == "line" and stripped(item[1]).startswith(HEADING):
            groups.append([item[1], []])
        else:
            groups[-1][1].append(item)
    return groups


def select(items, wanted):
    """The lines of the items for which wanted(entry text) holds, with the `###` headings and lines that still hold one; the rest go."""
    kept = []
    for heading, group in grouped(items):
        left = [item for item in group if item[0] != "entry" or wanted(entry_text(item[1]))]
        if not [item for item in left if item[0] == "entry" or stripped(item[1]).strip() != ""]:
            continue
        if heading is not None:
            kept.append(heading)
        for item in left:
            kept.extend(item[1] if item[0] == "entry" else [item[1]])
            if item[0] == "entry":
                kept.extend(item[2])
    return kept


def made_section(heading, kept, eol):
    body = [stripped(line) + eol for line in kept]
    while body and body[0].strip() == "":
        body.pop(0)
    while body and body[-1].strip() == "":
        body.pop()
    return [heading + eol, eol] + body + [eol]


def parse_earlier(text, repo):
    """[(version, set of the repo's item keys)] oldest first, from `changelogitems.py releases` output (version to repo to items)."""
    try:
        found = json.loads(text)
    except ValueError as error:
        raise ChangelogError("the earlier items file is not JSON: %s" % error)
    if not isinstance(found, dict):
        raise ChangelogError("the earlier items file is not an object of version to repo to items")
    return [(version, set(found[version].get(repo, []))) for version in sorted(found, key=lambda v: [int(part) for part in v.split(".")])]


def shipped_of(main_lines, shipped, from_unreleased, shipped_date, prefixes=None, release_items=None):
    """(main's shipped section, main's before section or None).

    Without from_unreleased the shipped section is main's `## [shipped]` section. With it, main's `[Unreleased]` body is the shipped set under a
    heading made for it; its entries that name items the release does not list for the repo (none of the headline's items) are not the release's:
    they are main's text byte for byte under `## [Before <shipped>]`, placed by the script."""
    if not from_unreleased:
        return section(main_lines, shipped), None
    unreleased = section(main_lines, UNRELEASED)
    if unreleased is None:
        return None, None
    eol = "\r\n" if unreleased[0].endswith("\r\n") else "\n"
    heading = "## [%s] - %s" % (shipped, shipped_date)
    body = parse(unreleased[1:])
    if not any(item[0] == "entry" and is_before(entry_text(item[1]), prefixes, release_items) for item in body):
        return [heading + eol] + unreleased[1:], None
    return (made_section(heading, select(body, lambda text: not is_before(text, prefixes, release_items)), eol),
            made_section("## [%s] %s" % (before_name(shipped), BEFORE_NOTE), select(body, lambda text: is_before(text, prefixes, release_items)), eol))


def check(main_text, file_text, shipped, nxt, prefixes, from_unreleased=False, shipped_date=None, release_items=None, reviewed=None, earlier=None):
    """(refusals, (shipped entry count, next entry count, passed by review, before entry count), notes). Raises ChangelogError when a section cannot be read."""
    required("--shipped", shipped)
    required("--next", nxt)
    if not prefixes:
        raise ChangelogError("--item-prefix is not stated")
    if from_unreleased:
        required("--shipped-date", shipped_date)
        if not release_items:
            raise ChangelogError("--release-items is not stated for --from-unreleased")
    main_lines = lines_of(main_text)
    file_lines = lines_of(file_text)
    main_shipped, main_before = shipped_of(main_lines, shipped, from_unreleased, shipped_date, prefixes, release_items)
    if main_shipped is None:
        raise ChangelogError("main holds no [%s] section" % (UNRELEASED if from_unreleased else shipped))
    refusals = []
    notes = []
    passes = reviewed or {}
    file_shipped = section(file_lines, shipped)
    file_next = section(file_lines, nxt)
    if file_shipped is None:
        refusals.append("EDITED_OR_MISSING: the file holds no [%s] section" % shipped)
        file_shipped = []
    if file_next is None:
        refusals.append("MISSING: the file holds no [%s] section" % nxt)
        file_next = []

    if file_shipped and file_shipped != main_shipped:
        first = next((i for i in range(min(len(file_shipped), len(main_shipped))) if file_shipped[i] != main_shipped[i]),
                     min(len(file_shipped), len(main_shipped)))
        refusals.append("EDITED_OR_MISSING: the [%s] section is not main's, first difference at its line %d" % (shipped, first + 1))
    file_before = section(file_lines, before_name(shipped))
    before_entries = entries(main_before) if main_before is not None else []
    if main_before is None and file_before is not None:
        refusals.append("EDITED_OR_MISSING: the file holds a [%s] section and main's [%s] has no entry for it" % (before_name(shipped), UNRELEASED))
    if main_before is not None and file_before != main_before:
        refusals.append("EDITED_OR_MISSING: the [%s] section is %s main's" % (before_name(shipped), "missing or not" if file_before is None else "not"))
    main_entries = entries(main_shipped)
    held = set(entries(file_shipped)) if file_shipped else set()
    for text in main_entries:
        if text not in held:
            refusals.append("EDITED_OR_MISSING: a [%s] entry of main is not in the file's: %s" % (shipped, short(text)))

    next_entries = entries(file_next) if file_next else []
    for text in next_entries:
        if text in held or text in set(main_entries):
            refusals.append("IN_BOTH: an entry is in [%s] and [%s]: %s" % (shipped, nxt, short(text)))
        if text in set(before_entries):
            refusals.append("IN_BOTH: an entry is in [%s] and [%s]: %s" % (before_name(shipped), nxt, short(text)))
    for text in entries(file_shipped) if file_shipped else []:
        if text in set(before_entries):
            refusals.append("IN_BOTH: an entry is in [%s] and [%s]: %s" % (before_name(shipped), shipped, short(text)))

    shipped_keys = set()
    for text in main_entries:
        shipped_keys.update(item_keys(text, prefixes))
    if from_unreleased:
        for text in main_entries:
            unlisted = [key for key in item_keys(text, prefixes) if key not in release_items]
            if unlisted:
                notes.append("MIXED: a [%s] entry names %s, which the release does not list for the repo, beside an item it lists: %s"
                             % (shipped, ", ".join(unlisted), short(text)))
        for text in before_entries:
            keys = item_keys(text, prefixes)
            where = []
            for key in keys:
                versions = [version for version, items in (earlier or []) if key in items]
                where.append("%s %s" % (key, "shipped in " + ", ".join(versions) if versions else "is in no earlier release"))
            notes.append("BEFORE: %s (%s)" % (short(text), "; ".join(where)))
    passed = 0
    used = set()
    for text in next_entries:
        keys = [key for key in item_keys(text, prefixes) if key in shipped_keys]
        if not keys:
            continue
        digest = entry_hash(text)
        open_keys = [key for key in keys if (digest, key) not in passes]
        used.update((digest, key) for key in keys if (digest, key) in passes)
        if open_keys:
            refusals.append("ITEM_SHIPPED: a [%s] entry names %s, which a [%s] entry names (hash %s): %s"
                            % (nxt, ", ".join(open_keys), shipped, digest, short(text)))
        else:
            passed += 1
    for digest, key in passes:
        if (digest, key) not in used:
            notes.append("STALE_PASS: no [%s] entry has hash %s naming %s" % (nxt, digest, key))
    return refusals, (len(entries(file_shipped)) if file_shipped else 0, len(next_entries), passed, len(before_entries)), notes


def split(main_text, current_text, shipped, nxt, next_date, prefixes, from_unreleased=False, shipped_date=None, release_items=None, reviewed=None, earlier=None):
    """(the release tree's changelog, refusals, counts, notes). Raises ChangelogError when the files cannot be split."""
    required("--shipped", shipped)
    required("--next", nxt)
    required("--next-date", next_date)
    if not prefixes:
        raise ChangelogError("--item-prefix is not stated")
    if from_unreleased:
        required("--shipped-date", shipped_date)
    main_lines = lines_of(main_text)
    current_lines = lines_of(current_text)
    if from_unreleased and not release_items:
        raise ChangelogError("--release-items is not stated for --from-unreleased")
    main_shipped, main_before = shipped_of(main_lines, shipped, from_unreleased, shipped_date, prefixes, release_items)
    if main_shipped is None:
        raise ChangelogError("main holds no [%s] section" % (UNRELEASED if from_unreleased else shipped))
    if section(current_lines, before_name(shipped)) is not None:
        raise ChangelogError("the current file already holds a [%s] section" % before_name(shipped))
    if section(current_lines, shipped) is not None:
        raise ChangelogError("the current file already holds a [%s] section: it is already split" % shipped)
    if section(current_lines, nxt) is not None:
        raise ChangelogError("the current file already holds a [%s] section" % nxt)
    preamble, found = sections(current_lines)
    unreleased = [entry for entry in found if entry[0] == UNRELEASED]
    if len(unreleased) != 1:
        raise ChangelogError("the current file holds %d [%s] sections, not one" % (len(unreleased), UNRELEASED))
    _, start, end = unreleased[0]
    eol = "\r\n" if current_lines[start].endswith("\r\n") else "\n"

    on_main = set(entries(main_shipped))
    if main_before is not None:
        on_main |= set(entries(main_before))
    body = select(parse(current_lines[start + 1:end]), lambda text: text not in on_main)
    body = [stripped(line) + eol for line in body]
    while body and body[0].strip() == "":
        body.pop(0)
    while body and body[-1].strip() == "":
        body.pop()

    out = list(preamble)
    out += ["## [%s]%s" % (UNRELEASED, eol), eol]
    out += ["## [%s] - %s%s" % (nxt, next_date, eol), eol] + body + [eol]
    out += main_shipped
    if main_before is not None:
        out += main_before
    out += current_lines[end:]
    text = "".join(out)
    refusals, counts, notes = check(main_text, text, shipped, nxt, prefixes, from_unreleased, shipped_date, release_items, reviewed, earlier)
    return text, refusals, counts, notes


def read(path):
    with open(path, "rb") as handle:
        return handle.read().decode("utf-8")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("split", "check"):
        p = sub.add_parser(name)
        p.add_argument("--main", required=True)
        p.add_argument("--shipped", required=True)
        p.add_argument("--next", required=True, dest="nxt")
        p.add_argument("--item-prefix", action="append", dest="prefixes", required=True)
        p.add_argument("--reviewed")
        p.add_argument("--from-unreleased", action="store_true")
        p.add_argument("--shipped-date")
        p.add_argument("--release-items")
        p.add_argument("--repo")
        p.add_argument("--earlier-items")
        if name == "split":
            p.add_argument("--current", required=True)
            p.add_argument("--next-date", required=True)
            p.add_argument("--out", required=True)
        else:
            p.add_argument("--file", required=True)
    args = parser.parse_args(argv)
    try:
        reviewed = parse_reviewed(read(args.reviewed), args.prefixes) if args.reviewed else None
        items = None
        if args.from_unreleased:
            if not (args.shipped_date and args.release_items and args.repo):
                raise ChangelogError("--from-unreleased needs --shipped-date, --release-items and --repo")
            items = parse_release_items(read(args.release_items), args.repo)
        elif args.shipped_date or args.release_items or args.repo or args.earlier_items:
            raise ChangelogError("--shipped-date, --release-items, --repo and --earlier-items belong to --from-unreleased")
        earlier = parse_earlier(read(args.earlier_items), args.repo) if args.earlier_items else None
        extra = (args.from_unreleased, args.shipped_date, items, reviewed, earlier)
        if args.command == "split":
            text, refusals, counts, notes = split(read(args.main), read(args.current), args.shipped, args.nxt, args.next_date, args.prefixes, *extra)
            with open(args.out, "wb") as handle:
                handle.write(text.encode("utf-8"))
        else:
            refusals, counts, notes = check(read(args.main), read(args.file), args.shipped, args.nxt, args.prefixes, *extra)
    except (ChangelogError, OSError, UnicodeDecodeError) as error:
        print("changelogsplit: %s" % error, file=sys.stderr)
        return 1
    print("changelogsplit: [%s] %d entries, [%s] %d entries, %d passed by review, [%s] %d entries"
          % (args.shipped, counts[0], args.nxt, counts[1], counts[2], before_name(args.shipped), counts[3]))
    for note in notes:
        print("changelogsplit: NOTE %s" % note)
    for refusal in refusals:
        print("changelogsplit: REFUSED %s" % refusal, file=sys.stderr)
    return 1 if refusals else 0


if __name__ == "__main__":
    sys.exit(main())
