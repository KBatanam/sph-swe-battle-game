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
}
