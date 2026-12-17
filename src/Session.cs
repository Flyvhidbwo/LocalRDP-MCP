using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    sealed class Session : IDisposable {
        readonly string hostExe=Path.Combine(Program.Bin,"localrdp.exe");
        Process host;
        NamedPipeServerStream pipe;
        StreamReader reader;
        StreamWriter writer;
        int child,agentPid;
        readonly StringBuilder errors=new StringBuilder();
        public bool Running => host!=null && !host.HasExited;
        public int SessionId => child;
        public bool Paused {get;set;}
        public bool Connected => Owned && pipe!=null && pipe.IsConnected;
        static int Child => Native.WTSGetChildSessionId(out var n) && n>0 ? n : 0;
        static bool Enabled => Native.WTSIsChildSessionsEnabled(out var ok) && ok;
        bool Owned => Running && child>0 && child!=Program.Sid && child!=Native.WTSGetActiveConsoleSessionId() && Child==child;
        static IntPtr Window(int pid) {
            IntPtr result=IntPtr.Zero;
            Native.EnumWindows((h,l)=>{
                Native.GetWindowThreadProcessId(h,out int p);
                if(p==pid) {
                    var c=new StringBuilder(100);
                    Native.GetClassName(h,c,c.Capacity);
                    if(c.ToString()=="LocalRDP.Host"){ result=h;return false; }
                }
                return true;
            },IntPtr.Zero);
            return result;
        }
        // A server-initiated RDP cursor change can be reflected locally when the real
        // pointer is over the viewer, even if the window is hidden or view-only.
        static bool OffScreen(IntPtr h) {
            if(h==IntPtr.Zero || !Native.GetWindowRect(h,out var r) || r.right<=r.left || r.bottom<=r.top) return false;
            int x=Native.GetSystemMetrics(76),y=Native.GetSystemMetrics(77);
            return r.right<x || r.bottom<y;
        }
        static bool Parked(IntPtr h) {
            if(!OffScreen(h) || Native.IsWindowVisible(h) || Native.IsIconic(h))return false;
            bool found=false,ok=true;
            Native.EnumChildWindows(h,(c,l)=>{
                if(!Native.GetWindowRect(c,out var rect)) {ok=false;return false;}
                if(rect.right-rect.left>=128 && rect.bottom-rect.top>=128) {
                    found=true;
                    if(!OffScreen(c)) {ok=false;return false;}
                }
                return true;
            },IntPtr.Zero);
            return found&&ok;
        }
        public bool SafeForInput => Connected && Parked(Window(host.Id));
        static void SetPreview(IntPtr h,bool show) {
            if(h==IntPtr.Zero)throw new Exception("Missing preview window.");
            if(!show && Parked(h)) return;
            if(!show && Native.IsWindowVisible(h)) {
                Native.ShowWindowAsync(h,0);
                for(int i=0;i<20 && Native.IsWindowVisible(h);i++) Thread.Sleep(25);
            }
            int pos=show?20:-28000;
            if(!Native.SetWindowPos(h,IntPtr.Zero,pos,pos,0,0,0x0015))
                throw new Exception("Could not reposition the RDP viewer.");
            if(show && !Native.ShowWindowAsync(h,4)) throw new Exception("Cannot show the RDP viewer.");
            Thread.Sleep(150);
            if(!show && !Parked(h)) throw new Exception("Viewer is not parked. Input blocked.");
        }
        object Status() {
            var h=Running ? Window(host.Id) : IntPtr.Zero;
            bool visible=h!=IntPtr.Zero && Native.IsWindowVisible(h) && !Native.IsIconic(h);
            return Bridge.State(child,agentPid,Owned,Connected,visible,Paused,Connected?"online":"disconnected",Parked(h));
        }
        public void Login(D args) {
            if(Running) throw new Exception("A host is already running.");
            using(var gate=new Mutex(false,@"Local\LocalRdpMcp.Start")) {
                try { if(!gate.WaitOne(0)) throw new Exception("Another MCP is starting a session."); } catch(AbandonedMutexException) { }
                try { Start(args); } catch {
                    CloseHost();
                    Dispose();
                    throw;
                } finally {gate.ReleaseMutex();}
            }
        }
        public object Call(string tool,D args) {
            if(tool=="desktop_status") return Status();
            if(!Owned) throw new Exception("No verified child session. No automatic login.");
            if(tool=="desktop_start") {
                if(!Connected) throw new Exception("Child agent offline. No automatic login.");
                return Status();
            }
            if(tool=="desktop_view") {
                var h=Window(host.Id);
                SetPreview(h,args.Bool("visible"));
                return Status();
            }
            if(tool=="desktop_stop") {
                if(!args.Bool("confirm") || child!=args.Num("sessionId")) throw new Exception("Confirm the current child ID and save all work first.");
                int old=child;
                if(!CloseHost()) throw new Exception("Host still active. Check the preview before trying again.");
                Dispose();
                for(int i=0;i<50 && Child==old;i++) Thread.Sleep(100);
                return Json.Result(new {closedHost=true, sessionId=old, logoffConfirmed=Child!=old});
            }
            if(Paused) throw new Exception("Desktop control paused. Resume it using the tray menu.");
            if(tool!="desktop_observe" && tool!="desktop_tree" && !SafeForInput)
                throw new Exception("RDP viewer overlaps a display or is visible. Input blocked; hide preview to continue.");
            return Request(tool,args);
        }
        void Start(D args) {
            if(Program.Elevated) throw new Exception("Run the MCP server without administrator privileges.");
            if(!Enabled) throw new Exception("Windows child sessions are disabled. See README for one-time setup.");
            if(!Native.IsActive(Program.Sid))
                throw new Exception("Start the MCP in an active Windows session.");
            if(Child!=0) throw new Exception("A child session already exists. Refusing to attach to or close it.");
            var agent=Path.Combine(Program.Bin,"ChildAgent.exe");
            if(!File.Exists(hostExe) || !File.Exists(agent)) throw new Exception("Missing host or agent in bin.");
            string nonce=Guid.NewGuid().ToString("N");
            pipe=Bridge.Listen(Program.PipeName(nonce));
            var pending=pipe.BeginWaitForConnection(null,null);
            int width=args.Num("width",1280)&~1,height=args.Num("height",800);
            string options=$"desktop --mcp-parent {Program.Pid} --hidden --no-clipboard --view-only --scale 100 --width {width} --height {height} --timeout 90 --title \"LocalRDP MCP | Read-only preview - close to hide\"";
            host=new Process {StartInfo=new ProcessStartInfo(hostExe,options) {
                UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=Program.Bin,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Json.Utf8,StandardOutputEncoding=Json.Utf8
            }};
            errors.Clear();
            host.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(errors){if(errors.Length<1000)errors.AppendLine(e.Data);}};
            int ready=0;
            const string marker="MCP_CHILD_READY=";
            host.OutputDataReceived+=(s,e)=>{
                if(e.Data!=null && e.Data.StartsWith(marker,StringComparison.Ordinal) &&
                    int.TryParse(e.Data.Substring(marker.Length),out int value) && value>0)
                    Interlocked.CompareExchange(ref ready,value,0);
            };
            host.Start();
            host.BeginOutputReadLine();host.BeginErrorReadLine();
            var watch=Stopwatch.StartNew();
            while(Volatile.Read(ref ready)==0) {
                if(!Running || watch.ElapsedMilliseconds>98000) {
                    lock(errors) throw new Exception("Child agent did not connect. Do not retry sign-in automatically. For visible controls use window_open or window_pick. "+errors.ToString().Trim());
                }
                Thread.Sleep(120);
            }
            if(ready!=Child || ready==Program.Sid || ready==Native.WTSGetActiveConsoleSessionId() || !Running)
                throw new Exception("Invalid child identity after Windows sign-in.");
            Thread.Sleep(1200);
            Desk.Log("Windows signed in, child "+ready+". Starting user agent.");
            using(var task=new AgentLaunch()) {
                task.Start(ready,nonce);
                var deadline=Stopwatch.StartNew();
                while(!pending.AsyncWaitHandle.WaitOne(150)) {
                    if(!Running || Child!=ready || deadline.ElapsedMilliseconds>22000)
                        throw new Exception("Agent failed to respond. "+task.Describe());
                }
                pipe.EndWaitForConnection(pending);
                int n=Child;
                if(n!=ready || !Running || !Bridge.GetNamedPipeClientProcessId(pipe.SafePipeHandle,out agentPid))
                    throw new Exception("Cannot verify child agent.");
                Program.CheckPeer(agentPid,n,"ChildAgent.exe");
                child=n;
                reader=Json.Reader(pipe);writer=Json.Writer(pipe);
                Request("hello",new D());
            }
            var preview=Window(host.Id);
            SetPreview(preview,false);
            Request("helloCheck",new D());
        }
        object Request(string name,D args) {
            if(!Owned || !Native.IsActive(Program.Sid) || pipe==null || !pipe.IsConnected) throw new Exception("Child connection unavailable or parent disconnected.");
            try {
                writer.WriteLine(Json.Encode(new {name,args,sessionId=child}));
                var task=reader.ReadLineAsync();
                if(!task.Wait(15000)) throw new TimeoutException("Agent response timed out; action outcome unknown.");
                var reply=Json.Decode(task.Result ?? throw new IOException("Agent disconnected."));
                if(reply.Num("sessionId")!=child || !Owned || reply.Get("result")==null)
                    throw new IOException("Child verification failed.");
                return reply["result"];
            } catch {
                pipe.Dispose();pipe=null;
                throw;
            }
        }
        bool CloseHost() {
            if(!Running) return true;
            var h=Window(host.Id);
            if(h!=IntPtr.Zero) Native.PostMessage(h,0x8000+42,IntPtr.Zero,IntPtr.Zero);
            return host.WaitForExit(6500);
        }
        public void Dispose() {
            pipe?.Dispose();pipe=null;reader=null;writer=null;
            host?.Dispose();host=null;child=0;agentPid=0;
        }
    }
    static partial class Native {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int left,top,right,bottom; }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h,EnumProc cb,IntPtr data);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    }
}
