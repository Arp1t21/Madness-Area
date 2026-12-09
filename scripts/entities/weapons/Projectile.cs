using Godot;
using System;

public partial class Projectile : Node2D
{
	public float Damage = 10;
	public float Speed = 100.0f;
	public float Range = 500.0f;
	public Vector2 Direction = Vector2.Right;
	public bool IsPlayerOwned = true;
	public bool IsPiercing = false;
	public bool IsBladeProjectile = false;
	public int RemainingWallBounces = 0;
	public Player OwnerPlayer = null;
	public Enemy SourceEnemy = null;
	public float KnockbackForce = 2.5f;

	[Export] public bool EnableSoftGlow = false;
	[Export] public bool DrawOrbVisual = false;
	[Export] public Color GlowColor = new Color(0.4f, 0.85f, 1.0f, 1.0f);
	[Export] public float GlowEnergy = 0.65f;
	[Export] public int GlowTextureSize = 68;

	private const float MaxLifetimeSeconds = 6.0f;
	private Area2D _area;
	private Vector2 _prevPos;
	private float _distanceTraveled = 0.0f;
	private float _elapsedLifetime = 0.0f;
	private readonly System.Collections.Generic.HashSet<ulong> _hitTargets = new System.Collections.Generic.HashSet<ulong>();

	public override void _Ready()
	{
		Scale = Vector2.One;
		if (!Direction.IsFinite() || Direction.LengthSquared() < 0.0001f)
		{
			Direction = Vector2.Right;
		}
		else
		{
			Direction = Direction.Normalized();
		}
		if (!float.IsFinite(Speed) || Speed <= 0.01f)
		{
			Speed = 100.0f;
		}
		if (!float.IsFinite(Range) || Range <= 0.01f)
		{
			Range = 500.0f;
		}

		_prevPos = GlobalPosition;
		_distanceTraveled = 0.0f;
		_elapsedLifetime = 0.0f;

		_area = GetNodeOrNull<Area2D>("Area2D") ?? GetNodeOrNull<Area2D>(".");
		if (_area != null)
		{
			_area.CollisionLayer = IsPlayerOwned ? 4u : 2u;
			_area.CollisionMask = 1u | (IsPlayerOwned ? (64u | 128u) : 32u);
			_area.AreaEntered += _on_area_2d_area_entered;
			_area.BodyEntered += _on_body_entered;
		}
		else
		{
			GD.PushWarning("Projectile: No Area2D found to detect collisions!");
		}

		foreach (var child in GetChildren())
		{
			if (child is CpuParticles2D existingTrail)
			{
				existingTrail.LocalCoords = false;
				existingTrail.Direction = -Direction;
			}
		}

		if (EnableSoftGlow || DrawOrbVisual)
		{
			var unshaded = GameResourceCache.GetUnshadedMaterial();
			Material = unshaded;
			foreach (var child in GetChildren())
			{
				if (child is CanvasItem ci)
				{
					ci.Material = unshaded;
				}
			}
			SetupSoftLight();
		}

		if (DrawOrbVisual)
		{
			SetupTrail();
		}
	}

	private void SetupSoftLight()
	{
		var gradTex = GameResourceCache.GetRadialGlowTexture(
			new Color(1.0f, 1.0f, 1.0f, 1.0f),
			new Color(0.85f, 0.95f, 1.0f, 0.65f),
			0.45f,
			GlowTextureSize);

		GameResourceCache.CreateGlowLight(
			this,
			"SoftProjectileLight",
			Vector2.Zero,
			GlowColor,
			GlowEnergy,
			gradTex,
			shadowEnabled: false,
			itemCullMask: IsPlayerOwned ? 3 : 1);
	}

	public override void _Draw()
	{
		if (!DrawOrbVisual || _isDestroyed) return;

		Color outer = new Color(GlowColor.R, GlowColor.G, GlowColor.B, 0.42f);
		Color mid = new Color(
			Mathf.Min(1.0f, GlowColor.R + 0.15f),
			Mathf.Min(1.0f, GlowColor.G + 0.12f),
			Mathf.Min(1.0f, GlowColor.B + 0.12f),
			0.88f);
		DrawCircle(Vector2.Zero, 4.6f, outer);
		DrawCircle(Vector2.Zero, 2.9f, mid);
		DrawCircle(Vector2.Zero, 1.5f, new Color(0.95f, 0.99f, 1.0f, 1.0f));
	}

	private void SetupTrail()
	{
		foreach (var child in GetChildren())
		{
			if (child is CpuParticles2D) return;
		}

		var trail = new CpuParticles2D();
		trail.Name = "Trail";
		trail.Material = GameResourceCache.GetUnshadedMaterial();
		trail.Amount = 24;
		trail.Lifetime = 0.22f;
		trail.LocalCoords = false;
		trail.Gravity = Vector2.Zero;
		trail.Direction = -Direction;
		trail.Spread = 12f;
		trail.InitialVelocityMin = 2f;
		trail.InitialVelocityMax = 6f;
		trail.ScaleAmountMin = 0.6f;
		trail.ScaleAmountMax = 1.3f;

		var gradient = new Gradient();
		if (IsPlayerOwned)
		{
			gradient.Colors = new Color[]
			{
				new Color(1.0f, 0.85f, 0.4f, 0.55f),
				new Color(0.9f, 0.6f, 0.1f, 0.0f)
			};
		}
		else
		{
			gradient.Colors = new Color[]
			{
				new Color(0.7f, 0.9f, 1.0f, 0.5f),
				new Color(0.3f, 0.5f, 0.9f, 0.0f)
			};
		}
		gradient.Offsets = new float[] { 0.0f, 1.0f };
		trail.ColorRamp = gradient;

		AddChild(trail);
	}

	public override void _ExitTree()
	{
		if (_area != null && GodotObject.IsInstanceValid(_area))
		{
			_area.AreaEntered -= _on_area_2d_area_entered;
			_area.BodyEntered -= _on_body_entered;
		}
		base._ExitTree();
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_isDestroyed) return;

		float dt = (float)delta;
		_elapsedLifetime += dt;
		if (_elapsedLifetime >= MaxLifetimeSeconds)
		{
			_isDestroyed = true;
			QueueFree();
			return;
		}

		_prevPos = GlobalPosition;
		Vector2 step = Direction * Speed * dt;
		float stepLen = step.Length();

		if (stepLen > 3.5f)
		{
			var space = GetWorld2D()?.DirectSpaceState;
			if (space != null)
			{
				uint rayMask = 1u | (IsPlayerOwned ? 64u : 32u);
				var query = PhysicsRayQueryParameters2D.Create(_prevPos, _prevPos + step, rayMask);
				query.HitFromInside = false;
				var hit = space.IntersectRay(query);
				if (hit != null && hit.Count > 0 && hit.TryGetValue("collider", out Variant colVar))
				{
					if (colVar.AsGodotObject() is Node hitNode)
					{
						Vector2 hitPos = hit.ContainsKey("position") ? hit["position"].AsVector2() : (_prevPos + step);
						GlobalPosition = hitPos;
						_distanceTraveled += _prevPos.DistanceTo(hitPos);
						HandleCollision(hitNode);
						if (_isDestroyed || IsQueuedForDeletion()) return;
						// If piercing or bounced, continue smoothly from resolved position
						if (_prevPos == GlobalPosition)
						{
							return;
						}
						if (_distanceTraveled >= Range)
						{
							_isDestroyed = true;
							QueueFree();
						}
						return;
					}
				}
			}
		}

		Position += step;
		_distanceTraveled += stepLen;

		if (_distanceTraveled >= Range)
		{
			_isDestroyed = true;
			QueueFree();
		}
	}

	private void _on_body_entered(Node2D body)
	{
		HandleCollision(body);
	}

	private void _on_area_2d_area_entered(Area2D area)
	{
		HandleCollision(area.GetParent());
	}

	private bool _isDestroyed = false;

	private void HandleCollision(Node hitNode)
	{
		if (_isDestroyed || hitNode == null || hitNode.IsQueuedForDeletion()) return;
		bool isServerAuthority = NetworkManager.Instance == null || NetworkManager.Instance.IsServerAuthority;

		if (IsPlayerOwned && hitNode is Enemy enemy && !_hitTargets.Contains(hitNode.GetInstanceId()))
		{
			_hitTargets.Add(hitNode.GetInstanceId());
			if (isServerAuthority)
			{
				bool isCoop = NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
				Player ownerPlayer = GodotObject.IsInstanceValid(OwnerPlayer)
					? OwnerPlayer
					: (isCoop ? null : GetTree()?.GetFirstNodeInGroup("Player") as Player);
				float dmg = Damage;
				bool isCrit = false;
				if (ownerPlayer != null)
				{
					(dmg, isCrit) = ownerPlayer.RollDamageCrit(Damage, IsBladeProjectile);
				}
				enemy.TakeDamage(dmg, GlobalPosition, KnockbackForce, false, isCrit, ownerPlayer);
				if (ownerPlayer != null)
				{
					enemy.ApplyPlayerHitRelicEffects(ownerPlayer, dmg, IsBladeProjectile, isCrit);
				}
			}
			DungeonVisuals.SpawnImpactSparks(
				GetTree().CurrentScene ?? GetTree().Root,
				GlobalPosition,
				-Direction,
				GlowColor != default ? GlowColor : new Color(1.0f, 0.86f, 0.42f),
				6,
				45.0f,
				70.0f,
				0.8f);

			if (!IsPiercing)
			{
				_isDestroyed = true;
				QueueFree();
			}
		}
		else if (IsPlayerOwned && (hitNode is ExplosiveBomb || hitNode is MimicChest))
		{
			if (!_hitTargets.Add(hitNode.GetInstanceId())) return;
			if (isServerAuthority)
			{
				if (hitNode is ExplosiveBomb bomb)
				{
					bomb.TriggerByWeaponHit();
				}
				else if (hitNode is MimicChest mimic)
				{
					mimic.WakeUp(Damage);
				}
			}
			DungeonVisuals.SpawnImpactSparks(
				GetTree().CurrentScene ?? GetTree().Root,
				GlobalPosition,
				-Direction,
				new Color(1.0f, 0.78f, 0.35f),
				6,
				42.0f,
				70.0f,
				0.8f);
			if (!IsPiercing)
			{
				_isDestroyed = true;
				QueueFree();
			}
		}
		else if (!IsPlayerOwned && hitNode is Player player && !player.IsDead && !_hitTargets.Contains(hitNode.GetInstanceId()))
		{
			_hitTargets.Add(hitNode.GetInstanceId());
			if (isServerAuthority)
			{
				player.TakeDamage(Damage, GlobalPosition, KnockbackForce, false);
				if (SourceEnemy != null && GodotObject.IsInstanceValid(SourceEnemy))
				{
					SourceEnemy.ApplyEliteOnHitToPlayer(player);
				}
			}
			DungeonVisuals.SpawnImpactSparks(
				GetTree().CurrentScene ?? GetTree().Root,
				GlobalPosition,
				-Direction,
				new Color(1.0f, 0.35f, 0.28f),
				6,
				45.0f,
				70.0f,
				0.8f);

			if (!IsPiercing)
			{
				_isDestroyed = true;
				QueueFree();
			}
		}
		else if (hitNode is TileMapLayer ||
				 hitNode is StaticBody2D ||
				 hitNode.GetType().Name.Contains("TileMap") ||
				 hitNode.GetType().Name.Contains("StaticBody") ||
				 hitNode.Name.ToString().Contains("Wall") ||
				 hitNode.Name.ToString().Contains("Floor"))
		{
			if (IsPlayerOwned && RemainingWallBounces > 0 && TryBounceOffWall())
			{
				return;
			}
			Node vfxHost = GetTree().CurrentScene ?? GetTree().Root;
			Color wallSparkCol = IsPlayerOwned ? new Color(0.95f, 0.84f, 0.56f) : GlowColor;
			DungeonVisuals.SpawnMuzzleFlash(vfxHost, GlobalPosition, wallSparkCol, 1.6f);
			DungeonVisuals.SpawnImpactSparks(vfxHost, GlobalPosition, -Direction, wallSparkCol, 6, 40.0f, 80.0f, 0.75f);
			_isDestroyed = true;
			QueueFree();
		}
	}

	private bool TryBounceOffWall()
	{
		var space = GetWorld2D()?.DirectSpaceState;
		Vector2 normal = Vector2.Zero;
		Vector2 hitPos = GlobalPosition;

		if (space != null)
		{
			Vector2 rayStart = _prevPos.DistanceSquaredTo(GlobalPosition) > 0.01f
				? _prevPos - Direction * 4.0f
				: GlobalPosition - Direction * 16.0f;
			Vector2 rayEnd = GlobalPosition + Direction * 12.0f;

			// Layer 1u contains exclusively world walls/columns
			var query = PhysicsRayQueryParameters2D.Create(rayStart, rayEnd, 1u);
			query.HitFromInside = false;
			var res = space.IntersectRay(query);
			if (res != null && res.Count > 0 && res.ContainsKey("normal"))
			{
				normal = res["normal"].AsVector2();
				if (res.ContainsKey("position")) hitPos = res["position"].AsVector2();
			}
		}

		if (normal.LengthSquared() < 0.001f)
		{
			normal = Mathf.Abs(Direction.X) >= Mathf.Abs(Direction.Y)
				? new Vector2(-Mathf.Sign(Direction.X), 0.0f)
				: new Vector2(0.0f, -Mathf.Sign(Direction.Y));
		}
		else
		{
			normal = normal.Normalized();
		}

		Direction = Direction.Bounce(normal).Normalized();
		Rotation = Direction.Angle();

		Vector2 safeOrigin = hitPos + normal * 2.5f;
		Vector2 desiredPos = safeOrigin + Direction * 3.0f;
		if (space != null)
		{
			var checkQuery = PhysicsRayQueryParameters2D.Create(safeOrigin, desiredPos, 1u);
			checkQuery.HitFromInside = true;
			var cornerHit = space.IntersectRay(checkQuery);
			if (cornerHit != null && cornerHit.Count > 0)
			{
				desiredPos = safeOrigin;
			}
		}

		GlobalPosition = desiredPos;
		_prevPos = GlobalPosition;
		RemainingWallBounces--;
		_hitTargets.Clear();

		Node vfxHost = GetTree()?.CurrentScene ?? GetTree()?.Root;
		if (vfxHost != null)
		{
			DungeonVisuals.SpawnImpactSparks(vfxHost, hitPos, normal, new Color(1.0f, 0.90f, 0.48f), 5, 35.0f, 65.0f, 0.65f);
		}
		return true;
	}
}
