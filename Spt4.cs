#if !SPT5
using System.Runtime.CompilerServices;

namespace ManualShotgun
{
    /// <summary>
    /// SPT 5.0 runs on IL2CPP and SPT 4.1.7 on Mono. These stand in for what the IL2CPP version of a game object has, so
    /// that the rest of the code is the same for both.
    /// </summary>
    internal static class Spt4
    {
        private sealed class Id
        {
            public readonly IntPtr Value = new(++_last);
        }

        private static readonly ConditionalWeakTable<object, Id> Ids = new();
        private static long _last;

        public static T? TryCast<T>(this object item) where T : class => item as T;

        public static T Cast<T>(this object item) where T : class => (T)item;

        extension(object item)
        {
            /// <summary>Not an address, but just like one it is different for every object and never zero.</summary>
            public IntPtr Pointer => Ids.GetOrCreateValue(item).Value;
        }
    }
}

namespace System.Runtime.CompilerServices
{
    /// <summary>The compiler needs this for records, and .NET Standard does not have it.</summary>
    internal static class IsExternalInit { }
}
#endif