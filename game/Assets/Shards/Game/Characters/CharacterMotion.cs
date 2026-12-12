namespace Shards.Game.Characters
{
    /// <summary>
    /// 角色动画驱动认识的动作。它是驱动(读规则核心的事件与移动状态)和一套具体美术(每个动作用哪段剪辑)之间的词汇表:
    /// 换一套角色资源只需要给出这些动作各自对应的剪辑,驱动的代码不变。
    /// </summary>
    public enum CharacterMotion
    {
        None = 0,

        // 移动:由移动状态(速度、是否着地)选择,不来自事件。
        Idle = 1,
        RunForward = 2,
        RunBackward = 3,
        StrafeLeft = 4,
        StrafeRight = 5,
        JumpStart = 6,
        Airborne = 7,
        Land = 8,

        // 闪避:方向相对身体正面。
        DodgeForward = 10,
        DodgeBackward = 11,
        DodgeLeft = 12,
        DodgeRight = 13,

        // 受击与死亡。
        Flinch = 20,
        Stagger = 21,
        Death = 22,

        // 近战:连击的普通段按段号轮流用 1–3,终结段单独一段;突进斩是武器技能。
        MeleeSwing1 = 30,
        MeleeSwing2 = 31,
        MeleeSwing3 = 32,
        MeleeFinisher = 33,
        DashAttack = 34,

        // 格挡与弹反。
        GuardRaise = 40,
        GuardHold = 41,
        GuardHit = 42,
        Parry = 43,

        // 持枪。
        GunHold = 50,
        GunAim = 51,
        GunFire = 52,
        GunChargedShot = 53,

        // 换武。
        WeaponSwap = 60,
    }

    /// <summary>一个动作播放在哪一层。</summary>
    public enum CharacterMotionLayer
    {
        /// <summary>移动层:全身,始终在播。</summary>
        Locomotion = 0,

        /// <summary>上半身层:只盖住腰以上,腿继续跟着移动层走(边走边砍、边走边开枪)。</summary>
        UpperBody = 1,

        /// <summary>全身层:盖住整个身体(闪避、硬直、死亡、突进斩)。</summary>
        FullBody = 2,
    }

    /// <summary>手持武器的类别:决定手里拿哪个模型、待机时用哪种持握姿势。</summary>
    public enum HeldWeaponKind
    {
        Sword = 0,
        Gun = 1,
    }
}
