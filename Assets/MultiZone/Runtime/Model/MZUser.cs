using System;
using UnityEngine;

namespace MultiZone
{
    /// <summary>One teammate: id, display name, role, and color.</summary>
    [Serializable]
    public class MZUser
    {
        public string id;
        public string name;
        public string role;
        public Color color;

        public MZUser() { }

        public MZUser(string id, string name, string role, Color color)
        {
            this.id = id;
            this.name = name;
            this.role = role;
            this.color = color;
        }

        /// <summary>First letter of the name, for member chips.</summary>
        public string Initial => string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
    }

    /// <summary>The color of each person.</summary>
    public static class MZPalette
    {
        public static readonly Color Alice = Hex("7A5AA6");
        // A lighter blue than the first version (2E5E8C), which nearly vanished on the ink background (about 2.3 to 1).
        public static readonly Color Bob = Hex("3F7CB8");
        public static readonly Color Carol = Hex("C98A1E");
        public static readonly Color Team = Hex("0E8C7F");
        // Leaf green, so a pair zone never shares a color with a person (amber is Carol's color).
        public static readonly Color Pair = Hex("5B9A3A");
        public static readonly Color Mediator = Hex("E0573A");
        /// <summary>The card fill. White text on it has about 5 to 1 contrast. The lighter coral stays for rings, underlines, and the legend.</summary>
        public static readonly Color MediatorFill = Hex("C2452B");
        public static readonly Color Ink = Hex("1B2430");
        public static readonly Color Slate = Hex("4A5568");
        public static readonly Color Muted = Hex("8A97A8");
        public static readonly Color Light = Hex("EEF2F5");
        public static readonly Color White = new Color(1f, 1f, 1f, 1f);

        /// <summary>Parses "RRGGBB" or "RRGGBBAA", with or without a leading '#'. Returns magenta on bad input.</summary>
        public static Color Hex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new Color(1f, 0f, 1f, 1f);
            if (hex[0] == '#') hex = hex.Substring(1);
            if (hex.Length != 6 && hex.Length != 8) return new Color(1f, 0f, 1f, 1f);
            try
            {
                byte r = Convert.ToByte(hex.Substring(0, 2), 16);
                byte g = Convert.ToByte(hex.Substring(2, 2), 16);
                byte b = Convert.ToByte(hex.Substring(4, 2), 16);
                byte a = hex.Length == 8 ? Convert.ToByte(hex.Substring(6, 2), 16) : (byte)255;
                return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
            }
            catch (FormatException)
            {
                return new Color(1f, 0f, 1f, 1f);
            }
        }
    }
}
