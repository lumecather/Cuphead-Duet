using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

internal static class Setup
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        using (var form = new Form { Text = "Cuphead / Дуэт", ClientSize = new Size(526,181),
            StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, Font = new Font("Segoe UI",10) })
        {
            var label = new Label { Left=18, Top=17, Width=490, Height=25, Text="Укажите папку, где находится Cuphead.exe" };
            var path = new TextBox { Left=18, Top=51, Width=405 };
            var browse = new Button { Left=431, Top=49, Width=77, Text="Обзор…" };
            browse.Click += delegate {
                using (var dlg = new FolderBrowserDialog { ShowNewFolderButton=false })
                    if (dlg.ShowDialog(form)==DialogResult.OK) path.Text=dlg.SelectedPath;
            };
            var install = new Button { Left=363, Top=115, Width=145, Height=36, Text="Установить" };
            install.Click += delegate {
                try {
                    Install(path.Text);
                    MessageBox.Show(form,"Готово. Запустите Cuphead через Steam и откройте меню F9.","Дуэт");
                    form.Close();
                } catch (Exception ex) { MessageBox.Show(form,ex.Message,"Установка"); }
            };
            form.AcceptButton=install;
            form.Controls.AddRange(new Control[]{ label, path, browse, install });
            Application.Run(form);
        }
    }

    public static void Install(string input)
    {
        string game = Path.GetFullPath(input.Trim().Trim('"'));
        if (!File.Exists(Path.Combine(game,"Cuphead.exe")) ||
            !File.Exists(Path.Combine(game,@"Cuphead_Data\Managed\Assembly-CSharp.dll")))
            throw new IOException("В этой папке не найдена игра. Выберите папку с Cuphead.exe.");
        if (Process.GetProcessesByName("Cuphead").Length != 0)
            throw new IOException("Закройте Cuphead и повторите установку.");

        string mod = Path.Combine(game,"CupheadCoop");
        Directory.CreateDirectory(mod);
        string backup = Path.Combine(mod,@"backup\" + Guid.NewGuid().ToString("N"));
        var rollback = new Stack<Action>();
        using (var mutex = new System.Threading.Mutex(false,"Local\\CupheadDuetInstall"))
        {
            bool locked;
            try { locked=mutex.WaitOne(0); }
            catch (System.Threading.AbandonedMutexException) { locked=true; }
            if (!locked) throw new IOException("Другой установщик уже работает.");
            try {
                foreach (string name in new[]{"0Harmony.dll","CupheadCoop.dll","LICENSE","LICENSE-Harmony.txt","LICENSE-Doorstop.txt","README.md","winhttp.dll","doorstop_config.ini"})
                {
                    string dest = Path.Combine(name=="winhttp.dll" || name=="doorstop_config.ini" ? game : mod,name);
                    byte[] bytes;
                    using (var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload."+name))
                    using (var buffer=new MemoryStream()) { source.CopyTo(buffer); bytes=buffer.ToArray(); }
                    bool exists=File.Exists(dest);
                    if (exists && File.ReadAllBytes(dest).SequenceEqual(bytes)) continue;
                    string temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try {
                        File.WriteAllBytes(temp,bytes);
                        if (exists) {
                            Directory.CreateDirectory(backup);
                            string old=Path.Combine(backup,name);
                            File.Copy(dest,old,false);
                            rollback.Push(delegate { File.Copy(old,dest,true); });
                            File.Copy(temp,dest,true);
                        } else {
                            File.Move(temp,dest);
                            rollback.Push(delegate { File.Delete(dest); });
                        }
                    } finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            } catch {
                while (rollback.Count>0) rollback.Pop()();
                throw;
            } finally { mutex.ReleaseMutex(); }
        }
    }
}
