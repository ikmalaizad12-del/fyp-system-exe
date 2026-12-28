using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ForensicsSandboxApp.Core
{
    /// <summary>Regex + pengesahan. Pulangkan semua entiti yang dijumpai dalam satu sel.</summary>
    public static class Classifier
    {
        private static readonly Regex Jid = new(@"^(\d{8,15})(?::\d+)?@(s\.whatsapp\.net|c\.us)$");
        private static readonly Regex OtherJid = new(@"^[\d\-:.]+@(g\.us|lid|broadcast|newsletter)$");
        private static readonly Regex EmailInText = new(@"(?<![A-Za-z0-9._%+\-])[A-Za-z0-9][A-Za-z0-9._%+\-]{0,63}@(?:[A-Za-z0-9\-]+\.)+[A-Za-z]{2,24}(?![A-Za-z0-9])");
        private static readonly Regex PhoneInText = new(@"(?<![\w+\-.])(?:\+?60|0)[\s\-]?1\d[\s\-]?\d{3,4}[\s\-]?\d{4}(?![\w\-])");

        /// <param name="adsColumn">Nama lajur menunjukkan ia menyimpan advertising ID.</param>
        /// <param name="knownAds">ID yang sudah disahkan dalam lajur sebegitu (mana-mana versi).</param>
        public static List<(string entity, string value)> Find(string raw, bool adsColumn, ISet<string> knownAds)
        {
            var hits = new List<(string, string)>();
            string s = raw.Trim();
            if (s.Length == 0 || OtherJid.IsMatch(s)) return hits;

            var jid = Jid.Match(s);
            if (jid.Success)
            {
                hits.Add(("PHONE_NUMBER", "+" + jid.Groups[1].Value));
                return hits;
            }

            if (PatternLibrary.RxUuid.IsMatch(s) || PatternLibrary.RxHex16.IsMatch(s))
            {
                string id = s.ToLowerInvariant();
                if (id.Replace("-", "").Distinct().Count() > 1 && (adsColumn || knownAds.Contains(id)))
                    hits.Add(("ADS_ID", id));
                return hits;
            }

            var gps = PatternLibrary.RxGpsPair.Match(s);
            if (gps.Success)
            {
                if (IsValidGps(gps.Groups[1].Value, gps.Groups[2].Value)) hits.Add(("GPS_COORDINATE", s));
                return hits;
            }

            foreach (Match m in EmailInText.Matches(s))
                if (IsValidEmail(m.Value)) hits.Add(("EMAIL", m.Value.ToLowerInvariant()));

            if (PatternLibrary.RxPhoneMy.IsMatch(s) || PatternLibrary.RxPhoneIntl.IsMatch(s))
                AddPhone(hits, s);
            else
                foreach (Match m in PhoneInText.Matches(s)) AddPhone(hits, m.Value);

            return hits;
        }

        public static bool IsValidGps(string latText, string lonText) =>
            double.TryParse(latText, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
            double.TryParse(lonText, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon) &&
            Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 &&
            (Math.Abs(lat) > 1e-6 || Math.Abs(lon) > 1e-6);

        // Format seragam (+60...) supaya 012-..., 6012... dan +6012... dikira nombor yang sama
        private static void AddPhone(List<(string, string)> hits, string s)
        {
            string d = new(s.Where(char.IsDigit).ToArray());
            if (d.StartsWith("01")) d = "6" + d;
            if (d.Length < 8 || d.Length > 15 || d.Distinct().Count() <= 3) return;
            hits.Add(("PHONE_NUMBER", "+" + d));
        }

        private static bool IsValidEmail(string s)
        {
            int at = s.IndexOf('@');
            string local = s[..at], dom = s[(at + 1)..].ToLowerInvariant();
            string tld = dom[(dom.LastIndexOf('.') + 1)..];
            if (PatternLibrary.FileLikeTld.Contains(tld) || PatternLibrary.NoiseHosts.Contains(dom)) return false;
            if (dom is "s.whatsapp.net" or "g.us") return false;
            return !(local.Length >= 24 && local.All(Uri.IsHexDigit));
        }
    }
}