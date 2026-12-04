using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // An invocation owns the unpacked images. Readers share the same bounded
    // byte array for each owner, including during a host-import retry.
    internal sealed class BundleImages
    {
        private readonly BundleImage[] images;
        internal readonly int Count;
        // Generic arguments can re-enter reservation through ordinary type
        // binding. The shared depth bounds that path and direct inheritance.
        internal int LayoutDepth;
        // A class whose generic base names the class itself (CRTP: `NameInfo : ConcurrentSetItem<K,
        // NameInfo>`, or `Node<T> : Item<Node<T>>`). The base is reserved first, so a top-level self
        // argument is a unique placeholder until the class has its own ID (BundleLayouts).
        // SelfPlaceholder: -1 armed before the base read, 0 none, else the placeholder in use.
        internal int SelfBaseOwner = -1, SelfBaseRow, SelfBaseArity, SelfPlaceholder, SelfPlaceholders;
        internal int[] SelfBaseIdentity; // Base definition (owner, row) and arguments, placeholder included.
        internal readonly RuntimeTypeFields TypeFields = new RuntimeTypeFields();
        // Stage 620: the latest field reference refused because its field is a byref field (`ref T`):
        // the referencing bundle index and MemberRef row, and the field's assembly, declaring TypeDef
        // and Field row. A trap message names the field only when its site is exactly that access.
        internal int ByRefFieldCaller = -1, ByRefFieldMember, ByRefFieldOwner, ByRefFieldType, ByRefFieldRow;
        internal int ArrayCopyProfile; // Lazily bound to the linked CoreLib.
        // Decision 0218 (amended, Stage 792): the element vectors that compiled bodies create or read rank-2
        // arrays (decision 0105) in. A rank-2 array shares Ints (int, uint) or Longs (long, ulong) with the
        // one-dimensional arrays of that element, so an Array-typed value of exactly that vector is ambiguous.
        // Every other vector is a CLI vector. ArrayValueGuard traps on an ambiguous value instead of guessing.
        internal bool RankTwoInts, RankTwoLongs;

        internal void MarkRankTwo(int vector)
        {
            if (vector == SignatureTypes.Longs) RankTwoLongs = true;
            else RankTwoInts = true;
        }
        // CoreLib's TypeDef row for each CLI primitive element (ArrayTypeRefs.CoreDefinition), per image:
        // the answer depends only on the image, and finding it scans every TypeDef. Indexed by element,
        // int.MinValue when not yet looked up. One cache per compile, so parallel compiles share nothing.
        internal byte[][] CoreDefinitionImages = new byte[0][];
        internal int[][] CoreDefinitionRows = new int[0][];
        // BundleConstraints.FindPrimitive's answer per CLI primitive element: [status, owner, row] at 3 * element,
        // status int.MinValue when not yet found. It depends only on the bundle's images and the element, and the
        // interface and constraint checks ask again for every primitive argument in every demand pass.
        internal int[] PrimitiveDefinitions;
        // AssemblyBundle.FindOwner's memo, per caller image (owner-indexed when the caller is a bundle image).
        private int[][] knownOwners;
        private readonly int[] noOwners = new int[0]; // an instance field: a static one would add a class initializer
        internal int Vector128Layout; // Lazily proved against the chosen CoreLib image.
        // Issue #299 (deferred missing assemblies): a reference-typed field whose class lives in
        // an assembly missing from the bundle is stored as an opaque object reference. The CLR
        // does not load that class for the layout, and the field can only ever hold null.
        internal bool DeferMissing;
        // The AssemblyRef behind the latest -4: the referencing image, its heaps and the
        // AssemblyReferences symbol (name index, version offset, key range). A deferred stub
        // formats the CLR's FileNotFoundException display name from it.
        internal byte[] MissingImage;
        internal int[] MissingHeaps;
        internal int[] MissingReference;
        // Zero retains the standalone compilation policy. A one-image
        // packed bundle still uses the bundle linking policy.
        internal readonly int Length;

        private BundleImages(BundleImage[] images, int count, int length)
        {
            this.images = images;
            Count = count;
            Length = length;
        }

        // A zero image length reserves the optional versioned prefix without
        // changing the original sequence of [length, image] records.
        private const uint ModuleOrigins = 0x314f4d53; // SMO1

        internal byte[] Get(int owner) => images[owner].Bytes;

        internal int[] KnownOwners(byte[] caller)
        {
            int owner = IndexOf(caller);
            return owner < 0 || knownOwners == null || knownOwners[owner] == null ? noOwners : knownOwners[owner];
        }

        internal void SetKnownOwners(byte[] caller, int[] known)
        {
            int owner = IndexOf(caller);
            if (owner < 0) return;
            if (knownOwners == null) knownOwners = new int[Count][];
            knownOwners[owner] = known;
        }

        // BundleConstraints.ValidateInterface's answers in the pass that owns `validatedFor` (its objects table):
        // open addressing over [identity..., depth] keys. A new pass has a new objects table and starts empty.
        private int[] validatedFor;
        private int[][] validatedKeys;
        private int[] validatedResults;
        private int validatedCount;

        internal int ValidatedInterface(int[] objects, int[] identity, int depth)
        {
            if (validatedFor != objects) return int.MinValue;
            int mask = validatedKeys.Length - 1;
            for (int slot = ValidatedHash(identity, depth) & mask; ; slot = (slot + 1) & mask)
            {
                int[] key = validatedKeys[slot];
                if (key == null) return int.MinValue;
                if (SameValidatedKey(key, identity, depth)) return validatedResults[slot];
            }
        }

        internal void KeepValidatedInterface(int[] objects, int[] identity, int depth, int result)
        {
            if (validatedFor != objects || 2 * (validatedCount + 1) > validatedKeys.Length)
            {
                int[][] oldKeys = validatedFor == objects ? validatedKeys : null;
                int[] oldResults = validatedResults;
                int size = oldKeys == null ? 1024 : 2 * oldKeys.Length;
                validatedFor = objects;
                validatedKeys = new int[size][];
                validatedResults = new int[size];
                validatedCount = 0;
                if (oldKeys != null)
                    for (int i = 0; i < oldKeys.Length; i++)
                        if (oldKeys[i] != null) Insert(oldKeys[i], oldResults[i]);
            }
            var stored = new int[identity.Length + 1];
            for (int i = 0; i < identity.Length; i++) stored[i] = identity[i];
            stored[identity.Length] = depth;
            Insert(stored, result);
        }

        private void Insert(int[] key, int result)
        {
            int mask = validatedKeys.Length - 1;
            int slot = ValidatedHash(key, key.Length - 1, key[key.Length - 1]) & mask;
            while (validatedKeys[slot] != null)
            {
                if (SameKey(validatedKeys[slot], key)) { validatedResults[slot] = result; return; }
                slot = (slot + 1) & mask;
            }
            validatedKeys[slot] = key;
            validatedResults[slot] = result;
            validatedCount++;
        }

        private static int ValidatedHash(int[] identity, int depth) => ValidatedHash(identity, identity.Length, depth);

        private static int ValidatedHash(int[] values, int length, int depth)
        {
            uint hash = (uint)depth * 2654435761u;
            for (int i = 0; i < length; i++) hash = (hash ^ (uint)values[i]) * 16777619u;
            return (int)(hash ^ hash >> 15);
        }

        private static bool SameValidatedKey(int[] key, int[] identity, int depth)
        {
            if (key.Length != identity.Length + 1 || key[identity.Length] != depth) return false;
            for (int i = 0; i < identity.Length; i++) if (key[i] != identity[i]) return false;
            return true;
        }

        private static bool SameKey(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The bundle index of an image array, or -1 for an array that is not one of them.
        private int lastIndex;
        private int IndexOf(byte[] image)
        {
            if (lastIndex < Count && images[lastIndex].Bytes == image) return lastIndex;
            for (int owner = 0; owner < Count; owner++)
                if (images[owner].Bytes == image) { lastIndex = owner; return owner; }
            return -1;
        }

        // A supplied basename is UTF-16 little endian. A null name denotes a
        // module loaded from bytes, with no physical file path.
        internal byte[] FileName(int owner) => images[owner].FileName;

        internal static BundleImages Single(byte[] image)
        {
            var images = new BundleImage[1];
            images[0] = new BundleImage(image, null);
            return new BundleImages(images, 1, 0);
        }

        internal static BundleImages Unpack(byte[] packed)
        {
            bool origins = packed.Length >= 8 && U32(packed, 0) == 0 && U32(packed, 4) == ModuleOrigins;
            int start = origins ? 8 : 0;
            int header = origins ? 8 : 4;
            // Validate every range and basename before copying any payload.
            int count = CountImages(packed, start, header, origins);
            if (count == 0) return null;
            var images = new BundleImage[count];
            int cursor = start;
            for (int owner = 0; owner < count; owner++)
            {
                int size = (int)U32(packed, (uint)cursor);
                int nameSize = origins ? (int)U32(packed, (uint)cursor + 4) : 0;
                cursor += header;
                byte[] image = Copy(packed, cursor, size);
                FrameworkBodies.Apply(image); // decision 0219: exact framework body replacements
                cursor += size;
                byte[] name = nameSize == 0 ? null : Copy(packed, cursor, nameSize);
                images[owner] = new BundleImage(image, name);
                cursor += nameSize;
            }
            return new BundleImages(images, count, packed.Length);
        }

        private static byte[] Copy(byte[] source, int start, int size)
        {
            var copy = new byte[size];
            for (int i = 0; i < size; i++) copy[i] = source[start + i];
            return copy;
        }

        private static int CountImages(byte[] packed, int cursor, int header, bool origins)
        {
            int count = 0;
            uint limit = (uint)packed.Length;
            while (cursor < packed.Length)
            {
                if (!Fits((uint)cursor, (uint)header, limit)) return 0;
                uint size = U32(packed, (uint)cursor);
                uint nameSize = origins ? U32(packed, (uint)cursor + 4) : 0;
                uint start = (uint)(cursor + header);
                if (size == 0 || !Fits(start, size, limit) || !Fits(start + size, nameSize, limit))
                    return 0;
                if (nameSize != 0 && !ValidFileName(packed, start + size, nameSize)) return 0;
                cursor = (int)(start + size + nameSize);
                count++;
            }
            return count;
        }

        private static bool ValidFileName(byte[] packed, uint start, uint size)
        {
            if ((size & 1) != 0) return false;
            if (size == 2 && U16(packed, start) == '.' ||
                size == 4 && U32(packed, start) == 0x002e002e) return false;
            for (uint offset = 0; offset < size; offset += 2)
            {
                uint unit = U16(packed, start + offset);
                if (unit == 0 || unit == '/' || unit == '\\' || unit == ':') return false;
            }
            return true;
        }
    }

    // A nominal wrapper keeps each byte array distinct in the image vector.
    internal sealed class BundleImage
    {
        internal readonly byte[] Bytes;
        internal readonly byte[] FileName;

        internal BundleImage(byte[] bytes, byte[] fileName)
        {
            Bytes = bytes;
            FileName = fileName;
        }
    }
}
