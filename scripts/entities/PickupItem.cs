using Godot;
using System;

/// <summary>
/// Shared base class for magnetizing dungeon pickups (coins, mana crystals, etc.).
/// </summary>
public abstract partial class PickupItem : Node2D
{
	private bool _isBeingPickedUp = false;
	private bool _isAnimatingSpawn = true;
	private Node2D _targetPlayer;
	private Area2D _area;
	private Tween _spawnTween;
	private Tween _scaleTween;
	private float _speed = 200.0f;
	private float _pickupDelay = 0.15f;

	protected abstract string LightName { get; }
	protected abstract Color LightColor { get; }
	protected abstract Color GlowInnerColor { get; }
	protected abstract Color GlowMidColor { get; }
	protected abstract string VisualNodeName { get; }
	protected virtual float GlowEnergy => 0.85f;
	protected virtual int GlowTextureSize => 64;

	protected abstract AudioStream GetPickupSound();
	protected abstract void ApplyPickupEffect(Player player);
	protected virtual bool CanPlayerPickup(Player player) => player != null && GodotObject.IsInstanceValid(player) && !player.IsDead;

	public override void _Ready()
	{
		Scale = Vector2.One;
		_area = GetNodeOrNull<Area2D>("Area2D");
		if (_area != null)
		{
			_area.AreaEntered += _on_area_2d_area_entered;
		}

		var visual = GetNodeOrNull<CanvasItem>(VisualNodeName);
		if (visual != null)
		{
			if (visual is AnimatedSprite2D animSprite)
			{
				animSprite.Play("idle");
			}
			visual.Material = GameResourceCache.GetUnshadedMaterial();
		}

		SetupGlow();
		PlaySpawnAnimation();
	}

	private void SetupGlow()
	{
		var glowTex = GameResourceCache.GetRadialGlowTexture(
			GlowInnerColor,
			GlowMidColor,
			0.45f,
			GlowTextureSize);

		GameResourceCache.CreateGlowLight(
			this,
			LightName,
			Vector2.Zero,
			LightColor,
			GlowEnergy,
			glowTex,
			shadowEnabled: false);
	}

	public bool IsCollected => _collected;
	private bool _collected = false;
	private bool IsCoopSession => NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession;
	private bool IsServerAuthority => !IsCoopSession || (NetworkManager.Instance != null && NetworkManager.Instance.IsServerAuthority);

	protected virtual void OnCollectedBroadcast(Player collector) { }

	public override void _ExitTree()
	{
		if (_area != null && GodotObject.IsInstanceValid(_area))
		{
			_area.AreaEntered -= _on_area_2d_area_entered;
		}
		base._ExitTree();
	}

	private void PlaySpawnAnimation()
	{
		_isAnimatingSpawn = true;

		Vector2 startPos = GlobalPosition;
		// Детерминированный разброс, чтобы на хосте и клиентах монета приземлялась в одну и ту же точку
		int hash = HashCode.Combine(Name.ToString(), Mathf.RoundToInt(startPos.X * 10f), Mathf.RoundToInt(startPos.Y * 10f));
		float deterministicOffsetX = (((hash & 0xFFFF) / 65535.0f) * 30.0f) - 15.0f;
		Vector2 rawLandPos = startPos + new Vector2(deterministicOffsetX, 5.0f);
		var level = GetTree()?.GetFirstNodeInGroup("Level") as Level;
		Vector2 landPos = level != null ? level.FindNearestFreeSpot(rawLandPos) : rawLandPos;
		Vector2 jumpPos = (startPos + landPos) * 0.5f + new Vector2(0, -18.0f);

		_spawnTween?.Kill();
		_spawnTween = CreateTween();
		_spawnTween.TweenProperty(this, "global_position", jumpPos, 0.25f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_spawnTween.TweenProperty(this, "global_position", landPos, 0.25f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);

		_spawnTween.Finished += () => _isAnimatingSpawn = false;
	}

	public override void _Process(double delta)
	{
		if (_isAnimatingSpawn) return;

		if (_pickupDelay > 0)
		{
			_pickupDelay -= (float)delta;
			return;
		}

		if (!_isBeingPickedUp)
		{
			TryDetectPlayerInZone();
		}

		if (_isBeingPickedUp)
		{
			bool targetInvalid = !IsInstanceValid(_targetPlayer) || (_targetPlayer is Player tp && tp.IsDead);
			if (targetInvalid)
			{
				if (!IsCoopSession)
				{
					_scaleTween?.Kill();
					_isBeingPickedUp = false;
					_targetPlayer = null;
					_speed = 200.0f;
					Scale = Vector2.One;
				}
				else if (IsServerAuthority)
				{
					Rpc(nameof(RpcCancelPickup));
				}
				return;
			}

			float dt = (float)delta;
			_speed = Mathf.Min(_speed + 500.0f * dt, 420.0f);
			float step = _speed * dt;
			GlobalPosition = GlobalPosition.MoveToward(_targetPlayer.GlobalPosition, step);

			if (IsCoopSession && !IsServerAuthority) return;

			if (GlobalPosition.DistanceTo(_targetPlayer.GlobalPosition) <= Mathf.Max(6.0f, step) && !_collected)
			{
				_collected = true;
				Player collector = _targetPlayer as Player;
				if (collector != null)
				{
					ApplyPickupEffect(collector);
				}

				if (IsCoopSession)
				{
					long collectorPeerId = collector != null ? collector.PeerId : 1L;
					Rpc(nameof(RpcFinishPickup), collectorPeerId);
				}
				else
				{
					OnCollectedBroadcast(collector);
					FinishPickupLocal();
				}
			}
		}
	}

	private void TryDetectPlayerInZone()
	{
		if (IsCoopSession && !IsServerAuthority) return;

		if (_area != null && _area.Monitoring)
		{
			foreach (var overlapping in _area.GetOverlappingAreas())
			{
				if (overlapping.GetParent() is Player overlappingPlayer && CanPlayerPickup(overlappingPlayer))
				{
					StartPickup(overlappingPlayer);
					return;
				}
			}
		}

		if (IsCoopSession)
		{
			Player best = null;
			float bestDist = 32.0f;
			foreach (Player candidate in NetworkManager.GetAlivePlayers(GetTree()))
			{
				if (!CanPlayerPickup(candidate)) continue;
				float d = GlobalPosition.DistanceTo(candidate.GlobalPosition);
				if (d <= bestDist)
				{
					bestDist = d;
					best = candidate;
				}
			}
			if (best != null)
			{
				StartPickup(best);
			}
			return;
		}

		var nearby = GetTree().GetFirstNodeInGroup("Player") as Player;
		if (nearby != null && CanPlayerPickup(nearby) && GlobalPosition.DistanceTo(nearby.GlobalPosition) <= 32.0f)
		{
			StartPickup(nearby);
		}
	}

	private void _on_area_2d_area_entered(Area2D area)
	{
		if (IsCoopSession && !IsServerAuthority) return;
		if (!_isBeingPickedUp && !_isAnimatingSpawn && _pickupDelay <= 0 && area.GetParent() is Player player && CanPlayerPickup(player))
		{
			StartPickup(player);
		}
	}

	private void StartPickup(Node2D player)
	{
		if (IsCoopSession)
		{
			if (!IsServerAuthority) return;
			if (player is Player targetP && CanPlayerPickup(targetP))
			{
				Rpc(nameof(RpcBeginPickup), (long)targetP.PeerId);
			}
			return;
		}

		BeginPickupLocal(player);
	}

	private void BeginPickupLocal(Node2D player)
	{
		_spawnTween?.Kill();
		_scaleTween?.Kill();
		_isAnimatingSpawn = false;
		_pickupDelay = 0.0f;
		_targetPlayer = player;
		_isBeingPickedUp = true;

		_scaleTween = CreateTween();
		_scaleTween.TweenProperty(this, "scale", Scale * 0.8f, 0.3f);
	}

	private void FinishPickupLocal()
	{
		if (GetParent() != null)
		{
			var sound = GetPickupSound();
			if (sound != null)
			{
				GameResourceCache.PlayPooledSound(GetTree(), sound, "SFX");
			}
		}
		QueueFree();
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcBeginPickup(long peerId)
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (IsCoopSession && sender != 0 && sender != 1) return;
		var target = NetworkManager.GetPlayerByPeerId(GetTree(), peerId);
		if (target == null) return;
		BeginPickupLocal(target);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcCancelPickup()
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (IsCoopSession && sender != 0 && sender != 1) return;
		_scaleTween?.Kill();
		_isBeingPickedUp = false;
		_targetPlayer = null;
		_speed = 200.0f;
		Scale = Vector2.One;
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcFinishPickup(long collectorPeerId)
	{
		int sender = Multiplayer.GetRemoteSenderId();
		if (IsCoopSession && sender != 0 && sender != 1) return;
		_collected = true;
		Player collector = NetworkManager.GetPlayerByPeerId(GetTree(), collectorPeerId);
		OnCollectedBroadcast(collector);
		FinishPickupLocal();
	}
}
