using System.Globalization;
using System.Text;
using Mirror;
using SphSwe.Gameplay;
using SphSwe.Networking;
using SphSwe.Simulation;
using UniCortex.Editor.Handlers.Extension;
using UnityEditor;
using UnityEngine;

namespace SphSwe.Editor
{
    /// <summary>
    /// ネットワーク対戦のセッション操作を外部 (UniCortex REST) から行うための拡張。
    /// Play中のホスト開始・退出・状態取得をGUI操作なしで実行できるようにする。
    /// </summary>
    public sealed class BattleNetworkSessionExtension : ExtensionHandler
    {
        public override string Name => "battle_network_session";

        public override string Description =>
            "Unity Editor上のネットワーク対戦セッションを操作する。" +
            "operation に start_host / join / leave / rematch / force_goal / status を指定する。";

        public override ExtensionSchema InputSchema => new ExtensionSchema(
            new ExtensionProperty(
                "operation",
                ExtensionPropertyType.String,
                "start_host | join | leave | rematch | force_goal | status",
                true
            ),
            new ExtensionProperty(
                "address",
                ExtensionPropertyType.String,
                "join時の接続先アドレス (既定値 127.0.0.1)"
            ),
            new ExtensionProperty(
                "port",
                ExtensionPropertyType.Integer,
                "join時のポート (既定値 7777)"
            ),
            new ExtensionProperty(
                "side",
                ExtensionPropertyType.String,
                "force_goal時のゴール側 near | far (既定値 near)"
            )
        );

        public override string Execute(string argumentsJson)
        {
            var arguments = ParseArguments(argumentsJson);

            switch (arguments.operation)
            {
                case "start_host":
                    return StartHost();

                case "join":
                    return Join(arguments);

                case "leave":
                    return Leave();

                case "rematch":
                    return Rematch();

                case "force_goal":
                    return ForceGoal(arguments);

                case "status":
                    return Status();

                default:
                    return "operation には start_host / join / leave / rematch / force_goal / status のいずれかを指定してください。";
            }
        }

        private static string StartHost()
        {
            if (!EditorApplication.isPlaying)
            {
                return "not-playing: 先に POST /editor/play でPlayモードへ入ってください。";
            }

            var session = FindSession();

            if (session == null)
            {
                return "session-not-found: シーンに NetworkBattleSession がありません。";
            }

            session.StartHost();

            return $"started: state={session.State}";
        }

        private static string Join(Arguments arguments)
        {
            if (!EditorApplication.isPlaying)
            {
                return "not-playing: 先に POST /editor/play でPlayモードへ入ってください。";
            }

            var session = FindSession();

            if (session == null)
            {
                return "session-not-found: シーンに NetworkBattleSession がありません。";
            }

            var address = string.IsNullOrEmpty(arguments.address)
                ? "127.0.0.1"
                : arguments.address;
            var port = arguments.port > 0
                ? (ushort)arguments.port
                : NetworkBattleSession.DefaultPort;
            var joined = session.Join(address, port);

            return $"join={joined} address={address} port={port}";
        }

        private static string Leave()
        {
            if (!EditorApplication.isPlaying)
            {
                return "not-playing";
            }

            var session = FindSession();

            if (session == null)
            {
                return "session-not-found";
            }

            var stateBefore = session.State;
            session.Leave();

            return $"leave: stateBefore={stateBefore}";
        }

        private static string Rematch()
        {
            if (!EditorApplication.isPlaying)
            {
                return "not-playing";
            }

            var match = Object.FindFirstObjectByType<NetworkBattleMatch>();

            if (match == null)
            {
                return "match-not-found";
            }

            var stateBefore = match.State;
            match.RequestRematch();

            return $"rematch: stateBefore={stateBefore} stateAfter={match.State}";
        }

        private static string ForceGoal(Arguments arguments)
        {
            if (!EditorApplication.isPlaying)
            {
                return "not-playing";
            }

            if (!NetworkServer.active)
            {
                return "not-server";
            }

            var match = Object.FindFirstObjectByType<NetworkBattleMatch>();

            if (match == null)
            {
                return "match-not-found";
            }

            if (match.State != NetworkBattleMatchState.Playing)
            {
                return $"not-playing: state={match.State}";
            }

            var objectiveBall = Object.FindFirstObjectByType<ObjectiveBall>();
            var simulation = Object.FindFirstObjectByType<SphSweSimulation>();

            if (objectiveBall == null || simulation == null)
            {
                return "references-not-found";
            }

            var isFarGoal = string.Equals(
                arguments.side,
                "far",
                System.StringComparison.OrdinalIgnoreCase
            );
            var simulationTransform = simulation.transform;
            var localPosition = simulationTransform.InverseTransformPoint(
                objectiveBall.transform.position
            );
            var halfAreaSize = simulation.SimulationAreaSize * 0.5f;
            var sideSign = isFarGoal ? -1f : 1f;

            localPosition.x = simulation.SimulationCenter.x;
            localPosition.z =
                simulation.SimulationCenter.y +
                sideSign * (halfAreaSize.y - 0.01f);

            objectiveBall.transform.position = simulationTransform.TransformPoint(
                localPosition
            );

            return $"goal: side={(isFarGoal ? "Far" : "Near")} " +
                $"z={localPosition.z.ToString("0.000", CultureInfo.InvariantCulture)} " +
                $"scoreBefore={match.PlayerScore}-{match.EnemyScore}";
        }

        private static string Status()
        {
            var builder = new StringBuilder();
            builder.Append("time=");
            builder.Append(Time.time.ToString("0.00", CultureInfo.InvariantCulture));
            builder.Append(" isPlaying=");
            builder.Append(EditorApplication.isPlaying);

            var session = FindSession();
            builder.Append(" state=");
            builder.Append(session != null ? session.State.ToString() : "None");
            builder.Append(" serverActive=");
            builder.Append(NetworkServer.active);
            builder.Append(" serverConnections=");
            builder.Append(NetworkServer.active ? NetworkServer.connections.Count : 0);
            builder.Append(" clientActive=");
            builder.Append(NetworkClient.active);
            builder.Append(" clientConnected=");
            builder.Append(NetworkClient.isConnected);

            var characters = Object.FindObjectsByType<NetworkBattleCharacter>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );
            builder.Append(" characters=");
            builder.Append(characters.Length);

            var simulation = Object.FindFirstObjectByType<SphSweSimulation>();

            for (var index = 0; index < characters.Length; index++)
            {
                var character = characters[index];
                var identity = character.GetComponent<NetworkIdentity>();
                var localPosition = simulation != null
                    ? simulation.transform.InverseTransformPoint(character.transform.position)
                    : character.transform.position;

                builder.Append(" | character");
                builder.Append(index);
                builder.Append(" side=");
                builder.Append(character.Side);
                builder.Append(" owned=");
                builder.Append(identity != null && identity.isOwned);
                builder.Append(" x=");
                builder.Append(localPosition.x.ToString("0.000", CultureInfo.InvariantCulture));
                builder.Append(" z=");
                builder.Append(localPosition.z.ToString("0.000", CultureInfo.InvariantCulture));

                var stunStatus = character.GetComponent<SphSwe.Gameplay.StunStatus>();
                var specialAttackController =
                    character.GetComponent<SphSwe.Gameplay.SpecialAttackController>();
                builder.Append(" stun=");
                builder.Append(
                    (stunStatus != null ? stunStatus.RemainingStunDuration : 0f)
                        .ToString("0.00", CultureInfo.InvariantCulture)
                );
                builder.Append(" cooldown=");
                builder.Append(
                    (specialAttackController != null
                        ? specialAttackController.RemainingCooldownDuration
                        : 0f)
                        .ToString("0.00", CultureInfo.InvariantCulture)
                );
            }

            var objectiveBall = Object.FindFirstObjectByType<NetworkObjectiveBall>();

            if (objectiveBall != null)
            {
                var ballPosition = simulation != null
                    ? simulation.transform.InverseTransformPoint(objectiveBall.transform.position)
                    : objectiveBall.transform.position;

                builder.Append(" | ball x=");
                builder.Append(ballPosition.x.ToString("0.000", CultureInfo.InvariantCulture));
                builder.Append(" y=");
                builder.Append(ballPosition.y.ToString("0.000", CultureInfo.InvariantCulture));
                builder.Append(" z=");
                builder.Append(ballPosition.z.ToString("0.000", CultureInfo.InvariantCulture));
            }

            var match = Object.FindFirstObjectByType<NetworkBattleMatch>();

            if (match != null)
            {
                builder.Append(" | match state=");
                builder.Append(match.State);
                builder.Append(" countdown=");
                builder.Append(
                    match.CountdownRemaining.ToString("0.00", CultureInfo.InvariantCulture)
                );
                builder.Append(" score=");
                builder.Append(match.PlayerScore);
                builder.Append("-");
                builder.Append(match.EnemyScore);
                builder.Append(" winner=");
                builder.Append(match.Winner);
            }

            var offlinePlayer = GameObject.Find("PlayerCube");
            builder.Append(" | offlinePlayerActive=");
            builder.Append(offlinePlayer != null && offlinePlayer.activeInHierarchy);

            return builder.ToString();
        }

        private static NetworkBattleSession FindSession()
        {
            return Object.FindFirstObjectByType<NetworkBattleSession>();
        }

        private static Arguments ParseArguments(string argumentsJson)
        {
            if (string.IsNullOrEmpty(argumentsJson))
            {
                return new Arguments();
            }

            var arguments = JsonUtility.FromJson<Arguments>(argumentsJson);

            return arguments ?? new Arguments();
        }

        [System.Serializable]
        private sealed class Arguments
        {
            public string operation;
            public string address;
            public int port;
            public string side;
        }
    }
}
