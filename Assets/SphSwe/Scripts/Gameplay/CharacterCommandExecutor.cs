using System;
using SphSwe.Validation;
using UnityEngine;

namespace SphSwe.Gameplay
{
    /// <summary>
    /// キャラクターへの操作要求を既存コンポーネントへ委譲する窓口。
    /// 硬直・クールタイム・空スロットなどの拒否判定は各コンポーネント側に残す。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterCommandExecutor : MonoBehaviour, ICharacterCommandTarget
    {
        [Header("References")]

        [SerializeField, Required]
        private BattleCharacterMotor characterMotor;

        [SerializeField, Required]
        private WaveGenerator waveGenerator;

        [SerializeField, Required]
        private SpecialAttackController specialAttackController;

        public bool IsSpecialAttackReady => specialAttackController.IsReady;

        public void SetHorizontalDirection(float direction)
        {
            characterMotor.SetHorizontalDirection(direction);
        }

        public bool TryGenerateWave()
        {
            return waveGenerator.TryGenerateWave();
        }

        public bool TryUseSelectedSpecialAttack()
        {
            return specialAttackController.TryUseSelectedSpecialAttack();
        }

        public void SelectPreviousSpecialAttackSlot()
        {
            specialAttackController.SelectPreviousSlot();
        }

        public void SelectNextSpecialAttackSlot()
        {
            specialAttackController.SelectNextSlot();
        }

        private void Awake()
        {
            ValidateReferences();
        }

        private void ValidateReferences()
        {
            if (characterMotor == null)
            {
                throw new InvalidOperationException("Character Motor is not assigned.");
            }

            if (waveGenerator == null)
            {
                throw new InvalidOperationException("Wave Generator is not assigned.");
            }

            if (specialAttackController == null)
            {
                throw new InvalidOperationException("Special Attack Controller is not assigned.");
            }
        }
    }
}
