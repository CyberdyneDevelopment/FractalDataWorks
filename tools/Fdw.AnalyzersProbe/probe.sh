#!/usr/bin/env bash
# FDW-9054: proves the Fdw.Analyzers PACKAGE reaches a consumer. Usage: probe.sh <Fdw.Analyzers version>   (no default; the pack's version)
#
# The probe project plays a consumer outside FDW: it adds the package from the feeds the user's NuGet config names and states
# FDW_RequireFailureLogger=true, as a project does when its sweep is merged.
#   1. the package's build props make FDW_RequireFailureLogger visible to the analyzer (a CompilerVisibleProperty item the project holds);
#   2. the build FAILS and reports FDW083 on the planted failure (a code-based Failure with no logger), which the rule reports only when
#      the analyzer is there and the property reached it;
#   3. the same project with the property stated false builds CLEAN, so the failure of step 2 is the planted violation under the stated
#      property and nothing else, and nothing is on by default.
# One line per step; the first miss ends the run, non-zero. It copies the project to a scratch folder and restores into a scratch package
# folder, so no obj/bin lands in the repo and an older copy of the same version in the user's cache cannot stand in for the feed's.
set -euo pipefail

version="${1:-}"
if [[ -z "$version" ]]; then
  echo "probe: no Fdw.Analyzers version stated. Usage: probe.sh <version>, for example probe.sh 1.8.1-internal.20261206.7126. None is assumed." >&2
  exit 2
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/probe"
cp -r "$here"/. "$work/probe/"
rm -rf "$work/probe/bin" "$work/probe/obj"
project="$work/probe/Fdw.AnalyzersProbe.csproj"
args=("-p:FdwAnalyzersVersion=$version" "-p:RestorePackagesPath=$work/packages" -nologo)

miss() { echo "probe: FAIL, $1" >&2; exit 1; }

echo "probe: restoring Fdw.Analyzers $version from the feeds"
dotnet restore "$project" "${args[@]}" >"$work/restore.log" 2>&1 || { tail -20 "$work/restore.log" >&2; miss "the package $version did not restore"; }

items="$(dotnet msbuild "$project" -getItem:CompilerVisibleProperty "${args[@]}" 2>&1)" || { echo "$items" >&2; miss "the project's items could not be read"; }
grep -q "FDW_RequireFailureLogger" <<<"$items" || miss "step 1: FDW_RequireFailureLogger is not a CompilerVisibleProperty of the consumer, so the package's build props did not reach it"
echo "probe: step 1 ok, the consumer holds CompilerVisibleProperty FDW_RequireFailureLogger"

if built="$(dotnet build "$project" --no-restore "${args[@]}" 2>&1)"; then
  miss "step 2: the build with the planted failure PASSED, so FDW083 is not running in the consumer"
fi
grep -q "FDW083" <<<"$built" || { echo "$built" | tail -20 >&2; miss "step 2: the build with the planted failure failed, but not on FDW083"; }
echo "probe: step 2 ok, the build with the planted failure fails with FDW083"

if ! clean="$(dotnet build "$project" --no-restore -p:FDW_RequireFailureLogger=false "${args[@]}" 2>&1)"; then
  echo "$clean" | tail -20 >&2
  miss "step 3: the same project with the property stated false did not build clean"
fi
echo "probe: step 3 ok, with the property stated false the project builds clean"
echo "probe: OK, Fdw.Analyzers $version reaches a consumer"
