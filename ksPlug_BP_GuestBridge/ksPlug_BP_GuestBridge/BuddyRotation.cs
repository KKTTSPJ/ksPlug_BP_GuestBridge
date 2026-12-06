using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

/// <summary>
/// ノンストップ移行（1.3.0）。招待ペア（挿入・奉仕、2P・3P）の絶頂が最後まで終わった直後に、
/// 次の行為（挿入⇄奉仕・2P⇄3P・相手の入れ替え）を確率で決めて、棒立ちにならずに続ける。
/// 元の作者の拡張を、次の点で作り直したもの（docs/PLAN_1_3_0_20261204.md）:
///  - 終了の検出は反復子の状態番号ではなく「最後の yield」で行う（呼び出し側）。
///  - ksPlug の公式の入口（IE_StartGuestsRelation・IE_StartSoloAction・BreakAction・Mover.TestContact/TestObstacle）だけを使う。
///  - 移行しない・移行できないときは、呼び出し側が 1.2.0 の処理（体位のランダム変更など）にフォールバックする。
///  - 途中で失敗したら、元の 2P を開始し直して回復し、その H の移行を止める。
/// </summary>
internal static class BuddyRotation
{
	private sealed class Cand
	{
		public Vector3 pos;

		public float score;
	}

	internal static ConfigEntry<bool> Enable;

	internal static ConfigEntry<float> Keep3PRate;

	internal static ConfigEntry<float> SwapRate;

	internal static MonoBehaviour Host;

	/// <summary>男 → 3P を崩したときの、あぶれた（オナニー中の）女性。</summary>
	private static readonly Dictionary<ChaControl, ChaControl> reserve = new Dictionary<ChaControl, ChaControl>();

	/// <summary>男 → 移行中の期限（Time.time）。二重の実行を防ぐ。</summary>
	private static readonly Dictionary<ChaControl, float> busyUntil = new Dictionary<ChaControl, float>();

	/// <summary>失敗したら、その H の間は移行を止める（連鎖の防止）。設定を入れ直すか、H を出ると戻る。</summary>
	private static bool stopped;

	internal static void BindConfig(ConfigFile config)
	{
		Enable = config.Bind("Buddy Rotation", "バディのノンストップ自動移行を有効化", false, "フィニッシュ後に棒立ちせず、男女入れ替えや 3P⇄2P 移行を自動で行います（1.3.0。既定はオフ）。移行が成り立たないときは、従来どおりの動き（体位のランダム変更など）になります。");
		Keep3PRate = config.Bind("Buddy Rotation", "3P維持・復帰率(%)", 75f, new ConfigDescription("次の行為で 3P を選ぶ確率（残りは 2P ＋ 控えの子のオナニーへ移行し、次回また 3P へ復帰できます）", new AcceptableValueRange<float>(0f, 100f)));
		SwapRate = config.Bind("Buddy Rotation", "男女・ポジション入れ替え率(%)", 60f, new ConfigDescription("移行時に、女性の役割の入れ替え（3P の 2 人、または 2P と控えの子）を行う確率(%)", new AcceptableValueRange<float>(0f, 100f)));
		Enable.SettingChanged += delegate
		{
			if (Enable.Value)
			{
				stopped = false;
			}
		};
	}

	internal static void Reset()
	{
		reserve.Clear();
		busyUntil.Clear();
		stopped = false;
	}

	private static void Warn(string message)
	{
		if (KsPlugBPGuestBridge.LogSource != null)
		{
			KsPlugBPGuestBridge.LogSource.LogWarning("[BuddyRotation] " + message);
		}
	}

	private static void Info(string message)
	{
		if (KsPlugBPGuestBridge.LogSource != null)
		{
			KsPlugBPGuestBridge.LogSource.LogInfo("[BuddyRotation] " + message);
		}
	}

	private static string NameOf(ChaControl cha)
	{
		return (cha != null) ? cha.name : "?";
	}

	/// <summary>
	/// 絶頂の最後の yield で呼ぶ。移行を開始したら true（呼び出し側は反復子を終わらせ、元の末尾を走らせない）。
	/// false なら何も変えていない（呼び出し側が従来の処理を続ける）。kind は Piston / Service / Piston3P / Service3P。
	/// </summary>
	internal static bool TryStart(object action, string kind)
	{
		try
		{
			if (Enable == null || !Enable.Value || stopped || Host == null || !KsApi.RotationReady)
			{
				return false;
			}
			// 机・椅子・壁などの Bind 中は、移行（2P⇔3P・控えの子）をしない。3P の体位は Lay/Sit だけで、控えの子の配置も家具を前提にしていない（1.3.3）
			if (KsApi.BindFamilyName(action).Length != 0)
			{
				return false;
			}
			bool is3P = kind.EndsWith("3P", StringComparison.Ordinal);
			bool wasPiston = kind.StartsWith("Piston", StringComparison.Ordinal);
			object maleAi = KsApi.Ai(action);
			ChaControl male = KsApi.AiCha(maleAi);
			ChaControl f1 = KsApi.Cha(KsApi.Partner1(action));
			ChaControl f2 = (is3P ? KsApi.Cha(KsApi.Partner2(action)) : null);
			if (male == null || f1 == null || (is3P && f2 == null))
			{
				return false;
			}
			if (busyUntil.TryGetValue(male, out var until) && Time.time < until)
			{
				return false;
			}
			ChaControl spare = null;
			if (!is3P)
			{
				if (reserve.TryGetValue(male, out var r) && r != null && r != f1 && KsApi.AiOfCha(r) != null && IsFreeOrMasturbating(KsApi.AiOfCha(r)))
				{
					spare = r;
				}
				else
				{
					reserve.Remove(male);
				}
			}
			List<ChaControl> females = new List<ChaControl> { f1 };
			if (f2 != null)
			{
				females.Add(f2);
			}
			else if (spare != null)
			{
				females.Add(spare);
			}
			bool swap = females.Count >= 2 && UnityEngine.Random.Range(0f, 100f) < SwapRate.Value;
			if (swap)
			{
				ChaControl tmp = females[0];
				females[0] = females[1];
				females[1] = tmp;
			}
			bool want3P = females.Count >= 2 && UnityEngine.Random.Range(0f, 100f) < Keep3PRate.Value;
			float switchRate = (wasPiston ? KsPlugBPGuestBridge.PistonToServiceRate : KsPlugBPGuestBridge.ServiceToPistonRate);
			bool switchKind = UnityEngine.Random.Range(0f, 100f) < switchRate;
			bool nextPiston = (wasPiston ? (!switchKind) : switchKind);
			// 構成も順序も変わらない 2P は、従来の処理（挿入⇄奉仕の切り替えと体位のランダム変更）に任せる
			if (want3P == is3P && !swap && !(is3P && switchKind))
			{
				return false;
			}
			string nextKind = (want3P ? (nextPiston ? "Piston3P" : "Serv3P") : (nextPiston ? "Piston" : "Serv"));
			bool startByUser = KsApi.StartByUser(action);
			string recoverKind = (wasPiston ? "Piston" : "Serv");
			busyUntil[male] = Time.time + 12f;
			Host.StartCoroutine(Run(male, maleAi, females, want3P, nextKind, startByUser, recoverKind, f1));
			Info("移行を開始: " + kind + " → " + nextKind + "（" + NameOf(male) + "、相手 " + NameOf(females[0]) + (want3P ? (" と " + NameOf(females[1])) : ((females.Count >= 2) ? ("、控え " + NameOf(females[1])) : "")) + "）");
			return true;
		}
		catch (Exception ex)
		{
			Warn("判定で例外（移行せず従来の処理にします）: " + ex.Message);
			return false;
		}
	}

	/// <summary>控えの子が、何もしていないかオナニー中か（ほかの行動に使われていないか）。</summary>
	private static bool IsFreeOrMasturbating(object ai)
	{
		string kind = KsApi.ActionKind(ai);
		return kind.Length == 0 || kind == "Mast";
	}

	private static bool Safe(Func<bool> step, string what)
	{
		try
		{
			return step();
		}
		catch (Exception ex)
		{
			Warn(what + " で例外: " + ex.Message);
			return false;
		}
	}

	private static IEnumerator Run(ChaControl male, object maleAi, List<ChaControl> females, bool want3P, string nextKind, bool startByUser, string recoverKind, ChaControl originalPartner)
	{
		bool ok = true;
		ChaControl spareNext = ((!want3P && females.Count >= 2) ? females[1] : null);
		// 3P に入る女性が単独行動（オナニー）中なら、先に止める（IE_StartGuestsRelation は 相手2 の行動を片付けない）
		if (want3P)
		{
			Safe(delegate
			{
				KsApi.BreakAction(KsApi.AiOfCha(females[1]));
				return true;
			}, "控えの子の行動の停止");
			yield return null;
		}
		IEnumerator relation = null;
		ok = Safe(delegate
		{
			relation = KsApi.RelationRoutine(maleAi, KsApi.AiOfCha(females[0]), nextKind, startByUser, want3P ? KsApi.AiOfCha(females[1]) : null);
			return relation != null;
		}, "関係の開始の準備");
		if (ok)
		{
			yield return Host.StartCoroutine(relation);
			yield return new WaitForSeconds(0.3f);
			object newAction = KsApi.GAction(maleAi);
			if (newAction != null && KsApi.IsAlive(newAction))
			{
				yield return Host.StartCoroutine(RandomizePose(newAction));
			}
			if (spareNext != null)
			{
				bool placed = false;
				IEnumerator solo = null;
				ok = Safe(delegate
				{
					placed = PlaceSpare(spareNext, male, females);
					solo = KsApi.SoloRoutine(KsApi.AiOfCha(spareNext), "Mast", true, 0.1f);
					return solo != null;
				}, "控えの子の配置とオナニーの開始の準備");
				if (ok)
				{
					yield return Host.StartCoroutine(solo);
					yield return Host.StartCoroutine(RandomizeMast(KsApi.AiOfCha(spareNext)));
					reserve[male] = spareNext;
					Info("控えの子 " + NameOf(spareNext) + " をオナニーにしました（配置 " + (placed ? "あり" : "なし（元の位置のまま）") + "）");
					// 体位の切り替えのあとに 2P の組が動くことがあるので、少し待って近すぎないか確かめる（1.3.1）
					yield return new WaitForSeconds(1.2f);
					Safe(() => RecheckSpare(spareNext, male, females), "控えの子の位置の再確認");
				}
			}
			else
			{
				reserve.Remove(male);
			}
		}
		if (!ok)
		{
			// 回復: 元の 2P を開始し直し、この H の移行を止める
			stopped = true;
			reserve.Remove(male);
			IEnumerator recover = null;
			Safe(delegate
			{
				recover = KsApi.RelationRoutine(maleAi, KsApi.AiOfCha(originalPartner), recoverKind, startByUser, null);
				return recover != null;
			}, "回復の準備");
			if (recover != null)
			{
				yield return Host.StartCoroutine(recover);
			}
			Warn("移行に失敗したため、元の 2P に戻し、この H の間は移行を止めます。");
		}
		busyUntil[male] = Time.time + 1f;
	}

	/// <summary>オナニーを始めた控えの子の体位を、立ち・しゃがみ（ディルドを含む）の全体からランダムにする（1.3.2）。
	/// ksPlug は開始時に、今の姿勢（立ち or しゃがみ）の一覧からしか選ばないので、立ちのときは立ちの 2 種類に偏る。</summary>
	private static IEnumerator RandomizeMast(object ai)
	{
		yield return new WaitForSeconds(0.3f);
		object action = KsApi.GAction(ai);
		if (action == null || !KsApi.IsAlive(action) || KsApi.ActionKind(ai) != "Mast")
		{
			yield break;
		}
		int steps = UnityEngine.Random.Range(0, 7);
		for (int i = 0; i < steps; i++)
		{
			if (!KsApi.IsAlive(action))
			{
				yield break;
			}
			KsApi.SetChangePosDelay(action, 0f);
			KsApi.NextPosition(action, false, false);
		}
		Info("控えの子のオナニーの体位を " + steps + " 段進めました");
	}

	/// <summary>新しい行動の体位を、見える変化 1 回までで決める（1.3.3）。
	/// 新しい行動の IE_Init がすでに体位を乱数で選んでいる。以前は NextPosition を 0.4 秒おきに最大 4 回呼んでいたため、体位が何度も切り替わって見えた。
	/// 初期化が終わるのを待ち、候補（GetAvailableAnimInfos）から今の体位以外を 1 つ選んで、直接 1 回だけ切り替える。</summary>
	private static IEnumerator RandomizePose(object action)
	{
		float until = Time.time + 3f;
		while (KsApi.IsAlive(action) && !KsApi.IsInit(action) && Time.time < until)
		{
			yield return null;
		}
		if (!KsApi.IsAlive(action) || UnityEngine.Random.value > 0.7f)
		{
			yield break;
		}
		System.Collections.IList list = KsPlugBPGuestBridge.BuildRandomPosePool(action, KsApi.AvailableAnimInfos(action));
		object cur = KsApi.Anim(action);
		List<object> cands = new List<object>();
		if (list != null)
		{
			for (int i = 0; i < list.Count; i++)
			{
				object o = list[i];
				if (o != null && o != cur && !cands.Contains(o))
				{
					cands.Add(o);
				}
			}
		}
		if (cands.Count == 0)
		{
			yield break;
		}
		object pick = cands[UnityEngine.Random.Range(0, cands.Count)];
		KsApi.SetChangePosDelay(action, 0f);
		if (!KsApi.ChangeAnimation(action, pick))
		{
			yield break;
		}
		Info("移行後の体位を 1 回だけ選び直しました（候補 " + cands.Count + "）");
	}

	/// <summary>控えの子が、他の誰かに 0.75m より近づいていれば、置き直す（1.3.1）。</summary>
	private static bool RecheckSpare(ChaControl spare, ChaControl male, List<ChaControl> females)
	{
		if (spare == null || male == null || !IsFreeOrMasturbating(KsApi.AiOfCha(spare)))
		{
			return true;
		}
		List<ChaControl> occupants = KsPlugBPGuestBridge.Occupants();
		Vector3 sp = spare.transform.position;
		float min = 999f;
		for (int i = 0; i < occupants.Count; i++)
		{
			ChaControl o = occupants[i];
			if (o != null && o != spare)
			{
				Vector3 p = o.transform.position;
				float d = Vector2.Distance(new Vector2(sp.x, sp.z), new Vector2(p.x, p.z));
				if (d < min)
				{
					min = d;
				}
			}
		}
		if (min >= 0.75f)
		{
			return true;
		}
		bool moved = PlaceSpare(spare, male, females);
		Info("控えの子 " + NameOf(spare) + " が近すぎた（" + min.ToString("F2") + "m）ため置き直しました（" + (moved ? "成功" : "置ける所なし") + "）");
		return true;
	}

	/// <summary>控えの子を、男の周囲の空いた所に置く。主役の男女・他の招待キャラから遠い点を優先し、ksPlug の接地と障害物の確認を通った最初の点に置く。</summary>
	private static bool PlaceSpare(ChaControl spare, ChaControl male, List<ChaControl> females)
	{
		object spareAi = KsApi.AiOfCha(spare);
		if (spareAi == null || male == null)
		{
			return false;
		}
		List<ChaControl> occupants = KsPlugBPGuestBridge.Occupants();
		Vector3 center = male.transform.position;
		List<Cand> cands = new List<Cand>();
		float[] radii = new float[2] { 0.95f, 1.3f };
		for (int r = 0; r < radii.Length; r++)
		{
			for (int i = 0; i < 8; i++)
			{
				Vector3 dir = Quaternion.Euler(0f, (float)i * 45f, 0f) * male.transform.right;
				dir.y = 0f;
				Vector3 pos = center + dir.normalized * radii[r];
				float min = 999f;
				for (int j = 0; j < occupants.Count; j++)
				{
					ChaControl o = occupants[j];
					if (o != null && o != spare)
					{
						Vector3 p = o.transform.position;
						float d = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(p.x, p.z));
						if (d < min)
						{
							min = d;
						}
					}
				}
				cands.Add(new Cand { pos = pos, score = min });
			}
		}
		cands.Sort((Cand x, Cand y) => y.score.CompareTo(x.score));
		int tries = Mathf.Min(cands.Count, 8);
		for (int k = 0; k < tries; k++)
		{
			Vector3 face = center - cands[k].pos;
			face.y = 0f;
			Quaternion rot = ((face.sqrMagnitude > 0.001f) ? Quaternion.LookRotation(face.normalized, Vector3.up) : spare.transform.rotation);
			if (KsApi.TryPlace(spareAi, spare, cands[k].pos, rot))
			{
				return true;
			}
		}
		return false;
	}
}
