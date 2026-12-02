using Cysharp.Text;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SphSwe.Networking
{
    /// <summary>
    /// 試合の待機・カウントダウン・結果画面を表示する。
    /// 再戦ボタンはホストだけに表示し、クライアントはホストの開始を待つ。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkBattleMatchHud : MonoBehaviour
    {
        [Header("References")]

        [SerializeField]
        private NetworkBattleMatch match;

        [SerializeField]
        private NetworkBattleSession session;

        [SerializeField]
        private GameObject panel;

        [SerializeField]
        private TMP_Text statusText;

        [SerializeField]
        private Button rematchButton;

        private NetworkBattleMatchState lastState = (NetworkBattleMatchState)(-1);
        private int lastCountdownValue = -1;
        private int lastPlayerScore = -1;
        private int lastEnemyScore = -1;
        private NetworkPlayerSide lastLocalSide;

        private void Awake()
        {
            if (match == null)
            {
                match = FindFirstObjectByType<NetworkBattleMatch>();
            }

            if (session == null)
            {
                session = FindFirstObjectByType<NetworkBattleSession>();
            }

            if (rematchButton != null)
            {
                rematchButton.onClick.AddListener(OnRematchClicked);
            }
        }

        private void OnDestroy()
        {
            if (rematchButton != null)
            {
                rematchButton.onClick.RemoveListener(OnRematchClicked);
            }
        }

        private void Update()
        {
            if (match == null || session == null || panel == null || statusText == null)
            {
                return;
            }

            var isNetworkSession =
                session.State != NetworkBattleSession.SessionState.Offline;

            if (!isNetworkSession)
            {
                SetPanelVisible(false);
                ResetCachedState();
                return;
            }

            switch (match.State)
            {
                case NetworkBattleMatchState.WaitingForPlayers:
                    SetPanelVisible(true);
                    UpdateWaitingText();
                    SetRematchButtonVisible(false);
                    break;

                case NetworkBattleMatchState.Countdown:
                    SetPanelVisible(true);
                    UpdateCountdownText();
                    SetRematchButtonVisible(false);
                    break;

                case NetworkBattleMatchState.Playing:
                    SetPanelVisible(false);
                    ResetCachedState();
                    break;

                case NetworkBattleMatchState.Finished:
                    SetPanelVisible(true);
                    UpdateResultText();
                    SetRematchButtonVisible(NetworkServer.active);
                    break;
            }
        }

        private void UpdateWaitingText()
        {
            if (lastState == NetworkBattleMatchState.WaitingForPlayers)
            {
                return;
            }

            lastState = NetworkBattleMatchState.WaitingForPlayers;
            statusText.SetText("WAITING FOR PLAYERS\nWaiting for a guest to connect");
        }

        private void UpdateCountdownText()
        {
            var countdownValue = Mathf.CeilToInt(match.CountdownRemaining);

            if (lastState == NetworkBattleMatchState.Countdown &&
                lastCountdownValue == countdownValue)
            {
                return;
            }

            lastState = NetworkBattleMatchState.Countdown;
            lastCountdownValue = countdownValue;
            statusText.SetTextFormat("GET READY\n{0}", countdownValue);
        }

        private void UpdateResultText()
        {
            var localSide = ResolveLocalSide();
            var scoresChanged =
                lastPlayerScore != match.PlayerScore ||
                lastEnemyScore != match.EnemyScore;
            var sideChanged = lastLocalSide != localSide;

            if (lastState == NetworkBattleMatchState.Finished &&
                !scoresChanged &&
                !sideChanged)
            {
                return;
            }

            lastState = NetworkBattleMatchState.Finished;
            lastPlayerScore = match.PlayerScore;
            lastEnemyScore = match.EnemyScore;
            lastLocalSide = localSide;

            var resultText = BuildResultText(localSide);

            if (NetworkServer.active)
            {
                statusText.SetTextFormat(
                    "{0}\n{1} - {2}",
                    resultText,
                    match.PlayerScore,
                    match.EnemyScore
                );
            }
            else
            {
                statusText.SetTextFormat(
                    "{0}\n{1} - {2}\nWaiting for host rematch",
                    resultText,
                    match.PlayerScore,
                    match.EnemyScore
                );
            }
        }

        private string BuildResultText(NetworkPlayerSide localSide)
        {
            return match.Winner switch
            {
                NetworkBattleMatchWinner.Near when localSide == NetworkPlayerSide.Near =>
                    "YOU WIN",
                NetworkBattleMatchWinner.Far when localSide == NetworkPlayerSide.Far =>
                    "YOU WIN",
                NetworkBattleMatchWinner.None => "FINISHED",
                _ => "YOU LOSE",
            };
        }

        private static NetworkPlayerSide ResolveLocalSide()
        {
            var localPlayer = NetworkClient.localPlayer;

            if (localPlayer != null)
            {
                var character = localPlayer.GetComponent<NetworkBattleCharacter>();

                if (character != null)
                {
                    return character.Side;
                }
            }

            return NetworkServer.active
                ? NetworkPlayerSide.Near
                : NetworkPlayerSide.Far;
        }

        private void SetPanelVisible(bool visible)
        {
            if (panel.activeSelf != visible)
            {
                panel.SetActive(visible);
            }
        }

        private void SetRematchButtonVisible(bool visible)
        {
            if (rematchButton == null)
            {
                return;
            }

            if (rematchButton.gameObject.activeSelf != visible)
            {
                rematchButton.gameObject.SetActive(visible);
            }
        }

        private void OnRematchClicked()
        {
            match.RequestRematch();
        }

        private void ResetCachedState()
        {
            lastState = (NetworkBattleMatchState)(-1);
            lastCountdownValue = -1;
            lastPlayerScore = -1;
            lastEnemyScore = -1;
        }
    }
}
