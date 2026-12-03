// Decision 0208 (lane C2 of #329): Marshal.GetExceptionForHR without a runtime. The compiler gives CoreLib's
// Marshal.GetExceptionForHRInternal(int, IntPtr) a body (ExceptionsForHResults.cs) that asks these entries which
// exception an HRESULT becomes, then constructs it with the recorded message and HResult:
//
//   standardwasm.hresult!Kind(hr, errorInfo)  index of the exception type in the compiler's list (Types below)
//   standardwasm.hresult!Code(hr)             the exception's HResult (the HRESULT, except for 3 recorded entries)
//   standardwasm.hresult!Length(hr)           the message's UTF-16 length
//   standardwasm.hresult!Unit(hr, index)      one UTF-16 code unit of the message
//
// hresult-exceptions.json is recorded on the x86 CLR by tools/HResultExceptions (Windows, en-US). In a recorded
// family, a HRESULT the table doesn't list is a COMException whose message is "0xHHHHHHHH". These are host errors:
// an HRESULT outside the recorded families, a recorded type this list doesn't construct, and an errorInfo other
// than 0 or -1 (an IErrorInfo, which a launch doesn't model).
import recorded from "./hresult-exceptions.json" with { type: "json" };

// The compiler's ExceptionsForHResults.Types, in kind order.
const types = [
    "System.Runtime.InteropServices.COMException", "System.ArgumentException", "System.ArgumentOutOfRangeException",
    "System.InvalidCastException", "System.NullReferenceException", "System.NotImplementedException",
    "System.NotSupportedException", "System.OutOfMemoryException", "System.InvalidOperationException",
    "System.UnauthorizedAccessException", "System.IO.DirectoryNotFoundException",
    "System.IO.IOException", "System.FormatException", "System.OverflowException", "System.DivideByZeroException",
    "System.IndexOutOfRangeException", "System.PlatformNotSupportedException", "System.Exception",
    "System.SystemException", "System.OperationCanceledException"
];
const families = new Set(recorded.families);
const hex = hr => "0x" + (hr >>> 0).toString(16).toUpperCase().padStart(8, "0");

// [type, message, HResult] for an HRESULT, exactly as the x86 CLR made it.
function describe(hr) {
    const key = hex(hr);
    if (!families.has(hr >>> 16))
        throw Error("StandardWasm: Marshal.GetExceptionForHR(" + key + ") is outside the recorded HRESULT families (decision 0208)");
    const mapped = recorded.types[key];
    if (mapped) return [mapped[0], mapped[1], mapped.length > 2 ? Number.parseInt(mapped[2], 16) | 0 : hr | 0];
    return [types[0], recorded.texts[key] ?? key, hr | 0];
}

export function createHResultExceptionRegistry() {
    let last = null;
    const message = hr => {
        if (last?.hr !== (hr | 0)) last = { hr: hr | 0, description: describe(hr) };
        return last.description[1];
    };
    return {
        "standardwasm.hresult!Kind"(state, hr, errorInfo) {
            if ((errorInfo | 0) !== 0 && (errorInfo | 0) !== -1)
                throw Error("StandardWasm: Marshal.GetExceptionForHR with an IErrorInfo (0x" + (errorInfo >>> 0).toString(16) +
                    ") is not modelled (decision 0208)");
            const [type] = describe(hr);
            const kind = types.indexOf(type);
            if (kind < 0)
                throw Error("StandardWasm: Marshal.GetExceptionForHR(" + hex(hr) + ") is a " + type +
                    ", which the compiled body doesn't construct yet (decision 0208)");
            return kind;
        },
        "standardwasm.hresult!Code": (state, hr) => describe(hr)[2],
        "standardwasm.hresult!Length": (state, hr) => message(hr).length,
        "standardwasm.hresult!Unit": (state, hr, index) => message(hr).charCodeAt(index)
    };
}
