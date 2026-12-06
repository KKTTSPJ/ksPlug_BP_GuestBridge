using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

/// <summary>
/// 招待キャラの睾丸の揺れもの（DynamicBone）を止める（1.3.0、既定オフ）。
/// 元の作者の拡張（FreezeAllMaleBalls）を、設定化・招待キャラのみ・H の終了／設定オフで元に戻す形に作り直したもの。
/// シーン全体の検索はしない（登録済みの男性の子オブジェクトだけを調べる）。
/// </summary>
internal static class BallBones
{
	internal static ConfigEntry<bool> Enable;

	private static readonly List<MonoBehaviour> disabled = new List<MonoBehaviour>();

	internal static void BindConfig(ConfigFile config)
	{
		Enable = config.Bind("Physics", "招待キャラの睾丸の揺れものを止める", false, "招待した男性の睾丸の揺れもの（DynamicBone。名前に tama・dan_s・ball を含むもの）を止めます（1.3.0。既定はオフ）。主役の男性は変わりません。オフに戻す・H を出ると元に戻ります。");
		Enable.SettingChanged += delegate
		{
			if (Enable.Value)
			{
				Apply(KsPlugBPGuestBridge.GuestMales());
			}
			else
			{
				Restore();
			}
		};
	}

	private static bool IsBallName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string text = name.ToLowerInvariant();
		return text.Contains("tama") || text.Contains("dan_s") || text.Contains("ball");
	}

	private static bool IsBall(Transform root, GameObject go)
	{
		return (root != null && IsBallName(root.name)) || (go != null && IsBallName(go.name));
	}

	/// <summary>招待キャラの男性の睾丸の揺れものを止める。止めたものは記録して、Restore で戻す。</summary>
	internal static void Apply(List<ChaControl> guestMales)
	{
		if (Enable == null || !Enable.Value || guestMales == null)
		{
			return;
		}
		for (int i = 0; i < guestMales.Count; i++)
		{
			ChaControl cha = guestMales[i];
			if (cha == null)
			{
				continue;
			}
			try
			{
				DynamicBone[] bones = cha.GetComponentsInChildren<DynamicBone>(true);
				for (int j = 0; j < bones.Length; j++)
				{
					DynamicBone b = bones[j];
					if (b != null && b.enabled && IsBall(b.m_Root, b.gameObject))
					{
						b.enabled = false;
						disabled.Add(b);
					}
				}
				DynamicBone_Ver01[] bones1 = cha.GetComponentsInChildren<DynamicBone_Ver01>(true);
				for (int k = 0; k < bones1.Length; k++)
				{
					DynamicBone_Ver01 b2 = bones1[k];
					if (b2 != null && b2.enabled && IsBall(b2.m_Root, b2.gameObject))
					{
						b2.enabled = false;
						disabled.Add(b2);
					}
				}
			}
			catch (Exception ex)
			{
				if (KsPlugBPGuestBridge.LogSource != null)
				{
					KsPlugBPGuestBridge.LogSource.LogWarning("[BallBones] 適用で例外: " + ex.Message);
				}
			}
		}
	}

	/// <summary>止めたものを（まだ生きていれば）有効に戻す。</summary>
	internal static void Restore()
	{
		for (int i = 0; i < disabled.Count; i++)
		{
			if (disabled[i] != null)
			{
				disabled[i].enabled = true;
			}
		}
		disabled.Clear();
	}
}
