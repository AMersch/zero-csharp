using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace System.Diagnostics.Contracts
{
    // Code Contracts' API, as .NET has it: a method states what it needs
    // (Requires) and what it promises (Ensures), and scripts/prove checks
    // both, for every input, across calls.
    //
    // Every check is [Conditional("CONTRACTS_FULL")] (Assert and Assume also
    // DEBUG), as in .NET: where the symbol isn't defined, the compiler drops
    // the calls, arguments included, so contracts cost a program nothing. C#
    // and F# both honour it. The prover's build of a program defines it.
    //
    // lib/ and zerocore are compiled once, without CONTRACTS_FULL, so a
    // contract inside them never runs, not even in a program's Debug build:
    // there it only adds proofs. Keep lib/'s guards; a Requires doesn't
    // replace one, or the program would no longer stop on that mistake.
    //
    // At run time, with CONTRACTS_FULL defined:
    //   Requires, Assert, Assume  check the condition and end the program
    //                             like Debug.Assert when it is false
    //   Ensures, Invariant,       nothing: checking them needs a rewriter
    //   EnsuresOnThrow            (or the prover)
    //   Result, OldValue,         default(T), as on .NET; they only mean
    //   ValueAtReturn             something inside an Ensures
    //
    // .NET differs here on purpose: without the old binary rewriter it ends
    // the process at any Requires, Ensures or Invariant, true or not. Its
    // Requires<TException> isn't conditional, so it does that in every build:
    // here it is a compile error, so code that would die on .NET doesn't
    // build anywhere (write once). The ContractFailed event and
    // ContractFailedEventArgs are not here.
    //
    // The caller-info parameters are filled in by the compiler; don't pass them.
    public static class Contract
    {
        [Conditional("CONTRACTS_FULL")]
        public static void Requires(
            [DoesNotReturnIf(false)] bool condition,
            string userMessage = null,
            [CallerArgumentExpression(nameof(condition))] string expression = null,
            [CallerMemberName] string member = null,
            [CallerFilePath] string file = null,
            [CallerLineNumber] int line = 0)
        {
            if (!condition)
                Debug.Stop("Contract.Requires failed: ", expression, userMessage, member, file, line);
        }

        [Obsolete("Contract.Requires<TException> ends the process on .NET in every build (it needs the old Code Contracts rewriter). Use Contract.Requires, or check and throw.", error: true)]
        public static void Requires<TException>(
            [DoesNotReturnIf(false)] bool condition,
            string userMessage = null,
            [CallerArgumentExpression(nameof(condition))] string expression = null,
            [CallerMemberName] string member = null,
            [CallerFilePath] string file = null,
            [CallerLineNumber] int line = 0)
            where TException : Exception
        {
            if (!condition)
                Debug.Stop("Contract.Requires failed: ", expression, userMessage, member, file, line);
        }

        [Conditional("CONTRACTS_FULL")]
        public static void Ensures(bool condition, string userMessage = null) { }

        [Conditional("CONTRACTS_FULL")]
        public static void EnsuresOnThrow<TException>(bool condition, string userMessage = null)
            where TException : Exception { }

        [Conditional("CONTRACTS_FULL")]
        public static void Invariant(bool condition, string userMessage = null) { }

        [Conditional("DEBUG")]
        [Conditional("CONTRACTS_FULL")]
        public static void Assert(
            [DoesNotReturnIf(false)] bool condition,
            string userMessage = null,
            [CallerArgumentExpression(nameof(condition))] string expression = null,
            [CallerMemberName] string member = null,
            [CallerFilePath] string file = null,
            [CallerLineNumber] int line = 0)
        {
            if (!condition)
                Debug.Stop("Contract.Assert failed: ", expression, userMessage, member, file, line);
        }

        [Conditional("DEBUG")]
        [Conditional("CONTRACTS_FULL")]
        public static void Assume(
            [DoesNotReturnIf(false)] bool condition,
            string userMessage = null,
            [CallerArgumentExpression(nameof(condition))] string expression = null,
            [CallerMemberName] string member = null,
            [CallerFilePath] string file = null,
            [CallerLineNumber] int line = 0)
        {
            if (!condition)
                Debug.Stop("Contract.Assume failed: ", expression, userMessage, member, file, line);
        }

        [Conditional("CONTRACTS_FULL")]
        public static void EndContractBlock() { }

        public static T Result<T>() => default;

        public static T OldValue<T>(T value) => default;

        public static T ValueAtReturn<T>(out T value)
        {
            value = default;
            return default;
        }

        public static bool ForAll(int fromInclusive, int toExclusive, Predicate<int> predicate)
        {
            if (fromInclusive > toExclusive)
                throw new ArgumentException("fromInclusive must be less than or equal to toExclusive.");
            if (predicate == null)
                throw new ArgumentNullException(nameof(predicate));
            for (int i = fromInclusive; i < toExclusive; i++)
                if (!predicate(i))
                    return false;
            return true;
        }

        public static bool ForAll<T>(IEnumerable<T> collection, Predicate<T> predicate)
        {
            if (collection == null)
                throw new ArgumentNullException(nameof(collection));
            if (predicate == null)
                throw new ArgumentNullException(nameof(predicate));
            foreach (T item in collection)
                if (!predicate(item))
                    return false;
            return true;
        }

        public static bool Exists(int fromInclusive, int toExclusive, Predicate<int> predicate)
        {
            if (fromInclusive > toExclusive)
                throw new ArgumentException("fromInclusive must be less than or equal to toExclusive.");
            if (predicate == null)
                throw new ArgumentNullException(nameof(predicate));
            for (int i = fromInclusive; i < toExclusive; i++)
                if (predicate(i))
                    return true;
            return false;
        }

        public static bool Exists<T>(IEnumerable<T> collection, Predicate<T> predicate)
        {
            if (collection == null)
                throw new ArgumentNullException(nameof(collection));
            if (predicate == null)
                throw new ArgumentNullException(nameof(predicate));
            foreach (T item in collection)
                if (predicate(item))
                    return true;
            return false;
        }
    }

    public enum ContractFailureKind
    {
        Precondition,
        Postcondition,
        PostconditionOnException,
        Invariant,
        Assert,
        Assume,
    }

    // Markers the prover (and .NET's tools) read; they do nothing at run time.
    [AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Event | AttributeTargets.Delegate | AttributeTargets.Class | AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
    public sealed class PureAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class ContractInvariantMethodAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Delegate, AllowMultiple = false, Inherited = false)]
    public sealed class ContractClassAttribute : Attribute
    {
        public ContractClassAttribute(Type typeContainingContracts) => TypeContainingContracts = typeContainingContracts;
        public Type TypeContainingContracts { get; }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class ContractClassForAttribute : Attribute
    {
        public ContractClassForAttribute(Type typeContractsAreFor) => TypeContractsAreFor = typeContractsAreFor;
        public Type TypeContractsAreFor { get; }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class ContractAbbreviatorAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class ContractArgumentValidatorAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class ContractPublicPropertyNameAttribute : Attribute
    {
        public ContractPublicPropertyNameAttribute(string name) => Name = name;
        public string Name { get; }
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
    public sealed class ContractRuntimeIgnoredAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
    public sealed class ContractVerificationAttribute : Attribute
    {
        public ContractVerificationAttribute(bool value) => Value = value;
        public bool Value { get; }
    }
}
