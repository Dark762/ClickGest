using MudBlazor;

namespace App.Shared.Layout;

/// <summary>Single typography contract for both public and authenticated layouts.</summary>
public static class ClickGestTypography
{
    public static Typography Create() => new()
    {
        Default = new DefaultTypography { FontFamily = ["var(--cg-font)"], FontSize = "var(--cg-type-body)", FontWeight = "var(--cg-weight-regular)", LineHeight = "1.5", LetterSpacing = "0", TextTransform = "none" },
        H1 = new H1Typography { FontSize = "var(--cg-type-title)", FontWeight = "var(--cg-weight-bold)", LineHeight = "1.2", LetterSpacing = "-.025em", TextTransform = "none" },
        H2 = new H2Typography { FontSize = "var(--cg-type-section)", FontWeight = "var(--cg-weight-semibold)", LineHeight = "1.25", LetterSpacing = "-.02em", TextTransform = "none" },
        H3 = new H3Typography { FontSize = "var(--cg-type-subheading)", FontWeight = "var(--cg-weight-semibold)", LineHeight = "1.3", LetterSpacing = "-.01em", TextTransform = "none" },
        H4 = new H4Typography { FontSize = "var(--cg-type-subheading)", FontWeight = "var(--cg-weight-semibold)", LineHeight = "1.3", LetterSpacing = "0", TextTransform = "none" },
        H5 = new H5Typography { FontSize = "var(--cg-type-subtitle)", FontWeight = "var(--cg-weight-semibold)", LineHeight = "1.35", LetterSpacing = "0", TextTransform = "none" },
        H6 = new H6Typography { FontSize = "var(--cg-type-subtitle)", FontWeight = "var(--cg-weight-semibold)", LineHeight = "1.35", LetterSpacing = "0", TextTransform = "none" },
        Subtitle1 = new Subtitle1Typography { FontSize = "var(--cg-type-subtitle)", FontWeight = "var(--cg-weight-medium)", LineHeight = "1.5", LetterSpacing = "0", TextTransform = "none" },
        Subtitle2 = new Subtitle2Typography { FontSize = "var(--cg-type-body)", FontWeight = "var(--cg-weight-medium)", LineHeight = "1.5", LetterSpacing = "0", TextTransform = "none" },
        Body1 = new Body1Typography { FontSize = "var(--cg-type-body-lg)", FontWeight = "var(--cg-weight-regular)", LineHeight = "1.5", LetterSpacing = "0", TextTransform = "none" },
        Body2 = new Body2Typography { FontSize = "var(--cg-type-body)", FontWeight = "var(--cg-weight-regular)", LineHeight = "1.5", LetterSpacing = "0", TextTransform = "none" },
        Button = new ButtonTypography { FontSize = "var(--cg-type-body)", FontWeight = "var(--cg-weight-semibold)", LineHeight = "1.35", LetterSpacing = "0", TextTransform = "none" },
        Caption = new CaptionTypography { FontSize = "var(--cg-type-caption)", FontWeight = "var(--cg-weight-regular)", LineHeight = "1.5", LetterSpacing = "0", TextTransform = "none" },
        Overline = new OverlineTypography { FontSize = "var(--cg-type-caption)", FontWeight = "var(--cg-weight-medium)", LineHeight = "1.5", LetterSpacing = ".03em", TextTransform = "none" }
    };
}
