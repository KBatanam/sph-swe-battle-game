using Mirror;
using SphSwe.Gameplay;
using UnityEngine;

namespace SphSwe.Networking
{
    /// <summary>
    /// キャラクターの硬直と必殺技の共通クールダウンをホスト権威で同期する。
    /// サーバーは <see cref="StunStatus"/> と <see cref="SpecialAttackController"/> の
    /// 残り時間を書き込み、クライアントは受信値を適用する。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkCharacterStatus : NetworkBehaviour
    {
        [Header("References")]

        [SerializeField]
        private StunStatus stunStatus;

        [SerializeField]
        private SpecialAttackController specialAttackController;

        [SyncVar]
        private float synchronizedStunRemaining;

        [SyncVar]
        private float synchronizedCooldownRemaining;

        private void Awake()
        {
            syncDirection = SyncDirection.ServerToClient;

            if (stunStatus == null)
            {
                stunStatus = GetComponent<StunStatus>();
            }

            if (specialAttackController == null)
            {
                specialAttackController = GetComponent<SpecialAttackController>();
            }
        }

        private void Update()
        {
            if (isServer)
            {
                if (stunStatus != null)
                {
                    synchronizedStunRemaining = stunStatus.RemainingStunDuration;
                }

                if (specialAttackController != null)
                {
                    synchronizedCooldownRemaining =
                        specialAttackController.RemainingCooldownDuration;
                }

                return;
            }

            if (stunStatus != null)
            {
                stunStatus.SetAuthoritativeRemainingStunDuration(synchronizedStunRemaining);
            }

            if (specialAttackController != null)
            {
                specialAttackController.SetAuthoritativeRemainingCooldownDuration(
                    synchronizedCooldownRemaining
                );
            }
        }
    }
}
