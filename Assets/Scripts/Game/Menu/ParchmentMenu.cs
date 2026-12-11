using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// IMGUI drawing shared by the main menu and the pause menu: parchment-scroll buttons with
    /// ink lettering (the same art as <see cref="ParchmentHealthBar"/>), a dark backing panel
    /// and an inked title. Sizes are given at 1080p and scale with screen height.
    /// </summary>
    public static class ParchmentMenu
    {
        public static readonly Color Parchment = new Color(0.93f, 0.85f, 0.68f);
        public static readonly Color InkBrown = new Color(0.17f, 0.09f, 0.05f, 0.95f);
        static readonly Color InkOnParchment = new Color(0.2f, 0.11f, 0.06f);

        static Texture2D scroll;
        static GUIStyle buttonText, subText, title, body, clickArea;

        public static float UI => Screen.height / 1080f;

        static void Init()
        {
            if (scroll == null) scroll = Resources.Load<Texture2D>("UI/ParchmentScroll");
            if (buttonText != null) return;
            buttonText = Ink(FontStyle.Bold, false);
            subText = Ink(FontStyle.Italic, false);
            title = Ink(FontStyle.Bold, false);
            body = Ink(FontStyle.Normal, true);
            clickArea = new GUIStyle();
        }

        /// <summary>Each style is built fresh so changing one's colour never touches another.</summary>
        static GUIStyle Ink(FontStyle fontStyle, bool wrap)
        {
            var st = new GUIStyle(GUI.skin.label) { font = ParchmentHealthBar.InkFont, fontStyle = fontStyle, alignment = TextAnchor.MiddleCenter, wordWrap = wrap, clipping = TextClipping.Overflow, richText = false };
            st.normal.textColor = st.hover.textColor = Color.white;
            return st;
        }

        /// <summary>Dark translucent backing behind a group of buttons.</summary>
        public static void Panel(Rect r, float alpha = 0.55f)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.03f, 0.02f, alpha);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(0.85f, 0.66f, 0.25f, alpha); // thin brass edges
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        /// <summary>Parchment lettering with an ink outline, centred in <paramref name="r"/>.</summary>
        public static void Title(Rect r, string text, float size)
        {
            Init();
            title.fontSize = Mathf.RoundToInt(size * UI);
            ParchmentHealthBar.OutlinedLabel(r, text, title, Parchment, InkBrown);
        }

        /// <summary>Plain parchment-coloured text, centred and wrapped.</summary>
        public static void Text(Rect r, string text, float size)
        {
            Init();
            body.fontSize = Mathf.RoundToInt(size * UI);
            ParchmentHealthBar.OutlinedLabel(r, text, body, Parchment, InkBrown);
        }

        /// <summary>
        /// A scroll-shaped button. Locked buttons are faded, show <paramref name="note"/> (for
        /// example "coming soon") and never return true.
        /// </summary>
        public static bool Button(Rect r, string label, bool enabled = true, string note = null)
        {
            Init();
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Rect drawn = hover ? Grow(r, 0.04f) : r;

            Color prev = GUI.color;
            GUI.color = enabled ? (hover ? Color.white : new Color(0.9f, 0.88f, 0.84f)) : new Color(0.75f, 0.72f, 0.68f, 0.5f);
            if (scroll != null) GUI.DrawTexture(drawn, scroll, ScaleMode.StretchToFill, true);
            else { GUI.color *= Parchment; GUI.DrawTexture(drawn, Texture2D.whiteTexture); }

            // Text sits on the flat sheet of the scroll art, between the rolled ends.
            buttonText.fontSize = Mathf.RoundToInt(drawn.height * 0.34f);
            subText.fontSize = Mathf.RoundToInt(drawn.height * 0.2f);
            Color ink = enabled ? InkOnParchment : new Color(InkOnParchment.r, InkOnParchment.g, InkOnParchment.b, 0.55f);
            buttonText.normal.textColor = subText.normal.textColor = ink;
            GUI.color = Color.white;
            if (note == null)
                GUI.Label(drawn, label, buttonText);
            else
            {
                GUI.Label(new Rect(drawn.x, drawn.y - drawn.height * 0.1f, drawn.width, drawn.height), label, buttonText);
                GUI.Label(new Rect(drawn.x, drawn.y + drawn.height * 0.24f, drawn.width, drawn.height), note, subText);
            }
            GUI.color = prev;

            return GUI.Button(r, GUIContent.none, clickArea) && enabled;
        }

        static Rect Grow(Rect r, float f)
        {
            float dx = r.width * f * 0.5f, dy = r.height * f * 0.5f;
            return new Rect(r.x - dx, r.y - dy, r.width + 2f * dx, r.height + 2f * dy);
        }
    }
}
