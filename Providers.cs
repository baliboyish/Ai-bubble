using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace MuseBubbleWin
{
    public sealed class Provider
    {
        public readonly string Id, Name, Url;
        public readonly Color Accent, GradStart, GradMid, GradEnd;

        Provider(string id, string name, string url, string accent, string g1, string g2, string g3)
        {
            Id = id; Name = name; Url = url;
            Accent = ColorTranslator.FromHtml(accent);
            GradStart = ColorTranslator.FromHtml(g1);
            GradMid = ColorTranslator.FromHtml(g2);
            GradEnd = ColorTranslator.FromHtml(g3);
        }

        public static readonly Provider[] All = {
            new Provider("chatgpt", "ChatGPT", "https://chatgpt.com/", "#18AC91", "#2AD8B4", "#18AC91", "#0E7D6F"),
            new Provider("claude",  "Claude",  "https://claude.ai/",   "#E58B61", "#F6B07B", "#E58B61", "#C95F42"),
            new Provider("gemini",  "Gemini",  "https://gemini.google.com/", "#4E82EE", "#56CCF2", "#4E82EE", "#9B72CF"),
            new Provider("muse",    "Muse",    "https://muse.ai/",     "#638AFF", "#96B0FF", "#638AFF", "#5E5CE6")
        };

        public static Provider Find(string id)
        {
            foreach (var p in All) if (p.Id == id) return p;
            // Tetap fallback eksplisit ke Muse agar perilaku pengguna lama tidak berubah.
            foreach (var p in All) if (p.Id == "muse") return p;
            return All[0];
        }
    }
    public sealed class ChatState
    { public bool Positioned,Pinned;public int X,Y,Width=440,Height=640; }
    public sealed class SettingsData
    {
        public int X=int.MinValue,Y=int.MinValue,Size=84;
        public double Opacity=1;
        public string Theme="dark",Selected="muse";
        public bool Hover=true;
        public int ChatWidth, ChatHeight;
        public string DictationHotkey = MuseBubbleWin.DictationHotkey.Default;
        public Dictionary<string,ChatState> Windows;
    }
    public sealed class Settings
    {
        public int X=int.MinValue,Y=int.MinValue,Size=84;
        public double Opacity=1;
        public string Theme="dark",Selected="muse";
        public bool Hover=true;
        public string DictationHotkey = MuseBubbleWin.DictationHotkey.Default;
        public Dictionary<string,ChatState> Windows=new Dictionary<string,ChatState>();
        public Size ChatSize = new Size(440, 640);
        public readonly string Folder;
        public Settings():this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"AIBubbleWin")) {}
        public Settings(string folder) { Folder=folder; }
        public ChatState Window(string id)
        {
            ChatState state;
            if(!Windows.TryGetValue(id,out state)||state==null) Windows[id]=state=new ChatState();
            return state;
        }
        public void Load()
        {
            string file=Path.Combine(Folder,"settings.json");
            if(!File.Exists(file))return;
            try {
                var d=new JavaScriptSerializer().Deserialize<SettingsData>(File.ReadAllText(file));
                if(d==null)return;
                X=d.X;Y=d.Y;Size=Math.Max(56,Math.Min(160,d.Size));
                Opacity=Double.IsNaN(d.Opacity)?1:Math.Max(.5,Math.Min(1,d.Opacity));
                Theme=d.Theme=="light"?"light":"dark";Selected=Provider.Find(d.Selected).Id;
                Hover=d.Hover;Windows=d.Windows??new Dictionary<string,ChatState>();
                var legacy = Window(Selected);
                ChatSize = new Size(
                    Math.Max(360, Math.Min(5000, d.ChatWidth > 0 ? d.ChatWidth : legacy.Width)),
                    Math.Max(460, Math.Min(5000, d.ChatHeight > 0 ? d.ChatHeight : legacy.Height)));
                DictationHotkey = MuseBubbleWin.DictationHotkey.Normalize(d.DictationHotkey);
            } catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }
        public void Save()
        {
            try {
                Directory.CreateDirectory(Folder);
                string file=Path.Combine(Folder,"settings.json"),tmp=file+".tmp";
                var data=new SettingsData { X=X,Y=Y,Size=Size,Opacity=Opacity,Theme=Theme,
                    Selected=Selected,Hover=Hover,Windows=Windows, ChatWidth=ChatSize.Width, ChatHeight=ChatSize.Height,
                    DictationHotkey=MuseBubbleWin.DictationHotkey.Normalize(DictationHotkey) };
                File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(data));
                if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            } catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }
    }
    public sealed class DragGesture
    {
        Point origin;bool moved;
        public bool Active { get;private set; }
        public void Begin(Point point) { origin=point;moved=false;Active=true; }
        public bool Move(Point point)
        {
            if(!Active)return false;
            Size threshold=SystemInformation.DragSize;
            if(Math.Abs(point.X-origin.X)>threshold.Width/2||Math.Abs(point.Y-origin.Y)>threshold.Height/2)moved=true;
            return moved;
        }
        public bool End() { bool result=moved;Active=false;moved=false;return result; }
    }
    public static class DictationHotkey
    {
        public const string Default = "Ctrl+Space";
        public static readonly string[] Presets = { "Ctrl+Space", "Alt+V", "Ctrl+Shift+D", "Right Ctrl" };

        public static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Default;
            string trimmed = value.Trim();
            foreach (var preset in Presets)
                if (string.Equals(preset, trimmed, StringComparison.OrdinalIgnoreCase))
                    return preset;
            return Default;
        }

        public static bool MatchesKeyData(string configured, Keys keyData)
        {
            switch (Normalize(configured))
            {
                case "Ctrl+Space": return keyData == (Keys.Control | Keys.Space);
                case "Alt+V": return keyData == (Keys.Alt | Keys.V);
                case "Ctrl+Shift+D": return keyData == (Keys.Control | Keys.Shift | Keys.D);
                case "Right Ctrl": return (keyData & Keys.KeyCode) == Keys.RControlKey;
                default: return keyData == (Keys.Control | Keys.Space);
            }
        }

        public static bool MatchesAccelerator(string configured, uint virtualKey, bool ctrl, bool alt, bool shift)
        {
            switch (Normalize(configured))
            {
                case "Ctrl+Space": return ctrl && !alt && !shift && virtualKey == (uint)Keys.Space;
                case "Alt+V": return alt && !ctrl && !shift && virtualKey == (uint)Keys.V;
                case "Ctrl+Shift+D": return ctrl && shift && !alt && virtualKey == (uint)Keys.D;
                case "Right Ctrl": return !alt && !shift && virtualKey == (uint)Keys.RControlKey;
                default: return ctrl && !alt && !shift && virtualKey == (uint)Keys.Space;
            }
        }
    }

    public static class WindowGeometry
    {
        public static Rectangle Clamp(Rectangle b,Rectangle work)
        {
            int width=Math.Min(b.Width,work.Width),height=Math.Min(b.Height,work.Height);
            return new Rectangle(Math.Max(work.Left,Math.Min(b.X,work.Right-width)),
                Math.Max(work.Top,Math.Min(b.Y,work.Bottom-height)),width,height);
        }
    }
    internal static class BubbleArtwork
    {
        static Color[] GetNeonColors(Provider selected)
        {
            switch (selected.Id)
            {
                case "claude":
                    return new[] { Color.FromArgb(255, 152, 84), Color.FromArgb(217, 91, 56) };
                case "gemini":
                    return new[] {
                        Color.FromArgb(79, 195, 247),
                        Color.FromArgb(78, 130, 238),
                        Color.FromArgb(168, 85, 247),
                        Color.FromArgb(244, 114, 182)
                    };
                case "chatgpt":
                    return new[] { Color.FromArgb(236, 255, 250), Color.FromArgb(16, 196, 160) };
                default:
                    return new[] { Color.FromArgb(162, 184, 255), Color.FromArgb(91, 90, 247) };
            }
        }

        static Color Darken(Color c, float factor)
        {
            return Color.FromArgb(c.A,
                Math.Max(0, Math.Min(255, (int)(c.R * factor))),
                Math.Max(0, Math.Min(255, (int)(c.G * factor))),
                Math.Max(0, Math.Min(255, (int)(c.B * factor))));
        }

        static void FillNeonHalo(Graphics g, RectangleF halo, float radius, Color[] neon, int alpha)
        {
            int a = Math.Max(0, Math.Min(255, alpha));
            using (var path = AppleDrawing.Rounded(halo, radius))
            {
                if (neon.Length > 2)
                {
                    using (var fill = new LinearGradientBrush(halo, Color.FromArgb(a, neon[0]),
                        Color.FromArgb(a, neon[neon.Length - 1]), 135f))
                    {
                        var colors = new Color[neon.Length];
                        var positions = new float[neon.Length];
                        for (int i = 0; i < neon.Length; i++)
                        {
                            colors[i] = Color.FromArgb(a, neon[i]);
                            positions[i] = i / (float)(neon.Length - 1);
                        }
                        fill.InterpolationColors = new ColorBlend { Colors = colors, Positions = positions };
                        g.FillPath(fill, path);
                    }
                }
                else
                {
                    using (var fill = new LinearGradientBrush(halo, Color.FromArgb(a, neon[0]),
                        Color.FromArgb(a, neon[1]), 135f))
                        g.FillPath(fill, path);
                }
            }
        }

        internal static Bitmap Render(int size, Provider selected, bool light, float flipAngle = 0f, float glowPulse = 0f)
        {
            if (selected == null) selected = Provider.Find("muse");
            float pulse = Math.Max(0f, Math.Min(1f, glowPulse));
            float cos = (float)Math.Cos(flipAngle);
            float sin = (float)Math.Sin(flipAngle);
            float scaleX = Math.Abs(cos);
            float clampedScaleX = Math.Max(0.06f, scaleX);
            float edgeFactor = Math.Abs(sin);

            var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                var body = new RectangleF(size * .10f, size * .08f, size * .80f, size * .80f);
                float cx = body.X + body.Width / 2f;
                float cy = body.Y + body.Height / 2f;
                float corner = body.Width * .31f;
                float faceWidth = Math.Max(2f, body.Width * clampedScaleX);
                var faceBody = new RectangleF(cx - faceWidth / 2f, body.Y, faceWidth, body.Height);
                float glowWidth = Math.Max(2f, body.Width * (0.55f + 0.45f * clampedScaleX));
                var glowBase = new RectangleF(cx - glowWidth / 2f, body.Y, glowWidth, body.Height);
                Color[] neon = GetNeonColors(selected);

                // 1. Ambient neon outer glow mengikuti warna brand provider aktif + pulse halus
                for (int pass = 6; pass >= 1; pass--)
                {
                    float spread = pass * size * (0.013f + pulse * 0.003f);
                    var halo = RectangleF.Inflate(glowBase, spread, spread);
                    halo.Offset(0, size * .026f);
                    int baseAlpha = light ? (7 + (6 - pass) * 3) : (11 + (6 - pass) * 5);
                    int boost = (int)(pulse * (light ? 14 : 22) * (7 - pass) / 6f);
                    FillNeonHalo(g, halo, corner + spread, neon, baseAlpha + boost);
                }

                // 2. Drop shadow tipis agar bubble terasa mengambang
                var drop = new RectangleF(faceBody.X, faceBody.Y + size * .038f, faceBody.Width, faceBody.Height);
                using (var path = AppleDrawing.Rounded(drop, corner))
                using (var shadow = new SolidBrush(Color.FromArgb(light ? 36 : 75, Color.Black)))
                    g.FillPath(shadow, path);

                // 2b. Tumpuk 3 layer tipis offset horizontal saat edge-on untuk kesan ketebalan 3D
                if (edgeFactor > 0.08f)
                {
                    float dir = sin >= 0f ? -1f : 1f;
                    float maxDepth = Math.Max(2.5f, size * 0.065f) * edgeFactor;
                    const int layers = 3;
                    for (int i = layers; i >= 1; i--)
                    {
                        float t = i / (float)layers;
                        float offsetX = dir * maxDepth * t;
                        var slice = new RectangleF(faceBody.X + offsetX, faceBody.Y, faceBody.Width, faceBody.Height);
                        float shade = 0.82f - t * 0.24f;
                        using (var path = AppleDrawing.Rounded(slice, corner))
                        using (var fill = new LinearGradientBrush(slice, Darken(selected.GradMid, shade),
                            Darken(selected.GradEnd, shade * 0.85f), 90f))
                            g.FillPath(fill, path);
                    }
                }

                // 3. Body gradien multi-tone
                using (var path = AppleDrawing.Rounded(faceBody, corner))
                {
                    using (var fill = new LinearGradientBrush(faceBody, selected.GradStart, selected.GradEnd, 135f))
                    {
                        var blend = new ColorBlend(3)
                        {
                            Colors = new[] { selected.GradStart, selected.GradMid, selected.GradEnd },
                            Positions = new[] { 0f, 0.52f, 1f }
                        };
                        fill.InterpolationColors = blend;
                        g.FillPath(fill, path);
                    }

                    // Specular glass highlight bagian atas
                    var state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    var highlight = new RectangleF(faceBody.X, faceBody.Y, faceBody.Width, faceBody.Height * .50f);
                    using (var shine = new LinearGradientBrush(highlight,
                        Color.FromArgb(88, Color.White),
                        Color.FromArgb(4, Color.White), 90f))
                        g.FillRectangle(shine, highlight);
                    g.Restore(state);

                    // Rim tipis bercahaya (sedikit lebih neon saat pulse aktif)
                    int rimAlpha = Math.Min(220, (light ? 120 : 88) + (int)(pulse * 72));
                    Color rimColor = pulse > 0.05f ? Color.FromArgb(rimAlpha, neon[0]) : Color.FromArgb(rimAlpha, Color.White);
                    using (var rim = new Pen(rimColor, Math.Max(1f, size * .014f)))
                        g.DrawPath(rim, path);
                }

                // 4. Glyph vektor putih bersih di tengah sesuai provider aktif (skala horizontal saat flip)
                if (scaleX > 0.06f)
                {
                    float glyphScale = size / 44f;
                    AppleDrawing.DrawProviderGlyph(g, selected, Color.White, cx, cy, glyphScale, filledSparkle: true, scaleX: scaleX);
                }
            }
            return bitmap;
        }
    }
}