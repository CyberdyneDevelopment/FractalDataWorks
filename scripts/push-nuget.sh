#!/usr/bin/env bash
# Pushes every package in ARTIFACTS_DIR to nuget.org one at a time, and when nuget.org refuses a
# push on its quota (403 Quota Exceeded) waits and retries the same package instead of failing
# the job half-pushed. A push that got no answer (the connection dropped or timed out: the reply
# holds no HTTP status, FDW-10243) or a server error (5xx, 408, 429, FDW-10551) is sent again too.
# Any other status is a refusal and stops the run at once.
#
# Called by .github/workflows/publish-nuget.yml, once per sign-in round. The key NuGet/login
# issues lasts about an hour, so a long wait cannot be spent inside one round: this script stops
# a round when the key is KEY_MAX_AGE_SECONDS old, writes complete=false, and the workflow signs
# in again and calls it again. What is already pushed is remembered in STATE_DIR, so the next
# round carries on at the package that was waiting.
#
# EVERY value comes from the environment (the workflow declares the defaults once); this script
# holds none. A missing or non-numeric value fails the run and names the variable.
#
#   ARTIFACTS_DIR                  directory holding the *.nupkg files
#   NUGET_SOURCE                   the push source URL
#   NUGET_API_KEY                  the key from NuGet/login (never printed)
#   STATE_DIR                      directory that survives between rounds
#   QUOTA_MAX_WAITS                waits allowed per package before the run fails
#   QUOTA_WAIT_SECONDS             wait when nuget.org states no retry-after
#   QUOTA_BACKOFF_FACTOR           that wait is multiplied by this for each further refusal
#   QUOTA_RETRY_AFTER_MARGIN_SECONDS  added to a retry-after nuget.org states
#   NO_ANSWER_ATTEMPTS             pushes allowed per package that get no answer or a server error before the run fails
#   NO_ANSWER_WAIT_SECONDS         wait before such a package is pushed again
#   KEY_MAX_AGE_SECONDS            age at which a round stops so the workflow signs in again
#   JOB_START_EPOCH                when the job started (epoch seconds)
#   JOB_TIMEOUT_MINUTES            the job's timeout-minutes
#   GITHUB_OUTPUT                  GitHub's step output file (complete=true|false)
#
# Exit 0: the round ended; complete=true means every package is on nuget.org, complete=false
# means the key is old and the workflow must sign in again. Exit 1: the run failed, and the
# message says which package and why.
set -uo pipefail

fail() {
  echo "::error::push-nuget: $*"
  exit 1
}

require_text() {
  local name="$1"
  [ -n "${!name:-}" ] || fail "environment variable $name is not set."
}

require_integer() {
  local name="$1"
  require_text "$name"
  [[ "${!name}" =~ ^[0-9]+$ ]] || fail "$name is '${!name}' but must be a whole number."
}

require_number() {
  local name="$1"
  require_text "$name"
  [[ "${!name}" =~ ^[0-9]+([.][0-9]+)?$ ]] || fail "$name is '${!name}' but must be a number."
}

for name in ARTIFACTS_DIR NUGET_SOURCE NUGET_API_KEY STATE_DIR GITHUB_OUTPUT; do
  require_text "$name"
done
for name in QUOTA_MAX_WAITS QUOTA_WAIT_SECONDS QUOTA_RETRY_AFTER_MARGIN_SECONDS \
            NO_ANSWER_ATTEMPTS NO_ANSWER_WAIT_SECONDS KEY_MAX_AGE_SECONDS JOB_START_EPOCH JOB_TIMEOUT_MINUTES; do
  require_integer "$name"
done
require_number QUOTA_BACKOFF_FACTOR
[ "$NO_ANSWER_ATTEMPTS" -ge 1 ] || fail "NO_ANSWER_ATTEMPTS is $NO_ANSWER_ATTEMPTS but must be 1 or more."

[ -d "$ARTIFACTS_DIR" ] || fail "ARTIFACTS_DIR '$ARTIFACTS_DIR' is not a directory."
mkdir -p "$STATE_DIR" || fail "cannot create STATE_DIR '$STATE_DIR'."

DONE_FILE="$STATE_DIR/pushed.txt"
WAIT_FILE="$STATE_DIR/waits.txt"   # "<package file> <waits spent so far>"
NO_ANSWER_FILE="$STATE_DIR/no-answers.txt"   # "<package file> <pushes that got no answer or a server error>"
touch "$DONE_FILE" "$WAIT_FILE" "$NO_ANSWER_FILE"

ROUND_START=$(date +%s)
JOB_DEADLINE=$((JOB_START_EPOCH + JOB_TIMEOUT_MINUTES * 60))

mapfile -t PACKAGES < <(find "$ARTIFACTS_DIR" -maxdepth 1 -name '*.nupkg' -printf '%f\n' | sort)
[ "${#PACKAGES[@]}" -gt 0 ] || fail "no *.nupkg file in '$ARTIFACTS_DIR'; nothing was packed."

# The count a state file holds for a package; a package it does not list has none yet.
count_of() {
  awk -v p="$2" '$1 == p { print $2; found = 1 } END { if (!found) print 0 }' "$1"
}

record_count() {
  local tmp="$1.tmp"
  awk -v p="$2" -v n="$3" '$1 == p { next } { print } END { print p " " n }' "$1" > "$tmp" \
    && mv "$tmp" "$1"
}

# Stops the run when a wait would pass the job's timeout: <package> <why it waits> <seconds>.
require_time_for() {
  if [ $(($(date +%s) + $3)) -ge "$JOB_DEADLINE" ]; then
    fail "pushing $1 $2 and the wait of ${3}s would pass the job's ${JOB_TIMEOUT_MINUTES}-minute timeout. Rerun the workflow; $(grep -c . "$DONE_FILE") package(s) are already pushed and are skipped."
  fi
}

key_is_old() {
  [ $(($(date +%s) - ROUND_START)) -ge "$KEY_MAX_AGE_SECONDS" ]
}

pending=0
for package in "${PACKAGES[@]}"; do
  grep -q -F -x -e "$package" "$DONE_FILE" || pending=$((pending + 1))
done
echo "push-nuget: ${#PACKAGES[@]} package(s), $pending still to push."

for package in "${PACKAGES[@]}"; do
  grep -q -F -x -e "$package" "$DONE_FILE" && continue

  while true; do
    if key_is_old; then
      echo "push-nuget: the sign-in key is at least ${KEY_MAX_AGE_SECONDS}s old; ending this round so the workflow signs in again before '$package'."
      echo "complete=false" >> "$GITHUB_OUTPUT"
      exit 0
    fi

    echo "push-nuget: pushing $package"
    output=$(dotnet nuget push "$ARTIFACTS_DIR/$package" \
      --source "$NUGET_SOURCE" \
      --api-key "$NUGET_API_KEY" \
      --skip-duplicate 2>&1)
    code=$?
    echo "$output"

    if [ "$code" -eq 0 ]; then
      echo "$package" >> "$DONE_FILE"
      break
    fi

    status=$(grep -o -i -E 'status code[^:]*: *[0-9]{3}' <<< "$output" | tail -n 1 | grep -o -E '[0-9]{3}$')
    case "$status" in
      '') problem="no answer" ;;
      408|429|5??) problem="a server error (HTTP $status)" ;;
      *) problem="" ;;
    esac
    if [ -n "$problem" ]; then
      unanswered=$(($(count_of "$NO_ANSWER_FILE" "$package") + 1))
      record_count "$NO_ANSWER_FILE" "$package" "$unanswered"
      if [ "$unanswered" -ge "$NO_ANSWER_ATTEMPTS" ]; then
        fail "pushing $package failed $unanswered time(s) with no answer or a server error, the last with $problem from nuget.org (exit code $code); NO_ANSWER_ATTEMPTS is $NO_ANSWER_ATTEMPTS and the last output is printed above. Packages already pushed stay on nuget.org and a rerun skips them."
      fi
      require_time_for "$package" "got $problem" "$NO_ANSWER_WAIT_SECONDS"
      echo "push-nuget: $problem from nuget.org for $package (exit code $code); try $unanswered of $NO_ANSWER_ATTEMPTS, again in ${NO_ANSWER_WAIT_SECONDS}s."
      sleep "$NO_ANSWER_WAIT_SECONDS"
      continue
    fi

    if ! grep -q -i -F "Quota Exceeded" <<< "$output"; then
      fail "pushing $package failed and it was not a quota refusal (exit code $code); nuget.org's reply is printed above. Packages already pushed stay on nuget.org and a rerun skips them."
    fi

    spent=$(count_of "$WAIT_FILE" "$package")
    if [ "$spent" -ge "$QUOTA_MAX_WAITS" ]; then
      fail "pushing $package was refused for quota $((spent + 1)) times; QUOTA_MAX_WAITS is $QUOTA_MAX_WAITS and all of them are spent. Rerun once the quota has cleared, or raise NUGET_QUOTA_MAX_WAITS."
    fi

    stated=$(grep -o -i -E 'retry[ -]after:? *[0-9]+' <<< "$output" | grep -o -E '[0-9]+' | head -n 1)
    if [ -n "$stated" ]; then
      wait_seconds=$((stated + QUOTA_RETRY_AFTER_MARGIN_SECONDS))
      source_of_wait="the retry-after nuget.org stated ($stated s plus $QUOTA_RETRY_AFTER_MARGIN_SECONDS s margin)"
    else
      wait_seconds=$(awk -v base="$QUOTA_WAIT_SECONDS" -v f="$QUOTA_BACKOFF_FACTOR" -v n="$spent" \
        'BEGIN { w = base; for (i = 0; i < n; i++) w *= f; printf "%d", w }')
      source_of_wait="QUOTA_WAIT_SECONDS $QUOTA_WAIT_SECONDS grown by factor $QUOTA_BACKOFF_FACTOR for $spent earlier refusal(s), because nuget.org stated no retry-after"
    fi

    require_time_for "$package" "was refused for quota" "$wait_seconds"

    record_count "$WAIT_FILE" "$package" $((spent + 1))
    echo "push-nuget: quota refused $package; wait $((spent + 1)) of $QUOTA_MAX_WAITS, sleeping ${wait_seconds}s ($source_of_wait)."
    sleep "$wait_seconds"
  done
done

echo "push-nuget: all ${#PACKAGES[@]} package(s) are on nuget.org."
echo "complete=true" >> "$GITHUB_OUTPUT"
