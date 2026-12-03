| # | Blocks | Owner | Status | Method | IL | Category |
| ---: | ---: | --- | ---: | --- | --- | --- |
| 1 | 1216 | B | -2 | System.Buffers.SearchValues::TryGetSingleRange | 0x00c8 | opcode: ldloca.s |
| 2 | 607 | B | -2 | System.SpanHelpers::SequenceCompareTo | 0x00c9 | value-type instance call (managed receiver address): System.Char::CompareTo |
| 3 | 119 | B | -2 | System.ParseNumbers::GrabInts | 0x001b | opcode: ldarga.s |
| 4 | 114 | B | -2 | System.String::IndexOf | 0x0001 | instance field ldflda: System.String::_firstChar |
| 5 | 58 | A | -2 | System.Globalization.CalendarData::LoadCalendarDataFromSystemCore | 0x0070 | call (linked target or signature): System.Globalization.CalendarData::InsertOrSwapOverride |
| 6 | 57 | C2 | -2 | System.ComAwareWeakReference::ObjectToComWeakRef | 0x000d | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 7 | 57 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference | 0x0001 | generic method instantiation: System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference |
| 8 | 52 | A | -2 | System.Diagnostics.Tracing.PropertyValue::GetFactory | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 9 | 50 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEventWithRelatedActivityIdCore | 0x0072 | opcode: ldloca.s |
| 10 | 47 | C | -2 | System.Enum::TryFormatUnconstrained | 0x001a | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 11 | 46 | B | -2 | System.Runtime.InteropServices.SafeHandle::.ctor | 0x0027 | instance field ldflda: System.Runtime.InteropServices.SafeHandle::_fullyInitialized |
| 12 | 45 | B | -2 | System.String::GetRawStringDataAsUInt8 | 0x0001 | instance field ldflda: System.String::_firstChar |
| 13 | 43 | B | -2 | System.Runtime.Versioning.FrameworkName::.ctor | 0x0029 | opcode: stloc.1 |
| 14 | 43 | B | -2 | System.Threading.Lock/State::TryLockAfterSpinLoop | 0x0013 | value-type instance call (managed receiver address): System.Threading.Lock/State::.ctor |
| 15 | 40 | B | -2 | System.Drawing.Internal.SystemColorTracker::GarbageCollectList | 0x0029 | generic method instantiation: System.Array::Resize |
| 16 | 37 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::AsBytes | 0x002f | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 17 | 37 | A | -2 | System.Text.Json.Serialization.JsonConverter'1::.ctor | 0x0026 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsValueType |
| 18 | 34 | B | -2 | Windows.Win32.UI.Controls.ToolInfoWrapper'1::.ctor | 0x0021 | value-type instance call (managed receiver address): Windows.Win32.UI.Controls.ToolInfoWrapper'1::.ctor |
| 19 | 32 | B | -2 | System.Windows.Forms.SystemInformation::GetMenuFontHelper | 0x000b | opcode: ldloca.s |
| 20 | 28 | B | -2 | Interop/User32::TranslateMessage | 0x0001 | opcode: stloc.0 |
| 21 | 28 | B | -2 | System.Collections.Concurrent.ConcurrentDictionary'2::AreAllBucketsEmpty | 0x0012 | member of generic type: System.Span'1::op_Implicit |
| 22 | 28 | C2 | -2 | System.ComAwareWeakReference::ComWeakRefToObject | 0x0008 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 23 | 24 | B | -2 | System.Diagnostics.Tracing.EventSource::Initialize | 0x00d1 | opcode: ldloc.s |
| 24 | 23 | B | -2 | System.String::GetRawStringData | 0x0001 | instance field ldflda: System.String::_firstChar |
| 25 | 22 | B | -2 | System.Security.Cryptography.OidLookup::InitializeLookupDictionaries | 0x000a | opcode: ldloca.s |
| 26 | 21 | B | -2 | System.String::Join | 0x0010 | member of generic type: System.ReadOnlySpan'1::op_Implicit |
| 27 | 21 | B | -2 | Windows.Win32.Foundation.RECT::.ctor | 0x001d | value-type instance call (managed receiver address): Windows.Win32.Foundation.RECT::.ctor |
| 28 | 20 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEvent | 0x001f | opcode: stloc.1 |
| 29 | 20 | B | -2 | System.Net.NetEventSource::Format | 0x00c4 | member of generic type: System.ReadOnlySpan'1::op_Implicit |
| 30 | 19 | G | -1 | System.Activator::CreateInstance | 0x0019 | callvirt (linked target or signature): System.RuntimeType::CreateInstanceOfT |
| 31 | 17 | B | -2 | Microsoft.Win32.SystemEvents/SystemEventInvokeInfo::InvokeCallback | 0x0007 | opcode: castclass: TypeSpecification |
| 32 | 17 | B | -2 | System.MemoryExtensions::AsSpan | 0x005f | value-type newobj: System.Span'1::.ctor |
| 33 | 15 | C2 | -2 | System.DateTime::get_UtcNow | 0x000a | opcode: calli: ModuleDefinition |
| 34 | 15 | C | -2 | System.Drawing.ImageAnimator::StopAnimate | 0x0087 | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 35 | 15 | C2 | -2 | System.Exception::CaptureDispatchState | 0x0006 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 36 | 15 | C2 | -2 | System.Runtime.InteropServices.Marshal::GetExceptionForHRInternal | 0x0006 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 37 | 15 | B | -2 | System.Threading.Tasks.Task/ContingentProperties::UnregisterCancellationCallback | 0x0013 | value-type instance call (managed receiver address): System.Threading.CancellationTokenRegistration::Dispose |
| 38 | 14 | B | -2 | System.Globalization.CultureData::nativeEnumTimeFormats | 0x001c | opcode: ldloca.s |
| 39 | 14 | B | -2 | System.Guid::.ctor | 0x0029 | opcode: stobj: System.Guid |
| 40 | 14 | A | -2 | System.IO.Strategies.DerivedFileStreamStrategy::.ctor | 0x0016 | call (linked target or signature): System.IO.Strategies.FileStreamStrategy::set_IsDerived |
| 41 | 14 | B | -2 | System.Net.NetEventSource::Format | 0x0068 | opcode: isinst: System.Collections.ICollection |
| 42 | 14 | A | -2 | System.Threading.Win32ThreadPoolNativeOverlapped::Free | 0x0017 | static field: System.Threading.Win32ThreadPoolNativeOverlapped::s_freeList |
| 43 | 13 | G | -1 | System.Threading.Overlapped::GCHandleRef | 0x001b | opcode: ret |
| 44 | 13 | A | -2 | System.Threading.TimerQueue::.cctor | 0x000f | static field with type initializer: System.Threading.TimerQueue::s_tickCountToTimeMap |
| 45 | 13 | B | -2 | System.Windows.Forms.ToolStripDropDownMenu::UpdateScrollButtonLocations | 0x0069 | value-type instance call (managed receiver address): System.Drawing.Point::.ctor |
| 46 | 13 | B | -2 | System.Windows.Forms.ToolStripItemCollection::CopyTo | 0x0007 | opcode: stloc.0 |
| 47 | 12 | C | -2 | System.ArgumentOutOfRangeException::ThrowIfGreaterThan | 0x0003 | opcode: constrained.: TypeSpecification |
| 48 | 12 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEventVarargs | 0x0091 | opcode: ldloca.s |
| 49 | 12 | A | -2 | System.Globalization.JapaneseCalendar::IcuGetJapaneseEras | 0x0013 | call (linked target or signature): System.Globalization.CalendarData::EnumCalendarInfo |
| 50 | 12 | B | -2 | System.Linq.Enumerable::ToArray | 0x0019 | opcode: isinst: System.Collections.Generic.ICollection'1 |
| 51 | 12 | B | -2 | System.Net.NetEventSource::Format | 0x00c4 | member of generic type: System.ReadOnlySpan'1::op_Implicit |
| 52 | 12 | C2 | -2 | System.Runtime.InteropServices.ComWrappers::CreateDefaultIUnknownVftbl | 0x0029 | call (linked target or signature): System.Runtime.InteropServices.ComWrappers::GetIUnknownImpl |
| 53 | 12 | A | -2 | System.Text.Json.Serialization.JsonConverter::.ctor | 0x0026 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverter |
| 54 | 12 | B | -2 | System.Text.StringBuilder::.ctor | 0x0088 | opcode: ldloca.s |
| 55 | 12 | C | -2 | System.ThrowHelper::ThrowObjectDisposedException | 0x000c | virtual dispatch (receiver not proven exact): System.Type::get_FullName |
| 56 | 12 | C | -2 | System.Windows.Forms.ThreadExceptionDialog::.ctor | 0x03b4 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_Location |
| 57 | 11 | B | -2 | System.Attribute::GetCustomAttributes | 0x007d | opcode: castclass: TypeSpecification |
| 58 | 11 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEvent | 0x005b | opcode: stloc.s |
| 59 | 11 | B | -2 | System.Drawing.SystemPens::FromSystemColor | 0x003a | opcode: isinst: TypeSpecification |
| 60 | 11 | B | -2 | System.Environment::FailFast | 0x0001 | value-type newobj: System.Runtime.CompilerServices.StackCrawlMarkHandle::.ctor |
| 61 | 11 | B | -2 | System.Net.NetEventSource::Format | 0x00c4 | member of generic type: System.ReadOnlySpan'1::op_Implicit |
| 62 | 11 | B | -2 | System.Runtime.CompilerServices.ConditionalWeakTable'2/Container::Finalize | 0x00b4 | value-type instance call (managed receiver address): System.Runtime.DependentHandle::Dispose |
| 63 | 11 | C2 | -2 | System.Signature::Init | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 64 | 11 | A | -2 | System.Text.StringBuilder::set_Length | 0x00ab | call (linked target or signature): System.Array::Copy |
| 65 | 11 | B | -2 | System.Threading.Tasks.Task::RunContinuations | 0x00b6 | opcode: stloc.3 |
| 66 | 11 | B | -2 | System.Uri::GetComponentsHelper | 0x0088 | value-type instance call (managed receiver address): System.UInt16::ToString |
| 67 | 11 | B | -2 | System.Value::GetValue | 0x0001 | opcode: ldloca.s |
| 68 | 11 | C | -2 | System.Windows.Forms.PropertyStore::AddOrRemoveValue | 0x002f | opcode: constrained.: TypeSpecification |
| 69 | 10 | A | -2 | Microsoft.Win32.SafeHandles.SafeAccessTokenHandle::get_IsInvalid | 0x0001 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 70 | 10 | C | -2 | System.AppContext::GetBaseDirectoryCore | 0x000c | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_Location |
| 71 | 10 | C | -2 | System.Diagnostics.Tracing.FrameworkEventSource::ThreadPoolEnqueueWorkObject | 0x0002 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 72 | 10 | B | -2 | System.Drawing.Font::GetHeight | 0x002d | opcode: ldloca.s |
| 73 | 10 | B | -2 | System.String::IndexOf | 0x0024 | instance field ldflda: System.String::_firstChar |
| 74 | 10 | B | -2 | System.String::Split | 0x0001 | opcode: ldarga.s |
| 75 | 10 | B | -2 | System.Threading.SpinLock::Enter | 0x0026 | value-type static call: System.Threading.SpinLock::CompareExchange |
| 76 | 10 | A | -2 | System.Windows.Forms.ListControl::GetItemText | 0x010e | exception filter |
| 77 | 9 | G | -1 | System.Enum::ValidateRuntimeType | 0x0016 | callvirt (linked target or signature): System.RuntimeType::get_IsActualEnum |
| 78 | 9 | B | -2 | System.GC::<AllocateUninitializedArray>g__AllocateNewArrayWorker\|77_0 | 0x0023 | opcode: ldloca.s |
| 79 | 9 | B | -2 | System.Number::UInt32ToDecChars | 0x006d | opcode: stobj: TypeSpecification |
| 80 | 9 | B | -2 | System.Reflection.MethodBaseInvoker::.ctor | 0x002a | instance field ldflda: System.Reflection.MethodBaseInvoker::_invokerArgFlags |
| 81 | 9 | B | -2 | System.Threading.Tasks.TplEventSource::TraceOperationBegin | 0x0026 | opcode: stloc.1 |
| 82 | 9 | C2 | -2 | System.Threading.Thread::Initialize | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 83 | 9 | B | -2 | System.Windows.Forms.ListBox::NativeUpdateSelection | 0x00bf | opcode: ldloc.s |
| 84 | 8 | G | -1 | System.ComponentModel.TypeDescriptor::GetPropertiesImpl | 0x00f9 | interface dispatch: System.Collections.ICollection::CopyTo |
| 85 | 8 | B | -2 | System.Diagnostics.StackTrace::ToString | 0x01df | opcode: ldloca.s |
| 86 | 8 | B | -2 | System.Drawing.SystemBrushes::FromSystemColor | 0x003a | opcode: isinst: TypeSpecification |
| 87 | 8 | B | -2 | System.Globalization.CompareInfo::Compare | 0x001e | opcode: ldloca.s |
| 88 | 8 | B | -2 | System.Globalization.DateTimeFormatInfo::GetMergedPatterns | 0x0011 | opcode: castclass: TypeSpecification |
| 89 | 8 | B | -2 | System.Reflection.Emit.SignatureHelper::AddOneArgTypeHelper | 0x0003 | call (linked target or signature): System.Reflection.Emit.SignatureHelper::AddOneArgTypeHelperWorker |
| 90 | 8 | B | -2 | System.Reflection.MetadataEnumResult::get_Item | 0x0012 | value-type field ldflda: System.Reflection.MetadataEnumResult::_smallResult |
| 91 | 8 | C | -2 | System.Text.Json.Serialization.Metadata.JsonPropertyInfo::Configure | 0x0036 | callvirt (linked target or signature): System.Text.Json.JsonSerializerOptions::GetTypeInfoInternal |
| 92 | 8 | B | -2 | System.Threading.LowLevelLifoSemaphore/Counts::op_Equality | 0x0003 | value-type instance call (managed receiver address): System.Threading.LowLevelLifoSemaphore/Counts::Equals |
| 93 | 8 | C | -2 | System.Threading.Tasks.Task/<>c::<.cctor>b__288_0 | 0x0006 | virtual dispatch (receiver not proven exact): System.Threading.Tasks.Task::InnerInvoke |
| 94 | 8 | A | -2 | System.Threading.Win32ThreadPoolNativeOverlapped::AllocateNew | 0x0004 | static field: System.Threading.Win32ThreadPoolNativeOverlapped::s_freeList |
| 95 | 8 | B | -2 | System.Type::FilterAttributeImpl | 0x00da | opcode: castclass: System.Reflection.FieldInfo |
| 96 | 8 | G | -1 | System.Windows.Forms.Control::CreateControl | 0x0046 | virtual dispatch (receiver not proven exact): System.Windows.Forms.Layout.ArrangedElementCollection::CopyTo |
| 97 | 8 | C | -2 | System.Windows.Forms.ItemArray::IndexOf | 0x003e | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 98 | 8 | C | -2 | System.Windows.Forms.ScaleHelper::GetIconResourceAsBestMatchBitmap | 0x000d | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetManifestResourceStream |
| 99 | 7 | B | -2 | Interop/Advapi32::EventActivityIdControl | 0x0001 | opcode: stloc.1 |
| 100 | 7 | B | -2 | Interop/Kernel32::GetCurrentProcessorNumberEx | 0x0008 | opcode: stloc.0 |
| 101 | 7 | B | -2 | Microsoft.Win32.SafeHandles.SafeFileHandle/OverlappedValueTaskSource::ReleaseResources | 0x000d | value-type instance call (managed receiver address): System.Threading.CancellationTokenRegistration::Dispose |
| 102 | 7 | G | -1 | System.Buffers.SharedArrayPool'1::Return | 0x0062 | value-type newobj: System.Buffers.SharedArrayPoolThreadLocalArray::.ctor |
| 103 | 7 | B | -2 | System.Collections.Generic.List'1::.ctor | 0x0011 | opcode: isinst: System.Collections.Generic.ICollection'1 |
| 104 | 7 | A | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::.cctor | 0x0013 | static field with type initializer: System.ComponentModel.ReflectTypeDescriptionProvider::s_typeConstructor |
| 105 | 7 | A | -2 | System.ComponentModel.TypeDescriptor::NodeFor | 0x0047 | call (linked target or signature): System.Type::op_Equality |
| 106 | 7 | C | -2 | System.Diagnostics.ActivitySource::.ctor | 0x0044 | delegate target (ldftn): System.Diagnostics.ActivitySource/<>c::<.ctor>b__7_1 |
| 107 | 7 | C | -2 | System.Diagnostics.Tracing.CounterGroup::RegisterCommandCallback | 0x0007 | delegate target (ldftn): System.Diagnostics.Tracing.CounterGroup::OnEventSourceCommand |
| 108 | 7 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEvent | 0x003d | opcode: stloc.3 |
| 109 | 7 | C | -2 | System.Drawing.ColorTable::FillWithProperties | 0x0003 | virtual dispatch (receiver not proven exact): System.Type::GetProperties |
| 110 | 7 | B | -2 | System.Net.NetEventSource::Format | 0x0068 | opcode: isinst: System.Collections.ICollection |
| 111 | 7 | C | -2 | System.Net.NetEventSource::GetHashCode | 0x0006 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 112 | 7 | B | -2 | System.String::EndsWith | 0x0014 | instance field ldflda: System.String::_firstChar |
| 113 | 7 | B | -2 | System.Value::Create | 0x001b | opcode: ldarga.s |
| 114 | 7 | B | -2 | System.Windows.Forms.Control::InvokeMarshaledCallbackDo | 0x0068 | opcode: castclass: System.EventArgs |
| 115 | 7 | B | -2 | System.Windows.Forms.Form::UpdateFormStyles | 0x0017 | value-type instance call (managed receiver address): System.Drawing.Size::Equals |
| 116 | 6 | G | -1 | Microsoft.Win32.SafeHandles.SafeFileHandle::GetFileOptions | 0x0014 | opcode: conv.u |
| 117 | 6 | G | -1 | System.Activator::CreateInstance | 0x002e | callvirt (linked target or signature): System.RuntimeType::CreateInstanceDefaultCtor |
| 118 | 6 | B | -2 | System.Collections.Generic.HashSet'1::Resize | 0x0042 | opcode: castclass: System.Collections.Generic.IEqualityComparer'1 |
| 119 | 6 | C | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::GetIntrinsicTypeConverter | 0x00a5 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 120 | 6 | C2 | -2 | System.DateTime::GetGetSystemTimeAsFileTimeFnPtr | 0x003a | opcode: calli: ModuleDefinition |
| 121 | 6 | B | -2 | System.Diagnostics.Metrics.RuntimeMetrics::.cctor | 0x004f | opcode: stloc.1 |
| 122 | 6 | B | -2 | System.Diagnostics.StackFrameHelper::InitializeSourceInfo | 0x009e | opcode: ldelema: System.String |
| 123 | 6 | C | -2 | System.Drawing.Icon::.ctor | 0x001e | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetManifestResourceStream |
| 124 | 6 | B | -2 | System.Globalization.CalendarData::GetCalendarsCore | 0x0082 | opcode: stloc.3 |
| 125 | 6 | A | -2 | System.Globalization.CalendricalCalculationsHelper::Nutation | 0x0000 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_CoefficientsA |
| 126 | 6 | B | -2 | System.Globalization.CompareInfo::IndexOf | 0x0017 | opcode: ldloca.s |
| 127 | 6 | B | -2 | System.Globalization.CultureInfo::GetUserDefaultUICulture | 0x004b | opcode: ldloca.s |
| 128 | 6 | B | -2 | System.Memory'1::get_Span | 0x00d7 | value-type newobj: System.Span'1::.ctor |
| 129 | 6 | B | -2 | System.Net.Http.HttpEnvironmentProxy::GetUriFromString | 0x01d8 | opcode: stloc.s |
| 130 | 6 | B | -2 | System.Net.Http.RuntimeSettingParser::ParseDoubleEnvironmentVariableValue | 0x0010 | opcode: ldloca.s |
| 131 | 6 | B | -2 | System.Reflection.MethodInvoker::.ctor | 0x003b | instance field ldflda: System.Reflection.MethodInvoker::_invokerArgFlags |
| 132 | 6 | A | -2 | System.Reflection.NullabilityInfoContext::IsPublicOnly | 0x0042 | call (linked target or signature): System.Enum::HasFlag |
| 133 | 6 | B | -2 | System.Runtime.CompilerServices.Unsafe::BitCast | 0x0035 | opcode: ldarga.s |
| 134 | 6 | B | -2 | System.Text.UTF7Encoding::MakeTables | 0x000e | opcode: ldloca.s |
| 135 | 6 | C2 | -2 | System.Threading.Thread::set_Priority | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 136 | 6 | B | -2 | System.Threading.Thread::StartCore | 0x001f | opcode: stloc.3 |
| 137 | 6 | B | -2 | System.Uri::CreateHostStringHelper | 0x0089 | opcode: ldloca.s |
| 138 | 6 | A | -2 | System.Windows.Forms.Application::get_ColorMode | 0x0000 | static field with type initializer: System.Windows.Forms.Application::s_colorMode |
| 139 | 6 | A | -2 | System.Windows.Forms.Binding::PullData | 0x011e | exception filter |
| 140 | 6 | C | -2 | System.Windows.Forms.ButtonBase::OnFrameChanged | 0x0023 | delegate target (ldftn): System.Windows.Forms.ButtonBase::OnFrameChanged |
| 141 | 6 | B | -2 | System.Windows.Forms.ButtonInternal.ButtonBaseAdapter/LayoutOptions::Layout | 0x00ad | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 142 | 6 | B | -2 | System.Windows.Forms.Screen::.ctor | 0x00ae | opcode: ldloca.s |
| 143 | 6 | B | -2 | Windows.Win32.PInvokeCore::SystemParametersInfo | 0x0001 | opcode: stloc.1 |
| 144 | 6 | B | -2 | Windows.Win32.PInvokeCore::SystemParametersInfo | 0x0001 | opcode: stloc.1 |
| 145 | 5 | C | -2 | System.Buffers.SharedArrayPool'1::Rent | 0x0048 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 146 | 5 | B | -2 | System.Buffers.Text.FormattingHelpers::CountDigits | 0x000e | opcode: ldloca.s |
| 147 | 5 | G | -1 | System.ComponentModel.EventDescriptorCollection::InternalSort | 0x0011 | call (linked target or signature): System.Array::Sort |
| 148 | 5 | G | -1 | System.ComponentModel.PropertyDescriptorCollection::InternalSort | 0x0011 | call (linked target or signature): System.Array::Sort |
| 149 | 5 | B | -2 | System.ComponentModel.TypeDescriptor::GetAttributes | 0x001e | value-type instance call (managed receiver address): System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor::GetAttributes |
| 150 | 5 | B | -2 | System.ComponentModel.TypeDescriptor::GetProperties | 0x001f | value-type instance call (managed receiver address): System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor::GetProperties |
| 151 | 5 | C | -2 | System.Delegate::op_Equality | 0x000e | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 152 | 5 | G | -1 | System.Diagnostics.Activity::.cctor | 0x0006 | static field with type initializer: System.Diagnostics.Activity::s_emptyBaggageTags |
| 153 | 5 | B | -2 | System.Diagnostics.Tracing.EventSource::ObjectIDForEvents | 0x0000 | opcode: ldarga.s |
| 154 | 5 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEventString | 0x0215 | opcode: ldloc.s |
| 155 | 5 | B | -2 | System.Drawing.Font::Initialize | 0x00b0 | opcode: ldloca.s |
| 156 | 5 | G | -1 | System.Drawing.StringFormat::get_FormatFlags | 0x0008 | opcode: conv.u |
| 157 | 5 | B | -2 | System.Globalization.DateTimeFormatInfo::get_MonthNames | 0x000b | opcode: castclass: TypeSpecification |
| 158 | 5 | C | -2 | System.Net.NetEventSource::GetHashCode | 0x0006 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 159 | 5 | B | -2 | System.Net.Sockets.Socket::get_LocalEndPoint | 0x0048 | opcode: ldloc.s |
| 160 | 5 | B | -2 | System.Reflection.Assembly::GetExecutingAssembly | 0x0003 | value-type newobj: System.Runtime.CompilerServices.StackCrawlMarkHandle::.ctor |
| 161 | 5 | G | -1 | System.Reflection.Emit.SignatureHelper::ExpandArray | 0x001b | call (linked target or signature): System.Buffer::BlockCopy |
| 162 | 5 | B | -2 | System.Reflection.Metadata.TypeNameParser::ParseNextTypeName | 0x0019 | value-type field ldflda: System.Reflection.Metadata.TypeNameParser::_inputString |
| 163 | 5 | B | -2 | System.Resources.ResourceReader::ReadUnalignedI4 | 0x0002 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 164 | 5 | C2 | -2 | System.Runtime.InteropServices.Marshal::GetIUnknownForObject | 0x000d | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 165 | 5 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::GetReference | 0x0000 | opcode: ldarga.s |
| 166 | 5 | C2 | -2 | System.RuntimeMethodHandle::InvokeMethod | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 167 | 5 | B | -2 | System.Text.ValueStringBuilder::AppendSpanFormattable | 0x0004 | opcode: initobj: TypeSpecification |
| 168 | 5 | A | -2 | System.Threading.CancellationTokenSource::ExecuteCallbackHandlers | 0x00e3 | exception filter |
| 169 | 5 | G | -1 | System.Threading.Overlapped::Pack | 0x002b | opcode: br.s |
| 170 | 5 | B | -2 | System.Threading.SemaphoreSlim::WaitCore | 0x0142 | value-type instance call (managed receiver address): System.Threading.CancellationTokenRegistration::Dispose |
| 171 | 5 | C | -2 | System.Threading.Tasks.Task::FinishSlow | 0x0069 | delegate target (ldftn): System.Threading.Tasks.Task/<>c::<FinishSlow>b__131_0 |
| 172 | 5 | B | -2 | System.Threading.Tasks.TaskExceptionHolder::AddFaultException | 0x004a | opcode: isinst: System.Collections.Generic.IEnumerable'1 |
| 173 | 5 | C | -2 | System.Type::op_Equality | 0x0020 | virtual dispatch (receiver not proven exact): System.Type::Equals |
| 174 | 5 | A | -2 | System.Uri::GetLocalPath | 0x02a2 | call to runtime internal call: System.String::.ctor |
| 175 | 5 | A | -2 | System.Windows.Forms.Binding::PushData | 0x00a2 | exception filter |
| 176 | 5 | B | -2 | System.Windows.Forms.BindingContext::EnsureListManager | 0x0058 | opcode: isinst: System.Collections.IList |
| 177 | 5 | B | -2 | System.Windows.Forms.ControlPaint/HLSColor::.ctor | 0x00ce | value-type field stfld: System.Windows.Forms.ControlPaint/HLSColor::_saturation |
| 178 | 5 | B | -2 | System.Windows.Forms.Help::ShowHTML10Help | 0x005f | opcode: stloc.s |
| 179 | 5 | B | -2 | System.Windows.Forms.ImageList::CreateBitmap | 0x00f9 | value-type instance call (managed receiver address): System.Drawing.Size::Equals |
| 180 | 5 | G | -1 | System.Windows.Forms.ImeContext::SetImeStatus | 0x0093 | opcode: conv.u |
| 181 | 5 | C | -2 | System.Windows.Forms.ToolStripManager::Merge | 0x0049 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 182 | 5 | G | -1 | System.Windows.Forms.ToolStripPanel::JoinControls | 0x0033 | virtual dispatch (receiver not proven exact): System.Windows.Forms.Layout.ArrangedElementCollection::CopyTo |
| 183 | 5 | B | -2 | Windows.Win32.PInvokeCore::RegisterDragDrop | 0x0023 | opcode: ldloca.s |
| 184 | 4 | A | -2 | Interop/IpHlpApi/FIXED_INFO::get_HostName | 0x0010 | value-type static call: Interop/IpHlpApi/FIXED_INFO::CreateString |
| 185 | 4 | G | -1 | System.Activator::CreateInstance | 0x0067 | callvirt (linked target or signature): System.RuntimeType::CreateInstanceImpl |
| 186 | 4 | C | -2 | System.Collections.Generic.Dictionary'2::Remove | 0x0041 | opcode: constrained.: TypeSpecification |
| 187 | 4 | B | -2 | System.Collections.Generic.Dictionary'2::TryGetValue | 0x0012 | opcode: ldobj: TypeSpecification |
| 188 | 4 | B | -2 | System.ComponentModel.TypeDescriptor::GetConverter | 0x000e | value-type instance call (managed receiver address): System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor::GetConverter |
| 189 | 4 | B | -2 | System.ComponentModel.TypeDescriptor::RegisterType | 0x0015 | generic method instantiation: System.ComponentModel.TypeDescriptionProvider::RegisterType |
| 190 | 4 | C | -2 | System.Diagnostics.Activity::SetCurrent | 0x0034 | virtual dispatch (receiver not proven exact): System.EventHandler'1::Invoke |
| 191 | 4 | B | -2 | System.Diagnostics.Tracing.EventSource::WriteEvent | 0x001f | opcode: stloc.1 |
| 192 | 4 | G | -1 | System.Diagnostics.Tracing.Statics::CreateDefaultTypeInfo | 0x023b | opcode: starg.s |
| 193 | 4 | G | -1 | System.Diagnostics.W3CPropagator::.ctor | 0x0027 | member of generic type: System.Collections.ObjectModel.ReadOnlyCollection'1::.ctor |
| 194 | 4 | B | -2 | System.Drawing.Graphics::get_DpiY | 0x0007 | opcode: ldloca.s |
| 195 | 4 | B | -2 | System.Drawing.Image::LoadGdipImageFromStream | 0x0008 | opcode: ldloca.s |
| 196 | 4 | B | -2 | System.Drawing.Region::Clone | 0x0000 | opcode: ldloca.s |
| 197 | 4 | B | -2 | System.Formats.Nrbf.Utils.TypeNameHelpers::RentAssemblyQualifiedName | 0x0041 | opcode: ldloca.s |
| 198 | 4 | A | -2 | System.Globalization.CalendricalCalculationsHelper::EquationOfTime | 0x0007 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_LambdaCoefficients |
| 199 | 4 | B | -2 | System.Globalization.InvariantModeCasing::ToLower | 0x00d5 | value-type newobj: System.Span'1::.ctor |
| 200 | 4 | B | -2 | System.Globalization.InvariantModeCasing::ToUpper | 0x00d5 | value-type newobj: System.Span'1::.ctor |
| 201 | 4 | B | -2 | System.Globalization.UmAlQuraCalendar::InitDateMapping | 0x0000 | ldtoken (runtime handles): FieldDefinition |
| 202 | 4 | B | -2 | System.IO.StreamReader::CompressBuffer | 0x001b | opcode: ldloca.s |
| 203 | 4 | C | -2 | System.Net.NetEventSource::GetHashCode | 0x0006 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 204 | 4 | A | -2 | System.Net.Sockets.SafeSocketHandle::GetOrAllocateThreadPoolBoundHandle | 0x0079 | exception filter |
| 205 | 4 | B | -2 | System.Net.Sockets.SocketAsyncEventArgs::<CompleteCore>g__CleanupIOCPResult\|169_0 | 0x0006 | value-type instance call (managed receiver address): System.Threading.CancellationTokenRegistration::Dispose |
| 206 | 4 | B | -2 | System.Net.Sockets.SocketAsyncEventArgs::FreePinHandles | 0x001f | value-type instance call (managed receiver address): System.Buffers.MemoryHandle::Dispose |
| 207 | 4 | B | -2 | System.Net.Sockets.SocketAsyncEventArgs::LogBuffer | 0x002c | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 208 | 4 | B | -2 | System.ReadOnlyMemory'1::get_Span | 0x00d7 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 209 | 4 | C | -2 | System.Reflection.CustomAttribute::AddCustomAttributes | 0x0167 | virtual dispatch (receiver not proven exact): System.Reflection.RuntimePropertyInfo::GetSetMethod |
| 210 | 4 | G | -1 | System.Reflection.Emit.DynamicMethod::Init | 0x00e6 | instance field stfld: System.Reflection.Emit.DynamicMethod::_returnType |
| 211 | 4 | B | -2 | System.Reflection.RuntimeCustomAttributeData::.ctor | 0x00a1 | opcode: stloc.0 |
| 212 | 4 | A | -2 | System.Runtime.CompilerServices.RuntimeHelpers::GetMethodTable | 0x0001 | call (linked target or signature): System.Runtime.CompilerServices.RuntimeHelpers::GetMethodTable |
| 213 | 4 | C2 | -2 | System.Runtime.InteropServices.Marshal::GetHRForException | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 214 | 4 | G | -1 | System.RuntimeType::get_IsNullableOfT | 0x0017 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_IsNullable |
| 215 | 4 | B | -2 | System.Security.Cryptography.OidCollection::Add | 0x0021 | generic method instantiation: System.Array::Resize |
| 216 | 4 | B | -2 | System.Security.SecureString::MarshalToString | 0x007a | opcode: ldloca.s |
| 217 | 4 | B | -2 | System.String::CompareOrdinalHelper | 0x0013 | instance field ldflda: System.String::_firstChar |
| 218 | 4 | B | -2 | System.String::LastIndexOf | 0x002f | instance field ldflda: System.String::_firstChar |
| 219 | 4 | B | -2 | System.String::Trim | 0x0011 | opcode: ldelema: System.Char |
| 220 | 4 | A | -2 | System.Text.Json.JsonSerializerOptions::GetTypeInfoNoCaching | 0x0029 | call (linked target or signature): System.Type::op_Inequality |
| 221 | 4 | A | -2 | System.Text.Json.Serialization.ConfigurationList'1::.ctor | 0x0017 | instance field stfld: System.Text.Json.Serialization.ConfigurationList'1::_list |
| 222 | 4 | A | -2 | System.Text.Json.Serialization.Converters.ByteConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 223 | 4 | B | -2 | System.Text.Json.Serialization.Metadata.JsonMetadataServices::PopulateProperties | 0x0020 | value-type instance call (managed receiver address): System.Text.Json.Serialization.Metadata.JsonTypeInfo/PropertyHierarchyResolutionState::... |
| 224 | 4 | B | -2 | System.Text.Json.Utf8JsonWriter::WriteEndMinimized | 0x0028 | opcode: ldloca.s |
| 225 | 4 | B | -2 | System.Text.Json.Utf8JsonWriter::WriteStartMinimized | 0x0031 | opcode: ldloca.s |
| 226 | 4 | A | -2 | System.Threading.Overlapped::FreeNativeOverlapped | 0x0001 | call (linked target or signature): System.Threading.Overlapped::GCHandleCountRef |
| 227 | 4 | B | -2 | System.Threading.RegisteredWaitHandle::.ctor | 0x0074 | value-type instance call (managed receiver address): System.Runtime.InteropServices.GCHandle'1::Dispose |
| 228 | 4 | B | -2 | System.Threading.RegisteredWaitHandle::FinishUnregistering | 0x0028 | value-type instance call (managed receiver address): System.Runtime.InteropServices.GCHandle'1::Dispose |
| 229 | 4 | B | -2 | System.Threading.RegisteredWaitHandle::PerformCallbackWindowsThreadPool | 0x002a | value-type instance call (managed receiver address): System.Runtime.InteropServices.GCHandle'1::Dispose |
| 230 | 4 | C | -2 | System.Threading.Tasks.Task::AddTaskContinuationComplex | 0x00a4 | delegate target (ldftn): System.Threading.Tasks.Task/<>c::<AddTaskContinuationComplex>b__211_0 |
| 231 | 4 | B | -2 | System.Threading.Tasks.TaskToAsyncResult/TaskAsyncResult::.ctor | 0x005b | value-type instance call (managed receiver address): System.Runtime.CompilerServices.ConfiguredTaskAwaitable/ConfiguredTaskAwaiter::OnCompleted |
| 232 | 4 | B | -2 | System.Threading.ThreadPoolWorkQueue/WorkStealingQueue::LocalPopCore | 0x0046 | opcode: readonly. |
| 233 | 4 | A | -2 | System.Threading.WindowsThreadPool::RequestWorkerThread | 0x0030 | static field with type initializer: System.Threading.WindowsThreadPool::s_work |
| 234 | 4 | C | -2 | System.Type::GetMethod | 0x0012 | virtual dispatch (receiver not proven exact): System.Type::GetMethodImpl |
| 235 | 4 | B | -2 | System.Value::TryGetValue | 0x02a4 | value-type field ldflda: System.Value::_union |
| 236 | 4 | B | -2 | System.Windows.Forms.Control::set_BackColor | 0x0007 | value-type instance call (managed receiver address): System.Drawing.Color::Equals |
| 237 | 4 | B | -2 | System.Windows.Forms.Control/ActiveXImpl::InPlaceActivate | 0x023f | opcode: ldloca.s |
| 238 | 4 | G | -1 | System.Windows.Forms.ImeContext::GetImeMode | 0x004b | opcode: conv.u |
| 239 | 4 | B | -2 | System.Windows.Forms.InputLanguage::get_LanguageTag | 0x0060 | opcode: isinst: TypeSpecification |
| 240 | 4 | B | -2 | System.Windows.Forms.ListControl::SetDataConnection | 0x0014 | value-type instance call (managed receiver address): System.Windows.Forms.BindingMemberInfo::Equals |
| 241 | 4 | B | -2 | System.Windows.Forms.StringSource::.ctor | 0x0022 | instance field ldflda: System.Windows.Forms.StringSource::_autoComplete2 |
| 242 | 4 | B | -2 | Windows.Win32.PInvoke::UiaDisconnectProvider | 0x0014 | opcode: ldloca.s |
| 243 | 4 | B | -2 | Windows.Win32.PInvokeCore::GetWindowRect | 0x0001 | opcode: stloc.1 |
| 244 | 3 | C | -2 | [System.Private.CoreLib, MethodDef 41687, IL 0x0013] | 0x0013 | opcode: constrained.: TypeSpecification |
| 245 | 3 | B | -2 | Internal.Cryptography.Helpers::CloneByteArray | 0x0018 | opcode: castclass: TypeSpecification |
| 246 | 3 | B | -2 | Interop/Kernel32::GetDynamicTimeZoneInformation | 0x0008 | opcode: stloc.0 |
| 247 | 3 | G | -1 | System.Array::GetFlattenedIndex | 0x0006 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_IsSzArray |
| 248 | 3 | B | -2 | System.BitConverter::ToInt32 | 0x002c | generic method instantiation: System.Runtime.CompilerServices.Unsafe::ReadUnaligned |
| 249 | 3 | B | -2 | System.Collections.BitArray::set_Length | 0x001e | instance field ldflda: System.Collections.BitArray::_array |
| 250 | 3 | G | -1 | System.ComponentModel.AttributeCollection::GetEnumerator | 0x0006 | virtual dispatch (receiver not proven exact): System.Array::GetEnumerator |
| 251 | 3 | B | -2 | System.ComponentModel.NullableConverter::get_UnderlyingType | 0x0006 | opcode: ret |
| 252 | 3 | A | -2 | System.ComponentModel.ReflectPropertyDescriptor::.ctor | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 253 | 3 | B | -2 | System.ComponentModel.TypeDescriptor::GetAssociation | 0x0036 | opcode: castclass: System.Collections.IList |
| 254 | 3 | B | -2 | System.Convert::ToOctalString | 0x0015 | opcode: ldloca.s |
| 255 | 3 | A | -2 | System.Diagnostics.DsesFilterAndTransform::Morph | 0x002f | call (linked target or signature): System.Type::op_Equality |
| 256 | 3 | C | -2 | System.Diagnostics.Tracing.EventSource::GetCustomAttributeHelper | 0x000b | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_ReflectionOnly |
| 257 | 3 | G | -1 | System.Diagnostics.Tracing.FieldMetadata::Encode | 0x00d3 | call (linked target or signature): System.Buffer::BlockCopy |
| 258 | 3 | C | -2 | System.Diagnostics.Tracing.FrameworkEventSource::ThreadTransferReceiveObj | 0x0002 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 259 | 3 | C | -2 | System.Diagnostics.Tracing.FrameworkEventSource::ThreadTransferSendObj | 0x0002 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 260 | 3 | C | -2 | System.Diagnostics.Tracing.PropertyValue::GetReferenceTypePropertyGetter | 0x0019 | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 261 | 3 | A | -2 | System.Drawing.Font::Dispose | 0x0031 | exception filter |
| 262 | 3 | B | -2 | System.Drawing.Font::ToHfont | 0x0014 | opcode: ldloca.s |
| 263 | 3 | B | -2 | System.Drawing.FontFamily::GetName | 0x0000 | opcode: ldarga.s |
| 264 | 3 | A | -2 | System.Drawing.SystemFonts::get_DefaultFont | 0x0035 | exception filter |
| 265 | 3 | C2 | -2 | System.GC::ReRegisterForFinalize | 0x001a | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 266 | 3 | A | -2 | System.Globalization.CalendricalCalculationsHelper::EphemerisCorrection1900to1987 | 0x0007 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_Coefficients1900to1987 |
| 267 | 3 | A | -2 | System.Globalization.CultureData::IcuEnumCultures | 0x0077 | call to runtime internal call: System.String::.ctor |
| 268 | 3 | B | -2 | System.Globalization.IdnMapping::GetAscii | 0x00b2 | opcode: stloc.1 |
| 269 | 3 | A | -2 | System.Globalization.IdnMapping::GetStringForOutput | 0x0011 | call (linked target or signature): System.Globalization.Ordinal::EqualsIgnoreCase |
| 270 | 3 | B | -2 | System.Globalization.IdnMapping::GetUnicode | 0x0094 | opcode: stloc.1 |
| 271 | 3 | B | -2 | System.IO.FileLoadException::FormatFileLoadExceptionMessage | 0x0005 | value-type newobj: System.Runtime.CompilerServices.StringHandleOnStack::.ctor |
| 272 | 3 | B | -2 | System.IO.Strategies.BufferedFileStreamStrategy::<EnsureBufferAllocated>g__AllocateBuff... | 0x0001 | instance field ldflda: System.IO.Strategies.BufferedFileStreamStrategy::_buffer |
| 273 | 3 | B | -2 | System.MemoryExtensions::Contains | 0x0040 | generic method instantiation: System.Runtime.CompilerServices.Unsafe::As |
| 274 | 3 | B | -2 | System.Net.FileWebResponse::.ctor | 0x0062 | instance field ldflda: System.Net.FileWebResponse::_contentLength |
| 275 | 3 | B | -2 | System.Net.NetEventSource::Format | 0x00c4 | member of generic type: System.ReadOnlySpan'1::op_Implicit |
| 276 | 3 | G | -1 | System.Net.NetworkInformation.SystemNetworkInterface::GetNetworkInterfaces | 0x00a4 | opcode: stloc.s |
| 277 | 3 | B | -2 | System.Net.SocketAddressPal::SetIPv6Address | 0x001d | opcode: ldarga.s |
| 278 | 3 | B | -2 | System.Net.Sockets.Socket::DoBind | 0x004b | opcode: ldloca.s |
| 279 | 3 | B | -2 | System.Reflection.AssemblyNameHelpers::ComputePublicKeyToken | 0x0060 | opcode: ldloca.s |
| 280 | 3 | G | -1 | System.Reflection.Emit.RuntimeAssemblyBuilder::get_SyncRoot | 0x0006 | callvirt (linked target or signature): System.Reflection.RuntimeAssembly::get_SyncRoot |
| 281 | 3 | G | -1 | System.Reflection.Emit.SignatureHelper::InternalGetSignatureArray | 0x00ff | call (linked target or signature): System.Buffer::BlockCopy |
| 282 | 3 | B | -2 | System.Reflection.IntrospectionExtensions::GetTypeInfo | 0x000c | opcode: isinst: System.Reflection.IReflectableType |
| 283 | 3 | B | -2 | System.Reflection.NullabilityInfoContext::<TryUpdateGenericTypeParameterNullabilityFrom... | 0x001c | opcode: stloc.2 |
| 284 | 3 | C | -2 | System.Reflection.NullabilityInfoContext::GetMemberMetadataDefinition | 0x0027 | virtual dispatch (receiver not proven exact): System.Type::GetMemberWithSameMetadataDefinitionAs |
| 285 | 3 | C | -2 | System.Reflection.RuntimeMethodInfo::ThrowNoInvokeException | 0x002b | virtual dispatch (receiver not proven exact): System.Type::get_ContainsGenericParameters |
| 286 | 3 | B | -2 | System.Resources.FastResourceComparer::CompareOrdinal | 0x0031 | opcode: ldloc.s |
| 287 | 3 | B | -2 | System.Resources.ResourceReader::_LoadObjectV1 | 0x0246 | member of generic type: System.Span'1::op_Implicit |
| 288 | 3 | A | -2 | System.Resources.ResourceReader::UseReflectionToGetType | 0x006b | exception filter |
| 289 | 3 | G | -1 | System.Runtime.CompilerServices.AsyncMethodBuilderCore::TryGetContinuationTask | 0x0001 | callvirt (linked target or signature): System.Delegate::get_Target |
| 290 | 3 | C | -2 | System.Runtime.CompilerServices.DefaultInterpolatedStringHandler::AppendFormatted | 0x00ea | opcode: constrained.: TypeSpecification |
| 291 | 3 | B | -2 | System.Runtime.CompilerServices.DefaultInterpolatedStringHandler::AppendFormatted | 0x0000 | opcode: ldarga.s |
| 292 | 3 | G | -1 | System.Runtime.CompilerServices.RuntimeHelpers::GetMultiDimensionalArrayRank | 0x0006 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_MultiDimensionalArrayRank |
| 293 | 3 | G | -1 | System.Runtime.CompilerServices.TypeHandle::AsMethodTable | 0x0006 | opcode: ret |
| 294 | 3 | B | -2 | System.Runtime.InteropServices.ComWrappers::CreateManagedObjectWrapper | 0x002d | opcode: stloc.2 |
| 295 | 3 | B | -2 | System.Runtime.InteropServices.GCHandle::CheckUninitialized | 0x0001 | opcode: ldind.ref |
| 296 | 3 | B | -2 | System.Runtime.InteropServices.Marshal::SizeOfHelper | 0x0002 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 297 | 3 | C2 | -2 | System.Runtime.Loader.AssemblyLoadContext::GetLoadedAssemblies | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 298 | 3 | B | -2 | System.Runtime.Loader.AssemblyLoadContext::RaiseUnloadEvent | 0x0001 | instance field ldflda: System.Runtime.Loader.AssemblyLoadContext::_unloading |
| 299 | 3 | B | -2 | System.Security.Principal.SecurityIdentifier::CreateFromBinaryForm | 0x0130 | member of generic type: System.Span'1::op_Implicit |
| 300 | 3 | B | -2 | System.String::GetHashCode | 0x0007 | instance field ldflda: System.String::_firstChar |
| 301 | 3 | B | -2 | System.String::Replace | 0x0074 | instance field ldflda: System.String::_firstChar |
| 302 | 3 | B | -2 | System.Text.Encoding::GetCharCountWithFallback | 0x0003 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 303 | 3 | B | -2 | System.Text.Encoding::GetCharsWithFallback | 0x0003 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 304 | 3 | B | -2 | System.Text.Encodings.Web.DefaultJavaScriptEncoder::.ctor | 0x001f | ldtoken (runtime handles): FieldDefinition |
| 305 | 3 | A | -2 | System.Text.Json.JsonSerializerOptions/CachingContext::DetermineNearestAncestor | 0x0065 | call (linked target or signature): System.Type::op_Inequality |
| 306 | 3 | B | -2 | System.Text.Json.JsonSerializerOptions/TrackedCachingContexts::GetOrCreate | 0x005d | opcode: ldelema: System.WeakReference'1 |
| 307 | 3 | B | -2 | System.Text.Json.Nodes.JsonObject::InitializeDictionary | 0x0043 | value-type instance call (managed receiver address): System.Text.Json.JsonElement/ObjectEnumerator::get_Current |
| 308 | 3 | A | -2 | System.Text.Json.Serialization.Converters.ObjectConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_CanBePolymorphic |
| 309 | 3 | B | -2 | System.Threading.AsyncLocal'1::get_Value | 0x001b | opcode: ldloca.s |
| 310 | 3 | B | -2 | System.Threading.ExecutionContext::SetLocalValue | 0x0080 | generic method instantiation: System.Array::Resize |
| 311 | 3 | B | -2 | System.Threading.PortableThreadPool/CountsOfThreadsProcessingUserCallbacks::op_Equality | 0x0003 | value-type instance call (managed receiver address): System.Threading.PortableThreadPool/CountsOfThreadsProcessingUserCallbacks::Equals |
| 312 | 3 | C | -2 | System.Threading.Tasks.Sources.ManualResetValueTaskSourceCoreShared::<ScheduleCapturedC... | 0x0002 | delegate target (ldftn): System.Action'1::Invoke |
| 313 | 3 | C2 | -2 | System.Threading.Thread::Join | 0x001c | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 314 | 3 | B | -2 | System.Uri::GetUriPartsFromUserString | 0x024a | value-type instance call (managed receiver address): System.UInt16::ToString |
| 315 | 3 | B | -2 | System.Version::TryFormatCore | 0x0119 | value-type instance call (managed receiver address): System.UInt32::TryFormat |
| 316 | 3 | C | -2 | System.Windows.Forms.BindingContext/HashKey::.ctor | 0x002a | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 317 | 3 | C2 | -2 | System.Windows.Forms.Control/ActiveXImpl::get_AmbientFont | 0x0033 | explicit-layout field: Windows.Win32.System.Variant.VARIANT/_Anonymous_e__Union/_Anonymous_e__Struct/_Anonymou... |
| 318 | 3 | B | -2 | System.Windows.Forms.Control/ActiveXImpl::ViewChanged | 0x003d | instance field ldflda: System.Windows.Forms.Control/ActiveXImpl::_viewAdviseSink |
| 319 | 3 | B | -2 | System.Windows.Forms.ControlPaint::CreateHBitmapTransparencyMask | 0x0057 | opcode: ldloca.s |
| 320 | 3 | B | -2 | System.Windows.Forms.Layout.TableLayout/SorterObjectArray::QuickSort | 0x0088 | opcode: ldelema: System.Windows.Forms.Layout.TableLayout/LayoutInfo |
| 321 | 3 | B | -2 | System.Windows.Forms.ListBox::UpdateCustomTabOffsets | 0x0047 | opcode: ldloc.3 |
| 322 | 3 | B | -2 | System.Windows.Forms.NativeWindow/WindowClass::RegisterClass | 0x0092 | opcode: ldloca.s |
| 323 | 3 | B | -2 | System.Windows.Forms.PropertyStore::AddOrRemoveValue | 0x0027 | opcode: ldarga.s |
| 324 | 3 | B | -2 | Windows.Win32.PInvoke::GetMenuItemInfo | 0x0001 | opcode: stloc.1 |
| 325 | 3 | B | -2 | Windows.Win32.PInvoke::InitCommonControlsEx | 0x0001 | opcode: stloc.0 |
| 326 | 3 | B | -2 | Windows.Win32.PInvoke::SetScrollInfo | 0x0001 | opcode: stloc.1 |
| 327 | 3 | B | -2 | Windows.Win32.UI.Controls.ToolInfoWrapper'1::SendMessage | 0x002d | opcode: stloc.3 |
| 328 | 2 | C | -2 | [System.Private.CoreLib, MethodDef 33238, IL 0x00a2] | 0x00a2 | opcode: constrained.: TypeSpecification |
| 329 | 2 | B | -2 | Interop/Globalization::GetCalendars | 0x0001 | member of generic type: System.Runtime.InteropServices.Marshalling.ArrayMarshaller'2/ManagedToUnmanagedIn::GetP... |
| 330 | 2 | B | -2 | Interop/Kernel32::GetProcessMemoryInfo | 0x0001 | opcode: stloc.1 |
| 331 | 2 | B | -2 | Interop/Kernel32::GetThreadIOPendingFlag | 0x0004 | opcode: stloc.2 |
| 332 | 2 | B | -2 | Interop/Kernel32::GetTimeZoneInformation | 0x0008 | opcode: stloc.0 |
| 333 | 2 | G | -1 | Microsoft.Win32.SystemEvents::InvokeMarshaledCallbacks | 0x005b | callvirt (linked target or signature): System.Delegate::DynamicInvoke |
| 334 | 2 | G | -1 | System.AppContext::add_FirstChanceException | 0x000a | call (linked target or signature): System.Delegate::Combine |
| 335 | 2 | G | -1 | System.Array::CopyImplUnBoxEachElement | 0x000d | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ComponentSize |
| 336 | 2 | B | -2 | System.Array::Fill | 0x004f | opcode: ldloca.s |
| 337 | 2 | B | -2 | System.Array::Sort | 0x0040 | opcode: stloc.0 |
| 338 | 2 | B | -2 | System.Array::Sort | 0x001d | opcode: stloc.0 |
| 339 | 2 | B | -2 | System.Buffers.ArrayBufferWriter'1::CheckAndResizeBuffer | 0x006a | instance field ldflda: System.Buffers.ArrayBufferWriter'1::_buffer |
| 340 | 2 | B | -2 | System.Collections.BitArray::Set | 0x002f | opcode: stloc.2 |
| 341 | 2 | B | -2 | System.Collections.Generic.Dictionary'2::Resize | 0x0042 | opcode: castclass: System.Collections.Generic.IEqualityComparer'1 |
| 342 | 2 | C | -2 | System.Collections.Generic.Dictionary'2::TryInsert | 0x004b | opcode: constrained.: TypeSpecification |
| 343 | 2 | B | -2 | System.Collections.Generic.Stack'1::Grow | 0x0034 | generic method instantiation: System.Array::Resize |
| 344 | 2 | B | -2 | System.Collections.Generic.ValueListBuilder'1::AsSpan | 0x0012 | member of generic type: System.Span'1::op_Implicit |
| 345 | 2 | A | -2 | System.Collections.Immutable.ImmutableArray'1/Builder::MoveToImmutable | 0x0020 | static field with type initializer: System.Collections.Immutable.ImmutableArray'1::Empty |
| 346 | 2 | C | -2 | System.ComponentModel.MemberDescriptor::FindMethod | 0x0037 | virtual dispatch (receiver not proven exact): System.Type::IsEquivalentTo |
| 347 | 2 | C | -2 | System.ComponentModel.ReflectEventDescriptor::.ctor | 0x0002 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 348 | 2 | B | -2 | System.ComponentModel.ReflectPropertyDescriptor::get_PropertyType | 0x0006 | opcode: ret |
| 349 | 2 | B | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::ReflectGetPropertiesImpl | 0x000d | opcode: castclass: TypeSpecification |
| 350 | 2 | A | -2 | System.ComponentModel.ReflectTypeDescriptionProvider/ReflectedTypeData::GetAttributes | 0x0011 | call (linked target or signature): System.ComponentModel.ReflectTypeDescriptionProvider::ReflectGetAttributes |
| 351 | 2 | G | -1 | System.ComponentModel.ReflectTypeDescriptionProvider/ReflectedTypeData::GetEvents | 0x005f | opcode: stloc.2 |
| 352 | 2 | G | -1 | System.ComponentModel.ReflectTypeDescriptionProvider/ReflectedTypeData::GetProperties | 0x005f | opcode: stloc.2 |
| 353 | 2 | A | -2 | System.ComponentModel.TypeDescriptor::AddDefaultProvider | 0x0098 | call (linked target or signature): System.Type::op_Inequality |
| 354 | 2 | G | -1 | System.ComponentModel.TypeDescriptor::GetAttributes | 0x00a4 | interface dispatch: System.Collections.ICollection::CopyTo |
| 355 | 2 | B | -2 | System.ComponentModel.TypeDescriptor::GetEvents | 0x001f | value-type instance call (managed receiver address): System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor::GetEvents |
| 356 | 2 | G | -1 | System.ComponentModel.TypeDescriptor::GetEvents | 0x00c9 | interface dispatch: System.Collections.ICollection::CopyTo |
| 357 | 2 | C | -2 | System.Delegate::op_Inequality | 0x000e | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 358 | 2 | B | -2 | System.Diagnostics.Activity::GenerateHierarchicalId | 0x00a4 | value-type instance call (managed receiver address): System.Int64::ToString |
| 359 | 2 | C2 | -2 | System.Diagnostics.Debugger::<NotifyOfCrossThreadDependency>g__NotifyOfCrossThreadDepen... | 0x0008 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 360 | 2 | G | -1 | System.Diagnostics.DiagnosticMethodInfo::Create | 0x0015 | callvirt (linked target or signature): System.Delegate::get_Method |
| 361 | 2 | B | -2 | System.Diagnostics.DsesActivitySourceListener::NormalizeActivitySourceSpecsList | 0x00a8 | value-type instance call (managed receiver address): System.Diagnostics.DsesActivitySourceListener/SpecLookupKey::.ctor |
| 362 | 2 | C | -2 | System.Diagnostics.DsesFilterAndTransform::MakeImplicitTransforms | 0x0036 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 363 | 2 | C | -2 | System.Diagnostics.Metrics.AggregationManager::GetInstrumentState | 0x0032 | virtual dispatch (receiver not proven exact): System.Predicate'1::Invoke |
| 364 | 2 | C | -2 | System.Diagnostics.Metrics.AggregationManager::Include | 0x0016 | delegate target (ldftn): System.Diagnostics.Metrics.AggregationManager/<>c__DisplayClass40_0::<Include>b__0 |
| 365 | 2 | C | -2 | System.Diagnostics.Metrics.MeterListener::.ctor | 0x001a | delegate target (ldftn): System.Diagnostics.Metrics.MeterListener/<>c::<.ctor>b__10_0 |
| 366 | 2 | C | -2 | System.Diagnostics.Metrics.MeterListener::DisableMeasurementEvents | 0x002f | delegate target (ldftn): System.Object::ReferenceEquals |
| 367 | 2 | B | -2 | System.Diagnostics.Metrics.MetricsEventSource/CommandHandler::TransmitMetricValue | 0x0080 | opcode: ldloca.s |
| 368 | 2 | A | -2 | System.Diagnostics.Tracing.EventCounter::Enqueue | 0x001f | call (linked target or signature): System.Threading.Interlocked::CompareExchange |
| 369 | 2 | B | -2 | System.Diagnostics.Tracing.EventPipeMetadataGenerator::GenerateMetadata | 0x00fb | opcode: ldloc.s |
| 370 | 2 | C | -2 | System.Diagnostics.Tracing.FrameworkEventSource::ThreadPoolDequeueWorkObject | 0x0002 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 371 | 2 | B | -2 | System.Diagnostics.Tracing.FrameworkEventSource::WriteEvent | 0x0025 | opcode: stloc.1 |
| 372 | 2 | B | -2 | System.Diagnostics.Tracing.FrameworkEventSource::WriteEvent | 0x0025 | opcode: stloc.1 |
| 373 | 2 | B | -2 | System.Diagnostics.Tracing.ManifestBuilder::AppendKeywords | 0x0065 | value-type instance call (managed receiver address): System.UInt64::ToString |
| 374 | 2 | C | -2 | System.Diagnostics.Tracing.ManifestBuilder::CreateManifestString | 0x007d | delegate target (ldftn): System.Diagnostics.Tracing.ManifestBuilder/<>c::<CreateManifestString>b__19_1 |
| 375 | 2 | A | -2 | System.Diagnostics.Tracing.TraceLoggingEventTypes::MakeArray | 0x0027 | call (linked target or signature): System.Diagnostics.Tracing.TraceLoggingTypeInfo::GetInstance |
| 376 | 2 | B | -2 | System.Diagnostics.Tracing.TraceLoggingEventTypes::MakeArray | 0x0011 | opcode: castclass: TypeSpecification |
| 377 | 2 | B | -2 | System.Drawing.Bitmap::.ctor | 0x001f | opcode: ldloca.s |
| 378 | 2 | B | -2 | System.Drawing.Graphics::FillPolygon | 0x000d | generic method instantiation: System.MemoryExtensions::AsSpan |
| 379 | 2 | B | -2 | System.Drawing.Image::GetPropertyItem | 0x0028 | opcode: stloc.2 |
| 380 | 2 | C | -2 | System.Enum::ToUInt64 | 0x008e | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 381 | 2 | B | -2 | System.Enum::TryParse | 0x00c5 | opcode: ldloca.s |
| 382 | 2 | C2 | -2 | System.Exception::GetExceptionMethodFromStackTrace | 0x0010 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 383 | 2 | B | -2 | System.Formats.Nrbf.ArraySinglePrimitiveRecord'1::DecodePrimitiveTypes | 0x01f0 | opcode: stloc.s |
| 384 | 2 | B | -2 | System.Globalization.CultureData::<ConvertIcuTimeFormatString>g__HandleQuoteLiteral\|264_0 | 0x000d | opcode: ldarga.s |
| 385 | 2 | B | -2 | System.Globalization.DateTimeFormatInfo::get_AbbreviatedMonthNames | 0x000b | opcode: castclass: TypeSpecification |
| 386 | 2 | B | -2 | System.Globalization.IcuLocaleData::GetString | 0x001b | value-type newobj: System.Span'1::.ctor |
| 387 | 2 | G | -1 | System.Globalization.NumberFormatInfo::get_CurrencyGroupSizes | 0x0006 | virtual dispatch (receiver not proven exact): System.Array::Clone |
| 388 | 2 | G | -1 | System.Globalization.NumberFormatInfo::get_NumberGroupSizes | 0x0006 | virtual dispatch (receiver not proven exact): System.Array::Clone |
| 389 | 2 | G | -1 | System.Globalization.NumberFormatInfo::get_PercentGroupSizes | 0x0006 | virtual dispatch (receiver not proven exact): System.Array::Clone |
| 390 | 2 | B | -2 | System.Globalization.OrdinalCasing::InitOrdinalCasingPage | 0x001a | opcode: ldloc.2 |
| 391 | 2 | A | -2 | System.HexConverter::ToString | 0x0024 | static field with type initializer: System.HexConverter/<>c::<>9__7_0 |
| 392 | 2 | B | -2 | System.IO.Stream::HasOverriddenBeginEndRead | 0x0008 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::AuxiliaryData |
| 393 | 2 | B | -2 | System.IO.Stream::HasOverriddenBeginEndWrite | 0x0008 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::AuxiliaryData |
| 394 | 2 | B | -2 | System.Marvin::GenerateSeed | 0x0025 | opcode: ldloc.s |
| 395 | 2 | B | -2 | System.MemoryExtensions::IndexOfAny | 0x010d | generic method instantiation: System.Runtime.CompilerServices.Unsafe::As |
| 396 | 2 | B | -2 | System.ModuleHandle::GetModuleType | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 397 | 2 | B | -2 | System.Net.Dns::GetHostAddressesCore | 0x0009 | opcode: castclass: TypeSpecification |
| 398 | 2 | B | -2 | System.Net.IPAddress::get_IsIPv4MappedToIPv6 | 0x0010 | generic method instantiation: System.MemoryExtensions::AsSpan |
| 399 | 2 | G | -1 | System.Net.NameResolutionPal::ProcessResult | 0x005d | opcode: ldloc.3 |
| 400 | 2 | A | -2 | System.Net.NameResolutionPal/GetAddrInfoExState::get_Context | 0x0001 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 401 | 2 | B | -2 | System.Net.NetEventSource::Format | 0x0068 | opcode: isinst: System.Collections.ICollection |
| 402 | 2 | B | -2 | System.Net.NetEventSource::Format | 0x0068 | opcode: isinst: System.Collections.ICollection |
| 403 | 2 | C | -2 | System.Net.NetEventSource::GetHashCode | 0x0006 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 404 | 2 | C | -2 | System.Net.NetEventSource::GetHashCode | 0x0006 | virtual dispatch (receiver not proven exact): System.Object::GetHashCode |
| 405 | 2 | B | -2 | System.Net.SocketAddressPal::GetIPv6Address | 0x0000 | opcode: ldarga.s |
| 406 | 2 | C | -2 | System.Net.Sockets.DynamicWinsockMethods/<>c::<GetAcceptExDelegate>b__13_0 | 0x000b | delegate target (ldftn): System.Net.Sockets.DynamicWinsockMethods/SocketDelegateHelper::AcceptEx |
| 407 | 2 | C | -2 | System.Net.Sockets.DynamicWinsockMethods/<>c::<GetConnectExDelegate>b__15_0 | 0x000b | delegate target (ldftn): System.Net.Sockets.DynamicWinsockMethods/SocketDelegateHelper::ConnectEx |
| 408 | 2 | C | -2 | System.Net.Sockets.DynamicWinsockMethods/<>c::<GetGetAcceptExSockaddrsDelegate>b__14_0 | 0x000b | delegate target (ldftn): System.Net.Sockets.DynamicWinsockMethods/SocketDelegateHelper::GetAcceptExSockaddrs |
| 409 | 2 | A | -2 | System.Net.Sockets.SafeSocketHandle::TryUnblockSocket | 0x0001 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 410 | 2 | B | -2 | System.Net.Sockets.Socket::.ctor | 0x00a4 | opcode: ldloc.s |
| 411 | 2 | A | -2 | System.Net.Sockets.Socket::Connect | 0x00b6 | exception filter |
| 412 | 2 | A | -2 | System.Net.WebRequest::get_DefaultWebProxy | 0x0005 | static field with type initializer: System.Net.WebRequest::s_DefaultWebProxyInitialized |
| 413 | 2 | C | -2 | System.Object::Equals | 0x0010 | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 414 | 2 | B | -2 | System.ParseNumbers::GrabLongs | 0x0020 | opcode: ldarga.s |
| 415 | 2 | B | -2 | System.PercentEncodingHelper::UnescapePercentEncodedUTF8Sequence | 0x00d9 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 416 | 2 | B | -2 | System.Reflection.AssemblyNameParser::TryParse | 0x00f5 | opcode: ldloca.s |
| 417 | 2 | B | -2 | System.Reflection.CustomAttributeExtensions::GetCustomAttributes | 0x0011 | opcode: castclass: System.Collections.Generic.IEnumerable'1 |
| 418 | 2 | B | -2 | System.Reflection.Emit.DynamicMethod::GetILGenerator | 0x001d | opcode: stloc.1 |
| 419 | 2 | A | -2 | System.Reflection.Emit.RuntimeILGenerator::BakeByteArray | 0x0036 | call (linked target or signature): System.Array::Copy |
| 420 | 2 | A | -2 | System.Reflection.Emit.RuntimeILGenerator::IncreaseCapacity | 0x002c | call (linked target or signature): System.Array::Copy |
| 421 | 2 | B | -2 | System.Reflection.Emit.RuntimeModuleBuilder::GetTokenFromTypeSpec | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 422 | 2 | B | -2 | System.Reflection.Emit.SignatureHelper::Init | 0x0016 | opcode: isinst: System.Reflection.Emit.ModuleBuilder |
| 423 | 2 | G | -1 | System.Reflection.Emit.TypeNameBuilder::AddAssemblyQualifiedName | 0x00b3 | opcode: stloc.s |
| 424 | 2 | C | -2 | System.Reflection.FieldAccessor::ThrowHelperArgumentException | 0x0006 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 425 | 2 | C | -2 | System.Reflection.FieldAccessor::ThrowHelperFieldAccessException | 0x0006 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 426 | 2 | B | -2 | System.Reflection.MethodInvoker::InvokeImpl | 0x009d | instance field ldflda: System.Reflection.MethodInvoker::_invokeFunc_Obj4Args |
| 427 | 2 | B | -2 | System.Reflection.NullabilityInfoContext::Create | 0x0099 | opcode: stloc.s |
| 428 | 2 | A | -2 | System.Reflection.PseudoCustomAttribute::IsDefined | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 429 | 2 | A | -2 | System.Reflection.PseudoCustomAttribute::IsDefined | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 430 | 2 | A | -2 | System.Reflection.PseudoCustomAttribute::IsDefined | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 431 | 2 | C | -2 | System.Reflection.RuntimeCustomAttributeData::Init | 0x000f | virtual dispatch (receiver not proven exact): System.Type::GetConstructors |
| 432 | 2 | B | -2 | System.Reflection.RuntimeParameterInfo::.ctor | 0x0014 | opcode: isinst: System.Reflection.MethodBase |
| 433 | 2 | G | -1 | System.Reflection.TypeNameResolver::GetTypeReferencedByCustomAttribute | 0x005b | opcode: ret |
| 434 | 2 | B | -2 | System.Runtime.CompilerServices.RuntimeHelpers::GetRawData | 0x0006 | instance field ldflda: System.Runtime.CompilerServices.RawData::Data |
| 435 | 2 | C2 | -2 | System.Runtime.InteropServices.ComWrappers/ManagedObjectWrapperHolder::AllocateRefCount... | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 436 | 2 | B | -2 | System.Runtime.InteropServices.Marshal::GetFunctionPointerForDelegateInternal | 0x0000 | opcode: ldarga.s |
| 437 | 2 | C2 | -2 | System.Runtime.InteropServices.Marshal::GetObjectForIUnknown | 0x0010 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 438 | 2 | A | -2 | System.Runtime.InteropServices.Marshal::PtrToStringAnsi | 0x000b | call to runtime internal call: System.String::.ctor |
| 439 | 2 | G | -1 | System.Runtime.InteropServices.Marshal::StringToAnsiString | 0x0038 | opcode: conv.u |
| 440 | 2 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::Cast | 0x005e | opcode: ldarga.s |
| 441 | 2 | B | -2 | System.Runtime.InteropServices.NativeMemory::Clear | 0x0002 | call (linked target or signature): System.SpanHelpers::ClearWithoutReferences |
| 442 | 2 | B | -2 | System.Runtime.InteropServices.TrackerObjectManager::ReleaseExternalObjectsFromCurrentT... | 0x0044 | value-type instance call (managed receiver address): System.Runtime.InteropServices.GCHandleSet/Enumerator::get_Current |
| 443 | 2 | C2 | -2 | System.RuntimeMethodHandle::GetTypicalMethodDefinition | 0x0010 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 444 | 2 | B | -2 | System.RuntimeType::FilterApplyMethodBase | 0x0041 | opcode: stloc.0 |
| 445 | 2 | G | -1 | System.RuntimeType::get_IsActualInterface | 0x0017 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_IsInterface |
| 446 | 2 | B | -2 | System.RuntimeType::GetOrCreateCacheEntry | 0x0001 | member of generic type: System.RuntimeType/IGenericCacheEntry'1::GetOrCreate |
| 447 | 2 | B | -2 | System.RuntimeType/RuntimeTypeCache::GetEmptyArray | 0x0017 | opcode: castclass: TypeSpecification |
| 448 | 2 | B | -2 | System.RuntimeTypeHandle::GetGCHandle | 0x0009 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 449 | 2 | B | -2 | System.RuntimeTypeHandle::GetRuntimeTypeFromHandle | 0x0018 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::AuxiliaryData |
| 450 | 2 | B | -2 | System.Security.Cryptography.X509Certificates.X509KeyUsageExtension::DecodeX509KeyUsage... | 0x0014 | generic method instantiation: System.Formats.Asn1.AsnValueReader::ReadNamedBitListValue |
| 451 | 2 | B | -2 | System.Signature::AreEqual | 0x0012 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 452 | 2 | C2 | -2 | System.Signature::GetCustomModifiersAtOffset | 0x0006 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 453 | 2 | B | -2 | System.SpanHelpers::IndexOfAnyExceptInRange | 0x000f | opcode: ldobj: TypeSpecification |
| 454 | 2 | B | -2 | System.String::Contains | 0x0029 | instance field ldflda: System.String::_firstChar |
| 455 | 2 | G | -1 | System.String::CreateFromChar | 0x0009 | instance field stfld: System.String::_firstChar |
| 456 | 2 | B | -2 | System.String::CreateStringFromEncoding | 0x001a | instance field ldflda: System.String::_firstChar |
| 457 | 2 | B | -2 | System.String::Format | 0x001a | member of generic type: System.ReadOnlySpan'1::op_Implicit |
| 458 | 2 | B | -2 | System.String::LastIndexOf | 0x0001 | instance field ldflda: System.String::_firstChar |
| 459 | 2 | B | -2 | System.String::Replace | 0x0032 | instance field ldflda: System.String::_firstChar |
| 460 | 2 | B | -2 | System.Text.Ascii::GetIndexOfFirstNonAsciiByte_Intrinsified | 0x0000 | opcode: sizeof: System.Runtime.Intrinsics.Vector128'1 |
| 461 | 2 | B | -2 | System.Text.Ascii::GetIndexOfFirstNonAsciiChar_Intrinsified | 0x0069 | member of generic type: System.Runtime.Intrinsics.Vector128'1::op_BitwiseOr |
| 462 | 2 | B | -2 | System.Text.EncodingTable::GetCodePageDataItem | 0x0011 | opcode: stloc.2 |
| 463 | 2 | B | -2 | System.Text.Json.JsonDocument::GetString | 0x0035 | opcode: ldloca.s |
| 464 | 2 | B | -2 | System.Text.Json.JsonDocument::ValidateDuplicatePropertiesCore | 0x0032 | value-type instance call (managed receiver address): System.Text.Json.JsonElement::.ctor |
| 465 | 2 | B | -2 | System.Text.Json.JsonSerializer::.cctor | 0x0023 | opcode: ldloca.s |
| 466 | 2 | B | -2 | System.Text.Json.JsonSerializerOptions::ConfigureForJsonSerializer | 0x0062 | generic method instantiation: <PrivateImplementationDetails>::InlineArrayAsReadOnlySpan |
| 467 | 2 | G | -1 | System.Text.Json.JsonSerializerOptions::GetConverterFromList | 0x001d | virtual dispatch (receiver not proven exact): System.Text.Json.Serialization.JsonConverter::CanConvert |
| 468 | 2 | B | -2 | System.Text.Json.Nodes.JsonArray::InitializeList | 0x0043 | value-type instance call (managed receiver address): System.Text.Json.JsonElement/ArrayEnumerator::get_Current |
| 469 | 2 | G | -1 | System.Text.Json.Reflection.ReflectionExtensions::GetCompatibleGenericInterface | 0x0015 | opcode: stloc.0 |
| 470 | 2 | G | -1 | System.Text.Json.Reflection.ReflectionExtensions::IsAssignableFromInternal | 0x0021 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 471 | 2 | A | -2 | System.Text.Json.Serialization.ConfigurationList'1::GetEnumerator | 0x0001 | instance field ldfld: System.Text.Json.Serialization.ConfigurationList'1::_list |
| 472 | 2 | A | -2 | System.Text.Json.Serialization.Converters.DecimalConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 473 | 2 | A | -2 | System.Text.Json.Serialization.Converters.DoubleConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 474 | 2 | A | -2 | System.Text.Json.Serialization.Converters.HalfConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 475 | 2 | A | -2 | System.Text.Json.Serialization.Converters.Int128Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 476 | 2 | A | -2 | System.Text.Json.Serialization.Converters.Int16Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 477 | 2 | A | -2 | System.Text.Json.Serialization.Converters.Int32Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 478 | 2 | A | -2 | System.Text.Json.Serialization.Converters.Int64Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 479 | 2 | C | -2 | System.Text.Json.Serialization.Converters.NullableConverterFactory::GetNullableConverte... | 0x0014 | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 480 | 2 | A | -2 | System.Text.Json.Serialization.Converters.SByteConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 481 | 2 | A | -2 | System.Text.Json.Serialization.Converters.SingleConverter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 482 | 2 | A | -2 | System.Text.Json.Serialization.Converters.UInt128Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 483 | 2 | A | -2 | System.Text.Json.Serialization.Converters.UInt16Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 484 | 2 | A | -2 | System.Text.Json.Serialization.Converters.UInt32Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 485 | 2 | A | -2 | System.Text.Json.Serialization.Converters.UInt64Converter::.ctor | 0x0008 | call (linked target or signature): System.Text.Json.Serialization.JsonConverter::set_IsInternalConverterForNumberType |
| 486 | 2 | G | -1 | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::GetConverterFromAt... | 0x007b | virtual dispatch (receiver not proven exact): System.Text.Json.Serialization.JsonConverter::CanConvert |
| 487 | 2 | B | -2 | System.Text.Json.Serialization.Metadata.JsonPropertyInfo::DetermineNumberHandlingForPro... | 0x0062 | value-type instance call (managed receiver address): System.Nullable'1::.ctor |
| 488 | 2 | G | -1 | System.Text.Json.Serialization.Metadata.JsonPropertyInfo::NumberHandingIsApplicable | 0x0040 | opcode: stloc.0 |
| 489 | 2 | C | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::CreateJsonTypeInfo | 0x002c | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 490 | 2 | A | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::GetTypeInfoKind | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 491 | 2 | A | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::IsInvalidForSerialization | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 492 | 2 | C | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::IsValidExtensionDataProperty | 0x000b | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 493 | 2 | B | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::ResolveMatchingParameterInfo | 0x0025 | value-type instance call (managed receiver address): System.Text.Json.Serialization.Metadata.JsonTypeInfo/ParameterLookupKey::.ctor |
| 494 | 2 | A | -2 | System.Text.Json.Serialization.Metadata.PolymorphicTypeResolver::IsSupportedPolymorphic... | 0x0002 | call (linked target or signature): System.Type::op_Inequality |
| 495 | 2 | B | -2 | System.Text.Json.Utf8JsonWriter::WriteEndIndented | 0x0061 | opcode: ldloca.s |
| 496 | 2 | B | -2 | System.Text.Json.Utf8JsonWriter::WriteLiteralIndented | 0x004b | opcode: ldloca.s |
| 497 | 2 | B | -2 | System.Text.Json.Utf8JsonWriter::WriteStartIndented | 0x003e | opcode: ldloca.s |
| 498 | 2 | A | -2 | System.Text.RegularExpressions.Generated.<RegexGenerator_g>FEBA907BFC8DA5891021ECFC4ACF... | 0x000c | instance field stfld: System.Text.RegularExpressions.Regex::pattern |
| 499 | 2 | B | -2 | System.Text.StringBuilder::AppendCore | 0x0064 | value-type newobj: System.Span'1::.ctor |
| 500 | 2 | C | -2 | System.Text.StringBuilder::AppendSpanFormattable | 0x002c | opcode: constrained.: TypeSpecification |
| 501 | 2 | B | -2 | System.Text.StringBuilder/AppendInterpolatedStringHandler::AppendFormatted | 0x0105 | opcode: ldarga.s |
| 502 | 2 | B | -2 | System.Threading.CancellationToken::.ctor | 0x000c | value-type instance call (managed receiver address): System.Threading.CancellationToken::.ctor |
| 503 | 2 | A | -2 | System.Threading.LowLevelLifoSemaphore::WaitCore | 0x000d | call (linked target or signature): Interop/Kernel32::GetQueuedCompletionStatus |
| 504 | 2 | B | -2 | System.Threading.Overlapped::AllocateNativeOverlapped | 0x0022 | opcode: castclass: TypeSpecification |
| 505 | 2 | A | -2 | System.Threading.PortableThreadPool/WorkerThread::TakeActiveRequest | 0x001f | call (linked target or signature): System.Threading.Interlocked::CompareExchange |
| 506 | 2 | A | -2 | System.Threading.Thread/StartHelper::RunWorker | 0x0058 | exception filter |
| 507 | 2 | A | -2 | System.Threading.ThreadPoolWorkQueue::DispatchWorkItem | 0x0036 | exception filter |
| 508 | 2 | C | -2 | System.Type::get_IsPrimitive | 0x0001 | virtual dispatch (receiver not proven exact): System.Type::IsPrimitiveImpl |
| 509 | 2 | B | -2 | System.Uri::CheckAuthorityHelperHandleDnsIri | 0x0013 | opcode: ldloca.s |
| 510 | 2 | A | -2 | System.Uri::CreateUri | 0x0025 | call (linked target or signature): System.Uri::ResolveHelper |
| 511 | 2 | B | -2 | System.UriHelper::UnescapeString | 0x0006 | opcode: stloc.0 |
| 512 | 2 | B | -2 | System.Value::.ctor | 0x0001 | value-type field ldflda: System.Value::_union |
| 513 | 2 | A | -2 | System.Windows.Forms.Application::GetSystemColorModeInternal | 0x0054 | exception filter |
| 514 | 2 | B | -2 | System.Windows.Forms.Application/ComponentThreadContext::<get_ComponentManager>g__GetEx... | 0x0011 | opcode: ldloca.s |
| 515 | 2 | B | -2 | System.Windows.Forms.Binding::Target_PropertyChanged | 0x0022 | instance field ldflda: System.Windows.Forms.Binding::_state |
| 516 | 2 | B | -2 | System.Windows.Forms.ContainerControl::GetCurrentAutoScaleDimensions | 0x0032 | value-type instance call (managed receiver address): System.Drawing.SizeF::.ctor |
| 517 | 2 | B | -2 | System.Windows.Forms.ControlPaint::DrawFrameControl | 0x00e3 | opcode: stloc.s |
| 518 | 2 | B | -2 | System.Windows.Forms.CurrencyManager::.ctor | 0x0021 | instance field ldflda: System.Windows.Forms.CurrencyManager::_state |
| 519 | 2 | B | -2 | System.Windows.Forms.CurrencyManager::List_ListChanged | 0x00ee | instance field ldflda: System.Windows.Forms.CurrencyManager::_state |
| 520 | 2 | C | -2 | System.Windows.Forms.Form::UpdateToolStrip | 0x007b | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 521 | 2 | B | -2 | System.Windows.Forms.Form::UpdateWindowState | 0x0036 | opcode: ldloca.s |
| 522 | 2 | B | -2 | System.Windows.Forms.ListBindingHelper::GetListItemProperties | 0x000b | opcode: isinst: System.Type |
| 523 | 2 | B | -2 | System.Windows.Forms.ListBindingHelper::GetListItemProperties | 0x000f | opcode: isinst: System.Type |
| 524 | 2 | B | -2 | System.Windows.Forms.ListBindingHelper::GetListItemType | 0x0006 | opcode: isinst: System.Type |
| 525 | 2 | G | -1 | System.Windows.Forms.ListBox/IntegerCollection::EnsureSpace | 0x0054 | virtual dispatch (receiver not proven exact): System.Array::CopyTo |
| 526 | 2 | A | -2 | System.Windows.Forms.ScaleHelper::get_LogicalSmallSystemIconSize | 0x0000 | static field with type initializer: System.Windows.Forms.ScaleHelper::s_logicalSmallSystemIconSize |
| 527 | 2 | A | -2 | System.Windows.Forms.ToolStrip::get_RenderMode | 0x002e | call (linked target or signature): System.Type::op_Equality |
| 528 | 2 | B | -2 | System.Windows.Forms.ToolStripItem::DoDragDrop | 0x006e | opcode: ldloca.s |
| 529 | 2 | A | -2 | System.Windows.Forms.ToolStripItem::HandleMouseDown | 0x000c | call (linked target or signature): System.Windows.Forms.ToolStripItem::BeginDragForItemReorder |
| 530 | 2 | A | -2 | System.Windows.Forms.ToolStripManager::get_RenderMode | 0x0021 | call (linked target or signature): System.Type::op_Equality |
| 531 | 2 | A | -2 | System.Windows.Forms.ToolStripManager::GetFirstMenuStripRecursive | 0x00a4 | exception filter |
| 532 | 2 | B | -2 | System.Windows.Forms.ToolStripProfessionalRenderer::RenderBackgroundGradient | 0x005b | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 533 | 2 | B | -2 | Windows.Win32.PInvoke::GetCursorPos | 0x0001 | opcode: stloc.0 |
| 534 | 2 | B | -2 | Windows.Win32.PInvoke::GetScrollInfo | 0x0001 | opcode: stloc.1 |
| 535 | 2 | B | -2 | Windows.Win32.PInvoke::TrackMouseEvent | 0x0001 | opcode: stloc.0 |
| 536 | 2 | B | -2 | Windows.Win32.PInvokeCore::GetIconInfo | 0x0001 | opcode: stloc.1 |
| 537 | 1 | B | -2 | [System.Net.Http, MethodDef 2492, IL 0x0009] | 0x0009 | call (linked target or signature): System.Net.Http.Headers.CacheControlHeaderValue::SetTimeSpan |
| 538 | 1 | B | -2 | [System.Private.CoreLib, MethodDef 34668, IL 0x00b2] | 0x00b2 | opcode: ret |
| 539 | 1 | C | -2 | [System.Private.CoreLib, MethodDef 41704, IL 0x0025] | 0x0025 | opcode: constrained.: TypeSpecification |
| 540 | 1 | A | -2 | Internal.Win32.RegistryKey::GetValueNames | 0x002a | call to runtime internal call: System.String::.ctor |
| 541 | 1 | B | -2 | Interop/Advapi32::LsaOpenPolicy | 0x0012 | opcode: stloc.s |
| 542 | 1 | B | -2 | Interop/Globalization::GetLocales | 0x0001 | member of generic type: System.Runtime.InteropServices.Marshalling.ArrayMarshaller'2/ManagedToUnmanagedIn::GetP... |
| 543 | 1 | B | -2 | Interop/Kernel32::GetSystemDirectoryW | 0x0001 | opcode: stloc.0 |
| 544 | 1 | B | -2 | Interop/WinHttp::WinHttpGetIEProxyConfigForCurrentUser | 0x0008 | opcode: stloc.1 |
| 545 | 1 | B | -2 | Interop/Winsock::select | 0x0002 | opcode: stloc.1 |
| 546 | 1 | C | -2 | System.AppDomain::get_FriendlyName | 0x0016 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetName |
| 547 | 1 | G | -1 | System.Array::CanAssignArrayType | 0x0006 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::GetArrayElementTypeHandle |
| 548 | 1 | G | -1 | System.Array::Clear | 0x0010 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ComponentSize |
| 549 | 1 | B | -2 | System.Array::Clear | 0x000f | instance field ldflda: System.Runtime.CompilerServices.RawArrayData::Data |
| 550 | 1 | B | -2 | System.Array::Copy | 0x0048 | instance field ldflda: System.Runtime.CompilerServices.RawArrayData::Data |
| 551 | 1 | B | -2 | System.Array::Copy | 0x0067 | instance field ldflda: System.Runtime.CompilerServices.RawArrayData::Data |
| 552 | 1 | G | -1 | System.Array::CopyImpl | 0x00e7 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ComponentSize |
| 553 | 1 | G | -1 | System.Array::CopyImplBoxEachElement | 0x000d | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ComponentSize |
| 554 | 1 | G | -1 | System.Array::CopyImplCastCheckEachElement | 0x0043 | call (linked target or signature): System.Runtime.CompilerServices.CastHelpers::ChkCastAny |
| 555 | 1 | G | -1 | System.Array::CopyImplPrimitiveWiden | 0x0014 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ComponentSize |
| 556 | 1 | C | -2 | System.Array::CreateInstanceFromArrayType | 0x0040 | virtual dispatch (receiver not proven exact): System.Type::GetArrayRank |
| 557 | 1 | B | -2 | System.Array::IndexOf | 0x0050 | opcode: isinst: TypeSpecification |
| 558 | 1 | B | -2 | System.Array::InternalCreate | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 559 | 1 | B | -2 | System.Array::InternalCreateFromArrayType | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 560 | 1 | G | -1 | System.Array::InternalGetValue | 0x0008 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::GetArrayElementTypeHandle |
| 561 | 1 | G | -1 | System.Array::InternalSetValue | 0x0008 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::GetArrayElementTypeHandle |
| 562 | 1 | B | -2 | System.Array::IsValueOfElementType | 0x0006 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ElementType |
| 563 | 1 | B | -2 | System.Array::Reverse | 0x00e4 | generic method instantiation: System.Array::UnsafeArrayAsSpan |
| 564 | 1 | G | -1 | System.ArraySegment'1::.ctor | 0x0014 | call (linked target or signature): System.ThrowHelper::ThrowArraySegmentCtorValidationFailedExceptions |
| 565 | 1 | C | -2 | System.Attribute::AreFieldValuesEqual | 0x0026 | virtual dispatch (receiver not proven exact): System.Type::Equals |
| 566 | 1 | B | -2 | System.Attribute::CreateAttributeArrayHelper | 0x000f | opcode: castclass: TypeSpecification |
| 567 | 1 | C | -2 | System.Attribute::GetParentDefinition | 0x0038 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 568 | 1 | C | -2 | System.Attribute::GetParentDefinition | 0x002d | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 569 | 1 | B | -2 | System.Attribute::InternalGetCustomAttributes | 0x0008 | opcode: castclass: TypeSpecification |
| 570 | 1 | B | -2 | System.Attribute::InternalGetCustomAttributes | 0x0008 | opcode: castclass: TypeSpecification |
| 571 | 1 | B | -2 | System.Buffer::MemoryCopy | 0x000f | generic method instantiation: System.Buffer::Memmove |
| 572 | 1 | B | -2 | System.Buffers.ArrayBufferWriter'1::Clear | 0x0013 | opcode: ldloca.s |
| 573 | 1 | B | -2 | System.Buffers.IndexOfAnyAsciiSearcher::ComputeAsciiState | 0x0008 | opcode: ldloca.s |
| 574 | 1 | G | -1 | System.Collections.ArrayList::IndexOf | 0x000e | call (linked target or signature): System.Array::IndexOf |
| 575 | 1 | B | -2 | System.Collections.Concurrent.ConcurrentDictionary'2::GrowTable | 0x003d | opcode: castclass: System.Collections.Generic.IEqualityComparer'1 |
| 576 | 1 | C | -2 | System.Collections.Generic.ArraySortHelper'1::CreateArraySortHelper | 0x0014 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 577 | 1 | G | -1 | System.Collections.Generic.ComparerHelpers::CreateDefaultComparer | 0x001d | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 578 | 1 | A | -2 | System.Collections.Generic.ComparerHelpers::CreateDefaultEqualityComparer | 0x0014 | call (linked target or signature): System.Type::op_Equality |
| 579 | 1 | B | -2 | System.Collections.Generic.Dictionary'2::get_Item | 0x001d | opcode: ldloca.s |
| 580 | 1 | B | -2 | System.Collections.Hashtable::CopyEntries | 0x0035 | value-type instance call (managed receiver address): System.Collections.DictionaryEntry::.ctor |
| 581 | 1 | C | -2 | System.Collections.Specialized.OrderedDictionary::IndexOfKey | 0x0043 | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 582 | 1 | G | -1 | System.ComponentModel.ComponentResourceManager::ApplyResources | 0x01d2 | opcode: stloc.s |
| 583 | 1 | A | -2 | System.ComponentModel.ComponentResourceManager::get_NeutralResourcesCulture | 0x0009 | instance field ldfld: System.Resources.ResourceManager::MainAssembly |
| 584 | 1 | G | -1 | System.ComponentModel.Design.Serialization.InstanceDescriptor::Invoke | 0x0019 | interface dispatch: System.Collections.ICollection::CopyTo |
| 585 | 1 | G | -1 | System.ComponentModel.EventDescriptorCollection::GetEnumerator | 0x0016 | virtual dispatch (receiver not proven exact): System.Array::GetEnumerator |
| 586 | 1 | C | -2 | System.ComponentModel.PropertyDescriptor::CreateInstance | 0x0016 | callvirt (linked target or signature): System.Type::GetConstructor |
| 587 | 1 | C | -2 | System.ComponentModel.PropertyDescriptor::GetTypeFromName | 0x0035 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_FullName |
| 588 | 1 | G | -1 | System.ComponentModel.ReflectEventDescriptor::FillMethods | 0x00d3 | instance field stfld: System.ComponentModel.ReflectEventDescriptor::_type |
| 589 | 1 | C | -2 | System.ComponentModel.ReflectPropertyDescriptor::get_IPropChangedEventValue | 0x0022 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 590 | 1 | C | -2 | System.ComponentModel.ReflectPropertyDescriptor::get_SetMethodValue | 0x0030 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 591 | 1 | G | -1 | System.ComponentModel.ReflectPropertyDescriptor::OnINotifyPropertyChanged | 0x0029 | virtual dispatch (receiver not proven exact): System.ComponentModel.PropertyDescriptor::OnValueChanged |
| 592 | 1 | C | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::GetExtendedProperties | 0x00ac | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 593 | 1 | B | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::InitializeSkipInterfaceAttributeList | 0x002d | opcode: ret |
| 594 | 1 | B | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::ReflectGetAttributes | 0x000d | opcode: castclass: TypeSpecification |
| 595 | 1 | B | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::ReflectGetAttributes | 0x000d | opcode: castclass: TypeSpecification |
| 596 | 1 | B | -2 | System.ComponentModel.ReflectTypeDescriptionProvider::ReflectGetEvents | 0x000d | opcode: castclass: TypeSpecification |
| 597 | 1 | C | -2 | System.ComponentModel.ReflectTypeDescriptionProvider/ReflectedTypeData::GetTypeFromName | 0x0025 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetType |
| 598 | 1 | B | -2 | System.ComponentModel.TypeDescriptor::GetConverterFromRegisteredType | 0x000e | value-type instance call (managed receiver address): System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor::GetConverterFromRegisteredType |
| 599 | 1 | G | -1 | System.ComponentModel.TypeDescriptor::GetNodeForBaseType | 0x000d | opcode: ret |
| 600 | 1 | B | -2 | System.ComponentModel.TypeDescriptor::GetProperties | 0x0020 | value-type instance call (managed receiver address): System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor::GetProperties |
| 601 | 1 | A | -2 | System.ComponentModel.TypeDescriptor::RaiseRefresh | 0x0000 | static field with type initializer: System.ComponentModel.TypeDescriptor::Refreshed |
| 602 | 1 | B | -2 | System.ComponentModel.TypeDescriptor::Refresh | 0x003b | opcode: isinst: System.Type |
| 603 | 1 | B | -2 | System.DefaultBinder::CanChangePrimitive | 0x004f | opcode: stloc.1 |
| 604 | 1 | B | -2 | System.DefaultBinder::CompareMethodSig | 0x0006 | opcode: stloc.0 |
| 605 | 1 | C | -2 | System.DefaultBinder::FindMostSpecificMethod | 0x0001 | virtual dispatch (receiver not proven exact): System.Reflection.MethodBase::GetParametersAsSpan |
| 606 | 1 | B | -2 | System.DefaultBinder::FindMostSpecificType | 0x000c | opcode: isinst: System.Reflection.SignatureType |
| 607 | 1 | C | -2 | System.DefaultBinder::GetHierarchyDepth | 0x0009 | virtual dispatch (receiver not proven exact): System.Type::get_BaseType |
| 608 | 1 | G | -1 | System.Delegate::Combine | 0x0007 | virtual dispatch (receiver not proven exact): System.Delegate::CombineImpl |
| 609 | 1 | G | -1 | System.Delegate::CreateDelegateInternal | 0x0006 | opcode: stloc.0 |
| 610 | 1 | B | -2 | System.Delegate::FindMethodHandle | 0x0004 | opcode: ldloca.s |
| 611 | 1 | B | -2 | System.Delegate::InternalEqualMethodHandles | 0x0000 | opcode: ldarga.s |
| 612 | 1 | G | -1 | System.Delegate::InternalEqualTypes | 0x0024 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_HasTypeEquivalence |
| 613 | 1 | G | -1 | System.Delegate::Remove | 0x0020 | virtual dispatch (receiver not proven exact): System.Delegate::RemoveImpl |
| 614 | 1 | B | -2 | System.Diagnostics.Activity::GenerateRootId | 0x0048 | value-type instance call (managed receiver address): System.Int64::TryFormat |
| 615 | 1 | B | -2 | System.Diagnostics.ActivitySource::CreateActivity | 0x005d | value-type instance call (managed receiver address): System.Diagnostics.ActivityCreationOptions'1::.ctor |
| 616 | 1 | B | -2 | System.Diagnostics.ActivitySpanId::CreateRandom | 0x0012 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 617 | 1 | C | -2 | System.Diagnostics.DiagnosticListener/<>c__DisplayClass5_0::<Subscribe>b__0 | 0x0007 | virtual dispatch (receiver not proven exact): System.Predicate'1::Invoke |
| 618 | 1 | G | -1 | System.Diagnostics.DiagnosticListener/DiagnosticSubscription::Remove | 0x001f | call (linked target or signature): System.Delegate::op_Equality |
| 619 | 1 | C | -2 | System.Diagnostics.DiagnosticMethodInfo::get_Name | 0x0006 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 620 | 1 | C | -2 | System.Diagnostics.DsesActivitySourceListener::CreateActivityListener | 0x0012 | delegate target (ldftn): System.Diagnostics.DsesActivitySourceListener::OnSampleUsingParentId |
| 621 | 1 | C | -2 | System.Diagnostics.DsesFilterAndTransform::CreateActivitySourceTransform | 0x0015 | delegate target (ldftn): System.Diagnostics.DsesFilterAndTransform/<>c::<CreateActivitySourceTransform>b__6_0 |
| 622 | 1 | C | -2 | System.Diagnostics.DsesFilterAndTransform/<>c__DisplayClass10_0::<SetupDiagnosticListen... | 0x005a | delegate target (ldftn): System.Diagnostics.DsesFilterAndTransform/<>c__DisplayClass10_0::<SetupDiagnosticListen... |
| 623 | 1 | A | -2 | System.Diagnostics.DsesFilterAndTransform/TransformSpec/PropertySpec::Fetch | 0x0020 | call (linked target or signature): System.Type::op_Inequality |
| 624 | 1 | A | -2 | System.Diagnostics.DsesFilterAndTransform/TransformSpec/PropertySpec/PropertyFetch::Fet... | 0x005d | call (linked target or signature): System.Type::op_Inequality |
| 625 | 1 | C | -2 | System.Diagnostics.DsesSamplerBuilder::CreateParentRateLimitingSampler | 0x0011 | delegate target (ldftn): System.Diagnostics.DsesSamplerBuilder/<>c__DisplayClass2_0::<CreateParentRateLimitingSa... |
| 626 | 1 | C | -2 | System.Diagnostics.DsesSamplerBuilder::CreateParentRatioSampler | 0x0045 | delegate target (ldftn): System.Diagnostics.DsesSamplerBuilder/<>c__DisplayClass0_0::<CreateParentRatioSampler>b__0 |
| 627 | 1 | C | -2 | System.Diagnostics.Metrics.AggregationManager::.ctor | 0x0129 | delegate target (ldftn): System.Diagnostics.Metrics.AggregationManager/<>c::<.ctor>b__36_0 |
| 628 | 1 | C | -2 | System.Diagnostics.Metrics.AggregationManager::BuildInstrumentState | 0x002f | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 629 | 1 | A | -2 | System.Diagnostics.Metrics.AggregationManager::GetAggregatorFactory | 0x0026 | call (linked target or signature): System.Type::op_Equality |
| 630 | 1 | C | -2 | System.Diagnostics.Metrics.AggregationManager::Include | 0x000f | delegate target (ldftn): System.Diagnostics.Metrics.AggregationManager/<>c__DisplayClass37_0::<Include>b__0 |
| 631 | 1 | C | -2 | System.Diagnostics.Metrics.AggregationManager::IncludeAll | 0x000f | delegate target (ldftn): System.Diagnostics.Metrics.AggregationManager/<>c::<IncludeAll>b__38_0 |
| 632 | 1 | C | -2 | System.Diagnostics.Metrics.AggregationManager::IncludePrefix | 0x000f | delegate target (ldftn): System.Diagnostics.Metrics.AggregationManager/<>c__DisplayClass39_0::<IncludePrefix>b__0 |
| 633 | 1 | C | -2 | System.Diagnostics.Metrics.Meter::Initialize | 0x0036 | delegate target (ldftn): System.Diagnostics.Metrics.Meter/<>c::<Initialize>b__15_0 |
| 634 | 1 | C | -2 | System.Diagnostics.Metrics.MeterListener::EnableMeasurementEvents | 0x0048 | delegate target (ldftn): System.Object::ReferenceEquals |
| 635 | 1 | A | -2 | System.Diagnostics.Metrics.MetricsEventSource/CommandHandler::OnEventCommand | 0x0466 | exception filter |
| 636 | 1 | C2 | -2 | System.Diagnostics.StackTrace::GetStackFramesInternal | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 637 | 1 | B | -2 | System.Diagnostics.Tracing.ConcurrentSet'2::GetOrAdd | 0x0089 | value-type field ldflda: System.Diagnostics.Tracing.ConcurrentSet'2::items |
| 638 | 1 | B | -2 | System.Diagnostics.Tracing.CounterGroup::OnEventSourceCommand | 0x002f | opcode: ldloca.s |
| 639 | 1 | C | -2 | System.Diagnostics.Tracing.EtwEventProvider::GetChangedSessions | 0x000d | delegate target (ldftn): System.Diagnostics.Tracing.EtwEventProvider::GetSessionInfoCallback |
| 640 | 1 | A | -2 | System.Diagnostics.Tracing.EventCounter::Flush | 0x0019 | call (linked target or signature): System.Threading.Interlocked::Exchange |
| 641 | 1 | A | -2 | System.Diagnostics.Tracing.EventParameterInfo::GetTypeCodeExtended | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 642 | 1 | A | -2 | System.Diagnostics.Tracing.EventSource::<WriteEventString>g__GetTrimSafeTraceLoggingEve... | 0x0019 | reference newobj (constructor or signature): System.Diagnostics.Tracing.TraceLoggingEventTypes::.ctor |
| 643 | 1 | G | -1 | System.Diagnostics.Tracing.EventSource::add_EventCommandExecuted | 0x000c | call (linked target or signature): System.Delegate::Combine |
| 644 | 1 | C | -2 | System.Diagnostics.Tracing.EventSource::AddProviderEnumKind | 0x000b | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_ReflectionOnly |
| 645 | 1 | G | -1 | System.Diagnostics.Tracing.EventSource::AddValueToMetaData | 0x0030 | member of generic type: System.Collections.Generic.List'1::AddRange |
| 646 | 1 | B | -2 | System.Diagnostics.Tracing.EventSource::DecodeObjects | 0x01ee | ldtoken (runtime handles): TypeSpecification |
| 647 | 1 | B | -2 | System.Diagnostics.Tracing.EventSource::DefineEventPipeEvents | 0x00ab | opcode: ldloc.s |
| 648 | 1 | C | -2 | System.Diagnostics.Tracing.EventSource::DoCommand | 0x0291 | virtual dispatch (receiver not proven exact): System.EventHandler'1::Invoke |
| 649 | 1 | G | -1 | System.Diagnostics.Tracing.EventSource::GetEventSourceBaseType | 0x0018 | opcode: stloc.0 |
| 650 | 1 | B | -2 | System.Diagnostics.Tracing.EventSource::InitializeProviderMetadata | 0x005b | opcode: ldloca.s |
| 651 | 1 | C | -2 | System.Diagnostics.Tracing.EventSource::IsCustomAttributeDefinedHelper | 0x000b | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_ReflectionOnly |
| 652 | 1 | G | -1 | System.Diagnostics.Tracing.EventSource::IsEnabledByDefault | 0x0019 | value-type instance call (managed receiver address): System.Diagnostics.Tracing.EventDescriptor::get_Level |
| 653 | 1 | C | -2 | System.Diagnostics.Tracing.EventSource::LogEventArgsMismatches | 0x005e | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 654 | 1 | B | -2 | System.Diagnostics.Tracing.EventSource::SendManifest | 0x0013 | opcode: ldloc.1 |
| 655 | 1 | A | -2 | System.Diagnostics.Tracing.EventSource::WriteCleanup | 0x0000 | static field: System.Diagnostics.Tracing.DataCollector::ThreadInstance |
| 656 | 1 | G | -1 | System.Diagnostics.Tracing.EventSource::WriteStringToAllListeners | 0x0021 | member of generic type: System.Collections.ObjectModel.ReadOnlyCollection'1::.ctor |
| 657 | 1 | G | -1 | System.Diagnostics.Tracing.EventSource::WriteToAllListeners | 0x00ff | member of generic type: System.Collections.ObjectModel.ReadOnlyCollection'1::.ctor |
| 658 | 1 | A | -2 | System.Diagnostics.Tracing.ManifestBuilder::AddEventParameter | 0x003f | call (linked target or signature): System.Type::op_Equality |
| 659 | 1 | G | -1 | System.Diagnostics.Tracing.ManifestBuilder::GetTypeName | 0x000f | call (linked target or signature): System.Diagnostics.Tracing.ManifestBuilder::GetTypeName |
| 660 | 1 | G | -1 | System.Diagnostics.Tracing.Statics::CreateDefaultTypeInfo | 0x021d | call (linked target or signature): System.Diagnostics.Tracing.TraceLoggingTypeInfo::GetInstance |
| 661 | 1 | A | -2 | System.Diagnostics.Tracing.TraceLoggingDataCollector::AddNullTerminatedString | 0x0000 | static field: System.Diagnostics.Tracing.DataCollector::ThreadInstance |
| 662 | 1 | A | -2 | System.Diagnostics.Tracing.TraceLoggingDataCollector::AddScalar | 0x0000 | static field: System.Diagnostics.Tracing.DataCollector::ThreadInstance |
| 663 | 1 | B | -2 | System.Diagnostics.Tracing.TraceLoggingDataCollector::AddScalar | 0x0005 | opcode: ldarga.s |
| 664 | 1 | A | -2 | System.Diagnostics.Tracing.TraceLoggingDataCollector::AddScalar | 0x0000 | static field: System.Diagnostics.Tracing.DataCollector::ThreadInstance |
| 665 | 1 | A | -2 | System.Diagnostics.Tracing.TraceLoggingDataCollector::BeginBufferedArray | 0x0000 | static field: System.Diagnostics.Tracing.DataCollector::ThreadInstance |
| 666 | 1 | A | -2 | System.Diagnostics.Tracing.TraceLoggingDataCollector::EndBufferedArray | 0x0000 | static field: System.Diagnostics.Tracing.DataCollector::ThreadInstance |
| 667 | 1 | B | -2 | System.Diagnostics.Tracing.TraceLoggingEventHandleTable::get_Item | 0x0007 | instance field ldflda: System.Diagnostics.Tracing.TraceLoggingEventHandleTable::m_innerTable |
| 668 | 1 | B | -2 | System.Diagnostics.Tracing.TraceLoggingEventHandleTable::SetEventHandle | 0x003a | instance field ldflda: System.Diagnostics.Tracing.TraceLoggingEventHandleTable::m_innerTable |
| 669 | 1 | C | -2 | System.Diagnostics.Tracing.TypeAnalysis::.ctor | 0x00a0 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 670 | 1 | C | -2 | System.Drawing.ColorTable::FillWithProperties | 0x002a | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 671 | 1 | A | -2 | System.Drawing.Drawing2D.GraphicsPath::Dispose | 0x0031 | exception filter |
| 672 | 1 | B | -2 | System.Drawing.Font::.ctor | 0x0038 | opcode: ldloca.s |
| 673 | 1 | C | -2 | System.Drawing.Font::CreateNativeFont | 0x004e | opcode: constrained.: System.Drawing.FontStyle |
| 674 | 1 | B | -2 | System.Drawing.Graphics::FillRectangles | 0x000d | generic method instantiation: System.MemoryExtensions::AsSpan |
| 675 | 1 | G | -1 | System.Drawing.Graphics::get_SmoothingMode | 0x0009 | opcode: conv.u |
| 676 | 1 | G | -1 | System.Drawing.Graphics::get_TextRenderingHint | 0x0009 | opcode: conv.u |
| 677 | 1 | G | -1 | System.Drawing.Image::CreateImageObject | 0x0005 | opcode: conv.u |
| 678 | 1 | A | -2 | System.Drawing.Image::GetAnimatedGifRawData | 0x0184 | exception filter |
| 679 | 1 | B | -2 | System.Drawing.Imaging.PropertyItem::FromNative | 0x004d | opcode: ldloca.s |
| 680 | 1 | B | -2 | System.Drawing.Internal.SystemColorTracker::CleanOutBrokenLinks | 0x006a | opcode: ldelema: System.WeakReference'1 |
| 681 | 1 | G | -1 | System.Drawing.StringFormat::get_Alignment | 0x0008 | opcode: conv.u |
| 682 | 1 | G | -1 | System.Drawing.StringFormat::get_HotkeyPrefix | 0x0008 | opcode: conv.u |
| 683 | 1 | G | -1 | System.Drawing.StringFormat::get_LineAlignment | 0x0008 | opcode: conv.u |
| 684 | 1 | G | -1 | System.Drawing.StringFormat::get_Trimming | 0x0008 | opcode: conv.u |
| 685 | 1 | B | -2 | System.Drawing.SystemFonts::get_IconTitleFont | 0x0022 | opcode: ldloca.s |
| 686 | 1 | B | -2 | System.Enum::Format | 0x0054 | opcode: castclass: System.Enum |
| 687 | 1 | C | -2 | System.Enum::GetUnderlyingType | 0x000c | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 688 | 1 | G | -1 | System.Enum::InternalGetCorElementType | 0x000e | call to runtime internal call: System.Runtime.CompilerServices.MethodTable::GetPrimitiveCorElementType |
| 689 | 1 | C | -2 | System.Enum::IsDefined | 0x001a | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 690 | 1 | C | -2 | System.Enum::ToObject | 0x00dd | virtual dispatch (receiver not proven exact): System.Type::GetEnumUnderlyingType |
| 691 | 1 | C | -2 | System.Exception::GetClassName | 0x0006 | virtual dispatch (receiver not proven exact): System.Object::ToString |
| 692 | 1 | A | -2 | System.Formats.Asn1.AsnDecoder::GetPrimitiveIntegerSize | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 693 | 1 | B | -2 | System.Formats.Nrbf.ClassRecord::GetMember | 0x0034 | opcode: isinst: TypeSpecification |
| 694 | 1 | B | -2 | System.Formats.Nrbf.ClassWithIdRecord::Decode | 0x0057 | value-type instance call (managed receiver address): System.Formats.Nrbf.SerializationRecordId::Equals |
| 695 | 1 | B | -2 | System.Formats.Nrbf.MemberPrimitiveTypedRecord'1::.ctor | 0x0008 | instance field ldflda: System.Formats.Nrbf.MemberPrimitiveTypedRecord'1::<Id>k__BackingField |
| 696 | 1 | B | -2 | System.Formats.Nrbf.RecordMap::Add | 0x000e | value-type instance call (managed receiver address): System.Formats.Nrbf.SerializationRecordId::Equals |
| 697 | 1 | G | -1 | System.GC::SuppressFinalize | 0x0011 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_HasFinalizer |
| 698 | 1 | G | -1 | System.Globalization.CalendarData::EnumCalendarInfoCallback | 0x0008 | opcode: stloc.1 |
| 699 | 1 | G | -1 | System.Globalization.CalendarData::EnumCalendarInfoCallback | 0x0001 | opcode: stloc.0 |
| 700 | 1 | G | -1 | System.Globalization.CalendarData::EnumCalendarsCallback | 0x0001 | opcode: stloc.0 |
| 701 | 1 | A | -2 | System.Globalization.CalendarData::IcuLoadCalendarDataFromSystem | 0x0041 | call (linked target or signature): System.Globalization.CalendarData::EnumDatePatterns |
| 702 | 1 | B | -2 | System.Globalization.CalendarData::NlsGetCalendars | 0x004c | opcode: ldloca.s |
| 703 | 1 | A | -2 | System.Globalization.CalendarData::NlsLoadCalendarDataFromSystem | 0x0059 | call (linked target or signature): System.Globalization.CalendarData::CallEnumCalendarInfo |
| 704 | 1 | B | -2 | System.Globalization.CalendarData::NormalizeDatePattern | 0x0032 | value-type instance call (managed receiver address): System.Text.ValueStringBuilder::.ctor |
| 705 | 1 | A | -2 | System.Globalization.CalendricalCalculationsHelper::EphemerisCorrection1620to1699 | 0x0009 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_Coefficients1620to1699 |
| 706 | 1 | A | -2 | System.Globalization.CalendricalCalculationsHelper::EphemerisCorrection1700to1799 | 0x0009 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_Coefficients1700to1799 |
| 707 | 1 | A | -2 | System.Globalization.CalendricalCalculationsHelper::EphemerisCorrection1800to1899 | 0x0007 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_Coefficients1800to1899 |
| 708 | 1 | A | -2 | System.Globalization.CalendricalCalculationsHelper::Obliquity | 0x0000 | call (linked target or signature): System.Globalization.CalendricalCalculationsHelper::get_Coefficients |
| 709 | 1 | B | -2 | System.Globalization.CompareInfo::EndsWithOrdinalIgnoreCaseHelper | 0x001a | opcode: stloc.2 |
| 710 | 1 | B | -2 | System.Globalization.CompareInfo::IcuGetHashCodeOfString | 0x0064 | opcode: ldloc.s |
| 711 | 1 | B | -2 | System.Globalization.CompareInfo::IcuIndexOfCore | 0x0037 | opcode: stloc.1 |
| 712 | 1 | B | -2 | System.Globalization.CompareInfo::StartsWithOrdinalIgnoreCaseHelper | 0x001a | opcode: stloc.2 |
| 713 | 1 | G | -1 | System.Globalization.CultureData::EnumAllSystemLocalesProc | 0x0001 | value-type field ldfld: System.Globalization.CultureData/EnumData::strings |
| 714 | 1 | G | -1 | System.Globalization.CultureData::EnumTimeCallback | 0x0001 | value-type field ldfld: System.Globalization.CultureData/EnumData::strings |
| 715 | 1 | B | -2 | System.Globalization.CultureData::NlsEnumCultures | 0x004f | opcode: ldloca.s |
| 716 | 1 | B | -2 | System.Globalization.CultureData::NormalizeCultureName | 0x00d2 | opcode: ldarga.s |
| 717 | 1 | B | -2 | System.Globalization.DateTimeFormatInfo::get_AbbreviatedDayNames | 0x000b | opcode: castclass: TypeSpecification |
| 718 | 1 | B | -2 | System.Globalization.DateTimeFormatInfo::get_DayNames | 0x000b | opcode: castclass: TypeSpecification |
| 719 | 1 | B | -2 | System.Globalization.DateTimeFormatInfoScanner::GetFormatFlagGenitiveMonth | 0x0001 | generic method instantiation: System.MemoryExtensions::AsSpan |
| 720 | 1 | B | -2 | System.Globalization.HebrewCalendar::GetDatePart | 0x00a6 | opcode: ldloca.s |
| 721 | 1 | B | -2 | System.Globalization.HebrewCalendar::GetDayDifference | 0x0046 | opcode: ldloca.s |
| 722 | 1 | B | -2 | System.Globalization.IdnMapping::IcuGetAsciiCore | 0x0081 | opcode: ldelema: System.Char |
| 723 | 1 | B | -2 | System.Globalization.IdnMapping::IcuGetUnicodeCore | 0x0038 | opcode: ldelema: System.Char |
| 724 | 1 | B | -2 | System.Globalization.IdnMapping::IcuGetUnicodeCore | 0x004a | opcode: ldloc.2 |
| 725 | 1 | B | -2 | System.Globalization.IdnMapping::NlsGetAsciiCore | 0x003e | opcode: ldelema: System.Char |
| 726 | 1 | B | -2 | System.Globalization.IdnMapping::NlsGetUnicodeCore | 0x003e | opcode: ldelema: System.Char |
| 727 | 1 | B | -2 | System.Globalization.JapaneseCalendar::CompareEraRanges | 0x000c | value-type instance call (managed receiver address): System.Int64::CompareTo |
| 728 | 1 | B | -2 | System.Globalization.JapaneseCalendar::GetEraFromValue | 0x0076 | opcode: stloc.s |
| 729 | 1 | B | -2 | System.Globalization.JapaneseCalendar::NlsGetJapaneseEras | 0x00a8 | generic method instantiation: System.Array::Resize |
| 730 | 1 | B | -2 | System.Globalization.Ordinal::EqualsIgnoreCase_Scalar | 0x000e | generic method instantiation: System.Runtime.CompilerServices.Unsafe::AddByteOffset |
| 731 | 1 | B | -2 | System.Globalization.Ordinal::IndexOf | 0x0016 | opcode: ldloca.s |
| 732 | 1 | B | -2 | System.Globalization.OrdinalCasing::InitCasingTable | 0x001f | opcode: ldloca.s |
| 733 | 1 | B | -2 | System.Guid::EqualsCore | 0x002e | opcode: stloc.0 |
| 734 | 1 | B | -2 | System.Guid::ToString | 0x0007 | value-type instance call (managed receiver address): System.Guid::ToString |
| 735 | 1 | B | -2 | System.IO.Path::GetDirectoryNameOffset | 0x0019 | opcode: ldarga.s |
| 736 | 1 | B | -2 | System.IO.Path::GetFileName | 0x001a | opcode: ldarga.s |
| 737 | 1 | B | -2 | System.IO.PinnedBufferMemoryStream::.ctor | 0x0029 | opcode: stloc.2 |
| 738 | 1 | B | -2 | System.Math::Truncate | 0x0001 | opcode: ldarga.s |
| 739 | 1 | B | -2 | System.MemoryExtensions::AsSpan | 0x0003 | value-type newobj: System.Span'1::.ctor |
| 740 | 1 | B | -2 | System.ModuleHandle::GetDynamicMethod | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 741 | 1 | B | -2 | System.ModuleHandle::ResolveMethodHandle | 0x003f | opcode: stloc.s |
| 742 | 1 | B | -2 | System.MulticastDelegate::DeleteFromInvocationList | 0x0006 | opcode: castclass: TypeSpecification |
| 743 | 1 | C | -2 | System.MulticastDelegate::EqualInvocationLists | 0x000c | virtual dispatch (receiver not proven exact): System.Object::Equals |
| 744 | 1 | B | -2 | System.MulticastDelegate::InvocationListEquals | 0x0006 | opcode: castclass: TypeSpecification |
| 745 | 1 | B | -2 | System.MulticastDelegate::TryGetAt | 0x0006 | opcode: isinst: TypeSpecification |
| 746 | 1 | G | -1 | System.Net.ArrayBuffer::EnsureAvailableSpaceCore | 0x0046 | call (linked target or signature): System.Buffer::BlockCopy |
| 747 | 1 | B | -2 | System.Net.IPAddress::Equals | 0x003c | opcode: stloc.0 |
| 748 | 1 | B | -2 | System.Net.IPAddress::WriteIPv6Bytes | 0x006f | opcode: ldloca.s |
| 749 | 1 | B | -2 | System.Net.NetEventSource::DumpBuffer | 0x0026 | opcode: ldloca.s |
| 750 | 1 | A | -2 | System.Net.NetworkInformation.SystemUnicastIPAddressInformation::MarshalUnicastIpAddres... | 0x000c | reference newobj (constructor or signature): System.Net.NetworkInformation.SystemUnicastIPAddressInformation::.ctor |
| 751 | 1 | B | -2 | System.Net.NetworkInformation.UnicastIPAddressInformation::PrefixLengthToSubnetMask | 0x0020 | opcode: ldloca.s |
| 752 | 1 | A | -2 | System.Net.Sockets.SafeSocketHandle::CloseHandle | 0x001b | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 753 | 1 | A | -2 | System.Net.Sockets.SafeSocketHandle::DoCloseHandle | 0x0021 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 754 | 1 | A | -2 | System.Net.Sockets.SafeSocketHandle::OnHandleClose | 0x0011 | instance field ldfld: System.Runtime.InteropServices.SafeHandle::handle |
| 755 | 1 | B | -2 | System.Net.Sockets.Socket::get_RemoteEndPoint | 0x00b4 | opcode: ldloca.s |
| 756 | 1 | A | -2 | System.Net.Sockets.SocketAsyncEventArgs::DoOperationReceiveMultiBuffer | 0x0068 | exception filter |
| 757 | 1 | A | -2 | System.Net.Sockets.SocketAsyncEventArgs::DoOperationSendMultiBuffer | 0x0064 | exception filter |
| 758 | 1 | B | -2 | System.Net.Sockets.SocketAsyncEventArgs::FinishOperationAccept | 0x00a4 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 759 | 1 | B | -2 | System.Net.Sockets.SocketAsyncEventArgs::UpdateReceivedSocketAddress | 0x001c | opcode: ldloca.s |
| 760 | 1 | B | -2 | System.Net.Sockets.SocketPal::GetIPPacketInformation | 0x0038 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 761 | 1 | A | -2 | System.Private.Windows.Nrbf.SerializationRecordExtensions::DecodeNrbf | 0x004d | exception filter |
| 762 | 1 | B | -2 | System.Reflection.Assembly::GetEntryAssemblyInternal | 0x0002 | opcode: ldloca.s |
| 763 | 1 | B | -2 | System.Reflection.AssemblyNameParser::TryParse | 0x00f5 | opcode: ldloca.s |
| 764 | 1 | B | -2 | System.Reflection.Associates::AssignAssociates | 0x0012 | opcode: ldloca.s |
| 765 | 1 | B | -2 | System.Reflection.CerHashtable'2::get_Item | 0x0037 | opcode: readonly. |
| 766 | 1 | B | -2 | System.Reflection.CustomAttribute::CreateAttributeArrayHelper | 0x0079 | opcode: castclass: TypeSpecification |
| 767 | 1 | G | -1 | System.Reflection.CustomAttribute::GetCustomAttributes | 0x002b | opcode: starg.s |
| 768 | 1 | G | -1 | System.Reflection.CustomAttribute::IsDefined | 0x003b | opcode: starg.s |
| 769 | 1 | G | -1 | System.Reflection.CustomAttribute::MatchesTypeFilter | 0x002f | opcode: stloc.0 |
| 770 | 1 | G | -1 | System.Reflection.CustomAttributeType::.ctor | 0x0023 | opcode: starg.s |
| 771 | 1 | B | -2 | System.Reflection.Emit.DynamicILGenerator::GetCallableMethod | 0x001e | opcode: castclass: TypeSpecification |
| 772 | 1 | B | -2 | System.Reflection.Emit.DynamicILInfo::GetCallableMethod | 0x001e | opcode: castclass: TypeSpecification |
| 773 | 1 | B | -2 | System.Reflection.Emit.DynamicMethod::LoadParameters | 0x000e | opcode: stloc.2 |
| 774 | 1 | C | -2 | System.Reflection.Emit.RuntimeAssemblyBuilder::.ctor | 0x0023 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_ManifestModule |
| 775 | 1 | B | -2 | System.Reflection.Emit.RuntimeModuleBuilder::GetMemberRef | 0x000b | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 776 | 1 | B | -2 | System.Reflection.Emit.RuntimeModuleBuilder::GetMemberRefFromSignature | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 777 | 1 | B | -2 | System.Reflection.Emit.RuntimeModuleBuilder::GetMemberRefOfMethodInfo | 0x0004 | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 778 | 1 | B | -2 | System.Reflection.Emit.RuntimeModuleBuilder::GetTypeRefNested | 0x0035 | value-type newobj: System.Runtime.CompilerServices.QCallModule::.ctor |
| 779 | 1 | G | -1 | System.Reflection.Emit.SignatureHelper::AddOneArgTypeHelperWorker | 0x0058 | call (linked target or signature): System.Reflection.Emit.SignatureHelper::AddOneArgTypeHelperWorker |
| 780 | 1 | A | -2 | System.Reflection.Emit.SignatureHelper::GetSignature | 0x0049 | call (linked target or signature): System.Array::Copy |
| 781 | 1 | G | -1 | System.Reflection.Emit.SignatureHelper::SetNumberOfSignatureElements | 0x0096 | call (linked target or signature): System.Buffer::BlockCopy |
| 782 | 1 | A | -2 | System.Reflection.Emit.SymbolType::FormatRank | 0x0018 | call to runtime internal call: System.String::.ctor |
| 783 | 1 | G | -1 | System.Reflection.Emit.TypeBuilderInstantiation::Substitute | 0x0060 | opcode: ret |
| 784 | 1 | A | -2 | System.Reflection.FieldAccessor::GetPrimitiveAccessorTypeForInstance | 0x000d | call (linked target or signature): System.Type::op_Equality |
| 785 | 1 | A | -2 | System.Reflection.FieldAccessor::GetPrimitiveAccessorTypeForStatic | 0x000d | call (linked target or signature): System.Type::op_Equality |
| 786 | 1 | C | -2 | System.Reflection.FieldAccessor::GetValue | 0x01da | virtual dispatch (receiver not proven exact): System.Type::get_ContainsGenericParameters |
| 787 | 1 | C | -2 | System.Reflection.FieldAccessor::Initialize | 0x005f | virtual dispatch (receiver not proven exact): System.Type::get_TypeHandle |
| 788 | 1 | C | -2 | System.Reflection.FieldAccessor::SetValue | 0x029e | virtual dispatch (receiver not proven exact): System.Type::get_ContainsGenericParameters |
| 789 | 1 | B | -2 | System.Reflection.InvokerEmitUtil::CreateInvokeDelegate_Obj4Args | 0x00fd | opcode: stloc.s |
| 790 | 1 | B | -2 | System.Reflection.InvokerEmitUtil::CreateInvokeDelegate_ObjSpanArgs | 0x00d6 | opcode: stloc.s |
| 791 | 1 | B | -2 | System.Reflection.InvokerEmitUtil::CreateInvokeDelegate_RefArgs | 0x00e3 | opcode: stloc.s |
| 792 | 1 | C | -2 | System.Reflection.InvokerEmitUtil::EmitCallAndReturnHandling | 0x0138 | virtual dispatch (receiver not proven exact): System.Type::get_IsFunctionPointer |
| 793 | 1 | B | -2 | System.Reflection.InvokerEmitUtil/Methods::Pointer_Box | 0x0020 | ldtoken (runtime handles): TypeSpecification |
| 794 | 1 | B | -2 | System.Reflection.InvokerEmitUtil/Methods::Span_get_Item | 0x0009 | ldtoken (runtime handles): System.Span'1 |
| 795 | 1 | A | -2 | System.Reflection.InvokerEmitUtil/Methods::Type_GetTypeFromHandle | 0x002b | call (linked target or signature): System.Type::GetMethod |
| 796 | 1 | A | -2 | System.Reflection.InvokeUtils::ConvertOrWiden | 0x0200 | call (linked target or signature): System.Type::op_Equality |
| 797 | 1 | C | -2 | System.Reflection.MdFieldInfo::GetValue | 0x0017 | virtual dispatch (receiver not proven exact): System.Type::get_TypeHandle |
| 798 | 1 | B | -2 | System.Reflection.Metadata.TypeName::AppendFullName | 0x0030 | opcode: stloc.0 |
| 799 | 1 | B | -2 | System.Reflection.Metadata.TypeName::AppendName | 0x0072 | opcode: ldloca.s |
| 800 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokeConstructorWithoutAlloc | 0x011b | exception filter |
| 801 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokeConstructorWithoutAlloc | 0x001f | exception filter |
| 802 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokePropertySetter | 0x005e | exception filter |
| 803 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokeWithFewArgs | 0x00b4 | exception filter |
| 804 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokeWithManyArgs | 0x00e6 | exception filter |
| 805 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokeWithNoArgs | 0x0051 | exception filter |
| 806 | 1 | A | -2 | System.Reflection.MethodBaseInvoker::InvokeWithOneArg | 0x008f | exception filter |
| 807 | 1 | B | -2 | System.Reflection.MethodInvoker::InvokeDirectByRef | 0x0011 | value-type field ldflda: System.Reflection.MethodBase/StackAllocatedArguments::_args |
| 808 | 1 | C | -2 | System.Reflection.MethodInvokerCommon::ValidateInvokeTarget | 0x0015 | virtual dispatch (receiver not proven exact): System.Type::IsInstanceOfType |
| 809 | 1 | B | -2 | System.Reflection.NullabilityInfoContext::CheckGenericParameters | 0x0037 | opcode: stloc.0 |
| 810 | 1 | B | -2 | System.Reflection.NullabilityInfoContext::GetMetaParameter | 0x0006 | opcode: stloc.0 |
| 811 | 1 | B | -2 | System.Reflection.NullabilityInfoContext::GetPropertyMetaType | 0x001e | opcode: stloc.1 |
| 812 | 1 | B | -2 | System.Reflection.NullabilityInfoContext::TryLoadGenericMetaTypeNullability | 0x000a | opcode: isinst: System.Reflection.FieldInfo |
| 813 | 1 | G | -1 | System.Reflection.Pointer::.ctor | 0x000f | instance field stfld: System.Reflection.Pointer::_ptrType |
| 814 | 1 | G | -1 | System.Reflection.PseudoCustomAttribute::CreatePseudoCustomAttributeHashSet | 0x00a1 | opcode: stloc.1 |
| 815 | 1 | G | -1 | System.Reflection.PseudoCustomAttribute::GetCustomAttributes | 0x002f | virtual dispatch (receiver not proven exact): System.Collections.Generic.HashSet'1::Contains |
| 816 | 1 | G | -1 | System.Reflection.PseudoCustomAttribute::GetCustomAttributes | 0x002f | virtual dispatch (receiver not proven exact): System.Collections.Generic.HashSet'1::Contains |
| 817 | 1 | G | -1 | System.Reflection.PseudoCustomAttribute::GetCustomAttributes | 0x002f | virtual dispatch (receiver not proven exact): System.Collections.Generic.HashSet'1::Contains |
| 818 | 1 | A | -2 | System.Reflection.PseudoCustomAttribute::GetCustomAttributes | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 819 | 1 | A | -2 | System.Reflection.PseudoCustomAttribute::GetCustomAttributes | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 820 | 1 | A | -2 | System.Reflection.PseudoCustomAttribute::GetCustomAttributes | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 821 | 1 | C | -2 | System.Reflection.PseudoCustomAttribute::GetFieldOffsetCustomAttribute | 0x001e | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_MetadataToken |
| 822 | 1 | A | -2 | System.Reflection.PseudoCustomAttribute::IsDefined | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 823 | 1 | B | -2 | System.Reflection.RuntimeAssembly::GetFlags | 0x0002 | opcode: ldloca.s |
| 824 | 1 | B | -2 | System.Reflection.RuntimeAssembly::GetPublicKey | 0x0004 | opcode: ldloca.s |
| 825 | 1 | B | -2 | System.Reflection.RuntimeAssembly::GetSimpleName | 0x0004 | opcode: ldloca.s |
| 826 | 1 | B | -2 | System.Reflection.RuntimeAssembly::GetVersion | 0x0002 | opcode: ldloca.s |
| 827 | 1 | A | -2 | System.Reflection.RuntimeConstructorInfo::CheckCanCreateInstance | 0x0087 | call (linked target or signature): System.Type::op_Equality |
| 828 | 1 | C | -2 | System.Reflection.RuntimeConstructorInfo::CheckCanCreateInstance | 0x0064 | virtual dispatch (receiver not proven exact): System.Type::get_ContainsGenericParameters |
| 829 | 1 | C | -2 | System.Reflection.RuntimeConstructorInfo::ComputeAndUpdateInvocationFlags | 0x0026 | virtual dispatch (receiver not proven exact): System.Type::get_ContainsGenericParameters |
| 830 | 1 | A | -2 | System.Reflection.RuntimeConstructorInfo::InvokeClassConstructor | 0x0016 | call (linked target or signature): System.Runtime.CompilerServices.RuntimeHelpers::RunClassConstructor |
| 831 | 1 | C | -2 | System.Reflection.RuntimeCustomAttributeData::Init | 0x000d | virtual dispatch (receiver not proven exact): System.Type::GetConstructors |
| 832 | 1 | C | -2 | System.Reflection.RuntimeCustomAttributeData::Init | 0x000f | virtual dispatch (receiver not proven exact): System.Type::GetConstructors |
| 833 | 1 | C | -2 | System.Reflection.RuntimeCustomAttributeData::Init | 0x0026 | callvirt (linked target or signature): System.Type::GetConstructor |
| 834 | 1 | C | -2 | System.Reflection.RuntimeCustomAttributeData::Init | 0x000b | virtual dispatch (receiver not proven exact): System.Type::GetConstructors |
| 835 | 1 | A | -2 | System.Reflection.RuntimeCustomAttributeData::TypeToCustomAttributeEncoding | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 836 | 1 | C | -2 | System.Reflection.RuntimeMethodInfo::<ComputeAndUpdateInvocationFlags>g__IsDisallowedBy... | 0x0012 | virtual dispatch (receiver not proven exact): System.Type::get_IsByRefLike |
| 837 | 1 | C | -2 | System.Reflection.RuntimeMethodInfo::ComputeAndUpdateInvocationFlags | 0x0037 | virtual dispatch (receiver not proven exact): System.Type::get_ContainsGenericParameters |
| 838 | 1 | G | -1 | System.Reflection.RuntimeMethodInfo::CreateDelegateInternal | 0x0026 | callvirt (linked target or signature): System.RuntimeType::IsDelegate |
| 839 | 1 | B | -2 | System.Reflection.RuntimeParameterInfo::.ctor | 0x0046 | instance field ldflda: System.Reflection.RuntimeParameterInfo::m_scope |
| 840 | 1 | C | -2 | System.Reflection.RuntimeParameterInfo::GetCustomAttributes | 0x000c | virtual dispatch (receiver not proven exact): System.Type::get_UnderlyingSystemType |
| 841 | 1 | C | -2 | System.Reflection.RuntimeParameterInfo::GetDefaultValueFromCustomAttributeData | 0x0047 | virtual dispatch (receiver not proven exact): System.Type::IsSubclassOf |
| 842 | 1 | C | -2 | System.Reflection.RuntimeParameterInfo::TryGetDefaultValueInternal | 0x0038 | virtual dispatch (receiver not proven exact): System.Type::get_TypeHandle |
| 843 | 1 | G | -1 | System.Reflection.SignatureTypeExtensions::MatchesExactly | 0x001c | call (linked target or signature): System.Reflection.SignatureTypeExtensions::MatchesExactly |
| 844 | 1 | B | -2 | System.Reflection.SignatureTypeExtensions::MatchesParameterTypeExactly | 0x0001 | opcode: isinst: System.Reflection.SignatureType |
| 845 | 1 | A | -2 | System.Reflection.TypeInfo::GetRankString | 0x0018 | call to runtime internal call: System.String::.ctor |
| 846 | 1 | C | -2 | System.Resources.ManifestBasedResourceGroveler::HandleResourceStreamMissing | 0x0053 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetName |
| 847 | 1 | C | -2 | System.Resources.ManifestBasedResourceGroveler::HandleSatelliteMissing | 0x000b | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetName |
| 848 | 1 | B | -2 | System.Resources.ResourceReader::FindType | 0x003f | opcode: ret |
| 849 | 1 | B | -2 | System.Resources.RuntimeResourceSet::GetObject | 0x010e | value-type instance call (managed receiver address): System.Resources.ResourceLocator::.ctor |
| 850 | 1 | G | -1 | System.Runtime.CompilerServices.CastHelpers::ChkCastAny | 0x0009 | opcode: stloc.0 |
| 851 | 1 | C2 | -2 | System.Runtime.CompilerServices.CastHelpers::ChkCastAny_NoCacheLookup | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 852 | 1 | G | -1 | System.Runtime.CompilerServices.CastHelpers::IsInstanceOfAny | 0x0009 | opcode: stloc.0 |
| 853 | 1 | C2 | -2 | System.Runtime.CompilerServices.CastHelpers::IsInstanceOfAny_NoCacheLookup | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 854 | 1 | G | -1 | System.Runtime.CompilerServices.CastHelpers::ThrowInvalidCastException | 0x0007 | call to P/Invoke: System.Runtime.CompilerServices.CastHelpers::ThrowInvalidCastExceptionInternal |
| 855 | 1 | C | -2 | System.Runtime.CompilerServices.ConditionalWeakTable'2::GetOrCreateValue | 0x0010 | delegate target (ldftn): System.Runtime.CompilerServices.ConditionalWeakTable'2/<>c::<GetOrCreateValue>b__17_0 |
| 856 | 1 | C | -2 | System.Runtime.CompilerServices.DefaultInterpolatedStringHandler::AppendFormatted | 0x00e4 | opcode: constrained.: TypeSpecification |
| 857 | 1 | C2 | -2 | System.Runtime.CompilerServices.RuntimeHelpers::<GetHashCode>g__GetHashCodeWorker\|15_0 | 0x0007 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 858 | 1 | B | -2 | System.Runtime.CompilerServices.RuntimeHelpers::AllocateTypeAssociatedMemory | 0x0027 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 859 | 1 | B | -2 | System.Runtime.CompilerServices.RuntimeHelpers::CanPrimitiveWiden | 0x0000 | ldtoken (runtime handles): FieldDefinition |
| 860 | 1 | G | -1 | System.Runtime.CompilerServices.RuntimeHelpers::GetElementSize | 0x0006 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ComponentSize |
| 861 | 1 | G | -1 | System.Runtime.CompilerServices.RuntimeHelpers::GetRawObjectDataSize | 0x0008 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::BaseSize |
| 862 | 1 | G | -1 | System.Runtime.CompilerServices.RuntimeHelpers::GetUninitializedObject | 0x0025 | callvirt (linked target or signature): System.RuntimeType::GetUninitializedObject |
| 863 | 1 | G | -1 | System.Runtime.CompilerServices.RuntimeHelpers::ObjectHasComponentSize | 0x0006 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_HasComponentSize |
| 864 | 1 | B | -2 | System.Runtime.CompilerServices.TypeHandle::TypeHandleOf | 0x000f | value-type static call: System.RuntimeTypeHandle::ToIntPtr |
| 865 | 1 | C2 | -2 | System.Runtime.DependentHandle::InternalAllocWithGCTransition | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 866 | 1 | B | -2 | System.Runtime.DependentHandle::InternalGetTarget | 0x0001 | opcode: ldind.ref |
| 867 | 1 | C2 | -2 | System.Runtime.InteropServices.ComWrappers::CreateTaggedImplVftbl | 0x0029 | call (linked target or signature): System.Runtime.InteropServices.ComWrappers::GetIUnknownImpl |
| 868 | 1 | C2 | -2 | System.Runtime.InteropServices.ComWrappers::TryGetComInterfaceDispatch | 0x003f | opcode: calli: ModuleDefinition |
| 869 | 1 | A | -2 | System.Runtime.InteropServices.ComWrappers::TryGetOrCreateObjectForComInstanceInternal | 0x0027 | call (linked target or signature): System.Enum::HasFlag |
| 870 | 1 | A | -2 | System.Runtime.InteropServices.ComWrappers/ManagedObjectWrapper::AddRef | 0x0006 | call (linked target or signature): System.Threading.Interlocked::Increment |
| 871 | 1 | A | -2 | System.Runtime.InteropServices.ComWrappers/ManagedObjectWrapperHolder::get_IsActivated | 0x001a | call (linked target or signature): System.Enum::HasFlag |
| 872 | 1 | A | -2 | System.Runtime.InteropServices.ComWrappers/NativeObjectWrapper::.ctor | 0x0029 | call (linked target or signature): System.Enum::HasFlag |
| 873 | 1 | A | -2 | System.Runtime.InteropServices.ComWrappers/ReferenceTrackerNativeObjectWrapper::.ctor | 0x003f | call (linked target or signature): System.Enum::HasFlag |
| 874 | 1 | B | -2 | System.Runtime.InteropServices.GCHandle::GetHashCode | 0x0006 | value-type instance call (managed receiver address): System.IntPtr::GetHashCode |
| 875 | 1 | C2 | -2 | System.Runtime.InteropServices.GCHandle::InternalAllocWithGCTransition | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 876 | 1 | B | -2 | System.Runtime.InteropServices.GCHandleSet::Add | 0x0030 | value-type instance call (managed receiver address): System.Runtime.InteropServices.GCHandle::Equals |
| 877 | 1 | B | -2 | System.Runtime.InteropServices.Marshal::CopyToNative | 0x001f | opcode: ldloca.s |
| 878 | 1 | G | -1 | System.Runtime.InteropServices.Marshal::DestroyStructure | 0x0048 | callvirt (linked target or signature): System.RuntimeType::GetUnderlyingNativeHandle |
| 879 | 1 | G | -1 | System.Runtime.InteropServices.Marshal::IsPinnable | 0x0009 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_ContainsGCPointers |
| 880 | 1 | A | -2 | System.Runtime.InteropServices.Marshal::PtrToStringAnsi | 0x0019 | call to runtime internal call: System.String::.ctor |
| 881 | 1 | G | -1 | System.Runtime.InteropServices.Marshal::StructureToPtr | 0x001d | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_HasInstantiation |
| 882 | 1 | C | -2 | System.Runtime.InteropServices.Marshalling.ComImportInteropInterfaceDetailsStrategy::.c... | 0x0016 | virtual dispatch (receiver not proven exact): System.Type::GetConstructors |
| 883 | 1 | B | -2 | System.Runtime.InteropServices.MemoryMarshal::CreateReadOnlySpan | 0x0007 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 884 | 1 | B | -2 | System.Runtime.InteropServices.NativeLibrary::LoadLibraryByName | 0x0001 | opcode: castclass: System.Reflection.RuntimeAssembly |
| 885 | 1 | B | -2 | System.Runtime.InteropServices.ReferenceTrackerHost::IReferenceTrackerHost_GetTrackerTa... | 0x0027 | value-type instance call (managed receiver address): System.Runtime.InteropServices.ComHolder::.ctor |
| 886 | 1 | A | -2 | System.Runtime.InteropServices.ReferenceTrackerHost::SetReferenceTrackerHost | 0x0001 | static field with type initializer: System.Runtime.InteropServices.ReferenceTrackerHost::s_globalHostServices |
| 887 | 1 | C2 | -2 | System.Runtime.InteropServices.TrackerObjectManager::RegisterGCCallbacks | 0x0008 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 888 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Bmi1::TrailingZeroCount | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Bmi1::TrailingZeroCount |
| 889 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Bmi1/X64::ResetLowestSetBit | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Bmi1/X64::ResetLowestSetBit |
| 890 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Bmi1/X64::TrailingZeroCount | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Bmi1/X64::TrailingZeroCount |
| 891 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Bmi2/X64::MultiplyNoFlags | 0x0003 | call (linked target or signature): System.Runtime.Intrinsics.X86.Bmi2/X64::MultiplyNoFlags |
| 892 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Lzcnt::LeadingZeroCount | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Lzcnt::LeadingZeroCount |
| 893 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Lzcnt/X64::LeadingZeroCount | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Lzcnt/X64::LeadingZeroCount |
| 894 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Popcnt::PopCount | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Popcnt::PopCount |
| 895 | 1 | A | -2 | System.Runtime.Intrinsics.X86.Popcnt/X64::PopCount | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.Popcnt/X64::PopCount |
| 896 | 1 | A | -2 | System.Runtime.Intrinsics.X86.X86Base::BitScanForward | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.X86Base::BitScanForward |
| 897 | 1 | A | -2 | System.Runtime.Intrinsics.X86.X86Base::BitScanReverse | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.X86Base::BitScanReverse |
| 898 | 1 | A | -2 | System.Runtime.Intrinsics.X86.X86Base/X64::BitScanForward | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.X86Base/X64::BitScanForward |
| 899 | 1 | A | -2 | System.Runtime.Intrinsics.X86.X86Base/X64::BitScanReverse | 0x0001 | call (linked target or signature): System.Runtime.Intrinsics.X86.X86Base/X64::BitScanReverse |
| 900 | 1 | G | -1 | System.Runtime.Serialization.SerializationInfo::.ctor | 0x001e | instance field stfld: System.Runtime.Serialization.SerializationInfo::_rootType |
| 901 | 1 | G | -1 | System.RuntimeMethodHandle::ReboxFromNullable | 0x000d | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_IsNullable |
| 902 | 1 | B | -2 | System.RuntimeType::CanValueSpecialCast | 0x0025 | ldtoken (runtime handles): TypeSpecification |
| 903 | 1 | A | -2 | System.RuntimeType::CreateInstanceDefaultCtor | 0x005c | exception filter |
| 904 | 1 | B | -2 | System.RuntimeType::CreateInstanceImpl | 0x0172 | opcode: stloc.s |
| 905 | 1 | B | -2 | System.RuntimeType::get_IsActualEnum | 0x0017 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ParentMethodTable |
| 906 | 1 | G | -1 | System.RuntimeType::get_IsActualValueType | 0x0017 | value-type instance call (managed receiver address): System.Runtime.CompilerServices.MethodTable::get_IsValueType |
| 907 | 1 | G | -1 | System.RuntimeType::GetBaseType | 0x002d | callvirt (linked target or signature): System.RuntimeType::get_IsActualInterface |
| 908 | 1 | B | -2 | System.RuntimeType::GetParentType | 0x0019 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ParentMethodTable |
| 909 | 1 | G | -1 | System.RuntimeType::GetUnderlyingCorElementType | 0x0015 | opcode: stloc.0 |
| 910 | 1 | B | -2 | System.RuntimeType::IsDelegate | 0x0017 | explicit-layout field: System.Runtime.CompilerServices.MethodTable::ParentMethodTable |
| 911 | 1 | B | -2 | System.RuntimeType::IsGenericCOMObjectImpl | 0x001d | opcode: stloc.0 |
| 912 | 1 | C2 | -2 | System.RuntimeTypeHandle::<GetModule>g__GetModuleWorker\|48_0 | 0x0004 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 913 | 1 | B | -2 | System.RuntimeTypeHandle::CreateInstanceForAnotherGenericParameter | 0x0013 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 914 | 1 | B | -2 | System.RuntimeTypeHandle::CreateInstanceForAnotherGenericParameter | 0x0035 | value-type newobj: System.Runtime.CompilerServices.QCallTypeHandle::.ctor |
| 915 | 1 | C2 | -2 | System.RuntimeTypeHandle::GetInterfaces | 0x0025 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 916 | 1 | C2 | -2 | System.RuntimeTypeHandle::GetRuntimeTypeFromHandleSlow | 0x0005 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 917 | 1 | B | -2 | System.Security.Claims.Claim::.ctor | 0x0081 | opcode: isinst: TypeSpecification |
| 918 | 1 | A | -2 | System.Security.Principal.NTAccount::Translate | 0x002e | call (linked target or signature): System.Type::op_Inequality |
| 919 | 1 | A | -2 | System.Security.Principal.SecurityIdentifier::Translate | 0x002e | call (linked target or signature): System.Type::op_Inequality |
| 920 | 1 | B | -2 | System.SpanHelpers::GetByteVector512SpanLength | 0x0004 | member of generic type: System.Runtime.Intrinsics.Vector512'1::get_Count |
| 921 | 1 | B | -2 | System.SpanHelpers::GetCharVector256SpanLength | 0x0003 | member of generic type: System.Runtime.Intrinsics.Vector256'1::get_Count |
| 922 | 1 | B | -2 | System.SpanHelpers::GetCharVector512SpanLength | 0x0003 | member of generic type: System.Runtime.Intrinsics.Vector512'1::get_Count |
| 923 | 1 | B | -2 | System.String::CopyStringContent | 0x0001 | instance field ldflda: System.String::_firstChar |
| 924 | 1 | B | -2 | System.String::CopyTo | 0x005f | instance field ldflda: System.String::_firstChar |
| 925 | 1 | B | -2 | System.String::CreateFromChar | 0x000f | instance field ldflda: System.String::_firstChar |
| 926 | 1 | B | -2 | System.String::get_Chars | 0x000f | instance field ldflda: System.String::_firstChar |
| 927 | 1 | G | -1 | System.String::get_Length | 0x0001 | instance field ldfld: System.String::_stringLength |
| 928 | 1 | B | -2 | System.String::GetHashCodeOrdinalIgnoreCase | 0x0007 | instance field ldflda: System.String::_firstChar |
| 929 | 1 | B | -2 | System.String::GetNonRandomizedHashCode | 0x0001 | instance field ldflda: System.String::_firstChar |
| 930 | 1 | B | -2 | System.String::GetNonRandomizedHashCodeOrdinalIgnoreCase | 0x0010 | instance field ldflda: System.String::_firstChar |
| 931 | 1 | B | -2 | System.String::op_Implicit | 0x0019 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 932 | 1 | B | -2 | System.String::ToCharArray | 0x0020 | instance field ldflda: System.String::_firstChar |
| 933 | 1 | A | -2 | System.Text.Ascii::NarrowUtf16ToAscii | 0x00e0 | call (linked target or signature): System.Text.Ascii::NarrowTwoUtf16CharsToAsciiAndWriteToBuffer |
| 934 | 1 | B | -2 | System.Text.Ascii::NarrowUtf16ToAscii_Intrinsified | 0x008a | member of generic type: System.Runtime.Intrinsics.Vector128'1::op_BitwiseOr |
| 935 | 1 | B | -2 | System.Text.Ascii::NarrowUtf16ToAscii_Intrinsified_256 | 0x0008 | opcode: stloc.1 |
| 936 | 1 | B | -2 | System.Text.Ascii::NarrowUtf16ToAscii_Intrinsified_512 | 0x0008 | opcode: stloc.1 |
| 937 | 1 | A | -2 | System.Text.Ascii::WidenAsciiToUtf16 | 0x00a0 | call (linked target or signature): System.Text.Ascii::WidenFourAsciiBytesToUtf16AndWriteToBuffer |
| 938 | 1 | B | -2 | System.Text.EncoderLatin1BestFitFallbackBuffer::get_ArrayCharBestFit | 0x0000 | ldtoken (runtime handles): FieldDefinition |
| 939 | 1 | B | -2 | System.Text.Encoding::GetByteCountWithFallback | 0x002d | generic method instantiation: System.Runtime.CompilerServices.Unsafe::AsPointer |
| 940 | 1 | B | -2 | System.Text.Encoding::GetBytesWithFallback | 0x0064 | generic method instantiation: System.Runtime.CompilerServices.Unsafe::AsPointer |
| 941 | 1 | B | -2 | System.Text.Encoding::GetCharCountWithFallback | 0x0002 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 942 | 1 | B | -2 | System.Text.Encoding::GetCharsWithFallback | 0x0002 | value-type newobj: System.ReadOnlySpan'1::.ctor |
| 943 | 1 | B | -2 | System.Text.Encodings.Web.AsciiByteMap::InsertAsciiChar | 0x0014 | opcode: add |
| 944 | 1 | B | -2 | System.Text.Json.BitStack::DoubleArray | 0x001a | generic method instantiation: System.Array::Resize |
| 945 | 1 | B | -2 | System.Text.Json.JsonDocument::CreateForLiteral | 0x0026 | opcode: ldloca.s |
| 946 | 1 | B | -2 | System.Text.Json.JsonHelpers::GetPropertyNameSection | 0x0016 | opcode: ldarga.s |
| 947 | 1 | B | -2 | System.Text.Json.JsonSerializer::<TryHandleReferenceFromJsonNode>g__ReadAsStringMetadat... | 0x000d | generic method instantiation: System.Text.Json.Nodes.JsonValue::TryGetValue |
| 948 | 1 | A | -2 | System.Text.Json.JsonSerializer::GetTypeInfo | 0x0017 | call (linked target or signature): System.Type::op_Equality |
| 949 | 1 | B | -2 | System.Text.Json.JsonSerializerOptions::CheckConverterNullabilityIsSameAsPropertyType | 0x0011 | call (linked target or signature): System.Text.Json.Reflection.ReflectionExtensions::IsNullableOfT |
| 950 | 1 | A | -2 | System.Text.Json.JsonSerializerOptions::GetTypeInfoForRootType | 0x0016 | call (linked target or signature): System.Type::op_Inequality |
| 951 | 1 | B | -2 | System.Text.Json.JsonWriterHelper::NeedsEscaping | 0x000b | opcode: ldarga.s |
| 952 | 1 | A | -2 | System.Text.Json.Reflection.ReflectionExtensions::GetCompatibleGenericBaseClass | 0x002a | call (linked target or signature): System.Type::op_Inequality |
| 953 | 1 | A | -2 | System.Text.Json.Reflection.ReflectionExtensions::GetDefaultValue | 0x0053 | call (linked target or signature): System.Enum::ToObject |
| 954 | 1 | A | -2 | System.Text.Json.Reflection.ReflectionExtensions::GetSortedTypeHierarchy | 0x0022 | call (linked target or signature): System.Type::op_Inequality |
| 955 | 1 | C | -2 | System.Text.Json.Reflection.ReflectionExtensions::IsImmutableDictionaryType | 0x000e | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_FullName |
| 956 | 1 | C | -2 | System.Text.Json.Reflection.ReflectionExtensions::IsImmutableEnumerableType | 0x000e | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::get_FullName |
| 957 | 1 | A | -2 | System.Text.Json.Serialization.ConfigurationList'1::get_Count | 0x0001 | instance field ldfld: System.Text.Json.Serialization.ConfigurationList'1::_list |
| 958 | 1 | C | -2 | System.Text.Json.Serialization.Converters.EnumConverterFactory::Create | 0x0029 | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 959 | 1 | C | -2 | System.Text.Json.Serialization.Converters.UnsupportedTypeConverterFactory::CreateUnsupp... | 0x0014 | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 960 | 1 | A | -2 | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::CreatePropertyInfo | 0x006b | exception filter |
| 961 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::PopulateParameterI... | 0x0058 | callvirt (linked target or signature): System.Text.Json.Serialization.Metadata.JsonParameterInfoValues::set_Name |
| 962 | 1 | B | -2 | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::PopulateProperties | 0x0020 | value-type instance call (managed receiver address): System.Text.Json.Serialization.Metadata.JsonTypeInfo/PropertyHierarchyResolutionState::... |
| 963 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::PropertyIsOverridd... | 0x000d | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 964 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.FSharpCoreReflectionProxy::.ctor | 0x000c | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetType |
| 965 | 1 | G | -1 | System.Text.Json.Serialization.Metadata.FSharpCoreReflectionProxy::DetectFSharpKind | 0x001b | opcode: stloc.1 |
| 966 | 1 | B | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::ConfigureConstructorParameters | 0x0054 | value-type instance call (managed receiver address): System.Text.Json.Serialization.Metadata.JsonTypeInfo/ParameterLookupKey::.ctor |
| 967 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::CreatePropertyUsingReflection | 0x0035 | virtual dispatch (receiver not proven exact): System.Type::MakeGenericType |
| 968 | 1 | B | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::get_Type | 0x0006 | opcode: ret |
| 969 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::MapInterfaceTypesToCallbacks | 0x0029 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 970 | 1 | B | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo::PopulateParameterInfoValues | 0x0026 | value-type instance call (managed receiver address): System.Text.Json.Serialization.Metadata.JsonTypeInfo/ParameterLookupKey::.ctor |
| 971 | 1 | A | -2 | System.Text.Json.Serialization.Metadata.JsonTypeInfo/JsonPropertyInfoList::SortProperties | 0x0001 | instance field ldfld: System.Text.Json.Serialization.ConfigurationList'1::_list |
| 972 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.ReflectionEmitMemberAccessor::CreateFieldGetter | 0x000f | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 973 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.ReflectionEmitMemberAccessor::CreateFieldSetter | 0x000f | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 974 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.ReflectionEmitMemberAccessor::CreatePropertyGetter | 0x0016 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 975 | 1 | C | -2 | System.Text.Json.Serialization.Metadata.ReflectionEmitMemberAccessor::CreatePropertySetter | 0x0016 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 976 | 1 | B | -2 | System.Text.Json.ThrowHelper::GetPrintableString | 0x0036 | value-type instance call (managed receiver address): System.Char::ToString |
| 977 | 1 | A | -2 | System.Text.Json.ThrowHelper::ThrowInvalidOperationException_CannotSerializeInvalidType | 0x0002 | call (linked target or signature): System.Type::op_Equality |
| 978 | 1 | B | -2 | System.Text.Json.ThrowHelper::ThrowInvalidOperationException_SerializationDuplicateAttr... | 0x0001 | opcode: isinst: System.Type |
| 979 | 1 | B | -2 | System.Text.Latin1Utility::GetIndexOfFirstNonLatin1Char_Sse2 | 0x0006 | opcode: sizeof: System.Runtime.Intrinsics.Vector128'1 |
| 980 | 1 | A | -2 | System.Text.Latin1Utility::NarrowUtf16ToLatin1 | 0x015b | call (linked target or signature): System.Text.Latin1Utility::NarrowTwoUtf16CharsToLatin1AndWriteToBuffer |
| 981 | 1 | B | -2 | System.Text.Latin1Utility::NarrowUtf16ToLatin1_Sse2 | 0x0000 | opcode: sizeof: System.Runtime.Intrinsics.Vector128'1 |
| 982 | 1 | B | -2 | System.Text.Latin1Utility::WidenLatin1ToUtf16_Sse2 | 0x0000 | opcode: sizeof: System.Runtime.Intrinsics.Vector128'1 |
| 983 | 1 | B | -2 | System.Text.Rune::ToString | 0x001b | opcode: ldloca.s |
| 984 | 1 | B | -2 | System.Text.StringBuilder::Append | 0x0032 | opcode: ldloca.s |
| 985 | 1 | B | -2 | System.Text.StringBuilder::Append | 0x0049 | opcode: ldelema: System.Char |
| 986 | 1 | A | -2 | System.Text.StringBuilder::Append | 0x000e | call (linked target or signature): System.Text.StringBuilder::Append |
| 987 | 1 | B | -2 | System.Text.StringBuilder::AppendSpanFormattable | 0x0000 | opcode: ldarga.s |
| 988 | 1 | B | -2 | System.Text.StringBuilder::AppendWithExpansion | 0x0042 | opcode: ldloca.s |
| 989 | 1 | B | -2 | System.Text.StringBuilder::Replace | 0x00c3 | opcode: ldloca.s |
| 990 | 1 | B | -2 | System.Text.StringBuilder::ToString | 0x005d | value-type newobj: System.Span'1::.ctor |
| 991 | 1 | B | -2 | System.Text.StringBuilder/AppendInterpolatedStringHandler::AppendFormatted | 0x010b | opcode: ldarga.s |
| 992 | 1 | B | -2 | System.Text.UTF8Encoding/UTF8EncodingSealed::GetBytesForSmallInput | 0x0033 | value-type newobj: System.Span'1::.ctor |
| 993 | 1 | B | -2 | System.Text.UTF8Encoding/UTF8EncodingSealed::GetStringForSmallInput | 0x001b | opcode: ldloc.s |
| 994 | 1 | B | -2 | System.Text.ValueStringBuilder::AppendSpanFormattable | 0x0004 | opcode: initobj: TypeSpecification |
| 995 | 1 | B | -2 | System.Threading.CancellationToken::op_Equality | 0x0003 | value-type instance call (managed receiver address): System.Threading.CancellationToken::Equals |
| 996 | 1 | B | -2 | System.Threading.CancellationToken::op_Inequality | 0x0003 | value-type instance call (managed receiver address): System.Threading.CancellationToken::Equals |
| 997 | 1 | B | -2 | System.Threading.Lock/State::TryLockAfterWaiterSpinLoop | 0x0014 | value-type instance call (managed receiver address): System.Threading.Lock/State::.ctor |
| 998 | 1 | C2 | -2 | System.Threading.Monitor::Enter_Slowpath | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 999 | 1 | C2 | -2 | System.Threading.Monitor::Exit_Slowpath | 0x0002 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 1000 | 1 | C2 | -2 | System.Threading.Monitor::Pulse | 0x000d | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 1001 | 1 | C2 | -2 | System.Threading.Monitor::PulseAll | 0x000d | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 1002 | 1 | C2 | -2 | System.Threading.Monitor::Wait | 0x0019 | generic method instantiation: System.Runtime.CompilerServices.ObjectHandleOnStack::Create |
| 1003 | 1 | A | -2 | System.Threading.PortableThreadPool::RequestWorker | 0x000b | call (linked target or signature): System.Threading.Interlocked::Increment |
| 1004 | 1 | A | -2 | System.Threading.PortableThreadPool/IOCompletionPoller::PollAndInlineCallbacks | 0x000f | call (linked target or signature): Interop/Kernel32::GetQueuedCompletionStatus |
| 1005 | 1 | B | -2 | System.Threading.Tasks.Task::FromCanceled | 0x0011 | opcode: ldloca.s |
| 1006 | 1 | G | -1 | System.Threading.Tasks.Task::FromResult | 0x0074 | opcode: conv.u |
| 1007 | 1 | C | -2 | System.Threading.Tasks.TaskScheduler::PublishUnobservedTaskException | 0x000c | virtual dispatch (receiver not proven exact): System.EventHandler'1::Invoke |
| 1008 | 1 | A | -2 | System.Threading.WindowsThreadPool::DispatchCallback | 0x0006 | static field with type initializer: System.Threading.WindowsThreadPool::s_workingThreadCounter |
| 1009 | 1 | B | -2 | System.TimeZoneInfo::GetLocalizedNameByMuiNativeResource | 0x003b | opcode: stloc.1 |
| 1010 | 1 | B | -2 | System.TimeZoneInfo::HasSameRules | 0x0045 | generic method instantiation: System.MemoryExtensions::AsSpan |
| 1011 | 1 | B | -2 | System.TimeZoneInfo/TransitionTime::op_Inequality | 0x0003 | value-type instance call (managed receiver address): System.TimeZoneInfo/TransitionTime::Equals |
| 1012 | 1 | G | -1 | System.Type::get_IsInterface | 0x000b | callvirt (linked target or signature): System.RuntimeType::get_IsActualInterface |
| 1013 | 1 | A | -2 | System.Type::GetEnumRawConstantValues | 0x0005 | call (linked target or signature): System.Type::GetEnumData |
| 1014 | 1 | C | -2 | System.Type::GetField | 0x0004 | virtual dispatch (receiver not proven exact): System.Type::GetField |
| 1015 | 1 | C | -2 | System.Type::GetNestedType | 0x0004 | virtual dispatch (receiver not proven exact): System.Type::GetNestedType |
| 1016 | 1 | B | -2 | System.Type::GetRootElementType | 0x0014 | opcode: ret |
| 1017 | 1 | C | -2 | System.Type::GetRootElementType | 0x0005 | virtual dispatch (receiver not proven exact): System.Type::GetElementType |
| 1018 | 1 | G | -1 | System.Type::GetRuntimeTypeCode | 0x0001 | opcode: stloc.0 |
| 1019 | 1 | G | -1 | System.Type::GetRuntimeTypeCode | 0x0015 | opcode: stloc.0 |
| 1020 | 1 | B | -2 | System.Type::GetType | 0x0011 | opcode: ret |
| 1021 | 1 | C | -2 | System.Type::ImplementInterface | 0x0005 | virtual dispatch (receiver not proven exact): System.Type::GetInterfaces |
| 1022 | 1 | A | -2 | System.Type::IsIntegerType | 0x000b | call (linked target or signature): System.Type::op_Equality |
| 1023 | 1 | A | -2 | System.Type::op_Inequality | 0x0002 | call (linked target or signature): System.Type::op_Equality |
| 1024 | 1 | C | -2 | System.TypeExtensions::AssemblyNamesMatch | 0x0010 | virtual dispatch (receiver not proven exact): System.Reflection.Assembly::GetName |
| 1025 | 1 | A | -2 | System.TypeExtensions::Matches | 0x00a0 | call (linked target or signature): System.TypeExtensions::Matches |
| 1026 | 1 | B | -2 | System.TypeLoadException::SetMessageField | 0x0054 | value-type newobj: System.Runtime.CompilerServices.StringHandleOnStack::.ctor |
| 1027 | 1 | B | -2 | System.Uri::get_Segments | 0x002a | opcode: ldloca.s |
| 1028 | 1 | B | -2 | System.Uri::RecreateParts | 0x0042 | value-type instance call (managed receiver address): System.Text.ValueStringBuilder::.ctor |
| 1029 | 1 | C | -2 | System.UriHelper::StripBidiControlCharacters | 0x0067 | delegate target (ldftn): System.UriHelper/<>c::<StripBidiControlCharacters>b__27_0 |
| 1030 | 1 | B | -2 | System.Value::.ctor | 0x0023 | value-type field ldflda: System.Value::_union |
| 1031 | 1 | B | -2 | System.Windows.Forms.AccessibleObjectExtensions::TryGetState | 0x0026 | opcode: ldloca.s |
| 1032 | 1 | B | -2 | System.Windows.Forms.Application/ComponentThreadContext::LocalModalMessageLoop | 0x0023 | opcode: ldloca.s |
| 1033 | 1 | C | -2 | System.Windows.Forms.Binding::FormatObject | 0x00cb | virtual dispatch (receiver not proven exact): System.Type::IsSubclassOf |
| 1034 | 1 | B | -2 | System.Windows.Forms.Binding::GetPropValue | 0x0019 | opcode: unbox.any: System.Nullable'1 |
| 1035 | 1 | C | -2 | System.Windows.Forms.Binding::ParseObject | 0x00c4 | virtual dispatch (receiver not proven exact): System.Type::IsSubclassOf |
| 1036 | 1 | B | -2 | System.Windows.Forms.Binding::SetPropValue | 0x000a | instance field ldflda: System.Windows.Forms.Binding::_state |
| 1037 | 1 | C | -2 | System.Windows.Forms.Binding/BindToObject::get_BindToType | 0x0038 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 1038 | 1 | B | -2 | System.Windows.Forms.ButtonInternal.ButtonBaseAdapter/LayoutOptions::LayoutTextAndImage | 0x00c6 | value-type instance call (managed receiver address): System.Drawing.Size::.ctor |
| 1039 | 1 | B | -2 | System.Windows.Forms.Control::AreCommonNavigationalKeysDown | 0x0020 | opcode: ldloc.1 |
| 1040 | 1 | B | -2 | System.Windows.Forms.Control::PaintTransparentBackground | 0x00a7 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1041 | 1 | B | -2 | System.Windows.Forms.ControlPaint::DrawBackgroundImage | 0x011e | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1042 | 1 | B | -2 | System.Windows.Forms.ControlPaint::DrawBorderSimple | 0x0039 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1043 | 1 | B | -2 | System.Windows.Forms.CurrencyManager::ChangeRecordState | 0x0058 | instance field ldflda: System.Windows.Forms.CurrencyManager::_state |
| 1044 | 1 | B | -2 | System.Windows.Forms.CurrencyManager::CurrencyManager_PullData | 0x0003 | instance field ldflda: System.Windows.Forms.CurrencyManager::_state |
| 1045 | 1 | B | -2 | System.Windows.Forms.CurrencyManager::UpdateIsBinding | 0x0053 | instance field ldflda: System.Windows.Forms.CurrencyManager::_state |
| 1046 | 1 | B | -2 | System.Windows.Forms.Form::ApplyAutoScaling | 0x0041 | value-type instance call (managed receiver address): System.Drawing.Size::.ctor |
| 1047 | 1 | G | -1 | System.Windows.Forms.Form::CheckCloseDialog | 0x0067 | virtual dispatch (receiver not proven exact): System.Windows.Forms.Form::OnClosed |
| 1048 | 1 | C | -2 | System.Windows.Forms.Form::FindClosestStockType | 0x001e | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 1049 | 1 | G | -1 | System.Windows.Forms.Form::SetFormCornerPreferenceInternal | 0x003f | opcode: conv.u |
| 1050 | 1 | B | -2 | System.Windows.Forms.ImeModeConversion::get_ImeModeConversionBits | 0x0022 | value-type instance call (managed receiver address): System.Windows.Forms.ImeModeConversion::set_SetBits |
| 1051 | 1 | C | -2 | System.Windows.Forms.ListBindingHelper::GetTypedIndexer | 0x0042 | virtual dispatch (receiver not proven exact): System.Reflection.MemberInfo::get_Name |
| 1052 | 1 | C | -2 | System.Windows.Forms.ListBindingHelper::IsListBasedType | 0x000b | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 1053 | 1 | B | -2 | System.Windows.Forms.ListBox::NativeGetItemText | 0x0054 | opcode: stloc.s |
| 1054 | 1 | B | -2 | System.Windows.Forms.MdiClient::SetWindowRgn | 0x003d | value-type instance call (managed receiver address): Windows.Win32.Graphics.Gdi.RegionScope::.ctor |
| 1055 | 1 | B | -2 | System.Windows.Forms.PropertyStore::TryGetValue | 0x0049 | opcode: box: TypeSpecification |
| 1056 | 1 | C | -2 | System.Windows.Forms.RelatedCurrencyManager::Bind | 0x0043 | virtual dispatch (receiver not proven exact): System.Type::IsAssignableFrom |
| 1057 | 1 | B | -2 | System.Windows.Forms.TextBoxBase::ScrollToCaret | 0x0085 | opcode: ldloca.s |
| 1058 | 1 | B | -2 | System.Windows.Forms.ToolStrip::GetNextItemVertical | 0x00ae | value-type instance call (managed receiver address): System.Drawing.Point::.ctor |
| 1059 | 1 | B | -2 | System.Windows.Forms.ToolStrip::PaintInsertionMark | 0x00cf | generic method instantiation: <PrivateImplementationDetails>::InlineArrayAsReadOnlySpan |
| 1060 | 1 | B | -2 | System.Windows.Forms.ToolStripDropDownItem::get_DropDownDirection | 0x0071 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1061 | 1 | B | -2 | System.Windows.Forms.ToolStripDropDownMenu::CalculateInternalLayoutMetrics | 0x02a6 | value-type instance call (managed receiver address): System.Drawing.Size::.ctor |
| 1062 | 1 | B | -2 | System.Windows.Forms.ToolStripHighContrastRenderer::RenderItemImageOfLowColorDepth | 0x00a8 | opcode: stloc.s |
| 1063 | 1 | B | -2 | System.Windows.Forms.ToolStripHighContrastRenderer::RenderItemInternalFilled | 0x0019 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1064 | 1 | B | -2 | System.Windows.Forms.ToolStripHighContrastRenderer::RenderToolStripBackgroundInternal | 0x0012 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1065 | 1 | B | -2 | System.Windows.Forms.ToolStripProfessionalLowResolutionRenderer::RenderToolStripBorderI... | 0x0012 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1066 | 1 | B | -2 | System.Windows.Forms.ToolStripProfessionalRenderer::RenderOverflowBackground | 0x0036 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1067 | 1 | B | -2 | System.Windows.Forms.ToolStripProfessionalRenderer::RenderToolStripBackgroundInternal | 0x0029 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1068 | 1 | B | -2 | System.Windows.Forms.ToolStripProfessionalRenderer::RenderToolStripCurve | 0x0012 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1069 | 1 | B | -2 | System.Windows.Forms.ToolStripProfessionalRenderer::RenderToolStripDropDownBackground | 0x0012 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1070 | 1 | B | -2 | System.Windows.Forms.ToolStripProfessionalRenderer::RenderToolStripDropDownBorder | 0x0026 | value-type instance call (managed receiver address): System.Drawing.Rectangle::.ctor |
| 1071 | 1 | B | -2 | Windows.Win32.Graphics.Gdi.DeviceContextHdcScope::.ctor | 0x000a | value-type instance call (managed receiver address): Windows.Win32.Graphics.Gdi.DeviceContextHdcScope::.ctor |
| 1072 | 1 | B | -2 | Windows.Win32.Graphics.Gdi.SelectObjectScope::Dispose | 0x0001 | value-type field ldflda: Windows.Win32.Graphics.Gdi.SelectObjectScope::_hdc |
| 1073 | 1 | B | -2 | Windows.Win32.PInvoke::UiaRaiseNotificationEvent | 0x0023 | opcode: ldloca.s |
| 1074 | 1 | B | -2 | Windows.Win32.PInvokeCore::GetClientRect | 0x0001 | opcode: stloc.1 |
| 1075 | 1 | B | -2 | Windows.Win32.PInvokeCore::GetWindowText | 0x0059 | opcode: stloc.s |
| 1076 | 1 | B | -2 | Windows.Win32.PInvokeCore::MapWindowPoints | 0x0001 | opcode: stloc.1 |
| 1077 | 1 | B | -2 | Windows.Win32.PInvokeCore::MapWindowPoints | 0x0001 | opcode: stloc.1 |
| 1078 | 1 | C2 | -2 | Windows.Win32.System.Variant.VARIANT::get_vt | 0x0006 | explicit-layout field: Windows.Win32.System.Variant.VARIANT/_Anonymous_e__Union::Anonymous |
