using PeLibrary;
using static PeLibrary.ObjectLayouts;

namespace PortableCompiler
{
    // One planner per compilation. Only actual managed allocations can
    // contribute a runtime class to a dispatcher.
    internal sealed class VirtualDispatch
    {
        private const int Function = 0, Owner = 1, Row = 2, Receiver = 3,
            Declared = 4, CallerOwner = 5, CallerRow = 6, CallerOffset = 7, Scanned = 8, Head = 9, ScannedBoxes = 10, RootTarget = 11,
            DescriptorText = 12, EnumGuard = 13, RootSlot = 14, ScannedAggregates = 15, StringArm = 16, ScannedArrays = 17, EnumState = 18, SiteWidth = 19;
        // EnumState: 0 until a site has been checked against boxed enums; EnumUnderlying when an enum box answers the slot
        // through its underlying primitive's body (BoxedEnums.DelegatesToUnderlying); EnumChecked otherwise.
        private const int EnumUnderlying = 1, EnumChecked = 2, EnumFormatted = 3, EnumFormattedText = 4;
        // EnumGuard: EnumGuardOnly sends every enum box to the site's trap; EnumGuardWithFormatters first sends each
        // formatted enum box to its formatter (Stage 900, root ToString), and any other enum box to the trap.
        private const int EnumGuardOnly = 1, EnumGuardWithFormatters = 2;

        // Stage 900: the synthesized enum formatters (set by MethodCompiler); null leaves every enum box trapped.
        internal EnumFormatters EnumFormatters;
        private const int Class = 0, Target = 1, Next = 2, BoxElement = 3, CaseWidth = 4;
        // BoxElement: 0 for a class, a primitive box's element (2..31), -1 - descriptor for an aggregate box whose own
        // body takes its payload cell, or DefaultBoxBase + descriptor for an aggregate box running an inherited
        // interface default body with the box itself as `this`.
        private const int DefaultBoxElement = 0x10000;
        // Swarm G4 (#232): ArrayArmBase + element is a primitive SZ array of that CLI element (its exact per-element Wasm
        // array type, PrimitiveArrayWasm) running SZArrayHelper's member for a generic collection interface.
        private const int ArrayArmBase = 0x8000;

        private readonly byte[] known = new byte[MaxClasses];
        private readonly int[] allocations = new int[MaxClasses];
        private readonly int capacity;
        private readonly RuntimeTypeCalls typeCalls;
        private int[] sites = new int[0];
        private int[] cases = new int[0];
        private int allocationsCount, sitesUsed, casesUsed = CaseWidth, boxes;
        // The underlying CLI elements of boxed enums (BoxedEnums: a tag's low bits).
        private int enumElements;
        private int primitiveArrays;
        private bool typeDescriptors, unsupportedRootReceiver, enumBoxes;
        // Decision 0196 (trapping mode, decision 0180): a site whose expansion fails with a located -2
        // keeps the cases that bound, and its dispatcher's fallthrough records the trap in
        // "\0trapMethod" before it traps. trapOrdinals[site / SiteWidth] is the trap's ordinal, or 0.
        internal MissingAssemblyStubs Traps;
        private int[] trapOrdinals = new int[0];

        internal bool HasTraps
        {
            get
            {
                for (int i = 0; i < trapOrdinals.Length; i++) if (trapOrdinals[i] != 0) return true;
                return false;
            }
        }

        // In trapping mode, records the site's located failure as a trap and returns true; the caller
        // then skips the receiver or site it could not expand. Otherwise false: the caller returns -2.
        // Stage 854 (#232): `category` (SiteTrapKinds) names the kind of receiver whose case failed, so the site trap's message says
        // which shape to fix when no single class layout can be named.
        private bool TrapSite(BundleImages bundle, int site, int category) => TrapSite(bundle, site, null, 0, category);

        // A case whose target is TrapTarget is a receiver type that failed at a trapped site (lane A, Stage 796). Its arm
        // stops at the site's trap. Cases are ordered children first, so it is tested before any base-class arm. Without
        // it, a dropped derived receiver would pass its base class's ref.test and run the base override silently.
        private const int TrapTarget = -1;

        // Decision 0196 for one receiver type: records the site trap (naming the type) and adds its trap case.
        // 1 when trapped, 0 when not trapping (the caller returns -2), or a negative status.
        private int TrapReceiver(BundleImages bundle, int site, int[] objects, int type)
        {
            if (!TrapSite(bundle, site, objects, type)) return 0;
            if (type < FirstClass || type - FirstClass >= objects[0] || ArrayElement(objects, type) != 0) return 1;
            int added = AddCase(site, type, TrapTarget, 0);
            return added < 0 ? added : 1;
        }

        // `receiver` (a class layout in `objects`, or 0) is the receiver type whose case failed; the trap message names it.
        private bool TrapSite(BundleImages bundle, int site, int[] objects, int receiver, int category = 0)
        {
            if (Traps == null) return false;
            // Expand revisits every site on each wave. A site already trapped keeps its ordinal (site traps are never
            // withdrawn), so skip AddSiteTrap's linear search over every recorded trap.
            if (site / SiteWidth < trapOrdinals.Length && trapOrdinals[site / SiteWidth] != 0) return true;
            bool named = objects != null && receiver >= FirstClass && receiver - FirstClass < objects[0] &&
                ArrayElement(objects, receiver) == 0;
            int ordinal = Traps.AddSiteTrap(bundle, sites[site + CallerOwner], sites[site + CallerRow],
                sites[site + CallerOffset], sites[site + Owner], sites[site + Row],
                named ? AssemblyOf(objects, receiver) : -1, named ? TypeDef(objects, receiver) : 0, category);
            if (ordinal == 0) return false;
            int index = site / SiteWidth;
            if (index >= trapOrdinals.Length)
            {
                var grown = new int[sites.Length / SiteWidth + 1];
                for (int i = 0; i < trapOrdinals.Length; i++) grown[i] = trapOrdinals[i];
                trapOrdinals = grown;
            }
            trapOrdinals[index] = ordinal;
            return true;
        }

        internal VirtualDispatch(int capacity, RuntimeTypeCalls typeCalls)
        {
            // Both a function and each type-test arm use at least one output byte.
            this.capacity = capacity;
            this.typeCalls = typeCalls;
        }

        internal int BindShape(BundleImages bundle, int[] objects, int[] declared, int shape, int arity,
            int[] signatures, int[] offsets, int[] owners, int[] rows, int[] contexts, int target)
        {
            int status = typeCalls.BindVirtualSlot(bundle, objects, declared[shape], signatures, offsets[target],
                owners[target], rows[target], -1, contexts[target] != 0);
            if (status < 0) return status;
            for (int argument = 1; argument < arity; argument++)
            {
                status = typeCalls.BindVirtualSlot(bundle, objects, declared[shape + 1 + argument],
                    signatures, offsets[target] + 1 + argument, owners[target], rows[target], argument, contexts[target] != 0);
                if (status < 0) return status;
            }
            return 0;
        }

        internal void AddAllocation(int type)
        {
            int index = type - FirstClass;
            if (index < 0 || known[index] != 0) return;
            known[index] = 1;
            allocations[allocationsCount++] = type;
        }

        // Decision 0110: whether any allocated class derives from CoreLib Type, MemberInfo or Module.
        internal bool AllocatesTypeSubclass(int[] objects)
        {
            for (int index = 0; index < allocationsCount; index++)
                if (DerivesFromKind(objects, allocations[index], RuntimeTypeMetadata.Type) ||
                    DerivesFromKind(objects, allocations[index], RuntimeTypeMetadata.Module)) return true;
            return false;
        }

        // #288: whether any allocated class derives from CoreLib's Assembly (a user subclass, which is
        // never the RuntimeAssembly descriptor).
        internal bool AllocatesAssemblySubclass(int[] objects)
        {
            for (int index = 0; index < allocationsCount; index++)
                if (DerivesFromKind(objects, allocations[index], RuntimeTypeMetadata.Assembly)) return true;
            return false;
        }

        internal void AddBox(int element)
        {
            if (BoxedEnums.IsTag(element))
            {
                enumBoxes = true;
                enumElements |= 1 << (element & BoxedEnums.ElementMask);
            }
            else boxes |= 1 << element;
        }
        internal void AddPrimitiveArray(int element) => primitiveArrays |= 1 << element;

        // Every produced evaluation-stack value is at the top on an incoming
        // edge. Special host objects without runtime identities leave the
        // root dispatch universe open.
        internal void ObserveReceiver(int type)
        {
            if (type == RuntimeTypeMetadata.Type) typeDescriptors = true;
            if (type == EventArgsReference || type == EventHandlerReference ||
                type == DelegateReference || type == SignatureTypes.Delegate || type == SignatureTypes.CharacterSpanCallback ||
                DelegateShapes.IsKey(type) ||
                type == RuntimeTypeMetadata.Module || type == RuntimeTypeMetadata.Assembly)
                unsupportedRootReceiver = true;
        }

        // rootSlot names the System.Object slot of a root receiver (RootObjectSlots, decision 0163).
        internal int Add(int function, int owner, int row, int receiver, int declared, int callerOwner, int callerRow, int pc,
            int rootSlot = RootObjectSlots.None)
        {
            for (int site = 0; site < sitesUsed; site += SiteWidth)
                if (sites[site + Owner] == owner && sites[site + Row] == row &&
                    sites[site + Receiver] == receiver && sites[site + Declared] == declared)
                    return sites[site + Function];

            if (sites.Length == 0)
            {
                sites = new int[capacity];
                cases = new int[capacity];
            }
            if (sitesUsed > sites.Length - SiteWidth) return -3;
            int at = sitesUsed;
            sitesUsed += SiteWidth;
            sites[at + Function] = function;
            sites[at + Owner] = owner;
            sites[at + Row] = row;
            sites[at + Receiver] = receiver;
            sites[at + Declared] = declared;
            sites[at + CallerOwner] = callerOwner;
            sites[at + CallerRow] = callerRow;
            sites[at + CallerOffset] = pc;
            sites[at + RootSlot] = rootSlot;
            return function;
        }

        internal int Expand(BundleImages bundle, int[] objects, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int functions, int[] location,
            MethodInstantiations instantiations, AggregateBoxPlan aggregates = null)
        {
            // #232 (build time): Expand runs on every wave of the fixed point and used to revisit every site. A site
            // that an earlier Expand left settled, with no allocation, box or aggregate box since and the same
            // flags, would only repeat idempotent work (TrapSite, a metadata test), so it is skipped.
            int flags = ExpandFlags();
            bool sameFlags = flags == expandedFlags;
            for (int site = 0; site < sitesUsed; site += SiteWidth)
            {
                if (sameFlags && site < expandedSites && Settled(objects, site, aggregates)) continue;
                int receiver = sites[site + Receiver], dispatcher = sites[site + Function];
                // Decision 0110: a widened descriptor has no Type subclass slot bodies to select.
                // Swarm G4 (#329): CoreLib's root Object.ToString is the exception. A descriptor answers it
                // with its display text (decision 0053, as root ToString sites already do), so the site gets
                // the descriptor arm (Write) ahead of the arms of any allocated Type subclass, which keeps
                // its own override. Every other slot on a descriptor receiver stays a located -2.
                if (typeCalls.DescriptorsWidened && IsDescriptorReference(objects, receiver) &&
                    sites[site + DescriptorText] == 0)
                {
                    int text = IsRootToString(bundle, sites[site + Owner], sites[site + Row]);
                    if (text < 0) return text;
                    if (text == 0)
                    {
                        // Lane G (decision 0180, #538): in trapping mode the site gets a located trap body.
                        CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                        if (!TrapSite(bundle, site, SiteTrapKinds.Descriptor)) return -2;
                        continue;
                    }
                    sites[site + DescriptorText] = 1;
                }
                if (receiver == ObjectReference)
                {
                    CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                    // Decision 0196: a boxed enum in reach is a located trap. Lane C2 (#329): the trap is
                    // limited to enum receivers. An enum box must reach neither a primitive box arm (those
                    // compare the box's element tag exactly, and an enum tag is never a primitive element)
                    // nor the root Object arm, which would print the integer instead of the CLR's enum name.
                    // EnumGuard puts a test for enum boxes ahead of the root arm; every other receiver keeps
                    // its own case. A host-object receiver (EventArgs, a delegate, Module, Assembly) has no
                    // arm and reaches the site's trap. The root and String arms stay (swarm G4, #453): the
                    // root arm tests the final zero-field `new object()` heap in its own recursion group and
                    // the String arm the string layout, so no host object can enter either one.
                    // Stage 900: at a root ToString site, enum boxes take their formatters' arms (EnumFormatters) when every
                    // boxed enum has one; the guard then only stops an enum without one (EnumGuardWithFormatters).
                    bool formatted = enumBoxes && EnumFormatters != null && EnumFormatters.Covers &&
                        sites[site + RootSlot] == RootObjectSlots.ToString;
                    if (unsupportedRootReceiver || enumBoxes && !formatted)
                    {
                        if (!TrapSite(bundle, site, unsupportedRootReceiver ? SiteTrapKinds.HostObject : SiteTrapKinds.EnumBox)) return -2;
                    }
                    if (enumBoxes) sites[site + EnumGuard] = formatted ? EnumGuardWithFormatters : EnumGuardOnly;
                    if (sites[site + RootTarget] == 0)
                    {
                        int root = MethodCompiler.BindVirtualBody(bundle, objects, ObjectReference, true, ObjectReference,
                            sites[site + Owner], sites[site + Row], owners, rows, contexts, bases, indices, arities, offsets, signatures, functions);
                        if (root == -2 && TrapSite(bundle, site, SiteTrapKinds.RootBody)) continue;
                        if (root < 0) return root;
                        if (root == functions) functions++;
                        sites[site + RootTarget] = root + 1;

                        int text = MethodCompiler.BindVirtualBody(bundle, objects, SignatureTypes.String, true, ObjectReference,
                            sites[site + Owner], sites[site + Row], owners, rows, contexts, bases, indices, arities, offsets, signatures, functions);
                        if (text == -2 && TrapSite(bundle, site, SiteTrapKinds.RootBody)) continue;
                        if (text < 0) return text;
                        if (text == functions) functions++;
                        int added = AddCase(site, SignatureTypes.String, text, 0);
                        if (added < 0) return added;
                    }
                }
                if (enumBoxes)
                {
                    // A boxed enum is not a boxed copy of its backing integer, and an interface slot that
                    // enums implement (IConvertible, IFormattable, ISpanFormattable, IComparable) has no
                    // enum body here: it is a located -2. In trapping mode only enum receivers trap. No arm
                    // of an interface site accepts an enum box: box arms compare the element tag exactly,
                    // and class arms test class layouts. So an enum box falls through to the site's trap,
                    // while primitives, strings and classes keep their cases.
                    int implements = BoxedEnums.Implements(bundle, objects, sites[site + Declared]);
                    if (implements < 0) return implements;
                    // #232: an IConvertible member that Enum implements as `Convert.ToX(GetValue())` (or GetTypeCode, the
                    // underlying type's code) gives exactly the underlying primitive's result, so the enum box takes
                    // that primitive's arm (BoxArm's underlying-element test) instead of the trap.
                    int delegates = implements > 0 && sites[site + EnumState] != EnumUnderlying
                        ? BoxedEnums.DelegatesToUnderlying(bundle, objects, sites[site + Declared], sites[site + Owner], sites[site + Row])
                        : 0;
                    if (delegates < 0) return delegates;
                    if (delegates > 0) sites[site + EnumState] = EnumUnderlying;
                    // Stage 901: ISpanFormattable.TryFormat on an enum box runs the enum formatters' TryFormat entry.
                    int formats = implements > 0 && delegates == 0 && sites[site + EnumState] != EnumFormatted &&
                        EnumFormatters != null && EnumFormatters.Covers
                        ? BoxedEnums.IsSpanTryFormat(bundle, objects, sites[site + Declared], sites[site + Owner], sites[site + Row])
                        : 0;
                    if (formats < 0) return formats;
                    if (formats > 0)
                    {
                        int required = EnumFormatters.RequireTryFormat(bundle, objects, sites[site + Function], owners, rows,
                            contexts, bases, indices, arities, offsets, signatures, ref functions);
                        if (required < 0 && required != -2) return required;
                        if (required == 0) sites[site + EnumState] = EnumFormatted;
                    }
                    // Stage 902: IFormattable.ToString(format, provider) on an enum box runs the formatters' text entry.
                    int texts = implements > 0 && delegates == 0 && formats == 0 && sites[site + EnumState] != EnumFormattedText &&
                        EnumFormatters != null && EnumFormatters.Covers
                        ? BoxedEnums.IsFormattableToString(bundle, objects, sites[site + Declared], sites[site + Owner], sites[site + Row])
                        : 0;
                    if (texts < 0) return texts;
                    if (texts > 0)
                    {
                        int required = EnumFormatters.RequireText(bundle, objects, sites[site + Function], owners, rows,
                            contexts, bases, indices, arities, offsets, signatures, ref functions);
                        if (required < 0 && required != -2) return required;
                        if (required == 0) sites[site + EnumState] = EnumFormattedText;
                    }
                    if (implements > 0 && sites[site + EnumState] != EnumUnderlying && sites[site + EnumState] != EnumFormatted &&
                        sites[site + EnumState] != EnumFormattedText)
                    {
                        CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                        if (!TrapSite(bundle, site, SiteTrapKinds.EnumBox)) return -2;
                    }
                    if (sites[site + EnumState] == 0) sites[site + EnumState] = EnumChecked;
                }
                if (receiver != ObjectReference && sites[site + StringArm] == 0 && IsInterface(objects, sites[site + Declared]))
                {
                    // Swarm G4 (#232, AppContextConfigHelper.GetInt16Config @128): a string reaches interface sites
                    // with no allocation in this module (literals, concatenation, CoreLib's own strings), so the class
                    // loop below never sees it. When String implements the site's interfaces ((IConvertible)data,
                    // (IComparable)o, IEnumerable<char>, IEquatable<string>), String's own implementation gets an
                    // arm, as the root String arm above does for Object slots. Without it a string fell through to
                    // the dispatcher's unreachable even in strict mode. A failure to bind is a located -2 (a trap in
                    // trapping mode), never an approximation.
                    sites[site + StringArm] = 1;
                    CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                    functions = ExpandString(bundle, objects, owners, rows, contexts, bases, indices, arities, offsets, signatures,
                        functions, instantiations, site);
                    if (functions < 0) return functions;
                }
                if (receiver != ObjectReference && primitiveArrays != sites[site + ScannedArrays] &&
                    IsInterface(objects, sites[site + Declared]))
                {
                    CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                    functions = ExpandPrimitiveArrays(bundle, objects, owners, rows, contexts, bases, indices, arities, offsets,
                        signatures, functions, instantiations, site);
                    if (functions < 0) return functions;
                }
                for (int index = sites[site + Scanned]; index < allocationsCount; index++)
                {
                    int type = allocations[index];
                    if (receiver != ObjectReference && ArrayElementKey(objects, type) != 0 &&
                        !SzArrayEnumeration.IsArrayInterface(objects, type, sites[site + Declared]))
                    {
                        // An array that implements the interface through SZArrayHelper with an element this compiler
                        // does not bind (a struct or enum array) reaches the site: a located -2, or this site's trap,
                        // never a silent fall-through to unreachable.
                        if (IsExactArrayList(objects, type, sites[site + Declared]) ||
                            IsExactArrayEnumerable(objects, type, sites[site + Declared]))
                        {
                            CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                            if (!TrapSite(bundle, site, SiteTrapKinds.ValueArray)) return -2;
                        }
                        continue;
                    }
                    int slotType = sites[site + Declared];
                    if (!SignatureTypes.Assignable(type, receiver, objects))
                    {
                        // Decision 0159: a class that implements the receiver interface only by generic
                        // variance (DogProducer : IProducer<Dog> reached as IProducer<Animal>) runs its
                        // implementation of the one variant-compatible instance it does implement.
                        CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                        int variantSlot = VariantInterfaceSlot(bundle, objects, type, receiver, slotType);
                        if (variantSlot == -2)
                        {
                            int trapped = TrapReceiver(bundle, site, objects, type);
                            if (trapped < 0) return trapped;
                            if (trapped > 0) continue;
                        }
                        if (variantSlot < 0) return variantSlot;
                        if (variantSlot == 0) continue;
                        slotType = variantSlot;
                    }
                    CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                    int shape = offsets[dispatcher];
                    int target = MethodCompiler.BindVirtualBody(bundle, objects, type, true, slotType,
                        sites[site + Owner], sites[site + Row], owners, rows, contexts, bases, indices,
                        arities, offsets, signatures, functions, instantiations);
                    // Decision 0196: in trapping mode this receiver type falls through to the site's trap.
                    if (target == -2)
                    {
                        int trapped = TrapReceiver(bundle, site, objects, type);
                        if (trapped < 0) return trapped;
                        if (trapped > 0) continue;
                    }
                    if (target < 0) return target;
                    // A target registered just now stays registered (and compiled) even if its case is dropped.
                    if (target == functions) functions++;
                    int signatureStatus = BindShape(bundle, objects, signatures, shape, arities[dispatcher], signatures, offsets,
                        owners, rows, contexts, target);
                    if (signatureStatus == -2)
                    {
                        int trapped = TrapReceiver(bundle, site, objects, type);
                        if (trapped < 0) return trapped;
                        if (trapped > 0) continue;
                    }
                    if (signatureStatus < 0) return signatureStatus;
                    if (slotType == sites[site + Declared]
                        ? !MethodCompiler.VirtualSignaturesMatch(arities, offsets, signatures, target,
                            signatures, shape, arities[dispatcher], type, objects)
                        : VariantSignaturesMatch(bundle, arities, offsets, signatures, target, shape, arities[dispatcher], type, objects) <= 0)
                    {
                        int trapped = TrapReceiver(bundle, site, objects, type);
                        if (trapped < 0) return trapped;
                        if (trapped > 0) continue;
                        return -2;
                    }
                    int added = AddCase(site, type, target, 0);
                    if (added < 0) return added;
                }
                sites[site + Scanned] = allocationsCount;
                if ((receiver == ObjectReference || IsInterface(objects, sites[site + Declared])) &&
                    WantedBoxes(site) != sites[site + ScannedBoxes])
                {
                    functions = ExpandBoxes(bundle, objects, owners, rows, contexts, bases, indices, arities,
                        offsets, signatures, functions, location, site);
                    if (functions < 0) return functions;
                }
                if (aggregates != null && (receiver == ObjectReference || IsInterface(objects, sites[site + Declared])) &&
                    aggregates.Count != sites[site + ScannedAggregates])
                {
                    functions = ExpandAggregateBoxes(bundle, objects, owners, rows, contexts, bases, indices, arities,
                        offsets, signatures, functions, location, site, aggregates);
                    if (functions < 0) return functions;
                }
            }
            // A flag that changed during this Expand leaves every site to be revisited next time.
            expandedFlags = ExpandFlags() == flags ? flags : -1;
            expandedSites = sitesUsed;
            return functions;
        }

        // The String arm of an interface site (swarm G4, #232): the functions count, or a status. A site whose interfaces
        // String does not implement is left unchanged.
        private int ExpandString(BundleImages bundle, int[] objects, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int functions, MethodInstantiations instantiations, int site)
        {
            int declared = sites[site + Declared], receiver = sites[site + Receiver], dispatcher = sites[site + Function];
            // The interface layouts' own record of whether String implements them (BundleLayouts.Complete). A bundle
            // without CoreLib has no String, so no interface is marked and no site gets an arm.
            if (!ObjectLayouts.IsStringInterface(objects, declared) ||
                receiver != declared && !ObjectLayouts.IsStringInterface(objects, receiver)) return functions;
            int target = MethodCompiler.BindVirtualBody(bundle, objects, SignatureTypes.String, true, declared,
                sites[site + Owner], sites[site + Row], owners, rows, contexts, bases, indices,
                arities, offsets, signatures, functions, instantiations);
            if (target < 0) return target == -2 && TrapSite(bundle, site, SiteTrapKinds.StringArm) ? functions : target;
            if (target == functions) functions++;
            int shape = offsets[dispatcher];
            int signatureStatus = BindShape(bundle, objects, signatures, shape, arities[dispatcher], signatures, offsets,
                owners, rows, contexts, target);
            if (signatureStatus < 0) return signatureStatus == -2 && TrapSite(bundle, site, SiteTrapKinds.StringArm) ? functions : signatureStatus;
            if (!MethodCompiler.VirtualSignaturesMatch(arities, offsets, signatures, target, signatures, shape, arities[dispatcher],
                SignatureTypes.String, objects))
                return TrapSite(bundle, site, SiteTrapKinds.StringArm) ? functions : -2;
            int added = AddCase(site, SignatureTypes.String, target, 0);
            return added < 0 ? added : functions;
        }

        // Swarm G4 (#232, ReadOnlyCollection<int> over int[]): the arms of an interface site for each allocated primitive SZ
        // array whose element the site's generic collection interface takes exactly. Each runs SZArrayHelper's member
        // (SzArrayEnumeration.Bind); a bind failure is a located -2, or a site trap in trapping mode.
        private int ExpandPrimitiveArrays(BundleImages bundle, int[] objects, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int functions, MethodInstantiations instantiations, int site)
        {
            int declared = sites[site + Declared], receiver = sites[site + Receiver], dispatcher = sites[site + Function];
            int pending = primitiveArrays & ~sites[site + ScannedArrays];
            sites[site + ScannedArrays] = primitiveArrays;
            if (!IsArrayCollectionInterface(objects, declared) || ArgumentCount(objects, declared) != 1) return functions;
            int argument = Argument(objects, declared, 0);
            if (!GenericScalar.IsScalar(argument)) return functions;
            int element = GenericScalar.Element(argument);
            if (element < PrimitiveArrayWasm.FirstElement || element >= PrimitiveArrayWasm.EndElement || (pending & (1 << element)) == 0)
                return functions;
            int vector = ArrayTypeRefs.Storage(element);
            if (!SzArrayEnumeration.IsArrayInterface(objects, vector, declared) ||
                receiver != declared && !SzArrayEnumeration.IsArrayInterface(objects, vector, receiver)) return functions;
            int target = MethodCompiler.BindVirtualBody(bundle, objects, vector, true, declared, sites[site + Owner], sites[site + Row],
                owners, rows, contexts, bases, indices, arities, offsets, signatures, functions, instantiations);
            if (target < 0) return target == -2 && TrapSite(bundle, site, SiteTrapKinds.PrimitiveArray) ? functions : target;
            if (target == functions) functions++;
            int shape = offsets[dispatcher];
            int signatureStatus = BindShape(bundle, objects, signatures, shape, arities[dispatcher], signatures, offsets,
                owners, rows, contexts, target);
            if (signatureStatus < 0) return signatureStatus == -2 && TrapSite(bundle, site, SiteTrapKinds.PrimitiveArray) ? functions : signatureStatus;
            if (!MethodCompiler.VirtualSignaturesMatch(arities, offsets, signatures, target, signatures, shape, arities[dispatcher],
                vector, objects))
                return TrapSite(bundle, site, SiteTrapKinds.PrimitiveArray) ? functions : -2;
            int added = AddCase(site, vector, target, ArrayArmBase + element);
            return added < 0 ? added : functions;
        }

        private int expandedFlags = -1, expandedSites;

        private int ExpandFlags() =>
            (enumBoxes ? 1 : 0) | (unsupportedRootReceiver ? 2 : 0) | (typeCalls.DescriptorsWidened ? 4 : 0);

        // True when revisiting `site` could change nothing: every allocation, box and aggregate box is scanned, a
        // root receiver's Object arm is bound, and no descriptor text decision is pending.
        private bool Settled(int[] objects, int site, AggregateBoxPlan aggregates)
        {
            int receiver = sites[site + Receiver];
            if (sites[site + Scanned] != allocationsCount) return false;
            if (receiver == ObjectReference && sites[site + RootTarget] == 0) return false;
            if (receiver != ObjectReference && sites[site + StringArm] == 0 && IsInterface(objects, sites[site + Declared])) return false;
            if (receiver != ObjectReference && primitiveArrays != sites[site + ScannedArrays] &&
                IsInterface(objects, sites[site + Declared])) return false;
            if (typeCalls.DescriptorsWidened && IsDescriptorReference(objects, receiver) && sites[site + DescriptorText] == 0)
                return false;
            if (receiver == ObjectReference || IsInterface(objects, sites[site + Declared]))
            {
                if (WantedBoxes(site) != sites[site + ScannedBoxes]) return false;
                if (enumBoxes && sites[site + EnumState] == 0) return false;
                if (aggregates != null && aggregates.Count != sites[site + ScannedAggregates]) return false;
            }
            return true;
        }

        // 1 when (owner, row) is CoreLib's Object.ToString, 0 otherwise, -1 for a malformed image.
        private static int IsRootToString(BundleImages bundle, int owner, int row)
        {
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            return RuntimeTypeMetadata.IsCoreObjectToString(image, heaps, layout, row) ? 1 : 0;
        }

        internal void ObserveReceiverDemand(ReceiverBodyDemand demand, int[] contexts)
        {
            for (int site = 0; site < sitesUsed; site += SiteWidth)
                if (sites[site + RootTarget] != 0) demand.Require(sites[site + RootTarget] - 1, contexts);
            for (int entry = CaseWidth; entry < casesUsed; entry += CaseWidth)
                if (cases[entry + Target] != TrapTarget) demand.Require(cases[entry + Target], contexts);
        }

        // Decision 0159: the interface layout through which `type` implements `receiver` by variance, 0 when
        // it does not, -2 when it does but not through exactly one instance of the slot's own interface.
        private static int VariantInterfaceSlot(BundleImages bundle, int[] objects, int type, int receiver, int declared)
        {
            if (!IsInterface(objects, receiver) || !HasArguments(objects, receiver) || IsValueType(objects, type) ||
                ArrayElementKey(objects, type) != 0) return 0;
            int[] wanted = BundleConstraints.LayoutIdentity(objects, receiver);
            int found = 0;
            for (int candidate = FirstClass; candidate - FirstClass < objects[0]; candidate++)
            {
                if (candidate == receiver || !IsInterface(objects, candidate) ||
                    AssemblyOf(objects, candidate) != wanted[0] || TypeDef(objects, candidate) != wanted[1] ||
                    !Implements(objects, type, candidate)) continue;
                int converts = BundleConstraints.VariantSame(bundle, objects, BundleConstraints.LayoutIdentity(objects, candidate), wanted, 0);
                if (converts < 0) return converts;
                if (converts == 0) continue;
                if (found != 0) return -2; // the CLR's choice among several variant matches is not modelled
                found = candidate;
            }
            // A slot declared on a base interface of the receiver would need its own variant instance.
            return found != 0 && declared != receiver ? -2 : found;
        }

        // Decision 0159: a variant implementation's signature may differ from the slot's only by reference
        // types the variance makes compatible. Results of the body flow out (body result assignable to the
        // slot's), arguments flow in (slot argument assignable to the body's); Wasm reference subtyping
        // accepts the call unchanged. Everything else must match exactly. 1 matches, 0 or -2 does not.
        private static int VariantSignaturesMatch(BundleImages bundle, int[] arities, int[] offsets, int[] signatures,
            int function, int shape, int arity, int actual, int[] objects)
        {
            int bound = offsets[function];
            if (arities[function] != arity || !SignatureTypes.Assignable(actual, signatures[bound + 1], objects)) return 0;
            int status = VariantPosition(bundle, signatures[bound], signatures[shape], objects);
            for (int arg = 2; arg <= arity && status > 0; arg++)
                status = VariantPosition(bundle, signatures[shape + arg], signatures[bound + arg], objects);
            return status;
        }

        // The same reference conversion the variance-aware cast proves (String to the CoreLib
        // interfaces it implements included), limited to types Wasm represents as references.
        private static int VariantPosition(BundleImages bundle, int from, int to, int[] objects)
        {
            if (from == to) return 1;
            // Lane C2 (#329): an array argument flows into an Object parameter (IdentityComparer, an
            // IEqualityComparer<object>, serving an IEqualityComparer<int[]> receiver). Every array is a Wasm GC
            // array, a subtype of eqref, which is how Object is represented, so the call is accepted unchanged.
            if (to == ObjectReference && BundleConstraints.IsArray(objects, from)) return 1;
            if (!IsVariantReference(from, objects) || !IsVariantReference(to, objects)) return 0;
            return BundleConstraints.ReferenceConverts(bundle, objects, from, to, 0);
        }

        private static bool IsVariantReference(int key, int[] objects)
        {
            if (key == ObjectReference || key == SignatureTypes.String) return true;
            return key >= FirstClass && key - FirstClass < objects[0] && !IsValueType(objects, key) &&
                ArrayElementKey(objects, key) == 0 && !DelegateShapes.IsKey(key);
        }

        private int ExpandBoxes(BundleImages bundle, int[] objects, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int functions, int[] location, int site)
        {
            int declared = sites[site + Declared], dispatcher = sites[site + Function];
            int wanted = WantedBoxes(site);
            int pending = wanted & ~sites[site + ScannedBoxes];
            bool root = declared == ObjectReference;
            var required = root ? null : new[] { AssemblyOf(objects, declared), TypeDef(objects, declared) };
            if (HasArguments(objects, declared))
            {
                sites[site + ScannedBoxes] = wanted;
                return functions;
            }
            for (int element = 2; element < 32; element++)
            {
                if ((pending & (1 << element)) == 0) continue;
                int primitive = GenericScalar.Key(element);
                if (!root)
                {
                    int implements = BundleConstraints.Implements(bundle, objects, primitive, required, 0);
                    if (implements < 0) return implements;
                    if (implements == 0) continue;
                }
                CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                var identity = new int[2];
                int found = BundleConstraints.FindPrimitive(bundle, primitive, identity);
                // Decision 0196: in trapping mode an unsupported box falls through to the site's trap.
                if (found == 0 && TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                if (found <= 0) return found < 0 ? found : -2;
                byte[] image = bundle.Get(identity[0]);
                var layout = new int[4];
                var heaps = new int[8];
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                int type = BundleLayouts.RegisterValue(bundle, image, layout, heaps, identity[0], identity[1], objects);
                if (type < 0) return type;
                if (!PrimitiveBoxing.HasPayloadField(objects, type, GenericScalar.Storage(primitive)))
                {
                    if (TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                    return -2;
                }
                var method = new int[3];
                int selected = root
                    ? VirtualSlots.SelectVirtualBody(bundle, objects, type, true, declared, sites[site + Owner],
                        sites[site + Row], method, exactValue: true)
                    : InterfaceSlots.SelectBody(bundle, objects, type, declared, sites[site + Owner],
                        sites[site + Row], method, primitiveMap: true);
                if (selected == -2 && TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                if (selected < 0) return selected;
                if (method[0] != identity[0])
                {
                    if (TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                    return -2;
                }
                int target = MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, method[0], method[1], type);
                if (target < 0)
                {
                    target = functions;
                    int registered = MethodCompiler.Register(bundle, image, layout, heaps, method[0], method[1],
                        type, owners, rows, contexts, bases, indices, arities, offsets, signatures,
                        objects, functions, allowVirtual: true, receiverOverride: type);
                    if (registered == -2 && TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                    if (registered < 0) return registered;
                    functions = registered;
                }
                int shape = offsets[dispatcher];
                int result = BindShape(bundle, objects, signatures, shape, arities[dispatcher], signatures, offsets,
                    owners, rows, contexts, target);
                if (result == -2 && TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                if (result < 0) return result;
                if (!MethodCompiler.VirtualSignaturesMatch(arities, offsets, signatures, target,
                    signatures, shape, arities[dispatcher], type, objects))
                {
                    if (TrapSite(bundle, site, SiteTrapKinds.PrimitiveBox)) continue;
                    return -2;
                }
                int added = AddCase(site, type, target, element);
                if (added < 0) return added;
            }
            sites[site + ScannedBoxes] = wanted;
            return functions;
        }

        // The primitive elements a site's box arms cover: every boxed primitive, and at an EnumUnderlying site also the
        // underlying elements of boxed enums, whose boxes take those arms.
        private int WantedBoxes(int site) => boxes | (sites[site + EnumState] == EnumUnderlying ? enumElements : 0);

        // Swarm G4 (#232): a value type that reachable code boxes (AggregateBoxPlan: List<T>.Enumerator, a Dictionary
        // enumerator, any closed generic struct) and that implements the site's interface gets an arm. The arm tests the
        // aggregate box and its canonical descriptor and calls the value type's own implementation with the box's cell as
        // the receiver. Interface method tables are bound for every boxed value type, wherever the box happens, so a box
        // that reached the interface by any route dispatches. A value type whose implementation cannot be bound falls
        // through to the site's trap in a trapping build (decision 0196) and stays a located -2 otherwise.
        private int ExpandAggregateBoxes(BundleImages bundle, int[] objects, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int functions, int[] location, int site,
            AggregateBoxPlan aggregates)
        {
            int declared = sites[site + Declared], dispatcher = sites[site + Function];
            // A root site (Object's ToString, Equals or GetHashCode on an Object-typed receiver) is answered for a
            // boxed value type only by that value type's own override. An inherited ValueType or Object body (reflection
            // over fields, GetType text) has no representation here, so that receiver reaches the site's trap.
            bool root = declared == ObjectReference;
            int count = root ? 0 : ArgumentCount(objects, declared);
            var required = new int[2 + count];
            if (!root)
            {
                required[0] = AssemblyOf(objects, declared);
                required[1] = TypeDef(objects, declared);
                for (int i = 0; i < count; i++) required[2 + i] = Argument(objects, declared, i);
            }
            for (int index = sites[site + ScannedAggregates]; index < aggregates.Count; index++)
            {
                int type = aggregates.Type(index);
                if (!root)
                {
                    int implements = BundleConstraints.Implements(bundle, objects, type, required, 0);
                    if (implements < 0) return implements;
                    if (implements == 0) continue;
                }
                CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                int valueOwner = AssemblyOf(objects, type);
                byte[] valueImage = bundle.Get(valueOwner);
                var valueLayout = new int[4];
                var valueHeaps = new int[8];
                if (CompressedTables.FindWithHeaps(valueImage, valueLayout, valueHeaps) < 0) return -1;
                if (!root && !Implements(objects, type, declared))
                {
                    // Value layouts load their interface map only when a call needs it (as constrained calls do).
                    int registered = BundleLayouts.RegisterInterfaces(bundle, valueImage, valueLayout, valueHeaps, valueOwner, type, objects);
                    if (registered < 0) return registered;
                }
                var method = new int[3];
                var inherits = new int[1];
                int selected = root
                    ? VirtualSlots.SelectVirtualBody(bundle, objects, type, true, declared, sites[site + Owner], sites[site + Row],
                        method, exactValue: true)
                    : InterfaceSlots.SelectBody(bundle, objects, type, declared, sites[site + Owner], sites[site + Row], method,
                        valueInherits: inherits);
                if (selected == -2 && inherits[0] != 0)
                {
                    // #232 (CsWin32's HWND inherits IHandle<HWND>'s `object? Wrapper => this`): the value type inherits the
                    // interface's default body, which the CLR runs with the box itself as `this`. Bind it as a class
                    // receiver binds a default (InterfaceSlots.SelectBody: context = the declaring interface).
                    int inherited = BindDefaultBody(bundle, objects, owners, rows, contexts, bases, indices, arities, offsets,
                        signatures, ref functions, site, declared, dispatcher);
                    if (inherited == -2) { TrapSite(bundle, site, SiteTrapKinds.ValueBody); continue; }
                    if (inherited < 0) return inherited;
                    int inheritedCase = AddCase(site, type, inherited, DefaultBoxElement + aggregates.Descriptor(index));
                    if (inheritedCase < 0) return inheritedCase;
                    continue;
                }
                if (selected == -2) { TrapSite(bundle, site, SiteTrapKinds.ValueBody); continue; }
                if (selected < 0) return selected;
                if (root && (method[0] != valueOwner || Owner(valueImage, valueHeaps, valueLayout, method[1], false) != TypeDef(objects, type)))
                {
                    TrapSite(bundle, site, SiteTrapKinds.ValueRoot);
                    continue;
                }
                // The value-location receiver variant of the body, keyed as ConstrainedValueCalls keys it: ~type for a
                // closed generic value type, -1 otherwise.
                int context = HasArguments(objects, type) ? ~type : -1;
                int target = MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, method[0], method[1], context);
                if (target < 0)
                {
                    byte[] image = bundle.Get(method[0]);
                    var layout = new int[4];
                    var heaps = new int[8];
                    if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                    target = functions;
                    int registered = MethodCompiler.Register(bundle, image, layout, heaps, method[0], method[1], context,
                        owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                        allowVirtual: true, receiverOverride: type);
                    if (registered == -2) { TrapSite(bundle, site, SiteTrapKinds.ValueBody); continue; }
                    if (registered < 0) return registered;
                    functions = registered;
                }
                int shape = offsets[dispatcher];
                if (signatures[offsets[target] + 1] != SignatureTypes.ValueLocation(type))
                {
                    TrapSite(bundle, site, SiteTrapKinds.ValueBody);
                    continue;
                }
                int result = BindShape(bundle, objects, signatures, shape, arities[dispatcher], signatures, offsets,
                    owners, rows, contexts, target);
                if (result == -2) { TrapSite(bundle, site, SiteTrapKinds.ValueBody); continue; }
                if (result < 0) return result;
                if (!MethodCompiler.VirtualSignaturesMatch(arities, offsets, signatures, target,
                    signatures, shape, arities[dispatcher], SignatureTypes.ValueLocation(type), objects))
                {
                    TrapSite(bundle, site, SiteTrapKinds.ValueBody);
                    continue;
                }
                int added = AddCase(site, type, target, -1 - aggregates.Descriptor(index));
                if (added < 0) return added;
            }
            sites[site + ScannedAggregates] = aggregates.Count;
            return functions;
        }

        // The interface's own default body for the site's slot, registered with the declaring interface as its context
        // and receiver, as a class receiver's selected default is: the function index, or -2 when its signature cannot
        // serve the site.
        private int BindDefaultBody(BundleImages bundle, int[] objects, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, ref int functions, int site,
            int declared, int dispatcher)
        {
            int owner = sites[site + Owner], row = sites[site + Row];
            int target = MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, owner, row, declared);
            if (target < 0)
            {
                byte[] image = bundle.Get(owner);
                var layout = new int[4];
                var heaps = new int[8];
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                int registered = MethodCompiler.Register(bundle, image, layout, heaps, owner, row, declared,
                    owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions, allowVirtual: true);
                if (registered < 0) return registered;
                target = functions;
                functions = registered;
            }
            int shape = offsets[dispatcher];
            int result = BindShape(bundle, objects, signatures, shape, arities[dispatcher], signatures, offsets,
                owners, rows, contexts, target);
            if (result < 0) return result;
            return MethodCompiler.VirtualSignaturesMatch(arities, offsets, signatures, target, signatures, shape,
                arities[dispatcher], declared, objects) ? target : -2;
        }

        private int AddCase(int site, int type, int target, int element)
        {
            if (casesUsed > cases.Length - CaseWidth) return -3;
            // Parent layouts always precede children. Test children first.
            int prior = 0;
            int next = sites[site + Head];
            while (next != 0 && cases[next + Class] > type)
            {
                prior = next;
                next = cases[next + Next];
            }
            int entry = casesUsed;
            casesUsed += CaseWidth;
            cases[entry + Class] = type;
            cases[entry + Target] = target;
            cases[entry + Next] = next;
            cases[entry + BoxElement] = element;
            if (prior == 0) sites[site + Head] = entry;
            else cases[prior + Next] = entry;
            return 0;
        }

        internal int Write(byte[] code, int[] bodyOffsets, int[] sizes, int[] arities, int[] offsets,
            int[] signatures, int[] objects, int length, int hostImports, int[] location, RuntimeReflectionPlan reflection,
            PrimitiveArrayWasm arrayHeaps, int trapGlobal)
        {
            int boxLayout = boxes == 0 && enumElements == 0 ? 0 : PrimitiveBoxing.FindLayout(objects);
            for (int site = 0; site < sitesUsed; site += SiteWidth)
            {
                int function = sites[site + Function], arity = arities[function];
                CompileLocation.Set(location, sites[site + CallerOwner], sites[site + CallerRow], sites[site + CallerOffset]);
                bodyOffsets[function] = length;
                if (code.Length - length < 3) return -3;
                code[length++] = 0; // no additional locals
                // Lane C2 (#329): an enum box reaches the site's trap before any arm, the root arm included.
                // A site with only the guard is trapped, so its ordinal is never 0. Stage 900: formatted enum boxes first
                // take their formatters; the guard then stops any other enum box, recording the trap when there is one.
                if (sites[site + EnumGuard] != 0)
                {
                    int enumLayout = PrimitiveBoxing.FindLayout(objects);
                    if (enumLayout == 0) return -1; // an enum box always registers the primitive box layout
                    if (sites[site + EnumGuard] == EnumGuardWithFormatters)
                    {
                        length = EnumFormatters.WriteToStringArm(code, length, enumLayout);
                        if (length < 0) return length;
                    }
                    if (code.Length - length < 48) return -3;
                    int guardOrdinal = site / SiteWidth < trapOrdinals.Length ? trapOrdinals[site / SiteWidth] : 0;
                    length = VirtualDispatchWasm.EnumGuard(code, length, enumLayout, guardOrdinal, trapGlobal);
                }
                // Stage 901: an enum box at ISpanFormattable.TryFormat runs the enum formatters' entry.
                if (sites[site + EnumState] == EnumFormatted)
                {
                    length = EnumFormatters.WriteTryFormatArm(code, length, PrimitiveBoxing.FindLayout(objects), arity);
                    if (length < 0) return length;
                }
                // Stage 902: an enum box at IFormattable.ToString runs the formatters' text entry.
                if (sites[site + EnumState] == EnumFormattedText)
                {
                    length = EnumFormatters.WriteTextArm(code, length, PrimitiveBoxing.FindLayout(objects), arity);
                    if (length < 0) return length;
                }
                if (sites[site + DescriptorText] != 0)
                {
                    // A descriptor is never a class instance, so this arm and the class arms are disjoint.
                    if (code.Length - length < 32) return -3;
                    length = VirtualDispatchWasm.DescriptorArm(code, length, reflection);
                }
                for (int entry = sites[site + Head]; entry != 0; entry = cases[entry + Next])
                {
                    int type = cases[entry + Class], target = cases[entry + Target];
                    if (target == TrapTarget)
                    {
                        if (code.Length - length < 40) return -3;
                        length = VirtualDispatchWasm.TrapArm(code, length, type, trapOrdinals[site / SiteWidth], trapGlobal);
                        continue;
                    }
                    int element = cases[entry + BoxElement], armBytes = element == 0 ? 26 : element < 0 || element >= ArrayArmBase ? 64 : 96;
                    if (code.Length - length < 2 || arity > (code.Length - length - 2) / 6 ||
                        code.Length - length - 2 - arity * 6 < armBytes) return -3;
                    int receiver = Representation(objects, signatures[offsets[target] + 1]);
                    length = element == 0
                        ? VirtualDispatchWasm.Arm(code, length, type, receiver, hostImports + target, arity)
                        : element < 0
                        ? AggregateBoxing.DispatchArm(code, length, AggregateBoxing.FindLayout(objects), -1 - element, hostImports + target, arity)
                        : element >= ArrayArmBase && element < DefaultBoxElement
                        ? VirtualDispatchWasm.ArmHeap(code, length, element - ArrayArmBase, receiver, hostImports + target, arity, arrayHeaps)
                        : element >= DefaultBoxElement
                        ? AggregateBoxing.DefaultBodyArm(code, length, AggregateBoxing.FindLayout(objects), element - DefaultBoxElement,
                            hostImports + target, arity)
                        : VirtualDispatchWasm.BoxArm(code, length, boxLayout, element, type, hostImports + target, arity,
                            sites[site + EnumState] == EnumUnderlying);
                }

                if (sites[site + RootTarget] != 0)
                {
                    if (code.Length - length < 64) return -3;
                    int root = hostImports + sites[site + RootTarget] - 1;
                    if (typeDescriptors)
                    {
                        // ToString answers with the descriptor's display name. RuntimeType overrides Equals
                        // with `obj == this` and GetHashCode with RuntimeHelpers.GetHashCode(this), which are
                        // exactly Object's own bodies, so a descriptor (one canonical reference per type,
                        // decision 0110) runs the root body: reference equality and the identity hash
                        // (swarm G4, #453).
                        length = sites[site + RootSlot] == RootObjectSlots.ToString
                            ? VirtualDispatchWasm.DescriptorArm(code, length, reflection)
                            : VirtualDispatchWasm.DescriptorRootArm(code, length, reflection, root, arity);
                    }
                    length = VirtualDispatchWasm.ArmHeap(code, length, WasmBinary.RootObjectHeap, ObjectReference, root, arity);
                    for (int element = PrimitiveArrayWasm.FirstElement; element < PrimitiveArrayWasm.EndElement; element++)
                    {
                        if ((primitiveArrays & (1 << element)) == 0) continue;
                        if (code.Length - length < 26) return -3;
                        // Every CLI primitive vector inherits Object.ToString.
                        length = VirtualDispatchWasm.ArmHeap(code, length, element, ObjectReference, root, arity, arrayHeaps);
                    }
                }

                // The caller checked null. The fixed point covers reachable
                // managed allocations and boxes with supported slot bodies,
                // including objects that crossed an export (decision 0143).
                // Only a receiver forged by a foreign Wasm instance with
                // canonically equal types reaches this fail-fast trap.
                // Decision 0196: a trapped site's unsupported receivers also end here, naming the trap.
                int ordinal = site / SiteWidth < trapOrdinals.Length ? trapOrdinals[site / SiteWidth] : 0;
                if (ordinal != 0)
                {
                    if (code.Length - length < 16) return -3;
                    length = BranchWasm.Const(code, length, ordinal);
                    code[length++] = 0x24; // global.set "\0trapMethod"
                    length = WasmBinary.Unsigned(code, length, trapGlobal);
                }
                if (code.Length - length < 2) return -3;
                code[length++] = 0x00; // unreachable
                code[length++] = 0x0b; // end
                sizes[function] = length - bodyOffsets[function];
            }
            return length;
        }
    }
}
