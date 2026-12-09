using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class Program
{
	private static int _passed = 0;
	private static int _failed = 0;

	private static void Assert(bool condition, string message)
	{
		if (condition)
		{
			_passed++;
		}
		else
		{
			_failed++;
			Console.Error.WriteLine($"FAIL: {message}");
		}
	}

	private static void AssertEqual<T>(T expected, T actual, string label)
	{
		if (EqualityComparer<T>.Default.Equals(expected, actual))
		{
			_passed++;
		}
		else
		{
			_failed++;
			Console.Error.WriteLine($"FAIL [{label}]: expected '{expected}', got '{actual}'");
		}
	}

	private static void RunSuite(string suiteName, Action suite)
	{
		try
		{
			suite();
		}
		catch (Exception ex)
		{
			_failed++;
			Console.Error.WriteLine($"FAIL [{suiteName}]: Unhandled exception: {ex}");
		}
	}

	private static int Main()
	{
		RunSuite(nameof(Test_ResolveCharacterDataPath), Test_ResolveCharacterDataPath);
		RunSuite(nameof(Test_CalculateWaveEnemyCount), Test_CalculateWaveEnemyCount);
		RunSuite(nameof(Test_CalculateWaveSpawnInterval), Test_CalculateWaveSpawnInterval);
		RunSuite(nameof(Test_AbilityLevelCaps), Test_AbilityLevelCaps);
		RunSuite(nameof(Test_CalculateAmbientLight), Test_CalculateAmbientLight);
		RunSuite(nameof(Test_FormatWeaponList), Test_FormatWeaponList);
		RunSuite(nameof(Test_AssignKeyBind), Test_AssignKeyBind);
		RunSuite(nameof(Test_SaveModelsSerializationAndLegacyCompat), Test_SaveModelsSerializationAndLegacyCompat);
		RunSuite(nameof(Test_SaveDataAbilityMultipliers), Test_SaveDataAbilityMultipliers);
		RunSuite(nameof(Test_WeaponUpgradeReplayAndBaseStatRefresh), Test_WeaponUpgradeReplayAndBaseStatRefresh);
		RunSuite(nameof(Test_ComputeHorizontalWallSide), Test_ComputeHorizontalWallSide);
		RunSuite(nameof(Test_StatusAndBladeSynergies), Test_StatusAndBladeSynergies);
		RunSuite(nameof(Test_RelicDraftAndMilestoneFloors), Test_RelicDraftAndMilestoneFloors);
		RunSuite(nameof(Test_MadnessUnlockAndScaling), Test_MadnessUnlockAndScaling);
		RunSuite(nameof(Test_FloorEventRolling), Test_FloorEventRolling);
		RunSuite(nameof(Test_CoopScalingAndRevive), Test_CoopScalingAndRevive);
		RunSuite(nameof(Test_Enemy5FloorScalingAndLowHpDanger), Test_Enemy5FloorScalingAndLowHpDanger);
		RunSuite(nameof(Test_SpikeRatiosAndSpikeEvent), Test_SpikeRatiosAndSpikeEvent);
		RunSuite(nameof(Test_RealTimeMoveSpeedCalculation), Test_RealTimeMoveSpeedCalculation);
		RunSuite(nameof(Test_TresResourcePropertyParsing), Test_TresResourcePropertyParsing);
		RunSuite(nameof(Test_PitchBlackAmbientLight), Test_PitchBlackAmbientLight);
		RunSuite(nameof(Test_ShopOfferCostOverflowProtection), Test_ShopOfferCostOverflowProtection);
		RunSuite(nameof(Test_RelicDraftEdgeCasesAndMadnessContinuity), Test_RelicDraftEdgeCasesAndMadnessContinuity);
		RunSuite(nameof(Test_EnemyAttackDamageResolution), Test_EnemyAttackDamageResolution);
		RunSuite(nameof(Test_MinimapAndTabFormattingHelpers), Test_MinimapAndTabFormattingHelpers);
		RunSuite(nameof(Test_WeaponPathNormalization), Test_WeaponPathNormalization);
		RunSuite(nameof(Test_ResolveLoadedKeyBindsNoCollisions), Test_ResolveLoadedKeyBindsNoCollisions);
		RunSuite(nameof(Test_CanonicalAbilityFormulasAndWeaponFlipHysteresis), Test_CanonicalAbilityFormulasAndWeaponFlipHysteresis);
		RunSuite(nameof(Test_RepositoryAssetPathsAndTresIntegrity), Test_RepositoryAssetPathsAndTresIntegrity);

		Console.WriteLine($"Unit tests finished: {_passed} passed, {_failed} failed.");
		return _failed == 0 ? 0 : 1;
	}

	private static void Test_ResolveCharacterDataPath()
	{
		AssertEqual("res://data/characters/knight.tres", GameLogic.ResolveCharacterDataPath("Knight"), "Resolve Knight");
		AssertEqual("res://data/characters/knight.tres", GameLogic.ResolveCharacterDataPath("knight"), "Resolve knight lower");
		AssertEqual("res://data/characters/magician.tres", GameLogic.ResolveCharacterDataPath("magician"), "Resolve magician");
		AssertEqual("res://data/characters/rogue.tres", GameLogic.ResolveCharacterDataPath("Rogue"), "Resolve Rogue");
		AssertEqual("res://data/characters/berserker.tres", GameLogic.ResolveCharacterDataPath("BERSERKER"), "Resolve Berserker");
		AssertEqual("res://data/characters/knight.tres", GameLogic.ResolveCharacterDataPath(""), "Resolve empty fallback");
		AssertEqual("res://data/characters/knight.tres", GameLogic.ResolveCharacterDataPath(null), "Resolve null fallback");
		AssertEqual("res://data/characters/knight.tres", GameLogic.ResolveCharacterDataPath("Other"), "Resolve unknown fallback");
	}

	private static void Test_CalculateWaveEnemyCount()
	{
		AssertEqual(6, GameLogic.CalculateWaveEnemyCount(1, 1.0f), "Floor 1 normal");
		AssertEqual(8, GameLogic.CalculateWaveEnemyCount(2, 1.0f), "Floor 2 normal");
		AssertEqual(15, GameLogic.CalculateWaveEnemyCount(5, 1.0f), "Floor 5 boss");
		AssertEqual(25, GameLogic.CalculateWaveEnemyCount(10, 1.0f), "Floor 10 boss");
		AssertEqual(4, GameLogic.CalculateWaveEnemyCount(1, 0.5f), "Floor 1 min clamp");
		AssertEqual(8, GameLogic.CalculateWaveEnemyCount(5, 0.5f), "Floor 5 scaled boss");
		AssertEqual(6, GameLogic.CalculateWaveEnemyCount(0, 1.0f), "Floor 0 no boss");
	}

	private static void Test_CalculateWaveSpawnInterval()
	{
		Assert(MathF.Abs(GameLogic.CalculateWaveSpawnInterval(1) - 0.40f) < 0.0001f, "Wave 1 spawn interval 0.40s");
		Assert(MathF.Abs(GameLogic.CalculateWaveSpawnInterval(2) - 0.45f) < 0.0001f, "Wave 2 spawn interval 0.45s");
		Assert(MathF.Abs(GameLogic.CalculateWaveSpawnInterval(5) - 0.60f) < 0.0001f, "Wave 5 spawn interval 0.60s");
		Assert(MathF.Abs(GameLogic.CalculateWaveSpawnInterval(11) - 0.90f) < 0.0001f, "Wave 11 spawn interval capped at 0.90s");
		Assert(MathF.Abs(GameLogic.CalculateWaveSpawnInterval(30) - 0.90f) < 0.0001f, "Wave 30 spawn interval capped at 0.90s");
		Assert(MathF.Abs(GameLogic.CalculateWaveSpawnInterval(0) - 0.40f) < 0.0001f, "Wave 0 clamped at 0.40s");
	}

	private static void Test_AbilityLevelCaps()
	{
		AssertEqual(4, GameLogic.MaxAbilityLevel, "MaxAbilityLevel constant");
		Assert(GameLogic.CanUpgradeAbility(0), "Can upgrade from 0");
		Assert(GameLogic.CanUpgradeAbility(3), "Can upgrade from 3");
		Assert(!GameLogic.CanUpgradeAbility(4), "Cannot upgrade at 4");
		Assert(!GameLogic.CanUpgradeAbility(5), "Cannot upgrade above 4");

		AssertEqual(0, GameLogic.ClampAbilityLevel(-3), "Clamp negative");
		AssertEqual(2, GameLogic.ClampAbilityLevel(2), "Clamp in range");
		AssertEqual(4, GameLogic.ClampAbilityLevel(4), "Clamp max");
		AssertEqual(4, GameLogic.ClampAbilityLevel(99), "Clamp overflow");
	}

	private static void Test_CalculateAmbientLight()
	{
		Assert(MathF.Abs(GameLogic.CalculateAmbientLight(1.0f) - 0.15f) < 0.0001f, "Brightness 1.0 -> 0.15");
		Assert(MathF.Abs(GameLogic.CalculateAmbientLight(1.5f) - 0.35f) < 0.0001f, "Brightness 1.5 -> 0.35");
		Assert(MathF.Abs(GameLogic.CalculateAmbientLight(2.0f) - 0.55f) < 0.0001f, "Brightness 2.0 -> 0.55");
		Assert(MathF.Abs(GameLogic.CalculateAmbientLight(0.0f) - 0.15f) < 0.0001f, "Brightness clamped low");
		Assert(MathF.Abs(GameLogic.CalculateAmbientLight(5.0f) - 0.55f) < 0.0001f, "Brightness clamped high");
	}

	private static void Test_FormatWeaponList()
	{
		AssertEqual("NONE", GameLogic.FormatWeaponList(null), "Null weapon list");
		AssertEqual("NONE", GameLogic.FormatWeaponList(Array.Empty<string>()), "Empty weapon list");
		AssertEqual("NONE", GameLogic.FormatWeaponList(new[] { "", "   " }), "Whitespace slots");
		AssertEqual(
			"DOUBLE_AXE, REVOLVER",
			GameLogic.FormatWeaponList(new[] { "res://data/weapons/double_axe.tres", "", "res://data/weapons/revolver.tres" }),
			"Mixed slots with empty gap");
	}

	private static void Test_AssignKeyBind()
	{
		var binds = new Dictionary<string, int>
		{
			["ability_1"] = 81, // Q
			["ability_2"] = 86, // V
			["interact"] = 69   // E
		};

		// No conflict
		string swapped = GameLogic.AssignKeyBind(binds, "ability_1", 70, 0);
		Assert(swapped == null, "No swap on free key");
		AssertEqual(70, binds["ability_1"], "Updated key assigned");

		// Conflict swaps previous key onto conflicting action
		swapped = GameLogic.AssignKeyBind(binds, "ability_1", 69, 0);
		AssertEqual("interact", swapped, "Returns conflicting action");
		AssertEqual(69, binds["ability_1"], "ability_1 takes E");
		AssertEqual(70, binds["interact"], "interact receives old ability_1 key");

		// Unset newKey ignored
		swapped = GameLogic.AssignKeyBind(binds, "ability_2", 0, 0);
		Assert(swapped == null, "Unset key ignored");
		AssertEqual(86, binds["ability_2"], "Existing key unchanged when unset passed");

		// Rebinding an initially unset action unsets conflicting action
		binds["dash"] = 0;
		swapped = GameLogic.AssignKeyBind(binds, "dash", 86, 0);
		AssertEqual("ability_2", swapped, "Returns conflicting action on unset swap");
		AssertEqual(86, binds["dash"], "dash takes V");
		AssertEqual(0, binds["ability_2"], "ability_2 cleared to unset");
	}

	private static void Test_SaveModelsSerializationAndLegacyCompat()
	{
		var original = new SaveData
		{
			SlotId = "slot2",
			CharacterName = "Rogue",
			CurrentLevelIndex = 5,
			LevelSeed = 123456789UL,
			PlayedTimeSeconds = 42.5f,
			Coins = 99,
			CurrentHealth = 38.5f,
			CurrentMana = 80.0f,
			WeaponDamageMultiplier = 1.25f,
			SkillPoints = 2,
			Ability1Level = 3,
			Ability2Level = 4,
			WeaponResourcePaths = new List<string> { "res://data/weapons/shotgun.tres", "" },
			WeaponSlotCustomStats = new List<SavedWeaponStats>
			{
				new SavedWeaponStats
				{
					Damage = 9,
					AttackCooldown = 0.65f,
					MaxAmmo = 8,
					ReloadTime = 1.4f,
					ManaCost = 0f,
					KnockbackForce = 12f,
					BulletCount = 6,
					Spread = 0.35f,
					BulletSpeed = 420f,
					IsPiercing = true,
					AllowMultiHit = false,
					IsContinuousLaser = true,
					SplashRadius = 28.0f
				},
				null
			},
			UnlockedRelics = new List<string> { GameLogic.RelicPrismLens, GameLogic.RelicEmberCore },
			ShopPurchaseCounts = new Dictionary<string, int> { ["ABILITY_1_LEVEL"] = 3 }
		};

		string json = JsonSerializer.Serialize(original);
		var roundTripped = JsonSerializer.Deserialize<SaveData>(json);
		Assert(roundTripped != null, "Round-trip deserialized non-null");
		AssertEqual("Rogue", roundTripped.CharacterName, "Round-trip CharacterName");
		AssertEqual(123456789UL, roundTripped.LevelSeed, "Round-trip LevelSeed");
		AssertEqual(2, roundTripped.WeaponSlotCustomStats.Count, "Round-trip weapon slot count");
		AssertEqual(6, roundTripped.WeaponSlotCustomStats[0].BulletCount.GetValueOrDefault(), "Round-trip BulletCount");
		AssertEqual(true, roundTripped.WeaponSlotCustomStats[0].IsPiercing.GetValueOrDefault(), "Round-trip IsPiercing");
		AssertEqual(true, roundTripped.WeaponSlotCustomStats[0].IsContinuousLaser.GetValueOrDefault(), "Round-trip IsContinuousLaser");
		AssertEqual(28.0f, roundTripped.WeaponSlotCustomStats[0].SplashRadius.GetValueOrDefault(), "Round-trip SplashRadius");
		AssertEqual(2, roundTripped.UnlockedRelics.Count, "Round-trip UnlockedRelics count");
		Assert(roundTripped.UnlockedRelics.Contains(GameLogic.RelicPrismLens), "Round-trip preserves RelicPrismLens");
		Assert(roundTripped.WeaponSlotCustomStats[1] == null, "Round-trip preserves empty slot null");

		// Legacy JSON without BulletCount / Spread / BulletSpeed / IsPiercing / AllowMultiHit
		const string legacyJson = """
		{
		  "SlotId": "1",
		  "CharacterName": "Knight",
		  "CurrentLevelIndex": 3,
		  "WeaponSlotCustomStats": [
		    {
		      "Damage": 18,
		      "AttackCooldown": 0.45,
		      "MaxAmmo": 0,
		      "ReloadTime": 0,
		      "ManaCost": 0,
		      "KnockbackForce": 14
		    }
		  ]
		}
		""";

		var legacy = JsonSerializer.Deserialize<SaveData>(legacyJson);
		Assert(legacy != null && legacy.WeaponSlotCustomStats.Count == 1, "Legacy JSON loaded");
		var st = legacy.WeaponSlotCustomStats[0];
		AssertEqual(18, st.Damage, "Legacy Damage preserved");
		Assert(!st.BulletCount.HasValue, "Legacy BulletCount stays null");
		Assert(!st.Spread.HasValue, "Legacy Spread stays null");
		Assert(!st.BulletSpeed.HasValue, "Legacy BulletSpeed stays null");
		Assert(!st.IsPiercing.HasValue, "Legacy IsPiercing stays null");
		Assert(!st.AllowMultiHit.HasValue, "Legacy AllowMultiHit stays null");
		Assert(!st.IsContinuousLaser.HasValue, "Legacy IsContinuousLaser stays null");
		Assert(!st.SplashRadius.HasValue, "Legacy SplashRadius stays null");
		Assert(MathF.Abs(legacy.Ability1CooldownScale - 1.0f) < 0.001f, "Legacy Ability1CooldownScale defaults to 1.0f");
		Assert(MathF.Abs(legacy.Ability2CooldownScale - 1.0f) < 0.001f, "Legacy Ability2CooldownScale defaults to 1.0f");
		Assert(MathF.Abs(legacy.Ability1DamageMultiplier - 1.0f) < 0.001f, "Legacy Ability1DamageMultiplier defaults to 1.0f");
		Assert(MathF.Abs(legacy.Ability1RadiusMultiplier - 1.0f) < 0.001f, "Legacy Ability1RadiusMultiplier defaults to 1.0f");
		Assert(MathF.Abs(legacy.Ability2DamageMultiplier - 1.0f) < 0.001f, "Legacy Ability2DamageMultiplier defaults to 1.0f");
		Assert(MathF.Abs(legacy.Ability2RadiusMultiplier - 1.0f) < 0.001f, "Legacy Ability2RadiusMultiplier defaults to 1.0f");
		Assert(st.AppliedUpgrades == null, "Legacy SavedWeaponStats AppliedUpgrades stays null");
		Assert(MathF.Abs(legacy.SavedBaseMaxHealth) < 0.001f, "Legacy SavedBaseMaxHealth defaults to 0");
		Assert(MathF.Abs(legacy.SavedBaseMaxMana) < 0.001f, "Legacy SavedBaseMaxMana defaults to 0");
	}

	private static void Test_SaveDataAbilityMultipliers()
	{
		var data = new SaveData
		{
			Ability1CooldownScale = 0.7744f,
			Ability2CooldownScale = 0.69696f,
			Ability1DamageMultiplier = 1.44f,
			Ability1RadiusMultiplier = 1.36f,
			Ability2DamageMultiplier = 1.50f,
			Ability2RadiusMultiplier = 1.40f
		};
		string json = JsonSerializer.Serialize(data);
		var roundTrip = JsonSerializer.Deserialize<SaveData>(json);
		Assert(roundTrip != null, "SaveData ability multipliers deserialized");
		Assert(MathF.Abs(roundTrip!.Ability1CooldownScale - 0.7744f) < 0.001f, "Ability1CooldownScale round-trip");
		Assert(MathF.Abs(roundTrip.Ability2CooldownScale - 0.69696f) < 0.001f, "Ability2CooldownScale round-trip");
		Assert(MathF.Abs(roundTrip.Ability1DamageMultiplier - 1.44f) < 0.001f, "Ability1DamageMultiplier round-trip");
		Assert(MathF.Abs(roundTrip.Ability1RadiusMultiplier - 1.36f) < 0.001f, "Ability1RadiusMultiplier round-trip");
		Assert(MathF.Abs(roundTrip.Ability2DamageMultiplier - 1.50f) < 0.001f, "Ability2DamageMultiplier round-trip");
		Assert(MathF.Abs(roundTrip.Ability2RadiusMultiplier - 1.40f) < 0.001f, "Ability2RadiusMultiplier round-trip");
	}

	private static void Test_WeaponUpgradeReplayAndBaseStatRefresh()
	{
		// 1. Tracked empty vs populated AppliedUpgrades survives JSON round-trip cleanly.
		var emptyTracked = new SavedWeaponStats
		{
			Damage = 15,
			AppliedUpgrades = new List<string>()
		};
		var emptyRoundTrip = JsonSerializer.Deserialize<SavedWeaponStats>(JsonSerializer.Serialize(emptyTracked));
		Assert(emptyRoundTrip != null && emptyRoundTrip.AppliedUpgrades != null && emptyRoundTrip.AppliedUpgrades.Count == 0,
			"Empty tracked AppliedUpgrades remains non-null");

		// 2. Simulate reaching Floor 9 with upgrades bought, then editing base weapon stats on disk.
		var applied = new List<string> { "SINGLE_SHARPENED_CORE", "SINGLE_QUICKLOADER" };
		var newBaseStats = new SavedWeaponStats
		{
			Damage = 30,
			AttackCooldown = 0.25f,
			ReloadTime = 1.0f,
			MaxAmmo = 8,
			ManaCost = 4.0f,
			KnockbackForce = 6.0f,
			AppliedUpgrades = applied
		};
		GameLogic.ReplaySingleWeaponUpgrades(newBaseStats, applied);
		// +17% of 30 -> Round(35.1) = 35
		AssertEqual(35, newBaseStats.Damage, "Replayed Sharpened Core uses updated base Damage");
		Assert(MathF.Abs(newBaseStats.AttackCooldown - 0.2275f) < 0.001f, "Replayed Quickloader uses updated base Cooldown");
		Assert(MathF.Abs(newBaseStats.ReloadTime - 0.90f) < 0.001f, "Replayed Quickloader uses updated base ReloadTime");

		// 3. Test all other SINGLE_* upgrade formulas consistently.
		var rangedStats = new SavedWeaponStats
		{
			Damage = 20,
			AttackCooldown = 0.50f,
			ReloadTime = 1.0f,
			MaxAmmo = 6,
			ManaCost = 10.0f,
			KnockbackForce = 4.0f,
			BulletCount = 1,
			Spread = 0.02f,
			BulletSpeed = 400.0f,
			IsPiercing = false,
			AllowMultiHit = false
		};
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_EXTENDED_MAG", out int bonusAmmo) && bonusAmmo == 5 && rangedStats.MaxAmmo == 11,
			"SINGLE_EXTENDED_MAG +5 MaxAmmo");
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_MANA_REDUCTION", out _) && MathF.Abs(rangedStats.ManaCost - 8.0f) < 0.001f,
			"SINGLE_MANA_REDUCTION -20% ManaCost");
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_IMPACT_CORE", out _) && MathF.Abs(rangedStats.KnockbackForce - 5.0f) < 0.001f && MathF.Abs(rangedStats.AttackCooldown - 0.465f) < 0.001f,
			"SINGLE_IMPACT_CORE +25% Knockback & -7% Cooldown");
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_FEATHER_GRIP", out _) && MathF.Abs(rangedStats.AttackCooldown - (0.465f * 0.88f)) < 0.001f,
			"SINGLE_FEATHER_GRIP -12% Cooldown");
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_PIERCING", out _) && rangedStats.IsPiercing == true && rangedStats.Damage == 22,
			"SINGLE_PIERCING enables pierce & +9% DMG");
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_MULTISHOT", out _) && rangedStats.BulletCount == 2 && MathF.Abs((rangedStats.Spread ?? 0f) - 0.08f) < 0.001f,
			"SINGLE_MULTISHOT +1 projectile & min spread");
		Assert(GameLogic.ApplySingleWeaponUpgrade(rangedStats, "SINGLE_VELOCITY_CORE", out _) && MathF.Abs((rangedStats.BulletSpeed ?? 0f) - 500.0f) < 0.001f && rangedStats.Damage == 24,
			"SINGLE_VELOCITY_CORE +25% BulletSpeed & +7% DMG");

		var meleeStats = new SavedWeaponStats { Damage = 10, AllowMultiHit = false };
		Assert(GameLogic.ApplySingleWeaponUpgrade(meleeStats, "SINGLE_CLEAVE_EDGE", out _) && meleeStats.AllowMultiHit == true && meleeStats.Damage == 12,
			"SINGLE_CLEAVE_EDGE enables MultiHit & +8% (min +2) DMG");

		Assert(!GameLogic.ApplySingleWeaponUpgrade(meleeStats, "UNKNOWN_ID", out _), "Unknown upgrade returns false");

		// 4. HasAnySingleWeaponPurchase detects SINGLE_* entries accurately.
		Assert(!GameLogic.HasAnySingleWeaponPurchase(new Dictionary<string, int> { ["STAT_MAX_HP"] = 2 }), "Non-single purchases return false");
		Assert(GameLogic.HasAnySingleWeaponPurchase(new Dictionary<string, int> { ["STAT_MAX_HP"] = 1, ["SINGLE_FEATHER_GRIP"] = 1 }), "SINGLE_* purchase returns true");

		// 5. Player HP/MP scaling when base character MaxHealth changes in .tres.
		float scaledFull = GameLogic.AdjustCurrentResourceForBaseChange(80.0f, 55.0f, 100.0f, 25.0f, 1.0f);
		Assert(MathF.Abs(scaledFull - 125.0f) < 0.001f, "Full HP stays 100% when character base MaxHealth increases");
		float scaledHalf = GameLogic.AdjustCurrentResourceForBaseChange(40.0f, 55.0f, 100.0f, 25.0f, 1.0f);
		Assert(MathF.Abs(scaledHalf - 62.5f) < 0.001f, "Partial HP preserves ratio when character base MaxHealth changes");
		float legacyHp = GameLogic.AdjustCurrentResourceForBaseChange(50.0f, 0.0f, 40.0f, 0.0f, 1.0f);
		Assert(MathF.Abs(legacyHp - 40.0f) < 0.001f, "Legacy HP without SavedBaseMaxHealth clamps cleanly");
	}

	private static void Test_ComputeHorizontalWallSide()
	{
		// Stepped upper room jutting right over wider lower room:
		// Upper room x=2..4, y=2..3; Lower room x=0..6, y=4..6
		var floor = new HashSet<(int, int)>();
		for (int x = 2; x <= 4; x++)
			for (int y = 2; y <= 3; y++)
				floor.Add((x, y));
		for (int x = 0; x <= 6; x++)
			for (int y = 4; y <= 6; y++)
				floor.Add((x, y));

		var lowerCap = new HashSet<(int, int)>();
		var upperBrick = new HashSet<(int, int)>();
		var lowerBrick = new HashSet<(int, int)>();
		// Top row y=0 (top trim), brick row y=1 above upper room x=2..4
		for (int x = 2; x <= 4; x++)
		{
			upperBrick.Add((x, 0));
			lowerBrick.Add((x, 1));
		}
		// Lower room shoulder brick rows at x=0..1 and x=5..6 at y=2..3
		foreach (int x in new[] { 0, 1, 5, 6 })
		{
			upperBrick.Add((x, 2));
			lowerBrick.Add((x, 3));
		}

		// Upper step side wall columns at x=1, y=0 and x=5, y=0 sit beside bricks (2,0) & (4,0):
		AssertEqual(
			GameLogic.HorizontalWallSide.RightEdgeOfLeftVoid,
			GameLogic.ComputeHorizontalWallSide(1, 0, floor, lowerCap, upperBrick, lowerBrick),
			"Left shoulder cap at (1,0) gets right-edge trim next to upper brick (2,0)");

		AssertEqual(
			GameLogic.HorizontalWallSide.LeftEdgeOfRightVoid,
			GameLogic.ComputeHorizontalWallSide(5, 0, floor, lowerCap, upperBrick, lowerBrick),
			"Right shoulder cap at (5,0) gets left-edge trim next to upper brick (4,0)");

		// Inner flush corridor piece bounded by floor at both sides gets Both:
		var bridgeFloor = new HashSet<(int, int)> { (0, 2), (2, 2) };
		AssertEqual(
			GameLogic.HorizontalWallSide.Both,
			GameLogic.ComputeHorizontalWallSide(1, 2, bridgeFloor, lowerCap, new HashSet<(int, int)>(), new HashSet<(int, int)>()),
			"1-tile separating column gets Both trims");

		// Lower cap cells count as walkable and receive no horizontal side wall themselves:
		var testLowerCap = new HashSet<(int, int)> { (2, 5) };
		AssertEqual(
			GameLogic.HorizontalWallSide.None,
			GameLogic.ComputeHorizontalWallSide(2, 5, floor, testLowerCap, upperBrick, lowerBrick),
			"Lower cap cell is walkable -> None");

		// Cell beside brick with no adjacent room or brick gets None:
		AssertEqual(
			GameLogic.HorizontalWallSide.None,
			GameLogic.ComputeHorizontalWallSide(99, 99, floor, lowerCap, upperBrick, lowerBrick),
			"Distant void cell gets None");
	}

	private static void Test_StatusAndBladeSynergies()
	{
		AssertEqual(0.0f, GameLogic.ComputeStatusDotTickDamage(0.0f, 0.5f), "Zero DPS -> 0 damage");
		AssertEqual(3.0f, GameLogic.ComputeStatusDotTickDamage(6.0f, 0.5f), "6 DPS at 0.5s tick -> 3.0");
		AssertEqual(0.5f, GameLogic.ComputeStatusDotTickDamage(0.2f, 0.5f), "Minimum DoT tick floor is 0.5");

		Assert(GameLogic.IsBladeWeaponName("Katana"), "Katana is blade");
		Assert(GameLogic.IsBladeWeaponName("Double Axe"), "Double Axe is blade");
		Assert(GameLogic.IsBladeWeaponName("Knight Sword"), "Knight Sword is blade");
		Assert(GameLogic.IsBladeWeaponName("Dagger"), "Dagger is blade");
		Assert(!GameLogic.IsBladeWeaponName("Prism Laser"), "Prism Laser is not blade");
		Assert(!GameLogic.IsBladeWeaponName("Revolver"), "Revolver is not blade");
	}

	private static void Test_RelicDraftAndMilestoneFloors()
	{
		Assert(!GameLogic.IsMilestoneRelicFloor(1), "Floor 1 not milestone");
		Assert(!GameLogic.IsMilestoneRelicFloor(4), "Floor 4 not milestone");
		Assert(GameLogic.IsMilestoneRelicFloor(5), "Floor 5 is milestone");
		Assert(GameLogic.IsMilestoneRelicFloor(20), "Floor 20 is milestone");

		Assert(GameLogic.FindRelic(GameLogic.RelicPrismLens) != null, "Prismatic Lens registered");
		Assert(GameLogic.FindRelic("UNKNOWN") == null, "Unknown relic returns null");

		var owned = new HashSet<string>
		{
			GameLogic.RelicPrismLens,
			GameLogic.RelicEmberCore,
			GameLogic.RelicFrostAegis
		};
		int seed = 0;
		var choices = GameLogic.PickRelicChoices(owned, n => (++seed) % n, 3);
		AssertEqual(3, choices.Count, "Milestone draft picks 3 relics");
		foreach (var c in choices)
		{
			Assert(!owned.Contains(c.Id), $"Drafted relic {c.Id} is not already owned");
		}
		var uniqueIds = new HashSet<string>();
		foreach (var c in choices) uniqueIds.Add(c.Id);
		AssertEqual(3, uniqueIds.Count, "All 3 drafted relics are distinct");

		// Almost all owned: returns remaining unowned count without duplicating
		var nearlyAll = new HashSet<string>();
		for (int i = 0; i < GameLogic.AllRelics.Length - 2; i++) nearlyAll.Add(GameLogic.AllRelics[i].Id);
		var remaining = GameLogic.PickRelicChoices(nearlyAll, _ => 0, 3);
		AssertEqual(2, remaining.Count, "Only 2 unowned left -> returns 2");
	}

	private static void Test_MadnessUnlockAndScaling()
	{
		// Floor <= 20: strictly inactive
		Assert(!GameLogic.IsMadnessUnlocked(1), "Madness locked floor 1");
		Assert(!GameLogic.IsMadnessUnlocked(20), "Madness locked on floor 20");
		AssertEqual(0.0f, GameLogic.AddMadnessOnKill(20, 0.0f, true, true), "No Madness gain on floor 20");
		AssertEqual(1.0f, GameLogic.GetMadnessAttackRateMultiplier(20, 100.0f), "No attack rate multiplier on floor 20");
		AssertEqual(0.0f, GameLogic.GetMadnessCritChanceBonus(20, 100.0f), "No crit bonus on floor 20");

		// Floor 21+: active, builds and decays after 2.2s idle
		Assert(GameLogic.IsMadnessUnlocked(21), "Madness unlocked floor 21");
		float m = GameLogic.AddMadnessOnKill(21, 0.0f, false, false);
		AssertEqual(14.0f, m, "Normal kill gives +14 Madness");
		m = GameLogic.AddMadnessOnKill(21, m, false, true);
		AssertEqual(38.0f, m, "Elite kill gives +24 Madness");
		m = GameLogic.AddMadnessOnKill(21, 90.0f, true, false);
		AssertEqual(100.0f, m, "Clamped at 100 Madness");

		AssertEqual(100.0f, GameLogic.DecayMadness(21, 100.0f, 1.0f, 1.5f), "No decay before 2.2s idle");
		Assert(GameLogic.DecayMadness(21, 100.0f, 1.0f, 3.0f) < 100.0f, "Decays after 2.2s idle");

		Assert(MathF.Abs(GameLogic.GetMadnessAttackRateMultiplier(21, 100.0f) - 1.45f) < 0.001f, "Max Madness attack rate +45%");
		Assert(MathF.Abs(GameLogic.GetMadnessCritChanceBonus(21, 100.0f) - 0.30f) < 0.001f, "Max Madness crit chance +30%");
		Assert(MathF.Abs(GameLogic.GetMadnessCritMultiplier(21, 100.0f) - 2.00f) < 0.001f, "Max Madness crit dmg 2.00x");
	}

	private static void Test_FloorEventRolling()
	{
		AssertEqual(GameLogic.FloorEventType.None, GameLogic.RollFloorEvent(1, 10), "Floor 1 no event");
		AssertEqual(GameLogic.FloorEventType.None, GameLogic.RollFloorEvent(2, 10), "Floor 2 no event");
		AssertEqual(GameLogic.FloorEventType.None, GameLogic.RollFloorEvent(15, 10), "Boss Floor 15 skips floor event");

		AssertEqual(GameLogic.FloorEventType.PitchBlack, GameLogic.RollFloorEvent(3, 10), "Floor 3 low roll -> PitchBlack");
		AssertEqual(GameLogic.FloorEventType.ImpFrenzy, GameLogic.RollFloorEvent(6, 50), "Floor 6 mid roll -> ImpFrenzy");
		AssertEqual(GameLogic.FloorEventType.MarksmanAmbush, GameLogic.RollFloorEvent(9, 85), "Floor 9 high roll -> MarksmanAmbush");
	}

	private static void Test_CoopScalingAndRevive()
	{
		// Solo parity when playerCount <= 1
		AssertEqual(GameLogic.CalculateWaveEnemyCount(1, 1.0f), GameLogic.CalculateCoopWaveEnemyCount(1, 1.0f, 1), "1p floor 1 matches solo");
		AssertEqual(GameLogic.CalculateWaveEnemyCount(5, 1.0f), GameLogic.CalculateCoopWaveEnemyCount(5, 1.0f, 1), "1p floor 5 matches solo");
		AssertEqual(GameLogic.CalculateWaveEnemyCount(1, 1.0f), GameLogic.CalculateCoopWaveEnemyCount(1, 1.0f, 0), "0p clamps to 1p");

		// Co-op wave counts
		AssertEqual(9, GameLogic.CalculateCoopWaveEnemyCount(1, 1.0f, 2), "2p floor 1 enemy count");
		AssertEqual(14, GameLogic.CalculateCoopWaveEnemyCount(1, 1.0f, 4), "4p floor 1 enemy count");
		AssertEqual(34, GameLogic.CalculateCoopWaveEnemyCount(5, 1.0f, 4), "4p boss floor 5 count");
		AssertEqual(14, GameLogic.CalculateCoopWaveEnemyCount(1, 1.0f, 99), "Clamps wave player count to MaxCoopPlayers");

		// Co-op health scaling
		AssertEqual(1.0f, GameLogic.CalculateCoopEnemyHealthMultiplier(false, 1), "1p normal HP mult");
		AssertEqual(1.0f, GameLogic.CalculateCoopEnemyHealthMultiplier(true, 1), "1p boss HP mult");
		Assert(MathF.Abs(GameLogic.CalculateCoopEnemyHealthMultiplier(false, 2) - 1.35f) < 0.001f, "2p normal HP mult 1.35x");
		Assert(MathF.Abs(GameLogic.CalculateCoopEnemyHealthMultiplier(false, 4) - 2.05f) < 0.001f, "4p normal HP mult 2.05x");
		Assert(MathF.Abs(GameLogic.CalculateCoopEnemyHealthMultiplier(true, 2) - 1.50f) < 0.001f, "2p boss HP mult 1.50x");
		Assert(MathF.Abs(GameLogic.CalculateCoopEnemyHealthMultiplier(true, 4) - 2.50f) < 0.001f, "4p boss HP mult 2.50x");
		Assert(MathF.Abs(GameLogic.CalculateCoopEnemyHealthMultiplier(true, 99) - 2.50f) < 0.001f, "HP mult clamps player count");

		// Co-op floor-descent revive health
		AssertEqual(50.0f, GameLogic.CalculateCoopReviveHealth(100.0f), "Revive at 50% max HP");
		AssertEqual(38.0f, GameLogic.CalculateCoopReviveHealth(75.0f), "Revive rounds cleanly");
		AssertEqual(1.0f, GameLogic.CalculateCoopReviveHealth(0.0f), "Zero max HP clamps to 1");
		AssertEqual(1.0f, GameLogic.CalculateCoopReviveHealth(1.0f), "Tiny max HP clamps to 1");
	}

	private static void Test_Enemy5FloorScalingAndLowHpDanger()
	{
		// Tier progression every 5 floors
		AssertEqual(0, GameLogic.CalculateEnemyFloorTier(1), "Floor 1 tier 0");
		AssertEqual(0, GameLogic.CalculateEnemyFloorTier(4), "Floor 4 tier 0");
		AssertEqual(1, GameLogic.CalculateEnemyFloorTier(5), "Floor 5 tier 1");
		AssertEqual(1, GameLogic.CalculateEnemyFloorTier(9), "Floor 9 tier 1");
		AssertEqual(2, GameLogic.CalculateEnemyFloorTier(10), "Floor 10 tier 2");

		// Base floors (1-4): 1.0x across stats
		AssertEqual(1.0f, GameLogic.CalculateEnemyFloorHealthMultiplier(4), "Floor 4 base HP");
		AssertEqual(1.0f, GameLogic.CalculateEnemyFloorDamageMultiplier(4), "Floor 4 base damage");
		AssertEqual(1.0f, GameLogic.CalculateEnemyFloorSpeedMultiplier(4), "Floor 4 base speed");
		AssertEqual(1.0f, GameLogic.CalculateEnemyFloorAttackSpeedMultiplier(4), "Floor 4 base attack speed");

		// Tier 1 (floor 5) & Tier 2 (floor 10)
		Assert(MathF.Abs(GameLogic.CalculateEnemyFloorHealthMultiplier(5) - 1.22f) < 0.001f, "Floor 5 HP +22%");
		Assert(MathF.Abs(GameLogic.CalculateEnemyFloorDamageMultiplier(5) - 1.15f) < 0.001f, "Floor 5 damage +15%");
		Assert(MathF.Abs(GameLogic.CalculateEnemyFloorSpeedMultiplier(5) - 1.06f) < 0.001f, "Floor 5 move speed +6%");
		Assert(MathF.Abs(GameLogic.CalculateEnemyFloorAttackSpeedMultiplier(5) - 1.08f) < 0.001f, "Floor 5 attack speed +8%");
		Assert(MathF.Abs(GameLogic.CalculateEnemyFloorHealthMultiplier(10) - 1.4884f) < 0.001f, "Floor 10 compounding HP");
		Assert(GameLogic.CalculateEnemyFloorSpeedMultiplier(100) <= 1.421f, "Speed multiplier capped cleanly");
		Assert(GameLogic.CalculateEnemyFloorAttackSpeedMultiplier(100) <= 1.501f, "Attack speed multiplier capped cleanly");

		// Low-HP vignette danger factor
		AssertEqual(0.0f, GameLogic.CalculateLowHealthDangerFactor(1.0f), "Full HP -> 0 danger");
		AssertEqual(0.0f, GameLogic.CalculateLowHealthDangerFactor(0.55f), "55% HP threshold -> 0 danger");
		float midDanger = GameLogic.CalculateLowHealthDangerFactor(0.335f);
		Assert(midDanger > 0.45f && midDanger < 0.55f, "Mid low HP smoothstep ~0.5");
		Assert(GameLogic.CalculateLowHealthDangerFactor(0.20f) > midDanger, "Lower HP -> higher danger");
		AssertEqual(1.0f, GameLogic.CalculateLowHealthDangerFactor(0.10f), "<=12% HP -> max danger 1.0");
	}

	private static void Test_SpikeRatiosAndSpikeEvent()
	{
		// Floors 1-3 remain gentle and near baseline
		Assert(MathF.Abs(GameLogic.CalculateSpikeFloorRatio(1) - 0.005f) < 0.0001f, "Floor 1 spike ratio ~0.5%");
		Assert(MathF.Abs(GameLogic.CalculateSpikeFloorRatio(2) - 0.007f) < 0.0001f, "Floor 2 spike ratio ~0.7%");
		Assert(MathF.Abs(GameLogic.CalculateSpikeFloorRatio(3) - 0.009f) < 0.0001f, "Floor 3 spike ratio ~0.9%");

		// Floor 9 stays comfortably below 6% cap
		float f9 = GameLogic.CalculateSpikeFloorRatio(9);
		Assert(f9 > 0.04f && f9 < 0.06f, "Floor 9 spike ratio moderated below 6% cap");

		// Deep floors strictly capped at 6%
		AssertEqual(0.06f, GameLogic.CalculateSpikeFloorRatio(10), "Floor 10 capped at 6%");
		AssertEqual(0.06f, GameLogic.CalculateSpikeFloorRatio(15), "Floor 15 capped at 6%");
		AssertEqual(0.06f, GameLogic.CalculateSpikeFloorRatio(20), "Floor 20 capped at 6%");
		AssertEqual(0.06f, GameLogic.CalculateSpikeFloorRatio(50), "Floor 50 capped at 6%");
		AssertEqual(0.06f, GameLogic.CalculateSpikeFloorRatio(100), "Floor 100 capped at 6%");

		// 1% Spike Chamber event overrides floor ratio to 40%
		AssertEqual(0.40f, GameLogic.CalculateSpikeFloorRatio(2, GameLogic.FloorEventType.SpikeChamber), "SpikeChamber ratio 40%");
		AssertEqual(0.40f, GameLogic.CalculateSpikeFloorRatio(15, GameLogic.FloorEventType.SpikeChamber), "SpikeChamber ratio 40% on floor 15");

		// SpikeChamber is disabled on Floor 1
		AssertEqual(GameLogic.FloorEventType.None, GameLogic.RollFloorEventWithSpike(1, 10, 0), "SpikeChamber disabled on Floor 1");

		// Exact 1% roll validation on Floor 2+ (only roll == 0 out of 0..99)
		int spikeHits = 0;
		for (int r = 0; r < 100; r++)
		{
			if (GameLogic.RollFloorEventWithSpike(4, 10, r) == GameLogic.FloorEventType.SpikeChamber)
			{
				spikeHits++;
			}
		}
		AssertEqual(1, spikeHits, "SpikeChamber triggers on exact 1 out of 100 rolls (1%)");
		AssertEqual(GameLogic.FloorEventType.PitchBlack, GameLogic.RollFloorEventWithSpike(3, 10, 42), "Non-spike roll preserves normal floor events");
		AssertEqual("SPIKE CHAMBER (40%)", GameLogic.GetFloorEventTitle(GameLogic.FloorEventType.SpikeChamber), "SpikeChamber HUD title");

		// Weapon drop every 3 floors
		Assert(!GameLogic.ShouldDropFloorWeapon(1), "No floor weapon drop on floor 1");
		Assert(!GameLogic.ShouldDropFloorWeapon(2), "No floor weapon drop on floor 2");
		Assert(GameLogic.ShouldDropFloorWeapon(3), "Floor weapon drop on floor 3");
		Assert(!GameLogic.ShouldDropFloorWeapon(4), "No floor weapon drop on floor 4");
		Assert(!GameLogic.ShouldDropFloorWeapon(5), "No floor weapon drop on floor 5");
		Assert(GameLogic.ShouldDropFloorWeapon(6), "Floor weapon drop on floor 6");

		// Vampiric Fang +1 HP every 7 kills
		var vamp = GameLogic.FindRelic(GameLogic.RelicVampiricFang);
		Assert(vamp != null && vamp.Description.Contains("every 7 kills"), "Vampiric Fang heals +1 HP every 7 kills");
	}

	private static void Test_RealTimeMoveSpeedCalculation()
	{
		// Standing still -> 0 speed even if sprint multiplier is configured
		AssertEqual(0.0f, GameLogic.CalculateRealTimeMoveSpeed(false, false, 0.0f, 0.0f, 60.0f, 0.0f, false, 1.3f, 0.0f, 0.0f), "Idle returns 0 speed");

		// Walking straight & diagonally with WalkSpeed 60 -> 60
		AssertEqual(60.0f, GameLogic.CalculateRealTimeMoveSpeed(false, false, 1.0f, 0.0f, 60.0f, 0.0f, false, 1.3f, 0.0f, 0.0f), "Walk straight returns 60");
		float diag = 1.0f / MathF.Sqrt(2.0f);
		float diagSpd = GameLogic.CalculateRealTimeMoveSpeed(false, false, diag, -diag, 60.0f, 0.0f, false, 1.3f, 0.0f, 0.0f);
		Assert(MathF.Abs(diagSpd - 60.0f) < 0.01f, "Walk diagonal returns 60");

		// Running with Shift -> 60 * 1.3 = 78
		float runSpd = GameLogic.CalculateRealTimeMoveSpeed(false, false, 1.0f, 0.0f, 60.0f, 0.0f, true, 1.3f, 0.0f, 0.0f);
		Assert(MathF.Abs(runSpd - 78.0f) < 0.01f, "Run speed returns 78");

		// Slowed while walking (25% slow -> 45)
		float slowSpd = GameLogic.CalculateRealTimeMoveSpeed(false, false, 0.0f, 1.0f, 60.0f, 0.25f, false, 1.3f, 0.0f, 0.0f);
		Assert(MathF.Abs(slowSpd - 45.0f) < 0.01f, "Slowed walk reduces speed");

		// Dead or stunned/rooted -> 0 even with directional input or external velocity
		AssertEqual(0.0f, GameLogic.CalculateRealTimeMoveSpeed(true, false, 1.0f, 0.0f, 60.0f, 0.0f, true, 1.3f, 100.0f, 0.0f), "Dead forces 0 speed");
		AssertEqual(0.0f, GameLogic.CalculateRealTimeMoveSpeed(false, true, 1.0f, 0.0f, 60.0f, 0.0f, true, 1.3f, 100.0f, 0.0f), "Immobilized forces 0 speed");

		// External dash/knockback velocity while standing or moving reflects total magnitude
		float dashSpd = GameLogic.CalculateRealTimeMoveSpeed(false, false, 0.0f, 0.0f, 60.0f, 0.0f, false, 1.3f, 150.0f, 0.0f);
		Assert(MathF.Abs(dashSpd - 150.0f) < 0.01f, "Dash external velocity adds real-time speed");
	}

	private static void Test_TresResourcePropertyParsing()
	{
		const string sampleTres = """
[gd_resource type="Resource" script_class="EnemyData" load_steps=2 format=3]

[ext_resource type="Script" path="res://scripts/resources/EnemyData.cs" id="1"]

[sub_resource type="CircleShape2D" id="sub_1"]
radius = 16.0

[resource]
script = ExtResource("1")
DisplayName = "Orc \"Boss\"\nUnit"
MaxHealth = 45.5
ExperienceReward = 12
IsRanged = false
EmptyKey = 123
Invalid-Key = 99

[sub_resource type="RectangleShape2D" id="sub_2"]
MaxHealth = 9999.0
""";

		var props = GameLogic.ParseTresResourceProperties(sampleTres);
		Assert(props.Count == 6, "ParseTresResourceProperties reads only valid identifiers in [resource] section");
		Assert(!props.ContainsKey("radius"), "Does not include properties from preceding [sub_resource]");
		Assert(!props.ContainsKey("Invalid-Key"), "Ignores non-identifier keys");

		Assert(props.TryGetValue("DisplayName", out string rawName) && GameLogic.TryParseTresString(rawName, out string parsedName)
			&& parsedName == "Orc \"Boss\"\nUnit", "TryParseTresString unescapes quotes and newlines");
		float parsedHp = 0.0f;
		Assert(props.TryGetValue("MaxHealth", out string rawHp) && GameLogic.TryParseTresFloat(rawHp, out parsedHp)
			&& MathF.Abs(parsedHp - 45.5f) < 0.001f, "TryParseTresFloat parses invariant float and ignores trailing section");
		Assert(props.TryGetValue("ExperienceReward", out string rawXp) && GameLogic.TryParseTresInt(rawXp, out int parsedXp)
			&& parsedXp == 12, "TryParseTresInt parses integer");
		Assert(props.TryGetValue("IsRanged", out string rawRanged) && GameLogic.TryParseTresBool(rawRanged, out bool parsedRanged)
			&& !parsedRanged, "TryParseTresBool parses false");

		// Negative/invalid scalar checks
		Assert(!GameLogic.TryParseTresString("unquoted", out _), "TryParseTresString rejects unquoted text");
		Assert(!GameLogic.TryParseTresFloat("NaN", out _) && !GameLogic.TryParseTresFloat("inf", out _), "TryParseTresFloat rejects NaN/inf");
		Assert(!GameLogic.TryParseTresInt("12.5", out _), "TryParseTresInt rejects float");
		Assert(!GameLogic.TryParseTresBool("maybe", out _), "TryParseTresBool rejects non-bool");
	}

	private static void Test_PitchBlackAmbientLight()
	{
		float[] brightnesses = { 0.5f, 1.0f, 1.25f, 1.5f, 2.0f, 3.0f };
		foreach (float b in brightnesses)
		{
			float normal = GameLogic.CalculateAmbientLight(b);
			float pitchBlack = GameLogic.CalculatePitchBlackAmbientLight(b);
			Assert(pitchBlack < normal, $"PitchBlack ({pitchBlack:0.###}) must be strictly darker than normal ({normal:0.###}) at brightness {b}");
			Assert(pitchBlack >= 0.04f, $"PitchBlack ({pitchBlack:0.###}) stays >= 0.04 floor at brightness {b}");
		}
		Assert(MathF.Abs(GameLogic.CalculatePitchBlackAmbientLight(1.0f) - 0.0675f) < 0.001f, "Default brightness PitchBlack ambient is 0.0675");
	}

	private static void Test_ShopOfferCostOverflowProtection()
	{
		AssertEqual(0, GameLogic.CalculateShopOfferCost(0, 5, 3), "Free offer stays 0 gold");
		AssertEqual(10, GameLogic.CalculateShopOfferCost(10, 1, 0), "Floor 1 first purchase = base cost");
		AssertEqual(14, GameLogic.CalculateShopOfferCost(10, 3, 0), "Floor 3 adds +4 floor bonus");
		AssertEqual(21, GameLogic.CalculateShopOfferCost(10, 3, 1), "Repeat purchase scales 1.5x");
		int huge = GameLogic.CalculateShopOfferCost(50, 200, 100);
		Assert(huge > 0 && huge <= 99999, $"Extreme repeat count does not overflow int (got {huge})");
	}

	private static void Test_RelicDraftEdgeCasesAndMadnessContinuity()
	{
		var allIds = new List<string>();
		foreach (var r in GameLogic.AllRelics) allIds.Add(r.Id);
		var noneLeft = GameLogic.PickRelicChoices(allIds, _ => 0, 3);
		AssertEqual(0, noneLeft.Count, "PickRelicChoices returns empty when all relics owned");

		var nullRngPicks = GameLogic.PickRelicChoices(null, null, 3);
		AssertEqual(3, nullRngPicks.Count, "PickRelicChoices handles null nextInt safely");

		var zeroCountPicks = GameLogic.PickRelicChoices(null, _ => 0, 0);
		AssertEqual(0, zeroCountPicks.Count, "PickRelicChoices handles count <= 0");

		float critAt0 = GameLogic.GetMadnessCritMultiplier(21, 0.0f);
		float critAt1 = GameLogic.GetMadnessCritMultiplier(21, 1.0f);
		float critAt50 = GameLogic.GetMadnessCritMultiplier(21, 50.0f);
		float critAt100 = GameLogic.GetMadnessCritMultiplier(21, 100.0f);
		Assert(MathF.Abs(critAt0 - 1.50f) < 0.001f, "Madness 0 crit mult 1.50x");
		Assert(critAt1 > critAt0 && (critAt1 - critAt0) < 0.02f, "Madness crit multiplier is continuous at 0+");
		Assert(MathF.Abs(critAt50 - 1.75f) < 0.001f, "Madness 50 crit mult 1.75x");
		Assert(MathF.Abs(critAt100 - 2.00f) < 0.001f, "Madness 100 crit mult 2.00x");
	}

	private static void Test_EnemyAttackDamageResolution()
	{
		// EnemyData.Damage overrides shared weapon damage (e.g. Chort=8, BigDemon=14 over orc_melee=6)
		Assert(MathF.Abs(GameLogic.ResolveEnemyAttackDamage(8.0f, 6.0f, 1.0f) - 8.0f) < 0.001f, "Chort uses Config.Damage (8) instead of shared orc_melee (6)");
		Assert(MathF.Abs(GameLogic.ResolveEnemyAttackDamage(14.0f, 6.0f, 1.5f) - 21.0f) < 0.001f, "BigDemon boss scales Config.Damage (14 * 1.5 = 21)");
		Assert(MathF.Abs(GameLogic.ResolveEnemyAttackDamage(12.0f, 6.0f, 1.15f) - 13.8f) < 0.001f, "Mimic scales base 12 * 1.15 = 13.8");
		// Fallback to weapon damage when Config.Damage <= 0
		Assert(MathF.Abs(GameLogic.ResolveEnemyAttackDamage(0.0f, 6.0f, 1.25f) - 7.5f) < 0.001f, "Fallback to weapon damage when Config.Damage is 0");
		Assert(MathF.Abs(GameLogic.ResolveEnemyAttackDamage(-5.0f, 4.0f, 1.0f) - 4.0f) < 0.001f, "Fallback to weapon damage when Config.Damage is negative");
		// Clamping negative multiplier
		Assert(MathF.Abs(GameLogic.ResolveEnemyAttackDamage(10.0f, 6.0f, -1.0f)) < 0.001f, "Negative multiplier clamps to 0");
	}

	private static void Test_MinimapAndTabFormattingHelpers()
	{
		int normalRadius = GameLogic.GetMinimapRevealRadiusTiles(GameLogic.FloorEventType.None);
		int frenzyRadius = GameLogic.GetMinimapRevealRadiusTiles(GameLogic.FloorEventType.ImpFrenzy);
		int spikeRadius = GameLogic.GetMinimapRevealRadiusTiles(GameLogic.FloorEventType.SpikeChamber);
		int pitchBlackRadius = GameLogic.GetMinimapRevealRadiusTiles(GameLogic.FloorEventType.PitchBlack);

		AssertEqual(9, normalRadius, "Normal minimap reveal radius is 9 tiles");
		AssertEqual(normalRadius, frenzyRadius, "ImpFrenzy uses normal minimap reveal radius");
		AssertEqual(normalRadius, spikeRadius, "SpikeChamber uses normal minimap reveal radius");
		AssertEqual(5, pitchBlackRadius, "PitchBlack tightens minimap reveal radius to 5 tiles");
		Assert(pitchBlackRadius < normalRadius, "PitchBlack radius strictly smaller than normal");

		AssertEqual("Piercing", GameLogic.FormatSingleWeaponUpgradeShortName("SINGLE_PIERCING"), "Format SINGLE_PIERCING");
		AssertEqual("Multishot", GameLogic.FormatSingleWeaponUpgradeShortName("SINGLE_MULTISHOT"), "Format SINGLE_MULTISHOT");
		AssertEqual("Extended Mag", GameLogic.FormatSingleWeaponUpgradeShortName("SINGLE_EXTENDED_MAG"), "Format SINGLE_EXTENDED_MAG");
		AssertEqual("Sharpened", GameLogic.FormatSingleWeaponUpgradeShortName("SINGLE_SHARPENED_CORE"), "Format SINGLE_SHARPENED_CORE");
		AssertEqual("", GameLogic.FormatSingleWeaponUpgradeShortName(""), "Empty upgrade ID returns empty");

		AssertEqual("Total (x3): +75 Max HP", GameLogic.FormatStackedShopBonusSummary("STAT_MAX_HP", 3), "Heartstone x3 summary");
		AssertEqual("Total (x2): +20% Weapon DMG", GameLogic.FormatStackedShopBonusSummary("GLOBAL_WEAPON_DMG", 2), "Whetstone x2 summary");
		AssertEqual("Total (x2): +0.5 HP/s", GameLogic.FormatStackedShopBonusSummary("STAT_HP_REGEN", 2), "Ring of Regen x2 summary");
		AssertEqual("Total (x10): +220% DMG, +150% Rad [Q]", GameLogic.FormatStackedShopBonusSummary("ABILITY_1_POWER", 10), "Grimoire of Flame radius caps at +150%");
		AssertEqual("", GameLogic.FormatStackedShopBonusSummary("STAT_MAX_HP", 0), "Zero stacks returns empty");
	}

	private static void Test_WeaponPathNormalization()
	{
		string legacyPrefix = "res://data/" + "waepons/";
		AssertEqual("", GameLogic.NormalizeWeaponResourcePath(null), "Null weapon path normalizes to empty");
		AssertEqual("", GameLogic.NormalizeWeaponResourcePath("   "), "Whitespace weapon path normalizes to empty");
		AssertEqual(
			"res://data/weapons/shotgun.tres",
			GameLogic.NormalizeWeaponResourcePath(legacyPrefix + "shotgun.tres"),
			"Legacy waepons path migrates to weapons");
		AssertEqual(
			"res://data/weapons/enemies/archer_bow.tres",
			GameLogic.NormalizeWeaponResourcePath("RES://DATA/WAEPONS\\enemies\\archer_bow.tres"),
			"Case-insensitive + backslash legacy path migrates cleanly");
		AssertEqual(
			"res://data/weapons/revolver.tres",
			GameLogic.NormalizeWeaponResourcePath("res://data/weapons/revolver.tres"),
			"Modern weapons path remains unchanged");
	}

	private static void Test_ResolveLoadedKeyBindsNoCollisions()
	{
		var order = new List<string> { "move_left", "move_right", "move_up", "move_down", "interact", "reload", "ability_1", "ability_2" };
		var defaults = new Dictionary<string, int>
		{
			["move_left"] = 65,  // A
			["move_right"] = 68, // D
			["move_up"] = 87,    // W
			["move_down"] = 83,  // S
			["interact"] = 69,   // E
			["reload"] = 82,     // R
			["ability_1"] = 81,  // Q
			["ability_2"] = 86   // V
		};
		var reserved = new HashSet<int> { 49, 50, 51, 9, 27 }; // 1, 2, 3, Tab, Esc

		// Regression case: move_left was rebound to E (69), while interact was missing or also stored as E (69),
		// and reload tried to claim reserved key 1 (49).
		var loaded = new Dictionary<string, int>
		{
			["move_left"] = 69, // claims E!
			["interact"] = 69,  // duplicate E!
			["reload"] = 49     // reserved!
		};

		var resolved = GameLogic.ResolveLoadedKeyBinds(order, defaults, loaded, reserved, 0);
		AssertEqual(8, resolved.Count, "All 8 actions resolved");
		AssertEqual(69, resolved["move_left"], "move_left keeps custom key E");
		AssertEqual(65, resolved["interact"], "interact receives freed spare default key A instead of colliding on E");
		AssertEqual(82, resolved["reload"], "reload rejects reserved key and falls back to default R");

		var seen = new HashSet<int>();
		foreach (var kv in resolved)
		{
			Assert(kv.Value != 0, $"Action {kv.Key} should have a non-zero key");
			Assert(!reserved.Contains(kv.Value), $"Action {kv.Key} must not receive reserved key");
			Assert(seen.Add(kv.Value), $"Duplicate key {kv.Value} assigned to {kv.Key}");
		}
	}

	private static void Test_CanonicalAbilityFormulasAndWeaponFlipHysteresis()
	{
		Assert(MathF.Abs(GameLogic.CalculateAbility1Damage(1, 20f, 6f, 1.5f, 1.2f) - 36.0f) < 0.001f, "Ability 1 Lv1 damage");
		Assert(MathF.Abs(GameLogic.CalculateAbility1Damage(4, 20f, 6f, 1.0f, 1.0f) - 38.0f) < 0.001f, "Ability 1 Lv4 damage");
		Assert(MathF.Abs(GameLogic.CalculateAbility1Radius(3.0f) - 112.5f) < 0.001f, "Ability 1 radius clamps multiplier at 2.5x");

		Assert(MathF.Abs(GameLogic.CalculateAbility2PassiveReduction(0)) < 0.0001f, "Ability 2 Lv0 has 0% passive reduction");
		Assert(MathF.Abs(GameLogic.CalculateAbility2PassiveReduction(4) - 0.20f) < 0.0001f, "Ability 2 Lv4 has 20% passive reduction");
		Assert(MathF.Abs(GameLogic.CalculateAbility2Duration(3) - 3.9f) < 0.001f, "Ability 2 Lv3 duration is 3.9s");
		Assert(MathF.Abs(GameLogic.CalculateAbility2PulseDamage(2, 1.5f, 1.0f) - 15.0f) < 0.001f, "Ability 2 Lv2 pulse damage");
		Assert(MathF.Abs(GameLogic.CalculateAbility2Radius(1.0f, false) - 52.0f) < 0.001f, "Ability 2 base radius 52");
		Assert(MathF.Abs(GameLogic.CalculateAbility2Radius(1.0f, true) - 65.0f) < 0.001f, "Ability 2 Frost Aegis radius 65");

		float rad30 = 30.0f * (MathF.PI / 180.0f);
		float rad90 = 90.0f * (MathF.PI / 180.0f);
		float rad135 = 135.0f * (MathF.PI / 180.0f);
		AssertEqual(false, GameLogic.ResolveWeaponFlipH(rad30, true), "Angle < 80 deg flips right");
		AssertEqual(true, GameLogic.ResolveWeaponFlipH(rad135, false), "Angle > 100 deg flips left");
		AssertEqual(true, GameLogic.ResolveWeaponFlipH(rad90, true), "Deadband 80..100 deg preserves left flip");
		AssertEqual(false, GameLogic.ResolveWeaponFlipH(-rad90, false), "Deadband -90 deg preserves right flip");

		var defaultSave = new SaveData();
		AssertEqual(2, defaultSave.SaveVersion, "Default SaveData version is 2");
	}

	private static string FindRepoRoot()
	{
		string dir = AppContext.BaseDirectory;
		while (!string.IsNullOrEmpty(dir))
		{
			if (File.Exists(Path.Combine(dir, "project.godot")) && Directory.Exists(Path.Combine(dir, "data")))
			{
				return dir;
			}
			dir = Directory.GetParent(dir)?.FullName;
		}
		string cwd = Directory.GetCurrentDirectory();
		while (!string.IsNullOrEmpty(cwd))
		{
			if (File.Exists(Path.Combine(cwd, "project.godot")) && Directory.Exists(Path.Combine(cwd, "data")))
			{
				return cwd;
			}
			cwd = Directory.GetParent(cwd)?.FullName;
		}
		return null;
	}

	private static bool ExistsWithExactCase(string rootDir, string relativeSlashPath)
	{
		string current = rootDir;
		string[] parts = relativeSlashPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in parts)
		{
			if (!Directory.Exists(current)) return false;
			string matched = null;
			foreach (string entry in Directory.EnumerateFileSystemEntries(current))
			{
				string name = Path.GetFileName(entry);
				if (string.Equals(name, part, StringComparison.Ordinal))
				{
					matched = entry;
					break;
				}
			}
			if (matched == null) return false;
			current = matched;
		}
		return File.Exists(current) || Directory.Exists(current);
	}

	private static void Test_RepositoryAssetPathsAndTresIntegrity()
	{
		string repoRoot = FindRepoRoot();
		Assert(!string.IsNullOrEmpty(repoRoot), "Located project.godot repository root");
		if (string.IsNullOrEmpty(repoRoot)) return;

		// 1. Parse all data/**/*.tres files and verify firearm AttackRange fixes
		string dataDir = Path.Combine(repoRoot, "data");
		string[] tresFiles = Directory.GetFiles(dataDir, "*.tres", SearchOption.AllDirectories);
		Assert(tresFiles.Length >= 25, $"Expected >= 25 .tres files under data/, found {tresFiles.Length}");
		foreach (string tf in tresFiles)
		{
			string content = File.ReadAllText(tf);
			var props = GameLogic.ParseTresResourceProperties(content);
			string fileName = Path.GetFileName(tf);
			if (fileName == "revolver.tres" || fileName == "auto_rifle.tres" || fileName == "shotgun.tres")
			{
				Assert(props.TryGetValue("AttackRange", out string rawRange) &&
					   GameLogic.TryParseTresFloat(rawRange, out float rangeVal) &&
					   rangeVal > 120.0f,
					$"Firearm {fileName} must define explicit AttackRange > 120");
			}
		}

		// 2. Verify every quoted "res://..." asset path across .cs, .tscn, .tres exists on disk with exact case
		var resRegex = new Regex(@"""(res://[A-Za-z0-9_./\-\s]+?\.(?:tres|tscn|cs|gdshader|png|mp3|wav|ttf|TTF|otf))""", RegexOptions.Compiled);
		string[] extensions = { "*.cs", "*.tscn", "*.tres" };
		int checkedRefs = 0;
		foreach (string ext in extensions)
		{
			foreach (string file in Directory.GetFiles(repoRoot, ext, SearchOption.AllDirectories))
			{
				string relFile = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
				if (relFile.StartsWith(".godot/", StringComparison.OrdinalIgnoreCase) ||
					relFile.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) ||
					relFile.StartsWith("obj/", StringComparison.OrdinalIgnoreCase) ||
					relFile.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
					relFile.Contains("/obj/", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				string text = File.ReadAllText(file);
				foreach (Match m in resRegex.Matches(text))
				{
					string resPath = m.Groups[1].Value;
					string relRes = resPath.Substring("res://".Length);
					bool exactOk = ExistsWithExactCase(repoRoot, relRes);
					Assert(exactOk, $"Broken or wrong-case res:// reference '{resPath}' in {relFile}");
					checkedRefs++;
				}
			}
		}
		Assert(checkedRefs >= 400, $"Expected >= 400 verified res:// references, checked {checkedRefs}");
	}
}
