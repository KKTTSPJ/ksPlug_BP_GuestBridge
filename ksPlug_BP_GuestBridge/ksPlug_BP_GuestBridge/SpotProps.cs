using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

/// <summary>
/// 招待ペアが椅子・机の体位になったとき、マップに家具が無くても見えるように、簡易の椅子・机を女性の足元に出す（1.3.4）。
/// Bind していない組だけが対象（Bind した組は本物の家具の上にいる）。コライダーは付けない。位置は女性に付いていく。
/// ずらし（左右・高さ・前後・向き）は体位ごとに F7 の窓で調整でき、KsPlugBPGuestBridge_PropOffsets.txt に保存する。
/// </summary>
internal static class SpotProps
{
	private class Entry
	{
		public GameObject root;
		public string category;
		public string poseKey;
		public ChaControl female;
	}

	private static readonly Dictionary<ChaControl, Entry> entries = new Dictionary<ChaControl, Entry>();

	private static readonly Dictionary<string, Vector4> offsets = new Dictionary<string, Vector4>();

	private static Material sharedMaterial;

	private static float nextCheck;

	private static bool loaded;

	private static bool dirty;

	private static int failures;

	// 既存の F7 窓（x 40〜380）の右隣。
	private static Rect guiRect = new Rect(390f, 120f, 330f, 270f);

	private static Rect savedRect;

	private static bool posApplied;

	private static int drawnFrame = -100;

	/// <summary>窓の位置の保存先（"x,y"）。プラグインが設定を作ってから入れる。</summary>
	public static ConfigEntry<string> PosEntry;

	/// <summary>"x,y" の文字列を Rect の位置に反映する（画面の外に出ないように収める）。空や不正な値は何もしない。</summary>
	public static Rect ApplyPos(Rect r, string text)
	{
		try
		{
			if (string.IsNullOrEmpty(text))
			{
				return r;
			}
			string[] p = text.Split(',');
			float x, y;
			if (p.Length != 2 || !float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y))
			{
				return r;
			}
			x = Mathf.Clamp(x, 0f, Mathf.Max(0f, Screen.width - 120f));
			y = Mathf.Clamp(y, 0f, Mathf.Max(0f, Screen.height - 60f));
			return new Rect(x, y, r.width, r.height);
		}
		catch (Exception)
		{
			return r;
		}
	}

	public static string FormatPos(Rect r)
	{
		return r.x.ToString("0", CultureInfo.InvariantCulture) + "," + r.y.ToString("0", CultureInfo.InvariantCulture);
	}

	/// <summary>小道具の窓の上にマウスがあるか（窓を描いているときだけ true。カメラ操作を止める判定に使う）。</summary>
	public static bool IsMouseOver(Vector2 guiPoint)
	{
		return Time.frameCount - drawnFrame <= 3 && guiRect.Contains(guiPoint);
	}

	private static string OffsetsPath
	{
		get { return Path.Combine(Paths.ConfigPath, "KsPlugBPGuestBridge_PropOffsets.txt"); }
	}

	/// <summary>毎フレーム（LateUpdate）に呼ぶ。enabled が false のときは出ている小道具を消す。</summary>
	public static void Update(List<object> actions, bool enabled, Func<ChaControl, bool> isMainSide)
	{
		try
		{
			if (!enabled)
			{
				if (entries.Count > 0)
				{
					Cleanup();
				}
				return;
			}
			if (!loaded)
			{
				Load();
			}
			if (Time.time >= nextCheck)
			{
				nextCheck = Time.time + 0.25f;
				Refresh(actions, isMainSide);
			}
			Place();
		}
		catch (Exception ex)
		{
			failures++;
			if (failures == 1)
			{
				KsPlugBPGuestBridge.Log.LogWarning("[BP Bridge] SpotProps: " + ex.Message);
			}
			if (failures >= 5)
			{
				Cleanup();
			}
		}
	}

	private static string Category(string poseName)
	{
		if (string.IsNullOrEmpty(poseName) || poseName.IndexOf("Toilet", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return null;
		}
		if (poseName.IndexOf("_Sit_", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Sit";
		}
		if (poseName.IndexOf("_Desk_", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Desk";
		}
		return null;
	}

	private static void Refresh(List<object> actions, Func<ChaControl, bool> isMainSide)
	{
		HashSet<ChaControl> wanted = new HashSet<ChaControl>();
		for (int i = 0; i < actions.Count; i++)
		{
			object a = actions[i];
			if (!KsApi.IsAlive(a) || !KsApi.IsGuestAction(a) || KsApi.BindFamilyName(a).Length != 0)
			{
				continue;
			}
			string pose = KsApi.PlugName(KsApi.Anim(a));
			string cat = Category(pose);
			ChaControl female = KsApi.Cha(KsApi.Partner1(a));
			if (cat == null || female == null || female.sex != 1 || isMainSide(female) || !female.gameObject.activeInHierarchy)
			{
				continue;
			}
			wanted.Add(female);
			Entry e;
			if (entries.TryGetValue(female, out e) && e.root != null && e.category == cat)
			{
				e.poseKey = pose;
				continue;
			}
			if (e != null)
			{
				Destroy(e);
			}
			entries[female] = new Entry { root = Build(cat), category = cat, poseKey = pose, female = female };
		}
		List<ChaControl> remove = new List<ChaControl>();
		foreach (KeyValuePair<ChaControl, Entry> kv in entries)
		{
			if (kv.Key == null || !wanted.Contains(kv.Key) || kv.Value.root == null)
			{
				remove.Add(kv.Key);
			}
		}
		for (int j = 0; j < remove.Count; j++)
		{
			Entry e2 = entries[remove[j]];
			Destroy(e2);
			entries.Remove(remove[j]);
		}
	}

	private static void Place()
	{
		foreach (Entry e in entries.Values)
		{
			if (e.root == null || e.female == null)
			{
				continue;
			}
			Vector4 o;
			offsets.TryGetValue(e.poseKey ?? string.Empty, out o);
			Transform t = e.female.transform;
			Quaternion yaw = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
			e.root.transform.position = t.position + yaw * new Vector3(o.x, o.y, o.z);
			e.root.transform.rotation = yaw * Quaternion.Euler(0f, o.w, 0f);
		}
	}

	private static void Destroy(Entry e)
	{
		if (e != null && e.root != null)
		{
			UnityEngine.Object.Destroy(e.root);
		}
	}

	/// <summary>出している小道具をすべて消す（H の終了、設定のオフ、失敗が続いたとき）。</summary>
	public static void Cleanup()
	{
		foreach (Entry e in entries.Values)
		{
			Destroy(e);
		}
		entries.Clear();
		if (sharedMaterial != null)
		{
			UnityEngine.Object.Destroy(sharedMaterial);
			sharedMaterial = null;
		}
		SaveIfDirty();
	}

	private static Material Mat()
	{
		if (sharedMaterial == null)
		{
			Shader sh = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse") ?? Shader.Find("Sprites/Default");
			sharedMaterial = new Material(sh);
			sharedMaterial.color = new Color(0.55f, 0.38f, 0.22f, 1f);
		}
		return sharedMaterial;
	}

	private static void Box(Transform parent, string name, Vector3 center, Vector3 size)
	{
		GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
		go.name = name;
		Collider c = go.GetComponent<Collider>();
		if (c != null)
		{
			UnityEngine.Object.DestroyImmediate(c);
		}
		go.transform.SetParent(parent, false);
		go.transform.localPosition = center;
		go.transform.localScale = size;
		Renderer r = go.GetComponent<Renderer>();
		if (r != null)
		{
			r.sharedMaterial = Mat();
		}
	}

	private static GameObject Build(string cat)
	{
		GameObject root = new GameObject("GuestSpotProp_" + cat);
		Transform t = root.transform;
		if (cat == "Sit")
		{
			float h = 0.42f;
			Box(t, "seat", new Vector3(0f, h - 0.02f, 0f), new Vector3(0.42f, 0.04f, 0.42f));
			Box(t, "back", new Vector3(0f, h + 0.22f, -0.2f), new Vector3(0.42f, 0.44f, 0.03f));
			float l = 0.18f;
			Box(t, "leg1", new Vector3(l, (h - 0.04f) / 2f, l), new Vector3(0.035f, h - 0.04f, 0.035f));
			Box(t, "leg2", new Vector3(-l, (h - 0.04f) / 2f, l), new Vector3(0.035f, h - 0.04f, 0.035f));
			Box(t, "leg3", new Vector3(l, (h - 0.04f) / 2f, -l), new Vector3(0.035f, h - 0.04f, 0.035f));
			Box(t, "leg4", new Vector3(-l, (h - 0.04f) / 2f, -l), new Vector3(0.035f, h - 0.04f, 0.035f));
		}
		else
		{
			float h2 = 0.72f;
			Box(t, "top", new Vector3(0f, h2 - 0.02f, 0f), new Vector3(1.0f, 0.04f, 0.55f));
			float lx = 0.46f;
			float lz = 0.24f;
			Box(t, "leg1", new Vector3(lx, (h2 - 0.04f) / 2f, lz), new Vector3(0.04f, h2 - 0.04f, 0.04f));
			Box(t, "leg2", new Vector3(-lx, (h2 - 0.04f) / 2f, lz), new Vector3(0.04f, h2 - 0.04f, 0.04f));
			Box(t, "leg3", new Vector3(lx, (h2 - 0.04f) / 2f, -lz), new Vector3(0.04f, h2 - 0.04f, 0.04f));
			Box(t, "leg4", new Vector3(-lx, (h2 - 0.04f) / 2f, -lz), new Vector3(0.04f, h2 - 0.04f, 0.04f));
		}
		return root;
	}

	// ---- F7 の調整窓 ----

	/// <summary>F7 の窓が開いているときだけ呼ぶ。小道具が出ていないときは何も描かない。</summary>
	public static void DrawGui()
	{
		Entry target = null;
		foreach (Entry e in entries.Values)
		{
			if (e.root != null)
			{
				target = e;
				break;
			}
		}
		if (target == null)
		{
			return;
		}
		if (!posApplied)
		{
			posApplied = true;
			if (PosEntry != null)
			{
				guiRect = ApplyPos(guiRect, PosEntry.Value);
			}
			savedRect = guiRect;
		}
		drawnFrame = Time.frameCount;
		guiRect = GUILayout.Window(987654, guiRect, delegate
		{
			GuiBody(target);
			GUI.DragWindow();
		}, "小道具（椅子・机）の位置調整");
		Event ev = Event.current;
		if (ev != null && ev.rawType == EventType.MouseUp && PosEntry != null && (guiRect.x != savedRect.x || guiRect.y != savedRect.y))
		{
			savedRect = guiRect;
			PosEntry.Value = FormatPos(guiRect);
		}
	}

	private static void GuiBody(Entry e)
	{
		string key = e.poseKey ?? string.Empty;
		Vector4 o;
		offsets.TryGetValue(key, out o);
		GUILayout.Label("体位: " + key + "（" + e.category + "）");
		Vector4 n = o;
		n.x = Row("左右", n.x, 0.01f, 0.05f);
		n.y = Row("高さ", n.y, 0.01f, 0.05f);
		n.z = Row("前後", n.z, 0.01f, 0.05f);
		n.w = Row("回転", n.w, 15f, 90f);
		if (n != o)
		{
			if (n == Vector4.zero)
			{
				offsets.Remove(key);
			}
			else if (key.Length > 0)
			{
				offsets[key] = n;
			}
			dirty = true;
		}
		GUILayout.BeginHorizontal();
		if (GUILayout.Button("この体位をリセット"))
		{
			if (offsets.Remove(key))
			{
				dirty = true;
			}
		}
		if (GUILayout.Button("ファイルに保存"))
		{
			SaveIfDirty();
		}
		GUILayout.EndHorizontal();
		GUILayout.Label(dirty ? "（未保存の変更あり）" : "（保存済み）");
	}

	private static float Row(string label, float v, float small, float big)
	{
		GUILayout.BeginHorizontal();
		GUILayout.Label(label + ": " + v.ToString("0.00", CultureInfo.InvariantCulture), GUILayout.Width(110f));
		if (GUILayout.Button("−" + big.ToString(CultureInfo.InvariantCulture)))
		{
			v -= big;
		}
		if (GUILayout.Button("−" + small.ToString(CultureInfo.InvariantCulture)))
		{
			v -= small;
		}
		if (GUILayout.Button("+" + small.ToString(CultureInfo.InvariantCulture)))
		{
			v += small;
		}
		if (GUILayout.Button("+" + big.ToString(CultureInfo.InvariantCulture)))
		{
			v += big;
		}
		GUILayout.EndHorizontal();
		return v;
	}

	// ---- 保存・読み込み（PoseKey<TAB>x<TAB>y<TAB>z<TAB>rotY） ----

	private static void Load()
	{
		loaded = true;
		try
		{
			if (!File.Exists(OffsetsPath))
			{
				return;
			}
			foreach (string line in File.ReadAllLines(OffsetsPath, Encoding.UTF8))
			{
				if (line.Length == 0 || line[0] == '#')
				{
					continue;
				}
				string[] p = line.Split('\t');
				if (p.Length < 5 || p[0].Length == 0)
				{
					continue;
				}
				float x, y, z, w;
				if (float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x) && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y) && float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out z) && float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out w))
				{
					offsets[p[0]] = new Vector4(x, y, z, w);
				}
			}
		}
		catch (Exception ex)
		{
			KsPlugBPGuestBridge.Log.LogWarning("[BP Bridge] 小道具のずらしの読み込みに失敗: " + ex.Message);
		}
	}

	private static void SaveIfDirty()
	{
		if (!dirty)
		{
			return;
		}
		try
		{
			StringBuilder sb = new StringBuilder();
			sb.AppendLine("#PoseKey\tPosX\tPosY\tPosZ\tRotY");
			foreach (KeyValuePair<string, Vector4> kv in offsets)
			{
				sb.AppendLine(kv.Key + "\t" + kv.Value.x.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + kv.Value.y.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + kv.Value.z.ToString("0.###", CultureInfo.InvariantCulture) + "\t" + kv.Value.w.ToString("0.###", CultureInfo.InvariantCulture));
			}
			File.WriteAllText(OffsetsPath, sb.ToString(), new UTF8Encoding(false));
			dirty = false;
		}
		catch (Exception ex)
		{
			KsPlugBPGuestBridge.Log.LogWarning("[BP Bridge] 小道具のずらしの保存に失敗: " + ex.Message);
		}
	}
}
