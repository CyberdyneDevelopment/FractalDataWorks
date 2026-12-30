"""Makes the moves file of the refresh mode of the result-code fix from RESULTCODE-RENUMBERING.tsv (FDW-6097).

  moves_from_table.py --tsv <RESULTCODE-RENUMBERING.tsv> --out <moves.json> --domains <domain> [<domain> ...]

Every argument is required: no table, file or domain has a default. The table stays the one source of the numbers; this script only
reshapes the rows with status "move" of the domains named, so a story that renumbers one domain refreshes exactly the rows of that domain.

A row becomes one move:
  kind "log line" or "message"  ->  {"kind": "message", "assembly", "type", "member", "old", "new", "reason"}
      the table's package is the assembly, and its logClass.method column is the type and the member.
  kind "named code"             ->  {"kind": "namedCode", "assembly", "type", "option", "old", "new", "reason"}
      the logClass.method column reads "TheCode (TheOption)".
No documentation id is written: the table holds no namespace and no parameter types, so one cannot be made from it. A row of the file may
carry a "documentationId" by hand, and the refresh then resolves the message by it.

Exit codes:
  0  the file was written
  3  an argument is missing or the table is not a file
  4  the table cannot be turned into moves: a column is missing, a domain it does not hold or one with no row to move is named, a move row has
     no proposed number or a number that is not a number, a row moves a number to itself, a name does not read as type and member, or one member
     is in two rows. Nothing is written.
"""

import argparse
import csv
import json
import os
import re
import sys

DONE = 0
USAGE = 3
REFUSED = 4

SCHEMA_VERSION = 1
NEEDED = ["status", "domain", "package", "kind", "logClass.method", "oldNumber", "proposedNumber", "reason"]
MESSAGE_KINDS = ("log line", "message")
NAMED_CODE_KIND = "named code"
NAMED_CODE = re.compile(r"^(?P<type>\S+) \((?P<option>[^()]+)\)$")


class StrictParser(argparse.ArgumentParser):
    """An argument parser whose usage errors exit with the script's own code 3."""

    def error(self, message):
        print("moves_from_table: " + message, file=sys.stderr)
        sys.exit(USAGE)


class Refused(Exception):
    """The table cannot be turned into moves."""


def parser():
    p = StrictParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--tsv", required=True)
    p.add_argument("--out", required=True)
    p.add_argument("--domains", nargs="+", required=True)
    return p


def read_rows(path):
    with open(path, encoding="utf-8", newline="") as handle:
        reader = csv.reader(handle, delimiter="\t", quoting=csv.QUOTE_NONE)
        header = next(reader, None)
        if header is None:
            raise Refused("the table is empty")
        missing = [name for name in NEEDED if name not in header]
        if missing:
            raise Refused("the table has no column " + ", ".join(missing))
        index = {name: header.index(name) for name in NEEDED}
        rows = []
        for number, fields in enumerate(reader, start=2):
            if not any(fields):
                continue
            if len(fields) <= max(index.values()):
                raise Refused("line " + str(number) + " has " + str(len(fields)) + " fields, fewer than the columns it must hold")
            rows.append({name: fields[position].strip() for name, position in index.items()} | {"line": number})
        return rows


def number_of(row, column):
    text = row[column]
    if not re.fullmatch(r"[0-9]+", text):
        raise Refused("line " + str(row["line"]) + " (" + row["logClass.method"] + "): " + column + " '" + text + "' is not a number")
    return int(text)


def identity(row):
    name = row["logClass.method"]
    if row["kind"] in MESSAGE_KINDS:
        if "." not in name:
            raise Refused("line " + str(row["line"]) + ": '" + name + "' does not read as Type.Member")
        type_name, member = name.rsplit(".", 1)
        return {"kind": "message", "assembly": row["package"], "type": type_name, "member": member}
    if row["kind"] == NAMED_CODE_KIND:
        match = NAMED_CODE.match(name)
        if match is None:
            raise Refused("line " + str(row["line"]) + ": '" + name + "' does not read as TheCode (TheOption)")
        return {"kind": "namedCode", "assembly": row["package"], "type": match.group("type"), "option": match.group("option")}
    raise Refused("line " + str(row["line"]) + " (" + name + "): the kind '" + row["kind"] + "' is not one a move can have")


def key_of(move):
    return (move["kind"], move["assembly"], move["type"], move.get("member", move.get("option")))


def build(rows, domains):
    known = sorted({row["domain"] for row in rows})
    unknown = [domain for domain in domains if domain not in known]
    if unknown:
        raise Refused("the table holds no domain " + ", ".join(unknown) + "; it holds " + ", ".join(known))
    moves = []
    seen = {}
    taken = {domain: 0 for domain in domains}
    for row in rows:
        if row["status"] != "move" or row["domain"] not in domains:
            continue
        taken[row["domain"]] += 1
        if row["proposedNumber"] == "":
            raise Refused("line " + str(row["line"]) + " (" + row["logClass.method"] + "): a move row with no proposed number")
        move = identity(row)
        move["old"] = number_of(row, "oldNumber")
        move["new"] = number_of(row, "proposedNumber")
        move["reason"] = row["reason"]
        if move["old"] == move["new"]:
            raise Refused("line " + str(row["line"]) + " (" + row["logClass.method"] + "): moves " + str(move["old"]) + " to itself")
        if key_of(move) in seen:
            raise Refused("line " + str(row["line"]) + " (" + row["logClass.method"] + "): the same member is in line " + str(seen[key_of(move)]))
        seen[key_of(move)] = row["line"]
        moves.append(move)
    empty = [domain for domain, count in taken.items() if count == 0]
    if empty:
        raise Refused("no row with status move for the domain(s) " + ", ".join(empty))
    return sorted(moves, key=lambda move: (move["assembly"], move["type"], move.get("member", move.get("option")), move["old"]))


def run(argv):
    try:
        args = parser().parse_args(argv)
    except SystemExit as stopped:
        return stopped.code
    if not os.path.isfile(args.tsv):
        print("moves_from_table: the table " + args.tsv + " is not a file", file=sys.stderr)
        return USAGE
    try:
        moves = build(read_rows(args.tsv), args.domains)
    except Refused as refusal:
        print("moves_from_table: " + str(refusal), file=sys.stderr)
        return REFUSED
    document = {"schemaVersion": SCHEMA_VERSION, "source": os.path.basename(args.tsv), "domains": sorted(args.domains), "moves": moves}
    with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(document, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    print("moves_from_table: " + str(len(moves)) + " moves of " + ", ".join(sorted(args.domains)) + " written to " + args.out)
    return DONE


if __name__ == "__main__":
    sys.exit(run(sys.argv[1:]))
