using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace EmberIsle
{
    /// Builds and drives every screen: title, HUD, pause and ending.
    public class GameUI : MonoBehaviour
    {
        GameLoop loop;
        RectTransform root, daylightFill;
        CanvasGroup title, hud, pause, ending, curtain;
        TextMeshProUGUI counter, objective, message, prompt, hint, endHeading, endBody;
        Image flash, water;
        GameObject hintCard;
        PlayerController player;
        Boat boat;
        Coroutine messageRoutine;
        bool leaving;

        void Start()
        {
            loop = GameLoop.Instance;
            root = (RectTransform)transform;
            player = loop.player.GetComponent<PlayerController>();
            boat = FindAnyObjectByType<Boat>();
            water = Box("Water", root, Palette.Alpha(Palette.Water, 0f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            water.raycastTarget = false;
            BuildTitle();
            BuildHud();
            BuildPause();
            BuildEnding();
            flash = Box("Flash", root, Palette.Alpha(Palette.Ember, 0f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            flash.raycastTarget = false;
            curtain = Screen("Curtain", Palette.Dusk);
            curtain.alpha = 1f;
            StartCoroutine(Tween(0.5f, t => curtain.alpha = 1f - t));

            loop.StateChanged += OnState;
            loop.EmberFound += OnEmber;
            OnState(loop.State);
        }

        void Update()
        {
            daylightFill.anchorMax = new Vector2(loop.Daylight / loop.daylightSeconds, 1f);
            water.color = Palette.Alpha(Palette.Water * 0.55f, player.Veil);
            var action = boat ? boat.Hint : "";
            hintCard.SetActive(action != "");
            if (action != "") hint.text = $"<color=#FFA63D><b>{(Gamepad.current != null ? "X" : "E")}</b></color>   {action}";
            if (loop.State != RunState.Ready || leaving) return;
            prompt.alpha = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
            var pressed = (Keyboard.current?.anyKey.wasPressedThisFrame ?? false)
                          || (Mouse.current?.leftButton.wasPressedThisFrame ?? false)
                          || (Gamepad.current?.buttonSouth.wasPressedThisFrame ?? false)
                          || (Gamepad.current?.startButton.wasPressedThisFrame ?? false);
            if (!pressed) return;
            leaving = true;
            SoundBoard.Instance.Click();
            StartCoroutine(BeginRun());
        }

        IEnumerator BeginRun()
        {
            yield return Tween(0.3f, t => curtain.alpha = t);
            loop.StartRun();
            yield return Tween(0.4f, t => curtain.alpha = 1f - t);
        }

        void OnState(RunState s)
        {
            Show(title, s == RunState.Ready);
            Show(hud, s == RunState.Running);
            Show(pause, s == RunState.Paused);
            if (s == RunState.Running && loop.Found == 0 && loop.RunTime < 1f)
                StartCoroutine(Welcome());
            RefreshGoal();
            if (s == RunState.Won) StartCoroutine(End("The Beacon Burns",
                $"You brought every ember home in {Clock(loop.RunTime)},\nwith {Clock(loop.Daylight)} of daylight to spare.\n"
                + (loop.IsNewBest ? "<color=#FFA63D><b>New best time!</b></color>" : $"Best time: {Clock(loop.BestTime)}")));
            if (s == RunState.Lost) StartCoroutine(End("Night Has Fallen",
                loop.AllFound ? "Every ember found, but the beacon stayed dark." : $"You found {loop.Found} of {loop.Total} embers.\nThe island will wait for you."));
        }

        IEnumerator Welcome()
        {
            Say("Your lantern burns brighter near a lost ember.", 4f);
            yield return new WaitForSeconds(5.2f);
            if (loop.State == RunState.Running && loop.Offshore > 0 && !boat.Aboard)
                Say($"{loop.Offshore} of them lie across the water. Your boat is at the dock behind you.", 6f);
        }

        void OnEmber(Ember e)
        {
            RefreshGoal();
            StartCoroutine(Tween(0.35f, t => counter.rectTransform.localScale = Vector3.one * (1f + 0.35f * Mathf.Sin(t * Mathf.PI))));
            StartCoroutine(Tween(0.35f, t => flash.color = Palette.Alpha(Palette.Ember, 0.28f * (1f - t))));
            Say(loop.AllFound ? "That was the last one. Return to the beacon!" : $"Ember found.  +{loop.secondsPerEmber:0} seconds of daylight", loop.AllFound ? 6f : 2.5f);
        }

        void RefreshGoal()
        {
            counter.text = $"{loop.Found} / {loop.Total}";
            objective.text = loop.AllFound ? "Light the beacon on the hill" : "Find the lost embers";
        }

        void Say(string text, float seconds)
        {
            if (messageRoutine != null) StopCoroutine(messageRoutine);
            messageRoutine = StartCoroutine(SayRoutine(text, seconds));
        }

        IEnumerator SayRoutine(string text, float seconds)
        {
            message.text = text;
            yield return Tween(0.25f, t => message.alpha = t);
            yield return new WaitForSeconds(seconds);
            yield return Tween(0.6f, t => message.alpha = 1f - t);
        }

        IEnumerator End(string heading, string body)
        {
            endHeading.text = heading;
            endBody.text = body;
            StartCoroutine(Tween(0.5f, t => flash.color = Palette.Alpha(Palette.Ember, (loop.State == RunState.Won ? 0.6f : 0f) * (1f - t))));
            yield return new WaitForSecondsRealtime(1.2f);
            Show(ending, true);
            yield return Tween(0.45f, t =>
            {
                ending.alpha = t;
                endHeading.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, OutBack(t));
            });
        }

        IEnumerator Leave(bool intoRun)
        {
            if (leaving && loop.State == RunState.Ready) yield break;
            leaving = true;
            yield return Tween(0.3f, t => curtain.alpha = t);
            loop.Reload(intoRun);
        }

        // ---- screens ----

        void BuildTitle()
        {
            title = Screen("Title", Palette.Alpha(Palette.Dusk, 0.25f));
            var name = Text(title.transform, "Ember Isle", 150, Palette.Cream, new Vector2(0.5f, 0.8f), new Vector2(1400, 200));
            name.fontStyle = FontStyles.Bold;
            Text(title.transform, "Gather the lost embers and light the beacon before night falls.", 34, Palette.Cream, new Vector2(0.5f, 0.69f), new Vector2(1400, 60));
            prompt = Text(title.transform, "PRESS ANY KEY", 32, Palette.Ember, new Vector2(0.5f, 0.27f), new Vector2(900, 60));
            prompt.characterSpacing = 14f;
            if (loop.BestTime > 0f) Text(title.transform, $"Best time  {Clock(loop.BestTime)}", 30, Palette.Cream, new Vector2(0.5f, 0.2f), new Vector2(900, 50));
            Text(title.transform, "WASD move     Mouse look     Shift run     Space jump     E use boat     Esc pause", 26, Palette.Alpha(Palette.Cream, 0.8f), new Vector2(0.5f, 0.1f), new Vector2(1500, 50));
        }

        void BuildHud()
        {
            hud = Screen("HUD", Color.clear);
            var card = Box("Goal", hud.transform, Palette.Alpha(Palette.Dusk, 0.6f), new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -160), new Vector2(480, -40));
            Box("Accent", card.transform, Palette.Ember, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(6, 0));
            counter = Text(card.transform, "", 58, Palette.Ember, new Vector2(0f, 0.63f), new Vector2(200, 70));
            counter.rectTransform.anchoredPosition = new Vector2(115, 0);
            counter.fontStyle = FontStyles.Bold;
            objective = Text(card.transform, "", 25, Palette.Cream, new Vector2(0f, 0.22f), new Vector2(400, 40));
            objective.rectTransform.anchoredPosition = new Vector2(230, 0);
            objective.alignment = TextAlignmentOptions.Left;

            var bar = Box("Daylight", hud.transform, Palette.Alpha(Palette.Dusk, 0.6f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-260, -62), new Vector2(260, -46));
            daylightFill = Box("Fill", bar.transform, Palette.Ember, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).rectTransform;
            var label = Text(hud.transform, "DAYLIGHT", 20, Palette.Cream, new Vector2(0.5f, 1f), new Vector2(300, 30));
            label.rectTransform.anchoredPosition = new Vector2(0, -84);
            label.characterSpacing = 10f;
            message = Text(hud.transform, "", 36, Palette.Cream, new Vector2(0.5f, 0.2f), new Vector2(1400, 60));
            message.alpha = 0f;
            var action = Box("Hint", hud.transform, Palette.Alpha(Palette.Dusk, 0.6f), new Vector2(0.5f, 0.1f), new Vector2(0.5f, 0.1f), new Vector2(-170, -30), new Vector2(170, 30));
            hintCard = action.gameObject;
            hint = Text(action.transform, "", 30, Palette.Cream, new Vector2(0.5f, 0.5f), new Vector2(340, 50));
        }

        void BuildPause()
        {
            pause = Screen("Pause", Palette.Alpha(Palette.Dusk, 0.75f));
            Text(pause.transform, "Paused", 96, Palette.Cream, new Vector2(0.5f, 0.78f), new Vector2(900, 130)).fontStyle = FontStyles.Bold;
            Button(pause.transform, "Resume", new Vector2(0.5f, 0.62f), loop.Resume);
            Button(pause.transform, "Restart", new Vector2(0.5f, 0.53f), () => StartCoroutine(Leave(true)));
            Button(pause.transform, "Quit", new Vector2(0.5f, 0.44f), loop.Quit);
            VolumeSlider("Music", 0.31f, SoundBoard.Instance.MusicVolume, v => SoundBoard.Instance.MusicVolume = v);
            VolumeSlider("Sound", 0.24f, SoundBoard.Instance.SoundVolume, v => SoundBoard.Instance.SoundVolume = v);
        }

        void BuildEnding()
        {
            ending = Screen("Ending", Palette.Alpha(Palette.Dusk, 0.55f));
            endHeading = Text(ending.transform, "", 120, Palette.Cream, new Vector2(0.5f, 0.68f), new Vector2(1500, 170));
            endHeading.fontStyle = FontStyles.Bold;
            endBody = Text(ending.transform, "", 36, Palette.Cream, new Vector2(0.5f, 0.51f), new Vector2(1400, 180));
            Button(ending.transform, "Play again", new Vector2(0.5f, 0.34f), () => StartCoroutine(Leave(true)));
            Button(ending.transform, "Title screen", new Vector2(0.5f, 0.25f), () => StartCoroutine(Leave(false)));
            Show(ending, false);
        }

        // ---- building blocks ----

        CanvasGroup Screen(string label, Color color)
        {
            var image = Box(label, root, color, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var group = image.gameObject.AddComponent<CanvasGroup>();
            image.raycastTarget = false;
            return group;
        }

        static void Show(CanvasGroup g, bool visible)
        {
            g.gameObject.SetActive(visible);
            g.alpha = visible ? 1f : 0f;
            if (!visible) return;
            var first = g.GetComponentInChildren<Button>();
            if (first && EventSystem.current && Gamepad.current != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        static Image Box(string label, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var image = new GameObject(label, typeof(RectTransform)).AddComponent<Image>();
            var r = image.rectTransform;
            r.SetParent(parent, false);
            r.anchorMin = anchorMin;
            r.anchorMax = anchorMax;
            r.offsetMin = offsetMin;
            r.offsetMax = offsetMax;
            image.color = color;
            return image;
        }

        static TextMeshProUGUI Text(Transform parent, string value, float size, Color color, Vector2 anchor, Vector2 box)
        {
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            var r = text.rectTransform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.sizeDelta = box;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        static void Button(Transform parent, string label, Vector2 anchor, Action action)
        {
            var image = Box(label, parent, Palette.Cream, anchor, anchor, new Vector2(-170, -36), new Vector2(170, 36));
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Palette.Cream;
            colors.highlightedColor = colors.selectedColor = Palette.Ember;
            colors.pressedColor = Palette.Cloak;
            button.colors = colors;
            image.color = Color.white; // tinted by the button colours above
            button.onClick.AddListener(() => { SoundBoard.Instance.Click(); action(); });
            Text(image.transform, label, 32, Palette.Dusk, new Vector2(0.5f, 0.5f), new Vector2(340, 60));
        }

        void VolumeSlider(string label, float y, float value, Action<float> changed)
        {
            Text(pause.transform, label, 28, Palette.Cream, new Vector2(0.4f, y), new Vector2(200, 40));
            var anchor = new Vector2(0.54f, y);
            var track = Box(label + " slider", pause.transform, Palette.Alpha(Palette.Cream, 0.3f), anchor, anchor, new Vector2(-180, -8), new Vector2(180, 8));
            var slider = track.gameObject.AddComponent<Slider>();
            var fill = Box("Fill", track.transform, Palette.Ember, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var handle = Box("Handle", track.transform, Palette.Cream, Vector2.zero, Vector2.one, new Vector2(-9, -12), new Vector2(9, 12));
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.value = value;
            slider.onValueChanged.AddListener(v => changed(v));
        }

        static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
        static float OutBack(float t) => 1f + 2.70158f * Mathf.Pow(t - 1f, 3f) + 1.70158f * Mathf.Pow(t - 1f, 2f);

        // Unscaled so menus keep moving while the game is paused.
        static IEnumerator Tween(float seconds, Action<float> apply)
        {
            for (var t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                apply(t);
                yield return null;
            }
            apply(1f);
        }
    }
}
