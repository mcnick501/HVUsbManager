// Μεταφράσεις — κλειδί είναι το ελληνικό κείμενο.
// Ενσωματωμένες: Table (el, en, de, fr, es, it) + Table2 (pt, nl, pl, tr, ro, ru).
// Επιπλέον γλώσσες: %ProgramData%\HVUsbManager\lang\<code>.json  { "code": "bg", "name": "Български", "strings": { "<ελληνικό>": "<μετάφραση>" } }
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HVUsb
{
    public static partial class Lang
    {
        public static string Code = "el";
        public static CultureInfo Culture = new CultureInfo("el-GR");

        static readonly string[] Codes1 = { "el", "en", "de", "fr", "es", "it" };
        static readonly string[] Codes2 = { "pt", "nl", "pl", "tr", "ro", "ru" };
        static readonly string[] Names1 = { "Ελληνικά", "English", "Deutsch", "Français", "Español", "Italiano" };
        static readonly string[] Names2 = { "Português", "Nederlands", "Polski", "Türkçe", "Română", "Русский" };

        public static List<string> Codes = new List<string>();
        public static List<string> Names = new List<string>();
        static readonly Dictionary<string, Dictionary<string, string>> external = new Dictionary<string, Dictionary<string, string>>();
        static Dictionary<string, string> map = new Dictionary<string, string>();

        public static string LangDir { get { return Path.Combine(Store.Dir, "lang"); } }

        static void LoadList()
        {
            Codes = Codes1.Concat(Codes2).ToList();
            Names = Names1.Concat(Names2).ToList();
            external.Clear();
            try
            {
                if (!Directory.Exists(LangDir)) return;
                var J = new JavaScriptSerializer();
                foreach (var f in Directory.GetFiles(LangDir, "*.json"))
                {
                    if (Path.GetFileName(f).StartsWith("template", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var root = J.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                        if (root == null) continue;
                        object c, n, st;
                        root.TryGetValue("code", out c); root.TryGetValue("name", out n); root.TryGetValue("strings", out st);
                        string code = (Convert.ToString(c) ?? "").Trim().ToLowerInvariant();
                        var strings = st as Dictionary<string, object>;
                        if (code.Length == 0 || strings == null) continue;
                        var d = strings.Where(kv => kv.Value != null && Convert.ToString(kv.Value).Length > 0)
                                       .ToDictionary(kv => kv.Key, kv => Convert.ToString(kv.Value));
                        external[code] = d;
                        if (!Codes.Contains(code)) { Codes.Add(code); Names.Add(string.IsNullOrEmpty(Convert.ToString(n)) ? code : Convert.ToString(n)); }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static string SystemCode()
        {
            if (Codes.Count == 0) LoadList();
            string sys = "en";
            try { sys = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; } catch { }
            return Codes.Contains(sys) ? sys : "en";
        }

        public static void Init(string setting)
        {
            LoadList();
            string c = string.IsNullOrEmpty(setting) || setting == "auto" ? SystemCode() : setting;
            if (!Codes.Contains(c)) c = "en";
            Code = c;
            try { Culture = new CultureInfo(c); } catch { Culture = CultureInfo.InvariantCulture; }

            map = new Dictionary<string, string>();
            if (c == "el") return;
            int i1 = Array.IndexOf(Codes1, c), i2 = Array.IndexOf(Codes2, c);
            if (i1 > 0) Fill(Table, i1);
            else if (i2 >= 0) Fill(Table2, i2 + 1);
            Dictionary<string, string> ext;
            if (external.TryGetValue(c, out ext)) foreach (var kv in ext) map[kv.Key] = kv.Value; // το αρχείο υπερισχύει
            if (i1 < 0)  // ό,τι λείπει -> αγγλικά
                foreach (var row in Table) if (!map.ContainsKey(row[0]) && row.Length > 1) map[row[0]] = row[1];
        }

        static void Fill(string[][] table, int idx)
        {
            foreach (var row in table)
                if (row.Length > idx && !string.IsNullOrEmpty(row[idx]) && !map.ContainsKey(row[0])) map[row[0]] = row[idx];
        }

        public static string T(string s)
        {
            if (s == null || Code == "el") return s;
            string r; return map.TryGetValue(s, out r) ? r : s;
        }

        public static string F(string s, params object[] a) { return string.Format(T(s), a); }

        // Πρότυπο για νέα γλώσσα: όλα τα κλειδιά με την αγγλική τιμή
        public static string ExportTemplate()
        {
            Directory.CreateDirectory(LangDir);
            var strings = new Dictionary<string, object>();
            foreach (var row in Table) if (!strings.ContainsKey(row[0])) strings[row[0]] = row[1];
            var root = new Dictionary<string, object> { { "code", "xx" }, { "name", "My language" }, { "strings", strings } };
            var json = new JavaScriptSerializer().Serialize(root);
            // λίγη μορφοποίηση: μία φράση ανά γραμμή
            json = json.Replace("\",\"", "\",\n    \"").Replace("{\"code\"", "{\n  \"code\"").Replace("\"strings\":{", "\"strings\": {\n    ");
            json = System.Text.RegularExpressions.Regex.Replace(json, @"\\u([0-9a-fA-F]{4})", m =>
            {
                int ch = Convert.ToInt32(m.Groups[1].Value, 16);
                return ch < 0x20 || ch == 0x22 || ch == 0x5c ? m.Value : ((char)ch).ToString();
            });
            string path = Path.Combine(LangDir, "template.json");
            File.WriteAllText(path, json + "\n", new UTF8Encoding(false));
            return path;
        }
    }
}
