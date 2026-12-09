using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("custom.kks.ksplug.bp.guestbridge", "ksPlug BP Guest Bridge", "1.3.6")]
[BepInDependency("ksPlug.Katarsys", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ksPlugVR.Katarsys", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("animal42069.KKSbetterpenetration", BepInDependency.DependencyFlags.HardDependency)]
[BepInProcess("KoikatsuSunshine")]
[BepInProcess("KoikatsuSunshine_VR")]
[DefaultExecutionOrder(10000)]
public class KsPlugBPGuestBridge : BaseUnityPlugin
{
	private delegate void LookAtDanSetupDelegate(Transform target, string targetName, bool isInsert, int maleNum, int femaleNum, bool lookAt, bool constrain);

	private delegate void LookAtDanUpdateDelegate(Transform target, string targetName, bool isInsert, bool isAfter, int maleNum, int femaleNum, bool lookAt, bool constrain);

	private delegate void LookAtDanReleaseDelegate(int maleNum, int femaleNum, bool isAfter);

	private delegate void SetBPBoneWeightsDelegate(ChaControl cha, float weight);

	private class GuestPairState
	{
		public ChaControl male;

		public ChaControl partner;

		public Transform target;

		public string targetMode;

		public string lastTargetString;

		public int maleIdx;

		public int femaleIdx;

		public float lastSetupTime;
	}

	private class PoseOffsetData
	{
		public float malePosX;

		public float malePosY;

		public float malePosZ;

		public float maleRotY;

		public float penPosX;

		public float penPosY;

		public float penPosZ;

		public float penScale = 1f;

		public float maleRotX;

		public float penRotX;
	}

	internal static ManualLogSource Log;

	private static List<ChaControl> registeredMales;

	private static List<ChaControl> registeredFemales;

	private static MethodInfo mInitializeAgents;

	private static MethodInfo mPopulateDanOptionsList;

	private static MethodInfo mPopulateCollisionOptionsList;

	private static bool isInternalCall;

	private static LookAtDanSetupDelegate dLookAtDanSetup;

	private static LookAtDanUpdateDelegate dLookAtDanUpdate;

	private static LookAtDanReleaseDelegate dLookAtDanRelease;

	private static SetBPBoneWeightsDelegate dSetBPBoneWeights;

	private static float[] voiceSamples;

	private static ConfigEntry<float> cfgColliderDisableSeconds;

	private static ConfigEntry<float> cfgOralMouthOpen;

	private static ConfigEntry<float> cfgLipSyncMultiplier;

	private static Dictionary<ChaControl, GuestPairState> guestPairs;

	private static Dictionary<ChaControl, float> maleColliderTimers;

	private static Dictionary<ChaControl, List<Behaviour>> disabledCollidersByMale;

	private static List<ChaControl> tempMaleKeys;

	private static Dictionary<ChaControl, float> guestMouthTargets;

	/// <summary>口の開きを上書き中の女性と、解除時に登録を外す FaceBlendShape。</summary>
	private static readonly Dictionary<ChaControl, FaceBlendShape> guestMouthOriginal = new Dictionary<ChaControl, FaceBlendShape>();

	private static Dictionary<FaceBlendShape, ChaControl> fbsToGuestMap;

	private static ConfigEntry<float> cfgAnalRate;

	private static ConfigEntry<float> cfgPistonToServiceRate;

	private static ConfigEntry<float> cfgServiceToPistonRate;

	private static Queue<string> recentAnimNames;

	private static ConfigEntry<bool> cfgMmfRandomPose;

	private static ConfigEntry<bool> cfgThreePStateRandom;

	public enum SpotPoseMode
	{
		Off,
		SitDesk,
		SitDeskWall
	}

	private static ConfigEntry<SpotPoseMode> cfgSpotPoseMode;

	private static ConfigEntry<bool> cfgSpotProps;

	private static ConfigEntry<string> cfgEditorWinPos;

	private static readonly Dictionary<ChaControl, GuestPairState> threePLeaderPair = new Dictionary<ChaControl, GuestPairState>();

	private static readonly Dictionary<ChaControl, ChaControl> lastThreePLeader = new Dictionary<ChaControl, ChaControl>();

	private static float nextThreePDiag;

	private static ConfigEntry<bool> cfgSkinRefreshTextures;

	private static readonly Queue<object> recentMmfPoses = new Queue<object>();

	private static readonly HashSet<Component> skinDirty = new HashSet<Component>();

	private static readonly Dictionary<Type, MethodInfo> skinRefreshMethods = new Dictionary<Type, MethodInfo>();

	private static Dictionary<ChaControl, List<Behaviour>> disabledBreastBones;

	private static Dictionary<Animator, float> appliedSpeedMap;


	private static Dictionary<object, float> actionStartTimes;

	private static ConfigEntry<float> cfgGuestSpeedMin;

	private static ConfigEntry<float> cfgGuestSpeedMax;

	private static ConfigEntry<float> cfgGuestSpurtSpeed;

	private static Dictionary<ChaControl, float> guestTargetSpeedMap;

	private static Dictionary<ChaControl, float> guestSpeedChangeTimers;

	private static Dictionary<Animator, string> animSpeedParamCache;

	private static List<ChaControl> tempGuestList;

	private static int hashIdle;

	private static int hashFinish;

	private static int hashOrgasm;

	private static int hashShasei;

	private static Component cachedHSceneProc;

	private static Type tVRHScene;

	private static bool vrHSceneTypeSearched;

	private static Component cachedVrHScene;

	private static float nextVrHSceneSearchTime;

	/// <summary>VR 版の H シーン（VRHScene）の型。デスクトップ版には無いので null。</summary>
	private static Type GetVRHSceneType()
	{
		if (!vrHSceneTypeSearched)
		{
			vrHSceneTypeSearched = true;
			tVRHScene = AccessTools.TypeByName("VRHScene");
		}
		return tVRHScene;
	}

	/// <summary>H シーンが動いているか。デスクトップは HSceneProc、VR は VRHScene（1秒おきに探して保持）。</summary>
	private static bool IsHSceneActive()
	{
		if (Singleton<HSceneProc>.IsInstance())
		{
			return true;
		}
		Type type = GetVRHSceneType();
		if (type == null)
		{
			return false;
		}
		if (cachedVrHScene != null)
		{
			return true;
		}
		if (Time.time >= nextVrHSceneSearchTime)
		{
			nextVrHSceneSearchTime = Time.time + 1f;
			cachedVrHScene = UnityEngine.Object.FindObjectOfType(type) as Component;
		}
		return cachedVrHScene != null;
	}

	private static Component FindHSceneObject()
	{
		HSceneProc hSceneProc = UnityEngine.Object.FindObjectOfType<HSceneProc>();
		if (hSceneProc != null)
		{
			return hSceneProc;
		}
		Type type = GetVRHSceneType();
		if (type != null)
		{
			return UnityEngine.Object.FindObjectOfType(type) as Component;
		}
		return null;
	}

	private static readonly List<ChaControl> tempSyncFemales;

	private static readonly List<ChaControl> tempSyncMales;

	private static HashSet<ChaControl> tempSpurtChars;

	private static Dictionary<object, ChaControl[]> actionActorCache;

	private static float lastSyncTime;

	private static ConfigEntry<float> cfgOralPenisLengthScale;

	private static Dictionary<ChaControl, Transform> danRootBoneCache;

	private static ConfigEntry<bool> cfgEnableGuestVoice;

	private static ConfigEntry<float> cfgGuestVoiceVolume;

	private static readonly Dictionary<ChaControl, float> nextVoicePlayTime;

	private static readonly Dictionary<ChaControl, bool> wasInFinishState;

	private static ConfigEntry<float> cfgGuestVoiceIntervalScale;

	private static KsPlugBPGuestBridge thisInstance;

	private static readonly HashSet<int> loadingPersonalities;

	private static bool hasInspectedVoiceInfo;

	private static ConfigEntry<float> cfgPistonDurationMultiplier;

	private static ConfigEntry<float> cfgServiceDurationMultiplier;

	private static readonly int hashWLoop;

	private static readonly int hashSLoop;

	private static Dictionary<ChaControl, GuestPairState> femaleToPairMap;

	private static ConfigEntry<int> cfgGuestHStateMode;

	private static readonly Dictionary<ChaControl, Queue<AudioClip>> recentPlayedClips;

	private static object cachedVoiceMixerGroup;

	private static readonly Dictionary<ChaControl, AudioSource> guestAudioSources;

	private static readonly int hashOLoop;

	private static readonly int hashAWLoop;

	private static readonly int hashASLoop;

	private static readonly int hashAOLoop;

	private static Dictionary<int, Dictionary<string, List<KeyValuePair<string, string>>>> voicePoolCache;

	private static Dictionary<ChaControl, float> nextGuestVoiceTime;

	private static Queue<string> recentGuestClips;

	private static ConfigEntry<float> cfgVaginalOpenBoost;

	private static Dictionary<ChaControl, Transform[]> genitalBoneCache;

	private static Dictionary<ChaControl, Transform> danTipBoneCache;

	private static Dictionary<ChaControl, Transform> guestServiceTargets;

	private static ConfigEntry<bool> cfgEnableGuestSE;

	private static ConfigEntry<float> cfgGuestSEVolume;

	private static bool seClipsIndexed;

	private static List<AudioClip> seInsertClips;

	private static List<AudioClip> seOralClips;

	private static List<AudioClip> seServiceClips;

	private static Dictionary<ChaControl, float> prevPistonDist;

	private static Dictionary<ChaControl, bool> wasPushingIn;

	private static Dictionary<ChaControl, float> nextGuestSETime;

	private static Dictionary<ChaControl, float> minPistonDist;

	private static readonly Dictionary<ChaControl, float> maxPistonDist;

	private static Dictionary<ChaControl, AudioClip> lastPlayedSEClip;

	private static List<AudioClip> seInsertWeakClips;

	private static List<AudioClip> seInsertStrongClips;

	private static List<AudioClip> seInsertSpurtClips;

	private static Dictionary<ChaControl, float> lastAnimPhase;

	private static Dictionary<ChaControl, bool> wasGuestInFinish;

	private static AudioClip seFinishClip;

	private static Dictionary<ChaControl, AudioSource> guestSEAudioSources;

	private static ConfigEntry<bool> cfgEnableGuestSkinEffects;

	private static Dictionary<ChaControl, Component> guestSkinEffectCtrlCache;

	private static Dictionary<ChaControl, bool> wasGuestInFinishSEff;

	private static float nextSkinEffectTick;

	private static Type tSkinEffectCtrl;

	private static bool skinEffectTypeSearched;

	private static HashSet<ChaControl> initialSkinEffectApplied;

	private static Dictionary<ChaControl, float> nextKissEffectTime;

	private static Type tAIGuest;

	private static bool aiGuestTypeSearched;

	private static Type tAIMain;

	private static FieldInfo fAIMainChaAuto;

	private static PropertyInfo pAIMainChaAuto;

	private static bool aiMainMemberSearched;

	private static Dictionary<ChaControl, float> lastCreampieSkinTime;

	private static Dictionary<ChaControl, Transform[]> danChainCache;

	private static Dictionary<string, PropertyInfo> skinPropCache;

	private static FieldInfo fSkinKsox;

	private static bool skinKsoxSearched;

	private static UnityEngine.Object cachedAIMainObj;

	private static Dictionary<string, PoseOffsetData> poseOffsetDict;

	private static bool poseOffsetsLoaded;

	private static string lastTrackedPoseKey;

	private static Dictionary<ChaControl, string> guestCurrentPoseKey;

	private static Dictionary<ChaControl, Vector3> guestLastAppliedMaleDelta;

	private static Dictionary<ChaControl, float> guestLastAppliedMaleRotY;

	private static Dictionary<Transform, Transform> customPosePenTargetCache;

	private static int lastSyncedSlotMode;

	private static Dictionary<Transform, Transform> customPosePenTargetCacheM2;

	private static Dictionary<ChaControl, Transform> maleHeightNodeCache;

	private static ConfigEntry<KeyboardShortcut> cfgHotkeyToggleGui;

	private static ConfigEntry<KeyboardShortcut> cfgHotkeyTogglePause;

	private static bool showPoseEditorGui;

	private static bool isGuestPosePaused;

	private static int editMmfSlotMode;

	private static Rect poseEditorWindowRect;

	private static PoseOffsetData currentEditData;

	private static bool isDraggingWindow;

	private static Vector2 dragOffset;

	private static bool wasCamDisabledByGui;

	private static Dictionary<ChaControl, float> guestTargetSpeeds;

	private static Dictionary<Animator, float> guestAnimHoldUntil;

	private static MonoBehaviour cachedHCamCtrl;

	private static Dictionary<ChaControl, Transform[]> femaleHoleBonesCache;

	private static FieldInfo fDanAgents;

	private static FieldInfo fBaseDanLength;

	private static Dictionary<int, float> defaultDanBaseLengthMap;

	private static Dictionary<Transform, Transform> customPenTargetCache;

	private static FieldInfo fReferenceTarget;

	private static Dictionary<int, string> poseBaseKeyCache;

	private static Dictionary<ChaControl, Transform[]> danAllBonesCache;

	private static Dictionary<string, string> jpPoseNameDict;

	private static readonly List<object> activeGuestActions;

	private static readonly Dictionary<ChaControl, object> guestActiveActionMap;

	private static readonly Dictionary<ChaControl, Transform> headBoneCache;

	private static float nextAIMainSearchTime;

	private static FieldInfo fHSceneLstFemale;

	private static Type hSceneLstFemaleType;

	private static readonly Dictionary<int, float> pairPrevPistonDist;

	private static readonly Dictionary<int, float> pairMaxPistonDist;

	private static readonly Dictionary<int, bool> pairWasPushingIn;

	private static readonly Dictionary<int, float> pairLastAnimPhase;

	private static readonly Dictionary<int, float> pairNextSETime;

	private static FieldInfo[] cachedAIGuestFields;

	private static readonly Dictionary<string, PoseOffsetData> smoothedPoseOffsets;

	private static int lastSmoothedFrame;

	private static bool isUserEditingSliders;

	private static ConfigEntry<bool> cfgDisableTrackingCamera;

	private static ConfigEntry<bool> cfgGuestActionDiagnostics;

	private static ConfigEntry<float> cfgGuestActionDiagInterval;

	private static float nextGuestDiagTime;

	private void Awake()
	{
		thisInstance = this;
		Log = base.Logger;
		cfgEnableGuestSkinEffects = base.Config.Bind("General", "招待キャラのSkinEffects連動有効化", defaultValue: true, "招待女性の汗・紅潮・中出し汁・ぶっかけ・よだれ・涙を自動反映します");
		cfgSkinRefreshTextures = base.Config.Bind("General", "招待キャラのSkinEffectsの見た目を更新", defaultValue: true, "招待女性の肌エフェクトの値を変えたあと、SkinEffects のテクスチャ更新も呼びます（1.3.1。値を変えても見た目が変わらない環境の対策。重く感じる場合はオフ）");
		cfgThreePStateRandom = base.Config.Bind("AI Behavior", "3Pの強弱（弱・強）をランダムに切り替える", defaultValue: true, "招待バディの 3P で、弱・強の動きを乱数で切り替えます（1.3.3）。見た目を変えたあと、ksPlug の IK（手の位置など）も同じ状態に合わせます。崩れる体位があるときはオフ（その場合、速度のランダム化だけが効きます）");
		cfgSpotPoseMode = base.Config.Bind("AI Behavior", "ランダムの体位に椅子・机などの体位を含める", SpotPoseMode.Off, "招待バディの【挿入】のランダムな体位選びに、椅子・机（SitDesk）または椅子・机・壁（SitDeskWall）の体位も含めます（1.3.4。既定はオフ）。Bind していない組だけが対象です（机・椅子に Bind した組は、その範囲の体位のまま）。家具が無い場所では体が浮く・めり込むことがあります");
		cfgSpotProps = base.Config.Bind("AI Behavior", "椅子・机の体位のとき簡易の椅子・机を出す", defaultValue: true, "Bind していない招待ペアが椅子・机の体位になったとき、足元に簡易の椅子・机（コライダー無し）を出します（1.3.4）。「ランダムの体位に椅子・机などの体位を含める」がオフのときは何も出しません。高さや位置は F7 の窓で体位ごとに調整できます");
		cfgMmfRandomPose = base.Config.Bind("AI Behavior", "MMFの体位をランダムに切り替える", defaultValue: false, "招待バディの MMF（男2人・女1人）で、絶頂のあとに MMF の体位の中から別の体位を選んで続けます（1.3.1。既定はオフ。元の動作は同じ体位のまま続けるか離脱）");
		cfgVaginalOpenBoost = base.Config.Bind("General", "膣・アナルの開閉強調倍率", 1.35f, new ConfigDescription("招待女性のピストン深度に応じた膣・アナルの開閉強調倍率（1.0で標準）", new AcceptableValueRange<float>(1f, 3f)));
		cfgPistonDurationMultiplier = base.Config.Bind("AI Behavior", "挿入の継続時間倍率", 2f, new ConfigDescription("招待バディの【挿入】が絶頂（射精）するまでの時間倍率（2.0で2倍長持ち、1.0で標準）", new AcceptableValueRange<float>(0.5f, 5f)));
		cfgServiceDurationMultiplier = base.Config.Bind("AI Behavior", "奉仕の継続時間倍率", 1.5f, new ConfigDescription("招待バディの【奉仕（フェラ等）】が終了するまでの時間倍率（1.5で1.5倍長持ち、1.0で標準）", new AcceptableValueRange<float>(0.5f, 5f)));
		cfgGuestSpeedMin = base.Config.Bind("AI Behavior", "ピストン・奉仕速度 最小倍率(弱)", 0.65f, new ConfigDescription("ランダム速度変化時の最も遅い（弱）倍率", new AcceptableValueRange<float>(0.3f, 2f)));
		cfgGuestSpeedMax = base.Config.Bind("AI Behavior", "ピストン・奉仕速度 最大倍率(強)", 1.55f, new ConfigDescription("ランダム速度変化時の最も速い（強）倍率", new AcceptableValueRange<float>(0.5f, 2.5f)));
		cfgGuestSpurtSpeed = base.Config.Bind("AI Behavior", "挿入・奉仕スパート倍率", 2.15f, new ConfigDescription("スパートモーション(OLoop)選択時および射精前30秒間の速度倍率", new AcceptableValueRange<float>(0.1f, 3f)));
		cfgColliderDisableSeconds = base.Config.Bind("General", "挿入時の当たり判定無効時間(秒)", 2f, new ConfigDescription("挿入開始時に男性器の当たり判定を一時停止する秒数（0で無効）", new AcceptableValueRange<float>(0f, 5f)));
		cfgOralMouthOpen = base.Config.Bind("Mouth", "フェラ時の口の開き具合", 0.85f, new ConfigDescription("フェラ・イラマチオ中の口の開き量", new AcceptableValueRange<float>(0f, 1f)));
		cfgOralPenisLengthScale = base.Config.Bind("Mouth", "フェラ時のペニス長さ倍率", 0.72f, new ConfigDescription("フェラ中に喉の後ろへ突き抜けるのを防ぐためのペニス長さ倍率（1.0で標準）", new AcceptableValueRange<float>(0.4f, 1f)));
		cfgLipSyncMultiplier = base.Config.Bind("Mouth", "口パク感度（開き倍率）", 50f, new ConfigDescription("音声に合わせる口の開き倍率（大きいほど大きく開きます）", new AcceptableValueRange<float>(10f, 150f)));
		cfgEnableGuestVoice = base.Config.Bind("Voice", "ゲストの公式ボイス再生を有効化", defaultValue: true, new ConfigDescription("招待バディ（ゲスト女性）の性格・状況に合わせた公式Hボイスを再生します", null));
		cfgGuestVoiceVolume = base.Config.Bind("Voice", "ゲストボイスの音量倍率", 0.75f, new ConfigDescription("ゲスト女性の喘ぎ声・セリフの音量（メインキャラより少し控えめ推奨）", new AcceptableValueRange<float>(0f, 1.5f)));
		cfgGuestVoiceIntervalScale = base.Config.Bind("Voice", "ゲストボイスの再生間隔倍率", 1f, new ConfigDescription("次の声を出すまでの待ち時間倍率（0.5で頻繁に再生、2.0で控えめ）", new AcceptableValueRange<float>(0.2f, 3f)));
		cfgGuestHStateMode = base.Config.Bind("Voice", "ゲストのH慣れ度セリフ指定", -1, new ConfigDescription("-1=キャラのH経験から自動判定 / 0=初めて / 1=不慣れ / 2=慣れ / 3=淫乱", new AcceptableValueRange<int>(-1, 3)));
		cfgAnalRate = base.Config.Bind("AI Behavior", "アナル体位の選択率(%)", 10f, new ConfigDescription("招待バディが挿入時にアナル体位を選ぶ確率（%）", new AcceptableValueRange<float>(0f, 100f)));
		cfgPistonToServiceRate = base.Config.Bind("AI Behavior", "挿入から奉仕への移行率(%)", 10f, new ConfigDescription("射精後にペアを維持したまま奉仕へ切り替わる確率（%）", new AcceptableValueRange<float>(0f, 100f)));
		cfgServiceToPistonRate = base.Config.Bind("AI Behavior", "奉仕から挿入への復帰率(%)", 90f, new ConfigDescription("奉仕終了後にペアを維持したまま挿入へ戻る確率（%）", new AcceptableValueRange<float>(0f, 100f)));
		cfgEnableGuestSE = base.Config.Bind("General", "招待キャラのピストン・奉仕SE有効化", defaultValue: true, "招待ペアのピストンやフェラ・奉仕に合わせて効果音(SE)を再生します");
		cfgGuestSEVolume = base.Config.Bind("General", "招待キャラのピストン・奉仕SE音量", 0.6f, new ConfigDescription("招待ペアのピストン・奉仕SEの音量", new AcceptableValueRange<float>(0f, 1.5f)));
		cfgHotkeyToggleGui = base.Config.Bind("Pose Offset Editor", "専用調整ダイアログの開閉キー", new KeyboardShortcut(KeyCode.F7), new ConfigDescription("体位オフセット調整用の専用ウィンドウを開く/閉じるショートカットキー", null));
		cfgHotkeyTogglePause = base.Config.Bind("Pose Offset Editor", "バディ体位の一時停止キー", new KeyboardShortcut(KeyCode.F8), new ConfigDescription("招待バディの動きと体位進行を一時停止/再開するショートカットキー", null));
		cfgDisableTrackingCamera = base.Config.Bind("Compatibility", "DisableTrackingCamera", false, "オンにすると KKS_TrackingCamera（KKS_FreeHAutoPlay の画面分割）の追跡カメラを止めます。以前の版の動作です。通常はオフのままにしてください（1.3.6）");
		cfgGuestActionDiagnostics = base.Config.Bind("Debug", "招待ペアの診断ログ", false, "招待ペア（挿入・奉仕）の興奮値・状態・体位の追跡を、一定間隔と絶頂の前後でログに出します。不具合の調査用です。通常はオフのままにしてください（オンにするとログが増えます）");
		cfgGuestActionDiagInterval = base.Config.Bind("Debug", "招待ペアの診断ログの間隔(秒)", 10f, new ConfigDescription("診断ログを出す間隔", new AcceptableValueRange<float>(2f, 60f)));
		cfgEditorWinPos = base.Config.Bind("Pose Offset Editor", "調整窓の位置（自動保存）", "", "F7 の調整窓の位置です。窓をドラッグして離すと自動で保存されます（x,y）。空にすると初期位置に戻ります（1.3.5）");
		poseEditorWindowRect = SpotProps.ApplyPos(poseEditorWindowRect, cfgEditorWinPos.Value);
		SpotProps.PosEntry = base.Config.Bind("Pose Offset Editor", "小道具の窓の位置（自動保存）", "", "F7 を開いたときの小道具の調整窓の位置です。窓をドラッグして離すと自動で保存されます（x,y）。空にすると初期位置に戻ります（1.3.5）");
		BuddyRotation.BindConfig(base.Config);
		BallBones.BindConfig(base.Config);
		BuddyRotation.Host = this;
		LoadPoseOffsetsFromFile();
		if (!KsApi.Init())
		{
			Log.LogWarning("[KsApi] ksPlug / ksPlugVR の型を解決できませんでした。ブリッジを無効にします。 " + KsApi.Describe());
			base.enabled = false;
			return;
		}
		Log.LogInfo("[KsApi] " + KsApi.Describe());
		InitReflection();
		try
		{
			Harmony harmony = new Harmony("custom.kks.ksplug.bp.guestbridge");
			harmony.PatchAll(typeof(KsPlugBPGuestBridge));
			PatchKsPlugMethod(harmony, KsApi.tGenitalBoy, "CreateLookAt", "GenitalBoy_CreateLookAt_Prefix");
			PatchKsPlugMethod(harmony, KsApi.tGenitalBoy, "RemoveLookAt", "GenitalBoy_RemoveLookAt_Prefix");
			PatchKsPlugMethod(harmony, KsApi.tGenitalBoy, "UpdateLookAt", "GenitalBoy_UpdateLookAt_Prefix");
			PatchVRHScene(harmony);
			Type type = KsApi.Find("HSession.GuestActions.Piston");
			if (type != null)
			{
				MethodInfo methodInfo = AccessTools.Method(type, "IE_Insert");
				if (methodInfo != null)
				{
					harmony.Patch(methodInfo, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "Piston_IE_Insert_Prefix"));
				}
				MethodInfo methodInfo2 = AccessTools.Method(type, "IE_Finish");
				if (methodInfo2 != null)
				{
					harmony.Patch(methodInfo2, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "DelayGuestFinish_Prefix"));
					MethodInfo methodInfo3 = AccessTools.EnumeratorMoveNext(methodInfo2);
					if (methodInfo3 != null)
					{
						harmony.Patch(methodInfo3, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "Piston_FinishMoveNext_Prefix"));
					}
				}
			}
			Type type2 = KsApi.Find("HSession.GuestActions.Service");
			if (type2 != null)
			{
				MethodInfo[] methods = type2.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				for (int i = 0; i < methods.Length; i++)
				{
					switch (methods[i].Name)
					{
					case "Start":
					case "IE_Service":
					case "IE_Play":
					case "IE_Houshi":
					case "IE_Act":
					case "Run":
						break;
					default:
						continue;
					}
					harmony.Patch(methods[i], new HarmonyMethod(typeof(KsPlugBPGuestBridge), "TrackGuestAction_Prefix"));
					break;
				}
				MethodInfo methodInfo4 = AccessTools.Method(type2, "IE_Finish");
				if (methodInfo4 != null)
				{
					harmony.Patch(methodInfo4, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "DelayGuestFinish_Prefix"));
					MethodInfo methodInfo5 = AccessTools.EnumeratorMoveNext(methodInfo4);
					if (methodInfo5 != null)
					{
						harmony.Patch(methodInfo5, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "Service_FinishMoveNext_Prefix"));
					}
				}
			}
			PatchThreePAction(harmony, "HSession.GuestActions.Piston3P", "IE_Insert", "Piston3P_FinishMoveNext_Prefix");
			PatchThreePAction(harmony, "HSession.GuestActions.Service3P", "IE_Start", "Service3P_FinishMoveNext_Prefix");
			PatchMmfFinish(harmony);
			MethodInfo methodStateDuration = AccessTools.Method(KsApi.tChaTools, "StateDuration");
			if (methodStateDuration != null)
			{
				harmony.Patch(methodStateDuration, null, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "StateDuration_Postfix"));
			}
			Type type3 = AccessTools.TypeByName("Core_BetterPenetration.CoreGame");
			if (type3 != null)
			{
				MethodInfo methodInfo6 = AccessTools.Method(type3, "LookAtDanUpdate");
				if (methodInfo6 != null)
				{
					harmony.Patch(methodInfo6, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "GuardGuestLookAtUpdate_Prefix"), new HarmonyMethod(typeof(KsPlugBPGuestBridge), "SlideGuestPenisBones_Postfix"));
				}
				MethodInfo methodInfo7 = AccessTools.Method(type3, "LookAtDanRelease");
				if (methodInfo7 != null)
				{
					harmony.Patch(methodInfo7, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "GuardGuestLookAtRelease_Prefix"));
				}
			}
			Type type4 = AccessTools.TypeByName("KKS_BetterPenetration.KKS_BetterPenetration");
			if (type4 != null)
			{
				MethodInfo methodInfo8 = AccessTools.Method(type4, "AfterCharacterReload");
				if (methodInfo8 != null)
				{
					harmony.Patch(methodInfo8, null, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "OnBPReload_Postfix"));
				}
				MethodInfo methodInfo9 = AccessTools.Method(type4, "AfterDanCharacterReload");
				if (methodInfo9 != null)
				{
					harmony.Patch(methodInfo9, null, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "OnBPReload_Postfix"));
				}
			}
			Log.LogInfo("ksPlug BP Guest Bridge loaded!");
		}
		catch (Exception ex)
		{
			Log.LogError("Patch Error: " + ex);
		}
	}

	private static void InitReflection()
	{
		Type type = AccessTools.TypeByName("Core_BetterPenetration.CoreGame");
		if (type != null)
		{
			MethodInfo methodInfo = AccessTools.Method(type, "LookAtDanSetup");
			if (methodInfo != null)
			{
				dLookAtDanSetup = (LookAtDanSetupDelegate)Delegate.CreateDelegate(typeof(LookAtDanSetupDelegate), methodInfo);
			}
			MethodInfo methodInfo2 = AccessTools.Method(type, "LookAtDanUpdate");
			if (methodInfo2 != null)
			{
				dLookAtDanUpdate = (LookAtDanUpdateDelegate)Delegate.CreateDelegate(typeof(LookAtDanUpdateDelegate), methodInfo2);
			}
			MethodInfo methodInfo3 = AccessTools.Method(type, "LookAtDanRelease");
			if (methodInfo3 != null)
			{
				dLookAtDanRelease = (LookAtDanReleaseDelegate)Delegate.CreateDelegate(typeof(LookAtDanReleaseDelegate), methodInfo3);
			}
			MethodInfo methodInfo4 = AccessTools.Method(type, "SetBPBoneWeights");
			if (methodInfo4 != null)
			{
				dSetBPBoneWeights = (SetBPBoneWeightsDelegate)Delegate.CreateDelegate(typeof(SetBPBoneWeightsDelegate), methodInfo4);
			}
			mInitializeAgents = AccessTools.Method(type, "InitializeAgents");
			fDanAgents = AccessTools.Field(type, "danAgents");
			Type type2 = AccessTools.TypeByName("Core_BetterPenetration.DanAgent");
			if (type2 != null)
			{
				fBaseDanLength = AccessTools.Field(type2, "m_baseDanLength");
				fReferenceTarget = AccessTools.Field(type2, "m_referenceTarget");
			}
		}
		Type type3 = AccessTools.TypeByName("KKS_BetterPenetration.KKS_BetterPenetration");
		if (type3 != null)
		{
			mPopulateDanOptionsList = AccessTools.Method(type3, "PopulateDanOptionsList");
			mPopulateCollisionOptionsList = AccessTools.Method(type3, "PopulateCollisionOptionsList");
			Log.LogInfo($"[BP Bridge Debug] Setup:{dLookAtDanSetup != null}, Update:{dLookAtDanUpdate != null}, Release:{dLookAtDanRelease != null}, Weights:{dSetBPBoneWeights != null}, Init:{mInitializeAgents != null}, DanLen:{fDanAgents != null && fBaseDanLength != null}, RefTgt:{fReferenceTarget != null}");
		}
	}

	private static ChaControl GetMainBoyCha()
	{
		return KsApi.MainBoyCha();
	}

	private static bool GenitalBoy_CreateLookAt_Prefix(object __instance, ChaControl __0, string __1)
	{
		ChaControl partner = __0;
		string target = __1;
		ChaControl boyCha = KsApi.BoyCha(__instance);
		if (boyCha == null || partner == null)
		{
			return true;
		}
		if (dLookAtDanSetup == null || dLookAtDanUpdate == null)
		{
			InitReflection();
		}
		SyncAllCharacters(boyCha, partner);
		ChaControl mainBoyCha = GetMainBoyCha();
		if (boyCha == mainBoyCha || (registeredMales.Count > 0 && boyCha == registeredMales[0]))
		{
			if (cfgColliderDisableSeconds.Value > 0f)
			{
				DisableMaleDanColliders(boyCha, cfgColliderDisableSeconds.Value);
			}
			return true;
		}
		string text = ((target != null) ? target.ToLower() : "");
		bool flag = text.Contains("head") || text.Contains("mouth") || text.Contains("kuti") || text.Contains("fera");
		bool flag2 = text.Contains("kokan") || text.Contains("vagina") || text.Contains("ana") || text.Contains("ass") || text.Contains("insert");
		if (!flag && !flag2)
		{
			ReleaseGuestPair(boyCha);
			if (text.Contains("hand") || text.Contains("arm") || text.Contains("yubi"))
			{
				SetGuestBreastPhysics(partner, enable: true);
				DisableMaleDanColliders(boyCha, 9999f);
				return true;
			}
			Traverse.Create(__instance).Field("lookAt").SetValue(null);
			if (text.Contains("mune") || text.Contains("bust") || text.Contains("paizuri"))
			{
				DisableMaleDanColliders(boyCha, 9999f);
				SetGuestBreastPhysics(partner, enable: false);
			}
			else
			{
				DisableMaleDanColliders(boyCha, 9999f);
				SetGuestBreastPhysics(partner, enable: true);
			}
			return false;
		}
		SetGuestBreastPhysics(partner, enable: true);
		string text2 = (flag ? "Mouth" : ((text.Contains("ana") || text.Contains("ass")) ? "Anal" : "Insert"));
		if (guestPairs.TryGetValue(boyCha, out var value) && value.partner == partner && value.targetMode == text2 && Time.time - value.lastSetupTime < 0.5f)
		{
			return false;
		}
		Traverse traverse = Traverse.Create(__instance);
		Traverse traverse2 = Traverse.Create(traverse.Field("bones").GetValue());
		if (!traverse2.Field("found").GetValue<bool>())
		{
			traverse.Method("SearchDickBones").GetValue();
			traverse2 = Traverse.Create(traverse.Field("bones").GetValue());
		}
		traverse.Field("currentPartner").SetValue(partner);
		Transform transform = null;
		if (!(text2 == "Mouth"))
		{
			transform = ((!(text2 == "Anal")) ? (KsApi.FindInCha(partner, "k_f_kokan_00") ?? KsApi.FindInCha(partner, "cf_J_Vagina_root")) : (KsApi.FindInCha(partner, "k_f_ana_00") ?? KsApi.FindInCha(partner, "cf_J_Ana")));
		}
		else
		{
			Transform transform2;
			if ((transform2 = KsApi.FindInCha(partner, "cf_J_MouthCavity")) == null)
			{
				transform2 = KsApi.FindInCha(partner, "cf_J_MouthBase_s") ?? KsApi.FindInCha(partner, "k_f_head_00");
			}
			transform = transform2;
		}
		if (transform == null)
		{
			transform = KsApi.FindInCha(partner, target);
		}
		Lookat_dan.LookAt lookAt = new Lookat_dan.LookAt();
		if (traverse2.Field("found").GetValue<bool>())
		{
			lookAt.SetUpAxisTransform(traverse2.Field("root").GetValue<Transform>());
			lookAt.SetLookAtTransform(traverse2.Field("bot").GetValue<Transform>());
		}
		lookAt.SetTargetTransform(transform);
		traverse.Field("lookAt").SetValue(lookAt);
		int num = registeredMales.IndexOf(boyCha);
		int num2 = registeredFemales.IndexOf(partner);
		if (num >= 0 && num2 >= 0 && transform != null)
		{
			isInternalCall = true;
			try
			{
				if (value != null && dLookAtDanRelease != null)
				{
					int femaleNum = ((value.femaleIdx >= 0) ? value.femaleIdx : num2);
					dLookAtDanRelease(num, femaleNum, isAfter: false);
				}
				if (dSetBPBoneWeights != null)
				{
					dSetBPBoneWeights(boyCha, 1f);
					dSetBPBoneWeights(partner, 1f);
				}
				if (dLookAtDanSetup != null)
				{
					dLookAtDanSetup(transform, text2, isInsert: true, num, num2, lookAt: true, constrain: true);
				}
			}
			finally
			{
				isInternalCall = false;
			}
			if (value != null && value.partner != null && value.partner != partner && femaleToPairMap.TryGetValue(value.partner, out var oldMapped) && oldMapped == value)
			{
				femaleToPairMap.Remove(value.partner);
				LogGuestDiag("[3P] 組の女性が変わったので古い登録を消しました: " + value.partner.name + " -> " + partner.name);
			}
			GuestPairState guestPairState = new GuestPairState();
			guestPairState.male = boyCha;
			guestPairState.partner = partner;
			guestPairState.target = transform;
			guestPairState.targetMode = text2;
			guestPairState.lastTargetString = target;
			guestPairState.maleIdx = num;
			guestPairState.femaleIdx = num2;
			guestPairState.lastSetupTime = Time.time;
			guestPairs[boyCha] = guestPairState;
			femaleToPairMap[partner] = guestPairState;
			if (text2 == "Mouth")
			{
				SetGuestMouthOpen(partner, cfgOralMouthOpen.Value, "oral");
			}
			if (cfgColliderDisableSeconds.Value > 0f)
			{
				DisableMaleDanColliders(boyCha, cfgColliderDisableSeconds.Value);
			}
		}
		return false;
	}

	private static bool GenitalBoy_RemoveLookAt_Prefix(ChaControl cha)
	{
		if (cha == null)
		{
			return true;
		}
		ChaControl mainBoyCha = GetMainBoyCha();
		if (cha != mainBoyCha)
		{
			ReleaseGuestPair(cha);
		}
		return true;
	}

	static KsPlugBPGuestBridge()
	{
		isUserEditingSliders = false;
		lastSmoothedFrame = -1;
		cachedAIGuestFields = null;
		smoothedPoseOffsets = new Dictionary<string, PoseOffsetData>();
		pairPrevPistonDist = new Dictionary<int, float>();
		pairMaxPistonDist = new Dictionary<int, float>();
		pairWasPushingIn = new Dictionary<int, bool>();
		pairLastAnimPhase = new Dictionary<int, float>();
		pairNextSETime = new Dictionary<int, float>();
		headBoneCache = new Dictionary<ChaControl, Transform>();
		activeGuestActions = new List<object>();
		guestActiveActionMap = new Dictionary<ChaControl, object>();
		poseBaseKeyCache = new Dictionary<int, string>();
		danAllBonesCache = new Dictionary<ChaControl, Transform[]>();
		defaultDanBaseLengthMap = new Dictionary<int, float>();
		femaleHoleBonesCache = new Dictionary<ChaControl, Transform[]>();
		guestTargetSpeeds = new Dictionary<ChaControl, float>();
		guestAnimHoldUntil = new Dictionary<Animator, float>();
		cachedHCamCtrl = null;
		wasCamDisabledByGui = false;
		isDraggingWindow = false;
		dragOffset = Vector2.zero;
		showPoseEditorGui = false;
		isGuestPosePaused = false;
		editMmfSlotMode = 0;
		poseEditorWindowRect = new Rect(40f, 120f, 340f, 470f);
		currentEditData = new PoseOffsetData();
		maleHeightNodeCache = new Dictionary<ChaControl, Transform>();
		lastSyncedSlotMode = -1;
		poseOffsetDict = new Dictionary<string, PoseOffsetData>();
		poseOffsetsLoaded = false;
		lastTrackedPoseKey = "";
		guestCurrentPoseKey = new Dictionary<ChaControl, string>();
		guestLastAppliedMaleDelta = new Dictionary<ChaControl, Vector3>();
		guestLastAppliedMaleRotY = new Dictionary<ChaControl, float>();
		customPosePenTargetCache = new Dictionary<Transform, Transform>();
		customPosePenTargetCacheM2 = new Dictionary<Transform, Transform>();
		skinPropCache = new Dictionary<string, PropertyInfo>();
		fSkinKsox = null;
		skinKsoxSearched = false;
		cachedAIMainObj = null;
		danChainCache = new Dictionary<ChaControl, Transform[]>();
		lastCreampieSkinTime = new Dictionary<ChaControl, float>();
		initialSkinEffectApplied = new HashSet<ChaControl>();
		nextKissEffectTime = new Dictionary<ChaControl, float>();
		guestSkinEffectCtrlCache = new Dictionary<ChaControl, Component>();
		wasGuestInFinishSEff = new Dictionary<ChaControl, bool>();
		nextSkinEffectTick = 0f;
		tSkinEffectCtrl = null;
		skinEffectTypeSearched = false;
		guestSEAudioSources = new Dictionary<ChaControl, AudioSource>();
		seInsertWeakClips = new List<AudioClip>();
		seInsertStrongClips = new List<AudioClip>();
		seInsertSpurtClips = new List<AudioClip>();
		lastAnimPhase = new Dictionary<ChaControl, float>();
		wasGuestInFinish = new Dictionary<ChaControl, bool>();
		seFinishClip = null;
		minPistonDist = new Dictionary<ChaControl, float>();
		maxPistonDist = new Dictionary<ChaControl, float>();
		lastPlayedSEClip = new Dictionary<ChaControl, AudioClip>();
		seClipsIndexed = false;
		seInsertClips = new List<AudioClip>();
		seOralClips = new List<AudioClip>();
		seServiceClips = new List<AudioClip>();
		prevPistonDist = new Dictionary<ChaControl, float>();
		wasPushingIn = new Dictionary<ChaControl, bool>();
		nextGuestSETime = new Dictionary<ChaControl, float>();
		guestServiceTargets = new Dictionary<ChaControl, Transform>();
		genitalBoneCache = new Dictionary<ChaControl, Transform[]>();
		danTipBoneCache = new Dictionary<ChaControl, Transform>();
		voicePoolCache = new Dictionary<int, Dictionary<string, List<KeyValuePair<string, string>>>>();
		nextGuestVoiceTime = new Dictionary<ChaControl, float>();
		recentGuestClips = new Queue<string>();
		hashOLoop = Animator.StringToHash("OLoop");
		hashAWLoop = Animator.StringToHash("A_WLoop");
		hashASLoop = Animator.StringToHash("A_SLoop");
		hashAOLoop = Animator.StringToHash("A_OLoop");
		guestAudioSources = new Dictionary<ChaControl, AudioSource>();
		recentPlayedClips = new Dictionary<ChaControl, Queue<AudioClip>>();
		hashWLoop = Animator.StringToHash("WLoop");
		hashSLoop = Animator.StringToHash("SLoop");
		loadingPersonalities = new HashSet<int>();
		nextVoicePlayTime = new Dictionary<ChaControl, float>();
		wasInFinishState = new Dictionary<ChaControl, bool>();
		danRootBoneCache = new Dictionary<ChaControl, Transform>();
		tempSyncFemales = new List<ChaControl>();
		tempSyncMales = new List<ChaControl>();
		hashIdle = Animator.StringToHash("Idle");
		hashFinish = Animator.StringToHash("Finish");
		hashOrgasm = Animator.StringToHash("Orgasm");
		hashShasei = Animator.StringToHash("Shasei");
		animSpeedParamCache = new Dictionary<Animator, string>();
		tempGuestList = new List<ChaControl>();
		appliedSpeedMap = new Dictionary<Animator, float>();
		guestTargetSpeedMap = new Dictionary<ChaControl, float>();
		guestSpeedChangeTimers = new Dictionary<ChaControl, float>();
		actionStartTimes = new Dictionary<object, float>();
		heldFinishAlive.Clear();
		registeredMales = new List<ChaControl>();
		registeredFemales = new List<ChaControl>();
		guestPairs = new Dictionary<ChaControl, GuestPairState>();
		femaleToPairMap = new Dictionary<ChaControl, GuestPairState>();
		maleColliderTimers = new Dictionary<ChaControl, float>();
		disabledCollidersByMale = new Dictionary<ChaControl, List<Behaviour>>();
		tempMaleKeys = new List<ChaControl>();
		RestoreAllGuestMouths();
		guestMouthTargets = new Dictionary<ChaControl, float>();
		fbsToGuestMap = new Dictionary<FaceBlendShape, ChaControl>();
		recentAnimNames = new Queue<string>();
		disabledBreastBones = new Dictionary<ChaControl, List<Behaviour>>();
		isInternalCall = false;
		voiceSamples = new float[64];
		tempSpurtChars = new HashSet<ChaControl>();
		actionActorCache = new Dictionary<object, ChaControl[]>();
		lastSyncTime = -999f;
	}

	private static bool GuardGuestLookAtRelease_Prefix(int maleNum)
	{
		if (isGuestPosePaused && !isInternalCall)
		{
			return false;
		}
		if (!isInternalCall && guestPairs.Count > 0)
		{
			foreach (GuestPairState value in guestPairs.Values)
			{
				if (value != null && value.maleIdx == maleNum)
				{
					return false;
				}
			}
			return true;
		}
		return true;
	}

	private static void SyncAllCharacters(ChaControl guestMale, ChaControl guestFemale, bool forceReinit = false)
	{
		if (cachedHSceneProc == null)
		{
			cachedHSceneProc = FindHSceneObject();
		}
		Component hSceneProc = cachedHSceneProc;
		Traverse traverse = ((hSceneProc != null) ? Traverse.Create(hSceneProc) : null);
		List<ChaControl> list = new List<ChaControl>();
		List<ChaControl> list2 = new List<ChaControl>();
		if (traverse != null)
		{
			List<ChaControl> value = traverse.Field("lstFemale").GetValue<List<ChaControl>>();
			if (value != null)
			{
				foreach (ChaControl item in value)
				{
					if (item != null && !list.Contains(item))
					{
						list.Add(item);
					}
				}
			}
			ChaControl value2 = traverse.Field("male").GetValue<ChaControl>();
			if (value2 != null && !list2.Contains(value2))
			{
				list2.Add(value2);
			}
			ChaControl value3 = traverse.Field("male1").GetValue<ChaControl>();
			if (value3 != null && !list2.Contains(value3))
			{
				list2.Add(value3);
			}
		}
		object dealerObj = KsApi.Dealer();
		if (dealerObj != null)
		{
			IList value4 = Traverse.Create(dealerObj).Property("ChaCoresInH").GetValue<IList>();
			if (value4 != null)
			{
				foreach (object item2 in value4)
				{
					if (item2 == null)
					{
						continue;
					}
					Traverse traverse2 = Traverse.Create(item2);
					ChaControl value5 = traverse2.Property("Cha").GetValue<ChaControl>();
					int value6 = traverse2.Property("Sex").GetValue<int>();
					if (value5 != null)
					{
						if (value6 == 0 && !list2.Contains(value5))
						{
							list2.Add(value5);
						}
						else if (value6 != 0 && !list.Contains(value5))
						{
							list.Add(value5);
						}
					}
				}
			}
		}
		ChaControl[] array = UnityEngine.Object.FindObjectsOfType<ChaControl>();
		foreach (ChaControl chaControl in array)
		{
			if (chaControl != null && chaControl.loadEnd && chaControl.gameObject.activeInHierarchy)
			{
				if (chaControl.sex == 0 && !list2.Contains(chaControl))
				{
					list2.Add(chaControl);
				}
				else if (chaControl.sex == 1 && !list.Contains(chaControl))
				{
					list.Add(chaControl);
				}
			}
		}
		if (guestMale != null && !list2.Contains(guestMale))
		{
			list2.Add(guestMale);
		}
		if (guestFemale != null && !list.Contains(guestFemale))
		{
			list.Add(guestFemale);
		}
		if (list2.Count == 0 || list.Count == 0)
		{
			return;
		}
		bool flag = list2.Count != registeredMales.Count || list.Count != registeredFemales.Count;
		if (!flag)
		{
			for (int j = 0; j < list2.Count; j++)
			{
				if (list2[j] != registeredMales[j])
				{
					flag = true;
					break;
				}
			}
		}
		if (!flag)
		{
			for (int k = 0; k < list.Count; k++)
			{
				if (list[k] != registeredFemales[k])
				{
					flag = true;
					break;
				}
			}
		}
		if (!flag && !forceReinit)
		{
			return;
		}
		registeredMales = list2;
		registeredFemales = list;
		foreach (GuestPairState value7 in guestPairs.Values)
		{
			if (value7 != null)
			{
				value7.maleIdx = registeredMales.IndexOf(value7.male);
				value7.femaleIdx = registeredFemales.IndexOf(value7.partner);
			}
		}
		isInternalCall = true;
		try
		{
			MethodInfo methodInfo = mPopulateDanOptionsList;
			IList list3 = (IList)((methodInfo != null) ? methodInfo.Invoke(null, null) : null);
			if (list3 != null && list3.Count > 0)
			{
				while (list3.Count < list2.Count)
				{
					list3.Add(list3[0]);
				}
			}
			MethodInfo methodInfo2 = mPopulateCollisionOptionsList;
			IList list4 = (IList)((methodInfo2 != null) ? methodInfo2.Invoke(null, null) : null);
			if (list4 != null && list4.Count > 0)
			{
				while (list4.Count < list.Count)
				{
					list4.Add(list4[0]);
				}
			}
			if (list3 != null && list4 != null && mInitializeAgents != null)
			{
				mInitializeAgents.Invoke(null, new object[4] { list2, list, list3, list4 });
			}
			if (dSetBPBoneWeights != null)
			{
				foreach (ChaControl item3 in list2)
				{
					if (item3 != null)
					{
						dSetBPBoneWeights(item3, 1f);
					}
				}
				foreach (ChaControl item4 in list)
				{
					if (item4 != null)
					{
						dSetBPBoneWeights(item4, 1f);
					}
				}
			}
			Log.LogInfo($"Synced BP Characters: Males={list2.Count}, Females={list.Count}");
		}
		catch (Exception ex)
		{
			Log.LogError("SyncAllCharacters Error: " + ex.Message);
		}
		finally
		{
			isInternalCall = false;
		}
		BallBones.Apply(GuestMales());
	}

	private void LateUpdate()
	{
		if (!IsHSceneActive())
		{
			return;
		}
		if (!poseOffsetsLoaded)
		{
			LoadPoseOffsetsFromFile();
		}
		FreezeGuestActionsDuringPause();
		SpotProps.Update(activeGuestActions, cfgSpotProps != null && cfgSpotProps.Value && cfgSpotPoseMode != null && cfgSpotPoseMode.Value != SpotPoseMode.Off, IsMainSideFemale);
		if (customPenTargetCache == null)
		{
			customPenTargetCache = new Dictionary<Transform, Transform>();
		}
		if (cachedHCamCtrl == null && Camera.main != null)
		{
			cachedHCamCtrl = (Camera.main.GetComponent("CameraControl_Ver2") as MonoBehaviour) ?? Camera.main.GetComponent<BaseCameraControl>();
		}
		if (cachedHCamCtrl != null)
		{
			bool flag = false;
			if (showPoseEditorGui)
			{
				Vector2 point = new Vector2(Input.mousePosition.x, (float)Screen.height - Input.mousePosition.y);
				flag = poseEditorWindowRect.Contains(point) || isDraggingWindow || SpotProps.IsMouseOver(point);
			}
			if (flag)
			{
				if (cachedHCamCtrl.enabled)
				{
					cachedHCamCtrl.enabled = false;
					wasCamDisabledByGui = true;
				}
			}
			else if (wasCamDisabledByGui)
			{
				cachedHCamCtrl.enabled = true;
				wasCamDisabledByGui = false;
			}
		}
		if (!isGuestPosePaused && maleColliderTimers.Count > 0)
		{
			tempMaleKeys.Clear();
			foreach (ChaControl key in maleColliderTimers.Keys)
			{
				tempMaleKeys.Add(key);
			}
			for (int i = 0; i < tempMaleKeys.Count; i++)
			{
				ChaControl chaControl = tempMaleKeys[i];
				if (chaControl == null)
				{
					maleColliderTimers.Remove(chaControl);
					continue;
				}
				float num = maleColliderTimers[chaControl] - Time.deltaTime;
				if (num <= 0f)
				{
					maleColliderTimers.Remove(chaControl);
					RestoreMaleDanColliders(chaControl);
				}
				else
				{
					maleColliderTimers[chaControl] = num;
				}
			}
		}
		ChaControl mainFemaleCha = GetMainFemaleCha();
		int num2 = editMmfSlotMode;
		UpdateGuestPoseTracking(mainFemaleCha, num2);
		if (guestPairs.Count > 0 && dLookAtDanUpdate != null)
		{
			IList list = ((fDanAgents != null) ? (fDanAgents.GetValue(null) as IList) : null);
			ChaControl chaControl2 = ((registeredMales.Count > 0) ? registeredMales[0] : null);
			isInternalCall = true;
			try
			{
				foreach (GuestPairState value2 in guestPairs.Values)
				{
					if (value2 == null || !(value2.male != null) || !(value2.partner != null) || value2.maleIdx < 0 || value2.femaleIdx < 0)
					{
						continue;
					}
					Transform transform = value2.target;
					if (value2.targetMode == "Insert" || value2.targetMode == "Anal")
					{
						Transform[] cachedFemaleHoleBones = GetCachedFemaleHoleBones(value2.partner);
						if (cachedFemaleHoleBones != null && cachedFemaleHoleBones.Length >= 2)
						{
							Transform transform2 = cachedFemaleHoleBones.GetValue(0) as Transform;
							Transform transform3 = cachedFemaleHoleBones.GetValue(1) as Transform;
							Transform transform4 = ((value2.targetMode == "Anal") ? transform3 : transform2);
							if (transform4 != null)
							{
								transform = transform4;
								value2.target = transform4;
							}
						}
					}
					if (transform == null)
					{
						continue;
					}
					bool flag2 = false;
					int slotIndex = ((!(value2.targetMode == "Anal")) ? 1 : 2);
					foreach (GuestPairState value3 in guestPairs.Values)
					{
						if (value3 != null && value3 != value2 && value3.partner == value2.partner)
						{
							flag2 = true;
							if (value3.targetMode == "Insert" && value2.targetMode != "Insert")
							{
								slotIndex = 2;
							}
							else if (value2.targetMode == value3.targetMode && value2.maleIdx > value3.maleIdx)
							{
								slotIndex = 2;
							}
						}
					}
					if (!flag2 && mainFemaleCha != null && value2.partner == mainFemaleCha && chaControl2 != null && chaControl2 != value2.male && (chaControl2.transform.position - mainFemaleCha.transform.position).sqrMagnitude < 0.7225f)
					{
						flag2 = true;
						slotIndex = 2;
					}
					string basePoseKey = ExtractPoseBaseKey(value2.partner);
					string text = BuildFullPoseKeyWithStage(value2.partner, basePoseKey, flag2, slotIndex);
					if (!string.IsNullOrEmpty(text))
					{
						int slotIndex2 = ((num2 != 2) ? 1 : 2);
						string text2 = BuildFullPoseKeyWithStage(value2.partner, basePoseKey, flag2, slotIndex2);
						guestCurrentPoseKey.TryGetValue(value2.partner, out var value);
						if (value != text2 || lastSyncedSlotMode != num2)
						{
							guestCurrentPoseKey[value2.partner] = text2;
							lastSyncedSlotMode = num2;
							if (value2.partner != mainFemaleCha || string.IsNullOrEmpty(lastTrackedPoseKey))
							{
								lastTrackedPoseKey = text2;
								SyncEditorSlidersWithPose(text2);
							}
						}
					}
					PoseOffsetData livePoseOffset = GetLivePoseOffset(text);
					float num3 = 1f;
					Transform transform5 = transform;
					if (livePoseOffset != null)
					{
						ApplyPoseOffsetToMale(value2.male, value2.partner, livePoseOffset);
						num3 = livePoseOffset.penScale;
						transform5 = GetOffsetPenTarget(transform, value2.partner, livePoseOffset, slotIndex);
					}
					Transform maleDanRootBone = GetMaleDanRootBone(value2.male);
					if (maleDanRootBone != null)
					{
						maleDanRootBone.localPosition = Vector3.zero;
					}
					if (list != null && value2.maleIdx < list.Count && list[value2.maleIdx] != null && fReferenceTarget != null)
					{
						fReferenceTarget.SetValue(list[value2.maleIdx], transform5);
					}
					if (value2.targetMode == "Mouth")
					{
						float zScale = ((cfgOralPenisLengthScale != null) ? cfgOralPenisLengthScale.Value : 0.72f) * num3;
						ApplyGuestDanLengthScale(value2.male, zScale);
					}
					else if (value2.targetMode == "Anal")
					{
						ApplyGuestDanLengthScale(value2.male, 0.88f * num3);
					}
					else
					{
						ApplyGuestDanLengthScale(value2.male, num3);
					}
					dLookAtDanUpdate(transform5, value2.targetMode, isInsert: true, isAfter: true, value2.maleIdx, value2.femaleIdx, lookAt: true, constrain: true);
					if (value2.targetMode == "Mouth")
					{
						ClampGuestDanBones(value2.male, transform5, 0.015f);
					}
					else if (value2.targetMode == "Anal")
					{
						ClampGuestDanBones(value2.male, transform5, 0.042f * Mathf.Max(1f, num3));
					}
					else if (value2.targetMode == "Insert")
					{
						ClampGuestDanBones(value2.male, transform5, 0.048f * Mathf.Max(1f, num3));
					}
				}
			}
			catch (Exception ex)
			{
				Log.LogError("Guest LookAtDanUpdate Error: " + ex.ToString());
			}
			finally
			{
				isInternalCall = false;
			}
		}
		UpdateGuestGenitalOpenings();
		UpdateGuestActionSpeed();
		UpdateAllGuestMouths();
		UpdateGuestVoices();
		UpdateGuestActionSE();
		UpdateGuestSkinEffects();
		FlushSkinTextures();
		UpdateGuestActionDiagnostics();
	}

	/// <summary>口の上書きを解除し、ゲームが現在指定している開き具合に戻す。</summary>
	private static void ReleaseGuestMouth(ChaControl cha, string reason)
	{
		bool hadOverride = guestMouthOriginal.TryGetValue(cha, out var face);
		guestMouthOriginal.Remove(cha);
		bool hadTarget = guestMouthTargets.Remove(cha);
		if (!ReferenceEquals(face, null))
		{
			fbsToGuestMap.Remove(face);
		}
		if ((!hadOverride && !hadTarget) || cha == null)
		{
			return;
		}
		try
		{
			if (cha.mouthCtrl != null)
			{
				cha.mouthCtrl.OpenMin = 0f;
				cha.ChangeMouthOpenMax(cha.fileStatus.mouthOpenMax);
			}
		}
		catch (Exception ex)
		{
			Log?.LogDebug("口の開きの復元に失敗しました: " + ex.Message);
		}
		if (cfgGuestActionDiagnostics != null && cfgGuestActionDiagnostics.Value)
		{
			LogGuestDiag($"[Mouth] 口の上書き解除: {cha.name} 理由={reason}");
		}
	}

	private static void RestoreAllGuestMouths(string reason = "reset")
	{
		if (guestMouthOriginal.Count == 0)
		{
			return;
		}
		List<ChaControl> keys = new List<ChaControl>(guestMouthOriginal.Keys);
		for (int i = 0; i < keys.Count; i++)
		{
			ReleaseGuestMouth(keys[i], reason);
		}
	}

	private static void SetGuestMouthOpen(ChaControl cha, float openValue, string reason = null)
	{
		if (!IsHSceneFemalesReady() || !IsConfirmedGuestFemale(cha) || cha.mouthCtrl == null)
		{
			return;
		}
		bool firstOverride = !guestMouthOriginal.TryGetValue(cha, out var previousFace);
		FaceBlendShape face = cha.fbsCtrl;
		if (!ReferenceEquals(previousFace, null) && !ReferenceEquals(previousFace, face))
		{
			fbsToGuestMap.Remove(previousFace);
		}
		guestMouthOriginal[cha] = face;
		guestMouthTargets[cha] = openValue;
		if (face != null)
		{
			fbsToGuestMap[face] = cha;
		}
		ApplyGuestMouthOpenDirect(cha, openValue);
		if (firstOverride && cfgGuestActionDiagnostics != null && cfgGuestActionDiagnostics.Value)
		{
			reason = reason ?? (femaleToPairMap.ContainsKey(cha) ? "pair" : "action");
			bool inSceneFemales = GetHSceneFemales()?.Contains(cha) == true;
			LogGuestDiag($"[Mouth] 口の上書き開始: {cha.name} 理由={reason} lstFemale内={inSceneFemales} 主役={ChaTag(GetMainFemaleCha())}");
		}
	}

	private static bool GenitalBoy_UpdateLookAt_Prefix(object __instance)
	{
		ChaControl mainBoyCha = GetMainBoyCha();
		ChaControl boyCha = KsApi.BoyCha(__instance);
		if (boyCha != null && boyCha != mainBoyCha)
		{
			return !guestPairs.ContainsKey(boyCha);
		}
		return true;
	}

	private static void ApplyGuestMouthOpenDirect(ChaControl cha, float openValue)
	{
		if (cha != null && cha.mouthCtrl != null)
		{
			cha.mouthCtrl.OpenMin = openValue;
			cha.mouthCtrl.OpenMax = openValue;
			if (openValue > 0.1f)
			{
				cha.ChangeMouthPtn(1);
			}
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(FaceBlendShape), "LateUpdate")]
	private static void FaceBlendShape_LateUpdate_Postfix(FaceBlendShape __instance)
	{
		if (__instance == null || !fbsToGuestMap.TryGetValue(__instance, out var cha) || !guestMouthTargets.TryGetValue(cha, out var openValue))
		{
			return;
		}
		if (!IsHSceneFemalesReady())
		{
			ReleaseGuestMouth(cha, "scene-not-ready");
		}
		else if (!IsConfirmedGuestFemale(cha))
		{
			ReleaseGuestMouth(cha, IsMainSideFemale(cha) ? "main-side" : "not-guest");
		}
		else if (openValue > 0.01f)
		{
			ApplyGuestMouthOpenDirect(cha, openValue);
		}
	}

	private void Start()
	{
		if (!cfgDisableTrackingCamera.Value)
		{
			return;
		}
		try
		{
			Harmony harmony = new Harmony("custom.kks.ksplug.bp.guestbridge.cam");
			MethodInfo method = AccessTools.Method(typeof(KsPlugBPGuestBridge), "SkipMethodPrefix");
			int num = 0;
			Type type = AccessTools.TypeByName("KKS_TrackingCamera.TCameraBase");
			if (type != null)
			{
				MethodInfo methodInfo = AccessTools.Method(type, "Toggle");
				if (methodInfo != null)
				{
					harmony.Patch(methodInfo, new HarmonyMethod(method));
					num++;
				}
			}
			Type type2 = AccessTools.TypeByName("KKS_TrackingCamera.TCamera");
			if (type2 != null)
			{
				MethodInfo methodInfo2 = AccessTools.Method(type2, "Start");
				if (methodInfo2 != null)
				{
					harmony.Patch(methodInfo2, new HarmonyMethod(method));
					num++;
				}
			}
			if (num > 0)
			{
				Log.LogInfo($"Disabled {num} KKS_TrackingCamera entry points (Clothes/Light settings kept).");
			}
		}
		catch (Exception ex)
		{
			Log.LogWarning("TrackingCamera patch skipped: " + ex.Message);
		}
	}

	private static bool SkipMethodPrefix()
	{
		return false;
	}

	private static void ReleaseGuestPair(ChaControl maleCha)
	{
		if (maleCha == null)
		{
			return;
		}
		if (guestPairs.TryGetValue(maleCha, out var value))
		{
			if (value.maleIdx >= 0 && dLookAtDanRelease != null)
			{
				isInternalCall = true;
				try
				{
					dLookAtDanRelease(value.maleIdx, Mathf.Max(0, value.femaleIdx), isAfter: false);
				}
				finally
				{
					isInternalCall = false;
				}
			}
			if (value.partner != null)
			{
				femaleToPairMap.Remove(value.partner);
			}
			guestPairs.Remove(maleCha);
		}
		RestoreMaleDanColliders(maleCha);
		maleColliderTimers.Remove(maleCha);
	}

	private static void DisableMaleDanColliders(ChaControl male, float duration)
	{
		if (male == null)
		{
			return;
		}
		if (!disabledCollidersByMale.TryGetValue(male, out var value))
		{
			value = new List<Behaviour>();
			Behaviour[] componentsInChildren = male.GetComponentsInChildren<Behaviour>(includeInactive: true);
			foreach (Behaviour behaviour in componentsInChildren)
			{
				if (behaviour != null && behaviour.name.ToLower().Contains("dan") && behaviour.GetType().Name.Contains("DynamicBoneCollider"))
				{
					value.Add(behaviour);
				}
			}
			disabledCollidersByMale[male] = value;
		}
		for (int j = 0; j < value.Count; j++)
		{
			if (value[j] != null && value[j].enabled)
			{
				value[j].enabled = false;
			}
		}
		maleColliderTimers[male] = duration;
	}

	private static void RestoreMaleDanColliders(ChaControl male)
	{
		if (!(male != null) || !disabledCollidersByMale.TryGetValue(male, out var value) || value == null)
		{
			return;
		}
		for (int i = 0; i < value.Count; i++)
		{
			if (value[i] != null && !value[i].enabled)
			{
				value[i].enabled = true;
			}
		}
	}

	private static void RestoreAllDanColliders()
	{
		foreach (List<Behaviour> value in disabledCollidersByMale.Values)
		{
			if (value == null)
			{
				continue;
			}
			for (int i = 0; i < value.Count; i++)
			{
				if (value[i] != null)
				{
					value[i].enabled = true;
				}
			}
		}
		disabledCollidersByMale.Clear();
	}

	private static void UpdateAllGuestMouths()
	{
		if (!IsHSceneFemalesReady())
		{
			RestoreAllGuestMouths("scene-not-ready");
			return;
		}
		if (registeredFemales.Count <= 1)
		{
			RestoreAllGuestMouths();
			return;
		}
		if (((uint)Time.frameCount & (true ? 1u : 0u)) != 0)
		{
			return;
		}
		for (int i = 0; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (ReferenceEquals(chaControl, null))
			{
				continue;
			}
			if (!IsConfirmedGuestFemale(chaControl))
			{
				if (guestMouthOriginal.ContainsKey(chaControl) || guestMouthTargets.ContainsKey(chaControl))
				{
					ReleaseGuestMouth(chaControl, IsMainSideFemale(chaControl) ? "main-side" : "not-guest");
				}
				continue;
			}
			if (femaleToPairMap.TryGetValue(chaControl, out var value) && value != null && value.targetMode == "Mouth")
			{
				SetGuestMouthOpen(chaControl, cfgOralMouthOpen.Value, "oral");
				continue;
			}
			AudioSource asVoice = chaControl.asVoice;
			if (asVoice != null && asVoice.isPlaying)
			{
				asVoice.GetOutputData(voiceSamples, 0);
				float num = 0f;
				for (int j = 0; j < voiceSamples.Length; j++)
				{
					num += Mathf.Abs(voiceSamples[j]);
				}
				float num2 = num / (float)voiceSamples.Length;
				float openValue = ((num2 > 0.002f) ? Mathf.Clamp(num2 * cfgLipSyncMultiplier.Value, 0.3f, 1f) : 0f);
				SetGuestMouthOpen(chaControl, openValue, "voice");
			}
			else
			{
				SetGuestMouthOpen(chaControl, 0f);
			}
		}
	}

	private static void OnBPReload_Postfix()
	{
		if (guestPairs.Count > 0)
		{
			SyncAllCharacters(null, null, forceReinit: true);
		}
	}

	private static void Piston_IE_Insert_Prefix(object __instance)
	{
		TrackGuestAction_Prefix(__instance);
		MonoBehaviour monoBehaviour = __instance as MonoBehaviour;
		if (monoBehaviour != null)
		{
			monoBehaviour.StartCoroutine(AdjustAnalChanceRoutine(__instance));
		}
	}

	private static IEnumerator AdjustAnalChanceRoutine(object pistonInstance)
	{
		yield return new WaitForSeconds(2.1f);
		Traverse traverse = Traverse.Create(pistonInstance);
		float value = cfgAnalRate.Value;
		if (value < 0f)
		{
			yield break;
		}
		bool value2 = Traverse.Create(traverse.Property("Anim").GetValue()).Field("hasAnal").GetValue<bool>();
		bool value3 = traverse.Field("anal").GetValue<bool>();
		if (!value2 || value <= 0f)
		{
			if (value3)
			{
				traverse.Field("anal").SetValue(false);
				Log.LogInfo($"[BP Bridge] Anal overridden to Vaginal ({value}% rule).");
			}
			yield break;
		}
		bool flag = value >= 100f || UnityEngine.Random.Range(0f, 100f) < value;
		if (value3 != flag)
		{
			traverse.Field("anal").SetValue(flag);
			Log.LogInfo(string.Format("[BP Bridge] Anal overridden to {0} ({1}% rule).", flag ? "Anal" : "Vaginal", value));
		}
	}

	private static object PickRandom(IList list)
	{
		if (list == null || list.Count == 0)
		{
			return null;
		}
		return list[UnityEngine.Random.Range(0, list.Count)];
	}

	/// <summary>Piston → Service に切り替えてよいか（1.3.3）。机・椅子・壁などの Bind 中は、その範囲に口の奉仕の体位があるときだけ。無ければ Piston のまま体位を変える。</summary>
	private static bool CanSwitchToService(object action)
	{
		string family = KsApi.BindFamilyName(action);
		if (family.Length == 0)
		{
			return true;
		}
		int count = KsApi.ServiceMouthCount(family);
		if (count == 0)
		{
			Log.LogInfo("[BP Bridge] Bind 中（" + family + "）に使える奉仕の体位が無いため、Piston のまま続けます。");
			return false;
		}
		return true;
	}

	private static bool Piston_FinishMoveNext_Prefix(object __instance, ref bool __result)
	{
		Traverse traverse = Traverse.Create(__instance);
		int value = traverse.Field("<>1__state").GetValue<int>();
		object value2 = traverse.Field("<>4__this").GetValue();
		if (value >= 1 && KsApi.IsAlive(value2) && traverse.Field("<>2__current").GetValue() is WaitForEndOfFrame)
		{
			traverse.Field("<>1__state").SetValue(-1);
			LogGuestDiag("Piston の絶頂が最後まで完了: " + DescribeGuestAction(value2));
			KsApi.SetExcitation(value2, 0f);
			Traverse traverse2 = Traverse.Create(value2);
			traverse2.Field("inFinish").SetValue(false);
			object animObj = KsApi.Anim(value2);
			object partner1 = KsApi.Partner1(value2);
			if (cfgEnableGuestSkinEffects != null && cfgEnableGuestSkinEffects.Value && partner1 != null && KsApi.Ai(partner1) != null)
			{
				ChaControl cha = KsApi.PartnerCha(value2);
				if (cha != null && cha != GetMainFemaleCha())
				{
					bool flag = (traverse2.Field("anal").FieldExists() && traverse2.Field("anal").GetValue<bool>()) || (traverse2.Property("Anal").PropertyExists() && traverse2.Property("Anal").GetValue<bool>());
					if (!flag && animObj != null)
					{
						Traverse traverse3 = Traverse.Create(animObj);
						if ((traverse3.Field("anal").FieldExists() && traverse3.Field("anal").GetValue<bool>()) || (traverse3.Property("Anal").PropertyExists() && traverse3.Property("Anal").GetValue<bool>()))
						{
							flag = true;
						}
						else
						{
							string text = animObj.ToString().ToLower();
							if (text.Contains("anal") || text.Contains("ana") || text.Contains("_a_") || text.Contains("アナル"))
							{
								flag = true;
							}
						}
					}
					if (!flag && femaleToPairMap.TryGetValue(cha, out var value3) && value3 != null && (value3.targetMode == "Anal" || (!string.IsNullOrEmpty(value3.lastTargetString) && value3.lastTargetString.ToLower().Contains("ana"))))
					{
						flag = true;
					}
					if (!flag && cha.animBody != null)
					{
						AnimatorClipInfo[] currentAnimatorClipInfo = cha.animBody.GetCurrentAnimatorClipInfo(0);
						if (currentAnimatorClipInfo != null && currentAnimatorClipInfo.Length != 0 && currentAnimatorClipInfo[0].clip != null)
						{
							string text2 = currentAnimatorClipInfo[0].clip.name.ToLower();
							if (text2.Contains("ana") || text2.Contains("_a_") || text2.Contains("_a0") || text2.Contains("_a1") || text2.Contains("_a2"))
							{
								flag = true;
							}
						}
					}
					TriggerGuestCreampieSkinEffect(cha, flag);
				}
			}
			if (BuddyRotation.TryStart(value2, "Piston"))
			{
				__result = false;
				return false;
			}
			bool startByUser = KsApi.StartByUser(value2);
			int loops = KsApi.Loops(value2);
			if (!startByUser && loops <= 0)
			{
				KsApi.DetachPartners(value2);
			}
			else
			{
				if (!startByUser && loops > 0)
				{
					KsApi.SetLoops(value2, Mathf.Max(loops - 1, 0));
				}
				if (partner1 != null && UnityEngine.Random.Range(0f, 100f) < cfgPistonToServiceRate.Value && CanSwitchToService(value2))
				{
					Log.LogInfo("[BP Bridge] Switching Piston -> Service.");
					KsApi.StartRelationKeepBind(value2, "Serv");
				}
				else
				{
					IList value4 = BuildRandomPosePool(value2, traverse2.Field("availableAll").GetValue() as IList);
					if (value4 != null && value4.Count > 1)
					{
						string text3 = ((animObj != null) ? (animObj.ToString() + "_" + animObj.GetHashCode()) : "");
						if (!string.IsNullOrEmpty(text3) && !recentAnimNames.Contains(text3))
						{
							recentAnimNames.Enqueue(text3);
							while (recentAnimNames.Count > Mathf.Min(4, value4.Count - 1))
							{
								recentAnimNames.Dequeue();
							}
						}
						List<object> list = new List<object>();
						for (int i = 0; i < value4.Count; i++)
						{
							if (value4[i] != null && value4[i] != animObj)
							{
								string item = value4[i].ToString() + "_" + value4[i].GetHashCode();
								if (!recentAnimNames.Contains(item))
								{
									list.Add(value4[i]);
								}
							}
						}
						object animInfo = ((list.Count > 0) ? PickRandom(list) : PickRandom(value4));
						Log.LogInfo($"[BP Bridge] Changing Piston animation randomly (Pool={value4.Count}, Candidates={list.Count}).");
						if (animInfo != null && animInfo != animObj)
						{
							traverse2.Method("ChangeAnimation", animInfo).GetValue();
						}
					}
					IEnumerator value5 = traverse2.Method("IE_Insert", -1f).GetValue<IEnumerator>();
					MonoBehaviour owner = value2 as MonoBehaviour;
					if (value5 != null && owner != null)
					{
						owner.StartCoroutine(value5);
					}
				}
			}
			__result = false;
			return false;
		}
		return true;
	}

	private static bool Service_FinishMoveNext_Prefix(object __instance, ref bool __result)
	{
		Traverse traverse = Traverse.Create(__instance);
		int value = traverse.Field("<>1__state").GetValue<int>();
		object value2 = traverse.Field("<>4__this").GetValue();
		if (value >= 1 && KsApi.IsAlive(value2) && traverse.Field("<>2__current").GetValue() is WaitForEndOfFrame)
		{
			traverse.Field("<>1__state").SetValue(-1);
			LogGuestDiag("Service の終了が最後まで完了: " + DescribeGuestAction(value2));
			KsApi.SetExcitation(value2, 0f);
			Traverse.Create(value2).Field("inFinish").SetValue(false);
			if (BuddyRotation.TryStart(value2, "Service"))
			{
				__result = false;
				return false;
			}
			bool startByUser = KsApi.StartByUser(value2);
			int loops = KsApi.Loops(value2);
			object partner1 = KsApi.Partner1(value2);
			if (!startByUser && loops <= 0)
			{
				KsApi.DetachPartners(value2);
			}
			else
			{
				if (!startByUser && loops > 0)
				{
					KsApi.SetLoops(value2, Mathf.Max(loops - 1, 0));
				}
				if (partner1 != null && UnityEngine.Random.Range(0f, 100f) < cfgServiceToPistonRate.Value)
				{
					Log.LogInfo("[BP Bridge] Switching Service -> Piston.");
					KsApi.StartRelationKeepBind(value2, "Piston");
				}
				else if (partner1 != null)
				{
					Log.LogInfo("[BP Bridge] Restarting Service safely via IE_StartGuestsRelation.");
					KsApi.StartRelationKeepBind(value2, "Serv");
				}
			}
			__result = false;
			return false;
		}
		return true;
	}

	/// <summary>3P の IE_Finish の最後の yield か。状態番号ではなく、最後の yield（WaitForEndOfFrame）で判定する（ksPlug の版で番号が変わっても動く）。</summary>
	private static bool IsFinalFinishStep(object enumerator, out object action)
	{
		action = null;
		Traverse traverse = Traverse.Create(enumerator);
		if (traverse.Field("<>1__state").GetValue<int>() < 1)
		{
			return false;
		}
		if (!(traverse.Field("<>2__current").GetValue() is WaitForEndOfFrame))
		{
			return false;
		}
		action = traverse.Field("<>4__this").GetValue();
		return KsApi.IsAlive(action);
	}

	private static bool Piston3P_FinishMoveNext_Prefix(object __instance, ref bool __result)
	{
		return ThreePFinish(__instance, ref __result, "Piston3P");
	}

	private static bool Service3P_FinishMoveNext_Prefix(object __instance, ref bool __result)
	{
		return ThreePFinish(__instance, ref __result, "Service3P");
	}

	/// <summary>3P の絶頂が最後まで終わったとき。中出しのエフェクトを足し、移行が有効なら次の行為へ。無効・不成立なら ksPlug の元の末尾に任せる。</summary>
	private static bool ThreePFinish(object enumerator, ref bool result, string kind)
	{
		if (!IsFinalFinishStep(enumerator, out var action))
		{
			return true;
		}
		LogGuestDiag(kind + " の絶頂が最後まで完了: " + DescribeGuestAction(action));
		try
		{
			ApplyThreePCreampie(action);
		}
		catch (Exception ex)
		{
			Log.LogWarning("[BP Bridge] 3P の中出しエフェクトで例外: " + ex.Message);
		}
		if (BuddyRotation.TryStart(action, kind))
		{
			Traverse.Create(enumerator).Field("<>1__state").SetValue(-1);
			Traverse.Create(action).Field("inFinish").SetValue(false);
			result = false;
			return false;
		}
		return true;
	}

	/// <summary>3P の中出し: ksPlug が汁を付ける側（体位名に sw を含めば相手2、そうでなければ相手1）の女性に、肌エフェクトを足す。</summary>
	private static void ApplyThreePCreampie(object action)
	{
		if (cfgEnableGuestSkinEffects == null || !cfgEnableGuestSkinEffects.Value)
		{
			return;
		}
		object animObj = KsApi.Anim(action);
		string plugName = string.Empty;
		if (animObj != null)
		{
			Traverse traverse = Traverse.Create(animObj);
			plugName = ((traverse.Property("plugName").GetValue() ?? traverse.Field("plugName").GetValue()) as string) ?? string.Empty;
		}
		ChaControl chaControl = KsApi.Cha(plugName.Contains("sw") ? KsApi.Partner2(action) : KsApi.Partner1(action));
		if (chaControl != null && !IsMainSideFemale(chaControl))
		{
			TriggerGuestCreampieSkinEffect(chaControl, isAnal: false);
		}
	}

	/// <summary>MMF（PistonMultiMales）の絶頂が最後まで終わったとき（1.3.1）。中出しのエフェクトを足し、設定が有効なら体位を選び直してから、ksPlug の元の末尾（次の挿入・離脱）に任せる。</summary>
	private static bool PistonMultiMales_FinishMoveNext_Prefix(object __instance, ref bool __result)
	{
		if (!IsFinalFinishStep(__instance, out var action))
		{
			return true;
		}
		LogGuestDiag("PistonMultiMales の絶頂が最後まで完了: " + DescribeGuestAction(action));
		try
		{
			if (cfgEnableGuestSkinEffects != null && cfgEnableGuestSkinEffects.Value)
			{
				ChaControl chaControl = KsApi.PartnerCha(action);
				if (chaControl != null && !IsMainSideFemale(chaControl))
				{
					TriggerGuestCreampieSkinEffect(chaControl, isAnal: false);
				}
			}
			if (cfgMmfRandomPose != null && cfgMmfRandomPose.Value && (KsApi.StartByUser(action) || KsApi.Loops(action) > 0))
			{
				ChangeRandomMmfPose(action);
			}
		}
		catch (Exception ex)
		{
			Log.LogWarning("[BP Bridge] MMF の絶頂後の処理で例外: " + ex.Message);
		}
		return true;
	}

	/// <summary>MMF の体位を、今の体位と直近の数回を避けてランダムに選び直す。ksPlug の末尾が続けて IE_Insert を始める。</summary>
	private static void ChangeRandomMmfPose(object action)
	{
		System.Collections.IList list = KsApi.PoseList(action);
		if (list == null || list.Count < 2)
		{
			return;
		}
		object current = KsApi.Anim(action);
		List<object> fresh = new List<object>();
		List<object> others = new List<object>();
		for (int i = 0; i < list.Count; i++)
		{
			object item = list[i];
			if (item != null && item != current)
			{
				others.Add(item);
				if (!recentMmfPoses.Contains(item))
				{
					fresh.Add(item);
				}
			}
		}
		List<object> pool = ((fresh.Count > 0) ? fresh : others);
		if (pool.Count == 0)
		{
			return;
		}
		object pick = pool[UnityEngine.Random.Range(0, pool.Count)];
		if (current != null && !recentMmfPoses.Contains(current))
		{
			recentMmfPoses.Enqueue(current);
		}
		while (recentMmfPoses.Count > Mathf.Max(1, Mathf.Min(4, list.Count - 1)))
		{
			recentMmfPoses.Dequeue();
		}
		if (!KsApi.ChangeAnimation(action, pick))
		{
			return;
		}
		poseBaseKeyCache.Clear();
		ChaControl chaControl = KsApi.PartnerCha(action);
		if (chaControl != null && femaleToPairMap.TryGetValue(chaControl, out var value) && value != null)
		{
			value.lastSetupTime = 0f;
		}
		if (cfgColliderDisableSeconds != null && cfgColliderDisableSeconds.Value > 0f)
		{
			ChaControl male = KsApi.Cha(action);
			if (male != null)
			{
				DisableMaleDanColliders(male, cfgColliderDisableSeconds.Value);
			}
			ChaControl male2 = KsApi.Cha(KsApi.Partner2(action));
			if (male2 != null)
			{
				DisableMaleDanColliders(male2, cfgColliderDisableSeconds.Value);
			}
		}
	}

	private static void PatchMmfFinish(Harmony harmony)
	{
		Type type = KsApi.Find("HSession.GuestActions.PistonMultiMales");
		if (type == null)
		{
			return;
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(type, "IE_Finish");
			MethodInfo methodInfo2 = ((methodInfo != null) ? AccessTools.EnumeratorMoveNext(methodInfo) : null);
			if (methodInfo2 != null)
			{
				harmony.Patch(methodInfo2, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "PistonMultiMales_FinishMoveNext_Prefix"));
			}
		}
		catch (Exception ex)
		{
			Log.LogWarning("[KsApi] MMF へのパッチに失敗しました（MMF の機能は無効）: " + ex.Message);
		}
	}

	/// <summary>肌エフェクトの値を変えた女性のテクスチャを、まとめて 1 回だけ更新する（1.3.1。値の変更だけでは見た目が変わらない環境があるため）。</summary>
	private static void FlushSkinTextures()
	{
		if (skinDirty.Count == 0)
		{
			return;
		}
		foreach (Component item in skinDirty)
		{
			if (item == null)
			{
				continue;
			}
			try
			{
				Type type = item.GetType();
				if (!skinRefreshMethods.TryGetValue(type, out var value))
				{
					value = AccessTools.Method(type, "UpdateAllTextures") ?? AccessTools.Method(type, "UpdateTextures") ?? AccessTools.Method(type, "ApplyTextures");
					skinRefreshMethods[type] = value;
				}
				if (value != null)
				{
					value.Invoke(item, (value.GetParameters().Length == 0) ? null : new object[1] { true });
				}
			}
			catch (Exception)
			{
			}
		}
		skinDirty.Clear();
	}

	private static void PatchThreePAction(Harmony harmony, string relativeTypeName, string startMethod, string finishPrefix)
	{
		Type type = KsApi.Find(relativeTypeName);
		if (type == null)
		{
			return;
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(type, startMethod);
			if (methodInfo != null)
			{
				harmony.Patch(methodInfo, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "TrackGuestAction_Prefix"));
			}
			MethodInfo methodInfo2 = AccessTools.Method(type, "IE_Finish");
			if (methodInfo2 != null)
			{
				harmony.Patch(methodInfo2, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "DelayGuestFinish_Prefix"));
				MethodInfo methodInfo3 = AccessTools.EnumeratorMoveNext(methodInfo2);
				if (methodInfo3 != null)
				{
					harmony.Patch(methodInfo3, new HarmonyMethod(typeof(KsPlugBPGuestBridge), finishPrefix));
				}
			}
		}
		catch (Exception ex)
		{
			Log.LogWarning("[KsApi] " + type.FullName + " へのパッチに失敗しました（3P の機能は無効）: " + ex.Message);
		}
	}

	internal static ManualLogSource LogSource
	{
		get
		{
			return Log;
		}
	}

	internal static float PistonToServiceRate
	{
		get
		{
			return (cfgPistonToServiceRate != null) ? cfgPistonToServiceRate.Value : 10f;
		}
	}

	internal static float ServiceToPistonRate
	{
		get
		{
			return (cfgServiceToPistonRate != null) ? cfgServiceToPistonRate.Value : 90f;
		}
	}

	/// <summary>移行の配置の判断に使う、シーンにいる全員（登録済みの男女と、行動中の招待キャラ）。</summary>
	internal static List<ChaControl> Occupants()
	{
		List<ChaControl> list = new List<ChaControl>();
		for (int i = 0; i < registeredMales.Count; i++)
		{
			if (registeredMales[i] != null && !list.Contains(registeredMales[i]))
			{
				list.Add(registeredMales[i]);
			}
		}
		for (int j = 0; j < registeredFemales.Count; j++)
		{
			if (registeredFemales[j] != null && !list.Contains(registeredFemales[j]))
			{
				list.Add(registeredFemales[j]);
			}
		}
		foreach (ChaControl key in guestActiveActionMap.Keys)
		{
			if (key != null && !list.Contains(key))
			{
				list.Add(key);
			}
		}
		return list;
	}

	/// <summary>招待キャラの男性（登録済みの男性から主役の男を除いたもの）。</summary>
	internal static List<ChaControl> GuestMales()
	{
		List<ChaControl> list = new List<ChaControl>();
		ChaControl mainBoyCha = GetMainBoyCha();
		for (int i = 0; i < registeredMales.Count; i++)
		{
			ChaControl chaControl = registeredMales[i];
			if (chaControl != null && chaControl != mainBoyCha && (i > 0 || mainBoyCha == null))
			{
				list.Add(chaControl);
			}
		}
		return list;
	}

	private static void SetGuestBreastPhysics(ChaControl female, bool enable)
	{
		if (female == null)
		{
			return;
		}
		if (!disabledBreastBones.TryGetValue(female, out var value))
		{
			if (enable)
			{
				return;
			}
			value = new List<Behaviour>();
			MonoBehaviour[] componentsInChildren = female.GetComponentsInChildren<MonoBehaviour>(includeInactive: true);
			foreach (MonoBehaviour monoBehaviour in componentsInChildren)
			{
				if (monoBehaviour != null && monoBehaviour.enabled)
				{
					string text = monoBehaviour.GetType().Name;
					string text2 = monoBehaviour.gameObject.name.ToLower();
					if ((text == "DynamicBone_Ver02" || text == "DynamicBone") && (text2.Contains("bust") || text2.Contains("mune")))
					{
						value.Add(monoBehaviour);
					}
				}
			}
			disabledBreastBones[female] = value;
		}
		if (value == null || value.Count <= 0)
		{
			return;
		}
		bool flag = false;
		for (int j = 0; j < value.Count; j++)
		{
			Behaviour behaviour = value[j];
			if (behaviour != null && behaviour.enabled != enable)
			{
				behaviour.enabled = enable;
				flag = true;
			}
		}
		if (flag)
		{
			if (!enable)
			{
				Log.LogInfo($"[BP Bridge] Disabled {value.Count} breast physics components for Paizuri.");
			}
			else
			{
				Log.LogInfo("[BP Bridge] Restored breast physics components.");
			}
		}
	}

	/// <summary>3P の従属の女性 → 組（男・相手）の女性（1.3.2）。3P の 3 人は同じ速度・同じ状態でないと、IK の相手の骨が引き伸ばされて体勢が崩れる。</summary>
	private static readonly Dictionary<ChaControl, ChaControl> threePFollowers = new Dictionary<ChaControl, ChaControl>();

	private static readonly HashSet<ChaControl> threePLeaders = new HashSet<ChaControl>();

	private static readonly Dictionary<ChaControl, ChaControl> threePFollowerOf = new Dictionary<ChaControl, ChaControl>();

	/// <summary>IK の切り替えを少し遅らせるための予約（行動 → 状態名と時刻）。CrossFade と同時だと手が一瞬で移るため。</summary>
	private static readonly Dictionary<object, KeyValuePair<string, float>> pendingIkSync = new Dictionary<object, KeyValuePair<string, float>>();

	private static readonly List<object> pendingIkKeys = new List<object>();

	private static void CollectThreePFollowers()
	{
		threePFollowers.Clear();
		threePLeaders.Clear();
		threePFollowerOf.Clear();
		threePLeaderPair.Clear();
		foreach (GuestPairState pair in guestPairs.Values)
		{
			if (pair == null || pair.male == null || pair.partner == null)
			{
				continue;
			}
			object action = KsApi.GAction(KsApi.AiOfCha(pair.male));
			if (action == null)
			{
				continue;
			}
			ChaControl p2 = KsApi.Cha(KsApi.Partner2(action));
			if (p2 == null)
			{
				continue;
			}
			ChaControl p1 = KsApi.Cha(KsApi.Partner1(action));
			ChaControl leader = pair.partner;
			if (action.GetType().Name == "Piston3P")
			{
				// 体位名に sw が付く 3P は、挿入される女性が Partner2（愛撫・奉仕は Partner1）。組の女性が古いままでも、ksPlug の役割に合わせる（1.3.5）。
				ChaControl inserted = (KsApi.PlugName(KsApi.Anim(action)).IndexOf("sw", StringComparison.Ordinal) >= 0) ? p2 : p1;
				if (inserted != null)
				{
					leader = inserted;
				}
			}
			ChaControl other = (p1 == leader) ? p2 : p1;
			if (other != null && other != leader)
			{
				threePFollowers[other] = leader;
				threePLeaders.Add(leader);
				threePFollowerOf[leader] = other;
				threePLeaderPair[leader] = pair;
			}
		}
	}

	/// <summary>3P の状態のランダム化をしてよいか（1.3.3）。ksPlug 側が弱か強で、挿入・終了・入れ替え・解散の最中でないとき。</summary>
	private static bool ThreePStateRandomOk(ChaControl male)
	{
		if (cfgThreePStateRandom == null || !cfgThreePStateRandom.Value || male == null)
		{
			return false;
		}
		object action = KsApi.GAction(KsApi.AiOfCha(male));
		if (action == null || !KsApi.IsAlive(action))
		{
			return false;
		}
		string cur = KsApi.CurStateName(action);
		if (cur != "WLoop" && cur != "SLoop")
		{
			return false;
		}
		Traverse t = Traverse.Create(action);
		string[] busy = new string[4] { "inFinish", "inInsertion", "waitSwap", "inDetach" };
		for (int i = 0; i < busy.Length; i++)
		{
			object v = t.Field(busy[i]).GetValue();
			if (v is bool && (bool)v)
			{
				return false;
			}
		}
		return true;
	}

	private static string ChaTag(ChaControl c)
	{
		return (c == null) ? "null" : c.name;
	}

	private static string SpeedText(ChaControl c)
	{
		return (c != null && c.animBody != null) ? c.animBody.speed.ToString("F2") : "-";
	}

	/// <summary>3P の診断ログ（Debug の「招待ペアの診断ログ」がオンのときだけ）。リーダーが変わったときはすぐ、それ以外は「招待ペアの診断ログの間隔(秒)」ごと（1.3.5）。</summary>
	private static void LogThreePDiag()
	{
		if (cfgGuestActionDiagnostics == null || !cfgGuestActionDiagnostics.Value || Log == null)
		{
			return;
		}
		bool periodic = Time.time >= nextThreePDiag;
		foreach (GuestPairState pair in guestPairs.Values)
		{
			if (pair == null || pair.male == null)
			{
				continue;
			}
			object action = KsApi.GAction(KsApi.AiOfCha(pair.male));
			if (action == null)
			{
				continue;
			}
			ChaControl p2 = KsApi.Cha(KsApi.Partner2(action));
			if (p2 == null)
			{
				continue;
			}
			ChaControl p1 = KsApi.Cha(KsApi.Partner1(action));
			ChaControl leader = threePLeaders.Contains(p1) ? p1 : (threePLeaders.Contains(p2) ? p2 : null);
			ChaControl prev;
			lastThreePLeader.TryGetValue(pair.male, out prev);
			bool changed = prev != leader;
			lastThreePLeader[pair.male] = leader;
			if (!changed && !periodic)
			{
				continue;
			}
			string plug = KsApi.PlugName(KsApi.Anim(action));
			LogGuestDiag("[3P] " + (changed ? "リーダー変更 " : "") + action.GetType().Name + " pose=" + plug + " sw=" + (plug.IndexOf("sw", StringComparison.Ordinal) >= 0) + " state=" + KsApi.CurStateName(action) + " lookAt=" + ChaTag(pair.partner) + "(" + pair.targetMode + ") P1=" + ChaTag(p1) + " spd=" + SpeedText(p1) + " map=" + (p1 != null && femaleToPairMap.ContainsKey(p1)) + " P2=" + ChaTag(p2) + " spd=" + SpeedText(p2) + " map=" + femaleToPairMap.ContainsKey(p2) + " leader=" + ChaTag(leader) + " male spd=" + SpeedText(pair.male));
		}
		if (periodic)
		{
			nextThreePDiag = Time.time + Mathf.Max(2f, (cfgGuestActionDiagInterval != null) ? cfgGuestActionDiagInterval.Value : 10f);
		}
	}

	private static void FlushPendingIkSync()
	{
		if (pendingIkSync.Count == 0)
		{
			return;
		}
		pendingIkKeys.Clear();
		pendingIkKeys.AddRange(pendingIkSync.Keys);
		for (int i = 0; i < pendingIkKeys.Count; i++)
		{
			object key = pendingIkKeys[i];
			KeyValuePair<string, float> p = pendingIkSync[key];
			if (!KsApi.IsAlive(key))
			{
				pendingIkSync.Remove(key);
			}
			else if (Time.time >= p.Value)
			{
				pendingIkSync.Remove(key);
				KsApi.SyncIkToState(key, p.Key);
			}
		}
	}

	private static void UpdateGuestActionSpeed()
	{
		if (registeredMales.Count <= 1 && registeredFemales.Count <= 1)
		{
			return;
		}
		if (isGuestPosePaused)
		{
			for (int i = 1; i < registeredMales.Count; i++)
			{
				ChaControl chaControl = registeredMales[i];
				if (chaControl != null && chaControl.animBody != null)
				{
					chaControl.animBody.speed = 0f;
				}
			}
			for (int j = 1; j < registeredFemales.Count; j++)
			{
				ChaControl chaControl2 = registeredFemales[j];
				if (chaControl2 != null && chaControl2.animBody != null)
				{
					chaControl2.animBody.speed = 0f;
				}
			}
			return;
		}
		ChaControl mainFemaleCha = GetMainFemaleCha();
		CollectThreePFollowers();
		LogThreePDiag();
		FlushPendingIkSync();
		float deltaTime = Time.deltaTime;
		float min = 1.35f;
		float max = 1.5f;
		float min2 = 1.25f;
		float max2 = 1.45f;
		float min3 = 0.8f;
		float max3 = 0.9f;
		for (int k = 1; k < registeredFemales.Count; k++)
		{
			ChaControl chaControl3 = registeredFemales[k];
			if (chaControl3 == null || IsMainSideFemale(chaControl3) || !chaControl3.gameObject.activeInHierarchy || chaControl3.animBody == null)
			{
				continue;
			}
			Animator animBody = chaControl3.animBody;
			if (threePFollowers.TryGetValue(chaControl3, out var threePLeader) && threePLeader != null && threePLeader.animBody != null)
			{
				float leaderSpeed = threePLeader.animBody.speed;
				animBody.speed = leaderSpeed;
				appliedSpeedMap[animBody] = leaderSpeed;
				continue;
			}
			AnimatorStateInfo currentAnimatorStateInfo = animBody.GetCurrentAnimatorStateInfo(0);
			bool num = currentAnimatorStateInfo.shortNameHash == hashIdle || currentAnimatorStateInfo.IsName("IN_Start") || currentAnimatorStateInfo.IsName("IN_Loop") || currentAnimatorStateInfo.IsName("OUT_Start") || currentAnimatorStateInfo.IsName("OUT_Loop") || currentAnimatorStateInfo.IsName("A_IN_Start") || currentAnimatorStateInfo.IsName("A_IN_Loop") || currentAnimatorStateInfo.IsName("A_OUT_Start") || currentAnimatorStateInfo.IsName("A_OUT_Loop") || currentAnimatorStateInfo.IsName("M_IN_Start") || currentAnimatorStateInfo.IsName("M_IN_Loop") || currentAnimatorStateInfo.IsName("M_OUT_Start") || currentAnimatorStateInfo.IsName("M_OUT_Loop") || currentAnimatorStateInfo.shortNameHash == hashFinish || currentAnimatorStateInfo.shortNameHash == hashOrgasm || currentAnimatorStateInfo.shortNameHash == hashShasei;
			femaleToPairMap.TryGetValue(chaControl3, out var value);
			if (threePLeaderPair.TryGetValue(chaControl3, out var leaderPair) && leaderPair != null)
			{
				value = leaderPair;
			}
			ChaControl chaControl4 = value?.male;
			if (num)
			{
				animBody.speed = 1f;
				appliedSpeedMap[animBody] = 1f;
				if (chaControl4 != null && chaControl4.animBody != null)
				{
					chaControl4.animBody.speed = 1f;
					appliedSpeedMap[chaControl4.animBody] = 1f;
				}
				continue;
			}
			float value2 = 0f;
			guestSpeedChangeTimers.TryGetValue(chaControl3, out value2);
			value2 -= deltaTime;
			if (value2 <= 0f)
			{
				guestSpeedChangeTimers[chaControl3] = UnityEngine.Random.Range(5f, 9.5f);
				bool num2 = value != null && (value.targetMode == "Insert" || value.targetMode == "Anal");
				bool flag = currentAnimatorStateInfo.shortNameHash == hashAWLoop || currentAnimatorStateInfo.shortNameHash == hashASLoop || currentAnimatorStateInfo.shortNameHash == hashAOLoop;
				int num3 = 0;
				if (currentAnimatorStateInfo.shortNameHash == hashOLoop || currentAnimatorStateInfo.shortNameHash == hashAOLoop || currentAnimatorStateInfo.IsName("M_OLoop"))
				{
					num3 = 2;
				}
				else if (currentAnimatorStateInfo.shortNameHash == hashSLoop || currentAnimatorStateInfo.shortNameHash == hashASLoop || currentAnimatorStateInfo.IsName("M_SLoop"))
				{
					num3 = 1;
				}
				float value3 = UnityEngine.Random.value;
				int num4 = ((!(value3 < 0.333f)) ? ((value3 < 0.666f) ? 1 : 2) : 0);
				if (num4 == num3)
				{
					num4 = (num3 + UnityEngine.Random.Range(1, 3)) % 3;
				}
				switch (num4)
				{
				case 0:
					guestTargetSpeeds[chaControl3] = UnityEngine.Random.Range(min, max);
					break;
				case 1:
					guestTargetSpeeds[chaControl3] = UnityEngine.Random.Range(min2, max2);
					break;
				default:
					guestTargetSpeeds[chaControl3] = UnityEngine.Random.Range(min3, max3);
					break;
				}
				bool isThreeP = threePLeaders.Contains(chaControl3);
				if (num2 && num4 != num3 && (!isThreeP || ThreePStateRandomOk(chaControl4)))
				{
					string stateName = num4 switch
					{
						1 => flag ? "A_SLoop" : "SLoop", 
						0 => flag ? "A_WLoop" : "WLoop", 
						_ => flag ? "A_OLoop" : "OLoop", 
					};
					float fixedTimeOffset = (currentAnimatorStateInfo.normalizedTime % 1f) * currentAnimatorStateInfo.length;
					guestAnimHoldUntil[animBody] = Time.time + 5f;
					animBody.CrossFadeInFixedTime(stateName, 0.9f, 0, fixedTimeOffset);
					if (chaControl4 != null && chaControl4.animBody != null)
					{
						guestAnimHoldUntil[chaControl4.animBody] = Time.time + 5f;
						chaControl4.animBody.CrossFadeInFixedTime(stateName, 0.9f, 0, fixedTimeOffset);
					}
					if (isThreeP)
					{
						if (threePFollowerOf.TryGetValue(chaControl3, out var threePFol) && threePFol != null && threePFol.animBody != null)
						{
							threePFol.animBody.CrossFadeInFixedTime(stateName, 0.9f, 0, fixedTimeOffset);
						}
						object threePAction = (chaControl4 != null) ? KsApi.GAction(KsApi.AiOfCha(chaControl4)) : null;
						if (threePAction != null)
						{
							pendingIkSync[threePAction] = new KeyValuePair<string, float>(stateName, Time.time + 0.45f);
						}
					}
				}
			}
			else
			{
				guestSpeedChangeTimers[chaControl3] = value2;
			}
			float value4 = 1f;
			if (!guestTargetSpeeds.TryGetValue(chaControl3, out value4))
			{
				value4 = 1f;
			}
			float value5 = 1f;
			if (!appliedSpeedMap.TryGetValue(animBody, out value5))
			{
				value5 = 1f;
			}
			if (value5 < 0.1f)
			{
				value5 = 1f;
			}
			float num5 = Mathf.MoveTowards(value5, value4, deltaTime * 0.4f);
			appliedSpeedMap[animBody] = num5;
			animBody.speed = num5;
			if (chaControl4 != null && chaControl4.animBody != null)
			{
				appliedSpeedMap[chaControl4.animBody] = num5;
				chaControl4.animBody.speed = num5;
			}
		}
	}

	private static bool IsGuestInIdleOrFinish(Animator anim)
	{
		if (anim == null)
		{
			return true;
		}
		AnimatorStateInfo currentAnimatorStateInfo = anim.GetCurrentAnimatorStateInfo(0);
		int shortNameHash = currentAnimatorStateInfo.shortNameHash;
		int tagHash = currentAnimatorStateInfo.tagHash;
		if (shortNameHash != hashIdle && shortNameHash != hashFinish && shortNameHash != hashOrgasm && shortNameHash != hashShasei && tagHash != hashIdle)
		{
			return tagHash == hashFinish;
		}
		return true;
	}

	private static void ApplyGuestDanLengthScale(ChaControl male, float zScale)
	{
		if (male == null)
		{
			return;
		}
		int num = registeredMales.IndexOf(male);
		if (num >= 0 && !(fDanAgents == null) && !(fBaseDanLength == null) && fDanAgents.GetValue(null) is IList list && num < list.Count && list[num] != null)
		{
			object obj = list[num];
			if (!defaultDanBaseLengthMap.TryGetValue(num, out var value) || value <= 0.01f)
			{
				object value2 = fBaseDanLength.GetValue(obj);
				value = ((value2 is float) ? ((float)value2) : 0.1898f);
				defaultDanBaseLengthMap[num] = value;
			}
			float num2 = value * zScale;
			object value3 = fBaseDanLength.GetValue(obj);
			if (!(value3 is float) || !Mathf.Approximately((float)value3, num2))
			{
				fBaseDanLength.SetValue(obj, num2);
			}
		}
	}

	private static void UpdateGuestVoices()
	{
		if (isGuestPosePaused || (cfgEnableGuestVoice != null && !cfgEnableGuestVoice.Value) || registeredFemales.Count <= 1 || !IsHSceneFemalesReady())
		{
			return;
		}
		float time = Time.time;
		float volume = ((cfgGuestVoiceVolume != null) ? cfgGuestVoiceVolume.Value : 0.8f);
		float num = ((cfgGuestVoiceIntervalScale != null) ? cfgGuestVoiceIntervalScale.Value : 1f);
		for (int i = 0; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (!IsConfirmedGuestFemale(chaControl) || !chaControl.gameObject.activeInHierarchy || chaControl.asVoice == null || chaControl.asVoice.isPlaying)
			{
				continue;
			}
			if (!nextGuestVoiceTime.TryGetValue(chaControl, out var value))
			{
				nextGuestVoiceTime[chaControl] = time + UnityEngine.Random.Range(1f, 3f);
			}
			else
			{
				if (!(time >= value))
				{
					continue;
				}
				int num2 = ((chaControl.fileParam != null) ? chaControl.fileParam.personality : 0);
				int guestHState = GetGuestHState(chaControl);
				int num3 = num2 * 10 + guestHState;
				if (!voicePoolCache.TryGetValue(num3, out var value2))
				{
					if (!loadingPersonalities.Contains(num3) && IsHSceneActive())
					{
						loadingPersonalities.Add(num3);
						thisInstance.StartCoroutine(BuildGuestVoicePoolAsync(num2, guestHState, num3));
					}
					nextGuestVoiceTime[chaControl] = time + 1f;
					continue;
				}
				string key = DetermineGuestVoiceCategory(chaControl);
				if (!value2.TryGetValue(key, out var value3) || value3 == null || value3.Count == 0)
				{
					value2.TryGetValue("insert_weak", out value3);
				}
				if (value3 == null || value3.Count == 0)
				{
					nextGuestVoiceTime[chaControl] = time + 2f;
					continue;
				}
				KeyValuePair<string, string> keyValuePair = value3[UnityEngine.Random.Range(0, value3.Count)];
				for (int j = 0; j < 8; j++)
				{
					if (!recentGuestClips.Contains(keyValuePair.Value))
					{
						break;
					}
					keyValuePair = value3[UnityEngine.Random.Range(0, value3.Count)];
				}
				recentGuestClips.Enqueue(keyValuePair.Value);
				while (recentGuestClips.Count > 120)
				{
					recentGuestClips.Dequeue();
				}
				AssetBundleLoadAssetOperation assetBundleLoadAssetOperation = AssetBundleManager.LoadAsset(keyValuePair.Key, keyValuePair.Value, typeof(AudioClip));
				if (assetBundleLoadAssetOperation != null)
				{
					AudioClip asset = assetBundleLoadAssetOperation.GetAsset<AudioClip>();
					if (asset != null)
					{
						chaControl.asVoice.loop = false;
						chaControl.asVoice.volume = volume;
						chaControl.asVoice.pitch = ((chaControl.fileParam != null) ? chaControl.fileParam.voicePitch : 1f);
						chaControl.asVoice.clip = asset;
						chaControl.asVoice.Play();
						nextGuestVoiceTime[chaControl] = time + asset.length + UnityEngine.Random.Range(1.2f, 2.8f) * num;
						continue;
					}
				}
				nextGuestVoiceTime[chaControl] = time + 1.5f;
			}
		}
	}

	private static void CleanupGuestVoices()
	{
		guestAudioSources.Clear();
		cachedVoiceMixerGroup = null;
		guestPairs.Clear();
		femaleToPairMap.Clear();
		nextVoicePlayTime.Clear();
		wasInFinishState.Clear();
		recentPlayedClips.Clear();
		loadingPersonalities.Clear();
		nextGuestVoiceTime.Clear();
		recentGuestClips.Clear();
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(HSceneProc), "Start")]
	private static void HSceneProc_Start_Postfix()
	{
		SyncAllCharacters(null, null, forceReinit: true);
	}

	private static float GetDurationMultiplierForAction(object actionInstance)
	{
		if (actionInstance != null)
		{
			string text = actionInstance.GetType().Name;
			if (text.Contains("Service") && cfgServiceDurationMultiplier != null)
			{
				return cfgServiceDurationMultiplier.Value;
			}
			if (text.Contains("Piston") && cfgPistonDurationMultiplier != null)
			{
				return cfgPistonDurationMultiplier.Value;
			}
		}
		return 2f;
	}

	private static int GetGuestHState(ChaControl female)
	{
		if (cfgGuestHStateMode != null && cfgGuestHStateMode.Value >= 0)
		{
			return cfgGuestHStateMode.Value;
		}
		if (female != null && female.chaFile != null)
		{
			object obj = Traverse.Create(female.chaFile).Property("gameinfo").GetValue() ?? Traverse.Create(female.chaFile).Field("gameinfo").GetValue();
			if (obj != null)
			{
				int value = Traverse.Create(obj).Property("hCount").GetValue<int>();
				if (value <= 0)
				{
					return 0;
				}
				if (value <= 2)
				{
					return 1;
				}
				if (value <= 5)
				{
					return 2;
				}
				return 3;
			}
		}
		return 2;
	}

	private static string DetermineGuestVoiceCategory(ChaControl guest)
	{
		GuestPairState guestPairState = null;
		foreach (GuestPairState value2 in guestPairs.Values)
		{
			if (value2 != null && value2.partner == guest)
			{
				guestPairState = value2;
				break;
			}
		}
		float value = 1f;
		if (guest.animBody != null)
		{
			appliedSpeedMap.TryGetValue(guest.animBody, out value);
		}
		bool flag = value >= 1.35f;
		if (guestPairState == null)
		{
			if (!flag)
			{
				return "idle";
			}
			return "service_hand";
		}
		if (guestPairState.targetMode == "Mouth")
		{
			return "oral";
		}
		if (guestPairState.targetMode == "Anal")
		{
			if (!flag)
			{
				return "anal_weak";
			}
			return "anal_strong";
		}
		if (!flag)
		{
			return "insert_weak";
		}
		return "insert_strong";
	}

	private static IEnumerator BuildGuestVoicePoolAsync(int personality, int hState, int cacheKey)
	{
		Dictionary<string, List<KeyValuePair<string, string>>> result = new Dictionary<string, List<KeyValuePair<string, string>>>
		{
			{
				"idle",
				new List<KeyValuePair<string, string>>()
			},
			{
				"oral",
				new List<KeyValuePair<string, string>>()
			},
			{
				"service_hand",
				new List<KeyValuePair<string, string>>()
			},
			{
				"insert_weak",
				new List<KeyValuePair<string, string>>()
			},
			{
				"insert_strong",
				new List<KeyValuePair<string, string>>()
			},
			{
				"anal_weak",
				new List<KeyValuePair<string, string>>()
			},
			{
				"anal_strong",
				new List<KeyValuePair<string, string>>()
			}
		};
		string path = $"sound/data/pcm/c{personality:00}/h";
		List<string> bundles = null;
		try
		{
			bundles = CommonLib.GetAssetBundleNameListFromPath(path, subdirCheck: true);
		}
		catch (Exception ex)
		{
			Log.LogWarning("[GuestVoice] Path error: " + ex.Message);
		}
		if (bundles != null)
		{
			string abdataRoot = Path.GetFullPath(Application.dataPath + "/../abdata/");
			for (int b = 0; b < bundles.Count; b++)
			{
				string bundleName = bundles[b];
				yield return null;
				AssetBundle assetBundle = null;
				bool flag = false;
				foreach (AssetBundle allLoadedAssetBundle in AssetBundle.GetAllLoadedAssetBundles())
				{
					if (allLoadedAssetBundle != null && allLoadedAssetBundle.name == bundleName)
					{
						assetBundle = allLoadedAssetBundle;
						break;
					}
				}
				if (assetBundle == null)
				{
					string path2 = Path.Combine(abdataRoot, bundleName);
					if (File.Exists(path2))
					{
						AssetBundleCreateRequest req = AssetBundle.LoadFromFileAsync(path2);
						yield return req;
						assetBundle = req.assetBundle;
						flag = assetBundle != null;
					}
				}
				if (!(assetBundle != null))
				{
					continue;
				}
				string[] allAssetNames = assetBundle.GetAllAssetNames();
				bool flag2 = hState == 0;
				string[] array = allAssetNames;
				foreach (string text in array)
				{
					if (string.IsNullOrEmpty(text) || (!text.EndsWith(".wav") && !text.EndsWith(".ogg")))
					{
						continue;
					}
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text);
					string text2 = fileNameWithoutExtension.ToLower();
					int voiceExp = -1;
					string[] voiceTokens = text2.Split('_');
					if (voiceTokens.Length < 5 || !int.TryParse(voiceTokens[3], out voiceExp))
					{
						voiceExp = -1;
					}
					if (text2.StartsWith("h_on") || text2.Contains("3p") || text2.StartsWith("h_ko") || (!flag2 && voiceExp == 0))
					{
						continue;
					}
					KeyValuePair<string, string> item = new KeyValuePair<string, string>(bundleName, fileNameWithoutExtension);
					bool flag3 = ((hState < 3) ? (voiceExp == 3 || voiceExp == 4) : (voiceExp >= 2 && voiceExp <= 4));
					if (text2.StartsWith("h_fe"))
					{
						result["oral"].Add(item);
					}
					else if (text2.StartsWith("h_hh"))
					{
						result["service_hand"].Add(item);
						result["oral"].Add(item);
					}
					else if (text2.StartsWith("h_ai") || text2.StartsWith("h_ka"))
					{
						result["idle"].Add(item);
						result["service_hand"].Add(item);
					}
					else if (text2.StartsWith("h_an") || text2.Contains("anal"))
					{
						result[flag3 ? "anal_strong" : "anal_weak"].Add(item);
					}
					else
					{
						if (!text2.StartsWith("h_so"))
						{
							continue;
						}
						if (voiceExp == 1)
						{
							result["service_hand"].Add(item);
							result["oral"].Add(item);
							continue;
						}
						int result2 = 0;
						int num = text2.LastIndexOf('_');
						if (num >= 0 && int.TryParse(text2.Substring(num + 1), out result2) && result2 >= 240)
						{
							result[flag3 ? "anal_strong" : "anal_weak"].Add(item);
						}
						else
						{
							result[flag3 ? "insert_strong" : "insert_weak"].Add(item);
						}
					}
				}
				if (flag)
				{
					assetBundle.Unload(unloadAllLoadedObjects: false);
				}
			}
		}
		voicePoolCache[cacheKey] = result;
		loadingPersonalities.Remove(personality);
		loadingPersonalities.Remove(cacheKey);
		Log.LogInfo(string.Format("[GuestVoice] Zero-Freeze Indexed c{0:00} (HState={1}): InsW={2}, InsS={3}, AnalW={4}, AnalS={5}, Oral={6}, Hand={7}, Idle={8}", personality, hState, result["insert_weak"].Count, result["insert_strong"].Count, result["anal_weak"].Count, result["anal_strong"].Count, result["oral"].Count, result["service_hand"].Count, result["idle"].Count));
	}

	private static void UpdateGuestGenitalOpenings()
	{
		if (registeredFemales.Count <= 1 || femaleToPairMap.Count == 0)
		{
			return;
		}
		float num = ((cfgVaginalOpenBoost != null) ? cfgVaginalOpenBoost.Value : 1.35f);
		if (num <= 1.01f)
		{
			return;
		}
		ChaControl mainFemaleCha = GetMainFemaleCha();
		float deltaTime = Time.deltaTime;
		for (int i = 0; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (chaControl == null || !chaControl.gameObject.activeInHierarchy || chaControl.objBodyBone == null)
			{
				continue;
			}
			if (!genitalBoneCache.TryGetValue(chaControl, out var value) || value == null)
			{
				value = new Transform[2];
				Transform[] componentsInChildren = chaControl.objBodyBone.GetComponentsInChildren<Transform>(includeInactive: true);
				for (int j = 0; j < componentsInChildren.Length; j++)
				{
					if (componentsInChildren[j] != null)
					{
						if (componentsInChildren[j].name == "cf_d_kokan")
						{
							value[0] = componentsInChildren[j];
						}
						else if (componentsInChildren[j].name == "cf_j_ana")
						{
							value[1] = componentsInChildren[j];
						}
					}
				}
				genitalBoneCache[chaControl] = value;
			}
			if (IsMainSideFemale(chaControl))
			{
				if (value[0] != null && value[0].localScale != Vector3.one)
				{
					value[0].localScale = Vector3.Lerp(value[0].localScale, Vector3.one, deltaTime * 10f);
				}
				if (value[1] != null && value[1].localScale != Vector3.one)
				{
					value[1].localScale = Vector3.Lerp(value[1].localScale, Vector3.one, deltaTime * 10f);
				}
				continue;
			}
			femaleToPairMap.TryGetValue(chaControl, out var value2);
			float num2 = 0f;
			float num3 = 0f;
			if (value2 != null && value2.male != null && value2.target != null)
			{
				Transform maleDanTipBone = GetMaleDanTipBone(value2.male);
				if (maleDanTipBone != null)
				{
					float num4 = Vector3.Distance(maleDanTipBone.position, value2.target.position);
					float num5 = Mathf.Clamp01(1f - num4 / 0.16f);
					float num6 = (num - 1f) * num5;
					if (value2.targetMode == "Insert")
					{
						num2 = num6;
					}
					else if (value2.targetMode == "Anal")
					{
						num3 = num6;
					}
				}
			}
			if (value[0] != null)
			{
				Vector3 b = new Vector3(1f + num2 * 0.85f, 1f + num2 * 0.45f, 1f + num2 * 0.85f);
				float num7 = ((num2 > 0.01f) ? 18f : 7f);
				value[0].localScale = Vector3.Lerp(value[0].localScale, b, deltaTime * num7);
			}
			if (value[1] != null)
			{
				Vector3 b2 = new Vector3(1f + num3 * 0.9f, 1f + num3 * 0.5f, 1f + num3 * 0.9f);
				float num8 = ((num3 > 0.01f) ? 18f : 7f);
				value[1].localScale = Vector3.Lerp(value[1].localScale, b2, deltaTime * num8);
			}
		}
	}

	private static Transform GetMaleDanTipBone(ChaControl male)
	{
		if (male == null || male.objBodyBone == null)
		{
			return null;
		}
		if (!danTipBoneCache.TryGetValue(male, out var value) || value == null)
		{
			Transform[] componentsInChildren = male.objBodyBone.GetComponentsInChildren<Transform>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				if (componentsInChildren[i] != null && (componentsInChildren[i].name == "cm_J_dan_f_top" || componentsInChildren[i].name == "a_n_dan"))
				{
					value = componentsInChildren[i];
					if (componentsInChildren[i].name == "cm_J_dan_f_top")
					{
						break;
					}
				}
			}
			danTipBoneCache[male] = value;
		}
		return value;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(HSceneProc), "EndProc")]
	private static void HSceneProc_EndProc_Prefix()
	{
		ResetGuestState();
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(HSceneProc), "Start")]
	private static void HSceneProc_Start_Prefix()
	{
		try
		{
			ResetGuestState();
		}
		catch (Exception ex)
		{
			Log.LogWarning("[BP Bridge] HSceneProc.Start 前のリセットで例外（無視して続行）: " + ex);
		}
	}

	/// <summary>ランダムな体位選びの候補（1.3.4）。設定が有効で、Bind していない組のときだけ、椅子・机（・壁）の体位を足す。便器の体位は除く。</summary>
	public static IList BuildRandomPosePool(object action, IList basePool)
	{
		try
		{
			if (cfgSpotPoseMode == null || cfgSpotPoseMode.Value == SpotPoseMode.Off || basePool == null || KsApi.BindFamilyName(action).Length != 0)
			{
				return basePool;
			}
			List<object> extra = KsApi.SpotPoses(action, cfgSpotPoseMode.Value == SpotPoseMode.SitDeskWall);
			if (extra.Count == 0)
			{
				return basePool;
			}
			List<object> result = new List<object>();
			for (int i = 0; i < basePool.Count; i++)
			{
				result.Add(basePool[i]);
			}
			for (int j = 0; j < extra.Count; j++)
			{
				if (!result.Contains(extra[j]) && extra[j].ToString().IndexOf("Toilet", StringComparison.OrdinalIgnoreCase) < 0)
				{
					result.Add(extra[j]);
				}
			}
			return result;
		}
		catch (Exception)
		{
			return basePool;
		}
	}

	private static void SafeResetStep(string name, Action step)
	{
		try
		{
			step();
		}
		catch (Exception ex)
		{
			if (Log != null)
			{
				Log.LogWarning("[BP Bridge] ResetGuestState の " + name + " で例外（無視して続行）: " + ex);
			}
		}
	}

	private static void ResetGuestState()
	{
		if (actionStartTimes != null)
		{
			actionStartTimes?.Clear();
		}
		heldFinishAlive?.Clear();
		finishBypassInstance = null;
		BuddyRotation.Reset();
		BallBones.Restore();
		RestoreAllGuestMouths();
		SafeResetStep("CleanupGuestVoices", CleanupGuestVoices);
		SafeResetStep("CleanupGuestSE", CleanupGuestSE);
		SafeResetStep("CleanupSpotProps", SpotProps.Cleanup);
		SafeResetStep("RestoreAllDanColliders", RestoreAllDanColliders);
		SafeResetStep("CleanupGuestSkinEffects", CleanupGuestSkinEffects);
		isGuestPosePaused = false;
		showPoseEditorGui = false;
		lastTrackedPoseKey = "";
		cachedAIMainObj = null;
		registeredMales?.Clear();
		registeredFemales?.Clear();
		guestPairs?.Clear();
		femaleToPairMap?.Clear();
		activeGuestActions?.Clear();
		guestActionFemales.Clear();
		guestActionFemalesFrame = -1;
		mainSideFemalesFrame = -1;
		guestActiveActionMap?.Clear();
		recentMmfPoses.Clear();
		skinDirty.Clear();
		genitalBoneCache?.Clear();
		danTipBoneCache?.Clear();
		danRootBoneCache?.Clear();
		danChainCache?.Clear();
		danAllBonesCache?.Clear();
		femaleHoleBonesCache?.Clear();
		headBoneCache?.Clear();
		maleHeightNodeCache?.Clear();
		customPenTargetCache?.Clear();
		customPosePenTargetCache?.Clear();
		customPosePenTargetCacheM2?.Clear();
		poseBaseKeyCache?.Clear();
		guestCurrentPoseKey?.Clear();
		guestLastAppliedMaleDelta?.Clear();
		guestLastAppliedMaleRotY?.Clear();
		defaultDanBaseLengthMap?.Clear();
		guestTargetSpeeds?.Clear();
		guestAnimHoldUntil?.Clear();
		pendingIkSync.Clear();
		guestSpeedChangeTimers?.Clear();
		nextGuestSETime?.Clear();
		prevPistonDist?.Clear();
		maxPistonDist?.Clear();
		wasPushingIn?.Clear();
		lastAnimPhase?.Clear();
		nextAIMainSearchTime = 0f;
		pairPrevPistonDist?.Clear();
		pairMaxPistonDist?.Clear();
		pairWasPushingIn?.Clear();
		pairLastAnimPhase?.Clear();
		pairNextSETime?.Clear();
		smoothedPoseOffsets?.Clear();
	}

	private static void IndexLoadedHClips()
	{
		seInsertClips.Clear();
		seInsertWeakClips.Clear();
		seInsertStrongClips.Clear();
		seInsertSpurtClips.Clear();
		seOralClips.Clear();
		seServiceClips.Clear();
		seFinishClip = null;
		try
		{
			AudioClip[] array = Resources.FindObjectsOfTypeAll<AudioClip>();
			bool flag = false;
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] != null && !string.IsNullOrEmpty(array[i].name) && array[i].name.StartsWith("hse_ks_", StringComparison.OrdinalIgnoreCase))
				{
					flag = true;
					break;
				}
			}
			AudioClip[] array2 = array;
			foreach (AudioClip audioClip in array2)
			{
				if (audioClip == null || string.IsNullOrEmpty(audioClip.name) || !(audioClip.length <= 3f))
				{
					continue;
				}
				string text = audioClip.name.ToLower();
				if (flag)
				{
					if (!text.StartsWith("hse_ks_"))
					{
						continue;
					}
				}
				else if (!text.StartsWith("hse_") && !text.StartsWith("se_h") && !text.StartsWith("khse_"))
				{
					continue;
				}
				if (text.Contains("syasei") || text.Contains("finish"))
				{
					if (seFinishClip == null)
					{
						seFinishClip = audioClip;
					}
				}
				else if (!text.Contains("siofuki") && !text.Contains("in") && !text.Contains("out") && !text.Contains("10") && !text.Contains("11"))
				{
					if (text.Contains("03") || text.Contains("04") || text.Contains("fera") || text.Contains("kuti"))
					{
						seOralClips.Add(audioClip);
					}
					else if (text.Contains("06"))
					{
						seOralClips.Add(audioClip);
						seServiceClips.Add(audioClip);
					}
					else if (text.Contains("05") || text.Contains("kosure"))
					{
						seServiceClips.Add(audioClip);
						seOralClips.Add(audioClip);
					}
					else if (text.Contains("07"))
					{
						seInsertWeakClips.Add(audioClip);
						seInsertClips.Add(audioClip);
					}
					else if (text.Contains("08"))
					{
						seInsertStrongClips.Add(audioClip);
						seInsertClips.Add(audioClip);
					}
					else if (text.Contains("09") || text.Contains("spurt"))
					{
						seInsertSpurtClips.Add(audioClip);
						seInsertClips.Add(audioClip);
					}
				}
			}
			seOralClips.Sort((AudioClip a, AudioClip b) => string.CompareOrdinal(a.name, b.name));
			seServiceClips.Sort((AudioClip a, AudioClip b) => string.CompareOrdinal(a.name, b.name));
			seInsertWeakClips.Sort((AudioClip a, AudioClip b) => string.CompareOrdinal(a.name, b.name));
			seInsertStrongClips.Sort((AudioClip a, AudioClip b) => string.CompareOrdinal(a.name, b.name));
			seInsertSpurtClips.Sort((AudioClip a, AudioClip b) => string.CompareOrdinal(a.name, b.name));
			if (seInsertClips.Count > 0 || seOralClips.Count > 0 || seServiceClips.Count > 0)
			{
				seClipsIndexed = true;
				Log.LogInfo($"[GuestSE] KKS-Only SE Ready: Weak={seInsertWeakClips.Count}, Strong={seInsertStrongClips.Count}, Spurt={seInsertSpurtClips.Count}, Oral={seOralClips.Count}, Service={seServiceClips.Count}");
			}
		}
		catch (Exception ex)
		{
			Log.LogWarning("[GuestSE] Index Error: " + ex.Message);
		}
	}

	private static void UpdateGuestActionSE()
	{
		if ((cfgEnableGuestSE != null && !cfgEnableGuestSE.Value) || isGuestPosePaused)
		{
			return;
		}
		if (!seClipsIndexed)
		{
			IndexLoadedHClips();
		}
		if (seInsertClips.Count == 0 && seOralClips.Count == 0 && seServiceClips.Count == 0)
		{
			return;
		}
		ChaControl mainFemaleCha = GetMainFemaleCha();
		ChaControl mainBoyCha = GetMainBoyCha();
		float time = Time.time;
		float num = ((cfgGuestSEVolume != null) ? cfgGuestSEVolume.Value : 0.6f);
		if (num <= 0.01f)
		{
			return;
		}
		for (int i = 0; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (!(chaControl == null) && !(IsMainSideFemale(chaControl)) && chaControl.gameObject.activeInHierarchy && !(chaControl.animBody == null))
			{
				AnimatorStateInfo currentAnimatorStateInfo = chaControl.animBody.GetCurrentAnimatorStateInfo(0);
				bool flag = currentAnimatorStateInfo.IsName("IN_Start") || currentAnimatorStateInfo.IsName("IN_Loop") || currentAnimatorStateInfo.IsName("OUT_Start") || currentAnimatorStateInfo.IsName("OUT_Loop") || currentAnimatorStateInfo.IsName("A_IN_Start") || currentAnimatorStateInfo.IsName("A_IN_Loop") || currentAnimatorStateInfo.IsName("A_OUT_Start") || currentAnimatorStateInfo.IsName("A_OUT_Loop") || currentAnimatorStateInfo.IsName("M_IN_Start") || currentAnimatorStateInfo.IsName("M_IN_Loop") || currentAnimatorStateInfo.IsName("M_OUT_Start") || currentAnimatorStateInfo.IsName("M_OUT_Loop") || currentAnimatorStateInfo.shortNameHash == hashFinish || currentAnimatorStateInfo.shortNameHash == hashOrgasm || currentAnimatorStateInfo.shortNameHash == hashShasei;
				wasGuestInFinish.TryGetValue(chaControl, out var value);
				wasGuestInFinish[chaControl] = flag;
				if (flag && !value && seFinishClip != null)
				{
					PlayGuestSEOneShot(chaControl, chaControl.transform.position + Vector3.up * 0.6f, seFinishClip, num * 0.9f);
				}
			}
		}
		foreach (GuestPairState value11 in guestPairs.Values)
		{
			if (value11 == null || value11.male == null || value11.partner == null || value11.target == null || (value11.male == mainBoyCha && value11.partner == mainFemaleCha) || !value11.male.gameObject.activeInHierarchy || !value11.partner.gameObject.activeInHierarchy || value11.partner.animBody == null)
			{
				continue;
			}
			int key = value11.male.GetInstanceID() ^ (value11.partner.GetInstanceID() * 397);
			AnimatorStateInfo currentAnimatorStateInfo2 = value11.partner.animBody.GetCurrentAnimatorStateInfo(0);
			if (currentAnimatorStateInfo2.shortNameHash == hashIdle || currentAnimatorStateInfo2.IsName("Idle") || currentAnimatorStateInfo2.IsName("InsertIdle") || currentAnimatorStateInfo2.IsName("A_Idle") || currentAnimatorStateInfo2.IsName("M_Idle"))
			{
				pairWasPushingIn[key] = false;
				pairMaxPistonDist.Remove(key);
				continue;
			}
			Transform maleDanTipBone = GetMaleDanTipBone(value11.male);
			if (maleDanTipBone == null)
			{
				continue;
			}
			float num2 = Vector3.Distance(maleDanTipBone.position, value11.target.position);
			float value2;
			bool num3 = pairPrevPistonDist.TryGetValue(key, out value2);
			pairPrevPistonDist[key] = num2;
			if (!pairMaxPistonDist.TryGetValue(key, out var value3) || num2 > value3)
			{
				value3 = num2;
				pairMaxPistonDist[key] = value3;
			}
			bool flag2 = false;
			if (num3)
			{
				pairWasPushingIn.TryGetValue(key, out var value4);
				bool num4 = num2 < value2 - 0.001f;
				bool flag3 = num2 > value2 + 0.001f;
				if (num4)
				{
					pairWasPushingIn[key] = true;
				}
				else if (value4 && flag3)
				{
					if (value3 - value2 >= 0.015f)
					{
						flag2 = true;
					}
					pairWasPushingIn[key] = false;
					pairMaxPistonDist[key] = num2;
				}
			}
			if (!flag2)
			{
				continue;
			}
			pairNextSETime.TryGetValue(key, out var value5);
			if (!(time >= value5))
			{
				continue;
			}
			float value6 = 1f;
			appliedSpeedMap.TryGetValue(value11.partner.animBody, out value6);
			int num5 = 0;
			if (currentAnimatorStateInfo2.shortNameHash == hashOLoop || currentAnimatorStateInfo2.shortNameHash == hashAOLoop || currentAnimatorStateInfo2.IsName("M_OLoop") || value6 >= 1.55f)
			{
				num5 = 2;
			}
			else if (currentAnimatorStateInfo2.shortNameHash == hashSLoop || currentAnimatorStateInfo2.shortNameHash == hashASLoop || currentAnimatorStateInfo2.IsName("M_SLoop") || value6 >= 1.18f)
			{
				num5 = 1;
			}
			List<AudioClip> list;
			float num6;
			if (value11.targetMode == "Insert" || value11.targetMode == "Anal")
			{
				switch (num5)
				{
				case 2:
					list = ((seInsertSpurtClips.Count > 0) ? seInsertSpurtClips : ((seInsertStrongClips.Count > 0) ? seInsertStrongClips : seInsertClips));
					num6 = 1f;
					break;
				case 1:
					list = ((seInsertStrongClips.Count > 0) ? seInsertStrongClips : seInsertClips);
					num6 = 0.88f;
					break;
				default:
					list = ((seInsertWeakClips.Count > 0) ? seInsertWeakClips : seInsertClips);
					num6 = 0.72f;
					break;
				}
			}
			else
			{
				list = ((seOralClips.Count > 0) ? seOralClips : seServiceClips);
				num6 = ((num5 >= 2) ? 0.95f : ((num5 == 1) ? 0.82f : 0.68f));
			}
			if (list != null && list.Count > 0)
			{
				AudioClip audioClip = PickExactTierSE(value11.partner, list, num5);
				if (audioClip != null)
				{
					PlayGuestSEOneShot(value11.partner, value11.target.position, audioClip, num * num6);
					pairNextSETime[key] = time + 0.18f;
				}
			}
		}
		for (int j = 1; j < registeredFemales.Count; j++)
		{
			ChaControl chaControl2 = registeredFemales[j];
			if (chaControl2 == null || IsMainSideFemale(chaControl2) || !chaControl2.gameObject.activeInHierarchy || chaControl2.animBody == null || femaleToPairMap.ContainsKey(chaControl2) || !guestActiveActionMap.TryGetValue(chaControl2, out var value7) || value7 == null)
			{
				continue;
			}
			MonoBehaviour monoBehaviour = value7 as MonoBehaviour;
			if (monoBehaviour != null && !monoBehaviour.enabled)
			{
				continue;
			}
			string text = value7.GetType().Name;
			if (text != "Service" && text != "Service3P")
			{
				continue;
			}
			AnimatorStateInfo currentAnimatorStateInfo3 = chaControl2.animBody.GetCurrentAnimatorStateInfo(0);
			if (!currentAnimatorStateInfo3.IsName("WLoop") && !currentAnimatorStateInfo3.IsName("SLoop") && !currentAnimatorStateInfo3.IsName("OLoop") && !currentAnimatorStateInfo3.IsName("M_WLoop") && !currentAnimatorStateInfo3.IsName("M_SLoop") && !currentAnimatorStateInfo3.IsName("M_OLoop"))
			{
				continue;
			}
			int instanceID = chaControl2.GetInstanceID();
			float normalizedTime = currentAnimatorStateInfo3.normalizedTime;
			float value8;
			bool num7 = pairLastAnimPhase.TryGetValue(instanceID, out value8);
			pairLastAnimPhase[instanceID] = normalizedTime;
			if (!num7 || Mathf.FloorToInt(normalizedTime) <= Mathf.FloorToInt(value8))
			{
				continue;
			}
			pairNextSETime.TryGetValue(instanceID, out var value9);
			if (!(time >= value9))
			{
				continue;
			}
			float value10 = 1f;
			appliedSpeedMap.TryGetValue(chaControl2.animBody, out value10);
			int num8 = ((value10 >= 1.55f) ? 2 : ((value10 >= 1.18f) ? 1 : 0));
			List<AudioClip> list2 = ((seServiceClips.Count > 0) ? seServiceClips : seInsertWeakClips);
			if (list2 != null && list2.Count > 0)
			{
				AudioClip audioClip2 = PickExactTierSE(chaControl2, list2, num8);
				if (audioClip2 != null)
				{
					float num9 = ((num8 >= 2) ? 0.9f : ((num8 == 1) ? 0.78f : 0.65f));
					PlayGuestSEOneShot(chaControl2, chaControl2.transform.position + Vector3.up * 0.65f, audioClip2, num * num9);
					pairNextSETime[instanceID] = time + 0.18f;
				}
			}
		}
	}

	private static void CleanupGuestSE()
	{
		foreach (AudioSource value in guestSEAudioSources.Values)
		{
			if (value != null && value.gameObject != null)
			{
				UnityEngine.Object.Destroy(value.gameObject);
			}
		}
		guestSEAudioSources.Clear();
		seClipsIndexed = false;
		seInsertClips.Clear();
		seInsertWeakClips.Clear();
		seInsertStrongClips.Clear();
		seInsertSpurtClips.Clear();
		seOralClips.Clear();
		seServiceClips.Clear();
		seFinishClip = null;
		prevPistonDist.Clear();
		wasPushingIn.Clear();
		nextGuestSETime.Clear();
		minPistonDist.Clear();
		maxPistonDist.Clear();
		lastPlayedSEClip.Clear();
		lastAnimPhase.Clear();
		wasGuestInFinish.Clear();
	}

	private static AudioClip PickExactTierSE(ChaControl female, List<AudioClip> pool, int tier)
	{
		if (pool == null || pool.Count == 0)
		{
			return null;
		}
		if (pool.Count == 1)
		{
			return pool[0];
		}
		if (pool.Count != 2)
		{
			lastPlayedSEClip.TryGetValue(female, out var value);
			for (int i = 0; i < 5; i++)
			{
				AudioClip audioClip = pool[UnityEngine.Random.Range(0, pool.Count)];
				if (audioClip != value)
				{
					lastPlayedSEClip[female] = audioClip;
					return audioClip;
				}
			}
			return pool[0];
		}
		if (tier < 1)
		{
			return pool[0];
		}
		return pool[1];
	}

	private static void PlayGuestSEOneShot(ChaControl female, Vector3 pos, AudioClip clip, float volume)
	{
		if (!(female == null) && !(clip == null))
		{
			if (!guestSEAudioSources.TryGetValue(female, out var value) || value == null)
			{
				int num = registeredFemales.IndexOf(female);
				GameObject obj = new GameObject((num >= 1) ? ("GuestSE_Buddy" + num) : ("GuestSE_Main_" + female.GetInstanceID()));
				obj.transform.SetParent(female.transform, worldPositionStays: false);
				value = obj.AddComponent<AudioSource>();
				value.spatialBlend = 0.85f;
				value.minDistance = 0.8f;
				value.maxDistance = 12f;
				value.rolloffMode = AudioRolloffMode.Linear;
				value.playOnAwake = false;
				guestSEAudioSources[female] = value;
			}
			value.transform.position = pos;
			value.PlayOneShot(clip, volume);
		}
	}

	private static Component GetGuestSkinEffectController(ChaControl female)
	{
		if (female == null)
		{
			return null;
		}
		if (guestSkinEffectCtrlCache.TryGetValue(female, out var value) && value != null)
		{
			return value;
		}
		Component[] componentsInChildren = female.GetComponentsInChildren<Component>(includeInactive: true);
		foreach (Component component in componentsInChildren)
		{
			if (component != null)
			{
				Type type = component.GetType();
				if (type.GetProperty("SweatLevel") != null && type.GetProperty("BlushLevel") != null)
				{
					guestSkinEffectCtrlCache[female] = component;
					Log.LogInfo(string.Format("[GuestSkinEffects] Linked {0} to {1}", type.FullName, (female.fileParam != null) ? female.fileParam.fullname : "Guest"));
					return component;
				}
			}
		}
		return null;
	}

	private static void UpdateGuestSkinEffects()
	{
		if ((cfgEnableGuestSkinEffects != null && !cfgEnableGuestSkinEffects.Value) || registeredFemales.Count <= 1)
		{
			return;
		}
		ChaControl mainFemaleCha = GetMainFemaleCha();
		float time = Time.time;
		bool flag = time >= nextSkinEffectTick;
		if (flag)
		{
			nextSkinEffectTick = time + 1f;
		}
		bool flag2 = false;
		if (flag && mainFemaleCha != null && mainFemaleCha.animBody != null)
		{
			AnimatorStateInfo currentAnimatorStateInfo = mainFemaleCha.animBody.GetCurrentAnimatorStateInfo(0);
			if (currentAnimatorStateInfo.IsName("K_Touch") || currentAnimatorStateInfo.IsName("K_Loop") || currentAnimatorStateInfo.IsName("Kiss") || currentAnimatorStateInfo.IsName("Kiss_Loop"))
			{
				flag2 = true;
			}
		}
		for (int i = 0; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (chaControl == null || IsMainSideFemale(chaControl) || !chaControl.gameObject.activeInHierarchy || chaControl.animBody == null)
			{
				continue;
			}
			AnimatorStateInfo currentAnimatorStateInfo2 = chaControl.animBody.GetCurrentAnimatorStateInfo(0);
			if (currentAnimatorStateInfo2.shortNameHash == hashIdle)
			{
				continue;
			}
			Component guestSkinEffectController = GetGuestSkinEffectController(chaControl);
			if (!IsSkinEffectCtrlReady(guestSkinEffectController))
			{
				continue;
			}
			if (!initialSkinEffectApplied.Contains(chaControl))
			{
				initialSkinEffectApplied.Add(chaControl);
				AddSkinEffectLevelFast(guestSkinEffectController, "BlushLevel", 2, 5);
				AddSkinEffectLevelFast(guestSkinEffectController, "SweatLevel", 1, 5);
				AddSkinEffectLevelFast(guestSkinEffectController, "PussyJuiceLevel", 1, 5);
			}
			if (!flag)
			{
				continue;
			}
			femaleToPairMap.TryGetValue(chaControl, out var value);
			bool flag3 = flag2 || currentAnimatorStateInfo2.IsName("K_Touch") || currentAnimatorStateInfo2.IsName("K_Loop") || currentAnimatorStateInfo2.IsName("Kiss") || currentAnimatorStateInfo2.IsName("Kiss_Loop");
			if (!flag3)
			{
				AnimatorClipInfo[] currentAnimatorClipInfo = chaControl.animBody.GetCurrentAnimatorClipInfo(0);
				if (currentAnimatorClipInfo != null && currentAnimatorClipInfo.Length != 0 && currentAnimatorClipInfo[0].clip != null)
				{
					string text = currentAnimatorClipInfo[0].clip.name.ToLower();
					if (text.Contains("kiss") || text.Contains("berochu") || text.Contains("_k_"))
					{
						flag3 = true;
					}
				}
			}
			if (!flag3)
			{
				Transform cachedHeadBone = GetCachedHeadBone(chaControl, isFemale: true);
				if (cachedHeadBone != null)
				{
					for (int j = 0; j < registeredMales.Count; j++)
					{
						ChaControl chaControl2 = registeredMales[j];
						if (chaControl2 != null && chaControl2.gameObject.activeInHierarchy)
						{
							Transform cachedHeadBone2 = GetCachedHeadBone(chaControl2, isFemale: false);
							if (cachedHeadBone2 != null && (cachedHeadBone.position - cachedHeadBone2.position).sqrMagnitude < 0.0784f)
							{
								flag3 = true;
								break;
							}
						}
					}
				}
			}
			if (flag3)
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "SalivaLevel", 1, 4);
				AddSkinEffectLevelFast(guestSkinEffectController, "DroolLevel", 1, 3);
				AddSkinEffectLevelFast(guestSkinEffectController, "BlushLevel", 1, 5);
			}
			bool num = value != null && value.targetMode == "Mouth";
			bool flag4 = value != null && value.targetMode == "Insert";
			bool flag5 = currentAnimatorStateInfo2.shortNameHash == hashOLoop || currentAnimatorStateInfo2.shortNameHash == hashAOLoop || currentAnimatorStateInfo2.IsName("M_OLoop");
			if (num)
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "SalivaLevel", 1, 4);
				AddSkinEffectLevelFast(guestSkinEffectController, "DroolLevel", 1, 3);
			}
			if (flag4 && UnityEngine.Random.value < 0.5f)
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "PussyJuiceLevel", 1, 5);
			}
			if (flag5)
			{
				if (UnityEngine.Random.value < 0.65f)
				{
					AddSkinEffectLevelFast(guestSkinEffectController, "TearLevel", 1, 3);
				}
				AddSkinEffectLevelFast(guestSkinEffectController, "SweatLevel", 1, 5);
				AddSkinEffectLevelFast(guestSkinEffectController, "BlushLevel", 1, 5);
				continue;
			}
			if (UnityEngine.Random.value < 0.55f)
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "SweatLevel", 1, 5);
			}
			if (UnityEngine.Random.value < 0.6f)
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "BlushLevel", 1, 5);
			}
		}
	}

	private static void CleanupGuestSkinEffects()
	{
		guestSkinEffectCtrlCache.Clear();
		wasGuestInFinishSEff.Clear();
		initialSkinEffectApplied.Clear();
		nextKissEffectTime.Clear();
		nextSkinEffectTick = 0f;
	}

	private static readonly HashSet<ChaControl> guestActionFemales = new HashSet<ChaControl>();

	private static int guestActionFemalesFrame = -1;

	private static bool IsConfirmedGuestFemale(ChaControl cha)
	{
		if (cha == null || IsMainSideFemale(cha))
		{
			return false;
		}
		// CreateLookAt で同じフレームに登録されたペアも確かめる。
		if (femaleToPairMap.ContainsKey(cha))
		{
			return true;
		}
		int frameCount = Time.frameCount;
		if (frameCount != guestActionFemalesFrame)
		{
			guestActionFemalesFrame = frameCount;
			guestActionFemales.Clear();
			foreach (object action in activeGuestActions)
			{
				if (!KsApi.IsAlive(action))
				{
					continue;
				}
				ChaControl first = KsApi.PartnerCha(action);
				ChaControl second = KsApi.Cha(KsApi.Partner2(action));
				if (first != null && first.sex == 1)
				{
					guestActionFemales.Add(first);
				}
				if (second != null && second.sex == 1)
				{
					guestActionFemales.Add(second);
				}
			}
		}
		return guestActionFemales.Contains(cha);
	}

	private static List<ChaControl> GetHSceneFemales()
	{
		if (cachedHSceneProc == null)
		{
			return null;
		}
		Type sceneType = cachedHSceneProc.GetType();
		if (sceneType != hSceneLstFemaleType)
		{
			hSceneLstFemaleType = sceneType;
			fHSceneLstFemale = AccessTools.Field(sceneType, "lstFemale");
			if (fHSceneLstFemale != null && !typeof(List<ChaControl>).IsAssignableFrom(fHSceneLstFemale.FieldType))
			{
				fHSceneLstFemale = null;
			}
		}
		try
		{
			return fHSceneLstFemale?.GetValue(cachedHSceneProc) as List<ChaControl>;
		}
		catch (Exception ex)
		{
			fHSceneLstFemale = null;
			Log?.LogDebug("H シーンの lstFemale を取得できませんでした: " + ex.Message);
			return null;
		}
	}

	private static bool IsHSceneFemalesReady()
	{
		if (cachedHSceneProc == null)
		{
			cachedHSceneProc = FindHSceneObject();
		}
		List<ChaControl> females = GetHSceneFemales();
		// VR などで lstFemale が読めない場合も処理を続ける。
		return cachedHSceneProc == null || fHSceneLstFemale == null || (females != null && females.Count > 0);
	}

	private static readonly HashSet<ChaControl> mainSideFemales = new HashSet<ChaControl>();

	private static int mainSideFemalesFrame = -1;

	/// <summary>主役側の女性か（主役の女、3P の女２）。ブリッジの「招待キャラ」の処理から外す。H シーンの lstFemale に含まれる女性が該当する（招待キャラは含まれない）。</summary>
	private static bool IsMainSideFemale(ChaControl cha)
	{
		if (cha == null)
		{
			return false;
		}
		int frameCount = Time.frameCount;
		if (frameCount != mainSideFemalesFrame)
		{
			mainSideFemales.Clear();
			if (cachedHSceneProc == null)
			{
				cachedHSceneProc = FindHSceneObject();
			}
			ChaControl mainFemaleCha = GetMainFemaleCha();
			if (mainFemaleCha != null)
			{
				mainSideFemales.Add(mainFemaleCha);
			}
			List<ChaControl> females = GetHSceneFemales();
			// 読み込み中は同じフレームでも lstFemale に女性が追加される。
			if (cachedHSceneProc != null && (fHSceneLstFemale == null || (females != null && females.Count > 0)))
			{
				mainSideFemalesFrame = frameCount;
			}
			if (females != null)
			{
				foreach (ChaControl female in females)
				{
					if (female != null)
					{
						mainSideFemales.Add(female);
					}
				}
			}
		}
		return mainSideFemales.Contains(cha);
	}

	private static ChaControl GetMainFemaleCha()
	{
		if (!aiMainMemberSearched)
		{
			aiMainMemberSearched = true;
			tAIMain = KsApi.Find("Character.AIMain");
			if (tAIMain != null)
			{
				Type baseType = tAIMain;
				while (baseType != null && baseType != typeof(object))
				{
					FieldInfo[] fields = baseType.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					for (int i = 0; i < fields.Length; i++)
					{
						if (fields[i].FieldType == typeof(ChaControl))
						{
							fAIMainChaAuto = fields[i];
							break;
						}
					}
					if (fAIMainChaAuto != null)
					{
						break;
					}
					PropertyInfo[] properties = baseType.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					for (int j = 0; j < properties.Length; j++)
					{
						if (properties[j].PropertyType == typeof(ChaControl) && properties[j].GetIndexParameters().Length == 0)
						{
							pAIMainChaAuto = properties[j];
							break;
						}
					}
					if (pAIMainChaAuto != null)
					{
						break;
					}
					baseType = baseType.BaseType;
				}
			}
		}
		if (tAIMain != null && (fAIMainChaAuto != null || pAIMainChaAuto != null))
		{
			if (cachedAIMainObj == null && Time.time >= nextAIMainSearchTime)
			{
				nextAIMainSearchTime = Time.time + 1f;
				cachedAIMainObj = UnityEngine.Object.FindObjectOfType(tAIMain);
			}
			if (cachedAIMainObj != null)
			{
				ChaControl chaControl = ((fAIMainChaAuto != null) ? (fAIMainChaAuto.GetValue(cachedAIMainObj) as ChaControl) : (pAIMainChaAuto.GetValue(cachedAIMainObj, null) as ChaControl));
				if (chaControl != null)
				{
					return chaControl;
				}
			}
		}
		List<ChaControl> females = GetHSceneFemales();
		if (females != null && females.Count > 0 && females[0] != null)
		{
			return females[0];
		}
		if (registeredFemales.Count <= 0)
		{
			return null;
		}
		return registeredFemales[0];
	}

	private static bool IsCurrentGuestFemale(ChaControl female)
	{
		if (female == null || !female.gameObject.activeInHierarchy)
		{
			return false;
		}
		if (!aiGuestTypeSearched)
		{
			aiGuestTypeSearched = true;
			tAIGuest = KsApi.Find("Character.AIGuest");
		}
		if (tAIGuest != null)
		{
			Component component = female.GetComponent(tAIGuest);
			if (component != null)
			{
				Behaviour behaviour = component as Behaviour;
				if (!(behaviour == null))
				{
					return behaviour.enabled;
				}
				return true;
			}
		}
		if (registeredFemales.Count > 1)
		{
			return female != registeredFemales[0];
		}
		return false;
	}

	private static void TriggerGuestCreampieSkinEffect(ChaControl female, bool isAnal)
	{
		if (female == null)
		{
			return;
		}
		float time = Time.time;
		if (lastCreampieSkinTime.TryGetValue(female, out var value) && time - value < 2f)
		{
			return;
		}
		lastCreampieSkinTime[female] = time;
		Component guestSkinEffectController = GetGuestSkinEffectController(female);
		if (IsSkinEffectCtrlReady(guestSkinEffectController))
		{
			AddSkinEffectLevelFast(guestSkinEffectController, "SweatLevel", 1, 5);
			AddSkinEffectLevelFast(guestSkinEffectController, "BlushLevel", 1, 5);
			AddSkinEffectLevelFast(guestSkinEffectController, "TearLevel", 1, 3);
			if (isAnal)
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "AnalBukkakeLevel", 2, 5);
				Log.LogInfo(string.Format("[GuestSkinEffects] Anal Creampie (AnalBukkakeLevel) Applied to {0}", (female.fileParam != null) ? female.fileParam.fullname : "Guest"));
			}
			else
			{
				AddSkinEffectLevelFast(guestSkinEffectController, "BukkakeLevel", 2, 5);
				AddSkinEffectLevelFast(guestSkinEffectController, "PussyJuiceLevel", 1, 5);
				Log.LogInfo(string.Format("[GuestSkinEffects] Vaginal Creampie (BukkakeLevel) Applied to {0}", (female.fileParam != null) ? female.fileParam.fullname : "Guest"));
			}
		}
	}

	private static Transform GetMaleDanRootBone(ChaControl male)
	{
		if (male == null || male.objBodyBone == null)
		{
			return null;
		}
		if (danRootBoneCache.TryGetValue(male, out var value) && value != null)
		{
			return value;
		}
		Transform[] componentsInChildren = male.objBodyBone.GetComponentsInChildren<Transform>(includeInactive: true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (componentsInChildren[i] != null && componentsInChildren[i].name == "cm_J_dan_f_00")
			{
				danRootBoneCache[male] = componentsInChildren[i];
				return componentsInChildren[i];
			}
		}
		return null;
	}

	private static float CalcSafePenetrationDanScale(ChaControl male, Transform targetBone, float baseScale, float maxDepthAllowance, float minScaleClamp)
	{
		if (male == null || targetBone == null)
		{
			return baseScale;
		}
		Transform maleDanRootBone = GetMaleDanRootBone(male);
		Transform maleDanTipBone = GetMaleDanTipBone(male);
		if (maleDanRootBone == null || maleDanTipBone == null)
		{
			return baseScale;
		}
		float num = Vector3.Distance(maleDanRootBone.position, targetBone.position);
		float num2 = Vector3.Distance(maleDanRootBone.position, maleDanTipBone.position);
		if (num2 <= 0.01f)
		{
			return baseScale;
		}
		float num3 = num + maxDepthAllowance;
		if (num2 > num3)
		{
			float num4 = num3 / num2;
			return Mathf.Clamp(baseScale * num4, minScaleClamp, baseScale);
		}
		return baseScale;
	}

	private static void ClampGuestDanBones(ChaControl male, Transform targetBone, float maxDepthAllowance)
	{
		if (male == null || male.objBodyBone == null || targetBone == null)
		{
			return;
		}
		Transform maleDanRootBone = GetMaleDanRootBone(male);
		if (maleDanRootBone == null)
		{
			return;
		}
		if (!danChainCache.TryGetValue(male, out var value) || value == null)
		{
			List<Transform> list = new List<Transform>();
			Transform[] componentsInChildren = male.objBodyBone.GetComponentsInChildren<Transform>(includeInactive: true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				if (componentsInChildren[i] != null && (componentsInChildren[i].name.StartsWith("cm_J_dan1") || componentsInChildren[i].name == "cm_J_dan_f_top"))
				{
					list.Add(componentsInChildren[i]);
				}
			}
			value = list.ToArray();
			danChainCache[male] = value;
		}
		Vector3 position = maleDanRootBone.position;
		float num = Vector3.Distance(position, targetBone.position) + maxDepthAllowance;
		float num2 = num * num;
		Transform[] array = value;
		foreach (Transform transform in array)
		{
			if (!(transform == null))
			{
				Vector3 vector = transform.position - position;
				float sqrMagnitude = vector.sqrMagnitude;
				if (sqrMagnitude > num2 && sqrMagnitude > 1E-05f)
				{
					transform.position = position + vector.normalized * num;
				}
			}
		}
	}

	private static bool IsSkinEffectCtrlReady(Component ctrl)
	{
		if (ctrl == null)
		{
			return false;
		}
		if (!skinKsoxSearched)
		{
			skinKsoxSearched = true;
			fSkinKsox = AccessTools.Field(ctrl.GetType(), "_ksox");
		}
		if (!(fSkinKsox == null))
		{
			return fSkinKsox.GetValue(ctrl) != null;
		}
		return true;
	}

	private static void AddSkinEffectLevelFast(Component ctrl, string propName, int addAmount, int maxLimit)
	{
		if (ctrl == null)
		{
			return;
		}
		if (!skinPropCache.TryGetValue(propName, out var value))
		{
			value = AccessTools.Property(ctrl.GetType(), propName);
			skinPropCache[propName] = value;
		}
		if (value == null || !value.CanRead || !value.CanWrite)
		{
			return;
		}
		int num = (int)value.GetValue(ctrl, null);
		if (num < maxLimit)
		{
			int num2 = Mathf.Min(maxLimit, num + addAmount);
			if (num2 != num)
			{
				value.SetValue(ctrl, num2, null);
				if (cfgSkinRefreshTextures != null && cfgSkinRefreshTextures.Value)
				{
					skinDirty.Add(ctrl);
				}
			}
		}
	}

	private static string GetPoseOffsetsFilePath()
	{
		return Path.Combine(Paths.ConfigPath, "KsPlugBPGuestBridge_Offsets.txt");
	}

	private static void LoadPoseOffsetsFromFile()
	{
		poseOffsetDict.Clear();
		poseOffsetsLoaded = true;
		string poseOffsetsFilePath = GetPoseOffsetsFilePath();
		try
		{
			if (!File.Exists(poseOffsetsFilePath))
			{
				string contents = "# KsPlugBPGuestBridge 体位別オフセット設定ファイル\r\n# 書式: 体位ベース名 = 男X, 男Y, 男Z, 男RotY, ペニスX, ペニスY, ペニスZ, ペニス長さ倍率, 男RotX, ペニスRotX\r\n";
				File.WriteAllText(poseOffsetsFilePath, contents, Encoding.UTF8);
				return;
			}
			string[] array = File.ReadAllLines(poseOffsetsFilePath, Encoding.UTF8);
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Trim();
				if (string.IsNullOrEmpty(text) || text.StartsWith("#") || text.StartsWith("//"))
				{
					continue;
				}
				int num = text.IndexOf('=');
				if (num <= 0)
				{
					continue;
				}
				string key = text.Substring(0, num).Trim();
				string[] array2 = text.Substring(num + 1).Split(',');
				if (array2.Length >= 8)
				{
					PoseOffsetData poseOffsetData = new PoseOffsetData();
					float.TryParse(array2[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.malePosX);
					float.TryParse(array2[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.malePosY);
					float.TryParse(array2[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.malePosZ);
					float.TryParse(array2[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.maleRotY);
					float.TryParse(array2[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.penPosX);
					float.TryParse(array2[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.penPosY);
					float.TryParse(array2[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.penPosZ);
					if (!float.TryParse(array2[7].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.penScale))
					{
						poseOffsetData.penScale = 1f;
					}
					if (array2.Length >= 9)
					{
						float.TryParse(array2[8].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.maleRotX);
					}
					if (array2.Length >= 10)
					{
						float.TryParse(array2[9].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out poseOffsetData.penRotX);
					}
					poseOffsetDict[key] = poseOffsetData;
				}
			}
			Log.LogInfo($"[PoseOffset] Loaded {poseOffsetDict.Count} pose offsets from {poseOffsetsFilePath}");
		}
		catch (Exception ex)
		{
			Log.LogError("[PoseOffset] Load Error: " + ex.Message);
		}
	}

	private static void SavePoseOffsetsToFile()
	{
		try
		{
			List<string> list = new List<string>();
			foreach (KeyValuePair<string, PoseOffsetData> item in poseOffsetDict)
			{
				PoseOffsetData value = item.Value;
				if (value != null)
				{
					list.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1:F4},{2:F4},{3:F4},{4:F2},{5:F4},{6:F4},{7:F4},{8:F3},{9:F2},{10:F2}", item.Key, value.malePosX, value.malePosY, value.malePosZ, value.maleRotY, value.penPosX, value.penPosY, value.penPosZ, value.penScale, value.maleRotX, value.penRotX));
				}
			}
			string text = Path.Combine(Paths.ConfigPath, "KsPlugBPGuestBridge_Offsets.txt");
			File.WriteAllLines(text, list.ToArray(), Encoding.UTF8);
			Log.LogInfo("[PoseOffset] Saved offsets to " + text);
		}
		catch (Exception ex)
		{
			Log.LogWarning("[PoseOffset] Save error: " + ex.Message);
		}
	}

	private static string ExtractPoseBaseKey(ChaControl female)
	{
		if (female == null)
		{
			return "";
		}
		Animator animBody = female.animBody;
		int num = ((animBody != null && animBody.runtimeAnimatorController != null) ? animBody.runtimeAnimatorController.GetInstanceID() : 0);
		int key = (female.GetInstanceID() * 31) ^ num;
		if (poseBaseKeyCache.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
		{
			return value;
		}
		string text = "";
		if (!aiGuestTypeSearched)
		{
			aiGuestTypeSearched = true;
			tAIGuest = KsApi.Find("Character.AIGuest");
		}
		if (tAIGuest != null)
		{
			Component component = female.GetComponent(tAIGuest);
			if (component != null)
			{
				if (cachedAIGuestFields == null)
				{
					cachedAIGuestFields = tAIGuest.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				}
				object obj = null;
				for (int i = 0; i < cachedAIGuestFields.Length; i++)
				{
					object value2 = cachedAIGuestFields[i].GetValue(component);
					if (value2 != null && KsApi.IsGuestAction(value2))
					{
						obj = value2;
						break;
					}
				}
				if (obj != null)
				{
					object leaderObj = KsApi.Leader(obj);
					object obj2 = ((!KsApi.IsLeader(obj) && leaderObj != null) ? leaderObj : obj);
					guestActiveActionMap[female] = obj2;
					object obj3 = Traverse.Create(obj2).Property("Anim").GetValue() ?? Traverse.Create(obj2).Field("anim").GetValue();
					if (obj3 != null)
					{
						Traverse traverse = Traverse.Create(obj3);
						string[] array = new string[5] { "plugName", "asset", "file", "name", "id" };
						for (int j = 0; j < array.Length; j++)
						{
							string text2 = (traverse.Field(array[j]).GetValue() as string) ?? (traverse.Property(array[j]).GetValue() as string);
							if (!string.IsNullOrEmpty(text2))
							{
								int num2 = text2.LastIndexOf('/');
								string text3 = ((num2 >= 0) ? text2.Substring(num2 + 1) : text2);
								if (text3.EndsWith(".unity3d", StringComparison.OrdinalIgnoreCase))
								{
									text3 = text3.Substring(0, text3.Length - 8);
								}
								text3 = StripMotionSuffix(text3);
								if (IsValidPoseIdFormat(text3))
								{
									text = text3;
									break;
								}
							}
						}
					}
				}
			}
		}
		if (string.IsNullOrEmpty(text))
		{
			text = ExtractPoseFromAnimator(animBody);
		}
		if (string.IsNullOrEmpty(text) && femaleToPairMap.TryGetValue(female, out var value3) && value3 != null && value3.male != null)
		{
			text = ExtractPoseFromAnimator(value3.male.animBody);
		}
		if (!string.IsNullOrEmpty(text))
		{
			poseBaseKeyCache[key] = text;
		}
		return text;
	}

	private static void SyncEditorSlidersWithPose(string fullPoseKey)
	{
		if (string.IsNullOrEmpty(fullPoseKey))
		{
			return;
		}
		if (!poseOffsetDict.TryGetValue(fullPoseKey, out var value) || value == null)
		{
			string text = StripStageSuffix(fullPoseKey);
			if (text == fullPoseKey || !poseOffsetDict.TryGetValue(text, out value) || value == null)
			{
				value = new PoseOffsetData();
			}
		}
		currentEditData = new PoseOffsetData
		{
			malePosX = value.malePosX,
			malePosY = value.malePosY,
			malePosZ = value.malePosZ,
			maleRotX = value.maleRotX,
			maleRotY = value.maleRotY,
			penPosX = value.penPosX,
			penPosY = value.penPosY,
			penPosZ = value.penPosZ,
			penRotX = value.penRotX,
			penScale = value.penScale
		};
	}

	private static PoseOffsetData GetLivePoseOffset(string fullPoseKey)
	{
		if (string.IsNullOrEmpty(fullPoseKey))
		{
			return null;
		}
		string text = StripStageSuffix(fullPoseKey);
		PoseOffsetData value = null;
		if (fullPoseKey == lastTrackedPoseKey)
		{
			value = currentEditData;
			if (isUserEditingSliders)
			{
				PoseOffsetData poseOffsetData = new PoseOffsetData
				{
					malePosX = value.malePosX,
					malePosY = value.malePosY,
					malePosZ = value.malePosZ,
					maleRotX = value.maleRotX,
					maleRotY = value.maleRotY,
					penPosX = value.penPosX,
					penPosY = value.penPosY,
					penPosZ = value.penPosZ,
					penRotX = value.penRotX,
					penScale = value.penScale
				};
				smoothedPoseOffsets[text] = poseOffsetData;
				return poseOffsetData;
			}
		}
		else if (!poseOffsetDict.TryGetValue(fullPoseKey, out value))
		{
			if (text != fullPoseKey)
			{
				poseOffsetDict.TryGetValue(text, out value);
			}
			if (value == null && (text.EndsWith("_M1") || text.EndsWith("_M2")))
			{
				string text2 = text.Substring(0, text.Length - 3);
				string text3 = ((text.Length < fullPoseKey.Length) ? fullPoseKey.Substring(text.Length) : "");
				if (!string.IsNullOrEmpty(text3))
				{
					poseOffsetDict.TryGetValue(text2 + text3, out value);
				}
				if (value == null)
				{
					poseOffsetDict.TryGetValue(text2, out value);
				}
			}
		}
		if (smoothedPoseOffsets.TryGetValue(text, out var value2) && value2 != null)
		{
			if (lastSmoothedFrame != Time.frameCount)
			{
				lastSmoothedFrame = Time.frameCount;
				PoseOffsetData poseOffsetData2 = value ?? new PoseOffsetData();
				float t = 1f - Mathf.Exp(-5.5f * Time.deltaTime);
				value2.malePosX = Mathf.Lerp(value2.malePosX, poseOffsetData2.malePosX, t);
				value2.malePosY = Mathf.Lerp(value2.malePosY, poseOffsetData2.malePosY, t);
				value2.malePosZ = Mathf.Lerp(value2.malePosZ, poseOffsetData2.malePosZ, t);
				value2.maleRotX = Mathf.LerpAngle(value2.maleRotX, poseOffsetData2.maleRotX, t);
				value2.maleRotY = Mathf.LerpAngle(value2.maleRotY, poseOffsetData2.maleRotY, t);
				value2.penPosX = Mathf.Lerp(value2.penPosX, poseOffsetData2.penPosX, t);
				value2.penPosY = Mathf.Lerp(value2.penPosY, poseOffsetData2.penPosY, t);
				value2.penPosZ = Mathf.Lerp(value2.penPosZ, poseOffsetData2.penPosZ, t);
				value2.penRotX = Mathf.LerpAngle(value2.penRotX, poseOffsetData2.penRotX, t);
				value2.penScale = Mathf.Lerp(value2.penScale, poseOffsetData2.penScale, t);
			}
			return value2;
		}
		if (value == null)
		{
			return null;
		}
		value2 = new PoseOffsetData
		{
			malePosX = value.malePosX,
			malePosY = value.malePosY,
			malePosZ = value.malePosZ,
			maleRotX = value.maleRotX,
			maleRotY = value.maleRotY,
			penPosX = value.penPosX,
			penPosY = value.penPosY,
			penPosZ = value.penPosZ,
			penRotX = value.penRotX,
			penScale = value.penScale
		};
		smoothedPoseOffsets[text] = value2;
		return value2;
	}

	private static string BuildFullPoseKey(string basePoseKey, bool isMmf, int slotIndex)
	{
		if (string.IsNullOrEmpty(basePoseKey))
		{
			return "";
		}
		if (!isMmf)
		{
			return basePoseKey;
		}
		return basePoseKey + ((slotIndex == 2) ? "_M2" : "_M1");
	}

	private static void ApplyPoseOffsetToMale(ChaControl male, ChaControl female, PoseOffsetData offset)
	{
		if (!(male == null) && !(female == null) && offset != null)
		{
			Transform cachedHeightNode = GetCachedHeightNode(male);
			if (!(cachedHeightNode == null))
			{
				Vector3 vector = female.transform.TransformVector(new Vector3(offset.malePosX, offset.malePosY, offset.malePosZ));
				cachedHeightNode.localPosition = ((cachedHeightNode.parent != null) ? cachedHeightNode.parent.InverseTransformVector(vector) : vector);
				cachedHeightNode.localEulerAngles = new Vector3(offset.maleRotX, offset.maleRotY, 0f);
			}
		}
	}

	private static Transform GetCachedHeightNode(ChaControl cha)
	{
		if (cha == null)
		{
			return null;
		}
		if (maleHeightNodeCache.TryGetValue(cha, out var value) && value != null)
		{
			return value;
		}
		value = KsApi.FindInCha(cha, "cf_n_height");
		if (value == null && cha.objTop != null)
		{
			value = cha.objTop.transform;
		}
		if (value != null)
		{
			maleHeightNodeCache[cha] = value;
		}
		return value;
	}

	private static bool DelayGuestFinish_Prefix(object __instance, ref IEnumerator __result)
	{
		if (__instance == null)
		{
			return true;
		}
		if (__instance == finishBypassInstance)
		{
			return true;
		}
		if (heldFinishAlive.TryGetValue(__instance, out var heldAt) && Time.time - heldAt < 0.5f)
		{
			__result = EmptyEnumerator();
			return false;
		}
		bool flag = isGuestPosePaused;
		float durationMultiplierForAction = GetDurationMultiplierForAction(__instance);
		LogGuestDiag("IE_Finish の呼び出し（倍率 " + durationMultiplierForAction.ToString("F2") + "、一時停止 " + flag + "）: " + DescribeGuestAction(__instance));
		if (!flag && durationMultiplierForAction <= 1.05f)
		{
			return true;
		}
		if (!actionStartTimes.TryGetValue(__instance, out var value))
		{
			value = Time.time;
			actionStartTimes[__instance] = value;
		}
		float num = ((durationMultiplierForAction > 1.05f) ? Mathf.Max(30f, 15f * (durationMultiplierForAction - 1f)) : 0f);
		if (flag || Time.time - value < num)
		{
			LogGuestDiag("IE_Finish を保持します（経過 " + (Time.time - value).ToString("F1") + "秒 / 目標 " + num.ToString("F1") + "秒）");
			heldFinishAlive[__instance] = Time.time;
			__result = HoldFinishUntilReady(__instance, value, num);
			return false;
		}
		LogGuestDiag("IE_Finish を原型に通します");
		actionStartTimes.Remove(__instance);
		heldFinishAlive.Remove(__instance);
		return true;
	}

	private static IEnumerator EmptyEnumerator()
	{
		yield break;
	}

	private static object finishBypassInstance;

	private static readonly Dictionary<object, float> heldFinishAlive = new Dictionary<object, float>();

	private static void StateDuration_Postfix(ref float __result)
	{
		if (float.IsNaN(__result) || float.IsInfinity(__result))
		{
			LogGuestDiag("StateDuration が異常値（" + __result + "、一時停止 " + isGuestPosePaused + "）。2秒に置き換えます");
			__result = 2f;
		}
		else if (isGuestPosePaused)
		{
			LogGuestDiag("StateDuration（一時停止中）= " + __result.ToString("F2"));
		}
	}

	private static IEnumerator HoldFinishUntilReady(object actionInstance, float startTime, float targetDuration)
	{
		UnityEngine.Object uObj = actionInstance as UnityEngine.Object;
		while (actionInstance != null && (uObj == null || uObj != null))
		{
			heldFinishAlive[actionInstance] = Time.time;
			if (isGuestPosePaused)
			{
				startTime += Time.deltaTime;
				actionStartTimes[actionInstance] = startTime;
				yield return null;
				continue;
			}
			if (Time.time - startTime >= targetDuration)
			{
				break;
			}
			yield return null;
		}
		if (actionInstance == null || (!(uObj == null) && !(uObj != null)))
		{
			yield break;
		}
		actionStartTimes.Remove(actionInstance);
		heldFinishAlive.Remove(actionInstance);
		LogGuestDiag("保持を解除し、IE_Finish を再度呼びます");
		MethodInfo methodInfo = AccessTools.Method(actionInstance.GetType(), "IE_Finish");
		IEnumerator orig = null;
		if (methodInfo != null)
		{
			finishBypassInstance = actionInstance;
			try
			{
				orig = methodInfo.Invoke(actionInstance, null) as IEnumerator;
			}
			finally
			{
				finishBypassInstance = null;
			}
		}
		if (orig != null)
		{
			while (orig.MoveNext())
			{
				yield return orig.Current;
			}
		}
	}

	private static bool GuardGuestLookAtUpdate_Prefix(int maleNum)
	{
		if (isInternalCall)
		{
			return true;
		}
		if (guestPairs.Count > 0)
		{
			foreach (GuestPairState value in guestPairs.Values)
			{
				if (value != null && value.maleIdx == maleNum)
				{
					return false;
				}
			}
			return true;
		}
		return true;
	}

	private void Update()
	{
		if (!IsHSceneActive())
		{
			return;
		}
		if (Time.frameCount % 180 == 0)
		{
			ChaControl[] array = UnityEngine.Object.FindObjectsOfType<ChaControl>();
			if (array != null && array.Length != 0)
			{
				ChaControl chaControl = null;
				ChaControl chaControl2 = null;
				ChaControl[] array2 = array;
				foreach (ChaControl chaControl3 in array2)
				{
					if (!(chaControl3 != null) || !chaControl3.gameObject.activeInHierarchy)
					{
						continue;
					}
					if (chaControl3.sex == 0)
					{
						if (!registeredMales.Contains(chaControl3))
						{
							chaControl = chaControl3;
						}
					}
					else if (chaControl3.sex == 1 && !registeredFemales.Contains(chaControl3))
					{
						chaControl2 = chaControl3;
					}
				}
				if (chaControl != null || chaControl2 != null)
				{
					SyncAllCharacters(chaControl, chaControl2);
				}
			}
		}
		if (cfgHotkeyToggleGui != null && cfgHotkeyToggleGui.Value.IsDown())
		{
			showPoseEditorGui = !showPoseEditorGui;
		}
		if (cfgHotkeyTogglePause != null && cfgHotkeyTogglePause.Value.IsDown())
		{
			SetGuestPosePaused(!isGuestPosePaused);
		}
	}

	private void OnGUI()
	{
		if (!showPoseEditorGui)
		{
			return;
		}
		int depth = GUI.depth;
		GUI.depth = -100;
		Rect position = poseEditorWindowRect;
		if (position.height < 430f)
		{
			position.height = 430f;
			poseEditorWindowRect = position;
		}
		Rect position2 = new Rect(position.x, position.y, position.width, 26f);
		Event current = Event.current;
		if (current != null)
		{
			if (current.type == EventType.MouseDown && current.button == 0 && position2.Contains(current.mousePosition))
			{
				isDraggingWindow = true;
				dragOffset = current.mousePosition - new Vector2(position.x, position.y);
				current.Use();
			}
			else if (current.type == EventType.MouseUp && current.button == 0)
			{
				if (isDraggingWindow && cfgEditorWinPos != null)
				{
					cfgEditorWinPos.Value = SpotProps.FormatPos(poseEditorWindowRect);
				}
				isDraggingWindow = false;
			}
			else if (current.type == EventType.MouseDrag && isDraggingWindow)
			{
				position.x = Mathf.Clamp(current.mousePosition.x - dragOffset.x, 0f, (float)Screen.width - position.width);
				position.y = Mathf.Clamp(current.mousePosition.y - dragOffset.y, 0f, (float)Screen.height - position.height);
				poseEditorWindowRect = position;
				current.Use();
			}
		}
		GUI.color = new Color(0.12f, 0.12f, 0.15f, 0.94f);
		GUI.Box(position, GUIContent.none);
		GUI.color = Color.white;
		GUI.Box(position2, "≡ バディ体位オフセット調整 (ここをドラッグ)");
		GUILayout.BeginArea(new Rect(position.x + 10f, position.y + 30f, position.width - 20f, position.height - 36f));
		GUILayout.BeginVertical();
		string text = lastTrackedPoseKey;
		string text2 = (string.IsNullOrEmpty(text) ? "(未検出)" : text);
		string text3 = "";
		if (!string.IsNullOrEmpty(text))
		{
			if (text.EndsWith("_W"))
			{
				text3 = " [弱]";
			}
			else if (text.EndsWith("_S"))
			{
				text3 = " [強]";
			}
			else if (text.EndsWith("_O"))
			{
				text3 = " [スパート]";
			}
			else if (text.EndsWith("_I"))
			{
				text3 = " [待機]";
			}
			else if (text.EndsWith("_F"))
			{
				text3 = " [絶頂]";
			}
		}
		string japanesePoseName = GetJapanesePoseName(StripStageSuffix(text).Replace("_M1", "").Replace("_M2", ""));
		GUILayout.Label("対象体位: " + text2 + (string.IsNullOrEmpty(japanesePoseName) ? text3 : (" (" + japanesePoseName + text3 + ")")));
		GUI.backgroundColor = (isGuestPosePaused ? new Color(1f, 0.45f, 0.45f) : Color.white);
		if (GUILayout.Button(isGuestPosePaused ? "■ 一時停止中 (クリック / F8で再開)" : "▶ 再生中 (クリック / F8で一時停止)", GUILayout.Height(26f)))
		{
			SetGuestPosePaused(!isGuestPosePaused);
		}
		GUI.backgroundColor = Color.white;
		GUILayout.BeginHorizontal();
		GUILayout.Label("MMF対象:", GUILayout.Width(65f));
		if (GUILayout.Toggle(editMmfSlotMode == 0, "自動", "Button"))
		{
			editMmfSlotMode = 0;
		}
		if (GUILayout.Toggle(editMmfSlotMode == 1, "男1(膣)", "Button"))
		{
			editMmfSlotMode = 1;
		}
		if (GUILayout.Toggle(editMmfSlotMode == 2, "男2(尻)", "Button"))
		{
			editMmfSlotMode = 2;
		}
		GUILayout.EndHorizontal();
		GUILayout.Space(6f);
		currentEditData.malePosX = DrawSliderRow("男 左右(X)", currentEditData.malePosX, -0.4f, 0.4f, 0f, "F3");
		currentEditData.malePosY = DrawSliderRow("男 上下(Y)", currentEditData.malePosY, -0.4f, 0.4f, 0f, "F3");
		currentEditData.malePosZ = DrawSliderRow("男 前後(Z)", currentEditData.malePosZ, -0.4f, 0.4f, 0f, "F3");
		currentEditData.maleRotX = DrawSliderRow("男 縦傾(X)", currentEditData.maleRotX, -45f, 45f, 0f, "F1");
		currentEditData.maleRotY = DrawSliderRow("男 向き(Y)", currentEditData.maleRotY, -45f, 45f, 0f, "F1");
		GUILayout.Space(4f);
		currentEditData.penPosX = DrawSliderRow("竿 左右(X)", currentEditData.penPosX, -0.05f, 0.05f, 0f, "F3");
		currentEditData.penPosY = DrawSliderRow("竿 上下(Y)", currentEditData.penPosY, -0.05f, 0.05f, 0f, "F3");
		currentEditData.penPosZ = DrawSliderRow("竿 前後(Z)", currentEditData.penPosZ, -0.05f, 0.05f, 0f, "F3");
		currentEditData.penRotX = DrawSliderRow("竿 縦角(X)", currentEditData.penRotX, -45f, 45f, 0f, "F1");
		currentEditData.penScale = DrawSliderRow("ペニス長さ", currentEditData.penScale, 0.5f, 1.5f, 1f, "F2");
		GUILayout.Space(8f);
		GUILayout.BeginHorizontal();
		GUI.backgroundColor = new Color(0.55f, 1f, 0.55f);
		if (GUILayout.Button("保存", GUILayout.Height(26f)) && !string.IsNullOrEmpty(lastTrackedPoseKey))
		{
			PoseOffsetData value = new PoseOffsetData
			{
				malePosX = currentEditData.malePosX,
				malePosY = currentEditData.malePosY,
				malePosZ = currentEditData.malePosZ,
				maleRotX = currentEditData.maleRotX,
				maleRotY = currentEditData.maleRotY,
				penPosX = currentEditData.penPosX,
				penPosY = currentEditData.penPosY,
				penPosZ = currentEditData.penPosZ,
				penRotX = currentEditData.penRotX,
				penScale = currentEditData.penScale
			};
			poseOffsetDict[lastTrackedPoseKey] = value;
			SavePoseOffsetsToFile();
			Log.LogMessage("[PoseOffset] 保存しました: " + lastTrackedPoseKey);
		}
		GUI.backgroundColor = new Color(0.55f, 0.85f, 1f);
		if (GUILayout.Button("全段階保存", GUILayout.Height(26f)) && !string.IsNullOrEmpty(lastTrackedPoseKey))
		{
			string text4 = StripStageSuffix(lastTrackedPoseKey);
			string[] array = new string[6] { "", "_W", "_S", "_O", "_I", "_F" };
			for (int i = 0; i < array.Length; i++)
			{
				poseOffsetDict[text4 + array[i]] = new PoseOffsetData
				{
					malePosX = currentEditData.malePosX,
					malePosY = currentEditData.malePosY,
					malePosZ = currentEditData.malePosZ,
					maleRotX = currentEditData.maleRotX,
					maleRotY = currentEditData.maleRotY,
					penPosX = currentEditData.penPosX,
					penPosY = currentEditData.penPosY,
					penPosZ = currentEditData.penPosZ,
					penRotX = currentEditData.penRotX,
					penScale = currentEditData.penScale
				};
			}
			SavePoseOffsetsToFile();
			Log.LogMessage("[PoseOffset] 全段階に一括保存しました: " + text4);
		}
		GUI.backgroundColor = Color.white;
		if (GUILayout.Button("再読込", GUILayout.Height(26f)))
		{
			LoadPoseOffsetsFromFile();
			if (!string.IsNullOrEmpty(lastTrackedPoseKey))
			{
				SyncEditorSlidersWithPose(lastTrackedPoseKey);
			}
		}
		if (GUILayout.Button("リセット", GUILayout.Height(26f)))
		{
			currentEditData = new PoseOffsetData();
		}
		if (GUILayout.Button("閉じる", GUILayout.Height(26f)))
		{
			showPoseEditorGui = false;
		}
		GUILayout.EndHorizontal();
		GUILayout.EndVertical();
		GUILayout.EndArea();
		SpotProps.DrawGui();
		GUI.depth = depth;
	}

	private static float DrawSliderRow(string label, float val, float min, float max, float defVal, string fmt)
	{
		float a = val;
		GUILayout.BeginHorizontal();
		GUILayout.Label(label, GUILayout.Width(68f));
		val = GUILayout.HorizontalSlider(val, min, max, GUILayout.ExpandWidth(expand: true));
		GUILayout.Label(val.ToString(fmt), GUILayout.Width(44f));
		if (GUILayout.Button("0", GUILayout.Width(22f)))
		{
			val = defVal;
		}
		GUILayout.EndHorizontal();
		if (!Mathf.Approximately(a, val))
		{
			isUserEditingSliders = true;
		}
		return val;
	}

	private static Transform[] GetCachedFemaleHoleBones(ChaControl female)
	{
		if (female == null || female.objBodyBone == null)
		{
			return null;
		}
		if (femaleHoleBonesCache.TryGetValue(female, out var value) && value != null && value.Length >= 2 && value[0] != null && value[1] != null)
		{
			return value;
		}
		Transform transform = KsApi.FindInCha(female, "k_f_kokan_00");
		Transform transform2 = KsApi.FindInCha(female, "k_f_ana_00");
		if (transform != null || transform2 != null)
		{
			value = new Transform[2] { transform, transform2 };
			femaleHoleBonesCache[female] = value;
			return value;
		}
		return null;
	}

	private static Transform GetOffsetPenTarget(Transform baseTarget, ChaControl female, PoseOffsetData offset, int slotIndex)
	{
		if (baseTarget == null || female == null || offset == null)
		{
			return baseTarget;
		}
		if (baseTarget.name.StartsWith("GuestCustomPenTarget_") && baseTarget.parent != null)
		{
			baseTarget = baseTarget.parent;
		}
		float num = Mathf.Clamp(offset.penPosX, -0.2f, 0.2f);
		float num2 = Mathf.Clamp(offset.penPosY, -0.2f, 0.2f);
		float num3 = Mathf.Clamp(offset.penPosZ, -0.2f, 0.2f);
		if (Mathf.Approximately(num, 0f) && Mathf.Approximately(num2, 0f) && Mathf.Approximately(num3, 0f))
		{
			return baseTarget;
		}
		string n = ((slotIndex == 2) ? "GuestCustomPenTarget_M2" : "GuestCustomPenTarget_M1");
		Transform transform = baseTarget.Find(n);
		if (transform == null)
		{
			transform = new GameObject(n).transform;
			transform.SetParent(baseTarget, worldPositionStays: false);
		}
		Vector3 vector = female.transform.TransformDirection(new Vector3(num, num2, num3));
		Vector3 position = baseTarget.position + vector;
		if (!float.IsNaN(position.x) && !float.IsNaN(position.y) && !float.IsNaN(position.z))
		{
			transform.position = position;
			transform.rotation = baseTarget.rotation;
		}
		return transform;
	}

	private static void SlideGuestPenisBones_Postfix(string currentMotion, int maleNum, int femaleNum)
	{
		if (guestPairs.Count == 0 || (currentMotion != "Insert" && currentMotion != "Anal" && currentMotion != "Mouth") || maleNum < 0 || maleNum >= registeredMales.Count || femaleNum < 0 || femaleNum >= registeredFemales.Count)
		{
			return;
		}
		ChaControl chaControl = registeredMales[maleNum];
		ChaControl chaControl2 = registeredFemales[femaleNum];
		if (chaControl == null || chaControl2 == null || chaControl.objBodyBone == null || !guestPairs.TryGetValue(chaControl, out var value) || value == null || value.partner != chaControl2)
		{
			return;
		}
		bool flag = false;
		int slotIndex = ((!(currentMotion == "Anal")) ? 1 : 2);
		foreach (GuestPairState value3 in guestPairs.Values)
		{
			if (value3 != null && value3 != value && value3.partner == chaControl2)
			{
				flag = true;
				if (value3.targetMode == "Insert" && currentMotion != "Insert")
				{
					slotIndex = 2;
				}
				else if (value3.targetMode == currentMotion && maleNum > value3.maleIdx)
				{
					slotIndex = 2;
				}
			}
		}
		ChaControl mainFemaleCha = GetMainFemaleCha();
		ChaControl chaControl3 = ((registeredMales.Count > 0) ? registeredMales[0] : null);
		if (!flag && mainFemaleCha != null && chaControl2 == mainFemaleCha && chaControl3 != null && chaControl3 != chaControl && (chaControl3.transform.position - mainFemaleCha.transform.position).sqrMagnitude < 0.7225f)
		{
			flag = true;
			slotIndex = 2;
		}
		PoseOffsetData livePoseOffset = GetLivePoseOffset(BuildFullPoseKeyWithStage(chaControl2, ExtractPoseBaseKey(chaControl2), flag, slotIndex));
		if (livePoseOffset == null)
		{
			return;
		}
		float num = Mathf.Clamp(livePoseOffset.penPosX, -0.2f, 0.2f);
		float num2 = Mathf.Clamp(livePoseOffset.penPosY, -0.2f, 0.2f);
		float num3 = Mathf.Clamp(livePoseOffset.penPosZ, -0.2f, 0.2f);
		float num4 = Mathf.Clamp(livePoseOffset.penRotX, -60f, 60f);
		bool flag2 = !Mathf.Approximately(num, 0f) || !Mathf.Approximately(num2, 0f) || !Mathf.Approximately(num3, 0f);
		bool flag3 = !Mathf.Approximately(num4, 0f);
		if (!flag2 && !flag3)
		{
			return;
		}
		if (!danAllBonesCache.TryGetValue(chaControl, out var value2) || value2 == null)
		{
			List<Transform> list = new List<Transform>();
			Transform[] componentsInChildren = chaControl.objBodyBone.GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren)
			{
				if (transform != null && (transform.name == "cm_J_dan100_00" || transform.name == "cm_J_dan_s"))
				{
					list.Add(transform);
				}
			}
			value2 = list.ToArray();
			danAllBonesCache[chaControl] = value2;
		}
		if (flag2)
		{
			Vector3 vector = chaControl2.transform.TransformDirection(new Vector3(num, num2, num3));
			if (!float.IsNaN(vector.x) && !float.IsNaN(vector.y) && !float.IsNaN(vector.z))
			{
				for (int j = 0; j < value2.Length; j++)
				{
					if (value2[j] != null)
					{
						value2[j].position += vector;
					}
				}
			}
		}
		if (!flag3)
		{
			return;
		}
		for (int k = 0; k < value2.Length; k++)
		{
			if (value2[k] != null && value2[k].name == "cm_J_dan100_00")
			{
				value2[k].localRotation = value2[k].localRotation * Quaternion.Euler(num4, 0f, 0f);
			}
		}
	}

	private static string GetJapanesePoseName(string poseId)
	{
		if (string.IsNullOrEmpty(poseId))
		{
			return "";
		}
		if (jpPoseNameDict == null)
		{
			jpPoseNameDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			try
			{
				string[] array = new string[3]
				{
					Path.Combine(Paths.PluginPath, "ksPlug\\JP_poseNames.txt"),
					Path.Combine(Paths.PluginPath, "JP_poseNames.txt"),
					Path.Combine(Paths.ConfigPath, "JP_poseNames.txt")
				};
				for (int i = 0; i < array.Length; i++)
				{
					if (!File.Exists(array[i]))
					{
						continue;
					}
					string[] array2 = File.ReadAllLines(array[i]);
					for (int j = 0; j < array2.Length; j++)
					{
						string text = array2[j].Trim();
						int num = text.IndexOf("output[\"");
						int num2 = ((num >= 0) ? text.IndexOf("\"]", num + 8) : (-1));
						int num3 = ((num2 >= 0) ? text.IndexOf('=', num2) : (-1));
						if (num >= 0 && num2 > num && num3 > num2)
						{
							string text2 = text.Substring(num + 8, num2 - (num + 8)).Trim();
							string value = text.Substring(num3 + 1).Trim().TrimEnd(';')
								.Trim()
								.Trim('"');
							if (!string.IsNullOrEmpty(text2) && !string.IsNullOrEmpty(value))
							{
								jpPoseNameDict[text2] = value;
							}
						}
					}
					break;
				}
			}
			catch
			{
			}
		}
		if (jpPoseNameDict.TryGetValue(poseId, out var value2))
		{
			return value2;
		}
		return "";
	}

	private static string StripMotionSuffix(string raw)
	{
		if (string.IsNullOrEmpty(raw))
		{
			return "";
		}
		string[] array = new string[36]
		{
			"_A_IN_Start", "_A_IN_Loop", "_A_IN_A", "_A_OUT_Start", "_A_OUT_Loop", "_A_OUT_A", "_M_IN_Start", "_M_IN_Loop", "_M_IN_A", "_M_OUT_Start",
			"_M_OUT_Loop", "_M_OUT_A", "_IN_Start", "_IN_Loop", "_IN_A", "_OUT_Start", "_OUT_Loop", "_OUT_A", "_A_WLoop", "_A_SLoop",
			"_A_OLoop", "_M_WLoop", "_M_SLoop", "_M_OLoop", "_WLoop", "_SLoop", "_OLoop", "_Idle", "_Finish", "_Orgasm",
			"_SLoop1", "_SLoop2", "_WLoop1", "_WLoop2", "_OLoop1", "_OLoop2"
		};
		for (int i = 0; i < array.Length; i++)
		{
			if (raw.EndsWith(array[i], StringComparison.OrdinalIgnoreCase))
			{
				return raw.Substring(0, raw.Length - array[i].Length);
			}
		}
		return raw;
	}

	private static bool IsValidPoseIdFormat(string id)
	{
		if (!string.IsNullOrEmpty(id) && id.Length >= 3 && !id.Equals("Idle", StringComparison.OrdinalIgnoreCase) && !id.Equals("InsertIdle", StringComparison.OrdinalIgnoreCase) && !id.Equals("Stop_Idle", StringComparison.OrdinalIgnoreCase) && !id.Equals("Oral_Idle", StringComparison.OrdinalIgnoreCase) && id.IndexOf("Loop", StringComparison.OrdinalIgnoreCase) < 0 && id.IndexOf("Drop", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return id.IndexOf("Pull", StringComparison.OrdinalIgnoreCase) < 0;
		}
		return false;
	}

	private static void Service_IE_Service_Prefix(object __instance)
	{
		if (__instance != null && !activeGuestActions.Contains(__instance))
		{
			activeGuestActions.Add(__instance);
		}
	}

	private static void FreezeGuestActionsDuringPause()
	{
		if (!isGuestPosePaused)
		{
			return;
		}
		float deltaTime = Time.deltaTime;
		for (int num = activeGuestActions.Count - 1; num >= 0; num--)
		{
			object obj = activeGuestActions[num];
			UnityEngine.Object @object = obj as UnityEngine.Object;
			if (obj == null || (@object != null && @object == null))
			{
				activeGuestActions.RemoveAt(num);
			}
			else
			{
				if (actionStartTimes.TryGetValue(obj, out var value))
				{
					actionStartTimes[obj] = value + deltaTime;
				}
				Traverse traverse = Traverse.Create(obj);
				if (traverse.Field("excitation").FieldExists())
				{
					if (traverse.Field("excitation").GetValue<float>() > 85f)
					{
						traverse.Field("excitation").SetValue(85f);
					}
				}
				else if (traverse.Property("excitation").PropertyExists() && traverse.Property("excitation").GetValue<float>() > 85f)
				{
					traverse.Property("excitation").SetValue(85f);
				}
			}
		}
	}

	private static void TrackGuestAction_Prefix(object __instance)
	{
		if (__instance == null)
		{
			return;
		}
		if (!activeGuestActions.Contains(__instance))
		{
			activeGuestActions.Add(__instance);
		}
		Traverse traverse = Traverse.Create(__instance);
		object obj = traverse.Property("Partner1").GetValue() ?? traverse.Field("partner1").GetValue();
		ChaControl chaControl = null;
		if (obj != null)
		{
			Traverse traverse2 = Traverse.Create(obj);
			object obj2 = traverse2.Property("Ai").GetValue() ?? traverse2.Field("ai").GetValue();
			if (obj2 != null)
			{
				chaControl = (Traverse.Create(obj2).Property("Cha").GetValue() ?? Traverse.Create(obj2).Field("cha").GetValue()) as ChaControl;
			}
			if (chaControl == null)
			{
				chaControl = (traverse2.Property("Cha").GetValue() ?? traverse2.Field("cha").GetValue()) as ChaControl;
			}
		}
		if (chaControl != null)
		{
			guestActiveActionMap[chaControl] = __instance;
			poseBaseKeyCache.Clear();
		}
	}

	private static string ExtractPoseFromAnimator(Animator animBody)
	{
		if (animBody == null)
		{
			return "";
		}
		string text = "";
		AnimatorOverrideController animatorOverrideController = animBody.runtimeAnimatorController as AnimatorOverrideController;
		if (animatorOverrideController != null)
		{
			List<KeyValuePair<AnimationClip, AnimationClip>> list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
			animatorOverrideController.GetOverrides(list);
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < list.Count; j++)
				{
					AnimationClip key = list[j].Key;
					AnimationClip value = list[j].Value;
					if (value == null || string.IsNullOrEmpty(value.name))
					{
						continue;
					}
					if (i == 0 && key != null)
					{
						string text2 = key.name;
						if (text2.IndexOf("WLoop", StringComparison.OrdinalIgnoreCase) < 0 && text2.IndexOf("SLoop", StringComparison.OrdinalIgnoreCase) < 0)
						{
							continue;
						}
					}
					string text3 = value.name;
					if (text3.StartsWith("khs_f_", StringComparison.OrdinalIgnoreCase) || text3.StartsWith("khs_m_", StringComparison.OrdinalIgnoreCase))
					{
						text3 = text3.Substring(6);
					}
					else if (text3.StartsWith("h_f_", StringComparison.OrdinalIgnoreCase) || text3.StartsWith("h_m_", StringComparison.OrdinalIgnoreCase))
					{
						text3 = text3.Substring(4);
					}
					string text4 = StripMotionSuffix(text3);
					if (IsValidPoseIdFormat(text4))
					{
						if (i == 0)
						{
							return text4;
						}
						if (text4.Length > text.Length)
						{
							text = text4;
						}
					}
				}
			}
		}
		return text;
	}

	/// <summary>ksPlug 側のメソッドに Prefix を当てる。見つからなければ警告して続行する（その機能だけ効かない）。</summary>
	private static void PatchKsPlugMethod(Harmony harmony, Type type, string methodName, string prefixName)
	{
		MethodInfo methodInfo = ((type != null) ? AccessTools.Method(type, methodName) : null);
		if (methodInfo == null)
		{
			Log.LogWarning("[KsApi] " + ((type != null) ? type.FullName : "(型なし)") + "." + methodName + " が見つかりません。この機能は無効です。");
			return;
		}
		try
		{
			harmony.Patch(methodInfo, new HarmonyMethod(typeof(KsPlugBPGuestBridge), prefixName));
		}
		catch (Exception ex)
		{
			Log.LogWarning("[KsApi] " + type.FullName + "." + methodName + " へのパッチに失敗しました（この機能は無効）: " + ex.Message);
		}
	}

	/// <summary>VR 版の H シーン（VRHScene）の Start・EndProc にも、HSceneProc と同じ処理を当てる。</summary>
	private static void PatchVRHScene(Harmony harmony)
	{
		Type vrType = GetVRHSceneType();
		if (vrType == null)
		{
			return;
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(vrType, "Start");
			if (methodInfo != null)
			{
				harmony.Patch(methodInfo, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "HSceneProc_Start_Prefix"), new HarmonyMethod(typeof(KsPlugBPGuestBridge), "HSceneProc_Start_Postfix"));
			}
			MethodInfo methodInfo2 = AccessTools.Method(vrType, "EndProc");
			if (methodInfo2 != null)
			{
				harmony.Patch(methodInfo2, new HarmonyMethod(typeof(KsPlugBPGuestBridge), "HSceneProc_EndProc_Prefix"));
			}
			Log.LogInfo("[KsApi] VRHScene の Start/EndProc にパッチを当てました（VR の H シーン）。");
		}
		catch (Exception ex)
		{
			Log.LogWarning("[KsApi] VRHScene へのパッチに失敗しました: " + ex.Message);
		}
	}

	private static void LogGuestDiag(string message)
	{
		if (cfgGuestActionDiagnostics != null && cfgGuestActionDiagnostics.Value && Log != null)
		{
			Log.LogInfo("[GuestDiag] t=" + Time.time.ToString("F1") + " " + message);
		}
	}

	private static string TraverseText(Traverse t, string member)
	{
		try
		{
			Traverse field = t.Field(member);
			if (field.FieldExists())
			{
				return Convert.ToString(field.GetValue(), CultureInfo.InvariantCulture);
			}
			Traverse property = t.Property(member);
			if (property.PropertyExists())
			{
				return Convert.ToString(property.GetValue(), CultureInfo.InvariantCulture);
			}
		}
		catch (Exception)
		{
		}
		return "-";
	}

	private static string DescribeGuestAction(object obj)
	{
		try
		{
			if (!KsApi.IsAlive(obj) || !KsApi.IsGuestAction(obj))
			{
				return "(破棄済み)";
			}
			Traverse t = Traverse.Create(obj);
			ChaControl cha = KsApi.Cha(obj);
			ChaControl partner = KsApi.PartnerCha(obj);
			string pose = "-";
			if (partner != null && guestCurrentPoseKey.TryGetValue(partner, out var value))
			{
				pose = value;
			}
			bool hasInfo = KsApi.TryGetMainInfo(obj, out var distance, out var inMotion, out var gauge);
			float excitation = KsApi.Excitation(obj);
			bool gate = hasInfo && distance < 0.9f && inMotion && gauge > 70f && excitation > 97f;
			return obj.GetType().Name + " " + ((cha != null) ? cha.name : "?") + "→" + ((partner != null) ? partner.name : "?")
				+ " leader=" + KsApi.IsLeader(obj) + " init=" + KsApi.IsInit(obj)
				+ " state=" + TraverseText(t, "CurState")
				+ " ex=" + excitation.ToString("F1")
				+ " ins=" + TraverseText(t, "inInsertion") + " fin=" + KsApi.InFinish(obj) + " det=" + KsApi.InDetach(obj) + " swap=" + KsApi.WaitSwap(obj)
				+ " penis=" + TraverseText(t, "IsPenisInserted") + " anal=" + TraverseText(t, "anal")
				+ " loops=" + KsApi.Loops(obj) + " byUser=" + KsApi.StartByUser(obj)
				+ " dist=" + (hasInfo ? distance.ToString("F2") : "-")
				+ " mainMotion=" + (hasInfo ? inMotion.ToString() : "-")
				+ " mainGauge=" + (hasInfo ? gauge.ToString("F1") : "-")
				+ " gate97=" + gate
				+ " paused=" + isGuestPosePaused + " pose=" + pose;
		}
		catch (Exception ex)
		{
			return "(診断に失敗: " + ex.Message + ")";
		}
	}

	private static void LogPoseTrackingDiag()
	{
		try
		{
			if (registeredFemales.Count <= 1)
			{
				return;
			}
			ChaControl mainFemaleCha = GetMainFemaleCha();
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("[PoseDiag] main=").Append((mainFemaleCha != null) ? mainFemaleCha.name : "null").Append(" females=").Append(registeredFemales.Count).Append(" males=").Append(registeredMales.Count).Append(" pairs=").Append(guestPairs.Count).Append(" offsets=").Append(poseOffsetDict.Count);
			for (int i = 0; i < registeredFemales.Count; i++)
			{
				ChaControl chaControl = registeredFemales[i];
				if (chaControl == null)
				{
					stringBuilder.Append(" | [").Append(i).Append("] null");
					continue;
				}
				string text = ExtractPoseBaseKey(chaControl);
				guestCurrentPoseKey.TryGetValue(chaControl, out var value);
				bool flag = !string.IsNullOrEmpty(value) && (poseOffsetDict.ContainsKey(value) || poseOffsetDict.ContainsKey(StripStageSuffix(value)));
				stringBuilder.Append(" | [").Append(i).Append("] ").Append(chaControl.name).Append(chaControl == mainFemaleCha ? "(main)" : "").Append(" active=").Append(chaControl.gameObject.activeInHierarchy).Append(" base=").Append(string.IsNullOrEmpty(text) ? "-" : text).Append(" key=").Append(value ?? "-").Append(" offsetHit=").Append(flag).Append(" pair=").Append(femaleToPairMap.ContainsKey(chaControl));
				if (string.IsNullOrEmpty(text) && chaControl.animBody != null)
				{
					AnimatorOverrideController animatorOverrideController = chaControl.animBody.runtimeAnimatorController as AnimatorOverrideController;
					stringBuilder.Append(" controller=").Append((chaControl.animBody.runtimeAnimatorController != null) ? chaControl.animBody.runtimeAnimatorController.GetType().Name : "null");
					if (animatorOverrideController != null)
					{
						List<KeyValuePair<AnimationClip, AnimationClip>> list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
						animatorOverrideController.GetOverrides(list);
						int num = 0;
						for (int j = 0; j < list.Count && num < 4; j++)
						{
							if (list[j].Value != null)
							{
								stringBuilder.Append(" clip=").Append(list[j].Value.name);
								num++;
							}
						}
					}
				}
			}
			LogGuestDiag(stringBuilder.ToString());
		}
		catch (Exception ex)
		{
			LogGuestDiag("[PoseDiag] 失敗: " + ex.Message);
		}
	}

	private static void UpdateGuestActionDiagnostics()
	{
		if (cfgGuestActionDiagnostics == null || !cfgGuestActionDiagnostics.Value)
		{
			return;
		}
		float time = Time.time;
		if (time < nextGuestDiagTime)
		{
			return;
		}
		nextGuestDiagTime = time + Mathf.Max(2f, (cfgGuestActionDiagInterval != null) ? cfgGuestActionDiagInterval.Value : 10f);
		for (int num = activeGuestActions.Count - 1; num >= 0; num--)
		{
			if (!KsApi.IsAlive(activeGuestActions[num]) || !KsApi.IsGuestAction(activeGuestActions[num]))
			{
				activeGuestActions.RemoveAt(num);
			}
		}
		int leaders = 0;
		for (int i = 0; i < activeGuestActions.Count; i++)
		{
			object guestAction2 = activeGuestActions[i];
			if (KsApi.IsAlive(guestAction2) && KsApi.IsGuestAction(guestAction2) && KsApi.IsLeader(guestAction2))
			{
				leaders++;
				LogGuestDiag(DescribeGuestAction(guestAction2));
			}
		}
		LogPoseTrackingDiag();
		if (leaders == 0 && registeredFemales.Count > 1)
		{
			LogGuestDiag("追跡中の招待ペアがありません（追跡 " + activeGuestActions.Count + "件、一時停止 " + isGuestPosePaused + "）");
		}
	}

	private static void SetGuestPosePaused(bool paused)
	{
		if (isGuestPosePaused == paused)
		{
			return;
		}
		isGuestPosePaused = paused;
		LogGuestDiag(paused ? "一時停止にしました" : "一時停止を解除しました");
		ChaControl mainFemaleCha = GetMainFemaleCha();
		for (int i = 0; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (chaControl == null || IsMainSideFemale(chaControl))
			{
				continue;
			}
			AudioSource[] componentsInChildren = chaControl.GetComponentsInChildren<AudioSource>(includeInactive: true);
			for (int j = 0; j < componentsInChildren.Length; j++)
			{
				if (!(componentsInChildren[j] != null))
				{
					continue;
				}
				if (paused)
				{
					if (componentsInChildren[j].isPlaying)
					{
						componentsInChildren[j].Pause();
					}
				}
				else
				{
					componentsInChildren[j].UnPause();
				}
			}
			if (!paused)
			{
				guestSpeedChangeTimers[chaControl] = 1f;
				nextGuestVoiceTime[chaControl] = Time.time + UnityEngine.Random.Range(0.8f, 2f);
			}
		}
		if (!paused)
		{
			nextGuestSETime.Clear();
		}
	}

	private static void UpdateGuestPoseTracking(ChaControl mainFemaleCha, int editSlotMode)
	{
		for (int i = 1; i < registeredFemales.Count; i++)
		{
			ChaControl chaControl = registeredFemales[i];
			if (chaControl == null || IsMainSideFemale(chaControl) || !chaControl.gameObject.activeInHierarchy)
			{
				continue;
			}
			string text = ExtractPoseBaseKey(chaControl);
			if (string.IsNullOrEmpty(text))
			{
				continue;
			}
			femaleToPairMap.TryGetValue(chaControl, out var value);
			bool isMmf = false;
			int num = 1;
			if (value != null)
			{
				num = ((!(value.targetMode == "Anal")) ? 1 : 2);
				foreach (GuestPairState value4 in guestPairs.Values)
				{
					if (value4 != null && value4 != value && value4.partner == chaControl)
					{
						isMmf = true;
						if (value4.targetMode == "Insert" && value.targetMode != "Insert")
						{
							num = 2;
						}
						else if (value4.targetMode == value.targetMode && value.maleIdx > value4.maleIdx)
						{
							num = 2;
						}
					}
				}
			}
			string text2 = BuildFullPoseKeyWithStage(chaControl, text, isMmf, editSlotMode switch
			{
				1 => 1, 
				2 => 2, 
				_ => num, 
			});
			if (!string.IsNullOrEmpty(text2))
			{
				guestCurrentPoseKey.TryGetValue(chaControl, out var value2);
				if (value2 != text2 || lastTrackedPoseKey != text2)
				{
					guestCurrentPoseKey[chaControl] = text2;
					lastTrackedPoseKey = text2;
					SyncEditorSlidersWithPose(text2);
				}
			}
			if (value != null)
			{
				continue;
			}
			ChaControl chaControl2 = null;
			if (guestActiveActionMap.TryGetValue(chaControl, out var value3) && value3 != null)
			{
				if (KsApi.IsAlive(value3) && KsApi.IsGuestAction(value3))
				{
					chaControl2 = KsApi.Cha(value3);
				}
			}
			if (chaControl2 == null)
			{
				chaControl2 = ((registeredMales.Count > 1) ? registeredMales[1] : ((registeredMales.Count > 0) ? registeredMales[0] : null));
			}
			if (!(chaControl2 != null) || !(chaControl2 != GetMainBoyCha()))
			{
				continue;
			}
			PoseOffsetData livePoseOffset = GetLivePoseOffset(text2);
			if (livePoseOffset != null)
			{
				ApplyPoseOffsetToMale(chaControl2, chaControl, livePoseOffset);
				continue;
			}
			Transform cachedHeightNode = GetCachedHeightNode(chaControl2);
			if (cachedHeightNode != null)
			{
				cachedHeightNode.localPosition = Vector3.zero;
				cachedHeightNode.localEulerAngles = Vector3.zero;
			}
		}
	}

	private static bool IsInHScene()
	{
		if (!IsHSceneActive() && registeredFemales.Count <= 0)
		{
			return guestPairs.Count > 0;
		}
		return true;
	}

	private static Transform GetCachedHeadBone(ChaControl cha, bool isFemale)
	{
		if (cha == null)
		{
			return null;
		}
		if (headBoneCache.TryGetValue(cha, out var value) && value != null)
		{
			return value;
		}
		Transform transform;
		if ((transform = KsApi.FindInCha(cha, "cf_J_Head")) == null)
		{
			transform = KsApi.FindInCha(cha, isFemale ? "k_f_head_00" : "k_m_head_00");
		}
		value = transform;
		if (value != null)
		{
			headBoneCache[cha] = value;
		}
		return value;
	}

	private static string GetMotionStageSuffix(ChaControl female)
	{
		if (female == null || female.animBody == null)
		{
			return "";
		}
		Animator animBody = female.animBody;
		AnimatorStateInfo animatorStateInfo = (animBody.IsInTransition(0) ? animBody.GetNextAnimatorStateInfo(0) : animBody.GetCurrentAnimatorStateInfo(0));
		if (animatorStateInfo.shortNameHash == hashOLoop || animatorStateInfo.shortNameHash == hashAOLoop || animatorStateInfo.IsName("OLoop") || animatorStateInfo.IsName("A_OLoop") || animatorStateInfo.IsName("M_OLoop"))
		{
			return "_O";
		}
		if (animatorStateInfo.shortNameHash == hashSLoop || animatorStateInfo.shortNameHash == hashASLoop || animatorStateInfo.IsName("SLoop") || animatorStateInfo.IsName("A_SLoop") || animatorStateInfo.IsName("M_SLoop"))
		{
			return "_S";
		}
		if (animatorStateInfo.IsName("WLoop") || animatorStateInfo.IsName("A_WLoop") || animatorStateInfo.IsName("M_WLoop"))
		{
			return "_W";
		}
		if (animatorStateInfo.shortNameHash == hashIdle || animatorStateInfo.IsName("Idle") || animatorStateInfo.IsName("InsertIdle") || animatorStateInfo.IsName("A_Idle") || animatorStateInfo.IsName("M_Idle") || animatorStateInfo.IsName("Stop_Idle") || animatorStateInfo.IsName("Oral_Idle"))
		{
			return "_I";
		}
		if (animatorStateInfo.shortNameHash == hashFinish || animatorStateInfo.shortNameHash == hashOrgasm || animatorStateInfo.shortNameHash == hashShasei || animatorStateInfo.IsName("IN_Start") || animatorStateInfo.IsName("IN_Loop") || animatorStateInfo.IsName("OUT_Start") || animatorStateInfo.IsName("OUT_Loop") || animatorStateInfo.IsName("A_IN_Start") || animatorStateInfo.IsName("A_IN_Loop") || animatorStateInfo.IsName("A_OUT_Start") || animatorStateInfo.IsName("A_OUT_Loop") || animatorStateInfo.IsName("M_IN_Start") || animatorStateInfo.IsName("M_IN_Loop") || animatorStateInfo.IsName("M_OUT_Start") || animatorStateInfo.IsName("M_OUT_Loop"))
		{
			return "_F";
		}
		return "";
	}

	private static string BuildFullPoseKeyWithStage(ChaControl female, string basePoseKey, bool isMmf, int slotIndex)
	{
		string text = BuildFullPoseKey(basePoseKey, isMmf, slotIndex);
		if (string.IsNullOrEmpty(text))
		{
			return "";
		}
		string motionStageSuffix = GetMotionStageSuffix(female);
		return text + motionStageSuffix;
	}

	private static string StripStageSuffix(string key)
	{
		if (string.IsNullOrEmpty(key) || key.Length <= 2)
		{
			return key;
		}
		if (key.EndsWith("_W") || key.EndsWith("_S") || key.EndsWith("_O") || key.EndsWith("_I") || key.EndsWith("_F"))
		{
			return key.Substring(0, key.Length - 2);
		}
		return key;
	}
}
