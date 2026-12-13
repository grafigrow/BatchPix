using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BatchPix
{
    public class BatchPixMainForm : Form
    {
        private readonly Color BgDark = Color.FromArgb(14, 20, 27);
        private readonly Color PanelDark = Color.FromArgb(22, 31, 44);
        private readonly Color CardDark = Color.FromArgb(29, 41, 58);
        private readonly Color Cyan = Color.FromArgb(0, 229, 255);
        private readonly Color Emerald = Color.FromArgb(16, 185, 129);
        private readonly Color Amber = Color.FromArgb(245, 158, 11);
        private readonly Color Muted = Color.FromArgb(156, 169, 189);

        private float scale = 1.0f;
        private AppSettings settings;
        private string settingsPath;
        private bool isRunningBatch = false;
        private volatile bool isClosing = false;
        private string lastOutputFolder = "";

        private Panel tabBar;
        private Button tabQueue, tabResize, tabWatermark, tabSettings;
        private Panel panelQueue, panelResize, panelWatermark, panelSettings;
        private Label lblStatus, lblHeaderBadge;

        // Tab 1: Queue
        private ListView lvQueue;
        private RadioButton rbSubfolderOut, rbCustomOut;
        private TextBox txtCustomOut;
        private Button btnProcessBatch, btnOpenOut;

        // Tab 2: Resize & Format
        private ComboBox cmbPresets, cmbFormat;
        private RadioButton rbResOrig, rbResFit, rbResPct, rbResCrop;
        private NumericUpDown numWidth, numHeight, numPercent;
        private CheckBox chkNoUpscale, chkAutoOrient, chkStripExif;
        private TrackBar trkQuality;
        private Label lblQualityVal;

        // Tab 3: Watermark & Bulk Rename
        private CheckBox chkTextWm, chkLogoWm;
        private TextBox txtWmText, txtLogoPath, txtRenamePrefix;
        private ComboBox cmbTextPos, cmbLogoPos, cmbRenamePattern;
        private NumericUpDown numTextOpacity, numTextScale, numLogoOpacity, numLogoWidth, numStartNum;

        // Tab 4: Settings & Pro
        private CheckBox chkMultiCore, chkWhiteBg;
        private TextBox txtProKey;

        private int S(int px) { return (int)Math.Round(px * scale); }

        public BatchPixMainForm(string settingsPathOverride)
        {
            settingsPath = settingsPathOverride;
            settings = SettingsStore.Load(settingsPathOverride);

            IntPtr unused = Handle;
            NativeMethods.ApplyDarkTitleBar(Handle);
            scale = Math.Max(1.0f, NativeMethods.GetWindowDpiScale(Handle));

            Text = ProLicense.IsStoreEdition
                ? "BatchPix: Bulk Image Resizer & Compressor by GrafiGrow"
                : (settings.HasProAccess ? "BatchPix Pro: Bulk Image Resizer, WebP & Watermarker" : "BatchPix: Bulk Image Resizer & Compressor (Free + Pro)");
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(S(980), S(690));
            MinimumSize = new Size(S(850), S(590));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgDark;
            ForeColor = Color.FromArgb(238, 240, 246);
            Icon = LoadAppIcon();
            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += OnFilesDropped;

            BuildShell();
            SwitchTab(0);
            UpdateBadgeState();
        }

        private Icon LoadAppIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); }
            catch { return SystemIcons.Application; }
        }

        private Label MakeLbl(string text, Color fg, int x, int y, bool bold = false)
        {
            return new Label
            {
                Text = text,
                ForeColor = fg,
                AutoSize = true,
                UseMnemonic = false,
                Font = new Font("Segoe UI", bold ? 10.5f : 9.5f, bold ? FontStyle.Bold : FontStyle.Regular),
                Location = new Point(x, y)
            };
        }

        private Button MakeBtn(string text, Color bg, Color fg, int w, int h)
        {
            Button b = new Button
            {
                Text = text,
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                UseMnemonic = false,
                Size = new Size(w, h),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private Button MakeTabBtn(string text, int x, bool active)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                UseMnemonic = false,
                Location = new Point(x, S(4)),
                Size = new Size(S(184), S(38)),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            StyleTab(b, active);
            return b;
        }

        private void BuildShell()
        {
            Panel header = new Panel { Dock = DockStyle.Top, Height = S(72), BackColor = PanelDark };
            Controls.Add(header);

            Label lblTitle = new Label
            {
                Text = "BatchPix Studio",
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(S(20), S(10))
            };
            header.Controls.Add(lblTitle);

            Label lblTag = new Label
            {
                Text = "100% offline bulk image resizer, WebP/JPEG/PNG compressor, watermarker & EXIF privacy stripper.",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Cyan,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(S(20), S(40))
            };
            header.Controls.Add(lblTag);

            lblHeaderBadge = new Label
            {
                Text = "OFFLINE ENGINE READY",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Emerald,
                AutoSize = true,
                UseMnemonic = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(S(780), S(16))
            };
            header.Controls.Add(lblHeaderBadge);

            tabBar = new Panel { Dock = DockStyle.Top, Height = S(44), BackColor = BgDark };
            Controls.Add(tabBar);

            tabQueue = MakeTabBtn("1. Batch Queue", S(20), true);
            tabResize = MakeTabBtn("2. Resize & Format", S(212), false);
            tabWatermark = MakeTabBtn("3. Watermark & Rename", S(404), false);
            tabSettings = MakeTabBtn(ProLicense.IsStoreEdition ? "4. Settings" : "4. Settings & Pro", S(596), false);

            tabQueue.Click += (s, e) => SwitchTab(0);
            tabResize.Click += (s, e) => SwitchTab(1);
            tabWatermark.Click += (s, e) => SwitchTab(2);
            tabSettings.Click += (s, e) => SwitchTab(3);
            tabBar.Controls.AddRange(new Control[] { tabQueue, tabResize, tabWatermark, tabSettings });

            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = S(44), BackColor = PanelDark };
            Controls.Add(footer);

            lblStatus = new Label
            {
                Text = "Ready — drag & drop photos or folders anywhere to start.",
                ForeColor = Emerald,
                Font = new Font("Segoe UI", 9f),
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(S(20), S(13))
            };
            footer.Controls.Add(lblStatus);

            Panel host = new Panel { Dock = DockStyle.Fill, BackColor = BgDark, Padding = new Padding(S(20), S(8), S(20), S(12)) };
            Controls.Add(host);
            header.SendToBack();
            tabBar.BringToFront();
            host.BringToFront();

            panelQueue = new Panel { Dock = DockStyle.Fill, BackColor = BgDark };
            panelResize = new Panel { Dock = DockStyle.Fill, BackColor = BgDark, AutoScroll = true };
            panelWatermark = new Panel { Dock = DockStyle.Fill, BackColor = BgDark, AutoScroll = true };
            panelSettings = new Panel { Dock = DockStyle.Fill, BackColor = BgDark, AutoScroll = true };
            host.Controls.AddRange(new Control[] { panelQueue, panelResize, panelWatermark, panelSettings });

            BuildQueueTab();
            BuildResizeTab();
            BuildWatermarkTab();
            BuildSettingsTab();
        }

        private void BuildQueueTab()
        {
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = S(92), BackColor = PanelDark };
            panelQueue.Controls.Add(topBar);

            Button bAddFiles = MakeBtn("+ Add Images...", Color.FromArgb(0, 148, 204), Color.White, S(142), S(32));
            bAddFiles.Location = new Point(S(16), S(12));
            bAddFiles.Click += (s, e) => PickImagesDialog();

            Button bAddFolder = MakeBtn("+ Add Folder...", Color.FromArgb(46, 62, 86), Color.White, S(138), S(32));
            bAddFolder.Location = new Point(S(168), S(12));
            bAddFolder.Click += (s, e) => PickFolderDialog();

            Button bRemove = MakeBtn("Remove Selected", CardDark, Color.White, S(140), S(32));
            bRemove.Location = new Point(S(316), S(12));
            bRemove.Click += (s, e) =>
            {
                foreach (ListViewItem it in new List<ListViewItem>(System.Linq.Enumerable.Cast<ListViewItem>(lvQueue.SelectedItems)))
                    lvQueue.Items.Remove(it);
                RenumberQueue();
            };

            Button bClear = MakeBtn("Clear All", CardDark, Muted, S(96), S(32));
            bClear.Location = new Point(S(466), S(12));
            bClear.Click += (s, e) => { lvQueue.Items.Clear(); lblStatus.Text = "Cleared queue."; };

            Label lOut = MakeLbl("Save Output To:", Muted, S(16), S(56));
            rbSubfolderOut = new RadioButton { Text = "'BatchPix_Out' subfolder (protects originals)", Checked = true, ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(134), S(54)) };
            rbCustomOut = new RadioButton { Text = "Custom:", ForeColor = Muted, AutoSize = true, UseMnemonic = false, Location = new Point(S(426), S(54)) };
            txtCustomOut = new TextBox { BackColor = CardDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Location = new Point(S(504), S(53)), Width = S(278), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Button bBrowseOut = MakeBtn("Folder...", Color.FromArgb(46, 62, 86), Color.White, S(112), S(26));
            bBrowseOut.Location = new Point(S(792), S(51));
            bBrowseOut.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bBrowseOut.Click += (s, e) =>
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        txtCustomOut.Text = d.SelectedPath;
                        rbCustomOut.Checked = true;
                    }
                }
            };

            topBar.Controls.AddRange(new Control[] { bAddFiles, bAddFolder, bRemove, bClear, lOut, rbSubfolderOut, rbCustomOut, txtCustomOut, bBrowseOut });

            Panel botBar = new Panel { Dock = DockStyle.Bottom, Height = S(52), BackColor = BgDark };
            panelQueue.Controls.Add(botBar);

            btnProcessBatch = MakeBtn("Process Batch Images", Emerald, Color.White, S(230), S(40));
            btnProcessBatch.Location = new Point(0, S(8));
            btnProcessBatch.Click += (s, e) => RunBatchAsync();

            btnOpenOut = MakeBtn("Open Output Folder", CardDark, Color.White, S(175), S(40));
            btnOpenOut.Location = new Point(S(244), S(8));
            btnOpenOut.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(lastOutputFolder) && Directory.Exists(lastOutputFolder))
                {
                    try { Process.Start("explorer.exe", "\"" + lastOutputFolder + "\""); } catch { }
                }
            };

            botBar.Controls.AddRange(new Control[] { btnProcessBatch, btnOpenOut });

            lvQueue = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = PanelDark,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            lvQueue.Columns.Add("#", S(44));
            lvQueue.Columns.Add("Image File", S(280));
            lvQueue.Columns.Add("Original Size", S(110));
            lvQueue.Columns.Add("Dimensions", S(125));
            lvQueue.Columns.Add("Output & Savings", S(185));
            lvQueue.Columns.Add("Status", S(160));
            try
            {
                PropertyInfo dbProp = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (dbProp != null) dbProp.SetValue(lvQueue, true, null);
            }
            catch { }
            panelQueue.Controls.Add(lvQueue);
            lvQueue.BringToFront();
        }

        private void BuildResizeTab()
        {
            Panel card = new Panel { Dock = DockStyle.Top, Height = S(440), BackColor = PanelDark };
            panelResize.Controls.Add(card);

            card.Controls.Add(MakeLbl("1-Click Size Preset (Social, Storefront & Stock):", Cyan, S(20), S(18), true));
            cmbPresets = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = CardDark, ForeColor = Color.White, Width = S(380), Location = new Point(S(20), S(48)) };
            cmbPresets.Items.AddRange(new object[] {
                "Original Dimensions (Compress / Convert Only)",
                "Web & Blog Max Fit (1600 × 1600)",
                "Shopify / Amazon Product Square (2000 × 2000)",
                "Instagram Post Square (1080 × 1080)",
                "YouTube / Video Thumbnail (1280 × 720)",
                "Full HD Wallpaper / Display (1920 × 1080)",
                "4K Ultra HD Fit (3840 × 2160)",
                "50% Half-Scale Quick Shrink"
            });
            cmbPresets.SelectedIndex = 0;
            cmbPresets.SelectedIndexChanged += OnPresetSelected;
            card.Controls.Add(cmbPresets);

            card.Controls.Add(MakeLbl("Resize Mode:", Cyan, S(20), S(94), true));
            rbResOrig = new RadioButton { Text = "Keep Original Size", Checked = true, ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(20), S(124)) };
            rbResFit = new RadioButton { Text = "Fit Within Max W × H (preserve aspect)", ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(185), S(124)) };
            rbResPct = new RadioButton { Text = "Scale by Percentage (%)", ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(475), S(124)) };
            rbResCrop = new RadioButton { Text = "Exact W × H (center crop)", ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(675), S(124)) };
            card.Controls.AddRange(new Control[] { rbResOrig, rbResFit, rbResPct, rbResCrop });

            card.Controls.Add(MakeLbl("Width (px):", Muted, S(20), S(164)));
            numWidth = new NumericUpDown { Minimum = 16, Maximum = 16384, Value = 1920, BackColor = CardDark, ForeColor = Color.White, Width = S(96), Location = new Point(S(105), S(161)) };
            card.Controls.Add(MakeLbl("Height (px):", Muted, S(220), S(164)));
            numHeight = new NumericUpDown { Minimum = 16, Maximum = 16384, Value = 1080, BackColor = CardDark, ForeColor = Color.White, Width = S(96), Location = new Point(S(310), S(161)) };
            card.Controls.Add(MakeLbl("Scale (%):", Muted, S(430), S(164)));
            numPercent = new NumericUpDown { Minimum = 5, Maximum = 400, Value = 50, BackColor = CardDark, ForeColor = Color.White, Width = S(80), Location = new Point(S(506), S(161)) };
            chkNoUpscale = new CheckBox { Text = "Never enlarge smaller images", Checked = true, ForeColor = Muted, AutoSize = true, UseMnemonic = false, Location = new Point(S(610), S(163)) };
            card.Controls.AddRange(new Control[] { numWidth, numHeight, numPercent, chkNoUpscale });

            card.Controls.Add(MakeLbl("Output Format & Compression:", Cyan, S(20), S(216), true));
            card.Controls.Add(MakeLbl("Target Format:", Muted, S(20), S(252)));
            cmbFormat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = CardDark, ForeColor = Color.White, Width = S(260), Location = new Point(S(130), S(248)) };
            cmbFormat.Items.AddRange(new object[] {
                "WebP - Modern Web & Storefront (Smallest)",
                "JPEG - Universal Photo Standard (.jpg)",
                "PNG - Lossless & Transparency (.png)",
                "Keep Original Format",
                "BMP - Uncompressed Bitmap (.bmp)"
            });
            cmbFormat.SelectedIndex = 0;
            card.Controls.Add(cmbFormat);

            card.Controls.Add(MakeLbl("Compression Quality:", Muted, S(20), S(298)));
            trkQuality = new TrackBar { Minimum = 10, Maximum = 100, Value = settings.DefaultQuality, TickFrequency = 10, Width = S(300), Location = new Point(S(168), S(290)) };
            lblQualityVal = MakeLbl(settings.DefaultQuality + "% (Visually Lossless · High Savings)", Emerald, S(480), S(298), true);
            trkQuality.Scroll += (s, e) =>
            {
                int q = trkQuality.Value;
                string tag = q >= 90 ? "Maximum Detail" : (q >= 75 ? "Visually Lossless · High Savings" : "Aggressive Size Reduction");
                lblQualityVal.Text = q + "% (" + tag + ")";
            };
            card.Controls.AddRange(new Control[] { trkQuality, lblQualityVal });

            card.Controls.Add(MakeLbl("Privacy & EXIF Camera Metadata:", Cyan, S(20), S(352), true));
            chkAutoOrient = new CheckBox { Text = "Auto-rotate portrait smartphone photos upright before saving", Checked = settings.AutoOrient, ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(20), S(386)) };
            chkStripExif = new CheckBox { Text = "Strip EXIF GPS location, serial number & camera metadata (Privacy Safe)", Checked = settings.StripMetadata, ForeColor = Emerald, AutoSize = true, UseMnemonic = false, Location = new Point(S(460), S(386)) };
            card.Controls.AddRange(new Control[] { chkAutoOrient, chkStripExif });
        }

        private void BuildWatermarkTab()
        {
            Panel cardWm = new Panel { Dock = DockStyle.Top, Height = S(275), BackColor = PanelDark };
            panelWatermark.Controls.Add(cardWm);

            cardWm.Controls.Add(MakeLbl("Brand & Copyright Watermark Protection:", Cyan, S(20), S(16), true));

            chkTextWm = new CheckBox { Text = "Add Text Watermark:", ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(20), S(52)) };
            txtWmText = new TextBox { Text = "© YourBrand", BackColor = CardDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Width = S(240), Location = new Point(S(188), S(50)) };
            cardWm.Controls.Add(MakeLbl("Placement:", Muted, S(444), S(53)));
            cmbTextPos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = CardDark, ForeColor = Color.White, Width = S(210), Location = new Point(S(526), S(49)) };
            cmbTextPos.Items.AddRange(new object[] { "Bottom-Right", "Bottom-Left", "Top-Right", "Top-Left", "Center", "Diagonal Tiled Grid (Stock)" });
            cmbTextPos.SelectedIndex = 0;

            cardWm.Controls.Add(MakeLbl("Text Opacity (%):", Muted, S(44), S(92)));
            numTextOpacity = new NumericUpDown { Minimum = 10, Maximum = 100, Value = 65, BackColor = CardDark, ForeColor = Color.White, Width = S(70), Location = new Point(S(188), S(89)) };
            cardWm.Controls.Add(MakeLbl("Font Size (% of image):", Muted, S(284), S(92)));
            numTextScale = new NumericUpDown { Minimum = 1, Maximum = 20, Value = 3, BackColor = CardDark, ForeColor = Color.White, Width = S(70), Location = new Point(S(444), S(89)) };

            chkLogoWm = new CheckBox { Text = "Add PNG Logo Overlay:", ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(20), S(148)) };
            txtLogoPath = new TextBox { BackColor = CardDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Width = S(410), Location = new Point(S(198), S(146)) };
            Button bPickLogo = MakeBtn("Browse PNG...", Color.FromArgb(46, 62, 86), Color.White, S(130), S(28));
            bPickLogo.Location = new Point(S(618), S(144));
            bPickLogo.Click += (s, e) =>
            {
                using (OpenFileDialog d = new OpenFileDialog { Filter = "PNG Logo (*.png)|*.png|Images (*.png;*.webp;*.jpg)|*.png;*.webp;*.jpg" })
                {
                    if (d.ShowDialog(this) == DialogResult.OK) { txtLogoPath.Text = d.FileName; chkLogoWm.Checked = true; }
                }
            };

            cardWm.Controls.Add(MakeLbl("Logo Placement:", Muted, S(44), S(190)));
            cmbLogoPos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = CardDark, ForeColor = Color.White, Width = S(180), Location = new Point(S(198), S(186)) };
            cmbLogoPos.Items.AddRange(new object[] { "Bottom-Right", "Bottom-Left", "Top-Right", "Top-Left", "Center", "Diagonal Tiled Grid" });
            cmbLogoPos.SelectedIndex = 0;

            cardWm.Controls.Add(MakeLbl("Opacity (%):", Muted, S(396), S(190)));
            numLogoOpacity = new NumericUpDown { Minimum = 10, Maximum = 100, Value = 75, BackColor = CardDark, ForeColor = Color.White, Width = S(68), Location = new Point(S(486), S(187)) };
            cardWm.Controls.Add(MakeLbl("Width (%):", Muted, S(572), S(190)));
            numLogoWidth = new NumericUpDown { Minimum = 4, Maximum = 50, Value = 16, BackColor = CardDark, ForeColor = Color.White, Width = S(68), Location = new Point(S(654), S(187)) };

            cardWm.Controls.AddRange(new Control[] { chkTextWm, txtWmText, cmbTextPos, numTextOpacity, numTextScale, chkLogoWm, txtLogoPath, bPickLogo, cmbLogoPos, numLogoOpacity, numLogoWidth });

            Panel cardRen = new Panel { Dock = DockStyle.Top, Height = S(165), BackColor = PanelDark };
            panelWatermark.Controls.Add(cardRen);
            cardRen.BringToFront();

            cardRen.Controls.Add(MakeLbl("Smart Bulk File Renaming:", Cyan, S(20), S(20), true));
            cardRen.Controls.Add(MakeLbl("Pattern:", Muted, S(20), S(58)));
            cmbRenamePattern = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = CardDark, ForeColor = Color.White, Width = S(280), Location = new Point(S(92), S(54)) };
            cmbRenamePattern.Items.AddRange(new object[] {
                "{name}",
                "{name}_{width}x{height}",
                "{prefix}_{num}",
                "{date}_{name}",
                "{name}_web"
            });
            cmbRenamePattern.SelectedIndex = 0;

            cardRen.Controls.Add(MakeLbl("Prefix:", Muted, S(396), S(58)));
            txtRenamePrefix = new TextBox { Text = "Product", BackColor = CardDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Width = S(140), Location = new Point(S(450), S(55)) };
            cardRen.Controls.Add(MakeLbl("Start #:", Muted, S(612), S(58)));
            numStartNum = new NumericUpDown { Minimum = 1, Maximum = 99999, Value = 1, BackColor = CardDark, ForeColor = Color.White, Width = S(80), Location = new Point(S(676), S(55)) };
            cardRen.Controls.Add(MakeLbl("Tokens: {name} original filename · {prefix} custom prefix · {num} 001..999 · {width}x{height} output dimensions · {date} YYYYMMDD", Muted, S(20), S(104)));
            cardRen.Controls.AddRange(new Control[] { cmbRenamePattern, txtRenamePrefix, numStartNum });
        }

        private void BuildSettingsTab()
        {
            Panel card = new Panel { Dock = DockStyle.Top, Height = S(360), BackColor = PanelDark };
            panelSettings.Controls.Add(card);

            card.Controls.Add(MakeLbl("Performance & Transparency Defaults:", Cyan, S(20), S(18), true));
            chkMultiCore = new CheckBox { Text = "Multi-core parallel processing (uses all CPU threads for large photo batches)", Checked = settings.UseMultiCore, ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(20), S(54)) };
            chkWhiteBg = new CheckBox { Text = "Fill transparent PNG/WebP backgrounds with pure White (#FFFFFF) when saving as JPEG", Checked = settings.WhiteAlphaBackground, ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(S(20), S(86)) };

            Button bSave = MakeBtn("Save Defaults", Color.FromArgb(0, 148, 204), Color.White, S(150), S(34));
            bSave.Location = new Point(S(20), S(124));
            bSave.Click += (s, e) =>
            {
                settings.UseMultiCore = chkMultiCore.Checked;
                settings.WhiteAlphaBackground = chkWhiteBg.Checked;
                settings.DefaultQuality = trkQuality.Value;
                settings.AutoOrient = chkAutoOrient.Checked;
                settings.StripMetadata = chkStripExif.Checked;
                SettingsStore.Save(settings, settingsPath);
                lblStatus.Text = "Saved default preferences locally.";
            };
            card.Controls.AddRange(new Control[] { chkMultiCore, chkWhiteBg, bSave });

            if (!ProLicense.IsStoreEdition)
            {
                card.Controls.Add(MakeLbl("BatchPix Pro Upgrade ($2.99 One-Time Lifetime Key):", Amber, S(20), S(190), true));
                card.Controls.Add(MakeLbl("Free mode processes up to 25 images/batch. Pro unlocks Unlimited Batches (500+), Watermarks, Presets & Bulk Rename.", Muted, S(20), S(220)));
                txtProKey = new TextBox { Text = settings.ProLicenseKey, BackColor = CardDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Width = S(310), Location = new Point(S(20), S(254)) };
                Button bAct = MakeBtn("Activate Pro Key", Emerald, Color.White, S(168), S(32));
                bAct.Location = new Point(S(342), S(251));
                bAct.Click += (s, e) => ActivatePro();

                Button bGet = MakeBtn("Get Pro Key ($2.99 on Gumroad)", Color.FromArgb(236, 72, 153), Color.White, S(230), S(32));
                bGet.Location = new Point(S(522), S(251));
                bGet.Click += (s, e) => { try { Process.Start("https://fizzy45.gumroad.com/l/yfuzph"); } catch { } };
                card.Controls.AddRange(new Control[] { txtProKey, bAct, bGet });
            }
            else
            {
                card.Controls.Add(MakeLbl("Microsoft Store Edition — 100% Offline Processing · Zero Cloud Uploads · Zero Telemetry.", Emerald, S(20), S(196)));
            }
        }

        private void ActivatePro()
        {
#if !STORE_EDITION
            string k = txtProKey.Text.Trim();
            lblStatus.Text = "Verifying BatchPix Pro license key...";
            new Thread(() =>
            {
                string normKey, proof, err;
                bool ok = ProLicense.TryActivateLicense(k, out normKey, out proof, out err);
                if (!isClosing && !IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (isClosing) return;
                            if (ok)
                            {
                                settings.ProLicenseKey = normKey;
                                settings.ProActivationProof = proof;
                                SettingsStore.Save(settings, settingsPath);
                                UpdateBadgeState();
                                lblStatus.Text = "BatchPix Pro activated! All Pro features unlocked offline.";
                                MessageBox.Show(this, "BatchPix Pro activated! Unlimited batch sizes, Watermarks, Social Presets, and Bulk Rename are unlocked.", "BatchPix Pro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            else
                            {
                                lblStatus.Text = "License activation failed.";
                                MessageBox.Show(this, err, "BatchPix Pro", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                    }
                    catch { }
                }
            }) { IsBackground = true }.Start();
#endif
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            isClosing = true;
            base.OnFormClosing(e);
        }

        private void UpdateBadgeState()
        {
            if (ProLicense.IsStoreEdition)
            {
                lblHeaderBadge.Text = "MICROSOFT STORE EDITION";
                lblHeaderBadge.ForeColor = Emerald;
                Text = "BatchPix: Bulk Image Resizer & Compressor by GrafiGrow";
            }
            else
            {
                lblHeaderBadge.Text = settings.HasProAccess ? "PRO UNLOCKED" : "FREE EDITION (25/BATCH)";
                lblHeaderBadge.ForeColor = settings.HasProAccess ? Emerald : Amber;
                Text = settings.HasProAccess
                    ? "BatchPix Pro: Bulk Image Resizer, WebP & Watermarker"
                    : "BatchPix: Bulk Image Resizer & Compressor (Free + Pro)";
            }
        }

        private void OnPresetSelected(object sender, EventArgs e)
        {
            int idx = cmbPresets.SelectedIndex;
            if (idx > 0 && !ProLicense.IsStoreEdition && !settings.HasProAccess)
            {
                MessageBox.Show(this, "1-Click Social & E-Commerce Presets are part of BatchPix Pro ($2.99) — or set custom dimensions manually below!", "BatchPix Pro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                cmbPresets.SelectedIndex = 0;
                return;
            }
            if (idx == 0) rbResOrig.Checked = true;
            else if (idx == 1) { rbResFit.Checked = true; numWidth.Value = 1600; numHeight.Value = 1600; }
            else if (idx == 2) { rbResCrop.Checked = true; numWidth.Value = 2000; numHeight.Value = 2000; }
            else if (idx == 3) { rbResCrop.Checked = true; numWidth.Value = 1080; numHeight.Value = 1080; }
            else if (idx == 4) { rbResCrop.Checked = true; numWidth.Value = 1280; numHeight.Value = 720; }
            else if (idx == 5) { rbResFit.Checked = true; numWidth.Value = 1920; numHeight.Value = 1080; }
            else if (idx == 6) { rbResFit.Checked = true; numWidth.Value = 3840; numHeight.Value = 2160; }
            else if (idx == 7) { rbResPct.Checked = true; numPercent.Value = 50; }
        }

        public void SwitchTab(int idx)
        {
            panelQueue.Visible = (idx == 0);
            panelResize.Visible = (idx == 1);
            panelWatermark.Visible = (idx == 2);
            panelSettings.Visible = (idx == 3);
            StyleTab(tabQueue, idx == 0);
            StyleTab(tabResize, idx == 1);
            StyleTab(tabWatermark, idx == 2);
            StyleTab(tabSettings, idx == 3);
        }

        private void StyleTab(Button b, bool active)
        {
            b.BackColor = active ? PanelDark : BgDark;
            b.ForeColor = active ? Cyan : Color.FromArgb(160, 170, 185);
            b.Font = new Font("Segoe UI", 9.5f, active ? FontStyle.Bold : FontStyle.Regular);
        }

        private static void CollectFolderImages(string dir, List<string> acc)
        {
            try
            {
                if (string.Equals(Path.GetFileName(dir.TrimEnd('\\', '/')), "BatchPix_Out", StringComparison.OrdinalIgnoreCase))
                    return;
                foreach (string f in Directory.GetFiles(dir))
                    if (ImageEngine.IsSupportedImageFile(f)) acc.Add(f);
                foreach (string sub in Directory.GetDirectories(dir))
                    CollectFolderImages(sub, acc);
            }
            catch { }
        }

        private void OnFilesDropped(object sender, DragEventArgs e)
        {
            string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped == null) return;
            List<string> files = new List<string>();
            foreach (string p in dropped)
            {
                if (Directory.Exists(p))
                {
                    CollectFolderImages(p, files);
                }
                else if (ImageEngine.IsSupportedImageFile(p))
                {
                    files.Add(p);
                }
            }
            AddImageFiles(files.ToArray());
            SwitchTab(0);
        }

        private void PickImagesDialog()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Filter = "Images (*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff)|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff",
                Multiselect = true
            })
            {
                if (d.ShowDialog(this) == DialogResult.OK) AddImageFiles(d.FileNames);
            }
        }

        private void PickFolderDialog()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    List<string> hits = new List<string>();
                    foreach (string f in Directory.GetFiles(d.SelectedPath, "*.*", SearchOption.TopDirectoryOnly))
                        if (ImageEngine.IsSupportedImageFile(f)) hits.Add(f);
                    AddImageFiles(hits.ToArray());
                }
            }
        }

        public void AddImageFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ListViewItem it in lvQueue.Items) existing.Add(it.Tag as string ?? "");

            lvQueue.BeginUpdate();
            foreach (string p in paths)
            {
                if (!File.Exists(p) || existing.Contains(p)) continue;
                existing.Add(p);
                FileInfo fi = new FileInfo(p);
                string dim = ImageEngine.GetImageDimensionsFast(p);

                ListViewItem item = new ListViewItem((lvQueue.Items.Count + 1).ToString());
                item.SubItems.Add(fi.Name);
                item.SubItems.Add(ImageEngine.FormatBytes(fi.Length));
                item.SubItems.Add(dim);
                item.SubItems.Add("-");
                item.SubItems.Add("Queued");
                item.Tag = fi.FullName;
                lvQueue.Items.Add(item);
            }
            lvQueue.EndUpdate();
            lblStatus.Text = string.Format("Queued {0} image(s) ready to process.", lvQueue.Items.Count);
        }

        private void RenumberQueue()
        {
            for (int i = 0; i < lvQueue.Items.Count; i++) lvQueue.Items[i].Text = (i + 1).ToString();
        }

        private BatchJobOptions CollectJobOptions()
        {
            BatchJobOptions o = new BatchJobOptions();
            o.Resize = rbResFit.Checked ? ResizeMode.FitMax : (rbResPct.Checked ? ResizeMode.Percentage : (rbResCrop.Checked ? ResizeMode.ExactCrop : ResizeMode.Original));
            o.TargetWidth = (int)numWidth.Value;
            o.TargetHeight = (int)numHeight.Value;
            o.ScalePercent = (int)numPercent.Value;
            o.PreventUpscale = chkNoUpscale.Checked;

            int fIdx = cmbFormat.SelectedIndex;
            o.Format = fIdx == 0 ? OutputFormat.WebP : (fIdx == 1 ? OutputFormat.Jpeg : (fIdx == 2 ? OutputFormat.Png : (fIdx == 3 ? OutputFormat.KeepOriginal : OutputFormat.Bmp)));
            o.Quality = trkQuality.Value;
            o.AutoOrient = chkAutoOrient.Checked;
            o.StripExifMetadata = chkStripExif.Checked;
            o.JpegFlattenBg = chkWhiteBg.Checked ? Color.White : Color.FromArgb(14, 20, 27);

            o.EnableTextWatermark = chkTextWm.Checked;
            o.WatermarkText = txtWmText.Text;
            o.TextPos = (WatermarkPos)Math.Max(0, cmbTextPos.SelectedIndex);
            o.TextOpacityPercent = (int)numTextOpacity.Value;
            o.TextScalePercent = (float)numTextScale.Value;

            o.EnableLogoWatermark = chkLogoWm.Checked;
            o.LogoPath = txtLogoPath.Text.Trim();
            o.LogoPos = (WatermarkPos)Math.Max(0, cmbLogoPos.SelectedIndex);
            o.LogoOpacityPercent = (int)numLogoOpacity.Value;
            o.LogoWidthPercent = (int)numLogoWidth.Value;

            o.RenamePattern = cmbRenamePattern.SelectedItem != null ? cmbRenamePattern.SelectedItem.ToString() : "{name}";
            o.RenamePrefix = txtRenamePrefix.Text.Trim();
            o.StartNumber = (int)numStartNum.Value;
            o.OutputFolder = rbCustomOut.Checked ? txtCustomOut.Text.Trim() : "";
            return o;
        }

        private void RunBatchAsync()
        {
            if (isRunningBatch) return;
            if (lvQueue.Items.Count == 0) { PickImagesDialog(); return; }

            bool pro = ProLicense.IsStoreEdition || settings.HasProAccess;
            if (!pro && lvQueue.Items.Count > ProLicense.FreeBatchLimit)
            {
                SwitchTab(3);
                MessageBox.Show(this, string.Format("Free mode supports up to {0} images per batch ({1} queued). Remove extras or unlock Unlimited Batches with BatchPix Pro ($2.99)!", ProLicense.FreeBatchLimit, lvQueue.Items.Count), "BatchPix Pro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            BatchJobOptions opts = CollectJobOptions();
            if (rbCustomOut.Checked && string.IsNullOrEmpty(opts.OutputFolder))
            {
                MessageBox.Show(this, "Please select a custom output folder or switch back to 'BatchPix_Out' subfolder.", "BatchPix", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (opts.EnableLogoWatermark && (string.IsNullOrEmpty(opts.LogoPath) || !File.Exists(opts.LogoPath)))
            {
                SwitchTab(2);
                MessageBox.Show(this, "PNG Logo Watermark is enabled, but the logo file was not found. Please browse to a valid PNG file.", "BatchPix", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!pro && (opts.EnableTextWatermark || opts.EnableLogoWatermark || opts.RenamePattern != "{name}"))
            {
                SwitchTab(3);
                MessageBox.Show(this, "Watermarking & Bulk Rename patterns are BatchPix Pro ($2.99) features!", "BatchPix Pro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<string> inputs = new List<string>();
            for (int i = 0; i < lvQueue.Items.Count; i++)
            {
                inputs.Add(lvQueue.Items[i].Tag as string);
                lvQueue.Items[i].SubItems[5].Text = "Processing...";
            }
            List<string> preResolvedOutputs = ImageEngine.ResolveBatchOutputPaths(inputs, opts);

            isRunningBatch = true;
            btnProcessBatch.Enabled = false;
            lblStatus.Text = "Processing " + inputs.Count + " image(s) offline...";
            bool multiCore = chkMultiCore.Checked;

            new Thread(() =>
            {
                long totalOrig = 0;
                long totalOut = 0;
                int okCount = 0;
                object statLock = new object();

                Action<int> workItem = idx =>
                {
                    if (isClosing) return;
                    Bitmap logo = null;
                    try
                    {
                        if (opts.EnableLogoWatermark && File.Exists(opts.LogoPath))
                        {
                            logo = ImageEngine.LoadBitmapAny(opts.LogoPath, false);
                        }
                        ImageProcessResult r = ImageEngine.ProcessSingleImage(inputs[idx], idx, opts, logo, preResolvedOutputs[idx]);
                        double pctSaved = r.OriginalBytes > 0 ? (1.0 - ((double)r.OutputBytes / r.OriginalBytes)) * 100.0 : 0.0;
                        string savText = pctSaved >= 0
                            ? string.Format("{0} (-{1:0}%)", ImageEngine.FormatBytes(r.OutputBytes), pctSaved)
                            : string.Format("{0} (+{1:0}%)", ImageEngine.FormatBytes(r.OutputBytes), -pctSaved);

                        lock (statLock)
                        {
                            totalOrig += r.OriginalBytes;
                            totalOut += r.OutputBytes;
                            okCount++;
                            lastOutputFolder = Path.GetDirectoryName(r.OutputPath);
                        }

                        if (!isClosing && !IsDisposed && IsHandleCreated)
                        {
                            try
                            {
                                BeginInvoke((Action)(() =>
                                {
                                    if (!isClosing && idx < lvQueue.Items.Count)
                                    {
                                        lvQueue.Items[idx].SubItems[3].Text = r.OutW + " × " + r.OutH;
                                        lvQueue.Items[idx].SubItems[4].Text = savText;
                                        lvQueue.Items[idx].SubItems[5].Text = "Done (" + Path.GetExtension(r.OutputPath).ToUpperInvariant().TrimStart('.') + ")";
                                    }
                                }));
                            }
                            catch { }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!isClosing && !IsDisposed && IsHandleCreated)
                        {
                            try
                            {
                                BeginInvoke((Action)(() =>
                                {
                                    if (!isClosing && idx < lvQueue.Items.Count)
                                        lvQueue.Items[idx].SubItems[5].Text = "Err: " + ex.Message;
                                }));
                            }
                            catch { }
                        }
                    }
                    finally
                    {
                        if (logo != null) logo.Dispose();
                    }
                };

                if (multiCore && inputs.Count > 1)
                {
                    Parallel.For(0, inputs.Count, workItem);
                }
                else
                {
                    for (int i = 0; i < inputs.Count; i++) workItem(i);
                }

                if (!isClosing && !IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (isClosing) return;
                            isRunningBatch = false;
                            btnProcessBatch.Enabled = true;
                            long saved = Math.Max(0L, totalOrig - totalOut);
                            double pct = totalOrig > 0 ? (saved * 100.0 / totalOrig) : 0.0;
                            lblStatus.Text = string.Format("Completed {0}/{1} images · Total saved: {2} ({3:0.0}% reduction)!", okCount, inputs.Count, ImageEngine.FormatBytes(saved), pct);
                        }));
                    }
                    catch { }
                }
            }) { IsBackground = true }.Start();
        }

        public void LoadShowcaseSnapshot(int stage)
        {
            SwitchTab(stage);
            if (stage == 0)
            {
                lvQueue.Items.Clear();
                string[][] rows = new string[][] {
                    new[] { "1", "Sneaker_Studio_Hero_01.jpg", "4.82 MB", "2000 × 2000", "312.4 KB (-94%)", "Done (WEBP)" },
                    new[] { "2", "Sneaker_Side_Profile_02.jpg", "4.45 MB", "2000 × 2000", "284.1 KB (-94%)", "Done (WEBP)" },
                    new[] { "3", "Leather_Detail_Macro_03.png", "8.16 MB", "2000 × 2000", "410.8 KB (-95%)", "Done (WEBP)" },
                    new[] { "4", "Packaging_Flatlay_04.jpg", "3.90 MB", "2000 × 2000", "248.6 KB (-94%)", "Done (WEBP)" },
                    new[] { "5", "Lifestyle_Model_Outdoor_05.jpg", "5.34 MB", "2000 × 2000", "356.2 KB (-93%)", "Done (WEBP)" }
                };
                foreach (string[] r in rows) lvQueue.Items.Add(new ListViewItem(r));
                lblStatus.Text = "Completed 5/5 images · Total saved: 25.10 MB (94.0% reduction) — EXIF GPS stripped!";
            }
            else if (stage == 1)
            {
                rbResCrop.Checked = true;
                numWidth.Value = 2000;
                numHeight.Value = 2000;
                cmbFormat.SelectedIndex = 0;
                trkQuality.Value = 82;
                lblStatus.Text = "Shopify / Amazon 2000×2000 WebP preset active · EXIF GPS stripper enabled.";
            }
            else if (stage == 2)
            {
                chkTextWm.Checked = true;
                txtWmText.Text = "© GrafiGrow Studio";
                cmbTextPos.SelectedIndex = 5;
                cmbRenamePattern.SelectedIndex = 1;
                lblStatus.Text = "Diagonal Stock Watermark + Smart Dimension Rename ({name}_{width}x{height}) configured.";
            }
            else if (stage == 3)
            {
                lblStatus.Text = "Multi-core parallel batch engine ready — 100% offline processing.";
            }
        }
    }
}
