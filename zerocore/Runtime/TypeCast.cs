using Internal.Runtime.CompilerHelpers;
using System.Runtime.CompilerServices;
using Internal.Runtime;

namespace System.Runtime
{
    // The compiler calls these for `is`, `as`, casts, and for storing into
    // arrays of reference types. IsInstanceOf* return the object or null;
    // CheckCast* throw InvalidCastException, as .NET does.
    //
    // Supported: casts to classes and to interfaces, and to array types: an
    // array's exact type, and by covariance an array of classes (string[] as
    // object[], string[][] as object[][]). Not supported, and reported as such
    // instead of giving a wrong answer: generic variance (IEnumerable<string>
    // as IEnumerable<object>, a Func<string> cast to a Func<object>) and the
    // generic interfaces of arrays (a string[] as an IList<object>). The
    // compiler answers `is` and `as` for a sealed class (a delegate type)
    // itself, with an exact comparison: those say no, with no stop.
    internal static unsafe class TypeCast
    {
        private static object IsInstanceOfClass(MethodTable* target, object obj)
        {
            if (obj == null || DerivedOrFails(obj.m_pEEType, target))
                return obj;
            return null;
        }

        private static object IsInstanceOfInterface(MethodTable* target, object obj)
        {
            if (obj == null || ImplementsOrFails(obj.m_pEEType, target))
                return obj;
            return null;
        }

        private static object IsInstanceOfAny(MethodTable* target, object obj)
        {
            if (obj == null)
                return null;
            if (target->IsInterface)
                return IsInstanceOfInterface(target, obj);
            if (!target->IsParameterized)
                return IsInstanceOfClass(target, obj);

            if (ArrayFits(obj.m_pEEType, target))
                return obj;
            ArrayMayVary(obj.m_pEEType, target);
            return null;
        }

        // Whether an object of array type `type` is a `target`, an array
        // type: the same type, or by covariance, as in .NET, an array of
        // classes as an array of their base class or interface (a string[] is
        // an object[] and an IComparable[]), and an array of arrays as an
        // array of arrays they are (a string[][] is an object[][]). Storing
        // into one checks each element (StelemRef), and a Span or Memory over
        // one checks the array's type (ArrayTypeCheck), so that stays safe.
        private static bool ArrayFits(MethodTable* type, MethodTable* target)
        {
            if (type == target)
                return true;
            // The same kind of array: a string[,] is no object[] (an
            // array's base size grows with its rank).
            if (!type->IsParameterized || type->ElementTypeKind != target->ElementTypeKind
                || type->BaseSize != target->BaseSize
                || (type->ElementTypeKind != SzArrayKind && type->ElementTypeKind != ArrayKind))
                return false;
            MethodTable* from = type->ElementType, to = target->ElementType;
            // An array of structs matches no other array type (.NET also lets
            // int[] pass as uint[], and an enum's array as its underlying
            // type's; not here), nor does an array of pointers.
            if (from == to || !IsReference(from) || !IsReference(to))
                return false;
            if (to->IsInterface)
                return Implements(from, to);
            if (to->IsParameterized)
                return ArrayFits(from, to);
            // An array of interfaces is an object[] (an interface's method
            // table has no base type to follow).
            if (from->IsInterface)
                return to->BaseType == null;
            return IsDerivedFrom(from, to);
        }

        // type is no array of target's kind by ArrayFits: stop where generic
        // variance, which it doesn't follow, could make it one (an
        // IEnumerable<string>[] is an IEnumerable<object>[]). Not part of
        // ArrayFits, which StelemRef uses: a program that stores into arrays
        // must not carry the variance code, a program that casts to them does.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ArrayMayVary(MethodTable* type, MethodTable* target)
        {
            // Down to the element types, while both are arrays of one kind.
            while (type->ElementTypeKind == target->ElementTypeKind && type->BaseSize == target->BaseSize
                && type->IsParameterized && target->IsParameterized
                && (type->ElementTypeKind == SzArrayKind || type->ElementTypeKind == ArrayKind))
            {
                type = type->ElementType;
                target = target->ElementType;
            }
            if (!target->IsInterface || type->IsParameterized || !IsReference(type))
                return;
            ImplementsOrFails(type, target);
        }

        private static bool IsInstanceOfException(MethodTable* target, object obj)
            => IsInstanceOfClass(target, obj) != null;

        private static object CheckCastClass(MethodTable* target, object obj)
            => Checked(IsInstanceOfClass(target, obj), obj);

        private static object CheckCastClassSpecial(MethodTable* target, object obj)
            => Checked(IsInstanceOfClass(target, obj), obj);

        private static object CheckCastInterface(MethodTable* target, object obj)
            => Checked(IsInstanceOfInterface(target, obj), obj);

        private static object CheckCastAny(MethodTable* target, object obj)
            => Checked(IsInstanceOfAny(target, obj), obj);

        private static object Checked(object result, object obj)
        {
            if (result == null && obj != null)
                ThrowInvalidCast();
            return obj;
        }

        internal static void ThrowInvalidCast()
            => ThrowHelpers.Fail(RuntimeFailure.InvalidCast, "InvalidCastException");

        private static bool IsDerivedFrom(MethodTable* type, MethodTable* target)
        {
            // An array's MethodTable holds its element type where others hold
            // their base type: every array derives from Array (and object).
            // Without this, `obj is Array` was false for every array.
            // (Array is told by its element type kind, SystemArray: taking
            // its MethodTable would make every program need Array's vtable.)
            if (type->IsParameterized)
                return target->ElementTypeKind == SystemArrayKind
                    || (target->BaseType == null && !target->IsInterface && !target->IsParameterized); // object
            for (; type != null; type = type->BaseType)
            {
                if (type == target)
                    return true;
            }
            return false;
        }

        // .NET's EETypeElementType for System.Array, a multi-dimensional
        // array, a one-dimensional one, and a byref, pointer and function
        // pointer.
        private const int SystemArrayKind = 0x16;
        private const int ArrayKind = 0x17;
        private const int SzArrayKind = 0x18;
        private const int ByRefKind = 0x19;

        // A type an object can be, or an element of an array of references:
        // not a struct, a pointer or a byref.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsReference(MethodTable* type)
            => !IsValueType(type) && type->ElementTypeKind < ByRefKind;

        // Generic variance isn't supported: rather than a wrong answer (an
        // IEnumerable<string>[] is an IEnumerable<object>[] in .NET), the
        // program stops, as for a cast to such an interface; but only where
        // variance could change the answer (an Exception is no
        // IComparable<string> whatever the variance).
        private static bool ImplementsOrFails(MethodTable* type, MethodTable* target)
        {
            if (Implements(type, target))
                return true;
            if (type->IsParameterized && target->IsGeneric)
                Varies(type, target);
            if (target->HasGenericVariance && MayVary(type, target))
                StopForVariance();
            return false;
        }

        // A delegate type is a class, and a generic one can be variant
        // (Func<string> is a Func<object>): where type isn't derived from
        // target, but is another instantiation of the same generic delegate,
        // the program stops instead of answering no.
        private static bool DerivedOrFails(MethodTable* type, MethodTable* target)
        {
            if (IsDerivedFrom(type, target))
                return true;
            if (target->HasGenericVariance)
                Varies(type, target);
            return false;
        }

        // type isn't assignable to the generic target outright: stop where .NET
        // would still say yes. A generic delegate (Func<string> as
        // Func<object>), and an array of classes, which .NET lets implement
        // its generic interfaces for every base type of its element (a
        // string[] is an IList<object>; IList<T> isn't variant, the array is
        // special). Whether the base type is one of the element's isn't told:
        // a string[] as an IList<Exception> stops too.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Varies(MethodTable* type, MethodTable* target)
        {
            MethodTable* definition = target->GenericDefinition;
            if (type->IsGeneric && type->GenericDefinition == definition)
                StopForVariance();
            if (type->IsParameterized && definition->BaseSize == 1 && IsReference(type->ElementType))
            {
                MethodTable** map = type->InterfaceMap;
                for (int i = type->NumInterfaces; --i >= 0;)
                {
                    if (map[i]->IsGeneric && map[i]->GenericDefinition == definition)
                        StopForVariance();
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StopForVariance()
            => Environment.FailFast("Casts that need generic variance aren't supported");

        // Whether variance might turn type into target, told cheaply (a
        // program with interface casts carries this): type, or one of its
        // interfaces, must have variance itself, and variance never applies
        // to structs, so an IEnumerable<int> (one type parameter, a struct
        // for it) is never reached by variance. Otherwise it may be.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool MayVary(MethodTable* type, MethodTable* target)
        {
            if (target->GenericDefinition->BaseSize == 1 && !IsReference(target->FirstGenericArgument))
                return false;
            if (type->HasGenericVariance)
                return true;
            MethodTable** map = type->InterfaceMap;
            for (int i = 0; i < type->NumInterfaces; i++)
            {
                if (map[i]->HasGenericVariance)
                    return true;
            }
            return false;
        }

        // .NET's EETypeElementType: Boolean (2) up to Nullable (18) are structs.
        private static bool IsValueType(MethodTable* type)
            => !type->IsParameterized && type->ElementTypeKind >= 2 && type->ElementTypeKind <= 18;

        // A type's interface map lists everything it implements, including what
        // its base types and its interfaces bring in, so one pass is enough.
        private static bool Implements(MethodTable* type, MethodTable* target)
        {
            MethodTable** map = type->InterfaceMap;
            for (int i = 0; i < type->NumInterfaces; i++)
            {
                if (map[i] == target)
                    return true;
            }
            return false;
        }

        // array[index] = obj, for arrays of reference types. The element type
        // check is what lets a string[] be passed as an object[] safely.
        private static void StelemRef(object[] array, nint index, object obj)
        {
            ref object element = ref ElementAt(array, index);
            if (obj != null && !Fits(obj.m_pEEType, array.m_pEEType->ElementType))
                ThrowHelpers.Fail(RuntimeFailure.ArrayTypeMismatch, "ArrayTypeMismatchException");
            element = obj;
        }

        // array[index] = obj as .NET's Array.Copy stores between arrays of
        // reference types: an object that isn't of the element type throws
        // InvalidCastException. Not through the virtual Array.SetItem, which
        // would be compiled for every array type in the program.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void StoreCast(object[] array, int index, object obj)
        {
            if (obj != null && !Fits(obj.m_pEEType, array.m_pEEType->ElementType))
                ThrowInvalidCast();
            array[index] = obj; // StelemRef, checked again: less code than a store of its own
        }

        private static bool Fits(MethodTable* type, MethodTable* elementType)
            => type == elementType ? true
                : elementType->IsInterface ? Implements(type, elementType)
                : elementType->IsParameterized ? ArrayFits(type, elementType)
                : IsDerivedFrom(type, elementType);

        // ref array[index], for arrays of reference types.
        private static ref object LdelemaRef(object[] array, nint index, MethodTable* elementType)
        {
            if (array.m_pEEType->ElementType != elementType)
                ThrowHelpers.Fail(RuntimeFailure.ArrayTypeMismatch, "ArrayTypeMismatchException");
            return ref ElementAt(array, index);
        }

        private static ref object ElementAt(object[] array, nint index)
        {
            if ((nuint)index >= (nuint)(uint)array.Length)
                ThrowHelpers.Fail(RuntimeFailure.IndexOutOfRange, "IndexOutOfRangeException");
            ref byte first = ref Unsafe.AddByteOffset(ref Unsafe.As<RawData>(array).Data, (nint)sizeof(nint));
            return ref Unsafe.Add(ref Unsafe.As<byte, object>(ref first), index);
        }
    }
}
