# 0229 · Assembly-level custom attributes from metadata

Status: accepted for #329 lane A (Stage 841, #232 row #1414). Claude (lane A) wrote it. It builds on the canonical Assembly
objects (RuntimeReflectionPlan.Slots), descriptor globals (decisions 0110 and 0188) and decision 0221's check traps.

## Problem

ResourceManager's constructor reads `NeutralResourcesLanguageAttribute`, and `SatelliteContractVersionAttribute` for a
satellite lookup, through `Attribute.GetCustomAttributes(Assembly, Type, bool)`. That method checks its arguments, then
runs `(Attribute[])element.GetCustomAttributes(attributeType, inherit)`. RuntimeAssembly's override parses the
CustomAttribute table through the runtime's metadata import and returns an `attributeType[]`; the CLR's array covariance
lets the caller view it as Attribute[]. It trapped at @IL_0048. Here an Assembly value is its slot's canonical object and
Wasm arrays are invariant.

## Decision

- CoreLib's `callvirt Assembly::GetCustomAttributes(Type, bool)` lowers to `AssemblyAttributesCall`:
  `[Assembly, Type, bool] -> [Attribute[]]`. The `castclass Attribute[]` that follows becomes a Nop, because the record
  already produces that exact vector.
- `callvirt Assembly::IsDefined(Type, bool)` lowers to `AssemblyAttributeDefined`: `[Assembly, Type, bool] -> [bool]`.
- Both call module functions written at module end from what discovery bound: every assembly-level attribute of every
  bundled assembly, in metadata order.
  - The assembly is matched by reference against each slot's canonical Assembly object.
  - The requested type matches an attribute whose class, or a base class, is that type. CoreLib has already thrown
    ArgumentException unless the requested type is Attribute or derives from it, so an interface can't be requested.
    `inherit` is ignored for assemblies, as on the CLR.
  - GetCustomAttributes counts the matches, then constructs them into a new Attribute[]: each is allocated, its real
    constructor runs with the blob's fixed arguments, then each named property is set through its setter.
  - IsDefined only reports whether something matches. It constructs nothing, as on the CLR, so it is exact even for an
    attribute this build can't construct.
- Blob values are read exactly (ECMA-335 II.23.3). The width comes from the element type in the constructor's own
  signature, or from the named argument's FieldOrPropType; an enum has its underlying width. Supported values:
  - bool, char, the integer and floating types;
  - string, including null;
  - enums;
  - System.Type. The parameter may be the descriptor type or CoreLib's Type class, which holds descriptors (decision
    0110). The serialized type name must be a non-nested, non-generic class that resolves to exactly one TypeDef in the
    bundle, matched by assembly simple name when the name has one; its descriptor is published.
- Attribute classes are registered as allocations, so virtual dispatch includes their overrides.

## What traps

An attribute that can't be constructed keeps its class in the table, so a request that matches it traps, naming the
first call site's check trap; it never yields a shorter array. That covers:
- an object or array argument;
- a named field (only properties are set here);
- a type name that is nested, generic, missing from the bundle or ambiguous;
- a constructor or setter whose signature isn't a plain instance signature over those element types.

Two limits are outside this decision:
- The result is an `Attribute[]`. The CLR's array is an `attributeType[]`, so casting the result to a derived attribute
  array (`(TagAttribute[])`) traps: an explicit covariant-vector trap, decision 0218 amendment. Cast the elements instead.
- A Type-typed property getter on an attribute (`get_Owner` returning its Type field) is a separate unsupported site.

## Verification

`npm run demo -- stage-841-assembly-attributes` runs 7 kernels on the x86 CLR 10.0.10 and compares Node and Edge:
- NeutralResourcesLanguageAttribute;
- a custom attribute with string, int, enum and Type fixed arguments and string, bool, long and enum named properties,
  plus a derived attribute sharing its base, read through `Attribute.GetCustomAttributes`;
- GetCustomAttribute of the derived class; an absent attribute; AmbiguousMatchException for two matches; IsDefined;
- `TrapObjectArrayArgument`: an object[] argument must trap by name.

Stage 840 (ResourceManager.GetString) now gets past ManifestBasedResourceGroveler's attribute lookup and the manifest
resource stream (Swarm G4's AssemblyDescriptorSlot and Type-null comparisons, in the same commit). It stops at the
`Unsafe.ReadUnaligned` placeholder that BinaryReader reaches through `MemoryMarshal.Read<T>`.
