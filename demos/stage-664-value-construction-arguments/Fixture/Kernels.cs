namespace ValueArguments
{
    public struct Hdc { public nint Value; }

    // ContainerControl.GetFontAutoScaleDimensions: `using CreateDcScope dc = new(default);`.
    public ref struct CreateScope
    {
        private Hdc _hdc;
        private int _value;
        public CreateScope(Hdc hdc) { _hdc = hdc; _value = (int)hdc.Value + 7; }
        public bool IsNull => _value == 0;
        public int Value => _value;
        public void Dispose() { _value = 0; }
    }

    // DeviceContextHdcScope: `: this(context, applyGraphicsState ? ApplyGraphicsProperties.All : None, saveHdcState)`.
    public enum Apply { None = 0, All = 3 }

    public struct ChainedScope
    {
        public Apply Mode;
        public bool Save;
        public object Context;
        public ChainedScope(object context, bool apply, bool save) : this(context, apply ? Apply.All : Apply.None, save) { }
        public ChainedScope(object context, Apply mode, bool save) { Context = context; Mode = mode; Save = save; }
    }

    public struct Computed
    {
        public int Mode;
        public Computed(bool apply) : this(apply ? Compute() : 0) { }
        public Computed(int mode) { Mode = mode; }
        private static int Compute() => 41;
    }

    public static class Kernels
    {
        public static int DefaultArgumentConstruction()
        {
            using CreateScope scope = new(default);
            return scope.IsNull ? -1 : scope.Value;
        }

        public static int ChainedConditional()
        {
            var a = new ChainedScope("context", true, false);
            var b = new ChainedScope(null, false, true);
            return (int)a.Mode * 10 + (int)b.Mode + (b.Save ? 100 : 0) + (a.Context != null ? 1000 : 0);
        }

        public static int CallArm() => new Computed(true).Mode * 10 + new Computed(false).Mode;
    }
}
