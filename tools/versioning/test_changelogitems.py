import json
import os
import subprocess
import tempfile
import unittest

import changelogitems

PREFIXES = ["FDW", "RUI"]


def git(directory, *args):
    subprocess.run(["git", "-C", directory, *args], check=True, capture_output=True, text=True,
                   env=dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t"))
    return subprocess.run(["git", "-C", directory, "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()


class ReleasesTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.mkdtemp()
        git(self.directory, "init", "-q", "-b", "internal")
        self.has_main = False

    def commit(self, message):
        return git(self.directory, "commit", "-q", "--allow-empty", "-m", message)

    def release_main(self, subject):
        git(self.directory, "checkout", "-q", "main") if self.has_main else git(self.directory, "checkout", "-q", "-b", "main")
        self.has_main = True
        git(self.directory, "commit", "-q", "--allow-empty", "-m", subject)
        git(self.directory, "checkout", "-q", "internal")

    def test_given_release_commits_naming_their_heads_each_release_carries_the_items_since_the_previous_head(self):
        a = self.commit("FDW-1: start")
        self.release_main("1.7.0: release of databases (internal %s)" % a[:10])
        self.commit("FDW-8427: a thing")
        b = self.commit("FDW-8433 and RUI-5: another\n\nbody names FDW-8463")
        self.release_main("databases 1.8.0: release commit for main (source of the frozen head %s, version 1.8.0)" % b[:10])
        found, skipped = changelogitems.read_releases(self.directory, "databases", "main", "internal", PREFIXES)
        self.assertEqual({"1.8.0": {"databases": ["FDW-8427", "FDW-8433", "FDW-8463", "RUI-5"]}}, found)
        self.assertEqual([], skipped)

    def test_given_a_release_commit_with_no_source_head_it_is_left_out_and_named(self):
        a = self.commit("FDW-1: start")
        self.release_main("databases 1.5.6: release commit for main (pins FDW 1.5.6)")
        self.release_main("1.7.0: release of databases (internal %s)" % a[:10])
        found, skipped = changelogitems.read_releases(self.directory, "databases", "main", "internal", PREFIXES)
        self.assertEqual({}, found)
        self.assertEqual(["1.5.6"], skipped)

    def test_given_a_head_that_is_not_on_internal_it_is_refused(self):
        self.commit("FDW-1: start")
        self.release_main("1.7.0: release of databases (internal deadbeef00)")
        with self.assertRaises(changelogitems.ItemsError):
            changelogitems.read_releases(self.directory, "databases", "main", "internal", PREFIXES)


if __name__ == "__main__":
    unittest.main()
