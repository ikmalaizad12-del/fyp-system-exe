using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ForensicsSandboxApp.Core
{
    /// <summary>
    /// Regex library untuk 4 entiti: ADS_ID, PHONE_NUMBER, EMAIL, GPS_COORDINATE.
    /// Hybrid: regex + validation layer (dalam ColumnProfiler).
    /// </summary>
    public static class PatternLibrary
    {
        private static Regex Rx(string p, RegexOptions o = RegexOptions.None) =>
            new(p, o | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(3));

        // ---------- PHONE ----------
        // Malaysia: +60 / 0, then 1, then 8-9 digits. International: +[1-9]...
        public static readonly Regex RxPhoneMy = Rx(
            @"^(?:\+?60|0)[\s\-]?1[0-9][\s\-]?\d{3,4}[\s\-]?\d{4}$");
        public static readonly Regex RxPhoneIntl = Rx(
            @"^\+[1-9]\d{0,2}[\s.\-]?\(?\d{1,4}\)?(?:[\s.\-]?\d{2,4}){2,4}$");

        // ---------- EMAIL ----------
        public static readonly Regex RxEmail = Rx(
            @"^[A-Za-z0-9][A-Za-z0-9._%+\-]{0,63}@(?:[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,24}$");

        // ---------- ADS-ID ----------
        // UUID (v1-v5) atau 16-hex android_id
        public static readonly Regex RxUuid = Rx(
            @"^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$");
        public static readonly Regex RxHex16 = Rx(@"^[0-9a-fA-F]{16}$");

        // ---------- GPS ----------
        // Format: "lat,lon" atau "lat;lon" (dalam satu cell TEXT)
        public static readonly Regex RxGpsPair = Rx(
            @"^\s*(-?\d{1,2}\.\d{4,12})\s*[,;]\s*(-?\d{1,3}\.\d{4,12})\s*$");
        // Nilai longitud tunggal (contoh: 101.6869 atau -73.9857)
        public static readonly Regex RxLonSingle = Rx(
            @"^[+-]?(?:180(?:\.0+)?|1[0-7]\d(?:\.\d+)?|\d{1,2}(?:\.\d+)?)$");

        // ---------- Key-name hints ----------
        public static readonly Regex RxKeyPhone = Rx(@"(^|_)(phone|mobile|msisdn|tel|telephone|cell|whatsapp|wa_id)(_|$)");
        public static readonly Regex RxKeyEmail = Rx(@"(^|_)(email|mail)(_|$)");
        public static readonly Regex RxKeyAds = Rx(@"(advertis|google_adv|(^|_)(android_id|adid|aaid|gaid|idfa|ad_id|ads_id|adsid|app_set_id|appsetid)(_|$))");
        public static readonly Regex RxKeyGps = Rx(@"(^|_)(lat|latitude|lng|lon|long|longitude|gps|coord)(_|$)");
        public static readonly Regex RxKeyLon = Rx(@"(^|_)(lng|lon|long|longitude)(_|$)");

        // ---------- Normalisation ----------
        public static readonly Regex RxCamel = Rx(@"(?<=[a-z0-9])(?=[A-Z])");
        public static readonly Regex RxWs = Rx(@"\s+");

        // ---------- Noise filters ----------
        public static readonly HashSet<string> FileLikeTld = new(StringComparer.OrdinalIgnoreCase)
        {
            "png","jpg","jpeg","gif","webp","svg","bmp","ico","xml","json","js","css","html","htm",
            "db","txt","so","dex","jar","apk","class","java","kt","mp3","mp4","webm","ttf","otf","woff","woff2","zip","gz","plist"
        };

        public static readonly HashSet<string> NoiseHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "example.com","example.org","example.net","localhost"
        };

        /// <summary>Normalise column name: lowercase, camelCase split, non-alnum → underscore.</summary>
        public static string NormaliseColumnName(string original)
        {
            if (string.IsNullOrEmpty(original)) return "";
            string s = RxCamel.Replace(original, "_");
            s = Regex.Replace(s, @"[^A-Za-z0-9]+", "_");
            s = s.Trim('_').ToLowerInvariant();
            return s;
        }
    }
}
