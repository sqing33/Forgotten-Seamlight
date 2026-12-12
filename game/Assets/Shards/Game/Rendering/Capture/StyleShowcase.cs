using System.Collections.Generic;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Rendering.Capture
{
    /// <summary>
    /// 田园画风的验收场景(任务 10.3):照着参考图 <c>view-3q-topdown__style-ghibli-cel.jpg</c> 摆的一片草地:
    /// 赛璐璐着色的测试角色、几何体拼的替身敌人、水彩着色的树、石头、残垣和远山,
    /// 以及用可读性着色器画的预警、敌我投射物、刀光和拾取物。
    /// 所有材质都通过世界风格档案的材质槽取得;这里的敌人只是替身,正式的敌人外观由任务 9.5–9.8 实现。
    /// 同一个种子摆出的场景完全相同。
    /// </summary>
    public sealed class StyleShowcase
    {
        public const string CharacterResource = "Characters/cloak_woman";

        private readonly RenderingServices _rendering;
        private readonly WorldStyleService _style;
        private readonly ReadabilityKit _readability;
        private readonly OwnedObjects _owned;
        private readonly Mesh _fuzzMesh;
        private readonly Mesh _bladeMesh;
        private readonly Mesh _diamondMesh;
        private Layout _layout;

        private StyleShowcase(RenderingServices rendering, Transform root, int seed)
        {
            _rendering = rendering;
            _style = rendering.Style;
            _readability = rendering.Readability;
            Root = root;
            _owned = root.gameObject.AddComponent<OwnedObjects>();
            _fuzzMesh = _owned.Own(ShowcaseMeshes.CreateFuzzBall(seed));
            _bladeMesh = _owned.Own(ShowcaseMeshes.CreateGrassTuft(seed));
            _diamondMesh = _owned.Own(ShowcaseMeshes.CreateDiamond());
        }

        public Transform Root { get; }

        /// <summary>测试角色;模型加载失败时是几何体替身。</summary>
        public Transform Character { get; private set; }

        /// <summary>角色朝向(单位向量,水平)。</summary>
        public Vector3 CharacterForward { get; private set; }

        /// <summary>替身敌人的身体渲染器(绑定在 EnemyBody 槽上),测试换肤时用。</summary>
        public List<Renderer> EnemyBodies { get; } = new List<Renderer>();

        /// <summary>导入的角色模型是否加载成功。</summary>
        public bool CharacterModelLoaded { get; private set; }

        public static StyleShowcase Build(RenderingServices rendering, int seed)
        {
            var root = new GameObject("Style Showcase").transform;
            var showcase = new StyleShowcase(rendering, root, seed);
            showcase._style.SetProfile(showcase._style.Active);
            showcase._layout = new Layout(seed);
            showcase.BuildScenery();
            showcase.BuildCharacter();
            showcase.BuildEnemies();
            showcase.BuildReadability();
            return showcase;
        }

        // ---- 场景 ----

        private void BuildScenery()
        {
            var scenery = Group("Scenery");

            Primitive(PrimitiveType.Cube, "Ground", scenery, new Vector3(0f, -0.5f, 40f), new Vector3(400f, 1f, 400f), Quaternion.identity, StyleSlot.Ground);

            // 左后方的大树:树干在画面左缘,树冠伸进画面左上角。
            Tree(scenery, new Vector3(-8.4f, 0f, 5.2f), 1.55f, 0);
            Tree(scenery, new Vector3(11.5f, 0f, 21f), 0.9f, 1);
            Tree(scenery, new Vector3(-17f, 0f, 27f), 1f, 2);
            Tree(scenery, new Vector3(21f, 0f, 36f), 1.1f, 3);
            Tree(scenery, new Vector3(3.5f, 0f, 46f), 0.95f, 4);
            Tree(scenery, new Vector3(-9f, 0f, 58f), 1.2f, 5);
            Tree(scenery, new Vector3(34f, 0f, 62f), 1.3f, 6);
            Tree(scenery, new Vector3(-34f, 0f, 50f), 1.2f, 7);
            Tree(scenery, new Vector3(-27f, 0f, 12f), 1.15f, 8);
            Tree(scenery, new Vector3(-22f, 0f, -8f), 1f, 9);
            Tree(scenery, new Vector3(16f, 0f, 78f), 1.4f, 10);
            Tree(scenery, new Vector3(-48f, 0f, 84f), 1.5f, 11);
            Tree(scenery, new Vector3(52f, 0f, 92f), 1.5f, 12);

            // 残垣拱门。
            var arch = Group("Ruin Arch", scenery);
            arch.localPosition = new Vector3(-4.2f, 0f, 13.5f);
            arch.localRotation = Quaternion.Euler(0f, 14f, 0f);
            Primitive(PrimitiveType.Cube, "Pillar L", arch, new Vector3(-1.5f, 1.6f, 0f), new Vector3(0.9f, 3.2f, 0.9f), Quaternion.Euler(0f, 0f, 1.5f), StyleSlot.Wall);
            Primitive(PrimitiveType.Cube, "Pillar R", arch, new Vector3(1.5f, 1.45f, 0f), new Vector3(0.9f, 2.9f, 0.9f), Quaternion.Euler(0f, 4f, -2f), StyleSlot.Wall);
            Primitive(PrimitiveType.Cube, "Lintel", arch, new Vector3(-0.1f, 3.35f, 0f), new Vector3(4.1f, 0.7f, 1f), Quaternion.Euler(0f, 0f, -3f), StyleSlot.Wall);
            Primitive(PrimitiveType.Cube, "Capstone", arch, new Vector3(-0.9f, 3.95f, 0f), new Vector3(1.3f, 0.5f, 0.9f), Quaternion.Euler(0f, 8f, 2f), StyleSlot.Wall);
            Primitive(PrimitiveType.Cube, "Fallen Block A", arch, new Vector3(3.2f, 0.3f, -1.2f), new Vector3(1.1f, 0.6f, 0.8f), Quaternion.Euler(4f, 35f, 0f), StyleSlot.Wall);
            Primitive(PrimitiveType.Cube, "Fallen Block B", arch, new Vector3(-3.4f, 0.25f, -0.8f), new Vector3(0.8f, 0.5f, 0.7f), Quaternion.Euler(0f, -20f, 6f), StyleSlot.Wall);

            // 近处左下角的矮石墙。
            var wall = Group("Stone Wall", scenery);
            wall.localPosition = new Vector3(-5.4f, 0f, -1.5f);
            wall.localRotation = Quaternion.Euler(0f, 38f, 0f);
            var wallHeights = new[] { 1.15f, 0.95f, 1.05f, 0.7f, 0.5f, 0.32f };
            for (var i = 0; i < wallHeights.Length; i++)
            {
                var height = wallHeights[i];
                Primitive(PrimitiveType.Cube, $"Block {i}", wall,
                    new Vector3(i * 0.86f, height * 0.5f, _layout.Range(-0.06f, 0.06f)),
                    new Vector3(0.84f, height, 0.62f + _layout.Range(-0.05f, 0.08f)),
                    Quaternion.Euler(0f, _layout.Range(-5f, 5f), _layout.Range(-2f, 2f)), StyleSlot.Wall);
            }

            // 石头。
            Rock(scenery, new Vector3(6.4f, 0f, 3.4f), new Vector3(2.2f, 1.4f, 1.8f), 20f);
            Rock(scenery, new Vector3(7.6f, 0f, 1.9f), new Vector3(1.1f, 0.75f, 1f), -30f);
            Rock(scenery, new Vector3(4.9f, 0f, -2.7f), new Vector3(1.5f, 0.8f, 1.2f), 65f);
            Rock(scenery, new Vector3(-2.6f, 0f, 8.4f), new Vector3(1.0f, 0.55f, 0.8f), 10f);
            Rock(scenery, new Vector3(12f, 0f, 9f), new Vector3(1.8f, 1.2f, 1.5f), 100f);
            Rock(scenery, new Vector3(-12.5f, 0f, 2.5f), new Vector3(1.5f, 0.9f, 1.3f), 45f);

            // 灌木。
            Bush(scenery, new Vector3(4.6f, 0f, 10.5f), 1.1f);
            Bush(scenery, new Vector3(-11f, 0f, 11f), 1.4f);
            Bush(scenery, new Vector3(14f, 0f, 14f), 1.3f);
            Bush(scenery, new Vector3(9.5f, 0f, -5.5f), 0.9f);
            Bush(scenery, new Vector3(-1.5f, 0f, 19f), 1.5f);
            Bush(scenery, new Vector3(8f, 0f, 30f), 1.8f);

            // 草丛:近处密,远处疏。
            var grass = Group("Grass", scenery);
            for (var i = 0; i < 220; i++)
            {
                var angle = _layout.Range(0f, Mathf.PI * 2f);
                var radius = Mathf.Lerp(1.4f, 24f, Mathf.Pow(_layout.Next(), 0.75f));
                var position = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius + 3f);
                var size = _layout.Range(0.26f, 0.5f);
                var tuft = new GameObject($"Tuft {i}");
                tuft.transform.SetParent(grass, false);
                tuft.transform.localPosition = position;
                tuft.transform.localRotation = Quaternion.Euler(0f, _layout.Range(0f, 360f), 0f);
                tuft.transform.localScale = new Vector3(size, size * _layout.Range(0.8f, 1.3f), size);
                tuft.AddComponent<MeshFilter>().sharedMesh = _bladeMesh;
                var renderer = tuft.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _style.Bind(renderer, StyleSlot.Grass);
            }

            // 远山(四周一圈)与山上的村子。
            var distant = Group("Distant", scenery);
            Hill(distant, new Vector3(-110f, -30f, 250f), new Vector3(260f, 110f, 150f));
            Hill(distant, new Vector3(60f, -38f, 300f), new Vector3(340f, 150f, 170f));
            Hill(distant, new Vector3(210f, -26f, 240f), new Vector3(220f, 96f, 140f));
            Hill(distant, new Vector3(-250f, -30f, 210f), new Vector3(240f, 120f, 150f));
            Hill(distant, new Vector3(20f, -22f, 150f), new Vector3(190f, 52f, 90f));
            Hill(distant, new Vector3(-70f, -16f, 120f), new Vector3(120f, 36f, 70f));
            Hill(distant, new Vector3(-300f, -34f, 70f), new Vector3(170f, 130f, 280f));
            Hill(distant, new Vector3(-260f, -30f, -110f), new Vector3(150f, 104f, 240f));
            Hill(distant, new Vector3(-170f, -18f, 20f), new Vector3(90f, 48f, 170f));
            Hill(distant, new Vector3(300f, -34f, 40f), new Vector3(170f, 120f, 280f));
            Hill(distant, new Vector3(250f, -28f, -140f), new Vector3(150f, 96f, 220f));
            Hill(distant, new Vector3(0f, -36f, -300f), new Vector3(380f, 120f, 160f));

            var village = Group("Village", distant);
            village.localPosition = new Vector3(14f, 2.6f, 112f);
            var houses = new[]
            {
                new Vector4(0f, 0f, 3.2f, 2.6f), new Vector4(4.4f, -0.3f, 2.6f, 2.2f), new Vector4(-4.2f, -0.2f, 2.8f, 2.4f),
                new Vector4(8.6f, -0.6f, 2.4f, 2f), new Vector4(2f, 0.2f, 1.6f, 5.2f),
            };
            for (var i = 0; i < houses.Length; i++)
            {
                var house = houses[i];
                var origin = new Vector3(house.x, house.y, i * 1.3f);
                Primitive(PrimitiveType.Cube, $"House {i}", village, origin + new Vector3(0f, house.w * 0.5f, 0f), new Vector3(house.z, house.w, house.z * 0.9f), Quaternion.identity, StyleSlot.Wall);
                Primitive(PrimitiveType.Cube, $"Roof {i}", village, origin + new Vector3(0f, house.w + 0.35f, 0f), new Vector3(house.z * 0.86f, house.z * 0.86f, house.z * 1.02f), Quaternion.Euler(0f, 0f, 45f), StyleSlot.Cloth);
            }
        }

        private void Tree(Transform parent, Vector3 position, float size, int index)
        {
            var tree = Group($"Tree {index}", parent);
            tree.localPosition = position;
            tree.localRotation = Quaternion.Euler(0f, _layout.Range(0f, 360f), 0f);
            tree.localScale = Vector3.one * size;

            Primitive(PrimitiveType.Cylinder, "Trunk", tree, new Vector3(0f, 2.1f, 0f), new Vector3(0.95f, 2.1f, 0.95f), Quaternion.Euler(0f, 0f, _layout.Range(-4f, 4f)), StyleSlot.Wood);
            Primitive(PrimitiveType.Cylinder, "Root Flare", tree, new Vector3(0f, 0.2f, 0f), new Vector3(1.18f, 0.3f, 1.18f), Quaternion.identity, StyleSlot.Wood);
            Primitive(PrimitiveType.Cylinder, "Branch", tree, new Vector3(1.2f, 4.2f, 0.2f), new Vector3(0.4f, 1.3f, 0.4f), Quaternion.Euler(0f, 0f, -52f), StyleSlot.Wood);

            var crown = new[]
            {
                new Vector4(0f, 6.2f, 0f, 4.6f), new Vector4(2.4f, 5.4f, 0.6f, 3.4f), new Vector4(-2.3f, 5.6f, -0.4f, 3.5f),
                new Vector4(0.4f, 5.3f, 2.3f, 3.2f), new Vector4(-0.3f, 5.5f, -2.3f, 3.3f), new Vector4(0.8f, 7.6f, -0.3f, 3f),
                new Vector4(-1.4f, 7.2f, 1f, 2.7f),
            };
            for (var i = 0; i < crown.Length; i++)
            {
                var blob = crown[i];
                Primitive(PrimitiveType.Sphere, $"Crown {i}", tree, new Vector3(blob.x, blob.y, blob.z),
                    new Vector3(blob.w, blob.w * _layout.Range(0.72f, 0.86f), blob.w), Quaternion.identity, StyleSlot.Foliage);
            }
        }

        private void Rock(Transform parent, Vector3 position, Vector3 size, float yaw)
        {
            var rock = Primitive(PrimitiveType.Sphere, "Rock", parent, position + new Vector3(0f, size.y * 0.28f, 0f), size, Quaternion.Euler(_layout.Range(-8f, 8f), yaw, _layout.Range(-8f, 8f)), StyleSlot.Rock);
            Primitive(PrimitiveType.Sphere, "Rock Chip", rock.transform.parent, position + new Vector3(size.x * 0.42f, size.y * 0.12f, -size.z * 0.3f), size * 0.5f, Quaternion.Euler(0f, yaw + 40f, 12f), StyleSlot.Rock);
        }

        private void Bush(Transform parent, Vector3 position, float size)
        {
            var bush = Group("Bush", parent);
            bush.localPosition = position;
            bush.localScale = Vector3.one * size;
            Primitive(PrimitiveType.Sphere, "Lobe A", bush, new Vector3(0f, 0.5f, 0f), new Vector3(1.6f, 1.1f, 1.5f), Quaternion.identity, StyleSlot.Foliage);
            Primitive(PrimitiveType.Sphere, "Lobe B", bush, new Vector3(0.8f, 0.4f, 0.2f), new Vector3(1.1f, 0.85f, 1.1f), Quaternion.identity, StyleSlot.Foliage);
            Primitive(PrimitiveType.Sphere, "Lobe C", bush, new Vector3(-0.7f, 0.35f, -0.2f), new Vector3(1f, 0.8f, 1f), Quaternion.identity, StyleSlot.Foliage);
        }

        private void Hill(Transform parent, Vector3 position, Vector3 size)
        {
            var hill = Primitive(PrimitiveType.Sphere, "Hill", parent, position, size, Quaternion.identity, StyleSlot.Distant);
            hill.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---- 角色 ----

        private void BuildCharacter()
        {
            CharacterForward = new Vector3(-0.94f, 0f, 0.34f).normalized;
            var prefab = Resources.Load<GameObject>(CharacterResource);
            GameObject character;
            if (prefab != null)
            {
                character = Object.Instantiate(prefab, Root);
                character.name = "Character (cloak_woman)";
                CharacterModelLoaded = true;
            }
            else
            {
                Debug.LogWarning($"[Shards][Style] 找不到角色模型 Resources/{CharacterResource},用几何体替身。");
                character = new GameObject("Character (stand-in)");
                character.transform.SetParent(Root, false);
                Primitive(PrimitiveType.Capsule, "Body", character.transform, new Vector3(0f, 0.85f, 0f), new Vector3(0.55f, 0.85f, 0.45f), Quaternion.identity, StyleSlot.CharacterBody);
                Primitive(PrimitiveType.Sphere, "Head", character.transform, new Vector3(0f, 1.55f, 0f), Vector3.one * 0.36f, Quaternion.identity, StyleSlot.CharacterBody);
            }

            character.transform.localPosition = Vector3.zero;
            character.transform.localRotation = Quaternion.LookRotation(CharacterForward, Vector3.up) * ShowcaseMeshes.CharacterModelFacing;
            _style.BindHierarchy(character, StyleSlot.CharacterBody);
            Character = character.transform;
        }

        // ---- 替身敌人 ----

        private void BuildEnemies()
        {
            var enemies = Group("Enemies");

            // 绒球(追击者的替身):参考图里的深色毛团,都看向玩家。
            FuzzBall(enemies, "Fuzz A", new Vector3(-3.5f, 0f, 1.25f), 0.45f, false);
            FuzzBall(enemies, "Fuzz B", new Vector3(-1.7f, 0f, 4.6f), 0.42f, false);
            FuzzBall(enemies, "Fuzz C", new Vector3(2.7f, 0f, 3.9f), 0.44f, false);
            FuzzBall(enemies, "Fuzz D", new Vector3(-2.6f, 0f, -2.1f), 0.46f, false);
            FuzzBall(enemies, "Fuzz E", new Vector3(3.6f, 0f, -1.5f), 0.43f, false);
            FuzzBall(enemies, "Fuzz F", new Vector3(4.6f, 0f, 1.2f), 0.4f, false);

            // 精英:放大,加固定标记。
            FuzzBall(enemies, "Fuzz Elite", new Vector3(5.6f, 0f, 6.2f), 0.72f, true);

            // 射手的替身:高瘦的轮廓。
            var shooter = Group("Shooter", enemies);
            shooter.localPosition = new Vector3(-6.4f, 0f, 3.4f);
            shooter.localRotation = Quaternion.LookRotation(new Vector3(6.4f, 0f, -3.4f).normalized);
            EnemyBodies.Add(Primitive(PrimitiveType.Capsule, "Body", shooter, new Vector3(0f, 0.75f, 0f), new Vector3(0.52f, 0.75f, 0.52f), Quaternion.identity, StyleSlot.EnemyBody));
            EnemyBodies.Add(Primitive(PrimitiveType.Cube, "Hat", shooter, new Vector3(0f, 1.5f, 0f), new Vector3(0.8f, 0.14f, 0.8f), Quaternion.Euler(0f, 45f, 0f), StyleSlot.EnemyBody));
            EnemyBodies.Add(Primitive(PrimitiveType.Cylinder, "Barrel", shooter, new Vector3(0f, 0.88f, 0.42f), new Vector3(0.17f, 0.36f, 0.17f), Quaternion.Euler(90f, 0f, 0f), StyleSlot.EnemyBody));
            Eyes(shooter, new Vector3(0f, 1.2f, 0.2f), 0.11f, 0.11f);

            // 冲锋者的替身:宽扁带角,用立方体拼(硬边网格的描边靠平滑法线)。
            var charger = Group("Charger", enemies);
            charger.localPosition = new Vector3(7.2f, 0f, -0.9f);
            charger.localRotation = Quaternion.LookRotation(new Vector3(-7.2f, 0f, 0.9f).normalized);
            EnemyBodies.Add(Primitive(PrimitiveType.Cube, "Body", charger, new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.75f, 1.2f), Quaternion.identity, StyleSlot.EnemyBody));
            EnemyBodies.Add(Primitive(PrimitiveType.Cube, "Horn L", charger, new Vector3(-0.34f, 0.84f, 0.58f), new Vector3(0.13f, 0.13f, 0.5f), Quaternion.Euler(-28f, -14f, 0f), StyleSlot.EnemyBody));
            EnemyBodies.Add(Primitive(PrimitiveType.Cube, "Horn R", charger, new Vector3(0.34f, 0.84f, 0.58f), new Vector3(0.13f, 0.13f, 0.5f), Quaternion.Euler(-28f, 14f, 0f), StyleSlot.EnemyBody));
            Eyes(charger, new Vector3(0f, 0.58f, 0.6f), 0.2f, 0.12f);
        }

        private void FuzzBall(Transform parent, string name, Vector3 position, float radius, bool elite)
        {
            var enemy = Group(name, parent);
            enemy.localPosition = position;
            // 看向玩家(原点)。
            enemy.localRotation = Quaternion.LookRotation(new Vector3(-position.x, 0f, -position.z).normalized, Vector3.up);

            var body = new GameObject("Body");
            body.transform.SetParent(enemy, false);
            body.transform.localPosition = new Vector3(0f, radius * 1.05f, 0f);
            body.transform.localScale = Vector3.one * radius;
            body.AddComponent<MeshFilter>().sharedMesh = _fuzzMesh;
            var renderer = body.AddComponent<MeshRenderer>();
            _style.Bind(renderer, StyleSlot.EnemyBody);
            EnemyBodies.Add(renderer);

            // 眼睛要露在毛尖外面,略朝上,斜俯视下也看得见。
            Eyes(enemy, new Vector3(0f, radius * 1.42f, radius * 0.98f), radius * 0.36f, radius * 0.3f);

            if (elite)
            {
                // 固定标记:头顶一圈菱形尖刺,俯视下也看得见(规格"俯视下区分敌人种类")。
                var crown = Group("Elite Marker", enemy);
                crown.localPosition = new Vector3(0f, radius * 1.95f, 0f);
                for (var i = 0; i < 5; i++)
                {
                    var angle = i * 72f;
                    var spike = new GameObject($"Spike {i}");
                    spike.transform.SetParent(crown, false);
                    spike.transform.localRotation = Quaternion.Euler(0f, angle, 0f) * Quaternion.Euler(0f, 0f, -38f);
                    spike.transform.localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(radius * 0.55f, 0f, 0f);
                    spike.transform.localScale = new Vector3(radius * 0.36f, radius * 0.8f, radius * 0.36f);
                    spike.AddComponent<MeshFilter>().sharedMesh = _diamondMesh;
                    _style.Bind(spike.AddComponent<MeshRenderer>(), StyleSlot.EliteMarker);
                }
            }
        }

        private void Eyes(Transform parent, Vector3 center, float halfSpacing, float size)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                var eye = Primitive(PrimitiveType.Sphere, side < 0 ? "Eye L" : "Eye R", parent,
                    center + new Vector3(side * halfSpacing, 0f, 0f), new Vector3(size * 0.8f, size * 1.15f, size * 0.55f),
                    Quaternion.Euler(-24f, 0f, side * -8f), StyleSlot.EnemyAccent);
                eye.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // ---- 可读性元素 ----

        private void BuildReadability()
        {
            var marks = Group("Readability");
            var lift = new Vector3(0f, ReadabilityKit.GroundLift, 0f);

            // 右前方绒球脚下的圆形预警(红),推进到一半多。
            var circle = _readability.CreateGroundMark("Danger Circle", ReadabilityRole.HostileDanger, marks);
            circle.transform.localPosition = new Vector3(3.6f, 0f, -1.5f) + lift;
            circle.SetCircle(1.25f);
            circle.Progress = 0.55f;

            // 冲锋者面前的扇形预警(橙)。
            var sector = _readability.CreateGroundMark("Warning Sector", ReadabilityRole.HostileWarning, marks);
            sector.transform.localPosition = new Vector3(6.7f, 0f, -0.84f) + lift;
            sector.transform.localRotation = Quaternion.LookRotation(new Vector3(-7.2f, 0f, 0.9f).normalized);
            sector.SetSector(2.4f, 30f);
            sector.Progress = 0.3f;

            // 射手朝玩家的直线预警(红)。
            var line = _readability.CreateGroundMark("Danger Line", ReadabilityRole.HostileDanger, marks);
            var lineFrom = new Vector3(-5.9f, 0f, 3.15f);
            var lineTo = new Vector3(-1.1f, 0f, 0.6f);
            line.transform.localPosition = (lineFrom + lineTo) * 0.5f + lift;
            line.transform.localRotation = Quaternion.LookRotation(lineTo - lineFrom);
            line.SetLine(0.42f, (lineTo - lineFrom).magnitude);
            line.Progress = 0.7f;

            // 敌方投射物:从后方的绒球飞向玩家。
            Projectiles(marks, "Hostile Shot", ReadabilityRole.HostileProjectile, new Vector3(2.5f, 0.8f, 3.6f), new Vector3(0.5f, 1.15f, 0.7f), 3, 0.17f);
            Projectiles(marks, "Hostile Shot Far", ReadabilityRole.HostileProjectile, new Vector3(-1.6f, 0.8f, 4.2f), new Vector3(-0.6f, 1.1f, 1.8f), 2, 0.17f);

            // 己方投射物:从玩家飞向左前方的绒球。
            var muzzle = new Vector3(0f, 1.2f, 0f) + CharacterForward * 0.75f;
            Projectiles(marks, "Friendly Shot", ReadabilityRole.FriendlyProjectile, muzzle, new Vector3(-3.1f, 0.62f, 1.1f), 3, 0.13f);

            // 刀光:玩家身前偏右的一道斩击弧。
            var slash = new GameObject("Slash Trail");
            slash.transform.SetParent(marks, false);
            slash.transform.localPosition = new Vector3(0.1f, 1.0f, 0f);
            slash.transform.localRotation = Quaternion.LookRotation(new Vector3(0.75f, 0f, -0.66f).normalized, Vector3.up) * Quaternion.Euler(-10f, 0f, -12f);
            slash.AddComponent<MeshFilter>().sharedMesh = _owned.Own(ReadabilityMeshes.CreateArcRibbon(0.95f, 1.55f, -70f, 75f, 40));
            _readability.ApplyTrail(slash.AddComponent<MeshRenderer>(), ReadabilityRole.FriendlyAttack);

            // 拾取物:发光体加地上的光圈。
            var pickupPosition = new Vector3(0.9f, 0f, 2.4f);
            var pickup = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(pickup.GetComponent<Collider>());
            pickup.name = "Pickup";
            pickup.transform.SetParent(marks, false);
            pickup.transform.localPosition = pickupPosition + new Vector3(0f, 0.5f, 0f);
            pickup.transform.localScale = new Vector3(0.28f, 0.36f, 0.28f);
            _readability.ApplySolid(pickup.GetComponent<Renderer>(), ReadabilityRole.Pickup);

            var ring = _readability.CreateGroundMark("Pickup Ring", ReadabilityRole.Pickup, marks);
            ring.transform.localPosition = pickupPosition + lift;
            ring.SetHatch(0f);
            ring.SetCircle(0.45f);
        }

        private void Projectiles(Transform parent, string name, ReadabilityRole role, Vector3 from, Vector3 to, int count, float size)
        {
            var direction = (to - from).normalized;
            for (var i = 0; i < count; i++)
            {
                var t = (i + 0.6f) / (count + 0.4f);
                var shot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(shot.GetComponent<Collider>());
                shot.name = $"{name} {i}";
                shot.transform.SetParent(parent, false);
                shot.transform.localPosition = Vector3.Lerp(from, to, t);
                shot.transform.localRotation = Quaternion.LookRotation(direction);
                shot.transform.localScale = new Vector3(size, size, size * 1.9f);
                _readability.ApplySolid(shot.GetComponent<Renderer>(), role);
            }
        }

        // ---- 工具 ----

        private Transform Group(string name, Transform parent = null)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent != null ? parent : Root, false);
            return group;
        }

        private Renderer Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Quaternion rotation, StyleSlot slot)
        {
            var primitive = GameObject.CreatePrimitive(type);
            Object.Destroy(primitive.GetComponent<Collider>());
            primitive.name = name;
            primitive.transform.SetParent(parent, false);
            primitive.transform.localPosition = position;
            primitive.transform.localRotation = rotation;
            primitive.transform.localScale = scale;
            var renderer = primitive.GetComponent<Renderer>();
            _style.Bind(renderer, slot);
            return renderer;
        }

        /// <summary>只供摆放场景用的确定性序列(xorshift32)。游戏规则的随机数在规则核心里。</summary>
        private sealed class Layout
        {
            private uint _state;

            public Layout(int seed)
            {
                _state = unchecked(((uint)seed * 2654435761u) ^ 0x9E3779B9u);
                if (_state == 0u)
                {
                    _state = 0x6D2B79F5u;
                }
            }

            public float Next()
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
                return (_state & 0xFFFFFF) / (float)0x1000000;
            }

            public float Range(float min, float max) => Mathf.Lerp(min, max, Next());
        }
    }

    /// <summary>挂在场景根上:根被销毁时一并销毁为这个场景生成的网格。</summary>
    internal sealed class OwnedObjects : MonoBehaviour
    {
        private readonly List<Object> _objects = new List<Object>();

        public T Own<T>(T target) where T : Object
        {
            _objects.Add(target);
            return target;
        }

        private void OnDestroy()
        {
            foreach (var target in _objects)
            {
                RenderingObjects.Destroy(target);
            }

            _objects.Clear();
        }
    }
}
