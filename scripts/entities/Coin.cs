using Godot;

public partial class Coin : PickupItem
{
	private static AudioStream _coinSound;

	protected override string LightName => "CoinGlow";
	protected override Color LightColor => new Color(1.0f, 0.85f, 0.25f, 1.0f);
	protected override Color GlowInnerColor => new Color(1.0f, 0.96f, 0.65f, 1.0f);
	protected override Color GlowMidColor => new Color(1.0f, 0.78f, 0.20f, 0.55f);
	protected override string VisualNodeName => "AnimatedSprite2D";

	protected override AudioStream GetPickupSound()
	{
		return _coinSound ??= GD.Load<AudioStream>("res://assets/sounds/coin_collecting.wav");
	}

	protected override void ApplyPickupEffect(Player player)
	{
		// В кооперативе начисление выполняется синхронно в OnCollectedBroadcast через единый RpcFinishPickup (без N*M RPC шторма)
		if (NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession)
		{
			return;
		}
		if (player != null)
		{
			player.CoinCount++;
		}
	}

	protected override void OnCollectedBroadcast(Player collector)
	{
		if (NetworkManager.Instance != null && NetworkManager.Instance.IsCoopSession)
		{
			var tree = GetTree();
			if (tree != null)
			{
				foreach (var p in NetworkManager.GetAllPlayers(tree))
				{
					p.CoinCount = Mathf.Max(0, p.CoinCount + 1);
				}
			}
		}
	}
}
