using System;
using System.Globalization;

namespace SphSwe.Networking
{
    /// <summary>
    /// ネットワーク対戦の2クライアント検証をGUI操作なしで行うためのコマンドライン引数。
    /// プレイヤー起動時に <see cref="NetworkBattleAutoStartRunner"/> が読み取る。
    /// </summary>
    public readonly struct NetworkBattleCommandLineOptions
    {
        public const string HostArgument = "-nethost";
        public const string GuestArgument = "-netguest";
        public const string PortArgument = "-netport";
        public const string LeaveAfterArgument = "-netleaveafter";
        public const string QuitAfterArgument = "-netquitafter";
        public const string AutoMoveArgument = "-netautomove";
        public const string ScreenshotIntervalArgument = "-netscreenshotinterval";
        public const string ScreenshotDirectoryArgument = "-netscreenshotdir";
        public const string DiagnosticsIntervalArgument = "-netdiaginterval";
        public const string AutoActionArgument = "-netautoact";
        public const string MatchTestArgument = "-netmatchtest";

        private NetworkBattleCommandLineOptions(
            bool startHost,
            string guestAddress,
            ushort port,
            float leaveAfterSeconds,
            float quitAfterSeconds,
            float autoMoveSpeed,
            float screenshotIntervalSeconds,
            string screenshotDirectory,
            float diagnosticsIntervalSeconds,
            float autoActionIntervalSeconds,
            bool matchTestEnabled)
        {
            StartHost = startHost;
            GuestAddress = guestAddress;
            Port = port;
            LeaveAfterSeconds = leaveAfterSeconds;
            QuitAfterSeconds = quitAfterSeconds;
            AutoMoveSpeed = autoMoveSpeed;
            ScreenshotIntervalSeconds = screenshotIntervalSeconds;
            ScreenshotDirectory = screenshotDirectory;
            DiagnosticsIntervalSeconds = diagnosticsIntervalSeconds;
            AutoActionIntervalSeconds = autoActionIntervalSeconds;
            MatchTestEnabled = matchTestEnabled;
        }

        public bool StartHost { get; }

        public string GuestAddress { get; }

        public ushort Port { get; }

        public float LeaveAfterSeconds { get; }

        public float QuitAfterSeconds { get; }

        public float AutoMoveSpeed { get; }

        public float ScreenshotIntervalSeconds { get; }

        public string ScreenshotDirectory { get; }

        public float DiagnosticsIntervalSeconds { get; }

        public float AutoActionIntervalSeconds { get; }

        public bool MatchTestEnabled { get; }

        public bool HasNetworkAction =>
            StartHost || !string.IsNullOrEmpty(GuestAddress);

        public static NetworkBattleCommandLineOptions Parse(string[] arguments)
        {
            var startHost = false;
            var guestAddress = string.Empty;
            var port = NetworkBattleSession.DefaultPort;
            var leaveAfter = 0f;
            var quitAfter = 0f;
            var autoMoveSpeed = 0f;
            var screenshotInterval = 0f;
            var screenshotDirectory = string.Empty;
            var diagnosticsInterval = 1f;
            var autoActionInterval = 0f;
            var matchTestEnabled = false;

            for (var index = 0; index < arguments.Length; index++)
            {
                var argument = arguments[index];

                switch (argument.ToLowerInvariant())
                {
                    case HostArgument:
                        startHost = true;
                        break;
                    case GuestArgument:
                        guestAddress = ReadString(arguments, ref index, "127.0.0.1");
                        break;
                    case PortArgument:
                        port = (ushort)ReadInt(arguments, ref index, port);
                        break;
                    case LeaveAfterArgument:
                        leaveAfter = ReadFloat(arguments, ref index, leaveAfter);
                        break;
                    case QuitAfterArgument:
                        quitAfter = ReadFloat(arguments, ref index, quitAfter);
                        break;
                    case AutoMoveArgument:
                        autoMoveSpeed = ReadFloat(arguments, ref index, 1f);
                        break;
                    case ScreenshotIntervalArgument:
                        screenshotInterval = ReadFloat(arguments, ref index, 5f);
                        break;
                    case ScreenshotDirectoryArgument:
                        screenshotDirectory = ReadString(arguments, ref index, "Screenshots");
                        break;
                    case DiagnosticsIntervalArgument:
                        diagnosticsInterval = ReadFloat(arguments, ref index, diagnosticsInterval);
                        break;
                    case AutoActionArgument:
                        autoActionInterval = ReadFloat(arguments, ref index, autoActionInterval);
                        break;
                    case MatchTestArgument:
                        matchTestEnabled = true;
                        break;
                }
            }

            return new NetworkBattleCommandLineOptions(
                startHost,
                guestAddress,
                port,
                leaveAfter,
                quitAfter,
                autoMoveSpeed,
                screenshotInterval,
                screenshotDirectory,
                diagnosticsInterval,
                autoActionInterval,
                matchTestEnabled
            );
        }

        private static string ReadString(string[] arguments, ref int index, string fallback)
        {
            if (index + 1 >= arguments.Length)
            {
                return fallback;
            }

            var next = arguments[index + 1];

            if (next.StartsWith("-", StringComparison.Ordinal))
            {
                return fallback;
            }

            index++;
            return next;
        }

        private static float ReadFloat(string[] arguments, ref int index, float fallback)
        {
            var text = ReadString(arguments, ref index, string.Empty);

            return float.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var value
            )
                ? value
                : fallback;
        }

        private static int ReadInt(string[] arguments, ref int index, int fallback)
        {
            return (int)ReadFloat(arguments, ref index, fallback);
        }
    }
}
