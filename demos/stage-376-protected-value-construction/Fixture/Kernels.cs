using System;
using ScopeLibrary;

namespace ProtectedConstruction
{
    public struct Scope : IDisposable
    {
        private int cookie;
        private int depth;

        public Scope(bool enabled)
        {
            cookie = enabled ? 5 : 0;
            depth = 1;
        }

        // Writes one field, then may throw before the second.
        public Scope(int fail)
        {
            cookie = 9;
            if (fail > 0) throw new ArgumentException("fail");
            depth = 2;
        }

        public int Cookie => cookie + depth;

        public void Dispose()
        {
            cookie = 0;
            depth = 0;
        }
    }

    // Roslyn constructs each scope local in place (ldloca; ...; call .ctor) inside the
    // protected range, the shape of using ThemingScope scope = new(...) in Control.CreateHandle.
    public static class Kernels
    {
        private static int log;

        private static bool Enabled(int value) => value > 0;

        public static int ScopeInsideFinally()
        {
            int state = 0;
            try
            {
                state = 1;
                using (Scope scope = new Scope(Enabled(1)))
                {
                    state += scope.Cookie;
                }
            }
            finally { state += 100; }
            return state; // 107
        }

        public static int LibraryScopeInsideFinally()
        {
            int state = 0;
            try
            {
                state = 1;
                using (LibraryScope scope = new LibraryScope(Enabled(1)))
                {
                    state += scope.Cookie;
                }
            }
            finally { state += 100; }
            return state; // 142
        }

        public static int NestedFinally()
        {
            int state = 0;
            try
            {
                try
                {
                    Scope scope = new Scope(Enabled(1));
                    state = scope.Cookie;
                }
                finally { state += 10; }
            }
            finally { state += 100; }
            return state; // 116
        }

        // The constructor throws after writing one field. Only the finally runs in this frame,
        // and it never reads the scope, so the partial local is unobservable.
        private static int ThrowingScope(int fail)
        {
            int state = 0;
            try
            {
                Scope scope = new Scope(fail);
                state = scope.Cookie;
            }
            finally { log += 1000; }
            return state;
        }

        public static int ThrowingConstructorInsideFinally()
        {
            log = 0;
            int total = ThrowingScope(0);
            try { total += ThrowingScope(1); }
            catch (ArgumentException) { total += 50; }
            return total + log; // 11 + 50 + 2000 = 2061
        }

        // A catch resumes this frame after a throwing constructor: still a located diagnostic.
        public static int RejectConstructionInsideCatch()
        {
            try
            {
                Scope scope = new Scope(Enabled(1));
                return scope.Cookie;
            }
            catch (ArgumentException) { return -1; }
        }

        // The Lock.TryEnterSlow shape: the scope is constructed in place inside a catch that only
        // cleans up and rethrows. That handler cannot resume this frame and never names the scope,
        // so a constructor that throws part way is unobservable (decision 0108, extended).
        private static int RethrowingScope(int fail)
        {
            int state = 0;
            try
            {
                using (Scope scope = new Scope(fail))
                {
                    state = scope.Cookie;
                }
            }
            catch
            {
                log += 1000;
                throw;
            }
            return state;
        }

        public static int ConstructionInsideRethrowingCatch()
        {
            log = 0;
            int total = RethrowingScope(0);
            try { total += RethrowingScope(1); }
            catch (ArgumentException) { total += 50; }
            return total + log; // 11 + 50 + 1000 = 1061
        }

        // A filter runs code in this frame before the handler is chosen: still a located diagnostic.
        public static int RejectConstructionInsideFilteredCatch()
        {
            try
            {
                Scope scope = new Scope(Enabled(1));
                return scope.Cookie;
            }
            catch (ArgumentException) when (log >= 0)
            {
                throw;
            }
        }

        // The finally reads the scope. Roslyn then constructs into a temporary (newobj; stloc),
        // so the existing newobj path compiles it: a control for the in-place rule.
        public static int FinallyReadsLocal()
        {
            int state = 0;
            Scope scope = default(Scope);
            try
            {
                scope = new Scope(Enabled(1));
                state = 1;
            }
            finally { state += scope.Cookie; }
            return state; // 7
        }
    }
}