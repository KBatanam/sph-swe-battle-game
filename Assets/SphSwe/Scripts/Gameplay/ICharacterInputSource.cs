namespace SphSwe.Gameplay
{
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
