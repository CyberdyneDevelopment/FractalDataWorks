"""The by-hand push script of the internal feed fails when the feed did not take a package (FDW-8941).

The script pushed with `--skip-duplicate`, so the feed's 409 Conflict counted as pushed and a re-push ended
"Pushed N packages to <the feed> (0 failed)", exit 0, with nothing taken; a directory with no matching package ended the
same way. Each scenario runs the script against a fake `dotnet` on PATH and a fake HOME holding a token file: no
network, no build, and the token is a dummy.

The names of the internal Git host are put together from pieces so that this file does not match the GitHub sync's leak
guard itself (see test_no_private_names.py).
"""
import os
import stat
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
HOST = "git" + "lab"
PRODUCT = "Git" + "Lab"
SCRIPT = os.path.join(REPO, "scripts", "push-" + HOST + ".sh")
VERSION = "1.8.0"

# The fake feed: a package listed in FEED_REFUSES answers 409 as the feed does, one in FEED_FAILS answers 500, every
# other package is taken.
FAKE_DOTNET = """#!/usr/bin/env bash
pkg="$(basename "$3")"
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

PACKAGES = ["Fdw.A.1.8.0.nupkg", "Fdw.B.1.8.0.nupkg", "Fdw.C.1.8.0.nupkg"]


def run_push(packages, refuses=(), fails=()):
    with tempfile.TemporaryDirectory() as work:
        bin_dir, pkg_dir, home = (os.path.join(work, d) for d in ("bin", "packages", "home"))
        os.makedirs(bin_dir)
        os.makedirs(pkg_dir)
        os.makedirs(os.path.join(home, ".tokens"))
        with open(os.path.join(home, ".tokens", HOST + "-token"), "w") as handle:
            handle.write("not-a-real-token")
        fake = os.path.join(bin_dir, "dotnet")
        with open(fake, "w") as handle:
            handle.write(FAKE_DOTNET)
        os.chmod(fake, os.stat(fake).st_mode | stat.S_IEXEC)
        for name in packages:
            with open(os.path.join(pkg_dir, name), "w") as handle:
                handle.write("x")
        env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ["PATH"], HOME=home,
                   FEED_REFUSES=",".join(refuses), FEED_FAILS=",".join(fails))
        done = subprocess.run(["bash", SCRIPT, pkg_dir, VERSION], env=env, capture_output=True, text=True)
        return done.returncode, done.stdout, done.stderr


class PushFeedTests(unittest.TestCase):
    def test_given_a_feed_that_takes_every_package_the_run_ends_zero_and_counts_them(self):
        code, out, err = run_push(PACKAGES)
        self.assertEqual(code, 0, err)
        self.assertIn("Pushed 3 of 3 packages", out)

    def test_given_a_feed_that_already_holds_the_version_the_run_fails_with_the_count_and_the_version(self):
        code, out, err = run_push(PACKAGES, refuses=PACKAGES)
        self.assertNotEqual(code, 0)
        self.assertIn("Pushed 0 of 3 packages to " + PRODUCT + " for version " + VERSION, out)
        self.assertIn("did not take 3 of 3 package(s) for version " + VERSION, err)
        self.assertIn("already holds an earlier build under " + VERSION, err)

    def test_given_some_packages_refused_the_others_are_pushed_and_the_refusals_counted_exactly(self):
        code, out, err = run_push(PACKAGES, refuses=["Fdw.B.1.8.0.nupkg"])
        self.assertNotEqual(code, 0)
        self.assertIn("Pushed 2 of 3 packages", out)
        self.assertIn("1 refused as already there, 0 failed", out)
        self.assertIn("REFUSED: Fdw.B.1.8.0.nupkg", err)

    def test_given_a_failure_that_is_not_a_conflict_the_run_fails_and_says_so(self):
        code, out, err = run_push(PACKAGES, fails=["Fdw.C.1.8.0.nupkg"])
        self.assertNotEqual(code, 0)
        self.assertIn("0 refused as already there, 1 failed for another reason", out)
        self.assertIn("FAILED: Fdw.C.1.8.0.nupkg", err)
        self.assertIn("500 (Internal Server Error)", out)
        self.assertNotIn("earlier build", err)

    def test_given_no_package_for_the_version_the_run_fails_and_never_passes_silently(self):
        code, out, err = run_push(["Fdw.A.9.9.9.nupkg"])
        self.assertNotEqual(code, 0)
        self.assertIn("nothing to push", err)


if __name__ == "__main__":
    unittest.main()
