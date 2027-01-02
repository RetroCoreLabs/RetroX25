//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace RetroX25.Desktop.Views;

/// <summary>
/// Gives a text or a border one of the theme's colours by its name, so a view model can say "the fault colour"
/// without holding a brush, and the colour follows the theme when the user picks another one.
/// </summary>
public static class ThemeColour
{
    /// <summary>The colour of ordinary, quiet state: off, unknown, still checking.</summary>
    public const string Quiet = "UiTextSecondaryBrush";

    /// <summary>The colour of "it is up".</summary>
    public const string Good = "UiSuccessBrush";

    /// <summary>The colour of "it is down" or "it failed".</summary>
    public const string Fault = "UiFaultBrush";

    /// <summary>The name of the theme colour the text is drawn in.</summary>
    public static readonly AttachedProperty<string?> ForegroundProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, string?>("Foreground", typeof(ThemeColour));

    /// <summary>The name of the theme colour behind a border.</summary>
    public static readonly AttachedProperty<string?> BackgroundProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, string?>("Background", typeof(ThemeColour));

    static ThemeColour()
    {
        ForegroundProperty.Changed.AddClassHandler<StyledElement>((e, a) => Use(e, TextElement.ForegroundProperty, a.NewValue as string));
        BackgroundProperty.Changed.AddClassHandler<StyledElement>((e, a) => Use(e, Border.BackgroundProperty, a.NewValue as string));
    }

    /// <summary>Gets the name of the theme colour the text is drawn in.</summary>
    /// <param name="element">The text.</param>
    /// <returns>The name, or null for the normal text colour.</returns>
    public static string? GetForeground(StyledElement element) => element.GetValue(ForegroundProperty);

    /// <summary>Sets the name of the theme colour the text is drawn in.</summary>
    /// <param name="element">The text.</param>
    /// <param name="value">The name, or null for the normal text colour.</param>
    public static void SetForeground(StyledElement element, string? value) => element.SetValue(ForegroundProperty, value);

    /// <summary>Gets the name of the theme colour behind a border.</summary>
    /// <param name="element">The border.</param>
    /// <returns>The name, or null for none.</returns>
    public static string? GetBackground(StyledElement element) => element.GetValue(BackgroundProperty);

    /// <summary>Sets the name of the theme colour behind a border.</summary>
    /// <param name="element">The border.</param>
    /// <param name="value">The name, or null for none.</param>
    public static void SetBackground(StyledElement element, string? value) => element.SetValue(BackgroundProperty, value);

    // Ties the property to the theme's resource, the same as {DynamicResource name} in a layout file.
    private static void Use(StyledElement element, AvaloniaProperty property, string? name)
    {
        if (name == null)
        {
            // Not a null brush: that would make the text invisible.
            element.ClearValue(property);
            return;
        }

        element.Bind(property, element.GetResourceObservable(name));
    }
}
