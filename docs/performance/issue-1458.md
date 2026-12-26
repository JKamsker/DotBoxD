# Issue #1458: EventQuery subscription churn within one routing group

Registering or removing a subscription no longer copies the touched routing group's dictionary, its
bucket, or the broad list. For a given set of routing shapes, the cost of one change now depends on the
tree depth instead of the number of live subscriptions. Publishing keeps its allocations and, comparing the
best of six runs, is at most about 4% slower in the workloads measured.

## Baseline and reproduction

The baseline is `main` at `88be52ff`, which includes #1457 and #1607, plus the probe changes of this
pull request. Machine: 4-core Linux x64 cloud container, SDK 10.0.204, runtime 10.0.8, tiered
compilation disabled. The machine is shared, so allocation is the primary claim and wall time is
supporting evidence.

```bash
dotnet build benchmarks/DotBoxD.Kernels.Benchmarks -c Release
DOTNET_TieredCompilation=0 taskset -c 3 dotnet run --no-build -c Release --project benchmarks/DotBoxD.Kernels.Benchmarks -- --probe-query-churn
# Six pairs of fresh processes, alternating which version runs first
DOTNET_TieredCompilation=0 taskset -c 3 dotnet run --no-build -c Release --project benchmarks/DotBoxD.Kernels.Benchmarks -- --probe-event-query-dispatch
```

The churn probe now also covers the one-bucket layout, 50,000 subscriptions, and retained memory.

## Churn

Totals for N registrations followed by N removals, oldest first. Registration includes translating and
planning each query, which is linear and unchanged.

| Layout | N | Registration before → after | Removal before → after | Removal time before → after |
| --- | ---: | ---: | ---: | ---: |
| One shape, one key | 10,000 | 465.6 → 68.3 MB | 404.5 → 7.9 MB | 101 → 6 ms |
| One shape, one key | 50,000 | 10,328.6 → 347.5 MB | 10,022.7 → 46.8 MB | 6,381 → 22 ms |
| One shape, distinct keys | 10,000 | 1,564.3 → 41.3 MB | 1,533.7 → 12.6 MB | 1,947 → 8 ms |
| One shape, distinct keys | 50,000 | 38,587.1 → 217.8 MB | 38,432.7 → 74.8 MB | 59,843 → 60 ms |
| 31 shapes | 50,000 | 1,664.9 → 448.6 MB | 1,263.9 → 60.2 MB | 1,376 → 106 ms |
| Broad | 50,000 | 10,339.4 → 366.8 MB | 10,003.3 → 40.0 MB | 4,840 → 19 ms |
| Mixed | 50,000 | 3,194.7 → 404.9 MB | 2,826.9 → 46.4 MB | 1,610 → 63 ms |

From 10,000 to 50,000 subscriptions, every layout now costs 5 to 6 times the allocation. Before, removal
cost 23 to 25 times and registration 12 to 25 times. From 1,000 to 10,000, distinct-key removal grows 14
times (0.92 to 12.62 MB), down from 97 times. Growth is O(N log N) with a wide base, not strictly linear.

Two costs moved the other way:

- Live subscriptions with distinct keys retain 2 to 6% more memory (64.7 to 67.3 MB at 50,000). The other
  layouts retain at most 3% more.
- Removing up to a few dozen subscriptions allocates about twice as much in the 31-shape, broad and mixed
  layouts (for example 976 to 2,216 B for 10 broad ones), and removing 100 allocates 15% more in the mixed one.

The full output covers every layout from 10 to 50,000 subscriptions [before](issue-1458/churn-before.txt)
and [after](issue-1458/churn-after.txt). The before file comes from the same probe with an older header line.

## Publishing

Six fresh process pairs in alternating order, pinned to one CPU. Other load on the host sometimes
doubles the time of a single run of either version, so the table also gives the best run of each.

| Workload | B/publish, before and after | Median ns before → after | Best ns before → after |
| --- | ---: | ---: | ---: |
| Broad single subscriber | 80.0 | 261.5 → 271.5 | 255.6 → 265.5 |
| Indexed hit | 120.0 | 396.5 → 358.9 | 369.0 → 346.6 |
| Indexed miss | 40.0 | 116.2 → 118.5 | 110.7 → 109.2 |
| 10,000 keys, hit | 120.0 | 428.2 → 362.6 | 375.2 → 332.8 |
| 10,000 keys, miss | 40.0 | 125.2 → 112.3 | 118.9 → 110.3 |
| 10 keys, hit | 120.0 | 404.9 → 344.6 | 371.2 → 334.7 |
| Broad x10 | 800.0 | 838.8 → 833.6 | 783.3 → 798.9 |
| Broad x1,000 | 80,000.0 | 88,656 → 79,937 | 77,957 → 76,061 |
| One bucket x1,000 | 80,040.0 | 283,709 → 271,742 | 241,734 → 238,109 |
| Broad x1,000 thinned | 80,000.0 | 79,480 → 94,425 | 78,336 → 77,676 |
| 10,000 keys, varied miss | 40.0 | 134.4 → 150.9 | 129.9 → 135.2 |
| 50,000 keys, varied hit | 120.0 | 1,739 → 1,638 | 1,656 → 1,605 |
| 50,000 keys, varied miss | 40.0 | 268.0 → 161.4 | 169.7 → 158.8 |

Comparing best runs, the largest slowdowns are 4% each: 10 ns for one broad subscriber and 5 ns for
varied misses among 10,000 keys. The higher median for the thinned list comes from four slow runs. The other
two took 78 µs, like the baseline. No publishing speedup is claimed.

"Varied" publishes a different key each time, so lookups do not stay in the CPU cache. "Thinned" keeps every
32nd of 32,000 subscriptions. Raw output of all pairs is in the [evidence directory](issue-1458).

## Design

- **Buckets and the broad list** are immutable trees with up to 32 entries per node, ordered by
  registration. Up to 32 subscriptions remain one flat array. Publishing walks whole leaves and finds
  the next leaf by registration order, so it needs no traversal stack across awaits.
- **The key index** is an immutable hash trie with six hash bits per level. It is probed with a span,
  so the lookup still creates no key string. Keys whose 32-bit hashes collide are chained.
- **Group order** needs the earliest surviving registration. Each trie node carries the minimum of its
  subtree, so removing the oldest entry no longer scans every bucket.

Published nodes are never modified, and a removed subscription is unreachable from the new snapshot
immediately. No public API changes.

The array of routing groups is still copied per change. Its length is the number of distinct member
combinations in use, not the number of subscriptions. Removals merge neighbouring
nodes that together are at most half full, so a list that shrinks stays mostly flat.

## Rejected designs

The first four were rejected by analysis, without a prototype. The last two were earlier versions of this change.

- **Bulk registration and removal.** It only helps callers that already have a batch. Handles are
  disposed one at a time, so removal would stay quadratic.
- **`ImmutableDictionary` and `ImmutableList`.** The dictionary cannot be probed with a span, so every
  publish would allocate its key, and both walk binary trees.
- **Append-only arrays with tombstones.** They keep flat iteration, but a removed subscription's handler
  stays reachable until compaction, and disposed handles must release their callbacks.
- **Chunked lists with a flat chunk directory.** Copying the directory keeps the quadratic curve with a
  smaller constant.
- **Five hash bits per level.** In separate runs whose output is not included, a varied miss among 50,000 keys took about 215 ns, against 170 to
  185 ns on `main`. Six bits need one level fewer and took 160 to 166 ns, for 8 to 34% more allocation per
  distinct-key change.
- **Unmerged sparse leaves.** A review measured a broad list thinned to one entry per leaf at about 20% slower
  to publish than a dense one.
