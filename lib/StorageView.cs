// Marks a member that hands out a collection's own storage as a span: a
// List's array, an ArenaList's or an ArenaQueue's buffer. Adding to the
// collection moves it to new storage, and a List frees the old one, so the
// span must be read before code of the caller's runs (a lambda, a comparer,
// a key selector), or copied first. scripts/exclusivity reads the IL and
// reports code that doesn't (see its Program.cs). zerocore has its own,
// matched by name, since lib/ also builds against .NET's library.

using System;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class StorageViewAttribute : Attribute { }
