// Lazy<T>: a value made by a factory the first time it's read, then kept.
// F#'s `lazy expr` compiles to one (FSharp.Core's Lazy.Create), and C#
// programs can use it directly.
//
// Thread-safe as .NET's default (LazyThreadSafetyMode.ExecutionAndPublication):
// the factory runs once, and other threads or fibers reading Value meanwhile
// wait for it, spinning on threads and yielding on fibers. Reading Value
// from inside its own factory throws InvalidOperationException, as .NET does.
//
// The factory delegate is dropped once the value exists, so whatever it
// captured can be freed.
//
// A factory that throws inside a Catch.Run (lib/Catch.cs) leaves the Lazy as
// it was before: the next read of Value runs the factory again. (.NET keeps
// the exception and throws it again on every read; here that exception may
// be in an arena that is freed meanwhile.)

using System.Runtime;
using System.Runtime.CompilerServices;
using System.Threading;

namespace System
{
    // For LazyThread.RunFactory: a call C can make, whatever T is.
    internal interface ILazyFactory
    {
        void RunFactory();
    }

    public unsafe class Lazy<T> : ILazyFactory
    {
        private Func<T> _factory;
        private T _value;
        private int _state;   // NotCreated, Creating or Created
        private nint _creator; // the fiber's wait slot, or a tagged thread id
        private nint _creatorThread;

        private const int NotCreated = 0, Creating = 1, Created = 2;

        public Lazy(Func<T> valueFactory)
        {
            if (valueFactory == null)
                throw new ArgumentNullException("valueFactory");
            _factory = valueFactory;
        }

        /// <summary>A Lazy whose value already exists.</summary>
        public Lazy(T value)
        {
            _value = value;
            _state = Created;
        }

        public bool IsValueCreated => Volatile.Read(ref _state) == Created;

        public T Value => Volatile.Read(ref _state) == Created ? _value : Create();

        private T Create()
        {
            bool inInterrupt = FiberExecution.InInterrupt();
            nint* fiber = FiberExecution.Current(inInterrupt);
            nint thread = FiberExecution.ThreadOwner();
            nint me = fiber != null ? (nint)fiber : inInterrupt ? thread | 2 : thread;
            while (true)
            {
                int state = Interlocked.CompareExchange(ref _state, Creating, NotCreated);
                if (state == NotCreated)
                {
                    Volatile.Write(ref _creator, me);
                    Volatile.Write(ref _creatorThread, thread);
                    // Null in a program that hasn't called Catch.Run: a throw
                    // ends it then, and there's nothing to put back.
                    if (CatchFrames.s_throw == null)
                    {
                        _value = _factory();
                    }
                    else
                    {
                        // A mark of this Lazy's own, to come back to and
                        // throw again from.
                        object self = this;
                        CatchFrame mark;
                        mark.Saved = null;
                        mark.Handles = null;
                        mark.Inner = true;
                        CatchFrames.RunInner(&mark, &LazyThread.RunFactory, Unsafe.AsPointer(ref self));
                        Exception thrown = mark.Exception;
                        if (thrown != null)
                        {
                            Volatile.Write(ref _creator, 0);
                            Volatile.Write(ref _creatorThread, 0);
                            Volatile.Write(ref _state, NotCreated);
                            throw thrown;
                        }
                    }
                    T value = _value;
                    _factory = null;
                    Volatile.Write(ref _state, Created);
                    return value;
                }
                if (state == Created)
                    return _value;
                // An interrupt may take a ready value or run an unclaimed
                // factory. It can't wait for one its own core runs: what it
                // interrupted can't go on until it returns (nested handlers
                // share an id, so this comes before the recursion check).
                // The other core's, it waits for.
                if (inInterrupt)
                {
                    if (Volatile.Read(ref _state) == Creating && Volatile.Read(ref _creatorThread) == thread)
                        Environment.FailFast("Lazy<T>: an interrupt handler cannot wait for a value factory its core runs.");
                    continue;
                }
                // Recursion, as .NET: the factory's own reads, and a fiber's
                // while the factory, run by this thread outside the fibers,
                // runs them (Fiber.Run, Task.Wait): fibers share the thread.
                nint creator = Volatile.Read(ref _creator);
                if (creator == me || (fiber != null && creator == thread))
                    throw new InvalidOperationException("ValueFactory attempted to access the Value property of this instance.");
                // Code outside the fibers can't wait for a factory suspended
                // in one of its own fibers: that fiber runs only once it
                // returns to the scheduler.
                if (fiber == null && Volatile.Read(ref _creatorThread) == thread)
                    Environment.FailFast("Lazy<T>: the value factory is suspended on this thread's fiber scheduler.");
                if (fiber != null)
                    FiberExecution.Wait();
            }
        }

        void ILazyFactory.RunFactory() => _value = _factory();

        public override string ToString() => IsValueCreated ? (_value?.ToString() ?? "") : "Value is not created.";
    }

    internal static unsafe class LazyThread
    {
        // What Lazy's mark runs: argument points at the Lazy.
        internal static void RunFactory(void* argument)
            => Unsafe.As<ILazyFactory>(Unsafe.AsRef<object>(argument)).RunFactory();
    }
}
