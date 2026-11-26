using UnityEngine;

namespace SGI.Player
{
    /// <summary>Texturas de los efectos de los poderes, generadas por código (sin archivos de imagen).</summary>
    public static class FxTextures
    {
        static Texture2D s_Hex, s_Ring, s_Arrow;

        /// <summary>Flecha (chevron) que apunta hacia +Y, para avisar de portales fuera de la vista.</summary>
        public static Texture2D Arrow => s_Arrow ??= MakeArrow(64);

        static Texture2D MakeArrow(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size; // v: 0 abajo, 1 arriba
                // Chevron: dos brazos en V invertida, con grosor
                float armY = 0.85f - Mathf.Abs(u) * 1.3f;
                float d = Mathf.Abs(v - armY);
                float a = Mathf.Clamp01((0.13f - d) * 30f) * (Mathf.Abs(u) < 0.45f ? 1f : 0f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "HudArrow", wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>
        /// Rejilla hexagonal para el escudo (se repite). Líneas brillantes y relleno tenue.
        /// </summary>
        public static Texture2D Hex => s_Hex ??= MakeHex(128);

        /// <summary>Anillo de onda expansiva (borde brillante y estela hacia dentro).</summary>
        public static Texture2D Ring => s_Ring ??= MakeRing(256);

        static Texture2D MakeHex(int size)
        {
            var px = new Color32[size * size];
            // Rejilla de hexágonos "pointy-top" que encaja en la textura (2 columnas × 2 filas de periodo)
            float w = size / 2f;                  // ancho de un hexágono
            float h = w / Mathf.Sqrt(3f) * 2f;    // alto
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // El periodo vertical (2 filas = 1,5·h) se estira a toda la textura para que se repita sin costura
                float d = HexEdgeDistance(x, y * (1.5f * h / size), w, h);
                float line = Mathf.Clamp01(1f - d / 0.9f); // líneas finas
                float a = Mathf.Max(line * 0.85f, 0.06f); // relleno casi transparente: se ve a través
                byte l = (byte)(Mathf.Lerp(0.6f, 1f, line) * 255);
                px[y * size + x] = new Color32(l, l, l, (byte)(a * 255));
            }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ShieldHex", wrapMode = TextureWrapMode.Repeat };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Distancia (en píxeles) al borde del hexágono más cercano.</summary>
        static float HexEdgeDistance(float px, float py, float w, float h)
        {
            // Coordenadas axiales aproximadas: se prueba el centro más cercano entre los vecinos
            float rowH = h * 0.75f;
            int row = Mathf.FloorToInt(py / rowH);
            float best = float.MaxValue, second = float.MaxValue;
            for (int r = row - 1; r <= row + 1; r++)
            {
                float offset = (r & 1) == 0 ? 0f : w * 0.5f;
                int col = Mathf.FloorToInt((px - offset) / w);
                for (int c = col - 1; c <= col + 1; c++)
                {
                    float cx = c * w + offset + w * 0.5f, cy = r * rowH + h * 0.5f;
                    float dd = (px - cx) * (px - cx) + (py - cy) * (py - cy);
                    if (dd < best) { second = best; best = dd; }
                    else if (dd < second) second = dd;
                }
            }
            // Cerca del borde, las distancias a los dos centros más próximos se parecen
            return (Mathf.Sqrt(second) - Mathf.Sqrt(best)) * 0.5f;
        }

        static Texture2D MakeRing(int size)
        {
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c; // 0 centro, 1 borde
                float edge = Mathf.Exp(-Mathf.Pow((r - 0.92f) / 0.035f, 2f));    // borde fino y brillante
                float trail = Mathf.Clamp01((r - 0.45f) / 0.47f) * (r < 0.95f ? 1f : 0f) * 0.35f;
                float a = Mathf.Clamp01(edge + trail);
                byte l = (byte)(Mathf.Lerp(0.7f, 1f, edge) * 255);
                px[y * size + x] = new Color32(l, l, l, (byte)(a * 255));
            }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ShockRing", wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>
        /// Malla curva para el escudo: un trozo de cilindro delante del jugador (arco y altura en metros).
        /// El origen está en el centro del cilindro; +Z hacia delante.
        /// </summary>
        public static Mesh ShieldMesh(float radius = 0.6f, float arcDegrees = 90f, float height = 0.8f, int segU = 18, int segV = 6)
        {
            var verts = new Vector3[(segU + 1) * (segV + 1)];
            var uvs = new Vector2[verts.Length];
            int i = 0;
            for (int v = 0; v <= segV; v++)
            for (int u = 0; u <= segU; u++, i++)
            {
                float fu = u / (float)segU, fv = v / (float)segV;
                float ang = Mathf.Lerp(-arcDegrees, arcDegrees, fu) * 0.5f * Mathf.Deg2Rad;
                // Ligera curvatura vertical para que parezca una cúpula
                float bulge = 1f - 0.12f * (2f * fv - 1f) * (2f * fv - 1f);
                verts[i] = new Vector3(Mathf.Sin(ang) * radius * bulge, (fv - 0.5f) * height, Mathf.Cos(ang) * radius * bulge);
                uvs[i] = new Vector2(fu * 4f, fv * 3f); // la rejilla se repite
            }
            var tris = new int[segU * segV * 6];
            int t = 0;
            for (int v = 0; v < segV; v++)
            for (int u = 0; u < segU; u++)
            {
                int a = v * (segU + 1) + u, b = a + 1, c = a + segU + 1, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
            var m = new Mesh { name = "ShieldArc", vertices = verts, uv = uvs, triangles = tris };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
