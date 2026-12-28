using UnityEngine;
using UnityEngine.SceneManagement;

namespace AirsoftFPS
{
    // TRAINING (main menu button): a private session on this computer only (local address, nobody can
    // join) that goes straight into Town as a one-player Free-for-All: no bots, no clock, daylight. The
    // TrainingRange in the arena puts you at the end of the main street with knock-down targets and walks
    // you through the controls. The lobby settings it overrides (mode, bots, map lock, night) come back
    // as they were when the session ends; nothing is saved to PlayerPrefs.
    public partial class MatchNet
    {
        public const int TRAINING_MAP = 0;   // Town: a long, open main street for the firing lane

        public bool Training { get; private set; }
        public static bool TrainingNow => Instance != null && Instance.Training && Instance.CurrentPhase == Phase.InMatch;

        struct TrainingSaved { public GameModeType mode; public bool random, night; public int bots, mapLock; }
        TrainingSaved trainingSaved;
        TrainingRange range;

        public void HostStartTraining()
        {
            if (!IsHost || CurrentPhase != Phase.Lobby) return;
            trainingSaved = new TrainingSaved { mode = Mode, random = RandomMode, night = NightMode, bots = BotsWanted, mapLock = HostMapLock };
            Training = true;
            Mode = GameModeType.FreeForAll;
            RandomMode = false;
            NightMode = false;
            BotsWanted = 0;
            SyncBotRoster();
            HostMapLock = TRAINING_MAP;
            BroadcastMapVote();
            if (!LocalReady) ToggleReady();
            HostStartMatch();
        }

        // Every frame (Update): build the range once you stand in the arena; restore the lobby settings
        // when the training session is over.
        void TrainingTick()
        {
            if (!Training) return;
            bool live = nm != null && nm.IsListening && !nm.ShutdownInProgress;
            if (!live || CurrentPhase == Phase.Lobby)
            {
                Training = false;
                Mode = trainingSaved.mode;
                RandomMode = trainingSaved.random;
                NightMode = trainingSaved.night;
                BotsWanted = trainingSaved.bots;
                HostMapLock = trainingSaved.mapLock;
                range = null;
                return;
            }
            if (range != null || CurrentPhase != Phase.InMatch || SceneManager.GetActiveScene().name != MatchScene) return;
            var me = nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (me == null || IntroFrozen || MatchIntro.Flying) return;
            range = new GameObject("TrainingRange").AddComponent<TrainingRange>();   // in the arena scene: goes with it
        }
    }
}
