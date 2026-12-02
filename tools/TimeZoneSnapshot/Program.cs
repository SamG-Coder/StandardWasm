using Microsoft.Win32;
using System.Text.Json;

// Captures Windows' time zone data (lane E of #329, decision 0155, Stage 491): every key under
// HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones with its Display, Std and Dlt strings, its TZI
// (REG_TZI_FORMAT, 44 bytes) and its Dynamic DST subkey (FirstEntry, LastEntry and one TZI per year). MUI_* indirect
// strings are left out, as decision 0113 does for UTC, so CoreLib uses the plain strings tzres.dll resolves to on an
// English (United States) install. The registry is only read. It also records the IANA -> Windows key mapping (CLDR
// windowsZones, territory 001) as Windows' own ICU answers TimeZoneInfo.TryConvertIanaIdToWindowsId, for every IANA id in
// a list (one per line; Node's Intl.supportedValuesOf("timeZone") supplies it). The output is deterministic: keys and
// values sorted ordinally, binary values as lower-case hex. Run it on Windows:
//   node -e "console.log(Intl.supportedValuesOf('timeZone').join('\n'))" > iana.txt
//   dotnet run --project tools/TimeZoneSnapshot -- demos/stage-74-executable-entry/time-zones.json iana.txt
// The source Windows build (CurrentBuild.UBR and DisplayVersion) is recorded in the file and in decision 0155.
if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Run TimeZoneSnapshot on Windows.");
string output = args.Length == 2 ? args[0] : throw new ArgumentException("Usage: TimeZoneSnapshot <output.json> <iana-ids.txt>");
// Intl.supportedValuesOf leaves out UTC itself, which a browser pinned to UTC reports, so it is always added.
string[] ianaIds = File.ReadAllLines(args[1]).Select(line => line.Trim()).Where(line => line.Length > 0)
    .Concat(new[] { "UTC", "Etc/UTC" }).Distinct().ToArray();

using RegistryKey version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")!;
using RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones")!;

static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

var zones = new SortedDictionary<string, object>(StringComparer.Ordinal);
foreach (string name in root.GetSubKeyNames().OrderBy(n => n, StringComparer.Ordinal))
{
    using RegistryKey zone = root.OpenSubKey(name)!;
    var entry = new SortedDictionary<string, object>(StringComparer.Ordinal)
    {
        ["Display"] = (string)zone.GetValue("Display")!,
        ["Std"] = (string)zone.GetValue("Std")!,
        ["Dlt"] = (string)zone.GetValue("Dlt")!,
        ["TZI"] = Hex((byte[])zone.GetValue("TZI")!),
    };
    using RegistryKey? dynamic = zone.OpenSubKey("Dynamic DST");
    if (dynamic is not null)
    {
        var years = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (string value in dynamic.GetValueNames().OrderBy(n => n, StringComparer.Ordinal))
            years[value] = dynamic.GetValueKind(value) == RegistryValueKind.DWord ? (int)dynamic.GetValue(value)! : Hex((byte[])dynamic.GetValue(value)!);
        entry["Dynamic DST"] = years;
    }
    zones[name] = entry;
}

var ianaToWindows = new SortedDictionary<string, string>(StringComparer.Ordinal);
foreach (string iana in ianaIds)
    if (TimeZoneInfo.TryConvertIanaIdToWindowsId(iana, out string? windows) && zones.ContainsKey(windows!)) ianaToWindows[iana] = windows!;

var snapshot = new
{
    source = new
    {
        windows = (string)version.GetValue("ProductName")!,
        displayVersion = (string?)version.GetValue("DisplayVersion"),
        build = (string)version.GetValue("CurrentBuild")! + "." + (int)version.GetValue("UBR")!,
    },
    ianaToWindows,
    zones,
};
File.WriteAllText(output, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
Console.WriteLine($"Captured {zones.Count} time zones and {ianaToWindows.Count} IANA mappings from Windows build {snapshot.source.build} into {output}.");
