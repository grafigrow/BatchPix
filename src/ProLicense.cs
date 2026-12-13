using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BatchPix
{
    public static class ProLicense
    {
        public const int FreeBatchLimit = 25;
        private static readonly byte[] SigningSecret = Encoding.UTF8.GetBytes("GrafiGrow::BatchPixPro::v1::OfflineHMAC::2026");

        public static bool IsStoreEdition
        {
            get
            {
#if STORE_EDITION
                return true;
#else
                return false;
#endif
            }
        }

        public static string GenerateKey(string batchSeed)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] seedBytes = sha.ComputeHash(Encoding.UTF8.GetBytes(batchSeed ?? Guid.NewGuid().ToString("N")));
                string p1 = string.Format("{0:X2}{1:X2}", seedBytes[0], seedBytes[1]);
                string p2 = string.Format("{0:X2}{1:X2}", seedBytes[2], seedBytes[3]);
                string payload = "BPPRO-" + p1 + "-" + p2;
                return payload + "-" + ComputeTag(payload);
            }
        }

        public static bool VerifyKey(string rawKey)
        {
            if (string.IsNullOrEmpty(rawKey)) return false;
            string norm = rawKey.Trim().ToUpperInvariant();
            string[] parts = norm.Split('-');
            if (parts.Length != 4 || parts[0] != "BPPRO") return false;
            if (parts[1].Length != 4 || parts[2].Length != 4 || parts[3].Length != 6) return false;
            string payload = "BPPRO-" + parts[1] + "-" + parts[2];
            return string.Equals(parts[3], ComputeTag(payload), StringComparison.OrdinalIgnoreCase);
        }

        private static string ComputeTag(string payload)
        {
            using (HMACSHA256 hmac = new HMACSHA256(SigningSecret))
            {
                byte[] mac = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                return string.Format("{0:X2}{1:X2}{2:X2}", mac[0], mac[1], mac[2]);
            }
        }
    }

    public class AppSettings
    {
        public string ProLicenseKey = "";
        public int DefaultQuality = 82;
        public bool StripMetadata = true;
        public bool AutoOrient = true;
        public bool UseMultiCore = true;
        public bool WhiteAlphaBackground = true;

        public bool HasProAccess
        {
            get
            {
                if (ProLicense.IsStoreEdition) return true;
                return ProLicense.VerifyKey(ProLicenseKey);
            }
        }
    }

    public static class SettingsStore
    {
        public static string GetSettingsPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GrafiGrow", "BatchPix", "settings.ini"
            );
        }

        public static AppSettings Load(string customPath)
        {
            AppSettings s = new AppSettings();
            string path = string.IsNullOrEmpty(customPath) ? GetSettingsPath() : customPath;
            try
            {
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim();
                        string v = line.Substring(eq + 1).Trim();
                        if (k == "ProLicenseKey") s.ProLicenseKey = v;
                        else if (k == "DefaultQuality") int.TryParse(v, out s.DefaultQuality);
                        else if (k == "StripMetadata") bool.TryParse(v, out s.StripMetadata);
                        else if (k == "AutoOrient") bool.TryParse(v, out s.AutoOrient);
                        else if (k == "UseMultiCore") bool.TryParse(v, out s.UseMultiCore);
                        else if (k == "WhiteAlphaBackground") bool.TryParse(v, out s.WhiteAlphaBackground);
                    }
                }
            }
            catch { }
            s.DefaultQuality = Math.Max(10, Math.Min(100, s.DefaultQuality));
            return s;
        }

        public static void Save(AppSettings s, string customPath)
        {
            string path = string.IsNullOrEmpty(customPath) ? GetSettingsPath() : customPath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("ProLicenseKey=" + (s.ProLicenseKey ?? ""));
                sb.AppendLine("DefaultQuality=" + s.DefaultQuality);
                sb.AppendLine("StripMetadata=" + s.StripMetadata);
                sb.AppendLine("AutoOrient=" + s.AutoOrient);
                sb.AppendLine("UseMultiCore=" + s.UseMultiCore);
                sb.AppendLine("WhiteAlphaBackground=" + s.WhiteAlphaBackground);
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
