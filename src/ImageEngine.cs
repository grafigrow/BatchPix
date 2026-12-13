using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;

namespace BatchPix
{
    public enum ResizeMode
    {
        Original = 0,
        FitMax = 1,
        Percentage = 2,
        ExactCrop = 3
    }

    public enum OutputFormat
    {
        KeepOriginal = 0,
        WebP = 1,
        Jpeg = 2,
        Png = 3,
        Bmp = 4
    }

    public enum WatermarkPos
    {
        BottomRight = 0,
        BottomLeft = 1,
        TopRight = 2,
        TopLeft = 3,
        Center = 4,
        DiagonalTiled = 5
    }

    public class BatchJobOptions
    {
        public ResizeMode Resize = ResizeMode.Original;
        public int TargetWidth = 1920;
        public int TargetHeight = 1080;
        public int ScalePercent = 50;
        public bool PreventUpscale = true;

        public OutputFormat Format = OutputFormat.WebP;
        public int Quality = 82;
        public bool AutoOrient = true;
        public bool StripExifMetadata = true;
        public Color JpegFlattenBg = Color.White;

        public bool EnableTextWatermark = false;
        public string WatermarkText = "© GrafiGrow";
        public WatermarkPos TextPos = WatermarkPos.BottomRight;
        public int TextOpacityPercent = 65;
        public float TextScalePercent = 3.2f;

        public bool EnableLogoWatermark = false;
        public string LogoPath = "";
        public WatermarkPos LogoPos = WatermarkPos.BottomRight;
        public int LogoOpacityPercent = 75;
        public int LogoWidthPercent = 16;

        public string RenamePattern = "{name}";
        public string RenamePrefix = "Image";
        public int StartNumber = 1;
        public string OutputFolder = "";
    }

    public class ImageProcessResult
    {
        public string InputPath;
        public string OutputPath;
        public long OriginalBytes;
        public long OutputBytes;
        public int OrigW;
        public int OrigH;
        public int OutW;
        public int OutH;
    }

    public static class ImageEngine
    {
        private static readonly object WebpLock = new object();
        private static bool webpLoaded = false;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpLibFileName);

        [DllImport("libwebp.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern UIntPtr WebPEncodeBGRA(IntPtr bgra, int width, int height, int stride, float qualityFactor, out IntPtr output);

        [DllImport("libwebp.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr WebPDecodeBGRA(byte[] data, UIntPtr dataSize, out int width, out int height);

        [DllImport("libwebp.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int WebPGetInfo(byte[] data, UIntPtr dataSize, out int width, out int height);

        [DllImport("libwebp.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void WebPFree(IntPtr ptr);

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024L) return bytes + " B";
            if (bytes < 1024L * 1024L) return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB", bytes / 1024.0);
            return string.Format(CultureInfo.InvariantCulture, "{0:0.00} MB", bytes / (1024.0 * 1024.0));
        }

        public static bool IsSupportedImageFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".webp" || ext == ".bmp" || ext == ".tif" || ext == ".tiff";
        }

        private static void EnsureWebpLoaded()
        {
            if (webpLoaded) return;
            lock (WebpLock)
            {
                if (webpLoaded) return;
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string sharpPath = Path.Combine(baseDir, "libsharpyuv.dll");
                string webpPath = Path.Combine(baseDir, "libwebp.dll");

                if (!File.Exists(sharpPath) || !File.Exists(webpPath))
                {
                    string cacheDir = Path.Combine(Path.GetTempPath(), "BatchPix_Native_1_0_0");
                    Directory.CreateDirectory(cacheDir);
                    sharpPath = ExtractEmbeddedGz("BatchPix.libsharpyuv.dll.gz", Path.Combine(cacheDir, "libsharpyuv.dll"));
                    webpPath = ExtractEmbeddedGz("BatchPix.libwebp.dll.gz", Path.Combine(cacheDir, "libwebp.dll"));
                }

                if (LoadLibrary(sharpPath) == IntPtr.Zero)
                    throw new DllNotFoundException("Failed to load libsharpyuv.dll from " + sharpPath);
                if (LoadLibrary(webpPath) == IntPtr.Zero)
                    throw new DllNotFoundException("Failed to load libwebp.dll from " + webpPath);

                webpLoaded = true;
            }
        }

        private static string ExtractEmbeddedGz(string resName, string destPath)
        {
            if (File.Exists(destPath)) return destPath;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (s == null) throw new DllNotFoundException("Missing embedded resource " + resName);
                string tmp = destPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (GZipStream gz = new GZipStream(s, CompressionMode.Decompress))
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    gz.CopyTo(fs);
                }
                try { File.Move(tmp, destPath); }
                catch { try { File.Delete(tmp); } catch { } }
            }
            return destPath;
        }

        public static string GetImageDimensionsFast(string path)
        {
            try
            {
                string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                if (ext == ".webp")
                {
                    EnsureWebpLoaded();
                    byte[] hdr;
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        int readLen = (int)Math.Min(65536L, fs.Length);
                        hdr = new byte[readLen];
                        int off = 0;
                        while (off < readLen)
                        {
                            int n = fs.Read(hdr, off, readLen - off);
                            if (n <= 0) break;
                            off += n;
                        }
                    }
                    int w, h;
                    if (WebPGetInfo(hdr, (UIntPtr)hdr.Length, out w, out h) != 0 && w > 0 && h > 0)
                        return w + " × " + h;
                    return "-";
                }

                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image img = Image.FromStream(fs, false, false))
                {
                    int w = img.Width;
                    int h = img.Height;
                    if (Array.IndexOf(img.PropertyIdList, 0x0112) >= 0)
                    {
                        PropertyItem pi = img.GetPropertyItem(0x0112);
                        if (pi != null && pi.Value != null && pi.Value.Length >= 2)
                        {
                            int orient = BitConverter.ToUInt16(pi.Value, 0);
                            if (orient >= 5 && orient <= 8) { int tmp = w; w = h; h = tmp; }
                        }
                    }
                    return w + " × " + h;
                }
            }
            catch
            {
                return "-";
            }
        }

        public static Bitmap LoadBitmapAny(string path, bool autoOrient)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".webp")
            {
                EnsureWebpLoaded();
                byte[] raw = File.ReadAllBytes(path);
                int w, h;
                IntPtr dec = WebPDecodeBGRA(raw, (UIntPtr)raw.Length, out w, out h);
                if (dec == IntPtr.Zero || w <= 0 || h <= 0)
                    throw new InvalidOperationException("Failed to decode WebP image: " + Path.GetFileName(path));
                try
                {
                    Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        byte[] row = new byte[w * 4];
                        for (int y = 0; y < h; y++)
                        {
                            Marshal.Copy(IntPtr.Add(dec, y * w * 4), row, 0, w * 4);
                            Marshal.Copy(row, 0, IntPtr.Add(bd.Scan0, y * bd.Stride), w * 4);
                        }
                    }
                    finally
                    {
                        bmp.UnlockBits(bd);
                    }
                    return bmp;
                }
                finally
                {
                    WebPFree(dec);
                }
            }

            // Load via MemoryStream so file handle is released immediately
            byte[] fileBytes = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(fileBytes))
            using (Image img = Image.FromStream(ms, true, true))
            {
                if (autoOrient) ApplyExifOrientation(img);
                Bitmap clean = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(clean))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                }
                if (!autoOrient) CopyPropertyItems(img, clean);
                return clean;
            }
        }

        public static void SaveWebp(Bitmap src, string outPath, int quality)
        {
            EnsureWebpLoaded();
            int q = Math.Max(1, Math.Min(100, quality));
            int w = src.Width;
            int h = src.Height;

            Bitmap argb = src.PixelFormat == PixelFormat.Format32bppArgb ? null : new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Bitmap work = argb ?? src;
            try
            {
                if (argb != null)
                {
                    using (Graphics g = Graphics.FromImage(argb)) g.DrawImage(src, 0, 0, w, h);
                }
                BitmapData bd = work.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                IntPtr outPtr = IntPtr.Zero;
                try
                {
                    ulong sz = (ulong)WebPEncodeBGRA(bd.Scan0, w, h, bd.Stride, (float)q, out outPtr);
                    if (sz == 0 || outPtr == IntPtr.Zero)
                        throw new InvalidOperationException("WebP encoder returned 0 bytes.");
                    byte[] encoded = new byte[(int)sz];
                    Marshal.Copy(outPtr, encoded, 0, (int)sz);
                    File.WriteAllBytes(outPath, encoded);
                }
                finally
                {
                    if (outPtr != IntPtr.Zero) WebPFree(outPtr);
                    work.UnlockBits(bd);
                }
            }
            finally
            {
                if (argb != null) argb.Dispose();
            }
        }

        public static List<string> ResolveBatchOutputPaths(IList<string> inputPaths, BatchJobOptions opts)
        {
            List<string> resolved = new List<string>(inputPaths.Count);
            HashSet<string> usedInBatch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < inputPaths.Count; i++)
            {
                string inputPath = inputPaths[i];
                FileInfo fi = new FileInfo(inputPath);
                OutputFormat targetFmt = ResolveOutputFormat(inputPath, opts.Format);
                string ext = GetExtensionForFormat(targetFmt);
                string outDir = string.IsNullOrEmpty(opts.OutputFolder)
                    ? Path.Combine(fi.DirectoryName, "BatchPix_Out")
                    : opts.OutputFolder;

                int w = opts.TargetWidth;
                int h = opts.TargetHeight;
                if (opts.RenamePattern != null && (opts.RenamePattern.Contains("{width}") || opts.RenamePattern.Contains("{height}")))
                {
                    // Actual exact pixel size after EXIF orient / FitMax will be finalized per-image if needed;
                    // use sequence + base name uniqueness reservation here if pattern doesn't guarantee uniqueness
                }

                string baseName = BuildOutputBaseName(Path.GetFileNameWithoutExtension(inputPath), i, w, h, opts);
                string fullInput = Path.GetFullPath(inputPath);
                string candidate = Path.Combine(outDir, baseName + ext);
                int suffix = 2;
                while (usedInBatch.Contains(candidate) || string.Equals(Path.GetFullPath(candidate), fullInput, StringComparison.OrdinalIgnoreCase))
                {
                    candidate = Path.Combine(outDir, baseName + "_" + suffix + ext);
                    suffix++;
                }
                usedInBatch.Add(candidate);
                resolved.Add(candidate);
            }
            return resolved;
        }

        public static ImageProcessResult ProcessSingleImage(string inputPath, int sequenceIndex, BatchJobOptions opts, Bitmap cachedLogo, string preReservedOutputPath = null)
        {
            FileInfo fi = new FileInfo(inputPath);
            using (Bitmap orig = LoadBitmapAny(inputPath, opts.AutoOrient))
            {
                int origW = orig.Width;
                int origH = orig.Height;

                OutputFormat targetFmt = ResolveOutputFormat(inputPath, opts.Format);
                bool flattenAlpha = (targetFmt == OutputFormat.Jpeg || targetFmt == OutputFormat.Bmp);

                using (Bitmap canvas = ResizeAndRender(orig, opts, flattenAlpha))
                {
                    if (opts.EnableTextWatermark && !string.IsNullOrEmpty(opts.WatermarkText))
                    {
                        DrawTextWatermark(canvas, opts);
                    }
                    if (opts.EnableLogoWatermark && cachedLogo != null)
                    {
                        DrawLogoWatermark(canvas, cachedLogo, opts);
                    }

                    // If StripExifMetadata is false and original had EXIF items on non-WebP, copy non-orientation EXIF
                    if (!opts.StripExifMetadata && !inputPath.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            byte[] rawBytes = File.ReadAllBytes(inputPath);
                            using (MemoryStream ms = new MemoryStream(rawBytes))
                            using (Image rawImg = Image.FromStream(ms, false, false))
                            {
                                CopyPropertyItems(rawImg, canvas);
                            }
                        }
                        catch { }
                    }

                    string outDir = string.IsNullOrEmpty(opts.OutputFolder)
                        ? Path.Combine(fi.DirectoryName, "BatchPix_Out")
                        : opts.OutputFolder;
                    Directory.CreateDirectory(outDir);

                    string ext = GetExtensionForFormat(targetFmt);
                    string outPath;
                    if (!string.IsNullOrEmpty(preReservedOutputPath))
                    {
                        outPath = preReservedOutputPath;
                        if (opts.RenamePattern != null && (opts.RenamePattern.Contains("{width}") || opts.RenamePattern.Contains("{height}")))
                        {
                            string realBase = BuildOutputBaseName(Path.GetFileNameWithoutExtension(inputPath), sequenceIndex, canvas.Width, canvas.Height, opts);
                            string dir = Path.GetDirectoryName(preReservedOutputPath);
                            string prevName = Path.GetFileNameWithoutExtension(preReservedOutputPath);
                            // Preserve any collision suffix if ResolveBatchOutputPaths appended _2, _3 etc.
                            string suffix = "";
                            string origBase = BuildOutputBaseName(Path.GetFileNameWithoutExtension(inputPath), sequenceIndex, opts.TargetWidth, opts.TargetHeight, opts);
                            if (prevName.Length > origBase.Length && prevName.StartsWith(origBase, StringComparison.OrdinalIgnoreCase))
                                suffix = prevName.Substring(origBase.Length);
                            outPath = EnsureUniqueOutputPath(dir, realBase + suffix, ext, inputPath);
                        }
                    }
                    else
                    {
                        string baseName = BuildOutputBaseName(Path.GetFileNameWithoutExtension(inputPath), sequenceIndex, canvas.Width, canvas.Height, opts);
                        outPath = EnsureUniqueOutputPath(outDir, baseName, ext, inputPath);
                    }

                    if (targetFmt == OutputFormat.WebP)
                    {
                        SaveWebp(canvas, outPath, opts.Quality);
                    }
                    else if (targetFmt == OutputFormat.Jpeg)
                    {
                        SaveJpeg(canvas, outPath, opts.Quality);
                    }
                    else if (targetFmt == OutputFormat.Png)
                    {
                        canvas.Save(outPath, ImageFormat.Png);
                    }
                    else
                    {
                        canvas.Save(outPath, ImageFormat.Bmp);
                    }

                    return new ImageProcessResult
                    {
                        InputPath = inputPath,
                        OutputPath = outPath,
                        OriginalBytes = fi.Length,
                        OutputBytes = new FileInfo(outPath).Length,
                        OrigW = origW,
                        OrigH = origH,
                        OutW = canvas.Width,
                        OutH = canvas.Height
                    };
                }
            }
        }

        private static Bitmap ResizeAndRender(Bitmap src, BatchJobOptions opts, bool flattenAlpha)
        {
            int sw = src.Width;
            int sh = src.Height;
            int dw = sw;
            int dh = sh;
            Rectangle srcRect = new Rectangle(0, 0, sw, sh);

            if (opts.Resize == ResizeMode.Percentage)
            {
                double pct = Math.Max(5, Math.Min(400, opts.ScalePercent)) / 100.0;
                dw = Math.Max(1, (int)Math.Round(sw * pct));
                dh = Math.Max(1, (int)Math.Round(sh * pct));
            }
            else if (opts.Resize == ResizeMode.FitMax)
            {
                int mw = Math.Max(16, opts.TargetWidth);
                int mh = Math.Max(16, opts.TargetHeight);
                double ratio = Math.Min((double)mw / sw, (double)mh / sh);
                if (opts.PreventUpscale && ratio > 1.0) ratio = 1.0;
                dw = Math.Max(1, (int)Math.Round(sw * ratio));
                dh = Math.Max(1, (int)Math.Round(sh * ratio));
            }
            else if (opts.Resize == ResizeMode.ExactCrop)
            {
                dw = Math.Max(16, opts.TargetWidth);
                dh = Math.Max(16, opts.TargetHeight);
                double targetAspect = (double)dw / dh;
                double srcAspect = (double)sw / sh;
                if (srcAspect > targetAspect)
                {
                    int cropW = Math.Max(1, (int)Math.Round(sh * targetAspect));
                    srcRect = new Rectangle((sw - cropW) / 2, 0, cropW, sh);
                }
                else
                {
                    int cropH = Math.Max(1, (int)Math.Round(sw / targetAspect));
                    srcRect = new Rectangle(0, (sh - cropH) / 2, sw, cropH);
                }
            }

            Bitmap dst = new Bitmap(dw, dh, flattenAlpha ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                if (flattenAlpha) g.Clear(opts.JpegFlattenBg);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;

                using (ImageAttributes wrap = new ImageAttributes())
                {
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, dw, dh), srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, GraphicsUnit.Pixel, wrap);
                }
            }
            return dst;
        }

        private static void DrawTextWatermark(Bitmap canvas, BatchJobOptions opts)
        {
            float pxSize = Math.Max(12f, Math.Min(canvas.Width, canvas.Height) * (opts.TextScalePercent / 100f));
            int alpha = Math.Max(15, Math.Min(255, (int)Math.Round(opts.TextOpacityPercent * 2.55)));

            using (Graphics g = Graphics.FromImage(canvas))
            using (Font font = new Font("Segoe UI", pxSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb((int)(alpha * 0.72), 0, 0, 0)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                SizeF sz = g.MeasureString(opts.WatermarkText, font);
                float pad = Math.Max(12f, Math.Min(canvas.Width, canvas.Height) * 0.025f);

                if (opts.TextPos == WatermarkPos.DiagonalTiled)
                {
                    GraphicsState st = g.Save();
                    g.TranslateTransform(canvas.Width * 0.5f, canvas.Height * 0.5f);
                    g.RotateTransform(-28f);
                    float stepX = sz.Width + pxSize * 3.0f;
                    float stepY = sz.Height + pxSize * 3.2f;
                    float span = (float)Math.Sqrt(canvas.Width * canvas.Width + canvas.Height * canvas.Height);
                    for (float y = -span; y <= span; y += stepY)
                    {
                        for (float x = -span; x <= span; x += stepX)
                        {
                            g.DrawString(opts.WatermarkText, font, shadow, x + 2f, y + 2f);
                            g.DrawString(opts.WatermarkText, font, fg, x, y);
                        }
                    }
                    g.Restore(st);
                    return;
                }

                PointF pt = ResolveCornerPosition(canvas.Width, canvas.Height, sz.Width, sz.Height, pad, opts.TextPos);
                g.DrawString(opts.WatermarkText, font, shadow, pt.X + 2f, pt.Y + 2f);
                g.DrawString(opts.WatermarkText, font, fg, pt.X, pt.Y);
            }
        }

        private static void DrawLogoWatermark(Bitmap canvas, Bitmap logo, BatchJobOptions opts)
        {
            int targetW = Math.Max(16, (int)Math.Round(canvas.Width * (Math.Max(3, Math.Min(60, opts.LogoWidthPercent)) / 100.0)));
            int targetH = Math.Max(16, (int)Math.Round(logo.Height * ((double)targetW / Math.Max(1, logo.Width))));
            int maxH = Math.Max(24, (int)Math.Round(canvas.Height * 0.45));
            if (targetH > maxH)
            {
                targetH = maxH;
                targetW = Math.Max(16, (int)Math.Round(logo.Width * ((double)targetH / Math.Max(1, logo.Height))));
            }

            float pad = Math.Max(12f, Math.Min(canvas.Width, canvas.Height) * 0.025f);
            float opacity = Math.Max(0.05f, Math.Min(1.0f, opts.LogoOpacityPercent / 100f));

            ColorMatrix cm = new ColorMatrix();
            cm.Matrix33 = opacity;
            using (ImageAttributes ia = new ImageAttributes())
            using (Graphics g = Graphics.FromImage(canvas))
            {
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                if (opts.LogoPos == WatermarkPos.DiagonalTiled)
                {
                    GraphicsState st = g.Save();
                    g.TranslateTransform(canvas.Width * 0.5f, canvas.Height * 0.5f);
                    g.RotateTransform(-22f);
                    int stepX = Math.Max(targetW + 24, (int)(targetW * 1.9));
                    int stepY = Math.Max(targetH + 24, (int)(targetH * 2.1));
                    int span = (int)Math.Ceiling(Math.Sqrt(canvas.Width * canvas.Width + canvas.Height * canvas.Height));
                    int row = 0;
                    for (int y = -span; y <= span; y += stepY)
                    {
                        int xOff = (row % 2 == 1) ? (stepX / 2) : 0;
                        for (int x = -span + xOff; x <= span; x += stepX)
                        {
                            g.DrawImage(logo, new Rectangle(x, y, targetW, targetH), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, ia);
                        }
                        row++;
                    }
                    g.Restore(st);
                    return;
                }

                PointF pt = ResolveCornerPosition(canvas.Width, canvas.Height, targetW, targetH, pad, opts.LogoPos);
                g.DrawImage(logo, new Rectangle((int)pt.X, (int)pt.Y, targetW, targetH), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, ia);
            }
        }

        private static PointF ResolveCornerPosition(int cw, int ch, float iw, float ih, float pad, WatermarkPos pos)
        {
            if (pos == WatermarkPos.TopLeft) return new PointF(pad, pad);
            if (pos == WatermarkPos.TopRight) return new PointF(cw - iw - pad, pad);
            if (pos == WatermarkPos.BottomLeft) return new PointF(pad, ch - ih - pad);
            if (pos == WatermarkPos.Center) return new PointF((cw - iw) * 0.5f, (ch - ih) * 0.5f);
            return new PointF(cw - iw - pad, ch - ih - pad);
        }

        private static OutputFormat ResolveOutputFormat(string inputPath, OutputFormat fmt)
        {
            if (fmt != OutputFormat.KeepOriginal) return fmt;
            string ext = (Path.GetExtension(inputPath) ?? "").ToLowerInvariant();
            if (ext == ".webp") return OutputFormat.WebP;
            if (ext == ".png") return OutputFormat.Png;
            if (ext == ".bmp") return OutputFormat.Bmp;
            return OutputFormat.Jpeg;
        }

        private static string GetExtensionForFormat(OutputFormat fmt)
        {
            if (fmt == OutputFormat.WebP) return ".webp";
            if (fmt == OutputFormat.Png) return ".png";
            if (fmt == OutputFormat.Bmp) return ".bmp";
            return ".jpg";
        }

        private static string BuildOutputBaseName(string origName, int seq, int w, int h, BatchJobOptions opts)
        {
            string pat = string.IsNullOrEmpty(opts.RenamePattern) ? "{name}" : opts.RenamePattern.Trim();
            string res = pat
                .Replace("{name}", origName)
                .Replace("{prefix}", string.IsNullOrEmpty(opts.RenamePrefix) ? "Image" : opts.RenamePrefix.Trim())
                .Replace("{num}", (opts.StartNumber + seq).ToString("000", CultureInfo.InvariantCulture))
                .Replace("{width}", w.ToString(CultureInfo.InvariantCulture))
                .Replace("{height}", h.ToString(CultureInfo.InvariantCulture))
                .Replace("{date}", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            foreach (char c in Path.GetInvalidFileNameChars()) res = res.Replace(c, '_');
            return string.IsNullOrEmpty(res) ? origName : res;
        }

        private static string EnsureUniqueOutputPath(string outDir, string baseName, string ext, string inputPath)
        {
            string candidate = Path.Combine(outDir, baseName + ext);
            if (!string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase) && !File.Exists(candidate))
            {
                return candidate;
            }
            if (!string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase))
            {
                return candidate; // Overwrite previous batch output in dedicated BatchPix_Out folder cleanly
            }
            return Path.Combine(outDir, baseName + "_out" + ext);
        }

        private static void SaveJpeg(Bitmap bmp, string outPath, int quality)
        {
            ImageCodecInfo jpgEncoder = null;
            foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid) { jpgEncoder = codec; break; }
            }
            if (jpgEncoder == null) { bmp.Save(outPath, ImageFormat.Jpeg); return; }
            using (EncoderParameters ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(Encoder.Quality, (long)Math.Max(10, Math.Min(100, quality)));
                bmp.Save(outPath, jpgEncoder, ep);
            }
        }

        private static void ApplyExifOrientation(Image img)
        {
            const int ExifOrientationId = 0x0112;
            try
            {
                if (Array.IndexOf(img.PropertyIdList, ExifOrientationId) < 0) return;
                PropertyItem prop = img.GetPropertyItem(ExifOrientationId);
                if (prop == null || prop.Value == null || prop.Value.Length < 2) return;
                int val = BitConverter.ToUInt16(prop.Value, 0);
                RotateFlipType rf = RotateFlipType.RotateNoneFlipNone;
                if (val == 2) rf = RotateFlipType.RotateNoneFlipX;
                else if (val == 3) rf = RotateFlipType.Rotate180FlipNone;
                else if (val == 4) rf = RotateFlipType.Rotate180FlipX;
                else if (val == 5) rf = RotateFlipType.Rotate90FlipX;
                else if (val == 6) rf = RotateFlipType.Rotate90FlipNone;
                else if (val == 7) rf = RotateFlipType.Rotate270FlipX;
                else if (val == 8) rf = RotateFlipType.Rotate270FlipNone;

                if (rf != RotateFlipType.RotateNoneFlipNone) img.RotateFlip(rf);
                img.RemovePropertyItem(ExifOrientationId);
            }
            catch { }
        }

        private static void CopyPropertyItems(Image src, Image dst)
        {
            try
            {
                foreach (PropertyItem pi in src.PropertyItems)
                {
                    if (pi.Id == 0x0112 || pi.Id == 0x501B) continue;
                    try { dst.SetPropertyItem(pi); } catch { }
                }
            }
            catch { }
        }
    }
}
