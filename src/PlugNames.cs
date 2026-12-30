// Известные плагины: группа и описание простыми словами, пока человек не попросил ИИ описать остальные.
using System;
using System.Collections.Generic;

namespace NeoRing
{
    static class PlugNames
    {
        static readonly string[] Rows = new string[]
        {
            "CLA-76|dyn|Быстрый компрессор: голос и барабаны плотнее и звонче",
            "CLA-2A|dyn|Медленный оптический компрессор: голос мягко ровнее и теплее",
            "CLA-3A|dyn|Оптический компрессор: пики тише, звук ровнее и чуть плотнее",
            "CLA Vocals|vocal|Цепочка для голоса: ровнее уровень, меньше шипения, плотнее подача",
            "CLA Guitars|guitar|Цепочка для гитары: плотнее атака и яснее середина",
            "CLA Bass|guitar|Цепочка для баса: плотнее низ, ровнее громкость, яснее атака",
            "CLA Drums|dyn|Цепочка для ударных: бочка и малый плотнее, комната громче",
            "CLA Effects|space|Эхо, хорус и пространство на дорожке",
            "CLA MixDown|master|Сумма плотнее и чуть громче, стерео шире",
            "API-550A|eq|Трёхполосный API: тембр шагами, звук плотнее и музыкальнее",
            "API-550B|eq|Четырёхполосный API: точнее правит частоты, тембр собраннее",
            "API-560|eq|Графический API на десять полос: быстро меняет тембр",
            "API-2500|dyn|Компрессор API: барабаны и микс склеиваются и становятся плотнее",
            "SSLEQ|eq|Эквалайзер SSL: яснее середина, привычный студийный тембр",
            "SSLComp|dyn|Компрессор шины SSL: микс склеивается и заметно дышит",
            "SSLGChannel|dyn|Канал SSL: фильтры, эквалайзер и компрессор на одной дорожке",
            "H-Delay|space|Задержка: от короткого эха до ритмических повторов",
            "H-Comp|dyn|Компрессор: ровнее уровень и плотнее атака",
            "H-EQ|eq|Эквалайзер: точно режет и поднимает выбранные полосы",
            "H-Reverb|space|Ревербератор: от короткой комнаты до длинного хвоста",
            "Waves Tune|vocal|Коррекция высоты по записи: ноты голоса попадают в строй",
            "Waves Tune Real-Time|vocal|Коррекция высоты сразу: голос сразу попадает в ноты",
            "Vocal Rider|vocal|Сам выравнивает громкость голоса по ходу фразы",
            "Bass Rider|guitar|Сам выравнивает громкость баса, удары ровнее",
            "DeEsser|vocal|Глушит резкое «с» и «ш», голос меньше шипит",
            "Sibilance|vocal|Мягко гасит свистящие согласные, речь спокойнее",
            "RVox|vocal|Простой компрессор голоса: одной ручкой голос ближе и ровнее",
            "RComp|dyn|Компрессор: динамика ровнее, звук чуть плотнее",
            "RBass|guitar|Добавляет басу низ и гармоники, он слышнее на малых колонках",
            "RVerb|space|Ревербератор: комната или зал вокруг источника",
            "REQ|eq|Широкие полки и колокола: тембр меняется мягко",
            "RDeEsser|vocal|Тише свист согласных, остальной голос почти тот же",
            "RAxx|dyn|Прижимает громкое и поднимает тихое, хорош для гитары и клавиш",
            "L1|master|Лимитер: микс громче, острые пики не перегружают звук",
            "L2|master|Лимитер с характером: громче и чуть плотнее, чем простой потолок",
            "L3|master|Многополосный лимитер: громче, полосы меньше давят друг друга",
            "C1 comp|dyn|Классический компрессор: динамика ровнее",
            "C1 gate|clean|Гейт: тишина и шум между звуками закрываются",
            "C4|dyn|Четыре полосы компрессии: низ, середина и верх сжимаются отдельно",
            "C6|dyn|Шесть полос: торчащая частота притихает, остальное почти не трогается",
            "Doubler2|vocal|Два чуть расстроенных дубля: голос шире",
            "Doubler4|vocal|Четыре дубля с расстройкой: звук как небольшой хор",
            "Reel ADT|vocal|Ленточный дубль: голос шире и теплее",
            "MetaFlanger|move|Фленджер: «летающий» звук, от лёгкого до сильного",
            "TrueVerb|space|Ранние отражения и хвост: источник встаёт в комнату",
            "Abbey Road Plates|space|Пластина Abbey Road: плотное блестящее эхо",
            "J37|tone|Лента Abbey Road: тепло, насыщение и лёгкое покачивание высоты",
            "Kramer Tape|tone|Ленточное насыщение: теплее, мягче верх, плотнее середина",
            "PuigChild 670|dyn|Ламповый Fairchild: густо и медленно склеивает голос или микс",
            "PuigTec|eq|Pultec: низ и верх одновременно, звук больше и открытее",
            "JJP-Vocals|vocal|Цепочка Пуга для голоса: плотнее и ближе к микрофону",
            "JJP-Guitars|guitar|Цепочка Пуга для гитары: яснее атака и середина",
            "Scheps 73|eq|Канал Neve: тёплый низ и открытый верх",
            "Scheps Omni Channel|dyn|Канал Шепса: фильтр, эквалайзер, компрессия и насыщение",
            "F6|dyn|Динамический эквалайзер: полоса сдаёт, только когда она торчит",
            "Q10|eq|Десять полос: точные вырезы и подъёмы тембра",
            "S1 Imager|master|Ширина стерео: звук становится уже или шире",
            "NS1|clean|Простой шумодав: фон между фразами тише",
            "X-Noise|clean|Снимает шипение дорожки, полезный сигнал остаётся",
            "X-Hum|clean|Убирает сетевой гул и его гармоники",
            "MaxxBass|tone|Низ слышнее даже на маленьких колонках",
            "Vitamin|tone|Добавляет яркости и воздуха по полосам",
            "PAZ|meter|Спектр, стерео и уровень: видно, где энергия",
            "WLM|meter|Громкость и пики: насколько микс громкий для эфира",
            "NLS|tone|Сумма консолей: дорожки чуть отличаются теплом и окраской",
            "FabFilter Pro-Q 3|eq|Прозрачный эквалайзер: слышно выбранную полосу, звук остаётся чистым",
            "FabFilter Pro-C 2|dyn|Чистый компрессор: от мягкого выравнивания до жёсткой атаки",
            "FabFilter Pro-L 2|master|Прозрачный лимитер: микс громче, пики у потолка",
            "FabFilter Pro-R|space|Ровный ревербератор: пространство без сильной окраски хвоста",
            "ValhallaRoom|space|Комната или зал: естественный хвост, источник остаётся на месте",
            "ValhallaVintageVerb|space|Винтажный ревер: мягкий хвост, как у старых пластин и алгоритмов",
            "Auto-Tune|vocal|Коррекция высоты: от едва ровного голоса до жёстких ступенек",
            "Decapitator|tone|Насыщение: от тёплой ленты до жёсткого перегруза",
            "EchoBoy|space|Задержка с аналоговым характером: повторы теплее и грязнее сухих",
            "RX|clean|Ремонт записи: шум, щелчки и лишние звуки становятся тише"
        };

        static readonly Dictionary<string, PlugNote> Map;

        static readonly string[] Tails = new string[]
        {
            " Mono/Stereo",
            " Stereo",
            " Mono",
            " (m)",
            " (s)",
            " x64",
            " Live"
        };

        static PlugNames()
        {
            Map = new Dictionary<string, PlugNote>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Rows.Length; i++)
            {
                string row = Rows[i];
                int bar1 = row.IndexOf('|');
                int bar2 = row.IndexOf('|', bar1 + 1);
                PlugNote note = new PlugNote();
                note.Group = row.Substring(bar1 + 1, bar2 - bar1 - 1);
                note.About = row.Substring(bar2 + 1);
                Map[row.Substring(0, bar1)] = note;
            }
        }

        public static PlugNote Find(string name)
        {
            if (name == null) return null;
            string key = Clean(name);
            if (key.Length == 0) return null;

            PlugNote found;
            if (Map.TryGetValue(key, out found)) return Copy(found);

            string best = null;
            foreach (KeyValuePair<string, PlugNote> pair in Map)
            {
                string known = pair.Key;
                if (known.Length > key.Length) continue;
                if (!key.StartsWith(known, StringComparison.OrdinalIgnoreCase)) continue;
                if (key.Length > known.Length && key[known.Length] != ' ') continue;
                if (best == null || known.Length > best.Length) best = known;
            }
            if (best == null) return null;
            return Copy(Map[best]);
        }

        static PlugNote Copy(PlugNote src)
        {
            PlugNote copy = new PlugNote();
            copy.Group = src.Group;
            copy.About = src.About;
            copy.ByAi = src.ByAi;
            return copy;
        }

        static string Clean(string name)
        {
            string text = name.Trim();
            bool cut = true;
            while (cut)
            {
                cut = false;
                for (int i = 0; i < Tails.Length; i++)
                {
                    string tail = Tails[i];
                    if (text.Length < tail.Length) continue;
                    if (!text.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) continue;
                    text = text.Substring(0, text.Length - tail.Length).Trim();
                    cut = true;
                    break;
                }
            }
            return text;
        }
    }
}
