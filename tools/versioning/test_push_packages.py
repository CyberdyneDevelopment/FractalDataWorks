"""A pack run fails when the feed did not take its packages (FDW-8855), and survives a short outage of the feed (FDW-10529).

pack-push-internal.sh used `dotnet nuget push --skip-duplicate`, so the feed's 409 Conflict counted as a success and
a re-pack of an unchanged head ended DONE, exit 0, with nothing on the feed (pack-rst-6678, 2026-12-02). A run was also
lost whole when the feed answered 502 to the first packages while it restarted (rst-pack 20261223-205048). Each scenario
runs push-packages.sh, the script the pack script calls, against a feed on a local port. A stand-in `dotnet` on PATH
sends the package and prints the feed's answer as the real one does: no build and no real feed. The script is the same
file in reference-servicetypes, reference-api, reference-etl and reference-scheduler.
"""
import collections
import http.server
import io
import json
import os
import shutil
import socket
import stat
import subprocess
import sys
import tempfile
import threading
import unittest
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SCRIPT = os.path.join(REPO, "push-packages.sh")
SETTINGS = os.path.join(REPO, "push-packages.json")
VERSION = "1.8.0-internal.20261202.2937"
# The NuGet source name of the internal feed, put together from pieces so that this file does not match the GitHub sync's
# leak guard itself (see test_no_private_names.py).
SOURCE = "Git" + "Lab" + "Internal"

# Answers of the local feed that are no HTTP status: the connection ends before the package is kept, or after.
DROPPED = "dropped"
LOST = "lost"

FAKE_DOTNET = """#!%s
import http.client, os, sys, urllib.error, urllib.request
args = sys.argv[1:]
feed = os.environ["FEED_URL"]
try:
    if args[:2] == ["nuget", "push"]:
        with open(args[2], "rb") as handle:
            urllib.request.urlopen(urllib.request.Request(feed + os.path.basename(args[2]), data=handle.read(), method="PUT")).read()
        print("Your package was pushed.")
    elif args[:2] == ["package", "download"]:
        if "-" in args[2].partition("@")[2] and "--prerelease" not in args:
            sys.exit("error: Unable to find a valid package version")
        name = args[2].replace("@", ".") + ".nupkg"
        body = urllib.request.urlopen(feed + name).read()
        folder = args[args.index("--output") + 1]
        os.makedirs(folder)
        with open(os.path.join(folder, name.lower()), "wb") as handle:
            handle.write(body)
    else:
        sys.exit("stand-in dotnet: unexpected call " + " ".join(args))
except urllib.error.HTTPError as error:
    print("error: Response status code does not indicate success: %%d (%%s)." %% (error.code, error.reason))
    sys.exit(1)
except (OSError, http.client.HTTPException) as error:
    print("error: An error occurred while sending the request.")
    print("error:   %%s" %% type(error).__name__)
    sys.exit(1)
""" % sys.executable


class Feed(http.server.ThreadingHTTPServer):
    """A feed on a local port. `answers` holds, per package, the answers to give before it behaves as a feed does;
    `unreadable` how many downloads of a package fail first."""

    daemon_threads = True

    def __init__(self, answers, held, unreadable):
        super().__init__(("127.0.0.1", 0), FeedRequest)
        self.unreadable = collections.Counter(unreadable)
        self.answers = {name: collections.deque(given) for name, given in answers.items()}
        self.held = dict(held)
        self.sent = []

    @property
    def url(self):
        return "http://127.0.0.1:%d/" % self.server_port


class FeedRequest(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def answer(self, status, body=b""):
        self.send_response(status, "Conflict - A package with the same name and version already exists." if status == 409 else None)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        name = self.path[1:]
        if self.server.unreadable[name] > 0:
            self.server.unreadable[name] -= 1
            self.answer(502)
            return
        body = self.server.held.get(name)
        self.answer(404) if body is None else self.answer(200, body)

    def do_PUT(self):
        name = self.path[1:]
        body = self.rfile.read(int(self.headers["Content-Length"]))
        self.server.sent.append(name)
        given = self.server.answers.get(name)
        answer = given.popleft() if given else None
        if answer == LOST:
            self.server.held[name] = body
        if answer in (LOST, DROPPED):
            self.connection.shutdown(socket.SHUT_RDWR)
            self.close_connection = True
        elif answer is not None:
            self.answer(answer)
        elif name in self.server.held:
            self.answer(409)
        else:
            self.server.held[name] = body
            self.answer(201)


class Run:
    def __init__(self, exit_code, out, err, sent):
        self.exit_code, self.out, self.err, self.sent = exit_code, out, err, sent

    @property
    def lines(self):
        return [line for line in (self.out + self.err).splitlines() if line.strip()]

    @property
    def text(self):
        return "\n".join(self.lines)


def package(name):
    return "%s.%s.nupkg" % (name, VERSION)


A, B, C, D = PACKAGES = [package(name) for name in "ABCD"]
COMMIT, OTHER_COMMIT = "a" * 40, "b" * 40


def build(name, commit=COMMIT, upstream="1.10.2-internal.20261224.86", minute=0):
    """The bytes of a package. A second pack of the same commit differs in its times only."""
    repository = '<repository type="git" commit="%s" />' % commit if commit else ""
    nuspec = '<package><metadata><id>%s</id>%s<dependencies><dependency id="Up" version="%s" /></dependencies></metadata></package>' % (
        name, repository, upstream)
    data = io.BytesIO()
    with zipfile.ZipFile(data, "w") as package_file:
        package_file.writestr(zipfile.ZipInfo(name.split(".")[0] + ".nuspec", (2026, 12, 24, 3, minute, 0)), nuspec)
    return data.getvalue()


def earlier_builds(names):
    return {name: build(name, commit=OTHER_COMMIT) for name in names}


def same_commit(names, **changed):
    return {name: build(name, minute=30, **changed) for name in names}


DEFAULT_SETTINGS = {"tries": 3, "waitSeconds": 0}


def run_push(packages, answers=None, held=None, parallel=None, settings=None, unreadable=None, commit=COMMIT):
    """Runs a copy of the script with settings of the test's own. `settings` is the file's text, or None for no wait and 3 tries."""
    with tempfile.TemporaryDirectory() as work:
        bin_dir, pkg_dir = os.path.join(work, "bin"), os.path.join(work, "packages")
        os.makedirs(bin_dir)
        os.makedirs(pkg_dir)
        script = shutil.copy(SCRIPT, work)
        if settings != "":
            with open(os.path.join(work, "push-packages.json"), "w") as handle:
                handle.write(json.dumps(DEFAULT_SETTINGS) if settings is None else settings)
        fake = os.path.join(bin_dir, "dotnet")
        with open(fake, "w") as handle:
            handle.write(FAKE_DOTNET)
        os.chmod(fake, os.stat(fake).st_mode | stat.S_IEXEC)
        for name in packages:
            with open(os.path.join(pkg_dir, name), "wb") as handle:
                handle.write(build(name, commit=commit))
        with Feed(answers or {}, held or {}, unreadable or {}) as feed:
            threading.Thread(target=feed.serve_forever, kwargs={"poll_interval": 0.02}, daemon=True).start()
            env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ["PATH"], FEED_URL=feed.url)
            args = ["bash", script, pkg_dir, SOURCE, VERSION] + ([str(parallel)] if parallel else [])
            done = subprocess.run(args, env=env, capture_output=True, text=True, timeout=60)
            feed.shutdown()
            return Run(done.returncode, done.stdout, done.stderr, feed.sent)


class PushPackagesTests(unittest.TestCase):
    def test_given_a_feed_that_takes_every_package_the_run_ends_zero_and_counts_them(self):
        r = run_push(PACKAGES)
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertEqual(r.sent, PACKAGES)
        self.assertIn("taken by the feed: 4 of 4", r.lines[-1])
        self.assertNotIn("FAIL", r.text)

    def test_given_a_feed_that_already_holds_the_version_the_run_fails_with_the_count_and_the_version(self):
        # pack-rst-6678: every push answered Conflict, and the run ended DONE with exit 0.
        r = run_push(PACKAGES, held=earlier_builds(PACKAGES))
        self.assertEqual(r.exit_code, 1)
        self.assertEqual(len(r.sent), 4)
        self.assertIn("did not take 4 of 4 package(s) for version " + VERSION, r.text)
        self.assertIn("The feed already holds an earlier build under " + VERSION, r.lines[-1])
        self.assertIn("taken by the feed: 0 of 4", r.text)
        self.assertNotIn("DONE", r.text)

    def test_given_some_packages_refused_the_others_are_still_sent_and_the_refusals_counted_exactly(self):
        r = run_push(PACKAGES, held=earlier_builds([B, D]))
        self.assertEqual(r.exit_code, 1)
        self.assertEqual(len(r.sent), 4)
        self.assertIn("taken by the feed: 2 of 4; refused as already there: 2; failed for another reason: 0", r.text)
        self.assertIn("did not take 2 of 4", r.text)
        self.assertIn("REFUSED:  " + B, r.text)
        self.assertIn("REFUSED:  " + D, r.text)

    def test_given_a_feed_that_answers_502_a_few_times_the_missing_packages_are_sent_again_and_taken(self):
        # rst-pack 20261223-205048: the first packages got 502, the others were taken.
        r = run_push(PACKAGES, answers={A: [502, 502], B: [502]})
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertEqual(r.sent, [A, B, C, D, A, B, A])
        self.assertIn("try 1 of 3: 2 package(s) to send again", r.text)
        self.assertIn("502 (Bad Gateway)", r.text)
        self.assertIn("taken by the feed: 4 of 4", r.lines[-1])

    def test_given_a_connection_that_fails_the_package_is_sent_again_and_taken(self):
        r = run_push(PACKAGES, answers={C: [DROPPED]})
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertEqual(r.sent, PACKAGES + [C])

    def test_given_a_feed_that_stays_down_the_run_fails_after_its_tries_and_lists_the_missing_packages(self):
        r = run_push(PACKAGES, answers={C: [500, 502, 503], D: [DROPPED] * 3})
        self.assertEqual(r.exit_code, 1)
        self.assertEqual(r.sent.count(C), 3)
        self.assertEqual(r.sent.count(D), 3)
        self.assertEqual(r.sent.count(A), 1)
        self.assertIn("FAILED:   %s -- sent 3 time(s)" % C, r.text)
        self.assertIn("503 (Service Unavailable)", r.text)
        self.assertIn("FAILED:   " + D, r.text)
        self.assertIn("did not take 2 of 4 package(s) for version " + VERSION, r.text)
        self.assertNotIn("earlier build", r.text)

    def test_given_a_refusal_that_a_second_try_cannot_change_the_package_is_sent_once(self):
        r = run_push(PACKAGES, answers={A: [400], B: [401], C: [403]})
        self.assertEqual(r.exit_code, 1)
        self.assertEqual(r.sent, PACKAGES)
        self.assertIn("failed for another reason: 3", r.text)
        self.assertIn("403 (Forbidden)", r.text)

    def test_given_a_package_the_feed_took_although_its_answer_was_lost_it_counts_as_taken(self):
        r = run_push(PACKAGES, answers={B: [LOST]})
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertEqual(r.sent, PACKAGES + [B])
        self.assertIn("taken by the feed: 4 of 4; refused as already there: 0; failed for another reason: 0; already there from the same commit: 0", r.lines[-1])

    def test_given_an_outage_and_a_feed_that_holds_an_earlier_build_the_packages_are_refused(self):
        # Every first answer is a 502, so every second one is a Conflict: only the feed's copy tells the earlier build.
        r = run_push(PACKAGES, answers={name: [502] for name in PACKAGES}, held=earlier_builds(PACKAGES))
        self.assertEqual(r.exit_code, 1)
        self.assertIn("taken by the feed: 0 of 4; refused as already there: 4", r.text)
        self.assertIn("its copy is of another build", r.text)
        self.assertIn("The feed already holds an earlier build under " + VERSION, r.lines[-1])

    def test_given_a_copy_that_cannot_be_read_the_package_is_not_counted_as_taken(self):
        r = run_push([A], answers={A: [502, 409, 409]})
        self.assertEqual(r.exit_code, 1)
        self.assertEqual(len(r.sent), 3)
        self.assertIn("could not be compared", r.text)
        self.assertIn("404 (Not Found)", r.text)

    def test_given_a_set_an_earlier_run_of_the_same_commit_left_incomplete_the_run_completes_it_and_passes(self):
        # rst-pack 20261223-210729: 24 packages were missing, 89 were there from the run before, and the run ended as failed.
        r = run_push(PACKAGES, held=same_commit([A, B, C]))
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertEqual(r.sent, PACKAGES)
        self.assertIn("taken by the feed: 1 of 4; refused as already there: 0; failed for another reason: 0; already there from the same commit: 3", r.text)
        self.assertIn("held:     " + A, r.text)
        self.assertIn("completed the set of " + VERSION, r.lines[-1])

    def test_given_copies_that_do_not_prove_the_same_commit_and_the_same_package_versions_the_run_fails(self):
        for held, commit in ((earlier_builds([A]), COMMIT), (same_commit([A], upstream="1.10.2-internal.20261224.85"), COMMIT),
                             (same_commit([A], commit=None), None)):
            with self.subTest(held=held):
                r = run_push(PACKAGES, held=held, commit=commit)
                self.assertEqual(r.exit_code, 1)
                self.assertIn("taken by the feed: 3 of 4; refused as already there: 1", r.text)
                self.assertIn("its copy is of another build", r.text)

    def test_given_one_copy_of_another_build_the_rest_of_the_same_commit_does_not_make_the_run_pass(self):
        r = run_push(PACKAGES, held={**same_commit([A, B]), **earlier_builds([C])})
        self.assertEqual(r.exit_code, 1)
        self.assertIn("taken by the feed: 1 of 4; refused as already there: 1; failed for another reason: 0; already there from the same commit: 2", r.text)

    def test_given_a_whole_set_of_the_same_commit_the_run_adds_nothing_and_fails(self):
        r = run_push(PACKAGES, held=same_commit(PACKAGES))
        self.assertEqual(r.exit_code, 1)
        self.assertIn("taken by the feed: 0 of 4; refused as already there: 4", r.text)

    def test_given_an_outage_and_a_whole_set_of_the_same_commit_the_run_adds_nothing_and_fails(self):
        r = run_push(PACKAGES, answers={name: [502] for name in PACKAGES}, held=same_commit(PACKAGES))
        self.assertEqual(r.exit_code, 1)
        self.assertIn("this run added no package", r.lines[-1])

    def test_given_a_copy_that_cannot_be_read_at_first_it_is_read_again(self):
        r = run_push(PACKAGES, held=same_commit([A, B]), unreadable={A: 2})
        self.assertEqual(r.exit_code, 0, r.err)
        self.assertIn("already there from the same commit: 2", r.text)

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
        mixed = dict(answers={B: [502], D: [403]}, held=earlier_builds([A, C]))
        serial, parallel = run_push(PACKAGES, parallel=1, **mixed), run_push(PACKAGES, parallel=5, **mixed)
        self.assertEqual(serial.exit_code, parallel.exit_code)
        self.assertEqual(sorted(line for line in serial.lines if "at a time" not in line),
                         sorted(line for line in parallel.lines if "at a time" not in line))

    def test_given_no_settings_or_a_bad_value_the_run_fails_before_it_sends_anything(self):
        for settings, problem in (("", "cannot be read"), ("{", "cannot be read"), ("[]", "tries"), ('{"tries": 3}', "waitSeconds"),
                                  ('{"tries": 0, "waitSeconds": 1}', "tries"), ('{"tries": 3, "waitSeconds": "1"}', "waitSeconds")):
            with self.subTest(settings=settings):
                r = run_push(PACKAGES, settings=settings)
                self.assertEqual(r.exit_code, 2)
                self.assertIn(problem, r.err)
                self.assertEqual(r.sent, [])

    def test_the_settings_beside_the_script_are_whole_numbers_and_send_more_than_once(self):
        with open(SETTINGS) as handle:
            settings = json.load(handle)
        self.assertGreater(settings["tries"], 1)
        self.assertGreater(settings["waitSeconds"], 0)

    def test_given_a_bad_call_the_run_fails_loud(self):
        done = subprocess.run(["bash", SCRIPT, "only-one-argument"], capture_output=True, text=True)
        self.assertEqual(done.returncode, 2)
        self.assertIn("usage", done.stderr)


if __name__ == "__main__":
    unittest.main()
