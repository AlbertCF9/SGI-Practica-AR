using System.Collections.Generic;
using System.Linq;
using SGI.Shared;
using SGI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Prueba automática de la semana 3 de A en la sala falsa de Sandbox_A:
    /// A9 (cuatro tipos), A8 (trepar, saltar, pasar por debajo, rodear y esconderse), A10 (shader), A13 (jefe)
    /// y el disparo con el zombi pegado a la mano.
    /// Menú: SGI › A · Prueba semana 3 (Play). Línea de comandos: -executeMethod SGI.EditorTools.SmokeTestW3.RunBatch
    /// La sala falsa: sofá en x 0,95–1,85 / z -0,1–1,7 (0,8 m de alto), mesa en x -2,1…-0,9 / z 1,2–1,8 (0,75 m)
    /// y estantería en x 2,1–2,5 / z 2,35–3,25 (1,8 m).
    /// </summary>
    [InitializeOnLoad]
    public static class SmokeTestW3
    {
        const string Key = "SGI_SMOKE_W3";
        const string BatchKey = "SGI_SMOKE_W3_BATCH";
        const string ScenePath = "Assets/_Project/World/Scenes/Sandbox_A.unity";

        static readonly List<string> s_Errors = new List<string>();
        static readonly List<string> s_Results = new List<string>();
        static int s_Step, s_Killed, s_BossDefeated;
        static float s_HealthBefore;
        static double s_StepStart;
        static bool s_Failed;
        static Zombie s_Zombie;
        static float s_PeakY;
        static bool s_SawCross, s_SawHiding;
        static CrossKind s_SawKind;
        static Transform s_Origin;
        static Vector3 s_OriginPos; static Quaternion s_OriginRot;
        static ZombieTypes s_PrevTypes; static float s_PrevSpeed;

        static SmokeTestW3()
        {
            if (SessionState.GetBool(Key, false))
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("SGI/A · Prueba semana 3 (Play)", priority = 13)]
        public static void RunFromMenu() => Start(false);

        public static void RunBatch() => Start(true);

        static void Start(bool batch)
        {
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            s_Errors.Clear(); s_Results.Clear();
            s_Step = 0; s_Killed = 0; s_Failed = false; s_Zombie = null;
            s_StepStart = EditorApplication.timeSinceStartup;
            Application.logMessageReceived += OnLog;
            GameEvents.ZombieKilled += (_, __) => s_Killed++;
            Zombie.BossDefeated += _ => s_BossDefeated++;
            EditorApplication.update += Tick;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (stack != null && stack.Contains("UnityEditor.Search")) return;
            if (type == LogType.Exception || type == LogType.Error) s_Errors.Add(msg.Split('\n')[0]);
        }

        static double Elapsed => EditorApplication.timeSinceStartup - s_StepStart;

        static void Next()
        {
            s_Step++;
            s_StepStart = EditorApplication.timeSinceStartup;
            s_PeakY = 0f; s_SawCross = false; s_SawHiding = false;
        }

        static void Check(string name, bool ok)
        {
            s_Results.Add((ok ? "OK    " : "FALLO ") + name);
            if (!ok) s_Failed = true;
        }

        /// <summary>Coloca la cabeza del jugador en esa posición mirando hacia yaw (grados).</summary>
        static void PlacePlayer(Camera cam, Vector3 head, float yaw)
        {
            if (s_Origin == null)
            {
                s_Origin = cam.transform.root;
                s_OriginPos = s_Origin.position; s_OriginRot = s_Origin.rotation;
            }
            s_Origin.rotation = Quaternion.Euler(0f, yaw, 0f);
            s_Origin.position += head - cam.transform.position;
        }

        static void Track()
        {
            if (s_Zombie == null) return;
            s_PeakY = Mathf.Max(s_PeakY, s_Zombie.transform.position.y);
            if (s_Zombie.Current == Zombie.State.Crossing) { s_SawCross = true; s_SawKind = s_Zombie.Cross; }
            if (s_Zombie.Current == Zombie.State.Hiding) s_SawHiding = true;
        }

        static Zombie SpawnFor(Vector3 pos, ZombieTypes type)
        {
            ZombieSpawner.KillAll();
            var z = ZombieSpawner.Spawn(pos, type);
            return z;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var settings = GameSettings.Instance;
            var cam = Camera.main;
            var spawner = ZombieSpawner.Instance;
            if (cam == null || spawner == null)
            {
                if (Elapsed > 5) { Check("Escena con cámara y ZombieSpawner", false); Finish(); }
                return;
            }
            Track();

            switch (s_Step)
            {
                case 0: // A9 · cada tipo con sus números
                {
                    s_PrevTypes = settings.allowedTypes; s_PrevSpeed = settings.zombieSpeed;
                    settings.zombieSpeed = 1f;
                    Zombie.HidingEnabled = false;
                    PlacePlayer(cam, new Vector3(0f, 1.6f, -1f), 0f);

                    var w = ZombieSpawner.Spawn(new Vector3(-2f, 0f, 3f), ZombieTypes.Walker);
                    var c = ZombieSpawner.Spawn(new Vector3(-1f, 0f, 3f), ZombieTypes.Climber);
                    var j = ZombieSpawner.Spawn(new Vector3(0f, 0f, 3f), ZombieTypes.Jumper);
                    var r = ZombieSpawner.Spawn(new Vector3(1f, 0f, 3f), ZombieTypes.Crawler);
                    Check("Tipos: aparecen los cuatro", w != null && c != null && j != null && r != null);
                    if (w == null || c == null || j == null || r == null) { Finish(); return; }
                    Check("Tipos: tipo correcto en cada uno",
                        w.Type == ZombieTypes.Walker && c.Type == ZombieTypes.Climber && j.Type == ZombieTypes.Jumper && r.Type == ZombieTypes.Crawler);
                    Check("Tipos: vida (50 / 60 / 35 / 40)",
                        Mathf.Approximately(w.MaxHealth, 50f) && Mathf.Approximately(c.MaxHealth, 60f)
                        && Mathf.Approximately(j.MaxHealth, 35f) && Mathf.Approximately(r.MaxHealth, 40f));
                    Check("Tipos: el saltador es el más rápido y el reptante el más lento",
                        j.Traits.speed > w.Traits.speed && w.Traits.speed > c.Traits.speed && c.Traits.speed > r.Traits.speed);
                    var cap = r.GetComponentInChildren<CapsuleCollider>();
                    var capW = w.GetComponentInChildren<CapsuleCollider>();
                    Check("Reptante: el colisionador está tumbado; el de los demás, de pie", cap.direction == 2 && capW.direction == 1);
                    Check("Tipos: cada uno tiene su color de contorno",
                        new[] { w.Traits.rim, c.Traits.rim, j.Traits.rim, r.Traits.rim }.Distinct().Count() == 4);

                    // Un tipo reutilizado vuelve a su colisionador normal
                    r.Kill();
                    Next();
                    break;
                }

                case 1: // A9 · elección al azar según los permitidos
                {
                    var seen = new HashSet<ZombieTypes>();
                    for (int i = 0; i < 400; i++) seen.Add(ZombieTraits.Pick(ZombieTypes.All));
                    Check("Elección al azar: salen los cuatro tipos", seen.Count == 4);
                    bool only = true;
                    for (int i = 0; i < 50; i++) only &= ZombieTraits.Pick(ZombieTypes.Crawler | ZombieTypes.Jumper) is ZombieTypes.Crawler or ZombieTypes.Jumper;
                    Check("Elección al azar: solo los permitidos", only);
                    Check("Elección al azar: ninguno permitido → caminante", ZombieTraits.Pick(ZombieTypes.None) == ZombieTypes.Walker);

                    settings.allowedTypes = ZombieTypes.Crawler;
                    ZombieSpawner.KillAll();
                    var z = ZombieSpawner.Spawn(new Vector3(0f, 0f, 3f));
                    Check("Ajustes del menú: solo reptantes", z != null && z.Type == ZombieTypes.Crawler);
                    settings.allowedTypes = s_PrevTypes;
                    Next();
                    break;
                }

                case 2: // A8 · el trepador cruza el sofá por encima
                {
                    if (Elapsed < 3.0) break; // deja morir a los anteriores
                    PlacePlayer(cam, new Vector3(-0.3f, 1.6f, 0.8f), 90f);
                    s_Zombie = SpawnFor(new Vector3(2.25f, 0f, 0.8f), ZombieTypes.Climber);
                    Check("Trepador: aparece", s_Zombie != null);
                    if (s_Zombie == null) { Finish(); return; }
                    Next();
                    break;
                }

                case 3:
                    if (s_Zombie.transform.position.x < 0.9f || Elapsed > 16)
                    {
                        Check("Trepador: cruza el sofá por encima (Climb)", s_SawCross && s_SawKind == CrossKind.Climb);
                        Check($"Trepador: sube a la altura del sofá ({s_PeakY:0.00} m)", s_PeakY > 0.6f && s_PeakY < 1.0f);
                        Check("Trepador: acaba al otro lado del sofá", s_Zombie.transform.position.x < 0.95f);
                        Check("Trepador: vuelve al suelo", Mathf.Abs(s_Zombie.transform.position.y - RoomModel.FloorY) < 0.15f || s_Zombie.Current == Zombie.State.Crossing);
                        Next();
                    }
                    break;

                case 4: // A8 · el saltador salta por encima
                {
                    if (Elapsed < 0.5) break;
                    PlacePlayer(cam, new Vector3(-0.3f, 1.6f, 0.8f), 90f);
                    s_Zombie = SpawnFor(new Vector3(2.25f, 0f, 0.8f), ZombieTypes.Jumper);
                    Check("Saltador: aparece", s_Zombie != null);
                    if (s_Zombie == null) { Finish(); return; }
                    Next();
                    break;
                }

                case 5:
                    if (s_Zombie.transform.position.x < 0.9f || Elapsed > 14)
                    {
                        Check("Saltador: salta el sofá (Jump)", s_SawCross && s_SawKind == CrossKind.Jump);
                        Check($"Saltador: el salto supera el sofá ({s_PeakY:0.00} m)", s_PeakY > 0.9f);
                        Check("Saltador: acaba al otro lado", s_Zombie.transform.position.x < 0.95f);
                        Next();
                    }
                    break;

                case 6: // A8 · el reptante rodea la mesa (ya no pasa por debajo)
                {
                    if (Elapsed < 0.5) break;
                    PlacePlayer(cam, new Vector3(-1.5f, 1.6f, -0.9f), 0f);
                    s_Zombie = SpawnFor(new Vector3(-1.5f, 0f, 3.3f), ZombieTypes.Crawler);
                    Check("Reptante: aparece", s_Zombie != null);
                    if (s_Zombie == null) { Finish(); return; }
                    Next();
                    break;
                }

                case 7:
                    if (s_Zombie.transform.position.z < 1.1f || Elapsed > 22)
                    {
                        Check("Reptante: no atraviesa la mesa por debajo, la rodea", !(s_SawCross && s_SawKind == CrossKind.Under));
                        Check($"Reptante: sigue pegado al suelo ({s_PeakY:0.00} m)", s_PeakY < 0.2f);
                        Check("Reptante: acaba al otro lado de la mesa", s_Zombie.transform.position.z < 1.15f);
                        Next();
                    }
                    break;

                case 8: // A8 · el caminante rodea el sofá, sin cruzarlo
                {
                    if (Elapsed < 0.5) break;
                    PlacePlayer(cam, new Vector3(-0.3f, 1.6f, 0.8f), 90f);
                    s_Zombie = SpawnFor(new Vector3(2.25f, 0f, 0.8f), ZombieTypes.Walker);
                    Check("Caminante: aparece", s_Zombie != null);
                    if (s_Zombie == null) { Finish(); return; }
                    Next();
                    break;
                }

                case 9:
                    if (Elapsed > 9)
                    {
                        Check("Caminante: no cruza los muebles", !s_SawCross && s_Zombie.Crossings == 0 && s_PeakY < 0.1f);
                        Check("Caminante: avanza hacia el jugador",
                            Vector3.Distance(Flat(s_Zombie.transform.position), Flat(cam.transform.position)) < 2.3f);
                        Next();
                    }
                    break;

                case 10: // A8 · esconderse detrás de la estantería
                {
                    if (Elapsed < 0.5) break;
                    Zombie.HidingEnabled = true;
                    Zombie.HideChance = 1f;
                    PlacePlayer(cam, new Vector3(2.3f, 1.6f, 3.9f), 180f);
                    s_Zombie = SpawnFor(new Vector3(2.0f, 0f, 1.0f), ZombieTypes.Walker);
                    Check("Escondite: aparece", s_Zombie != null);
                    if (s_Zombie == null) { Finish(); return; }
                    s_Zombie.DebugAllowHideNow();
                    Next();
                    break;
                }

                case 11:
                    if (s_SawHiding || Elapsed > 8)
                    {
                        Check("Escondite: el zombi se esconde cuando el jugador lo mira", s_SawHiding && s_Zombie.Hides >= 1);
                        Zombie.HidingEnabled = false;
                        Next();
                    }
                    break;

                case 12: // y vuelve a salir
                    if (s_Zombie.Current != Zombie.State.Hiding || Elapsed > 14)
                    {
                        Check("Escondite: vuelve a salir y persigue al jugador",
                            s_Zombie.Current == Zombie.State.Walking || s_Zombie.Current == Zombie.State.Attacking);
                        Next();
                    }
                    break;

                case 13: // daño y muerte de un reptante (el pecho está a ras de suelo)
                {
                    PlacePlayer(cam, new Vector3(0f, 1.6f, -1f), 0f);
                    var z = SpawnFor(new Vector3(0f, 0f, 3f), ZombieTypes.Crawler);
                    int before = s_Killed;
                    z.TakeDamage(new DamageInfo(25f, z.ChestPoint, Vector3.forward, DamageSource.QuickShot));
                    Check("Reptante: un disparo no lo mata (40 de vida)", z.IsAlive);
                    z.TakeDamage(new DamageInfo(25f, z.ChestPoint, Vector3.forward, DamageSource.QuickShot));
                    Check("Reptante: dos disparos lo matan y lanza ZombieKilled", !z.IsAlive && s_Killed == before + 1);
                    Check("Reptante: el pecho está cerca del suelo", z.ChestPoint.y < 0.6f);
                    s_Zombie = z;
                    Next();
                    break;
                }

                case 14: // A10 · shader
                {
                    var sh = Shader.Find("SGI/OccludableLit");
                    Check("Shader SGI/OccludableLit se compila", sh != null && sh.isSupported);
                    if (sh != null)
                    {
                        var m = new Material(sh);
                        Check("A10: tiene la transparencia de cerca", m.HasProperty("_NearStart") && m.HasProperty("_NearEnd") && m.HasProperty("_NearMinAlpha"));
                        Check("A10: tiene el pase del contorno tapado", m.FindPass("OccludedOutline") >= 0);
                        Check("Zombi: usa ese shader", s_Zombie != null && s_Zombie.GetComponentInChildren<Renderer>().sharedMaterial.shader == sh);
                        Object.Destroy(m);
                    }
                    Next();
                    break;
                }

                case 15: // A13 · jefe final
                {
                    PlacePlayer(cam, new Vector3(0f, 1.6f, -1f), 0f);
                    var normal = SpawnFor(new Vector3(-0.5f, 0f, 3f), ZombieTypes.Walker);
                    float normalMax = normal != null ? normal.MaxHealth : 0f, normalHeight = normal != null ? normal.Height : 0f;
                    var boss = SpawnFor(new Vector3(0.5f, 0f, 3f), ZombieTypes.Walker);
                    Check("A13: aparece un zombi para el jefe", boss != null);
                    if (boss == null) { Next(); break; }
                    boss.MakeBoss();
                    Check("A13: el jefe es más grande", boss.IsBoss && boss.transform.localScale.x > 1.4f && boss.Height > normalHeight * 1.25f);
                    Check("A13: tiene mucha más vida (x10)", boss.MaxHealth >= normalMax * 9.9f);
                    var bar = boss.GetComponent<BossHealthBar>();
                    Check("A13: lleva barra de vida", bar != null && bar.enabled);
                    int before = s_BossDefeated;
                    boss.TakeDamage(new DamageInfo(25f, boss.ChestPoint, Vector3.forward, DamageSource.QuickShot));
                    Check("A13: un disparo no lo mata", boss.IsAlive);
                    boss.TakeDamage(new DamageInfo(10000f, boss.ChestPoint, Vector3.forward, DamageSource.QuickShot));
                    Check("A13: al matarlo avisa de BossDefeated", !boss.IsAlive && s_BossDefeated == before + 1);
                    s_Zombie = boss;
                    Next();
                    break;
                }

                case 16: // espera a que el jefe se recicle y comprueba que un zombi reutilizado vuelve a ser normal
                    if (Elapsed > 3)
                    {
                        var z = SpawnFor(new Vector3(0f, 0f, 3f), ZombieTypes.Walker);
                        Check("A13: un zombi reutilizado no es jefe", z != null && !z.IsBoss && Mathf.Approximately(z.transform.localScale.x, 1f));
                        Next();
                    }
                    break;

                case 17: // B2 · disparo con el zombi pegado a la mano: la bola nace dentro de él y aun así le da
                {
                    PlacePlayer(cam, new Vector3(0f, 1.6f, -1f), 0f);
                    var z = SpawnFor(new Vector3(0f, 0f, 1.5f), ZombieTypes.Walker);
                    if (z == null) { Check("B2: aparece el zombi pegado", false); Next(); break; }
                    s_Zombie = z;
                    Next();
                    break;
                }

                case 18: // espera a que termine de salir del suelo y dispara desde dentro de su cuerpo
                    if (s_Zombie == null || !s_Zombie.IsAlive) { Check("B2: el zombi pegado sigue vivo", false); Next(); Next(); break; }
                    if (s_Zombie.RiseProgress >= 1f && Elapsed > 0.3)
                    {
                        s_HealthBefore = s_Zombie.Health;
                        var go = new GameObject("TestBolt");
                        go.transform.position = s_Zombie.ChestPoint - Vector3.forward * 0.12f; // dentro del cuerpo
                        var bolt = go.AddComponent<SGI.Player.EnergyBolt>();
                        bolt.Launch(Vector3.forward, 12f, 20f, Color.cyan, (b, hit) => Object.Destroy(b.gameObject));
                        Next();
                    }
                    else if (Elapsed > 8) { Check("B2: el zombi pegado termina de salir", false); Next(); Next(); }
                    break;

                case 19:
                    if (Elapsed > 0.5)
                    {
                        Check("B2: con el zombi pegado a la mano el disparo le da",
                            s_Zombie != null && (s_Zombie.Health < s_HealthBefore || !s_Zombie.IsAlive));
                        Next();
                    }
                    break;

                case 20:
                    if (Elapsed > 3) Finish();
                    break;
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            Zombie.HidingEnabled = true;
            Zombie.HideChance = 0.45f;
            var settings = GameSettings.Instance;
            if (settings != null) { settings.allowedTypes = s_PrevTypes == ZombieTypes.None ? ZombieTypes.All : s_PrevTypes; if (s_PrevSpeed > 0f) settings.zombieSpeed = s_PrevSpeed; }
            if (s_Origin != null) { s_Origin.SetPositionAndRotation(s_OriginPos, s_OriginRot); s_Origin = null; }
            Check($"Sin errores en consola ({s_Errors.Count})", s_Errors.Count == 0);
            string report = "[SGI] Prueba automática A (semana 3):\n" + string.Join("\n", s_Results)
                            + (s_Errors.Count > 0 ? "\nErrores:\n" + string.Join("\n", s_Errors.Distinct().Take(15)) : "");
            Debug.Log(report);

            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(s_Failed ? 1 : 0);
            else EditorUtility.DisplayDialog("SGI · Prueba semana 3", string.Join("\n", s_Results), "OK");
        }
    }
}
