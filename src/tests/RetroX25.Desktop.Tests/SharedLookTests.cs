//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using RetroFrame.Avalonia.Controls;
using RetroFrame.Avalonia.Themes;
using RetroIO.Protocols.X25.Runtime;
using RetroX25.Desktop.Services;
using RetroX25.Desktop.ViewModels;
using RetroX25.Desktop.Views;

namespace RetroX25.Desktop.Tests
{
    /// <summary>
    /// The look shared with every Retro program: the theme's colours, the blocking windows and the remembered settings.
    /// </summary>
    [TestFixture]
    public sealed class SharedLookTests
    {
        [AvaloniaTest]
        public void AThemeColour_FollowsTheTheme()
        {
            TextBlock text = new TextBlock { Text = "down" };
            ThemeColour.SetForeground(text, ThemeColour.Fault);
            Window window = new Window { Content = text };
            window.Show();

            ThemeManager.Instance.SetTheme(ThemeManager.DefaultLightThemeId, false);
            ThemeManager.Instance.SetMode(ThemeMode.Light, false);
            Color light = ((ISolidColorBrush)text.Foreground!).Color;
            ThemeManager.Instance.SetMode(ThemeMode.Dark, false);
            Color dark = ((ISolidColorBrush)text.Foreground!).Color;
            window.TryFindResource(ThemeColour.Fault, window.ActualThemeVariant, out object? found);
            Color wanted = ((ISolidColorBrush)found!).Color;

            Assert.That(dark, Is.EqualTo(wanted));
            Assert.That(dark, Is.Not.EqualTo(light), "the colour must change with the theme");

            ThemeColour.SetForeground(text, null);
            Assert.That(text.Foreground, Is.Not.Null, "no name gives the normal text colour, not invisible text");
            window.Close();
            ThemeManager.Instance.SetMode(ThemeMode.FollowWindows, false);
        }

        [AvaloniaTest]
        public async Task ADelete_IsAskedWithAButtonThatSaysDelete()
        {
            Task<bool> answer = new DialogService().ShowConfirmation("Delete route", "Delete the route 'oslo'?\n\n2342...\nSwitch 2", "Delete");
            DialogWindow window = Dialogs.Open[^1];

            Assert.Multiple(() =>
            {
                Assert.That(window.Title, Is.EqualTo("RetroX25"));
                Assert.That(window.Kind, Is.EqualTo(DialogKind.Delete));
                Assert.That(window.Heading, Is.EqualTo("Delete the route 'oslo'?"));
                Assert.That(window.Text, Is.EqualTo("2342...\nSwitch 2"));
                Assert.That(window.ButtonWords, Is.EqualTo(new[] { "Delete", "Cancel" }));
            });
            Assert.That(window.Press("Delete"), Is.True);
            Assert.That(await answer, Is.True);
        }

        [AvaloniaTest]
        public async Task Cancel_AnswersNo()
        {
            Task<bool> answer = new DialogService().ShowConfirmation("Exit", "Exit RetroX25?", "Exit");
            Dialogs.Open[^1].Press("Cancel");
            Assert.That(await answer, Is.False);
        }

        [TestCase("Error", "Failed to add known host:\nno name", "Failed to add known host", "no name")]
        [TestCase("No Input", "Please enter hex data to send.", "No Input", "Please enter hex data to send.")]
        [TestCase("Exit", "Exit RetroX25?", "Exit RetroX25?", null)]
        public void AMessage_IsDividedIntoHeadingAndText(string title, string message, string heading, string? text)
        {
            Assert.That(DialogService.Split(title, message), Is.EqualTo((heading, text)));
        }

        [Test]
        public void TheWindowSettings_AreRememberedInTheirFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "RetroX25-ui-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(folder, "ui-settings.json");
            try
            {
                UiSettings settings = UiSettings.Load(file);
                Assert.That(settings.Theme, Is.Null);
                settings.Theme = "Dark;Light;RetroDark";
                settings.MainWindow = new WindowPlacement { Width = 900, Height = 700 };
                settings.Save();

                UiSettings again = UiSettings.Load(file);
                Assert.That(again.Theme, Is.EqualTo("Dark;Light;RetroDark"));
                Assert.That(again.MainWindow!.Width, Is.EqualTo(900));

                File.WriteAllText(file, "{ broken");
                Assert.That(UiSettings.Load(file).Theme, Is.Null, "a damaged file must not stop the start");
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // Draws the windows to PNG files in the folder RETROX25_PICTURES, to look at them. Only on request.
        [AvaloniaTest, Explicit("Draws pictures to look at; set RETROX25_PICTURES to a folder.")]
        public void DrawTheWindows([Values(ThemeMode.Light, ThemeMode.Dark)] ThemeMode mode)
        {
            string folder = Environment.GetEnvironmentVariable("RETROX25_PICTURES")!;
            ThemeManager.Instance.SetMode(mode, false);
            ServiceCollection services = new ServiceCollection();
            App.ConfigureServices(services);
            using ServiceProvider provider = services.BuildServiceProvider();
            provider.GetRequiredService<IRuntimeService>().Initialize(provider.GetRequiredService<RuntimeConfig>());
            Window[] windows =
            {
                new MainWindow { DataContext = provider.GetRequiredService<MainWindowViewModel>() },
                new StatusWindow(provider.GetRequiredService<StatusWindowViewModel>()),
                new PacketWindow(provider.GetRequiredService<PacketWindowViewModel>()),
                new LogWindow(provider.GetRequiredService<LogWindowViewModel>()),
                new RoutesWindow(provider.GetRequiredService<RoutingViewModel>()),
                new LinkStatusWindow(provider.GetRequiredService<LinkStatusWindowViewModel>()),
                new InvoiceWindow(provider.GetRequiredService<InvoiceWindowViewModel>()),
                new TADServerWindow(provider.GetRequiredService<TADServerWindowViewModel>()),
                new SimulateReceiveWindow(provider.GetRequiredService<SimulateReceiveWindowViewModel>()),
                new ConfigurationWindow(provider.GetRequiredService<ConfigurationWindowViewModel>()),
            };
            for (int i = 0; i < windows.Length; i++)
            {
                windows[i].Show();
                Dispatcher.UIThread.RunJobs();
                using WriteableBitmap? picture = windows[i].CaptureRenderedFrame();
                picture!.Save(Path.Combine(folder, mode + "-" + windows[i].GetType().Name + ".png"), PngBitmapEncoderOptions.Default);
                windows[i].Close();
            }
        }
    }
}
