using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SphSwe.Gameplay
{
    /// <summary>
    /// 共有 InputAction の Enable / Disable を参照カウントで管理する。
    /// 複数の PlayerController が同じアクションを共有しても、
    /// 他キャラクターの入力が無効化されないようにする。
    /// </summary>
    internal static class SharedInputActionLease
    {
        private static readonly Dictionary<InputAction, int> ReferenceCounts =
            new Dictionary<InputAction, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetReferenceCounts()
        {
            ReferenceCounts.Clear();
        }

        public static void Acquire(InputAction action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (ReferenceCounts.TryGetValue(action, out var count))
            {
                ReferenceCounts[action] = count + 1;
                return;
            }

            ReferenceCounts.Add(action, 1);
            action.Enable();
        }

        public static void Release(InputAction action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (!ReferenceCounts.TryGetValue(action, out var count) || count <= 0)
            {
                throw new InvalidOperationException(
                    "Input Action lease was released without a matching acquire."
                );
            }

            if (count > 1)
            {
                ReferenceCounts[action] = count - 1;
                return;
            }

            ReferenceCounts.Remove(action);
            action.Disable();
        }
    }
}
