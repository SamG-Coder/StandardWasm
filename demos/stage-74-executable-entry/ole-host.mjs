// Issue #274, lane E of #329: the decision 0083 registry for OLE32 apartment initialization.
//
// One launch has one thread. Its COM apartment starts as the CLR leaves it before Main runs:
// "sta" for an [STAThread] Main (WinForms), "mta" otherwise. That initialization belongs to the
// runtime and is never undone. OleInitialize then follows Windows:
// - In an MTA it fails with RPC_E_CHANGED_MODE and initializes nothing.
// - Otherwise the first OLE initialization on the thread reports S_OK, even though the runtime
//   already initialized the STA, and a nested one S_FALSE. Stage 390 records both on Windows.
// - A reserved pointer other than NULL is E_INVALIDARG.
// OleUninitialize undoes one successful OleInitialize. One without a matching OleInitialize is
// diagnosed, because Windows would uninitialize the runtime's own apartment.
import { nativeBytes } from "../../scripts/native-imports.mjs";

const sOk = 0, sFalse = 1, eInvalidArg = 0x80070057 | 0, rpcChangedMode = 0x80010106 | 0;

export function createOleRegistry({ apartment = "sta" } = {}) {
    if (apartment !== "sta" && apartment !== "mta") throw new TypeError("The launch apartment must be \"sta\" or \"mta\".");
    let oleInitializations = 0;
    return {
        "ole32!OleInitialize": (state, reserved) => {
            if ((reserved >>> 0) !== 0) return eInvalidArg;
            if (apartment === "mta") return rpcChangedMode;
            return oleInitializations++ === 0 ? sOk : sFalse;
        },
        "ole32!OleUninitialize": () => {
            if (oleInitializations === 0)
                throw new Error("StandardWasm: ole32 OleUninitialize without a matching OleInitialize on the launch's thread.");
            oleInitializations--;
        },
        // Decision 0129 (Stage 415): CoCreateGuid, behind Guid.NewGuid on Windows. Windows makes a
        // random version 4 GUID (RFC 4122 variant); so does the launch, from crypto.getRandomValues.
        // A null output is E_INVALIDARG.
        "ole32!CoCreateGuid": (state, guid) => {
            if ((guid >>> 0) === 0) return eInvalidArg;
            const bytes = crypto.getRandomValues(new Uint8Array(16));
            bytes[7] = bytes[7] & 0x0f | 0x40; // Data3's top nibble: version 4 (little-endian high byte)
            bytes[8] = bytes[8] & 0x3f | 0x80; // Data4[0]'s top bits: variant 10
            nativeBytes(state, guid, 16).set(bytes, guid >>> 0);
            return sOk;
        },
    };
}
