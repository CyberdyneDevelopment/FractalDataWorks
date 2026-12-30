# Cucumber Messages fixtures (TC-1559, moved from TechCom with the reader in FDW-9685)

Fixtures for the test result reader's tests (`AResultFileIsReadIntoEachScenariosOutcomeTests`) and the place key's
(`AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests`), and for nothing else. They are never reported to a store, never run, and never
count toward an item's results.

| File | Where it comes from | What it holds |
|---|---|---|
| `not-ours-all-statuses.ndjson` | Cucumber's compatibility kit, `devkit/samples/all-statuses` (https://github.com/cucumber/compatibility-kit, MIT License, Copyright (c) Cucumber Ltd and contributors), taken 2026-11-16 | 6 scenarios, one of each outcome: passed, failed, pending, skipped, undefined, ambiguous. No tags. |
| `not-ours-hooks-conditional.ndjson` | the same kit, `devkit/samples/hooks-conditional` | 3 scenarios: a failing before hook, a failing after hook after a passing step, and passing hooks. Tags with their `@`. |
| `reqnroll-all-skipped-r179.ndjson` | FDW-6365's data option route scenarios, Reqnroll 3.3.4, build-agent run r179 (FDW internal dc2cc50ad6), 2026-11-19 | An ALL-SKIPPED run: 35 scenarios, no host named, so every one skipped by its before hook. It proves the reader reads Reqnroll's form, and nothing about any route. |
| `reqnroll-passed-r282.ndjson` | FDW-7454's data option scenarios (Fdw.Data.Options.Tests), Reqnroll 3.3.4, build-agent run r282 (FDW internal 66726c3e22, Release, in process, no host), 2026-11-23, handed over by TDD-development (TC-1815) | The first real run with outcomes: 55 scenarios in 4 feature files, ALL PASSED, no hooks, 168 steps. 27 are Outline rows: five Outlines share one name across their rows. Tags: @FDW-7454 (55), @FDW-6340 (35), @P1 and @CoreFramework (55, item keys of nothing). |
| `reqnroll-failed-undefined-r285-scratch.ndjson` | The same project made to fail on purpose by TDD-development: build-agent run r285 on scratch commit 0e90061e78 (FDW internal 66726c3e22 plus two feature-file edits, a branch never merged), 2026-11-23 (TC-1819). NEVER reported: its commit is on no branch a release takes | 56 scenarios: 54 PASSED, 1 FAILED ("Include puts the value in the list", a Shouldly message, the step after it SKIPPED), 1 UNDEFINED ("A step nobody has written", its last step has no definition). 172 steps, no hooks. dotnet test counts both as failed. |
