# ネットワーク対戦設計

この文書は、`sph-swe-battle-game` にネットワーク対戦を追加するための設計方針と、
段階的な実装計画をまとめたものである。
実装で採用した内容と、検討中の案を区別して記録する。

## 目的

- 2人の人間が別々のPCから同じ試合に参加し、波で目的球を押し合えるようにする。
- まず同一LAN・直接接続で動作させ、その設計をインターネット対戦へ拡張する。
- サーバー／リレーはセルフホストできる構成を目指す。
- 本プロジェクトは学習用の試作であり、ネットワーク対応も段階的にMVPを積み上げる。

## 採用した技術

- **ネットワークライブラリ: Mirror（MITライセンス）**
  - 公式の主な配布元である **Unity Asset Store** から導入する（無料、導入バージョン 96.0.1）。
  - Mirrorは公式UPMパッケージを提供していないため、`manifest.json` での導入はできない。
  - Asset Storeからインポートした `Assets/Mirror` は**リポジトリにコミットして固定する**。
  - インポートに伴い依存（`com.unity.nuget.newtonsoft-json` 等）とDefine Symbolsもコミットする。
- **トランスポート: KCP（Mirror同梱、信頼性付きUDP）**
  - LANの直接IP接続で使用する。
  - WebGL以外のデスクトップ環境で動作する。
- **接続モデル: プレイヤーホストのリッスンサーバー方式**
  - ホストが自身のGPUで流体シミュレーションを実行し、試合状態の権威を持つ。
- **将来のオンライン化: セルフホストの軽量リレー（Light Reflective Mirror等）**
  - リレーは状態とイベントのパケット転送のみを担当し、GPUを必要としない。

## 前提となる制約

- GPU版の流体シミュレーションは非決定論的である。
  - 空間グリッドのアトミック加算により粒子順序が実行ごとに変わり、
    浮動小数点の加算順に依存して結果が一致しない。
  - 参照: `Assets/SphSwe/Shaders/Compute/SphSweSimulation.compute`
    の `InterlockedAdd` と密度・加速度の加算ループ。
- 決定論的になり得るのはCPU基準実装だけだが、その実装には固定ステップ駆動や
  造波・水面サンプルのAPIが無い。
- このため**決定論的ロックステップは採用せず、ホスト権威の状態同期**とする。

## 権威配分

| 状態 | 権威 | 方式 |
|---|---|---|
| 流体・水面 | 各クライアントのローカル | 見た目の一致は求めない |
| 目的球の位置 | ホスト | `NetworkObjectiveBall` で同期・クライアントは補間 |
| スコア | ホスト | `BattleScoreController` の値を `NetworkBattleMatch` が同期 |
| 試合進行（待機・カウントダウン・勝敗・再戦） | ホスト | `NetworkBattleMatch` の SyncVar |
| 側面波の発生 | ホスト | `PeriodicSideWaveController`（M3では未同期） |
| キャラ移動（左右X） | 各クライアント | `NetworkCharacterMovement`（ClientToServer同期） |
| 造波 | 発行者→ホスト | `NetworkCharacterActions` の Command でホスト流体へ適用 |
| 雷の発射 | 発行者→ホスト | Command でホストが命中判定・硬直を確定 |
| 硬直・クールダウン | ホスト | `NetworkCharacterStatus`（ServerToClient同期） |

陣営は、ホストが手前（Near、Player側）、ゲストが奥（Far、Enemy側）を担当する。
ゲスト側はカメラと左右入力を180度反転して操作する。
シミュレーション座標は両者で共有する。

## 同期設計

- **30Hz相当のスナップショット＋信頼性イベント**
  - 連続値は Mirror の `SyncVar` で同期する。
  - 離散イベント（造波・雷）は `[Command]` でホストへ送る。
- **予測・ロールバックは行わない（補間のみ）**
  - 自分のキャラはクライアント権威のため即時。
  - 相手キャラと目的球は受信値を補間して表示する。

## ネットワーク層の構成

配置: `Assets/SphSwe/Scripts/Networking/`

| ファイル | 役割 |
|---|---|
| `NetworkPlayerSide.cs` | 陣営（Near/Far）の定義 |
| `NetworkBattleSession.cs` | ホスト開始・IP直結参加・退出・接続状態 |
| `NetworkBattleCharacter.cs` | 陣営決定、スポーン位置、入力有効化、視点反転 |
| `NetworkCharacterMovement.cs` | 自キャラ左右位置のクライアント権威同期 |
| `NetworkCharacterStatus.cs` | 硬直・クールダウンのホスト権威同期 |
| `NetworkCharacterActions.cs` | 造波・雷のホストへの転送 |
| `NetworkObjectiveBall.cs` | 目的球位置のホスト権威同期とクライアント補間 |
| `NetworkBattleMatch.cs` | 試合状態・スコア・勝敗のホスト権威同期と再戦 |
| `NetworkBattleMatchHud.cs` | 待機・カウントダウン・結果画面・再戦ボタン |
| `NetworkBattleMatchTestDriver.cs` | M4検証用の自動得点・再戦（開発ビルドのみ） |
| `NetworkBattleCommandLine.cs` | 検証用コマンドライン引数の解釈 |
| `NetworkBattleAutoStartRunner.cs` | 検証用の自動接続・状態ログ出力 |

### asmdef を作らない判断

Mirrorは独自のasmdef（`Mirror`、`Mirror.Components`、`Mirror.Transports`）を持つ。
ゲームプレイ側のコードは現在 `Assembly-CSharp` にあり、asmdefから
`Assembly-CSharp` を参照することはできない。
そのためネットワーク層に専用asmdefを作らず、`Assembly-CSharp` に置いて
Mirrorのasmdef（Auto Referenced）を自動参照させる。
将来ゲームプレイ全体をasmdefへ移行する際に、ネットワーク層も分離できる。

## 既存クラスへの追加

- `WaveGenerator`: 波の発生成功時に `WaveGenerated` イベントを発行する。
- `LightningCannon`: 発射成功時に `LightningFired` イベントを発行し、
  クールダウン残り時間を権威値で上書きするメソッドを追加する。
- `StunStatus`: 硬直残り時間を権威値で上書きするメソッドを追加する。
- `PlayerController`: 左右入力に符号を掛ける `MovementInputSign` を追加する。

## セットアップ手順（Unity Editor）

1. `Assets/SphSwe/Scenes/sph_swe.unity` を開く。
2. メニュー `Tools/Battle/Setup/Configure Network Battle` を実行する。
   - `Network Manager` オブジェクトを作成し、`NetworkManager` と `KcpTransport` を追加。
   - `playerPrefab` に `PlayerCube.prefab` を設定。
   - `PlayerCube.prefab` に `NetworkIdentity` と各ネットワークコンポーネントを追加。
   - シーンの `ObjectiveBall` に `NetworkIdentity` と `NetworkObjectiveBall` を追加。
   - `Battle Match` オブジェクトを作成し、`NetworkIdentity` と `NetworkBattleMatch` を追加。
   - `Canvas` に `MatchPanel`（待機・カウントダウン・結果）と `Rematch` ボタン、
     `NetworkBattleMatchHud` を追加。
   - `NetworkBattleSession` にオフライン用キャラクター（`PlayerCube`/`EnemyCube`）を登録。
   - オフライン用の `PlayerCube` はネットワーク用プレハブのインスタンスを共有しているため、
     シーン上のインスタンスからは `NetworkIdentity` などのネットワークコンポーネントを除去する。
     残したままにするとMirrorがシーンオブジェクトとして扱い、プレイヤーが二重にスポーンする。
3. シーンを保存する。
4. 動作確認は「動作確認の手順（2クライアント）」に従う。

補足:
- MirrorはAsset Store版を `Assets/Mirror` にコミット済みのため、clone直後のインポート作業は不要。
  更新する場合のみ `Window > Package Manager > My Assets` から再インポートする。
- シーンオブジェクト（目的球）のスポーンが行われない場合は、
  Mirrorのシーンオブジェクト登録または `NetworkManager` の設定を確認する。

## 動作確認の手順（2クライアント）

GUI操作なしで、Editor（ホスト）とスタンドアロンビルド（ゲスト）の2プロセスで確認する。

1. メニュー `Tools/Battle/Build/Build macOS Player` で `Builds/macOS/sph-swe-battle-game.app` を作る。
   Build Settingsのシーン一覧に依存せず、`sph_swe.unity` を明示指定してビルドする。
2. EditorでPlayし、UniCortexの拡張 `battle_network_session` に
   `{"operation":"start_host"}` を送ってホストを開始する。
   `{"operation":"status"}` で接続数・キャラ数・陣営・座標を取得できる。
3. ビルドを次の引数で起動する。ゲストは引数だけで自動参加する。

   | 引数 | 役割 |
   |---|---|
   | `-netguest <address>` | 指定アドレスへ自動参加する |
   | `-nethost` | 自動でホストを開始する |
   | `-netport <port>` | 接続ポート（既定値 7777） |
   | `-netautomove <speed>` | 左右移動を自動入力する（同期の確認用） |
   | `-netdiaginterval <sec>` | `NETDIAG` ログの出力間隔 |
   | `-netautoact <sec>` | 指定間隔で造波・雷を自動発射する（M2/M3の確認用） |
   | `-netmatchtest` | ホストが自動で得点と再戦を実行する（M4の確認用） |
   | `-netleaveafter <sec>` | 指定秒後に退出する（切断の確認用） |
   | `-netquitafter <sec>` | 指定秒後に終了する |
   | `-logFile <path>` | プレイヤーログの出力先 |

4. 各プロセスのログに `NETDIAG` 行が出力される。
   接続状態、キャラ数、陣営、シミュレーション座標が1行ずつ記録されるため、
   2プロセスの値を突き合わせて検証できる。


### M4（試合進行）の確認手順

ホストとゲストを別プロセスで起動し、ホストに `-netmatchtest` を付ける。
ホストはプレイ中に目的球を交互のゴールへ移動させ、5点先取の決着後に自動で再戦する。

> [!NOTE]
> `-netmatchtest` は試合進行の検証専用であり、通常のゲームプレイではない。
> 目的球を約0.9秒ごとにゴール境界へ移動させるため、得点が非常に速く発生する。
> 通常の得点挙動を確認する場合は `-netmatchtest` を付けずに起動する。

```bash
# ホスト
Builds/macOS/sph-swe-battle-game-verify.app/Contents/MacOS/sph-swe-battle-game \
  -nethost -netmatchtest -netdiaginterval 0.5 -netquitafter 42 \
  -logFile Logs/m4-final-host.log

# ゲスト（ホスト起動の3秒後）
Builds/macOS/sph-swe-battle-game-verify.app/Contents/MacOS/sph-swe-battle-game \
  -netguest 127.0.0.1 -netdiaginterval 0.5 -netquitafter 42 \
  -logFile Logs/m4-final-guest.log
```

ホスト側は `NETDIAG match action=...`、両者に `NETDIAG tick=... matchState=...
matchScore=... winner=...` が出力される。期待する遷移は次のとおり。

```text
WaitingForPlayers
  → Countdown（3秒）
  → Playing
  → Finished（先取5点）
  → Countdown（再戦）
  → Playing ...
```

ゲスト切断の確認は、ゲストに `-netleaveafter <sec>` を付ける。
ホストが `WaitingForPlayers` へ戻り、`serverConnections=1` になれば成功。

Unity Editorをホストにする場合は、UniCortex拡張 `battle_network_session` の
`start_host` / `join` / `rematch` / `force_goal` / `status` を使う。
`force_goal` はホスト側の目的球をゴール境界へ移動させる検証用操作である。

## 実装フェーズ

- **M1（実装済み）**: Mirror導入、セッション確立、自キャラ移動同期、陣営・入力・視点。
- **M2（実装済み）**: 目的球同期、硬直・クールダウン同期。クールダウンと球位置は2クライアントで確認済み。
- **M3（実装済み）**: 造波・雷のイベント転送。ホストでの適用を確認済み。
  マージ後の `SpecialAttackController` 経路でも再確認済み（2026年12月9日）。側面波の同期は未実装。
- **M4（実装済み）**: カウントダウン、勝敗条件（先取5点）、結果画面、再戦、切断処理。
- **M5（実装済み）**: 入力ソース抽象化のリファクタ、AI練習モードの維持。
  設計と確認項目は [21-Input-Source-Abstraction.md](21-Input-Source-Abstraction.md) を参照。
- **M6（未実装）**: セルフホストリレーによるオンライン化。

## 検証項目

- [x] Mirror導入後、Unity 6.3 LTS でコンパイルできる。
- [x] ホスト開始で自キャラが手前に1体スポーンする。
- [x] ゲスト接続で両者に2体のキャラが表示される。
- [x] キャラクターのCubeが水面に沈んで見えない（`sideHeight` 1.75）。
- [x] 相手キャラの左右移動が補間されて表示される。
- [x] 目的球の位置が両者で概ね一致する（最大差 0.078、補間込み）。
- [x] 造波がホストの流体に反映される（`NETDIAG command=wave applied`）。
- [x] 雷のクールダウンがホスト権威で一致する。
- [x] 雷の硬直がホスト権威で一致する（命中時のstun残り時間の平均差 0.0056秒）。
- [x] 2人接続でカウントダウン後にプレイが開始する。
- [x] 先取5点で勝敗が確定し、結果画面が表示される。
- [x] スコアがホストとゲストで一致する。
- [x] 再戦でスコアと目的球がリセットされ、再びカウントダウンする。
- [x] ゲスト切断でホストが待機状態へ戻る。
- [x] 切断時にセッションが終了し、オフライン用キャラが復帰する。

確認済みの項目は、macOSの検証ビルド2プロセス（ホスト／ゲスト）と、
Unity Editor（ホストまたはゲスト）＋検証ビルドの組み合わせで確認した。

### M4検証結果（2026年12月2日）

macOS開発ビルド2プロセスで42秒間実行し、次の遷移を確認した。

```text
ホスト: WaitingForPlayers → Countdown(3.00) → Playing
       → Finished(5-4, Near) → Countdown → Playing
       → Finished(4-5, Far)  → Countdown → Playing ...
ゲスト: Countdown → Playing → Finished(5-4, Near)
       → Countdown → Playing → Finished(4-5, Far) → ...
```

- ホストとゲストの `matchState` / `matchScore` は同じtickで一致した。
- 結果画面はホストが `YOU WIN`、ゲストが `YOU LOSE` を表示し、
  最終スコアと再戦待ちメッセージを表示した。
- ホストの `Rematch` でスコアが0-0、目的球が中央へ戻り、カウントダウンが再開した。
- ゲストを `-netleaveafter 8` で退出させると、ホストは
  `WaitingForPlayers` へ戻り、`serverConnections=1` になった。
- 例外・NullReferenceは検出されなかった。

最終ビルドでは24秒の再確認も行い、`WaitingForPlayers → Countdown → Playing →
Finished(5-4, Near) → Countdown → Playing` と、ゲスト退出後の
`WaitingForPlayers` 復帰を確認した。

証跡:

- `Logs/m4-final-host.log`, `Logs/m4-final-guest.log`
- `Logs/m4-final2-host.log`, `Logs/m4-final2-guest.log`（最終ビルド）
- `Logs/m4-disconnect-host.log`, `Logs/m4-disconnect-guest.log`
- `Logs/m4-editor-countdown.png`, `Logs/m4-editor-result.png`
- `Logs/m4-editor-client-result2.png`
- `Logs/m4-height-playing.png`（キャラクター高さ修正後）
- `Logs/m4-height-final.png`（最終ビルドでホスト／ゲスト2体を確認）

### M3再検証（2026年12月9日・マージ後コード）

`main`（`27d9ec8`）から検証ビルドを作り直し、マージで
`SpecialAttackController` 経由になった雷砲の経路を2クライアントで確認した。
ホストは操作せず、ゲストだけ `-netautoact 4` で造波と必殺技を自動発射している。

- ゲストの造波は、ホスト側で12回 `NETDIAG command=wave applied` として適用された。
- ゲストの必殺技は、ホスト側で6回
  `NETDIAG command=special-attack applied used=True` として適用された。
  ゲスト側の自動発射12回のうち残り6回は共通クールタイム中で失敗し、Commandは送信されていない。
- ホスト（Near、z=-2.25）から雷を発射するとFar側のゲストへ命中し、
  ゲストが一切操作していない状態でも硬直した。
- 0.1秒間隔の診断で、stun残り時間はホスト側0.96、ゲスト側0.98まで上昇し、
  最大差0.10秒、平均差0.0056秒で一致した。命中は4回確認した。
- 例外・NullReferenceは検出されなかった。

証跡: `Logs/m3-verify-host.log`、`Logs/m3-verify-guest.log`、
`Logs/m3-stun2-host.log`、`Logs/m3-stun2-guest.log`

実入力（キー／マウス）での命中と、硬直中の画面エフェクトの見た目は未確認である。

### M5検証結果（2026年12月24日）

M5の入力ソース抽象化（`CharacterCommandExecutor`、`CharacterInputDriver`、
`SharedInputActionLease`、`AutoBattleInputSource`）を実装し、macOS開発ビルドの
2プロセスで既存の検証経路を確認した。

- `Builds/macOS/sph-swe-battle-game-verify.app` のビルドに成功した。
- ホスト／ゲストとも、ローカルプレイヤーだけが `inputEnabled=True inputActive=True`
  となり、リモートキャラクターは `inputActive=False` のままだった。
- `AutoBattleInputSource` 差し替え後も自動移動が同期され、Far側の左右反転が維持された。
- ゲストの自動造波・必殺技がホストへ適用された
  （`NETDIAG command=wave applied`、`command=special-attack applied`）。
- カウントダウン中の入力は無効、`Playing` 中のみ有効で、先取5点の決着と再戦が動作した。
- ホスト・ゲスト退出後に `offlineCharactersActive=True` へ復帰し、例外・NullReferenceは
  検出されなかった。
- セットアップメニュー（`Configure Network Battle` / `Configure Enemy AI`）を
  それぞれ2回実行しても例外・コンポーネント重複は発生しなかった。

証跡: `Logs/m5-net-host.log`、`Logs/m5-net-guest.log`、
`Logs/m5-host-leave.log`、`Logs/m5-guest-leave.log`、
`Logs/m5-setup-network.log`、`Logs/m5-setup-enemy.log`

未確認: OSの実キーボード・マウス操作そのもの（下記のとおり、オフライン復帰後の入力は
Input Systemの状態イベント注入とスクリーンショットで確認済み）。

### オフライン復帰後の目視確認（2026年12月24日）

ホストが退出してオフラインキャラクターが復帰した後について、開発ビルドの
`GameObject` 復帰とスクリーンショットで確認した。入力はmacOSのアクセシビリティ制約を
避けるため、Unity Input Systemの `Keyboard` デバイスへ状態イベントを注入する
一時QAドライバ（検証後に削除）で実キーと同じ `InputAction` 経路を駆動した。

- 復帰直後はPlayerCubeが画面中央下、EnemyCubeが奥に表示された
  （`Logs/m5-qa-shots2/host-009.png`）。
- Dキー注入でPlayerCubeが画面右端まで移動し、x座標が `0.000` から `2.250` へ
  変化した（`Logs/m5-qa-shots2/host-011.png`、`Logs/m5-offline-qa2.log`）。
- クールタイム完了後にSpaceキーを注入すると、Playerの必殺技クールタイムが
  `0.00` から `4.51` へ変化し、入力が必殺技発動まで到達した
  （`Logs/m5-qa-shots2/host-014.png`、`Logs/m5-offline-qa2.log`）。
- 復帰後もEnemy AIが造波を継続し（ログ上79回）、雷砲の発射と画面端エフェクト、
  水面の波を確認した（`Logs/m5-qa-shots2/host-014.png`）。
- 復帰後のログに例外・NullReferenceは検出されなかった。

### 検証で見つかった不具合

- **プレイヤーの二重スポーン**
  - オフライン用の `PlayerCube` がネットワーク用プレハブのインスタンスだったため、
    Mirrorがシーンオブジェクトとして扱い、ホスト開始時に2体目がスポーンしていた。
  - `Tools/Battle/Setup/Configure Network Battle` でシーンインスタンスから
    ネットワークコンポーネントを除去するよう修正した。
- **ネットワークキャラクターが水面に埋もれる**
  - ネットワーク用プレハブのY位置が1.2で、スポーン時に水面下へ埋もれていた。
  - `NetworkBattleCharacter` に `sideHeight` を追加し、陣営配置時に高さを揃えるよう修正した。
  - 当初はオフライン用キャラクターに合わせて1.5としたが、水面は密度比から約1.5の高さにあり、
    Cubeの半分が水中に入って沈んで見えていた。
  - 2026年12月9日に `sideHeight` を1.75へ上げ、Cubeの底面（1.75 - 高さ0.25）が
    水面に一致するよう修正した。オフライン用のシーンインスタンスもY=1.75へ揃えた。
  - 修正後の表示は `Logs/height-shots/host-007.png` で確認できる。

## 既知のリスクと未解決事項

- **Mirror × Unity 6.3 は公式に未確認**
  - Mirrorの公式ドキュメントはUnity 6.1までを明記している。
  - M1の最初の確認として、Unity 6.3でのコンパイルとPlayを検証する。
- **Light Reflective Mirror はコミュニティfork**
  - 更新時はリレーと全クライアントのバージョンを揃える必要がある。
- **移動チート**
  - 自分のキャラをクライアント権威にしているため、移動改ざんが可能。
  - LANの学習用では許容し、競技化する場合はホスト権威へ変更する。
- **水面の見た目不一致**
  - GPU非決定性により、両者の水面形状は一致しない。勝敗（球・スコア）は一致させる。
- **シーンオブジェクトのスポーン**
  - Mirrorのシーンオブジェクト機構に依存するため、実機で確認する。
- **再戦の開始権限**
  - 現状はホストだけが再戦を開始できる。クライアントはホストの開始を待つ。
- **試合待機中の操作**
  - 接続待ち・カウントダウン・結果表示中は、移動・造波・雷を停止する。
  - ホストが1人で練習したい場合は、ネットワーク対戦を開始しない。
- **雷の硬直（実入力）**
  - 命中時の硬直同期はホスト権威で確認済み（2026年12月9日）。
  - 検証は自動テストドライバ（`-netautoact`）のみで、実入力での命中は未確認。
- **検証用UI**
  - `NetworkConnectionDebugUI` のOnGUIが結果画面の左上に重なる。
  - 本番UIへ移行する際に、デバッグUIを開発ビルド限定または非表示にする。
