using System;
using System.Collections;
using System.Collections.Generic;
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

	private static Mem gaPartner2;

	private static Mem gaChangePosDelay;

	private static Mem aiGAction;

	private static Mem aiMover;

	private static MethodInfo mStartSolo;

	private static MethodInfo mBreakAction;

	private static MethodInfo mNextPosition;

	private static MethodInfo mMoverSetPosition;

	private static MethodInfo mMoverTestContact;

	private static MethodInfo mMoverTestObstacle;

	private static bool moverResolved;

	/// <summary>ノンストップ移行に必要な ksPlug の入口がそろっているか（Init 後に決まる）。</summary>
	public static bool RotationReady;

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
		gaPartner2 = new Mem(tGuestAction, "Partner2");
		gaChangePosDelay = new Mem(tGuestAction, "changePosDelay");
		aiGAction = new Mem(tAIGuest, "gAction");
		aiMover = new Mem(tAIGuest, "Mover");
		mStartSolo = ((tAIGuest != null) ? AccessTools.Method(tAIGuest, "IE_StartSoloAction") : null);
		mBreakAction = ((tAIGuest != null) ? AccessTools.Method(tAIGuest, "BreakAction") : null);
		mNextPosition = ((tGuestAction != null) ? AccessTools.Method(tGuestAction, "NextPosition") : null);
		RotationReady = gaAi.Exists && gaPartner1.Exists && gaPartner2.Exists && gaChangePosDelay.Exists && aiGAction.Exists && aiMover.Exists
			&& mStartRelation != null && mStartSolo != null && mBreakAction != null && mNextPosition != null && mDetach != null
			&& HasKind("Piston") && HasKind("Serv") && HasKind("Piston3P") && HasKind("Serv3P") && HasKind("Mast");
		Ready = gaAi.Exists && gaExcitation.Exists && aiCha.Exists && findInCha != null;
		return Ready;
	}

	/// <summary>各機能の解決状況（起動ログ用）。</summary>
	public static string Describe()
	{
		return "Ns=" + Ns + " GuestAction=" + (tGuestAction != null) + " AIGuest=" + (tAIGuest != null) + " GenitalBoy=" + (tGenitalBoy != null) + " ChaTools=" + (tChaTools != null) + " Core=" + (tCore != null)
			+ " | Ai=" + (gaAi != null && gaAi.Exists) + " Partner1=" + (gaPartner1 != null && gaPartner1.Exists) + " excitation=" + (gaExcitation != null && gaExcitation.Exists) + " InfoMain=" + (gaInfoMain != null && gaInfoMain.Exists)
			+ " Partner2=" + (gaPartner2 != null && gaPartner2.Exists) + " RotationReady=" + RotationReady + " DetachPartners=" + (mDetach != null) + " IE_StartGuestsRelation=" + (mStartRelation != null) + " FindInCha=" + (findInCha != null) + " dealer=" + (coreDealer != null && coreDealer.Exists);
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
	/// <summary>行動が Bind（机・椅子・壁など）の範囲で始まったときの範囲の名前（Binders.Family。Undefined・Lay なら空文字）。</summary>
	public static string BindFamilyName(object ga)
	{
		if (ga == null)
		{
			return string.Empty;
		}
		try
		{
			object v = Traverse.Create(ga).Field("bindFamilyAtStart").GetValue();
			string s = (v != null) ? v.ToString() : string.Empty;
			return (s == "Undefined" || s == "Lay") ? string.Empty : s;
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}

	private static readonly Dictionary<string, int> mouthServiceCache = new Dictionary<string, int>();

	private static string mouthServiceCacheKey = string.Empty;

	/// <summary>Bind の範囲（Desk・Sit・Wall）で使える口の奉仕の体位の数（ksPlug の Service.GetAvailableAnims と同じ条件）。
	/// 口の奉仕が 0 件だと、Service の IE_Init が空の一覧から選んで例外になるため、切り替える前に確かめる。数えられなければ -1。</summary>
	public static int ServiceMouthCount(string family)
	{
		try
		{
			object dealer = Dealer();
			object hctrl = (dealer != null) ? (Traverse.Create(dealer).Property("HCtrl").GetValue() ?? Traverse.Create(dealer).Field("HCtrl").GetValue()) : null;
			IEnumerable infos = (hctrl != null) ? ((Traverse.Create(hctrl).Property("HAnimInfos").GetValue() ?? Traverse.Create(hctrl).Field("HAnimInfos").GetValue()) as IEnumerable) : null;
			if (infos == null)
			{
				return -1;
			}
			string[] keys;
			if (family == "Sit")
			{
				keys = new string[2] { "Sit", "Toilet" };
			}
			else if (family == "Desk")
			{
				keys = new string[1] { "Desk" };
			}
			else if (family == "Wall")
			{
				keys = new string[3] { "Wall", "Fence", "Train" };
			}
			else
			{
				return -1;
			}
			int count = 0;
			foreach (object info in infos)
			{
				if (info == null)
				{
					continue;
				}
				Traverse t = Traverse.Create(info);
				object ctx = t.Field("ctx").GetValue() ?? t.Property("ctx").GetValue();
				string plugName = (t.Field("plugName").GetValue() ?? t.Property("plugName").GetValue()) as string;
				bool isSp = (t.Field("isSpSrv").GetValue() ?? t.Property("isSpSrv").GetValue()) is bool b && b;
				object animList = t.Field("animList").GetValue() ?? t.Property("animList").GetValue();
				if (ctx == null || ctx.ToString() != "Service" || string.IsNullOrEmpty(plugName) || isSp || animList == null)
				{
					continue;
				}
				bool match = false;
				for (int i = 0; i < keys.Length; i++)
				{
					if (plugName.Contains(keys[i]))
					{
						match = true;
					}
				}
				if (!match)
				{
					continue;
				}
				object pf1 = Traverse.Create(animList).Field("paramFemale1").GetValue();
				object pf1Path = (pf1 != null) ? Traverse.Create(pf1).Field("path").GetValue() : null;
				string pf1File = (pf1Path != null) ? (Traverse.Create(pf1Path).Field("file").GetValue() as string) : null;
				if (!string.IsNullOrEmpty(pf1File))
				{
					continue;
				}
				object kind = Traverse.Create(animList).Field("kindHoushi").GetValue();
				if (kind != null && !(kind is int))
				{
					return -1;
				}
				if (kind is int && (int)kind == 1)
				{
					count++;
				}
			}
			return count;
		}
		catch (Exception)
		{
			return -1;
		}
	}

	/// <summary>StartRelation と同じだが、Bind の範囲（bindFamilyAtStart・bindRotAtStart）を新しい行動に引き継ぐ（1.3.3）。
	/// ksPlug の IE_StartGuestsRelation は、元の行動が Bound のときしか範囲を引き継がないので、机・椅子の Piston/Service から呼ぶと範囲が Undefined になり、
	/// 横・立ちの体位になって浮く。新しい行動の IE_Init は 1 フレーム以上待ってから体位の一覧を作るので、作成と同じ呼び出しの中で範囲を入れれば間に合う。</summary>
	public static bool StartRelationKeepBind(object ga, string kind)
	{
		object ai = Ai(ga);
		MonoBehaviour host = ai as MonoBehaviour;
		if (host == null || BindFamilyName(ga).Length == 0)
		{
			return StartRelation(ga, kind);
		}
		try
		{
			Traverse old = Traverse.Create(ga);
			object fam = old.Field("bindFamilyAtStart").GetValue();
			object rot = old.Field("bindRotAtStart").GetValue();
			bool byUser = StartByUser(ga);
			IEnumerator inner = RelationRoutine(ai, Ai(Partner1(ga)), kind, byUser, null);
			if (inner == null)
			{
				return false;
			}
			host.StartCoroutine(KeepBindRoutine(inner, ai, fam, rot, byUser));
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static IEnumerator KeepBindRoutine(IEnumerator inner, object ai, object fam, object rot, bool byUser)
	{
		while (inner.MoveNext())
		{
			yield return inner.Current;
		}
		try
		{
			object action = GAction(ai);
			if (action != null)
			{
				Traverse t = Traverse.Create(action);
				t.Field("bindFamilyAtStart").SetValue(fam);
				t.Field("bindRotAtStart").SetValue(rot);
				if (!byUser)
				{
					SetLoops(action, 2);
				}
			}
		}
		catch (Exception)
		{
		}
	}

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

	private static bool HasKind(string name)
	{
		if (tGaKind == null)
		{
			return false;
		}
		try
		{
			Enum.Parse(tGaKind, name);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static object Partner2(object ga)
	{
		if (gaPartner2 == null)
		{
			return null;
		}
		return gaPartner2.Get(ga);
	}

	public static void SetChangePosDelay(object ga, float v)
	{
		if (gaChangePosDelay != null)
		{
			gaChangePosDelay.Set(ga, v);
		}
	}

	/// <summary>ChaControl に付いている AIGuest（無ければ null）。</summary>
	public static object AiOfCha(ChaControl cha)
	{
		if (cha == null || tAIGuest == null)
		{
			return null;
		}
		return cha.GetComponent(tAIGuest);
	}

	/// <summary>AIGuest の現在の行動（gAction）。</summary>
	public static object GAction(object ai)
	{
		if (ai == null || aiGAction == null)
		{
			return null;
		}
		return aiGAction.Get(ai);
	}

	/// <summary>AIGuest の現在の行動の種類（GuestAction.Type の名前。行動していなければ空文字）。</summary>
	public static string ActionKind(object ai)
	{
		object obj = GAction(ai);
		if (obj == null || !IsAlive(obj))
		{
			return string.Empty;
		}
		object obj2 = Traverse.Create(obj).Property("Typ").GetValue();
		return (obj2 != null) ? obj2.ToString() : string.Empty;
	}

	public static bool InAction(object ai)
	{
		object obj = GAction(ai);
		UnityEngine.Object obj2 = obj as UnityEngine.Object;
		return obj != null && (obj2 == null || obj2 != null);
	}

	/// <summary>ペア関係を開始する処理（IEnumerator）を作る。呼び出し側がコルーチンとして動かす。</summary>
	public static IEnumerator RelationRoutine(object maleAi, object partnerAi, string kind, bool startByUser, object partner2Ai)
	{
		if (mStartRelation == null || tGaKind == null || maleAi == null || partnerAi == null)
		{
			return null;
		}
		try
		{
			object obj = Enum.Parse(tGaKind, kind);
			return mStartRelation.Invoke(null, new object[6] { maleAi, partnerAi, obj, startByUser, Type.Missing, partner2Ai }) as IEnumerator;
		}
		catch (Exception)
		{
			return null;
		}
	}

	/// <summary>単独の行動（Mast など）を開始する処理を作る。</summary>
	public static IEnumerator SoloRoutine(object ai, string kind, bool startByUser, float wait)
	{
		if (mStartSolo == null || tGaKind == null || ai == null)
		{
			return null;
		}
		try
		{
			object obj = Enum.Parse(tGaKind, kind);
			return mStartSolo.Invoke(null, new object[5] { ai, obj, startByUser, wait, 0 }) as IEnumerator;
		}
		catch (Exception)
		{
			return null;
		}
	}

	/// <summary>AIGuest.BreakAction(false)。ksPlug の公式の入口（Mast などの単独行動は gAction を破棄、グループは解散）。</summary>
	public static void BreakAction(object ai)
	{
		if (mBreakAction == null || ai == null)
		{
			return;
		}
		try
		{
			mBreakAction.Invoke(ai, new object[1] { false });
		}
		catch (Exception)
		{
		}
	}

	/// <summary>行動の体位を 1 つ進める（NextPosition(changeTyp, backward)）。</summary>
	public static bool NextPosition(object ga, bool changeTyp, bool backward)
	{
		if (mNextPosition == null || ga == null)
		{
			return false;
		}
		try
		{
			mNextPosition.Invoke(ga, new object[2] { changeTyp, backward });
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	/// <summary>MMF（PistonMultiMales）の体位の一覧（静的フィールド availableLay3P）。無ければ null。</summary>
	public static System.Collections.IList PoseList(object ga)
	{
		if (ga == null)
		{
			return null;
		}
		try
		{
			FieldInfo fieldInfo = AccessTools.Field(ga.GetType(), "availableLay3P");
			return (fieldInfo != null) ? (fieldInfo.GetValue(null) as System.Collections.IList) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	/// <summary>体位（AnimInfo）の plugName。無ければ空文字。</summary>
	public static string PlugName(object anim)
	{
		if (anim == null)
		{
			return string.Empty;
		}
		try
		{
			Traverse t = Traverse.Create(anim);
			return ((t.Property("plugName").GetValue() ?? t.Field("plugName").GetValue()) as string) ?? string.Empty;
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}

	/// <summary>ksPlug の静的な体位一覧（椅子 availableSit・机 availableDesk・壁 availableWall。gayRelation のときは availableAnal*）。無ければ空（1.3.4）。</summary>
	public static List<object> SpotPoses(object ga, bool includeWall)
	{
		List<object> result = new List<object>();
		if (ga == null)
		{
			return result;
		}
		try
		{
			object gay = Traverse.Create(ga).Field("gayRelation").GetValue();
			string prefix = (gay is bool && (bool)gay) ? "availableAnal" : "available";
			string[] names = includeWall ? new string[3] { "Sit", "Desk", "Wall" } : new string[2] { "Sit", "Desk" };
			foreach (string n in names)
			{
				FieldInfo fi = AccessTools.Field(ga.GetType(), prefix + n);
				System.Collections.IList l = (fi != null) ? (fi.GetValue(null) as System.Collections.IList) : null;
				if (l == null)
				{
					continue;
				}
				for (int i = 0; i < l.Count; i++)
				{
					if (l[i] != null && !result.Contains(l[i]))
					{
						result.Add(l[i]);
					}
				}
			}
		}
		catch (Exception)
		{
		}
		return result;
	}

	/// <summary>行動が選べる体位の一覧（GuestAction.GetAvailableAnimInfos。Piston は availableAll、3P は Lay/Sit の一覧、Service は手・口・胸など）。無ければ null。</summary>
	public static System.Collections.IList AvailableAnimInfos(object ga)
	{
		if (ga == null)
		{
			return null;
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(ga.GetType(), "GetAvailableAnimInfos");
			return (methodInfo != null) ? (methodInfo.Invoke(ga, null) as System.Collections.IList) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static PropertyInfo curStateProp;

	private static MethodInfo adaptIksMethod;

	private static Type curStateOwner;

	/// <summary>見た目の状態（Animator の CrossFade）に合わせて、ksPlug の IK の目標だけを切り替える（1.3.3）。
	/// ksPlug の IK は CurState の名前で表を引く（AdaptIksToState）。CurState を一時的に目標の状態にして呼び、すぐ元に戻す。
	/// CurState は変わらないので、ksPlug の Update が状態を巻き戻すことは無い。状態の名前が enum に無いときは何もしない。</summary>
	public static bool SyncIkToState(object ga, string stateName)
	{
		if (ga == null || string.IsNullOrEmpty(stateName))
		{
			return false;
		}
		try
		{
			Type type = ga.GetType();
			if (curStateOwner != type)
			{
				curStateOwner = type;
				curStateProp = AccessTools.Property(type, "CurState");
				adaptIksMethod = AccessTools.Method(type, "AdaptIksToState", Type.EmptyTypes);
			}
			if (curStateProp == null || adaptIksMethod == null || !Enum.IsDefined(curStateProp.PropertyType, stateName))
			{
				return false;
			}
			MethodInfo setter = curStateProp.GetSetMethod(true);
			if (setter == null)
			{
				return false;
			}
			object old = curStateProp.GetValue(ga, null);
			try
			{
				setter.Invoke(ga, new object[1] { Enum.Parse(curStateProp.PropertyType, stateName) });
				adaptIksMethod.Invoke(ga, null);
			}
			finally
			{
				setter.Invoke(ga, new object[1] { old });
			}
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	/// <summary>行動の現在の状態名（CurState）。読めなければ空文字。</summary>
	public static string CurStateName(object ga)
	{
		try
		{
			PropertyInfo p = AccessTools.Property(ga.GetType(), "CurState");
			object v = (p != null) ? p.GetValue(ga, null) : null;
			return (v != null) ? v.ToString() : string.Empty;
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}

	/// <summary>指定した体位へ直接切り替える（ksPlug の非公開メソッド ChangeAnimation(AnimInfo)）。無ければ false。</summary>
	public static bool ChangeAnimation(object ga, object anim)
	{
		if (ga == null || anim == null)
		{
			return false;
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(ga.GetType(), "ChangeAnimation", new Type[1] { anim.GetType() });
			if (methodInfo == null)
			{
				return false;
			}
			methodInfo.Invoke(ga, new object[1] { anim });
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static object MoverOf(object ai)
	{
		if (ai == null || aiMover == null)
		{
			return null;
		}
		object obj = aiMover.Get(ai);
		if (obj != null && !moverResolved)
		{
			moverResolved = true;
			Type type = obj.GetType();
			mMoverSetPosition = AccessTools.Method(type, "SetMoverPosition");
			mMoverTestContact = AccessTools.Method(type, "TestContact");
			mMoverTestObstacle = AccessTools.Method(type, "TestObstacle");
		}
		return obj;
	}

	/// <summary>ksPlug の Mover で位置を動かし、接地（TestContact）と障害物（TestObstacle）を確かめる。成功なら true。失敗したら元の位置に戻す。</summary>
	public static bool TryPlace(object ai, ChaControl cha, Vector3 pos, Quaternion rot)
	{
		object obj = MoverOf(ai);
		if (obj == null || mMoverSetPosition == null || mMoverTestContact == null || cha == null)
		{
			return false;
		}
		Vector3 position = cha.transform.position;
		Quaternion rotation = cha.transform.rotation;
		try
		{
			mMoverSetPosition.Invoke(obj, new object[2] { pos, rot });
			bool flag = mMoverTestContact.Invoke(obj, new object[1] { false }) is bool b && b;
			if (flag && mMoverTestObstacle != null && mMoverTestObstacle.Invoke(obj, null) is bool b2 && b2)
			{
				flag = false;
			}
			if (!flag)
			{
				mMoverSetPosition.Invoke(obj, new object[2] { position, rotation });
			}
			return flag;
		}
		catch (Exception)
		{
			try
			{
				mMoverSetPosition.Invoke(obj, new object[2] { position, rotation });
			}
			catch (Exception)
			{
			}
			return false;
		}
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
