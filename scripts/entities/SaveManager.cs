using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

public static class SaveManager
{
	public static SaveData CurrentSave { get; set; } = null;
	public static string ActiveSlotId { get; set; } = "";

	public static SavedWeaponStats CaptureWeaponStats(WeaponData w)
	{
		if (w == null) return null;
		return new SavedWeaponStats
		{
			Damage = w.Damage,
			AttackCooldown = w.AttackCooldown,
			MaxAmmo = w.MaxAmmo,
			ReloadTime = w.ReloadTime,
			ManaCost = w.ManaCost,
			KnockbackForce = w.KnockbackForce,
			BulletCount = w.BulletCount,
			Spread = w.Spread,
			BulletSpeed = w.BulletSpeed,
			IsPiercing = w.IsPiercing,
			AllowMultiHit = w.AllowMultiHit,
			IsContinuousLaser = w.IsContinuousLaser,
			SplashRadius = w.SplashRadius,
			AppliedUpgrades = w.AppliedUpgrades != null ? new List<string>(w.AppliedUpgrades) : new List<string>()
		};
	}

	private static void ApplyStatsToWeaponData(WeaponData target, SavedWeaponStats stats, bool copyAppliedUpgrades)
	{
		if (target == null || stats == null) return;

		target.Damage = stats.Damage;
		target.AttackCooldown = stats.AttackCooldown;
		target.MaxAmmo = stats.MaxAmmo;
		target.ReloadTime = stats.ReloadTime;
		target.ManaCost = stats.ManaCost;
		target.KnockbackForce = stats.KnockbackForce;

		if (stats.BulletCount.HasValue) target.BulletCount = stats.BulletCount.Value;
		if (stats.Spread.HasValue) target.Spread = stats.Spread.Value;
		if (stats.BulletSpeed.HasValue) target.BulletSpeed = stats.BulletSpeed.Value;
		if (stats.IsPiercing.HasValue) target.IsPiercing = stats.IsPiercing.Value;
		if (stats.AllowMultiHit.HasValue) target.AllowMultiHit = stats.AllowMultiHit.Value;
		if (stats.IsContinuousLaser.HasValue) target.IsContinuousLaser = stats.IsContinuousLaser.Value;
		if (stats.SplashRadius.HasValue) target.SplashRadius = stats.SplashRadius.Value;

		if (copyAppliedUpgrades)
		{
			target.AppliedUpgrades = stats.AppliedUpgrades != null
				? new List<string>(stats.AppliedUpgrades)
				: new List<string>();
		}
	}

	/// <summary>
	/// Applies a single-weapon upgrade using canonical GameLogic rules and records its ID on the weapon.
	/// </summary>
	public static bool ApplyUpgradeToWeaponData(WeaponData weapon, string upgradeId, out int bonusAmmoAdded)
	{
		bonusAmmoAdded = 0;
		if (weapon == null || string.IsNullOrEmpty(upgradeId)) return false;

		if (!string.IsNullOrEmpty(weapon.ResourcePath))
		{
			GD.PushWarning($"[SaveManager] ApplyUpgradeToWeaponData called on shared resource '{weapon.ResourcePath}'. Call CreateUniqueCopy() first.");
		}

		var temp = CaptureWeaponStats(weapon);
		if (!GameLogic.ApplySingleWeaponUpgrade(temp, upgradeId, out bonusAmmoAdded))
		{
			return false;
		}

		ApplyStatsToWeaponData(weapon, temp, copyAppliedUpgrades: false);
		weapon.AppliedUpgrades ??= new List<string>();
		weapon.AppliedUpgrades.Add(upgradeId);
		return true;
	}

	public static string SanitizeSlotId(string slotId)
	{
		if (string.IsNullOrWhiteSpace(slotId)) return "1";
		var sb = new System.Text.StringBuilder(slotId.Length);
		foreach (char c in slotId.Trim())
		{
			if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_')
			{
				sb.Append(c);
				if (sb.Length >= 16) break;
			}
		}
		return sb.Length > 0 ? sb.ToString() : "1";
	}

	public static WeaponData RestoreWeaponWithStats(string resourcePath, SavedWeaponStats stats, bool hasSingleWeaponUpgradesInSave = true)
	{
		string normalizedPath = GameLogic.NormalizeWeaponResourcePath(resourcePath);
		if (string.IsNullOrEmpty(normalizedPath)) return null;
		var freshWeapon = GameDataRegistry.LoadFreshWeapon(normalizedPath);
		if (freshWeapon == null) return null;
		if (stats == null) return freshWeapon;

		// Tracked save: always rebuild from fresh disk .tres base stats + ordered upgrade IDs.
		if (stats.AppliedUpgrades != null)
		{
			if (stats.AppliedUpgrades.Count == 0)
			{
				return freshWeapon;
			}

			var upgraded = freshWeapon.CreateUniqueCopy();
			var recomputed = CaptureWeaponStats(freshWeapon);
			recomputed.AppliedUpgrades = new List<string>(stats.AppliedUpgrades);
			GameLogic.ReplaySingleWeaponUpgrades(recomputed, stats.AppliedUpgrades);
			ApplyStatsToWeaponData(upgraded, recomputed, copyAppliedUpgrades: true);
			return upgraded;
		}

		// Legacy save without AppliedUpgrades: if no single-weapon upgrades were bought in the save,
		// discard the frozen stat snapshot so updated .tres weapon stats take effect cleanly.
		if (!hasSingleWeaponUpgradesInSave)
		{
			return freshWeapon;
		}

		var legacyWeapon = freshWeapon.CreateUniqueCopy();
		ApplyStatsToWeaponData(legacyWeapon, stats, copyAppliedUpgrades: false);
		return legacyWeapon;
	}

	public static void CapturePlayerInventory(Player player, SaveData save)
	{
		if (player == null || save == null) return;

		save.WeaponResourcePaths.Clear();
		save.WeaponSlotCustomStats.Clear();
		for (int i = 0; i < player.WeaponSlots.Count; i++)
		{
			var w = player.WeaponSlots[i]?.CurrentWeapon;
			if (w != null)
			{
				save.WeaponResourcePaths.Add(GameLogic.NormalizeWeaponResourcePath(w.GetEffectiveResourcePath()));
				save.WeaponSlotCustomStats.Add(CaptureWeaponStats(w));
			}
			else
			{
				save.WeaponResourcePaths.Add("");
				save.WeaponSlotCustomStats.Add(null);
			}
		}
	}

	/// <summary>
	/// Commits the player's and level's current progression as the floor-entry checkpoint save.
	/// </summary>
	public static void CommitFloorCheckpoint(Level level, Player player, SaveData save)
	{
		if (level == null || player == null || save == null) return;

		save.CurrentLevelIndex = level.CurrentLevelIndex;
		save.Coins = player.CoinCount;
		save.CurrentHealth = player.CurrentHealth;
		save.CurrentMana = player.CurrentMana;
		save.SavedBaseMaxHealth = player.Config != null ? player.Config.MaxHealth : 100.0f;
		save.SavedBaseMaxMana = player.Config != null ? player.Config.MaxMana : 100.0f;
		save.BonusMaxHealth = player.BonusMaxHealth;
		save.BonusMaxMana = player.BonusMaxMana;
		save.BonusHealthRegen = player.BonusHealthRegen;
		save.BonusManaRegen = player.BonusManaRegen;
		save.BonusMoveSpeed = player.BonusMoveSpeed;
		save.WeaponDamageMultiplier = player.WeaponDamageMultiplier;
		save.SkillPoints = player.SkillPoints;
		save.Ability1Level = player.Ability1Level;
		save.Ability2Level = player.Ability2Level;
		save.Ability1CooldownScale = player.Ability1CooldownScale;
		save.Ability2CooldownScale = player.Ability2CooldownScale;
		save.Ability1DamageMultiplier = player.Ability1DamageMultiplier;
		save.Ability1RadiusMultiplier = player.Ability1RadiusMultiplier;
		save.Ability2DamageMultiplier = player.Ability2DamageMultiplier;
		save.Ability2RadiusMultiplier = player.Ability2RadiusMultiplier;
		save.PlayedTimeSeconds += level.ConsumePlayedTime();
		save.ShopPurchaseCounts = new Dictionary<string, int>(player.ShopPurchaseCounts);
		save.UnlockedRelics = player.GetRelicIdsList();
		CapturePlayerInventory(player, save);
		SaveGame(save);
	}

	private static float SanitizeFloat(float val, float fallback, float min = float.NegativeInfinity, float max = float.PositiveInfinity)
	{
		if (!float.IsFinite(val)) return fallback;
		return Math.Clamp(val, min, max);
	}

	private static void NormalizeSaveData(SaveData data, string slotId)
	{
		if (data == null) return;
		data.SaveVersion = Math.Max(2, data.SaveVersion);
		data.SlotId = SanitizeSlotId(string.IsNullOrEmpty(slotId) ? data.SlotId : slotId);
		data.CharacterName = string.IsNullOrWhiteSpace(data.CharacterName) ? "Knight" : data.CharacterName;
		data.CurrentLevelIndex = Math.Max(1, data.CurrentLevelIndex);
		data.Coins = Math.Max(0, data.Coins);
		data.SkillPoints = Math.Max(0, data.SkillPoints);
		data.Ability1Level = GameLogic.ClampAbilityLevel(data.Ability1Level);
		data.Ability2Level = GameLogic.ClampAbilityLevel(data.Ability2Level);

		data.CurrentHealth = SanitizeFloat(data.CurrentHealth, 100.0f, 0.0f, 100000.0f);
		data.CurrentMana = SanitizeFloat(data.CurrentMana, 100.0f, 0.0f, 100000.0f);
		data.SavedBaseMaxHealth = SanitizeFloat(data.SavedBaseMaxHealth, 0.0f, 0.0f, 100000.0f);
		data.SavedBaseMaxMana = SanitizeFloat(data.SavedBaseMaxMana, 0.0f, 0.0f, 100000.0f);
		data.BonusMaxHealth = SanitizeFloat(data.BonusMaxHealth, 0.0f, -1000.0f, 100000.0f);
		data.BonusMaxMana = SanitizeFloat(data.BonusMaxMana, 0.0f, -1000.0f, 100000.0f);
		data.BonusHealthRegen = SanitizeFloat(data.BonusHealthRegen, 0.0f, -100.0f, 10000.0f);
		data.BonusManaRegen = SanitizeFloat(data.BonusManaRegen, 0.0f, -100.0f, 10000.0f);
		data.BonusMoveSpeed = SanitizeFloat(data.BonusMoveSpeed, 0.0f, -500.0f, 5000.0f);
		data.PlayedTimeSeconds = SanitizeFloat(data.PlayedTimeSeconds, 0.0f, 0.0f, 1e9f);

		data.WeaponDamageMultiplier = SanitizeFloat(data.WeaponDamageMultiplier, 1.0f, 0.01f, 1000.0f);
		if (data.WeaponDamageMultiplier <= 0.01f) data.WeaponDamageMultiplier = 1.0f;
		data.Ability1CooldownScale = SanitizeFloat(data.Ability1CooldownScale, 1.0f, 0.01f, 10.0f);
		if (data.Ability1CooldownScale <= 0.01f) data.Ability1CooldownScale = 1.0f;
		data.Ability2CooldownScale = SanitizeFloat(data.Ability2CooldownScale, 1.0f, 0.01f, 10.0f);
		if (data.Ability2CooldownScale <= 0.01f) data.Ability2CooldownScale = 1.0f;
		data.Ability1DamageMultiplier = SanitizeFloat(data.Ability1DamageMultiplier, 1.0f, 0.01f, 1000.0f);
		if (data.Ability1DamageMultiplier <= 0.01f) data.Ability1DamageMultiplier = 1.0f;
		data.Ability1RadiusMultiplier = SanitizeFloat(data.Ability1RadiusMultiplier, 1.0f, 0.01f, 100.0f);
		if (data.Ability1RadiusMultiplier <= 0.01f) data.Ability1RadiusMultiplier = 1.0f;
		data.Ability2DamageMultiplier = SanitizeFloat(data.Ability2DamageMultiplier, 1.0f, 0.01f, 1000.0f);
		if (data.Ability2DamageMultiplier <= 0.01f) data.Ability2DamageMultiplier = 1.0f;
		data.Ability2RadiusMultiplier = SanitizeFloat(data.Ability2RadiusMultiplier, 1.0f, 0.01f, 100.0f);
		if (data.Ability2RadiusMultiplier <= 0.01f) data.Ability2RadiusMultiplier = 1.0f;

		data.WeaponResourcePaths ??= new List<string>();
		for (int i = 0; i < data.WeaponResourcePaths.Count; i++)
		{
			data.WeaponResourcePaths[i] = GameLogic.NormalizeWeaponResourcePath(data.WeaponResourcePaths[i]);
		}

		data.WeaponSlotCustomStats ??= new List<SavedWeaponStats>();
		for (int i = 0; i < data.WeaponSlotCustomStats.Count; i++)
		{
			var s = data.WeaponSlotCustomStats[i];
			if (s == null) continue;
			s.Damage = Math.Clamp(s.Damage, 1, 50000);
			s.AttackCooldown = SanitizeFloat(s.AttackCooldown, 0.5f, 0.03f, 30.0f);
			s.MaxAmmo = Math.Clamp(s.MaxAmmo, 0, 9999);
			s.ReloadTime = SanitizeFloat(s.ReloadTime, 1.5f, 0.05f, 30.0f);
			s.ManaCost = SanitizeFloat(s.ManaCost, 0.0f, 0.0f, 5000.0f);
			s.KnockbackForce = SanitizeFloat(s.KnockbackForce, 0.0f, 0.0f, 5000.0f);
			if (s.BulletCount.HasValue) s.BulletCount = Math.Clamp(s.BulletCount.Value, 1, 64);
			if (s.Spread.HasValue) s.Spread = SanitizeFloat(s.Spread.Value, 0.0f, 0.0f, 360.0f);
			if (s.BulletSpeed.HasValue) s.BulletSpeed = SanitizeFloat(s.BulletSpeed.Value, 300.0f, 0.0f, 10000.0f);
			if (s.SplashRadius.HasValue) s.SplashRadius = SanitizeFloat(s.SplashRadius.Value, 26.0f, 0.0f, 500.0f);
			if (s.AppliedUpgrades != null)
			{
				s.AppliedUpgrades.RemoveAll(string.IsNullOrWhiteSpace);
			}
		}

		data.ShopPurchaseCounts ??= new Dictionary<string, int>();
		var cleanShopCounts = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (var kv in data.ShopPurchaseCounts)
		{
			if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value > 0)
			{
				cleanShopCounts[kv.Key] = Math.Clamp(kv.Value, 1, 999);
			}
		}
		data.ShopPurchaseCounts = cleanShopCounts;

		data.UnlockedRelics ??= new List<string>();
		var cleanRelics = new List<string>(data.UnlockedRelics.Count);
		var seenRelics = new HashSet<string>(StringComparer.Ordinal);
		foreach (string r in data.UnlockedRelics)
		{
			if (!string.IsNullOrEmpty(r) && GameLogic.FindRelic(r) != null && seenRelics.Add(r))
			{
				cleanRelics.Add(r);
			}
		}
		data.UnlockedRelics = cleanRelics;
	}

	private static SaveData TryLoadSaveFromPath(string path, string slotId)
	{
		if (!FileAccess.FileExists(path)) return null;
		using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (file == null) return null;

		string json = file.GetAsText();
		if (string.IsNullOrWhiteSpace(json)) return null;
		try
		{
			var data = JsonSerializer.Deserialize<SaveData>(json);
			if (data != null)
			{
				NormalizeSaveData(data, slotId);
			}
			return data;
		}
		catch (Exception e)
		{
			GD.PrintErr($"Failed to deserialize save data ({path}): {e.Message}");
			return null;
		}
	}

	public static bool IsSaveCorrupted(string slotId)
	{
		string cleanSlot = SanitizeSlotId(slotId);
		string primaryPath = $"user://save_{cleanSlot}.json";
		string backupPath = $"user://save_{cleanSlot}.json.bak";
		bool anyFileExists = FileAccess.FileExists(primaryPath) || FileAccess.FileExists(backupPath);
		if (!anyFileExists) return false;
		return LoadSave(cleanSlot) == null;
	}

	public static SaveData LoadSave(string slotId)
	{
		string cleanSlot = SanitizeSlotId(slotId);
		string primaryPath = $"user://save_{cleanSlot}.json";
		SaveData primary = TryLoadSaveFromPath(primaryPath, cleanSlot);
		if (primary != null) return primary;

		string backupPath = $"user://save_{cleanSlot}.json.bak";
		SaveData backup = TryLoadSaveFromPath(backupPath, cleanSlot);
		if (backup != null)
		{
			GD.PushWarning($"[SaveManager] Primary save for slot {cleanSlot} was unreadable; recovered from backup and repaired primary file.");
			TryRepairPrimaryFromBackup(cleanSlot, backup);
			return backup;
		}
		return null;
	}

	private static void TryRepairPrimaryFromBackup(string cleanSlot, SaveData backup)
	{
		try
		{
			string json = JsonSerializer.Serialize(backup);
			string primaryPath = $"user://save_{cleanSlot}.json";
			string tmpPath = $"user://save_{cleanSlot}.json.tmp";
			using (var file = FileAccess.Open(tmpPath, FileAccess.ModeFlags.Write))
			{
				if (file == null) return;
				file.StoreString(json);
				file.Flush();
			}
			string primaryGlobal = ProjectSettings.GlobalizePath(primaryPath);
			string tmpGlobal = ProjectSettings.GlobalizePath(tmpPath);
			System.IO.File.Move(tmpGlobal, primaryGlobal, overwrite: true);
		}
		catch (Exception e)
		{
			GD.PrintErr($"[SaveManager] Failed to self-heal primary save for slot {cleanSlot}: {e.Message}");
		}
	}

	public static void SaveGame(SaveData data)
	{
		if (data == null) return;
		NormalizeSaveData(data, data.SlotId);
		data.SaveDateString = DateTime.Now.ToString("dd.MM.yyyy HH:mm");

		string json;
		try
		{
			json = JsonSerializer.Serialize(data);
		}
		catch (Exception e)
		{
			GD.PrintErr($"Failed to serialize save data for slot {data.SlotId}: {e.Message}");
			return;
		}

		string primaryPath = $"user://save_{data.SlotId}.json";
		string tmpPath = $"user://save_{data.SlotId}.json.tmp";
		string bakPath = $"user://save_{data.SlotId}.json.bak";

		using (var file = FileAccess.Open(tmpPath, FileAccess.ModeFlags.Write))
		{
			if (file == null)
			{
				GD.PrintErr($"Failed to open temp save file for writing: {tmpPath} (error: {FileAccess.GetOpenError()})");
				return;
			}
			file.StoreString(json);
			file.Flush();
		}

		try
		{
			string primaryGlobal = ProjectSettings.GlobalizePath(primaryPath);
			string tmpGlobal = ProjectSettings.GlobalizePath(tmpPath);
			string bakGlobal = ProjectSettings.GlobalizePath(bakPath);

			if (System.IO.File.Exists(primaryGlobal))
			{
				System.IO.File.Copy(primaryGlobal, bakGlobal, overwrite: true);
			}
			System.IO.File.Move(tmpGlobal, primaryGlobal, overwrite: true);
		}
		catch (Exception e)
		{
			GD.PrintErr($"Atomic save move failed for slot {data.SlotId}: {e.Message}");
		}
	}

	public static void DeleteSave(string slotId)
	{
		string cleanSlot = SanitizeSlotId(slotId);
		foreach (string suffix in new[] { "", ".bak", ".tmp" })
		{
			string path = $"user://save_{cleanSlot}.json{suffix}";
			if (FileAccess.FileExists(path))
			{
				string globalPath = ProjectSettings.GlobalizePath(path);
				DirAccess.RemoveAbsolute(globalPath);
			}
		}
	}
}
