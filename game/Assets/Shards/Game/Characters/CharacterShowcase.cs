using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 把一个可选角色摆在场景里:实例化 <see cref="CharacterModel"/>、摆成待机姿势,可选自转。
    /// 菜单里的角色选择与截图场景点用它在任意位置摆出角色;角色名字走 <see cref="NameKey"/> 这个本地化键。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterShowcase : MonoBehaviour
    {
        [SerializeField] private string _characterId = PlayableCharacters.DefaultId;
        [SerializeField] private float _yawDegrees;
        [SerializeField] private float _spinDegreesPerSecond;

        private float _idleTime;

        /// <summary>摆出来的是哪个角色(按 <see cref="PlayableCharacters"/> 里的标识);换角色时重新摆。</summary>
        public string CharacterId
        {
            get => _characterId;
            set
            {
                _characterId = value;
                if (isActiveAndEnabled)
                {
                    Rebuild();
                }
            }
        }

        /// <summary>绕竖直轴自转的速度(度/秒);0 表示不转。</summary>
        public float SpinDegreesPerSecond
        {
            get => _spinDegreesPerSecond;
            set => _spinDegreesPerSecond = value;
        }

        /// <summary>摆好的角色模型;连默认角色的绑定数据都缺失时为空。</summary>
        public CharacterModel Model { get; private set; }

        /// <summary>角色名字的本地化键:界面用它到文本表里取名字。</summary>
        public string NameKey => PlayableCharacters.Find(_characterId)?.NameKey;

        private void OnEnable() => Rebuild();

        private void OnDisable() => Clear();

        /// <summary>按当前的 <see cref="CharacterId"/> 重新摆出角色。</summary>
        public void Rebuild()
        {
            Clear();
            transform.localRotation = Quaternion.Euler(0f, _yawDegrees, 0f);
            var rig = PlayableCharacters.Load(_characterId);
            if (rig == null)
            {
                Debug.LogError($"[Shards] 展示角色 {_characterId}:没有可用的绑定数据。");
                return;
            }

            Model = CharacterModel.Create(rig, transform, "Showcase Model");
            Pose(0f);
        }

        private void LateUpdate()
        {
            if (Model == null)
            {
                return;
            }

            if (!Mathf.Approximately(_spinDegreesPerSecond, 0f))
            {
                transform.Rotate(Vector3.up, _spinDegreesPerSecond * Time.deltaTime, Space.Self);
            }

            Pose(Time.deltaTime);
        }

        /// <summary>把移动层摆成待机:只给待机动作权重,时间随游戏时间往前走(循环的剪辑自动回绕)。</summary>
        private void Pose(float deltaTime)
        {
            _idleTime += deltaTime;
            Model.Graph.SetLocomotionWeight(CharacterMotion.Idle, 1f);
            Model.Graph.SetTime(CharacterMotion.Idle, _idleTime);
            Model.Graph.Evaluate(deltaTime);
        }

        private void Clear()
        {
            if (Model == null)
            {
                return;
            }

            Destroy(Model.gameObject);
            Model = null;
        }
    }
}
