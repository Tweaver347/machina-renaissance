using Machina.Combat;
using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Skeleton main menu: Il Leone idles in the training coliseum while a column of parchment
    /// buttons sits on the left. Only Training is live; the other GDD modes are placeholders.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        // Il Leone stands at the centre of the arena; the camera frames him on the right third
        // so the buttons have clear space on the left.
        public Vector3 CameraPosition = new Vector3(-1.1f, 1.45f, -3.3f);
        public Vector3 CameraLookAt = new Vector3(-1.4f, 1.15f, 0f);
        public float SwayAmount = 0.12f;   // metres of slow camera drift
        public float SwaySeconds = 14f;    // one full drift cycle

        enum Page { Main, Settings }
        Page page = Page.Main;

        Camera cam;
        FighterView leone;

        // Modes from the design doc. Only Training exists so far.
        static readonly string[] LockedModes = { "2v2 Arena", "1v1 Duel", "5v5 Arena", "Ranked", "Artisan Guilds" };

        void Start()
        {
            Arena.ArenaBuilder.Build();

            cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            Arena.ArenaBuilder.SetupAtmosphere(cam);

            // A Fighter that is never stepped stays Idle, so the view plays its relaxed idle.
            var fighter = new Fighter("Il Leone", new CombatConfig(), ComboBook.IlLeone());
            leone = FighterView.Build("Il Leone", fighter, new Color(0.55f, 0.38f, 0.22f), new Color(0.85f, 0.65f, 0.2f), true);
            leone.LockedOn = false;
            leone.transform.position = Vector3.zero;
            Vector3 face = CameraPosition + Vector3.left * 1.2f; // turned a little toward the menu
            face.y = 0f;
            leone.transform.rotation = Quaternion.LookRotation(face);

            PlaceCamera(0f);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            PlaceCamera(Time.unscaledTime);
            if (page == Page.Settings && PlayerInputReader.EscapePressed()) page = Page.Main;
        }

        void PlaceCamera(float time)
        {
            float a = time / Mathf.Max(1f, SwaySeconds) * Mathf.PI * 2f;
            Vector3 sway = new Vector3(Mathf.Sin(a), Mathf.Sin(a * 2f) * 0.35f, 0f) * SwayAmount;
            cam.transform.position = CameraPosition + sway;
            cam.transform.LookAt(CameraLookAt);
        }

        void OnGUI()
        {
            float ui = ParchmentMenu.UI;
            float colW = 400f * ui, colX = 90f * ui;
            var panel = new Rect(colX - 30f * ui, 0f, colW + 60f * ui, Screen.height);
            ParchmentMenu.Panel(panel, 0.5f);

            ParchmentMenu.Title(new Rect(panel.x, 60f * ui, panel.width, 70f * ui), "Machina", 64f);
            ParchmentMenu.Title(new Rect(panel.x, 128f * ui, panel.width, 50f * ui), "Renaissance", 40f);

            if (page == Page.Main) DrawMain(colX, colW, ui);
            else DrawSettings(colX, colW, ui);
        }

        void DrawMain(float x, float w, float ui)
        {
            float h = w * ParchmentHealthBar.Aspect, gap = 6f * ui;
            float y = 220f * ui;

            if (ParchmentMenu.Button(new Rect(x, y, w, h), "Training")) GameFlow.ToTraining();
            y += h + gap;

            foreach (var mode in LockedModes)
            {
                ParchmentMenu.Button(new Rect(x, y, w, h), mode, false, "coming soon");
                y += h + gap;
            }

            y += 18f * ui;
            if (ParchmentMenu.Button(new Rect(x, y, w, h), "Settings")) page = Page.Settings;
            y += h + gap;
            if (ParchmentMenu.Button(new Rect(x, y, w, h), "Quit")) Quit();
        }

        void DrawSettings(float x, float w, float ui)
        {
            float h = w * ParchmentHealthBar.Aspect;
            ParchmentMenu.Title(new Rect(x, 230f * ui, w, 50f * ui), "Settings", 36f);
            ParchmentMenu.Text(new Rect(x, 300f * ui, w, 120f * ui),
                "Audio, video and controls will live here. Nothing to change yet.", 22f);
            if (ParchmentMenu.Button(new Rect(x, 440f * ui, w, h), "Back")) page = Page.Main;
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
