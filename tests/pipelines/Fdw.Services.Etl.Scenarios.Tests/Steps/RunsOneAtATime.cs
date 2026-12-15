using Xunit;

// The scenarios change one server setting that the whole host reads (InMemoryJoinIgnoresCase), and Reqnroll makes a test class per feature, which
// xUnit runs in parallel: run 6 on dev started a file join and a merge join in the same second, each under the other's value (FDW-8053). So the
// project runs one test at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
