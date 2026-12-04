using System.Collections.Generic;
using System.Linq;

namespace VariantInterfaceArguments
{
    public interface IElement { int Id { get; } }
    public sealed class Item : IElement { public int Id { get; set; } }

    public static class Kernels
    {
        private static readonly List<IElement> Inner = new List<IElement>();

        // ToolStripItemCollection's IList.Contains shape: List<IElement> passed as IEnumerable<object>.
        private static bool ContainsObject(object value) => Inner.Contains(value);

        // The same search through the list's own element type, written as a loop, which compiles.
        private static bool ContainsElement(IElement value)
        {
            for (int i = 0; i < Inner.Count; i++)
                if (ReferenceEquals(Inner[i], value)) return true;
            return false;
        }

        public static int ExactInterface()
        {
            Inner.Clear();
            var first = new Item { Id = 1 };
            Inner.Add(first);
            return (ContainsElement(first) ? 1 : 0) + (ContainsElement(new Item { Id = 1 }) ? 10 : 0) + Inner.Count * 100;
        }

        public static int RejectCovariantArgument()
        {
            Inner.Clear();
            var first = new Item();
            Inner.Add(first);
            return ContainsObject(first) ? 1 : 0;
        }

        public static int RejectMissingValue() => ContainsObject("absent") ? 1 : 0;
    }
}
