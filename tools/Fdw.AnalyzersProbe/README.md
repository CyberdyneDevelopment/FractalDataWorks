# Fdw.AnalyzersProbe

The consumer proof of the `Fdw.Analyzers` package (FDW-9054), run by the build owner after the pack that holds a release's head, not a job and not in
the solution: `public/tools/Fdw.AnalyzersProbe/probe.sh <the pack's Fdw.Analyzers version>`.

It plays a project outside FDW that adds the package and states `FDW_RequireFailureLogger=true`, with its own empty `Directory.Build.props`, `.targets` and
`Directory.Packages.props` so FDW's own analyzer reference cannot stand in for the package. Three steps, one line each, and the first miss ends the run non-zero:

1. the consumer holds `CompilerVisibleProperty FDW_RequireFailureLogger`, so the package's `build/*.props` reached it;
2. the build FAILS and reports FDW083 on the planted code-based failure with no logger under `Planted/` (the rule reads the property, so this proves the
   analyzer is there and the property reached it);
3. the same project built with `-p:FDW_RequireFailureLogger=false` is CLEAN, so step 2 failed on the planted violation under the stated property and
   nothing else, and nothing is on by default.

The planted failure calls a stand-in `Fdw.Results.GenericResult.Failure(IResultCode)` declared in `Planted/GenericResult.cs` and `Planted/IResultCode.cs`: FDW083 judges the call by the
names, so the probe needs no second package at a second version.

No version is assumed: the script and the project both refuse a run that does not state one. `public/tools/versioning/test_analyzers_probe.py` tests the
script against a fake `dotnet`, with no network.
