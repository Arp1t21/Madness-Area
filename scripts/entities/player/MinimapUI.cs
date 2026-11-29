using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Compact Top-Left corner minimap with Fog of War (tighter reveal radius during PitchBlack).
/// Displays explored dungeon geometry plus ONLY: local player, co-op teammates, and dropped weapons.
/// </summary>
public partial class MinimapUI : Panel
{
	private const float TilePixelSize = 3.0f;

	private static readonly Color FogFloorColor = new Color(0.24f, 0.27f, 0.36f, 0.94f);
	private static readonly Color FogFloorAltColor = new Color(0.22f, 0.25f, 0.34f, 0.94f);
	private static readonly Color FogWallColor = new Color(0.66f, 0.60f, 0.48f, 0.98f);
	private static readonly Color FogColumnColor = new Color(0.50f, 0.46f, 0.40f, 0.98f);
	private static readonly Color NormalBorderColor = new Color(0.60f, 0.50f, 0.30f, 0.80f);
	private static readonly Color PitchBlackBorderColor = new Color(0.86f, 0.62f, 0.22f, 0.88f);

	private StyleBoxFlat _frameStyle;
	private MinimapCanvas _canvas;

	private Level _cachedLevel;
	private Level.MinimapLayoutData _layout;
	private int _cachedFloorGenId = -1;
	private int _cachedLayoutVersion = -1;
	private int _lastRevealRadius = -1;
	private GameLogic.FloorEventType _lastEvent = GameLogic.FloorEventType.None;

	private bool[] _explored;
	private Image _fogImage;
	private ImageTexture _fogTexture;
	private readonly Dictionary<ulong, Vector2I> _lastPlayerCells = new Dictionary<ulong, Vector2I>();
	private readonly List<Player> _playersScratch = new List<Player>(4);

	internal Level.MinimapLayoutData CurrentLayout => _layout;
	internal ImageTexture FogTexture => _fogTexture;
	internal float PixelsPerTile => TilePixelSize;
	internal Vector2 LocalPlayerMapPos { get; private set; }
	internal Vector2 LocalPlayerAimDir { get; private set; } = Vector2.Right;
	internal bool HasLocalPlayer { get; private set; }
	internal bool LocalPlayerDead { get; private set; }

	internal readonly struct TeammateMarker
	{
		public readonly Vector2 MapPos;
		public readonly bool IsDead;
		public TeammateMarker(Vector2 mapPos, bool isDead)
		{
			MapPos = mapPos;
			IsDead = isDead;
		}
	}

	internal readonly List<TeammateMarker> TeammateMarkers = new List<TeammateMarker>(4);
	internal readonly List<Vector2> DroppedWeaponMarkers = new List<Vector2>(8);

	public MinimapUI()
	{
		Name = "MinimapUI";
		LayoutMode = 1;
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public override void _Ready()
	{
		SetAnchorsPreset(LayoutPreset.TopLeft);
		OffsetLeft = 10;
		OffsetRight = 158;
		OffsetTop = 8;
		OffsetBottom = 126;

		_frameStyle = DungeonVisuals.CreatePanelStyle(
			new Color(0.032f, 0.036f, 0.062f, 0.90f),
			NormalBorderColor,
			2, 4, 4);
		AddThemeStyleboxOverride("panel", _frameStyle);
		DungeonVisuals.AttachFrameAccent(this, DungeonVisuals.BrassDim, 2);

		_canvas = new MinimapCanvas(this)
		{
			Name = "MinimapCanvas",
			LayoutMode = 1,
			ClipContents = true,
			MouseFilter = MouseFilterEnum.Ignore,
			TextureFilter = TextureFilterEnum.Nearest
		};
		_canvas.SetAnchorsPreset(LayoutPreset.FullRect);
		_canvas.OffsetLeft = 3;
		_canvas.OffsetRight = -3;
		_canvas.OffsetTop = 3;
		_canvas.OffsetBottom = -3;
		AddChild(_canvas);
	}

	public void BindLevel(Level level)
	{
		_cachedLevel = level;
	}

	public void UpdateMinimap(Player localPlayer, Level level)
	{
		if (level != null && GodotObject.IsInstanceValid(level))
		{
			_cachedLevel = level;
		}
		else if (_cachedLevel == null || !GodotObject.IsInstanceValid(_cachedLevel))
		{
			_cachedLevel = GetTree()?.GetFirstNodeInGroup("Level") as Level;
		}

		if (_cachedLevel == null || !GodotObject.IsInstanceValid(_cachedLevel))
		{
			return;
		}

		// Rebuild cached floor layout & reset fog when floor changes
		if (_layout == null ||
			_cachedFloorGenId != _cachedLevel.FloorGenerationId ||
			_cachedLayoutVersion != _cachedLevel.MinimapLayoutVersion)
		{
			RebuildLayout(_cachedLevel);
		}

		if (_layout == null || _fogImage == null || _fogTexture == null)
		{
			return;
		}

		GameLogic.FloorEventType floorEvent = _cachedLevel.CurrentFloorEvent;
		if (floorEvent != _lastEvent)
		{
			_lastEvent = floorEvent;
			if (_frameStyle != null)
			{
				_frameStyle.BorderColor = floorEvent == GameLogic.FloorEventType.PitchBlack
					? PitchBlackBorderColor
					: NormalBorderColor;
			}
		}

		int revealRadius = GameLogic.GetMinimapRevealRadiusTiles(floorEvent);
		bool radiusChanged = revealRadius != _lastRevealRadius;
		if (radiusChanged)
		{
			_lastRevealRadius = revealRadius;
		}

		// Collect players (works in both solo and co-op)
		_playersScratch.Clear();
		var tree = GetTree();
		if (tree != null)
		{
			foreach (Node node in tree.GetNodesInGroup("Player"))
			{
				if (node is Player p && GodotObject.IsInstanceValid(p) && !p.IsQueuedForDeletion())
				{
					_playersScratch.Add(p);
				}
			}
		}

		bool fogDirty = false;
		HasLocalPlayer = false;
		LocalPlayerDead = false;
		TeammateMarkers.Clear();

		Player resolvedLocal = (localPlayer != null && GodotObject.IsInstanceValid(localPlayer) && !localPlayer.IsQueuedForDeletion())
			? localPlayer
			: null;

		foreach (Player p in _playersScratch)
		{
			bool isLocal = resolvedLocal != null ? (p == resolvedLocal) : p.IsLocalPlayer;
			bool dead = p.IsDead || p.CurrentHealth <= 0.0f;
			Vector2 mapPos = _cachedLevel.WorldToMapCellFloat(p.GlobalPosition);

			if (!dead)
			{
				Vector2I cell = _cachedLevel.WorldToMapCell(p.GlobalPosition);
				ulong pid = p.GetInstanceId();
				if (radiusChanged || !_lastPlayerCells.TryGetValue(pid, out Vector2I prevCell) || prevCell != cell)
				{
					_lastPlayerCells[pid] = cell;
					if (RevealAroundCell(cell, revealRadius))
					{
						fogDirty = true;
					}
				}
			}

			if (isLocal)
			{
				HasLocalPlayer = true;
				LocalPlayerDead = dead;
				LocalPlayerMapPos = mapPos;
				Vector2 toMouse = p.GetGlobalMousePosition() - p.GlobalPosition;
				if (toMouse.LengthSquared() > 4.0f)
				{
					LocalPlayerAimDir = toMouse.Normalized();
				}
			}
			else
			{
				TeammateMarkers.Add(new TeammateMarker(mapPos, dead));
			}
		}

		if (fogDirty)
		{
			_fogTexture.Update(_fogImage);
		}

		// Collect dropped weapons ONLY if their tile has been revealed in fog of war
		DroppedWeaponMarkers.Clear();
		if (tree != null)
		{
			foreach (Node node in tree.GetNodesInGroup("WeaponPickup"))
			{
				if (node is WeaponPickup pickup &&
					GodotObject.IsInstanceValid(pickup) &&
					!pickup.IsQueuedForDeletion() &&
					pickup.WeaponToGive != null)
				{
					Vector2I cell = _cachedLevel.WorldToMapCell(pickup.GlobalPosition);
					if (IsCellExplored(cell.X, cell.Y))
					{
						DroppedWeaponMarkers.Add(_cachedLevel.WorldToMapCellFloat(pickup.GlobalPosition));
					}
				}
			}
		}

		if (GodotObject.IsInstanceValid(_canvas))
		{
			_canvas.QueueRedraw();
		}
	}

	private void RebuildLayout(Level level)
	{
		_layout = level.BuildMinimapLayout();
		_cachedFloorGenId = level.FloorGenerationId;
		_cachedLayoutVersion = level.MinimapLayoutVersion;
		_lastRevealRadius = -1;
		_lastPlayerCells.Clear();

		if (_layout == null || _layout.Width <= 0 || _layout.Height <= 0)
		{
			_explored = null;
			_fogImage = null;
			_fogTexture = null;
			return;
		}

		_explored = new bool[_layout.Width * _layout.Height];
		_fogImage = Image.CreateEmpty(_layout.Width, _layout.Height, false, Image.Format.Rgba8);
		_fogImage.Fill(new Color(0f, 0f, 0f, 0f));
		_fogTexture = ImageTexture.CreateFromImage(_fogImage);
	}

	private bool IsCellExplored(int cellX, int cellY)
	{
		if (_layout == null || _explored == null) return false;
		if (!_layout.ContainsCell(cellX, cellY)) return false;
		return _explored[_layout.ToIndex(cellX, cellY)];
	}

	private bool RevealAroundCell(Vector2I centerCell, int radius)
	{
		if (_layout == null || _explored == null || _fogImage == null) return false;

		int minX = Math.Max(_layout.Bounds.Position.X, centerCell.X - radius);
		int maxX = Math.Min(_layout.Bounds.End.X - 1, centerCell.X + radius);
		int minY = Math.Max(_layout.Bounds.Position.Y, centerCell.Y - radius);
		int maxY = Math.Min(_layout.Bounds.End.Y - 1, centerCell.Y + radius);
		int radiusSq = radius * radius;
		int bx = _layout.Bounds.Position.X;
		int by = _layout.Bounds.Position.Y;
		int width = _layout.Width;
		bool changed = false;

		for (int y = minY; y <= maxY; y++)
		{
			int dy = y - centerCell.Y;
			int dySq = dy * dy;
			int ly = y - by;
			int rowOffset = ly * width;

			for (int x = minX; x <= maxX; x++)
			{
				int dx = x - centerCell.X;
				if (dx * dx + dySq > radiusSq) continue;

				int lx = x - bx;
				int idx = rowOffset + lx;
				if (_explored[idx]) continue;

				_explored[idx] = true;
				Level.MinimapTileKind kind = _layout.Tiles[idx];
				if (kind == Level.MinimapTileKind.Empty) continue;

				Color col = kind switch
				{
					Level.MinimapTileKind.Wall => FogWallColor,
					Level.MinimapTileKind.Column => FogColumnColor,
					_ => ((x + y) & 1) == 0 ? FogFloorColor : FogFloorAltColor
				};
				_fogImage.SetPixel(lx, ly, col);
				changed = true;
			}
		}

		return changed;
	}

	private partial class MinimapCanvas : Control
	{
		private readonly MinimapUI _owner;

		public MinimapCanvas() : this(null) { }

		public MinimapCanvas(MinimapUI owner)
		{
			_owner = owner;
		}

		public override void _Draw()
		{
			if (_owner == null) return;
			var layout = _owner.CurrentLayout;
			var tex = _owner.FogTexture;
			if (layout == null || tex == null) return;

			Vector2 viewSize = Size;
			if (viewSize.X <= 1.0f || viewSize.Y <= 1.0f) return;

			float tilePx = _owner.PixelsPerTile;
			Vector2 boundsOrigin = new Vector2(layout.Bounds.Position.X, layout.Bounds.Position.Y);
			Vector2 mapPixelSize = new Vector2(layout.Width * tilePx, layout.Height * tilePx);

			// Center view on local player (or map center if no local player yet)
			Vector2 focusRelTiles = _owner.HasLocalPlayer
				? (_owner.LocalPlayerMapPos - boundsOrigin)
				: new Vector2(layout.Width * 0.5f, layout.Height * 0.5f);

			Vector2 offset = viewSize * 0.5f - focusRelTiles * tilePx;

			// If the entire floor fits on an axis, center cleanly; otherwise softly clamp to bounds + 3 tiles padding
			float padPx = 3.0f * tilePx;
			if (mapPixelSize.X <= viewSize.X - 6.0f)
			{
				offset.X = (viewSize.X - mapPixelSize.X) * 0.5f;
			}
			else
			{
				float minOffX = viewSize.X - mapPixelSize.X - padPx;
				float maxOffX = padPx;
				offset.X = Mathf.Clamp(offset.X, minOffX, maxOffX);
			}

			if (mapPixelSize.Y <= viewSize.Y - 6.0f)
			{
				offset.Y = (viewSize.Y - mapPixelSize.Y) * 0.5f;
			}
			else
			{
				float minOffY = viewSize.Y - mapPixelSize.Y - padPx;
				float maxOffY = padPx;
				offset.Y = Mathf.Clamp(offset.Y, minOffY, maxOffY);
			}

			Vector2 MapToScreen(Vector2 mapTilePos)
			{
				return offset + (mapTilePos - boundsOrigin) * tilePx;
			}

			// 1. Explored dungeon floor/walls/columns
			DrawTextureRect(tex, new Rect2(offset, mapPixelSize), false);

			// 2. Dropped weapons (golden diamond markers, explored tiles only)
			if (_owner.DroppedWeaponMarkers.Count > 0)
			{
				float pulse = 0.85f + 0.15f * Mathf.Sin(Time.GetTicksMsec() * 0.008f);
				Color outlineCol = new Color(0.05f, 0.04f, 0.02f, 0.95f);
				Color fillCol = new Color(1.0f, 0.82f * pulse + 0.14f, 0.24f, 0.98f);
				const float rOut = 3.6f;
				const float rIn = 2.4f;

				foreach (Vector2 wPos in _owner.DroppedWeaponMarkers)
				{
					Vector2 sp = MapToScreen(wPos);
					Vector2[] outerDiamond =
					{
						new Vector2(sp.X, sp.Y - rOut),
						new Vector2(sp.X + rOut, sp.Y),
						new Vector2(sp.X, sp.Y + rOut),
						new Vector2(sp.X - rOut, sp.Y)
					};
					Vector2[] innerDiamond =
					{
						new Vector2(sp.X, sp.Y - rIn),
						new Vector2(sp.X + rIn, sp.Y),
						new Vector2(sp.X, sp.Y + rIn),
						new Vector2(sp.X - rIn, sp.Y)
					};
					DrawColoredPolygon(outerDiamond, outlineCol);
					DrawColoredPolygon(innerDiamond, fillCol);
				}
			}

			// 3. Co-op teammates
			foreach (var mate in _owner.TeammateMarkers)
			{
				Vector2 sp = MapToScreen(mate.MapPos);
				if (mate.IsDead)
				{
					const float d = 2.6f;
					Color bg = new Color(0.04f, 0.02f, 0.03f, 0.95f);
					Color red = new Color(0.92f, 0.30f, 0.36f, 0.95f);
					DrawLine(sp + new Vector2(-d, -d), sp + new Vector2(d, d), bg, 3.0f);
					DrawLine(sp + new Vector2(-d, d), sp + new Vector2(d, -d), bg, 3.0f);
					DrawLine(sp + new Vector2(-d, -d), sp + new Vector2(d, d), red, 1.5f);
					DrawLine(sp + new Vector2(-d, d), sp + new Vector2(d, -d), red, 1.5f);
				}
				else
				{
					DrawCircle(sp, 3.6f, new Color(0.02f, 0.04f, 0.07f, 0.95f));
					DrawCircle(sp, 2.5f, DungeonVisuals.ArcaneCyan);
					DrawCircle(sp + new Vector2(-0.5f, -0.5f), 0.9f, new Color(0.86f, 0.98f, 1.0f, 0.9f));
				}
			}

			// 4. Local player (drawn on top)
			if (_owner.HasLocalPlayer)
			{
				Vector2 sp = MapToScreen(_owner.LocalPlayerMapPos);
				if (_owner.LocalPlayerDead)
				{
					const float d = 2.8f;
					DrawLine(sp + new Vector2(-d, -d), sp + new Vector2(d, d), new Color(0.05f, 0.02f, 0.02f, 0.95f), 3.2f);
					DrawLine(sp + new Vector2(-d, d), sp + new Vector2(d, -d), new Color(0.05f, 0.02f, 0.02f, 0.95f), 3.2f);
					DrawLine(sp + new Vector2(-d, -d), sp + new Vector2(d, d), new Color(0.98f, 0.35f, 0.38f, 0.98f), 1.6f);
					DrawLine(sp + new Vector2(-d, d), sp + new Vector2(d, -d), new Color(0.98f, 0.35f, 0.38f, 0.98f), 1.6f);
				}
				else
				{
					Vector2 aimEnd = sp + _owner.LocalPlayerAimDir * 5.2f;
					DrawLine(sp, aimEnd, new Color(0.04f, 0.03f, 0.01f, 0.95f), 2.8f);
					DrawLine(sp, aimEnd, new Color(1.0f, 0.92f, 0.56f, 0.96f), 1.4f);

					DrawCircle(sp, 3.9f, new Color(0.04f, 0.03f, 0.01f, 0.96f));
					DrawCircle(sp, 2.8f, new Color(1.0f, 0.96f, 0.78f, 1.0f));
					DrawCircle(sp, 1.5f, Colors.White);
				}
			}
		}
	}
}
