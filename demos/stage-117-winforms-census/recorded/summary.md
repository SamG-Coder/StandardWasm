# WinForms blocker census

Entry `WinFormsReference.Program::Main`. Reached 28344 methods (27102 with IL), 1695 instantiated types, 2867 initialized types, 2048 virtual slots, 0 unresolved references.

Whole-program verdict from `Program.Main`: status -2 at [System.Private.CoreLib, MethodDef 2591, IL 0x003e] (instance field ldflda: `System.String::_firstChar`).

| Compiler verdict | Methods |
| --- | ---: |
| judged | 27102 |
| compiles | 5729 |
| blockedInOwnBody | 1420 |
| blockedInClosure | 5216 |
| exportAbiNoVerdict | 7537 |
| openGenericNoVerdict | 643 |
| virtualExportNoVerdict | 6557 |
| notJudged | 1242 |

## Blocker categories by reached methods whose own body stops there

| Category | Methods |
| --- | ---: |
| static constructor body/header | 577 |
| virtual dispatch (receiver not proven exact) | 100 |
| call (linked target or signature) | 77 |
| value-type instance call (managed receiver address) | 75 |
| method-level: no distinguishing signature or local type | 68 |
| opcode: ldloca.s | 49 |
| generic method instantiation | 46 |
| instance field ldflda | 40 |
| method-level: reference type | 37 |
| exception filter | 27 |
| opcode: stloc.1 | 24 |
| opcode: castclass | 22 |
| member of generic type | 21 |
| method-level: declaring reference type | 21 |
| value-type newobj | 21 |
| callvirt (linked target or signature) | 19 |
| opcode: isinst | 19 |
| opcode: stloc.s | 18 |
| opcode: stloc.0 | 14 |
| delegate target (ldftn) | 11 |
| static field | 10 |
| explicit-layout field | 9 |
| opcode: ldloc.s | 9 |
| call to runtime internal call | 8 |
| opcode: stloc.2 | 8 |
| ldtoken (runtime handles) | 7 |
| method-level: value type | 6 |
| opcode: stloc.3 | 6 |
| static field with type initializer | 6 |
| opcode: starg.s | 5 |
| interface dispatch | 4 |
| opcode: ldelema | 4 |
| opcode: ret | 4 |
| opcode: sizeof | 4 |
| instance field stfld | 3 |
| method-level: Span<T> / ReadOnlySpan<T> | 3 |
| method-level: generic reference-type instantiation | 3 |
| opcode: ldarga.s | 3 |
| method-level: array type | 2 |
| method-level: primitive Char& modreq(System.Runtime.InteropServices.InAttribute) | 2 |

## Blocker categories by reached methods whose compile stops there first (own or closure)

| Category | Methods |
| --- | ---: |
| instance field stfld | 1859 |
| static constructor body/header | 577 |
| generic method instantiation | 444 |
| instance field ldflda | 420 |
| value-type instance call (managed receiver address) | 329 |
| call (linked target or signature) | 320 |
| virtual dispatch (receiver not proven exact) | 304 |
| opcode: ldloca.s | 256 |
| opcode: stloc.1 | 205 |
| member of generic type | 148 |
| value-type newobj | 144 |
| method-level: no distinguishing signature or local type | 130 |
| opcode: stloc.0 | 111 |
| exception filter | 105 |
| opcode: isinst | 94 |
| opcode: ldloc.s | 91 |
| callvirt (linked target or signature) | 80 |
| opcode: stloc.s | 78 |
| runtime internal call | 73 |
| opcode: castclass | 72 |
| opcode: ldelema | 68 |
| value-type field ldflda | 68 |
| opcode: constrained. | 55 |
| static field with type initializer | 55 |
| opcode: ldarga.s | 47 |
| method-level: reference type | 39 |
| opcode: stloc.3 | 35 |
| opcode: stobj | 32 |
| static field | 31 |
| opcode: calli | 26 |
| opcode: ret | 26 |
| method-level: Span<T> / ReadOnlySpan<T> | 22 |
| opcode: stloc.2 | 22 |
| value-type field stfld | 22 |
| method-level: declaring reference type | 21 |
| delegate target (ldftn) | 20 |
| call to runtime internal call | 16 |
| method-level: primitive Interop/Winsock/WSAData | 16 |
| explicit-layout field | 15 |
| ldtoken (runtime handles) | 15 |

## Method-level suspects

Types and static features of method-level failures that occur in no reached method whose own body fully lowered (compiles or blocked only in a callee).

| Failed methods | Kind | Type |
| ---: | --- | --- |
| 538 | static constructor | `feature: static constructor` |
| 9 | declaring reference type | `declaring System.Net.NetworkStreamWrapper` |
| 8 | reference type | `System.Reflection.RuntimeAssembly` |
| 7 | reference type | `System.Net.FtpControlStream` |
| 7 | declaring reference type | `declaring Microsoft.Win32.SafeHandles.SafeCertContextHandle` |
| 5 | reference type | `Microsoft.Win32.SafeHandles.SafeCertContextHandle` |
| 4 | reference type | `Microsoft.Win32.SafeHandles.SafeCertStoreHandle` |
| 4 | value type | `System.Diagnostics.Tracing.EventSource/EventData` |
| 4 | reference type | `System.Net.Sockets.NetworkStream` |
| 3 | Span<T> / ReadOnlySpan<T> | `System.ReadOnlySpan`1<Char>&` |
| 3 | declaring reference type | `declaring System.Security.Cryptography.X509Certificates.CertificatePal` |
| 2 | primitive Char& modreq(System.Runtime.InteropServices.InAttribute) | `Char& modreq(System.Runtime.InteropServices.InAttribute)` |
| 2 | primitive Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller/Native | `Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller/Native` |
| 2 | primitive Interop/Winsock/WSAData | `Interop/Winsock/WSAData` |
| 2 | reference type | `System.Enum` |
| 2 | reference type | `System.Net.CommandStream` |
| 2 | array type | `System.Net.CommandStream/PipelineEntry[]` |
| 2 | enum | `System.Net.FtpWebRequest/RequestStage` |
| 2 | reference type | `System.Net.ReceiveState` |
| 2 | reference type | `System.Net.TimerThread/Timer` |
| 2 | generic value-type instantiation | `System.Runtime.InteropServices.Marshalling.SafeHandleMarshaller`1/ManagedToUnmanagedIn<Microsoft.Win32.SafeHandles.SafeCertStoreHandle>` |
| 2 | declaring type | `declaring Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller` |
| 2 | declaring reference type | `declaring System.Net.FtpDataStream` |
| 2 | declaring reference type | `declaring System.Reflection.Emit.RuntimeAssemblyBuilder` |
| 1 | pinned local | `Byte[] pinned` |
| 1 | primitive Interop/Advapi32/MARSHALLED_UNICODE_STRING | `Interop/Advapi32/MARSHALLED_UNICODE_STRING` |
| 1 | primitive Interop/Crypt32/CertContextPropId | `Interop/Crypt32/CertContextPropId` |
| 1 | primitive Interop/Crypt32/CertControlStoreFlags | `Interop/Crypt32/CertControlStoreFlags` |
| 1 | primitive Interop/Crypt32/CertControlStoreType | `Interop/Crypt32/CertControlStoreType` |
| 1 | primitive Interop/Crypt32/CertEncodingType | `Interop/Crypt32/CertEncodingType` |
| 1 | primitive Interop/Crypt32/CertNameFlags | `Interop/Crypt32/CertNameFlags` |
| 1 | primitive Interop/Crypt32/CertNameStringType | `Interop/Crypt32/CertNameStringType` |
| 1 | primitive Interop/Crypt32/CertNameType | `Interop/Crypt32/CertNameType` |
| 1 | primitive Interop/Crypt32/DATA_BLOB | `Interop/Crypt32/DATA_BLOB` |
| 1 | primitive Interop/LUID | `Interop/LUID` |
| 1 | primitive Interop/Winsock/IPv6MulticastRequest | `Interop/Winsock/IPv6MulticastRequest` |
| 1 | primitive Interop/Winsock/IPv6MulticastRequest/Marshaller/Native | `Interop/Winsock/IPv6MulticastRequest/Marshaller/Native` |
| 1 | reference type | `Microsoft.Win32.SafeHandles.SafeCertContextHandleWithKeyContainerDeletion` |
| 1 | generic value-type instantiation | `System.BufferScope`1<Byte>` |
| 1 | generic reference-type instantiation | `System.Collections.Generic.IEnumerator`1<Int32>` |

## Top blocker sites

| Blocks | Site | IL | Category | Operand |
| ---: | --- | --- | --- | --- |
| 1848 | `System.Buffers.ProbabilisticWithAsciiCharSearchValues`1::.ctor` (System.Private.CoreLib#14991) | IL_002b | instance field stfld | `System.Buffers.ProbabilisticWithAsciiCharSearchValues`1::_map` |
| 186 | `System.String::GetRawStringData` (System.Private.CoreLib#2517) | IL_0001 | instance field ldflda | `System.String::_firstChar` |
| 121 | `System.Enum::TryFormatUnconstrained` (System.Private.CoreLib#1296) | IL_0045 | generic method instantiation | `System.Enum::TryFormatPrimitiveDefault` |
| 121 | `System.String::IndexOf` (System.Private.CoreLib#2678) | IL_0001 | instance field ldflda | `System.String::_firstChar` |
| 72 | `System.ComAwareWeakReference::ObjectToComWeakRef` (System.Private.CoreLib#884) | IL_000d | generic method instantiation | `System.Runtime.CompilerServices.ObjectHandleOnStack::Create` |
| 58 | `System.Globalization.CalendarData::LoadCalendarDataFromSystemCore` (System.Private.CoreLib#13131) | IL_0070 | call (linked target or signature) | `System.Globalization.CalendarData::InsertOrSwapOverride` |
| 54 | `System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference` (System.Private.CoreLib#31670) | IL_0001 | generic method instantiation | `System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference` |
| 47 | `System.Runtime.Versioning.FrameworkName::.ctor` (System.Private.CoreLib#19845) | IL_0029 | opcode: stloc.1 | `` |
| 47 | `System.Runtime.CompilerServices.ConditionalWeakTable`2/Container::Finalize` (System.Private.CoreLib#33383) | IL_00b4 | value-type instance call (managed receiver address) | `System.Runtime.DependentHandle::Dispose` |
| 44 | `System.Threading.ThreadBlockingInfo/Scope::Dispose` (System.Private.CoreLib#16799) | IL_0009 | value-type field ldflda | `System.Threading.ThreadBlockingInfo/Scope::_blockingInfo` |
| 43 | `System.Diagnostics.Tracing.EventSource::WriteMultiMerge` (System.Private.CoreLib#39794) | IL_008c | opcode: ldloc.s | `` |
| 43 | `System.Diagnostics.Tracing.PropertyValue::GetFactory` (System.Private.CoreLib#40364) | IL_000b | call (linked target or signature) | `System.Type::op_Equality` |
| 42 | `System.Drawing.Internal.SystemColorTracker::CleanOutBrokenLinks` (System.Drawing.Common#1753) | IL_006a | opcode: ldelema | `System.WeakReference`1` |
| 40 | `Windows.Win32.UI.Controls.ToolInfoWrapper`1::.ctor` (System.Windows.Forms.Primitives#5361) | IL_0021 | value-type instance call (managed receiver address) | `Windows.Win32.UI.Controls.ToolInfoWrapper`1::.ctor` |
| 37 | `System.Drawing.Font::Dispose` (System.Drawing.Common#424) | IL_0031 | exception filter | `` |
| 37 | `System.Runtime.InteropServices.MemoryMarshal::AsBytes` (System.Private.CoreLib#31673) | IL_002f | value-type newobj | `System.ReadOnlySpan`1::.ctor` |
| 32 | `System.Collections.Concurrent.ConcurrentDictionary`2::AreAllBucketsEmpty` (System.Collections.Concurrent#234) | IL_0012 | member of generic type | `System.Span`1::op_Implicit` |
| 32 | `System.Guid::.ctor` (System.Private.CoreLib#5179) | IL_0029 | opcode: stobj | `System.Guid` |
| 30 | `System.Runtime.CompilerServices.RuntimeHelpers::TryGetHashCode` (System.Private.CoreLib#33043) | method | runtime internal call | `` |
| 28 | `Interop/User32::TranslateMessage` (Microsoft.Win32.SystemEvents#153) | IL_0001 | opcode: stloc.0 | `` |
| 28 | `System.Activator::CreateInstance` (System.Private.CoreLib#3076) | IL_0019 | callvirt (linked target or signature) | `System.RuntimeType::CreateInstanceOfT` |
| 28 | `System.ComAwareWeakReference::ComWeakRefToObject` (System.Private.CoreLib#881) | IL_0008 | generic method instantiation | `System.Runtime.CompilerServices.ObjectHandleOnStack::Create` |
| 24 | `Windows.Win32.PInvokeCore::SystemParametersInfo` (System.Private.Windows.Core#77) | method | method-level: no distinguishing signature or local type | `` |
| 22 | `System.String::Join` (System.Private.CoreLib#2602) | IL_0010 | member of generic type | `System.ReadOnlySpan`1::op_Implicit` |
| 22 | `System.Runtime.InteropServices.Marshal::GetExceptionForHRInternal` (System.Private.CoreLib#31469) | IL_0006 | generic method instantiation | `System.Runtime.CompilerServices.ObjectHandleOnStack::Create` |
| 22 | `System.Security.Cryptography.OidLookup::InitializeLookupDictionaries` (System.Security.Cryptography#2928) | IL_000a | opcode: ldloca.s | `` |
| 21 | `System.Net.NetEventSource::Format` (System.Net.Sockets#176) | IL_00c4 | member of generic type | `System.ReadOnlySpan`1::op_Implicit` |
| 21 | `System.Threading.Tasks.Task/ContingentProperties::UnregisterCancellationCallback` (System.Private.CoreLib#17910) | IL_0013 | value-type instance call (managed receiver address) | `System.Threading.CancellationTokenRegistration::Dispose` |
| 21 | `System.Diagnostics.Tracing.EventSource::WriteEvent` (System.Private.CoreLib#39720) | IL_001f | opcode: stloc.1 | `` |
| 21 | `System.MemoryExtensions::AsSpan` (System.Private.CoreLib#6495) | IL_005f | value-type newobj | `System.Span`1::.ctor` |
| 20 | `System.Drawing.ImageAnimator::StopAnimate` (System.Drawing.Common#968) | IL_0087 | virtual dispatch (receiver not proven exact) | `System.Object::Equals` |
| 18 | `System.Globalization.CultureData::nativeEnumTimeFormats` (System.Private.CoreLib#13532) | IL_001c | opcode: ldloca.s | `` |
| 18 | `System.DateTime::get_UtcNow` (System.Private.CoreLib#4457) | IL_000a | opcode: calli | `ModuleDefinition` |
| 17 | `Microsoft.Win32.SystemEvents/SystemEventInvokeInfo::InvokeCallback` (Microsoft.Win32.SystemEvents#186) | IL_0007 | opcode: castclass | `TypeSpecification` |
| 16 | `System.Diagnostics.Tracing.EventSource::Initialize` (System.Private.CoreLib#39742) | IL_00d1 | opcode: ldloc.s | `` |
| 15 | `System.Net.NetEventSource::Format` (System.Net.Sockets#175) | IL_0011 | opcode: isinst | `System.Array` |
| 15 | `System.Exception::CaptureDispatchState` (System.Private.CoreLib#1450) | IL_0006 | generic method instantiation | `System.Runtime.CompilerServices.ObjectHandleOnStack::Create` |
| 15 | `System.Threading.Interlocked::CompareExchange` (System.Private.CoreLib#15927) | IL_0040 | call (linked target or signature) | `System.Type::get_IsPrimitive` |
| 15 | `System.Threading.AsyncLocal`1::get_Value` (System.Private.CoreLib#16222) | IL_001b | opcode: ldloca.s | `` |
| 15 | `System.Threading.TimerQueue::.cctor` (System.Private.CoreLib#17055) | IL_000f | static field with type initializer | `System.Threading.TimerQueue::s_tickCountToTimeMap` |
| 15 | `System.ArgumentOutOfRangeException::ThrowIfGreaterThan` (System.Private.CoreLib#3275) | IL_0003 | opcode: constrained. | `TypeSpecification` |
| 15 | `System.Collections.Generic.List`1::.ctor` (System.Private.CoreLib#42060) | IL_0011 | opcode: isinst | `System.Collections.Generic.ICollection`1` |
| 15 | `System.Windows.Forms.ToolStripItemCollection::CopyTo` (System.Windows.Forms#13072) | IL_0007 | opcode: stloc.0 | `` |
| 14 | `System.Threading.Win32ThreadPoolNativeOverlapped::Free` (System.Private.CoreLib#17151) | IL_0017 | static field | `System.Threading.Win32ThreadPoolNativeOverlapped::s_freeList` |
| 14 | `System.Diagnostics.Tracing.EventSource::GetGuid` (System.Private.CoreLib#39693) | IL_0017 | call (linked target or signature) | `System.Diagnostics.Tracing.EventSource::GetCustomAttributeHelper` |
| 13 | `System.Globalization.CompareInfo::NlsCompareStringOrdinalIgnoreCase` (System.Private.CoreLib#13365) | IL_0001 | opcode: stloc.0 | `` |
| 13 | `System.Threading.Overlapped::GCHandleRef` (System.Private.CoreLib#16619) | IL_001b | opcode: ret | `` |
| 13 | `System.String::Insert` (System.Private.CoreLib#2591) | IL_003e | instance field ldflda | `System.String::_firstChar` |
| 13 | `System.Runtime.InteropServices.Marshal::GetIUnknownForObject` (System.Private.CoreLib#31476) | IL_000d | generic method instantiation | `System.Runtime.CompilerServices.ObjectHandleOnStack::Create` |
| 13 | `Internal.Win32.RegistryKey::GetValue` (System.Private.CoreLib#42265) | method | method-level: Span<T> / ReadOnlySpan<T> | `System.ReadOnlySpan`1<Char>&` |
| 12 | `System.Drawing.SystemPens::FromSystemColor` (System.Drawing.Common#1402) | IL_0079 | opcode: ldelema | `System.Drawing.Pen` |
| 12 | `System.Linq.Enumerable::ToArray` (System.Linq#305) | IL_0019 | opcode: isinst | `System.Collections.Generic.ICollection`1` |
| 12 | `System.Net.NetEventSource::Format` (System.Net.Http#258) | IL_00c4 | member of generic type | `System.ReadOnlySpan`1::op_Implicit` |
| 12 | `Interop/Winsock::<EnsureInitialized>g__Initialize\|57_0` (System.Net.Sockets#86) | method | method-level: primitive Interop/Winsock/WSAData | `Interop/Winsock/WSAData` |
| 12 | `System.Globalization.JapaneseCalendar::IcuGetJapaneseEras` (System.Private.CoreLib#14122) | IL_0013 | call (linked target or signature) | `System.Globalization.CalendarData::EnumCalendarInfo` |
| 12 | `System.GC::<AllocateUninitializedArray>g__AllocateNewArrayWorker\|77_0` (System.Private.CoreLib#1560) | IL_0023 | opcode: ldloca.s | `` |
| 12 | `System.Threading.Thread::Initialize` (System.Private.CoreLib#16008) | IL_0004 | generic method instantiation | `System.Runtime.CompilerServices.ObjectHandleOnStack::Create` |
| 12 | `System.String::EndsWith` (System.Private.CoreLib#2457) | IL_0014 | instance field ldflda | `System.String::_firstChar` |
| 12 | `System.Runtime.InteropServices.ComWrappers::CreateDefaultIUnknownVftbl` (System.Private.CoreLib#31749) | IL_0029 | call (linked target or signature) | `System.Runtime.InteropServices.ComWrappers::GetIUnknownImpl` |
| 12 | `System.Diagnostics.Tracing.EventSource::WriteEventVarargs` (System.Private.CoreLib#39748) | IL_01ea | member of generic type | `System.Collections.ObjectModel.ReadOnlyCollection`1::.ctor` |

## Static features of reached methods

| Feature | Reached methods | Own-body compiler blocks |
| --- | ---: | ---: |
| managed address (ldloca/ldflda) | 6349 | 449 |
| locals without localsinit ([SkipLocalsInit]) | 6002 | 530 |
| value-type instance call | 4850 | 269 |
| virtual call | 4725 | 359 |
| static field | 3749 | 750 |
| string literal | 3724 | 246 |
| generic method call | 3564 | 238 |
| value-type field | 3109 | 72 |
| value-type instance method | 3058 | 0 |
| indirect load/store | 2332 | 98 |
| member of generic type | 1983 | 39 |
| throw | 1949 | 118 |
| type test or cast | 1697 | 175 |
| value-type newobj | 1562 | 177 |
| Span<T> (signature) | 1538 | 0 |
| reflection: API call | 1434 | 226 |
| unsafe pointer (signature) | 1245 | 64 |
| generic method definition | 1109 | 0 |
| try/finally | 1109 | 97 |
| interface call | 1108 | 51 |
| unsafe: Unsafe/MemoryMarshal | 1069 | 54 |
| boxing | 1042 | 40 |
| globalization | 1003 | 76 |
| foreign type initializer trigger | 936 | 98 |
| calls P/Invoke | 928 | 93 |
| reflection: ldtoken | 873 | 126 |
| P/Invoke | 831 | 0 |
| reflection: typeof | 807 | 107 |
| Span<T> (local) | 792 | 91 |
| unsafe pointer (local) | 771 | 111 |
| array allocation | 636 | 153 |
| constrained. call | 602 | 26 |
| static constructor | 577 | 577 |
| pinned local (fixed) | 520 | 66 |
| interop: Marshal | 471 | 47 |
| try/catch | 409 | 46 |
| threading: Tasks | 385 | 19 |
| GC API | 383 | 32 |
| sizeof | 339 | 34 |
| delegate or function pointer creation (ldftn) | 336 | 69 |
| threading: volatile. prefix | 323 | 26 |
| delegate allocation | 320 | 62 |
| threading: Interlocked | 312 | 26 |
| stackalloc (localloc) | 301 | 50 |
| floating point | 299 | 15 |
| switch | 282 | 22 |
| threading: Thread | 247 | 13 |
| threading: Monitor | 236 | 28 |
| runtime helpers | 227 | 64 |
| array element address | 208 | 31 |
| interop: COM marshalling | 202 | 35 |
| explicit layout (field access) | 186 | 23 |
| resources | 166 | 15 |
| runtime delegate method | 166 | 0 |
| platform: environment | 129 | 16 |
| interop: SafeHandle | 126 | 16 |
| checked arithmetic | 122 | 32 |
| runtime internal call | 116 | 0 |
| reflection: activation (not modeled by RTA) | 115 | 25 |
| threading: CancellationToken | 115 | 9 |
| rethrow | 111 | 11 |
| threading: Lock | 109 | 16 |
| threading: Volatile | 90 | 10 |
| indirect call (calli) | 89 | 4 |
| interop: GCHandle | 83 | 8 |
| exception filter | 65 | 27 |
| explicit layout (declaring type) | 64 | 1 |
| threading: WaitHandle | 55 | 0 |
| platform: filesystem | 52 | 4 |
| threading: ExecutionContext | 49 | 2 |
| threading: Timer | 35 | 3 |
| threading: ManualResetEvent | 34 | 1 |
| threading: EventWaitHandle | 32 | 0 |
| function pointer (signature) | 31 | 2 |
| threading: AsyncLocal | 30 | 4 |
| threading: SynchronizationContext | 29 | 3 |
| platform: registry | 23 | 3 |
| threading: ReaderWriterLock | 21 | 2 |
| threading: SpinWait | 20 | 0 |
| threading: LazyInitializer | 18 | 2 |
| threading: SemaphoreSlim | 15 | 0 |
| threading: SpinLock | 15 | 1 |
| checked native-int conversion | 14 | 1 |
| interop: COM call | 12 | 0 |
| threading: AutoResetEvent | 8 | 3 |
| no IL body | 5 | 0 |
| try/fault | 2 | 0 |
| raw memory block (cpblk/initblk) | 1 | 0 |

## P/Invoke surface

Reached 773 distinct DLL entry points (831 P/Invoke methods). The loaded Windows Desktop assemblies declare 994 distinct entry points.

| DLL | Reached | Reached from Windows Desktop | Declared by Windows Desktop | Reached entry points |
| --- | ---: | ---: | ---: | --- |
| user32.dll | 149 | 148 | 201 | AdjustWindowRectEx, AdjustWindowRectExForDpi, AreDpiAwarenessContextsEqual, BeginPaint, CallNextHookEx, CallWindowProcW, ChildWindowFromPointEx, ClientToScreen, CloseDesktop, CopyImage, CreateIconFromResourceEx, CreateMenu, CreateWindowExW, DefFrameProcW, DefMDIChildProcW, DefWindowProcW, DestroyCursor, DestroyIcon, DestroyMenu, DestroyWindow, DispatchMessageW, DrawEdge, DrawFrameControl, DrawIconEx, DrawMenuBar, DrawTextExW, EnableMenuItem, EnableWindow, EndPaint, EnumDisplayMonitors, EnumThreadWindows, FillRect, GetActiveWindow, GetAncestor, GetAwarenessFromDpiAwarenessContext, GetCapture, GetClassInfoW, GetClassNameW, GetClientRect, GetClipboardFormatNameW, GetCursor, GetCursorPos, GetDC, GetDlgItem, GetDoubleClickTime, GetDpiForSystem, GetDpiForWindow, GetFocus, GetForegroundWindow, GetIconInfo, GetKeyState, GetKeyboardLayout, GetKeyboardState, GetMenu, GetMenuItemCount, GetMenuItemInfoW, GetMessagePos, GetMessageW, GetMonitorInfoW, GetParent, GetProcessWindowStation, GetScrollInfo, GetSysColor, GetSysColorBrush, GetSystemMenu, GetSystemMetrics, GetSystemMetricsForDpi, GetThreadDpiAwarenessContext, GetThreadDpiHostingBehavior, GetUserObjectInformationW, GetWindow, GetWindowDpiAwarenessContext, GetWindowLongPtrW, GetWindowLongW, GetWindowPlacement, GetWindowRect, GetWindowTextLengthW, GetWindowTextW, GetWindowThreadProcessId, HideCaret, InvalidateRect, InvalidateRgn, IsChild, IsDialogMessageW, IsValidDpiAwarenessContext, IsWindow, IsWindowEnabled, IsWindowVisible, KillTimer, LoadCursorW, LoadStringW, MapWindowPoints, MonitorFromPoint, MonitorFromRect, MonitorFromWindow, MsgWaitForMultipleObjectsEx, NotifyWinEvent, OpenInputDesktop, PeekMessageW, PostMessageW, PostQuitMessage, PostThreadMessageW, RedrawWindow, RegisterClassW, RegisterClipboardFormatW, RegisterWindowMessageW, ReleaseCapture, ReleaseDC, ScrollWindowEx, SendMessageTimeoutW, SendMessageW, SetActiveWindow, SetCapture, SetClassLongPtrW, SetClassLongW, SetCursor, SetCursorPos, SetFocus, SetForegroundWindow, SetLayeredWindowAttributes, SetMenu, SetParent, SetProcessDPIAware, SetProcessDpiAwarenessContext, SetScrollInfo, SetThreadDpiAwarenessContext, SetThreadDpiHostingBehavior, SetTimer, SetWindowDisplayAffinity, SetWindowLongPtrW, SetWindowLongW, SetWindowPlacement, SetWindowPos, SetWindowRgn, SetWindowTextW, SetWindowsHookExW, ShowCaret, ShowWindow, SystemParametersInfoForDpi, SystemParametersInfoW, TrackMouseEvent, TranslateMDISysAccel, TranslateMessage, UnhookWindowsHookEx, UnregisterClassW, UpdateWindow, ValidateRect, WaitMessage, WindowFromPoint |
| qcall.dll | 164 | 0 | 0 | AppDomain_CreateDynamicAssembly, Array_CreateInstance, AssemblyNative_GetEntryAssembly, AssemblyNative_GetExecutingAssembly, AssemblyNative_GetFlags, AssemblyNative_GetLoadedAssemblies, AssemblyNative_GetPublicKey, AssemblyNative_GetSimpleName, AssemblyNative_GetTypeCore, AssemblyNative_GetTypeCoreIgnoreCase, AssemblyNative_GetVersion, AssemblyNative_InitializeAssemblyLoadContext, AssemblyNative_InternalLoad, AssemblyNative_IsApplyUpdateSupported, AssemblyNative_PrepareForAssemblyLoadContextRelease, AssemblyNative_TraceAssemblyResolveHandlerInvoked, Buffer_Clear, Buffer_MemMove, ComWeakRefToObject, ComWrappers_AllocateRefCountedHandle, ComWrappers_GetIReferenceTrackerTargetVftbl, ComWrappers_GetIUnknownImpl, ComWrappers_GetTaggedImpl, ComWrappers_GetUntrackedAddRefRelease, ComWrappers_RegisterIsRootedCallback, CustomAttribute_CreateCustomAttributeInstance, CustomAttribute_CreatePropertyOrFieldData, CustomAttribute_ParseAttributeUsageAttribute, DebugDebugger_Break, DebugDebugger_CustomNotification, DebugDebugger_IsManagedDebuggerAttached, DebugDebugger_Log, Delegate_BindToMethodInfo, Delegate_FindMethodHandle, Delegate_GetMulticastInvokeSlow, Delegate_InternalEqualMethodHandles, DependentHandle_InternalAllocWithGCTransition, DependentHandle_InternalFreeWithGCTransition, Enum_GetValuesAndNames, Environment_Exit, Environment_FailFast, Environment_GetProcessorCount, EventPipeInternal_CreateProvider, EventPipeInternal_DefineEvent, EventPipeInternal_DeleteProvider, EventPipeInternal_EventActivityIdControl, EventPipeInternal_WriteEventData, ExceptionNative_GetFrozenStackTrace, ExceptionNative_GetMessageFromNativeResources, ExceptionNative_GetMethodFromStackTrace, FileLoadException_GetMessageForHR, GCHandle_InternalAllocWithGCTransition, GCHandle_InternalFreeWithGCTransition, GCInterface_AddMemoryPressure, GCInterface_AllocateNewArray, GCInterface_Collect, GCInterface_GetTotalAllocatedBytesPrecise, GCInterface_ReRegisterForFinalize, GCInterface_RemoveMemoryPressure, GetFileLoadExceptionMessage, GetTypeLoadExceptionMessage, IsInstanceOf_NoCacheLookup, MarshalNative_GetExceptionForHR, MarshalNative_GetFunctionPointerForDelegateInternal, MarshalNative_GetHRForException, MarshalNative_GetIUnknownForObject, MarshalNative_GetObjectForIUnknown, MarshalNative_IsBuiltInComSupported, MarshalNative_SizeOfHelper, MarshalNative_TryGetStructMarshalStub, MdUtf8String_EqualsCaseInsensitive, MetadataImport_Enum, MethodTable_AreTypesEquivalent, MethodTable_CanCompareBitsOrUseFastGetHashCode, ModuleBuilder_GetMemberRef, ModuleBuilder_GetMemberRefFromSignature, ModuleBuilder_GetMemberRefOfMethodInfo, ModuleBuilder_GetTokenFromTypeSpec, ModuleBuilder_GetTypeRef, ModuleHandle_GetDynamicMethod, ModuleHandle_GetModuleType, ModuleHandle_ResolveMethod, ModuleHandle_ResolveType, Monitor_Enter_Slowpath, Monitor_Exit_Slowpath, Monitor_GetLockContentionCount, Monitor_Pulse, Monitor_PulseAll, Monitor_Wait, NativeLibrary_GetSymbol, NativeLibrary_LoadByName, NativeRuntimeEventSource_LogContentionLockCreated, NativeRuntimeEventSource_LogContentionStart, NativeRuntimeEventSource_LogContentionStop, NativeRuntimeEventSource_LogThreadPoolIODequeue, NativeRuntimeEventSource_LogThreadPoolIOEnqueue, NativeRuntimeEventSource_LogThreadPoolIOPack, NativeRuntimeEventSource_LogThreadPoolMinMaxThreads, NativeRuntimeEventSource_LogThreadPoolWorkerThreadAdjustmentAdjustment, NativeRuntimeEventSource_LogThreadPoolWorkerThreadAdjustmentSample, NativeRuntimeEventSource_LogThreadPoolWorkerThreadAdjustmentStats, NativeRuntimeEventSource_LogThreadPoolWorkerThreadStart, NativeRuntimeEventSource_LogThreadPoolWorkerThreadStop, NativeRuntimeEventSource_LogThreadPoolWorkerThreadWait, NativeRuntimeEventSource_LogThreadPoolWorkingThreadCount, ObjectNative_AllocateUninitializedClone, ObjectNative_GetHashCodeSlow, ObjectToComWeakRef, QCall_FreeGCHandleForTypeHandle, QCall_GetGCHandleForTypeHandle, ReflectionInvocation_CompileMethod, ReflectionInvocation_RunClassConstructor, ReflectionInvocation_RunModuleConstructor, RuntimeFieldHandle_GetRVAFieldInfo, RuntimeFieldHandle_GetValue, RuntimeFieldHandle_SetValue, RuntimeMethodHandle_ConstructInstantiation, RuntimeMethodHandle_Destroy, RuntimeMethodHandle_GetMethodBody, RuntimeMethodHandle_GetMethodInstantiation, RuntimeMethodHandle_GetStubIfNeededSlow, RuntimeMethodHandle_GetTypicalMethodDefinition, RuntimeMethodHandle_InvokeMethod, RuntimeMethodHandle_IsCAVisibleFromDecoratedType, RuntimeMethodHandle_StripMethodInstantiation, RuntimeTypeHandle_AllocateTypeAssociatedMemory, RuntimeTypeHandle_CreateInstanceForAnotherGenericParameter, RuntimeTypeHandle_GetFields, RuntimeTypeHandle_GetInstantiation, RuntimeTypeHandle_GetInterfaces, RuntimeTypeHandle_GetMethodAt, RuntimeTypeHandle_GetModuleSlow, RuntimeTypeHandle_GetRuntimeTypeFromHandleSlow, RuntimeTypeHandle_InternalAlloc, RuntimeTypeHandle_InternalAllocNoChecks, RuntimeTypeHandle_RegisterCollectibleTypeDependency, Signature_AreEqual, Signature_GetCustomModifiersAtOffset, Signature_Init, StackTrace_GetStackFramesInternal, Stream_HasOverriddenSlow, ThreadNative_GetCurrentThread, ThreadNative_GetIsBackground, ThreadNative_GetThreadState, ThreadNative_InformThreadNameChange, ThreadNative_Initialize, ThreadNative_Join, ThreadNative_SetIsBackground, ThreadNative_SetPriority, ThreadNative_Sleep, ThreadNative_SpinWait, ThreadNative_Start, ThreadNative_YieldThread, ThrowInvalidCastException, TrackerObjectManager_HasReferenceTrackerManager, TrackerObjectManager_RegisterNativeObjectWrapperCache, TrackerObjectManager_TryRegisterReferenceTrackerManager, TypeBuilder_DefineCustomAttribute, TypeHandle_CanCastTo_NoCacheLookup, TypeHandle_GetCorElementType, UnsafeAccessors_ResolveGenericParamToTypeHandle, ValueType_GetHashCodeStrategy, WaitHandle_WaitMultipleIgnoringSyncContext, WaitHandle_WaitOneCore |
| gdiplus.dll | 139 | 139 | 524 | GdipAddPathArc, GdipBitmapGetPixel, GdipBitmapLockBits, GdipBitmapSetPixel, GdipBitmapUnlockBits, GdipCloneFontFamily, GdipCloneImage, GdipCloneRegion, GdipClosePathFigure, GdipCombineRegionRect, GdipCombineRegionRegion, GdipCreateBitmapFromHBITMAP, GdipCreateBitmapFromHICON, GdipCreateBitmapFromScan0, GdipCreateBitmapFromStream, GdipCreateBitmapFromStreamICM, GdipCreateFont, GdipCreateFontFamilyFromName, GdipCreateFontFromLogfontW, GdipCreateFromHDC, GdipCreateFromHWND, GdipCreateHBITMAPFromBitmap, GdipCreateHalftonePalette, GdipCreateImageAttributes, GdipCreateLineBrushFromRect, GdipCreateMatrix, GdipCreatePath, GdipCreatePen1, GdipCreatePen2, GdipCreateRegion, GdipCreateRegionRect, GdipCreateSolidFill, GdipCreateStringFormat, GdipCreateTexture, GdipDeleteBrush, GdipDeleteFont, GdipDeleteFontFamily, GdipDeleteGraphics, GdipDeleteMatrix, GdipDeletePath, GdipDeletePen, GdipDeleteRegion, GdipDeleteStringFormat, GdipDisposeImage, GdipDisposeImageAttributes, GdipDrawImage, GdipDrawImageRect, GdipDrawImageRectRect, GdipDrawLine, GdipDrawLinesI, GdipDrawPath, GdipDrawRectangle, GdipDrawString, GdipFillPath, GdipFillPolygonI, GdipFillRectangle, GdipFillRectanglesI, GdipGetClip, GdipGetDC, GdipGetDpiY, GdipGetEmHeight, GdipGetFamily, GdipGetFamilyName, GdipGetFontHeight, GdipGetFontSize, GdipGetFontStyle, GdipGetFontUnit, GdipGetGenericFontFamilySansSerif, GdipGetImageFlags, GdipGetImageGraphicsContext, GdipGetImageHeight, GdipGetImagePixelFormat, GdipGetImageRawFormat, GdipGetImageType, GdipGetImageWidth, GdipGetLineSpacing, GdipGetLogFontW, GdipGetMatrixElements, GdipGetNearestColor, GdipGetPenDashCount, GdipGetPropertyItem, GdipGetPropertyItemSize, GdipGetRegionBounds, GdipGetRegionHRgn, GdipGetSmoothingMode, GdipGetStringFormatAlign, GdipGetStringFormatFlags, GdipGetStringFormatHotkeyPrefix, GdipGetStringFormatLineAlign, GdipGetStringFormatTrimming, GdipGetTextRenderingHint, GdipGetTextureTransform, GdipGetWorldTransform, GdipGraphicsClear, GdipImageForceValidation, GdipImageGetFrameCount, GdipImageGetFrameDimensionsCount, GdipImageGetFrameDimensionsList, GdipImageRotateFlip, GdipImageSelectActiveFrame, GdipIsEmptyRegion, GdipIsInfiniteRegion, GdipIsMatrixEqual, GdipLoadImageFromStream, GdipLoadImageFromStreamICM, GdipMeasureString, GdipNewInstalledFontCollection, GdipReleaseDC, GdipRestoreGraphics, GdipSaveGraphics, GdipSetClipRect, GdipSetClipRegion, GdipSetImageAttributesColorKeys, GdipSetImageAttributesColorMatrix, GdipSetImageAttributesRemapTable, GdipSetImageAttributesWrapMode, GdipSetInterpolationMode, GdipSetPageUnit, GdipSetPenColor, GdipSetPenDashArray, GdipSetPenDashOffset, GdipSetPenDashStyle, GdipSetPenMode, GdipSetSmoothingMode, GdipSetSolidFillColor, GdipSetStringFormatAlign, GdipSetStringFormatFlags, GdipSetStringFormatHotkeyPrefix, GdipSetStringFormatLineAlign, GdipSetStringFormatTrimming, GdipSetTextRenderingHint, GdipSetTextureTransform, GdipStartPathFigure, GdipTranslateClip, GdipTranslateLineTransform, GdipTranslateMatrix, GdipTranslateRegion, GdipTranslateWorldTransform, GdiplusStartup |
| kernel32.dll | 108 | 23 | 35 | ActivateActCtx, CancelIoEx, CancelThreadpoolIo, CloseHandle, CloseThreadpoolWait, CloseThreadpoolWork, CompareStringEx, CompareStringOrdinal, CreateActCtxW, CreateEventExW, CreateFileW, CreateIoCompletionPort, CreateThreadpoolIo, CreateThreadpoolTimer, CreateThreadpoolWait, CreateThreadpoolWork, DeactivateActCtx, DeleteCriticalSection, DeleteFileW, DeviceIoControl, DuplicateHandle, EnterCriticalSection, EnumCalendarInfoExEx, EnumSystemLocalesEx, EnumTimeFormatsEx, ExpandEnvironmentStringsW, FileTimeToSystemTime, FindFirstFileExW, FindNLSStringEx, FindStringOrdinal, FlushFileBuffers, FormatMessageW, FreeLibrary, GetCPInfo, GetCalendarInfoEx, GetCurrentActCtx, GetCurrentProcess, GetCurrentProcessId, GetCurrentProcessorNumberEx, GetCurrentThread, GetCurrentThreadId, GetDynamicTimeZoneInformation, GetEnvironmentVariableW, GetExitCodeThread, GetFileAttributesExW, GetFileInformationByHandleEx, GetFileType, GetFullPathNameW, GetLastError, GetLocaleInfoEx, GetLongPathNameW, GetModuleHandleW, GetOverlappedResult, GetProcAddress, GetProcessTimes, GetQueuedCompletionStatus, GetQueuedCompletionStatusEx, GetShortPathNameW, GetStartupInfoW, GetSystemDefaultLCID, GetSystemDirectoryW, GetSystemTime, GetSystemTimes, GetThreadIOPendingFlag, GetThreadLocale, GetTickCount64, GetTimeZoneInformation, GetUserPreferredUILanguages, GlobalAlloc, GlobalFree, GlobalLock, GlobalSize, GlobalUnlock, InitializeConditionVariable, InitializeCriticalSection, K32GetProcessMemoryInfo, LCIDToLocaleName, LCMapStringEx, LeaveCriticalSection, LoadLibraryExW, LocalAlloc, LocalFree, LocaleNameToLCID, PostQueuedCompletionStatus, QueryPerformanceCounter, QueryPerformanceFrequency, QueryUnbiasedInterruptTime, ReadFile, ResetEvent, ResolveLocaleName, SetConsoleCtrlHandler, SetEvent, SetFileCompletionNotificationModes, SetFileInformationByHandle, SetLastError, SetThreadErrorMode, SetThreadpoolTimer, SetThreadpoolWait, Sleep, SleepConditionVariableCS, StartThreadpoolIo, SubmitThreadpoolWork, SystemTimeToFileTime, TzSpecificLocalTimeToSystemTime, WaitForThreadpoolWaitCallbacks, WakeConditionVariable, WideCharToMultiByte, WriteFile |
| gdi32.dll | 40 | 40 | 85 | BitBlt, CombineRgn, CreateBitmap, CreateCompatibleBitmap, CreateCompatibleDC, CreateDCW, CreateDIBSection, CreateFontIndirectW, CreatePen, CreateRectRgn, CreateSolidBrush, DeleteDC, DeleteObject, GetClipRgn, GetCurrentObject, GetDIBits, GetDeviceCaps, GetNearestColor, GetObjectType, GetObjectW, GetPaletteEntries, GetStockObject, GetTextExtentPoint32W, GetTextMetricsW, IntersectClipRect, LineTo, MoveToEx, OffsetViewportOrgEx, RealizePalette, Rectangle, RestoreDC, SaveDC, SelectClipRgn, SelectObject, SelectPalette, SetBkColor, SetBkMode, SetROP2, SetTextAlign, SetTextColor |
| ws2_32.dll | 27 | 0 | 0 | FreeAddrInfoExW, FreeAddrInfoW, GetAddrInfoExCancel, GetAddrInfoExW, GetAddrInfoW, GetNameInfoW, WSACleanup, WSAConnect, WSAGetOverlappedResult, WSAIoctl, WSARecv, WSASend, WSASocketW, WSAStartup, accept, bind, closesocket, getpeername, getsockname, getsockopt, ioctlsocket, listen, recv, select, send, setsockopt, shutdown |
| system.globalization.native.dll | 30 | 0 | 0 | GlobalizationNative_ChangeCase, GlobalizationNative_ChangeCaseInvariant, GlobalizationNative_ChangeCaseTurkish, GlobalizationNative_CloseSortHandle, GlobalizationNative_CompareString, GlobalizationNative_EndsWith, GlobalizationNative_EnumCalendarInfo, GlobalizationNative_GetCalendarInfo, GlobalizationNative_GetCalendars, GlobalizationNative_GetJapaneseEraStartDate, GlobalizationNative_GetLatestJapaneseEra, GlobalizationNative_GetLocaleInfoGroupingSizes, GlobalizationNative_GetLocaleInfoInt, GlobalizationNative_GetLocaleInfoString, GlobalizationNative_GetLocaleName, GlobalizationNative_GetLocaleTimeFormat, GlobalizationNative_GetLocales, GlobalizationNative_GetSortHandle, GlobalizationNative_GetSortKey, GlobalizationNative_IanaIdToWindowsId, GlobalizationNative_IndexOf, GlobalizationNative_InitICUFunctions, GlobalizationNative_InitOrdinalCasingPage, GlobalizationNative_IsPredefinedLocale, GlobalizationNative_LastIndexOf, GlobalizationNative_LoadICU, GlobalizationNative_NormalizeString, GlobalizationNative_StartsWith, GlobalizationNative_ToAscii, GlobalizationNative_ToUnicode |
| advapi32.dll | 21 | 0 | 2 | EnumerateTraceGuidsEx, EventActivityIdControl, EventRegister, EventSetInformation, EventUnregister, EventWriteTransfer, GetTokenInformation, ImpersonateLoggedOnUser, LsaLookupNames2, LsaLookupSids, LsaNtStatusToWinError, LsaOpenPolicy, OpenProcessToken, OpenThreadToken, RegCloseKey, RegEnumKeyExW, RegEnumValueW, RegNotifyChangeKeyValue, RegOpenKeyExW, RegQueryValueExW, RevertToSelf |
| ole32.dll | 14 | 10 | 21 | CoCreateGuid, CoCreateInstance, CoGetContextToken, CoRegisterMessageFilter, CoTaskMemAlloc, CoTaskMemFree, DoDragDrop, OleDuplicateData, OleInitialize, OleUninitialize, PropVariantClear, RegisterDragDrop, ReleaseStgMedium, RevokeDragDrop |
| crypt32.dll | 10 | 0 | 0 | CertControlStore, CertDuplicateCertificateContext, CertEnumCertificatesInStore, CertFreeCertificateContext, CertGetCertificateContextProperty, CertGetNameStringW, CertOpenStore, CryptFindOIDInfo, CryptProtectMemory, CryptUnprotectMemory |
| uxtheme.dll | 12 | 12 | 32 | CloseThemeData, DrawThemeBackground, DrawThemeParentBackground, GetCurrentThemeName, GetThemeAppProperties, GetThemeBackgroundContentRect, GetThemeColor, IsAppThemed, IsThemeBackgroundPartiallyTransparent, IsThemePartDefined, OpenThemeData, SetWindowTheme |
| comctl32.dll | 8 | 8 | 20 | ImageList_Add, ImageList_DrawEx, ImageList_GetImageCount, ImageList_GetImageInfo, ImageList_Remove, ImageList_Replace, ImageList_ReplaceIcon, InitCommonControlsEx |
| imm32.dll | 8 | 8 | 10 | ImmAssociateContext, ImmCreateContext, ImmGetContext, ImmGetConversionStatus, ImmGetOpenStatus, ImmReleaseContext, ImmSetConversionStatus, ImmSetOpenStatus |
| uiautomationcore.dll | 6 | 6 | 9 | UiaClientsAreListening, UiaDisconnectProvider, UiaRaiseAutomationEvent, UiaRaiseAutomationPropertyChangedEvent, UiaRaiseNotificationEvent, UiaReturnRawElementProvider |
| iphlpapi.dll | 5 | 0 | 0 | ConvertInterfaceLuidToIndex, ConvertInterfaceNameToLuidW, GetAdaptersAddresses, GetNetworkParams, GetPerAdapterInfo |
| shell32.dll | 5 | 5 | 15 | DragQueryFileW, FindExecutableW, SHDefExtractIconW, SHGetStockIconInfo, ShellExecuteW |
| ucrtbase.dll | 5 | 0 | 0 | _aligned_free, _aligned_malloc, calloc, free, malloc |
| ntdll.dll | 4 | 0 | 0 | NtQueryInformationFile, NtQuerySystemInformation, RtlGetVersion, RtlNtStatusToDosError |
| normaliz.dll | 3 | 0 | 0 | IdnToAscii, IdnToUnicode, NormalizeString |
| oleaut32.dll | 3 | 1 | 18 | LoadRegTypeLib, SysAllocStringLen, SysFreeString |
| api-ms-win-shcore-scaling-l1-1-1.dll | 2 | 2 | 2 | GetProcessDpiAwareness, SetProcessDpiAwareness |
| oleacc.dll | 2 | 2 | 2 | CreateStdAccessibleObject, LresultFromObject |
| winhttp.dll | 2 | 0 | 0 | WinHttpGetIEProxyConfigForCurrentUser, WinHttpOpen |
| bcrypt.dll | 1 | 0 | 0 | BCryptGenRandom |
| dwmapi.dll | 1 | 1 | 2 | DwmSetWindowAttribute |
| hhctrl.ocx.dll | 1 | 1 | 1 | HtmlHelpW |
| shlwapi.dll | 1 | 1 | 1 | SHAutoComplete |
| sspicli.dll | 1 | 0 | 0 | LsaGetLogonSessionData |
| wtsapi32.dll | 1 | 1 | 2 | WTSUnRegisterSessionNotification |

## Reached methods by assembly

| Assembly | Reached | First witness path from the entry |
| --- | ---: | --- |
| System.Private.CoreLib | 12649 | WinFormsReference.Program::Main (entry) → System.ComponentModel.Component::Finalize (finalizer) → System.Object::Finalize (call) |
| System.Windows.Forms | 5684 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) |
| System.Text.Json | 1890 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Private.Windows.JsonData`1::Deserialize (call) → System.Text.Json.JsonSerializer::Deserialize (call) |
| System.Private.Windows.Core | 1003 | WinFormsReference.Program::Main (entry) → ApplicationConfiguration::Initialize (call) → System.Windows.Forms.Application::EnableVisualStyles (call) → Windows.Win32.Foundation.HMODULE::op_Implicit (call) |
| System.ComponentModel.TypeConverter | 712 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.TextBox::Dispose (virtual dispatch) → System.ComponentModel.CollectionChangeEventHandler::.ctor (newobj) |
| System.Diagnostics.DiagnosticSource | 701 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Net.Http.HttpConnectionSettings::.ctor (newobj) → System.Diagnostics.DistributedContextPropagator::get_Current (call) |
| System.Windows.Forms.Primitives | 672 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Padding::.cctor (type initializer) |
| System.Drawing.Common | 578 | WinFormsReference.Program::Main (entry) → System.ComponentModel.Component::Finalize (finalizer) → System.Windows.Forms.Form::Dispose (virtual dispatch) → System.Drawing.Icon::Dispose (call) |
| System.Net.Sockets | 531 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Net.FtpWebRequest::CreateConnection (call) → System.Net.Sockets.Socket::.cctor (type initializer) |
| System.Net.Requests | 407 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Windows.Forms.PictureBox::StartLoadViaWebRequest (call) → System.Net.WebRequest::Create (call) |
| System.Security.Cryptography | 274 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Net.Security.CertificateHelper::GetEligibleClientCertificate (call) → System.Security.Cryptography.X509Certificates.X509CertificateCollection::GetHashCode (virtual dispatch) |
| System.Private.Uri | 272 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Windows.Forms.Help::GetHelpFileType (call) → System.Uri::get_Scheme (callvirt) |
| System.Formats.Nrbf | 251 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Private.Windows.Nrbf.SerializationRecordExtensions::TryGetObjectFromJson (call) → System.Formats.Nrbf.ClassRecord::GetRawValue (callvirt) |
| System.Drawing.Primitives | 217 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Drawing.Size::.ctor (newobj) |
| System.Collections | 187 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Windows.Forms.ToolStripManager::RevertMergeInternal (call) → System.Collections.Generic.Stack`1::GetEnumerator (callvirt) |
| System.Net.Security | 176 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Net.Http.HttpClientHandler::set_CheckCertificateRevocationList (callvirt) → System.Net.Security.SslClientAuthenticationOptions::set_CertificateRevocationCheckMode (callvirt) |
| System.Private.Windows.GdiPlus | 164 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control::Dispose (virtual dispatch) → … → System.Drawing.Font::Dispose (call) → Windows.Win32.PInvokeGdiPlus::GdipDeleteFont (call) |
| System.Net.NameResolution | 153 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Net.Sockets.Socket::Connect (callvirt) → System.Net.Dns::GetHostAddresses (call) |
| System.Net.Primitives | 153 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Net.Http.HttpConnectionSettings::.ctor (newobj) → System.Net.HttpVersion::.cctor (type initializer) |
| System.Collections.Specialized | 147 | WinFormsReference.Program::Main (entry) → System.ComponentModel.Component::Finalize (finalizer) → System.Windows.Forms.Form::Dispose (virtual dispatch) → System.Windows.Forms.Form::.cctor (type initializer) → System.Collections.Specialized.BitVector32::CreateSection (call) |
| System.Security.Principal.Windows | 135 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Net.ContextAwareResult::SafeCaptureIdentity (call) → System.Security.Principal.WindowsIdentity::GetCurrent (call) |
| System.Reflection.Metadata | 118 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Private.Windows.Ole.TypeBinder`1::BindToType (callvirt) → System.Reflection.Metadata.TypeName::get_AssemblyQualifiedName (callvirt) |
| System.Runtime.Numerics | 118 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Formats.Asn1.AsnDecoder::ReadObjectIdentifier (call) → System.Numerics.BigInteger::op_Implicit (call) |
| System.Net.Http | 115 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Windows.Forms.PictureBox::.cctor (type initializer) → System.Net.Http.HttpMessageHandler::Dispose (virtual dispatch) |
| System.Net.NetworkInformation | 107 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Net.Http.HttpWindowsProxy::UpdateConfiguration (call) → System.Net.NetworkInformation.NetworkInterface::GetAllNetworkInterfaces (call) |
| System.Collections.Concurrent | 95 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::FromCurrent (call) → System.Windows.Forms.Application/ThreadContext::.cctor (type initializer) → System.Collections.Concurrent.ConcurrentDictionary`2::.ctor (newobj) |
| Microsoft.Win32.SystemEvents | 93 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Windows.Forms.ToolStripManager::.cctor (type initializer) → Microsoft.Win32.UserPreferenceChangingEventHandler::.ctor (newobj) |
| System.Collections.Immutable | 91 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.TypeExtensions::Matches (call) → System.Collections.Immutable.ImmutableArray`1::get_Length (call) |
| System.ComponentModel.Primitives | 85 | WinFormsReference.Program::Main (entry) → System.ComponentModel.Component::Finalize (finalizer) |
| System.Text.Encodings.Web | 85 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Text.Json.JsonWriterHelper::NeedsEscaping (call) → System.Text.Encodings.Web.JavaScriptEncoder::get_Default (call) |
| System.Formats.Asn1 | 81 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension::DecodeX509EnhancedKeyUsageExtension (call) → System.Formats.Asn1.AsnReader::.ctor (newobj) |
| System.Memory | 69 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Text.Json.Utf8JsonReader::.ctor (call) → System.Buffers.ReadOnlySequence`1::.cctor (type initializer) |
| Microsoft.Win32.Registry | 57 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Button::.ctor (newobj) → … → System.Windows.Forms.Application::GetSystemColorModeInternal (call) → Microsoft.Win32.Registry::GetValue (call) |
| System.Linq | 48 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.ButtonBase::set_AutoSize (virtual dispatch) → … → System.Windows.Forms.ToolTip::RemoveAll (call) → System.Linq.Enumerable::ToArray (call) |
| System.Collections.NonGeneric | 39 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Windows.Forms.Application::get_OpenForms (call) → System.Collections.ReadOnlyCollectionBase::System.Collections.ICollection.CopyTo (virtual dispatch) |
| System.Threading | 39 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.ButtonBase::Dispose (virtual dispatch) → … → System.Drawing.ImageAnimator::Animate (call) → System.Threading.ReaderWriterLock::get_IsReaderLockHeld (callvirt) |
| System.Runtime.InteropServices | 35 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → WinFormsComStrategy::.cctor (type initializer) → System.Runtime.InteropServices.Marshalling.StrategyBasedComWrappers::ComputeVtables (virtual dispatch) |
| System.Net.WebHeaderCollection | 24 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Net.HttpWebRequest::.ctor (newobj) → System.Net.WebHeaderCollection::ToString (virtual dispatch) |
| System.ComponentModel.EventBasedAsync | 23 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → System.Windows.Forms.Application/ThreadContext::RunMessageLoopInner (call) → System.Windows.Forms.WindowsFormsSynchronizationContext::InstallIfNeeded (call) → System.ComponentModel.AsyncOperationManager::get_SynchronizationContext (call) |
| System.Security.Claims | 17 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Security.Principal.WindowsIdentity::.ctor (newobj) → System.Security.Claims.ClaimsIdentity::.ctor (call) |
| System.Text.RegularExpressions | 17 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Text.RegularExpressions.Generated.<RegexGenerator_g>FEBA907BFC8DA5891021ECFC4ACF51500CA89E8FDCD0895B025EB5D8CE91E77E9__CreateIntegerRegex_0::.cctor (type initializer) → System.Text.RegularExpressions.Regex::ToString (virtual dispatch) |
| System.Runtime.Serialization.Formatters | 13 | WinFormsReference.Program::Main (entry) → System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → … → System.Private.Windows.Ole.BinaryFormatUtilities`1::TryReadObjectFromStream (call) → System.Runtime.Serialization.Formatters.Binary.BinaryFormatter::.ctor (newobj) |
| System.ObjectModel | 8 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.ComponentModel.PropertyDescriptor::get_Converter (callvirt) → System.ComponentModel.TypeConverterAttribute::get_ConverterTypeName (callvirt) |
| WinFormsReference | 6 | WinFormsReference.Program::Main (entry) |
| System.ComponentModel | 4 | WinFormsReference.Program::Main (entry) → WinFormsReference.ReferenceForm::.ctor (newobj) → System.Windows.Forms.Control/ControlCollection::Add (callvirt) → … → System.Windows.Forms.ToolStrip::SetBoundsCore (virtual dispatch) → System.ComponentModel.CancelEventArgs::get_Cancel (callvirt) |
| System.IO.Pipelines | 1 | System.Windows.Forms.Application::Run (call) → System.Windows.Forms.Application/ThreadContext::RunMessageLoop (callvirt) → System.Windows.Forms.Application/ThreadContext::RunMessageLoopInner (call) → … → System.Text.Json.PooledByteBufferWriter::.ctor (newobj) → System.IO.Pipelines.PipeWriter::.ctor (call) |

