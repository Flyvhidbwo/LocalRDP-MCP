using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Threading;
using System.Security.Principal;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    // The stdio endpoint has no path that launches a Remote Desktop connection.
    // Unloading Codex ends this client only. A sign-in always begins at the tray application.
    sealed class DesktopClient {
        readonly WindowMode local=new WindowMode();
        public object Call(string tool,D args) {
            if(tool.StartsWith("window_",StringComparison.Ordinal)) {
                if((Bridge.Present || (Native.WTSGetChildSessionId(out int existing) && existing>0)) && tool!="window_release")
                    throw new Exception("The RDP tray is running. Foreground window tools disabled. Use desktop_*.");
                return local.Call(tool,args);
            }
            if(!Bridge.Present) {
                if(tool=="desktop_status") return Bridge.State();
                throw new Exception("No signed-in LocalRDP tray. No new login initiated. Open bin/LocalRdpDesk.exe manually once.");
            }
            if(Program.Elevated || Program.Sid<1 || !Native.IsActive(Program.Sid)) throw new Exception("Requires an active non-elevated user session.");
            if(tool!="desktop_status" && local.Selected) throw new Exception("Release your selected local window first.");
            if(tool=="desktop_acquire") {
                var sw=Stopwatch.StartNew();
                for(;;) {
                    D result=Send(tool,args);
                    if(result.Bool("isError") || Json.Decode(((D)((object[])result["content"])[0]).Str("text")).Bool("granted")) return result;
                    int remaining=args.Num("waitMs")-(int)sw.ElapsedMilliseconds;
                    if(remaining<=0) return result;
                    Thread.Sleep(Math.Min(remaining,350));
                }
            }
            if(tool!="desktop_status" && tool!="desktop_stop" && tool!="desktop_observe" && tool!="desktop_tree" && tool!="desktop_release" && tool!="desktop_start") {
                var state=(D)Send("desktop_status",new D());
                var items=(object[])state["content"];
                var status=Json.Decode(((D)items[0]).Str("text"));
                if(!status.ContainsKey("viewerOffScreen") || (tool!="desktop_view" && !status.Bool("inputReady")))
                    throw new Exception("Preview guard is not ready. Input disabled. Check the tray status.");
            }
            return Send(tool,args);
        }
        static D Send(string tool,D args) {
            using(var pipe=new NamedPipeClientStream(".",Bridge.Name,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)) {
                try { pipe.Connect(4500); }
                catch(TimeoutException) { throw new Exception("The tray is busy or waiting for Windows sign-in. No new login initiated."); }
                Bridge.Verify(pipe,false);
                using(var output=Json.Writer(pipe))
                using(var input=Json.Reader(pipe)) {
                    output.WriteLine(Json.Encode(new {tool,args}));
                    var task=input.ReadLineAsync();
                    if(!task.Wait(24000)) throw new TimeoutException("Tray response timed out; do not repeat an action without checking.");
                    return Json.Decode(task.Result ?? throw new IOException("Tray disconnected."));
                }
            }
        }
    }
}
