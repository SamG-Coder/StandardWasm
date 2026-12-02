# 0137 · Sized explicit slots, unrepresented explicit members and self-referential bases

Status: proposed in #329 lane A (Claude).

## Problem

The unchanged WinForms app stopped at `System.Threading.Lock::TryEnterSlow` IL 0x144, at
`ldsfld NativeRuntimeEventSource::Log`. Binding that static field registers the layout of
`NativeRuntimeEventSource` and, transitively, of every field type behind it. Three layouts in that
closure failed (#232, #329):

1. `System.Diagnostics.Tracing.EventDescriptor` is `[StructLayout(LayoutKind.Explicit, Size = 16)]`.
   It has overlapping fields from offset 0 to 16. The explicit-slot binder (Stage 100,
   `ExplicitSlotLayouts`) rejected every declared ClassSize.
2. `PropertyValue.Scalar` is reached through `TraceLoggingTypeInfo.propertyValueFactory`
   (`Func<object, PropertyValue>`). It is a union at offset 0 of `bool`, every integer and float
   width, `IntPtr`/`UIntPtr`, `Guid`, `DateTime`, `DateTimeOffset`, `TimeSpan` and `Decimal`. The
   binder rejected the whole type for its bool, native-integer and nested-struct members.
3. `NameInfo : ConcurrentSetItem<KeyValuePair<string, EventTags>, NameInfo>` names itself in its
   base's type arguments (CRTP). Reserving the base required the class's ID, and reserving the
   class required its base. The recursion ran until `MaxTypeDepth` (236) and returned -2. In the
   self-hosted compiler, a generic CRTP class overflowed the JS stack instead.
   `ConcurrentSetItem`'s constraint `where ItemType : ConcurrentSetItem<KeyType, ItemType>` is a
   class-type constraint. `BundleConstraints` handled interface constraints only and rejected every
   class constraint.

## Rule

### Declared sizes on explicit slots

`ExplicitSlotLayouts.Bind` accepts a declared ClassSize when it is no larger than the extent the
represented fields already occupy, rounded up to their largest width. Slots hold only field bytes,
so a larger size would add trailing bytes that a copy or byte view could observe. That remains -2.
`sizeof` already reads the declared size from metadata (`ManagedSizeOf`, `NativeValueLayouts`).
Disjoint explicit layouts keep decision 0105's sequential managed slots.

### Unrepresented explicit members

In an explicit layout, a member with no slot projection (a nested value type, a native integer or a
`bool`) is **unrepresented**. Its field entry reads as no storage, so copies and field enumerations
never treat it as a slot. `ObjectLayouts.FieldOrdinal` returns -2 for it, so every `ldfld`, `stfld`
or `ldflda` that names it is a located diagnostic. The other members keep their slots.

This is exact. Every managed access to an unrepresented member is diagnosed, so no managed write
reaches bytes outside the represented members, and those bytes are zero on the CLR as well. Copies,
defaults and represented-member reads therefore match the CLR. Byte views of explicit slot values
stay diagnosed as before.

### Self-referential bases

When `BundleLayouts.ReserveNew` reserves a class whose base is a generic instantiation, it arms
a self-base marker for that class's own `ReserveBase` read. A top-level base argument that is the
class itself becomes a unique placeholder ID above every layout ID (`ObjectLayouts.FirstPlaceholder`).
That argument is `CLASS TypeDef(row)`, or `GENERICINST CLASS TypeDef(row) n !0 … !n-1` for a
generic class. The base is reserved with the placeholder. Once the class is reserved after its
base, `ObjectLayouts.ReplaceArgument` rewrites the placeholder to the class's ID.

- The Wasm order is kept: the supertype is still declared before the subtype in the recursive
  type group.
- A placeholder exists only between the base read and the class reservation. Type predicates treat
  it as unknown, because it is not below `objects[0]`.
- Only the self class's own base read takes the placeholder. Bases reserved while its arguments
  resolve see a disarmed marker. A self reference nested inside another argument
  (`Base<List<Self>>`) still recurses to the depth limit and is -2.

### Class-type constraints

A constraint whose identity is not an interface is now checked by derivation. `T` satisfies
`where T : Base<…>` when a class in `T`'s parent chain matches the closed identity exactly. While
the base is being reserved, the CRTP placeholder satisfies only the base being reserved for it.

### `box T` on a closed reference type

`box !T` with a closed reference `T` was already lowered as `WidenReference`. Its result now keeps
the type `T` instead of `object`, so C#'s `box !T; callvirt Base::M` under a class constraint passes
the receiver check. A shared join of a boxed `T` and an interface value also verifies now. Stage 281
recorded that case as a diagnostic, and its expectation is updated.

## Evidence

Stage 433 is an ordinary .NET Standard 2.0 library with the EventDescriptor, Scalar, PropertyValue
and ConcurrentSet/NameInfo shapes, a generic CRTP class, and a non-CRTP class constraint. It matches
the x86 CLR in Node and Edge. Accesses to bool, native-integer, Guid and Decimal members are -2.

With these rules, the WinForms entry moves from `Lock.TryEnterSlow` IL 0x144 to IL 0x174.
