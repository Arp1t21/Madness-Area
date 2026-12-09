using Godot;
using System;

/// <summary>
/// Rare disguised chest that ambushes the player when interacted with [E] or damaged,
/// transforming into a fast Mimic mini-boss that drops guaranteed coins and a weapon.
/// </summary>
public partial class MimicChest : Node2D, IInteractable
{
	public int LevelIndex { get; set; } = 1;

	private Sprite2D _sprite;
	private AtlasTexture _closedTex;
	private AtlasTexture _jawHalfTex;
	private AtlasTexture _jawOpenTex;
	private Label _promptLabel;
	private bool _woken = false;

	public override void _Ready()
	{
		AddToGroup("ArenaInteractable");
		AddToGroup("Mimics");
		ZIndex = 2;

		var sheet = GD.Load<Texture2D>("res://assets/objects/0x72_DungeonTilesetII_v1.7.png");
		_closedTex = new AtlasTexture { Atlas = sheet, Region = new Rect2(19 * 16, 26 * 16, 16, 16) };
		_jawHalfTex = new AtlasTexture { Atlas = sheet, Region = new Rect2(20 * 16, 27 * 16, 16, 16) };
		_jawOpenTex = new AtlasTexture { Atlas = sheet, Region = new Rect2(21 * 16, 27 * 16, 16, 16) };

		_sprite = new Sprite2D
		{
			Texture = _closedTex,
			TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
			Position = new Vector2(0, -4)
		};
		AddChild(_sprite);

		var shadow = new Sprite2D
		{
			Texture = GameResourceCache.GetRadialGlowTexture(
				new Color(0, 0, 0, 0.55f),
				new Color(0, 0, 0, 0),
				0.5f,
				24),
			Position = new Vector2(0, 3),
			Scale = new Vector2(0.65f, 0.25f),
			ZIndex = -1
		};
		AddChild(shadow);

		_promptLabel = new Label
		{
			Text = $"[{SettingsManager.GetActionKeyLabel("interact", "E")}] Open Chest",
			Visible = false
		};
		DungeonVisuals.StyleWorldPromptLabel(_promptLabel, DungeonVisuals.BrassGold, -25.0f);
		AddChild(_promptLabel);

		var interactArea = new Area2D
		{
			CollisionLayer = 0,
			CollisionMask = 16
		};
		interactArea.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = 18.0f } });
		interactArea.AreaEntered += area => CheckRange(area.GetParent(), true);
		interactArea.AreaExited += area => CheckRange(area.GetParent(), false);
		interactArea.BodyEntered += body => CheckRange(body, true);
		interactArea.BodyExited += body => CheckRange(body, false);
		AddChild(interactArea);

		var hitArea = new Area2D
		{
			CollisionLayer = 128,
			CollisionMask = 4
		};
		hitArea.AddChild(new CollisionShape2D
		{
			Shape = new RectangleShape2D { Size = new Vector2(14, 14) },
			Position = new Vector2(0, -4)
		});
		hitArea.AreaEntered += area =>
		{
			if (!_woken && IsServerAuthority && area != null && area.IsInGroup("PlayerWeapon"))
			{
				WakeUp();
			}
		};
		AddChild(hitArea);
	}

	private bool IsCoopSession => NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
	private bool IsServerAuthority => !IsCoopSession || (NetworkManager.Instance != null && NetworkManager.Instance.IsServerAuthority);

	private void CheckRange(Node node, bool entered)
	{
		if (node is Player p && p.IsLocalPlayer)
		{
			if (entered)
			{
				if (!_woken && !p.IsDead) p.RegisterInteractable(this);
			}
			else
			{
				p.UnregisterInteractable(this);
			}
		}
	}

	private void UnregisterFromLocalPlayer()
	{
		var local = NetworkManager.GetLocalPlayer(GetTree());
		local?.UnregisterInteractable(this);
	}

	public void Interact(Player player)
	{
		if (_woken) return;
		if (IsCoopSession && (player == null || !player.IsLocalPlayer || player.IsDead)) return;
		player?.UnregisterInteractable(this);
		if (IsCoopSession && !IsServerAuthority)
		{
			RpcId(1, nameof(RpcRequestWakeMimic));
			return;
		}
		WakeUp();
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcRequestWakeMimic()
	{
		if (!IsServerAuthority || _woken) return;
		int senderId = Multiplayer.GetRemoteSenderId();
		Player sender = NetworkManager.GetPlayerByPeerId(GetTree(), senderId);
		if (sender == null || !GodotObject.IsInstanceValid(sender) || sender.IsDead) return;
		if (sender.GlobalPosition.DistanceTo(GlobalPosition) > 64.0f) return;
		WakeUp();
	}

	private float _pendingWakeDamage = 0.0f;

	public void WakeUp(float initialDamage = 0.0f)
	{
		if (_woken) return;
		_pendingWakeDamage = Mathf.Max(0.0f, initialDamage);
		UnregisterFromLocalPlayer();
		if (IsCoopSession)
		{
			if (!IsServerAuthority) return;
			_woken = true;
			Rpc(nameof(RpcWakeMimicVisuals));
			return;
		}

		_woken = true;
		RunWakeUpSequenceAsync();
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcWakeMimicVisuals()
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (IsCoopSession && sender != 0 && sender != 1) return;
		_woken = true;
		UnregisterFromLocalPlayer();
		RunWakeUpSequenceAsync();
	}

	private async void RunWakeUpSequenceAsync()
	{
		if (_promptLabel != null) _promptLabel.Visible = false;

		var level = GetTree()?.GetFirstNodeInGroup("Level") as Level;
		int floorGenId = level != null ? level.FloorGenerationId : 0;

		Node host = GetParent();
		if (host != null)
		{
			host.AddChild(new ExpandingRingVfx(GlobalPosition, 26.0f, new Color(1.0f, 0.25f, 0.28f, 0.9f), 0.22f));
		}

		if (_sprite != null) _sprite.Texture = _jawHalfTex;
		var tree = GetTree();
		if (tree == null) return;
		await ToSignal(tree.CreateTimer(0.11f, processAlways: false), "timeout");
		if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
		if (level != null && GodotObject.IsInstanceValid(level) && level.FloorGenerationId != floorGenId) return;

		if (_sprite != null) _sprite.Texture = _jawOpenTex;
		tree = GetTree();
		if (tree == null) return;
		await ToSignal(tree.CreateTimer(0.11f, processAlways: false), "timeout");
		if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
		if (level != null && GodotObject.IsInstanceValid(level) && level.FloorGenerationId != floorGenId) return;

		if (IsCoopSession)
		{
			if (IsServerAuthority)
			{
				int netId = NetworkManager.Instance != null ? NetworkManager.Instance.AllocateEntityNetId() : 0;
				Rpc(nameof(RpcSpawnAwakenedMimic), netId, GlobalPosition, LevelIndex);
			}
			return;
		}

		SpawnMimicEnemyNode(0, GlobalPosition, LevelIndex, applyInitialDamage: true);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcSpawnAwakenedMimic(int netId, Vector2 spawnPos, int floorIdx)
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (IsCoopSession && sender != 0 && sender != 1) return;
		SpawnMimicEnemyNode(netId, spawnPos, floorIdx, applyInitialDamage: IsServerAuthority);
	}

	private void SpawnMimicEnemyNode(int netId, Vector2 spawnPos, int floorIdx, bool applyInitialDamage)
	{
		Node host = GetParent();
		var mimic = new MimicEnemy(floorIdx);
		if (netId > 0)
		{
			mimic.NetId = netId;
			mimic.Name = $"Enemy_{netId}";
		}
		mimic.GlobalPosition = spawnPos;
		if (host != null && GodotObject.IsInstanceValid(host) && !host.IsQueuedForDeletion())
		{
			host.AddChild(mimic);
			if (IsServerAuthority)
			{
				var waveMgr = GetTree()?.GetFirstNodeInGroup("WaveManager") as WaveManager;
				waveMgr?.RegisterExtraActiveEnemy(mimic);
				if (applyInitialDamage && _pendingWakeDamage > 0.01f)
				{
					mimic.TakeDamage(_pendingWakeDamage, spawnPos, 3.0f, false, false, NetworkManager.GetNearestAlivePlayer(GetTree(), spawnPos));
				}
			}
		}

		QueueFree();
	}

	public Vector2 GetInteractionPosition() => GlobalPosition;

	public void ShowPrompt(bool show)
	{
		if (_promptLabel != null && !_woken)
		{
			if (show)
			{
				_promptLabel.Text = $"[{SettingsManager.GetActionKeyLabel("interact", "E")}] Open Chest";
			}
			_promptLabel.Visible = show;
		}
	}
}

public partial class MimicEnemy : Enemy
{
	private readonly int _spawnFloor;

	public MimicEnemy() : this(1) { }

	public MimicEnemy(int floorIndex)
	{
		_spawnFloor = Math.Max(1, floorIndex);
		CollisionLayer = 64;
		CollisionMask = 1 | 32 | 64;
	}

	protected override Color WarningLabelColor => new Color(1.0f, 0.28f, 0.35f);
	protected override int FallbackFloorIndex => _spawnFloor;

	public override void _Ready()
	{
		// Base mini-boss stats (floor tier HP/Damage scaling and co-op scaling are applied once inside Enemy._Ready)
		Config = new EnemyData
		{
			EnemyName = "Treasure Mimic",
			Speed = 64.0f,
			MaxHealth = 62,
			Damage = 12.0f,
			AttackRange = 22.0f,
			PreAttackDelay = 0.28f,
			StopDuration = 0.45f,
			CoinDropChance = 1.0f,
			ManaCrystalDropChance = 0.65f,
			DamageNumberColor = new Color(1.0f, 0.85f, 0.25f),
			FlashColor = new Color(1.0f, 0.3f, 0.25f)
		};
		AttackConfig = GameDataRegistry.LoadFreshWeapon("res://data/weapons/enemies/orc_melee.tres")
			?? GD.Load<WeaponData>("res://data/weapons/enemies/orc_melee.tres");

		var sheet = GD.Load<Texture2D>("res://assets/objects/0x72_DungeonTilesetII_v1.7.png");
		var frames = new SpriteFrames();
		frames.AddAnimation("Idle");
		frames.SetAnimationSpeed("Idle", 6.0);
		frames.AddFrame("Idle", new AtlasTexture { Atlas = sheet, Region = new Rect2(19 * 16, 27 * 16, 16, 16) });
		frames.AddFrame("Idle", new AtlasTexture { Atlas = sheet, Region = new Rect2(20 * 16, 27 * 16, 16, 16) });

		frames.AddAnimation("Run");
		frames.SetAnimationSpeed("Run", 11.0);
		frames.AddFrame("Run", new AtlasTexture { Atlas = sheet, Region = new Rect2(19 * 16, 27 * 16, 16, 16) });
		frames.AddFrame("Run", new AtlasTexture { Atlas = sheet, Region = new Rect2(20 * 16, 27 * 16, 16, 16) });
		frames.AddFrame("Run", new AtlasTexture { Atlas = sheet, Region = new Rect2(21 * 16, 27 * 16, 16, 16) });

		var animSprite = new AnimatedSprite2D
		{
			Name = "AnimatedSprite2D",
			SpriteFrames = frames,
			Animation = "Idle",
			Position = new Vector2(0, -8),
			TextureFilter = CanvasItem.TextureFilterEnum.Nearest
		};
		AddChild(animSprite);

		var hitBox = new Area2D
		{
			Name = "Area2DHitBox",
			CollisionLayer = 0,
			CollisionMask = 4
		};
		hitBox.AddToGroup("enemy");
		hitBox.AddChild(new CollisionShape2D
		{
			Shape = new RectangleShape2D { Size = new Vector2(13, 13) },
			Position = new Vector2(0, -7)
		});
		AddChild(hitBox);

		AddChild(new CollisionShape2D
		{
			Shape = new RectangleShape2D { Size = new Vector2(10, 10) },
			Position = new Vector2(0, -6)
		});

		base._Ready();
		animSprite.Play("Idle");
		SetupGlowLight(
			"MimicLight",
			new Vector2(0, -8),
			new Color(1.0f, 0.65f, 0.22f, 1.0f),
			0.75f,
			new Color(1.0f, 0.8f, 0.35f, 1.0f),
			new Color(1.0f, 0.45f, 0.1f, 0.45f),
			0.45f,
			64);
	}

	protected override void TickEnemyAI(double delta)
	{
		if (StepEnemyActionState(delta))
		{
			float dist = GlobalPosition.DistanceTo(_player.GlobalPosition);
			UpdateMeleeChaseVelocity(delta, 8.0f, 20.0f, 1.15f, 0.06f);
			if (_cancelAttackCooldown <= 0 && _attackController != null && _attackController.CanAttack())
			{
				if (dist <= Config.AttackRange)
				{
					StartAttackPreparation();
				}
			}
		}

		MoveAndSlide();
	}

	protected override void Die()
	{
		if (!IsServerAuthority || _hasDied) return;
		Vector2 dropPos = GlobalPosition;
		Node parentNode = GetParent();
		base.Die();

		if (parentNode != null)
		{
			var level = GetTree()?.GetFirstNodeInGroup("Level") as Level;
			string[] mimicWeapons = new[]
			{
				"res://data/weapons/laser_cannon.tres",
				"res://data/weapons/katana.tres",
				"res://data/weapons/shotgun.tres",
				"res://data/weapons/auto_rifle.tres",
				"res://data/weapons/greatsword.tres",
				"res://data/weapons/magic_staff.tres"
			};
			string pickedWeapon = mimicWeapons[GD.Randi() % mimicWeapons.Length];
			level?.SpawnWeaponPickupAt(dropPos, pickedWeapon);

			if (IsCoopSession)
			{
				for (int i = 0; i < 4; i++)
				{
					Vector2 coinPos = dropPos + new Vector2((float)GD.RandRange(-10, 10), (float)GD.RandRange(-10, 10));
					level?.ServerSpawnPickupDrop(coinPos, isMana: false);
				}
				return;
			}

			var coinPrefab = GD.Load<PackedScene>("res://scene/objects/coin.tscn");
			if (coinPrefab != null)
			{
				for (int i = 0; i < 4; i++)
				{
					var c = coinPrefab.Instantiate() as Node2D;
					if (c != null)
					{
						Vector2 rawPos = dropPos + new Vector2((float)GD.RandRange(-10, 10), (float)GD.RandRange(-10, 10));
						c.GlobalPosition = level != null ? level.FindNearestFreeSpot(rawPos) : rawPos;
						parentNode.CallDeferred("add_child", c);
					}
				}
			}
		}
	}
}
