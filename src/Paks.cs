using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Linq; using System.Reflection; using System.Security.Cryptography; using System.Text;

// Unreal .pak files, version 3: enough to read a file and to write a small uncompressed package.
static class Pak {
  const uint Magic = 0x5a6f12e1;
  public class Entry { public string Name; public long Pos, Size, Raw; public int Packed; public long[] Blocks; }
  static string ReadStr(BinaryReader r) { int n = r.ReadInt32(); if (n < -4096 || n > 4096) throw new InvalidDataException(Lang.T("Непонятный пакет игры.|Unknown game package.")); return (n < 0 ? Encoding.Unicode.GetString(r.ReadBytes(-2*n)) : Encoding.ASCII.GetString(r.ReadBytes(n))).TrimEnd('\0'); }
  static void WriteStr(BinaryWriter w, string s) { w.Write(s.Length+1); w.Write(Encoding.ASCII.GetBytes(s)); w.Write((byte)0); }
  static List<Entry> Index(BinaryReader r) {   // names come with the mount point in front
    var s = r.BaseStream; s.Seek(-44, SeekOrigin.End); if (r.ReadUInt32() != Magic || r.ReadInt32() != 3) throw new InvalidDataException(Lang.T("Непонятный пакет игры.|Unknown game package."));
    long at = r.ReadInt64(); int len = (int)r.ReadInt64(); s.Position = at; var x = new BinaryReader(new MemoryStream(r.ReadBytes(len))); string mount = ReadStr(x); int n = x.ReadInt32(); var L = new List<Entry>(n);
    for (int i = 0; i < n; i++) { var e = new Entry{ Name = mount + ReadStr(x), Pos = x.ReadInt64(), Size = x.ReadInt64(), Raw = x.ReadInt64(), Packed = x.ReadInt32() }; x.ReadBytes(20);
      if (e.Packed != 0) { e.Blocks = new long[2*x.ReadInt32()]; for (int k = 0; k < e.Blocks.Length; k++) e.Blocks[k] = x.ReadInt64(); } x.ReadBytes(5); L.Add(e); }
    return L; }
  public static byte[] Read(string pak, string name) { return Read(pak, new[]{ name })[0]; }
  public static byte[][] Read(string pak, string[] names) {
    using (var r = new BinaryReader(new FileStream(pak, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) { var ix = Index(r);
      return names.Select(name => { var e = ix.FirstOrDefault(q => q.Name == name); if (e == null) throw new InvalidDataException(Lang.T("в пакете |package ") + Path.GetFileName(pak) + Lang.T(" нет файла | has no file ") + Path.GetFileName(name));
        if (e.Packed == 0) { r.BaseStream.Position = e.Pos + 53; return r.ReadBytes((int)e.Size); }
        if (e.Packed != 1) throw new InvalidDataException(Lang.T("незнакомое сжатие в |unknown compression in ") + Path.GetFileName(pak));
        var o = new MemoryStream(); for (int k = 0; k < e.Blocks.Length; k += 2) { r.BaseStream.Position = e.Blocks[k] + 2;   // 2 = zlib header
          using (var z = new DeflateStream(new MemoryStream(r.ReadBytes((int)(e.Blocks[k+1]-e.Blocks[k]-2))), CompressionMode.Decompress)) z.CopyTo(o); }
        return o.ToArray(); }).ToArray(); } }
  public static byte[] Build(IList<KeyValuePair<string,byte[]>> files) {   // names start with the mount point
    const string mount = "../../../"; var body = new MemoryStream(); var ix = new MemoryStream(); var b = new BinaryWriter(body); var x = new BinaryWriter(ix); WriteStr(x, mount); x.Write(files.Count);
    using (var h = SHA1.Create()) {
      foreach (var f in files) { var hash = h.ComputeHash(f.Value); long n = f.Value.Length; Action<BinaryWriter,long> head = (w,pos) => { w.Write(pos); w.Write(n); w.Write(n); w.Write(0); w.Write(hash); w.Write((byte)0); w.Write(0); };
        WriteStr(x, f.Key.Substring(mount.Length)); head(x, body.Length); head(b, 0); b.Write(f.Value); b.Flush(); }
      x.Flush(); var i = ix.ToArray(); long at = body.Length; b.Write(i); b.Write(Magic); b.Write(3); b.Write(at); b.Write((long)i.Length); b.Write(h.ComputeHash(i)); b.Flush(); }
    return body.ToArray(); }
}
// Our fixes to game files. The program carries only the changed bytes (patches.txt) and builds the packages from the
// player's own copy of the game, so no game content is shipped.
static class Fixes {
  static string Dir { get { return Path.Combine(Settings.Root, @"PsychonautsInTheRhombusOfRuin\Content\Paks"); } }
  class Item { public string Name, Hash; public List<KeyValuePair<int,byte[]>> Changes = new List<KeyValuePair<int,byte[]>>(); }
  class Pack { public string Name, Source, Hash; public List<Item> Items = new List<Item>(); }
  static string Hash(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant(); }
  static byte[] Hex(string s) { return Enumerable.Range(0, s.Length/2).Select(i => Convert.ToByte(s.Substring(2*i,2),16)).ToArray(); }
  static List<Pack> List() {
    var L = new List<Pack>(); using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("patches.txt"))) { string l;
      while ((l = r.ReadLine()) != null) { var p = l.Split(' '); if (p[0] == "pak") L.Add(new Pack{ Name = p[1], Source = p[2], Hash = p[3] }); else if (p[0] == "file") L.Last().Items.Add(new Item{ Name = p[1], Hash = p[2] });
        else if (p[0] == "at") L.Last().Items.Last().Changes.Add(new KeyValuePair<int,byte[]>(int.Parse(p[1]), Hex(p[2]))); } }
    return L; }
  // Makes sure every fix is in place; returns what could not be applied
  public static List<string> Ensure() {
    var bad = new List<string>(); foreach (var p in List()) { string file = Path.Combine(Dir, p.Name), src = Path.Combine(Dir, p.Source);
      try {
        if (File.Exists(file) && Hash(File.ReadAllBytes(file)) == p.Hash) continue;
        var data = Pak.Read(src, p.Items.Select(i => i.Name).ToArray()); var files = new List<KeyValuePair<string,byte[]>>();
        for (int i = 0; i < data.Length; i++) { if (Hash(data[i]) != p.Items[i].Hash) throw new InvalidDataException(Lang.T("другая версия файла |different version of ") + Path.GetFileName(p.Items[i].Name) + Lang.T(" в | in ") + p.Source);
          foreach (var c in p.Items[i].Changes) Buffer.BlockCopy(c.Value, 0, data[i], c.Key, c.Value.Length); files.Add(new KeyValuePair<string,byte[]>(p.Items[i].Name, data[i])); }
        var pak = Pak.Build(files); if (Hash(pak) != p.Hash) throw new InvalidDataException(Lang.T("пакет собрался неправильно|the package was built wrong"));
        Put(file, pak);
      } catch (Exception x) { bad.Add(p.Name + ": " + x.Message); } }
    try { Controls.Ensure(); } catch (Exception x) { bad.Add(Lang.T("клавиши: |keys: ") + x.Message); }
    // Older versions of this program needed one more package, together with another mod
    var old = Path.Combine(Dir, "ZZ_DesktopMod_RusStart_P.pak"); if (File.Exists(old)) File.Delete(old);
    return bad; }
  static void Put(string file, byte[] data) { File.WriteAllBytes(file + ".new", data); if (File.Exists(file)) File.Delete(file); File.Move(file + ".new", file); }
  // Babekon's Psychonauts Non-VR changes the player script in its own way, the two cannot work together
  public static bool OtherMod() {
    var f = Path.Combine(Dir, "DesktopMod05_P.pak"); if (!File.Exists(f)) return true;
    if (System.Windows.Forms.MessageBox.Show(Lang.T("Установлен другой мод для игры без шлема, Psychonauts Non-VR. Вместе они не работают.\n\nОтключить его? Его файл останется в папке игры, к имени добавится «.off».|Another mod for playing without a headset is installed, Psychonauts Non-VR. They do not work together.\n\nTurn it off? Its file stays in the game folder with \".off\" added to the name."), "Rhombus of Ruin", System.Windows.Forms.MessageBoxButtons.OKCancel) != System.Windows.Forms.DialogResult.OK) return false;
    if (File.Exists(f + ".off")) File.Delete(f); else File.Move(f, f + ".off"); return true; }
  // Our own files travel inside the program
  static byte[] Inside(string n) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); } }
  static string Bin { get { return Path.Combine(Settings.Root, @"PsychonautsInTheRhombusOfRuin\Binaries\Win64"); } }
  public static void Ini() { if (!File.Exists(Controls.LeanIni)) File.WriteAllBytes(Controls.LeanIni, Inside("RhombusLean.ini")); }   // never replaces the player's settings
  public static string Library() {   // null = in place
    string file = Path.Combine(Bin, "version.dll"); var ours = Inside("version.dll"); Ini(); if (File.Exists(file)) { var cur = File.ReadAllBytes(file); if (Hash(cur) == Hash(ours)) return null;
      if (Encoding.Unicode.GetString(cur).IndexOf("RhombusLean") < 0 && Encoding.Unicode.GetString(cur, 1, cur.Length-1).IndexOf("RhombusLean") < 0) return Lang.T("В папке игры уже есть чужой version.dll, видимо, от другого мода. Уберите его и попробуйте снова:\n\n|The game folder already has someone else's version.dll, probably from another mod. Remove it and try again:\n\n") + file; }
    Put(file, ours); return null; }
}
