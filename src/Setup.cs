// Public edition: unofficial English fan translation of Nobunaga's Ambition: Tendou with Power Up Kit (Steam 363110).
// Contains only the differences (.delta, see Formats.cs); the English files are made from the player's own copy of the game.
// Built by build_public.py. Window: double click. Command line: --check|--install "<game folder>", --manual "<Steam manual.pdf>" (writes patch.log next to the exe; exit code 0 = fine).
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.IO.Compression;
using System.Linq; using System.Reflection; using System.Security.Cryptography; using System.Text; using System.Text.RegularExpressions; using System.Threading; using System.Threading.Tasks; using System.Windows.Forms; using Microsoft.Win32;
[assembly: AssemblyTitle("Nobunaga's Ambition: Tendou - unofficial English patch")]
[assembly: AssemblyVersion("1.1.0.0")]

class Stop : Exception { public Stop(string m) : base(m) { } }
class Item { public string Path, Old, New, Kind, Src, SrcHash; public int Size; }          // Old = "-": file does not exist in the original game; New = "=": must be unchanged

class Engine {
    public Action<string> Log = s => { }; public Action<int> Progress = p => { };
    public List<Item> Files = new List<Item>(), Must = new List<Item>(), Manuals = new List<Item>(); public string Version = "";
    static Stream Res(string n) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(n); }
    public Engine() {
        using (var r = new StreamReader(Res("manifest.txt"), Encoding.UTF8)) { string l; Version = r.ReadLine();
            while ((l = r.ReadLine()) != null) { var c = l.Split('\t'); if (c.Length < 7) continue; var i = new Item { Old = c[0], New = c[1], Size = int.Parse(c[2]), Kind = c[3], Src = c[4], SrcHash = c[5], Path = c[6] }; (i.New == "=" ? Must : i.Old == "manual" ? Manuals : Files).Add(i); } }
    }
    public static string Hash(string f) { using (var s = SHA256.Create()) using (var i = File.OpenRead(f)) return BitConverter.ToString(s.ComputeHash(i)).Replace("-", "").ToLower(); }
    static string Hash(byte[] b) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(b)).Replace("-", "").ToLower(); }
    static string P(string d, string rel) { return Path.Combine(d, rel.Replace('/', '\\')); }

    public static string FindGame() {
        var libs = new List<string>();
        foreach (var k in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam|SteamPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam|InstallPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam|InstallPath" }) {
            var c = k.Split('|'); var v = Registry.GetValue(c[0], c[1], null) as string; if (!string.IsNullOrEmpty(v)) libs.Add(v.Replace('/', '\\')); }
        foreach (var s in libs.ToArray()) { var f = Path.Combine(s, @"steamapps\libraryfolders.vdf"); if (!File.Exists(f)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace(@"\\", @"\")); }
        foreach (var s in libs) { var a = Path.Combine(s, @"steamapps\appmanifest_363110.acf"); if (!File.Exists(a)) continue;
            var m = Regex.Match(File.ReadAllText(a), "\"installdir\"\\s+\"([^\"]+)\""); if (!m.Success) continue;
            var g = Path.Combine(s, @"steamapps\common", m.Groups[1].Value); if (File.Exists(Path.Combine(g, "NOBU13PK.exe"))) return g; }
        return "";
    }
    void Basics(string g) {
        if (string.IsNullOrEmpty(g) || !File.Exists(P(g, "NOBU13PK.exe"))) throw new Stop("NOBU13PK.exe is not in this folder. Please choose the game's folder.");
        foreach (var n in new[] { "NOBU13PK", "N13LauncherPK" }) if (Process.GetProcessesByName(n).Length > 0) throw new Stop("The game or its launcher is running. Please close it first.");
    }
    // state of every file: J original Japanese, E this English version, X anything else (older English version, missing...)
    public Dictionary<Item, char> Scan(string g) {
        var r = new Dictionary<Item, char>(); int n = 0;
        foreach (var i in Files) { var f = P(g, i.Path); var h = File.Exists(f) ? Hash(f) : "-"; r[i] = h == i.New ? 'E' : h == i.Old && (i.Old != "-" || SrcOk(g, i)) ? 'J' : 'X'; Progress(++n * 100 / Files.Count); }
        return r;
    }
    static bool SrcOk(string g, Item i) { var f = P(g, i.Src); return File.Exists(f) && Hash(f) == i.SrcHash; }
    public string Check(string g) {
        Basics(g); foreach (var i in Must) if (!File.Exists(P(g, i.Path)) || Hash(P(g, i.Path)) != i.Old) throw new Stop(i.Path + " is a different version from the one this translation was made for. Nothing was changed.");
        var s = Scan(g); int e = s.Values.Count(c => c == 'E'), j = s.Values.Count(c => c == 'J');
        return e == Files.Count ? "English translation is installed." : j == Files.Count ? "Original Japanese game." : e + " of " + Files.Count + " files are English, " + j + " Japanese, " + (Files.Count - e - j) + " other.";
    }
    static void Swap(string t, string b) { if (File.Exists(b)) { File.SetAttributes(b, FileAttributes.Normal); File.Delete(b); } File.Move(t, b); }

    static byte[] Make(ZipArchive z, Item i, string src) {          // the English file, made from the original one and the differences
        byte[] d; lock (z) { var m = new MemoryStream(); using (var e = z.GetEntry(i.Path + ".delta").Open()) e.CopyTo(m); d = m.ToArray(); }
        var a = File.ReadAllBytes(src); if (Hash(a) != i.SrcHash) throw new Stop("Not the original file: " + src);
        var r = Formats.Close(i.Kind, Formats.Apply(Formats.Open(i.Kind, a), d, i.Size)); if (Hash(r) != i.New) throw new Stop("Patching failed (checksum): " + i.Path); return r;
    }
    // No backup: Steam's "Verify integrity of game files" brings the Japanese files back.
    // Every English file is made and checked next to the old one first; only then are the files swapped.
    public void Install(string g) {
        Log("Checking the game..."); Log(Check(g)); var s = Scan(g); var bad = s.Where(k => k.Value == 'X').Select(k => k.Key.Path).ToList();
        if (bad.Count > 0) throw new Stop(bad.Count + " file(s) are neither original nor from version " + Version + " of the patch (an older version of the patch is installed, or another mod), e.g. " + bad[0] + ".\r\nThe patch needs the original game: in Steam choose Properties > Installed Files > Verify integrity of game files, then install again. Nothing was changed.");
        var todo = s.Where(k => k.Value != 'E').Select(k => k.Key).ToList(); if (todo.Count == 0) { Log("This patch is already installed."); return; }
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(g))).AvailableFreeSpace < 400000000) throw new Stop("Not enough free disk space (about 400 MB needed). Nothing was changed.");
        int n = 0; bool swapping = false; Log("Making " + todo.Count + " English files from your game...");
        try {
            using (var z = new ZipArchive(Res("payload.zip"), ZipArchiveMode.Read))
                try { Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1)) }, i => { File.WriteAllBytes(P(g, i.Path) + ".new~", Make(z, i, P(g, i.Src))); Progress(Interlocked.Increment(ref n) * 90 / todo.Count); }); }
                catch (AggregateException x) { throw x.Flatten().InnerExceptions[0]; }
            foreach (var i in todo) { var f = P(g, i.Path); if (Hash(f + ".new~") != i.New) throw new Stop("Writing failed (checksum): " + i.Path); if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); using (File.Open(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } } }   // in use?
            swapping = true; n = 0; foreach (var i in todo) { var f = P(g, i.Path); Swap(f + ".new~", f); Progress(90 + ++n * 10 / todo.Count); }
        } catch (Exception x) {
            throw new Stop(x.Message + "\r\n" + (swapping ? "Some files are already English. Let Steam verify the game files, then install again." : "Nothing was changed. If the game is open, close it and try again. If permission is missing, right-click the setup and choose \"Run as administrator\"."));
        } finally { foreach (var i in todo) { var t = P(g, i.Path) + ".new~"; try { if (File.Exists(t)) File.Delete(t); } catch (Exception) { } } }
        Log("Done. The game is in English now.\r\nTo go back to Japanese: Steam > Properties > Installed Files > Verify integrity of game files.");
    }
    // the manual from the Steam store page (or the one in the game folder) -> "<name> (English).pdf" beside it
    public string Manual(string pdf) {
        if (!File.Exists(pdf)) throw new Stop("File not found: " + pdf); var h = Hash(pdf); var i = Manuals.FirstOrDefault(m => m.SrcHash == h); if (Manuals.Any(m => m.New == h)) throw new Stop("This manual is already in English.");
        if (i == null) throw new Stop("This is not the Japanese manual from Steam, or it is a different version. Nothing was written."); var o = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(pdf)), Path.GetFileNameWithoutExtension(pdf) + " (English).pdf");
        if (File.Exists(o)) { if (Hash(o) == i.New) { Log("Already there: " + o); return o; } throw new Stop("A different file with this name already exists: " + o); }
        Log("Making the English manual..."); Progress(30); using (var z = new ZipArchive(Res("payload.zip"), ZipArchiveMode.Read)) File.WriteAllBytes(o, Make(z, i, pdf)); Progress(100); Log("Done: " + o); return o;
    }
}

class Win : Form {
    Engine e = new Engine(); TextBox dir = new TextBox(), log = new TextBox(); Button br = new Button(), ins = new Button(), man = new Button(); ProgressBar bar = new ProgressBar();
    public Win() {
        Text = "Nobunaga's Ambition: Tendou - unofficial English patch " + e.Version; Font = new Font("Segoe UI", 9f); AutoScaleMode = AutoScaleMode.Font; ClientSize = new Size(620, 330); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        var l = new Label { Text = "Folder of the game (Steam):", Left = 14, Top = 14, AutoSize = true }; dir.SetBounds(14, 36, 492, 24); br.SetBounds(514, 34, 92, 27); br.Text = "Browse..."; ins.SetBounds(14, 74, 200, 34); ins.Text = "Install English"; man.SetBounds(224, 74, 230, 34); man.Text = "Translate the Steam manual (PDF)...";
        bar.SetBounds(14, 118, 592, 16); log.SetBounds(14, 144, 592, 172); log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; Controls.AddRange(new Control[] { l, dir, br, ins, man, bar, log });
        e.Log = s => BeginInvoke((Action)(() => log.AppendText(s + "\r\n"))); e.Progress = p => BeginInvoke((Action)(() => bar.Value = Math.Max(0, Math.Min(100, p))));
        br.Click += (o, a) => { using (var f = new FolderBrowserDialog { SelectedPath = dir.Text, Description = "Folder with NOBU13PK.exe" }) if (f.ShowDialog(this) == DialogResult.OK) dir.Text = f.SelectedPath; };
        ins.Click += (o, a) => Run(() => e.Install(dir.Text));
        man.Click += (o, a) => { using (var f = new OpenFileDialog { Filter = "PDF|*.pdf", Title = "Japanese manual (steam_nob13wpk-jp.pdf)" }) if (f.ShowDialog(this) == DialogResult.OK) { var n = f.FileName; Run(() => e.Manual(n)); } };
        Shown += (o, a) => { dir.Text = Engine.FindGame(); if (dir.Text == "") log.AppendText("The game was not found by itself. Please choose its folder.\r\n"); else Run(() => e.Log(e.Check(dir.Text))); };
        FormClosing += (o, a) => { if (!ins.Enabled) a.Cancel = true; };
    }
    void Run(Action w) {
        ins.Enabled = man.Enabled = br.Enabled = dir.Enabled = false; bar.Value = 0;
        new Thread(() => { string m = null; try { w(); } catch (UnauthorizedAccessException x) { m = "No permission: " + x.Message + "\r\nClose the game, or right-click the installer and choose \"Run as administrator\"."; } catch (Exception x) { m = x.Message; }
            BeginInvoke((Action)(() => { if (m != null) log.AppendText("STOPPED: " + m + "\r\n"); ins.Enabled = man.Enabled = br.Enabled = dir.Enabled = true; })); }) { IsBackground = false }.Start();
    }
}
static class Program {
    [STAThread] static int Main(string[] a) {
        if (a.Length == 2 && a[0].StartsWith("--")) { var e = new Engine(); var L = new StringBuilder(); e.Log = s => L.AppendLine(s); int rc = 0;
            try { if (a[0] == "--install") e.Install(a[1]); else if (a[0] == "--manual") e.Manual(a[1]); else if (a[0] == "--check") L.AppendLine(e.Check(a[1])); else rc = 2; } catch (Exception x) { L.AppendLine("STOPPED: " + x.Message); rc = 1; }
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "patch.log"), L.ToString()); return rc; }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new Win()); return 0;
    }
}
