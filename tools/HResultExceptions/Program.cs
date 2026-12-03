// Records what Marshal.GetExceptionForHR returns on the x86 CLR for every HRESULT in the families COM and the
// runtime use (lane C2 of #329, decision 0208). The browser host (demos/stage-74-executable-entry/
// hresult-exceptions.mjs) reproduces GetExceptionForHR from this table. Run it on Windows x86, where the
// messages come from the system message table in the current UI culture:
//   "C:/Program Files (x86)/dotnet/dotnet.exe" tools/HResultExceptions/bin/Release/net10.0/HResultExceptions.dll <out.json>
//
// Output: { culture, runtime, families: [high words scanned],
//           types: { "0xHHHHHHHH": [exception type full name, message(, the exception's HResult when it differs)] }
//                  for every HRESULT that isn't a COMException,
//           texts: { "0xHHHHHHHH": message } every COMException whose message isn't the bare "0xHHHHHHHH" }.
// Every other HRESULT in a scanned family is a COMException with the message "0xHHHHHHHH". A COMException's
// HResult always equals its HRESULT; the tool fails if that ever changes.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

if (Environment.Is64BitProcess) throw new InvalidOperationException("Run on the 32-bit CLR.");
int[] families = { 0x8000, 0x8001, 0x8002, 0x8003, 0x8004, 0x8007, 0x8008, 0x800A, 0x8013, 0x8019 };
var types = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
foreach (int family in families)
    for (int code = 0; code <= 0xFFFF; code++)
    {
        int hr = unchecked((int)((uint)family << 16 | (uint)code));
        Exception e = Marshal.GetExceptionForHR(hr)!;
        string key = $"0x{hr:X8}";
        if (e.GetType() != typeof(COMException))
            types[key] = e.HResult == hr ? new[] { e.GetType().FullName!, e.Message } :
                new[] { e.GetType().FullName!, e.Message, $"0x{e.HResult:X8}" };
        else if (e.HResult != hr) throw new InvalidOperationException($"COMException 0x{hr:X8} gave HResult 0x{e.HResult:X8}");
        else if (e.Message != key) texts[key] = e.Message;
    }
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    culture = CultureInfo.CurrentUICulture.Name, runtime = Environment.Version.ToString(), families, types, texts
}) + "\n");
Console.WriteLine($"{types.Count} mapped HRESULTs, {texts.Count} COMException texts");
