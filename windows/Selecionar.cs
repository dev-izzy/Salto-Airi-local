using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Salto {
    partial class Job {
        public Func<IList<WindowPermit>,WindowPermit> Pick;
    }
    sealed partial class Session {
        delegate bool Visitor(IntPtr w,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor callback,IntPtr param);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int attr,out int value,int size);
        internal static List<WindowPermit> Available(int omit,IEnumerable<IntPtr> excluded){
            var found=new List<WindowPermit>();
            EnumWindows(delegate(IntPtr w,IntPtr data){
                int cloaked;
                if(!Native.IsWindowVisible(w)||Native.IsIconic(w)||Native.Id(w)==omit||excluded.Contains(w)
                    ||(Native.GetWindowLong(w,-20)&0x80)!=0||String.IsNullOrWhiteSpace(Native.Title(w))
                    ||(DwmGetWindowAttribute(w,14,out cloaked,4)==0&&cloaked!=0))return true;
                try{found.Add(new WindowPermit(w));}
                catch(Exception e){
                    if(!(e is InvalidOperationException||e is ArgumentException||e is System.ComponentModel.Win32Exception||e is UnauthorizedAccessException))throw;
                }
                return found.Count<60;
            },IntPtr.Zero);
            return found;
        }
        string PickVisible(){
            int self;
            using(var me=Process.GetCurrentProcess())self=me.Id;
            job.Say("Escolha a janela");
            job.Set(Phase.WAITING_USER);
            var choices=Available(self,windows.Select(w=>w.Handle));
            job.Check();
            var selected=job.Pick(choices);
            job.Check();
            if(selected==null||!choices.Contains(selected))throw new InvalidOperationException("Seleção cancelada.");
            selected.Validate();
            handle=selected.Handle;pid=selected.Pid;program=selected.App;
            return selected.Title;
        }
    }
    partial class Desk {
        WindowPermit Choose(Job j,IList<WindowPermit> list){
            if(run!=j||j.Token.IsCancellationRequested)return null;
            if(compact)Toggle();
            var d=new Sheet(this,"Escolher janela",null,"Cancelar");
            dialog=d;
            WindowPermit selected=null;
            d.Label("Só as janelas visíveis aparecem aqui. A leitura do conteúdo exige sua autorização.");
            var filter=d.Field("Filtrar por aplicativo ou título","",90);
            var options=new StackPanel();
            d.Panel.Children.Add(options);
            Action refresh=delegate{
                options.Children.Clear();
                var q=Text.Key(filter.Text);
                foreach(var item in list.Where(w=>Text.Key(w.Label).Contains(q))){
                    var name=new StackPanel{Width=290,Margin=new Thickness(1,1,1,2)};
                    name.Children.Add(new TextBlock{Text=item.App,FontWeight=FontWeights.SemiBold,Foreground=Art.Color("#8FEBFF")});
                    name.Children.Add(new TextBlock{Text=Text.Short(Text.Mask(item.Title),90),FontSize=12,Margin=new Thickness(0,2,0,0),MaxHeight=35,TextTrimming=TextTrimming.CharacterEllipsis});
                    var opt=new Button{Content=name,Margin=new Thickness(0,3,6,2),ToolTip=item.Label};
                    System.Windows.Automation.AutomationProperties.SetName(opt,item.Label);
                    opt.Click+=delegate{selected=item;d.DialogResult=true;};
                    options.Children.Add(opt);
                }
                if(options.Children.Count==0)options.Children.Add(new TextBlock{Text="Nenhuma janela compatível. Abra o aplicativo, deixe a janela visível e tente de novo.",Margin=new Thickness(0,8,6,8)});
            };
            filter.TextChanged+=delegate{refresh();};
            refresh();d.Loaded+=delegate{filter.Focus();};
            try{return d.ShowDialog()==true?selected:null;}finally{dialog=null;}
        }
    }
}
