// Launcher for "Psychonauts in the Rhombus of Ruin" (desktop mod): display mode, resolution, motion blur, save backups.
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO;
using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Windows.Forms;
using System.Reflection;
[assembly: AssemblyTitle("Rhombus of Ruin Launcher")]
static class Native {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct DEVMODE {
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string name; public short specVer, drvVer, size, extra; public int fields, posX, posY, orient, fixedOut;
    public short color, duplex, yres, tt, collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string form;
    public short logPixels; public int bpp, width, height, flags, freq, a, b, c, d, e, f, g, h; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool EnumDisplaySettingsW(string dev, int n, ref DEVMODE m);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
// Every text is a "Russian|English" pair; the language follows Windows until the player picks one
static class Lang {
  public static bool Ru = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
  public static string T(string pair) { int i = pair.IndexOf('|'); return i < 0 ? pair : Ru ? pair.Substring(0, i) : pair.Substring(i+1); }
}
class Settings {
  public string Mode = "borderless", Language; public int W, H; public int Blur = 50; public int Fps = -1;   // Fps: -1 = monitor rate (VSync), 0 = unlimited
  public static string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
  static string FilePath { get { return Path.Combine(Root, "RhombusLauncher.ini"); } }
  public Settings() { var b = Screen.PrimaryScreen.Bounds; W = b.Width; H = b.Height; }
  public static Settings Load() {
    var s = new Settings(); if (!File.Exists(FilePath)) return s;
    foreach (var line in File.ReadAllLines(FilePath)) { var p = line.Split(new[]{'='}, 2); if (p.Length < 2) continue; int n; int.TryParse(p[1], out n);
      if (p[0]=="Mode" && (p[1]=="fullscreen"||p[1]=="borderless"||p[1]=="window")) s.Mode = p[1];
      if (p[0]=="Language" && (p[1]=="ru"||p[1]=="en")) { s.Language = p[1]; Lang.Ru = p[1]=="ru"; }
      if (p[0]=="Width" && n>=640) s.W = n; if (p[0]=="Height" && n>=360) s.H = n; if (p[0]=="MotionBlur") s.Blur = n < 0 || n > 100 ? 50 : n; if (p[0]=="MaxFPS") s.Fps = n == 0 || n >= 30 ? n : -1; }
    return s; }
  public void Save() { File.WriteAllLines(FilePath, new[]{ "Mode="+Mode, "Width="+W, "Height="+H, "MotionBlur="+Blur, "MaxFPS="+Fps }.Concat(Language == null ? new string[0] : new[]{ "Language="+Language }).ToArray()); }
}
// Copies of the game's progress saves. Lives outside SaveGames so Steam Cloud never touches it.
static class Saves {
  static string Base = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PsychonautsInTheRhombusOfRuin");
  public static string Dir = Path.Combine(Base, @"Saved\SaveGames"), Store = Path.Combine(Base, "SaveBackups");
  static string pending;
  static readonly Dictionary<string,string> Chapters = new Dictionary<string,string>{ {"Jet","Самолёт|Jet"},{"JetFigment","Самолёт|Jet"},{"Bus","Автобус|Bus"},{"Sub","Подлодка|Submarine"},{"Train","Поезд|Train"},{"PathToBus","Путь к автобусу|Path to the bus"},{"OutpostPhase1","Аванпост, часть 1|Outpost, part 1"},{"OutpostPhase3","Аванпост, часть 3|Outpost, part 3"},{"OutpostPhase4","Аванпост, часть 4|Outpost, part 4"},{"PathToCruiseShip","Путь к лайнеру|Path to the cruise ship"},{"Submarine","Подлодка|Submarine"},{"OceanCrater","Океанский кратер|Ocean crater"},{"HangarCrater","Ангар|Hangar"},
    {"CruiseShip","Круизный лайнер|Cruise ship"},{"UFO","НЛО|UFO"},{"Outpost","Аванпост|Outpost"},{"LobotoShip","Корабль Лобото|Loboto's ship"},{"LobotoDollhouse","Кукольный дом Лобото|Loboto's dollhouse"},{"Bomber","Бомбардировщик|Bomber"} };
  public class Item { public string Folder, Title; public override string ToString() { return Title; } }
  static string[] Files(string d) { return !Directory.Exists(d) ? new string[0] : Directory.GetFiles(d, "*.sav").Where(f => Path.GetFileName(f).IndexOf("Settings", StringComparison.OrdinalIgnoreCase) < 0).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToArray(); }
  static byte[] Read(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite|FileShare.Delete)) { var b = new byte[s.Length]; int n = 0, r; while (n < b.Length && (r = s.Read(b, n, b.Length-n)) > 0) n += r; return b; } }
  static bool Valid(byte[] b) { return b.Length > 32 && b[0]=='G' && b[1]=='V' && b[2]=='A' && b[3]=='S'; }
  static Dictionary<string,byte[]> Load(string d) { return Files(d).ToDictionary(f => Path.GetFileName(f), f => Read(f)); }
  static string Hash(Dictionary<string,byte[]> m) { using (var h = System.Security.Cryptography.SHA256.Create()) return string.Join("|", m.Select(p => p.Key + ":" + BitConverter.ToString(h.ComputeHash(p.Value))).ToArray()); }
  static string[] Folders() { return !Directory.Exists(Store) ? new string[0] : Directory.GetDirectories(Store).Where(d => Files(d).Length > 0).OrderByDescending(d => d).ToArray(); }
  static string Chapter(string d) {
    foreach (var b in Load(d).Values) { var s = Encoding.GetEncoding(28591).GetString(b); int i = s.IndexOf("LevelGroup"); if (i < 0) continue;
      var m = System.Text.RegularExpressions.Regex.Match(s.Substring(i), "Group_([A-Za-z0-9_]+)"); if (m.Success) { string r; return Chapters.TryGetValue(m.Groups[1].Value, out r) ? Lang.T(r) : m.Groups[1].Value; } }
    return Lang.T("глава неизвестна|unknown chapter"); }
  public static List<Item> List() {
    var L = new List<Item>(); foreach (var d in Folders()) { var n = Path.GetFileName(d); DateTime t; string when = n.Length >= 19 && DateTime.TryParseExact(n.Substring(0,19), "yyyy-MM-dd_HH-mm-ss", null, System.Globalization.DateTimeStyles.None, out t) ? t.ToString(Lang.T("dd.MM.yyyy HH:mm:ss|yyyy-MM-dd HH:mm:ss")) : n;
      L.Add(new Item{ Folder = d, Title = when + "   " + Chapter(d) + (n.EndsWith("_before-restore") ? Lang.T("   (перед откатом)|   (before restoring)") : n.EndsWith("_manual") ? Lang.T("   (вручную)|   (made by hand)") : "") }); } return L; }
  // true if the current progress is stored (now or already); false if there is nothing valid to store
  public static bool Backup(string tag) {
    var cur = Load(Dir); if (cur.Count == 0 || !cur.Values.All(Valid)) return false;
    var h = Hash(cur); if (Folders().Any(d => Hash(Load(d)) == h)) return true;
    string name = Path.Combine(Store, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + tag), tmp = Path.Combine(Store, ".tmp-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tmp); foreach (var p in cur) File.WriteAllBytes(Path.Combine(tmp, p.Key), p.Value);
    if (Directory.Exists(name)) name += "_2"; Directory.Move(tmp, name); return true; }
  public static void Tick() {   // back up only when the files are unchanged between two looks, i.e. fully written
    try { var cur = Load(Dir); var h = Hash(cur); if (cur.Count > 0 && h == pending) Backup(""); pending = h; } catch (IOException) {} catch (UnauthorizedAccessException) {} }
  public static void Watch() {
    bool mine; using (var m = new System.Threading.Mutex(true, "RhombusSaveWatch", out mine)) { if (!mine) return;
      var start = DateTime.Now; bool seen = false; while (true) { bool run = Game.Running(); seen |= run; Tick(); if (!run && (seen || (DateTime.Now-start).TotalSeconds > 60)) break; System.Threading.Thread.Sleep(2000); }
      System.Threading.Thread.Sleep(1000); Tick(); GC.KeepAlive(m); } }
  public static string Restore(string folder) {
    if (Game.Running()) return Lang.T("Сначала закройте игру.|Close the game first."); var src = Load(folder);
    if (src.Count == 0 || !src.Values.All(Valid)) return Lang.T("Эта копия повреждена, сохранение не изменено.|This copy is damaged. Your save was not changed.");
    if (Files(Dir).Length > 0 && !Backup("_before-restore")) return Lang.T("Не удалось сохранить текущий прогресс, откат отменён.|Could not store the current progress, so nothing was restored.");
    Directory.CreateDirectory(Dir); foreach (var p in src) { var f = Path.Combine(Dir, p.Key); File.WriteAllBytes(f + ".new", p.Value); if (File.Exists(f)) File.Replace(f + ".new", f, null); else File.Move(f + ".new", f); File.SetLastWriteTime(f, DateTime.Now); }
    return null; }
}
class SavesForm : Form {
  ListBox list = new ListBox{ Dock = DockStyle.Fill, IntegralHeight = false };
  void Fill() { list.Items.Clear(); foreach (var i in Saves.List()) list.Items.Add(i); if (list.Items.Count > 0) list.SelectedIndex = 0; }
  static Button B(string t) { return new Button{ Text = t, AutoSize = true, Padding = new Padding(6,3,6,3) }; }
  public SavesForm() {
    Text = Lang.T("Сохранения|Saves"); Font = new Font("Segoe UI", 10f); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(560, 380); StartPosition = FormStartPosition.CenterParent; MinimizeBox = MaximizeBox = false; Padding = new Padding(12);
    var bar = new FlowLayoutPanel{ Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0,8,0,0) }; var load = B(Lang.T("Вернуть выбранное|Restore selected")); var now = B(Lang.T("Сделать копию|Make a copy")); var dir = B(Lang.T("Открыть папку|Open folder")); bar.Controls.AddRange(new Control[]{ load, now, dir });
    var hint = new Label{ Dock = DockStyle.Top, Height = 30, TextAlign = ContentAlignment.MiddleLeft, Text = Lang.T("Копии делаются сами, пока вы играете. Новые сверху.|Copies are made automatically while you play. Newest first.") }; Controls.Add(list); Controls.Add(hint); Controls.Add(bar);
    Fill();
    load.Click += delegate { var i = list.SelectedItem as Saves.Item; if (i == null) return;
      if (MessageBox.Show(this, Lang.T("Вернуть прогресс?\n\n|Restore this progress?\n\n") + i.Title + Lang.T("\n\nТекущий прогресс сначала сохранится отдельной копией.|\n\nYour current progress will be stored as a separate copy first."), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
      Try(delegate { return Saves.Restore(i.Folder) ?? Lang.T("Готово. Запустите игру и нажмите «Продолжить».|Done. Start the game and continue from there."); }); };
    now.Click += delegate { Try(delegate { return Saves.Backup("_manual") ? Lang.T("Текущий прогресс сохранён в копиях.|The current progress is stored in the copies.") : Lang.T("Сохранений игры пока нет.|There are no game saves yet."); }); };
    dir.Click += delegate { Directory.CreateDirectory(Saves.Store); Process.Start("explorer.exe", "\"" + Saves.Store + "\""); };
  }
  void Try(Func<string> f) { try { MessageBox.Show(this, f(), Text); } catch (Exception x) { MessageBox.Show(this, x.Message, Text); } Fill(); }
}
static class Game {
  public static bool Running() { return Process.GetProcesses().Any(p => p.ProcessName.StartsWith("PsychonautsInTheRhombusOfRuin-")); }
  const string Exe = @"PsychonautsInTheRhombusOfRuin\Binaries\Win64\PsychonautsInTheRhombusOfRuin-Win64-Shipping.exe";
  static void SetIni(string file, string section, Dictionary<string,string> kv) {   // only touches our keys in that section
    var lines = File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
    if (File.Exists(file) && !File.Exists(file+".launcher-backup")) File.Copy(file, file+".launcher-backup");
    int s = lines.FindIndex(l => l.Trim().Equals(section, StringComparison.OrdinalIgnoreCase));
    if (s < 0) { if (lines.Count>0 && lines[lines.Count-1]!="") lines.Add(""); lines.Add(section); s = lines.Count-1; }
    int e = lines.FindIndex(s+1, l => l.TrimStart().StartsWith("[")); if (e < 0) e = lines.Count;
    for (int i = e-1; i > s; i--) if (kv.Keys.Any(k => lines[i].TrimStart().StartsWith(k+"=", StringComparison.OrdinalIgnoreCase))) lines.RemoveAt(i);
    lines.InsertRange(s+1, kv.Select(p => p.Key+"="+p.Value)); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllLines(file, lines);
  }
  public static string Play(Settings s) {
    string exe = Path.Combine(Settings.Root, Exe);
    if (!File.Exists(exe)) return Lang.T("Не найден файл игры:\n|Game file not found:\n") + exe;
    if (Process.GetProcessesByName("steam").Length == 0) return Lang.T("Сначала запустите Steam.|Start Steam first.");
    if (Running()) return Lang.T("Игра уже запущена.|The game is already running.");
    if (!Fixes.OtherMod()) return "";
    var lib = Fixes.Library(); if (lib != null) return lib;
    var bad = Fixes.Ensure(); if (bad.Count > 0) MessageBox.Show(Lang.T("Часть исправлений не подошла к вашей версии файлов, игра запустится без них:\n\n|Some fixes do not match your version of the game files. The game will start without them:\n\n") + string.Join("\n", bad), "Rhombus of Ruin");
    string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"PsychonautsInTheRhombusOfRuin\Saved\Config\WindowsNoEditor\Engine.ini");
    // The engine's own frame smoothing caps the game at 62 fps; turn it off and use our limit instead.
    SetIni(cfg, "[/Script/Engine.Engine]", new Dictionary<string,string>{ {"bSmoothFrameRate","False"} });
    SetIni(cfg, "[SystemSettings]", new Dictionary<string,string>{ {"r.VSync", s.Fps<0?"1":"0"}, {"t.MaxFPS", s.Fps>0?s.Fps.ToString():"0"}, {"r.FullScreenMode", s.Mode=="fullscreen"?"0":"1"}, {"r.MotionBlurQuality", s.Blur>0?"4":"0"}, {"r.DefaultFeature.MotionBlur", s.Blur>0?"1":"0"}, {"r.MotionBlur.Scale", (s.Blur/100.0).ToString(System.Globalization.CultureInfo.InvariantCulture)} });
    var b = Screen.PrimaryScreen.Bounds; int w = s.Mode=="borderless"?b.Width:s.W, h = s.Mode=="borderless"?b.Height:s.H;
    string a = "-rhombus -nohmd "+(s.Mode=="window"?"-windowed":"-fullscreen")+" -ResX="+w+" -ResY="+h;
    Process.Start(new ProcessStartInfo(exe, a){ WorkingDirectory = Settings.Root, UseShellExecute = false });
    Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--watch"){ WorkingDirectory = Settings.Root, UseShellExecute = false }); return null;
  }
}
class MainForm : Form {
  Settings s = Settings.Load(); ComboBox mode = Box(), res = Box(); List<Size> sizes = new List<Size>();
  static ComboBox Box() { return new ComboBox{ DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(3,6,3,6) }; }
  static Label Lab(string t) { return new Label{ Text = t, AutoSize = true, Anchor = AnchorStyles.Left }; }
  static readonly int[] Blurs = { 0,25,50,100 }, Rates = { -1,60,90,120,144,0 }; static readonly string[] Modes = { "borderless","fullscreen","window" };
  public bool Reopen;   // the language was switched: show the window again
  public MainForm() {
    Text = Lang.T("Психонавты в Гибельном ромбе|Psychonauts in the Rhombus of Ruin"); Font = new Font("Segoe UI", 10f); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
    StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(440, 330); try { Icon = Icon.ExtractAssociatedIcon(Path.Combine(Settings.Root,"PsychonautsInTheRhombusOfRuin.exe")); } catch {}
    var t = new TableLayoutPanel{ Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 8, Padding = new Padding(14) };
    t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    mode.Items.AddRange(new object[]{ Lang.T("Полный экран без рамки|Borderless full screen"),Lang.T("Полный экран|Full screen"),Lang.T("В окне|Window") });
    var m = new Native.DEVMODE(); m.size = (short)Marshal.SizeOf(typeof(Native.DEVMODE)); var set = new HashSet<Size>();
    for (int i=0; Native.EnumDisplaySettingsW(Screen.PrimaryScreen.DeviceName, i, ref m); i++) if (m.width>=1024 && m.height>=720) set.Add(new Size(m.width,m.height));
    set.Add(Screen.PrimaryScreen.Bounds.Size); set.Add(new Size(s.W,s.H)); sizes = set.OrderByDescending(z=>z.Width).ThenByDescending(z=>z.Height).ToList();
    foreach (var z in sizes) res.Items.Add(z.Width+" × "+z.Height);
    t.Controls.Add(Lab(Lang.T("Режим экрана|Display mode")),0,0); t.Controls.Add(mode,1,0); t.Controls.Add(Lab(Lang.T("Разрешение|Resolution")),0,1); t.Controls.Add(res,1,1);
    var blur = Box(); blur.Items.AddRange(new object[]{ Lang.T("Выключено|Off"),Lang.T("Слабое|Low"),Lang.T("Среднее|Medium"),Lang.T("Сильное|High") }); int bi = Array.IndexOf(Blurs,s.Blur); blur.SelectedIndex = bi<0?2:bi; t.Controls.Add(Lab(Lang.T("Размытие в движении|Motion blur")),0,2); t.Controls.Add(blur,1,2);
    var fps = Box(); fps.Items.AddRange(new object[]{ Lang.T("По частоте монитора (VSync)|Monitor rate (VSync)"),"60","90","120","144",Lang.T("Без ограничения|Unlimited") }); int fi = Array.IndexOf(Rates,s.Fps); if (fi < 0) { fps.Items.Add(s.Fps.ToString()); fi = Rates.Length; } fps.SelectedIndex = fi; t.Controls.Add(Lab(Lang.T("Кадров в секунду|Frame rate")),0,3); t.Controls.Add(fps,1,3);
    var play = new Button{ Text = Lang.T("Играть|Play"), Dock = DockStyle.Fill, Height = 44, Margin = new Padding(3,14,3,3) }; t.Controls.Add(play,0,4); t.SetColumnSpan(play,2); var sv = new Button{ Text = Lang.T("Сохранения…|Saves…"), Dock = DockStyle.Fill, Height = 32 }; var ks = new Button{ Text = Lang.T("Клавиши…|Keys…"), Dock = DockStyle.Fill, Height = 32 }; t.Controls.Add(ks,0,5); t.SetColumnSpan(ks,2); ks.Click += delegate { try { Fixes.Ini(); using (var f = new KeysForm()) f.ShowDialog(this); } catch (Exception x) { MessageBox.Show(this, Lang.T("Не удалось открыть клавиши: |Could not open the keys: ") + x.Message, Text); } }; t.Controls.Add(sv,0,6); t.SetColumnSpan(sv,2); sv.Click += delegate { using (var f = new SavesForm()) f.ShowDialog(this); }; Controls.Add(t); AcceptButton = play;
    var lang = new LinkLabel{ Text = Lang.Ru ? "English" : "Русский", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3,6,3,0) }; t.Controls.Add(lang,0,7); t.SetColumnSpan(lang,2);
    mode.SelectedIndexChanged += delegate { res.Enabled = mode.SelectedIndex != 0; if (mode.SelectedIndex==0) res.SelectedIndex = sizes.IndexOf(Screen.PrimaryScreen.Bounds.Size); };
    res.SelectedIndex = sizes.IndexOf(new Size(s.W,s.H)); mode.SelectedIndex = Array.IndexOf(Modes,s.Mode);
    Action take = delegate { s.Mode = Modes[mode.SelectedIndex]; s.Blur = Blurs[blur.SelectedIndex]; if (fps.SelectedIndex < Rates.Length) s.Fps = Rates[fps.SelectedIndex]; s.W = sizes[res.SelectedIndex].Width; s.H = sizes[res.SelectedIndex].Height; };
    lang.LinkClicked += delegate { take(); s.Language = Lang.Ru ? "en" : "ru"; try { s.Save(); } catch (Exception x) { MessageBox.Show(this, x.Message, Text); return; } Reopen = true; Close(); };
    play.Click += delegate { take();
      try { s.Save(); var err = Game.Play(s); if (err == null) Close(); else if (err != "") MessageBox.Show(this, err, Text); } catch (Exception x) { MessageBox.Show(this, x.Message, Text); } };
  }
}
// Started from anywhere (say, Downloads), the program finds the game through Steam and moves in
static class Setup {
  const string Title = "Rhombus of Ruin", Common = @"steamapps\common\Psychonauts in the Rhombus of Ruin";
  public static bool InPlace(string d) { return File.Exists(Path.Combine(d, "PsychonautsInTheRhombusOfRuin.exe")); }
  static string Find() {
    var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; if (steam == null) return null; var L = new List<string>{ steam.Replace('/','\\') };
    var vdf = Path.Combine(L[0], @"steamapps\libraryfolders.vdf"); if (File.Exists(vdf)) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")) L.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
    return L.Select(l => Path.Combine(l, Common)).FirstOrDefault(InPlace); }
  public static int Move() {
    var g = Find(); if (g == null) { MessageBox.Show(Lang.T("Не нашёл игру. Положите этот файл в папку игры, рядом с PsychonautsInTheRhombusOfRuin.exe, и запустите оттуда.|The game was not found. Put this file into the game folder, next to PsychonautsInTheRhombusOfRuin.exe, and run it from there."), Title); return 1; }
    if (MessageBox.Show(Lang.T("Нашёл игру:\n|Game found:\n") + g + Lang.T("\n\nУстановить туда лаунчер?|\n\nInstall the launcher there?"), Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 1;
    var to = Path.Combine(g, "RhombusLauncher.exe"); try { File.Copy(Application.ExecutablePath, to, true); } catch (Exception x) { MessageBox.Show(Lang.T("Не получилось: |It did not work: ") + x.Message + Lang.T("\n\nЕсли игра или лаунчер открыты, закройте их.|\n\nIf the game or the launcher is open, close it."), Title); return 1; }
    Process.Start(new ProcessStartInfo(to){ WorkingDirectory = g, UseShellExecute = false }); return 0; }
}
static class Program { [STAThread] static int Main(string[] a) { Native.SetProcessDPIAware(); Application.EnableVisualStyles();
  if (!Setup.InPlace(Settings.Root)) return Setup.Move();
  if (a.Contains("--watch")) { Saves.Watch(); return 0; }
  if (a.Contains("--play")) { var e = Game.Play(Settings.Load()); if (e != null) { if (e != "") MessageBox.Show(e); return 1; } return 0; }
  for (bool again = true; again; ) using (var f = new MainForm()) { Application.Run(f); again = f.Reopen; } return 0; } }