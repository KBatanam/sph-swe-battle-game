using System;
using System.Globalization;
using System.IO;
using System.Text;
using Mirror;
using SphSwe.Gameplay;
using SphSwe.Simulation;
using UnityEngine;

namespace SphSwe.Networking
{
    /// <summary>
    /// コマンドライン引数 (<see cref="NetworkBattleCommandLineOptions"/>) に従って
    /// ホスト開始やゲスト参加を自動実行し、検証用のログとスクリーンショットを出力する。
    /// 引数がない起動では生成されないため、通常のゲームプレイには影響しない。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkBattleAutoStartRunner : MonoBehaviour
    {
        private const float SessionWaitSeconds = 60f;

        private NetworkBattleCommandLineOptions options;
        private NetworkBattleSession session;
        private bool started;
        private bool left;
        private bool lastOfflineCharactersActive;
        private float elapsed;
        private float nextDiagnosticsAt;
        private float nextScreenshotAt;
        private int screenshotIndex;
        private NetworkIdentity trackedAutoPlayer;
        private AutoBattleInputSource autoInputSource;
        private bool autoInputErrorLogged;

        private static readonly StringBuilder Builder = new StringBuilder();

        /// <summary>
        /// 引数が指定されている場合だけ自動接続用のオブジェクトを生成する。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var options = NetworkBattleCommandLineOptions.Parse(
                Environment.GetCommandLineArgs()
            );

            if (!options.HasNetworkAction)
            {
                return;
            }

            var runnerObject = new GameObject("[NetworkBattleAutoStart]");
            var runner = runnerObject.AddComponent<NetworkBattleAutoStartRunner>();
            runner.options = options;

            Debug.Log(
                $"NETDIAG action=bootstrap role={(options.StartHost ? "Host" : "Guest")} " +
                $"guestAddress={options.GuestAddress} port={options.Port} " +
                $"leaveAfter={options.LeaveAfterSeconds} quitAfter={options.QuitAfterSeconds} " +
                $"autoMove={options.AutoMoveSpeed} matchTest={options.MatchTestEnabled}"
            );
        }

        private void Update()
        {
            elapsed += Time.deltaTime;

            if (!started)
            {
                TryStart();

                if (!started)
                {
                    if (elapsed >= SessionWaitSeconds)
                    {
                        Debug.LogError("NETDIAG action=start-failed reason=session-not-found");
                    }

                    return;
                }
            }

            UpdateAutoInputSource();
            UpdateLeave();
            UpdateDiagnostics();
            UpdateScreenshots();
            UpdateQuit();
        }

        private void TryStart()
        {
            session = FindFirstObjectByType<NetworkBattleSession>();

            if (session == null)
            {
                return;
            }

            if (options.StartHost)
            {
                session.StartHost();
                Debug.Log($"NETDIAG action=start-host result={session.State}");
            }
            else if (session.Join(options.GuestAddress, options.Port))
            {
                Debug.Log(
                    $"NETDIAG action=join address={options.GuestAddress} port={options.Port}"
                );
            }
            else
            {
                Debug.LogError("NETDIAG action=join-failed");
            }

            started = true;
            nextDiagnosticsAt = 0f;
            nextScreenshotAt = options.ScreenshotIntervalSeconds;
            lastOfflineCharactersActive = IsOfflinePlayerActive();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (options.MatchTestEnabled && options.StartHost)
            {
                gameObject.AddComponent<NetworkBattleMatchTestDriver>();
                Debug.Log("NETDIAG action=match-test-driver-added");
            }
#endif
        }

        private void UpdateAutoInputSource()
        {
            var hasAutoOptions =
                options.AutoMoveSpeed > 0f
                || options.AutoActionIntervalSeconds > 0f;

            var localPlayer = hasAutoOptions ? NetworkClient.localPlayer : null;

            if (localPlayer == null)
            {
                trackedAutoPlayer = null;
                autoInputSource = null;
                autoInputErrorLogged = false;
                return;
            }

            if (trackedAutoPlayer != localPlayer)
            {
                trackedAutoPlayer = localPlayer;
                autoInputSource = null;
                autoInputErrorLogged = false;
            }

            if (autoInputErrorLogged)
            {
                return;
            }

            var driver = localPlayer.GetComponent<CharacterInputDriver>();

            if (driver == null)
            {
                autoInputErrorLogged = true;
                Debug.LogError("NETDIAG action=auto-input-error reason=driver-missing");
                return;
            }

            if (autoInputSource == null)
            {
                autoInputSource = localPlayer.GetComponent<AutoBattleInputSource>();

                if (autoInputSource == null)
                {
                    autoInputSource = localPlayer.gameObject.AddComponent<AutoBattleInputSource>();
                }

                autoInputSource.Configure(
                    options.AutoMoveSpeed,
                    options.AutoActionIntervalSeconds
                );
            }

            if (!ReferenceEquals(driver.InputSourceBehaviour, autoInputSource))
            {
                driver.SetInputSource(autoInputSource);

                Debug.Log(
                    $"NETDIAG action=auto-input-source installed " +
                    $"source={autoInputSource.GetType().Name} " +
                    $"autoMove={options.AutoMoveSpeed} " +
                    $"autoAction={options.AutoActionIntervalSeconds}"
                );
            }
        }

        private void UpdateLeave()
        {
            if (left || options.LeaveAfterSeconds <= 0f)
            {
                return;
            }

            if (elapsed < options.LeaveAfterSeconds)
            {
                return;
            }

            left = true;
            var stateBefore = session != null ? session.State : NetworkBattleSession.SessionState.Offline;
            session?.Leave();
            Debug.Log($"NETDIAG action=leave stateBefore={stateBefore}");
        }

        private void UpdateDiagnostics()
        {
            if (elapsed < nextDiagnosticsAt)
            {
                return;
            }

            nextDiagnosticsAt = elapsed + Mathf.Max(0.05f, options.DiagnosticsIntervalSeconds);

            var state = session != null
                ? session.State.ToString()
                : "None";
            var offlineCharactersActive = IsOfflinePlayerActive();

            if (offlineCharactersActive != lastOfflineCharactersActive)
            {
                lastOfflineCharactersActive = offlineCharactersActive;
                Debug.Log(
                    $"NETDIAG event=offline-characters-active value={offlineCharactersActive}"
                );
            }

            Builder.Clear();
            Builder.Append("NETDIAG tick=");
            Builder.Append(elapsed.ToString("0.0", CultureInfo.InvariantCulture));
            Builder.Append(" time=");
            Builder.Append(Time.time.ToString("0.00", CultureInfo.InvariantCulture));
            Builder.Append(" state=");
            Builder.Append(state);
            Builder.Append(" serverActive=");
            Builder.Append(NetworkServer.active);
            Builder.Append(" serverConnections=");
            Builder.Append(NetworkServer.active ? NetworkServer.connections.Count : 0);
            Builder.Append(" clientActive=");
            Builder.Append(NetworkClient.active);
            Builder.Append(" clientConnected=");
            Builder.Append(NetworkClient.isConnected);
            Builder.Append(" offlineCharactersActive=");
            Builder.Append(offlineCharactersActive);

            var characters = FindObjectsByType<NetworkBattleCharacter>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );
            Builder.Append(" characters=");
            Builder.Append(characters.Length);

            var match = FindFirstObjectByType<NetworkBattleMatch>();

            if (match != null)
            {
                Builder.Append(" matchState=");
                Builder.Append(match.State);
                Builder.Append(" matchScore=");
                Builder.Append(match.PlayerScore);
                Builder.Append("-");
                Builder.Append(match.EnemyScore);
                Builder.Append(" countdown=");
                Builder.Append(
                    match.CountdownRemaining.ToString("0.00", CultureInfo.InvariantCulture)
                );
                Builder.Append(" winner=");
                Builder.Append(match.Winner);
            }

            Debug.Log(Builder.ToString());

            var simulation = FindFirstObjectByType<SphSweSimulation>();

            for (var index = 0; index < characters.Length; index++)
            {
                var character = characters[index];
                var identity = character.GetComponent<NetworkIdentity>();
                var localPosition = simulation != null
                    ? simulation.transform.InverseTransformPoint(character.transform.position)
                    : character.transform.position;

                var stunStatus = character.GetComponent<StunStatus>();
                var specialAttackController =
                    character.GetComponent<SpecialAttackController>();
                var inputDriver = character.GetComponent<CharacterInputDriver>();
                var inputSourceName = inputDriver != null &&
                    inputDriver.InputSourceBehaviour != null
                    ? inputDriver.InputSourceBehaviour.GetType().Name
                    : "None";

                Debug.Log(
                    $"NETDIAG character index={index} name={character.name} " +
                    $"side={character.Side} owned={(identity != null && identity.isOwned)} " +
                    $"x={localPosition.x.ToString("0.0000", CultureInfo.InvariantCulture)} " +
                    $"z={localPosition.z.ToString("0.0000", CultureInfo.InvariantCulture)} " +
                    $"stun={(stunStatus != null ? stunStatus.RemainingStunDuration : 0f).ToString("0.00", CultureInfo.InvariantCulture)} " +
                    $"cooldown={(specialAttackController != null ? specialAttackController.RemainingCooldownDuration : 0f).ToString("0.00", CultureInfo.InvariantCulture)} " +
                    $"inputEnabled={(inputDriver != null && inputDriver.IsInputEnabled)} " +
                    $"inputActive={(inputDriver != null && inputDriver.IsInputActive)} " +
                    $"inputSource={inputSourceName}"
                );
            }

            var objectiveBall = FindFirstObjectByType<NetworkObjectiveBall>();

            if (objectiveBall != null)
            {
                var ballPosition = simulation != null
                    ? simulation.transform.InverseTransformPoint(objectiveBall.transform.position)
                    : objectiveBall.transform.position;

                Debug.Log(
                    $"NETDIAG ball x={ballPosition.x.ToString("0.0000", CultureInfo.InvariantCulture)} " +
                    $"y={ballPosition.y.ToString("0.0000", CultureInfo.InvariantCulture)} " +
                    $"z={ballPosition.z.ToString("0.0000", CultureInfo.InvariantCulture)}"
                );
            }
        }

        private void UpdateScreenshots()
        {
            if (options.ScreenshotIntervalSeconds <= 0f)
            {
                return;
            }

            if (elapsed < nextScreenshotAt)
            {
                return;
            }

            nextScreenshotAt = elapsed + options.ScreenshotIntervalSeconds;

            var directory = string.IsNullOrEmpty(options.ScreenshotDirectory)
                ? "Screenshots"
                : options.ScreenshotDirectory;
            Directory.CreateDirectory(directory);

            var role = options.StartHost ? "host" : "guest";
            var fileName = $"{role}-{screenshotIndex:000}.png";
            screenshotIndex++;

            var path = Path.Combine(directory, fileName);
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log($"NETDIAG screenshot={path}");
        }

        private void UpdateQuit()
        {
            if (options.QuitAfterSeconds <= 0f || elapsed < options.QuitAfterSeconds)
            {
                return;
            }

            Debug.Log("NETDIAG action=quit");
            Application.Quit();
        }

        private static bool IsOfflinePlayerActive()
        {
            var offlinePlayer = GameObject.Find("PlayerCube");

            return offlinePlayer != null && offlinePlayer.activeInHierarchy;
        }
    }
}
