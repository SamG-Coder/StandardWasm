using System;
using System.Diagnostics.Tracing;

namespace BrowserFeatureSwitches
{
    // An ordinary EventSource, as CoreLib's ArrayPoolEventSource is one.
    [EventSource(Name = "StandardWasm-Stage798")]
    public sealed class ProbeSource : EventSource
    {
        public static readonly ProbeSource Log = new ProbeSource();

        [Event(1, Level = EventLevel.Informational)]
        public void Rented(int id, int length) { if (IsEnabled()) WriteEvent(1, id, length); }
    }

    // With EventSource.IsSupported false (.NET's browser default), the constructor skips Initialize: the source has no
    // name, is never enabled, and writing an event does nothing.
    public static class Kernels
    {
        public static int Enabled() => ProbeSource.Log.IsEnabled() ? 1 : 0;

        public static int Name() => ProbeSource.Log.Name == null ? -1 : ProbeSource.Log.Name.Length;

        public static int WriteDoesNothing()
        {
            ProbeSource.Log.Rented(7, 64);
            return ProbeSource.Log.IsEnabled(EventLevel.Verbose, EventKeywords.All) ? 2 : 3;
        }
    }
}
