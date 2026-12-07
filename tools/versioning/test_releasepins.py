import contextlib
import io
import json
import os
import tempfile
import unittest

import release
import releasepins

HERE = os.path.dirname(os.path.abspath(__file__))
BASELINE = os.path.join(HERE, "baseline")

CONSUMER = """﻿<Project>
  <ItemGroup>
    <PackageVersion Include="Anthropic" Version="13.12.0" />
    <PackageVersion Include="Fdw.Results" Version="$(FdwVersion)" />
    <PackageVersion Include="Fdw.Abstractions" Version="$(FdwVersion)" />
    <PackageVersion Include="FdwReferenceConnections.MsSql" Version="$(FdwReferenceVersion)" />
  </ItemGroup>
</Project>
"""


def record(packages, number="1.8.0"):
    """A release record as release.check_record wants one, with the project manifest keys present."""
    body = {"release": number, "packages": packages}
    for key in release.MANIFEST_KEYS:
        body[key] = {}
    return body


class Folder:
    """A temporary folder with a record and a consumer in it, removed when the test that made it ends."""
    def __init__(self, test, packages, consumer=CONSUMER, number="1.8.0"):
        self.dir = tempfile.TemporaryDirectory()
        test.addCleanup(self.dir.cleanup)
        self.record = os.path.join(self.dir.name, f"release-FDW-{number}.json")
        self.consumer = os.path.join(self.dir.name, "Directory.Packages.props")
        self.props = os.path.join(self.dir.name, releasepins.FILE_NAME)
        with open(self.record, "w", encoding="utf-8") as f:
            json.dump(record(packages, number), f)
        with open(self.consumer, "w", encoding="utf-8") as f:
            f.write(consumer)

    def run(self, *argv):
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            code = releasepins.main(list(argv))
        return code, out.getvalue(), err.getvalue()

    def generate(self):
        return self.run("generate", "--record", self.record, "--consumer", self.consumer, "--out", self.props)

    def check(self):
        return self.run("check", "--record", self.record, "--consumer", self.consumer, "--props", self.props)

    def held(self):
        with open(self.props, encoding="utf-8") as f:
            return f.read()


PACKAGES = {"Fdw.Results": "1.8.0", "Fdw.Abstractions": "1.7.0", "Fdw.Validation.Abstractions": "1.7.0"}


class GenerateTests(unittest.TestCase):
    def test_every_package_of_the_record_is_pinned_at_its_exact_version_sorted_by_id(self):
        folder = Folder(self, PACKAGES)
        code, _, err = folder.generate()
        self.assertEqual(code, 0, err)
        lines = [line.strip() for line in folder.held().splitlines() if "PackageVersion" in line]
        self.assertEqual(lines, [
            '<PackageVersion Update="Fdw.Abstractions" Version="[1.7.0]" />',
            '<PackageVersion Update="Fdw.Results" Version="[1.8.0]" />',
            '<PackageVersion Update="Fdw.Validation.Abstractions" Version="[1.7.0]" />',
        ])

    def test_the_header_states_the_record_and_the_release(self):
        folder = Folder(self, PACKAGES)
        folder.generate()
        self.assertIn("from release-FDW-1.8.0.json (FDW release 1.8.0)", folder.held())

    def test_the_same_record_gives_the_same_bytes_whatever_the_order_of_its_packages(self):
        first, second = Folder(self, PACKAGES), Folder(self, dict(reversed(list(PACKAGES.items()))))
        first.generate()
        second.generate()
        self.assertEqual(first.held(), second.held())

    def test_a_consumer_id_the_record_lacks_is_refused_named_and_nothing_is_written(self):
        folder = Folder(self, {"Fdw.Results": "1.8.0"})
        code, _, err = folder.generate()
        self.assertEqual(code, 1)
        self.assertIn("PINS_NOT_IN_RECORD", err)
        self.assertIn("Fdw.Abstractions", err)
        self.assertFalse(os.path.exists(folder.props))

    def test_only_fdw_dot_ids_are_checked_against_the_record(self):
        folder = Folder(self, PACKAGES)
        code, _, err = folder.generate()
        self.assertEqual(code, 0, err)
        self.assertNotIn("FdwReferenceConnections", folder.held())

    def test_a_consumer_that_lists_no_fdw_package_is_refused(self):
        folder = Folder(self, PACKAGES, consumer='<Project><ItemGroup><PackageVersion Include="Anthropic" Version="1.0.0" /></ItemGroup></Project>')
        code, _, err = folder.generate()
        self.assertEqual(code, 1)
        self.assertIn("PINS_CONSUMER_EMPTY", err)

    def test_a_consumer_that_is_not_xml_is_refused(self):
        folder = Folder(self, PACKAGES, consumer="<Project>")
        code, _, err = folder.generate()
        self.assertEqual(code, 1)
        self.assertIn("PINS_CONSUMER_INVALID", err)

    def test_a_record_whose_release_differs_from_its_name_is_refused(self):
        folder = Folder(self, PACKAGES)
        os.replace(folder.record, os.path.join(folder.dir.name, "release-FDW-1.8.1.json"))
        folder.record = os.path.join(folder.dir.name, "release-FDW-1.8.1.json")
        code, _, err = folder.generate()
        self.assertEqual(code, 1)
        self.assertIn("BASELINE_RELEASE_MISMATCH", err)


class CheckTests(unittest.TestCase):
    def test_a_file_that_is_what_the_record_gives_passes(self):
        folder = Folder(self, PACKAGES)
        folder.generate()
        self.assertEqual(folder.check()[0], 0)

    def test_a_missing_file_fails(self):
        code, _, err = Folder(self, PACKAGES).check()
        self.assertEqual(code, 1)
        self.assertIn("PINS_FILE_MISSING", err)

    def test_a_file_from_another_record_fails(self):
        folder = Folder(self, PACKAGES)
        folder.generate()
        with open(folder.record, "w", encoding="utf-8") as f:
            json.dump(record({**PACKAGES, "Fdw.Abstractions": "1.8.0"}), f)
        code, _, err = folder.check()
        self.assertEqual(code, 1)
        self.assertIn("PINS_FILE_STALE", err)


class RepoRecordTests(unittest.TestCase):
    def test_the_latest_record_of_the_repo_gives_a_pin_for_every_package(self):
        path = release.latest_record(BASELINE)
        packages = release.read_record(path)["packages"]
        text = releasepins.render(release.read_record(path), os.path.basename(path), sorted(packages))
        self.assertEqual(text.count("<PackageVersion Update="), len(packages))


if __name__ == "__main__":
    unittest.main()
