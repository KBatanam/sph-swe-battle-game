using System.Globalization;
using System.Text;
using Mirror;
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
            "operation に start_host / join / leave / status を指定する。";

        public override ExtensionSchema InputSchema => new ExtensionSchema(
            new ExtensionProperty(
                "operation",
                ExtensionPropertyType.String,
                "start_host | join | leave | status",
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

                case "status":
                    return Status();

                default:
                    return "operation には start_host / join / leave / status のいずれかを指定してください。";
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

        private static string Status()
        {
            var builder = new StringBuilder();
            builder.Append("isPlaying=");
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
        }
    }
}
