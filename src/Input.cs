using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    static class Input {
        // x64 INPUT: 4 bytes of padding before union. Both payloads use pointer-sized dwExtraInfo.
        [StructLayout(LayoutKind.Explicit,Size=40)]
        struct Event {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public int x;
            [FieldOffset(12)] public int y;
            [FieldOffset(16)] public int data;
            [FieldOffset(20)] public uint flags;
            [FieldOffset(8)] public ushort vk;
            [FieldOffset(10)] public ushort scan;
            [FieldOffset(12)] public uint keyFlags;
        }
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Event[] inputs,int size);
        static void Send(params Event[] events) {
            if(SendInput((uint)events.Length,events,40)!=events.Length)
                throw new Exception("SendInput incomplete. Observe before retrying. Elevated apps are unsupported.");
        }
        static Event Mouse(uint flags,int data=0) => new Event{flags=flags,data=data};
        static void Move(int x,int y,Size size) {
            int px=(int)((x+0.5)*65536/size.Width), py=(int)((y+0.5)*65536/size.Height);
            Send(new Event {x=px,y=py,flags=0x8001});
        }
        static void Check(int x,int y,Size s) {
            if(x<0 || x>=s.Width || y<0 || y>=s.Height) throw new Exception("Point outside child screen.");
        }
        public static void Pointer(D a,Size s) {
            var op=a.Str("action");int x=a.Num("x"),y=a.Num("y"),ex=a.Num("endX"),ey=a.Num("endY");
            Check(x,y,s);
            if(op=="drag") Check(ex,ey,s);
            Move(x,y,s);Thread.Sleep(55);
            if(!Native.GetCursorPos(out var pt) || Math.Abs(pt.X-x)>1 || Math.Abs(pt.Y-y)>1) throw new Exception("Cursor position not verified. No click sent.");
            switch(op) {
                case "move":break;
                case "click":Send(Mouse(2),Mouse(4));break;
                case "double":Send(Mouse(2),Mouse(4));Thread.Sleep(70);Send(Mouse(2),Mouse(4));break;
                case "right":Send(Mouse(8),Mouse(16));break;
                case "scroll":Send(Mouse(0x800,120*a.Num("ticks")));break;
                case "drag":
                    Send(Mouse(2));
                    try {
                        Thread.Sleep(65);
                        for(int i=1;i<=30;i++) {Move(x+(ex-x)*i/30,y+(ey-y)*i/30,s);Thread.Sleep(12);}
                    } finally {Send(Mouse(4));}
                    break;
            }
        }
        static Event Virtual(ushort vk,bool up) {
            bool extended=(vk>=33 && vk<=40) || vk==45 || vk==46;
            return new Event{type=1,vk=vk,keyFlags=(up?2u:0u)|(extended?1u:0u)};
        }
        public static void Type(string text,IntPtr focus) {
            var events=new List<Event>();
            void Flush() {
                if(Native.GetForegroundWindow()!=focus) throw new Exception("Focus changed during typing; text may be partial.");
                Send(events.ToArray());events.Clear();
            }
            foreach(var c in text.Replace("\r\n","\n").Replace('\r','\n')) {
                if(c=='\n' || c=='\t') {
                    ushort vk=(ushort)(c=='\n'?13:9);
                    events.Add(Virtual(vk,false)); events.Add(Virtual(vk,true));
                } else {
                    events.Add(new Event{type=1,scan=c,keyFlags=4});
                    events.Add(new Event{type=1,scan=c,keyFlags=6});
                }
                if(events.Count>=128 && !char.IsHighSurrogate(c)) Flush();
            }
            if(events.Count!=0) Flush();
        }
        static readonly Dictionary<string,ushort> KeysByName = new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase) {
            ["backspace"]=8,["tab"]=9,["enter"]=13,["return"]=13,["escape"]=27,["esc"]=27,["space"]=32,
            ["pageup"]=33,["pagedown"]=34,["end"]=35,["home"]=36,["left"]=37,["up"]=38,["right"]=39,["down"]=40,
            ["insert"]=45,["delete"]=46,["del"]=46,["plus"]=187,["minus"]=189,["period"]=190,["comma"]=188,["slash"]=191
        };
        public static void Key(string keys) {
            var parts=keys.Split('+').Select(k=>k.Trim().ToUpperInvariant()).ToArray();
            var chord=new List<ushort>();
            foreach(string part in parts.Take(parts.Length-1)) {
                ushort mod=part switch {"CTRL" or "CONTROL" => 17, "ALT"=>18,"SHIFT"=>16,_=>throw new Exception("Use Ctrl, Shift or Alt as modifiers.")};
                if(chord.Contains(mod)) throw new Exception("Duplicate modifier.");
                chord.Add(mod);
            }
            var key=parts.Last();
            if(!KeysByName.TryGetValue(key,out var code)) {
                if(key.Length==1 && (key[0]>='A'&&key[0]<='Z'||key[0]>='0'&&key[0]<='9')) code=key[0];
                else if(key.StartsWith("F") && int.TryParse(key.Substring(1),out int fn) && fn>=1 && fn<=12) code=(ushort)(111+fn);
                else throw new Exception("Unsupported key.");
            }
            if(code==46 && chord.Contains(17) && chord.Contains(18)) throw new Exception("Secure attention sequence is unsupported.");
            chord.Add(code);
            Send(chord.Select(k=>Virtual(k,false)).Concat(chord.AsEnumerable().Reverse().Select(k=>Virtual(k,true))).ToArray());
        }
    }
}
