using System;

namespace Cookbook;

sealed class CookingPageTracker
{
    private CookingPage pending;
    private int samples;

    public CookingPage ActivePage { get; private set; }

    public bool Observe(CookingPage page)
    {
        if (page == ActivePage)
        {
            samples = 0;
            return false;
        }
        if (pending != page)
        {
            pending = page;
            samples = 0;
        }

        // Hold the current card through momentary capture gaps and transition animations.
        int required = page == CookingPage.Other ? 4 : 2;
        if (++samples < required)
            return false;

        ActivePage = page;
        samples = 0;
        return true;
    }

    public void Reset()
    {
        ActivePage = CookingPage.Other;
        pending = CookingPage.Other;
        samples = 0;
    }
}

sealed class RecipeTitleTracker
{
    private byte[]? pending;

    public byte[]? ActiveTitle { get; private set; }

    public bool Observe(byte[] title)
    {
        if (ActiveTitle is null)
        {
            ActiveTitle = title;
            return true;
        }
        if (ScreenVision.SimilarTitles(ActiveTitle, title))
        {
            pending = null;
            return false;
        }
        if (pending is null || !ScreenVision.SimilarTitles(pending, title))
        {
            pending = title;
            return false;
        }

        ActiveTitle = title;
        pending = null;
        return true;
    }

    public void Reset()
    {
        pending = null;
        ActiveTitle = null;
    }
}
