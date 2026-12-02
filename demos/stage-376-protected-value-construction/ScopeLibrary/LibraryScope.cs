using System;

namespace ScopeLibrary
{
    // A disposable scope struct from another assembly, the shape of WinForms' ThemingScope.
    public struct LibraryScope : IDisposable
    {
        private int cookie;
        private int depth;

        public LibraryScope(bool enabled)
        {
            cookie = enabled ? 40 : 0;
            depth = 1;
        }

        public int Cookie => cookie + depth;

        public void Dispose()
        {
            cookie = 0;
            depth = 0;
        }
    }
}