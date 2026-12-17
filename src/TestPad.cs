using System;
using System.Drawing;
using System.Windows.Forms;

namespace LocalRdpMcp {
    // A self-contained visual target that writes nothing to disk.
    static class TestPad {
        sealed class Pad : Form {
            public bool Passive;
            protected override bool ShowWithoutActivation => Passive;
        }
        public static int Run(bool passive,bool autoClose=false) {
            if((!passive && Program.Sid==Native.WTSGetActiveConsoleSessionId()) || Program.Sid<1) return 3;
            Application.EnableVisualStyles();
            var form=new Pad { Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),Passive=passive,Text="LocalRDP | TestPad", BackColor=Color.White, StartPosition=FormStartPosition.Manual,
                Location=new Point(74,72), ClientSize=new Size(600,340), AutoScaleMode=AutoScaleMode.None, FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false };
            var ink=Color.FromArgb(23,44,65);
            var teal=Color.FromArgb(0,109,104);
            var header=new Label{Text="LocalRDP   /   键鼠隔离测试",Location=new Point(30,27),Size=new Size(540,45),Font=new Font("Microsoft YaHei UI",16,FontStyle.Bold,GraphicsUnit.Point),ForeColor=ink};
            var sub=new Label{Text=(passive?"后台控件模式  ·  当前会话 ":"Windows 子会话  ") + Program.Sid + "     ·     此窗口不保存输入内容",Location=new Point(32,82),Size=new Size(540,34),Font=new Font("Microsoft YaHei UI",11),ForeColor=Color.SlateGray};
            var input=new TextBox{Location=new Point(34,135),Size=new Size(526,46),Font=new Font("Microsoft YaHei UI",16),MaxLength=100,TabIndex=0};
            var button=new Button{Text="验证输入",Location=new Point(34,211),Size=new Size(158,52),FlatStyle=FlatStyle.Flat,Font=new Font("Microsoft YaHei UI",12,FontStyle.Bold),BackColor=teal,ForeColor=Color.White};
            var done=new Label{Text="等待点击",Location=new Point(220,224),Size=new Size(340,68),Font=new Font("Microsoft YaHei UI",12),ForeColor=teal};
            var hint=new Label{Location=new Point(33,288),Size=new Size(530,38),Font=new Font("Segoe UI",10),ForeColor=Color.Gray};
            form.Controls.AddRange(new Control[]{header,sub,input,button,done,hint});
            input.Name="testText"; input.AccessibleName="Test input"; button.Name="testButton"; button.AccessibleName="Verify input";
            int n=0;
            button.Click+=(s,e)=>{n++;done.Text="已收到第 "+n+" 次点击";form.Text="LocalRDP | TestPad | "+n+" | "+input.Text;};
            form.Shown+=(s,e)=>{
                if(!passive) {form.BringToFront();form.Activate();input.Focus();}
                var t=input.PointToScreen(new Point(50,15));var b=button.PointToScreen(new Point(60,20));
                hint.Text=passive ? "UI Automation     /     No pointer or keyboard injection" : $"Text ({t.X}, {t.Y})     Button ({b.X}, {b.Y})";
                form.Text=$"LocalRDP | TestPad | ready {t.X},{t.Y} {b.X},{b.Y}";
            };
            using(var timer=new Timer {Interval=15000}) {
                timer.Tick+=(s,e)=>{ timer.Stop(); if(autoClose && n==0 && input.TextLength==0) form.Close(); };
                if(autoClose) timer.Start();
                Application.Run(form);
            }
            return 0;
        }
    }
}
