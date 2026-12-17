using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace LocalRdpMcp {
    // Read-only UIA. A stalled provider cannot block the agent pipe permanently.
    // Only one provider traversal may be outstanding, even after a timeout.
    static class ChildTree {
        static Task<object> pending;
        static readonly HashSet<string> blocked=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "LogonUI","Consent","CredentialUIBroker","LockApp","SecurityHealthHost","SecHealthUI"
        };
        public static object Read(IntPtr hwnd,int limit) {
            if(pending!=null && !pending.IsCompleted) throw new Exception("UI Automation is still waiting for the previous provider.");
            if(hwnd==IntPtr.Zero) return new { nodes=new object[0],note="No foreground window." };
            Native.GetWindowThreadProcessId(hwnd,out int pid);
            using(var p=Process.GetProcessById(pid)) {
                if(p.SessionId!=Program.Sid || blocked.Contains(p.ProcessName))
                    throw new Exception("Outside this child or a protected prompt. Stop.");
            }
            pending=Task.Run(()=>Scan(hwnd,pid,limit));
            if(Task.WaitAny(new Task[]{pending},5500)<0)
                throw new TimeoutException("UI Automation provider timeout. No input sent.");
            return pending.GetAwaiter().GetResult();
        }
        static string Short(string s) => s==null ? "" : s.Length>160 ? s.Substring(0,160) : s;
        static object Scan(IntPtr hwnd,int pid,int limit) {
            var watch=Stopwatch.StartNew();
            var walker=TreeWalker.ControlViewWalker;
            var nodes=new List<object>();
            bool partial=false;
            int examined=0;
            bool Full() => nodes.Count>=limit || examined>=400 || watch.ElapsedMilliseconds>3800;
            void Visit(AutomationElement e,int parent,int depth) {
                if(e==null) return;
                if(depth>15 || Full()){partial=true;return;}
                examined++;
                try {
                    var c=e.Current;
                    if(c.ProcessId!=pid) {partial=true;return;}
                    // A password node is terminal. Never ask for ValuePattern or TextPattern.
                    if(c.IsPassword) {
                        nodes.Add(new {id=nodes.Count+1,parent,depth,role="Password",redacted=true});
                        return;
                    }
                    int id=nodes.Count+1;
                    var box=c.BoundingRectangle;
                    bool off=c.IsOffscreen || box.IsEmpty || box.Width<1 || box.Height<1;
                    object bounds=off ? null : new {x=(int)Math.Floor(box.Left),y=(int)Math.Floor(box.Top),
                        width=(int)Math.Ceiling(box.Width),height=(int)Math.Ceiling(box.Height)};
                    nodes.Add(new {id,parent,depth,role=c.ControlType.ProgrammaticName.Replace("ControlType.",""),
                        name=Short(c.Name),automationId=Short(c.AutomationId),enabled=c.IsEnabled,
                        focused=c.HasKeyboardFocus,offscreen=off,bounds});
                    if(Full()){partial=true;return;}
                    var child=walker.GetFirstChild(e);
                    while(child!=null) {
                        if(Full()){partial=true;break;}
                        Visit(child,id,depth+1);
                        child=walker.GetNextSibling(child);
                    }
                } catch(Exception ex) when(ex is ElementNotAvailableException || ex is InvalidOperationException ||
                        ex is System.Runtime.InteropServices.COMException || ex is UnauthorizedAccessException) {partial=true;}
            }
            Visit(AutomationElement.FromHandle(hwnd),0,0);
            Native.GetWindowThreadProcessId(hwnd,out int current);
            if(pid!=current) throw new Exception("Window changed. Observe again.");
            return new {nodes,partial,limit};
        }
    }
}
