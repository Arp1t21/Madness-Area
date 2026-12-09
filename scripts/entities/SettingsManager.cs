using Godot;
using System;
using System.Collections.Generic;

public static class SettingsManager
{
	private const string ConfigPath = "user://settings.cfg";
	private static bool _fontsConfigured = false;
	private static bool _hasLoaded = false;

	public static float ReverbRoomSize = 0.35f;
	public static float ReverbDampness = 0.4f;
	public static float ReverbWet = 0.2f;
	public static float ReverbDry = 0.8f;

	public static float Brightness = 1.0f;
	public static int MaxFps = 60;
	public static bool VSync = true;
	public static bool Fullscreen = true;
	public static float ScreenShake = 1.0f;

	public static float MasterVolume = 80f;
	public static float MusicVolume = 70f;
	public static float SFXVolume = 70f;
	public static string CoopPlayerName = "Adventurer";

	public static Dictionary<string, Key> KeyBinds = new Dictionary<string, Key>()
	{
		{ "move_left", Key.A },
		{ "move_right", Key.D },
		{ "move_up", Key.W },
		{ "move_down", Key.S },
		{ "interact", Key.E },
		{ "reload", Key.R },
		{ "ability_1", Key.Q },
		{ "ability_2", Key.V }
	};

	public static readonly HashSet<Key> ReservedStaticKeys = new HashSet<Key>
	{
		Key.Shift, Key.Key1, Key.Key2, Key.Key3, Key.Tab, Key.Escape
	};

	public static Dictionary<string, Key> CreateDefaultKeyBinds()
	{
		return new Dictionary<string, Key>()
		{
			{ "move_left", Key.A },
			{ "move_right", Key.D },
			{ "move_up", Key.W },
			{ "move_down", Key.S },
			{ "interact", Key.E },
			{ "reload", Key.R },
			{ "ability_1", Key.Q },
			{ "ability_2", Key.V }
		};
	}

	public static string FormatKeyShort(Key key)
	{
		return key switch
		{
			Key.Key0 => "0",
			Key.Key1 => "1",
			Key.Key2 => "2",
			Key.Key3 => "3",
			Key.Key4 => "4",
			Key.Key5 => "5",
			Key.Key6 => "6",
			Key.Key7 => "7",
			Key.Key8 => "8",
			Key.Key9 => "9",
			Key.Space => "SP",
			Key.Shift => "SH",
			Key.Ctrl => "CT",
			Key.Alt => "AL",
			Key.Tab => "TB",
			Key.Up => "UP",
			Key.Down => "DN",
			Key.Left => "LT",
			Key.Right => "RT",
			Key.Enter => "EN",
			Key.Backspace => "BS",
			_ => FormatFallbackKeyShort(key)
		};
	}

	private static string FormatFallbackKeyShort(Key key)
	{
		string s = key.ToString();
		if (s.StartsWith("Kp", StringComparison.Ordinal) && s.Length > 2) return s.Substring(2, Math.Min(2, s.Length - 2));
		return s.Length > 2 ? s.Substring(0, 2).ToUpperInvariant() : s.ToUpperInvariant();
	}

	public static string GetActionKeyLabel(string action, string fallback = "E")
	{
		if (KeyBinds.TryGetValue(action, out var k) && k != Key.None)
		{
			return FormatKeyShort(k);
		}
		return fallback;
	}

	public static string FormatKeyDisplayName(Key key)
	{
		if (key == Key.None) return "UNBOUND";
		return key switch
		{
			Key.Key0 => "0",
			Key.Key1 => "1",
			Key.Key2 => "2",
			Key.Key3 => "3",
			Key.Key4 => "4",
			Key.Key5 => "5",
			Key.Key6 => "6",
			Key.Key7 => "7",
			Key.Key8 => "8",
			Key.Key9 => "9",
			Key.Space => "SPACE",
			Key.Ctrl => "CTRL",
			Key.Alt => "ALT",
			Key.Shift => "SHIFT",
			Key.Escape => "ESC",
			Key.Backspace => "BACKSPACE",
			Key.Quoteleft => "`",
			_ => key.ToString().StartsWith("Kp", StringComparison.Ordinal) && key.ToString().Length > 2
				? "NUM " + key.ToString().Substring(2).ToUpperInvariant()
				: key.ToString().ToUpperInvariant()
		};
	}

	public static void EnsureLoaded()
	{
		if (_hasLoaded) return;
		LoadSettings();
	}

	private static float ReadFloat(ConfigFile cfg, string section, string key, float fallback)
	{
		Variant v = cfg.GetValue(section, key, fallback);
		float val = v.VariantType switch
		{
			Variant.Type.Float => (float)v.AsDouble(),
			Variant.Type.Int => (float)v.AsInt64(),
			_ => fallback
		};
		return float.IsFinite(val) ? val : fallback;
	}

	private static int ReadInt(ConfigFile cfg, string section, string key, int fallback)
	{
		Variant v = cfg.GetValue(section, key, fallback);
		return v.VariantType switch
		{
			Variant.Type.Int => (int)v.AsInt64(),
			Variant.Type.Float => Mathf.RoundToInt((float)v.AsDouble()),
			_ => fallback
		};
	}

	private static bool ReadBool(ConfigFile cfg, string section, string key, bool fallback)
	{
		Variant v = cfg.GetValue(section, key, fallback);
		return v.VariantType == Variant.Type.Bool ? v.AsBool() : fallback;
	}

	private static string ReadString(ConfigFile cfg, string section, string key, string fallback)
	{
		Variant v = cfg.GetValue(section, key, fallback);
		return v.VariantType == Variant.Type.String ? v.AsString() : fallback;
	}

	public static int ClampMaxFps(int fps)
	{
		if (fps <= 0) return 0;
		return Mathf.Clamp(fps, 30, 360);
	}

	public static void LoadSettings()
	{
		_hasLoaded = true;
		EnsureAudioBuses();

		var config = new ConfigFile();
		Error err = config.Load(ConfigPath);
		if (err != Error.Ok)
		{
			SaveSettings();
			ApplySettings();
			return;
		}

		Brightness = Mathf.Clamp(ReadFloat(config, "Display", "Brightness", 1.0f), 1.0f, 2.0f);
		MaxFps = ClampMaxFps(ReadInt(config, "Display", "MaxFps", 60));
		VSync = ReadBool(config, "Display", "VSync", true);
		Fullscreen = ReadBool(config, "Display", "Fullscreen", true);
		ScreenShake = Mathf.Clamp(ReadFloat(config, "Display", "ScreenShake", 1.0f), 0.0f, 2.0f);

		MasterVolume = Mathf.Clamp(ReadFloat(config, "Audio", "MasterVolume", 80f), 0f, 100f);
		MusicVolume = Mathf.Clamp(ReadFloat(config, "Audio", "MusicVolume", 70f), 0f, 100f);
		SFXVolume = Mathf.Clamp(ReadFloat(config, "Audio", "SFXVolume", 70f), 0f, 100f);
		string loadedName = ReadString(config, "Coop", "PlayerName", "Adventurer");
		CoopPlayerName = NetworkManager.SanitizePlayerName(loadedName, "Adventurer");

		var defaults = CreateDefaultKeyBinds();
		var actions = new List<string>(KeyBinds.Keys);
		var loadedBinds = new Dictionary<string, Key>(StringComparer.Ordinal);
		foreach (var action in actions)
		{
			if (config.HasSectionKey("Binds", action))
			{
				Key fallback = defaults.TryGetValue(action, out var defKey) ? defKey : Key.None;
				loadedBinds[action] = (Key)ReadInt(config, "Binds", action, (int)fallback);
			}
		}

		var resolvedBinds = GameLogic.ResolveLoadedKeyBinds(actions, defaults, loadedBinds, ReservedStaticKeys, Key.None);
		foreach (var pair in resolvedBinds)
		{
			KeyBinds[pair.Key] = pair.Value;
		}

		ApplySettings();
	}

	public static void SaveSettings()
	{
		EnsureAudioBuses();

		var config = new ConfigFile();
		config.SetValue("Display", "Brightness", Brightness);
		config.SetValue("Display", "MaxFps", ClampMaxFps(MaxFps));
		config.SetValue("Display", "VSync", VSync);
		config.SetValue("Display", "Fullscreen", Fullscreen);
		config.SetValue("Display", "ScreenShake", ScreenShake);

		config.SetValue("Audio", "MasterVolume", MasterVolume);
		config.SetValue("Audio", "MusicVolume", MusicVolume);
		config.SetValue("Audio", "SFXVolume", SFXVolume);
		config.SetValue("Coop", "PlayerName", NetworkManager.SanitizePlayerName(CoopPlayerName, "Adventurer"));

		foreach (var pair in KeyBinds)
		{
			config.SetValue("Binds", pair.Key, (int)pair.Value);
		}

		Error saveErr = config.Save(ConfigPath);
		if (saveErr != Error.Ok)
		{
			GD.PrintErr($"[SettingsManager] Failed to save settings to {ConfigPath}: {saveErr}");
		}
	}

	public static void ApplySettings()
	{
		EnsureAudioBuses();
		ApplyFontQualityFixes();

		Engine.MaxFps = ClampMaxFps(MaxFps);
		DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
		DisplayServer.WindowMode desiredMode = Fullscreen
			? DisplayServer.WindowMode.Fullscreen
			: DisplayServer.WindowMode.Windowed;
		if (DisplayServer.WindowGetMode() != desiredMode)
		{
			DisplayServer.WindowSetMode(desiredMode);
		}

		SetBusVolume("Master", MasterVolume);
		SetBusVolume("Music", MusicVolume);
		SetBusVolume("SFX", SFXVolume);
		// UI bus tracks SFX slider volume without dungeon reverb
		SetBusVolume("UI", SFXVolume);

		foreach (var pair in KeyBinds)
		{
			if (pair.Value == Key.None) continue;
			if (!InputMap.HasAction(pair.Key))
			{
				InputMap.AddAction(pair.Key);
			}

			InputMap.ActionEraseEvents(pair.Key);
			// Use PhysicalKeycode only so movement/abilities remain layout-independent (EN/RU/etc.).
			var keyEvent = new InputEventKey
			{
				PhysicalKeycode = pair.Value
			};
			InputMap.ActionAddEvent(pair.Key, keyEvent);
		}
	}

	private static void SetBusVolume(string busName, float volumePercent)
	{
		int busIdx = AudioServer.GetBusIndex(busName);
		if (busIdx == -1) return;

		float linear = Mathf.Clamp(volumePercent / 100f, 0f, 1f);
		AudioServer.SetBusVolumeDb(busIdx, linear <= 0.0001f ? -80.0f : Mathf.LinearToDb(linear));
		AudioServer.SetBusMute(busIdx, linear <= 0.0001f);
	}

	public static void ApplyFontQualityFixes()
	{
		if (_fontsConfigured) return;
		_fontsConfigured = true;

		Font[] fonts = new[]
		{
			GameResourceCache.GetSilverFont(),
			GameResourceCache.GetForwardFont()
		};

		foreach (var font in fonts)
		{
			FontFile ff = GameResourceCache.UnwrapFontFile(font);
			if (ff != null)
			{
				ff.Antialiasing = TextServer.FontAntialiasing.Gray;
				ff.Hinting = TextServer.Hinting.Light;
				ff.SubpixelPositioning = TextServer.SubpixelPositioning.Auto;
				ff.Oversampling = 4.0f;
			}
		}
	}

	private static void EnsureAudioBuses()
	{
		EnsureBus("Music");
		int sfxIdx = EnsureBus("SFX");
		EnsureBus("UI");

		if (sfxIdx != -1)
		{
			ConfigureReverb(sfxIdx);
		}
	}

	private static int EnsureBus(string busName)
	{
		int idx = AudioServer.GetBusIndex(busName);
		if (idx == -1)
		{
			AudioServer.AddBus();
			idx = AudioServer.GetBusCount() - 1;
			AudioServer.SetBusName(idx, busName);
			AudioServer.SetBusSend(idx, "Master");
		}
		return idx;
	}

	private static void ConfigureReverb(int sfxIdx)
	{
		AudioEffectReverb reverb = null;
		for (int i = 0; i < AudioServer.GetBusEffectCount(sfxIdx); i++)
		{
			if (AudioServer.GetBusEffect(sfxIdx, i) is AudioEffectReverb r)
			{
				reverb = r;
				break;
			}
		}

		if (reverb == null)
		{
			reverb = new AudioEffectReverb();
			AudioServer.AddBusEffect(sfxIdx, reverb);
		}

		reverb.RoomSize = ReverbRoomSize;
		reverb.Damping = ReverbDampness;
		reverb.Wet = ReverbWet;
		reverb.Dry = ReverbDry;
	}
}
