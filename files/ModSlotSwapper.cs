using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Mod Slot Swapper")]
[assembly: System.Reflection.AssemblyProduct("Mod Slot Swapper")]
[assembly: System.Reflection.AssemblyVersion("2.2.1.0")]

// One grid row. Galacta: one row per mod form. Standard: one row per skin a mod replaces.
class Slot {
    public string Mod, Key, Hero = "", Skin = "", Label = "", Base, Sub;
    public string[] Cols; // Galacta manifest line
    public int Line;
    public bool Missing;  // only a backup is left
}

class App : Form {
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Data = Path.Combine(Root, "files");
    static readonly string LogFile = Path.Combine(Root, "swapper_log.txt");
    static readonly Encoding Utf8 = new UTF8Encoding(false), Iso = Encoding.GetEncoding("iso-8859-1");
    JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    Dictionary<string, object> cfg, names, cache;
    Dictionary<string, string> picks = new Dictionary<string, string>(); // mod|skin -> new skin id
    List<Slot> slots = new List<Slot>();
    List<string> notes = new List<string>(); // warnings to show after a swap
    ComboBox mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    ComboBox hero = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    ComboBox target = new ComboBox { Width = 230 }; // editable, so a custom ID can be typed
    TextBox filter = new TextBox { Width = 120 };
    CheckBox portrait = new CheckBox { Text = "Update portrait", AutoSize = true };
    DataGridView grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    Label status = new Label { Dock = DockStyle.Bottom, Height = 24 };

    static readonly Dictionary<string, string> Heroes = ("1011=Hulk,1014=Punisher,1015=Storm,1016=Loki,1017=Human Torch,1018=Doctor Strange," +
        "1020=Mantis,1021=Hawkeye,1022=Captain America,1023=Rocket Raccoon,1024=Hela,1025=Cloak & Dagger,1026=Black Panther,1027=Groot," +
        "1029=Magik,1030=Moon Knight,1031=Luna Snow,1032=Squirrel Girl,1033=Black Widow,1034=Iron Man,1035=Venom,1036=Spider-Man," +
        "1037=Magneto,1038=Scarlet Witch,1039=Thor,1040=Mister Fantastic,1041=Winter Soldier,1042=Peni Parker,1043=Star-Lord,1045=Namor," +
        "1046=Adam Warlock,1047=Jeff the Land Shark,1048=Psylocke,1049=Wolverine,1050=Invisible Woman,1051=The Thing,1052=Iron Fist," +
        "1053=Emma Frost,1054=Phoenix,1055=Daredevil,1056=Angela,1057=Deadpool,1058=Gambit,1059=Elsa Bloodstone,1060=White Fox," +
        "1061=Black Cat,1062=Devil Dinosaur,1063=Cyclops,1064=Jubilee,1065=Rogue,1066=The Hood,1067=Gorr,1068=Nightcrawler,1071=Dracula")
        .Split(',').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool CreateHardLink(string link, string target, IntPtr security);
    [STAThread] static void Main() { SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new App()); }

    App() {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5F);
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        Text = "Mod Slot Swapper v" + new Version(Application.ProductVersion).ToString(3); Size = new Size(950, 620);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        top.Controls.AddRange(new Control[] { mode, hero, new Label { Text = "Filter", AutoSize = true }, filter, Button("Settings", Settings), Button("Refresh mods", Reload) });
        bottom.Controls.AddRange(new Control[] { new Label { Text = "New skin", AutoSize = true }, target, Button("Set skin", SetSkin), Button("Clear", Clear),
            Button("Restore backup", Restore), Button("Open mods folder", OpenMods), Button("Open log", OpenLog), portrait, Button("Swap skins", Swap) });
        grid.Columns.Add("m", "Mod"); grid.Columns.Add("h", "Hero"); grid.Columns.Add("c", "Current skin"); grid.Columns.Add("n", "New skin"); grid.Columns.Add("b", "Backup");
        grid.Columns[1].FillWeight = 50; grid.Columns[4].FillWeight = 30;
        Controls.Add(grid); Controls.Add(top); Controls.Add(bottom); Controls.Add(status);

        Directory.CreateDirectory(Data);
        // Start a new log once the old one gets large
        try { if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 2000000) File.Delete(LogFile); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        Log("---- Started version " + Application.ProductVersion + ", " + Environment.OSVersion + " ----");
        cfg = Load("config.json"); names = LoadNames(); cache = Load("mod_cache.json");
        AutoDetect();
        Log("Game Paks folder: " + Cfg("GamePaksDir"));
        mode.Items.AddRange(new object[] { "Project Galacta", "Standard ~mods" });
        // Start on Standard if the game is found but Project Galacta has not been set up
        var pak = Cfg("GamePaksDir");
        mode.SelectedIndex = Directory.Exists(pak) && !File.Exists(Path.Combine(pak, @"..\Marvel\ProjectGalacta\skins.galacta")) ? 1 : 0;
        mode.SelectedIndexChanged += (s, e) => Safe(Reload);
        hero.SelectedIndexChanged += (s, e) => Show_();
        filter.TextChanged += (s, e) => Show_();
        grid.SelectionChanged += (s, e) => FillTargets();
        Shown += (s, e) => { Safe(GetRetoc); Safe(Reload); CheckForUpdate(); };
        Theme.Apply(this);
        ResumeLayout(false); PerformLayout();
    }

    // ---------- helpers ----------
    bool Galacta { get { return mode.SelectedIndex == 0; } }
    Button Button(string text, Action act) { var b = new RoundButton { Text = text, AutoSize = true }; b.Click += (s, e) => Safe(act); return b; }
    void Safe(Action a) {
        try { UseWaitCursor = true; a(); }
        catch (Exception ex) { Log("ERROR: " + ex); MessageBox.Show(ex.Message, "Error"); status.Text = "Stopped because of an error."; }
        finally { UseWaitCursor = false; }
    }
    // ---------- updates ----------
    const string LatestRelease = "https://api.github.com/repos/EdamameWithSoySauce/Rivals-Mod-Slot-Swapper/releases/latest";

    static System.Net.WebClient Web() {
        // .NET 4 does not use TLS 1.2 by default, and GitHub requires it and a user agent
        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
        var web = new System.Net.WebClient { Encoding = Encoding.UTF8 };
        web.Headers.Add("User-Agent", "ModSlotSwapper");
        return web;
    }

    // Runs in the background. Being offline or having no release only writes a log line.
    void CheckForUpdate() {
        var web = Web();
        web.DownloadStringCompleted += (s, e) => {
            try {
                if (e.Error != null) { Log("Update check failed: " + e.Error.Message); return; }
                var release = (Dictionary<string, object>)json.DeserializeObject(e.Result);
                Version latest;
                if (!Version.TryParse(release["tag_name"].ToString().TrimStart('v', 'V'), out latest) || latest <= new Version(Application.ProductVersion)) return;
                foreach (Dictionary<string, object> asset in (IEnumerable)release["assets"]) {
                    if (!string.Equals(asset["name"].ToString(), "ModSlotSwapper.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    object digest; asset.TryGetValue("digest", out digest);
                    ShowUpdate(latest.ToString(), asset["browser_download_url"].ToString(), digest as string);
                    return;
                }
                Log("Update " + latest + " has no ModSlotSwapper.exe attached");
            } catch (Exception ex) { Log("Update check failed: " + ex.Message); }
            finally { web.Dispose(); }
        };
        web.DownloadStringAsync(new Uri(LatestRelease));
    }

    void ShowUpdate(string version, string url, string digest) {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var text = new Label { Text = "Version " + version + " is available.", AutoSize = true, Margin = new Padding(6, 10, 6, 0) };
        Button download = null;
        download = Button("Download update", () => DownloadUpdate(version, url, digest, text, download));
        bar.Controls.AddRange(new Control[] { text, download });
        Controls.Add(bar); // added last, so it sits above everything else
        bar.BackColor = Theme.Back;
    }

    // Saved beside this app under a new name, so the backup folders are still found
    void DownloadUpdate(string version, string url, string digest, Label text, Button button) {
        var file = Path.Combine(Root, "ModSlotSwapper-" + version + ".exe");
        var part = file + ".part";
        // The window may be closed while the download is still running
        Action<Action> ui = a => { try { if (IsHandleCreated) BeginInvoke(a); } catch (InvalidOperationException) { } };
        button.Enabled = false;
        text.Text = "Downloading " + version + "...";
        System.Threading.ThreadPool.QueueUserWorkItem(state => {
            try {
                var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                request.UserAgent = "ModSlotSwapper";
                using (var response = request.GetResponse())
                using (var input = response.GetResponseStream())
                using (var output = File.Create(part)) {
                    var buffer = new byte[1 << 17];
                    long done = 0, total = response.ContentLength; int read, shown = -1;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0) {
                        output.Write(buffer, 0, read);
                        done += read;
                        int percent = total > 0 ? (int)(done * 100 / total) : 0;
                        if (percent == shown) continue;
                        shown = percent;
                        ui(() => text.Text = "Downloading " + version + ": " + percent + "%");
                    }
                    if (total > 0 && done != total) throw new Exception("The download stopped early.");
                }
                if (digest != null && digest.StartsWith("sha256:")) {
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var stream = File.OpenRead(part))
                        if (!string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""), digest.Substring(7), StringComparison.OrdinalIgnoreCase))
                            throw new Exception("The downloaded file does not match its checksum.");
                }
                File.Copy(part, file, true);
                Log("Downloaded update " + version);
                ui(() => {
                    text.Text = "Saved " + Path.GetFileName(file) + ". Close this app and run the new one.";
                    Process.Start("explorer.exe", "/select," + Q(file));
                });
            } catch (Exception ex) {
                Log("Update download failed: " + ex);
                ui(() => { text.Text = "Download failed. Try again."; button.Enabled = true; });
            } finally {
                try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
    }

    Dictionary<string, object> Load(string name) {
        var p = Path.Combine(Data, name);
        // An empty or damaged settings or cache file is treated as missing
        try { if (File.Exists(p)) return json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p)) ?? new Dictionary<string, object>(); }
        catch (ArgumentException) { } catch (InvalidOperationException) { }
        return new Dictionary<string, object>();
    }
    // The skin names are built into the exe. They are written out on first run, and entries in that file win.
    Dictionary<string, object> LoadNames() {
        var p = Path.Combine(Data, "skin_names.json");
        var all = new Dictionary<string, object>();
        using (var s = typeof(App).Assembly.GetManifestResourceStream("skin_names.json"))
            if (s != null) using (var r = new StreamReader(s)) {
                var text = r.ReadToEnd();
                all = json.Deserialize<Dictionary<string, object>>(text);
                if (!File.Exists(p)) File.WriteAllText(p, text, Utf8);
            }
        foreach (var kv in Load("skin_names.json")) all[kv.Key] = kv.Value;
        return all;
    }
    string Cfg(string k) { object v; return cfg.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
    void Status(string s) { Log(s); status.Text = s; status.Refresh(); }
    // People share this file, so the Windows user folder (which holds their name) is left out
    static void Log(string s) {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (user != "") s = Regex.Replace(s, Regex.Escape(user), "%USERPROFILE%", RegexOptions.IgnoreCase);
        try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + "\r\n", Utf8); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    void OpenLog() { Log("Log opened"); Process.Start("notepad.exe", Q(LogFile)); }
    static string Q(string s) { return "\"" + s + "\""; }
    static string NewTemp(string parent) { var d = Path.Combine(parent, "SlotSwap_" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(d); return d; }
    static void Wipe(string dir) { try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    static void CopySet(string basePath, string dir) {
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(basePath), Path.GetFileName(basePath) + ".*"))
            File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), true);
    }

    string Paks { get { var p = Cfg("GamePaksDir"); if (!Directory.Exists(p)) throw new Exception("Set the game Paks folder in Settings first."); return p; } }
    string Mods { get { return Path.Combine(Paks, "~mods"); } }
    string Converted { get { return Path.Combine(Mods, "GalactaConverted"); } }
    string Manifest { get { return Path.GetFullPath(Path.Combine(Paks, @"..\Marvel\ProjectGalacta\skins.galacta")); } }
    string BackupRoot { get { return Path.Combine(Root, Galacta ? "pg_backups" : "standard_backups"); } }

    // Both tools are built into the exe, so the app never connects to the internet
    void GetRetoc() {
        if (!File.Exists(Cfg("Retoc"))) cfg["Retoc"] = Unpack("retoc.zip", "retoc-0.1.5", "retoc.exe");
        AddOodle(Path.GetDirectoryName(Path.GetFullPath(Cfg("Retoc"))));
    }

    // Unpacks a built-in zip, with its license files, into its own folder under Tools
    string Unpack(string resource, string folder, string exeName) {
        var tools = Path.Combine(Root, "Tools");
        var dir = Path.Combine(tools, folder);
        var exe = Path.Combine(dir, exeName);
        if (File.Exists(exe)) return exe;
        Status("Unpacking " + exeName + "...");
        Directory.CreateDirectory(tools);
        var tmp = NewTemp(tools);
        try {
            using (var stream = typeof(App).Assembly.GetManifestResourceStream(resource)) {
                if (stream == null) throw new Exception("This copy was built without " + exeName + ". Build it with Build.bat.");
                using (var zip = new System.IO.Compression.ZipArchive(stream))
                    foreach (var entry in zip.Entries)
                        if (entry.Name != "") System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, Path.Combine(tmp, entry.Name), true);
            }
            Wipe(dir);
            Directory.Move(tmp, dir);
        } finally { Wipe(tmp); }
        if (!File.Exists(exe)) throw new Exception(exeName + " could not be unpacked. Check whether your antivirus removed it.");
        Status("Unpacked " + exeName);
        return exe;
    }

    // retoc downloads the Oodle library if it is not beside it. The Rivals tool carries the same file, so copy it from there.
    void AddOodle(string dir) {
        var dll = Path.Combine(dir, "oo2core_9_win64.dll");
        if (File.Exists(dll)) return;
        var exe = File.ReadAllBytes(Unpack("rivals.zip", "retoc-rivals-4.3.0", "retoc-rivals-cli.exe"));
        const int size = 637952;
        using (var hash = System.Security.Cryptography.SHA256.Create())
            for (int i = 0; i + size <= exe.Length; i++) {
                if (exe[i] != 'M' || exe[i + 1] != 'Z') continue;
                int pe = BitConverter.ToInt32(exe, i + 0x3C);
                if (pe < 0x40 || pe > 0x1000 || exe[i + pe] != 'P' || exe[i + pe + 1] != 'E') continue;
                if (BitConverter.ToString(hash.ComputeHash(exe, i, size)).Replace("-", "").ToLower() != "6f5d41a7892ea6b2db420f2458dad2f84a63901c9a93ce9497337b16c195f457") continue;
                using (var file = File.Create(dll)) file.Write(exe, i, size);
                return;
            }
        throw new Exception("Could not get the Oodle library from the Rivals tool.");
    }

    string Retoc(string args) {
        GetRetoc();
        return Run(Cfg("Retoc"), args);
    }

    // The Marvel Rivals build handles some assets that regular retoc crashes on
    string RivalsExe() {
        if (File.Exists(Cfg("RivalsCli"))) return Cfg("RivalsCli");
        return Unpack("rivals.zip", "retoc-rivals-4.3.0", "retoc-rivals-cli.exe");
    }
    string Rivals(string args) { return Run(RivalsExe(), (Cfg("AesKey") == "" ? "" : "-a " + Cfg("AesKey") + " ") + args); }

    string Run(string exe, string args) {
        var output = new StringBuilder();
        var shown = Cfg("AesKey") == "" ? args : args.Replace(Cfg("AesKey"), "***");
        Log("Run: " + Path.GetFileName(exe) + " " + shown);
        using (var p = new Process()) {
            p.StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            p.OutputDataReceived += (s, e) => output.AppendLine(e.Data);
            p.Start(); p.BeginOutputReadLine();
            var err = p.StandardError.ReadToEnd().Trim();
            p.WaitForExit();
            if (p.ExitCode != 0) Log("Tool failed with code " + p.ExitCode + "\r\n" + err + "\r\n" + output);
            if (p.ExitCode != 0) throw new Exception(Path.GetFileName(exe) + " failed (code " + p.ExitCode + ")\n" + (err.Length > 600 ? err.Substring(err.Length - 600) : err));
        }
        return output.ToString();
    }
    string Key { get { return Cfg("AesKey") == "" ? "" : "--aes-key " + Cfg("AesKey") + " "; } }

    // ---------- skins ----------
    string HeroName(string id) { string n; return Heroes.TryGetValue(id, out n) ? n : "Hero " + id; }
    string SkinLabel(string heroId, string id) {
        if (Regex.IsMatch(id, "^" + heroId + "0+1$")) return "Default (" + id + ")";
        object n; return names.TryGetValue(id, out n) ? n + " (" + id + ")" : "Skin " + id;
    }
    void FillTargets() {
        var s = Selected().FirstOrDefault();
        var id = s == null ? "" : s.Hero;
        if (id == (string)target.Tag) return;
        target.Tag = id; target.Items.Clear(); target.Text = "";
        if (id == "") return;
        var def = (int.Parse(id) * 1000 + 1).ToString();
        target.Items.Add("Default (" + def + ")");
        foreach (var k in names.Keys.OrderBy(k => k)) {
            if (!Regex.IsMatch(k, "^" + id + @"\d{3,}$") || k == def) continue;
            var tail = k.Substring(id.Length);
            if (tail == "000" || (tail.Length == 3 && tail[0] == '4')) continue;
            target.Items.Add(SkinLabel(id, k));
        }
    }

    // ---------- listing ----------
    void Reload() {
        picks.Clear(); slots = new List<Slot>();
        try {
            if (Galacta) ScanGalacta(); else ScanStandard();
        } finally {
            AddOrphanBackups();
            var keep = hero.SelectedItem as string;
            hero.Items.Clear(); hero.Items.Add("All heroes");
            hero.Items.AddRange(slots.Where(s => s.Hero != "").Select(s => HeroName(s.Hero)).Distinct().OrderBy(n => n).ToArray());
            hero.SelectedItem = keep != null && hero.Items.Contains(keep) ? keep : "All heroes";
            portrait.Enabled = Galacta;
            Show_();
        }
    }

    string FindBundle(string sub) {
        if (!Directory.Exists(Converted)) return null;
        var hit = Directory.GetFiles(Converted, "*" + sub + "*.utoc").FirstOrDefault();
        return hit == null ? null : hit.Substring(0, hit.Length - 5);
    }

    List<string> ReadManifest() {
        return File.ReadAllLines(Manifest).Select(l => l.Trim('\uFEFF')).Where(l => l.Trim() != "").ToList();
    }
    void WriteManifest(IEnumerable<string> lines) {
        var text = string.Join("\r\n", lines.ToArray()) + "\r\n";
        File.WriteAllText(Manifest, text, Utf8);
        File.WriteAllText(Path.ChangeExtension(Manifest, ".txt"), text, Utf8);
    }

    void ScanGalacta() {
        if (!File.Exists(Manifest)) throw new Exception("Could not find skins.galacta. Open Project Galacta Companion and click 'Write to game' first.");
        var lines = ReadManifest();
        for (int i = 0; i < lines.Count; i++) {
            var c = lines[i].Split('|');
            if (c.Length < 5) continue;
            var m = Regex.Match(c[2], @"/ProjectGalacta/Meshes/\d+/[^/]+/([^/]+)/");
            if (!m.Success) continue;
            var sub = m.Groups[1].Value; var bundle = FindBundle(sub);
            if (bundle == null) continue;
            slots.Add(new Slot { Mod = c[3], Key = c[0] + "|" + sub, Hero = c[0], Skin = c[1], Label = SkinLabel(c[0], c[1]), Base = bundle, Sub = sub, Cols = c, Line = i });
        }
    }

    // Finding a standard mod's skins means unpacking it, so results are cached until the file changes
    void ScanStandard() {
        if (!Directory.Exists(Mods)) throw new Exception("No ~mods folder at " + Mods);
        foreach (var utoc in Directory.GetFiles(Mods, "*.utoc", SearchOption.AllDirectories)) {
            var name = Path.GetFileNameWithoutExtension(utoc);
            if (Regex.IsMatch(name, "^(PG_|!ProjectGalacta|RuntimeProportionsConfigurator|zzzz_Redirect_)", RegexOptions.IgnoreCase) || utoc.Contains(@"\GalactaConverted\")) continue;
            var stamp = "v2|" + utoc + "|" + File.GetLastWriteTimeUtc(utoc).Ticks; // v2 drops results cached before the non-mesh fallback
            object found;
            if (!cache.TryGetValue(stamp, out found)) {
                Status("Reading " + name + " (first time only)");
                var tmp = NewTemp(Path.GetTempPath());
                try {
                    var paths = MeshPaths(utoc, tmp);
                    var skins = SkinsIn(paths, MeshPattern);
                    // Material, texture and accessory mods have no mesh, so go by any asset in a skin folder
                    if (skins.Length == 0) skins = SkinsIn(paths, SkinPattern);
                    cache[stamp] = found = string.Join(",", skins);
                } catch (Exception ex) { found = ""; Status(name + ": " + ex.Message); }
                finally { Wipe(tmp); }
            }
            var basePath = utoc.Substring(0, utoc.Length - 5);
            var label = basePath.Substring(Mods.Length).TrimStart('\\');
            var list = found.ToString().Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (list.Length == 0) slots.Add(new Slot { Mod = label, Key = name, Label = "(no character assets)", Base = basePath });
            foreach (var pair in list) {
                var p = pair.Split('|');
                slots.Add(new Slot { Mod = label, Key = name, Hero = p[0], Skin = p[1], Label = SkinLabel(p[0], p[1]), Base = basePath });
            }
        }
        File.WriteAllText(Path.Combine(Data, "mod_cache.json"), json.Serialize(cache));
    }

    const string MeshPattern = @"/Characters/(\d{4})/(\d{7,})/Meshes/(?:[^/]+/)*SK_[^/]+\.uasset$", SkinPattern = @"/Characters/(\d{4})/(\d{7,})/";
    static string[] SkinsIn(string[] paths, string pattern) {
        return paths.Select(x => Regex.Match(x, pattern)).Where(x => x.Success).Select(x => x.Groups[1].Value + "|" + x.Groups[2].Value).Distinct().ToArray();
    }

    string[] MeshPaths(string utoc, string tmp) {
        var raw = Path.Combine(tmp, "raw");
        Retoc("unpack-raw " + Q(utoc) + " " + Q(raw));
        var man = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(raw, "manifest.json")));
        return ((Dictionary<string, object>)man["chunk_paths"]).Values.Select(v => v.ToString()).ToArray();
    }

    // Backups whose mod is gone from the list still need to be restorable
    void AddOrphanBackups() {
        if (!Directory.Exists(BackupRoot)) return;
        foreach (var dir in Directory.GetDirectories(BackupRoot)) {
            var n = Path.GetFileName(dir);
            if (!slots.Any(s => BackupName(s) == n)) slots.Add(new Slot { Mod = n, Key = n, Sub = n, Label = "(mod missing, restore it)", Missing = true });
        }
    }
    string BackupName(Slot s) { return Galacta ? s.Sub : s.Key; }

    void Show_() {
        var chosen = hero.SelectedItem as string;
        var f = filter.Text.Trim();
        var selected = Selected();
        grid.Rows.Clear();
        foreach (var s in slots) {
            if (chosen != null && chosen != "All heroes" && (s.Hero == "" || HeroName(s.Hero) != chosen)) continue;
            if ((s.Mod + " " + s.Label).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
            string pick; picks.TryGetValue(s.Key + "|" + s.Skin, out pick);
            var row = grid.Rows[grid.Rows.Add(s.Mod, s.Hero == "" ? "" : HeroName(s.Hero), s.Label,
                pick == null ? "" : SkinLabel(s.Hero, pick), Directory.Exists(Path.Combine(BackupRoot, BackupName(s))) ? "Yes" : "")];
            row.Tag = s;
        }
        grid.ClearSelection();
        foreach (DataGridViewRow r in grid.Rows) if (selected.Contains((Slot)r.Tag)) r.Selected = true;
        status.Text = slots.Count + " mod slots, " + picks.Count + " swaps pending. Select a mod, pick a new skin, click \"Set skin\".";
    }
    List<Slot> Selected() { return grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Tag != null).Select(r => (Slot)r.Tag).ToList(); }

    // ---------- buttons ----------
    void SetSkin() {
        var sel = Selected().Where(s => s.Hero != "").ToList();
        if (sel.Count == 0) throw new Exception("Select a mod first.");
        if (sel.Select(s => s.Hero).Distinct().Count() > 1) throw new Exception("Select mods for one hero at a time.");
        var m = Regex.Match(target.Text.Trim(), @"(?:^|\()(\d{7,9})\)?$");
        if (!m.Success) throw new Exception("Pick a skin from the list, or type a 7 to 9 digit skin ID.");
        foreach (var s in sel) {
            if (m.Groups[1].Value == s.Skin) picks.Remove(s.Key + "|" + s.Skin);
            else picks[s.Key + "|" + s.Skin] = m.Groups[1].Value;
        }
        Show_();
    }
    void Clear() { foreach (var s in Selected()) picks.Remove(s.Key + "|" + s.Skin); Show_(); }
    void OpenMods() { Process.Start("explorer.exe", Q(Mods)); }

    static void CheckGameClosed() {
        if (Process.GetProcesses().Any(p => p.ProcessName.StartsWith("Marvel-Win64", StringComparison.OrdinalIgnoreCase)))
            throw new Exception("Close Marvel Rivals first.");
    }

    void Swap() {
        if (picks.Count == 0) throw new Exception("Set a new skin on at least one mod first.");
        CheckGameClosed();
        var groups = slots.Where(s => !s.Missing && picks.ContainsKey(s.Key + "|" + s.Skin)).GroupBy(s => s.Key + "|" + s.Base).ToList();
        int done = 0; var errors = new List<string>();
        notes.Clear();
        foreach (var g in groups) {
            var map = g.GroupBy(s => s.Skin).ToDictionary(x => x.Key, x => picks[x.First().Key + "|" + x.Key]);
            Status("Swapping " + g.First().Mod + " (this can take a while)");
            Log((Galacta ? "Project Galacta" : "Standard") + " swap, hero " + g.First().Hero + ": " + string.Join(", ", map.Select(x => x.Key + " -> " + x.Value).ToArray()));
            try {
                if (Galacta) SwapGalacta(slots.Where(s => !s.Missing && s.Key == g.First().Key).ToList(), map);
                else SwapStandard(g.First(), map);
                done++;
            } catch (Exception ex) { Log("ERROR swapping " + g.First().Mod + ": " + ex); errors.Add(g.First().Mod + ": " + ex.Message); }
        }
        foreach (var n in notes) Log("Note: " + n);
        Log(done + " of " + groups.Count + " mods swapped");
        Reload();
        MessageBox.Show(done + " of " + groups.Count + " mods swapped." + (errors.Count > 0 ? "\n\n" + string.Join("\n\n", errors.ToArray()) : "")
            + (notes.Count > 0 ? "\n\n" + string.Join("\n\n", notes.ToArray()) : ""), Text);
    }

    // Builds into a temp folder first, so a failed repack leaves the installed mod alone
    void Repack(string stage, string basePath, string tmp, bool rivals = false) {
        var built = Path.Combine(tmp, "built"); Directory.CreateDirectory(built);
        var outBase = Path.Combine(built, Path.GetFileName(basePath));
        if (rivals) {
            ZeroUe3Version(stage);
            // The Rivals tool names its output after the input folder
            var named = Path.Combine(tmp, "pack", Path.GetFileName(basePath));
            Directory.CreateDirectory(Path.GetDirectoryName(named));
            Directory.Move(stage, named);
            Rivals("pack " + Q(named) + " -o " + Q(built) + " --no-mod-suffix --game-paks-dir " + Q(Paks));
        } else Retoc("to-zen --version UE5_3 " + Q(stage) + " " + Q(outBase + ".utoc"));
        if (!File.Exists(outBase + ".utoc") || !File.Exists(outBase + ".ucas")) throw new Exception("Repacking produced no output. The mod was not changed.");
        File.Copy(outBase + ".ucas", basePath + ".ucas", true);
        File.Copy(outBase + ".utoc", basePath + ".utoc", true);
        if (!File.Exists(basePath + ".pak") && File.Exists(outBase + ".pak")) File.Copy(outBase + ".pak", basePath + ".pak");
    }

    // Regular retoc writes 864 as the old UE3 version in asset headers; the Rivals tool only packs 0
    static void ZeroUe3Version(string dir) {
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) {
            if (!f.EndsWith(".uasset") && !f.EndsWith(".umap")) continue;
            using (var s = File.Open(f, FileMode.Open, FileAccess.ReadWrite)) {
                var head = new byte[12];
                if (s.Read(head, 0, 12) != 12 || BitConverter.ToUInt32(head, 0) != 0x9E2A83C1u || BitConverter.ToInt32(head, 8) != 864) continue;
                s.Position = 8; s.Write(new byte[4], 0, 4);
            }
        }
    }

    void SwapGalacta(List<Slot> mod, Dictionary<string, string> map) {
        var first = mod[0];
        var backup = Path.Combine(BackupRoot, first.Sub);
        if (!Directory.Exists(backup)) {
            CopySet(first.Base, backup);
            File.WriteAllText(Path.Combine(backup, "_orig_lines.txt"), string.Join("\r\n", mod.Select(s => string.Join("|", s.Cols)).ToArray()) + "\r\n", Utf8);
            File.WriteAllText(Path.Combine(backup, "_display.txt"), first.Mod + " (" + HeroName(first.Hero) + ")", Utf8);
        }
        var tmp = NewTemp(Path.GetTempPath());
        try {
            var legacy = Path.Combine(tmp, "legacy");
            // retoc needs the bundle beside the game files while it unpacks
            var name = Path.GetFileName(first.Base);
            try {
                CopySet(first.Base, Paks);
                Retoc(Key + "to-legacy " + Q(Paks) + " " + Q(legacy) + " --filter " + Q(first.Sub));
            } finally {
                foreach (var f in Directory.GetFiles(Paks, name + ".*")) File.Delete(f);
            }
            var meshes = Path.Combine(legacy, @"Marvel\Content\Marvel\ProjectGalacta\Meshes\" + first.Hero);
            foreach (var kv in map) {
                var from = Path.Combine(meshes, kv.Key + "\\" + first.Sub);
                var to = Path.Combine(meshes, kv.Value + "\\" + first.Sub);
                if (!Directory.Exists(from)) throw new Exception("The mod has no mesh folder for skin " + kv.Key);
                foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) {
                    var dest = to + f.Substring(from.Length);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(f, dest, true);
                    if (dest.EndsWith(".uasset"))
                        Patch(dest, new Dictionary<string, string> { { "/Meshes/" + first.Hero + "/" + kv.Key + "/", "/Meshes/" + first.Hero + "/" + kv.Value + "/" } });
                }
                Directory.Delete(from, true);
            }
            Repack(legacy, first.Base, tmp);

            var lines = ReadManifest();
            foreach (var s in mod) {
                string id; if (!map.TryGetValue(s.Skin, out id)) id = s.Skin;
                var c = s.Cols.Concat(Enumerable.Repeat("", 8)).Take(8).ToArray();
                if (c[5] == "") c[5] = "0";
                string from = "/Meshes/" + s.Hero + "/" + s.Skin + "/", to = "/Meshes/" + s.Hero + "/" + id + "/";
                c[1] = id; c[2] = c[2].Replace(from, to); c[6] = c[6].Replace(from, to);
                if (portrait.Checked) c[7] = "/Game/Marvel/UI/Textures/Show/Skin/img_skin_" + id + ".img_skin_" + id;
                lines[s.Line] = string.Join("|", c);
            }
            WriteManifest(lines);
        } finally { Wipe(tmp); }
    }

    void SwapStandard(Slot mod, Dictionary<string, string> map) {
        // Hard links only work within one drive; otherwise work beside the game so game files aren't copied
        var temp = Path.GetTempPath();
        if (!string.Equals(Path.GetPathRoot(temp), Path.GetPathRoot(Paks), StringComparison.OrdinalIgnoreCase))
            temp = Path.GetFullPath(Path.Combine(Paks, ".."));
        var tmp = NewTemp(temp);
        try {
            var paths = MeshPaths(mod.Base + ".utoc", tmp);
            var links = Path.Combine(tmp, "links"); var legacy = Path.Combine(tmp, "legacy"); var stage = Path.Combine(tmp, "stage");
            Directory.CreateDirectory(links);
            // Only global and character containers are linked: opening every game pak made each swap much slower
            foreach (var f in Directory.GetFiles(Paks)) {
                var n = Path.GetFileName(f);
                bool global = n.StartsWith("global", StringComparison.OrdinalIgnoreCase);
                if (!global && !n.StartsWith("pakchunkCharacter", StringComparison.OrdinalIgnoreCase)) continue;
                if (!CreateHardLink(Path.Combine(links, global ? n : "0000_" + n), f, IntPtr.Zero))
                    throw new Exception("Could not link " + n + ". The game drive needs to be NTFS.");
            }
            // The mod is unpacked on its own. Read next to the game containers, retoc can return the
            // game's copy of a file the mod replaces, which silently drops the mod's textures.
            {
                Status(mod.Mod + ": unpacking with the Rivals tool");
                var unpack = "unpack " + Q(mod.Base + ".utoc") + " -o " + Q(legacy) + " --game-paks-dir " + Q(Paks);
                // Never repack a mod that lost files on the way out
                Func<string> missing = () => paths.Where(x => x.EndsWith(".uasset"))
                    .FirstOrDefault(x => !File.Exists(Path.Combine(legacy, x.Replace("../", "").Replace('/', '\\'))));
                // Quick pass first; open every game container only if that is not enough
                bool quick;
                Wipe(legacy);
                try { Rivals(unpack); quick = missing() == null; }
                catch (Exception) { quick = false; }
                if (!quick) {
                    Status(mod.Mod + ": unpacking again with every game file (slower)");
                    Wipe(legacy);
                    Rivals(unpack + " --full-iostore-check");
                    var lost = missing();
                    if (lost != null) throw new Exception("The Rivals tool did not produce " + lost + "\nThe mod was not changed.");
                }
            }
            // Take the mod's textures again with only the mod and the game's global container visible,
            // so a game texture can never stand in for the mod's own
            var textures = paths.Where(x => x.EndsWith(".uasset") && x.Contains("/Textures/")).ToList();
            if (textures.Count > 0) {
                Status(mod.Mod + ": taking the mod's own textures");
                var alone = Path.Combine(tmp, "alone"); var pure = Path.Combine(tmp, "pure");
                CopySet(mod.Base, alone);
                foreach (var f in Directory.GetFiles(Paks, "global.*"))
                    if (!CreateHardLink(Path.Combine(alone, Path.GetFileName(f)), f, IntPtr.Zero))
                        throw new Exception("Could not link " + Path.GetFileName(f) + ". The mod was not changed.");
                Retoc(Key + "to-legacy " + Q(alone) + " " + Q(pure) + " --filter " + Q("/Textures/"));
                foreach (var x in textures) {
                    var rel = x.Replace("../", "").Replace('/', '\\');
                    if (!File.Exists(Path.Combine(pure, rel))) throw new Exception("Could not read the mod's texture " + x + "\nThe mod was not changed.");
                    var sub = Path.GetDirectoryName(rel); var parts = Path.GetFileNameWithoutExtension(rel) + ".*";
                    foreach (var f in Directory.GetFiles(Path.Combine(legacy, sub), parts)) File.Delete(f);
                    foreach (var f in Directory.GetFiles(Path.Combine(pure, sub), parts))
                        File.Copy(f, Path.Combine(legacy, sub, Path.GetFileName(f)));
                }
            }
            var strings = new Dictionary<string, string>();
            foreach (var kv in map) {
                strings["/" + mod.Hero + "/" + kv.Key + "/"] = "/" + mod.Hero + "/" + kv.Value + "/";
                // CarryMeshes requires both IDs to be the same length, so names can be changed safely
                strings["_" + kv.Key] = "_" + kv.Value;
            }
            // Always run: a mod can have a mesh for one form of a skin and only textures for another
            CarryMeshes(mod, map, links, legacy, tmp);
            foreach (var f in Directory.GetFiles(Path.Combine(legacy, @"Marvel\Content"), "*", SearchOption.AllDirectories)) {
                var rel = f.Substring(legacy.Length).TrimStart('\\');
                foreach (var kv in map) {
                    rel = rel.Replace("\\" + mod.Hero + "\\" + kv.Key + "\\", "\\" + mod.Hero + "\\" + kv.Value + "\\");
                    rel = rel.Replace("_" + kv.Key, "_" + kv.Value);
                }
                var dest = Path.Combine(stage, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(f, dest, true);
                if (dest.EndsWith(".uasset")) { Patch(dest, strings); PatchNameNumbers(dest, map); }
            }
            var backup = Path.Combine(BackupRoot, mod.Key);
            var saved = Path.Combine(backup, "_orig_path.txt");
            // Backups are named after the mod, so two mods with one name must not share a folder
            if (File.Exists(saved) && !string.Equals(File.ReadAllText(saved).Trim(), Path.GetDirectoryName(mod.Base), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Another mod with this name already has a backup. Rename this mod's files first.");
            if (!Directory.Exists(backup)) {
                CopySet(mod.Base, backup);
                File.WriteAllText(Path.Combine(backup, "_orig_path.txt"), Path.GetDirectoryName(mod.Base), Utf8);
            }
            // Pack with regular retoc: meshes packed by the Rivals tool crashed the game on load
            Repack(stage, mod.Base, tmp);
        } finally { Wipe(tmp); }
    }

    // A mod is made for its own skin's meshes, so bring any it lacks, and what they use, from the game.
    // Files the mod already has are kept. The normal move then takes everything to the new skin.
    void CarryMeshes(Slot mod, Dictionary<string, string> map, string links, string legacy, string tmp) {
        var content = Path.Combine(legacy, @"Marvel\Content");
        foreach (var kv in map) {
            if (kv.Key.Length != kv.Value.Length) throw new Exception("Carrying a mesh over needs skin IDs of the same length. The mod was not changed.");
            Status(mod.Mod + ": getting the mesh of skin " + kv.Key);
            var folder = @"Marvel\Characters\" + mod.Hero + "\\" + kv.Key;
            var vanilla = Path.Combine(tmp, "vanilla_" + kv.Key);
            Retoc(Key + "to-legacy " + Q(links) + " " + Q(vanilla) + " --filter " + Q("/Characters/" + mod.Hero + "/" + kv.Key + "/"));
            var from = Path.Combine(vanilla, @"Marvel\Content");
            var meshes = MeshFiles(Path.Combine(from, folder));
            if (meshes.Count == 0) throw new Exception("No mesh was found in the game for skin " + kv.Key + ". The mod was not changed.");

            // Meshes must come out with the Rivals tool, which repacks them. Its filter takes exact file paths only.
            var again = Path.Combine(tmp, "mesh_" + kv.Key);
            var filters = string.Concat(meshes.Select(f => " --filter " + Q("../../../Marvel/Content/" + f.Substring(from.Length + 1).Replace('\\', '/'))).ToArray());
            Rivals("unpack " + Q(Path.Combine(Paks, "pakchunkCharacter-Windows.utoc")) + " -o " + Q(again) + filters + " --game-paks-dir " + Q(Paks));
            foreach (var f in meshes) {
                var better = Path.Combine(again, @"Marvel\Content", f.Substring(from.Length + 1));
                if (!File.Exists(better)) throw new Exception("The Rivals tool did not produce " + Path.GetFileName(f) + ". The mod was not changed.");
                var parts = Path.GetFileNameWithoutExtension(f) + ".*";
                foreach (var old in Directory.GetFiles(Path.GetDirectoryName(f), parts)) File.Delete(old);
                foreach (var part in Directory.GetFiles(Path.GetDirectoryName(better), parts))
                    File.Copy(part, Path.Combine(Path.GetDirectoryName(f), Path.GetFileName(part)), true);
            }

            // Check that the carried meshes will land on the names the new skin uses
            var check = Path.Combine(tmp, "target_" + kv.Value);
            Retoc(Key + "to-legacy " + Q(links) + " " + Q(check) + " --filter " + Q("/Characters/" + mod.Hero + "/" + kv.Value + "/Meshes/"));
            var wanted = MeshFiles(Path.Combine(check, @"Marvel\Content\Marvel\Characters\" + mod.Hero + "\\" + kv.Value)).Select(f => Path.GetFileName(f)).ToList();
            var left = wanted.Except(meshes.Select(f => Path.GetFileName(f).Replace(kv.Key, kv.Value)), StringComparer.OrdinalIgnoreCase).ToList();
            if (wanted.Count == 0 || left.Count == wanted.Count)
                throw new Exception("Could not match the mesh names of skin " + kv.Key + " to skin " + kv.Value + ". The mod was not changed.");
            // Skeletons and physics assets share the SK_ prefix but are not meshes, so don't warn about them
            left.RemoveAll(n => Regex.IsMatch(n, @"_(Skeleton|PhysicsAsset\d*)\.uasset$", RegexOptions.IgnoreCase));
            if (left.Count > 0) notes.Add(mod.Mod + ": these meshes of skin " + kv.Value + " were not replaced: " + string.Join(", ", left.ToArray()));

            // Follow references from the meshes and the mod's files, staying inside the source skin's folder
            var queue = new Queue<string>(meshes.Select(f => f.Substring(from.Length + 1)));
            var own = Path.Combine(content, folder);
            if (Directory.Exists(own))
                foreach (var f in Directory.GetFiles(own, "*.uasset", SearchOption.AllDirectories)) queue.Enqueue(f.Substring(content.Length + 1));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var refs = new Regex("/Game/(Marvel/Characters/" + mod.Hero + "/" + kv.Key + @"/[A-Za-z0-9_\-/]+)");
            while (queue.Count > 0) {
                var rel = queue.Dequeue();
                if (!seen.Add(rel)) continue;
                var dest = Path.Combine(content, rel);
                if (!File.Exists(dest)) {
                    var src = Path.Combine(from, rel);
                    if (!File.Exists(src)) continue;
                    // Keep the new skin's own skeleton: its animations are built for it, and replacing it can crash the game
                    if (rel.EndsWith("_Skeleton.uasset", StringComparison.OrdinalIgnoreCase)
                        && wanted.Contains(Path.GetFileName(rel).Replace(kv.Key, kv.Value), StringComparer.OrdinalIgnoreCase)) { Log("Kept target skeleton instead of: " + rel); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    Log("Added from game: " + rel);
                    foreach (var part in Directory.GetFiles(Path.GetDirectoryName(src), Path.GetFileNameWithoutExtension(src) + ".*"))
                        File.Copy(part, Path.Combine(Path.GetDirectoryName(dest), Path.GetFileName(part)), true);
                }
                foreach (Match m in refs.Matches(Iso.GetString(File.ReadAllBytes(dest))))
                    queue.Enqueue(m.Groups[1].Value.Replace('/', '\\') + ".uasset");
            }
        }
    }

    static List<string> MeshFiles(string dir) {
        if (!Directory.Exists(dir)) return new List<string>();
        return Directory.GetFiles(dir, "*.uasset", SearchOption.AllDirectories).Where(f => Regex.IsMatch(Path.GetFileName(f), "^(SK|SM)_")).ToList();
    }

    // Unreal stores a name like SK_1031_1031300 as "SK_1031" plus the number 1031301, which text replacing misses
    static void PatchNameNumbers(string file, Dictionary<string, string> map) {
        var bytes = File.ReadAllBytes(file);
        var numbers = map.ToDictionary(kv => int.Parse(kv.Key) + 1, kv => int.Parse(kv.Value) + 1);
        for (int i = 0; i + 4 <= bytes.Length; i++) {
            int to;
            if (!numbers.TryGetValue(BitConverter.ToInt32(bytes, i), out to)) continue;
            BitConverter.GetBytes(to).CopyTo(bytes, i);
            i += 3;
        }
        File.WriteAllBytes(file, bytes);
    }

    // Replaces asset paths; when the length changes, fixes the length prefix of the path string
    static void Patch(string file, Dictionary<string, string> replacements) {
        var bytes = File.ReadAllBytes(file);
        foreach (var kv in replacements) {
            if (kv.Key == kv.Value) continue;
            var text = Iso.GetString(bytes);
            int delta = kv.Value.Length - kv.Key.Length;
            if (delta == 0) { bytes = Iso.GetBytes(text.Replace(kv.Key, kv.Value)); continue; }
            var ms = new MemoryStream(); int last = 0;
            for (int i = text.IndexOf(kv.Key, StringComparison.Ordinal); i >= 0; i = text.IndexOf(kv.Key, last, StringComparison.Ordinal)) {
                ms.Write(bytes, last, i - last);
                var buf = ms.ToArray();
                for (int p = buf.Length - 7; p >= Math.Max(0, buf.Length - 160); p--) {
                    if (buf[p + 4] != '/' || buf[p + 5] != 'G' || buf[p + 6] != 'a') continue;
                    int len = BitConverter.ToInt32(buf, p);
                    if (len > 10 && len < 512) { ms.Position = p; ms.Write(BitConverter.GetBytes(len + delta), 0, 4); ms.Position = ms.Length; }
                    break;
                }
                var add = Iso.GetBytes(kv.Value); ms.Write(add, 0, add.Length);
                last = i + kv.Key.Length;
            }
            ms.Write(bytes, last, bytes.Length - last);
            bytes = ms.ToArray();
        }
        File.WriteAllBytes(file, bytes);
    }

    void Restore() {
        var mods = Selected().Where(s => Directory.Exists(Path.Combine(BackupRoot, BackupName(s)))).GroupBy(BackupName).ToList();
        if (mods.Count == 0) throw new Exception("Select a mod that has a backup.");
        CheckGameClosed();
        if (MessageBox.Show("Restore " + mods.Count + " mod(s) to the original files?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        foreach (var g in mods) {
            var backup = Path.Combine(BackupRoot, g.Key);
            var origPath = Path.Combine(backup, "_orig_path.txt");
            var dest = Galacta ? Converted : File.Exists(origPath) ? File.ReadAllText(origPath).Trim() : Mods;
            Directory.CreateDirectory(dest);
            foreach (var f in Directory.GetFiles(backup))
                if (!new[] { "_orig_lines.txt", "_display.txt", "_orig_path.txt" }.Contains(Path.GetFileName(f)))
                    File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), true);
            var orig = Path.Combine(backup, "_orig_lines.txt");
            if (Galacta && File.Exists(orig) && File.Exists(Manifest))
                WriteManifest(ReadManifest().Where(l => !l.Contains("/" + g.Key + "/")).Concat(File.ReadAllLines(orig).Where(l => l.Trim() != "")));
            Directory.Delete(backup, true);
            Log("Restored " + g.Key);
        }
        Reload();
    }

    // ---------- settings ----------
    static string Find(string dir, string name, int depth) {
        try {
            var p = Path.Combine(dir, name);
            if (File.Exists(p)) return p;
            if (depth > 0) foreach (var d in Directory.GetDirectories(dir)) { var hit = Find(d, name, depth - 1); if (hit != null) return hit; }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return null;
    }

    void AutoDetect() {
        if (Cfg("AesKey") == "") cfg["AesKey"] = "0x0C263D8C22DCB085894899C3A3796383E9BF9DE0CBFB08C9BF2DEF2E84F29D74";
        if (Directory.Exists(Cfg("GamePaksDir"))) return;
        foreach (var game in new[] { @"C:\Program Files (x86)\Steam\steamapps\common\MarvelRivals", @"D:\SteamLibrary\steamapps\common\MarvelRivals",
                @"E:\SteamLibrary\steamapps\common\MarvelRivals", @"C:\Program Files\Epic Games\MarvelRivals", @"C:\Games\Loading Bay\Marvel Rivals" }) {
            var paks = Path.Combine(game, @"MarvelGame\Marvel\Content\Paks");
            if (Directory.Exists(paks)) { cfg["GamePaksDir"] = paks; return; }
        }
        // Reuse the folder already set in Audio Mod Maker
        var other = Path.Combine(Root, @"..\Audio Mod Maker\files\config.json");
        if (File.Exists(other)) {
            object v; var d = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(other));
            if (d.TryGetValue("GamePaksDir", out v)) cfg["GamePaksDir"] = v;
        }
    }

    void Settings() {
        string[] keys = { "GamePaksDir", "Retoc", "RivalsCli", "AesKey" };
        string[] labels = { "Game Paks folder", "retoc.exe (optional)", "Rivals retoc (optional)", "AES key" };
        bool saved = false;
        using (var f = new Form { Text = "Settings", ClientSize = new Size(680, 186), StartPosition = FormStartPosition.CenterParent }) {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96F, 96F); f.AutoScaleMode = AutoScaleMode.Dpi; f.Font = Font;
            var boxes = new TextBox[keys.Length];
            for (int i = 0; i < keys.Length; i++) {
                f.Controls.Add(new Label { Text = labels[i], Left = 10, Top = 14 + i * 32, AutoSize = true });
                var box = boxes[i] = new TextBox { Left = 175, Top = 10 + i * 32, Width = 405, Text = Cfg(keys[i]) };
                f.Controls.Add(box);
                if (keys[i] == "AesKey") continue;
                bool folder = keys[i].EndsWith("Dir");
                var browse = new RoundButton { Text = "Browse", Left = 588, Top = 8 + i * 32, Width = 77, Height = 28 };
                browse.Click += (s, e) => {
                    if (folder) { using (var d = new FolderBrowserDialog { SelectedPath = box.Text }) if (d.ShowDialog() == DialogResult.OK) box.Text = d.SelectedPath; }
                    else { using (var d = new OpenFileDialog { Filter = "Programs (*.exe)|*.exe" }) if (d.ShowDialog() == DialogResult.OK) box.Text = d.FileName; }
                };
                f.Controls.Add(browse);
            }
            f.Controls.Add(new RoundButton { Text = "Save", Left = 575, Top = 142, Width = 90, Height = 34, DialogResult = DialogResult.OK });
            Theme.Apply(f);
            f.ResumeLayout(false);
            if (f.ShowDialog(this) == DialogResult.OK) {
                for (int i = 0; i < keys.Length; i++) cfg[keys[i]] = boxes[i].Text.Trim().Trim('"');
                File.WriteAllText(Path.Combine(Data, "config.json"), json.Serialize(cfg));
                saved = true;
            }
        }
        if (saved) Reload();
    }
}
