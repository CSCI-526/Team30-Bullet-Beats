using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The big card the tutorial shows in the middle of the screen before each new thing (shoot, orange
/// asteroids, move, big red asteroids, power-ups): the game freezes behind a blur, a card in the same
/// frame as the level intro card pops up with a big gold title and a smaller cyan line, stays a few
/// seconds and goes by itself. Clicks and keys do nothing while it is up, so it can't be skipped by
/// shooting. The small strip at the top stays as a reminder once the card is gone.
/// </summary>
public class TutorialCard
{
    readonly MonoBehaviour runner;
    readonly RectTransform root, card;
    readonly BlurBackdrop backdrop;
    readonly TextMeshProUGUI title, line;
    readonly RectTransform wordsRoot;
    readonly TextMeshProUGUI words, flyer;
    readonly Canvas wordsCanvas;

    public bool IsShowing { get; private set; }

    public TutorialCard(MonoBehaviour runner)
    {
        this.runner = runner;
        var canvasObject = new GameObject("TutorialCard", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 160; // over the tutorial strip and the Skip button
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)canvasObject.transform;
        backdrop = BlurBackdrop.Create(root);

        card = PixelPanel.Create(root, new Vector2(1320f, 440f), Vector2.zero, "TutorialCardPanel");

        // Big title: Pixelify Sans, lightly pixel but easy to read at a glance.
        title = UITheme.Text(card, "", 112f, UITheme.AccentYellow, display: false);
        title.fontStyle = FontStyles.UpperCase; // no fake bold: it filled in C and H
        title.rectTransform.sizeDelta = new Vector2(1220f, 150f);
        title.rectTransform.anchoredPosition = new Vector2(0f, 75f);
        title.enableAutoSizing = true;
        title.fontSizeMin = 60f;
        title.fontSizeMax = 112f;
        title.outlineWidth = 0.04f;
        title.outlineColor = new Color32(11, 15, 26, 255);

        // Divider like the level intro card: two thin cyan lines with equalizer bars in the middle.
        Color dividerColor = new Color(UITheme.ElectricCyan.r, UITheme.ElectricCyan.g, UITheme.ElectricCyan.b, 0.6f);
        for (int side = -1; side <= 1; side += 2)
        {
            var bar = new GameObject("Line", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            bar.rectTransform.SetParent(card, false);
            bar.rectTransform.sizeDelta = new Vector2(420f, 4f);
            bar.rectTransform.anchoredPosition = new Vector2(side * 275f, -20f);
            bar.color = dividerColor;
            bar.raycastTarget = false;
        }
        PixelArt.IconImage(card, PixelArt.Icon.Equalizer, 70f, UITheme.ElectricCyan).rectTransform.anchoredPosition = new Vector2(0f, -20f);

        // Smaller line under it, in cyan so it stands apart from the title and the panel.
        line = UITheme.Text(card, "", 62f, UITheme.ElectricCyan, display: false);
        line.rectTransform.sizeDelta = new Vector2(1220f, 90f);
        line.rectTransform.anchoredPosition = new Vector2(0f, -110f);
        line.enableAutoSizing = true;
        line.fontSizeMin = 36f;
        line.fontSizeMax = 62f;

        canvasObject.SetActive(false);

        // Words that pop up in the middle of the game with no card (YOU WERE PROTECTED, TIME SLOWS...),
        // and the gold +LIFE that flies to the hearts. Their own canvas, always on, under the card.
        var wordsObject = new GameObject("TutorialWords", typeof(Canvas), typeof(CanvasScaler));
        wordsCanvas = wordsObject.GetComponent<Canvas>();
        wordsCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        wordsCanvas.sortingOrder = 155;
        var wordsScaler = wordsObject.GetComponent<CanvasScaler>();
        wordsScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        wordsScaler.referenceResolution = new Vector2(1920f, 1080f);
        wordsScaler.matchWidthOrHeight = 0.5f;
        wordsRoot = (RectTransform)wordsObject.transform;

        words = UITheme.Text(wordsRoot, "", 64f, UITheme.AccentYellow, display: false);
        words.fontStyle = FontStyles.UpperCase;
        words.rectTransform.sizeDelta = new Vector2(1000f, 100f);
        words.rectTransform.anchoredPosition = Vector2.zero;
        words.enableAutoSizing = true;
        words.fontSizeMin = 36f;
        words.fontSizeMax = 64f;
        words.outlineWidth = 0.08f;
        words.outlineColor = new Color32(11, 15, 26, 255);
        words.gameObject.SetActive(false);

        flyer = UITheme.Text(wordsRoot, "", 76f, UITheme.AccentYellow);
        flyer.rectTransform.anchorMin = flyer.rectTransform.anchorMax = Vector2.zero; // placed in screen units
        flyer.rectTransform.sizeDelta = new Vector2(600f, 110f);
        flyer.outlineWidth = 0.08f;
        flyer.outlineColor = new Color32(11, 15, 26, 255);
        flyer.gameObject.SetActive(false);
    }

    /// <summary>
    /// Big pixel words in the middle of the screen, no card: they pop in, stay for <paramref name="seconds"/>
    /// (real time) and fade. The game keeps going under them.
    /// </summary>
    public IEnumerator Pop(string text, Color color, float seconds = 1.5f)
    {
        words.text = text;
        words.color = color;
        words.gameObject.SetActive(true);
        var rect = words.rectTransform;
        // Lands big and settles in a few pixel-style steps, like the count-in numbers.
        for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.Ceil(t / 0.2f * 4f) / 4f;
            rect.localScale = Vector3.one * Mathf.Lerp(1.4f, 1f, k);
            words.alpha = k;
            yield return null;
        }
        rect.localScale = Vector3.one;
        words.alpha = 1f;
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, seconds - 0.45f));
        for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime)
        {
            words.alpha = 1f - t / 0.25f;
            yield return null;
        }
        words.gameObject.SetActive(false);
    }

    /// <summary>
    /// Gold <paramref name="text"/> pops at <paramref name="fromScreen"/> (screen pixels), flies to
    /// <paramref name="toScreen"/> and pulses there for <paramref name="hold"/> real seconds.
    /// </summary>
    public IEnumerator FlyTo(string text, Vector2 fromScreen, Vector2 toScreen, float hold = 1.3f)
    {
        float scale = Mathf.Max(0.01f, wordsCanvas.scaleFactor);
        Vector2 from = fromScreen / scale, to = toScreen / scale;
        var rect = flyer.rectTransform;
        flyer.text = text;
        flyer.alpha = 1f;
        flyer.gameObject.SetActive(true);
        rect.anchoredPosition = from;
        for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime)
        {
            rect.localScale = Vector3.one * Mathf.Lerp(1.5f, 1f, Mathf.Ceil(t / 0.25f * 4f) / 4f);
            yield return null;
        }
        rect.localScale = Vector3.one;
        yield return new WaitForSecondsRealtime(0.25f);
        const float fly = 0.6f;
        for (float t = 0f; t < fly; t += Time.unscaledDeltaTime)
        {
            float k = 1f - Mathf.Pow(1f - t / fly, 3f); // ease out
            rect.anchoredPosition = Vector2.Lerp(from, to, k);
            yield return null;
        }
        rect.anchoredPosition = to;
        for (float t = 0f; t < hold; t += Time.unscaledDeltaTime)
        {
            rect.localScale = Vector3.one * (1f + 0.12f * Mathf.Abs(Mathf.Sin(t * 8f)));
            yield return null;
        }
        for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime)
        {
            flyer.alpha = 1f - t / 0.25f;
            yield return null;
        }
        flyer.gameObject.SetActive(false);
    }

    /// <summary>
    /// Shows the card for <paramref name="seconds"/> of real time (not counting time in the pause menu),
    /// then hides it. The caller freezes the game around this.
    /// </summary>
    public IEnumerator Show(string heading, string subheading, float seconds, System.Func<bool> paused)
    {
        title.text = heading;
        line.text = subheading;
        IsShowing = true;
        card.gameObject.SetActive(false);
        root.gameObject.SetActive(true);
        backdrop.Show(runner, () =>
        {
            if (IsShowing) runner.StartCoroutine(ScreenTransition.PopIn(card));
        });
        for (float t = 0f; t < seconds;)
        {
            if (paused == null || !paused()) t += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return ScreenTransition.PopOut(card);
        backdrop.Hide();
        root.gameObject.SetActive(false);
        IsShowing = false;
    }

    public void Destroy()
    {
        if (root != null) Object.Destroy(root.gameObject);
        if (wordsRoot != null) Object.Destroy(wordsRoot.gameObject);
    }
}
