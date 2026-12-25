using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem
{
    public class Item : Actor
    {
        private static readonly Logger Logger = LogManager.CreateLogger(nameof(Item));

        public DBInventory DBInventory = null;
        public bool ItemHasChanges
        {
            get;
            private set;
        }

        public override ActorType ActorType => ActorType.Item;

        public Actor Owner { get; set; }

        public ItemTable ItemDefinition => ItemGenerator.GetItemDefinition(GBHandle.GBID);

        public ItemTypeTable ItemType => ItemGroup.FromHash(ItemDefinition.ItemTypesGBID);

        public bool Unidentified
        {
            get => Attributes[GameAttributes.Unidentified];
            set
            {
                Attributes[GameAttributes.Unidentified] = value;
                if (DBInventory is { } dbInventory) dbInventory.Unidentified = value;
            }
        }

        public int EquipGemType
        {
            get
            {
                if (IsWeapon(ItemType)) return 485534122;
                if (IsHelm(ItemType)) return 3851110;
                return 109305;
            }
        }

        public ItemRandomHelper RandomGenerator { get; set; }
        public int ItemLevel { get; private set; }

        public List<Item> Gems = new();

        public int Rating
        {
            get => AffixList.Select(a => a.Rating).Sum() + (int)Gems.Select(g => g.ItemDefinition.Cost * 6f).Sum();
            set => Logger.Warn("Rating is readonly");
        }

        public D3.Items.RareItemName RareItemName = null;

        public ItemState CurrentState { get; set; }

        public int EquipmentSlot { get; private set; }

        public Vector2D InventoryLocation
        {
            get;
            private set;
        }

        public override int Quality
        {
            get => Attributes[GameAttributes.Item_Quality_Level];
            set => Attributes[GameAttributes.Item_Quality_Level] = value;
        }

        public SNOHandle SnoFlippyActory =>
            ActorData.TagMap.ContainsKey(ActorKeys.Flippy) ? ActorData.TagMap[ActorKeys.Flippy] : null;

        public SNOHandle SnoFlippyParticle =>
            ActorData.TagMap.ContainsKey(ActorKeys.FlippyParticle)
                ? ActorData.TagMap[ActorKeys.FlippyParticle]
                : null;

        public override bool HasWorldLocation => Owner == null;

        public override InventoryLocationMessageData InventoryLocationMessage(Player plr)
        {
            return new InventoryLocationMessageData
            {
                OwnerID = Owner?.DynamicID(plr) ?? 0,
                EquipmentSlot = EquipmentSlot,
                InventoryLocation = InventoryLocation
            };
        }

        public bool IsStackable()
        {
            return ItemDefinition.MaxStackSize > 1;
        }

        public InvLoc InvLoc(Player plr)
        {
            return new InvLoc
            {
                OwnerID = Owner?.DynamicID(plr) ?? 0,
                EquipmentSlot = EquipmentSlot,
                Row = InventoryLocation.Y,
                Column = InventoryLocation.X
            };
        }

        public List<int> AffixFamilies = new();

        public int[] ClientAffixGbids()
        {
            var gbids = AffixList.Select(a => a.AffixGbid).ToArray();
            int old = Attributes[GameAttributes.EnchantedAffixOld], enchanted = Attributes[GameAttributes.EnchantedAffixNew];
            var slot = old != -1 && enchanted != -1 ? Array.IndexOf(gbids, enchanted) : -1;
            if (slot >= 0) gbids[slot] = old;
            return gbids;
        }

        public Item(World world, ItemTable definition, IEnumerable<Affix> affixList, string serializedGameAttributeMap,
            int count = 1)
            : base(world, (ActorSno)definition.SNOActor)
        {
            GBHandle.GBID = definition.Hash;
            SetInitialValues(definition);
            Attributes.FillBySerialized(serializedGameAttributeMap);
            if (definition.Name.StartsWith("p72_soulshard_", StringComparison.OrdinalIgnoreCase) ||
                definition.Name.StartsWith("unique_gem_", StringComparison.OrdinalIgnoreCase))
            {
                Attributes[GameAttributes.Item_Quality_Level] = 9;
                if (!Attributes.Contains(GameAttributes.Jewel_Rank))
                    Attributes[GameAttributes.Jewel_Rank] = 0;
            }
            if (definition.SNOActor == (int)ActorSno._consumable_add_sockets ||
                definition.SNOActor == (int)ActorSno._p72_consumable_add_soul_shard_rank)
                Attributes[GameAttributes.AddSocketsType_Weapon] = true;
            if (definition.SNOActor == (int)ActorSno._consumable_add_sockets)
                Attributes[GameAttributes.ConsumableAddSockets] = true;
            var enchants = Attributes[GameAttributes.EnchantedAffixCount];
            if (enchants >= 1 << 23)
                Attributes[GameAttributes.EnchantedAffixCount] = (int)BitConverter.Int32BitsToSingle(enchants);
            UpdateLegendaryGemAttributes();
            if (Attributes[GameAttributes.Seed] == 0)
            {
                Attributes[GameAttributes.Seed] = FastRandom.Instance.Next();
                Attributes[GameAttributes.Item_Quality_Level] = 1;
                Attributes[GameAttributes.TeamID] = 0;
            }

            Attributes[GameAttributes.ItemStackQuantityLo] = count;
            Attributes[GameAttributes.Loot_2_0_Drop] = true;
            AffixList.Clear();
            AffixList.AddRange(affixList);
            if (IsArmor(ItemType) || IsWeapon(ItemType) || IsOffhand(ItemType) ||
                (IsPotion(ItemType) && ItemDefinition.Name.Contains("Legendary")) || IsAccessory(ItemType))
            {
                var reqLevel = definition.RequiredLevel % 10 != 0
                    ? definition.RequiredLevel - 1
                    : definition.RequiredLevel;
                var level = Math.Max(AffixList.Any() ? AffixList.Select(a => a.ItemLevel).Max() : 0, reqLevel);
                Attributes[GameAttributes.Requirement, 57] =
                    Math.Max(level - Attributes[GameAttributes.Item_Level_Requirement_Reduction], 0);
            }

            if (AffixList.Count > 0)
            {
                if (Math.Abs(Attributes[GameAttributes.Requirement, 57] - AffixList[0].Definition.OverrideLevelReq) > 0.001 &&
                    AffixList[0].Definition.OverrideLevelReq != 0)
                    Attributes[GameAttributes.Requirement, 57] = AffixList[0].Definition.OverrideLevelReq;
                foreach (var affix in AffixList)
                    if (affix.Definition.OverrideLevelReq > Attributes[GameAttributes.Requirement, 57])
                        Attributes[GameAttributes.Requirement, 57] = affix.Definition.OverrideLevelReq;
            }
        }

        private void SetInitialValues(ItemTable definition)
        {
            ItemLevel = definition.ItemLevel;
            GBHandle.Type = (int)ActorType.Gizmo;
            EquipmentSlot = 0;
            InventoryLocation = new Vector2D { X = 0, Y = 0 };
            Scale = 1f;
            RotationW = 0.0f;
            RotationAxis.Set(0.0f, 0.0f, 1.0f);
            CurrentState = ItemState.Normal;
            Field2 = 0x1f;
            Field7 = -1;
            CollFlags = 0;
            NameSNO = ActorSno.__NONE;
            Field10 = 0x00;

            Attributes[GameAttributes.TeamID] = 0;
        }

        public Item(World world, ItemTable definition, int forceQualityLevel = -1, bool crafted = false, int seed = -1)
            : base(world, (ActorSno)definition.SNOActor)
        {
            GBHandle.GBID = definition.Hash;
            SetInitialValues(definition);
            ItemHasChanges = true;
            Attributes[GameAttributes.IsCrafted] = crafted;
            Attributes[GameAttributes.Item_Quality_Level] = 1;

            Attributes[GameAttributes.Loot_2_0_Drop] = true;

            if (IsArmor(ItemType) || IsWeapon(ItemType) || IsOffhand(ItemType) || IsAccessory(ItemType) ||
                IsShard(ItemType))
                Attributes[GameAttributes.Item_Quality_Level] = RandomHelper.Next(8);
            if (ItemType.Usable.HasFlag(ItemFlags.AtLeastMagical) && Attributes[GameAttributes.Item_Quality_Level] < 3)
                Attributes[GameAttributes.Item_Quality_Level] = 3;
            if (definition.Name.ToLower().Contains("unique") || definition.Quality == ItemTable.ItemQuality.Legendary)
                Attributes[GameAttributes.Item_Quality_Level] = 9;
            if (forceQualityLevel > -1)
                Attributes[GameAttributes.Item_Quality_Level] = forceQualityLevel;
            if (definition.SNOSet != -1) Attributes[GameAttributes.Item_Quality_Level] = 9;

            bool isLegendaryGem = ItemDefinition.Name.ToLowerInvariant().Contains("unique_gem");
            if (isLegendaryGem)
            {
                Attributes[GameAttributes.Item_Quality_Level] = 9;
                if (!Attributes.Contains(GameAttributes.Jewel_Rank))
                    Attributes[GameAttributes.Jewel_Rank] = 0;
            }

            if (ItemDefinition.Name.ToLowerInvariant().Contains("norm_season")) Attributes[GameAttributes.Item_Quality_Level] = 9;

            if (ItemDefinition.Name.StartsWith("p71_ethereal_", StringComparison.OrdinalIgnoreCase) &&
                !ItemDefinition.Name.Contains("promo", StringComparison.OrdinalIgnoreCase))
                Attributes[GameAttributes.Item_Quality_Level] = 9;

            bool isSoulShard = ItemDefinition.Name.StartsWith("p72_soulshard_", StringComparison.OrdinalIgnoreCase);
            if (isSoulShard)
            {
                Attributes[GameAttributes.Item_Quality_Level] = 9;
                if (!Attributes.Contains(GameAttributes.Jewel_Rank))
                    Attributes[GameAttributes.Jewel_Rank] = 0;
            }
            if (definition.SNOActor == (int)ActorSno._consumable_add_sockets)
                Attributes[GameAttributes.ConsumableAddSockets] = true;
            if (isSoulShard || (ActorSno)definition.SNOActor is ActorSno._consumable_add_sockets or
                ActorSno._p72_consumable_add_soul_shard_rank or ActorSno._p74_consumable_sanctify_legendary_item)
                Attributes[GameAttributes.MinimapActive] = true;

            Attributes[GameAttributes.ItemStackQuantityLo] = 1;
            if (seed == -1)
                Attributes[GameAttributes.Seed] = FastRandom.Instance.Next();
            else
                Attributes[GameAttributes.Seed] = seed;

            RandomGenerator = new ItemRandomHelper(Attributes[GameAttributes.Seed]);
            RandomGenerator.Next();
            if (IsArmor(ItemType))
            {
                if (!crafted)
                    RandomGenerator.Next();
                if (Attributes[GameAttributes.Item_Quality_Level] >= 5 &&
                    Attributes[GameAttributes.Item_Quality_Level] <= 7)
                    RandomGenerator.Next();
            }

            RandomGenerator.ReinitSeed();

            if (IsWeapon(ItemType) && !crafted)
            {
                RandomGenerator.Next();
                RandomGenerator.Next();
            }

            ApplyWeaponSpecificOptions(definition);
            ApplyArmorSpecificOptions(definition);
            ApplyDurability(definition);
            ApplySkills(definition);
            ApplyAttributeSpecifier(definition);
            UpdateLegendaryGemAttributes();

            var affixNumber = 1;
            if (Attributes[GameAttributes.Item_Quality_Level] >= 3)
                affixNumber = Attributes[GameAttributes.Item_Quality_Level] - 2;

            if (ItemDefinition.Name.Contains("Shard"))
                affixNumber = 1;
            if (ItemDefinition.Name.Contains("GreaterShard"))
                affixNumber = 3;

            if (!crafted && !isSoulShard)
                if (Attributes[GameAttributes.Item_Quality_Level] > 1)
                    AffixGenerator.Generate(this, affixNumber);

            if (IsShard(ItemType) && !isSoulShard && !isLegendaryGem)
                Attributes[GameAttributes.Item_Quality_Level] = 1;

            Attributes[GameAttributes.Item_Quality_Level] = Math.Min(Attributes[GameAttributes.Item_Quality_Level], 9);
            Attributes[GameAttributes.Durability_Cur] = Attributes[GameAttributes.Durability_Max];

#if DEBUG
#else
#endif
            if (Attributes[GameAttributes.Item_Quality_Level] == 9) Attributes[GameAttributes.MinimapActive] = true;

            if (IsArmor(ItemType) || IsWeapon(ItemType) || IsOffhand(ItemType) ||
                (IsPotion(ItemType) && ItemDefinition.Name.Contains("Legendary")) || IsAccessory(ItemType))
            {
                var a = Attributes[GameAttributes.Requirement, 57];
                var reqLevel = definition.RequiredLevel % 10 != 0
                    ? definition.RequiredLevel - 1
                    : definition.RequiredLevel;
                var level = Math.Max(AffixList.Any() ? AffixList.Select(a => a.ItemLevel).Max() : 0, reqLevel);
                Attributes[GameAttributes.Requirement, 57] =
                    Math.Max(level - Attributes[GameAttributes.Item_Level_Requirement_Reduction], 0);
                a = Attributes[GameAttributes.Requirement, 57];
            }

            if (Attributes[GameAttributes.Item_Quality_Level] > 8)
                if (Attributes[GameAttributes.Requirement, 57] == 0)
                    Attributes[GameAttributes.Item_Level_Requirement_Override] = 1;
                else
                    Attributes[GameAttributes.Item_Level_Requirement_Override] =
                        (int)Attributes[GameAttributes.Requirement, 57];

        }

        public void Identify()
        {
            Unidentified = false;
            Attributes[GameAttributes.Unidentified] = false;

            Owner.World.Game.GameDbSession.SessionUpdate(DBInventory);
            if (Owner is Player player)
            {
                if (AffixList.Count > 0)
                    player.InGameClient.SendMessage(new AffixMessage()
                    {
                        ActorID = DynamicID(player),
                        Field1 = 0x00000001,
                        aAffixGBIDs = ClientAffixGbids()
                    });
                Attributes.SendChangedMessage(player.InGameClient);
                if (ItemDefinition.Name.Contains("Unique"))
                {
                    player.UniqueItemIdentified(DBInventory.Id);
                    player.UnlockTransmog(ItemDefinition.Hash);
                }
            }
        }

        private void ApplyWeaponSpecificOptions(ItemTable definition)
        {
            if (definition.Name.StartsWith("p71_ethereal_", StringComparison.OrdinalIgnoreCase) &&
                !definition.Name.Contains("promo", StringComparison.OrdinalIgnoreCase))
            {
                var ethBase = ItemGenerator.FindBaseWeaponForEthereal(definition, ItemLevel);
                if (ethBase != null)
                {
                    Attributes[GameAttributes.Attacks_Per_Second_Item] += ethBase.AttacksPerSecond;
                    Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = 0;
                    Attributes[GameAttributes.Attacks_Per_Second_Item_Bonus] = 0;
                    Attributes[GameAttributes.Damage_Weapon_Min, 0] += ethBase.WeaponDamageMin;
                    Attributes[GameAttributes.Damage_Weapon_Delta, 0] += ethBase.WeaponDamageDelta;
                    return;
                }
            }

            if (definition.WeaponDamageMin > 0)
            {
                Attributes[GameAttributes.Attacks_Per_Second_Item] += definition.AttacksPerSecond;
                Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = 0;
                Attributes[GameAttributes.Attacks_Per_Second_Item_Bonus] = 0;
                Attributes[GameAttributes.Damage_Weapon_Min, 0] += definition.WeaponDamageMin;
                Attributes[GameAttributes.Damage_Weapon_Delta, 0] += definition.WeaponDamageDelta;
            }

            var hash = definition.Hash;
            if (definition.Name.Contains("_104"))
                hash = ItemGenerator.GetItemHash(definition.Name.Substring(0, definition.Name.Length - 4));

            if (IsWeapon(ItemType) && UniqueItems.UniqueItemStats.ContainsKey(hash))
            {
                Attributes[GameAttributes.Attacks_Per_Second_Item] += UniqueItems.GetDPS(hash);
                Attributes[GameAttributes.Damage_Weapon_Min, 0] += UniqueItems.GetWeaponDamageMin(hash);
                Attributes[GameAttributes.Damage_Weapon_Delta, 0] += UniqueItems.GetWeaponDamageDelta(hash);

                if (IsWeapon(ItemType))
                {
                    if (Attributes[GameAttributes.Damage_Weapon_Min, 0] == 0)
                        Attributes[GameAttributes.Damage_Weapon_Min, 0] = 34;
                    if (Attributes[GameAttributes.Damage_Weapon_Delta, 0] == 0)
                        Attributes[GameAttributes.Damage_Weapon_Delta, 0] = 34;
                }

                var scaleCapMin = 0f;
                var scaleCapDelta = 0f;
                switch (definition.ItemTypesGBID)
                {
                    case 109694:
                        scaleCapMin = 249f;
                        scaleCapDelta = 461f - scaleCapMin;
                        break;
                    case -262576534:
                        scaleCapMin = 107f;
                        scaleCapDelta = 321f - scaleCapMin;
                        break;
                    case 4026134:
                        scaleCapMin = 316f;
                        scaleCapDelta = 585f - scaleCapMin;
                        break;
                    case 140519163:
                        scaleCapMin = 357f;
                        scaleCapDelta = 526f - scaleCapMin;
                        break;
                    case 140782159:
                        scaleCapMin = 168f;
                        scaleCapDelta = 392f - scaleCapMin;
                        break;
                    case -199811863:
                        scaleCapMin = 117f;
                        scaleCapDelta = 469f - scaleCapMin;
                        break;
                    case -2094596416:
                        scaleCapMin = 168f;
                        scaleCapDelta = 392f - scaleCapMin;
                        break;
                    case -1363671135:
                        scaleCapMin = 192f;
                        scaleCapDelta = 355f - scaleCapMin;
                        break;
                    case -1488678091:
                        scaleCapMin = 249f;
                        scaleCapDelta = 461f - scaleCapMin;
                        break;
                    case 763102523:
                        scaleCapMin = 126f;
                        scaleCapDelta = 714f - scaleCapMin;
                        break;
                    case 4385866:
                        scaleCapMin = 197f;
                        scaleCapDelta = 357f - scaleCapMin;
                        break;
                    case 110504:
                        scaleCapMin = 143f;
                        scaleCapDelta = 815f - scaleCapMin;
                        break;
                    case -1338851342:
                        scaleCapMin = 779f;
                        scaleCapDelta = 945f - scaleCapMin;
                        break;
                    case 119458520:
                        scaleCapMin = 1384f;
                        scaleCapDelta = 1685f - scaleCapMin;
                        break;
                    case 89494384:
                        scaleCapMin = 1737f;
                        scaleCapDelta = 1912f - scaleCapMin;
                        break;
                    case -1203595600:
                        scaleCapMin = 1497f;
                        scaleCapDelta = 1823f - scaleCapMin;
                        break;
                    case 140658708:
                        scaleCapMin = 1229f;
                        scaleCapDelta = 1839f - scaleCapMin;
                        break;
                    case -1307049751:
                        scaleCapMin = 1137f;
                        scaleCapDelta = 1702f - scaleCapMin;
                        break;
                    case -1620551894:
                        scaleCapMin = 994f;
                        scaleCapDelta = 1845f - scaleCapMin;
                        break;
                    case -1363671102:
                        scaleCapMin = 1351f;
                        scaleCapDelta = 1486f - scaleCapMin;
                        break;
                    case -1488678058:
                        scaleCapMin = 1462f;
                        scaleCapDelta = 1609f - scaleCapMin;
                        break;
                }

                if (scaleCapMin > 5 && scaleCapDelta > 5)
                {
                    var ratio = (float)Math.Pow(definition.ItemLevel, 2f) / 4900f;
                    if (ratio < 0.01f) ratio = 0.01f;
                    if (ratio > 1f) ratio = 1f;
                    Attributes[GameAttributes.Damage_Weapon_Min, 0] +=
                        Math.Abs(scaleCapMin * ratio - Attributes[GameAttributes.Damage_Weapon_Min, 0]);
                    Attributes[GameAttributes.Damage_Weapon_Delta, 0] +=
                        Math.Abs(scaleCapDelta * ratio - Attributes[GameAttributes.Damage_Weapon_Delta, 0]);
                }
            }
        }

        private void ApplyArmorSpecificOptions(ItemTable definition)
        {
            if (definition.Armor > 0)
            {
                Attributes[GameAttributes.Armor_Item] += definition.Armor;
                Attributes[GameAttributes.Armor] += definition.Armor;
                var armorItemTotal = Attributes[GameAttributes.Armor_Item_Total];
            }

            var hash = definition.Hash;
            if (definition.Name.Contains("_104"))
                hash = ItemGenerator.GetItemHash(definition.Name.Substring(0, definition.Name.Length - 4));

            if ((IsArmor(ItemType) || IsOffhand(ItemType)) && UniqueItems.UniqueItemStats.ContainsKey(hash))
            {
                Attributes[GameAttributes.Armor_Item] += UniqueItems.GetArmor(hash);
                if (IsArmor(ItemType))
                    if (Attributes[GameAttributes.Armor_Item] == 0)
                        Attributes[GameAttributes.Armor_Item] = 30;

                if (Attributes[GameAttributes.Armor_Item] < 100)
                    Attributes[GameAttributes.Armor_Item] += definition.ItemLevel * 6;
                else if (Attributes[GameAttributes.Armor_Item] < 200)
                    Attributes[GameAttributes.Armor_Item] += definition.ItemLevel * 5;
                else if (Attributes[GameAttributes.Armor_Item] < 300)
                    Attributes[GameAttributes.Armor_Item] += definition.ItemLevel * 4;
                else if (Attributes[GameAttributes.Armor_Item] < 400)
                    Attributes[GameAttributes.Armor_Item] += definition.ItemLevel * 3;
                else if (Attributes[GameAttributes.Armor_Item] < 500)
                    Attributes[GameAttributes.Armor_Item] += definition.ItemLevel * 2;
                else if (Attributes[GameAttributes.Armor_Item] < 600)
                    Attributes[GameAttributes.Armor_Item] += definition.ItemLevel;

                if (definition.ItemTypesGBID == 332825721 ||
                    definition.ItemTypesGBID == 602099538)
                {
                    var scaleCapMin = 14000f;
                    var scaleCapDelta = 21000f - scaleCapMin;
                    var ratio = (float)Math.Pow(definition.ItemLevel, 2f) / 4900f;
                    if (ratio < 0.01f) ratio = 0.01f;
                    if (ratio > 1f) ratio = 1f;
                    Attributes[GameAttributes.Block_Amount_Item_Min] +=
                        Math.Abs(scaleCapMin * ratio - Attributes[GameAttributes.Block_Amount_Item_Min, 0]);
                    Attributes[GameAttributes.Block_Amount_Item_Delta] += Math.Abs(scaleCapDelta * ratio - Attributes[GameAttributes.Block_Amount_Item_Delta, 0]);
                }
            }
        }

        private void ApplyDurability(ItemTable definition)
        {
            if (definition.BaseDurability > 0)
            {
                var durability = definition.BaseDurability * 2 + RandomHelper.Next(definition.DurabilityVariance);
                Attributes[GameAttributes.Durability_Max] = durability;
                Attributes[GameAttributes.Durability_Cur] = durability;
            }
        }

        public void UpdateDurability(int newDurability)
        {
            Attributes[GameAttributes.Durability_Cur] = newDurability;
            DBInventory.Durability = newDurability;
            Owner.World.Game.GameDbSession.SessionUpdate(DBInventory);
        }

        public void UpdateTransmog(int newTransmogGBID)
        {
            Attributes[GameAttributes.TransmogGBID] = newTransmogGBID;
            DBInventory.TransmogGBID = newTransmogGBID;
            Owner.World.Game.GameDbSession.SessionUpdate(DBInventory);
        }

        // Legendary gems, Soul Shards and legendary potions are quality 9 too.
        public static bool CanSanctify(ItemTypeTable type, int quality) =>
            quality >= 9 && (IsWeapon(type) || IsArmor(type) || IsOffhand(type) || IsAccessory(type));

        private static void SaveAndRefreshToClient(Player player, Item target)
        {
            if (target.DBInventory != null)
            {
                ItemGenerator.SaveToDB(target);
                player.World.Game.GameDbSession.SessionUpdate(target.DBInventory);
            }

            // Re-reveal the item (or its host item if socketed) so the client rebuilds a hovered tooltip immediately.
            var revealRoot = target.Owner is Item hostItem ? hostItem : target;
            revealRoot.Unreveal(player);
            revealRoot.Reveal(player);
            if (revealRoot.EquipmentSlot != 0)
                player.Inventory.SendVisualInventory(player);
        }

        public void SaveAttributes()
        {
            DBInventory.Attributes = Attributes.Serialize();
            Owner.World.Game.GameDbSession.SessionUpdate(DBInventory);
        }

        public void UpdateStackCount(int newCount)
        {
            if (newCount > 0)
            {
                if (DBInventory == null) return;
                Attributes[GameAttributes.ItemStackQuantityLo] = newCount;
                Attributes.SendChangedMessage((Owner as Player).InGameClient);

                DBInventory.Count = newCount;
                Owner.World.Game.GameDbSession.SessionUpdate(DBInventory);
            }
        }

        private void ApplySkills(ItemTable definition)
        {
            if (definition.SNOSkill0 != -1) Attributes[GameAttributes.Skill, definition.SNOSkill0] = 1;

            if (definition.SNOSkill1 != -1) Attributes[GameAttributes.Skill, definition.SNOSkill1] = 1;

            if (definition.SNOSkill2 != -1) Attributes[GameAttributes.Skill, definition.SNOSkill2] = 1;

            if (definition.SNOSkill3 != -1) Attributes[GameAttributes.Skill, definition.SNOSkill3] = 1;
        }

        private void ApplyAttributeSpecifier(ItemTable definition)
        {
            foreach (var effect in definition.Attribute)
            {
                if (effect.AttributeId <= 0)
                    continue;
                float result;
                if (FormulaScript.Evaluate(effect.Formula.ToArray(), RandomGenerator, out result))
                {

                    if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeF)
                    {
                        var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeF;
                        if (effect.SNOParam != -1)
                            Attributes[attr, effect.SNOParam] += result;
                        else
                            Attributes[attr] += result;
                    }
                    else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI)
                    {
                        var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeI;
                        if (effect.SNOParam != -1)
                            Attributes[attr, effect.SNOParam] += (int)result;
                        else
                            Attributes[attr] += (int)result;
                    }
                    else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeB attrB)
                    {
                        if (effect.SNOParam != -1)
                            Attributes[attrB, effect.SNOParam] = result != 0f;
                        else
                            Attributes[attrB] = result != 0f;
                    }
                }
            }
        }

        public void UpdateLegendaryGemAttributes()
        {
            var definition = ItemDefinition;
            if (!definition.Name.StartsWith("Unique_Gem_", StringComparison.OrdinalIgnoreCase)) return;

            var rank = Attributes[GameAttributes.Jewel_Rank];
            var increase = definition.Attribute1[0];
            if (increase.AttributeId != -1)
            {
                var initial = definition.Attribute.Single(a => a.AttributeId == increase.AttributeId && a.SNOParam == increase.SNOParam);
                SetEffect(increase, Evaluate(initial) + rank * Evaluate(increase));
            }
            var secondary = definition.Attribute1[1];
            if (secondary.AttributeId != -1)
            {
                var attribute = GameAttributes.Attributes[secondary.AttributeId];
                var lockedValue = attribute is GameAttributeF ? attribute.DefaultAttributeValue.ValueF : attribute.DefaultAttributeValue.Value;
                SetEffect(secondary, rank >= definition.JewelSecondaryEffectUnlockRank ? Evaluate(secondary) : lockedValue);
            }

            float Evaluate(AttributeSpecifier effect)
            {
                if (!FormulaScript.Evaluate(effect.Formula.ToArray(), RandomGenerator, out var value))
                    throw new InvalidOperationException($"Cannot evaluate legendary gem attribute {definition.Name}/{effect.AttributeId}.");
                return value;
            }

            void SetEffect(AttributeSpecifier effect, float value)
            {
                int? key = effect.SNOParam == -1 ? null : effect.SNOParam;
                switch (GameAttributes.Attributes[effect.AttributeId])
                {
                    case GameAttributeF attribute: Attributes[attribute, key] = value; break;
                    case GameAttributeI attribute: Attributes[attribute, key] = (int)value; break;
                    default: throw new InvalidOperationException($"Unsupported legendary gem attribute {effect.AttributeId}.");
                }
            }
        }

        public VisualItem CreateVisualItem()
        {
            return new VisualItem()
            {
                GbId = (int)Attributes[GameAttributes.TransmogGBID] == -1
                    ? GBHandle.GBID
                    : (int)Attributes[GameAttributes.TransmogGBID],
                DyeType = Attributes[GameAttributes.DyeType],
                ItemEffectType = 0,
                EffectLevel = -1
            };
        }

        public D3.Hero.VisualItem GetVisualItem()
        {
            var visualItem = D3.Hero.VisualItem.CreateBuilder()
                .SetGbid((int)Attributes[GameAttributes.TransmogGBID] == -1
                    ? GBHandle.GBID
                    : (int)Attributes[GameAttributes.TransmogGBID])
                .SetDyeType(Attributes[GameAttributes.DyeType])
                .SetEffectLevel(0)
                .SetItemEffectType(-1)
                .Build();
            return visualItem;
        }

        public int GetPrice()
        {
            var price = ItemDefinition.Cost;
            foreach (var affix in AffixList) price += affix.Price;
            return price;
        }

        // Gold values as the 2.8.0 client computes them (FUN_1407596b0), so the gold taken matches the price it shows.
        // Multipliers are from globals.glo: sell 0.04, repair 0.02 rising to 0.06 between item levels 50 and 58.
        private const float SellMultiplier = 0.04f, RepairMultiplierLow = 0.02f, RepairMultiplierHigh = 0.06f;

        private static int RoundHalfUp(float value) => (int)Math.Floor(value + 0.5f);

        private int BaseValue(bool sell, bool withSockets)
        {
            int value = GetPrice();
            int sockets = Attributes[GameAttributes.Sockets];
            if (withSockets && sockets > 0)
            {
                value = RoundHalfUp((sockets * 0.05f + 1.1f) * value);
                foreach (var gem in Gems.Take(Math.Min(sockets, 3)))
                    value += sell ? gem.SellValue() : gem.BuyValue();
            }
            float bonus = Attributes[GameAttributes.Item_Cost_Percent_Bonus];
            if (bonus > 0) value += RoundHalfUp(value * bonus);
            return value;
        }

        private int QualityAdjusted(int value)
        {
            float quality = Attributes[GameAttributes.Item_Quality_Level] switch { 0 => 0.75f, 2 => 1.25f, _ => 1f };
            return Math.Max(1, RoundHalfUp(value * quality));
        }

        private int StackSize => Math.Max(1, Attributes[GameAttributes.ItemStackQuantityLo]);

        public int BuyValue() => QualityAdjusted(BaseValue(false, true));

        public int SellValue()
        {
            int value = RoundHalfUp(BaseValue(true, true) * SellMultiplier);
            if (ItemDefinition.SellOverrideCost > 0) value = ItemDefinition.SellOverrideCost;
            return QualityAdjusted(value) * StackSize;
        }

        public int RepairCost(float discountPercent)
        {
            int max = Attributes[GameAttributes.Durability_Max], cur = Attributes[GameAttributes.Durability_Cur];
            if (max <= 0 || cur >= max) return 0;
            float fraction = max / 10 == 0 ? 1f : (float)(cur / 10) / (max / 10);
            float multiplier = RepairMultiplierLow;
            if (ItemDefinition.ItemLevel > 49)
                multiplier += (RepairMultiplierHigh - RepairMultiplierLow) * Math.Clamp((ItemDefinition.ItemLevel - 50) * 0.125f, 0f, 1f);
            int cost = (int)((1f - fraction) * QualityAdjusted(BaseValue(false, false)) * StackSize * multiplier + 0.5f);
            return Math.Max(1, RoundHalfUp(cost * Math.Max(0f, 1f - discountPercent)));
        }

        #region Is*

        public static bool IsHealthGlobe(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "HealthGlyph");
        }

        public static bool IsGold(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Gold");
        }

        public static bool IsBloodShard(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Collectible_DevilsHand");
        }

        public static bool IsPotion(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Potion");
        }

        public static bool IsMetaItem(ItemTypeTable itemType)
        {
            return itemType.Name.StartsWith("Generic");
        }

        public static bool IsRecipe(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "CraftingPlan");
        }

        public static bool IsTreasureBag(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "TreasureBag");
        }

        public static bool IsAccessory(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Jewelry");
        }

        public static bool IsJournalOrScroll(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Scroll") || ItemGroup.IsSubType(itemType, "Book");
        }

        public static bool IsDye(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Dye");
        }

        public static bool IsGem(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Gem");
        }

        public static bool IsWeapon(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Weapon");
        }

        public static bool IsArmor(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Armor");
        }

        public static bool IsChestArmor(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "ChestArmor");
        }

        public static bool IsOffhand(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Offhand");
        }

        public static bool IsShard(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Jewel");
        }

        public static bool IsBelt(ItemTypeTable itemType)
        {
            return itemType.Name.Contains("Belt");
        }

        public static bool IsHelm(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "Helm");
        }

        public static bool IsAmulet(ItemTypeTable itemType)
        {
            return itemType.Name.Contains("Amulet");
        }

        public static bool IsHandXbow(ItemTypeTable itemType)
        {
            return itemType.Name.Contains("HandXbow");
        }

        public static bool IsShield(ItemTypeTable itemType)
        {
            return itemType.Name.Contains("Shield");
        }

        public static bool IsRing(ItemTypeTable itemType)
        {
            return itemType.Name.Contains("Ring");
        }

        public static bool IsQuiver(ItemTypeTable itemType)
        {
            return itemType.Name.Contains("Quiver");
        }

        public static bool IsBow(ItemTypeTable itemType)
        {
            return ItemGroup.IsSubType(itemType, "GenericBowWeapon");
        }

        public static bool Is2H(ItemTypeTable itemType)
        {
            return ItemGroup.Is2H(itemType);
        }

        #endregion

        public void SetInventoryLocation(int equipmentSlot, int column, int row)
        {
            EquipmentSlot = equipmentSlot;
            InventoryLocation.X = column;
            InventoryLocation.Y = row;
            if (Owner is Player)
            {
                var player = Owner as Player;
                if (!Reveal(player)) player.InGameClient.SendMessage(ACDInventoryPositionMessage(player));
            }
        }

        public void SetNewWorld(World world)
        {
            if (World == world)
                return;

            World = world;
        }

        public void Drop(Player owner, Vector3D position)
        {
            Owner = owner;
            EnterWorld(position);
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {

            player.Inventory.RefreshInventoryToClient();
            var playerAcc = player.InGameClient.BnetClient.Account.GameAccount;
            var stack = Math.Max(1, (int)Attributes[GameAttributes.ItemStackQuantityLo]);
            switch (SNO)
            {
                case ActorSno._tieredlootrunkey_0:
                    playerAcc.BigPortalKey += stack;
                    Destroy();
                    break;
                case ActorSno._crafting_assortedparts_05:
                    playerAcc.CraftItem1 += stack;
                    Destroy();
                    break;

                case ActorSno._crafting_magic_05:
                    playerAcc.CraftItem2 += stack;
                    Destroy();
                    break;

                case ActorSno._crafting_rare_05:
                    playerAcc.CraftItem3 += stack;
                    Destroy();
                    break;

                case ActorSno._crafting_looted_reagent_05:
                    playerAcc.CraftItem4 += stack;
                    Destroy();
                    break;

                case ActorSno._crafting_legendary_05:
                    playerAcc.CraftItem5 += stack;
                    Destroy();
                    break;

                case ActorSno._craftingreagent_legendary_set_borns_x1:
                    playerAcc.HoradricA1Res += stack;
                    Destroy();
                    break;

                case ActorSno._craftingreagent_legendary_set_cains_x1:
                    playerAcc.HoradricA2Res += stack;
                    Destroy();
                    break;

                case ActorSno._craftingreagent_legendary_set_demon_x1:
                    playerAcc.HoradricA3Res += stack;
                    Destroy();
                    break;

                case ActorSno._craftingreagent_legendary_set_hallowed_x1:
                    playerAcc.HoradricA4Res += stack;
                    Destroy();
                    break;

                case ActorSno._craftingreagent_legendary_set_captaincrimsons_x1:
                    playerAcc.HoradricA5Res += stack;
                    Destroy();
                    break;

                case ActorSno._demonorgan_skeletonking_x1:
                    playerAcc.LeorikKey += stack;
                    Destroy();
                    break;

                case ActorSno._demonorgan_ghom_x1:
                    playerAcc.VialofPutridness += stack;
                    Destroy();
                    break;

                case ActorSno._demonorgan_siegebreaker_x1:
                    playerAcc.IdolofTerror += stack;
                    Destroy();
                    break;

                case ActorSno._demonorgan_diablo_x1:
                    playerAcc.HeartofFright += stack;
                    Destroy();
                    break;
                default:
                    player.Inventory.PickUp(this);
                    break;
            }

            player.Inventory.UpdateCurrencies();
        }

        public virtual void OnRequestUse(Player player, Item target, int actionId, WorldPlace worldPlace)
        {
            if (IsPotion(ItemType))
            {
                if (player.Attributes[GameAttributes.Hitpoints_Cur] == player.Attributes[GameAttributes.Hitpoints_Max])
                    return;

                player.World.PowerManager.RunPower(player, 30211);

                return;
            }

            if (IsRecipe(ItemType))
            {
                Logger.Trace("Learning recipe...");
                for (var i = 0; i < 10; i++)
                    if (ItemDefinition.RecipeToGrant[i] != -1)
                        player.LearnRecipe(player.CurrentArtisan, ItemDefinition.RecipeToGrant[i]);
                    else
                        break;

                for (var i = 0; i < 8; i++)
                    if (ItemDefinition.TransmogsToGrant[i] != -1)
                        player.UnlockTransmog(ItemDefinition.TransmogsToGrant[i]);
                    else
                        break;

                if (GBHandle.GBID == 1549850924)
                {
                    player.UnlockTransmog(974107120);
                    return;
                }

                if (Attributes[GameAttributes.ItemStackQuantityLo] <= 1)
                {
                    player.Inventory.DestroyInventoryItem(this);
                }
                else
                {
                    UpdateStackCount(--Attributes[GameAttributes.ItemStackQuantityLo]);
                    Attributes.SendChangedMessage(player.InGameClient);
                }

                return;
            }

            if (SNO == ActorSno._consumable_add_sockets)
            {
                if (target == null || !IsWeapon(target.ItemType) || target.Attributes[GameAttributes.Sockets] > 0)
                    return;

                target.Attributes[GameAttributes.Sockets] = 1;
                SaveAndRefreshToClient(player, target);
                if (Attributes[GameAttributes.ItemStackQuantityLo] <= 1)
                    player.Inventory.DestroyInventoryItem(this);
                else
                {
                    UpdateStackCount(--Attributes[GameAttributes.ItemStackQuantityLo]);
                    Attributes.SendChangedMessage(player.InGameClient);
                }
                return;
            }

            if (SNO == ActorSno._p72_consumable_add_soul_shard_rank)
            {
                if (target == null || !target.ItemDefinition.Name.StartsWith("p72_soulshard_", StringComparison.OrdinalIgnoreCase))
                    return;

                int rank = target.Attributes[GameAttributes.Jewel_Rank];
                if (rank >= 3)
                    return;

                int newRank = rank + 1;
                target.Attributes[GameAttributes.Jewel_Rank] = newRank;
                target.Attributes[GameAttributes.Item_Quality_Level] = 9;
                // Unlock exact PC 2.8.0 GameBalance LegendaryAffixFamily tiers:
                // Rank 1 -> [0] + [1] (Tier1_01 + Tier1_02), Rank 2 -> [2] (Tier2), Rank 3 -> [3] (Tier3).
                var prevOwner = AffixGenerator.OwnerClass;
                AffixGenerator.OwnerClass = player.Toon.Class;
                try
                {
                    var fams = target.ItemDefinition.LegendaryAffixFamily;
                    int[] tierFams = newRank switch
                    {
                        1 => new[] { fams[0], fams[1] },
                        2 => new[] { fams[2] },
                        3 => new[] { fams[3] },
                        _ => Array.Empty<int>()
                    };
                    foreach (var fam in tierFams)
                    {
                        if (fam == -1) continue;
                        var affixHash = AffixGenerator.FindSuitableAffix(target, fam, 70, false);
                        if (affixHash != -1)
                            AffixGenerator.AddAffix(target, affixHash, true);
                        else
                            Logger.Warn("SoulShard {0} rank {1}: no suitable affix found for family {2}.", target.ItemDefinition.Name, newRank, fam);
                    }
                }
                finally { AffixGenerator.OwnerClass = prevOwner; }

                SaveAndRefreshToClient(player, target);
                player.Attributes[GameAttributes.Soul_shards_unlocked] = true;
                player.Attributes.BroadcastChangedIfRevealed();

                if (Attributes[GameAttributes.ItemStackQuantityLo] <= 1)
                    player.Inventory.DestroyInventoryItem(this);
                else
                {
                    UpdateStackCount(--Attributes[GameAttributes.ItemStackQuantityLo]);
                    Attributes.SendChangedMessage(player.InGameClient);
                }
                return;
            }

            if (SNO == ActorSno._p74_consumable_sanctify_legendary_item)
            {
                if (target == null || !CanSanctify(target.ItemType, target.Attributes[GameAttributes.Item_Quality_Level]))
                    return;

                // Upgrade to Primal quality and roll 1 of the 3 real PC 2.8.0 Sanctified_<Class>_01..03 affixes (fam0=1395731226).
                AffixGenerator.UpgradeToPrimal(target);
                AffixGenerator.ApplySanctifiedPower(target, player.Toon.Class);
                target.Attributes[GameAttributes.Item_was_sanctified] = true;
                SaveAndRefreshToClient(player, target);
                player.Attributes[GameAttributes.Sanctified_items_unlocked] = true;
                player.Attributes.BroadcastChangedIfRevealed();

                if (Attributes[GameAttributes.ItemStackQuantityLo] <= 1)
                    player.Inventory.DestroyInventoryItem(this);
                else
                {
                    UpdateStackCount(--Attributes[GameAttributes.ItemStackQuantityLo]);
                    Attributes.SendChangedMessage(player.InGameClient);
                }
                return;
            }

            if (GBHandle.GBID == GameSystem.ChallengeRifts.RewardBagGbid)
            {
                GameSystem.ChallengeRifts.OpenCache(player);
                player.Inventory.DestroyInventoryItem(this);
                return;
            }

            if (IsTreasureBag(ItemType))
            {
                Logger.Warn("Treasure Bag system v0.2");
                var items = new string[1];
                var @base = 0;
                switch (player.Toon.Class)
                {
                    case LoginServer.Toons.ToonClass.Crusader:
                        @base = 2;
                        break;
                    case LoginServer.Toons.ToonClass.DemonHunter:
                        @base = 4;
                        break;
                    case LoginServer.Toons.ToonClass.Monk:
                        @base = 6;
                        break;
                    case LoginServer.Toons.ToonClass.Necromancer:
                        @base = 8;
                        break;
                    case LoginServer.Toons.ToonClass.WitchDoctor:
                        @base = 10;
                        break;
                    case LoginServer.Toons.ToonClass.Wizard:
                        @base = 12;
                        break;
                }

                var it = "";

                #region Balance calculation

                var moneys = D3.Items.CurrencySavedData.CreateBuilder();
                var playerAcc = player.InGameClient.BnetClient.Account.GameAccount;

                var goldData = D3.Items.CurrencyData.CreateBuilder().SetId(0)
                    .SetCount((long)player.Inventory.GetGoldAmount()).Build();
                var bloodShardData = D3.Items.CurrencyData.CreateBuilder().SetId(1)
                    .SetCount(playerAcc.BloodShards).Build();
                var platinumData =
                    D3.Items.CurrencyData.CreateBuilder().SetId(2).SetCount(playerAcc.Platinum).Build();

                var craft1Data = D3.Items.CurrencyData.CreateBuilder().SetId(3)
                    .SetCount(playerAcc.CraftItem1).Build();
                var craft2Data = D3.Items.CurrencyData.CreateBuilder().SetId(4)
                    .SetCount(playerAcc.CraftItem2).Build();
                var craft3Data = D3.Items.CurrencyData.CreateBuilder().SetId(5)
                    .SetCount(playerAcc.CraftItem3).Build();
                var craft4Data = D3.Items.CurrencyData.CreateBuilder().SetId(6)
                    .SetCount(playerAcc.CraftItem4).Build();
                var craft5Data = D3.Items.CurrencyData.CreateBuilder().SetId(7)
                    .SetCount(playerAcc.CraftItem5).Build();

                var horadric1Data = D3.Items.CurrencyData.CreateBuilder().SetId(8)
                    .SetCount(playerAcc.HoradricA1Res).Build();
                var horadric2Data = D3.Items.CurrencyData.CreateBuilder().SetId(9)
                    .SetCount(playerAcc.HoradricA2Res).Build();
                var horadric3Data = D3.Items.CurrencyData.CreateBuilder().SetId(10)
                    .SetCount(playerAcc.HoradricA3Res).Build();
                var horadric4Data = D3.Items.CurrencyData.CreateBuilder().SetId(11)
                    .SetCount(playerAcc.HoradricA4Res).Build();
                var horadric5Data = D3.Items.CurrencyData.CreateBuilder().SetId(12)
                    .SetCount(playerAcc.HoradricA5Res).Build();

                var craft8Data = D3.Items.CurrencyData.CreateBuilder().SetId(13)
                    .SetCount(playerAcc.HeartofFright).Build();
                var craft9Data = D3.Items.CurrencyData.CreateBuilder().SetId(14)
                    .SetCount(playerAcc.VialofPutridness).Build();
                var craft10Data = D3.Items.CurrencyData.CreateBuilder().SetId(15)
                    .SetCount(playerAcc.IdolofTerror).Build();
                var craft11Data = D3.Items.CurrencyData.CreateBuilder().SetId(16)
                    .SetCount(playerAcc.LeorikKey).Build();

                var craft7Data = D3.Items.CurrencyData.CreateBuilder().SetId(20)
                    .SetCount(playerAcc.BigPortalKey).Build();

                D3.Items.CurrencyData[] consumables =
                {
                    goldData, bloodShardData, platinumData, craft1Data, craft2Data, craft3Data, craft4Data, craft5Data,
                    craft7Data, horadric1Data, horadric2Data, horadric3Data, horadric4Data, horadric5Data, craft8Data,
                    craft9Data, craft10Data, craft11Data
                };

                foreach (var consumable in consumables) moneys.AddCurrency(consumable);

                #endregion

                switch (GBHandle.GBID)
                {
                    #region The Gift of Horadric

                    case -1249067449:
                        items = new string[]
                        {
                            "Unique_Helm_Set_15_x1", "Unique_Gloves_Set_15_x1",
                            "Unique_Helm_Set_12_x1", "Unique_Gloves_Set_12_x1",
                            "Unique_Helm_Set_14_x1", "Unique_Gloves_Set_14_x1",
                            "Unique_Helm_Set_11_x1", "Unique_Gloves_Set_11_x1",
                            "P6_Necro_Set_3_Helm", "P6_Necro_Set_3_Gloves",
                            "Unique_Helm_Set_09_x1", "Unique_Gloves_Set_09_x1",
                            "Unique_Helm_Set_06_x1", "Unique_Gloves_Set_06_x1"
                        };
                        switch (player.Toon.Class)
                        {
                            case LoginServer.Toons.ToonClass.Crusader:
                                @base = 2;
                                break;
                            case LoginServer.Toons.ToonClass.DemonHunter:
                                @base = 4;
                                break;
                            case LoginServer.Toons.ToonClass.Monk:
                                @base = 6;
                                break;
                            case LoginServer.Toons.ToonClass.Necromancer:
                                @base = 8;
                                break;
                            case LoginServer.Toons.ToonClass.WitchDoctor:
                                @base = 10;
                                break;
                            case LoginServer.Toons.ToonClass.Wizard:
                                @base = 12;
                                break;
                        }

                        it = items[RandomHelper.Next(@base, @base + 2)];
                        player.Inventory.PickUp(ItemGenerator.Cook(player, it));
                        break;
                    case -1249067448:
                        items = new string[]
                        {
                            "Unique_Shoulder_Set_15_x1", "Unique_Boots_Set_15_x1",
                            "Unique_Shoulder_Set_12_x1", "Unique_Boots_Set_12_x1",
                            "Unique_Shoulder_Set_14_x1", "Unique_Boots_Set_14_x1",
                            "Unique_Shoulder_Set_11_x1", "Unique_Boots_Set_11_x1",
                            "P6_Necro_Set_3_Shoulders", "P6_Necro_Set_3_Boots",
                            "Unique_Shoulder_Set_09_x1", "Unique_Boots_Set_09_x1",
                            "Unique_Shoulder_Set_06_x1", "Unique_Boots_Set_06_x1"
                        };
                        it = items[RandomHelper.Next(@base, @base + 2)];
                        player.Inventory.PickUp(ItemGenerator.Cook(player, it));
                        break;
                    case -1249067447:
                        items = new string[]
                        {
                            "Unique_Chest_Set_15_x1", "Unique_Pants_Set_15_x1",
                            "Unique_Chest_Set_12_x1", "Unique_Pants_Set_12_x1",
                            "Unique_Chest_Set_14_x1", "Unique_Pants_Set_14_x1",
                            "Unique_Chest_Set_11_x1", "Unique_Pants_Set_11_x1",
                            "P6_Necro_Set_3_Chest", "P6_Necro_Set_3_Pants",
                            "Unique_Chest_Set_09_x1", "Unique_Pants_Set_09_x1",
                            "Unique_Chest_Set_06_x1", "Unique_Pants_Set_06_x1"
                        };
                        it = items[RandomHelper.Next(@base, @base + 2)];
                        player.Inventory.PickUp(ItemGenerator.Cook(player, it));
                        break;

                    #endregion

                    #region The Treasure of the Khoradrim

                    case -1575654862:
                        playerAcc.HoradricA1Res += RandomHelper.Next(1, 5);
                        playerAcc.CraftItem4 += RandomHelper.Next(2, 4);
                        horadric1Data = D3.Items.CurrencyData.CreateBuilder().SetId(8).SetCount(playerAcc.HoradricA1Res)
                            .Build();
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(5, 9));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(7, 9));
                        player.World.SpawnGold(player, player, 5000);
                        player.World.SpawnBloodShards(player, player, RandomHelper.Next(10, 25));
                        break;
                    case -1575654861:
                        playerAcc.HoradricA2Res += RandomHelper.Next(1, 5);
                        playerAcc.CraftItem4 += RandomHelper.Next(2, 4);
                        horadric2Data = D3.Items.CurrencyData.CreateBuilder().SetId(9).SetCount(playerAcc.HoradricA2Res)
                            .Build();
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(5, 9));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(7, 9));
                        player.World.SpawnGold(player, player, 5000);
                        player.World.SpawnBloodShards(player, player, RandomHelper.Next(10, 25));
                        break;
                    case -1575654860:
                        playerAcc.HoradricA3Res += RandomHelper.Next(1, 5);
                        playerAcc.CraftItem4 += RandomHelper.Next(2, 4);
                        horadric3Data = D3.Items.CurrencyData.CreateBuilder().SetId(10)
                            .SetCount(playerAcc.HoradricA3Res).Build();
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(5, 9));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(7, 9));
                        player.World.SpawnGold(player, player, 5000);
                        player.World.SpawnBloodShards(player, player, RandomHelper.Next(10, 25));
                        break;
                    case -1575654859:
                        playerAcc.HoradricA4Res += RandomHelper.Next(1, 5);
                        playerAcc.CraftItem4 += RandomHelper.Next(2, 4);
                        horadric4Data = D3.Items.CurrencyData.CreateBuilder().SetId(11)
                            .SetCount(playerAcc.HoradricA4Res).Build();
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(5, 9));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(7, 9));
                        player.World.SpawnGold(player, player, 5000);
                        player.World.SpawnBloodShards(player, player, RandomHelper.Next(10, 25));
                        break;
                    case -1575654858:
                        playerAcc.HoradricA5Res += RandomHelper.Next(1, 5);
                        playerAcc.CraftItem4 += RandomHelper.Next(2, 4);
                        horadric5Data = D3.Items.CurrencyData.CreateBuilder().SetId(12)
                            .SetCount(playerAcc.HoradricA5Res).Build();
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(3, 8));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(5, 9));
                        player.World.SpawnRandomEquip(player, player, RandomHelper.Next(7, 9));
                        player.World.SpawnGold(player, player, 5000);
                        player.World.SpawnBloodShards(player, player, RandomHelper.Next(10, 25));
                        break;

                    #endregion

                    default:
                        Logger.Warn("This treasure bag - not implemented");
                        break;
                }

                player.Inventory.UpdateCurrencies();

                player.Inventory.DestroyInventoryItem(this);
                return;
            }

            if (GBHandle.GBID == 237118774)
            {
                SwitchWingsBuff(player, 208706);
                return;
            }

            if (GBHandle.GBID == -1424453175)
            {
                SwitchWingsBuff(player, 317139);
                return;
            }

            if (GBHandle.GBID == -1736870778)
            {
                SwitchWingsBuff(player, 255336);
                return;
            }

            if (GBHandle.GBID == -1364948604)
            {
                SwitchWingsBuff(player, 378292);
                return;
            }

            if (GBHandle.GBID == -762694428)
            {
                SwitchWingsBuff(player, 375412);
                return;
            }

            if (IsDye(ItemType))
            {
                if (target == null) return;
                target.Attributes[GameAttributes.DyeType] = Attributes[GameAttributes.DyeType];
                target.Attributes.BroadcastChangedIfRevealed();
                target.DBInventory.DyeType = Attributes[GameAttributes.DyeType];

                player.World.Game.GameDbSession.SessionUpdate(target.DBInventory);

                player.Inventory.SendVisualInventory(player);

                player.GrantAchievement(74987243307154);

                var colors = new List<int>(player.Inventory.GetEquippedItems()
                    .Where(i => i.Attributes[GameAttributes.DyeType] > 0)
                    .Select(i => i.Attributes[GameAttributes.DyeType]));
                if (colors.Count >= 6)
                {
                    if (new HashSet<int>(colors).Count == 1)
                        player.GrantAchievement(74987243307156);
                    if (new HashSet<int>(colors).Count >= 6)
                        player.GrantAchievement(74987243307157);
                }

                switch ((uint)GBHandle.GBID)
                {
                    case 4060770506:
                        player.GrantCriteria(74987243311599);
                        break;
                    case 4060770531:
                        player.GrantCriteria(74987243312037);
                        break;
                    case 4060770504:
                        player.GrantCriteria(74987243312038);
                        break;
                    case 4060770500:
                        player.GrantCriteria(74987243312039);
                        break;
                    case 4060770499:
                        player.GrantCriteria(74987243312040);
                        break;
                    case 4060770474:
                        player.GrantCriteria(74987243312041);
                        break;
                    case 4060770505:
                        player.GrantCriteria(74987243312042);
                        break;
                    case 4060770503:
                        player.GrantCriteria(74987243312044);
                        break;
                    case 4060770507:
                        player.GrantCriteria(74987243312045);
                        break;
                    case 4060770469:
                        player.GrantCriteria(74987243312046);
                        break;
                    case 4060770498:
                        player.GrantCriteria(74987243312047);
                        break;
                    case 4060770501:
                        player.GrantCriteria(74987243312048);
                        break;
                    case 4060770471:
                        player.GrantCriteria(74987243312050);
                        break;
                    case 4060770468:
                        player.GrantCriteria(74987243312052);
                        break;
                    case 4060770466:
                        player.GrantCriteria(74987243312053);
                        break;
                    case 4060770502:
                        player.GrantCriteria(74987243312054);
                        break;
                    case 4060770473:
                        player.GrantCriteria(74987243312055);
                        break;
                    default:
                        break;
                }

                if (GBHandle.GBID == 1866876233 || GBHandle.GBID == 1866876234) return;

                if (Attributes[GameAttributes.ItemStackQuantityLo] <= 1)
                {
                    player.Inventory.DestroyInventoryItem(this);
                }
                else
                {
                    UpdateStackCount(--Attributes[GameAttributes.ItemStackQuantityLo]);
                    Attributes.SendChangedMessage(player.InGameClient);
                }

                return;
            }

            Logger.MethodTrace($"gbid {GBHandle.GBID} not implemented");
        }

        private void SwitchWingsBuff(Player player, int powerId)
        {
            if (player.CurrentWingsPowerId != -1 && player.CurrentWingsPowerId != powerId)
            {
                player.Attributes[GameAttributes.Buff_Exclusive_Type_Active, player.CurrentWingsPowerId] = false;
                player.Attributes[GameAttributes.Power_Buff_0_Visual_Effect_None, player.CurrentWingsPowerId] = false;
                player.Attributes[GameAttributes.Buff_Icon_Start_Tick0, player.CurrentWingsPowerId] = 0;
                player.Attributes[GameAttributes.Buff_Icon_End_Tick0, player.CurrentWingsPowerId] = 0;
                player.Attributes[GameAttributes.Buff_Icon_Count0, player.CurrentWingsPowerId] = 0;
                player.CurrentWingsPowerId = -1;
            }

            var activated = player.Attributes[GameAttributes.Buff_Exclusive_Type_Active, powerId] == true;

            player.CurrentWingsPowerId = activated ? -1 : powerId;

            player.Attributes[GameAttributes.Buff_Exclusive_Type_Active, powerId] = !activated;
            player.Attributes[GameAttributes.Power_Buff_0_Visual_Effect_None, powerId] = !activated;
            player.Attributes[GameAttributes.Buff_Icon_Start_Tick0, powerId] = 0;
            player.Attributes[GameAttributes.Buff_Icon_End_Tick0, powerId] = activated ? 0 : 100;
            player.Attributes[GameAttributes.Buff_Icon_Count0, powerId] = activated ? 0 : 1;
            player.Attributes.BroadcastChangedIfRevealed();
            player.Inventory.SendVisualInventory(player);
            var dbToon = player.Toon.DbToon;
            dbToon.WingsActive = player.CurrentWingsPowerId;
            player.World.Game.GameDbSession.SessionUpdate(dbToon);
            return;
        }

        protected override bool OnReveal(Player player)
        {
            if (CurrentState == ItemState.PickingUp && HasWorldLocation)
                return false;

            foreach (var gplayer in player.World.Game.Players.Values)
                if (gplayer.GroundItems.ContainsKey(GlobalID) && gplayer != player)
                    return false;

            if (!base.OnReveal(player))
                return false;

            if (AffixList.Count > 0)
            {
                player.InGameClient.SendMessage(new AffixMessage()
                {
                    ActorID = DynamicID(player),
                    Field1 = Unidentified ? 0x00000002 : 0x00000001,
                    aAffixGBIDs = ClientAffixGbids()
                });
            }

            foreach (var gem in Gems)
                gem.Reveal(player);

            if (RareItemName != null)
                player.InGameClient.SendMessage(new RareItemNameMessage()
                {
                    ann = DynamicID(player),
                    RareItemName = new RareItemName()
                    {
                        Field0 = RareItemName.ItemNameIsPrefix,
                        snoAffixStringList = RareItemName.SnoAffixStringList,
                        AffixStringListIndex = RareItemName.AffixStringListIndex,
                        ItemStringListIndex = RareItemName.ItemStringListIndex
                    }
                });
            return true;
        }

        protected override bool OnUnreveal(Player player)
        {
            if (CurrentState == ItemState.PickingUp)
                return false;

            foreach (var gem in Gems)
                gem.Unreveal(player);

            return base.OnUnreveal(player);
        }

        private bool ZPositionCorrected = false;

        public override void OnPlayerApproaching(Player player)
        {
            if (PowerMath.Distance2D(player.Position, Position) < 3f && !ZPositionCorrected)
            {
                foreach (var gplayer in player.World.Game.Players.Values)
                    if (gplayer.GroundItems.ContainsKey(GlobalID) && gplayer != player)
                        return;

                ZPositionCorrected = true;
                Teleport(new Vector3D(Position.X, Position.Y, player.Position.Z));
            }
        }
    }

    public enum ItemState
    {
        Normal,
        PickingUp,
        Dropping
    }
}
