using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ETS2_Local_Radio_server
{
    class Language
    {
        internal const string Fallback = "en-GB";
        internal string Lang = Fallback;

        internal static string FromSystem(CultureInfo culture)
        {
            if (!Directory.Exists(NgData.LanguagesDirectory)) return Fallback;
            var available = Directory.EnumerateFiles(NgData.LanguagesDirectory, "*.json")
                .Select(Path.GetFileNameWithoutExtension).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
            // Prefer a supported Windows locale, then a regional variant of the same language or script.
            for (var candidate = culture; !String.IsNullOrEmpty(candidate.Name); candidate = candidate.Parent)
            {
                string exact = available.FirstOrDefault(name => String.Equals(name, candidate.Name, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;
                string variant = available.FirstOrDefault(name => name.StartsWith(candidate.Name + "-", StringComparison.OrdinalIgnoreCase));
                if (variant != null) return variant;
            }
            return Fallback;
        }

        public Language(string lang)
        {
            Lang = lang;
        }

        public dynamic GetFile()
        {
            return ReadLanguage()["server"];
        }

        public bool GetRTL()
        {
            var value = ReadLanguage()["rtl"];
            return value?.Type == JTokenType.Boolean && (bool)value;
        }

        private JObject ReadLanguage()
        {
            return JObject.Parse(File.ReadAllText(Path.Combine(NgData.LanguagesDirectory, Lang + ".json")));
        }
    }
}
