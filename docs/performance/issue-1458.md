# Issue #1458: EventQuery subscription churn within one routing group

Registering or removing a subscription no longer copies the touched routing group's dictionary, its
bucket, or the broad list. The cost of one change now depends on the tree depth instead of the number
of live subscriptions. Publishing keeps its allocations and shows no median regression above 0.8%.

## Baseline and reproduction

The baseline is `main` at `88be52ff`, which includes #1457 and #1607, plus the probe changes of this
pull request. Machine: 4-core Linux x64 cloud container, SDK 10.0.204, runtime 10.0.8, tiered
compilation disabled. The machine is shared, so allocation is the primary claim and wall time is
supporting evidence.

```bash
dotnet build benchmarks/DotBoxD.Kernels.Benchmarks -c Release
DOTNET_TieredCompilation=0 dotnet run --no-build -c Release --project benchmarks/DotBoxD.Kernels.Benchmarks -- --probe-query-churn
DOTNET_TieredCompilation=0 dotnet run --no-build -c Release --project benchmarks/DotBoxD.Kernels.Benchmarks -- --probe-event-query-dispatch
```

The churn probe now also covers the one-bucket layout, 50,000 subscriptions, and retained memory.

## Churn

Totals for N registrations followed by N removals, oldest first. Registration includes translating and
planning each query, which is linear and unchanged.

| Layout | N | Registration before → after | Removal before → after | Removal time before → after |
| --- | ---: | ---: | ---: | ---: |
| One shape, one key | 10,000 | 465.6 → 68.3 MB | 404.5 → 7.8 MB | 101 → 4 ms |
| One shape, one key | 50,000 | 10,328.6 → 347.1 MB | 10,022.7 → 46.4 MB | 6,381 → 27 ms |
| One shape, distinct keys | 10,000 | 1,564.3 → 38.2 MB | 1,533.7 → 9.6 MB | 1,947 → 7 ms |
| One shape, distinct keys | 50,000 | 38,587.1 → 198.8 MB | 38,432.7 → 55.7 MB | 59,843 → 60 ms |
| 31 shapes | 50,000 | 1,664.9 → 439.1 MB | 1,263.9 → 50.7 MB | 1,376 → 99 ms |
| Broad | 50,000 | 10,339.4 → 366.8 MB | 10,003.3 → 40.0 MB | 4,840 → 18 ms |
| Mixed | 50,000 | 3,194.7 → 400.0 MB | 2,826.9 → 41.7 MB | 1,610 → 67 ms |

Five times as many subscriptions cost about 5 to 6 times the allocation, down from about 25 times.
From 1,000 to 10,000, distinct-key removal grows 13 times (0.72 to 9.65 MB), down from 97 times.
Growth is O(N log N) with a base of 32, not strictly linear.

Two costs moved the other way. Live subscriptions retain up to 5% more memory at 1,000 and above (64.7
to 67.6 MB for 50,000 distinct keys), and some small removals allocate more: 10 subscriptions in the
31-shape, broad and mixed layouts (for example 976 to 2,216 B for broad), and 100 in the mixed one. Every other row, from 10 subscriptions up, is in the
[before](issue-1458/churn-before.txt) and [after](issue-1458/churn-after.txt) output.

## Publishing

Medians of six fresh process pairs in alternating order, pinned to one CPU.

| Workload | B/publish before → after | ns/publish before → after |
| --- | ---: | ---: |
| Broad, 1 subscriber | 80 → 80 | 267.6 → 259.2 |
| Indexed hit | 120 → 120 | 359.3 → 341.6 |
| Indexed miss | 40 → 40 | 114.9 → 106.0 |
| 10 keys, hit | 120 → 120 | 381.6 → 339.6 |
| 10,000 keys, hit | 120 → 120 | 389.8 → 343.8 |
| 10,000 keys, miss | 40 → 40 | 120.4 → 108.9 |
| Broad, 10 subscribers | 800 → 800 | 823.0 → 796.0 |
| Broad, 1,000 subscribers | 80,000 → 80,000 | 79,386 → 80,043 |
| One bucket, 1,000 subscribers | 80,040 → 80,040 | 255,883 → 241,065 |

These are controls. The differences are close to the noise of the machine, and no publishing speedup is
claimed. Each populated scenario publishes the same event repeatedly, so its lookup path stays in the
CPU cache.

## Design

- **Buckets and the broad list** are immutable trees with up to 32 entries per node, ordered by
  registration. Up to 32 subscriptions remain one flat array. Publishing walks whole leaves and finds
  the next leaf by registration order, so it needs no traversal stack across awaits.
- **The key index** is an immutable hash trie with five hash bits per level. It is probed with a span,
  so the lookup still creates no key string. Keys whose 32-bit hashes collide are chained.
- **Group order** needs the earliest surviving registration. Each trie node carries the minimum of its
  subtree, so removing the oldest entry no longer scans every bucket.

Published nodes are never modified, and a removed subscription is unreachable from the new snapshot
immediately. No public API changes.

The array of routing groups is still copied per change. Its length is the number of distinct member
combinations in use, not the number of subscriptions. Leaves are not merged after removals, so a list
that shrank from many subscriptions to few can hold them in partly filled leaves. It never keeps an
empty one.

## Rejected designs

These were rejected by analysis, without a prototype.

- **Bulk registration and removal.** It only helps callers that already have a batch. Handles are
  disposed one at a time, so removal would stay quadratic.
- **`ImmutableDictionary` and `ImmutableList`.** The dictionary cannot be probed with a span, so every
  publish would allocate its key, and both walk binary trees.
- **Append-only arrays with tombstones.** They keep flat iteration, but a removed subscription's handler
  stays reachable until compaction, and disposed handles must release their callbacks.
- **Chunked lists with a flat chunk directory.** Copying the directory keeps the quadratic curve with a
  smaller constant.
