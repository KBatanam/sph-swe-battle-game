#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Mirror;
using SphSwe.Gameplay;
using SphSwe.Simulation;
using UnityEngine;

namespace SphSwe.Networking
{
    /// <summary>
    /// M4の試合進行を自動検証するためのドライバ。
    /// ホスト側だけで動作し、実際の得点判定を通るように目的球をゴール境界へ移動させる。
    /// 決着後は一定時間で再戦を要求する。
    /// 通常のプレイヤービルドには含まれない。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkBattleMatchTestDriver : MonoBehaviour
    {
        [SerializeField, Min(0.1f)]
        private float goalIntervalSeconds = 0.9f;

        [SerializeField, Min(0.1f)]
        private float rematchDelaySeconds = 2f;

        [SerializeField, Min(0f)]
        private float goalBoundaryInset = 0.01f;

        private NetworkBattleMatch match;
        private ObjectiveBall objectiveBall;
        private SphSweSimulation simulation;
        private float nextGoalAt;
        private float forcedGoalAt;
        private float finishedAt = -1f;
        private bool rematchRequested;
        private bool waitingForScore;
        private bool forceNearGoal = true;
        private int playerScoreBeforeGoal;
        private int enemyScoreBeforeGoal;

        private void Update()
        {
            if (!NetworkServer.active)
            {
                return;
            }

            if (match == null)
            {
                match = FindFirstObjectByType<NetworkBattleMatch>();
            }

            if (objectiveBall == null)
            {
                objectiveBall = FindFirstObjectByType<ObjectiveBall>();
            }

            if (simulation == null)
            {
                simulation = FindFirstObjectByType<SphSweSimulation>();
            }

            if (match == null || objectiveBall == null || simulation == null)
            {
                return;
            }

            switch (match.State)
            {
                case NetworkBattleMatchState.WaitingForPlayers:
                    ResetDriverState();
                    break;

                case NetworkBattleMatchState.Countdown:
                    waitingForScore = false;
                    finishedAt = -1f;
                    nextGoalAt = Time.time + Mathf.Max(0.1f, goalIntervalSeconds);
                    break;

                case NetworkBattleMatchState.Playing:
                    UpdatePlaying();
                    break;

                case NetworkBattleMatchState.Finished:
                    UpdateFinished();
                    break;
            }
        }

        private void UpdatePlaying()
        {
            if (rematchRequested)
            {
                rematchRequested = false;
                waitingForScore = false;
            }

            if (waitingForScore)
            {
                var scoreChanged =
                    match.PlayerScore != playerScoreBeforeGoal ||
                    match.EnemyScore != enemyScoreBeforeGoal;
                var forceTimeout = Time.time - forcedGoalAt > 2f;

                if (scoreChanged)
                {
                    waitingForScore = false;
                    nextGoalAt = Time.time + Mathf.Max(0.1f, goalIntervalSeconds);
                }
                else if (forceTimeout)
                {
                    ForceGoal();
                }

                return;
            }

            if (Time.time < nextGoalAt)
            {
                return;
            }

            waitingForScore = true;
            playerScoreBeforeGoal = match.PlayerScore;
            enemyScoreBeforeGoal = match.EnemyScore;
            ForceGoal();
        }

        private void UpdateFinished()
        {
            if (finishedAt < 0f)
            {
                finishedAt = Time.time;
            }

            if (rematchRequested || Time.time - finishedAt < rematchDelaySeconds)
            {
                return;
            }

            rematchRequested = true;
            Debug.Log(
                $"NETDIAG matchtest action=rematch winner={match.Winner} " +
                $"playerScore={match.PlayerScore} enemyScore={match.EnemyScore}"
            );
            match.RequestRematch();
        }

        private void ForceGoal()
        {
            forcedGoalAt = Time.time;

            var simulationTransform = simulation.transform;
            var localPosition = simulationTransform.InverseTransformPoint(
                objectiveBall.transform.position
            );
            var halfAreaSize = simulation.SimulationAreaSize * 0.5f;
            var sideSign = forceNearGoal ? 1f : -1f;

            localPosition.x = simulation.SimulationCenter.x;
            localPosition.z =
                simulation.SimulationCenter.y +
                sideSign * (halfAreaSize.y - goalBoundaryInset);

            objectiveBall.transform.position = simulationTransform.TransformPoint(
                localPosition
            );

            Debug.Log(
                $"NETDIAG matchtest action=force-goal side={(forceNearGoal ? "Near" : "Far")} " +
                $"z={localPosition.z:0.000}"
            );

            forceNearGoal = !forceNearGoal;
        }

        private void ResetDriverState()
        {
            waitingForScore = false;
            rematchRequested = false;
            finishedAt = -1f;
            nextGoalAt = 0f;
        }
    }
}
#endif
