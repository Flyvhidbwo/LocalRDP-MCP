using System;
using System.Linq;
using System.Collections.Generic;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    static class Catalog {
        sealed class Tool {
            public string Name, Desc;
            public Dictionary<string,D> Props;
            public string[] Required;
            public bool Read, Destructive;
        }
        static readonly Dictionary<string,Tool> Tools=new Dictionary<string,Tool>();
        static D Text(string desc,int len,params string[] allowed) {
            var p=new D {["type"]="string",["description"]=desc,["minLength"]=1,["maxLength"]=len};
            if(allowed.Length>0) p["enum"]=allowed;
            return p;
        }
        static D Int(int min,int max,string desc) => new D {["type"]="integer",["minimum"]=min,["maximum"]=max,["description"]=desc};
        static D Flag(string desc) => new D {["type"]="boolean",["description"]=desc};
        static void Add(string n,string desc,string required,Dictionary<string,D> props,bool read=false,bool destructive=false) {
            Tools.Add(n,new Tool {Name=n,Desc=desc,Props=props,Required=required.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries),Read=read,Destructive=destructive});
        }
        static Catalog() {
            var winFrame=Text("One-use token from window_observe.",40);
            Add("window_open","Launch a visible app from desktop_status for background control via UI Automation. The app itself can activate on start. No RDP, mouse injection or keystrokes.","app",new Dictionary<string,D>{["app"]=Text("Catalog ID. Use testpad for a demo.",48)});
            Add("window_pick","Ask the user to select an existing visible app in a local picker. Call only if requested. No access before user selection.","",new Dictionary<string,D>());
            Add("window_observe","Inspect the selected local window's accessible controls. Returns a frame and element IDs. Does not capture the desktop.","",new Dictionary<string,D>{["waitMs"]=Int(0,3000,"Optional delay before observing")},true);
            Add("window_action","Act on a control in a visible window. Default is direct messages to supported Win32 controls only. set_value replaces the entire field. Observe again to verify.","frame element action",new Dictionary<string,D>{
                ["frame"]=winFrame,["element"]=Int(1,300,"Element number from window_observe"),
                ["action"]=Text("Supported action from the observation",16,"invoke","set_value","toggle","select","expand","collapse"),
                ["allowProvider"]=Flag("Off by default. Only with user consent: UI Automation providers may take focus or move the pointer."),
                ["text"]=new D {["type"]="string",["description"]="Replacement text for set_value only",["minLength"]=0,["maxLength"]=8192}},false,true);
            Add("window_release","Detach from the selected local window. Leaves user apps running. May close only this connection's testpad.","",new Dictionary<string,D>{["closeTestPad"]=Flag("Close only the test form launched by this connection.")});
            var frame=Text("Use the frame token from the latest desktop_observe or desktop_tree. One action per frame.",40);
            var x=Int(0,8191,"X in screenshot pixels from left");
            var y=Int(0,8191,"Y in screenshot pixels from top");
            Add("desktop_status","Check Windows, persistent tray host, child session and launchable app IDs. Never starts a desktop or prompts for credentials.","",new Dictionary<string,D>(),true);
            Add("desktop_acquire","Reserve exclusive control for this MCP connection. FIFO. If granted=false, retry only this tool before position expires. Release after each task.","",new Dictionary<string,D>{
                ["ttlSeconds"]=Int(10,300,"Idle timeout. Default 90 seconds. Successful control calls renew the lease."),
                ["waitMs"]=Int(0,10000,"Poll locally for up to this many milliseconds while queued. Default 0.")});
            Add("desktop_release","Release your task reservation or leave the queue. Does not sign out or close apps. Call even on task failure.","",new Dictionary<string,D>());
            Add("desktop_tree","Text only. Get the child UI Automation tree (foreground by default). Pass a visible window ID to inspect without activation. Background frames allow desktop_focus only. Returns the tree with IDs, hierarchy, names, screen bounds, focus and a one-use frame. Check enabled and visible bounds before using desktop_pointer. Never send input to password or security prompts.","",new Dictionary<string,D>{
                ["window"]=Text("Optional visible child window ID from the windows list",32),["waitMs"]=Int(0,3000,"Optional delay"),["limit"]=Int(1,200,"Maximum nodes, default 100")},true);
            Add("desktop_start","Reuse the existing signed-in tray host. Never starts a new login or shows a window. If offline, ask the user to open LocalRdpDesk.exe once.","",new Dictionary<string,D>());
            Add("desktop_view","Show preview only on explicit request. Input is blocked when preview is visible or intersects a local monitor. Hide to resume and observe again.","visible",new Dictionary<string,D>{["visible"]=Flag("Show (true) or hide (false)")});
            Add("desktop_launch","Open an app from desktop_status inside the child. Check desktop_observe after launch. Single-instance apps may reuse a process.","app",new Dictionary<string,D>{["app"]=Text("Catalog ID, e.g. testpad or notepad",48),["autoCloseTest"]=Flag("testpad only. Auto-close the empty test form after 15 seconds.")});
            Add("desktop_observe","Get the current child screenshot in physical pixels, cursor, visible windows, foreground ID and one-use frame. Never captures the parent.","",new Dictionary<string,D>{["waitMs"]=Int(0,3000,"Optional delay before capture")},true);
            Add("desktop_focus","Restore and activate a window from the current child observation.","frame window",new Dictionary<string,D>{["frame"]=frame,["window"]=Text("Window ID from desktop_observe",32)});
            Add("desktop_pointer","Click, double-click, right-click, move, drag or scroll in child screenshot coordinates. Observe again afterwards.","frame action x y",new Dictionary<string,D>{
                ["frame"]=frame,["action"]=Text("Pointer action",16,"click","double","right","move","drag","scroll"),
                ["x"]=x,["y"]=y,["endX"]=x,["endY"]=y,["ticks"]=Int(-12,12,"Scroll only: positive up, negative down, nonzero")});
            Add("desktop_type","Type literal Unicode text into the focused child control via SendInput, without using the clipboard. Check focus first.","frame text",new Dictionary<string,D>{["frame"]=frame,["text"]=Text("Text (including Chinese). Use desktop_key for shortcuts.",4096)});
            Add("desktop_key","Press a key or shortcut in the child, e.g. Ctrl+S, Tab, Shift+Tab, Enter, F5. No Windows key.","frame keys",new Dictionary<string,D>{["frame"]=frame,["keys"]=Text("One key chord",60)});
            Add("desktop_stop","Only on explicit user request. Log off the persistent child, ending all clients' work. Never call at normal task end. Save all work first.","sessionId confirm",new Dictionary<string,D>{["sessionId"]=Int(1,int.MaxValue,"Current child session ID"),["confirm"]=Flag("Must be true; unsaved child work may be lost")},false,true);
        }
        public static object[] List() => Tools.Values.Select(t=>(object)new {name=t.Name,description=t.Desc,
            inputSchema=new {type="object",properties=t.Props,required=t.Required,additionalProperties=false},
            annotations=new {readOnlyHint=t.Read,destructiveHint=t.Destructive,openWorldHint=!t.Read}}).ToArray();
        public static void Validate(string name,D args) {
            if(!Tools.TryGetValue(name,out var t)) throw new RpcError(-32602,"Unknown tool");
            foreach(var key in t.Required) if(!args.ContainsKey(key)) throw new RpcError(-32602,"Missing "+key);
            foreach(var pair in args) {
                if(!t.Props.TryGetValue(pair.Key,out var p)) throw new RpcError(-32602,"Unexpected argument: "+pair.Key);
                var value=pair.Value;
                bool valid=p.Str("type") switch {
                    "boolean" => value is bool,
                    "integer" => value is int n && n>=p.Num("minimum") && n<=p.Num("maximum"),
                    "string" => value is string s && s.Length>=p.Num("minLength",1) && s.Length<=p.Num("maxLength") && !s.Contains("\0") &&
                                (!(p.Get("enum") is string[] set) || set.Contains(s)),
                    _=>false
                };
                if(!valid) throw new RpcError(-32602,"Invalid "+pair.Key);
            }
            if(name=="window_action" && ((args.Str("action")=="set_value")!=args.ContainsKey("text")))
                throw new RpcError(-32602,"Supply text for set_value only.");
            if(name=="desktop_launch" && args.ContainsKey("autoCloseTest") && args.Str("app")!="testpad")
                throw new RpcError(-32602,"autoCloseTest only applies to testpad.");
            if(name=="desktop_pointer") {
                bool drag=args.Str("action")=="drag", scroll=args.Str("action")=="scroll";
                if(drag!=args.ContainsKey("endX") || drag!=args.ContainsKey("endY") ||
                   scroll!=args.ContainsKey("ticks") || (scroll && args.Num("ticks")==0))
                    throw new RpcError(-32602,"drag requires endX/endY; scroll requires non-zero ticks. Omit unused fields.");
            }
        }
    }
}
