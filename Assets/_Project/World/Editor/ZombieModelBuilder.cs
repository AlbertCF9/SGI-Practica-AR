using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Genera el modelo detallado del zombi: cada segmento del cuerpo (muslo, espinilla, torso, cabeza,
    /// mandíbula, brazo, antebrazo) es UNA malla hecha con piezas de pocos polígonos (elipsoides y cajas)
    /// y colores de vértice. Así hay mucho más detalle (manos con dedos y uñas, zapatos, dientes, pelo,
    /// ropa rota, heridas) con las mismas llamadas de dibujo que antes: un renderer por segmento.
    /// El color de vértice lo interpreta SGI/OccludableLit: alfa 1 piel, 0,66 camisa, 0,33 pantalón, 0 fijo.
    /// Las mallas se guardan en Assets/_Project/World/Meshes.
    /// </summary>
    public static class ZombieModelBuilder
    {
        public const string MeshDir = "Assets/_Project/World/Meshes";

        public struct Result
        {
            public Transform torso, head, jaw, armL, armR, forearmL, forearmR, legL, legR, shinL, shinR;
            public Transform torsoMesh;
            public MeshFilter headFilter, torsoFilter;
            public Mesh[] heads, torsos;
            public List<Renderer> bodyRenderers;
        }

        // ------------------------------------------------------------------ colores de las partes
        static Color Skin(float shade = 1f) => new Color(shade, shade, shade, 1f);
        static Color Shirt(float shade = 1f) => new Color(shade, shade, shade, 0.66f);
        static Color Pants(float shade = 1f) => new Color(shade, shade, shade, 0.33f);
        static Color Fixed(float r, float g, float b) => new Color(r, g, b, 0f);

        static readonly Color Blood = Fixed(0.34f, 0.03f, 0.03f);
        static readonly Color DarkBlood = Fixed(0.18f, 0.01f, 0.02f);
        static readonly Color Teeth = Fixed(0.8f, 0.76f, 0.58f);
        static readonly Color Bone = Fixed(0.86f, 0.82f, 0.7f);
        static readonly Color Hair = Fixed(0.1f, 0.085f, 0.07f);
        static readonly Color Socket = Fixed(0.07f, 0.04f, 0.04f);
        static readonly Color Shoe = Fixed(0.13f, 0.1f, 0.08f);
        static readonly Color Sole = Fixed(0.06f, 0.05f, 0.05f);
        static readonly Color Nail = Fixed(0.25f, 0.22f, 0.14f);
        static readonly Color Belt = Fixed(0.16f, 0.1f, 0.06f);

        /// <summary>Crea la jerarquía del modelo bajo rig con el material del cuerpo y el de los ojos.</summary>
        public static Result Build(Transform rig, Material body, Material eyes)
        {
            Directory.CreateDirectory(MeshDir);
            var r = new Result { bodyRenderers = new List<Renderer>() };

            // ---------------------------------------------------------- piernas (pivote en la cadera)
            r.legL = Pivot("LegL", rig, new Vector3(-0.1f, 0.8f, 0f));
            r.legR = Pivot("LegR", rig, new Vector3(0.1f, 0.8f, 0f));
            var thigh = Thigh();
            Attach(r, r.legL, "Mesh", Save(thigh, "Zombie_Thigh"), body);
            Attach(r, r.legR, "Mesh", Save(thigh, "Zombie_Thigh"), body);
            r.shinL = Pivot("ShinL", r.legL, new Vector3(0f, -0.4f, 0f));
            r.shinR = Pivot("ShinR", r.legR, new Vector3(0f, -0.4f, 0f));
            Attach(r, r.shinL, "Mesh", Save(Shin(-1f), "Zombie_ShinL"), body);
            Attach(r, r.shinR, "Mesh", Save(Shin(1f), "Zombie_ShinR"), body);

            // ---------------------------------------------------------- torso (pivote en la cintura)
            r.torso = Pivot("Torso", rig, new Vector3(0f, 0.8f, 0f));
            r.torsos = new[] { Save(Torso(0), "Zombie_Torso0"), Save(Torso(1), "Zombie_Torso1") };
            r.torsoFilter = Attach(r, r.torso, "Mesh", r.torsos[0], body);
            r.torsoMesh = r.torsoFilter.transform;

            // ---------------------------------------------------------- cabeza, mandíbula y ojos
            r.head = Pivot("Head", r.torso, new Vector3(0f, 0.6f, 0.04f));
            r.heads = new[] { Save(Head(0), "Zombie_Head0"), Save(Head(1), "Zombie_Head1"), Save(Head(2), "Zombie_Head2") };
            r.headFilter = Attach(r, r.head, "Mesh", r.heads[0], body);
            r.jaw = Pivot("Jaw", r.head, new Vector3(0f, 0.072f, 0.03f));
            Attach(r, r.jaw, "Mesh", Save(Jaw(), "Zombie_Jaw"), body);
            var eyeGo = new GameObject("Eyes");
            eyeGo.transform.SetParent(r.head, false);
            eyeGo.AddComponent<MeshFilter>().sharedMesh = Save(Eyes(), "Zombie_Eyes");
            var eyeR = eyeGo.AddComponent<MeshRenderer>();
            eyeR.sharedMaterial = eyes;
            eyeR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // ---------------------------------------------------------- brazos (pivote en el hombro)
            r.armL = Pivot("ArmL", r.torso, new Vector3(-0.235f, 0.5f, 0f));
            r.armR = Pivot("ArmR", r.torso, new Vector3(0.235f, 0.5f, 0f));
            Attach(r, r.armL, "Mesh", Save(UpperArm(-1f), "Zombie_UpperArmL"), body);
            Attach(r, r.armR, "Mesh", Save(UpperArm(1f), "Zombie_UpperArmR"), body);
            r.forearmL = Pivot("ForearmL", r.armL, new Vector3(0f, -0.29f, 0f));
            r.forearmR = Pivot("ForearmR", r.armR, new Vector3(0f, -0.29f, 0f));
            Attach(r, r.forearmL, "Mesh", Save(Forearm(-1f), "Zombie_ForearmL"), body);
            Attach(r, r.forearmR, "Mesh", Save(Forearm(1f), "Zombie_ForearmR"), body);

            AssetDatabase.SaveAssets();
            return r;
        }

        // ================================================================== segmentos

        static MeshBuilder Thigh()
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(0f, -0.04f, 0f), new Vector3(0.085f, 0.07f, 0.09f), Pants(0.95f));     // cadera
            m.Ellipsoid(new Vector3(0f, -0.2f, 0.005f), new Vector3(0.075f, 0.2f, 0.082f), Pants());
            m.Ellipsoid(new Vector3(0f, -0.39f, 0.01f), new Vector3(0.064f, 0.06f, 0.068f), Pants(0.9f));   // rodilla
            return m;
        }

        static MeshBuilder Shin(float side)
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(0f, -0.16f, 0f), new Vector3(0.06f, 0.19f, 0.066f), Pants());
            // Bajo del pantalón deshilachado
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + 0.4f;
                m.Box(new Vector3(Mathf.Cos(a) * 0.05f, -0.31f - (i % 2) * 0.02f, Mathf.Sin(a) * 0.052f),
                      new Vector3(0.045f, 0.05f, 0.012f), Pants(0.85f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 90f, 8f * side));
            }
            m.Ellipsoid(new Vector3(0f, -0.345f, 0f), new Vector3(0.034f, 0.045f, 0.036f), Skin(0.85f));   // tobillo
            m.Box(new Vector3(0.005f * side, -0.372f, 0.04f), new Vector3(0.1f, 0.06f, 0.2f), Shoe);          // zapato
            m.Ellipsoid(new Vector3(0.005f * side, -0.37f, 0.13f), new Vector3(0.05f, 0.032f, 0.04f), Shoe); // punta
            m.Box(new Vector3(0.005f * side, -0.4f, 0.045f), new Vector3(0.106f, 0.014f, 0.21f), Sole);
            return m;
        }

        static MeshBuilder Torso(int variant)
        {
            var m = new MeshBuilder();
            // Pelvis y cinturón
            m.Box(new Vector3(0f, 0.03f, 0f), new Vector3(0.31f, 0.14f, 0.19f), Pants());
            m.Box(new Vector3(0f, 0.1f, 0f), new Vector3(0.325f, 0.035f, 0.2f), Belt);
            m.Box(new Vector3(0f, 0.1f, 0.101f), new Vector3(0.04f, 0.03f, 0.008f), Fixed(0.45f, 0.4f, 0.3f)); // hebilla
            // Barriga y pecho (camisa)
            m.Ellipsoid(new Vector3(0f, 0.22f, 0.005f), new Vector3(0.155f, 0.14f, 0.1f), Shirt());
            m.Ellipsoid(new Vector3(0f, 0.4f, 0.01f), new Vector3(0.19f, 0.15f, 0.115f), Shirt());
            m.Box(new Vector3(0f, 0.42f, -0.01f), new Vector3(0.34f, 0.18f, 0.19f), Shirt(0.97f));
            // Hombros, cuello de la camisa y cuello
            m.Ellipsoid(new Vector3(-0.19f, 0.5f, 0f), new Vector3(0.075f, 0.065f, 0.075f), Shirt());
            m.Ellipsoid(new Vector3(0.19f, 0.5f, 0f), new Vector3(0.075f, 0.065f, 0.075f), Shirt());
            m.Box(new Vector3(0f, 0.53f, 0.015f), new Vector3(0.2f, 0.035f, 0.16f), Shirt(0.8f));
            m.Ellipsoid(new Vector3(0f, 0.57f, 0.03f), new Vector3(0.05f, 0.065f, 0.05f), Skin(0.9f), Quaternion.Euler(20f, 0f, 0f));
            // Botones
            for (int i = 0; i < 3; i++)
                m.Box(new Vector3(0f, 0.27f + i * 0.08f, 0.118f - i * 0.004f), new Vector3(0.014f, 0.014f, 0.006f), Fixed(0.7f, 0.68f, 0.6f));

            if (variant == 0)
            {
                // Mancha de sangre en el pecho con goteo
                m.Box(new Vector3(-0.08f, 0.42f, 0.122f), new Vector3(0.09f, 0.1f, 0.01f), Blood, Quaternion.Euler(0f, 0f, 12f));
                m.Box(new Vector3(-0.09f, 0.34f, 0.118f), new Vector3(0.02f, 0.08f, 0.008f), Blood);
                m.Box(new Vector3(-0.06f, 0.35f, 0.118f), new Vector3(0.015f, 0.05f, 0.008f), Blood);
                m.Box(new Vector3(0.11f, 0.2f, 0.1f), new Vector3(0.05f, 0.04f, 0.01f), DarkBlood, Quaternion.Euler(0f, 20f, -20f));
            }
            else
            {
                // Camisa rota: barriga con herida y costillas a la vista
                m.Box(new Vector3(0.05f, 0.21f, 0.1f), new Vector3(0.13f, 0.11f, 0.02f), Skin(0.8f));
                m.Box(new Vector3(0.05f, 0.21f, 0.109f), new Vector3(0.07f, 0.055f, 0.01f), Fixed(0.42f, 0.05f, 0.06f));
                m.Box(new Vector3(-0.07f, 0.4f, 0.12f), new Vector3(0.11f, 0.13f, 0.012f), DarkBlood);
                for (int i = 0; i < 3; i++)
                    m.Box(new Vector3(-0.07f, 0.36f + i * 0.04f, 0.127f), new Vector3(0.09f, 0.012f, 0.01f), Bone, Quaternion.Euler(0f, 0f, -6f));
                // Jirones colgando del bajo de la camisa
                for (int i = 0; i < 4; i++)
                    m.Box(new Vector3(-0.1f + i * 0.065f, 0.1f - (i % 2) * 0.025f, 0.1f), new Vector3(0.055f, 0.07f, 0.012f), Shirt(0.9f),
                          Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 14f : -10f)));
            }
            return m;
        }

        static MeshBuilder Head(int variant)
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(0f, 0.13f, 0f), new Vector3(0.108f, 0.125f, 0.115f), Skin());              // cráneo
            m.Ellipsoid(new Vector3(0f, 0.08f, 0.025f), new Vector3(0.085f, 0.06f, 0.085f), Skin(0.95f));       // pómulos
            m.Box(new Vector3(0f, 0.163f, 0.1f), new Vector3(0.165f, 0.03f, 0.04f), Skin(0.8f), Quaternion.Euler(-10f, 0f, 0f)); // ceja
            m.Ellipsoid(new Vector3(-0.045f, 0.137f, 0.094f), new Vector3(0.033f, 0.025f, 0.02f), Socket);       // cuencas
            m.Ellipsoid(new Vector3(0.045f, 0.137f, 0.094f), new Vector3(0.033f, 0.025f, 0.02f), Socket);
            m.Box(new Vector3(0f, 0.108f, 0.113f), new Vector3(0.026f, 0.04f, 0.03f), Skin(0.88f), Quaternion.Euler(-12f, 0f, 0f)); // nariz
            m.Box(new Vector3(0f, 0.066f, 0.088f), new Vector3(0.085f, 0.04f, 0.04f), Fixed(0.13f, 0.02f, 0.02f)); // boca
            m.Box(new Vector3(0f, 0.078f, 0.103f), new Vector3(0.075f, 0.015f, 0.012f), Teeth);                   // dientes
            m.Ellipsoid(new Vector3(0.111f, 0.125f, 0f), new Vector3(0.018f, 0.035f, 0.028f), Skin(0.9f));       // oreja derecha
            if (variant != 1)
                m.Ellipsoid(new Vector3(-0.111f, 0.125f, 0f), new Vector3(0.018f, 0.035f, 0.028f), Skin(0.9f));

            switch (variant)
            {
                case 0: // mechones de pelo corto
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i / 7f * Mathf.PI * 2f;
                        var p = new Vector3(Mathf.Cos(a) * 0.06f, 0.235f, Mathf.Sin(a) * 0.05f - 0.02f);
                        m.Box(p, new Vector3(0.05f, 0.03f, 0.05f), Hair, Quaternion.Euler(Mathf.Sin(a) * 25f, a * 50f, Mathf.Cos(a) * 25f));
                    }
                    break;
                case 1: // calvo con una herida abierta y sin oreja izquierda
                    m.Ellipsoid(new Vector3(0.055f, 0.215f, 0.04f), new Vector3(0.04f, 0.022f, 0.035f), DarkBlood);
                    m.Ellipsoid(new Vector3(0.05f, 0.222f, 0.04f), new Vector3(0.022f, 0.012f, 0.018f), Bone);
                    m.Ellipsoid(new Vector3(-0.106f, 0.125f, 0f), new Vector3(0.012f, 0.025f, 0.02f), DarkBlood);
                    m.Box(new Vector3(-0.1f, 0.09f, 0.02f), new Vector3(0.01f, 0.06f, 0.012f), Blood);
                    break;
                default: // pelo largo y sucio y sangre en la barbilla
                    m.Ellipsoid(new Vector3(0f, 0.2f, -0.02f), new Vector3(0.112f, 0.07f, 0.11f), Hair);
                    for (int i = 0; i < 9; i++)
                    {
                        float a = Mathf.Lerp(-2.4f, 2.4f, i / 8f);   // alrededor de la nuca y los lados
                        var p = new Vector3(Mathf.Sin(a) * 0.11f, 0.12f - (i % 3) * 0.02f, -Mathf.Cos(a) * 0.1f);
                        m.Box(p, new Vector3(0.03f, 0.13f, 0.012f), Hair, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, (i % 2 == 0 ? 6f : -5f)));
                    }
                    m.Box(new Vector3(0.02f, 0.045f, 0.105f), new Vector3(0.05f, 0.03f, 0.01f), Blood);
                    break;
            }
            return m;
        }

        static MeshBuilder Jaw()
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(0f, -0.025f, 0.035f), new Vector3(0.07f, 0.03f, 0.065f), Skin(0.92f));
            m.Box(new Vector3(0f, -0.005f, 0.083f), new Vector3(0.065f, 0.014f, 0.012f), Teeth);
            m.Box(new Vector3(0f, -0.012f, 0.06f), new Vector3(0.06f, 0.012f, 0.04f), Fixed(0.3f, 0.06f, 0.07f)); // lengua
            return m;
        }

        static MeshBuilder Eyes()
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(-0.045f, 0.137f, 0.108f), new Vector3(0.021f, 0.015f, 0.01f), Fixed(0f, 0f, 0f));
            m.Ellipsoid(new Vector3(0.045f, 0.137f, 0.108f), new Vector3(0.021f, 0.015f, 0.01f), Fixed(0f, 0f, 0f));
            return m;
        }

        static MeshBuilder UpperArm(float side)
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(0f, -0.07f, 0f), new Vector3(0.068f, 0.085f, 0.068f), Shirt());          // manga
            m.Box(new Vector3(0.02f * side, -0.15f, 0.04f), new Vector3(0.04f, 0.05f, 0.01f), Shirt(0.9f), Quaternion.Euler(0f, 30f * side, 15f));
            m.Ellipsoid(new Vector3(0f, -0.17f, 0f), new Vector3(0.045f, 0.13f, 0.046f), Skin());
            m.Ellipsoid(new Vector3(0f, -0.285f, 0f), new Vector3(0.042f, 0.04f, 0.042f), Skin(0.92f));     // codo
            if (side < 0f)
                m.Box(new Vector3(-0.04f, -0.2f, 0.01f), new Vector3(0.01f, 0.05f, 0.025f), Blood);           // arañazo
            return m;
        }

        static MeshBuilder Forearm(float side)
        {
            var m = new MeshBuilder();
            m.Ellipsoid(new Vector3(0f, -0.12f, 0f), new Vector3(0.04f, 0.13f, 0.041f), Skin());
            m.Ellipsoid(new Vector3(0f, -0.235f, 0f), new Vector3(0.03f, 0.025f, 0.028f), Skin(0.88f));     // muñeca
            // Mano: palma, cuatro dedos un poco curvados con uñas largas y pulgar
            m.Box(new Vector3(0f, -0.28f, 0.005f), new Vector3(0.075f, 0.075f, 0.03f), Skin(0.95f));
            for (int i = 0; i < 4; i++)
            {
                float x = -0.027f + i * 0.018f;
                float len = i == 1 || i == 2 ? 0.065f : 0.055f;
                var rot = Quaternion.Euler(-25f - i * 3f, 0f, (i - 1.5f) * 3f);
                Vector3 baseP = new Vector3(x, -0.316f, 0.012f);
                Vector3 mid = baseP + rot * new Vector3(0f, -len * 0.5f, 0f);
                m.Box(mid, new Vector3(0.015f, len, 0.017f), Skin(0.9f), rot);
                m.Box(baseP + rot * new Vector3(0f, -len - 0.008f, 0.002f), new Vector3(0.013f, 0.018f, 0.012f), Nail, rot);
            }
            var thumbRot = Quaternion.Euler(-30f, 0f, 35f * -side);
            m.Box(new Vector3(0.04f * -side, -0.285f, 0.02f), new Vector3(0.017f, 0.05f, 0.018f), Skin(0.9f), thumbRot);
            if (side > 0f)
                m.Box(new Vector3(0.03f, -0.1f, 0.03f), new Vector3(0.02f, 0.06f, 0.012f), DarkBlood, Quaternion.Euler(0f, 30f, 0f)); // mordisco
            return m;
        }

        // ================================================================== utilidades

        static Transform Pivot(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static MeshFilter Attach(Result r, Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            r.bodyRenderers.Add(mr);
            return mf;
        }

        static Mesh Save(MeshBuilder b, string name)
        {
            string path = MeshDir + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            b.WriteTo(mesh);
            mesh.name = name;
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Acumula piezas de pocos polígonos en una sola malla.</summary>
        class MeshBuilder
        {
            readonly List<Vector3> m_V = new List<Vector3>();
            readonly List<Vector3> m_N = new List<Vector3>();
            readonly List<Color> m_C = new List<Color>();
            readonly List<int> m_T = new List<int>();

            public void Ellipsoid(Vector3 c, Vector3 radii, Color col) => Ellipsoid(c, radii, col, Quaternion.identity);

            /// <summary>Elipsoide de 10 × 7 segmentos (~80 vértices).</summary>
            public void Ellipsoid(Vector3 c, Vector3 radii, Color col, Quaternion rot)
            {
                const int Lon = 10, Lat = 7;
                int start = m_V.Count;
                for (int y = 0; y <= Lat; y++)
                {
                    float v = (float)y / Lat * Mathf.PI;
                    for (int x = 0; x <= Lon; x++)
                    {
                        float u = (float)x / Lon * Mathf.PI * 2f;
                        var unit = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                        m_V.Add(c + rot * Vector3.Scale(unit, radii));
                        m_N.Add((rot * new Vector3(unit.x / radii.x, unit.y / radii.y, unit.z / radii.z)).normalized);
                        m_C.Add(col);
                    }
                }
                for (int y = 0; y < Lat; y++)
                    for (int x = 0; x < Lon; x++)
                    {
                        int a = start + y * (Lon + 1) + x, b = a + Lon + 1;
                        m_T.Add(a); m_T.Add(a + 1); m_T.Add(b);
                        m_T.Add(a + 1); m_T.Add(b + 1); m_T.Add(b);
                    }
            }

            public void Box(Vector3 c, Vector3 size, Color col) => Box(c, size, col, Quaternion.identity);

            public void Box(Vector3 c, Vector3 size, Color col, Quaternion rot)
            {
                Vector3 h = size * 0.5f;
                Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var n in normals)
                {
                    // Dos ejes del plano de la cara
                    Vector3 t1 = n.x != 0f ? Vector3.up : Vector3.right;
                    Vector3 t2 = Vector3.Cross(n, t1);
                    int start = m_V.Count;
                    for (int i = 0; i < 4; i++)
                    {
                        float s1 = (i == 0 || i == 3) ? -1f : 1f;
                        float s2 = (i < 2) ? -1f : 1f;
                        Vector3 p = n + t1 * s1 + t2 * s2;
                        m_V.Add(c + rot * Vector3.Scale(p, h));
                        m_N.Add(rot * n);
                        m_C.Add(col);
                    }
                    m_T.Add(start); m_T.Add(start + 1); m_T.Add(start + 2);
                    m_T.Add(start); m_T.Add(start + 2); m_T.Add(start + 3);
                }
            }

            public void WriteTo(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(m_V);
                mesh.SetNormals(m_N);
                mesh.SetColors(m_C);
                mesh.SetTriangles(m_T, 0);
                mesh.RecalculateBounds();
            }
        }
    }
}
