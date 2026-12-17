using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    static class Agent {
        static string frame;
        static IntPtr foreground;
        static bool focusOnly;
        static Size size;
        static DateTime expires;
        static Dictionary<string,Tuple<IntPtr,int>> windows=new Dictionary<string,Tuple<IntPtr,int>>();
        static Size ScreenSize => new Size(Native.GetSystemMetrics(0),Native.GetSystemMetrics(1));
        static void Guard() {
            int console=Native.WTSGetActiveConsoleSessionId();
            if(Program.Sid<=0 || console<=0 || console==Program.Sid || Program.Elevated)
                throw new Exception("Refusing input outside a non-console, non-elevated session.");
            var d=Native.OpenInputDesktop(0,false,1);
            if(d==IntPtr.Zero) throw new Exception("Input desktop unavailable.");
            try {
                var name=new StringBuilder(100);
                if(!Native.GetUserObjectInformation(d,2,name,200,out _) || !name.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Secure or unknown desktop. Stopped.");
            } finally { Native.CloseDesktop(d); }
        }
        public static int Run(int serverPid,int parent,string nonce) {
            if(Program.Sid<=0 || Program.Sid==parent || parent<=0 || Program.Sid==Native.WTSGetActiveConsoleSessionId()) return 3;
            using(var pipe=new NamedPipeClientStream(".",Program.PipeName(nonce),PipeDirection.InOut,PipeOptions.None,TokenImpersonationLevel.Identification)) {
                pipe.Connect(8000);
                if(!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle,out int pid) || pid!=serverPid) return 4;
                Program.CheckPeer(pid,parent,"LocalRdpDesk.exe");
                using(var reader=Json.Reader(pipe))
                using(var writer=Json.Writer(pipe)) {
                    bool ready=false;
                    string line;
                    while((line=reader.ReadLine())!=null) {
                        var req=Json.Decode(line);
                        if(req.Num("sessionId")!=Program.Sid || parent==Program.Sid) return 5;
                        var name=req.Str("name");
                        object result;
                        try {
                            if(!ready) {
                                if(name!="hello") return 6;
                                ready=true;
                                result=Json.Result(new{verified=true});
                            } else if(name=="helloCheck") {
                                result=Json.Result(new{verified=true});
                            } else {
                                var args=(D)req["args"];
                                Catalog.Validate(name,args);
                                Guard();
                                result=Call(name,args);
                            }
                        } catch(Exception e) {frame=null;result=Json.Error(e.Message);}
                        writer.WriteLine(Json.Encode(new{sessionId=Program.Sid,result}));
                    }
                }
            }
            return 0;
        }
        static object Call(string name,D a) {
            if(name=="desktop_observe" || name=="desktop_tree") {
                Thread.Sleep(a.Num("waitMs"));
                Guard();
                return Observe(name=="desktop_tree",a.Num("limit",100),a.Str("window"));
            }
            if(name=="desktop_launch") {
                frame=null;
                var app=a.Str("app");
                if(!Program.Apps().TryGetValue(app,out var path) || !File.Exists(path)) throw new Exception("Unknown or unavailable app. See desktop_status and apps.json.");
                var start=new ProcessStartInfo(path,app.Equals("testpad",StringComparison.OrdinalIgnoreCase)?(a.Bool("autoCloseTest")?"--testpad-check":"--testpad"):"") {
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)
                };
                using(var p=Process.Start(start)) {
                    int pid=p.Id;
                    Thread.Sleep(350);
                    if(!p.HasExited && p.SessionId!=Program.Sid) throw new Exception("App left the child. No input sent.");
                    return Json.Result(new{startedPid=pid,launcherExited=p.HasExited,check="Observe the new child window before input."});
                }
            }
            var token=frame;frame=null;
            if(token==null || token!=a.Str("frame") || DateTime.UtcNow>expires || ScreenSize!=size || Native.GetForegroundWindow()!=foreground)
                throw new Exception("Stale frame or changed foreground. Call desktop_tree or desktop_observe again.");
            if(focusOnly && name!="desktop_focus")
                throw new Exception("Read-only background frame. Verify foreground with a new observation before input.");
            switch(name) {
                case "desktop_focus":
                    if(!windows.TryGetValue(a.Str("window"),out var entry)) throw new Exception("Unknown child window.");
                    var h=entry.Item1;
                    Native.GetWindowThreadProcessId(h,out int target);
                    if(target!=entry.Item2 || !Native.IsWindowVisible(h)) throw new Exception("Window changed.");
                    if(Native.IsIconic(h)) Native.ShowWindowAsync(h,9);
                    Native.SetForegroundWindow(h);
                    Thread.Sleep(150);
                    if(Native.GetForegroundWindow()!=h) throw new Exception("Windows refused focus. Observe and click the child taskbar.");
                    break;
                case "desktop_pointer": Input.Pointer(a,size); break;
                case "desktop_type":
                case "desktop_key":
                    if(foreground==IntPtr.Zero) throw new Exception("No active child window.");
                    if(name=="desktop_type") Input.Type(a.Str("text"),foreground); else Input.Key(a.Str("keys"));
                    break;
                default:throw new Exception("Unknown agent operation.");
            }
            Thread.Sleep(100);
            Native.GetCursorPos(out Point cursor);
            return Json.Result(new{sent=true,sessionId=Program.Sid,cursor=new{x=cursor.X,y=cursor.Y},next="desktop_observe"});
        }
        static string Id(IntPtr h) => h.ToInt64().ToString("X");
        static object Observe(bool textOnly,int limit,string window) {
            frame=null;focusOnly=false;
            foreground=Native.GetForegroundWindow();
            size=ScreenSize;
            if(size.Width<1 || size.Height<1 || size.Width>8192 || size.Height>8192 || (long)size.Width*size.Height>12000000)
                throw new Exception("Unsupported screen size. Resize preview to 1280x800.");
            var visible=new List<object>();windows.Clear();
            Native.EnumWindows((h,l)=>{
                if(!Native.IsWindowVisible(h)) return true;
                var title=new StringBuilder(201);
                Native.GetWindowText(h,title,title.Capacity);
                if(title.Length==0 && h!=foreground) return true;
                Native.GetWindowThreadProcessId(h,out int pid);
                Native.GetWindowRect(h,out var r);
                string key=Id(h);
                windows[key]=Tuple.Create(h,pid);
                visible.Add(new{id=key,title=title.ToString(),pid,minimized=Native.IsIconic(h),x=r.left,y=r.top,width=r.right-r.left,height=r.bottom-r.top});
                return visible.Count<60;
            },IntPtr.Zero);
            Native.GetCursorPos(out Point cursor);
            if(textOnly) {
                var inspected=foreground;
                if(window.Length>0) {
                    if(!windows.TryGetValue(window,out var selected)) throw new Exception("No such visible window in this child.");
                    inspected=selected.Item1;
                    Native.GetWindowThreadProcessId(inspected,out int actual);
                    if(actual!=selected.Item2 || !Native.IsWindowVisible(inspected)) throw new Exception("Window changed. Observe again.");
                }
                focusOnly=inspected!=foreground;
                var tree=ChildTree.Read(inspected,limit);
                Guard();
                if(foreground!=Native.GetForegroundWindow() || size!=ScreenSize) throw new Exception("Foreground changed. Call desktop_tree again.");
                frame=Guid.NewGuid().ToString("N");expires=DateTime.UtcNow.AddSeconds(120);
                return Json.Result(new {sessionId=Program.Sid,frame,width=size.Width,height=size.Height,
                    cursor=new{x=cursor.X,y=cursor.Y},foreground=Id(foreground),inspected=Id(inspected),focusOnly,windows=visible,tree});
            }
            string b64,mime;
            using(var bmp=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb))
            using(var stream=new MemoryStream()) {
                using(var g=Graphics.FromImage(bmp)) g.CopyFromScreen(0,0,0,0,size,CopyPixelOperation.SourceCopy);
                bmp.Save(stream,ImageFormat.Png);mime="image/png";
                if(stream.Length>1800000) {
                    stream.SetLength(0);stream.Position=0;
                    bmp.Save(stream,ImageFormat.Jpeg);mime="image/jpeg";
                }
                b64=Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length);
            }
            if(foreground!=Native.GetForegroundWindow() || ScreenSize!=size) throw new Exception("Window changed during screenshot; observe again.");
            frame=Guid.NewGuid().ToString("N"); expires=DateTime.UtcNow.AddSeconds(120);
            var meta=new {sessionId=Program.Sid,frame,width=size.Width,height=size.Height,cursor=new{x=cursor.X,y=cursor.Y},foreground=Id(foreground),windows=visible};
            return new {content=new object[]{Json.Text(Json.Encode(meta)),new{type="image",mimeType=mime,data=b64}},isError=false};
        }
    }
    static partial class Native {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left,top,right,bottom; }
        [DllImport("kernel32.dll")] public static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int pid);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool GetUserObjectInformation(IntPtr h,int index,StringBuilder text,int size,out int need);
        [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr d);
    }
}
