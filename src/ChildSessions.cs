// Standalone, optional one-time Windows setting. Never launched by the MCP server.
using System;
using System.Runtime.InteropServices;
using System.Reflection;
[assembly: AssemblyTitle("LocalRDP MCP - Windows child session setup")]
[assembly: AssemblyDescription("Enable or disable local Windows RDP child sessions")]
internal static class ChildSessions {
    [DllImport("wtsapi32.dll", SetLastError=true)]
    static extern bool WTSEnableChildSessions(bool enabled);
    [DllImport("wtsapi32.dll", SetLastError=true)]
    static extern bool WTSIsChildSessionsEnabled(out bool enabled);
    [DllImport("wtsapi32.dll", SetLastError=true)]
    static extern bool WTSGetChildSessionId(out uint id);

    static int Main(string[] args) {
        if (args.Length != 1 || (args[0] != "enable" && args[0] != "disable" && args[0] != "status")) {
            Console.Error.WriteLine("ChildSessions.exe status | enable | disable");
            return 2;
        }
        bool enabled;
        if (!WTSIsChildSessionsEnabled(out enabled)) return Marshal.GetLastWin32Error();
        if (args[0] == "status") {
            Console.WriteLine("ChildSessionsEnabled=" + enabled);
            return enabled ? 0 : 1;
        }
        bool want = args[0] == "enable";
        if (enabled == want) return 0;
        uint id;
        if (!want && WTSGetChildSessionId(out id) && id > 0 && id != uint.MaxValue) return 170;
        if (!WTSEnableChildSessions(want)) return Marshal.GetLastWin32Error();
        if (!WTSIsChildSessionsEnabled(out enabled) || enabled != want) return 1;
        return 0;
    }
}
