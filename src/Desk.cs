using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Windows.Forms;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    // User-started tray app. It owns one RDP host for the lifetime of this logon.
    // No autorun registration, password storage, listener on TCP or reconnect loop.
    sealed class Desk : ApplicationContext {
        readonly Session session=new Session();
        readonly object sync=new object();
        readonly bool probe;
        readonly D configuration;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem pause;
        readonly System.Windows.Forms.Timer monitor;
        readonly Stopwatch clock=Stopwatch.StartNew();
        volatile bool starting=true,done;
        readonly Lease lease=new Lease();
        readonly ToolStripMenuItem usage;
        int code;
        internal static void Log(string text) {
            try {
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalRDP");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir,"desk.log"),DateTime.Now.ToString("s")+" "+text+"\r\n");
            }catch(IOException){} catch(UnauthorizedAccessException){}
        }
        public static int Run(string[] args) {
            if(Program.Elevated || !Native.IsActive(Program.Sid)) return 3;
            bool probe=args.Length==1 && args[0]=="--check";
            var cfg=new D();
            if(!probe && args.Length>0 && !(args.Length==1 && args[0]=="--login")) {
                if(args.Length!=3 || args[0]!="--login" || !int.TryParse(args[1],out int w) ||
                    !int.TryParse(args[2],out int h) || w<800 || w>2560 || h<600 || h>1600) return 2;
                cfg["width"]=w;cfg["height"]=h;
            }
            using(var mutex=new Mutex(true,Bridge.MutexName,out bool first)) {
                if(!first) return 0;
                try {
                    Application.EnableVisualStyles();
                    using(var app=new Desk(probe,cfg)) {
                        Application.Run(app);
                        return app.code;
                    }
                } finally {mutex.ReleaseMutex();}
            }
        }
        Desk(bool probe,D cfg) {
            this.probe=probe;
            configuration=cfg;
            menu=new ContextMenuStrip();
            usage=new ToolStripMenuItem("LocalRDP 1.2"){Enabled=false};
            menu.Items.Add(usage);
            menu.Opening+=(s,e)=>{ lock(sync) usage.Text="LocalRDP 1.2 · "+lease.Summary(); };
            menu.Items.Add("打开安装目录",null,(s,e)=>Process.Start(new ProcessStartInfo(Program.Root){UseShellExecute=true}));
            menu.Items.Add("显示只读预览（阻止自动输入）",null,(s,e)=>View(true));
            menu.Items.Add("隐藏预览",null,(s,e)=>View(false));
            pause=new ToolStripMenuItem("暂停自动化");
            pause.Click+=(s,e)=>{
                lock(sync) {
                    session.Paused=!session.Paused; lease.Reset();
                    pause.Text=session.Paused?"继续自动化":"暂停自动化";
                }
            };
            menu.Items.Add(pause);
            pause.ToolTipText="暂停后释放当前控制权并清空排队";
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("注销子桌面并退出…",null,(s,e)=>Stop());
            tray=new NotifyIcon {Icon=new Icon(Path.Combine(Program.Root,"assets","LocalRDP.ico"),SystemInformation.SmallIconSize),Text="LocalRDP · 正在连接",ContextMenuStrip=menu,Visible=!probe};
            tray.DoubleClick+=(s,e)=>View(true);
            monitor=new System.Windows.Forms.Timer{Interval=400};
            monitor.Tick+=(s,e)=>{
                if(!Monitor.TryEnter(sync)) return;
                try {
                    if(done || (probe && clock.Elapsed.TotalSeconds>35) || (!probe && !starting && !session.Running)) {
                        done=true;monitor.Stop();ExitThread();return;
                    }
                    if(!probe && !starting) tray.Text=!session.Connected ? "LocalRDP · 代理已断开" :
                        session.Paused ? "LocalRDP · 已暂停" : !session.SafeForInput ? "LocalRDP · 输入已阻止" : "LocalRDP · 后台运行  ·  会话 "+session.SessionId;
                } finally {
                    Monitor.Exit(sync);
                }
            };
            monitor.Start();
            var thread=new Thread(Serve) {IsBackground=true,Name="LocalRDP user session"};
            thread.Start();
        }
        void View(bool show) {
            if(starting || done) return;
            try { lock(sync) { lease.Reset();session.Call("desktop_view",new D{["visible"]=show}); } }
            catch(Exception ex){Log("Preview: "+ex.Message);}
        }
        void Stop() {
            if(starting || done) return;
            if(MessageBox.Show("子桌面中的所有程序都将关闭。确认已经保存工作并注销？","LocalRDP",
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            try {
                lock(sync) {
                    if(session.Running) session.Call("desktop_stop",new D{["confirm"]=true,["sessionId"]=session.SessionId});
                    done=true;
                }
            } catch(Exception ex) {Log("Stop: "+ex.Message);}
        }
        object Dispatch(int pid,string tool,D args) {
            if(tool=="desktop_status" || tool=="desktop_start") {
                if(probe && tool!="desktop_status") throw new Exception("Diagnostic mode.");
                return lease.WithStatus(probe ? Bridge.State(state:"diagnostic") : session.Call(tool,args),pid);
            }
            if(tool=="desktop_release") return lease.Release(pid);
            if(tool=="desktop_acquire") {
                if(!probe && (!session.Connected || session.Paused)) throw new Exception("Child offline or paused.");
                lease.Take(pid,args.Num("ttlSeconds"),true);
                return Json.Result(lease.State(pid));
            }
            if(probe) throw new Exception("Diagnostic mode. No child operations.");
            if(session.Paused && tool!="desktop_stop" && tool!="desktop_view") throw new Exception("Paused at tray.");
            if(args.ContainsKey("frame") && !lease.OwnsFrame(pid)) throw new Exception("No current frame for this owner. Observe again.");
            if(!lease.Take(pid)) throw new Exception("Another MCP connection owns the desktop or is queued first. Use desktop_acquire and wait for granted=true.");
            bool observe=tool=="desktop_observe" || tool=="desktop_tree";
            lease.LastObserver=0;
            object reply=session.Call(tool,args);
            if(observe) lease.LastObserver=pid;
            lease.Renew();
            return reply;
        }
        void Serve() {
            try {
                if(!probe) {
                    Log("Manual sign-in requested. No automatic retry.");
                    session.Login(configuration);
                    Log("Agent verified, child "+session.SessionId+", parent "+Program.Sid+".");
                }
                starting=false;
                while(!done) {
                    using(var p=Bridge.Listen(Bridge.Name)) {
                        var wait=p.BeginWaitForConnection(null,null);
                        while(!wait.AsyncWaitHandle.WaitOne(350)) if(done) return;
                        p.EndWaitForConnection(wait);
                        try {
                            int pid=Bridge.Verify(p,true);
                            using(var input=Json.Reader(p))
                            using(var output=Json.Writer(p)) {
                                var read=input.ReadLineAsync();
                                if(!read.Wait(3500) || read.Result==null || read.Result.Length>64000) continue;
                                object reply;
                                try {
                                    var req=Json.Decode(read.Result);
                                    string tool=req.Str("tool");
                                    var args=(D)req["args"];
                                    if(!tool.StartsWith("desktop_",StringComparison.Ordinal)) throw new Exception("Only desktop operations allowed.");
                                    Catalog.Validate(tool,args);
                                    lock(sync) {
                                        if(done || !Native.IsActive(Program.Sid)) throw new Exception("Desk is unavailable.");
                                        reply=Dispatch(pid,tool,args);
                                    }
                                } catch(Exception ex) {reply=Json.Error(ex.Message);}
                                var send=output.WriteLineAsync(Json.Encode(reply));
                                if(!send.Wait(8000)) p.Dispose();
                            }
                        } catch(Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException ||
                            ex is System.ComponentModel.Win32Exception || ex is ArgumentException || ex is AggregateException) {
                            // Broken or unverified clients cannot end the shared desktop.
                        }
                    }
                }
            }catch(Exception ex) {Log("Host: "+ex.Message);code=1;}
            finally {done=true;}
        }
        protected override void Dispose(bool disposing) {
            if(disposing) {
                done=true;
                monitor.Dispose();tray.Visible=false;var icon=tray.Icon;tray.Dispose();icon.Dispose();menu.Dispose();
                lock(sync) session.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
