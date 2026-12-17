using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    // Explicit alternative to RDP. This class never calls SendInput, SetFocus, PrintWindow or CopyFromScreen.
    sealed class WindowMode {
        IntPtr hwnd;
        Process owner;
        bool ourPad;
        string frame;
        DateTime deadline;
        Task<object> pending;
        readonly List<AutomationElement> elements=new List<AutomationElement>();
        readonly HashSet<string> excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "LocalRdpMcp","localrdp","CredentialUIBroker","Consent","LockApp","LogonUI","SecurityHealthSystray",
            "SecHealthUI","SystemSettings","WindowsTerminal","cmd","powershell","pwsh","conhost","Codex","ChatGPT"
        };
        public bool Selected => owner!=null || (pending!=null && !pending.IsCompleted);
        public object Call(string name,D a) {
            if(Program.Elevated || !Native.IsActive(Program.Sid)) throw new Exception("Requires an active, non-elevated Windows session.");
            if(pending!=null && !pending.IsCompleted) throw new Exception("Prior call still pending. Check the app before retrying.");
            pending=Task.Run(()=>Handle(name,a));
            if(Task.WaitAny(new Task[]{pending},name=="window_pick"?100000:15000)<0)
                throw new TimeoutException("Window operation timed out. Outcome unknown. Verify before repeating.");
            return pending.GetAwaiter().GetResult();
        }
        object Handle(string name,D a) {
            if(name=="window_release") {
                if(a.Bool("closeTestPad") && !ourPad) throw new Exception("Only this connection's TestPad can be closed.");
                if(ourPad && a.Bool("closeTestPad") && Valid()) {
                    if(!owner.CloseMainWindow() || !owner.WaitForExit(2500)) throw new Exception("TestPad is still open.");
                }
                Clear();
                return Json.Result(new{released=true});
            }
            if(name=="window_open" || name=="window_pick") {
                if(Valid()) throw new Exception("Release the existing selected window first.");
                Clear();
                try {
                    if(name=="window_open") Launch(a.Str("app")); else Pick();
                    if(!Valid()) throw new Exception("Cannot bind the app to its own visible window. Try window_pick with user selection.");
                    return Json.Result(new{mode="visible-uia",pid=owner.Id,window=hwnd.ToInt64().ToString("X"),next="window_observe"});
                } catch { Clear();throw; }
            }
            if(!Valid()) { Clear(); throw new Exception("No valid selected window. Use window_open or window_pick first."); }
            if(name=="window_observe") { Thread.Sleep(a.Num("waitMs"));return Observe(); }
            if(name!="window_action") throw new Exception("Unknown window tool.");
            var token=frame;frame=null;
            int index=a.Num("element")-1;
            if(token==null || token!=a.Str("frame") || DateTime.UtcNow>deadline || index<0 || index>=elements.Count)
                throw new Exception("Expired, reused or invalid window frame. Observe again.");
            var element=elements[index];
            var cur=element.Current;
            if(!Valid() || cur.ProcessId!=owner.Id || cur.IsPassword || !cur.IsEnabled || !Belongs(element))
                throw new Exception("Target no longer available or outside the selected window.");
            string op=a.Str("action");
            if(!Actions(element).Contains(op)) throw new Exception("Operation unsupported by control.");
            if(TryNative(element,op,a.Str("text"))) {
                return Json.Result(new{requested=op,mode="win32-control",next="window_observe"});
            }
            if(!a.Bool("allowProvider"))
                throw new Exception("Not a supported native edit or button. No action sent. A UI Automation provider may take focus or move the pointer. Ask the user before opting in.");
            switch(op) {
                case "invoke": ((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();break;
                case "set_value": ((ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern)).SetValue(a.Str("text"));break;
                case "toggle": ((TogglePattern)element.GetCurrentPattern(TogglePattern.Pattern)).Toggle();break;
                case "select": ((SelectionItemPattern)element.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();break;
                case "expand": ((ExpandCollapsePattern)element.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();break;
                case "collapse": ((ExpandCollapsePattern)element.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();break;
                default:throw new Exception("Unsupported control operation.");
            }
            return Json.Result(new{requested=op,mode="visible-uia",next="window_observe"});
        }
        [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr SetControlText(IntPtr h,uint msg,IntPtr w,string text,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW",SetLastError=true)]
        static extern IntPtr ButtonMessage(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h,int index);
        string NativeAction(AutomationElement element,out IntPtr h) {
            h=new IntPtr(element.Current.NativeWindowHandle);
            if(h==IntPtr.Zero || !IsChild(hwnd,h)) return null;
            Native.GetWindowThreadProcessId(h,out int pid);
            if(pid!=owner.Id || !Valid()) throw new Exception("Control no longer belongs to the selected app.");
            var cls=new StringBuilder(256);
            Native.GetClassName(h,cls,cls.Capacity);
            string kind=cls.ToString().ToUpperInvariant();
            int style=GetWindowLongW(h,-16);
            if((kind=="EDIT" || kind.StartsWith("WINDOWSFORMS10.EDIT.") || kind.StartsWith("RICHEDIT")) &&
                (style & 0x820)==0) return "set_value";
            if((kind=="BUTTON" || kind.StartsWith("WINDOWSFORMS10.BUTTON.")) &&
                ((style&15)<=1 || (style&15)==11) && element.Current.ControlType==ControlType.Button) return "invoke";
            return null;
        }
        bool TryNative(AutomationElement element,string action,string text) {
            if(NativeAction(element,out var h)!=action) return false;
            if(action=="set_value") {
                if(SetControlText(h,0x000c,IntPtr.Zero,text,0x22,2000,out var result)==IntPtr.Zero || result==IntPtr.Zero)
                    throw new Exception("Control rejected WM_SETTEXT or timed out.");
                return true;
            }
            if(action=="invoke") {
                // BN_CLICKED directly to the parent avoids the implicit focus built into BM_CLICK.
                var parent=GetParent(h);
                if(parent!=hwnd && !IsChild(hwnd,parent)) throw new Exception("Button parent changed.");
                Native.GetWindowThreadProcessId(parent,out int parentPid);
                if(parentPid!=owner.Id || ButtonMessage(parent,0x0111,new IntPtr(GetDlgCtrlID(h)&65535),h,0x22,2000,out _)==IntPtr.Zero)
                    throw new Exception("Button timed out. Check before repeating.");
                return true;
            }
            return false;
        }
        void Clear() {
            hwnd=IntPtr.Zero;owner?.Dispose();owner=null;frame=null;ourPad=false;elements.Clear();
        }
        bool Valid() {
            if(hwnd==IntPtr.Zero || owner==null || owner.HasExited || !Native.IsWindowVisible(hwnd))return false;
            Native.GetWindowThreadProcessId(hwnd,out int pid);
            return pid==owner.Id && owner.SessionId==Program.Sid && !excluded.Contains(owner.ProcessName);
        }
        void Launch(string app) {
            if(!Program.Apps().TryGetValue(app,out var path) || !File.Exists(path)) throw new Exception("Unknown app. Check desktop_status or apps.json.");
            ourPad=app.Equals("testpad",StringComparison.OrdinalIgnoreCase);
            if(excluded.Contains(Path.GetFileNameWithoutExtension(path))) throw new Exception("Unsupported app.");
            var info=new ProcessStartInfo(path,ourPad?"--window-testpad":"") {UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)};
            owner=Process.Start(info);
            for(int i=0;i<60 && !owner.HasExited;i++) {
                owner.Refresh();
                hwnd=owner.MainWindowHandle;
                if(hwnd!=IntPtr.Zero) {Thread.Sleep(300);break;}
                Thread.Sleep(100);
            }
        }
        // The chooser runs entirely on the local desktop. Unselected window titles are never sent over MCP.
        void Pick() {
            Exception failure=null;
            var thread=new Thread(()=>{
                try {
                    using(var dialog=new Form { Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),Text="LocalRDP MCP   ·   选择目标窗口",StartPosition=FormStartPosition.CenterScreen,
                        ClientSize=new Size(650,390),Font=new Font("Microsoft YaHei UI",10),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog }) {
                        var label=new Label {Text="仅授权所选窗口的可访问控件。请勿选择登录、支付或含敏感内容的窗口。",Bounds=new Rectangle(18,18,615,42)};
                        var list=new ListBox {Bounds=new Rectangle(18,62,612,252),HorizontalScrollbar=true};
                        var allow=new Button{Text="选择并允许",Bounds=new Rectangle(390,332,125,38),DialogResult=DialogResult.OK,Enabled=false};
                        var cancel=new Button{Text="取消",Bounds=new Rectangle(524,332,106,38),DialogResult=DialogResult.Cancel};
                        var candidates=new List<Tuple<IntPtr,int>>();
                        Native.EnumWindows((h,l)=>{
                            if(!Native.IsWindowVisible(h)) return true;
                            var title=new StringBuilder(180); Native.GetWindowText(h,title,180);
                            if(title.Length==0) return true;
                            Native.GetWindowThreadProcessId(h,out int pid);
                            try {using(var p=Process.GetProcessById(pid)) {
                                if(p.SessionId!=Program.Sid || excluded.Contains(p.ProcessName))return true;
                                candidates.Add(Tuple.Create(h,pid));list.Items.Add(p.ProcessName+"   ·   "+title);
                            }}catch(Exception){}
                            return true;
                        },IntPtr.Zero);
                        list.SelectedIndexChanged+=(o,e)=>allow.Enabled=list.SelectedIndex>=0;
                        dialog.Controls.AddRange(new Control[]{label,list,allow,cancel});dialog.CancelButton=cancel;
                        using(var timer=new System.Windows.Forms.Timer {Interval=90000}) {
                            timer.Tick+=(o,e)=>dialog.Close();timer.Start();
                            if(dialog.ShowDialog()!=DialogResult.OK || list.SelectedIndex<0) throw new Exception("No window selected.");
                        }
                        var chosen=candidates[list.SelectedIndex];
                        hwnd=chosen.Item1;owner=Process.GetProcessById(chosen.Item2);
                    }
                } catch(Exception e) { failure=e; }
            });
            thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
            if(failure!=null) throw failure;
        }
        bool Belongs(AutomationElement e) {
            var root=AutomationElement.FromHandle(hwnd);
            for(int i=0;i<48 && e!=null;i++) {
                if(Automation.Compare(e,root)) return true;
                e=TreeWalker.RawViewWalker.GetParent(e);
            }
            return false;
        }
        static List<string> Actions(AutomationElement e) {
            var ops=new List<string>();
            if(!e.Current.IsEnabled || e.Current.IsPassword) return ops;
            var supported=e.GetSupportedPatterns();
            if(supported.Contains(InvokePattern.Pattern)) ops.Add("invoke");
            if(supported.Contains(ValuePattern.Pattern) && e.TryGetCurrentPattern(ValuePattern.Pattern,out var p) && !((ValuePattern)p).Current.IsReadOnly) ops.Add("set_value");
            if(supported.Contains(TogglePattern.Pattern)) ops.Add("toggle");
            if(supported.Contains(SelectionItemPattern.Pattern)) ops.Add("select");
            if(supported.Contains(ExpandCollapsePattern.Pattern)) {
                ops.Add("expand");ops.Add("collapse");
            }
            return ops;
        }
        static string Short(string s) => s!=null && s.Length>180 ? s.Substring(0,180)+"…" : s;
        object Observe() {
            if(!Valid()) throw new Exception("Selected window closed.");
            frame=null;elements.Clear();
            var root=AutomationElement.FromHandle(hwnd);
            var queue=new Queue<AutomationElement>();queue.Enqueue(root);
            var nodes=new List<object>();
            var walker=TreeWalker.ControlViewWalker;
            var watch=Stopwatch.StartNew();
            while(queue.Count>0 && nodes.Count<300 && watch.ElapsedMilliseconds<9500) {
                var e=queue.Dequeue();
                try {
                    var c=e.Current;
                    if(c.ProcessId!=owner.Id || c.IsPassword) continue;
                    var actions=Actions(e);
                    string value=null;
                    if(e.TryGetCurrentPattern(ValuePattern.Pattern,out var vp)) value=Short(((ValuePattern)vp).Current.Value);
                    string direct=actions.Count>0 ? NativeAction(e,out _) : null;
                    var item=new {element=elements.Count+1,type=c.ControlType.ProgrammaticName.Replace("ControlType.",""),name=Short(c.Name),automationId=Short(c.AutomationId),value,enabled=c.IsEnabled,actions,directAction=direct!=null&&actions.Contains(direct)?direct:null};
                    elements.Add(e);nodes.Add(item);
                    var child=walker.GetFirstChild(e);
                    while(child!=null && nodes.Count+queue.Count<300 && watch.ElapsedMilliseconds<9500) {
                        queue.Enqueue(child);child=walker.GetNextSibling(child);
                    }
                } catch(ElementNotAvailableException){} catch(InvalidOperationException){}
            }
            if(!Valid()) throw new Exception("Selected window changed.");
            frame=Guid.NewGuid().ToString("N");deadline=DateTime.UtcNow.AddSeconds(120);
            return Json.Result(new{mode="visible-uia",pid=owner.Id,frame,truncated=queue.Count>0||nodes.Count==300,elements=nodes});
        }
    }
}
