using Xunit;

// SQLite in-memory databases and the shared host fixture are cheap to set up;
// serialising keeps the suite deterministic on small CI runners.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
