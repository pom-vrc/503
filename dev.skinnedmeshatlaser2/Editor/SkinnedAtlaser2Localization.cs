using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace SkinnedAtlaser2.Editors
{
    public enum SkinnedAtlaser2Language
    {
        English,
        Japanese
    }

    /// <summary>
    /// UI language for every instance of the component. Same pattern as the other tools in this
    /// repo, except each English string is paired with its translation in one table row, so the two
    /// can never drift out of step. The English text doubles as the lookup key, and any string
    /// without a translation falls back to English.
    /// </summary>
    public static class SkinnedAtlaser2Localization
    {
        private const string PreferenceKey = "SkinnedAtlaser2.UiLanguage";

        private static readonly (string en, string ja)[] Entries =
        {
            // Scan
            ("Scan", "スキャン"),
            ("Ignore Regular Meshes", "通常のメッシュを無視"),
            ("When enabled, plain (non-skinned) MeshRenderers under this GameObject are left untouched. Disable to include their materials too.",
                "有効にすると、このGameObject以下の通常の(スキンなし)MeshRendererには触れません。無効にするとそのマテリアルも対象に含めます。"),
            ("Default Atlas Size", "デフォルトのアトラスサイズ"),
            ("The largest atlas size 'Guess Groups' will pick, and the size newly added groups start with.",
                "「グループを推測」が選ぶ最大のアトラスサイズ、および新しく追加したグループの初期サイズ。"),

            // Groups
            ("Target Materials", "ターゲットマテリアル"),
            ("Each target material is a template. Every material assigned to it is combined into one new material that keeps the target's shader and settings; the members' textures are packed into the target's matching texture slots (main texture, normal map, masks, emission...). Settings and on/off toggles always come from the target.",
                "各ターゲットマテリアルはテンプレートです。割り当てたすべてのマテリアルが、ターゲットのシェーダーと設定を保ったまま1つの新しいマテリアルにまとめられ、メンバーのテクスチャはターゲットの対応するテクスチャスロット(メインテクスチャ、法線マップ、マスク、エミッションなど)にパックされます。設定やオン/オフの切り替えは常にターゲットのものが使われます。"),
            ("Target Material", "ターゲットマテリアル"),
            ("The material whose shader and settings the combined material copies.",
                "結合後のマテリアルがシェーダーと設定をコピーする元のマテリアル。"),
            ("Maximum size of this group's atlas textures.", "このグループのアトラステクスチャの最大サイズ。"),
            ("Add Target Material", "ターゲットマテリアルを追加"),
            ("Remove this group", "このグループを削除"),
            ("Pick a target material - this group does nothing until one is set.",
                "ターゲットマテリアルを選択してください - 設定するまでこのグループは何もしません。"),
            ("{0} material(s) → 1 material", "{0} 個のマテリアル → 1 個のマテリアル"),
            ("Atlased texture slots: {0}", "アトラス化されるテクスチャスロット: {0}"),
            ("Nothing assigned to this group yet.", "このグループにはまだ何も割り当てられていません。"),
            ("Only the target itself is assigned - nothing to combine.",
                "ターゲット自身のみが割り当てられています - 結合するものがありません。"),
            ("No groups yet. Press Guess Groups to get a starting point, or add a target material and assign materials to it below.",
                "まだグループがありません。「グループを推測」を押して出発点を作るか、ターゲットマテリアルを追加して下でマテリアルを割り当ててください。"),

            // Materials
            ("Materials ({0})", "マテリアル ({0})"),
            ("Don't combine", "結合しない"),
            ("This material's main texture has tiling/offset set, so it can't be atlased safely. It stays as its own material.",
                "このマテリアルのメインテクスチャにはタイリング/オフセットが設定されているため、安全にアトラス化できません。独立したマテリアルのままになります。"),
            ("Used by: {0}", "使用中のレンダラー: {0}"),
            ("No materials were found on the included renderers.", "対象のレンダラーにマテリアルが見つかりませんでした。"),
            ("Result: {0} material(s) → {1} output material(s). {2} material(s) stay as they are.",
                "結果: {0} 個のマテリアル → {1} 個の出力マテリアル。{2} 個のマテリアルはそのままです。"),

            // Guess
            ("Guess Groups", "グループを推測"),
            ("Sorts the materials by blend mode (opaque / cutout / transparent / fur), culling and outline setup, and picks a target material for each group. You can change everything afterwards.",
                "マテリアルをブレンドモード(不透明 / カットアウト / 透明 / ファー)、カリング、アウトライン設定で分類し、各グループのターゲットマテリアルを選びます。後からすべて変更できます。"),
            ("Keep different shaders in separate groups", "異なるシェーダーを別のグループに分ける"),
            ("When off, materials with different shaders can share a group (the target's shader is used). When on, each shader gets its own groups.",
                "オフの場合、異なるシェーダーのマテリアルも同じグループにまとまります(ターゲットのシェーダーが使われます)。オンの場合、シェーダーごとに別のグループになります。"),
            ("Clear All", "すべてクリア"),
            ("Removes every group and assignment.", "すべてのグループと割り当てを削除します。"),
            ("Replace the current groups and assignments with a new guess?",
                "現在のグループと割り当てを新しい推測で置き換えますか?"),
            ("Replace", "置き換える"),
            ("Cancel", "キャンセル"),
            ("Guessed {0} group(s) covering {1} material(s). {2} material(s) left uncombined.",
                "{0} 個のグループ({1} 個のマテリアル)を推測しました。{2} 個のマテリアルは結合されません。"),

            // Merge
            ("Merge", "マージ"),
            ("Merge Skinned Meshes And Material Slots", "スキンドメッシュとマテリアルスロットをマージ"),
            ("After atlasing, combine every affected SkinnedMeshRenderer into one SkinnedMeshRenderer sharing a merged mesh. Renderers that rely on being toggled independently (e.g. via animated active-state) should not be merged.",
                "アトラス化の後、影響を受けたすべてのSkinnedMeshRendererを、結合メッシュを共有する1つのSkinnedMeshRendererにまとめます。個別にオン/オフを切り替えたいレンダラー(アニメーションでのアクティブ切り替えなど)はマージしないでください。"),
            ("Merged Mesh Name", "結合メッシュの名前"),
            ("Name of the merged mesh. If it matches one of the included skinned meshes by name, that renderer survives the merge as-is (keeping references such as the Avatar Descriptor's eyelids/viseme mesh intact). Otherwise it's just the new name (and the surviving renderer's GameObject is renamed too). Leave blank for the first included skinned mesh's name plus \" (Merged)\".",
                "結合メッシュの名前。含まれているスキンドメッシュのいずれかと名前が一致する場合、そのレンダラーがそのまま生き残ります(Avatar Descriptorのまぶた/リップシンク用メッシュなどの参照が保たれます)。一致しない場合は単に新しい名前になります(生き残ったレンダラーのGameObject名も変更されます)。空欄の場合は、最初のスキンドメッシュの名前に \" (Merged)\" を付けたものになります。"),
            ("Merged mesh will be named \"{0}\".", "結合メッシュの名前は \"{0}\" になります。"),
            ("Merging into \"{0}\" - it survives as-is, so anything referencing it directly (like the Avatar Descriptor's eyelids/viseme mesh) keeps working.",
                "\"{0}\" にマージします - このレンダラーはそのまま残るため、これを直接参照しているもの(Avatar Descriptorのまぶた/リップシンク用メッシュなど)は動作し続けます。"),
            ("No included skinned mesh named \"{0}\" - will merge into \"{1}\" instead and name the result \"{0}\".",
                "\"{0}\" という名前のスキンドメッシュは含まれていません - 代わりに \"{1}\" にマージし、結果に \"{0}\" という名前を付けます。"),

            // Skinned mesh list
            ("Skinned Meshes ({0}/{1} included)", "スキンドメッシュ ({0}/{1} 件を含む)"),
            ("No SkinnedMeshRenderers with a mesh assigned were found under this GameObject.",
                "このGameObject以下にメッシュが設定されたSkinnedMeshRendererが見つかりませんでした。"),
            ("Include All", "すべて含める"),
            ("Exclude All", "すべて除外"),

            // Bake
            ("Atlasing normally happens during the build (Play mode or avatar upload) and never touches your original assets. This button does the same work right now instead, on a duplicate, and saves the result as real project assets you can inspect.",
                "アトラス化は通常ビルド時(Playモードまたはアバターのアップロード時)に行われ、元のアセットには触れません。このボタンは複製に対して同じ処理を今すぐ実行し、結果を確認可能な実プロジェクトアセットとして保存します。"),
            ("Create Optimized Copy In Hierarchy", "最適化済みコピーをヒエラルキーに作成"),
            ("Nothing to combine yet - set up at least one group with assigned materials above.",
                "まだ結合するものがありません - 上で、マテリアルを割り当てたグループを1つ以上設定してください。"),
            ("Atlasing and merging…", "アトラス化・マージ中…"),
            ("Created '{0}' with {1} mesh(es) and {2} material slot(s) total.\n\nMeshes and materials saved to {3}.",
                "'{0}' を作成しました(合計 {1} メッシュ、{2} マテリアルスロット)。\n\nメッシュとマテリアルは {3} に保存されました。"),
            ("OK", "OK"),
        };

        // ------------------------------------------------------------------ current language

        private static SkinnedAtlaser2Language? _current;
        private static Dictionary<string, string> _lookup;

        public static SkinnedAtlaser2Language Current
        {
            get
            {
                if (_current == null)
                {
                    var stored = EditorPrefs.GetString(PreferenceKey, string.Empty);
                    if (stored == "ja") _current = SkinnedAtlaser2Language.Japanese;
                    else if (stored == "en") _current = SkinnedAtlaser2Language.English;
                    else _current = DetectDefaultLanguage();
                }
                return _current.Value;
            }
            set
            {
                if (_current == value) return;
                _current = value;
                EditorPrefs.SetString(PreferenceKey, value == SkinnedAtlaser2Language.Japanese ? "ja" : "en");
                InternalEditorUtility.RepaintAllViews();
            }
        }

        /// <summary>Japanese when the machine is on Japan time (UTC+9), English otherwise.</summary>
        private static SkinnedAtlaser2Language DetectDefaultLanguage()
        {
            try
            {
                var zone = TimeZoneInfo.Local;
                var id = zone.Id ?? string.Empty;

                if (id.IndexOf("Tokyo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("Japan", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return SkinnedAtlaser2Language.Japanese;
                }

                if (zone.BaseUtcOffset == TimeSpan.FromHours(9)) return SkinnedAtlaser2Language.Japanese;
            }
            catch (Exception)
            {
                // Some platforms refuse to report a time zone; English is the safe fallback.
            }

            return SkinnedAtlaser2Language.English;
        }

        // ------------------------------------------------------------------ lookup

        private static Dictionary<string, string> Lookup
        {
            get
            {
                if (_lookup != null) return _lookup;
                _lookup = new Dictionary<string, string>(Entries.Length);
                foreach (var (en, ja) in Entries)
                {
                    if (!_lookup.ContainsKey(en)) _lookup.Add(en, ja);
                }
                return _lookup;
            }
        }

        /// <summary>Translates a string, falling back to the English source when unmapped.</summary>
        public static string T(string english)
        {
            if (Current == SkinnedAtlaser2Language.English || string.IsNullOrEmpty(english)) return english;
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
                DrawLanguageButton("English", SkinnedAtlaser2Language.English);
                DrawLanguageButton("日本語", SkinnedAtlaser2Language.Japanese);
            }
        }

        private static void DrawLanguageButton(string label, SkinnedAtlaser2Language language)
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
