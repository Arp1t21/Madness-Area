using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class AttackController : Node2D
{
	[Export] public WeaponData CurrentWeapon;

	private Timer _timer;
	private bool _canAttack = true;
	private Player _player;

	private Sprite2D _weaponSpriteNode;
	private AnimatedSprite2D _animSpriteNode;
	private AnimationPlayer _animPlayer;
	private Node2D _visualContainer;
	private Area2D _cachedWeaponArea;
	private CollisionShape2D _cachedWeaponShape;
	private RangedWeaponVisual _rangedVisual;
	private MeleeWeaponVisual _meleeVisual;
	private System.Collections.Generic.HashSet<ulong> _hitEnemies = new System.Collections.Generic.HashSet<ulong>();
	private readonly Dictionary<ulong, double> _multiHitNextAllowedSec = new Dictionary<ulong, double>();
	private float _multiHitPollTimer = 0.0f;
	private double _lastServerRemoteAttackSec = -10.0;

	private int _currentAmmo = 0;
	private bool _ammoInitialized = false;
	private bool _isReloading = false;
	private int _reloadToken = 0;
	private float _reloadElapsed = 0.0f;
	private bool _playedEmptySoundThisPress = false;
	private WeaponData _instantiatedWeapon;
	private PackedScene _instantiatedVisualPrefab;
	private string _instantiatedWeaponPath = "";
	private readonly List<Sprite2D> _cachedSlashSprites = new List<Sprite2D>();
	private Marker2D _cachedMuzzle;
	private CpuParticles2D _cachedSleeveParticles;

	private bool _laserTriggerHeld = false;
	private bool _remoteLaserActiveSent = false;
	private double _nextLaserTickTimeSec = 0.0;
	private float _laserSoundCooldown = 0.0f;
	private float _laserNoManaWarnCooldown = 0.0f;
	private Line2D _laserOuterLine;
	private Line2D _laserCoreLine;
	private PointLight2D _laserEndLight;

	// Reusable per-tick buffers for UpdateContinuousLaser to avoid GC churn at 60 Hz
	private readonly Godot.Collections.Array<Rid> _laserExcludeRids = new Godot.Collections.Array<Rid>();
	private readonly List<Vector2> _laserPoints = new List<Vector2>(8);
	private readonly List<(Vector2 start, Vector2 end)> _laserSegments = new List<(Vector2, Vector2)>(8);
	private readonly List<(Vector2 pos, Vector2 norm)> _laserBouncePoints = new List<(Vector2, Vector2)>(4);
	private readonly List<Enemy> _laserEnemies = new List<Enemy>(32);
	private readonly HashSet<ulong> _laserDirectHitIds = new HashSet<ulong>();
	private readonly List<Vector2> _laserSplashCenters = new List<Vector2>(16);
	private readonly HashSet<ulong> _laserSplashHitIds = new HashSet<ulong>();

	public int CurrentAmmo => _currentAmmo;
	public int MaxAmmo => CurrentWeapon?.MaxAmmo ?? 0;
	public bool IsReloading => _isReloading;
	public bool UsesAmmo => CurrentWeapon != null && CurrentWeapon.UsesAmmo;
	public float ReloadProgress => (_isReloading && CurrentWeapon != null && CurrentWeapon.ReloadTime > 0.01f)
		? Mathf.Clamp(_reloadElapsed / CurrentWeapon.ReloadTime, 0f, 1f)
		: 0f;

	public bool IsAttacking
	{
		get
		{
			bool isPlayerPlaying = _animPlayer != null && _animPlayer.IsPlaying() && _animPlayer.CurrentAnimation != "RESET" && _animPlayer.CurrentAnimation != "reload";
			bool isSpritePlaying = _animSpriteNode != null && _animSpriteNode.IsPlaying() && _animSpriteNode.Animation != "idle" && _animSpriteNode.Animation != "reload";
			return isPlayerPlaying || isSpritePlaying;
		}
	}

	public bool CanAttack()
	{
		if (!_canAttack || IsAttacking || _isReloading) return false;
		if (_isPlayerOwned && _player != null && CurrentWeapon != null)
		{
			if (_player.CurrentMana < CurrentWeapon.ManaCost) return false;
		}
		return true;
	}

	private bool IsCoopSession => NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
	private bool IsCoopLocalShooter => IsCoopSession && _isPlayerOwned && _player != null && GodotObject.IsInstanceValid(_player) && _player.IsLocalPlayer;

	public void Deactivate()
	{
		if (_remoteLaserActiveSent && IsCoopLocalShooter)
		{
			Rpc(nameof(RpcSetRemoteLaserActive), false);
			_remoteLaserActiveSent = false;
		}
		Visible = false;
		SetProcess(false);
		SetPhysicsProcess(false);
		if (GodotObject.IsInstanceValid(_animPlayer))
		{
			// keepState: true avoids synchronously toggling CollisionShape2D.Disabled during physics query flush
			_animPlayer.Stop(true);
			_animPlayer.SpeedScale = 1.0f;
			CallDeferred(nameof(ResetStoppedAnimDeferred));
		}
		if (GodotObject.IsInstanceValid(_animSpriteNode))
		{
			_animSpriteNode.Stop();
			_animSpriteNode.SpeedScale = 1.0f;
		}
		_reloadToken++;
		_isReloading = false;
		_reloadElapsed = 0.0f;
		_laserTriggerHeld = false;
		StopLaserVisuals();

		if (GodotObject.IsInstanceValid(_visualContainer))
		{
			var area = _visualContainer.GetNodeOrNull<Area2D>("Area2D") ??
					   _visualContainer.GetChildren().Cast<Node>().OfType<Area2D>().FirstOrDefault();
			if (area != null)
			{
				var shape = area.GetNodeOrNull<CollisionShape2D>("CollisionShape2D") ??
							area.GetChildren().Cast<Node>().OfType<CollisionShape2D>().FirstOrDefault();
				if (shape != null)
				{
					shape.SetDeferred("disabled", true);
				}
			}
		}

		_hitEnemies.Clear();
		_multiHitNextAllowedSec.Clear();
		_playedEmptySoundThisPress = false;
	}

	private void ResetStoppedAnimDeferred()
	{
		if (!Visible && GodotObject.IsInstanceValid(_animPlayer) && !_animPlayer.IsPlaying())
		{
			_animPlayer.Stop(false);
		}
	}

	public void ResetAmmoForNewWeapon()
	{
		_ammoInitialized = false;
		_reloadToken++;
		_isReloading = false;
		_reloadElapsed = 0.0f;
		_canAttack = true;
		_timer?.Stop();
		_hitEnemies.Clear();
		_multiHitNextAllowedSec.Clear();
	}

	public override void _ExitTree()
	{
		_reloadToken++;
		StopLaserVisuals();
		base._ExitTree();
	}

	public void SetContinuousTriggerHeld(bool held)
	{
		if (CurrentWeapon == null || !CurrentWeapon.IsContinuousLaser)
		{
			if (_remoteLaserActiveSent && IsCoopLocalShooter)
			{
				Rpc(nameof(RpcSetRemoteLaserActive), false);
				_remoteLaserActiveSent = false;
			}
			_laserTriggerHeld = false;
			StopLaserVisuals();
			return;
		}

		_laserTriggerHeld = held;
		if (!held)
		{
			StopLaserVisuals();
			if (_remoteLaserActiveSent && IsCoopLocalShooter)
			{
				Rpc(nameof(RpcSetRemoteLaserActive), false);
				_remoteLaserActiveSent = false;
			}
		}
		else if (!_remoteLaserActiveSent && IsCoopLocalShooter)
		{
			Rpc(nameof(RpcSetRemoteLaserActive), true);
			_remoteLaserActiveSent = true;
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcSetRemoteLaserActive(bool active)
	{
		if (!_isPlayerOwned || _player == null || Multiplayer.GetRemoteSenderId() != _player.PeerId) return;
		if (active && _player.IsDead) return;
		_laserTriggerHeld = active;
		if (!active)
		{
			StopLaserVisuals();
		}
	}

	private float GetEffectiveAttackCooldown()
	{
		float baseCd = CurrentWeapon != null ? Mathf.Max(0.01f, CurrentWeapon.AttackCooldown) : 0.35f;
		if (_isPlayerOwned && _player != null && GodotObject.IsInstanceValid(_player))
		{
			baseCd /= Mathf.Max(1.0f, _player.GetMadnessAttackRateMultiplier());
		}
		else if (_ownerNode is Enemy enemy && GodotObject.IsInstanceValid(enemy))
		{
			baseCd /= Mathf.Max(1.0f, enemy.FloorAttackSpeedMultiplier);
		}
		return Mathf.Max(0.03f, baseCd);
	}

	private Node2D _ownerNode;
	private AnimatedSprite2D _ownerSprite;
	public Node2D OwnerNode => _ownerNode;

	public override void _Ready()
	{
		_timer = GetNode<Timer>("Timer");
		_timer.Timeout += () => _canAttack = true;

		Node pNode = GetParent();
		while (pNode != null)
		{
			if (pNode is CharacterBody2D cb)
			{
				_ownerNode = cb;
				_ownerSprite = cb.GetNodeOrNull<AnimatedSprite2D>("AnimatedSprite2D");
				break;
			}
			pNode = pNode.GetParent();
		}

		_player = _ownerNode as Player;

		ApplyWeaponSettings();
	}

	private bool _isPlayerOwned = false;

	public void AddBonusAmmo(int amount)
	{
		if (CurrentWeapon != null)
		{
			_currentAmmo = Mathf.Clamp(_currentAmmo + amount, 0, CurrentWeapon.MaxAmmo);
		}
	}

	public void ApplyWeaponSettings(bool preserveLaserState = false)
	{
		if (CurrentWeapon == null || _timer == null)
		{
			SetProcess(false);
			SetPhysicsProcess(false);
			return;
		}

		string newWeaponPath = CurrentWeapon.GetEffectiveResourcePath() ?? "";
		bool weaponIdentityChanged = _instantiatedWeapon == null
			|| (!string.IsNullOrEmpty(newWeaponPath) && !string.Equals(_instantiatedWeaponPath, newWeaponPath, StringComparison.OrdinalIgnoreCase))
			|| (string.IsNullOrEmpty(newWeaponPath) && _instantiatedWeapon != CurrentWeapon);

		bool keepLaser = preserveLaserState && !weaponIdentityChanged && CurrentWeapon.IsContinuousLaser && _laserTriggerHeld;
		if (!keepLaser)
		{
			if (_remoteLaserActiveSent && IsCoopLocalShooter)
			{
				Rpc(nameof(RpcSetRemoteLaserActive), false);
				_remoteLaserActiveSent = false;
			}
			_laserTriggerHeld = false;
			StopLaserVisuals();
		}

		_timer.WaitTime = Mathf.Max(0.01f, CurrentWeapon.AttackCooldown);

		if (!_ammoInitialized || weaponIdentityChanged)
		{
			_currentAmmo = CurrentWeapon.MaxAmmo;
			_ammoInitialized = true;
			_reloadToken++;
			_isReloading = false;
			_reloadElapsed = 0.0f;
			if (weaponIdentityChanged)
			{
				_canAttack = true;
				_timer.Stop();
			}
		}
		else
		{
			_currentAmmo = Mathf.Clamp(_currentAmmo, 0, CurrentWeapon.MaxAmmo);
		}

		_isPlayerOwned = false;
		Node pNode = GetParent();
		while (pNode != null)
		{
			if (pNode is Player)
			{
				_isPlayerOwned = true;
				break;
			}
			pNode = pNode.GetParent();
		}

		bool visualPrefabChanged = _instantiatedVisualPrefab != CurrentWeapon.WeaponVisualPrefab;
		if (_visualContainer != null && (weaponIdentityChanged || visualPrefabChanged))
		{
			_visualContainer.QueueFree();
			_visualContainer = null;
			_cachedWeaponArea = null;
			_cachedWeaponShape = null;
			_rangedVisual = null;
			_meleeVisual = null;
			_weaponSpriteNode = null;
			_animSpriteNode = null;
			_animPlayer = null;
			_cachedSlashSprites.Clear();
			_cachedMuzzle = null;
			_cachedSleeveParticles = null;
		}

		_instantiatedWeapon = CurrentWeapon;
		_instantiatedWeaponPath = newWeaponPath;

		if (_visualContainer == null && CurrentWeapon.WeaponVisualPrefab != null)
		{
			_visualContainer = CurrentWeapon.WeaponVisualPrefab.Instantiate() as Node2D;
			AddChild(_visualContainer);
			_instantiatedVisualPrefab = CurrentWeapon.WeaponVisualPrefab;

			_rangedVisual = _visualContainer as RangedWeaponVisual ?? _visualContainer.GetNodeOrNull<RangedWeaponVisual>(".");
			_meleeVisual = _visualContainer as MeleeWeaponVisual ?? _visualContainer.GetNodeOrNull<MeleeWeaponVisual>(".");

			_weaponSpriteNode = _visualContainer.GetNodeOrNull<Sprite2D>("WeaponSprite") ??
								_visualContainer.GetNodeOrNull<Sprite2D>("SpriteDagger") ??
								_visualContainer.GetNodeOrNull<Sprite2D>("SpriteAxe");

			_animSpriteNode = _visualContainer.GetNodeOrNull<AnimatedSprite2D>("WeaponSprite") ??
							  _visualContainer.GetNodeOrNull<AnimatedSprite2D>("AnimatedSprite2D") ??
							  _visualContainer.GetChildren().Cast<Node>().OfType<AnimatedSprite2D>().FirstOrDefault();

			if (_animSpriteNode != null)
			{
				var capturedSprite = _animSpriteNode;
				capturedSprite.AnimationFinished += () =>
				{
					if (!GodotObject.IsInstanceValid(this) || !GodotObject.IsInstanceValid(capturedSprite) || capturedSprite.SpriteFrames == null) return;
					if (_isReloading && capturedSprite.Animation == "reload") return;
					if (capturedSprite.Animation != "idle" && capturedSprite.SpriteFrames.HasAnimation("idle"))
					{
						capturedSprite.Play("idle");
					}
				};
				capturedSprite.AnimationLooped += () =>
				{
					if (!GodotObject.IsInstanceValid(this) || !GodotObject.IsInstanceValid(capturedSprite) || capturedSprite.SpriteFrames == null) return;
					if (_isReloading && capturedSprite.Animation == "reload") return;
					if (capturedSprite.Animation != "idle" && capturedSprite.SpriteFrames.HasAnimation("idle"))
					{
						capturedSprite.Play("idle");
					}
				};
			}

			_animPlayer = _visualContainer.GetNodeOrNull<AnimationPlayer>("AnimationPlayer") ??
						  _visualContainer.GetChildren().Cast<Node>().OfType<AnimationPlayer>().FirstOrDefault();

			_cachedMuzzle = _visualContainer.GetNodeOrNull<Marker2D>("Muzzle") ??
							_visualContainer.GetChildren().Cast<Node>().OfType<Marker2D>().FirstOrDefault();
			_cachedSleeveParticles = _visualContainer.GetNodeOrNull<CpuParticles2D>("CPUParticles2DSleeve") ??
									 _visualContainer.GetNodeOrNull<CpuParticles2D>("CPUParticles2D");
			_cachedSlashSprites.Clear();
			CollectSlashSprites(_visualContainer);

			var area = _visualContainer.GetNodeOrNull<Area2D>("Area2D") ??
					   _visualContainer.GetChildren().Cast<Node>().OfType<Area2D>().FirstOrDefault();
			_cachedWeaponArea = area;
			_cachedWeaponShape = null;
			if (area != null)
			{
				_cachedWeaponShape = area.GetNodeOrNull<CollisionShape2D>("CollisionShape2D") ??
									 area.GetChildren().Cast<Node>().OfType<CollisionShape2D>().FirstOrDefault();
				string ownerGroup = _isPlayerOwned ? "PlayerWeapon" : "EnemyWeapon";
				string wrongGroup = _isPlayerOwned ? "EnemyWeapon" : "PlayerWeapon";
				if (area.IsInGroup(wrongGroup)) area.RemoveFromGroup(wrongGroup);
				if (!area.IsInGroup(ownerGroup)) area.AddToGroup(ownerGroup);
				area.CollisionLayer = _isPlayerOwned ? 4u : 2u;
				area.CollisionMask = _isPlayerOwned ? 64u : 32u;
			}
		}

		if (GodotObject.IsInstanceValid(_animSpriteNode) && _animSpriteNode.SpriteFrames != null && _animSpriteNode.SpriteFrames.HasAnimation("idle") && !_isReloading)
		{
			_animSpriteNode.Play("idle");
		}
		if (GodotObject.IsInstanceValid(_animPlayer) && _animPlayer.HasAnimation("RESET") && !IsAttacking)
		{
			_animPlayer.Play("RESET");
			_animPlayer.Advance(0.0);
		}
		HideCachedSlashes();

		SetProcess(Visible);
		SetPhysicsProcess(Visible);
	}

	public override void _Process(double delta)
	{
		if (!Visible) return;

		if (_isReloading)
		{
			_reloadElapsed += (float)delta;
		}

		if (!IsAttacking)
		{
			HideCachedSlashes();
		}

		if (!(CurrentWeapon != null && !CurrentWeapon.IsRanged && IsAttacking))
		{
			UpdateWeaponOrientation(GetTargetPosition());
		}

		if (IsInstanceValid(_ownerSprite))
		{
			Vector2 pos = Position;
			pos.X = _ownerSprite.FlipH ? -2.0f : 2.0f;
			pos.Y = -4.0f;
			Position = pos;
		}

		if (_isPlayerOwned && (_player == null || _player.IsLocalPlayer))
		{
			if (!Input.IsActionPressed("attack"))
			{
				_playedEmptySoundThisPress = false;
			}
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!Visible) return;
		float dt = (float)delta;
		UpdateContinuousLaser(dt);
		PollMeleeMultiHitCleave(dt);
	}

	private void PollMeleeMultiHitCleave(float dt)
	{
		if (!_isPlayerOwned || CurrentWeapon == null || CurrentWeapon.IsRanged || !CurrentWeapon.AllowMultiHit || !IsAttacking)
		{
			_multiHitPollTimer = 0.0f;
			return;
		}
		if (IsCoopSession && (NetworkManager.Instance == null || !NetworkManager.Instance.IsServerAuthority)) return;
		if (!GodotObject.IsInstanceValid(_cachedWeaponArea)) return;
		if (GodotObject.IsInstanceValid(_cachedWeaponShape) && _cachedWeaponShape.Disabled) return;

		_multiHitPollTimer -= dt;
		if (_multiHitPollTimer > 0.0f) return;
		_multiHitPollTimer = 0.05f;

		foreach (Node2D body in _cachedWeaponArea.GetOverlappingBodies())
		{
			if (body is Enemy enemy && GodotObject.IsInstanceValid(enemy) && enemy.CurrentHealth > 0 && !enemy.HasDied)
			{
				enemy._on_area_2d_area_entered(_cachedWeaponArea);
			}
		}
	}

	private void StopLaserVisuals()
	{
		if (GodotObject.IsInstanceValid(_laserOuterLine)) _laserOuterLine.QueueFree();
		if (GodotObject.IsInstanceValid(_laserCoreLine)) _laserCoreLine.QueueFree();
		if (GodotObject.IsInstanceValid(_laserEndLight)) _laserEndLight.QueueFree();
		_laserOuterLine = null;
		_laserCoreLine = null;
		_laserEndLight = null;
	}

	private void EnsureLaserVisualNodes()
	{
		Node vfxHost = GetTree()?.CurrentScene ?? GetTree()?.Root;
		if (vfxHost == null) return;

		if (!GodotObject.IsInstanceValid(_laserOuterLine))
		{
			_laserOuterLine = new Line2D
			{
				Width = 6.5f,
				DefaultColor = new Color(0.24f, 0.92f, 1.0f, 0.45f),
				BeginCapMode = Line2D.LineCapMode.Round,
				EndCapMode = Line2D.LineCapMode.Round,
				JointMode = Line2D.LineJointMode.Round,
				ZIndex = 11,
				Material = GameResourceCache.GetUnshadedMaterial()
			};
			vfxHost.AddChild(_laserOuterLine);
		}

		if (!GodotObject.IsInstanceValid(_laserCoreLine))
		{
			_laserCoreLine = new Line2D
			{
				Width = 2.4f,
				DefaultColor = new Color(0.92f, 0.99f, 1.0f, 0.96f),
				BeginCapMode = Line2D.LineCapMode.Round,
				EndCapMode = Line2D.LineCapMode.Round,
				JointMode = Line2D.LineJointMode.Round,
				ZIndex = 12,
				Material = GameResourceCache.GetUnshadedMaterial()
			};
			vfxHost.AddChild(_laserCoreLine);
		}

		if (!GodotObject.IsInstanceValid(_laserEndLight))
		{
			_laserEndLight = new PointLight2D
			{
				Texture = GameResourceCache.GetRadialGlowTexture(
					new Color(1f, 1f, 1f, 1f),
					new Color(1f, 1f, 1f, 0.35f),
					0.45f,
					64),
				Color = new Color(0.32f, 0.94f, 1.0f, 1.0f),
				Energy = 0.85f,
				TextureScale = 0.72f,
				BlendMode = Light2D.BlendModeEnum.Add,
				RangeItemCullMask = 3
			};
			vfxHost.AddChild(_laserEndLight);
		}
	}

	private void UpdateContinuousLaser(float dt)
	{
		if (_laserSoundCooldown > 0.0f) _laserSoundCooldown = Mathf.Max(0.0f, _laserSoundCooldown - dt);
		if (_laserNoManaWarnCooldown > 0.0f) _laserNoManaWarnCooldown = Mathf.Max(0.0f, _laserNoManaWarnCooldown - dt);

		if (!_isPlayerOwned || !Visible || _isReloading || CurrentWeapon == null || !CurrentWeapon.IsContinuousLaser || !_laserTriggerHeld || _player == null || !GodotObject.IsInstanceValid(_player) || _player.CurrentHealth <= 0)
		{
			StopLaserVisuals();
			if (_remoteLaserActiveSent && IsCoopLocalShooter)
			{
				Rpc(nameof(RpcSetRemoteLaserActive), false);
				_remoteLaserActiveSent = false;
			}
			return;
		}

		float manaDrain = Mathf.Max(0.0f, CurrentWeapon.ManaCost) * dt;
		if (manaDrain > 0.0001f && _player.CurrentMana < Mathf.Max(0.05f, manaDrain))
		{
			if (_player.IsLocalPlayer && _laserNoManaWarnCooldown <= 0.0f)
			{
				_player.ShowNoManaWarning();
				_laserNoManaWarnCooldown = 0.65f;
			}
			StopLaserVisuals();
			if (_remoteLaserActiveSent && IsCoopLocalShooter)
			{
				Rpc(nameof(RpcSetRemoteLaserActive), false);
				_remoteLaserActiveSent = false;
			}
			return;
		}

		if (_player.IsLocalPlayer && manaDrain > 0.0f)
		{
			_player.CurrentMana = Mathf.Max(0.0f, _player.CurrentMana - manaDrain);
			if (!_remoteLaserActiveSent && IsCoopLocalShooter)
			{
				Rpc(nameof(RpcSetRemoteLaserActive), true);
				_remoteLaserActiveSent = true;
			}
		}
		else if (_player.IsLocalPlayer && !_remoteLaserActiveSent && IsCoopLocalShooter)
		{
			Rpc(nameof(RpcSetRemoteLaserActive), true);
			_remoteLaserActiveSent = true;
		}

		Vector2 targetPos = GetTargetPosition();
		UpdateWeaponOrientation(targetPos);

		Vector2 ownerPos = _ownerNode != null && GodotObject.IsInstanceValid(_ownerNode) ? _ownerNode.GlobalPosition : GlobalPosition;
		Vector2 muzzlePos = GetMuzzleGlobalPosition();
		Vector2 dir = targetPos - muzzlePos;
		if (dir.LengthSquared() < 0.0001f)
		{
			dir = Vector2.Right.Rotated(GlobalRotation);
		}
		else
		{
			dir = dir.Normalized();
		}

		// Layer 1u contains exclusively world walls/columns
		_laserExcludeRids.Clear();

		var spaceState = GetWorld2D()?.DirectSpaceState;
		if (spaceState != null && ownerPos.DistanceSquaredTo(muzzlePos) > 0.25f)
		{
			var preQuery = PhysicsRayQueryParameters2D.Create(ownerPos, muzzlePos, 1u);
			preQuery.Exclude = _laserExcludeRids;
			var preHit = spaceState.IntersectRay(preQuery);
			if (preHit.Count > 0)
			{
				Vector2 p = preHit["position"].AsVector2();
				Vector2 n = preHit["normal"].AsVector2();
				if (n.LengthSquared() > 0.01f) muzzlePos = p + n.Normalized() * 0.5f;
				else muzzlePos = ownerPos;
			}
		}

		bool hasPrism = _player.HasRelic(GameLogic.RelicPrismLens);
		int maxBounces = hasPrism ? 3 : 0;
		float maxTotalRange = (CurrentWeapon.AttackRange > 0 ? CurrentWeapon.AttackRange : 360.0f) * (hasPrism ? 1.45f : 1.0f);
		float remainingRange = maxTotalRange;

		_laserPoints.Clear();
		_laserPoints.Add(muzzlePos);
		_laserSegments.Clear();
		_laserBouncePoints.Clear();
		Vector2 segStart = muzzlePos;
		Vector2 segDir = dir;
		bool endHitWall = false;

		for (int b = 0; b <= maxBounces && remainingRange > 1.0f; b++)
		{
			Vector2 rayEnd = segStart + segDir * remainingRange;
			bool bouncedThisStep = false;
			if (spaceState != null)
			{
				Vector2 probeStart = segStart;
				for (int skip = 0; skip < 8; skip++)
				{
					var query = PhysicsRayQueryParameters2D.Create(probeStart, rayEnd, 1u);
					query.Exclude = _laserExcludeRids;
					var hit = spaceState.IntersectRay(query);
					if (hit.Count == 0) break;

					var colliderObj = hit["collider"].Obj;
					if (colliderObj is Enemy || colliderObj is Player)
					{
						if (colliderObj is CollisionObject2D skipCo)
						{
							_laserExcludeRids.Add(skipCo.GetRid());
							probeStart = hit["position"].AsVector2() + segDir * 0.5f;
							continue;
						}
					}

					Vector2 hitPos = hit["position"].AsVector2();
					Vector2 hitNorm = hit["normal"].AsVector2();
					hitNorm = hitNorm.LengthSquared() > 0.01f ? hitNorm.Normalized() : -segDir;

					_laserSegments.Add((segStart, hitPos));
					_laserPoints.Add(hitPos);
					remainingRange -= segStart.DistanceTo(hitPos);
					_laserBouncePoints.Add((hitPos, hitNorm));
					endHitWall = true;

					if (b < maxBounces && remainingRange > 4.0f)
					{
						segDir = segDir.Bounce(hitNorm).Normalized();
						segStart = hitPos + hitNorm * 0.75f;
						endHitWall = false;
						bouncedThisStep = true;
					}
					break;
				}
			}

			if (bouncedThisStep) continue;
			if (!endHitWall)
			{
				_laserSegments.Add((segStart, rayEnd));
				_laserPoints.Add(rayEnd);
			}
			break;
		}

		EnsureLaserVisualNodes();
		Color beamColor = CurrentWeapon.LaserColor.A > 0.01f
			? CurrentWeapon.LaserColor
			: new Color(0.24f, 0.92f, 1.0f, 1.0f);
		if (hasPrism)
		{
			beamColor = beamColor.Lerp(new Color(0.65f, 0.48f, 1.0f, 1.0f), 0.25f);
		}
		float pulse = 1.0f + 0.16f * Mathf.Sin((float)Time.GetTicksMsec() * 0.032f);
		Vector2[] pointsArray = _laserPoints.ToArray();

		if (GodotObject.IsInstanceValid(_laserOuterLine))
		{
			_laserOuterLine.Points = pointsArray;
			_laserOuterLine.Width = (hasPrism ? 8.0f : 6.4f) * pulse;
			_laserOuterLine.DefaultColor = new Color(beamColor.R, beamColor.G, beamColor.B, 0.45f);
		}
		if (GodotObject.IsInstanceValid(_laserCoreLine))
		{
			_laserCoreLine.Points = pointsArray;
			_laserCoreLine.Width = 2.4f * pulse;
			_laserCoreLine.DefaultColor = new Color(0.94f, 0.99f, 1.0f, 0.96f);
		}
		if (GodotObject.IsInstanceValid(_laserEndLight))
		{
			_laserEndLight.GlobalPosition = _laserPoints[_laserPoints.Count - 1];
			_laserEndLight.Color = beamColor;
			_laserEndLight.Energy = 0.78f + 0.14f * pulse;
		}

		if (_laserSoundCooldown <= 0.0f && CurrentWeapon.AttackSound != null)
		{
			PlaySound(CurrentWeapon.AttackSound);
			_laserSoundCooldown = 0.16f;
		}

		bool isServerAuthority = NetworkManager.Instance == null || NetworkManager.Instance.IsServerAuthority;
		if (isServerAuthority)
		{
			foreach (Node node in GetTree().GetNodesInGroup("ArenaBombs"))
			{
				if (node is ExplosiveBomb bomb && GodotObject.IsInstanceValid(bomb))
				{
					foreach (var (s, e) in _laserSegments)
					{
						if (bomb.GlobalPosition.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(bomb.GlobalPosition, s, e)) <= 11.0f * 11.0f)
						{
							bomb.TriggerByWeaponHit();
							break;
						}
					}
				}
			}

			foreach (Node node in GetTree().GetNodesInGroup("Mimics"))
			{
				if (node is MimicChest mimic && GodotObject.IsInstanceValid(mimic))
				{
					foreach (var (s, e) in _laserSegments)
					{
						if (mimic.GlobalPosition.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(mimic.GlobalPosition, s, e)) <= 12.0f * 12.0f)
						{
							mimic.WakeUp();
							break;
						}
					}
				}
			}
		}

		double nowSec = Time.GetTicksMsec() * 0.001;
		float tickInterval = GetEffectiveAttackCooldown();
		if (nowSec < _nextLaserTickTimeSec) return;
		_nextLaserTickTimeSec = nowSec + tickInterval;

		float splashR = (CurrentWeapon.SplashRadius > 0.0f ? CurrentWeapon.SplashRadius : 28.0f) * (hasPrism ? 1.35f : 1.0f);
		float rawTickDmg = CurrentWeapon.Damage * _player.WeaponDamageMultiplier;

		var aliveEnemies = Enemy.GetCachedAliveEnemies(GetTree());
		_laserDirectHitIds.Clear();
		_laserSplashCenters.Clear();

		for (int i = 0; i < aliveEnemies.Count; i++)
		{
			var enemy = aliveEnemies[i];
			if (!GodotObject.IsInstanceValid(enemy) || enemy.CurrentHealth <= 0) continue;

			float minDistSq = float.MaxValue;
			foreach (var (s, e) in _laserSegments)
			{
				Vector2 closest = Geometry2D.GetClosestPointToSegment(enemy.GlobalPosition, s, e);
				float dSq = enemy.GlobalPosition.DistanceSquaredTo(closest);
				if (dSq < minDistSq) minDistSq = dSq;
			}

			if (minDistSq <= 12.5f * 12.5f)
			{
				Vector2 hitPos = enemy.GlobalPosition;
				if (isServerAuthority)
				{
					(float dmg, bool isCrit) = _player.RollDamageCrit(rawTickDmg, false);
					enemy.TakeDamage(dmg, muzzlePos, CurrentWeapon.KnockbackForce, false, isCrit, _player);
					enemy.ApplyPlayerHitRelicEffects(_player, dmg, false, isCrit);
				}
				_laserDirectHitIds.Add(enemy.GetInstanceId());
				_laserSplashCenters.Add(hitPos);
			}
		}

		foreach (var (bp, _) in _laserBouncePoints)
		{
			_laserSplashCenters.Add(bp);
		}
		if (endHitWall)
		{
			Vector2 finalPt = _laserPoints[_laserPoints.Count - 1];
			if (_laserBouncePoints.Count == 0 || _laserBouncePoints[_laserBouncePoints.Count - 1].pos.DistanceSquaredTo(finalPt) > 1.0f)
			{
				_laserSplashCenters.Add(finalPt);
			}
		}

		_laserSplashHitIds.Clear();
		float splashRadiusSq = splashR * splashR;
		float splashRaw = rawTickDmg * 0.55f;

		foreach (Vector2 center in _laserSplashCenters)
		{
			for (int i = 0; i < aliveEnemies.Count; i++)
			{
				var enemy = aliveEnemies[i];
				if (!GodotObject.IsInstanceValid(enemy) || enemy.CurrentHealth <= 0) continue;
				ulong id = enemy.GetInstanceId();
				if (_laserDirectHitIds.Contains(id) || _laserSplashHitIds.Contains(id)) continue;
				if (enemy.GlobalPosition.DistanceSquaredTo(center) <= splashRadiusSq)
				{
					if (isServerAuthority)
					{
						(float sDmg, bool sCrit) = _player.RollDamageCrit(splashRaw, false);
						enemy.TakeDamage(sDmg, center, CurrentWeapon.KnockbackForce * 0.5f, false, sCrit, _player);
						enemy.ApplyPlayerHitRelicEffects(_player, sDmg, false, sCrit);
					}
					_laserSplashHitIds.Add(id);
				}
			}
		}

		Node vfxHost = GetTree()?.CurrentScene ?? GetTree()?.Root;
		if (vfxHost != null)
		{
			int ringBudget = Math.Min(3, _laserSplashCenters.Count);
			float shockwaveRadius = splashR * 0.5f;
			Color shockwaveColor = new Color(beamColor.R, beamColor.G, beamColor.B, 0.24f);
			for (int i = 0; i < ringBudget; i++)
			{
				vfxHost.AddChild(new ExpandingRingVfx(
					_laserSplashCenters[i],
					shockwaveRadius,
					shockwaveColor,
					0.10f,
					lineWidth: 0.9f,
					fillAlphaScale: 0.04f,
					startRadius: 2.0f));
			}
			foreach (var (bp, bNorm) in _laserBouncePoints)
			{
				DungeonVisuals.SpawnImpactSparks(vfxHost, bp, bNorm, beamColor, 3, 28.0f, 55.0f, 0.7f);
			}
		}
	}

	private void UpdateWeaponOrientation(Vector2 targetPos)
	{
		Vector2 ownerPos = (_ownerNode != null && GodotObject.IsInstanceValid(_ownerNode)) ? _ownerNode.GlobalPosition : GlobalPosition;
		float angleToOwner = (targetPos - ownerPos).Angle();
		float angle = (targetPos - GlobalPosition).Angle();

		Rotation = angle;

		if (GodotObject.IsInstanceValid(_visualContainer))
		{
			if (GodotObject.IsInstanceValid(_rangedVisual))
			{
				_rangedVisual.UpdateOrientation(targetPos, IsAttacking);
				return;
			}
			if (GodotObject.IsInstanceValid(_meleeVisual))
			{
				_meleeVisual.UpdateOrientation(targetPos, IsAttacking);
				return;
			}

			AnimatedSprite2D ownerSprite = GodotObject.IsInstanceValid(_ownerSprite) ? _ownerSprite : null;
			bool currentFlip = ownerSprite?.FlipH ?? false;
			bool isLeft = GameLogic.ResolveWeaponFlipH(angleToOwner, currentFlip);

			if (!IsAttacking)
			{
				_visualContainer.Rotation = Mathf.DegToRad(CurrentWeapon?.OrientationOffset ?? 0);
			}

			Vector2 scale = _visualContainer.Scale;
			scale.Y = isLeft ? -Mathf.Abs(scale.Y) : Mathf.Abs(scale.Y);
			_visualContainer.Scale = scale;

			bool isRemoteCoopEnemy = !_isPlayerOwned && IsCoopSession && NetworkManager.Instance != null && !NetworkManager.Instance.IsServerAuthority;
			if (ownerSprite != null && !isRemoteCoopEnemy)
			{
				ownerSprite.FlipH = isLeft;
			}
		}
	}

	private void CollectSlashSprites(Node parent)
	{
		if (parent == null) return;
		foreach (Node child in parent.GetChildren())
		{
			if (child is Sprite2D s && s.Name.ToString().Contains("Slash"))
			{
				_cachedSlashSprites.Add(s);
			}
			CollectSlashSprites(child);
		}
	}

	private void HideCachedSlashes()
	{
		for (int i = _cachedSlashSprites.Count - 1; i >= 0; i--)
		{
			Sprite2D s = _cachedSlashSprites[i];
			if (!GodotObject.IsInstanceValid(s))
			{
				_cachedSlashSprites.RemoveAt(i);
				continue;
			}
			if (s.Visible) s.Visible = false;
		}
	}

	public void HandleManualAttack()
	{
		if (!_canAttack || CurrentWeapon == null || _isReloading) return;
		if (CurrentWeapon.IsContinuousLaser) return;
		if (IsCoopSession)
		{
			if (_isPlayerOwned && (_player == null || !_player.IsLocalPlayer)) return;
			if (!_isPlayerOwned && !NetworkManager.Instance.IsServerAuthority) return;
		}

		// 1. Проверяем патроны (только для оружия с конечным магазином)
		if (_isPlayerOwned && UsesAmmo && _currentAmmo <= 0)
		{
			if (!_playedEmptySoundThisPress)
			{
				if (CurrentWeapon.EmptySound != null)
				{
					PlaySound(CurrentWeapon.EmptySound);
				}
				_playedEmptySoundThisPress = true;
			}
			return;
		}

		// 2. Проверяем и тратим ману
		if (_isPlayerOwned && _player != null)
		{
			if (_player.CurrentMana < CurrentWeapon.ManaCost)
			{
				_player.ShowNoManaWarning();
				return;
			}
			_player.CurrentMana = Mathf.Max(0.0f, _player.CurrentMana - CurrentWeapon.ManaCost);
		}

		Vector2 targetPosition = GetTargetPosition();
		Vector2 spawnPos = GetMuzzleGlobalPosition();
		Vector2[] shotDirections = CurrentWeapon.IsRanged
			? ComputeShotDirections(spawnPos, targetPosition)
			: Array.Empty<Vector2>();

		ExecuteAttackVisualsAndProjectiles(targetPosition, spawnPos, shotDirections, applyRecoil: true);

		if (IsCoopSession)
		{
			Rpc(nameof(RpcPerformRemoteAttack), targetPosition, spawnPos, shotDirections);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcPerformRemoteAttack(Vector2 targetPosition, Vector2 spawnPos, Vector2[] shotDirections)
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (_isPlayerOwned)
		{
			if (_player == null || sender != _player.PeerId || _player.IsDead) return;
		}
		else
		{
			if (sender != 1) return;
		}

		if (CurrentWeapon == null || CurrentWeapon.IsContinuousLaser) return;

		if (_isPlayerOwned && NetworkManager.Instance != null && NetworkManager.Instance.IsServerAuthority)
		{
			double nowSec = Time.GetTicksMsec() * 0.001;
			float minAllowedInterval = GetEffectiveAttackCooldown() * 0.55f;
			if (nowSec - _lastServerRemoteAttackSec < minAllowedInterval) return;
			_lastServerRemoteAttackSec = nowSec;
		}

		Vector2 fallbackMuzzle = GetMuzzleGlobalPosition();
		Vector2 clampedSpawnPos = fallbackMuzzle;
		if (spawnPos.IsFinite())
		{
			Vector2 offset = spawnPos - fallbackMuzzle;
			if (offset.LengthSquared() <= 48.0f * 48.0f)
			{
				clampedSpawnPos = spawnPos;
			}
			else
			{
				clampedSpawnPos = fallbackMuzzle + offset.Normalized() * 48.0f;
			}
		}

		if (!targetPosition.IsFinite())
		{
			targetPosition = clampedSpawnPos + Vector2.Right * 32.0f;
		}

		if (shotDirections != null && shotDirections.Length > 0)
		{
			Vector2 fallbackDir = (targetPosition - clampedSpawnPos).Normalized();
			if (fallbackDir == Vector2.Zero) fallbackDir = Vector2.Right;
			int maxDirs = Math.Min(shotDirections.Length, Math.Max(1, CurrentWeapon.BulletCount));
			Vector2[] sanitizedDirs = new Vector2[maxDirs];
			for (int i = 0; i < maxDirs; i++)
			{
				Vector2 d = shotDirections[i];
				sanitizedDirs[i] = (d.IsFinite() && d.LengthSquared() > 0.0001f) ? d.Normalized() : fallbackDir;
			}
			shotDirections = sanitizedDirs;
		}

		ExecuteAttackVisualsAndProjectiles(targetPosition, clampedSpawnPos, shotDirections, applyRecoil: false);
	}

	private void ExecuteAttackVisualsAndProjectiles(Vector2 targetPosition, Vector2 spawnPos, Vector2[] shotDirections, bool applyRecoil)
	{
		if (CurrentWeapon == null) return;

		UpdateWeaponOrientation(targetPosition);
		_hitEnemies.Clear();
		_multiHitNextAllowedSec.Clear();

		if (CurrentWeapon.AttackSound != null)
		{
			PlaySound(CurrentWeapon.AttackSound);
		}

		string weaponNameSafe = CurrentWeapon.WeaponName ?? "";
		if (CurrentWeapon.IsRanged)
		{
			Shoot(targetPosition, spawnPos, shotDirections);
			if (_isPlayerOwned && UsesAmmo && _currentAmmo > 0)
			{
				_currentAmmo--;
			}
		}
		else if (_isPlayerOwned)
		{
			Node vfxHost = GetTree()?.CurrentScene ?? GetTree()?.Root;
			Vector2 swingDir = (targetPosition - GlobalPosition).Normalized();
			Color glintColor = weaponNameSafe.Contains("Katana", StringComparison.OrdinalIgnoreCase)
				? new Color(0.55f, 0.92f, 1.0f)
				: new Color(0.95f, 0.95f, 1.0f);
			DungeonVisuals.SpawnImpactSparks(
				vfxHost,
				GlobalPosition + swingDir * 8.0f,
				swingDir,
				glintColor,
				3,
				32.0f,
				55.0f,
				0.75f);
		}

		if (applyRecoil && CurrentWeapon.Recoil > 0 && _isPlayerOwned && _player != null && _player.IsLocalPlayer)
		{
			Vector2 dir = (targetPosition - GlobalPosition).Normalized();
			_player.ApplyRecoil(dir, CurrentWeapon.Recoil);
		}

		if (GodotObject.IsInstanceValid(_cachedSleeveParticles))
		{
			_cachedSleeveParticles.Restart();
			_cachedSleeveParticles.Emitting = true;
		}

		float effectiveCooldown = GetEffectiveAttackCooldown();
		float animSpeed = (_isPlayerOwned && _player != null && GodotObject.IsInstanceValid(_player))
			? Mathf.Max(1.0f, _player.GetMadnessAttackRateMultiplier())
			: 1.0f;

		if (GodotObject.IsInstanceValid(_animPlayer))
		{
			_animPlayer.Stop();
			string animToPlay = "";
			var animList = _animPlayer.GetAnimationList();
			foreach (var anim in animList)
			{
				if (anim != "RESET" && !string.Equals(anim, "reload", StringComparison.OrdinalIgnoreCase))
				{
					animToPlay = anim;
					break;
				}
			}
			if (!string.IsNullOrEmpty(animToPlay))
			{
				Animation animRes = _animPlayer.GetAnimation(animToPlay);
				if (animRes != null && animRes.Length > 0.01f && effectiveCooldown > 0.01f)
				{
					float requiredSpeed = animRes.Length / effectiveCooldown;
					if (requiredSpeed > animSpeed)
					{
						animSpeed = requiredSpeed;
					}
				}
				_animPlayer.SpeedScale = animSpeed;
				_animPlayer.Play(animToPlay);
			}
			else
			{
				_animPlayer.SpeedScale = animSpeed;
			}
		}
		else if (GodotObject.IsInstanceValid(_animSpriteNode) && _animSpriteNode.SpriteFrames != null)
		{
			_animSpriteNode.Stop();
			_animSpriteNode.Frame = 0;
			_animSpriteNode.SpeedScale = animSpeed;
			string animToPlay = CurrentWeapon.IsRanged ? "shoot" : "attack";
			if (!_animSpriteNode.SpriteFrames.HasAnimation(animToPlay))
			{
				var names = _animSpriteNode.SpriteFrames.GetAnimationNames();
				if (names.Length > 0) animToPlay = names[0];
			}
			if (_animSpriteNode.SpriteFrames.HasAnimation(animToPlay))
			{
				_animSpriteNode.Play(animToPlay);
			}
		}

		_canAttack = false;
		_timer.Start(effectiveCooldown);
	}

	public void StartReload()
	{
		if (_isReloading || CurrentWeapon == null || !UsesAmmo || _currentAmmo == CurrentWeapon.MaxAmmo) return;

		_isReloading = true;
		_reloadElapsed = 0.0f;
		int token = ++_reloadToken;

		if (CurrentWeapon.ReloadSound != null)
		{
			PlaySound(CurrentWeapon.ReloadSound);
		}

		float reloadDuration = Mathf.Max(0.05f, CurrentWeapon.ReloadTime);
		if (GodotObject.IsInstanceValid(_animSpriteNode) && _animSpriteNode.SpriteFrames != null && _animSpriteNode.SpriteFrames.HasAnimation("reload"))
		{
			int frameCount = _animSpriteNode.SpriteFrames.GetFrameCount("reload");
			double baseFps = _animSpriteNode.SpriteFrames.GetAnimationSpeed("reload");
			if (frameCount > 0 && baseFps > 0.01)
			{
				float baseLen = (float)(frameCount / baseFps);
				_animSpriteNode.SpeedScale = Mathf.Clamp(baseLen / reloadDuration, 0.2f, 8.0f);
			}
			else
			{
				_animSpriteNode.SpeedScale = 1.0f;
			}
			_animSpriteNode.Play("reload");
		}
		else if (GodotObject.IsInstanceValid(_animPlayer) && _animPlayer.HasAnimation("reload"))
		{
			Animation reloadAnim = _animPlayer.GetAnimation("reload");
			_animPlayer.SpeedScale = (reloadAnim != null && reloadAnim.Length > 0.01f)
				? Mathf.Clamp(reloadAnim.Length / reloadDuration, 0.2f, 8.0f)
				: 1.0f;
			_animPlayer.Play("reload");
		}

		var tree = GetTree();
		if (tree == null) return;
		var reloadTimer = tree.CreateTimer(reloadDuration, processAlways: false);
		reloadTimer.Timeout += () =>
		{
			if (!GodotObject.IsInstanceValid(this) || !_isReloading || token != _reloadToken || CurrentWeapon == null) return;
			if (_player != null && GodotObject.IsInstanceValid(_player) && _player.IsDead)
			{
				_isReloading = false;
				_reloadElapsed = 0.0f;
				return;
			}
			_currentAmmo = CurrentWeapon.MaxAmmo;
			_isReloading = false;
			_reloadElapsed = 0.0f;
			if (GodotObject.IsInstanceValid(_animSpriteNode) && _animSpriteNode.SpriteFrames != null && _animSpriteNode.SpriteFrames.HasAnimation("idle"))
			{
				_animSpriteNode.SpeedScale = 1.0f;
				_animSpriteNode.Play("idle");
			}
		};
	}

	private Vector2 GetMuzzleGlobalPosition()
	{
		if (GodotObject.IsInstanceValid(_cachedMuzzle))
		{
			return _cachedMuzzle.GlobalPosition;
		}
		return GlobalPosition;
	}

	private Vector2[] ComputeShotDirections(Vector2 spawnPos, Vector2 targetPos)
	{
		int count = CurrentWeapon != null ? Math.Max(0, CurrentWeapon.BulletCount) : 0;
		Vector2[] dirs = new Vector2[count];
		Vector2 baseDir = (targetPos - spawnPos).Normalized();
		if (baseDir == Vector2.Zero) baseDir = Vector2.Right;

		for (int i = 0; i < count; i++)
		{
			Vector2 dir = baseDir;
			if (CurrentWeapon.Spread > 0)
			{
				dir = dir.Rotated((float)GD.RandRange(-CurrentWeapon.Spread, CurrentWeapon.Spread));
			}
			dirs[i] = dir;
		}
		return dirs;
	}

	private void Shoot(Vector2 targetPos, Vector2 spawnPos, Vector2[] shotDirections = null)
	{
		if (CurrentWeapon.BulletPrefab == null) return;

		Vector2[] dirs = (shotDirections != null && shotDirections.Length >= CurrentWeapon.BulletCount)
			? shotDirections
			: ComputeShotDirections(spawnPos, targetPos);
		Node bulletHost = GetTree()?.CurrentScene ?? GetParent();
		if (bulletHost == null) return;
		Vector2 aimDir = (targetPos - spawnPos).Normalized();
		string weaponNameSafe = CurrentWeapon.WeaponName ?? "";
		Color muzzleCol = _isPlayerOwned
			? (weaponNameSafe.Contains("Staff", StringComparison.OrdinalIgnoreCase)
				? new Color(0.42f, 0.88f, 1.0f)
				: new Color(1.0f, 0.82f, 0.36f))
			: new Color(1.0f, 0.44f, 0.24f);
		float flashRadius = CurrentWeapon.BulletCount > 1 ? 4.4f : 2.9f;
		DungeonVisuals.SpawnMuzzleFlash(bulletHost, spawnPos, muzzleCol, flashRadius);
		if (_isPlayerOwned)
		{
			DungeonVisuals.SpawnImpactSparks(
				bulletHost,
				spawnPos,
				aimDir,
				muzzleCol,
				CurrentWeapon.BulletCount > 1 ? 6 : 4,
				38.0f,
				38.0f,
				0.75f);
		}

		for (int i = 0; i < CurrentWeapon.BulletCount; i++)
		{
			var bulletNode = CurrentWeapon.BulletPrefab.Instantiate();

			if (bulletNode is Projectile bullet)
			{
				bullet.GlobalPosition = spawnPos;

				float bulletDamage = CurrentWeapon.Damage;
				if (_ownerNode is Enemy enemy)
				{
					bulletDamage = enemy.GetEffectiveAttackDamage(CurrentWeapon);
				}
				else if (_isPlayerOwned && _player != null)
				{
					bulletDamage *= _player.WeaponDamageMultiplier;
				}
				bullet.Damage = bulletDamage;

				bullet.IsPlayerOwned = _isPlayerOwned;
				bullet.IsPiercing = CurrentWeapon.IsPiercing;
				bullet.IsBladeProjectile = _isPlayerOwned && GameLogic.IsBladeWeaponName(weaponNameSafe);
				bullet.OwnerPlayer = _player;
				bullet.SourceEnemy = _ownerNode as Enemy;
				bullet.Speed = CurrentWeapon.BulletSpeed;
				bullet.Range = CurrentWeapon.AttackRange > 0 ? CurrentWeapon.AttackRange * 2.5f : 500.0f;
				bullet.KnockbackForce = CurrentWeapon.KnockbackForce;

				if (_isPlayerOwned && _player != null && GodotObject.IsInstanceValid(_player) && _player.HasRelic(GameLogic.RelicRicochet))
				{
					bullet.RemainingWallBounces = 1;
					bullet.Speed *= 1.12f;
				}

				Vector2 dir = dirs[i];
				bullet.Direction = dir;
				bullet.Rotation = dir.Angle();

				Area2D bulletArea = bullet.GetNodeOrNull<Area2D>("Area2D");
				if (bulletArea == null && bullet is Node bNode && bNode is Area2D rootArea)
				{
					bulletArea = rootArea;
				}

				if (bulletArea != null)
				{
					string ownerGroup = _isPlayerOwned ? "PlayerWeapon" : "EnemyWeapon";
					string wrongGroup = _isPlayerOwned ? "EnemyWeapon" : "PlayerWeapon";
					if (bulletArea.IsInGroup(wrongGroup)) bulletArea.RemoveFromGroup(wrongGroup);
					if (!bulletArea.IsInGroup(ownerGroup)) bulletArea.AddToGroup(ownerGroup);
				}
			}
			else if (bulletNode is Node2D node2D)
			{
				node2D.GlobalPosition = spawnPos;
			}

			bulletHost.AddChild(bulletNode);
		}
	}

	public bool CanHitEnemy(ulong enemyId)
	{
		if (CurrentWeapon == null) return false;
		if (CurrentWeapon.AllowMultiHit)
		{
			double nowSec = Time.GetTicksMsec() * 0.001;
			if (_multiHitNextAllowedSec.TryGetValue(enemyId, out double nextAllowed) && nowSec < nextAllowed)
			{
				return false;
			}
			_multiHitNextAllowedSec[enemyId] = nowSec + 0.11;
			_hitEnemies.Add(enemyId);
			return true;
		}
		if (_hitEnemies.Contains(enemyId)) return false;
		_hitEnemies.Add(enemyId);
		return true;
	}

	private Vector2 GetTargetPosition()
	{
		if (!_isPlayerOwned)
		{
			var nearestAlive = NetworkManager.GetNearestAlivePlayer(GetTree(), GlobalPosition);
			return nearestAlive != null ? nearestAlive.GlobalPosition : GlobalPosition;
		}

		if (_player != null && !_player.IsLocalPlayer)
		{
			return _player.NetworkAimWorldPos;
		}

		if (CurrentWeapon != null && CurrentWeapon.IsAutoAim)
		{
			var enemies = Enemy.GetCachedAliveEnemies(GetTree());
			Node2D nearest = null;
			float minDistSq = float.MaxValue;
			for (int i = 0; i < enemies.Count; i++)
			{
				var enemy = enemies[i];
				if (GodotObject.IsInstanceValid(enemy) && enemy.CurrentHealth > 0)
				{
					float distSq = GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition);
					if (distSq < minDistSq)
					{
						minDistSq = distSq;
						nearest = enemy;
					}
				}
			}
			if (nearest != null) return nearest.GlobalPosition;
		}
		return GetGlobalMousePosition();
	}

	public void PlaySound(AudioStream stream)
	{
		GameResourceCache.PlayPooledSound(GetTree(), stream, "SFX");
	}
}
