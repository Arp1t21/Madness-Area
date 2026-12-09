using Godot;
using System;
using System.Collections.Generic;

public partial class MusicManager : Node
{
	public const string AmbientTrackPath = "res://assets/sounds/doom_10. Ties That Bind.mp3";
	public const string CombatTrackPath = "res://assets/sounds/doom_22. Damnation.mp3";

	private static MusicManager _instance;
	public static MusicManager Instance => (_instance != null && GodotObject.IsInstanceValid(_instance)) ? _instance : null;

	private AudioStreamPlayer _audioPlayer;
	private string _currentTrackPath = "";
	private readonly Dictionary<string, AudioStream> _cachedStreams = new Dictionary<string, AudioStream>(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> _pendingThreadedLoads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public override void _Ready()
	{
		if (_instance != null && _instance != this && GodotObject.IsInstanceValid(_instance))
		{
			QueueFree();
			return;
		}
		_instance = this;
		ProcessMode = ProcessModeEnum.Always; // Keep playing when game is paused

		_audioPlayer = new AudioStreamPlayer
		{
			Bus = AudioServer.GetBusIndex("Music") >= 0 ? "Music" : "Master"
		};
		_audioPlayer.Finished += OnTrackFinished;
		AddChild(_audioPlayer);

		PreloadTrackAsync(CombatTrackPath);
		PlayMusic(AmbientTrackPath);
	}

	public override void _ExitTree()
	{
		if (_audioPlayer != null && GodotObject.IsInstanceValid(_audioPlayer))
		{
			_audioPlayer.Finished -= OnTrackFinished;
		}
		if (_instance == this)
		{
			_instance = null;
		}
		base._ExitTree();
	}

	public override void _Process(double delta)
	{
		if (_pendingThreadedLoads.Count == 0)
		{
			SetProcess(false);
			return;
		}

		List<string> completed = null;
		foreach (string path in _pendingThreadedLoads)
		{
			var status = ResourceLoader.LoadThreadedGetStatus(path);
			if (status == ResourceLoader.ThreadLoadStatus.Loaded)
			{
				if (ResourceLoader.LoadThreadedGet(path) is AudioStream stream)
				{
					EnsureLoopEnabled(stream);
					_cachedStreams[path] = stream;
				}
				completed ??= new List<string>();
				completed.Add(path);
			}
			else if (status != ResourceLoader.ThreadLoadStatus.InProgress)
			{
				completed ??= new List<string>();
				completed.Add(path);
			}
		}

		if (completed != null)
		{
			foreach (string p in completed)
			{
				_pendingThreadedLoads.Remove(p);
			}
		}
	}

	private void PreloadTrackAsync(string path)
	{
		if (string.IsNullOrEmpty(path) || _cachedStreams.ContainsKey(path) || _pendingThreadedLoads.Contains(path))
		{
			return;
		}
		if (!ResourceLoader.Exists(path))
		{
			return;
		}
		if (ResourceLoader.LoadThreadedRequest(path) == Error.Ok)
		{
			_pendingThreadedLoads.Add(path);
			SetProcess(true);
		}
	}

	private static void EnsureLoopEnabled(AudioStream stream)
	{
		if (stream is AudioStreamMP3 mp3)
		{
			mp3.Loop = true;
		}
		else if (stream is AudioStreamWav wav && wav.LoopMode == AudioStreamWav.LoopModeEnum.Disabled)
		{
			wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		}
		else if (stream is AudioStreamOggVorbis ogg)
		{
			ogg.Loop = true;
		}
	}

	private AudioStream ResolveStream(string path)
	{
		if (_cachedStreams.TryGetValue(path, out var cached) && cached != null && GodotObject.IsInstanceValid(cached))
		{
			return cached;
		}

		AudioStream loaded = null;
		if (_pendingThreadedLoads.Contains(path))
		{
			var status = ResourceLoader.LoadThreadedGetStatus(path);
			if (status == ResourceLoader.ThreadLoadStatus.Loaded || status == ResourceLoader.ThreadLoadStatus.InProgress)
			{
				loaded = ResourceLoader.LoadThreadedGet(path) as AudioStream;
			}
			_pendingThreadedLoads.Remove(path);
		}

		loaded ??= ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
		if (loaded != null)
		{
			EnsureLoopEnabled(loaded);
			_cachedStreams[path] = loaded;
		}
		return loaded;
	}

	private void OnTrackFinished()
	{
		if (!string.IsNullOrEmpty(_currentTrackPath) && _audioPlayer != null && GodotObject.IsInstanceValid(_audioPlayer) && _audioPlayer.Stream != null)
		{
			_audioPlayer.Play();
		}
	}

	public void PlayMusic(string path)
	{
		if (_audioPlayer == null || !GodotObject.IsInstanceValid(_audioPlayer)) return;

		if (string.IsNullOrEmpty(path))
		{
			StopMusic();
			return;
		}

		if (_currentTrackPath == path)
		{
			if (!_audioPlayer.Playing && _audioPlayer.Stream != null)
			{
				_audioPlayer.Play();
			}
			return;
		}

		_currentTrackPath = path;
		var stream = ResolveStream(path);
		if (stream != null)
		{
			_audioPlayer.Stream = stream;
			_audioPlayer.Play();
		}
		else
		{
			GD.PrintErr($"Failed to load music track: {path}");
		}
	}

	public void StopMusic()
	{
		_currentTrackPath = "";
		if (_audioPlayer != null && GodotObject.IsInstanceValid(_audioPlayer))
		{
			_audioPlayer.Stop();
		}
	}
}
