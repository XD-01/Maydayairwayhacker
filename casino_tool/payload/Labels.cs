using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace CasinoOverlay
{
    internal static class Labels
    {
        private static Texture2D tex;
        private static readonly Dictionary<string, Rect> map = new Dictionary<string, Rect>();
        private static readonly Dictionary<string, int> adv = new Dictionary<string, int>();
        private static bool tried;

        public static bool Ready
        {
            get { Init(); return tex != null; }
        }

        public static void Init()
        {
            if (tex != null || tried) return;
            tried = true;
            try
            {
                Assembly asm = typeof(Labels).Assembly;
                using (Stream s = asm.GetManifestResourceStream("labels.png"))
                {
                    if (s == null) return;
                    byte[] buf = new byte[s.Length];
                    int off = 0;
                    while (off < buf.Length)
                    {
                        int n = s.Read(buf, off, buf.Length - off);
                        if (n <= 0) break;
                        off += n;
                    }
                    Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    t.hideFlags = HideFlags.HideAndDontSave;
                    if (!t.LoadImage(buf)) return;
                    t.filterMode = FilterMode.Bilinear;
                    t.wrapMode = TextureWrapMode.Clamp;
                    tex = t;
                }

                for (int i = 0; i < LabelData.K.Length; i++)
                {
                    int o = i * 4;
                    map[LabelData.K[i]] = new Rect(LabelData.R[o], LabelData.R[o + 1], LabelData.R[o + 2], LabelData.R[o + 3]);
                    adv[LabelData.K[i]] = LabelData.A[i];
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CasinoOverlay] 图集失败: " + e.Message);
            }
        }

        public static Vector2 Size(string text)
        {
            Init();
            Rect r;
            if (map.TryGetValue(text, out r)) return new Vector2(r.width, r.height);
            float w = 0f, h = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                string ch = text.Substring(i, 1);
                Rect c;
                if (map.TryGetValue(ch, out c))
                {
                    w += adv[ch];
                    if (c.height > h) h = c.height;
                }
                else w += 8f;
            }
            return new Vector2(w, h > 0f ? h : 18f);
        }

        public static void Draw(Rect area, string text, Color tint, TextAnchor anchor)
        {
            Init();
            if (string.IsNullOrEmpty(text)) return;

            if (tex == null)
            {
                Fallback(area, text, tint, anchor);
                return;
            }

            Rect whole;
            if (map.TryGetValue(text, out whole))
            {
                float wx = area.x;
                if (anchor == TextAnchor.MiddleCenter) wx = area.x + (area.width - whole.width) * 0.5f;
                else if (anchor == TextAnchor.MiddleRight) wx = area.xMax - whole.width;
                Blit(new Vector2(wx, area.y + (area.height - whole.height) * 0.5f), whole, tint);
                return;
            }

            Vector2 sz = Size(text);
            float x = area.x;
            if (anchor == TextAnchor.MiddleCenter) x = area.x + (area.width - sz.x) * 0.5f;
            else if (anchor == TextAnchor.MiddleRight) x = area.xMax - sz.x;
            float y = area.y + (area.height - sz.y) * 0.5f;

            for (int i = 0; i < text.Length; i++)
            {
                string ch = text.Substring(i, 1);
                Rect c;
                if (map.TryGetValue(ch, out c))
                {
                    Blit(new Vector2(x, y + (sz.y - c.height) * 0.5f), c, tint);
                    x += adv[ch];
                }
                else if (ch != " ")
                {
                    Fallback(new Rect(x, y, sz.y, sz.y), ch, tint, TextAnchor.MiddleCenter);
                    x += 8f;
                }
                else
                {
                    x += 5f;
                }
            }
        }

        private static void Blit(Vector2 pos, Rect src, Color tint)
        {
            Color prev = GUI.color;
            GUI.color = tint;
            GUI.BeginGroup(new Rect(pos.x, pos.y, src.width, src.height), GUIContent.none, GUIStyle.none);
            GUI.DrawTexture(new Rect(-src.x, -src.y, LabelData.W, LabelData.H), tex);
            GUI.EndGroup();
            GUI.color = prev;
        }

        private static void Fallback(Rect area, string text, Color tint, TextAnchor anchor)
        {
            Color old = GUI.color;
            GUI.color = tint;
            GUIStyle st = new GUIStyle(GUI.skin.label);
            st.alignment = anchor;
            GUI.Label(area, text, st);
            GUI.color = old;
        }
    }
}
