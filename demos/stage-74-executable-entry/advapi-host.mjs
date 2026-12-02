// Issue #274, lane E of #329 (decision 0114): the decision 0083 registry for ADVAPI32 registry
// reads, answered from a documented, read-only browser registry snapshot.
//
// The snapshot holds the keys the unchanged WinForms startup reads, as an x86 process sees them
// (the WOW64 view of HKLM\SOFTWARE), and nothing else:
// - WinForms Application.GetSystemColorModeInternal (reached from Button's constructor) reads
//   HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize, value AppsUseLightTheme.
// - CoreLib TimeZoneInfo's UTC zone reads
//   HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\UTC for its display names.
// A key or value outside the snapshot is ERROR_FILE_NOT_FOUND, exactly as when Windows lacks it.
// Write access is diagnosed: the snapshot is read-only, and silently pretending to write would
// lose data.
import { nativeBytes } from "../../scripts/native-imports.mjs";

const errorSuccess = 0, errorFileNotFound = 2, errorInvalidHandle = 6, errorInvalidParameter = 87, errorMoreData = 234;
export const registryTypes = Object.freeze({ string: 1, dword: 4 });
const predefined = new Map([
    [0x80000000 | 0, "HKEY_CLASSES_ROOT"], [0x80000001 | 0, "HKEY_CURRENT_USER"], [0x80000002 | 0, "HKEY_LOCAL_MACHINE"],
    [0x80000003 | 0, "HKEY_USERS"], [0x80000005 | 0, "HKEY_CURRENT_CONFIG"]]);
// KEY_QUERY_VALUE | KEY_ENUMERATE_SUB_KEYS | KEY_NOTIFY | READ_CONTROL, plus the WOW64 view and
// MAXIMUM_ALLOWED-free bits a reader may pass. Anything else asks for write access.
const readAccess = 0x00020019 | 0x0100 | 0x0200 | 0x0001 | 0x0008 | 0x0010;

// Windows English (United States) values. The UTC zone's MUI_* indirect strings are omitted, so
// CoreLib uses the plain Std/Dlt/Display strings, which are the ones tzres.dll resolves to.
export const browserRegistrySnapshot = Object.freeze({
    "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize": {
        AppsUseLightTheme: { type: registryTypes.dword, value: 1 },
    },
    "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Time Zones\\UTC": {
        Display: { type: registryTypes.string, value: "(UTC) Coordinated Universal Time" },
        Dlt: { type: registryTypes.string, value: "Coordinated Universal Time" },
        Std: { type: registryTypes.string, value: "Coordinated Universal Time" },
    },
});

// The key paths of a snapshot, with every ancestor as an (empty) key, case-folded.
function indexSnapshot(snapshot) {
    const keys = new Map();
    for (const [path, values] of Object.entries(snapshot)) {
        const parts = path.split("\\");
        for (let i = 1; i <= parts.length; i++) {
            const prefix = parts.slice(0, i).join("\\").toUpperCase();
            if (!keys.has(prefix)) keys.set(prefix, { path: parts.slice(0, i).join("\\"), values: new Map() });
        }
        const key = keys.get(path.toUpperCase());
        for (const [name, value] of Object.entries(values)) key.values.set(name.toUpperCase(), value);
    }
    return keys;
}

// A NUL-terminated UTF-16 string at address, or null for a null pointer.
function readWide(state, address) {
    if ((address >>> 0) === 0) return null;
    const bytes = nativeBytes(state, address, 2);
    const view = new DataView(bytes.buffer);
    let text = "";
    for (let at = address >>> 0; ; at += 2) {
        if (at + 2 > bytes.length) throw Error("StandardWasm: access violation at native address " + at);
        const unit = view.getUint16(at, true);
        if (unit === 0) return text;
        text += String.fromCharCode(unit);
    }
}

// The value's bytes as RegQueryValueEx returns them: REG_SZ in UTF-16 with its terminating NUL.
function encode({ type, value }) {
    if (type === registryTypes.dword) {
        const bytes = new Uint8Array(4);
        new DataView(bytes.buffer).setUint32(0, value >>> 0, true);
        return bytes;
    }
    const bytes = new Uint8Array(2 * value.length + 2);
    const view = new DataView(bytes.buffer);
    for (let i = 0; i < value.length; i++) view.setUint16(2 * i, value.charCodeAt(i), true);
    return bytes;
}

let nextKey = 0x40000000;

export function createAdvapiRegistry({ snapshot = browserRegistrySnapshot } = {}) {
    const keys = indexSnapshot(snapshot);
    // Open handles: handle -> case-folded key path.
    const open = new Map();
    const pathOf = handle => predefined.has(handle) ? predefined.get(handle) : open.get(handle);
    const writeHandle = (state, address, value) =>
        new DataView(nativeBytes(state, address, 4).buffer).setUint32(address >>> 0, value >>> 0, true);

    return {
        // RegOpenKeyExW(hKey, lpSubKey, ulOptions, samDesired, phkResult)
        "advapi32!RegOpenKeyExW": (state, parent, subKey, options, access, result) => {
            nativeBytes(state, result, 4);
            if ((access & ~readAccess) !== 0)
                throw new Error("StandardWasm: advapi32 RegOpenKeyExW asks for write access (0x" + (access >>> 0).toString(16) +
                    ") to the read-only browser registry snapshot.");
            const base = pathOf(parent);
            if (base === undefined) { writeHandle(state, result, 0); return errorInvalidHandle; }
            const name = readWide(state, subKey);
            const path = (name ? base + "\\" + name : base).toUpperCase();
            if (!keys.has(path)) { writeHandle(state, result, 0); return errorFileNotFound; }
            // Opening a predefined key itself returns that key.
            const handle = !name && predefined.has(parent) ? parent : nextKey++;
            if (handle !== parent) open.set(handle, keys.get(path).path);
            writeHandle(state, result, handle);
            return errorSuccess;
        },
        // RegQueryValueExW(hKey, lpValueName, lpReserved, lpType, lpData, lpcbData)
        "advapi32!RegQueryValueExW": (state, handle, valueName, reserved, type, data, size) => {
            // Parameter errors and a null key leave *lpType alone. Past them Windows sets it to
            // REG_NONE (0) first, so a stale handle or a missing value reads back 0 (Stage 391).
            if ((reserved >>> 0) !== 0) return errorInvalidParameter;
            if ((data >>> 0) !== 0 && (size >>> 0) === 0) return errorInvalidParameter;
            if (handle === 0) return errorInvalidHandle;
            const setType = value => {
                if ((type >>> 0) !== 0) new DataView(nativeBytes(state, type, 4).buffer).setUint32(type >>> 0, value, true);
            };
            setType(0);
            const path = pathOf(handle);
            if (path === undefined) return errorInvalidHandle;
            const value = keys.get(path.toUpperCase())?.values.get((readWide(state, valueName) ?? "").toUpperCase());
            if (!value) return errorFileNotFound;
            const bytes = encode(value);
            setType(value.type);
            if ((size >>> 0) === 0) return errorSuccess;
            const memory = nativeBytes(state, size, 4);
            const view = new DataView(memory.buffer);
            const capacity = view.getUint32(size >>> 0, true);
            view.setUint32(size >>> 0, bytes.length, true);
            if ((data >>> 0) === 0) return errorSuccess;
            if (capacity < bytes.length) return errorMoreData;
            nativeBytes(state, data, bytes.length).set(bytes, data >>> 0);
            return errorSuccess;
        },
        // RegCloseKey(hKey): predefined keys close successfully and stay usable.
        "advapi32!RegCloseKey": (state, handle) =>
            predefined.has(handle) || open.delete(handle) ? errorSuccess : errorInvalidHandle,
        ...createEventTracing(),
    };
}

// Decision 0115: the event tracing (ETW) provider API as on a Windows machine where no trace
// session enables the launch's providers. Providers register and get a REGHANDLE, writes succeed
// with nobody listening, and the enable callback is never called, because no session exists to
// call it. Nothing written is kept. The thread's activity ID is real state.
const errorNotSupported = 50;
const eventProviderSetTraits = 2, maxEventInfo = 4;
const activityGetId = 1, activitySetId = 2, activityCreateId = 3, activityGetSetId = 4, activityCreateSetId = 5;
let nextRegistration = 0x51000001n;

function createEventTracing() {
    const registrations = new Set();
    // The launch thread's activity ID: 16 bytes, zero until set.
    let activity = new Uint8Array(16);
    const readGuid = (state, address) => nativeBytes(state, address, 16).slice(address >>> 0, (address >>> 0) + 16);
    const writeGuid = (state, address, bytes) => nativeBytes(state, address, 16).set(bytes, address >>> 0);
    // A fresh locally unique ID: random, as a version 4 GUID. Windows documents only uniqueness.
    function createGuid() {
        const bytes = crypto.getRandomValues(new Uint8Array(16));
        bytes[7] = bytes[7] & 0x0f | 0x40;
        bytes[8] = bytes[8] & 0x3f | 0x80;
        return bytes;
    }

    return {
        // EventRegister(ProviderId, EnableCallback, CallbackContext, RegHandle*)
        "advapi32!EventRegister": (state, provider, callback, context, result) => {
            if ((provider >>> 0) === 0 || (result >>> 0) === 0) return errorInvalidParameter;
            nativeBytes(state, provider, 16);
            const handle = nextRegistration++;
            registrations.add(handle);
            new DataView(nativeBytes(state, result, 8).buffer).setBigInt64(result >>> 0, handle, true);
            return errorSuccess;
        },
        "advapi32!EventUnregister": (state, handle) => registrations.delete(handle) ? errorSuccess : errorInvalidHandle,
        // No session listens, so a write to a live registration succeeds and is dropped.
        "advapi32!EventWriteTransfer": (state, handle, descriptor, activityId, relatedActivityId, count, data) =>
            registrations.has(handle) ? errorSuccess : errorInvalidHandle,
        // EventSetInformation(RegHandle, InformationClass, EventInformation, InformationLength)
        "advapi32!EventSetInformation": (state, handle, informationClass, information, length) => {
            if (!registrations.has(handle)) return errorInvalidHandle;
            if (informationClass === eventProviderSetTraits) return errorSuccess;
            if (informationClass < 0 || informationClass >= maxEventInfo) return errorNotSupported;
            throw new Error("StandardWasm: advapi32 EventSetInformation information class " + informationClass + " is not modelled.");
        },
        // EventActivityIdControl(ControlCode, ActivityId*) on the launch's only thread.
        "advapi32!EventActivityIdControl": (state, control, address) => {
            switch (control) {
                case activityGetId: writeGuid(state, address, activity); return errorSuccess;
                case activitySetId: activity = readGuid(state, address); return errorSuccess;
                case activityCreateId: writeGuid(state, address, createGuid()); return errorSuccess;
                case activityGetSetId: {
                    const next = readGuid(state, address);
                    writeGuid(state, address, activity);
                    activity = next;
                    return errorSuccess;
                }
                case activityCreateSetId: {
                    writeGuid(state, address, activity);
                    activity = createGuid();
                    return errorSuccess;
                }
                default: return errorInvalidParameter;
            }
        },
    };
}
