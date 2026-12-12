using System.Collections;
using Shards.Core.Localization;
using Shards.Game.Presentation;
using Shards.Game.Screenshots;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Dev
{
    /// <summary>
    /// 主题校验画面:标题、稀有度色、带数值与关键词的说明、最小字号的正文、警示色与己方色、几个控件。
    /// 只给截图场景点 <c>ui-theme</c> 和测试用,不是游戏界面。
    /// </summary>
    public sealed class ThemeShowcaseScreen : UiScreen
    {
        public const string ItemDescriptionKey = "relic.ember_charm.desc";
        public const string SmallDescriptionKey = "relic.frost_heart.desc";

        public override string TreePath => "UI/Dev/ThemeShowcase";

        public Label ItemDescription { get; private set; }

        public Label SmallDescription { get; private set; }

        protected override void OnCreate()
        {
            ItemDescription = Require<Label>("item-desc");
            SmallDescription = Require<Label>("small-desc");
            Ui.Text.Set(ItemDescription, ItemDescriptionKey, new LocArgs { { "radius", 3f }, { "damage", 40 } });
            Ui.Text.Set(SmallDescription, SmallDescriptionKey, new LocArgs { { "damageBonus", 0.25f } });
            Ui.Text.Set(Require<Label>("sample-value"), "settings.value.percent", new LocArgs { { "value", 60 } });
        }
    }

    /// <summary>
    /// 截图场景点 <c>ui-theme</c>(任务 12.1 的验收):镜头画面之上叠着主题校验画面,
    /// 场景里的方块上方还有一个跟随世界坐标的标签,用来确认界面叠加与世界坐标投影都进了截图。
    /// </summary>
    public sealed class ThemeShowcaseScreenshotPoint : IScreenshotPoint
    {
        public string Id => "ui-theme";

        public string Description => "界面主题校验:中文正文、稀有度色、警示色、数值与关键词样式、跟随世界物体的标签。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => ScreenshotPoints.Register(new ThemeShowcaseScreenshotPoint());

        public IEnumerator Setup(ScreenshotContext context)
        {
            var ui = context.Bootstrap.Ui;
            var camera = context.Camera;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 2.2f, -7f), Quaternion.identity);
            camera.fieldOfView = 50f;

            var sun = new GameObject("Showcase Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Showcase Ground";
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            PrimitiveKit.Tint(ground.GetComponent<Renderer>(), new Color(0.42f, 0.55f, 0.36f));

            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "Showcase Marker";
            marker.transform.position = new Vector3(0f, 0.5f, 0f);
            PrimitiveKit.Tint(marker.GetComponent<Renderer>(), new Color(0.85f, 0.45f, 0.25f));

            ui.Show(new ThemeShowcaseScreen(), UiLayer.Hud);

            var anchor = ui.CreateWorldAnchor("showcase-anchor");
            var label = new Label();
            label.AddToClassList(UiTheme.TextClass);
            label.AddToClassList(UiTheme.PanelClass);
            label.style.whiteSpace = WhiteSpace.NoWrap;
            ui.Text.Set(label, "dev.themeShowcase.worldLabel");
            anchor.Add(label);

            // 等一帧让面板算出布局,再按世界坐标摆锚点。
            yield return null;
            ui.PlaceAtWorld(anchor, marker.transform.position + Vector3.up * 0.9f);
            yield return null;
        }
    }
}
