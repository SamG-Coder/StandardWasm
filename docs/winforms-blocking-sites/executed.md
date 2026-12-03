Executed paths, from 2 trace(s): 177 distinct DLL entries bound, matching 197 P/Invoke stubs in the census. Their reach paths from `Program.Main` hold **876 methods**, of which **617 don't compile** (-2: 606, -1: 11; 229 unjudged).

These are a lower bound on what the app runs: one reach path per method (the first the census found), P/Invoke paths only (QCalls bind inside the runtime and aren't traced), and no managed-only work between native calls.

| Group | Located sites | Methods they block | Method-level causes | Methods they block | Methods blocked |
| --- | ---: | ---: | ---: | ---: | ---: |
| G1 | 27 | 86 | 0 | 0 | **86** |
| G2 | 12 | 27 | 0 | 0 | **27** |
| G3 | 0 | 0 | 14 | 38 | **38** |
| G4 | 13 | 24 | 0 | 0 | **24** |
| G5 | 5 | 5 | 4 | 13 | **18** |
| G6 | 5 | 8 | 2 | 20 | **28** |
| G7 | 2 | 3 | 0 | 0 | **3** |
| G8 | 0 | 0 | 1 | 76 | **76** |
| G9 | 4 | 7 | 5 | 33 | **40** |
| G10 | 1 | 4 | 0 | 0 | **4** |
| G11 | 5 | 11 | 0 | 0 | **11** |
| other | 2 | 9 | 16 | 24 | **33** |
| **Total** | **76** | **184** | **42** | **204** | **388** |

| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |
| --- | ---: | ---: | ---: | ---: |
| A | 8 | 17 | 22 | 54 |
| B | 46 | 125 | 17 | 44 |
| C | 13 | 24 | 0 | 0 |
| C2 | 4 | 7 | 2 | 30 |
| G | 5 | 11 | 0 | 0 |
| ? | 0 | 0 | 1 | 76 |
| **Total** | **76** | **184** | **42** | **204** |

Located sites on executed paths, by methods blocked:

| # | Blocks | Group | Owner | Status | Method | IL | Category |
| ---: | ---: | --- | --- | ---: | --- | --- | --- |
| 1 | 18 | G1 | B | -2 | System.Buffers.SearchValues::TryGetSingleRange | 0x00c8 | opcode: ldloca.s |
| 2 | 10 | G2 | B | -2 | System.Threading.Lock/State::TryLockAfterSpinLoop | 0x0013 | value-type instance call (managed receiver address): System.Threading.Lock/State::.ctor |
| 3 | 9 | G1 | B | -2 | Interop/User32::TranslateMessage | 0x0001 | opcode: stloc.0 |
| 4 | 7 | other | A | -2 | Microsoft.Win32.SafeHandles.SafeAccessTokenHandle::get_IsInvalid | 0x0001 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 5 | 7 | G1 | B | -2 | System.Runtime.Versioning.FrameworkName::.ctor | 0x0029 | opcode: stloc.1 |
| 6 | 6 | G1 | B | -2 | System.Drawing.Font::GetHeight | 0x002d | opcode: ldloca.s |
| 7 | 5 | G11 | G | -1 | System.Activator::CreateInstance | 0x0019 | callvirt (linked target or signature): System.RuntimeType::CreateInstanceOfT |
| 8 | 5 | G4 | C | -2 | System.Enum::TryFormatUnconstrained | 0x001a | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 9 | 5 | G2 | B | -2 | System.Runtime.InteropServices.SafeHandle::.ctor | 0x0027 | instance field ldflda: System.Runtime.InteropServices.SafeHandle::_fullyInitialized |
| 10 | 4 | G10 | B | -2 | System.String::Insert | 0x003e | instance field ldflda: System.String::_firstChar |
| 11 | 4 | G1 | B | -2 | System.Threading.Tasks.Task::RunContinuations | 0x00b6 | opcode: stloc.3 |
| 12 | 3 | G1 | B | -2 | Interop/Kernel32::GetCurrentProcessorNumberEx | 0x0008 | opcode: stloc.0 |
| 13 | 3 | G9 | C2 | -2 | System.ComAwareWeakReference::ObjectToComWeakRef | 0x000d | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 14 | 3 | G6 | A | -2 | System.Drawing.Font::Dispose | 0x0031 | exception filter |
| 15 | 3 | G1 | B | -2 | System.Drawing.Graphics::get_DpiY | 0x0007 | opcode: ldloca.s |
| 16 | 3 | G1 | B | -2 | System.Globalization.CompareInfo::Compare | 0x001e | opcode: ldloca.s |
| 17 | 3 | G1 | B | -2 | System.ParseNumbers::GrabInts | 0x001b | opcode: ldarga.s |
| 18 | 3 | G1 | B | -2 | System.Runtime.InteropServices.ComWrappers::CreateManagedObjectWrapper | 0x002d | opcode: stloc.2 |
| 19 | 3 | G1 | B | -2 | System.Windows.Forms.NativeWindow/WindowClass::RegisterClass | 0x0092 | opcode: ldloca.s |
| 20 | 2 | G1 | B | -2 | Interop/Kernel32::GetProcessMemoryInfo | 0x0001 | opcode: stloc.1 |
| 21 | 2 | G1 | B | -2 | Interop/Kernel32::GetThreadIOPendingFlag | 0x0004 | opcode: stloc.2 |
| 22 | 2 | G4 | C | -2 | System.AppContext::GetBaseDirectoryCore | 0x000c | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_Location |
| 23 | 2 | G4 | C | -2 | System.Diagnostics.Metrics.MeterListener::.ctor | 0x001a | delegate target (ldftn): System.Diagnostics.Metrics.MeterListener/<>c::<.ctor>b__10_0 |
| 24 | 2 | G1 | B | -2 | System.Diagnostics.Tracing.EventSource::Initialize | 0x00d1 | opcode: ldloc.s |
| 25 | 2 | G4 | C | -2 | System.Diagnostics.Tracing.FrameworkEventSource::ThreadPoolEnqueueWorkObject | 0x0002 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 26 | 2 | G1 | B | -2 | System.Drawing.Font::Initialize | 0x00b0 | opcode: ldloca.s |
| 27 | 2 | G4 | C | -2 | System.Drawing.ImageAnimator::StopAnimate | 0x0087 | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 28 | 2 | other | B | -2 | System.Guid::.ctor | 0x0029 | opcode: stobj: System.Guid |
| 29 | 2 | G7 | B | -2 | System.Net.Dns::GetHostAddressesCore | 0x0009 | opcode: castclass: TypeSpecification |
| 30 | 2 | G1 | B | -2 | System.String::Split | 0x0001 | opcode: ldarga.s |
| 31 | 2 | G6 | A | -2 | System.Threading.WindowsThreadPool::RequestWorkerThread | 0x0030 | static field with type initializer: System.Threading.WindowsThreadPool::s_work |
| 32 | 2 | G1 | B | -2 | System.Windows.Forms.Application/ComponentThreadContext::<get_ComponentManager>g__GetEx... | 0x0011 | opcode: ldloca.s |
| 33 | 2 | G4 | C | -2 | System.Windows.Forms.ButtonBase::OnFrameChanged | 0x0023 | delegate target (ldftn): System.Windows.Forms.ButtonBase::OnFrameChanged |
| 34 | 2 | G11 | G | -1 | System.Windows.Forms.Control::CreateControl | 0x0046 | virtual dispatch (receiver not proven exact): System.Windows.Forms.Layout.ArrangedElementCollection::CopyTo |
| 35 | 2 | G9 | C2 | -2 | System.Windows.Forms.Control/ActiveXImpl::get_AmbientFont | 0x0033 | explicit-layout field: Windows.Win32.System.Variant.VARIANT/_Anonymous_e__Union/_Anonymous_e__Struct/_Anonymou... |
| 36 | 2 | G2 | B | -2 | System.Windows.Forms.ImageList::CreateBitmap | 0x00f9 | value-type instance call (managed receiver address): System.Drawing.Size::Equals |
| 37 | 2 | G11 | G | -1 | System.Windows.Forms.ImeContext::SetImeStatus | 0x0093 | opcode: conv.u |
| 38 | 2 | G4 | C | -2 | System.Windows.Forms.ThreadExceptionDialog::.ctor | 0x03b4 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_Location |
| 39 | 2 | G1 | B | -2 | System.Windows.Forms.ToolStripItem::DoDragDrop | 0x006e | opcode: ldloca.s |
| 40 | 2 | G4 | C | -2 | System.Windows.Forms.ToolStripManager::Merge | 0x0049 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 41 | 2 | G1 | B | -2 | Windows.Win32.PInvoke::UiaDisconnectProvider | 0x0014 | opcode: ldloca.s |
| 42 | 2 | G2 | B | -2 | Windows.Win32.UI.Controls.ToolInfoWrapper'1::.ctor | 0x0021 | value-type instance call (managed receiver address): Windows.Win32.UI.Controls.ToolInfoWrapper'1::.ctor |
| 43 | 1 | G11 | G | -1 | Microsoft.Win32.SystemEvents::InvokeMarshaledCallbacks | 0x005b | callvirt (linked target or signature): System.Delegate::DynamicInvoke |
| 44 | 1 | G5 | B | -2 | System.BitConverter::ToInt32 | 0x002c | generic method instantiation: System.Runtime.CompilerServices.Unsafe::ReadUnaligned |
| 45 | 1 | G4 | C | -2 | System.Diagnostics.Metrics.Meter::Initialize | 0x0036 | delegate target (ldftn): System.Diagnostics.Metrics.Meter/<>c::<Initialize>b__15_0 |
| 46 | 1 | G6 | A | -2 | System.Diagnostics.Metrics.MetricsEventSource/CommandHandler::OnEventCommand | 0x0466 | exception filter |
| 47 | 1 | G1 | B | -2 | System.Diagnostics.Metrics.RuntimeMetrics::.cctor | 0x004f | opcode: stloc.1 |
| 48 | 1 | G1 | B | -2 | System.Drawing.Font::.ctor | 0x0038 | opcode: ldloca.s |
| 49 | 1 | G4 | C | -2 | System.Drawing.Font::CreateNativeFont | 0x004e | opcode: constrained.: System.Drawing.FontStyle |
| 50 | 1 | G11 | G | -1 | System.Drawing.Graphics::get_TextRenderingHint | 0x0009 | opcode: conv.u |
| 51 | 1 | G4 | C | -2 | System.Drawing.Icon::.ctor | 0x001e | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetManifestResourceStream |
| 52 | 1 | G5 | B | -2 | System.Drawing.Internal.SystemColorTracker::GarbageCollectList | 0x0029 | generic method instantiation: System.Array::Resize |
| 53 | 1 | G7 | B | -2 | System.Net.NetEventSource::Format | 0x0068 | opcode: isinst: System.Collections.ICollection |
| 54 | 1 | G6 | A | -2 | System.Net.Sockets.Socket::Connect | 0x00b6 | exception filter |
| 55 | 1 | G9 | C2 | -2 | System.Runtime.InteropServices.Marshal::GetExceptionForHRInternal | 0x0006 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 56 | 1 | G5 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference | 0x0001 | generic method instantiation: System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference |
| 57 | 1 | G2 | B | -2 | System.Threading.CancellationToken::.ctor | 0x000c | value-type instance call (managed receiver address): System.Threading.CancellationToken::.ctor |
| 58 | 1 | G2 | B | -2 | System.Threading.LowLevelLifoSemaphore/Counts::op_Equality | 0x0003 | value-type instance call (managed receiver address): System.Threading.LowLevelLifoSemaphore/Counts::Equals |
| 59 | 1 | G5 | A | -2 | System.Threading.PortableThreadPool::RequestWorker | 0x000b | call (linked target or signature): System.Threading.Interlocked::Increment |
| 60 | 1 | G5 | A | -2 | System.Threading.PortableThreadPool/WorkerThread::TakeActiveRequest | 0x001f | call (linked target or signature): System.Threading.Interlocked::CompareExchange |
| 61 | 1 | G2 | B | -2 | System.Threading.Tasks.TaskToAsyncResult/TaskAsyncResult::.ctor | 0x005b | value-type instance call (managed receiver address): System.Runtime.CompilerServices.ConfiguredTaskAwaitable/ConfiguredTaskAwaiter::OnCompleted |
| 62 | 1 | G9 | C2 | -2 | System.Threading.Thread::Join | 0x001c | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 63 | 1 | G2 | B | -2 | System.Windows.Forms.ButtonInternal.ButtonBaseAdapter/LayoutOptions::Layout | 0x00ad | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 64 | 1 | G2 | B | -2 | System.Windows.Forms.Control::set_BackColor | 0x0007 | value-type instance call (managed receiver address): System.Drawing.Color::Equals |
| 65 | 1 | G1 | B | -2 | System.Windows.Forms.ControlPaint::CreateHBitmapTransparencyMask | 0x0057 | opcode: ldloca.s |
| 66 | 1 | G2 | B | -2 | System.Windows.Forms.Form::UpdateFormStyles | 0x0017 | value-type instance call (managed receiver address): System.Drawing.Size::Equals |
| 67 | 1 | G1 | B | -2 | System.Windows.Forms.Form::UpdateWindowState | 0x0036 | opcode: ldloca.s |
| 68 | 1 | G6 | A | -2 | System.Windows.Forms.ListControl::GetItemText | 0x010e | exception filter |
| 69 | 1 | G2 | B | -2 | System.Windows.Forms.MdiClient::SetWindowRgn | 0x003d | value-type instance call (managed receiver address): Windows.Win32.Graphics.Gdi.RegionScope::.ctor |
| 70 | 1 | G4 | C | -2 | System.Windows.Forms.PropertyStore::AddOrRemoveValue | 0x002f | opcode: constrained.: TypeSpecification |
| 71 | 1 | G4 | C | -2 | System.Windows.Forms.ScaleHelper::GetIconResourceAsBestMatchBitmap | 0x000d | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetManifestResourceStream |
| 72 | 1 | G2 | B | -2 | Windows.Win32.Graphics.Gdi.SelectObjectScope::Dispose | 0x0001 | value-type field ldflda: Windows.Win32.Graphics.Gdi.SelectObjectScope::_hdc |
| 73 | 1 | G1 | B | -2 | Windows.Win32.PInvokeCore::GetClientRect | 0x0001 | opcode: stloc.1 |
| 74 | 1 | G1 | B | -2 | Windows.Win32.PInvokeCore::GetIconInfo | 0x0001 | opcode: stloc.1 |
| 75 | 1 | G1 | B | -2 | Windows.Win32.PInvokeCore::GetWindowRect | 0x0001 | opcode: stloc.1 |
| 76 | 1 | G1 | B | -2 | Windows.Win32.PInvokeCore::MapWindowPoints | 0x0001 | opcode: stloc.1 |

Method-level causes on executed paths:

| # | Methods | Group | Owner | Status | Cause | Examples |
| ---: | ---: | --- | --- | ---: | --- | --- |
| 1 | 76 | G8 | ? | -2 | method-level: no distinguishing signature or local type | System.Windows.Forms.Control::set_Text; System.Windows.Forms.Form::Dispose |
| 2 | 28 | G9 | C2 | -2 | P/Invoke target | WinFormsReference.ReferenceForm::.ctor; System.Windows.Forms.AccessibleObject::UseStdAccessibleObjects |
| 3 | 19 | G6 | A | -2 | static constructor body/header | System.Threading.ThreadPool::.cctor; System.DateTimeOffset::.cctor |
| 4 | 16 | G3 | B | -2 | method-level: managed byref: System.Windows.Forms.Message& | System.Windows.Forms.Control::WmEraseBkgnd; System.Windows.Forms.Control::WndProc |
| 5 | 7 | G5 | A | -2 | method-level: generic method definition: feature: generic method definition | System.Windows.Forms.PropertyStore::TryGetValue; Windows.Win32.ComHelpers::TryGetComPointer |
| 6 | 4 | G3 | B | -2 | method-level: managed byref: System.Drawing.Interop.LOGFONT& | System.Drawing.Font::ToHfont; System.Windows.Forms.Control/FontHandleWrapper::.ctor |
| 7 | 4 | G3 | B | -2 | method-level: pinned local: Int32& pinned | System.Drawing.Icon::BmpFrame; System.Windows.Forms.ButtonBase::get_Image |
| 8 | 3 | other | A | -2 | method-level: reference type: System.Net.FtpControlStream | System.Net.FtpWebRequest::CreateConnection; System.Net.FtpWebRequest::SubmitRequest |
| 9 | 3 | other | A | -2 | method-level: value type: System.Windows.Forms.ScreenDcCache/ScreenDcScope | System.Windows.Forms.ScreenDcCache::Acquire; System.Windows.Forms.GdiCache::GetScreenHdc |
| 10 | 3 | G5 | B | -2 | method-level: generic value-type instantiation: System.BufferScope'1<Byte> | System.Windows.Forms.ScaleHelper::ScaleSmallIconToDpi; System.Drawing.Icon::Initialize |
| 11 | 3 | G3 | B | -2 | method-level: managed byref: Interop/User32/MSG& | Interop/User32::DispatchMessageW; Interop/User32::GetMessageW |
| 12 | 3 | other | A | -2 | method-level: reference type: System.Net.ResponseDescription | System.Net.FtpControlStream::QueueOrCreateDataConection; System.Net.FtpControlStream::PipelineCallback |
| 13 | 2 | G9 | C2 | -2 | method-level: value type: Windows.Win32.System.Variant.VARIANT | System.Windows.Forms.Label::OnTextChanged; System.Windows.Forms.TextBoxBase::RaiseAccessibilityTextChangedEvent |
| 14 | 2 | G3 | B | -2 | method-level: managed byref: UInt64& | Interop/Kernel32::QueryUnbiasedInterruptTime; System.Threading.TimerQueue::get_TickCount64 |
| 15 | 2 | G5 | B | -2 | method-level: member of generic type: feature: member of generic type | System.Buffers.SharedArrayPool'1::Return; System.Buffers.ArrayPool'1::get_Shared |
| 16 | 2 | other | A | -2 | method-level: declaring reference type: declaring Interop/NtDll | Interop/NtDll::RtlGetVersion; Interop/NtDll::RtlGetVersionEx |
| 17 | 2 | other | A | -2 | method-level: value type: System.Numerics.Vector2 | System.Drawing.Graphics::GetContextInfo; System.Drawing.Graphics::GetContextInfo |
| 18 | 1 | other | A | -2 | method-level: enum: System.Net.FtpWebRequest/RequestStage | System.Net.FtpWebRequest::BeginGetResponse |
| 19 | 1 | G9 | A | -2 | method-level: value type: Windows.Win32.Foundation.HINSTANCE | System.Windows.Forms.NativeWindow::CreateHandle |
| 20 | 1 | other | A | -2 | method-level: value type: System.Threading.ThreadBlockingInfo/Scope | System.Threading.Lock::TryEnterSlow |
| 21 | 1 | G9 | A | -2 | method-level: value type: Windows.Win32.Graphics.Gdi.HBRUSH | System.Windows.Forms.Control::Dispose |
| 22 | 1 | G3 | B | -2 | method-level: managed byref: Char& | System.IO.Path::<GetTempPath>g__GetTempPathW\|62_0 |
| 23 | 1 | G3 | B | -2 | method-level: managed byref: System.Text.ValueStringBuilder& | System.IO.Path::GetTempPath |
| 24 | 1 | G3 | B | -2 | method-level: managed byref: Interop/Kernel32/PROCESSOR_NUMBER& | Interop/Kernel32::GetCurrentProcessorNumberEx |
| 25 | 1 | G3 | B | -2 | method-level: managed byref: Windows.Win32.System.Threading.STARTUPINFOW& | Windows.Win32.PInvoke::GetStartupInfo |
| 26 | 1 | G5 | B | -2 | method-level: generic value-type instantiation: Windows.Win32.Foundation.ComScope'1<Windows.Win32.UI.Accessibility.IRawElementProviderS... | Windows.Win32.PInvoke::UiaDisconnectProvider |
| 27 | 1 | other | A | -2 | method-level: value type: System.Windows.Forms.Message | System.Windows.Forms.Application/ThreadContext::PreTranslateMessage |
| 28 | 1 | other | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripDropDownClosingEventArgs | System.Windows.Forms.ToolStripDropDown::SetVisibleCore |
| 29 | 1 | other | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.ScaleHelper/DpiAwarenessScope | System.Windows.Forms.ScaleHelper/DpiAwarenessScope::Dispose |
| 30 | 1 | G9 | A | -2 | method-level: value type: Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT | System.Windows.Forms.Form::RecreateHandleCore |
| 31 | 1 | other | A | -2 | method-level: unmanaged pointer: Windows.Win32.UI.WindowsAndMessaging.WNDCLASSW* | Windows.Win32.PInvoke::RegisterClass |
| 32 | 1 | other | A | -2 | method-level: interface type: Windows.Win32.UI.Accessibility.IAccessible/Interface | Windows.Win32.UI.Accessibility.AccessibleDispatch::.ctor |
| 33 | 1 | G6 | A | -2 | runtime internal call | System.Drawing.Drawing2D.Matrix::DisposeInternal |
| 34 | 1 | other | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripMenuItem/ToolStripMenuItemInternalLayout | System.Windows.Forms.ToolStripMenuItem::OnPaint |
| 35 | 1 | other | A | -2 | method-level: interface type: System.Drawing.IGraphics | System.Windows.Forms.PaintEventArgs::System.Drawing.IGraphicsHdcProvider.GetGraphics |
| 36 | 1 | G3 | B | -2 | method-level: managed byref: Interop/User32/WNDCLASS& | Interop/User32::RegisterClassW |
| 37 | 1 | other | A | -2 | method-level: value type: System.Runtime.InteropServices.Marshalling.AnsiStringMarshaller/ManagedToUnmanagedIn | Interop/Kernel32::GetProcAddress |
| 38 | 1 | G3 | B | -2 | method-level: managed byref: System.Threading.ExecutionContext& | System.Net.ContextAwareResult::CaptureOrComplete |
| 39 | 1 | G3 | B | -2 | method-level: managed byref: Microsoft.Win32.SafeHandles.SafeAccessTokenHandle& | Interop/Kernel32::DuplicateHandle |
| 40 | 1 | G3 | B | -2 | method-level: managed byref: UInt32& | System.Security.Principal.WindowsIdentity::DuplicateAccessToken |
| 41 | 1 | G3 | B | -2 | method-level: managed byref: System.IO.Stream& | System.Net.CommandStream::PostReadCommandProcessing |
| 42 | 1 | other | A | -2 | method-level: reference type: System.Net.CommandStream | System.Net.CommandStream::Abort |
