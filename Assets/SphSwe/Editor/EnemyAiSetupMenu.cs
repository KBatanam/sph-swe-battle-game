using System;
using System.Collections.Generic;
using SphSwe.Gameplay;
using SphSwe.Simulation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SphSwe.Editor
{
    public static class EnemyAiSetupMenu
    {
        private const string EnemyGameObjectName = "EnemyCube";
        private const string PlayerGameObjectName = "PlayerCube";
        private const string EnemyPrefabPath =
            "Assets/SphSwe/Model/Player/Prefab/EnemyCube.prefab";
        private const string ScenePath = "Assets/SphSwe/Scenes/sph_swe.unity";

        private static readonly HashSet<string> RemovedControllerFields =
            new HashSet<string>
            {
                "characterMotor",
                "waveGenerator",
                "specialAttackController",
            };

        [MenuItem("Tools/Battle/Setup/Configure Enemy AI")]
        private static void ConfigureEnemyAi()
        {
            var enemyGameObject = FindRequiredGameObject(EnemyGameObjectName);
            var playerGameObject = FindRequiredGameObject(PlayerGameObjectName);
            var simulation = FindRequiredObjectByType<SphSweSimulation>();
            var objectiveBall = FindRequiredObjectByType<ObjectiveBall>();

            ConfigureEnemyPrefab();

            var enemyController = GetRequiredComponent<EnemyController>(enemyGameObject);
            var serializedController = new SerializedObject(enemyController);
            SetObjectReference(serializedController, "simulation", simulation);
            SetObjectReference(
                serializedController,
                "playerTransform",
                playerGameObject.transform
            );
            SetObjectReference(serializedController, "objectiveBall", objectiveBall);
            serializedController.ApplyModifiedProperties();

            RemoveStalePropertyModifications(enemyGameObject, enemyController);

            EditorUtility.SetDirty(enemyController);
            EditorSceneManager.MarkSceneDirty(enemyGameObject.scene);
            Selection.activeGameObject = enemyGameObject;

            Debug.Log("Enemy AI setup completed.", enemyController);
        }

        /// <summary>
        /// バッチモードからシーンを開いて Enemy AI の配線を適用する。
        /// </summary>
        public static void ConfigureEnemyAiBatch()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ConfigureEnemyAi();
            EditorSceneManager.SaveScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene()
            );
            AssetDatabase.SaveAssets();

            Debug.Log("Enemy AI batch setup completed.");
        }

        private static void ConfigureEnemyPrefab()
        {
            var enemyPrefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);

            if (enemyPrefabAsset == null)
            {
                throw new InvalidOperationException(
                    $"EnemyCube prefab was not found at {EnemyPrefabPath}."
                );
            }

            var prefabRoot = PrefabUtility.LoadPrefabContents(EnemyPrefabPath);

            try
            {
                var enemyController = EnsureComponent<EnemyController>(prefabRoot);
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
                    enemyController
                );
                SetBoolean(serializedDriver, "inputEnabledAtStart", true);
                serializedDriver.ApplyModifiedProperties();

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, EnemyPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            AssetDatabase.ImportAsset(EnemyPrefabPath);
        }

        private static void RemoveStalePropertyModifications(
            GameObject instance,
            EnemyController enemyController)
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

                if (modification.target == enemyController
                    && RemovedControllerFields.Contains(modification.propertyPath))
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
                throw new InvalidOperationException($"{gameObjectName} was not found in the active scene.");
            }

            return gameObject;
        }

        private static T FindRequiredObjectByType<T>() where T : UnityEngine.Object
        {
            var targetObject = UnityEngine.Object.FindFirstObjectByType<T>();

            if (targetObject == null)
            {
                throw new InvalidOperationException($"{typeof(T).Name} was not found in the active scene.");
            }

            return targetObject;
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
