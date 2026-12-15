using Shards.Game.Enemies.Warnings;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    public static partial class EnemySilhouettes
    {
        internal sealed class InkBrush
        {
            private static readonly Color Ink = new Color(0.06f, 0.1f, 0.15f);
            private static readonly Color Paper = new Color(1f, 0.94f, 0.76f);
            private static readonly Color Seal = new Color(0.96f, 0.15f, 0.06f);
            private readonly MaterialPropertyBlock _tint = new MaterialPropertyBlock();
            private readonly Renderer _body;
            private readonly Transform _brush;
            private readonly GameObject _opening;
            private readonly GameObject _fan;
            private readonly Transform[] _prints;
            private readonly Vector3[] _tracks;
            private readonly ReadabilityKit _kit;
            private int _next;
            private Vector3 _last;

            internal InkBrush(EnemyActor enemy, Renderer body)
            {
                var root = enemy.transform;
                var scale = enemy.IsBoss ? 1.75f : 1f;
                _body = body;
                _body.enabled = enemy.IsBoss;
                _kit = root.GetComponentInParent<RenderingServices>().Readability;
                Tint(body, Ink);
                var robe = new GameObject("Ink robe").transform;
                robe.SetParent(root, false);
                robe.localScale = Vector3.one * scale;
                for (var side = -1; side <= 1; side += 2)
                {
                    var hem = Stroke(robe, "Hem", new Vector3(side * 0.34f, 0.8f, 0f), new Vector3(0.18f, 1.45f, 0.42f), Ink);
                    hem.localRotation = Quaternion.Euler(0f, 0f, side * 12f);
                    Stroke(hem, "Binding", new Vector3(0f, 0f, 0.5f), new Vector3(0.35f, 0.94f, 0.08f), Paper);
                }
                Stroke(robe, "Hood", Vector3.up * 1.51f, new Vector3(1.03f, 0.33f, 0.82f), Ink);
                Stroke(robe, "Seal", new Vector3(0f, 1.49f, 0.43f), new Vector3(0.19f, 0.19f, 0.05f), Seal)
                    .localRotation = Quaternion.Euler(0f, 0f, 45f);
                _brush = new GameObject("Brush").transform;
                _brush.SetParent(robe, false);
                _brush.localPosition = new Vector3(-0.56f, 1.05f, 0.28f);
                Stroke(_brush, "Shaft", Vector3.zero, new Vector3(0.1f, 1.35f, 0.1f), Ink);
                Stroke(_brush, "Ferrule", Vector3.up * 0.6f, new Vector3(0.18f, 0.22f, 0.18f), Paper);
                Stroke(_brush, "Tip", Vector3.up * 0.86f, new Vector3(0.14f, 0.34f, 0.14f), Seal);
                _opening = Stroke(robe, "Open seal", new Vector3(0f, 0.86f, 0.5f), new Vector3(0.44f, 0.44f, 0.05f), Paper).gameObject;
                _opening.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                _opening.SetActive(false);
                if (enemy.IsBoss)
                {
                    _fan = new GameObject("Second tide");
                    _fan.transform.SetParent(robe, false);
                    for (var i = -2; i <= 2; i++)
                    {
                        var tilt = Quaternion.Euler(0f, 0f, i * 32f);
                        Stroke(_fan.transform, "Crest", new Vector3(0f, 0.78f, -0.3f) + tilt * Vector3.up * 0.82f,
                            new Vector3(0.29f, 1.1f, 0.09f), i % 2 == 0 ? Ink : Seal).localRotation = tilt;
                    }
                    _fan.SetActive(false);
                }
                else
                {
                    _prints = new Transform[4];
                    _tracks = new Vector3[_prints.Length];
                    _last = enemy.Position;
                    for (var i = 0; i < _prints.Length; i++)
                    {
                        _prints[i] = Stroke(root, "Wet footprint", Vector3.zero, new Vector3(0.19f, 0.018f, 0.34f), Ink);
                        _prints[i].gameObject.SetActive(false);
                    }
                }
            }

            internal void Reveal() => _body.enabled = true;
            internal void RestoreInk() => Tint(_body, Ink);

            internal void Pose(EnemyActor enemy)
            {
                var open = enemy.State == EnemyState.Recovery;
                _opening.SetActive(open);
                var angle = enemy.State == EnemyState.Windup ? -20f : enemy.State == EnemyState.Attacking ? 112f : open ? 168f : 40f;
                _brush.localRotation = Quaternion.Euler(angle, 0f, 0f);
                if (_fan != null)
                {
                    _fan.SetActive(enemy.PhaseIndex > 0);
                    return;
                }

                // 足印随敌人回收，但已落下的印迹不随根节点移动。
                if ((enemy.Position - _last).sqrMagnitude >= 0.36f)
                {
                    _tracks[_next] = _last + enemy.transform.right * (_next % 2 == 0 ? 0.14f : -0.14f) + Vector3.up * 0.015f;
                    _prints[_next].gameObject.SetActive(true);
                    _next = (_next + 1) % _prints.Length;
                    _last = enemy.Position;
                }
                for (var i = 0; i < _prints.Length; i++)
                    if (_prints[i].gameObject.activeSelf) _prints[i].position = _tracks[i];
            }

            // 两侧实线沿坡贴地，和原生进度、箭纹、不可弹反标识共用预警的生命周期。
            internal void DrawEdges(EnemyWarning warning)
            {
                var mark = warning.Mark.transform;
                var steps = Mathf.Max(1, Mathf.CeilToInt(mark.localScale.z));
                for (var side = -1; side <= 1; side += 2)
                {
                    var edge = new GameObject("Stroke edge").AddComponent<LineRenderer>();
                    edge.transform.SetParent(mark, false);
                    edge.widthMultiplier = 0.085f;
                    edge.positionCount = steps + 1;
                    edge.generateLightingData = true;
                    _kit.ApplySolid(edge, ReadabilityRole.HostileWarning);
                    for (var i = 0; i <= steps; i++)
                    {
                        var point = mark.TransformPoint(new Vector3(side * 0.5f, 0f, (float)i / steps - 0.5f));
                        if (Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var hit, 4f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Combat.CombatActor.FromCollider(hit.collider) == null)
                            point.y = hit.point.y + ReadabilityKit.GroundLift;
                        edge.SetPosition(i, point);
                    }
                }
            }

            private Transform Stroke(Transform parent, string name, Vector3 center, Vector3 size, Color color)
            {
                var part = Styled(parent, PrimitiveType.Cube, name, center, size, StyleSlot.EnemyAccent);
                Tint(part.GetComponent<Renderer>(), color);
                return part.transform;
            }

            private void Tint(Renderer renderer, Color color)
            {
                _tint.SetColor("_BaseColor", color);
                renderer.SetPropertyBlock(_tint);
            }
        }
    }
}
