//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using System;
using System.IO;
using System.Text.Json;
using RetroFrame.Avalonia.Controls;
using RetroFrame.Storage;

namespace RetroX25.Desktop.Services;

/// <summary>
/// What the window program remembers between two starts: the theme and where its windows were. Kept in
/// <c>ui-settings.json</c> in the Settings folder of RetroX25's home folder (RetroFrame's <see cref="AppFolders"/>).
/// </summary>
/// <remarks>
/// The X.25 configuration is not here: it is the file named on the command line, or x25config.json.
/// </remarks>
public sealed class UiSettings
{
    private static readonly JsonSerializerOptions s_options = new JsonSerializerOptions { WriteIndented = true };

    private string? _file;

    /// <summary>
    /// Gets RetroX25's folders.
    /// </summary>
    public static AppFolders Folders { get; } = AppFolders.For("RetroX25");

    /// <summary>
    /// Gets or sets the theme choice as RetroFrame's theme manager writes it; null until one is picked.
    /// </summary>
    public string? Theme { get; set; }

    /// <summary>
    /// Gets or sets where the main window was; null before the first close.
    /// </summary>
    public WindowPlacement? MainWindow { get; set; }

    /// <summary>
    /// Reads the settings from a file.
    /// </summary>
    /// <param name="file">The file; it need not exist.</param>
    /// <returns>The settings in it, or new ones when it is missing or cannot be read.</returns>
    public static UiSettings Load(string file)
    {
        UiSettings? settings = null;
        try
        {
            if (File.Exists(file))
            {
                settings = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(file));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged file costs the remembered theme and window place, never the start of the program.
            System.Diagnostics.Trace.TraceWarning("The window settings could not be read: " + file + ": " + ex.Message);
        }

        settings ??= new UiSettings();
        settings._file = file;
        return settings;
    }

    /// <summary>
    /// Writes the settings to the file they were read from; does nothing when they came from no file.
    /// </summary>
    public void Save()
    {
        if (_file == null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(this, s_options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("The window settings could not be saved: " + _file + ": " + ex.Message);
        }
    }
}
