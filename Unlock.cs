using System.Collections.Generic;
using Archipelago.MultiClient.Net.Colors;
using UnityEngine;

namespace RainWorldRandomizer
{
    public class Unlock
    {
        public struct Item
        {
            public string name;
            public string id;
            public ExtEnumBase type;

            public Item(string name, string id, ExtEnumBase type)
            {
                this.name = name;
                this.id = id;
                this.type = type;
            }

            public Item(string name, ExtEnumBase type)
            {
                this.name = name;
                this.id = type.value;
                this.type = type;
            }
        }

        public enum Importance
        {
            Progression,
            Useful,
            Filler,
            Trap
        }

        public static Dictionary<string, string> ReadableItemNames = new()
        {
            { "NHSSwarmer", "Slag Keys" },
            { "Red_stomach", "Hunter's Pearl" },
            { "DataPearl", "Pearl" },
            { "ScavengerBomb", "Bomb" },
            { "PuffBall", "Spore Puff" },
            { "BubbleGrass", "Bubble Weed" },
            { "KarmaFlower", "Karma Flower" },
            { "VultureMask", "Vulture Mask" },
            { "BackSpear", "Back Spear" },
            { "DualWielding", "Dual Wielding" },
            { "ExplosionResistance", "Explosion Resistance" },
            { "ExplosiveParry", "Explosive Parry" },
            { "ExplosiveJump", "Explosive Jump" },
            { "ItemCrafting", "Item Crafting" },
        };

        public string ID { get; set; }
        public Item? item;
        public UnlockType Type { get; private set; }
        public Importance importance = Importance.Filler;
        public bool IsGiven { get; private set; }

        public class UnlockType(string value, bool register = false) : ExtEnum<UnlockType>(value, register)
        {
            public static readonly UnlockType Gate = new("Gate", true);
            public static readonly UnlockType Warp = new("Warp", true);
            public static readonly UnlockType Token = new("Token", true);
            public static readonly UnlockType Karma = new("Karma", true);
            public static readonly UnlockType Ripple = new("Ripple", true);
            public static readonly UnlockType Glow = new("Neuron_Glow", true);
            public static readonly UnlockType Mark = new("The_Mark", true);
            public static readonly UnlockType Item = new("Item", true);
            public static readonly UnlockType ItemPearl = new("ItemPearl", true);
            public static readonly UnlockType Trap = new("Trap", true);
            public static readonly UnlockType DamageUpgrade = new("DamageUpgrade", true);
            public static readonly UnlockType HunterCycles = new("HunterCycles", true);
            public static readonly UnlockType ExpeditionPerk = new("ExpeditionPerk", true);
            public static readonly UnlockType IdDrone = new("IdDrone", true);
            public static readonly UnlockType DisconnectFP = new("DisconnectFP", true);
            public static readonly UnlockType LongerCycles = new("Longer_Cycles", true);
            public static readonly UnlockType DisconnectPebbles = new("Disconnect_Pebbles", true);
            public static readonly UnlockType RewriteSpearPearl = new("RewriteSpearPearl", true);
            public static readonly UnlockType DialWarp = new("Dial_Warp", true);
            public static readonly UnlockType WeaverIncrement = new("Weaver_Increment", true);
        }

        public Unlock(UnlockType type, string ID, bool isGiven = false, Importance importance = Importance.Filler)
        {
            this.ID = ID;
            Type = type;
            IsGiven = isGiven;
            this.importance = importance;

            if (type == UnlockType.Item || type == UnlockType.ItemPearl)
            {
                item = IDToItem(ID, type == UnlockType.ItemPearl);
            }
        }

        public Unlock(UnlockType type, Item item, bool isGiven = false, Importance importance = Importance.Filler)
        {
            this.ID = item.id;
            this.item = item;
            this.Type = type;
            IsGiven = isGiven;
            this.importance = importance;
        }

        public void GiveUnlock()
        {
            if (IsGiven) return;

            IsGiven = true;

            switch (Type.value)
            {
                case "Gate":
                    Plugin.RandoManager.OpenGate(ID);
                    break;
                case "Warp":
                    Plugin.RandoManager.CollectedStaticKeys.Add(ID);
                    break;
                case "Token":
                    Plugin.RandoManager.AwardPassageToken(new WinState.EndgameID(ID));
                    break;
                case "Karma":
                    Plugin.RandoManager.IncreaseKarma();
                    break;
                case "Ripple":
                    Plugin.RandoManager.IncreaseRipple();
                    break;
                case "Neuron_Glow":
                    Plugin.Singleton.Game.GetStorySession.saveState.theGlow = true;
                    Plugin.RandoManager.GivenNeuronGlow = true;
                    break;
                case "The_Mark":
                    Plugin.Singleton.Game.GetStorySession.saveState.deathPersistentSaveData.theMark = true;
                    Plugin.RandoManager.GivenMark = true;
                    break;
                case "Item":
                    if (item != null)
                    {
                        Plugin.RandoManager.itemDeliveryQueue.Enqueue((Item)item);
                        Plugin.RandoManager.lastItemDeliveryQueue.Enqueue((Item)item);
                    }
                    else
                    {
                        Plugin.RandoManager.itemDeliveryQueue.Enqueue(IDToItem(ID));
                        Plugin.RandoManager.lastItemDeliveryQueue.Enqueue(IDToItem(ID));
                        item = IDToItem(ID);
                    }

                    break;
                case "ItemPearl":
                    if (item != null)
                    {
                        Plugin.RandoManager.itemDeliveryQueue.Enqueue((Item)item);
                        Plugin.RandoManager.lastItemDeliveryQueue.Enqueue((Item)item);
                    }
                    else
                    {
                        Plugin.RandoManager.itemDeliveryQueue.Enqueue(IDToItem(ID, true));
                        Plugin.RandoManager.lastItemDeliveryQueue.Enqueue(IDToItem(ID, true));
                        item = IDToItem(ID, true);
                    }

                    break;
                case "Trap":
                    TrapsHandler.EnqueueTrap(ID);
                    break;
                case "DamageUpgrade":
                    Plugin.RandoManager.NumDamageUpgrades++;
                    break;
                case "HunterCycles":
                    Plugin.RandoManager.HunterBonusCyclesGiven++;
                    break;
                case "ExpeditionPerk":
                    Plugin.RandoManager.GrantExpeditionPerk(ID);
                    break;
                case "IdDrone":
                    Plugin.Singleton.Game.GetStorySession.saveState.hasRobo = true;
                    Plugin.RandoManager.GivenRobo = true;
                    break;
                case "DisconnectFP":
                    Plugin.Singleton.Game.GetStorySession.saveState.miscWorldSaveData.pebblesEnergyTaken = true;
                    Plugin.RandoManager.GivenPebblesOff = true;
                    Plugin.RandoManager.GivenLongerCycles = true;
                    break;
                case "Longer_Cycles":
                    Plugin.RandoManager.GivenLongerCycles = true;
                    break;
                case "Disable_Pebbles":
                    Plugin.Singleton.Game.GetStorySession.saveState.miscWorldSaveData.pebblesEnergyTaken = true;
                    Plugin.RandoManager.GivenPebblesOff = true;
                    break;
                case "RewriteSpearPearl":
                    Plugin.Singleton.Game.GetStorySession.saveState.miscWorldSaveData.smPearlTagged = true;
                    Plugin.RandoManager.GivenSpearPearlRewrite = true;
                    break;
                case "Dial_Warp":
                    Plugin.RandoManager.GivenRippleEggWarp = true;
                    if (Plugin.Singleton.Game?.GetStorySession?.saveState is not null)
                        Plugin.Singleton.Game.GetStorySession.saveState.miscWorldSaveData.hasRippleEggWarpAbility =
                            true;
                    break;
                case "Weaver_Increment":
                    Plugin.RandoManager.WeaverIncrements++;
                    break;
            }
        }

        public string InternalID()
        {
            return Type.value switch
            {
                "Item" => $"Object-{ID}",
                "ItemPearl" => $"PearlObject-{ID}",
                "Warp" => $"Warp-{ID}", // passages, The_Mark, ExplosiveJump
                "Neuron_Glow" => "Neuron Glow",
                "The_Mark" => "The Mark",
                "Token" => $"Passage-{ID}",
                "ExpeditionPerk" => $"Exp-{ID}",
                _ => ID
            };
        }

        public override string ToString()
        {
            return Type.value switch
            {
                "Gate" => Plugin.GateToShortString(ID, Plugin.RandoManager.currentSlugcat),
                "Token" => ID,
                "Karma" => "Karma Increase",
                "Neuron_Glow" => "Neuron Glow",
                "The_Mark" => "The Mark",
                "Item" => item.Value.name,
                "Trap" => ID.Substring(5),
                "HunterCycles" => $"+{(ModManager.MMF ? MoreSlugcats.MMF.cfgHunterBonusCycles.Value : "5")} Cycles",
                "ExpeditionPerk" => ReadableItemNames.TryGetValue(ID, out string val) ? val : ID,
                "DamageUpgrade" => "+10% Damage",
                "IdDrone" => "Citizen ID Drone",
                "DisconnectFP" or "Disconnect_Pebbles" => "Disconnect Pebbles",
                "Longer_Cycles" => "Longer Cycles",
                _ => ID
            };
        }

        public Color Color()
        {
            return importance switch
            {
                Importance.Progression => ArchipelagoConnection.palette[PaletteColor.Magenta],
                Importance.Useful => new Color(0.2f, 0.3f, 1f),
                Importance.Filler => ArchipelagoConnection.palette[PaletteColor.Cyan],
                Importance.Trap => ArchipelagoConnection.palette[PaletteColor.Red],
                _ => UnityEngine.Color.white
            };
        }

        public static string IDToString(string item)
        {
            return ReadableItemNames.TryGetValue(item, out string name) ? name : item;
        }

        public static Item IDToItem(string id, bool isPearl = false)
        {
            if (isPearl)
                return new Item(IDToString(id), new DataPearl.AbstractDataPearl.DataPearlType(id));

            return id switch
            {
                "FireSpear" or "ExplosiveSpear" => new Item("Explosive Spear", id,
                    AbstractPhysicalObject.AbstractObjectType.Spear),
                "ElectricSpear" => new Item("Electric Spear", id, AbstractPhysicalObject.AbstractObjectType.Spear),
                "PoisonSpear" => new Item("Poison Spear", id, AbstractPhysicalObject.AbstractObjectType.Spear),
                "HellSpear" => new Item("Hell Spear", id, AbstractPhysicalObject.AbstractObjectType.Spear),
                "RotFruit" => new Item("Rot Fruit", id, AbstractPhysicalObject.AbstractObjectType.DangleFruit),
                _ => new Item(IDToString(id), new AbstractPhysicalObject.AbstractObjectType(id))
            };
        }

        public static string ItemToEncodedIcon(Item item)
        {
            return ExtEnumBase.TryParse(typeof(MultiplayerUnlocks.SandboxUnlockID), item.id, true, out _)
                ? $"Icon{{{item.id}}}"
                : IDToString(item.name);
        }
    }
}