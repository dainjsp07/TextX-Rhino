using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace TextX.Integration
{
    /// <summary>
    /// Which letters a font can draw (Windows GDI). Rhino draws a letter its font does not have in a stand-in
    /// font (Arial), so a translation into Hebrew of text set in a font without Hebrew letters changed font
    /// and apparent size when printed. The print text keeps the drawing's font when it has the letters and
    /// otherwise takes the closest font that has them (or the one chosen in Settings).
    /// </summary>
    public static class FontCoverage
    {
        private static readonly Dictionary<string, bool> Cache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Sync = new object();

        /// <summary>True when <paramref name="face"/> is installed and draws every letter of <paramref name="text"/>.</summary>
        public static bool Covers(string face, string text)
        {
            if (string.IsNullOrWhiteSpace(face) || string.IsNullOrEmpty(text)) return true;
            var letters = new string(text.Where(char.IsLetter).Distinct().OrderBy(c => c).ToArray());
            if (letters.Length == 0) return true;
            string key = face + "\u0001" + letters;
            lock (Sync)
            {
                bool known;
                if (Cache.TryGetValue(key, out known)) return known;
                bool result = Check(face, letters);
                Cache[key] = result;
                return result;
            }
        }

        private static bool Check(string face, string letters)
        {
            IntPtr dc = IntPtr.Zero, font = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return true;
                font = CreateFontW(-100, 0, 0, 0, 400, 0, 0, 0, 1 /* DEFAULT_CHARSET */, 0, 0, 0, 0, face);
                if (font == IntPtr.Zero) return true;
                old = SelectObject(dc, font);
                // a font that is not installed is replaced silently: then nothing is known about it
                var name = new StringBuilder(64);
                GetTextFaceW(dc, name.Capacity, name);
                if (!string.Equals(name.ToString(), face, StringComparison.OrdinalIgnoreCase) && !face.StartsWith(name.ToString(), StringComparison.OrdinalIgnoreCase)) return true;
                var glyphs = new ushort[letters.Length];
                if (GetGlyphIndicesW(dc, letters, letters.Length, glyphs, 1 /* GGI_MARK_NONEXISTING_GLYPHS */) == uint.MaxValue) return true;
                return glyphs.All(g => g != 0xFFFF);
            }
            catch (Exception)
            {
                return true;
            }
            finally
            {
                if (old != IntPtr.Zero && dc != IntPtr.Zero) SelectObject(dc, old);
                if (font != IntPtr.Zero) DeleteObject(font);
                if (dc != IntPtr.Zero) DeleteDC(dc);
            }
        }

        private static readonly string[] Sans = { "Segoe UI", "Arial", "Tahoma", "Microsoft Sans Serif" };
        private static readonly string[] Serif = { "Times New Roman", "David", "FrankRuehl", "Narkisim" };
        private static readonly string[] Mono = { "Courier New", "Miriam Fixed" };

        /// <summary>
        /// The font to print <paramref name="text"/> in: <paramref name="face"/> itself when it has the letters,
        /// else the font chosen in Settings, else the installed font closest in kind (plain, serif, fixed).
        /// Null means "leave it to Rhino".
        /// </summary>
        public static string FaceFor(string face, string text, string chosen)
        {
            if (string.IsNullOrWhiteSpace(face) || Covers(face, text)) return face;
            if (!string.IsNullOrWhiteSpace(chosen) && Covers(chosen, text)) return chosen;
            var f = face.ToLowerInvariant();
            string[] kind = f.Contains("courier") || f.Contains("mono") || f.Contains("consol") || f.Contains("fixed") ? Mono
                : f.Contains("times") || f.Contains("roman") || f.Contains("garamond") || f.Contains("georgia") || f.Contains("cambria")
                  || f.Contains("book") || f.Contains("serif") && !f.Contains("sans") || f.Contains("bodoni") || f.Contains("palatino") ? Serif
                : Sans;
            return kind.Concat(Sans).FirstOrDefault(c => Covers(c, text) && Installed(c));
        }

        public static bool Installed(string face)
        {
            try { return Rhino.DocObjects.Font.AvailableFontFaceNames().Any(n => string.Equals(n, face, StringComparison.OrdinalIgnoreCase)); }
            catch (Exception) { return true; }
        }

        /// <summary>Installed fonts that draw Hebrew letters (for the choice in Settings).</summary>
        public static List<string> FontsWithHebrew()
        {
            try
            {
                return Rhino.DocObjects.Font.AvailableFontFaceNames().Where(n => !n.StartsWith("@")).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(n => Covers(n, "אבגדהוזחטיכלמנסעפצקרשת")).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception)
            {
                return new List<string>();
            }
        }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
            uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetTextFaceW(IntPtr hdc, int count, StringBuilder face);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetGlyphIndicesW(IntPtr hdc, string text, int count, [Out] ushort[] glyphs, uint flags);
    }
}
