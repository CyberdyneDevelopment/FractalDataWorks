#!/usr/bin/env python3
"""The items each release of a repo carries, read from the repo's own commits (FDW-9208).

  changelogitems.py releases --repo-dir DIR --repo NAME --main REF --internal REF --item-prefix FDW [--item-prefix RUI ...] --out FILE

A repo's main is the squashed release: one release commit per version, whose subject names the internal head it was made from
(`1.8.0: release of databases (internal 88edb2661a)`, `reference-api 1.8.0: release commit for main (source of the frozen head b21bfbcba1,
version 1.8.0)`). The items a release carries are the item keys (a key with a stated prefix, `FDW-8427`) in the messages of the commits
on --internal between the previous release's head and this one's. A release whose source is unchanged from an earlier one carries no
item. The first release of the log has no previous head and is left out. The output is one JSON object, version to repo to the sorted item
keys, the file `changelogsplit.py --earlier-items` reads: it says which release an item shipped in, and which items the shipped release
carries that its release record does not list.

Nothing is assumed: every value is an argument and a head that is not a commit on --internal is refused. A release commit whose subject
states neither a head nor "unchanged" is left out and named in the output, so the release after it carries the items of both.
"""
import argparse
import json
import re
import subprocess
import sys

RELEASE_OF = re.compile(r"^(\d+\.\d+\.\d+)(?: patch)?: release of \S+ \(internal ([0-9a-f]{7,40})\)")
RELEASE_COMMIT = re.compile(r"^\S+ (\d+\.\d+\.\d+): release commit for main \((.*)\)\s*$")
SOURCE_HEAD = re.compile(r"source of (?:the frozen head |internal )?([0-9a-f]{7,40}),")
UNCHANGED = re.compile(r"source unchanged")


class ItemsError(Exception):
    """The repo's releases cannot be read."""


def git(directory, *args):
    done = subprocess.run(["git", "-C", directory, *args], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if done.returncode != 0:
        raise ItemsError("git %s failed: %s" % (" ".join(args), done.stderr.strip()))
    return done.stdout


def releases(directory, main):
    """([(version, head or None for 'source unchanged')] oldest first, [versions whose release commit states no source head]) for main."""
    found = []
    skipped = []
    for subject in reversed(git(directory, "log", main, "--format=%s").splitlines()):
        match = RELEASE_OF.match(subject)
        if match:
            found.append((match.group(1), match.group(2)))
            continue
        match = RELEASE_COMMIT.match(subject)
        if match:
            head = SOURCE_HEAD.search(match.group(2))
            if head:
                found.append((match.group(1), head.group(1)))
            elif UNCHANGED.search(match.group(2)):
                found.append((match.group(1), None))
            else:
                skipped.append(match.group(1))
    return found, skipped


def items_between(directory, since, head, prefixes):
    alternatives = "|".join(re.escape(prefix) for prefix in prefixes)
    text = git(directory, "log", "%s..%s" % (since, head), "--format=%B%x00")
    return sorted(set(re.findall(r"(?<![A-Za-z0-9])(?:%s)-\d+(?!\d)" % alternatives, text)))


def read_releases(directory, repo, main, internal, prefixes):
    """{version: {repo: [items]}} for every release of the repo that has a previous head."""
    found = {}
    previous = None
    heads, skipped = releases(directory, main)
    for version, head in heads:
        if head is None:
            continue
        git(directory, "merge-base", "--is-ancestor", head, internal)
        if previous is not None:
            found[version] = {repo: items_between(directory, previous, head, prefixes)}
        previous = head
    return found, skipped


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    p = sub.add_parser("releases")
    p.add_argument("--repo-dir", required=True)
    p.add_argument("--repo", required=True)
    p.add_argument("--main", required=True)
    p.add_argument("--internal", required=True)
    p.add_argument("--item-prefix", action="append", dest="prefixes", required=True)
    p.add_argument("--out", required=True)
    args = parser.parse_args(argv)
    try:
        found, skipped = read_releases(args.repo_dir, args.repo, args.main, args.internal, args.prefixes)
    except ItemsError as error:
        print("changelogitems: %s" % error, file=sys.stderr)
        return 1
    with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(json.dumps(found, indent=2, sort_keys=True) + "\n")
    print("changelogitems: %d releases of %s: %s" % (len(found), args.repo, ", ".join(sorted(found))))
    if skipped:
        print("changelogitems: left out, their release commit states no source head: %s" % ", ".join(skipped))
    return 0


if __name__ == "__main__":
    sys.exit(main())
