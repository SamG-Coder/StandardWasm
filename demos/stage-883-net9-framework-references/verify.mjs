import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { verifyManagedDemo } from "../../scripts/managed-demo-parity.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 883 (decision 0038 amendment; the WinForms trap report's two "missing -4" traps): the 10.0.10 shared framework's
// System.Text.Encodings.Web was built against .NET 9 and references System.Runtime, System.Threading and System.Memory
// 9.0.0.0. Only System.Runtime is a pure facade, so System.Threading (Volatile.Write<UnicodeRange> in
// UnicodeRanges.CreateRange, MethodDef 31) and System.Memory (MemoryExtensions.IndexOfAnyExcept<byte> in
// OptimizedInboxTextEncoder.GetIndexOfFirstByteToEncode, MethodDef 206) stayed missing (-4). A 9.0 reference with a framework
// public-key token now binds to the bundle's 10.0 assembly of the same name, as CoreCLR's TPA binder does. Volatile.Write<T>
// where T : class also lowers to stind.ref (VolatileCalls), so UnicodeRanges.BasicLatin runs.
//
// The strict parity harness runs every case in Edge: BasicLatinRange and CreatedRange match the x86 CLR; the two
// TextEncoderSettings/HtmlEncoder cases compile past the binding and stop at recorded unrelated sites (fixed-buffer
// pointer arithmetic in AllowedBmpCodePointsBitmap.AllowChar, MethodDef 194 IL 0x1B; the encoder constructor's
// PopulatePreescapedData call, 201 IL 0x71). A trapping build of the HtmlEncoder
// case then must hold no trap at either former -4 site.
const stageName = "stage-883-net9-framework-references";
await verifyManagedDemo(stageName);
const oracle = JSON.parse(readFileSync(join(root, "artifacts", stageName, "oracle.json"), "utf8"));
const compilerBytes = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
const upload = bytes => {
    const array = compiler.CreateBytes(bytes.length);
    for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
    return array;
};
const images = [oracle.assembly, ...oracle.dependencies].map(path => readFileSync(path));
const bundle = upload(Buffer.concat(images.flatMap(image => {
    const header = Buffer.alloc(4);
    header.writeUInt32LE(image.length);
    return [header, image];
})));
const encoder = oracle.cases.find(item => item.name === "FirstUtf8ToEncode");
const entry = Buffer.alloc(11);
entry.writeUInt32LE(encoder.row, 0);
entry.writeUInt32LE(3, 4);
entry.write("run", 8, "ascii");
const output = compiler.CreateBytes(1 << 24), location = compiler.CreateDiagnostic();
const warnings = compiler.CreateTrapWarnings(4096), messages = compiler.CreateBytes(1 << 20);
const length = compiler.CompileBundleTrapping(bundle, upload(entry), output, location, warnings, messages);
assert.ok(length > 0, "the HtmlEncoder case builds in trapping mode (" + length + ")");
const count = compiler.ReadWarning(warnings, 0);
const sites = Array.from({ length: count }, (_, i) => [0, 1, 2, 3, 4].map(j => compiler.ReadWarning(warnings, 1 + 6 * i + j)));
// Bundle index 5 is System.Text.Encodings.Web.
for (const site of sites)
    assert.ok(!(site[0] === 5 && (site[1] === 31 || site[1] === 206)), "no trap at a former missing -4 site: " + JSON.stringify(site));
console.log("Trapping build of FirstUtf8ToEncode: " + count + " trap(s), none at UnicodeRanges.CreateRange (31) or " +
    "OptimizedInboxTextEncoder.GetIndexOfFirstByteToEncode (206)");
