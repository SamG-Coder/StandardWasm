namespace NestedRefStructFieldsFixture
{
    public readonly struct HandleLike { public readonly nint Value; public HandleLike(nint value) { Value = value; } }
    public sealed class DcCache { public int Taken; }
    public sealed class GraphicsLike { public int Size = 5; }

    // ScreenDcCache.ScreenDcScope: a ref struct over a handle and its cache.
    public readonly ref struct DcScope
    {
        public HandleLike HDC { get; }
        private readonly DcCache _cache;
        public DcScope(DcCache cache, int index) { _cache = cache; HDC = new HandleLike(40 + index); cache.Taken++; }
        public void Dispose() => _cache.Taken--;
    }

    // GdiCache.ScreenGraphicsScope: a ref struct whose field is another ref struct (Label.GetPreferredSizeCore keeps one
    // in a local).
    public readonly ref struct GraphicsScope
    {
        private readonly DcScope _dcScope;
        public GraphicsLike Graphics { get; }
        public GraphicsScope(DcCache cache) { _dcScope = new DcScope(cache, 2); Graphics = new GraphicsLike(); }
        public nint Handle => _dcScope.HDC.Value;
        public void Dispose() => _dcScope.Dispose();
    }

    // RefCountedCache<TObject, TCacheEntryData, TKey>.Scope: a ref struct nested in a generic class.
    public sealed class Cache<TObject, TKey>
    {
        public sealed class Entry { public TObject Object; public int Count; }
        public readonly ref struct Scope
        {
            private readonly Entry _entry;
            public Scope(Entry entry) { _entry = entry; entry.Count++; }
            public TObject Object => _entry.Object;
            public void Dispose() => _entry.Count--;
        }
        public Scope Get(TObject value) => new Scope(new Entry { Object = value });
    }

    public static class Kernels
    {
        public static int NestedScopeLocal()
        {
            var cache = new DcCache();
            int during;
            using (var scope = new GraphicsScope(cache)) during = (int)scope.Handle * 10 + scope.Graphics.Size + cache.Taken * 1000;
            return during + cache.Taken * 100000;
        }

        public static int BothScopes()
        {
            var cache = new DcCache();
            var fonts = new Cache<HandleLike, (string, int)>();
            using var font = fonts.Get(new HandleLike(9));
            using var graphics = new GraphicsScope(cache);
            return (int)font.Object.Value * 100 + (int)graphics.Handle + cache.Taken * 1000;
        }
    }
}
