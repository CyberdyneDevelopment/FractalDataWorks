import json
import os
import tempfile
import unittest

import moves_from_table

HEADER = (
    "status\tdomain\tpackage\ttypeCode\tkind\tlogClass.method\tlevel\toldNumber\tbandNow\tbandByMeaning\tproposedNumber\treason\t"
    "returnedAsFailure\tlevelStatesSuccess\tuses\tsource\tfile:line"
)


def row(status, domain, package, kind, name, old, new, reason="because"):
    fields = [status, domain, package, "TC", kind, name, "Error", old, "4", "7", new, reason, "yes", "", "", "finder", "public/src/x/X.cs:1"]
    return "\t".join(fields)


class MovesFromTableTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.tsv = os.path.join(self.temp.name, "RESULTCODE-RENUMBERING.tsv")
        self.out = os.path.join(self.temp.name, "moves.json")

    def table(self, *rows):
        with open(self.tsv, "w", encoding="utf-8", newline="") as handle:
            handle.write("\n".join([HEADER, *rows]) + "\n")

    def run_it(self, *domains, extra=()):
        return moves_from_table.run(["--tsv", self.tsv, "--out", self.out, "--domains", *domains, *extra])

    def moves(self):
        with open(self.out, encoding="utf-8") as handle:
            return json.load(handle)

    def test_a_message_row_becomes_a_move_keyed_by_assembly_type_and_member(self):
        self.table(row("move", "scheduling", "Fdw.Services.Scheduling", "message", "SchedulingLog.ManualTriggerCannotComputeNextRunTime", "41000", "71001", "a refusal"))

        self.assertEqual(0, self.run_it("scheduling"))

        document = self.moves()
        self.assertEqual(1, document["schemaVersion"])
        self.assertEqual("RESULTCODE-RENUMBERING.tsv", document["source"])
        self.assertEqual(["scheduling"], document["domains"])
        self.assertEqual(
            [
                {
                    "kind": "message",
                    "assembly": "Fdw.Services.Scheduling",
                    "type": "SchedulingLog",
                    "member": "ManualTriggerCannotComputeNextRunTime",
                    "old": 41000,
                    "new": 71001,
                    "reason": "a refusal",
                }
            ],
            document["moves"],
        )

    def test_a_log_line_is_a_message_too(self):
        self.table(row("move", "pipelines", "Fdw.Services.Etl", "log line", "FlowLog.Started", "20912", "11300"))

        self.assertEqual(0, self.run_it("pipelines"))

        self.assertEqual("message", self.moves()["moves"][0]["kind"])

    def test_a_named_code_row_is_keyed_by_assembly_code_type_and_option(self):
        self.table(row("move", "data", "Fdw.Services.Data", "named code", "ConfigurationGatewayAlreadyRegisteredCode (ConfigurationGatewayAlreadyRegistered)", "61017", "41005"))

        self.assertEqual(0, self.run_it("data"))

        self.assertEqual(
            {
                "kind": "namedCode",
                "assembly": "Fdw.Services.Data",
                "type": "ConfigurationGatewayAlreadyRegisteredCode",
                "option": "ConfigurationGatewayAlreadyRegistered",
                "old": 61017,
                "new": 41005,
                "reason": "because",
            },
            self.moves()["moves"][0],
        )

    def test_only_the_rows_with_status_move_and_the_named_domains_are_taken(self):
        self.table(
            row("move", "data", "Fdw.Data", "message", "DataLog.A", "31000", "21001"),
            row("unclear", "data", "Fdw.Data", "message", "DataLog.B", "31001", ""),
            row("not sorted", "data", "Fdw.Data", "message", "DataLog.C", "31002", ""),
            row("move", "services", "Fdw.Services", "message", "ServicesLog.D", "31003", "21002"),
        )

        self.assertEqual(0, self.run_it("data"))

        self.assertEqual(["A"], [move["member"] for move in self.moves()["moves"]])

    def test_the_rows_are_in_a_fixed_order_whatever_the_order_of_the_table(self):
        self.table(
            row("move", "data", "Fdw.Data", "message", "DataLog.Zed", "31000", "21001"),
            row("move", "data", "Fdw.Data", "message", "DataLog.Alpha", "31001", "21002"),
        )

        self.assertEqual(0, self.run_it("data"))

        self.assertEqual(["Alpha", "Zed"], [move["member"] for move in self.moves()["moves"]])

    def test_a_domain_the_table_does_not_hold_is_refused_and_names_the_known_ones(self):
        self.table(row("move", "data", "Fdw.Data", "message", "DataLog.A", "31000", "21001"))

        self.assertEqual(4, self.run_it("dta"))

        self.assertFalse(os.path.exists(self.out))

    def test_a_move_row_with_no_proposed_number_is_refused_and_named(self):
        self.table(row("move", "data", "Fdw.Data", "message", "DataLog.A", "31000", ""))

        self.assertEqual(4, self.run_it("data"))

        self.assertFalse(os.path.exists(self.out))

    def test_a_number_that_is_not_a_number_is_refused(self):
        self.table(row("move", "data", "Fdw.Data", "message", "DataLog.A", "31x00", "21001"))

        self.assertEqual(4, self.run_it("data"))

    def test_the_same_member_twice_is_refused(self):
        self.table(
            row("move", "data", "Fdw.Data", "message", "DataLog.A", "31000", "21001"),
            row("move", "data", "Fdw.Data", "message", "DataLog.A", "31000", "21001"),
        )

        self.assertEqual(4, self.run_it("data"))

    def test_domains_that_hold_no_move_row_give_no_file(self):
        self.table(row("unclear", "data", "Fdw.Data", "message", "DataLog.B", "31001", ""))

        self.assertEqual(4, self.run_it("data"))

        self.assertFalse(os.path.exists(self.out))

    def test_a_missing_argument_is_a_usage_exit(self):
        self.table(row("move", "data", "Fdw.Data", "message", "DataLog.A", "31000", "21001"))

        self.assertEqual(3, moves_from_table.run(["--tsv", self.tsv, "--domains", "data"]))
        self.assertEqual(3, moves_from_table.run(["--tsv", self.tsv, "--out", self.out]))

    def test_a_table_without_the_columns_it_needs_is_refused(self):
        with open(self.tsv, "w", encoding="utf-8") as handle:
            handle.write("status\tdomain\nmove\tdata\n")

        self.assertEqual(4, self.run_it("data"))


if __name__ == "__main__":
    unittest.main()
