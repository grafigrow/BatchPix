using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BatchPix
{
    public static class ProLicense
    {
        public const int FreeBatchLimit = 25;
        private static readonly byte[] SigningSecret = Encoding.UTF8.GetBytes("GrafiGrow::BatchPixPro::v1::OfflineHMAC::2026");
#if !STORE_EDITION
        private const string GumroadProductId = "jfRM-UwZ5RILSGZcrE3K4Q==";
#endif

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

        public static bool VerifyGumroadProof(string rawKey, string proof)
        {
            if (string.IsNullOrEmpty(rawKey) || string.IsNullOrEmpty(proof)) return false;
            string norm = rawKey.Trim().ToUpperInvariant();
            return string.Equals(proof.Trim(), ComputeTag("GUMROAD:" + norm), StringComparison.OrdinalIgnoreCase);
        }

#if !STORE_EDITION
        public static bool TryActivateLicense(string rawKey, out string normalizedKey, out string proofToken, out string errorMsg)
        {
            normalizedKey = (rawKey ?? "").Trim().ToUpperInvariant();
            proofToken = "";
            errorMsg = "";
            if (string.IsNullOrEmpty(normalizedKey))
            {
                errorMsg = "Please enter a license key.";
                return false;
            }
            if (VerifyKey(normalizedKey))
            {
                return true;
            }
            if (normalizedKey.Length < 10)
            {
                errorMsg = "Invalid license key format. Paste your Gumroad license key (or BPPRO-XXXX-XXXX-XXXXXX).";
                return false;
            }
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.gumroad.com/v2/licenses/verify");
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded";
                req.Timeout = 15000;
                string body = "product_id=" + Uri.EscapeDataString(GumroadProductId)
                            + "&license_key=" + Uri.EscapeDataString(normalizedKey)
                            + "&increment_uses_count=true";
                byte[] postBytes = Encoding.UTF8.GetBytes(body);
                req.ContentLength = postBytes.Length;
                using (Stream rs = req.GetRequestStream()) rs.Write(postBytes, 0, postBytes.Length);

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    json = sr.ReadToEnd();

                bool ok = Regex.IsMatch(json, "\"success\"\\s*:\\s*true", RegexOptions.IgnoreCase)
                       && !Regex.IsMatch(json, "\"refunded\"\\s*:\\s*true", RegexOptions.IgnoreCase)
                       && !Regex.IsMatch(json, "\"chargebacked\"\\s*:\\s*true", RegexOptions.IgnoreCase)
                       && !Regex.IsMatch(json, "\"disputed\"\\s*:\\s*true", RegexOptions.IgnoreCase);
                if (ok)
                {
                    proofToken = ComputeTag("GUMROAD:" + normalizedKey);
                    return true;
                }
                errorMsg = "License key could not be verified (refunded, disputed, or inactive).";
                return false;
            }
            catch (WebException we)
            {
                string errJson = "";
                try
                {
                    if (we.Response != null)
                    {
                        using (StreamReader sr = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8))
                            errJson = sr.ReadToEnd();
                    }
                }
                catch { }
                errorMsg = errJson.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "License key was not found for BatchPix Pro. Check the key in your Gumroad receipt."
                    : "Unable to reach Gumroad to verify your key (" + we.Message + "). Connect to the internet for one-time activation.";
                return false;
            }
            catch (Exception ex)
            {
                errorMsg = "License verification failed: " + ex.Message;
                return false;
            }
        }
#endif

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
        public string ProActivationProof = "";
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
                return ProLicense.VerifyKey(ProLicenseKey) || ProLicense.VerifyGumroadProof(ProLicenseKey, ProActivationProof);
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
                        else if (k == "ProActivationProof") s.ProActivationProof = v;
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
                sb.AppendLine("ProActivationProof=" + (s.ProActivationProof ?? ""));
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
