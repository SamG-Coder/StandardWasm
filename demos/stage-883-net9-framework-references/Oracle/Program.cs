using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using TextEncodersWeb;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.BasicLatinRange, Probe.CreatedRange, Probe.SettingsCodePoints, Probe.FirstUtf8ToEncode];
// Past the binding, these stop strictly at recorded unrelated sites (bundle index 5 is System.Text.Encodings.Web): pointer
// arithmetic over AllowedBmpCodePointsBitmap.AllowChar's fixed buffer (MethodDef 194, IL 0x1B), and the
// OptimizedInboxTextEncoder constructor's call to AsciiPreescapedData.PopulatePreescapedData (MethodDef 201, IL 0x71).
var stops = new System.Collections.Generic.Dictionary<string, int[]>
{
    ["SettingsCodePoints"] = [5, 194, 27], ["FirstUtf8ToEncode"] = [5, 201, 113],
};
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { "System.Runtime.dll", "System.Memory.dll", "System.Threading.dll", "System.Runtime.Intrinsics.dll",
        "System.Text.Encodings.Web.dll", "System.Private.CoreLib.dll" }.Select(n => Path.Combine(runtime, n)),
    cases = checks.Select(run => new
    {
        name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = false,
        rejection = stops.TryGetValue(run.Method.Name, out var stop) ? new { status = -2, location = stop } : null,
    }),
}));
