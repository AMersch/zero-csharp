---
title: Memory and collections
index: 2
---

# Memory and collections

- [Choose a collection](choose-a-collection.html): .NET's `List<T>` and `Dictionary`, or the arena
  collections `ArenaList`, `Dict`, `RefList`, `StrDict` and `RefDict`, keys for objects, and copying a
  collection into another arena.
- [Keep a string](keep-a-string.html): copy a line or a scratch result into an arena that lives long
  enough, and collect such strings in a list or map.
- [Query data without allocating](query-data.html): `Where`, `Select`, `Sum` and query syntax over
  spans with `lib/Seq.cs`, as fast as a loop or on every processor, tuples instead of anonymous
  types, and checking that a loop allocates nothing.
- [Pass structs by reference](pass-structs-by-ref.html): allocate a struct in an arena, pass it with
  `ref` and `in`, return a ref, and keep the ref from outliving a list's buffer or an arena scope.
- [Free memory yourself](free-memory-yourself.html): `NativeMemory.Alloc` and `Free` for a block with
  its own lifetime, a struct that frees it with `using`, and what nothing checks.
- [Catch arena mistakes](catch-arena-mistakes.html): turn on `Arena.DebugChecks`, `GuardPages` and
  `GuardOverruns`, name your arenas, and see what the library stops the program for.
