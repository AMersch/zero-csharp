using Internal.Runtime.CompilerHelpers;
using System.Runtime;
using System.Runtime.CompilerServices;
using Internal.Runtime;

namespace System
{
    // Every object starts with a pointer to its type's method table. The
    // compiler finds the field by this name, .NET's: the thunk it makes to call
    // a shared generic struct's method on a boxed one reads it.
    public unsafe class Object
    {
        internal MethodTable* m_pEEType;

        public Object() { }

        // What records, anonymous types and EqualityComparer<T> build on.
        // An object is equal only to itself, its hash is its address (objects
        // never move), and with no type names there is nothing better to
        // print than "object".
        public virtual bool Equals(object obj) => (object)this == obj;

        public virtual int GetHashCode()
        {
            object self = this;
            nint address = Unsafe.As<object, nint>(ref self);
            return unchecked((int)(address >> 4) ^ (int)((long)address >> 36));
        }

        public virtual string ToString() => "object";

        public Type GetType() => Type.Of(m_pEEType);

        public static bool ReferenceEquals(object a, object b) => a == b;

        public static bool Equals(object a, object b) => a == b || (a != null && b != null && a.Equals(b));
    }

    // A struct is equal to another of the same type whose fields are equal, as
    // in .NET. Where the bytes decide that (numbers, bools, nested structs of
    // them, no gaps between fields) the bytes are compared. Otherwise the
    // compiler overrides __GetFieldHelper in the struct (.NET's NativeAOT
    // contract) to list its fields, and each is compared by its own rule: a
    // reference by its Equals (two equal strings at different addresses are
    // equal), a float or double by its Equals (0.0 equals -0.0, NaN equals
    // NaN), a nested struct by its Equals. Nothing is allocated: a nested
    // struct is boxed on the stack. A Nullable field compares by its bytes.
    public abstract unsafe class ValueType
    {
        // What __GetFieldHelper returns for a struct compared by its bytes,
        // and the index that asks it for the number of fields.
        private const int UseFastHelper = -1;
        private const int GetNumFields = -1;

        // The compiler overrides this in every struct whose bytes don't decide
        // its equality (the name and signature are its contract). Given
        // GetNumFields it returns the number of fields; given a field's index,
        // that field's offset, and its type in type: object's for every
        // reference, an enum's underlying type for an enum.
        internal virtual int __GetFieldHelper(int index, out MethodTable* type)
        {
            type = null;
            return UseFastHelper;
        }

        public override bool Equals(object obj)
        {
            if (obj == null || obj.m_pEEType != m_pEEType)
                return false;
            ref byte mine = ref Unsafe.As<RawData>(this).Data;
            ref byte theirs = ref Unsafe.As<RawData>(obj).Data;
            int fields = __GetFieldHelper(GetNumFields, out _);
            if (fields == UseFastHelper)
                return BytesEqual(ref mine, ref theirs, m_pEEType->ValueTypeSize);
            for (int i = 0; i < fields; i++)
            {
                int offset = __GetFieldHelper(i, out MethodTable* type);
                if (!FieldEquals(type, ref Unsafe.Add(ref mine, offset), ref Unsafe.Add(ref theirs, offset)))
                    return false;
            }
            return true;
        }

        public override int GetHashCode()
        {
            ref byte data = ref Unsafe.As<RawData>(this).Data;
            int fields = __GetFieldHelper(GetNumFields, out _);
            if (fields == UseFastHelper)
                return Number.HashBytes((byte*)Unsafe.AsPointer(ref data), (int)m_pEEType->ValueTypeSize);
            uint hash = 2166136261;
            for (int i = 0; i < fields; i++)
            {
                int offset = __GetFieldHelper(i, out MethodTable* type);
                hash = (hash ^ (uint)FieldHash(type, ref Unsafe.Add(ref data, offset))) * 16777619;
            }
            return (int)hash;
        }

        // .NET's EETypeElementType of a field's type.
        private const uint SingleKind = 14, DoubleKind = 15, StructKind = 16, ClassKind = 20;

        private static bool FieldEquals(MethodTable* type, ref byte a, ref byte b)
        {
            uint kind = type->ElementTypeKind;
            // float.Equals and double.Equals, on the bits: equal bits, two
            // zeros of either sign, or two NaNs. (Without floating-point
            // math, which a 6502 would need a library for.)
            if (kind == SingleKind)
            {
                uint x = Unsafe.As<byte, uint>(ref a), y = Unsafe.As<byte, uint>(ref b);
                return x == y || ((x | y) << 1) == 0
                    || ((x & 0x7FFFFFFF) > 0x7F800000 && (y & 0x7FFFFFFF) > 0x7F800000);
            }
            if (kind == DoubleKind)
            {
                ulong x = Unsafe.As<byte, ulong>(ref a), y = Unsafe.As<byte, ulong>(ref b);
                return x == y || ((x | y) << 1) == 0
                    || ((x & 0x7FFFFFFFFFFFFFFF) > 0x7FF0000000000000 && (y & 0x7FFFFFFFFFFFFFFF) > 0x7FF0000000000000);
            }
            if (kind == StructKind)
                return BoxedEquals(type, ref a, ref b);
            if (kind >= ClassKind)
            {
                object x = Unsafe.As<byte, object>(ref a);
                object y = Unsafe.As<byte, object>(ref b);
                return x == null ? y == null : x.Equals(y);
            }
            return BytesEqual(ref a, ref b, type->ValueTypeSize);
        }

        private static int FieldHash(MethodTable* type, ref byte data)
        {
            uint kind = type->ElementTypeKind;
            if (kind == SingleKind)
                return Unsafe.As<byte, float>(ref data).GetHashCode();
            if (kind == DoubleKind)
                return Unsafe.As<byte, double>(ref data).GetHashCode();
            if (kind == StructKind)
                return BoxedHash(type, ref data);
            if (kind >= ClassKind)
            {
                object x = Unsafe.As<byte, object>(ref data);
                return x == null ? 0 : x.GetHashCode();
            }
            return Number.HashBytes((byte*)Unsafe.AsPointer(ref data), (int)type->ValueTypeSize);
        }

        internal static bool BytesEqual(ref byte a, ref byte b, uint size)
        {
            for (uint i = 0; i < size; i++)
            {
                if (Unsafe.Add(ref a, (nint)i) != Unsafe.Add(ref b, (nint)i))
                    return false;
            }
            return true;
        }

        // Equals and GetHashCode of a struct of the given type, called on
        // copies boxed on the stack: a method table pointer, then the bytes,
        // as a boxed struct is laid out. Nothing here keeps the objects past
        // the call, so nothing needs allocating. The struct's own Equals runs
        // if it has one, ValueType's otherwise.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool BoxedEquals(MethodTable* type, ref byte a, ref byte b)
        {
            // Each box rounded up to whole pointers, so the second is aligned.
            int stride = (2 * sizeof(nint) - 1 + (int)type->ValueTypeSize) & -sizeof(nint);
            byte* boxes = stackalloc byte[2 * stride];
            object x = BoxOnStack(boxes, type, ref a);
            object y = BoxOnStack(boxes + stride, type, ref b);
            return x.Equals(y);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int BoxedHash(MethodTable* type, ref byte data)
        {
            byte* box = stackalloc byte[sizeof(nint) + (int)type->ValueTypeSize];
            return BoxOnStack(box, type, ref data).GetHashCode();
        }

        // Comparer<T>.Default for a struct without IComparable<T>: its
        // non-generic IComparable, as .NET's.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int BoxedCompare(MethodTable* type, ref byte a, ref byte b)
        {
            int stride = (2 * sizeof(nint) - 1 + (int)type->ValueTypeSize) & -sizeof(nint);
            byte* boxes = stackalloc byte[2 * stride];
            return CompareObjects(BoxOnStack(boxes, type, ref a), BoxOnStack(boxes + stride, type, ref b));
        }

        // .NET's Comparer.Default, for two objects that aren't null.
        internal static int CompareObjects(object a, object b)
        {
            if (a is IComparable first)
                return first.CompareTo(b);
            if (b is IComparable second)
                return -second.CompareTo(a);
            ThrowHelpers.Fail(RuntimeFailure.Argument, "At least one object must implement IComparable.");
            return 0;
        }

        private static object BoxOnStack(byte* box, MethodTable* type, ref byte data)
        {
            *(MethodTable**)box = type;
            byte* target = box + sizeof(nint);
            for (uint i = 0; i < type->ValueTypeSize; i++)
                target[i] = Unsafe.Add(ref data, (nint)i);
            nint address = (nint)box;
            return Unsafe.As<nint, object>(ref address);
        }
    }

    // With no names to look up, an enum prints its number.
    public abstract unsafe class Enum : ValueType
    {
        public override string ToString()
        {
            ref byte data = ref Unsafe.As<RawData>(this).Data;
            switch (m_pEEType->ValueTypeSize)
            {
                case 1: return Number.FormatInt64(Unsafe.As<byte, sbyte>(ref data));
                case 2: return Number.FormatInt64(Unsafe.As<byte, short>(ref data));
                case 8: return Number.FormatInt64(Unsafe.As<byte, long>(ref data));
                default: return Number.FormatInt64(Unsafe.As<byte, int>(ref data));
            }
        }
    }

    // The fields have .NET's names: the compiler looks up "value" to lay out
    // a boxed Nullable<T>'s method table.
    public struct Nullable<T> where T : struct
    {
        private readonly bool hasValue;
        private T value;

        public Nullable(T value)
        {
            hasValue = true;
            this.value = value;
        }

        public readonly bool HasValue => hasValue;

        public readonly T Value
        {
            get
            {
                if (!hasValue)
                    Environment.FailFast("Nullable object must have a value");
                return value;
            }
        }

        public readonly T GetValueOrDefault() => value;

        public readonly T GetValueOrDefault(T defaultValue) => hasValue ? value : defaultValue;

        public static implicit operator T?(T value) => new T?(value);

        public static explicit operator T(T? value) => value.Value;

        // .NET's overrides. Without them, calling one would box the Nullable
        // itself, which zero mode refuses; these call T's, on a T.
        public override bool Equals(object other)
        {
            if (!hasValue)
                return other == null;
            return other != null && value.Equals(other);
        }

        public override int GetHashCode() => hasValue ? value.GetHashCode() : 0;

        public override string ToString() => hasValue ? value.ToString() : "";
    }

    public struct RuntimeTypeHandle
    {
        internal nint _value; // the type's MethodTable*
    }

    public struct RuntimeMethodHandle
    {
        private nint _value;
    }

    public struct RuntimeFieldHandle
    {
        private nint _value;
    }

    public interface IDisposable
    {
        void Dispose();
    }

    // The fields and the Initialize methods are the compiler's contract for
    // creating and invoking delegates.
    public abstract class Delegate
    {
        private object _firstParameter;
        private object _helperObject;
        private nint _extraFunctionPointerOrData;
        private nint _functionPointer;

        // A delegate to an instance method: call _functionPointer with _firstParameter as `this`.
        private void InitializeClosedInstance(object firstParameter, nint functionPointer)
        {
            if (firstParameter == null)
                Environment.FailFast("Delegate to an instance method needs a non-null target");
            _functionPointer = functionPointer;
            _firstParameter = firstParameter;
        }

        // A delegate to a static method: the thunk receives the delegate as `this`
        // and calls the real method, stored in _extraFunctionPointerOrData.
        private void InitializeOpenStaticThunk(object firstParameter, nint functionPointer, nint functionPointerThunk)
        {
            _firstParameter = this;
            _functionPointer = functionPointerThunk;
            _extraFunctionPointerOrData = functionPointer;
        }

        // A delegate to a static method with its first argument bound (F#'s
        // `fun () -> f x` as an Action, C#'s `obj.ExtensionMethod` as a
        // delegate): the thunk receives the delegate as `this`, and calls the
        // method, in _extraFunctionPointerOrData, with _helperObject first.
        private void InitializeClosedStaticThunk(object firstParameter, nint functionPointer, nint functionPointerThunk)
        {
            _extraFunctionPointerOrData = functionPointer;
            _helperObject = firstParameter;
            _functionPointer = functionPointerThunk;
            _firstParameter = this;
        }
    }

    public abstract class MulticastDelegate : Delegate { }

    public delegate void Action();
    public delegate void Action<in T>(T arg);
    public delegate void Action<in T1, in T2>(T1 arg1, T2 arg2);
    public delegate TResult Func<out TResult>();
    public delegate TResult Func<in T, out TResult>(T arg);
    public delegate TResult Func<in T1, in T2, out TResult>(T1 arg1, T2 arg2);
}
