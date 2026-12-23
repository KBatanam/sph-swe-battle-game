using System;
using SphSwe.Validation;
using UnityEngine;

namespace SphSwe.Gameplay
{
    /// <summary>
    /// キャラクターごとの入力ソースと操作窓口を接続する。
    /// 論理的な入力有効状態と Unity のライフサイクル状態を分離して管理する。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class CharacterInputDriver : MonoBehaviour
    {
        [Header("References")]

        [SerializeField, Required]
        private CharacterCommandExecutor commandExecutor;

        // Unityはインターフェース型のコンポーネント参照をシリアライズできないため、
        // MonoBehaviour参照として保持し、AwakeでICharacterInputSourceへキャスト・検証する。
        [SerializeField, Required]
        private MonoBehaviour inputSourceBehaviour;

        [Header("Initial State")]

        [Tooltip(
            "ネットワーク用 PlayerCube プレハブでは false、"
            + "オフライン用シーンインスタンスと EnemyCube プレハブでは true にする。"
        )]
        [SerializeField]
        private bool inputEnabledAtStart;

        private ICharacterInputSource currentSource;
        private bool isLifecycleActive;

        /// <summary>論理的な入力有効状態。SetInputEnabled でのみ変更する。</summary>
        public bool IsInputEnabled { get; private set; }

        /// <summary>実際に入力ソースへ有効状態を適用済みかどうか。</summary>
        public bool IsInputActive { get; private set; }

        /// <summary>現在設定されている入力ソースのコンポーネント参照。</summary>
        public MonoBehaviour InputSourceBehaviour => inputSourceBehaviour;

        /// <summary>
        /// 論理的な入力有効状態を変更する。
        /// false の場合は既に false でも移動方向を必ず0へ戻す。
        /// </summary>
        public void SetInputEnabled(bool enabled)
        {
            IsInputEnabled = enabled;

            if (!enabled && commandExecutor != null)
            {
                commandExecutor.SetHorizontalDirection(0f);
            }

            RefreshEffectiveState();
        }

        /// <summary>
        /// 入力ソースを実行時に差し替える。検証に失敗した場合は現在の状態を変更しない。
        /// </summary>
        public void SetInputSource(MonoBehaviour sourceBehaviour)
        {
            if (sourceBehaviour == null)
            {
                throw new ArgumentNullException(nameof(sourceBehaviour));
            }

            if (sourceBehaviour is not ICharacterInputSource newSource)
            {
                throw new InvalidOperationException(
                    $"{sourceBehaviour.GetType().Name} does not implement {nameof(ICharacterInputSource)}."
                );
            }

            if (ReferenceEquals(inputSourceBehaviour, sourceBehaviour))
            {
                return;
            }

            DeactivateSourceForReplacement();

            if (commandExecutor != null)
            {
                commandExecutor.SetHorizontalDirection(0f);
            }

            inputSourceBehaviour = sourceBehaviour;
            currentSource = newSource;

            RefreshEffectiveState();
        }

        private void Awake()
        {
            ValidateReferences();

            currentSource = inputSourceBehaviour as ICharacterInputSource;

            if (currentSource == null)
            {
                throw new InvalidOperationException(
                    $"Input Source Behaviour ({inputSourceBehaviour.GetType().Name}) "
                    + $"does not implement {nameof(ICharacterInputSource)}."
                );
            }

            IsInputEnabled = inputEnabledAtStart;
            IsInputActive = false;
        }

        private void OnEnable()
        {
            isLifecycleActive = true;
            RefreshEffectiveState();
        }

        private void OnDisable()
        {
            isLifecycleActive = false;
            RefreshEffectiveState();

            if (commandExecutor != null)
            {
                commandExecutor.SetHorizontalDirection(0f);
            }
        }

        private void OnDestroy()
        {
            if (!isLifecycleActive)
            {
                return;
            }

            isLifecycleActive = false;

            if (commandExecutor == null)
            {
                if (IsInputActive)
                {
                    IsInputActive = false;

                    if (inputSourceBehaviour != null && currentSource != null)
                    {
                        currentSource.SetInputEnabled(false);
                    }
                }

                return;
            }

            RefreshEffectiveState();
            commandExecutor.SetHorizontalDirection(0f);
        }

        private void Update()
        {
            RefreshEffectiveState();

            if (!IsInputActive)
            {
                return;
            }

            currentSource.ApplyInput(commandExecutor, Time.deltaTime);
        }

        private void RefreshEffectiveState()
        {
            var hasValidSource =
                inputSourceBehaviour != null && currentSource != null;

            var shouldBeActive =
                IsInputEnabled
                && isLifecycleActive
                && isActiveAndEnabled
                && commandExecutor != null
                && hasValidSource
                && inputSourceBehaviour.isActiveAndEnabled;

            if (shouldBeActive == IsInputActive)
            {
                return;
            }

            IsInputActive = shouldBeActive;

            if (shouldBeActive)
            {
                currentSource.SetInputEnabled(true);
                return;
            }

            if (hasValidSource)
            {
                currentSource.SetInputEnabled(false);
            }

            if (commandExecutor != null)
            {
                commandExecutor.SetHorizontalDirection(0f);
            }
        }

        private void DeactivateSourceForReplacement()
        {
            if (!IsInputActive)
            {
                return;
            }

            IsInputActive = false;

            if (inputSourceBehaviour != null && currentSource != null)
            {
                currentSource.SetInputEnabled(false);
            }
        }

        private void ValidateReferences()
        {
            if (commandExecutor == null)
            {
                throw new InvalidOperationException("Command Executor is not assigned.");
            }

            if (inputSourceBehaviour == null)
            {
                throw new InvalidOperationException("Input Source Behaviour is not assigned.");
            }
        }
    }
}
