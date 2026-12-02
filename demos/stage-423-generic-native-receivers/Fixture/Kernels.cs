using System;
using Windows.Win32.System.Com;

namespace GenericNativeReceivers
{
    // WinForms' StandardDispatch<T>: a generic class over a COM interface type that keeps an ITypeInfo*
    // and calls its instance methods through the pointer field (`_typeInfo->AddRef()`). AccessibleDispatch
    // derives from it with T = IAccessible.Interface and calls the base constructor.
    public interface IAccessibleLike { int Role { get; } }

    public sealed class Accessible : IAccessibleLike { public int Role => 9; }

    internal abstract unsafe class StandardDispatch<T> : IDisposable where T : class
    {
        private readonly T _instance;
        private ITypeInfo* _typeInfo;

        protected StandardDispatch(ITypeInfo* typeInfo, T instance)
        {
            if (typeInfo is null) throw new ArgumentNullException(nameof(typeInfo));
            _instance = instance;
            _typeInfo = typeInfo;
            _typeInfo->AddRef();
        }

        protected T Instance => _instance;
        public int References => ITypeInfo.References(_typeInfo);

        public void Dispose()
        {
            if (_typeInfo is null) return;
            _typeInfo->Release();
            _typeInfo = null;
        }
    }

    internal sealed unsafe class AccessibleDispatch : StandardDispatch<IAccessibleLike>
    {
        private static ITypeInfo* s_typeInfo;
        private static ITypeInfo* TypeInfo => s_typeInfo is null ? s_typeInfo = ITypeInfo.Create(1) : s_typeInfo;

        public AccessibleDispatch(IAccessibleLike instance) : base(TypeInfo, instance) { }

        public int Role => Instance.Role;
    }

    // A second instantiation over a class type argument shares nothing with the first.
    internal sealed unsafe class StringDispatch : StandardDispatch<string>
    {
        public StringDispatch(ITypeInfo* typeInfo, string instance) : base(typeInfo, instance) { }
        public int Length => Instance.Length;
    }

    public static unsafe class Kernels
    {
        // AccessibleObject's constructor shape: two dispatches share one type info, then one is released.
        public static long InterfaceInstantiation()
        {
            var first = new AccessibleDispatch(new Accessible());
            var second = new AccessibleDispatch(new Accessible());
            long counts = first.References * 10 + second.References;
            first.Dispose();
            return counts * 100 + second.References * 10 + second.Role;
        }

        public static long ClassInstantiation()
        {
            ITypeInfo* info = ITypeInfo.Create(5);
            var dispatch = new StringDispatch(info, "native");
            long result = dispatch.References * 100 + dispatch.Length;
            dispatch.Dispose();
            dispatch.Dispose();
            return result * 10 + ITypeInfo.References(info);
        }
    }
}
