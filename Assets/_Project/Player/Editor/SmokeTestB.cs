using System.Collections.Generic;
using System.Linq;
using SGI.Player;
using SGI.Shared;
using SGI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Prueba automática de la parte B en modo Play (sin gafas ni teclado).
    /// Menú: SGI › B · Prueba automática (Play). Por línea de comandos: -executeMethod SGI.EditorTools.SmokeTestB.RunBatch
    /// Simula las manos escribiendo directamente en HandTracker y comprueba:
    /// disparo rápido, gore y manchas, rayo cargado, menú, daño al jugador y limpiar sala.
    /// Las dos pruebas usan Sandbox_A (la única escena); esta coloca sus propias dianas. La de integración: los poderes de B
    /// matan a los zombis de A, el GORE mancha la sala falsa y KillAll no deja sangre.
    /// </summary>
    [InitializeOnLoad]
    public static class SmokeTestB
    {
        const string Key = "SGI_SMOKE_B";
        const string BatchKey = "SGI_SMOKE_B_BATCH";
        const string IntegrationKey = "SGI_SMOKE_AB";
        const string ScenePath = "Assets/_Project/World/Scenes/Sandbox_A.unity"; // única escena del proyecto
        const string IntegrationScenePath = "Assets/_Project/World/Scenes/Sandbox_A.unity";

        static readonly List<string> s_Errors = new List<string>();
        static readonly List<string> s_Results = new List<string>();
        static int s_Step;
        static double s_StepStart;
        static int s_Shots, s_Beams, s_Kills;
        static Zombie s_Target;
        static bool s_Failed;

        static SmokeTestB()
        {
            if (SessionState.GetBool(Key, false))
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("SGI/B · Prueba automática (Play)", priority = 21)]
        public static void RunFromMenu() => Start(false);

        public static void RunBatch() => Start(true);

        [MenuItem("SGI/A+B · Prueba de integración (Play)", priority = 40)]
        public static void RunIntegrationFromMenu() => Start(false, true);

        public static void RunIntegrationBatch() => Start(true, true);

        static void Start(bool batch, bool integration = false)
        {
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            SessionState.SetBool(IntegrationKey, integration);
            EditorSceneManager.OpenScene(integration ? IntegrationScenePath : ScenePath);
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                s_Errors.Clear(); s_Results.Clear();
                s_Step = 0; s_Shots = 0; s_Beams = 0; s_Kills = 0; s_Failed = false; s_Target = null; s_UltKills = -1; s_ShieldChecked = false;
                s_StepStart = EditorApplication.timeSinceStartup;
                Application.logMessageReceived += OnLog;
                EditorApplication.update += Tick;
            }
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error)
                s_Errors.Add(msg.Split('\n')[0]);
        }

        static double Elapsed => EditorApplication.timeSinceStartup - s_StepStart;

        static void Next()
        {
            s_Step++;
            s_StepStart = EditorApplication.timeSinceStartup;
        }

        static void Check(string name, bool ok)
        {
            s_Results.Add((ok ? "OK    " : "FALLO ") + name);
            if (!ok) s_Failed = true;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var tracker = HandTracker.Instance;
            var detector = GestureDetector.Instance;
            var cam = Camera.main;
            var settings = GameSettings.Instance;

            // Las manos las escribe la prueba, no el simulador de teclado.
            var sim = Object.FindFirstObjectByType<HandSimulator>();
            if (sim != null) sim.enabled = false;
            if (tracker == null || detector == null || cam == null)
            {
                if (Elapsed > 5) { Check("Escena con HandTracker, GestureDetector y cámara", false); Finish(); }
                return;
            }

            Transform head = cam.transform;
            if (SessionState.GetBool(IntegrationKey, false)) { TickIntegration(tracker, detector, head, settings); return; }
            switch (s_Step)
            {
                case 0: // preparar
                {
                    // Sandbox_A no trae dianas: se colocan delante del jugador, como en la antigua Sandbox_B.
                    var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SandboxBBuilder.DummyPrefabPath);
                    if (dummyPrefab == null) { Check("Existe la diana de prueba " + SandboxBBuilder.DummyPrefabPath, false); Finish(); return; }
                    foreach (var local in new[] { new Vector3(-1f, 0f, 2.5f), new Vector3(0.4f, 0f, 3.5f), new Vector3(1.6f, 0f, 2.2f) })
                    {
                        Vector3 p = head.position + Flat(head.forward) * local.z + Flat(head.right) * local.x;
                        p.y = 0f;
                        Object.Instantiate(dummyPrefab, p, Quaternion.LookRotation(-Flat(head.forward)));
                    }
                }
                    Object.FindFirstObjectByType<QuickShot>().Fired += (_, __, ___) => s_Shots++;
                    Object.FindFirstObjectByType<ChargedBeam>().Fired += (_, __, ___) => s_Beams++;
                    settings.goreLevel = 3;
                    settings.quickShotAutoFire = false;
                    // Sin el panel de inicio delante: la mano apuntaría a sus botones y la pistola no dispara
                    if (GameFlow.Instance != null && GameFlow.Instance.StartPanel != null) GameFlow.Instance.StartPanel.Hide();
                    Next();
                    break;

                case 1: // pistola con el pulgar arriba
                    Gun(tracker.Right, head, thumbDown: false);
                    Relaxed(tracker.Left, head);
                    // En modo batch hay pocos frames por segundo: esperar al gesto (máximo 3 s).
                    bool gun = detector.GetPose(HandSide.Right) == HandPose.FingerGun;
                    if (gun || Elapsed > 3) { Check("Detecta la pistola", gun); Next(); }
                    break;

                case 2: // bajar el pulgar = disparo
                    Gun(tracker.Right, head, thumbDown: true);
                    if (Elapsed > 0.3) { Check("El pulgar dispara una bola", s_Shots >= 1); Next(); }
                    break;

                case 3: // matar una diana con gore 3
                {
                    Relaxed(tracker.Right, head);
                    var dummy = Object.FindObjectsByType<TargetDummy>(FindObjectsSortMode.None).First();
                    dummy.TakeDamage(new DamageInfo(9999, dummy.transform.position + Vector3.up, Vector3.forward, DamageSource.Debug));
                    Next();
                    break;
                }

                case 4:
                    Relaxed(tracker.Right, head);
                    if (Elapsed > 2.5)
                    {
                        int n = DecalManager.Instance != null ? DecalManager.Instance.ActiveCount : 0;
                        Check($"La sangre deja manchas en las superficies ({n} manchas, {GoreSystem.Instance.SplatsQueued} salpicaduras)", n >= 5);
                        Next();
                    }
                    break;

                case 5: // cargar el rayo
                    Charge(tracker.Left, head, -1, 0);
                    Charge(tracker.Right, head, 1, 0);
                    if (Elapsed > 1.0) { Check("Carga el rayo con las manos juntas", Object.FindFirstObjectByType<ChargedBeam>().IsCharging); Next(); }
                    break;

                case 6: // empujar
                {
                    float push = Mathf.Clamp01((float)Elapsed / 0.2f);
                    Charge(tracker.Left, head, -1, push);
                    Charge(tracker.Right, head, 1, push);
                    if (Elapsed > 0.5) { Check("Empujar dispara el rayo", s_Beams >= 1); Next(); }
                    break;
                }

                case 7: // abrir el menú mirando la palma izquierda
                {
                    Relaxed(tracker.Right, head);
                    PalmToFace(tracker.Left, head);
                    var menu = Object.FindFirstObjectByType<WristMenu>();
                    if (Elapsed > 0.8)
                    {
                        Check("El menú se abre al mirar la palma", menu.IsOpen);
                        Check("Con el menú abierto los poderes están desactivados (el pellizco no dispara)", !GameFlow.PowersEnabled);
                        // Pulsar todos los botones visibles una vez (tabs incluidas) para buscar errores
                        foreach (var b in menu.transform.Find("WristMenuPanel").GetComponentsInChildren<MenuButton>(true)) b.Press(); // solo los del menú
                        Next();
                    }
                    break;
                }

                case 8: // daño al jugador
                {
                    Relaxed(tracker.Left, head);
                    Object.FindFirstObjectByType<WristMenu>().Close(); // el botón Fijar pudo dejarlo abierto
                    Time.timeScale = 1f;
                    var ph = PlayerHealth.Instance;
                    float before = ph.Health;
                    ph.TakeDamage(new DamageInfo(20, head.position, Vector3.back, DamageSource.Debug));
                    Check("El jugador recibe daño", ph.Health < before);
                    GoreSystem.Instance.ClearRoom();
                    Next();
                    break;
                }

                case 9:
                    if (Elapsed > 1.5)
                    {
                        Check("Limpiar sala borra las manchas", DecalManager.Instance.ActiveCount == 0);
                        Check("Al cerrar el menú vuelven los poderes", !WristMenu.AnyOpen && GameFlow.PowersEnabled);
                        Next();
                    }
                    break;

                case 10: // escudo: puño izquierdo levantado; la derecha sigue libre para disparar
                {
                    LeftFist(tracker.Left, head);
                    var shield = Object.FindFirstObjectByType<EnergyShield>();
                    // El pulgar baja solo después de contar los disparos previos (en batch hay pocos fps)
                    Gun(tracker.Right, head, thumbDown: s_ShieldChecked && Elapsed > s_ShieldAt + 0.2);
                    if (Elapsed > 0.6 && !s_ShieldChecked)
                    {
                        s_ShieldChecked = true;
                        Check("El puño izquierdo levantado activa el escudo", shield.IsActive);
                        Check("El puño izquierdo no carga el rayo", !Object.FindFirstObjectByType<ChargedBeam>().IsCharging);
                        var ph = PlayerHealth.Instance;
                        float before = ph.Health;
                        // Golpe de un zombi que está delante: la dirección del golpe apunta hacia el jugador
                        ph.TakeDamage(new DamageInfo(20, head.position, -Flat(head.forward), DamageSource.Zombie));
                        Check("El escudo bloquea un golpe de delante", Mathf.Approximately(ph.Health, before));
                        s_ShotsBefore = s_Shots;
                        s_ShieldAt = Elapsed;
                    }
                    if (s_ShieldChecked && Elapsed > s_ShieldAt + 0.8)
                    {
                        Check($"Con el escudo puesto la mano derecha dispara ({s_Shots - s_ShotsBefore} disparos)", s_Shots > s_ShotsBefore && shield.IsActive);
                        Next();
                    }
                    break;
                }

                case 11: // soltar
                    Relaxed(tracker.Left, head);
                    Relaxed(tracker.Right, head);
                    if (Elapsed > 0.4)
                    {
                        Check("Al abrir el puño el escudo se apaga", !Object.FindFirstObjectByType<EnergyShield>().IsActive);
                        var u = Object.FindFirstObjectByType<UltimateAttack>();
                        u.Exploded += (_, __, k) => s_UltKills = k;
                        u.FillCharge();
                        s_DecalsBefore = DecalManager.Instance.ActiveCount;
                        Next();
                    }
                    break;

                case 12: // ataque definitivo: puño con la palma al cielo
                    Relaxed(tracker.Left, head);
                    FistUp(tracker.Right, head);
                    if (Elapsed > 1.2)
                    {
                        Check("Puño con la palma arriba acumula el ataque definitivo", Object.FindFirstObjectByType<UltimateAttack>().IsGathering);
                        Next();
                    }
                    break;

                case 13: // abrir la mano
                    OpenUp(tracker.Right, head);
                    if (Elapsed > 0.5)
                    {
                        var u = Object.FindFirstObjectByType<UltimateAttack>();
                        Check($"Abrir la mano: explosión que elimina dianas ({s_UltKills})", s_UltKills >= 1);
                        Check("La barra se vacía tras la explosión", u.Charge < 0.05f);
                        int n = DecalManager.Instance.ActiveCount;
                        Check($"La explosión deja quemaduras alrededor ({n - s_DecalsBefore})", n > s_DecalsBefore);
                        Finish();
                    }
                    break;
            }
        }

        static int s_UltKills = -1, s_DecalsBefore, s_ShotsBefore;
        static bool s_ShieldChecked;
        static double s_ShieldAt;

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

        static void LeftFist(HandState s, Transform head)
        {
            // Puño levantado delante del pecho, palma hacia el centro (ni arriba ni hacia la cara)
            Base(s, head.TransformPoint(-0.08f, -0.25f, 0.32f), head.right, head.up);
            Ext(s, 0.2f, 0f, 0f, 0f, 0f);
        }

        static void FistUp(HandState s, Transform head)
        {
            Base(s, head.TransformPoint(0.15f, -0.25f, 0.35f), Vector3.up, head.forward);
            Ext(s, 0.2f, 0f, 0f, 0f, 0f);
        }

        static void OpenUp(HandState s, Transform head)
        {
            Base(s, head.TransformPoint(0.15f, -0.25f, 0.35f), Vector3.up, head.forward);
            Ext(s, 1f, 1f, 1f, 1f, 1f);
        }

        static void OnZombieKilled(Vector3 p, Vector3 d) => s_Kills++;

        /// <summary>A+B: los poderes de B contra los zombis de A en la sala falsa de Sandbox_A.</summary>
        static void TickIntegration(HandTracker tracker, GestureDetector detector, Transform head, GameSettings settings)
        {
            switch (s_Step)
            {
                case 0: // preparar y hacer aparecer un zombi delante
                {
                    if (ZombieSpawner.Instance == null)
                    {
                        if (Elapsed > 5) { Check("Sandbox_A tiene ZombieSpawner", false); Finish(); }
                        return;
                    }
                    settings.goreLevel = 2;
                    settings.quickShotAutoFire = false;
                    if (GameFlow.Instance != null && GameFlow.Instance.StartPanel != null) GameFlow.Instance.StartPanel.Hide(); // sin panel delante
                    settings.aimAssist = true;
                    GameEvents.ZombieKilled -= OnZombieKilled;
                    GameEvents.ZombieKilled += OnZombieKilled;
                    Object.FindFirstObjectByType<QuickShot>().Fired += (_, __, ___) => s_Shots++;
                    Object.FindFirstObjectByType<ChargedBeam>().Fired += (_, __, ___) => s_Beams++;
                    s_Target = SpawnAhead(head, 3f);
                    Check("A: aparece un zombi delante", s_Target != null);
                    if (s_Target == null) { Finish(); return; }
                    Next();
                    break;
                }

                case 1: // disparar con la pistola de dedos hasta matarlo
                {
                    Relaxed(tracker.Left, head);
                    bool down = ((int)(Elapsed / 0.25)) % 2 == 1; // pulgar arriba/abajo cada 0,25 s
                    AimGun(tracker.Right, head, s_Target, down);
                    if (!s_Target.IsAlive || Elapsed > 8)
                    {
                        Check($"B mata al zombi de A con el disparo rápido ({s_Shots} disparos)", !s_Target.IsAlive && s_Kills == 1);
                        Next();
                    }
                    break;
                }

                case 2: // la sangre mancha la sala falsa
                    Relaxed(tracker.Right, head);
                    if (Elapsed > 2.5)
                    {
                        int n = DecalManager.Instance != null ? DecalManager.Instance.ActiveCount : 0;
                        Check($"El GORE mancha la sala de A ({n} manchas)", n > 0);
                        s_Target = SpawnAhead(head, 3f);
                        Next();
                    }
                    break;

                case 3: // esperar a que se levante y mirarlo
                    if (s_Target == null) { Check("A: aparece un segundo zombi", false); Finish(); return; }
                    LookAt(head, s_Target);
                    if (Elapsed > 1.0) Next();
                    break;

                case 4: // cargar el rayo
                    LookAt(head, s_Target);
                    Charge(tracker.Left, head, -1, 0);
                    Charge(tracker.Right, head, 1, 0);
                    if (Elapsed > 1.3) Next();
                    break;

                case 5: // empujar
                {
                    LookAt(head, s_Target);
                    float push = Mathf.Clamp01((float)Elapsed / 0.2f);
                    Charge(tracker.Left, head, -1, push);
                    Charge(tracker.Right, head, 1, push);
                    if (Elapsed > 0.6)
                    {
                        Check($"B mata al zombi de A con el rayo cargado ({s_Beams} rayos)", s_Beams >= 1 && !s_Target.IsAlive);
                        Next();
                    }
                    break;
                }

                case 6: // KillAll: sin sangre ni muerte contada
                {
                    Relaxed(tracker.Left, head);
                    Relaxed(tracker.Right, head);
                    if (Elapsed < 2.5) break; // dejar que termine el rayo y su sangre
                    GoreSystem.Instance.ClearRoom();
                    var z = SpawnAhead(head, 3f);
                    s_Kills = 0;
                    ZombieSpawner.KillAll();
                    Check("KillAll elimina al zombi", z != null && !z.IsAlive);
                    Check("KillAll no lanza ZombieKilled (no cuenta ni sangra)", s_Kills == 0);
                    Next();
                    break;
                }

                case 7:
                    if (Elapsed > 2.0)
                    {
                        int n = DecalManager.Instance.ActiveCount;
                        Check($"Tras limpiar y KillAll no hay manchas nuevas ({n})", n == 0);
                        GameEvents.ZombieKilled -= OnZombieKilled;
                        Finish();
                    }
                    break;
            }
        }

        static Zombie SpawnAhead(Transform head, float dist)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            return ZombieSpawner.Spawn(head.position + fwd * dist);
        }

        static Vector3 Chest(Zombie z) => z.transform.position + Vector3.up * z.Height * 0.6f;

        static void LookAt(Transform head, Zombie z)
        {
            if (z != null) head.rotation = Quaternion.LookRotation(Chest(z) - head.position);
        }

        static void AimGun(HandState s, Transform head, Zombie z, bool thumbDown)
        {
            Vector3 palm = head.TransformPoint(0.18f, -0.22f, 0.45f);
            Vector3 dir = (Chest(z) - (palm + head.forward * 0.12f)).normalized;
            Base(s, palm, -head.up, dir);
            Ext(s, 0.8f, 1f, 0f, 0f, 0f);
            s.thumbToIndexDistance = thumbDown ? 0.02f : 0.07f;
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            Check($"Sin errores en consola ({s_Errors.Count})", s_Errors.Count == 0);
            string title = SessionState.GetBool(IntegrationKey, false) ? "integración A+B" : "automática B";
            string report = $"[SGI] Prueba {title}:\n" + string.Join("\n", s_Results)
                            + (s_Errors.Count > 0 ? "\nErrores:\n" + string.Join("\n", s_Errors.Distinct().Take(15)) : "");
            Debug.Log(report);

            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            SessionState.SetBool(IntegrationKey, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(s_Failed ? 1 : 0);
            else EditorUtility.DisplayDialog("SGI · Prueba automática B", string.Join("\n", s_Results), "OK");
        }

        // ---------------------------------------------------------------- poses simuladas

        static void Base(HandState s, Vector3 palm, Vector3 normal, Vector3 fingerDir)
        {
            s.isTracked = true;
            s.hasJoints = false;
            s.palmPosition = palm;
            s.palmNormal = normal;
            s.palmRotation = Quaternion.LookRotation(fingerDir, -normal);
            s.wristPosition = palm - fingerDir * 0.07f;
            s.indexDirection = fingerDir;
            s.indexKnuckle = palm + fingerDir * 0.05f;
            s.indexTip = palm + fingerDir * 0.12f;
            s.pinchDistance = 0.09f;
            s.thumbToIndexDistance = 0.08f;
        }

        static void Ext(HandState s, float th, float ix, float mi, float ri, float li)
        {
            s.extension[0] = th; s.extension[1] = ix; s.extension[2] = mi; s.extension[3] = ri; s.extension[4] = li;
        }

        static void Gun(HandState s, Transform head, bool thumbDown)
        {
            Base(s, head.TransformPoint(0.18f, -0.22f, 0.45f), -head.up, head.forward);
            Ext(s, 0.8f, 1f, 0f, 0f, 0f);
            s.thumbToIndexDistance = thumbDown ? 0.02f : 0.07f;
        }

        static void Relaxed(HandState s, Transform head)
        {
            float side = s.side == HandSide.Left ? -1f : 1f;
            Base(s, head.TransformPoint(0.18f * side, -0.3f, 0.35f), -head.up, head.forward);
            Ext(s, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);
        }

        static void Charge(HandState s, Transform head, float side, float push)
        {
            Base(s, head.TransformPoint(0.045f * side, -0.18f, 0.32f + push * 0.35f), head.forward, head.up);
            Ext(s, 1f, 1f, 1f, 1f, 1f);
        }

        static void PalmToFace(HandState s, Transform head)
        {
            Vector3 palm = head.TransformPoint(-0.13f, -0.1f, 0.35f);
            Base(s, palm, (head.position - palm).normalized, head.up);
            Ext(s, 1f, 1f, 1f, 1f, 1f);
        }
    }
}
