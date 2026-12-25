using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace EmberIsle
{
    public enum RunState { Ready, Running, Paused, Won, Lost }

    /// The one owner of run state. Everything else listens to its events.
    public class GameLoop : MonoBehaviour
    {
        public static GameLoop Instance { get; private set; }
        static bool startImmediately;

        [Header("Tuning")]
        public float daylightSeconds = 270f;
        public float secondsPerEmber = 15f;
        public float beaconRadius = 5f;

        [Header("Scene")]
        public Transform player;
        public Transform beacon;

        public RunState State { get; private set; } = RunState.Ready;
        public float Daylight { get; private set; }
        public int Found { get; private set; }
        public int Total { get; private set; }
        public Ember[] Embers { get; private set; }
        public float RunTime { get; private set; }
        /// How many of this run's embers are on other islands.
        public int Offshore { get; private set; }

        // Kept apart from "BestTime", the record from when there was only one island.
        const string BestKey = "BestTimeIslands";
        /// Fastest win so far in seconds, or 0 before the first win.
        public float BestTime => PlayerPrefs.GetFloat(BestKey, 0f);
        public bool IsNewBest { get; private set; }
        public bool AllFound => Found >= Total;

        public event Action<RunState> StateChanged;
        public event Action<Ember> EmberFound;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { startImmediately = false; Instance = null; }

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            Daylight = daylightSeconds;
            Embers = FindObjectsByType<Ember>();
            Total = Embers.Length;
            var spots = EmberSpot.Choose(FindObjectsByType<EmberSpot>(), Total);
            Offshore = spots.FindAll(s => s.offshore).Count;
            for (var i = 0; i < spots.Count; i++) Embers[i].transform.position = spots[i].transform.position;
        }

        void Start()
        {
            if (!startImmediately) return;
            startImmediately = false;
            StartRun();
        }

        void Update()
        {
            var pausePressed = (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false)
                               || (Gamepad.current?.startButton.wasPressedThisFrame ?? false);
            if (pausePressed)
            {
                if (State == RunState.Running) Pause();
                else if (State == RunState.Paused) Resume();
            }

            if (State != RunState.Running) return;
            RunTime += Time.deltaTime;
            Daylight -= Time.deltaTime;

            var toBeacon = player.position - beacon.position;
            toBeacon.y = 0f;
            if (AllFound && toBeacon.magnitude < beaconRadius) Win();
            else if (Daylight <= 0f) { Daylight = 0f; Set(RunState.Lost); }
        }

        public void StartRun() { if (State == RunState.Ready) Set(RunState.Running); }
        public void Pause() { if (State == RunState.Running) { Time.timeScale = 0f; Set(RunState.Paused); } }
        public void Resume() { if (State == RunState.Paused) { Time.timeScale = 1f; Set(RunState.Running); } }

        public void Collect(Ember ember)
        {
            if (State != RunState.Running) return;
            Found++;
            Daylight = Mathf.Min(daylightSeconds, Daylight + secondsPerEmber);
            EmberFound?.Invoke(ember);
        }

        void Win()
        {
            IsNewBest = BestTime <= 0f || RunTime < BestTime;
            if (IsNewBest)
            {
                PlayerPrefs.SetFloat(BestKey, RunTime);
                PlayerPrefs.Save();
            }
            Set(RunState.Won);
        }

        public void Reload(bool intoRun)
        {
            startImmediately = intoRun;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Set(RunState next) { State = next; StateChanged?.Invoke(next); }
    }
}
