using System;
using SphSwe.Simulation;
using SphSwe.Validation;
using UnityEngine;

namespace SphSwe.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class BattleScoreController : MonoBehaviour
    {
        [Header("References")]

        [SerializeField, Required]
        private SphSweSimulation simulation;

        [SerializeField, Required]
        private ObjectiveBall objectiveBall;

        [Header("Goal Detection")]

        [SerializeField, Min(0f)]
        private float goalDetectionDistanceFromBoundary = 0.05f;

        public int PlayerScore { get; private set; }
        public int EnemyScore { get; private set; }

        public event Action<int, int> ScoreChanged;

        /// <summary>
        /// スコアを0対0へ戻し、表示側へ変更を通知する。
        /// ネットワーク対戦では、ホストがカウントダウン開始時に呼び出す。
        /// </summary>
        public void ResetScores()
        {
            if (PlayerScore == 0 && EnemyScore == 0)
            {
                return;
            }

            PlayerScore = 0;
            EnemyScore = 0;
            ScoreChanged?.Invoke(PlayerScore, EnemyScore);
        }

        /// <summary>
        /// ホストが同期したスコアをクライアントへ適用する。
        /// クライアント側では得点計算を止めているため、
        /// 表示更新のためにこのメソッドだけがスコアを書き換える。
        /// </summary>
        public void SetAuthoritativeScores(int playerScore, int enemyScore)
        {
            playerScore = Mathf.Max(0, playerScore);
            enemyScore = Mathf.Max(0, enemyScore);

            if (PlayerScore == playerScore && EnemyScore == enemyScore)
            {
                return;
            }

            PlayerScore = playerScore;
            EnemyScore = enemyScore;
            ScoreChanged?.Invoke(PlayerScore, EnemyScore);
        }

        private void Awake()
        {
            ValidateReferences();
        }

        private void Update()
        {
            DetectGoal();
        }

        private void DetectGoal()
        {
            var localBallPosition = simulation.transform.InverseTransformPoint(objectiveBall.transform.position);
            var halfSimulationAreaSize = simulation.SimulationAreaSize * 0.5f;
            var minimumPosition = simulation.SimulationCenter - halfSimulationAreaSize;
            var maximumPosition = simulation.SimulationCenter + halfSimulationAreaSize;

            if (localBallPosition.z >= maximumPosition.y - goalDetectionDistanceFromBoundary)
            {
                AddPlayerScore();
                return;
            }

            if (localBallPosition.z <= minimumPosition.y + goalDetectionDistanceFromBoundary)
            {
                AddEnemyScore();
            }
        }

        private void AddPlayerScore()
        {
            PlayerScore++;
            CompleteScoring();
        }

        private void AddEnemyScore()
        {
            EnemyScore++;
            CompleteScoring();
        }

        private void CompleteScoring()
        {
            objectiveBall.ResetToSimulationCenter();
            ScoreChanged?.Invoke(PlayerScore, EnemyScore);
        }

        private void ValidateReferences()
        {
            if (simulation == null)
            {
                throw new InvalidOperationException("Simulation is not assigned.");
            }

            if (objectiveBall == null)
            {
                throw new InvalidOperationException("Objective Ball is not assigned.");
            }
        }

        private void OnValidate()
        {
            goalDetectionDistanceFromBoundary = Mathf.Max(0f, goalDetectionDistanceFromBoundary);
        }
    }
}