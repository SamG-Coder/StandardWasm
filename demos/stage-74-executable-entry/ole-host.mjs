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
    };
}
