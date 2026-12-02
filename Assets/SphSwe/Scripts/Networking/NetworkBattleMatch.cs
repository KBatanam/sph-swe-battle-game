using System;
using Mirror;
using SphSwe.Gameplay;
using UnityEngine;

namespace SphSwe.Networking
{
    /// <summary>ネットワーク対戦の試合進行状態。</summary>
    public enum NetworkBattleMatchState
    {
        WaitingForPlayers = 0,
        Countdown = 1,
        Playing = 2,
        Finished = 3,
    }

    /// <summary>試合の勝者。Noneは未決着を表す。</summary>
    public enum NetworkBattleMatchWinner
    {
        None = 0,
        Near = 1,
        Far = 2,
    }

    /// <summary>
    /// ホスト権威で試合の進行を管理する。
    /// 2人目の接続でカウントダウンを開始し、先取点に到達した側を勝者とする。
    /// スコアは <see cref="BattleScoreController"/> の値をホストが同期し、
    /// クライアントは受信値だけを表示する。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkBattleMatch : NetworkBehaviour
    {
        [Header("References")]

        [SerializeField]
        private BattleScoreController battleScoreController;

        [SerializeField]
        private ObjectiveBall objectiveBall;

        [Header("Match Rules")]

        [SerializeField, Min(1)]
        private int targetScore = 5;

        [SerializeField, Min(0f)]
        private float countdownSeconds = 3f;

        [SyncVar]
        private byte synchronizedState;

        [SyncVar]
        private float synchronizedCountdownRemaining;

        [SyncVar]
        private int synchronizedPlayerScore;

        [SyncVar]
        private int synchronizedEnemyScore;

        [SyncVar]
        private byte synchronizedWinner;

        private NetworkBattleMatchState lastNotifiedState;
        private int lastAppliedClientPlayerScore = -1;
        private int lastAppliedClientEnemyScore = -1;

        public NetworkBattleMatchState State => (NetworkBattleMatchState)synchronizedState;

        public float CountdownRemaining => synchronizedCountdownRemaining;

        public int PlayerScore => synchronizedPlayerScore;

        public int EnemyScore => synchronizedEnemyScore;

        public NetworkBattleMatchWinner Winner =>
            (NetworkBattleMatchWinner)synchronizedWinner;

        public int TargetScore => targetScore;

        public event Action<NetworkBattleMatchState> StateChanged;

        private void Awake()
        {
            if (battleScoreController == null)
            {
                battleScoreController = FindFirstObjectByType<BattleScoreController>();
            }

            if (objectiveBall == null)
            {
                objectiveBall = FindFirstObjectByType<ObjectiveBall>();
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            if (battleScoreController != null)
            {
                battleScoreController.ScoreChanged += OnScoreChanged;
            }

            ResetToWaiting();
        }

        public override void OnStopServer()
        {
            if (battleScoreController != null)
            {
                battleScoreController.ScoreChanged -= OnScoreChanged;
            }

            base.OnStopServer();
        }

        /// <summary>
        /// ホストが結果画面から再戦を開始する。
        /// クライアントからの開始は受け付けず、ホストだけが試合を進められる。
        /// </summary>
        public void RequestRematch()
        {
            if (!isServer || State != NetworkBattleMatchState.Finished)
            {
                return;
            }

            BeginCountdown();
        }

        private void Update()
        {
            if (isServer)
            {
                UpdateServer();
            }

            ApplyGameplayGate();
            NotifyStateChangedIfNeeded();
        }

        private void UpdateServer()
        {
            var playerCount = NetworkServer.connections.Count;

            switch (State)
            {
                case NetworkBattleMatchState.WaitingForPlayers:
                    if (playerCount >= 2)
                    {
                        BeginCountdown();
                    }

                    break;

                case NetworkBattleMatchState.Countdown:
                    if (playerCount < 2)
                    {
                        ResetToWaiting();
                        break;
                    }

                    synchronizedCountdownRemaining = Mathf.Max(
                        0f,
                        synchronizedCountdownRemaining - Time.deltaTime
                    );

                    if (synchronizedCountdownRemaining <= 0f)
                    {
                        BeginPlaying();
                    }

                    break;

                case NetworkBattleMatchState.Playing:
                    if (playerCount < 2)
                    {
                        ResetToWaiting();
                        break;
                    }

                    if (synchronizedPlayerScore >= targetScore)
                    {
                        Finish(NetworkBattleMatchWinner.Near);
                    }
                    else if (synchronizedEnemyScore >= targetScore)
                    {
                        Finish(NetworkBattleMatchWinner.Far);
                    }

                    break;

                case NetworkBattleMatchState.Finished:
                    if (playerCount < 2)
                    {
                        ResetToWaiting();
                    }

                    break;
            }
        }

        private void BeginCountdown()
        {
            ResetScoresAndBall();
            synchronizedWinner = (byte)NetworkBattleMatchWinner.None;
            synchronizedCountdownRemaining = Mathf.Max(0f, countdownSeconds);
            synchronizedState = (byte)NetworkBattleMatchState.Countdown;

            LogMatch("countdown");
        }

        private void BeginPlaying()
        {
            synchronizedCountdownRemaining = 0f;
            synchronizedState = (byte)NetworkBattleMatchState.Playing;

            LogMatch("playing");
        }

        private void Finish(NetworkBattleMatchWinner winner)
        {
            if (State == NetworkBattleMatchState.Finished)
            {
                return;
            }

            synchronizedWinner = (byte)winner;
            synchronizedState = (byte)NetworkBattleMatchState.Finished;

            LogMatch("finished");
        }

        private void ResetToWaiting()
        {
            ResetScoresAndBall();
            synchronizedWinner = (byte)NetworkBattleMatchWinner.None;
            synchronizedCountdownRemaining = 0f;
            synchronizedState = (byte)NetworkBattleMatchState.WaitingForPlayers;

            LogMatch("waiting");
        }

        private void ResetScoresAndBall()
        {
            if (battleScoreController != null)
            {
                battleScoreController.ResetScores();
            }

            if (objectiveBall != null)
            {
                objectiveBall.ResetToSimulationCenter();
            }
        }

        private void OnScoreChanged(int playerScore, int enemyScore)
        {
            synchronizedPlayerScore = playerScore;
            synchronizedEnemyScore = enemyScore;

            if (!isServer || State != NetworkBattleMatchState.Playing)
            {
                return;
            }

            if (playerScore >= targetScore)
            {
                Finish(NetworkBattleMatchWinner.Near);
            }
            else if (enemyScore >= targetScore)
            {
                Finish(NetworkBattleMatchWinner.Far);
            }
        }

        private void ApplyGameplayGate()
        {
            var gameplayEnabled = State == NetworkBattleMatchState.Playing;

            if (isServer)
            {
                if (battleScoreController != null)
                {
                    battleScoreController.enabled = gameplayEnabled;
                }

                if (objectiveBall != null)
                {
                    objectiveBall.enabled = gameplayEnabled;
                }
            }
            else if (battleScoreController != null &&
                (lastAppliedClientPlayerScore != PlayerScore ||
                 lastAppliedClientEnemyScore != EnemyScore))
            {
                lastAppliedClientPlayerScore = PlayerScore;
                lastAppliedClientEnemyScore = EnemyScore;
                battleScoreController.SetAuthoritativeScores(PlayerScore, EnemyScore);
            }

            var characters = FindObjectsByType<NetworkBattleCharacter>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

            for (var index = 0; index < characters.Length; index++)
            {
                characters[index].SetMatchInputEnabled(gameplayEnabled);
            }
        }

        private void NotifyStateChangedIfNeeded()
        {
            if (lastNotifiedState == State)
            {
                return;
            }

            lastNotifiedState = State;

            LogMatch($"state-change side={(isServer ? "server" : "client")}");

            StateChanged?.Invoke(State);
        }

        private void LogMatch(string action)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log(
                $"NETDIAG match action={action} state={State} " +
                $"playerScore={PlayerScore} enemyScore={EnemyScore} " +
                $"winner={Winner} countdown={CountdownRemaining:0.00}",
                this
            );
#endif
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            targetScore = Mathf.Max(1, targetScore);
            countdownSeconds = Mathf.Max(0f, countdownSeconds);
        }
    }
}
