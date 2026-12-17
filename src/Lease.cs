using System;
using System.Collections.Generic;
using System.Diagnostics;
using D = System.Collections.Generic.Dictionary<string,object>;

namespace LocalRdpMcp {
    // Called under the tray lock. No sleeps here: every client must be able to
    // release or inspect its ticket while another client waits.
    sealed class Lease {
        sealed class Ticket {
            public int Pid;
            public long Started, Until;
            public bool Live(long now) {
                if(now>=Until) return false;
                try {
                    using(var p=Process.GetProcessById(Pid)) return !p.HasExited && p.StartTime.ToFileTimeUtc()==Started;
                } catch(Exception) {return false;}
            }
            public Ticket(int pid) {
                Pid=pid;
                using(var proc=Process.GetProcessById(pid)) Started=proc.StartTime.ToFileTimeUtc();
            }
        }
        readonly Stopwatch timer=Stopwatch.StartNew();
        readonly List<Ticket> waiting=new List<Ticket>();
        Ticket owner;
        int ttl;
        public int LastObserver {get;set;}
        long Now => timer.ElapsedMilliseconds;
        void ClearOwner() {owner=null;LastObserver=0;ttl=90;}
        public void Reset() {ClearOwner();waiting.Clear();}
        void Prune() {
            long now=Now;
            if(owner!=null && !owner.Live(now)) ClearOwner();
            waiting.RemoveAll(t=>!t.Live(now));
        }
        public string Summary() {
            Prune();
            return (owner==null ? "空闲" : "使用中 · PID "+owner.Pid)+" · 排队 "+waiting.Count;
        }
        public object State(int pid) {
            Prune();
            return new {granted=owner?.Pid==pid,busy=owner!=null,ownerPid=owner?.Pid??0,
                remainingSeconds=owner==null?0:(int)Math.Ceiling(Math.Max(0,owner.Until-Now)/1000d),
                position=waiting.FindIndex(t=>t.Pid==pid)+1,queued=waiting.Count,queueExpirySeconds=30};
        }
        public object Release(int pid) {
            Prune();
            bool released=owner?.Pid==pid;
            if(released) ClearOwner();
            bool cancelled=waiting.RemoveAll(t=>t.Pid==pid)>0;
            return Json.Result(new {released,cancelled});
        }
        public bool OwnsFrame(int pid) {
            Prune();
            return owner?.Pid==pid && LastObserver==pid;
        }
        public bool Take(int pid,int seconds=0,bool queue=false) {
            Prune();
            int pos=waiting.FindIndex(t=>t.Pid==pid);
            if(owner==null && (waiting.Count==0 || pos==0)) {
                owner=pos==0?waiting[0]:new Ticket(pid);
                if(pos==0) waiting.RemoveAt(0);
                ttl=90;LastObserver=0;
            }
            if(owner?.Pid==pid) {
                if(seconds>0) ttl=seconds;
                Renew();
                return true;
            }
            if(queue) {
                if(pos<0) {
                    if(waiting.Count>=32) throw new Exception("Queue full. Try later.");
                    pos=waiting.Count;
                    waiting.Add(new Ticket(pid));
                }
                waiting[pos].Until=Now+30000;
            }
            return false;
        }
        public void Renew() { if(owner!=null) owner.Until=Now+ttl*1000L; }
        public object WithStatus(object result,int pid) {
            var envelope=Json.Decode(Json.Encode(result));
            var text=(D)((object[])envelope["content"])[0];
            var status=Json.Decode(text.Str("text"));
            status["lease"]=State(pid);
            status["version"]="1.2.0";
            status["canControl"]=status.Bool("inputReady") && (owner?.Pid==pid || (owner==null && waiting.Count==0));
            return Json.Result(status);
        }
    }
}
