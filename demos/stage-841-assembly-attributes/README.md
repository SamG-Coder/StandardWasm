# Stage 841 · Assembly-level custom attributes

Run `npm run demo -- stage-841-assembly-attributes` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge.

ResourceManager reads `NeutralResourcesLanguageAttribute` through `Attribute.GetCustomAttributes(Assembly, Type, bool)`,
which trapped at @IL_0048 (#232 row #1414). [Decision 0229](../../docs/decisions/0229-assembly-custom-attributes.md)
builds assembly-level attributes from metadata:
- each bundled assembly's CustomAttribute rows, with their blobs read exactly;
- each attribute constructed through its real constructor and named property setters;
- the Attribute[] filtered by the requested type and its subclasses;
- IsDefined answered without constructing anything.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build:
- 6 value kernels must match and fire no trap: NeutralResourcesLanguageAttribute; a custom attribute with string, int,
  enum and Type fixed arguments and string, bool, long and enum named properties, plus a derived attribute; the derived
  class alone; an absent attribute; AmbiguousMatchException; IsDefined;
- `TrapObjectArrayArgument` must trap by name: an attribute with an `object[]` argument isn't constructed here.

The result is an `Attribute[]` where the CLR's is the requested type's array, so the fixture casts elements, not the
array.
