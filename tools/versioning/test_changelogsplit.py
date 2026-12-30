import contextlib
import io
import os
import tempfile
import unittest

import changelogsplit

PREFIXES = ["FDW", "RUI"]

HEAD = "# Changelog\n\nAll notable changes.\n\n"

SHIPPED_A = "- **Two containers keep their own fields (FDW-8880).** A container is identified by its path.\n  - Upgrade: `Keys` takes a path and a container.\n"
SHIPPED_B = "- **A store is built with no connection id (FDW-8771).** `ConnectionId` is `Guid?`.\n"
SHIPPED_C = "- A schedule read states the event (FDW-8584).\n"
NEW_A = "- **A new thing (FDW-9054).** It is new.\n"
NEW_B = "- **More members take the logger (FDW 1.8.1, FDW-9012).** Each gains `ILogger logger`.\n  **Upgrade:** pass the logger.\n"


def main_text(eol="\n"):
    text = (HEAD + "## [Unreleased]\n\n## [1.8.0] - 2026-12-03\n\n### Breaking\n" + SHIPPED_A + SHIPPED_B +
            "\n### Added\n" + SHIPPED_C + "\n## [1.7.0] - 2026-11-30\n\n### Fixed\n- An older fix (FDW-7000).\n")
    return text.replace("\n", eol)


def current_text(body, eol="\n"):
    text = HEAD + "## [Unreleased]\n\n" + body + "\n## [1.7.0] - 2026-11-30\n\n### Fixed\n- An older fix (FDW-7000).\n"
    return text.replace("\n", eol)


def split(body, eol="\n", reviewed=None):
    out, refusals, counts, _ = changelogsplit.split(main_text(eol), current_text(body, eol), "1.8.0", "1.8.1", "2026-12-07", PREFIXES,
                                                    reviewed=reviewed)
    return out, refusals, counts


class SplitTests(unittest.TestCase):
    def test_given_an_entry_equal_to_mains_it_is_dropped_from_the_next_section(self):
        out, refusals, counts = split("### Breaking\n" + SHIPPED_A + NEW_A)
        self.assertEqual([], refusals)
        next_section = out.split("## [1.8.1] - 2026-12-07")[1].split("## [1.8.0]")[0]
        self.assertIn("A new thing (FDW-9054)", next_section)
        self.assertNotIn("Two containers", next_section)
        self.assertEqual((3, 1, 0, 0), counts)

    def test_given_an_entry_not_on_main_it_stays_under_its_heading(self):
        out, _, _ = split("### Added\n" + NEW_A)
        self.assertIn("## [1.8.1] - 2026-12-07\n\n### Added\n" + NEW_A, out)

    def test_given_a_heading_left_with_no_entry_it_goes(self):
        out, _, _ = split("### Breaking\n" + SHIPPED_A + SHIPPED_B + "\n### Added\n" + NEW_A)
        next_section = out.split("## [1.8.1] - 2026-12-07")[1].split("## [1.8.0]")[0]
        self.assertNotIn("### Breaking", next_section)
        self.assertIn("### Added", next_section)

    def test_given_a_comment_marker_block_it_stays_under_the_next_section(self):
        block = "<!-- breaking-by-package:begin -->\n- **Every member by package (FDW 1.8.1): 331 entries.**\n  - `Fdw.Data`: 11 (10 logger).\n<!-- breaking-by-package:end -->\n"
        out, refusals, _ = split("### Breaking\n" + SHIPPED_A + block)
        self.assertEqual([], refusals)
        self.assertIn(block, out.split("## [1.8.1] - 2026-12-07")[1].split("## [1.8.0]")[0])

    def test_given_an_entry_with_a_sub_list_and_a_table_it_is_matched_whole(self):
        entry = "- **A table (FDW-8000).** Codes:\n\n  | Old | New |\n  |---|---|\n  | `A-1` | `A-2` |\n"
        main = main_text().replace(SHIPPED_B, SHIPPED_B + entry)
        out, refusals, counts, _ = changelogsplit.split(main, current_text("### Breaking\n" + entry + NEW_A), "1.8.0", "1.8.1", "2026-12-07", PREFIXES)
        self.assertEqual([], refusals)
        self.assertEqual((4, 1, 0, 0), counts)

    def test_given_mains_section_it_is_copied_byte_for_byte_with_lf_and_with_crlf(self):
        for eol in ("\n", "\r\n"):
            out, refusals, _ = split("### Added\n" + NEW_A, eol)
            main = main_text(eol)
            shipped = main[main.index("## [1.8.0]"):main.index("## [1.7.0]")]
            self.assertIn(shipped, out)
            self.assertEqual([], refusals)

    def test_given_the_output_it_holds_an_empty_unreleased_then_the_next_then_the_shipped_then_the_older_sections(self):
        out, _, _ = split("### Added\n" + NEW_A)
        order = [out.index(h) for h in ("## [Unreleased]", "## [1.8.1] - 2026-12-07", "## [1.8.0] - 2026-12-03", "## [1.7.0]")]
        self.assertEqual(sorted(order), order)
        self.assertIn("## [Unreleased]\n\n## [1.8.1]", out)

    def test_given_main_with_no_shipped_section_it_is_refused(self):
        with self.assertRaisesRegex(changelogsplit.ChangelogError, "main holds no \\[1.8.0\\]"):
            changelogsplit.split(HEAD + "## [Unreleased]\n\n## [1.7.0]\n", current_text(NEW_A), "1.8.0", "1.8.1", "2026-12-07", PREFIXES)

    def test_given_a_current_file_already_split_it_is_refused(self):
        out, _, _ = split("### Added\n" + NEW_A)
        with self.assertRaisesRegex(changelogsplit.ChangelogError, "already split"):
            changelogsplit.split(main_text(), out, "1.8.0", "1.8.1", "2026-12-07", PREFIXES)

    def test_given_a_missing_value_it_is_refused(self):
        for args in (("", "1.8.1", "2026-12-07", PREFIXES), ("1.8.0", "", "2026-12-07", PREFIXES),
                     ("1.8.0", "1.8.1", "", PREFIXES), ("1.8.0", "1.8.1", "2026-12-07", [])):
            with self.assertRaises(changelogsplit.ChangelogError):
                changelogsplit.split(main_text(), current_text(NEW_A), *args)


class CheckTests(unittest.TestCase):
    def verify(self, text, main=None, reviewed=None):
        refusals, counts, _ = changelogsplit.check(main or main_text(), text, "1.8.0", "1.8.1", PREFIXES, reviewed=reviewed)
        return refusals, counts

    def test_given_a_clean_split_it_passes_and_counts_both_sections(self):
        out, _, _ = split("### Breaking\n" + SHIPPED_A + NEW_A)
        refusals, counts = self.verify(out)
        self.assertEqual([], refusals)
        self.assertEqual((3, 1, 0, 0), counts)

    def test_given_an_edited_shipped_entry_it_is_refused(self):
        out, _, _ = split("### Added\n" + NEW_A)
        refusals, _ = self.verify(out.replace("`Guid?`", "`Guid`"))
        self.assertTrue(any("EDITED_OR_MISSING" in r and "not main's" in r for r in refusals))
        self.assertTrue(any("EDITED_OR_MISSING" in r and "FDW-8771" in r for r in refusals))

    def test_given_a_missing_shipped_entry_it_is_refused(self):
        out, _, _ = split("### Added\n" + NEW_A)
        refusals, _ = self.verify(out.replace(SHIPPED_C, ""))
        self.assertTrue(any("EDITED_OR_MISSING" in r and "FDW-8584" in r for r in refusals))

    def test_given_an_entry_in_both_sections_it_is_refused(self):
        out, _, _ = split("### Added\n" + NEW_A)
        refusals, _ = self.verify(out.replace(NEW_A, NEW_A + SHIPPED_B))
        self.assertTrue(any(r.startswith("IN_BOTH") and "FDW-8771" in r for r in refusals))

    def test_given_a_next_entry_whose_item_is_in_the_shipped_section_it_is_refused_with_the_key(self):
        amend = "- **A line the release amends (FDW-8771, FDW 1.8.1).** It now says more.\n"
        out, refusals, _ = split("### Added\n" + amend)
        self.assertTrue(any(r.startswith("ITEM_SHIPPED") and "FDW-8771" in r for r in refusals))
        self.assertTrue(any(r.startswith("ITEM_SHIPPED") for r in self.verify(out)[0]))

    def test_given_a_result_code_in_a_headline_it_is_not_read_as_an_item(self):
        entry = "- **A refusal answers (FDW-9300; DATASETS-8771).** Its code is new.\n"
        _, refusals, _ = split("### Added\n" + entry)
        self.assertEqual([], refusals)

    def test_given_an_item_of_another_prefix_that_is_not_stated_it_is_not_read(self):
        entry = "- **A console line (TC-8771).** Not an item of these prefixes.\n"
        _, refusals, _ = split("### Added\n" + entry)
        self.assertEqual([], refusals)

    def test_given_a_file_with_no_next_section_it_is_refused(self):
        refusals, _ = self.verify(main_text())
        self.assertTrue(any("holds no [1.8.1]" in r for r in refusals))


AMEND = "- **A line the release amends (FDW-8771, FDW 1.8.1).** It now says more.\n"


def passes(text, item, reason="states a change made after 1.8.0"):
    import json
    entry = changelogsplit.entry_text(AMEND.splitlines(keepends=True)) if text is None else text
    return changelogsplit.parse_reviewed(
        json.dumps([{"hash": changelogsplit.entry_hash(entry), "item": item, "reason": reason}]), PREFIXES)


class ReviewedPassTests(unittest.TestCase):
    def test_given_a_pass_for_the_entry_and_its_item_the_check_lets_it_through_and_counts_it(self):
        out, refusals, counts = split("### Added\n" + AMEND, reviewed=passes(None, "FDW-8771"))
        self.assertEqual([], refusals)
        self.assertEqual((3, 1, 1, 0), counts)

    def test_given_no_pass_the_same_entry_is_refused_with_its_hash(self):
        _, refusals, _ = split("### Added\n" + AMEND)
        self.assertEqual(1, len(refusals))
        self.assertIn(changelogsplit.entry_hash(changelogsplit.entry_text(AMEND.splitlines(keepends=True))), refusals[0])

    def test_given_the_entry_edited_after_its_pass_it_is_refused_again(self):
        _, refusals, _ = split("### Added\n" + AMEND.replace("says more", "says a good deal more"), reviewed=passes(None, "FDW-8771"))
        self.assertEqual(1, len(refusals))

    def test_given_a_pass_for_another_item_the_entry_is_refused(self):
        _, refusals, _ = split("### Added\n" + AMEND, reviewed=passes(None, "FDW-8584"))
        self.assertEqual(1, len(refusals))

    def test_given_an_entry_naming_two_shipped_items_one_pass_leaves_the_other_open(self):
        entry = "- **Amends two (FDW-8771, FDW-8584).** More.\n"
        text = changelogsplit.entry_text(entry.splitlines(keepends=True))
        _, refusals, _ = split("### Added\n" + entry, reviewed=passes(text, "FDW-8771"))
        self.assertEqual(1, len(refusals))
        self.assertIn("names FDW-8584, which", refusals[0])

    def test_given_a_pass_that_matches_no_entry_it_is_a_note_and_not_a_refusal(self):
        out = split("### Added\n" + NEW_A)[0]
        refusals, counts, notes = changelogsplit.check(main_text(), out, "1.8.0", "1.8.1", PREFIXES, reviewed=passes(None, "FDW-8771"))
        self.assertEqual([], refusals)
        self.assertTrue(notes[0].startswith("STALE_PASS"))

    def test_given_a_pass_row_that_is_not_complete_the_list_is_refused(self):
        import json
        good = {"hash": "a" * 64, "item": "FDW-8771", "reason": "r"}
        for bad in ({"hash": "a" * 64, "item": "FDW-8771"}, dict(good, hash="xyz"), dict(good, item="DATASETS-20040"),
                    dict(good, reason=""), dict(good, reason="two\nlines"), dict(good, extra=1)):
            with self.assertRaises(changelogsplit.ChangelogError):
                changelogsplit.parse_reviewed(json.dumps([bad]), PREFIXES)
        with self.assertRaises(changelogsplit.ChangelogError):
            changelogsplit.parse_reviewed(json.dumps([good, good]), PREFIXES)


MAIN_SQUASHED = HEAD + "## [Unreleased] - 2026-03-17\n\n### Added\n" + SHIPPED_A + SHIPPED_C + "\n## [1.4.4] - 2026-10-30\n\n- An old line.\n"


def squashed_current(body):
    return HEAD + "## [Unreleased] - 2026-03-17\n\n" + body + "\n## [1.4.4] - 2026-10-30\n\n- An old line.\n"


class FromUnreleasedTests(unittest.TestCase):
    ITEMS = {"FDW-8880", "FDW-8584", "FDW-9054"}

    def run_split(self, body, items=None, date="2026-12-03"):
        return changelogsplit.split(MAIN_SQUASHED, squashed_current(body), "1.8.0", "1.8.1", "2026-12-07", PREFIXES,
                                    from_unreleased=True, shipped_date=date, release_items=items or self.ITEMS)

    def test_given_mains_unreleased_the_shipped_section_is_its_body_under_a_heading_with_the_stated_date(self):
        out, refusals, counts, _ = self.run_split("### Added\n" + SHIPPED_A + SHIPPED_C + NEW_A)
        self.assertEqual([], refusals)
        self.assertIn("## [1.8.0] - 2026-12-03\n\n### Added\n" + SHIPPED_A + SHIPPED_C + "\n## [1.4.4]", out)
        self.assertEqual((2, 1, 0, 0), counts)
        self.assertNotIn("2026-03-17", out)

    def test_given_internal_only_entries_they_go_under_the_next_section(self):
        out, _, _, _ = self.run_split("### Added\n" + SHIPPED_A + NEW_A)
        self.assertIn("## [1.8.1] - 2026-12-07\n\n### Added\n" + NEW_A, out)

    def test_given_an_entry_of_only_unlisted_items_it_goes_under_a_before_section_below_the_shipped_one_as_mains_text(self):
        out, refusals, counts, notes = self.run_split("### Added\n" + SHIPPED_A + SHIPPED_C + NEW_A, items={"FDW-8880", "FDW-9054"})
        self.assertEqual([], refusals)
        self.assertEqual((1, 1, 0, 1), counts)
        self.assertIn("## [1.8.0] - 2026-12-03\n\n### Added\n" + SHIPPED_A + "\n## [Before 1.8.0] (main's Unreleased, never cut into a section)\n\n### Added\n"
                      + SHIPPED_C + "\n## [1.4.4]", out)
        self.assertTrue(any(n.startswith("BEFORE:") and "FDW-8584 is in no earlier release" in n for n in notes))

    def test_given_an_earlier_items_list_the_before_note_names_the_release_that_carries_the_item(self):
        _, _, _, notes = changelogsplit.split(MAIN_SQUASHED, squashed_current("### Added\n" + SHIPPED_A + SHIPPED_C), "1.8.0", "1.8.1", "2026-12-07", PREFIXES,
                                              from_unreleased=True, shipped_date="2026-12-03", release_items={"FDW-8880"},
                                              earlier=[("1.6.0", {"FDW-1"}), ("1.7.0", {"FDW-8584"})])
        self.assertTrue(any("FDW-8584 shipped in 1.7.0" in n for n in notes))

    def test_given_an_entry_naming_a_listed_item_beside_an_unlisted_one_it_stays_shipped_with_a_note(self):
        mixed = "- **The write rules of FDW-8232 are proved (FDW-8880).** A mixed headline.\n"
        main = HEAD + "## [Unreleased] - 2026-03-17\n\n### Added\n" + mixed + "\n## [1.4.4] - 2026-10-30\n\n- An old line.\n"
        out, refusals, counts, notes = changelogsplit.split(main, squashed_current("### Added\n" + mixed), "1.8.0", "1.8.1", "2026-12-07", PREFIXES,
                                                            from_unreleased=True, shipped_date="2026-12-03", release_items={"FDW-8880"})
        self.assertEqual([], refusals)
        self.assertEqual((1, 0, 0, 0), counts)
        self.assertNotIn("[Before 1.8.0]", out)
        self.assertTrue(any(n.startswith("MIXED:") and "FDW-8232" in n for n in notes))

    def test_given_a_before_entry_also_in_the_next_section_or_edited_the_check_refuses(self):
        out, _, _, _ = self.run_split("### Added\n" + SHIPPED_A + SHIPPED_C, items={"FDW-8880"})
        again = out.replace("## [1.8.1] - 2026-12-07\n\n", "## [1.8.1] - 2026-12-07\n\n" + SHIPPED_C + "\n", 1)
        refusals, _, _ = changelogsplit.check(MAIN_SQUASHED, again, "1.8.0", "1.8.1", PREFIXES, from_unreleased=True, shipped_date="2026-12-03", release_items={"FDW-8880"})
        self.assertTrue(any(r.startswith("IN_BOTH") for r in refusals))
        edited = out.replace("A schedule read states the event", "A schedule read says the event")
        refusals, _, _ = changelogsplit.check(MAIN_SQUASHED, edited, "1.8.0", "1.8.1", PREFIXES, from_unreleased=True, shipped_date="2026-12-03", release_items={"FDW-8880"})
        self.assertTrue(any(r.startswith("EDITED_OR_MISSING") and "Before 1.8.0" in r for r in refusals))

    def test_given_the_shipped_date_missing_it_is_refused(self):
        with self.assertRaises(changelogsplit.ChangelogError):
            self.run_split("### Added\n" + NEW_A, date="")

    def test_given_main_with_no_unreleased_section_it_is_refused(self):
        with self.assertRaisesRegex(changelogsplit.ChangelogError, "main holds no \\[Unreleased\\]"):
            changelogsplit.split(HEAD + "## [1.4.4]\n", squashed_current(NEW_A), "1.8.0", "1.8.1", "2026-12-07", PREFIXES,
                                 from_unreleased=True, shipped_date="2026-12-03", release_items=self.ITEMS)

    def test_given_a_release_items_file_without_the_repo_it_is_refused(self):
        with self.assertRaises(changelogsplit.ChangelogError):
            changelogsplit.parse_release_items('{"other": ["FDW-1"]}', "databases")
        self.assertEqual({"FDW-1"}, changelogsplit.parse_release_items('{"databases": ["FDW-1"]}', "databases"))


class CommandTests(unittest.TestCase):
    def run_main(self, argv):
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            try:
                code = changelogsplit.main(argv)
            except SystemExit as exit_:
                code = exit_.code
        return code, out.getvalue(), err.getvalue()

    def files(self, body):
        folder = tempfile.mkdtemp()
        paths = {}
        for name, text in (("main.md", main_text()), ("current.md", current_text(body))):
            paths[name] = os.path.join(folder, name)
            with open(paths[name], "wb") as handle:
                handle.write(text.encode("utf-8"))
        paths["out.md"] = os.path.join(folder, "out.md")
        return paths

    def args(self, paths, *extra):
        return ["split", "--main", paths["main.md"], "--current", paths["current.md"], "--shipped", "1.8.0", "--next", "1.8.1",
                "--next-date", "2026-12-07", "--item-prefix", "FDW", "--out", paths["out.md"], *extra]

    def test_given_a_clean_split_it_writes_the_file_and_exits_0_and_check_agrees(self):
        paths = self.files("### Added\n" + NEW_A)
        code, out, err = self.run_main(self.args(paths))
        self.assertEqual((0, ""), (code, err))
        self.assertIn("[1.8.0] 3 entries, [1.8.1] 1 entries, 0 passed by review", out)
        code, _, err = self.run_main(["check", "--main", paths["main.md"], "--file", paths["out.md"], "--shipped", "1.8.0",
                                      "--next", "1.8.1", "--item-prefix", "FDW"])
        self.assertEqual((0, ""), (code, err))

    def test_given_a_refusal_it_still_writes_the_file_prints_every_refusal_and_exits_1(self):
        paths = self.files("### Added\n- **Amends (FDW-8771).** More.\n- **Amends (FDW-8584).** More.\n")
        code, _, err = self.run_main(self.args(paths))
        self.assertEqual(1, code)
        self.assertEqual(2, err.count("REFUSED ITEM_SHIPPED"))
        self.assertTrue(os.path.exists(paths["out.md"]))

    def test_given_a_missing_argument_it_is_refused(self):
        paths = self.files("### Added\n" + NEW_A)
        argv = [a for a in self.args(paths) if a not in ("--next-date", "2026-12-07")]
        code, _, _ = self.run_main(argv)
        self.assertNotEqual(0, code)

    def test_given_main_with_no_shipped_section_it_prints_one_line_and_exits_1(self):
        paths = self.files("### Added\n" + NEW_A)
        with open(paths["main.md"], "wb") as handle:
            handle.write((HEAD + "## [Unreleased]\n\n## [1.7.0]\n").encode("utf-8"))
        code, _, err = self.run_main(self.args(paths))
        self.assertEqual(1, code)
        self.assertIn("main holds no [1.8.0] section", err)


if __name__ == "__main__":
    unittest.main()
