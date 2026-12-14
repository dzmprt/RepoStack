# RepoStack provider benchmarks

From the repository root, run `bash scripts/benchmark.sh` with Docker and the
.NET 10 runtime installed. Use the same SDK and Aspire setup as the integration
suite. The script starts a fresh TestAll stack, runs a Release console client,
prints the results and leaves the completed report in `bin/benchmark.md` here.
A failed run can leave a partial report with the exception in `bin/benchmark.md.partial`.

## Method

The client uses the integration suite's Book model and registrations. Each
database gets the six existing fixtures and 1,000 identical books with IDs
1001–2000. Both SQL Server adapters use the same table. PostgreSQL uses
separate databases on the same server. EF SQLite uses one open in-memory
connection. Setup, seed data, query construction and warmup are excluded.

Each operation opens a fresh DI scope, resolves the provider, repository and
transaction manager, calls the abstractions directly, checks the result and
disposes the scope. There is one outstanding operation at a time. Each case
warms up for 20 operations, then measures seven batches of 20, rotating which
adapter runs first. Each column reports the median of the seven batch averages.

- **Single** looks up ID 1500. **Count** counts the 1,000 added books.
- **Page 50** orders by ID, skips 100 and returns 50 entities. **Project 50**
  reads the titles for the same page. **Read 1000** materializes all added books.
- **CRUD commit** begins a transaction, inserts one book, updates its year,
  reads it back, deletes it and commits.
- **Add 20 rollback** inserts a prepared batch in a transaction and rolls it
  back. This measures the whole batch including rollback. The final row count
  is checked for each adapter.

Time includes driver and database latency. Managed allocations use
`GC.GetTotalAllocatedBytes(true)` across all client threads, including any
background activity. They measure allocation volume, excluding native buffers,
retained heap size, peak RSS and database server memory. Compare adapters on
the same engine first. SQLite has no network round trip or disk persistence.

## Local measurements

Two runs on 2026-12-14, Apple M1 Pro, .NET 10.0.13, Docker PostgreSQL 18.6,
MongoDB 9.0 replica set and SQL Server 2022 (amd64 image on ARM64).
Each cell shows the two run medians in execution order. These figures describe
this environment and workload. Use repeated local runs for regression checks.

### Elapsed time (µs per operation)

| Case | EF PostgreSQL | PostgreSQL | MongoDB | SQL Server | EF SQL Server | EF SQLite |
|---|---:|---:|---:|---:|---:|---:|
| Single | 1153.8 / 1218.6 | 832.6 / 717.4 | 1045.5 / 1004.4 | 1166.7 / 1144.5 | 1822.2 / 1680.0 | 330.6 / 273.0 |
| Count | 1109.6 / 1023.4 | 739.3 / 712.0 | 1246.7 / 1314.2 | 1271.7 / 1151.9 | 1872.7 / 1703.0 | 281.7 / 221.3 |
| Page 50 | 1774.6 / 1444.4 | 1058.1 / 1061.2 | 1933.4 / 1747.0 | 1899.8 / 1455.8 | 2767.1 / 1969.8 | 503.7 / 351.2 |
| Project 50 | 1260.0 / 1270.9 | 757.6 / 948.5 | 1207.0 / 1476.8 | 1237.7 / 1632.0 | 1836.8 / 1998.3 | 322.1 / 183.8 |
| Read 1000 | 2335.7 / 1996.6 | 1588.3 / 2425.9 | 4560.3 / 4462.2 | 2625.3 / 2408.6 | 2466.3 / 2375.4 | 1639.2 / 1331.1 |
| CRUD commit | 8119.9 / 6999.0 | 4660.3 / 3636.1 | 6775.1 / 5715.8 | 9182.1 / 6817.0 | 12828.5 / 10856.8 | 382.4 / 402.0 |
| Add 20 rollback | 3412.7 / 2812.8 | 1675.7 / 1545.3 | 1519.8 / 1383.6 | 3817.4 / 3079.7 | 5245.6 / 4259.0 | 372.2 / 353.8 |

### Managed allocations (KiB per operation)

| Case | EF PostgreSQL | PostgreSQL | MongoDB | SQL Server | EF SQL Server | EF SQLite |
|---|---:|---:|---:|---:|---:|---:|
| Single | 73.4 / 73.4 | 12.1 / 12.1 | 37.2 / 37.2 | 15.0 / 15.0 | 112.3 / 112.3 | 75.6 / 75.5 |
| Count | 72.9 / 72.9 | 11.4 / 11.4 | 37.0 / 37.0 | 13.1 / 13.0 | 110.0 / 109.9 | 75.0 / 75.0 |
| Page 50 | 102.0 / 102.1 | 31.0 / 30.9 | 66.8 / 66.9 | 32.4 / 32.3 | 145.2 / 145.3 | 102.5 / 102.6 |
| Project 50 | 93.9 / 94.6 | 25.1 / 28.1 | 62.4 / 62.9 | 28.4 / 28.5 | 138.0 / 135.4 | 95.9 / 93.1 |
| Read 1000 | 476.3 / 475.6 | 324.1 / 323.9 | 409.2 / 409.3 | 405.7 / 405.8 | 595.4 / 594.6 | 508.8 / 508.6 |
| CRUD commit | 152.5 / 153.1 | 38.6 / 38.6 | 186.5 / 187.0 | 72.0 / 71.9 | 219.1 / 220.1 | 142.5 / 143.3 |
| Add 20 rollback | 285.9 / 286.0 | 115.2 / 115.2 | 58.9 / 58.8 | 131.4 / 131.4 | 316.2 / 316.3 | 300.5 / 300.6 |

### Interpretation

- For single-row lookups the native adapters allocated about 84% less on
  PostgreSQL and 87% less on SQL Server than EF Core on the same engine.
  They also completed the CRUD transaction faster in both runs.
- For 1,000 entities EF Core on SQL Server was slightly faster in both runs,
  with about 47% more allocation. On PostgreSQL the speed ranking reversed
  between runs, while the native adapter consistently allocated about 32% less.
- Among the server-backed configurations, MongoDB recorded the lowest time
  and allocation for the 20-book insert with rollback. A committed batch may
  behave differently.
