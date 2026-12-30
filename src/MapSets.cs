// Готовые наборы фигур для редактора игр. Каждая фигура набора: вид роль x y ширина высота цвет [ключ=число…], места от середины набора.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NeoRing
{
    class MapSet
    {
        public string Group, Name, Views; string[] raw;
        MapSet(string group, string views, string name, params string[] items) { Group = group; Views = views; Name = name; raw = items; }
        public bool For(string view) { return Views.Contains(view); }
        public List<MapItem> Items() { return raw.Select(One).ToList(); }
        static MapItem One(string s)
        {
            string[] p = s.Split(' '); Func<string, double> n = x => double.Parse(x, CultureInfo.InvariantCulture); var t = new MapItem { Id = MapItem.NewId(), S = p[0], Role = p[1], X = n(p[2]), Y = n(p[3]), W = n(p[4]), H = n(p[5]), C = "#" + p[6] };
            for (int i = 7; i < p.Length; i++) { string[] q = p[i].Split('='); double v = n(q[1]); switch (q[0]) { case "a": t.A = v; break; case "z": t.Z = v; break; case "t": t.T = v; break; case "dx": t.Dx = v; break; case "dy": t.Dy = v; break; case "sp": t.Sp = v; break; } } return t;
        }
        const string All = "side top 3d", Side = "side", Above = "top 3d", Solid = "3d";
        public static readonly MapSet[] Sets =
        {
            new MapSet("Фигуры", All, "Плита", "box wall 0 0 4 1 1C8FB0"), new MapSet("Фигуры", All, "Квадрат", "box wall 0 0 2 2 1C8FB0"), new MapSet("Фигуры", All, "Треугольник", "tri wall 0 0 2 2 9A8CFF"), new MapSet("Фигуры", All, "Уголок", "wedge wall 0 0 3 1.5 1C8FB0"),
            new MapSet("Фигуры", All, "Круг", "ball wall 0 0 2 2 FF7A4E"), new MapSet("Фигуры", All, "Шестиугольник", "hex wall 0 0 2 2 2FB38A"), new MapSet("Фигуры", All, "Звезда", "star decor 0 0 1.5 1.5 FFD34E"),
            new MapSet("Фигуры", Solid, "Горка", "ramp wall 0 0 5 3 2FB38A t=2"), new MapSet("Фигуры", Solid, "Колонна", "ball wall 0 0 1.2 1.2 9A8CFF t=5"), new MapSet("Фигуры", Solid, "Навес", "box wall 0 0 4 4 1C8FB0 z=3 t=.4"),

            new MapSet("Наборы", Side, "Лестница", "box wall -3 -1.5 1.5 1 1C8FB0", "box wall -1.5 -1 1.5 2 1C8FB0", "box wall 0 -.5 1.5 3 1C8FB0", "box wall 1.5 0 1.5 4 1C8FB0", "box wall 3 .5 1.5 5 1C8FB0"),
            new MapSet("Наборы", Side, "Горка с площадкой", "wedge wall -3 0 3 2 2FB38A", "box wall 0 0 3 2 2FB38A", "wedge wall 3 0 2 3 2FB38A a=90"),
            new MapSet("Наборы", Side, "Ступени в воздухе", "box wall -4 -2 2 .4 1C8FB0", "box wall -1 -.5 2 .4 1C8FB0", "box wall 2 1 2 .4 1C8FB0", "box wall 5 2.5 2 .4 1C8FB0"),
            new MapSet("Наборы", Side, "Пирамида ящиков", "box fall -1.05 -1 1 1 C98A4B", "box fall 0 -1 1 1 C98A4B", "box fall 1.05 -1 1 1 C98A4B", "box fall -.53 .01 1 1 D79A5B", "box fall .53 .01 1 1 D79A5B", "box fall 0 1.02 1 1 E5AA6B"),
            new MapSet("Наборы", Side, "Качели", "tri wall 0 -.5 1 1 9A8CFF", "box fall 0 .15 6 .25 C98A4B"),
            new MapSet("Наборы", Side, "Арка", "box wall -2 0 .8 4 6A7FA8", "box wall 2 0 .8 4 6A7FA8", "box wall 0 2.4 5.6 .8 8294BC"),
            new MapSet("Наборы", Side, "Домик", "box decor 0 0 4 3 6A4B7C", "tri decor 0 2.4 5 1.8 FF4FC3", "box decor -.9 .1 1 1 FFD34E", "box decor .9 -.55 1 1.9 2B1B3A"),
            new MapSet("Наборы", Above, "Комната", "box wall 0 4 9 .5 6A7FA8 t=3", "box wall -4.25 0 .5 7.5 6A7FA8 t=3", "box wall 4.25 0 .5 7.5 6A7FA8 t=3", "box wall -2.75 -4 3.5 .5 6A7FA8 t=3", "box wall 2.75 -4 3.5 .5 6A7FA8 t=3"),
            new MapSet("Наборы", Above, "Коридор", "box wall 0 1.5 10 .5 6A7FA8 t=3", "box wall 0 -1.5 10 .5 6A7FA8 t=3"), new MapSet("Наборы", Above, "Угол стены", "box wall 0 2 5 .5 6A7FA8 t=3", "box wall -2.25 -.5 .5 4.5 6A7FA8 t=3"),
            new MapSet("Наборы", Solid, "Ступени", "box wall -3 0 1 3 1C8FB0 t=.5", "box wall -2 0 1 3 1C8FB0 t=1", "box wall -1 0 1 3 1C8FB0 t=1.5", "box wall 0 0 1 3 1C8FB0 t=2", "box wall 1 0 1 3 1C8FB0 t=2.5", "box wall 3 0 3 3 2FA5C4 t=3"),
            new MapSet("Наборы", Solid, "Горка с площадкой", "ramp wall -3 0 4 3 2FB38A t=2", "box wall 0 0 2 3 2FB38A t=2", "ramp wall 3 0 4 3 2FB38A t=2 a=180"),
            new MapSet("Наборы", Solid, "Башня", "hex wall 0 0 4 4 6A7FA8 t=6", "hex wall 0 0 5 5 8294BC z=6 t=.6"), new MapSet("Наборы", Above, "Ящики", "box fall -.6 -.6 1 1 C98A4B", "box fall .6 -.6 1 1 D79A5B", "box fall 0 .6 1 1 E5AA6B a=20"),

            new MapSet("Движение", Side, "Лифт", "box move 0 0 3 .4 FF4FC3 dy=5 sp=2"), new MapSet("Движение", All, "Едет вбок", "box move 0 0 3 .5 FF4FC3 dx=6 sp=2.5"), new MapSet("Движение", All, "Батут", "box jump 0 0 2 .4 7CFF6B t=.4"), new MapSet("Движение", All, "Лёд", "box ice 0 0 5 .6 9FE8FF t=.3"),
            new MapSet("Движение", Solid, "Лифт", "box move 0 0 3 3 FF4FC3 t=.4 dx=0 dy=6 sp=2"), new MapSet("Движение", All, "Мяч", "ball fall 0 0 1 1 FF7A4E"), new MapSet("Движение", All, "Вода", "box water 0 0 6 3 2F7FFF t=1.5"),

            new MapSet("Игра", All, "Монета", "ball coin 0 0 .6 .6 FFD34E z=.5 t=.6"), new MapSet("Игра", All, "Ряд монет", "ball coin -2.4 0 .6 .6 FFD34E z=.5 t=.6", "ball coin -1.2 0 .6 .6 FFD34E z=.5 t=.6", "ball coin 0 0 .6 .6 FFD34E z=.5 t=.6", "ball coin 1.2 0 .6 .6 FFD34E z=.5 t=.6", "ball coin 2.4 0 .6 .6 FFD34E z=.5 t=.6"),
            new MapSet("Игра", Side, "Дуга монет", "ball coin -2.4 -1 .6 .6 FFD34E", "ball coin -1.4 .1 .6 .6 FFD34E", "ball coin 0 .6 .6 .6 FFD34E", "ball coin 1.4 .1 .6 .6 FFD34E", "ball coin 2.4 -1 .6 .6 FFD34E"),
            new MapSet("Игра", All, "Враг", "box foe 0 0 .9 .9 FF4D5E sp=1.5"), new MapSet("Игра", All, "Сторож", "hex foe 0 0 1 1 FF4D5E dx=5 sp=2"), new MapSet("Игра", Side, "Шипы", "tri hurt -1 0 1 1 FF4D5E", "tri hurt 0 0 1 1 FF4D5E", "tri hurt 1 0 1 1 FF4D5E"), new MapSet("Игра", Above, "Опасно", "box hurt 0 0 2 2 FF4D5E t=.3"), new MapSet("Игра", Side, "Выход", "box goal 0 0 1 3 7CFF6B"), new MapSet("Игра", Above, "Выход", "box goal 0 0 2 2 7CFF6B t=3"),

            new MapSet("Природа", Side, "Ёлка", "box decor 0 -1.5 .4 1 7A5230", "tri decor 0 -.4 2.4 1.6 1F8F5F", "tri decor 0 .5 1.9 1.4 27A36D", "tri decor 0 1.3 1.3 1.2 30B87C"), new MapSet("Природа", Side, "Дерево", "box decor 0 -1.2 .5 2.4 7A5230", "ball decor -.7 .5 1.8 1.8 27A36D", "ball decor .7 .5 1.8 1.8 27A36D", "ball decor 0 1.3 2 2 30B87C"),
            new MapSet("Природа", Side, "Облако", "ball decor -1.1 0 1.5 1.5 DDEBFF", "ball decor 0 .3 2 2 DDEBFF", "ball decor 1.2 0 1.6 1.6 DDEBFF"), new MapSet("Природа", All, "Камень", "hex wall 0 0 1.6 1.1 6F7C8C t=.9 a=8"),
            new MapSet("Природа", Above, "Дерево", "ball wall 0 0 .6 .6 7A5230 t=2", "ball decor 0 0 3 3 27A36D z=1.6 t=2.6"), new MapSet("Природа", Above, "Лесок", "ball wall -2.5 0 .6 .6 7A5230 t=2", "ball decor -2.5 0 3 3 27A36D z=1.6 t=2.6", "ball wall 1 1.8 .5 .5 7A5230 t=1.6", "ball decor 1 1.8 2.4 2.4 30B87C z=1.3 t=2.2", "ball wall 1.6 -1.8 .6 .6 7A5230 t=2.4", "ball decor 1.6 -1.8 2.8 2.8 1F8F5F z=2 t=2.8")
        };
        public static readonly string[] Groups = { "Фигуры", "Наборы", "Движение", "Игра", "Природа" };
    }
}
