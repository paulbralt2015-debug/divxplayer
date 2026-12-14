using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DivXPlayerModern
{
    /// <summary>
    /// Interface moderne de DivX Operational Player.
    /// Toute la lecture (vidéo + audio) est assurée par le contrôle d'origine
    /// Windows Media Player 6.4 (msdxm.ocx), hébergé dans <see cref="WmpHost"/>.
    /// </summary>
    internal sealed class MainForm : Form
    {
        // Valeurs de l'énumération du contrôle msdxm.ocx
        private const int PlayStopped = 0, PlayPaused = 1, PlayPlaying = 2;
        private const int DisplayFitToSize = 4; // mpFitToSize

        private static readonly Color Back = Color.FromArgb(24, 24, 28);
        private static readonly Color Panel2 = Color.FromArgb(36, 36, 42);
        private static readonly Color Accent = Color.FromArgb(0, 150, 255);
        private static readonly Color Fore = Color.FromArgb(235, 235, 240);

        private readonly Settings cfg;
        private readonly string[] startupArgs;

        private WmpHost host;
        private dynamic ocx;   // moteur d'origine (IDispatch)

        private readonly MenuStrip menu = new MenuStrip();
        private readonly Panel bar = new Panel();
        private readonly ListBox list = new ListBox();
        private readonly Button btnPrev = new Button(), btnPlay = new Button(), btnStop = new Button(),
                                btnNext = new Button(), btnFull = new Button();
        private readonly TrackBar seek = new TrackBar(), vol = new TrackBar();
        private readonly Label lblTime = new Label();
        private readonly Timer ticker = new Timer();

        private ToolStripMenuItem miFull, miPlaylist, miTop, miAutoFull, miHideBar, miRemember;

        private readonly List<string> items = new List<string>();
        private int current = -1;
        private bool seeking, userStopped, muted, selfSelect;
        private int lastState = PlayStopped;

        // plein écran
        private bool fullscreen;
        private Rectangle prevBounds;
        private FormWindowState prevState;
        private Point lastCursor;
        private int lastMoveTick;

        public MainForm(string[] args)
        {
            startupArgs = args ?? new string[0];
            cfg = Settings.Load();
            muted = cfg.Muted;

            Text = "DivX Operational Player";
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.Black;
            ForeColor = Fore;
            MinimumSize = new Size(560, 360);
            KeyPreview = true;
            AllowDrop = true;
            DoubleBuffered = true;

            BuildMenu();
            BuildBar();
            BuildList();

            Controls.Add(list);
            Controls.Add(bar);
            Controls.Add(menu);
            MainMenuStrip = menu;

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            Resize += delegate { DoLayout(); };

            ticker.Interval = 250;
            ticker.Tick += delegate { Tick(); };
        }

        // ------------------------------------------------------------------ démarrage

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            if (cfg.RememberWindow && cfg.X >= 0 && cfg.Y >= 0)
            {
                var r = new Rectangle(cfg.X, cfg.Y, Math.Max(cfg.W, MinimumSize.Width), Math.Max(cfg.H, MinimumSize.Height));
                if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r)))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = r;
                }
            }
            else
            {
                ClientSize = new Size(S(cfg.W > 0 ? cfg.W : 960), S(cfg.H > 0 ? cfg.H : 600));
            }

            TopMost = cfg.AlwaysOnTop;
            list.Visible = cfg.ShowPlaylist;

            if (!InitEngine())
            {
                BeginInvoke(new Action(Close)); // fermeture après la fin du chargement
                return;
            }
            DoLayout();
            ticker.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var files = startupArgs.Where(a => File.Exists(a)).ToArray();
            if (files.Length > 0) OpenFiles(files, true);
        }

        /// <summary>Vérifie dans le registre (vue 32 bits) que msdxm.ocx est enregistré et présent.</summary>
        private static string CheckEngine()
        {
            try
            {
                using (var root = Microsoft.Win32.RegistryKey.OpenBaseKey(
                    Microsoft.Win32.RegistryHive.ClassesRoot, Microsoft.Win32.RegistryView.Registry32))
                using (var k = root.OpenSubKey(@"CLSID\{" + WmpHost.Clsid + @"}\InprocServer32"))
                {
                    if (k == null) return "Le composant n'est pas enregistré (CLSID absent du registre 32 bits).";
                    string path = k.GetValue(null) as string;
                    if (string.IsNullOrEmpty(path)) return "L'enregistrement du composant est vide.";
                    path = Environment.ExpandEnvironmentVariables(path.Trim('"'));
                    if (!File.Exists(path)) return "Le fichier enregistré est introuvable :\n" + path;
                }
            }
            catch { /* vérification impossible : on laisse le chargement tenter sa chance */ }
            return null;
        }

        private void ShowEngineError(string detail)
        {
            MessageBox.Show(this,
                "Le moteur d'origine du lecteur (msdxm.ocx, Windows Media Player 6.4) est indisponible.\n\n" +
                detail + "\n\n" +
                "Ouvrez une invite de commandes en administrateur et exécutez :\n" +
                "regsvr32 %windir%\\SysWOW64\\msdxm.ocx\n\n" +
                "Si ce fichier n'existe pas sur votre Windows, copiez le msdxm.ocx d'un ancien Windows " +
                "(ou de l'installation d'origine du lecteur) dans ce dossier, puis enregistrez-le avec regsvr32.",
                "DivX Operational Player — moteur indisponible",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private bool InitEngine()
        {
            string problem = CheckEngine();
            if (problem != null)
            {
                ShowEngineError(problem);
                return false;
            }

            try
            {
                host = new WmpHost();
                host.TabStop = false;
                try
                {
                    host.AllowDrop = true;
                    host.DragEnter += OnDragEnter;
                    host.DragDrop += OnDragDrop;
                }
                catch { /* le glisser-déposer sur la vidéo est facultatif */ }
                Controls.Add(host);
                host.SendToBack();
                IntPtr forceCreate = host.Handle; // force la création du contrôle ActiveX
                ocx = host.GetOcx();
                if (ocx == null) throw new InvalidOperationException("Le contrôle ActiveX n'a renvoyé aucun objet.");

                Guard(() => ocx.ShowControls = false);
                Guard(() => ocx.ShowDisplay = false);
                Guard(() => ocx.ShowStatusBar = false);
                Guard(() => ocx.ShowTracker = false);
                Guard(() => ocx.ShowPositionControls = false);
                Guard(() => ocx.ShowAudioControls = false);
                Guard(() => ocx.ShowGotoBar = false);
                Guard(() => ocx.ShowCaptioning = false);
                Guard(() => ocx.EnableContextMenu = false);
                Guard(() => ocx.AutoStart = true);
                Guard(() => ocx.DisplaySize = DisplayFitToSize);
                vol.Value = Math.Max(0, Math.Min(100, cfg.Volume));
                ApplyVolume();
                return true;
            }
            catch (Exception ex)
            {
                Program.Report(ex);
                ShowEngineError("Détail : " + ex.Message);
                return false;
            }
        }

        private static void Guard(Action a)
        {
            try { a(); } catch { /* propriété non gérée par cette version du contrôle */ }
        }

        // ------------------------------------------------------------------ interface

        private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        private void BuildMenu()
        {
            menu.BackColor = Panel2;
            menu.ForeColor = Fore;
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkColors());

            var file = new ToolStripMenuItem("Fichier");
            file.DropDownItems.Add(Item("Ouvrir des fichiers…", (s, e) => OpenDialog(true), null, Keys.Control | Keys.O));
            file.DropDownItems.Add(Item("Ajouter à la liste…", (s, e) => OpenDialog(false), null, Keys.Control | Keys.Shift | Keys.O));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item("Quitter", (s, e) => Close(), "Alt+F4"));

            var play = new ToolStripMenuItem("Lecture");
            play.DropDownItems.Add(Item("Lecture / Pause", (s, e) => TogglePlay(), "Espace"));
            play.DropDownItems.Add(Item("Stop", (s, e) => StopPlayback(), "S"));
            play.DropDownItems.Add(Item("Précédent", (s, e) => Step(-1), "PgPréc"));
            play.DropDownItems.Add(Item("Suivant", (s, e) => Step(1), "PgSuiv"));
            play.DropDownItems.Add(new ToolStripSeparator());
            play.DropDownItems.Add(Item("Reculer de 10 s", (s, e) => Skip(-10), "←"));
            play.DropDownItems.Add(Item("Avancer de 10 s", (s, e) => Skip(10), "→"));
            play.DropDownItems.Add(new ToolStripSeparator());
            play.DropDownItems.Add(Item("Muet", (s, e) => ToggleMute(), "M"));

            var view = new ToolStripMenuItem("Affichage");
            miFull = Item("Plein écran", (s, e) => ToggleFullscreen(), "F11 / Alt+Entrée");
            miPlaylist = Item("Liste de lecture", (s, e) => TogglePlaylist(), "F9");
            miPlaylist.CheckOnClick = false;
            miTop = Item("Toujours au premier plan", (s, e) => SetTopMost(!cfg.AlwaysOnTop));
            miPlaylist.Checked = cfg.ShowPlaylist;
            miTop.Checked = cfg.AlwaysOnTop;
            view.DropDownItems.Add(miFull);
            view.DropDownItems.Add(miPlaylist);
            view.DropDownItems.Add(miTop);

            var opt = new ToolStripMenuItem("Options");
            miAutoFull = Item("Passer en plein écran au lancement d'une lecture", (s, e) => cfg.AutoFullscreen = ((ToolStripMenuItem)s).Checked);
            miAutoFull.CheckOnClick = true; miAutoFull.Checked = cfg.AutoFullscreen;
            miHideBar = Item("Masquer les commandes en plein écran", (s, e) => cfg.HideBarInFullscreen = ((ToolStripMenuItem)s).Checked);
            miHideBar.CheckOnClick = true; miHideBar.Checked = cfg.HideBarInFullscreen;
            miRemember = Item("Mémoriser la position et la taille de la fenêtre", (s, e) => cfg.RememberWindow = ((ToolStripMenuItem)s).Checked);
            miRemember.CheckOnClick = true; miRemember.Checked = cfg.RememberWindow;
            opt.DropDownItems.Add(miAutoFull);
            opt.DropDownItems.Add(miHideBar);
            opt.DropDownItems.Add(miRemember);

            var help = new ToolStripMenuItem("Aide");
            help.DropDownItems.Add(Item("À propos…", (s, e) => MessageBox.Show(this,
                "DivX Operational Player — interface modernisée\n\n" +
                "Moteur vidéo et audio : composant d'origine Windows Media Player 6.4 (msdxm.ocx), inchangé.\n" +
                "Programme d'origine : Gromkov's Software, 2001-2003.",
                "À propos", MessageBoxButtons.OK, MessageBoxIcon.Information)));

            menu.Items.AddRange(new ToolStripItem[] { file, play, view, opt, help });
            foreach (ToolStripMenuItem top in menu.Items) StyleDrop(top);
        }

        private void StyleDrop(ToolStripMenuItem m)
        {
            m.BackColor = Panel2;
            m.ForeColor = Fore;
            foreach (ToolStripItem it in m.DropDownItems)
            {
                it.BackColor = Panel2;
                it.ForeColor = Fore;
            }
        }

        private ToolStripMenuItem Item(string text, EventHandler click, string hint = null, Keys keys = Keys.None)
        {
            var it = new ToolStripMenuItem(text);
            if (click != null) it.Click += click;
            if (hint != null) it.ShortcutKeyDisplayString = hint;
            if (keys != Keys.None) it.ShortcutKeys = keys;
            return it;
        }

        private void BuildBar()
        {
            bar.BackColor = Panel2;
            bar.Height = S(52);
            bar.AllowDrop = true;
            bar.DragEnter += OnDragEnter;
            bar.DragDrop += OnDragDrop;

            Setup(btnPrev, "|◀", "Précédent", () => Step(-1));
            Setup(btnPlay, "▶", "Lecture / Pause", TogglePlay);
            Setup(btnStop, "■", "Stop", StopPlayback);
            Setup(btnNext, "▶|", "Suivant", () => Step(1));
            Setup(btnFull, "⛶", "Plein écran (F11)", ToggleFullscreen);

            seek.Minimum = 0; seek.Maximum = 1000; seek.TickStyle = TickStyle.None; seek.TabStop = false;
            seek.MouseDown += (s, e) => { seeking = true; SeekFromMouse(e.X); };
            seek.MouseMove += (s, e) => { if (seeking && e.Button == MouseButtons.Left) SeekFromMouse(e.X); };
            seek.MouseUp += (s, e) => { SeekFromMouse(e.X); CommitSeek(); seeking = false; };

            vol.Minimum = 0; vol.Maximum = 100; vol.TickStyle = TickStyle.None; vol.TabStop = false;
            vol.Value = 80;
            vol.Scroll += (s, e) => { if (muted) muted = false; ApplyVolume(); };

            lblTime.Text = "00:00 / 00:00";
            lblTime.TextAlign = ContentAlignment.MiddleCenter;
            lblTime.ForeColor = Fore;

            bar.Controls.AddRange(new Control[] { btnPrev, btnPlay, btnStop, btnNext, seek, lblTime, vol, btnFull });
            bar.Resize += delegate { BarLayout(); };
            BarLayout();
        }

        private void Setup(Button b, string glyph, string tip, Action act)
        {
            b.Text = glyph;
            b.Font = new Font("Segoe UI Symbol", 10f);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 60, 70);
            b.FlatAppearance.MouseDownBackColor = Accent;
            b.BackColor = Panel2;
            b.ForeColor = Fore;
            b.TabStop = false;
            b.Click += (s, e) => act();
            new ToolTip().SetToolTip(b, tip);
        }

        private void BarLayout()
        {
            int pad = S(8), bw = S(40), bh = S(34), y = (bar.Height - bh) / 2, x = pad;
            foreach (var b in new[] { btnPrev, btnPlay, btnStop, btnNext })
            {
                b.SetBounds(x, y, bw, bh);
                x += bw + S(2);
            }
            btnFull.SetBounds(bar.Width - pad - bw, y, bw, bh);
            vol.SetBounds(btnFull.Left - S(8) - S(110), (bar.Height - vol.Height) / 2, S(110), vol.Height);
            lblTime.SetBounds(vol.Left - S(8) - S(120), y, S(120), bh);
            int sx = x + S(8);
            seek.SetBounds(sx, (bar.Height - seek.Height) / 2, Math.Max(S(60), lblTime.Left - S(8) - sx), seek.Height);
        }

        private void BuildList()
        {
            list.BackColor = Back;
            list.ForeColor = Fore;
            list.BorderStyle = BorderStyle.None;
            list.IntegralHeight = false;
            list.AllowDrop = true;
            list.DragEnter += OnDragEnter;
            list.DragDrop += OnDragDrop;
            list.DoubleClick += (s, e) => { if (list.SelectedIndex >= 0) PlayIndex(list.SelectedIndex); };
            list.SelectedIndexChanged += (s, e) => { };
        }

        private void DoLayout()
        {
            if (host == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            int top = menu.Visible ? menu.Height : 0;
            int listW = list.Visible ? S(260) : 0;
            int barH = bar.Height;
            int videoH = h - top - (fullscreen ? 0 : barH);

            host.SetBounds(0, top, Math.Max(1, w - listW), Math.Max(1, videoH));
            list.SetBounds(w - listW, top, listW, Math.Max(1, h - top - (fullscreen ? 0 : barH)));
            bar.SetBounds(0, h - barH, w, barH);
            bar.BringToFront();
        }

        // ------------------------------------------------------------------ plein écran

        private void ToggleFullscreen() { SetFullscreen(!fullscreen); }

        private void SetFullscreen(bool on)
        {
            if (on == fullscreen) return;
            SuspendLayout();
            if (on)
            {
                prevState = WindowState;
                prevBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Rectangle screen = Screen.FromControl(this).Bounds;
                fullscreen = true;
                menu.Visible = false;
                list.Visible = false;
                FormBorderStyle = FormBorderStyle.None;
                if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                Bounds = screen;
                TopMost = true; // recouvre la barre des tâches
                bar.Visible = true;
                lastCursor = Cursor.Position;
                lastMoveTick = Environment.TickCount;
            }
            else
            {
                fullscreen = false;
                TopMost = cfg.AlwaysOnTop;
                FormBorderStyle = FormBorderStyle.Sizable;
                menu.Visible = true;
                list.Visible = cfg.ShowPlaylist;
                bar.Visible = true;
                Bounds = prevBounds;
                WindowState = prevState;
            }
            miFull.Checked = fullscreen;
            btnFull.ForeColor = fullscreen ? Accent : Fore;
            ResumeLayout(true);
            DoLayout();
        }

        private void UpdateFullscreenBar()
        {
            if (!fullscreen) return;
            if (!cfg.HideBarInFullscreen) { bar.Visible = true; return; }

            Point p = Cursor.Position;
            if (p != lastCursor)
            {
                lastCursor = p;
                lastMoveTick = Environment.TickCount;
                if (!bar.Visible) bar.Visible = true;
            }
            else if (bar.Visible && Environment.TickCount - lastMoveTick > 2500)
            {
                if (!bar.Bounds.Contains(PointToClient(p))) bar.Visible = false;
            }
        }

        private void SetTopMost(bool on)
        {
            cfg.AlwaysOnTop = on;
            miTop.Checked = on;
            if (!fullscreen) TopMost = on;
        }

        private void TogglePlaylist()
        {
            if (fullscreen) return;
            cfg.ShowPlaylist = !cfg.ShowPlaylist;
            list.Visible = cfg.ShowPlaylist;
            miPlaylist.Checked = cfg.ShowPlaylist;
            DoLayout();
        }

        // ------------------------------------------------------------------ lecture

        private void OpenDialog(bool replace)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Ouvrir";
                dlg.Multiselect = true;
                dlg.Filter =
                    "Tous les médias|*.avi;*.mpg;*.mpeg;*.mpe;*.m1v;*.mp2;*.mpv2;*.mp2v;*.mpa;*.mp3;*.wav;*.wma;*.wmv;*.asf;*.wm;*.wax;*.wvx;*.asx;*.mid;*.midi;*.rmi;*.ivf;*.aif;*.aifc;*.aiff;*.mov;*.qt;*.au;*.snd;*.m3u|" +
                    "Vidéo|*.avi;*.mpg;*.mpeg;*.mpe;*.m1v;*.mpv2;*.mp2v;*.wmv;*.asf;*.wm;*.ivf;*.mov;*.qt|" +
                    "Audio|*.mp3;*.mp2;*.mpa;*.wav;*.wma;*.wax;*.mid;*.midi;*.rmi;*.aif;*.aifc;*.aiff;*.au;*.snd|" +
                    "Tous les fichiers|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK) OpenFiles(dlg.FileNames, replace);
            }
        }

        private void OpenFiles(string[] paths, bool replace)
        {
            var valid = paths.Where(File.Exists).ToArray();
            if (valid.Length == 0) return;
            if (replace)
            {
                items.Clear();
                list.Items.Clear();
            }
            int first = items.Count;
            foreach (string p in valid)
            {
                items.Add(p);
                list.Items.Add(Path.GetFileName(p));
            }
            if (replace || current < 0) PlayIndex(first);
        }

        private void PlayIndex(int i)
        {
            if (ocx == null || i < 0 || i >= items.Count) return;
            current = i;
            userStopped = false;
            selfSelect = true;
            list.SelectedIndex = i;
            selfSelect = false;
            try
            {
                ocx.FileName = items[i];
                Guard(() => ocx.AutoStart = true);
                Guard(() => ocx.DisplaySize = DisplayFitToSize);
                ApplyVolume();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Impossible de lire ce fichier :\n" + items[i] + "\n\n" + ex.Message,
                    "Lecture", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Text = Path.GetFileName(items[i]) + " — DivX Operational Player";
            if (cfg.AutoFullscreen && !fullscreen) SetFullscreen(true);
        }

        private void TogglePlay()
        {
            if (ocx == null) return;
            if (items.Count == 0) { OpenDialog(true); return; }
            try
            {
                int st = Convert.ToInt32(ocx.PlayState);
                if (st == PlayPlaying) ocx.Pause();
                else { userStopped = false; ocx.Play(); }
            }
            catch { }
        }

        private void StopPlayback()
        {
            if (ocx == null) return;
            userStopped = true;
            try { ocx.Stop(); } catch { }
            Guard(() => ocx.CurrentPosition = 0.0);
        }

        private void Step(int delta)
        {
            if (items.Count == 0) return;
            int n = current + delta;
            if (n < 0) n = 0;
            if (n >= items.Count) return;
            PlayIndex(n);
        }

        private void Skip(double seconds)
        {
            if (ocx == null) return;
            try
            {
                double dur = Convert.ToDouble(ocx.Duration);
                double pos = Convert.ToDouble(ocx.CurrentPosition) + seconds;
                if (pos < 0) pos = 0;
                if (dur > 0 && pos > dur) pos = dur;
                ocx.CurrentPosition = pos;
            }
            catch { }
        }

        private void SeekFromMouse(int x)
        {
            int margin = S(13);
            double f = (x - margin) / (double)Math.Max(1, seek.Width - 2 * margin);
            seek.Value = (int)Math.Max(0, Math.Min(1000, Math.Round(f * 1000)));
        }

        private void CommitSeek()
        {
            if (ocx == null) return;
            try
            {
                double dur = Convert.ToDouble(ocx.Duration);
                if (dur > 0) ocx.CurrentPosition = dur * seek.Value / 1000.0;
            }
            catch { }
        }

        private void ToggleMute()
        {
            muted = !muted;
            ApplyVolume();
        }

        private void ApplyVolume()
        {
            if (ocx == null) return;
            // Échelle du contrôle : -10000 (silence) à 0 (maximum), en centièmes de dB.
            int v = vol.Value <= 0 ? -10000 : (int)Math.Round(2000.0 * Math.Log10(vol.Value / 100.0));
            Guard(() => ocx.Volume = Math.Max(-10000, Math.Min(0, v)));
            Guard(() => ocx.Mute = muted);
            cfg.Volume = vol.Value;
            cfg.Muted = muted;
        }

        private void Tick()
        {
            UpdateFullscreenBar();
            if (ocx == null) return;
            int st;
            double dur = 0, pos = 0;
            try
            {
                st = Convert.ToInt32(ocx.PlayState);
                dur = Convert.ToDouble(ocx.Duration);
                pos = Convert.ToDouble(ocx.CurrentPosition);
            }
            catch { return; }

            // fin naturelle d'un fichier : on passe au suivant
            if (lastState == PlayPlaying && st == PlayStopped && !userStopped)
            {
                if (current + 1 < items.Count) { lastState = st; PlayIndex(current + 1); return; }
            }
            lastState = st;

            btnPlay.Text = st == PlayPlaying ? "❚❚" : "▶";
            if (!seeking)
            {
                seek.Value = dur > 0 ? (int)Math.Max(0, Math.Min(1000, pos / dur * 1000)) : 0;
                lblTime.Text = Fmt(pos) + " / " + Fmt(dur);
            }
        }

        private static string Fmt(double s)
        {
            if (double.IsNaN(s) || s < 0) s = 0;
            var t = TimeSpan.FromSeconds(s);
            return t.TotalHours >= 1
                ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }

        // ------------------------------------------------------------------ clavier / glisser-déposer

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool inList = ActiveControl is ListBox;
            switch (keyData)
            {
                case Keys.F11:
                case Keys.Alt | Keys.Enter:
                    ToggleFullscreen(); return true;
                case Keys.Escape:
                    if (fullscreen) { SetFullscreen(false); return true; }
                    break;
                case Keys.F9:
                    TogglePlaylist(); return true;
                case Keys.Space:
                    if (!inList) { TogglePlay(); return true; }
                    break;
                case Keys.S:
                    StopPlayback(); return true;
                case Keys.M:
                    ToggleMute(); return true;
                case Keys.Left:
                    if (!inList) { Skip(-10); return true; }
                    break;
                case Keys.Right:
                    if (!inList) { Skip(10); return true; }
                    break;
                case Keys.Up:
                    if (!inList) { vol.Value = Math.Min(100, vol.Value + 5); muted = false; ApplyVolume(); return true; }
                    break;
                case Keys.Down:
                    if (!inList) { vol.Value = Math.Max(0, vol.Value - 5); ApplyVolume(); return true; }
                    break;
                case Keys.PageUp:
                    Step(-1); return true;
                case Keys.PageDown:
                    Step(1); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null) OpenFiles(files, (ModifierKeys & Keys.Shift) == 0);
        }

        // ------------------------------------------------------------------ fermeture

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            ticker.Stop();
            if (cfg.RememberWindow)
            {
                Rectangle r = fullscreen ? prevBounds
                            : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                cfg.X = r.X; cfg.Y = r.Y; cfg.W = r.Width; cfg.H = r.Height;
            }
            cfg.Save();
            try { if (ocx != null) ocx.Stop(); } catch { }
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ thème sombre du menu

        private sealed class DarkColors : ProfessionalColorTable
        {
            private static readonly Color Bg = Color.FromArgb(36, 36, 42);
            private static readonly Color Sel = Color.FromArgb(60, 60, 72);
            public override Color MenuItemSelected { get { return Sel; } }
            public override Color MenuItemSelectedGradientBegin { get { return Sel; } }
            public override Color MenuItemSelectedGradientEnd { get { return Sel; } }
            public override Color MenuItemPressedGradientBegin { get { return Bg; } }
            public override Color MenuItemPressedGradientMiddle { get { return Bg; } }
            public override Color MenuItemPressedGradientEnd { get { return Bg; } }
            public override Color MenuItemBorder { get { return Sel; } }
            public override Color MenuBorder { get { return Sel; } }
            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ImageMarginGradientBegin { get { return Bg; } }
            public override Color ImageMarginGradientMiddle { get { return Bg; } }
            public override Color ImageMarginGradientEnd { get { return Bg; } }
            public override Color MenuStripGradientBegin { get { return Bg; } }
            public override Color MenuStripGradientEnd { get { return Bg; } }
            public override Color SeparatorDark { get { return Sel; } }
            public override Color SeparatorLight { get { return Sel; } }
        }
    }
}
