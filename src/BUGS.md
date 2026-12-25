# Known problems

How an entry is closed: the cause is found and shown, a test or a measured run that failed before passes after,
then the entry moves to "Fixed" with the commit.

## Open

### B2 - The burst tests now and then measure a window that does not answer for more than 2 seconds (2026-12-25)

**Tests.** `BurstTests.CallStorm_IntoTheTad_IsCountedExactly_AndLeavesNoCircuit` and
`BurstTests.SeveralTools_AtOnce_AreAddedUpExactly`. Both fail on `longestRun`, the longest time a job posted to the
window's thread waited; the limit is 2000 ms. All counts were right.

**Seen.** 2026-12-25, SDK 11.0.101, target net10.0. In the full run: 2448 ms and 2069 ms. The burst tests alone, three
times: 3418 ms (call storm only), then two runs with all 5 passed.

**Not known.** What holds the window's thread. The PC was busy with other builds (77 to 100 % at the start of each of
the three separate runs), but the two runs that passed started at 93 and 100 %, so load alone does not explain it.
Whether it also happens with SDK 10 was not measured.

## Fixed

### B1 - Fixed 2026-12-04 - Switching an ESP32 gateway board from the tests leaves it in its download mode (2026-12-04)

**What happens.** The serial line tests (`SerialHdlcLoopbackTests`) need two boards that pass raw frames. When
the ESP32 board runs XMSGGW, its XMSG-node firmware, it has to be switched to HDLCGW, the other firmware slot, with
the console command `FIRMWARE SWITCH`. Sent from the test code and switched back afterwards, the board was left in
the chip's ROM download mode (USB id 303A:0002, a new COM port, no firmware running) in about half of the runs on
2026-12-04: five times in total. Twice the switch back to XMSGGW did not stick. The board then reported
"did not start the last time, the board went back", which means it restarted within its 10 second trial.
Each time it was brought back with `esptool --before no-reset --after hard-reset run`, which writes nothing.

**What is known.**

- The rule that sends the board to download mode is in the ESP32 Arduino core, `cores/esp32/USBCDC.cpp`,
  `_onLineState` (core 3.3.12): the USB control lines in the states RTS only, both on, DTR only, both off, in a
  row with no other state between them.
- The line tests opened their ports with DTR on and RTS off. The board search, RetroIO's serial ports and the
  HDLC Gateway tool use both on. Every opener in the tests now uses both on, and the board still went to download
  mode once after that change, right after the test with hardware flow control (`rtscts`). With that flow
  control the Windows driver turns RTS on and off by itself. That was a guess, and it was wrong: see the cause
  below.
- `FIRMWARE SWITCH` sent through the HDLC Gateway tool (`hdlc-loopback.exe --command`) switched cleanly 4 times
  out of 4, both ways.
- One full run with the switch worked: the board was switched to HDLCGW and all 8 line tests passed.

**Cause, found by measuring.** Each line test was run on its own, with the USB id checked after each one. The
five tests on the test's own port opener (both on) left the board running. The first test through RetroIO's
switch serial port (`HdlcSerialSwitchPort`), `ACallCrossesTheSerialTrunk_AndDataRoundTrips`, passed, but the
board was in download mode afterwards, two runs out of two. That port opened with DTR on and RTS off.

**Fix.** RetroIO 88c8b3f: the switch serial port sets RTS on as well when there is no flow control. After it,
the same test 3 times in a row, the two link tests and the whole fixture left the board running. Then, with
the switch back in the tests, 4 full runs from XMSGGW: each switched the board to HDLCGW, ran the 8 tests
(8 passed on the run where the count was read) and put it back on XMSGGW. Every time the board was running
afterwards, with no "did not start".

Which line changes Windows and .NET make when a port opens was not measured. The rule in the core and the
before/after runs are the evidence.

