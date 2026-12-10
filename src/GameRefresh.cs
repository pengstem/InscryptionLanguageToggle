using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using DiskCardGame;
using GBC;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace InscryptionLanguageToggle;

internal static class GameRefresh
{
    private sealed class Page
    {
        internal RuleBookPageInfo Info;
    }

    private sealed class Preview
    {
        internal CardRenderInfo Info;
        internal PlayableCard Card;
    }

    private sealed class MenuTitle
    {
        internal MenuCard Card;
    }

    private sealed class SpriteOriginal
    {
        internal Sprite Sprite;
    }

    private static readonly ComponentCache<PageContentLoader, Page> LoadedPages = new();
    private static readonly ComponentCache<CardPreviewPanel, Preview> Previews = new();
    private static readonly ComponentCache<MenuController, MenuTitle> Titles = new();
    private static readonly ComponentCache<LocalizeSprite, SpriteOriginal> Sprites = new();

    private static Action<MenuController, MenuCard> showMenuTitle;
    private static Action<OptionsUI> updateLanguageField;
    private static Action<OptionsUI, int> updateLanguageButton;
    private static Action<FootageController> updateSubtitles;
    private static Action<PixelScrollArea, float> restoreScroll;
    private static Action<PixelScrollArea> updateScrollbar;

    private static readonly AccessTools.FieldRef<PageContentLoader, GameObject> PageObject =
        AccessTools.FieldRefAccess<PageContentLoader, GameObject>("currentPageObj");
    private static readonly AccessTools.FieldRef<RuleBookPage, TextMeshPro> PageHeader =
        AccessTools.FieldRefAccess<RuleBookPage, TextMeshPro>("headerTextMesh");
    private static readonly AccessTools.FieldRef<ItemPage, TextMeshPro> ItemName =
        AccessTools.FieldRefAccess<ItemPage, TextMeshPro>("nameTextMesh");
    private static readonly AccessTools.FieldRef<ItemPage, TextMeshPro> ItemDescription =
        AccessTools.FieldRefAccess<ItemPage, TextMeshPro>("descriptionTextMesh");
    private static readonly AccessTools.FieldRef<ItemPage, GameObject> ItemModel =
        AccessTools.FieldRefAccess<ItemPage, GameObject>("itemModel");
    private static readonly AccessTools.FieldRef<CardPreviewPanel, PixelScrollArea> PreviewScroll =
        AccessTools.FieldRefAccess<CardPreviewPanel, PixelScrollArea>("descriptionText");
    private static readonly AccessTools.FieldRef<FootageController, SubtitleData.SubtitleLine> CurrentSubtitle =
        AccessTools.FieldRefAccess<FootageController, SubtitleData.SubtitleLine>("currentLine");
    private static readonly AccessTools.FieldRef<FootageController, TextMeshProUGUI> SubtitleLabel =
        AccessTools.FieldRefAccess<FootageController, TextMeshProUGUI>("subtitlesText");
    private static readonly AccessTools.FieldRef<LocalizeSprite, Sprite> NoTextSprite =
        AccessTools.FieldRefAccess<LocalizeSprite, Sprite>("noTextSprite");
    private static readonly AccessTools.FieldRef<LocalizeSprite, List<TextMeshPro>> SpriteLabels =
        AccessTools.FieldRefAccess<LocalizeSprite, List<TextMeshPro>>("nonEnglishText");

    private static readonly string[] HeaderTemplates =
    {
        "APPENDIX XII, SUBSECTION VI - ABILITIES {0}",
        "APPENDIX XII, SUBSECTION VII - VARIABLE STATS {0}",
        "APPENDIX XII, SUBSECTION VIII - BOONS {0}",
        "APPENDIX XII, SUBSECTION IX - ITEMS {0}"
    };

    internal static void Install(Harmony harmony)
    {
        var owner = typeof(GameRefresh);
        showMenuTitle = Patches.Bind<MenuController, MenuCard>("DisplayMenuCardTitle");
        updateLanguageField = Patches.Bind<OptionsUI>("InitializeLanguageField");
        updateLanguageButton = Patches.Bind<OptionsUI, int>("OnLanguageChanged");
        updateSubtitles = Patches.Bind<FootageController>("UpdateSubtitles");
        restoreScroll = Patches.Bind<PixelScrollArea, float>("OnScrollbarGrabbedAndMoved");
        updateScrollbar = Patches.Bind<PixelScrollArea>("UpdateScrollBar");
        Patches.Method(harmony, typeof(PageContentLoader), nameof(PageContentLoader.LoadPage), owner, postfix: nameof(TrackPage));
        Patches.Method(harmony, typeof(MenuController), "DisplayMenuCardTitle", owner, postfix: nameof(TrackTitle));
        Patches.Method(harmony, typeof(CardPreviewPanel), nameof(CardPreviewPanel.DisplayCard), owner, postfix: nameof(TrackPreview));
        Patches.Method(harmony, typeof(CardPreviewPanel), nameof(CardPreviewPanel.SetNameAndDescriptionText), owner, nameof(ClearPreview));
        Patches.Method(harmony, typeof(LocalizeSprite), "Start", owner, nameof(TrackSprite));
    }

    private static void TrackPage(PageContentLoader __instance, RuleBookPageInfo pageInfo) =>
        LoadedPages.GetOrCreateValue(__instance).Info = pageInfo;

    private static void TrackTitle(MenuController __instance, MenuCard card) =>
        Titles.GetOrCreateValue(__instance).Card = card;

    private static void TrackPreview(CardPreviewPanel __instance, CardRenderInfo renderInfo, PlayableCard card)
    {
        var preview = Previews.GetOrCreateValue(__instance);
        preview.Info = renderInfo;
        preview.Card = card;
    }

    private static void ClearPreview(CardPreviewPanel __instance) => Previews.Remove(__instance);

    private static void TrackSprite(LocalizeSprite __instance)
    {
        var renderer = __instance.GetComponent<SpriteRenderer>();
        if (renderer != null)
            Sprites.GetOrCreateValue(__instance).Sprite = renderer.sprite;
    }

    internal static void Refresh(Language previous, Language target)
    {
        RefreshRuleBook(previous);
        ForScene<LocalizeSprite>(sprite => RefreshSprite(sprite, target));
        ForScene<Card>(card =>
        {
            // Reuse the existing combat render info. Card.RenderCard also runs
            // appearance behaviours and recreates interactable icons.
            if (card.RenderInfo.baseInfo != null && card.StatsLayer is RenderStatsLayer layer)
                layer.RenderCard(card.RenderInfo);
        });
        ForScene<CardNamePanel>(panel =>
        {
            if (panel.Card != null)
                panel.ShowCard(panel.Card, panel.NumCopies);
        });
        ForScene<CardPreviewPanel>(panel =>
        {
            if (!Previews.TryGetValue(panel, out var preview) || preview.Info?.baseInfo == null)
                return;
            var area = PreviewScroll(panel);
            float scroll = area.NormalizedScroll;
            panel.DisplayCard(preview.Info, preview.Card);
            if (area.isActiveAndEnabled)
            {
                restoreScroll(area, scroll);
                updateScrollbar(area);
            }
        });
        ForScene<MenuController>(menu =>
        {
            if (Titles.TryGetValue(menu, out var title))
                showMenuTitle(menu, title.Card);
        });
        ForScene<OptionsUI>(options =>
        {
            updateLanguageField(options);
            updateLanguageButton(options, (int)target);
        });
        ForScene<FootageController>(footage =>
        {
            if (CurrentSubtitle(footage) != null)
            {
                TextRefresh.ApplyFont(SubtitleLabel(footage), target);
                CurrentSubtitle(footage) = null;
                updateSubtitles(footage);
            }
        });
    }

    internal static void Trim()
    {
        LoadedPages.Trim();
        Previews.Trim();
        Titles.Trim();
        Sprites.Trim();
    }

    private static void ForScene<T>(Action<T> refresh, bool includeInactive = false) where T : Component
    {
        foreach (var item in TextRefresh.InScene<T>())
        {
            if (!includeInactive && !item.gameObject.activeInHierarchy)
                continue;
            try { refresh(item); }
            catch (Exception error) { Plugin.Log.LogWarning($"Could not refresh {typeof(T).Name} on '{item.name}': {error}"); }
        }
    }

    private static void RefreshSprite(LocalizeSprite localizer, Language target)
    {
        if (!Sprites.TryGetValue(localizer, out var state))
            return;
        var labels = SpriteLabels(localizer);
        var renderer = localizer.GetComponent<SpriteRenderer>();
        if (labels == null || labels.Count == 0 || renderer == null || NoTextSprite(localizer) == null)
            return;

        var localized = target != Language.English;
        renderer.sprite = localized ? NoTextSprite(localizer) : state.Sprite;
        foreach (var label in labels)
        {
            if (label == null)
                continue;
            TextRefresh.ApplyFont(label, target);
            label.GetComponent<LocalizeTMPro>()?.Localize();
            label.gameObject.SetActive(localized);
        }
    }

    private static void RefreshRuleBook(Language previous)
    {
        var book = RuleBookController.Instance;
        if (book == null || book.PageData == null)
            return;

        foreach (var template in HeaderTemplates)
        {
            var source = Localization.Translations.Find(row => row.englishString == template);
            var oldHeader = source != null && source.values.TryGetValue(previous, out var old) && !string.IsNullOrEmpty(old)
                ? old : template;
            var pattern = "^" + Regex.Escape(oldHeader).Replace(@"\{0}", "([0-9]+)") + "$";
            if (!pattern.Contains("([0-9]+)"))
                continue;
            var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var currentHeader = Localization.Translate(template);
            foreach (var page in book.PageData)
            {
                if (page.headerText == null)
                    continue;
                var match = regex.Match(page.headerText);
                if (match.Success)
                    page.headerText = string.Format(currentHeader, match.Groups[1].Value);
            }
        }

        ForScene<PageContentLoader>(loader =>
        {
            if (!LoadedPages.TryGetValue(loader, out var tracked) || PageObject(loader) == null)
                return;
            var info = tracked.Info;
            var page = PageObject(loader).GetComponent<RuleBookPage>();
            foreach (var label in page.GetComponentsInChildren<TextMeshPro>(includeInactive: true))
                TextRefresh.ApplyFont(label, Localization.CurrentLanguage);

            // ItemPage.FillPage destroys and reinstantiates its model. Refresh its text directly.
            if (page is ItemPage item)
            {
                var data = ItemsUtil.GetConsumableByName(info.pageId);
                if (data == null)
                    return;
                ItemName(item).text = Localization.Translate(data.rulebookName);
                var description = RuleBookPage.ParseCardDefinition(data.rulebookDescription);
                ItemDescription(item).text = ItemModel(item) != null ? description :
                    string.Format(Localization.Translate("To the user: {0}"), description);
                if (PageHeader(page) != null)
                    PageHeader(page).text = info.headerText;
            }
            else if (page is AbilityPage)
                page.FillPage(info.headerText, info.ability, info.fillerAbilityIds);
            else if (page is StatIconPage)
                page.FillPage(info.headerText, info.pageId);
            else if (page is BoonPage)
                page.FillPage(info.headerText, info.boon);
            else
                page.FillPage(info.headerText);
        }, includeInactive: true);
    }
}
