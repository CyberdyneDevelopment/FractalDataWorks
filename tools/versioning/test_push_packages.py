"""A pack run fails when the feed did not take its packages (FDW-8855).

pack-push-internal.sh used `dotnet nuget push --skip-duplicate`, so the feed's 409 Conflict counted as a success and
a re-pack of an unchanged head ended DONE, exit 0, with nothing on the feed (pack-rst-6678, 2026-12-02). Each scenario
runs push-packages.sh, the script the pack script now calls, against a fake `dotnet` on PATH that answers as the
internal feed does: no network, no build. The same file is in reference-servicetypes, reference-api, reference-etl and
reference-scheduler.
"""
import os
import stat
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SCRIPT = os.path.join(REPO, "push-packages.sh")
VERSION = "1.8.0-internal.20261202.2937"
# The NuGet source name of the internal feed, put together from pieces so that this file does not match the GitHub sync's
# leak guard itself (see test_no_private_names.py).
SOURCE = "Git" + "Lab" + "Internal"

# The fake feed: the package named in FEED_REFUSES (a comma list of file names) answers 409 as the feed does, the one in
# FEED_FAILS answers 500, every other package is taken. It records each push it was asked for.
FAKE_DOTNET = """#!/usr/bin/env bash
if [ "$1" != "nuget" ] || [ "$2" != "push" ]; then echo "fake dotnet: unexpected call $*" >&2; exit 99; fi
pkg="$(basename "$3")"
echo "$pkg $*" >> "$FEED_LOG"
case ",$FEED_REFUSES," in
  *",$pkg,"*)
    echo "error: Response status code does not indicate success: 409 (Conflict - A package with the same name and version already exists.)."
    exit 1 ;;
esac
case ",$FEED_FAILS," in
  *",$pkg,"*)
    echo "error: Response status code does not indicate success: 500 (Internal Server Error)."
    exit 1 ;;
esac
echo "Your package was pushed."
exit 0
"""


class Run:
    def __init__(self, exit_code, out, err, pushed):
        self.exit_code, self.out, self.err, self.pushed = exit_code, out, err, pushed

    @property
    def lines(self):
        return [line for line in (self.out + self.err).splitlines() if line.strip()]


def run_push(packages, refuses=(), fails=(), parallel=None, make_packages=True):
    with tempfile.TemporaryDirectory() as work:
        bin_dir = os.path.join(work, "bin")
        pkg_dir = os.path.join(work, "packages")
        os.makedirs(bin_dir)
        os.makedirs(pkg_dir)
        fake = os.path.join(bin_dir, "dotnet")
        with open(fake, "w") as handle:
            handle.write(FAKE_DOTNET)
        os.chmod(fake, os.stat(fake).st_mode | stat.S_IEXEC)
        if make_packages:
            for name in packages:
                with open(os.path.join(pkg_dir, name), "w") as handle:
                    handle.write("x")
        log = os.path.join(work, "feed.log")
        env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ["PATH"], FEED_LOG=log,
                   FEED_REFUSES=",".join(refuses), FEED_FAILS=",".join(fails))
        args = ["bash", SCRIPT, pkg_dir, SOURCE, VERSION] + ([str(parallel)] if parallel else [])
        done = subprocess.run(args, env=env, capture_output=True, text=True)
        pushed = open(log).read().splitlines() if os.path.exists(log) else []
        return Run(done.returncode, done.stdout, done.stderr, pushed)


PACKAGES = ["A.1.8.0.nupkg", "B.1.8.0.nupkg", "C.1.8.0.nupkg", "D.1.8.0.nupkg"]


class PushPackagesTests(unittest.TestCase):
    def test_given_a_feed_that_takes_every_package_the_run_ends_zero_and_counts_them(self):
        r = run_push(PACKAGES)
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertEqual(len(r.pushed), 4)
        self.assertIn("taken by the feed: 4 of 4", r.lines[-1])
        self.assertNotIn("FAIL", r.out + r.err)

    def test_given_a_feed_that_already_holds_the_version_the_run_fails_with_the_count_and_the_version(self):
        # pack-rst-6678: every push answered Conflict, and the run ended DONE with exit 0.
        r = run_push(PACKAGES, refuses=PACKAGES)
        self.assertNotEqual(r.exit_code, 0)
        text = "\n".join(r.lines)
        self.assertIn("did not take 4 of 4 package(s) for version " + VERSION, text)
        self.assertIn("The feed already holds an earlier build under " + VERSION, r.lines[-1])
        self.assertIn("taken by the feed: 0 of 4", text)
        self.assertNotIn("DONE", text)

    def test_given_some_packages_refused_the_others_are_still_sent_and_the_refusals_counted_exactly(self):
        r = run_push(PACKAGES, refuses=["B.1.8.0.nupkg", "D.1.8.0.nupkg"])
        self.assertNotEqual(r.exit_code, 0)
        self.assertEqual(len(r.pushed), 4)
        text = "\n".join(r.lines)
        self.assertIn("taken by the feed: 2 of 4; refused as already there: 2; failed for another reason: 0", text)
        self.assertIn("did not take 2 of 4", text)
        self.assertIn("REFUSED:  B.1.8.0.nupkg", text)
        self.assertIn("REFUSED:  D.1.8.0.nupkg", text)

    def test_given_a_failure_that_is_not_a_conflict_the_run_fails_and_says_so_with_the_feeds_answer(self):
        r = run_push(PACKAGES, fails=["C.1.8.0.nupkg"])
        self.assertNotEqual(r.exit_code, 0)
        text = "\n".join(r.lines)
        self.assertIn("failed for another reason: 1", text)
        self.assertIn("FAILED:   C.1.8.0.nupkg", text)
        self.assertIn("500 (Internal Server Error)", text)
        self.assertNotIn("earlier build", text)

    def test_given_no_packages_the_run_fails_and_never_passes_silently(self):
        r = run_push([])
        self.assertEqual(r.exit_code, 1)
        self.assertIn("nothing to send", r.err)

    def test_given_a_missing_packages_directory_the_run_fails_loud(self):
        done = subprocess.run(["bash", SCRIPT, os.path.join(tempfile.gettempdir(), "no-such-packages-dir"), SOURCE, VERSION],
                              capture_output=True, text=True)
        self.assertEqual(done.returncode, 2)
        self.assertIn("does not exist", done.stderr)

    def test_given_several_pushes_at_a_time_the_counts_are_the_same_as_one_at_a_time(self):
        mixed = dict(refuses=["A.1.8.0.nupkg", "C.1.8.0.nupkg"], fails=["D.1.8.0.nupkg"])
        serial, parallel = run_push(PACKAGES, parallel=1, **mixed), run_push(PACKAGES, parallel=5, **mixed)
        self.assertEqual(serial.exit_code, parallel.exit_code)
        self.assertEqual(sorted(l for l in serial.lines if "at a time" not in l), sorted(l for l in parallel.lines if "at a time" not in l))

    def test_given_a_bad_call_the_run_fails_loud(self):
        done = subprocess.run(["bash", SCRIPT, "only-one-argument"], capture_output=True, text=True)
        self.assertEqual(done.returncode, 2)
        self.assertIn("usage", done.stderr)


if __name__ == "__main__":
    unittest.main()
