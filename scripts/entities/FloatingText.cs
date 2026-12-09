using Godot;
using System;
using System.Collections.Generic;

[GlobalClass]
public partial class FloatingText : Node2D
{
	private const int MaxPoolSize = 48;
	private static readonly Stack<FloatingText> Pool = new Stack<FloatingText>(MaxPoolSize);

	private Label _label;
	private float _duration = 0.8f;
	private float _elapsed = 0.0f;
	private float _initialPopScale = 1.18f;
	private Vector2 _startPos;
	private bool _isPooled = false;

	public static void ClearPool()
	{
		while (Pool.Count > 0)
		{
			var item = Pool.Pop();
			if (GodotObject.IsInstanceValid(item))
			{
				item.Free();
			}
		}
	}

	public static FloatingText Spawn(Node host, Vector2 globalPos, string text, Color color)
	{
		if (host == null || !GodotObject.IsInstanceValid(host) || !host.IsInsideTree()) return null;

		FloatingText instance = null;
		while (Pool.Count > 0)
		{
			var candidate = Pool.Pop();
			if (GodotObject.IsInstanceValid(candidate) && candidate.GetParent() == null)
			{
				instance = candidate;
				instance._isPooled = false;
				break;
			}
		}

		instance ??= new FloatingText();
		host.AddChild(instance);
		instance.GlobalPosition = globalPos;
		instance.Init(text, color);
		return instance;
	}

	private void EnsureLabel()
	{
		if (_label != null && GodotObject.IsInstanceValid(_label)) return;
		_label = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		var font = GameResourceCache.GetForwardFont();
		if (font != null)
		{
			_label.AddThemeFontOverride("font", font);
		}
		_label.AddThemeFontSizeOverride("font_size", 7);
		DungeonVisuals.ApplyPixelOutline(_label, 1, new Color(0.03f, 0.02f, 0.04f, 0.98f), 1, 1);
		AddChild(_label);
	}

	public void Init(string text, Color color)
	{
		Material = GameResourceCache.GetUnshadedMaterial();
		ZIndex = 20;
		Visible = true;
		Modulate = Colors.White;
		_elapsed = 0.0f;
		_startPos = Position;

		bool isEmphasized = !string.IsNullOrEmpty(text) && (text.Contains("CRIT", StringComparison.Ordinal) || text.Contains('!'));
		_initialPopScale = isEmphasized ? 1.36f : 1.18f;
		Scale = Vector2.One * _initialPopScale;

		EnsureLabel();
		_label.Text = text ?? "";
		_label.AddThemeColorOverride("font_color", color);
		_label.ResetSize();
		Vector2 labelSize = _label.GetMinimumSize();
		_label.Size = labelSize;
		_label.Position = -labelSize * 0.5f;

		SetProcess(true);
	}

	public override void _Process(double delta)
	{
		_elapsed += (float)delta;
		if (_elapsed >= _duration)
		{
			ReturnToPool();
			return;
		}

		float t = Mathf.Clamp(_elapsed / _duration, 0.0f, 1.0f);
		float riseEase = 1.0f - (1.0f - t) * (1.0f - t);
		Position = _startPos + new Vector2(0.0f, -8.0f * riseEase);

		if (_elapsed < 0.14f)
		{
			float pt = _elapsed / 0.14f;
			float s = Mathf.Lerp(_initialPopScale, 1.0f, 1.0f - (1.0f - pt) * (1.0f - pt));
			Scale = new Vector2(s, s);
		}
		else
		{
			Scale = Vector2.One;
		}

		float fadeStart = _duration * 0.28f;
		if (_elapsed > fadeStart)
		{
			float fadeT = Mathf.Clamp((_elapsed - fadeStart) / (_duration - fadeStart), 0.0f, 1.0f);
			Modulate = new Color(1.0f, 1.0f, 1.0f, 1.0f - fadeT);
		}
	}

	private void ReturnToPool()
	{
		SetProcess(false);
		Visible = false;
		if (_isPooled) return;

		Node parent = GetParent();
		if (parent != null && GodotObject.IsInstanceValid(parent))
		{
			parent.RemoveChild(this);
		}

		if (Pool.Count < MaxPoolSize)
		{
			_isPooled = true;
			Pool.Push(this);
		}
		else
		{
			QueueFree();
		}
	}
}
