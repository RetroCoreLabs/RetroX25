//
// SPDX-License-Identifier: MIT
// Copyright (c) 1985-2026 Ronny Hansen
// RetroCore Labs — https://github.com/RetroCoreLabs
// RetroX25 - Accessing yesterday's X.25 networks with today's standards
//

using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Text;
using System.Threading;

namespace RetroX25.Tests
{
    /// <summary>
    /// Finds the HDLC gateway boards on this machine, reads their settings and sets them up for the serial line tests.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each COM port gets a HELLO control frame. A board that answers says its firmware name, version and largest
    /// frame. Only a board that passes raw frames between USB and the line can be used: HDLCGW (ESP32-S2) and RC422Dev
    /// (Pico). XMSGGW, the other firmware of the ESP32 board, is an XMSG node and does not pass frames, so it is
    /// reported but not used.
    /// </para>
    /// <para>
    /// Control frames (the gateway protocol, as in the HDLC Gateway tool and libhdlc control_frame): byte-stuffed like
    /// RFC 1662, body = address 0xFE, type, id, flags, payload, then the CRC-16/X.25 register stored low byte first
    /// WITHOUT the final inversion, so a good one leaves 0x0000 in the register. Types: 0x01 HELLO (reply 0x81),
    /// 0x02 console command (reply 0x82 in chunks, flag 0x01 = last chunk, 0x02 = error), 0x86 refused.
    /// </para>
    /// <para>
    /// Options, all environment variables:
    ///  - HDLC_COM_A and HDLC_COM_B name the two ports and skip the search (both boards are still asked HELLO).
    ///  - HDLC_COM_SKIP is a comma list of ports never to open (another program's port, a board that must not be touched).
    ///  - HDLC_NO_CONFIG = 1 reads the settings but changes nothing on the boards (no speed change, no firmware switch).
    /// A board on XMSGGW is switched to HDLCGW when a second frame board is needed, and back afterwards (see Restore).
    /// </para>
    /// <para>
    /// The search runs once per test run; the result is kept.
    /// </para>
    /// </remarks>
    internal static class GatewayBench
    {
        private static readonly object s_lock = new object();
        private static readonly List<Switched> s_switched = new List<Switched>();
        private static BenchResult? s_result;

        /// <summary>
        /// Finds the two boards and sets their line speed, once per test run.
        /// </summary>
        /// <param name="lineBaud">
        /// The line speed both boards must run at.
        /// </param>
        /// <returns>
        /// The two ports, or nulls and a report saying what was found.
        /// </returns>
        public static BenchResult Find(int lineBaud)
        {
            lock (s_lock)
            {
                s_result ??= Search(lineBaud);
                return s_result;
            }
        }

        /// <summary>
        /// Asks every port (or the two named ones) HELLO, sets the speed, and switches an XMSGGW board when one more frame board is needed.
        /// </summary>
        /// <param name="lineBaud">
        /// The line speed both boards must run at, bit/s.
        /// </param>
        /// <returns>
        /// The two ports, or nulls and the report.
        /// </returns>
        private static BenchResult Search(int lineBaud)
        {
            BenchResult result = new BenchResult();
            StringBuilder report = new StringBuilder();
            List<string> skip = new List<string>((Environment.GetEnvironmentVariable("HDLC_COM_SKIP") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            bool configure = Environment.GetEnvironmentVariable("HDLC_NO_CONFIG") != "1";
            string? envA = Environment.GetEnvironmentVariable("HDLC_COM_A");
            string? envB = Environment.GetEnvironmentVariable("HDLC_COM_B");

            List<string> ports = new List<string>();
            if (envA != null && envB != null)
            {
                ports.Add(envA);
                ports.Add(envB);
            }
            else
            {
                string[] present = SerialPort.GetPortNames();
                Array.Sort(present, StringComparer.Ordinal);
                for (int i = 0; i < present.Length; i++)
                {
                    if (!skip.Contains(present[i]))
                    {
                        ports.Add(present[i]);
                    }
                }
            }

            List<Board> usable = new List<Board>();
            List<Board> xmsg = new List<Board>();
            for (int i = 0; i < ports.Count; i++)
            {
                Board? board = Probe(ports[i], lineBaud, configure, out string note);
                report.Append(note).Append("; ");
                if (board != null && board.PassesFrames)
                {
                    usable.Add(board);
                }
                else if (board != null && board.Name == "XMSGGW")
                {
                    xmsg.Add(board);
                }
            }

            // A board running XMSGGW is switched to HDLCGW (its other firmware slot) when one more frame board is
            // needed, and switched back by Restore when the tests are done (Ronny's choice, 2026-12-04).
            for (int i = 0; i < xmsg.Count && usable.Count < 2 && configure; i++)
            {
                Board? switched = SwitchToHdlcgw(xmsg[i], lineBaud, out string note);
                report.Append(note).Append("; ");
                if (switched != null)
                {
                    usable.Add(switched);
                }
            }

            if (usable.Count == 2)
            {
                result.PortA = usable[0].Port;
                result.PortB = usable[1].Port;
            }
            else
            {
                report.Insert(0, "need exactly two boards that pass frames (HDLCGW or RC422Dev), found " + usable.Count + ": ");
            }

            result.Report = report.ToString();
            return result;
        }

        /// <summary>
        /// Puts every board that was switched to HDLCGW back on XMSGGW, and starts its XMSG link again when it was up
        /// before. Call once when the tests are done.
        /// </summary>
        /// <returns>
        /// What was done, for the test output; empty when nothing was switched.
        /// </returns>
        public static string Restore()
        {
            lock (s_lock)
            {
                StringBuilder report = new StringBuilder();
                for (int i = 0; i < s_switched.Count; i++)
                {
                    Switched sw = s_switched[i];
                    RunCommand(sw.Port, "FIRMWARE SWITCH");
                    Board? back = WaitFor(sw.Port, "XMSGGW", 0, 40000);
                    if (back == null)
                    {
                        report.Append(sw.Port + " did not come back as XMSGGW after FIRMWARE SWITCH; ");
                        continue;
                    }

                    if (sw.LinkWasUp)
                    {
                        RunCommand(sw.Port, "LINK START");
                    }

                    report.Append(sw.Port + " back on " + back.Name + " " + back.Version + (sw.LinkWasUp ? ", LINK START sent" : string.Empty) + "; ");
                }

                s_switched.Clear();
                return report.ToString();
            }
        }

        /// <summary>
        /// Restarts an XMSGGW board into HDLCGW with FIRMWARE SWITCH and waits until HDLCGW answers HELLO.
        /// </summary>
        /// <remarks>
        /// The board keeps a newly started firmware only after it has run 10 s ("on trial", HDLCGW docs/INSTALL.md), so
        /// the port is not opened before that (see WaitFor). Whether its XMSG link was up is read from STAT first, so
        /// Restore can start it again (XMSGGW does not bring a dropped link back by itself).
        /// </remarks>
        /// <param name="xmsggw">
        /// The board found running XMSGGW.
        /// </param>
        /// <param name="lineBaud">
        /// The line speed the board must run at, bit/s.
        /// </param>
        /// <param name="note">
        /// What happened, for the report.
        /// </param>
        /// <returns>
        /// The board running HDLCGW, or null when it did not come back as HDLCGW.
        /// </returns>
        private static Board? SwitchToHdlcgw(Board xmsggw, int lineBaud, out string note)
        {
            string? stat = RunCommand(xmsggw.Port, "STAT");
            bool linkWasUp = stat != null && stat.Contains("up,", StringComparison.Ordinal);
            RunCommand(xmsggw.Port, "FIRMWARE SWITCH");
            Board? board = WaitFor(xmsggw.Port, "HDLCGW", lineBaud, 40000);
            if (board == null)
            {
                note = xmsggw.Port + " did not answer as HDLCGW after FIRMWARE SWITCH";
                return null;
            }

            s_switched.Add(new Switched { Port = xmsggw.Port, LinkWasUp = linkWasUp });
            note = board + ", switched from XMSGGW for the tests";
            return board;
        }

        /// <summary>
        /// Waits 12 s, longer than the 10 s a newly started firmware is on trial.
        /// </summary>
        private static void WaitOutTrial()
        {
            Thread.Sleep(12000);
        }

        /// <summary>
        /// Waits for a restarting board to come back on its port and answer HELLO with the given firmware name.
        /// </summary>
        /// <param name="portName">
        /// The COM port the board comes back on.
        /// </param>
        /// <param name="name">
        /// The firmware name HELLO must report.
        /// </param>
        /// <param name="lineBaud">
        /// The line speed to read and set; 0 reads nothing and changes nothing.
        /// </param>
        /// <param name="timeoutMs">
        /// How long to keep trying after the trial wait, in milliseconds.
        /// </param>
        /// <returns>
        /// The board, or null when it did not answer as that firmware in time.
        /// </returns>
        private static Board? WaitFor(string portName, string name, int lineBaud, int timeoutMs)
        {
            // Do not open the port while the new firmware is on trial: the board says "if it restarts within 10 s, the
            // board comes back here", so nothing may restart it in that time.
            WaitOutTrial();
            long end = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < end)
            {
                if (Array.IndexOf(SerialPort.GetPortNames(), portName) >= 0)
                {
                    Board? board = Probe(portName, lineBaud == 0 ? 307200 : lineBaud, lineBaud != 0, out _);
                    if (board != null && board.Name == name)
                    {
                        return board;
                    }
                }

                Thread.Sleep(1000);
            }

            return null;
        }

        /// <summary>
        /// Opens a port, runs one console command and closes it. Null when the port cannot be opened or nothing
        /// answers (FIRMWARE SWITCH may restart the board before its answer is sent).
        /// </summary>
        /// <param name="portName">
        /// The COM port of the board.
        /// </param>
        /// <param name="command">
        /// The console command, for example STAT.
        /// </param>
        /// <returns>
        /// The whole answer text, or null.
        /// </returns>
        private static string? RunCommand(string portName, string command)
        {
            SerialPort port = new SerialPort { PortName = portName, BaudRate = 307200, ReadTimeout = 50, WriteTimeout = 2000, DtrEnable = true, RtsEnable = true };
            try
            {
                port.Open();
                return new ControlLink(port).Command(command, 3000);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.IO.IOException || ex is InvalidOperationException)
            {
                return null;
            }
            finally
            {
                try
                {
                    port.Dispose();
                }
                catch (Exception)
                {
                    // The board restarted and its USB port went away.
                }
            }
        }

        /// <summary>
        /// Asks one port HELLO; for a board that passes frames, reads its line speed and sets it when it is wrong.
        /// </summary>
        /// <param name="portName">
        /// The COM port to ask.
        /// </param>
        /// <param name="lineBaud">
        /// The line speed a frame board must run at, bit/s.
        /// </param>
        /// <param name="configure">
        /// False reads the speed but never changes it.
        /// </param>
        /// <param name="note">
        /// What the port answered, for the report.
        /// </param>
        /// <returns>
        /// The board that answered, or null when nothing usable answered.
        /// </returns>
        private static Board? Probe(string portName, int lineBaud, bool configure, out string note)
        {
            SerialPort port = new SerialPort
            {
                PortName = portName,
                BaudRate = lineBaud,
                ReadTimeout = 50,
                WriteTimeout = 2000,

                // DTR and RTS both on, set before Open, as the HDLC Gateway tool does (its SerialTransport says why:
                // the ESP32 Arduino core reads DTR/RTS changes as signals, and one order of them restarts the board into
                // its ROM download mode; the rule is in SerialHdlcLoopbackTests). Every opener in these tests, and
                // RetroIO's switch serial port since 2026-12-04, uses the same setting.
                DtrEnable = true,
                RtsEnable = true,
            };

            try
            {
                port.Open();
            }
            catch (Exception ex)
            {
                port.Dispose();
                note = portName + " cannot be opened (" + ex.Message + ")";
                return null;
            }

            try
            {
                ControlLink link = new ControlLink(port);
                byte[]? hello = link.Request(0x01, Encoding.ASCII.GetBytes("RetroX25.Tests"), 1500);
                if (hello == null || hello.Length < 1)
                {
                    note = portName + " no answer to HELLO";
                    return null;
                }

                Board board = new Board { Port = portName };
                string[] lines = Encoding.UTF8.GetString(hello, 1, hello.Length - 1).Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].TrimEnd('\r');
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, eq);
                    string value = line.Substring(eq + 1);
                    if (key == "name") board.Name = value;
                    else if (key == "version") board.Version = value;
                    else if (key == "maxframe") int.TryParse(value, out board.MaxFrame);
                }

                if (!board.PassesFrames)
                {
                    note = board + (board.Name == "XMSGGW" ? " (an XMSG node, does not pass frames)" : " (not a frame gateway)");
                    return board;
                }

                board.Baud = ReadBaud(link);
                string change = string.Empty;
                if (board.Baud != lineBaud)
                {
                    if (!configure)
                    {
                        note = board + ", wrong speed and HDLC_NO_CONFIG is set";
                        return null;
                    }

                    link.Command("BAUD " + lineBaud, 3000);
                    int was = board.Baud;
                    board.Baud = ReadBaud(link);
                    change = ", set from " + was;
                    if (board.Baud != lineBaud)
                    {
                        note = board + ", BAUD " + lineBaud + " did not take";
                        return null;
                    }
                }

                note = board + change;
                return board;
            }
            finally
            {
                try
                {
                    port.Dispose();
                }
                catch (Exception)
                {
                    // The USB adapter went away during the probe; the note says what was learnt.
                }
            }
        }

        /// <summary>
        /// The line speed from the BAUD command; both firmwares answer "Current baud rate: 307200". Zero when the answer
        /// has no number.
        /// </summary>
        /// <param name="link">
        /// The open control link to the board.
        /// </param>
        /// <returns>
        /// The line speed in bit/s, or 0.
        /// </returns>
        private static int ReadBaud(ControlLink link)
        {
            string? text = link.Command("BAUD", 3000);
            if (text == null)
            {
                return 0;
            }

            int value = 0;
            bool inNumber = false;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsAsciiDigit(text[i]))
                {
                    value = value * 10 + (text[i] - '0');
                    inNumber = true;
                }
                else if (inNumber)
                {
                    break;
                }
            }

            return value;
        }

        /// <summary>
        /// Sends control frames on an open port and collects the answer to one request.
        /// </summary>
        private sealed class ControlLink
        {
            private readonly SerialPort _port;
            private readonly byte[] _buffer = new byte[4096];
            private readonly byte[] _frame = new byte[8192];
            private int _frameLength;
            private bool _escaped;
            private byte _nextId = 1;

            /// <summary>
            /// Uses a port that is already open.
            /// </summary>
            /// <param name="port">
            /// The open serial port of one board.
            /// </param>
            public ControlLink(SerialPort port)
            {
                _port = port;
            }

            /// <summary>
            /// Runs one console command and returns its whole text, or null on no answer or an error answer.
            /// </summary>
            /// <param name="command">
            /// The console command line.
            /// </param>
            /// <param name="timeoutMs">
            /// How long to wait for the last reply chunk, in milliseconds.
            /// </param>
            /// <returns>
            /// The reply text, or null.
            /// </returns>
            public string? Command(string command, int timeoutMs)
            {
                byte[]? reply = Request(0x02, Encoding.ASCII.GetBytes(command), timeoutMs);
                return reply == null ? null : Encoding.UTF8.GetString(reply);
            }

            /// <summary>
            /// Sends one request and waits for its answer: the HELLO reply payload, or the text of all reply chunks.
            /// Null when nothing comes, the board refuses it, or the reply has the error flag.
            /// </summary>
            /// <param name="type">
            /// The control frame type: 0x01 HELLO or 0x02 command.
            /// </param>
            /// <param name="payload">
            /// The request payload.
            /// </param>
            /// <param name="timeoutMs">
            /// How long to wait for the answer, in milliseconds.
            /// </param>
            /// <returns>
            /// The HELLO reply payload or the reply text bytes, or null.
            /// </returns>
            public byte[]? Request(byte type, byte[] payload, int timeoutMs)
            {
                byte id = _nextId++;
                Send(type, id, payload);
                List<byte> text = new List<byte>();
                long end = Environment.TickCount64 + timeoutMs;
                while (Environment.TickCount64 < end)
                {
                    byte[]? frame = ReadFrame(end);
                    if (frame == null || frame[2] != id)
                    {
                        continue;
                    }

                    byte replyType = frame[1];
                    byte flags = frame[3];
                    if (replyType == 0x86)
                    {
                        return null;
                    }

                    if (replyType == 0x81)
                    {
                        return frame.AsSpan(4, frame.Length - 6).ToArray();
                    }

                    if (replyType == 0x82)
                    {
                        text.AddRange(frame.AsSpan(4, frame.Length - 6).ToArray());
                        if ((flags & 0x01) != 0)
                        {
                            return (flags & 0x02) != 0 ? null : text.ToArray();
                        }
                    }
                }

                return null;
            }

            /// <summary>
            /// Sends one control frame: the body with its check, byte-stuffed between two flags.
            /// </summary>
            /// <param name="type">
            /// The control frame type.
            /// </param>
            /// <param name="id">
            /// The request id the answer carries back.
            /// </param>
            /// <param name="payload">
            /// The request payload.
            /// </param>
            private void Send(byte type, byte id, byte[] payload)
            {
                byte[] body = new byte[payload.Length + 6];
                body[0] = 0xFE;
                body[1] = type;
                body[2] = id;
                body[3] = 0;
                payload.CopyTo(body, 4);
                ushort crc = Crc(body.AsSpan(0, body.Length - 2));
                body[body.Length - 2] = (byte)crc;
                body[body.Length - 1] = (byte)(crc >> 8);

                // Worst case every byte is escaped: two bytes each, plus the two flags.
                byte[] wire = new byte[body.Length * 2 + 2];
                int n = 0;
                wire[n++] = 0x7E;
                for (int i = 0; i < body.Length; i++)
                {
                    byte b = body[i];
                    if (b == 0x7E || b == 0x7D || b < 0x20)
                    {
                        wire[n++] = 0x7D;
                        wire[n++] = (byte)(b ^ 0x20);
                    }
                    else
                    {
                        wire[n++] = b;
                    }
                }

                wire[n++] = 0x7E;
                _port.Write(wire, 0, n);
            }

            /// <summary>
            /// Reads until one good control frame is complete; data frames from the line are skipped.
            /// </summary>
            /// <param name="end">
            /// The tick count (Environment.TickCount64) to give up at.
            /// </param>
            /// <returns>
            /// The whole frame with its check bytes, or null when the time ran out.
            /// </returns>
            private byte[]? ReadFrame(long end)
            {
                while (Environment.TickCount64 < end)
                {
                    int count;
                    try
                    {
                        count = _port.Read(_buffer, 0, 1);
                    }
                    catch (TimeoutException)
                    {
                        continue;
                    }

                    if (count == 0)
                    {
                        continue;
                    }

                    byte b = _buffer[0];
                    if (b == 0x7E)
                    {
                        byte[] frame = _frame.AsSpan(0, _frameLength).ToArray();
                        _frameLength = 0;
                        _escaped = false;
                        if (frame.Length >= 6 && frame[0] == 0xFE && Crc(frame) == 0)
                        {
                            return frame;
                        }

                        continue;
                    }

                    if (b == 0x7D)
                    {
                        _escaped = true;
                        continue;
                    }

                    // A frame longer than the buffer is not a control frame; it is dropped at the next flag.
                    if (_frameLength < _frame.Length)
                    {
                        _frame[_frameLength++] = _escaped ? (byte)(b ^ 0x20) : b;
                    }

                    _escaped = false;
                }

                return null;
            }

            /// <summary>
            /// The CRC-16/X.25 register (reflected 0x8408, start 0xFFFF) without the final inversion.
            /// </summary>
            /// <param name="data">
            /// The bytes to run through the CRC.
            /// </param>
            /// <returns>
            /// The register after the last byte.
            /// </returns>
            private static ushort Crc(ReadOnlySpan<byte> data)
            {
                ushort register = 0xFFFF;
                for (int i = 0; i < data.Length; i++)
                {
                    register ^= data[i];
                    for (int bit = 0; bit < 8; bit++)
                    {
                        register = (register & 1) != 0 ? (ushort)((register >> 1) ^ 0x8408) : (ushort)(register >> 1);
                    }
                }

                return register;
            }
        }

        /// <summary>
        /// A board the search switched to HDLCGW, to be put back by Restore.
        /// </summary>
        private sealed class Switched
        {
            /// <summary>
            /// The COM port of the switched board.
            /// </summary>
            public string Port = string.Empty;

            /// <summary>
            /// Whether its XMSG link was up before the switch, so Restore sends LINK START.
            /// </summary>
            public bool LinkWasUp;
        }

        /// <summary>
        /// One board that answered HELLO.
        /// </summary>
        internal sealed class Board
        {
            /// <summary>
            /// The COM port the board is on.
            /// </summary>
            public string Port = string.Empty;

            /// <summary>
            /// The firmware name from HELLO: HDLCGW, XMSGGW or RC422Dev.
            /// </summary>
            public string Name = string.Empty;

            /// <summary>
            /// The firmware version from HELLO.
            /// </summary>
            public string Version = string.Empty;

            /// <summary>
            /// The largest frame the board takes, from HELLO.
            /// </summary>
            public int MaxFrame;

            /// <summary>
            /// The line speed from BAUD, bit/s; 0 when not read.
            /// </summary>
            public int Baud;

            /// <summary>
            /// True for a firmware that passes raw frames between USB and the line.
            /// </summary>
            public bool PassesFrames => Name == "HDLCGW" || Name == "RC422Dev";

            /// <summary>
            /// The port, firmware and line speed in one line, for the report.
            /// </summary>
            /// <returns>
            /// The text.
            /// </returns>
            public override string ToString()
            {
                return Port + " = " + Name + " " + Version + (Baud > 0 ? ", line " + Baud + " bit/s" : string.Empty);
            }
        }

        /// <summary>
        /// What the search found: the two ports to use, or why there are none.
        /// </summary>
        internal sealed class BenchResult
        {
            /// <summary>
            /// The first port to use, or null when there is no pair.
            /// </summary>
            public string? PortA;

            /// <summary>
            /// The second port to use, or null when there is no pair.
            /// </summary>
            public string? PortB;

            /// <summary>
            /// What every port answered, for the test output and the skip message.
            /// </summary>
            public string Report = string.Empty;
        }
    }
}
