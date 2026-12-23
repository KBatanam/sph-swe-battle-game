using System.Collections.Generic;
using SphSwe.Validation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SphSwe.Gameplay
{
    /// <summary>
    /// ローカルプレイヤーの Input System 入力を
    /// <see cref="ICharacterInputSource"/> として供給する。
    /// 購読ライフサイクルは <see cref="SetInputEnabled"/> で管理する。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour, ICharacterInputSource
    {
        [Header("Input Actions")]

        [SerializeField, Required]
        private InputActionReference movementAction;

        [SerializeField, Required]
        private InputActionReference generateWaveAction;

        [SerializeField, Required]
        private InputActionReference useSpecialAttackAction;

        [SerializeField, Required]
        private InputActionReference selectSpecialAttackAction;

        /// <summary>
        /// 左右移動入力に掛ける符号。
        /// ネットワーク対戦でフィールドを反転して操作する側では -1 に設定する。
        /// </summary>
        public float MovementInputSign { get; set; } = 1f;

        private enum PlayerInputEventType
        {
            GenerateWave,
            UseSpecialAttack,
            SelectSpecialAttack,
        }

        private readonly struct PlayerInputEvent
        {
            public PlayerInputEvent(PlayerInputEventType type, float value)
            {
                Type = type;
                Value = value;
            }

            public PlayerInputEventType Type { get; }

            public float Value { get; }
        }

        private readonly List<PlayerInputEvent> pendingEvents = new List<PlayerInputEvent>(8);
        private bool inputEnabled;

        private void Awake()
        {
            ValidateReferences();
        }

        private void OnDestroy()
        {
            if (inputEnabled)
            {
                SetInputEnabled(false);
            }
            else
            {
                pendingEvents.Clear();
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

                pendingEvents.Clear();

                SharedInputActionLease.Acquire(movementAction.action);
                SharedInputActionLease.Acquire(generateWaveAction.action);
                SharedInputActionLease.Acquire(useSpecialAttackAction.action);
                SharedInputActionLease.Acquire(selectSpecialAttackAction.action);

                generateWaveAction.action.performed += OnGenerateWaveActionPerformed;
                useSpecialAttackAction.action.performed += OnUseSpecialAttackActionPerformed;
                selectSpecialAttackAction.action.performed += OnSelectSpecialAttackActionPerformed;

                inputEnabled = true;
                return;
            }

            if (!inputEnabled)
            {
                pendingEvents.Clear();
                return;
            }

            generateWaveAction.action.performed -= OnGenerateWaveActionPerformed;
            useSpecialAttackAction.action.performed -= OnUseSpecialAttackActionPerformed;
            selectSpecialAttackAction.action.performed -= OnSelectSpecialAttackActionPerformed;

            SharedInputActionLease.Release(movementAction.action);
            SharedInputActionLease.Release(generateWaveAction.action);
            SharedInputActionLease.Release(useSpecialAttackAction.action);
            SharedInputActionLease.Release(selectSpecialAttackAction.action);

            pendingEvents.Clear();
            inputEnabled = false;
        }

        public void ApplyInput(ICharacterCommandTarget target, float deltaTime)
        {
            var movementInput = movementAction.action.ReadValue<Vector2>();

            target.SetHorizontalDirection(
                movementInput.x * MovementInputSign
            );

            for (var index = 0; index < pendingEvents.Count; index++)
            {
                var inputEvent = pendingEvents[index];

                switch (inputEvent.Type)
                {
                    case PlayerInputEventType.GenerateWave:
                        ApplyGenerateWave(target);
                        break;

                    case PlayerInputEventType.UseSpecialAttack:
                        ApplyUseSpecialAttack(target);
                        break;

                    case PlayerInputEventType.SelectSpecialAttack:
                        ApplySelectSpecialAttack(target, inputEvent.Value);
                        break;
                }
            }

            pendingEvents.Clear();
        }

        private void ApplyGenerateWave(ICharacterCommandTarget target)
        {
            var waveGenerationRequested = target.TryGenerateWave();

#if UNITY_EDITOR
            if (waveGenerationRequested)
            {
                Debug.Log(
                    "Wave generation input performed.",
                    this
                );
            }
#endif
        }

        private void ApplyUseSpecialAttack(ICharacterCommandTarget target)
        {
            var specialAttackUsed = target.TryUseSelectedSpecialAttack();

#if UNITY_EDITOR
            if (specialAttackUsed)
            {
                Debug.Log("Selected special attack used.", this);
            }
#endif
        }

        private static void ApplySelectSpecialAttack(
            ICharacterCommandTarget target,
            float selectionDirection)
        {
            if (selectionDirection > 0f)
            {
                target.SelectPreviousSpecialAttackSlot();
            }
            else if (selectionDirection < 0f)
            {
                target.SelectNextSpecialAttackSlot();
            }
        }

        private void OnGenerateWaveActionPerformed(InputAction.CallbackContext context)
        {
            pendingEvents.Add(
                new PlayerInputEvent(PlayerInputEventType.GenerateWave, 0f)
            );
        }

        private void OnUseSpecialAttackActionPerformed(InputAction.CallbackContext context)
        {
            pendingEvents.Add(
                new PlayerInputEvent(PlayerInputEventType.UseSpecialAttack, 0f)
            );
        }

        private void OnSelectSpecialAttackActionPerformed(InputAction.CallbackContext context)
        {
            pendingEvents.Add(
                new PlayerInputEvent(
                    PlayerInputEventType.SelectSpecialAttack,
                    context.ReadValue<float>()
                )
            );
        }

        private void ValidateReferences()
        {
            if (movementAction == null)
            {
                throw new System.InvalidOperationException("Movement Action is not assigned.");
            }

            if (generateWaveAction == null)
            {
                throw new System.InvalidOperationException("Generate Wave Action is not assigned.");
            }

            if (useSpecialAttackAction == null)
            {
                throw new System.InvalidOperationException("Use Special Attack Action is not assigned.");
            }

            if (selectSpecialAttackAction == null)
            {
                throw new System.InvalidOperationException("Select Special Attack Action is not assigned.");
            }
        }
    }
}
