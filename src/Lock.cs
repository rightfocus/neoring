// Замок в середине кольца: круги рабочих областей и серверов остаются на своих местах на экране, где бы кольцо ни открыли и куда бы его ни потянули. Кнопки под кольцом всегда идут за ним. Лежит в RingLock.json рядом с программой.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace NeoRing
{
    class LockSpot { public double X, Y; } // доля ширины и высоты экрана: места подходят и другому экрану
    class LockWas { public int X, Y; public bool Placed; }
    class LockSet { public bool On; public Dictionary<string, LockSpot> At = new Dictionary<string, LockSpot>(); public Dictionary<string, LockWas> Was = new Dictionary<string, LockWas>(); public bool Card; public List<string> Loose = new List<string>(); } // Loose: сервисы, которым место до замка выбирала программа. Was: где круги стояли у кольца до замка; Card: карточку закрепили вместе со всем

    static class RingLock
    {
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "RingLock.json"); static LockSet now;
        public static LockSet Now
        {
            get
            {
                if (now != null) return now;
                try { if (File.Exists(FilePath)) { now = new JavaScriptSerializer().Deserialize<LockSet>(File.ReadAllText(FilePath, Encoding.UTF8)); if (now != null && (now.At == null || now.Was == null || now.Loose == null)) now = null; } } catch (Exception) { now = null; } // замок не прочитался: иконки просто встанут вокруг кольца
                return now ?? (now = new LockSet());
            }
        }
        public static bool On { get { return Now.On; } }
        public static LockSet Copy() { var j = new JavaScriptSerializer(); return j.Deserialize<LockSet>(j.Serialize(Now)); } public static void Set(LockSet l) { now = l; Save(); }
        public static void Save() { string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(Now), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); }
    }
}
