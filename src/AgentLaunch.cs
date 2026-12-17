using System;
using System.IO;
using System.Security.Principal;
using System.Threading;

namespace LocalRdpMcp {
    // Documented RunEx(TASK_RUN_USE_SESSION_ID), with an existing same-user logon only.
    // There are no triggers. The transient task definition is removed on handshake or failure.
    sealed class AgentLaunch : IDisposable {
        dynamic root, registered;
        readonly string name="LocalRDP-Session-"+Guid.NewGuid().ToString("N");
        public void Start(int child,string nonce) {
            if(Program.Elevated || child<1 || child==Program.Sid || child==Native.WTSGetActiveConsoleSessionId() ||
                !Native.WTSGetChildSessionId(out int actual) || actual!=child)
                throw new InvalidOperationException("Refusing agent launch outside the verified child.");
            string id=Guid.ParseExact(nonce,"N").ToString("N");
            RegisterAndRun(child,Path.Combine(Program.Bin,"ChildAgent.exe"),$"--agent {Program.Pid} {Program.Sid} {id}");
        }
        void RegisterAndRun(int child,string app,string arguments) {
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            root=service.GetFolder(@"\");
            dynamic task=service.NewTask(0);
            task.RegistrationInfo.Description="LocalRDP MCP · one user-requested session. No scheduled triggers.";
            task.Principal.UserId=WindowsIdentity.GetCurrent().Name;
            task.Principal.LogonType=3; // TASK_LOGON_INTERACTIVE_TOKEN, no password or service account
            task.Principal.RunLevel=0;
            task.Settings.DisallowStartIfOnBatteries=false;
            task.Settings.StopIfGoingOnBatteries=false;
            task.Settings.ExecutionTimeLimit="PT0S";
            dynamic action=task.Actions.Create(0);
            action.Path=app;
            action.WorkingDirectory=Program.Bin;
            action.Arguments=arguments;
            registered=root.RegisterTaskDefinition(name,task,2,null,null,3,null);
            registered.RunEx(null,4,child,null);
        }
        internal string Describe() {
            try {return "Scheduler state "+registered.State+", result "+registered.LastTaskResult;}
            catch(Exception) {return "Task state unavailable.";}
        }
        public void Dispose() {
            if(registered==null) return;
            for(int i=0;i<3;i++) {
                try {root.DeleteTask(name,0);registered=null;return;}
                catch(Exception){Thread.Sleep(150);}
            }
            Desk.Log("Could not remove temporary untriggered task "+name);
        }
    }
}
