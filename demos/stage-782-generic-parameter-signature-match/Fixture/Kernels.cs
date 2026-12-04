using System.Collections.Generic;

namespace GenericParameterSignatureMatchFixture
{
    public enum Quality : byte { Default, High }
    public sealed class FontLike { public int Size; }
    public unsafe readonly struct HandleLike { public readonly void* Value; public HandleLike(nint value) { Value = (void*)value; } }

    // RefCountedCache<TObject, TCacheEntryData, TKey> (System.Windows.Forms): abstract CreateEntry(TKey, bool) and
    // IsMatch(TKey, CacheEntry) over a nested generic CacheEntry class. The override in FontCache spells CacheEntry as
    // RefCountedCache<HFONT, Data, ValueTuple<Font, FONT_QUALITY>>.CacheEntry where the declaration says CacheEntry<!0,!1,!2>.
    public abstract class RefCache<TObject, TData, TKey>
    {
        private readonly List<CacheEntry> _entries = new List<CacheEntry>();
        public abstract class CacheEntry
        {
            private int _refCount;
            public TData Data { get; }
            protected CacheEntry(TData data) { Data = data; }
            public abstract TObject Object { get; }
            public void AddRef() => _refCount++;
            public int Count => _refCount;
        }
        protected abstract CacheEntry CreateEntry(TKey key, bool cached);
        protected abstract bool IsMatch(TKey key, CacheEntry entry);
        public CacheEntry GetEntry(TKey key)
        {
            if (Find(key, out CacheEntry found)) { found.AddRef(); return found; }
            return Add(key);

            bool Find(TKey k, out CacheEntry result)
            {
                foreach (CacheEntry entry in _entries) if (IsMatch(k, entry)) { result = entry; return true; }
                result = null;
                return false;
            }
            CacheEntry Add(TKey k)
            {
                CacheEntry entry = CreateEntry(k, cached: true);
                _entries.Add(entry);
                entry.AddRef();
                return entry;
            }
        }
    }

    public sealed class FontCacheLike : RefCache<HandleLike, FontCacheLike.Data, (FontLike Font, Quality Quality)>
    {
        public readonly struct Data
        {
            public FontLike Font { get; }
            public HandleLike Handle { get; }
            public Quality Quality { get; }
            public Data(FontLike font, Quality quality, nint handle) { Font = font; Handle = new HandleLike(handle); Quality = quality; }
        }
        private sealed class FontEntry : CacheEntry
        {
            public FontEntry(Data data) : base(data) { }
            public override HandleLike Object => Data.Handle;
        }
        private int _next = 100;
        protected override CacheEntry CreateEntry((FontLike Font, Quality Quality) key, bool cached) =>
            new FontEntry(new Data(key.Font, key.Quality, _next++));
        protected override bool IsMatch((FontLike Font, Quality Quality) key, CacheEntry entry) =>
            entry.Data.Quality == key.Quality && entry.Data.Font == key.Font;
    }

    // The smallest form: Entry<!0,!1> against Base2<string, ValueTuple<string, int>>.Entry.
    public abstract class Base2<T, U>
    {
        public class Entry { public T Value; }
        protected abstract bool IsMatch(U key, Entry entry);
        public bool Check(U key) => IsMatch(key, new Entry());
    }
    public sealed class Derived2 : Base2<string, (string, int)>
    {
        protected override bool IsMatch((string, int) key, Entry entry) => key.Item2 == 3;
    }

    public static unsafe class Kernels
    {
        public static int NestedEntryTupleSlot() => (new Derived2().Check(("a", 3)) ? 1 : 0) + (new Derived2().Check(("a", 4)) ? 10 : 0);

        public static int FontCacheHitAndMiss()
        {
            var cache = new FontCacheLike();
            var a = new FontLike { Size = 8 };
            var first = cache.GetEntry((a, Quality.High));
            var again = cache.GetEntry((a, Quality.High));
            var other = cache.GetEntry((a, Quality.Default));
            return (int)(nint)first.Object.Value * 10000 + (int)(nint)again.Object.Value * 100 + (int)(nint)other.Object.Value - 100 +
                again.Count * 1000000;
        }
    }
}
