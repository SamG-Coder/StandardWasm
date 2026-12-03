| # | Methods | Owner | Status | Cause | Examples |
| ---: | ---: | --- | ---: | --- | --- |
| 1 | 3498 | ? | -2 | method-level: no distinguishing signature or local type | Microsoft.Win32.SafeHandles.SafeHandleMinusOneIsInvalid::get_IsInvalid; Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid::get_IsInvalid |
| 2 | 990 | B | -2 | method-level: member of generic type: feature: member of generic type | <>f__AnonymousType0'2::get_This; <>f__AnonymousType0'2::get_flags |
| 3 | 577 | A | -2 | static constructor body/header | Microsoft.Win32.SafeHandles.SafeFileHandle/OverlappedValueTaskSource::.cctor; Microsoft.Win32.SafeHandles.SafeFileHandle/OverlappedValueTaskSource/<>c::.cctor |
| 4 | 488 | A | -2 | method-level: generic method definition: feature: generic method definition | Interop::CallStringMethod; System.Array::AsReadOnly |
| 5 | 139 | C2 | -2 | P/Invoke target | WinFormsReference.Program::Main; WinFormsReference.ReferenceForm::.ctor |
| 6 | 120 | B | -2 | method-level: managed byref: System.Windows.Forms.Message& | System.Windows.Forms.Control::DefWndProc; System.Windows.Forms.Control::MarshalStringToMessage |
| 7 | 66 | B | -2 | method-level: managed byref: System.Text.Json.Utf8JsonReader& | System.Text.Json.JsonHelpers::TryAdvanceWithOptionalReadAhead; System.Text.Json.JsonHelpers::TryAdvanceWithReadAhead |
| 8 | 62 | A | -2 | runtime internal call | Microsoft.Win32.SafeHandles.SafeFileHandle::GetOverlappedValueTaskSource; System.Buffer::BlockCopy |
| 9 | 50 | B | -2 | method-level: managed byref: Char& | Interop/Kernel32::ExpandEnvironmentStrings; Interop/Kernel32::GetFullPathNameW |
| 10 | 47 | B | -2 | method-level: pinned local: Int32& pinned | Interop/Globalization::GetJapaneseEraStartDate; Interop/Globalization::GetLocaleInfoInt |
| 11 | 43 | B | -2 | method-level: managed byref: UInt32& | Interop/Kernel32::GetQueuedCompletionStatus; Interop/Kernel32::DeviceIoControl |
| 12 | 40 | A | -2 | method-level: declaring reference type: declaring System.DateTimeParse | System.DateTimeParse::ParseFraction; System.DateTimeParse::ParseTimeZone |
| 13 | 29 | B | -2 | method-level: pinned local: Byte[] pinned | System.Text.ASCIIEncoding::GetBytes; System.Text.ASCIIEncoding::GetCharCount |
| 14 | 25 | B | -2 | method-level: managed byref: IntPtr& | Interop/Globalization::GetSortHandle; Interop/Ole32::CoGetContextToken |
| 15 | 23 | A | -2 | method-level: declaring reference type: declaring System.Net.NetworkStreamWrapper | System.Net.NetworkStreamWrapper::.ctor; System.Net.NetworkStreamWrapper::get_UsingSecureStream |
| 16 | 20 | B | -2 | method-level: managed byref: UInt64& | Interop/Kernel32::QueryUnbiasedInterruptTime; System.Math::BigMul |
| 17 | 20 | B | -2 | method-level: Span<T> / ReadOnlySpan<T>: System.ReadOnlySpan'1<Char>& | System.TimeZoneInfo::get_Invariant; System.TimeZoneInfo::get_Local |
| 18 | 19 | B | -2 | method-level: managed byref: Int64& | Interop/Kernel32::GetProcessTimes; Interop/Kernel32::GetSystemTimes |
| 19 | 18 | B | -2 | method-level: managed byref: Object& | System.ComAwareWeakReference::ObjectToComWeakRef; System.ComAwareWeakReference::ComWrappersObjectToComWeakRef |
| 20 | 18 | B | -2 | method-level: managed byref: String& | System.TimeZoneInfo::TryConvertIanaIdToWindowsId; System.TimeZoneInfo::TryConvertIanaIdToWindowsId |
| 21 | 18 | B | -2 | method-level: managed byref: System.Text.ValueStringBuilder& | System.Globalization.CalendarData::NormalizeDayOfWeek; System.Reflection.AssemblyNameFormatter::AppendQuoted |
| 22 | 17 | A | -2 | method-level: declaring reference type: declaring System.Collections.ArrayList/IListWrapper | System.Collections.ArrayList/IListWrapper::set_Capacity; System.Collections.ArrayList/IListWrapper::get_Count |
| 23 | 17 | A | -2 | method-level: declaring reference type: declaring System.Net.FtpDataStream | System.Net.FtpDataStream::Dispose; System.Net.FtpDataStream::CheckError |
| 24 | 16 | B | -2 | method-level: Span<T> (signature): feature: Span<T> (signature) | System.Exception::<ToString>g__Write\|58_0; System.String::TryGetSpan |
| 25 | 16 | A | -2 | method-level: declaring reference type: declaring System.IO.Strategies.DerivedFileStreamStrategy | System.IO.Strategies.DerivedFileStreamStrategy::get_CanRead; System.IO.Strategies.DerivedFileStreamStrategy::get_CanWrite |
| 26 | 16 | A | -2 | method-level: primitive Void modreq(System.Runtime.CompilerServices.IsExternalInit): Void modreq(System.Runtime.CompilerServices.IsExternalInit) | System.IO.Strategies.FileStreamStrategy::set_IsDerived; System.Runtime.InteropServices.Marshalling.ComObject::set_UniqueInstance |
| 27 | 16 | A | -2 | method-level: primitive Interop/Winsock/WSAData: Interop/Winsock/WSAData | Interop/Winsock::EnsureInitialized; Interop/Winsock::<EnsureInitialized>g__Initialize\|57_0 |
| 28 | 13 | B | -2 | method-level: managed byref: System.Number/BigInteger& | System.Number/BigInteger::Add; System.Number/BigInteger::Compare |
| 29 | 12 | A | -2 | method-level: declaring reference type: declaring System.Security.Cryptography.X509Certificates.CertificatePal | System.Security.Cryptography.X509Certificates.CertificatePal::FromHandle; System.Security.Cryptography.X509Certificates.CertificatePal::get_Issuer |
| 30 | 10 | A | -2 | method-level: reference type: Microsoft.Win32.SafeHandles.SafeCertStoreHandle | System.Net.Security.CertificateHelper::GetEligibleClientCertificate; System.Net.Http.HttpClientHandler::set_ClientCertificateOptions |
| 31 | 9 | B | -2 | method-level: reference type: System.Reflection.RuntimeAssembly | System.RuntimeTypeHandle::RegisterCollectibleTypeDependency; System.Runtime.Loader.AssemblyLoadContext::GetRuntimeAssembly |
| 32 | 9 | B | -2 | method-level: managed byref: System.Number/NumberBuffer& | System.Number::DecimalToNumber; System.Number::Int32ToNumber |
| 33 | 9 | A | -2 | method-level: declaring reference type: declaring System.Collections.Specialized.ListDictionary | System.Collections.Specialized.ListDictionary::get_Item; System.Collections.Specialized.ListDictionary::set_Item |
| 34 | 9 | A | -2 | method-level: reference type: System.Security.Cryptography.AsnEncodedData | System.Security.Cryptography.AsnEncodedData::CopyFrom; System.Security.Cryptography.X509Certificates.X509AuthorityInformationAccessExtension::... |
| 35 | 9 | A | -2 | method-level: reference type: System.Net.FtpControlStream | System.Net.FtpWebRequest::SubmitRequest; System.Net.FtpWebRequest::CreateConnection |
| 36 | 8 | B | -2 | method-level: managed byref: System.Guid& | Interop/Advapi32::EventActivityIdControl; System.Guid::TryParse |
| 37 | 8 | B | -2 | method-level: managed byref: System.Decimal& | System.Decimal::Truncate; System.Decimal::AsMutable |
| 38 | 8 | A | -2 | method-level: declaring reference type: declaring System.Globalization.Ordinal | System.Globalization.Ordinal::EqualsStringIgnoreCaseUtf8; System.Globalization.Ordinal::EqualsIgnoreCaseUtf8_Vector128 |
| 39 | 8 | B | -2 | method-level: declaring reference type: declaring System.Reflection.MdFieldInfo | System.Reflection.MdFieldInfo::CacheEquals; System.Reflection.MdFieldInfo::get_MetadataToken |
| 40 | 8 | B | -2 | method-level: managed byref: System.Collections.Generic.Dictionary'2<System.Windows.Forms.ProfessionalColorTable/Kno... | System.Windows.Forms.ProfessionalColorTable::get_ColorTable; System.Windows.Forms.ProfessionalColorTable::InitCommonColors |
| 41 | 8 | A | -2 | method-level: declaring reference type: declaring Microsoft.Win32.SafeHandles.SafeCertContextHandle | Microsoft.Win32.SafeHandles.SafeCertContextHandle::.ctor; Microsoft.Win32.SafeHandles.SafeCertContextHandle::ReleaseHandle |
| 42 | 7 | B | -2 | method-level: managed byref: Interop/Kernel32/TIME_ZONE_INFORMATION& | Interop/Kernel32::GetTimeZoneInformation; System.TimeZoneInfo::.ctor |
| 43 | 7 | B | -2 | method-level: Span<T> / ReadOnlySpan<T>: System.ReadOnlySpan'1<System.Reflection.ParameterInfo> | System.Delegate::GetMethodImpl; System.Reflection.MethodBase::GetParameterTypes |
| 44 | 7 | A | -2 | method-level: reference type: System.Text.Decoder | System.Text.ASCIIEncoding::GetDecoder; System.Text.Encoding::GetDecoder |
| 45 | 7 | A | -2 | method-level: declaring reference type: declaring System.Runtime.CompilerServices.CastHelpers | System.Runtime.CompilerServices.CastHelpers::Box_Nullable; System.Runtime.CompilerServices.CastHelpers::Box |
| 46 | 7 | A | -2 | method-level: declaring reference type: declaring System.ComponentModel.TypeDescriptor/MergedTypeDescriptor | System.ComponentModel.TypeDescriptor/MergedTypeDescriptor::System.ComponentModel.ICusto...; System.ComponentModel.TypeDescriptor/MergedTypeDescriptor::System.ComponentModel.ICusto... |
| 47 | 7 | A | -2 | method-level: value type: System.Diagnostics.Tracing.EventSource/EventData | System.Net.NetEventSource::Associate; System.Net.NetEventSource::WriteEvent |
| 48 | 7 | A | -2 | method-level: reference type: System.Net.ResponseDescription | System.Net.CommandStream::PostSendCommandProcessing; System.Net.CommandStream::PipelineCallback |
| 49 | 6 | B | -2 | method-level: managed byref: System.Diagnostics.Tracing.EventDescriptor& | Interop/Advapi32::EventWriteTransfer; Interop/Advapi32::EventWriteTransfer_PInvoke |
| 50 | 6 | B | -2 | method-level: managed byref: System.Globalization.TimeSpanParse/TimeSpanResult& | System.Globalization.TimeSpanParse::ProcessTerminalState; System.Globalization.TimeSpanParse::ProcessTerminal_DHMSF |
| 51 | 6 | B | -2 | method-level: pinned local: Char[] pinned | System.Text.ASCIIEncoding::GetByteCount; System.Text.Latin1Encoding::GetByteCount |
| 52 | 6 | B | -2 | method-level: declaring reference type: declaring System.Reflection.Emit.RuntimeAssemblyBuilder | System.Reflection.Emit.RuntimeAssemblyBuilder::GetCustomAttributes; System.Reflection.Emit.RuntimeAssemblyBuilder::GetName |
| 53 | 6 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Collections.Generic.KeyValuePair'2<Stri... | System.Diagnostics.Tracing.CounterPayload::GetEnumerator; System.Diagnostics.Tracing.CounterPayload/<get_ForEnumeration>d__51::System.Collections... |
| 54 | 6 | A | -2 | method-level: declaring reference type: declaring System.ComponentModel.ExtendedPropertyDescriptor | System.ComponentModel.ExtendedPropertyDescriptor::get_ComponentType; System.ComponentModel.ExtendedPropertyDescriptor::get_IsReadOnly |
| 55 | 5 | B | -2 | method-level: managed byref: System.DateTime& | System.DateTime::TryCreate; System.Globalization.Calendar::TryToDateTime |
| 56 | 5 | B | -2 | method-level: managed byref: System.Text.Json.ReadStack& | System.Text.Json.ThrowHelper::ReThrowWithPath; System.Text.Json.ThrowHelper::ThrowJsonException_MetadataPreservedArrayValuesNotFound |
| 57 | 5 | B | -2 | method-level: managed byref: System.Net.Sockets.SocketError& | System.Net.Sockets.Socket::UpdateReceiveSocketErrorForDisposed; System.Net.Sockets.Socket::UpdateSendSocketErrorForDisposed |
| 58 | 4 | A | -2 | method-level: declaring reference type: declaring System.ValueType | System.ValueType::Equals; System.ValueType::CanCompareBitsOrUseFastGetHashCode |
| 59 | 4 | A | -2 | method-level: value type: System.HashCode | System.ValueType::GetHashCode; System.Windows.Forms.Layout.ArrangedElementCollection::GetHashCode |
| 60 | 4 | B | -2 | method-level: managed byref: Double& | System.Double::TryParse; System.Threading.Interlocked::Exchange |
| 61 | 4 | B | -2 | method-level: managed byref: System.Exception& | System.TimeZoneInfo::TryGetTimeZone; System.TimeZoneInfo::TryGetTimeZoneUsingId |
| 62 | 4 | A | -2 | method-level: declaring value type: declaring System.Threading.PortableThreadPool/HillClimbing/Complex | System.Threading.PortableThreadPool/HillClimbing/Complex::op_Multiply; System.Threading.PortableThreadPool/HillClimbing/Complex::op_Division |
| 63 | 4 | A | -2 | method-level: value type: System.MdUtf8String | System.Reflection.MdFieldInfo::get_Name; System.Reflection.RuntimeEventInfo::get_Name |
| 64 | 4 | B | -2 | method-level: managed byref: System.Reflection.CustomAttributeEncodedArgument/CustomAttributeDataParser& | System.Reflection.CustomAttributeEncodedArgument::ParseCtorArgs; System.Reflection.CustomAttributeEncodedArgument::ParseNamedArgs |
| 65 | 4 | B | -2 | method-level: managed byref: System.RuntimeType/ListBuilder'1<System.Attribute>& | System.Reflection.PseudoCustomAttribute::GetCustomAttributes; System.Reflection.PseudoCustomAttribute::GetCustomAttributes |
| 66 | 4 | B | -2 | method-level: managed byref: System.Reflection.MethodBase/InvokerStrategy& | System.Reflection.MethodInvokerCommon::Initialize; System.Reflection.MethodInvokerCommon::DetermineStrategy_ObjSpanArgs |
| 67 | 4 | B | -2 | method-level: managed byref: Byte[]& | System.Reflection.AssemblyNameParser::TryParsePKT; System.Diagnostics.Tracing.EtwEventProvider::TryReadRegistryFilterData |
| 68 | 4 | A | -2 | method-level: declaring value type: declaring System.Diagnostics.Tracing.EventSource/EventSourcePrimitive | System.Diagnostics.Tracing.EventSource/EventSourcePrimitive::op_Implicit; System.Diagnostics.Tracing.EventSource/EventSourcePrimitive::op_Implicit |
| 69 | 4 | C2 | -2 | method-level: value type: Windows.Win32.System.Variant.VARIANT | System.Windows.Forms.Button::OnClick; System.Windows.Forms.ButtonBase::OnTextChanged |
| 70 | 4 | B | -2 | method-level: generic value-type instantiation: System.BufferScope'1<Byte> | System.Windows.Forms.ScaleHelper::ScaleSmallIconToDpi; System.Drawing.Icon::.ctor |
| 71 | 4 | A | -2 | method-level: array type: System.ComponentModel.IExtenderProvider[] | System.ComponentModel.DelegatingTypeDescriptionProvider::GetExtenderProviders; System.ComponentModel.ReflectTypeDescriptionProvider::GetExtenderProviders |
| 72 | 4 | B | -2 | method-level: managed byref: System.Drawing.Interop.LOGFONT& | System.Drawing.Font::ToLogFont; System.Drawing.Font::FromLogFont |
| 73 | 4 | A | -2 | method-level: value type: System.Collections.Specialized.BitVector32/Section | System.Collections.Specialized.BitVector32::CreateSection; System.Collections.Specialized.BitVector32::CreateSection |
| 74 | 4 | B | -2 | method-level: managed byref: System.UriFormatException& | System.UriParser::InitializeAndValidate; System.UriParser::Resolve |
| 75 | 4 | A | -2 | method-level: reference type: Microsoft.Win32.SafeHandles.SafeCertContextHandle | Interop/Crypt32::CertDuplicateCertificateContext; Interop/Crypt32::CertGetNameString |
| 76 | 4 | A | -2 | method-level: interface type: System.Net.ICredentials | System.Net.FileWebRequest::get_Credentials; System.Net.HttpWebRequest::get_Credentials |
| 77 | 4 | A | -2 | method-level: reference type: System.Text.Json.Serialization.ReferenceResolver | System.Text.Json.Serialization.IgnoreReferenceHandler::CreateResolver; System.Text.Json.Serialization.PreserveReferenceHandler::CreateResolver |
| 78 | 3 | B | -2 | method-level: managed byref: Interop/Kernel32/WIN32_FILE_ATTRIBUTE_DATA& | Interop/Kernel32::GetFileAttributesExPrivate; Interop/Kernel32::GetFileAttributesEx |
| 79 | 3 | A | -2 | method-level: declaring reference type: declaring Interop/NtDll | Interop/NtDll::NtQueryInformationFile; Interop/NtDll::RtlGetVersion |
| 80 | 3 | B | -2 | method-level: managed byref: Single& | System.Single::TryParse; System.Drawing.Imaging.ColorMatrix::GetPinnableReference |
| 81 | 3 | B | -2 | method-level: managed byref: Interop/Kernel32/REG_TZI_FORMAT& | System.TimeZoneInfo::TransitionTimeFromTimeZoneInformation; System.TimeZoneInfo::TryCreateAdjustmentRules |
| 82 | 3 | B | -2 | method-level: managed byref: System.Resources.ResourceTypeCode& | System.Resources.ResourceReader::LoadObject; System.Resources.ResourceReader::LoadObjectV2 |
| 83 | 3 | B | -2 | method-level: managed byref: UIntPtr& | System.Threading.Overlapped::GCHandleCountRef; System.Threading.Volatile::Read |
| 84 | 3 | B | -2 | method-level: managed byref: System.Text.StringBuilder& | System.Text.StringBuilder::MakeRoom; System.Text.StringBuilder::Remove |
| 85 | 3 | B | -2 | method-level: reference type: System.Reflection.MethodBody | System.Reflection.MethodBase::GetMethodBody; System.Reflection.RuntimeConstructorInfo::GetMethodBody |
| 86 | 3 | B | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IList'1<System.Reflection.CustomAttributeTypedArgument> | System.Reflection.RuntimeCustomAttributeData::get_ConstructorArguments; System.Reflection.CustomAttributeData::ToString |
| 87 | 3 | B | -2 | method-level: reference type: System.Reflection.Emit.LocalBuilder | System.Reflection.Emit.DynamicILGenerator::DeclareLocal; System.Reflection.Emit.ILGenerator::DeclareLocal |
| 88 | 3 | A | -2 | method-level: value type: System.Diagnostics.Tracing.EventSourceOptions | System.Diagnostics.Tracing.EventCounter::WritePayload; System.Diagnostics.Tracing.IncrementingPollingCounter::WritePayload |
| 89 | 3 | A | -2 | method-level: unmanaged pointer: System.Diagnostics.Tracing.EventProvider/EventData* | System.Diagnostics.Tracing.EventPipeEventProvider::EventWriteTransfer; System.Diagnostics.Tracing.EtwEventProvider::EventWriteTransfer |
| 90 | 3 | A | -2 | method-level: declaring reference type: declaring System.Collections.Generic.NonRandomizedStringEqualityComparer/OrdinalIgnoreC... | System.Collections.Generic.NonRandomizedStringEqualityComparer/OrdinalIgnoreCaseCompare...; System.Collections.Generic.NonRandomizedStringEqualityComparer/OrdinalIgnoreCaseCompare... |
| 91 | 3 | A | -2 | method-level: value type: Windows.Win32.Graphics.Gdi.HBRUSH | System.Windows.Forms.Control::Dispose; System.Windows.Forms.Control::OnBackColorChanged |
| 92 | 3 | A | -2 | method-level: value type: System.Windows.Forms.Message | System.Windows.Forms.Control::OnPrint; System.Windows.Forms.Application/ThreadContext::ProcessFilters |
| 93 | 3 | A | -2 | method-level: enum: System.Windows.Forms.SelectionMode | System.Windows.Forms.ListBox::get_CreateParams; System.Windows.Forms.ListBox::get_SelectedIndex |
| 94 | 3 | A | -2 | method-level: value type: System.Windows.Forms.ScreenDcCache/ScreenDcScope | System.Windows.Forms.GdiCache::GetScreenHdc; System.Windows.Forms.GdiCache::GetScreenDCGraphics |
| 95 | 3 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.ToolStripPanelRow/ToolStripPanelRowControlCollection/Too... | System.Windows.Forms.ToolStripPanelRow/ToolStripPanelRowControlCollection/ToolStripPane...; System.Windows.Forms.ToolStripPanelRow/ToolStripPanelRowControlCollection/ToolStripPane... |
| 96 | 3 | B | -2 | method-level: managed byref: Windows.Win32.UI.WindowsAndMessaging.NONCLIENTMETRICSW& | Windows.Win32.PInvokeCore::SystemParametersInfo; Windows.Win32.PInvokeCore::TrySystemParametersInfoForDpi |
| 97 | 3 | A | -2 | method-level: declaring reference type: declaring System.ComponentModel.TypeConverter/StandardValuesCollection | System.ComponentModel.TypeConverter/StandardValuesCollection::get_Count; System.ComponentModel.TypeConverter/StandardValuesCollection::CopyTo |
| 98 | 3 | A | -2 | method-level: interface type: System.ComponentModel.Design.IComponentChangeService | System.ComponentModel.ReflectEventDescriptor::AddEventHandler; System.ComponentModel.ReflectEventDescriptor::RemoveEventHandler |
| 99 | 3 | A | -2 | method-level: value type: System.ComponentModel.TypeDescriptor/DefaultTypeDescriptor | System.ComponentModel.TypeDescriptor::GetDescriptor; System.ComponentModel.TypeDescriptor::GetDescriptorFromRegisteredType |
| 100 | 3 | A | -2 | method-level: value type: System.Numerics.Vector2 | System.Drawing.Graphics::GetContextInfo; System.Drawing.Graphics::GetContextInfo |
| 101 | 3 | B | -2 | method-level: managed byref: Interop/User32/MSG& | Interop/User32::DispatchMessageW; Interop/User32::GetMessageW |
| 102 | 3 | A | -2 | method-level: reference type: System.Net.Sockets.NetworkStream | System.Net.NetEventSource::SslStreamCtor; System.Net.CommandStream::.ctor |
| 103 | 3 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Diagnostics.Metrics.Measurement'1<Int64>> | System.Diagnostics.Metrics.RuntimeMetrics/<GetGarbageCollectionCounts>d__8::System.Coll...; System.Diagnostics.Metrics.RuntimeMetrics/<GetHeapFragmentation>d__11::System.Collectio... |
| 104 | 3 | A | -2 | method-level: reference type: System.Net.TimerThread/Timer | System.Net.FtpWebRequest::TimedSubmitRequestHelper; System.Net.TimerThread/TimerQueue::CreateTimer |
| 105 | 3 | A | -2 | method-level: reference type: System.Net.CommandStream | System.Net.CommandStream::Abort; System.Net.CommandStream::ContinueCommandPipeline |
| 106 | 3 | A | -2 | method-level: array type: System.Net.CommandStream/PipelineEntry[] | System.Net.CommandStream::SubmitRequest; System.Net.CommandStream::BuildCommandsList |
| 107 | 3 | A | -2 | method-level: reference type: System.Net.FtpWebRequest | System.Net.FtpControlStream::QueueOrCreateFtpDataStream; System.Net.FtpControlStream::BuildCommandsList |
| 108 | 3 | B | -2 | method-level: managed byref: System.DateTimeOffset& | System.Text.Json.JsonHelpers::TryCreateDateTimeOffset; System.Text.Json.JsonHelpers::TryCreateDateTimeOffsetInterpretingDataAsLocalTime |
| 109 | 3 | B | -2 | method-level: managed byref: System.Text.Json.Serialization.Metadata.JsonTypeInfo& | System.Text.Json.JsonSerializerOptions::TryGetTypeInfoCached; System.Text.Json.JsonSerializerOptions/CachingContext::TryGetTypeInfo |
| 110 | 3 | B | -2 | method-level: managed byref: System.Text.Json.Serialization.Metadata.JsonTypeInfo/PropertyHierarchyResolutionState& | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::AddMembersDeclared...; System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::AddMember |
| 111 | 3 | B | -2 | method-level: generic value-type instantiation: System.Collections.Generic.List'1/Enumerator<System.Text.Json.Serialization.Metadata.IJ... | System.Text.Json.Serialization.Metadata.JsonTypeInfoResolverChain::GetTypeInfo; System.Text.Json.Serialization.Metadata.JsonTypeInfoResolverChain::System.Text.Json.Ser... |
| 112 | 3 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Security.Principal.IdentityReference> | System.Security.Principal.IdentityReferenceCollection::GetEnumerator; System.Security.Principal.NTAccount::TranslateToSids |
| 113 | 3 | B | -2 | method-level: managed byref: Interop/IpHlpApi/IpAdapterAddresses& | System.Net.NetworkInformation.SystemIPInterfaceProperties::.ctor; System.Net.NetworkInformation.SystemIPv4InterfaceProperties::.ctor |
| 114 | 2 | B | -2 | method-level: managed byref: Interop/Kernel32/WIN32_FIND_DATA& | Interop/Kernel32::FindFirstFileExPrivate; Interop/Kernel32::FindFirstFile |
| 115 | 2 | B | -2 | method-level: managed byref: System.Decimal/DecCalc& | System.Decimal/DecCalc::UInt64x64To128; System.Decimal/DecCalc::DecDivMod1E9 |
| 116 | 2 | B | -2 | method-level: Span<T> / ReadOnlySpan<T>: System.ReadOnlySpan'1<Double> | System.Decimal/DecCalc::VarDecFromR4; System.Decimal/DecCalc::VarDecFromR8 |
| 117 | 2 | A | -2 | method-level: reference type: System.Enum | System.Enum::HasFlag; System.Reflection.CustomAttributeTypedArgument::CanonicalizeValue |
| 118 | 2 | A | -2 | method-level: primitive Char& modreq(System.Runtime.InteropServices.InAttribute): Char& modreq(System.Runtime.InteropServices.InAttribute) | System.String::GetPinnableReference; System.Runtime.InteropServices.Marshalling.Utf16StringMarshaller::GetPinnableReference |
| 119 | 2 | B | -2 | method-level: managed byref: String[]& | System.Type::GetEnumData; System.Globalization.CalendarData::InsertOrSwapOverride |
| 120 | 2 | A | -2 | method-level: value type: System.UInt128 | System.Number::Int128DivMod1E19; System.ComponentModel.UInt128Converter::ToString |
| 121 | 2 | A | -2 | method-level: declaring reference type: declaring System.Number/Grisu3 | System.Number/Grisu3::BiggestPowerTen; System.Number/Grisu3::GetCachedPowerForBinaryExponentRange |
| 122 | 2 | A | -2 | method-level: reference type: System.Resources.ResourceFallbackManager | System.Resources.ResourceFallbackManager/<GetEnumerator>d__5::MoveNext; System.Resources.ResourceManager::InternalGetResourceSet |
| 123 | 2 | B | -2 | method-level: managed byref: System.Resources.ResourceSet& | System.Resources.ResourceManager::AddResourceSet; System.ComponentModel.ComponentResourceManager::FillResources |
| 124 | 2 | A | -2 | method-level: reference type: System.Globalization.TextInfo | System.Globalization.CultureInfo::get_TextInfo; System.Globalization.TextInfo::Equals |
| 125 | 2 | A | -2 | method-level: enum: System.Buffers.OperationStatus | System.Globalization.Ordinal::EqualsStringIgnoreCaseNonAsciiUtf8; System.Globalization.Ordinal::StartsWithStringIgnoreCaseNonAsciiUtf8 |
| 126 | 2 | A | -2 | method-level: value type: System.Threading.PortableThreadPool/IOCompletionPoller/Event | System.Threading.ThreadPoolTypedWorkItemQueue::BatchEnqueue; System.Threading.ThreadPoolTypedWorkItemQueue::System.Threading.IThreadPoolWorkItem.Exe... |
| 127 | 2 | A | -2 | method-level: declaring value type: declaring System.Text.Rune | System.Text.Rune::TryCreate; System.Text.Rune::TryCreate |
| 128 | 2 | A | -2 | method-level: unmanaged pointer: Byte*& | System.Runtime.InteropServices.SafeBuffer::AcquirePointer; System.Diagnostics.Tracing.ActivityTracker/ActivityInfo::WriteNibble |
| 129 | 2 | B | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IList'1<System.Reflection.CustomAttributeNamedArgument> | System.Reflection.RuntimeCustomAttributeData::get_NamedArguments; System.Reflection.CustomAttributeData::get_NamedArguments |
| 130 | 2 | B | -2 | method-level: managed byref: System.RuntimeType/ListBuilder'1<Object>& | System.Reflection.CustomAttribute::AddCustomAttributes; System.Reflection.CustomAttribute::AttributeUsageCheck |
| 131 | 2 | B | -2 | method-level: enum: System.Reflection.AssemblyNameParser/AttributeKind | System.Reflection.AssemblyNameParser::TryRecordNewSeen; System.Reflection.AssemblyNameParser::TryRecordNewSeen |
| 132 | 2 | A | -2 | method-level: value type: System.Index | System.Reflection.AssemblyNameParser::TryParseVersion; System.Reflection.AssemblyNameParser::TryParseVersion |
| 133 | 2 | B | -2 | method-level: managed byref: System.Reflection.ProcessorArchitecture& | System.Reflection.AssemblyNameParser::TryParseProcessorArchitecture; System.Reflection.AssemblyNameParser::TryParseProcessorArchitecture |
| 134 | 2 | B | -2 | method-level: declaring reference type: declaring System.IO.PinnedBufferMemoryStream | System.IO.PinnedBufferMemoryStream::Finalize; System.IO.PinnedBufferMemoryStream::Dispose |
| 135 | 2 | A | -2 | method-level: declaring reference type: declaring System.Collections.Generic.RandomizedStringEqualityComparer/OrdinalComparer | System.Collections.Generic.RandomizedStringEqualityComparer/OrdinalComparer::Equals; System.Collections.Generic.RandomizedStringEqualityComparer/OrdinalComparer::GetHashCode |
| 136 | 2 | A | -2 | method-level: declaring reference type: declaring System.Collections.Generic.RandomizedStringEqualityComparer/OrdinalIgnoreCase... | System.Collections.Generic.RandomizedStringEqualityComparer/OrdinalIgnoreCaseComparer::...; System.Collections.Generic.RandomizedStringEqualityComparer/OrdinalIgnoreCaseComparer::... |
| 137 | 2 | A | -2 | method-level: declaring reference type: declaring System.Collections.Generic.NonRandomizedStringEqualityComparer/OrdinalComparer | System.Collections.Generic.NonRandomizedStringEqualityComparer/OrdinalComparer::Equals; System.Collections.Generic.NonRandomizedStringEqualityComparer/OrdinalComparer::GetHash... |
| 138 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ContextMenuStrip | System.Windows.Forms.Control::get_ContextMenuStrip; System.Windows.Forms.Control::set_ContextMenuStrip |
| 139 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ControlBindingsCollection | System.Windows.Forms.Control::get_DataBindings; System.Windows.Forms.BindableComponent::get_DataBindings |
| 140 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ControlEventArgs | System.Windows.Forms.Control::OnControlAdded; System.Windows.Forms.Control::OnControlRemoved |
| 141 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.UICuesEventArgs | System.Windows.Forms.Control::OnChangeUICues; System.Windows.Forms.ListBox::OnChangeUICues |
| 142 | 2 | B | -2 | method-level: managed byref: System.Drawing.Font& | System.Windows.Forms.Control::TryGetExplicitlySetFont; System.Windows.Forms.ToolStripItem::TryGetExplicitlySetFont |
| 143 | 2 | A | -2 | method-level: interface type: System.Windows.Input.ICommand | System.Windows.Forms.ButtonBase::get_Command; System.Windows.Forms.ToolStripItem::get_Command |
| 144 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ScrollEventArgs | System.Windows.Forms.ToolStrip::OnScroll; System.Windows.Forms.ScrollableControl::OnScroll |
| 145 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripDropDownClosingEventArgs | System.Windows.Forms.ToolStripDropDown::OnClosing; System.Windows.Forms.ToolStripDropDown::SetVisibleCore |
| 146 | 2 | A | -2 | method-level: array type: System.Drawing.Rectangle[] | System.Windows.Forms.ToolStripHighContrastRenderer::OnRenderGrip; System.Windows.Forms.ToolStripProfessionalRenderer::OnRenderGrip |
| 147 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ConvertEventArgs | System.Windows.Forms.Binding::OnParse; System.Windows.Forms.Binding::OnFormat |
| 148 | 2 | A | -2 | method-level: interface type: System.ComponentModel.ICancelAddNew | System.Windows.Forms.CurrencyManager::CancelCurrentEdit; System.Windows.Forms.CurrencyManager::EndCurrentEdit |
| 149 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.TableLayoutCellPaintEventArgs | System.Windows.Forms.TableLayoutPanel::OnCellPaint; System.Windows.Forms.TableLayoutPanel::OnPaintBackground |
| 150 | 2 | A | -2 | method-level: interface type: System.Drawing.IGraphics | System.Windows.Forms.DrawItemEventArgs::System.Drawing.IGraphicsHdcProvider.GetGraphics; System.Windows.Forms.PaintEventArgs::System.Drawing.IGraphicsHdcProvider.GetGraphics |
| 151 | 2 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripItem/ToolStripItemInternalLayout/ToolStripItemLayoutOptions | System.Windows.Forms.ToolStripDropDownButton/ToolStripDropDownButtonInternalLayout::Com...; System.Windows.Forms.ToolStripItem/ToolStripItemInternalLayout::CommonLayoutOptions |
| 152 | 2 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.BindingContext/HashKey | System.Windows.Forms.BindingContext/HashKey::GetHashCode; System.Windows.Forms.BindingContext/HashKey::Equals |
| 153 | 2 | A | -2 | method-level: reference type: System.ComponentModel.DisplayNameAttribute | System.ComponentModel.DisplayNameAttribute::Equals; System.ComponentModel.MemberDescriptor::get_DisplayName |
| 154 | 2 | C2 | -2 | method-level: managed byref: Windows.Win32.System.Com.STGMEDIUM& | Windows.Win32.PInvokeCore::ReleaseStgMedium; System.Private.Windows.Ole.DragDropFormat::ReleaseData |
| 155 | 2 | B | -2 | method-level: managed byref: System.Collections.Generic.IReadOnlyDictionary'2<System.Formats.Nrbf.SerializationRecor... | System.Private.Windows.Nrbf.SerializationRecordExtensions::DecodeNrbf; System.Formats.Nrbf.NrbfDecoder::Decode |
| 156 | 2 | B | -2 | method-level: managed byref: System.Drawing.Color& | System.Value/PackedColor::TryCreate; System.Drawing.ColorTable::TryGetNamedColor |
| 157 | 2 | A | -2 | method-level: value type: System.Decimal | System.ComponentModel.DecimalConverter::ToString; System.Text.Json.JsonDocument::TryGetValue |
| 158 | 2 | A | -2 | method-level: reference type: System.ComponentModel.TypeDescriptionProvider/EmptyCustomTypeDescriptor | System.ComponentModel.TypeDescriptionProvider::GetExtendedTypeDescriptor; System.ComponentModel.TypeDescriptionProvider::GetTypeDescriptor |
| 159 | 2 | B | -2 | method-level: pinned local: System.Guid[] pinned | System.Drawing.Image::get_FrameDimensionsList; System.Drawing.ImageAnimator::CanAnimate |
| 160 | 2 | A | -2 | method-level: declaring reference type: declaring System.Drawing.SolidBrush | System.Drawing.SolidBrush::Dispose; System.Drawing.SolidBrush::System.Drawing.Internal.ISystemColorTracker.OnSystemColorCha... |
| 161 | 2 | B | -2 | method-level: pinned local: Single& pinned | System.Drawing.Imaging.ImageAttributes::SetColorMatrix; System.Drawing.Imaging.ImageAttributes::SetColorMatrix |
| 162 | 2 | A | -2 | method-level: reference type: System.Collections.Specialized.NameObjectCollectionBase/KeysCollection | System.Collections.Specialized.NameObjectCollectionBase::get_Keys; System.Net.WebHeaderCollection::get_Keys |
| 163 | 2 | B | -2 | method-level: managed byref: Microsoft.Win32.SafeHandles.SafeRegistryHandle& | Interop/Advapi32::RegOpenKeyEx; Interop/Advapi32::RegOpenKeyEx |
| 164 | 2 | A | -2 | method-level: reference type: System.Net.Security.SslStream/PoolingPointerMemoryManager | System.Net.Security.SslStream::RentPointerMemoryManager; System.Net.Security.SslStream::ReturnPointerMemoryManager |
| 165 | 2 | A | -2 | method-level: declaring reference type: declaring System.UncNameHelper | System.UncNameHelper::ParseCanonicalName; System.UncNameHelper::IsValid |
| 166 | 2 | B | -2 | method-level: managed byref: System.Uri/Flags& | System.Uri::CreateHostStringHelper; System.Uri::ParseSchemeCheckImplicitFile |
| 167 | 2 | B | -2 | method-level: managed byref: System.Uri& | System.Uri::TryCreate; System.Uri::TryCreate |
| 168 | 2 | A | -2 | method-level: declaring reference type: declaring System.Net.IPv6AddressHelper | System.Net.IPv6AddressHelper::InternalIsValid; System.Net.IPv6AddressHelper::IsValid |
| 169 | 2 | A | -2 | method-level: declaring value type: declaring System.Diagnostics.ActivityContext | System.Diagnostics.ActivityContext::TryParse; System.Diagnostics.ActivityContext::TryParse |
| 170 | 2 | A | -2 | method-level: enum: System.Diagnostics.ActivitySamplingResult | System.Diagnostics.ActivitySource/<>c::<CreateActivity>b__28_0; System.Diagnostics.ActivitySource/<>c::<CreateActivity>b__28_1 |
| 171 | 2 | A | -2 | method-level: value type: System.Diagnostics.DsesActivitySourceListener/SpecLookupKey | System.Diagnostics.DsesActivitySourceListener/SpecLookupKeyComparer::Equals; System.Diagnostics.DsesActivitySourceListener/SpecLookupKeyComparer::GetHashCode |
| 172 | 2 | B | -2 | method-level: Span<T> / ReadOnlySpan<T>: System.ReadOnlySpan'1<System.GCGenerationInfo> | System.Diagnostics.Metrics.RuntimeMetrics/<GetHeapFragmentation>d__11::MoveNext; System.Diagnostics.Metrics.RuntimeMetrics/<GetHeapSizes>d__10::MoveNext |
| 173 | 2 | B | -2 | method-level: generic value-type instantiation: System.ArraySegment'1<Byte> | System.Text.Json.JsonDocument::WritePropertyName; System.Text.Json.JsonDocument::WriteString |
| 174 | 2 | A | -2 | method-level: declaring value type: declaring System.Text.Json.JsonDocument/MetadataDb | System.Text.Json.JsonDocument/MetadataDb::CreateRented; System.Text.Json.JsonDocument/MetadataDb::CreateLocked |
| 175 | 2 | B | -2 | method-level: generic value-type instantiation: System.Nullable'1<System.Text.Json.JsonElement> | System.Text.Json.Nodes.JsonArray::WriteTo; System.Text.Json.Nodes.JsonObject::WriteTo |
| 176 | 2 | B | -2 | method-level: managed byref: System.Nullable'1<System.Text.Json.JsonElement>& | System.Text.Json.Nodes.JsonArray::GetUnderlyingRepresentation; System.Text.Json.Nodes.JsonObject::GetUnderlyingRepresentation |
| 177 | 2 | A | -2 | method-level: generic reference-type instantiation: <>y__InlineArray2'1<String> | System.Text.Json.Nodes.JsonNode::GetItem; System.Text.Json.Nodes.JsonNode::SetItem |
| 178 | 2 | A | -2 | method-level: declaring reference type: declaring System.Formats.Nrbf.JaggedArrayRecord | System.Formats.Nrbf.JaggedArrayRecord::get_TypeName; System.Formats.Nrbf.JaggedArrayRecord::AddValue |
| 179 | 2 | A | -2 | method-level: declaring reference type: declaring System.Formats.Nrbf.RectangularArrayRecord | System.Formats.Nrbf.RectangularArrayRecord::get_TypeName; System.Formats.Nrbf.RectangularArrayRecord::AddValue |
| 180 | 2 | B | -2 | method-level: managed byref: Interop/Winsock/TimeValue& | Interop/Winsock::select; System.Net.Sockets.SocketPal::MicrosecondsToTimeValue |
| 181 | 2 | B | -2 | method-level: managed byref: Interop/OBJECT_ATTRIBUTES& | Interop/Advapi32::LsaOpenPolicy; Interop/Advapi32::LsaOpenPolicy |
| 182 | 2 | A | -2 | method-level: primitive Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller/Native: Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller/Native | Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller::ConvertToUnmanaged; Interop/Advapi32/MARSHALLED_UNICODE_STRING/Marshaller::Free |
| 183 | 2 | A | -2 | method-level: primitive Interop/LUID: Interop/LUID | System.Security.Principal.WindowsIdentity::get_AuthenticationType; System.Security.Principal.WindowsIdentity::GetLogonAuthId |
| 184 | 2 | B | -2 | method-level: managed byref: System.Net.NameResolutionActivity& | System.Net.Dns::LogFailure; System.Net.NameResolutionTelemetry::AfterResolution |
| 185 | 2 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<Int32> | System.Text.Encodings.Web.TextEncoderSettings::GetAllowedCodePointsBitmap; System.Text.Encodings.Web.TextEncoderSettings/<GetAllowedCodePoints>d__14::System.Colle... |
| 186 | 2 | B | -2 | method-level: reference type: System.Net.NetworkInformation.IPInterfaceProperties | System.Net.NetworkInformation.NetworkInterface::GetIPProperties; System.Net.NetworkInformation.SystemNetworkInterface::GetIPProperties |
| 187 | 1 | A | -2 | method-level: value type: System.Runtime.InteropServices.Marshalling.Utf8StringMarshaller/ManagedToUnmanagedIn | Interop/Globalization::InitICUFunctions |
| 188 | 1 | B | -2 | method-level: managed byref: Interop/Kernel32/PROCESS_MEMORY_COUNTERS& | Interop/Kernel32::GetProcessMemoryInfo |
| 189 | 1 | B | -2 | method-level: managed byref: Interop/BOOL& | Interop/Kernel32::GetThreadIOPendingFlag |
| 190 | 1 | B | -2 | method-level: managed byref: Interop/Kernel32/TIME_DYNAMIC_ZONE_INFORMATION& | Interop/Kernel32::GetDynamicTimeZoneInformation |
| 191 | 1 | B | -2 | method-level: managed byref: Interop/Kernel32/PROCESSOR_NUMBER& | Interop/Kernel32::GetCurrentProcessorNumberEx |
| 192 | 1 | B | -2 | method-level: managed byref: Internal.Win32.SafeHandles.SafeRegistryHandle& | Interop/Advapi32::RegOpenKeyEx |
| 193 | 1 | B | -2 | method-level: managed byref: System.Threading.StackCrawlMark& | System.Environment::FailFast |
| 194 | 1 | A | -2 | method-level: value type: System.Environment/ProcessCpuUsage | System.Environment::get_CpuUsage |
| 195 | 1 | B | -2 | method-level: managed byref: System.Exception/DispatchState& | System.Exception::RestoreDispatchState |
| 196 | 1 | A | -2 | method-level: value type: System.Exception/DispatchState | System.Exception::CaptureDispatchState |
| 197 | 1 | B | -2 | method-level: value type: System.RuntimeTypeHandle/IntroducedMethodEnumerator | System.RuntimeTypeHandle::GetIntroducedMethods |
| 198 | 1 | B | -2 | method-level: managed byref: System.RuntimeType& | System.RuntimeType::TryGetByRefElementType |
| 199 | 1 | A | -2 | method-level: function pointer: method Void*(Byte&) | System.RuntimeType/ActivatorCache::CallValueConstructor |
| 200 | 1 | B | -2 | method-level: managed byref: System.RuntimeType/IGenericCacheEntry& | System.RuntimeType/RuntimeTypeCache::get_GenericCache |
| 201 | 1 | B | -2 | method-level: declaring reference type: declaring System.RuntimeType/BoxCache | System.RuntimeType/BoxCache::Box |
| 202 | 1 | B | -2 | method-level: reference type: System.RuntimeType/CompositeCacheEntry | System.RuntimeType/CompositeCacheEntry::System.RuntimeType.IGenericCacheEntry.Initializ... |
| 203 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<Char> | System.String::System.Collections.Generic.IEnumerable<System.Char>.GetEnumerator |
| 204 | 1 | C | -2 | method-level: delegate type: System.Reflection.TypeFilter | System.Type::FindInterfaces |
| 205 | 1 | B | -2 | method-level: managed byref: Object[]& | System.DefaultBinder::ReorderArgumentArray |
| 206 | 1 | A | -2 | method-level: declaring reference type: declaring System.ParseNumbers | System.ParseNumbers::IsDigit |
| 207 | 1 | A | -2 | method-level: declaring reference type: declaring System.ResolveEventArgs | System.ResolveEventArgs::.ctor |
| 208 | 1 | B | -2 | method-level: value type: System.SpanHelpers/Block16 | System.SpanHelpers::ClearWithoutReferences |
| 209 | 1 | B | -2 | method-level: generic value-type instantiation: System.Runtime.Intrinsics.Vector128'1<Int32> | System.SpanHelpers::Reverse |
| 210 | 1 | B | -2 | method-level: generic value-type instantiation: System.Runtime.Intrinsics.Vector128'1<Int16> | System.PackedSpanHelpers::Contains |
| 211 | 1 | A | -2 | method-level: reference type: System.CultureAwareComparer | System.CultureAwareComparer::Equals |
| 212 | 1 | A | -2 | method-level: reference type: System.OrdinalComparer | System.OrdinalComparer::Equals |
| 213 | 1 | B | -2 | method-level: managed byref: System.TimeSpan& | System.TimeZoneInfo/AdjustmentRule::AdjustDaylightDeltaToExpectedRange |
| 214 | 1 | A | -2 | method-level: declaring value type: declaring System.TimeZoneInfo/TransitionTime | System.TimeZoneInfo/TransitionTime::op_Inequality |
| 215 | 1 | B | -2 | method-level: managed byref: System.Version& | System.Version::TryParse |
| 216 | 1 | A | -2 | method-level: reference type: System.Resources.NeutralResourcesLanguageAttribute | System.Resources.ManifestBasedResourceGroveler::GetNeutralResourcesLanguage |
| 217 | 1 | A | -2 | method-level: reference type: System.MissingMethodException | System.Resources.ManifestBasedResourceGroveler::CreateResourceSet |
| 218 | 1 | B | -2 | method-level: managed byref: System.Resources.ResourceLocator& | System.Resources.RuntimeResourceSet::ReadValue |
| 219 | 1 | B | -2 | method-level: managed byref: System.__DTString& | System.Globalization.DateTimeFormatInfo::TryParseHebrewNumber |
| 220 | 1 | B | -2 | method-level: reference type: System.Globalization.IdnMapping | System.Globalization.IdnMapping::Equals |
| 221 | 1 | B | -2 | method-level: value type: System.Globalization.TimeSpanFormat/FormatLiterals | System.Globalization.TimeSpanFormat/FormatLiterals::InitInvariant |
| 222 | 1 | A | -2 | method-level: declaring reference type: declaring System.Buffers.AnyByteSearchValues | System.Buffers.AnyByteSearchValues::ContainsCore |
| 223 | 1 | A | -2 | method-level: declaring reference type: declaring System.Buffers.ProbabilisticCharSearchValues | System.Buffers.ProbabilisticCharSearchValues::ContainsCore |
| 224 | 1 | A | -2 | method-level: declaring reference type: declaring System.Buffers.Text.Utf8Parser | System.Buffers.Text.Utf8Parser::TryCreateTimeSpan |
| 225 | 1 | A | -2 | method-level: value type: System.Threading.ThreadBlockingInfo/Scope | System.Threading.Lock::TryEnterSlow |
| 226 | 1 | A | -2 | method-level: declaring value type: declaring System.Threading.Lock/ThreadId | System.Threading.Lock/ThreadId::get_Current_NoInitialize |
| 227 | 1 | B | -2 | method-level: managed byref: System.Runtime.InteropServices.GCHandle& | System.Threading.Overlapped::GCHandleRef |
| 228 | 1 | B | -2 | method-level: declaring value type: declaring System.Threading.SpinLock | System.Threading.SpinLock::CompareExchange |
| 229 | 1 | A | -2 | method-level: value type: System.Threading.PortableThreadPool/HillClimbing/Complex | System.Threading.PortableThreadPool/HillClimbing::GetWaveComponent |
| 230 | 1 | A | -2 | method-level: declaring value type: declaring System.Threading.PortableThreadPool/ThreadCounts | System.Threading.PortableThreadPool/ThreadCounts::op_Equality |
| 231 | 1 | A | -2 | method-level: declaring value type: declaring System.Threading.PortableThreadPool/CountsOfThreadsProcessingUserCallbacks | System.Threading.PortableThreadPool/CountsOfThreadsProcessingUserCallbacks::op_Equality |
| 232 | 1 | A | -2 | method-level: declaring value type: declaring System.Threading.LowLevelLifoSemaphore/Counts | System.Threading.LowLevelLifoSemaphore/Counts::op_Equality |
| 233 | 1 | A | -2 | method-level: declaring reference type: declaring System.Threading.Tasks.CompletionActionInvoker | System.Threading.Tasks.CompletionActionInvoker::System.Threading.IThreadPoolWorkItem.Ex... |
| 234 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Action'2<System.Threading.Tasks.Task,Object> | System.Threading.Tasks.ContinuationTaskFromTask::InnerInvoke |
| 235 | 1 | A | -2 | method-level: reference type: System.Threading.Tasks.UnobservedTaskExceptionEventArgs | System.Threading.Tasks.TaskExceptionHolder::Finalize |
| 236 | 1 | B | -2 | method-level: managed byref: System.Text.StringBuilder/AppendInterpolatedStringHandler& | System.Text.StringBuilder::Append |
| 237 | 1 | A | -2 | method-level: declaring value type: declaring System.Text.ValueStringBuilder | System.Text.ValueStringBuilder::<AppendFormatHelper>g__MoveNext\|0_0 |
| 238 | 1 | A | -2 | method-level: declaring reference type: declaring System.Runtime.InteropServices.MemoryMarshal | System.Runtime.InteropServices.MemoryMarshal::GetArrayDataReference |
| 239 | 1 | C | -2 | method-level: delegate type: System.Runtime.InteropServices.DllImportResolver | System.Runtime.InteropServices.NativeLibrary::SetDllImportResolver |
| 240 | 1 | A | -2 | method-level: function pointer: method UInt32*(IntPtr) | System.Runtime.InteropServices.ComWrappers::GetUntrackedIUnknownImpl |
| 241 | 1 | A | -2 | method-level: value type: System.Runtime.InteropServices.GCHandleSet/Enumerator | System.Runtime.InteropServices.GCHandleSet::GetEnumerator |
| 242 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Runtime.InteropServices.GCHandle> | System.Runtime.InteropServices.GCHandleSet::System.Collections.Generic.IEnumerable<Syst... |
| 243 | 1 | B | -2 | method-level: declaring explicit-layout type: declaring System.Runtime.CompilerServices.MethodTable | System.Runtime.CompilerServices.MethodTable::AreSameType |
| 244 | 1 | A | -2 | method-level: declaring reference type: declaring System.Runtime.CompilerServices.Unsafe | System.Runtime.CompilerServices.Unsafe::CopyBlockUnaligned |
| 245 | 1 | B | -2 | method-level: generic value-type instantiation: System.Nullable'1<System.Reflection.Metadata.TypeNameParseOptions> | System.Reflection.TypeNameResolver::GetType |
| 246 | 1 | B | -2 | method-level: declaring reference type: declaring System.Reflection.MethodBody | System.Reflection.MethodBody::GetILAsByteArray |
| 247 | 1 | B | -2 | method-level: declaring value type: declaring System.Reflection.NullabilityInfoContext/NullableAttributeStateParser | System.Reflection.NullabilityInfoContext/NullableAttributeStateParser::get_Unknown |
| 248 | 1 | B | -2 | method-level: reference type: System.Reflection.Pointer | System.Reflection.Pointer::Equals |
| 249 | 1 | B | -2 | method-level: reference type: System.Reflection.Emit.DynamicResolver/DestroyScout | System.Reflection.Emit.DynamicResolver::Finalize |
| 250 | 1 | B | -2 | method-level: reference type: System.Reflection.Emit.ConstructorBuilder | System.Reflection.Emit.RuntimeModuleBuilder::GetMethodMetadataToken |
| 251 | 1 | B | -2 | method-level: reference type: System.Reflection.Emit.TypeBuilderInstantiation | System.Reflection.Emit.TypeBuilderInstantiation::get_BaseType |
| 252 | 1 | A | -2 | method-level: declaring reference type: declaring System.IO.Strategies.AsyncWindowsFileStreamStrategy | System.IO.Strategies.AsyncWindowsFileStreamStrategy::get_IsAsync |
| 253 | 1 | A | -2 | method-level: declaring reference type: declaring System.IO.Strategies.SyncWindowsFileStreamStrategy | System.IO.Strategies.SyncWindowsFileStreamStrategy::get_IsAsync |
| 254 | 1 | A | -2 | method-level: reference type: System.Diagnostics.StackFrame | System.Diagnostics.StackTrace::GetFrame |
| 255 | 1 | B | -2 | method-level: managed byref: System.Type& | System.Diagnostics.StackTrace::TryResolveStateMachineMethod |
| 256 | 1 | B | -2 | method-level: managed byref: System.Diagnostics.Tracing.TraceLoggingTypeInfo& | System.Diagnostics.Tracing.EventParameterInfo::GetTypeInfoFromType |
| 257 | 1 | B | -2 | method-level: generic value-type instantiation: System.Collections.Generic.KeyValuePair'2<System.Diagnostics.Tracing.EtwEventProvider/S... | System.Diagnostics.Tracing.EtwEventProvider::HandleEnableNotification |
| 258 | 1 | B | -2 | method-level: managed byref: System.Collections.Generic.List'1<System.Diagnostics.Tracing.EtwEventProvider/SessionIn... | System.Diagnostics.Tracing.EtwEventProvider::GetSessionInfoCallback |
| 259 | 1 | B | -2 | method-level: pinned local: System.Guid& pinned | System.Diagnostics.Tracing.EtwEventProvider::GetSessionInfo |
| 260 | 1 | B | -2 | method-level: managed byref: System.Reflection.ParameterInfo[]& | System.Diagnostics.Tracing.EventSource::RemoveFirstArgIfRelatedActivityId |
| 261 | 1 | A | -2 | method-level: value type: System.Diagnostics.Tracing.SessionMask | System.Diagnostics.Tracing.EventSource::AddEventDescriptor |
| 262 | 1 | B | -2 | method-level: managed byref: System.Diagnostics.Tracing.EventSourceOptions& | System.Diagnostics.Tracing.EventSource::WriteMultiMerge |
| 263 | 1 | A | -2 | method-level: reference type: System.Diagnostics.Tracing.EventSourceCreatedEventArgs | System.Diagnostics.Tracing.EventListener::OnEventSourceCreated |
| 264 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.ICollection'1<String> | System.Diagnostics.Tracing.EventPayload::get_Keys |
| 265 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.ICollection'1<Object> | System.Diagnostics.Tracing.EventPayload::get_Values |
| 266 | 1 | A | -2 | method-level: reference type: System.Diagnostics.Tracing.EventPayload | System.Diagnostics.Tracing.EventPayload/<GetEnumerator>d__17::MoveNext |
| 267 | 1 | A | -2 | method-level: array type: Boolean[] | System.Collections.BitArray::CopyTo |
| 268 | 1 | A | -2 | method-level: interface type: System.IComparable | System.Collections.Comparer::Compare |
| 269 | 1 | A | -2 | method-level: reference type: System.Collections.Generic.RandomizedStringEqualityComparer | System.Collections.Generic.NonRandomizedStringEqualityComparer::GetRandomizedEqualityCo... |
| 270 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.Control/ControlAccessibleObject | System.Windows.Forms.Control::OnHandleCreated |
| 271 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.HelpEventArgs | System.Windows.Forms.Control::OnHelpRequested |
| 272 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.PreviewKeyDownEventArgs | System.Windows.Forms.Control::OnPreviewKeyDown |
| 273 | 1 | B | -2 | method-level: managed byref: System.Windows.Forms.AccessibleObject& | System.Windows.Forms.Control::TryGetAccessibilityObject |
| 274 | 1 | B | -2 | method-level: managed byref: System.Windows.Forms.Control/<>c__DisplayClass1285_0& | System.Windows.Forms.Control::<GetOwnNeighboringToolsRectangles>g__AddIfCreated\|1285_0 |
| 275 | 1 | A | -2 | method-level: enum: System.Windows.Forms.DrawMode | System.Windows.Forms.ListBox::get_ItemHeight |
| 276 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.DrawItemEventArgs | System.Windows.Forms.ListBox::OnDrawItem |
| 277 | 1 | B | -2 | method-level: pinned local: Int32[] pinned | System.Windows.Forms.ListBox::OnHandleCreated |
| 278 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.MeasureItemEventArgs | System.Windows.Forms.ListBox::OnMeasureItem |
| 279 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.ListControlConvertEventArgs | System.Windows.Forms.ListControl::OnFormat |
| 280 | 1 | A | -2 | method-level: reference type: System.ComponentModel.ProgressChangedEventArgs | System.Windows.Forms.PictureBox::OnLoadProgressChanged |
| 281 | 1 | A | -2 | method-level: enum: System.Windows.Forms.CharacterCasing | System.Windows.Forms.TextBox::get_CreateParams |
| 282 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripButton/ToolStripButtonAccessibleObject | System.Windows.Forms.ToolStripButton::OnCheckStateChanged |
| 283 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.Stack'1<System.Windows.Forms.ToolStripDropDownItem> | System.Windows.Forms.ToolStripDropDownItem::ToolStrip_RescaleConstants |
| 284 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.List'1<System.Drawing.Rectangle> | System.Windows.Forms.ToolStripItem::System.Windows.Forms.IKeyboardToolTip.GetNeighborin... |
| 285 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripMenuItem/ToolStripMenuItemInternalLayout | System.Windows.Forms.ToolStripMenuItem::OnPaint |
| 286 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.ToolStripSystemDarkModeRenderer | System.Windows.Forms.ToolStripSystemRenderer::OnRenderToolStripBackground |
| 287 | 1 | A | -2 | method-level: interface type: System.Windows.Forms.ICommandExecutor | System.Windows.Forms.Command::Invoke |
| 288 | 1 | A | -2 | method-level: interface type: System.ComponentModel.IBindingList | System.Windows.Forms.CurrencyManager::AddNew |
| 289 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.Form/FormAccessibleObject | System.Windows.Forms.Form::CreateAccessibilityInstance |
| 290 | 1 | B | -2 | method-level: managed byref: System.Drawing.Size& | System.Windows.Forms.Form::OnGetDpiScaledSize |
| 291 | 1 | A | -2 | method-level: value type: Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT | System.Windows.Forms.Form::RecreateHandleCore |
| 292 | 1 | A | -2 | method-level: reference type: System.Threading.Tasks.TaskCompletionSource | System.Windows.Forms.Form::SuppressApplicationOnThreadException |
| 293 | 1 | A | -2 | method-level: interface type: System.Private.Windows.Graphics.IBitmap | System.Windows.Forms.GiveFeedbackEventArgs::System.Private.Windows.Ole.IGiveFeedbackEve... |
| 294 | 1 | A | -2 | method-level: value type: Windows.Win32.UI.WindowsAndMessaging.CLIENTCREATESTRUCT | System.Windows.Forms.MdiClient::get_CreateParams |
| 295 | 1 | A | -2 | method-level: value type: Windows.Win32.Foundation.HINSTANCE | System.Windows.Forms.NativeWindow::CreateHandle |
| 296 | 1 | B | -2 | method-level: managed byref: System.Runtime.InteropServices.ComTypes.FORMATETC& | System.Windows.Forms.DataObject::System.Runtime.InteropServices.ComTypes.IDataObject.Se... |
| 297 | 1 | B | -2 | method-level: generic value-type instantiation: System.Collections.Generic.List'1/Enumerator<System.Windows.Forms.TableLayoutStyle> | System.Windows.Forms.TableLayoutStyleCollection::Clear |
| 298 | 1 | A | -2 | method-level: reference type: System.Windows.Forms.HandledMouseEventArgs | System.Windows.Forms.ScrollableControl::OnMouseWheel |
| 299 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.Layout.LayoutTransaction | System.Windows.Forms.Layout.LayoutTransaction::Dispose |
| 300 | 1 | A | -2 | method-level: declaring value type: declaring System.Windows.Forms.Control/MultithreadSafeCallScope | System.Windows.Forms.Control/MultithreadSafeCallScope::Create |
| 301 | 1 | B | -2 | method-level: generic value-type instantiation: System.Collections.Generic.List'1/Enumerator<System.Windows.Forms.ImageList/Original> | System.Windows.Forms.ImageList/ImageCollection::get_Count |
| 302 | 1 | A | -2 | method-level: array type: System.Drawing.Image[] | System.Windows.Forms.ImageList/ImageCollection::GetEnumerator |
| 303 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.MdiControlStrip/ControlBoxMenuItem | System.Windows.Forms.MdiControlStrip/ControlBoxMenuItem::get_CanKeyboardSelect |
| 304 | 1 | A | -2 | method-level: value type: System.Windows.Forms.FontCache/Data | System.Windows.Forms.FontCache/FontCacheEntry::.ctor |
| 305 | 1 | A | -2 | method-level: declaring value type: declaring System.Windows.Forms.GdiCache/ScreenGraphicsScope | System.Windows.Forms.GdiCache/ScreenGraphicsScope::op_Implicit |
| 306 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.Layout.FlowLayout/BottomUpProxy | System.Windows.Forms.Layout.FlowLayout/BottomUpProxy::get_IsVertical |
| 307 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.Layout.FlowLayout/TopDownProxy | System.Windows.Forms.Layout.FlowLayout/TopDownProxy::get_IsVertical |
| 308 | 1 | A | -2 | method-level: reference type: System.ComponentModel.BrowsableAttribute | System.ComponentModel.BrowsableAttribute::Equals |
| 309 | 1 | A | -2 | method-level: declaring reference type: declaring System.ComponentModel.ComponentCollection | System.ComponentModel.ComponentCollection::get_Item |
| 310 | 1 | A | -2 | method-level: reference type: System.ComponentModel.ReadOnlyAttribute | System.ComponentModel.ReadOnlyAttribute::Equals |
| 311 | 1 | B | -2 | method-level: managed byref: Windows.Win32.UI.WindowsAndMessaging.MSG& | WMExtensions::IsKeyMessage |
| 312 | 1 | B | -2 | method-level: generic value-type instantiation: Windows.Win32.Foundation.ComScope'1<Windows.Win32.UI.Accessibility.IRawElementProviderS... | Windows.Win32.PInvoke::UiaDisconnectProvider |
| 313 | 1 | B | -2 | method-level: managed byref: Windows.Win32.System.Threading.STARTUPINFOW& | Windows.Win32.PInvoke::GetStartupInfo |
| 314 | 1 | A | -2 | method-level: unmanaged pointer: Windows.Win32.UI.WindowsAndMessaging.WNDCLASSW* | Windows.Win32.PInvoke::RegisterClass |
| 315 | 1 | A | -2 | method-level: interface type: Windows.Win32.UI.Accessibility.IAccessible/Interface | Windows.Win32.UI.Accessibility.AccessibleDispatch::.ctor |
| 316 | 1 | B | -2 | method-level: declaring value type: declaring Windows.Win32.PInvoke/LCID | Windows.Win32.PInvoke/LCID::get_USER_DEFAULT |
| 317 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.DeviceContextExtensions/IDeviceContextAdapter | System.Windows.Forms.DeviceContextExtensions/IDeviceContextAdapter::ReleaseHdc |
| 318 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.PenCache/PenCacheEntry | System.Windows.Forms.PenCache/PenCacheEntry::get_Object |
| 319 | 1 | A | -2 | method-level: reference type: System.Drawing.SolidBrush | System.Windows.Forms.SolidBrushCache/SolidBrushCacheEntry::get_Object |
| 320 | 1 | A | -2 | method-level: declaring reference type: declaring System.Windows.Forms.ScaleHelper/DpiAwarenessScope | System.Windows.Forms.ScaleHelper/DpiAwarenessScope::Dispose |
| 321 | 1 | B | -2 | method-level: managed byref: Windows.Win32.UI.Accessibility.HIGHCONTRASTW& | Windows.Win32.PInvokeCore::SystemParametersInfo |
| 322 | 1 | C2 | -2 | method-level: declaring value type: declaring Windows.Win32.System.Com.IDispatch | Windows.Win32.System.Com.IDispatch::ClearStrings |
| 323 | 1 | A | -2 | method-level: declaring value type: declaring Windows.Win32.Graphics.Gdi.GetDcScope | Windows.Win32.Graphics.Gdi.GetDcScope::op_Implicit |
| 324 | 1 | A | -2 | method-level: declaring reference type: declaring Windows.Win32.Graphics.Gdi.HdcHandle | Windows.Win32.Graphics.Gdi.HdcHandle::Dispose |
| 325 | 1 | A | -2 | method-level: interface type: System.Collections.IComparer | System.ComponentModel.EnumConverter::get_Comparer |
| 326 | 1 | A | -2 | method-level: value type: System.Half | System.ComponentModel.HalfConverter::ToString |
| 327 | 1 | A | -2 | method-level: value type: System.Int128 | System.ComponentModel.Int128Converter::ToString |
| 328 | 1 | A | -2 | method-level: generic reference-type instantiation: System.ComponentModel.PropertyDescriptor/<>c__DisplayClass26_0 | System.ComponentModel.PropertyDescriptor::AddValueChanged |
| 329 | 1 | A | -2 | method-level: reference type: System.ComponentModel.ExtenderProvidedPropertyAttribute | System.ComponentModel.ExtenderProvidedPropertyAttribute::Equals |
| 330 | 1 | A | -2 | method-level: declaring interface: declaring System.ComponentModel.ICustomTypeDescriptor | System.ComponentModel.ICustomTypeDescriptor::GetConverterFromRegisteredType |
| 331 | 1 | A | -2 | method-level: interface type: System.ComponentModel.Design.IDictionaryService | System.ComponentModel.ReflectTypeDescriptionProvider::GetCache |
| 332 | 1 | A | -2 | method-level: generic reference-type instantiation: System.ComponentModel.TypeDescriptor/TypeDescriptionNode/<>c__DisplayClass12_0 | System.ComponentModel.TypeDescriptor/TypeDescriptionNode::GetTypeDescriptorFromRegister... |
| 333 | 1 | B | -2 | method-level: managed byref: System.ComponentModel.TypeDescriptor/TypeDescriptionNode/<>c__DisplayClass12_0& | System.ComponentModel.TypeDescriptor/TypeDescriptionNode::<GetTypeDescriptorFromRegiste... |
| 334 | 1 | A | -2 | method-level: generic reference-type instantiation: System.ComponentModel.TypeDescriptionProvider/<>c__DisplayClass21_0 | System.ComponentModel.TypeDescriptionProvider::GetTypeDescriptorFromRegisteredType |
| 335 | 1 | B | -2 | method-level: managed byref: System.ComponentModel.TypeDescriptionProvider/<>c__DisplayClass21_0& | System.ComponentModel.TypeDescriptionProvider::<GetTypeDescriptorFromRegisteredType>g__... |
| 336 | 1 | A | -2 | method-level: enum: System.Threading.LockCookieFlags | System.Threading.ReaderWriterLock::DowngradeFromWriterLock |
| 337 | 1 | B | -2 | method-level: managed byref: Windows.Win32.Graphics.GdiPlus.Status& | System.Drawing.Graphics::IgnoreMetafileErrors |
| 338 | 1 | B | -2 | method-level: managed byref: Windows.Win32.Graphics.Gdi.LOGFONTW& | System.Drawing.SystemFonts::GetFontFromData |
| 339 | 1 | B | -2 | method-level: managed byref: Interop/User32/WNDCLASS& | Interop/User32::RegisterClassW |
| 340 | 1 | A | -2 | method-level: value type: System.Runtime.InteropServices.Marshalling.AnsiStringMarshaller/ManagedToUnmanagedIn | Interop/Kernel32::GetProcAddress |
| 341 | 1 | B | -2 | method-level: managed byref: Interop/WinHttp/WINHTTP_CURRENT_USER_IE_PROXY_CONFIG& | Interop/WinHttp::WinHttpGetIEProxyConfigForCurrentUser |
| 342 | 1 | B | -2 | method-level: managed byref: Interop/WinHttp/SafeWinHttpHandle& | Interop/WinHttp/SafeWinHttpHandle::DisposeAndClearHandle |
| 343 | 1 | B | -2 | method-level: managed byref: System.Net.IWebProxy& | System.Net.Http.HttpEnvironmentProxy::TryCreate |
| 344 | 1 | A | -2 | method-level: declaring reference type: declaring System.ComponentModel.PropertyChangedEventArgs | System.ComponentModel.PropertyChangedEventArgs::get_PropertyName |
| 345 | 1 | B | -2 | method-level: generic value-type instantiation: System.Runtime.CompilerServices.ValueTaskAwaiter'1<Int32> | System.Net.Security.SslStream::Read |
| 346 | 1 | A | -2 | method-level: value type: System.Runtime.CompilerServices.ValueTaskAwaiter | System.Net.Security.SslStream::Write |
| 347 | 1 | A | -2 | method-level: declaring reference type: declaring System.Net.IPv4AddressHelper | System.Net.IPv4AddressHelper::ParseCanonicalName |
| 348 | 1 | B | -2 | method-level: managed byref: System.Diagnostics.ActivityContext& | System.Diagnostics.Activity::TryConvertIdToContext |
| 349 | 1 | A | -2 | method-level: value type: System.Diagnostics.ActivityTagsCollection/Enumerator | System.Diagnostics.ActivityTagsCollection::GetEnumerator |
| 350 | 1 | A | -2 | method-level: reference type: System.Diagnostics.DiagnosticListener/DiagnosticSubscription | System.Diagnostics.DiagnosticListener/DiagnosticSubscription::Dispose |
| 351 | 1 | A | -2 | method-level: declaring reference type: declaring System.Diagnostics.DiagnosticListener/AllListenerObservable/AllListenerSubscr... | System.Diagnostics.DiagnosticListener/AllListenerObservable/AllListenerSubscription::Di... |
| 352 | 1 | B | -2 | method-level: managed byref: System.Diagnostics.DsesFilterAndTransform& | System.Diagnostics.DsesActivitySourceListener::TryFindSpecForActivity |
| 353 | 1 | A | -2 | method-level: reference type: System.Diagnostics.DsesFilterAndTransform/Subscriptions | System.Diagnostics.DsesFilterAndTransform::Dispose |
| 354 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.Dictionary'2<String,System.Collections.Generic.List'1<System... | System.Diagnostics.Metrics.Meter::Dispose |
| 355 | 1 | B | -2 | method-level: generic value-type instantiation: System.Collections.Generic.Dictionary'2/Enumerator<System.Diagnostics.Metrics.Instrumen... | System.Diagnostics.Metrics.MeterListener::Dispose |
| 356 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Diagnostics.Metrics.Measurement'1<Double>> | System.Diagnostics.Metrics.RuntimeMetrics/<GetCpuTime>d__9::System.Collections.Generic.... |
| 357 | 1 | B | -2 | method-level: managed byref: System.Net.IPAddress& | System.Net.IPAddress::TryParse |
| 358 | 1 | A | -2 | method-level: reference type: Microsoft.Win32.SafeHandles.SafeCertContextHandleWithKeyContainerDeletion | Interop/Crypt32::CertDuplicateCertificateContextWithKeyContainerDeletion |
| 359 | 1 | B | -2 | method-level: generic value-type instantiation: System.Nullable'1<System.Formats.Asn1.Asn1Tag> | System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension::DecodeX509... |
| 360 | 1 | A | -2 | method-level: enum: System.Net.FtpWebRequest/RequestStage | System.Net.FtpWebRequest::BeginGetResponse |
| 361 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Net.FtpWebRequest/<CreateConnectionAsync>d__85 | System.Net.FtpWebRequest::CreateConnectionAsync |
| 362 | 1 | B | -2 | method-level: managed byref: System.IO.Stream& | System.Net.CommandStream::PostReadCommandProcessing |
| 363 | 1 | A | -2 | method-level: reference type: System.Net.ReceiveState | System.Net.CommandStream::ReceiveCommandResponseCallback |
| 364 | 1 | A | -2 | method-level: declaring reference type: declaring System.Net.FtpControlStream/<>c__DisplayClass32_0 | System.Net.FtpControlStream/<>c__DisplayClass32_0::.ctor |
| 365 | 1 | B | -2 | method-level: managed byref: System.Threading.ManualResetEvent& | System.Net.LazyAsyncResult::LazilyCreateEvent |
| 366 | 1 | B | -2 | method-level: managed byref: System.Threading.ExecutionContext& | System.Net.ContextAwareResult::CaptureOrComplete |
| 367 | 1 | A | -2 | method-level: declaring value type: declaring System.Text.Json.BitStack | System.Text.Json.BitStack::Div32Rem |
| 368 | 1 | B | -2 | method-level: managed byref: SByte& | System.Text.Json.JsonDocument::TryGetValue |
| 369 | 1 | A | -2 | method-level: value type: System.Text.Json.JsonDocument/MetadataDb | System.Text.Json.JsonDocument::<CreateForLiteral>g__Create\|81_0 |
| 370 | 1 | A | -2 | method-level: declaring reference type: declaring System.Text.Json.JsonSerializerOptions/TrackedCachingContexts | System.Text.Json.JsonSerializerOptions/TrackedCachingContexts::TryGetContext |
| 371 | 1 | A | -2 | method-level: interface type: System.Collections.IEnumerable | System.Text.Json.ReadStack::<JsonPath>g__AppendStackFrame\|22_0 |
| 372 | 1 | B | -2 | method-level: managed byref: System.Text.Json.ReadStackFrame& | System.Text.Json.ReadStack::<JsonPath>g__GetPropertyName\|22_3 |
| 373 | 1 | A | -2 | method-level: array type: System.Text.Json.Nodes.JsonNode[] | System.Text.Json.Nodes.JsonArray::System.Collections.Generic.ICollection<System.Text.Js... |
| 374 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Text.Json.Nodes.JsonNode> | System.Text.Json.Nodes.JsonArray::GetEnumerator |
| 375 | 1 | A | -2 | method-level: declaring reference type: declaring System.Text.Json.Nodes.JsonValueOfElement | System.Text.Json.Nodes.JsonValueOfElement::WriteTo |
| 376 | 1 | A | -2 | method-level: value type: System.Text.Json.JsonWriterOptions | System.Text.Json.Nodes.JsonNode::ToString |
| 377 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Collections.Generic.KeyValuePair'2<Stri... | System.Text.Json.Nodes.JsonObject::GetEnumerator |
| 378 | 1 | B | -2 | method-level: managed byref: System.Text.Json.Nodes.JsonNode& | System.Text.Json.Nodes.JsonObject::System.Collections.Generic.IDictionary<System.String... |
| 379 | 1 | A | -2 | method-level: declaring reference type: declaring System.Text.Json.Nodes.JsonValueOfJsonString | System.Text.Json.Nodes.JsonValueOfJsonString::WriteTo |
| 380 | 1 | A | -2 | method-level: declaring reference type: declaring System.Text.Json.Nodes.JsonValueOfJsonNumber | System.Text.Json.Nodes.JsonValueOfJsonNumber::WriteTo |
| 381 | 1 | B | -2 | method-level: array type: System.Reflection.ConstructorInfo[] | System.Text.Json.Reflection.ReflectionExtensions::TryGetDeserializationConstructor |
| 382 | 1 | B | -2 | method-level: managed byref: System.Text.Json.Serialization.JsonConverter& | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::TryGetDefaultSimpl... |
| 383 | 1 | B | -2 | method-level: generic value-type instantiation: System.Collections.Generic.List'1/Enumerator<System.Action'1<System.Text.Json.Serializa... | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::GetTypeInfo |
| 384 | 1 | A | -2 | method-level: reference type: System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver/ModifierCollection | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::System.Text.Json.S... |
| 385 | 1 | B | -2 | method-level: managed byref: System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver/<>c__DisplayClass3_0& | System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver::<GetDefaultSimpleC... |
| 386 | 1 | B | -2 | method-level: generic reference-type instantiation: System.Text.Json.Serialization.Metadata.ReflectionMemberAccessor/<>c__DisplayClass1_0 | System.Text.Json.Serialization.Metadata.ReflectionMemberAccessor::CreateParameterlessCo... |
| 387 | 1 | A | -2 | method-level: reference type: System.Text.Json.Serialization.Converters.ObjectConverterFactory | System.Text.Json.Serialization.Converters.FSharpTypeConverterFactory::CreateConverter |
| 388 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Text.Json.Serialization.Converters.JsonObjectConverter/<>c__DisplayClass0_0 | System.Text.Json.Serialization.Converters.JsonObjectConverter::ConfigureJsonTypeInfo |
| 389 | 1 | A | -2 | method-level: reference type: System.Runtime.Serialization.SerializationBinder | System.Runtime.Serialization.Formatters.Binary.BinaryFormatter::set_Binder |
| 390 | 1 | A | -2 | method-level: value type: System.Formats.Nrbf.NextInfo | System.Formats.Nrbf.NrbfDecoder::Decode |
| 391 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Collections.Generic.KeyValuePair'2<Syst... | System.Formats.Nrbf.RecordMap::GetEnumerator |
| 392 | 1 | A | -2 | method-level: primitive Interop/Winsock/IPv6MulticastRequest: Interop/Winsock/IPv6MulticastRequest | Interop/Winsock/IPv6MulticastRequest/Marshaller::ConvertToManaged |
| 393 | 1 | B | -2 | method-level: managed byref: System.Net.EndPoint& | System.Net.Sockets.Socket::Serialize |
| 394 | 1 | B | -2 | method-level: managed byref: System.Net.Sockets.AddressFamily& | System.Net.Sockets.Socket::LoadSocketTypeFromHandle |
| 395 | 1 | B | -2 | method-level: managed byref: System.Net.Sockets.SafeSocketHandle& | System.Net.Sockets.Socket::GetOrCreateAcceptSocket |
| 396 | 1 | A | -2 | method-level: unmanaged pointer: System.Threading.NativeOverlapped*& | System.Net.Sockets.SocketAsyncEventArgs::FreeNativeOverlapped |
| 397 | 1 | A | -2 | method-level: primitive Interop/Winsock/TimeValue: Interop/Winsock/TimeValue | System.Net.Sockets.SocketPal::HasNonBlockingConnectCompleted |
| 398 | 1 | B | -2 | method-level: generic value-type instantiation: System.Collections.Immutable.ImmutableArray'1<Byte> | System.Reflection.Metadata.AssemblyNameInfo::.ctor |
| 399 | 1 | B | -2 | method-level: managed byref: Microsoft.Win32.SafeHandles.SafeAccessTokenHandle& | Interop/Kernel32::DuplicateHandle |
| 400 | 1 | A | -2 | method-level: array type: Interop/Advapi32/MARSHALLED_UNICODE_STRING[] | Interop/Advapi32::LsaLookupNames2 |
| 401 | 1 | B | -2 | method-level: pinned local: IntPtr& pinned | Interop/Advapi32::LsaLookupSids |
| 402 | 1 | B | -2 | method-level: managed byref: Interop/LUID& | Interop/SspiCli::LsaGetLogonSessionData |
| 403 | 1 | A | -2 | method-level: array type: System.Security.Principal.IdentityReference[] | System.Security.Principal.IdentityReferenceCollection::CopyTo |
| 404 | 1 | B | -2 | method-level: managed byref: System.Text.Unicode.UnicodeRange& | System.Text.Unicode.UnicodeRanges::CreateRange |
| 405 | 1 | A | -2 | method-level: declaring value type: declaring System.Text.Encodings.Web.AllowedBmpCodePointsBitmap | System.Text.Encodings.Web.AllowedBmpCodePointsBitmap::_GetIndexAndOffset |
| 406 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerable'1<Int32> | System.Text.Encodings.Web.TextEncoderSettings::GetAllowedCodePoints |
| 407 | 1 | A | -2 | method-level: declaring type: declaring Interop/IpHlpApi/FIXED_INFO | Interop/IpHlpApi/FIXED_INFO::CreateString |
| 408 | 1 | A | -2 | method-level: array type: System.Net.NetworkInformation.GatewayIPAddressInformation[] | System.Net.NetworkInformation.GatewayIPAddressInformationCollection::CopyTo |
| 409 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Net.NetworkInformation.GatewayIPAddress... | System.Net.NetworkInformation.GatewayIPAddressInformationCollection::GetEnumerator |
| 410 | 1 | A | -2 | method-level: array type: System.Net.NetworkInformation.IPAddressInformation[] | System.Net.NetworkInformation.IPAddressInformationCollection::CopyTo |
| 411 | 1 | A | -2 | method-level: array type: System.Net.NetworkInformation.MulticastIPAddressInformation[] | System.Net.NetworkInformation.MulticastIPAddressInformationCollection::CopyTo |
| 412 | 1 | A | -2 | method-level: generic reference-type instantiation: System.Collections.Generic.IEnumerator'1<System.Net.NetworkInformation.MulticastIPAddre... | System.Net.NetworkInformation.MulticastIPAddressInformationCollection::GetEnumerator |
| 413 | 1 | A | -2 | method-level: array type: System.Net.NetworkInformation.UnicastIPAddressInformation[] | System.Net.NetworkInformation.UnicastIPAddressInformationCollection::CopyTo |
| 414 | 1 | B | -2 | method-level: declaring reference type: declaring System.Net.NetworkInformation.SystemIPInterfaceProperties | System.Net.NetworkInformation.SystemIPInterfaceProperties::get_UnicastAddresses |
| 415 | 1 | A | -2 | method-level: primitive Interop/IpHlpApi/IpSocketAddress: Interop/IpHlpApi/IpSocketAddress | System.Net.NetworkInformation.SystemUnicastIPAddressInformation::.ctor |
| 416 | 1 | A | -2 | method-level: declaring reference type: declaring System.Net.NetworkInformation.SystemUnicastIPAddressInformation | System.Net.NetworkInformation.SystemUnicastIPAddressInformation::get_Address |
