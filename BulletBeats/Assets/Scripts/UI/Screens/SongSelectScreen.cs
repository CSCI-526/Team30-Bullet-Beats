using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Song select as a pixel iPod.
/// <para><b>Browse:</b> the iPod is centred and its screen always shows three songs: the highlighted one in
/// the middle with the previous and next around it (at the ends of the list the highlight moves to the top or
/// bottom row instead). ▲/▼ show only when there are songs off the screen that way.
/// Up/Down keys, the mouse wheel, the wheel's top/bottom and clicking a row move the highlight; the
/// centre SELECT button or Enter confirms.</para>
/// <para><b>Details:</b> confirming slides the iPod left and the details card in on the right (song,
/// high score, EASY / MEDIUM / HARD). The iPod keeps working, so the song can change without going
/// back. Nothing is picked at first; clicking a difficulty lights it up and starts the level.</para>
/// <para>Keys in details: Up/Down change song, Left/Right highlight a difficulty, Enter starts it. Esc goes from
/// details back to browsing, and from browsing back to the main menu.</para>
/// </summary>
public class SongSelectScreen : UIScreen
{
    const float IPodHeight = 760f;
    const float IPodShift = -430f;
    const float RowHeight = 92f;
    /// <summary>Seconds for the rows to slide one step.</summary>
    const float ScrollSeconds = 0.12f;

    GameFlow flow;
    RectTransform ipod, rowsRoot, details;
    readonly TextMeshProUGUI[] rowLabels = new TextMeshProUGUI[3];
    readonly Image[] rowFrames = new Image[3];
    Image upArrow, downArrow;
    TextMeshProUGUI detailTitle, detailBonus, detailBest, difficultyLabel;
    readonly PixelButton[] difficultyButtons = new PixelButton[3];
    Coroutine launching;
    Image cover, coverBars;
    RectTransform coverFrame;
    /// <summary>How far cover + title block drop when BONUS sits above the thumbnail.</summary>
    const float BonusLayoutDrop = 48f;

    int index;
    int? difficulty;
    bool showingDetails;
    Coroutine scroll, move;
    float nextWheelStep;

    protected override int SortingOrder => 210;
    protected override Selectable FirstSelected => null; // keys are handled here, not by the EventSystem

    GameFlow.Level[] Levels => flow.levels;

    protected override void Awake()
    {
        flow = GetComponent<GameFlow>();
        base.Awake();
    }

    protected override void Build()
    {
        MenuBackground.Create(Root, UITheme.BusyScreenDim);

        CornerButton("BACK", PixelArt.Icon.ArrowLeft, false, Back);
        CornerButton("SETTINGS", PixelArt.Icon.Gear, true, () => GetComponent<SettingsScreen>()?.Open(onBack: null));

        RectTransform logo = Art(Content, UITheme.Logo, 330f);
        logo.anchoredPosition = new Vector2(0f, 465f);
        TextMeshProUGUI title = UITheme.Text(Content, "SONG SELECT", 56f, UITheme.White);
        title.rectTransform.sizeDelta = new Vector2(800f, 70f);
        title.rectTransform.anchoredPosition = new Vector2(0f, 345f);

        BuildIPod();
        BuildDetails();

        TextMeshProUGUI hint = UITheme.Text(Content, "UP / DOWN  BROWSE      ENTER  SELECT      ESC  BACK", 24f, UITheme.MutedGrey, display: false);
        hint.rectTransform.sizeDelta = new Vector2(1400f, 40f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -505f);
    }

    void BuildIPod()
    {
        ipod = Art(Content, UITheme.IPod, 0f, IPodHeight);
        ipod.anchoredPosition = new Vector2(0f, -70f);
        float s = IPodHeight / 1397f; // art pixels to canvas units

        // The screen inside the art: centre (495, 385), about 760 x 580 art pixels, measured from the top-left.
        var screen = new GameObject("Screen", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
        screen.SetParent(ipod, false);
        screen.sizeDelta = new Vector2(760f * s, 580f * s);
        screen.anchoredPosition = new Vector2((495f - 493f) * s, (698f - 385f) * s);

        rowsRoot = new GameObject("Rows", typeof(RectTransform)).GetComponent<RectTransform>();
        rowsRoot.SetParent(screen, false);
        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            PixelButton row = PixelButton.Create(rowsRoot, "", () => ClickRow(slot),
                i == 1 ? UITheme.ButtonStyle.SolidOrange : UITheme.ButtonStyle.Secondary, 380f, 78f, (1 - i) * RowHeight, i == 1 ? 34f : 26f);
            row.hoverScale = 1.02f;
            row.Button.navigation = new Navigation { mode = Navigation.Mode.None };
            rowLabels[i] = row.Label;
            rowFrames[i] = row.GetComponent<Image>();
        }

        upArrow = PixelArt.IconImage(screen, PixelArt.Icon.ArrowUp, 26f, UITheme.White);
        upArrow.rectTransform.anchoredPosition = new Vector2(0f, 1.5f * RowHeight + 6f);
        downArrow = PixelArt.IconImage(screen, PixelArt.Icon.ArrowDown, 26f, UITheme.White);
        downArrow.rectTransform.anchoredPosition = new Vector2(0f, -1.5f * RowHeight - 6f);

        // Click wheel: centre (493, 1030), outer radius about 285 art pixels, centre button about 130.
        Vector2 wheel = new Vector2(0f, (698f - 1030f) * s);
        float outer = 285f * s, inner = 130f * s;
        WheelZone("Wheel Up", wheel + new Vector2(0f, (outer + inner) * 0.5f), new Vector2(outer * 1.1f, outer - inner), () => Step(-1));
        WheelZone("Wheel Down", wheel - new Vector2(0f, (outer + inner) * 0.5f), new Vector2(outer * 1.1f, outer - inner), () => Step(1));
        PixelArt.IconImage(ipod, PixelArt.Icon.ArrowUp, 30f, UITheme.White).rectTransform.anchoredPosition = wheel + new Vector2(0f, (outer + inner) * 0.5f);
        PixelArt.IconImage(ipod, PixelArt.Icon.ArrowDown, 30f, UITheme.White).rectTransform.anchoredPosition = wheel - new Vector2(0f, (outer + inner) * 0.5f);

        Button select = WheelZone("Select", wheel, new Vector2(inner * 1.7f, inner * 1.7f), Confirm);
        TextMeshProUGUI selectLabel = UITheme.Text(select.transform, "SELECT", 24f, UITheme.White);
        selectLabel.rectTransform.sizeDelta = new Vector2(inner * 1.7f, 40f);
        select.targetGraphic = selectLabel;
        ColorBlock colors = select.colors;
        colors.highlightedColor = UITheme.AccentYellow;
        colors.pressedColor = UITheme.ImpactOrange;
        colors.selectedColor = Color.white;
        select.colors = colors;
    }

    Button WheelZone(string name, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction onClick)
    {
        var zone = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)zone.transform;
        rect.SetParent(ipod, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        zone.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f); // invisible, only catches clicks
        var button = zone.GetComponent<Button>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(onClick);
        return button;
    }

    void BuildDetails()
    {
        details = PixelPanel.Create(Content, new Vector2(820f, 700f), new Vector2(390f, -70f), "Details");

        // BONUS sits above the cover; cover drops when it shows so nothing overlaps.
        detailBonus = UITheme.Text(details, "BONUS", 28f, UITheme.BonusGold);
        detailBonus.rectTransform.sizeDelta = new Vector2(760f, 36f);
        detailBonus.rectTransform.anchoredPosition = new Vector2(0f, 318f);
        detailBonus.gameObject.SetActive(false);

        // Song cover (Resources/UI/Art/cover_<song id>.png, square) in a pixel frame; the equalizer shows if a song has none.
        coverFrame = PixelPanel.Create(details, new Vector2(270f, 270f), new Vector2(0f, 180f), "SongArt");
        coverBars = PixelArt.IconImage(coverFrame, PixelArt.Icon.Equalizer, 150f, UITheme.ElectricCyan);
        coverBars.rectTransform.anchoredPosition = Vector2.zero;
        cover = new GameObject("Cover", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        cover.rectTransform.SetParent(coverFrame, false);
        cover.rectTransform.sizeDelta = new Vector2(246f, 246f);
        cover.preserveAspect = true;
        cover.raycastTarget = false;

        detailTitle = UITheme.Text(details, "", 50f, UITheme.White);
        detailTitle.rectTransform.sizeDelta = new Vector2(760f, 70f);
        detailTitle.rectTransform.anchoredPosition = new Vector2(0f, 0f);
        detailTitle.enableAutoSizing = true;
        detailTitle.fontSizeMin = 28f;
        detailTitle.fontSizeMax = 50f;

        detailBest = UITheme.Text(details, "", 26f, UITheme.AccentYellow, display: false);
        detailBest.rectTransform.sizeDelta = new Vector2(760f, 40f);
        detailBest.rectTransform.anchoredPosition = new Vector2(0f, -55f);

        difficultyLabel = UITheme.Text(details, "DIFFICULTY", 26f, UITheme.MutedGrey);
        difficultyLabel.rectTransform.sizeDelta = new Vector2(760f, 40f);
        difficultyLabel.rectTransform.anchoredPosition = new Vector2(0f, -115f);

        string[] names = { "EASY", "MEDIUM", "HARD" };
        for (int i = 0; i < 3; i++)
        {
            int d = i;
            difficultyButtons[i] = PixelButton.Create(details, names[i], () => StartWith(d),
                UITheme.ButtonStyle.Secondary, 230f, 80f, -185f, 30f);
            ((RectTransform)difficultyButtons[i].transform).anchoredPosition = new Vector2(-245f + 245f * i, -185f);
            difficultyButtons[i].Button.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        details.gameObject.SetActive(false);
    }

    public override void Open()
    {
        showingDetails = false;
        difficulty = null;
        launching = null;
        if (Levels != null && Levels.Length > 0)
        {
            int current = System.Array.IndexOf(Levels, flow.CurrentLevel);
            index = Mathf.Clamp(current, 0, Levels.Length - 1);
        }
        ipod.anchoredPosition = new Vector2(0f, ipod.anchoredPosition.y);
        details.gameObject.SetActive(false);
        Refresh();
        base.Open();
    }

    protected override void Update()
    {
        base.Update();
        if (!IsOpen || Levels == null || Levels.Length == 0) return;
        SettingsScreen settings = GetComponent<SettingsScreen>();
        if (ChangedThisFrame || (settings != null && (settings.IsOpen || settings.ClosedFrame == Time.frameCount))) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) Step(-1);
            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) Step(1);
            if (showingDetails && (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame))
                PickDifficulty(Mathf.Max(0, (difficulty ?? 1) - 1));
            if (showingDetails && (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame))
                PickDifficulty(Mathf.Min(2, (difficulty ?? 1) + 1));
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                if (!showingDetails) Confirm();
                else if (difficulty.HasValue) StartSong();
            }
            if (keyboard.escapeKey.wasPressedThisFrame) Back();
        }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            // One step per notch: browsers send many small scroll events, so wait a moment between steps.
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f && Time.unscaledTime >= nextWheelStep)
            {
                Step(wheel > 0f ? -1 : 1);
                nextWheelStep = Time.unscaledTime + 0.12f;
            }
        }

        // Keys are handled above; keep the EventSystem from also pressing a focused button.
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    void Step(int direction)
    {
        int next = Mathf.Clamp(index + direction, 0, Levels.Length - 1);
        if (next == index) return;
        int oldStart = WindowStart;
        index = next;
        Refresh();
        // At the ends of the list only the highlight moves; the rows themselves stay put.
        if (WindowStart == oldStart) return;
        if (scroll != null) StopCoroutine(scroll);
        // Rows start one step away and glide into place, so the list scrolls instead of jumping.
        rowsRoot.anchoredPosition = new Vector2(0f, -direction * RowHeight * 0.6f);
        scroll = StartCoroutine(ScreenTransition.SlideTo(rowsRoot, Vector2.zero, ScrollSeconds));
    }

    void ClickRow(int slot)
    {
        int song = WindowStart + slot;
        if (song == index) Confirm();
        else Step(song - index);
    }

    /// <summary>First song shown. The highlight sits in the middle, except at the ends of the list,
    /// where the three rows stay full and the highlight moves to the top or bottom row.</summary>
    int WindowStart => Mathf.Clamp(index - 1, 0, Mathf.Max(0, Levels.Length - 3));

    void Confirm()
    {
        if (showingDetails || !GameFlow.CanLoad(Levels[index])) return;
        showingDetails = true;
        Refresh();
        if (move != null) StopCoroutine(move);
        move = StartCoroutine(ShowDetails());
    }

    IEnumerator ShowDetails()
    {
        StartCoroutine(ScreenTransition.SlideTo(ipod, new Vector2(IPodShift, ipod.anchoredPosition.y)));
        yield return ScreenTransition.PopIn(details, 0.12f);
    }

    void Back()
    {
        if (showingDetails)
        {
            showingDetails = false;
            difficulty = null;
            if (move != null) StopCoroutine(move);
            details.gameObject.SetActive(false);
            move = StartCoroutine(ScreenTransition.SlideTo(ipod, new Vector2(0f, ipod.anchoredPosition.y)));
            Refresh();
            return;
        }
        flow.ShowTitle();
    }

    void PickDifficulty(int d)
    {
        if (!showingDetails) return;
        difficulty = d;
        Refresh();
    }

    /// <summary>Clicking a difficulty: light it up for a moment, then start the level on it.</summary>
    void StartWith(int d)
    {
        if (!showingDetails || launching != null) return;
        PickDifficulty(d);
        launching = StartCoroutine(LaunchSoon());
    }

    IEnumerator LaunchSoon()
    {
        yield return new WaitForSecondsRealtime(0.15f);
        launching = null;
        StartSong();
    }

    void StartSong()
    {
        if (!showingDetails || !difficulty.HasValue) return;
        GameFlow.Level level = Levels[index];
        if (!GameFlow.CanLoad(level)) return;
        ScoreKeeper.SelectedDifficulty = (Difficulty)difficulty.Value;
        flow.StartLevel(level);
    }

    void Refresh()
    {
        if (Levels == null || Levels.Length == 0) return;
        int first = WindowStart;
        for (int i = 0; i < 3; i++)
        {
            int song = first + i;
            bool exists = song >= 0 && song < Levels.Length;
            rowFrames[i].gameObject.SetActive(exists);
            if (!exists) continue;
            GameFlow.Level level = Levels[song];
            rowLabels[i].text = GameFlow.CanLoad(level) ? level.displayName : level.displayName + " (soon)";
            bool highlighted = song == index;
            UITheme.ButtonStyle rowStyle = level.isBonus
                ? (highlighted ? UITheme.ButtonStyle.SolidGold : UITheme.ButtonStyle.Gold)
                : (highlighted ? UITheme.ButtonStyle.SolidOrange : UITheme.ButtonStyle.Secondary);
            rowFrames[i].GetComponent<PixelButton>().SetStyle(rowStyle);
            rowLabels[i].fontSize = highlighted ? 34f : 26f;
            rowLabels[i].color = level.isBonus && !highlighted ? UITheme.BonusGold : UITheme.White;
        }
        upArrow.enabled = first > 0;
        downArrow.enabled = first + 3 < Levels.Length;

        GameFlow.Level selected = Levels[index];
        bool bonus = selected.isBonus;
        float drop = bonus ? BonusLayoutDrop : 0f;
        detailBonus.gameObject.SetActive(bonus);
        coverFrame.anchoredPosition = new Vector2(0f, 180f - drop);
        detailTitle.text = selected.displayName;
        detailTitle.color = bonus ? UITheme.BonusGold : UITheme.White;
        detailTitle.rectTransform.anchoredPosition = new Vector2(0f, -drop);
        detailBest.rectTransform.anchoredPosition = new Vector2(0f, -55f - drop);
        difficultyLabel.rectTransform.anchoredPosition = new Vector2(0f, -115f - drop);
        for (int i = 0; i < 3; i++)
            ((RectTransform)difficultyButtons[i].transform).anchoredPosition =
                new Vector2(-245f + 245f * i, -185f - drop);

        Sprite coverArt = Resources.Load<Sprite>("UI/Art/cover_" + selected.id);
        cover.sprite = coverArt;
        cover.enabled = coverArt != null;
        coverBars.enabled = coverArt == null;
        if (coverBars != null)
            coverBars.color = bonus ? UITheme.BonusGold : UITheme.ElectricCyan;
        if (difficulty.HasValue)
        {
            int high = ScoreKeeper.GetHighScore(selected, (Difficulty)difficulty.Value);
            detailBest.text = high >= 0 ? $"HIGH SCORE  {ScoreKeeper.FormatPoints(high)}" : "NO HIGH SCORE YET";
        }
        else detailBest.text = "PICK A DIFFICULTY";

        for (int i = 0; i < 3; i++)
        {
            bool picked = difficulty == i;
            difficultyButtons[i].SetStyle(bonus
                ? (picked ? UITheme.ButtonStyle.SolidGold : UITheme.ButtonStyle.Gold)
                : (picked ? UITheme.ButtonStyle.Primary : UITheme.ButtonStyle.Secondary));
        }
    }

    static RectTransform Art(Transform parent, string art, float width, float height = 0f)
    {
        var image = new GameObject(art, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.sprite = UITheme.Art(art);
        image.preserveAspect = true;
        image.raycastTarget = false;
        float aspect = image.sprite != null ? image.sprite.rect.width / image.sprite.rect.height : 1f;
        image.rectTransform.sizeDelta = height > 0f ? new Vector2(height * aspect, height) : new Vector2(width, width / aspect);
        return image.rectTransform;
    }
}
