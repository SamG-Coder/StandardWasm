import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 427 (lane E of #329, decision 0154): KERNEL32 GetFileAttributesExW and FindFirstFileExW/FindNextFileW/FindClose in
// the launch's Win32 mount, compared with the real kernel32 through the x86 CLR. The oracle runs each case in a fresh temp
// directory; each Edge case gets a fresh launch whose mount's current directory is an empty temp directory. Every case
// creates its own files with CreateFileW and deletes them.
const directory = String.raw`C:\Users\Guest\AppData\Local\Temp\stage427`;
const filesystem = { currentDirectory: directory, longPathMount: { root: directory, entries: [] } };
const prepared = prepareOracle(join(root, "demos", "stage-427-file-queries"), "Fixture", "FileQueriesFixture", "file-queries");
await verifyInEdge(prepared, ["kernel32"], "KERNEL32 file query results", { filesystem });
