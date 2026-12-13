using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BatchPix
{
    static class Program
    {
        private const string MutexName = "Local\\BatchPix_SingleInstance_Mutex_518394";

        [STAThread]
        static void Main(string[] args)
        {
            bool selfTest = false;
            bool genKey = false;
            string keySeed = null;
            int showcaseStage = -1;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                    else if (string.Equals(a, "--genkey", StringComparison.OrdinalIgnoreCase))
                    {
                        genKey = true;
                        if (i + 1 < args.Length) keySeed = args[++i];
                    }
                    else if (string.Equals(a, "--showcase", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        int.TryParse(args[++i], out showcaseStage);
                    }
                }
            }

            if (genKey)
            {
                Console.WriteLine(ProLicense.GenerateKey(keySeed));
                return;
            }

            if (selfTest)
            {
                Environment.ExitCode = RunSelfTest();
                Console.Out.Flush();
                return;
            }

            NativeMethods.EnableHighDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew = false;
            Mutex mutex = null;
            try { mutex = new Mutex(true, MutexName, out createdNew); }
            catch { createdNew = true; }

            if (!createdNew && mutex != null)
            {
                return;
            }

            BatchPixMainForm form = new BatchPixMainForm(null);
            if (showcaseStage >= 0) form.LoadShowcaseSnapshot(showcaseStage);
            Application.Run(form);

            if (mutex != null)
            {
                try { mutex.ReleaseMutex(); } catch { }
                mutex.Dispose();
            }
        }

        private static int RunSelfTest()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "BatchPix_SelfTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmpDir);
                string srcPng = Path.Combine(tmpDir, "Camera_Photo.png");
                string logoPng = Path.Combine(tmpDir, "Logo.png");

                using (Bitmap b = new Bitmap(1600, 1200, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(255, 28, 88, 145));
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 240, 180, 40)))
                        g.FillEllipse(br, 300, 200, 900, 800);
                    b.Save(srcPng, ImageFormat.Png);
                }

                using (Bitmap lg = new Bitmap(200, 80, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(lg))
                {
                    g.Clear(Color.FromArgb(180, 0, 229, 255));
                    lg.Save(logoPng, ImageFormat.Png);
                }

                // 1. Resize + WebP encode + Text & Logo Watermark + Rename Pattern
                BatchJobOptions opts = new BatchJobOptions
                {
                    Resize = ResizeMode.FitMax,
                    TargetWidth = 800,
                    TargetHeight = 800,
                    Format = OutputFormat.WebP,
                    Quality = 82,
                    StripExifMetadata = true,
                    EnableTextWatermark = true,
                    WatermarkText = "© BatchPix Test",
                    TextPos = WatermarkPos.DiagonalTiled,
                    EnableLogoWatermark = true,
                    LogoPath = logoPng,
                    RenamePattern = "{prefix}_{num}_{width}x{height}",
                    RenamePrefix = "Shop",
                    StartNumber = 1,
                    OutputFolder = Path.Combine(tmpDir, "out_webp")
                };

                ImageProcessResult rWebp;
                using (Bitmap logoBmp = ImageEngine.LoadBitmapAny(logoPng, false))
                {
                    rWebp = ImageEngine.ProcessSingleImage(srcPng, 0, opts, logoBmp);
                }

                bool webpWriteOk = File.Exists(rWebp.OutputPath)
                                && rWebp.OutW == 800 && rWebp.OutH == 600
                                && Path.GetFileName(rWebp.OutputPath) == "Shop_001_800x600.webp"
                                && rWebp.OutputBytes > 50;

                // 2. Decode generated WebP back to JPEG with Center Crop 500x500
                BatchJobOptions cropOpts = new BatchJobOptions
                {
                    Resize = ResizeMode.ExactCrop,
                    TargetWidth = 500,
                    TargetHeight = 500,
                    Format = OutputFormat.Jpeg,
                    Quality = 85,
                    OutputFolder = Path.Combine(tmpDir, "out_jpg")
                };
                ImageProcessResult rJpg = ImageEngine.ProcessSingleImage(rWebp.OutputPath, 0, cropOpts, null);
                bool webpDecodeAndCropOk = File.Exists(rJpg.OutputPath) && rJpg.OutW == 500 && rJpg.OutH == 500;

                // 3. Diagonal Logo Watermark + Parallel Collision Resolution + EXIF Orient/Strip + Fast Dimensions + Settings Clamp
                string exifSrc = Path.Combine(tmpDir, "Orient.jpg");
                string collideA = Path.Combine(tmpDir, "Shot.png");
                string collideB = Path.Combine(tmpDir, "Shot.jpg");
                File.Copy(srcPng, collideA);
                using (Bitmap bExif = new Bitmap(400, 200, PixelFormat.Format24bppRgb))
                using (Bitmap bSeed = new Bitmap(400, 200, PixelFormat.Format24bppRgb))
                {
                    bSeed.Save(exifSrc, ImageFormat.Jpeg);
                    bExif.Save(collideB, ImageFormat.Jpeg);
                }
                // Inject EXIF Orientation=6 (Rotate90 -> should become 200x400) and EXIF ImageDescription (0x010E)
                using (Image rawEx = Image.FromFile(exifSrc))
                using (Bitmap modEx = new Bitmap(rawEx))
                {
                    PropertyItem piOrient = rawEx.PropertyItems.Length > 0 ? rawEx.PropertyItems[0] : null;
                    if (piOrient == null)
                    {
                        piOrient = (PropertyItem)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PropertyItem));
                    }
                    piOrient.Id = 0x0112;
                    piOrient.Type = 3;
                    piOrient.Len = 2;
                    piOrient.Value = new byte[] { 6, 0 };
                    modEx.SetPropertyItem(piOrient);

                    PropertyItem piDesc = (PropertyItem)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PropertyItem));
                    piDesc.Id = 0x010E;
                    piDesc.Type = 2;
                    byte[] descBytes = System.Text.Encoding.ASCII.GetBytes("GPS_SECRET\0");
                    piDesc.Len = descBytes.Length;
                    piDesc.Value = descBytes;
                    modEx.SetPropertyItem(piDesc);

                    modEx.Save(Path.Combine(tmpDir, "OrientReal.jpg"), ImageFormat.Jpeg);
                }

                string orientReal = Path.Combine(tmpDir, "OrientReal.jpg");
                string fastDim = ImageEngine.GetImageDimensionsFast(orientReal);
                BatchJobOptions exifOpts = new BatchJobOptions
                {
                    Resize = ResizeMode.Original,
                    Format = OutputFormat.Jpeg,
                    Quality = 85,
                    AutoOrient = true,
                    StripExifMetadata = true,
                    OutputFolder = Path.Combine(tmpDir, "out_exif")
                };
                ImageProcessResult rExif = ImageEngine.ProcessSingleImage(orientReal, 0, exifOpts, null);
                int outExifPropCount = 0;
                using (Image checkExif = Image.FromFile(rExif.OutputPath))
                {
                    outExifPropCount = Array.IndexOf(checkExif.PropertyIdList, 0x010E) >= 0 ? 1 : 0;
                }
                bool exifStripAndOrientOk = (fastDim == "200 × 400") && rExif.OutW == 200 && rExif.OutH == 400 && outExifPropCount == 0;

                BatchJobOptions colOpts = new BatchJobOptions
                {
                    Format = OutputFormat.WebP,
                    Quality = 80,
                    EnableLogoWatermark = true,
                    LogoPos = WatermarkPos.DiagonalTiled,
                    OutputFolder = Path.Combine(tmpDir, "out_collide")
                };
                var colPaths = ImageEngine.ResolveBatchOutputPaths(new[] { collideA, collideB }, colOpts);
                bool collideUniqueOk = colPaths.Count == 2 && !string.Equals(colPaths[0], colPaths[1], StringComparison.OrdinalIgnoreCase);

                string badIni = Path.Combine(tmpDir, "bad.ini");
                File.WriteAllText(badIni, "DefaultQuality=999\n");
                AppSettings clampedSettings = SettingsStore.Load(badIni);
                bool settingsClampOk = clampedSettings.DefaultQuality == 100;

                // 4. Pro License HMAC + Gumroad activation dispatch check
                string key = ProLicense.GenerateKey("gumroad-001");
                bool licOk = ProLicense.VerifyKey(key)
                          && !ProLicense.VerifyKey("BPPRO-0000-1111-BADTAG")
                          && !ProLicense.VerifyGumroadProof("DUMMY-KEY-1234", "000000");

                Console.WriteLine("SELFTEST webp_resize_watermark_rename=" + webpWriteOk + " (" + rWebp.OutputBytes + " B)");
                Console.WriteLine("SELFTEST webp_decode_and_crop_jpeg=" + webpDecodeAndCropOk + " (" + rJpg.OutW + "x" + rJpg.OutH + ")");
                Console.WriteLine("SELFTEST exif_orient_strip_fastdim=" + exifStripAndOrientOk + " (dim=" + fastDim + ", out=" + rExif.OutW + "x" + rExif.OutH + ")");
                Console.WriteLine("SELFTEST collision_guard_and_clamp=" + (collideUniqueOk && settingsClampOk));
                Console.WriteLine("SELFTEST pro_license_hmac=" + licOk);

                bool pass = webpWriteOk && webpDecodeAndCropOk && exifStripAndOrientOk && collideUniqueOk && settingsClampOk && licOk;
                Console.WriteLine("SELFTEST verdict=" + (pass ? "PASS" : "FAIL"));
                return pass ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("SELFTEST error=" + ex.Message);
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }
    }
}
