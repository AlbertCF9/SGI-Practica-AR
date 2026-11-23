using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Texturas de manchas generadas por código (sin archivos de imagen).
    /// Atlas 2x2 con 4 variantes de sangre y 4 de quemadura, y una textura de goteo.
    /// Son blancas/grises: el color lo pone el material (así cambia el color de la sangre al instante).
    /// </summary>
    public static class DecalTextures
    {
        public const int Cells = 2; // atlas 2x2

        public static Texture2D CreateBloodAtlas(int cell = 128, int seed = 7)
        {
            var rng = new System.Random(seed);
            int size = cell * Cells;
            var px = new Color32[size * size];
            for (int c = 0; c < Cells * Cells; c++)
                DrawSplat(px, size, (c % Cells) * cell, (c / Cells) * cell, cell, rng);
            return Make("BloodAtlas", size, px);
        }

        public static Texture2D CreateScorchAtlas(int cell = 128, int seed = 11)
        {
            var rng = new System.Random(seed);
            int size = cell * Cells;
            var px = new Color32[size * size];
            for (int c = 0; c < Cells * Cells; c++)
                DrawScorch(px, size, (c % Cells) * cell, (c / Cells) * cell, cell, rng);
            return Make("ScorchAtlas", size, px);
        }

        /// <summary>Goteo vertical: ancho arriba, se estrecha y acaba en gota.</summary>
        public static Texture2D CreateDrip(int w = 32, int h = 128)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = 1f - y / (float)(h - 1);              // 0 arriba, 1 abajo (la textura empieza abajo)
                float width = Mathf.Lerp(0.42f, 0.16f, v);
                float tipY = 0.88f;
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(x / (float)(w - 1) - 0.5f);
                    float a = Mathf.Clamp01((width - u) * 18f);
                    if (v > tipY)                                // gota redonda al final
                    {
                        float dy = (v - 0.94f) / 0.06f;
                        float r = Mathf.Sqrt(u * u * 16f + dy * dy);
                        a = Mathf.Clamp01((1f - r) * 6f);
                    }
                    byte l = (byte)(Mathf.Lerp(0.75f, 1f, u * 2f) * 255);
                    px[y * w + x] = new Color32(l, l, l, (byte)(a * 255));
                }
            }
            return Make("Drip", w, h, px);
        }

        static void DrawSplat(Color32[] px, int size, int ox, int oy, int cell, System.Random rng)
        {
            float cx = cell * 0.5f, cy = cell * 0.5f;
            float baseR = cell * 0.26f;
            // Borde irregular con varias ondas
            float[] amp = { R(rng, 0.08f, 0.18f), R(rng, 0.05f, 0.12f), R(rng, 0.03f, 0.08f) };
            int[] freq = { rng.Next(3, 6), rng.Next(6, 10), rng.Next(11, 17) };
            float[] ph = { R(rng, 0, 6.28f), R(rng, 0, 6.28f), R(rng, 0, 6.28f) };

            // Gotas satélite
            int drops = rng.Next(6, 12);
            var dx = new float[drops]; var dyy = new float[drops]; var dr = new float[drops];
            for (int i = 0; i < drops; i++)
            {
                float ang = R(rng, 0, 6.28f);
                float dist = R(rng, 0.32f, 0.47f) * cell;
                dx[i] = cx + Mathf.Cos(ang) * dist;
                dyy[i] = cy + Mathf.Sin(ang) * dist;
                dr[i] = R(rng, 0.015f, 0.045f) * cell;
            }

            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
            {
                float px0 = x - cx, py0 = y - cy;
                float ang = Mathf.Atan2(py0, px0);
                float r = Mathf.Sqrt(px0 * px0 + py0 * py0);
                float edge = baseR * (1f + amp[0] * Mathf.Sin(freq[0] * ang + ph[0])
                                          + amp[1] * Mathf.Sin(freq[1] * ang + ph[1])
                                          + amp[2] * Mathf.Sin(freq[2] * ang + ph[2]));
                float a = Mathf.Clamp01((edge - r) / 2.5f);

                for (int i = 0; i < drops; i++)
                {
                    float ddx = x - dx[i], ddy = y - dyy[i];
                    float d = Mathf.Sqrt(ddx * ddx + ddy * ddy);
                    a = Mathf.Max(a, Mathf.Clamp01((dr[i] - d) / 1.5f));
                }

                // Más oscuro en el centro (sangre más espesa)
                float l = Mathf.Lerp(0.65f, 1f, Mathf.Clamp01(r / (baseR * 1.2f)));
                Put(px, size, ox + x, oy + y, l, a);
            }
        }

        static void DrawScorch(Color32[] px, int size, int ox, int oy, int cell, System.Random rng)
        {
            float cx = cell * 0.5f, cy = cell * 0.5f;
            float baseR = cell * 0.42f;
            float a1 = R(rng, 0.06f, 0.14f), ph1 = R(rng, 0, 6.28f);
            int f1 = rng.Next(5, 9);
            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
            {
                float px0 = x - cx, py0 = y - cy;
                float r = Mathf.Sqrt(px0 * px0 + py0 * py0);
                float ang = Mathf.Atan2(py0, px0);
                float edge = baseR * (1f + a1 * Mathf.Sin(f1 * ang + ph1));
                float t = Mathf.Clamp01(r / edge);
                float noise = (float)rng.NextDouble() * 0.15f;
                float a = Mathf.Clamp01(Mathf.Pow(1f - t, 0.8f) * 1.1f - noise);
                // Centro casi negro, borde marrón
                float l = Mathf.Lerp(0.15f, 1f, t);
                Put(px, size, ox + x, oy + y, l, a);
            }
        }

        static void Put(Color32[] px, int size, int x, int y, float l, float a)
        {
            byte b = (byte)(Mathf.Clamp01(l) * 255);
            px[y * size + x] = new Color32(b, b, b, (byte)(Mathf.Clamp01(a) * 255));
        }

        static float R(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static Texture2D Make(string name, int size, Color32[] px) => Make(name, size, size, px);

        static Texture2D Make(string name, int w, int h, Color32[] px)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            tex.SetPixels32(px);
            tex.Apply(true, true); // sin copia en CPU
            return tex;
        }
    }
}
