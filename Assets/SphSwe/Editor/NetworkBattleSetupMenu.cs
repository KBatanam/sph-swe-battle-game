using System;
using System.Collections.Generic;
using kcp2k;
using Mirror;
using SphSwe.Gameplay;
using SphSwe.Networking;
using SphSwe.UserInterface;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace SphSwe.Editor
{
    /// <summary>
    /// ネットワーク対戦に必要なコンポーネントと参照をシーンおよびプレハブへ設定する。
    /// 手作業での配線ミスを減らすため、Editorメニューから一度に適用する。
    /// </summary>
    public static class NetworkBattleSetupMenu
    {
        private const string NetworkManagerObjectName = "Network Manager";
        private const string PlayerCubeObjectName = "PlayerCube";
        private const string EnemyCubeObjectName = "EnemyCube";
        private const string ObjectiveBallObjectName = "ObjectiveBall";
        private const string PlayerCubePrefabPath =
            "Assets/SphSwe/Model/Player/Prefab/PlayerCube.prefab";
        private const string ScenePath = "Assets/SphSwe/Scenes/sph_swe.unity";

        [MenuItem("Tools/Battle/Setup/Configure Network Battle")]
        private static void ConfigureNetworkBattle()
        {
            var playerCube = FindRequiredGameObject(PlayerCubeObjectName);
            var enemyCube = FindRequiredGameObject(EnemyCubeObjectName);
            var objectiveBall = FindRequiredGameObject(ObjectiveBallObjectName);

            var playerPrefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerCubePrefabPath);

            if (playerPrefabAsset == null)
            {
                throw new InvalidOperationException(
                    $"PlayerCube prefab was not found at {PlayerCubePrefabPath}."
                );
            }

            ConfigurePlayerPrefab(playerPrefabAsset);
            ConfigureNetworkManager(playerPrefabAsset, playerCube, enemyCube);
            RemoveNetworkComponents(playerCube);
            ConfigureOfflinePlayerInstance(playerCube);
            ConfigureObjectiveBall(objectiveBall);

            var match = ConfigureMatch(objectiveBall);
            ConfigureMatchHud(match);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(playerCube.scene);

            Debug.Log("Network battle setup completed.");
        }

        /// <summary>
        /// バッチモードからシーンを開いてネットワーク対戦の配線を適用する。
        /// </summary>
        public static void ConfigureNetworkBattleBatch()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ConfigureNetworkBattle();
            EditorSceneManager.SaveScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene()
            );
            AssetDatabase.SaveAssets();

            Debug.Log("Network battle batch setup completed.");
        }

        private static void ConfigurePlayerPrefab(GameObject playerPrefabAsset)
        {
            var prefabPath = AssetDatabase.GetAssetPath(playerPrefabAsset);
            var prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);

            try
            {
                EnsureComponent<NetworkIdentity>(prefabRoot);
                var networkCharacter = EnsureComponent<NetworkBattleCharacter>(prefabRoot);
                EnsureComponent<NetworkCharacterMovement>(prefabRoot);
                EnsureComponent<NetworkCharacterStatus>(prefabRoot);
                EnsureComponent<NetworkCharacterActions>(prefabRoot);

                var playerController = GetRequiredComponent<PlayerController>(prefabRoot);
                var commandExecutor = EnsureComponent<CharacterCommandExecutor>(prefabRoot);
                var inputDriver = EnsureComponent<CharacterInputDriver>(prefabRoot);

                var serializedExecutor = new SerializedObject(commandExecutor);
                SetObjectReference(
                    serializedExecutor,
                    "characterMotor",
                    GetRequiredComponent<BattleCharacterMotor>(prefabRoot)
                );
                SetObjectReference(
                    serializedExecutor,
                    "waveGenerator",
                    GetRequiredComponent<WaveGenerator>(prefabRoot)
                );
                SetObjectReference(
                    serializedExecutor,
                    "specialAttackController",
                    GetRequiredComponent<SpecialAttackController>(prefabRoot)
                );
                serializedExecutor.ApplyModifiedProperties();

                var serializedDriver = new SerializedObject(inputDriver);
                SetObjectReference(serializedDriver, "commandExecutor", commandExecutor);
                SetObjectReference(
                    serializedDriver,
                    "inputSourceBehaviour",
                    playerController
                );
                SetBoolean(serializedDriver, "inputEnabledAtStart", false);
                serializedDriver.ApplyModifiedProperties();

                var serializedCharacter = new SerializedObject(networkCharacter);
                SetObjectReference(serializedCharacter, "inputDriver", inputDriver);
                SetObjectReference(serializedCharacter, "playerController", playerController);
                serializedCharacter.ApplyModifiedProperties();

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            AssetDatabase.ImportAsset(prefabPath);
        }

        private static void ConfigureOfflinePlayerInstance(GameObject playerCube)
        {
            var inputDriver = GetRequiredComponent<CharacterInputDriver>(playerCube);
            var serializedDriver = new SerializedObject(inputDriver);
            SetBoolean(serializedDriver, "inputEnabledAtStart", true);
            serializedDriver.ApplyModifiedProperties();

            RemoveStalePropertyModifications(
                playerCube,
                new HashSet<string>
                {
                    "enemyController",
                    "characterMotor",
                    "waveGenerator",
                    "specialAttackController",
                }
            );

            EditorUtility.SetDirty(inputDriver);
        }

        private static void RemoveStalePropertyModifications(
            GameObject instance,
            HashSet<string> removedPropertyPaths)
        {
            var modifications = PrefabUtility.GetPropertyModifications(instance);

            if (modifications == null || modifications.Length == 0)
            {
                return;
            }

            var filteredModifications = new List<PropertyModification>(
                modifications.Length
            );

            for (var index = 0; index < modifications.Length; index++)
            {
                var modification = modifications[index];

                if (removedPropertyPaths.Contains(modification.propertyPath)
                    && IsRemovedFieldOwner(modification.target))
                {
                    continue;
                }

                filteredModifications.Add(modification);
            }

            if (filteredModifications.Count != modifications.Length)
            {
                PrefabUtility.SetPropertyModifications(
                    instance,
                    filteredModifications.ToArray()
                );
            }
        }

        private static bool IsRemovedFieldOwner(UnityEngine.Object target)
        {
            return target == null
                || target is PlayerController
                || target is EnemyController
                || target is NetworkBattleCharacter;
        }

        private static T GetRequiredComponent<T>(GameObject gameObject) where T : Component
        {
            var component = gameObject.GetComponent<T>();

            if (component == null)
            {
                throw new InvalidOperationException(
                    $"{typeof(T).Name} is not attached to {gameObject.name}."
                );
            }

            return component;
        }

        private static void ConfigureNetworkManager(
            GameObject playerPrefabAsset,
            GameObject playerCube,
            GameObject enemyCube)
        {
            var networkManagerObject = GameObject.Find(NetworkManagerObjectName);

            if (networkManagerObject == null)
            {
                networkManagerObject = new GameObject(NetworkManagerObjectName);
                Undo.RegisterCreatedObjectUndo(networkManagerObject, "Create Network Manager");
            }

            var networkManager = EnsureComponent<Mirror.NetworkManager>(networkManagerObject);
            var transport = EnsureComponent<KcpTransport>(networkManagerObject);

            var serializedManager = new SerializedObject(networkManager);
            SetObjectReference(serializedManager, "transport", transport);
            SetObjectReference(serializedManager, "playerPrefab", playerPrefabAsset);
            serializedManager.ApplyModifiedProperties();

            var session = EnsureComponent<NetworkBattleSession>(networkManagerObject);
            var serializedSession = new SerializedObject(session);
            SetObjectReference(serializedSession, "networkManager", networkManager);

            var offlineCharactersProperty = serializedSession.FindProperty("offlineCharacters");

            if (offlineCharactersProperty != null)
            {
                offlineCharactersProperty.arraySize = 2;
                offlineCharactersProperty.GetArrayElementAtIndex(0).objectReferenceValue = playerCube;
                offlineCharactersProperty.GetArrayElementAtIndex(1).objectReferenceValue = enemyCube;
            }

            serializedSession.ApplyModifiedProperties();

            var debugUi = EnsureComponent<NetworkConnectionDebugUI>(networkManagerObject);
            var serializedDebugUi = new SerializedObject(debugUi);
            SetObjectReference(serializedDebugUi, "session", session);
            serializedDebugUi.ApplyModifiedProperties();

            EditorUtility.SetDirty(networkManagerObject);
        }

        /// <summary>
        /// オフライン用キャラクターはネットワーク用プレハブのインスタンスを共有している。
        /// そのままにするとMirrorがシーンオブジェクトとして扱い、プレイヤーが二重にスポーンするため、
        /// シーン上のインスタンスからネットワークコンポーネントを取り除く。
        /// </summary>
        private static void RemoveNetworkComponents(GameObject offlineCharacter)
        {
            // NetworkBehaviourはNetworkIdentityを要求するため、派生側から先に取り除く。
            var behaviours = offlineCharacter.GetComponents<NetworkBehaviour>();

            for (var index = behaviours.Length - 1; index >= 0; index--)
            {
                UnityEngine.Object.DestroyImmediate(behaviours[index], true);
            }

            RemoveComponent<NetworkIdentity>(offlineCharacter);
        }

        private static void RemoveComponent<T>(GameObject gameObject) where T : Component
        {
            var component = gameObject.GetComponent<T>();

            if (component == null)
            {
                return;
            }

            UnityEngine.Object.DestroyImmediate(component, true);
        }

        private static void ConfigureObjectiveBall(GameObject objectiveBallObject)
        {
            EnsureComponent<NetworkIdentity>(objectiveBallObject);
            EnsureComponent<NetworkObjectiveBall>(objectiveBallObject);

            EditorUtility.SetDirty(objectiveBallObject);
        }

        /// <summary>
        /// 試合進行用のシーンオブジェクトを作成し、スコアと目的球を参照させる。
        /// </summary>
        private static NetworkBattleMatch ConfigureMatch(GameObject objectiveBallObject)
        {
            var matchObject = GameObject.Find("Battle Match");

            if (matchObject == null)
            {
                matchObject = new GameObject("Battle Match");
                Undo.RegisterCreatedObjectUndo(matchObject, "Create Battle Match");
            }

            EnsureComponent<NetworkIdentity>(matchObject);
            var match = EnsureComponent<NetworkBattleMatch>(matchObject);

            var serializedMatch = new SerializedObject(match);
            SetObjectReference(
                serializedMatch,
                "battleScoreController",
                UnityEngine.Object.FindFirstObjectByType<BattleScoreController>()
            );
            SetObjectReference(
                serializedMatch,
                "objectiveBall",
                objectiveBallObject.GetComponent<ObjectiveBall>()
            );
            serializedMatch.ApplyModifiedProperties();

            EditorUtility.SetDirty(matchObject);

            return match;
        }

        /// <summary>
        /// カウントダウンと結果表示用のUIを作成し、Canvas上のHUDへ参照を設定する。
        /// 既に作成済みの場合は再利用する。
        /// </summary>
        private static void ConfigureMatchHud(NetworkBattleMatch match)
        {
            var canvas = GameObject.Find("Canvas");

            if (canvas == null)
            {
                throw new InvalidOperationException("Canvas was not found in the active scene.");
            }

            var font = ResolveDefaultFont();
            var panel = EnsureMatchPanel(canvas.transform);
            var statusText = EnsureMatchStatusText(panel.transform, font);
            var rematchButton = EnsureRematchButton(panel.transform, font);
            var session = UnityEngine.Object.FindFirstObjectByType<NetworkBattleSession>();

            var hud = EnsureComponent<NetworkBattleMatchHud>(canvas);
            var serializedHud = new SerializedObject(hud);
            SetObjectReference(serializedHud, "match", match);
            SetObjectReference(serializedHud, "session", session);
            SetObjectReference(serializedHud, "panel", panel);
            SetObjectReference(serializedHud, "statusText", statusText);
            SetObjectReference(serializedHud, "rematchButton", rematchButton);
            serializedHud.ApplyModifiedProperties();

            panel.SetActive(false);
            rematchButton.gameObject.SetActive(false);
            EditorUtility.SetDirty(canvas);
            EditorUtility.SetDirty(hud);
        }

        private static GameObject EnsureMatchPanel(Transform canvasTransform)
        {
            var existing = canvasTransform.Find("MatchPanel");

            if (existing != null)
            {
                SetUiLayer(existing.gameObject);
                return existing.gameObject;
            }

            var panel = new GameObject(
                "MatchPanel",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image)
            );
            panel.transform.SetParent(canvasTransform, false);
            Undo.RegisterCreatedObjectUndo(panel, "Create Match Panel");
            SetUiLayer(panel);

            var rectTransform = panel.GetComponent<RectTransform>();
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;

            var image = panel.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.75f);
            image.raycastTarget = true;

            return panel;
        }

        private static TMP_Text EnsureMatchStatusText(Transform panelTransform, TMP_FontAsset font)
        {
            var existing = panelTransform.Find("MatchStatusText");

            if (existing == null)
            {
                var statusObject = new GameObject(
                    "MatchStatusText",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(TextMeshProUGUI)
                );
                statusObject.transform.SetParent(panelTransform, false);
                Undo.RegisterCreatedObjectUndo(statusObject, "Create Match Status Text");
                SetUiLayer(statusObject);
                existing = statusObject.transform;
            }

            var rectTransform = existing.GetComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.1f, 0.25f);
            rectTransform.anchorMax = new Vector2(0.9f, 0.85f);
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;

            SetUiLayer(existing.gameObject);

            var statusText = existing.GetComponent<TextMeshProUGUI>();
            statusText.font = font;
            statusText.fontSize = 64f;
            statusText.enableAutoSizing = true;
            statusText.fontSizeMin = 32f;
            statusText.fontSizeMax = 64f;
            statusText.alignment = TextAlignmentOptions.Center;
            statusText.color = Color.white;
            statusText.raycastTarget = false;
            statusText.text = "WAITING FOR PLAYERS";

            return statusText;
        }

        private static Button EnsureRematchButton(Transform panelTransform, TMP_FontAsset font)
        {
            var existing = panelTransform.Find("RematchButton");

            if (existing == null)
            {
                var buttonObject = new GameObject(
                    "RematchButton",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image),
                    typeof(Button)
                );
                buttonObject.transform.SetParent(panelTransform, false);
                Undo.RegisterCreatedObjectUndo(buttonObject, "Create Rematch Button");
                SetUiLayer(buttonObject);
                existing = buttonObject.transform;
            }

            var rectTransform = existing.GetComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.35f, 0.12f);
            rectTransform.anchorMax = new Vector2(0.65f, 0.22f);
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;

            SetUiLayer(existing.gameObject);

            var image = existing.GetComponent<Image>();
            image.color = new Color(0.15f, 0.55f, 0.95f, 1f);

            var button = existing.GetComponent<Button>();
            button.targetGraphic = image;

            var labelTransform = existing.Find("Label");

            if (labelTransform == null)
            {
                var labelObject = new GameObject(
                    "Label",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(TextMeshProUGUI)
                );
                labelObject.transform.SetParent(existing, false);
                Undo.RegisterCreatedObjectUndo(labelObject, "Create Rematch Label");
                SetUiLayer(labelObject);
                labelTransform = labelObject.transform;
            }

            var labelRectTransform = labelTransform.GetComponent<RectTransform>();
            labelRectTransform.anchorMin = Vector2.zero;
            labelRectTransform.anchorMax = Vector2.one;
            labelRectTransform.offsetMin = Vector2.zero;
            labelRectTransform.offsetMax = Vector2.zero;

            SetUiLayer(labelTransform.gameObject);

            var label = labelTransform.GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = 32f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;
            label.text = "Rematch";

            return button;
        }

        private static void SetUiLayer(GameObject gameObject)
        {
            var uiLayer = LayerMask.NameToLayer("UI");
            gameObject.layer = uiLayer >= 0 ? uiLayer : 5;
        }

        private static TMP_FontAsset ResolveDefaultFont()
        {
            var scoreText = GameObject.Find("BattleScoreText");

            if (scoreText != null)
            {
                var text = scoreText.GetComponent<TMP_Text>();

                if (text != null && text.font != null)
                {
                    return text.font;
                }
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static T EnsureComponent<T>(GameObject gameObject) where T : Component
        {
            var component = gameObject.GetComponent<T>();

            if (component == null)
            {
                component = gameObject.AddComponent<T>();
            }

            return component;
        }

        private static GameObject FindRequiredGameObject(string gameObjectName)
        {
            var gameObject = GameObject.Find(gameObjectName);

            if (gameObject == null)
            {
                throw new InvalidOperationException(
                    $"{gameObjectName} was not found in the active scene."
                );
            }

            return gameObject;
        }

        private static void SetObjectReference(
            SerializedObject serializedObject,
            string propertyName,
            UnityEngine.Object reference)
        {
            var property = serializedObject.FindProperty(propertyName);

            if (property == null)
            {
                throw new InvalidOperationException(
                    $"Serialized property {propertyName} was not found."
                );
            }

            property.objectReferenceValue = reference;
        }

        private static void SetBoolean(
            SerializedObject serializedObject,
            string propertyName,
            bool value)
        {
            var property = serializedObject.FindProperty(propertyName);

            if (property == null)
            {
                throw new InvalidOperationException(
                    $"Serialized property {propertyName} was not found."
                );
            }

            property.boolValue = value;
        }
    }
}
