# Experiment 1: real-time PC logs

## Connection

The PC connects to the running app on TCP port 5056. Notification commands still use port 5055. Use the same current Beam Pro IP for both tools; no PC IP entry or new Scene reference is required. ExperimentLogger adds ExperimentLogRelay at runtime on ExperimentSystem, before the first waiting event. Shared code does not reference AR or dogs.

The app must remain open. Connect the PC and Beam Pro to the same Wi-Fi/LAN, as for notifications. Run only one log receiver per app at a time. Python 3 is required on the PC; the implementation uses only the standard library. This development PC has Python 3.12.

## Usage

Rebuild and install the updated app first, keeping the same Android Package Name to preserve existing application data. The previous APK does not contain the relay. Rebuild the text and mobile conditions separately from their worktrees. No Scene list, XR or ProjectSettings change is required for logs. The previously generated APK must not be mistaken for a new build.

In PowerShell opened at the project's root:

```powershell
powershell -ExecutionPolicy Bypass -File .\Tools\Experiment1\Receive-ExperimentLogs.ps1 -TargetAddress <BEAM_PRO_IP>
```

For Unity Editor Play use `127.0.0.1`. Leave this console running. In a second PowerShell window send notifications as before:

```powershell
powershell -ExecutionPolicy Bypass -File .\Tools\Experiment1\Send-Notification.ps1 -TargetAddress <BEAM_PRO_IP>
```

The receiver prints the save path and each event. Press Ctrl+C to stop. Offline events recorded by the new app are sent when the PC connects, followed by live events. Old local CSVs from before this implementation are not automatically imported.

## PC files and elapsed time

Default save folder: `<project>/Logs/Experiment1PC`. Change it with `-OutputDirectory 'C:\ExperimentLogs'`. The folder is ignored by Git.

One CSV per session: `<condition>_<session_id>.csv`, UTF-8 with BOM for Excel. Columns:

- timestamp: event time on the device, unchanged during retries
- event: the shared event name
- event_id: stable unique ID for retry deduplication
- session_id: unique logger activation/session ID
- device_id: randomly generated app-install identifier (not a hardware ID)
- condition: the running Scene name
- sequence: event order within the session
- pc_received_at: first durable receipt time on the PC
- duration_seconds: accepted-to-exercise_completed time, populated on exercise_completed

Exercise duration is based on button timestamps; it does not detect actual body movement. Device clock changes affect timestamp differences. PC receipt time is separate so reconnect delay does not count as exercise time.

`events.sqlite3` is the durable deduplication ledger. Keep it with the CSVs; deleting it discards the receiver's duplicate history. CSVs are exported atomically from the ledger and regenerated at receiver startup. Close CSVs in Excel while receiving if Excel locks the destination file.

## Retention and acknowledgement

Local CSVs remain in `Application.persistentDataPath/Experiment1/Logs`, with their original two-column format. Unacknowledged relay events are retained separately in `Experiment1/RemoteLogs/Outbox`. A single event JSON line is sent and the app waits for `ACK <event_id>`. The PC acknowledges only after durable ledger commit and CSV export. Only acknowledged outbox files are removed. Disconnections, lost ACKs, relay/app restart and PC receiver restart trigger retry/deduplication. Store errors are reported, not silently acknowledged. App uninstall/data clearing deletes device files; a reinstall with the same package that preserves data is needed for retention.

Port 5056 has PING/PONG keepalive. JSON lines are capped at 8192 bytes on the PC. The protocol is intended for the same trusted experiment LAN as the notification protocol.

## Checks

PC tests: `python -B -m unittest discover -s Tools/Experiment1/tests -v`.

Editor integration: the common `ExperimentLogRelayVerifier` can run the active experiment Scene without saving changes or closing the Editor. It temporarily shortens Finish only during Play to test both logging paths, retains five offline events, restarts the relay, then waits for the PC receiver before completing. Results are stored in `Library/ExperimentLogRelay-result.txt`. Device/Wi-Fi checks remain separate.

## Verification checkpoint (2026-10-04)

- Five PC tests passed: reconnect/lost ACK replay, durable deduplication after receiver restart, CSV regeneration, retry after failed CSV export, conflicting ID rejection and timestamp-based duration.
- Normal Unity Editor integration passed in Experiment1MobileAR using the actual PowerShell receiver command. Five offline events survived disabling/re-enabling the relay and were then recovered on PC. All thirteen events from both intervention paths were acknowledged. PC event timestamps and event order matched the local two-column CSV exactly, IDs were unique and sequences were 1 through 13. The test's accepted-to-completed interval was 68.286 seconds and was written to duration_seconds.
- A transient Windows CSV replacement denial caused reconnect/retry and recovered without losing or duplicating an event.
- Original uncommitted Scene/Prefab/settings contents in all worktrees were verified unchanged. No app was rebuilt for this checkpoint; Beam Pro/Wi-Fi verification is pending installation of a newly built APK. Pre-existing Windows Editor XREAL native-plugin errors remain outside this log feature.
