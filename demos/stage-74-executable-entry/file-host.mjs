// Issue #274, lane E of #329 (decision 0119): the decision 0083 registry for KERNEL32 files in the
// launch's Win32 mount (long-path-host.mjs), with the declarations CoreLib's FileStream and
// SafeFileHandle use. Unchanged WinForms reaches them from Application.EnableVisualStyles, which
// copies its visual styles manifest to a temp file before creating an activation context.
//
// Files live in the mount's in-memory tree: a file node holds its bytes (node.data, the first
// node.size of them), and node.opens the open handles. Open handles live in the launch's kernel
// handle table (thread-handle-host.mjs), so CloseHandle from any declaration closes them. Each
// rule below was recorded against Windows x86 in Stage 393.
import { nativeBytes } from "../../scripts/native-imports.mjs";
import { kernelHandleTable } from "./thread-handle-host.mjs";
import { createFilePathHost, launchMount, resolveMountPath } from "./long-path-host.mjs";
import { resolveFullPath } from "./full-path-host.mjs";
import { readPath } from "./win32-path-input.mjs";
import { foldWin32Name as fold } from "./win32-upcase.mjs";

const fileNotFound = 2, pathNotFound = 3, accessDenied = 5, invalidHandle = 6, notSupported = 50, fileExists = 80;
const invalidParameter = 87, invalidName = 123, alreadyExists = 183, badLength = 24, handleEof = 38;
const invalidHandleValue = -1;
const genericRead = 0x80000000, genericWrite = 0x40000000, genericAll = 0x10000000, deleteAccess = 0x10000;
const readData = 0x1, writeData = 0x2, appendData = 0x4;
const shareRead = 1, shareWrite = 2, shareDelete = 4;
const createNew = 1, createAlways = 2, openExisting = 3, openAlways = 4, truncateExisting = 5;
// Flags whose behavior the mount does not model. Everything else in dwFlagsAndAttributes is a
// file attribute or a caching hint (write-through, no buffering, sequential or random access,
// security quality of service), none of which changes what a single-thread launch observes.
const overlappedFlag = 0x40000000, deleteOnClose = 0x04000000, backupSemantics = 0x02000000, openReparsePoint = 0x00200000;
const fileStandardInfo = 1, fileEndOfFileInfo = 6;
const fileTypeDisk = 1, fileTypeUnknown = 0;
const cluster = 4096;

function unsupported(entry, what) {
    return new Error("StandardWasm: kernel32 " + entry + " " + what + " is not modelled by the launch's Win32 mount.");
}

// filesystem: the launch's platform.win32FileSystem ({ currentDirectory, longPathMount? }). Without
// one the launch has no files, and every entry fails with ERROR_NOT_SUPPORTED, as DeleteFileW and
// GetLongPathNameW already do (Stage 325).
export function createFileRegistry({ filesystem } = {}) {
    const mountOf = state => filesystem ? launchMount(state.memory, filesystem) : undefined;
    const pathHosts = new WeakMap();
    const fail = (state, error, result = 0) => { state.system = error; return result; };

    // The open file a handle names, or undefined (pseudo handles and other objects included).
    const fileOf = (state, handle) => {
        const object = kernelHandleTable(state.memory).get(handle);
        return object?.kind === "file" && !object.closed ? object : undefined;
    };

    function grow(node, size) {
        if (size > node.data.length) {
            const data = new Uint8Array(Math.max(size, 2 * node.data.length, 64));
            data.set(node.data.subarray(0, node.size));
            node.data = data;
        } else if (size > node.size) node.data.fill(0, node.size, size);
        node.size = size;
    }

    function resize(node, size) {
        if (size > node.size) grow(node, size);
        else node.size = size;
    }

    // The byte offset an OVERLAPPED selects, or the handle's file pointer without one.
    function offsetOf(state, open, overlapped) {
        if ((overlapped >>> 0) === 0) return open.position;
        const view = new DataView(nativeBytes(state, overlapped, 20).buffer);
        return view.getUint32((overlapped >>> 0) + 8, true) + view.getUint32((overlapped >>> 0) + 12, true) * 2 ** 32;
    }

    // Completes a synchronous transfer: the count output, and an OVERLAPPED's status and count.
    function complete(state, count, overlapped, transferred, status = 0) {
        if ((count >>> 0) !== 0) new DataView(nativeBytes(state, count, 4).buffer).setInt32(count >>> 0, transferred, true);
        if ((overlapped >>> 0) !== 0) {
            const view = new DataView(nativeBytes(state, overlapped, 20).buffer);
            view.setUint32(overlapped >>> 0, status, true);
            view.setUint32((overlapped >>> 0) + 4, transferred, true);
        }
    }

    return {
        // CreateFileW(lpFileName, dwDesiredAccess, dwShareMode, lpSecurityAttributes,
        //             dwCreationDisposition, dwFlagsAndAttributes, hTemplateFile)
        "kernel32!CreateFileW": (state, name, access, share, attributes, disposition, flags, template) => {
            const mount = mountOf(state);
            if (!mount) return fail(state, notSupported, invalidHandleValue);
            if ((attributes >>> 0) !== 0) {
                const view = new DataView(nativeBytes(state, attributes, 12).buffer);
                // Inheritance has no observable effect in a launch without child processes.
                if (view.getUint32((attributes >>> 0) + 4, true) !== 0) throw unsupported("CreateFileW", "with a security descriptor");
            }
            if ((template >>> 0) !== 0) throw unsupported("CreateFileW", "with a template file");
            if (flags & overlappedFlag) throw unsupported("CreateFileW", "with FILE_FLAG_OVERLAPPED (asynchronous I/O)");
            if (flags & deleteOnClose) throw unsupported("CreateFileW", "with FILE_FLAG_DELETE_ON_CLOSE");
            if (flags & (backupSemantics | openReparsePoint)) throw unsupported("CreateFileW", "opening directories or reparse points");
            const rights = access >>> 0;
            const read = (rights & (genericRead | genericAll | readData)) !== 0;
            const write = (rights & (genericWrite | genericAll | writeData | appendData)) !== 0;
            const remove = (rights & (genericAll | deleteAccess)) !== 0;
            if ((share & ~(shareRead | shareWrite | shareDelete)) !== 0 || disposition < createNew || disposition > truncateExisting ||
                (disposition === truncateExisting && !write)) return fail(state, invalidParameter, invalidHandleValue);

            const input = readPath(new DataView(state.memory.buffer), name >>> 0);
            if (input.error) return fail(state, input.error, invalidHandleValue);
            const separator = Math.max(input.path.lastIndexOf("\\"), input.path.lastIndexOf("/"));
            const leaf = input.path.slice(separator + 1);
            if (/[*?<>|"]/u.test(leaf)) return fail(state, invalidName, invalidHandleValue);
            const absolute = resolveFullPath(input.path, filesystem.currentDirectory);
            if (absolute.error) return fail(state, absolute.error, invalidHandleValue);
            const full = absolute.result;
            // A directory, the mount root and its ancestors included, cannot be opened as a file.
            const target = resolveMountPath(full, mount);
            if (!target.error && target.node.children) return fail(state, accessDenied, invalidHandleValue);
            const cut = full.lastIndexOf("\\");
            const parentPath = full.slice(0, cut) + (cut === 2 ? "\\" : ""), fileName = full.slice(cut + 1);
            if (!fileName) return fail(state, accessDenied, invalidHandleValue); // a directory
            const parent = resolveMountPath(parentPath, mount);
            if (parent.error || !parent.node.children) return fail(state, pathNotFound, invalidHandleValue);
            let node = parent.node.children.get(fold(fileName));
            if (node?.children) return fail(state, accessDenied, invalidHandleValue);

            let lastError = 0;
            if (node) {
                if (disposition === createNew) return fail(state, fileExists, invalidHandleValue);
                if (write && node.readOnly) return fail(state, accessDenied, invalidHandleValue);
                node.data ??= new Uint8Array(0);
                node.size ??= 0;
                node.opens ??= new Set();
                // Each open must allow what the others do, and they must allow what it asks for.
                for (const other of node.opens)
                    if ((read && !(other.share & shareRead)) || (write && !(other.share & shareWrite)) ||
                        (remove && !(other.share & shareDelete)) || (other.read && !(share & shareRead)) ||
                        (other.write && !(share & shareWrite)) || (other.remove && !(share & shareDelete)))
                        return fail(state, 32, invalidHandleValue);
                if (disposition === createAlways || disposition === truncateExisting) node.size = 0;
                if (disposition === createAlways || disposition === openAlways) lastError = alreadyExists;
            } else {
                if (disposition === openExisting || disposition === truncateExisting) return fail(state, fileNotFound, invalidHandleValue);
                node = { name: fileName, readOnly: false, data: new Uint8Array(0), size: 0, opens: new Set() };
                parent.node.children.set(fold(fileName), node);
            }
            const open = { kind: "file", node, read, write, remove, share, position: 0, closed: false,
                close() { this.closed = true; node.opens.delete(this); } };
            const handle = kernelHandleTable(state.memory).add(open);
            if (handle === 0) return fail(state, 8, invalidHandleValue);
            node.opens.add(open);
            state.system = lastError;
            return handle;
        },

        // WriteFile(hFile, lpBuffer, nNumberOfBytesToWrite, lpNumberOfBytesWritten, lpOverlapped)
        "kernel32!WriteFile": (state, handle, buffer, length, count, overlapped) => {
            const open = fileOf(state, handle);
            if (!open) return fail(state, invalidHandle);
            if (!open.write) return fail(state, accessDenied);
            const offset = offsetOf(state, open, overlapped), size = length >>> 0;
            const source = size ? nativeBytes(state, buffer, size).subarray(buffer >>> 0, (buffer >>> 0) + size) : new Uint8Array(0);
            if (offset + size > open.node.size) grow(open.node, offset + size);
            open.node.data.set(source, offset);
            open.position = offset + size;
            complete(state, count, overlapped, size);
            return 1;
        },

        // ReadFile(hFile, lpBuffer, nNumberOfBytesToRead, lpNumberOfBytesRead, lpOverlapped). With an
        // OVERLAPPED, a read at or past the end fails with ERROR_HANDLE_EOF; without one it reads 0 bytes.
        "kernel32!ReadFile": (state, handle, buffer, length, count, overlapped) => {
            const open = fileOf(state, handle);
            if (!open) return fail(state, invalidHandle);
            if (!open.read) return fail(state, accessDenied);
            const offset = offsetOf(state, open, overlapped);
            const available = Math.max(0, Math.min(length >>> 0, open.node.size - offset));
            if (available === 0 && (overlapped >>> 0) !== 0 && (length >>> 0) !== 0) {
                complete(state, count, overlapped, 0, 0xc0000011); // STATUS_END_OF_FILE
                return fail(state, handleEof);
            }
            if (available) nativeBytes(state, buffer, available).set(open.node.data.subarray(offset, offset + available), buffer >>> 0);
            open.position = offset + available;
            complete(state, count, overlapped, available);
            return 1;
        },

        "kernel32!GetFileType": (state, handle) => fileOf(state, handle) ? fileTypeDisk : fail(state, invalidHandle, fileTypeUnknown),

        // Nothing is buffered between the launch and its mount, but the access check stays.
        "kernel32!FlushFileBuffers": (state, handle) => {
            const open = fileOf(state, handle);
            if (!open) return fail(state, invalidHandle);
            return open.write ? 1 : fail(state, accessDenied);
        },

        // FILE_STANDARD_INFO: AllocationSize (EndOfFile rounded up to 4 KiB clusters, the NTFS
        // default), EndOfFile, NumberOfLinks (0 once deleted), DeletePending and Directory.
        "kernel32!GetFileInformationByHandleEx": (state, handle, infoClass, info, size) => {
            const open = fileOf(state, handle);
            if (!open) return fail(state, invalidHandle);
            if (infoClass !== fileStandardInfo) throw unsupported("GetFileInformationByHandleEx", "information class " + infoClass);
            if ((size >>> 0) < 24) return fail(state, badLength);
            const view = new DataView(nativeBytes(state, info, 24).buffer);
            const at = info >>> 0, end = open.node.size;
            view.setBigInt64(at, BigInt(Math.ceil(end / cluster) * cluster), true);
            view.setBigInt64(at + 8, BigInt(end), true);
            view.setUint32(at + 16, open.node.deleted ? 0 : 1, true);
            view.setUint8(at + 20, open.node.deleted ? 1 : 0);
            view.setUint8(at + 21, 0);
            return 1;
        },

        // FileEndOfFileInfo extends with zeros or truncates. It needs write access.
        "kernel32!SetFileInformationByHandle": (state, handle, infoClass, info, size) => {
            const open = fileOf(state, handle);
            if (!open) return fail(state, invalidHandle);
            if (infoClass !== fileEndOfFileInfo) throw unsupported("SetFileInformationByHandle", "information class " + infoClass);
            if ((size >>> 0) < 8) return fail(state, badLength);
            if (!open.write) return fail(state, accessDenied);
            const end = new DataView(nativeBytes(state, info, 8).buffer).getBigInt64(info >>> 0, true);
            if (end < 0n || end > 0x7fffffffn) throw unsupported("SetFileInformationByHandle", "with an end of file of " + end);
            resize(open.node, Number(end));
            return 1;
        },

        // The CoreLib DeleteFileW shares the USER32-era binding's mount and rules (Stage 325).
        "kernel32!DeleteFileW": (state, name) => {
            if (!pathHosts.has(state)) pathHosts.set(state, createFilePathHost(state.memory, filesystem, state));
            return pathHosts.get(state).deleteFileW(name);
        },
    };
}
