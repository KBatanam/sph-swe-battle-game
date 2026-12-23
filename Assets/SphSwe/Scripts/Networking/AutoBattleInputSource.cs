using UnityEngine;

namespace SphSwe.Networking
{
    /// <summary>
    /// ネットワーク検証用の自動移動・自動操作を供給する入力ソース。
    /// 通常プレイでは使用せず、NetworkBattleAutoStartRunner が実行時に追加する。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AutoBattleInputSource : MonoBehaviour, SphSwe.Gameplay.ICharacterInputSource
    {
        private float autoMoveSpeed;
        private float autoActionIntervalSeconds;
        private float elapsed;
        private float nextActionAt;
        private bool inputEnabled;

        public void Configure(float autoMoveSpeed, float autoActionIntervalSeconds)
        {
            this.autoMoveSpeed = autoMoveSpeed;
            this.autoActionIntervalSeconds = autoActionIntervalSeconds;

            if (!inputEnabled)
            {
                elapsed = 0f;
                nextActionAt = 0f;
            }
        }

        public void SetInputEnabled(bool enabled)
        {
            if (enabled)
            {
                if (inputEnabled)
                {
                    return;
                }

                inputEnabled = true;
            }
            else
            {
                inputEnabled = false;
            }

            elapsed = 0f;
            nextActionAt = 0f;
        }

        public void ApplyInput(SphSwe.Gameplay.ICharacterCommandTarget target, float deltaTime)
        {
            elapsed += deltaTime;

            if (autoMoveSpeed > 0f)
            {
                target.SetHorizontalDirection(
                    Mathf.Sin(elapsed * autoMoveSpeed * Mathf.PI)
                );
            }

            if (autoActionIntervalSeconds <= 0f || elapsed < nextActionAt)
            {
                return;
            }

            nextActionAt = elapsed + Mathf.Max(1f, autoActionIntervalSeconds);

            var waveGenerated = target.TryGenerateWave();
            var specialAttackUsed = target.TryUseSelectedSpecialAttack();

            Debug.Log(
                $"NETDIAG action=autoact wave={waveGenerated} specialAttack={specialAttackUsed}"
            );
        }
    }
}
