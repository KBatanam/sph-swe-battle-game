# 入力ソース抽象化（M5）設計

この文書は、ネットワーク対戦ロードマップ M5「入力ソース抽象化のリファクタ、AI練習モードの維持」の設計案をまとめたものである。
独立レビュー（DeepSeek V4.1 Flash / Qwen4 Max）と監査で挙がった指摘を反映した改訂版である。
採用が決まった内容から順次実装へ反映する。

## 目的

- キャラクターを操作する「入力の取得元」と「キャラクターに行わせる操作」を分離する。
- ローカルプレイヤー入力、Enemy AI、検証用のスクリプト入力を同じ操作経路へ載せる。
- オフラインの AI 練習モード（Player vs Enemy AI）の挙動を維持する。
- ネットワーク対戦の既存挙動（入力権限、Far側の左右反転、試合状態による入力停止、ホスト権威、切断後のオフライン復帰）を変えない。
- ネットワークプロトコル、同期方式、権威配分は変更しない。

## 現状の課題

- `PlayerController` が Input System の入力を読み、`BattleCharacterMotor`、`WaveGenerator`、`SpecialAttackController` を直接操作している。
- `EnemyController` も同じ3コンポーネントを直接操作している。
- 入力の取得元ごとに「誰がどのコンポーネントを呼ぶか」が分散しており、新しい入力ソースを追加するたびに同じ配線が必要になる。
- `NetworkBattleCharacter` が入力制御のつもりで `PlayerController`、`WaveGenerator`、`SpecialAttackController`、`EnemyController` の `enabled` を個別に切り替えている。
  - 実際に入力を止めているのは `PlayerController.enabled = false` である。
  - `WaveGenerator.enabled` は `Update` を持たず、`TryGenerateWave()` も `enabled` を参照しないため実質的に無関係である。
  - `SpecialAttackController.enabled` は入力制御ではなく、クールダウンの時間更新を止める意味を持つ。
- `WaveGenerationInput` は Input System から `WaveGenerator` を直接呼ぶ古い経路で、シーン・プレハブから参照されていない。
- `PlayerCube.prefab` の4つの Input Action Reference は同一の共有 Input Action アセットを参照している。複数キャラクターが同じ `InputAction` を `Enable` / `Disable` すると、他キャラクターのローカル入力に影響する。
- ネットワークスポーン時、`NetworkBattleCharacter.OnStartClient` / `OnStartLocalPlayer` が呼ばれるまでの間に Driver の `Update` が走る可能性があり、既定で入力を有効にすると非ローカルキャラクターが一瞬入力を購読・処理しうる。

## 基本方針

責務を次の3層に分ける。

```text
入力ソース（何を入力とするか）
  PlayerController          : Input System
  EnemyController           : AIの意思決定
  AutoBattleInputSource     : 検証用スクリプト入力（実行時のみ）
        │ ICharacterCommandTarget 経由で操作を依頼
        ▼
操作窓口（キャラクターに何をさせるか）
  CharacterCommandExecutor : 移動・造波・必殺技・スロット選択を各コンポーネントへ委譲
        │
        ▼
既存のゲームルール
  BattleCharacterMotor / WaveGenerator / SpecialAttackController
```

- 入力ソースは「方向・造波・必殺技・スロット選択」の意図だけを出す。
- 硬直・クールタイム・空スロット・GPUリクエスト失敗などの拒否判定は、引き続き既存コンポーネント側に残す。
- 入力ソースの選択、有効・無効、購読ライフサイクルは `CharacterInputDriver` が一元管理する。
- `EnemyController` の意思決定ロジック（優先順位、タイマー、照準固定、難易度パラメータ）は変更しない。

## インターフェース

`Assets/SphSwe/Scripts/Gameplay/` に追加する。

```csharp
namespace SphSwe.Gameplay
{
    /// <summary>
    /// キャラクターへの操作要求を受け付ける窓口。
    /// 各メソッドの戻り値は、硬直・クールタイム・空スロットなどにより
    /// 実際に操作が受け付けられたかどうかを表す。
    /// </summary>
    public interface ICharacterCommandTarget
    {
        bool IsSpecialAttackReady { get; }

        void SetHorizontalDirection(float direction);

        bool TryGenerateWave();

        bool TryUseSelectedSpecialAttack();

        void SelectPreviousSpecialAttackSlot();

        void SelectNextSpecialAttackSlot();
    }

    /// <summary>
    /// キャラクターの操作入力を供給する入力ソース。
    /// </summary>
    public interface ICharacterInputSource
    {
        /// <summary>
        /// 入力の有効・無効を切り替える。
        /// ローカル入力では Input Action の購読と解除、保留イベントの破棄に使用する。
        /// </summary>
        void SetInputEnabled(bool enabled);

        /// <summary>
        /// 1フレーム分の入力を処理し、必要な操作を target へ依頼する。
        /// 有効時のみ呼ばれる。
        /// </summary>
        void ApplyInput(ICharacterCommandTarget target, float deltaTime);
    }
}
```

- コマンドの `direction` はシミュレーション座標系の左右方向とする。
- `deltaTime` はドライバーが `Time.deltaTime` を1回だけ取得して渡す。ソース内で `Time.deltaTime` を再取得しない。

## 各コンポーネントの責務

### 新規: `CharacterCommandExecutor`

`ICharacterCommandTarget` の実装。`BattleCharacterMotor`、`WaveGenerator`、`SpecialAttackController` をシリアライズ参照で持ち、各メソッドを委譲するだけの薄い窓口とする。

- `[DisallowMultipleComponent]` を付ける。
- `SetHorizontalDirection` → `BattleCharacterMotor.SetHorizontalDirection`
- `TryGenerateWave` → `WaveGenerator.TryGenerateWave`
- `TryUseSelectedSpecialAttack` → `SpecialAttackController.TryUseSelectedSpecialAttack`
- `SelectPreviousSpecialAttackSlot` / `SelectNextSpecialAttackSlot` → 対応する選択メソッド
- `IsSpecialAttackReady` → `SpecialAttackController.IsReady`
- 参照欠落は `Awake` の `ValidateReferences()` で具体的なコンポーネント名を含む例外として検出する。
- 追加のルールや状態は持たない。

### 新規: `CharacterInputDriver`

キャラクターごとに1つ配置し、入力ソースと操作窓口を接続する。
**論理的な入力有効状態・Unity ライフサイクル・ソースコンポーネントの enabled・実際にソースへ適用済みの状態を単一の関数で同期する。**

```csharp
[DisallowMultipleComponent]
[DefaultExecutionOrder(-100)]
public sealed class CharacterInputDriver : MonoBehaviour
{
    [SerializeField, Required]
    private CharacterCommandExecutor commandExecutor;

    // Unityはインターフェース型のコンポーネント参照をシリアライズできないため、
    // MonoBehaviour参照として保持し、AwakeでICharacterInputSourceへキャスト・検証する。
    [SerializeField, Required]
    private MonoBehaviour inputSourceBehaviour;

    /// <summary>
    /// シリアライズ初期値。ネットワーク用 PlayerCube プレハブでは false、
    /// オフライン PlayerCube シーンインスタンスと EnemyCube プレハブでは true。
    /// </summary>
    [SerializeField]
    private bool inputEnabledAtStart;

    /// <summary>論理的な入力有効状態。SetInputEnabled でのみ変更する。</summary>
    public bool IsInputEnabled { get; private set; }

    /// <summary>実際に入力ソースへ有効状態を適用済みかどうか。</summary>
    public bool IsInputActive { get; private set; }

    /// <summary>現在設定されている入力ソースのコンポーネント参照。</summary>
    public MonoBehaviour InputSourceBehaviour => inputSourceBehaviour;

    public void SetInputEnabled(bool enabled);
    public void SetInputSource(MonoBehaviour sourceBehaviour);
}
```

#### 状態モデルと `RefreshEffectiveState()`

ドライバーの状態更新は、通常の遷移を担う `RefreshEffectiveState()` と、ソース差し替え時だけ使う `DeactivateSourceForReplacement()` の2経路に限定する。個別メソッドが `IsInputActive` を直接操作してはならない。

```csharp
// 概念実装。実装ではキャスト済み ICharacterInputSource を保持する。
private void RefreshEffectiveState()
{
    var source = currentSource;
    var hasValidSource = sourceBehaviour != null && source != null;
    var shouldBeActive =
        IsInputEnabled &&
        isLifecycleActive &&
        isActiveAndEnabled &&
        hasValidSource &&
        sourceBehaviour.isActiveAndEnabled;

    if (shouldBeActive == IsInputActive)
    {
        return;
    }

    IsInputActive = shouldBeActive;

    if (shouldBeActive)
    {
        source.SetInputEnabled(true);
    }
    else
    {
        // 破棄済みソースへの呼び出しを避ける。
        if (hasValidSource)
        {
            source.SetInputEnabled(false);
        }

        if (commandExecutor != null)
        {
            commandExecutor.SetHorizontalDirection(0f);
        }
    }
}

// SetInputSource からのみ呼ぶ。
private void DeactivateSourceForReplacement()
{
    if (!IsInputActive)
    {
        return;
    }

    IsInputActive = false;

    if (sourceBehaviour != null && currentSource != null)
    {
        currentSource.SetInputEnabled(false);
    }
}
```

- `Awake`:
  - `commandExecutor` / `inputSourceBehaviour` を解決・検証する。
  - `inputSourceBehaviour as ICharacterInputSource` をキャストし、null なら具体的な例外を投げる。
  - `IsInputEnabled = inputEnabledAtStart;`
  - `IsInputActive = false;`（まだソースへ適用していない）
- `OnEnable`:
  - `isLifecycleActive = true;`
  - `RefreshEffectiveState();`
- `OnDisable`:
  - `isLifecycleActive = false;`
  - `RefreshEffectiveState();`（実効状態が true だった場合はソース無効化と0リセットを実行）
  - 実効状態に関係なく `commandExecutor.SetHorizontalDirection(0f);` を保証する。
  - **`IsInputEnabled` は変更しない。**
- `Update`:
  - `RefreshEffectiveState();`
  - `IsInputActive` が true の場合だけ `currentSource.ApplyInput(commandExecutor, Time.deltaTime)` を呼ぶ。
  - 実効状態が false のフレームでは `ApplyInput` を呼ばず、モーター方向の毎フレーム上書きもしない。
- `SetInputEnabled(bool enabled)`:
  - `IsInputEnabled = enabled;`
  - **`enabled == false` の場合は、既に false であっても必ず `commandExecutor.SetHorizontalDirection(0f);` を実行する。**
  - その後 `RefreshEffectiveState();` を呼ぶ。
  - 既に false の状態で再度 false を設定した場合、0リセット以外の副作用は発生しない（`IsInputActive` は false のままなのでソースへの再通知は起きない）。
  - `true` の場合はライフサイクルとソースが有効なときに限りソースを有効化する。
- `SetInputSource(MonoBehaviour sourceBehaviour)`:
  - 最初に新しい参照を検証する。
    - null または `ICharacterInputSource` でない場合は例外を投げ、**現在のソース・モーター方向・参照カウントを一切変更しない**。
  - 同一参照なら何もしない。
  - `DeactivateSourceForReplacement()` で旧ソースを無効化し、`IsInputActive = false` にする。
  - 旧ソースの状態にかかわらず `commandExecutor.SetHorizontalDirection(0f);` を実行する。
  - `inputSourceBehaviour` とキャスト済み参照を新ソースへ差し替える。
  - `RefreshEffectiveState();` を呼び、新ソースが有効なら `SetInputEnabled(true)` を適用する。
- `OnDestroy`:
  - Unity は通常 `OnDisable` → `OnDestroy` の順で呼ぶため、`OnDisable` 済み（`isLifecycleActive == false`）なら何もしない。
  - `OnDisable` を経ずに破棄された場合のみ、`isLifecycleActive = false` にして、`commandExecutor != null` を確認したうえで `RefreshEffectiveState()` と `commandExecutor.SetHorizontalDirection(0f)` を実行する。破棄済み参照へはアクセスしない。
- 入力ソース側の内部有効状態:
  - `PlayerController` と `AutoBattleInputSource` は **内部フラグを false・未購読の状態で初期化する**。`CharacterInputDriver` の `IsInputActive` も false で開始するため、初回有効化では必ずソースの `SetInputEnabled(true)` が呼ばれ、購読・リース取得・タイマー初期化が行われる。
  - ソースの `SetInputEnabled` は冪等とし、同じ値の再通知で二重購読・二重解放を起こさない。

#### ネットワークプレハブの初期状態

- ネットワークスポーン直後の購読・入力処理を防ぐため、**`PlayerCube.prefab` の `CharacterInputDriver.inputEnabledAtStart` は `false`** とする。
- `NetworkBattleCharacter.matchInputEnabled` の初期値も `false` にする。`SetMatchInputEnabled(bool)` は `NetworkBattleMatch.ApplyGameplayGate()` が毎フレーム呼び、試合状態が `Playing` のときだけ true になる。
- `NetworkBattleCharacter.ApplyInputAvailability()` は `isLocalPlayer && matchInputEnabled` が true のときだけ `inputDriver.SetInputEnabled(true)` を呼ぶ。
  - 結果として、ローカル／リモートの判定前、待機中、カウントダウン中、結果表示中はドライバーが無効のままとなり、ソースの購読も `SharedInputActionLease.Acquire` も行われない。
- オフライン用 `PlayerCube` シーンインスタンスは、`Configure Network Battle` が `inputEnabledAtStart = true` をシーンオーバーライドとして設定する。オフラインでは `NetworkBattleCharacter` が除去されているため、ドライバーの `OnEnable` で即座に有効になる。
- `EnemyCube.prefab` のドライバーは `inputEnabledAtStart = true` とする（オフライン専用）。

#### ソースコンポーネントの enabled

- 実効状態の判定に `sourceBehaviour.isActiveAndEnabled` を含める。Inspector や他コードから `EnemyController.enabled = false` / `PlayerController.enabled = false` にした場合も、次の Driver `Update` で無効化が検出され、ソースの購読解除とモーター0が行われる。
- ソースコンポーネントは従来の `OnEnable` / `OnDisable` で自前の購読・停止処理を行わない。購読と停止は Driver の `RefreshEffectiveState()` 経由の `SetInputEnabled` に一本化する。

#### 実行順

- `CharacterInputDriver` に `[DefaultExecutionOrder(-100)]` を付ける。
- 現状、造波・必殺技・スロット選択は Input System の `performed` コールバック（`Update` より前）で即時実行され、`StunStatus.Update` や `SpecialAttackController.Update` より先に走っていた。
- Driver を default order (0) の各コンポーネントより先に実行することで、この相対順序を再現する。
  - Driver → `StunStatus.Update` / `SpecialAttackController.Update` / `NetworkCharacterStatus.Update` / `BattleCharacterMotor.Update` / `NetworkBattleMatch.Update`
- `NetworkBattleMatch.Update` は default order のまま。試合状態が `Playing` へ遷移したフレームで `NetworkBattleCharacter.SetMatchInputEnabled(true)` が呼ばれ、Driver は次フレームから入力を反映する。
- 移動方向の設定が常に `BattleCharacterMotor.Update` より前になるため、移動入力は一貫して同じフレームで積分される。従来は実行順が未保証だった。
- プロジェクトに `MonoManager.asset` による明示的なスクリプト実行順設定は追加しない。順序はこの属性と設計文書で固定する。

## 挙動差分の契約（実行順・境界）

「挙動を変えない」の範囲を次の契約として定義する。下表は**入力挙動**の契約であり、これ以外の入力挙動の差は許容しない。検証用ログ（`-netautoact` の出力件数・時刻）の変更は入力挙動そのものではなく検証出力仕様の変更として別途再ベースライン化する。

| 項目 | 新設計の順序 | 旧挙動との差 | 合格基準 |
|---|---|---|---|
| 造波・必殺技・スロット選択 | Driver(-100) が `StunStatus.Update` / `SpecialAttackController.Update` より前に評価 | 旧 `performed` コールバックと同様、硬直・クールダウンのデクリメント前に評価 | 硬直解除フレーム・クールダウン完了フレームの受理可否が旧実装と同じ |
| プレイヤー移動入力 | Driver(-100) → `BattleCharacterMotor.Update` の順で固定 | 旧実装は実行順未保証で最大1フレーム遅延しえた。新実装は常に同一フレームで積分 | 入力方向の反映が遅れる方向に変わらないこと。停止入力はモーター更新前に反映される |
| Enemy AI の意思決定 | Driver(-100) → 状態・モーター系 Update | 旧 `EnemyController.Update` は default order で実行順未保証。新実装は必ず状態デクリメント前に評価 | 移動・造波・照準・発射の結果が1フレーム以内の差に収まり、二重発火しないこと |
| 試合ゲート | Driver は Match.Update より先。Match が `Playing` を確定した次フレームから入力有効 | 旧実装は `NetworkBattleCharacter.OnStartLocalPlayer` で先に有効化され、Match.Update が止めるまで最大1フレーム動きえた | 待機中・カウントダウン中・結果表示中に操作が一度も受理されないこと。`Playing` 開始後に入力が反映されること |
| ネットワークプレイヤーの初期状態 | プレハブの Driver は無効既定。`matchInputEnabled` も false 既定 | 旧実装はローカル判定直後から入力有効 | スポーン直後にリモート／待機中キャラクターが購読・キュー蓄積・操作を行わないこと |

## 共有 Input Action の所有権

`PlayerCube.prefab` の Input Action Reference は共有アセットを指すため、複数 `PlayerController` が同じ `InputAction` の `Enable` / `Disable` を直接操作してはならない。

### 新規: `SharedInputActionLease`

`PlayerController` から利用する内部ヘルパー（`Assets/SphSwe/Scripts/Gameplay/`）。

- `Dictionary<InputAction, int>` で参照数を保持する。
- `Acquire(action)`:
  - 参照数が 0→1 のときだけ `action.Enable()`。
  - 参照数をインクリメント。
- `Release(action)`:
  - 参照数をデクリメント。
  - 1→0 のときだけ `action.Disable()`。
  - 未取得のアクションを Release した場合は例外を投げ、二重解放を検出する。
- `PlayerController` は `SetInputEnabled(true)` で4アクションを取得し、`SetInputEnabled(false)` と `OnDestroy` で解放する。
- ネットワークプレイヤーの Driver は `inputEnabledAtStart = false` なので、スポーン直後に購読・取得を行うことはない。ゲートが `Playing` を許可したローカルプレイヤーだけが取得するため、非ローカルや待機中キャラクターによる参照カウント操作は発生しない。

### 変更: `PlayerController`

ローカルプレイヤー用の `ICharacterInputSource` 実装へ変更する。クラス名は既存のプレハブ・シーン・文書との互換性のため維持する。

- シリアライズ参照を Input Action 4つだけに整理し、`characterMotor`、`waveGenerator`、`specialAttackController` への直接参照を削除する。
- `MovementInputSign` は維持する。コマンドの `direction` はシミュレーション座標系とし、`ApplyInput` 内で `movementInput.x * MovementInputSign` を適用する。
- **既存の `OnEnable` / `OnDisable` による購読・Enable と `Update` は削除する。** 購読ライフサイクルは `SetInputEnabled` のみに集約し、二重購読・二重発火を防ぐ。
- `OnDestroy` で購読中なら解除し、共有アクションの参照を解放する。
- `SetInputEnabled(true)`:
  - 内部有効フラグ（初期値 false）が既に true なら何もしない。
  - 内部有効フラグを true にし、保留キューを Clear する。
  - 共有アクション4つを `SharedInputActionLease.Acquire` する。
  - `GenerateWave`、`UseSpecialAttack`、`SelectSpecialAttack` の `performed` を購読する。
- `SetInputEnabled(false)`:
  - 内部有効フラグが false ならキューの Clear だけ行い、二重解除しない。
  - 内部有効フラグを false にし、購読を解除し、共有アクションを `Release` する。
  - 保留キューを Clear する。
- `OnDestroy` は内部有効フラグが true の場合だけ購読解除と `Release` を行い、参照カウントを残さない。
- Input Action の購読は `SetInputEnabled` 経由のみ。すべてのキャラクターで Input Action が共有されていても、入力イベントを受け取るのは有効化されたローカルソースだけになる。

#### 入力イベントキュー

- `performed` コールバック内では操作を実行せず、次の構造体を再利用可能なキューへ到着順に積む。
  ```csharp
  private enum PlayerInputEventType
  {
      GenerateWave,
      UseSpecialAttack,
      SelectSpecialAttack,
  }

  private readonly struct PlayerInputEvent
  {
      public PlayerInputEventType Type { get; }
      public float Value { get; }
  }
  ```
- `SelectSpecialAttack` はコールバック時点の `context.ReadValue<float>()` を `Value` に保持する。`ApplyInput` 実行時に現在値を読み直さない。
- `SelectSpecialAttack` は Value/Axis アクションで、キーを離した際の `0` でも `performed` が発火する。**`Value == 0` は無視**し、`> 0` を前スロット、`< 0` を次スロットとして従来と同じ向きに適用する。
- 同一フレームに複数イベント（ホイール複数ノッチ、W/S と Space の同時押しなど）が発生しても、到着順に1件ずつ処理する。
- `ApplyInput(target, deltaTime)`:
  - `movementAction.action.ReadValue<Vector2>()` の X に `MovementInputSign` を掛け、`target.SetHorizontalDirection` へ渡す。
  - キューに積まれたイベントを先頭から処理する。
    - `GenerateWave` → `target.TryGenerateWave()`。Editor ログは既存どおり `#if UNITY_EDITOR` の条件と内容を維持する。
    - `UseSpecialAttack` → `target.TryUseSelectedSpecialAttack()`。Editor ログも同様。
    - `SelectSpecialAttack` → 値に応じて `target.SelectPreviousSpecialAttackSlot()` / `target.SelectNextSpecialAttackSlot()`。0 は何もしない。
  - 処理後にキューを Clear する。
- W/S 押しっぱなしで再有効化すると、Value アクションの `initialStateCheck` によりスロット選択が発火しうる。これは既存挙動であり、回帰で許容範囲として確認する。

### 変更: `EnemyController`

`ICharacterInputSource` 実装へ変更し、AIの意思決定だけを担当する。

- シリアライズ参照から `characterMotor`、`waveGenerator`、`specialAttackController` を削除する。
  - 残す参照: `simulation`、`playerTransform`、`objectiveBall` と既存の調整パラメータ。
- `SetInputEnabled(bool)` は状態を変更しない no-op とする。`ApplyInput` が呼ばれないことで停止し、再開時は内部タイマー・照準状態から継続する。
- `ApplyInput(target, deltaTime)` に既存の `Update` の意思決定を移す。
  - `characterMotor.SetHorizontalDirection(...)` → `target.SetHorizontalDirection(...)`
  - `waveGenerator.TryGenerateWave()` → `target.TryGenerateWave()`
  - `specialAttackController.IsReady` → `target.IsSpecialAttackReady`
  - `specialAttackController.TryUseSelectedSpecialAttack()` → `target.TryUseSelectedSpecialAttack()`
- `UpdateWaveGeneration` / `UpdateLightningAttack` は引数の `deltaTime` を使用し、`Time.deltaTime` を再取得しない。
- `TryGenerateWave` / `TryUseSelectedSpecialAttack` の戻り値を使ったタイマー・照準状態の更新は従来どおり維持する。
- `OnDisable` の移動方向リセットは削除する。ソースの無効化時の0リセットは `CharacterInputDriver` が担う。
- 硬直中の移動・造波拒否は既存コンポーネント側で行われるため、AI側で重複して判定しない。

### 変更: `NetworkBattleCharacter`

入力制御の責務を `CharacterInputDriver` に寄せる。

- `enemyController` シリアライズ参照と無効化処理を削除する。
  - ネットワーク用 `PlayerCube` プレハブには AI 入力ソースを配置しない。
  - AI練習用の `EnemyCube` はオフライン専用であり、ネットワーク開始時に `NetworkBattleSession` がオフラインキャラクターごと無効化する。ネットワーク対戦で AI が動く余地を残さない。
- 参照: `CharacterInputDriver inputDriver` と `PlayerController playerController`（`MovementInputSign` 設定用）。シリアライズ参照を優先し、未設定なら `Awake` で `GetComponent` 解決する。見つからない場合は具体的な例外を投げる。
- `matchInputEnabled` の初期値は **false** とする。
- `SetMatchInputEnabled(bool)`:
  - 既存の早期 return ガードは維持する。
  - false 遷移時は `inputDriver.SetInputEnabled(false)` が移動方向を0にする。
- `ApplyInputAvailability()`:
  - `isLocallyControlled = isLocalPlayer && matchInputEnabled`
  - `inputDriver.SetInputEnabled(isLocallyControlled)`
  - `playerController.MovementInputSign` を Far 側なら `-1`、Near 側なら `1` に設定する。
- `SpecialAttackController.enabled = isLocallyControlled || isServer` は入力制御ではなくクールダウンの時間更新の担当を表すため、現在の式を維持する（コメントで意図を明記する）。
- `waveGenerator.enabled` の切り替えは入力を止める効果がなく誤解を生むため削除する。
- `MovementInputSign` はローカル入力固有の状態なので `PlayerController` に残す。`NetworkBattleCharacter` が明示的に設定する。

### 変更: `NetworkBattleAutoStartRunner` と検証用入力ソース

検証用の自動操作も新しい入力経路を通す。

#### 新規: `AutoBattleInputSource`（開発・検証用）

`ICharacterInputSource` を実装する実行時追加コンポーネント。`NetworkBattleAutoStartRunner` がローカルプレイヤーへ追加し、`driver.SetInputSource` で差し替える。

- `Configure(float autoMoveSpeed, float autoActionIntervalSeconds)` で既存の runner オプション値を設定する。有効化前に呼び出すこととし、実行時は `SetInputSource` の前に1度だけ呼ぶ。内部有効フラグが false の間は `elapsed` / `nextActionAt` をリセットする。
- 内部状態: `elapsed`、`nextActionAt`、`inputEnabled`（初期値 false）。
- `SetInputEnabled(true)`:
  - 既に有効なら何もしない。
  - `elapsed = 0f; nextActionAt = 0f; inputEnabled = true;`
- `SetInputEnabled(false)`:
  - `elapsed = 0f; nextActionAt = 0f; inputEnabled = false;`
- `ApplyInput(target, deltaTime)`:
  - `elapsed += deltaTime;`
  - `autoMoveSpeed > 0` の場合、`Mathf.Sin(elapsed * autoMoveSpeed * Mathf.PI)` を `target.SetHorizontalDirection` へ渡す。
  - `autoActionIntervalSeconds > 0` かつ `elapsed >= nextActionAt` の場合:
    - `target.TryGenerateWave()` と `target.TryUseSelectedSpecialAttack()` を実行する。
    - 既存の `NETDIAG action=autoact wave={waveGenerated} specialAttack={specialAttackUsed}` ログを出力する。
    - `nextActionAt = elapsed + Mathf.Max(1f, autoActionIntervalSeconds);`
  - これにより有効化直後の最初の `ApplyInput` で1回実行され、以降は既存と同じ最低1秒間隔になる。
- ドライバーの入力ゲートを尊重するため、待機中・カウントダウン中・結果表示中は `SetInputEnabled(false)` となり、経過時間・次回実行時刻がリセットされる。**`-netautoact` は試合が `Playing` の間だけ動作する。** 既存の「接続直後・待機中から出力される」ログとは件数・時刻が変わるため、M3/M4 検証の受入条件は「`Playing` 中に `NETDIAG command=...` が記録されること」とし、ログ件数は再ベースライン化する。
- `-netautomove` も同様に `Playing` 中だけ動作する。

#### ランナーの状態管理

`NetworkBattleAutoStartRunner` は次を満たす。

- `UpdateAutoMove` / `UpdateAutoAction` のモーター・`WaveGenerator`・`SpecialAttackController` 直接操作は削除する。
- ローカルプレイヤー参照を保持し、`NetworkClient.localPlayer` が変わったときだけ再セットアップする。
  - local player が null になったら保持参照をクリアする（切断時）。
  - 新しい local player を検出したら、そのオブジェクトに `AutoBattleInputSource` が無ければ1度だけ `AddComponent` し、`Configure(options.AutoMoveSpeed, options.AutoActionIntervalSeconds)` を呼ぶ。
  - その local player の `CharacterInputDriver` を取得し、`driver.InputSourceBehaviour` が当該 `AutoBattleInputSource` と参照一致しなければ `SetInputSource` で差し替える。
  - 再接続・再スポーン時も同じ手順で新しい local player に再適用する。
- `AutoMoveSpeed <= 0` かつ `AutoActionIntervalSeconds <= 0` の場合は何も追加・差し替えしない。
- local player は存在するが `CharacterInputDriver` が無い場合、`NETDIAG action=auto-input-error reason=driver-missing` を1回だけ出力する（同一 local player につき重複出力しない）。
- `NetworkBattleAutoStartRunner.UpdateDiagnostics` のキャラクター行に `inputEnabled`（論理）・`inputActive`（実効）・`inputSource`（`driver.InputSourceBehaviour != null ? driver.InputSourceBehaviour.GetType().Name : "None"`）を追加し、ゲート・差し替え・復帰をログで確認できるようにする。

### 削除: `WaveGenerationInput`

シーン・プレハブから参照されておらず、入力経路を二重化するだけなので `.cs` と `.cs.meta` を削除する。

## シーン・プレハブ構成

### オフライン用プレイヤー（`PlayerCube.prefab` とシーン上の `PlayerCube`）

```text
PlayerCube
├── BattleCharacterMotor
├── WaveGenerator
├── SpecialAttackController
├── CharacterCommandExecutor  （3コンポーネントを参照）
├── PlayerController          （Input Action を参照）
└── CharacterInputDriver      （Executor と PlayerController を参照）

PlayerCube.prefab            : inputEnabledAtStart = false（ネットワークスポーン用）
シーン上の PlayerCube        : inputEnabledAtStart = true（オフライン用オーバーライド）
```

- ネットワーク対戦時はプレハブからスポーンし、`NetworkBattleCharacter` が試合状態に応じて入力を切り替える。
- オフラインではシーンインスタンスのオーバーライドにより Driver が即座に有効になる。

### オフラインAI練習用（`EnemyCube.prefab` とシーン上の `EnemyCube`）

```text
EnemyCube
├── BattleCharacterMotor
├── WaveGenerator
├── SpecialAttackController
├── EnemyController           （Simulation、PlayerTransform、ObjectiveBall を参照）
├── CharacterCommandExecutor  （3コンポーネントを参照）
└── CharacterInputDriver      （Executor と EnemyController を参照、inputEnabledAtStart = true）
```

- オフラインでは `PlayerCube` と `EnemyCube` がそれぞれ独立にドライバーを持つ。
- ネットワーク開始時は `NetworkBattleSession` が両方を無効化し、退出時に再び有効化する。ドライバーの `OnEnable` / `OnDisable` は論理的な `IsInputEnabled` を変更しないため、復帰時も追加処理は不要。
- `EnemyCube.prefab` 単体では `EnemyController.simulation` / `playerTransform` / `objectiveBall` はシーン固有参照のため null である。別シーンへプレハブを配置する場合は、そのシーンの参照を設定する（未設定時は `ValidateReferences` が例外を出す）。この仕様は既存どおりであり、M5で変更しない。

### セットアップメニュー

#### `Tools/Battle/Setup/Configure Network Battle`

- `PlayerCube.prefab` を `PrefabUtility.LoadPrefabContents` で開き、以下を保証して保存する（既存処理を踏襲）。
  - `CharacterCommandExecutor` を追加し、`BattleCharacterMotor`、`WaveGenerator`、`SpecialAttackController` を参照させる。
  - `CharacterInputDriver` を追加し、`commandExecutor` と `inputSourceBehaviour`（`PlayerController`）を参照させ、`inputEnabledAtStart = false` にする。
  - `NetworkBattleCharacter.inputDriver` と `NetworkBattleCharacter.playerController` のシリアライズ参照も明示的に設定する（`GetComponent` フォールバックに依存しない）。
  - 既存の `PlayerController` 参照はそのまま維持する。
  - 旧シリアライズフィールド（`NetworkBattleCharacter.enemyController`、`PlayerController` のコンポーネント参照）が残らないよう、プレハブ保存でクリーンアップする。
- オフラインシーンインスタンスからネットワークコンポーネントを除去する既存処理は維持する。
- オフラインシーンインスタンスの `CharacterInputDriver` に `inputEnabledAtStart = true` のシーンオーバーライドを設定する。また、シーンインスタンスに残る旧フィールドの stale override を `PrefabUtility.GetPropertyModifications` / `SetPropertyModifications` で除去する。

#### `Tools/Battle/Setup/Configure Enemy AI`

- `EnemyCube.prefab` アセットを `PrefabUtility.LoadPrefabContents` で開き、以下を保証して保存する。
  - `CharacterCommandExecutor` を追加し、プレハブ内の `BattleCharacterMotor`、`WaveGenerator`、`SpecialAttackController` を参照させる。
  - `CharacterInputDriver` を追加し、`commandExecutor` と `inputSourceBehaviour`（`EnemyController`）を参照させ、`inputEnabledAtStart = true` にする。
  - 削除された `EnemyController.characterMotor` / `waveGenerator` / `specialAttackController` への `SetObjectReference` は行わない。
- シーン上の `EnemyCube` インスタンスに対しては、シーン固有参照（`EnemyController.simulation`、`playerTransform`、`objectiveBall`）だけをオーバーライドとして設定する。
- シーンインスタンスの PropertyModification から、削除済みフィールド（`EnemyController.characterMotor` / `waveGenerator` / `specialAttackController` など）を自動除去してから保存する。手動でのシーン再保存を前提にしない。
- メニューは冪等にし、再実行してもコンポーネントが二重追加されず、差分が出ないことを確認する。

## 挙動維持の確認ポイント

### オフライン（AI練習モード）

- ローカルプレイヤーの左右移動、造波、必殺技使用、`W` / `S` とマウスホイールによるスロット選択が従来どおり動く。
- 1回の入力で造波・必殺技・スロット選択が二重発火しない。
- スロット選択のキーリリース（値0）でスロットが動かない。
- 硬直中は移動・造波・必殺技が拒否され、スロット選択は従来どおり可能である。
- 硬直解除フレーム、クールダウン完了フレームで受理可否が従来と変わらない。
- Enemy AI が移動、状況に応じた造波、雷砲の照準固定と発射を行う。
- 雷砲の命中・硬直、クールタイム、得点、側面波が従来どおり動作する。
- Console に例外・警告が増えない。

### 入力ライフサイクル・ネットワーク対戦（2クライアント）

- ホスト／ゲストとも、自分のキャラクターだけを操作でき、相手キャラクターの入力を動かせない。
- ホストがプレイ中にゲストが後から参加しても、ホストのローカル入力が止まらない。
- スポーン直後・待機中にリモートキャラクターが `SharedInputActionLease` を取得せず、入力キューも溜まらない。
- ゲスト退出・再参加、オフライン→ネットワーク→オフラインの遷移後も、Player 入力と Enemy AI が復帰する。
- Far 側（ゲスト）の左右入力反転が維持される。
- 待機中・カウントダウン中・結果表示中は入力を一度も受理せず、その間の造波・必殺技押下が試合開始後に発火しない。
  - W/S 押しっぱなしのスロット選択は既存の `initialStateCheck` 挙動として許容する。
- ゲストの造波・必殺技がホストの流体へ適用される（`NETDIAG command=wave applied`、`command=special-attack applied`）。
- 雷命中時の硬直同期、クールダウン同期、試合進行（先取5点、再戦）、切断後の待機復帰が維持される。
- `NetworkBattleAutoStartRunner` の自動移動・自動操作が `AutoBattleInputSource` 経由で動作し、`Playing` 中に既存の検証ログが得られる。`-netautomove` / `-netautoact` / `-netmatchtest` のログ件数は新仕様で再ベースライン化する。
- `NETDIAG character ... inputEnabled=... inputActive=... inputSource=...` でゲート・差し替え・復帰を確認できる。
- 実入力（キーボード・マウス）による操作は手動 QA で確認する。

### セットアップ・プレハブ

- `Configure Network Battle` と `Configure Enemy AI` をそれぞれ2回実行しても、コンポーネントの重複・例外・不要な差分が発生しない。
- メニュー実行後のシーン YAML に、削除済みフィールドの stale override が残らない。
- `EnemyCube.prefab` 単体を新しいシーンへ配置した場合、Executor / Driver の内部参照が有効で、シーン参照を設定すれば AI が動作する。
- オフライン `PlayerCube` シーンインスタンスの `inputEnabledAtStart = true` オーバーライドと、`PlayerCube.prefab` の `false` が維持される。

## 採用しなかった案

### 入力コマンドを構造体で返す方式

`SampleCommand(deltaTime)` が `CharacterInputCommand` を返し、ドライバーが実行する方式も検討した。

- 入力の流れが純粋になりテストしやすい一方、Enemy AI は `TryGenerateWave()` と `TryUseSelectedSpecialAttack()` の成否を即座に受け取ってタイマーと照準状態を更新しており、結果をソースへ返す仕組みが別途必要になる。
- M5 の目的は挙動を変えないことなので、戻り値の即時フィードバックをそのまま使える「ソースがターゲットへ依頼する」方式を採用する。
- 再生・記録・遠隔入力が必要になった場合は、`ICharacterInputSource` の実装としてコマンドを記録・再生するデコレーターを追加できる。

### 入力ソースをドライバーへ直接持たせず、ソース自身に `Update` を持たせる方式

`PlayerController.Update` / `EnemyController.Update` が各自で操作する現状に近いが、入力の有効・無効、移動停止、入力イベントの購読解除、更新順が分散するため、`CharacterInputDriver` に集約する。

### Input Action をキャラクターごとに Clone する方式

各 `PlayerController` が Input Action アセットを複製して所有する案も検討した。

- `InputActionReference` から複製後のアクションへ名前・IDで再解決する追加処理が必要になり、既存アセットとの対応管理が複雑になる。
- 共有アクションの参照カウント方式なら既存の `InputActionReference` をそのまま利用でき、変更範囲が小さい。
- 将来 Input Action の割り当て自体をキャラクターごとに変える場合は、Clone 方式へ移行できる。

### EnemyController の機能を PlayerController に統合する方式

入力を1コンポーネントへまとめる案だが、AIの参照・調整パラメータとネットワーク特有の入力制御が混在する。既存の調整単位を維持するため、入力ソースは別コンポーネントのままにする。

## 対象外

- ネットワーク越しの AI 対戦、ホスト1人での AI 練習モード（現状どおりオフラインのみ）。
- 入力予測・ロールバック。
- 側面波の同期（M3の未実装項目として据え置き）。
- リレー対応（M6）。

## 実装手順

1. `ICharacterCommandTarget`、`ICharacterInputSource`、`CharacterCommandExecutor`、`CharacterInputDriver`、`SharedInputActionLease` を追加する。
2. `PlayerController` を入力ソースへ変更する（既存の `OnEnable` / `OnDisable` / `Update` を削除、順序付きキュー、値保持、0無視、共有アクションの参照カウント）。
3. `EnemyController` を `ICharacterInputSource` へ変更し、`ApplyInput` へ意思決定を移す。
4. `NetworkBattleCharacter` をドライバー経由へ更新し、`matchInputEnabled` 初期値を false にして、`SpecialAttackController.enabled` の扱いを維持する。
5. `AutoBattleInputSource` を追加し、`NetworkBattleAutoStartRunner` を状態管理つきのソース差し替えへ変更する。
6. `PlayerCube.prefab`、`EnemyCube.prefab`、シーンを更新し、`Configure Network Battle` / `Configure Enemy AI` を新構成へ対応させる（プレハブアセット編集、初期値オーバーライド、stale override除去、冪等性を含む）。
7. 未使用の `WaveGenerationInput` を `.meta` ごと削除する。
8. オフライン、ネットワーク2クライアント、ライフサイクル復帰、セットアップ冪等性を回帰確認し、結果を `20-Network-Multiplayer.md` に記録する。
