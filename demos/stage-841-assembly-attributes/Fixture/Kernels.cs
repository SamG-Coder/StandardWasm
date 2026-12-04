using System;
using System.Reflection;
using System.Resources;

// The one-argument form, as the framework assemblies use it (the two-argument constructor validates its enum with
// Enum.IsDefined, a separate row).
[assembly: NeutralResourcesLanguage("en-US")]
[assembly: AssemblyAttributes.Tag("first", 7, AssemblyAttributes.Shade.Dark, typeof(AssemblyAttributes.Kernels), Note = "named", Enabled = true,
    Weight = -3, Level = AssemblyAttributes.Shade.Light)]
[assembly: AssemblyAttributes.Derived("second", 11)]
[assembly: AssemblyAttributes.Boxed(new object[] { 1, "x" })]

namespace AssemblyAttributes
{
    public enum Shade { None, Light, Dark }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public class TagAttribute : Attribute
    {
        // The Type argument is checked through its name, read in the constructor (a Type-typed property is a separate gap).
        public TagAttribute(string name, int count, Shade shade, Type owner) { Name = name; Count = count; Shade = shade; OwnerName = owner?.Name; }
        public string Name { get; }
        public int Count { get; }
        public Shade Shade { get; }
        public string OwnerName { get; }
        public string Note { get; set; }
        public bool Enabled { get; set; }
        public long Weight { get; set; }
        public Shade Level { get; set; }
    }

    public sealed class DerivedAttribute : TagAttribute
    {
        public DerivedAttribute(string name, int count) : base(name, count, Shade.None, null) { }
    }

    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class BoxedAttribute : Attribute
    {
        public BoxedAttribute(object[] values) { Count = values.Length; }
        public int Count { get; }
    }

    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AbsentAttribute : Attribute { }

    // Assembly-level custom attributes (#232 row #1414: ResourceManager reads NeutralResourcesLanguageAttribute and
    // SatelliteContractVersionAttribute through Attribute.GetCustomAttributes(Assembly, Type, bool)). Each kernel's result
    // is compared with the x86 CLR. Trap* kernels request an attribute whose blob holds an object array.
    public static class Kernels
    {
        private static readonly Assembly s_assembly = typeof(Kernels).Assembly;

        private static int Hash(string text, int hash)
        {
            if (text == null) return hash * 31 + 7;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return unchecked(hash * 31 + text.Length);
        }

        public static int NeutralLanguage()
        {
            var attribute = (NeutralResourcesLanguageAttribute)Attribute.GetCustomAttribute(s_assembly, typeof(NeutralResourcesLanguageAttribute));
            return Hash(attribute.CultureName, (int)attribute.Location);
        }

        public static int ConstructorAndNamedArguments()
        {
            // Elements are cast one by one: the CLR's array is a TagAttribute[], this build's an Attribute[] (decision 0229).
            Attribute[] tags = Attribute.GetCustomAttributes(s_assembly, typeof(TagAttribute));
            int hash = tags.Length;
            foreach (Attribute element in tags)
            {
                var tag = (TagAttribute)element;
                hash = Hash(tag.Name, hash * 31 + tag.Count);
                hash = Hash(tag.Note, hash * 31 + (int)tag.Shade * 5 + (int)tag.Level);
                hash = unchecked(hash * 31 + (tag.Enabled ? 1 : 2) + (int)tag.Weight * 3);
                hash = Hash(tag.OwnerName, hash);
                hash = unchecked(hash * 31 + (tag is DerivedAttribute ? 1 : 0));
            }
            return hash;
        }

        public static int DerivedOnly() => ((DerivedAttribute)Attribute.GetCustomAttribute(s_assembly, typeof(DerivedAttribute))).Count;

        public static int Absent() => Attribute.GetCustomAttribute(s_assembly, typeof(AbsentAttribute)) == null ? 1 : 0;

        public static int AmbiguousMatch()
        {
            try { Attribute.GetCustomAttribute(s_assembly, typeof(TagAttribute)); return 0; }
            catch (AmbiguousMatchException) { return 1; }
        }

        public static int IsDefined() => (Attribute.IsDefined(s_assembly, typeof(DerivedAttribute)) ? 1 : 0) +
            (Attribute.IsDefined(s_assembly, typeof(AbsentAttribute)) ? 10 : 0);

        public static int TrapObjectArrayArgument() =>
            ((BoxedAttribute)Attribute.GetCustomAttribute(s_assembly, typeof(BoxedAttribute))).Count;
    }
}
