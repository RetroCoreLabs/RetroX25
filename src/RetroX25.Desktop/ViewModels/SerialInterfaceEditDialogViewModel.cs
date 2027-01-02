//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RetroIO.Protocols.Link;
using RetroIO.Protocols.Link.Lines;
using RetroIO.Protocols.X25;
using RetroIO.Protocols.X25.Runtime;

namespace RetroX25.Desktop.ViewModels;

/// <summary>
/// ViewModel for Serial Interface Edit Dialog.
/// </summary>
public partial class SerialInterfaceEditDialogViewModel : ObservableObject
{
    private readonly ILogger _logger;
    private readonly bool _isNew;

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private string _portName = "COM1";

    [ObservableProperty]
    private int _baudRate = 9600;

    [ObservableProperty]
    private int _dataBits = 8;

    [ObservableProperty]
    private string _parity = "None";

    [ObservableProperty]
    private string _stopBits = "One";

    [ObservableProperty]
    private string _framing = "Hdlc";

    [ObservableProperty]
    private string _remoteMachineId = "";

    // The three X.25 line settings have no default in RetroIO (X.25 2.4.4.1 lets either end start the link, and
    // which end of a cable is the DTE is a matter of how it is wired), so each starts empty and must be chosen for
    // an HDLC line.
    [ObservableProperty]
    private string _role = "";

    [ObservableProperty]
    private string _startsLink = "";

    [ObservableProperty]
    private string _escaping = "";

    // Timer and window values of an existing line, kept as they are (the window does not show them).
    private HdlcLapbLineOptions? _existingLink;

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private string _validationError = "";

    /// <summary>
    /// Available baud rates.
    /// </summary>
    public List<int> AvailableBaudRates { get; } = new() { 300, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };

    /// <summary>
    /// Available parity options.
    /// </summary>
    public List<string> AvailableParities { get; } = new() { "None", "Odd", "Even", "Mark", "Space" };

    /// <summary>
    /// Available stop bits options.
    /// </summary>
    public List<string> AvailableStopBits { get; } = new() { "None", "One", "Two", "OnePointFive" };

    /// <summary>
    /// Available framing methods. Hdlc = RFC 1662 byte stuffing; Slip = RFC 1055 byte stuffing.
    /// </summary>
    public List<string> AvailableFramings { get; } = new() { "Hdlc", "Slip" };

    /// <summary>
    /// Which end of the X.25 DTE/DCE interface this side of the cable is (HDLC lines only).
    /// </summary>
    public List<string> AvailableRoles { get; } = new() { RoleDte, RoleDce };

    /// <summary>
    /// Who sends the first SABM to set the link up (HDLC lines only).
    /// </summary>
    public List<string> AvailableStartsLink { get; } = new() { StartsThisEnd, StartsOtherEnd };

    /// <summary>
    /// Which bytes are escaped when sending (HDLC lines only).
    /// </summary>
    public List<string> AvailableEscaping { get; } = new() { EscapeAll, EscapeFlagOnly };

    /// <summary>
    /// The text for the DTE role.
    /// </summary>
    public const string RoleDte = "DTE";

    /// <summary>
    /// The text for the DCE role.
    /// </summary>
    public const string RoleDce = "DCE";

    /// <summary>
    /// The text for "this end sends the first SABM".
    /// </summary>
    public const string StartsThisEnd = "This end starts the link";

    /// <summary>
    /// The text for "this end waits for the other end's SABM".
    /// </summary>
    public const string StartsOtherEnd = "The other end starts the link";

    /// <summary>
    /// The text for escaping every byte below 0x20 as well as the flag and the escape.
    /// </summary>
    public const string EscapeAll = "Escape every control byte (below 0x20) too";

    /// <summary>
    /// The text for escaping only the flag 0x7E and the escape 0x7D.
    /// </summary>
    public const string EscapeFlagOnly = "Escape only the flag and escape bytes (0x7E, 0x7D)";

    /// <summary>
    /// Result of the dialog (null if cancelled).
    /// </summary>
    public SerialInterfaceConfig? Result { get; private set; }

    /// <summary>
    /// Gets the title of the dialog window: <c>Add Serial Interface</c> when the dialog adds an entry and
    /// <c>Edit Serial Interface</c> when it edits one.
    /// </summary>
    public string DialogTitle => _isNew ? "Add Serial Interface" : "Edit Serial Interface";

    /// <summary>
    /// Creates the dialog view-model and fills its fields from <paramref name="existing"/>.
    /// </summary>
    /// <param name="logger">
    /// Logger for this view-model.
    /// </param>
    /// <param name="existing">
    /// The interface whose values fill the fields, or null to start from the field defaults.
    /// </param>
    /// <param name="isNew">
    /// True when the dialog adds a new serial interface, false when it edits one. It decides the
    /// words in <see cref="DialogTitle"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="logger"/> is null.
    /// </exception>
    public SerialInterfaceEditDialogViewModel(ILogger logger, SerialInterfaceConfig? existing, bool isNew)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _isNew = isNew;

        if (existing != null)
        {
            LoadFromConfig(existing);
        }
    }

    /// <summary>
    /// Load values from existing configuration.
    /// </summary>
    private void LoadFromConfig(SerialInterfaceConfig config)
    {
        Name = config.Name;
        Enabled = config.Enabled;
        PortName = config.PortName;
        BaudRate = config.BaudRate;
        DataBits = config.DataBits;
        Parity = config.Parity.ToString();
        StopBits = config.StopBits.ToString();
        Framing = config.Framing.ToString();
        RemoteMachineId = config.RemoteMachineId;
        Description = config.Description;

        HdlcLapbLineOptions? link = config.X25Link;
        _existingLink = link;
        if (link != null)
        {
            Role = link.Role == HdlcLapbLineRole.Dte ? RoleDte : link.Role == HdlcLapbLineRole.Dce ? RoleDce : "";
            StartsLink = link.InitiateLinkSetup == true ? StartsThisEnd : link.InitiateLinkSetup == false ? StartsOtherEnd : "";
            Escaping = link.EscapeControlOctets == true ? EscapeAll : link.EscapeControlOctets == false ? EscapeFlagOnly : "";
        }
    }

    /// <summary>
    /// Validate inputs.
    /// </summary>
    private bool Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationError = "Name is required";
            return false;
        }

        if (string.IsNullOrWhiteSpace(PortName))
        {
            ValidationError = "Port name is required";
            return false;
        }

        if (string.IsNullOrWhiteSpace(RemoteMachineId))
        {
            ValidationError = "Remote machine ID is required";
            return false;
        }

        if (DataBits < 5 || DataBits > 8)
        {
            ValidationError = "Data bits must be between 5 and 8";
            return false;
        }

        if (Framing == "Hdlc")
        {
            // RetroIO refuses to start an X.25 serial line that has any of these missing, or other than 8 data bits
            // and no parity; saying so here saves finding out at start.
            if (string.IsNullOrEmpty(Role))
            {
                ValidationError = "Choose whether this end is the DTE or the DCE";
                return false;
            }

            if (string.IsNullOrEmpty(StartsLink))
            {
                ValidationError = "Choose which end starts the link";
                return false;
            }

            if (string.IsNullOrEmpty(Escaping))
            {
                ValidationError = "Choose which bytes are escaped";
                return false;
            }

            if (DataBits != 8 || Parity != "None")
            {
                ValidationError = "An HDLC line needs 8 data bits and no parity";
                return false;
            }
        }

        ValidationError = "";
        return true;
    }

    [RelayCommand]
    private void Ok()
    {
        if (!Validate())
            return;

        try
        {
            // Create result configuration
            Result = new SerialInterfaceConfig
            {
                Name = Name.Trim(),
                Enabled = Enabled,
                PortName = PortName.Trim(),
                BaudRate = BaudRate,
                DataBits = DataBits,
                Parity = Enum.Parse<System.IO.Ports.Parity>(Parity),
                StopBits = Enum.Parse<System.IO.Ports.StopBits>(StopBits),
                Framing = Enum.Parse<FramingType>(Framing),
                RemoteMachineId = RemoteMachineId.Trim(),
                Description = Description.Trim(),
                X25Link = Framing == "Hdlc" ? BuildLink() : null
            };

            _logger.LogInformation("Serial interface dialog OK: {Name}", Result.Name);

            // Dialog will be closed by the caller
        }
        catch (Exception ex)
        {
            ValidationError = $"Error: {ex.Message}";
            _logger.LogError(ex, "Error creating serial interface config");
        }
    }

    /// <summary>
    /// Builds the X.25 line settings from the choices, keeping the timer and window values of an existing line.
    /// </summary>
    private HdlcLapbLineOptions BuildLink()
    {
        HdlcLapbLineOptions link = new HdlcLapbLineOptions(
            Role == RoleDte ? HdlcLapbLineRole.Dte : HdlcLapbLineRole.Dce,
            StartsLink == StartsThisEnd)
        {
            EscapeControlOctets = Escaping == EscapeAll,
        };

        HdlcLapbLineOptions? old = _existingLink;
        if (old != null)
        {
            link.T1Ms = old.T1Ms;
            link.T2Ms = old.T2Ms;
            link.T3Ms = old.T3Ms;
            link.N2 = old.N2;
            link.WindowSize = old.WindowSize;
            link.ReestablishOnLinkFailure = old.ReestablishOnLinkFailure;
        }

        return link;
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _logger.LogDebug("Serial interface dialog cancelled");
        // Dialog will be closed by the caller
    }
}
