using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

/// <summary>
/// ksPlug / ksPlugVR へのアクセスを一か所にまとめた反射層。
/// ksPlug 本体は直接参照しない（型は実行時に名前で探す）。デスクトップ版は名前空間 ksPlug、VR 版は ksPlugVR。
/// 型・メンバーが見つからないときは Ready=false か、各アクセサが既定値（null/false/0）を返す。例外は投げない。
/// </summary>
internal static class KsApi
{
	/// <summary>フィールドまたはプロパティを名前で探して読み書きする（基底クラスも辿る）。</summary>
	internal sealed class Mem
	{
		private FieldInfo f;

		private PropertyInfo p;

		public bool Exists
		{
			get
			{
				if (f == null)
				{
					return p != null;
				}
				return true;
			}
		}

		public Mem(Type t, string name)
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
			for (Type type = t; type != null && f == null && p == null; type = type.BaseType)
			{
				f = type.GetField(name, flags);
				if (f == null)
				{
					p = type.GetProperty(name, flags);
				}
			}
		}

		public object Get(object o)
		{
			try
			{
				if (f != null)
				{
					return f.GetValue(o);
				}
				if (p != null)
				{
					return p.GetValue(o, null);
				}
			}
			catch (Exception)
			{
			}
			return null;
		}

		public void Set(object o, object v)
		{
			try
			{
				if (f != null)
				{
					f.SetValue(o, v);
				}
				else if (p != null)
				{
					p.SetValue(o, v, null);
				}
			}
			catch (Exception)
			{
			}
		}

		public bool GetBool(object o)
		{
			object obj = Get(o);
			if (obj is bool)
			{
				return (bool)obj;
			}
			return false;
		}

		public float GetFloat(object o)
		{
			object obj = Get(o);
			if (obj is float)
			{
				return (float)obj;
			}
			return 0f;
		}

		public int GetInt(object o)
		{
			object obj = Get(o);
			if (obj is int)
			{
				return (int)obj;
			}
			return 0;
		}
	}

	/// <summary>見つかった名前空間（"ksPlug" か "ksPlugVR"）。未検出なら null。</summary>
	public static string Ns;

	public static bool Ready;

	public static Type tGuestAction;

	public static Type tAIGuest;

	public static Type tGenitalBoy;

	public static Type tChaTools;

	public static Type tCore;

	private static Type tGaKind;

	private static Mem gaAi;

	private static Mem gaPartner1;

	private static Mem gaLeader;

	private static Mem gaIsLeader;

	private static Mem gaExcitation;

	private static Mem gaInFinish;

	private static Mem gaInDetach;

	private static Mem gaWaitSwap;

	private static Mem gaIsInit;

	private static Mem gaLoops;

	private static Mem gaStartByUser;

	private static Mem gaInfoMain;

	private static Mem infoDistance;

	private static Mem infoInMotion;

	private static Mem infoGauge;

	private static Mem aiCha;

	private static Mem gbCha;

	private static Mem coreDealer;

	private static Mem dealerHCtrl;

	private static Mem hctrlMainBoy;

	private static Mem coreCha;

	private static MethodInfo mDetach;

	private static MethodInfo mStartRelation;

	private static Func<ChaControl, string, Transform> findInCha;

	/// <summary>VR プロセスか。VR では ksPlugVR を先に探す。</summary>
	private static bool IsVrProcess
	{
		get
		{
			try
			{
				return Paths.ProcessName != null && Paths.ProcessName.IndexOf("VR", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	public static Type Find(string relativeName)
	{
		if (Ns == null)
		{
			return null;
		}
		return AccessTools.TypeByName(Ns + "." + relativeName);
	}

	/// <summary>ksPlug / ksPlugVR の型を探す。見つかれば true。何度呼んでもよい。</summary>
	public static bool Init()
	{
		if (Ready)
		{
			return true;
		}
		string[] array = (IsVrProcess ? new string[2] { "ksPlugVR", "ksPlug" } : new string[2] { "ksPlug", "ksPlugVR" });
		for (int i = 0; i < array.Length; i++)
		{
			Type type = AccessTools.TypeByName(array[i] + ".HSession.GuestAction");
			if (type != null)
			{
				Ns = array[i];
				tGuestAction = type;
				break;
			}
		}
		if (tGuestAction == null)
		{
			return false;
		}
		tAIGuest = Find("Character.AIGuest");
		tGenitalBoy = Find("Character.GenitalBoy");
		tChaTools = Find("Character.ChaTools");
		tCore = Find("Core");
		tGaKind = tGuestAction.GetNestedType("Type", BindingFlags.Public | BindingFlags.NonPublic);
		gaAi = new Mem(tGuestAction, "Ai");
		gaPartner1 = new Mem(tGuestAction, "Partner1");
		gaLeader = new Mem(tGuestAction, "Leader");
		gaIsLeader = new Mem(tGuestAction, "IsLeader");
		gaExcitation = new Mem(tGuestAction, "excitation");
		gaInFinish = new Mem(tGuestAction, "inFinish");
		gaInDetach = new Mem(tGuestAction, "inDetach");
		gaWaitSwap = new Mem(tGuestAction, "waitSwap");
		gaIsInit = new Mem(tGuestAction, "isInit");
		gaLoops = new Mem(tGuestAction, "loops");
		gaStartByUser = new Mem(tGuestAction, "startByUser");
		gaInfoMain = new Mem(tGuestAction, "InfoMain");
		Type nestedType = tGuestAction.GetNestedType("InfoFromMain", BindingFlags.Public | BindingFlags.NonPublic);
		infoDistance = new Mem(nestedType, "distance");
		infoInMotion = new Mem(nestedType, "inMotion");
		infoGauge = new Mem(nestedType, "highestGaugeVal");
		aiCha = new Mem(tAIGuest, "Cha");
		gbCha = new Mem(tGenitalBoy, "Cha");
		coreDealer = new Mem(tCore, "dealer");
		mDetach = ((tGuestAction != null) ? AccessTools.Method(tGuestAction, "DetachPartners") : null);
		mStartRelation = ((tAIGuest != null) ? AccessTools.Method(tAIGuest, "IE_StartGuestsRelation") : null);
		MethodInfo methodInfo = ((tChaTools != null) ? AccessTools.Method(tChaTools, "FindInCha") : null);
		if (methodInfo != null)
		{
			try
			{
				findInCha = (Func<ChaControl, string, Transform>)Delegate.CreateDelegate(typeof(Func<ChaControl, string, Transform>), methodInfo);
			}
			catch (Exception)
			{
				findInCha = null;
			}
		}
		Ready = gaAi.Exists && gaExcitation.Exists && aiCha.Exists && findInCha != null;
		return Ready;
	}

	/// <summary>各機能の解決状況（起動ログ用）。</summary>
	public static string Describe()
	{
		return "Ns=" + Ns + " GuestAction=" + (tGuestAction != null) + " AIGuest=" + (tAIGuest != null) + " GenitalBoy=" + (tGenitalBoy != null) + " ChaTools=" + (tChaTools != null) + " Core=" + (tCore != null)
			+ " | Ai=" + (gaAi != null && gaAi.Exists) + " Partner1=" + (gaPartner1 != null && gaPartner1.Exists) + " excitation=" + (gaExcitation != null && gaExcitation.Exists) + " InfoMain=" + (gaInfoMain != null && gaInfoMain.Exists)
			+ " DetachPartners=" + (mDetach != null) + " IE_StartGuestsRelation=" + (mStartRelation != null) + " FindInCha=" + (findInCha != null) + " dealer=" + (coreDealer != null && coreDealer.Exists);
	}

	public static bool IsGuestAction(object o)
	{
		if (o != null && tGuestAction != null)
		{
			return tGuestAction.IsInstanceOfType(o);
		}
		return false;
	}

	/// <summary>Unity の破棄済みオブジェクトも含めて「生きている」か。</summary>
	public static bool IsAlive(object o)
	{
		UnityEngine.Object obj = o as UnityEngine.Object;
		if (o == null)
		{
			return false;
		}
		if (obj != null)
		{
			return true;
		}
		return !(o is UnityEngine.Object);
	}

	public static object Ai(object ga)
	{
		if (gaAi == null)
		{
			return null;
		}
		return gaAi.Get(ga);
	}

	public static ChaControl AiCha(object ai)
	{
		if (ai == null || aiCha == null)
		{
			return null;
		}
		return aiCha.Get(ai) as ChaControl;
	}

	/// <summary>GuestAction の持ち主（Ai.Cha）。</summary>
	public static ChaControl Cha(object ga)
	{
		return AiCha(Ai(ga));
	}

	public static object Partner1(object ga)
	{
		if (gaPartner1 == null)
		{
			return null;
		}
		return gaPartner1.Get(ga);
	}

	/// <summary>相手側（Partner1）の Ai.Cha。</summary>
	public static ChaControl PartnerCha(object ga)
	{
		return Cha(Partner1(ga));
	}

	public static object Leader(object ga)
	{
		if (gaLeader == null)
		{
			return null;
		}
		return gaLeader.Get(ga);
	}

	public static bool IsLeader(object ga)
	{
		return gaIsLeader != null && gaIsLeader.GetBool(ga);
	}

	public static object Anim(object ga)
	{
		if (ga == null)
		{
			return null;
		}
		Traverse traverse = Traverse.Create(ga);
		return traverse.Property("Anim").GetValue() ?? traverse.Field("anim").GetValue();
	}

	public static float Excitation(object ga)
	{
		if (gaExcitation == null)
		{
			return 0f;
		}
		return gaExcitation.GetFloat(ga);
	}

	public static void SetExcitation(object ga, float v)
	{
		if (gaExcitation != null)
		{
			gaExcitation.Set(ga, v);
		}
	}

	public static bool InFinish(object ga)
	{
		return gaInFinish != null && gaInFinish.GetBool(ga);
	}

	public static bool InDetach(object ga)
	{
		return gaInDetach != null && gaInDetach.GetBool(ga);
	}

	public static bool WaitSwap(object ga)
	{
		return gaWaitSwap != null && gaWaitSwap.GetBool(ga);
	}

	public static bool IsInit(object ga)
	{
		return gaIsInit != null && gaIsInit.GetBool(ga);
	}

	public static int Loops(object ga)
	{
		if (gaLoops == null)
		{
			return -1;
		}
		return gaLoops.GetInt(ga);
	}

	public static void SetLoops(object ga, int v)
	{
		if (gaLoops != null)
		{
			gaLoops.Set(ga, v);
		}
	}

	public static bool StartByUser(object ga)
	{
		return gaStartByUser != null && gaStartByUser.GetBool(ga);
	}

	/// <summary>主役側の情報（距離・動作中・最大ゲージ）。取れなければ false。</summary>
	public static bool TryGetMainInfo(object ga, out float distance, out bool inMotion, out float gauge)
	{
		distance = 0f;
		inMotion = false;
		gauge = 0f;
		object obj = ((gaInfoMain != null) ? gaInfoMain.Get(ga) : null);
		if (obj == null || infoDistance == null || !infoDistance.Exists)
		{
			return false;
		}
		distance = infoDistance.GetFloat(obj);
		inMotion = infoInMotion.GetBool(obj);
		gauge = infoGauge.GetFloat(obj);
		return true;
	}

	public static void DetachPartners(object ga)
	{
		if (mDetach == null)
		{
			return;
		}
		try
		{
			mDetach.Invoke(ga, new object[1] { Type.Missing });
		}
		catch (Exception)
		{
		}
	}

	/// <summary>ペア関係を開始し直す（kind は "Serv" か "Piston"）。成功すれば true。</summary>
	public static bool StartRelation(object ga, string kind)
	{
		object obj = Ai(ga);
		object obj2 = Ai(Partner1(ga));
		MonoBehaviour monoBehaviour = obj as MonoBehaviour;
		if (mStartRelation == null || tGaKind == null || monoBehaviour == null || obj2 == null)
		{
			return false;
		}
		try
		{
			object obj3 = Enum.Parse(tGaKind, kind);
			IEnumerator enumerator = mStartRelation.Invoke(null, new object[6]
			{
				obj,
				obj2,
				obj3,
				StartByUser(ga),
				Type.Missing,
				Type.Missing
			}) as IEnumerator;
			if (enumerator != null)
			{
				monoBehaviour.StartCoroutine(enumerator);
				return true;
			}
		}
		catch (Exception)
		{
		}
		return false;
	}

	public static Transform FindInCha(ChaControl cha, string name)
	{
		if (findInCha == null)
		{
			return null;
		}
		return findInCha(cha, name);
	}

	/// <summary>GenitalBoy の持ち主 Cha。</summary>
	public static ChaControl BoyCha(object genitalBoy)
	{
		if (genitalBoy == null || gbCha == null)
		{
			return null;
		}
		return gbCha.Get(genitalBoy) as ChaControl;
	}

	/// <summary>Core.dealer（ksPlug の H 管理）。無ければ null。</summary>
	public static object Dealer()
	{
		if (coreDealer == null)
		{
			return null;
		}
		return coreDealer.Get(null);
	}

	/// <summary>主役の男性の ChaControl。</summary>
	public static ChaControl MainBoyCha()
	{
		object obj = Dealer();
		if (obj == null)
		{
			return null;
		}
		if (dealerHCtrl == null)
		{
			dealerHCtrl = new Mem(obj.GetType(), "HCtrl");
		}
		object obj2 = dealerHCtrl.Get(obj);
		if (obj2 == null)
		{
			return null;
		}
		if (hctrlMainBoy == null)
		{
			hctrlMainBoy = new Mem(obj2.GetType(), "MainBoy");
		}
		object obj3 = hctrlMainBoy.Get(obj2);
		if (obj3 == null)
		{
			return null;
		}
		if (coreCha == null)
		{
			coreCha = new Mem(obj3.GetType(), "Cha");
		}
		return coreCha.Get(obj3) as ChaControl;
	}
}
