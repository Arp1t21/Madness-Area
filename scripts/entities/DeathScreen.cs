using Godot;
using System;
using System.Collections.Generic;

public partial class DeathScreen : CanvasLayer
{
	private string _charName = "Hero";
	private SpriteFrames _charAnimations;
	private int _levelReached;
	private float _timePlayed;
	private int _coins;
	private List<string> _weapons = new List<string>();

	public void SetupStats(string name, SpriteFrames anims, int level, float time, int coins, List<string> weapons)
	{
		_charName = string.IsNullOrEmpty(name) ? "Hero" : name;
		_charAnimations = anims;
		_levelReached = level;
		_timePlayed = time;
		_coins = coins;
		_weapons = weapons ?? new List<string>();
	}

	private bool _introCanSkip = false;
	private bool _introSkipped = false;
	private Panel _heroPedestal;
	private TextureRect _crimsonGlow;
	private ColorRect _plinth;
	private AnimatedSprite2D _heroSprite;
	private Panel _statsCard;
	private VBoxContainer _statsVBox;
	private Button _backBtn;

	public override void _ExitTree()
	{
		var vp = GetViewport();
		if (vp != null)
		{
			vp.SizeChanged -= LayoutStatsSummary;
		}
	}

	public override void _Input(InputEvent @event)
	{
		if (_introCanSkip && !_introSkipped)
		{
			if ((@event is InputEventKey k && k.Pressed && !k.Echo) ||
				(@event is InputEventMouseButton mb && mb.Pressed &&
				 mb.ButtonIndex != MouseButton.WheelUp &&
				 mb.ButtonIndex != MouseButton.WheelDown &&
				 mb.ButtonIndex != MouseButton.WheelLeft &&
				 mb.ButtonIndex != MouseButton.WheelRight))
			{
				_introSkipped = true;
				GetViewport().SetInputAsHandled();
				return;
			}
		}

		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
		}
	}

	public override async void _Ready()
	{
		Name = "DeathScreen";
		AddToGroup("ModalUI");
		ProcessMode = ProcessModeEnum.Always;
		Layer = 30;
		SettingsManager.ApplyFontQualityFixes();

		var rootControl = new Control();
		AddChild(rootControl);
		rootControl.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		var blackOverlay = new ColorRect();
		blackOverlay.Color = new Color(0.02f, 0.01f, 0.015f, 1.0f);
		rootControl.AddChild(blackOverlay);
		blackOverlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		var vig = new ColorRect
		{
			Material = DungeonVisuals.GetVignetteMaterial(0.85f, 0.60f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vig.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		rootControl.AddChild(vig);

		var titleFont = GameResourceCache.GetSilverFont();
		var bigFont = GameResourceCache.GetForwardFont();

		var introBox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			Modulate = new Color(1, 1, 1, 0),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		introBox.AddThemeConstantOverride("separation", 10);
		introBox.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		rootControl.AddChild(introBox);

		var youDiedLabel = new Label
		{
			Text = "YOU DIED",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		youDiedLabel.AddThemeFontOverride("font", bigFont);
		youDiedLabel.AddThemeFontSizeOverride("font_size", 46);
		youDiedLabel.AddThemeColorOverride("font_color", DungeonVisuals.CrimsonBright);
		DungeonVisuals.ApplyPixelOutline(youDiedLabel, 4, new Color(0.08f, 0f, 0f, 1f), 3, 3);
		introBox.AddChild(youDiedLabel);

		var subDiedLabel = new Label
		{
			Text = $"FALLEN ON FLOOR {_levelReached}   •   CLICK OR PRESS ANY KEY",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (titleFont != null) subDiedLabel.AddThemeFontOverride("font", titleFont);
		subDiedLabel.AddThemeFontSizeOverride("font_size", 20);
		subDiedLabel.AddThemeColorOverride("font_color", DungeonVisuals.MutedSlate);
		DungeonVisuals.ApplyPixelOutline(subDiedLabel, 1);
		introBox.AddChild(subDiedLabel);

		var fadeIn = introBox.CreateTween();
		fadeIn.SetPauseMode(Tween.TweenPauseMode.Process);
		fadeIn.TweenProperty(introBox, "modulate:a", 1.0f, 0.55f);

		var tree = GetTree();
		if (tree == null) return;
		await ToSignal(tree.CreateTimer(0.65, true), "timeout");
		if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
		_introCanSkip = true;

		float waited = 0.0f;
		while (waited < 2.0f && !_introSkipped && GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion())
		{
			tree = GetTree();
			if (tree == null) return;
			await ToSignal(tree.CreateTimer(0.1, true), "timeout");
			waited += 0.1f;
		}
		if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
		_introCanSkip = false;

		// 2. Transition to Stats screen
		if (GodotObject.IsInstanceValid(introBox))
		{
			introBox.QueueFree();
		}
		
		blackOverlay.Color = new Color(0.025f, 0.015f, 0.025f, 0.94f);
		Vector2 viewSize = GetViewport().GetVisibleRect().Size;

		// Left Side: Hero Pedestal & Crimson Halo
		Vector2 heroPos = new Vector2(viewSize.X * 0.23f, viewSize.Y * 0.50f);
		_heroPedestal = new Panel
		{
			Position = heroPos - new Vector2(81, 93),
			Size = new Vector2(162, 186),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_heroPedestal.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianDeep, new Color(0.75f, 0.20f, 0.25f, 0.75f), 2, 5, 10));
		DungeonVisuals.AttachFrameAccent(_heroPedestal, DungeonVisuals.Crimson, 5);
		rootControl.AddChild(_heroPedestal);

		_crimsonGlow = new TextureRect
		{
			Texture = GameResourceCache.GetRadialGlowTexture(
				new Color(0.95f, 0.18f, 0.22f, 0.35f),
				new Color(0.6f, 0.08f, 0.12f, 0.08f),
				0.5f, 54, new Vector2(0.9f, 0.9f)),
			Position = heroPos - new Vector2(54, 54),
			Size = new Vector2(108, 108),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		rootControl.AddChild(_crimsonGlow);

		// Stone pedestal shelf under the hero sprite
		_plinth = new ColorRect
		{
			Color = new Color(0.18f, 0.08f, 0.10f, 0.95f),
			Position = new Vector2(heroPos.X - 46, heroPos.Y + 46),
			Size = new Vector2(92, 6),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		rootControl.AddChild(_plinth);

		if (_charAnimations != null)
		{
			_heroSprite = new AnimatedSprite2D();
			_heroSprite.SpriteFrames = _charAnimations;
			_heroSprite.Position = heroPos + new Vector2(0, 4);
			_heroSprite.Scale = new Vector2(5.5f, 5.5f);
			_heroSprite.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
			rootControl.AddChild(_heroSprite);
			if (_heroSprite.SpriteFrames.HasAnimation("idle"))
			{
				_heroSprite.Play("idle");
			}
		}

		// Right Side: Framed Stats Card
		_statsCard = new Panel
		{
			Position = new Vector2(viewSize.X * 0.43f, viewSize.Y * 0.12f),
			Size = new Vector2(viewSize.X * 0.51f, viewSize.Y * 0.62f)
		};
		_statsCard.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianPanel, DungeonVisuals.Crimson.Darkened(0.25f), 2, 5, 10));
		DungeonVisuals.AttachFrameAccent(_statsCard, DungeonVisuals.Crimson, 6);
		rootControl.AddChild(_statsCard);

		_statsVBox = new VBoxContainer();
		_statsVBox.Position = new Vector2(26, 18);
		_statsVBox.Size = new Vector2(_statsCard.Size.X - 52, _statsCard.Size.Y - 36);
		_statsVBox.AddThemeConstantOverride("separation", 8);
		_statsCard.AddChild(_statsVBox);

		var statsTitle = new Label();
		statsTitle.Text = "EXPEDITION FALLEN";
		statsTitle.VerticalAlignment = VerticalAlignment.Center;
		statsTitle.AddThemeFontOverride("font", titleFont);
		statsTitle.AddThemeFontSizeOverride("font_size", 40);
		statsTitle.AddThemeColorOverride("font_color", DungeonVisuals.CrimsonBright);
		DungeonVisuals.ApplyPixelOutline(statsTitle, 3);
		_statsVBox.AddChild(statsTitle);

		DungeonVisuals.AddDivider(_statsVBox, new Color(DungeonVisuals.Crimson.R, DungeonVisuals.Crimson.G, DungeonVisuals.Crimson.B, 0.55f), 2.0f);

		var rowsScroll = new ScrollContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			VerticalScrollMode = ScrollContainer.ScrollMode.Auto
		};
		_statsVBox.AddChild(rowsScroll);

		var rowsVBox = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		rowsVBox.AddThemeConstantOverride("separation", 8);
		rowsScroll.AddChild(rowsVBox);

		int mins = (int)(_timePlayed / 60);
		int secs = (int)(_timePlayed % 60);
		string timeStr = $"{mins:D2}:{secs:D2}";
		string weaponsStr = _weapons.Count > 0 ? string.Join(", ", _weapons).ToUpper() : "NONE";

		AddStatRow("HERO", _charName.ToUpper(), DungeonVisuals.Parchment, titleFont, rowsVBox);
		AddStatRow("FLOOR REACHED", _levelReached.ToString(), DungeonVisuals.BrassGold, titleFont, rowsVBox);
		AddStatRow("TIME SURVIVED", timeStr, DungeonVisuals.Parchment, titleFont, rowsVBox);
		AddStatRow("GOLD COLLECTED", _coins.ToString(), DungeonVisuals.BrassGold, titleFont, rowsVBox);
		AddStatRow("ARSENAL", weaponsStr, DungeonVisuals.ArcaneCyan, titleFont, rowsVBox);

		var localPlayer = NetworkManager.GetLocalPlayer(GetTree());
		int relicCount = localPlayer?.GetRelicIdsList().Count ?? 0;
		AddStatRow("RELICS CLAIMED", relicCount.ToString(), DungeonVisuals.Emerald, titleFont, rowsVBox);

		// Back Button aligned to Stats Card
		_backBtn = new Button();
		_backBtn.Text = "RETURN TO MAIN MENU";
		DungeonVisuals.StyleButton(_backBtn, DungeonVisuals.BrassGold, titleFont, 30, 4, DungeonVisuals.ObsidianCard, 24, 9);
		rootControl.AddChild(_backBtn);

		_backBtn.Pressed += OnBackToMainMenuPressed;
		LayoutStatsSummary();
		GetViewport().SizeChanged += LayoutStatsSummary;

		MainMenu.ConnectButtonSounds(rootControl);
		DungeonVisuals.AnimateModalOpen(_statsCard);
	}

	private void LayoutStatsSummary()
	{
		var vp = GetViewport();
		if (vp == null) return;
		Vector2 viewSize = vp.GetVisibleRect().Size;
		Vector2 heroPos = new Vector2(viewSize.X * 0.23f, viewSize.Y * 0.50f);

		if (GodotObject.IsInstanceValid(_heroPedestal))
		{
			_heroPedestal.Position = heroPos - new Vector2(81, 93);
		}
		if (GodotObject.IsInstanceValid(_crimsonGlow))
		{
			_crimsonGlow.Position = heroPos - new Vector2(54, 54);
		}
		if (GodotObject.IsInstanceValid(_plinth))
		{
			_plinth.Position = new Vector2(heroPos.X - 46, heroPos.Y + 46);
		}
		if (GodotObject.IsInstanceValid(_heroSprite))
		{
			_heroSprite.Position = heroPos + new Vector2(0, 4);
		}
		if (GodotObject.IsInstanceValid(_statsCard))
		{
			_statsCard.Position = new Vector2(viewSize.X * 0.43f, viewSize.Y * 0.12f);
			_statsCard.Size = new Vector2(Mathf.Max(320f, viewSize.X * 0.51f), Mathf.Max(220f, viewSize.Y * 0.62f));
			if (GodotObject.IsInstanceValid(_statsVBox))
			{
				_statsVBox.Position = new Vector2(26, 18);
				_statsVBox.Size = new Vector2(_statsCard.Size.X - 52, _statsCard.Size.Y - 36);
			}
			if (GodotObject.IsInstanceValid(_backBtn))
			{
				_backBtn.CustomMinimumSize = new Vector2(_statsCard.Size.X, 48);
				_backBtn.Size = new Vector2(_statsCard.Size.X, 48);
				_backBtn.Position = new Vector2(_statsCard.Position.X, Mathf.Min(viewSize.Y - 58f, _statsCard.Position.Y + _statsCard.Size.Y + 16f));
			}
		}
	}

	private void AddStatRow(string labelText, string valueText, Color valueColor, Font font, Control parent)
	{
		var row = new HBoxContainer();
		row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

		var keyLabel = new Label();
		keyLabel.Text = labelText;
		keyLabel.CustomMinimumSize = new Vector2(180, 0);
		keyLabel.VerticalAlignment = VerticalAlignment.Center;
		keyLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		keyLabel.AddThemeFontOverride("font", font);
		keyLabel.AddThemeFontSizeOverride("font_size", 24);
		keyLabel.AddThemeColorOverride("font_color", DungeonVisuals.MutedSlate);
		row.AddChild(keyLabel);

		var valLabel = new Label();
		valLabel.Text = valueText;
		valLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		valLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		valLabel.HorizontalAlignment = HorizontalAlignment.Right;
		valLabel.VerticalAlignment = VerticalAlignment.Center;
		valLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		valLabel.AddThemeFontOverride("font", font);
		valLabel.AddThemeFontSizeOverride("font_size", 26);
		valLabel.AddThemeColorOverride("font_color", valueColor);
		DungeonVisuals.ApplyPixelOutline(valLabel, 1);
		row.AddChild(valLabel);

		parent.AddChild(row);
	}

	private void OnBackToMainMenuPressed()
	{
		SaveManager.CurrentSave = null;
		SaveManager.ActiveSlotId = "";
		GetTree().Paused = false;
		Engine.TimeScale = 1.0f;
		if (NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession)
		{
			NetworkManager.Instance.Disconnect(returnToMenu: false);
		}
		GetTree().ChangeSceneToFile("res://scene/levels/main_menu.tscn");
		QueueFree();
	}
}
