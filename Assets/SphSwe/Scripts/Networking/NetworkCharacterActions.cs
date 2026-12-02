using Mirror;
using SphSwe.Gameplay;
using SphSwe.Gpu;
using UnityEngine;

namespace SphSwe.Networking
{
    /// <summary>
    /// ローカルプレイヤーが発生させた波と必殺技の使用を、
    /// ホスト権威の流体シミュレーションへ転送する。
    /// 自分の画面では即座に作用し、サーバー側でも同じ処理を適用する。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkCharacterActions : NetworkBehaviour
    {
        [Header("References")]

        [SerializeField]
        private WaveGenerator waveGenerator;

        [SerializeField]
        private SpecialAttackController specialAttackController;

        [SerializeField]
        private SphSweGpuSimulation gpuSimulation;

        private void Awake()
        {
            if (waveGenerator == null)
            {
                waveGenerator = GetComponent<WaveGenerator>();
            }

            if (specialAttackController == null)
            {
                specialAttackController = GetComponent<SpecialAttackController>();
            }

            if (gpuSimulation == null)
            {
                gpuSimulation = FindFirstObjectByType<SphSweGpuSimulation>();
            }
        }

        public override void OnStartLocalPlayer()
        {
            base.OnStartLocalPlayer();

            if (waveGenerator != null)
            {
                waveGenerator.WaveGenerated += OnLocalWaveGenerated;
            }

            if (specialAttackController != null)
            {
                specialAttackController.SpecialAttackUsed += OnLocalSpecialAttackUsed;
            }
        }

        public override void OnStopClient()
        {
            if (waveGenerator != null)
            {
                waveGenerator.WaveGenerated -= OnLocalWaveGenerated;
            }

            if (specialAttackController != null)
            {
                specialAttackController.SpecialAttackUsed -= OnLocalSpecialAttackUsed;
            }

            base.OnStopClient();
        }

        private void OnLocalWaveGenerated(Vector2 center, Vector2 direction, float radius, float strength)
        {
            if (isServer)
            {
                return;
            }

            CmdGenerateWave(center, direction, radius, strength);
        }

        private void OnLocalSpecialAttackUsed()
        {
            if (isServer)
            {
                return;
            }

            CmdUseSpecialAttack();
        }

        [Command]
        private void CmdGenerateWave(Vector2 center, Vector2 direction, float radius, float strength)
        {
            if (gpuSimulation == null)
            {
                return;
            }

            gpuSimulation.TryApplyWaveImpulse(center, direction, radius, strength);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log(
                $"NETDIAG command=wave applied center={center} strength={strength}",
                this
            );
#endif
        }

        [Command]
        private void CmdUseSpecialAttack()
        {
            if (specialAttackController == null)
            {
                return;
            }

            var used = specialAttackController.TryUseSelectedSpecialAttack();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log($"NETDIAG command=special-attack applied used={used}", this);
#endif
        }
    }
}
