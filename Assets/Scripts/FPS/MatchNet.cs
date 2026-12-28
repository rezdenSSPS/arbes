using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AirsoftFPS
{
    // Lobby + match director. Self-bootstrapping singleton (like AutoConnect)
    // so it needs no scene wiring and survives the lobby -> arena scene load.
    //
    // Networking uses the NetworkManager's CustomMessagingManager, which works
    // WITHOUT a spawned NetworkObject -- the server owns the roster and broadcasts
    // the whole state to clients whenever it changes.
    public partial class MatchNet : MonoBehaviour   // bots: MatchNet.Bots.cs, map vote: MatchNetMapVote.cs, random mode: MatchNet.RandomMode.cs
    {
        public enum GameModeType { Coop = 0, FreeForAll = 1, TeamDeathmatch = 2, GunGame = 3, Milsim = 4, CaptureTheFlag = 5, Domination = 6, Medic = 7, Bomb = 8, VipEscort = 9, Infection = 10,
                                   Juggernaut = 11, OneInTheChamber = 12 }
        public const int MODE_COUNT = 13;
        public enum Phase { Lobby = 0, InMatch = 1, Results = 2 }

        public struct Entry
        {
            public ulong clientId;
            public string name;
            public bool ready;
            public int kills;
            public int deaths;
            public int team;   // 0 = none, 1 = Red, 2 = Blue (team modes: Team Deathmatch, Milsim)
            public int look;   // packed AirsoftLook (-1 = not chosen yet)
        }

        public static MatchNet Instance { get; private set; }

        // Server-authoritative: EnemySpawner checks this so AI only spawns in Co-op.
        public static bool EnemiesEnabled = true;

        // Config
        public const int FFA_KILL_TARGET = 15;
        public const int JUGG_KILL_TARGET = 15;   // Juggernaut: kills as the juggernaut + juggernaut takedowns
        public const int TDM_KILL_TARGET = 40;
        public const int GUNGAME_WEAPONS = 10;
        public const int MILSIM_HIT_TARGET = 30;   // Milsim: each BB hit scores a point for the shooter's team
        public const float RESULTS_SECONDS = 8f;   // results screen (podium + awards), then everyone returns to the lobby
        // Match time limit (minutes) the host can pick in the lobby; 0 = off. Co-op never has one.
        public static readonly int[] TIME_LIMIT_OPTIONS = { 0, 5, 10, 15 };
        public const int DEFAULT_TIME_LIMIT = 10;
        const string TIME_LIMIT_PREF = "Airsoft.TimeLimit";
        const string WIND_PREF = "Airsoft.Wind";
        const string FOG_PREF = "Airsoft.GoggleFog";
        const string MATCH_SCENE = "AirsoftArena";   // default map; the lobby vote picks MatchScene (MatchNetMapVote)
        const string LOBBY_SCENE = "AirsoftLobby";
        // The map scene the next / current match is played on (objective modes check its MapLayout).
        // In the lobby: the map the vote currently picks; in a match: the map being played (MatchNetMapVote).
        public static string CurrentMapScene => Instance != null ? Instance.VotedOrMatchScene : MATCH_SCENE;

        const string MSG_NAME  = "mn_name";   // client -> server
        const string MSG_READY = "mn_ready";  // client -> server
        const string MSG_STATE = "mn_state";  // server -> clients
        const string MSG_KILL  = "mn_kill";   // server -> clients (kill feed)
        const string MSG_LOOK  = "mn_look";   // client -> server (character look)
        const string MSG_DEATH = "mn_death";  // server -> the victim only (killcam + death screen)
        const string MSG_WIPE  = "mn_wipe";   // client -> server (wiped the goggles: awards)

        // Shared view (valid on everyone; authoritative copy lives on the server)
        public GameModeType Mode { get; private set; } = GameModeType.Coop;
        public Phase CurrentPhase { get; private set; } = Phase.Lobby;
        public ulong WinnerClientId { get; private set; } = ulong.MaxValue;
        public int WinnerTeam { get; private set; } = 0;  // 0 none, 1 Red, 2 Blue
        public bool IsDraw { get; private set; }          // match ended on time with an exact tie
        public bool EndedOnTime { get; private set; }     // match ended because the clock ran out
        public int TimeLimitMinutes { get; private set; } = DEFAULT_TIME_LIMIT;
        // Match rules the host picks in the lobby (same for everyone): wind strength (WindSystem.SETTING_NAMES)
        // and whether eye protection fogs up (GoggleFog).
        public int WindSetting { get; private set; } = WindSystem.DEFAULT_SETTING;
        public bool FogEnabled { get; private set; } = true;
        // The wind of the current match (rolled by the server at match start): heading it blows to, m/s.
        public float WindDir { get; private set; }
        public float WindSpeed { get; private set; }
        // Network server time (NetworkManager.ServerTime) when the clock runs out; 0 = not running.
        public double MatchEndTime { get; private set; }

        // ── Match-start intro (MatchIntro on every peer): a drone flies over the map, the camera lands in
        // your eyes, 3-2-1, go. Everyone is frozen (no moving, no shooting, bots stand still) until the
        // server time MatchGoTime; the match clock starts from it. Round modes (Bomb / VIP): round 1's PREP
        // is timed to end exactly at MatchGoTime, so its 3-2-1 is the intro's 3-2-1.
        public const float INTRO_FLY = 7f;       // drone shots + the swoop into the player's eyes
        public const float INTRO_COUNT = 3f;     // 3-2-1
        public double MatchGoTime { get; private set; }   // server time the match goes live; 0 = arena still loading
        public float IntroLength { get; private set; }    // seconds from the arena load to MatchGoTime (0 = no intro)
        // Batch play checks skip the intro (they would only wait for it) unless run with -intro.
        static bool IntroEnabled => !Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-intro") >= 0;

        // Everyone: is the match-start freeze on right now?
        public static bool IntroFrozen
        {
            get
            {
                var mn = Instance;
                if (mn == null || mn.CurrentPhase != Phase.InMatch || mn.nm == null || !mn.nm.IsListening) return false;
                if (mn.MatchGoTime <= 0) return true;   // arena loading: nobody moves yet
                return mn.nm.ServerTime.Time < mn.MatchGoTime;
            }
        }
        // Seconds until the match goes live (0 once it has).
        public float IntroLeft => CurrentPhase != Phase.InMatch || MatchGoTime <= 0 || nm == null ? 0f
                                  : Mathf.Max(0f, (float)(MatchGoTime - nm.ServerTime.Time));
        // Co-op: the wave the server's EnemySpawner is on (clients have no live spawner state of their own).
        public int CoopWave { get; private set; } = 1;
        public void ServerSetCoopWave(int wave)
        {
            if (nm == null || !nm.IsServer || wave == CoopWave) return;
            CoopWave = wave;
            BroadcastState();
        }
        public IReadOnlyList<Entry> Roster => roster;
        // Post-match awards (MatchAwards), filled when the match ends; empty otherwise.
        public IReadOnlyList<MatchAwards.Award> Awards => awards;
        readonly List<MatchAwards.Award> awards = new List<MatchAwards.Award>();

        // Raised on everyone whenever the roster/mode/phase changes, so UI can refresh.
        public event Action OnStateChanged;

        // Raised on everyone when a kill happens: (killerName, victimName, weapon).
        // killerName is empty for a non-PvP death (enemy / suicide).
        public event Action<string,string,string> OnKillFeed;

        // Who eliminated the local player, as the server saw it. Sent only to the victim.
        public enum KillerKind : byte { None = 0, Player = 1, Enemy = 2 }
        public struct DeathInfo
        {
            public KillerKind kind;
            public ulong killerClientId;   // ulong.MaxValue for AI enemies / none
            public ulong killerObjectId;   // NetworkObjectId of the killer (players and AI)
            public string killerName, weapon;
            public int killerHp, killerMaxHp;   // killer's health at the moment of the kill (-1 = unknown)
            public int killerTeam;
            public Vector3 killerPos;      // fallback look-at point if the killer object is gone
            public float time;             // local Time.unscaledTime when it arrived
        }

        public DeathInfo LastDeath { get; private set; }
        // Raised on the victim's machine only, when the server reports the local player's death.
        public event Action<DeathInfo> OnLocalDeath;

        readonly List<Entry> roster = new List<Entry>();

        // The name this local player wants to use (sent to the server on connect).
        string localName = "";
        bool localReadyWanted;
        int localLook = -1;

        NetworkManager nm;
        bool serverHandlersUp;
        bool clientHandlersUp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("~MatchNet");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MatchNet>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            localName = PlayerPrefs.GetString("Airsoft.PlayerName", "");
            localLook = AirsoftLook.LoadLocal();
            int saved = PlayerPrefs.GetInt(TIME_LIMIT_PREF, DEFAULT_TIME_LIMIT);
            TimeLimitMinutes = Array.IndexOf(TIME_LIMIT_OPTIONS, saved) >= 0 ? saved : DEFAULT_TIME_LIMIT;
            WindSetting = Mathf.Clamp(PlayerPrefs.GetInt(WIND_PREF, WindSystem.DEFAULT_SETTING), 0, WindSystem.SETTING_NAMES.Length - 1);
            FogEnabled = PlayerPrefs.GetInt(FOG_PREF, 1) == 1;
            LoadRules();
            LoadNight();
        }

        void Update()
        {
            if (nm == null)
            {
                nm = NetworkManager.Singleton;
                if (nm == null) return;
                nm.OnServerStarted      += HandleServerStarted;
                nm.OnClientConnectedCallback  += HandleClientConnected;
                nm.OnClientDisconnectCallback += HandleClientDisconnected;
                nm.OnClientStopped      += HandleClientStopped;
            }

            // Host is both server and client; make sure client handlers are up too.
            if (nm.IsClient && !clientHandlersUp) RegisterClientHandlers();
            if (nm.IsServer && !serverHandlersUp) RegisterServerHandlers();

            if (nm.IsServer) { TickIntro(); TickMatchClock(); }
            BotsUpdate();
            TrainingTick();                  // TRAINING: the firing range (MatchNet.Training.cs)
            WindSystem.SyncWorld();          // windsocks in the arena
            NightLighting.Tick(this);        // night match: dark arena, lamps, headlamp
            ObjectiveMode.Sync(this, nm);   // objective modes (CTF, Domination): create / remove the rules object
        }

        // ───────────────────────── Local player API (UI calls these) ─────────────────────────

        public void SetLocalName(string n)
        {
            n = Sanitize(n);
            localName = n;
            PlayerPrefs.SetString("Airsoft.PlayerName", n);
            PlayerPrefs.Save();
            if (nm != null && nm.IsClient && nm.IsConnectedClient)
                SendNameToServer();
        }

        public string LocalName => localName;

        public int LocalLook => localLook;

        // Character customizer calls this; the look is saved locally and synced to everyone.
        public void SetLocalLook(int look)
        {
            localLook = look;
            AirsoftLook.SaveLocal(look);
            if (nm != null && nm.IsClient && nm.IsConnectedClient)
                SendLookToServer();
        }

        public int LookOf(ulong clientId)
        {
            foreach (var e in roster) if (e.clientId == clientId) return e.look;
            if (nm != null && clientId == nm.LocalClientId) return localLook;
            return -1;
        }

        void SendLookToServer()
        {
            if (nm == null || !nm.IsConnectedClient) return;
            using var w = new FastBufferWriter(8, Allocator.Temp);
            w.WriteValueSafe(localLook);
            nm.CustomMessagingManager.SendNamedMessage(MSG_LOOK, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
        }

        void OnServerRecvLook(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int look);
            EnsureEntry(sender);
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].clientId == sender) { var e = roster[i]; e.look = look; roster[i] = e; }
            BroadcastState();
        }

        public bool LocalReady
        {
            get
            {
                if (nm == null) return false;
                foreach (var e in roster) if (e.clientId == nm.LocalClientId) return e.ready;
                return false;
            }
        }

        public void ToggleReady()
        {
            if (nm == null || !nm.IsConnectedClient) return;
            localReadyWanted = !LocalReady;
            using var w = new FastBufferWriter(8, Allocator.Temp);
            w.WriteValueSafe(localReadyWanted);
            nm.CustomMessagingManager.SendNamedMessage(MSG_READY, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
        }

        public bool IsHost => nm != null && nm.IsServer;

        // M in the lobby: the next mode this map can play, in the order of the lobby cards
        // (RANDOM MODE, Co-op, Free-for-All, …, One in the Chamber, then RANDOM MODE again).
        public void HostCycleMode()
        {
            if (!IsHost) return;
            int start = RandomMode ? -1 : (int)Mode;
            for (int i = start + 1; i < MODE_COUNT; i++)   // skip modes this map can't play
            {
                if (!ObjectiveMode.IsAvailable((GameModeType)i, out _)) continue;
                Mode = (GameModeType)i;
                RandomMode = false;
                BroadcastState();
                return;
            }
            if (RandomModeAvailable(out _)) { RandomMode = true; BroadcastState(); return; }
            for (int i = 0; i <= start && i < MODE_COUNT; i++)   // (no random: wrap to the first playable mode)
            {
                if (!ObjectiveMode.IsAvailable((GameModeType)i, out _)) continue;
                Mode = (GameModeType)i;
                RandomMode = false;
                BroadcastState();
                return;
            }
        }

        // Host picks a mode directly (lobby mode cards).
        public void HostSetMode(GameModeType mode)
        {
            if (!IsHost || (Mode == mode && !RandomMode)) return;
            if (!ObjectiveMode.IsAvailable(mode, out _)) return;   // the map lacks this mode's points
            Mode = mode;
            RandomMode = false;
            BroadcastState();
        }

        // Host picks the match time limit in the lobby (minutes, one of TIME_LIMIT_OPTIONS; 0 = off).
        public void HostSetTimeLimit(int minutes)
        {
            if (!IsHost || CurrentPhase != Phase.Lobby || TimeLimitMinutes == minutes) return;
            if (Array.IndexOf(TIME_LIMIT_OPTIONS, minutes) < 0) return;
            TimeLimitMinutes = minutes;
            PlayerPrefs.SetInt(TIME_LIMIT_PREF, minutes);
            PlayerPrefs.Save();
            BroadcastState();
        }

        // Host picks the wind (index into WindSystem.SETTING_NAMES) and goggle fog in the lobby.
        public void HostSetWind(int setting)
        {
            if (!IsHost || CurrentPhase != Phase.Lobby || WindSetting == setting) return;
            if (setting < 0 || setting >= WindSystem.SETTING_NAMES.Length) return;
            WindSetting = setting;
            PlayerPrefs.SetInt(WIND_PREF, setting);
            PlayerPrefs.Save();
            BroadcastState();
        }

        public void HostSetFog(bool on)
        {
            if (!IsHost || CurrentPhase != Phase.Lobby || FogEnabled == on) return;
            FogEnabled = on;
            PlayerPrefs.SetInt(FOG_PREF, on ? 1 : 0);
            PlayerPrefs.Save();
            BroadcastState();
        }

        // True when the current mode plays with the time limit (Co-op never does).
        public bool UsesTimeLimit => Mode != GameModeType.Coop && TimeLimitMinutes > 0 && !Training
                                     && !ObjectiveMode.HasOwnClock(Mode);   // Bomb / VIP: timed rounds instead

        // Seconds left on the match clock (valid on everyone), or -1 when there is no clock.
        // While the arena is still loading it reads the full limit.
        public float TimeLeft
        {
            get
            {
                if (CurrentPhase == Phase.Lobby || !UsesTimeLimit) return -1f;
                if (MatchEndTime <= 0) return CurrentPhase == Phase.InMatch ? TimeLimitMinutes * 60f : 0f;
                if (CurrentPhase == Phase.Results) return 0f;
                double now = nm != null ? nm.ServerTime.Time : 0;
                return Mathf.Max(0f, (float)(MatchEndTime - now));
            }
        }

        public static string FormatClock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        public bool AllReady()
        {
            if (roster.Count == 0) return false;
            foreach (var e in roster) if (!e.ready) return false;
            return true;
        }

        // Host presses START. Sets up the mode, then loads the arena over the network.
        public void HostStartMatch()
        {
            if (!IsHost) return;
            if (RandomMode)
            {
                if (!DrawMatchMode()) return;   // RANDOM MODE: the real mode is drawn now (MatchNet.RandomMode.cs)
            }
            else if (!ObjectiveMode.IsAvailable(Mode, out _)) return;   // lobby shows why on the mode card
            ChooseMatchMap();   // lobby map vote (MatchNetMapVote); RANDOM MAP: a map that can play Mode
            lastPlayedMode = Mode;
            DropBotsIfModeHasNone();   // random drew a mode without bots (Co-op): the lobby's bots leave
            WindSystem.Roll(WindSetting, MatchScene, out float windDir, out float windSpeed);
            WindDir = windDir;
            WindSpeed = windSpeed;
            EnemiesEnabled = (Mode == GameModeType.Coop);
            CoopWave = 1;
            CurrentPhase = Phase.InMatch;
            WinnerClientId = ulong.MaxValue;
            WinnerTeam = 0;
            IsDraw = false;
            EndedOnTime = false;
            MatchEndTime = 0;   // the clock starts once the arena has loaded (TickMatchClock)
            MatchGoTime = 0;    // set when the arena has loaded (TickIntro)
            IntroLength = 0f;
            awards.Clear();
            MatchAwards.Reset();
            // reset scores (and split into two teams for Team Deathmatch)
            int t = 1;
            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster[i];
                e.kills = 0; e.deaths = 0;
                e.team = TeamMode ? t : 0;
                if (TeamMode) t = (t == 1) ? 2 : 1;
                roster[i] = e;
            }
            if (Mode == GameModeType.Infection) AssignInfectionTeams();
            BroadcastState();
            nm.SceneManager.LoadScene(MatchScene, LoadSceneMode.Single);
        }

        // ───────────────────────── Server-side match logic ─────────────────────────

        // Called by Health on the server when a player dies. killerObject is whoever dealt the
        // last hit if known (AI enemies pass themselves; players are looked up by client id).
        public void ReportKill(ulong victimClientId, ulong killerClientId, string weapon, NetworkObject killerObject = null)
        {
            if (nm == null || !nm.IsServer) return;

            bool pvpMode = Mode != GameModeType.Coop;
            bool teamKill = TeamMode && HasEntry(killerClientId)
                            && TeamOf(killerClientId) == TeamOf(victimClientId);
            bool scored = pvpMode && killerClientId != victimClientId && HasEntry(killerClientId) && !teamKill;
            string killerName = scored ? NameFor(killerClientId) : "";
            RaiseKill(killerName, NameFor(victimClientId), weapon ?? "");
            SendDeathInfo(victimClientId, killerClientId, weapon, killerObject);
            MatchAwards.RecordKill(victimClientId, killerClientId, weapon, scored);
            ObjectiveMode.NotifyKill(victimClientId, killerClientId);   // e.g. a flag carrier drops the flag

            bool changed = false;
            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster[i];
                if (e.clientId == victimClientId) { e.deaths++; roster[i] = e; changed = true; }
                else if (scored && e.clientId == killerClientId) { e.kills++; roster[i] = e; changed = true; }
            }

            // Win conditions
            if (Mode == GameModeType.FreeForAll || Mode == GameModeType.Juggernaut)
            {
                int target = KillTarget(Mode);
                foreach (var e in roster) if (e.kills >= target) { EndMatch(e.clientId, 0); break; }
            }
            else if (Mode == GameModeType.GunGame)
            {
                foreach (var e in roster) if (e.kills >= GUNGAME_WEAPONS) { EndMatch(e.clientId, 0); break; }
            }
            else if (TeamMode) CheckTeamTarget();
            CheckLivesWin();   // custom rules: limited lives, last player / team standing

            if (changed || CurrentPhase == Phase.Results) BroadcastState();
        }

        // Infection: everyone starts as a survivor, a few random players (bots included) start infected.
        void AssignInfectionTeams()
        {
            var order = new List<int>();
            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster[i]; e.team = Infection.TEAM_SURVIVORS; roster[i] = e;
                order.Add(i);
            }
            var rng = new System.Random();
            int alphas = Infection.AlphasFor(roster.Count);
            for (int k = 0; k < alphas && order.Count > 0; k++)
            {
                int j = rng.Next(order.Count);
                var e = roster[order[j]]; e.team = Infection.TEAM_INFECTED; roster[order[j]] = e;
                order.RemoveAt(j);
            }
        }

        // Server: move a player (or bot) to another team mid-match (Infection: a survivor turns).
        public void ServerSetTeam(ulong clientId, int team)
        {
            if (nm == null || !nm.IsServer) return;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i].clientId != clientId || roster[i].team == team) continue;
                var e = roster[i]; e.team = team; roster[i] = e;
                BroadcastState();
                return;
            }
        }

        // Team for someone joining a running team match: the smaller team (Red on a tie);
        // Infection: always the infected.
        int LateJoinTeam()
        {
            if (Mode == GameModeType.Infection) return Infection.TEAM_INFECTED;
            int red = 0, blue = 0;
            foreach (var e in roster) { if (e.team == 1) red++; else if (e.team == 2) blue++; }
            return red <= blue ? 1 : 2;
        }

        void CheckTeamTarget()
        {
            // an objective mode that decides the result itself (Medic: a team out of tickets and players)
            // (One in the Chamber: the last player standing)
            if (ObjectiveMode.TryDeclaredResult(out int objWinner, out bool objDraw))
            {
                EndMatch(ObjectiveMode.DeclaredPlayerWinner, objWinner, false, objDraw);
                return;
            }
            int target = TeamTarget;
            if (target <= 0) return;   // no score race (Medic tickets)
            if (TeamScore(1) >= target) EndMatch(ulong.MaxValue, 1);
            else if (TeamScore(2) >= target) EndMatch(ulong.MaxValue, 2);
        }

        // Called by Health on the server when a BB hits a player in Milsim (no HP: one hit = out).
        // The shooter's team scores a point (kills = hits); the victim's deaths count times hit.
        public void ReportHit(ulong victimClientId, ulong shooterClientId, string weapon)
        {
            if (nm == null || !nm.IsServer || CurrentPhase != Phase.InMatch) return;
            bool scored = shooterClientId != victimClientId && HasEntry(shooterClientId)
                          && TeamOf(shooterClientId) != TeamOf(victimClientId);
            RaiseKill(scored ? NameFor(shooterClientId) : "", NameFor(victimClientId), weapon ?? "");
            MatchAwards.RecordKill(victimClientId, shooterClientId, weapon, scored);
            ObjectiveMode.NotifyHit(victimClientId, shooterClientId);

            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster[i];
                if (e.clientId == victimClientId) { e.deaths++; roster[i] = e; }
                else if (scored && e.clientId == shooterClientId) { e.kills++; roster[i] = e; }
            }
            CheckTeamTarget();
            BroadcastState();
        }

        void EndMatch(ulong winnerClient, int winnerTeam, bool onTime = false, bool draw = false)
        {
            if (CurrentPhase == Phase.Results) return;
            ObjectiveMode.Active?.ServerFlushState();   // final objective score before the results
            CurrentPhase = Phase.Results;
            WinnerClientId = draw ? ulong.MaxValue : winnerClient;
            WinnerTeam = draw ? 0 : winnerTeam;
            IsDraw = draw;
            EndedOnTime = onTime;
            awards.Clear();
            awards.AddRange(MatchAwards.Decide(this));   // sent with the results state
            Invoke(nameof(ReturnToLobby), RESULTS_SECONDS);
        }

        // Server: once the arena is the active scene, fix the moment the match goes live (after the intro).
        void TickIntro()
        {
            if (CurrentPhase != Phase.InMatch || MatchGoTime > 0) return;
            if (SceneManager.GetActiveScene().name != MatchScene) return;
            IntroLength = IntroEnabled ? INTRO_FLY + INTRO_COUNT : 0f;
            MatchGoTime = nm.ServerTime.Time + Mathf.Max(0.01f, IntroLength);
            BroadcastState();
        }

        // Server: start the clock when the match goes live (after the intro), end the match when it runs out.
        void TickMatchClock()
        {
            if (CurrentPhase != Phase.InMatch || !UsesTimeLimit) return;
            double now = nm.ServerTime.Time;
            if (MatchEndTime <= 0)
            {
                if (SceneManager.GetActiveScene().name != MatchScene || MatchGoTime <= 0) return;
                MatchEndTime = Math.Max(now, MatchGoTime) + TimeLimitMinutes * 60.0;
                BroadcastState();
                return;
            }
            if (now >= MatchEndTime) EndMatchOnTime();
        }

        // Time ran out: FFA / Juggernaut / One in the Chamber -> most kills; Gun Game -> highest weapon level, then kills, then
        // fewest deaths; TDM -> higher team score. An exact tie is a draw.
        void EndMatchOnTime()
        {
            // objective modes decide themselves (default: higher team score, tie = draw)
            if (ObjectiveMode.DecideOnTimeout(out int objWinner, out bool objDraw))
            {
                EndMatch(ulong.MaxValue, objWinner, true, objDraw);
                BroadcastState();
                return;
            }
            if (TeamMode)
            {
                int red = TeamScore(1), blue = TeamScore(2);
                EndMatch(ulong.MaxValue, red > blue ? 1 : 2, true, red == blue);
            }
            else
            {
                bool gunGame = Mode == GameModeType.GunGame;
                int best = -1; bool tie = false;
                for (int i = 0; i < roster.Count; i++)
                {
                    if (best < 0) { best = i; continue; }
                    int c = gunGame ? CompareGunGame(roster[i], roster[best]) : roster[i].kills.CompareTo(roster[best].kills);
                    if (c == 0 && ObjectiveMode.HasPoints(Mode))   // One in the Chamber: more lives left breaks the tie
                        c = ObjectiveMode.PointsOf(roster[i].clientId).CompareTo(ObjectiveMode.PointsOf(roster[best].clientId));
                    if (c > 0) { best = i; tie = false; }
                    else if (c == 0) tie = true;
                }
                if (best < 0) EndMatch(ulong.MaxValue, 0, true, true);   // nobody left to win
                else EndMatch(roster[best].clientId, 0, true, tie);
            }
            BroadcastState();
        }

        // > 0 when a ranks above b in Gun Game.
        int CompareGunGame(Entry a, Entry b)
        {
            int c = GunLevelOf(a.clientId).CompareTo(GunLevelOf(b.clientId));
            if (c == 0) c = a.kills.CompareTo(b.kills);
            if (c == 0) c = b.deaths.CompareTo(a.deaths);
            return c;
        }

        // Host skips the rest of the results countdown.
        public void HostReturnToLobbyNow()
        {
            if (!IsHost || CurrentPhase != Phase.Results) return;
            CancelInvoke(nameof(ReturnToLobby));
            ReturnToLobby();
        }

        void ReturnToLobby()
        {
            if (nm == null || !nm.IsServer) return;
            CurrentPhase = Phase.Lobby;
            WinnerClientId = ulong.MaxValue;
            WinnerTeam = 0;
            IsDraw = false;
            EndedOnTime = false;
            MatchEndTime = 0;
            MatchGoTime = 0;
            EnemiesEnabled = true;
            awards.Clear();
            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster[i]; e.ready = false; e.kills = 0; e.deaths = 0; e.team = 0; roster[i] = e;
            }
            ResetMapVote();
            BroadcastState();
            // Avatars are spawned with DestroyWithScene=false, so NGO would carry them (camera and
            // AudioListener included) into the lobby until every client has loaded it. Remove them first.
            foreach (var id in nm.ConnectedClientsIds)
            {
                var po = nm.ConnectedClients.TryGetValue(id, out var cc) ? cc.PlayerObject : null;
                if (po != null && po.IsSpawned) po.Despawn(true);
            }
            nm.SceneManager.LoadScene(LOBBY_SCENE, LoadSceneMode.Single);
        }

        // ───────────────────────── Networking plumbing ─────────────────────────

        void HandleServerStarted() => RegisterServerHandlers();

        void RegisterServerHandlers()
        {
            if (serverHandlersUp || nm == null || !nm.IsServer) return;
            var cm = nm.CustomMessagingManager;
            cm.RegisterNamedMessageHandler(MSG_NAME,  OnServerRecvName);
            cm.RegisterNamedMessageHandler(MSG_READY, OnServerRecvReady);
            cm.RegisterNamedMessageHandler(MSG_LOOK,  OnServerRecvLook);
            cm.RegisterNamedMessageHandler(MSG_WIPE,  (sender, _) => MatchAwards.RecordWipe(sender));
            RegisterMapVoteServerHandlers(cm);
            RegisterChatServerHandlers(cm);   // lobby chat (MatchNet.Chat.cs)
            serverHandlersUp = true;

            // Make sure the host's own entry exists.
            EnsureEntry(nm.LocalClientId);
            BroadcastState();
        }

        void RegisterClientHandlers()
        {
            if (clientHandlersUp || nm == null) return;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_STATE, OnClientRecvState);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_KILL, OnClientRecvKill);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MSG_DEATH, OnClientRecvDeath);
            RegisterMapVoteClientHandlers(nm.CustomMessagingManager);
            RegisterChatClientHandlers(nm.CustomMessagingManager);
            clientHandlersUp = true;
        }

        void HandleClientConnected(ulong clientId)
        {
            if (nm.IsServer)
            {
                EnsureEntry(clientId);
                BroadcastState();
            }

            // When *I* finish connecting, push my chosen name to the server.
            if (clientId == nm.LocalClientId && nm.IsClient)
            {
                RegisterClientHandlers();
                SendNameToServer();
                SendLookToServer();
            }
        }

        void HandleClientDisconnected(ulong clientId)
        {
            if (nm == null || !nm.IsServer || nm.ShutdownInProgress) return;
            ChatOnLeft(clientId);   // "<name> left." while the name is still in the roster
            for (int i = roster.Count - 1; i >= 0; i--)
                if (roster[i].clientId == clientId) roster.RemoveAt(i);
            BroadcastState();
        }

        void HandleClientStopped(bool wasHost)
        {
            // Session ended locally -- wipe state so a fresh lobby starts clean.
            CancelInvoke(nameof(ReturnToLobby));
            roster.Clear();
            CurrentPhase = Phase.Lobby;
            WinnerClientId = ulong.MaxValue;
            WinnerTeam = 0;
            IsDraw = false;
            EndedOnTime = false;
            MatchEndTime = 0;
            MatchGoTime = 0;
            LastDeath = default;
            CoopWave = 1;
            WindSpeed = 0f;
            WindSystem.Apply(false, 0f, 0f);
            awards.Clear();
            ClearMapVoteState();
            lastPlayedMode = null;
            ClearChatSession();
            serverHandlersUp = false;
            clientHandlersUp = false;
            OnStateChanged?.Invoke();
        }

        void SendNameToServer()
        {
            if (nm == null || !nm.IsConnectedClient) return;
            string n = string.IsNullOrWhiteSpace(localName) ? DefaultName(nm.LocalClientId) : localName;
            using var w = new FastBufferWriter(128, Allocator.Temp);
            w.WriteValueSafe(n);
            nm.CustomMessagingManager.SendNamedMessage(MSG_NAME, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
        }

        void OnServerRecvName(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string n);
            n = UniqueName(Sanitize(n), sender);
            EnsureEntry(sender);
            string oldName = NameFor(sender);
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].clientId == sender) { var e = roster[i]; e.name = n; roster[i] = e; }
            ChatOnName(sender, oldName, NameFor(sender));   // "<name> joined." / renamed (MatchNet.Chat.cs)
            BroadcastState();
        }

        // Owner (GoggleFog): a lens wipe, for the Clear Eyes award.
        public void SendGoggleWipe()
        {
            if (nm == null || !nm.IsConnectedClient || CurrentPhase != Phase.InMatch) return;
            using var w = new FastBufferWriter(1, Allocator.Temp);
            nm.CustomMessagingManager.SendNamedMessage(MSG_WIPE, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
        }

        void OnServerRecvReady(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out bool ready);
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].clientId == sender) { var e = roster[i]; e.ready = ready; roster[i] = e; }
            BroadcastState();
        }

        internal void EnsureEntry(ulong clientId)
        {
            foreach (var e in roster) if (e.clientId == clientId) return;
            // A late joiner in a running team match goes to the smaller team (Red on a tie).
            int team = CurrentPhase == Phase.InMatch && TeamMode ? LateJoinTeam() : 0;
            roster.Add(new Entry { clientId = clientId, name = DefaultName(clientId), ready = false, kills = 0, deaths = 0, team = team, look = (nm != null && clientId == nm.LocalClientId) ? localLook : -1 });
        }

        void BroadcastState()
        {
            WindSystem.Apply(CurrentPhase != Phase.Lobby, WindDir, WindSpeed);
            OnStateChanged?.Invoke(); // refresh the host's own UI immediately

            if (nm == null || !nm.IsServer || nm.ShutdownInProgress || nm.CustomMessagingManager == null) return;

            using var w = new FastBufferWriter(1024, Allocator.Temp, 64 * 1024);
            w.WriteValueSafe((byte)Mode);
            w.WriteValueSafe((byte)CurrentPhase);
            w.WriteValueSafe(WinnerClientId);
            w.WriteValueSafe(WinnerTeam);
            w.WriteValueSafe((byte)((IsDraw ? 1 : 0) | (EndedOnTime ? 2 : 0)));
            w.WriteValueSafe((byte)TimeLimitMinutes);
            w.WriteValueSafe(MatchEndTime);
            w.WriteValueSafe(MatchGoTime);
            w.WriteValueSafe(IntroLength);
            w.WriteValueSafe(CoopWave);
            w.WriteValueSafe((byte)WindSetting);
            w.WriteValueSafe(FogEnabled);
            w.WriteValueSafe(RandomMode);
            WriteRules(w);
            w.WriteValueSafe(WindDir);
            w.WriteValueSafe(WindSpeed);
            w.WriteValueSafe((byte)awards.Count);
            foreach (var a in awards)
            {
                w.WriteValueSafe((byte)a.id);
                w.WriteValueSafe(a.clientId);
                w.WriteValueSafe(a.value);
            }
            w.WriteValueSafe(roster.Count);
            foreach (var e in roster)
            {
                w.WriteValueSafe(e.clientId);
                w.WriteValueSafe(e.name ?? "");
                w.WriteValueSafe(e.ready);
                w.WriteValueSafe(e.kills);
                w.WriteValueSafe(e.deaths);
                w.WriteValueSafe(e.team);
                w.WriteValueSafe(e.look);
            }
            nm.CustomMessagingManager.SendNamedMessageToAll(MSG_STATE, w, NetworkDelivery.Reliable);
            SendMapVoteState();
        }

        void OnClientRecvState(ulong sender, FastBufferReader reader)
        {
            // The host already has the authoritative list; ignore its own echo.
            if (nm != null && nm.IsServer) return;

            reader.ReadValueSafe(out byte modeB);
            reader.ReadValueSafe(out byte phaseB);
            reader.ReadValueSafe(out ulong winner);
            reader.ReadValueSafe(out int winnerTeam);
            reader.ReadValueSafe(out byte endFlags);
            reader.ReadValueSafe(out byte timeLimit);
            reader.ReadValueSafe(out double matchEnd);
            reader.ReadValueSafe(out double matchGo);
            reader.ReadValueSafe(out float introLength);
            reader.ReadValueSafe(out int coopWave);
            reader.ReadValueSafe(out byte windSetting);
            reader.ReadValueSafe(out bool fog);
            reader.ReadValueSafe(out bool randomMode);
            ReadRules(reader);
            reader.ReadValueSafe(out float windDir);
            reader.ReadValueSafe(out float windSpeed);
            reader.ReadValueSafe(out byte awardCount);
            awards.Clear();
            for (int i = 0; i < awardCount; i++)
            {
                reader.ReadValueSafe(out byte aid);
                reader.ReadValueSafe(out ulong acid);
                reader.ReadValueSafe(out int aval);
                awards.Add(new MatchAwards.Award { id = (MatchAwards.Id)aid, clientId = acid, value = aval });
            }
            reader.ReadValueSafe(out int count);

            roster.Clear();
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong cid);
                reader.ReadValueSafe(out string nm2);
                reader.ReadValueSafe(out bool ready);
                reader.ReadValueSafe(out int kills);
                reader.ReadValueSafe(out int deaths);
                reader.ReadValueSafe(out int team);
                reader.ReadValueSafe(out int look);
                roster.Add(new Entry { clientId = cid, name = nm2, ready = ready, kills = kills, deaths = deaths, team = team, look = look });
            }

            Mode = (GameModeType)modeB;
            CurrentPhase = (Phase)phaseB;
            WinnerClientId = winner;
            WinnerTeam = winnerTeam;
            IsDraw = (endFlags & 1) != 0;
            EndedOnTime = (endFlags & 2) != 0;
            TimeLimitMinutes = timeLimit;
            MatchEndTime = matchEnd;
            MatchGoTime = matchGo;
            IntroLength = introLength;
            CoopWave = coopWave;
            WindSetting = windSetting;
            FogEnabled = fog;
            RandomMode = randomMode;
            WindDir = windDir;
            WindSpeed = windSpeed;
            WindSystem.Apply(CurrentPhase != Phase.Lobby, WindDir, WindSpeed);
            EnemiesEnabled = (Mode == GameModeType.Coop);
            OnStateChanged?.Invoke();
        }

        // ───────────────────────── helpers ─────────────────────────

        bool HasEntry(ulong clientId)
        {
            foreach (var e in roster) if (e.clientId == clientId) return true;
            return false;
        }

        void RaiseKill(string killer, string victim, string weapon)
        {
            OnKillFeed?.Invoke(killer, victim, weapon); // local (host)
            if (nm == null || !nm.IsServer) return;
            using var w = new FastBufferWriter(256, Allocator.Temp, 4096);
            w.WriteValueSafe(killer ?? "");
            w.WriteValueSafe(victim ?? "");
            w.WriteValueSafe(weapon ?? "");
            nm.CustomMessagingManager.SendNamedMessageToAll(MSG_KILL, w, NetworkDelivery.Reliable);
        }

        void OnClientRecvKill(ulong sender, FastBufferReader reader)
        {
            if (nm != null && nm.IsServer) return; // host already raised it locally
            reader.ReadValueSafe(out string killer);
            reader.ReadValueSafe(out string victim);
            reader.ReadValueSafe(out string weapon);
            OnKillFeed?.Invoke(killer, victim, weapon);
        }

        // Server: tell the victim who eliminated them. Everything comes from the server's own
        // hit record (Health.TakeDamage), so a client can't fake its killer or the killer's HP.
        void SendDeathInfo(ulong victim, ulong killer, string weapon, NetworkObject killerObj)
        {
            if (IsBotId(victim)) return;   // bots have no client to tell
            if (killerObj == null && killer != victim && HasEntry(killer)
                && nm.ConnectedClients.TryGetValue(killer, out var client))
                killerObj = client.PlayerObject;
            if (killerObj == null && killer != victim) killerObj = BotObject(killer);

            var info = new DeathInfo { kind = KillerKind.None, killerClientId = ulong.MaxValue, killerName = "",
                                       weapon = weapon ?? "", killerHp = -1, killerMaxHp = -1 };
            var kh = killerObj != null && killerObj.IsSpawned ? killerObj.GetComponent<Health>() : null;
            bool player = kh != null && kh.IsCombatant;   // players and bots
            if (kh != null && !(player && kh.MatchId == victim))
            {
                info.kind = player ? KillerKind.Player : KillerKind.Enemy;
                info.killerClientId = player ? kh.MatchId : ulong.MaxValue;
                info.killerObjectId = killerObj.NetworkObjectId;
                info.killerName = player ? NameFor(kh.MatchId) : "Enemy soldier";
                info.killerTeam = player && TeamMode ? TeamOf(kh.MatchId) : 0;
                info.killerHp = kh.currentHealth.Value;
                info.killerMaxHp = kh.maxHealth;
                info.killerPos = killerObj.transform.position;
            }

            if (victim == nm.LocalClientId) { ApplyDeathInfo(info); return; }   // host died
            using var w = new FastBufferWriter(256, Allocator.Temp, 4096);
            w.WriteValueSafe((byte)info.kind);
            w.WriteValueSafe(info.killerClientId);
            w.WriteValueSafe(info.killerObjectId);
            w.WriteValueSafe(info.killerName);
            w.WriteValueSafe(info.weapon);
            w.WriteValueSafe(info.killerHp);
            w.WriteValueSafe(info.killerMaxHp);
            w.WriteValueSafe(info.killerTeam);
            w.WriteValueSafe(info.killerPos);
            nm.CustomMessagingManager.SendNamedMessage(MSG_DEATH, victim, w, NetworkDelivery.Reliable);
        }

        void OnClientRecvDeath(ulong sender, FastBufferReader reader)
        {
            if (nm == null || nm.IsServer || sender != NetworkManager.ServerClientId) return;
            var info = new DeathInfo();
            reader.ReadValueSafe(out byte kind);
            info.kind = (KillerKind)kind;
            reader.ReadValueSafe(out info.killerClientId);
            reader.ReadValueSafe(out info.killerObjectId);
            reader.ReadValueSafe(out info.killerName);
            reader.ReadValueSafe(out info.weapon);
            reader.ReadValueSafe(out info.killerHp);
            reader.ReadValueSafe(out info.killerMaxHp);
            reader.ReadValueSafe(out info.killerTeam);
            reader.ReadValueSafe(out info.killerPos);
            ApplyDeathInfo(info);
        }

        void ApplyDeathInfo(DeathInfo info)
        {
            info.time = Time.unscaledTime;
            LastDeath = info;
            OnLocalDeath?.Invoke(info);
        }

        public int TeamOf(ulong clientId)
        {
            foreach (var e in roster) if (e.clientId == clientId) return e.team;
            return 0;
        }
        public int TeamScore(int team)
        {
            if (ObjectiveMode.TryTeamScore(team, out int obj)) return obj;   // CTF captures / Domination points
            int sc = 0; foreach (var e in roster) if (e.team == team) sc += e.kills; return sc;
        }
        public int GunLevelOf(ulong clientId)
        {
            foreach (var e in roster) if (e.clientId == clientId) return e.kills;
            return 0;
        }
        // Red vs Blue modes (Team Deathmatch, Milsim, Capture the Flag, Domination, Bomb, VIP escort).
        public static bool IsTeamMode(GameModeType m) => m == GameModeType.TeamDeathmatch || m == GameModeType.Milsim
                                                         || m == GameModeType.CaptureTheFlag || m == GameModeType.Domination
                                                         || m == GameModeType.Medic
                                                         || m == GameModeType.Bomb || m == GameModeType.VipEscort
                                                         || m == GameModeType.Infection;
        public bool TeamMode => IsTeamMode(Mode);
        // Everyone for themselves, ranked by kills (Free-for-All, Juggernaut, One in the Chamber).
        public static bool IsFfaLike(GameModeType m) => m == GameModeType.FreeForAll || m == GameModeType.Juggernaut
                                                        || m == GameModeType.OneInTheChamber;
        // Kills that win a free-for-all mode (0 = none: One in the Chamber is last one standing).
        public static int KillTarget(GameModeType m) => m == GameModeType.FreeForAll ? FFA_KILL_TARGET
                                                        : m == GameModeType.Juggernaut ? JUGG_KILL_TARGET : 0;
        public bool IsMilsim => Mode == GameModeType.Milsim;
        // One BB = out with a raised hand (Milsim, and objective modes built on it such as Medic).
        public static bool IsHitRuleMode(GameModeType m) => m == GameModeType.Milsim || ObjectiveMode.UsesHitRule(m);
        public bool UsesHitRule => IsHitRuleMode(Mode);
        // Team score that wins the match: kills in TDM, hits in Milsim.
        public int TeamTarget => ObjectiveMode.HasObjective(Mode) ? ObjectiveMode.TargetFor(Mode)
                                 : IsMilsim ? MILSIM_HIT_TARGET : TDM_KILL_TARGET;

        // Server: the active objective changed a team score; end the match if a team reached the target.
        public void NotifyObjectiveScore()
        {
            if (nm == null || !nm.IsServer || CurrentPhase != Phase.InMatch) return;
            CheckTeamTarget();
            if (CurrentPhase == Phase.Results) BroadcastState();
        }

        // Team modes: block damage between teammates (friendly fire off).
        // Free-for-all objective modes may block some pairs too (Juggernaut: the hunters among themselves).
        public bool BlocksDamage(ulong attacker, ulong victim)
        {
            if (attacker == victim) return false;
            if (ObjectiveMode.BlocksDamageBetween(attacker, victim)) return true;
            if (!TeamMode) return false;
            if (!HasEntry(attacker) || !HasEntry(victim)) return false;
            return TeamOf(attacker) == TeamOf(victim);
        }

        public string NameFor(ulong clientId)
        {
            foreach (var e in roster) if (e.clientId == clientId) return e.name;
            return DefaultName(clientId);
        }

        static string DefaultName(ulong clientId) => clientId == 0 ? "Host" : "Player " + clientId;

        // Two players with the same name would confuse everything keyed by name (kill feed colours, the
        // "me" highlight, profile stats): a taken name gets a number, e.g. "Viper 2".
        string UniqueName(string n, ulong owner)
        {
            if (string.IsNullOrEmpty(n)) return n;
            bool Taken(string c)
            {
                foreach (var e in roster) if (e.clientId != owner && e.name == c) return true;
                return false;
            }
            if (!Taken(n)) return n;
            for (int k = 2; k < 100; k++)
            {
                string suffix = " " + k;
                string c = (n.Length + suffix.Length > 16 ? n.Substring(0, 16 - suffix.Length) : n) + suffix;
                if (!Taken(c)) return c;
            }
            return n;
        }

        static string Sanitize(string n)
        {
            if (string.IsNullOrWhiteSpace(n)) return "";
            n = n.Trim();
            if (n.Length > 16) n = n.Substring(0, 16);
            return n;
        }

        void OnDestroy()
        {
            if (nm != null)
            {
                nm.OnServerStarted      -= HandleServerStarted;
                nm.OnClientConnectedCallback  -= HandleClientConnected;
                nm.OnClientDisconnectCallback -= HandleClientDisconnected;
                nm.OnClientStopped      -= HandleClientStopped;
            }
        }
    }
}
