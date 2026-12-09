using Godot;
using System;

public partial class WaveManager : Node2D
{
	[Export] public PackedScene EnemyPrefab;
	[Export] public int InitialEnemyCount = 4;
	[Export] public float SpawnRadius = 400.0f;

	private int _currentWave = 0;
	private int _enemiesAlive = 0;
	private int _enemiesToSpawn = 0;
	private int _rangedSkippedThisWave = 0;
	private int _rangedSpawnedThisWave = 0;
	private bool _isSpawning = false;
	private bool _waveInProgress = false;
	private CanvasLayer _activeYouWonBanner;
	private readonly System.Collections.Generic.HashSet<ulong> _trackedWaveEnemies = new System.Collections.Generic.HashSet<ulong>();

	public bool WaveInProgress => _waveInProgress;
	public int CurrentWave => _currentWave;
	public int EnemiesRemaining => Mathf.Max(0, _enemiesAlive + _enemiesToSpawn);

	public override void _Ready()
	{
		var level = GetTree().GetFirstNodeInGroup("Level") as Level;
		if (level != null && level.CurrentLevelIndex > 1)
		{
			_currentWave = level.CurrentLevelIndex - 1;
		}
	}

	private bool IsCoopSession => NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
	private bool IsServerAuthority => !IsCoopSession || (NetworkManager.Instance?.IsServerAuthority ?? true);

	public void ResetForNewFloor(int floorIndex)
	{
		_waveInProgress = false;
		_isSpawning = false;
		_enemiesToSpawn = 0;
		_enemiesAlive = 0;
		_trackedWaveEnemies.Clear();
		_rangedSkippedThisWave = 0;
		_rangedSpawnedThisWave = 0;
		_currentWave = Math.Max(0, floorIndex - 1);
		if (_activeYouWonBanner != null && GodotObject.IsInstanceValid(_activeYouWonBanner))
		{
			_activeYouWonBanner.QueueFree();
		}
		_activeYouWonBanner = null;
	}

	public bool StartNextWave()
	{
		if (!IsServerAuthority) return false;
		if (_waveInProgress) return true;
		if (Engine.TimeScale <= 0.0001f) return false;

		_waveInProgress = true;
		_rangedSkippedThisWave = 0;
		_rangedSpawnedThisWave = 0;
		_trackedWaveEnemies.Clear();

		var level = GetTree().GetFirstNodeInGroup("Level") as Level;
		int expectedFloorGenId = level != null ? level.FloorGenerationId : 0;
		if (level != null)
		{
			_currentWave = level.CurrentLevelIndex;
		}
		else
		{
			_currentWave++;
		}

		MusicManager.Instance?.PlayMusic(MusicManager.CombatTrackPath);
		if (IsCoopSession)
		{
			Rpc(nameof(RpcOnWaveStarted), _currentWave);
		}

		RunWaveSpawnLoopAsync(level, expectedFloorGenId);
		return true;
	}

	private async void RunWaveSpawnLoopAsync(Level level, int expectedFloorGenId)
	{
		bool isBossWave = (_currentWave % 5 == 0);
		var evt = level != null ? level.CurrentFloorEvent : GameLogic.FloorEventType.None;
		int enemyCount = level != null
			? level.GetExpectedMonsterCount()
			: GameLogic.CalculateWaveEnemyCount(_currentWave, Level.DifficultyMultiplier);
		int extraImps = evt == GameLogic.FloorEventType.ImpFrenzy ? 3 : 0;
		enemyCount += extraImps;

		_enemiesToSpawn = enemyCount;
		_isSpawning = true;
		float spawnDelay = GameLogic.CalculateWaveSpawnInterval(_currentWave);
		GD.Print($"Wave {_currentWave} started! Enemies: {enemyCount} (BossWave: {isBossWave}, Event: {evt}, SpawnDelay: {spawnDelay:0.00}s)");

		int floorTier = GameLogic.CalculateEnemyFloorTier(_currentWave);
		int maxElites = (_currentWave >= 2) ? Mathf.Min(6, 2 + floorTier) : 0;
		float eliteChance = Mathf.Min(0.45f, 0.22f + floorTier * 0.04f);
		int elitesSpawned = 0;

		for (int i = 0; i < enemyCount; i++)
		{
			var tree = GetTree();
			if (tree == null) return;
			await ToSignal(tree.CreateTimer(spawnDelay, processAlways: false), "timeout");
			if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
			if (!_waveInProgress) return;
			if (level != null && (!GodotObject.IsInstanceValid(level) || level.FloorGenerationId != expectedFloorGenId)) return;

			bool spawnAsBoss = isBossWave && (i == enemyCount - 1);
			bool forceImp = !spawnAsBoss && extraImps > 0 && i >= (enemyCount - extraImps - (isBossWave ? 1 : 0));
			bool forceAmbushRanged = !spawnAsBoss && !forceImp && evt == GameLogic.FloorEventType.MarksmanAmbush && (i == 0 || i == 2);
			bool makeElite = !spawnAsBoss && _currentWave >= 2 && elitesSpawned < maxElites &&
							 ((i == 0) || GD.Randf() < eliteChance);
			if (makeElite) elitesSpawned++;

			_enemiesToSpawn = Mathf.Max(0, _enemiesToSpawn - 1);
			SpawnEnemy(spawnAsBoss, forceImp, evt == GameLogic.FloorEventType.MarksmanAmbush || forceAmbushRanged, forceAmbushRanged, makeElite);
		}

		if (level != null && (!GodotObject.IsInstanceValid(level) || level.FloorGenerationId != expectedFloorGenId)) return;
		_isSpawning = false;
		CheckWaveCleared(Vector2.Zero);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcOnWaveStarted(int waveNumber)
	{
		if (Multiplayer.GetRemoteSenderId() != 1) return;
		_currentWave = waveNumber;
		_waveInProgress = true;
		MusicManager.Instance?.PlayMusic("res://assets/sounds/doom_22. Damnation.mp3");
	}

	private void SpawnEnemy(bool isBoss = false, bool forceImp = false, bool bypassRangedSkip = false, bool forceRangedUnit = false, bool makeElite = false)
	{
		if (!IsServerAuthority) return;

		string scenePath = (EnemyPrefab != null && !string.IsNullOrEmpty(EnemyPrefab.ResourcePath))
			? EnemyPrefab.ResourcePath
			: "res://scene/actors/orc_warrior.tscn";

		var level = GetTree().GetFirstNodeInGroup("Level") as Level;
		int levelIndex = level != null ? level.CurrentLevelIndex : 1;

		if (isBoss)
		{
			if (levelIndex >= 5 && levelIndex % 5 == 0)
			{
				// Alternate BigDemon (floors 5, 15, 25, ...) and Quagmire (floors 10, 20, 30, ...)
				scenePath = ((levelIndex / 5) % 2 == 1)
					? "res://scene/actors/big_demon.tscn"
					: "res://scene/actors/quagmire.tscn";
			}
			else
			{
				scenePath = "res://scene/actors/orc_warrior.tscn";
			}
		}
		else if (forceImp)
		{
			scenePath = "res://scene/actors/chort.tscn";
		}
		else if (forceRangedUnit)
		{
			scenePath = GD.Randf() < 0.55f
				? "res://scene/actors/archer.tscn"
				: "res://scene/actors/dark_cultist.tscn";
		}
		else
		{
			float chortChance = levelIndex >= 1 ? 0.18f : 0.0f;
			float ghostChance = levelIndex >= 2 ? 0.11f : 0.0f;
			float archerChance = levelIndex >= 2 ? 0.12f : 0.0f;
			float cultistChance = levelIndex >= 3 ? 0.10f : 0.0f;
			float quagmireChance = levelIndex >= 3 ? 0.12f : 0.0f;
			float bigDemonChance = levelIndex >= 4 ? 0.08f : 0.0f;
			float roll = GD.Randf();

			if (roll < bigDemonChance)
			{
				scenePath = "res://scene/actors/big_demon.tscn";
			}
			else if (roll < bigDemonChance + quagmireChance)
			{
				scenePath = "res://scene/actors/quagmire.tscn";
			}
			else if (roll < bigDemonChance + quagmireChance + chortChance)
			{
				scenePath = "res://scene/actors/chort.tscn";
			}
			else if (roll < bigDemonChance + quagmireChance + chortChance + ghostChance + archerChance + cultistChance)
			{
				// На каждом этаже ставим на 2 милишных моба больше вместо 2 ренджовых (если нет ambush ивента)
				if (!bypassRangedSkip && (_rangedSkippedThisWave < 2 || (levelIndex == 2 && _rangedSpawnedThisWave >= 3)))
				{
					_rangedSkippedThisWave++;
				}
				else
				{
					_rangedSpawnedThisWave++;
					float rangedStart = bigDemonChance + quagmireChance + chortChance;
					if (roll < rangedStart + ghostChance)
					{
						scenePath = "res://scene/actors/ghost.tscn";
					}
					else if (roll < rangedStart + ghostChance + archerChance)
					{
						scenePath = "res://scene/actors/archer.tscn";
					}
					else
					{
						scenePath = "res://scene/actors/dark_cultist.tscn";
					}
				}
			}
		}

		var alivePlayers = NetworkManager.GetAlivePlayers(GetTree());
		Node2D targetPlayer = alivePlayers.Count > 0
			? alivePlayers[(int)(GD.Randi() % (uint)alivePlayers.Count)]
			: (GetTree().GetFirstNodeInGroup("Player") as Node2D);

		Vector2 spawnPos = Vector2.Zero;
		if (level != null && targetPlayer != null)
		{
			spawnPos = level.GetNextEnemySpawnPosition(targetPlayer.GlobalPosition);
		}
		else if (targetPlayer != null)
		{
			float angle = (float)GD.RandRange(0, Math.PI * 2);
			Vector2 candidate = targetPlayer.GlobalPosition + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * 60.0f;
			spawnPos = level != null ? level.FindNearestFreeSpot(candidate) : candidate;
		}

		int eliteModInt = -1;
		if (!isBoss && makeElite)
		{
			Enemy.EliteModifier[] mods = new[]
			{
				Enemy.EliteModifier.Berserker,
				Enemy.EliteModifier.Frost,
				Enemy.EliteModifier.Inferno,
				Enemy.EliteModifier.Volatile
			};
			eliteModInt = (int)mods[GD.Randi() % mods.Length];
		}

		int netId = IsCoopSession && NetworkManager.Instance != null
			? NetworkManager.Instance.AllocateEntityNetId()
			: 0;

		SpawnEnemyByParams(netId, scenePath, spawnPos, isBoss, eliteModInt, levelIndex, isServerSpawn: true);
		if (IsCoopSession)
		{
			Rpc(nameof(RpcSpawnEnemy), netId, scenePath, spawnPos, isBoss, eliteModInt, levelIndex);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcSpawnEnemy(int netId, string scenePath, Vector2 spawnPos, bool isBoss, int eliteModInt, int levelIndex)
	{
		if (Multiplayer.GetRemoteSenderId() != 1) return;
		SpawnEnemyByParams(netId, scenePath, spawnPos, isBoss, eliteModInt, levelIndex, isServerSpawn: false);
	}

	private void SpawnEnemyByParams(int netId, string scenePath, Vector2 spawnPos, bool isBoss, int eliteModInt, int levelIndex, bool isServerSpawn)
	{
		PackedScene prefab = GD.Load<PackedScene>(scenePath) ?? EnemyPrefab ?? GD.Load<PackedScene>("res://scene/actors/orc_warrior.tscn");
		if (prefab == null) return;

		var enemy = prefab.Instantiate() as Node2D;
		if (enemy == null) return;

		if (netId > 0)
		{
			enemy.Name = $"Enemy_{netId}";
			if (enemy is Enemy netEnemy)
			{
				netEnemy.NetId = netId;
			}
		}

		enemy.GlobalPosition = spawnPos;
		if (isBoss && enemy is Enemy bossEnemy)
		{
			bossEnemy.Ready += () =>
			{
				if (GodotObject.IsInstanceValid(bossEnemy) && !bossEnemy.IsQueuedForDeletion())
				{
					bossEnemy.PromoteToBoss(levelIndex);
				}
			};
		}
		else if (eliteModInt > 0 && enemy is Enemy eliteEnemy)
		{
			var chosenMod = (Enemy.EliteModifier)eliteModInt;
			eliteEnemy.Ready += () =>
			{
				if (GodotObject.IsInstanceValid(eliteEnemy) && !eliteEnemy.IsQueuedForDeletion())
				{
					eliteEnemy.PromoteToElite(chosenMod, levelIndex);
				}
			};
		}

		Node parent = GetParent();
		if (parent == null || parent.IsQueuedForDeletion())
		{
			enemy.QueueFree();
			return;
		}
		parent.AddChild(enemy);

		if (isServerSpawn)
		{
			TrackActiveWaveEnemy(enemy);
		}
	}

	public void RegisterExtraActiveEnemy(Enemy enemy)
	{
		if (!IsServerAuthority || !_waveInProgress || enemy == null || !GodotObject.IsInstanceValid(enemy)) return;
		TrackActiveWaveEnemy(enemy);
	}

	private void TrackActiveWaveEnemy(Node2D enemy)
	{
		if (enemy == null || !GodotObject.IsInstanceValid(enemy)) return;
		ulong id = enemy.GetInstanceId();
		if (!_trackedWaveEnemies.Add(id)) return;
		_enemiesAlive++;
		enemy.TreeExiting += () => OnEnemyDied(enemy, id);
	}

	public void ServerSendLateWaveSyncToPeer(long peerId, int floorIndex)
	{
		if (!IsCoopSession || !IsServerAuthority || peerId <= 1) return;
		if (_waveInProgress)
		{
			RpcId(peerId, nameof(RpcOnWaveStarted), _currentWave > 0 ? _currentWave : floorIndex);
		}
		foreach (Enemy enemy in Enemy.GetCachedAliveEnemies(GetTree()))
		{
			if (enemy == null || !GodotObject.IsInstanceValid(enemy) || enemy.NetId <= 0 || enemy.HasDied || enemy.CurrentHealth <= 0) continue;
			if (enemy is MimicEnemy)
			{
				RpcId(peerId, nameof(RpcSpawnLateMimic), enemy.NetId, enemy.GlobalPosition, floorIndex);
				continue;
			}
			string scenePath = !string.IsNullOrEmpty(enemy.SceneFilePath) ? enemy.SceneFilePath : ResolveEnemyScenePath(enemy);
			int eliteInt = (!enemy.IsBoss && enemy.IsElite) ? (int)enemy.ActiveEliteModifier : -1;
			RpcId(peerId, nameof(RpcSpawnEnemy), enemy.NetId, scenePath, enemy.GlobalPosition, enemy.IsBoss, eliteInt, floorIndex);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcSpawnLateMimic(int netId, Vector2 pos, int floorIndex)
	{
		if (Multiplayer.GetRemoteSenderId() != 1) return;
		Node parent = GetParent();
		if (parent == null || parent.GetNodeOrNull($"Enemy_{netId}") != null) return;
		var mimic = new MimicEnemy(floorIndex)
		{
			NetId = netId,
			Name = $"Enemy_{netId}",
			GlobalPosition = pos
		};
		parent.AddChild(mimic);
	}

	private static string ResolveEnemyScenePath(Enemy enemy) => enemy switch
	{
		BigDemon => "res://scene/actors/big_demon.tscn",
		Quagmire => "res://scene/actors/quagmire.tscn",
		Ghost => "res://scene/actors/ghost.tscn",
		DarkCultist => "res://scene/actors/dark_cultist.tscn",
		Archer => "res://scene/actors/archer.tscn",
		Chort => "res://scene/actors/chort.tscn",
		_ => "res://scene/actors/orc_warrior.tscn"
	};

	private void OnEnemyDied(Node2D enemy, ulong trackedId)
	{
		if (!IsServerAuthority) return;
		if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
		if (!_trackedWaveEnemies.Remove(trackedId)) return;

		_enemiesAlive = Mathf.Max(0, _enemiesAlive - 1);
		Vector2 lastEnemyPos = (enemy is Enemy deadE && deadE.HasDied && IsInstanceValid(enemy))
			? enemy.GlobalPosition
			: Vector2.Zero;

		CallDeferred(nameof(CheckWaveCleared), lastEnemyPos);
	}

	private void CheckWaveCleared(Vector2 lastEnemyPos)
	{
		if (!IsServerAuthority) return;
		if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
		if (!_waveInProgress || _isSpawning || _enemiesToSpawn > 0 || _enemiesAlive > 0) return;

		var tree = GetTree();
		if (tree == null) return;
		var level = tree.GetFirstNodeInGroup("Level") as Level;
		Vector2 chestPos = lastEnemyPos != Vector2.Zero ? lastEnemyPos : Vector2.Zero;
		Vector2 stairsPos = Vector2.Zero;

		if (level != null)
		{
			chestPos = level.GetValidChestSpawnPosition(lastEnemyPos);
			stairsPos = level.PickRandomExitStairsPosition(chestPos);

			string rewardWeapon = GetWaveWeaponDrop(level.CurrentLevelIndex);
			if (!string.IsNullOrEmpty(rewardWeapon))
			{
				level.SpawnWeaponPickupAt(chestPos + new Vector2(0, 18), rewardWeapon);
			}
		}

		if (IsCoopSession)
		{
			Rpc(nameof(RpcOnWaveCleared), chestPos, stairsPos);
		}
		else
		{
			ApplyWaveClearedEffects(chestPos, stairsPos);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcOnWaveCleared(Vector2 chestPos, Vector2 stairsPos)
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (IsCoopSession && sender != 0 && sender != 1) return;
		ApplyWaveClearedEffects(chestPos, stairsPos);
	}

	private void ApplyWaveClearedEffects(Vector2 chestPos, Vector2 stairsPos)
	{
		_waveInProgress = false;
		MusicManager.Instance?.PlayMusic(MusicManager.AmbientTrackPath);
		GD.Print($"Wave {_currentWave} cleared!");

		ShowYouWon();

		var level = GetTree().GetFirstNodeInGroup("Level") as Level;
		level?.OnWaveCleared(chestPos, stairsPos);

		foreach (Player player in NetworkManager.GetAllPlayers(GetTree()))
		{
			player.OnWaveCleared();
		}
	}

	private string GetWaveWeaponDrop(int levelIndex)
	{
		if (!GameLogic.ShouldDropFloorWeapon(levelIndex))
		{
			return null;
		}

		int dropStep = levelIndex / 3;
		switch (dropStep)
		{
			case 1: return "res://data/weapons/revolver.tres";
			case 2: return "res://data/weapons/shotgun.tres";
			case 3: return "res://data/weapons/katana.tres";
			case 4: return "res://data/weapons/laser_cannon.tres";
			case 5: return "res://data/weapons/auto_rifle.tres";
			case 6: return "res://data/weapons/double_axe.tres";
			case 7: return "res://data/weapons/hunter_bow.tres";
			case 8: return "res://data/weapons/greatsword.tres";
			case 9: return "res://data/weapons/knight_sword.tres";
			default:
			{
				string[] pool = new[]
				{
					"res://data/weapons/katana.tres",
					"res://data/weapons/double_axe.tres",
					"res://data/weapons/greatsword.tres",
					"res://data/weapons/knight_sword.tres",
					"res://data/weapons/hunter_bow.tres",
					"res://data/weapons/auto_rifle.tres",
					"res://data/weapons/shotgun.tres",
					"res://data/weapons/revolver.tres",
					"res://data/weapons/magic_staff.tres",
					"res://data/weapons/laser_cannon.tres"
				};
				return pool[GD.Randi() % pool.Length];
			}
		}
	}

	private void ShowYouWon()
	{
		var level = GetTree()?.GetFirstNodeInGroup("Level") as Level;
		int floorIdx = level != null ? level.CurrentLevelIndex : 1;
		bool isBossFloor = GameLogic.IsMilestoneRelicFloor(floorIdx);

		if (_activeYouWonBanner != null && GodotObject.IsInstanceValid(_activeYouWonBanner))
		{
			_activeYouWonBanner.QueueFree();
		}
		var canvas = new CanvasLayer { Name = "WaveClearedBanner", Layer = 8 };
		_activeYouWonBanner = canvas;
		var rootControl = new Control
		{
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		rootControl.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		canvas.AddChild(rootControl);

		Vector2 viewSize = GetViewport().GetVisibleRect().Size;
		const float bannerW = 360.0f;
		const float bannerH = 60.0f;
		var banner = new PanelContainer
		{
			CustomMinimumSize = new Vector2(bannerW, bannerH),
			Size = new Vector2(bannerW, bannerH),
			Position = new Vector2((viewSize.X - bannerW) * 0.5f, 68.0f),
			PivotOffset = new Vector2(bannerW * 0.5f, bannerH * 0.5f),
			Scale = new Vector2(0.88f, 0.88f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		Color accent = isBossFloor ? DungeonVisuals.BrassGold : DungeonVisuals.Emerald;
		var style = DungeonVisuals.CreatePanelStyle(
			new Color(0.05f, 0.065f, 0.095f, 0.94f),
			accent,
			2, 5, 8,
			new Color(accent.R, accent.G, accent.B, 0.30f));
		style.ContentMarginLeft = 16;
		style.ContentMarginRight = 16;
		style.ContentMarginTop = 6;
		style.ContentMarginBottom = 6;
		banner.AddThemeStyleboxOverride("panel", style);
		DungeonVisuals.AttachFrameAccent(banner, accent, 4);

		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 1);
		banner.AddChild(vbox);

		var font = GameResourceCache.GetSilverFont();

		var titleLbl = new Label
		{
			Text = isBossFloor ? $"FLOOR {floorIdx} BOSS VANQUISHED!" : $"FLOOR {floorIdx} WAVE CLEARED!",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (font != null) titleLbl.AddThemeFontOverride("font", font);
		titleLbl.AddThemeFontSizeOverride("font_size", 22);
		titleLbl.AddThemeColorOverride("font_color", accent.Lightened(0.20f));
		DungeonVisuals.ApplyPixelOutline(titleLbl, 2);
		vbox.AddChild(titleLbl);

		var subLbl = new Label
		{
			Text = isBossFloor
				? "+1 SKILL POINT   •   CLAIM FREE RELIC AT ALTAR"
				: "+1 SKILL POINT   •   ALTAR SHOP & STAIRS OPEN",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (font != null) subLbl.AddThemeFontOverride("font", font);
		subLbl.AddThemeFontSizeOverride("font_size", 16);
		subLbl.AddThemeColorOverride("font_color", DungeonVisuals.Parchment);
		DungeonVisuals.ApplyPixelOutline(subLbl, 1);
		vbox.AddChild(subLbl);

		rootControl.AddChild(banner);
		AddChild(canvas);

		var tw = banner.CreateTween();
		tw.SetParallel(true);
		tw.TweenProperty(banner, "scale", Vector2.One, 0.22f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(banner, "modulate:a", 1.0f, 0.16f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.Chain().TweenInterval(2.6f);
		tw.Chain().SetParallel(true);
		tw.TweenProperty(banner, "position:y", 56.0f, 0.35f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenProperty(banner, "modulate:a", 0.0f, 0.35f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.Chain().TweenCallback(Callable.From(() =>
		{
			if (GodotObject.IsInstanceValid(canvas)) canvas.QueueFree();
		}));
	}
}
