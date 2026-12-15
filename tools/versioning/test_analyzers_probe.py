"""public/tools/Fdw.AnalyzersProbe/probe.sh proves the Fdw.Analyzers package reaches a consumer (FDW-9054).

Each scenario runs the script against a fake `dotnet` on PATH that answers as the SDK would for the probe project: no network, no build, no
package. A run that passes where it must fail is the bug this guards against, so most scenarios are the ways the proof must refuse.
"""
import os
import stat
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
PROBE = os.path.abspath(os.path.join(HERE, "..", "Fdw.AnalyzersProbe", "probe.sh"))
VERSION = "1.8.1-internal.20261206.7126"

# FAKE_RESTORE, FAKE_PROPERTY, FAKE_PLANTED and FAKE_CLEAN pick what each dotnet verb answers.
FAKE_DOTNET = """#!/usr/bin/env bash
verb="$1"; shift
case "$verb" in
  restore)
    [ "$FAKE_RESTORE" = fails ] && { echo "error NU1101: Unable to find package Fdw.Analyzers"; exit 1; }
    exit 0 ;;
  msbuild)
    if [ "$FAKE_PROPERTY" = present ]; then echo '{"Items":{"CompilerVisibleProperty":[{"Identity":"FDW_RequireFailureLogger"}]}}'
    else echo '{"Items":{"CompilerVisibleProperty":[]}}'; fi
    exit 0 ;;
  build)
    case "$*" in
      *FDW_RequireFailureLogger=false*)
        [ "$FAKE_CLEAN" = fails ] && { echo "error CS0246: something else is wrong"; exit 1; }
        echo "Build succeeded."; exit 0 ;;
    esac
    case "$FAKE_PLANTED" in
      rule) echo "Planted.cs(12,67): error FDW083: 'Failure' is called with a result code and no logger"; exit 1 ;;
      other) echo "Planted.cs(6,15): error CS0103: not an FDW rule"; exit 1 ;;
      *) echo "Build succeeded."; exit 0 ;;
    esac ;;
esac
exit 64
"""


def run_probe(test, version=VERSION, restore="ok", prop="present", planted="rule", clean="ok"):
    work = tempfile.TemporaryDirectory()
    test.addCleanup(work.cleanup)
    bin_dir = os.path.join(work.name, "bin")
    os.makedirs(bin_dir)
    fake = os.path.join(bin_dir, "dotnet")
    with open(fake, "w") as handle:
        handle.write(FAKE_DOTNET)
    os.chmod(fake, os.stat(fake).st_mode | stat.S_IEXEC)
    env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ["PATH"], FAKE_RESTORE=restore, FAKE_PROPERTY=prop, FAKE_PLANTED=planted, FAKE_CLEAN=clean)
    args = ["bash", PROBE] + ([version] if version else [])
    done = subprocess.run(args, env=env, capture_output=True, text=True)
    return done.returncode, done.stdout + done.stderr


class AnalyzersProbeTests(unittest.TestCase):
    def test_given_a_consumer_that_gets_the_analyzers_the_probe_passes_with_its_three_steps(self):
        code, out = run_probe(self)

        self.assertEqual(code, 0, out)
        for step in ("step 1 ok", "step 2 ok", "step 3 ok"):
            self.assertIn(step, out)
        self.assertIn("FDW083", out)
        self.assertIn("Fdw.Analyzers " + VERSION + " reaches a consumer", out)

    def test_given_no_version_the_probe_fails_loud_and_assumes_none(self):
        code, out = run_probe(self, version="")

        self.assertEqual(code, 2, out)
        self.assertIn("None is assumed", out)

    def test_given_a_package_that_does_not_restore_the_probe_fails(self):
        code, out = run_probe(self, restore="fails")

        self.assertNotEqual(code, 0)
        self.assertIn("did not restore", out)

    def test_given_a_package_whose_props_do_not_reach_the_consumer_the_probe_fails_at_step_1(self):
        code, out = run_probe(self, prop="absent")

        self.assertNotEqual(code, 0)
        self.assertIn("step 1", out)
        self.assertNotIn("step 2 ok", out)

    def test_given_a_build_that_passes_with_the_planted_failure_the_probe_fails_at_step_2(self):
        code, out = run_probe(self, planted="passes")

        self.assertNotEqual(code, 0)
        self.assertIn("PASSED, so FDW083 is not running", out)

    def test_given_a_build_that_fails_on_something_other_than_the_fdw_rule_the_probe_fails_at_step_2(self):
        code, out = run_probe(self, planted="other")

        self.assertNotEqual(code, 0)
        self.assertIn("not on FDW083", out)

    def test_given_a_project_that_does_not_build_clean_with_the_property_stated_false_the_probe_fails_at_step_3(self):
        code, out = run_probe(self, clean="fails")

        self.assertNotEqual(code, 0)
        self.assertIn("step 3", out)
        self.assertNotIn("probe: OK", out)


if __name__ == "__main__":
    unittest.main()
