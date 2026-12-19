using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretControl {
    sealed class MainForm : Form {
        readonly Engine engine;
        readonly ListView strategies = new ListView();
        readonly Button toggle = new Button(), test = new Button(), cancel = new Button();
        readonly Label status = new Label(), progress = new Label();
        readonly ComboBox game = new ComboBox(), youtube = new ComboBox(), ipset = new ComboBox();
        readonly TextBox tcp = new TextBox(), udp = new TextBox(), general = new TextBox(), excluded = new TextBox(), ipsExcluded = new TextBox();
        CancellationTokenSource cancellation;
        bool busy;
        readonly Color ink = Color.FromArgb(31, 41, 55), blue = Color.FromArgb(37, 99, 235);
        public MainForm() {
            engine = new Engine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "zapret"));
            Text = "Zapret Control · 2.0.0"; MinimumSize = new Size(920, 660); Size = new Size(1120, 780); StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10); BackColor = Color.FromArgb(248, 250, 252); ForeColor = ink;
            var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(24) };
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 72)); shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            var header = new Panel { Dock = DockStyle.Fill };
            var title = new Label { Text = "ZAPRET CONTROL", Font = new Font("Segoe UI", 19, FontStyle.Bold), AutoSize = true, Location = new Point(0, 1) };
            status.Text = "●  Остановлен  ·  Zapret 2.0.0"; status.AutoSize = true; status.ForeColor = Color.FromArgb(82, 98, 120); status.Location = new Point(3, 43);
            header.Controls.Add(title); header.Controls.Add(status); shell.Controls.Add(header, 0, 0);
            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildMain()); tabs.TabPages.Add(BuildSettings()); tabs.TabPages.Add(BuildLists()); tabs.TabPages.Add(BuildTools());
            shell.Controls.Add(tabs, 0, 1);
            progress.Dock = DockStyle.Fill; progress.Text = "Выбери стратегию и нажми «Запустить»."; progress.ForeColor = Color.FromArgb(82, 98, 120); shell.Controls.Add(progress, 0, 2);
            Controls.Add(shell);
            Shown += delegate {
                LoadData();
                var args=Environment.GetCommandLineArgs(); int index;
                if(args.Length==3 && Int32.TryParse(args[2],out index) && index>=0 && index<strategies.Items.Count) {
                    strategies.Items[index].Selected=true; strategies.Items[index].EnsureVisible();
                    if(args[1]=="--start") ToggleClick(this,EventArgs.Empty);
                    if(args[1]=="--test") TestClick(this,EventArgs.Empty);
                }
            };
            var monitor=new System.Windows.Forms.Timer { Interval=1500 }; monitor.Tick += delegate { if(!busy && toggle.Text.Contains("Остановить") && !engine.Running) { toggle.Text="▶  Запустить"; status.Text="●  Остановлен  ·  Zapret 2.0.0"; progress.Text="Процесс Zapret завершился."; } }; monitor.Start();
            FormClosing += (s, e) => { if (busy) { e.Cancel = true; MessageBox.Show("Сначала останови проверку и дождись её завершения."); return; } try { engine.Stop(); } catch { } };
        }
        Button MakeButton(string text, int width, bool primary) {
            var b = new Button { Text = text, Width = width, Height = 42, FlatStyle = FlatStyle.Flat, BackColor = primary ? blue : Color.White, ForeColor = primary ? Color.White : ink, Margin = new Padding(0, 0, 10, 8), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = primary ? blue : Color.FromArgb(203, 213, 225); return b;
        }
        TabPage Page(string name) { return new TabPage(name) { BackColor = Color.White, Padding = new Padding(16) }; }
        TabPage BuildMain() {
            var page = Page("Стратегии");
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            var intro = new Label { Dock = DockStyle.Fill, Text = "Выбери вариант запуска или проверь все стратегии по очереди.", ForeColor = Color.FromArgb(71, 85, 105) }; layout.Controls.Add(intro, 0, 0);
            strategies.Dock = DockStyle.Fill; strategies.View = View.Details; strategies.FullRowSelect = true; strategies.MultiSelect = false; strategies.HideSelection = false; strategies.GridLines = false;
            strategies.Columns.Add("Стратегия", 280); strategies.Columns.Add("Последняя проверка", 600); layout.Controls.Add(strategies, 0, 1);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0), WrapContents = false };
            CopyButton(toggle, MakeButton("▶  Запустить", 200, true)); toggle.Click += ToggleClick;
            CopyButton(test, MakeButton("Проверить все", 180, false)); test.Click += TestClick;
            CopyButton(cancel, MakeButton("Отменить проверку", 190, false)); cancel.Enabled = false; cancel.Click += delegate { if (cancellation != null) cancellation.Cancel(); };
            actions.Controls.Add(toggle); actions.Controls.Add(test); actions.Controls.Add(cancel); layout.Controls.Add(actions, 0, 2);
            layout.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(100, 116, 139), Text = "Как в тесте автора: HTTP, TLS 1.2 и TLS 1.3 без прокси. Видео и голос проверь вручную." }, 0, 3);
            page.Controls.Add(layout); return page;
        }
        void CopyButton(Button dst, Button src) { dst.Text=src.Text; dst.Width=src.Width; dst.Height=src.Height; dst.FlatStyle=src.FlatStyle; dst.BackColor=src.BackColor; dst.ForeColor=src.ForeColor; dst.Margin=src.Margin; dst.Cursor=src.Cursor; dst.FlatAppearance.BorderColor=src.FlatAppearance.BorderColor; src.Dispose(); }
        TabPage BuildSettings() {
            var page = Page("Настройки"); var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            AddCombo(panel, "Игровой фильтр", game, new[] { "disabled", "all", "tcp", "udp" });
            AddText(panel, "TCP-порты игр", tcp); AddText(panel, "UDP-порты игр", udp);
            AddCombo(panel, "YouTube WS", youtube, new[] { "disabled", "ws-fake", "ws-disorder", "ws-disorder2" });
            AddCombo(panel, "IPSet: none — выключен, any — все IP, loaded — список", ipset, new[] { "none", "any", "loaded" });
            var save = MakeButton("Сохранить настройки", 240, true); save.Click += delegate { SaveSettings(); }; panel.Controls.Add(save);
            panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(700,0), Text = "После изменения настроек останови и снова запусти стратегию. Штатный запуск может включить TCP timestamps в настройках Windows.", ForeColor = Color.FromArgb(100,116,139) });
            page.Controls.Add(panel); return page;
        }
        void AddCombo(FlowLayoutPanel p, string label, ComboBox box, string[] items) { p.Controls.Add(new Label { Text=label, AutoSize=true, Margin=new Padding(0,8,0,3) }); box.DropDownStyle=ComboBoxStyle.DropDownList; box.Width=520; box.Items.AddRange(items); p.Controls.Add(box); }
        void AddText(FlowLayoutPanel p, string label, TextBox box) { p.Controls.Add(new Label { Text=label, AutoSize=true, Margin=new Padding(0,8,0,3) }); box.Width=520; p.Controls.Add(box); }
        TabPage BuildLists() {
            var page=Page("Свои списки"); var tabs=new TabControl { Dock=DockStyle.Fill };
            AddEditor(tabs,"Домены",general,"list-general-user.txt"); AddEditor(tabs,"Исключённые домены",excluded,"list-exclude-user.txt"); AddEditor(tabs,"Исключённые IP",ipsExcluded,"ipset-exclude-user.txt"); page.Controls.Add(tabs); return page;
        }
        void AddEditor(TabControl tabs,string label,TextBox editor,string file) {
            var p=Page(label); editor.Multiline=true; editor.AcceptsReturn=true; editor.ScrollBars=ScrollBars.Both; editor.WordWrap=false; editor.Dock=DockStyle.Fill; editor.Font=new Font("Consolas",10);
            var b=MakeButton("Сохранить список",200,true); b.Dock=DockStyle.Bottom; b.Click += delegate { try { if(busy||engine.Running) throw new Exception("Останови стратегию и проверку перед сохранением списка."); File.WriteAllText(Path.Combine(engine.Root,"lists",file), editor.Text, new UTF8Encoding(false)); progress.Text="Список сохранён; перезапусти стратегию."; } catch(Exception ex) { Error(ex); } };
            p.Controls.Add(editor); p.Controls.Add(b); tabs.TabPages.Add(p);
        }
        TabPage BuildTools() {
            var page=Page("Инструменты"); var p=new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, WrapContents=false, AutoScroll=true };
            p.Controls.Add(new Label { AutoSize=true, MaximumSize=new Size(750,0), Text="Дополнительные функции автора: служба Windows, диагностика, обновление IPSet и hosts, замена fake-файлов и расширенный тест." });
            var b=MakeButton("Открыть service.bat",240,false); b.Click += delegate { try { if(busy||engine.Running) throw new Exception("Сначала останови стратегию и проверку."); Process.Start(new ProcessStartInfo(Path.Combine(engine.Root,"service.bat")) { UseShellExecute=true, WorkingDirectory=engine.Root }); } catch(Exception ex) { Error(ex); } }; p.Controls.Add(b);
            p.Controls.Add(new Label { AutoSize=true, MaximumSize=new Size(750,0), Text="Служба работает независимо от приложения. Для теста стратегий сначала останови её. При запуске стратегии авторский скрипт может включить TCP timestamps.", ForeColor=Color.FromArgb(100,116,139) });
            page.Controls.Add(p); return page;
        }
        void LoadData() {
            try {
                if (!File.Exists(Path.Combine(engine.Root,"bin","winws2.exe"))) throw new Exception("Не найдена папка zapret рядом с программой.");
                foreach(string file in engine.Strategies()) { var item=new ListViewItem(Path.GetFileNameWithoutExtension(file)); item.Tag=file; item.SubItems.Add("Не проверялась"); strategies.Items.Add(item); }
                if(strategies.Items.Count>0) strategies.Items[0].Selected=true;
                var gp=Path.Combine(engine.Root,"utils","game_filter.enabled"); var values=File.Exists(gp)?File.ReadAllLines(gp):new string[0];
                game.SelectedItem=Value(values,"mode","disabled"); if(game.SelectedIndex<0)game.SelectedIndex=0;
                tcp.Text=Value(values,"tcp","1024-65535"); udp.Text=Value(values,"udp","1024-65535");
                var yp=Path.Combine(engine.Root,"utils","youtube_ws.enabled"); youtube.SelectedItem=Value(File.Exists(yp)?File.ReadAllLines(yp):new string[0],"mode","ws-disorder"); if(youtube.SelectedIndex<0)youtube.SelectedIndex=0;
                string ip=File.ReadAllText(Path.Combine(engine.Root,"lists","ipset-all.txt")); ipset.SelectedItem=String.IsNullOrWhiteSpace(ip)?"any":ip.Contains("203.0.113.113/32")?"none":"loaded";
                general.Text=ReadList("list-general-user.txt"); excluded.Text=ReadList("list-exclude-user.txt"); ipsExcluded.Text=ReadList("ipset-exclude-user.txt");
            } catch(Exception ex) { Error(ex); toggle.Enabled=false; test.Enabled=false; }
        }
        string ReadList(string n) { string p=Path.Combine(engine.Root,"lists",n); return File.Exists(p)?File.ReadAllText(p):""; }
        static string Value(string[] lines,string key,string def) { foreach(string line in lines) if(line.StartsWith(key+"=",StringComparison.OrdinalIgnoreCase)) return line.Substring(key.Length+1).Trim(); return def; }
        static bool ValidPorts(string text) { foreach(string part in text.Split(',')) { if(!Regex.IsMatch(part,@"^\d{1,5}(-\d{1,5})?$"))return false; var n=part.Split('-').Select(Int32.Parse).ToArray(); if(n[0]<1||n[0]>65535||n.Length==2&&(n[1]<n[0]||n[1]>65535))return false; } return true; }
        void SaveSettings() {
            try {
                if(busy||engine.Running) throw new Exception("Останови стратегию и проверку перед сохранением настроек.");
                if(!ValidPorts(tcp.Text.Trim())||!ValidPorts(udp.Text.Trim())) throw new Exception("Порты: числа от 1 до 65535, например 443,1024-65535.");
                string list=Path.Combine(engine.Root,"lists","ipset-all.txt"), backup=list+".backup", current=File.ReadAllText(list), mode=(string)ipset.SelectedItem;
                bool loaded=!String.IsNullOrWhiteSpace(current)&&!current.Contains("203.0.113.113/32");
                if(mode=="loaded"&&!loaded&&!File.Exists(backup)) throw new Exception("Нет сохранённого IPSet. Обнови список через service.bat.");
                if(loaded && mode!="loaded") File.Copy(list,backup,true);
                if(mode=="loaded"&&!loaded) File.Copy(backup,list,true); else if(mode=="none") File.WriteAllText(list,"203.0.113.113/32\r\n",Encoding.ASCII); else if(mode=="any") File.WriteAllText(list,"",Encoding.ASCII);
                File.WriteAllText(Path.Combine(engine.Root,"utils","game_filter.enabled"),"mode="+game.SelectedItem+"\r\ntcp="+tcp.Text.Trim()+"\r\nudp="+udp.Text.Trim()+"\r\n",Encoding.ASCII);
                File.WriteAllText(Path.Combine(engine.Root,"utils","youtube_ws.enabled"),"mode="+youtube.SelectedItem+"\r\n",Encoding.ASCII);
                progress.Text="Настройки сохранены.";
            } catch(Exception ex) { Error(ex); }
        }
        bool EnsureAdmin(string action) {
            if(Engine.IsAdmin()) return true;
            int index=strategies.SelectedItems.Count>0?strategies.SelectedItems[0].Index:0;
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath,action+" "+index) { UseShellExecute=true, Verb="runas", WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory }); Close(); }
            catch(Exception ex) { Error(ex); }
            return false;
        }
        async void ToggleClick(object sender,EventArgs e) {
            if(busy) return; if(engine.Running) { try { engine.Stop(); status.Text="●  Остановлен  ·  Zapret 2.0.0"; toggle.Text="▶  Запустить"; progress.Text="Стратегия остановлена."; } catch(Exception ex){Error(ex);} return; }
            if(strategies.SelectedItems.Count==0){MessageBox.Show("Выбери стратегию.");return;}
            if(!EnsureAdmin("--start"))return; busy=true; toggle.Enabled=false; test.Enabled=false;
            try { var item=strategies.SelectedItems[0]; progress.Text="Запускаю " + item.Text + "..."; await engine.Start((string)item.Tag); status.Text="●  Запущен  ·  " + item.Text; toggle.Text="■  Остановить"; progress.Text="Стратегия запущена."; }
            catch(Exception ex){ Error(ex); } finally {busy=false;toggle.Enabled=true;test.Enabled=true;}
        }
        async void TestClick(object sender,EventArgs e) {
            if(busy||!EnsureAdmin("--test"))return;
            if(engine.Running) { MessageBox.Show("Сначала останови текущую стратегию."); return; }
            try { string conflict=engine.Conflict(); if(conflict!=null){MessageBox.Show(conflict);return;} } catch(Exception ex) { Error(ex); return; }
            cancellation=new CancellationTokenSource(); busy=true; toggle.Enabled=false;test.Enabled=false;cancel.Enabled=true; strategies.Enabled=false;
            try {
                string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"last-test.txt");
                File.WriteAllText(report,"Проверка стратегий: "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+Environment.NewLine+"HTTP, TLS 1.2, TLS 1.3 и ping по адресам автора; HTTP-ответ не гарантирует работу видео и голосовой связи."+Environment.NewLine+Environment.NewLine,new UTF8Encoding(false));
                for(int i=0;i<strategies.Items.Count;i++) {
                    cancellation.Token.ThrowIfCancellationRequested(); var item=strategies.Items[i]; progress.Text=String.Format("Проверка {0}/{1}: {2}",i+1,strategies.Items.Count,item.Text); item.SubItems[1].Text="Проверяется…";
                    try { await engine.Start((string)item.Tag); item.SubItems[1].Text=await engine.Probe(cancellation.Token); }
                    catch(OperationCanceledException){item.SubItems[1].Text="Отменено";throw;}
                    catch(Exception ex){item.SubItems[1].Text="Ошибка запуска: "+ex.Message;}
                    finally {engine.Stop();}
                    File.AppendAllText(report,item.Text+"  |  "+item.SubItems[1].Text+Environment.NewLine+(item.SubItems[1].Text.StartsWith("Ошибка")?"":engine.ProbeDetails+Environment.NewLine)+Environment.NewLine,new UTF8Encoding(false));
                }
                progress.Text="Проверка завершена. Результаты сохранены в last-test.txt.";
            } catch(OperationCanceledException){progress.Text="Проверка отменена.";} catch(Exception ex){Error(ex);} finally { try{engine.Stop();}catch{} cancellation.Dispose();cancellation=null;busy=false;toggle.Enabled=true;test.Enabled=true;cancel.Enabled=false;strategies.Enabled=true; }
        }
        void Error(Exception ex) { progress.Text="Ошибка: " + ex.Message; MessageBox.Show(ex.Message,"Zapret Control",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
    }
}
