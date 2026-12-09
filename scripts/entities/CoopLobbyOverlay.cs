using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Full-screen Obsidian &amp; Brass Co-op Lobby overlay opened from MainMenu.
/// Handles ENet Host/Join setup, hero selection, ready state, and party roster display.
/// </summary>
public partial class CoopLobbyOverlay : Control
{
	private readonly Action _onClosed;
	private Font _titleFont;
	private Font _mainFont;

	private LineEdit _nameInput;
	private LineEdit _portHostInput;
	private LineEdit _ipJoinInput;
	private LineEdit _portJoinInput;
	private Control _connectSection;
	private Control _sessionSection;
	private Label _sessionHeaderLabel;
	private VBoxContainer _partyListBox;
	private Label _statusLabel;
	private Button _actionBtn;
	private Label _titleLabel;
	private Panel _leftPanel;
	private Panel _rightPanel;
	private Button _backBtn;
	private HBoxContainer _nameRow;
	private Label _heroHeader;
	private GridContainer _heroGrid;
	private Label _partyHeader;
	private readonly Button[] _heroButtons = new Button[4];
	private static readonly string[] HeroNames = { "Knight", "Magician", "Rogue", "Berserker" };
	private static readonly Color[] HeroAccents =
	{
		new Color(1.0f, 0.72f, 0.24f),
		new Color(0.32f, 0.80f, 1.0f),
		new Color(0.34f, 0.92f, 0.56f),
		new Color(0.96f, 0.34f, 0.38f)
	};

	private string _localHero = "Knight";
	private bool _localReady = false;

	public CoopLobbyOverlay() : this(null) { }

	public CoopLobbyOverlay(Action onClosed)
	{
		_onClosed = onClosed;
		Name = "CoopLobbyRoot";
	}

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_titleFont = GameResourceCache.GetSilverFont();
		_mainFont = GameResourceCache.GetForwardFont();

		Vector2 viewSize = GetViewport().GetVisibleRect().Size;
		float W = viewSize.X;
		float H = viewSize.Y;

		var backdrop = new ColorRect
		{
			Color = new Color(0.03f, 0.032f, 0.05f, 0.94f)
		};
		backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(backdrop);

		var vig = new ColorRect
		{
			Material = DungeonVisuals.GetVignetteMaterial(0.75f, 0.55f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		vig.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(vig);

		_titleLabel = new Label
		{
			Text = "CO-OP DUNGEON LOBBY (2-4 PLAYERS)",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Position = new Vector2(0, 14),
			Size = new Vector2(W, 44)
		};
		_titleLabel.AddThemeFontOverride("font", _titleFont);
		_titleLabel.AddThemeFontSizeOverride("font_size", 42);
		_titleLabel.AddThemeColorOverride("font_color", DungeonVisuals.ArcaneCyan);
		DungeonVisuals.ApplyPixelOutline(_titleLabel, 3);
		AddChild(_titleLabel);

		float contentTop = 68.0f;
		float contentH = Mathf.Max(260.0f, H - 134.0f);
		float leftW = Mathf.Clamp(W * 0.48f, 340.0f, 480.0f);
		float rightX = 28.0f + leftW + 16.0f;
		float rightW = Mathf.Max(260.0f, W - rightX - 28.0f);

		_leftPanel = CreateFramedPanel(new Vector2(28.0f, contentTop), new Vector2(leftW, contentH), DungeonVisuals.BrassDim);
		AddChild(_leftPanel);
		BuildLeftColumn(_leftPanel, leftW, contentH);

		_rightPanel = CreateFramedPanel(new Vector2(rightX, contentTop), new Vector2(rightW, contentH), DungeonVisuals.ArcaneCyan.Darkened(0.35f));
		AddChild(_rightPanel);
		BuildRightColumn(_rightPanel, rightW, contentH);

		_backBtn = new Button
		{
			Text = "< BACK",
			Position = new Vector2(28.0f, H - 56.0f),
			CustomMinimumSize = new Vector2(146, 40),
			Size = new Vector2(146, 40)
		};
		DungeonVisuals.StyleButton(_backBtn, DungeonVisuals.IronBorder.Lightened(0.35f), _titleFont, 26, 5);
		_backBtn.Pressed += CloseOverlay;
		AddChild(_backBtn);

		_actionBtn = new Button
		{
			Text = "START RUN >",
			Position = new Vector2(W - 258.0f, H - 56.0f),
			CustomMinimumSize = new Vector2(230, 40),
			Size = new Vector2(230, 40),
			Visible = false
		};
		DungeonVisuals.StyleButton(_actionBtn, DungeonVisuals.Emerald, _titleFont, 26, 5, new Color(0.06f, 0.16f, 0.10f, 0.98f));
		_actionBtn.Pressed += OnActionPressed;
		AddChild(_actionBtn);

		if (NetworkManager.Instance != null)
		{
			NetworkManager.Instance.LobbyUpdated += RefreshUI;
			NetworkManager.Instance.StatusMessage += OnStatusMessage;
			NetworkManager.Instance.ConnectionSucceeded += RefreshUI;
			NetworkManager.Instance.ConnectionFailed += RefreshUI;
			NetworkManager.Instance.ServerDisconnected += RefreshUI;
		}
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged += OnViewportResized;
		}

		RefreshUI();
		MainMenu.ConnectButtonSounds(this);
	}

	public override void _ExitTree()
	{
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged -= OnViewportResized;
		}
		if (NetworkManager.Instance != null)
		{
			NetworkManager.Instance.LobbyUpdated -= RefreshUI;
			NetworkManager.Instance.StatusMessage -= OnStatusMessage;
			NetworkManager.Instance.ConnectionSucceeded -= RefreshUI;
			NetworkManager.Instance.ConnectionFailed -= RefreshUI;
			NetworkManager.Instance.ServerDisconnected -= RefreshUI;
		}
	}

	private Panel CreateFramedPanel(Vector2 pos, Vector2 size, Color borderCol)
	{
		var panel = new Panel
		{
			Position = pos,
			Size = size
		};
		panel.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePanelStyle(
			DungeonVisuals.ObsidianPanel, borderCol, 2, 6, 8));
		DungeonVisuals.AttachFrameAccent(panel, borderCol.Lightened(0.2f), 5);
		return panel;
	}

	private void BuildLeftColumn(Panel parent, float w, float h)
	{
		float pad = 16.0f;
		float innerW = w - pad * 2.0f;

		_nameRow = new HBoxContainer
		{
			Position = new Vector2(pad, 14),
			Size = new Vector2(innerW, 30)
		};
		_nameRow.AddThemeConstantOverride("separation", 10);
		parent.AddChild(_nameRow);

		var nameLbl = CreateLabel("YOUR NAME:", 20, DungeonVisuals.Parchment);
		nameLbl.CustomMinimumSize = new Vector2(115, 28);
		_nameRow.AddChild(nameLbl);

		_nameInput = CreateStyledInput(SettingsManager.CoopPlayerName, innerW - 125);
		_nameInput.MaxLength = 14;
		_nameInput.FocusExited += SaveCoopNameSetting;
		_nameInput.TextSubmitted += _ => SaveCoopNameSetting();
		_nameRow.AddChild(_nameInput);

		// Connection form (shown while disconnected)
		_connectSection = new VBoxContainer
		{
			Position = new Vector2(pad, 54),
			Size = new Vector2(innerW, 166)
		};
		_connectSection.AddThemeConstantOverride("separation", 8);
		parent.AddChild(_connectSection);

		var hostHeader = CreateLabel("HOST NEW SESSION", 20, DungeonVisuals.BrassGold);
		_connectSection.AddChild(hostHeader);

		var hostRow = new HBoxContainer();
		hostRow.AddThemeConstantOverride("separation", 8);
		_connectSection.AddChild(hostRow);

		var portLbl = CreateLabel("PORT:", 18, DungeonVisuals.MutedSlate);
		portLbl.CustomMinimumSize = new Vector2(54, 28);
		hostRow.AddChild(portLbl);

		_portHostInput = CreateStyledInput(NetworkManager.DefaultPort.ToString(), 80);
		hostRow.AddChild(_portHostInput);

		var hostBtn = new Button
		{
			Text = "HOST LOBBY",
			CustomMinimumSize = new Vector2(innerW - 150, 32),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		DungeonVisuals.StyleButton(hostBtn, DungeonVisuals.BrassGold, _titleFont, 21, 4, DungeonVisuals.ObsidianCard, 8, 3);
		hostBtn.Pressed += OnHostPressed;
		hostRow.AddChild(hostBtn);

		var joinHeader = CreateLabel("JOIN EXISTING SESSION", 20, DungeonVisuals.ArcaneCyan);
		_connectSection.AddChild(joinHeader);

		var joinRow = new HBoxContainer();
		joinRow.AddThemeConstantOverride("separation", 6);
		_connectSection.AddChild(joinRow);

		_ipJoinInput = CreateStyledInput("127.0.0.1", innerW * 0.44f);
		_ipJoinInput.PlaceholderText = "Host IP";
		joinRow.AddChild(_ipJoinInput);

		_portJoinInput = CreateStyledInput(NetworkManager.DefaultPort.ToString(), 68);
		_portJoinInput.PlaceholderText = "Port";
		joinRow.AddChild(_portJoinInput);

		var joinBtn = new Button
		{
			Text = "JOIN",
			CustomMinimumSize = new Vector2(88, 32),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		DungeonVisuals.StyleButton(joinBtn, DungeonVisuals.ArcaneCyan, _titleFont, 21, 4, DungeonVisuals.ObsidianCard, 8, 3);
		joinBtn.Pressed += OnJoinPressed;
		joinRow.AddChild(joinBtn);

		// Active session header (shown while connected)
		_sessionSection = new VBoxContainer
		{
			Position = new Vector2(pad, 54),
			Size = new Vector2(innerW, 110),
			Visible = false
		};
		_sessionSection.AddThemeConstantOverride("separation", 10);
		parent.AddChild(_sessionSection);

		_sessionHeaderLabel = CreateLabel("CONNECTED TO LOBBY", 22, DungeonVisuals.Emerald);
		_sessionSection.AddChild(_sessionHeaderLabel);

		var leaveBtn = new Button
		{
			Text = "DISCONNECT / LEAVE LOBBY",
			CustomMinimumSize = new Vector2(innerW, 34)
		};
		DungeonVisuals.StyleButton(leaveBtn, DungeonVisuals.Crimson, _titleFont, 20, 4, new Color(0.18f, 0.05f, 0.06f, 0.95f), 8, 4);
		leaveBtn.Pressed += OnLeaveLobbyPressed;
		_sessionSection.AddChild(leaveBtn);

		// Hero selection grid
		float heroTop = Mathf.Max(252.0f, h - 128.0f);
		_heroHeader = CreateLabel("SELECT YOUR HERO", 20, DungeonVisuals.BrassGold);
		_heroHeader.Position = new Vector2(pad, heroTop - 26.0f);
		_heroHeader.Size = new Vector2(innerW, 24);
		parent.AddChild(_heroHeader);

		_heroGrid = new GridContainer
		{
			Columns = 2,
			Position = new Vector2(pad, heroTop),
			Size = new Vector2(innerW, 92)
		};
		_heroGrid.AddThemeConstantOverride("h_separation", 8);
		_heroGrid.AddThemeConstantOverride("v_separation", 8);
		parent.AddChild(_heroGrid);

		for (int i = 0; i < 4; i++)
		{
			int idx = i;
			var btn = new Button
			{
				Text = HeroNames[i].ToUpperInvariant(),
				CustomMinimumSize = new Vector2((innerW - 8.0f) * 0.5f, 38),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			btn.Pressed += () => OnHeroSelected(HeroNames[idx]);
			_heroGrid.AddChild(btn);
			_heroButtons[i] = btn;
		}
	}

	private void BuildRightColumn(Panel parent, float w, float h)
	{
		float pad = 16.0f;
		float innerW = w - pad * 2.0f;

		_partyHeader = CreateLabel("PARTY ROSTER (MAX 4)", 24, DungeonVisuals.BrassGold);
		_partyHeader.Position = new Vector2(pad, 14);
		_partyHeader.Size = new Vector2(innerW, 28);
		parent.AddChild(_partyHeader);

		_partyListBox = new VBoxContainer
		{
			Position = new Vector2(pad, 52),
			Size = new Vector2(innerW, h - 118.0f)
		};
		_partyListBox.AddThemeConstantOverride("separation", 8);
		parent.AddChild(_partyListBox);

		_statusLabel = new Label
		{
			Text = "Host a lobby or enter host IP to join.",
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			Position = new Vector2(pad, h - 54.0f),
			Size = new Vector2(innerW, 42)
		};
		_statusLabel.AddThemeFontOverride("font", _titleFont);
		_statusLabel.AddThemeFontSizeOverride("font_size", 18);
		_statusLabel.AddThemeColorOverride("font_color", DungeonVisuals.MutedSlate);
		parent.AddChild(_statusLabel);
	}

	private Label CreateLabel(string text, int fontSize, Color color)
	{
		var lbl = new Label
		{
			Text = text,
			VerticalAlignment = VerticalAlignment.Center
		};
		lbl.AddThemeFontOverride("font", _titleFont);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", color);
		DungeonVisuals.ApplyPixelOutline(lbl, 2);
		return lbl;
	}

	private LineEdit CreateStyledInput(string initialText, float width)
	{
		var edit = new LineEdit
		{
			Text = initialText,
			CustomMinimumSize = new Vector2(width, 30),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		edit.AddThemeFontOverride("font", _titleFont);
		edit.AddThemeFontSizeOverride("font_size", 20);
		edit.AddThemeColorOverride("font_color", DungeonVisuals.Parchment);
		edit.AddThemeStyleboxOverride("normal", DungeonVisuals.CreatePillStyle(
			DungeonVisuals.ObsidianDeep, DungeonVisuals.IronBorder, 1, 3, 8, 3));
		edit.AddThemeStyleboxOverride("focus", DungeonVisuals.CreatePillStyle(
			DungeonVisuals.ObsidianCard, DungeonVisuals.ArcaneCyan, 2, 3, 8, 3));
		return edit;
	}

	private void SaveCoopNameSetting()
	{
		if (_nameInput == null) return;
		string sanitized = NetworkManager.SanitizePlayerName(_nameInput.Text, "Adventurer");
		SettingsManager.CoopPlayerName = sanitized;
		SettingsManager.SaveSettings();
	}

	private void OnHostPressed()
	{
		SaveCoopNameSetting();
		if (NetworkManager.Instance == null)
		{
			OnStatusMessage("Network manager unavailable.");
			return;
		}
		if (!TryParsePort(_portHostInput.Text, out int port))
		{
			OnStatusMessage($"Invalid port. Enter a number between 1024 and 65535 (default {NetworkManager.DefaultPort}).");
			return;
		}
		string name = _nameInput.Text;
		_localReady = true;
		Error err = NetworkManager.Instance.HostGame(port, name, _localHero);
		if (err == Error.Ok)
		{
			RefreshUI();
		}
	}

	private void OnJoinPressed()
	{
		SaveCoopNameSetting();
		if (NetworkManager.Instance == null)
		{
			OnStatusMessage("Network manager unavailable.");
			return;
		}
		if (!TryParsePort(_portJoinInput.Text, out int port))
		{
			OnStatusMessage($"Invalid port. Enter a number between 1024 and 65535 (default {NetworkManager.DefaultPort}).");
			return;
		}
		string ip = _ipJoinInput.Text;
		string name = _nameInput.Text;
		_localReady = false;
		Error err = NetworkManager.Instance.JoinGame(ip, port, name, _localHero);
		if (err == Error.Ok)
		{
			RefreshUI();
		}
	}

	private void OnLeaveLobbyPressed()
	{
		_localReady = false;
		NetworkManager.Instance?.Disconnect(returnToMenu: false);
		OnStatusMessage("Left lobby.");
		RefreshUI();
	}

	private void OnViewportResized()
	{
		var vp = GetViewport();
		if (vp == null) return;
		Vector2 viewSize = vp.GetVisibleRect().Size;
		float W = viewSize.X;
		float H = viewSize.Y;
		float contentTop = 68.0f;
		float contentH = Mathf.Max(348.0f, H - 134.0f);
		float leftW = Mathf.Clamp(W * 0.48f, 340.0f, 480.0f);
		float rightX = 28.0f + leftW + 16.0f;
		float rightW = Mathf.Max(260.0f, W - rightX - 28.0f);
		float pad = 16.0f;

		if (IsInstanceValid(_titleLabel)) _titleLabel.Size = new Vector2(W, 44);
		if (IsInstanceValid(_leftPanel))
		{
			_leftPanel.Position = new Vector2(28.0f, contentTop);
			_leftPanel.Size = new Vector2(leftW, contentH);
			float innerW = leftW - pad * 2.0f;
			if (IsInstanceValid(_nameRow)) _nameRow.Size = new Vector2(innerW, 30);
			if (IsInstanceValid(_connectSection)) _connectSection.Size = new Vector2(innerW, 166);
			if (IsInstanceValid(_sessionSection)) _sessionSection.Size = new Vector2(innerW, 110);
			float heroTop = Mathf.Max(252.0f, contentH - 128.0f);
			if (IsInstanceValid(_heroHeader))
			{
				_heroHeader.Position = new Vector2(pad, heroTop - 26.0f);
				_heroHeader.Size = new Vector2(innerW, 24);
			}
			if (IsInstanceValid(_heroGrid))
			{
				_heroGrid.Position = new Vector2(pad, heroTop);
				_heroGrid.Size = new Vector2(innerW, 92);
			}
		}
		if (IsInstanceValid(_rightPanel))
		{
			_rightPanel.Position = new Vector2(rightX, contentTop);
			_rightPanel.Size = new Vector2(rightW, contentH);
			float innerW = rightW - pad * 2.0f;
			if (IsInstanceValid(_partyHeader)) _partyHeader.Size = new Vector2(innerW, 28);
			if (IsInstanceValid(_partyListBox)) _partyListBox.Size = new Vector2(innerW, contentH - 118.0f);
			if (IsInstanceValid(_statusLabel))
			{
				_statusLabel.Position = new Vector2(pad, contentH - 54.0f);
				_statusLabel.Size = new Vector2(innerW, 42);
			}
		}
		if (IsInstanceValid(_backBtn)) _backBtn.Position = new Vector2(28.0f, H - 56.0f);
		if (IsInstanceValid(_actionBtn)) _actionBtn.Position = new Vector2(W - 258.0f, H - 56.0f);
	}

	private void OnHeroSelected(string heroName)
	{
		var nm = NetworkManager.Instance;
		if (nm != null && nm.IsCoopSession && nm.ConnectionState == NetworkManager.SessionConnectionState.Connecting)
		{
			return;
		}
		_localHero = heroName;
		if (nm != null && nm.IsCoopSession && !nm.IsHost)
		{
			_localReady = false;
		}
		nm?.SelectCharacter(heroName);
		RefreshUI();
	}

	private void OnActionPressed()
	{
		var nm = NetworkManager.Instance;
		if (nm == null || !nm.IsCoopSession) return;
		if (nm.ConnectionState != NetworkManager.SessionConnectionState.Connected) return;

		if (nm.IsHost)
		{
			if (!nm.CanStartCoopRun())
			{
				OnStatusMessage("All connected players must click READY first.");
				return;
			}
			nm.StartCoopRun();
		}
		else
		{
			bool nextReady = !_localReady;
			_localReady = nextReady;
			nm.SetLocalReady(nextReady);
			RefreshUI();
		}
	}

	private void OnStatusMessage(string msg)
	{
		if (IsInstanceValid(_statusLabel))
		{
			_statusLabel.Text = msg;
		}
	}

	private static string GetPrimaryLanIp()
	{
		string bestIp = "127.0.0.1";
		int bestScore = -1;
		foreach (string addr in IP.GetLocalAddresses())
		{
			if (string.IsNullOrEmpty(addr) || addr.Contains(':')) continue;
			if (addr == "127.0.0.1" || addr.StartsWith("169.254.", StringComparison.Ordinal)) continue;

			int score = 1;
			bool endsWithHostGateway = addr.EndsWith(".1", StringComparison.Ordinal);
			if (addr.StartsWith("192.168.", StringComparison.Ordinal))
			{
				// Deprioritize VirtualBox/VMware host-only adapters (commonly 192.168.56.1, etc.)
				score = endsWithHostGateway ? 30 : 100;
			}
			else if (addr.StartsWith("10.", StringComparison.Ordinal))
			{
				score = endsWithHostGateway ? 25 : 85;
			}
			else if (addr.StartsWith("172.", StringComparison.Ordinal))
			{
				string[] octets = addr.Split('.');
				bool isPrivate172 = octets.Length == 4 && int.TryParse(octets[1], out int second) && second >= 16 && second <= 31;
				score = isPrivate172 ? (endsWithHostGateway ? 15 : 65) : 10;
			}

			if (score > bestScore)
			{
				bestScore = score;
				bestIp = addr;
			}
		}
		return bestIp;
	}

	private void RefreshUI()
	{
		var nm = NetworkManager.Instance;
		bool inSession = nm != null && nm.IsCoopSession;
		bool isHost = nm != null && nm.IsHost;
		bool isConnecting = inSession && nm.ConnectionState == NetworkManager.SessionConnectionState.Connecting;
		bool isConnected = inSession && nm.ConnectionState == NetworkManager.SessionConnectionState.Connected;

		if (isConnected)
		{
			var me = nm.GetLobbyPlayer(nm.LocalPeerId);
			if (me != null)
			{
				if (!isHost) _localReady = me.IsReady;
				if (!string.IsNullOrEmpty(me.CharacterName)) _localHero = me.CharacterName;
			}
		}

		if (IsInstanceValid(_connectSection)) _connectSection.Visible = !inSession;
		if (IsInstanceValid(_sessionSection)) _sessionSection.Visible = inSession;
		if (IsInstanceValid(_nameInput)) _nameInput.Editable = !inSession;

		if (inSession && IsInstanceValid(_sessionHeaderLabel))
		{
			_sessionHeaderLabel.Text = isHost
				? $"HOSTING {GetPrimaryLanIp()}:{ParsePort(_portHostInput.Text)}"
				: (isConnecting ? "CONNECTING TO HOST..." : "CONNECTED TO HOST");
		}

		RefreshHeroButtons();
		RefreshPartyList();

		if (IsInstanceValid(_actionBtn))
		{
			_actionBtn.Visible = inSession;
			if (isHost)
			{
				bool canStart = nm.CanStartCoopRun();
				_actionBtn.Text = "START CO-OP RUN >";
				_actionBtn.Disabled = !canStart;
				DungeonVisuals.StyleButton(_actionBtn, DungeonVisuals.Emerald, _titleFont, 25, 5,
					canStart ? new Color(0.06f, 0.18f, 0.10f, 0.98f) : DungeonVisuals.ObsidianDeep);
			}
			else if (isConnecting)
			{
				_actionBtn.Disabled = true;
				_actionBtn.Text = "CONNECTING...";
				DungeonVisuals.StyleButton(_actionBtn, DungeonVisuals.IronBorder, _titleFont, 22, 5, DungeonVisuals.ObsidianDeep);
			}
			else if (isConnected)
			{
				_actionBtn.Disabled = false;
				_actionBtn.Text = _localReady ? "READY (CLICK TO CANCEL)" : "MARK READY";
				Color accent = _localReady ? DungeonVisuals.BrassGold : DungeonVisuals.ArcaneCyan;
				DungeonVisuals.StyleButton(_actionBtn, accent, _titleFont, 22, 5, DungeonVisuals.ObsidianCard);
			}
		}
	}

	private void RefreshHeroButtons()
	{
		var nm = NetworkManager.Instance;
		bool isConnecting = nm != null && nm.IsCoopSession && nm.ConnectionState == NetworkManager.SessionConnectionState.Connecting;
		for (int i = 0; i < _heroButtons.Length; i++)
		{
			var btn = _heroButtons[i];
			if (!IsInstanceValid(btn)) continue;
			btn.Disabled = isConnecting;
			bool selected = string.Equals(HeroNames[i], _localHero, StringComparison.OrdinalIgnoreCase);
			Color accent = HeroAccents[i];
			Color bg = selected
				? new Color(accent.R * 0.18f + 0.06f, accent.G * 0.18f + 0.06f, accent.B * 0.18f + 0.08f, 0.98f)
				: DungeonVisuals.ObsidianDeep;
			DungeonVisuals.StyleButton(btn, selected ? accent : DungeonVisuals.IronBorder, _titleFont, 20, 4, bg, 6, 4);
		}
	}

	private void RefreshPartyList()
	{
		if (!IsInstanceValid(_partyListBox)) return;
		foreach (Node child in _partyListBox.GetChildren())
		{
			child.QueueFree();
		}

		var nm = NetworkManager.Instance;
		var players = nm != null && nm.IsCoopSession
			? nm.GetOrderedLobbyPlayers()
			: new List<NetworkManager.LobbyPlayerInfo>();

		for (int slot = 0; slot < NetworkManager.MaxPlayers; slot++)
		{
			var card = new PanelContainer
			{
				CustomMinimumSize = new Vector2(0, 48),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};

			if (slot < players.Count)
			{
				var p = players[slot];
				bool isHostSlot = p.PeerId == 1L;
				Color accent = GetHeroAccent(p.CharacterName);
				card.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePanelStyle(
					DungeonVisuals.ObsidianCard, accent.Darkened(0.15f), 2, 4, 3));

				var row = new HBoxContainer();
				row.AddThemeConstantOverride("separation", 10);

				var margin = new MarginContainer();
				margin.AddThemeConstantOverride("margin_left", 10);
				margin.AddThemeConstantOverride("margin_right", 10);
				margin.AddThemeConstantOverride("margin_top", 4);
				margin.AddThemeConstantOverride("margin_bottom", 4);
				margin.AddChild(row);
				card.AddChild(margin);

				string youTag = (nm != null && p.PeerId == nm.LocalPeerId) ? " (YOU)" : "";
				var nameLbl = CreateLabel($"{p.PlayerName}{youTag}", 20, DungeonVisuals.Parchment);
				nameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
				row.AddChild(nameLbl);

				var heroLbl = CreateLabel(p.CharacterName.ToUpperInvariant(), 19, accent);
				heroLbl.CustomMinimumSize = new Vector2(88, 24);
				heroLbl.HorizontalAlignment = HorizontalAlignment.Center;
				row.AddChild(heroLbl);

				string stateText = isHostSlot ? "[HOST]" : (p.IsReady ? "[READY]" : "[WAIT]");
				Color stateCol = isHostSlot ? DungeonVisuals.BrassGold : (p.IsReady ? DungeonVisuals.Emerald : DungeonVisuals.MutedSlate);
				var stateLbl = CreateLabel(stateText, 19, stateCol);
				stateLbl.CustomMinimumSize = new Vector2(68, 24);
				stateLbl.HorizontalAlignment = HorizontalAlignment.Right;
				row.AddChild(stateLbl);
			}
			else
			{
				card.AddThemeStyleboxOverride("panel", DungeonVisuals.CreatePanelStyle(
					DungeonVisuals.ObsidianDeep, DungeonVisuals.IronBorder.Darkened(0.35f), 1, 4, 1));
				var emptyLbl = CreateLabel($"SLOT #{slot + 1} — OPEN", 18, DungeonVisuals.IronBorder.Lightened(0.25f));
				emptyLbl.HorizontalAlignment = HorizontalAlignment.Center;
				card.AddChild(emptyLbl);
			}

			_partyListBox.AddChild(card);
		}
	}

	private static Color GetHeroAccent(string hero)
	{
		for (int i = 0; i < HeroNames.Length; i++)
		{
			if (string.Equals(HeroNames[i], hero, StringComparison.OrdinalIgnoreCase))
				return HeroAccents[i];
		}
		return DungeonVisuals.BrassGold;
	}

	private static bool TryParsePort(string text, out int port)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			port = NetworkManager.DefaultPort;
			return true;
		}
		if (int.TryParse(text.Trim(), out int p) && p >= 1024 && p <= 65535)
		{
			port = p;
			return true;
		}
		port = NetworkManager.DefaultPort;
		return false;
	}

	private static int ParsePort(string text)
	{
		return TryParsePort(text, out int p) ? p : NetworkManager.DefaultPort;
	}

	private void CloseOverlay()
	{
		SaveCoopNameSetting();
		NetworkManager.Instance?.Disconnect(returnToMenu: false);
		_onClosed?.Invoke();
		QueueFree();
	}

	public override void _Input(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			if (GetViewport()?.GuiGetFocusOwner() is LineEdit focusedEdit)
			{
				focusedEdit.ReleaseFocus();
				GetViewport().SetInputAsHandled();
				return;
			}
			CloseOverlay();
			GetViewport().SetInputAsHandled();
		}
	}
}
