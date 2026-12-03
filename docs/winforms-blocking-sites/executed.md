Executed paths, from 2 trace(s): 177 distinct DLL entries bound, matching 197 P/Invoke stubs in the census. Their reach paths from `Program.Main` hold **876 methods**, of which **618 don't compile** (-2: 607, -1: 11; 229 unjudged).

These are a lower bound on what the app runs: one reach path per method (the first the census found), P/Invoke paths only (QCalls bind inside the runtime and aren't traced), and no managed-only work between native calls.

| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |
| --- | ---: | ---: | ---: | ---: |
| A | 8 | 16 | 22 | 54 |
| B | 48 | 128 | 17 | 42 |
| C | 13 | 24 | 0 | 0 |
| C2 | 4 | 7 | 2 | 31 |
| G | 5 | 11 | 0 | 0 |
| ? | 0 | 0 | 1 | 76 |
| **Total** | **78** | **186** | **42** | **203** |

Located sites on executed paths, by methods blocked:

| # | Blocks | Owner | Status | Method | IL | Category |
| ---: | ---: | --- | ---: | --- | --- | --- |
| 1 | 18 | B | -2 | System.SpanHelpers::SequenceCompareTo | 0x00c9 | value-type instance call (managed receiver address): System.Char::CompareTo |
| 2 | 10 | B | -2 | System.Threading.Lock/State::TryLockAfterSpinLoop | 0x0013 | value-type instance call (managed receiver address): System.Threading.Lock/State::.ctor |
| 3 | 9 | B | -2 | Interop/User32::TranslateMessage | 0x0001 | opcode: stloc.0 |
| 4 | 7 | A | -2 | Microsoft.Win32.SafeHandles.SafeAccessTokenHandle::get_IsInvalid | 0x0001 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 5 | 7 | B | -2 | System.Runtime.Versioning.FrameworkName::.ctor | 0x0029 | opcode: stloc.1 |
| 6 | 6 | B | -2 | System.Drawing.Font::GetHeight | 0x002d | opcode: ldloca.s |
| 7 | 5 | G | -1 | System.Activator::CreateInstance | 0x0019 | callvirt (linked target or signature): System.RuntimeType::CreateInstanceOfT |
| 8 | 5 | C | -2 | System.Enum::TryFormatUnconstrained | 0x001a | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 9 | 5 | B | -2 | System.Runtime.InteropServices.SafeHandle::.ctor | 0x0027 | instance field ldflda: System.Runtime.InteropServices.SafeHandle::_fullyInitialized |
| 10 | 4 | B | -2 | System.Threading.Tasks.Task::RunContinuations | 0x00b6 | opcode: stloc.3 |
| 11 | 3 | B | -2 | Interop/Kernel32::GetCurrentProcessorNumberEx | 0x0008 | opcode: stloc.0 |
| 12 | 3 | B | -2 | System.Buffers.SearchValues::TryGetSingleRange | 0x00c8 | opcode: ldloca.s |
| 13 | 3 | C2 | -2 | System.ComAwareWeakReference::ObjectToComWeakRef | 0x000d | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 14 | 3 | B | -2 | System.Drawing.Font::ToHfont | 0x0014 | opcode: ldloca.s |
| 15 | 3 | B | -2 | System.Drawing.Graphics::get_DpiY | 0x0007 | opcode: ldloca.s |
| 16 | 3 | B | -2 | System.Globalization.CompareInfo::Compare | 0x001e | opcode: ldloca.s |
| 17 | 3 | B | -2 | System.ParseNumbers::GrabInts | 0x001b | opcode: ldarga.s |
| 18 | 3 | B | -2 | System.Runtime.InteropServices.ComWrappers::CreateManagedObjectWrapper | 0x002d | opcode: stloc.2 |
| 19 | 3 | B | -2 | System.Windows.Forms.NativeWindow/WindowClass::RegisterClass | 0x0092 | opcode: ldloca.s |
| 20 | 2 | B | -2 | Interop/Kernel32::GetProcessMemoryInfo | 0x0001 | opcode: stloc.1 |
| 21 | 2 | B | -2 | Interop/Kernel32::GetThreadIOPendingFlag | 0x0004 | opcode: stloc.2 |
| 22 | 2 | C | -2 | System.AppContext::GetBaseDirectoryCore | 0x000c | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_Location |
| 23 | 2 | C | -2 | System.Diagnostics.Metrics.MeterListener::.ctor | 0x001a | delegate target (ldftn): System.Diagnostics.Metrics.MeterListener/<>c::<.ctor>b__10_0 |
| 24 | 2 | B | -2 | System.Diagnostics.Tracing.EventSource::Initialize | 0x00d1 | opcode: ldloc.s |
| 25 | 2 | C | -2 | System.Diagnostics.Tracing.FrameworkEventSource::ThreadPoolEnqueueWorkObject | 0x0002 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 26 | 2 | A | -2 | System.Drawing.Font::Dispose | 0x0031 | exception filter |
| 27 | 2 | B | -2 | System.Drawing.Font::Initialize | 0x00b0 | opcode: ldloca.s |
| 28 | 2 | C | -2 | System.Drawing.ImageAnimator::StopAnimate | 0x0087 | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 29 | 2 | B | -2 | System.Guid::.ctor | 0x0029 | opcode: stobj: System.Guid |
| 30 | 2 | B | -2 | System.Net.Dns::GetHostAddressesCore | 0x0009 | opcode: castclass: TypeSpecification |
| 31 | 2 | B | -2 | System.String::Split | 0x0001 | opcode: ldarga.s |
| 32 | 2 | A | -2 | System.Threading.WindowsThreadPool::RequestWorkerThread | 0x0030 | static field with type initializer: System.Threading.WindowsThreadPool::s_work |
| 33 | 2 | B | -2 | System.Windows.Forms.Application/ComponentThreadContext::<get_ComponentManager>g__GetEx... | 0x0011 | opcode: ldloca.s |
| 34 | 2 | C | -2 | System.Windows.Forms.ButtonBase::OnFrameChanged | 0x0023 | delegate target (ldftn): System.Windows.Forms.ButtonBase::OnFrameChanged |
| 35 | 2 | G | -1 | System.Windows.Forms.Control::CreateControl | 0x0046 | virtual dispatch (receiver not proven exact): System.Windows.Forms.Layout.ArrangedElementCollection::CopyTo |
| 36 | 2 | C2 | -2 | System.Windows.Forms.Control/ActiveXImpl::get_AmbientFont | 0x0033 | explicit-layout field: Windows.Win32.System.Variant.VARIANT/_Anonymous_e__Union/_Anonymous_e__Struct/_Anonymou... |
| 37 | 2 | B | -2 | System.Windows.Forms.ImageList::CreateBitmap | 0x00f9 | value-type instance call (managed receiver address): System.Drawing.Size::Equals |
| 38 | 2 | G | -1 | System.Windows.Forms.ImeContext::SetImeStatus | 0x0093 | opcode: conv.u |
| 39 | 2 | C | -2 | System.Windows.Forms.ThreadExceptionDialog::.ctor | 0x03b4 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_Location |
| 40 | 2 | B | -2 | System.Windows.Forms.ToolStripItem::DoDragDrop | 0x006e | opcode: ldloca.s |
| 41 | 2 | C | -2 | System.Windows.Forms.ToolStripManager::Merge | 0x0049 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 42 | 2 | B | -2 | Windows.Win32.PInvoke::UiaDisconnectProvider | 0x0014 | opcode: ldloca.s |
| 43 | 2 | B | -2 | Windows.Win32.UI.Controls.ToolInfoWrapper'1::.ctor | 0x0021 | value-type instance call (managed receiver address): Windows.Win32.UI.Controls.ToolInfoWrapper'1::.ctor |
| 44 | 1 | G | -1 | Microsoft.Win32.SystemEvents::InvokeMarshaledCallbacks | 0x005b | callvirt (linked target or signature): System.Delegate::DynamicInvoke |
| 45 | 1 | B | -2 | System.BitConverter::ToInt32 | 0x002c | generic method instantiation: System.Runtime.CompilerServices.Unsafe::ReadUnaligned |
| 46 | 1 | C | -2 | System.Diagnostics.Metrics.Meter::Initialize | 0x0036 | delegate target (ldftn): System.Diagnostics.Metrics.Meter/<>c::<Initialize>b__15_0 |
| 47 | 1 | A | -2 | System.Diagnostics.Metrics.MetricsEventSource/CommandHandler::OnEventCommand | 0x0466 | exception filter |
| 48 | 1 | B | -2 | System.Diagnostics.Metrics.RuntimeMetrics::.cctor | 0x004f | opcode: stloc.1 |
| 49 | 1 | B | -2 | System.Drawing.Font::.ctor | 0x0038 | opcode: ldloca.s |
| 50 | 1 | C | -2 | System.Drawing.Font::CreateNativeFont | 0x004e | opcode: constrained.: System.Drawing.FontStyle |
| 51 | 1 | G | -1 | System.Drawing.Graphics::get_TextRenderingHint | 0x0009 | opcode: conv.u |
| 52 | 1 | C | -2 | System.Drawing.Icon::.ctor | 0x001e | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetManifestResourceStream |
| 53 | 1 | B | -2 | System.Drawing.Internal.SystemColorTracker::GarbageCollectList | 0x0029 | generic method instantiation: System.Array::Resize |
| 54 | 1 | B | -2 | System.Net.NetEventSource::Format | 0x0068 | opcode: isinst: System.Collections.ICollection |
| 55 | 1 | A | -2 | System.Net.Sockets.Socket::Connect | 0x00b6 | exception filter |
| 56 | 1 | C2 | -2 | System.Runtime.InteropServices.Marshal::GetExceptionForHRInternal | 0x0006 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 57 | 1 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference | 0x0001 | generic method instantiation: System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference |
| 58 | 1 | B | -2 | System.Threading.CancellationToken::.ctor | 0x000c | value-type instance call (managed receiver address): System.Threading.CancellationToken::.ctor |
| 59 | 1 | B | -2 | System.Threading.LowLevelLifoSemaphore/Counts::op_Equality | 0x0003 | value-type instance call (managed receiver address): System.Threading.LowLevelLifoSemaphore/Counts::Equals |
| 60 | 1 | A | -2 | System.Threading.PortableThreadPool::RequestWorker | 0x000b | call (linked target or signature): System.Threading.Interlocked::Increment |
| 61 | 1 | A | -2 | System.Threading.PortableThreadPool/WorkerThread::TakeActiveRequest | 0x001f | call (linked target or signature): System.Threading.Interlocked::CompareExchange |
| 62 | 1 | B | -2 | System.Threading.Tasks.TaskToAsyncResult/TaskAsyncResult::.ctor | 0x005b | value-type instance call (managed receiver address): System.Runtime.CompilerServices.ConfiguredTaskAwaitable/ConfiguredTaskAwaiter::OnCompleted |
| 63 | 1 | C2 | -2 | System.Threading.Thread::Join | 0x001c | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 64 | 1 | B | -2 | System.Windows.Forms.ButtonInternal.ButtonBaseAdapter/LayoutOptions::Layout | 0x00ad | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 65 | 1 | B | -2 | System.Windows.Forms.Control::set_BackColor | 0x0007 | value-type instance call (managed receiver address): System.Drawing.Color::Equals |
| 66 | 1 | B | -2 | System.Windows.Forms.ControlPaint::CreateHBitmapTransparencyMask | 0x0057 | opcode: ldloca.s |
| 67 | 1 | B | -2 | System.Windows.Forms.Form::UpdateFormStyles | 0x0017 | value-type instance call (managed receiver address): System.Drawing.Size::Equals |
| 68 | 1 | B | -2 | System.Windows.Forms.Form::UpdateWindowState | 0x0036 | opcode: ldloca.s |
| 69 | 1 | A | -2 | System.Windows.Forms.ListControl::GetItemText | 0x010e | exception filter |
| 70 | 1 | B | -2 | System.Windows.Forms.MdiClient::SetWindowRgn | 0x003d | value-type instance call (managed receiver address): Windows.Win32.Graphics.Gdi.RegionScope::.ctor |
| 71 | 1 | C | -2 | System.Windows.Forms.PropertyStore::AddOrRemoveValue | 0x002f | opcode: constrained.: TypeSpecification |
| 72 | 1 | C | -2 | System.Windows.Forms.ScaleHelper::GetIconResourceAsBestMatchBitmap | 0x000d | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetManifestResourceStream |
| 73 | 1 | B | -2 | System.Windows.Forms.SystemInformation::GetMenuFontHelper | 0x000b | opcode: ldloca.s |
| 74 | 1 | B | -2 | Windows.Win32.Graphics.Gdi.SelectObjectScope::Dispose | 0x0001 | value-type field ldflda: Windows.Win32.Graphics.Gdi.SelectObjectScope::_hdc |
| 75 | 1 | B | -2 | Windows.Win32.PInvokeCore::GetClientRect | 0x0001 | opcode: stloc.1 |
| 76 | 1 | B | -2 | Windows.Win32.PInvokeCore::GetIconInfo | 0x0001 | opcode: stloc.1 |
| 77 | 1 | B | -2 | Windows.Win32.PInvokeCore::GetWindowRect | 0x0001 | opcode: stloc.1 |
| 78 | 1 | B | -2 | Windows.Win32.PInvokeCore::MapWindowPoints | 0x0001 | opcode: stloc.1 |

Method-level causes on executed paths:

| # | Methods | Owner | Status | Cause | Examples |
| ---: | ---: | --- | ---: | --- | --- |
| 1 | 76 | ? | -2 | method-level: no distinguishing signature or local type | System.Windows.Forms.Control::set_Text; System.Windows.Forms.Form::Dispose |
| 2 | 29 | C2 | -2 | P/Invoke target | WinFormsReference.ReferenceForm::.ctor; WinFormsReference.Program::Main |
| 3 | 19 | A | -2 | static constructor body/header | System.Threading.ThreadPool::.cctor; System.DateTimeOffset::.cctor |
| 4 | 16 | B | -2 | method-level: managed byref: System.Windows.Forms.Message& | System.Windows.Forms.Control::WmEraseBkgnd; System.Windows.Forms.Control::WndProc |
| 5 | 7 | A | -2 | method-level: generic method definition: feature: generic method definition | System.Windows.Forms.PropertyStore::TryGetValue; Windows.Win32.ComHelpers::TryGetComPointer |
| 6 | 4 | B | -2 | method-level: pinned local: Int32& pinned | System.Drawing.Icon::BmpFrame; System.Windows.Forms.ButtonBase::get_Image |
| 7 | 3 | A | -2 | method-level: reference type: System.Net.FtpControlStream | System.Net.FtpWebRequest::CreateConnection; System.Net.FtpWebRequest::SubmitRequest |
| 8 | 3 | A | -2 | method-level: value type: System.Windows.Forms.ScreenDcCache/ScreenDcScope | System.Windows.Forms.ScreenDcCache::Acquire; System.Windows.Forms.GdiCache::GetScreenHdc |
| 9 | 3 | B | -2 | method-level: generic value-type instantiation: System.BufferScope'1<Byte> | System.Windows.Forms.ScaleHelper::ScaleSmallIconToDpi; System.Drawing.Icon::Initialize |
| 10 | 3 | B | -2 | method-level: managed byref: Interop/User32/MSG& | Interop/User32::DispatchMessageW; Interop/User32::GetMessageW |
| 11 | 3 | A | -2 | method-level: reference type: System.Net.ResponseDescription | System.Net.FtpControlStream::QueueOrCreateDataConection; System.Net.FtpControlStream::PipelineCallback |
| 12 | 2 | C2 | -2 | method-level: value type: Windows.Win32.System.Variant.VARIANT | System.Windows.Forms.Label::OnTextChanged; System.Windows.Forms.TextBoxBase::RaiseAccessibilityTextChangedEvent |
| 13 | 2 | B | -2 | method-level: managed byref: UInt64& | Interop/Kernel32::QueryUnbiasedInterruptTime; System.Threading.TimerQueue::get_TickCount64 |
| 14 | 2 | B | -2 | method-level: member of generic type: feature: member of generic type | System.Buffers.SharedArrayPool'1::Return; System.Buffers.ArrayPool'1::get_Shared |
| 15 | 2 | A | -2 | method-level: declaring reference type: declaring Interop/NtDll | Interop/NtDll::RtlGetVersion; Interop/NtDll::RtlGetVersionEx |
| 16 | 2 | A | -2 | method-level: value type: System.Numerics.Vector2 | System.Drawing.Graphics::GetContextInfo; System.Drawing.Graphics::GetContextInfo |
| 17 | 2 | B | -2 | method-level: managed byref: System.Drawing.Interop.LOGFONT& | System.Drawing.Font::FromLogFont; System.Drawing.Font::ToLogFont |
| 18 | 1 | A | -2 | method-level: enum: System.Net.FtpWebRequest/RequestStage | System.Net.FtpWebRequest::BeginGetResponse |
| 19 | 1 | A | -2 | method-level: value type: Windows.Win32.Foundation.HINSTANCE | System.Windows.Forms.NativeWindow::CreateHandle |
| 20 | 1 | A | -2 | method-level: value type: System.Threading.ThreadBlockingInfo/Scope | System.Threading.Lock::TryEnterSlow |
| 21 | 1 | A | -2 | method-level: value type: Windows.Win32.Graphics.Gdi.HBRUSH | System.Windows.Forms.Control::Dispose |
| 22 | 1 | B | -2 | method-level: managed byref: Char& | System.IO.Path::<GetTempPath>g__GetTempPathW\|62_0 |
| 23 | 1 | B | -2 | method-level: managed byref: System.Text.ValueStringBuilder& | System.IO.Path::GetTempPath |
| 24 | 1 | B | -2 | method-level: managed byref: Interop/Kernel32/PROCESSOR_NUMBER& | Interop/Kernel32::GetCurrentProcessorNumberEx |
| 25 | 1 | B | -2 | method-level: managed byref: Windows.Win32.System.Threading.STARTUPINFOW& | Windows.Win32.PInvoke::GetStartupInfo |
| 26 | 1 | B | -2 | method-level: generic value-type instantiation: Windows.Win32.Foundation.ComScope'1<Windows.Win32.UI.Accessibility.IRawElementProviderS... | Windows.Win32.PInvoke::UiaDisconnectProvider |
| 27 | 1 | A | -2 | method-level: value type: System.Windows.Forms.Message | System.Windows.Forms.Application/ThreadContext::PreTranslateMessage |
| 28 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripDropDownClosingEventArgs | System.Windows.Forms.ToolStripDropDown::SetVisibleCore |
| 29 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.ScaleHelper/DpiAwarenessScope | System.Windows.Forms.ScaleHelper/DpiAwarenessScope::Dispose |
| 30 | 1 | A | -2 | method-level: value type: Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT | System.Windows.Forms.Form::RecreateHandleCore |
| 31 | 1 | A | -2 | method-level: unmanaged pointer: Windows.Win32.UI.WindowsAndMessaging.WNDCLASSW* | Windows.Win32.PInvoke::RegisterClass |
| 32 | 1 | A | -2 | method-level: interface type: Windows.Win32.UI.Accessibility.IAccessible/Interface | Windows.Win32.UI.Accessibility.AccessibleDispatch::.ctor |
| 33 | 1 | A | -2 | runtime internal call | System.Drawing.Drawing2D.Matrix::DisposeInternal |
| 34 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripMenuItem/ToolStripMenuItemInternalLayout | System.Windows.Forms.ToolStripMenuItem::OnPaint |
| 35 | 1 | A | -2 | method-level: interface type: System.Drawing.IGraphics | System.Windows.Forms.PaintEventArgs::System.Drawing.IGraphicsHdcProvider.GetGraphics |
| 36 | 1 | B | -2 | method-level: managed byref: Interop/User32/WNDCLASS& | Interop/User32::RegisterClassW |
| 37 | 1 | A | -2 | method-level: value type: System.Runtime.InteropServices.Marshalling.AnsiStringMarshaller/ManagedToUnmanagedIn | Interop/Kernel32::GetProcAddress |
| 38 | 1 | B | -2 | method-level: managed byref: System.Threading.ExecutionContext& | System.Net.ContextAwareResult::CaptureOrComplete |
| 39 | 1 | B | -2 | method-level: managed byref: Microsoft.Win32.SafeHandles.SafeAccessTokenHandle& | Interop/Kernel32::DuplicateHandle |
| 40 | 1 | B | -2 | method-level: managed byref: UInt32& | System.Security.Principal.WindowsIdentity::DuplicateAccessToken |
| 41 | 1 | B | -2 | method-level: managed byref: System.IO.Stream& | System.Net.CommandStream::PostReadCommandProcessing |
| 42 | 1 | A | -2 | method-level: reference type: System.Net.CommandStream | System.Net.CommandStream::Abort |
