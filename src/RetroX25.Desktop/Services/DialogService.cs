//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using RetroFrame.Avalonia.Controls;

namespace RetroX25.Desktop.Services;

/// <summary>
/// Shows every message and question in RetroFrame's blocking window, the one look of all Retro programs, and the
/// system's own file pickers.
/// </summary>
public class DialogService : IDialogService
{
    // The name people see: the title of every blocking window.
    private const string AppName = "RetroX25";

    private static Window? GetMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.MainWindow;
        }
        return null;
    }

    // The window the user is working in: a question from a tool window belongs on that window, not on the main one.
    private static Window? GetActiveWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            for (int i = 0; i < desktop.Windows.Count; i++)
            {
                if (desktop.Windows[i].IsActive)
                {
                    return desktop.Windows[i];
                }
            }

            return desktop.MainWindow is { IsVisible: true } main ? main : null;
        }

        return null;
    }

    /// <summary>
    /// Divides a message into the window's heading and the sentence under it.
    /// </summary>
    /// <param name="title">The title the caller gave.</param>
    /// <param name="message">The message; its first line says what it is about when it has more than one line.</param>
    /// <returns>
    /// The first line and the rest, or the title and the message when the message is one line.
    /// </returns>
    public static (string Heading, string? Text) Split(string title, string message)
    {
        int end = message.IndexOf('\n');
        if (end < 0)
        {
            return message.EndsWith('?') ? (message, null) : (title, message);
        }

        return (message.Substring(0, end).TrimEnd(':', ' '), message.Substring(end + 1).Trim('\n'));
    }

    private static async Task<string?> AskAsync(DialogRequest request)
    {
        Window? owner = GetActiveWindow();
        return owner != null ? await Dialogs.AskAsync(owner, request) : await Dialogs.AskOnScreenAsync(request);
    }

    private static void Say(DialogKind kind, string title, string message)
    {
        (string heading, string? text) = Split(title, message);
        _ = AskAsync(new DialogRequest { AppName = AppName, Kind = kind, Heading = heading, Text = text, Cancel = "Close" });
    }

    /// <inheritdoc/>
    public void ShowInfo(string title, string message) => Say(DialogKind.Information, title, message);

    /// <inheritdoc/>
    public void ShowWarning(string title, string message) => Say(DialogKind.Question, title, message);

    /// <inheritdoc/>
    public void ShowError(string title, string message) => Say(DialogKind.Error, title, message);

    /// <inheritdoc/>
    public async Task<bool> ShowConfirmation(string title, string message, string action)
    {
        (string heading, string? text) = Split(title, message);
        string? answer = await AskAsync(new DialogRequest
        {
            AppName = AppName,
            Kind = action == "Delete" ? DialogKind.Delete : DialogKind.Question,
            Heading = heading,
            Text = text,
            Buttons = new[] { action },
        });
        return answer == action;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The picker is shown over the main window. When there is no main window the result is
    /// null and no picker is shown.
    /// </remarks>
    public async Task<string?> ShowOpenFileDialog(string title, string? filters = null)
    {
        var mainWindow = GetMainWindow();
        if (mainWindow == null)
            return null;

        var options = new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        };

        if (!string.IsNullOrEmpty(filters))
        {
            options.FileTypeFilter = ParseFileFilters(filters);
        }

        var result = await mainWindow.StorageProvider.OpenFilePickerAsync(options);
        return result.Count > 0 ? result[0].Path.LocalPath : null;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The picker is shown over the main window. When there is no main window the result is
    /// null and no picker is shown.
    /// </remarks>
    public async Task<string?> ShowSaveFileDialog(string title, string? defaultFileName = null, string? filters = null)
    {
        var mainWindow = GetMainWindow();
        if (mainWindow == null)
            return null;

        var options = new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = defaultFileName
        };

        if (!string.IsNullOrEmpty(filters))
        {
            options.FileTypeChoices = ParseFileFilters(filters);
        }

        var result = await mainWindow.StorageProvider.SaveFilePickerAsync(options);
        return result?.Path.LocalPath;
    }

    private List<FilePickerFileType> ParseFileFilters(string filters)
    {
        var result = new List<FilePickerFileType>();

        // Format: "JSON files:*.json;All files:*.*"
        var filterPairs = filters.Split(';');
        foreach (var pair in filterPairs)
        {
            var parts = pair.Split(':');
            if (parts.Length == 2)
            {
                var name = parts[0].Trim();
                var rawPatterns = parts[1].Trim().Split(',');
                var patterns = new List<string>(rawPatterns.Length);
                for (int i = 0; i < rawPatterns.Length; i++)
                {
                    patterns.Add(rawPatterns[i].Trim());
                }

                result.Add(new FilePickerFileType(name)
                {
                    Patterns = patterns
                });
            }
        }

        return result;
    }
}
