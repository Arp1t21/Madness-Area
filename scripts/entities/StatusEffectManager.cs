using Godot;
using System.Collections.Generic;

public enum StatusEffectType { Stun, Slow, Root, Disarm, Burn, Bleed, Poison }

public partial class StatusEffectManager : Node
{
	private struct EffectInstance
	{
		public float Time;
		public float Strength;
	}

	// Храним независимые инстансы эффектов, чтобы слабый эффект не продлевал сильный бесконечно
	private readonly Dictionary<StatusEffectType, List<EffectInstance>> _activeEffects =
		new Dictionary<StatusEffectType, List<EffectInstance>>();

	private readonly List<StatusEffectType> _keysBuffer = new List<StatusEffectType>();
	private readonly List<StatusEffectType> _toRemoveBuffer = new List<StatusEffectType>();

	public void ApplyEffect(StatusEffectType type, float duration, float strength = 1.0f)
	{
		if (duration <= 0.0f || !float.IsFinite(duration) || !float.IsFinite(strength)) return;

		if (!_activeEffects.TryGetValue(type, out var list))
		{
			list = new List<EffectInstance>(2);
			_activeEffects[type] = list;
		}

		float strengthTolerance = Mathf.Max(0.05f, Mathf.Abs(strength) * 0.05f);
		for (int i = 0; i < list.Count; i++)
		{
			// Полностью доминирующий активный эффект (сильнее и дольше) уже покрывает новый
			if (list[i].Strength >= strength && list[i].Time >= duration)
			{
				return;
			}
			if (Mathf.Abs(list[i].Strength - strength) <= strengthTolerance)
			{
				var inst = list[i];
				inst.Strength = Mathf.Max(inst.Strength, strength);
				inst.Time = Mathf.Max(inst.Time, duration);
				list[i] = inst;
				return;
			}
		}

		// Убираем инстансы, полностью поглощённые новым (слабее или равны по силе и короче по времени)
		for (int i = list.Count - 1; i >= 0; i--)
		{
			if (list[i].Strength <= strength && list[i].Time <= duration)
			{
				list.RemoveAt(i);
			}
		}

		list.Add(new EffectInstance { Time = duration, Strength = strength });
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_activeEffects.Count == 0) return;

		float dt = (float)delta;
		_toRemoveBuffer.Clear();
		_keysBuffer.Clear();
		_keysBuffer.AddRange(_activeEffects.Keys);

		foreach (var type in _keysBuffer)
		{
			var list = _activeEffects[type];
			for (int i = list.Count - 1; i >= 0; i--)
			{
				var inst = list[i];
				inst.Time -= dt;
				if (inst.Time <= 0.0f)
				{
					list.RemoveAt(i);
				}
				else
				{
					list[i] = inst;
				}
			}

			if (list.Count == 0)
			{
				_toRemoveBuffer.Add(type);
			}
		}

		foreach (var type in _toRemoveBuffer)
		{
			_activeEffects.Remove(type);
		}
	}

	public bool HasEffect(StatusEffectType type) =>
		_activeEffects.TryGetValue(type, out var list) && list.Count > 0;

	public float GetEffectValue(StatusEffectType type)
	{
		if (!_activeEffects.TryGetValue(type, out var list) || list.Count == 0) return 0f;
		float maxTime = 0f;
		for (int i = 0; i < list.Count; i++)
		{
			if (list[i].Time > maxTime) maxTime = list[i].Time;
		}
		return maxTime;
	}

	public float GetEffectStrength(StatusEffectType type)
	{
		if (!_activeEffects.TryGetValue(type, out var list) || list.Count == 0) return 0f;
		float maxStrength = 0f;
		for (int i = 0; i < list.Count; i++)
		{
			if (list[i].Strength > maxStrength) maxStrength = list[i].Strength;
		}
		return maxStrength;
	}

	public void ClearEffects()
	{
		_activeEffects.Clear();
	}
}
