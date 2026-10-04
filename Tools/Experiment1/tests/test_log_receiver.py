import contextlib
import csv
import io
import json
from pathlib import Path
import socket
import sys
import tempfile
import threading
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from receive_experiment_logs import LogStore, receive_connection, validate


def record(event_id="a" * 32, event="accepted", sequence=1, timestamp="2026-10-04T12:00:00.000+09:00"):
    return dict(version=1, event_id=event_id, session_id="b" * 32, device_id="c" * 32, condition="Experiment1MobileAR", event=event, sequence=sequence, timestamp=timestamp)


class ReceiverTests(unittest.TestCase):
    def test_duplicate_after_restart_and_csv_recovery(self):
        with tempfile.TemporaryDirectory() as directory:
            store = LogStore(directory)
            fresh, path = store.save(record())
            self.assertTrue(fresh)
            path.unlink()
            store.close()
            store = LogStore(directory)
            self.assertTrue(path.exists())
            fresh, _ = store.save(record())
            self.assertFalse(fresh)
            with path.open(encoding="utf-8-sig", newline="") as stream:
                self.assertEqual(len(list(csv.DictReader(stream))), 1)
            store.close()

    def test_failed_export_retries_without_duplicate(self):
        with tempfile.TemporaryDirectory() as directory:
            store = LogStore(directory)
            with mock.patch("receive_experiment_logs.os.replace", side_effect=PermissionError("CSV open")):
                with self.assertRaises(PermissionError):
                    store.save(record())
            fresh, path = store.save(record())
            self.assertFalse(fresh)
            with path.open(encoding="utf-8-sig", newline="") as stream:
                self.assertEqual(len(list(csv.DictReader(stream))), 1)
            store.close()

    def test_device_timestamps_measure_exercise(self):
        with tempfile.TemporaryDirectory() as directory:
            store = LogStore(directory)
            store.save(record())
            _, path = store.save(record("d" * 32, "exercise_completed", 2, "2026-10-04T12:00:02.500+09:00"))
            with path.open(encoding="utf-8-sig", newline="") as stream:
                rows = list(csv.DictReader(stream))
            self.assertEqual(rows[1]["duration_seconds"], "2.500")
            self.assertEqual(rows[1]["timestamp"], "2026-10-04T12:00:02.500+09:00")
            store.close()

    def test_conflicting_duplicate_cannot_overwrite(self):
        with tempfile.TemporaryDirectory() as directory:
            store = LogStore(directory)
            store.save(record())
            with self.assertRaises(ValueError):
                store.save(record(event="declined"))
            store.close()
        with self.assertRaises(ValueError):
            validate(dict(record(), session_id="../escape"))

    def test_wire_heartbeat_and_lost_ack_replay(self):
        with tempfile.TemporaryDirectory() as directory:
            errors = []
            def run(server):
                store = LogStore(directory)
                try:
                    with server, contextlib.redirect_stdout(io.StringIO()):
                        receive_connection(server, store)
                except (OSError, ConnectionError):
                    pass
                except Exception as error:
                    errors.append(error)
                finally:
                    store.close()
            for _ in range(2):
                app, pc = socket.socketpair()
                thread = threading.Thread(target=run, args=(pc,))
                thread.start()
                with app:
                    app.sendall(b"PING\n")
                    self.assertEqual(app.recv(100), b"PONG\n")
                    app.sendall((json.dumps(record()) + "\n").encode())
                    self.assertEqual(app.recv(100), ("ACK " + "a" * 32 + "\n").encode())
                    # Disregard this ACK and replay the event on the next connection.
                thread.join(3)
                self.assertFalse(thread.is_alive())
            self.assertEqual(errors, [])
            store = LogStore(directory)
            self.assertEqual(store.database.execute("SELECT COUNT(*) FROM events").fetchone()[0], 1)
            store.close()


if __name__ == "__main__":
    unittest.main()
