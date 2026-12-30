// Группы плагинов и описания: догадка по названию и ответ ИИ. Хранится в PluginNotes.json.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace NeoRing
{
    class PlugNote
    {
        public string Group = "other";
        public string About = "";
        public bool ByAi;
    }

    static class PlugGroups
    {
        public static readonly string[][] Groups = new string[][]
        {
            new string[] { "vocal", "Вокал" },
            new string[] { "guitar", "Гитара" },
            new string[] { "dyn", "Динамика" },
            new string[] { "eq", "Эквалайзер" },
            new string[] { "space", "Эхо и пространство" },
            new string[] { "tone", "Окраска и перегруз" },
            new string[] { "move", "Модуляция" },
            new string[] { "clean", "Чистка звука" },
            new string[] { "master", "Мастеринг" },
            new string[] { "meter", "Анализ" },
            new string[] { "other", "Другое" }
        };

        static readonly string[][] Words = new string[][]
        {
            new string[] { "vocal", "vocal" },
            new string[] { "vox", "vocal" },
            new string[] { "tune", "vocal" },
            new string[] { "guitar", "guitar" },
            new string[] { "amp", "guitar" },
            new string[] { "cab", "guitar" },
            new string[] { "comp", "dyn" },
            new string[] { "limiter", "dyn" },
            new string[] { "gate", "dyn" },
            new string[] { "eq", "eq" },
            new string[] { "verb", "space" },
            new string[] { "delay", "space" },
            new string[] { "echo", "space" },
            new string[] { "drive", "tone" },
            new string[] { "dist", "tone" },
            new string[] { "chorus", "move" },
            new string[] { "flang", "move" },
            new string[] { "phas", "move" },
            new string[] { "noise", "clean" },
            new string[] { "hum", "clean" },
            new string[] { "deess", "clean" },
            new string[] { "master", "master" },
            new string[] { "meter", "meter" },
            new string[] { "analyz", "meter" }
        };

        static readonly Encoding Utf8 = new UTF8Encoding(false);

        public static string Title(string key)
        {
            if (key != null)
            {
                string k = key.Trim().ToLowerInvariant();
                for (int i = 0; i < Groups.Length; i++)
                {
                    if (Groups[i][0] == k) return Groups[i][1];
                }
            }
            return "Другое";
        }

        public static PlugNote Guess(PlugInfo p)
        {
            PlugNote note = new PlugNote();
            if (p == null) return note;

            if (!string.IsNullOrEmpty(p.Name))
            {
                PlugNote known = PlugNames.Find(p.Name);
                if (known != null)
                {
                    note.Group = Canon(known.Group);
                    note.About = known.About == null ? "" : known.About;
                    note.ByAi = false;
                    return note;
                }
            }

            string byKind = GroupByKind(p.Kind);
            if (byKind != null) return Plain(byKind);

            string byWord = GroupByWords(p.Name);
            if (byWord == null) byWord = GroupByWords(p.Maker);
            if (byWord != null) return Plain(byWord);
            return note;
        }

        public static string Prompt(IList<PlugInfo> part)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Ниже звуковые плагины. Для каждого укажи группу и коротко, что он делает.");
            sb.AppendLine("Ответь только JSON-массивом, без пояснений и без текста вокруг:");
            sb.AppendLine("[{\"i\":0,\"group\":\"vocal\",\"about\":\"…\"}]");
            sb.AppendLine("Ключи групп:");
            for (int g = 0; g < Groups.Length; g++)
            {
                sb.Append(Groups[g][0]);
                sb.Append(" — ");
                sb.AppendLine(Groups[g][1]);
            }
            sb.AppendLine("Поле about — не длиннее 110 знаков. Если плагин неизвестен, поставь group \"other\" и about \"\". Не угадывай.");
            sb.AppendLine("Плагины, нумерация с 0. Поля: имя, автор, вид.");
            int n = part == null ? 0 : part.Count;
            for (int i = 0; i < n; i++)
            {
                PlugInfo p = part[i];
                string name = "";
                string maker = "";
                string kind = "";
                if (p != null)
                {
                    name = Clean(p.Name, 80);
                    maker = Clean(p.Maker, 80);
                    kind = Clean(p.Kind, 80);
                }
                sb.Append(i.ToString(CultureInfo.InvariantCulture));
                sb.Append(". ");
                sb.Append(name);
                sb.Append(" | ");
                sb.Append(maker);
                sb.Append(" | ");
                sb.AppendLine(kind);
            }
            return sb.ToString();
        }

        public static Dictionary<int, PlugNote> Parse(string answer, int count)
        {
            Dictionary<int, PlugNote> result = new Dictionary<int, PlugNote>();
            try
            {
                if (string.IsNullOrEmpty(answer) || count <= 0) return result;
                List<string> zones = Zones(answer);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                for (int z = 0; z < zones.Count; z++)
                {
                    string zone = zones[z];
                    int from = 0;
                    while (from < zone.Length)
                    {
                        int start = zone.IndexOf('[', from);
                        if (start < 0) break;
                        int end = EndArray(zone, start);
                        if (end < 0)
                        {
                            from = start + 1;
                            continue;
                        }
                        string json = Loose(zone.Substring(start, end - start + 1));
                        try
                        {
                            List<object> list = ser.Deserialize<List<object>>(json);
                            Take(result, list, count);
                        }
                        catch
                        {
                        }
                        from = end + 1;
                    }
                }
            }
            catch
            {
            }
            return result;
        }

        public static Dictionary<string, PlugNote> Load(string file)
        {
            Dictionary<string, PlugNote> empty = new Dictionary<string, PlugNote>();
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return empty;
                string text = File.ReadAllText(file, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(text)) return empty;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                Dictionary<string, PlugNote> data = ser.Deserialize<Dictionary<string, PlugNote>>(text);
                if (data == null) return empty;
                Dictionary<string, PlugNote> clean = new Dictionary<string, PlugNote>();
                foreach (KeyValuePair<string, PlugNote> pair in data)
                {
                    if (pair.Key == null || pair.Value == null) continue;
                    pair.Value.Group = Canon(pair.Value.Group);
                    if (pair.Value.About == null) pair.Value.About = "";
                    clean[pair.Key] = pair.Value;
                }
                return clean;
            }
            catch
            {
                return empty;
            }
        }

        public static void Save(string file, Dictionary<string, PlugNote> notes)
        {
            if (string.IsNullOrEmpty(file)) throw new ArgumentException("file");
            Dictionary<string, PlugNote> copy = new Dictionary<string, PlugNote>();
            if (notes != null)
            {
                foreach (KeyValuePair<string, PlugNote> pair in notes)
                {
                    if (pair.Key == null || pair.Value == null) continue;
                    PlugNote note = new PlugNote();
                    note.Group = Canon(pair.Value.Group);
                    note.About = pair.Value.About == null ? "" : pair.Value.About;
                    note.ByAi = pair.Value.ByAi;
                    copy[pair.Key] = note;
                }
            }
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            string json = ser.Serialize(copy);
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, json, Utf8);
                if (File.Exists(file)) File.Replace(tmp, file, null);
                else File.Move(tmp, file);
            }
            catch
            {
                try
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                catch
                {
                }
                throw;
            }
        }

        public static string Key(PlugInfo p)
        {
            if (p == null) return "";
            if (!string.IsNullOrEmpty(p.Id)) return p.Id;
            string name = p.Name == null ? "" : p.Name.ToLowerInvariant();
            string maker = p.Maker == null ? "" : p.Maker.ToLowerInvariant();
            return name + "|" + maker;
        }

        static PlugNote Plain(string group)
        {
            PlugNote note = new PlugNote();
            note.Group = group;
            note.About = AboutOf(group);
            note.ByAi = false;
            return note;
        }

        static string AboutOf(string group)
        {
            if (group == "vocal") return "Правит высоту и подачу голоса";
            if (group == "guitar") return "Делает звук гитары, усилителя и кабинета";
            if (group == "dyn") return "Выравнивает тихое и громкое";
            if (group == "eq") return "Меняет низ, середину и верх";
            if (group == "space") return "Добавляет эхо и пространство";
            if (group == "tone") return "Красит звук и добавляет перегруз";
            if (group == "move") return "Крутит и качает звук";
            if (group == "clean") return "Убирает шум, гул и шипение";
            if (group == "master") return "Доводит громкость и готовый микс";
            if (group == "meter") return "Показывает уровень и спектр";
            return "";
        }

        static string GroupByKind(string kind)
        {
            string k = Compact(kind);
            if (k.Length == 0) return null;
            if (k == "dynamics") return "dyn";
            if (k == "eq") return "eq";
            if (k == "reverb") return "space";
            if (k == "delay") return "space";
            if (k == "distortion") return "tone";
            if (k == "modulation") return "move";
            if (k == "restoration") return "clean";
            if (k == "mastering") return "master";
            if (k == "analyzer") return "meter";
            foreach (string part in k.Split('+', '-', ',', '|', '/')) // вид бывает составной: «Dynamics - Multiband», «Fx|EQ»
            {
                if (part.Length == 0 || part == k) continue;
                string g = GroupByKind(part);
                if (g != null) return g;
            }
            if (k == "spatial" || k == "surround" || k == "stereo") return "space";
            if (k == "guitar") return "guitar";
            if (k == "vocals" || k == "pitchshift") return "vocal";
            return null;
        }

        static string GroupByWords(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            for (int i = 0; i < Words.Length; i++)
            {
                if (HasStem(text, Words[i][0])) return Words[i][1];
            }
            return null;
        }

        // Слово целиком или с этого начала. Дефис и подчёркивание склеиваются во втором проходе, чтобы поймать de-ess.
        static bool HasStem(string text, string stem)
        {
            if (Hits(text, stem)) return true;
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '-' || c == '_' || c == '\'' || c == '\u2019') continue;
                sb.Append(c);
            }
            if (sb.Length == text.Length) return false;
            return Hits(sb.ToString(), stem);
        }

        static bool Hits(string text, string stem)
        {
            int n = text.Length;
            int m = stem.Length;
            int i = 0;
            while (i < n)
            {
                while (i < n && !char.IsLetterOrDigit(text[i])) i++;
                int start = i;
                while (i < n && char.IsLetterOrDigit(text[i])) i++;
                int len = i - start;
                if (len >= m && string.Compare(text, start, stem, 0, m, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;
            }
            return false;
        }

        static string Canon(string key)
        {
            if (string.IsNullOrEmpty(key)) return "other";
            string k = key.Trim().ToLowerInvariant();
            for (int i = 0; i < Groups.Length; i++)
            {
                if (Groups[i][0] == k) return Groups[i][0];
            }
            return "other";
        }

        static string Compact(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c)) continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        static string Clean(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || max <= 0) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (IsBad(c)) sb.Append(' ');
                else sb.Append(c);
            }
            string s = sb.ToString().Trim();
            if (s.Length <= max) return s;
            int n = max;
            if (n > 0 && char.IsHighSurrogate(s[n - 1])) n--;
            if (n <= 0) return "";
            return s.Substring(0, n).Trim();
        }

        static bool IsBad(char c)
        {
            return c == '\u2028' || c == '\u2029' || char.IsControl(c);
        }

        static List<string> Zones(string answer)
        {
            List<string> zones = new List<string>();
            int search = 0;
            while (search < answer.Length)
            {
                int fence = answer.IndexOf("```", search);
                if (fence < 0) break;
                int content = fence + 3;
                if (content + 4 <= answer.Length)
                {
                    string tag = answer.Substring(content, 4);
                    if (string.Equals(tag, "json", StringComparison.OrdinalIgnoreCase)) content += 4;
                }
                while (content < answer.Length && (answer[content] == ' ' || answer[content] == '\t')) content++;
                if (content < answer.Length && answer[content] == '\r') content++;
                if (content < answer.Length && answer[content] == '\n') content++;
                int close = answer.IndexOf("```", content);
                if (close < 0) break;
                zones.Add(answer.Substring(content, close - content));
                search = close + 3;
            }
            if (zones.Count == 0) zones.Add(answer);
            return zones;
        }

        static int EndArray(string text, int open)
        {
            int depth = 0;
            bool str = false;
            bool esc = false;
            for (int i = open; i < text.Length; i++)
            {
                char c = text[i];
                if (str)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') str = false;
                    continue;
                }
                if (c == '"')
                {
                    str = true;
                    continue;
                }
                if (c == '[') depth++;
                else if (c == ']')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        // Хвостовая запятая перед ] или } ломает разбор. В строках её не трогаем.
        static string Loose(string json)
        {
            StringBuilder sb = new StringBuilder(json.Length);
            bool str = false;
            bool esc = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (str)
                {
                    sb.Append(c);
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') str = false;
                    continue;
                }
                if (c == '"')
                {
                    str = true;
                    sb.Append(c);
                    continue;
                }
                if (c == ',')
                {
                    int j = i + 1;
                    while (j < json.Length && char.IsWhiteSpace(json[j])) j++;
                    if (j < json.Length && (json[j] == ']' || json[j] == '}')) continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        static void Take(Dictionary<int, PlugNote> result, List<object> list, int count)
        {
            if (list == null) return;
            for (int n = 0; n < list.Count; n++)
            {
                Dictionary<string, object> item = list[n] as Dictionary<string, object>;
                if (item == null) continue;
                int index;
                if (!TryIndex(Get(item, "i"), out index)) continue;
                if (index < 0 || index >= count) continue;
                PlugNote note = new PlugNote();
                note.Group = Canon(AsString(Get(item, "group")));
                note.About = Clean(AsString(Get(item, "about")), 160);
                note.ByAi = true;
                result[index] = note;
            }
        }

        static object Get(Dictionary<string, object> item, string key)
        {
            object raw;
            if (item.TryGetValue(key, out raw)) return raw;
            foreach (KeyValuePair<string, object> pair in item)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            }
            return null;
        }

        static string AsString(object raw)
        {
            if (raw == null) return "";
            string s = raw as string;
            if (s != null) return s;
            string text = Convert.ToString(raw, CultureInfo.InvariantCulture);
            if (text == null) return "";
            return text;
        }

        static bool TryIndex(object raw, out int index)
        {
            index = 0;
            if (raw == null) return false;
            if (raw is bool) return false;
            string s = raw as string;
            if (s != null)
                return int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
            try
            {
                decimal d = Convert.ToDecimal(raw, CultureInfo.InvariantCulture);
                if (d != decimal.Truncate(d)) return false;
                if (d < int.MinValue || d > int.MaxValue) return false;
                index = (int)d;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
