using System.Collections.Generic;
using System.Linq;
using SGI.Player;
using SGI.Shared;
using SGI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace SGI.EditorTools
{
    /// <summary>
    /// Prueba automática de la semana 2 de A (A3 puerta y puntos, A4 portales, A5 avisos, A7 rutas)
    /// y del director de oleadas de B (B8), en la sala falsa de Sandbox_A.
    /// Menú: SGI › A · Prueba semana 2 (Play). Línea de comandos: -executeMethod SGI.EditorTools.SmokeTestW2.RunBatch
    /// </summary>
    [InitializeOnLoad]
    public static class SmokeTestW2
    {
        const string Key = "SGI_SMOKE_W2";
        const string BatchKey = "SGI_SMOKE_W2_BATCH";
        const string ScenePath = "Assets/_Project/World/Scenes/Sandbox_A.unity";

        static readonly List<string> s_Errors = new List<string>();
        static readonly List<string> s_Results = new List<string>();
        static int s_Step, s_Opening, s_Spawned, s_Waves, s_LastWave;
        static double s_StepStart;
        static bool s_Failed;
        static Zombie s_Zombie;
        static SpawnPoint s_Point;
        static float s_StartDist;
        // Ajustes que la prueba cambia y luego restaura
        static GameMode s_Mode; static float s_WaveDur, s_WaveBreak, s_Rate; static int s_Max, s_Portals; static bool s_Door;

        static SmokeTestW2()
        {
            if (SessionState.GetBool(Key, false))
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("SGI/A · Prueba semana 2 (Play)", priority = 12)]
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
            s_Step = 0; s_Opening = 0; s_Spawned = 0; s_Waves = 0; s_LastWave = 0; s_Failed = false; s_Zombie = null;
            s_StepStart = EditorApplication.timeSinceStartup;
            var s = GameSettings.Instance;
            s_Mode = s.mode; s_WaveDur = s.waveDuration; s_WaveBreak = s.waveBreak; s_Rate = s.zombiesPerSecond;
            s_Max = s.maxZombies; s_Portals = s.activePortals; s_Door = s.doorActive;
            Application.logMessageReceived += OnLog;
            GameEvents.PortalOpening += OnOpening;
            GameEvents.ZombieSpawned += OnSpawned;
            GameEvents.WaveStarted += OnWave;
            EditorApplication.update += Tick;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error) s_Errors.Add(msg.Split('\n')[0]);
        }

        static void OnOpening(Vector3 p) => s_Opening++;
        static void OnSpawned(GameObject go) { s_Spawned++; s_Zombie = go.GetComponent<Zombie>(); }
        static void OnWave(int w) { s_Waves++; s_LastWave = w; }

        static double Elapsed => EditorApplication.timeSinceStartup - s_StepStart;
        static void Next() { s_Step++; s_StepStart = EditorApplication.timeSinceStartup; }

        static void Check(string name, bool ok)
        {
            s_Results.Add((ok ? "OK    " : "FALLO ") + name);
            if (!ok) s_Failed = true;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var pm = PortalManager.Instance;
            var settings = GameSettings.Instance;
            var sim = Object.FindFirstObjectByType<HandSimulator>();
            if (sim != null) sim.enabled = false;

            switch (s_Step)
            {
                case 0: // A7: NavMesh de la sala
                    if (RoomNavMesh.IsReady || Elapsed > 8)
                    {
                        float area = RoomNavMesh.IsReady ? RoomNavMesh.WalkableArea() : 0f;
                        Check($"A7: NavMesh generada en tiempo real ({area:0.0} m² caminables)", RoomNavMesh.IsReady && area > 10f && area < 27.5f);
                        if (!RoomNavMesh.IsReady || pm == null) { Check("A: PortalManager en la escena", pm != null); Finish(); return; }
                        settings.activePortals = 2; settings.doorActive = true; settings.maxZombies = 10;
                        settings.NotifyChanged();
                        Next();
                    }
                    break;

                case 1: // A3: puntos de aparición
                {
                    int walls = pm.Candidates.Count(c => !c.isDoor);
                    Check($"A3: detecta la puerta como punto de aparición", pm.HasDoor);
                    Check($"A3: puntos en las paredes, sin muebles delante ({walls})", walls >= 4 && pm.Candidates.All(c => !BlockedByFurniture(c)));
                    Check($"A4: portales activos = 2 de pared + puerta ({pm.ActivePortalCount})", pm.ActivePortalCount == 3);

                    // A7: ruta de un lado a otro de la mesa (de -2.1 a -0.9 en x, de 1.2 a 1.8 en z)
                    var path = new NavMeshPath();
                    RoomNavMesh.TrySample(new Vector3(-1.5f, 0f, 2.4f), 1f, out Vector3 a);
                    RoomNavMesh.TrySample(new Vector3(-1.5f, 0f, 0.6f), 1f, out Vector3 b);
                    bool ok = NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                    Check($"A7: la ruta rodea la mesa ({path.corners.Length} puntos)", ok && path.corners.Length >= 3);
                    Next();
                    break;
                }

                case 2: // A5: pedir un zombi -> aviso
                {
                    s_Opening = 0; s_Spawned = 0;
                    bool req = PortalManager.RequestSpawn();
                    var warning = pm.ActivePortals.FirstOrDefault(p => p.Current == Portal.State.Warning);
                    Check("A5: el portal empieza a avisar (PortalOpening)", req && s_Opening == 1 && warning != null);
                    if (warning != null) s_Point = warning.Point;
                    Next();
                    break;
                }

                case 3: // durante el aviso no hay zombi; al terminar, sale
                    if (Elapsed < 2.5) { if (s_Spawned > 0) { Check("A5: el zombi no sale antes del aviso", false); Next(); } break; }
                    if (s_Spawned > 0 || Elapsed > 5)
                    {
                        Check("A4: tras el aviso sale un zombi del portal", s_Spawned == 1 && s_Zombie != null);
                        if (s_Zombie == null) { Finish(); return; }
                        float side = Vector3.Dot(s_Point.normal, s_Zombie.transform.position - s_Point.position);
                        Check($"A4: empieza detrás de la pared, con recorte ({side:0.00} m)", side < 0f && s_Zombie.Current == Zombie.State.Emerging);
                        Next();
                    }
                    break;

                case 4: // el zombi sale y entra en la sala
                    if (s_Zombie.Current == Zombie.State.Walking || s_Zombie.Current == Zombie.State.Attacking || Elapsed > 6)
                    {
                        float side = Vector3.Dot(s_Point.normal, s_Zombie.transform.position - s_Point.position);
                        Check($"A4: el zombi sale entero dentro de la sala ({side:0.00} m)", side > 0.2f && s_Zombie.Current != Zombie.State.Emerging);
                        s_StartDist = Flat(PlayerPos() - s_Zombie.transform.position);
                        Next();
                    }
                    break;

                case 5: // A7: camina por la ruta hacia el jugador
                    if (Elapsed > 2.0)
                    {
                        float d = Flat(PlayerPos() - s_Zombie.transform.position);
                        Check($"A7: el zombi sigue la ruta hacia el jugador ({s_StartDist:0.0} → {d:0.0} m)", d < s_StartDist - 0.5f && s_Zombie.HasPath);
                        ZombieSpawner.KillAll();
                        Next();
                    }
                    break;

                case 6: // A4: CloseAll (ataque definitivo)
                    GameEvents.RaiseUltimateTriggered(PlayerPos(), 4f);
                    Check("A4: el ataque definitivo cierra los portales", pm.IsClosed && !PortalManager.RequestSpawn());
                    Next();
                    break;

                case 7:
                    if (Elapsed > 5.5)
                    {
                        Check("A4: los portales se reabren después", !pm.IsClosed);
                        // A3: portal colocado a mano en la pared izquierda (x = -2.5, normal +x)
                        PortalManager.PlacePortal(new Pose(new Vector3(-2.5f, 1f, 0.5f), Quaternion.LookRotation(Vector3.right)));
                        bool manual = pm.ManualCount == 1 && pm.ActivePortals.Any(p => p.Point.isManual);
                        Check("A3: colocar un portal a mano (pellizco)", manual);
                        PortalManager.ClearManual();
                        Next();
                    }
                    break;

                case 8: // B8: modo oleadas cortas
                    settings.mode = GameMode.Waves; settings.waveDuration = 5f; settings.waveBreak = 1f;
                    settings.zombiesPerSecond = 1f; settings.startDifficulty = 2;
                    settings.NotifyChanged();
                    s_Waves = 0; s_Spawned = 0;
                    WaveDirector.Instance.StartGame();
                    Check("B8: empieza la oleada 1 (WaveStarted)", s_Waves == 1 && s_LastWave == 1 && WaveDirector.Instance.Running);
                    Next();
                    break;

                case 9:
                    if (s_LastWave >= 2 || Elapsed > 12)
                    {
                        Check($"B8: aparecen zombis por los portales durante la oleada ({s_Spawned})", s_Spawned >= 2);
                        Check($"B8: tras el descanso empieza la oleada 2 (dificultad {WaveDirector.Instance.Difficulty})",
                              s_LastWave == 2 && WaveDirector.Instance.Difficulty == 3);
                        // Dificultad 3: 2 portales + 1 extra (uno cada 2 niveles) + la puerta = 4
                        Check($"B8: la dificultad abre un portal más ({pm.ActivePortalCount} de 4)", pm.ActivePortalCount == 4);
                        WaveDirector.Instance.StopGame();
                        Next();
                    }
                    break;

                case 10:
                    if (Elapsed > 2.5)
                    {
                        Check("B8: parar la partida elimina a los zombis", ZombieSpawner.Instance.ActiveCount == 0 && !WaveDirector.Instance.Running);
                        Finish();
                    }
                    break;
            }
        }

        static bool BlockedByFurniture(SpawnPoint c)
        {
            int furniture = 1 << LayerMask.NameToLayer(Layers.Furniture);
            return Physics.CheckBox(c.position + c.normal * 0.55f + Vector3.up * 0.75f, new Vector3(0.3f, 0.6f, 0.35f),
                                    Quaternion.LookRotation(c.normal), furniture);
        }

        static Vector3 PlayerPos() => PlayerRef.Head != null ? PlayerRef.Head.position : Camera.main.transform.position;
        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            GameEvents.PortalOpening -= OnOpening;
            GameEvents.ZombieSpawned -= OnSpawned;
            GameEvents.WaveStarted -= OnWave;

            var s = GameSettings.Instance;
            s.mode = s_Mode; s.waveDuration = s_WaveDur; s.waveBreak = s_WaveBreak; s.zombiesPerSecond = s_Rate;
            s.maxZombies = s_Max; s.activePortals = s_Portals; s.doorActive = s_Door; s.startDifficulty = 1;

            Check($"Sin errores en consola ({s_Errors.Count})", s_Errors.Count == 0);
            string report = "[SGI] Prueba semana 2 (A3-A5, A7, B8):\n" + string.Join("\n", s_Results)
                            + (s_Errors.Count > 0 ? "\nErrores:\n" + string.Join("\n", s_Errors.Distinct().Take(15)) : "");
            Debug.Log(report);

            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(s_Failed ? 1 : 0);
            else EditorUtility.DisplayDialog("SGI · Prueba semana 2", string.Join("\n", s_Results), "OK");
        }
    }
}
