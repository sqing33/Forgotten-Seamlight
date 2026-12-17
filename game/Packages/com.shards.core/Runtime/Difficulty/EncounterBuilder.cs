using System;
using System.Collections.Generic;
using Shards.Core.Enemies;
using Shards.Core.Randomness;

namespace Shards.Core.Difficulty
{
    /// <summary>
    /// 预算式编组器(D14)。把房间预算"花"在敌人上:每种敌人、精英化、每个词缀各有成本;
    /// 先按数量、种类、精英和词缀花,花不掉的零头才折算成生命与伤害倍率,并受倍率上下限约束。
    /// <para>
    /// 花预算分两段:先用"基准预算与实际预算中较小的那个"编出一份配置,再把超出基准的部分继续花在这份配置上。
    /// 所以同一个房间(同一条随机流)在难度上调时得到的是"基准配置加上更多的敌人、精英或词缀",
    /// 而不是另一份无关的配置。
    /// </para>
    /// <para>
    /// 每一笔怎么花由随机流在当前买得起的选项里按权重决定:加一个(或一群)普通敌人、加一个带词缀的精英、
    /// 给已有的精英再加一个词缀。词缀不挤占数量:只有买完词缀之后还买得起至少一个敌人,或者已经买不起任何敌人时,
    /// 才会给精英追加词缀。
    /// </para>
    /// 相同的参数和相同状态的随机流总是得到相同的编组。
    /// </summary>
    public static class EncounterBuilder
    {
        private const float Epsilon = 1e-4f;

        /// <summary>为战斗、精英或高难房间编组。</summary>
        /// <param name="config">难度参数。</param>
        /// <param name="function">房间功能类型:战斗、精英或高难。</param>
        /// <param name="difficulty">这个房间的难度(基准预算与实际预算),见 <see cref="DifficultyCalculator.Evaluate"/>。</param>
        /// <param name="rng">这个房间的敌人编组子流。</param>
        /// <param name="enemyPool">这个房间允许出现的敌人,见 <see cref="EnemyPool.For"/>。</param>
        /// <param name="affixPool">允许使用的词缀。</param>
        public static EncounterPlan Build(DifficultyConfig config, RoomFunction function, RoomDifficulty difficulty, Rng rng, IReadOnlyList<EnemyDef> enemyPool, IReadOnlyList<AffixDef> affixPool)
        {
            if (difficulty == null)
            {
                throw new ArgumentNullException(nameof(difficulty));
            }

            if (difficulty.Position.IsBoss)
            {
                throw new ArgumentException("Boss 房间不编组,用 BuildBoss。", nameof(difficulty));
            }

            return Build(config, function, difficulty.BaseBudget, difficulty.Budget, rng, enemyPool, affixPool);
        }

        /// <summary>按给定的预算编组(基准预算视为与预算相同,一段花完)。</summary>
        public static EncounterPlan Build(DifficultyConfig config, RoomFunction function, float budget, Rng rng, IReadOnlyList<EnemyDef> enemyPool, IReadOnlyList<AffixDef> affixPool)
        {
            return Build(config, function, budget, budget, rng, enemyPool, affixPool);
        }

        /// <summary>按给定的基准预算与实际预算编组。</summary>
        public static EncounterPlan Build(DifficultyConfig config, RoomFunction function, float baseBudget, float budget, Rng rng, IReadOnlyList<EnemyDef> enemyPool, IReadOnlyList<AffixDef> affixPool)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (enemyPool == null)
            {
                throw new ArgumentNullException(nameof(enemyPool));
            }

            RoomEncounterConfig room = config.Encounter.For(function);
            if (room == null)
            {
                throw new ArgumentException("只有战斗、精英、高难房间需要编组;Boss 房间用 BuildBoss。", nameof(function));
            }

            if (!(budget > 0f) || float.IsInfinity(budget))
            {
                throw new ArgumentOutOfRangeException(nameof(budget), "预算必须大于 0。");
            }

            if (!(baseBudget > 0f) || float.IsInfinity(baseBudget))
            {
                throw new ArgumentOutOfRangeException(nameof(baseBudget), "基准预算必须大于 0。");
            }

            var builder = new Builder(config, room, rng, enemyPool, affixPool);
            float firstStage = Math.Min(budget, baseBudget);
            builder.Remaining = firstStage;
            builder.AddRequired();
            builder.Spend();
            builder.Remaining += budget - firstStage;
            builder.Spend();
            return builder.ToPlan(function, baseBudget, budget);
        }

        /// <summary>
        /// Boss 房间的"编组":只有 Boss 自己,动态难度只把难度倍率折算成生命与伤害倍率。
        /// Boss 的攻击方式和阶段数量来自它的定义,不受难度影响。
        /// </summary>
        /// <param name="config">难度参数。</param>
        /// <param name="boss">Boss 的定义。</param>
        /// <param name="difficultyMultiplier">Boss 房间的难度倍率,见 <see cref="DifficultyCalculator.Evaluate"/>。</param>
        public static EncounterPlan BuildBoss(DifficultyConfig config, EnemyDef boss, float difficultyMultiplier)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (boss == null)
            {
                throw new ArgumentNullException(nameof(boss));
            }

            if (!boss.IsBoss)
            {
                throw new ArgumentException("敌人 " + boss.Id + " 不是 Boss。", nameof(boss));
            }

            if (!(difficultyMultiplier > 0f) || float.IsInfinity(difficultyMultiplier))
            {
                throw new ArgumentOutOfRangeException(nameof(difficultyMultiplier), "难度倍率必须大于 0。");
            }

            float health = config.StatScaling.HealthMultiplier(difficultyMultiplier);
            float damage = config.StatScaling.DamageMultiplier(difficultyMultiplier);
            var enemies = new List<EncounterEnemy>
            {
                new EncounterEnemy(boss.Id, false, EnemyStats.NoAffixes, health, damage, -1),
            };
            var waves = new List<EncounterWave> { new EncounterWave(enemies.AsReadOnly()) };
            return new EncounterPlan(RoomFunction.Boss, 0f, 0f, 0f, health, damage, waves.AsReadOnly());
        }

        /// <summary>编组里的一项:一个敌人,或者成群敌人的一群。</summary>
        private sealed class Item
        {
            public int DefIndex;
            public bool Elite;
            public List<AffixDef> Affixes;
            public int Count;
            public int PackId;
        }

        private struct AddOption
        {
            public int DefIndex;
            public Item Grow;
            public float Cost;
            public float Weight;
        }

        private struct AffixOption
        {
            public Item Elite;
            public AffixDef Affix;
        }

        private sealed class Builder
        {
            private readonly DifficultyConfig _config;
            private readonly EncounterConfig _encounter;
            private readonly RoomEncounterConfig _room;
            private readonly Rng _rng;
            private readonly List<EnemyDef> _enemies = new List<EnemyDef>();
            private readonly List<AffixDef> _affixes = new List<AffixDef>();
            private readonly List<Item> _items = new List<Item>();
            private readonly int[] _typeCount;
            private readonly List<AddOption> _normal = new List<AddOption>();
            private readonly List<AddOption> _elite = new List<AddOption>();
            private readonly List<AffixOption> _affix = new List<AffixOption>();
            private readonly List<float> _weights = new List<float>();
            private readonly List<int> _sizes = new List<int>();
            private readonly float[] _categoryWeights = new float[3];
            private readonly float _cheapestAdd = float.MaxValue;
            private readonly float _cheapestElite = float.MaxValue;
            private readonly float _cheapestAffix = float.MaxValue;
            private int _totalCount;
            private int _eliteCount;
            private int _nextPackId;

            public Builder(DifficultyConfig config, RoomEncounterConfig room, Rng rng, IReadOnlyList<EnemyDef> enemyPool, IReadOnlyList<AffixDef> affixPool)
            {
                _config = config;
                _encounter = config.Encounter;
                _room = room;
                _rng = rng;

                // 同一组敌人不论调用方按什么顺序给出,都得到同一份编组。
                for (int i = 0; i < enemyPool.Count; i++)
                {
                    EnemyDef def = enemyPool[i];
                    if (def != null && !def.IsBoss && def.SpawnWeight > 0f && def.Cost > 0f && !_enemies.Contains(def))
                    {
                        _enemies.Add(def);
                    }
                }

                _enemies.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                if (_enemies.Count == 0)
                {
                    throw new ArgumentException("敌人池里没有可以编组的敌人。", nameof(enemyPool));
                }

                if (affixPool != null)
                {
                    for (int i = 0; i < affixPool.Count; i++)
                    {
                        AffixDef affix = affixPool[i];
                        if (affix != null && affix.Weight > 0f && affix.Cost > 0f && !_affixes.Contains(affix))
                        {
                            _affixes.Add(affix);
                        }
                    }

                    _affixes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                }

                _typeCount = new int[_enemies.Count];
                for (int i = 0; i < _affixes.Count; i++)
                {
                    _cheapestAffix = Math.Min(_cheapestAffix, _affixes[i].Cost);
                }

                for (int i = 0; i < _enemies.Count; i++)
                {
                    EnemyDef def = _enemies[i];
                    _cheapestAdd = Math.Min(_cheapestAdd, def.Cost * def.GroupMin);
                    if (def.Elite != null && _affixes.Count > 0)
                    {
                        _cheapestElite = Math.Min(_cheapestElite, def.Cost + def.Elite.Cost + _cheapestAffix);
                    }
                }
            }

            /// <summary>还没花掉的预算。</summary>
            public float Remaining { get; set; }

            /// <summary>已经花在编组上的预算。</summary>
            public float Spent { get; private set; }

            /// <summary>
            /// 这类房间的必备内容:规定数量的精英(各带一个词缀)和最少敌人数。
            /// 预算够时在买得起的选项里随机选,并为后面的必备内容留出预算;预算不够时改用最便宜的,照样编入。
            /// </summary>
            public void AddRequired()
            {
                if (_room.MinElites > 0 && _cheapestElite == float.MaxValue)
                {
                    throw new InvalidOperationException("这类房间至少需要 " + _room.MinElites + " 个带词缀的精英,但敌人池里没有能成为精英的敌人,或者没有可用的词缀。");
                }

                int otherEnemies = Math.Max(0, _encounter.MinEnemies - _room.MinElites);
                while (_eliteCount < _room.MinElites)
                {
                    float reserve = (_room.MinElites - _eliteCount - 1) * _cheapestElite + otherEnemies * _cheapestAdd;
                    float available = Remaining - reserve;
                    _elite.Clear();
                    CollectEliteAdds(available, _elite);
                    if (_elite.Count > 0)
                    {
                        ApplyElite(_elite[PickWeighted(_elite)].DefIndex, available);
                    }
                    else
                    {
                        ApplyElite(CheapestEliteIndex(), float.NegativeInfinity);
                    }
                }

                while (_totalCount < _encounter.MinEnemies && _totalCount < _encounter.EffectiveMaxEnemies)
                {
                    float reserve = Math.Max(0, _encounter.MinEnemies - _totalCount - 1) * _cheapestAdd;
                    float available = Remaining - reserve;
                    _normal.Clear();
                    CollectNormalAdds(available, _normal);
                    if (_normal.Count > 0)
                    {
                        ApplyNormal(_normal[PickWeighted(_normal)], available);
                        continue;
                    }

                    _normal.Clear();
                    CollectNormalAdds(float.PositiveInfinity, _normal);
                    if (_normal.Count == 0)
                    {
                        throw new InvalidOperationException("敌人池凑不出这类房间要求的最少敌人数 " + _encounter.MinEnemies + "(受每种敌人的房间上限或每波容量限制)。");
                    }

                    int cheapest = 0;
                    for (int i = 1; i < _normal.Count; i++)
                    {
                        if (_normal[i].Cost < _normal[cheapest].Cost)
                        {
                            cheapest = i;
                        }
                    }

                    ApplyNormal(_normal[cheapest], float.NegativeInfinity);
                }
            }

            /// <summary>把还没花掉的预算花在数量、种类、精英和词缀上,直到什么都买不起。</summary>
            public void Spend()
            {
                while (true)
                {
                    _normal.Clear();
                    _elite.Clear();
                    _affix.Clear();
                    CollectNormalAdds(Remaining, _normal);
                    CollectEliteAdds(Remaining, _elite);

                    float cheapestAdd = float.MaxValue;
                    for (int i = 0; i < _normal.Count; i++)
                    {
                        cheapestAdd = Math.Min(cheapestAdd, _normal[i].Cost);
                    }

                    if (_room.EliteWeight > 0f)
                    {
                        for (int i = 0; i < _elite.Count; i++)
                        {
                            cheapestAdd = Math.Min(cheapestAdd, _elite[i].Cost);
                        }
                    }

                    CollectAffixAdds(Remaining, cheapestAdd, _affix);

                    _categoryWeights[0] = _normal.Count > 0 ? 1f : 0f;
                    _categoryWeights[1] = _elite.Count > 0 ? _room.EliteWeight : 0f;
                    _categoryWeights[2] = _affix.Count > 0 ? _room.ExtraAffixWeight : 0f;
                    if (!(_categoryWeights[0] > 0f || _categoryWeights[1] > 0f || _categoryWeights[2] > 0f))
                    {
                        return;
                    }

                    switch (_rng.PickWeightedIndex(_categoryWeights))
                    {
                        case 0:
                            ApplyNormal(_normal[PickWeighted(_normal)], Remaining);
                            break;
                        case 1:
                            ApplyElite(_elite[PickWeighted(_elite)].DefIndex, Remaining);
                            break;
                        default:
                            ApplyAffix(_affix[PickAffixOption()]);
                            break;
                    }
                }
            }

            public EncounterPlan ToPlan(RoomFunction function, float baseBudget, float budget)
            {
                float scale = Spent > 0f ? budget / Spent : 1f;
                float health = _config.StatScaling.HealthMultiplier(scale);
                float damage = _config.StatScaling.DamageMultiplier(scale);

                _sizes.Clear();
                for (int i = 0; i < _items.Count; i++)
                {
                    _sizes.Add(_items[i].Count);
                }

                var assignment = new int[_items.Count];
                int waveCount = (_totalCount + _encounter.TargetEnemiesPerWave - 1) / _encounter.TargetEnemiesPerWave;
                waveCount = Math.Max(1, Math.Min(_encounter.MaxWaves, Math.Min(waveCount, _items.Count)));
                bool packed = false;
                for (int w = waveCount; w <= _encounter.MaxWaves && !packed; w++)
                {
                    packed = TryPack(_sizes, w, _encounter.MaxEnemiesPerWave, true, assignment);
                }

                if (!packed && !TryPack(_sizes, _encounter.MaxWaves, _encounter.MaxEnemiesPerWave, false, assignment))
                {
                    throw new InvalidOperationException("编组放不进波次(不应发生:每次加入敌人前都检查过容量)。");
                }

                var waveLists = new List<List<EncounterEnemy>>();
                for (int w = 0; w < _encounter.MaxWaves; w++)
                {
                    waveLists.Add(new List<EncounterEnemy>());
                }

                for (int i = 0; i < _items.Count; i++)
                {
                    Item item = _items[i];
                    IReadOnlyList<string> affixIds = EnemyStats.NoAffixes;
                    if (item.Affixes != null && item.Affixes.Count > 0)
                    {
                        var ids = new List<string>(item.Affixes.Count);
                        for (int a = 0; a < item.Affixes.Count; a++)
                        {
                            ids.Add(item.Affixes[a].Id);
                        }

                        affixIds = ids.AsReadOnly();
                    }

                    for (int n = 0; n < item.Count; n++)
                    {
                        waveLists[assignment[i]].Add(new EncounterEnemy(_enemies[item.DefIndex].Id, item.Elite, affixIds, health, damage, item.PackId));
                    }
                }

                var waves = new List<EncounterWave>();
                for (int w = 0; w < waveLists.Count; w++)
                {
                    if (waveLists[w].Count > 0)
                    {
                        waves.Add(new EncounterWave(waveLists[w].AsReadOnly()));
                    }
                }

                // 波次的先后也由随机流决定,免得最大的一群总是第一波。
                _rng.Shuffle(waves);
                return new EncounterPlan(function, baseBudget, budget, Spent, health, damage, waves.AsReadOnly());
            }

            /// <summary>列出现在能加的普通敌人:每种敌人一项,成群的敌人优先把已有的一群加一个,否则新开一群。</summary>
            private void CollectNormalAdds(float available, List<AddOption> result)
            {
                for (int i = 0; i < _enemies.Count; i++)
                {
                    EnemyDef def = _enemies[i];
                    Item grow = def.GroupMax > 1 ? FindGrowablePack(i) : null;
                    float cost;
                    if (grow != null)
                    {
                        cost = def.Cost;
                    }
                    else
                    {
                        int min = def.GroupMin;
                        if (!TypeHasRoom(i, min) || !Fits(min, null))
                        {
                            continue;
                        }

                        cost = def.Cost * min;
                    }

                    if (cost > available + Epsilon)
                    {
                        continue;
                    }

                    float weight = def.SpawnWeight * (_typeCount[i] == 0 ? _encounter.VarietyBonus : 1f);
                    result.Add(new AddOption { DefIndex = i, Grow = grow, Cost = cost, Weight = weight });
                }
            }

            /// <summary>列出现在能加的精英:成本按"敌人 + 精英化 + 最便宜的词缀"算。</summary>
            private void CollectEliteAdds(float available, List<AddOption> result)
            {
                if (_eliteCount >= _room.MaxElites || _affixes.Count == 0)
                {
                    return;
                }

                for (int i = 0; i < _enemies.Count; i++)
                {
                    EnemyDef def = _enemies[i];
                    if (def.Elite == null || !TypeHasRoom(i, 1) || !Fits(1, null))
                    {
                        continue;
                    }

                    float cost = def.Cost + def.Elite.Cost + _cheapestAffix;
                    if (cost > available + Epsilon)
                    {
                        continue;
                    }

                    result.Add(new AddOption { DefIndex = i, Grow = null, Cost = cost, Weight = def.SpawnWeight });
                }
            }

            /// <summary>
            /// 列出现在能给已有精英追加的词缀。词缀不挤占数量:买完之后必须还买得起至少一个敌人,
            /// 除非现在已经买不起任何敌人。
            /// </summary>
            private void CollectAffixAdds(float available, float cheapestAdd, List<AffixOption> result)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    Item item = _items[i];
                    if (!item.Elite || item.Affixes.Count >= _encounter.MaxAffixesPerElite)
                    {
                        continue;
                    }

                    for (int a = 0; a < _affixes.Count; a++)
                    {
                        AffixDef affix = _affixes[a];
                        if (item.Affixes.Contains(affix) || affix.Cost > available + Epsilon)
                        {
                            continue;
                        }

                        if (cheapestAdd != float.MaxValue && available - affix.Cost + Epsilon < cheapestAdd)
                        {
                            continue;
                        }

                        result.Add(new AffixOption { Elite = item, Affix = affix });
                    }
                }
            }

            private void ApplyNormal(AddOption option, float available)
            {
                EnemyDef def = _enemies[option.DefIndex];
                if (option.Grow != null)
                {
                    option.Grow.Count++;
                    Count(option.DefIndex, 1, def.Cost);
                    return;
                }

                int size = def.GroupMin;
                if (def.GroupMax > def.GroupMin)
                {
                    size = _rng.NextInt(def.GroupMin, def.GroupMax + 1);
                    while (size > def.GroupMin && (def.Cost * size > available + Epsilon || !TypeHasRoom(option.DefIndex, size) || !Fits(size, null)))
                    {
                        size--;
                    }
                }

                _items.Add(new Item
                {
                    DefIndex = option.DefIndex,
                    Elite = false,
                    Affixes = null,
                    Count = size,
                    PackId = def.GroupMax > 1 ? _nextPackId++ : -1,
                });
                Count(option.DefIndex, size, def.Cost * size);
            }

            /// <summary>加一个精英并给它一个词缀:在加上之后总价不超过可用预算的词缀里按权重选;都超过时用最便宜的。</summary>
            private void ApplyElite(int defIndex, float available)
            {
                EnemyDef def = _enemies[defIndex];
                float baseCost = def.Cost + def.Elite.Cost;

                _weights.Clear();
                bool any = false;
                for (int a = 0; a < _affixes.Count; a++)
                {
                    bool affordable = baseCost + _affixes[a].Cost <= available + Epsilon;
                    _weights.Add(affordable ? _affixes[a].Weight : 0f);
                    any |= affordable;
                }

                AffixDef affix;
                if (any)
                {
                    affix = _affixes[_rng.PickWeightedIndex(_weights)];
                }
                else
                {
                    affix = _affixes[0];
                    for (int a = 1; a < _affixes.Count; a++)
                    {
                        if (_affixes[a].Cost < affix.Cost)
                        {
                            affix = _affixes[a];
                        }
                    }
                }

                _items.Add(new Item
                {
                    DefIndex = defIndex,
                    Elite = true,
                    Affixes = new List<AffixDef> { affix },
                    Count = 1,
                    PackId = -1,
                });
                _eliteCount++;
                Count(defIndex, 1, baseCost + affix.Cost);
            }

            private void ApplyAffix(AffixOption option)
            {
                option.Elite.Affixes.Add(option.Affix);
                Remaining -= option.Affix.Cost;
                Spent += option.Affix.Cost;
            }

            private void Count(int defIndex, int individuals, float cost)
            {
                _typeCount[defIndex] += individuals;
                _totalCount += individuals;
                Remaining -= cost;
                Spent += cost;
            }

            private int PickWeighted(List<AddOption> options)
            {
                _weights.Clear();
                for (int i = 0; i < options.Count; i++)
                {
                    _weights.Add(options[i].Weight);
                }

                return _rng.PickWeightedIndex(_weights);
            }

            private int PickAffixOption()
            {
                _weights.Clear();
                for (int i = 0; i < _affix.Count; i++)
                {
                    _weights.Add(_affix[i].Affix.Weight);
                }

                return _rng.PickWeightedIndex(_weights);
            }

            /// <summary>预算不够时用的精英:精英化之后总价最低的那种敌人。</summary>
            private int CheapestEliteIndex()
            {
                int best = -1;
                float bestCost = float.MaxValue;
                for (int i = 0; i < _enemies.Count; i++)
                {
                    EnemyDef def = _enemies[i];
                    if (def.Elite == null || !TypeHasRoom(i, 1) || !Fits(1, null))
                    {
                        continue;
                    }

                    float cost = def.Cost + def.Elite.Cost;
                    if (cost < bestCost)
                    {
                        best = i;
                        bestCost = cost;
                    }
                }

                if (best < 0)
                {
                    throw new InvalidOperationException("敌人池凑不出这类房间要求的精英数量 " + _room.MinElites + "(受每种敌人的房间上限或每波容量限制)。");
                }

                return best;
            }

            private Item FindGrowablePack(int defIndex)
            {
                EnemyDef def = _enemies[defIndex];
                if (!TypeHasRoom(defIndex, 1))
                {
                    return null;
                }

                for (int i = 0; i < _items.Count; i++)
                {
                    Item item = _items[i];
                    if (item.DefIndex == defIndex && !item.Elite && item.PackId >= 0 && item.Count < def.GroupMax && Fits(0, item))
                    {
                        return item;
                    }
                }

                return null;
            }

            private bool TypeHasRoom(int defIndex, int extra)
            {
                int max = _enemies[defIndex].MaxPerRoom;
                return max <= 0 || _typeCount[defIndex] + extra <= max;
            }

            /// <summary>再加一项(newSize 个敌人),或者把 grow 这一群加一个之后,全部敌人还能不能排进波次。</summary>
            private bool Fits(int newSize, Item grow)
            {
                _sizes.Clear();
                for (int i = 0; i < _items.Count; i++)
                {
                    _sizes.Add(_items[i].Count + (ReferenceEquals(_items[i], grow) ? 1 : 0));
                }

                if (newSize > 0)
                {
                    _sizes.Add(newSize);
                }

                int total = 0;
                for (int i = 0; i < _sizes.Count; i++)
                {
                    total += _sizes[i];
                }

                if (total > _encounter.EffectiveMaxEnemies)
                {
                    return false;
                }

                return TryPack(_sizes, _encounter.MaxWaves, _encounter.MaxEnemiesPerWave, false, null);
            }
        }

        /// <summary>
        /// 把各项按大小从大到小依次放进波次,同一项(一群)不拆开。
        /// balanced 为 true 时放进当前最空的那一波,否则放进第一个放得下的波。放不下时返回 false。
        /// </summary>
        private static bool TryPack(List<int> sizes, int waves, int capacity, bool balanced, int[] assignment)
        {
            var order = new int[sizes.Count];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            // 稳定的插入排序,大的在前。
            for (int i = 1; i < order.Length; i++)
            {
                int current = order[i];
                int j = i - 1;
                while (j >= 0 && sizes[order[j]] < sizes[current])
                {
                    order[j + 1] = order[j];
                    j--;
                }

                order[j + 1] = current;
            }

            var load = new int[waves];
            for (int k = 0; k < order.Length; k++)
            {
                int size = sizes[order[k]];
                int chosen = -1;
                for (int w = 0; w < waves; w++)
                {
                    if (load[w] + size > capacity)
                    {
                        continue;
                    }

                    if (!balanced)
                    {
                        chosen = w;
                        break;
                    }

                    if (chosen < 0 || load[w] < load[chosen])
                    {
                        chosen = w;
                    }
                }

                if (chosen < 0)
                {
                    return false;
                }

                load[chosen] += size;
                if (assignment != null)
                {
                    assignment[order[k]] = chosen;
                }
            }

            return true;
        }
    }
}
