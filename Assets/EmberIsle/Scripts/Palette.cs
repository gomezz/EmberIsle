using UnityEngine;

namespace EmberIsle
{
    /// Every colour in the game comes from here: warm last light against cool dusk shadow.
    public static class Palette
    {
        public static readonly Color Sand = Hex("E3B98A");
        public static readonly Color Grass = Hex("8A9450");
        public static readonly Color Moss = Hex("56724A");
        public static readonly Color Pine = Hex("35594E");
        public static readonly Color Leaf = Hex("7F9A48");
        public static readonly Color Gold = Hex("D0963F");
        public static readonly Color Skin = Hex("EDBB93");
        public static readonly Color Rock = Hex("85727B");
        public static readonly Color Stone = Hex("B3A096");
        public static readonly Color Wood = Hex("74503C");
        public static readonly Color Water = Hex("2F6378");
        public static readonly Color Shallows = Hex("6FB5AC");
        public static readonly Color Cloak = Hex("B8483A");
        public static readonly Color Cream = Hex("F6E3C5");
        public static readonly Color Dusk = Hex("2B2A4A");
        public static readonly Color Ember = Hex("FFA63D");

        public static Color Alpha(Color c, float a) { c.a = a; return c; }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }
    }
}
