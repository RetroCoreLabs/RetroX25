//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using RetroIO.Protocols.Link.Lines;
using RetroIO.Protocols.X25.Runtime;
using RetroX25.Desktop.ViewModels;

namespace RetroX25.Desktop.Tests;

/// <summary>
/// The serial line window sets the three X.25 line settings RetroIO has no default for: the role, who starts the
/// link and the escaping.
/// </summary>
/// <remarks>
/// Before 2026-12-04 the window never set them, so every serial line made in it was refused when the runtime
/// started (RetroIO stops the start on a line with a setting missing).
/// </remarks>
[TestFixture]
public class SerialInterfaceLineSettingsTests
{
    private static SerialInterfaceEditDialogViewModel Filled()
    {
        SerialInterfaceEditDialogViewModel vm = new SerialInterfaceEditDialogViewModel(NullLogger.Instance, null, true);
        vm.Name = "Serial0";
        vm.PortName = "COM3";
        vm.RemoteMachineId = "100";
        return vm;
    }

    /// <summary>
    /// An HDLC line with a setting not chosen is not saved, and the message says which one.
    /// </summary>
    [TestCase("", SerialInterfaceEditDialogViewModel.StartsThisEnd, SerialInterfaceEditDialogViewModel.EscapeAll, "DTE or the DCE")]
    [TestCase(SerialInterfaceEditDialogViewModel.RoleDte, "", SerialInterfaceEditDialogViewModel.EscapeAll, "starts the link")]
    [TestCase(SerialInterfaceEditDialogViewModel.RoleDte, SerialInterfaceEditDialogViewModel.StartsThisEnd, "", "escaped")]
    public void AnHdlcLine_WithASettingNotChosen_IsNotSaved(string role, string starts, string escaping, string expected)
    {
        SerialInterfaceEditDialogViewModel vm = Filled();
        vm.Role = role;
        vm.StartsLink = starts;
        vm.Escaping = escaping;

        vm.OkCommand.Execute(null);

        Assert.That(vm.Result, Is.Null);
        Assert.That(vm.ValidationError, Does.Contain(expected));
    }

    /// <summary>
    /// An HDLC line with 7 data bits or parity is not saved: RetroIO takes only 8 bits and no parity.
    /// </summary>
    [TestCase(7, "None")]
    [TestCase(8, "Even")]
    public void AnHdlcLine_WithOtherThan8BitsNoParity_IsNotSaved(int dataBits, string parity)
    {
        SerialInterfaceEditDialogViewModel vm = Filled();
        vm.Role = SerialInterfaceEditDialogViewModel.RoleDte;
        vm.StartsLink = SerialInterfaceEditDialogViewModel.StartsThisEnd;
        vm.Escaping = SerialInterfaceEditDialogViewModel.EscapeAll;
        vm.DataBits = dataBits;
        vm.Parity = parity;

        vm.OkCommand.Execute(null);

        Assert.That(vm.Result, Is.Null);
        Assert.That(vm.ValidationError, Does.Contain("8 data bits and no parity"));
    }

    /// <summary>
    /// The chosen settings go into the saved line, and opening it again shows them.
    /// </summary>
    [Test]
    public void TheChosenSettings_AreSaved_AndShownAgain()
    {
        SerialInterfaceEditDialogViewModel vm = Filled();
        vm.Role = SerialInterfaceEditDialogViewModel.RoleDce;
        vm.StartsLink = SerialInterfaceEditDialogViewModel.StartsOtherEnd;
        vm.Escaping = SerialInterfaceEditDialogViewModel.EscapeFlagOnly;

        vm.OkCommand.Execute(null);

        SerialInterfaceConfig? saved = vm.Result;
        Assert.That(saved, Is.Not.Null, vm.ValidationError);
        HdlcLapbLineOptions? link = saved!.X25Link;
        Assert.That(link, Is.Not.Null);
        Assert.That(link!.Role, Is.EqualTo(HdlcLapbLineRole.Dce));
        Assert.That(link.InitiateLinkSetup, Is.False);
        Assert.That(link.EscapeControlOctets, Is.False);

        SerialInterfaceEditDialogViewModel again = new SerialInterfaceEditDialogViewModel(NullLogger.Instance, saved, false);
        Assert.That(again.Role, Is.EqualTo(SerialInterfaceEditDialogViewModel.RoleDce));
        Assert.That(again.StartsLink, Is.EqualTo(SerialInterfaceEditDialogViewModel.StartsOtherEnd));
        Assert.That(again.Escaping, Is.EqualTo(SerialInterfaceEditDialogViewModel.EscapeFlagOnly));
    }

    /// <summary>
    /// A SLIP line needs none of the three and carries no X.25 line settings.
    /// </summary>
    [Test]
    public void ASlipLine_NeedsNoneOfThem()
    {
        SerialInterfaceEditDialogViewModel vm = Filled();
        vm.Framing = "Slip";

        vm.OkCommand.Execute(null);

        Assert.That(vm.Result, Is.Not.Null, vm.ValidationError);
        Assert.That(vm.Result!.X25Link, Is.Null);
    }
}
