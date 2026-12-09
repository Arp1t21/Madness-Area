using Godot;
using System;
using System.Collections.Generic;

public class ShopOffer
{
	public string Id;
	public string Category;
	public string Title;
	public string Description;
	public int BaseCost;
	public Color AccentColor;
	public string IconPath = null;
	public bool IsPurchased = false;
	public bool IsFreeDraftOffer = false;
	public bool RequiresWeaponChoice = false;
	public Func<Player, bool> CanPurchase = null;
	public Func<Player, string> UnavailableReason = null;
	public Func<WeaponData, bool> IsWeaponCompatible = null;
	public Func<Player, Level, SupplyAltar, string> OnPurchase;
	public Func<Player, int, WeaponData, string> OnWeaponPurchase;

	public string GetEffectiveIconPath()
	{
		if (!string.IsNullOrEmpty(IconPath) && ResourceLoader.Exists(IconPath))
		{
			return IconPath;
		}
		string relicPath = DungeonVisuals.GetRelicIconPath(Id);
		if (!string.IsNullOrEmpty(relicPath) && ResourceLoader.Exists(relicPath))
		{
			return relicPath;
		}
		string lowerId = Id != null ? Id.ToLowerInvariant() : "";
		if (lowerId == "global_weapon_dmg") return "res://assets/ui/shop_icons/dmg_upgrade.png";
		if (lowerId == "stat_hp_regen") return "res://assets/ui/shop_icons/hp_regen.png";
		if (lowerId == "stat_max_mana") return "res://assets/ui/shop_icons/max_mana.png";
		if (lowerId == "stat_max_hp") return "res://assets/ui/shop_icons/max_hp.png";
		if (lowerId == "stat_mana_regen") return "res://assets/ui/shop_icons/mana_regen.png";
		if (lowerId == "stat_move_speed") return "res://assets/ui/shop_icons/move_speed.png";
		if (lowerId == "stat_fury_draught") return "res://assets/ui/shop_icons/fury_draught.png";
		if (lowerId == "consumable_heal_boost") return "res://assets/ui/shop_icons/crimson_elixir.png";
		if (lowerId == "stat_mana_harmony") return "res://assets/ui/shop_icons/mana_harmony.png";
		if (lowerId == "ability_skill_point" || lowerId == "ability_cooldown") return "res://assets/ui/shop_icons/skill_point.png";
		if (lowerId == "ability_1_level" || lowerId == "ability_1_power") return "res://assets/ui/shop_icons/ability_q.png";
		if (lowerId == "ability_2_level" || lowerId == "ability_2_power") return "res://assets/ui/shop_icons/ability_v.png";
		if (lowerId.StartsWith("armory", StringComparison.Ordinal)) return "res://assets/ui/shop_icons/armory.png";
		if (lowerId == "single_extended_mag") return "res://assets/ui/shop_icons/extended_mag.png";
		if (lowerId == "single_quickloader") return "res://assets/ui/shop_icons/quickloader.png";
		if (lowerId == "single_mana_reduction") return "res://assets/ui/shop_icons/mana_reduction.png";
		if (lowerId == "single_sharpened_core") return "res://assets/ui/shop_icons/sharpened_core.png";
		if (lowerId == "single_impact_core") return "res://assets/ui/shop_icons/impact_core.png";
		if (lowerId == "single_feather_grip") return "res://assets/ui/shop_icons/feather_grip.png";
		if (lowerId == "single_piercing") return "res://assets/ui/shop_icons/piercing.png";
		if (lowerId == "single_multishot") return "res://assets/ui/shop_icons/multishot.png";
		if (lowerId == "single_velocity_core") return "res://assets/ui/shop_icons/velocity_core.png";
		if (lowerId == "single_cleave_edge") return "res://assets/ui/shop_icons/cleave_edge.png";

		string path = $"res://assets/ui/shop_icons/{lowerId}.png";
		if (ResourceLoader.Exists(path))
		{
			return path;
		}
		if (GameLogic.FindRelic(Id) != null)
		{
			return "";
		}
		return "res://assets/ui/shop_icons/default.png";
	}

	public int GetEffectiveCost(Player player, int levelIndex)
	{
		if (IsFreeDraftOffer || BaseCost <= 0) return 0;
		int boughtCount = player != null ? player.GetShopPurchaseCount(Id) : 0;
		return GameLogic.CalculateShopOfferCost(BaseCost, levelIndex, boughtCount);
	}
}

public partial class SupplyAltar : Area2D, IInteractable
{
	private Label _promptLabel;
	private Sprite2D _sprite;
	private Texture2D _closedTex;
	private Texture2D _openTex;
	private Level _level;
	private SupplyShopOverlay _activeShop;

	public List<ShopOffer> RolledOffers { get; private set; } = new List<ShopOffer>();
	public List<ShopOffer> MilestoneRelicOffers { get; private set; } = new List<ShopOffer>();
	public bool HasClaimedMilestoneRelic { get; set; } = false;
	public bool HasPurchased => RolledOffers.Count > 0 && RolledOffers.TrueForAll(o => o.IsPurchased);

	private static readonly string[] AllShopWeapons = new[]
	{
		"res://data/weapons/katana.tres",
		"res://data/weapons/double_axe.tres",
		"res://data/weapons/greatsword.tres",
		"res://data/weapons/knight_sword.tres",
		"res://data/weapons/hunter_bow.tres",
		"res://data/weapons/auto_rifle.tres",
		"res://data/weapons/shotgun.tres",
		"res://data/weapons/revolver.tres",
		"res://data/weapons/dagger.tres",
		"res://data/weapons/magic_staff.tres",
		"res://data/weapons/laser_cannon.tres"
	};

	public void Setup(Level level)
	{
		_level = level;
		Name = "SupplyAltar";
		Scale = Vector2.One;
		CollisionLayer = 0;
		CollisionMask = 16; // Слой 5 (Area2DPickWeapon игрока)

		var collision = new CollisionShape2D();
		var circle = new CircleShape2D();
		circle.Radius = 18.0f;
		collision.Shape = circle;
		AddChild(collision);

		_closedTex = GD.Load<Texture2D>("res://assets/objects/closed_chest.png");
		_openTex = GD.Load<Texture2D>("res://assets/objects/open_chest.png");

		DungeonVisuals.AttachGroundShadow(this, new Vector2(0, 1), new Vector2(0.72f, 0.56f), 0.58f);
		var aura = DungeonVisuals.CreateRuneAura(16.0f, new Color(1.0f, 0.82f, 0.28f, 0.72f), 6, -1);
		aura.Position = new Vector2(0, -1);
		AddChild(aura);

		_sprite = new Sprite2D();
		_sprite.Texture = _closedTex;
		_sprite.Position = new Vector2(0, -6);
		AddChild(_sprite);

		// Золотое свечение вокруг магазина
		var gradTex = GameResourceCache.GetRadialGlowTexture(
			new Color(1f, 0.9f, 0.4f, 0.95f),
			Colors.Transparent,
			1.0f,
			72,
			new Vector2(0.85f, 0.85f));
		GameResourceCache.CreateGlowLight(
			this,
			"ShopGlow",
			Vector2.Zero,
			new Color(1.0f, 0.85f, 0.35f, 0.95f),
			1.0f,
			gradTex,
			shadowEnabled: false);

		_promptLabel = new Label
		{
			Text = "[E] Supply Shop",
			Visible = false
		};
		DungeonVisuals.StyleWorldPromptLabel(_promptLabel, DungeonVisuals.BrassGold, -25.0f);
		AddChild(_promptLabel);

		RollFourRandomOffers();
		UpdatePromptText();

		AreaEntered += OnAreaEntered;
		AreaExited += OnAreaExited;
	}

	private static string GetRelicIconPath(string relicId) =>
		DungeonVisuals.GetRelicIconPath(relicId) ?? "res://assets/ui/shop_icons/skill_point.png";

	private static ShopOffer CreateRelicOffer(GameLogic.RelicDefinition relic, bool isFreeDraft)
	{
		Color accent = new Color(
			((relic.AccentHex >> 16) & 0xFF) / 255.0f,
			((relic.AccentHex >> 8) & 0xFF) / 255.0f,
			(relic.AccentHex & 0xFF) / 255.0f,
			1.0f);

		return new ShopOffer
		{
			Id = relic.Id,
			Category = isFreeDraft ? "MILESTONE RELIC" : "PASSIVE RELIC",
			Title = relic.Name.ToUpper(),
			Description = relic.Description,
			BaseCost = isFreeDraft ? 0 : relic.ShopCost,
			IsFreeDraftOffer = isFreeDraft,
			AccentColor = accent,
			IconPath = GetRelicIconPath(relic.Id),
			CanPurchase = p => p != null && !p.HasRelic(relic.Id),
			UnavailableReason = _ => "[OWNED]",
			OnPurchase = (p, lvl, alt) =>
			{
				p.AddRelic(relic.Id);
				if (isFreeDraft && alt != null)
				{
					alt.HasClaimedMilestoneRelic = true;
				}
				return $"RELIC ACQUIRED: {relic.Name.ToUpper()}!";
			}
		};
	}

	public void EnsureMilestoneRelicsRolled(Player player)
	{
		if (HasClaimedMilestoneRelic) return;
		int floor = _level != null ? _level.CurrentLevelIndex : 1;
		if (!GameLogic.IsMilestoneRelicFloor(floor)) return;
		if (MilestoneRelicOffers.Count > 0) return;

		var shopRng = new RandomNumberGenerator();
		ulong baseSeed = _level != null ? _level.CurrentFloorSeedValue : 0UL;
		shopRng.Seed = baseSeed != 0UL ? (baseSeed ^ ((ulong)floor * 0x9E3779B97F4A7C15UL)) : (((ulong)GD.Randi() << 32) | GD.Randi());
		var picks = GameLogic.PickRelicChoices(player?.GetRelicIdsList(), n => shopRng.RandiRange(0, Math.Max(0, n - 1)), 3);
		foreach (var relic in picks)
		{
			MilestoneRelicOffers.Add(CreateRelicOffer(relic, isFreeDraft: true));
		}
		if (MilestoneRelicOffers.Count == 0)
		{
			HasClaimedMilestoneRelic = true;
		}
	}

	private void RollFourRandomOffers()
	{
		var shopRng = new RandomNumberGenerator();
		ulong baseSeed = _level != null ? _level.CurrentFloorSeedValue : 0UL;
		int floor = _level != null ? _level.CurrentLevelIndex : 1;
		shopRng.Seed = baseSeed != 0UL ? (baseSeed ^ ((ulong)floor * 0xBF58476D1CE4E5B9UL)) : (((ulong)GD.Randi() << 32) | GD.Randi());

		string rolledWeaponPath = AllShopWeapons[shopRng.RandiRange(0, AllShopWeapons.Length - 1)];
		string weaponDisplayName = System.IO.Path.GetFileNameWithoutExtension(rolledWeaponPath).Replace("_", " ").ToUpper();

		var generalPool = new List<ShopOffer>
		{
			new ShopOffer
			{
				Id = "STAT_HP_REGEN",
				Category = "PERMANENT STAT",
				Title = "RING OF REGENERATION",
				Description = "+0.25 HP Regen Forever (during waves)",
				BaseCost = 11,
				AccentColor = new Color(0.35f, 0.95f, 0.45f),
				IconPath = "res://assets/ui/shop_icons/hp_regen.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusHealthRegen += 0.25f;
					return $"Permanent +0.25 HP Regen! (Now {p.HealthRegenEffective:0.##}/s)";
				}
			},
			new ShopOffer
			{
				Id = "STAT_MAX_MANA",
				Category = "PERMANENT STAT",
				Title = "ARCANE MANA VESSEL",
				Description = "+50 Max Mana Forever & restores +50 Mana",
				BaseCost = 10,
				AccentColor = new Color(0.35f, 0.72f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/max_mana.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusMaxMana += 50.0f;
					p.CurrentMana = Mathf.Min(p.MaxManaEffective, p.CurrentMana + 50.0f);
					return $"Permanent +50 Max Mana! (Now {(int)p.MaxManaEffective} MP)";
				}
			},
			new ShopOffer
			{
				Id = "STAT_MAX_HP",
				Category = "PERMANENT STAT",
				Title = "TITAN HEARTSTONE",
				Description = "+25 Max HP Forever & heals +25 HP",
				BaseCost = 10,
				AccentColor = new Color(1.0f, 0.42f, 0.42f),
				IconPath = "res://assets/ui/shop_icons/max_hp.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusMaxHealth += 25.0f;
					p.CurrentHealth = Mathf.Min(p.MaxHealthEffective, p.CurrentHealth + 25.0f);
					return $"Permanent +25 Max HP! (Now {(int)p.MaxHealthEffective} HP)";
				}
			},
			new ShopOffer
			{
				Id = "STAT_MANA_REGEN",
				Category = "PERMANENT STAT",
				Title = "AETHER SPRING",
				Description = "+1 Mana Regen Forever (during waves)",
				BaseCost = 11,
				AccentColor = new Color(0.45f, 0.85f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/mana_regen.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusManaRegen += 1.0f;
					return $"Permanent +1 Mana Regen! (Now {p.ManaRegenEffective:0.#}/s)";
				}
			},
			new ShopOffer
			{
				Id = "STAT_MOVE_SPEED",
				Category = "PERMANENT STAT",
				Title = "WINDRUNNER GREAVES",
				Description = "+10 Move Speed Forever",
				BaseCost = 12,
				AccentColor = new Color(0.55f, 1.0f, 0.8f),
				IconPath = "res://assets/ui/shop_icons/move_speed.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusMoveSpeed += 10.0f;
					return "Permanent +10 Move Speed!";
				}
			},
			new ShopOffer
			{
				Id = "GLOBAL_WEAPON_DMG",
				Category = "ITEM UPGRADE",
				Title = "MASTERWORK WHETSTONE",
				Description = "+10% All Weapon Damage Forever",
				BaseCost = 15,
				AccentColor = new Color(1.0f, 0.72f, 0.25f),
				IconPath = "res://assets/ui/shop_icons/dmg_upgrade.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.WeaponDamageMultiplier += 0.10f;
					return $"All Weapon Damage increased to {(int)Mathf.Round(p.WeaponDamageMultiplier * 100)}%!";
				}
			},
			new ShopOffer
			{
				Id = "STAT_FURY_DRAUGHT",
				Category = "PERMANENT STAT",
				Title = "BERSERKER'S DRAUGHT",
				Description = "+7% All Weapon Damage & +6 Move Speed Forever",
				BaseCost = 14,
				AccentColor = new Color(1.0f, 0.48f, 0.28f),
				IconPath = "res://assets/ui/shop_icons/fury_draught.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.WeaponDamageMultiplier += 0.07f;
					p.BonusMoveSpeed += 6.0f;
					return $"All Damage {(int)Mathf.Round(p.WeaponDamageMultiplier * 100)}% & +6 Move Speed!";
				}
			},
			new ShopOffer
			{
				Id = "CONSUMABLE_HEAL_BOOST",
				Category = "PERMANENT STAT",
				Title = "CRIMSON ELIXIR",
				Description = "+15 Max HP Forever & heals 20% of new Max HP",
				BaseCost = 11,
				AccentColor = new Color(0.95f, 0.30f, 0.45f),
				IconPath = "res://assets/ui/shop_icons/crimson_elixir.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusMaxHealth += 15.0f;
					float heal = p.MaxHealthEffective * 0.20f;
					p.CurrentHealth = Mathf.Min(p.MaxHealthEffective, p.CurrentHealth + heal);
					return $"Gained +15 Max HP & healed {(int)heal} HP!";
				}
			},
			new ShopOffer
			{
				Id = "STAT_MANA_HARMONY",
				Category = "PERMANENT STAT",
				Title = "AETHERIC HARMONY",
				Description = "+30 Max Mana & +0.5 Mana Regen Forever",
				BaseCost = 12,
				AccentColor = new Color(0.42f, 0.78f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/mana_harmony.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.BonusMaxMana += 30.0f;
					p.BonusManaRegen += 0.5f;
					p.CurrentMana = Mathf.Min(p.MaxManaEffective, p.CurrentMana + 30.0f);
					return "+30 Max Mana & +0.5 Mana Regen Forever!";
				}
			},
			new ShopOffer
			{
				Id = "ABILITY_COOLDOWN",
				Category = "HERO ABILITY",
				Title = "CHRONO GRIMOIRE",
				Description = "-12% Cooldown for all Hero Abilities [Q] & [V]",
				BaseCost = 15,
				AccentColor = new Color(0.82f, 0.52f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/skill_point.png",
				CanPurchase = (p) => p != null && (p.Ability1CooldownScale > 0.355f || p.Ability2CooldownScale > 0.355f),
				UnavailableReason = (_) => "[MIN COOLDOWN CAP]",
				OnPurchase = (p, lvl, alt) =>
				{
					p.Ability1CooldownScale = Mathf.Max(0.35f, p.Ability1CooldownScale * 0.88f);
					p.Ability2CooldownScale = Mathf.Max(0.35f, p.Ability2CooldownScale * 0.88f);
					var hud = GetTree().GetFirstNodeInGroup("HUD") as HUD;
					hud?.UpdateAbilitiesUI();
					return $"All Ability Cooldowns reduced! ([Q] {p.GetAbility1CooldownMax():0.#}s / [V] {p.GetAbility2CooldownMax():0.#}s)";
				}
			},
			new ShopOffer
			{
				Id = "ABILITY_1_POWER",
				Category = "HERO ABILITY",
				Title = "GRIMOIRE OF FLAME [Q]",
				Description = "+22% Damage & +18% Explosion Radius for Fireball [Q]",
				BaseCost = 15,
				AccentColor = new Color(1.0f, 0.52f, 0.22f),
				IconPath = "res://assets/ui/shop_icons/ability_q.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.Ability1DamageMultiplier += 0.22f;
					p.Ability1RadiusMultiplier += 0.18f;
					var hud = GetTree().GetFirstNodeInGroup("HUD") as HUD;
					hud?.UpdateAbilitiesUI();
					int shownRadiusPct = Mathf.Min(250, (int)Mathf.Round(p.Ability1RadiusMultiplier * 100));
					return $"Fireball [Q]: {(int)Mathf.Round(p.Ability1DamageMultiplier * 100)}% DMG & {shownRadiusPct}% Radius!";
				}
			},
			new ShopOffer
			{
				Id = "ABILITY_2_POWER",
				Category = "HERO ABILITY",
				Title = "RUNE OF THE AEGIS [V]",
				Description = "-10% Cooldown, +25% Pulse Damage & +20% Pulse Radius for [V]",
				BaseCost = 15,
				AccentColor = new Color(0.35f, 0.88f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/ability_v.png",
				OnPurchase = (p, lvl, alt) =>
				{
					p.Ability2CooldownScale = Mathf.Max(0.35f, p.Ability2CooldownScale * 0.90f);
					p.Ability2DamageMultiplier += 0.25f;
					p.Ability2RadiusMultiplier += 0.20f;
					var hud = GetTree().GetFirstNodeInGroup("HUD") as HUD;
					hud?.UpdateAbilitiesUI();
					int shownRadiusPct = Mathf.Min(250, (int)Mathf.Round(p.Ability2RadiusMultiplier * 100));
					return $"Aegis Dash [V]: {p.GetAbility2CooldownMax():0.#}s CD, {(int)Mathf.Round(p.Ability2DamageMultiplier * 100)}% DMG & {shownRadiusPct}% Radius!";
				}
			},
			new ShopOffer
			{
				Id = $"ARMORY_{weaponDisplayName}",
				Category = "WEAPON",
				Title = $"ARMORY: {weaponDisplayName}",
				Description = $"Spawns {weaponDisplayName} next to the shop",
				BaseCost = 13,
				AccentColor = new Color(1.0f, 0.88f, 0.32f),
				IconPath = "res://assets/ui/shop_icons/armory.png",
				OnPurchase = (p, lvl, alt) =>
				{
					Vector2 dropPos = alt != null ? alt.GlobalPosition + new Vector2(0, 42) : p.GlobalPosition;
					lvl?.RequestSpawnWeaponPickup(dropPos, rolledWeaponPath);
					return $"Dropped {weaponDisplayName} next to the shop!";
				}
			}
		};

		var singleWeaponPool = new List<ShopOffer>
		{
			new ShopOffer
			{
				Id = "SINGLE_EXTENDED_MAG",
				Category = "SINGLE WEAPON",
				Title = "EXTENDED MAGAZINE",
				Description = "+5 Max Ammo in Magazine for 1 chosen weapon",
				BaseCost = 11,
				AccentColor = new Color(1.0f, 0.78f, 0.32f),
				IconPath = "res://assets/ui/shop_icons/extended_mag.png",
				RequiresWeaponChoice = true,
				IsWeaponCompatible = (w) => w != null && w.UsesAmmo,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_EXTENDED_MAG", out int bonusAmmo);
					p.WeaponSlots[slotIdx]?.AddBonusAmmo(bonusAmmo);
					return $"{w.WeaponName.ToUpper()}: +5 Max Ammo (Now {w.MaxAmmo})!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_QUICKLOADER",
				Category = "SINGLE WEAPON",
				Title = "QUICKLOADER MECHANISM",
				Description = "-10% Reload & -9% Attack Cooldown for 1 chosen weapon",
				BaseCost = 12,
				AccentColor = new Color(0.45f, 0.95f, 0.75f),
				IconPath = "res://assets/ui/shop_icons/quickloader.png",
				RequiresWeaponChoice = true,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_QUICKLOADER", out _);
					p.WeaponSlots[slotIdx]?.ApplyWeaponSettings();
					return $"{w.WeaponName.ToUpper()}: -10% Reload & -9% Cooldown!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_MANA_REDUCTION",
				Category = "SINGLE WEAPON",
				Title = "ARCANE CONDUCTOR",
				Description = "-20% Mana Cost for 1 chosen weapon",
				BaseCost = 11,
				AccentColor = new Color(0.42f, 0.75f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/mana_reduction.png",
				RequiresWeaponChoice = true,
				IsWeaponCompatible = (w) => w != null && w.ManaCost > 0.01f,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_MANA_REDUCTION", out _);
					return $"{w.WeaponName.ToUpper()}: Mana Cost reduced to {w.ManaCost:0.#}!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_SHARPENED_CORE",
				Category = "SINGLE WEAPON",
				Title = "SHARPENED WEAPON CORE",
				Description = "+17% Base Damage for 1 chosen weapon",
				BaseCost = 13,
				AccentColor = new Color(1.0f, 0.55f, 0.35f),
				IconPath = "res://assets/ui/shop_icons/sharpened_core.png",
				RequiresWeaponChoice = true,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_SHARPENED_CORE", out _);
					return $"{w.WeaponName.ToUpper()}: Base Damage increased to {w.Damage}!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_IMPACT_CORE",
				Category = "SINGLE WEAPON",
				Title = "HEAVY IMPACT CORE",
				Description = "+25% Knockback & -7% Attack Cooldown for 1 chosen weapon",
				BaseCost = 11,
				AccentColor = new Color(0.95f, 0.65f, 0.95f),
				IconPath = "res://assets/ui/shop_icons/impact_core.png",
				RequiresWeaponChoice = true,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_IMPACT_CORE", out _);
					p.WeaponSlots[slotIdx]?.ApplyWeaponSettings();
					return $"{w.WeaponName.ToUpper()}: +25% Knockback & -7% Cooldown!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_FEATHER_GRIP",
				Category = "SINGLE WEAPON",
				Title = "FEATHERWEIGHT GRIP",
				Description = "-12% Attack Cooldown (faster attacks) for 1 chosen weapon",
				BaseCost = 13,
				AccentColor = new Color(0.55f, 1.0f, 0.85f),
				IconPath = "res://assets/ui/shop_icons/feather_grip.png",
				RequiresWeaponChoice = true,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_FEATHER_GRIP", out _);
					p.WeaponSlots[slotIdx]?.ApplyWeaponSettings();
					return $"{w.WeaponName.ToUpper()}: -12% Attack Cooldown!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_PIERCING",
				Category = "SINGLE WEAPON",
				Title = "PIERCING ENCHANTMENT",
				Description = "Projectiles pierce enemies & +9% Base Damage for 1 ranged weapon",
				BaseCost = 14,
				AccentColor = new Color(0.45f, 1.0f, 0.65f),
				IconPath = "res://assets/ui/shop_icons/piercing.png",
				RequiresWeaponChoice = true,
				IsWeaponCompatible = (w) => w != null && w.IsRanged && !w.IsPiercing,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_PIERCING", out _);
					return $"{w.WeaponName.ToUpper()}: Projectiles now Pierce & Damage is {w.Damage}!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_MULTISHOT",
				Category = "SINGLE WEAPON",
				Title = "SPLIT-BARREL CHAMBER",
				Description = "+1 Projectile per shot for 1 chosen ranged weapon",
				BaseCost = 16,
				AccentColor = new Color(1.0f, 0.68f, 0.25f),
				IconPath = "res://assets/ui/shop_icons/multishot.png",
				RequiresWeaponChoice = true,
				IsWeaponCompatible = (w) => w != null && w.IsRanged && w.BulletCount < 10,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_MULTISHOT", out _);
					return $"{w.WeaponName.ToUpper()}: Now fires {w.BulletCount} projectiles per shot!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_VELOCITY_CORE",
				Category = "SINGLE WEAPON",
				Title = "OVERCHARGED CAPACITOR",
				Description = "+25% Bullet Speed & +7% Base Damage for 1 ranged weapon",
				BaseCost = 13,
				AccentColor = new Color(0.45f, 0.88f, 1.0f),
				IconPath = "res://assets/ui/shop_icons/velocity_core.png",
				RequiresWeaponChoice = true,
				IsWeaponCompatible = (w) => w != null && w.IsRanged,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_VELOCITY_CORE", out _);
					return $"{w.WeaponName.ToUpper()}: +25% Bullet Speed & Damage is {w.Damage}!";
				}
			},
			new ShopOffer
			{
				Id = "SINGLE_CLEAVE_EDGE",
				Category = "SINGLE WEAPON",
				Title = "VAMPIRIC CLEAVE RUNES",
				Description = "Enables Multi-Hit cleave & +8% Base Damage for 1 melee weapon",
				BaseCost = 13,
				AccentColor = new Color(1.0f, 0.38f, 0.48f),
				IconPath = "res://assets/ui/shop_icons/cleave_edge.png",
				RequiresWeaponChoice = true,
				IsWeaponCompatible = (w) => w != null && !w.IsRanged,
				OnWeaponPurchase = (p, slotIdx, w) =>
				{
					SaveManager.ApplyUpgradeToWeaponData(w, "SINGLE_CLEAVE_EDGE", out _);
					return $"{w.WeaponName.ToUpper()}: Multi-Hit Cleave & Damage increased to {w.Damage}!";
				}
			}
		};

		// Выбираем 4 предмета в магазин (гарантируем минимум 1 совместимое улучшение для одиночного оружия, остальные из объединенного пула)
		RolledOffers.Clear();

		var currentPlayer = _level?.Player
			?? (IsInsideTree() ? NetworkManager.GetLocalPlayer(GetTree()) : null)
			?? (_level != null && _level.IsInsideTree() ? NetworkManager.GetLocalPlayer(_level.GetTree()) : null);

		bool PlayerHasCompatibleWeapon(ShopOffer offer)
		{
			if (currentPlayer == null || offer.IsWeaponCompatible == null) return true;
			foreach (var slot in currentPlayer.WeaponSlots)
			{
				if (slot?.CurrentWeapon != null && offer.IsWeaponCompatible(slot.CurrentWeapon))
				{
					return true;
				}
			}
			return false;
		}

		var compatibleSingleOffers = new List<ShopOffer>();
		foreach (var offer in singleWeaponPool)
		{
			if (PlayerHasCompatibleWeapon(offer))
			{
				compatibleSingleOffers.Add(offer);
			}
		}

		var guaranteedSource = compatibleSingleOffers.Count > 0 ? compatibleSingleOffers : singleWeaponPool;
		int firstSingleIdx = shopRng.RandiRange(0, guaranteedSource.Count - 1);
		ShopOffer chosenSingle = guaranteedSource[firstSingleIdx];
		RolledOffers.Add(chosenSingle);
		singleWeaponPool.Remove(chosenSingle);
		compatibleSingleOffers.Remove(chosenSingle);

		var combinedPool = new List<ShopOffer>();
		EnsureMilestoneRelicsRolled(currentPlayer);

		foreach (var offer in generalPool)
		{
			if (offer.CanPurchase != null && currentPlayer != null && !offer.CanPurchase(currentPlayer))
			{
				continue;
			}
			combinedPool.Add(offer);
		}
		combinedPool.AddRange(compatibleSingleOffers.Count > 0 ? compatibleSingleOffers : singleWeaponPool);

		// Add up to 2 unowned passive relics into normal shop rotation (excluding free milestone draft picks)
		var excludedRelics = new HashSet<string>(StringComparer.Ordinal);
		if (currentPlayer?.GetRelicIdsList() is List<string> ownedList)
		{
			foreach (string id in ownedList) excludedRelics.Add(id);
		}
		foreach (var mOffer in MilestoneRelicOffers)
		{
			if (!string.IsNullOrEmpty(mOffer?.Id)) excludedRelics.Add(mOffer.Id);
		}
		var shopRelicPicks = GameLogic.PickRelicChoices(excludedRelics, n => shopRng.RandiRange(0, Math.Max(0, n - 1)), 2);
		foreach (var relic in shopRelicPicks)
		{
			combinedPool.Add(CreateRelicOffer(relic, isFreeDraft: false));
		}

		while (RolledOffers.Count < 4 && combinedPool.Count > 0)
		{
			int idx = shopRng.RandiRange(0, combinedPool.Count - 1);
			RolledOffers.Add(combinedPool[idx]);
			combinedPool.RemoveAt(idx);
		}
	}

	public bool ShouldShowMilestoneDraft(Player player)
	{
		EnsureMilestoneRelicsRolled(player);
		int floor = _level != null ? _level.CurrentLevelIndex : 1;
		return GameLogic.IsMilestoneRelicFloor(floor) && !HasClaimedMilestoneRelic && MilestoneRelicOffers.Count > 0;
	}

	public void UpdatePromptText()
	{
		if (_promptLabel != null)
		{
			string key = SettingsManager.GetActionKeyLabel("interact", "E");
			int floor = _level != null ? _level.CurrentLevelIndex : 1;
			if (GameLogic.IsMilestoneRelicFloor(floor) && !HasClaimedMilestoneRelic)
			{
				_promptLabel.Text = $"[{key}] Free Relic";
				DungeonVisuals.StyleWorldPromptLabel(_promptLabel, DungeonVisuals.ArcaneCyan, -25.0f);
			}
			else
			{
				_promptLabel.Text = HasPurchased ? "Shop [Sold Out]" : $"[{key}] Supply Shop";
				DungeonVisuals.StyleWorldPromptLabel(_promptLabel, HasPurchased ? DungeonVisuals.MutedSlate : DungeonVisuals.BrassGold, -25.0f);
			}
		}
	}

	public void Interact(Player player)
	{
		bool isCoop = NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
		if (isCoop && (player == null || !player.IsLocalPlayer || player.IsDead)) return;
		if (_activeShop != null && GodotObject.IsInstanceValid(_activeShop)) return;

		if (_sprite != null && _openTex != null)
		{
			_sprite.Texture = _openTex;
		}

		if (!isCoop)
		{
			GetTree().Paused = true;
		}
		_activeShop = new SupplyShopOverlay(player, _level, this);
		Node host = (_level != null && GodotObject.IsInstanceValid(_level)) ? (Node)_level : GetTree().Root;
		host.AddChild(_activeShop);
	}

	public Vector2 GetInteractionPosition()
	{
		return GlobalPosition;
	}

	public void ShowPrompt(bool show)
	{
		if (_promptLabel != null)
		{
			UpdatePromptText();
			_promptLabel.Visible = show;
		}
	}

	private void OnAreaEntered(Area2D area)
	{
		if (area.GetParent() is Player player)
		{
			bool isCoop = NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
			if (isCoop && (!player.IsLocalPlayer || player.IsDead)) return;
			player.RegisterInteractable(this);
		}
	}

	private void OnAreaExited(Area2D area)
	{
		if (area.GetParent() is Player player)
		{
			bool isCoop = NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
			if (isCoop && !player.IsLocalPlayer) return;
			player.UnregisterInteractable(this);
		}
	}

	public override void _ExitTree()
	{
		if (_activeShop != null && GodotObject.IsInstanceValid(_activeShop))
		{
			bool isCoop = NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
			var tree = GetTree();
			if (!isCoop && tree != null && tree.Paused)
			{
				tree.Paused = false;
			}
			_activeShop.QueueFree();
			_activeShop = null;
		}
	}
}

public partial class SupplyShopOverlay : CanvasLayer
{
	private class OfferCardUI
	{
		public ShopOffer Offer;
		public PanelContainer CardPanel;
		public StyleBoxFlat CardNormalStyle;
		public StyleBoxFlat CardSoldStyle;
		public Label CategoryLabel;
		public TextureRect IconRect;
		public Label TitleLabel;
		public Label DescLabel;
		public Label ExtraLabel;
		public Button BuyButton;
		public StyleBoxFlat BtnNormalStyle;
		public StyleBoxFlat BtnHoverStyle;
		public StyleBoxFlat BtnDisabledStyle;
		public StyleBoxFlat BtnSoldStyle;
	}

	private readonly Player _player;
	private readonly Level _level;
	private readonly SupplyAltar _altar;
	private Control _rootControl;
	private Font _font;
	private Font _boldCardFont;
	private Font _bodyCardFont;
	private Label _goldLabel;
	private Label _statusLabel;
	private Control _weaponChoiceModal;
	private Label _titleLabel;
	private HBoxContainer _cardsHBox;
	private Panel _shopPanel;
	private VBoxContainer _shopVBox;
	private bool _showingMilestoneDraft = false;
	private readonly List<OfferCardUI> _offerCards = new();

	public SupplyShopOverlay() : this(null, null, null) { }

	public SupplyShopOverlay(Player player, Level level, SupplyAltar altar)
	{
		_player = player;
		_level = level;
		_altar = altar;
		Name = "SupplyShopOverlay";
	}

	public override void _Ready()
	{
		AddToGroup("ModalUI");
		ProcessMode = ProcessModeEnum.Always;
		Layer = 20;
		SettingsManager.ApplyFontQualityFixes();

		_rootControl = new Control();
		AddChild(_rootControl);
		_rootControl.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		Vector2 rootSize = GetViewport().GetVisibleRect().Size;

		var bgOverlay = new ColorRect();
		bgOverlay.Color = new Color(0.02f, 0.022f, 0.035f, 0.80f);
		_rootControl.AddChild(bgOverlay);
		bgOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		var vig = new ColorRect
		{
			Material = DungeonVisuals.GetVignetteMaterial(0.8f, 0.56f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vig.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_rootControl.AddChild(vig);

		_shopPanel = new Panel();
		_rootControl.AddChild(_shopPanel);

		var panelStyle = DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianDeep, DungeonVisuals.BrassGold, 2, 6, 12);
		_shopPanel.AddThemeStyleboxOverride("panel", panelStyle);

		_shopVBox = new VBoxContainer();
		_shopVBox.AddThemeConstantOverride("separation", 6);
		_shopPanel.AddChild(_shopVBox);
		var vbox = _shopVBox;
		UpdateShopPanelLayout();
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged += UpdateShopPanelLayout;
		}

		_font = GameResourceCache.GetSilverFont();
		_boldCardFont = GameResourceCache.CreateFontVariation(_font, embolden: 0.24f, spacingGlyph: 1);
		_bodyCardFont = GameResourceCache.CreateFontVariation(_font, embolden: 0.15f, spacingGlyph: 1, spacingTop: 1, spacingBottom: 1);
		Font boldTitleFont = GameResourceCache.CreateFontVariation(_font, embolden: 0.22f, spacingGlyph: 1);

		_titleLabel = new Label();
		_titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_titleLabel.VerticalAlignment = VerticalAlignment.Center;
		if (boldTitleFont != null) _titleLabel.AddThemeFontOverride("font", boldTitleFont);
		_titleLabel.AddThemeFontSizeOverride("font_size", 28);
		_titleLabel.AddThemeColorOverride("font_color", DungeonVisuals.BrassGold);
		DungeonVisuals.ApplyPixelOutline(_titleLabel, 2);
		vbox.AddChild(_titleLabel);

		var statsPill = new PanelContainer();
		statsPill.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePillStyle(
			DungeonVisuals.ObsidianCard, DungeonVisuals.BrassDim, 1, 3, 14, 4));
		statsPill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
		vbox.AddChild(statsPill);

		_goldLabel = new Label();
		_goldLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_goldLabel.VerticalAlignment = VerticalAlignment.Center;
		if (boldTitleFont != null) _goldLabel.AddThemeFontOverride("font", boldTitleFont);
		_goldLabel.AddThemeFontSizeOverride("font_size", 17);
		_goldLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.95f, 0.68f));
		DungeonVisuals.ApplyPixelOutline(_goldLabel, 2);
		statsPill.AddChild(_goldLabel);

		DungeonVisuals.AddDivider(vbox, new Color(DungeonVisuals.BrassDim.R, DungeonVisuals.BrassDim.G, DungeonVisuals.BrassDim.B, 0.6f), 1.5f);

		_cardsHBox = new HBoxContainer();
		_cardsHBox.CustomMinimumSize = new Vector2(0, 328);
		_cardsHBox.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		_cardsHBox.AddThemeConstantOverride("separation", 10);
		vbox.AddChild(_cardsHBox);

		_statusLabel = new Label();
		_statusLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_statusLabel.VerticalAlignment = VerticalAlignment.Center;
		if (boldTitleFont != null) _statusLabel.AddThemeFontOverride("font", boldTitleFont);
		_statusLabel.AddThemeFontSizeOverride("font_size", 16);
		_statusLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.90f, 0.74f));
		DungeonVisuals.ApplyPixelOutline(_statusLabel, 2);
		vbox.AddChild(_statusLabel);

		RebuildDisplayedOffers();

		var bottomHBox = new HBoxContainer();
		bottomHBox.Alignment = BoxContainer.AlignmentMode.Center;
		vbox.AddChild(bottomHBox);

		var closeBtn = new Button();
		closeBtn.Text = "CLOSE [ESC]";
		closeBtn.CustomMinimumSize = new Vector2(160, 28);
		DungeonVisuals.StyleButton(closeBtn, DungeonVisuals.IronBorder.Lightened(0.3f), _font, 17, 3, DungeonVisuals.ObsidianCard, 12, 4);
		closeBtn.Pressed += CloseShop;
		bottomHBox.AddChild(closeBtn);

		DungeonVisuals.AttachFrameAccent(_shopPanel, DungeonVisuals.BrassGold, 6);

		RefreshUI();
		MainMenu.ConnectButtonSounds(this);
		DungeonVisuals.AnimateModalOpen(_shopPanel, bgOverlay);
	}

	private void RebuildDisplayedOffers()
	{
		if (!IsInstanceValid(_cardsHBox)) return;
		foreach (Node child in _cardsHBox.GetChildren())
		{
			child.QueueFree();
		}
		_offerCards.Clear();

		_showingMilestoneDraft = _altar != null && _altar.ShouldShowMilestoneDraft(_player);
		if (_showingMilestoneDraft)
		{
			if (_titleLabel != null)
			{
				_titleLabel.Text = $"FLOOR {GetCurrentLevelIndex()} REWARD  —  CHOOSE 1 FREE RELIC";
				_titleLabel.AddThemeColorOverride("font_color", new Color(0.38f, 0.95f, 1.0f));
			}
			if (_statusLabel != null)
			{
				_statusLabel.Text = "Every 5 floors grants a FREE passive Relic! Pick 1 of 3 before browsing the shop.";
				_statusLabel.AddThemeColorOverride("font_color", DungeonVisuals.ArcaneCyan.Lightened(0.22f));
			}
			foreach (var offer in _altar.MilestoneRelicOffers)
			{
				AddOfferCard(_cardsHBox, _font, offer);
			}
		}
		else
		{
			if (_titleLabel != null)
			{
				_titleLabel.Text = "SUPPLY ALTAR  —  WAVE SHOP";
				_titleLabel.AddThemeColorOverride("font_color", DungeonVisuals.BrassGold);
			}
			if (_statusLabel != null && string.IsNullOrEmpty(_statusLabel.Text))
			{
				_statusLabel.Text = "Buy items to strengthen your hero. Repeat purchases cost 1.5x more.";
			}
			if (_altar?.RolledOffers != null)
			{
				foreach (var offer in _altar.RolledOffers)
				{
					AddOfferCard(_cardsHBox, _font, offer);
				}
			}
		}

		MainMenu.ConnectButtonSounds(_cardsHBox);
	}

	private int GetCurrentLevelIndex()
	{
		return _level != null ? _level.CurrentLevelIndex : 1;
	}

	private void AddOfferCard(Control parent, Font font, ShopOffer offer)
	{
		Font boldCardFont = _boldCardFont ?? font;
		Font bodyCardFont = _bodyCardFont ?? font;

		var cardPanel = new PanelContainer();
		cardPanel.CustomMinimumSize = new Vector2(202, 328);
		cardPanel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		cardPanel.SizeFlagsVertical = Control.SizeFlags.Fill;

		var cardNormalStyle = DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianPanel, offer.AccentColor.Darkened(0.22f), 2, 5, 6);
		var cardHoverStyle = DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianElevated, offer.AccentColor.Lightened(0.15f), 2, 5, 10,
			new Color(offer.AccentColor.R, offer.AccentColor.G, offer.AccentColor.B, 0.28f));

		var cardSoldStyle = DungeonVisuals.CreatePanelStyle(
			new Color(0.05f, 0.05f, 0.07f, 0.72f), new Color(0.22f, 0.22f, 0.26f, 0.6f), 2, 5, 1);

		cardPanel.AddThemeStyleboxOverride("panel", cardNormalStyle);

		var margin = new MarginContainer();
		margin.AddThemeConstantOverride("margin_left", 9);
		margin.AddThemeConstantOverride("margin_right", 9);
		margin.AddThemeConstantOverride("margin_top", 8);
		margin.AddThemeConstantOverride("margin_bottom", 8);
		cardPanel.AddChild(margin);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 5);
		margin.AddChild(vbox);

		// 1. Category Tag Pill
		var catPill = new PanelContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		catPill.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePillStyle(
			new Color(offer.AccentColor.R * 0.18f, offer.AccentColor.G * 0.18f, offer.AccentColor.B * 0.18f, 0.92f),
			new Color(offer.AccentColor.R, offer.AccentColor.G, offer.AccentColor.B, 0.65f),
			1, 3, 8, 2));
		vbox.AddChild(catPill);

		var catLabel = new Label();
		catLabel.Text = offer.Category?.ToUpper() ?? "";
		catLabel.HorizontalAlignment = HorizontalAlignment.Center;
		catLabel.VerticalAlignment = VerticalAlignment.Center;
		if (boldCardFont != null) catLabel.AddThemeFontOverride("font", boldCardFont);
		catLabel.AddThemeFontSizeOverride("font_size", 13);
		catLabel.AddThemeColorOverride("font_color", offer.AccentColor.Lerp(Colors.White, 0.45f));
		DungeonVisuals.ApplyPixelOutline(catLabel, 2);
		catPill.AddChild(catLabel);

		// 2. Icon in center (icons already include 64x64 brass frame, keep clean accent halo behind)
		var iconCenter = new CenterContainer();
		iconCenter.CustomMinimumSize = new Vector2(0, 72);
		vbox.AddChild(iconCenter);

		var iconFrame = new PanelContainer();
		iconFrame.CustomMinimumSize = new Vector2(68, 68);
		var iconFrameStyle = DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianDeep, offer.AccentColor, 2, 4, 4,
			new Color(offer.AccentColor.R, offer.AccentColor.G, offer.AccentColor.B, 0.3f));
		iconFrame.AddThemeStyleboxOverride("panel", iconFrameStyle);
		iconCenter.AddChild(iconFrame);

		var iconRect = new TextureRect();
		iconRect.CustomMinimumSize = new Vector2(64, 64);
		iconRect.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
		iconRect.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
		iconRect.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;

		string iconPath = offer.GetEffectiveIconPath();
		Texture2D tex = DungeonVisuals.LoadCachedUiTexture(iconPath);
		if (tex == null && GameLogic.FindRelic(offer.Id) != null)
		{
			tex = DungeonVisuals.ResolveRelicDisplayIcon(offer.Id);
		}
		if (tex != null)
		{
			iconRect.Texture = tex;
		}
		iconFrame.AddChild(iconRect);

		// 3. Title Label
		var titleLabel = new Label();
		titleLabel.Text = offer.Title;
		titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
		titleLabel.VerticalAlignment = VerticalAlignment.Center;
		titleLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		titleLabel.CustomMinimumSize = new Vector2(0, 38);
		if (boldCardFont != null) titleLabel.AddThemeFontOverride("font", boldCardFont);
		titleLabel.AddThemeFontSizeOverride("font_size", 19);
		titleLabel.AddThemeColorOverride("font_color", offer.IsFreeDraftOffer ? offer.AccentColor.Lerp(Colors.White, 0.45f) : new Color(1.0f, 0.98f, 0.88f));
		DungeonVisuals.ApplyPixelOutline(titleLabel, 2);
		vbox.AddChild(titleLabel);

		DungeonVisuals.AddDivider(vbox, new Color(offer.AccentColor.R, offer.AccentColor.G, offer.AccentColor.B, 0.45f), 1.5f);

		// 4. Description Label
		var descLabel = new Label();
		descLabel.Text = offer.Description;
		descLabel.HorizontalAlignment = HorizontalAlignment.Center;
		descLabel.VerticalAlignment = VerticalAlignment.Center;
		descLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		descLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		if (bodyCardFont != null) descLabel.AddThemeFontOverride("font", bodyCardFont);
		descLabel.AddThemeFontSizeOverride("font_size", 16);
		descLabel.AddThemeConstantOverride("line_spacing", 2);
		descLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.99f, 1.0f, 1.0f));
		DungeonVisuals.ApplyPixelOutline(descLabel, 2);
		vbox.AddChild(descLabel);

		// 5. Extra Label
		var extraLabel = new Label();
		extraLabel.Text = "";
		extraLabel.HorizontalAlignment = HorizontalAlignment.Center;
		extraLabel.VerticalAlignment = VerticalAlignment.Center;
		extraLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		extraLabel.CustomMinimumSize = new Vector2(0, 18);
		if (boldCardFont != null) extraLabel.AddThemeFontOverride("font", boldCardFont);
		extraLabel.AddThemeFontSizeOverride("font_size", 14);
		DungeonVisuals.ApplyPixelOutline(extraLabel, 2);
		vbox.AddChild(extraLabel);

		// 6. Buy Button
		var btn = new Button();
		btn.CustomMinimumSize = new Vector2(0, 36);
		btn.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
		if (boldCardFont != null) btn.AddThemeFontOverride("font", boldCardFont);
		btn.AddThemeFontSizeOverride("font_size", 16);
		btn.AddThemeColorOverride("font_color", new Color(1.0f, 0.98f, 0.90f));
		btn.AddThemeColorOverride("font_hover_color", Colors.White);
		btn.AddThemeColorOverride("font_pressed_color", Colors.White);
		btn.AddThemeConstantOverride("outline_size", 2);
		btn.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.04f, 0.96f));

		var btnNormal = DungeonVisuals.CreatePanelStyle(DungeonVisuals.ObsidianCard, offer.AccentColor, 2, 4, 3);
		var btnHover = DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianElevated, offer.AccentColor.Lightened(0.25f), 2, 4, 5,
			new Color(offer.AccentColor.R, offer.AccentColor.G, offer.AccentColor.B, 0.35f));
		var btnDisabled = DungeonVisuals.CreatePanelStyle(
			new Color(0.08f, 0.08f, 0.10f, 0.85f), new Color(0.28f, 0.28f, 0.32f), 1, 4, 0);
		var btnSold = DungeonVisuals.CreatePanelStyle(
			new Color(0.05f, 0.05f, 0.06f, 0.65f), new Color(0.18f, 0.18f, 0.22f, 0.6f), 1, 4, 0);

		btn.AddThemeStyleboxOverride("normal", btnNormal);
		btn.AddThemeStyleboxOverride("hover", btnHover);
		btn.AddThemeStyleboxOverride("pressed", btnHover);
		btn.AddThemeStyleboxOverride("disabled", btnDisabled);

		Action onHoverEnter = () =>
		{
			if (!offer.IsPurchased && !btn.Disabled && GodotObject.IsInstanceValid(cardPanel))
			{
				cardPanel.AddThemeStyleboxOverride("panel", cardHoverStyle);
			}
		};
		Action onHoverExit = () =>
		{
			if (!offer.IsPurchased && GodotObject.IsInstanceValid(cardPanel))
			{
				if (!cardPanel.GetGlobalRect().HasPoint(cardPanel.GetViewport().GetMousePosition()))
				{
					cardPanel.AddThemeStyleboxOverride("panel", cardNormalStyle);
				}
			}
		};
		cardPanel.MouseEntered += onHoverEnter;
		cardPanel.MouseExited += onHoverExit;
		btn.MouseEntered += onHoverEnter;
		btn.MouseExited += onHoverExit;

		btn.Pressed += () =>
		{
			if (_player == null || _altar == null || offer.IsPurchased) return;
			if (offer.CanPurchase != null && !offer.CanPurchase(_player)) return;
			int cost = offer.GetEffectiveCost(_player, GetCurrentLevelIndex());
			if (_player.CoinCount < cost) return;

			if (offer.RequiresWeaponChoice)
			{
				OpenWeaponSelectionModal(offer, cost);
				return;
			}

			CompleteOfferPurchase(offer, cost, -1);
		};

		vbox.AddChild(btn);
		DungeonVisuals.AttachFrameAccent(cardPanel, offer.AccentColor, 4);
		parent.AddChild(cardPanel);

		_offerCards.Add(new OfferCardUI
		{
			Offer = offer,
			CardPanel = cardPanel,
			CardNormalStyle = cardNormalStyle,
			CardSoldStyle = cardSoldStyle,
			CategoryLabel = catLabel,
			IconRect = iconRect,
			TitleLabel = titleLabel,
			DescLabel = descLabel,
			ExtraLabel = extraLabel,
			BuyButton = btn,
			BtnNormalStyle = btnNormal,
			BtnHoverStyle = btnHover,
			BtnDisabledStyle = btnDisabled,
			BtnSoldStyle = btnSold
		});
	}

	private void CompleteOfferPurchase(ShopOffer offer, int cost, int weaponSlotIndex)
	{
		if (_player == null || !GodotObject.IsInstanceValid(_player) || _player.IsDead || _altar == null || offer.IsPurchased) return;
		if (offer.CanPurchase != null && !offer.CanPurchase(_player)) return;
		int effectiveCost = offer.GetEffectiveCost(_player, GetCurrentLevelIndex());
		if (_player.CoinCount < effectiveCost) return;

		float hpBefore = _player.CurrentHealth;
		string msg;
		if (offer.RequiresWeaponChoice)
		{
			WeaponData currentSlotWeapon = (weaponSlotIndex >= 0 && weaponSlotIndex < _player.WeaponSlots.Count)
				? _player.WeaponSlots[weaponSlotIndex]?.CurrentWeapon
				: null;
			if (currentSlotWeapon == null) return;
			if (offer.IsWeaponCompatible != null && !offer.IsWeaponCompatible(currentSlotWeapon)) return;
			WeaponData uniqueWeapon = _player.EnsureUniqueWeaponInSlot(weaponSlotIndex);
			if (uniqueWeapon == null) return;
			msg = offer.OnWeaponPurchase != null
				? offer.OnWeaponPurchase(_player, weaponSlotIndex, uniqueWeapon)
				: "Weapon upgraded!";
		}
		else
		{
			msg = offer.OnPurchase != null ? offer.OnPurchase(_player, _level, _altar) : "Purchased!";
		}

		float healDelta = Mathf.Max(0.0f, _player.CurrentHealth - hpBefore);
		_player.CoinCount -= effectiveCost;
		_player.NotifyCoopCoinsSpent(effectiveCost);
		if (!offer.IsFreeDraftOffer)
		{
			_player.RecordShopPurchase(offer.Id);
		}
		offer.IsPurchased = true;
		_altar.UpdatePromptText();
		_player.BroadcastCoopBuildSync(healDelta);

		if (_statusLabel != null)
		{
			_statusLabel.Text = msg;
			_statusLabel.AddThemeColorOverride("font_color", DungeonVisuals.Emerald);
		}

		var sound = GD.Load<AudioStream>("res://assets/sounds/buff_collecting.wav");
		if (sound != null) MainMenu.PlayUISound(sound);

		if (offer.IsFreeDraftOffer && _showingMilestoneDraft)
		{
			RebuildDisplayedOffers();
		}

		RefreshUI();
	}

	private void OpenWeaponSelectionModal(ShopOffer offer, int cost)
	{
		if (_weaponChoiceModal != null && GodotObject.IsInstanceValid(_weaponChoiceModal))
		{
			_weaponChoiceModal.QueueFree();
		}

		_weaponChoiceModal = new Control();
		_weaponChoiceModal.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_rootControl.AddChild(_weaponChoiceModal);

		var dim = new ColorRect();
		dim.Color = new Color(0f, 0f, 0f, 0.72f);
		dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_weaponChoiceModal.AddChild(dim);

		var modalPanel = new Panel();
		Vector2 modalSize = new Vector2(490, 310);
		modalPanel.Size = modalSize;
		Vector2 rootSize = _rootControl.Size != Vector2.Zero ? _rootControl.Size : GetViewport().GetVisibleRect().Size;
		modalPanel.Position = (rootSize - modalSize) / 2.0f;
		_weaponChoiceModal.AddChild(modalPanel);

		modalPanel.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianDeep, offer.AccentColor, 2, 5, 10));

		var vbox = new VBoxContainer();
		vbox.Position = new Vector2(18, 14);
		vbox.Size = new Vector2(modalSize.X - 36, modalSize.Y - 28);
		vbox.AddThemeConstantOverride("separation", 8);
		modalPanel.AddChild(vbox);

		var header = new Label();
		header.Text = $"SELECT WEAPON FOR: {offer.Title}";
		header.HorizontalAlignment = HorizontalAlignment.Center;
		header.VerticalAlignment = VerticalAlignment.Center;
		if (_font != null) header.AddThemeFontOverride("font", _font);
		header.AddThemeFontSizeOverride("font_size", 20);
		header.AddThemeColorOverride("font_color", offer.AccentColor);
		DungeonVisuals.ApplyPixelOutline(header, 1);
		vbox.AddChild(header);

		var subHeader = new Label();
		subHeader.Text = offer.Description;
		subHeader.HorizontalAlignment = HorizontalAlignment.Center;
		subHeader.VerticalAlignment = VerticalAlignment.Center;
		if (_font != null) subHeader.AddThemeFontOverride("font", _font);
		subHeader.AddThemeFontSizeOverride("font_size", 14);
		subHeader.AddThemeColorOverride("font_color", DungeonVisuals.Parchment);
		vbox.AddChild(subHeader);

		DungeonVisuals.AddDivider(vbox, new Color(offer.AccentColor.R, offer.AccentColor.G, offer.AccentColor.B, 0.5f), 1.5f);

		for (int i = 0; i < 3; i++)
		{
			int slotIdx = i;
			WeaponData w = (slotIdx < _player.WeaponSlots.Count) ? _player.WeaponSlots[slotIdx]?.CurrentWeapon : null;

			var slotBtn = new Button();
			slotBtn.CustomMinimumSize = new Vector2(0, 48);
			slotBtn.Alignment = HorizontalAlignment.Left;

			if (w == null)
			{
				slotBtn.Text = $"   SLOT {slotIdx + 1}: [EMPTY]";
				slotBtn.Disabled = true;
				DungeonVisuals.StyleButton(slotBtn, DungeonVisuals.IronBorder, _font, 15, 3, DungeonVisuals.ObsidianPanel, 12, 4);
			}
			else
			{
				bool compatible = offer.IsWeaponCompatible == null || offer.IsWeaponCompatible(w);
				string wName = !string.IsNullOrEmpty(w.WeaponName) && w.WeaponName != "Новое оружие"
					? w.WeaponName.ToUpper()
					: System.IO.Path.GetFileNameWithoutExtension(w.GetEffectiveResourcePath()).ToUpper();

				string ammoInfo = w.UsesAmmo ? $"Ammo {w.MaxAmmo}, Rld {w.ReloadTime:0.##}s" : (w.IsContinuousLaser ? "Continuous Beam" : "Melee / No Mag");
				string manaInfo = w.ManaCost > 0.01f ? $", Mana {w.ManaCost:0.#}" : "";

				var wTex = WeaponShowcaseSlot.ExtractWeaponTextureStatic(w);
				if (wTex != null)
				{
					slotBtn.Icon = wTex;
					slotBtn.ExpandIcon = false;
				}

				if (compatible)
				{
					slotBtn.Text = $" SLOT {slotIdx + 1}: {wName}  (DMG {w.Damage}, CD {w.AttackCooldown:0.##}s, {ammoInfo}{manaInfo})";
					DungeonVisuals.StyleButton(slotBtn, offer.AccentColor, _font, 15, 3, DungeonVisuals.ObsidianCard, 12, 4);
					slotBtn.Pressed += () =>
					{
						_weaponChoiceModal.QueueFree();
						_weaponChoiceModal = null;
						CompleteOfferPurchase(offer, cost, slotIdx);
					};
				}
				else
				{
					slotBtn.Text = $" SLOT {slotIdx + 1}: {wName} — [NOT COMPATIBLE]";
					slotBtn.Disabled = true;
					DungeonVisuals.StyleButton(slotBtn, DungeonVisuals.IronBorder, _font, 14, 3, DungeonVisuals.ObsidianPanel, 12, 4);
				}
			}

			vbox.AddChild(slotBtn);
		}

		var cancelCenter = new CenterContainer();
		vbox.AddChild(cancelCenter);

		var cancelBtn = new Button();
		cancelBtn.Text = "CANCEL";
		cancelBtn.CustomMinimumSize = new Vector2(140, 30);
		DungeonVisuals.StyleButton(cancelBtn, DungeonVisuals.IronBorder.Lightened(0.3f), _font, 16, 3, DungeonVisuals.ObsidianCard, 12, 4);
		cancelBtn.Pressed += () =>
		{
			_weaponChoiceModal.QueueFree();
			_weaponChoiceModal = null;
		};
		cancelCenter.AddChild(cancelBtn);

		DungeonVisuals.AttachFrameAccent(modalPanel, offer.AccentColor, 5);
		MainMenu.ConnectButtonSounds(_weaponChoiceModal);
		DungeonVisuals.AnimateModalOpen(modalPanel, dim);
	}

	private void RefreshUI()
	{
		if (_player == null) return;

		if (_goldLabel != null)
		{
			int dispHp = _player.CurrentHealth > 0.0f ? Mathf.Max(1, Mathf.CeilToInt(_player.CurrentHealth)) : 0;
			int dispMaxHp = Mathf.Max(1, Mathf.CeilToInt(_player.MaxHealthEffective));
			_goldLabel.Text = $"GOLD: {_player.CoinCount}   |   HP: {dispHp}/{dispMaxHp} (Regen {_player.HealthRegenEffective:0.#}/s)   |   MP: {(int)_player.CurrentMana}/{(int)_player.MaxManaEffective}";
		}

		int levelIndex = GetCurrentLevelIndex();
		foreach (var card in _offerCards)
		{
			var offer = card.Offer;
			if (offer.IsPurchased)
			{
				card.CardPanel.AddThemeStyleboxOverride("panel", card.CardSoldStyle);
				card.ExtraLabel.Text = "[SOLD OUT]";
				card.ExtraLabel.AddThemeColorOverride("font_color", new Color(0.50f, 0.50f, 0.55f));
				card.BuyButton.Text = "SOLD";
				card.BuyButton.Disabled = true;
				card.BuyButton.AddThemeStyleboxOverride("disabled", card.BtnSoldStyle);
				card.BuyButton.AddThemeColorOverride("font_disabled_color", new Color(0.40f, 0.40f, 0.45f));
			}
			else
			{
				int cost = offer.GetEffectiveCost(_player, levelIndex);
				int boughtCount = _player.GetShopPurchaseCount(offer.Id);
				string repeatTag = boughtCount > 0 ? $"Bought {boughtCount}x" : "";

				bool hasCompatibleWeapon = true;
				if (offer.RequiresWeaponChoice && offer.IsWeaponCompatible != null)
				{
					hasCompatibleWeapon = false;
					foreach (var slot in _player.WeaponSlots)
					{
						if (slot?.CurrentWeapon != null && offer.IsWeaponCompatible(slot.CurrentWeapon))
						{
							hasCompatibleWeapon = true;
							break;
						}
					}
				}

				bool canOfferPurchase = offer.CanPurchase == null || offer.CanPurchase(_player);

				if (!canOfferPurchase)
				{
					card.ExtraLabel.Text = offer.UnavailableReason != null ? offer.UnavailableReason(_player) : "[UNAVAILABLE]";
					card.ExtraLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.45f, 0.45f));
				}
				else if (!hasCompatibleWeapon)
				{
					card.ExtraLabel.Text = "[Needs weapon]";
					card.ExtraLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.45f, 0.45f));
				}
				else if (boughtCount > 0)
				{
					card.ExtraLabel.Text = repeatTag;
					card.ExtraLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.82f, 0.35f));
				}
				else
				{
					card.ExtraLabel.Text = "";
				}

				bool canAfford = _player.CoinCount >= cost;
				if (offer.IsFreeDraftOffer)
				{
					card.BuyButton.Text = canOfferPurchase ? "CLAIM RELIC (FREE)" : "OWNED";
				}
				else
				{
					card.BuyButton.Text = canOfferPurchase
						? (canAfford ? $"BUY: {cost} GOLD" : $"NEED {cost} GOLD")
						: "MAXED";
				}
				card.BuyButton.Disabled = !canOfferPurchase || !canAfford || !hasCompatibleWeapon;
				card.CardPanel.AddThemeStyleboxOverride("panel", card.CardNormalStyle);

				if (card.BuyButton.Disabled)
				{
					card.BuyButton.AddThemeStyleboxOverride("disabled", card.BtnDisabledStyle);
					Color disabledTextCol = (!canAfford && canOfferPurchase && hasCompatibleWeapon)
						? new Color(0.88f, 0.45f, 0.42f, 0.95f)
						: new Color(0.55f, 0.57f, 0.62f, 0.85f);
					card.BuyButton.AddThemeColorOverride("font_disabled_color", disabledTextCol);
				}
			}
		}
	}

	public override void _ExitTree()
	{
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged -= UpdateShopPanelLayout;
		}
	}

	private void UpdateShopPanelLayout()
	{
		var vp = GetViewport();
		if (vp == null || !GodotObject.IsInstanceValid(_shopPanel)) return;
		Vector2 rootSize = vp.GetVisibleRect().Size;
		Vector2 panelSize = new Vector2(
			Mathf.Clamp(rootSize.X - 24.0f, 640.0f, 880.0f),
			Mathf.Clamp(rootSize.Y - 20.0f, 380.0f, 492.0f));
		_shopPanel.Size = panelSize;
		_shopPanel.Position = (rootSize - panelSize) * 0.5f;
		if (GodotObject.IsInstanceValid(_shopVBox))
		{
			_shopVBox.Position = new Vector2(18, 12);
			_shopVBox.Size = new Vector2(panelSize.X - 36, panelSize.Y - 24);
		}
	}

	private void CloseShop()
	{
		bool isCoop = NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
		if (!isCoop && GetTree() != null)
		{
			GetTree().Paused = false;
		}
		QueueFree();
	}

	public override void _Input(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			if (_weaponChoiceModal != null && GodotObject.IsInstanceValid(_weaponChoiceModal))
			{
				_weaponChoiceModal.QueueFree();
				_weaponChoiceModal = null;
			}
			else
			{
				CloseShop();
			}
			GetViewport().SetInputAsHandled();
		}
	}
}
