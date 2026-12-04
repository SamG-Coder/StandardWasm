namespace PortableCompiler
{
    // Functions (owner, MethodDef row, generic context) whose dense spill layout missed a class
    // (BranchWasm.Emit). They keep across a program's passes: a pass that adds one ends with Reemit,
    // and every later pass emits them with one spill bank per class.
    internal sealed class SpillFallbacks
    {
        private int[] owners = new int[8], rows = new int[8], contexts = new int[8];
        internal int Count;

        internal bool Contains(int owner, int row, int context)
        {
            for (int i = 0; i < Count; i++)
                if (owners[i] == owner && rows[i] == row && contexts[i] == context) return true;
            return false;
        }

        internal void Add(int owner, int row, int context)
        {
            if (Contains(owner, row, context)) return;
            if (Count == owners.Length)
            {
                owners = Grow(owners);
                rows = Grow(rows);
                contexts = Grow(contexts);
            }
            owners[Count] = owner;
            rows[Count] = row;
            contexts[Count] = context;
            Count++;
        }

        private static int[] Grow(int[] values)
        {
            var grown = new int[values.Length * 2];
            for (int i = 0; i < values.Length; i++) grown[i] = values[i];
            return grown;
        }
    }
}
