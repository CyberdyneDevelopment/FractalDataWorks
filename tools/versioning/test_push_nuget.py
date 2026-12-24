"""A publish to nuget.org goes on after a push that got no answer or a server error, and stops on a refusal (FDW-10243, FDW-10551).

Each scenario runs scripts/push-nuget.sh against a fake `dotnet` on PATH, which gives each push the next answer of a
list: no network, no build, nothing is pushed.
"""
import os
import re
import stat
import subprocess
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
PUBLIC = os.path.abspath(os.path.join(HERE, "..", ".."))
SCRIPT = os.path.join(PUBLIC, "scripts", "push-nuget.sh")
WORKFLOW = os.path.join(PUBLIC, ".github", "workflows", "publish-nuget.yml")

# Each line of ANSWERS is one push's answer, in order; once they are spent every push is taken.
FAKE_DOTNET = """#!/usr/bin/env bash
if [ "$1" != "nuget" ] || [ "$2" != "push" ]; then echo "fake dotnet: unexpected call $*" >&2; exit 99; fi
basename "$3" >> "$PUSH_LOG"
answer="$(sed -n "$(grep -c . "$PUSH_LOG")p" "$ANSWERS")"
if [ -z "$answer" ]; then echo "Your package was pushed."; exit 0; fi
echo "$answer"
exit 1
"""

DROPPED = "error: The response ended prematurely."
TIMED_OUT = "error: The HTTP request to 'PUT https://www.nuget.org/api/v2/package/' has timed out after 300000ms."
QUOTA = "error: Response status code does not indicate success: 403 (Quota Exceeded)."
BAD_KEY = "error: Response status code does not indicate success: 401 (Unauthorized)."
FORBIDDEN = "error: Response status code does not indicate success: 403 (Forbidden)."
BAD_REQUEST = "error: Response status code does not indicate success: 400 (Bad Request)."
SERVER_ERRORS = {code: f"error: Response status code does not indicate success: {code} ({reason})." for code, reason in (
    (408, "Request Timeout"), (429, "Too Many Requests"), (500, "Internal Server Error"), (502, "Bad Gateway"), (503, "Service Unavailable"))}


class Publish:
    """One publish job: its rounds share the state directory, as the workflow's do."""

    def __init__(self, test, answers, packages=("A.1.0.0.nupkg", "B.1.0.0.nupkg"), **settings):
        tmp = tempfile.TemporaryDirectory()
        test.addCleanup(tmp.cleanup)
        self.work = tmp.name
        for name in ("bin", "packages"):
            os.makedirs(self.path(name))
        for name in packages:
            self.write(os.path.join("packages", name), "x")
        self.write(os.path.join("bin", "dotnet"), FAKE_DOTNET)
        os.chmod(self.path("bin", "dotnet"), stat.S_IRWXU)
        self.write("answers", "".join(answer + "\n" for answer in answers))
        self.env = dict(
            os.environ, PATH=self.path("bin") + os.pathsep + os.environ["PATH"], PUSH_LOG=self.path("pushes"), ANSWERS=self.path("answers"),
            ARTIFACTS_DIR=self.path("packages"), NUGET_SOURCE="http://nowhere.invalid/index.json", NUGET_API_KEY="none",
            STATE_DIR=self.path("state"), GITHUB_OUTPUT=self.path("output"), QUOTA_MAX_WAITS="2", QUOTA_WAIT_SECONDS="0",
            QUOTA_BACKOFF_FACTOR="1", QUOTA_RETRY_AFTER_MARGIN_SECONDS="0", NO_ANSWER_ATTEMPTS="3", NO_ANSWER_WAIT_SECONDS="0",
            KEY_MAX_AGE_SECONDS="3000", JOB_START_EPOCH=str(int(time.time())), JOB_TIMEOUT_MINUTES="60")
        self.env.update(settings)

    def path(self, *parts):
        return os.path.join(self.work, *parts)

    def write(self, name, text):
        with open(self.path(name), "w", encoding="utf-8") as f:
            f.write(text)

    def round(self):
        done = subprocess.run(["bash", SCRIPT], env=self.env, capture_output=True, text=True, timeout=30)
        self.text = done.stdout + done.stderr
        return done.returncode

    def lines(self, name):
        if not os.path.exists(self.path(name)):
            return []
        with open(self.path(name), encoding="utf-8") as f:
            return f.read().split()


class PushNugetTests(unittest.TestCase):
    def test_a_push_that_got_no_answer_is_sent_again_and_the_round_goes_on(self):
        for answer in (DROPPED, TIMED_OUT):
            with self.subTest(answer=answer):
                publish = Publish(self, [answer])
                self.assertEqual(publish.round(), 0, publish.text)
                self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg", "A.1.0.0.nupkg", "B.1.0.0.nupkg"])
                self.assertEqual(publish.lines("output"), ["complete=true"])
                self.assertIn("no answer from nuget.org for A.1.0.0.nupkg", publish.text)

    def test_a_push_that_never_gets_an_answer_stops_with_the_package_and_the_count(self):
        publish = Publish(self, [DROPPED] * 9)
        self.assertEqual(publish.round(), 1)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"] * 3)
        self.assertIn("pushing A.1.0.0.nupkg failed 3 time(s) with no answer or a server error, the last with no answer", publish.text)
        self.assertEqual(publish.lines("output"), [])

    def test_a_push_that_got_a_server_error_is_sent_again_and_the_round_goes_on(self):
        for code, answer in SERVER_ERRORS.items():
            with self.subTest(code=code):
                publish = Publish(self, [answer])
                self.assertEqual(publish.round(), 0, publish.text)
                self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg", "A.1.0.0.nupkg", "B.1.0.0.nupkg"])
                self.assertIn(f"a server error (HTTP {code}) from nuget.org for A.1.0.0.nupkg", publish.text)

    def test_server_errors_and_lost_connections_share_one_count(self):
        publish = Publish(self, [DROPPED, SERVER_ERRORS[502], SERVER_ERRORS[503], ""])
        self.assertEqual(publish.round(), 1)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"] * 3)
        self.assertIn("pushing A.1.0.0.nupkg failed 3 time(s)", publish.text)
        self.assertIn("HTTP 503", publish.text)

    def test_the_tries_are_counted_for_each_package(self):
        publish = Publish(self, [DROPPED, DROPPED, "", DROPPED, DROPPED])
        self.assertEqual(publish.round(), 0, publish.text)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"] * 3 + ["B.1.0.0.nupkg"] * 3)

    def test_a_refusal_is_not_sent_again(self):
        for answer in (BAD_REQUEST, BAD_KEY, FORBIDDEN):
            with self.subTest(answer=answer):
                publish = Publish(self, [answer])
                self.assertEqual(publish.round(), 1)
                self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"])
                self.assertIn("it was not a quota refusal", publish.text)

    def test_a_quota_refusal_waits_and_does_not_count_as_no_answer(self):
        publish = Publish(self, [QUOTA, DROPPED, QUOTA, DROPPED])
        self.assertEqual(publish.round(), 0, publish.text)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"] * 5 + ["B.1.0.0.nupkg"])
        self.assertIn("wait 2 of 2", publish.text)

    def test_the_quota_waits_still_end(self):
        publish = Publish(self, [QUOTA] * 9)
        self.assertEqual(publish.round(), 1)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"] * 3)
        self.assertIn("QUOTA_MAX_WAITS is 2", publish.text)

    def test_a_wait_past_the_jobs_timeout_stops_the_run(self):
        for answer, why in ((DROPPED, "got no answer"), (QUOTA, "was refused for quota")):
            with self.subTest(why=why):
                publish = Publish(self, [answer], NO_ANSWER_WAIT_SECONDS="4000", QUOTA_WAIT_SECONDS="4000")
                self.assertEqual(publish.round(), 1)
                self.assertIn(why + " and the wait of 4000s would pass the job's 60-minute timeout", publish.text)

    def test_the_tries_are_kept_between_rounds(self):
        publish = Publish(self, [DROPPED] * 9)
        os.makedirs(publish.path("state"))
        publish.write(os.path.join("state", "no-answers.txt"), "A.1.0.0.nupkg 2\n")
        self.assertEqual(publish.round(), 1)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg"])

    def test_a_rerun_skips_what_is_already_pushed(self):
        publish = Publish(self, ["", BAD_KEY])
        self.assertEqual(publish.round(), 1)
        self.assertEqual(publish.round(), 0, publish.text)
        self.assertEqual(publish.lines("pushes"), ["A.1.0.0.nupkg", "B.1.0.0.nupkg", "B.1.0.0.nupkg"])

    def test_a_setting_that_is_missing_or_out_of_range_stops_the_run(self):
        for name, value in (("NO_ANSWER_ATTEMPTS", ""), ("NO_ANSWER_ATTEMPTS", "0"), ("NO_ANSWER_WAIT_SECONDS", ""), ("NO_ANSWER_WAIT_SECONDS", "x")):
            with self.subTest(name=name, value=value):
                publish = Publish(self, [], **{name: value})
                self.assertEqual(publish.round(), 1)
                self.assertIn(name, publish.text)
                self.assertEqual(publish.lines("pushes"), [])


class PushRoundsTests(unittest.TestCase):
    def test_every_push_round_of_the_workflow_gives_the_script_each_setting(self):
        with open(WORKFLOW, encoding="utf-8") as f:
            rounds = [step for step in re.split(r"\n      - name: ", f.read()) if "run: bash scripts/push-nuget.sh" in step]
        with open(SCRIPT, encoding="utf-8") as f:
            listed = re.findall(r"^#   ([A-Z_]+)  ", f.read(), re.M)
        self.assertIn("NO_ANSWER_ATTEMPTS", listed)
        self.assertGreater(len(rounds), 0)
        for step in rounds:
            for name in listed:
                if name != "GITHUB_OUTPUT":  # GitHub sets it for every step
                    self.assertIn(f"          {name}: ", step)


if __name__ == "__main__":
    unittest.main()
