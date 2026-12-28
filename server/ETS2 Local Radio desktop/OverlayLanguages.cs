using System;
using System.Collections.Generic;
using System.Resources;
using Newtonsoft.Json;

namespace ETS2_Local_Radio_server
{
    internal static class OverlayLanguages
    {
        private static readonly Dictionary<string,Dictionary<string,string>> Values=Load();
        private static Dictionary<string,Dictionary<string,string>> Load()
        {
            var rm=new ResourceManager("ETS2_Local_Radio_server.OverlayLanguages",typeof(OverlayLanguages).Assembly);
            return JsonConvert.DeserializeObject<Dictionary<string,Dictionary<string,string>>>((string)rm.GetObject("Translations"));
        }
        internal static string Get(string locale,string key,string fallback)
        {
            Dictionary<string,string> row;string value;
            if(Values.TryGetValue(locale??"",out row) && row.TryGetValue(key,out value))return value;
            var neutral=(locale??"").Split('-')[0];
            foreach(var pair in Values)if(pair.Key.StartsWith(neutral+"-",StringComparison.OrdinalIgnoreCase) && pair.Value.TryGetValue(key,out value))return value;
            return fallback;
        }
    }
}
