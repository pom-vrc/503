using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace SeamWeld.Editors
{
    public enum SeamWeldLanguage
    {
        English,
        Japanese
    }

    /// <summary>
    /// UI language for every instance of the component. Mirrors dev.materialatlaser's
    /// MaterialAtlaserLocalization pattern (DrawLanguageBar at the top of the inspector).
    ///
    /// The two string collections below are index aligned: <see cref="EnglishStrings"/>[i] is
    /// translated by <see cref="JapaneseStrings"/>[i]. The English text doubles as the lookup key, so
    /// call sites read naturally and any string without a translation simply falls back to English
    /// rather than showing a missing-key placeholder.
    /// </summary>
    public static class SeamWeldLocalization
    {
        private const string PreferenceKey = "SeamWeld.UiLanguage";

        // ------------------------------------------------------------------ English (source)

        public static readonly string[] EnglishStrings =
        {
            // Fields
            "Skinned Meshes",
            "Two or more Skinned Mesh Renderers whose shared boundary should be blended into one continuous surface (e.g. a face mesh and a body mesh). Assumes the avatar is in its rest/bind pose.",
            "Weld Distance",
            "How close two vertices from different renderers must be (in meters) to be treated as the same seam point. Too small and a genuine gap won't be found; too large risks matching unrelated nearby geometry.",
            "Add at least two Skinned Mesh Renderers above - Seam Weld needs two meshes to find a shared boundary between.",

            // Preview
            "Building preview…",
            "PREVIEW ON  •  updating…",
            "PREVIEW ON  •  click to turn off",
            "Preview Seam Weld",
            "Showing a temporary welded duplicate of each affected renderer; the originals are switched off. Turning preview off restores them and deletes the duplicates. Preview also ends automatically when you enter Play mode.",
            "Temporarily swaps in a welded duplicate of each affected renderer so you can judge the result in the scene. Nothing is saved and the duplicates never enter a scene file or a build.",
            "Nothing to preview. No boundary vertices were found within the weld distance - try raising it, or check that the selected meshes actually meet near each other.",
            "{0} boundary vertex group(s) found across {1} renderer(s).",

            // Bake
            "Welding happens during the build (Play mode or avatar upload). Your original mesh assets are never modified.",
            "Create Welded Copy In Hierarchy",
            "Welding…",
            "Nothing to weld. No boundary vertices were found within the weld distance - try raising it, or check that the selected meshes actually meet near each other.",
            "Bakes the result now: saves the welded meshes as assets and adds a welded duplicate of each affected renderer next to the original.",
            "Created welded copies: {0} renderer(s), {1} boundary vertex group(s).\n\nMeshes saved to {2}.",
            "OK"
        };

        // ------------------------------------------------------------------ 日本語 (index aligned)

        public static readonly string[] JapaneseStrings =
        {
            // フィールド
            "スキンドメッシュ",
            "境界を1つの連続した面として滑らかにつなぎたい、2つ以上のSkinned Mesh Renderer(例:顔メッシュと身体メッシュ)。アバターがレスト/バインドポーズであることを前提とします。",
            "溶接距離",
            "異なるレンダラーの2つの頂点を同じシーム上の点とみなすための距離(メートル単位)。小さすぎると実際の隙間を検出できず、大きすぎると無関係な近くのジオメトリを誤って一致させる恐れがあります。",
            "上に2つ以上のSkinned Mesh Rendererを追加してください - Seam Weldは共有境界を見つけるために2つ以上のメッシュを必要とします。",

            // プレビュー
            "プレビューを作成中…",
            "プレビュー中  •  更新中…",
            "プレビュー中  •  クリックでオフ",
            "Seam Weldをプレビュー",
            "影響を受ける各レンダラーの一時的な溶接済み複製を表示しています。元のレンダラーはオフになっています。プレビューをオフにすると元に戻り、複製は削除されます。Playモードに入ると自動的にプレビューも終了します。",
            "影響を受ける各レンダラーの溶接済み複製を一時的に差し替えて、シーン上で結果を確認できるようにします。何も保存されず、複製はシーンファイルやビルドに含まれることはありません。",
            "プレビューするものがありません。溶接距離の範囲内に境界頂点が見つかりませんでした - 距離を広げるか、選択したメッシュが実際に近くで接しているか確認してください。",
            "{1} 個のレンダラーにまたがる境界頂点グループが {0} 個見つかりました。",

            // ベイク
            "溶接は通常ビルド時(Playモードまたはアバターのアップロード時)に行われ、元のメッシュアセットには触れません。",
            "溶接済みコピーをヒエラルキーに作成",
            "溶接中…",
            "溶接するものがありません。溶接距離の範囲内に境界頂点が見つかりませんでした - 距離を広げるか、選択したメッシュが実際に近くで接しているか確認してください。",
            "結果を今すぐベイクします:溶接済みメッシュをアセットとして保存し、影響を受ける各レンダラーの溶接済み複製を元の隣に追加します。",
            "溶接済みコピーを作成しました:{0} レンダラー、{1} 個の境界頂点グループ。\n\nメッシュは {2} に保存されました。",
            "OK"
        };

        // ------------------------------------------------------------------ current language

        private static SeamWeldLanguage? _current;
        private static Dictionary<string, string> _lookup;

        public static SeamWeldLanguage Current
        {
            get
            {
                if (_current == null)
                {
                    var stored = EditorPrefs.GetString(PreferenceKey, string.Empty);
                    if (stored == "ja") _current = SeamWeldLanguage.Japanese;
                    else if (stored == "en") _current = SeamWeldLanguage.English;
                    else _current = DetectDefaultLanguage();
                }
                return _current.Value;
            }
            set
            {
                if (_current == value) return;
                _current = value;
                EditorPrefs.SetString(PreferenceKey, value == SeamWeldLanguage.Japanese ? "ja" : "en");
                InternalEditorUtility.RepaintAllViews();
            }
        }

        /// <summary>
        /// Japanese when the machine is on Japan time, English otherwise. Note that the UTC+9 check
        /// also matches Korea, which is the intended trade for not needing a full locale table.
        /// </summary>
        private static SeamWeldLanguage DetectDefaultLanguage()
        {
            try
            {
                var zone = TimeZoneInfo.Local;
                var id = zone.Id ?? string.Empty;

                if (id.IndexOf("Tokyo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("Japan", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return SeamWeldLanguage.Japanese;
                }

                if (zone.BaseUtcOffset == TimeSpan.FromHours(9))
                {
                    return SeamWeldLanguage.Japanese;
                }
            }
            catch (Exception)
            {
                // Some platforms refuse to report a time zone; English is the safe fallback.
            }

            return SeamWeldLanguage.English;
        }

        // ------------------------------------------------------------------ lookup

        private static Dictionary<string, string> Lookup
        {
            get
            {
                if (_lookup != null) return _lookup;

                _lookup = new Dictionary<string, string>(EnglishStrings.Length);

                if (EnglishStrings.Length != JapaneseStrings.Length)
                {
                    Debug.LogError(
                        $"[Seam Weld] Translation tables are out of step: {EnglishStrings.Length} English " +
                        $"entries vs {JapaneseStrings.Length} Japanese. Untranslated text will show in English.");
                }

                var count = Mathf.Min(EnglishStrings.Length, JapaneseStrings.Length);
                for (var i = 0; i < count; i++)
                {
                    if (!_lookup.ContainsKey(EnglishStrings[i])) _lookup.Add(EnglishStrings[i], JapaneseStrings[i]);
                }

                return _lookup;
            }
        }

        /// <summary>Translates a string, falling back to the English source when unmapped.</summary>
        public static string T(string english)
        {
            if (Current == SeamWeldLanguage.English || string.IsNullOrEmpty(english)) return english;
            return Lookup.TryGetValue(english, out var translated) ? translated : english;
        }

        /// <summary>Translates a format string, then fills in the arguments.</summary>
        public static string T(string english, params object[] args)
        {
            return string.Format(T(english), args);
        }

        // ------------------------------------------------------------------ language selector

        private static readonly Color ActiveLanguageColor = new Color(0.53f, 0.71f, 1f);

        /// <summary>Draws the English / 日本語 selector. Affects every instance of the component.</summary>
        public static void DrawLanguageBar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                DrawLanguageButton("English", SeamWeldLanguage.English);
                DrawLanguageButton("日本語", SeamWeldLanguage.Japanese);
            }
        }

        private static void DrawLanguageButton(string label, SeamWeldLanguage language)
        {
            var isActive = Current == language;

            var previousColor = GUI.backgroundColor;
            if (isActive) GUI.backgroundColor = ActiveLanguageColor;

            var clicked = GUILayout.Button(label, EditorStyles.miniButton, GUILayout.Width(72f));

            GUI.backgroundColor = previousColor;

            if (clicked && !isActive) Current = language;
        }
    }
}
