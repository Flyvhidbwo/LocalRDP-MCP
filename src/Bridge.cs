using System;
using System.IO;
using System.Diagnostics;
using System.IO.Pipes;
using System.Threading;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Linq;
using Microsoft.Win32.SafeHandles;

namespace LocalRdpMcp {
    // One desktop per signed-in Windows session and installation. Both ends authenticate
    // the pipe peer by Windows PID, session and executable. A remote pipe client is denied.
    static class Bridge {
        public static readonly string Name = Endpoint();
        public static string MutexName => @"Local\"+Name;
        static string Endpoint() {
            string scope=WindowsIdentity.GetCurrent().User.Value+"|"+Program.Sid+"|"+Program.Bin.ToUpperInvariant();
            using(var sha=SHA256.Create()) {
                return "LocalRdpMcp.Desk.v12."+BitConverter.ToString(sha.ComputeHash(Json.Utf8.GetBytes(scope)),0,16).Replace("-","");
            }
        }
        public static bool Present {
            get {
                if(!Mutex.TryOpenExisting(MutexName,out var m)) return false;
                m.Dispose();
                return true;
            }
        }
        public static NamedPipeServerStream Listen(string name) {
            var acl=new PipeSecurity();
            acl.SetAccessRuleProtection(true,false);
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
            return new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,65536,65536,acl);
        }
        public static int Verify(PipeStream pipe, bool fromClient) {
            int pid;
            bool good=fromClient ? GetNamedPipeClientProcessId(pipe.SafePipeHandle,out pid) : GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid);
            if(!good || pid<=0) throw new IOException("Unverified local client.");
            string file=fromClient ? "LocalRdpMcp.exe" : "LocalRdpDesk.exe";
            using(var p=Process.GetProcessById(pid)) {
                if(p.SessionId!=Program.Sid || p.HasExited ||
                  !string.Equals(p.MainModule.FileName,Path.Combine(Program.Bin,file),StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Unexpected local peer.");
            }
            return pid;
        }
        public static object State(int sessionId=0,int agent=0,bool owned=false,bool connected=false,bool visible=false,bool paused=false,string state="offline",bool parked=false) {
            bool enabled=Native.WTSIsChildSessionsEnabled(out var yes) && yes;
            int observed=Native.WTSGetChildSessionId(out var id) && id>0 ? id : 0;
            return Json.Result(new {
                enabled, elevated=Program.Elevated, parentSessionId=Program.Sid,
                parentActive=Native.IsActive(Program.Sid), remoteParent=Native.GetSystemMetrics(0x1000)!=0,
                consoleSessionId=Native.WTSGetActiveConsoleSessionId(), childSessionId=observed,
                brokerPid=state=="offline"?0:Program.Pid, state, paused, owned, connected,
                previewVisible=visible, viewerOffScreen=parked, inputReady=connected&&parked&&!paused&&Native.IsActive(Program.Sid),
                agentPid=owned?agent:0,clipboardRedirection=false,
                reuseOnly=true,
                next=connected ? (paused ? "Resume using the LocalRDP tray menu." : !parked ? "Viewer not parked. Input blocked. Hide the preview first." : "Reuse the current child. Leave it running.") :
                    "Manual sign-in only. Open bin/LocalRdpDesk.exe once. Do not repeat on authentication error.",
                apps=Program.Apps().Where(e=>File.Exists(e.Value)).Select(e=>e.Key).ToArray()
            });
        }
        [DllImport("kernel32.dll",SetLastError=true)] public static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out int pid);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int pid);
    }
}
