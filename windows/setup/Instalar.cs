using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Salto {
    static class Installer {
        public static string Copy(string folder,string menu) {
            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(menu);
            var target=Path.Combine(folder,"Salto.exe");
            var link=Path.Combine(menu,"Salto - IzzyTech.lnk");
            string tmp=target+"."+Guid.NewGuid().ToString("N");
            using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Salto.exe"))
            using(var file=File.Create(tmp)) resource.CopyTo(file);
            if(File.Exists(target)) File.Replace(tmp,target,null);
            else File.Move(tmp,target);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=shell.CreateShortcut(link);
            shortcut.TargetPath=target;
            shortcut.WorkingDirectory=folder;
            shortcut.Description="Salto • Assistente Airi";
            shortcut.Save();
            return target;
        }
        [STAThread] static int Main(string[] args) {
            try {
                if(args.Length==1&&args[0]=="--teste"){
                    var temp=Path.Combine(Path.GetTempPath(),"teste-salto-"+Guid.NewGuid().ToString("N"));
                    try {
                        Copy(temp,temp);
                        string file=Copy(temp,temp);
                        return File.Exists(file)&&File.Exists(Path.Combine(temp,"Salto - IzzyTech.lnk"))&&
                            AssemblyName.GetAssemblyName(file).Name=="Salto"?0:1;
                    } finally {if(Directory.Exists(temp))Directory.Delete(temp,true);}
                }
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","IzzyTech","Salto");
                var message="Instalar ou atualizar Salto 2.1.1 beta nesta conta?\n\n"+folder+"\n\nCria um atalho no menu Iniciar. Feche o Salto antes de atualizar. Os ajustes serão mantidos.";
                if(MessageBox.Show(message,"Salto • IzzyTech",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return 0;
                var target=Copy(folder,Environment.GetFolderPath(Environment.SpecialFolder.Programs));
                if(MessageBox.Show("Instalação concluída. Abrir agora?","Salto",MessageBoxButtons.YesNo)==DialogResult.Yes) Process.Start(target);
                return 0;
            } catch(Exception e) {
                if(args.Length==0)MessageBox.Show("Falha ao instalar. A versão portátil pode ser aberta diretamente.\n"+e.Message,"Salto");
                return 1;
            }
        }
    }
}
