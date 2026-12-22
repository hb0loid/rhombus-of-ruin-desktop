// Keys. The game's own DefaultInput.ini (read from the player's copy) knows the gamepad and the developers' leftover keyboard
// bindings. We keep its gamepad part, put our keyboard and mouse part in place of the rest and store the result in a small package
// that loads after the game's; the game's files stay as they are. Camera keys live in RhombusLean.ini.
using System; using System.Collections.Generic; using System.Drawing; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using System.Security.Cryptography; using System.Text; using System.Text.RegularExpressions; using System.Windows.Forms;

class Key {   // Vk = Windows code (wheel: 1001/1002), Ue = the engine's name, Ru = what the player sees
  public int Vk; public string Ue, Ru;
  public static readonly List<Key> All = Make();
  static List<Key> Make() {
    var L = new List<Key>(); Action<int,string,string> a = (v,u,r) => L.Add(new Key{ Vk = v, Ue = u, Ru = r });
    a(1,"LeftMouseButton","ЛКМ|Left click"); a(2,"RightMouseButton","ПКМ|Right click"); a(4,"MiddleMouseButton","Средняя кнопка|Middle click"); a(5,"ThumbMouseButton","Боковая кнопка 1|Side button 1"); a(6,"ThumbMouseButton2","Боковая кнопка 2|Side button 2");
    a(1001,"MouseScrollUp","Колесо вверх|Wheel up"); a(1002,"MouseScrollDown","Колесо вниз|Wheel down");
    a(8,"BackSpace","Backspace"); a(9,"Tab","Tab"); a(13,"Enter","Enter"); a(20,"CapsLock","Caps Lock"); a(27,"Escape","Esc"); a(32,"SpaceBar","Пробел|Space"); a(33,"PageUp","Page Up"); a(34,"PageDown","Page Down"); a(35,"End","End"); a(36,"Home","Home");
    a(37,"Left","Стрелка влево|Left arrow"); a(38,"Up","Стрелка вверх|Up arrow"); a(39,"Right","Стрелка вправо|Right arrow"); a(40,"Down","Стрелка вниз|Down arrow"); a(45,"Insert","Insert");
    var d = new[]{ "Zero","One","Two","Three","Four","Five","Six","Seven","Eight","Nine" };
    for (int i = 0; i < 10; i++) { a(48+i, d[i], i.ToString()); a(96+i, "NumPad"+d[i], "Num "+i); }
    for (int i = 0; i < 26; i++) { var c = ((char)(65+i)).ToString(); a(65+i, c, c); }
    a(106,"Multiply","Num *"); a(107,"Add","Num +"); a(109,"Subtract","Num -"); a(110,"Decimal","Num ."); a(111,"Divide","Num /");
    for (int i = 1; i <= 12; i++) a(111+i, "F"+i, "F"+i);
    a(160,"LeftShift","Левый Shift|Left Shift"); a(161,"RightShift","Правый Shift|Right Shift"); a(162,"LeftControl","Левый Ctrl|Left Ctrl"); a(163,"RightControl","Правый Ctrl|Right Ctrl"); a(164,"LeftAlt","Левый Alt|Left Alt"); a(165,"RightAlt","Правый Alt|Right Alt");
    return L; }
  public static Key ByVk(int v) { return All.FirstOrDefault(k => k.Vk == v); }
  public static Key ByUe(string u) { return All.FirstOrDefault(k => k.Ue.Equals(u, StringComparison.OrdinalIgnoreCase)); }
  public static string Name(string ue) { if (ue == null) return "—"; var k = ByUe(ue); return k == null ? ue : Lang.T(k.Ru); }
}
class KeyRow {
  public string Title, Group, Action, Axis, Fixed, Cam; public int Scale;   // Cam = key name in RhombusLean.ini
  public List<string> Keys = new List<string>();                            // engine names; null = empty place
  public string Get(int i) { return i < Keys.Count ? Keys[i] : null; }
  public void Set(int i, string k) { while (Keys.Count <= i) Keys.Add(null); Keys[i] = k; }
  public IEnumerable<string> Used { get { return Keys.Where(k => k != null).Distinct(); } }
}
static class Controls {
  const string MainG = "Действия|Actions", CamG = "Полёт камеры (только у перископа)|Camera flight (only at the periscope)", TkG = "Телекинез: предмет в руках|Telekinesis: held object", MenuG = "Меню|Menu";
  static string Paks { get { return Path.Combine(Settings.Root, @"PsychonautsInTheRhombusOfRuin\Content\Paks"); } }
  public static string GamePak { get { return Path.Combine(Paks, "PsychonautsInTheRhombusOfRuin-WindowsNoEditor.pak"); } }
  public static string OurPak { get { return Path.Combine(Paks, "ZZ_RhombusControls_P.pak"); } }
  public static string LeanIni { get { return Path.Combine(Settings.Root, @"PsychonautsInTheRhombusOfRuin\Binaries\Win64\RhombusLean.ini"); } }
  const string IniDir = "../../../PsychonautsInTheRhombusOfRuin/Config/";
  static readonly Dictionary<string,string> Start = new Dictionary<string,string>{   // our layout; "axis+1" = that direction of an axis
    {"Poke","LeftMouseButton SpaceBar"},{"Clairvoyance","RightMouseButton"},{"Psi Blast","Q"},{"Telekinesis","E"},{"Pyro","F"},{"Pause","P"},{"ResetViewToFront","T"},{"HoldTargetIndicator","M"},
    {"TKDistMore","MouseScrollUp"},{"TKDistLess","MouseScrollDown"},{"TKPitch-1","Up"},{"TKPitch+1","Down"},{"TKYaw-1","Left"},{"TKYaw+1","Right"},{"TKRoll+1","Z"},{"TKRoll-1","X"},{"SliderLeft","A"},{"SliderRight","D"},{"MenuCancel","BackSpace"} };
  const double Feel = 0.07;   // the game's own mouse sensitivity = 100%
  static void Default(List<KeyRow> rows) { foreach (var r in rows.Where(q => q.Cam == null)) { r.Keys.Clear(); r.Keys.AddRange(Start[r.Action ?? r.Axis+(r.Scale > 0 ? "+1" : "-1")].Split(' ')); } }
  public static string ReadIni(string pak) { return Encoding.UTF8.GetString(Pak.Read(pak, IniDir + "DefaultInput.ini")); }
  static readonly string[] Inis = { "DefaultInput.ini", "DefaultInputOculus.ini", "DefaultInputVive.ini" };
  static readonly Dictionary<string,int> CamDefaults = new Dictionary<string,int>{ {"KeyForward",87},{"KeyBack",83},{"KeyLeft",65},{"KeyRight",68},{"KeyUp",160},{"KeyDown",162},{"KeyHome",82} };

  public static List<KeyRow> Rows() {
    var L = new List<KeyRow>();
    Action<string,string,string> a = (t,n,f) => L.Add(new KeyRow{ Group = MainG, Title = t, Action = n, Fixed = f });
    a(Lang.T("Взаимодействие|Interact"),"Poke","Enter"); a(Lang.T("Ясновидение|Clairvoyance"),"Clairvoyance",null); a(Lang.T("Пси-удар|Psi blast"),"Psi Blast",null); a(Lang.T("Телекинез|Telekinesis"),"Telekinesis",null); a(Lang.T("Пирокинез|Pyrokinesis"),"Pyro",null);
    a(Lang.T("Пауза|Pause"),"Pause","Escape"); a(Lang.T("Повернуть взгляд вперёд|Look forward"),"ResetViewToFront",null); a(Lang.T("Показать прицел|Show pointer"),"HoldTargetIndicator",null);
    Action<string,string> c = (t,n) => L.Add(new KeyRow{ Group = CamG, Title = t, Cam = n });
    c(Lang.T("Вперёд, куда смотришь|Forward, where you look"),"KeyForward"); c(Lang.T("Назад|Back"),"KeyBack"); c(Lang.T("Влево|Left"),"KeyLeft"); c(Lang.T("Вправо|Right"),"KeyRight"); c(Lang.T("Вверх|Up"),"KeyUp"); c(Lang.T("Вниз|Down"),"KeyDown"); c(Lang.T("Вернуть камеру на место|Return the camera"),"KeyHome");
    Action<string,string,string,int> x = (t,n,ax,s) => L.Add(new KeyRow{ Group = TkG, Title = t, Action = n, Axis = ax, Scale = s });
    x(Lang.T("Дальше|Farther"),"TKDistMore","TKDistance",1); x(Lang.T("Ближе|Closer"),"TKDistLess","TKDistance",-1); x(Lang.T("Наклонить: стрелка вверх|Tilt: up arrow"),null,"TKPitch",-1); x(Lang.T("Наклонить: стрелка вниз|Tilt: down arrow"),null,"TKPitch",1);
    x(Lang.T("Повернуть влево|Turn left"),null,"TKYaw",-1); x(Lang.T("Повернуть вправо|Turn right"),null,"TKYaw",1); x(Lang.T("Крен в одну сторону|Roll one way"),null,"TKRoll",1); x(Lang.T("Крен в другую сторону|Roll the other way"),null,"TKRoll",-1);
    L[L.Count-6].Title = Lang.T("Наклонить в одну сторону|Tilt one way"); L[L.Count-5].Title = Lang.T("Наклонить в другую сторону|Tilt the other way");
    Action<string,string> m = (t,n) => L.Add(new KeyRow{ Group = MenuG, Title = t, Action = n });
    m(Lang.T("Ползунок влево|Slider left"),"SliderLeft"); m(Lang.T("Ползунок вправо|Slider right"),"SliderRight"); m(Lang.T("Назад|Back"),"MenuCancel");
    return L; }

  // ---- DefaultInput.ini
  static readonly Regex Map = new Regex(@"^\+(Action|Axis)Mappings=\((?:Action|Axis)Name=""([^""]+)"",Key=(\w+),(.*)\)\s*$"), Sens = new Regex(@"(AxisKeyName=""Mouse[XY]"".*?Sensitivity=)([0-9.]+)");
  static double Num(string s) { return double.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }
  static KeyRow Owner(List<KeyRow> rows, Match m) {   // row a mapping line belongs to; null = not shown in the window
    bool axis = m.Groups[1].Value == "Axis"; string n = m.Groups[2].Value, tail = m.Groups[4].Value;
    if (axis) { if (!tail.StartsWith("Scale=")) return null; int s = Math.Sign(Num(tail.Substring(6))); return rows.FirstOrDefault(r => r.Axis == n && r.Scale == s); }
    return tail.IndexOf("=True", StringComparison.OrdinalIgnoreCase) >= 0 ? null : rows.FirstOrDefault(r => r.Action == n); }
  static string[] Lines(string s) { return s.Replace("\r\n","\n").Split('\n'); }
  public static void ParseGame(string ini, List<KeyRow> rows) {
    foreach (var r in rows.Where(q => q.Cam == null)) r.Keys.Clear();
    foreach (var l in Lines(ini)) { var m = Map.Match(l); if (!m.Success) continue; var r = Owner(rows, m); var k = m.Groups[3].Value; if (r != null && !Pad(k) && k != r.Fixed && !r.Keys.Contains(k)) r.Keys.Add(k); } }
  static bool Pad(string key) { return key.StartsWith("Gamepad_") || key == "None"; }
  public static int Sensitivity(string ini) { foreach (var l in Lines(ini)) if (l.StartsWith("+")) { var a = Sens.Match(l); if (a.Success) return (int)Math.Round(100*Num(a.Groups[2].Value)/Feel); } return 100; }
  static readonly HashSet<string> Leftover = new HashSet<string>{ "MoveForward","MoveRight","TurnRate","StartGame","PressButtonGamepad" };
  public static string BuildIni(string stock, List<KeyRow> rows, int sens) {
    var o = new List<string>(); int at = -1;
    foreach (var l in Lines(stock)) { var m = Map.Match(l);
      if (m.Success && !Pad(m.Groups[3].Value) && (Owner(rows, m) != null || Leftover.Contains(m.Groups[2].Value) || m.Groups[2].Value.StartsWith("Debug"))) { if (at < 0) at = o.Count; continue; }
      if (l.StartsWith("bEnableMouseSmoothing=")) { o.Add("bEnableMouseSmoothing=False"); continue; }
      if (l.StartsWith("bEnableFOVScaling=")) { o.Add("bEnableFOVScaling=False"); continue; }
      o.Add(l.StartsWith("+") ? Sens.Replace(l, q => q.Groups[1].Value + (Feel*sens/100).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture)) : l); }
    var g = new List<string>(); Action<string,string> act = (n,k) => g.Add("+ActionMappings=(ActionName=\""+n+"\",Key="+k+",bShift=False,bCtrl=False,bAlt=False,bCmd=False)");
    foreach (var r in rows.Where(q => q.Cam == null)) { if (r.Fixed != null) act(r.Action, r.Fixed);
      foreach (var k in r.Used) if (r.Axis != null && !(r.Action != null && k.StartsWith("MouseScroll"))) g.Add("+AxisMappings=(AxisName=\""+r.Axis+"\",Key="+k+",Scale="+r.Scale+".000000)"); else if (k != r.Fixed) act(r.Action, k); }
    // the game's "press any action button": everything that interacts plus the first key of every power
    var any = new List<string>{ "Enter" }; any.AddRange(rows.First(r => r.Action == "Poke").Used); foreach (var n in new[]{ "Clairvoyance","Psi Blast","Telekinesis","Pyro" }) any.AddRange(rows.First(r => r.Action == n).Used.Take(1));
    foreach (var k in any.Distinct()) act("PressButtonGamepad", k);
    foreach (var k in new[]{ "Enter" }.Concat(rows.First(r => r.Action == "Poke").Used).Distinct()) act("StartGame", k);
    o.InsertRange(at < 0 ? o.Count : at, g); return string.Join("\r\n", o); }

  // ---- RhombusLean.ini
  static readonly Encoding Utf = new UTF8Encoding(false);
  public static void ReadCamera(List<KeyRow> rows, bool defaults) {
    var cur = new Dictionary<string,int>(CamDefaults, StringComparer.OrdinalIgnoreCase);
    if (!defaults && File.Exists(LeanIni)) { bool on = false; foreach (var l in File.ReadAllLines(LeanIni)) { var t = l.Trim(); if (t.StartsWith("[")) on = t.Equals("[Lean]", StringComparison.OrdinalIgnoreCase); var p = t.Split('='); int v; if (on && p.Length == 2 && cur.ContainsKey(p[0].Trim()) && int.TryParse(p[1].Trim(), out v)) cur[p[0].Trim()] = v; } }
    foreach (var r in rows.Where(q => q.Cam != null)) { r.Keys.Clear(); var k = Key.ByVk(cur[r.Cam]); if (k != null) r.Keys.Add(k.Ue); else if (cur[r.Cam] != 0) r.Keys.Add("#"+cur[r.Cam]); } }
  static string CameraText(List<KeyRow> rows) {
    var lines = (File.Exists(LeanIni) ? File.ReadAllText(LeanIni) : "[Lean]\r\n").Replace("\r\n","\n").Split('\n').ToList();
    int s = lines.FindIndex(l => l.Trim().Equals("[Lean]", StringComparison.OrdinalIgnoreCase)); if (s < 0) { lines.Insert(0, "[Lean]"); s = 0; }
    foreach (var r in rows.Where(q => q.Cam != null)) { var u = r.Get(0); int vk = u == null ? 0 : u[0] == '#' ? int.Parse(u.Substring(1)) : Key.ByUe(u).Vk; string line = r.Cam+"="+vk;
      int e = lines.FindIndex(s+1, l => l.TrimStart().StartsWith("[")); if (e < 0) e = lines.Count;
      int i = lines.FindIndex(s+1, e-s-1, l => l.TrimStart().StartsWith(r.Cam+"=", StringComparison.OrdinalIgnoreCase)); if (i >= 0) lines[i] = line; else lines.Insert(s+1, line); }
    return string.Join("\r\n", lines); }

  public static List<KeyRow> Load(bool defaults, out int sens) {
    var rows = Rows(); sens = 100; if (!defaults && File.Exists(OurPak)) { string ini = ReadIni(OurPak); ParseGame(ini, rows); sens = Sensitivity(ini); } else Default(rows);
    ReadCamera(rows, defaults); return rows; }
  static byte[] Pack(List<KeyRow> rows, int sens) { var d = Utf.GetBytes(BuildIni(ReadIni(GamePak), rows, sens)); return Pak.Build(Inis.Select(n => new KeyValuePair<string,byte[]>(IniDir + n, d)).ToArray()); }
  // Before every start: the package is there and built the way this version builds it; the player's keys stay
  public static void Ensure() { int sens; var rows = Load(false, out sens); var p = Pack(rows, sens); if (!File.Exists(OurPak) || !File.ReadAllBytes(OurPak).SequenceEqual(p)) Put(OurPak, p); }
  static void Put(string file, byte[] data) { File.WriteAllBytes(file+".new", data); if (File.Exists(file)) File.Replace(file+".new", file, null); else File.Move(file+".new", file); }
  public static void Save(List<KeyRow> rows, int sens) {
    if (Game.Running()) throw new InvalidOperationException(Lang.T("Сначала закройте игру: пока она открыта, клавиши не сохранить.|Close the game first: keys cannot be saved while it is open."));
    string cam = CameraText(rows); Put(OurPak, Pack(rows, sens));
    Put(LeanIni, Utf.GetBytes(cam)); }

  public static List<string> Conflicts(List<KeyRow> rows, HashSet<string> marks) {   // marks: "row:column"
    var res = new List<string>();
    for (int i = 0; i < rows.Count; i++) for (int j = i+1; j < rows.Count; j++) { var a = rows[i]; var b = rows[j]; if (a.Group != b.Group && (a.Group == MenuG || b.Group == MenuG || (a.Group == CamG && b.Group == TkG))) continue;
      foreach (var k in a.Used.Concat(new[]{ a.Fixed }).Where(q => q != null).Distinct().Where(q => b.Fixed == q || b.Used.Contains(q))) {
        res.Add(Key.Name(k)+Lang.T(": «|: \"")+a.Title+Lang.T("» и «|\" and \"")+b.Title+Lang.T("»|\"")); marks.Add(i+":"+a.Keys.IndexOf(k)); marks.Add(j+":"+b.Keys.IndexOf(k)); } }
    return res; }
}
class KeysForm : Form, IMessageFilter {
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint c, uint t);
  readonly DataGridView g = new DataGridView(); readonly Label hint = new Label(); readonly NumericUpDown sens = new NumericUpDown(); readonly Button save;
  List<KeyRow> rows; int row = -1, col; bool dirty, filling;
  static string Idle { get { return Lang.T("Щёлкните по клавише и нажмите новую. Колесо и кнопки мыши тоже подходят.|Click a key and press a new one. The mouse wheel and buttons work too."); } }
  static Button B(string t) { return new Button{ Text = t, AutoSize = true, Padding = new Padding(6,3,6,3) }; }
  public KeysForm() {
    Text = Lang.T("Клавиши|Keys"); Font = new Font("Segoe UI", 10f); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(640, 620); MinimumSize = new Size(560, 400); StartPosition = FormStartPosition.CenterParent; MinimizeBox = MaximizeBox = false; Padding = new Padding(12); ShowInTaskbar = false;
    g.Dock = DockStyle.Fill; g.ReadOnly = true; g.AllowUserToAddRows = g.AllowUserToDeleteRows = g.AllowUserToResizeRows = g.AllowUserToResizeColumns = g.RowHeadersVisible = g.MultiSelect = false; g.BackgroundColor = SystemColors.Window; g.BorderStyle = BorderStyle.FixedSingle;
    g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill; g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize; g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells; g.DefaultCellStyle.Padding = new Padding(3); g.EnableHeadersVisualStyles = false; g.StandardTab = true;
    g.Columns.Add("a",Lang.T("Действие|Action")); g.Columns.Add("k1",Lang.T("Клавиша|Key")); g.Columns.Add("k2",Lang.T("Ещё одна|Another")); g.Columns[0].FillWeight = 48; g.Columns[1].FillWeight = g.Columns[2].FillWeight = 26; foreach (DataGridViewColumn c in g.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
    hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = 86; hint.Padding = new Padding(0,8,0,0);
    var bar = new FlowLayoutPanel{ Dock = DockStyle.Bottom, AutoSize = true }; save = B(Lang.T("Сохранить|Save")); var def = B(Lang.T("По умолчанию|Defaults")); sens.Minimum = 10; sens.Maximum = 500; sens.Increment = 10; sens.Width = 70; sens.Margin = new Padding(3,6,3,3);
    bar.Controls.AddRange(new Control[]{ save, def, new Label{ Text = Lang.T("Чувствительность мыши, %|Mouse sensitivity, %"), AutoSize = true, Margin = new Padding(24,9,3,3) }, sens }); Controls.Add(g); Controls.Add(hint); Controls.Add(bar);
    int s; rows = Controls_Load(false, out s); Fill(); SetSens(s);
    g.CellMouseClick += (o,e) => { if (e.Button == MouseButtons.Left) Begin(e.RowIndex, e.ColumnIndex); };
    g.KeyDown += (o,e) => { if (e.KeyCode == Keys.Enter && g.CurrentCell != null) { e.Handled = true; Begin(g.CurrentCell.RowIndex, g.CurrentCell.ColumnIndex); } };
    sens.ValueChanged += delegate { if (!filling) dirty = true; };
    def.Click += delegate { int d; rows = Controls_Load(true, out d); SetSens(d); dirty = true; Fill(); };
    save.Click += delegate { if (DoSave()) { DialogResult = DialogResult.OK; } };
    FormClosing += (o,e) => { End(); if (dirty && DialogResult != DialogResult.OK) { var a = MessageBox.Show(this, Lang.T("Сохранить новые клавиши?|Save the new keys?"), Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question); if (a == DialogResult.Cancel || (a == DialogResult.Yes && !DoSave())) e.Cancel = true; } };
    Deactivate += delegate { End(); };
  }
  static List<KeyRow> Controls_Load(bool d, out int s) { return global::Controls.Load(d, out s); }
  void SetSens(int v) { filling = true; sens.Value = Math.Max(sens.Minimum, Math.Min(sens.Maximum, v)); filling = false; }
  bool DoSave() { try { global::Controls.Save(rows, (int)sens.Value); dirty = false; return true; } catch (Exception x) { MessageBox.Show(this, x.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; } }
  void Fill() {
    var marks = new HashSet<string>(); var bad = global::Controls.Conflicts(rows, marks); int top = g.FirstDisplayedScrollingRowIndex; Point cur = g.CurrentCell == null ? new Point(1,1) : g.CurrentCellAddress; g.Rows.Clear(); string grp = null;
    for (int i = 0; i < rows.Count; i++) { var r = rows[i];
      if (r.Group != grp) { grp = r.Group; int h = g.Rows.Add(Lang.T(grp),"",""); g.Rows[h].Tag = -1; g.Rows[h].DefaultCellStyle.BackColor = g.Rows[h].DefaultCellStyle.SelectionBackColor = SystemColors.Control; g.Rows[h].DefaultCellStyle.SelectionForeColor = SystemColors.ControlText; g.Rows[h].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold); }
      int n = g.Rows.Add(r.Title + (r.Fixed == null ? "" : "  (" + Key.Name(r.Fixed) + Lang.T(" — всегда)| always)")), Show(r,0), r.Cam != null ? "" : Show(r,1)); g.Rows[n].Tag = i;
      if (r.Cam != null) g.Rows[n].Cells[2].Style.BackColor = SystemColors.Control;
      for (int c = 0; c < 2; c++) if (marks.Contains(i+":"+c)) { g.Rows[n].Cells[c+1].Style.BackColor = Color.FromArgb(255,226,170); g.Rows[n].Cells[c+1].Style.ForeColor = Color.Black; } }
    if (cur.Y >= 0 && cur.Y < g.Rows.Count) g.CurrentCell = g.Rows[cur.Y].Cells[Math.Max(0,cur.X)]; if (top > 0 && top < g.Rows.Count) g.FirstDisplayedScrollingRowIndex = top;
    hint.Text = bad.Count == 0 ? Idle : Idle + Lang.T("\nОдна клавиша на два действия сразу:\n|\nOne key for two actions at once:\n") + string.Join("\n", bad.Take(2)) + (bad.Count > 2 ? Lang.T("  и ещё |  and more: ") + (bad.Count-2) : ""); }
  static string Show(KeyRow r, int i) { var k = r.Get(i); return k != null && k[0] == '#' ? Lang.T("Код |Code ") + k.Substring(1) : Key.Name(k); }
  void Begin(int y, int x) {
    if (y < 0 || x < 1) return; int i = (int)g.Rows[y].Tag; if (i < 0 || (rows[i].Cam != null && x > 1)) return;
    End(); row = i; col = x-1; g.CurrentCell = g.Rows[y].Cells[x]; g.Rows[y].Cells[x].Value = Lang.T("Нажмите…|Press…"); hint.Text = Lang.T("«|\"") + rows[i].Title + Lang.T("»: нажмите новую клавишу.\nEsc — отмена, Delete — убрать клавишу.|\": press a new key.\nEsc to cancel, Delete to clear."); Application.AddMessageFilter(this); }
  void End() { if (row < 0) return; row = -1; Application.RemoveMessageFilter(this); Fill(); }
  void Take(Key k, string why) {
    var r = rows[row]; int c = col; if (k != null && k.Vk > 1000 && (r.Cam != null || (r.Axis != null && r.Action == null))) { k = null; why = Lang.T("Колесо сюда не подходит: действие работает, пока клавиша зажата.|The wheel does not fit here: the action works while the key is held."); }
    if (why != null) { End(); hint.Text = why; return; }
    int at = k == null ? -1 : r.Keys.IndexOf(k.Ue); if (at >= 0 && at != c) r.Set(at, null);
    r.Set(c, k == null ? null : k.Ue); dirty = true; End(); }
  public bool PreFilterMessage(ref Message m) {
    if (row < 0) return false; long w = m.WParam.ToInt64(), l = m.LParam.ToInt64(); int vk;
    switch (m.Msg) {
      case 0x201: case 0x203: vk = 1; break; case 0x204: case 0x206: vk = 2; break; case 0x207: case 0x209: vk = 4; break; case 0x20B: case 0x20D: vk = ((w >> 16) & 0xffff) == 1 ? 5 : 6; break;
      case 0x20A: vk = (short)((w >> 16) & 0xffff) > 0 ? 1001 : 1002; break;
      case 0x100: case 0x104: vk = (int)w; bool ext = ((l >> 24) & 1) != 0;
        if (vk == 16) vk = (int)MapVirtualKey((uint)((l >> 16) & 0xff), 3); else if (vk == 17) vk = ext ? 163 : 162; else if (vk == 18) vk = ext ? 165 : 164; break;
      case 0x101: case 0x105: case 0x102: return true;
      default: return false; }
    if (vk == 27) { End(); return true; }
    if (vk == 46) { Take(null, null); return true; }
    var k = Key.ByVk(vk); Take(k, k == null ? Lang.T("Эта клавиша не подходит, выберите другую.|This key cannot be used, choose another one.") : null); return true; }
}
