// shlwapi's IStream helpers over an IStream the guest implements (decision 0148, #448). Windows'
// shlwapi calls the stream's own vtable, so these do too, through guest-callbacks.mjs: the same path
// GDI+ uses to read a managed IStream behind Image.FromStream.
//
//   IStream_Read(stream, data, size)  Read(data, size, &read); a successful short read is E_FAIL
//   IStream_Size(stream, size*)       Stat(&statstg, STATFLAG_NONAME); *size = statstg.cbSize
//
// A stream SHCreateMemStream made in the host (memory-streams.mjs) has no callable vtable, so these
// name it as unsupported rather than reading it.

import { memoryStream } from "./memory-streams.mjs";

const pageSize = 65536;
const readSlot = 3, statSlot = 12; // IUnknown 0-2, ISequentialStream Read 3 Write 4, IStream ... Stat 12
const statstgBytes = 72, cbSizeOffset = 8; // x86 STATSTG: pwcsName, type, then cbSize at 8
const statFlagNoName = 1;
const failed = 0x80004005 | 0; // E_FAIL

export function createStreamHelpers(callbacks) {
    const scratch = new WeakMap(); // memory -> address of a 72-byte host scratch block

    function block(memory) {
        let address = scratch.get(memory);
        if (address === undefined) {
            address = memory.grow(1) * pageSize;
            scratch.set(memory, address);
        }
        return address;
    }

    function guestStream(state, stream, entry) {
        if (!(state.memory instanceof WebAssembly.Memory))
            throw Error("StandardWasm shlwapi!" + entry + " calls a guest IStream, but the host set no state.memory");
        if (memoryStream(state.memory, stream) !== undefined)
            throw Error("StandardWasm: shlwapi!" + entry + " over a host SHCreateMemStream stream is not implemented");
        return state.memory;
    }

    return {
        "shlwapi!IStream_Read"(state, stream, data, size) {
            const memory = guestStream(state, stream, "IStream_Read");
            const read = block(memory);
            new DataView(memory.buffer).setUint32(read, 0, true);
            const hr = callbacks.callVtable(memory, stream, readSlot, [data >>> 0, size >>> 0, read]);
            if (hr < 0) return hr;
            return new DataView(memory.buffer).getUint32(read, true) === (size >>> 0) ? hr : failed;
        },
        "shlwapi!IStream_Size"(state, stream, output) {
            const memory = guestStream(state, stream, "IStream_Size");
            const stat = block(memory);
            new Uint8Array(memory.buffer, stat, statstgBytes).fill(0);
            const hr = callbacks.callVtable(memory, stream, statSlot, [stat, statFlagNoName]);
            if (hr < 0) return hr;
            const view = new DataView(memory.buffer);
            const target = output >>> 0;
            if (target === 0 || target + 8 > view.byteLength)
                throw Error("StandardWasm: access violation at native address " + target + " in shlwapi!IStream_Size");
            view.setBigUint64(target, view.getBigUint64(stat + cbSizeOffset, true), true);
            return hr;
        }
    };
}
